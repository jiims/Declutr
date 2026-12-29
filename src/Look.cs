// Colours and the few building blocks every page is made of.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Declutr
{
    static class Look
    {
        public static Brush Back, Panel, Text, Soft, Strong, OnStrong, Bar, Hair, MarkBin, MarkMove, MarkLater, MarkKeep, MarkOne;      // Mark: chart colours, checked for colour-blind readers in both looks
        // Tiles stay pastel in the dark too, always with dark text on them.
        public static readonly Brush Ink = B("#17181C"), InkSoft = B("#4A4C55"), White = B("#FFFFFF");
        public static readonly Brush Yellow = B("#FFE08A"), Blue = B("#BFE0F7"), CloseRed = B("#C42B1C"), Lilac = B("#D9CCF8"), Pink = B("#F9C0CD"), Green = B("#B9E8CA"), Peach = B("#FBCFB0");
        static Brush B(string c) { var b = (SolidColorBrush)new BrushConverter().ConvertFrom(c); b.Freeze(); return b; }

        public static bool Dark { get; private set; }
        public static void Use(string theme)
        {
            Dark = theme == "dark" || (theme != "light" && SystemDark());
            shapes.Clear(); Back = B(Dark ? "#1B1C20" : "#FFFFFF"); Panel = B(Dark ? "#2C2D33" : "#F0F0F3"); Text = B(Dark ? "#F5F5F7" : "#17181C");
            Soft = B(Dark ? "#A9ABB5" : "#5C5E68"); Strong = B(Dark ? "#F5F5F7" : "#17181C"); OnStrong = B(Dark ? "#17181C" : "#FFFFFF");
            Bar = B(Dark ? "#3A3B42" : "#FFFFFF"); Hair = B(Dark ? "#43454D" : "#DCDDE3"); MarkBin = B(Dark ? "#E8678A" : "#D6456B"); MarkMove = B(Dark ? "#C98A2B" : "#B8740F"); MarkLater = B(Dark ? "#9A7FE8" : "#7A5BD0"); MarkKeep = B(Dark ? "#3DA876" : "#1F8F5F"); MarkOne = B(Dark ? "#4F97E3" : "#2F7FD1");
        }
        static bool SystemDark()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                return k != null && Convert.ToInt32(k.GetValue("AppsUseLightTheme", 1)) == 0;
        }

        public static TextBlock T(string s, double size, Brush color, bool bold = false, double top = 0)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = color, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                Margin = new Thickness(0, top, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        }
        public static TextBlock Wrap(TextBlock t) { t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; return t; }

        /// <summary>A rounded button that holds anything. Takes the keyboard except where the arrow keys swipe.</summary>
        public static Button Btn(object content, Brush back, Action click, double radius = 20, Thickness? pad = null, bool focus = true, string says = null)
        {
            var b = new Button { Content = content, Background = back, Cursor = Cursors.Hand, Focusable = focus, Padding = pad ?? new Thickness(20, 11, 20, 11),
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, FocusVisualStyle = null };
            ControlTemplate t; if (!shapes.TryGetValue(radius, out t)) shapes[radius] = t = Shape(radius);
            b.Template = t;
            if (says != null) { System.Windows.Automation.AutomationProperties.SetName(b, says); b.ToolTip = says; }
            b.Click += (s, e) => click();
            return b;
        }
        static readonly System.Collections.Generic.Dictionary<double, ControlTemplate> shapes = new System.Collections.Generic.Dictionary<double, ControlTemplate>();      // one for all buttons with these corners: making them is slow
        static ControlTemplate Shape(double radius)
        {
            var border = new FrameworkElementFactory(typeof(Border), "b");
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(2.5)); border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            var inner = new FrameworkElementFactory(typeof(ContentPresenter));
            inner.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            inner.SetValue(FrameworkElement.VerticalAlignmentProperty, new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            border.AppendChild(inner);
            var t = new ControlTemplate(typeof(Button)) { VisualTree = border };
            t.Triggers.Add(When(UIElement.IsMouseOverProperty, true, UIElement.OpacityProperty, 0.86));
            t.Triggers.Add(When(System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, true, UIElement.OpacityProperty, 0.7));
            t.Triggers.Add(When(UIElement.IsKeyboardFocusedProperty, true, Border.BorderBrushProperty, Text));
            t.Triggers.Add(When(UIElement.IsEnabledProperty, false, UIElement.OpacityProperty, 0.4));
            return t;
        }
        static Trigger When(DependencyProperty p, object v, DependencyProperty set, object to)
        {
            var t = new Trigger { Property = p, Value = v }; t.Setters.Add(new Setter(set, to, "b")); return t;
        }

        public static Button Bold(string s, Action click) { return Btn(T(s, 15, OnStrong, true), Strong, click, 24, new Thickness(26, 12, 26, 12)); }
        public static Button Quiet(string s, Action click) { return Btn(T(s, 14, Text, true), Panel, click); }
        /// <summary>A round button with one drawn icon.</summary>
        public static Button Round(string icon, string says, Action click, bool focus = true)
        {
            var b = Btn(Icon(icon, 18, Text), Panel, click, 24, new Thickness(0), focus, says); b.Width = b.Height = 47; return b;
        }

        public const string IBack = "M14,4 L6,12 L14,20", IGear = "M4,7 H13 M19,7 H20 M4,17 H5 M11,17 H20 M16,4 A3,3 0 1 1 15.99,4 M8,14 A3,3 0 1 1 7.99,14",
            IBin = "M4,7 H20 M9,7 V4 H15 V7 M6,7 L7,20 H17 L18,7 M10,11 V16 M14,11 V16", ICheck = "M5,13 L10,18 L20,6", ISave = "M7,4 H17 V20 L12,16 L7,20 Z",
            IUndo = "M8,5 L4,9 L8,13 M4,9 H14 A5,5 0 0 1 14,19 H9", IFolder = "M3,6 H9 L11,8 H21 V19 H3 Z", IMove = "M3,6 H9 L11,8 H21 V19 H3 Z M9,13.5 H15 M12.5,11 L15,13.5 L12.5,16", IPlay = "M8,5 L19,12 L8,19 Z", IPicture = "M3,4 H21 V20 H3 Z M3,16 L9,10 L15,16 L18,13 L21,16";
        public static System.Windows.Shapes.Path Icon(string data, double size, Brush color)
        {
            return new System.Windows.Shapes.Path { Data = Geometry.Parse(data), Stroke = color, StrokeThickness = size / 9, Width = size, Height = size, Stretch = Stretch.Uniform,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        }

        /// <summary>Host Grotesk travels inside the app. Windows can only load a font from a file, so it is put in the data folder first.</summary>
        public static FontFamily Letters(string dataDir)
        {
            try
            {
                string dir = System.IO.Path.Combine(dataDir, "fonts") + "\\"; System.IO.Directory.CreateDirectory(dir);
                foreach (string name in new[] { "HostGrotesk-Medium.ttf", "HostGrotesk-Bold.ttf", "OFL.txt" })
                    using (var from = typeof(Look).Assembly.GetManifestResourceStream(name))
                    {
                        var f = new System.IO.FileInfo(dir + name); if (f.Exists && f.Length == from.Length) continue;
                        using (var to = f.Create()) from.CopyTo(to);
                    }
                return new FontFamily(new Uri(dir), "./#Host Grotesk, Segoe UI");
            }
            catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { }
            return new FontFamily("Segoe UI");
        }

        public static Style ThinScroll()
        {
            return (Style)System.Windows.Markup.XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
              <Setter Property='Width' Value='12'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Grid Background='Transparent'>
                <Track x:Name='PART_Track' IsDirectionReversed='True'>
                  <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>
                  <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>
                  <Track.Thumb><Thumb MinHeight='40'><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='4' Margin='2,0' Background='#8A8C96'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                </Track></Grid></ControlTemplate></Setter.Value></Setter></Style>");
        }

        public static StackPanel Row(params UIElement[] c) { var p = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var x in c) p.Children.Add(x); return p; }
        public static StackPanel Col(params UIElement[] c) { var p = new StackPanel(); foreach (var x in c) p.Children.Add(x); return p; }
        public static T At<T>(T e, int row, int col = 0, int cols = 1) where T : UIElement { Grid.SetRow(e, row); Grid.SetColumn(e, col); Grid.SetColumnSpan(e, cols); return e; }
        public static T Gap<T>(T e, double l, double t = 0, double r = 0, double b = 0) where T : FrameworkElement { e.Margin = new Thickness(l, t, r, b); return e; }
    }
}
