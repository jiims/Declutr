import DeclutrCore
import SwiftUI

/// What the pages for copies, similar photos, and blurry or dark photos show. The rows stay where they are while you sort them.
@MainActor @Observable final class Finds {
    enum Sort { case copies, similar, bad }
    let app: AppModel
    let sort: Sort
    private(set) var groups: [[Item]] = []
    private(set) var bad: [(Item, Flaw)] = []
    /// Both, only blurry, only dark.
    var choice = 0
    @ObservationIgnored private weak var from: AnyObject?
    @ObservationIgnored private var seen = -1
    init(_ app: AppModel, _ sort: Sort) { self.app = app; self.sort = sort; update() }

    func update(again: Bool = false) {
        if sort == .copies {
            guard let c = app.copies else { groups = []; from = nil; return }; let g = c.groups; if !again, from === c, seen == g.count { return }
            from = c; seen = g.count; groups = Copies.now(g); return
        }
        guard let s = app.similar, s.done else { groups = []; bad = []; from = nil; return }; if !again, from === s { return }; from = s
        if sort == .similar { groups = Copies.now(s.groups).filter { $0.contains { $0.status == .none } } } else { bad = s.bad.filter { !$0.0.missing && ($0.0.status == .none || $0.0.status == .bin) } }
    }
    var shown: [(Item, Flaw)] { choice == 0 ? bad : bad.filter { $0.1 == (choice == 1 ? .blurry : .dark) } }
    var extras: [Item] { groups.flatMap(Copies.extras) }
    static let lost = "The one that would stay has changed or is gone, so nothing was binned."

    func tidy(_ g: [Item]) {
        let sure = Copies.sure(g); if sure.isEmpty { app.say(Self.lost); return }
        if sort == .similar, let best = g.first(where: { $0.status != .bin && $0.status != .gone && !$0.missing }), best.status == .none { app.set(best, .keep) }; for i in sure { app.set(i, .bin) }
    }
    func binAllCopies() {
        let ex = groups.flatMap(Copies.sure); if ex.isEmpty { app.say(Self.lost); return }
        app.confirm("Put " + Say.files(ex.count) + " in the Bin?", "One copy of each stays where it is. You can check the Bin and take anything back before you empty it.", "Put in the Bin") { for g in self.groups { for i in Copies.sure(g) { self.app.set(i, .bin) } } }
    }
    var left: [Item] { shown.map(\.0).filter { $0.status == .none && !$0.missing } }
    func binAllBad() {
        let l = left; if l.isEmpty { return }
        app.confirm("Put " + Say.count(l.count, "photo", "photos") + " in the Bin?", "Look through them first: the check can be wrong. You can take anything back from the Bin before you empty it.", "Put in the Bin") { for i in l where i.status == .none { self.app.set(i, .bin) } }
    }
    /// In or out of the Bin. The last copy of a file can't go in from here.
    func flip(_ i: Item, in g: [Item]) {
        if i.status == .bin { app.set(i, .none); return }
        if sort == .copies, !g.contains(where: { $0 != i && $0.status != .bin && $0.status != .gone && !$0.missing && Files.check($0) == nil && !Disk.same($0.path, i.path) }) { app.say("One copy has to stay, so this one can't go in the Bin from here."); return }
        app.set(i, .bin)
    }
    var words: String {
        if sort == .copies {
            guard let c = app.copies else { return "Still looking through your folders. This starts by itself when that has finished." }
            return (c.done ? (groups.isEmpty ? "No two files are the same." : "") : "Comparing files, " + Say.percent(c.progress) + ". You can carry on swiping. ") + (groups.isEmpty ? "" : Say.count(groups.count, "set", "sets") + " of the same file. The extra copies take up " + Say.bytes(extras.reduce(0) { $0 + $1.size }) + ".")
        }
        guard let s = app.similar else { return "Still looking through your folders. This starts by itself when that has finished." }
        if !s.done { return "Looking at your photos, " + Say.percent(s.progress) + ". The first time takes a while, and you can carry on swiping. After that only new photos are looked at." }
        if sort == .similar { return groups.isEmpty ? "No similar photos to sort out." : Say.count(groups.count, "group", "groups") + ". Keeping one photo of each would clear " + Say.bytes(extras.reduce(0) { $0 + $1.size }) + ". Click a photo to see it large." }
        return bad.isEmpty ? "No blurry or very dark photos found." : Say.count(bad.count, "photo", "photos") + ", " + Say.bytes(bad.reduce(0) { $0 + $1.0.size }) + ". Click a photo to see it large."
    }
}

struct Pill: View {
    let app: AppModel, item: Item, go: () -> Void
    var body: some View { let _ = app.tick; let gone = item.status == .gone || item.missing, bin = item.status == .bin; Btn(gone ? "Gone" : bin ? "In the Bin" : item.status == .keep ? "Kept" : "Stays", gone || bin ? Look.pink : Look.green, Look.ink, size: 13, radius: 14, h: 12, v: 4, width: 72, go: go).disabled(gone) }
}

struct FindsView: View {
    let f: Finds; var app: AppModel { f.app }
    var body: some View {
        let _ = app.tick
        switch f.sort {
        case .copies: Frame(app: app, title: "Exact copies", sub: "Only files that are the same byte for byte.") { Bold("Bin all extra copies", go: f.binAllCopies).disabled(f.extras.isEmpty) } content: { list { g in CopyRow(f: f, g: g) } }
        case .similar: Frame(app: app, title: "Similar photos", sub: "Shots that look nearly the same. The one marked Best has the most detail, but look for yourself. Screenshots are left out.") {} content: { list { g in SimilarRow(f: f, g: g) } }
        case .bad: BadView(f: f)
        }
    }
    func list<V: View>(@ViewBuilder _ row: @escaping ([Item]) -> V) -> some View { VStack(alignment: .leading, spacing: 12) { W(f.words, 14, Look.soft).padding(.leading, 4); Rows { ForEach(f.groups, id: \.[0].id) { row($0) } } } }
}

struct CopyRow: View {
    let f: Finds, g: [Item]
    var body: some View {
        let _ = f.app.tick; let ex = Copies.extras(g)
        VStack(alignment: .leading, spacing: 8) {
            HStack(spacing: 14) {
                Pic(app: f.app, item: g[0], w: 64, h: 64, r: 12)
                VStack(alignment: .leading, spacing: 0) { T(g[0].name, 16, bold: true); T("\(g.count) copies" + Say.dot + Say.bytes(g[0].size) + " each", 14, Look.soft) }; Spacer(minLength: 10)
                Btn(ex.isEmpty ? "Sorted" : "Bin the extra copies", ex.isEmpty ? Look.green : Look.pink, Look.ink) { f.tidy(g) }.disabled(ex.isEmpty)
            }
            ForEach(g) { i in HStack(spacing: 10) { Pill(app: f.app, item: i) { f.flip(i, in: g) }; T(f.app.roots.short(i.folder) + "/" + i.name, 14, i.status == .bin ? Look.soft : Look.text).help(i.path); Spacer(minLength: 10); Btn("Open", Look.back, size: 13, radius: 14, h: 12, v: 4) { f.app.open(i) } } }
        }.padding(14).background(Look.panel, in: RoundedRectangle(cornerRadius: 20))
    }
}

/// A photo that opens large, with its button underneath.
struct Shot: View {
    let f: Finds, i: Item, all: [Item], mark: String?, side: CGFloat
    var body: some View {
        let _ = f.app.tick
        VStack(alignment: .leading, spacing: 6) {
            Button { f.app.large = Large(f.app, all, at: i, browsing: f.sort == .bad, bestFirst: f.sort == .similar) { _ in } } label: {
                Pic(app: f.app, item: i, w: side, h: side, r: 14, size: Pictures.middle).opacity(i.status == .bin || i.status == .gone ? 0.35 : 1).overlay(alignment: .topLeading) { if let mark { T(mark, 13, Look.ink, bold: true).padding(.horizontal, 9).padding(.vertical, 3).background(Look.yellow, in: RoundedRectangle(cornerRadius: 10)).padding(8) } }
            }.buttonStyle(.plain).help(i.path).accessibilityLabel(i.name)
            HStack(spacing: 8) { Pill(app: f.app, item: i) { f.flip(i, in: all) }; T(Say.bytes(i.size), 13, Look.soft) }
        }.frame(width: side)
    }
}
struct SimilarRow: View {
    let f: Finds, g: [Item]
    var body: some View {
        let _ = f.app.tick; let ex = Copies.extras(g)
        VStack(alignment: .leading, spacing: 10) {
            HStack { T(Say.count(g.count, "photo", "photos") + Say.dot + Say.bytes(g.reduce(0) { $0 + $1.size }), 16, bold: true); Spacer(minLength: 10); Btn(ex.isEmpty ? "Sorted" : "Keep the best, bin the rest", ex.isEmpty ? Look.green : Look.pink, Look.ink) { f.tidy(g) }.disabled(ex.isEmpty) }
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 172, maximum: 172), spacing: 12)], alignment: .leading, spacing: 12) { ForEach(g) { i in Shot(f: f, i: i, all: g, mark: i == g[0] ? "Best" : nil, side: 172) } }
        }.padding(18).background(Look.panel, in: RoundedRectangle(cornerRadius: 20))
    }
}
struct BadView: View {
    let f: Finds
    var body: some View {
        let _ = f.app.tick; let l = f.shown, n = f.left.count
        Frame(app: f.app, title: "Blurry and dark photos", sub: "Photos that probably went wrong. Look for yourself: the check can be wrong. Photos you kept and screenshots are left out.") { Bold(n == 0 ? "Bin all" : "Bin all " + Say.n(n), go: f.binAllBad).disabled(n == 0) } content: {
            VStack(alignment: .leading, spacing: 12) {
                HStack(spacing: 18) { if !f.bad.isEmpty { Options(names: ["Both", "Blurry", "Dark"], chosen: f.choice) { f.choice = $0 } }; W(f.words, 14, Look.soft); Spacer(minLength: 0) }.padding(.leading, 4)
                ScrollView { LazyVGrid(columns: [GridItem(.adaptive(minimum: 172, maximum: 172), spacing: 14)], alignment: .leading, spacing: 16) { ForEach(l, id: \.0.id) { i, why in Shot(f: f, i: i, all: l.map(\.0), mark: why.rawValue, side: 172) } }.padding(.trailing, 10) }
            }
        }
    }
}
