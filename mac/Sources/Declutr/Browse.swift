import DeclutrCore
import SwiftUI

/// Everything in a folder or month as a grid of pictures, with a slider for their size.
@MainActor @Observable final class Browse {
    static let smallest = 90.0, largest = 420.0, gap = 10.0
    let app: AppModel
    let title: String
    let which: (Item) -> Bool
    var order = Order.newest { didSet { make(); top() } }
    var filter = 0 { didSet { make(); top() } }
    private(set) var list: [Item] = []
    private(set) var all: [Item] = []
    var size: Double
    var at: Item?
    var scroll: ObjectIdentifier?
    var jump = 0
    @ObservationIgnored var columns = 1
    @ObservationIgnored var lines = 1
    @ObservationIgnored var seen = -1

    init(_ app: AppModel, _ title: String, _ which: @escaping (Item) -> Bool) { self.app = app; self.title = title; self.which = which; size = app.settings.gridSize; make() }
    func make() {
        all = app.snap.filter { $0.status != .gone && !$0.missing && which($0) }
        list = order.sort(filter == 0 ? all : all.filter { AppModel.isFresh($0) == (filter == 1) }); seen = app.snap.count
        if let a = at, !list.contains(a) { at = nil }
    }
    private func top() { scroll = list.first?.id }
    func resize(_ v: Double) { size = min(Self.largest, max(Self.smallest, v)); app.settings.gridSize = size }
    func open(_ i: Item) { at = i; app.large = Large(app, list, at: i, browsing: true) { [weak self] last in self?.make(); self?.choose(last) } }
    private func choose(_ i: Item) { at = list.contains(i) ? i : nil; jump += 1 }

    func press(_ key: String, command: Bool) -> Bool {
        if command { if key == "=" || key == "+" { resize(size * 1.15) } else if key == "-" { resize(size / 1.15) } else { return false }; app.settings.save(); return true }
        if list.isEmpty { return false }
        let had = at.flatMap { list.firstIndex(of: $0) }, n = had ?? 0, page = max(1, lines) * columns; var to = n
        switch key {
        case "Left": to = had == nil ? 0 : n - 1
        case "Right": to = had == nil ? 0 : n + 1
        case "Up": to = n - columns < 0 ? n : n - columns
        case "Down": to = had == nil ? 0 : n + columns
        case "Page Up": to = n - page
        case "Page Down": to = n + page
        case "Home": to = 0
        case "End": to = list.count - 1
        case "Return", "Space": if let at { open(at) }; return true
        default: return false
        }
        choose(list[min(list.count - 1, max(0, to))]); return true
    }
}

struct BrowseView: View {
    let b: Browse; var app: AppModel { b.app }
    static let orders: [Order] = [.newest, .oldest, .biggest]
    var body: some View {
        let _ = app.tick; let left = b.all.filter(AppModel.isFresh).count
        Frame(app: app, title: b.title, sub: Say.files(b.all.count, b.all.reduce(0) { $0 + $1.size }) + ". " + (left == 0 ? "Every one has a choice." : Say.n(left) + " left to swipe.") + (app.scan.done ? "" : " Still looking for more."), wide: true) { Btn("Swipe these", Look.yellow, Look.ink) { app.swipe(b.title, b.which) }.disabled(left == 0) } content: {
            VStack(spacing: 12) {
                HStack(spacing: 18) {
                    Options(names: ["All", "To swipe", "Swiped"], chosen: b.filter) { b.filter = $0 }; Options(names: ["Newest", "Oldest", "Biggest"], chosen: Self.orders.firstIndex(of: b.order) ?? 0) { b.order = Self.orders[$0] }
                    Spacer(minLength: 0)
                    HStack(spacing: 8) { Drawn(.picture, 13, Look.soft); Slide(value: (b.size - Browse.smallest) / (Browse.largest - Browse.smallest), says: "Picture size", moved: { b.resize(Browse.smallest + $0 * (Browse.largest - Browse.smallest)) }, done: { app.settings.save() }).frame(width: 170); Drawn(.picture, 22, Look.soft) }.help("Picture size (or pinch)")
                }
                ZStack {
                    GeometryReader { g in grid(g.size) }
                    if b.list.isEmpty { T(!app.scan.done ? "Still looking through your folders." : b.filter == 1 ? "Nothing left to swipe here." : b.filter == 2 ? "Nothing here has a choice yet." : "Nothing here.", 16, Look.soft) }
                }
            }
        }.onChange(of: app.tick) { if b.seen != app.snap.count || app.page.browse === b && app.large == nil { b.make() } }
    }
    func grid(_ room: CGSize) -> some View {
        // As many as fit at the size asked for, then a little larger so that they fill the row.
        let w = room.width - 12, n = max(1, Int((w + 0.5) / (b.size + Browse.gap))), side = max(40, (w / CGFloat(n)).rounded(.down) - Browse.gap), named = side >= 110
        let _ = { b.columns = n; b.lines = Int(room.height / (side + Browse.gap + (named ? 24 : 0))) }()
        return ScrollViewReader { r in
            ScrollView {
                LazyVGrid(columns: Array(repeating: GridItem(.fixed(side), spacing: Browse.gap), count: n), spacing: Browse.gap) {
                    ForEach(b.list) { i in GridTile(app: app, item: i, side: side, named: named, chosen: b.at == i).onTapGesture { b.open(i) } }
                }.scrollTargetLayout().padding(.trailing, 12)
            }.scrollPosition(id: Binding(get: { b.scroll }, set: { b.scroll = $0 }), anchor: .top)
                .gesture(MagnifyGesture().onChanged { b.resize(b.size * (1 + ($0.magnification - 1) * 0.15)) }.onEnded { _ in app.settings.save() })
                .onChange(of: b.jump) { if let a = b.at { r.scrollTo(a.id) } }
        }
    }
}

struct GridTile: View {
    let app: AppModel, item: Item, side: CGFloat, named: Bool, chosen: Bool
    @State private var p: CGImage?
    @State private var moving: CGImage?
    @State private var none = false
    @State private var gif: Gif?
    @State private var over = false
    @Environment(\.displayScale) private var scale
    var body: some View {
        let _ = app.tick; let s = item.status, big = side * scale > CGFloat(Pictures.thumb) * 1.1
        VStack(spacing: 3) {
            ZStack {
                if let p = moving ?? p { Image(decorative: p, scale: 1).resizable().interpolation(.high).scaledToFit().opacity(s == .bin ? 0.4 : 1) } else if none { T("No preview", 12, Look.soft) }
            }.frame(maxWidth: .infinity, maxHeight: .infinity).padding(6)
                .overlay(alignment: .topLeading) { if item.kind != .photo || item.gif { Badge(s: item.video ? "▶" : item.gif ? "GIF" : Media.badge(item.path), back: item.document ? Look.peach : Look.ink, ink: item.document ? Look.ink : Look.white).padding(7) } }
                .overlay(alignment: .topTrailing) { if s != .none { Badge(s: s == .bin ? "Bin" : s == .later ? "Later" : "Kept", back: s == .bin ? Look.pink : s == .later ? Look.lilac : Look.green, ink: Look.ink).padding(7) } }
                .background(Look.panel, in: RoundedRectangle(cornerRadius: 12)).overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(chosen ? Look.text : .clear, lineWidth: 3)).frame(width: side, height: side)
                .onHover { over = $0; run() }
            if named { T(item.name, 12, Look.soft).frame(width: side, height: 21) }
        }.contentShape(Rectangle()).help(item.name + "\n" + Say.bytes(item.size) + ", " + Say.date(item.taken)).accessibilityElement().accessibilityLabel(item.name).accessibilityAddTraits(.isButton)
            .task(id: big) { let got = await app.pics.get(item, big ? Pictures.middle : Pictures.thumb); if Task.isCancelled { return }; if let got { p = got } else if p == nil { none = true } }
            .onChange(of: chosen) { run() }.onDisappear { gif?.pause(); gif = nil; moving = nil }
    }
    func run() { guard item.gif else { return }; if over || chosen { if gif == nil { gif = Gif(item.path, start: true) { moving = $0 } } } else { gif?.pause(); gif = nil; moving = nil } }
}
