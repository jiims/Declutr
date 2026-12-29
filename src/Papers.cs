// Draws the pages of PDF, Word and PowerPoint files on this PC, without Office. Nothing is downloaded: what a file only links to is left out.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;
using Windows.Data.Pdf;
using Windows.Foundation;
using Windows.Storage.Streams;
using Buffer = System.Buffer;
using Rect = System.Windows.Rect;

namespace Declutr
{
    /// <summary>A document that can draw its pages. It never keeps the file open, so the file can be moved at any time.</summary>
    abstract class Paper
    {
        public int Count; public bool Plain;      // Plain: only the text, without the layout
        public abstract BitmapSource Page(int n, int size);

        const string Locked = "This file has a password, so its pages can't be shown here. You can still open it in another app.", Broken = "This file is damaged, so its pages can't be shown.",
            Odd = "Declutr can't draw this kind of file. You can still open it in another app.", Empty = "This file is empty.", Busy = "Windows wouldn't open this file. Another app may be using it.", Huge = "This file is too big to show here. You can still open it in another app.";
        public class NoPage : Exception { public NoPage(string why) : base(why) { } }
        public static Exception HasPassword() { return new NoPage(Locked); } public static Exception IsOdd() { return new NoPage(Odd); } public static Exception IsHuge() { return new NoPage(Huge); }

        [ThreadStatic] static Paper open; [ThreadStatic] static string openId;
        /// <summary>One page as a picture. When there is none, the item says why. Runs on a drawing thread.</summary>
        public static BitmapSource Page(Item i, int n, int size)
        {
            try
            {
                string id = i.Written.Ticks + "|" + i.Path; if (openId != id) { open = null; openId = null; open = Open(i.Path); openId = id; }
                var b = open.Page(n, size); if (open.Count > 0) i.Pages = open.Count; i.Plain = open.Plain; i.Why = null; return b;
            }
            catch (NoPage e) { i.Why = e.Message; } catch (UnauthorizedAccessException) { i.Why = Busy; } catch (FileNotFoundException) { i.Missing = true; } catch (InvalidDataException) { i.Why = Broken; }
            catch (IOException e) { int c = e.HResult & 0xFFFF; i.Why = c == 32 || c == 33 ? Busy : Broken; } catch (OutOfMemoryException) { i.Why = Huge; } catch (Exception) { i.Why = Broken; }      // a broken file can fail in any way
            finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(() => { })); }      // lets this thread tidy up after drawing, or memory fills up
            open = null; openId = null; return null;
        }

        public static FileStream Read(string path) { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }

        /// <summary>Goes by what is inside, because the name isn't always right.</summary>
        static Paper Open(string path)
        {
            var h = new byte[1024]; int got; using (var f = Read(path)) { if (f.Length == 0) throw new NoPage(Empty); got = f.Read(h, 0, h.Length); }
            string s = Encoding.GetEncoding(28591).GetString(h, 0, got);
            if (s.Contains("%PDF-")) return new Pdf(path); if (s.StartsWith("{\\rtf")) return Word.FromRtf(path);
            if (s.StartsWith("PK")) using (var p = new Pack(path)) { if (p.Main.StartsWith("ppt/", StringComparison.OrdinalIgnoreCase)) return new Slides(path); if (p.Main.StartsWith("word/", StringComparison.OrdinalIgnoreCase)) return new Word(p); throw IsOdd(); }
            if (s.StartsWith("\u00D0\u00CF\u0011\u00E0"))
            {
                var c = new Compound(path); if (c.Has("EncryptedPackage")) throw HasPassword();
                if (c.Has("WordDocument")) return Word.FromOld(c); if (c.Has("PowerPoint Document")) return new OldSlides(path); throw IsOdd();
            }
            if (path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || path.EndsWith("x", StringComparison.OrdinalIgnoreCase)) throw new NoPage(Broken); throw IsOdd();
        }

        /// <summary>Takes a picture of something drawn, on white paper.</summary>
        public static BitmapSource Shoot(Visual v, double w, double h, int size)
        {
            double k = size / Math.Max(w, h); int pw = Math.Max(1, (int)Math.Round(w * k)), ph = Math.Max(1, (int)Math.Round(h * k));
            var white = new DrawingVisual(); using (var d = white.RenderOpen()) d.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
            var r = new RenderTargetBitmap(pw, ph, 96 * k, 96 * k, PixelFormats.Pbgra32); r.Render(white); r.Render(v);
            var px = new byte[pw * 4 * ph]; r.CopyPixels(px, pw * 4, 0); var b = BitmapSource.Create(pw, ph, 96, 96, PixelFormats.Bgr32, null, px, pw * 4); b.Freeze(); return b;
        }
    }

    /// <summary>Drawn by the PDF reader that is part of Windows.</summary>
    class Pdf : Paper
    {
        readonly string path; public Pdf(string path) { this.path = path; }
        static readonly System.Reflection.MethodInfo Bridge = typeof(WindowsRuntimeStreamExtensions).GetMethod("AsRandomAccessStream", new[] { typeof(Stream) });      // looked up, because the compiler would need the Windows SDK to call it
        static void End(IAsyncInfo i) { while (i.Status == AsyncStatus.Started) Thread.Sleep(1); if (i.Status != AsyncStatus.Completed) throw i.ErrorCode ?? new OperationCanceledException(); }
        static T Wait<T>(IAsyncOperation<T> o) { End((IAsyncInfo)o); return o.GetResults(); }

        public override BitmapSource Page(int n, int size)
        {
            using (var f = Read(path)) using (var s = (IRandomAccessStream)Bridge.Invoke(null, new object[] { f }))      // opened by us, so that the file can still be moved meanwhile
            {
                PdfDocument d; try { d = Wait(PdfDocument.LoadFromStreamAsync(s)); } catch (Exception e) { if ((e.HResult & 0xFFFF) == 1323) throw HasPassword(); throw; }      // 1323: wrong password
                Count = (int)d.PageCount; if (n >= Count) throw new InvalidDataException();
                using (var page = d.GetPage((uint)n)) using (var to = new InMemoryRandomAccessStream())
                {
                    var o = new PdfPageRenderOptions { BitmapEncoderId = new Guid("69be8bb4-d66d-47c8-865a-ed1589433782") }; double k = size / Math.Max(page.Size.Width, page.Size.Height);
                    o.DestinationWidth = (uint)Math.Max(1, Math.Round(page.Size.Width * k)); o.DestinationHeight = (uint)Math.Max(1, Math.Round(page.Size.Height * k));
                    var go = page.RenderToStreamAsync(to, o); End((IAsyncInfo)go); go.GetResults();
                    var all = new byte[(int)to.Size]; using (var r = new DataReader(to.GetInputStreamAt(0))) { var l = r.LoadAsync((uint)all.Length); End((IAsyncInfo)l); r.ReadBytes(all); }
                    var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = new MemoryStream(all); b.EndInit(); var c = new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0); c.Freeze(); return c;
                }
            }
        }
    }

    /// <summary>Short ways to ask for parts of Office's XML, whatever its namespace.</summary>
    static class Xml
    {
        public static XElement C(this XElement e, string name) { if (e != null) foreach (var c in e.Elements()) if (c.Name.LocalName == name) return c; return null; }
        public static XElement C(this XElement e, string a, string b) { return e.C(a).C(b); }
        public static XElement C(this XElement e, string a, string b, string c) { return e.C(a).C(b).C(c); }
        public static IEnumerable<XElement> All(this XElement e, string name) { return e == null ? new XElement[0] : e.Elements().Where(c => c.Name.LocalName == name); }
        public static XElement Deep(this XElement e, string name) { return e == null ? null : e.Descendants().FirstOrDefault(c => c.Name.LocalName == name); }
        public static string A(this XElement e, string name) { if (e != null) { string far = null; foreach (var a in e.Attributes()) if (a.Name.LocalName == name) { if (a.Name.NamespaceName == "" || a.Name.Namespace == e.Name.Namespace) return a.Value; far = far ?? a.Value; } return far; } return null; }
        /// <summary>The name of a link to another part of the file.</summary>
        public static string Link(this XElement e, string name) { if (e != null) foreach (var a in e.Attributes()) if (a.Name.LocalName == name && a.Name.NamespaceName.EndsWith("/relationships")) return a.Value; return null; }
        public static double? N(this XElement e, string name) { double v; string s = e.A(name); if (s == null) return null; if (s.EndsWith("pt")) return double.TryParse(s.Substring(0, s.Length - 2), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v * 20 : (double?)null; return double.TryParse(s.TrimEnd('%'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v) ? v : (double?)null; }
        public static bool? On(this XElement e, string name) { string s = e.A(name); return s == null ? (bool?)null : s == "1" || s == "true" || s == "on"; }
    }

    /// <summary>A docx or pptx file: a zip with parts that point to each other.</summary>
    class Pack : IDisposable
    {
        public class Rel { public string Kind, To; }
        readonly FileStream file; readonly ZipArchive zip; readonly Dictionary<string, ZipArchiveEntry> parts = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase); readonly Dictionary<string, Dictionary<string, Rel>> rels = new Dictionary<string, Dictionary<string, Rel>>(); readonly Dictionary<string, BitmapSource> pictures = new Dictionary<string, BitmapSource>();
        public readonly string Main;
        public Pack(string path)
        {
            file = Paper.Read(path);
            try
            {
                zip = new ZipArchive(file, ZipArchiveMode.Read); foreach (var e in zip.Entries) parts[e.FullName.Replace('\\', '/')] = e;
                var m = Rels("").Values.FirstOrDefault(r => r.Kind == "officeDocument" && r.To != null); Main = m == null ? "" : m.To; if (Main == "" && !parts.ContainsKey("[Content_Types].xml")) throw new InvalidDataException();
            }
            catch (Exception) { file.Dispose(); throw; }
        }
        public void Dispose() { zip.Dispose(); file.Dispose(); }

        const long MostXml = 60L << 20, MostPicture = 120L << 20;
        byte[] Bytes(string part, long most)
        {
            ZipArchiveEntry e; if (part == null || !parts.TryGetValue(part, out e)) return null; if (e.Length > most) throw Paper.IsHuge();
            using (var s = e.Open()) { var b = new byte[e.Length]; int n = 0, r; while (n < b.Length && (r = s.Read(b, n, b.Length - n)) > 0) n += r; return b; }
        }
        public XElement Xml(string part)
        {
            var b = Bytes(part, MostXml); if (b == null) return null;
            var how = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }; using (var r = XmlReader.Create(new MemoryStream(b), how)) while (r.Read()) if (r.Depth > 200) throw new InvalidDataException();      // boxes in boxes without end would crash the app
            using (var r = XmlReader.Create(new MemoryStream(b), how)) return XDocument.Load(r, LoadOptions.PreserveWhitespace).Root;
        }
        /// <summary>What a part points to. Anything outside the file has no address here, so it is never fetched.</summary>
        public Dictionary<string, Rel> Rels(string part)
        {
            Dictionary<string, Rel> d; if (rels.TryGetValue(part, out d)) return d; rels[part] = d = new Dictionary<string, Rel>(); int cut = part.LastIndexOf('/'); string dir = part.Substring(0, cut + 1); var x = Xml(dir + "_rels/" + part.Substring(cut + 1) + ".rels"); if (x == null) return d;
            foreach (var e in x.Elements())
            {
                string id = e.A("Id"), kind = e.A("Type") ?? "", to = e.A("Target"); if (id == null || to == null) continue; if (e.A("TargetMode") == "External") to = null; else { var way = new List<string>(); foreach (string s in (to.StartsWith("/") ? to : dir + to).Split('/')) if (s == "..") { if (way.Count > 0) way.RemoveAt(way.Count - 1); } else if (s != "" && s != ".") way.Add(s); to = Uri.UnescapeDataString(string.Join("/", way)); }
                d[id] = new Rel { Kind = kind.Substring(kind.LastIndexOf('/') + 1), To = to };
            }
            return d;
        }
        public string To(string part, string id) { Rel r; return id != null && Rels(part).TryGetValue(id, out r) ? r.To : null; }
        public string First(string part, string kind) { return Rels(part).Values.Where(r => r.Kind == kind).Select(r => r.To).FirstOrDefault(); }

        public BitmapSource Picture(string part, int most = 1600)
        {
            BitmapSource b; if (part == null) return null; if (pictures.TryGetValue(part, out b)) return b;
            try { b = Decode(Bytes(part, MostPicture), most); } catch (Exception) { b = null; }      // one odd picture must not hide the page
            pictures[part] = b; return b;
        }
        public static BitmapSource Decode(byte[] d, int most)
        {
            if (d == null || d.Length < 8) return null;
            bool wmf = d[0] == 0xD7 && d[1] == 0xCD || d[0] == 1 && d[1] == 0 && d[2] == 9 && d[3] == 0, emf = d.Length > 44 && d[0] == 1 && d[1] == 0 && d[2] == 0 && d[40] == 0x20 && d[41] == 0x45 && d[42] == 0x4D;
            if (wmf || emf)      // drawings in the old Windows form
            {
                using (var m = new System.Drawing.Imaging.Metafile(new MemoryStream(d)))
                {
                    double mw = Math.Max(1, m.Width), mh = Math.Max(1, m.Height), k = Math.Min(most, 1200) / Math.Max(mw, mh); int w = Math.Max(1, (int)(mw * k)), h = Math.Max(1, (int)(mh * k));
                    using (var o = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                    {
                        using (var g = System.Drawing.Graphics.FromImage(o)) g.DrawImage(m, 0, 0, w, h); var at = o.LockBits(new System.Drawing.Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                        var r = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, at.Scan0, at.Stride * h, at.Stride); o.UnlockBits(at); r.Freeze(); return r;
                    }
                }
            }
            int pw, ph; { var f = BitmapDecoder.Create(new MemoryStream(d), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0]; pw = f.PixelWidth; ph = f.PixelHeight; }
            var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; if (Math.Max(pw, ph) > most) { if (pw >= ph) b.DecodePixelWidth = most; else b.DecodePixelHeight = most; } b.StreamSource = new MemoryStream(d); b.EndInit(); b.Freeze(); return b;
        }
    }

    /// <summary>The colours and letters an Office file calls by a name, such as accent1.</summary>
    class Theme
    {
        public readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>(); public string Major = "Calibri Light", Minor = "Calibri"; public readonly Dictionary<string, string> Map = new Dictionary<string, string> { { "bg1", "lt1" }, { "tx1", "dk1" }, { "bg2", "lt2" }, { "tx2", "dk2" } };
        public Theme(XElement x)
        {
            Colors["dk1"] = System.Windows.Media.Colors.Black; Colors["lt1"] = System.Windows.Media.Colors.White; Colors["dk2"] = Color.FromRgb(0x44, 0x54, 0x6A); Colors["lt2"] = Color.FromRgb(0xE7, 0xE6, 0xE6); Colors["accent1"] = Color.FromRgb(0x44, 0x72, 0xC4);
            var t = x.C("themeElements"); if (t == null) return; foreach (var c in t.C("clrScheme") == null ? new XElement[0] : t.C("clrScheme").Elements()) { var v = Of(c.Elements().FirstOrDefault(), null); if (v != null) Colors[c.Name.LocalName] = v.Value; }
            string a = t.C("fontScheme", "majorFont", "latin").A("typeface"), b = t.C("fontScheme", "minorFont", "latin").A("typeface"); if (!string.IsNullOrEmpty(a)) Major = a; if (!string.IsNullOrEmpty(b)) Minor = b;
        }
        public void Remap(XElement map) { if (map != null) foreach (var a in map.Attributes()) if (!a.IsNamespaceDeclaration) Map[a.Name.LocalName] = a.Value; }

        public Color? Named(string name, Color? self) { if (name == "phClr") return self; string to; if (Map.TryGetValue(name, out to)) name = to; Color c; return Colors.TryGetValue(name, out c) ? c : (Color?)null; }
        /// <summary>A colour element with its changes, such as "accent1, a little lighter".</summary>
        public Color? Of(XElement e, Color? self)
        {
            if (e == null) return null; string v = e.A("val"); Color? c = null;
            switch (e.Name.LocalName)
            {
                case "srgbClr": c = Hex(v); break; case "sysClr": c = Hex(e.A("lastClr")) ?? (v == "window" ? System.Windows.Media.Colors.White : System.Windows.Media.Colors.Black); break; case "schemeClr": c = Named(v ?? "", self); break;
                case "prstClr": try { c = (Color)ColorConverter.ConvertFromString((v ?? "").Replace("dk", "Dark").Replace("lt", "Light").Replace("med", "Medium")); } catch (FormatException) { } break;
                case "scrgbClr": c = Color.FromScRgb(1, (float)((e.N("r") ?? 0) / 100000), (float)((e.N("g") ?? 0) / 100000), (float)((e.N("b") ?? 0) / 100000)); break;
            }
            if (c == null) return null; var k = c.Value; double a = 1;
            foreach (var m in e.Elements())
            {
                double p = (m.N("val") ?? 100000) / 100000;
                switch (m.Name.LocalName) { case "alpha": a = p; break; case "lumMod": k = Light(k, p, 0); break; case "lumOff": k = Light(k, 1, p); break; case "tint": k = Mix(k, System.Windows.Media.Colors.White, 1 - p); break; case "shade": k = Mix(k, System.Windows.Media.Colors.Black, 1 - p); break; }
            }
            k.A = (byte)Math.Max(0, Math.Min(255, a * 255)); return k;
        }
        public static Color? Hex(string s) { int v; return s != null && s.Length == 6 && int.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out v) ? Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v) : (Color?)null; }
        public static Color Mix(Color a, Color b, double part) { part = Math.Max(0, Math.Min(1, part)); return Color.FromRgb((byte)(a.R + (b.R - a.R) * part), (byte)(a.G + (b.G - a.G) * part), (byte)(a.B + (b.B - a.B) * part)); }
        static Color Light(Color c, double times, double plus)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2, d = max - min, s = d == 0 ? 0 : d / (1 - Math.Abs(2 * l - 1)), h = d == 0 ? 0 : max == r ? ((g - b) / d + 6) % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
            l = Math.Max(0, Math.Min(1, l * times + plus)); double k = (1 - Math.Abs(2 * l - 1)) * Math.Min(1, s), x = k * (1 - Math.Abs(h % 2 - 1)), m = l - k / 2; double[] o = h < 1 ? new[] { k, x, 0 } : h < 2 ? new[] { x, k, 0 } : h < 3 ? new[] { 0, k, x } : h < 4 ? new[] { 0, x, k } : h < 5 ? new[] { x, 0, k } : new[] { k, 0, x };
            return Color.FromRgb((byte)Math.Round((o[0] + m) * 255), (byte)Math.Round((o[1] + m) * 255), (byte)Math.Round((o[2] + m) * 255));
        }

        static readonly Dictionary<string, FontFamily> fonts = new Dictionary<string, FontFamily>();
        public FontFamily Font(string name)
        {
            if (string.IsNullOrEmpty(name)) name = Minor; if (name.StartsWith("+mj") || name.StartsWith("major")) name = Major; else if (name.StartsWith("+mn") || name.StartsWith("minor")) name = Minor; name = name.Replace(",", " ").Replace("#", " ").Replace("/", " ");
            lock (fonts) { FontFamily f; if (!fonts.TryGetValue(name, out f)) { if (fonts.Count > 500) fonts.Clear(); fonts[name] = f = new FontFamily(name + ", Calibri, Segoe UI"); } return f; }
        }
        /// <summary>Bullets are often a letter in a symbol font; this gives the sign that is meant.</summary>
        public static string Bullet(string s, string font)
        {
            if (string.IsNullOrEmpty(s)) return "•"; int c = s[0]; bool sign = font != null && (font.StartsWith("Wingdings") || font == "Symbol" || font == "Webdings"); if (c >= 0xF000 && c < 0xF100) { c -= 0xF000; sign = true; } if (!sign) return s == "o" && font != null && font.StartsWith("Courier") ? "○" : s;
            switch (c) { case 0xA7: case 'n': return "▪"; case 0xD8: return "➢"; case 0xFC: case 'P': return "✓"; case 0xA8: case 'q': return "□"; case 0xE0: return "→"; case 'v': return "❖"; case 0x2D: return "–"; default: return "•"; }
        }
        public static string Number(int n, string kind)
        {
            kind = (kind ?? "").ToLowerInvariant(); bool up = (kind.StartsWith("upper") || kind.Contains("uc")); if (n < 1) return n.ToString();
            if (kind.Contains("roman")) { var o = new StringBuilder(); int[] v = { 1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1 }; string[] r = { "m", "cm", "d", "cd", "c", "xc", "l", "xl", "x", "ix", "v", "iv", "i" }; n = Math.Min(n, 3999); for (int k = 0; k < v.Length; k++) while (n >= v[k]) { o.Append(r[k]); n -= v[k]; } return up ? o.ToString().ToUpperInvariant() : o.ToString(); }
            if (kind.Contains("letter") || kind.Contains("alpha")) { string s = new string((char)('a' + (n - 1) % 26), Math.Min(20, (n - 1) / 26 + 1)); return up ? s.ToUpperInvariant() : s; }
            return kind == "decimalzero" && n < 10 ? "0" + n : n.ToString();
        }
    }

    /// <summary>The box of streams that Office files were until 2007.</summary>
    class Compound
    {
        readonly byte[] all; readonly int[] next, smallNext; readonly int sector, small, cutoff; readonly byte[] mini; readonly Dictionary<string, int[]> entries = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
        int I(long at) { return BitConverter.ToInt32(all, checked((int)at)); }
        public Compound(string path)
        {
            using (var f = Paper.Read(path)) { if (f.Length > 500L << 20) throw Paper.IsHuge(); all = new byte[f.Length]; int n = 0, r; while (n < all.Length && (r = f.Read(all, n, all.Length - n)) > 0) n += r; }
            if (all.Length < 512) throw new InvalidDataException(); sector = 1 << BitConverter.ToUInt16(all, 30); small = 1 << BitConverter.ToUInt16(all, 32); cutoff = I(56); if (sector != 512 && sector != 4096 || small != 64) throw new InvalidDataException();
            var fat = new List<int>(); for (int n = 0; n < 109; n++) { int s = I(76 + n * 4); if (s >= 0) fat.Add(s); }
            int more = I(68), guard = 0; while (more >= 0 && guard++ < 10000) { long at = At(more); for (int n = 0; n < sector / 4 - 1; n++) { int s = I(at + n * 4); if (s >= 0) fat.Add(s); } more = I(at + sector - 4); }
            next = new int[checked(fat.Count * (sector / 4))]; for (int k = 0; k < fat.Count; k++) { long at = At(fat[k]); for (int n = 0; n < sector / 4; n++) next[k * (sector / 4) + n] = at + n * 4 + 4 <= all.Length ? I(at + n * 4) : -2; }
            var dir = Chain(I(48), long.MaxValue); int root = -2; long rootSize = 0;
            for (int at = 0; at + 128 <= dir.Length; at += 128)
            {
                int len = BitConverter.ToUInt16(dir, at + 64), kind = dir[at + 66]; if (len < 2 || len > 64 || kind != 2 && kind != 5) continue; int start = BitConverter.ToInt32(dir, at + 116); long size = BitConverter.ToUInt32(dir, at + 120);
                if (kind == 5) { root = start; rootSize = size; } else { string name = Encoding.Unicode.GetString(dir, at, len - 2); if (!entries.ContainsKey(name)) entries[name] = new[] { start, (int)Math.Min(size, int.MaxValue) }; }
            }
            var sm = I(60) >= 0 ? Chain(I(60), long.MaxValue) : new byte[0]; smallNext = new int[sm.Length / 4]; Buffer.BlockCopy(sm, 0, smallNext, 0, smallNext.Length * 4); mini = root >= 0 ? Chain(root, rootSize) : new byte[0];
        }
        long At(int s) { long at = (s + 1L) * sector; if (at < 0 || at + 4 > all.Length) throw new InvalidDataException(); return at; }
        byte[] Chain(int s, long size) { var o = new MemoryStream(); int guard = 0; while (s >= 0 && s < next.Length && o.Length < size && guard++ <= next.Length) { long at = At(s); o.Write(all, (int)at, (int)Math.Min(sector, all.Length - at)); s = next[s]; } if (o.Length > size) o.SetLength(size); return o.ToArray(); }
        public bool Has(string name) { return entries.ContainsKey(name); }
        public byte[] Stream(string name)
        {
            int[] e; if (!entries.TryGetValue(name, out e)) return new byte[0]; if (e[1] >= cutoff) return Chain(e[0], e[1]);
            var o = new MemoryStream(); int s = e[0], guard = 0; while (s >= 0 && s < smallNext.Length && o.Length < e[1] && guard++ <= smallNext.Length) { if ((s + 1L) * small <= mini.Length) o.Write(mini, s * small, small); s = smallNext[s]; } if (o.Length > e[1]) o.SetLength(e[1]); return o.ToArray();
        }
    }
}
