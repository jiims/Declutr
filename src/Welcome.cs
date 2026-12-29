// The three steps that a new user sees: a folder, the keys, and what happens to a file that is binned.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Declutr
{
    partial class MainWindow
    {
        public void Intro(int step)
        {
            trail.Clear(); here = null; intro = step; if (step > 1 && !Settings.Welcomed) { Settings.Welcomed = true; Settings.Save(); } bool all = step > 1 || !Settings.Welcomed || Scan.Root != "";
            Action<Key> key = null; var body = step == 1 ? Welcome() : step == 2 ? new Viewbox { Child = Practice(out key), StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(0, 0, 0, 14) } : Safe(); var g = new Grid { Margin = new Thickness(28) }; g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); body.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(body);
            if (all)      // someone who only lost their folder doesn't need the steps
            {
                var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Step " + step + " of 3" }; System.Windows.Automation.AutomationProperties.SetName(dots, "Step " + step + " of 3");
                for (int n = 1; n <= 3; n++) dots.Children.Add(new Border { Width = n == step ? 28 : 10, Height = 10, CornerRadius = new CornerRadius(5), Background = n == step ? Look.Strong : Look.Hair, Margin = new Thickness(4, 0, 4, 0) });
                Action next = () => { if (step < 3) Intro(step + 1); else Home(); }; var foot = new Grid { MaxWidth = 900, Height = 48 }; foot.Children.Add(dots);
                if (step > 1) { var back = Look.Btn(Look.T("Back", 15, Look.Text, true), Look.Panel, () => Intro(step - 1), 24, new Thickness(26, 12, 26, 12), false); back.HorizontalAlignment = HorizontalAlignment.Left; foot.Children.Add(back); }
                if (step > 1 || Scan.Root != "") { var go = Look.Btn(Look.T(step == 1 ? "Keep the folder I have" : step == 2 ? "Next" : "Start", 15, Look.OnStrong, true), Look.Strong, next, 24, new Thickness(26, 12, 26, 12), false); go.HorizontalAlignment = HorizontalAlignment.Right; foot.Children.Add(go); }
                g.Children.Add(Look.At(foot, 1)); var was = key; key = k => { if (k == Key.Enter && step > 1) next(); else if (was != null) was(k); };
            }
            Turn(g, null); here = null; if (step > 1) introKey = key;
        }

        // ----- step 2 -----
        static Brush Scene(int n)      // three little landscapes to practise on
        {
            var sky = new[] { "#BFE0F7", "#FBCFB0", "#3A3F6B" }[n % 3]; var hill = new[] { "#8CCB9B", "#C98A6B", "#23284A" }[n % 3]; var near = new[] { "#5DA873", "#8F5B4A", "#171B36" }[n % 3]; var sun = new[] { "#FFE08A", "#FFF3D6", "#F5F0D8" }[n % 3]; var c = new BrushConverter(); var d = new DrawingGroup();
            d.Children.Add(new GeometryDrawing((Brush)c.ConvertFrom(sky), null, new RectangleGeometry(new Rect(0, 0, 400, 260)))); d.Children.Add(new GeometryDrawing((Brush)c.ConvertFrom(sun), null, new EllipseGeometry(new Point(n % 3 == 1 ? 200 : 300, n % 3 == 1 ? 150 : 70), 34, 34)));
            d.Children.Add(new GeometryDrawing((Brush)c.ConvertFrom(hill), null, Geometry.Parse("M0,180 C70,110 130,120 200,170 C270,120 330,130 400,175 L400,260 L0,260 Z"))); d.Children.Add(new GeometryDrawing((Brush)c.ConvertFrom(near), null, Geometry.Parse("M0,215 C110,170 220,230 400,205 L400,260 L0,260 Z"))); return new DrawingBrush(d);
        }

        FrameworkElement Practice(out Action<Key> press)
        {
            int n = 0; var past = new Stack<Act>(); var says = Look.T("These pictures are only for practice.", 16, Look.Soft); var stage = new Grid { Width = 400, Height = 260, Margin = new Thickness(0, 26, 0, 18) }; Border now = null; var caps = new Dictionary<Act, Border>();
            Func<Border> card = () => { var b = new Border { Background = Scene(n), CornerRadius = new CornerRadius(22), RenderTransformOrigin = new Point(0.5, 0.9) }; b.RenderTransform = new TransformGroup { Children = { new RotateTransform(), new TranslateTransform() } }; return b; };
            Action<Border, double, double, bool> glide = (b, x, y, leave) =>
            {
                var t = (TransformGroup)b.RenderTransform; var d = new Duration(TimeSpan.FromMilliseconds(260)); Func<double, DoubleAnimation> a = v => leave ? new DoubleAnimation(v, d) : new DoubleAnimation(v, 0, d); var fade = leave ? new DoubleAnimation(0, d) : new DoubleAnimation(0, 1, d); if (leave) fade.Completed += (s, e) => stage.Children.Remove(b);
                t.Children[0].BeginAnimation(RotateTransform.AngleProperty, a(x / 30)); t.Children[1].BeginAnimation(TranslateTransform.XProperty, a(x)); t.Children[1].BeginAnimation(TranslateTransform.YProperty, a(y)); b.BeginAnimation(OpacityProperty, fade);
            };
            Func<Act, Point> way = a => a == Act.Later ? new Point(0, -220) : new Point((a == Act.Bin) != Settings.Mirrored ? -360 : 360, 30);
            Action<Act> act = a =>
            {
                if (a == Act.Undo)
                {
                    if (past.Count == 0) { says.Text = "Nothing to undo yet. Try one of the others first."; return; } var w = way(past.Pop()); n--; stage.Children.Remove(now); stage.Children.Add(now = card()); glide(now, w.X, w.Y, false); says.Text = "And it's back.";
                }
                else { var gone = now; var w = way(a); past.Push(a); n++; stage.Children.Insert(0, now = card()); glide(gone, w.X, w.Y, true); says.Text = a == Act.Bin ? "That one goes in the Bin. Nothing is erased yet." : a == Act.Keep ? "Kept. It stays where it is." : "Saved for later. You can come back to it any time."; }
                foreach (var c in caps) c.Value.BorderBrush = c.Key == a ? Look.Text : Brushes.Transparent;
            };
            stage.Children.Add(now = card()); var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 0) };
            var order = Settings.Mirrored ? new[] { Act.Undo, Act.Keep, Act.Later, Act.Bin } : new[] { Act.Undo, Act.Bin, Act.Later, Act.Keep };
            foreach (var a0 in order)
            {
                var a = a0; var cap = Look.T(KeyName(Settings.Keys[a]), 26, Look.Ink, true); cap.HorizontalAlignment = HorizontalAlignment.Center; var word = Look.T(a == Act.Bin ? "Bin" : a == Act.Keep ? "Keep" : a == Act.Later ? "Later" : "Undo", 16, Look.Ink, true); word.HorizontalAlignment = HorizontalAlignment.Center;
                var ring = new Border { CornerRadius = new CornerRadius(22), BorderThickness = new Thickness(3), BorderBrush = Brushes.Transparent, Margin = new Thickness(5, 0, 5, 0), Child = Look.Btn(Look.Col(cap, word), a == Act.Bin ? Look.Pink : a == Act.Keep ? Look.Green : a == Act.Later ? Look.Lilac : Look.Yellow, () => act(a), 19, new Thickness(12, 8, 12, 10), false, word.Text) }; ((Button)ring.Child).Width = 130; caps[a] = ring; row.Children.Add(ring);
            }
            press = k => { foreach (var x in Settings.Keys) if (x.Value == k && caps.ContainsKey(x.Key)) act(x.Key); };
            var c0 = Look.Col(Look.T("Four keys do everything", 36, Look.Text, true), Look.T("Try them now, on your keyboard or by clicking.", 18, Look.Soft, false, 6), stage, says, row, Look.T("You can also drag a photo to either side, and change the keys in the settings.", 14, Look.Soft, false, 16)); foreach (FrameworkElement e in c0.Children) e.HorizontalAlignment = HorizontalAlignment.Center; return c0;
        }

        // ----- step 3 -----
        FrameworkElement Safe()
        {
            var g = new Grid { MaxWidth = 900, Margin = new Thickness(0, 30, 0, 0) }; string bin = KeyName(Settings.Keys[Act.Bin]);
            var parts = new[] { new { I = Look.IBin, C = Look.Pink, T = "In the Bin, not erased", S = "A file you bin (" + bin + ") only goes on a list. It stays in its folder until you say so." }, new { I = Look.IUndo, C = Look.Green, T = "Take back anything", S = "Look through the Bin whenever you like and take back what you want to keep." }, new { I = Look.IFolder, C = Look.Blue, T = "Then the Recycle Bin", S = "When you empty the Bin, the files go to the Windows Recycle Bin. You can still restore them there." } };
            for (int n = 0; n < 3; n++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition()); var i = Look.Icon(parts[n].I, 34, Look.Ink); i.HorizontalAlignment = HorizontalAlignment.Left;
                g.Children.Add(Look.At(new Border { Background = parts[n].C, CornerRadius = new CornerRadius(26), Padding = new Thickness(24, 24, 20, 26), Margin = new Thickness(6), MinHeight = 230, Child = Look.Col(i, Look.Wrap(Look.T(parts[n].T, 20, Look.Ink, true, 18)), Look.Wrap(Look.T(parts[n].S, 15, Look.InkSoft, false, 8))) }, 0, n));
            }
            var t = Look.T("Nothing is erased for good", 36, Look.Text, true); var s = Look.T("The space is free once you empty the Windows Recycle Bin yourself.", 18, Look.Soft, false, 6); t.HorizontalAlignment = s.HorizontalAlignment = HorizontalAlignment.Center; return Look.Col(t, s, g);
        }
    }
}
