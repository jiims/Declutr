import Foundation

public enum Act: String, CaseIterable, Sendable { case bin, keep, later, undo, play, mute, open, show, move }

/// Keys are kept by name: "Left", "Space", "M".
public final class Settings {
    public static let defaults: [Act: String] = [.bin: "Left", .keep: "Right", .later: "Up", .undo: "Down", .play: "Space", .mute: "M", .open: "Return", .show: "E", .move: "F"]
    public var keys = Settings.defaults
    public var folders: [String] = [], skip: [String] = []
    public var theme = "system", moveTo = ""
    public var muted = false, autoPlay = true, fullSize = false, welcomed = false
    public var gridSize = 170.0
    /// 1 to 100. Silence is `muted`, so that the level comes back.
    public var volume = 80
    private let file: String

    public init(dir: String) {
        file = dir + "/settings.txt"
        guard let text = try? String(contentsOfFile: file, encoding: .utf8) else { return }
        var read = keys
        for line in text.split(separator: "\n") {
            guard let eq = line.firstIndex(of: "=") else { continue }
            let k = String(line[..<eq]), v = Lines.plain(String(line[line.index(after: eq)...]))
            switch k {
            case "folder": if !v.isEmpty { folders.append(v) }
            case "skip": if !v.isEmpty { skip.append(v) }
            case "theme": theme = v
            case "moveto": moveTo = v
            case "muted": muted = v == "yes"
            case "autoplay": autoPlay = v == "yes"
            case "fullsize": fullSize = v == "yes"
            case "welcomed": welcomed = v == "yes"
            case "gridsize": gridSize = min(420, max(90, Double(v) ?? 170))
            case "volume": volume = min(100, max(1, Int(v) ?? 80))
            default: if k.hasPrefix("key."), let a = Act(rawValue: String(k.dropFirst(4))), Self.allowed(v) { read[a] = v }
            }
        }
        if Set(read.values).count == read.count { keys = read }
    }

    @discardableResult public func save() -> Bool {
        func yes(_ b: Bool) -> String { b ? "yes" : "no" }
        var o = ["theme=" + theme, "moveto=" + Lines.safe(moveTo), "muted=" + yes(muted), "autoplay=" + yes(autoPlay), "fullsize=" + yes(fullSize), "welcomed=" + yes(welcomed), "gridsize=\(Int(gridSize))", "volume=\(volume)"]
        o += folders.map { "folder=" + Lines.safe($0) } + skip.map { "skip=" + Lines.safe($0) } + Act.allCases.map { "key." + $0.rawValue + "=" + Lines.safe(keys[$0]!) }
        return (try? (o.joined(separator: "\n") + "\n").write(toFile: file, atomically: true, encoding: .utf8)) != nil
    }

    public static func allowed(_ k: String) -> Bool { !k.isEmpty && k != "Escape" && k != "Tab" }

    /// Two actions never share a key: the action that had it gets the other one's old key.
    @discardableResult public func setKey(_ a: Act, _ k: String) -> Bool {
        guard Self.allowed(k) else { return false }
        for (other, key) in keys where other != a && key == k { keys[other] = keys[a] }
        keys[a] = k; return true
    }
    public func act(for key: String) -> Act? { keys.first { $0.value == key }?.key }

    /// When someone puts Keep on the left arrow and Bin on the right, dragging and the buttons turn round too.
    public var mirrored: Bool { keys[.keep] == "Left" && keys[.bin] == "Right" }
}
