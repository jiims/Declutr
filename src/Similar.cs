// Finds photos that look nearly the same, such as several shots of one moment, and the ones that are blurry or almost black. Everything is compared on this PC.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Declutr
{
    /// <summary>What one photo looks like, boiled down to a few numbers.</summary>
    class Looks
    {
        public ulong Across, Down; public int W, H, Sharp, Contrast; public byte[] Tint; public int Focus = Unknown, Bright; public byte[] Mini; public long Taken;      // Mini: see Moment. Taken: when the camera says it was taken, 0 if it doesn't. Focus: 0 to 1000, see Clear. Bright: how light the lightest parts are, 0 to 255. Across, Down: where it gets darker, on a tiny grid

        const int Unknown = -2;      // from a version before 1.0, which didn't measure this
        public bool Old { get { return Focus == Unknown || Mini == null; } }      // Mini is new in 1.1
        /// <summary>Set carefully: on sharp photos of all kinds, also with a soft background, the measure stays well above this.</summary>
        public bool Blurry { get { return Focus >= 0 && Focus < 410 && Math.Max(W, H) >= 600 && !Dark; } }
        public bool Dark { get { return Focus != Unknown && Bright < 60 && Math.Max(W, H) >= 600; } }

        /// <summary>How crisp the crispest parts are. A photo that is already soft hardly changes when it is blurred once more, and that is what is measured, so it doesn't matter what is on it. -1: nothing to go by.</summary>
        static int Clear(int[] g, int w, int h)
        {
            const int T = 48; int tw = w / T, th = h / T; if (tw == 0 || th == 0) return -1; var all = new long[2, tw * th]; var lost = new long[2, tw * th];
            for (int way = 0; way < 2; way++)
            {
                int step = way == 0 ? 1 : w, len = way == 0 ? w : h, lines = way == 0 ? h : w, jump = way == 0 ? w : 1;
                for (int l = 0; l < lines; l++)
                {
                    int at = l * jump, sum = 0; for (int k = -5; k < 4; k++) sum += g[at + Math.Max(0, k) * step];      // nine pixels wide, so everything is counted nine times
                    int soft = sum; for (int k = 0; k < len; k++)
                    {
                        sum += g[at + Math.Min(len - 1, k + 4) * step] - g[at + Math.Max(0, k - 5) * step]; if (k == 0) { soft = sum; continue; }
                        int d = Math.Abs(g[at + k * step] - g[at + (k - 1) * step]) * 9, s = Math.Abs(sum - soft); soft = sum; int x = way == 0 ? k : l, y = way == 0 ? l : k; if (x / T >= tw || y / T >= th) continue; int q = y / T * tw + x / T; all[way, q] += d; if (d > s) lost[way, q] += d - s;
                    }
                }
            }
            foreach (double least in new[] { 1.5, 0.5 })
            {
                var o = new List<double>(); for (int q = 0; q < tw * th; q++) { double a = all[0, q], b = all[1, q]; if (Math.Max(a, b) / (9.0 * T * T) > least) o.Add(Math.Min(a > 0 ? lost[0, q] / a : 0, b > 0 ? lost[1, q] / b : 0)); }
                if (o.Count >= (least > 1 ? 2 : 4)) { o.Sort(); return (int)(1000 * o[(int)((o.Count - 1) * 0.9)]); }
            }
            return -1;
        }

        public static Looks Of(string path)
        {
            int w, h; long taken; var b = Pictures.Decode(path, 480, out w, out h, out taken); if (b == null) return null;
            var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); int cw = c.PixelWidth, ch = c.PixelHeight; if (cw < 16 || ch < 16) return null;
            var px = new byte[cw * ch * 4]; c.CopyPixels(px, cw * 4, 0); var g = new int[cw * ch]; long sum = 0; double sq = 0; var tint = new long[12]; var tn = new int[4];
            for (int y = 0, n = 0; y < ch; y++) for (int x = 0; x < cw; x++, n++)
            {
                int o = n * 4, v = g[n] = (px[o] * 29 + px[o + 1] * 150 + px[o + 2] * 77) >> 8; sum += v; sq += v * v;
                int q = (y * 2 / ch) * 2 + x * 2 / cw; tint[q * 3] += px[o]; tint[q * 3 + 1] += px[o + 1]; tint[q * 3 + 2] += px[o + 2]; tn[q]++;
            }
            double mean = sum / (double)g.Length; var l = new Looks { W = w, H = h, Taken = taken, Mini = cw < Moment.N || ch < Moment.N ? new byte[0] : Moment.Pack(Small(g, cw, ch, Moment.N, Moment.N)), Contrast = (int)Math.Sqrt(Math.Max(0, sq / g.Length - mean * mean)), Tint = tint.Select((t, i) => (byte)(t / tn[i / 3])).ToArray() };
            long edge = 0; for (int y = 1; y < ch - 1; y++) for (int x = 1; x < cw - 1; x++) { int n = y * cw + x; edge += Math.Abs(4 * g[n] - g[n - 1] - g[n + 1] - g[n - cw] - g[n + cw]); }
            l.Sharp = (int)(edge * 10 / g.Length);
            l.Focus = Clear(g, cw, ch); var tones = new int[256]; foreach (int v in g) tones[v]++; for (int n = g.Length / 50; l.Bright < 255 - 1; l.Bright++) if ((n -= tones[255 - l.Bright]) < 0) break; l.Bright = 255 - l.Bright;
            var a = Small(g, cw, ch, 9, 8); var d = Small(g, cw, ch, 8, 9);
            for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) { if (a[y * 9 + x] > a[y * 9 + x + 1]) l.Across |= 1UL << (y * 8 + x); if (d[y * 8 + x] > d[y * 8 + 8 + x]) l.Down |= 1UL << (y * 8 + x); }
            return l;
        }
        static double[] Small(int[] g, int w, int h, int tw, int th)
        {
            var s = new double[tw * th]; var n = new int[tw * th]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int k = (y * th / h) * tw + x * tw / w; s[k] += g[y * w + x]; n[k]++; }
            for (int k = 0; k < s.Length; k++) s[k] /= n[k]; return s;
        }

        public override string ToString() { return string.Join(" ", Across.ToString("x"), Down.ToString("x"), W, H, Sharp, Contrast, BitConverter.ToString(Tint).Replace("-", ""), Focus, Bright, Taken, Mini == null ? "" : Convert.ToBase64String(Mini)); }
        public static Looks Read(string s)
        {
            var p = (s ?? "").Split(' '); if (p.Length != 7 && p.Length != 9 && p.Length != 11 || p[6].Length != 24) return null; var l = new Looks { Tint = new byte[12] };
            if (!ulong.TryParse(p[0], NumberStyles.HexNumber, null, out l.Across) || !ulong.TryParse(p[1], NumberStyles.HexNumber, null, out l.Down) || !int.TryParse(p[2], out l.W) || !int.TryParse(p[3], out l.H) || !int.TryParse(p[4], out l.Sharp) || !int.TryParse(p[5], out l.Contrast)) return null;
            for (int n = 0; n < 12; n++) if (!byte.TryParse(p[6].Substring(n * 2, 2), NumberStyles.HexNumber, null, out l.Tint[n])) return null; if (p.Length >= 9 && (!int.TryParse(p[7], out l.Focus) || !int.TryParse(p[8], out l.Bright))) return null;
            if (p.Length == 11) { if (!long.TryParse(p[9], out l.Taken)) return null; try { l.Mini = Convert.FromBase64String(p[10]); } catch (FormatException) { } if (l.Mini != null && l.Mini.Length != 0 && l.Mini.Length != 1 + Moment.N * Moment.N / 2) l.Mini = null; } return l;
        }

        static int Bits(ulong v) { v -= (v >> 1) & 0x5555555555555555; v = (v & 0x3333333333333333) + ((v >> 2) & 0x3333333333333333); return (int)((((v + (v >> 4)) & 0x0F0F0F0F0F0F0F0F) * 0x0101010101010101) >> 56); }
        public static int Apart(Looks a, Looks b) { return Bits(a.Across ^ b.Across) + Bits(a.Down ^ b.Down); }
        public static bool Shape(Looks a, Looks b) { if (a.W <= 0 || b.W <= 0) return true; double r = a.W / (double)a.H / (b.W / (double)b.H); return r <= 1.12 && r >= 0.89; }
        /// <summary>Strict for any two photos, a little looser for two taken within ten minutes of each other.</summary>
        public static bool Alike(Looks a, Looks b, bool close)
        {
            int most = close ? 24 : 10, d = Bits(a.Across ^ b.Across); if (d > most) return false; d += Bits(a.Down ^ b.Down); if (d > most) return false;
            if (!Shape(a, b)) return false;
            for (int n = 0; n < 12; n++) if (Math.Abs(a.Tint[n] - b.Tint[n]) > 30) return false; return true;
        }
    }

    class Similar
    {
        public List<List<Item>> Groups = new List<List<Item>>(); public List<Item> Blurry = new List<Item>(), Dark = new List<Item>(); public Dictionary<Item, int> Takes = new Dictionary<Item, int>(); public volatile bool Done, Stop, Front; public Copies After; int read, total;      // starts by itself after that check, or at once when its page is open (Front)
        public double Progress { get { return total == 0 ? 0 : read / (double)total; } }

        public void Start(List<Item> all, Store store)
        {
            var t = new Thread(() => { try { Run(all, store); } finally { Done = true; } }); t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal; t.Start();
        }
        public void Run(List<Item> all, Store store)
        {
            while (After != null && !After.Done && !Front && !Stop) Thread.Sleep(50);
            // Screenshots are left out: two pages of text look alike when they are this small.
            var photos = all.Where(i => i.Photo && !i.Screenshot && !i.Missing && i.Status != Status.Gone).OrderBy(i => i.Written).ThenBy(i => i.Path).ToList(); var looks = new Looks[photos.Count]; total = photos.Count; int at = -1;
            var hands = Enumerable.Range(0, Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2))).Select(n => new Thread(() =>
            {
                int k; while (!Stop)
                {
                    while (n > 0 && !Front && !Stop && Volatile.Read(ref at) < photos.Count) Thread.Sleep(50);      // one at a time until the page is open
                    if ((k = Interlocked.Increment(ref at)) >= photos.Count) break; Polite.Work(!Front); Pictures.Quiet = !Front;
                    var i = photos[k]; string known = store.Look(i); Looks l = Looks.Read(known);
                    if (known == null || l != null && l.Old) { try { l = Looks.Of(i.Path); } catch (Exception) { l = null; } store.SetLook(i, l == null ? "-" : l.ToString()); }      // a broken photo is only left out
                    looks[k] = l; Interlocked.Increment(ref read);
                }
            })).ToList();
            foreach (var h in hands) { h.IsBackground = true; h.Priority = ThreadPriority.BelowNormal; h.SetApartmentState(ApartmentState.STA); h.Start(); } foreach (var h in hands) h.Join();
            if (Stop) return; Func<Func<Looks, bool>, Func<Looks, int>, List<Item>> pick = (which, by) => Enumerable.Range(0, photos.Count).Where(n => looks[n] != null && which(looks[n])).OrderBy(n => by(looks[n])).Select(n => photos[n]).ToList();
            Blurry = pick(l => l.Blurry, l => l.Focus); Dark = pick(l => l.Dark, l => l.Bright); for (int n = 0; n < looks.Length; n++) if (looks[n] != null && looks[n].Contrast < 5) looks[n] = null;      // plain ones all look alike
            Takes.Clear(); Groups = Group(photos, looks, () => Stop, Takes);
        }

        /// <summary>First the takes: photos that are nearly the same as the take's first one. Then takes of the same moment go together, see Moment. The best photo comes first, and after it each take stays together. "takes" gets the take of every photo in a group.</summary>
        public static List<List<Item>> Group(List<Item> photos, Looks[] looks, Func<bool> stop, Dictionary<Item, int> takes = null)
        {
            Func<int, long> time = n => looks[n].Taken > 0 ? looks[n].Taken : photos[n].Written.Ticks; var k = Enumerable.Range(0, photos.Count).Where(n => looks[n] != null).OrderBy(time).ToArray(); var l = k.Select(n => looks[n]).ToArray(); var when = k.Select(time).ToArray(); var take = Enumerable.Repeat(-1, k.Length).ToArray(); var o = new List<List<Item>>();
            for (int a = 0; a < k.Length; a++)
            {
                if (take[a] >= 0) continue; if (stop()) return o; take[a] = a; Looks la = l[a]; long near = when[a] + Moment.Near;
                for (int b = a + 1; b < k.Length; b++) if (take[b] < 0 && Looks.Alike(la, l[b], when[b] <= near)) take[b] = a;
            }
            var moment = Moment.Join(l, when, take, stop); if (stop()) return o;
            foreach (var m in Enumerable.Range(0, k.Length).GroupBy(n => moment[n])) 
            {
                if (m.Count() < 2) continue; var best = m.OrderByDescending(n => photos[k[n]].Status == Status.Keep).ThenByDescending(n => (long)l[n].W * l[n].H).ThenByDescending(n => l[n].Sharp).ThenByDescending(n => photos[k[n]].Size).ToList(); var first = best.Select(n => take[n]).Distinct().ToList();
                o.Add(best.OrderBy(n => first.IndexOf(take[n])).Select(n => photos[k[n]]).ToList()); if (takes != null) foreach (int n in m) takes[photos[k[n]]] = take[n];
            }
            return o.OrderByDescending(g => g.Sum(i => i.Size) - g[0].Size).ToList();
        }
    }
}
