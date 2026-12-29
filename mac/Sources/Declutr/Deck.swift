import DeclutrCore
import SwiftUI

/// The swipe page: one file at a time.
@MainActor @Observable final class Deck {
    struct Past { let item: Item, before: Status, trip: Trip? }
    let app: AppModel
    let title: String
    let later: Bool
    @ObservationIgnored let belongs: (Item) -> Bool
    private(set) var queue: [Item] = []
    private(set) var past: [Past] = []
    private(set) var pos = 0
    private(set) var order: Order
    private(set) var now: Card?
    private(set) var next: Card?
    private(set) var leaving: [Card] = []
    @ObservationIgnored var room = CGSize(width: 800, height: 600)
    @ObservationIgnored private var paused = false
    @ObservationIgnored private var returning = false
    @ObservationIgnored private var away = false
    @ObservationIgnored private var wait: Task<Void, Never>?
    @ObservationIgnored private var ahead: Task<Void, Never>?

    init(_ app: AppModel, _ title: String, order: Order = .biggest, later: Bool = false, belongs: @escaping (Item) -> Bool) {
        self.app = app; self.title = title; self.order = order; self.later = later; self.belongs = belongs; queue = fresh(); show(nil)
    }
    var current: Item? { pos < queue.count ? queue[pos] : nil }
    private func fresh() -> [Item] { let want: Status = later ? .later : .none; return order.sort(app.snap.filter { !$0.missing && $0.status == want && belongs($0) }) }

    /// The scan found more, or the order changed. What is on screen and what was swiped stays.
    func refill(keep: Bool) {
        let head = Array(queue.prefix(pos + (keep && current != nil ? 1 : 0))), had = Set(head); queue = head + fresh().filter { !had.contains($0) }
        if keep, now != nil { next?.close(); next = nil; prepare() } else { now?.close(); now = nil; show(nil) }
    }
    /// Back from another page, such as the Bin. What was taken back there comes round again, and the rest can still be undone.
    func resume() {
        if !away { return }; away = false
        let want: Status = later ? .later : .none, at = current; past = past.filter { $0.trip != nil || $0.item.status != want }
        now?.close(); next?.close(); now = nil; next = nil; leaving = []; returning = false
        let head = past.map(\.item), had = Set(head); var f = fresh().filter { !had.contains($0) }; if let at, let n = f.firstIndex(of: at) { f.remove(at: n); f.insert(at, at: 0) }
        queue = head + f; pos = head.count; show(nil)
    }
    /// Another page comes on top: nothing may go on playing underneath.
    func leave() { away = true; wait?.cancel(); ahead?.cancel(); now?.close(); next?.close() }
    func nextOrder() { order = Order(rawValue: (order.rawValue + 1) % 4)!; refill(keep: false) }

    private func show(_ entering: Card?) {
        wait?.cancel(); paused = !app.settings.autoPlay
        if let i = current {
            let c = now ?? entering ?? Card(i, app); now = c; c.opacity = 1
            if c.item.gif { startVideo() } else if c.item.video { wait = Task { [weak self] in try? await Task.sleep(for: .milliseconds(250)); if !Task.isCancelled { self?.startVideo() } } }
        }
        prepare()
    }
    private func prepare() {
        if next == nil, pos + 1 < queue.count { next = Card(queue[pos + 1], app) }
        ahead?.cancel(); let more = queue.dropFirst(pos + 2).prefix(2).filter { !$0.document }; ahead = Task { [pics = app.pics] in for i in more { _ = await pics.get(i, Pictures.card, last: true) } }
    }

    func decide(_ s: Status) {
        guard let i = current, now != nil, !returning else { return }
        if i.missing { queue.remove(at: pos); pos -= 1 } else { past.append(Past(item: i, before: i.status, trip: nil)); app.set(i, s) }
        let l = Self.label(s); fling(side(s), rise: s == .later, l.0, l.1)
    }
    /// Sends this file to your folder at once.
    func move(ask: Bool) {
        guard let i = current, now != nil, !returning else { return }; if i.missing { decide(.keep); return }
        guard let folder = app.moveFolder(ask: ask), current == i, now != nil else { return }
        if Disk.real(folder) == Disk.real(i.folder) { app.say("It is already in that folder."); return }
        now?.close(); let before = i.status
        let t = app.mover.send(i, to: folder) { [app] f in app.say(i.name + " wasn't moved. " + (f.why ?? "") + "."); app.touch() }
        past.append(Past(item: i, before: before, trip: t)); app.touch(); fling(0, rise: false, "Moved", Look.yellow)
    }
    private func fling(_ side: Int, rise: Bool, _ says: String, _ color: Color) {
        guard let gone = now else { return }; gone.close(); gone.stamp = says; gone.stampColor = color; gone.stampStrength = 1; gone.stampSide = side < 0 ? .topTrailing : side > 0 ? .topLeading : .top
        leaving.append(gone); pos += 1; now = nil; let up = next; next = nil; show(up)
        withAnimation(.easeIn(duration: 0.23)) {
            gone.offset = CGSize(width: Double(side) * max(900, room.width * 1.2), height: rise ? -max(600, room.height * 1.4) : side == 0 ? max(600, room.height * 1.4) : gone.offset.height + 40); gone.tilt = Double(side) * 16
        } completion: { [weak self] in self?.leaving.removeAll { $0 === gone } }
    }
    private func side(_ s: Status) -> Int { s == .later ? 0 : (s == .bin) != app.settings.mirrored ? -1 : 1 }
    private static func label(_ s: Status) -> (String, Color) { s == .bin ? ("Bin", Look.pink) : s == .keep ? ("Keep", Look.green) : ("Later", Look.lilac) }

    func undo() {
        guard !returning, let p = past.popLast() else { return }; let was = p.item.status
        if let t = p.trip {
            // The file has to be back in its folder before its card can show it.
            returning = true
            app.mover.back(t) { [weak self, app] r in
                self?.returning = false; app.touch(); let at = t.to.map { ($0 as NSString).deletingLastPathComponent } ?? "the folder you chose"
                if r == .no { app.say(p.item.name + " couldn't be brought back. It is in " + at + "."); self?.past.append(p); return }
                if r == .copied { app.say(p.item.name + " is back. A copy stays in " + at + ", because that disk has no Trash.") }
                if self?.away == false { self?.bringBack(p.item, side: 0, y: 400) }
            }
            return
        }
        if was != .gone { app.set(p.item, p.before) }
        bringBack(p.item, side: side(was == .gone ? .bin : was), y: -400)
    }
    private func bringBack(_ i: Item, side: Int, y: Double) {
        now?.close(); next?.close(); now = nil; next = nil; leaving = []; pos = max(0, pos - 1)
        if current != i { queue.insert(i, at: min(pos, queue.count)) }
        show(nil); guard let c = now else { return }; c.offset = CGSize(width: Double(side) * 500, height: side == 0 ? y : 0); c.tilt = Double(side) * 10
        DispatchQueue.main.async { withAnimation(.easeOut(duration: 0.22)) { c.offset = .zero; c.tilt = 0 } }
    }

    // ----- dragging -----
    private func aim(_ v: CGSize) -> (Double, Status) {
        if -v.height > abs(v.width) { return (-v.height / 130, .later) }
        return (abs(v.width) / 130, (v.width < 0) != app.settings.mirrored ? .bin : .keep)
    }
    func drag(_ c: Card, _ v: CGSize) {
        guard c === now else { return }; c.offset = v; c.tilt = max(-18, min(18, v.width / 28))
        let (how, to) = aim(v), l = Self.label(to); c.stamp = l.0; c.stampColor = l.1; c.stampStrength = how; c.stampSide = to == .later ? .top : v.width < 0 ? .topTrailing : .topLeading
    }
    func drop(_ c: Card, _ v: CGSize) {
        guard c === now else { return }; let (how, to) = aim(v); if how >= 1 { decide(to); return }
        if hypot(v.width, v.height) < 5 { togglePlay() }
        withAnimation(.easeOut(duration: 0.16)) { c.offset = .zero; c.tilt = 0; c.stampStrength = 0 }
    }

    // ----- video -----
    private func startVideo() { if !away, let c = now, c.moves, !c.started { c.play(!paused) } }
    /// A click or Space: plays or pauses, or opens a document large to read.
    func togglePlay() { if let c = now, c.paper != nil, !returning { app.large = Large(app, [c.item], at: c.item, browsing: true, reading: true) { _ in }; return }; guard let c = now, c.moves else { return }; paused.toggle(); if c.started { c.pause(paused) } else { startVideo() } }
    func openOutside(folder: Bool) {
        guard let i = current else { return }; if now?.started == true { paused = true; now?.pause(true) }
        app.open(i, inFinder: folder)
    }
    func trim() {
        guard let i = current, let c = now, c.player != nil, !returning, app.canTrim(i), !app.isShrinking(i) else { return }; c.close()
        app.showTrim(i) { [weak self] made, replaced in
            guard let self, self.current == i, !self.away else { return }
            if let made, replaced { self.queue[self.pos] = made; self.now = nil; self.show(nil) } else { if made != nil { self.refill(keep: true) }; self.startVideo() }
        }
    }

    func press(_ key: String, held: Bool, shift: Bool) -> Bool {
        guard let a = app.settings.act(for: key) else { return now?.paper?.press(key) ?? false }
        if held { return true }      // holding a key down must not swipe a whole folder away
        switch a {
        case .bin: decide(.bin); case .keep: decide(.keep); case .later: decide(.later); case .undo: undo(); case .play: togglePlay()
        case .mute: app.toggleSound(now?.player); case .open: openOutside(folder: false); case .show: openOutside(folder: true); case .move: move(ask: shift)
        }
        return true
    }
}

struct DeckView: View {
    let deck: Deck; var app: AppModel { deck.app }
    var body: some View {
        let _ = app.tick; let i = deck.current, b = app.binned()
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                RoundButton(icon: .back, says: "Back (Esc)", go: app.back)
                VStack(alignment: .leading, spacing: 0) { T(deck.title, 18, bold: true); T(i == nil ? "" : Say.n(deck.pos + 1) + " of " + Say.n(deck.queue.count) + (app.scan.done ? "" : ", still looking for more"), 13, Look.soft) }.padding(.leading, 6)
                Spacer(minLength: 10)
                Btn(["Biggest first", "Newest first", "Oldest first", "Shuffled"][deck.order.rawValue], go: deck.nextOrder).help("Change the order")
                Btn(b.n == 0 ? "Bin is empty" : "Bin: " + Say.files(b.n, b.bytes), Look.pink, Look.ink, go: app.showBin).help("Open the Bin")
            }.padding(EdgeInsets(top: 16, leading: 24, bottom: 8, trailing: 24))
            GeometryReader { g in
                ZStack {
                    if i == nil { finished(b) }
                    ForEach(cards) { c in
                        let s = c.fit(g.size), top = c === deck.now
                        CardFace(card: c).frame(width: s.width, height: s.height).contentShape(RoundedRectangle(cornerRadius: 22))
                            .gesture(DragGesture(minimumDistance: 0, coordinateSpace: .global).onChanged { deck.drag(c, $0.translation) }.onEnded { deck.drop(c, $0.translation) })
                            .rotationEffect(.degrees(c.tilt), anchor: UnitPoint(x: 0.5, y: 0.9)).offset(c.offset).opacity(c === deck.next ? 0 : 1).allowsHitTesting(top).accessibilityHidden(!top).zIndex(c === deck.next ? 0 : top ? 1 : 2)
                    }
                }.frame(width: g.size.width, height: g.size.height).onAppear { deck.room = g.size }.onChange(of: g.size) { deck.room = g.size }
            }.padding(EdgeInsets(top: 6, leading: 40, bottom: 8, trailing: 40)).zIndex(1)
            VStack(spacing: 2) {
                T(i?.name ?? "", 15, bold: true).help(i?.path ?? "")
                T(i.map { Say.bytes($0.size) + Say.dot + Say.date($0.taken) + Say.dot + app.roots.short($0.folder) } ?? "", 13, Look.soft)
            }.padding(EdgeInsets(top: 2, leading: 40, bottom: 6, trailing: 40))
            ZStack {
                if let p = deck.now?.player { PlayerBar(app: app, player: p, item: i, trim: deck.trim) }
                else if let paper = deck.now?.paper { PaperBar(paper: paper) }
            }.frame(height: 30).padding(EdgeInsets(top: 0, leading: 40, bottom: 4, trailing: 40))
            HStack(spacing: 12) {
                let bin = choice("Bin", .bin, Look.pink, .bin, 150) { deck.decide(.bin) }, keep = choice("Keep", .check, Look.green, .keep, 150) { deck.decide(.keep) }
                choice("Undo", .undo, Look.panel, .undo, 110, ink: Look.text, go: deck.undo).disabled(deck.past.isEmpty)
                if app.settings.mirrored { keep } else { bin }
                choice("Later", .save, Look.lilac, .later, 150) { deck.decide(.later) }
                if app.settings.mirrored { bin } else { keep }
                choice("Move", .move, Look.yellow, .move, 110) { deck.move(ask: false) }.help("Moves it to your folder now. Undo brings it back. Hold Shift with the key to choose another folder.")
            }.padding(EdgeInsets(top: 4, leading: 0, bottom: 20, trailing: 0))
        }
    }
    var cards: [Card] { [deck.next, deck.now].compactMap { $0 } + deck.leaving }

    func choice(_ s: String, _ icon: Icon.Name, _ back: Color, _ act: Act, _ width: CGFloat, ink: Color = Look.ink, go: @escaping () -> Void) -> some View {
        Button(action: go) { VStack(spacing: 2) { Drawn(icon, 20, ink); T(s, 15, ink, bold: true).padding(.top, 4); T(app.keyName(act), 14, ink).opacity(0.65) }.frame(width: width - 20) }.pressable(back, 20, h: 10, v: 8).accessibilityLabel(s)
    }
    func finished(_ b: (n: Int, bytes: Int64)) -> some View {
        VStack(spacing: 10) {
            T(deck.past.isEmpty ? "Nothing to swipe here" : "All done here", 32, bold: true)
            T(deck.past.isEmpty ? (app.scan.done ? "Every file here already has a choice." : "Still looking through your folders.") : "You swiped " + Say.files(deck.past.count) + ".", 16, Look.soft)
            if b.n > 0 { Bold("Look at the Bin (" + Say.bytes(b.bytes) + ")", go: app.showBin).padding(.top, 12) }
            Quiet("Back to the start", go: app.home)
        }
    }
}
