import DeclutrCore
import SwiftUI

/// The trim page, over the whole window: pick where a clip starts and ends, then save it as a new clip or in the original's place.
@MainActor @Observable final class Trim {
    let app: AppModel
    let item: Item
    @ObservationIgnored let then: (Item?, Bool) -> Void
    private(set) var card: Card
    /// All from 0 to 1.
    private(set) var from = 0.0
    private(set) var to = 1.0
    private(set) var at = 0.0
    private(set) var all = 0.0
    private(set) var able = false
    private(set) var saving = false
    private(set) var stopping = false
    private(set) var note: String?
    /// 1: the start, 2: the end, 3: the place.
    private(set) var held = 0
    @ObservationIgnored private var starts: [Double] = []
    @ObservationIgnored private var playing = true
    @ObservationIgnored private var past = false
    @ObservationIgnored private var was = 0.0
    @ObservationIgnored private var clock: Timer?
    @ObservationIgnored private var open = true
    @ObservationIgnored private let off = Shared(false)
    static let keys = "Drag the two ends, or play to a spot and press I for the start and O for the end. The arrow keys move 1 second, with Shift 0.1. The start jumps between the places where this video can be cut without losing quality."

    init(_ app: AppModel, _ i: Item, then: @escaping (Item?, Bool) -> Void) {
        self.app = app; item = i; self.then = then; card = Card(i, app); card.play(true)
        clock = Timer.scheduledTimer(withTimeInterval: 0.08, repeats: true) { [weak self] _ in MainActor.assumeIsolated { self?.beat() } }
        Task { [weak self] in
            var s: [Double] = [], why: String?; do { s = try await Trimmer.starts(i.path) } catch { why = Trimmer.why(error) }
            guard let self, self.open else { return }; self.starts = s; self.able = why == nil; self.note = why
        }
    }
    private var film: Player? { card.player.flatMap { $0.size.width > 0 ? $0 : nil } }
    private var least: Double { min(1, 0.5 / max(0.5, all)) }
    var can: Bool { all > 0 && able && !saving && (to - from) * all < all - 0.05 }
    static func exact(_ s: Double) -> String { let t = Int(((s + 1e-6) * 10).rounded(.down)); return Say.time(Double(t / 10)) + ".\(t % 10)" }
    var words: String { all == 0 ? " " : Self.exact(from * all) + " to " + Self.exact(to * all) + Say.dot + Self.exact((to - from) * all) + " long" + Say.dot + "now at " + Self.exact(at * all) }

    private func beat() {
        guard !saving, let p = film else { return }; if all == 0 { all = p.length; if all == 0 { return } }; if held != 0 { return }; let now = p.at, a = from * all, b = to * all
        if playing, !past && now >= b - 0.03 || now + 0.5 < was && now < a - 0.05 { past = false; go(a); return }; was = now; at = min(1, now / all)      // plays the chosen part over and over
    }
    private func go(_ s: Double) { guard let p = film else { return }; was = max(0, min(all - 0.1, s)); if held != 0 { p.scrub(was) } else { p.jump(was) } }
    private func snap(_ v: Double) -> Double { all == 0 || starts.isEmpty ? v : Trimmer.snap(starts, v * all) / all }

    func grab(_ which: Int) { if !saving, all > 0 { held = which } }
    func drag(_ v: Double) { let v = max(0, min(1, v)); if held == 1 { from = snap(max(0, min(v, to - least))); at = from } else if held == 2 { to = min(1, max(v, from + least)); at = to } else if held == 3 { at = v } else { return }; go(at * all); past = held == 3 && at > to }
    func drop() { if held == 0 { return }; held = 0; film?.release() }
    func set(start: Bool) { if saving || all == 0 { return }; if start { from = snap(max(0, min(at, 1 - least))); if to < from + least { to = 1 } } else { to = min(1, max(at, least)); if from > to - least { from = 0 } }; past = false }
    func press(_ key: String, shift: Bool) -> Bool {
        if key == "Escape" { cancel(); return true }; if saving { return true }
        switch key {
        case "Space": playing.toggle(); card.pause(!playing)
        case "I": set(start: true)
        case "O": set(start: false)
        case "Left", "Right": if all > 0 { at = max(0, min(1, at + (key == "Left" ? -1 : 1) * (shift ? 0.1 : 1) / all)); go(at * all); past = at > to }
        case app.settings.keys[.mute]: app.toggleSound(card.player)
        default: break
        }
        return true
    }
    func cancel() { if saving { stopping = true; off.now = true } else { close(nil, false) } }
    /// The app is closing.
    func leave() { off.now = true; card.close() }
    private func close(_ made: Item?, _ replaced: Bool) { open = false; clock?.invalidate(); card.close(); app.trimming = nil; then(made, replaced); app.touch() }

    func save(replace: Bool) {
        if !can { return }; saving = true; stopping = false; off.now = false; card.close(); note = "Saving the clip"; app.work(1); let a = from * all, b = to * all, all = all, i = item, store = app.store, off = off
        Task {
            let (made, why) = await Trimmer.save(store, i, from: a, to: b, of: all, replace: replace, part: { p in DispatchQueue.main.async { if self.saving { self.note = self.stopping ? "Stopping" : p >= 0.999 ? "Checking the clip" : "Saving the clip, " + Say.percent(p) } } }, stop: { off.now })
            saving = false; stopping = false; defer { app.work(-1) }
            guard let made else { note = why.map { $0.hasSuffix(".") ? $0 : $0 + "." }; if !app.leaving { card = Card(i, app); card.play(playing); go(a) }; return }
            app.include(made.item); close(made.item, made.replaced); app.say(!made.replaced ? "Saved as " + made.item.name + "." : "Trimmed. The original is in the Mac Trash.")
        }
    }
}

/// A timeline with a handle for the start, one for the end, and a line for what is on screen.
struct Ends: View {
    let t: Trim
    var body: some View {
        GeometryReader { g in
            let edge = 16.0, long = max(1, g.size.width - 2 * edge), a = edge + t.from * long, b = edge + t.to * long
            ZStack(alignment: .leading) {
                RoundedRectangle(cornerRadius: 5).fill(Look.hair).frame(width: long, height: 10).offset(x: edge)
                Rectangle().fill(Look.green).frame(width: max(0, b - a), height: 10).offset(x: a)
                RoundedRectangle(cornerRadius: 1.5).fill(Look.markOne).frame(width: 3, height: 34).offset(x: edge + t.at * long - 1.5)
                RoundedRectangle(cornerRadius: 5).fill(Look.strong).frame(width: 12, height: 34).offset(x: a - 12)
                RoundedRectangle(cornerRadius: 5).fill(Look.strong).frame(width: 12, height: 34).offset(x: b)
            }.frame(maxHeight: .infinity).contentShape(Rectangle()).gesture(DragGesture(minimumDistance: 0).onChanged { d in
                if t.held == 0 { let x = d.startLocation.x, p = abs(x - a + 6), q = abs(x - b - 6); t.grab(min(p, q) > 14 ? 3 : p < q ? 1 : 2) }
                t.drag((d.location.x - edge + (t.held == 1 ? 6 : t.held == 2 ? -6 : 0)) / long)
            }.onEnded { _ in t.drop() })
        }.frame(height: 40).accessibilityElement().accessibilityLabel("Start and end of the clip").accessibilityValue(t.words)
    }
}

struct TrimView: View {
    let t: Trim
    var body: some View {
        let _ = t.app.tick
        VStack(spacing: 8) {
            T("Trim " + t.item.name, 18, bold: true).padding(.top, 16)
            GeometryReader { g in let s = t.card.fit(g.size); CardFace(card: t.card).id(t.card.id).frame(width: s.width, height: s.height).frame(width: g.size.width, height: g.size.height).contentShape(Rectangle()).onTapGesture { _ = t.press("Space", shift: false) } }
            Ends(t: t).frame(maxWidth: 1000).disabled(t.saving)
            T(t.words, 15, bold: true).monospacedDigit()
            W(t.note ?? Trim.keys, 13, t.note == nil ? Look.soft : Look.text).multilineTextAlignment(.center).frame(minHeight: 34)
            SoundBar(app: t.app, player: t.card.player)
            HStack(spacing: 8) {
                Quiet("Start here") { t.set(start: true) }.help("The clip starts at what you see now (I)"); Quiet("End here") { t.set(start: false) }.help("The clip ends at what you see now (O)")
                Btn("Save as a new clip", Look.green, Look.ink) { t.save(replace: false) }.disabled(!t.can).help("The original stays as it is")
                Btn("Replace the original", Look.yellow, Look.ink) { t.save(replace: true) }.disabled(!t.can).help("The original goes to the Mac Trash, where you can still get it back")
                Quiet(t.saving ? "Stop (Esc)" : "Cancel (Esc)", go: t.cancel)
            }.padding(.vertical, 10)
        }.padding(.horizontal, 32).padding(.bottom, 10).frame(maxWidth: .infinity, maxHeight: .infinity).background(Look.back)
    }
}

struct ShrinkView: View {
    let app: AppModel
    var body: some View {
        let _ = app.tick
        if let s = app.shrinker {
            let l = s.clips.filter { $0.now.step != .idle || $0.item.status != .gone && $0.item.status != .bin && $0.worth(s.full) }.sorted { $0.item.size > $1.item.size }, idle = l.filter { $0.now.step == .idle }, left = l.filter { $0.now.step == .waiting || $0.now.step == .working }.count
            Frame(app: app, title: "Shrink videos", sub: "Makes a smaller copy, then puts the original in the Mac Trash. The filming date stays. The place it was filmed isn't copied.") {
                Quiet(s.full ? "Picture: as big as now" : "Picture: 1080p at most") { s.full.toggle(); app.settings.fullSize = s.full; app.settings.save(); app.touch() }.disabled(left > 0).help("1080p saves the most. As big as now keeps 4K videos in 4K.")
                Bold("Shrink all") { app.confirm("Shrink " + Say.count(idle.count, "video", "videos") + "?", "This can take a while. Each original goes to the Mac Trash once its smaller version is ready and checked, so you can still get it back.", "Shrink them") { idle.forEach(s.add); app.touch() } }.disabled(idle.isEmpty)
            } content: { VStack(alignment: .leading, spacing: 12) { W(words(s, l, idle, left), 14, Look.soft).padding(.leading, 4); Rows { ForEach(l) { ClipRow(app: app, s: s, c: $0) } } } }
        } else { Frame(app: app, title: "Shrink videos", sub: "Still looking through your folders. This starts by itself when that has finished.") {} content: { Color.clear } }
    }
    func words(_ s: Shrinker, _ l: [Clip], _ idle: [Clip], _ left: Int) -> String {
        let save = idle.reduce(0) { $0 + $1.item.size - $1.after(s.full) }, got = l.filter { $0.now.step == .done }.reduce(0) { $0 + $1.item.size - $1.now.now }; var o = s.looked ? "" : "Checking your videos, \(s.seen) of \(s.all). "
        if left > 0 { o += Say.count(left, "video", "videos") + " to go. You can carry on swiping. " }; if got > 0 { o += "Saved " + Say.bytes(got) + " so far. The space is free once you empty the Mac Trash. " }
        if !idle.isEmpty { o += "Shrinking " + (idle.count == 1 ? "this one" : "these \(idle.count)") + " would save about " + Say.bytes(save) + "." } else if s.looked, left == 0, got == 0 { o += "No videos here that would get much smaller. Only MP4 and MOV files are looked at, and HDR and 360 degree videos are left alone." }
        return o
    }
}
struct ClipRow: View {
    let app: AppModel, s: Shrinker, c: Clip
    var body: some View {
        let _ = app.tick; let n = c.now, i = c.item, t = c.target(s.full), runs = n.step == .working, waits = n.step == .waiting; func size(_ w: Int, _ h: Int) -> String { c.turned ? "\(h) x \(w)" : "\(w) x \(h)" }
        let line = n.step == .done ? "Now " + Say.bytes(n.now) + ", saved " + Say.bytes(i.size - n.now) : n.step == .failed ? n.note + "." : runs || waits ? (n.cancel ? "Stopping" : waits ? "Waiting for its turn" : n.part >= 0.999 ? "Checking the new one" : "Shrinking, " + Say.percent(n.part))
            : Say.bytes(i.size) + " now, about " + Say.bytes(c.after(s.full)) + " after" + Say.dot + Say.time(c.seconds) + Say.dot + size(c.w, c.h) + (t.w == c.w ? "" : " to " + size(t.w, t.h))
        return Strip { Pic(app: app, item: i, w: 72, h: 72, r: 12) } middle: {
            VStack(alignment: .leading, spacing: 0) { T(i.name, 16, bold: true); W(line, 14, Look.soft); if runs { GeometryReader { g in RoundedRectangle(cornerRadius: 3).fill(Look.hair); RoundedRectangle(cornerRadius: 3).fill(Look.markOne).frame(width: g.size.width * n.part) }.frame(height: 6).padding(.top, 6) } }
        } right: { Btn(n.step == .done ? "Done" : n.step == .failed ? "Try again" : runs || waits ? "Stop" : "Shrink", n.step == .done ? Look.green : runs || waits ? Look.lilac : Look.yellow, Look.ink) { runs || waits ? c.cancel() : s.add(c); app.touch() }.disabled(n.step == .done || n.cancel) }
    }
}
