import CryptoKit
import Foundation

/// Lets a check in the background give way: the Mac serves everything else on the disk and processor first, such as the video that is playing.
enum Polite { static func work(_ quiet: Bool) { pthread_set_qos_class_self_np(quiet ? QOS_CLASS_BACKGROUND : QOS_CLASS_UTILITY, 0) } }

/// Finds files that are the same byte for byte. Only files of equal size are ever read. Starts by itself when folders are opened, and hurries once its page is open (`front`).
public final class Copies: @unchecked Sendable {
    struct State { var groups: [[Item]] = [], done = false, stop = false, front = false, read: Int64 = 0, total: Int64 = 0 }
    private let state = Shared(State())
    public init() {}
    public var groups: [[Item]] { state.with { $0.groups } }
    public var done: Bool { state.with { $0.done } }
    public var stop: Bool { get { state.with { $0.stop } } set { state.with { $0.stop = newValue } } }
    public var front: Bool { get { state.with { $0.front } } set { state.with { $0.front = newValue } } }
    public var progress: Double { state.with { $0.total == 0 ? 0 : min(1, Double($0.read) / Double($0.total)) } }

    /// Statuses are read here, on the main thread, before the work moves to the background.
    public func start(_ all: [Item], _ store: Store) {
        let list = Self.fit(all), kept = Set(all.filter { $0.status == .keep }), t = Thread { self.run(list, kept, store); self.state.with { $0.done = true } }; t.qualityOfService = .utility; t.start()
    }
    static func fit(_ all: [Item]) -> [Item] { all.filter { $0.size > 0 && $0.status != .gone && !$0.missing } }
    public func run(_ all: [Item], _ store: Store) { run(Self.fit(all), Set(all.filter { $0.status == .keep }), store) }

    private func run(_ all: [Item], _ kept: Set<Item>, _ store: Store) {
        let sizes = Dictionary(grouping: all, by: \.size).filter { $0.value.count > 1 }.sorted { $0.key > $1.key }
        state.with { $0.total = sizes.reduce(0) { $0 + $1.key * Int64($1.value.count) } }; var past: Int64 = 0
        for (size, g) in sizes {
            // A quick look at the start and end rules most of them out before a full read.
            var known: [Item] = [], ends: [String: [Item]] = [:]
            for i in g { if stop { return }; if store.hash(i) != nil { known.append(i) } else { Polite.work(!front); if let e = Self.ends(i) { ends[e, default: []].append(i) } } }
            let rest = ends.values.flatMap { $0.count > 1 || !known.isEmpty ? $0 : [] }; var same: [String: [Item]] = [:]
            for i in known + rest {
                if stop { return }; Polite.work(!front); var h = store.hash(i)
                if h == nil { h = Files.digest(i.path, stop: { self.stop }) { n in self.state.with { $0.read += Int64(n) } }; if let h, Files.check(i) == nil { store.setHash(i, h) } else { continue } }
                same[h!, default: []].append(i)
            }
            for l in same.values where l.count > 1 {
                // Two names for one and the same file aren't copies: binning one would clear nothing.
                var o: [Item] = []; for i in l.sorted(by: { a, b in let x = kept.contains(a), y = kept.contains(b); return x != y ? x : a.written != b.written ? a.written < b.written : a.path.count != b.path.count ? a.path.count < b.path.count : a.path < b.path }) where !o.contains(where: { Disk.same($0.path, i.path) }) { o.append(i) }
                if o.count > 1 { state.with { $0.groups.append(o) } }
            }
            past += size * Int64(g.count); state.with { $0.read = past }
        }
    }
    static func ends(_ i: Item) -> String? {
        let fd = open(i.path, O_RDONLY | O_NOFOLLOW); if fd < 0 { return nil }; defer { close(fd) }; var s = stat(); if fstat(fd, &s) != 0 || Int64(s.st_size) != i.size { return nil }
        let half = 1 << 16; var b = [UInt8](repeating: 0, count: half), sha = SHA256()
        for at in i.size > Int64(half * 2) ? [0, i.size - Int64(half)] : i.size > Int64(half) ? [0, Int64(half)] : [0] { let n = pread(fd, &b, half, off_t(at)); if n < 0 { return nil }; sha.update(data: b[0..<n]) }
        return Data(sha.finalize()).base64EncodedString()
    }

    // ----- what the pages ask, on the main thread -----
    /// The groups as they are now: a file may have been kept, moved or cleared since the check. A kept one comes first.
    public static func now(_ groups: [[Item]]) -> [[Item]] { groups.map { g in let here = g.filter { $0.status != .gone && !$0.missing }; return here.filter { $0.status == .keep } + here.filter { $0.status != .keep } }.filter { $0.count > 1 } }
    /// What can go: everything but one. If one is already in the Bin, another copy is the one that stays.
    public static func extras(_ g: [Item]) -> [Item] { g.filter { $0.status != .bin && $0.status != .gone && !$0.missing }.dropFirst().filter { $0.status != .keep } }
    /// `extras`, but only while a file that stays is still there unchanged. Looked up on the disk, so ask only when something is about to be binned.
    public static func sure(_ g: [Item]) -> [Item] {
        let ex = extras(g), going = Set(ex)
        guard let stays = g.first(where: { $0.status != .bin && $0.status != .gone && !$0.missing && !going.contains($0) && Files.check($0) == nil }) else { return [] }
        return ex.filter { !Disk.same($0.path, stays.path) }
    }
}
