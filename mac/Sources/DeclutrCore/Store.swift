import Foundation

/// What happened on one day, or on several added up.
public struct Tally: Sendable {
    public var binned = 0, kept = 0, later = 0, filed = 0, cleared = 0, shrunk = 0
    public var binnedBytes: Int64 = 0, clearedBytes: Int64 = 0
    public init() {}
    public var swipes: Int { binned + kept + later + filed }
    public mutating func count(_ s: Status, _ size: Int64) {
        switch s {
        case .bin: binned += 1; binnedBytes += size
        case .keep: kept += 1
        case .later: later += 1
        case .filed: filed += 1
        case .gone: cleared += 1; clearedBytes += size
        case .shrunk: shrunk += 1; clearedBytes += size
        case .none, .moved: break
        }
    }
}

/// One choice, or one file that went. `off` means it was undone or changed since, so it no longer counts.
public struct Event: Sendable { public var when: Date, written: Date, status: Status, size: Int64, path: String, off = false }

/// Remembers every choice. One line is added per swipe, so a crash or power cut loses nothing.
public final class Store: @unchecked Sendable {
    public let dir: String
    private let gate = NSLock(), hashes: Notes, looks: Notes
    private var rows: [String: Int] = [:], events: [Event] = [], log: Lines      // rows: where in events the latest choice for a path is

    public init(dir: String) {
        self.dir = dir; try? FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
        log = Lines(dir + "/choices.log"); hashes = Notes(dir + "/copies.log"); looks = Notes(dir + "/photos.log")
        log.read(5) { p in
            guard let when = Int64(p[0]), let s = Status(rawValue: p[1]), let size = Int64(p[2]), let written = Int64(p[3]) else { return }
            take(p[4], s, size, Self.date(written), Self.date(when))
        }
    }

    static func date(_ micro: Int64) -> Date { Date(timeIntervalSince1970: Double(micro) / 1e6) }
    static func micro(_ d: Date) -> Int64 { Int64((d.timeIntervalSince1970 * 1e6).rounded()) }
    public static func same(_ a: Date, _ b: Date) -> Bool { abs(a.timeIntervalSince(b)) <= 2 }

    private func take(_ path: String, _ s: Status, _ size: Int64, _ written: Date, _ when: Date) {
        let e = Event(when: when, written: written, status: s, size: size, path: path)
        if s == .gone || s == .moved || s == .shrunk { events.append(e); rows[path] = nil; return }
        // A swipe that is undone or changed no longer counts. One made about an earlier file with this name does.
        if let was = rows[path], events[was].size == size, Self.same(events[was].written, written) { events[was].off = true }
        if s == .none { rows[path] = nil; return }
        events.append(e); rows[path] = events.count - 1
    }

    /// Writes one choice down. False if it couldn't be written, for example because the disk is full. Any thread may call it.
    @discardableResult public func record(_ path: String, size: Int64, written: Date, _ s: Status, when: Date = Date()) -> Bool {
        gate.lock(); defer { gate.unlock() }
        let ok = log.add(["\(Self.micro(when))", s.rawValue, "\(size)", "\(Self.micro(written))", path])
        take(path, s, size, written, when); return ok
    }
    @discardableResult public func record(_ i: Item, _ s: Status) -> Bool { record(i.path, size: i.size, written: i.written, s) }

    /// Records the choice and shows it on the item. Main thread only, as the item is on screen.
    @discardableResult public func set(_ i: Item, _ s: Status) -> Bool {
        let ok = record(i, s); i.status = s == .moved || s == .filed || s == .shrunk ? .gone : s; return ok
    }

    /// A choice only counts for the file it was made about: a changed or replaced file starts fresh.
    public func status(of i: Item) -> Status {
        gate.lock(); defer { gate.unlock() }
        guard let n = rows[i.path], events[n].size == i.size, Self.same(events[n].written, i.written) else { return .none }
        return events[n].status == .filed ? .keep : events[n].status
    }

    public func all() -> [Event] { gate.lock(); defer { gate.unlock() }; return events.filter { !$0.off } }
    public func total() -> Tally { var t = Tally(); for e in all() { t.count(e.status, e.size) }; return t }
    /// What waits in the Bin, in every folder that was ever opened.
    public func waiting() -> (n: Int, bytes: Int64) {
        gate.lock(); defer { gate.unlock() }
        return rows.values.reduce(into: (0, 0)) { if events[$1].status == .bin { $0.0 += 1; $0.1 += events[$1].size } }
    }

    /// What waits in the Bin from outside the open folders, as far as it is still there unchanged. `away` counts files on a disk that isn't connected.
    public func elsewhere(_ roots: Roots, skip: [String]) -> (items: [Item], away: Int) {
        gate.lock(); let all = rows.values.map { events[$0] }.filter { $0.status == .bin }; gate.unlock()
        let open = roots.outer, leave = Set(skip); var found: [Item] = [], away = 0, disks: [String: Bool] = [:], packages: [String: Bool] = [:]
        for e in all where !open.contains(where: { Disk.inside(e.path, $0) }) {
            if let v = Disk.volume(e.path) { let there = disks[v] ?? Disk.isFolder(v); disks[v] = there; if !there { away += 1; continue } }
            let folder = (e.path as NSString).deletingLastPathComponent
            var up = folder, left = false; while up != "/" && up != "" && !left { left = leave.contains(up) || leave.contains((up as NSString).lastPathComponent); up = (up as NSString).deletingLastPathComponent }
            if left { continue }
            guard let f = Disk.facts(e.path), f.isFile, !f.online, f.size == e.size, Self.same(f.written, e.written) else { continue }
            let boxed = packages[folder] ?? (Packages.around(folder) != nil); packages[folder] = boxed; if boxed { continue }
            let i = Item(path: e.path, size: f.size, written: f.written); i.status = .bin; found.append(i)
        }
        return (found, away)
    }

    public func streak(today: Date = Date()) -> Int {
        let cal = Media.calendar, days = Set(all().filter { $0.status.isSwipe }.map { cal.startOfDay(for: $0.when) })
        var d = cal.startOfDay(for: today), n = 0
        func before(_ x: Date) -> Date { cal.date(byAdding: .day, value: -1, to: x)! }
        if !days.contains(d) { d = before(d) }
        while days.contains(d) { n += 1; d = before(d) }
        return n
    }

    // What the background checks found out. These have their own locks, so they never hold up a swipe.
    public func hash(_ i: Item) -> String? { hashes.get(i) }
    public func setHash(_ i: Item, _ v: String) { hashes.set(i, v) }
    public func look(_ i: Item) -> String? { looks.get(i) }
    public func setLook(_ i: Item, _ v: String) { looks.set(i, v) }
    public func close() { gate.lock(); log.close(); gate.unlock(); hashes.close(); looks.close() }
}

/// Something found out about a file, which holds as long as the file doesn't change.
private final class Notes: @unchecked Sendable {
    private var all: [String: (Int64, Int64, String)] = [:]; private let lock = NSLock(); private var file: Lines
    init(_ path: String) {
        file = Lines(path)
        file.read(4) { p in if let size = Int64(p[0]), let written = Int64(p[1]) { all[p[3]] = (size, written, p[2]) } }
    }
    func get(_ i: Item) -> String? { lock.lock(); defer { lock.unlock() }; guard let v = all[i.path], v.0 == i.size, v.1 == Store.micro(i.written) else { return nil }; return v.2 }
    func set(_ i: Item, _ what: String) {
        lock.lock(); defer { lock.unlock() }; let w = Store.micro(i.written)
        all[i.path] = (i.size, w, what); _ = file.add(["\(i.size)", "\(w)", what, i.path])
    }
    func close() { lock.lock(); file.close(); lock.unlock() }
}

/// A text file that only ever grows: one line at a time, parts split by tabs. Names on a Mac can hold tabs and line breaks, so those are written differently.
struct Lines {
    private var fd: Int32 = -1; private let path: String
    init(_ path: String) { self.path = path }

    /// Reads what is there, then opens the file for adding. Half a line after a power cut is skipped.
    mutating func read(_ parts: Int, _ each: ([String]) -> Void) {
        var cut = false
        if let d = FileManager.default.contents(atPath: path) {
            cut = d.last.map { $0 != 10 } ?? false
            for line in d.split(separator: 10) {
                let p = line.split(separator: 9, omittingEmptySubsequences: false); if p.count != parts { continue }
                each(p.map { Self.plain(String(decoding: $0, as: UTF8.self)) })
            }
        }
        fd = open(path, O_WRONLY | O_APPEND | O_CREAT | O_CLOEXEC, 0o600)
        if cut { _ = put([10]) }
    }
    private func put(_ b: [UInt8]) -> Bool { var at = 0; while at < b.count { let n = b[at...].withUnsafeBytes { write(fd, $0.baseAddress, $0.count) }; if n <= 0 { return false }; at += n }; return true }
    func add(_ parts: [String]) -> Bool { fd >= 0 && put(Array((parts.map(Self.safe).joined(separator: "\t") + "\n").utf8)) }
    mutating func close() { if fd >= 0 { Darwin.close(fd) }; fd = -1 }

    static func safe(_ s: String) -> String {
        if !s.utf8.contains(where: { $0 == 92 || $0 == 9 || $0 == 10 }) { return s }
        return String(decoding: s.utf8.flatMap { c -> [UInt8] in c == 92 ? [92, 92] : c == 9 ? [92, 116] : c == 10 ? [92, 110] : [c] }, as: UTF8.self)
    }
    static func plain(_ s: String) -> String {
        if !s.utf8.contains(92) { return s }
        var o: [UInt8] = [], esc = false
        for c in s.utf8 { if esc { o.append(c == 116 ? 9 : c == 110 ? 10 : c); esc = false } else if c == 92 { esc = true } else { o.append(c) } }
        return String(decoding: o, as: UTF8.self)
    }
}
