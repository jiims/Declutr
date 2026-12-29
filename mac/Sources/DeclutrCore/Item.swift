import Foundation

/// Moved, filed and shrunk are only written to the log. Moved: put with the files to delete.
/// Filed: sent to a folder with the Move key. Shrunk: made smaller, with the size it saved.
public enum Status: String, Sendable {
    case none, keep, bin, later, gone, moved, filed, shrunk
    public var isSwipe: Bool { self == .bin || self == .keep || self == .later || self == .filed }
}

public enum Kind: Sendable { case photo, video, document }

/// One file. What is on disk never changes here; a changed file becomes a new item.
/// The background jobs only read the fixed part. `status`, `missing` and `problem` belong to the main thread.
public final class Item: @unchecked Sendable, Hashable, Identifiable {
    public let path: String
    public let size: Int64
    public let written: Date
    /// The best guess without opening the file.
    public let taken: Date
    public let kind: Kind
    public let screenshot: Bool
    public var status: Status = .none
    public var missing = false
    /// Why the last "Empty the Bin" left it here.
    public var problem: String?

    public init(path: String, size: Int64, written: Date, taken: Date? = nil) {
        self.path = path; self.size = size; self.written = written
        kind = Media.kind(of: path) ?? .photo
        self.taken = taken ?? Media.date(inName: (path as NSString).lastPathComponent, orWritten: written)
        screenshot = kind == .photo && Media.isScreenshot(path)
    }

    public var video: Bool { kind == .video }
    public var document: Bool { kind == .document }
    public var gif: Bool { ext == "gif" }
    public var name: String { (path as NSString).lastPathComponent }
    public var folder: String { (path as NSString).deletingLastPathComponent }
    public var ext: String { (path as NSString).pathExtension.lowercased() }
    public var url: URL { URL(fileURLWithPath: path, isDirectory: false) }

    public static func == (a: Item, b: Item) -> Bool { a === b }
    public func hash(into h: inout Hasher) { h.combine(ObjectIdentifier(self)) }
    public var id: ObjectIdentifier { ObjectIdentifier(self) }
}
