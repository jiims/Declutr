// Plays videos with Media Foundation, which every Windows 10 and 11 has. (WPF's own player needs the old Windows Media Player, which some PCs lack.)
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Declutr
{
    /// <summary>A small window of its own that the video is drawn in. It can't tilt, so the card hides it while it moves.</summary>
    class Video : HwndHost
    {
        readonly string path; readonly bool start; bool muted; int volume; IntPtr hwnd; IPlayer player; Events events; bool closed;
        public event Action Ready, Failed;
        public int W { get; private set; }
        public int H { get; private set; }
        public TimeSpan Length { get; private set; }

        public Video(string path, bool muted, int volume, bool start) { this.path = path; this.volume = volume; this.muted = muted; this.start = start; IsHitTestVisible = false; Focusable = false; }

        protected override HandleRef BuildWindowCore(HandleRef parent)
        {
            hwnd = CreateWindowEx(0, "static", "", 0x40000000 | 0x02000000 | 0x04000000, 0, 0, 10, 10, parent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            events = new Events(this);
            Dispatcher.BeginInvoke(new Action(Begin));
            return new HandleRef(this, hwnd);
        }
        void Begin()
        {
            if (closed) return;
            int hr; try { hr = MFPCreateMediaPlayer(path, false, 0, events, hwnd, out player); } catch (DllNotFoundException) { hr = -1; }
            if (hr != 0) Fail();
        }
        void Fail() { if (closed) return; Close(); if (Failed != null) Failed(); }

        void On(int type, int hr)
        {
            if (closed || player == null) return;
            if (hr < 0 && type != 3 || type == 10) { Fail(); return; }
            if (type == 6 && W == 0)              // the file is open
            {
                SizeI a, b; if (player.GetNativeVideoSize(out a, out b) != 0 || a.W == 0) { Fail(); return; }
                bool wide = b.W > 0 && b.H > 0; W = wide ? b.W : a.W; H = wide ? b.H : a.H;
                Length = Read(false); player.SetMute(muted); player.SetVolume(volume / 100f);
                if (Ready != null) Ready();
                playing = start; if (start) Run(); else player.Pause();
            }
            else if (type == 3) Landed();
            else if (type == 11) { busy = again = false; there = false; if (held) return; Position = TimeSpan.Zero; Run(); }      // ended: go round again
        }

        TimeSpan Read(bool now)
        {
            if (player == null) return TimeSpan.Zero; var p = new Prop(); Guid g = Guid.Empty;
            int hr = now ? player.GetPosition(ref g, out p) : player.GetDuration(ref g, out p); return hr == 0 ? TimeSpan.FromTicks(p.Value) : TimeSpan.Zero;
        }
        public TimeSpan Position
        {
            get { return held || busy && Environment.TickCount - since < 4000 ? target : Read(true); }
            set { Ask(value, true); }
        }

        // A video can only be drawn from a full picture on, and those can be seconds apart. Getting to a place far behind one takes long in a big video,
        // so dragging shows the full picture before each place at once, and the exact place follows when the mouse rests or lets go.
        // Only one jump runs at a time, and the last one asked for always comes next.
        bool busy, again, exact, held, strict, there, known, playing = true; int since, turn; TimeSpan target, aim; double speed = 5; long full = -1; Fulls fulls; DispatcherTimer rest;
        /// <summary>How many jumps have arrived, and where the last one went.</summary>
        public int Jumps { get; private set; }
        public TimeSpan Aim { get { return aim; } }
        void Ask(TimeSpan t, bool exactly) { if (player == null) return; target = t < TimeSpan.Zero ? TimeSpan.Zero : t; exact = exactly; if (rest != null) rest.Stop(); if (busy && Environment.TickCount - since < 4000) again = true; else Jump(); }
        /// <summary>For every move of a drag. The video stands still until Release.</summary>
        public void Scrub(TimeSpan t) { if (player == null) return; if (!held) { held = true; player.Pause(); } Ask(t, false); }
        /// <summary>The drag is over. Close enough is fine for the timeline, but not for picking where a clip ends.</summary>
        public void Release(bool exactly) { if (!held) return; held = false; strict = exactly; if (player != null && !busy) Settle(); }
        void Jump()
        {
            again = false; busy = true; since = Environment.TickCount; int mine = ++turn; if (exact) { full = -1; Go(target); return; }
            var t = target; if (fulls == null) fulls = new Fulls(path); var f = fulls;
            System.Threading.ThreadPool.QueueUserWorkItem(x =>
            {
                long at = f.Before(t.Ticks + 1000000);      // a little further, as the place asked for can be a hair before the full picture that is meant
                Dispatcher.BeginInvoke(new Action(() => { if (player == null || mine != turn) return; bool same = there && at == full; full = at; var start = TimeSpan.FromTicks(at + 10000);
                    // Light videos can show the place itself in no time. How light one is shows after the first such jump. A short video can have just one full picture, so there it is worth more.
                    bool near = at < 0 || at <= t.Ticks && (known ? speed > 6 && Behind(t) / speed < (same && Length.TotalSeconds < 60 ? 1 : 0.1) : same && Length.TotalSeconds < 60 && Behind(t) < 1.5); Go(near ? t : start);
                }));
            });
        }
        double Behind(TimeSpan t) { return TimeSpan.FromTicks(t.Ticks - full).TotalSeconds; }
        void Go(TimeSpan t)
        {
            if (there && t == aim) { Arrived(); return; }      // asking for the picture that is already there can take Windows a second
            there = false; aim = t; since = Environment.TickCount; var p = new Prop { Kind = 20, Value = t.Ticks }; Guid g = Guid.Empty; busy = player.SetPosition(ref g, ref p) == 0; if (!busy && !held && playing) Run();
        }
        void Landed()
        {
            if (!busy || there) return; there = true; Jumps++; int took = Environment.TickCount - since; if (full >= 0 && Behind(aim) > 0.3) { known = true; speed = Math.Max(0.5, Behind(aim) / Math.Max(0.015, (took - 30) / 1000.0)); }
            Arrived();
        }
        void Arrived()
        {
            if (again) { Jump(); return; } busy = false; if (!held) { Settle(); return; }
            if (rest == null) { rest = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) }; rest.Tick += (s, e) => { rest.Stop(); if (held && !busy && player != null && Off > 0.05 && Behind(target) / speed < 0.4) Finish(); }; } rest.Stop(); rest.Start();
        }
        double Off { get { return exact ? 0 : (target - aim).TotalSeconds; } }
        void Settle() { if (rest != null) rest.Stop(); if (Off > 0.05 && (strict || Behind(target) / speed < 0.6 || Off > Length.TotalSeconds / 300)) Finish(); else if (playing) Run(); }
        /// <summary>From the full picture to the place itself.</summary>
        void Finish() { long f = full; exact = true; again = false; busy = true; turn++; full = f; Go(target); }

        public bool Muted { set { muted = value; if (player != null) player.SetMute(value); } }
        /// <summary>1 to 100.</summary>
        public int Volume { get { float v = 0; if (player != null) player.GetVolume(out v); return (int)Math.Round(v * 100); } set { volume = value; if (player != null) player.SetVolume(value / 100f); } }
        public void Play() { playing = true; if (player != null && !held) Run(); }
        void Run() { there = false; player.Play(); }
        public void Pause() { playing = false; if (player != null) player.Pause(); }
        public void Close()
        {
            closed = true; if (player == null) return; var p = player; player = null;
            p.Shutdown(); Marshal.ReleaseComObject(p); if (rest != null) rest.Stop(); if (fulls != null) fulls.Close();
        }

        protected override void DestroyWindowCore(HandleRef h) { Close(); DestroyWindow(h.Handle); }
        protected override void OnWindowPositionChanged(Rect r)
        {
            base.OnWindowPositionChanged(r);
            var s = PresentationSource.FromVisual(this); double k = s == null ? 1 : s.CompositionTarget.TransformToDevice.M11; int c = (int)(44 * k);
            SetWindowRgn(hwnd, CreateRoundRectRgn(0, 0, (int)r.Width + 1, (int)r.Height + 1, c, c), true);
            if (player != null) player.UpdateVideo();
        }
        protected override IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x84) { handled = true; return new IntPtr(-1); }          // the mouse goes to the card underneath
            if (msg == 0x0F && player != null) player.UpdateVideo();
            return base.WndProc(h, msg, w, l, ref handled);
        }

        [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
        class Events : IPlayerCallback
        {
            readonly Video v; public Events(Video v) { this.v = v; }
            public void OnMediaPlayerEvent(IntPtr e)
            {
                int type = Marshal.ReadInt32(e), hr = Marshal.ReadInt32(e, 4);
                v.Dispatcher.BeginInvoke(new Action(() => v.On(type, hr)));
            }
        }

        [StructLayout(LayoutKind.Sequential)] public struct SizeI { public int W, H; }
        [StructLayout(LayoutKind.Explicit, Size = 24)] public struct Prop { [FieldOffset(0)] public ushort Kind; [FieldOffset(8)] public long Value; }
        [ComImport, ComVisible(true), Guid("766C8FFB-5FDB-4fea-A28D-B912996F51BD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPlayerCallback { [PreserveSig] void OnMediaPlayerEvent(IntPtr e); }
        [ComImport, Guid("A714590A-58AF-430a-85BF-44F5EC838D85"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPlayer
        {
            [PreserveSig] int Play(); [PreserveSig] int Pause(); [PreserveSig] int Stop(); [PreserveSig] int FrameStep();
            [PreserveSig] int SetPosition(ref Guid kind, ref Prop p); [PreserveSig] int GetPosition(ref Guid kind, out Prop p); [PreserveSig] int GetDuration(ref Guid kind, out Prop p);
            [PreserveSig] int SetRate(float r); [PreserveSig] int GetRate(out float r); [PreserveSig] int GetSupportedRates(bool f, out float a, out float b); [PreserveSig] int GetState(out int s);
            [PreserveSig] int CreateMediaItemFromURL([MarshalAs(UnmanagedType.LPWStr)] string u, bool sync, IntPtr d, out IntPtr i); [PreserveSig] int CreateMediaItemFromObject(IntPtr o, bool sync, IntPtr d, out IntPtr i);
            [PreserveSig] int SetMediaItem(IntPtr i); [PreserveSig] int ClearMediaItem(); [PreserveSig] int GetMediaItem(out IntPtr i);
            [PreserveSig] int GetVolume(out float v); [PreserveSig] int SetVolume(float v); [PreserveSig] int GetBalance(out float v); [PreserveSig] int SetBalance(float v);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m);
            [PreserveSig] int GetNativeVideoSize(out SizeI v, out SizeI ar); [PreserveSig] int GetIdealVideoSize(out SizeI a, out SizeI b);
            [PreserveSig] int SetVideoSourceRect(IntPtr r); [PreserveSig] int GetVideoSourceRect(IntPtr r); [PreserveSig] int SetAspectRatioMode(int m); [PreserveSig] int GetAspectRatioMode(out int m);
            [PreserveSig] int GetVideoWindow(out IntPtr h); [PreserveSig] int UpdateVideo(); [PreserveSig] int SetBorderColor(int c); [PreserveSig] int GetBorderColor(out int c);
            [PreserveSig] int InsertEffect(IntPtr e, bool o); [PreserveSig] int RemoveEffect(IntPtr e); [PreserveSig] int RemoveAllEffects(); [PreserveSig] int Shutdown();
        }
        [DllImport("mfplay.dll", CharSet = CharSet.Unicode)] static extern int MFPCreateMediaPlayer(string url, [MarshalAs(UnmanagedType.Bool)] bool start, int options, IPlayerCallback cb, IntPtr hwnd, out IPlayer p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr r, bool draw);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int a, int b, int c, int d, int w, int h);
    }

    /// <summary>Finds the full pictures of a video with Windows' own reader, so it works for every kind of video that plays. It only reads.</summary>
    class Fulls
    {
        readonly object one = new object(); readonly string path; IReader reader; bool tried, up, closed;
        public Fulls(string path) { this.path = path; }
        /// <summary>When the last full picture at or before this time is shown, or -1 if that can't be told.</summary>
        public long Before(long ticks)
        {
            lock (one)
            {
                if (closed) return -1;
                if (!tried)
                {
                    tried = true; try { up = MFStartup(0x20070, 1) == 0; if (!up || MFCreateSourceReaderFromURL(path, IntPtr.Zero, out reader) != 0) reader = null; } catch (DllNotFoundException) { reader = null; }
                    if (reader != null) { reader.SetStreamSelection(-2, false); if (reader.SetStreamSelection(Film, true) != 0) Free(); }
                }
                if (reader == null) return -1; var g = Guid.Empty; var p = new Video.Prop { Kind = 20, Value = Math.Max(0, ticks) }; if (reader.SetCurrentPosition(ref g, ref p) != 0) return -1;
                for (int n = 0; n < 5; n++)
                {
                    int stream, flags; long at; IntPtr sample; if (reader.ReadSample(Film, 0, out stream, out flags, out at, out sample) != 0) return -1;
                    if (sample != IntPtr.Zero) { Marshal.Release(sample); return at > ticks ? -1 : at; } if ((flags & 3) != 0) return -1;
                }
                return -1;
            }
        }
        void Free() { if (reader != null) Marshal.ReleaseComObject(reader); reader = null; }
        /// <summary>Lets go of the file, so that it can be moved or binned.</summary>
        public void Close() { lock (one) { closed = true; Free(); if (up) MFShutdown(); up = false; } }

        const int Film = -4;      // the first video stream
        [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IReader
        {
            [PreserveSig] int GetStreamSelection(int s, [MarshalAs(UnmanagedType.Bool)] out bool on); [PreserveSig] int SetStreamSelection(int s, [MarshalAs(UnmanagedType.Bool)] bool on); [PreserveSig] int GetNativeMediaType(int s, int n, out IntPtr t);
            [PreserveSig] int GetCurrentMediaType(int s, out IntPtr t); [PreserveSig] int SetCurrentMediaType(int s, IntPtr r, IntPtr t); [PreserveSig] int SetCurrentPosition(ref Guid kind, ref Video.Prop p);
            [PreserveSig] int ReadSample(int s, int control, out int stream, out int flags, out long at, out IntPtr sample);
        }
        [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] static extern int MFShutdown();
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string url, IntPtr options, out IReader r);
    }
}
