import AppKit
import DeclutrCore
import Observation
import SwiftUI

typealias Settings = DeclutrCore.Settings

enum About {
    static let name = "Declutr", version = "1.0", releases = URL(string: "https://github.com/jiims/Declutr/releases")!
    static let log: [[String]] = [["1.0", "The first version for the Mac. It works like the Windows one, and what you bin goes to the Mac Trash."]]
}

/// A page that Back can return to.
@MainActor final class Page: Identifiable {
    enum What { case hello, home, welcome(Welcome), places, deck(Deck), groups(months: Bool), browse(Browse), finds(Finds), bin, settings, log, stats, shrink }
    let what: What
    init(_ w: What) { what = w }
    var deck: Deck? { if case .deck(let d) = what { return d }; return nil }
    var finds: Finds? { if case .finds(let f) = what { return f }; return nil }
    var welcome: Welcome? { if case .welcome(let w) = what { return w }; return nil }
    var browse: Browse? { if case .browse(let b) = what { return b }; return nil }
}

/// A question on top of the page.
struct Ask { let title: String, body: String, yes: String, go: () -> Void; var other: String?, otherGo: (() -> Void)? }

/// The window: which files there are, which page is open, and what every page shares.
@MainActor @Observable final class AppModel {
    let store: Store
    let settings: Settings
    let pics = Pictures()
    let mover: Mover
    private(set) var roots = Roots()
    private(set) var scan = Scanner(Roots())
    private(set) var snap: [Item] = []
    private(set) var pages: [Page] = []
    /// Goes up with every choice, so that what is on screen counts again.
    private(set) var tick = 0
    var toast: String?
    var ask: Ask?
    var busyText: String?
    var large: Large?
    var trimming: Trim?
    var listening: Act?
    private(set) var shrinker: Shrinker?
    private(set) var elsewhere: [Item] = []
    private(set) var unplugged = 0
    private(set) var copies: Copies?
    private(set) var similar: Similar?
    @ObservationIgnored private var told = 0
    var binHere = false
    @ObservationIgnored private var sawDone = false
    @ObservationIgnored private var beat: Timer?
    @ObservationIgnored private var toastEnd: Task<Void, Never>?
    @ObservationIgnored private var busy = 0
    @ObservationIgnored private var stopEmptying = Shared(false)
    @ObservationIgnored private var full = false
    @ObservationIgnored private(set) var leaving = false
    @ObservationIgnored var quit: () -> Void = {}

    init(dir: String, folders: [String]) {
        Own.begin(dir: dir); store = Store(dir: dir); settings = Settings(dir: dir); mover = Mover(store)
        mover.busy = { [weak self] n in MainActor.assumeIsolated { self?.work(n) } }
        beat = Timer.scheduledTimer(withTimeInterval: 0.7, repeats: true) { [weak self] _ in MainActor.assumeIsolated { self?.onBeat() } }
        look(); open(folders.isEmpty ? settings.folders : folders, remember: !folders.isEmpty)
        if roots.chosen.isEmpty, !settings.welcomed { pages = [Page(.welcome(Welcome(self)))] }
    }
    var page: Page { pages.last! }
    var deck: Deck? { page.deck }
    func touch() { tick += 1 }

    // ----- work that must not be cut off -----
    func work(_ n: Int) { busy += n; if busy == 0, leaving { quit() } }
    /// True if the app can close now. Otherwise the file in hand is finished first, and `quit` follows.
    func canLeave() -> Bool {
        deck?.leave(); large?.close(); trimming?.leave(); shrinker?.stop(); if busy == 0 { return true }
        if !leaving { leaving = true; stopEmptying.now = true; say("Finishing the file in hand, then " + About.name + " closes.") }
        return false
    }

    // ----- the files -----
    @discardableResult func set(_ i: Item, _ s: Status) -> Bool {
        let ok = store.set(i, s); tick += 1
        if !ok, !full { full = true; say("Your choice couldn't be written down. Your Mac's disk may be full, so make some room before you go on.") }
        return ok
    }
    func binnedItems() -> [Item] { snap.filter { $0.status == .bin } + elsewhere.filter { $0.status == .bin } }
    func binned() -> (n: Int, bytes: Int64) { let b = binnedItems(); return (b.count, b.reduce(0) { $0 + $1.size }) }
    static func isFresh(_ i: Item) -> Bool { i.status == .none && !i.missing }

    private func findElsewhere() {
        elsewhere = []; unplugged = 0; let scan = scan, store = store, roots = roots, skip = settings.skip      // off the main thread, because a sleeping or network disk can take a while
        Task { let r = await Task.detached { store.elsewhere(roots, skip: skip) }.value; if scan === self.scan { elsewhere = r.items; unplugged = r.away; tick += 1 } }
    }

    /// Opens these folders, instead of the ones that are open now.
    func open(_ folders: [String], remember: Bool = true, stay: Bool = false) {
        if isShrinkBusy { say("Wait until the videos are done, or stop them first."); return }
        var good: [String] = []; for f in folders { if let no = Disk.exists(f) ? Roots.refuse(f) : nil { say(no) } else { good.append(f) } }
        let r = Roots(good); if remember, r.chosen.isEmpty, !folders.isEmpty { return }
        scan.stop(); stopChecks(); roots = r; scan = Scanner(r); snap = []; sawDone = false
        if remember { settings.folders = r.chosen; settings.save() }
        if r.available.isEmpty { sawDone = true; scan.run(store, skip: []) } else { scan.start(store, skip: settings.skip) }
        findElsewhere(); if !stay { home() }
    }
    func rescan() { open(roots.chosen, stay: true) }
    func addFolders(_ f: [String]) { var r = roots; for p in f { if let no = Roots.refuse(p) { say(no) } else if !r.add(p) { say("That folder is already open, or inside one that is.") } }; if r != roots { open(r.chosen, stay: !roots.chosen.isEmpty) } }
    func addFolder() { if let f = pick("Choose one or more folders to add", many: true) { addFolders(f) } }
    func removeFolder(_ f: String) { var r = roots; r.remove(f); let stay = !r.chosen.isEmpty; settings.folders = r.chosen; settings.save(); if stay { open(r.chosen, stay: true) } else { roots = r; open([], stay: false) } }
    func dropped(_ urls: [URL]) {
        var f: [String] = []; for u in urls { let p = Disk.isFolder(u.path) ? u.path : (u.path as NSString).deletingLastPathComponent; if !f.contains(p) { f.append(p) } }
        if f.isEmpty || large != nil || trimming != nil || busyText != nil { return }
        if roots.chosen.isEmpty { open(f); return }
        let name = f.count == 1 ? "\"" + (f[0] as NSString).lastPathComponent + "\"" : "these \(f.count) folders"
        ask = Ask(title: "Open " + name + "?", body: "You can add " + (f.count == 1 ? "it" : "them") + " to the folders you have open, or open only " + (f.count == 1 ? "this one." : "these."), yes: "Add", go: { self.addFolders(f) }, other: "Open only " + (f.count == 1 ? "this" : "these"), otherGo: { self.open(f) })
    }
    /// A disk was connected: if one of the folders was waiting for it, look again.
    func diskCame() { if roots.chosen.contains(where: { Disk.isFolder($0) && !scan.roots.available(atStart: $0) }) { rescan() } else { findElsewhere() } }

    private func onBeat() {
        watch(); if sawDone { return }; let done = scan.done, items = scan.items; if items.count != snap.count || done { snap = items; tick += 1 }
        if done { sawDone = true; startChecks() }
        for p in pages { if let d = p.deck, p === page { if done || d.current == nil { d.refill(keep: true) } } }
    }
    func include(_ i: Item) { scan.add(i); snap = scan.items; tick += 1 }

    /// Lets the user pick folders. Nothing if they changed their mind.
    func pick(_ title: String, many: Bool, start: String? = nil) -> [String]? {
        let p = NSOpenPanel(); p.canChooseDirectories = true; p.canChooseFiles = false; p.allowsMultipleSelection = many; p.message = title; p.prompt = "Choose"; p.canCreateDirectories = true
        if let start, Disk.isFolder(start) { p.directoryURL = URL(fileURLWithPath: start) }
        return p.runModal() == .OK ? p.urls.map(\.path) : nil
    }
    func chooseFolder() { if let f = pick("Choose one or more folders with photos, videos or documents", many: true, start: roots.chosen.first) { open(f) } }

    // ----- the pages -----
    func go(_ w: Page.What) { page.deck?.leave(); pages.append(Page(w)); listening = nil; if pages.count > 12 { pages.remove(at: 1) } }
    func home() { for p in pages { p.deck?.leave() }; listening = nil; pages = [Page(roots.chosen.isEmpty ? .hello : .home)] }
    /// To the page you came from, at the same place in its list.
    func back() { if pages.count < 2 { if case .home = page.what {} else { home() }; return }; page.deck?.leave(); pages.removeLast(); listening = nil; page.deck?.resume(); page.finds?.update(again: true); tick += 1 }
    func swipe(_ title: String, later: Bool = false, _ which: @escaping (Item) -> Bool) { go(.deck(Deck(self, title, later: later, belongs: which))) }
    func showBin() { binHere = false; go(.bin) }
    func say(_ s: String) { toast = s; toastEnd?.cancel(); toastEnd = Task { try? await Task.sleep(for: .seconds(6)); if !Task.isCancelled { withAnimation { self.toast = nil } } } }
    func confirm(_ title: String, _ body: String, _ yes: String, go: @escaping () -> Void) { ask = Ask(title: title, body: body, yes: yes, go: go) }

    // ----- keys -----
    /// True if the key was used.
    func press(_ key: String, held: Bool, shift: Bool, control: Bool, command: Bool, option: Bool) -> Bool {
        if busyText != nil { return true }
        if ask != nil { if key == "Escape" { ask = nil } else if key == "Return", let a = ask { ask = nil; a.go() }; return true }
        if let t = trimming { if command { return false }; return held && key != "Left" && key != "Right" ? true : t.press(key, shift: shift) }
        if let large { if command { return false }; return large.press(key, held: held, shift: shift) }
        if let a = listening {
            if command { return false }
            if key == "Escape" { listening = nil } else if settings.setKey(a, key) { settings.save(); listening = nil }
            tick += 1; return true
        }
        if let deck {
            if (command || control) && key == "Z" { if !held { deck.undo() }; return true }
            if command || control || option { return false }
            if key == "Escape" { back(); return true }
            return deck.press(key, held: held, shift: shift)
        }
        if let w = page.welcome, !command, !control, !option { return w.press(key, held: held) }
        if let b = page.browse, !option, !control, b.press(key, command: command) { return true }
        if key == "Escape", !command { back(); return true }
        return false
    }
    func keyName(_ a: Act) -> String { Self.keyName(settings.keys[a] ?? "") }
    static func keyName(_ k: String) -> String { ["Left": "←", "Right": "→", "Up": "↑", "Down": "↓"][k] ?? k }

    // ----- sound and looks -----
    func toggleSound(_ p: Player?) { settings.muted.toggle(); p?.muted = settings.muted; settings.save(); tick += 1 }
    func setVolume(_ v: Int, _ p: Player?) { settings.muted = v == 0; if v > 0 { settings.volume = v }; p?.volume = settings.volume; p?.muted = settings.muted; tick += 1 }
    func look() { NSApp.appearance = settings.theme == "light" ? NSAppearance(named: .aqua) : settings.theme == "dark" ? NSAppearance(named: .darkAqua) : nil }

    func open(_ i: Item, inFinder: Bool = false) {
        guard Disk.exists(i.path) else { say("This file isn't there any more."); return }
        if inFinder { NSWorkspace.shared.activateFileViewerSelecting([i.url]) } else if !NSWorkspace.shared.open(i.url) { say("No app on this Mac opens this kind of file.") }
    }
    func openTrash() { if let t = try? FileManager.default.url(for: .trashDirectory, in: .userDomainMask, appropriateFor: nil, create: false) { NSWorkspace.shared.open(t) } }

    /// Where the Move key sends files. Asks the first time, or when a new place is wanted.
    func moveFolder(ask: Bool) -> String? {
        if !ask, Disk.isFolder(settings.moveTo) { return settings.moveTo }
        guard let f = pick("Choose where the Move key sends files", many: false, start: Disk.isFolder(settings.moveTo) ? settings.moveTo : roots.chosen.first)?.first else { return nil }
        if Packages.around(Disk.real(f)) != nil { say("That folder is a library that belongs to another app. Choose a different one."); return nil }
        settings.moveTo = f; settings.save(); tick += 1; return f
    }

    // ----- emptying the Bin -----
    func empty(_ list: [Item], toFolder: Bool) {
        if list.isEmpty || busyText != nil { return }
        busyText = toFolder ? "Moving" : "Emptying"; stopEmptying = Shared(false); work(1); let stop = stopEmptying, store = store, outer = roots.outer
        Task {
            let done = await Task.detached(priority: .userInitiated) { () -> [(Item, Fate)] in
                var o: [(Item, Fate)] = []
                for (n, i) in list.enumerated() {
                    if stop.now { break }
                    if n % 5 == 0 { let s = (toFolder ? "Moving " : "Emptying ") + Say.n(n + 1) + " of " + Say.n(list.count); DispatchQueue.main.async { if self.busyText != nil { self.busyText = s } } }
                    let f = toFolder ? Files.moveToPile(i, root: outer.first { Disk.inside(i.path, $0) } ?? i.folder) : Files.trash(i)
                    if f == .trashed || f == .moved { store.record(i, f == .moved ? .moved : .gone) } else if f == .missing { store.record(i, .none) }      // written down at once, in case the app stops
                    o.append((i, f))
                }
                return o
            }.value
            var ok = 0, bad = 0, bytes: Int64 = 0
            for (i, f) in done { switch f { case .trashed, .moved: ok += 1; bytes += i.size; i.status = .gone; i.problem = nil; case .missing: i.missing = true; i.status = .none; default: bad += 1; i.problem = f.why } }
            busyText = nil; tick += 1
            say(Say.files(ok) + " (" + Say.bytes(bytes) + (toFolder ? ") moved to the folder." : ") sent to the Mac Trash.") + (bad > 0 ? " " + Say.files(bad) + " stayed here, each with the reason." : "")); work(-1)
        }
    }
    func stopEmptyingNow() { stopEmptying.now = true }
    func takeBack(_ list: [Item]) { for i in list { store.set(i, .none); i.problem = nil }; tick += 1 }

    // ----- checks in the background, filled in further on -----
    private func startChecks() { let c = Copies(), s = Similar(); s.after = c; copies = c; similar = s; c.start(snap, store); s.start(snap, store); page.finds?.update(); if case .shrink = page.what { startShrinker() } }
    private func stopChecks() { copies?.stop = true; similar?.stop = true; shrinker?.stop(); copies = nil; similar = nil; shrinker = nil }
    /// The check whose page is open hurries, and its page shows how far it is.
    private func watch() {
        let f = page.finds; copies?.front = f?.sort == .copies; similar?.front = f != nil && f!.sort != .copies; let now = (copies?.done == true ? 1 : 0) + (similar?.done == true ? 2 : 0)
        if let f, now != told || f.sort == .copies && copies?.done == false || f.sort != .copies && similar?.done == false { f.update(); tick += 1 }; told = now; if case .shrink = page.what { tick += 1 }
    }
    private func startShrinker() {
        if shrinker != nil || !sawDone { return }; let s = Shrinker(store, full: settings.fullSize); shrinker = s
        s.busy = { [weak self] n in MainActor.assumeIsolated { self?.work(n) } }; s.made = { [weak self] _, m in MainActor.assumeIsolated { self?.include(m.item) } }; s.look(snap)
    }
    func showShrink() { startShrinker(); go(.shrink) }
    var isShrinkBusy: Bool { shrinker?.going ?? false }
    func isShrinking(_ i: Item) -> Bool { shrinker?.has(i) ?? false }
    func canTrim(_ i: Item) -> Bool { Trimmer.kind(i) }
    /// Opens the trim page over everything. "then" gets the new clip, if there is one, and whether it took the original's place.
    func showTrim(_ i: Item, then: @escaping (Item?, Bool) -> Void) { trimming = Trim(self, i, then: then) }
}
