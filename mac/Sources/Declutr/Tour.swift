#if TOUR
// Only in the test build (build.sh --tour): walks through the app on a folder of dummy files, and writes down what it finds.
import AppKit
import DeclutrCore
import PDFKit
import SwiftUI

@MainActor enum Tour {
    /// The test window stays in the background, where the first click would only wake it.
    final class Host: NSHostingView<RootView> { override func acceptsFirstMouse(for e: NSEvent?) -> Bool { true } }
    static var out = "", d: Delegate!, lines: [String] = [], bad = 0
    static var app: AppModel { d.model }
    static func start(_ me: Delegate) {
        guard let o = ProcessInfo.processInfo.environment["DECLUTR_TOUR"], ProcessInfo.processInfo.environment["DECLUTR_DATA"] != nil else { print("needs DECLUTR_TOUR and DECLUTR_DATA"); exit(2) }
        out = o; d = me; try? FileManager.default.createDirectory(atPath: o, withIntermediateDirectories: true)
        Task { await run(); note(bad == 0 ? "ALL GOOD" : "\(bad) WRONG"); try? lines.joined(separator: "\n").write(toFile: out + "/tour.txt", atomically: true, encoding: .utf8); NSApp.terminate(nil) }
    }
    static func note(_ s: String) { lines.append(s); print(s); fflush(stdout) }
    static func check(_ ok: Bool, _ s: String) { if !ok { bad += 1 }; note((ok ? "ok     " : "WRONG  ") + s) }
    static func rest(_ s: Double) async { try? await Task.sleep(for: .seconds(s)) }
    static func until(_ s: Double = 10, _ f: () -> Bool) async -> Bool { let end = Date() + s; while Date() < end { if f() { return true }; await rest(0.05) }; return f() }

    /// The window as the screen shows it, videos too. The Mac lets an app picture its own windows without asking.
    typealias Shot = @convention(c) (CGRect, UInt32, UInt32, UInt32) -> Unmanaged<CGImage>?
    static func shot(_ name: String) async {
        await rest(0.6); guard let f = dlsym(UnsafeMutableRawPointer(bitPattern: -2), "CGWindowListCreateImage"), let i = unsafeBitCast(f, to: Shot.self)(.null, 8, UInt32(d.window.windowNumber), 1)?.takeRetainedValue() else { own(name); return }
        save(NSBitmapImageRep(cgImage: i), name)
    }
    /// The middle of the window as it is on screen now, to see whether something moved.
    static func picture(_ v: NSView) -> Data? { guard let f = dlsym(UnsafeMutableRawPointer(bitPattern: -2), "CGWindowListCreateImage"), let i = unsafeBitCast(f, to: Shot.self)(.null, 8, UInt32(d.window.windowNumber), 1)?.takeRetainedValue(), let c = i.cropping(to: CGRect(x: i.width * 3 / 10, y: i.height / 5, width: i.width * 4 / 10, height: i.height / 2)) else { return nil }; return NSBitmapImageRep(cgImage: c).tiffRepresentation }
    static func own(_ name: String) { let v = d.window.contentView!, r = v.bitmapImageRepForCachingDisplay(in: v.bounds)!; v.cacheDisplay(in: v.bounds, to: r); save(r, name + " (drawn)") }
    static func save(_ r: NSBitmapImageRep, _ n: String) { try? r.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: out + "/" + n + ".png")) }

    /// A real key press, through the same way in as the keyboard.
    static func key(_ code: UInt16, _ s: String = "", _ f: NSEvent.ModifierFlags = []) { if let e = NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: f, timestamp: ProcessInfo.processInfo.systemUptime, windowNumber: d.window.windowNumber, context: nil, characters: s, charactersIgnoringModifiers: s, isARepeat: false, keyCode: code) { NSApp.sendEvent(e) } }
    static func mouse(_ from: CGPoint, _ to: CGPoint, steps: Int = 8, hold: String? = nil) async {
        func send(_ t: NSEvent.EventType, _ p: CGPoint) { if let e = NSEvent.mouseEvent(with: t, location: p, modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime, windowNumber: d.window.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 1) { NSApp.postEvent(e, atStart: false) } }
        send(.leftMouseDown, from); for n in 1...steps { await rest(0.02); send(.leftMouseDragged, CGPoint(x: from.x + (to.x - from.x) * Double(n) / Double(steps), y: from.y + (to.y - from.y) * Double(n) / Double(steps))) }
        if let hold { await shot(hold) }; send(.leftMouseUp, to); await rest(0.4)
    }

    static func run() async {
        check(await until(20) { app.scan.done && app.snap.count > 0 }, "scan done: \(app.snap.count) files"); check(Look.haveLetters, "Host Grotesk loaded")
        check(!app.snap.contains { $0.path.contains(".photoslibrary") }, "photo library skipped")
        let parts: [(String, () async -> Void)] = [("swiping", swiping), ("lists", lists), ("papers", papers), ("finds", finds), ("stats", stats), ("welcome", welcome), ("films", films), ("shrink", shrink)], only = ProcessInfo.processInfo.environment["DECLUTR_PART"]
        if ProcessInfo.processInfo.environment["DECLUTR_LIGHT"] != nil { app.settings.theme = "light"; app.look() }
        await rest(1); await shot("01 start"); for p in parts where only == nil || only == p.0 { await p.1() }
    }

    static func swiping() async {
        app.swipe("Biggest first") { _ in true }; let deck = app.deck!; await rest(0.8); await shot("02 swipe photo")
        let a = deck.current!; key(123); await rest(0.5); check(a.status == .bin && deck.pos == 1, "left arrow bins " + a.name)
        let b = deck.current!; key(124); await rest(0.5); check(b.status == .keep, "right arrow keeps"); let c = deck.current!; key(126); await rest(0.5); check(c.status == .later, "up arrow saves for later")
        key(125); await rest(0.5); check(c.status == .none && deck.current == c, "down arrow undoes"); key(6, "z", .command); await rest(0.5); check(b.status == .none && deck.current == b, "command Z undoes")
        let mid = CGPoint(x: d.window.contentView!.bounds.midX, y: d.window.contentView!.bounds.midY + 60)
        await mouse(mid, CGPoint(x: mid.x + 60, y: mid.y - 8)); check(deck.current == b && b.status == .none, "a short drag goes back")
        await mouse(mid, CGPoint(x: mid.x - 260, y: mid.y - 10), hold: "03 dragging left"); check(b.status == .bin, "dragging left bins"); await rest(0.3)
        let e = deck.current!; await mouse(mid, CGPoint(x: mid.x + 10, y: mid.y + 240)); check(e.status == .later, "dragging up saves for later")
        app.back(); app.swipe("Videos") { $0.video && !$0.path.contains("Broken") }; let v = app.deck!
        for n in 0..<4 {
            guard let i = v.current else { break }; let on = await until { v.now?.player?.running == true && (v.now?.player?.at ?? 0) > 0.4 }; check(on, "plays " + i.name + " \(v.now?.player.map { "\(Int($0.size.width))x\(Int($0.size.height)), \(Say.time($0.length))" } ?? "")")
            if n < 2 { await shot("04 video \(n + 1)") }
            if n == 0, let p = v.now?.player { let was = p.length * 0.5; p.scrub(was); await rest(0.3); p.release(); check(await until { abs(p.at - was) < 1 && p.running }, "timeline jumps to the middle and plays on"); key(49); await rest(0.3); check(!p.running, "space pauses"); key(49); check(await until { p.running }, "space plays"); key(46, "m"); check(p.muted && app.settings.muted, "M turns the sound off"); key(46, "m"); check(!p.muted, "M turns it on")
                await mouse(mid, CGPoint(x: mid.x + 90, y: mid.y - 6), hold: "05 dragging a video") }
            key(124); await rest(0.4)
        }
        app.back(); app.swipe("GIF") { $0.gif }; let g = app.deck!; check(await until { g.now?.picture != nil }, "GIF shows"); let one = g.now?.picture; check(await until { g.now?.picture !== one }, "GIF moves"); await shot("06 gif"); app.back()
        app.swipe("Broken") { $0.path.contains("Broken") }; await rest(1.2); check(app.deck?.now?.failed == true, "damaged photo: " + (app.deck?.now?.note ?? "")); await shot("07 broken"); key(124); await rest(1.2); check(app.deck?.now?.failed == true, "damaged video: " + (app.deck?.now?.note ?? "")); app.back()
        // The Move key, and back.
        let to = (app.roots.chosen[0] as NSString).deletingLastPathComponent + "/moved here"; try? FileManager.default.createDirectory(atPath: to, withIntermediateDirectories: true); app.settings.moveTo = to
        app.swipe("Move") { $0.name == "lake.png" }; await rest(0.5); if let i = app.deck?.current { key(3, "f"); check(await until { Disk.exists(to + "/" + i.name) && !Disk.exists(i.path) }, "F moves it to the folder"); await rest(0.3); key(125); check(await until { Disk.exists(i.path) && !Disk.exists(to + "/" + i.name) }, "undo brings it back") }; app.back()
        app.showBin(); await shot("08 bin"); let n = app.binned().n; check(n == 2, "2 files in the Bin (\(n))")
        app.confirm("Empty the Bin?", Say.files(n) + " will go to the Mac Trash. You can still get them back from there. The space is free once you empty that too.", "Empty the Bin") {}; await shot("09 question"); app.ask = nil
        let list = app.binnedItems(), real = Files.toTrash; var trashed: [URL] = []; Files.toTrash = { let u = try real($0); if let u { trashed.append(u) }; return u }; app.empty(list, toFolder: false)
        check(await until { app.busyText == nil }, "emptying ends"); check(trashed.count == 2 && list.allSatisfy { !Disk.exists($0.path) } && trashed.allSatisfy { Disk.exists($0.path) }, "both are in the Mac Trash"); Files.toTrash = real; await shot("10 emptied"); app.home()
    }

    /// The wheel, given to whatever view the window finds under the pointer.
    static func scroll(_ y: Int32) async {
        let f = d.window.frame; Holder.scrolling = true; let hit = d.window.contentView!.hitTest(NSPoint(x: f.width / 2, y: f.height / 2 + 60)); Holder.scrolling = false
        for _ in 0..<10 { if let e = CGEvent(scrollWheelEvent2Source: nil, units: .pixel, wheelCount: 1, wheel1: y / 10, wheel2: 0, wheel3: 0), let n = NSEvent(cgEvent: e) { hit?.scrollWheel(with: n) }; await rest(0.02) }
    }
    static func papers() async {
        func state() -> [String] { app.snap.filter(\.document).map { "\($0.name) \(Disk.facts($0.path)!.size) \(Disk.facts($0.path)!.written.timeIntervalSince1970)" }.sorted() }
        let dir = app.snap.first { $0.document }.map(\.folder) ?? "", was = state(), files = (try? FileManager.default.contentsOfDirectory(atPath: dir))?.sorted() ?? []; check(!app.snap.contains { $0.name.hasPrefix("~$") }, "~$ files are skipped")
        app.home(); app.swipe("Documents") { $0.document }; let deck = app.deck!; key(49); await rest(1.6); check(app.large != nil, "Space opens a document large"); key(121); await rest(0.5); await shot("19 reading large"); key(49); await rest(0.3); check(app.large == nil, "Space closes it"); let c = CGPoint(x: d.window.contentView!.bounds.midX, y: d.window.contentView!.bounds.midY + 60); await mouse(c, c); check(app.large != nil, "a click opens it too"); key(53); await rest(0.3); check(app.large == nil && deck.pos == 0, "Esc closes it"); let mid = CGPoint(x: d.window.contentView!.bounds.midX, y: d.window.contentView!.bounds.midY + 60)
        var seen = 0; while seen < 12, let i = deck.current, let p = deck.now?.paper { seen += 1
            let t = Date(); _ = await until(30) { if case .looking = p.state { return false }; return true }; let took = Date().timeIntervalSince(t)
            switch p.state {
            case .no(let s): check(i.name.contains("damaged") || i.name.contains("secret"), i.name + ": " + s); await shot("20 " + i.name)
            case .looking: check(false, i.name + " never opened")
            default:
                check(!i.name.contains("damaged"), i.name + " opens, \(p.pages) pages, " + String(format: "%.1f s", took)); await rest(1); await shot("20 " + i.name)
                p.turn(1); await rest(0.6); await shot("21 " + i.name + " next"); let before = d.window.contentView!, had = picture(before); await scroll(-700); let sent = Date(); var moved = await until(5) { picture(before) != had }; let slow = Date().timeIntervalSince(sent); if !moved { await scroll(-700); moved = await until(5) { picture(before) != had }; note("       only the second try moved it: \(moved)") }; check(moved && slow < 5, "the mouse wheel scrolls " + i.name + String(format: ", seen after %.2f s", slow)); await shot("22 " + i.name + " scrolled"); if p.pages > 1 { check(p.page > 2 || p.pages < 4, "page \(p.page) of \(p.pages) after turning and scrolling"); key(119); await rest(0.6); check(p.page == p.pages, "End goes to the last page"); await shot("22b " + i.name + " end") }
                check(d.window.firstResponder === d.window || !(d.window.firstResponder is PDFView), "keys stay with the app")
            }
            if i.name.contains("letter.docx") { await mouse(mid, CGPoint(x: mid.x + 250, y: mid.y - 8), hold: "23 dragging a document"); check(i.status == .keep, "dragging a document keeps it") } else { key(124); await rest(0.35); check(i.status == .keep, "the arrow key still swipes " + i.name) }
        }
        app.back(); app.go(.browse(Browse(app, "Documents") { $0.document })); await rest(2.5); await shot("24 documents grid"); app.home()
        check(state() == was, "size and date of every document unchanged"); check(((try? FileManager.default.contentsOfDirectory(atPath: dir))?.sorted() ?? []) == files, "nothing new beside them")
        // Quick swiping past documents that are still opening.
        for i in app.snap where i.document { app.set(i, .none) }; app.swipe("Fast") { $0.document }; let t = Date(); var slow = 0.0; while app.deck?.current != nil { let a = Date(); key(124); slow = max(slow, Date().timeIntervalSince(a)); await rest(0.02) }; check(slow < 0.15, String(format: "swiping doesn't wait for previews: slowest key %.0f ms, all in %.1f s", slow * 1000, Date().timeIntervalSince(t))); app.home()
    }

    static func films() async {
        app.swipe("Videos") { $0.name == "wide clip.mp4" || $0.name == "phone turned.mov" }; let v = app.deck!, first = v.current!; check(await until { v.now?.player?.running == true }, "plays"); let was = Files.digest(first.path); v.trim(); let t = app.trimming!; check(await until { t.able && t.all > 0 }, "trim page ready"); await rest(1); await shot("60 trim")
        key(49); for _ in 0..<2 { key(124) }; await rest(0.4); key(31, "o"); let end = t.to * t.all; check(end > 1.9 && end < 5.5, "O sets the end at \(Trim.exact(end))"); 
        t.grab(1); t.drag(0.2); t.drop(); await rest(0.3); check(t.from < 0.2 && t.from > 0, "the start jumps to \(Trim.exact(t.from * t.all))"); await shot("61 trim chosen"); let n = app.snap.count; t.save(replace: false); check(await until(20) { app.trimming == nil }, "saved: " + (app.toast ?? "")); check(app.snap.count == n + 1 && Files.digest(first.path) == was, "a new clip, and the original is the same"); await shot("62 trimmed")
        v.trim(); let u = app.trimming!; _ = await until { u.can || u.able && u.all > 0 }; u.grab(2); u.drag(0.5); u.drop(); await rest(0.3); app.set(first, .later); u.save(replace: true); check(await until(20) { app.trimming == nil }, "replaced: " + (app.toast ?? "")); let now = app.snap.last!; check(now.path == first.path && now.status == .later && first.status == .gone, "same name, same choice"); check(await until { v.now?.player?.running == true && v.current === now }, "the new one plays on the swipe page")
        v.trim(); let w = app.trimming!; _ = await until { w.able }; key(53); check(app.trimming == nil, "Esc closes it"); app.back()
    }
    static func shrink() async {
        check(await until(40) { app.similar?.done == true }, "checks done"); app.showShrink(); let s = app.shrinker!; check(await until(20) { s.looked }, "looked at the videos"); await shot("65 shrink"); note("       " + s.clips.map { $0.item.name + ", worth it: \($0.worth(false))" }.joined(separator: "; ")); guard let c = s.clips.first(where: { $0.worth(false) }) else { check(false, "found the big one"); return }; let i = c.item
        s.add(c); check(await until(20) { c.now.part > 0.2 }, "working"); await shot("66 shrinking"); check(app.isShrinkBusy && app.isShrinking(i), "marked as busy"); c.cancel(); check(await until(10) { c.now.step == .idle } && Disk.exists(i.path), "Stop leaves the original"); check(!s.going || c.now.step == .idle, "idle again")
        s.add(c); check(await until(90) { c.now.step == .done || c.now.step == .failed }, "finished"); check(c.now.step == .done, c.now.step == .done ? Say.bytes(i.size) + " became " + Say.bytes(c.now.now) + ", guessed " + Say.bytes(c.after(false)) : c.now.note); await rest(0.5); check(!Disk.exists(i.path) && app.snap.contains { $0.name == "big noisy (small).mp4" }, "the small one took its place"); await shot("67 shrunk")
        check((try? FileManager.default.contentsOfDirectory(atPath: i.folder).contains { $0.contains("declutr-part") }) == false, "nothing unfinished left"); app.back()
    }
    static func finds() async {
        check(await until(40) { app.similar?.done == true }, "both checks finish by themselves"); app.home(); app.go(.finds(Finds(app, .copies))); let c = app.page.finds!
        check(c.groups.map(\.count) == [3, 2], "3 copies of one photo, and 2 broken files that are the same"); await shot("30 copies"); c.binAllCopies(); await shot("31 copies question"); key(36); await rest(0.3); check(app.binned().n == 3 && c.groups.allSatisfy { $0.filter { $0.status != .bin }.count == 1 }, "Bin all leaves one of each"); await shot("32 copies binned")
        c.flip(c.groups[0].first { $0.status != .bin }!, in: c.groups[0]); check(app.binned().n == 3, "the last copy can't go: " + (app.toast ?? "")); app.takeBack(app.binnedItems()); app.toast = nil; app.back()
        app.go(.finds(Finds(app, .similar))); let s = app.page.finds!; check(s.groups.contains { $0.filter { $0.name.hasPrefix("burst") }.count == 3 }, "the burst is one group"); await rest(0.6); await shot("33 similar")
        let g = s.groups.first { $0[0].name.hasPrefix("burst") }!; app.large = Large(app, g, at: g[1], browsing: false, bestFirst: true) { _ in }; key(125); check(g[1].status == .bin, "down bins in similar photos"); key(126); check(g[1].status == .none, "up takes back"); await shot("34 similar large"); key(53); s.tidy(g); check(g[0].status == .keep && g[1].status == .bin && g[2].status == .bin, "keep the best, bin the rest"); await shot("35 similar tidied"); app.takeBack(g); app.back()
        app.go(.finds(Finds(app, .bad))); let b = app.page.finds!; note("       found: " + b.bad.map { $0.0.name + " " + $0.1.rawValue }.sorted().joined(separator: ", ")); check(Set(b.bad.map(\.0.name)) == ["soft.jpg", "shaken.jpg", "black.jpg"], "only the photos that went wrong"); await rest(0.6); await shot("36 blurry and dark")
        b.choice = 2; check(b.shown.count == 1, "only dark"); b.choice = 0; app.set(b.bad[0].0, .keep); check(b.left.count == 2, "a kept one is left out of Bin all"); b.binAllBad(); await shot("37 blurry question"); check(app.binned().n == 0, "nothing goes before the question is answered"); key(36); await rest(0.2); check(app.binned().n == 2 && b.bad[0].0.status == .keep, "2 binned, the kept one stays"); app.back()
    }
    static func stats() async {
        var d = Dummy(); for n in 0..<900 { let s: Status = [.bin, .keep, .bin, .later, .filed, .gone, .keep][Int(d.next() % 7)], ago = Double(d.next() % 380) * 86400 + Double(d.next() % 50000); app.store.record("/dummy/\(d.next() % 5)/file \(n)." + ["jpg", "mp4", "pdf"][Int(d.next() % 3)], size: Int64(d.next() % 90_000_000), written: Date(), s, when: Date().addingTimeInterval(-ago)) }
        check([StatsView.bin, StatsView.moved, StatsView.later, StatsView.keep].map { p in p.of({ var t = Tally(); t.count(.filed, 1); t.count(.later, 1); t.count(.later, 1); t.count(.keep, 1); t.count(.keep, 1); t.count(.keep, 1); return t }()) } == [0, 1, 2, 3], "each colour shows its own number"); app.home(); await shot("40 start"); app.go(.stats); await shot("41 stats"); if let s = scroller(d2: Tour.d.window.contentView!) { for n in 1...3 { s.contentView.scroll(to: NSPoint(x: 0, y: Double(n) * 640)); s.reflectScrolledClipView(s.contentView); await shot("41 stats \(n)") } }; app.back()
    }
    struct Dummy { var s: UInt64 = 88172645463325252; mutating func next() -> UInt64 { s ^= s << 13; s ^= s >> 7; s ^= s << 17; return s } }
    static func scroller(d2 v: NSView) -> NSScrollView? { if let s = v as? NSScrollView, (s.documentView?.frame.height ?? 0) > s.frame.height + 50 { return s }; for x in v.subviews.reversed() { if let s = scroller(d2: x) { return s } }; return nil }
    static func welcome() async {
        app.go(.welcome(Welcome(app))); let w = app.page.welcome!; await shot("50 welcome 1"); key(36); await rest(0.4); check(w.step == 1, "Return goes on"); await shot("51 welcome 2")
        for k in [123, 124, 126, 125] as [UInt16] { key(k); await rest(0.4) }; check(w.did.count == 4, "all four keys tried"); check(app.store.total().swipes == 0, "practising changes nothing"); await shot("52 welcome 2 done"); key(36); await rest(0.4); await shot("53 welcome 3"); key(36); check(app.settings.welcomed && app.page.welcome == nil, "it ends on the start page and won't come back")
    }

    static func lists() async {
        app.go(.groups(months: true)); await shot("11 months"); app.back(); app.go(.groups(months: false)); await shot("12 folders")
        app.go(.browse(Browse(app, "Everything") { _ in true })); await rest(0.8); await shot("13 grid"); let b = app.page.browse!; key(124); key(124); key(125); check(b.at != nil, "arrow keys choose in the grid"); b.resize(330); await rest(0.8); await shot("14 grid, large pictures"); b.resize(170)
        key(36); await rest(0.8); check(app.large != nil, "Return opens it large"); await shot("15 large"); key(124); await rest(0.6); key(53); await rest(0.3); check(app.large == nil && app.page.browse === b, "Escape goes back to the grid")
        app.back(); app.back(); app.go(.settings); await shot("16 settings"); app.listening = .bin; key(0, "a"); check(app.settings.keys[.bin] == "A", "a key can be changed"); app.settings.keys = Settings.defaults
        app.settings.theme = "dark"; app.look(); await shot("17 settings, dark"); app.back(); await shot("18 start, dark"); app.settings.theme = "light"; app.look(); app.go(.places); await shot("19 your folders"); app.back()
    }
}
#endif
