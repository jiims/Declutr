// Word files as pages: the text with its styles, lists, tables and pictures. Lines and pages can break in other places than in Word itself.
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
using System.Xml.Linq;

namespace Declutr
{
    class Word : Paper
    {
        const int Most = 2500;      // paragraphs. A long book shows its first pages, which is enough to know it by.
        readonly FlowDocument doc; readonly DocumentPaginator pages;
        double width = 794, height = 1123;      // A4

        public override BitmapSource Page(int n, int size)
        {
            if (Count == 0 && size > Pictures.Thumb) { pages.ComputePageCount(); Count = pages.PageCount; }
            using (var p = pages.GetPage(n)) { if (p == DocumentPage.Missing) throw new InvalidDataException(); return Shoot(p.Visual, width, height, size); }
        }

        Word(FlowDocument d) { doc = d; pages = Ready(); }
        DocumentPaginator Ready()
        {
            doc.PageWidth = width; doc.PageHeight = height; if (double.IsNaN(doc.ColumnWidth)) doc.ColumnWidth = width * 2; doc.TextAlignment = doc.TextAlignment == TextAlignment.Justify ? TextAlignment.Left : doc.TextAlignment; doc.IsHyphenationEnabled = false; doc.IsOptimalParagraphEnabled = false;
            var p = ((IDocumentPaginatorSource)doc).DocumentPaginator; p.PageSize = new Size(width, height); return p;
        }

        // ----- older kinds -----
        public static Word FromRtf(string path)
        {
            var d = new FlowDocument { PagePadding = new Thickness(80), FontFamily = new FontFamily("Calibri, Segoe UI"), FontSize = 15 };
            using (var f = Read(path)) { if (f.Length > 60L << 20) throw IsHuge(); new TextRange(d.ContentStart, d.ContentEnd).Load(f, DataFormats.Rtf); } return new Word(d);
        }

        /// <summary>A .doc file: only its text. The layout of these is a book of its own.</summary>
        public static Word FromOld(Compound c)
        {
            var w = c.Stream("WordDocument"); if (w.Length < 0x200) throw new InvalidDataException(); int flags = BitConverter.ToUInt16(w, 10); if ((flags & 0x100) != 0) throw HasPassword(); var text = new StringBuilder(); var west = Encoding.GetEncoding(1252);
            if (BitConverter.ToUInt16(w, 0) != 0xA5EC) { int a = BitConverter.ToInt32(w, 0x18), b = BitConverter.ToInt32(w, 0x1C); if (a < 0 || b < a || b > w.Length) throw IsOdd(); text.Append(west.GetString(w, a, b - a)); }      // Word 6 and 95
            else
            {
                var t = c.Stream((flags & 0x200) != 0 ? "1Table" : "0Table"); int left = BitConverter.ToInt32(w, 0x4C), at = BitConverter.ToInt32(w, 0x1A2), end = checked(at + BitConverter.ToInt32(w, 0x1A6)); while (at < end && t[at] == 1) at += 3 + BitConverter.ToUInt16(t, at + 1); if (at < 0 || at >= end || t[at] != 2) throw new InvalidDataException();
                int n = (BitConverter.ToInt32(t, at + 1) - 4) / 12, cp = at + 5, pcd = cp + (n + 1) * 4;      // the text is kept in pieces, some with one byte a letter and some with two
                for (int k = 0; k < n && left > 0; k++) { int len = Math.Min(left, BitConverter.ToInt32(t, cp + k * 4 + 4) - BitConverter.ToInt32(t, cp + k * 4)), fc = BitConverter.ToInt32(t, pcd + k * 8 + 2); if (len < 0) throw new InvalidDataException(); left -= len; if ((fc & 0x40000000) != 0) text.Append(west.GetString(w, (fc & 0x3FFFFFFF) / 2, len)); else text.Append(Encoding.Unicode.GetString(w, fc, checked(len * 2))); }
            }
            var d = new FlowDocument { PagePadding = new Thickness(90), FontFamily = new FontFamily("Calibri, Segoe UI"), FontSize = 15 }; var line = new StringBuilder(); bool fresh = false; int hidden = 0;
            Action flush = () => { d.Blocks.Add(new Paragraph(new Run(line.Length == 0 ? "\u00A0" : line.ToString())) { Margin = new Thickness(0, 0, 0, 7), BreakPageBefore = fresh }); line.Clear(); fresh = false; };
            for (int k = 0; k < text.Length && d.Blocks.Count < Most; k++)
            {
                char ch = text[k]; if (ch == 0x13) { hidden++; continue; } if (ch == 0x14 || ch == 0x15 && hidden > 0) { if (hidden > 0) hidden--; if (ch == 0x14) continue; } if (hidden > 0) continue;      // 13 to 14 is what a field does, 14 to 15 what it shows
                if (ch == 0x0D) flush(); else if (ch == 0x0C) { if (line.Length > 0) flush(); fresh = true; } else if (ch == 0x07) { if (k + 1 < text.Length && text[k + 1] == 0x07) { k++; flush(); } else line.Append("\u2003\u2003"); } else if (ch == 0x0B) line.Append('\n'); else if (ch == 0x09) line.Append("\u2003"); else if (ch == 0x1E) line.Append('-'); else if (ch >= ' ') line.Append(ch);
            }
            if (line.Length > 0 || d.Blocks.Count == 0) flush(); return new Word(d) { Plain = true };
        }

        // ----- docx -----
        class Letters      // how a piece of text looks
        {
            public string Font, Color, Mark, Raise; public double Size = 20; public bool B, I, U, S, Caps, Small, Hide;
            public Letters Copy() { return (Letters)MemberwiseClone(); }
            static bool Is(XElement e, bool was) { return e == null ? was : e.A("val") == null || !(e.A("val") == "0" || e.A("val") == "false" || e.A("val") == "off"); }
            public void Add(XElement r)
            {
                if (r == null) return; var f = r.C("rFonts"); if (f != null) Font = f.A("asciiTheme") ?? f.A("ascii") ?? f.A("hAnsiTheme") ?? f.A("hAnsi") ?? Font; var z = r.C("sz").N("val"); if (z > 0) Size = Math.Min(z.Value, 400); B = Is(r.C("b"), B); I = Is(r.C("i"), I); S = Is(r.C("strike"), S) || Is(r.C("dstrike"), false); Caps = Is(r.C("caps"), Caps); Small = Is(r.C("smallCaps"), Small); Hide = Is(r.C("vanish"), Hide);
                var u = r.C("u").A("val"); if (u != null) U = u != "none"; var c = r.C("color"); if (c != null) Color = c.A("val") ?? Color; var h = r.C("highlight").A("val"); if (h != null) Mark = h == "none" ? null : h; var s = r.C("shd").A("fill"); if (s != null && s != "auto") Mark = "#" + s; Raise = r.C("vertAlign").A("val") ?? Raise;
            }
        }
        class Lines        // how a paragraph sits on the page. Lengths in twentieths of a point, as in the file.
        {
            public string Side, Shade, Num; public double Before, After, Line = 240, Left, Right, First; public string Rule = "auto"; public int Level; public bool Fresh, Tight;
            public Lines Copy() { return (Lines)MemberwiseClone(); }
            public void Add(XElement p)
            {
                if (p == null) return; Side = p.C("jc").A("val") ?? Side; var s = p.C("spacing"); if (s != null) { Before = s.On("beforeAutospacing") == true ? 280 : s.N("before") ?? Before; After = s.On("afterAutospacing") == true ? 280 : s.N("after") ?? After; Line = s.N("line") ?? Line; Rule = s.A("lineRule") ?? (s.A("line") != null ? "auto" : Rule); }
                Indent(p.C("ind")); var n = p.C("numPr"); if (n != null) { Num = n.C("numId").A("val") ?? Num; Level = (int)(n.C("ilvl").N("val") ?? Level); } if (p.C("pageBreakBefore") != null) Fresh = p.C("pageBreakBefore").On("val") ?? true; if (p.C("contextualSpacing") != null) Tight = p.C("contextualSpacing").On("val") ?? true; var f = p.C("shd").A("fill"); if (f != null) Shade = f == "auto" ? null : f;
            }
            public void Indent(XElement i) { if (i == null) return; Left = i.N("left") ?? i.N("start") ?? Left; Right = i.N("right") ?? i.N("end") ?? Right; if (i.A("hanging") != null) First = -(i.N("hanging") ?? 0); else First = i.N("firstLine") ?? First; }
        }
        class Level { public string Kind, Text, Font; public int Start = 1; public XElement Ind, Look; }

        readonly Pack pack; string part; readonly Theme theme; readonly Dictionary<string, XElement> styles = new Dictionary<string, XElement>(); readonly Letters plain = new Letters(); readonly Lines lines = new Lines(); string normal;
        readonly Dictionary<string, Level[]> lists = new Dictionary<string, Level[]>(); readonly Dictionary<string, string> listOf = new Dictionary<string, string>(); readonly Dictionary<string, int[]> counts = new Dictionary<string, int[]>(); int made; bool fresh; double room;

        public Word(Pack p)
        {
            pack = p; part = p.Main; var body = p.Xml(part).C("body"); if (body == null) throw new InvalidDataException(); theme = new Theme(p.Xml(p.First(part, "theme"))); Styles(p.Xml(p.First(part, "styles"))); Numbers(p.Xml(p.First(part, "numbering")));
            var s = body.C("sectPr"); var size = s.C("pgSz"); var gap = s.C("pgMar"); double w = (size.N("w") ?? 11906) / 15, h = (size.N("h") ?? 16838) / 15; if (w > 100 && h > 100 && w < 6000 && h < 6000) { width = w; height = h; }
            Func<string, double> side = k => Math.Min(Math.Abs(gap.N(k) ?? 1440) / 15, (k == "left" || k == "right" ? width : height) * 0.4); room = width - side("left") - side("right");
            doc = new FlowDocument { PagePadding = new Thickness(side("left"), side("top"), side("right"), side("bottom")), FontFamily = theme.Font(plain.Font), FontSize = plain.Size * 2 / 3, Foreground = Brushes.Black }; double cols = s.C("cols").N("num") ?? 1; if (cols > 1 && cols < 6) { doc.ColumnGap = 24; doc.ColumnWidth = (room - 24 * (cols - 1)) / cols - 1; room = doc.ColumnWidth; }
            main = doc.Blocks;
            // A letterhead says a lot about a letter, so the first page's header goes on top.
            var heads = s.All("headerReference").ToList(); var first = (s.C("titlePg") != null ? heads.FirstOrDefault(e => e.A("type") == "first") : null) ?? heads.FirstOrDefault(e => e.A("type") == "default"); string to = p.To(part, first.Link("id"));
            if (to != null) { var x = p.Xml(to); if (x != null && x.Descendants().Any(e => e.Name.LocalName == "blip" || e.Name.LocalName == "imagedata" || e.Name.LocalName == "t" && e.Value.Trim() != "")) { string was = part; part = to; Blocks(main, x, null); part = was; if (doc.Blocks.LastBlock != null) doc.Blocks.LastBlock.Margin = new Thickness(doc.Blocks.LastBlock.Margin.Left, doc.Blocks.LastBlock.Margin.Top, 0, 24); } }
            Blocks(main, body, null); if (doc.Blocks.Count == 0) doc.Blocks.Add(new Paragraph()); pages = Ready(); pack = null;
        }

        void Styles(XElement x)
        {
            if (x == null) return; plain.Add(x.C("docDefaults", "rPrDefault", "rPr")); lines.Add(x.C("docDefaults", "pPrDefault", "pPr"));
            foreach (var s in x.All("style")) { string id = s.A("styleId"); if (id == null) continue; styles[id] = s; if (s.A("type") == "paragraph" && s.On("default") == true) normal = id; }
        }
        /// <summary>A style with the ones it builds on, the oldest first.</summary>
        List<XElement> Style(string id) { var o = new List<XElement>(); XElement s; while (id != null && styles.TryGetValue(id, out s) && o.Count < 12) { o.Insert(0, s); id = s.C("basedOn").A("val"); } return o; }

        void Numbers(XElement x)
        {
            if (x == null) return;
            foreach (var a in x.All("abstractNum"))
            {
                var l = new Level[9]; foreach (var v in a.All("lvl")) { int n = (int)(v.N("ilvl") ?? 0); if (n < 0 || n > 8) continue; l[n] = new Level { Kind = v.C("numFmt").A("val"), Text = v.C("lvlText").A("val") ?? "", Start = (int)(v.C("start").N("val") ?? 1), Ind = v.C("pPr", "ind"), Look = v.C("rPr"), Font = v.C("rPr", "rFonts").A("ascii") }; }
                string id = a.A("abstractNumId"); if (id != null) lists[id] = l;
            }
            foreach (var n in x.All("num")) { string id = n.A("numId"), to = n.C("abstractNumId").A("val"); if (id != null && to != null) listOf[id] = to; }
        }
        string Label(Lines p, out Level level)
        {
            level = null; string to; Level[] l; if (p.Num == null || p.Num == "0" || p.Level < 0 || p.Level > 8 || !listOf.TryGetValue(p.Num, out to) || !lists.TryGetValue(to, out l) || l[p.Level] == null) return null; level = l[p.Level]; if (level.Kind == "none") return ""; if (level.Kind == "bullet") return Theme.Bullet(level.Text, level.Font);
            int[] c; if (!counts.TryGetValue(to, out c)) counts[to] = c = new int[9]; c[p.Level] = c[p.Level] == 0 ? level.Start : c[p.Level] + 1; for (int n = p.Level + 1; n < 9; n++) c[n] = 0;
            string s = level.Text; for (int n = 0; n <= p.Level; n++) if (l[n] != null) s = s.Replace("%" + (n + 1), Theme.Number(c[n] == 0 ? l[n].Start : c[n], n < p.Level && level.Kind == "decimal" ? "decimal" : l[n].Kind)); return s;
        }

        // ----- what is on the page -----
        void Blocks(BlockCollection to, XElement from, Letters over)
        {
            Paragraph last = null; string lastStyle = null; Lines lastLines = null;
            foreach (var e in from.Elements())
            {
                if (made >= Most) return;
                switch (e.Name.LocalName)
                {
                    case "p":
                        var pr = e.C("pPr"); string style = pr.C("pStyle").A("val") ?? normal; var ln = lines.Copy(); if (cellLines != null) ln.Add(cellLines); var lt = plain.Copy(); foreach (var s in Style(style)) { ln.Add(s.C("pPr")); lt.Add(s.C("rPr")); } if (over != null) Over(lt, over);
                        // The place of a list comes from the list, unless the paragraph says otherwise.
                        if (pr.C("numPr") != null) { ln.Num = pr.C("numPr", "numId").A("val") ?? ln.Num; ln.Level = (int)(pr.C("numPr", "ilvl").N("val") ?? ln.Level); } Level level; string label = Label(ln, out level); if (level != null) ln.Indent(level.Ind); ln.Add(pr);
                        if (last != null && ln.Tight && lastLines.Tight && style == lastStyle) { last.Margin = new Thickness(last.Margin.Left, last.Margin.Top, last.Margin.Right, 0); ln.Before = 0; }
                        last = Para(to, e, ln, lt, label, level); lastStyle = style; lastLines = ln; if (pr.C("sectPr") != null && pr.C("sectPr", "type").A("val") != "continuous") fresh = true; break;
                    case "tbl": var t = Table(e); if (t != null) to.Add(t); last = null; break;
                    case "sdt": Blocks(to, e.C("sdtContent") ?? new XElement("none"), over); last = null; break;
                    case "ins": case "customXml": case "smartTag": Blocks(to, e, over); last = null; break;
                }
            }
        }
        static void Over(Letters l, Letters o) { l.B |= o.B; l.I |= o.I; if (l.Color == null || l.Color == "auto") l.Color = o.Color; }

        Paragraph New(BlockCollection to, Lines ln, Letters lt)
        {
            made++; double k = 1 / 15.0, size = lt.Size * 2 / 3; var p = new Paragraph { Margin = new Thickness(Fit(ln.Left * k), Math.Max(0, ln.Before * k), Fit(ln.Right * k), Math.Max(0, ln.After * k)), TextIndent = Math.Max(-Fit(ln.Left * k), Math.Min(room * 0.5, ln.First * k)), FontSize = size, FontFamily = theme.Font(lt.Font), BreakPageBefore = (ln.Fresh || fresh) && to == main && to.Count > 0 };
            if (to == main) fresh = false; ln.Fresh = false; p.TextAlignment = ln.Side == "center" ? TextAlignment.Center : ln.Side == "right" || ln.Side == "end" ? TextAlignment.Right : ln.Side == "both" || ln.Side == "distribute" ? TextAlignment.Justify : TextAlignment.Left;
            if (ln.Rule == "exact" && ln.Line > 0) { p.LineHeight = Math.Max(1, ln.Line * k); p.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; } else if (ln.Rule == "atLeast" && ln.Line > 0) p.LineHeight = Math.Max(ln.Line * k, size * p.FontFamily.LineSpacing); else if (ln.Line > 245 && ln.Line < 2400) p.LineHeight = ln.Line / 240 * size * p.FontFamily.LineSpacing;
            var shade = Theme.Hex(ln.Shade); if (shade != null) p.Background = new SolidColorBrush(shade.Value); to.Add(p); return p;
        }
        double Fit(double v) { return Math.Max(0, Math.Min(room * 0.6, v)); }

        Paragraph Para(BlockCollection to, XElement e, Lines ln, Letters lt, string label, Level level)
        {
            var p = New(to, ln, lt); var after = new List<XElement>();
            if (!string.IsNullOrEmpty(label))
            {
                var look = lt.Copy(); look.U = false; look.Add(e.C("pPr", "rPr")); look.Add(level.Look); double wide = ln.First < 0 ? -p.TextIndent : 0;
                var t = new TextBlock { Text = label, FontFamily = theme.Font(level.Kind == "bullet" ? null : look.Font), FontSize = look.Size * 2 / 3, FontWeight = look.B ? FontWeights.Bold : FontWeights.Normal, Foreground = Ink(look.Color, false), MinWidth = wide, Padding = new Thickness(0, 0, 5, 0) }; p.Inlines.Add(new InlineUIContainer(t) { BaselineAlignment = BaselineAlignment.TextBottom });
            }
            int field = 0; Runs(ref p, to, e, ln, lt, after, ref field); if (p.Inlines.Count == 0) p.Inlines.Add(new Run("\u00A0"));
            foreach (var box in after)
            {
                var s = new Section { Margin = new Thickness(0, 4, 0, 8) }; var shape = box.Ancestors().FirstOrDefault(a => a.Name.LocalName == "wsp"); var fill = shape.C("spPr", "solidFill"); var c = fill == null ? null : theme.Of(fill.Elements().FirstOrDefault(), null); if (c != null && c.Value.A > 40) { s.Background = new SolidColorBrush(c.Value); s.Padding = new Thickness(8); }
                bool was = onColor; onColor = c != null; Blocks(s.Blocks, box, null); onColor = was; if (s.Blocks.Count > 0) to.Add(s);
            }
            return p;
        }
        BlockCollection main; bool onColor; XElement cellLines;      // cellLines: the spacing a table's style gives to the text in it

        void Runs(ref Paragraph p, BlockCollection to, XElement e, Lines ln, Letters lt, List<XElement> boxes, ref int field)
        {
            foreach (var r in e.Elements()) switch (r.Name.LocalName)
            {
                case "hyperlink": case "ins": case "smartTag": case "fldSimple": case "customXml": case "moveTo": case "dir": case "bdo": Runs(ref p, to, r, ln, lt, boxes, ref field); break;
                case "sdt": if (r.C("sdtContent") != null) Runs(ref p, to, r.C("sdtContent"), ln, lt, boxes, ref field); break;
                case "oMath": case "oMathPara": p.Inlines.Add(new Run(string.Concat(r.Descendants().Where(m => m.Name.LocalName == "t").Select(m => m.Value))) { FontFamily = new FontFamily("Cambria Math, Cambria") }); break;
                case "r": One(ref p, to, r, ln, lt, boxes, ref field); break;
            }
        }

        void One(ref Paragraph p, BlockCollection to, XElement r, Lines ln, Letters lt, List<XElement> boxes, ref int field)
        {
            var l = lt; var pr = r.C("rPr"); if (pr != null) { l = lt.Copy(); foreach (var s in Style(pr.C("rStyle").A("val"))) l.Add(s.C("rPr")); l.Add(pr); } if (l.Hide) return; var text = new StringBuilder(); Paragraph now = p;
            Action flush = () => { if (text.Length > 0) now.Inlines.Add(Text(text.ToString(), l)); text.Clear(); };
            foreach (var e in r.Elements()) switch (e.Name.LocalName)
            {
                case "fldChar": string f = e.A("fldCharType"); if (f == "begin") field++; else if (f == "separate" && field > 0) field--; else if (f == "end" && field > 0 && !Shown(e)) field--; break;
                case "t": if (field == 0) text.Append(e.Value); break; case "tab": case "ptab": text.Append("\u2003\u2003"); break; case "noBreakHyphen": text.Append('\u2011'); break; case "cr": text.Append('\n'); break;
                case "sym": int c; if (int.TryParse(e.A("char") ?? "", System.Globalization.NumberStyles.HexNumber, null, out c)) text.Append(Theme.Bullet(((char)c).ToString(), e.A("font"))); break;
                case "br": if (e.A("type") == "page") { flush(); if (now.Inlines.Count == 0 && now.PreviousBlock == null) break; if (now.Inlines.Count == 0) { now.BreakPageBefore = to == main; break; } var n = ln.Copy(); n.Before = 0; now = New(to, n, l); now.TextIndent = 0; now.BreakPageBefore = to == main; } else if (e.A("type") != "column") text.Append('\n'); break;
                case "drawing": case "pict": case "object": flush(); Drawing(now, e, boxes); break;
                case "AlternateContent": flush(); foreach (var d in (e.C("Choice") ?? e.C("Fallback") ?? e).Elements()) Drawing(now, d, boxes); break;
            }
            flush(); p = now;
        }
        /// <summary>True when this end belongs to a field whose result has begun, so its start was already counted off.</summary>
        static bool Shown(XElement end)
        {
            int deep = 0; for (var r = end.Parent.PreviousNode; r != null; r = r.PreviousNode) { var x = r as XElement; if (x == null) continue; foreach (var f in x.All("fldChar").Reverse()) { string k = f.A("fldCharType"); if (k == "end") deep++; else if (k == "begin") { if (deep == 0) return false; deep--; } else if (deep == 0) return true; } } return true;
        }

        Inline Text(string s, Letters l)
        {
            var r = new Run(l.Caps || l.Small ? s.ToUpperInvariant() : s) { FontFamily = theme.Font(l.Font), FontSize = Math.Max(1, l.Size * 2 / 3 * (l.Raise == "superscript" || l.Raise == "subscript" ? 0.65 : l.Small ? 0.85 : 1)), FontWeight = l.B ? FontWeights.Bold : FontWeights.Normal, FontStyle = l.I ? FontStyles.Italic : FontStyles.Normal, Foreground = Ink(l.Color, l.Mark != null) };
            if (l.U || l.S) { var d = new TextDecorationCollection(); if (l.U) d.Add(TextDecorations.Underline); if (l.S) d.Add(TextDecorations.Strikethrough); r.TextDecorations = d; } if (l.Raise == "superscript") r.BaselineAlignment = BaselineAlignment.Superscript; else if (l.Raise == "subscript") r.BaselineAlignment = BaselineAlignment.Subscript;
            if (l.Mark != null) { try { r.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(l.Mark)); } catch (FormatException) { } } return r;
        }
        Brush Ink(string s, bool marked) { var c = Theme.Hex(s); if (c == null) return Brushes.Black; var k = c.Value; if (!marked && !onColor && k.R > 235 && k.G > 235 && k.B > 235) return Brushes.Gray; return new SolidColorBrush(k); }      // white on something that isn't drawn here would vanish

        void Drawing(Paragraph p, XElement e, List<XElement> boxes)
        {
            foreach (var x in e.DescendantsAndSelf())
            {
                string n = x.Name.LocalName; if (n == "txbxContent" && !x.Ancestors().TakeWhile(a => a != e).Any(a => a.Name.LocalName == "txbxContent")) boxes.Add(x); if (n != "blip" && n != "imagedata" || x.Ancestors().TakeWhile(a => a != e).Any(a => a.Name.LocalName == "txbxContent" || a.Name.LocalName == "Fallback")) continue;
                var b = pack.Picture(pack.To(part, x.Link(n == "blip" ? "embed" : "id"))); if (b == null) continue; double w = 0, h = 0;
                if (n == "blip") { var s = x.Ancestors().Where(a => a.Name.LocalName == "pic").Select(a => a.C("spPr", "xfrm", "ext")).FirstOrDefault() ?? e.Deep("extent"); w = (s.N("cx") ?? 0) / 9525; h = (s.N("cy") ?? 0) / 9525; }
                else foreach (string s in (x.Parent.A("style") ?? "").Split(';')) { var kv = s.Split(':'); if (kv.Length == 2) { double v; if (double.TryParse(kv[1].Replace("pt", "").Replace("in", "").Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) { v *= kv[1].Contains("in") ? 96 : 4 / 3.0; if (kv[0].Trim() == "width") w = v; else if (kv[0].Trim() == "height") h = v; } } }
                if (w < 1 || h < 1) { w = b.PixelWidth; h = b.PixelHeight; } double most = Math.Min(1, Math.Min(room / w, height * 0.7 / h)); var i = new Image { Source = b, Width = w * most, Height = h * most, Stretch = Stretch.Fill }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); p.Inlines.Add(new InlineUIContainer(i)); if (p.LineStackingStrategy == LineStackingStrategy.BlockLineHeight) { p.LineStackingStrategy = LineStackingStrategy.MaxHeight; p.LineHeight = double.NaN; }
            }
        }

        Table Table(XElement e)
        {
            var cols = e.C("tblGrid").All("gridCol").Select(c => Math.Max(1, (c.N("w") ?? 1000) / 15)).ToList(); var rows = e.All("tr").Concat(e.All("sdt").Select(s => s.C("sdtContent")).Where(s => s != null).SelectMany(s => s.All("tr"))).ToList(); if (rows.Count == 0) return null; if (cols.Count == 0) cols.AddRange(Enumerable.Repeat(room / Math.Max(1, rows[0].All("tc").Count()), Math.Max(1, rows[0].All("tc").Count())));
            double all = cols.Sum(), k = all > room ? room / all : 1; var t = new Table { CellSpacing = 0, Margin = new Thickness(0, 2, 0, 10) }; foreach (double c in cols) t.Columns.Add(new TableColumn { Width = new GridLength(c * k) }); var g = new TableRowGroup(); t.RowGroups.Add(g); var pr = e.C("tblPr");
            var chain = Style(pr.C("tblStyle").A("val")); XElement edges = null, top = null, band = null; var topText = new Letters { Size = 0 }; foreach (var s in chain) { edges = s.C("tblPr", "tblBorders") ?? edges; foreach (var c in s.All("tblStylePr")) if (c.A("type") == "firstRow") top = c; else if (c.A("type") == "band1Horz") band = c; } edges = pr.C("tblBorders") ?? edges;
            var look = pr.C("tblLook"); int bits = 0; int.TryParse(look.A("val") ?? "0", System.Globalization.NumberStyles.HexNumber, null, out bits); bool hasTop = top != null && (look.On("firstRow") ?? (bits & 0x20) != 0), hasBand = band != null && !(look.On("noHBand") ?? (bits & 0x200) != 0); if (hasTop) topText.Add(top.C("rPr"));
            var open = new Dictionary<int, TableCell>(); var linesWas = cellLines; cellLines = chain.Select(s => s.C("pPr")).LastOrDefault(s => s != null);
            for (int y = 0; y < rows.Count && made < Most; y++)
            {
                var row = new TableRow(); g.Rows.Add(row); int x = (int)(rows[y].C("trPr", "gridBefore").N("val") ?? 0); if (x > 0) row.Cells.Add(new TableCell { ColumnSpan = Math.Min(x, 60) }); bool first = y == 0 && hasTop;
                foreach (var c in rows[y].Elements().SelectMany(z => z.Name.LocalName == "sdt" ? z.C("sdtContent").All("tc") : z.Name.LocalName == "tc" ? new[] { z } : new XElement[0]))
                {
                    var cp = c.C("tcPr"); int span = Math.Max(1, Math.Min(60, (int)(cp.C("gridSpan").N("val") ?? 1))); var merge = cp.C("vMerge"); TableCell up; if (merge != null && merge.A("val") != "restart") { if (open.TryGetValue(x, out up)) up.RowSpan++; x += span; continue; }
                    var cell = new TableCell { ColumnSpan = span, Padding = new Thickness(6, 2, 6, 2) }; if (merge != null) open[x] = cell; else open.Remove(x); string fill = cp.C("shd").A("fill"); if (fill == null || fill == "auto") fill = first ? top.C("tcPr", "shd").A("fill") : hasBand && (y - (hasTop ? 1 : 0)) % 2 == 0 ? band.C("tcPr", "shd").A("fill") : null; var paint = Theme.Hex(fill); if (paint != null) cell.Background = new SolidColorBrush(paint.Value);
                    var ce = cp.C("tcBorders"); Func<string, string, bool, bool> edge = (near, inner, outer) => { var b = ce.C(near) ?? edges.C(outer ? near : inner); string v = b.A("val"); return v != null && v != "nil" && v != "none"; };
                    cell.BorderBrush = Brushes.DarkGray; cell.BorderThickness = new Thickness(edge("left", "insideV", x == 0) && x == 0 ? 1 : 0, edge("top", "insideH", y == 0) && y == 0 ? 1 : 0, edge("right", "insideV", x + span >= cols.Count) ? 1 : 0, edge("bottom", "insideH", y == rows.Count - 1) ? 1 : 0);
                    bool was = onColor; double full = room; onColor = paint != null; room = Math.Max(20, cols.Skip(x).Take(span).Sum() * k - 12); Blocks(cell.Blocks, c, first ? topText : null); room = full; onColor = was;
                    if (cell.Blocks.Count == 0) cell.Blocks.Add(new Paragraph()); row.Cells.Add(cell); x += span;
                }
            }
            cellLines = linesWas; return t;
        }
    }
}
