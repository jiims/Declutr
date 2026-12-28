// Cuts a piece out of an MP4 or MOV file. Picture and sound are copied as they are, so nothing gets worse; only the file's index is written anew.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Declutr
{
    /// <summary>These files are made of boxes: a size, a name, and what is in it, which can be more boxes.</summary>
    class Box
    {
        public string Kind; public byte[] Data; public List<Box> Kids;
        static readonly HashSet<string> Holders = new HashSet<string> { "moov", "trak", "mdia", "minf", "stbl", "edts" };
        public static Box Read(string kind, byte[] b, int at, int end, int deep = 0)
        {
            var x = new Box { Kind = kind }; if (!Holders.Contains(kind) || deep > 8) { x.Data = new byte[end - at]; Buffer.BlockCopy(b, at, x.Data, 0, end - at); return x; }
            x.Kids = new List<Box>();
            while (at + 8 <= end)
            {
                long size = Num(b, at, 4), head = 8; string k = Encoding.GetEncoding(28591).GetString(b, at + 4, 4); if (size == 1 && at + 16 <= end) { size = Num(b, at + 8, 8); head = 16; } else if (size == 0) size = end - at;
                if (size < head || size > end - at) throw new CantCut("Its index is damaged"); x.Kids.Add(Read(k, b, (int)(at + head), (int)(at + size), deep + 1)); at += (int)size;
            }
            return x;
        }
        public Box this[string kind] { get { return Kids == null ? null : Kids.FirstOrDefault(k => k.Kind == kind); } }
        public Box Need(string kind) { var k = this[kind]; if (k == null) throw new CantCut("Its index is not complete"); return k; }
        public long Size { get { return 8 + (Kids == null ? Data.Length : Kids.Sum(k => k.Size)); } }
        public void Write(Stream s) { Put(s, Size, 4); s.Write(Encoding.GetEncoding(28591).GetBytes(Kind), 0, 4); if (Kids == null) s.Write(Data, 0, Data.Length); else foreach (var k in Kids) k.Write(s); }
        public static long Num(byte[] b, int at, int n) { if (at < 0 || at + n > b.Length) throw new CantCut("Its index is damaged"); ulong v = 0; for (int k = 0; k < n; k++) v = v << 8 | b[at + k]; return (long)v; }
        public static void Put(Stream s, long v, int n) { for (int k = n - 1; k >= 0; k--) s.WriteByte((byte)(v >> (8 * k))); }
        public static void Put(byte[] b, int at, long v, int n) { for (int k = n - 1; k >= 0; k--) b[at++] = (byte)(v >> (8 * k)); }
    }
    class CantCut : Exception { public CantCut(string why) : base(why) { } }

    /// <summary>One picture, sound or other track, with where each of its samples is and when it plays.</summary>
    class Track
    {
        public Box Trak, Table; public string Kind; public int Count; public double Scale;
        int[] sizes, late; long[] start; bool[] key; long end; int[] first, kind; long[] place;      // late: how much later than its turn a picture is shown. first: the first sample of each chunk
        public long Empty, From;      // from the edit list: a wait before the track starts (in movie time), and where in the track it starts
        int lateKind;

        public Track(Box trak)
        {
            Trak = trak; var mdia = trak.Need("mdia"); Table = mdia.Need("minf").Need("stbl"); Kind = Encoding.ASCII.GetString(mdia.Need("hdlr").Data, 8, 4); var h = mdia.Need("mdhd").Data; Scale = Box.Num(h, h[0] == 1 ? 20 : 12, 4); if (Scale <= 0) throw new CantCut("Its index is damaged");
            var sd = Table.Need("stsd").Data; for (int at = 8; at + 8 <= sd.Length; ) { long n = Box.Num(sd, at, 4); string k = Encoding.ASCII.GetString(sd, at + 4, 4); if (k == "encv" || k == "enca") throw new CantCut("It is copy protected"); if (n < 8) break; at += (int)Math.Min(n, sd.Length); }
            var dinf = mdia["minf"]["dinf"]; if (dinf != null) { var d = dinf.Data; for (int at = 16; at + 12 <= d.Length; ) { long n = Box.Num(d, at, 4); if ((d[at + 11] & 1) == 0) throw new CantCut("Part of it is in another file"); if (n < 12) break; at += (int)Math.Min(n, d.Length); } }
            var z = (Table["stsz"] ?? Table.Need("stz2")); var b = z.Data; long all = Box.Num(b, 8, 4); if (all > 30000000) throw new CantCut("It has too many parts"); Count = (int)all; sizes = new int[Count];
            if (z.Kind == "stz2") { int bits = b[7]; for (int n = 0; n < Count; n++) sizes[n] = bits == 4 ? (n % 2 == 0 ? b[12 + n / 2] >> 4 : b[12 + n / 2] & 15) : (int)Box.Num(b, 12 + n * bits / 8, bits / 8); }
            else { int one = (int)Box.Num(b, 4, 4); if (one == 1 && Kind == "soun") throw new CantCut("Its sound is stored in an old way"); for (int n = 0; n < Count; n++) sizes[n] = one != 0 ? one : (int)Box.Num(b, 12 + n * 4, 4); }
            start = new long[Count]; b = Table.Need("stts").Data; int i = 0; long t = 0; for (int k = 0, m = (int)Box.Num(b, 4, 4); k < m; k++) { long n = Box.Num(b, 8 + k * 8, 4), d = Box.Num(b, 12 + k * 8, 4); while (n-- > 0 && i < Count) { start[i++] = t; t += d; } } if (i < Count) throw new CantCut("Its index is damaged"); end = t;
            var c = Table["ctts"]; if (c != null) { late = new int[Count]; b = c.Data; lateKind = b[0]; i = 0; for (int k = 0, m = (int)Box.Num(b, 4, 4); k < m; k++) { long n = Box.Num(b, 8 + k * 8, 4); int d = (int)Box.Num(b, 12 + k * 8, 4); while (n-- > 0 && i < Count) late[i++] = d; } }
            var s = Table["stss"]; if (s != null) { key = new bool[Count]; b = s.Data; for (int k = 0, m = (int)Box.Num(b, 4, 4); k < m; k++) { long n = Box.Num(b, 8 + k * 4, 4); if (n > 0 && n <= Count) key[n - 1] = true; } }
            var o = Table["stco"] ?? Table.Need("co64"); int wide = o.Kind == "co64" ? 8 : 4; b = o.Data; int chunks = (int)Box.Num(b, 4, 4); place = new long[chunks]; for (int k = 0; k < chunks; k++) place[k] = Box.Num(b, 8 + k * wide, wide);
            first = new int[chunks + 1]; kind = new int[chunks]; b = Table.Need("stsc").Data; int runs = (int)Box.Num(b, 4, 4); i = 0; for (int k = 0; k < runs; k++) { int from = (int)Box.Num(b, 8 + k * 12, 4) - 1, to = k + 1 < runs ? (int)Box.Num(b, 20 + k * 12, 4) - 1 : chunks; for (int q = Math.Max(0, from); q < to && q < chunks; q++) { first[q] = i; kind[q] = (int)Box.Num(b, 16 + k * 12, 4); i = (int)Math.Min(Count, i + Box.Num(b, 12 + k * 12, 4)); } } if (i < Count) throw new CantCut("Its index is damaged"); first[chunks] = Count;
            var e = trak["edts"]; e = e == null ? null : e["elst"];
            if (e != null) { b = e.Data; int w = b[0] == 1 ? 8 : 4, m = (int)Box.Num(b, 4, 4), at = 8, real = 0; for (int k = 0; k < m; k++, at += 2 * w + 4) { long len = Box.Num(b, at, w), from = w == 8 ? Box.Num(b, at + w, 8) : (int)Box.Num(b, at + w, 4); if (from == -1 && real == 0) Empty += len; else { if (++real > 1 || Box.Num(b, at + 2 * w, 4) != 0x10000) throw new CantCut("It was edited before, in a way that can't be cut again here"); From = from; } } }
        }
        long Shown(int n) { return start[n] + (late == null ? 0 : late[n]); }

        public struct Piece { public long At, Length; public Track Of; public int Chunk; }
        int a, z2; List<int> mine; long[] now; long wait, begin, lasts;
        /// <summary>Picks the samples between two times, in seconds. False if there are none.</summary>
        public bool Pick(double from, double to, double movie, List<Piece> pieces)
        {
            double off = Empty / movie; wait = from < off ? (long)Math.Round((off - from) * movie) : 0; long f = From + (long)Math.Round(Math.Max(0, from - off) * Scale), t = From + (long)Math.Round((to - off) * Scale); if (Count == 0 || t <= f || f >= end + (late == null ? 0 : late.Max())) return false;
            a = 0; for (int n = 0; n < Count && start[n] <= f; n++) if ((key == null || key[n]) && Shown(n) <= f) a = n;      // a picture can only be drawn from the last full one before it
            z2 = a; for (int n = a; n < Count && (start[n] < t || late != null && lateKind == 1 && start[n] < t + Scale); n++) if (Shown(n) < t) z2 = n;
            if (Shown(a) >= t) return false; begin = f - start[a]; lasts = (long)Math.Round((Math.Min(t, Math.Max(f + 1, end + (late == null ? 0 : (long)late[Count - 1]))) - f) / Scale * movie);
            mine = new List<int>(); for (int q = 0; q < place.Length; q++)
            {
                int s = Math.Max(first[q], a), e = Math.Min(first[q + 1], z2 + 1); if (s >= e) continue; long at = place[q], len = 0; for (int n = first[q]; n < s; n++) at += sizes[n]; for (int n = s; n < e; n++) len += sizes[n];
                pieces.Add(new Piece { At = at, Length = len, Of = this, Chunk = mine.Count }); mine.Add(q);
            }
            now = new long[mine.Count]; return true;
        }
        /// <summary>When the full pictures are shown, in seconds. The ones between them only hold what changed.</summary>
        public double[] Full(double movie) { double off = Empty / movie; return Enumerable.Range(0, Count).Where(n => key == null || key[n]).Select(n => Math.Max(0, off + (Shown(n) - From) / Scale)).OrderBy(t => t).ToArray(); }
        public void Place(int chunk, long at) { now[chunk] = at; }
        public double Seconds { get { return Count == 0 ? 0 : end / Scale; } }

        static Box Made(string kind, int version, Action<Stream> fill) { var m = new MemoryStream(); Box.Put(m, (long)version << 24, 4); fill(m); return new Box { Kind = kind, Data = m.ToArray() }; }
        static Box Runs(string kind, int version, int from, int to, Func<int, long> of)
        {
            var m = new MemoryStream(); int runs = 0; for (int n = from; n <= to; ) { long v = of(n); int k = n; while (k <= to && of(k) == v) k++; Box.Put(m, k - n, 4); Box.Put(m, v, 4); runs++; n = k; } return Made(kind, version, s => { Box.Put(s, runs, 4); m.WriteTo(s); });
        }
        /// <summary>Writes the new index of this track. Returns how long it plays, in movie time.</summary>
        public long Rewrite(bool wide)
        {
            Func<int, long> length = n => (n + 1 < Count ? start[n + 1] : end) - start[n]; var kids = Table.Kids; var drop = new HashSet<string> { "stts", "ctts", "cslg", "stss", "stps", "stsz", "stz2", "stsc", "stco", "co64", "sdtp", "sbgp", "sgpd", "subs", "saiz", "saio", "padb", "stdp" }; kids.RemoveAll(k => drop.Contains(k.Kind));
            kids.Add(Runs("stts", 0, a, z2, length)); if (late != null) kids.Add(Runs("ctts", lateKind, a, z2, n => late[n]));
            if (key != null) { var k = Enumerable.Range(a, z2 - a + 1).Where(n => key[n]).ToList(); kids.Add(Made("stss", 0, s => { Box.Put(s, k.Count, 4); foreach (int n in k) Box.Put(s, n - a + 1, 4); })); }
            kids.Add(Made("stsz", 0, s => { Box.Put(s, 0, 4); Box.Put(s, z2 - a + 1, 4); for (int n = a; n <= z2; n++) Box.Put(s, sizes[n], 4); }));
            kids.Add(Made("stsc", 0, s => { Box.Put(s, mine.Count, 4); for (int n = 0; n < mine.Count; n++) { int q = mine[n]; Box.Put(s, n + 1, 4); Box.Put(s, Math.Min(first[q + 1], z2 + 1) - Math.Max(first[q], a), 4); Box.Put(s, kind[q], 4); } }));
            kids.Add(Made(wide ? "co64" : "stco", 0, s => { Box.Put(s, now.Length, 4); foreach (long at in now) Box.Put(s, at, wide ? 8 : 4); }));
            var h = Trak["mdia"]["mdhd"].Data; Box.Put(h, h[0] == 1 ? 24 : 16, Enumerable.Range(a, z2 - a + 1).Sum(length), h[0] == 1 ? 8 : 4); h = Trak.Need("tkhd").Data; Box.Put(h, h[0] == 1 ? 28 : 20, wait + lasts, h[0] == 1 ? 8 : 4);
            Trak.Kids.RemoveAll(k => k.Kind == "edts"); var list = Made("elst", 0, s => { Box.Put(s, wait > 0 ? 2 : 1, 4); if (wait > 0) { Box.Put(s, wait, 4); Box.Put(s, -1, 4); Box.Put(s, 0x10000, 4); } Box.Put(s, lasts, 4); Box.Put(s, begin, 4); Box.Put(s, 0x10000, 4); });
            Trak.Kids.Insert(Trak.Kids.FindIndex(k => k.Kind == "tkhd") + 1, new Box { Kind = "edts", Kids = new List<Box> { list } }); return wait + lasts;
        }
    }

    static class Cutter
    {
        public static bool Kind(Item i) { string e = Path.GetExtension(i.Path).ToLowerInvariant(); return e == ".mp4" || e == ".mov" || e == ".m4v" || e == ".3gp"; }

        static Box Index(Stream f, out byte[] type, out byte[] about)
        {
            Box moov = null; type = about = null; var h = new byte[16];
            for (long at = 0; at + 8 <= f.Length; )
            {
                f.Position = at; Array.Clear(h, 0, 16); f.Read(h, 0, 16); long size = Box.Num(h, 0, 4), head = 8; string k = Encoding.ASCII.GetString(h, 4, 4); if (size == 1) { size = Box.Num(h, 8, 8); head = 16; } else if (size == 0) size = f.Length - at; if (size < head || size > f.Length - at) break;
                if (k == "moof") throw new CantCut("It is stored in separate parts"); bool words = k == "uuid" && size < 16 << 20;
                if (k == "ftyp" && size < 4096 || k == "moov" || words)
                {
                    if (size > 400 << 20) throw new CantCut("Its index is too big"); var b = new byte[size]; f.Position = at; for (int n = 0; n < b.Length; ) { int g = f.Read(b, n, b.Length - n); if (g <= 0) throw new CantCut("It is damaged"); n += g; }
                    if (k == "ftyp") type = b; else if (k == "moov") moov = Box.Read("moov", b, (int)head, b.Length); else if (b.Length > 24 && b[8] == 0xBE && b[9] == 0x7A && b[10] == 0xCF && b[11] == 0xCB) about = b;      // the description some cameras add
                }
                at += size;
            }
            if (moov == null) throw new CantCut("It has no index"); if (moov["mvex"] != null) throw new CantCut("It is stored in separate parts"); if (moov["cmov"] != null) throw new CantCut("Its index is packed"); return moov;
        }

        /// <summary>Where a clip can start: at a full picture. Not every player can start between two of them, and then the sound would be ahead.</summary>
        public static double[] Starts(string path) { using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) { byte[] a, b; var moov = Index(f, out a, out b); double movie = Movie(moov); return Film(moov.Kids.Where(k => k.Kind == "trak").Select(k => new Track(k))).Full(movie); } }
        public static double Snap(double[] starts, double at) { double best = starts.Length == 0 ? 0 : starts[0]; foreach (double s in starts) { if (s > at + 0.1) break; best = s; } return best; }
        static Track Film(IEnumerable<Track> all) { var t = all.FirstOrDefault(x => x.Kind == "vide" && x.Count > 1); if (t == null) throw new CantCut("There is no picture in it"); return t; }
        static double Movie(Box moov) { var h = moov.Need("mvhd").Data; double m = Box.Num(h, h[0] == 1 ? 20 : 12, 4); if (m <= 0) throw new CantCut("Its index is damaged"); return m; }

        /// <summary>Writes the piece between two times to a new file. "from" becomes the full picture it starts with. False if it was stopped.</summary>
        public static bool Cut(string path, string to, ref double from, double until, Action<double> part, Func<bool> stop)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
            {
                byte[] type, about; var moov = Index(f, out type, out about); var head = moov.Need("mvhd").Data; double movie = Movie(moov);
                var pieces = new List<Track.Piece>(); var tracks = new List<Track>();
                var had = moov.Kids.Where(k => k.Kind == "trak").Select(k => new Track(k)).ToList(); from = Snap(Film(had).Full(movie), from); foreach (var t in had) if (t.Pick(from, until, movie, pieces)) tracks.Add(t); else moov.Kids.Remove(t.Trak);
                if (!tracks.Any(t => t.Kind == "vide")) throw new CantCut("There is no picture in that part");
                pieces = pieces.OrderBy(p => p.At).ToList(); long all = pieces.Sum(p => p.Length); if (pieces.Any(p => p.At < 0 || p.At + p.Length > f.Length)) throw new CantCut("It is damaged"); bool wide = all > 4000000000L;
                long length = 0; foreach (var t in tracks) length = Math.Max(length, t.Rewrite(wide)); Box.Put(head, head[0] == 1 ? 24 : 16, length, head[0] == 1 ? 8 : 4);
                long at = (type == null ? 0 : type.Length) + (about == null ? 0 : about.Length) + moov.Size + 16; foreach (var p in pieces) { p.Of.Place(p.Chunk, at); at += p.Length; } foreach (var t in tracks) t.Rewrite(wide);
                using (var o = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                {
                    if (type != null) o.Write(type, 0, type.Length); if (about != null) o.Write(about, 0, about.Length); using (var m = new MemoryStream()) { moov.Write(m); m.WriteTo(o); } Box.Put(o, 1, 4); o.Write(Encoding.ASCII.GetBytes("mdat"), 0, 4); Box.Put(o, all + 16, 8);
                    var b = new byte[1 << 20]; long done = 0; foreach (var p in pieces) { f.Position = p.At; for (long left = p.Length; left > 0; ) { if (stop()) return false; int g = f.Read(b, 0, (int)Math.Min(left, b.Length)); if (g <= 0) throw new CantCut("It is damaged"); o.Write(b, 0, g); left -= g; done += g; part(done / (double)all); } }
                    o.Flush(true);
                }
                return true;
            }
        }
        /// <summary>Reads a new clip again from the start: whole, with a picture, and as long as asked.</summary>
        public static bool Good(string path, double seconds)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                byte[] a, b; var moov = Index(f, out a, out b); var h = moov.Need("mvhd").Data; double s = Box.Num(h, h[0] == 1 ? 24 : 16, h[0] == 1 ? 8 : 4) / (double)Box.Num(h, h[0] == 1 ? 20 : 12, 4); var pieces = new List<Track.Piece>(); bool film = false;
                foreach (var t in moov.Kids.Where(k => k.Kind == "trak").Select(k => new Track(k))) { if (t.Kind == "vide" && t.Count > 0) film = true; t.Pick(0, 1e9, Box.Num(h, h[0] == 1 ? 20 : 12, 4), pieces); } return film && Math.Abs(s - seconds) < 0.5 && pieces.All(p => p.At > 0 && p.At + p.Length <= f.Length);
            }
        }
    }
}
