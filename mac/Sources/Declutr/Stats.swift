import DeclutrCore
import SwiftUI

struct Part { let name: String, color: Color; var down = false; let of: (Tally) -> Double }

/// Upright columns, stacked when there is more than one part. Parts that go down hang from a zero line in the middle. Point at a column to read its numbers.
struct Columns: View {
    let slots: [Slot], parts: [Part], bytes: Bool, say: (Double) -> String
    @State private var over: Int?
    private let left = 62.0, bottom = 24.0, top = 10.0
    private var split: Bool { parts.contains(where: \.down) }
    private static func axis(_ v: Double, _ bytes: Bool) -> String { if !bytes { return Say.n(Int(v)) }; if v == 0 { return "0" }; var v = v, i = 0; while v >= 1000, i < 4 { v /= 1000; i += 1 }; return String(format: "%g", (v * 100).rounded() / 100) + " " + ["B", "KB", "MB", "GB", "TB"][i] }
    var body: some View {
        GeometryReader { g in
            let band = max(1, (g.size.width - left) / Double(slots.count))
            Canvas { c, size in draw(c, size, band) }.contentShape(Rectangle())
                .onContinuousHover { p in if case .active(let at) = p { let n = Int((at.x - left) / band); over = at.x >= left && n < slots.count ? n : nil } else { over = nil } }
                .overlay(alignment: .topLeading) {
                    if let n = over { let x = left + band * (Double(n) + 0.5), right = x > g.size.width * 0.6
                        VStack(alignment: .leading, spacing: 1) { T(slots[n].full, 13, Look.onStrong, bold: true); ForEach(parts, id: \.name) { p in T((parts.count > 1 ? p.name + ": " : "") + say(p.of(slots[n].t)), 13, Look.onStrong) } }.padding(.horizontal, 12).padding(.vertical, 8).background(Look.strong, in: RoundedRectangle(cornerRadius: 10)).fixedSize()
                            .frame(width: 0, alignment: right ? .trailing : .leading).offset(x: right ? x - 14 : x + 14, y: 16).allowsHitTesting(false) }
                }
        }.frame(height: split ? 280 : 220).accessibilityElement().accessibilityLabel(parts.map(\.name).joined(separator: ", ")).accessibilityValue(slots.filter { s in parts.contains { $0.of(s.t) > 0 } }.suffix(12).map { s in s.full + ": " + parts.map { $0.name + " " + say($0.of(s.t)) }.joined(separator: ", ") }.joined(separator: ". "))
    }
    private func draw(_ c: GraphicsContext, _ size: CGSize, _ band: Double) {
        let h = size.height - bottom; func sum(_ s: Slot, _ down: Bool) -> Double { parts.filter { $0.down == down }.reduce(0) { $0 + $1.of(s.t) } }
        let most = slots.map { max(sum($0, false), sum($0, true)) }.max() ?? 0, step = Sums.step(split ? most * 2 : most, bytes: bytes), high = max(step, (most / step).rounded(.up) * step), low = split ? -high : 0; func y(_ v: Double) -> Double { h - (v - low) / (high - low) * (h - top) }
        if let n = over { c.fill(Path(CGRect(x: left + band * Double(n), y: top, width: band, height: h - top)), with: .color(Look.hair.opacity(0.6))) }
        func words(_ s: String) -> GraphicsContext.ResolvedText { c.resolve(Text(verbatim: s).font(Look.font(12)).foregroundStyle(Look.soft)) }
        for v in stride(from: low, through: high + step / 2, by: step) { let at = y(v).rounded() + 0.5; c.stroke(Path { $0.move(to: CGPoint(x: left, y: at)); $0.addLine(to: CGPoint(x: size.width, y: at)) }, with: .color(split && abs(v) < step / 2 ? Look.soft : Look.hair), lineWidth: 1); c.draw(words(Self.axis(abs(v), bytes)), at: CGPoint(x: left - 10, y: at), anchor: .trailing) }
        let bar = max(1, min(24, band * 0.7)); var end = -100.0
        for (n, s) in slots.enumerated() {
            let x = left + band * Double(n) + (band - bar) / 2
            for down in [false, true] {
                let shown = parts.filter { $0.down == down && $0.of(s.t) > 0 }, way = down ? 1.0 : -1.0; var done = 0.0
                for (k, p) in shown.enumerated() {      // from the zero line outwards, with only the far end rounded
                    let v = p.of(s.t); var a = y(-way * done); let b = y(-way * (done + v)); done += v; if k > 0 { a += way * 2 } else if split { a += down ? 2 : -1 }
                    let tall = max(1, (b - a) * way), r = k == shown.count - 1 ? min(4, tall, bar / 2) : 0, box = CGRect(x: x, y: down ? a : a - tall, width: bar, height: tall)
                    c.fill(UnevenRoundedRectangle(topLeadingRadius: down ? 0 : r, bottomLeadingRadius: down ? r : 0, bottomTrailingRadius: down ? r : 0, topTrailingRadius: down ? 0 : r).path(in: box), with: .color(p.color))
                }
            }
            let t = words(s.short), w = t.measure(in: size).width, l = left + band * (Double(n) + 0.5) - w / 2; if l >= end + 12, l + w <= size.width + 2 { c.draw(t, at: CGPoint(x: l, y: h + 6), anchor: .topLeading); end = l + w }
        }
    }
}

struct StatsView: View {
    let app: AppModel
    @State private var period = Period.all
    // One line each: Swift 6.4 gives closures that share a "static let" all the first one's code.
    static let bin = Part(name: "Binned", color: Look.markBin, down: true) { Double($0.binned) }
    static let moved = Part(name: "Moved", color: Look.markMove) { Double($0.filed) }
    static let later = Part(name: "Saved for later", color: Look.markLater) { Double($0.later) }
    static let keep = Part(name: "Kept", color: Look.markKeep) { Double($0.kept) }
    var body: some View {
        let _ = app.tick; let events = app.store.all(), s = Sums(events, period), a = s.all, wait = app.store.waiting(), streak = app.store.streak()
        Frame(app: app, title: "Stats", sub: "Worked out on this Mac, from your own swipes.") { Options(names: ["7 days", "30 days", "12 months", "All time"], chosen: period.rawValue) { period = Period(rawValue: $0)! } } content: {
            ScrollView { VStack(spacing: 12) {
                HStack(spacing: 12) {
                    number(Look.green, "Space cleared", Say.bytes(a.clearedBytes), Say.files(a.cleared) + " sent to the Mac Trash" + (a.shrunk > 0 ? " and " + Say.count(a.shrunk, "video", "videos") + " made smaller" : "") + ". The space is free once you empty that too.", 46)
                    number(Look.pink, "Waiting in the Bin now", Say.bytes(wait.bytes), Say.files(wait.n) + " in all your folders. Empty the Bin to clear them.", 46)
                }.frame(height: 158)
                HStack(spacing: 12) { number(Look.pink, "Binned", Say.n(a.binned), Say.bytes(a.binnedBytes), 30); number(Look.green, "Kept", Say.n(a.kept), "", 30); number(Look.lilac, "Saved for later", Say.n(a.later), "", 30); number(Look.yellow, "Moved", Say.n(a.filed), "", 30); number(Look.blue, "Days in a row", Say.n(streak), streak == 0 ? "Swipe one to start" : "", 30) }.frame(height: 118)
                if a.swipes == 0 && a.clearedBytes == 0 { box("Nothing to show yet", "Swipe a few files, or choose a longer time.") {} } else { charts(s, events) }
            }.padding(.trailing, 10) }
        }
    }
    @ViewBuilder func charts(_ s: Sums, _ events: [Event]) -> some View {
        let a = s.all, swiped = [Self.bin, Self.keep, Self.later, Self.moved], three = [Self.bin, Self.moved, Self.later, Self.keep]
        box("What you swiped", "Binned goes down from the middle, everything else goes up.") { VStack(alignment: .leading, spacing: 8) { HStack(spacing: 16) { ForEach(swiped, id: \.name) { p in HStack(spacing: 6) { RoundedRectangle(cornerRadius: 3).fill(p.color).frame(width: 11, height: 11); T(p.name, 13, Look.soft) } } }; Columns(slots: s.slots, parts: swiped, bytes: false) { Say.n(Int($0)) } } }
        box("Space cleared", "Files sent to the Mac Trash, and what shrinking videos saved.") { Columns(slots: s.slots, parts: [Part(name: "Cleared", color: Look.markOne) { Double($0.clearedBytes) }], bytes: true) { Say.bytes(Int64($0)) } }
        HStack(alignment: .top, spacing: 12) {
            box("Time of day", "When you swipe.") { Columns(slots: s.hours, parts: [Part(name: "Swiped", color: Look.markOne) { Double($0.swipes) }], bytes: false) { Say.count(Int($0), "swipe", "swipes") } }
            box("By kind", "The share of each that you binned.") { VStack(spacing: 12) { ForEach(Array(["Photos", "Screenshots", "Videos", "Documents"].enumerated()), id: \.offset) { k, n in share(n, s.kinds[k], three) } } }
        }
        if !s.folders.isEmpty { HStack(alignment: .top, spacing: 12) { box("Folders you cleared the most from", nil) { bars(s.folders) }; box("Biggest files you cleared", nil) { bars(s.biggest) } } }
        let facts = [("Share you bin", a.swipes == 0 ? "–" : Say.percent(Double(a.binned) / Double(a.swipes))), ("Average binned file", a.binned == 0 ? "–" : Say.bytes(a.binnedBytes / Int64(a.binned))), ("Swipes on a day you swipe", s.activeDays == 0 ? "–" : Say.n(Int((Double(a.swipes) / Double(s.activeDays)).rounded()))), ("Days you swiped", Say.n(s.activeDays)), ("Busiest day", s.bestCount == 0 ? "–" : Say.date(s.bestDay) + ", " + Say.count(s.bestCount, "swipe", "swipes")), ("Most days in a row", Say.n(s.longestRun))]
        box("More numbers", nil) { LazyVGrid(columns: Array(repeating: GridItem(.flexible(), alignment: .topLeading), count: 3), alignment: .leading, spacing: 14) { ForEach(facts, id: \.0) { f in VStack(alignment: .leading, spacing: 0) { T(f.0, 14, Look.soft); W(f.1, 20, bold: true) } } } }
        let rows = s.slots.reversed().filter { $0.t.swipes > 0 || $0.t.clearedBytes > 0 }.prefix(60).map { x in [x.full] + line(x.t) } + [["Total"] + line(a)]
        box("The numbers", nil) { VStack(alignment: .leading, spacing: 10) {
            row(["", "Swiped", "Binned", "Moved", "Later", "Kept", "Space cleared"], Look.soft, false); ForEach(Array(rows.enumerated()), id: \.offset) { n, r in row(r, Look.text, n == rows.count - 1) }
            Btn("Save for a spreadsheet (CSV)", Look.back) { save(events) }.padding(.top, 6)
        } }
    }
    func line(_ t: Tally) -> [String] { [t.swipes, t.binned, t.filed, t.later, t.kept].map(Say.n) + [Say.bytes(t.clearedBytes)] }
    func row(_ r: [String], _ c: Color, _ bold: Bool) -> some View { HStack(spacing: 8) { ForEach(Array(r.enumerated()), id: \.offset) { n, s in T(s, 14, c, bold: bold).monospacedDigit().frame(maxWidth: .infinity, alignment: n == 0 ? .leading : .trailing) } } }
    func box<V: View>(_ title: String, _ sub: String?, @ViewBuilder _ what: () -> V) -> some View { VStack(alignment: .leading, spacing: 0) { T(title, 17, bold: true); if let sub { W(sub, 13, Look.soft) }; what().padding(.top, 12) }.padding(.horizontal, 22).padding(.vertical, 16).frame(maxWidth: .infinity, alignment: .leading).background(Look.panel, in: RoundedRectangle(cornerRadius: 24)) }
    func number(_ back: Color, _ title: String, _ big: String, _ sub: String, _ size: CGFloat) -> some View { VStack(alignment: .leading, spacing: 0) { T(title, 16, Look.ink, bold: true); T(big, size, Look.ink, bold: true).minimumScaleFactor(0.6); if !sub.isEmpty { W(sub, 14, Look.inkSoft) } }.padding(.horizontal, 20).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading).background(back, in: RoundedRectangle(cornerRadius: 24)) }
    /// One bar split into binned, moved, later and kept. The words above it carry the numbers.
    func share(_ name: String, _ t: Tally, _ parts: [Part]) -> some View {
        let some = parts.filter { $0.of(t) > 0 }
        return VStack(spacing: 6) { HStack { T(name, 14, bold: true); Spacer(); T(t.swipes == 0 ? "None yet" : Say.percent(Double(t.binned) / Double(t.swipes)) + " binned", 14, Look.soft) }
            GeometryReader { g in HStack(spacing: 2) { if some.isEmpty { RoundedRectangle(cornerRadius: 4).fill(Look.hair) }; ForEach(some, id: \.name) { p in RoundedRectangle(cornerRadius: 4).fill(p.color).frame(width: max(4, (g.size.width - 2 * Double(some.count - 1)) * p.of(t) / Double(t.swipes))) } } }.frame(height: 14).clipped()
        }.contentShape(Rectangle()).help(([name] + some.map { $0.name + ": " + Say.n(Int($0.of(t))) + " (" + Say.percent($0.of(t) / Double(t.swipes)) + ")" }).joined(separator: "\n"))
    }
    func bars(_ l: [(String, Int64)]) -> some View { let most = Double(max(1, l.map(\.1).max() ?? 1)); return VStack(spacing: 11) { ForEach(l, id: \.0) { x in VStack(spacing: 5) { HStack { T((x.0 as NSString).lastPathComponent, 14); Spacer(minLength: 10); T(Say.bytes(x.1), 14) }; GeometryReader { g in UnevenRoundedRectangle(bottomTrailingRadius: 4, topTrailingRadius: 4).fill(Look.markOne).frame(width: max(3, g.size.width * Double(x.1) / most)) }.frame(height: 8) }.contentShape(Rectangle()).help(x.0 + "\n" + Say.bytes(x.1)) } } }
    func save(_ events: [Event]) {
        let p = NSSavePanel(); p.nameFieldStringValue = About.name + " stats " + Say.date(Date(), "yyyy-MM-dd") + ".csv"; guard p.runModal() == .OK, let u = p.url else { return }
        do { try Data([0xEF, 0xBB, 0xBF] + Array(Sums.csv(events).utf8)).write(to: u, options: .atomic); app.say("Saved to " + u.path) } catch { app.say("Your Mac couldn't save it there.") }
    }
}
