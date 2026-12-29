// The swipe page: one photo or video at a time.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Declutr
{
    /// <summary>One photo or video with rounded corners that can be dragged, tilted and thrown.</summary>
    class Card : Grid
    {
        public readonly Item Item;
        public Video Player; Gif gif;
        public bool Moves { get { return Item.Video || Item.Gif; } }
        public ImageSource Shown { get { return picture.Source; } }       // for the tests
        public bool Failed;
        readonly Image picture = new Image { Stretch = Stretch.Fill };
        readonly TextBlock note;
        public readonly TranslateTransform Move = new TranslateTransform();
        public readonly RotateTransform Tilt = new RotateTransform();
        readonly Border stamp; readonly TextBlock stampText;
        readonly Pictures pics; readonly Func<bool> wanted; readonly Border leaf; readonly TextBlock leafText; readonly Button back, on; int page, wheel; double down; bool big;      // of a document: the page, and how far down it is when enlarged
        double aspect = 4 / 3.0, natural; Size room = new Size(800, 600);
        public event Action Playing;

        public Card(Item item, Pictures pics, Func<bool> wanted)
        {
            Item = item; this.pics = pics; this.wanted = wanted; Background = Look.Panel; HorizontalAlignment = HorizontalAlignment.Center; VerticalAlignment = VerticalAlignment.Center;
            RenderTransformOrigin = new Point(0.5, 0.9);
            var g = new TransformGroup(); g.Children.Add(Tilt); g.Children.Add(Move); RenderTransform = g;
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            note = Look.Wrap(Look.T("", 15, Look.Soft)); note.TextAlignment = TextAlignment.Center; note.HorizontalAlignment = HorizontalAlignment.Center; note.VerticalAlignment = VerticalAlignment.Center; note.Margin = new Thickness(24);
            stampText = Look.T("", 26, Look.Ink, true);
            stamp = new Border { Child = stampText, CornerRadius = new CornerRadius(14), BorderBrush = Look.Ink, BorderThickness = new Thickness(3), Padding = new Thickness(18, 6, 18, 8), Margin = new Thickness(24), VerticalAlignment = VerticalAlignment.Top, Opacity = 0, IsHitTestVisible = false };
            Children.Add(note);
            if (item.Paper == null) Children.Add(picture);
            else
            {
                var c = new Canvas(); c.Children.Add(picture); Children.Add(c); Children.Add(new Border { BorderBrush = Look.Hair, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(22), IsHitTestVisible = false });
                leafText = Look.T("", 13, Look.White, true); leafText.VerticalAlignment = VerticalAlignment.Center; leafText.Margin = new Thickness(4, 0, 4, 1); back = Look.Btn(Look.T("‹", 18, Look.White, true), Brushes.Transparent, () => Leaf(-1), 14, new Thickness(12, 0, 12, 3), false, "Previous page (Page Up)"); on = Look.Btn(Look.T("›", 18, Look.White, true), Brushes.Transparent, () => Leaf(1), 14, new Thickness(12, 0, 12, 3), false, "Next page (Page Down)");
                Children.Add(leaf = new Border { Background = Look.Ink, Opacity = 0.88, CornerRadius = new CornerRadius(17), Padding = new Thickness(3), Margin = new Thickness(14), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Collapsed, Child = Look.Row(back, leafText, on) }); Cursor = Cursors.Hand; MouseWheel += Wheel;
            }
            Children.Add(stamp);
            Fit(room);
            pics.Get(item, Pictures.Card, b =>
            {
                if (b == null) { if (Player == null || Player.W == 0) Fail(); return; }
                if (gif == null || !gifShown) picture.Source = b; natural = Math.Max(b.PixelWidth, b.PixelHeight); if (Player == null || Player.W == 0) { aspect = b.PixelWidth / (double)b.PixelHeight; Fit(room); }
                if (item.Paper != null) { Leaves(); Ahead(); if (Playing != null) Playing(); }
            }, wanted);
        }

        // ----- the pages of a document -----
        public int PageNow { get { return page; } } public bool Enlarged { get { return big; } }       // for the tests
        public void Leaf(int by)
        {
            int to = page + by; if (Item.Paper == null || Failed || to < 0 || to >= Item.Pages) return; page = to; Leaves();
            pics.Get(Item, Pictures.Card, b => { if (page != to) return; if (b == null) { Fail(); picture.Source = null; return; } picture.Source = b; aspect = b.PixelWidth / (double)b.PixelHeight; down = by > 0 ? 0 : double.MaxValue; Fit(room); Ahead(); }, () => page == to && wanted(), false, to);
        }
        void Ahead() { int n = page + 1; if (n < Item.Pages) pics.Get(Item, Pictures.Card, b => { }, () => page == n - 1 && wanted(), true, n); }
        void Leaves()
        {
            leaf.Visibility = Item.Pages > 1 || Item.Plain ? Visibility.Visible : Visibility.Collapsed; leafText.Text = (Item.Plain ? "Text only" + Say.Dot : "") + (page + 1).ToString("N0") + " of " + Item.Pages.ToString("N0"); leaf.ToolTip = Item.Plain ? "Only the text of older Word files can be shown, without pictures or layout" : null;
            back.IsEnabled = page > 0; on.IsEnabled = page + 1 < Item.Pages;
        }
        /// <summary>As wide as fits, to read it, or the whole page again.</summary>
        public void Enlarge() { if (Item.Paper == null || Failed || picture.Source == null) return; big = !big; down = 0; Fit(room); }
        void Wheel(object s, MouseWheelEventArgs e)
        {
            e.Handled = true; double most = Math.Max(0, picture.Height - Height); if (big && (e.Delta < 0 ? down < most - 1 : down > 1)) { down -= e.Delta; wheel = 0; Fit(room); return; }
            wheel = Math.Sign(wheel) == -Math.Sign(e.Delta) ? e.Delta : wheel + e.Delta; if (Math.Abs(wheel) < 120) return; Leaf(wheel < 0 ? 1 : -1); wheel = 0;
        }

        string why;
        void Fail()
        {
            Failed = true;
            note.Text = why != null ? why : Item.Why != null ? Item.Why : Item.Missing ? "This file isn't there any more." : Item.Video ? "No preview for this video yet." : "Windows can't show this file. You can still open it in another app.";
        }

        public void Fit(Size r)
        {
            room = r; if (r.Width < 40 || r.Height < 40) return;
            double w = r.Width, h = w / aspect; if (h > r.Height) { h = r.Height; w = h * aspect; }
            if (big) { w = Math.Min(r.Width, aspect > 1 ? r.Width : 1000); h = w / aspect; }
            if (natural > 0 && natural < 500 && !Item.Video) { double most = natural * 2.5, now = Math.Max(w, h); if (now > most) { w *= most / now; h *= most / now; } }
            Width = Math.Max(w, 60); Height = Math.Max(h, 60);
            if (Item.Paper != null) { picture.Width = Width; picture.Height = Height; Height = Math.Min(Height, r.Height); down = Math.Max(0, Math.Min(picture.Height - Height, down)); Canvas.SetTop(picture, -down); }
            Clip = new RectangleGeometry(new Rect(0, 0, Width, Height), 22, 22);
        }

        public void Play(Settings set, bool start)
        {
            if (Item.Gif) { if (gif == null) gif = new Gif(Item.Path, start, b => { gifShown = true; picture.Source = b; if (natural == 0) { natural = Math.Max(b.PixelWidth, b.PixelHeight); aspect = b.PixelWidth / (double)b.PixelHeight; Fit(room); } }); return; }
            if (Player != null) return;
            var p = Player = new Video(Item.Path, set.Muted, set.Volume, start) { Visibility = Visibility.Hidden };
            p.Ready += () => { if (Player != p) return; aspect = p.W / (double)p.H; note.Text = ""; Failed = false; Fit(room); still = true; See(); if (Playing != null) Playing(); };
            p.Failed += () => { if (Player != p) return; Failed = true; note.Text = ""; Close(); if (Playing != null) Playing();
                System.Threading.ThreadPool.QueueUserWorkItem(o => { string s = Media.WhyNot(Item.Path); Dispatcher.BeginInvoke(new Action(() => { note.Text = why = s; if (picture.Source != null) { picture.Opacity = 0.15; } })); }); };
            Children.Insert(2, p); p.Visibility = Visibility.Visible; still = false; p.Width = p.Height = 1;
        }
        bool still, moving, gifShown;
        public bool Started { get { return Player != null || gif != null; } }
        public void Pause(bool stop) { if (gif != null) gif.Paused = stop; else if (Player != null) { if (stop) Player.Pause(); else Player.Play(); } }
        /// <summary>The video shows only while the card lies still; a moving card shows its picture.</summary>
        void See() { if (Player == null || !still) return; Player.Width = Player.Height = double.NaN; Player.Visibility = moving ? Visibility.Hidden : Visibility.Visible; }

        /// <summary>Lets go of the file, so that it can be moved.</summary>
        public void Close() { if (gif != null) { gif.Stop(); gif = null; } if (Player == null) return; var p = Player; Player = null; p.Close(); Children.Remove(p); p.Dispose(); }

        public void Stamp(string s, Brush color, double strength, HorizontalAlignment side)
        {
            stampText.Text = s; stamp.Background = color; stamp.Opacity = Math.Max(0, Math.Min(1, strength)); stamp.HorizontalAlignment = side;
        }

        public void Glide(double x, double y, double tilt, int ms, Action then)
        {
            moving = true; See();
            var ease = new QuadraticEase { EasingMode = then == null ? EasingMode.EaseOut : EasingMode.EaseIn };
            var d = new Duration(TimeSpan.FromMilliseconds(ms));
            var a = new DoubleAnimation(x, d) { EasingFunction = ease };
            int mine = ++glide; a.Completed += (s, e) => { if (then != null) then(); else if (mine == glide) { moving = false; See(); } };
            Move.BeginAnimation(TranslateTransform.XProperty, a);
            Move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, d) { EasingFunction = ease });
            Tilt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(tilt, d) { EasingFunction = ease });
        }
        int glide;
        public void Hold(double x, double y, double tilt)
        {
            glide++; moving = Math.Abs(x) + Math.Abs(y) > 4; See();
            Move.BeginAnimation(TranslateTransform.XProperty, null); Move.BeginAnimation(TranslateTransform.YProperty, null); Tilt.BeginAnimation(RotateTransform.AngleProperty, null);
            Move.X = x; Move.Y = y; Tilt.Angle = tilt;
        }
    }

    /// <summary>A slider that goes where you click, and can be dragged from there. Windows' own one keeps such clicks to itself.</summary>
    class Line : Slider
    {
        public Action Moved, Done; public bool Held { get; private set; }
        public Line() { Focusable = false; VerticalAlignment = VerticalAlignment.Center; }
        public System.Windows.Controls.Primitives.Track Track { get { return GetTemplateChild("PART_Track") as System.Windows.Controls.Primitives.Track; } }
        public void Down(Point p) { Held = true; To(p); }
        public void To(Point p) { if (!Held || Track == null) return; double v = Track.ValueFromPoint(p); if (double.IsNaN(v) || double.IsInfinity(v)) return; Value = Math.Max(Minimum, Math.Min(Maximum, v)); if (Moved != null) Moved(); }
        public void Up() { if (!Held) return; Held = false; if (Done != null) Done(); }
        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e) { e.Handled = true; if (Track == null) return; Down(e.GetPosition(Track)); if (!CaptureMouse()) Up(); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (Held) To(e.GetPosition(Track)); }
        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnPreviewMouseLeftButtonUp(e); if (Held) { e.Handled = true; ReleaseMouseCapture(); Up(); } }
        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); Up(); }
    }

    /// <summary>What is under a playing video: the timeline, the time and the sound.</summary>
    class PlayerBar : Grid
    {
        readonly Func<Video> player; readonly TextBlock clock = Look.Gap(Look.T("", 13, Look.Soft), 12, 0, 12); readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        public readonly Line Seek = new Line { Maximum = 1 }; public readonly Sound Sound; readonly Button trim;
        public PlayerBar(Settings set, Func<Video> player, Action cut)
        {
            this.player = player; MaxWidth = 720; Height = 30; Sound = new Sound(set, player); clock.VerticalAlignment = VerticalAlignment.Center; System.Windows.Automation.AutomationProperties.SetName(Seek, "Place in the video");
            ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Children.Add(Seek); Children.Add(Look.At(clock, 0, 1)); Children.Add(Look.At(Sound, 0, 2));
            trim = Look.Gap(Look.Btn(Look.T("Trim", 13, Look.Text, true), Look.Panel, cut, 14, new Thickness(12, 3, 12, 3), false), 12); trim.VerticalAlignment = VerticalAlignment.Center; ToolTipService.SetShowOnDisabled(trim, true); ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); Children.Add(Look.At(trim, 0, 3));
            // Stops just short of the end, where the video would start again.
            Seek.Moved = () => { var p = player(); if (p == null || p.W == 0) return; double all = p.Length.TotalSeconds; p.Scrub(TimeSpan.FromSeconds(Math.Max(0, Math.Min(all - 0.3, all * Seek.Value)))); Tick(); };
            Seek.Done = () => { var p = player(); if (p != null) p.Release(false); };
            tick.Tick += (s, e) => Tick(); Loaded += (s, e) => tick.Start(); Unloaded += (s, e) => tick.Stop();
        }
        /// <summary>Only some kinds of video can be trimmed, and not while they are being shrunk.</summary>
        public void For(Item i, bool busy) { bool kind = i != null && Cutter.Kind(i); trim.IsEnabled = kind && !busy; trim.ToolTip = busy ? "It is being shrunk" : kind ? "Keep only a part of this video" : "Only MP4 and MOV videos can be trimmed"; }
        public void Tick()
        {
            var p = player(); if (p == null || p.W == 0) { if (!Seek.Held) Seek.Value = 0; clock.Text = ""; return; }
            var all = p.Length; var at = p.Position; clock.Text = Say.Time(at) + " / " + Say.Time(all); if (!Seek.Held && all.TotalSeconds > 0) Seek.Value = at.TotalSeconds / all.TotalSeconds;
        }
    }

    /// <summary>The sound button with the volume beside it. All the way down is the same as off, and turning it on again brings the old level back.</summary>
    class Sound : StackPanel
    {
        readonly Settings set; readonly Func<Video> player; readonly TextBlock text = Look.T("", 13, Look.Text, true); readonly Button button; bool drawing;
        public readonly Line Level;
        public Sound(Settings set, Func<Video> player)
        {
            this.set = set; this.player = player; Orientation = Orientation.Horizontal; VerticalAlignment = VerticalAlignment.Center;
            text.MinWidth = 68; text.TextAlignment = TextAlignment.Center; button = Look.Btn(text, Look.Panel, Toggle, 14, new Thickness(12, 3, 12, 3), false);
            Level = new Line { Maximum = 100, Width = 100, Margin = new Thickness(10, 0, 0, 0) }; System.Windows.Automation.AutomationProperties.SetName(Level, "Volume");
            Level.ValueChanged += (s, e) => { if (drawing) return; int v = (int)Math.Round(e.NewValue); set.Muted = v == 0; if (v > 0) set.Volume = v; Apply(); };
            Level.Done = set.Save; MouseWheel += (s, e) => { e.Handled = true; Level.Value += e.Delta > 0 ? 5 : -5; set.Save(); };
            Children.Add(button); Children.Add(Level); Draw();
        }
        public void Toggle() { set.Muted = !set.Muted; set.Save(); Apply(); }
        void Apply() { var p = player(); if (p != null) { p.Volume = set.Volume; p.Muted = set.Muted; } Draw(); }
        public void Draw()
        {
            bool off = set.Muted; text.Text = off ? "Sound: off" : "Sound: on"; text.Foreground = off ? Look.Ink : Look.Text; button.Background = off ? Look.Yellow : Look.Panel;
            button.ToolTip = (off ? "Turn the sound on (" : "Turn the sound off (") + MainWindow.KeyName(set.Keys[Act.Mute]) + ")"; Level.ToolTip = off ? "Volume" : "Volume: " + set.Volume + "%"; drawing = true; Level.Value = off ? 0 : set.Volume; drawing = false;
        }
    }

    class Deck : Grid
    {
        struct Past { public Item Item; public Status Before; public Trip Trip; }
        readonly MainWindow app; readonly string title; readonly Func<Item, bool> belongs; readonly bool later;
        List<Item> queue; readonly Stack<Past> past = new Stack<Past>();
        int pos; Order order;
        Card now, next;
        readonly Grid stage = new Grid { ClipToBounds = false, Background = Brushes.Transparent };
        readonly TextBlock name, facts, place, orderText;
        public readonly PlayerBar Bar; readonly Button undo, bin; public Sound Sound { get { return Bar.Sound; } }
        readonly DispatcherTimer wait;
        bool paused, dragging, returning; Point from;

        public Item Current { get { return pos < queue.Count ? queue[pos] : null; } }
        public Card Showing { get { return now; } }
        public int Left { get { return queue.Count - pos; } }

        public Deck(MainWindow app, string title, Func<Item, bool> belongs, Order order, bool later = false)
        {
            this.app = app; this.title = title; this.belongs = belongs; this.order = order; this.later = later;
            foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto }) RowDefinitions.Add(new RowDefinition { Height = h });
            queue = Fresh();

            // top: back, where we are, order, bin
            var top = Look.Gap(new DockPanel(), 24, 16, 24, 8);
            var back = Look.Round(Look.IBack, "Back (Esc)", app.Back, false); DockPanel.SetDock(back, Dock.Left); top.Children.Add(back);
            bin = Look.Btn(null, Look.Pink, app.ShowBin, 20, null, false, "Open the Bin"); DockPanel.SetDock(bin, Dock.Right); top.Children.Add(bin);
            orderText = Look.T("", 14, Look.Text, true);
            var ob = Look.Gap(Look.Btn(orderText, Look.Panel, NextOrder, 20, null, false, "Change the order"), 0, 0, 10); DockPanel.SetDock(ob, Dock.Right); top.Children.Add(ob);
            place = Look.T("", 13, Look.Soft);
            var where = Look.Gap(Look.Col(Look.T(title, 18, Look.Text, true), place), 16, 2); top.Children.Add(where);
            Children.Add(Look.At(top, 0));

            Children.Add(Look.At(Look.Gap(stage, 40, 6, 40, 8), 1));
            name = Look.T("", 15, Look.Text, true); name.TextAlignment = TextAlignment.Center;
            facts = Look.T("", 13, Look.Soft, false, 2); facts.TextAlignment = TextAlignment.Center;
            Children.Add(Look.At(Look.Gap(Look.Col(name, facts), 40, 2, 40, 6), 2));

            // video controls
            Bar = Look.Gap(new PlayerBar(app.Settings, () => now == null ? null : now.Player, Trim) { Visibility = Visibility.Hidden }, 40, 0, 40, 4); Children.Add(Look.At(Bar, 3));

            // the choices
            undo = Choice("Undo", Look.IUndo, Look.Panel, Look.Text, Act.Undo, Undo);
            var b1 = Choice("Bin", Look.IBin, Look.Pink, Look.Ink, Act.Bin, () => Decide(Status.Bin));
            var b2 = Choice("Later", Look.ISave, Look.Lilac, Look.Ink, Act.Later, () => Decide(Status.Later));
            var b3 = Choice("Keep", Look.ICheck, Look.Green, Look.Ink, Act.Keep, () => Decide(Status.Keep));
            var b4 = Choice("Move", Look.IMove, Look.Yellow, Look.Ink, Act.Move, () => Move(false)); b4.ToolTip = "Moves it to your folder now. Undo brings it back. Hold Shift with the key to choose another folder.";
            var line = app.Settings.Mirrored ? Look.Row(undo, b3, b2, b1, b4) : Look.Row(undo, b1, b2, b3, b4);
            line.HorizontalAlignment = HorizontalAlignment.Center;
            Children.Add(Look.At(Look.Gap(line, 0, 4, 0, 20), 4));

            wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; wait.Tick += (s, e) => { wait.Stop(); StartVideo(); };
            stage.SizeChanged += (s, e) => { if (now != null) now.Fit(Room()); if (next != null) next.Fit(Room()); };
            stage.MouseLeftButtonDown += Down; stage.MouseMove += Drag; stage.MouseLeftButtonUp += Up; stage.LostMouseCapture += (s, e) => Release();
            Unloaded += (s, e) => Leave();
            Show(null);
        }

        List<Item> Fresh() { return Sorted.By(app.Items().Where(i => !i.Missing && belongs(i) && i.Status == (later ? Status.Later : Status.None)), order); }

        /// <summary>The scan found more, or the order changed. What is on screen and what was swiped stays.</summary>
        public void Refill(bool keepCurrent)
        {
            var head = queue.Take(pos + (keepCurrent && Current != null ? 1 : 0)).ToList(); var had = new HashSet<Item>(head);
            queue = head; queue.AddRange(Fresh().Where(i => !had.Contains(i)));
            if (keepCurrent && now != null) { Discard(next); next = null; Prepare(); Words(); } else { Discard(now); now = null; Show(null); }
        }
        /// <summary>Back from another page, such as the Bin. What was taken back there comes round again, and the rest can still be undone.</summary>
        public void Resume()
        {
            var want = later ? Status.Later : Status.None; var kept = past.Where(p => p.Trip != null || p.Item.Status != want).Reverse().ToList(); var at = Current; past.Clear(); foreach (var p in kept) past.Push(p);
            if (now != null) now.Close(); if (next != null) next.Close(); stage.Children.Clear(); now = next = null; returning = false;
            var head = kept.Select(p => p.Item).ToList(); var fresh = Fresh(); if (at != null && fresh.Remove(at)) fresh.Insert(0, at); var had = new HashSet<Item>(head); queue = head; pos = head.Count; queue.AddRange(fresh.Where(i => !had.Contains(i))); Show(null);
        }
        void NextOrder() { order = (Order)(((int)order + 1) % 4); Refill(false); }

        Button Choice(string s, string icon, Brush back, Brush ink, Act act, Action go)
        {
            var key = Look.T(MainWindow.KeyName(app.Settings.Keys[act]), 14, ink); key.Opacity = 0.65; key.HorizontalAlignment = HorizontalAlignment.Center;
            var i = Look.Icon(icon, 20, ink); i.HorizontalAlignment = HorizontalAlignment.Center;
            var t = Look.T(s, 15, ink, true, 4); t.HorizontalAlignment = HorizontalAlignment.Center;
            var b = Look.Btn(Look.Col(i, t, key), back, go, 20, new Thickness(10, 8, 10, 8), false, s); b.ToolTip = null;
            b.Width = act == Act.Undo || act == Act.Move ? 110 : 150; b.Margin = new Thickness(6, 0, 6, 0); return b;
        }

        Size Room() { return new Size(Math.Max(0, stage.ActualWidth), Math.Max(0, stage.ActualHeight)); }
        Card Make(Item i) { Card c = null; bool alive = true; c = new Card(i, app.Pics, () => alive); c.Unloaded += (s, e) => alive = false; c.Fit(Room()); return c; }
        void Discard(Card c) { if (c == null) return; c.Close(); stage.Children.Remove(c); }

        void Show(Card entering)
        {
            wait.Stop(); paused = !app.Settings.AutoPlay;
            if (Current != null)
            {
                if (now == null) { now = entering ?? Make(Current); if (now.Parent == null) stage.Children.Add(now); }
                now.Opacity = 1; now.IsHitTestVisible = true; Panel.SetZIndex(now, 1);
                now.Playing += Words;
                if (now.Item.Gif) StartVideo(); else if (now.Item.Video) wait.Start();
            }
            Prepare(); Words();
            if (Current == null) Finished();
        }

        void Prepare()
        {
            if (next == null && pos + 1 < queue.Count)
            {
                next = Make(queue[pos + 1]); next.Opacity = 0; next.IsHitTestVisible = false; Panel.SetZIndex(next, 0); stage.Children.Insert(0, next);
            }
            for (int n = 2; n <= 3 && pos + n < queue.Count; n++) { var i = queue[pos + n]; app.Pics.Get(i, Pictures.Card, b => { }, () => { int at = pos; return at < queue.Count && queue.Skip(at).Take(5).Contains(i); }, true); }
        }

        public void Words()
        {
            var i = Current; undo.IsEnabled = past.Count > 0; orderText.Text = order == Order.Biggest ? "Biggest first" : order == Order.Newest ? "Newest first" : order == Order.Oldest ? "Oldest first" : "Shuffled";
            int n; long size; app.Binned(out n, out size);
            bin.Content = Look.T(n == 0 ? "Bin is empty" : "Bin: " + Say.Files(n, size), 14, Look.Ink, true);
            place.Text = i == null ? "" : (pos + 1).ToString("N0") + " of " + queue.Count.ToString("N0") + (app.Scan.Done ? "" : ", still looking for more");
            name.Text = i == null ? "" : i.Name; name.ToolTip = i == null ? null : i.Path;
            facts.Text = i == null ? "" : Say.Bytes(i.Size) + "   ·   " + i.Taken.ToString("d MMM yyyy") + "   ·   " + app.Short(i.Folder) + (i.Paper == null ? "" : "   ·   " + i.Paper + (i.Pages > 0 ? ", " + (i.Paper == "PPT" ? Say.Count(i.Pages, "slide", "slides") : Say.Count(i.Pages, "page", "pages")) : ""));
            Bar.Visibility = now != null && now.Player != null ? Visibility.Visible : Visibility.Hidden; Bar.For(i, i != null && app.Shrinking(i));
        }

        /// <summary>Opens the trim page for this video, and goes on here afterwards.</summary>
        public void Trim()
        {
            var i = Current; if (i == null || now == null || now.Player == null || returning || !Cutter.Kind(i) || app.Shrinking(i)) return; now.Close(); Words();
            app.ShowTrim(i, (made, replaced) => { if (!IsLoaded || Current != i) return; if (made == null) StartVideo(); else if (replaced) { queue[pos] = made; Discard(now); now = null; Show(null); } else { Refill(true); StartVideo(); } });
        }

        void Finished()
        {
            stage.Children.Clear(); now = next = null;
            int n; long size; app.Binned(out n, out size);
            var c = Look.Col(Look.T(past.Count == 0 ? "Nothing to swipe here" : "All done here", 32, Look.Text, true),
                Look.T(past.Count == 0 ? (app.Scan.Done ? "Every file here already has a choice." : "Still looking through the folder.") : "You swiped " + Say.Files(past.Count) + ".", 16, Look.Soft, false, 6));
            if (n > 0) c.Children.Add(Look.Gap(Look.Bold("Look at the Bin (" + Say.Bytes(size) + ")", app.ShowBin), 0, 22));
            c.Children.Add(Look.Gap(Look.Quiet("Back to the start", app.Home), 0, 10));
            foreach (FrameworkElement e in c.Children) e.HorizontalAlignment = HorizontalAlignment.Center;
            c.VerticalAlignment = VerticalAlignment.Center; stage.Children.Add(c);
        }

        public void Decide(Status s)
        {
            var i = Current; if (i == null || now == null || returning) return;
            if (!i.Missing) { past.Push(new Past { Item = i, Before = i.Status }); app.Store.Set(i, s); }
            else queue.RemoveAt(pos--);
            string says; Brush color; Label(s, out says, out color); Fling(Side(s), s == Status.Later, says, color);
        }

        /// <summary>Sends this file to your folder at once.</summary>
        public void Move(bool ask)
        {
            var i = Current; if (i == null || now == null || returning) return; if (i.Missing) { Decide(Status.Keep); return; }
            string folder = app.MoveFolder(ask); if (folder == null || Current != i || now == null) return;
            if (string.Equals(Path.GetFullPath(folder).TrimEnd('\\'), i.Folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) { app.Toast("It is already in that folder."); return; }
            now.Close(); var before = i.Status; var t = app.Mover.Send(i, folder, f => { app.Toast(i.Name + " wasn't moved. " + Recycle.Explain(f) + "."); if (IsLoaded) Words(); });
            past.Push(new Past { Item = i, Before = before, Trip = t }); Fling(0, false, "Moved", Look.Yellow);
        }

        void Fling(int side, bool rise, string says, Brush color)
        {
            var gone = now; gone.Playing -= Words; gone.Close(); gone.IsHitTestVisible = false; Panel.SetZIndex(gone, 2); double w = Math.Max(600, ActualWidth);
            gone.Stamp(says, color, 1, side < 0 ? HorizontalAlignment.Right : side > 0 ? HorizontalAlignment.Left : HorizontalAlignment.Center);
            gone.Glide(side * w, rise ? -Math.Max(500, ActualHeight) : side == 0 ? Math.Max(500, ActualHeight) : gone.Move.Y + 40, side * 16, 230, () => stage.Children.Remove(gone));
            dragging = false; if (stage.IsMouseCaptured) stage.ReleaseMouseCapture();
            pos++; now = null; var up = next; next = null; Show(up);
        }
        int Side(Status s) { return s == Status.Later ? 0 : (s == Status.Bin) != app.Settings.Mirrored ? -1 : 1; }
        static void Label(Status s, out string t, out Brush b) { t = s == Status.Bin ? "Bin" : s == Status.Keep ? "Keep" : "Later"; b = s == Status.Bin ? Look.Pink : s == Status.Keep ? Look.Green : Look.Lilac; }

        public void Undo()
        {
            if (past.Count == 0 || returning) return;
            var p = past.Pop(); var was = p.Item.Status;
            if (p.Trip != null)
            {
                // The file has to be back in its folder before its card can show it.
                returning = true; app.Mover.Back(p.Trip, ok => { returning = false; if (!ok) { app.Toast(p.Item.Name + " couldn't be brought back. It is in " + (p.Trip.To == null ? "the folder you chose" : Path.GetDirectoryName(p.Trip.To)) + "."); past.Push(p); } else if (IsLoaded) Return(p.Item, 0, 400); }); return;
            }
            if (was != Status.Gone) app.Store.Set(p.Item, p.Before);
            Return(p.Item, Side(was == Status.Gone ? Status.Bin : was), -400);
        }
        void Return(Item i, int side, double y)
        {
            Discard(now); Discard(next); now = next = null; stage.Children.Clear(); pos--;
            Show(null);
            if (now != null) { now.Hold(side * 500, side == 0 ? y : 0, side * 10); now.Glide(0, 0, 0, 220, null); }
        }

        // ----- dragging -----
        void Down(object s, MouseButtonEventArgs e)
        {
            if (now == null || !now.IsMouseOver) return;
            from = e.GetPosition(stage); dragging = true; stage.CaptureMouse(); now.Hold(0, 0, 0);
        }
        void Drag(object s, MouseEventArgs e)
        {
            if (!dragging || now == null) return;
            var v = e.GetPosition(stage) - from; now.Hold(v.X, v.Y, Math.Max(-18, Math.Min(18, v.X / 28)));
            Status to; double how = Aim(v, out to); string t; Brush b; Label(to, out t, out b);
            now.Stamp(t, b, how, to == Status.Later ? HorizontalAlignment.Center : v.X < 0 ? HorizontalAlignment.Right : HorizontalAlignment.Left);
        }
        double Aim(Vector v, out Status to)
        {
            if (-v.Y > Math.Abs(v.X)) { to = Status.Later; return -v.Y / 130; }
            to = (v.X < 0) != app.Settings.Mirrored ? Status.Bin : Status.Keep; return Math.Abs(v.X) / 130;
        }
        void Up(object s, MouseButtonEventArgs e)
        {
            if (!dragging || now == null) return;
            var v = e.GetPosition(stage) - from; dragging = false; stage.ReleaseMouseCapture();
            Status to; if (Aim(v, out to) >= 1) { Decide(to); return; }
            if (v.Length < 5) TogglePlay();
            Settle();
        }
        void Release() { if (dragging) { dragging = false; Settle(); } }
        void Settle() { if (now != null) { now.Stamp("", Look.Pink, 0, HorizontalAlignment.Center); now.Glide(0, 0, 0, 160, null); } }

        // ----- video -----
        void StartVideo() { if (now != null && now.Moves && !now.Item.Missing && !now.Started && (IsLoaded || now.Item.Gif)) { now.Play(app.Settings, !paused); Words(); } }
        void TogglePlay()
        {
            if (now != null) now.Enlarge(); if (now == null || !now.Moves) return;
            paused = !paused; if (!now.Started) StartVideo(); else now.Pause(paused);
        }

        void OpenOutside(bool folder)
        {
            var i = Current; if (i == null || !File.Exists(i.Path)) return;
            if (now != null && now.Started) { paused = true; now.Pause(true); }
            try { if (folder) Process.Start("explorer.exe", "/select,\"" + i.Path + "\""); else Process.Start(i.Path); }
            catch (System.ComponentModel.Win32Exception) { app.Toast("No app on this PC opens this kind of file."); }
        }

        public bool Press(Key k, bool held, bool ctrl, bool shift = false)
        {
            if (ctrl) { if (k == Key.Z && !held) { Undo(); return true; } return false; }
            foreach (var a in app.Settings.Keys) if (a.Value == k)
            {
                if (held) return true;          // holding a key down must not swipe a whole folder away
                switch (a.Key)
                {
                    case Act.Bin: Decide(Status.Bin); break; case Act.Keep: Decide(Status.Keep); break; case Act.Later: Decide(Status.Later); break;
                    case Act.Undo: Undo(); break; case Act.Play: TogglePlay(); break; case Act.Mute: Sound.Toggle(); break;
                    case Act.Open: OpenOutside(false); break; case Act.Show: OpenOutside(true); break; case Act.Move: Move(shift); break;
                }
                return true;
            }
            if (now != null && (k == Key.PageDown || k == Key.PageUp)) { now.Leaf(k == Key.PageDown ? 1 : -1); return true; }
            return false;
        }

        public void Leave() { wait.Stop(); if (now != null) now.Close(); if (next != null) next.Close(); }
    }
}
