import CoreGraphics
import Foundation

/// What went wrong with a photo.
public enum Flaw: String, Sendable { case blurry = "Blurry", dark = "Very dark" }

/// What one photo looks like, boiled down to a few numbers.
public struct Looks: Equatable, Sendable {
    static let version = "2", side = 1024
    /// Where it gets darker, on a tiny grid.
    var across: UInt64 = 0, down: UInt64 = 0
    var w = 0, h = 0, sharp = 0, contrast = 0
    var tint = SIMD16<Int16>()
    /// How soft the sharpest parts are, from 0 to 100: side to side, and up and down. -1 if there is too little in it to tell.
    var softX = -1, softY = -1
    /// In how much of the photo that could be measured both ways, from 0 to 100.
    var wide = 0
    /// Its brightest dots, and its brightest part, from 0 to 255.
    var dots = 255, part = 255

    static func of(_ path: String) -> Looks? {
        guard let i = Photo.small(path, side) else { return nil }; let real = Photo.pixels(path) ?? (i.width, i.height); return of(i, real.0, real.1)
    }
    static func of(_ i: CGImage, _ rw: Int, _ rh: Int) -> Looks? {
        let w = i.width, h = i.height; if w < 16 || h < 16 { return nil }
        guard let c = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.noneSkipFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue) else { return nil }
        c.setFillColor(CGColor(gray: 1, alpha: 1)); c.fill(CGRect(x: 0, y: 0, width: w, height: h)); c.draw(i, in: CGRect(x: 0, y: 0, width: w, height: h))
        let px = c.data!.assumingMemoryBound(to: UInt8.self); var l = Looks(); l.w = rw; l.h = rh
        var g = [Int32](repeating: 0, count: w * h), sum = 0, sq = 0, tint = [Int](repeating: 0, count: 12), tn = [Int](repeating: 0, count: 4), much = [Int](repeating: 0, count: 256)
        for y in 0..<h { for x in 0..<w {
            let o = (y * w + x) * 4, b = Int(px[o]), gr = Int(px[o + 1]), r = Int(px[o + 2]), v = (b * 29 + gr * 150 + r * 77) >> 8, q = (y * 2 / h) * 2 + x * 2 / w
            g[y * w + x] = Int32(v); sum += v; sq += v * v; much[v] += 1; tint[q * 3] += b; tint[q * 3 + 1] += gr; tint[q * 3 + 2] += r; tn[q] += 1
        } }
        let n = w * h, mean = Double(sum) / Double(n); l.contrast = Int(max(0, Double(sq) / Double(n) - mean * mean).squareRoot()); for k in 0..<12 { l.tint[k] = Int16(tint[k] / tn[k / 3]) }
        var edge = 0; g.withUnsafeBufferPointer { g in for y in 1..<(h - 1) { for x in 1..<(w - 1) { let k = y * w + x; edge += Int(abs(4 * g[k] - g[k - 1] - g[k + 1] - g[k - w] - g[k + w])) } } }; l.sharp = edge * 10 / n
        let a = small(g, w, h, 9, 8), d = small(g, w, h, 8, 9); for y in 0..<8 { for x in 0..<8 { if a[y * 9 + x] > a[y * 9 + x + 1] { l.across |= 1 << UInt64(y * 8 + x) }; if d[y * 8 + x] > d[y * 8 + 8 + x] { l.down |= 1 << UInt64(y * 8 + x) } } }
        var left = n / 2000; l.dots = 0; for v in stride(from: 255, through: 0, by: -1) { left -= much[v]; if left < 0 { l.dots = v; break } }
        l.part = Int(small(g, w, h, 12, 12).max() ?? 255)
        if max(w, h) >= 640 { let a = soft(g, w, h, 1), b = soft(g, w, h, w); l.softX = a.0; l.softY = b.0; l.wide = min(a.1, b.1) }      // a small picture always looks a little soft
        return l
    }
    static func small(_ g: [Int32], _ w: Int, _ h: Int, _ tw: Int, _ th: Int) -> [Double] {
        var s = [Double](repeating: 0, count: tw * th), n = [Double](repeating: 0, count: tw * th); for y in 0..<h { let r = (y * th / h) * tw; for x in 0..<w { let k = r + x * tw / w; s[k] += Double(g[y * w + x]); n[k] += 1 } }
        return zip(s, n).map { $0 / max(1, $1) }
    }

    /// Blurs the photo a little more and sees how much that changes. A sharp edge changes a lot, one that was soft already hardly does.
    /// Measured in small squares, and only the sharpest few count, so that a soft background behind something sharp is fine.
    static func soft(_ g: [Int32], _ w: Int, _ h: Int, _ step: Int) -> (Int, Int) {
        let block = 48, bw = w / block, bh = h / block; if bw < 4 || bh < 4 { return (-1, 0) }
        var all = [Double](repeating: 0, count: bw * bh), lost = all
        g.withUnsafeBufferPointer { g in
            for y in 5..<min(h - 5, bh * block) { for x in 5..<min(w - 5, bw * block) {
                let k = y * w + x, d = abs(g[k] - g[k - step]), e = abs(g[k + 4 * step] - g[k - 5 * step])      // e: nine times the difference after blurring over nine dots
                let b = (y / block) * bw + x / block; all[b] += Double(d); let v = Double(d) - Double(e) / 9; if v > 0 { lost[b] += v }
            } }
        }
        // Squares with hardly anything in them, such as sky, only show the grain of the camera.
        let flat = 1.1 * Double(block * block); let seen = all.indices.filter { all[$0] > flat }.map { 1 - lost[$0] / all[$0] }.sorted()
        let wide = seen.count * 100 / (bw * bh); if seen.count < max(6, bw * bh / 25) { return (-1, wide) }; let few = seen.prefix(max(3, seen.count / 20)); return (Int((few.reduce(0, +) / Double(few.count) * 100).rounded()), wide)
    }

    /// Careful: a photo is only named if it is plain to see. Lights in the night make a photo dark, but not a failed one.
    public var flaw: Flaw? {
        if dots < 60 && part < 40 { return .dark }
        if part < 50 || contrast < 12 || softX < 0 && softY < 0 { return nil }
        if softX < 0 || softY < 0 { return max(softX, softY) >= Self.blurry + 8 ? .blurry : nil }
        return min(softX, softY) >= Self.blurry || max(softX, softY) >= Self.blurry + 8 && wide >= 7 ? .blurry : nil      // or the camera moved, which only blurs one way
    }
    static let blurry = 62

    public var text: String { ([Self.version, String(across, radix: 16), String(down, radix: 16)] + [w, h, sharp, contrast, softX, softY, dots, part, wide].map(String.init) + [(0..<12).map { String(tint[$0]) }.joined(separator: ",")]).joined(separator: " ") }
    public init?(_ s: String) {
        let p = s.split(separator: " "); guard p.count == 13, p[0] == Self.version, let a = UInt64(p[1], radix: 16), let d = UInt64(p[2], radix: 16) else { return nil }
        let n = p[3..<12].compactMap { Int($0) }, t = p[12].split(separator: ",").compactMap { Int16($0) }; if n.count != 9 || t.count != 12 { return nil }
        across = a; down = d; w = n[0]; h = n[1]; sharp = n[2]; contrast = n[3]; softX = n[4]; softY = n[5]; dots = n[6]; part = n[7]; wide = n[8]; for k in 0..<12 { tint[k] = t[k] }
    }
    init() {}

    /// Strict for any two photos, a little looser for two taken within ten minutes of each other.
    static func alike(_ a: Looks, _ b: Looks, close: Bool) -> Bool {
        let most = close ? 24 : 10; var d = (a.across ^ b.across).nonzeroBitCount; if d > most { return false }; d += (a.down ^ b.down).nonzeroBitCount; if d > most { return false }
        if a.w > 0, b.w > 0 { let r = Double(a.w) / Double(a.h) / (Double(b.w) / Double(b.h)); if r > 1.12 || r < 0.89 { return false } }
        for n in 0..<12 where abs(a.tint[n] - b.tint[n]) > 30 { return false }; return true
    }
}

/// Looks at every photo once, and finds those that look nearly the same, and those that went wrong. What it finds out about a photo is remembered.
/// Starts by itself after the check for copies, or at once when one of its pages is open (`front`).
public final class Similar: @unchecked Sendable {
    struct State { var groups: [[Item]] = [], bad: [(Item, Flaw)] = [], done = false, stop = false, front = false, read = 0, total = 0, at = -1 }
    private let state = Shared(State()); public var after: Copies?
    public init() {}
    public var groups: [[Item]] { state.with { $0.groups } }
    public var bad: [(Item, Flaw)] { state.with { $0.bad } }
    public var done: Bool { state.with { $0.done } }
    public var stop: Bool { get { state.with { $0.stop } } set { state.with { $0.stop = newValue } } }
    public var front: Bool { get { state.with { $0.front } } set { state.with { $0.front = newValue } } }
    public var progress: Double { state.with { $0.total == 0 ? 0 : Double($0.read) / Double($0.total) } }

    public func start(_ all: [Item], _ store: Store) {
        let list = Self.fit(all), kept = Set(all.filter { $0.status == .keep }), t = Thread { self.run(list, kept, store); self.state.with { $0.done = true } }; t.qualityOfService = .utility; t.start()
    }
    // Screenshots are left out: two pages of text look alike when they are this small.
    static func fit(_ all: [Item]) -> [Item] { all.filter { $0.kind == .photo && !$0.screenshot && !$0.missing && $0.status != .gone }.sorted { $0.written != $1.written ? $0.written < $1.written : $0.path < $1.path } }
    public func run(_ all: [Item], _ store: Store) { run(Self.fit(all), Set(all.filter { $0.status == .keep }), store) }

    private func run(_ photos: [Item], _ kept: Set<Item>, _ store: Store) {
        while let a = after, !a.done, !front, !stop { Thread.sleep(forTimeInterval: 0.05) }
        state.with { $0.total = photos.count }; let looks = Shared([Looks?](repeating: nil, count: photos.count)), hands = DispatchGroup()
        for n in 0..<max(1, min(4, ProcessInfo.processInfo.activeProcessorCount / 2)) {
            hands.enter(); let t = Thread { defer { hands.leave() }
                while !self.stop {
                    if n > 0, !self.front { if self.state.with({ $0.at }) >= photos.count { return }; Thread.sleep(forTimeInterval: 0.05); continue }      // one at a time until the page is open
                    let k = self.state.with { s in s.at += 1; return s.at }; if k >= photos.count { return }
                    Polite.work(!self.front); let i = photos[k], known = store.look(i); var l = known.flatMap(Looks.init)
                    if l == nil, known != Looks.version { l = autoreleasepool { Looks.of(i.path) }; if Files.check(i) == nil { store.setLook(i, l?.text ?? Looks.version) } }      // a broken photo is only left out
                    looks.with { $0[k] = l }; self.state.with { $0.read += 1 }
                }
            }; t.stackSize = 4 << 20; t.qualityOfService = .utility; t.start()
        }
        hands.wait(); if stop { return }; let l = looks.now
        let bad = photos.indices.compactMap { k -> (Item, Flaw)? in photos[k].gif ? nil : l[k]?.flaw.map { (photos[k], $0) } }
        let groups = Self.group(photos, l.map { $0 != nil && $0!.contrast >= 5 ? $0 : nil }, kept) { self.stop }; if !stop { state.with { $0.groups = groups; $0.bad = bad } }
    }

    /// Every photo in a group is like the group's first one, so a long row of small changes doesn't end up as one group. The best one comes first.
    static func group(_ photos: [Item], _ looks: [Looks?], _ kept: Set<Item> = [], stop: () -> Bool = { false }) -> [[Item]] {
        let k = photos.indices.filter { looks[$0] != nil }, l = k.map { looks[$0]! }, when = k.map { photos[$0].written.timeIntervalSince1970 }; var used = [Bool](repeating: false, count: k.count), o: [[Item]] = []
        for a in k.indices where !used[a] {
            if stop() { return o }; var g = [a]; let la = l[a], near = when[a] + 600
            for b in (a + 1)..<max(a + 1, k.count) where !used[b] && Looks.alike(la, l[b], close: when[b] <= near) { if g.contains(where: { photos[k[$0]].size == photos[k[b]].size && Disk.same(photos[k[$0]].path, photos[k[b]].path) }) { continue }; g.append(b); used[b] = true }
            if g.count < 2 { continue }
            o.append(g.sorted { x, y in
                let p = photos[k[x]], q = photos[k[y]], c = kept.contains(p), d = kept.contains(q); if c != d { return c }
                let m = l[x].w * l[x].h, n = l[y].w * l[y].h; return m != n ? m > n : l[x].sharp != l[y].sharp ? l[x].sharp > l[y].sharp : p.size != q.size ? p.size > q.size : p.path < q.path
            }.map { photos[k[$0]] })
        }
        func gain(_ g: [Item]) -> Int64 { g.dropFirst().reduce(0) { $0 + $1.size } }; return o.sorted { gain($0) > gain($1) }
    }
}
