import Foundation

/// What the disk says about one file, without opening it and without following links.
public struct Facts {
    public let size: Int64, written: Date, device: Int32, inode: UInt64
    public let isFile, isFolder, isLink, hidden: Bool
    /// The contents are only in the cloud. Reading them would start a download.
    public let online: Bool

    init(_ s: stat) {
        size = Int64(s.st_size); written = Date(timeIntervalSince1970: Double(s.st_mtimespec.tv_sec) + Double(s.st_mtimespec.tv_nsec) / 1e9)
        device = s.st_dev; inode = s.st_ino
        let type = s.st_mode & S_IFMT; isFile = type == S_IFREG; isFolder = type == S_IFDIR; isLink = type == S_IFLNK
        hidden = s.st_flags & UInt32(UF_HIDDEN) != 0; online = s.st_flags & 0x4000_0000 != 0      // SF_DATALESS
    }
}

public enum Disk {
    public static func facts(_ path: String) -> Facts? { var s = stat(); return lstat(path, &s) == 0 ? Facts(s) : nil }
    public static func exists(_ path: String) -> Bool { facts(path) != nil }
    public static func isFolder(_ path: String) -> Bool { var s = stat(); return stat(path, &s) == 0 && s.st_mode & S_IFMT == S_IFDIR }

    /// From now on, reading a file that is only in iCloud fails instead of downloading it. For this app only.
    public static func neverDownload() { _ = setiopolicy_np(3, 0, 1) }      // materialize dataless files, whole process, off

    /// The one true path of a folder: links followed, and letters as they are on the disk.
    public static func real(_ path: String) -> String {
        var buffer = [CChar](repeating: 0, count: Int(PATH_MAX))
        let f = open(path, O_EVTONLY)
        if f >= 0 { defer { close(f) }; if fcntl(f, F_GETPATH, &buffer) == 0 { return String(cString: buffer) } }
        return realpath(path, &buffer) != nil ? String(cString: buffer) : (path as NSString).standardizingPath
    }

    public static func inside(_ path: String, _ folder: String) -> Bool { path == folder || path.hasPrefix(folder == "/" ? "/" : folder + "/") }

    /// True if both paths lead to the very same file, such as two hard links or one network disk connected twice.
    public static func same(_ a: String, _ b: String) -> Bool {
        if a == b { return true }
        guard let x = facts(a), let y = facts(b), x.inode == y.inode else { return false }
        return x.device == y.device || !isLocal(a) || !isLocal(b)
    }
    public static func isLocal(_ path: String) -> Bool { var s = statfs(); return statfs(path, &s) == 0 && s.f_flags & UInt32(MNT_LOCAL) != 0 }

    /// The disk this path is on, if it is one that can be disconnected.
    public static func volume(_ path: String) -> String? {
        let p = path.split(separator: "/", omittingEmptySubsequences: true); return p.count >= 2 && p[0] == "Volumes" ? "/Volumes/" + p[1] : nil
    }

    static func isAlias(_ path: String) -> Bool {      // a Finder alias can be called "photo.jpg"
        var info = [UInt8](repeating: 0, count: 32)
        return getxattr(path, "com.apple.FinderInfo", &info, 32, 0, XATTR_NOFOLLOW) == 32 && info[8] & 0x80 != 0
    }
}

/// Folders that look like one file and belong to an app. Taking files out of them breaks them, Apple Photos libraries above all.
public enum Packages {
    static let known: Set<String> = ["photoslibrary", "photolibrary", "migratedphotolibrary", "aplibrary", "migratedaplibrary", "photoboothlibrary", "fcpbundle", "fcpproject", "fcpcache", "imovielibrary", "imovieproject", "theater", "tvlibrary", "musiclibrary", "lrlibrary", "lrdata", "lrcat-data", "cocatalog", "app", "bundle", "framework", "xcodeproj", "xcassets", "playground", "key", "pages", "numbers", "rtfd", "logicx", "band", "sparsebundle", "backupbundle", "dvdmedia", "plugin", "appex", "scriv", "bookmarkable"]

    public static func isPackage(_ folder: String) -> Bool {
        let name = (folder as NSString).lastPathComponent
        if known.contains((name as NSString).pathExtension.lowercased()) { return true }
        if (try? URL(fileURLWithPath: folder, isDirectory: true).resourceValues(forKeys: [.isPackageKey]))?.isPackage == true { return true }
        return looksLikeLibrary(folder)
    }
    /// A photo library whose name lost its ending is still one.
    static func looksLikeLibrary(_ folder: String) -> Bool {
        ["/database/Photos.sqlite", "/database/photos.db", "/Library.apdb", "/Database/apdb"].contains { Disk.exists(folder + $0) }
    }
    /// The package this path is in, if any. The path itself counts too.
    public static func around(_ path: String) -> String? {
        var p = path
        while p != "/" && p != "" && p != "." { if Disk.isFolder(p), isPackage(p) { return p }; p = (p as NSString).deletingLastPathComponent }
        return nil
    }
}
