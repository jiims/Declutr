// Two of the pages: similar photos and shrinking videos. And the Move key's side of the window.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Declutr
{
    partial class MainWindow
    {
        // ----- work that must not be cut off -----
        int busy; bool leaving; public Mover Mover; public Shrinker Shrinker; public Similar Similar;
        void Work(int n) { busy += n; if (busy == 0 && leaving) Close(); }
        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e); if (busy == 0) return;
            // Let the file in hand finish, stop the rest, and close after that.
            e.Cancel = true; if (!leaving) { leaving = true; Toast("Finishing the file in hand, then " + App.Name + " closes."); } if (Shrinker != null) Shrinker.Stop = true;
        }

        // ----- the Move key -----
        /// <summary>Where the Move key sends files. Asks the first time, or when a new place is wanted.</summary>
        public string MoveFolder(bool ask)
        {
            if (!ask && Directory.Exists(Settings.MoveTo)) return Settings.MoveTo;
            string f = FolderPicker.Ask(this, Directory.Exists(Settings.MoveTo) ? Settings.MoveTo : Settings.Folder, "Choose where the Move key sends files"); if (f == null) return null;
            Settings.MoveTo = f; Settings.Save(); return f;
        }

        // ----- similar photos -----
        void ShowSimilar()
        {
            if (Similar == null) { Turn(Frame("Similar photos", "Still looking through the folder. Come back when that has finished.", new Grid()), () => { if (Similar != null) ShowSimilar(); }); return; }
            var mine = Similar; mine.Front = true; List<List<Item>> now = null; var list = Rows(); var status = Look.Wrap(Look.T("", 14, Look.Soft)); bool filled = false;
            Action draw = null; draw = () =>
            {
                if (!mine.Done) { status.Text = "Looking at your photos, " + mine.Progress.ToString("0%") + ". The first time takes a while, and you can carry on swiping. After that only new photos are looked at."; return; }
                if (now == null) now = Copies.Now(mine.Groups).Where(g => g.Any(i => i.Status == Status.None)).ToList();
                var ex = now.SelectMany(Copies.Extras).ToList();
                status.Text = now.Count == 0 ? "No similar photos to sort out." : Say.Count(now.Count, "group", "groups") + ". Keeping one photo of each would clear " + Say.Bytes(ex.Sum(i => i.Size)) + ". Click a photo to see it large.";
                if (filled) return; filled = true; list.ItemsSource = now.Select(g => new RowOf { Make = () => SimilarRow(g, mine.Takes, draw) }).ToList();
            };
            var body = new DockPanel(); DockPanel.SetDock(status, Dock.Top); status.Margin = new Thickness(4, 0, 0, 12); body.Children.Add(status); body.Children.Add(list);
            Turn(Frame("Similar photos", "Shots of the same moment, also when people moved a little. The one marked Best has the most detail, but look for yourself. Screenshots are left out.", body), draw); draw();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; t.Tick += (s, e) => { mine.Front = body.IsVisible; if (filled || mine != Similar) { t.Stop(); return; } if (body.IsVisible) draw(); }; t.Start();
        }

        UIElement SimilarRow(List<Item> g, Dictionary<Item, int> takes, Action changed)
        {
            var all = new StackPanel { Margin = new Thickness(8, 4, 8, 0) }; Action fill = null;
            Action<List<List<Item>>> keep = sets =>
            {
                int n = 0; foreach (var s in sets)
                {
                    var sure = Copies.Sure(s); var best = s.FirstOrDefault(i => i.Status != Status.Bin && i.Status != Status.Gone); if (sure.Count == 0 && Copies.Extras(s).Count > 0) continue;
                    if (best != null && best.Status == Status.None) Store.Set(best, Status.Keep); foreach (var i in sure) Store.Set(i, Status.Bin); n += sure.Count;
                }
                if (n == 0) Toast(Lost); else Toast(Say.Count(n, "photo is", "photos are") + " in the Bin. Click \"In the Bin\" under a photo to take it back."); fill(); changed();
            };
            fill = () =>
            {
                all.Children.Clear(); var ex = Copies.Extras(g);
                var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                var b = Look.Btn(Look.T(ex.Count == 0 ? "Sorted" : "Keep the best, bin the rest", 14, Look.Ink, true), ex.Count == 0 ? Look.Green : Look.Pink, () => keep(new List<List<Item>> { g })); b.IsEnabled = ex.Count > 0;
                DockPanel.SetDock(b, Dock.Right); head.Children.Add(b); int t; var sets = g.Where(i => i.Status != Status.Bin && i.Status != Status.Gone).GroupBy(i => takes.TryGetValue(i, out t) ? t : -1).Select(p => p.ToList()).ToList();
                // The middle way for a group with differences in it: the best of every take stays.
                if (sets.Count > 1 && sets.Any(p => Copies.Extras(p).Count > 0)) { var each = Look.Btn(Look.T("Keep " + sets.Count + " that differ", 14, Look.Text, true), Look.Back, () => keep(sets)); each.ToolTip = "Keeps the " + sets.Count + " photos that look the least alike, and bins the rest"; each.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(each, Dock.Right); head.Children.Add(each); }
                var h = Look.T(Say.Count(g.Count, "photo", "photos") + Say.Dot + Say.Bytes(g.Sum(i => i.Size)), 16, Look.Text, true); h.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(h); all.Children.Add(head);
                var row = new WrapPanel(); all.Children.Add(row);
                foreach (var i0 in g)
                {
                    var i = i0; bool gone = i.Status == Status.Gone, binned = i.Status == Status.Bin;
                    var pic = Pic(i, 172, 172, 14, 512); pic.Opacity = binned || gone ? 0.35 : 1;
                    if (i == g[0]) pic.Child = new Border { Background = Look.Yellow, CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 2, 9, 3), Margin = new Thickness(8), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = Look.T("Best", 13, Look.Ink, true) };
                    var open = Look.Btn(pic, Brushes.Transparent, () => ShowLarge(g, i, x => { fill(); changed(); }), 16, new Thickness(0), true, i.Path);
                    var pill = Look.Btn(Look.T(gone ? "Gone" : binned ? "In the Bin" : "Stays", 13, Look.Ink, true), binned || gone ? Look.Pink : Look.Green, () => { Store.Set(i, binned ? Status.None : Status.Bin); fill(); changed(); }, 14, new Thickness(12, 3, 12, 3)); pill.IsEnabled = !gone; pill.Width = 110;
                    var size = Look.T(Say.Bytes(i.Size), 13, Look.Soft); size.VerticalAlignment = VerticalAlignment.Center;
                    row.Children.Add(Look.Gap(Look.Col(open, Look.Gap(Look.Row(pill, Look.Gap(size, 8)), 0, 6)), 0, 0, 12, 12));
                }
            };
            fill(); return new Border { Background = Look.Panel, CornerRadius = new CornerRadius(20), Padding = new Thickness(10), Margin = new Thickness(0, 0, 8, 10), Child = all };
        }

        public Action<Key> LargeKey; public PlayerBar LargeBar;
        /// <summary>One photo or video over the whole window. The arrows go through its group. "then" gets the one it was closed on.</summary>
        void ShowLarge(List<Item> g, Item at, Action<Item> then, bool browsing = false)
        {
            int n = g.IndexOf(at); Card card = null; bool playing = Settings.AutoPlay; Action show = null, words = null; var line = Look.T("", 14, Look.Soft); line.HorizontalAlignment = HorizontalAlignment.Center; var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var stage = new Grid { Background = Brushes.Transparent }; Action done = () => { if (card != null) card.Close(); LargeKey = null; CloseAsk(); then(g[n]); };
            Func<string, Brush, Brush, Action, Button> button = (s, back, ink, go) => Look.Btn(Look.T(s, 14, ink, true), back, go, 20, null, false);
            var bar = LargeBar = Look.Gap(new PlayerBar(Settings, () => card == null ? null : card.Player, () => { if (card == null || card.Player == null) return; var i = g[n]; card.Close(); ShowTrim(i, (made, replaced) => { if (replaced) g[n] = made; ShowLarge(g, g[n], then, browsing); }); }), 40, 8, 40);
            var box = new Grid { Background = Look.Back }; box.RowDefinitions.Add(new RowDefinition()); box.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); box.Children.Add(Look.Gap(stage, 24, 20, 24, 8)); box.Children.Add(Look.At(Look.Gap(Look.Col(line, bar, Look.Gap(row, 0, 10)), 0, 0, 0, 20), 1));
            stage.SizeChanged += (s, e) => { if (card != null) card.Fit(e.NewSize); }; stage.MouseLeftButtonUp += (s, e) => { if (card != null && (card.Moves || card.Item.Paper != null)) LargeKey(Key.Space); }; box.Unloaded += (s, e) => { if (card != null) card.Close(); };
            words = () =>
            {
                var i = g[n]; line.Text = (n + 1).ToString("N0") + " of " + g.Count.ToString("N0") + (n == 0 && !browsing ? ", the best one" : "") + "   ·   " + i.Name + "   ·   " + Say.Bytes(i.Size); row.Children.Clear(); row.Children.Add(button("← Previous", Look.Panel, Look.Text, () => LargeKey(Key.Left)));
                if (browsing) foreach (var c0 in new[] { Status.Bin, Status.Later, Status.Keep })
                {
                    var c = c0; bool on = i.Status == c; string s = c == Status.Bin ? "Bin" : c == Status.Later ? "Later" : "Keep"; var colour = c == Status.Bin ? Look.Pink : c == Status.Later ? Look.Lilac : Look.Green;
                    var b = button(on ? "✓ " + s : s, on ? colour : Look.Panel, on ? Look.Ink : Look.Text, () => { if (i.Status != Status.Gone && !i.Missing) Store.Set(i, i.Status == c ? Status.None : c); words(); }); b.ToolTip = on ? "Click again to undo" : null; row.Children.Add(Look.Gap(b, 8));
                }
                else
                {
                    bool binned = i.Status == Status.Bin, kept = i.Status == Status.Keep;
                    row.Children.Add(Look.Gap(button(binned ? "✓ In the Bin" : "↓ Put in the Bin", binned ? Look.Pink : Look.Panel, binned ? Look.Ink : Look.Text, () => LargeKey(Key.Down)), 8));
                    row.Children.Add(Look.Gap(button(binned ? "↑ Take back" : kept ? "✓ Kept" : "↑ Keep", kept ? Look.Green : Look.Panel, kept ? Look.Ink : Look.Text, () => LargeKey(Key.Up)), 8));
                }
                if (browsing) row.Children.Add(Look.Gap(button("Open", Look.Panel, Look.Text, () => { if (card != null) card.Pause(true); playing = false; try { if (File.Exists(i.Path)) System.Diagnostics.Process.Start(i.Path); } catch (Win32Exception) { Toast("No app on this PC opens this kind of file."); } }), 8));
                row.Children.Add(Look.Gap(button("Next →", Look.Panel, Look.Text, () => LargeKey(Key.Right)), 8)); row.Children.Add(Look.Gap(button("Close (Esc)", Look.Panel, Look.Text, done), 8));
            };
            show = () =>
            {
                if (card != null) { card.Close(); stage.Children.Clear(); } bool on = true; var c = card = new Card(g[n], Pics, () => on); c.Unloaded += (s, e) => on = false; c.Fit(new Size(stage.ActualWidth, stage.ActualHeight)); stage.Children.Add(c); words(); bar.Visibility = g[n].Video && !g[n].Missing ? Visibility.Visible : Visibility.Collapsed; bar.For(g[n], Shrinking(g[n]));
                if (c.Moves && !g[n].Missing) { playing = Settings.AutoPlay; c.Play(Settings, playing); }
            };
            over.Children.Clear(); over.Tag = "large"; page.IsEnabled = false; over.Children.Add(box); over.UpdateLayout();
            LargeKey = k =>
            {
                if (k == Key.Space && card != null && card.Moves) { playing = !playing; card.Pause(!playing); }
                else if (k == Key.Space && card != null && card.Item.Paper != null) card.Enlarge();
                else if ((k == Key.PageDown || k == Key.PageUp) && card != null) card.Leaf(k == Key.PageDown ? 1 : -1);
                else if (k == Key.Escape || k == Key.Enter || k == Key.Space) done();
                else if (k == Key.Left) { n = (n + g.Count - 1) % g.Count; show(); } else if (k == Key.Right) { n = (n + 1) % g.Count; show(); }
                else if ((k == Key.Down || k == Key.Up) && !browsing)
                {
                    var i = g[n]; var to = k == Key.Down ? Status.Bin : i.Status == Status.Bin ? Status.None : Status.Keep;      // up: first out of the Bin, then keep
                    if (i.Status != Status.Gone && !i.Missing && i.Status != to) { Store.Set(i, to); words(); }
                }
                else if (k == Settings.Keys[Act.Mute] && card != null && card.Player != null) bar.Sound.Toggle();
            }; show();
        }

        // ----- shrinking videos -----
        public bool Shrinking(Item i) { return Shrinker != null && Shrinker.Has(i); }
        void ShowShrink()
        {
            if (Shrinker == null)
            {
                if (!Scan.Done) { Turn(Frame("Shrink videos", "Still looking through the folder. Come back when that has finished.", new Grid()), () => { if (Scan.Done) ShowShrink(); }); return; }
                Shrinker = new Shrinker(Store, Dispatcher) { Full = Settings.FullSize }; Shrinker.Busy = Work; Shrinker.Made = (c, i) => { Scan.Add(i); snap = Scan.Snapshot(); }; Shrinker.Look(snap);
            }
            var mine = Shrinker; var list = Rows(); var status = Look.Wrap(Look.T("", 14, Look.Soft)); Button all = null, size = null; List<Clip> shown = null; string sig = null; var live = new Dictionary<Clip, Action>();
            Func<List<Clip>> clips = () => { lock (mine.Clips) return mine.Clips.Where(c => c.Step != Step.Idle || c.Item.Status != Status.Gone && c.Item.Status != Status.Bin && c.Worth(mine.Full)).OrderByDescending(c => c.Item.Size).ToList(); };
            Action draw = () =>
            {
                var now = clips(); var idle = now.Where(c => c.Step == Step.Idle).ToList(); long save = idle.Sum(c => c.Item.Size - c.After(mine.Full)), got = now.Where(c => c.Step == Step.Done).Sum(c => c.Item.Size - c.Now); int left = now.Count(c => c.Step == Step.Waiting || c.Step == Step.Working);
                status.Text = (mine.Looked ? "" : "Checking your videos, " + mine.Seen + " of " + mine.All + ". ") + (left > 0 ? Say.Count(left, "video", "videos") + " to go. You can carry on swiping. " : "") + (got > 0 ? "Saved " + Say.Bytes(got) + " so far. The space is free once you empty the Windows Recycle Bin. " : "")
                    + (idle.Count > 0 ? "Shrinking " + (idle.Count == 1 ? "this one" : "these " + idle.Count) + " would save about " + Say.Bytes(save) + "." : mine.Looked && left == 0 && got == 0 ? "No videos here that would get much smaller. Only MP4 and MOV files are looked at, and HDR and 360 degree videos are left alone." : "");
                all.IsEnabled = idle.Count > 0; size.IsEnabled = left == 0;
                string s = string.Join("|", now.Select(c => c.Item.Path)); if (s != sig) { sig = s; shown = now; live.Clear(); list.ItemsSource = now.Select(c => new RowOf { Make = () => ShrinkRow(c, live) }).ToList(); }
                foreach (var a in live.Values.ToList()) a();
            };
            size = Look.Quiet(mine.Full ? "Picture: as big as now" : "Picture: 1080p at most", () => { mine.Full = Settings.FullSize = !mine.Full; Settings.Save(); ShowShrink(); }); size.ToolTip = "1080p saves the most. As big as now keeps 4K videos in 4K.";
            all = Look.Bold("Shrink all", () => { var some = clips().Where(c => c.Step == Step.Idle).ToList(); Confirm("Shrink " + Say.Count(some.Count, "video", "videos") + "?", "This can take a while. Each original goes to the Windows Recycle Bin once its smaller version is ready and checked, so you can still get it back.", "Shrink them", () => { foreach (var c in some) mine.Add(c); draw(); }); });
            var body = new DockPanel(); DockPanel.SetDock(status, Dock.Top); status.Margin = new Thickness(4, 0, 0, 12); body.Children.Add(status); body.Children.Add(list);
            Turn(Frame("Shrink videos", "Makes a smaller copy, then puts the original in the Windows Recycle Bin. The filming date stays. The place it was filmed isn't copied.", body, size, all), null); draw();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) }; t.Tick += (s, e) => { if (mine != Shrinker || !body.IsLoaded) { t.Stop(); return; } draw(); }; body.Loaded += (s, e) => t.Start();
        }

        UIElement ShrinkRow(Clip c, Dictionary<Clip, Action> live)
        {
            var i = c.Item; var line = Look.Wrap(Look.T("", 14, Look.Soft)); var word = Look.T("", 14, Look.Ink, true); Button go = null;
            go = Look.Btn(word, Look.Yellow, () => { if (c.Step == Step.Waiting || c.Step == Step.Working) c.Cancel = true; else Shrinker.Add(c); live[c](); });
            var part = new Border { Background = Look.MarkOne, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left }; var track = new Border { Background = Look.Hair, CornerRadius = new CornerRadius(3), Height = 6, Margin = new Thickness(0, 6, 0, 0), Child = part };
            Action show = () =>
            {
                int w, h; uint r; c.Target(Shrinker.Full, out w, out h, out r); bool runs = c.Step == Step.Working, waits = c.Step == Step.Waiting;
                line.Text = c.Step == Step.Done ? "Now " + Say.Bytes(c.Now) + ", saved " + Say.Bytes(i.Size - c.Now) : c.Step == Step.Failed ? c.Note + "." : runs ? (c.Cancel ? "Stopping" : c.Part >= 0.999 ? "Checking the new one" : "Shrinking, " + c.Part.ToString("0%")) : waits ? (c.Cancel ? "Stopping" : "Waiting for its turn")
                    : Say.Bytes(i.Size) + " now, about " + Say.Bytes(c.After(Shrinker.Full)) + " after   ·   " + Say.Time(TimeSpan.FromSeconds(c.Seconds)) + "   ·   " + (c.Turned ? c.H + " x " + c.W : c.W + " x " + c.H) + (w == c.W ? "" : " to " + (c.Turned ? h + " x " + w : w + " x " + h));
                word.Text = c.Step == Step.Done ? "Done" : c.Step == Step.Failed ? "Try again" : runs || waits ? "Stop" : "Shrink"; go.Background = c.Step == Step.Done ? Look.Green : runs || waits ? Look.Lilac : Look.Yellow; go.IsEnabled = c.Step != Step.Done && !c.Cancel || c.Step == Step.Idle;
                track.Visibility = runs ? Visibility.Visible : Visibility.Collapsed; part.Width = Math.Max(0, track.ActualWidth * c.Part);
            };
            live[c] = show; show(); return Strip(Pic(i, 72, 72, 12), Look.Col(Look.T(i.Name, 16, Look.Text, true), line, track), go);
        }
    }
}
