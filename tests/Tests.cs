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
            var w = new MainWindow(Path.Combine(data, "speedui"), null) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false }; w.Show(); w.Open(root);
            while (!w.Scan.Done || w.Items().Count() < all.Count) Pump(100);
            t.Restart(); w.Home(); Pump(1); long home = t.ElapsedMilliseconds; t.Restart(); var d = Start(w, i => true, "All"); Pump(1); long deck = t.ElapsedMilliseconds; t.Restart(); for (int n = 0; n < 50; n++) { d.Press(n % 2 == 0 ? Key.Left : Key.Right, false, false); Pump(1); } long swipe = t.ElapsedMilliseconds / 50;
            Console.WriteLine("      start page " + home + " ms, swipe page " + deck + " ms, each swipe " + swipe + " ms"); Is(home < 1500 && deck < 1500 && swipe < 100, "stays quick with " + all.Count + " files"); w.Close(); return bad;
        }
        static List<Item> ScanAll(string root, Store s, params string[] skip) { var c = new Scanner(root); c.Start(s, skip); c.Wait(); return c.Snapshot(); }
        static Item Named(IEnumerable<Item> l, string n) { return l.First(i => i.Name == n); }

        [STAThread]
        static int Main(string[] a)
        {
            string root = Path.GetFullPath(a[0]), data = Path.GetFullPath(a[1]); shots = Path.GetFullPath(a[2]); Directory.CreateDirectory(shots);
            if (a.Length > 3 && a[3] == "screens") return Screens(root, data, false);
            if (a.Length > 3 && a[3] == "videos") return Screens(root, data, true);
            if (a.Length > 3 && a[3] == "speed") return Speed(root, data);
            var near = new DateTime(2025, 12, 25);
            Is(Media.DateOf("IMG_20230412_1.jpg", near) == new DateTime(2023, 4, 12), "date from a phone name");
            Is(Media.DateOf("image_01_24122025.jpg", near) == new DateTime(2025, 12, 24), "date written day first");
            Is(Media.DateOf("x 99999999.jpg", near) == near, "a number that is no date is ignored");
            Is(Recycle.Fits(10, 0, 100) == Fate.Recycled && Recycle.Fits(200, 0, 100) == Fate.TooBig && Recycle.Fits(50, 60, 100) == Fate.BinFull, "too big or full is refused");
            Is(!Recycle.Room.For(@"\\localhost\nothing\x.jpg").HasBin, "a network place counts as having no Recycle Bin");

            var st = new Store(Path.Combine(data, "core")); var all = ScanAll(root, st, "Left out");
            Console.WriteLine("      found " + all.Count + ": " + string.Join(", ", all.Select(i => i.Name)));
            Is(all.Count == 18, "finds every dummy photo and video, and only those");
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
            Updates(Path.Combine(data, "update"));
            var set = new Settings(Path.Combine(data, "core")); set.SetKey(Act.Keep, Key.Left);
            Is(set.Keys[Act.Keep] == Key.Left && set.Keys[Act.Bin] == Key.Right && set.Mirrored, "taking another action's key swaps them, and dragging turns round");
            Is(!set.SetKey(Act.Bin, Key.Escape), "Escape can't be taken"); set.SetKey(Act.Keep, Key.K); set.Save();
            Is(new Settings(Path.Combine(data, "core")).Keys[Act.Keep] == Key.K, "keys are saved");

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
            w.Settings.Theme = "light"; Look.Use("light"); w.Background = Look.Back; w.Settings.Skip.Add("Left out"); Is(!w.Settings.Muted, "sound is on to begin with"); w.Settings.Muted = true; /* no beeps while testing */ w.Show(); w.Home(); Pump(300); Shot(w, "1-welcome");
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
            d = Start(w, i => !i.Folder.EndsWith("Clips"), "Everything else"); Pump(1200); Shot(w, "4-photo");
            d.Press(Key.M, false, false); Is(!new Settings(Path.Combine(data, "ui")).Muted, "turning sound on is remembered"); d.Press(Key.M, false, false); Is(new Settings(Path.Combine(data, "ui")).Muted, "and so is turning it off");
            var first = d.Current; d.Press(Key.Left, false, false); Pump(90); Shot(w, "5-binning"); Pump(500);
            Is(first.Status == Status.Bin && File.Exists(first.Path), "left arrow bins, and the file stays where it is");
            var second = d.Current; d.Press(Key.Left, true, false); Is(d.Current == second, "holding the key down doesn't swipe on");
            d.Press(Key.Down, false, false); Pump(400); Is(d.Current == first && first.Status == Status.None, "undo brings it back");
            for (int n = 0; n < 5; n++) d.Press(n % 2 == 0 ? Key.Left : Key.Right, false, false);
            Pump(800); Is(d.Showing != null && d.Showing.Item == d.Current, "five quick presses keep up");
            for (int n = 0; n < 5; n++) d.Press(Key.Z, false, true); Pump(400); Is(d.Current == first && w.Items().Count(i => i.Status == Status.Bin) == 0, "Ctrl+Z five times undoes all five");
            d.Press(Key.Up, false, false); Is(first.Status == Status.Later, "up saves for later");
            while (d.Current != null) { if (d.Current.Name == "turned.jpg" || d.Current.Name == "broken.jpg" || d.Current.Name == "broken.mp4" || d.Current.Name.EndsWith(".webp")) { Pump(1500); Shot(w, "6-" + (d.Current.Name.EndsWith(".webp") ? "webp" : d.Current.Name.Replace('.', '-'))); if (d.Current.Name == "turned.jpg") Is(d.Showing.Height > d.Showing.Width, "a photo taken upright is shown upright"); } d.Press(Key.Left, false, false); }
            Pump(500); Shot(w, "7-finished"); w.Settings.Theme = "dark"; Look.Use("dark"); w.Background = Look.Back; w.ShowBin(); Pump(900); Shot(w, "8-bin-dark"); 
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
            string fake = Path.Combine(data, "app", "Declutr.exe"); Directory.CreateDirectory(Path.GetDirectoryName(fake)); File.WriteAllText(fake, "old"); w.Home(); Pump(200); w.Settings.LastVersion = "0.1";
            var k = new System.Security.Cryptography.RSACryptoServiceProvider(2048); byte[] app = { 1, 2, 3 }; string sha = BitConverter.ToString(new System.Security.Cryptography.SHA256Cng().ComputeHash(app)).Replace("-", "").ToLowerInvariant();
            string note = "version=99.0\nsha256=" + sha + "\nsignature=" + Convert.ToBase64String(k.SignData(System.Text.Encoding.UTF8.GetBytes("Declutr update\n99.0\n" + sha), System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1));
            w.StartUpdates(new Updater(fake, data, App.Version, k.ToXmlString(false), (u, n) => u.EndsWith("update.txt") ? System.Text.Encoding.UTF8.GetBytes(note) : app)); Pump(900); Shot(w, "17-update");
            Is(File.ReadAllBytes(fake).Length == 3 && w.Settings.LastVersion == App.Version, "an update goes in by itself while the app is open"); w.ShowSettings(); Pump(300); Shot(w, "18-settings");
            var tot = w.Store.Since(DateTime.MinValue); w.Home(); Pump(200); Press(w, "Stats"); Pump(400); Shot(w, "16-stats"); Is(tot.Cleared == bin.Count(i => i.Status == Status.Gone) && tot.ClearedBytes == bin.Where(i => i.Status == Status.Gone).Sum(i => i.Size), "stats match what was really sent to the Recycle Bin");
            w.Home(); Pump(200); Press(w, "Restart to update"); Is(w.Restart, "the update button closes the app and asks for a restart"); Pump(200); Console.WriteLine(bad == 0 ? "ALL GOOD" : bad + " FAILED"); return bad;
        }

        static Deck Start(MainWindow w, Func<Item, bool> which, string title)
        {
            var m = typeof(MainWindow).GetMethod("Swipe", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); m.Invoke(w, new object[] { title, which }); return w.Deck;
        }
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
