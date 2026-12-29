// The window, the start page, and the lists: months, folders, exact copies, the Bin and settings.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Declutr
{
    partial class MainWindow : Window
    {
        public readonly Store Store; public readonly Settings Settings; public readonly Pictures Pics;
        public Scanner Scan = new Scanner(""); public Updater Updater; public bool Restart;
        public Copies Copies;
        readonly Grid page = new Grid(), over = new Grid();
        readonly DispatcherTimer beat; const double BarHeight = 36; readonly DockPanel bar = new DockPanel();
        Action refresh; bool sawDone; Act? listening;
        List<Item> snap = new List<Item>();
        public Deck Deck { get { return page.Children.Count > 0 ? page.Children[0] as Deck : null; } }

        public MainWindow(string dataDir, string folder)
        {
            Store = new Store(dataDir); Settings = new Settings(dataDir); Pics = new Pictures(Dispatcher);
            Title = App.Name + " " + App.Version; Width = 1180; Height = 860; MinWidth = 900; MinHeight = 640; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = Look.Letters(dataDir); UseLayoutRounding = true; AllowDrop = true;
            var inside = new Grid(); inside.Children.Add(page); inside.Children.Add(over);
            var root = new Grid(); root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(BarHeight) }); root.RowDefinitions.Add(new RowDefinition()); root.Children.Add(bar); root.Children.Add(Look.At(inside, 1)); Content = root;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = BarHeight - 6, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            // A maximised window hangs a little over the edges of the screen, so pull its contents back in.
            StateChanged += (s, e) => { var b = SystemParameters.WindowResizeBorderThickness; root.Margin = WindowState == WindowState.Maximized ? b : new Thickness(0); PaintBar(); };
            Mover = new Mover(Dispatcher, Store) { Busy = Work }; Paint();
            PreviewKeyDown += OnKey; PreviewMouseUp += (s, e) => { if (e.ChangedButton != MouseButton.XButton1) return; e.Handled = true; string on = over.Children.Count > 0 ? over.Tag as string : null; if (on == "large" && LargeKey != null) LargeKey(Key.Escape); else if (on == "ask") CloseAsk(); else if (on == null && Scan.Root != "") Back(); };
            Drop += (s, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null && f.Length > 0) OpenAll(f.Select(x => Directory.Exists(x) ? x : Path.GetDirectoryName(x))); };
            Closed += (s, e) => { if (Deck != null) Deck.Leave(); Scan.Stop(); if (Copies != null) Copies.Stop = true; if (Similar != null) Similar.Stop = true; if (Shrinker != null) Shrinker.Stop = true; Store.Dispose(); };
            beat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; beat.Tick += (s, e) => Beat(); beat.Start();
            var start = !string.IsNullOrEmpty(folder) ? new List<string> { folder } : Remembered(); if (start.Any(Directory.Exists)) OpenAll(start); else Intro(1);
        }

        // ----- updates -----
        readonly List<Action<Found>> waiting = new List<Action<Found>>();      // who wants the answer of the check that is running
        bool searching; string found;
        public void StartUpdates(Updater u)
        {
            Updater = u;
            if (Settings.LastVersion != App.Version) { if (Settings.LastVersion != "") Toast(App.Name + " was updated to version " + App.Version + "."); Settings.LastVersion = App.Version; Settings.Save(); }
            if (Settings.Updates) Check(f => { if (f == Found.Installed && Deck == null) Toast("Version " + Updater.NewVersion + " is ready. It starts the next time you open " + App.Name + "."); });
        }
        void Check(Action<Found> then)
        {
            if (Updater == null) return; waiting.Add(then); if (waiting.Count > 1) return;
            var t = new Thread(() => { Found f = Updater.Run(); Dispatcher.BeginInvoke(new Action(() => { var all = waiting.ToArray(); waiting.Clear(); if (f == Found.Installed && refresh != null) refresh(); foreach (var a in all) a(f); if (settingsBody != null) ShowSettingsBody(); })); });
            t.IsBackground = true; t.Start();
        }
        void Search()
        {
            if (searching || Updater == null) return; searching = true; ShowSettingsBody();
            Check(f => { searching = false; found = f == Found.Nothing ? "You have the newest version, " + App.Version + "." : f == Found.NoAnswer ? "GitHub didn't answer. Check the internet connection and try again."
                : f == Found.NotGenuine ? "The new version couldn't be checked, so it wasn't installed." : f == Found.CantReplace ? "There is a new version, but this folder can't be changed. Download it from GitHub." : null; });
        }

        public void Paint() { Look.Use(Settings.Theme); Background = Look.Back; Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = Look.ThinScroll(); PaintBar(); }
        /// <summary>The window's own bar: grey in the dark look and white in the light one. Windows 10 can't colour its bar for one app.</summary>
        void PaintBar()
        {
            bar.Children.Clear(); bar.Background = Look.Bar;
            var buttons = Look.Row(BarButton("M0,5 H10", "Minimise", () => WindowState = WindowState.Minimized, false), WindowState == WindowState.Maximized ? BarButton("M0,3 H7 V10 H0 Z M3,3 V0 H10 V7 H7", "Restore", () => WindowState = WindowState.Normal, false) : BarButton("M0,0 H10 V10 H0 Z", "Maximise", () => WindowState = WindowState.Maximized, false), BarButton("M0,0 L10,10 M10,0 L0,10", "Close", Close, true));
            DockPanel.SetDock(buttons, Dock.Right); bar.Children.Add(buttons);
            var icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); var picture = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); picture.Freeze(); icon.Dispose();
            var name = Look.T(Title, 13, Look.Text); name.VerticalAlignment = VerticalAlignment.Center; var small = new Image { Source = picture, Width = 18, Height = 18, Margin = new Thickness(12, 0, 8, 0) }; RenderOptions.SetBitmapScalingMode(small, BitmapScalingMode.HighQuality);
            bar.Children.Add(Look.Row(small, name));
        }
        static Border BarButton(string shape, string says, Action go, bool red)
        {
            var p = new System.Windows.Shapes.Path { Data = Geometry.Parse(shape), Stroke = Look.Text, StrokeThickness = 1, SnapsToDevicePixels = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var b = new Border { Width = 46, Background = Brushes.Transparent, Child = p, ToolTip = says }; System.Windows.Automation.AutomationProperties.SetName(b, says); WindowChrome.SetIsHitTestVisibleInChrome(b, true); bool down = false;
            b.MouseEnter += (s, e) => { b.Background = red ? Look.CloseRed : Look.Hair; if (red) p.Stroke = Look.White; }; b.MouseLeave += (s, e) => { down = false; b.Background = Brushes.Transparent; p.Stroke = Look.Text; };
            b.MouseLeftButtonDown += (s, e) => { down = true; e.Handled = true; }; b.MouseLeftButtonUp += (s, e) => { if (down) { down = false; go(); } }; return b;
        }

        // ----- the files -----
        public IEnumerable<Item> Items() { return snap; }
        public void Total(Func<Item, bool> which, out int n, out long size) { n = 0; size = 0; foreach (var i in snap) if (which(i)) { n++; size += i.Size; } }
        /// <summary>Binned files from folders that aren't open. There is one Bin for all of them.</summary>
        List<Item> elsewhere = new List<Item>(); int unplugged;
        public List<Item> Binned() { return snap.Concat(elsewhere).Where(i => i.Status == Status.Bin).ToList(); }
        public void Binned(out int n, out long size) { var b = Binned(); n = b.Count; size = b.Sum(i => i.Size); }
        void FindElsewhere()
        {
            elsewhere = new List<Item>(); unplugged = 0; var scan = Scan; var skip = Settings.Skip.ToList();      // on its own thread, because a sleeping or network drive can take a while
            var t = new Thread(() => { int away; var found = Store.Elsewhere(scan.Roots, skip, out away); Dispatcher.BeginInvoke(new Action(() => { if (scan != Scan) return; elsewhere = found; unplugged = away; if (Deck != null) Deck.Words(); else if (refresh != null) refresh(); })); }) { IsBackground = true }; t.Start();
        }
        public string Short(string folder)
        {
            string root = Scan.RootOf(folder); if (root == null) return folder; string r = root.TrimEnd('\\'), name = Path.GetFileName(r), rest = folder.Length > r.Length + 1 ? folder.Substring(r.Length + 1) : "";
            if (Scan.Roots.Length > 1) return name == "" || Scan.Roots.Count(x => string.Equals(Path.GetFileName(x.TrimEnd('\\')), name, StringComparison.OrdinalIgnoreCase)) > 1 ? folder : rest == "" ? name : name + "\\" + rest;      // which of the open folders it is matters too
            return rest != "" ? rest : name == "" ? r : name;
        }
        List<string> Remembered() { return new[] { Settings.Folder }.Concat(Settings.Also).Where(f => f != "").ToList(); }
        string Places() { var r = Scan.Roots; return r.Length <= 1 ? Scan.Root : r.Length == 2 ? r[0] + " and " + r[1] : Say.Count(r.Length, "folder", "folders"); }

        public void Open(string folder) { OpenAll(new[] { folder }); }
        /// <summary>Opens these together, as if they were one. A folder on a drive that isn't connected is remembered for the next time.</summary>
        public void OpenAll(IEnumerable<string> folders)
        {
            if (Shrinker != null && Shrinker.Going) { Toast("Wait until the videos are done, or stop them first."); return; }
            Scan.Stop(); if (Copies != null) { Copies.Stop = true; Copies = null; } if (Similar != null) { Similar.Stop = true; Similar = null; } if (Shrinker != null) { Shrinker.Stop = true; Shrinker = null; }
            var all = Scanner.Tidy(folders); var there = all.Where(Directory.Exists).ToList(); if (there.Count == 0) there = all;
            Scan = new Scanner(there.ToArray()); snap = new List<Item>(); sawDone = false;
            Settings.Folder = all[0]; Settings.Also = all.Skip(1).ToList(); Settings.Save();
            Scan.Start(Store, Settings.Skip); FindElsewhere(); if (intro == 1 && !Settings.Welcomed) Intro(2); else Home(); if (there.Count < all.Count) Toast(string.Join(" and ", all.Except(there)) + (all.Count - there.Count == 1 ? " isn't" : " aren't") + " connected, so it is left out for now.");
        }

        void Beat()
        {
            if (sawDone) return;
            bool done = Scan.Done; snap = Scan.Snapshot();
            if (Scan.Root != "" && done)
            {
                // Both checks start now, so their pages are ready sooner. They remember what they read, so the next time is quick.
                sawDone = true; Copies = new Copies(); Copies.Start(snap.ToList(), Store); Similar = new Similar { After = Copies }; Similar.Start(snap.ToList(), Store);
            }
            if (Deck != null) { if (done && Scan.Root != "" || Deck.Current == null) Deck.Refill(true); }
            else if (refresh != null) refresh();
        }

        void Ask() { string f = FolderPicker.Ask(this, Settings.Folder); if (f != null) Open(f); }
        void AskMore() { string f = FolderPicker.Ask(this, Settings.Folder, "Choose a folder to open as well"); if (f != null) More(f); }
        public void More(string f)
        {
            if (Scan.RootOf(Path.GetFullPath(f)) != null) { Toast("That folder is already open."); return; } OpenAll(Remembered().Concat(new[] { f }));
        }
        void ShowFolders()
        {
            var body = new StackPanel(); Action draw = () =>
            {
                body.Children.Clear();
                foreach (string f0 in Remembered())
                {
                    string f = f0; bool open = Scan.Roots.Contains(f, StringComparer.OrdinalIgnoreCase); int n; long size; Total(i => i.Status != Status.Gone && !i.Missing && Scan.RootOf(i.Path) == f, out n, out size);
                    body.Children.Add(Strip(Look.Gap(Look.Icon(Look.IFolder, 24, Look.Text), 12, 8, 6, 8), Look.Col(Look.T(f, 16, Look.Text, true), Look.T(!open ? "Not connected, so it is left out for now" : Say.Files(n, size) + (Scan.Done ? "" : " so far"), 14, Look.Soft)), Look.Btn(Look.T("Take out", 14, Look.Text, true), Look.Back, () => { var left = Remembered(); left.RemoveAll(x => x == f); OpenAll(left); if (left.Count > 1) ShowFolders(); })));
                }
            };
            Turn(Frame("Open folders", "They are looked at together, so copies and similar photos are found across all of them. Taking one out leaves its files as they are.", new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, Look.Quiet("Open another one instead", Ask), Look.Bold("Add a folder", AskMore)), draw, draw); draw();
        }

        /// <summary>A page that Back can return to. Return brings it up to date.</summary>
        class Stop { public UIElement Page; public Action Refresh, Return; public double Y; }
        readonly Stack<Stop> trail = new Stack<Stop>(); Stop here;
        void Put(Stop s) { if (Deck != null) Deck.Leave(); introKey = null; page.Children.Clear(); page.Children.Add(s.Page); here = s; refresh = s.Refresh; listening = null; }
        void Turn(UIElement e, Action again, Action back = null)
        {
            if (here != null && here.Return != null) { var l = ListOn(here.Page); here.Y = l == null ? 0 : l.VerticalOffset; trail.Push(here); }
            Put(new Stop { Page = e, Refresh = again, Return = back });
        }
        /// <summary>To the page you came from, at the same place in its list.</summary>
        public void Back()
        {
            if (trail.Count == 0) { Home(); return; }
            var s = trail.Pop(); Put(s); s.Return(); page.UpdateLayout(); var l = ListOn(s.Page); if (l != null) { l.ScrollToVerticalOffset(s.Y); l.UpdateLayout(); }
        }
        static ScrollViewer ListOn(DependencyObject o)      // not the grid: that keeps its own place
        {
            for (int n = 0; n < VisualTreeHelper.GetChildrenCount(o); n++) { var c = VisualTreeHelper.GetChild(o, n); if (c is Tiles) return null; var v = c as ScrollViewer ?? ListOn(c); if (v != null) return v; }
            return null;
        }

        void OnKey(object s, KeyEventArgs e)
        {
            Key k = e.Key == Key.System ? e.SystemKey : e.Key;
            if (over.Children.Count > 0 && over.Tag != null) { if (LargeKey != null && (string)over.Tag == "large") LargeKey(k); else if (k == Key.Escape && (string)over.Tag == "ask") CloseAsk(); else if ((string)over.Tag == "ask") return; e.Handled = true; return; }
            if (listening != null)
            {
                e.Handled = true; Act a = listening.Value;
                if (k == Key.Escape) { listening = null; ShowSettingsBody(); return; }
                if (Settings.SetKey(a, k)) { Settings.Save(); listening = null; ShowSettingsBody(); }
                return;
            }
            if (introKey != null && k != Key.Escape && k != Key.Tab) { if (!e.IsRepeat) introKey(k); e.Handled = true; return; }
            if (Deck != null)
            {
                if (k == Key.Escape) { Back(); e.Handled = true; }
                else if ((Keyboard.Modifiers & ModifierKeys.Alt) == 0) e.Handled = Deck.Press(k, e.IsRepeat, (Keyboard.Modifiers & ModifierKeys.Control) != 0, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
            }
            else if (k == Key.Escape && Scan.Root != "") { Back(); e.Handled = true; }
        }

        // ----- start page -----
        int intro; Action<Key> introKey;      // intro: the welcome step on screen, or 0
        public int IntroStep { get { return intro; } }
        FrameworkElement Welcome()
        {
            var c = Look.Col(Look.T(App.Name, 52, Look.Text, true), Look.Wrap(Look.T("Go through your photos, videos and documents one at a time. Left to bin, right to keep.", 18, Look.Soft, false, 6)),
                Look.Gap(Look.Bold("Choose a folder", Ask), 0, 28), Look.T("Or drop a folder here. Your files never leave your PC.", 14, Look.Soft, false, 16));
            foreach (FrameworkElement e in c.Children) e.HorizontalAlignment = HorizontalAlignment.Center;
            return c;
        }

        static bool Fresh(Item i) { return i.Status == Status.None && !i.Missing; }

        public void Home()
        {
            trail.Clear(); here = null;
            if (Scan.Root == "") { Intro(1); return; } intro = 0;
            string shown = null; Grid host = new Grid();
            Action draw = () =>
            {
                int all = 0, done = 0, vid = 0, pho = 0, sho = 0, doc = 0, bin = 0, lat = 0; long allB = 0, vidB = 0, docB = 0, phoB = 0, shoB = 0, binB = 0, latB = 0;
                Binned(out bin, out binB);
                foreach (var i in snap)
                {
                    if (i.Status == Status.Gone) continue;
                    if (i.Status == Status.Later) { lat++; latB += i.Size; }
                    if (!Fresh(i)) { if (!i.Missing) done++; continue; }
                    all++; allB += i.Size;
                    if (i.Video) { vid++; vidB += i.Size; } else if (i.Paper != null) { doc++; docB += i.Size; } else { pho++; phoB += i.Size; if (i.Screenshot) { sho++; shoB += i.Size; } }
                }
                string sig = string.Join("|", all, allB, done, vid, pho, sho, doc, bin, lat, Scan.Done, Width, Shrinker != null && Shrinker.Going, Updater == null ? null : Updater.NewVersion); if (sig == shown) return; shown = sig;
                var g = new Grid { MaxWidth = 1180 };
                for (int n = 0; n < 6; n++) g.ColumnDefinitions.Add(new ColumnDefinition());
                foreach (var h in new[] { GridLength.Auto, new GridLength(1.35, GridUnitType.Star), new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star), GridLength.Auto }) g.RowDefinitions.Add(new RowDefinition { Height = h });

                var head = new DockPanel { Margin = new Thickness(6, 0, 6, 14) };
                var update = Look.Gap(Look.Btn(Look.T("Restart to update", 14, Look.Ink, true), Look.Yellow, () => { Restart = true; Close(); }, 20, null, true, Updater == null ? "" : "Version " + Updater.NewVersion), 0, 0, 10);
                if (Updater == null || Updater.NewVersion == null) update.Visibility = Visibility.Collapsed;
                var right = Look.Row(update, Look.Gap(Look.Quiet("Stats", ShowStats), 0, 0, 10), Look.Gap(Look.Quiet("Add folder", AskMore), 0, 0, 10), Look.Gap(Settings.Also.Count == 0 ? Look.Quiet("Change folder", Ask) : Look.Quiet(Say.Count(Settings.Also.Count + 1, "folder", "folders"), ShowFolders), 0, 0, 10), Look.Round(Look.IGear, "Settings", ShowSettings)); right.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(right, Dock.Right); head.Children.Add(right);
                string take = (all == 0 ? (!Scan.Done ? "Looking" : done == 0 ? "No photos, videos or documents found" : "Nothing left to swipe") : (Scan.Done ? "" : "Still looking. So far, ") + Say.Files(all) + " left to swipe" + Say.Dot + Say.Bytes(allB)) + (done > 0 ? Say.Dot + done.ToString("N0") + " already swiped" : "") + Say.Dot + "in " + Places();
                var sub = Look.T(take, 15, Look.Soft); sub.ToolTip = take + (Scan.Roots.Length > 2 ? "\n" + string.Join("\n", Scan.Roots) : "");
                head.Children.Add(Look.Col(Look.T(App.Name, 34, Look.Text, true), sub));
                g.Children.Add(Look.At(head, 0, 0, 6));

                var top = snap.Where(Fresh).OrderByDescending(i => i.Size).Take(20).ToList(); long topB = top.Sum(i => i.Size);
                g.Children.Add(Look.At(Hero(top, topB), 1, 0, 6));
                Tile(g, 2, 0, 1, Look.Blue, "Videos", vidB, vid, () => Swipe("Videos", i => i.Video));
                Tile(g, 2, 1, 1, Look.Green, "Photos", phoB, pho, () => Swipe("Photos", i => i.Photo));
                Tile(g, 2, 2, 1, Look.Lilac, "Screenshots", shoB, sho, () => Swipe("Screenshots", i => i.Screenshot));
                Tile(g, 2, 3, 1, Look.Peach, "Documents", docB, doc, () => Swipe("Documents", i => i.Paper != null));
                Tile(g, 2, 4, 1, Look.Yellow, "Saved for later", latB, lat, () => Go(new Deck(this, "Saved for later", i => true, Order.Biggest, true)));
                Tile(g, 2, 5, 1, Look.Pink, "Bin", binB, bin, ShowBin);
                Plain(g, 0, "Months", "See or swipe one month", () => Groups(true));
                Plain(g, 1, "Folders", "See or swipe one folder", () => Groups(false));
                Plain(g, 2, "Exact copies", "Find files you have twice", ShowCopies);
                Plain(g, 3, "Similar photos", "Keep the best of a few", ShowSimilar);
                Plain(g, 4, "Blurry or dark", "Bin the bad shots at once", ShowPoor);
                Plain(g, 5, "Shrink videos", Shrinker != null && Shrinker.Going ? "Working on it now" : "Make big ones smaller", ShowShrink);
                var ever = Store.Since(DateTime.MinValue); string foot = Say.Count(ever.Swipes, "swipe", "swipes") + (ever.ClearedBytes > 0 ? "   ·   " + Say.Bytes(ever.ClearedBytes) + " cleared" : "") + (Store.Streak() > 1 ? "   ·   " + Store.Streak() + " days in a row" : "")
                    + (Scan.Online > 0 ? "   ·   " + Say.Files(Scan.Online) + " only online, left out" : "") + (Scan.Unreadable > 0 ? "   ·   " + Say.Count(Scan.Unreadable, "place", "places") + " Windows wouldn't open" : "");
                g.Children.Add(Look.At(Look.Gap(Look.T(foot, 13, Look.Soft), 8, 12), 4, 0, 6));
                host.Children.Clear(); host.Children.Add(g);
            };
            host.Margin = new Thickness(28, 24, 28, 18);
            Turn(host, draw); snap = Scan.Snapshot(); draw();
        }

        void Go(Deck d) { Turn(d, null, d.Resume); }
        void Swipe(string title, Func<Item, bool> which) { Go(new Deck(this, title, which, Order.Biggest)); }

        Border Pic(Item i, double w, double h, double r, int size = Pictures.Thumb)
        {
            var b = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(r), Background = Look.Panel }; bool on = true; b.Unloaded += (s, e) => on = false; b.Loaded += (s, e) => on = true;
            if (i != null) Pics.Get(i, size, p => { if (p != null) b.Background = new ImageBrush(p) { Stretch = Stretch.UniformToFill, AlignmentY = i.Paper != null ? AlignmentY.Top : AlignmentY.Center }; else if (i.Paper != null && b.Child == null) { var t = Look.T(i.Paper, Math.Max(12, w / 5), Look.Soft, true); t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; b.Child = t; } }, () => on);
            return b;
        }

        UIElement Hero(List<Item> top, long bytes)
        {
            var g = new Grid { ClipToBounds = true }; g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var go = Look.Btn(Look.T("Start", 15, Look.White, true), Look.Ink, () => Swipe("Biggest first", i => true), 24, new Thickness(30, 11, 30, 11)); go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 12, 0, 0); go.IsEnabled = top.Count > 0;
            var words = Look.Col(Look.T("Biggest first", 24, Look.Ink, true), Look.T(top.Count == 0 ? (Scan.Done ? "Everything here has a choice" : "Looking for your files") : top.Count == 1 ? "The last one takes up" : "Your " + top.Count + " biggest take up", 15, Look.InkSoft, false, 2),
                Look.T(top.Count == 0 ? " " : Say.Bytes(bytes), 44, Look.Ink, true), go);
            words.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(Look.Gap(words, 28, 14, 10, 14));
            var fan = new Grid { Width = 430, Margin = new Thickness(0, 0, 20, 0) }; int n = Math.Min(3, top.Count);
            for (int k = n - 1; k >= 0; k--)
            {
                var p = Pic(top[k], 170, 210, 16, 512); p.BorderBrush = Look.White; p.BorderThickness = new Thickness(4); p.HorizontalAlignment = HorizontalAlignment.Left; p.VerticalAlignment = VerticalAlignment.Center;
                p.Margin = new Thickness(20 + k * 110, 30, 0, 0); p.RenderTransformOrigin = new Point(0.5, 0.5); p.RenderTransform = new RotateTransform(-6 + k * 6); fan.Children.Add(p);
            }
            g.Children.Add(Look.At(fan, 0, 1));
            return new Border { Background = Look.Yellow, CornerRadius = new CornerRadius(26), Margin = new Thickness(6), Child = g, ClipToBounds = true };
        }

        void Tile(Grid g, int row, int col, int span, Brush back, string title, long bytes, int n, Action go)
        {
            var c = Look.Col(Whole(Look.T(title, 17, Look.Ink, true)), Whole(Look.T(Say.Bytes(bytes), 28, Look.Ink, true, 2)), Whole(Look.T(Say.Files(n), 14, Look.InkSoft))); c.VerticalAlignment = VerticalAlignment.Center;
            Place(g, row, col, span, Look.Btn(c, back, go, 24, new Thickness(16, 8, 10, 8)));
        }
        void Plain(Grid g, int col, string title, string sub, Action go)
        {
            var c = Look.Col(Whole(Look.T(title, 17, Look.Text, true)), Look.Wrap(Look.T(sub, 14, Look.Soft, false, 2))); c.VerticalAlignment = VerticalAlignment.Center;
            Place(g, 3, col, 1, Look.Btn(c, Look.Panel, go, 24, new Thickness(16, 8, 10, 8)));
        }
        /// <summary>Made a little smaller when there is no room, instead of cut off.</summary>
        static UIElement Whole(TextBlock t) { return new Viewbox { Child = t, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left }; }
        static void Place(Grid g, int row, int col, int span, Button b) { b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(6); g.Children.Add(Look.At(b, row, col, span)); }

        // ----- lists -----
        class RowOf { public Func<UIElement> Make; }
        /// <summary>Holds one row. It is filled before the list measures it: a list that sees empty rows thinks they have no height, and builds every one.</summary>
        class RowHost : ContentControl
        {
            RowOf has;
            protected override Size MeasureOverride(Size room) { var r = DataContext as RowOf; if (r != null && r != has) { has = r; Content = r.Make(); } return base.MeasureOverride(room); }
        }
        /// <summary>A long list that only builds the rows you can see.</summary>
        static ListBox Rows()
        {
            var l = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch, Focusable = false };
            var view = new FrameworkElementFactory(typeof(ScrollViewer)); view.SetValue(Control.FocusableProperty, false); view.SetValue(ScrollViewer.CanContentScrollProperty, true); view.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
            l.Template = new ControlTemplate(typeof(ListBox)) { VisualTree = view };      // the built-in one turns white behind a question
            VirtualizingPanel.SetIsVirtualizing(l, true); VirtualizingPanel.SetScrollUnit(l, ScrollUnit.Pixel); ScrollViewer.SetHorizontalScrollBarVisibility(l, ScrollBarVisibility.Disabled);
            var host = new FrameworkElementFactory(typeof(RowHost)); host.SetValue(Control.FocusableProperty, false);
            l.ItemTemplate = new DataTemplate { VisualTree = host };
            var st = new Style(typeof(ListBoxItem)); var t = new ControlTemplate(typeof(ListBoxItem)); var cp = new FrameworkElementFactory(typeof(ContentPresenter)); t.VisualTree = cp;
            st.Setters.Add(new Setter(Control.TemplateProperty, t)); st.Setters.Add(new Setter(UIElement.FocusableProperty, false)); l.ItemContainerStyle = st;
            return l;
        }

        Grid Frame(string title, string sub, UIElement body, params UIElement[] actions)
        {
            var g = new Grid { Margin = new Thickness(28, 22, 28, 18), MaxWidth = 1060 }; g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition());
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 16) }; var back = Look.Round(Look.IBack, "Back (Esc)", Back); back.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(back, Dock.Left); top.Children.Add(back);
            var acts = Look.Row(actions.Select(a => (UIElement)Look.Gap((FrameworkElement)a, 10)).ToArray()); acts.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(acts, Dock.Right); top.Children.Add(acts);
            top.Children.Add(Look.Gap(Look.Col(Look.T(title, 26, Look.Text, true), Look.Wrap(Look.T(sub, 14, Look.Soft))), 16, 0, 10));
            g.Children.Add(top); g.Children.Add(Look.At(body, 1)); return g;
        }

        static Border Strip(params UIElement[] parts)      // picture, words (stretch), then the rest
        {
            var d = new DockPanel { LastChildFill = true };
            for (int n = 0; n < parts.Length; n++) if (n != 1) { DockPanel.SetDock(parts[n], n == 0 ? Dock.Left : Dock.Right); ((FrameworkElement)parts[n]).VerticalAlignment = VerticalAlignment.Center; d.Children.Add(parts[n]); }
            var w = (FrameworkElement)parts[1]; w.VerticalAlignment = VerticalAlignment.Center; w.Margin = new Thickness(16, 0, 16, 0); d.Children.Add(w);
            return new Border { Background = Look.Panel, CornerRadius = new CornerRadius(20), Padding = new Thickness(10), Margin = new Thickness(0, 0, 8, 8), Child = d };
        }

        void Groups(bool months)
        {
            var list = Rows();
            Action draw = () =>
            {
                var groups = snap.Where(i => i.Status != Status.Gone && !i.Missing).GroupBy(i => months ? i.Taken.ToString("yyyy-MM") : i.Folder).ToList();
                groups = months ? groups.OrderByDescending(x => x.Key).ToList() : groups.OrderByDescending(x => x.Sum(i => i.Size)).ToList();
                var rows = new List<RowOf>();
                Func<Item, string, string, int, int, long, Func<Item, bool>, UIElement> line = (cover, name, title, all, left, size, which) =>
                {
                    var go = Look.Btn(Look.T(left == 0 ? "Done" : "Swipe", 14, Look.Ink, true), left == 0 ? Look.Green : Look.Yellow, () => Swipe(title, which)); go.IsEnabled = left > 0; Action see = () => Browse(title, which);
                    var s = Strip(Pic(cover, 64, 64, 12), Look.Col(Look.T(name, 16, Look.Text, true), Look.T(Say.Files(all, size) + (left < all ? "   ·   " + (all - left).ToString("N0") + " swiped" : ""), 14, Look.Soft)), go, Look.Gap(Look.Btn(Look.T("See all", 14, Look.Text, true), Look.Back, see), 0, 0, 8));
                    s.Cursor = Cursors.Hand; s.MouseLeftButtonUp += (o, e) => { e.Handled = true; see(); }; return s;
                };
                if (!months && groups.Count > 1) { var every = groups.SelectMany(x => x).ToList(); bool many = Scan.Roots.Length > 1; string top = many ? "All open folders" : Short(Scan.Root); rows.Add(new RowOf { Make = () => line(every.FirstOrDefault(i => i.Photo) ?? every[0], many ? top : top + ", with every folder in it", top, every.Count, every.Count(Fresh), every.Sum(i => i.Size), i => true) });
                    if (many) foreach (string r0 in Scan.Roots) { string r = r0; var part = every.Where(i => Scan.RootOf(i.Path) == r).ToList(); if (part.Count > 0 && groups.Any(x => x.Key.Length > r.TrimEnd('\\').Length + 1 && Scan.RootOf(x.Key) == r)) rows.Add(new RowOf { Make = () => line(part.FirstOrDefault(i => i.Photo) ?? part[0], Short(r) + ", with every folder in it", Short(r), part.Count, part.Count(Fresh), part.Sum(i => i.Size), i => Scan.RootOf(i.Path) == r) }); }
                }
                foreach (var g0 in groups)
                {
                    var g = g0; int all = g.Count(), left = g.Count(Fresh); long size = g.Sum(i => i.Size); var cover = g.FirstOrDefault(i => i.Photo) ?? g.First();
                    string name = months ? cover.Taken.ToString("MMMM yyyy") : Short(g.Key), key = g.Key;
                    rows.Add(new RowOf { Make = () => line(cover, name, name, all, left, size, i => (months ? i.Taken.ToString("yyyy-MM") : i.Folder) == key) });
                }
                list.ItemsSource = rows;
            };
            Turn(Frame(months ? "Months" : "Folders", months ? "Click one to see everything in it. By the date in the file's name, or else the date it was last changed." : "Click one to see everything in it. Biggest first, and each shows only the files directly inside it.", list), () => { if (list.Items.Count == 0 || sawDone) draw(); }, draw); draw();
        }

        // ----- exact copies -----
        const string Lost = "The one that would stay has changed or is gone, so nothing was binned.";
        void ShowCopies()
        {
            var list = Rows(); int shown = -1; var status = Look.Wrap(Look.T("", 14, Look.Soft)); Button all = null; var mine = Copies; var now = new List<List<Item>>();
            Action draw = null;
            draw = () =>
            {
                List<List<Item>> g; lock (mine.Groups) g = mine.Groups.ToList(); bool more = shown != g.Count; if (more) { shown = g.Count; now = Copies.Now(g); } g = now;
                var ex = g.SelectMany(Copies.Extras).ToList(); long b = ex.Sum(i => i.Size);
                status.Text = (mine.Done ? (g.Count == 0 ? "No two files are the same." : "") : "Comparing files, " + mine.Progress.ToString("0%") + ". You can carry on swiping. ") + (g.Count == 0 ? "" : Say.Count(g.Count, "set", "sets") + " of the same file. The extra copies take up " + Say.Bytes(b) + ".");
                all.IsEnabled = ex.Count > 0;
                if (!more) return;
                list.ItemsSource = g.Select(x => new RowOf { Make = () => CopyRow(x, draw) }).ToList();
            };
            all = Look.Bold("Bin all extra copies", () =>
            {
                var ex = now.SelectMany(Copies.Sure).ToList(); if (ex.Count == 0) { Toast(Lost); return; }
                Confirm("Put " + Say.Files(ex.Count) + " in the Bin?", "One copy of each stays where it is. You can check the Bin and take anything back before you empty it.", "Put in the Bin", () => { foreach (var i in ex) Store.Set(i, Status.Bin); shown = -1; draw(); });
            }); all.IsEnabled = false;
            if (Copies == null) { Turn(Frame("Exact copies", "Still looking through the folder. Come back when that has finished.", new Grid()), () => { if (Copies != null) ShowCopies(); }); return; }
            var body = new DockPanel(); DockPanel.SetDock(status, Dock.Top); status.Margin = new Thickness(4, 0, 0, 12); body.Children.Add(status); body.Children.Add(list);
            bool last = false; mine.Front = true;
            Turn(Frame("Exact copies", "Only files that are the same byte for byte.", body, all), draw); draw();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; t.Tick += (s, e) => { mine.Front = body.IsVisible; if (last || mine != Copies) { t.Stop(); return; } last = mine.Done; if (body.IsVisible) draw(); }; t.Start();
        }

        UIElement CopyRow(List<Item> g, Action changed)
        {
            var lines = new StackPanel();
            Action fill = null; fill = () =>
            {
                lines.Children.Clear(); var ex = Copies.Extras(g);
                var head = new DockPanel(); var b = Look.Btn(Look.T(ex.Count == 0 ? "Sorted" : "Bin the extra copies", 14, Look.Ink, true), ex.Count == 0 ? Look.Green : Look.Pink, () => { var sure = Copies.Sure(g); if (sure.Count == 0) { Toast(Lost); return; } foreach (var i in sure) Store.Set(i, Status.Bin); fill(); changed(); }); b.IsEnabled = ex.Count > 0;
                DockPanel.SetDock(b, Dock.Right); head.Children.Add(b); var h = Look.T(g.Count + " copies" + Say.Dot + Say.Bytes(g[0].Size) + " each", 16, Look.Text, true); h.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(h); lines.Children.Add(head);
                foreach (var i0 in g)
                {
                    var i = i0; bool gone = i.Status == Status.Gone, binned = i.Status == Status.Bin; var line = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
                    var pill = Look.Btn(Look.T(gone ? "Gone" : binned ? "In the Bin" : "Stays", 13, Look.Ink, true), binned || gone ? Look.Pink : Look.Green, () =>
                    {
                        if (!binned && g.Count(x => x.Status != Status.Bin && x.Status != Status.Gone) < 2) { Toast("One copy has to stay."); return; }
                        Store.Set(i, binned ? Status.None : Status.Bin); fill(); changed();
                    }, 14, new Thickness(12, 3, 12, 3)); pill.IsEnabled = !gone; pill.Width = 104;
                    DockPanel.SetDock(pill, Dock.Left); line.Children.Add(pill); var p = Look.T(Short(i.Path), 14, Look.Text); p.ToolTip = i.Path; p.VerticalAlignment = VerticalAlignment.Center; line.Children.Add(Look.Gap(p, 10)); lines.Children.Add(line);
                }
            };
            fill(); return Strip(Pic(g[0], 96, 96, 14), lines);
        }

        // ----- the Bin -----
        public void ShowBin()
        {
            var was = elsewhere; Action again = () => { if (was != elsewhere) ShowBin(); };
            var whole = Binned(); var others = new HashSet<Item>(elsewhere); int far = whole.Count(others.Contains); if (far == 0 || far == whole.Count) binHere = false;
            var bin = Sorted.By(binHere ? whole.Where(i => !others.Contains(i)) : whole, Order.Biggest); string gone = unplugged == 0 ? "" : " " + Say.Files(unplugged) + " more " + (unplugged == 1 ? "is" : "are") + " on a drive that isn't connected.";
            if (bin.Count == 0) { var e = Look.T("What you swipe away waits here until you empty the Bin.", 16, Look.Soft); e.HorizontalAlignment = HorizontalAlignment.Center; e.VerticalAlignment = VerticalAlignment.Center; Turn(Frame("The Bin is empty", gone.Trim(), e, Look.Quiet("Open the Windows Recycle Bin", OpenRecycleBin)), again); return; }
            Func<string> summary = () => { var left = bin.Where(i => i.Status == Status.Bin).ToList(); int o = left.Count(others.Contains); return Say.Files(left.Count, left.Sum(i => i.Size)) + (o > 0 && o < left.Count ? Say.Dot + o.ToString("N0") + " from other folders" : o > 0 ? Say.Dot + "all from other folders" : "") + ". Still in their folders until you empty the Bin." + gone; };
            var list = Rows(); var rows = new ObservableCollection<RowOf>(); TextBlock sub = null;
            foreach (var i0 in bin)
            {
                var i = i0; RowOf r = null;
                r = new RowOf { Make = () => {
                    var words = Look.Col(Look.T(i.Name, 16, Look.Text, true), Look.T(Say.Bytes(i.Size) + "   ·   " + Short(i.Folder), 14, Look.Soft)); if (i.Problem != null) words.Children.Add(Look.Wrap(Look.T(i.Problem, 14, Look.Text, true, 2)));
                    var look = Look.Quiet("Open", () => { try { if (File.Exists(i.Path)) Process.Start(i.Path); } catch (System.ComponentModel.Win32Exception) { Toast("No app on this PC opens this kind of file."); } });
                    return Strip(Pic(i, 72, 72, 12), words, Look.Btn(Look.T("Take back", 14, Look.Ink, true), Look.Green, () => { Store.Set(i, Status.None); i.Problem = null; rows.Remove(r); if (rows.Count == 0) ShowBin(); else sub.Text = summary(); }), Look.Gap(look, 0, 0, 8)); } };
                rows.Add(r);
            }
            list.ItemsSource = rows;
            var acts = new List<UIElement>();
            var stuck = bin.Where(i => i.Problem == Recycle.Explain(Fate.NoBin) || i.Problem == Recycle.Explain(Fate.TooBig)).ToList();
            if (stuck.Count > 0) acts.Add(Look.Quiet("Move " + stuck.Count + " to a folder", () => Confirm("Move " + Say.Files(stuck.Count) + " to a folder?", (stuck.Any(others.Contains) ? "Each goes to a \"" + Scanner.PileName + "\" folder, next to where it is now or in the folder you have open, so" : Scan.Roots.Length > 1 ? "Each goes to a \"" + Scanner.PileName + "\" folder in the open folder it is from, so" : "They go to \"" + Path.Combine(Scan.Root, Scanner.PileName) + "\", so") + " you can delete them yourself when you're sure.", "Move them", () => Empty(stuck, true))));
            acts.Add(Look.Quiet("Take all back", () => Confirm("Take everything back?", Say.Files(bin.Count) + " will be unsorted again.", "Take all back", () => { foreach (var i in bin) { Store.Set(i, Status.None); i.Problem = null; } ShowBin(); })));
            acts.Add(Look.Bold("Empty the Bin", () => { var now = bin.Where(i => i.Status == Status.Bin).ToList(); int o = now.Count(others.Contains); Confirm(binHere ? "Empty only this folder's part?" : "Empty the Bin?", Say.Files(now.Count) + " (" + Say.Bytes(now.Sum(i => i.Size)) + ")" + (o > 0 ? " from " + Say.Count(now.Select(i => i.Folder.ToLowerInvariant()).Distinct().Count(), "folder", "folders") + ", " + (o == now.Count ? "none of them in the folder you have open," : o.ToString("N0") + " of them outside the folder you have open,") : "") + " will go to the Windows Recycle Bin. You can still get them back from there. The space is free once you empty that too.", "Empty the Bin", () => Empty(now, false)); }));
            UIElement body = list;
            if (far > 0 && far < whole.Count)
            {
                var d = new DockPanel(); var pick = Look.Gap(Options(new[] { "Every folder: " + whole.Count.ToString("N0"), "Only the open folder: " + (whole.Count - far).ToString("N0") }, binHere ? 1 : 0, Look.Panel, n => { binHere = n == 1; ShowBin(); }), 0, 0, 0, 12); DockPanel.SetDock(pick, Dock.Top); d.Children.Add(pick); d.Children.Add(list); body = d;
            }
            var f = Frame("Bin", "", body, acts.ToArray()); sub = ((StackPanel)((DockPanel)f.Children[0]).Children[2]).Children[1] as TextBlock; sub.Text = summary();
            Turn(f, again);
        }
        bool binHere;      // only the open folder's part of the Bin
        static void OpenRecycleBin() { Process.Start("explorer.exe", "shell:RecycleBinFolder"); }

        public Action<string> Emptied = s => { };      // for the tests
        void Empty(List<Item> list, bool toFolder)
        {
            var words = Look.T("", 16, Look.Text, true); bool stop = false; var scan = Scan;
            var c = Look.Col(words, Look.Gap(Look.Quiet("Stop", () => stop = true), 0, 16)); Cover(c, "busy"); Work(1);
            var t = new Thread(() =>
            {
                int ok = 0, bad = 0, n = 0; long bytes = 0;
                foreach (var i in list)
                {
                    if (stop || leaving) break; n++; int at = n; Dispatcher.BeginInvoke(new Action(() => words.Text = (toFolder ? "Moving " : "Emptying ") + at.ToString("N0") + " of " + list.Count.ToString("N0")));
                    Fate f = toFolder ? Recycle.MoveToPile(i, scan.RootOf(i.Path) ?? i.Folder) : Recycle.Send(i);
                    if (f == Fate.Recycled || f == Fate.Moved) { ok++; bytes += i.Size; Store.Set(i, f == Fate.Moved ? Status.Moved : Status.Gone); }
                    else if (f == Fate.Missing) { i.Missing = true; Store.Set(i, Status.None); }
                    else { bad++; i.Problem = Recycle.Explain(f); }
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    CloseAsk(); ShowBin();
                    string say = Say.Files(ok) + " (" + Say.Bytes(bytes) + (toFolder ? ") moved to the folder." : ") sent to the Windows Recycle Bin.") + (bad > 0 ? " " + Say.Files(bad) + " stayed here, each with the reason." : "");
                    Toast(say); Emptied(say); Work(-1);
                }));
            });
            t.SetApartmentState(ApartmentState.STA); t.Start();      // not a background thread: closing the window lets the current file finish
        }

        // ----- stats -----
        public Report Report;
        void ShowStats()
        {
            Report = new Report(Store);
            Turn(Frame("Stats", "Every folder you've opened, counted on this PC only. Undone swipes don't count.", new ScrollViewer { Content = Report, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }), null);
        }

        // ----- settings -----
        public static string KeyName(Key k)
        {
            switch (k)
            {
                case Key.Left: return "←"; case Key.Right: return "→"; case Key.Up: return "↑"; case Key.Down: return "↓"; case Key.Enter: return "Enter"; case Key.Back: return "Backspace";
                case Key.PageUp: return "Page Up"; case Key.PageDown: return "Page Down";
            }
            string s = k.ToString();
            if (s.Length == 2 && s[0] == 'D' && char.IsDigit(s[1])) return s.Substring(1);
            if (s.StartsWith("NumPad")) return "Num " + s.Substring(6);
            if (s.StartsWith("Oem")) { switch (k) { case Key.OemComma: return ","; case Key.OemPeriod: return "."; case Key.OemMinus: return "-"; case Key.OemPlus: return "+"; case Key.OemQuestion: return "/"; case Key.OemSemicolon: return ";"; case Key.OemQuotes: return "'"; case Key.OemOpenBrackets: return "["; case Key.OemCloseBrackets: return "]"; } return s.Substring(3); }
            return s;
        }

        public void Listen(Act a) { ShowSettings(); listening = a; ShowSettingsBody(); }
        StackPanel settingsBody;
        public ScrollViewer SettingsView;
        public void ShowSettings() { ShowSettings(false); }
        void ShowSettings(bool stay)
        {
            double at = stay && SettingsView != null ? SettingsView.VerticalOffset : 0;
            settingsBody = new StackPanel(); if (stay) here = null;      // drawn again in the new colours, so it isn't a page to go back to
            Turn(Frame("Settings", "Your files never leave this PC.", SettingsView = new ScrollViewer { Content = settingsBody, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, new Border { Background = Look.Yellow, CornerRadius = new CornerRadius(18), Padding = new Thickness(16, 8, 16, 8), Child = Look.T("Version " + App.Version, 15, Look.Ink, true) }), null, ShowSettingsBody); ShowSettingsBody(); SettingsView.ScrollToVerticalOffset(at);
        }
        void ShowLog()
        {
            var all = new StackPanel();
            foreach (var v in Log.All)
            {
                var c = Look.Col(Look.T("Version " + v[0] + (v[0] == App.Version ? ", the one you have" : ""), 18, Look.Text, true));
                foreach (string s in v.Skip(1)) { var d = new DockPanel { Margin = new Thickness(0, 6, 0, 0) }; var dot = Look.T("•", 15, Look.Soft); dot.Width = 18; DockPanel.SetDock(dot, Dock.Left); d.Children.Add(dot); d.Children.Add(Look.Wrap(Look.T(s, 15, Look.Text))); c.Children.Add(d); }
                all.Children.Add(new Border { Background = Look.Panel, CornerRadius = new CornerRadius(20), Padding = new Thickness(20, 14, 20, 16), Margin = new Thickness(0, 0, 8, 10), Child = c });
            }
            Turn(Frame("Update log", "What changed in each version, newest first.", new ScrollViewer { Content = all, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }), null);
        }
        void ShowSettingsBody()
        {
            settingsBody.Children.Clear(); var names = new Dictionary<Act, string> { { Act.Bin, "Bin" }, { Act.Keep, "Keep" }, { Act.Later, "Save for later" }, { Act.Undo, "Undo (Ctrl+Z always works too)" }, { Act.Play, "Play or pause a video or GIF" }, { Act.Mute, "Sound on or off" }, { Act.Open, "Open in another app" }, { Act.Show, "Show in its folder" }, { Act.Move, "Move to your folder (with Shift: choose another folder first)" } };
            settingsBody.Children.Add(Look.Gap(Look.T("Updates", 18, Look.Text, true), 4, 0, 0, 8)); string ready = Updater == null ? null : Updater.NewVersion;
            Line(searching ? "Asking GitHub…" : ready != null ? "Version " + ready + " is ready." : found ?? "You have version " + App.Version + ".", ready != null ? Look.Btn(Look.T("Restart to update", 14, Look.Ink, true), Look.Yellow, () => { Restart = true; Close(); }) : Look.Btn(Look.T(searching ? "Searching…" : "Search for updates", 14, Look.OnStrong, true), Look.Strong, Search));
            Line("Update by itself (asks GitHub when the app opens)", Switch(Settings.Updates, v => Settings.Updates = v));
            Line("What changed in each version", Look.Quiet("Update log", ShowLog));
            settingsBody.Children.Add(Look.Gap(Look.T("Keys", 18, Look.Text, true), 4, 20, 0, 8));
            foreach (var n0 in names)
            {
                var n = n0; bool now = listening == n.Key;
                Line(n.Value, Look.Btn(Look.T(now ? "Press a key" : KeyName(Settings.Keys[n.Key]), 14, now ? Look.Ink : Look.OnStrong, true), now ? Look.Yellow : Look.Strong, () => { listening = n.Key; ShowSettingsBody(); }, 16, new Thickness(16, 7, 16, 7)));
            }
            var reset = Look.Quiet("Use the original keys", () => { Settings.Keys = new Dictionary<Act, Key>(Settings.Defaults); Settings.Save(); ShowSettingsBody(); }); reset.HorizontalAlignment = HorizontalAlignment.Left; settingsBody.Children.Add(Look.Gap(reset, 0, 4, 0, 22));
            settingsBody.Children.Add(Look.Gap(Look.T("Where the Move key sends files", 18, Look.Text, true), 4, 0, 0, 8)); Line(Settings.MoveTo == "" ? "Asks the first time" : Settings.MoveTo, Look.Quiet("Choose", () => { if (MoveFolder(true) != null) ShowSettingsBody(); }));
            settingsBody.Children.Add(Look.Gap(Look.T("Playing and looks", 18, Look.Text, true), 4, 20, 0, 8));
            Line("Videos and GIFs start by themselves", Switch(Settings.AutoPlay, v => Settings.AutoPlay = v)); Line("Sound in videos", Switch(!Settings.Muted, v => Settings.Muted = !v));
            var themes = new[] { "light", "dark", "system" }; var looks = Options(new[] { "Light", "Dark", "Same as Windows" }, Array.IndexOf(themes, Settings.Theme), Look.Back, n => { Settings.Theme = themes[n]; Settings.Save(); Paint(); ShowSettings(true); });
            Line("Colours", looks); Line("The three welcome steps", Look.Quiet("Show them again", () => Intro(1)));
            settingsBody.Children.Add(Look.Gap(Look.T("Folders to leave out", 18, Look.Text, true), 4, 20, 0, 8));
            foreach (string s0 in Settings.Skip) { string s = s0; Line(s, Look.Quiet("Remove", () => { Settings.Skip.Remove(s); Settings.Save(); Again(); })); }
            var add = Look.Quiet("Add a folder", () => { string f = FolderPicker.Ask(this, Scan.Root); if (f != null && !Settings.Skip.Contains(f)) { Settings.Skip.Add(f); Settings.Save(); Again(); } }); add.HorizontalAlignment = HorizontalAlignment.Left; settingsBody.Children.Add(add);
        }
        void Again() { if (Scan.Root != "") OpenAll(Remembered()); ShowSettings(true); }
        void Line(string s, FrameworkElement what) { var d = new DockPanel(); DockPanel.SetDock(what, Dock.Right); d.Children.Add(what); var t = Look.T(s, 15, Look.Text); t.VerticalAlignment = VerticalAlignment.Center; t.ToolTip = s; d.Children.Add(t); settingsBody.Children.Add(new Border { Background = Look.Panel, CornerRadius = new CornerRadius(18), Padding = new Thickness(18, 7, 8, 7), Margin = new Thickness(0, 0, 8, 6), Child = d }); }
        Button Switch(bool on, Action<bool> set) { return Look.Btn(Look.T(on ? "On" : "Off", 14, on ? Look.Ink : Look.Text, true), on ? Look.Green : Look.Back, () => { set(!on); Settings.Save(); ShowSettingsBody(); }); }

        // ----- questions and notes on top of the page -----
        void Cover(StackPanel c, string kind)
        {
            foreach (FrameworkElement e in c.Children) e.HorizontalAlignment = HorizontalAlignment.Center;
            over.Children.Clear(); over.Tag = kind; over.Children.Add(new Border { Background = Brushes.Black, Opacity = 0.5 });
            over.Children.Add(new Border { Background = Look.Back, CornerRadius = new CornerRadius(26), Padding = new Thickness(34, 28, 34, 26), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 500, MinWidth = 320, Child = c });
            KeyboardNavigation.SetTabNavigation(over, KeyboardNavigationMode.Cycle); page.IsEnabled = false;
        }
        void CloseAsk() { over.Children.Clear(); over.Tag = null; page.IsEnabled = true; }
        public Action Yes;      // the open question's main button, for the tests
        void Confirm(string title, string body, string yes, Action go)
        {
            var b = Look.Wrap(Look.T(body, 15, Look.Soft, false, 8)); b.TextAlignment = TextAlignment.Center; var t = Look.Wrap(Look.T(title, 22, Look.Text, true)); t.TextAlignment = TextAlignment.Center;
            Yes = () => { CloseAsk(); go(); }; var no = Look.Quiet("Cancel", CloseAsk);
            Cover(Look.Col(t, b, Look.Gap(Look.Row(Look.Gap(no, 0, 0, 10), Look.Bold(yes, () => Yes())), 0, 22)), "ask"); no.Focus();
        }
        public void Toast(string s)
        {
            if (over.Tag != null) return; over.Children.Clear();
            var t = new Border { Background = Look.Strong, CornerRadius = new CornerRadius(20), Padding = new Thickness(22, 12, 22, 12), Margin = new Thickness(30), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false, Child = Look.Wrap(Look.T(s, 15, Look.OnStrong, true)) };
            over.Children.Add(t); var a = new DoubleAnimation(0, new Duration(TimeSpan.FromMilliseconds(300))) { BeginTime = TimeSpan.FromSeconds(6) }; a.Completed += (x, e) => over.Children.Remove(t); t.BeginAnimation(OpacityProperty, a);
        }
    }
}
