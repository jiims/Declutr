import Foundation

/// Walks the folders in the background. Items can be used while it is still going.
public final class Scanner: @unchecked Sendable {
    public static let pile = "_Swiped to delete"
    struct State { var items: [Item] = []; var stop = false, done = false; var unreadable = 0, online = 0, onlineFolders = 0 }
    let state = Shared(State())
    public let roots: Roots
    let finished = DispatchSemaphore(value: 0)

    public init(_ roots: Roots) { self.roots = roots }
    public var done: Bool { state.with { $0.done } }
    public var unreadable: Int { state.with { $0.unreadable } }
    public var online: Int { state.with { $0.online } }
    public var onlineFolders: Int { state.with { $0.onlineFolders } }
    public func stop() { state.with { $0.stop = true } }
    public func add(_ i: Item) { state.with { $0.items.append(i) } }
    public var items: [Item] { state.with { $0.items } }
    public var count: Int { state.with { $0.items.count } }

    /// `skip` has folder names, or whole paths.
    public func start(_ store: Store, skip: [String]) {
        let t = Thread { self.run(store, skip: skip); self.finished.signal() }
        t.qualityOfService = .userInitiated; t.start()
    }
    public func wait() { finished.wait(); finished.signal() }

    public func run(_ store: Store, skip: [String]) {
        defer { state.with { $0.done = true } }
        let leave = Set(skip); struct Place: Hashable { let device: Int32, inode: UInt64 }
        var todo = Array(roots.outer.filter { Roots.refuse($0) == nil }.reversed()), seen = Set<Place>()
        while let dir = todo.popLast() {
            // A folder that can be reached in two ways is only looked through once, so no file is ever listed twice.
            guard let me = Disk.facts(dir), !me.online, seen.insert(Place(device: me.device, inode: me.inode)).inserted else { continue }
            guard let d = opendir(dir) else { state.with { $0.unreadable += 1 }; continue }
            var found: [Item] = [], away = 0, awayFolders = 0
            while let e = readdir(d) {
                if state.with({ $0.stop }) { closedir(d); return }
                let name = withUnsafePointer(to: &e.pointee.d_name) { $0.withMemoryRebound(to: CChar.self, capacity: Int(e.pointee.d_namlen) + 1) { String(cString: $0) } }
                if name.hasPrefix(".") || name.hasPrefix("~$") { continue }      // hidden files, and the notes Office keeps beside an open document
                let type = Int32(e.pointee.d_type), path = dir == "/" ? "/" + name : dir + "/" + name
                if type == DT_LNK { continue }
                if type == DT_REG && Media.kind(of: name) == nil { continue }
                guard let f = Disk.facts(path) else { state.with { $0.unreadable += 1 }; continue }
                if f.hidden || f.isLink { continue }
                if f.isFolder {
                    if name == Self.pile || leave.contains(name) || leave.contains(path) || path == "/System" { continue }
                    if f.online { awayFolders += 1; continue }      // even listing it would download it
                    if !Packages.isPackage(path) { todo.append(path) }
                } else if f.isFile, Media.kind(of: name) != nil {
                    if f.online { away += 1; continue }
                    if Disk.isAlias(path) { continue }
                    let i = Item(path: path, size: f.size, written: f.written); i.status = store.status(of: i); found.append(i)
                }
            }
            closedir(d)
            state.with { $0.items += found; $0.online += away; $0.onlineFolders += awayFolders }
        }
    }
}

public enum Order: Int, CaseIterable, Sendable {
    case biggest, newest, oldest, shuffled
    public func sort(_ items: [Item]) -> [Item] {
        switch self {
        case .biggest: return items.sorted { $0.size != $1.size ? $0.size > $1.size : $0.path < $1.path }
        case .newest: return items.sorted { $0.taken != $1.taken ? $0.taken > $1.taken : $0.path < $1.path }
        case .oldest: return items.sorted { $0.taken != $1.taken ? $0.taken < $1.taken : $0.path < $1.path }
        case .shuffled: return items.shuffled()
        }
    }
}
