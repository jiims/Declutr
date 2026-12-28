// The trim page: pick where a clip starts and ends, then save it as a new clip or put it in the original's place.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Declutr
{
    /// <summary>A timeline with a handle for the start, one for the end, and a line for what is on screen. All from 0 to 1.</summary>
    class Range : Canvas
    {
        public double From, To = 1, At, Least; public Action<int> Moved; public Action Done; public Func<double, double> Snap = v => v; public int Held { get; private set; }      // 1: the start, 2: the end, 3: the place
        const double Edge = 16; readonly Border back = Bit(Look.Hair, 10, 5), part = Bit(Look.Green, 10, 0), start = Bit(Look.Strong, 34, 5), end = Bit(Look.Strong, 34, 5), line = Bit(Look.MarkOne, 34, 1.5);
        static Border Bit(Brush b, double high, double round) { return new Border { Background = b, Height = high, CornerRadius = new CornerRadius(round), Width = 0 }; }
        public Range()
        {
            Height = 40; Background = Brushes.Transparent; Cursor = Cursors.Hand; foreach (var b in new[] { back, part, line, start, end }) { SetTop(b, (Height - b.Height) / 2); Children.Add(b); }
            start.Width = end.Width = 12; line.Width = 3; SizeChanged += (s, e) => Draw(); System.Windows.Automation.AutomationProperties.SetName(this, "Start and end of the clip");
        }
        double Long { get { return Math.Max(1, ActualWidth - 2 * Edge); } }
        public double X(double v) { return Edge + v * Long; }
        public void Draw() { back.Width = Long; SetLeft(back, Edge); part.Width = Math.Max(0, (To - From) * Long); SetLeft(part, X(From)); SetLeft(start, X(From) - 12); SetLeft(end, X(To)); SetLeft(line, X(At) - 1.5); }
        public void Down(double x) { double a = Math.Abs(x - X(From) + 6), b = Math.Abs(x - X(To) - 6); Held = Math.Min(a, b) > 14 ? 3 : a < b ? 1 : 2; if (Held == 3) Go(x); }
        public void Go(double x)
        {
            if (Held == 0) return; double v = Math.Max(0, Math.Min(1, (x - Edge + (Held == 1 ? 6 : Held == 2 ? -6 : 0)) / Long));
            if (Held == 1) At = From = Snap(Math.Max(0, Math.Min(v, To - Least))); else if (Held == 2) At = To = Math.Min(1, Math.Max(v, From + Least)); else At = v; Draw(); if (Moved != null) Moved(Held);
        }
        public void Up() { if (Held == 0) return; Held = 0; if (Done != null) Done(); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { e.Handled = true; Down(e.GetPosition(this).X); if (!CaptureMouse()) Up(); }
        protected override void OnMouseMove(MouseEventArgs e) { if (Held != 0) Go(e.GetPosition(this).X); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { e.Handled = true; ReleaseMouseCapture(); Up(); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { Up(); }
    }

    static class Trimmer
    {
        /// <summary>Makes the clip beside the original. When it replaces the original, that goes to the Recycle Bin first and the clip gets its name. Returns what went wrong, or nothing.</summary>
        public static string Save(Store store, Item i, double from, double to, double all, bool replace, Action<double> part, Func<bool> stop, out Item made)
        {
            made = null; string dir = Path.GetDirectoryName(i.Path), ext = Path.GetExtension(i.Path), name = Path.GetFileNameWithoutExtension(i.Path) + " (trimmed)", temp = Path.Combine(dir, name + ".declutr-part"), clip = Path.Combine(dir, name + ext); bool mine = false;
            try
            {
                var was = new FileInfo(i.Path); if (!was.Exists) return Recycle.Explain(Fate.Missing); if (was.Length != i.Size || !Store.Same(was.LastWriteTimeUtc, i.Written)) return "It changed since the folder was opened";
                if (replace)
                {
                    var room = Recycle.Room.For(i.Path); if (!room.HasBin) return "There is no Recycle Bin here to keep the original in. You can save a new clip instead";
                    Fate fits = Recycle.Fits(i.Size, room.Used, room.Capacity); if (fits != Fate.Recycled) return (fits == Fate.TooBig ? "The original is too big for the Recycle Bin, so it couldn't be kept safe" : Recycle.Explain(fits)) + ". You can save a new clip instead";
                }
                string root = Path.GetPathRoot(i.Path); if (!root.StartsWith(@"\\") && new DriveInfo(root).AvailableFreeSpace < i.Size * Math.Min(1, (to - from) / all * 1.3) + (100L << 20)) return "There isn't enough free space on this drive for the clip";
                for (int n = 2; File.Exists(clip); n++) clip = Path.Combine(dir, name + " " + n + ext); if (File.Exists(temp)) temp = Path.Combine(dir, name + " " + Guid.NewGuid().ToString("N").Substring(0, 8) + ".declutr-part"); mine = true;
                if (!Cutter.Cut(i.Path, temp, ref from, to, part, stop)) return null;
                if (!Cutter.Good(temp, to - from) || !Shrinker.Opens(temp)) return "The clip didn't come out right, so nothing was changed";
                File.SetCreationTimeUtc(temp, was.CreationTimeUtc); File.SetLastWriteTimeUtc(temp, was.LastWriteTimeUtc); if (stop()) return null;
                File.Move(temp, clip); mine = false; long size = new FileInfo(clip).Length; Status before = i.Status;
                if (replace)
                {
                    Fate f = Fate.Failed; for (int n = 0; n < 8; n++) { f = Recycle.Send(i); if (f != Fate.Failed) break; Thread.Sleep(300); }
                    if (f != Fate.Recycled) { File.Delete(clip); return Recycle.Explain(f) + ". The original is untouched"; }
                    if (before != Status.None) store.Set(i, Status.None); store.Set(new Item { Path = i.Path, Size = Math.Max(0, i.Size - size), Written = i.Written }, Status.Shrunk); i.Status = Status.Gone;
                    try { File.Move(clip, i.Path); clip = i.Path; } catch (IOException) { } catch (UnauthorizedAccessException) { }      // then it keeps its own name
                }
                made = new Item { Path = clip, Size = size, Written = new FileInfo(clip).LastWriteTimeUtc, Taken = i.Taken, Video = true }; if (replace && before != Status.None) store.Set(made, before); return null;
            }
            catch (CantCut e) { return e.Message + ", so it can't be trimmed here"; }
            catch (UnauthorizedAccessException) { return "This folder can't be changed"; }
            catch (Exception e) { return "It didn't work (" + e.Message.Trim().Split('\r', '\n')[0].TrimEnd('.') + "). The original is untouched"; }
            finally { try { if (mine && File.Exists(temp)) File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
    }

    partial class MainWindow
    {
        public Range TrimRange; public Card TrimCard; public Action<bool> TrimSave;      // for the tests
        static string Exact(double s) { return Say.Time(TimeSpan.FromSeconds(Math.Floor(s + 0.05))) + "." + ((int)Math.Floor((s + 0.05) * 10) % 10); }

        /// <summary>Opens the trim page over everything. "then" gets the new clip, if there is one, and whether it took the original's place.</summary>
        public void ShowTrim(Item i, Action<Item, bool> then)
        {
            Card card = null; bool playing = true, on = true, busy = false, stop = false; double all = 0, was = 0; bool past = false, able = false; var range = TrimRange = new Range(); var words = Look.T("", 15, Look.Text, true); words.HorizontalAlignment = HorizontalAlignment.Center; var hint = Look.Wrap(Look.T("", 13, Look.Soft)); hint.TextAlignment = TextAlignment.Center;
            const string keys = "Drag the two ends, or play to a spot and press I for the start and O for the end. The arrow keys move 1 second, with Shift 0.1. The start jumps between the places where this video can be cut without losing quality.";
            var stage = new Grid { Background = Brushes.Transparent }; var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center }; var sound = new Sound(Settings, () => card == null ? null : card.Player);
            Func<Video> film = () => card == null || card.Player == null || card.Player.W == 0 ? null : card.Player; var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
            Action<double> go = s => { var p = film(); if (p == null) return; was = Math.Max(0, Math.Min(all - 0.1, s)); if (range.Held != 0) p.Scrub(TimeSpan.FromSeconds(was)); else p.Position = TimeSpan.FromSeconds(was); };
            Button fresh = null, swap = null, cancel = null;
            Action draw = () => { double a = range.From * all, b = range.To * all; words.Text = all == 0 ? "" : Exact(a) + " to " + Exact(b) + "   ·   " + Exact(b - a) + " long   ·   now at " + Exact(range.At * all); bool some = all > 0 && able && !busy && b - a < all - 0.05; fresh.IsEnabled = swap.IsEnabled = some; range.Draw(); };
            Action<string> open = says =>
            {
                busy = stop = false; if (card != null) { card.Close(); stage.Children.Clear(); } card = TrimCard = new Card(i, Pics, () => on); card.Fit(new Size(stage.ActualWidth, stage.ActualHeight)); stage.Children.Add(card); card.Playing += () => { var p = film(); if (p == null) return; if (all == 0) { all = p.Length.TotalSeconds; range.Least = Math.Min(1, 0.5 / Math.Max(0.5, all)); } else go(range.From * all); draw(); };
                card.Play(Settings, playing); hint.Text = says ?? keys; hint.Foreground = says == null ? Look.Soft : Look.Text; ((TextBlock)cancel.Content).Text = "Cancel (Esc)"; range.IsEnabled = true; draw();
            };
            Action<Item, bool> close = (made, replaced) => { on = false; tick.Stop(); if (card != null) card.Close(); LargeKey = null; TrimRange = null; TrimCard = null; TrimSave = null; CloseAsk(); then(made, replaced); };
            Action mark = null; Action<int> set = which => { double least = range.Least; if (which == 1) { range.From = range.Snap(Math.Max(0, Math.Min(range.At, 1 - least))); if (range.To < range.From + least) range.To = 1; } else { range.To = Math.Min(1, Math.Max(range.At, least)); if (range.From > range.To - least) range.From = 0; } past = false; draw(); };
            TrimSave = replace =>
            {
                if (busy || all == 0 || !able) return; busy = true; double a = range.From * all, b = range.To * all, whole = all, part = 0; card.Close(); range.IsEnabled = false; ((TextBlock)cancel.Content).Text = "Stop (Esc)"; draw(); hint.Foreground = Look.Text; hint.Text = "Saving the clip"; mark = () => hint.Text = stop ? "Stopping" : part > 0.999 ? "Checking the clip" : "Saving the clip, " + part.ToString("0%"); Work(1);
                var t = new Thread(() =>
                {
                    Item made; string wrong = Trimmer.Save(Store, i, a, b, whole, replace, x => part = x, () => stop, out made);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            mark = null; if (made == null) { open(wrong == null ? null : wrong + "."); return; }
                            Scan.Add(made); snap = Scan.Snapshot(); close(made, replace); Toast(replace ? "Trimmed. The original is in the Windows Recycle Bin." : "Saved as " + made.Name + ".");
                        }
                        finally { Work(-1); }
                    }));
                }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start();
            };
            Func<string, Brush, Brush, Action, string, Button> button = (s, back, ink, act, tip) => { var b = Look.Btn(Look.T(s, 14, ink, true), back, act, 20, null, false); b.ToolTip = tip; b.Margin = new Thickness(4, 0, 4, 0); return b; };
            row.Children.Add(button("Start here", Look.Panel, Look.Text, () => { if (!busy) set(1); }, "The clip starts at what you see now (I)")); row.Children.Add(button("End here", Look.Panel, Look.Text, () => { if (!busy) set(2); }, "The clip ends at what you see now (O)"));
            row.Children.Add(fresh = button("Save as a new clip", Look.Green, Look.Ink, () => TrimSave(false), "The original stays as it is")); row.Children.Add(swap = button("Replace the original", Look.Yellow, Look.Ink, () => TrimSave(true), "The original goes to the Windows Recycle Bin, where you can still get it back")); row.Children.Add(cancel = button("Cancel (Esc)", Look.Panel, Look.Text, () => LargeKey(Key.Escape), null));
            range.Done = () => { var p = film(); if (p != null) p.Release(true); }; range.Moved = which => { go(range.At * all); past = which == 3 && range.At > range.To; draw(); };
            tick.Tick += (s, e) =>
            {
                if (mark != null) { mark(); return; } var p = film(); if (p == null || all == 0 || range.Held != 0) return; double now = p.Position.TotalSeconds, a = range.From * all, b = range.To * all;
                if (playing && (!past && now >= b - 0.02 || now + 0.5 < was && now < a)) { past = false; go(a); now = a; } was = now; range.At = Math.Min(1, now / all); draw();      // plays the chosen part over and over
            };
            var title = Look.T("Trim " + i.Name, 18, Look.Text, true); title.HorizontalAlignment = HorizontalAlignment.Center;
            var box = new Grid { Background = Look.Back }; foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) box.RowDefinitions.Add(new RowDefinition { Height = h }); box.Children.Add(Look.Gap(title, 24, 16, 24, 4)); box.Children.Add(Look.At(Look.Gap(stage, 24, 6, 24, 8), 1));
            range.MaxWidth = 1000; sound.HorizontalAlignment = HorizontalAlignment.Center; box.Children.Add(Look.At(Look.Gap(Look.Col(range, Look.Gap(words, 0, 4), Look.Gap(hint, 0, 4, 0, 8), sound, Look.Gap(row, 0, 10)), 40, 0, 40, 20), 2));
            stage.SizeChanged += (s, e) => { if (card != null) card.Fit(e.NewSize); }; box.Unloaded += (s, e) => { on = false; stop = true; tick.Stop(); if (card != null) card.Close(); };
            stage.MouseLeftButtonUp += (s, e) => { if (LargeKey != null) LargeKey(Key.Space); };
            over.Children.Clear(); over.Tag = "large"; page.IsEnabled = false; over.Children.Add(box); over.UpdateLayout();
            LargeKey = k =>
            {
                if (k == Key.Escape) { if (busy) stop = true; else close(null, false); return; } if (busy) return; double step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 0.1 : 1;
                if (k == Key.Space) { playing = !playing; card.Pause(!playing); } else if (k == Key.I) set(1); else if (k == Key.O) set(2);
                else if (k == Key.Left || k == Key.Right) { if (all == 0) return; range.At = Math.Max(0, Math.Min(1, range.At + (k == Key.Left ? -step : step) / all)); go(range.At * all); past = range.At > range.To; draw(); } else if (k == Settings.Keys[Act.Mute]) sound.Toggle();
            };
            open(null); tick.Start();
            ThreadPool.QueueUserWorkItem(o =>
            {
                double[] starts = null; string wrong = null; try { starts = Cutter.Starts(i.Path); } catch (CantCut e) { wrong = e.Message + ", so it can't be trimmed here."; } catch (IOException) { wrong = "Another app is using it, so it can't be trimmed now."; } catch (UnauthorizedAccessException) { wrong = "It can't be read, so it can't be trimmed."; }
                Dispatcher.BeginInvoke(new Action(() => { if (!on) return; able = wrong == null; if (wrong != null) { hint.Text = wrong; hint.Foreground = Look.Text; } else range.Snap = v => all == 0 ? v : Cutter.Snap(starts, v * all) / all; draw(); }));
            });
        }
    }
}
