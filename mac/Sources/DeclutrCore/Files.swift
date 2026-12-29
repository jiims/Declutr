import Foundation
import CryptoKit

public enum Fate: Sendable {
    case trashed, moved, missing, changed, noTrash, online, inPackage, failed
    public var why: String? {
        switch self {
        case .missing: return "It isn't there any more"
        case .changed: return "It changed after you swiped it, so look at it again"
        case .noTrash: return "This disk has no Trash, so your Mac would erase it for good"
        case .online: return "It is only in iCloud now, so it was left alone"
        case .inPackage: return "It is inside a library that belongs to another app, so it was left alone"
        case .failed: return "Your Mac couldn't move it. It may be locked, or in a folder that can't be changed"
        case .trashed, .moved: return nil
        }
    }
}

/// Everything that moves a file. Nothing in here can erase one of the user's files, and nothing overwrites one.
public enum Files {
    /// The Mac's own Trash. The tests put something else here, to act like a disk without one.
    nonisolated(unsafe) public static var toTrash: (URL) throws -> URL? = { u in var made: NSURL?; try FileManager.default.trashItem(at: u, resultingItemURL: &made); return made as URL? }

    /// Nothing if this is still the file that was swiped.
    public static func check(_ path: String, size: Int64, written: Date) -> Fate? {
        guard let f = Disk.facts(path) else { return .missing }
        if f.online { return .online }
        return f.isFile && f.size == size && Store.same(f.written, written) ? nil : .changed
    }
    public static func check(_ i: Item) -> Fate? { check(i.path, size: i.size, written: i.written) }

    public static func hasTrash(_ path: String) -> Bool {
        (try? FileManager.default.url(for: .trashDirectory, in: .userDomainMask, appropriateFor: URL(fileURLWithPath: path), create: false)) != nil
    }

    public static func trash(_ i: Item) -> Fate {
        if let no = check(i) { return no }
        if Packages.around(i.folder) != nil { return .inPackage }
        return trash(path: i.path)
    }
    static func trash(path: String) -> Fate {
        do { _ = try toTrash(URL(fileURLWithPath: path)); return Disk.exists(path) ? .failed : .trashed }
        catch let e as NSError {
            if !Disk.exists(path) { return .trashed }
            return e.domain == NSCocoaErrorDomain && e.code == NSFeatureUnsupportedError || !hasTrash(path) ? .noTrash : .failed
        }
    }

    /// For disks without a Trash: into a folder beside the pictures, in the same subfolders.
    public static func moveToPile(_ i: Item, root: String) -> Fate {
        let rel = Disk.inside(i.folder, root) ? String(i.folder.dropFirst(root.count)) : ""
        let dir = (root == "/" ? "" : root) + "/" + Scanner.pile + rel; var to: String?
        guard (try? FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)) != nil else { return .failed }
        return move(i, to: dir, made: &to)
    }

    /// Puts the file in this folder. A second file with the same name gets a number.
    public static func move(_ i: Item, to folder: String, made: inout String?) -> Fate {
        if let no = check(i) { return no }
        if Packages.around(i.folder) != nil || Packages.around(folder) != nil { return .inPackage }
        guard Disk.isFolder(folder) else { return .failed }
        let ns = i.name as NSString, ext = ns.pathExtension.isEmpty ? "" : "." + ns.pathExtension
        for n in 1..<10000 {
            let to = folder + "/" + (n == 1 ? i.name : ns.deletingPathExtension + " (\(n))" + ext)
            if Disk.exists(to) { continue }
            switch put(i.path, to) {
            case .taken: continue
            case .done: made = to; return .moved
            case .no(let f): return f
            }
        }
        return .failed
    }

    /// Back to where it came from, if that place is still free. "copied" if a copy had to stay behind, because that disk has no Trash.
    public enum Return: Sendable { case back, copied, no }
    public static func moveBack(_ from: String, to: String, size: Int64, written: Date) -> Return {
        guard check(from, size: size, written: written) == nil, !Disk.exists(to) else { return .no }
        try? FileManager.default.createDirectory(atPath: (to as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        switch put(from, to, leaveCopy: true) { case .done: return Disk.exists(from) ? .copied : .back; default: return .no }
    }

    enum Put { case done, taken, no(Fate) }
    /// One file to one free place. On the same disk that is a rename. On another disk it is copied and compared, and only then the old one goes to the Trash.
    static func put(_ from: String, _ to: String, leaveCopy: Bool = false) -> Put {
        switch rename(from, to) {
        case 0: return .done
        case EEXIST: return .taken
        case EXDEV: break
        default: return .no(.failed)
        }
        if !leaveCopy && !hasTrash(from) { return .no(.noTrash) }
        let part = (to as NSString).deletingLastPathComponent + "/." + UUID().uuidString + ".declutr-part"; Own.start(part); defer { Own.remove(part) }
        guard let was = Disk.facts(from), (try? FileManager.default.copyItem(atPath: from, toPath: part)) != nil else { return .no(.failed) }
        let dates = try? FileManager.default.attributesOfItem(atPath: from)
        try? FileManager.default.setAttributes([.creationDate: dates?[.creationDate] ?? was.written, .modificationDate: was.written], ofItemAtPath: part)
        guard let a = digest(from), a == digest(part), check(from, size: was.size, written: was.written) == nil else { return .no(.failed) }
        switch rename(part, to) { case 0: break; case EEXIST: return .taken; default: return .no(.failed) }
        let f = trash(path: from)
        if f != .trashed && !leaveCopy { Own.start(to); Own.remove(to); return .no(f) }      // the old one couldn't go, so the copy made a moment ago does
        return .done
    }

    /// Renames only if nothing has the new name. 0, or the error.
    static func rename(_ from: String, _ to: String) -> Int32 {
        if renamex_np(from, to, UInt32(RENAME_EXCL)) == 0 { return 0 }
        let e = errno; if e != ENOTSUP && e != EINVAL { return e }
        // This disk can't promise that by itself. Take the name with an empty file first, which fails if it is in use, then put the real one over that.
        let f = open(to, O_CREAT | O_EXCL | O_WRONLY, 0o600); if f < 0 { return errno }; close(f)
        if Darwin.rename(from, to) == 0 { return 0 }
        let e2 = errno; if let x = Disk.facts(to), x.size == 0 { unlink(to) }
        return e2
    }

    public static func digest(_ path: String, stop: () -> Bool = { false }, read: (Int) -> Void = { _ in }) -> String? {
        let fd = open(path, O_RDONLY | O_NOFOLLOW); if fd < 0 { return nil }; defer { close(fd) }
        _ = fcntl(fd, F_NOCACHE, 1); var sha = SHA256(); var b = [UInt8](repeating: 0, count: 1 << 20)
        while true {
            if stop() { return nil }
            let n = Darwin.read(fd, &b, b.count); if n < 0 { return nil }; if n == 0 { break }
            b.withUnsafeBytes { sha.update(bufferPointer: UnsafeRawBufferPointer(rebasing: $0[0..<n])) }; read(n)
        }
        return Data(sha.finalize()).base64EncodedString()
    }
}

/// Unfinished files that this app itself is making. Only these are ever erased. Their names are noted, so that a crash doesn't leave one behind for good.
public enum Own {
    private static let going = Shared(Set<String>()), list = Shared<String?>(nil)
    /// Clears what an earlier crash left.
    public static func begin(dir: String) {
        list.now = dir + "/unfinished.txt"
        for p in (try? String(contentsOfFile: dir + "/unfinished.txt", encoding: .utf8))?.split(separator: "\n") ?? [] { let p = Lines.plain(String(p)); if p.contains(".declutr-part") { unlink(p) } }
        write([])
    }
    private static func write(_ s: Set<String>) { if let l = list.now { try? s.map(Lines.safe).joined(separator: "\n").write(toFile: l, atomically: true, encoding: .utf8) } }
    static func start(_ path: String) { going.with { $0.insert(path); write($0) } }
    static func done(_ path: String) { going.with { $0.remove(path); write($0) } }
    static func remove(_ path: String) { going.with { if $0.remove(path) != nil { unlink(path); write($0) } } }
}

/// The Move key: one file after the other in the background. Undo brings it back.
public final class Trip: @unchecked Sendable {
    public let item: Item, from: String, before: Status; public fileprivate(set) var to: String?, failed = false
    init(_ i: Item) { item = i; from = i.path; before = i.status }
}

public final class Mover {
    let store: Store, line = DispatchQueue(label: "move", qos: .userInitiated); public var busy: (Int) -> Void = { _ in }
    public init(_ store: Store) { self.store = store }

    /// The file counts as gone from here at once. If it can't be moved, it comes back and `failed` says why.
    public func send(_ i: Item, to folder: String, failed: @escaping (Fate) -> Void) -> Trip {
        let t = Trip(i); i.status = .gone; busy(1); let store = store
        line.async {
            var to: String?; let f = Files.move(i, to: folder, made: &to)
            if f == .moved, let to {
                if t.before != .none { store.record(i, .none) }
                store.record(to, size: i.size, written: i.written, .filed)
            }
            DispatchQueue.main.async {
                if f == .moved { t.to = to } else { t.failed = true; i.status = t.before; if f == .missing { i.missing = true }; failed(f) }
                self.busy(-1)
            }
        }
        return t
    }

    public func back(_ t: Trip, then: @escaping (Files.Return) -> Void) {
        busy(1); let store = store, i = t.item
        line.async {
            let (failed, to) = DispatchQueue.main.sync { (t.failed, t.to) }
            let r = failed ? .back : to.map { Files.moveBack($0, to: t.from, size: i.size, written: i.written) } ?? .no
            if r != .no, !failed, let to { store.record(to, size: i.size, written: i.written, .none); if t.before != .none { store.record(i, t.before) } }
            DispatchQueue.main.async { if r != .no { i.status = t.before }; then(r); self.busy(-1) }
        }
    }
}
