// Everything that isn't on screen: finding files, remembering choices, settings, exact copies.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Input;

namespace Declutr
{
    enum Status { None, Keep, Bin, Later, Gone, Moved, Filed, Shrunk }     // The last three are only written to the log. Moved: put with the files to delete. Filed: sent to a folder with the Move key. Shrunk: made smaller, with the size it saved.

    class Item
    {
        public string Path;
        public long Size;
        public DateTime Written;      // UTC
        public DateTime Taken;        // local, the best guess without opening the file
        public bool Video, Screenshot;
        public Status Status;
        public bool Missing;
        public string Problem;        // why the last "Empty Bin" left it here
        public string Paper;          // "PDF", "Word" or "PPT" for a document, otherwise null
        public volatile int Pages;    // of a document, once it has been opened. 0: not known yet
        public volatile string Why;   // why its pages can't be shown
        public volatile bool Plain;   // only its text can be shown
        public bool Photo { get { return !Video && Paper == null; } }
        public bool Gif { get { return Path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase); } }
        public string Name { get { return System.IO.Path.GetFileName(Path); } }
        public string Folder { get { return System.IO.Path.GetDirectoryName(Path); } }
    }

    static class Media
    {
        static readonly HashSet<string> Photos = Set(".jpg .jpeg .jpe .jfif .png .gif .bmp .webp .heic .heif .avif .tif .tiff .dng .cr2 .cr3 .nef .arw .orf .rw2 .raf");
        static readonly HashSet<string> Videos = Set(".mp4 .mov .m4v .avi .mkv .wmv .webm .mpg .mpeg .3gp .3g2 .mts .m2ts .flv .insv .360");
        // Formats that Windows itself draws better than we can (rotation, camera raw).
        static readonly HashSet<string> ShellDraws = Set(".heic .heif .avif .dng .cr2 .cr3 .nef .arw .orf .rw2 .raf");
        static HashSet<string> Set(string s) { return new HashSet<string>(s.Split(' '), StringComparer.OrdinalIgnoreCase); }

        public static bool IsPhoto(string path) { return Photos.Contains(Path.GetExtension(path)); }
        public static bool IsVideo(string path) { return Videos.Contains(Path.GetExtension(path)); }
        /// <summary>The kind of document, or null for anything else. Office's own notes about an open file start with ~$ and don't count.</summary>
        public static string Paper(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant()) { case ".pdf": return "PDF"; case ".doc": case ".docx": return Path.GetFileName(path).StartsWith("~$") ? null : "Word"; case ".ppt": case ".pptx": return Path.GetFileName(path).StartsWith("~$") ? null : "PPT"; }
            return null;
        }
        public static bool NeedsShell(string path) { return ShellDraws.Contains(Path.GetExtension(path)); }

        /// <summary>Why Windows couldn't play this video, as far as a quick look inside can tell.</summary>
        public static string WhyNot(string path)
        {
            const string other = "Windows can't play this type of video. You can still open it in another app.", broken = "This video is damaged, so Windows can't play it.";
            try
            {
                string e = Path.GetExtension(path).ToLowerInvariant();
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var h = new byte[16]; if (f.Read(h, 0, 16) < 16) return broken;
                    if (e == ".mkv" || e == ".webm") return h[0] == 0x1A && h[1] == 0x45 && h[2] == 0xDF && h[3] == 0xA3 ? other : broken;
                    if (e == ".avi") return Encoding.ASCII.GetString(h, 0, 4) == "RIFF" ? other : broken; if (e == ".wmv") return h[0] == 0x30 && h[1] == 0x26 ? other : broken;
                    if (e != ".mp4" && e != ".mov" && e != ".m4v" && e != ".3gp" && e != ".3g2" && e != ".insv" && e != ".360") return other;
                    bool film = false; long at = 0;
                    for (int n = 0; n < 1000 && at + 8 <= f.Length; n++)      // these files are made of boxes: a size, a name, and what is in it
                    {
                        f.Position = at; Array.Clear(h, 0, 16); f.Read(h, 0, 16); long size = (long)h[0] << 24 | (long)h[1] << 16 | (long)h[2] << 8 | h[3]; string name = Encoding.ASCII.GetString(h, 4, 4);
                        if (size == 1) { size = 0; for (int k = 8; k < 16; k++) size = size << 8 | h[k]; } if (!Regex.IsMatch(name, "^[a-zA-Z0-9 ]{4}$")) return film ? Unfinished : broken;
                        if (name == "moov" || name == "moof")      // the index: without it nothing can find the pictures
                        {
                            var b = new byte[(int)Math.Min(size < 8 ? 0 : size, 4 << 20)]; f.Position = at; int got = f.Read(b, 0, b.Length); string all = Encoding.GetEncoding(28591).GetString(b, 0, got);
                            string need = all.Contains("hvc1") || all.Contains("hev1") ? "HEVC Video Extensions" : all.Contains("av01") ? "AV1 Video Extension" : all.Contains("vp09") ? "VP9 Video Extensions" : null;
                            return need == null ? other : "To play this type of video, Windows needs the \"" + need + "\" from the Microsoft Store. You can still open it in another app.";
                        }
                        if (name == "mdat") film = true; if (size < 8) break; at += size;
                    }
                    return film ? Unfinished : broken;
                }
            }
            catch (IOException) { return other; } catch (UnauthorizedAccessException) { return other; }
        }
        public const string Unfinished = "This recording was never finished, so it can't be played as it is. That happens when the recording app or the PC stops before the file is saved.";

        static readonly Regex Shot = new Regex(@"screen[ _-]?shot|screen[ _-]?capture|\\screenshots?\\", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        public static bool IsScreenshot(string path) { return Shot.IsMatch(path); }

        static readonly Regex Digits = new Regex(@"(?<!\d)(\d{4})[-_.]?(\d{2})[-_.]?(\d{2})(?!\d{3})|(?<!\d)(\d{2})[-_.]?(\d{2})[-_.]?(\d{4})(?!\d)", RegexOptions.Compiled);

        /// <summary>The date in the file's name if there is one, otherwise the date the file was last changed.</summary>
        public static DateTime DateOf(string name, DateTime written)
        {
            foreach (Match m in Digits.Matches(name))
            {
                DateTime best = DateTime.MinValue;
                if (m.Groups[1].Success)
                {
                    best = Date(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value);
                    // 24122025 also looks like year 2412: read it the other way round.
                    if (best == DateTime.MinValue)
                    {
                        string all = m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value;
                        best = DayFirst(all.Substring(0, 2), all.Substring(2, 2), all.Substring(4), written);
                    }
                }
                else best = DayFirst(m.Groups[4].Value, m.Groups[5].Value, m.Groups[6].Value, written);
                if (best != DateTime.MinValue) return best;
            }
            return written;
        }

        static DateTime DayFirst(string a, string b, string year, DateTime near)
        {
            DateTime dm = Date(year, b, a), md = Date(year, a, b);
            if (dm == DateTime.MinValue) return md;
            if (md == DateTime.MinValue) return dm;
            return Math.Abs((dm - near).TotalDays) <= Math.Abs((md - near).TotalDays) ? dm : md;
        }

        static DateTime Date(string y, string m, string d)
        {
            int yy = int.Parse(y), mm = int.Parse(m), dd = int.Parse(d);
            if (yy < 1990 || yy > DateTime.Now.Year + 1 || mm < 1 || mm > 12 || dd < 1 || dd > DateTime.DaysInMonth(yy, mm)) return DateTime.MinValue;
            return new DateTime(yy, mm, dd);
        }
    }

    static class Say
    {
        public static string Bytes(long n)
        {
            if (n < 1024) return n + " B";
            string[] unit = { "KB", "MB", "GB", "TB" };
            double v = n / 1024.0; int i = 0;
            while (v >= 999.5 && i < 3) { v /= 1024; i++; }
            return v.ToString(v < 10 ? "0.0" : "0", CultureInfo.CurrentCulture) + " " + unit[i];
        }
        public static string Count(int n, string one, string many) { return n.ToString("N0") + " " + (n == 1 ? one : many); }
        public static string Files(int n) { return Count(n, "file", "files"); }
        public const string Dot = "   ·   ";      // between numbers, where a comma would make them look like one
        public static string Files(int n, long bytes) { return Files(n) + Dot + Bytes(bytes); }
        public static string Time(TimeSpan t) { return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss"); }
    }

    /// <summary>What happened on one day, or on several added up.</summary>
    class Tally
    {
        public int Binned, Kept, Later, Filed, Cleared, Shrunk; public long BinnedBytes, ClearedBytes;
        public int Swipes { get { return Binned + Kept + Later + Filed; } }
        public void Count(Status s, long size, int by)
        {
            if (s == Status.Bin) { Binned += by; BinnedBytes += by * size; } else if (s == Status.Keep) Kept += by; else if (s == Status.Later) Later += by; else if (s == Status.Filed) Filed += by;
            else if (s == Status.Gone) { Cleared += by; ClearedBytes += by * size; } else if (s == Status.Shrunk) { Shrunk += by; ClearedBytes += by * size; }
        }
        public static bool Swipe(Status s) { return s == Status.Bin || s == Status.Keep || s == Status.Later || s == Status.Filed; }
    }

    /// <summary>One choice, or one file that went. Off means it was undone or changed since, so it no longer counts.</summary>
    class Event { public DateTime When, Written; public Status S; public long Size; public string Path; public bool Off; }

    /// <summary>Remembers every choice. One line is added per swipe, so a crash or power cut loses nothing.</summary>
    class Store : IDisposable
    {
        readonly Dictionary<string, Event> rows = new Dictionary<string, Event>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly List<Event> events = new List<Event>();
        readonly Dictionary<string, string> looks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly StreamWriter log, hashLog, lookLog;
        readonly object gate = new object();
        public readonly string Dir;

        public Store(string dir)
        {
            Dir = dir; Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "choices.log"), hfile = Path.Combine(dir, "copies.log"), lfile = Path.Combine(dir, "similar.log");
            foreach (var p in Lines(file, 5)) Apply(p);
            foreach (var p in Lines(hfile, 4)) hashes[p[3]] = p[0] + "\t" + p[1] + "\t" + p[2];
            foreach (var p in Lines(lfile, 4)) looks[p[3]] = p[0] + "\t" + p[1] + "\t" + p[2];
            log = Open(file); hashLog = Open(hfile); lookLog = Open(lfile);
        }

        static IEnumerable<string[]> Lines(string file, int parts)
        {
            if (!File.Exists(file)) yield break;
            foreach (string line in File.ReadLines(file, Encoding.UTF8))
            {
                var p = line.Split('\t');
                if (p.Length == parts) yield return p;      // half a line after a power cut is skipped
            }
        }

        static StreamWriter Open(string file)
        {
            var fs = new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            bool cut = false;
            if (fs.Length > 0) { fs.Seek(-1, SeekOrigin.End); cut = fs.ReadByte() != '\n'; }
            fs.Seek(0, SeekOrigin.End);
            var w = new StreamWriter(fs, new UTF8Encoding(false)); w.AutoFlush = true;
            if (cut) w.WriteLine();
            return w;
        }

        void Apply(string[] p)
        {
            long when, size, written; Status s;
            if (!long.TryParse(p[0], out when) || !long.TryParse(p[2], out size) || !long.TryParse(p[3], out written)
                || !Enum.TryParse(p[1], out s) || when < 0 || when > DateTime.MaxValue.Ticks || written < 0 || written > DateTime.MaxValue.Ticks) return;
            Take(p[4], s, size, new DateTime(written, DateTimeKind.Utc), new DateTime(when));
        }

        void Take(string path, Status s, long size, DateTime written, DateTime when)
        {
            var e = new Event { When = when, Written = written, S = s, Size = size, Path = path };
            if (s == Status.Gone || s == Status.Moved || s == Status.Shrunk) { events.Add(e); rows.Remove(path); return; }
            // A swipe that is undone or changed no longer counts. One made about an earlier file with this name does.
            Event was; if (rows.TryGetValue(path, out was) && was.Size == size && Same(was.Written, written)) was.Off = true;
            if (s == Status.None) { rows.Remove(path); return; }
            events.Add(e); rows[path] = e;
        }

        public List<Event> Events() { lock (gate) return events.Where(e => !e.Off).ToList(); }
        /// <summary>Everything since that day, that day included.</summary>
        public Tally Since(DateTime day) { lock (gate) { var sum = new Tally(); foreach (var e in events) if (!e.Off && e.When >= day.Date) sum.Count(e.S, e.Size, 1); return sum; } }
        /// <summary>What waits in the Bin, in every folder that was ever opened.</summary>
        public void Waiting(out int n, out long bytes)
        {
            lock (gate) { n = 0; bytes = 0; foreach (var r in rows.Values) if (r.S == Status.Bin) { n++; bytes += r.Size; } }
        }

        /// <summary>What waits in the Bin from outside the open folders, as far as it is still there unchanged. "away" counts files on a drive that isn't connected.</summary>
        public List<Item> Elsewhere(IEnumerable<string> roots, IEnumerable<string> skip, out int away)
        {
            List<Event> all; lock (gate) all = rows.Values.Where(r => r.S == Status.Bin).ToList();
            var open = roots.Select(r => r.TrimEnd('\\') + "\\").ToList(); var names = new HashSet<string>(skip, StringComparer.OrdinalIgnoreCase); var drives = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); var found = new List<Item>(); away = 0;
            foreach (var e in all)
            {
                if (open.Any(r => e.Path.StartsWith(r, StringComparison.OrdinalIgnoreCase))) continue;      // the scan finds these
                try
                {
                    string drive = Path.GetPathRoot(e.Path); bool there; if (!drives.TryGetValue(drive, out there)) drives[drive] = there = Directory.Exists(drive); if (!there) { away++; continue; }
                    bool left = false; for (string d = Path.GetDirectoryName(e.Path); d != null && !left; d = Path.GetDirectoryName(d)) left = names.Contains(d.TrimEnd('\\')) || names.Contains(Path.GetFileName(d)); if (left) continue;
                    var f = new FileInfo(e.Path); if (!f.Exists || f.Length != e.Size || !Same(f.LastWriteTimeUtc, e.Written) || Scanner.IsCloud(f.Attributes)) continue;
                    var i = new Item { Path = e.Path, Size = f.Length, Written = f.LastWriteTimeUtc, Video = Media.IsVideo(e.Path), Paper = Media.Paper(e.Path), Status = Status.Bin }; i.Taken = Media.DateOf(i.Name, i.Written.ToLocalTime()); i.Screenshot = i.Photo && Media.IsScreenshot(e.Path); found.Add(i);
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { } catch (System.Security.SecurityException) { }
            }
            return found;
        }

        /// <summary>A choice only counts for the file it was made about: a changed or replaced file starts fresh.</summary>
        public Status Of(Item i)
        {
            lock (gate)
            {
                Event r;
                return rows.TryGetValue(i.Path, out r) && r.Size == i.Size && Same(r.Written, i.Written) ? (r.S == Status.Filed ? Status.Keep : r.S) : Status.None;
            }
        }
        public static bool Same(DateTime a, DateTime b) { return Math.Abs((a - b).TotalSeconds) <= 2; }

        public void Set(Item i, Status s)
        {
            lock (gate)
            {
                DateTime now = DateTime.Now;
                log.WriteLine(now.Ticks + "\t" + s + "\t" + i.Size + "\t" + i.Written.Ticks + "\t" + i.Path);
                Take(i.Path, s, i.Size, i.Written, now);
                i.Status = s == Status.Moved || s == Status.Filed || s == Status.Shrunk ? Status.Gone : s;
            }
        }

        public int Streak()
        {
            lock (gate)
            {
                var days = new HashSet<DateTime>(events.Where(e => !e.Off && Tally.Swipe(e.S)).Select(e => e.When.Date));
                DateTime d = DateTime.Today; int n = 0; if (!days.Contains(d)) d = d.AddDays(-1);
                while (days.Contains(d)) { n++; d = d.AddDays(-1); }
                return n;
            }
        }

        public string Hash(Item i) { return Known(hashes, i); }      // these lists have their own locks, so the checks in the background never hold up a swipe
        public void SetHash(Item i, string hash) { Know(hashes, hashLog, i, hash); }
        public string Look(Item i) { return Known(looks, i); }
        public void SetLook(Item i, string look) { Know(looks, lookLog, i, look); }
        string Known(Dictionary<string, string> all, Item i)
        {
            lock (all)
            {
                string v; string head = i.Size + "\t" + i.Written.Ticks + "\t";
                return all.TryGetValue(i.Path, out v) && v.StartsWith(head) ? v.Substring(head.Length) : null;
            }
        }
        void Know(Dictionary<string, string> all, StreamWriter to, Item i, string what)
        {
            lock (all)
            {
                string v = i.Size + "\t" + i.Written.Ticks + "\t" + what;
                if (closed) return; all[i.Path] = v; to.WriteLine(v + "\t" + i.Path);
            }
        }
        volatile bool closed;
        public void Dispose() { closed = true; lock (gate) log.Dispose(); lock (hashes) hashLog.Dispose(); lock (looks) lookLog.Dispose(); }
    }

    enum Act { Bin, Keep, Later, Undo, Play, Mute, Open, Show, Move }

    class Settings
    {
        public static readonly Dictionary<Act, Key> Defaults = new Dictionary<Act, Key> {
            { Act.Bin, Key.Left }, { Act.Keep, Key.Right }, { Act.Later, Key.Up }, { Act.Undo, Key.Down },
            { Act.Play, Key.Space }, { Act.Mute, Key.M }, { Act.Open, Key.Enter }, { Act.Show, Key.E }, { Act.Move, Key.F } };

        public Dictionary<Act, Key> Keys = new Dictionary<Act, Key>(Defaults);
        public string Folder = ""; public List<string> Also = new List<string>();      // Also: folders that are open together with that one
        public bool Welcomed; public string Theme = "system", LastVersion = "", MoveTo = "";
        public bool Muted = false, AutoPlay = true, Updates = true, FullSize = false; public int GridSize = 170, Volume = 80;      // Volume is 1 to 100; silence is Muted, so that the level comes back
        public List<string> Skip = new List<string>();
        readonly string file;

        public Settings(string dir)
        {
            file = Path.Combine(dir, "settings.txt");
            if (!File.Exists(file)) return;
            bool move = false;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                int eq = line.IndexOf('='); if (eq < 1) continue;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                Act a; Key key;
                if (k == "folder") Folder = v;
                else if (k == "also") { if (v != "") Also.Add(v); }
                else if (k == "welcomed") Welcomed = v == "yes";
                else if (k == "theme") Theme = v;
                else if (k == "muted") Muted = v == "yes";
                else if (k == "autoplay") AutoPlay = v == "yes";
                else if (k == "updates") Updates = v == "yes";
                else if (k == "version") { LastVersion = v; if (v != "") Welcomed = true; }
                else if (k == "moveto") MoveTo = v;
                else if (k == "fullsize") FullSize = v == "yes";
                else if (k == "gridsize") { int n; if (int.TryParse(v, out n)) GridSize = Math.Max(90, Math.Min(420, n)); }
                else if (k == "volume") { int n; if (int.TryParse(v, out n)) Volume = Math.Max(1, Math.Min(100, n)); }
                else if (k == "skip") { if (v != "") Skip.Add(v); }
                else if (k.StartsWith("key.") && Enum.TryParse(k.Substring(4), out a) && Enum.TryParse(v, out key) && Allowed(key)) { Keys[a] = key; if (a == Act.Move) move = true; }
            }
            // The Move key came later. Someone who already uses F for something else keeps that.
            if (!move) Keys[Act.Move] = new[] { Key.F, Key.G, Key.V, Key.T, Key.B, Key.N, Key.H, Key.J, Key.K }.First(x => !Keys.Any(o => o.Key != Act.Move && o.Value == x));
            if (Keys.Values.Distinct().Count() != Keys.Count) Keys = new Dictionary<Act, Key>(Defaults);
        }

        public void Save()
        {
            var o = new List<string> { "folder=" + Folder, "welcomed=" + (Welcomed ? "yes" : "no"), "theme=" + Theme, "muted=" + (Muted ? "yes" : "no"), "autoplay=" + (AutoPlay ? "yes" : "no"), "updates=" + (Updates ? "yes" : "no"), "version=" + LastVersion, "moveto=" + MoveTo, "fullsize=" + (FullSize ? "yes" : "no"), "gridsize=" + GridSize, "volume=" + Volume };
            o.AddRange(Also.Select(s => "also=" + s)); o.AddRange(Skip.Select(s => "skip=" + s));
            o.AddRange(Keys.Select(k => "key." + k.Key + "=" + k.Value));
            File.WriteAllLines(file, o, new UTF8Encoding(false));
        }

        public static bool Allowed(Key k)
        {
            switch (k)
            {
                case Key.None: case Key.Escape: case Key.System: case Key.LeftCtrl: case Key.RightCtrl: case Key.LeftShift: case Key.RightShift:
                case Key.LeftAlt: case Key.RightAlt: case Key.LWin: case Key.RWin: case Key.ImeProcessed: case Key.DeadCharProcessed: return false;
            }
            return true;
        }

        /// <summary>Two actions never share a key: the action that had it gets the other one's old key.</summary>
        public bool SetKey(Act a, Key k)
        {
            if (!Allowed(k)) return false;
            foreach (Act other in Keys.Keys.ToList()) if (other != a && Keys[other] == k) Keys[other] = Keys[a];
            Keys[a] = k;
            return true;
        }

        /// <summary>When someone puts Keep on the left arrow and Bin on the right, dragging and the buttons turn round too.</summary>
        public bool Mirrored { get { return Keys[Act.Keep] == Key.Left && Keys[Act.Bin] == Key.Right; } }
    }

    /// <summary>Walks one or more folders in the background. Items can be used while it is still going.</summary>
    class Scanner
    {
        public const string PileName = "_Swiped to delete";
        const int Offline = 0x1000, RecallOnOpen = 0x40000, RecallOnRead = 0x400000;
        readonly List<Item> items = new List<Item>();
        volatile bool stop, done;
        public bool Done { get { return done; } }
        public volatile int Unreadable, Online;
        public readonly string Root; public readonly string[] Roots;      // Root: the first one, or nothing
        Thread thread;

        public Scanner(params string[] roots) { Roots = roots.Where(r => r != "").ToArray(); Root = Roots.Length == 0 ? "" : Roots[0]; }
        /// <summary>The open folder that this is in, or null.</summary>
        public string RootOf(string path) { return Roots.FirstOrDefault(r => Within(path, r)); }
        static bool Within(string path, string root) { root = root.TrimEnd('\\'); return path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase) || string.Equals(path.TrimEnd('\\'), root, StringComparison.OrdinalIgnoreCase); }
        /// <summary>Full paths, without the folders that are inside another one, so no file comes up twice.</summary>
        public static List<string> Tidy(IEnumerable<string> folders)
        {
            var all = folders.Select(f => Path.GetFullPath(f)).ToList(); var o = new List<string>(); for (int n = 0; n < all.Count; n++) if (!all.Where((f, k) => k != n && Within(all[n], f) && (k < n || !Within(f, all[n]))).Any()) o.Add(all[n]); return o;
        }

        public void Start(Store store, IEnumerable<string> skip)
        {
            var names = new HashSet<string>(skip, StringComparer.OrdinalIgnoreCase);
            thread = new Thread(() => { try { Walk(store, names); } finally { done = true; } });
            thread.IsBackground = true; thread.Start();
        }
        public void Stop() { stop = true; }
        public void Wait() { thread.Join(); }
        public void Add(Item i) { lock (items) items.Add(i); }
        public List<Item> Snapshot() { lock (items) return new List<Item>(items); }

        void Walk(Store store, HashSet<string> skip)
        {
            var todo = new Stack<DirectoryInfo>(); foreach (string r in Roots.Reverse()) todo.Push(new DirectoryInfo(r));
            var found = new List<Item>();
            while (todo.Count > 0 && !stop)
            {
                var dir = todo.Pop(); found.Clear();
                try
                {
                    foreach (var e in dir.EnumerateFileSystemInfos())
                    {
                        if (stop) return;
                        try
                        {
                            var at = e.Attributes; var sub = e as DirectoryInfo;
                            if (sub != null)
                            {
                                bool hidden = (at & (FileAttributes.Hidden | FileAttributes.System)) != 0, link = (at & FileAttributes.ReparsePoint) != 0 && !IsCloud(at);
                                if (!hidden && !link && sub.Name != PileName && !skip.Contains(sub.Name) && !skip.Contains(sub.FullName.TrimEnd('\\'))) todo.Push(sub);
                                continue;
                            }
                            string path = e.FullName, paper = Media.Paper(path); bool video = Media.IsVideo(path);
                            if (!video && paper == null && !Media.IsPhoto(path)) continue;
                            if ((at & (FileAttributes.Hidden | FileAttributes.System)) != 0 || e.Name.StartsWith("._")) continue;
                            if (IsCloud(at)) { Online++; continue; }     // opening it would download it
                            var f = (FileInfo)e;
                            var i = new Item { Path = path, Size = f.Length, Written = f.LastWriteTimeUtc, Video = video, Paper = paper };
                            i.Taken = Media.DateOf(e.Name, i.Written.ToLocalTime());
                            i.Screenshot = i.Photo && Media.IsScreenshot(path);
                            i.Status = store.Of(i);
                            found.Add(i);
                        }
                        catch (IOException) { Unreadable++; }
                    }
                }
                catch (UnauthorizedAccessException) { Unreadable++; }
                catch (IOException) { Unreadable++; }
                catch (System.Security.SecurityException) { Unreadable++; }
                if (found.Count > 0) lock (items) items.AddRange(found);
            }
        }
        public static bool IsCloud(FileAttributes a) { return ((int)a & (Offline | RecallOnOpen | RecallOnRead)) != 0; }
    }

    enum Order { Biggest, Newest, Oldest, Shuffled }

    static class Sorted
    {
        public static List<Item> By(IEnumerable<Item> items, Order o)
        {
            switch (o)
            {
                case Order.Newest: return items.OrderByDescending(i => i.Taken).ThenBy(i => i.Path).ToList();
                case Order.Oldest: return items.OrderBy(i => i.Taken).ThenBy(i => i.Path).ToList();
                case Order.Shuffled: var r = new Random(); return items.OrderBy(i => r.Next()).ToList();
                default: return items.OrderByDescending(i => i.Size).ThenBy(i => i.Path).ToList();
            }
        }
    }

    /// <summary>Lets a check in the background give way: Windows serves everything else on the disk first, such as the video that is playing.</summary>
    static class Polite
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle f, int what, ref long how, int size);
        public static bool Read(FileStream f, bool polite) { long how = polite ? 0 : 2; return SetFileInformationByHandle(f.SafeFileHandle, 12, ref how, 4); }      // 12: the priority, 0: very low, 2: normal
        public static void Work(bool polite) { var p = polite ? ThreadPriority.Lowest : ThreadPriority.BelowNormal; if (Thread.CurrentThread.Priority != p) Thread.CurrentThread.Priority = p; }
    }

    /// <summary>Finds files that are the same byte for byte. Only files of equal size are ever read. Starts by itself when a folder is opened, and hurries once its page is open (Front).</summary>
    class Copies
    {
        public readonly List<List<Item>> Groups = new List<List<Item>>();   // lock it to read it
        public volatile bool Done, Stop, Front;
        long read, total;
        public double Progress { get { long t = Interlocked.Read(ref total); return t == 0 ? 0 : Math.Min(1, Interlocked.Read(ref read) / (double)t); } }

        public void Start(List<Item> all, Store store)
        {
            var t = new Thread(() => { try { Run(all, store); } finally { Done = true; } });
            t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal; t.Start();
        }

        public void Run(List<Item> all, Store store)
        {
            var sizes = all.Where(i => i.Size > 0 && i.Status != Status.Gone).GroupBy(i => i.Size).Where(g => g.Count() > 1).OrderByDescending(g => g.Key).ToList();
            total = sizes.Sum(g => g.Key * g.Count());
            long past = 0; foreach (var g in sizes)
            {
                // A quick look at the start and end rules most of them out before a full read.
                var maybe = g.GroupBy(i => store.Hash(i) != null ? "known" : Stop ? null : Ends(i)).ToList(); if (Stop) return;
                var known = maybe.Where(m => m.Key == "known").SelectMany(m => m).ToList();
                var rest = maybe.Where(m => m.Key != "known" && m.Key != null).SelectMany(m => (m.Count() > 1 || known.Count > 0) ? m.ToList() : new List<Item>()).ToList();
                var same = new Dictionary<string, List<Item>>();
                foreach (var i in known.Concat(rest))
                {
                    if (Stop) return; Polite.Work(!Front);
                    string h = store.Hash(i);
                    if (h == null) { h = Full(i); if (h == null) continue; store.SetHash(i, h); }
                    List<Item> l; if (!same.TryGetValue(h, out l)) same[h] = l = new List<Item>();
                    l.Add(i);
                }
                foreach (var l in same.Values.Where(x => x.Count > 1))
                {
                    var o = l.OrderBy(i => i.Status == Status.Keep ? 0 : 1).ThenBy(i => i.Written).ThenBy(i => i.Path.Length).ThenBy(i => i.Path).ToList(); lock (Groups) Groups.Add(o);
                }
                past += g.Key * g.Count(); Interlocked.Exchange(ref read, past);
            }
        }

        static FileStream Open(string p, FileOptions o) { return new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, o); }

        string Ends(Item i)
        {
            try
            {
                using (var f = Open(i.Path, FileOptions.RandomAccess)) using (var sha = new SHA256Cng())
                {
                    Polite.Work(!Front); Polite.Read(f, !Front); if (f.Length != i.Size) return null;
                    var b = new byte[1 << 17]; int n = Fill(f, b, 0, 1 << 16);
                    if (f.Length > 1 << 17) f.Seek(-(1 << 16), SeekOrigin.End);
                    n += Fill(f, b, n, 1 << 16);
                    return Convert.ToBase64String(sha.ComputeHash(b, 0, n));
                }
            }
            catch (Exception) { return null; }      // a file that can't be read is only left out
        }
        static int Fill(Stream f, byte[] b, int at, int want) { int n = 0, r; while (n < want && (r = f.Read(b, at + n, want - n)) > 0) n += r; return n; }

        string Full(Item i)
        {
            try
            {
                using (var f = Open(i.Path, FileOptions.SequentialScan)) using (var sha = new SHA256Cng())
                {
                    var b = new byte[1 << 20]; int r; long n = 0; bool quiet = !Front; Polite.Read(f, quiet);
                    while ((r = f.Read(b, 0, b.Length)) > 0) { if (Stop) return null; if (quiet == Front) { quiet = !quiet; Polite.Read(f, quiet); Polite.Work(quiet); } sha.TransformBlock(b, 0, r, null, 0); n += r; Interlocked.Add(ref read, r); }
                    sha.TransformFinalBlock(b, 0, 0);
                    return n == i.Size ? Convert.ToBase64String(sha.Hash) : null;
                }
            }
            catch (Exception) { return null; }      // a file that can't be read is only left out
        }

        /// <summary>The groups as they are now: a file may have been kept, moved or cleared since the check. A kept one comes first.</summary>
        public static List<List<Item>> Now(IEnumerable<List<Item>> groups)
        {
            return groups.Select(g => g.Where(i => i.Status != Status.Gone && !i.Missing).OrderBy(i => i.Status == Status.Keep ? 0 : 1).ToList()).Where(g => g.Count > 1).ToList();
        }
        /// <summary>Extras, but only while a file that stays is still there unchanged. Looked up on the disk, so ask only when something is about to be binned.</summary>
        public static List<Item> Sure(List<Item> group)
        {
            var ex = Extras(group); return group.Any(i => i.Status != Status.Bin && i.Status != Status.Gone && !ex.Contains(i) && There(i)) ? ex : new List<Item>();
        }
        static bool There(Item i)
        {
            try { var f = new FileInfo(i.Path); return f.Exists && f.Length == i.Size && Store.Same(f.LastWriteTimeUtc, i.Written); } catch (Exception) { return false; }
        }

        /// <summary>What can go: everything but one. If one is already in the Bin, another copy is the one that stays.</summary>
        public static List<Item> Extras(List<Item> group)
        {
            var here = group.Where(i => i.Status != Status.Bin && i.Status != Status.Gone).ToList();
            return here.Skip(1).Where(i => i.Status != Status.Keep).ToList();
        }
    }
}
