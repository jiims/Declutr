// PowerPoint slides as pictures: backgrounds, shapes, pictures, text and tables. Charts are a box with their title, and effects are left out.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Xml.Linq;
using Path = System.Windows.Shapes.Path;

namespace Declutr
{
    class Slides : Paper
    {
        const double Emu = 9525;      // to a pixel
        readonly string path; public Slides(string path) { this.path = path; }
        Pack pack; Theme theme; XElement slide, layout, master, defaults, tables; string slidePart, layoutPart, masterPart;

        public override BitmapSource Page(int n, int size)
        {
            using (pack = new Pack(path))
            {
                var pres = pack.Xml(pack.Main); if (pres == null) throw new InvalidDataException(); var ids = pres.C("sldIdLst").All("sldId").Select(s => pack.To(pack.Main, s.Link("id"))).Where(s => s != null).ToList(); if (ids.Count == 0) throw new NoPage("This presentation has no slides."); Count = ids.Count; if (n >= Count) throw new InvalidDataException();
                double w = (pres.C("sldSz").N("cx") ?? 9144000) / Emu, h = (pres.C("sldSz").N("cy") ?? 6858000) / Emu; if (w < 10 || h < 10 || w > 20000 || h > 20000) throw new InvalidDataException(); defaults = pres.C("defaultTextStyle");
                slidePart = ids[n]; slide = pack.Xml(slidePart); if (slide == null) throw new InvalidDataException(); layoutPart = pack.First(slidePart, "slideLayout"); layout = pack.Xml(layoutPart); masterPart = layoutPart == null ? null : pack.First(layoutPart, "slideMaster"); master = pack.Xml(masterPart);
                theme = new Theme(pack.Xml(masterPart == null ? pack.First(pack.Main, "theme") : pack.First(masterPart, "theme"))); theme.Remap(master.C("clrMap")); theme.Remap(layout.C("clrMapOvr", "overrideClrMapping")); theme.Remap(slide.C("clrMapOvr", "overrideClrMapping")); tables = pack.Xml(pack.First(pack.Main, "tableStyles"));

                var page = new Canvas { Width = w, Height = h, ClipToBounds = true }; page.Background = Behind(slide, slidePart) ?? Behind(layout, layoutPart) ?? Behind(master, masterPart) ?? Brushes.White;
                bool own = slide.On("showMasterSp") != false; if (own && layout.On("showMasterSp") != false) Tree(page, master.C("cSld", "spTree"), masterPart, 0); if (own) Tree(page, layout.C("cSld", "spTree"), layoutPart, 0); Tree(page, slide.C("cSld", "spTree"), slidePart, 2);
                page.Measure(new Size(w, h)); page.Arrange(new Rect(0, 0, w, h)); page.UpdateLayout(); return Shoot(page, w, h, size);
            }
        }

        // ----- fills -----
        Brush Behind(XElement s, string part)
        {
            var bg = s.C("cSld", "bg"); if (bg == null) return null; var f = Fill(bg.C("bgPr"), part, null); if (f != null) return f; var r = bg.C("bgRef"); if (r == null) return null; var c = theme.Of(r.Elements().FirstOrDefault(), null); return c == null ? null : new SolidColorBrush(c.Value);
        }
        /// <summary>The fill of a shape: null when it says nothing, and see-through when it says "none".</summary>
        Brush Fill(XElement e, string part, Brush group)
        {
            if (e != null) foreach (var f in e.Elements()) switch (f.Name.LocalName)
            {
                case "noFill": return Brushes.Transparent; case "grpFill": return group ?? Brushes.Transparent; case "solidFill": var c = theme.Of(f.Elements().FirstOrDefault(), null); return c == null ? null : new SolidColorBrush(c.Value); case "pattFill": var p = theme.Of(f.C("bgClr").Elements().FirstOrDefault(), null); return p == null ? null : new SolidColorBrush(p.Value);
                case "gradFill":
                    var stops = new GradientStopCollection(f.C("gsLst").All("gs").Select(g => new { C = theme.Of(g.Elements().FirstOrDefault(), null), At = (g.N("pos") ?? 0) / 100000 }).Where(g => g.C != null).Select(g => new GradientStop(g.C.Value, g.At))); if (stops.Count == 0) return null; if (f.C("path") != null) return new RadialGradientBrush(stops) { RadiusX = 0.7, RadiusY = 0.7 };
                    return new LinearGradientBrush(stops, (f.C("lin").N("ang") ?? 5400000) / 60000);
                case "blipFill": return Paint(f, part);
            }
            return null;
        }
        ImageBrush Paint(XElement f, string part)
        {
            var b = pack.Picture(pack.To(part, f.C("blip").Link("embed"))); if (b == null) return null; var i = new ImageBrush(b) { Stretch = Stretch.Fill }; var r = f.C("srcRect"); double l = (r.N("l") ?? 0) / 100000, t = (r.N("t") ?? 0) / 100000, w = 1 - l - (r.N("r") ?? 0) / 100000, h = 1 - t - (r.N("b") ?? 0) / 100000; if (r != null && w > 0.001 && h > 0.001) i.Viewbox = new Rect(l, t, w, h);
            var a = f.C("blip", "alphaModFix").N("amt"); if (a != null) i.Opacity = Math.Max(0, Math.Min(1, a.Value / 100000)); RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); return i;
        }

        // ----- shapes -----
        class Place { public double X, Y, SX = 1, SY = 1; public Brush Fill; }
        /// <summary>"ph" 0: leave out the boxes that only say where text goes. 2: the slide's own.</summary>
        void Tree(Canvas to, XElement tree, string part, int ph, Place at = null, int deep = 0)
        {
            if (tree == null || deep > 20) return; at = at ?? new Place();
            foreach (var e in tree.Elements())
            {
                try
                {
                    if (e.Deep("cNvPr").On("hidden") == true && e.Name.LocalName != "grpSp") continue;
                    switch (e.Name.LocalName)
                    {
                        case "sp": case "cxnSp": Shape(to, e, part, ph, at); break; case "pic": Pic(to, e, part, at); break; case "graphicFrame": Frame(to, e, part, at); break;
                        case "AlternateContent": var fall = e.C("Fallback"); Tree(to, fall != null && fall.HasElements ? fall : e.C("Choice"), part, ph, at, deep + 1); break;
                        case "grpSp":
                            var x = e.C("grpSpPr", "xfrm"); var box = Box(x, at); if (box == null) { Tree(to, e, part, ph, at, deep + 1); break; } var c = Room(to, box.Value, x, false); double cw = (x.C("chExt").N("cx") ?? 0) / Emu, ch = (x.C("chExt").N("cy") ?? 0) / Emu;
                            var inner = new Place { SX = cw > 0 ? box.Value.Width / cw : at.SX, SY = ch > 0 ? box.Value.Height / ch : at.SY, Fill = Fill(e.C("grpSpPr"), part, at.Fill) ?? at.Fill }; inner.X = -(x.C("chOff").N("x") ?? 0) / Emu * inner.SX; inner.Y = -(x.C("chOff").N("y") ?? 0) / Emu * inner.SY; Tree(c, e, part, ph, inner, deep + 1); break;
                    }
                }
                catch (FormatException) { } catch (ArgumentException) { } catch (OverflowException) { }      // one odd shape must not hide the slide
            }
        }
        static Rect? Box(XElement x, Place at)
        {
            var o = x.C("off"); var s = x.C("ext"); if (o == null || s == null) return null; double w = (s.N("cx") ?? 0) / Emu * at.SX, h = (s.N("cy") ?? 0) / Emu * at.SY; return new Rect((o.N("x") ?? 0) / Emu * at.SX + at.X, (o.N("y") ?? 0) / Emu * at.SY + at.Y, Math.Max(0, w), Math.Max(0, h));
        }
        static Canvas Room(Canvas to, Rect r, XElement x, bool flips)
        {
            var c = new Canvas { Width = r.Width, Height = r.Height }; Canvas.SetLeft(c, r.X); Canvas.SetTop(c, r.Y); double turn = (x.N("rot") ?? 0) / 60000; if (turn != 0) c.RenderTransform = new RotateTransform(turn, r.Width / 2, r.Height / 2); to.Children.Add(c); return c;
        }

        XElement Holder(XElement tree, XElement ph)
        {
            if (tree == null || ph == null) return null; string type = Kind(ph), idx = ph.A("idx"); var all = tree.All("sp").Select(s => new { S = s, P = s.C("nvSpPr", "nvPr", "ph") }).Where(s => s.P != null).ToList();
            return (all.FirstOrDefault(s => idx != null && s.P.A("idx") == idx) ?? all.FirstOrDefault(s => Kind(s.P) == type) ?? (type == "body" ? null : all.FirstOrDefault(s => Kind(s.P) == "body" && type != "title" && type != "dt" && type != "ftr" && type != "sldNum"))) == null ? null : (all.FirstOrDefault(s => idx != null && s.P.A("idx") == idx) ?? all.FirstOrDefault(s => Kind(s.P) == type) ?? all.First(s => Kind(s.P) == "body")).S;
        }
        static string Kind(XElement ph) { string t = ph.A("type") ?? "body"; return t == "ctrTitle" ? "title" : t == "subTitle" || t == "obj" ? "body" : t; }

        void Shape(Canvas to, XElement e, string part, int phs, Place at)
        {
            var ph = e.C("nvSpPr", "nvPr", "ph"); if (ph != null && phs == 0) return; XElement up = null, top = null; if (ph != null) { up = Holder(layout.C("cSld", "spTree"), ph); top = Holder(master.C("cSld", "spTree"), up.C("nvSpPr", "nvPr", "ph") ?? ph); }
            var chain = new[] { e, up, top }; var pr = e.C("spPr"); var x = chain.Select(s => s.C("spPr", "xfrm")).FirstOrDefault(v => v.C("off") != null); var box = Box(x, at); if (box == null) return; var r = box.Value; bool line = e.Name.LocalName == "cxnSp" || pr.C("prstGeom").A("prst") == "line";
            var room = Room(to, r, x, true); var style = e.C("style"); Brush fill = null, stroke = null; double thick = 0; bool empty = ph != null && !e.C("txBody").All("p").Any(p => p.Descendants().Any(t => t.Name.LocalName == "t" && t.Value != "")); if (empty && Kind(ph) != "pic" && pr.C("blipFill") == null && pr.C("solidFill") == null) return;
            foreach (var s in chain) { if (fill == null) fill = Fill(s.C("spPr"), s == e ? part : s == up ? layoutPart : masterPart, at.Fill); var ln = s.C("spPr", "ln"); if (stroke == null && ln != null) { stroke = Fill(ln, part, null); if (stroke != null) thick = Math.Max(0.5, (ln.N("w") ?? 9525) / Emu); } }
            if (style != null) { if (fill == null && (style.C("fillRef").N("idx") ?? 0) > 0) { var c = theme.Of(style.C("fillRef").Elements().FirstOrDefault(), null); if (c != null) fill = new SolidColorBrush(c.Value); } if (stroke == null && (style.C("lnRef").N("idx") ?? 0) > 0) { var c = theme.Of(style.C("lnRef").Elements().FirstOrDefault(), null); if (c != null) { stroke = new SolidColorBrush(c.Value); thick = Math.Max(0.7, (pr.C("ln").N("w") ?? 9525) / Emu); } } }
            if (fill != null && fill != Brushes.Transparent || stroke != null && stroke != Brushes.Transparent)
            {
                bool closed; var g = Outline(pr ?? up.C("spPr"), r.Width, r.Height, out closed); var p = new Path { Data = g, Fill = closed && !line ? fill : null, Stroke = stroke, StrokeThickness = thick, StrokeLineJoin = PenLineJoin.Round }; string dash = pr.C("ln", "prstDash").A("val"); if (dash != null && dash != "solid") p.StrokeDashArray = new DoubleCollection(dash.Contains("ot") && !dash.Contains("ash") ? new[] { 1.0, 1.5 } : new[] { 4.0, 3 });
                bool fh = x.On("flipH") == true, fv = x.On("flipV") == true; if (fh || fv) p.RenderTransform = new ScaleTransform(fh ? -1 : 1, fv ? -1 : 1, r.Width / 2, r.Height / 2); room.Children.Add(p);
            }
            if (!empty && e.C("txBody") != null) Words(room, r.Width, r.Height, e.C("txBody"), chain, ph == null ? "other" : Kind(ph) == "title" ? "title" : Kind(ph) == "body" ? "body" : "other", style);
        }

        /// <summary>The common shapes. Any other one becomes a plain box of the same size.</summary>
        static Geometry Outline(XElement pr, double w, double h, out bool closed)
        {
            closed = true; var own = pr.C("custGeom"); if (own != null) return Drawn(own, w, h); string k = pr.C("prstGeom").A("prst") ?? "rect"; double m = Math.Min(w, h); var adj = pr.C("prstGeom", "avLst").All("gd").Select(g => { double v; string s = (g.A("fmla") ?? "").Replace("val ", ""); return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v / 100000 : 0; }).ToList(); Func<int, double, double> a = (n, d) => n < adj.Count ? adj[n] : d;
            Func<double[], Geometry> poly = p => { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(p[0], p[1]), true, true); for (int n = 2; n < p.Length; n += 2) c.LineTo(new Point(p[n], p[n + 1]), true, false); } return g; };
            switch (k)
            {
                case "line": case "straightConnector1": closed = false; return new LineGeometry(new Point(0, 0), new Point(w, h));
                case "bentConnector2": case "bentConnector3": case "bentConnector4": case "curvedConnector3": closed = false; double b = w * a(0, 0.5); return Geometry.Parse(string.Format(System.Globalization.CultureInfo.InvariantCulture, "M0,0 L{0},0 L{0},{1} L{2},{1}", b, h, w));
                case "ellipse": return new EllipseGeometry(new Rect(0, 0, w, h)); case "donut": double t = m * a(0, 0.25); return new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(new Rect(0, 0, w, h)), new EllipseGeometry(new Rect(t, t, Math.Max(0, w - 2 * t), Math.Max(0, h - 2 * t))));
                case "roundRect": case "flowChartAlternateProcess": case "wedgeRoundRectCallout": double r = m * Math.Min(0.5, k == "roundRect" ? a(0, 0.16667) : 0.16667); return new RectangleGeometry(new Rect(0, 0, w, h), r, r); case "flowChartTerminator": return new RectangleGeometry(new Rect(0, 0, w, h), m / 2, m / 2);
                case "triangle": case "flowChartExtract": return poly(new[] { w * a(0, 0.5), 0, w, h, 0, h }); case "rtTriangle": return poly(new[] { 0, 0, w, h, 0, h }); case "diamond": case "flowChartDecision": return poly(new[] { w / 2, 0, w, h / 2, w / 2, h, 0, h / 2 });
                case "parallelogram": case "flowChartInputOutput": double s1 = m * a(0, 0.25); return poly(new[] { s1, 0, w, 0, w - s1, h, 0, h }); case "trapezoid": double s2 = m * a(0, 0.25); return poly(new[] { s2, 0, w - s2, 0, w, h, 0, h }); case "hexagon": double s3 = m * a(0, 0.25); return poly(new[] { s3, 0, w - s3, 0, w, h / 2, w - s3, h, s3, h, 0, h / 2 });
                case "octagon": double s4 = m * a(0, 0.29289); return poly(new[] { s4, 0, w - s4, 0, w, s4, w, h - s4, w - s4, h, s4, h, 0, h - s4, 0, s4 }); case "pentagon": return poly(new[] { w / 2, 0, w, h * 0.382, w * 0.809, h, w * 0.191, h, 0, h * 0.382 });
                case "homePlate": double s5 = m * a(0, 0.5); return poly(new[] { 0, 0, w - s5, 0, w, h / 2, w - s5, h, 0, h }); case "chevron": double s6 = m * a(0, 0.5); return poly(new[] { 0, 0, w - s6, 0, w, h / 2, w - s6, h, 0, h, s6, h / 2 });
                case "rightArrow": case "leftArrow": double q = h * (1 - a(0, 0.5)) / 2, hd = m * a(1, 0.5); return k == "rightArrow" ? poly(new[] { 0, q, w - hd, q, w - hd, 0, w, h / 2, w - hd, h, w - hd, h - q, 0, h - q }) : poly(new[] { w, q, hd, q, hd, 0, 0, h / 2, hd, h, hd, h - q, w, h - q });
                case "downArrow": case "upArrow": double q2 = w * (1 - a(0, 0.5)) / 2, h2 = m * a(1, 0.5); return k == "downArrow" ? poly(new[] { q2, 0, q2, h - h2, 0, h - h2, w / 2, h, w, h - h2, w - q2, h - h2, w - q2, 0 }) : poly(new[] { q2, h, q2, h2, 0, h2, w / 2, 0, w, h2, w - q2, h2, w - q2, h });
                case "star5": var p5 = new double[20]; for (int n = 0; n < 10; n++) { double an = Math.PI * (n / 5.0 - 0.5), rr = n % 2 == 0 ? 0.5 : 0.2; p5[n * 2] = w * (0.5 + rr * Math.Cos(an)); p5[n * 2 + 1] = h * (0.5 + rr * Math.Sin(an)); } return poly(p5);
                case "plus": double s7 = m * a(0, 0.25); return poly(new[] { s7, 0, w - s7, 0, w - s7, s7, w, s7, w, h - s7, w - s7, h - s7, w - s7, h, s7, h, s7, h - s7, 0, h - s7, 0, s7, s7, s7 });
                case "leftBracket": case "rightBracket": case "leftBrace": case "rightBrace": case "arc": closed = false; double e0 = k.StartsWith("right") ? 0 : w, e1 = w - e0; return Geometry.Parse(string.Format(System.Globalization.CultureInfo.InvariantCulture, "M{0},0 L{1},0 L{1},{2} L{0},{2}", e0, e1, h));
            }
            return new RectangleGeometry(new Rect(0, 0, w, h));
        }
        static Geometry Drawn(XElement own, double w, double h)
        {
            var all = new PathGeometry { FillRule = FillRule.EvenOdd };
            foreach (var p in own.C("pathLst").All("path"))
            {
                double pw = p.N("w") ?? 0, ph = p.N("h") ?? 0, kx = pw > 0 ? w / pw : 1 / Emu, ky = ph > 0 ? h / ph : 1 / Emu; Func<XElement, Point> pt = q => new Point((q.N("x") ?? 0) * kx, (q.N("y") ?? 0) * ky); PathFigure f = null; Point now = new Point();
                foreach (var s in p.Elements())
                {
                    var q = s.All("pt").Select(pt).ToList();
                    switch (s.Name.LocalName)
                    {
                        case "moveTo": if (q.Count > 0) { f = new PathFigure { StartPoint = now = q[0], IsFilled = p.A("fill") != "none" }; all.Figures.Add(f); } break; case "lnTo": if (f != null && q.Count > 0) f.Segments.Add(new LineSegment(now = q[0], true)); break; case "close": if (f != null) f.IsClosed = true; break;
                        case "cubicBezTo": if (f != null && q.Count > 2) f.Segments.Add(new BezierSegment(q[0], q[1], now = q[2], true)); break; case "quadBezTo": if (f != null && q.Count > 1) f.Segments.Add(new QuadraticBezierSegment(q[0], now = q[1], true)); break;
                        case "arcTo":
                            double rx = (s.N("wR") ?? 0) * kx, ry = (s.N("hR") ?? 0) * ky, st = (s.N("stAng") ?? 0) / 60000 * Math.PI / 180, sw = (s.N("swAng") ?? 0) / 60000 * Math.PI / 180; if (f == null || rx <= 0 || ry <= 0) break; var mid = new Point(now.X - rx * Math.Cos(st), now.Y - ry * Math.Sin(st));
                            foreach (double part in new[] { 0.5, 1.0 }) f.Segments.Add(new ArcSegment(now = new Point(mid.X + rx * Math.Cos(st + sw * part), mid.Y + ry * Math.Sin(st + sw * part)), new Size(rx, ry), 0, false, sw > 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true)); break;
                    }
                }
            }
            return all;
        }

        void Pic(Canvas to, XElement e, string part, Place at)
        {
            var x = e.C("spPr", "xfrm"); if (x == null) { var ph = e.C("nvPicPr", "nvPr", "ph"); x = Holder(layout.C("cSld", "spTree"), ph).C("spPr", "xfrm"); } var box = Box(x, at); if (box == null) return; var room = Room(to, box.Value, x, true); var b = Paint(e.C("blipFill") ?? new XElement("none"), part); bool closed; var g = Outline(e.C("spPr"), box.Value.Width, box.Value.Height, out closed);
            var ln = Fill(e.C("spPr", "ln"), part, null); var p = new Path { Data = g, Fill = (Brush)b ?? Brushes.LightGray, Stroke = ln, StrokeThickness = ln == null ? 0 : (e.C("spPr", "ln").N("w") ?? 9525) / Emu }; if (x.On("flipH") == true || x.On("flipV") == true) p.RenderTransform = new ScaleTransform(x.On("flipH") == true ? -1 : 1, x.On("flipV") == true ? -1 : 1, box.Value.Width / 2, box.Value.Height / 2); room.Children.Add(p);
        }

        // ----- tables, charts and drawings in a frame -----
        void Frame(Canvas to, XElement e, string part, Place at)
        {
            var box = Box(e.C("xfrm"), at); if (box == null) return; var r = box.Value; var data = e.C("graphic", "graphicData"); var tbl = data.C("tbl"); if (tbl != null) { Table(to, tbl, r, part); return; }
            string uri = data.A("uri") ?? ""; if (uri.EndsWith("/diagram"))
            {
                // PowerPoint keeps a drawn copy of its diagrams beside the data.
                string to0 = pack.To(part, data.C("relIds").Link("dm")); string no = to0 == null ? "" : new string(System.IO.Path.GetFileName(to0).Where(char.IsDigit).ToArray()); string d = pack.Rels(part).Values.Where(v => v.Kind == "diagramDrawing" && v.To != null).Select(v => v.To).OrderBy(v => v.EndsWith("drawing" + no + ".xml") ? 0 : 1).FirstOrDefault(); var tree = d == null ? null : pack.Xml(d).C("spTree"); if (tree != null) { Tree(Room(to, r, null, false), tree, d, 2); return; }
            }
            var pic = data.Deep("blip"); if (pic != null) { var b = pack.Picture(pack.To(part, pic.Link("embed"))); if (b != null) { var c0 = Room(to, r, null, false); c0.Children.Add(new Image { Source = b, Width = r.Width, Height = r.Height, Stretch = Stretch.Fill }); return; } }
            string title = uri.EndsWith("/chart") ? "Chart" : uri.EndsWith("/diagram") ? "Diagram" : "Object"; var ch = data.C("chart"); if (ch != null) { var x = pack.Xml(pack.To(part, ch.Link("id"))); var t = x.C("chart", "title"); if (t != null) { string s = string.Concat(t.Descendants().Where(v => v.Name.LocalName == "t").Select(v => v.Value)); if (s != "") title = "Chart: " + s; } }
            var c = Room(to, r, null, false); c.Children.Add(new Border { Width = r.Width, Height = r.Height, Background = new SolidColorBrush(Color.FromArgb(24, 128, 128, 128)), BorderBrush = Brushes.DarkGray, BorderThickness = new Thickness(1), Child = new TextBlock { Text = title, FontSize = Math.Max(12, Math.Min(24, r.Height / 8)), Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(8) } });
        }

        void Table(Canvas to, XElement tbl, Rect r, string part)
        {
            var g = new Grid { Width = r.Width }; Canvas.SetLeft(g, r.X); Canvas.SetTop(g, r.Y); to.Children.Add(g); var cols = tbl.C("tblGrid").All("gridCol").Select(c => Math.Max(1, (c.N("w") ?? 1) / Emu)).ToList(); foreach (double c in cols) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(c, GridUnitType.Star) });
            var pr = tbl.C("tblPr"); string id = pr.C("tableStyleId") == null ? "" : pr.C("tableStyleId").Value; var look = tables.All("tblStyle").FirstOrDefault(s => s.A("styleId") == id); bool none = id == "" || id.StartsWith("{2D5ABB26"), grid = id.StartsWith("{5940675A"); bool head = pr.On("firstRow") == true, band = pr.On("bandRow") == true; int y = 0;
            var accent = theme.Named("accent1", null) ?? Colors.SteelBlue; Func<string, Color?> own = k => { var f = look.C(k, "tcStyle", "fill"); return f == null ? null : theme.Of(f.C("solidFill").C("schemeClr") ?? f.C("solidFill").C("srgbClr"), null); };
            foreach (var tr in tbl.All("tr"))
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = (tr.N("h") ?? 0) / Emu }); int x = 0;
                foreach (var tc in tr.All("tc"))
                {
                    int at = x++; if (tc.On("hMerge") == true || tc.On("vMerge") == true || at >= cols.Count) continue; int span = Math.Max(1, Math.Min(cols.Count - at, (int)(tc.N("gridSpan") ?? 1))), down = Math.Max(1, (int)(tc.N("rowSpan") ?? 1)); var cp = tc.C("tcPr"); bool top = y == 0 && head; var fill = Fill(cp, part, null);
                    if (fill == null && !none && !grid) { Color? k = look == null ? (top ? accent : Theme.Mix(accent, Colors.White, band && (y - (head ? 1 : 0)) % 2 == 0 ? 0.6 : 0.8)) : top ? own("firstRow") : band && (y - (head ? 1 : 0)) % 2 == 0 ? own("band1H") ?? own("wholeTbl") : own("wholeTbl"); if (k != null) fill = new SolidColorBrush(k.Value); }
                    double l = (cp.N("marL") ?? 91440) / Emu, rt = (cp.N("marR") ?? 91440) / Emu, t = (cp.N("marT") ?? 45720) / Emu, b = (cp.N("marB") ?? 45720) / Emu, w = cols.Skip(at).Take(span).Sum() / cols.Sum() * r.Width; var text = Lines(tc.C("txBody") ?? new XElement("none"), new XElement[0], "other", look == null ? (top && !none && !grid ? (Color?)Colors.White : null) : theme.Of((look.C(top ? "firstRow" : "wholeTbl", "tcTxStyle") ?? new XElement("none")).Elements().FirstOrDefault(k => k.Name.LocalName.EndsWith("Clr")), null), 1, Math.Max(5, w - l - rt), true, top && !none && !grid);
                    text.Margin = new Thickness(l, t, rt, b); string an = cp.A("anchor"); text.VerticalAlignment = an == "ctr" ? VerticalAlignment.Center : an == "b" ? VerticalAlignment.Bottom : VerticalAlignment.Top; var cell = new Border { Background = fill, BorderBrush = grid || none ? Brushes.Gray : Brushes.White, BorderThickness = none ? new Thickness(0) : new Thickness(0, 0, 1, 1), Child = text };
                    Grid.SetRow(cell, y); Grid.SetColumn(cell, at); Grid.SetColumnSpan(cell, span); Grid.SetRowSpan(cell, down); g.Children.Add(cell);
                }
                y++;
            }
        }

        // ----- text -----
        void Words(Canvas room, double w, double h, XElement body, XElement[] chain, string kind, XElement style)
        {
            var bp = chain.Select(s => s.C("txBody", "bodyPr")).Where(b => b != null).ToList(); Func<string, double, double> inset = (n, d) => (bp.Select(b => b.N(n)).FirstOrDefault(v => v != null) ?? d) / Emu; string anchor = bp.Select(b => b.A("anchor")).FirstOrDefault(v => v != null) ?? "t", vert = bp.Select(b => b.A("vert")).FirstOrDefault(v => v != null);
            double l = inset("lIns", 91440), t = inset("tIns", 45720), r = inset("rIns", 91440), b0 = inset("bIns", 45720), scale = (body.C("bodyPr", "normAutofit").N("fontScale") ?? 100000) / 100000; bool wrap = bp.Select(b => b.A("wrap")).FirstOrDefault(v => v != null) != "none", side = vert == "vert" || vert == "vert270"; if (side) { double k = w; w = h; h = k; }
            Color? ink = null; if (style != null) ink = theme.Of(style.C("fontRef").C("schemeClr") ?? style.C("fontRef").C("srgbClr"), null); var p = Lines(body, chain, kind, ink, scale <= 0 ? 1 : scale, Math.Max(5, w - l - r), wrap, false); p.Measure(new Size(wrap ? Math.Max(5, w - l - r) : double.PositiveInfinity, double.PositiveInfinity)); double high = p.DesiredSize.Height;
            double y = anchor == "ctr" ? t + (h - t - b0 - high) / 2 : anchor == "b" ? h - b0 - high : t; if (anchor != "t" && y < 0 && high > h) y = anchor == "b" ? h - b0 - high : (h - high) / 2; Canvas.SetLeft(p, wrap ? l : l + (Math.Max(0, w - l - r) - p.DesiredSize.Width) * (p.Tag as string == "ctr" ? 0.5 : p.Tag as string == "r" ? 1 : 0)); Canvas.SetTop(p, y);
            if (!side) { room.Children.Add(p); return; } var turned = new Canvas { Width = w, Height = h }; turned.Children.Add(p); turned.RenderTransform = new TransformGroup { Children = { new TranslateTransform(-w / 2, -h / 2), new RotateTransform(vert == "vert" ? 90 : -90), new TranslateTransform(h / 2, w / 2) } }; room.Children.Add(turned);
        }

        StackPanel Lines(XElement body, XElement[] chain, string kind, Color? ink, double scale, double width, bool wrap, bool bold)
        {
            var all = new StackPanel(); if (wrap) all.Width = width; var counts = new int[9]; var from = new List<XElement> { defaults, kind == "other" ? master.C("txStyles", "otherStyle") : master.C("txStyles", kind + "Style") }; for (int n = chain.Length - 1; n >= 0; n--) from.Add(chain[n].C("txBody", "lstStyle")); from.Add(body.C("lstStyle"));
            double before = 0;
            foreach (var p in body.All("p"))
            {
                var pp = p.C("pPr"); int lv = Math.Max(0, Math.Min(8, (int)(pp.N("lvl") ?? 0))); var looks = from.Where(f => f != null).Select(f => f.C("lvl" + (lv + 1) + "pPr")).Where(f => f != null).ToList(); if (pp != null) looks.Add(pp); looks.Reverse();      // the nearest first
                Func<string, string> first = n => looks.Select(k => k.A(n)).FirstOrDefault(v => v != null); double left = Num(first("marL")) / Emu, hang = Num(first("indent")) / Emu; string side = first("algn") ?? "l"; var runs = looks.Select(k => k.C("defRPr")).Where(k => k != null).ToList(); all.Tag = side;
                double most = 0; var text = new TextBlock { TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextAlignment = side == "ctr" ? TextAlignment.Center : side == "r" ? TextAlignment.Right : side == "just" ? TextAlignment.Justify : TextAlignment.Left }; TextBlock begin = null;
                foreach (var r in p.Elements())
                {
                    string n = r.Name.LocalName; if (n == "br") { text.Inlines.Add(new LineBreak()); continue; } if (n != "r" && n != "fld" && n != "m" && n != "AlternateContent") continue; string s = r.C("t") != null ? r.C("t").Value : string.Concat(r.Descendants().Where(d => d.Name.LocalName == "t").Select(d => d.Value)); if (s == "") continue;
                    var look = new List<XElement>(); if (r.C("rPr") != null) look.Add(r.C("rPr")); look.AddRange(runs); double size; var run = One(s.Replace("\t", "\u2003"), look, ink, scale, bold, out size); most = Math.Max(most, size); text.Inlines.Add(run);
                }
                var one = p.C("endParaRPr"); bool blank = text.Inlines.Count == 0; if (blank) { var look = new List<XElement>(); if (one != null) look.Add(one); look.AddRange(runs); double size; text.Inlines.Add(One("\u00A0", look, ink, scale, false, out size)); most = size; }
                // Bullets and numbers.
                var bu = looks.SelectMany(k => k.Elements()).FirstOrDefault(k => k.Name.LocalName == "buNone" || k.Name.LocalName == "buChar" || k.Name.LocalName == "buAutoNum" || k.Name.LocalName == "buBlip"); string sign = null; if (!blank && bu != null && bu.Name.LocalName != "buNone") { if (bu.Name.LocalName == "buAutoNum") { counts[lv]++; string t = bu.A("type") ?? "arabicPeriod"; sign = Theme.Number(counts[lv] + (int)(bu.N("startAt") ?? 1) - 1, t) + (t.EndsWith("Period") ? "." : t.Contains("Paren") ? ")" : ""); } else sign = Theme.Bullet(bu.A("char"), looks.Select(k => k.C("buFont").A("typeface")).FirstOrDefault(v => v != null)); }
                if (bu == null || bu.Name.LocalName != "buAutoNum") counts[lv] = 0; for (int n = lv + 1; n < 9; n++) counts[n] = 0;
                if (sign != null)
                {
                    var c = looks.Select(k => k.C("buClr")).FirstOrDefault(v => v != null); var paint = c == null ? null : theme.Of(c.Elements().FirstOrDefault(), null); var near = text.Inlines.FirstInline; double size = (near is LineBreak ? most : near.FontSize) * (looks.Select(k => k.C("buSzPct").N("val")).FirstOrDefault(v => v != null) ?? 100000) / 100000;
                    begin = new TextBlock { Text = sign, FontSize = Math.Max(1, size), FontFamily = near.FontFamily, Foreground = paint != null ? new SolidColorBrush(paint.Value) : near is LineBreak ? Brushes.Black : near.Foreground, HorizontalAlignment = HorizontalAlignment.Left }; if (hang >= 0) hang = -size; if (left + hang < 0) left = -hang; begin.Margin = new Thickness(left + hang, 0, 0, 0);
                }
                var ln = looks.Select(k => k.C("lnSpc")).FirstOrDefault(v => v != null); double natural = most * theme.Font(null).LineSpacing; if (ln != null) { double lh = ln.C("spcPct") != null ? natural * (ln.C("spcPct").N("val") ?? 100000) / 100000 : (ln.C("spcPts").N("val") ?? 0) / 100 * 4 / 3; if (lh > 1 && (ln.C("spcPct") == null || Math.Abs(lh / natural - 1) > 0.02)) { text.LineHeight = lh; text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; } }
                Func<string, double> gap = n => { var g = looks.Select(k => k.C(n)).FirstOrDefault(v => v != null); return g == null ? 0 : g.C("spcPct") != null ? most * 1.2 * (g.C("spcPct").N("val") ?? 0) / 100000 : (g.C("spcPts").N("val") ?? 0) / 100 * 4 / 3 * scale; };
                double over = all.Children.Count == 0 ? 0 : gap("spcBef") + before; before = gap("spcAft"); text.Margin = new Thickness(Math.Max(0, sign == null ? left + Math.Min(0, hang) * (left + hang >= 0 && hang < 0 ? 1 : 0) : left), 0, 0, 0); if (wrap) text.MaxWidth = Math.Max(5, width - text.Margin.Left); if (wrap) text.Width = text.MaxWidth;
                var row = new Grid { Margin = new Thickness(0, over, 0, 0) }; row.Children.Add(text); if (begin != null) row.Children.Add(begin); text.HorizontalAlignment = wrap ? HorizontalAlignment.Left : side == "ctr" ? HorizontalAlignment.Center : side == "r" ? HorizontalAlignment.Right : HorizontalAlignment.Left; all.Children.Add(row);
            }
            return all;
        }
        static double Num(string s) { double v; return s != null && double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : 0; }

        Run One(string s, List<XElement> look, Color? ink, double scale, bool bold, out double size)
        {
            Func<string, string> first = n => look.Select(k => k.A(n)).FirstOrDefault(v => v != null); double pt = Num(first("sz")); if (pt <= 0) pt = 1800; pt = Math.Min(pt, 40000); string raise = first("baseline"); size = Math.Max(1, pt / 100 * 4 / 3 * scale); var r = new Run((first("cap") ?? "none") == "all" ? s.ToUpperInvariant() : s) { FontFamily = theme.Font(look.Select(k => k.C("latin").A("typeface")).FirstOrDefault(v => v != null)), FontSize = size };
            if ((first("b") ?? (bold ? "1" : "0")) == "1") r.FontWeight = FontWeights.Bold; if (first("i") == "1") r.FontStyle = FontStyles.Italic; if ((first("u") ?? "none") != "none") r.TextDecorations = TextDecorations.Underline; else if ((first("strike") ?? "noStrike") != "noStrike") r.TextDecorations = TextDecorations.Strikethrough; if (Num(raise) != 0) { r.BaselineAlignment = Num(raise) > 0 ? BaselineAlignment.Superscript : BaselineAlignment.Subscript; r.FontSize = size * 0.65; }
            // The run's own colour, then the shape's, then what the slide's styles say.
            Brush b = look.Count > 0 && look[0].Name.LocalName != "defRPr" ? Fill(look[0], slidePart, null) : null; if (b == null && ink != null) b = new SolidColorBrush(ink.Value); if (b == null) b = look.Select(k => Fill(k, slidePart, null)).FirstOrDefault(v => v != null); r.Foreground = b == null || b == Brushes.Transparent ? new SolidColorBrush(theme.Named("tx1", null) ?? Colors.Black) : b; return r;
        }
    }

    /// <summary>A .ppt file: where the text and pictures are, with plain letters and colours.</summary>
    class OldSlides : Paper
    {
        class Rec { public int Kind, Ver, Tag, At, Len; public int End { get { return At + Len; } } }
        class Put { public Rect Box; public string Text; public int Kind = -1, Picture; }
        readonly string path; public OldSlides(string path) { this.path = path; Plain = false; }
        byte[] d;

        IEnumerable<Rec> In(int at, int end)
        {
            while (at + 8 <= end) { int v = BitConverter.ToUInt16(d, at), len = BitConverter.ToInt32(d, at + 4); if (len < 0 || at + 8L + len > end) yield break; yield return new Rec { Ver = v & 15, Tag = v >> 4, Kind = BitConverter.ToUInt16(d, at + 2), At = at + 8, Len = len }; at += 8 + len; }
        }
        IEnumerable<Rec> In(Rec r) { return In(r.At, r.End); }
        Rec One(Rec r, int kind) { return In(r).FirstOrDefault(x => x.Kind == kind); }
        Rec At(int at) { if (at < 0 || at + 8 > d.Length) return null; return In(at, d.Length).FirstOrDefault(); }
        string Letters(Rec r) { string s = r.Kind == 0x0FA0 ? Encoding.Unicode.GetString(d, r.At, r.Len & ~1) : Encoding.GetEncoding(1252).GetString(d, r.At, r.Len); return s.Replace('\v', '\n').Replace('\r', '\n').TrimEnd('\n'); }

        public override BitmapSource Page(int n, int size)
        {
            var file = new Compound(path); d = file.Stream("PowerPoint Document"); var user = file.Stream("Current User"); if (user.Length < 24) throw new InvalidDataException(); if (BitConverter.ToUInt32(user, 12) == 0xF3D1C4DF) throw HasPassword();
            // Every save adds a list of where things are. The newest one wins.
            var where = new Dictionary<int, int>(); int edit = BitConverter.ToInt32(user, 16), doc = 0, guard = 0;
            while (edit > 0 && guard++ < 1000) { var e = At(edit); if (e == null || e.Kind != 0x0FF5) break; if (doc == 0) doc = BitConverter.ToInt32(d, e.At + 16); var l = At(BitConverter.ToInt32(d, e.At + 12)); if (l != null) for (int k = l.At; k + 4 <= l.End;) { int v = BitConverter.ToInt32(d, k), id = v & 0xFFFFF, c = (int)((uint)v >> 20); k += 4; for (int m = 0; m < c && k + 4 <= l.End; m++, k += 4) if (!where.ContainsKey(id + m)) where[id + m] = BitConverter.ToInt32(d, k); } int before = BitConverter.ToInt32(d, e.At + 8); if (before >= edit) break; edit = before; }
            int spot; if (!where.TryGetValue(doc, out spot)) throw new InvalidDataException(); var main = At(spot); if (main == null || main.Kind != 0x03E8) throw new InvalidDataException(); var atom = One(main, 0x03E9); double w = BitConverter.ToInt32(d, atom.At) / 6.0, h = BitConverter.ToInt32(d, atom.At + 4) / 6.0; if (w < 10 || h < 10 || w > 20000 || h > 20000) throw new InvalidDataException();      // 576 to an inch
            var list = In(main).FirstOrDefault(r => r.Kind == 0x0FF0 && r.Tag == 0); var slides = new List<int>(); var outline = new List<List<Rec[]>>(); Rec head = null;
            if (list != null) foreach (var r in In(list)) { if (r.Kind == 0x03F3) { slides.Add(BitConverter.ToInt32(d, r.At)); outline.Add(new List<Rec[]>()); head = null; } else if (outline.Count == 0) continue; else if (r.Kind == 0x0F9F) { head = r; outline[outline.Count - 1].Add(new Rec[] { r, null }); } else if ((r.Kind == 0x0FA0 || r.Kind == 0x0FA8) && head != null) outline[outline.Count - 1][outline[outline.Count - 1].Count - 1][1] = r; }
            Count = slides.Count; if (Count == 0) throw new NoPage("This presentation has no slides."); if (n >= Count) throw new InvalidDataException(); if (!where.TryGetValue(slides[n], out spot)) throw new InvalidDataException(); var slide = At(spot); var puts = new List<Put>(); if (slide != null) { var draw = One(slide, 0x040C); if (draw != null) foreach (var x in In(draw)) if (x.Kind == 0xF002) foreach (var g in In(x)) if (g.Kind == 0xF003) Group(g, puts, outline[n], null, 0); }

            var page = new Canvas { Width = w, Height = h, ClipToBounds = true }; byte[] pictures = null; List<int> offsets = null;
            foreach (var p in puts)
            {
                if (p.Picture > 0)
                {
                    if (pictures == null) { pictures = file.Stream("Pictures"); offsets = Offsets(main); } var b = p.Picture <= offsets.Count ? Blip(pictures, offsets[p.Picture - 1]) : null; if (b == null) continue;
                    var i = new Image { Source = b, Width = p.Box.Width, Height = p.Box.Height, Stretch = Stretch.Fill }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); Canvas.SetLeft(i, p.Box.X); Canvas.SetTop(i, p.Box.Y); page.Children.Add(i);
                }
                if (string.IsNullOrEmpty(p.Text) || p.Text == "*") continue; bool title = p.Kind == 0 || p.Kind == 6, bullets = p.Kind == 1 || p.Kind == 7 || p.Kind == 8; double fs = title ? 44 * 4 / 3.0 : bullets ? 28 * 4 / 3.0 : 18 * 4 / 3.0; string s = bullets && p.Text.Contains("\n") ? string.Join("\n", p.Text.Split('\n').Select(t => t.Trim() == "" ? "" : "•  " + t)) : p.Text;
                var tb = new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Calibri, Segoe UI"), Foreground = Brushes.Black, Width = Math.Max(20, p.Box.Width - 14), TextAlignment = title || p.Kind == 5 ? TextAlignment.Center : TextAlignment.Left };
                do { tb.FontSize = fs; tb.Measure(new Size(tb.Width, double.PositiveInfinity)); fs *= 0.9; } while (tb.DesiredSize.Height > Math.Max(p.Box.Height, 20) && fs > 9); Canvas.SetLeft(tb, p.Box.X + 7); Canvas.SetTop(tb, p.Box.Y + (title ? Math.Max(0, (p.Box.Height - tb.DesiredSize.Height) / 2) : 4)); page.Children.Add(tb);
            }
            page.Measure(new Size(w, h)); page.Arrange(new Rect(0, 0, w, h)); page.UpdateLayout(); d = null; return Shoot(page, w, h, size);
        }

        void Group(Rec g, List<Put> to, List<Rec[]> outline, Func<Rect, Rect> up, int deep)
        {
            if (deep > 20) return; Func<Rect, Rect> map = up; bool first = true;
            foreach (var r in In(g))
            {
                if (r.Kind == 0xF003) { Group(r, to, outline, map, deep + 1); continue; } if (r.Kind != 0xF004) continue; var box = Where(r, up); var own = One(r, 0xF009); if (first && own != null) { first = false; if (box != null && deep > 0) { var a = Four(own.At); var b = box.Value; if (a.Width > 0 && a.Height > 0) map = c => new Rect(b.X + (c.X - a.X) * b.Width / a.Width, b.Y + (c.Y - a.Y) * b.Height / a.Height, c.Width * b.Width / a.Width, c.Height * b.Height / a.Height); } continue; } first = false;
                if (box == null) continue; var p = new Put { Box = box.Value }; var opt = One(r, 0xF00B); if (opt != null) for (int k = 0; k < opt.Tag && opt.At + k * 6 + 6 <= opt.End; k++) if ((BitConverter.ToUInt16(d, opt.At + k * 6) & 0x3FFF) == 0x0104) p.Picture = BitConverter.ToInt32(d, opt.At + k * 6 + 2);
                var text = One(r, 0xF00D); if (text != null) foreach (var t in In(text)) { if (t.Kind == 0x0F9F) p.Kind = BitConverter.ToInt32(d, t.At); else if (t.Kind == 0x0FA0 || t.Kind == 0x0FA8) p.Text = Letters(t); else if (t.Kind == 0x0F9E) { int k = BitConverter.ToInt32(d, t.At); if (k >= 0 && k < outline.Count) { p.Kind = BitConverter.ToInt32(d, outline[k][0].At); if (outline[k][1] != null) p.Text = Letters(outline[k][1]); } } } to.Add(p);
            }
        }
        static Rect Make(double l, double t, double r, double b) { return new Rect(Math.Min(l, r), Math.Min(t, b), Math.Abs(r - l), Math.Abs(b - t)); }
        Rect Four(int at) { return Make(BitConverter.ToInt32(d, at) / 6.0, BitConverter.ToInt32(d, at + 4) / 6.0, BitConverter.ToInt32(d, at + 8) / 6.0, BitConverter.ToInt32(d, at + 12) / 6.0); }
        Rect? Where(Rec sp, Func<Rect, Rect> up)
        {
            var c = One(sp, 0xF010); if (c != null && c.Len >= 8) { bool small = c.Len < 16; Func<int, double> v = k => (small ? BitConverter.ToInt16(d, c.At + k * 2) : BitConverter.ToInt32(d, c.At + k * 4)) / 6.0; return Make(v(1), v(0), v(2), v(3)); }
            var a = One(sp, 0xF00F); if (a == null || a.Len < 16) return null; var r = Four(a.At); return up == null ? r : up(r);
        }
        List<int> Offsets(Rec main)
        {
            var o = new List<int>(); var g = One(main, 0x040B); if (g == null) return o; foreach (var x in In(g)) if (x.Kind == 0xF000) { var s = One(x, 0xF001); if (s != null) foreach (var b in In(s)) o.Add(b.Kind == 0xF007 && b.Len >= 36 ? BitConverter.ToInt32(d, b.At + 28) : -1); } return o;
        }
        static BitmapSource Blip(byte[] all, int at)
        {
            if (at < 0 || at + 8 > all.Length) return null; int tag = BitConverter.ToUInt16(all, at) >> 4, kind = BitConverter.ToUInt16(all, at + 2), len = BitConverter.ToInt32(all, at + 4), skip; if (len < 0 || at + 8L + len > all.Length) return null; bool two = (tag & 1) == 1;
            if (kind == 0xF01D || kind == 0xF01E || kind == 0xF02A) skip = two ? 33 : 17; else return null; if (len <= skip) return null; var b = new byte[len - skip]; Buffer.BlockCopy(all, at + 8 + skip, b, 0, b.Length); try { return Pack.Decode(b, 1600); } catch (Exception) { return null; }      // JPEG and PNG pictures; an odd one is left out
        }
    }
}
