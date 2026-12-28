// Plays moving GIFs. Windows' own picture reader puts the frames together; only one frame at a time is kept in memory.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Declutr
{
    class Gif
    {
        const int Most = 200 << 20;
        volatile bool stop; readonly ManualResetEventSlim go;
        readonly string path; readonly Action<BitmapSource> show; readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        WriteableBitmap screen;

        /// <summary>"show" gets a picture that keeps moving by itself. It isn't called for a GIF with a single frame or a broken one.</summary>
        public Gif(string path, bool start, Action<BitmapSource> show)
        {
            this.path = path; this.show = show; go = new ManualResetEventSlim(start);
            var t = new Thread(Run); t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal; t.Start();
        }
        public bool Paused { get { return !go.IsSet; } set { if (value) go.Reset(); else go.Set(); } }
        public void Stop() { stop = true; go.Set(); }

        void Run()
        {
            try
            {
                // Read in one go, so the file is free to be moved while it plays.
                byte[] all; using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { if (f.Length > Most) return; all = new byte[f.Length]; int n = 0, r; while (n < all.Length && (r = f.Read(all, n, all.Length - n)) > 0) n += r; }
                using (var m = new MemoryStream(all)) using (var img = System.Drawing.Image.FromStream(m)) Play(img);
            }
            catch (Exception) { }       // a broken GIF simply stands still
        }

        void Play(System.Drawing.Image img)
        {
            int count = img.GetFrameCount(FrameDimension.Time), w = img.Width, h = img.Height; if (count < 2) return;
            var wait = new int[count]; byte[] times = null; foreach (var p in img.PropertyItems) if (p.Id == 0x5100) times = p.Value;
            // Browsers play frames that ask for less than 2 hundredths of a second at 10 a second, and people make GIFs to look right there.
            for (int n = 0; n < count; n++) { int t = times != null && times.Length >= n * 4 + 4 ? BitConverter.ToInt32(times, n * 4) : 0; wait[n] = t < 2 ? 100 : t * 10; }
            var box = new Rectangle(0, 0, w, h); var clock = new Stopwatch();
            using (var full = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb)) using (var g = Graphics.FromImage(full))
            {
                g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                for (int n = 0; ; n = (n + 1) % count)
                {
                    go.Wait(); if (stop) return; clock.Restart();
                    img.SelectActiveFrame(FrameDimension.Time, n); g.DrawImage(img, box, 0, 0, w, h, GraphicsUnit.Pixel);
                    var d = full.LockBits(box, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    try
                    {
                        ui.Invoke(DispatcherPriority.Background, new Action(() =>
                        {
                            if (stop) return; bool first = screen == null; if (first) screen = new WriteableBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32, null);
                            screen.WritePixels(new Int32Rect(0, 0, w, h), d.Scan0, d.Stride * h, d.Stride); if (first) show(screen);
                        }));
                    }
                    finally { full.UnlockBits(d); }
                    int left = wait[n] - (int)clock.ElapsedMilliseconds; while (left > 0 && !stop) { Thread.Sleep(Math.Min(left, 50)); left = wait[n] - (int)clock.ElapsedMilliseconds; }
                }
            }
        }
    }
}
