// Makes big videos smaller with the converter that is part of Windows. The original goes to the Recycle Bin only after the new one is checked.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Foundation;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Declutr
{
    /// <summary>The few things Windows doesn't tell about an MP4 or MOV file, read from the file itself.</summary>
    class Mp4
    {
        public int Sounds, Pictures; public bool Hdr; public ulong Created; readonly List<Box> times = new List<Box>();
        struct Box { public long At, End; public string Kind; }

        public static Mp4 Read(string path) { using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { var m = new Mp4(); m.Walk(f, 0, f.Length, 0); return m; } }
        static ulong Num(Stream f, int n) { ulong v = 0; while (n-- > 0) { int b = f.ReadByte(); if (b < 0) throw new EndOfStreamException(); v = v << 8 | (uint)b; } return v; }

        void Walk(Stream f, long at, long end, int deep)
        {
            while (at + 8 <= end)
            {
                f.Position = at; long size = (long)Num(f, 4), head = 8; var k = new byte[4]; if (f.Read(k, 0, 4) != 4) return; string kind = System.Text.Encoding.ASCII.GetString(k);
                if (size == 1) { size = (long)Num(f, 8); head = 16; } else if (size == 0) size = end - at;
                if (size < head || size > end - at) return; long body = at + head;
                if (kind == "moov" || kind == "trak" || kind == "mdia" || kind == "minf" || kind == "stbl") { if (deep < 8) Walk(f, body, at + size, deep + 1); }
                else if (kind == "mvhd" || kind == "tkhd" || kind == "mdhd") { times.Add(new Box { At = body, End = at + size, Kind = kind }); if (kind == "mvhd") { f.Position = body; bool wide = f.ReadByte() == 1; f.Position = body + 4; Created = Num(f, wide ? 8 : 4); } }
                else if (kind == "hdlr" && size >= head + 12) { f.Position = body + 8; f.Read(k, 0, 4); string what = System.Text.Encoding.ASCII.GetString(k); if (what == "soun") Sounds++; if (what == "vide") Pictures++; }
                else if (kind == "stsd" && size < 1 << 20) { var b = new byte[size - head]; f.Position = body; int n = f.Read(b, 0, b.Length); Colours(System.Text.Encoding.GetEncoding(28591).GetString(b, 0, n)); }
                at += size;
            }
        }
        void Colours(string s)
        {
            int c = s.IndexOf("colrncl"); int kind = c >= 0 && c + 12 < s.Length ? s[c + 10] << 8 | s[c + 11] : 0, h = s.IndexOf("hvcC");      // 16 and 18 are the two kinds of HDR
            bool ten = h >= 0 && h + 5 < s.Length && (s[h + 5] & 31) == 2; if (kind == 16 || kind == 18 || ten && kind != 1 || s.Contains("dvcC") || s.Contains("dvvC") || s.Contains("dvh1")) Hdr = true;
        }
        /// <summary>Gives a new file the filming date of the old one.</summary>
        public static void Date(string path, ulong created)
        {
            if (created == 0) return; var m = Read(path);
            using (var f = new FileStream(path, FileMode.Open, FileAccess.ReadWrite)) foreach (var b in m.times)
            {
                f.Position = b.At; bool wide = f.ReadByte() == 1; if (!wide && created > uint.MaxValue) continue; f.Position = b.At + 4;
                for (int twice = 0; twice < 2; twice++) for (int n = (wide ? 8 : 4) - 1; n >= 0; n--) f.WriteByte((byte)(created >> (8 * n)));
            }
        }
    }

    enum Step { Idle, Waiting, Working, Done, Failed }
    class Clip
    {
        public Item Item; public int W, H; public double Fps, Seconds; public bool Sound, Turned; public ulong Created;
        public volatile Step Step; public double Part; public string Note; public volatile bool Cancel; public long Now;
        /// <summary>How big the picture gets. "Full" keeps it as it is, otherwise the short side is 1080 at most.</summary>
        public void Target(bool full, out int w, out int h, out uint rate)
        {
            double s = full ? 1 : Math.Min(1, 1080.0 / Math.Min(W, H)); w = (int)Math.Round(W * s / 2) * 2; h = (int)Math.Round(H * s / 2) * 2;
            rate = (uint)(8e6 * Math.Pow(w * (double)h / (1920 * 1080), 0.85) * Math.Pow(Math.Max(24, Fps) / 30, 0.6));
        }
        public long After(bool full) { int w, h; uint r; Target(full, out w, out h, out r); return (long)((r + (Sound ? 192e3 : 0)) / 8 * Seconds * 1.03); }
        public bool Worth(bool full) { long a = After(full); return a < Item.Size * 0.7 && Item.Size - a >= Shrinker.LeastSaving; }
    }

    class Shrinker
    {
        public static long LeastSaving = 10 << 20;
        public readonly List<Clip> Clips = new List<Clip>();      // lock it to read it
        public volatile bool Looked, Stop; public volatile int Seen, Unsuited; public int All; public bool Full;
        public Action<int> Busy = n => { }; public Action<Clip, Item> Made = (c, i) => { };
        readonly Store store; readonly System.Windows.Threading.Dispatcher ui; readonly Queue<Clip> queue = new Queue<Clip>(); bool going;
        public Shrinker(Store store, System.Windows.Threading.Dispatcher ui) { this.store = store; this.ui = ui; }

        public bool Going { get { lock (queue) return going; } }
        public static bool Kind(Item i) { string e = Path.GetExtension(i.Path).ToLowerInvariant(); return e == ".mp4" || e == ".mov" || e == ".m4v"; }

        // ----- looking for videos that are worth it -----
        public void Look(List<Item> items)
        {
            var todo = items.Where(i => i.Video && !i.Missing && i.Status != Status.Gone && i.Status != Status.Bin && i.Size > LeastSaving && Kind(i)).OrderByDescending(i => i.Size).ToList(); All = todo.Count;
            var t = new Thread(() =>
            {
                try { foreach (var i in todo) { if (Stop) return; Clip c = null; try { c = Probe(i); } catch (Exception) { } if (c == null) Unsuited++; else lock (Clips) Clips.Add(c); Seen++; } }      // one odd video must not end the search
                finally { Looked = true; }
            }); t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal; t.Start();
        }

        static T Wait<T>(IAsyncOperation<T> o)
        {
            var i = (IAsyncInfo)o; while (i.Status == AsyncStatus.Started) Thread.Sleep(3);
            if (i.Status != AsyncStatus.Completed) throw i.ErrorCode ?? new OperationCanceledException(); return o.GetResults();
        }

        /// <summary>Opened this way, another app that looks at the file too doesn't break off the work.</summary>
        static IRandomAccessStream Open(StorageFile f, bool write) { return Wait(f.OpenAsync(write ? FileAccessMode.ReadWrite : FileAccessMode.Read, StorageOpenOptions.AllowOnlyReaders)); }
        static MediaEncodingProfile Profile(StorageFile f) { using (var s = Open(f, false)) return Wait(MediaEncodingProfile.CreateFromStreamAsync(s)); }

        public static bool Opens(string path) { return Profile(Wait(StorageFile.GetFileFromPathAsync(path))).Video != null; }
        public bool Has(Item i) { lock (Clips) return Clips.Any(c => c.Item == i && (c.Step == Step.Waiting || c.Step == Step.Working)); }

        /// <summary>Nothing if the video would lose something: HDR colours, a second sound track or picture, or a 360 degree view.</summary>
        public static Clip Probe(Item i)
        {
            var m = Mp4.Read(i.Path); if (m.Hdr || m.Sounds > 1 || m.Pictures != 1) return null;
            var f = Wait(StorageFile.GetFileFromPathAsync(i.Path)); var v = Wait(f.Properties.GetVideoPropertiesAsync()); var p = Profile(f);
            var more = Wait(f.Properties.RetrievePropertiesAsync(new[] { "System.Video.IsSpherical", "System.Video.FrameRate" })); object round, rate;
            if (more.TryGetValue("System.Video.IsSpherical", out round) && round is bool && (bool)round) return null;
            if (p.Video == null || p.Video.FrameRate.Denominator == 0 || v.Width < 16 || v.Height < 16 || v.Duration.TotalSeconds < 1) return null;
            var c = new Clip { Item = i, W = (int)v.Width, H = (int)v.Height, Seconds = v.Duration.TotalSeconds, Fps = p.Video.FrameRate.Numerator / (double)p.Video.FrameRate.Denominator, Sound = m.Sounds > 0, Turned = v.Orientation == Windows.Storage.FileProperties.VideoOrientation.Rotate90 || v.Orientation == Windows.Storage.FileProperties.VideoOrientation.Rotate270, Created = m.Created != 0 ? m.Created : (ulong)Math.Max(0, (i.Written - new DateTime(1904, 1, 1)).TotalSeconds) };
            // The two places that know the frame rate have to agree, or the new video could stutter.
            if (more.TryGetValue("System.Video.FrameRate", out rate) && rate != null) { double r = System.Convert.ToDouble(rate) / 1000; if (r > 0 && Math.Abs(r - c.Fps) > r * 0.03) return null; }
            return c.Fps < 5 || c.Fps > 245 ? null : c;
        }

        // ----- shrinking, one at a time -----
        public void Add(Clip c)
        {
            if (c.Step == Step.Waiting || c.Step == Step.Working || c.Step == Step.Done) return; c.Step = Step.Waiting; c.Cancel = false; c.Note = null; c.Part = 0; Busy(1);
            lock (queue) { queue.Enqueue(c); if (going) return; going = true; }
            var t = new Thread(() =>
            {
                SetThreadExecutionState(0x80000001);      // the PC doesn't fall asleep halfway
                while (true)
                {
                    Clip n; lock (queue) { if (queue.Count == 0) { going = false; break; } n = queue.Dequeue(); } Item made = null;
                    if (n.Cancel || Stop) n.Step = Step.Idle;
                    else { n.Step = Step.Working; try { n.Note = Work(n, Full, out made); } catch (Exception e) { n.Note = "Windows couldn't convert it (" + e.Message.Trim().Split('\r', '\n')[0].TrimEnd('.') + "). The original is untouched"; } n.Step = made != null ? Step.Done : n.Cancel || Stop ? Step.Idle : Step.Failed; if (n.Step == Step.Idle) n.Note = null; }
                    var got = made; ui.BeginInvoke(new Action(() => { try { if (got != null) Made(n, got); } finally { Busy(-1); } }));
                }
                SetThreadExecutionState(0x80000000);
            }); t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start();
        }

        string Work(Clip c, bool full, out Item made)
        {
            made = null; var i = c.Item; var was = new FileInfo(i.Path); if (!was.Exists) return Recycle.Explain(Fate.Missing);
            if (was.Length != i.Size || !Store.Same(was.LastWriteTimeUtc, i.Written)) return "It changed since the folder was opened";
            // Better to know before the work than after it.
            var room = Recycle.Room.For(i.Path); if (!room.HasBin) return "There is no Recycle Bin here to keep the original in";
            Fate fits = Recycle.Fits(i.Size, room.Used, room.Capacity); if (fits != Fate.Recycled) return fits == Fate.TooBig ? "The original is too big for the Recycle Bin, so it couldn't be kept safe" : Recycle.Explain(fits);
            long guess = c.After(full); if (new DriveInfo(Path.GetPathRoot(i.Path)).AvailableFreeSpace < guess * 3 / 2 + (200L << 20)) return "There isn't enough free space on this drive to make the new one";

            string dir = Path.GetDirectoryName(i.Path), name = Path.GetFileNameWithoutExtension(i.Path) + " (small)", part = Path.Combine(dir, name + ".declutr-part"), to = Path.Combine(dir, name + ".mp4");
            for (int n = 2; File.Exists(to); n++) to = Path.Combine(dir, name + " " + n + ".mp4"); bool kept = false;
            try
            {
                using (new FileStream(part, FileMode.Create)) { }
                Convert(c, full, part); if (c.Cancel || Stop) return null;
                Mp4.Date(part, c.Created); long size = new FileInfo(part).Length;
                if (size > i.Size * 0.9) return "It wouldn't get much smaller, so it was left alone";
                string wrong = Check(c, full, part); if (wrong != null) return wrong;
                File.SetCreationTimeUtc(part, was.CreationTimeUtc); File.SetLastWriteTimeUtc(part, was.LastWriteTimeUtc);
                if (i.Status == Status.Bin || i.Status == Status.Gone) return "You binned it in the meantime";
                File.Move(part, to); kept = true; var made1 = new Item { Path = to, Size = size, Written = new FileInfo(to).LastWriteTimeUtc, Taken = i.Taken, Video = true };
                Fate f = Fate.Failed; for (int n = 0; n < 8; n++) { f = Recycle.Send(i); if (f != Fate.Failed) break; Thread.Sleep(500); }
                if (f != Fate.Recycled) { File.Delete(to); return Recycle.Explain(f) + ". The original is untouched"; }
                Status before = i.Status; if (before != Status.None) store.Set(i, Status.None);
                store.Set(new Item { Path = i.Path, Size = i.Size - size, Written = i.Written }, Status.Shrunk); i.Status = Status.Gone; if (before != Status.None) store.Set(made1, before);
                c.Now = size; made = made1; return null;
            }
            finally { if (!kept && File.Exists(part)) File.Delete(part); }
        }

        void Convert(Clip c, bool full, string part)
        {
            int w, h; uint rate; c.Target(full, out w, out h, out rate); var from = Wait(StorageFile.GetFileFromPathAsync(c.Item.Path)); var to = Wait(StorageFile.GetFileFromPathAsync(part)); var src = Profile(from);
            var p = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p); p.Video.Width = (uint)w; p.Video.Height = (uint)h; p.Video.Bitrate = rate; p.Video.FrameRate.Numerator = src.Video.FrameRate.Numerator; p.Video.FrameRate.Denominator = src.Video.FrameRate.Denominator; if (!c.Sound) p.Audio = null;
            using (var i0 = Open(from, false)) using (var o0 = Open(to, true))
            {
            var r = Wait(new MediaTranscoder().PrepareStreamTranscodeAsync(i0, o0, p)); if (!r.CanTranscode) throw new InvalidOperationException(r.FailureReason == TranscodeFailureReason.CodecNotFound ? "the codec for it is missing" : r.FailureReason.ToString());
            var go = r.TranscodeAsync(); var i = (IAsyncInfo)go; go.Progress = (x, y) => c.Part = y / 100; bool told = false;
            while (i.Status == AsyncStatus.Started) { if ((c.Cancel || Stop) && !told) { told = true; i.Cancel(); } Thread.Sleep(30); }
            if (i.Status == AsyncStatus.Error) throw i.ErrorCode;
            }
        }

        /// <summary>The new one has to be as long as the old one, with picture and sound, before the old one may go.</summary>
        static string Check(Clip c, bool full, string part)
        {
            int w, h; uint r; c.Target(full, out w, out h, out r); const string no = "The new one didn't come out right, so the original stays"; var m = Mp4.Read(part); if (m.Pictures != 1 || m.Sounds > 0 != c.Sound) return no;
            var p = Profile(Wait(StorageFile.GetFileFromPathAsync(part))); if (p.Video == null) return no;
            double s = Seconds(part); if (Math.Abs(s - c.Seconds) > Math.Max(1, c.Seconds * 0.01)) return no;
            return Math.Min(p.Video.Width, p.Video.Height) + 16 < Math.Min(w, h) ? no : null;
        }
        static double Seconds(string part)
        {
            using (var f = new FileStream(part, FileMode.Open, FileAccess.Read)) { var m = Find(f, 0, f.Length, "moov"); var v = m == null ? null : Find(f, m[0], m[1], "mvhd"); if (v == null) return 0; f.Position = v[0]; bool wide = f.ReadByte() == 1; f.Position = v[0] + (wide ? 20 : 12); double scale = Big(f, 4), n = Big(f, wide ? 8 : 4); return scale == 0 ? 0 : n / scale; }
        }
        static double Big(Stream f, int n) { double v = 0; while (n-- > 0) v = v * 256 + f.ReadByte(); return v; }
        static long[] Find(Stream f, long at, long end, string kind)
        {
            while (at + 8 <= end) { f.Position = at; long size = (long)Big(f, 4), head = 8; var k = new byte[4]; f.Read(k, 0, 4); if (size == 1) { size = (long)Big(f, 8); head = 16; } else if (size == 0) size = end - at; if (size < head) return null; if (System.Text.Encoding.ASCII.GetString(k) == kind) return new[] { at + head, at + size }; at += size; } return null;
        }
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint how);
    }
}
