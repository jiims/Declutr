import DeclutrCore
import SwiftUI

/// Everything in the window: the page, and what can lie on top of it.
struct RootView: View {
    let app: AppModel
    var body: some View {
        ZStack {
            Look.back
            // The pages underneath stay as they are, so that Back finds them at the same place.
            ForEach(app.pages) { p in let top = p.id == app.page.id; PageView(app: app, page: p).opacity(top ? 1 : 0).allowsHitTesting(top && app.large == nil && app.trimming == nil).accessibilityHidden(!top || app.large != nil || app.trimming != nil || app.ask != nil) }
            if let l = app.large { LargeView(large: l) }
            if let t = app.trimming { TrimView(t: t) }
            if let s = app.busyText { cover { VStack(spacing: 16) { T(s, 16, bold: true); Quiet("Stop", go: app.stopEmptyingNow) } } }
            if let a = app.ask { cover { question(a) } }
            if let s = app.toast {
                Text(verbatim: s).font(Look.font(15, true)).foregroundStyle(Look.onStrong).multilineTextAlignment(.center).padding(.horizontal, 22).padding(.vertical, 12).background(Look.strong, in: RoundedRectangle(cornerRadius: 20))
                    .padding(30).frame(maxHeight: .infinity, alignment: .bottom).allowsHitTesting(false).transition(.opacity)
            }
        }.frame(minWidth: 900, minHeight: 600).dropDestination(for: URL.self) { u, _ in app.dropped(u); return true }
    }
    func cover<V: View>(@ViewBuilder _ c: () -> V) -> some View {
        ZStack { Color.black.opacity(0.5).contentShape(Rectangle()).onTapGesture {}; c().padding(EdgeInsets(top: 28, leading: 34, bottom: 26, trailing: 34)).frame(minWidth: 320, maxWidth: 500).fixedSize(horizontal: false, vertical: true).background(Look.back, in: RoundedRectangle(cornerRadius: 26)) }
    }
    func question(_ a: Ask) -> some View {
        VStack(spacing: 8) {
            W(a.title, 22, bold: true).multilineTextAlignment(.center); W(a.body, 15, Look.soft).multilineTextAlignment(.center)
            HStack(spacing: 10) { Quiet("Cancel") { app.ask = nil }; if let o = a.other, let go = a.otherGo { Quiet(o) { app.ask = nil; go() } }; Bold(a.yes) { app.ask = nil; a.go() } }.padding(.top, 14)
        }
    }
}

struct PageView: View {
    let app: AppModel, page: Page
    var body: some View {
        switch page.what {
        case .hello: HelloView(app: app)
        case .home: HomeView(app: app)
        case .places: PlacesView(app: app)
        case .deck(let d): DeckView(deck: d)
        case .groups(let months): GroupsView(app: app, months: months)
        case .browse(let b): BrowseView(b: b)
        case .bin: BinView(app: app)
        case .settings: SettingsView(app: app)
        case .log: LogView(app: app)
        case .welcome(let w): WelcomeView(w: w)
        case .finds(let f): FindsView(f: f)
        case .stats: StatsView(app: app)
        case .shrink: ShrinkView(app: app)
        }
    }
}

/// The top of every page but the first and the swipe page.
struct Frame<A: View, B: View>: View {
    let app: AppModel, title: String, sub: String; var wide = false; @ViewBuilder let actions: () -> A; @ViewBuilder let content: () -> B
    var body: some View {
        let _ = app.tick      // or SwiftUI may think nothing changed and skip it
        VStack(alignment: .leading, spacing: 16) {
            HStack(spacing: 10) {
                RoundButton(icon: .back, says: "Back (Esc)", go: app.back)
                VStack(alignment: .leading, spacing: 0) { T(title, 26, bold: true); if !sub.isEmpty { W(sub, 14, Look.soft) } }.padding(.leading, 6)
                Spacer(minLength: 10); actions()
            }
            content().frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
        }.frame(maxWidth: wide ? .infinity : 1060).padding(EdgeInsets(top: 22, leading: 28, bottom: 18, trailing: 28)).frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}
/// A list that only builds the rows you can see.
struct Rows<V: View>: View { @ViewBuilder let rows: () -> V; var body: some View { ScrollView { LazyVStack(spacing: 8) { rows() }.padding(.trailing, 10) } } }

/// A picture that fills its place.
struct Pic: View {
    let app: AppModel, item: Item?, w: CGFloat, h: CGFloat, r: CGFloat; var size = Pictures.thumb
    @State private var p: CGImage?
    var body: some View {
        ZStack { Look.panel; if let p { Image(decorative: p, scale: 1).resizable().interpolation(.high).scaledToFill() } else if let item, item.document { Badge(s: Media.badge(item.path), back: Look.peach, ink: Look.ink) } }.frame(width: w, height: h).clipShape(RoundedRectangle(cornerRadius: r))
            .task(id: item?.id) { p = nil; if let item { p = await app.pics.get(item, size) } }
    }
}
/// A picture, words, then the rest.
struct Strip<L: View, M: View, R: View>: View {
    @ViewBuilder let left: () -> L, middle: () -> M, right: () -> R
    var body: some View { HStack(spacing: 8) { left(); middle().frame(maxWidth: .infinity, alignment: .leading).padding(.horizontal, 8); right() }.padding(10).background(Look.panel, in: RoundedRectangle(cornerRadius: 20)) }
}

// ----- the first page -----
struct HelloView: View {
    let app: AppModel
    var body: some View {
        VStack(spacing: 6) {
            T(About.name, 52, bold: true); W("Go through your photos, videos and documents one at a time. Left to bin, right to keep.", 18, Look.soft)
            Bold("Choose a folder", go: app.chooseFolder).padding(.top, 22); T("Or drop one or more folders here. Your files never leave your Mac.", 14, Look.soft).padding(.top, 10)
        }.frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

struct HomeView: View {
    let app: AppModel
    struct Sum { var n = 0, bytes: Int64 = 0; mutating func add(_ i: Item) { n += 1; bytes += i.size } }
    var body: some View {
        let _ = app.tick
        var all = Sum(), vid = Sum(), pho = Sum(), sho = Sum(), doc = Sum(), lat = Sum(), done = 0
        let _ = { for i in app.snap where i.status != .gone {
            if i.status == .later { lat.add(i) }
            if !AppModel.isFresh(i) { if !i.missing { done += 1 }; continue }
            all.add(i); switch i.kind { case .video: vid.add(i); case .document: doc.add(i); case .photo: pho.add(i); if i.screenshot { sho.add(i) } }
        } }()
        let bin = app.binned(), top = biggest(20), looked = app.scan.done, ever = app.store.total(), streak = app.store.streak()
        let left = all.n == 0 ? (!looked ? "Looking" : done == 0 ? "No photos, videos or documents found" : "Nothing left to swipe") : (looked ? "" : "Still looking. So far, ") + Say.files(all.n) + " left to swipe" + Say.dot + Say.bytes(all.bytes)
        let take = left + (done > 0 ? Say.dot + Say.n(done) + " already swiped" : "") + Say.dot + "in " + place
        VStack(alignment: .leading, spacing: 0) {
            HStack(alignment: .top, spacing: 10) {
                VStack(alignment: .leading, spacing: 0) { T(About.name, 34, bold: true); T(take, 15, Look.soft).help(app.roots.chosen.joined(separator: "\n")) }
                Spacer(minLength: 10); if showsStats { Quiet("Stats") { app.go(.stats) } }; Quiet("Add folder", go: app.addFolder); Quiet(app.roots.chosen.count > 1 ? "Your folders" : "Change folder") { app.go(.places) }; RoundButton(icon: .gear, says: "Settings") { app.go(.settings) }
            }.padding(EdgeInsets(top: 0, leading: 6, bottom: 14, trailing: 6))
            if !app.roots.unavailable.isEmpty { W(app.roots.unavailable.map { "\"" + ($0 as NSString).lastPathComponent + "\"" }.joined(separator: ", ") + (app.roots.unavailable.count == 1 ? " isn't there right now. If it is on another disk, connect that. Your choices in it are kept." : " aren't there right now. If they are on another disk, connect that. Your choices in them are kept."), 14, Look.ink).padding(.horizontal, 18).padding(.vertical, 9).background(Look.peach, in: RoundedRectangle(cornerRadius: 16)).padding(EdgeInsets(top: 0, leading: 6, bottom: 8, trailing: 6)) }
            GeometryReader { g in
                let h = g.size.height / 3.35
                VStack(spacing: 0) {
                    hero(top).padding(6).frame(height: h * 1.35)
                    HStack(spacing: 0) {
                        tile(Look.blue, "Videos", vid) { app.swipe("Videos") { $0.video } }; tile(Look.green, "Photos", pho) { app.swipe("Photos") { $0.kind == .photo } }
                        tile(Look.lilac, "Screenshots", sho) { app.swipe("Screenshots") { $0.screenshot } }; tile(Look.peach, "Documents", doc) { app.swipe("Documents") { $0.document } }
                        tile(Look.yellow, "Saved for later", lat) { app.swipe("Saved for later", later: true) { _ in true } }; tile(Look.pink, "Bin", Sum(n: bin.n, bytes: bin.bytes), go: app.showBin)
                    }.frame(height: h)
                    HStack(spacing: 0) {
                        plain("Months", "See or swipe one month") { app.go(.groups(months: true)) }; plain("Folders", "See or swipe one folder") { app.go(.groups(months: false)) }
                        if showsChecks { plain("Exact copies", "Find files you have twice") { app.go(.finds(Finds(app, .copies))) }; plain("Similar photos", "Keep the best of a few") { app.go(.finds(Finds(app, .similar))) } }
                        if showsBad { plain("Blurry or dark", "Clear out photos that went wrong") { app.go(.finds(Finds(app, .bad))) } }
                        if showsShrink { plain("Shrink videos", app.isShrinkBusy ? "Working on it now" : "Make big ones smaller") { app.showShrink() } }
                    }.frame(height: h)
                }
            }
            T(Say.count(ever.swipes, "swipe", "swipes") + (ever.clearedBytes > 0 ? Say.dot + Say.bytes(ever.clearedBytes) + " cleared" : "") + (streak > 1 ? Say.dot + "\(streak) days in a row" : "")
                + (app.scan.online > 0 ? Say.dot + Say.files(app.scan.online) + " only in iCloud, left out" : "") + (app.scan.onlineFolders > 0 ? Say.dot + Say.count(app.scan.onlineFolders, "folder", "folders") + " only in iCloud, left out" : "") + (app.scan.unreadable > 0 ? Say.dot + Say.count(app.scan.unreadable, "place", "places") + " your Mac wouldn't open" : ""), 13, Look.soft).padding(EdgeInsets(top: 12, leading: 8, bottom: 0, trailing: 0))
        }.frame(maxWidth: 1160).padding(EdgeInsets(top: 24, leading: 28, bottom: 18, trailing: 28)).frame(maxWidth: .infinity, maxHeight: .infinity)
    }
    var showsStats: Bool { true }; var showsChecks: Bool { true }; var showsBad: Bool { true }; var showsShrink: Bool { true }
    var place: String { let c = app.roots.chosen; return c.count == 1 ? c[0] : "\(c.count) folders" }
    func biggest(_ n: Int) -> [Item] {
        var t: [Item] = []      // sorting everything for the first twenty would take too long in a big folder
        for i in app.snap where AppModel.isFresh(i) { if t.count == n, i.size <= t[n - 1].size { continue }; let at = t.firstIndex { $0.size < i.size } ?? t.count; t.insert(i, at: at); if t.count > n { t.removeLast() } }
        return t
    }
    func hero(_ top: [Item]) -> some View {
        HStack(spacing: 0) {
            VStack(alignment: .leading, spacing: 0) {
                T("Biggest first", 24, Look.ink, bold: true); T(top.isEmpty ? (app.scan.done ? "Everything here has a choice" : "Looking for your files") : top.count == 1 ? "The last one takes up" : "Your \(top.count) biggest take up", 15, Look.inkSoft).padding(.top, 2)
                T(top.isEmpty ? " " : Say.bytes(top.reduce(0) { $0 + $1.size }), 44, Look.ink, bold: true)
                Btn("Start", Look.ink, Look.white, size: 15, radius: 24, h: 30, v: 11) { app.swipe("Biggest first") { _ in true } }.disabled(top.isEmpty).padding(.top, 12)
            }.padding(EdgeInsets(top: 14, leading: 28, bottom: 14, trailing: 10))
            Spacer(minLength: 0)
            ZStack(alignment: .leading) { ForEach(Array(top.prefix(3).enumerated()).reversed(), id: \.element.id) { k, i in Pic(app: app, item: i, w: 162, h: 202, r: 13, size: Pictures.middle).padding(4).background(Look.white, in: RoundedRectangle(cornerRadius: 16)).rotationEffect(.degrees(Double(k) * 6 - 6)).offset(x: 20 + CGFloat(k) * 110, y: 15) } }.frame(width: 450, alignment: .leading)
        }.frame(maxWidth: .infinity, maxHeight: .infinity).background(Look.yellow).clipShape(RoundedRectangle(cornerRadius: 26))
    }
    func tile(_ back: Color, _ title: String, _ s: Sum, go: @escaping () -> Void) -> some View {
        Button(action: go) { VStack(alignment: .leading, spacing: 0) { T(title, 17, Look.ink, bold: true); T(Say.bytes(s.bytes), 28, Look.ink, bold: true).minimumScaleFactor(0.7).padding(.top, 2); T(Say.files(s.n), 14, Look.inkSoft) } }.pressable(back, 24, h: 16, v: 8, fill: true).padding(6)
    }
    func plain(_ title: String, _ sub: String, go: @escaping () -> Void) -> some View {
        Button(action: go) { VStack(alignment: .leading, spacing: 2) { T(title, 17, bold: true).minimumScaleFactor(0.8); W(sub, 14, Look.soft).multilineTextAlignment(.leading) } }.pressable(Look.panel, 24, h: 16, v: 8, fill: true).padding(6)
    }
}

/// The folders that are open together.
struct PlacesView: View {
    let app: AppModel
    var body: some View {
        let _ = app.tick; let chosen = app.roots.chosen, all = app.snap.filter { $0.status != .gone && !$0.missing }
        Frame(app: app, title: "Your folders", sub: "Every page works across all of them. A folder inside one of these is already part of it.") { Quiet("Open other folders", go: app.chooseFolder); Bold("Add folder", go: app.addFolder) } content: {
            Rows { ForEach(chosen, id: \.self) { f in
                let there = Disk.isFolder(f), mine = there ? all.filter { Disk.inside($0.path, f) } : []
                Strip { Pic(app: app, item: mine.first { $0.kind != .document } ?? mine.first, w: 64, h: 64, r: 12) } middle: {
                    VStack(alignment: .leading, spacing: 0) {
                        T((f as NSString).lastPathComponent, 16, bold: true); T(f, 13, Look.soft)
                        if !there { W("Not there right now. If it is on another disk, connect that. Your choices in it are kept.", 14, bold: true) } else { T(Say.files(mine.count, mine.reduce(0) { $0 + $1.size }) + (app.scan.done ? "" : ", still looking"), 14, Look.soft) }
                    }
                } right: { Btn("Remove", Look.back) { app.removeFolder(f) }.help("Only takes it off this list. Your files stay where they are.") }
            } }
        }
    }
}

struct GroupsView: View {
    let app: AppModel, months: Bool
    struct Group: Identifiable { let id: String, name: String, cover: Item, n: Int, left: Int, size: Int64, which: (Item) -> Bool }
    func groups() -> [Group] {
        let here = app.snap.filter { $0.status != .gone && !$0.missing }, by = Dictionary(grouping: here) { months ? Say.date($0.taken, "yyyy-MM") : $0.folder }
        func make(_ k: String, _ name: String, _ l: [Item], _ which: @escaping (Item) -> Bool) -> Group { Group(id: k, name: name, cover: l.first { $0.kind == .photo } ?? l[0], n: l.count, left: l.filter(AppModel.isFresh).count, size: l.reduce(0) { $0 + $1.size }, which: which) }
        if months { return by.map { k, l in make(k, Say.date(l[0].taken, "MMMM yyyy"), l) { Say.date($0.taken, "yyyy-MM") == k } }.sorted { $0.id > $1.id } }
        let one = by.map { k, l in make(k, app.roots.short(k), l) { $0.folder == k } }.sorted { $0.size > $1.size }
        let whole = one.count < 2 ? [] : app.roots.outer.compactMap { r -> Group? in let l = here.filter { Disk.inside($0.path, r) }; return l.isEmpty ? nil : make("*" + r, app.roots.short(r) + ", with every folder in it", l) { Disk.inside($0.path, r) } }
        return whole + one
    }
    var body: some View {
        let _ = app.tick
        Frame(app: app, title: months ? "Months" : "Folders", sub: months ? "Click one to see everything in it. By the date in the file's name, or else the date it was last changed." : "Click one to see everything in it. Biggest first, and each shows only the files directly inside it.") {} content: {
            Rows { ForEach(groups()) { g in
                let title = g.name.replacingOccurrences(of: ", with every folder in it", with: ""), see = { app.go(.browse(Browse(app, title, g.which))) }
                Strip { Pic(app: app, item: g.cover, w: 64, h: 64, r: 12) } middle: { VStack(alignment: .leading, spacing: 0) { T(g.name, 16, bold: true); T(Say.files(g.n, g.size) + (g.left < g.n ? Say.dot + Say.n(g.n - g.left) + " swiped" : ""), 14, Look.soft) } } right: {
                    Btn("See all", Look.back, go: see); Btn(g.left == 0 ? "Done" : "Swipe", g.left == 0 ? Look.green : Look.yellow, Look.ink) { app.swipe(title, g.which) }.disabled(g.left == 0)
                }.contentShape(Rectangle()).onTapGesture(perform: see)
            } }
        }
    }
}

struct BinView: View {
    let app: AppModel
    var body: some View {
        let _ = app.tick; let whole = app.binnedItems(), others = Set(app.elsewhere), far = whole.filter(others.contains).count, mixed = far > 0 && far < whole.count, here = app.binHere && mixed
        let bin = Order.biggest.sort(here ? whole.filter { !others.contains($0) } : whole), size = bin.reduce(0) { $0 + $1.size }, o = here ? 0 : far
        let gone = app.unplugged == 0 ? "" : " " + Say.files(app.unplugged) + " more " + (app.unplugged == 1 ? "is" : "are") + " on a disk that isn't connected."
        let stuck = bin.filter { $0.problem == Fate.noTrash.why }
        if bin.isEmpty {
            Frame(app: app, title: "The Bin is empty", sub: gone.trimmingCharacters(in: .whitespaces)) { Quiet("Open the Mac Trash", go: app.openTrash) } content: { T("What you swipe away waits here until you empty the Bin.", 16, Look.soft).frame(maxHeight: .infinity) }
        } else {
            Frame(app: app, title: "Bin", sub: Say.files(bin.count, size) + (o > 0 && o < bin.count ? Say.dot + Say.n(o) + " from other folders" : o > 0 ? Say.dot + "all from other folders" : "") + ". Still in their folders until you empty the Bin." + gone) {
                if !stuck.isEmpty { Quiet("Move \(stuck.count) to a folder") { app.confirm("Move " + Say.files(stuck.count) + " to a folder?", "Each goes to a \"" + Scanner.pile + "\" folder in the folder you have open, or next to where it is now, so you can delete them yourself when you're sure.", "Move them") { app.empty(stuck, toFolder: true) } } }
                Quiet("Take all back") { app.confirm("Take everything back?", Say.files(bin.count) + " will be unsorted again.", "Take all back") { app.takeBack(bin) } }
                Bold("Empty the Bin") {
                    let folders = Say.count(Set(bin.map(\.folder)).count, "folder", "folders")
                    app.confirm(here ? "Empty only this part?" : "Empty the Bin?", Say.files(bin.count) + " (" + Say.bytes(size) + ")" + (o > 0 ? " from " + folders + ", " + (o == bin.count ? "none of them in the folders you have open," : Say.n(o) + " of them outside the folders you have open,") : "") + " will go to the Mac Trash. You can still get them back from there. The space is free once you empty that too.", "Empty the Bin") { app.empty(bin.filter { $0.status == .bin }, toFolder: false) }
                }
            } content: {
                VStack(alignment: .leading, spacing: 12) {
                    if mixed { Options(names: ["Every folder: " + Say.n(whole.count), "Only the open folders: " + Say.n(whole.count - far)], chosen: here ? 1 : 0) { app.binHere = $0 == 1 } }
                    Rows { ForEach(bin) { i in
                        Strip { Pic(app: app, item: i, w: 72, h: 72, r: 12) } middle: { VStack(alignment: .leading, spacing: 0) { T(i.name, 16, bold: true); T(Say.bytes(i.size) + Say.dot + app.roots.short(i.folder), 14, Look.soft); if let p = i.problem { W(p, 14, bold: true).padding(.top, 2) } } } right: {
                            Btn("Open", Look.back) { app.open(i) }; Btn("Take back", Look.green, Look.ink) { app.takeBack([i]) }
                        }
                    } }
                }
            }
        }
    }
}

struct SettingsView: View {
    let app: AppModel
    func head(_ s: String) -> some View { T(s, 18, bold: true).padding(EdgeInsets(top: 16, leading: 4, bottom: 2, trailing: 0)) }
    func line<V: View>(_ s: String, @ViewBuilder _ what: () -> V) -> some View { HStack { T(s, 15).help(s); Spacer(minLength: 10); what() }.padding(EdgeInsets(top: 7, leading: 18, bottom: 7, trailing: 8)).background(Look.panel, in: RoundedRectangle(cornerRadius: 18)) }
    func flip(_ on: Bool, _ set: @escaping (Bool) -> Void) -> some View { Btn(on ? "On" : "Off", on ? Look.green : Look.back, on ? Look.ink : Look.text) { set(!on); app.settings.save(); app.touch() } }
    static let words: [(Act, String)] = [(.bin, "Bin"), (.keep, "Keep"), (.later, "Save for later"), (.undo, "Undo (⌘Z always works too)"), (.play, "Play or pause a video or GIF, or read a document large"), (.mute, "Sound on or off"), (.open, "Open in another app"), (.show, "Show in Finder"), (.move, "Move to your folder (with Shift: choose another folder first)")]
    var body: some View {
        let _ = app.tick; let s = app.settings
        Frame(app: app, title: "Settings", sub: "Your files never leave this Mac.") { T("Version " + About.version, 15, Look.ink, bold: true).padding(.horizontal, 16).padding(.vertical, 8).background(Look.yellow, in: RoundedRectangle(cornerRadius: 18)) } content: {
            ScrollView { VStack(alignment: .leading, spacing: 6) {
                T("Updates", 18, bold: true).padding(EdgeInsets(top: 0, leading: 4, bottom: 2, trailing: 0))
                line("You have version " + About.version + ". Declutr never goes online by itself.") { Btn("Look for updates on GitHub", Look.strong, Look.onStrong) { NSWorkspace.shared.open(About.releases) }.help("Opens the downloads page in your browser") }
                line("What changed in each version") { Btn("Update log", Look.back) { app.go(.log) } }
                line("How it works, in three steps") { Btn("Open the welcome", Look.back) { app.go(.welcome(Welcome(app))) } }
                head("Keys")
                ForEach(Self.words, id: \.0) { a, w in let now = app.listening == a; line(w) { Btn(now ? "Press a key" : app.keyName(a), now ? Look.yellow : Look.strong, now ? Look.ink : Look.onStrong, radius: 16, h: 16, v: 7) { app.listening = a } } }
                Quiet("Use the original keys") { s.keys = Settings.defaults; s.save(); app.listening = nil; app.touch() }.padding(.top, 4)
                head("Where the Move key sends files"); line(s.moveTo.isEmpty ? "Asks the first time" : s.moveTo) { Btn("Choose", Look.back) { _ = app.moveFolder(ask: true) } }
                head("Playing and looks")
                line("Videos and GIFs start by themselves") { flip(s.autoPlay) { s.autoPlay = $0 } }; line("Sound in videos") { flip(!s.muted) { s.muted = !$0 } }
                let themes = ["light", "dark", "system"]; line("Colours") { Options(names: ["Light", "Dark", "Same as the Mac"], chosen: themes.firstIndex(of: s.theme) ?? 2, back: Look.back) { s.theme = themes[$0]; s.save(); app.look(); app.touch() } }
                head("Folders to leave out")
                ForEach(s.skip, id: \.self) { f in line(f) { Btn("Remove", Look.back) { s.skip.removeAll { $0 == f }; s.save(); app.rescan() } } }
                Quiet("Add a folder") { if let f = app.pick("Choose a folder to leave out", many: false, start: app.roots.chosen.first)?.first { let r = Disk.real(f); if !s.skip.contains(r) { s.skip.append(r); s.save(); app.rescan() } } }
            }.padding(.trailing, 10) }
        }
    }
}

struct LogView: View {
    let app: AppModel
    var body: some View {
        Frame(app: app, title: "Update log", sub: "What changed in each version, newest first.") {} content: {
            Rows { ForEach(About.log, id: \.[0]) { v in VStack(alignment: .leading, spacing: 6) { T("Version " + v[0] + (v[0] == About.version ? ", the one you have" : ""), 18, bold: true); ForEach(v.dropFirst(), id: \.self) { s in HStack(alignment: .top, spacing: 8) { T("•", 15, Look.soft); W(s, 15) } } }.padding(20).frame(maxWidth: .infinity, alignment: .leading).background(Look.panel, in: RoundedRectangle(cornerRadius: 20)) } }
        }
    }
}
