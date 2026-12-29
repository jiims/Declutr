import Foundation

/// A quick look into Word and PowerPoint files. Reads a few bytes and never runs anything in them.
public enum Office {
    private static func bytes(_ path: String, at: UInt64, _ n: Int) -> [UInt8] {
        guard let f = FileHandle(forReadingAtPath: path) else { return [] }; defer { try? f.close() }
        try? f.seek(toOffset: at); return [UInt8]((try? f.read(upToCount: n)) ?? Data())
    }
    /// Why it couldn't be shown, as far as the file itself tells.
    public static func whyNot(_ path: String) -> String {
        let head = bytes(path, at: 0, 1 << 20), old = head.starts(with: [0xD0, 0xCF, 0x11, 0xE0]), new = head.starts(with: [0x50, 0x4B, 3, 4]), wantsNew = path.lowercased().hasSuffix("x"), what = Media.badge(path) == "Word" ? "Word" : "PowerPoint"
        func has(_ s: String) -> Bool { Data(head).range(of: Data(s.utf8.flatMap { [$0, 0] })) != nil }      // names in the old kind are written with two bytes a letter
        if old, has("EncryptedPackage") || has("EncryptedSummary") || (head.count > 523 && head[512] == 0xEC && head[513] == 0xA5 && head[523] & 1 == 1) { return "This \(what) file needs a password, so it can't be shown here. You can still open it in another app." }
        if head.isEmpty || !(wantsNew ? new : old || new) || new && names(path).isEmpty { return "This \(what) file is damaged, so it can't be shown." }
        return "Your Mac can't show this \(what) file. It may be damaged. You can still open it in another app."
    }
    /// How many slides a .pptx has. Nothing if it doesn't say.
    public static func slides(_ path: String) -> Int? { let n = names(path).filter { $0.hasPrefix("ppt/slides/slide") && $0.hasSuffix(".xml") }.count; return n > 0 ? n : nil }

    /// The list of contents at the end of a zip file, which .docx and .pptx are.
    static func names(_ path: String) -> [String] {
        guard let size = Disk.facts(path)?.size, size > 22 else { return [] }
        func int(_ b: [UInt8], _ at: Int, _ n: Int) -> Int { (0..<n).reduce(0) { $0 | Int(b[at + $1]) << (8 * $1) } }
        let from = max(0, size - 65_557), tail = bytes(path, at: UInt64(from), 65_557); if tail.count < 22 { return [] }
        guard let e = stride(from: tail.count - 22, through: 0, by: -1).first(where: { tail[$0] == 0x50 && tail[$0 + 1] == 0x4B && tail[$0 + 2] == 5 && tail[$0 + 3] == 6 }) else { return [] }
        let long = int(tail, e + 12, 4), at = int(tail, e + 16, 4); if long > 16 << 20 { return [] }
        let d = bytes(path, at: UInt64(at), long); var p = 0, o: [String] = []
        while p + 46 <= d.count, d[p] == 0x50, d[p + 1] == 0x4B, d[p + 2] == 1, d[p + 3] == 2 {
            let n = int(d, p + 28, 2), next = p + 46 + n + int(d, p + 30, 2) + int(d, p + 32, 2); if p + 46 + n > d.count { break }
            o.append(String(decoding: d[(p + 46)..<(p + 46 + n)], as: UTF8.self)); p = next
        }
        return o
    }
}
