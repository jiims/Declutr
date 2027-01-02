// Tells whether two photos show the same scene, also when the camera or the people moved a little between them. Works on a picture of 32 by 32 dots, on this PC.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Declutr
{
    static class Moment
    {
        public const int N = 32; const int Far = 5; static readonly float[] Zooms = { 1, 0.9f, 1.11f };
        /// <summary>Photos further apart in time than this are never put together by their scene.</summary>
        public const long Near = TimeSpan.TicksPerMinute * 10;

        /// <summary>The small picture, packed: first how far apart its lightest and darkest dot are, then 16 shades, two dots to a byte.</summary>
        public static byte[] Pack(double[] s)
        {
            double lo = s.Min(), range = Math.Max(20, s.Max() - lo); var o = new byte[1 + N * N / 2]; o[0] = (byte)Math.Min(255, Math.Round(range));
            for (int n = 0; n < s.Length; n++) o[1 + n / 2] |= (byte)((int)Math.Round((s[n] - lo) / range * 15) << (n % 2 * 4)); return o;
        }

        /// <summary>Only the shapes, without slow changes from light to dark: otherwise every sky above every field looks the same. Three sizes, for a step closer or back.</summary>
        static float[][] Shapes(byte[] m)
        {
            var g = new float[N * N]; for (int n = 0; n < g.Length; n++) g[n] = ((m[1 + n / 2] >> (n % 2 * 4)) & 15) * m[0] / 15f;
            var k = Enumerable.Range(-9, 19).Select(d => (float)Math.Exp(-d * d / 18.0)).ToArray(); float all = k.Sum(); var a = new float[N * N]; var b = new float[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) for (int d = -9; d <= 9; d++) a[y * N + x] += g[y * N + Clip(x + d)] * k[d + 9] / all;
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) for (int d = -9; d <= 9; d++) b[y * N + x] += a[Clip(y + d) * N + x] * k[d + 9] / all;
            for (int n = 0; n < g.Length; n++) g[n] -= b[n];
            return Zooms.Select(z =>
            {
                if (z == 1) return g; var o = new float[N * N]; for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                {
                    float fx = (x - (1 - z) * N / 2) / z, fy = (y - (1 - z) * N / 2) / z; int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy); fx -= x0; fy -= y0;
                    o[y * N + x] = (g[Clip(y0) * N + Clip(x0)] * (1 - fx) + g[Clip(y0) * N + Clip(x0 + 1)] * fx) * (1 - fy) + (g[Clip(y0 + 1) * N + Clip(x0)] * (1 - fx) + g[Clip(y0 + 1) * N + Clip(x0 + 1)] * fx) * fy;
                }
                return o;
            }).ToArray();
        }
        static int Clip(int v) { return v < 0 ? 0 : v >= N ? N - 1 : v; }

        /// <summary>Slides one picture over the other to where they fit best, then counts how many of the pieces with something on them fit there. People who moved only spoil a few pieces.</summary>
        static bool Same(float[][] one, float[][] two)
        {
            var p = one[0]; float[] q = null; double best = -1; int bx = 0, by = 0;
            foreach (var t in two) for (int dy = -Far; dy <= Far; dy++) for (int dx = -Far; dx <= Far; dx++)
            {
                float pq = 0, pp = 0, qq = 0; int x0 = Math.Max(0, dx), x1 = N + Math.Min(0, dx), y1 = N + Math.Min(0, dy);
                for (int y = Math.Max(0, dy); y < y1; y++) { int i = y * N + x0, j = (y - dy) * N + x0 - dx, end = y * N + x1; for (; i < end; i++, j++) { float u = p[i], v = t[j]; pq += u * v; pp += u * u; qq += v * v; } }
                double fit = pq / Math.Sqrt((double)pp * qq + 1e-9); if (fit > best) { best = fit; q = t; bx = dx; by = dy; }
            }
            if (best < 0.55) return false; int seen = 0, good = 0;
            for (int y = Math.Max(0, by); y + 6 <= N + Math.Min(0, by); y += 4) for (int x = Math.Max(0, bx); x + 6 <= N + Math.Min(0, bx); x += 4)
            {
                double u = 0, v = 0, uu = 0, vv = 0, uv = 0; for (int j = y; j < y + 6; j++) for (int i = x; i < x + 6; i++) { double a = p[j * N + i], b = q[(j - by) * N + i - bx]; u += a; v += b; uu += a * a; vv += b * b; uv += a * b; }
                uu -= u * u / 36; vv -= v * v / 36; uv -= u * v / 36; if (Math.Max(uu, vv) < 36 * 9) continue; seen++; if (uv > 0.6 * Math.Sqrt(uu * vv + 1e-9)) good++;
            }
            return seen >= 4 && good >= 0.4 * seen;
        }
        public static bool Same(Looks a, Looks b) { return Maybe(a, b) && Same(Shapes(a.Mini), Shapes(b.Mini)); }      // for the tests
        /// <summary>Rules most pairs out at once.</summary>
        static bool Maybe(Looks a, Looks b)
        {
            if (a.Mini == null || b.Mini == null || a.Mini.Length == 0 || b.Mini.Length == 0) return false; for (int n = 0; n < 12; n++) if (Math.Abs(a.Tint[n] - b.Tint[n]) > 45) return false;
            return Looks.Shape(a, b) && Looks.Apart(a, b) <= 52;
        }

        /// <summary>Puts takes together that show the same moment. "l" and "when" are in order of time, "take" says which take a photo is in. A take only joins when it is the same scene as at least half of the photos there, so a slow walk through a street doesn't end up as one group.</summary>
        public static int[] Join(Looks[] l, long[] when, int[] take, Func<bool> stop)
        {
            var shapes = new Dictionary<int, float[][]>(); Func<int, float[][]> of = n => { float[][] s; if (!shapes.TryGetValue(n, out s)) { if (shapes.Count > 2000) shapes.Clear(); shapes[n] = s = Shapes(l[n].Mini); } return s; };
            Func<int, int, bool> same = (a, b) => Math.Abs(when[a] - when[b]) <= Near && Maybe(l[a], l[b]) && Same(of(a), of(b)); var links = new Dictionary<int, HashSet<int>>();
            for (int a = 0; a < l.Length; a++)
            {
                if (stop()) return take; int tries = 0; HashSet<int> mine = null; for (int b = a + 1; b < l.Length && when[b] - when[a] <= Near && tries < 24; b++)
                {
                    if (take[a] == take[b] || mine != null && mine.Contains(take[b]) || !Maybe(l[a], l[b])) continue; tries++; if (!Same(of(a), of(b))) continue;
                    foreach (var e in new[] { new[] { take[a], take[b] }, new[] { take[b], take[a] } }) { HashSet<int> h; if (!links.TryGetValue(e[0], out h)) links[e[0]] = h = new HashSet<int>(); h.Add(e[1]); } mine = links[take[a]];
                }
            }
            if (links.Count == 0) return take;
            var photos = Enumerable.Range(0, l.Length).GroupBy(n => take[n]).ToDictionary(g => g.Key, g => g.ToList()); var into = new Dictionary<int, int>(); var all = new Dictionary<int, List<int>>();
            foreach (int t in take.Distinct())
            {
                if (stop()) return take; into[t] = t; all[t] = photos[t]; HashSet<int> to; if (!links.TryGetValue(t, out to)) continue; int best = -1; double most = 0;
                foreach (int m in to.Where(into.ContainsKey).Select(x => into[x]).Distinct())
                {
                    int good = 0, seen = 0; foreach (int a in Some(photos[t], 3)) foreach (int b in Some(all[m].OrderBy(n => Math.Abs(when[n] - when[a])).Take(12).ToList(), 6)) { seen++; if (same(a, b)) good++; }
                    if (good * 2 >= seen && good / (double)seen > most) { most = good / (double)seen; best = m; }
                }
                if (best >= 0) { into[t] = best; all[best] = all[best].Concat(photos[t]).ToList(); all.Remove(t); }
            }
            return take.Select(t => into[t]).ToArray();
        }
        /// <summary>A few, spread evenly.</summary>
        static IEnumerable<int> Some(List<int> l, int most) { return l.Count <= most ? l : Enumerable.Range(0, most).Select(n => l[n * (l.Count - 1) / (most - 1)]); }
    }
}
