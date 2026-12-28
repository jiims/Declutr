// The Stats page: numbers and charts made from the list of choices. Everything is worked out on this PC.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Declutr
{
    enum Period { Week, Month, Year, All }

    /// <summary>One column of a chart: a day, a month, a year or an hour.</summary>
    class Slot { public DateTime From; public string Short, Full; public Tally T = new Tally(); }

    /// <summary>The sums behind the page, apart from anything on screen so that they can be tested.</summary>
    class Sums
    {
        public readonly List<Slot> Slots = new List<Slot>(), Hours = new List<Slot>();
        public readonly Tally All = new Tally();
        public readonly Tally[] Kinds = { new Tally(), new Tally(), new Tally() };                 // photos, screenshots, videos
        public readonly List<KeyValuePair<string, long>> Folders, Biggest;
        public readonly int ActiveDays, LongestRun, BestCount; public readonly DateTime BestDay;

        public Sums(List<Event> all, Period p, DateTime today)
        {
            DateTime first = all.Count == 0 ? today : all.Min(e => e.When).Date, from; string step = "day";
            if (p == Period.Week) from = today.AddDays(-6); else if (p == Period.Month) from = today.AddDays(-29);
            else if (p == Period.Year) { from = new DateTime(today.Year, today.Month, 1).AddMonths(-11); step = "month"; }
            else
            {
                double days = (today - first).TotalDays; from = days < 14 ? today.AddDays(-13) : first;
                if (days > 1100) { step = "year"; from = new DateTime(first.Year, 1, 1); } else if (days > 45) { step = "month"; from = new DateTime(first.Year, first.Month, 1); }
            }
            Func<DateTime, DateTime> next = d => step == "day" ? d.AddDays(1) : step == "month" ? d.AddMonths(1) : d.AddYears(1), start = d => step == "day" ? d.Date : step == "month" ? new DateTime(d.Year, d.Month, 1) : new DateTime(d.Year, 1, 1);
            for (var d = from; d <= today; d = next(d))
                Slots.Add(new Slot { From = d, Short = d.ToString(step == "day" ? "d MMM" : step == "month" ? "MMM" : "yyyy"), Full = d.ToString(step == "day" ? "ddd d MMM yyyy" : step == "month" ? "MMMM yyyy" : "yyyy") });
            for (int h = 0; h < 24; h++) { var t = today.AddHours(h); Hours.Add(new Slot { From = t, Short = t.ToString("t"), Full = t.ToString("t") + " to " + t.AddHours(1).ToString("t") }); }
            var by = Slots.ToDictionary(s => s.From); var folders = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase); var swiped = new Dictionary<DateTime, int>(); var files = new List<Event>();
            foreach (var e in all)
            {
                if (e.When.Date < from) continue; Slot s;
                if (by.TryGetValue(start(e.When), out s)) s.T.Count(e.S, e.Size, 1);
                All.Count(e.S, e.Size, 1); Kinds[Media.IsVideo(e.Path) ? 2 : Media.IsScreenshot(e.Path) ? 1 : 0].Count(e.S, e.Size, 1);
                if (e.S == Status.Gone || e.S == Status.Shrunk) { string f = Folder(e.Path); long n; folders.TryGetValue(f, out n); folders[f] = n + e.Size; if (e.S == Status.Gone) files.Add(e); }
                if (!Tally.Swipe(e.S)) continue;
                Hours[e.When.Hour].T.Count(e.S, e.Size, 1); int c; swiped.TryGetValue(e.When.Date, out c); swiped[e.When.Date] = c + 1;
            }
            Folders = folders.OrderByDescending(f => f.Value).Take(6).ToList();
            Biggest = files.OrderByDescending(e => e.Size).Take(6).Select(e => new KeyValuePair<string, long>(e.Path, e.Size)).ToList();
            ActiveDays = swiped.Count; int run = 0; DateTime before = DateTime.MinValue;
            foreach (var d in swiped.OrderBy(x => x.Key)) { run = before.AddDays(1) == d.Key ? run + 1 : 1; before = d.Key; LongestRun = Math.Max(LongestRun, run); if (d.Value > BestCount) { BestCount = d.Value; BestDay = d.Key; } }
        }
        static string Folder(string path) { int at = path.LastIndexOf('\\'); return at < 0 ? path : path.Substring(0, at); }

        /// <summary>One line a day for a spreadsheet. No file or folder names.</summary>
        public static string Csv(List<Event> all)
        {
            var o = new StringBuilder("Date,Swiped,Binned,Binned bytes,Kept,Saved for later,Cleared files,Cleared bytes,Moved to a folder,Videos shrunk\r\n");
            foreach (var g in all.GroupBy(e => e.When.Date).OrderBy(g => g.Key))
            {
                var t = new Tally(); foreach (var e in g) t.Count(e.S, e.Size, 1);
                o.Append(string.Join(",", new object[] { g.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), t.Swipes, t.Binned, t.BinnedBytes, t.Kept, t.Later, t.Cleared, t.ClearedBytes, t.Filed, t.Shrunk }.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)))).Append("\r\n");
            }
            return o.ToString();
        }
    }

    class Part { public string Name; public Brush Color; public Func<Tally, long> Of; public bool Down; }

    /// <summary>Upright columns, stacked when there is more than one part. Parts that go down hang from a zero line in the middle. Point at a column to read its numbers.</summary>
    class Columns : FrameworkElement
    {
        readonly List<Slot> slots; readonly Part[] parts; readonly Func<long, string> say; readonly bool bytes, split; int over = -1; readonly ToolTip tip;
        const double Left = 62, Bottom = 24, Top = 10;

        public Columns(List<Slot> slots, Part[] parts, Func<long, string> say, bool bytes)
        {
            this.slots = slots; this.parts = parts; this.say = say; this.bytes = bytes; split = parts.Any(p => p.Down); Height = split ? 280 : 220;
            tip = Report.Tip(this);
            MouseMove += (s, e) => { int n = (int)((e.GetPosition(this).X - Left) / Band()); Point(n >= 0 && n < slots.Count ? n : -1); };
            MouseLeave += (s, e) => Point(-1);
        }
        double Band() { return Math.Max(1, (ActualWidth - Left) / slots.Count); }
        void Point(int n)
        {
            if (n == over) return; over = n; InvalidateVisual(); tip.IsOpen = false; if (n < 0) return;
            var c = Look.Col(Look.T(slots[n].Full, 13, Look.OnStrong, true));
            foreach (var p in parts) c.Children.Add(Look.T((parts.Length > 1 ? p.Name + ": " : "") + say(p.Of(slots[n].T)), 13, Look.OnStrong));
            tip.Content = c; tip.HorizontalOffset = Left + Band() * (n + 0.5) + 14; tip.VerticalOffset = 20; tip.IsOpen = true;
        }

        /// <summary>A round number for the gridlines, three or four of which reach past the tallest column.</summary>
        public static double Step(double most, bool bytes)
        {
            double unit = 1; if (bytes) while (most / unit >= 1024) unit *= 1024;
            double v = Math.Max(most / unit, bytes ? 0.001 : 1) / 4, ten = Math.Pow(10, Math.Floor(Math.Log10(v)));
            foreach (double m in new[] { 1, 2, 2.5, 5, 10 }) if (m * ten >= v) { double s = m * ten; return bytes ? s * unit : Math.Max(1, Math.Ceiling(s)); }
            return ten * 10 * unit;
        }
        static string Axis(double v, bool bytes)
        {
            if (!bytes) return v.ToString("N0"); if (v == 0) return "0"; string[] u = { "B", "KB", "MB", "GB", "TB" }; int i = 0; while (v >= 1024 && i < 4) { v /= 1024; i++; } return v.ToString("0.##") + " " + u[i];
        }

        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight - Bottom, band = Band(); d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
            Func<Slot, bool, double> sum = (s, down) => parts.Where(p => p.Down == down).Sum(p => (double)p.Of(s.T));
            double most = slots.Max(s => Math.Max(sum(s, false), sum(s, true))), step = Step(split ? most * 2 : most, bytes), top = Math.Max(step, Math.Ceiling(most / step) * step), low = split ? -top : 0; Func<double, double> y = v => h - (v - low) / (top - low) * (h - Top);
            if (over >= 0) d.DrawRectangle(Look.Hair, null, new Rect(Left + band * over, Top, band, h - Top));
            for (double v = low; v <= top + step / 2; v += step)
            {
                double at = Math.Round(y(v)) + 0.5; d.DrawLine(new Pen(split && Math.Abs(v) < step / 2 ? Look.Soft : Look.Hair, 1), new Point(Left, at), new Point(w, at));
                var t = Report.Words(Axis(Math.Abs(v), bytes), 12, this); d.DrawText(t, new Point(Left - 10 - t.Width, at - t.Height / 2));
            }
            double bar = Math.Max(1, Math.Min(24, band * 0.7)), lastEnd = double.MinValue;
            for (int n = 0; n < slots.Count; n++)
            {
                double x = Left + band * n + (band - bar) / 2;
                foreach (bool down in new[] { false, true })
                {
                    var shown = parts.Where(p => p.Down == down && p.Of(slots[n].T) > 0).ToList(); double done = 0, way = down ? 1 : -1;
                    for (int k = 0; k < shown.Count; k++)
                    {
                        // from the zero line outwards, with only the far end rounded
                        double v = shown[k].Of(slots[n].T), from = y(-way * done), to = y(-way * (done + v)); done += v; if (k > 0) from += way * 2; else if (split) from += down ? 2 : -1;
                        double tall = Math.Max(1, (to - from) * way), r = k == shown.Count - 1 ? Math.Min(4, Math.Min(tall, bar / 2)) : 0, a = from + way * tall; var turn = down ? SweepDirection.Counterclockwise : SweepDirection.Clockwise;
                        var g = new StreamGeometry(); using (var c = g.Open())
                        {
                            c.BeginFigure(new Point(x, from), true, true); c.LineTo(new Point(x, a - way * r), false, false);
                            if (r > 0) c.ArcTo(new Point(x + r, a), new Size(r, r), 0, false, turn, false, false);
                            c.LineTo(new Point(x + bar - r, a), false, false); if (r > 0) c.ArcTo(new Point(x + bar, a - way * r), new Size(r, r), 0, false, turn, false, false); c.LineTo(new Point(x + bar, from), false, false);
                        }
                        d.DrawGeometry(shown[k].Color, null, g);
                    }
                }
                var t = Report.Words(slots[n].Short, 12, this); double l = Left + band * (n + 0.5) - t.Width / 2;
                if (l >= lastEnd + 12 && l + t.Width <= w + 2) { d.DrawText(t, new Point(l, h + 6)); lastEnd = l + t.Width; }
            }
        }
    }

    class Report : StackPanel
    {
        readonly Store store; readonly StackPanel body = new StackPanel(); readonly WrapPanel pick = new WrapPanel { Margin = new Thickness(6, 0, 6, 8) }; public Period Now = Period.All;
        public Report(Store store) { this.store = store; Children.Add(pick); Children.Add(body); Show(Period.All); }

        public static FormattedText Words(string s, double size, FrameworkElement on)
        {
            return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface((FontFamily)on.GetValue(TextBlock.FontFamilyProperty), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, Look.Soft, VisualTreeHelper.GetDpi(on).PixelsPerDip);
        }
        public static ToolTip Tip(UIElement on)
        {
            var t = new ToolTip { PlacementTarget = on, Placement = System.Windows.Controls.Primitives.PlacementMode.Relative, Background = Look.Strong, BorderThickness = new Thickness(0), Padding = new Thickness(12, 8, 12, 8), IsHitTestVisible = false };
            ((FrameworkElement)on).Unloaded += (s, e) => t.IsOpen = false; return t;
        }

        public void Show(Period p)
        {
            Now = p; pick.Children.Clear();
            foreach (var c in new[] { Tuple.Create(Period.Week, "7 days"), Tuple.Create(Period.Month, "30 days"), Tuple.Create(Period.Year, "12 months"), Tuple.Create(Period.All, "All time") })
            {
                var o = c; bool on = o.Item1 == p; pick.Children.Add(Look.Gap(Look.Btn(Look.T(o.Item2, 14, on ? Look.OnStrong : Look.Text, true), on ? Look.Strong : Look.Panel, () => Show(o.Item1), 18, new Thickness(16, 7, 16, 7)), 0, 0, 8));
            }
            var events = store.Events(); var s = new Sums(events, p, DateTime.Today); var a = s.All; int waitN, streak = store.Streak(); long waitB; store.Waiting(out waitN, out waitB); body.Children.Clear();
            var g = Cells(20, 170, 130);
            Number(g, 0, 0, 10, Look.Green, "Space cleared", Say.Bytes(a.ClearedBytes), Say.Files(a.Cleared) + " sent to the Windows Recycle Bin" + (a.Shrunk > 0 ? " and " + Say.Count(a.Shrunk, "video", "videos") + " made smaller" : "") + ". The space is free once you empty that too.", 46);
            Number(g, 0, 10, 10, Look.Pink, "Waiting in the Bin now", Say.Bytes(waitB), Say.Files(waitN) + " in all your folders. Empty the Bin to clear them.", 46);
            Number(g, 1, 0, 4, Look.Pink, "Binned", a.Binned.ToString("N0"), Say.Bytes(a.BinnedBytes), 30); Number(g, 1, 4, 4, Look.Green, "Kept", a.Kept.ToString("N0"), "", 30);
            Number(g, 1, 12, 4, Look.Yellow, "Moved", a.Filed.ToString("N0"), "", 30); Number(g, 1, 8, 4, Look.Lilac, "Saved for later", a.Later.ToString("N0"), "", 30); Number(g, 1, 16, 4, Look.Blue, "Days in a row", streak.ToString("N0"), streak == 0 ? "Swipe one to start" : "", 30);
            body.Children.Add(g);
            if (a.Swipes == 0 && a.ClearedBytes == 0) { body.Children.Add(Box("Nothing to show yet", "Swipe a few files, or choose a longer time.", null)); return; }

            Part bin = new Part { Name = "Binned", Color = Look.MarkBin, Of = t => t.Binned, Down = true }, moved = new Part { Name = "Moved", Color = Look.MarkMove, Of = t => t.Filed }, later = new Part { Name = "Saved for later", Color = Look.MarkLater, Of = t => t.Later }, keep = new Part { Name = "Kept", Color = Look.MarkKeep, Of = t => t.Kept };
            var three = new[] { bin, moved, later, keep }; var swiped = new[] { bin, keep, later, moved }; Func<long, string> n0 = v => v.ToString("N0");
            var legend = new WrapPanel(); foreach (var x in swiped) legend.Children.Add(Look.Gap(Look.Row(new Border { Width = 11, Height = 11, CornerRadius = new CornerRadius(3), Background = x.Color, VerticalAlignment = VerticalAlignment.Center }, Look.Gap(Look.T(x.Name, 13, Look.Soft), 6)), 0, 0, 16, 8));
            body.Children.Add(Box("What you swiped", "Binned goes down from the middle, everything else goes up.", Look.Col(legend, new Columns(s.Slots, swiped, n0, false))));
            body.Children.Add(Box("Space cleared", "Files sent to the Windows Recycle Bin, and what shrinking videos saved.", new Columns(s.Slots, new[] { new Part { Name = "Cleared", Color = Look.MarkOne, Of = t => t.ClearedBytes } }, Say.Bytes, true)));
            var two = Cells(2); body.Children.Add(two);
            two.Children.Add(Look.At(Box("Time of day", "When you swipe.", new Columns(s.Hours, new[] { new Part { Name = "Swiped", Color = Look.MarkOne, Of = t => t.Swipes } }, v => Say.Count((int)v, "swipe", "swipes"), false)), 0, 0));
            var kinds = new StackPanel(); string[] names = { "Photos", "Screenshots", "Videos" }; for (int k = 0; k < 3; k++) kinds.Children.Add(Share(names[k], s.Kinds[k], three));
            two.Children.Add(Look.At(Box("By kind", "The share of each that you binned.", kinds), 0, 1));
            if (s.Folders.Count > 0)
            {
                var more = Cells(2); body.Children.Add(more);
                more.Children.Add(Look.At(Box("Folders you cleared the most from", null, Bars(s.Folders)), 0, 0)); more.Children.Add(Look.At(Box("Biggest files you cleared", null, Bars(s.Biggest)), 0, 1));
            }

            var facts = new List<string[]> {
                new[] { "Share you bin", a.Swipes == 0 ? "–" : (a.Binned / (double)a.Swipes).ToString("0%") }, new[] { "Average binned file", a.Binned == 0 ? "–" : Say.Bytes(a.BinnedBytes / a.Binned) },
                new[] { "Swipes on a day you swipe", s.ActiveDays == 0 ? "–" : (a.Swipes / (double)s.ActiveDays).ToString("N0") }, new[] { "Days you swiped", s.ActiveDays.ToString("N0") },
                new[] { "Busiest day", s.BestCount == 0 ? "–" : s.BestDay.ToString("d MMM yyyy") + ", " + Say.Count(s.BestCount, "swipe", "swipes") }, new[] { "Most days in a row", s.LongestRun.ToString("N0") } };
            var fg = Cells(3); for (int k = 0; k < facts.Count; k++) { if (k % 3 == 0) fg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); fg.Children.Add(Look.At(Look.Gap(Look.Col(Look.T(facts[k][0], 14, Look.Soft), Look.Wrap(Look.T(facts[k][1], 20, Look.Text, true))), 0, 4, 12, 10), k / 3, k % 3)); }
            body.Children.Add(Box("More numbers", null, fg));

            string[] heads = { "", "Swiped", "Binned", "Moved", "Later", "Kept", "Space cleared" }; var lines = new List<string[]> { heads };
            foreach (var x in Enumerable.Reverse(s.Slots).Where(x => x.T.Swipes > 0 || x.T.ClearedBytes > 0).Take(60)) lines.Add(new[] { x.Full, n0(x.T.Swipes), n0(x.T.Binned), n0(x.T.Filed), n0(x.T.Later), n0(x.T.Kept), Say.Bytes(x.T.ClearedBytes) });
            lines.Add(new[] { "Total", n0(a.Swipes), n0(a.Binned), n0(a.Filed), n0(a.Later), n0(a.Kept), Say.Bytes(a.ClearedBytes) });
            var table = Cells(heads.Length); table.ColumnDefinitions[0].Width = new GridLength(1.5, GridUnitType.Star);
            for (int r = 0; r < lines.Count; r++)
            {
                table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (int c = 0; c < heads.Length; c++) { var t = Look.Gap(Look.T(lines[r][c], 14, r == 0 ? Look.Soft : Look.Text, r == lines.Count - 1), 0, 5, 8, 5); if (c > 0) t.HorizontalAlignment = HorizontalAlignment.Right; System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular); table.Children.Add(Look.At(t, r, c)); }
            }
            var save = Look.Btn(Look.T("Save for a spreadsheet (CSV)", 14, Look.Text, true), Look.Back, () => Save(events)); save.HorizontalAlignment = HorizontalAlignment.Left; save.Margin = new Thickness(0, 12, 0, 0);
            body.Children.Add(Box("The numbers", null, Look.Col(table, save)));
        }

        void Save(List<Event> events)
        {
            var d = new Microsoft.Win32.SaveFileDialog { FileName = App.Name + " stats " + DateTime.Today.ToString("yyyy-MM-dd") + ".csv", Filter = "Spreadsheet (*.csv)|*.csv" };
            var w = Window.GetWindow(this) as MainWindow; if (d.ShowDialog(w) != true) return;
            try { File.WriteAllText(d.FileName, Sums.Csv(events), new UTF8Encoding(true)); w.Toast("Saved to " + d.FileName); }
            catch (IOException) { w.Toast("It couldn't be saved. The file may be open in another app."); } catch (UnauthorizedAccessException) { w.Toast("Windows won't let the app save there."); }
        }

        static Grid Cells(int cols, params double[] rows)
        {
            var g = new Grid(); for (int n = 0; n < cols; n++) g.ColumnDefinitions.Add(new ColumnDefinition()); foreach (double h in rows) g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(h) }); return g;
        }
        static Border Box(string title, string sub, UIElement what)
        {
            var c = Look.Col(Look.T(title, 17, Look.Text, true)); if (sub != null) c.Children.Add(Look.Wrap(Look.T(sub, 13, Look.Soft))); if (what != null) { var f = (FrameworkElement)what; f.Margin = new Thickness(0, 12, 0, 0); c.Children.Add(f); }
            return new Border { Background = Look.Panel, CornerRadius = new CornerRadius(24), Padding = new Thickness(22, 16, 22, 16), Margin = new Thickness(6), Child = c };
        }
        static void Number(Grid g, int row, int col, int span, Brush back, string title, string big, string sub, double size)
        {
            var c = Look.Col(Look.T(title, 16, Look.Ink, true), Look.T(big, size, Look.Ink, true)); if (sub != "") c.Children.Add(Look.Wrap(Look.T(sub, 14, Look.InkSoft))); c.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(Look.At(new Border { Background = back, CornerRadius = new CornerRadius(24), Padding = new Thickness(22, 10, 18, 10), Margin = new Thickness(6), Child = c }, row, col, span));
        }

        /// <summary>One bar split into binned, moved, later and kept. The words above it carry the numbers.</summary>
        static UIElement Share(string name, Tally t, Part[] parts)
        {
            var g = new Grid { Height = 14 }; string full = name; int n = 0;
            foreach (var p in parts)
            {
                long v = p.Of(t); if (v == 0) continue; full += "\n" + p.Name + ": " + v.ToString("N0") + " (" + (v / (double)t.Swipes).ToString("0%") + ")";
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(v, GridUnitType.Star), MinWidth = 4 }); g.Children.Add(Look.At(new Border { Background = p.Color, CornerRadius = new CornerRadius(4), Margin = new Thickness(n == 0 ? 0 : 2, 0, 0, 0) }, 0, n++));
            }
            if (n == 0) g.Children.Add(new Border { Background = Look.Hair, CornerRadius = new CornerRadius(4) });
            var top = new DockPanel(); var right = Look.T(t.Swipes == 0 ? "None yet" : (t.Binned / (double)t.Swipes).ToString("0%") + " binned", 14, Look.Soft); DockPanel.SetDock(right, Dock.Right); top.Children.Add(right); top.Children.Add(Look.T(name, 14, Look.Text, true));
            var c = Look.Gap(Look.Col(top, Look.Gap(g, 0, 6)), 0, 4, 0, 18); c.Background = Brushes.Transparent; c.ToolTip = full; ToolTipService.SetInitialShowDelay(c, 0); return c;
        }

        static UIElement Bars(List<KeyValuePair<string, long>> list)
        {
            var all = new StackPanel(); double most = Math.Max(1, list.Max(x => x.Value));
            foreach (var x in list)
            {
                string name = x.Key.Substring(x.Key.LastIndexOf('\\') + 1); if (name == "") name = x.Key;
                var top = new DockPanel(); var right = Look.Gap(Look.T(Say.Bytes(x.Value), 14, Look.Text), 10); DockPanel.SetDock(right, Dock.Right); top.Children.Add(right); top.Children.Add(Look.T(name, 14, Look.Text));
                var g = new Grid { Height = 8, Margin = new Thickness(0, 5, 0, 0) }; double share = x.Value / most; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star), MinWidth = 3 }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
                g.Children.Add(new Border { Background = Look.MarkOne, CornerRadius = new CornerRadius(0, 4, 4, 0) });
                var c = Look.Gap(Look.Col(top, g), 0, 0, 0, 11); c.Background = Brushes.Transparent; c.ToolTip = x.Key + "\n" + Say.Bytes(x.Value); ToolTipService.SetInitialShowDelay(c, 0); all.Children.Add(c);
            }
            return all;
        }
    }
}
