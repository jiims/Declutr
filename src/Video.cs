// Plays videos with Media Foundation, which every Windows 10 and 11 has. (WPF's own player needs the old Windows Media Player, which some PCs lack.)
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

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
                if (start) player.Play(); else player.Pause();
            }
            else if (type == 3) { if (again) Jump(); else busy = false; }      // got there
            else if (type == 11) { busy = again = false; Position = TimeSpan.Zero; player.Play(); }      // ended: go round again
        }

        TimeSpan Read(bool now)
        {
            if (player == null) return TimeSpan.Zero; var p = new Prop(); Guid g = Guid.Empty;
            int hr = now ? player.GetPosition(ref g, out p) : player.GetDuration(ref g, out p); return hr == 0 ? TimeSpan.FromTicks(p.Value) : TimeSpan.Zero;
        }
        public TimeSpan Position
        {
            get { return busy && Environment.TickCount - since < 4000 ? target : Read(true); }
            set { if (player == null) return; target = value < TimeSpan.Zero ? TimeSpan.Zero : value; if (busy && Environment.TickCount - since < 4000) again = true; else Jump(); }
        }
        // Dragging asks for many places in a row. Only one jump runs at a time, and the last one asked for always comes next.
        bool busy, again; int since; TimeSpan target;
        void Jump() { again = false; since = Environment.TickCount; var p = new Prop { Kind = 20, Value = target.Ticks }; Guid g = Guid.Empty; busy = player.SetPosition(ref g, ref p) == 0; }
        public bool Muted { set { muted = value; if (player != null) player.SetMute(value); } }
        /// <summary>1 to 100.</summary>
        public int Volume { get { float v = 0; if (player != null) player.GetVolume(out v); return (int)Math.Round(v * 100); } set { volume = value; if (player != null) player.SetVolume(value / 100f); } }
        public void Play() { if (player != null) player.Play(); }
        public void Pause() { if (player != null) player.Pause(); }
        public void Close()
        {
            closed = true; if (player == null) return; var p = player; player = null;
            p.Shutdown(); Marshal.ReleaseComObject(p);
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
}
