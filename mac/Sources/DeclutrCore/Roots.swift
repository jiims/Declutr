import Foundation

/// The folders that are open together.
public struct Roots: Equatable {
    /// As the user chose them, in that order.
    public private(set) var chosen: [String] = []
    /// Which of them were there when they were opened.
    let started: Set<String>
    public init(_ paths: [String] = []) { var c = Set<String>(); for p in paths where Disk.isFolder(p) { c.insert(Disk.real(p)) }; started = c; for p in paths { add(p) } }
    public static func == (a: Roots, b: Roots) -> Bool { a.chosen == b.chosen }
    public func available(atStart path: String) -> Bool { started.contains(path) }

    /// A folder that is there gets its true path, so that the same folder can't be in the list twice.
    @discardableResult public mutating func add(_ path: String) -> Bool {
        let p = Disk.isFolder(path) ? Disk.real(path) : path
        if chosen.contains(where: { $0 == p || Disk.isFolder(p) && Disk.same($0, p) }) { return false }
        // A folder inside another one is looked through with that one already.
        if Disk.isFolder(p) { if chosen.contains(where: { Disk.inside(p, $0) }) { return false }; chosen.removeAll { Disk.inside($0, p) } }
        chosen.append(p); return true
    }
    public mutating func remove(_ path: String) { chosen.removeAll { $0 == path } }

    public var available: [String] { chosen.filter(Disk.isFolder) }
    public var unavailable: [String] { chosen.filter { !Disk.isFolder($0) } }
    /// Only the outermost ones: a folder inside another chosen folder is already looked through with that one.
    public var outer: [String] { let all = available; return all.filter { a in !all.contains { $0 != a && Disk.inside(a, $0) } } }
    public func contains(_ path: String) -> Bool { chosen.contains { Disk.inside(path, $0) } }

    /// Why this folder can't be opened, or nothing.
    public static func refuse(_ path: String) -> String? {
        let p = Disk.real(path)
        if let package = Packages.around(p) {
            let photos = ["photoslibrary", "photolibrary", "migratedphotolibrary", "aplibrary"].contains((package as NSString).pathExtension.lowercased())
            return "\"" + (package as NSString).lastPathComponent + "\" is a library that belongs to " + (photos ? "Apple Photos" : "another app") + ". Taking files out of it would damage it, so Declutr doesn't open it."
        }
        if (p as NSString).pathComponents.contains(where: { $0 == ".Trash" || $0 == ".Trashes" }) { return "That is the Trash. Choose the folder your files are in." }
        return nil
    }

    /// A short name for a folder: from the chosen folder down. With several folders open, it starts with that folder's own name.
    public func short(_ folder: String) -> String {
        guard let root = chosen.filter({ Disk.inside(folder, $0) }).min(by: { $0.count < $1.count }) else { return folder }
        let name = root == "/" ? "/" : (root as NSString).lastPathComponent
        if folder == root { return name }
        let rest = String(folder.dropFirst(root == "/" ? 1 : root.count + 1))
        return chosen.count > 1 ? name + "/" + rest : rest
    }
}
