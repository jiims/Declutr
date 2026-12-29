import Foundation

public enum Media {
    static let photos: Set<String> = ["jpg", "jpeg", "jpe", "jfif", "png", "gif", "bmp", "webp", "heic", "heif", "avif", "tif", "tiff", "dng", "cr2", "cr3", "nef", "arw", "orf", "rw2", "raf"]
    static let videos: Set<String> = ["mp4", "mov", "m4v", "avi", "mkv", "wmv", "webm", "mpg", "mpeg", "3gp", "3g2", "mts", "m2ts", "flv", "insv", "360"]
    static let documents: Set<String> = ["pdf", "doc", "docx", "ppt", "pptx"]

    public static func kind(of path: String) -> Kind? {
        let e = (path as NSString).pathExtension.lowercased()
        return photos.contains(e) ? .photo : videos.contains(e) ? .video : documents.contains(e) ? .document : nil
    }

    /// The word on a document's badge.
    public static func badge(_ path: String) -> String {
        switch (path as NSString).pathExtension.lowercased() {
        case "pdf": return "PDF"
        case "doc", "docx": return "Word"
        default: return "PPT"
        }
    }

    private static let shot = try! NSRegularExpression(pattern: #"screen[ _-]?shot|screen[ _-]?capture|/screenshots?/"#, options: .caseInsensitive)
    public static func isScreenshot(_ path: String) -> Bool { shot.firstMatch(in: path, range: NSRange(path.startIndex..., in: path)) != nil }

    private static let digits = try! NSRegularExpression(pattern: #"(?<!\d)(\d{4})[-_.]?(\d{2})[-_.]?(\d{2})(?!\d{3})|(?<!\d)(\d{2})[-_.]?(\d{2})[-_.]?(\d{4})(?!\d)"#)
    static let calendar: Calendar = { var c = Calendar(identifier: .gregorian); c.timeZone = .current; return c }()

    /// The date in the file's name if there is one, otherwise the date the file was last changed.
    public static func date(inName name: String, orWritten written: Date) -> Date {
        if name.utf8.reduce(0, { $0 + ($1 >= 48 && $1 <= 57 ? 1 : 0) }) < 8 { return written }
        let ns = name as NSString
        for m in digits.matches(in: name, range: NSRange(location: 0, length: ns.length)) {
            func g(_ n: Int) -> String { ns.substring(with: m.range(at: n)) }
            if m.range(at: 1).location != NSNotFound {
                if let d = date(g(1), g(2), g(3)) { return d }
                // 24122025 also looks like year 2412: read it the other way round.
                let all = Array(g(1) + g(2) + g(3))
                if let d = dayFirst(String(all[0..<2]), String(all[2..<4]), String(all[4...]), near: written) { return d }
            } else if let d = dayFirst(g(4), g(5), g(6), near: written) { return d }
        }
        return written
    }

    private static func dayFirst(_ a: String, _ b: String, _ year: String, near: Date) -> Date? {
        guard let dm = date(year, b, a) else { return date(year, a, b) }
        guard let md = date(year, a, b) else { return dm }
        return abs(dm.timeIntervalSince(near)) <= abs(md.timeIntervalSince(near)) ? dm : md
    }

    private static func date(_ y: String, _ m: String, _ d: String) -> Date? {
        guard let yy = Int(y), let mm = Int(m), let dd = Int(d), yy >= 1990, yy <= calendar.component(.year, from: Date()) + 1, (1...12).contains(mm), dd >= 1 else { return nil }
        let c = DateComponents(year: yy, month: mm, day: dd)
        guard let date = calendar.date(from: c), calendar.component(.day, from: date) == dd, calendar.component(.month, from: date) == mm else { return nil }
        return date
    }

    /// Why the Mac couldn't play this video, as far as a quick look inside can tell.
    public static func whyNot(_ path: String) -> String {
        let other = "Your Mac can't play this type of video. You can still open it in another app.", broken = "This video is damaged, so it can't be played."
        guard let f = FileHandle(forReadingAtPath: path) else { return other }
        defer { try? f.close() }
        func read(_ at: UInt64, _ n: Int) -> [UInt8] { try? f.seek(toOffset: at); return [UInt8]((try? f.read(upToCount: n)) ?? Data()) }
        let head = read(0, 16); if head.count < 16 { return broken }
        switch (path as NSString).pathExtension.lowercased() {
        case "mkv", "webm": return Array(head[0..<4]) == [0x1A, 0x45, 0xDF, 0xA3] ? other : broken
        case "avi": return Array(head[0..<4]) == Array("RIFF".utf8) ? other : broken
        case "wmv": return head[0] == 0x30 && head[1] == 0x26 ? other : broken
        case "mp4", "mov", "m4v", "3gp", "3g2", "insv", "360": break
        default: return other
        }
        let end = (try? f.seekToEnd()) ?? 0; var at: UInt64 = 0, film = false
        for _ in 0..<1000 where at + 8 <= end {      // these files are made of boxes: a size, a name, and what is in it
            let h = read(at, 16); if h.count < 8 { break }
            var size = h[0..<4].reduce(UInt64(0)) { $0 << 8 | UInt64($1) }
            guard let name = String(bytes: h[4..<8], encoding: .ascii), name.allSatisfy({ $0.isLetter || $0.isNumber || $0 == " " }) else { return film ? unfinished : broken }
            if size == 1, h.count == 16 { size = h[8..<16].reduce(UInt64(0)) { $0 << 8 | UInt64($1) } }
            if name == "moov" || name == "moof" { return other }
            if name == "mdat" { film = true }
            if size < 8 || size > end - at { break }
            at += size
        }
        return film ? unfinished : broken
    }
    public static let unfinished = "This recording was never finished, so it can't be played as it is. That happens when the recording app stops before the file is saved."
}

/// Words for numbers.
public enum Say {
    /// Counted in thousands, the way Finder does it.
    public static func bytes(_ n: Int64) -> String {
        if n < 1000 { return "\(n) B" }
        let unit = ["KB", "MB", "GB", "TB"]; var v = Double(n) / 1000, i = 0
        while v >= 999.5 && i < 3 { v /= 1000; i += 1 }
        return number(v, v < 10 ? 1 : 0) + " " + unit[i]
    }
    private static let whole: NumberFormatter = { let f = NumberFormatter(); f.numberStyle = .decimal; f.maximumFractionDigits = 0; return f }()
    private static let tenth: NumberFormatter = { let f = NumberFormatter(); f.numberStyle = .decimal; f.maximumFractionDigits = 1; f.minimumFractionDigits = 1; return f }()
    static func number(_ v: Double, _ places: Int) -> String { (places == 0 ? whole : tenth).string(from: v as NSNumber) ?? "\(v)" }
    public static func n(_ v: Int) -> String { whole.string(from: v as NSNumber) ?? "\(v)" }
    public static func count(_ v: Int, _ one: String, _ many: String) -> String { n(v) + " " + (v == 1 ? one : many) }
    public static func files(_ v: Int) -> String { count(v, "file", "files") }
    /// Between numbers, where a comma would make them look like one.
    public static let dot = "   ·   "
    public static func files(_ v: Int, _ size: Int64) -> String { files(v) + dot + bytes(size) }
    public static func percent(_ v: Double) -> String { "\(Int((v * 100).rounded()))%" }
    public static func time(_ seconds: Double) -> String {
        let s = seconds.isFinite ? Int(max(0, seconds)) : 0
        return s >= 3600 ? String(format: "%d:%02d:%02d", s / 3600, s / 60 % 60, s % 60) : String(format: "%d:%02d", s / 60, s % 60)
    }
    private static let formats = Shared([String: DateFormatter]())
    public static func date(_ d: Date, _ format: String = "d MMM yyyy") -> String {
        formats.with { all in
            if let f = all[format] { return f.string(from: d) }
            let f = DateFormatter(); f.dateFormat = format; all[format] = f; return f.string(from: d)
        }
    }
}

/// A value that several threads share.
public final class Shared<T>: @unchecked Sendable {
    private var value: T; private let lock = NSLock()
    public init(_ v: T) { value = v }
    public func with<R>(_ f: (inout T) throws -> R) rethrows -> R { lock.lock(); defer { lock.unlock() }; return try f(&value) }
    public var now: T { get { with { $0 } } set { with { $0 = newValue } } }
}
