import DeclutrCore
import SwiftUI

/// One file over the whole window. The arrows go through its group. `then` gets the one it was closed on.
@MainActor @Observable final class Large {
    let app: AppModel
    let browsing: Bool
    let bestFirst: Bool
    /// Only this document, over the whole window.
    let reading: Bool
    let then: (Item) -> Void
    private(set) var list: [Item]
    private(set) var n: Int
    private(set) var card: Card
    @ObservationIgnored private var playing: Bool
    init(_ app: AppModel, _ list: [Item], at: Item, browsing: Bool, bestFirst: Bool = false, reading: Bool = false, then: @escaping (Item) -> Void) {
        self.app = app; self.list = list; self.browsing = browsing; self.bestFirst = bestFirst; self.reading = reading; self.then = then; let first = list.firstIndex(of: at) ?? 0; n = first; playing = app.settings.autoPlay; card = Card(list[first], app); if card.moves { card.play(playing) }
    }
    var item: Item { list[n] }
    private func show() { card.close(); card = Card(item, app); playing = app.settings.autoPlay; if card.moves { card.play(playing) } }
    func close() { card.close() }
    func done() { close(); app.large = nil; then(item); app.touch() }
    func step(_ by: Int) { if reading { card.paper?.turn(by); return }; n = (n + by + list.count) % list.count; show() }
    func toggle(_ s: Status) { if item.status != .gone, !item.missing { app.set(item, item.status == s ? .none : s) } }
    func open() { playing = false; card.pause(true); app.open(item) }
    /// Up: first out of the Bin, then keep.
    func binOrKeep(_ bin: Bool) { let to: Status = bin ? .bin : item.status == .bin ? .none : .keep; if item.status != .gone, !item.missing, item.status != to { app.set(item, to) } }
    func play() { if reading { done(); return }; guard card.moves else { return }; playing.toggle(); card.pause(!playing) }
    func trim() {
        guard card.player != nil, app.canTrim(item) else { return }; let me = self; card.close(); app.large = nil
        app.showTrim(item) { made, replaced in if let made, replaced { me.list[me.n] = made }; me.show(); me.app.large = me }
    }
    func press(_ key: String, held: Bool, shift: Bool) -> Bool {
        switch key {
        case "Space" where card.moves: if !held { play() }
        case "Escape", "Return", "Space": done()
        case "Left": step(-1)
        case "Right": step(1)
        case "Down" where !browsing: binOrKeep(true)
        case "Up" where !browsing: binOrKeep(false)
        case app.settings.keys[.mute] where card.player != nil: app.toggleSound(card.player)
        default: _ = card.paper?.press(key)
        }
        return true
    }
}

struct LargeView: View {
    let large: Large; var app: AppModel { large.app }
    var body: some View {
        let _ = app.tick; let i = large.item
        VStack(spacing: 8) {
            GeometryReader { g in let s = large.card.paper != nil ? CGSize(width: min(g.size.width, 1100), height: g.size.height) : large.card.fit(g.size); CardFace(card: large.card).id(large.card.id).frame(width: s.width, height: s.height).frame(width: g.size.width, height: g.size.height).contentShape(Rectangle()).onTapGesture { large.play() } }.padding(EdgeInsets(top: 20, leading: 24, bottom: 0, trailing: 24))
            T((large.reading ? "" : Say.n(large.n + 1) + " of " + Say.n(large.list.count) + (large.n == 0 && large.bestFirst ? ", the best one" : "") + Say.dot) + i.name + Say.dot + Say.bytes(i.size), 14, Look.soft).padding(.horizontal, 24)
            if let p = large.card.player { PlayerBar(app: app, player: p, item: i, trim: large.trim).padding(.horizontal, 40) } else if let p = large.card.paper { PaperBar(paper: p) }
            HStack(spacing: 8) {
                if !large.reading { Quiet("← Previous") { large.step(-1) } }
                if large.reading { Quiet("Open in another app", go: large.open) } else if large.browsing {
                    mark("Bin", .bin, Look.pink); mark("Later", .later, Look.lilac); mark("Keep", .keep, Look.green)
                    Quiet("Open", go: large.open)
                } else {
                    let binned = i.status == .bin, kept = i.status == .keep
                    Btn(binned ? "✓ In the Bin" : "↓ Put in the Bin", binned ? Look.pink : Look.panel, binned ? Look.ink : Look.text) { large.binOrKeep(true) }
                    Btn(binned ? "↑ Take back" : kept ? "✓ Kept" : "↑ Keep", kept ? Look.green : Look.panel, kept ? Look.ink : Look.text) { large.binOrKeep(false) }
                }
                if !large.reading { Quiet("Next →") { large.step(1) } }; Quiet("Close (Esc)", go: large.done)
            }.padding(EdgeInsets(top: 4, leading: 0, bottom: 20, trailing: 0))
        }.frame(maxWidth: .infinity, maxHeight: .infinity).background(Look.back)
    }
    func mark(_ s: String, _ st: Status, _ c: Color) -> some View { let on = large.item.status == st; return Btn(on ? "✓ " + s : s, on ? c : Look.panel, on ? Look.ink : Look.text) { large.toggle(st) }.help(on ? "Click again to undo" : "") }
}
