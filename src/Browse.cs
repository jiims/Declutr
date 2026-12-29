// Everything in a folder as a grid of pictures, with a slider for their size.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Declutr
{
    /// <summary>A grid that only builds the pictures you can see, so it doesn't matter how many there are.</summary>
    class Tiles : ScrollViewer
    {
        public const double Smallest = 90, Largest = 420; const double Gap = 10;
        class Tile { public Item Item; public Border Box; public Image Picture; public TextBlock Name; public Border Mark, Kind; public TextBlock None; public int Asked, Turn; public Gif Gif; public BitmapSource Still; }
        readonly MainWindow app; readonly Canvas canvas = new Canvas(); readonly Dictionary<int, Tile> shown = new Dictionary<int, Tile>(); readonly Stack<Tile> spare = new Stack<Tile>();
        List<Item> items = new List<Item>(); double want, side, rowHeight = 1, spot; int columns = 1, anchor, at = -1; bool placing;
        public Action<Item> Open; public Action<double> Resized;

        public Tiles(MainWindow app, double size)
        {
            this.app = app; want = size; Content = canvas; Focusable = true; FocusVisualStyle = null; VerticalScrollBarVisibility = ScrollBarVisibility.Visible; HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled; canvas.Background = Brushes.Transparent; canvas.VerticalAlignment = VerticalAlignment.Top;
            ScrollChanged += (s, e) =>
            {
                if (placing) return; if (e.ViewportWidthChange != 0) { Arrange(); return; }
                if (e.VerticalChange != 0 && IsLoaded) { spot = VerticalOffset; anchor = (int)(spot / rowHeight + 0.5) * columns; } Place();
            };
            PreviewMouseWheel += (s, e) => { e.Handled = true; if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) Bigger(e.Delta > 0); else ScrollToVerticalOffset(VerticalOffset - e.Delta * 1.3); };
            Loaded += (s, e) => { Arrange(); Focus(); }; Unloaded += (s, e) => { foreach (var t in shown.Values) Release(t); shown.Clear(); spare.Clear(); canvas.Children.Clear(); };
        }

        public List<Item> List { get { return items; } }
        public int Built { get { return shown.Count; } }       // for the tests
        public int Columns { get { return columns; } }
        public Item First { get { int n = (int)(VerticalOffset / rowHeight + 0.5) * columns; return n < items.Count ? items[n] : null; } }
        public double Size { get { return want; } set { value = Math.Max(Smallest, Math.Min(Largest, value)); if (value == want) return; want = value; Arrange(); } }
        void Bigger(bool more) { Size = want * (more ? 1.15 : 1 / 1.15); if (Resized != null) Resized(want); }

        /// <summary>Shows this list. Where you were and the chosen picture stay, as far as they are still in it.</summary>
        public void Set(List<Item> list, bool top)
        {
            var chosen = at >= 0 && at < items.Count ? items[at] : null; items = list; at = chosen == null ? -1 : list.IndexOf(chosen); if (top) { anchor = 0; spot = 0; }
            foreach (int n in shown.Keys.ToList()) if (n >= list.Count || shown[n].Item != list[n]) Remove(n); else Dress(shown[n], n);
            Arrange();
        }

        void Arrange()
        {
            if (ViewportWidth < 50 || placing) return; placing = true; int before = columns; double high = rowHeight;
            // As many as fit at the size asked for, then a little larger so that they fill the row.
            columns = Math.Max(1, (int)((ViewportWidth + 0.5) / (want + Gap))); side = Math.Floor(ViewportWidth / columns) - Gap; rowHeight = side + Gap + (Named ? 24 : 0);
            canvas.Height = Math.Ceiling(items.Count / (double)columns) * rowHeight; UpdateLayout();
            if (columns != before || rowHeight != high) spot = anchor / columns * rowHeight; ScrollToVerticalOffset(spot); UpdateLayout(); placing = false;
            foreach (var x in shown) Fit(x.Value, x.Key); Place();
        }
        bool Named { get { return side >= 110; } }

        void Place()
        {
            if (!IsLoaded && !IsVisible) return;
            int from = Math.Max(0, (int)(VerticalOffset / rowHeight) - 1) * columns, to = Math.Min(items.Count, ((int)((VerticalOffset + ViewportHeight) / rowHeight) + 2) * columns);
            foreach (int n in shown.Keys.Where(k => k < from || k >= to).ToList()) Remove(n);
            for (int n = to - 1; n >= from; n--) if (!shown.ContainsKey(n)) Add(n);       // the newest request loads first, so the top row is asked for last
        }

        void Add(int n)
        {
            var i = items[n]; var t = spare.Count > 0 ? spare.Pop() : Make(); shown[n] = t; t.Item = i; t.Asked = 0; t.Still = null; t.Picture.Source = null; t.None.Visibility = Visibility.Collapsed; t.Name.Text = i.Name;
            t.Kind.Visibility = i.Video || i.Gif || i.Paper != null ? Visibility.Visible : Visibility.Collapsed; ((TextBlock)t.Kind.Child).Text = i.Video ? "▶" : i.Paper ?? "GIF"; t.Box.ToolTip = i.Name + "\n" + Say.Bytes(i.Size) + ", " + i.Taken.ToString("d MMM yyyy"); System.Windows.Automation.AutomationProperties.SetName(t.Box, i.Name); t.Box.Visibility = Visibility.Visible; Dress(t, n); Fit(t, n);
        }
        /// <summary>An empty place for a picture. The ones that leave the screen are used again for the ones that come in.</summary>
        Tile Make()
        {
            var t = new Tile { Picture = new Image { Stretch = Stretch.Uniform }, Name = Look.T("", 12, Look.Soft), None = Look.T("No preview", 12, Look.Soft), Kind = Badge("", Look.Ink, Look.White, HorizontalAlignment.Left), Mark = Badge("", Look.Pink, Look.Ink, HorizontalAlignment.Right) }; RenderOptions.SetBitmapScalingMode(t.Picture, BitmapScalingMode.HighQuality);
            t.None.HorizontalAlignment = HorizontalAlignment.Center; t.None.VerticalAlignment = VerticalAlignment.Center; t.Name.TextAlignment = TextAlignment.Center; t.Name.IsHitTestVisible = false;
            var g = new Grid(); foreach (UIElement e in new UIElement[] { t.None, t.Picture, t.Kind, t.Mark }) g.Children.Add(e);
            t.Box = new Border { Background = Look.Panel, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(3), Padding = new Thickness(3), Child = g, Cursor = Cursors.Hand };
            t.Box.MouseLeftButtonUp += (s, e) => { int k = items.IndexOf(t.Item); if (k >= 0) { Choose(k); Go(); } };
            t.Box.MouseEnter += (s, e) => { if (t.Item.Gif) Play(t); }; t.Box.MouseLeave += (s, e) => Still(t); canvas.Children.Add(t.Box); canvas.Children.Add(t.Name); return t;
        }
        static Border Badge(string s, Brush back, Brush ink, HorizontalAlignment where) { return new Border { Background = back, CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(4), HorizontalAlignment = where, VerticalAlignment = VerticalAlignment.Top, Child = Look.T(s, 11, ink, true) }; }
        void Dress(Tile t, int n)
        {
            var s = t.Item.Status; t.Mark.Visibility = s == Status.None ? Visibility.Collapsed : Visibility.Visible; t.Mark.Background = s == Status.Bin ? Look.Pink : s == Status.Later ? Look.Lilac : Look.Green; ((TextBlock)t.Mark.Child).Text = s == Status.Bin ? "Bin" : s == Status.Later ? "Later" : "Kept";
            t.Picture.Opacity = s == Status.Bin ? 0.4 : 1; t.Box.BorderBrush = n == at ? Look.Text : Brushes.Transparent;
        }
        void Fit(Tile t, int n)
        {
            double x = n % columns * (side + Gap), y = n / columns * rowHeight; t.Box.Width = t.Box.Height = side; Canvas.SetLeft(t.Box, x); Canvas.SetTop(t.Box, y);
            t.Name.Visibility = Named ? Visibility.Visible : Visibility.Collapsed; t.Name.Width = side; Canvas.SetLeft(t.Name, x); Canvas.SetTop(t.Name, y + side + 3);
            var on = PresentationSource.FromVisual(this); int size = side * (on == null ? 1 : on.CompositionTarget.TransformToDevice.M11) <= Pictures.Thumb * 1.1 ? Pictures.Thumb : 512; if (size <= t.Asked) return;
            t.Asked = size; int turn = t.Turn; app.Pics.Get(t.Item, size, p => { if (turn != t.Turn) return; if (p == null && t.Still == null) t.None.Visibility = Visibility.Visible; if (p == null || size < t.Asked && t.Still != null) return; t.Still = p; if (t.Gif == null) t.Picture.Source = p; }, () => turn == t.Turn && t.Asked == size);
        }
        void Play(Tile t) { if (t.Gif != null) return; int turn = t.Turn; t.Gif = new Gif(t.Item.Path, true, p => { if (turn == t.Turn && t.Gif != null) t.Picture.Source = p; }); }
        static void Still(Tile t) { if (t.Gif == null) return; t.Gif.Stop(); t.Gif = null; t.Picture.Source = t.Still; }
        static void Release(Tile t) { t.Turn++; Still(t); }
        void Remove(int n) { var t = shown[n]; Release(t); shown.Remove(n); t.Box.Visibility = t.Name.Visibility = Visibility.Collapsed; spare.Push(t); }

        // ----- the keyboard -----
        void Choose(int n)
        {
            int was = at; at = Math.Max(0, Math.Min(items.Count - 1, n)); Tile t; if (shown.TryGetValue(was, out t)) { Dress(t, was); if (t.Item.Gif && was != at) Still(t); }
            double y = at / columns * rowHeight; if (y < VerticalOffset) ScrollToVerticalOffset(y); else if (y + rowHeight > VerticalOffset + ViewportHeight) ScrollToVerticalOffset(y + rowHeight - ViewportHeight); UpdateLayout();
            if (shown.TryGetValue(at, out t)) { Dress(t, at); if (t.Item.Gif) Play(t); }
        }
        void Go() { if (at >= 0 && at < items.Count && Open != null) Open(items[at]); }
        /// <summary>Marks this one, for when the large view was closed on it.</summary>
        public void Mark(Item i) { int n = items.IndexOf(i); if (n >= 0) Choose(n); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (items.Count > 0) e.Handled = Press(e.Key, (Keyboard.Modifiers & ModifierKeys.Control) != 0); if (!e.Handled) base.OnKeyDown(e);
        }
        public bool Press(Key k, bool ctrl)
        {
            int now = at >= 0 ? at : Math.Min(anchor, items.Count - 1), page = Math.Max(1, (int)(ViewportHeight / rowHeight)) * columns; bool none = at < 0;
            switch (k)
            {
                case Key.Left: Choose(none ? now : now - 1); return true; case Key.Right: Choose(none ? now : now + 1); return true;
                case Key.Up: Choose(none ? now : now - columns < 0 ? now : now - columns); return true; case Key.Down: Choose(none ? now : now + columns); return true;
                case Key.PageUp: Choose(now - page); return true; case Key.PageDown: Choose(now + page); return true;
                case Key.Home: Choose(0); return true; case Key.End: Choose(items.Count - 1); return true; case Key.Enter: case Key.Space: Go(); return true;
                case Key.OemPlus: case Key.Add: if (ctrl) Bigger(true); return ctrl; case Key.OemMinus: case Key.Subtract: if (ctrl) Bigger(false); return ctrl;
            }
            return false;
        }
    }

    partial class MainWindow
    {
        public Tiles Tiles;
        void Browse(string title, Func<Item, bool> which)
        {
            var order = Order.Newest; int filter = 0; string seen = null; TextBlock sub = null; Button swipe = null; var empty = Look.T("", 16, Look.Soft); empty.HorizontalAlignment = HorizontalAlignment.Center; empty.VerticalAlignment = VerticalAlignment.Center;
            var tiles = Tiles = new Tiles(this, Settings.GridSize); var tools = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            Action<bool> draw = top =>
            {
                var all = snap.Where(i => i.Status != Status.Gone && !i.Missing && which(i)).ToList(); int left = all.Count(Fresh); seen = snap.Count + "|" + Scan.Done;
                var list = Sorted.By(filter == 0 ? all : all.Where(i => Fresh(i) == (filter == 1)), order); tiles.Set(list, top); swipe.IsEnabled = left > 0;
                sub.Text = Say.Files(all.Count, all.Sum(i => i.Size)) + ". " + (left == 0 ? "Every one has a choice." : left.ToString("N0") + " left to swipe.") + (Scan.Done ? "" : " Still looking for more.");
                empty.Text = list.Count > 0 ? "" : !Scan.Done ? "Still looking through the folder." : filter == 1 ? "Nothing left to swipe here." : filter == 2 ? "Nothing here has a choice yet." : "Nothing here.";
            };
            Action bar = null; bar = () =>
            {
                tools.Children.Clear();
                var slider = new Line { Minimum = Tiles.Smallest, Maximum = Tiles.Largest, Value = tiles.Size, Width = 170, ToolTip = "Picture size (or Ctrl and the mouse wheel)" }; System.Windows.Automation.AutomationProperties.SetName(slider, "Picture size");
                slider.ValueChanged += (s, e) => { tiles.Size = e.NewValue; Settings.GridSize = (int)tiles.Size; }; tiles.Resized = v => slider.Value = v;
                var size = Look.Row(Look.Gap(Look.Icon(Look.IPicture, 13, Look.Soft), 0, 0, 8), slider, Look.Gap(Look.Icon(Look.IPicture, 22, Look.Soft), 8)); size.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(size, Dock.Right); tools.Children.Add(size);
                var orders = new[] { Order.Newest, Order.Oldest, Order.Biggest };
                tools.Children.Add(Look.Row(Options(new[] { "All", "To swipe", "Swiped" }, filter, Look.Panel, n => { filter = n; bar(); draw(true); }), Look.Gap(Options(new[] { "Newest", "Oldest", "Biggest" }, Array.IndexOf(orders, order), Look.Panel, n => { order = orders[n]; bar(); draw(true); }), 18)));
            };
            swipe = Look.Btn(Look.T("Swipe these", 14, Look.Ink, true), Look.Yellow, () => Swipe(title, which));
            var body = new DockPanel(); DockPanel.SetDock(tools, Dock.Top); body.Children.Add(tools); var stage = new Grid(); stage.Children.Add(tiles); stage.Children.Add(empty); body.Children.Add(stage);
            var f = Frame(title, " ", body, swipe); f.MaxWidth = double.PositiveInfinity; sub = ((StackPanel)((DockPanel)f.Children[0]).Children[2]).Children[1] as TextBlock;
            tiles.Open = i => ShowLarge(tiles.List, i, last => { draw(false); tiles.Mark(last); tiles.Focus(); }, true);
            Turn(f, () => { if (seen != snap.Count + "|" + Scan.Done) draw(false); }, () => { Tiles = tiles; draw(false); }); f.Loaded += (s, e) => Tiles = tiles; f.Unloaded += (s, e) => { if (Tiles == tiles) Tiles = null; Settings.Save(); };
            bar(); draw(true);
        }

        /// <summary>A few choices side by side, with the one in use filled in.</summary>
        static StackPanel Options(string[] names, int chosen, Brush back, Action<int> pick)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            for (int k = 0; k < names.Length; k++) { int n = k; bool on = n == chosen; row.Children.Add(Look.Gap(Look.Btn(Look.T(names[n], 14, on ? Look.OnStrong : Look.Text, true), on ? Look.Strong : back, () => { if (n != chosen) pick(n); }, 20, new Thickness(16, 9, 16, 9), true, on ? names[n] + ", chosen" : names[n]), n == 0 ? 0 : 6)); }
            return row;
        }
    }
}
