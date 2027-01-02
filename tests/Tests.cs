// Run with test.bat. Works only on dummy files that it is given.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Declutr
{
    static class Tests
    {
        static int bad; static string shots;
        static void Is(bool ok, string what) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); if (!ok) bad++; }
        static void Pump(int ms) { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (s, e) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
        static void Shot(MainWindow w, string name)
        {
            var c = (FrameworkElement)w.Content; var all = new Rect(0, 0, c.ActualWidth, c.ActualHeight); var r = new RenderTargetBitmap((int)all.Width, (int)all.Height, 96, 96, PixelFormats.Pbgra32); var v = new DrawingVisual();
            using (var d = v.RenderOpen()) { d.DrawRectangle(w.Background, null, all); d.DrawRectangle(new VisualBrush(c) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = all, Stretch = Stretch.None }, null, all); }
            r.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(r)); using (var f = File.Create(Path.Combine(shots, name + ".png"))) e.Save(f);
        }
        static int Speed(string root, string data)
        {
            var t = System.Diagnostics.Stopwatch.StartNew(); var st = new Store(Path.Combine(data, "speed")); var all = ScanAll(root, st); Console.WriteLine("      scanned " + all.Count + " in " + t.ElapsedMilliseconds + " ms");
            foreach (var i in all) st.Set(i, Status.Keep); st.Dispose(); t.Restart(); st = new Store(Path.Combine(data, "speed")); Console.WriteLine("      read back " + st.Since(DateTime.MinValue).Swipes + " choices in " + t.ElapsedMilliseconds + " ms"); st.Dispose();
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var w = new MainWindow(Path.Combine(data, "speedui"), null) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false }; w.Settings.Welcomed = true; w.Show(); w.Open(root);
            while (!w.Scan.Done || w.Items().Count() < all.Count) Pump(100);
            t.Restart(); w.Home(); Pump(1); long home = t.ElapsedMilliseconds; t.Restart(); var d = Start(w, i => true, "All"); Pump(1); long deck = t.ElapsedMilliseconds; t.Restart(); for (int n = 0; n < 50; n++) { d.Press(n % 2 == 0 ? Key.Left : Key.Right, false, false); Pump(1); } long swipe = t.ElapsedMilliseconds / 50;
            Console.WriteLine("      start page " + home + " ms, swipe page " + deck + " ms, each swipe " + swipe + " ms"); Is(home < 1500 && deck < 1500 && swipe < 100, "stays quick with " + all.Count + " files");
            t.Restart(); Browse(w, "All", i => true); w.UpdateLayout(); long open = t.ElapsedMilliseconds; Pump(200); var g = w.Tiles; Is(g.List.Count >= all.Count - 60 && g.Built > 0 && g.Built < 200, "the grid holds " + g.List.Count + " files but builds only " + g.Built);
            t.Restart(); for (int n = 1; n <= 40; n++) { g.ScrollToVerticalOffset(g.ScrollableHeight * n / 40); g.UpdateLayout(); Pump(1); } long scroll = t.ElapsedMilliseconds / 40; g.ScrollToVerticalOffset(g.ScrollableHeight / 2); g.UpdateLayout(); var mid = g.First; t.Restart(); for (int n = 0; n < 30; n++) { g.Size = 90 + n * 11; Pump(1); } long slide = t.ElapsedMilliseconds / 30;
            Is(Math.Abs(g.List.IndexOf(g.First) - g.List.IndexOf(mid)) < g.Columns, "changing the size keeps your place"); Console.WriteLine("      grid opens in " + open + " ms, each jump " + scroll + " ms, each step of the slider " + slide + " ms"); Is(open < 1500 && scroll < 100 && slide < 150, "the grid stays quick"); w.Close(); return bad;
        }
        /// <summary>Opening a folder starts both checks by itself, and swiping doesn't notice them.</summary>
        static int Ahead(string root, string data)
        {
            var big = new byte[1 << 20]; new Random(5).NextBytes(big); string films = Path.Combine(root, "Films"); Directory.CreateDirectory(films); for (int n = 0; n < 4; n++) using (var f = File.Create(Path.Combine(films, "film " + n + ".mp4"))) for (int k = 0; k < 400; k++) f.Write(big, 0, big.Length);
            using (var f = new FileStream(Path.Combine(films, "film 0.mp4"), FileMode.Open)) Is(Polite.Read(f, true) && Polite.Read(f, false), "Windows takes the wish to read politely");
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; var w = new MainWindow(Path.Combine(data, "ahead"), null) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false }; w.Settings.Muted = true; w.Settings.Welcomed = true; w.Show(); w.Open(root);
            while (w.Copies == null) Pump(10); Is(w.Similar != null, "opening a folder starts both checks"); int during = 0; double worst = 0, sum = 0; var t = new System.Diagnostics.Stopwatch();
            var d = Start(w, i => !i.Video, "Photos"); Func<double> swipe = () => { t.Restart(); d.Press(Key.Right, false, false); while (d.Showing == null || d.Showing.Shown == null) { Pump(5); if (t.ElapsedMilliseconds > 5000) break; } return t.ElapsedMilliseconds; }; swipe();
            while (!w.Similar.Done && during < 40) { double ms = swipe(); if (w.Similar.Done) break; during++; sum += ms; worst = Math.Max(worst, ms); Pump(150); }
            for (int n = 0; !w.Similar.Done && n < 1200; n++) Pump(100); Is(w.Copies.Done && w.Similar.Done && w.Copies.Groups.Any(g => g.Count == 4 && g[0].Name.StartsWith("film")) && w.Similar.Groups.Count > 0, "both finish while their pages stay closed");
            double worst2 = 0, sum2 = 0; for (int n = 0; n < 20; n++) { double ms = swipe(); sum2 += ms; worst2 = Math.Max(worst2, ms); Pump(150); }
            Console.WriteLine("      next picture while checking: " + (sum / Math.Max(1, during)).ToString("0") + " ms, longest " + worst + " (" + during + " swipes). With nothing going on: " + (sum2 / 20).ToString("0") + " ms, longest " + worst2); Is(during > 0 && sum / during < sum2 / 20 + 120, "swiping stays quick meanwhile");
            Func<string, bool> says = s => All<System.Windows.Controls.TextBlock>(w).Any(x => x.IsVisible && x.Text.Contains(s)); w.Home(); Pump(200); Press(w, "Exact copies"); Pump(1); Is(says("of the same file") && !says("Comparing"), "Exact copies is ready at once"); Shot(w, "95-copies");
            var g4 = w.Copies.Groups.First(g => g.Count == 4 && g[0].Name.StartsWith("film")); File.Delete(g4[0].Path); Is(Copies.Sure(g4).Count == 0 && Copies.Extras(g4).Count == 3, "nothing is binned when the one that would stay is gone");
            w.Store.Set(g4[0], Status.Gone); w.Store.Set(g4[2], Status.Keep); var now = Copies.Now(w.Copies.Groups).First(g => g[0].Name.StartsWith("film")); Is(now.Count == 3 && now[0] == g4[2] && Copies.Sure(now).Count == 2, "the list follows what happened since: gone ones are left out, a kept one comes first");
            w.Home(); Pump(200); Press(w, "Similar photos"); Pump(1); Is(!says("Looking at your photos"), "Similar photos too"); Shot(w, "96-similar");
            w.Open(films); Pump(1500); var was = w.Copies; w.Open(root); Is(was.Stop && w.Copies == null, "another folder stops the old checks"); while (!Find(w, "Exact copies")) Pump(1); for (int n = 0; n < 100 && !(w.Copies != null && w.Copies.Done && says("of the same file")); n++) Pump(50); Is(says("of the same file") && w.Copies.Front, "opening the page straight away works, and hurries"); w.Close(); Pump(200); Console.WriteLine(bad == 0 ? "ALL GOOD" : bad + " FAILED"); return bad;
        }
        /// <summary>The longest time the window didn't answer while this ran, and how long it all took.</summary>
        static long Stall(string what, Action go)
        {
            var ui = Dispatcher.CurrentDispatcher; long worst = 0; bool on = true; var all = System.Diagnostics.Stopwatch.StartNew(); var gaps = new List<long>();
            var th = new System.Threading.Thread(() => { while (on) { var t = System.Diagnostics.Stopwatch.StartNew(); ui.Invoke(DispatcherPriority.Input, new Action(() => { })); gaps.Add(t.ElapsedMilliseconds); System.Threading.Thread.Sleep(4); } }) { IsBackground = true }; th.Start();
            go(); on = false; while (th.IsAlive) Pump(5); worst = gaps.Max(); Console.WriteLine("      " + what + ": " + all.ElapsedMilliseconds + " ms, longest freeze " + worst + " ms, " + (System.Diagnostics.Process.GetCurrentProcess().WorkingSet64 >> 20) + " MB"); return worst;
        }
        static int Full(string root, string data)
        {
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var w = new MainWindow(Path.Combine(data, "full"), null) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false }; w.Settings.Welcomed = true; w.Show(); w.Open(root); while (!w.Scan.Done) Pump(50); Pump(800);
            var all = w.Items().ToList(); int n = 0; foreach (var i in all) if (n++ % 10 != 0) w.Store.Set(i, Status.Bin); Func<int> built = () => All<System.Windows.Controls.Button>(w).Count(b => b.Content is System.Windows.Controls.TextBlock && ((System.Windows.Controls.TextBlock)b.Content).Text == "Take back");
            Stall("open the Bin with " + (all.Count - all.Count / 10) + " files", () => { w.ShowBin(); Pump(30); }); int rows = built(); Console.WriteLine("      rows built: " + rows); Is(rows > 0 && rows < 60, "the Bin builds only the rows you can see");
            var v = All<System.Windows.Controls.ScrollViewer>(w).First(x => x.ScrollableHeight > 0);
            Is(Stall("scroll through it", () => { for (int k = 1; k <= 60; k++) { v.ScrollToVerticalOffset(v.ScrollableHeight * k / 60); Pump(30); } }) < 150, "the Bin scrolls without freezing");
            v.ScrollToVerticalOffset(0); Pump(300); Is(Stall("take ten back", () => { for (int k = 0; k < 10; k++) { Press(w, "Take back"); Pump(10); } }) < 150, "taking back is quick");
            Stall("start page", () => { w.Home(); Pump(300); }); var d = Start(w, i => true, "All"); Pump(1500); Is(Stall("50 swipes", () => { for (int k = 0; k < 50; k++) { d.Press(Key.Left, false, false); Pump(120); } }) < 150, "swiping doesn't freeze");
            Stall("open the grid", () => { Browse(w, "All", i => true); Pump(1500); }); Is(Stall("scroll the grid", () => { for (int k = 1; k <= 60; k++) { w.Tiles.ScrollToVerticalOffset(w.Tiles.ScrollableHeight * k / 60); Pump(30); } }) < 150, "the grid scrolls without freezing");
            w.Close(); if (bad == 0) Console.WriteLine("ALL GOOD"); return bad;
        }
        /// <summary>One Bin for every folder that was ever opened.</summary>
        static int BinPage(string root, string data)
        {
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; Func<string, string> at = f => Path.Combine(root, f);
            var w = new MainWindow(Path.Combine(data, "bin"), null) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false }; w.Settings.Muted = true; w.Settings.Theme = "light"; w.Paint(); w.Settings.Welcomed = true; w.Show();
            Func<int> rows = () => All<System.Windows.Controls.Button>(w).Count(b => b.Content is System.Windows.Controls.TextBlock && ((System.Windows.Controls.TextBlock)b.Content).Text == "Take back"); Func<string, bool> says = x => All<System.Windows.Controls.TextBlock>(w).Any(t => t.Text.Contains(x));
            w.Open(at("Trips")); Pump(1000); var trips = w.Items().ToList(); foreach (var i in trips) w.Store.Set(i, Status.Bin);
            w.Open(at("Burst")); Pump(1000); var burst = w.Items().Take(2).ToList(); foreach (var i in burst) w.Store.Set(i, Status.Bin); w.Home(); Pump(200);
            Is(trips.Count == 3 && w.Binned().Count == 5, "another folder doesn't empty the Bin"); Is(w.Items().All(i => i.Folder.EndsWith("Burst")), "and its files don't turn up anywhere else"); Shot(w, "60-home");
            w.ShowBin(); Pump(900); Is(rows() == 5 && says("3 from other folders"), "the Bin shows them all, and says how many are from other folders"); Shot(w, "61-bin");
            Press(w, "Only the open folder: 2"); Pump(300); Is(rows() == 2, "or only the open folder's"); Press(w, "Empty the Bin"); Pump(200); Is(says("only this folder's part") && says("2 files"), "the question says so"); string sent = null; w.Emptied = x => sent = x; w.Yes(); for (int n = 0; n < 100 && sent == null; n++) Pump(50); Pump(200);
            Is(burst.All(i => !File.Exists(i.Path)) && trips.All(i => File.Exists(i.Path)) && w.Binned().Count == 3, "and nothing else goes"); Is(rows() == 3 && says("all from other folders"), "the rest still waits in the Bin");
            Press(w, "Take back"); Pump(100); Is(rows() == 2 && w.Binned().Count == 2, "one from another folder can be taken back"); w.Open(at("Trips")); Pump(1000); Is(w.Items().Count(i => i.Status == Status.None) == 1 && w.Binned().Count == 2, "and is unsorted again in its own folder");
            w.Open(root); Pump(1500); Is(w.Binned().Count == 2 && w.Binned().Distinct().Count() == 2 && w.Binned().Select(i => i.Path.ToLower()).Distinct().Count() == 2, "nothing is there twice when the folder above is open"); w.ShowBin(); Pump(400); Is(rows() == 2 && !says("other folders"), "and there is nothing to choose then");
            char free = "QXYWVU".First(c => !Directory.Exists(c + ":\\")); w.Store.Set(new Item { Path = free + ":\\gone\\a.jpg", Size = 5, Written = DateTime.UtcNow }, Status.Bin);
            var two = w.Binned(); File.SetLastWriteTimeUtc(two[0].Path, DateTime.UtcNow.AddDays(-9)); w.Open(at("Burst")); Pump(1000); w.ShowBin(); Pump(300); Is(w.Binned().Count == 1 && w.Binned()[0].Path.Equals(two[1].Path, StringComparison.OrdinalIgnoreCase), "a file that changed since isn't binned any more"); Is(says("1 file more is on a drive that isn't connected"), "a drive that isn't connected is mentioned");
            w.Settings.Skip.Add("Trips"); w.Open(at("Burst")); Pump(800); Is(w.Binned().Count == 0, "folders you left out stay out of it"); w.Settings.Skip.Clear(); w.Open(at("Burst")); Pump(800);
            var last = w.Binned()[0]; w.ShowBin(); Pump(200); Press(w, "Empty the Bin"); Pump(200); Is(says("from 1 folder, none of them in the folder you have open") && File.Exists(last.Path), "emptying asks first, and says the files are somewhere else"); Shot(w, "62-ask"); sent = null; w.Yes(); for (int n = 0; n < 100 && sent == null; n++) Pump(50); Is(!File.Exists(last.Path) && File.Exists(two[0].Path) && w.Binned().Count == 0, "then it goes, and the changed file stays");
            File.WriteAllLines(Path.Combine(data, "sent.txt"), burst.Select(i => i.Path).Concat(new[] { last.Path })); w.Close(); Console.WriteLine(bad == 0 ? "ALL GOOD" : bad + " FAILED"); return bad;
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PrintWindow(IntPtr w, IntPtr dc, int how);
        /// <summary>The middle of the window as Windows draws it, with the video in it.</summary>
        static byte[] Seen(Window w)
        {
            using (var b = new System.Drawing.Bitmap((int)w.ActualWidth, (int)w.ActualHeight)) using (var g = System.Drawing.Graphics.FromImage(b))
            {
                var dc = g.GetHdc(); bool ok = PrintWindow(new System.Windows.Interop.WindowInteropHelper(w).Handle, dc, 2); g.ReleaseHdc(dc); if (!ok) return new byte[0];
                var m = new List<byte>(); for (int y = b.Height / 4; y < b.Height / 2; y += 6) for (int x = b.Width * 2 / 5; x < b.Width * 3 / 5; x += 6) { var c = b.GetPixel(x, y); m.Add(c.R); m.Add(c.G); m.Add(c.B); } return m.ToArray();
            }
        }
        /// <summary>Clicking and dragging the timeline, and what is said about videos that don't play.</summary>
        static int Timeline(string root, string data)
        {
            Func<string, byte[], string> why = (n, b) => { string f = Path.Combine(root, n); File.WriteAllBytes(f, b); string x = Media.WhyNot(f); File.Delete(f); return x; }; Func<string, byte[]> moov = c => new byte[] { 0, 0, 0, 16 }.Concat(System.Text.Encoding.ASCII.GetBytes("moov0000" + c)).ToArray();
            Is(why("a.mp4", moov("av01")).Contains("AV1 Video Extension") && why("a.mp4", moov("hvc1")).Contains("HEVC Video Extensions") && why("a.mp4", moov("mp4v")).Contains("this type of video") && why("a.mp4", new byte[900]).Contains("damaged") && why("a.mkv", new byte[900]).Contains("damaged") && why("a.mp4", new byte[0]).Contains("damaged"), "says what is missing or that a video is damaged");
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var w = new MainWindow(Path.Combine(data, "time"), null) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false }; w.Settings.Muted = true; w.Settings.Theme = "light"; w.Paint(); w.Settings.Welcomed = true; w.Show(); w.Open(root); Pump(800);
            Func<Line, double, Point> at = (l, part) => new Point(l.Track.Thumb.ActualWidth / 2 + part * (l.Track.ActualWidth - l.Track.Thumb.ActualWidth), 5);
            Action<string, PlayerBar, Func<Card>, Action> check = (what, bar, card, pause) =>
            {
                var l = bar.Seek; double all = card().Player.Length.TotalSeconds; Func<double, bool> near = part => Math.Abs(card().Player.Position.TotalSeconds - all * part) < 1.6 && Math.Abs(l.Value - part) < 1.6 / all + 0.01;
                bool good = true; foreach (double part in all > 60 ? new[] { 0.5, 0.9, 0.2 } : new[] { 0.6 }) { l.Down(at(l, part)); l.Up(); Pump(all > 60 ? 900 : 350); if (!near(part)) { good = false; Console.WriteLine("      asked " + part * all + ", is at " + card().Player.Position.TotalSeconds + ", marker " + l.Value); } } Is(good, what + ": a click jumps there and stays there");
                var t = System.Diagnostics.Stopwatch.StartNew(); l.Down(at(l, 0.1)); for (int n = 0; n <= 40; n++) { l.To(at(l, 0.1 + n * 0.0125)); Pump(10); } bool held = Math.Abs(l.Value - 0.6) < 0.02; l.Up(); long drag = t.ElapsedMilliseconds; Pump(all > 60 ? 900 : 200); Is(held && near(0.6) && drag < 2500, what + ": so does dragging, " + drag + " ms");
                pause(); Pump(150); l.Down(at(l, 0.3)); l.Up(); Pump(700); var one = card().Player.Position; Pump(300); Is(near(0.3) && card().Player.Position == one, what + ": it works while paused, and stays paused"); pause();
                int heard = 0; var was = l.Moved; l.Moved = () => heard++; l.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent }); l.Up(); l.ReleaseMouseCapture(); l.Moved = was; Is(heard > 0 && !l.Held, what + ": a mouse click reaches it");
            };
            foreach (string name in new[] { "short.mp4", "long.mp4" })
            {
                var d = Start(w, i => i.Name == name, name); Pump(1500); check(name + " while swiping", d.Bar, () => d.Showing, () => d.Press(Key.Space, false, false)); if (name[0] == 'l') Shot(w, "70-timeline");
                Browse(w, "All", i => true); Pump(400); w.Tiles.Open(w.Items().First(i => i.Name == name)); Pump(1500); check(name + " in the large view", w.LargeBar, () => All<Card>(w).Last(), () => w.LargeKey(Key.Space)); if (name[0] == 'l') Shot(w, "71-timeline-large"); w.LargeKey(Key.Escape); Pump(100);
            }
            {   // a big recording: dragging keeps up, the picture follows, and it ends up where it was let go
                var d = Start(w, i => i.Name == "heavy.mp4", "Heavy"); Pump(1500); var l = d.Bar.Seek; var p = d.Showing.Player; double all = p.Length.TotalSeconds; int got = p.Jumps; double last = 0, worst = 0; var t = System.Diagnostics.Stopwatch.StartNew(); l.Down(at(l, 0.1));
                while (t.ElapsedMilliseconds < 2500) { l.To(at(l, 0.1 + 0.8 * t.ElapsedMilliseconds / 2500)); Pump(8); if (p.Jumps != got) { got = p.Jumps; worst = Math.Max(worst, t.ElapsedMilliseconds - last); last = t.ElapsedMilliseconds; } }
                Is(worst < 450 && Math.Abs(l.Value - 0.9) < 0.02, "heavy.mp4: the picture keeps up with a drag, longest wait " + worst + " ms"); l.Up(); Pump(2500); double off = p.Position.TotalSeconds - all * 0.9; Is(off > -1 && off < 3, "heavy.mp4: it plays on from where it was let go, " + off.ToString("0.0") + " s on");
                d.Press(Key.Space, false, false); Pump(200); Func<double, byte[]> look = part => { l.Down(at(l, part)); l.To(at(l, part)); Pump(700); var b = Seen(w); l.Up(); Pump(700); return b; }; byte[] a = look(0.2), b2 = look(0.7), c = look(0.2);
                Is(a.Length > 0 && !a.SequenceEqual(b2) && a.SequenceEqual(c), "heavy.mp4: the picture on screen changes while dragging"); string path = d.Current.Path; d.Showing.Close(); bool free; try { using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) free = true; } catch (IOException) { free = false; } Is(free, "heavy.mp4: the file is let go of afterwards");
            }
            var u = Start(w, i => i.Name == "unfinished.mp4", "Unfinished"); Pump(1500); Is(All<System.Windows.Controls.TextBlock>(u.Showing).Any(t => t.Text == Media.Unfinished) && u.Showing.Player == null, "an unfinished recording is called that"); Shot(w, "72-unfinished");
            w.Close(); Console.WriteLine(bad == 0 ? "ALL GOOD" : bad + " FAILED"); return bad;
        }
        /// <summary>Back goes to the page before, at the same place.</summary>
        static int BackPage(string root, string data)
        {
            for (int k = 0; k < 40; k++) { string dir = Path.Combine(root, "folder " + k.ToString("00")); Directory.CreateDirectory(dir); for (int n = 0; n < 60; n++) File.WriteAllBytes(Path.Combine(dir, k + "-" + n + ".jpg"), new byte[5000 - k * 60 + n]); }
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var w = new MainWindow(Path.Combine(data, "back"), null) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false }; w.Settings.Muted = true; w.Settings.Theme = "light"; w.Paint(); w.Settings.Welcomed = true; w.Show(); w.Open(root); Pump(1500);
            Func<string, bool> says = x => All<System.Windows.Controls.TextBlock>(w).Any(t => t.IsVisible && t.Text.Contains(x)); Func<System.Windows.Controls.ScrollViewer> list = () => All<System.Windows.Controls.ScrollViewer>(w).First(v => v.ScrollableHeight > 0);
            Press(w, "Folders"); Pump(300); double y = list().ScrollableHeight * 0.6; list().ScrollToVerticalOffset(y); Pump(300); y = list().VerticalOffset;
            var row = All<System.Windows.Controls.TextBlock>(w).First(t => t.Text.StartsWith("folder ") && t.TranslatePoint(new Point(0, 0), w).Y > 250); string name = row.Text; var strip = (DependencyObject)row; while (!(strip is System.Windows.Controls.DockPanel)) strip = VisualTreeHelper.GetParent(strip);
            Press(strip, "See all"); Pump(600); var g = w.Tiles; Is(g != null && g.List.Count == 60 && says(name), "a folder opens as a grid from halfway down the list"); g.ScrollToVerticalOffset(g.ScrollableHeight * 0.7); Pump(200); double gy = g.VerticalOffset; var first = g.First; Is(gy > 50, "the grid is scrolled");
            Press(w, "Swipe these"); Pump(300); var d = w.Deck; var one = d.Current; d.Press(Key.Left, false, false); Pump(400); var two = d.Current; d.Press(Key.Right, false, false); Pump(400); var three = d.Current; Is(says("Bin: 1 file   ·   "), "the Bin button says files, then the space"); double wide = w.Width; w.Width = w.MinWidth; Pump(300); Shot(w, "79-bin-button"); w.Width = wide; w.ShowBin(); Pump(300); Is(w.Deck == null && says("1 file   ·   "), "the Bin opens while swiping");
            w.Back(); Pump(400); Is(w.Deck == d && d.Current == three && d.Left == 58, "Back from the Bin goes on swiping where you were"); d.Undo(); Pump(500); Is(d.Current == two && two.Status == Status.None, "and undo still works"); d.Press(Key.Right, false, false); Pump(400);
            w.ShowBin(); Pump(200); Press(w, "Take back"); Pump(200); w.Back(); Pump(400); Is(d.Current == three && d.Left == 59, "a file you took back comes round again"); d.Undo(); Pump(500); Is(d.Current == two, "and undo skips it"); d.Press(Key.Right, false, false); Pump(300);
            w.Back(); Pump(400); Is(w.Tiles == g && w.Deck == null && g.List.Count == 60 && says("59 left to swipe") && Math.Abs(g.VerticalOffset - gy) < 2 && g.First == first && g.Built > 0, "Back from swiping goes to the grid, at the same place");
            w.Back(); Pump(400); Is(w.Tiles == null && says("Click one to see everything in it") && Math.Abs(list().VerticalOffset - y) < 2 && says(name) && says("1 swiped"), "then to the folders, at the same place and up to date"); Shot(w, "80-folders-again");
            Press(w, "Swipe"); Pump(300); Is(w.Deck != null, "a folder can be swiped straight from the list"); w.Back(); Pump(300); Is(w.Deck == null && Math.Abs(list().VerticalOffset - y) < 2, "and Back goes to the list"); w.Back(); Pump(200); Is(says("left to swipe") && says("Change folder"), "and then to the start"); w.Back(); Pump(100); Is(says("Change folder"), "where it stays");
            Start(w, i => true, "All"); Pump(200); w.Back(); Pump(200); Is(says("Change folder"), "swiping from the start page goes back there"); w.Close(); Console.WriteLine(bad == 0 ? "ALL GOOD" : bad + " FAILED"); return bad;
        }
        /// <summary>Trimming: a new clip, taking the original's place, stopping, and what can go wrong. And the update log.</summary>
        static int TrimPage(string root, string data)
        {
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; Is(Log.All[0][0] == App.Version, "the update log knows this version");
            var w = new MainWindow(Path.Combine(data, "trim"), null) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false }; w.Settings.Muted = true; w.Settings.Theme = "light"; w.Paint(); w.Settings.Welcomed = true; w.Show(); w.Open(root); while (!w.Scan.Done) Pump(50); Pump(800);
            Func<string, string> at = n => Path.Combine(root, n); Action<string> until = what => { for (int n = 0; w.TrimRange != null && !All<System.Windows.Controls.TextBlock>(w).Any(x => x.Text.Contains(what)); n++) { if (n > 200) throw new Exception("Waited too long for: " + what); Pump(30); } }; Action ready = () => { for (int n = 0; w.TrimCard == null || w.TrimCard.Player == null || w.TrimCard.Player.W == 0; n++) { if (n > 200) throw new Exception("The trim page has no video"); Pump(30); } Pump(150); };
            Func<string, bool> says = x => All<System.Windows.Controls.TextBlock>(w).Any(x1 => x1.Text.Contains(x)); Func<string, System.Windows.Controls.Button> button = x => All<System.Windows.Controls.Button>(w).Last(b => Says(b, x)); Action<double, double> pick = (a, b) => { var r = w.TrimRange; r.Down(r.X(r.From) - 6); r.Go(r.X(a) - 6); r.Up(); r.Down(r.X(r.To) + 6); r.Go(r.X(b) + 6); r.Up(); Pump(150); };
            Action clean = () => Is(Directory.GetFiles(root, "*.declutr-part").Length == 0, "nothing is left behind");

            var d = Start(w, i => i.Name == "other.mkv", "Other"); Pump(1200); Is(!button("Trim").IsEnabled, "an MKV can't be trimmed");
            d = Start(w, i => i.Video, "Videos"); while (d.Current.Name != "game.mp4") d.Press(Key.Up, false, false); Pump(1200); var game = d.Current; int left = d.Left; long size = game.Size; Press(w, "Trim"); ready(); Is(w.TrimRange != null && !button("Save as a new clip").IsEnabled, "Trim opens, with nothing to save yet");
            pick(0.3, 0.6); pick(0.25, 0.6); Is(Math.Abs(w.TrimRange.From - 0.2) < 0.003, "the start jumps to a full picture"); pick(0.3, 0.6); Is(Math.Abs(w.TrimRange.From - 0.3) < 0.01 && Math.Abs(w.TrimRange.To - 0.6) < 0.01 && says("0:06.0 to 0:12.0") && button("Save as a new clip").IsEnabled, "the two ends can be dragged"); Shot(w, "90-trim");
            w.LargeKey(Key.Space); Pump(150); var r1 = w.TrimRange; r1.Down(r1.X(0.4)); r1.Up(); Pump(400); w.LargeKey(Key.I); w.LargeKey(Key.Right); w.LargeKey(Key.Right); Pump(400); w.LargeKey(Key.O); Is(Math.Abs(r1.From - 0.4) < 0.01 && Math.Abs(r1.To - 0.5) < 0.01, "I and O set them at what is on screen"); w.LargeKey(Key.Space);
            Pump(2600); double p1 = w.TrimCard.Player.Position.TotalSeconds; Is(p1 > 7.6 && p1 < 10.5, "it plays the chosen part over and over");
            r1.Down(r1.X(r1.To) + 6); r1.Go(r1.X(0.1)); r1.Up(); Is(r1.To > r1.From && (r1.To - r1.From) * 20 > 0.45, "the ends can't cross"); w.LargeKey(Key.Escape); Pump(900); Is(w.TrimRange == null && d.Current == game && d.Showing.Player != null && new FileInfo(at("game.mp4")).Length == size, "Cancel changes nothing, and the video plays on");

            Press(w, "Trim"); ready(); pick(0.3, 0.6); Press(w, "Save as a new clip"); until("Saved as"); Pump(1200); Is(File.Exists(at("game (trimmed).mp4")) && new FileInfo(at("game.mp4")).Length == size && d.Current == game && d.Left == left + 1 && says("Saved as game (trimmed).mp4"), "a new clip is saved beside the original, which stays"); Is(File.GetLastWriteTimeUtc(at("game (trimmed).mp4")) == File.GetLastWriteTimeUtc(at("game.mp4")), "with the original's date");
            Press(w, "Trim"); ready(); pick(0.1, 0.2); Press(w, "Save as a new clip"); until("Saved as"); Pump(300); Is(File.Exists(at("game (trimmed) 2.mp4")), "a second one gets its own name"); clean();
            Press(w, "Trim"); ready(); pick(0.3, 0.8); w.TrimCard.Close(); Pump(200); using (new FileStream(at("game.mp4"), FileMode.Open, FileAccess.Read, FileShare.Read)) { w.TrimSave(true); until("The original is untouched"); } Is(w.TrimRange != null && File.Exists(at("game.mp4")) && new FileInfo(at("game.mp4")).Length == size && !File.Exists(at("game (trimmed) 3.mp4")), "an original that is in use stays, and it says so"); clean(); ready();
            int seen = d.Left; Press(w, "Replace the original"); until("Trimmed. The original"); Pump(1300); var clip = new FileInfo(at("game.mp4")); Is(clip.Length < size * 0.8 && d.Current != game && d.Current.Path == at("game.mp4") && d.Current.Size == clip.Length && d.Left == seen && game.Status == Status.Gone, "the clip takes the original's place and name"); Is(d.Showing.Player != null && Math.Abs(d.Showing.Player.Length.TotalSeconds - 10) < 0.2, "and plays, half as long"); clean();
            Is(w.Store.Since(DateTime.MinValue).Shrunk == 1, "the stats count the space it saved"); d.Press(Key.Right, false, false); Pump(300); Is(w.Store.Of(new Item { Path = clip.FullName, Size = clip.Length, Written = clip.LastWriteTimeUtc }) == Status.Keep, "and it can be swiped like any other");

            Browse(w, "All", i => i.Video); Pump(500); var t = w.Items().First(i => i.Name == "turned.mov"); w.Tiles.Open(t); Pump(1300); Press(w, "Trim"); ready(); pick(0.5, 0.8); Press(w, "Save as a new clip"); for (int n = 0; w.TrimRange != null && n < 200; n++) Pump(30); Pump(1200); Is(w.LargeBar != null && says("turned.mov") && File.Exists(at("turned (trimmed).mov")), "it works in the large view, and goes back there"); w.LargeKey(Key.Escape); Pump(200);
            Item made; string wrong = Trimmer.Save(w.Store, w.Items().First(i => i.Name == "plain sound.mov"), 5, 9, 20, false, x => { }, () => false, out made); Is(wrong == null && made != null, "plain sound works too"); wrong = Trimmer.Save(w.Store, t, 5, 9, 20, false, x => { }, () => true, out made); Is(wrong == null && made == null, "stopping makes nothing");
            string junk = at("junk.mp4"); File.WriteAllBytes(junk, new byte[5000]); var ji = new FileInfo(junk); wrong = Trimmer.Save(w.Store, new Item { Path = junk, Size = 5000, Written = ji.LastWriteTimeUtc, Video = true }, 1, 2, 9, true, x => { }, () => false, out made); Is(wrong != null && made == null && File.Exists(junk), "a damaged file is left alone: " + wrong); File.Delete(junk); clean();

            w.Home(); w.ShowSettings(); Pump(200); Press(w, "Update log"); Pump(200); Is(says("Version 0.1") && says("the one you have"), "the update log opens from the settings"); Shot(w, "91-log"); w.Back(); Pump(200); Is(says("What changed in each version") && says("Keys"), "and Back goes to the settings"); w.Back(); Pump(200); Is(says("Change folder"), "and then to the start");
            w.Close(); Console.WriteLine(bad == 0 ? "ALL GOOD" : bad + " FAILED"); return bad;
        }
        /// <summary>What came with 1.0: the welcome steps, documents, several folders, and blurry or dark photos.</summary>
        static int One(string root, string data)
        {
            string one = Path.Combine(root, "one"), two = Path.Combine(root, "two"); new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Func<MainWindow> open = () => { var x = new MainWindow(Path.Combine(data, "one"), null) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false }; x.Settings.Muted = true; x.Settings.Theme = "light"; x.Paint(); return x; };
            var w = open(); w.Show(); Pump(400); Func<string, bool> says = x => All<System.Windows.Controls.TextBlock>(w).Any(t => t.IsVisible && t.Text.Contains(x)); Action<Func<bool>, string> until = (ok, what) => { for (int n = 0; !ok(); n++) { if (n > 600) throw new Exception("Waited too long for: " + what); Pump(50); } };
            Action<Key> key = k => { var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, k) { RoutedEvent = Keyboard.PreviewKeyDownEvent }; w.RaiseEvent(e); };
            Is(w.IntroStep == 1 && !says("Step"), "a new user gets the welcome steps"); Shot(w, "100-welcome-1"); w.Open(one); Pump(500); Is(w.IntroStep == 2 && says("Four keys do everything"), "a folder leads to step 2"); key(Key.Left); Pump(500); Is(says("goes in the Bin"), "the keys can be tried"); key(Key.Up); Pump(100); key(Key.Right); Pump(400); Is(says("Kept."), "each of them"); Shot(w, "101-welcome-2"); key(Key.Down); Pump(500); Is(says("it's back"), "undo too");
            Is(w.Items().All(i => i.Status == Status.None), "and practice touches no file"); Press(w, "Next"); Pump(400); Is(w.IntroStep == 3 && says("Nothing is erased for good"), "step 3"); Shot(w, "102-welcome-3"); double width = w.Width, height = w.Height; w.Width = w.MinWidth; w.Height = w.MinHeight; Pump(300); Shot(w, "103-welcome-3-small"); w.Intro(2); Pump(400); Shot(w, "104-welcome-2-small"); w.Intro(1); Pump(300); Shot(w, "105-welcome-1-small"); w.Width = width; w.Height = height; w.Intro(3); Pump(300); Press(w, "Start"); Pump(400); Is(w.IntroStep == 0 && says("Documents"), "then the start page");

            until(() => w.Scan.Done && w.Similar != null && w.Similar.Done && w.Copies.Done, "the checks"); Pump(500); Shot(w, "106-home"); Is(w.Items().Count(i => i.Paper != null) == 3 && !w.Items().Any(i => i.Name.StartsWith("~$")), "documents are found, without what Word leaves lying around");
            w.Width = w.MinWidth; Pump(300); Shot(w, "107-home-small"); w.Width = width; Pump(200);
            Deck d = null; Func<string, Item> to = n => { d = Start(w, i => i.Name == n, "Documents"); until(() => d.Showing.Shown != null || d.Showing.Failed, n); Pump(250); return d.Current; };
            to("walk.docx"); Is(d.Current.Pages == 3 && says("1 of 3") && says("Word, 3 pages"), "a Word file shows its pages: " + d.Current.Pages); Shot(w, "108-word"); var c = d.Showing; int left = d.Left; Press(c, "›"); Pump(500); Is(c.PageNow == 1 && says("2 of 3") && d.Left == left, "a button turns the page"); d.Press(Key.PageDown, false, false); Pump(400); d.Press(Key.PageDown, false, false); Pump(200); Is(c.PageNow == 2, "so does Page Down, up to the last one"); Shot(w, "109-word-last");
            Action<int> wheel = by => { c.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, by) { RoutedEvent = UIElement.MouseWheelEvent }); Pump(300); }; wheel(120); Is(c.PageNow == 1, "and the wheel"); double before = c.ActualWidth; d.Press(Key.Space, false, false); Pump(400); Is(c.Enlarged && c.ActualWidth > before * 1.3, "Space makes it large enough to read"); Shot(w, "110-word-large"); wheel(-120); Is(c.PageNow == 1, "then the wheel moves down the page"); for (int n = 0; n < 12 && c.PageNow == 1; n++) wheel(-120); Is(c.PageNow == 2, "and on to the next one"); d.Press(Key.Space, false, false); Pump(300); Is(!c.Enlarged, "Space again shows the whole page");
            to("talk.pptx"); Is(d.Current.Pages == 3 && says("PPT, 3 slides"), "PowerPoint too"); Shot(w, "111-slides"); to("damaged.docx"); Is(d.Showing.Failed && d.Current.Why != null, "a damaged one says why: " + d.Current.Why); Shot(w, "112-damaged"); d.Press(Key.Left, false, false); Pump(300); Is(w.Items().First(i => i.Name == "damaged.docx").Status == Status.Bin, "and can still be swiped"); w.Home(); Pump(200); Press(w, "Stats"); Pump(400); Is(says("Documents"), "and is in the stats as a document"); Shot(w, "112-stats"); w.Back(); Pump(200); w.Store.Set(w.Items().First(i => i.Name == "damaged.docx"), Status.None); to("talk.pptx"); d.Press(Key.Down, false, false); Pump(300); w.Home(); Pump(200);

            w.More(Path.Combine(one, "Letters")); Is(w.Scan.Roots.Length == 1, "a folder inside the open one isn't added twice"); w.More(two); until(() => w.Scan.Done && w.Similar != null && w.Similar.Done && w.Copies.Done, "both folders"); Pump(400); Is(w.Scan.Roots.Length == 2 && w.Items().Select(i => i.Path).Distinct().Count() == w.Items().Count() && w.Items().Any(i => i.Name == "report.pdf"), "two folders are open together"); Shot(w, "113-two-folders");
            Is(w.Copies.Groups.Any(g => g.Count == 2 && g.Any(i => i.Path.StartsWith(one)) && g.Any(i => i.Path.StartsWith(two)) && g[0].Paper != null), "copies are found across them, documents too"); Is(w.Similar.Groups.Any(g => g.Any(i => i.Name == "good 2.jpg") && g.Any(i => i.Name == "good 2 smaller.jpg")), "and similar photos"); Is(w.Similar.Groups.All(g => g.All(i => i.Photo)), "but no documents among those");
            Press(w, "Folders"); Pump(400); Shot(w, "114-folders"); w.Home(); Pump(200); Press(w, "2 folders"); Pump(300); Is(says("Take out"), "the open folders are listed"); Shot(w, "115-open-folders"); w.Home(); Pump(200);
            to("report.pdf"); Is(d.Current.Pages == 12, "a PDF shows its pages"); Shot(w, "116-pdf"); to("not really.pdf"); Is(d.Showing.Failed, "a broken PDF says why: " + d.Current.Why); w.Home(); Pump(200);
            Browse(w, "Everything", i => true); Pump(1200); Shot(w, "117-grid"); var paper = w.Items().First(i => i.Name == "report.pdf"); w.Tiles.Open(paper); Pump(900); Is(says("1 of 12"), "the large view shows documents"); w.LargeKey(Key.PageDown); Pump(400); Is(says("2 of 12"), "and turns their pages"); Shot(w, "118-large"); w.LargeKey(Key.Space); Pump(300); Shot(w, "119-large-read"); w.LargeKey(Key.Escape); Pump(200); w.Home(); Pump(200);

            Func<List<Item>, string> list = l => string.Join(", ", l.Select(i => i.Name).OrderBy(x => x)); Is(list(w.Similar.Blurry) == "out of focus 1.jpg, out of focus 2.jpg, shaky.jpg", "blurry ones are found: " + list(w.Similar.Blurry)); Is(list(w.Similar.Dark) == "pocket.jpg", "and dark ones: " + list(w.Similar.Dark));
            Press(w, "Blurry or dark"); Pump(900); Is(says("Bin all 4") && says("Both: 4"), "they have a page"); Shot(w, "120-blurry"); w.Store.Set(w.Items().First(i => i.Name == "shaky.jpg"), Status.Keep); w.Home(); Pump(200); Press(w, "Blurry or dark"); Pump(500); Is(says("Bin all 3"), "without the ones you keep"); Press(w, "Bin all 3"); Pump(300); Shot(w, "121-blurry-ask"); Press(w, "Put in the Bin"); Pump(300); Is(w.Items().Count(i => i.Status == Status.Bin) == 3, "all go in the Bin in one go"); w.Home(); Pump(200);
            var got = w.Items().Where(i => i.Status == Status.Bin).ToList(); foreach (var i in got) w.Store.Set(i, Status.None); w.Close(); Pump(200);

            string away = two + " away"; Directory.Move(two, away); w = open(); w.Show(); Pump(600); Is(w.Scan.Roots.Length == 1 && says("connected, so it is left out") && w.Settings.Also.Count == 1 && w.IntroStep == 0, "a folder that isn't there is left out, but not forgotten"); Shot(w, "122-away"); w.Close(); Pump(200); Directory.Move(away, two);
            w = open(); w.Show(); Pump(600); Is(w.Scan.Roots.Length == 2, "and is back when it's there again"); w.ShowSettings(); Pump(300); Press(w, "Show them again"); Pump(300); Is(w.IntroStep == 1 && says("Keep the folder I have"), "the welcome steps can be seen again"); Press(w, "Keep the folder I have"); Pump(200); Press(w, "Next"); Pump(200); Press(w, "Start"); Pump(300); Is(w.Scan.Roots.Length == 2 && w.IntroStep == 0, "without losing the folders"); w.Settings.Theme = "dark"; w.Paint(); w.Intro(2); Pump(400); Shot(w, "123-welcome-dark"); d = Start(w, i => i.Paper == "Word", "Documents"); Pump(900); Shot(w, "124-word-dark");
            w.Close(); Console.WriteLine(bad == 0 ? "ALL GOOD" : bad + " FAILED"); return bad;
        }
        static List<Item> ScanAll(string root, Store s, params string[] skip) { var c = new Scanner(root); c.Start(s, skip); c.Wait(); return c.Snapshot(); }
        static Item Named(IEnumerable<Item> l, string n) { return l.First(i => i.Name == n); }

        [STAThread]
        static int Main(string[] a)
        {
            string root = Path.GetFullPath(a[0]), data = Path.GetFullPath(a[1]); shots = Path.GetFullPath(a[2]); Directory.CreateDirectory(shots);
            if (a.Length > 3 && a[3] == "screens") return Screens(root, data, false);
            if (a.Length > 3 && a[3] == "videos") return Screens(root, data, true);
            if (a.Length > 3 && a[3] == "one") return One(root, data); if (a.Length > 3 && a[3] == "moments") return Moments(root, data); if (a.Length > 3 && a[3] == "trim") return TrimPage(root, data); if (a.Length > 3 && a[3] == "back") return BackPage(root, data); if (a.Length > 3 && a[3] == "time") return Timeline(root, data); if (a.Length > 3 && a[3] == "bin") return BinPage(root, data); if (a.Length > 3 && a[3] == "full") return Full(root, data); if (a.Length > 3 && a[3] == "ahead") return Ahead(root, data); if (a.Length > 3 && a[3] == "speed") return Speed(root, data); if (a.Length > 3 && a[3] == "browse") return BrowsePage(root, data); if (a.Length > 3 && a[3] == "stats") return StatsPage(data); if (a.Length > 3 && a[3] == "maximise") return Maximise(data); if (a.Length > 3 && a[3] == "shrink") return Shrink(root, data);
            var near = new DateTime(2025, 12, 25);
            Is(Media.DateOf("IMG_20230412_1.jpg", near) == new DateTime(2023, 4, 12), "date from a phone name");
            Is(Media.DateOf("image_01_24122025.jpg", near) == new DateTime(2025, 12, 24), "date written day first");
            Is(Media.DateOf("x 99999999.jpg", near) == near, "a number that is no date is ignored");
            Is(Recycle.Fits(10, 0, 100) == Fate.Recycled && Recycle.Fits(200, 0, 100) == Fate.TooBig && Recycle.Fits(50, 60, 100) == Fate.BinFull, "too big or full is refused");
            Is(!Recycle.Room.For(@"\\localhost\nothing\x.jpg").HasBin, "a network place counts as having no Recycle Bin");

            var st = new Store(Path.Combine(data, "core")); var all = ScanAll(root, st, "Left out");
            Console.WriteLine("      found " + all.Count + ": " + string.Join(", ", all.Select(i => i.Name)));
            Is(all.Count == 24, "finds every dummy photo and video, and only those");
            Is(!all.Any(i => i.Path.Contains("link to trips") || i.Path.Contains("Swiped to delete") || i.Path.Contains("Left out") || i.Name == "hidden.jpg"), "links, hidden files, the delete folder and left-out folders are skipped");
            Is(Named(all, "Screenshot 2024-05-06.png").Screenshot && all.Count(i => i.Video) == 5, "knows screenshots and videos");
            Is(all.Any(i => i.Name == "deep picture.gif"), "reads very long paths");

            var c = new Copies(); c.Run(all, st);
            Is(c.Groups.Count == 2 && c.Groups[0].Count == 3 && c.Groups[1].Count == 2, "finds both sets of exact copies, not the pair that differs in one byte");
            var g = c.Groups[0]; Is(Copies.Extras(g).Count == 2, "one copy always stays");
            st.Set(g[0], Status.Bin); Is(Copies.Extras(g).Count == 1 && !Copies.Extras(g).Contains(g[0]), "with one in the Bin, another one stays"); st.Set(g[0], Status.None);

            var t = Named(all, "turned.jpg"); st.Set(t, Status.Keep); st.Set(Named(all, "tiny.gif"), Status.Bin); st.Dispose();
            File.AppendAllText(Path.Combine(data, "core", "choices.log"), "123\tBin\t5");        // a line cut off by a crash
            st = new Store(Path.Combine(data, "core")); all = ScanAll(root, st);
            Is(Named(all, "turned.jpg").Status == Status.Keep && Named(all, "tiny.gif").Status == Status.Bin && st.Since(DateTime.MinValue).Swipes == 2 && st.Streak() == 1, "choices are remembered after a restart and a cut-off line");
            var gif = Named(all, "tiny.gif"); File.SetLastWriteTimeUtc(gif.Path, DateTime.UtcNow.AddDays(-3));
            Is(Recycle.Send(gif) == Fate.Changed && File.Exists(gif.Path), "a file that changed after the swipe is not deleted");
            Is(Named(ScanAll(root, st), "tiny.gif").Status == Status.None, "a changed file starts fresh"); st.Dispose();

            string sd = Path.Combine(data, "stats"); Directory.CreateDirectory(sd); Func<int, string, long, string, string> old = (ago, what, size, name) => DateTime.Now.AddDays(-ago).Ticks + "\t" + what + "\t" + size + "\t5000\t" + name;
            File.WriteAllLines(Path.Combine(sd, "choices.log"), new[] { old(40, "Bin", 1000, "a"), old(40, "Gone", 1000, "a"), old(3, "Bin", 200, "b"), old(3, "None", 200, "b"), old(3, "Later", 50, "c"), old(1, "Keep", 50, "c"), old(1, "Bin", 7, "d"), old(1, "Moved", 7, "d"), old(0, "Bin", 30, "e"), old(0, "Bin", 60, "f"), old(0, "Gone", 60, "f") });
            var ss = new Store(sd); var ever = ss.Since(DateTime.MinValue); var week = ss.Since(DateTime.Today.AddDays(-6)); int wn; long wb; ss.Waiting(out wn, out wb);
            Is(ever.Binned == 4 && ever.Kept == 1 && ever.Later == 0 && ever.Swipes == 5, "stats leave out undone swipes and count a changed one once");
            Is(ever.Cleared == 2 && ever.ClearedBytes == 1060 && week.Cleared == 1 && week.ClearedBytes == 60, "space cleared adds up, by period, without files only moved to a folder");
            Is(wn == 1 && wb == 30 && ss.Streak() == 2, "what still waits in the Bin, and the days in a row"); ss.Dispose();
            Updates(Path.Combine(data, "update")); Moves(all, Path.Combine(data, "moves")); Alike(all, Path.Combine(data, "alike")); Report(Path.Combine(data, "report"));
            var set = new Settings(Path.Combine(data, "core")); set.SetKey(Act.Keep, Key.Left);
            Is(set.Keys[Act.Keep] == Key.Left && set.Keys[Act.Bin] == Key.Right && set.Mirrored, "taking another action's key swaps them, and dragging turns round");
            Is(!set.SetKey(Act.Bin, Key.Escape), "Escape can't be taken"); set.SetKey(Act.Keep, Key.K); set.Save();
            Is(new Settings(Path.Combine(data, "core")).Keys[Act.Keep] == Key.K, "keys are saved");
            string od = Path.Combine(data, "old settings"); Directory.CreateDirectory(od); File.WriteAllLines(Path.Combine(od, "settings.txt"), new[] { "key.Keep=F", "key.Bin=D", "theme=dark" }); var os = new Settings(od);
            Is(os.Keys[Act.Keep] == Key.F && os.Keys[Act.Bin] == Key.D && os.Keys[Act.Move] == Key.G, "someone's own keys from 0.2 survive the new Move key");

            Console.WriteLine(bad == 0 ? "ALL GOOD" : bad + " FAILED"); return bad;
        }

        static void Drain(Mover m, ref int left) { for (int n = 0; n < 200 && left > 0; n++) Pump(20); }
        static void Moves(List<Item> all, string dir)
        {
            string to = Path.Combine(dir, "Sorted here"); Directory.CreateDirectory(to); var st = new Store(Path.Combine(dir, "data")); var i = Named(all, "Screenshot 2024-05-06.png"); File.WriteAllText(Path.Combine(to, i.Name), "someone else's file");
            int left = 0; var m = new Mover(Dispatcher.CurrentDispatcher, st) { Busy = n => left += n }; string why = null; st.Set(i, Status.Later);
            var t = m.Send(i, to, f => why = f.ToString()); Drain(m, ref left); string there = Path.Combine(to, "Screenshot 2024-05-06 (2).png");
            Is(why == null && !File.Exists(i.Path) && t.To == there && new FileInfo(there).Length == i.Size && File.ReadAllText(Path.Combine(to, i.Name)) == "someone else's file", "the Move key moves a file and overwrites nothing");
            var ever = st.Since(DateTime.MinValue); Is(ever.Filed == 1 && ever.Later == 0 && ever.Swipes == 1 && ScanAll(to, st).First(x => x.Path == there).Status == Status.Keep, "a moved file counts once, and counts as sorted in its new folder");
            bool? back = null; m.Back(t, ok => back = ok); Drain(m, ref left); Is(back == true && File.Exists(i.Path) && !File.Exists(there) && i.Status == Status.Later && st.Since(DateTime.MinValue).Filed == 0 && st.Of(i) == Status.Later, "undo brings it back to its folder with its old choice");
            using (new FileStream(i.Path, FileMode.Open, FileAccess.Read, FileShare.None)) { t = m.Send(i, to, f => why = f.ToString()); Drain(m, ref left); } Is(why == "Failed" && t.Failed && File.Exists(i.Path) && i.Status == Status.Later, "a file open elsewhere stays, and says so");
            t = m.Send(i, to, f => { }); Drain(m, ref left); File.WriteAllText(i.Path, "new file with the old name"); m.Back(t, ok => back = ok); Drain(m, ref left); Is(back == false && File.Exists(t.To) && File.ReadAllText(i.Path).StartsWith("new file"), "undo never overwrites a newer file");
            File.Delete(i.Path); m.Back(t, ok => back = ok); Drain(m, ref left); Is(back == true && left == 0, "and works once the way is free"); st.Set(i, Status.None); st.Dispose();
        }

        static void Alike(List<Item> all, string dir)
        {
            var st = new Store(dir); var s = new Similar(); s.Run(all, st); foreach (var g in s.Groups) Console.WriteLine("      similar: " + string.Join(", ", g.Select(i => i.Name + " " + (Looks.Read(st.Look(i)) ?? new Looks()).Sharp)));
            var b = s.Groups.FirstOrDefault(g => g.Any(i => i.Name == "burst 1.jpg")); Is(b != null && b.Count == 4 && b.All(i => i.Name.StartsWith("burst")), "finds four shots of one scene, and not another scene");
            Is(b != null && (b[0].Name == "burst 2.jpg" || b[0].Name == "burst 3.jpg") && b[3].Name == "burst 4.jpg" && b[2].Name == "burst 1.jpg", "the sharp, large one is best, before the blurred and the small one");
            Is(s.Groups.Count == 3, "and only the exact copies besides"); st.Dispose(); st = new Store(dir); Is(all.Where(i => !i.Video && !i.Screenshot).All(i => st.Look(i) != null), "photos are looked at only once"); st.Dispose();
            var r = new Random(1); var many = new List<Item>(); var looks = new Looks[40000]; var eight = new byte[8]; for (int n = 0; n < looks.Length; n++) { many.Add(new Item { Path = n + ".jpg", Written = DateTime.UtcNow.AddSeconds(n) }); r.NextBytes(eight); ulong x = BitConverter.ToUInt64(eight, 0); r.NextBytes(eight); looks[n] = new Looks { Across = x, Down = BitConverter.ToUInt64(eight, 0), W = 4, H = 3, Contrast = 50, Tint = new byte[12] }; }
            var t = System.Diagnostics.Stopwatch.StartNew(); int found = Similar.Group(many, looks, () => false).Count; Console.WriteLine("      compared 40,000 photos in " + t.ElapsedMilliseconds + " ms"); Is(found == 0 && t.ElapsedMilliseconds < 20000, "40,000 different photos stay apart, in good time");
            looks = Enumerable.Range(0, 1000).Select(n => { var d = new double[Moment.N * Moment.N]; for (int k = 0; k < d.Length; k++) d[k] = 100 + 80 * Math.Sin(k % Moment.N * (0.2 + n % 37 * 0.02) + n) * Math.Cos(k / Moment.N * (0.2 + n % 23 * 0.03)); return new Looks { W = 4, H = 3, Contrast = 50, Tint = new byte[12], Across = (ulong)n * 77, Down = (ulong)n * 1234567, Mini = Moment.Pack(d) }; }).ToArray(); many = many.Take(1000).ToList(); for (int n = 0; n < 1000; n++) many[n].Written = new DateTime(2025, 1, 1).AddSeconds(n * 0.5);
            t.Restart(); Similar.Group(many, looks, () => false); Console.WriteLine("      compared 1,000 photos of one busy hour in " + t.ElapsedMilliseconds + " ms"); Is(t.ElapsedMilliseconds < 30000, "a thousand photos within ten minutes don't take forever");
        }

        /// <summary>Shots of one moment go together, other moments don't.</summary>
        static int Moments(string root, string data)
        {
            var st = new Store(Path.Combine(data, "core")); var all = ScanAll(root, st); var s = new Similar(); s.Run(all, st); Func<string, List<Item>> of = name => s.Groups.FirstOrDefault(g => g.Any(i => i.Name == name + ".jpg"));
            foreach (var g in s.Groups) Console.WriteLine("      " + string.Join(" | ", g.Select(i => i.Name.Replace(".jpg", "") + " [" + s.Takes[i] + "]")));
            Is(Enumerable.Range(0, 4).All(p => { var g = of("place " + p + ", 0"); return g != null && g.Count == 5 && g.All(i => i.Name.StartsWith("place " + p + ", ") && !i.Name.Contains("year")); }), "five poses in one place are one group, and four places stay four, whatever the dates of the files say");
            Is(of("place 0, a year later") == null, "the same place a year later stays apart"); var b = of("double 1"); Is(b != null && b.Count == 3 && s.Takes[b.First(i => i.Name == "double 1.jpg")] == s.Takes[b.First(i => i.Name == "double 2.jpg")] && s.Takes[b.First(i => i.Name == "double, other pose.jpg")] != s.Takes[b[0].Name == "double, other pose.jpg" ? b[1] : b[0]], "two near doubles are one take, the third shot is another");
            Is(!s.Groups.Any(g => g.Any(i => i.Name == "walk 00.jpg") && g.Any(i => i.Name == "walk 15.jpg")), "a walk along a street isn't one moment"); var again = new Similar(); again.Run(all, st); Is(again.Groups.Count == s.Groups.Count && again.Groups.Zip(s.Groups, (x, y) => x.SequenceEqual(y)).All(x => x), "the second time gives the same groups");
            var i0 = all.First(i => i.Name == "double 1.jpg"); string was = st.Look(i0); var parts = was.Split(' '); st.SetLook(i0, string.Join(" ", parts.Take(9))); new Similar().Run(all, st); Is(parts.Length == 11 && st.Look(i0) == was, "what 1.0 remembered is looked at once more"); st.Dispose();
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (int wide in new[] { 1200, 760 })
            {
                var w = new MainWindow(Path.Combine(data, "ui" + wide), null) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, Width = wide, Height = 900, ShowActivated = false, ShowInTaskbar = false }; w.Settings.Welcomed = true; w.Show(); w.Open(root); for (int n = 0; n < 600 && !(w.Similar != null && w.Similar.Done); n++) Pump(100);
                w.Home(); Pump(300); Press(w, "Similar photos"); Pump(2500); Shot(w, "moments-" + wide);
                var g = w.Similar.Groups.First(x => x.Any(i => i.Name == "double 1.jpg")); Func<Status, int> count = x => g.Count(i => i.Status == x);
                var row = (UIElement)typeof(MainWindow).GetMethod("SimilarRow", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(w, new object[] { g, w.Similar.Takes, new Action(() => { }) }); var host = new Window { Content = row, Background = w.Background, Width = wide, Height = 420, Left = -4000, Top = 0, ShowInTaskbar = false, ShowActivated = false }; host.Show(); Pump(900);
                if (wide == 1200) { Press(host, "Keep 2 that differ"); Pump(200); Is(count(Status.Keep) == 2 && count(Status.Bin) == 1, "two that differ: only the near double goes"); } else { Press(host, "Keep the best, bin the rest"); Pump(200); Is(count(Status.Keep) == 1 && count(Status.Bin) == 2 && g[0].Status == Status.Keep, "the best of all: one stays"); }
                Shot(w, "moments-toast-" + wide); host.Close(); Is(all.All(i => File.Exists(i.Path)), "nothing leaves the folder"); w.Close();
            }
            return bad;
        }

        static void Report(string dir)
        {
            Directory.CreateDirectory(dir); var today = new DateTime(2025, 3, 10); Func<int, int, string, long, string, string> at = (ago, hour, what, size, name) => today.AddDays(-ago).AddHours(hour).Ticks + "\t" + what + "\t" + size + "\t5000\t" + name;
            File.WriteAllLines(Path.Combine(dir, "choices.log"), new[] { at(400, 9, "Keep", 10, @"C:\a\old.jpg"), at(40, 9, "Bin", 1000, @"C:\a\x.mp4"), at(40, 9, "Gone", 1000, @"C:\a\x.mp4"), at(2, 21, "Bin", 200, @"C:\b\y.jpg"), at(2, 21, "Filed", 60, @"C:\s\z.jpg"), at(1, 21, "Later", 30, @"C:\b\screenshot 1.png"), at(1, 22, "Shrunk", 700, @"C:\b\film.mp4"), at(1, 22, "Bin", 5, @"C:\b\q.jpg"), at(1, 23, "None", 5, @"C:\b\q.jpg") });
            var st = new Store(dir); var e = st.Events(); var w = new Sums(e, Period.Week, today); var y = new Sums(e, Period.Year, today); var a = new Sums(e, Period.All, today);
            Is(w.Slots.Count == 7 && w.All.Swipes == 3 && w.All.Filed == 1 && w.All.ClearedBytes == 700 && w.All.Shrunk == 1 && w.All.Cleared == 0, "the report for 7 days");
            Is(y.Slots.Count == 12 && y.All.Swipes == 4 && y.All.ClearedBytes == 1700 && a.All.Swipes == 5, "the report for 12 months and for all time");
            foreach (var s in new[] { w, y, a }) Is(s.Slots.Sum(x => x.T.Swipes) == s.All.Swipes && s.Slots.Sum(x => x.T.ClearedBytes) == s.All.ClearedBytes && s.Hours.Sum(x => x.T.Swipes) == s.All.Swipes && s.Kinds.Sum(x => x.Swipes) == s.All.Swipes, "every chart adds up to the same total");
            Is(w.Hours[21].T.Swipes == 3 && w.LongestRun == 2 && w.BestCount == 2 && a.ActiveDays == 4 && a.Folders[0].Key == @"C:\a" && a.Biggest.Count == 1, "time of day, days in a row, busiest day, folders and files"); var csv = Sums.Csv(e); Is(csv.Split('\n').Length == 6 && !csv.Contains("jpg") && csv.Contains("2025-03-09,1,0,0,0,1,0,700,0,1"), "the spreadsheet file has a line a day and no file names"); st.Dispose();
        }

        /// <summary>A made-up year of swiping, to look at the charts.</summary>
        static int StatsPage(string data)
        {
            string dir = Path.Combine(data, "year"); Directory.CreateDirectory(dir); var r = new Random(4); var lines = new List<string>(); string[] kinds = { @"C:\Pics\Trips\p{0}.jpg", @"C:\Pics\Phone\Screenshot {0}.png", @"D:\Films\clip {0}.mp4" };
            for (int d = 330; d >= 0; d--) if (d < 3 || r.Next(3) > 0) for (int n = r.Next(5, 60), k = 0; k < n; k++)
            {
                int kind = r.Next(10) < 6 ? 0 : r.Next(2) + 1, x = r.Next(100); long size = kind == 2 ? r.Next(20, 900) * 1000000L : r.Next(1, 9) * 900000L; string path = string.Format(kinds[kind], d + "-" + k), what = x < 45 ? "Bin" : x < 82 ? "Keep" : x < 91 ? "Later" : "Filed"; var t = DateTime.Today.AddDays(-d).AddHours(r.Next(100) < 70 ? r.Next(18, 24) : r.Next(8, 18)); if (d == 0) t = DateTime.Today;
                lines.Add(t.Ticks + "\t" + what + "\t" + size + "\t5000\t" + path); if (what == "Bin" && d > 0) lines.Add(t.Ticks + "\tGone\t" + size + "\t5000\t" + path);
            }
            File.WriteAllLines(Path.Combine(dir, "choices.log"), lines); new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var w = new MainWindow(dir, null) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false }; w.Settings.Welcomed = true; w.Show();
            foreach (string theme in new[] { "light", "dark" })
            {
                w.Settings.Theme = theme; w.Paint(); typeof(MainWindow).GetMethod("ShowStats", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(w, null); Pump(300); if (theme == "dark") { w.Report.Show(Period.Month); Pump(200); }
                var v = (System.Windows.Controls.ScrollViewer)w.Report.Parent; for (int n = 0; n < 4; n++) { v.ScrollToVerticalOffset(n * 640); Pump(200); Shot(w, "30-stats-" + theme + "-" + n); }
            }
            var chart = All<Columns>(w).First(); int cw = (int)chart.ActualWidth, ch = (int)chart.ActualHeight, mid = (10 + ch - 24) / 2; var dv = new System.Windows.Media.DrawingVisual(); using (var dc = dv.RenderOpen()) dc.DrawRectangle(new System.Windows.Media.VisualBrush(chart) { Stretch = System.Windows.Media.Stretch.None }, null, new Rect(0, 0, cw, ch));
            var shot = new System.Windows.Media.Imaging.RenderTargetBitmap(cw, ch, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); shot.Render(dv); var px = new int[cw * ch]; shot.CopyPixels(px, cw * 4, 0);
            Func<System.Windows.Media.Brush, int[]> rows = b => { var c = ((System.Windows.Media.SolidColorBrush)b).Color; int want = unchecked((int)(0xFF000000u | (uint)c.R << 16 | (uint)c.G << 8 | c.B)); return Enumerable.Range(0, px.Length).Where(k => px[k] == want).Select(k => k / cw).ToArray(); };
            int[] red = rows(Look.MarkBin), green = rows(Look.MarkKeep), lilac = rows(Look.MarkLater), gold = rows(Look.MarkMove); Is(red.Length > 200 && green.Length > 200 && red.Min() > mid && red.Min() < mid + 5 && green.Max() <= mid && green.Max() > mid - 5 && lilac.Length > 0 && lilac.Max() < mid && gold.Length > 0 && gold.Max() < mid, "0 is in the middle of the chart, with binned below it and the rest above");
            var clock = System.Diagnostics.Stopwatch.StartNew(); w.Report.Show(Period.All); Pump(1); Is(clock.ElapsedMilliseconds < 1000, "the report opens quickly with " + lines.Count + " choices, " + clock.ElapsedMilliseconds + " ms"); w.Close(); Console.WriteLine(bad == 0 ? "ALL GOOD" : bad + " FAILED"); return bad;
        }
        /// <summary>Shows on the real screen for a moment, so it isn't part of test.bat.</summary>
        static int Maximise(string data)
        {
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; var w = new MainWindow(Path.Combine(data, "max"), null) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false }; w.Settings.Welcomed = true; w.Show(); Pump(100); w.WindowState = WindowState.Maximized; Pump(250);
            var c = (FrameworkElement)w.Content; Point a = c.PointToScreen(new Point(0, 0)), b = c.PointToScreen(new Point(c.ActualWidth, c.ActualHeight)); var m = PresentationSource.FromVisual(w).CompositionTarget.TransformToDevice; w.WindowState = WindowState.Normal; w.Close();
            Console.WriteLine("maximised content " + a + " to " + b + ", work area " + SystemParameters.WorkArea + ", scale " + m.M11); return 0;
        }

        static void Browse(MainWindow w, string title, Func<Item, bool> which) { typeof(MainWindow).GetMethod("Browse", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(w, new object[] { title, which }); }
        static int Red(System.Windows.Media.ImageSource s) { var b = s as BitmapSource; if (b == null) return -1; var f = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); var p = new byte[4]; f.CopyPixels(new Int32Rect(b.PixelWidth / 2, b.PixelHeight - 5, 1, 1), p, 4, 0); return p[2] > 200 ? 0 : p[1] > 200 ? 1 : p[0] > 200 ? 2 : 3; }

        /// <summary>GIFs, the grid of a folder, and what happens when a folder inside another one was swiped first.</summary>
        static int BrowsePage(string root, string data)
        {
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; string trips = Path.Combine(root, "Trips");
            var w = new MainWindow(Path.Combine(data, "browse"), null) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false }; w.Settings.Muted = true; w.Settings.Theme = "light"; w.Settings.Skip.Add("Left out"); w.Paint(); w.Settings.Welcomed = true; w.Show();
            w.Open(trips); Pump(1500); var d = Start(w, i => true, "Trips"); d.Press(Key.Left, false, false); d.Press(Key.Right, false, false); d.Press(Key.Up, false, false); Pump(400); Is(d.Current == null && w.Items().All(i => i.Status != Status.None), "every file in the inner folder has a choice");
            w.Open(root.ToUpperInvariant()); Pump(1500); Shot(w, "40-home-above"); Is(All<System.Windows.Controls.TextBlock>(w).Any(t => t.Text.Contains("left to swipe") && t.Text.Contains("3 already swiped")), "the start page says what is left and what was swiped before"); d = Start(w, i => true, "Above"); int left = d.Left; bool clean = true; while (d.Current != null) { if (d.Current.Folder.EndsWith("Trips", StringComparison.OrdinalIgnoreCase)) clean = false; d.Press(Key.Right, false, false); } Is(clean && left == w.Items().Count() - 3, "opening the folder above leaves out what was swiped inside, however the path is typed");
            Is(w.Items().Count(i => i.Status == Status.Bin) == 1 && w.Items().Count(i => i.Status == Status.Later) == 1, "the Bin and Saved for later carry over too"); w.Open(Path.Combine(root, "Phone")); Pump(1200); Is(w.Items().Count() == 5 && w.Items().All(i => i.Status == Status.Keep), "and the other way round");
            foreach (var i in w.Items()) w.Store.Set(i, Status.None);
            d = Start(w, i => i.Name == "moving.gif", "Gif"); var seen = new HashSet<int>(); for (int n = 0; n < 30; n++) { Pump(50); seen.Add(Red(d.Showing.Shown)); } Is(seen.IsSupersetOf(new[] { 0, 1, 2 }) && !seen.Contains(3), "a GIF plays by itself, every frame: " + string.Join(",", seen)); Shot(w, "41-gif");
            d.Press(Key.Space, false, false); Pump(300); int was = Red(d.Showing.Shown); bool still = true; for (int n = 0; n < 12; n++) { Pump(50); if (Red(d.Showing.Shown) != was) still = false; } Is(still, "Space pauses it"); var c = d.Showing; string gif = d.Current.Path; File.Move(gif, gif + ".x"); File.Move(gif + ".x", gif); Is(true, "and the file isn't held");
            w.Settings.AutoPlay = false; d = Start(w, i => i.Name == "moving.gif", "Gif"); Pump(500); was = Red(d.Showing.Shown); Pump(220); still = Red(d.Showing.Shown) == was; Pump(130); Is(still && Red(d.Showing.Shown) == was, "with starting by themselves off, it stands still"); w.Settings.AutoPlay = true;

            w.Open(root); Pump(1800); foreach (var i in w.Items().Where(i => i.Status == Status.Keep && i.Folder.EndsWith("Burst"))) w.Store.Set(i, Status.None); w.Home(); Pump(200); Press(w, "Folders"); Pump(900); Func<int> pics = () => All<System.Windows.Controls.Border>(w).Count(b => b.Width == 64 && b.Background is ImageBrush); var waited = System.Diagnostics.Stopwatch.StartNew(); while (pics() < 7 && waited.ElapsedMilliseconds < 5000) Pump(20); Is(pics() >= 7, "every folder on the screen gets its picture, after " + waited.ElapsedMilliseconds + " ms more"); Shot(w, "42-folders"); Press(w, "See all"); Pump(2500); Shot(w, "43-grid");
            var g = w.Tiles; Is(g != null && g.List.Count == w.Items().Count(i => i.Status != Status.Gone), "a folder opens as a grid with everything in it, " + g.List.Count + " files in " + g.Columns + " columns"); int before = g.Columns; w.Width = 1700; Pump(500); Is(g.Columns > before, "a wider window fits more"); Shot(w, "44-grid-wide"); w.Width = 900; w.Height = 640; Pump(500); Is(g.Columns < before, "a narrow one fewer"); Shot(w, "45-grid-small"); w.Width = 1180; w.Height = 860; Pump(300);
            var slider = All<System.Windows.Controls.Slider>(w).First(s => s.IsVisible); slider.Value = 380; Pump(1500); Is(g.Columns == 2, "the slider makes them larger"); Shot(w, "46-grid-large"); slider.Value = 90; Pump(1500); Is(g.Columns > 8 && w.Settings.GridSize == 90, "and smaller"); w.Settings.Theme = "dark"; slider.Value = 170; Pump(300);
            Press(w, "To swipe"); Pump(300); Is(g.List.Count == 10 && g.List.All(i => i.Status == Status.None), "it can show only what is left"); Press(w, "Swiped"); Pump(300); Is(g.List.Count > 10 && g.List.All(i => i.Status != Status.None), "or only what was swiped"); Press(w, "All"); Pump(200); Press(w, "Biggest"); Pump(300); Is(g.List[0].Size == g.List.Max(i => i.Size), "biggest first"); Press(w, "Oldest"); Pump(200);
            g.Press(Key.Home, false); g.Press(Key.Right, false); g.Press(Key.Down, false); var x = g.List[1 + g.Columns]; Pump(300); Shot(w, "47-chosen"); g.Press(Key.Enter, false); Pump(900); Is(w.LargeKey != null, "Enter opens the chosen one large"); Shot(w, "48-large-photo"); w.LargeKey(Key.Escape); Pump(200);
            var clip = g.List.First(i => i.Name == "wide clip.mp4"); g.Open(clip); Pump(1800); var card = All<Card>(w).Last(); Is(card.Player != null && card.Player.Position.TotalSeconds > 0.3, "a video plays in the large view"); Shot(w, "49-large-video"); var vol = w.LargeBar.Sound; Is(vol.IsVisible && vol.Level.Value == 0 && w.Settings.Muted, "the volume slider is there for a video, and all the way down while the sound is off");
            vol.Level.Value = 25; int at25 = card.Player.Volume; bool on = !w.Settings.Muted; vol.Level.Value = 0; Is(on && at25 == 25 && w.Settings.Muted && w.Settings.Volume == 25, "moving it turns the sound on at that level, and all the way down turns it off"); w.LargeKey(Key.M); Is(!w.Settings.Muted && vol.Level.Value == 25 && card.Player.Volume == 25, "turning the sound on again brings the level back"); w.LargeKey(Key.M);
            Is(new Settings(Path.Combine(data, "browse")).Volume == 25, "the level is remembered"); w.LargeKey(Key.Right); w.LargeKey(Key.Left); Pump(1500); card = All<Card>(w).Last(); Is(card.Item == clip && card.Player != null && card.Player.Volume == 25, "the next video starts at that level"); if (clip.Status == Status.Keep) { Press(w, "✓ Keep"); Pump(150); } Press(w, "Bin"); Pump(200); Is(clip.Status == Status.Bin && File.Exists(clip.Path), "and can be binned there"); Press(w, "✓ Bin"); Is(clip.Status == Status.None, "or taken back"); w.LargeKey(Key.Escape); Pump(300);
            File.Move(clip.Path, clip.Path + ".x"); File.Move(clip.Path + ".x", clip.Path); Is(w.LargeKey == null && card.Player == null, "closing lets go of the video"); g.Open(g.List.First(i => i.Name == "tiny.gif")); Pump(200); Is(!w.LargeBar.Sound.IsVisible, "a GIF has no volume slider"); w.LargeKey(Key.Escape);
            var vd = Start(w, i => i.Name == "wide clip.mp4", "Volume"); Pump(1800); Is(vd.Sound.IsVisible && vd.Showing.Player != null && vd.Showing.Player.Volume == 25, "swiping uses the same level"); vd.Sound.Level.Value = 60; bool same = vd.Showing.Player.Volume == 60 && w.Settings.Volume == 60 && vd.Sound.Level.Value == 60 && All<System.Windows.Controls.TextBlock>(vd.Sound).Any(t => t.Text == "Sound: on"); Pump(60); Shot(w, "51-volume"); vd.Sound.Toggle(); Is(same && w.Settings.Muted, "and has the slider too"); Shot(w, "52-volume-off"); w.Home(); Pump(100); w.Paint(); Browse(w, "Everything", i => true); Pump(1500); Shot(w, "50-grid-dark"); Press(w, "Swipe these"); Pump(300); Is(w.Deck != null && w.Tiles == null, "and the rest can be swiped from here"); w.Close(); Console.WriteLine(bad == 0 ? "ALL GOOD" : bad + " FAILED"); return bad;
        }

        static int Shrink(string root, string data)
        {
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; Shrinker.LeastSaving = 1 << 20;
            var w = new MainWindow(Path.Combine(data, "shrink"), null) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false }; w.Settings.Theme = "dark"; w.Paint(); w.Settings.Welcomed = true; w.Show(); w.Open(root); while (!w.Scan.Done) Pump(50); Pump(900);
            var silent = Named(w.Items(), "silent.mp4"); w.Store.Set(silent, Status.Keep); Press(w, "Shrink videos"); while (!w.Shrinker.Looked) Pump(50); Pump(500); Shot(w, "20-shrink"); List<Clip> c; lock (w.Shrinker.Clips) c = w.Shrinker.Clips.ToList(); foreach (var x in c) Console.WriteLine("      " + x.Item.Name + " " + x.W + "x" + x.H + " " + x.Fps + " fps " + x.Seconds + " s, " + Say.Bytes(x.Item.Size) + " to about " + Say.Bytes(x.After(false)) + " worth " + x.Worth(false));
            Is(string.Join(",", c.Where(x => x.Worth(false)).Select(x => x.Item.Name).OrderBy(x => x)) == "filmed 4k.mp4,silent.mp4,turned.mov" && !c.Any(x => x.Item.Name == "hdr.mp4" || x.Item.Name == "two sounds.mp4"), "offers the big ones, not HDR, two sound tracks or one that is small already");
            // a stop, a file in use, and then all three
            var big = c.First(x => x.Item.Name == "filmed 4k.mp4"); var turned = c.First(x => x.Item.Name == "turned.mov"); var quiet = c.First(x => x.Item == silent); w.Shrinker.Add(big); while (big.Step != Step.Working) Pump(10); Pump(150); big.Cancel = true; while (w.Shrinker.Going) Pump(20); Pump(200);
            Is(big.Step == Step.Idle && File.Exists(big.Item.Path) && Directory.GetFiles(root).Length == 6, "stopping leaves the original and nothing else");
            using (new FileStream(big.Item.Path, FileMode.Open, FileAccess.Read, FileShare.Read)) { w.Shrinker.Add(big); while (w.Shrinker.Going) Pump(20); Pump(200); } Is(big.Step == Step.Failed && File.Exists(big.Item.Path) && Directory.GetFiles(root).Length == 6, "an original that is in use stays, without a second copy: " + big.Note); Shot(w, "21-shrink-failed");
            long sizes = big.Item.Size + turned.Item.Size + silent.Size; for (int n = 0; !Find(w, "Try again"); n++) { if (n > 60) throw new Exception("No button: Try again"); Pump(50); } Pump(100); Press(w, "Shrink all"); Pump(200); w.Yes(); Pump(900); Shot(w, "22-shrinking"); w.Home(); Pump(300); Shot(w, "23-home-shrinking"); while (w.Shrinker.Going) Pump(50); Pump(300); Press(w, "Shrink videos"); Pump(700); Shot(w, "24-shrunk");
            foreach (var x in new[] { big, turned, quiet })
            {
                string to = Path.Combine(root, Path.GetFileNameWithoutExtension(x.Item.Path) + " (small).mp4"); Console.WriteLine("      " + x.Item.Name + ": " + x.Step + " " + x.Note + " " + Say.Bytes(x.Item.Size) + " to " + Say.Bytes(x.Now));
                bool ok = x.Step == Step.Done && !File.Exists(x.Item.Path) && File.Exists(to); Is(ok, "shrinks " + x.Item.Name + ", and the original has left its folder"); if (!ok) continue;
                var made = w.Items().First(i => i.Path == to); var p = Shrinker.Probe(made); int ow, oh; uint rate; x.Target(false, out ow, out oh, out rate);
                bool same = p.W == (x.Turned ? oh : ow) && p.H == (x.Turned ? ow : oh) && Math.Abs(p.Seconds - x.Seconds) < 0.5 && Math.Abs(p.Fps - x.Fps) < 0.1 && p.Sound == x.Sound && p.Created == x.Created && Store.Same(made.Written, x.Item.Written); Is(same, "same length, speed, sound and dates, " + p.W + "x" + p.H + ", " + p.Fps + " fps, " + p.Seconds + " s, " + p.Created + "/" + x.Created); Is(made.Size < x.After(false) * 1.3, "no bigger than promised");
            }
            Is(w.Items().First(i => i.Name == "silent (small).mp4").Status == Status.Keep, "a video you kept is still kept"); var e = w.Store.Since(DateTime.MinValue); Is(e.Shrunk == 3 && e.Kept == 1 && e.ClearedBytes == sizes - big.Now - turned.Now - quiet.Now, "the stats count what was saved");
            Is(!Directory.GetFiles(root).Any(f => f.EndsWith("part")), "no half-finished files are left"); File.WriteAllLines(Path.Combine(data, "sent.txt"), new[] { big.Item.Path, turned.Item.Path, silent.Path });
            var last = c.First(x => x.Item.Name == "already small.mp4"); w.Shrinker.Full = true; w.Shrinker.Add(last); while (last.Step != Step.Working) Pump(5); bool closed = false; w.Closed += (o, x) => closed = true; w.Close(); Is(!closed, "closing waits for the file in hand"); for (int n = 0; n < 200 && !closed; n++) Pump(50); Is(closed && File.Exists(last.Item.Path) && !Directory.GetFiles(root).Any(f => f.EndsWith("part")), "then it closes, with nothing left behind");
            Console.WriteLine(bad == 0 ? "ALL GOOD" : bad + " FAILED"); return bad;
        }

        static void Updates(string dir)
        {
            string exe = Path.Combine(dir, "Declutr.exe"), dd = Path.Combine(dir, "data"); Directory.CreateDirectory(dd); File.WriteAllText(Path.Combine(dd, "choices.log"), "mine"); File.WriteAllText(exe, "old");
            var mine = new System.Security.Cryptography.RSACryptoServiceProvider(2048); var thief = new System.Security.Cryptography.RSACryptoServiceProvider(2048); byte[] app = System.Text.Encoding.UTF8.GetBytes("new app");
            Func<string, System.Security.Cryptography.RSACryptoServiceProvider, string> note = (v, k) =>
            {
                string sha = BitConverter.ToString(new System.Security.Cryptography.SHA256Cng().ComputeHash(app)).Replace("-", "").ToLowerInvariant();
                return "version=" + v + "\nsha256=" + sha + "\nsignature=" + Convert.ToBase64String(k.SignData(System.Text.Encoding.UTF8.GetBytes("Declutr update\n" + v + "\n" + sha), System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1)) + "\n";
            };
            Func<string, byte[], string, Updater> make = (text, file, have) => new Updater(exe, dd, have, mine.ToXmlString(false), (url, most) => url.EndsWith("update.txt") ? System.Text.Encoding.UTF8.GetBytes(text) : file);
            Is(make(note("0.3", thief), app, "0.2").Run() == Found.NotGenuine, "an update signed by someone else is refused");
            Is(make(note("0.3", mine).Replace("version=0.3", "version=0.9"), app, "0.4").Run() == Found.NotGenuine, "an old version dressed up as a new one is refused");
            Is(make(note("0.3", mine), new byte[] { 1, 2 }, "0.2").Run() == Found.NotGenuine, "a changed or half-downloaded file is refused");
            Is(make("<html>sign in to the wifi</html>", app, "0.2").Run() == Found.NotGenuine, "a page that is no update is refused");
            Is(make(note("0.3", mine), app, "0.3").Run() == Found.Nothing && make(note("0.9", mine), app, "0.10").Run() == Found.Nothing, "the same or an older version is left alone");
            Is(new Updater(exe, dd, "0.2", mine.ToXmlString(false), (u, n) => { throw new System.Net.WebException("offline"); }).Run() == Found.NoAnswer && File.ReadAllText(exe) == "old", "no internet is no problem, and the app is untouched so far");
            using (new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.Read)) Is(make(note("0.3", mine), app, "0.2").Run() == Found.CantReplace && File.ReadAllText(exe) == "old", "when the app can't be replaced, the old one stays");
            var up = make(note("0.3", mine), app, "0.2"); Is(up.Run() == Found.Installed && up.NewVersion == "0.3" && File.ReadAllText(exe) == "new app" && File.ReadAllText(Path.Combine(dd, "previous version.exe")) == "old", "a genuine update goes in, and the old app is kept");
            Is(up.Run() == Found.Nothing && File.ReadAllText(Path.Combine(dd, "choices.log")) == "mine" && !File.Exists(exe + ".new"), "it goes in once, and choices are untouched");
        }

        static int Screens(string root, string data, bool videos)
        {
            // ----- the real window, off the screen -----
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var w = new MainWindow(Path.Combine(data, "ui"), null) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false };
            w.Settings.Theme = "light"; w.Paint(); w.Settings.Skip.Add("Left out"); Is(!w.Settings.Muted, "sound is on to begin with"); w.Settings.Muted = true; /* no beeps while testing */ w.Settings.Welcomed = true; w.Show(); w.Home(); Pump(300); Shot(w, "1-welcome");
            var faces = w.FontFamily.GetTypefaces().Select(f => { GlyphTypeface g; return f.TryGetGlyphTypeface(out g) ? g.FontUri.LocalPath.ToLowerInvariant() : ""; }).ToList();
            Is(faces.Any(f => f.EndsWith("hostgrotesk-medium.ttf")) && faces.Any(f => f.EndsWith("hostgrotesk-bold.ttf")), "both weights of Host Grotesk load from inside the app");
            w.Open(root); Pump(2500); Shot(w, "2-home");
            Deck d;
            if (videos)
            {
            d = Start(w, i => i.Folder.EndsWith("Clips"), "Clips"); Pump(600);
            for (int n = 0; n < 4; n++)
            {
                Pump(1500); var v = d.Showing.Player;
                Is(v != null && v.W > 0 && v.Position.TotalSeconds > 0.3, "plays " + d.Current.Name + (v == null ? "" : "  " + v.W + "x" + v.H + ", card " + (int)d.Showing.Width + "x" + (int)d.Showing.Height));
                Shot(w, "3-video-" + d.Current.Name.Replace(' ', '-')); d.Press(Key.Right, false, false);
            }
            w.Close(); Console.WriteLine(bad == 0 ? "ALL GOOD" : bad + " FAILED"); return bad;
            }
            Press(w, "Similar photos"); Pump(3000); Shot(w, "25-similar"); Press(w, "Keep the best, bin the rest"); Pump(400); Shot(w, "26-similar-sorted"); var sim = w.Items().Where(i => i.Status == Status.Bin).ToList(); Is(sim.Count == 2 && sim.All(i => i.Size > 1000000 && File.Exists(i.Path)) && w.Items().Count(i => i.Status == Status.Keep) == 1, "similar photos: one is kept, the rest wait in the Bin");
            typeof(MainWindow).GetMethod("ShowLarge", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(w, new object[] { w.Items().Where(i => i.Folder.EndsWith("Burst")).ToList(), w.Items().First(i => i.Name == "burst 2.jpg"), new Action<Item>(x => { }), false }); Pump(900); Shot(w, "27-large");
            var lg = w.Items().First(i => i.Name == "burst 2.jpg"); var lwas = lg.Status; w.LargeKey(Key.Down); Pump(50); bool b1 = lg.Status == Status.Bin && Find2(w, "✓ In the Bin") && Find2(w, "↑ Take back"); Pump(50); Shot(w, "27-large-binned"); w.LargeKey(Key.Down); b1 &= lg.Status == Status.Bin; w.LargeKey(Key.Up); bool b2 = lg.Status == Status.None; w.LargeKey(Key.Up); Pump(50); bool b3 = lg.Status == Status.Keep && Find2(w, "✓ Kept"); w.LargeKey(Key.Up); b3 &= lg.Status == Status.Keep; Pump(50); Shot(w, "27-large-kept"); w.Store.Set(lg, lwas);
            Is(b1 && b2 && b3, "large: down bins, up takes back, up again keeps"); w.LargeKey(Key.Right); w.LargeKey(Key.Escape); Is(w.LargeKey == null, "a large photo closes again");
            foreach (var i in w.Items()) if (i.Status != Status.None) w.Store.Set(i, Status.None);
            d = Start(w, i => !i.Folder.EndsWith("Clips"), "Everything else"); Pump(1200); Shot(w, "4-photo");
            d.Press(Key.M, false, false); Is(!new Settings(Path.Combine(data, "ui")).Muted, "turning sound on is remembered"); d.Press(Key.M, false, false); Is(new Settings(Path.Combine(data, "ui")).Muted, "and so is turning it off");
            var first = d.Current; d.Press(Key.Left, false, false); Pump(90); Shot(w, "5-binning"); Pump(500);
            Is(first.Status == Status.Bin && File.Exists(first.Path), "left arrow bins, and the file stays where it is");
            var second = d.Current; d.Press(Key.Left, true, false); Is(d.Current == second, "holding the key down doesn't swipe on");
            d.Press(Key.Down, false, false); Pump(400); Is(d.Current == first && first.Status == Status.None, "undo brings it back");
            for (int n = 0; n < 5; n++) d.Press(n % 2 == 0 ? Key.Left : Key.Right, false, false);
            Pump(800); Is(d.Showing != null && d.Showing.Item == d.Current, "five quick presses keep up");
            for (int n = 0; n < 5; n++) d.Press(Key.Z, false, true); Pump(400); Is(d.Current == first && w.Items().Count(i => i.Status == Status.Bin) == 0, "Ctrl+Z five times undoes all five");
            string sorted = Path.Combine(data, "Sorted"); Directory.CreateDirectory(sorted); w.Settings.MoveTo = sorted; var goes = d.Current; int had = d.Left; d.Press(Key.F, false, false); Pump(120); Shot(w, "5-moving"); Pump(900); Is(!File.Exists(goes.Path) && File.Exists(Path.Combine(sorted, goes.Name)) && d.Left == had - 1 && d.Current != goes, "F moves the file to your folder and goes on");
            d.Press(Key.Z, false, true); Pump(1000); Is(File.Exists(goes.Path) && !File.Exists(Path.Combine(sorted, goes.Name)) && d.Current == goes && d.Left == had && goes.Status == Status.None && d.Showing != null && !d.Showing.Failed, "undo brings it back");
            d.Press(Key.Up, false, false); Is(first.Status == Status.Later, "up saves for later");
            while (d.Current != null) { if (d.Current.Name == "turned.jpg" || d.Current.Name == "broken.jpg" || d.Current.Name == "broken.mp4" || d.Current.Name.EndsWith(".webp")) { Pump(1500); Shot(w, "6-" + (d.Current.Name.EndsWith(".webp") ? "webp" : d.Current.Name.Replace('.', '-'))); if (d.Current.Name == "turned.jpg") Is(d.Showing.Height > d.Showing.Width, "a photo taken upright is shown upright"); } d.Press(Key.Left, false, false); }
            Pump(500); Shot(w, "7-finished"); w.Settings.Theme = "dark"; w.Paint(); w.ShowBin(); Pump(900); Shot(w, "8-bin-dark"); 
            var bin = w.Items().Where(i => i.Status == Status.Bin).ToList(); string sent = null; w.Emptied = s => sent = s;
            var locked = Named(bin, "broken.jpg");
            using (new FileStream(locked.Path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Press(w, "Empty the Bin"); Pump(300); Shot(w, "9-ask"); Is(bin.All(i => File.Exists(i.Path)), "nothing is deleted before the answer"); w.Yes();
                for (int n = 0; n < 100 && sent == null; n++) Pump(200);
            }
            Pump(500); Shot(w, "10-emptied"); Console.WriteLine("      " + sent);
            foreach (var i in bin) Console.WriteLine("      " + (File.Exists(i.Path) ? "still there " : "gone        ") + i.Status + "  " + i.Name + "  " + i.Problem);
            Is(File.Exists(locked.Path) && locked.Status == Status.Bin && locked.Problem != null, "a file that is open elsewhere stays, with the reason");
            Is(bin.All(i => File.Exists(i.Path) == (i.Status == Status.Bin)), "the app's list matches the disk"); Is(File.Exists(first.Path), "saved for later is untouched");
            File.WriteAllLines(Path.Combine(data, "sent.txt"), bin.Where(i => i.Status == Status.Gone).Select(i => i.Path));

            Is(Recycle.MoveToPile(locked, root) == Fate.Moved && File.Exists(Path.Combine(root, Scanner.PileName, "Broken", "broken.jpg")), "moving to a folder keeps the subfolder");
            w.Home(); Pump(1200); Shot(w, "11-home-dark"); Press(w, "Months"); Pump(700); Shot(w, "12-months"); w.Home(); Pump(200); Press(w, "Folders"); Pump(700); Shot(w, "13-folders");
            w.Home(); Pump(200); Press(w, "Exact copies"); Pump(1500); Shot(w, "14-copies"); w.Listen(Act.Bin); Pump(300); Shot(w, "15-settings");
            w.ShowSettings(); Pump(200); w.SettingsView.ScrollToVerticalOffset(520); Pump(100); double at = w.SettingsView.VerticalOffset; Shot(w, "19-settings-down"); Press(w, "Same as Windows"); Pump(200); Is(at > 200 && w.SettingsView.VerticalOffset == at && w.Settings.Theme == "system", "Settings stays where it was scrolled to when the colours change"); Press(w, "Light"); Pump(200); Is(w.SettingsView.VerticalOffset == at && !Look.Dark && w.Settings.Theme == "light", "one press picks a colour, whichever was chosen"); Shot(w, "19-settings-light"); Press(w, "On"); Pump(100); Is(w.SettingsView.VerticalOffset == at, "and when something is switched"); Press(w, "Off"); Pump(100); Press(w, "Dark"); Pump(200); Is(Look.Dark && new Settings(Path.Combine(data, "ui")).Theme == "dark", "and it is remembered");
            Is(Asks(w, data, () => { throw new System.Net.WebException("offline"); }).StartsWith("GitHub didn't answer"), "searching without internet says so"); Shot(w, "20-search-offline");
            Is(Asks(w, data, () => "version=" + App.Version + "\nsha256=0\nsignature=0") == "You have the newest version, " + App.Version + ".", "searching says when there is nothing new"); Shot(w, "21-search-nothing");
            string fake = Path.Combine(data, "app", "Declutr.exe"); Directory.CreateDirectory(Path.GetDirectoryName(fake)); File.WriteAllText(fake, "old"); w.Home(); Pump(200); w.Settings.LastVersion = "0.1";
            var k = new System.Security.Cryptography.RSACryptoServiceProvider(2048); byte[] app = { 1, 2, 3 }; string sha = BitConverter.ToString(new System.Security.Cryptography.SHA256Cng().ComputeHash(app)).Replace("-", "").ToLowerInvariant();
            string note = "version=99.0\nsha256=" + sha + "\nsignature=" + Convert.ToBase64String(k.SignData(System.Text.Encoding.UTF8.GetBytes("Declutr update\n99.0\n" + sha), System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1));
            w.StartUpdates(new Updater(fake, data, App.Version, k.ToXmlString(false), (u, n) => u.EndsWith("update.txt") ? System.Text.Encoding.UTF8.GetBytes(note) : app)); Pump(900); Shot(w, "17-update");
            Is(File.ReadAllBytes(fake).Length == 3 && w.Settings.LastVersion == App.Version, "an update goes in by itself while the app is open"); w.ShowSettings(); Pump(300); Shot(w, "18-settings"); Is(Says(w, "Version 99.0 is ready.") && Says(w, "Restart to update"), "Settings offers the new version too");
            var tot = w.Store.Since(DateTime.MinValue); w.Home(); Pump(200); Press(w, "Stats"); Pump(400); Shot(w, "16-stats"); Is(tot.Cleared == bin.Count(i => i.Status == Status.Gone) && tot.ClearedBytes == bin.Where(i => i.Status == Status.Gone).Sum(i => i.Size), "stats match what was really sent to the Recycle Bin");
            w.Home(); Pump(200); Press(w, "Restart to update"); Is(w.Restart, "the update button closes the app and asks for a restart"); Pump(200); Console.WriteLine(bad == 0 ? "ALL GOOD" : bad + " FAILED"); return bad;
        }

        /// <summary>Presses the search button while the check from opening is still busy, and returns what Settings says at the end.</summary>
        static string Asks(MainWindow w, string data, Func<string> note)
        {
            string exe = Path.Combine(data, "ask.exe"); File.WriteAllText(exe, "old"); w.Settings.Updates = true; w.StartUpdates(new Updater(exe, data, App.Version, "", (u, n) => { System.Threading.Thread.Sleep(400); return System.Text.Encoding.UTF8.GetBytes(note()); }));
            w.ShowSettings(); Pump(100); Press(w, "Search for updates"); Pump(50); Is(Says(w, "Searching…") && Says(w, "Asking GitHub…"), "the search button shows that it is busy"); Pump(900); Is(Says(w, "Search for updates"), "and can be pressed again");
            return All<System.Windows.Controls.TextBlock>(w).Select(t => t.Text).First(t => t.StartsWith("GitHub") || t.StartsWith("You have"));
        }
        static bool Says(MainWindow w, string s) { return All<System.Windows.Controls.TextBlock>(w).Any(t => t.Text == s); }
        static IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject
        {
            for (int n = 0; n < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); n++) { var c = System.Windows.Media.VisualTreeHelper.GetChild(o, n); if (c is T) yield return (T)c; foreach (var x in All<T>(c)) yield return x; }
        }

        static Deck Start(MainWindow w, Func<Item, bool> which, string title)
        {
            var m = typeof(MainWindow).GetMethod("Swipe", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); m.Invoke(w, new object[] { title, which }); return w.Deck;
        }
        static bool Find2(DependencyObject o, string text) { return All<System.Windows.Controls.TextBlock>(o).Any(t => t.Text == text); }
        static void Press(DependencyObject o, string text) { if (!Find(o, text)) throw new Exception("No button: " + text); }
        static bool Find(DependencyObject o, string text)
        {
            var b = o as System.Windows.Controls.Button;
            if (b != null && Says(b, text)) { b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); return true; }
            for (int n = 0; n < VisualTreeHelper.GetChildrenCount(o); n++) if (Find(VisualTreeHelper.GetChild(o, n), text)) return true; return false;
        }
        static bool Says(DependencyObject o, string text)
        {
            var t = o as System.Windows.Controls.TextBlock; if (t != null && t.Text == text) return true;
            for (int n = 0; n < VisualTreeHelper.GetChildrenCount(o); n++) if (Says(VisualTreeHelper.GetChild(o, n), text)) return true; return false;
        }
    }
}
