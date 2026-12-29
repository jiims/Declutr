import Foundation
import Testing
@testable import DeclutrCore

/// A new folder in the temporary place for each test, with dummy files only.
final class Yard {
    let root: String, data: String
    init() {
        let base = Disk.real(NSTemporaryDirectory()) + "/declutr-test-" + UUID().uuidString
        root = base + "/files"; data = base + "/data"
        for d in [root, data] { try! FileManager.default.createDirectory(atPath: d, withIntermediateDirectories: true) }
    }
    deinit { try? FileManager.default.removeItem(atPath: (root as NSString).deletingLastPathComponent) }
    @discardableResult func make(_ name: String, _ text: String = "dummy", at: Date? = nil) -> String {
        let p = root + "/" + name; try! FileManager.default.createDirectory(atPath: (p as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        try! Data(text.utf8).write(to: URL(fileURLWithPath: p)); if let at { try! FileManager.default.setAttributes([.modificationDate: at], ofItemAtPath: p) }; return p
    }
    func scan(_ store: Store, _ roots: [String]? = nil, skip: [String] = []) -> [Item] { let s = Scanner(Roots(roots ?? [root])); s.run(store, skip: skip); return s.items.sorted { $0.path < $1.path } }
    func text(_ p: String) -> String? { try? String(contentsOfFile: p, encoding: .utf8) }
}
func day(_ y: Int, _ m: Int, _ d: Int) -> Date { Media.calendar.date(from: DateComponents(year: y, month: m, day: d))! }

@Suite struct Choices {
    @Test func surviveARestartWithoutClosing() {
        let y = Yard(); y.make("a.jpg"); y.make("b.mp4"); y.make("odd\tname\nwith \\ in it.jpg")
        let s = Store(dir: y.data); let i = y.scan(s); #expect(i.count == 3)
        s.set(i[0], .bin); s.set(i[1], .keep); s.set(i[2], .later)
        // Not closed: this is what a crash leaves.
        #expect(y.scan(Store(dir: y.data)).map(\.status) == [.bin, .keep, .later])
    }
    @Test func halfALineIsSkippedAndTheNextOneIsWhole() throws {
        let y = Yard(); y.make("a.jpg"); y.make("b.jpg"); var s = Store(dir: y.data); let i = y.scan(s); s.set(i[0], .bin); s.close()
        let h = FileHandle(forWritingAtPath: y.data + "/choices.log")!; h.seekToEndOfFile(); h.write(Data("123\tbin\t5".utf8)); try h.close()
        s = Store(dir: y.data); s.set(i[1], .keep); s.close()
        #expect(y.scan(Store(dir: y.data)).map(\.status) == [.bin, .keep])
    }
    @Test func undoBringsTheOldChoiceBackAndDoesNotCount() {
        let y = Yard(); y.make("a.jpg"); let s = Store(dir: y.data), i = y.scan(s)[0]
        s.set(i, .bin); #expect(s.total().binned == 1); #expect(s.waiting().n == 1)
        s.set(i, .none); #expect(s.total().swipes == 0); #expect(s.waiting().n == 0)
        #expect(y.scan(Store(dir: y.data))[0].status == .none)
    }
    @Test func aChangedFileStartsFresh() {
        let y = Yard(); y.make("a.jpg"); let s = Store(dir: y.data); s.set(y.scan(s)[0], .bin); y.make("a.jpg", "something longer")
        #expect(y.scan(s)[0].status == .none)
    }
    @Test func theBinHoldsFilesFromOtherFoldersAndSkipsMissingDisks() {
        let y = Yard(); y.make("one/a.jpg"); y.make("two/b.jpg"); let s = Store(dir: y.data); for i in y.scan(s) { s.set(i, .bin) }
        s.record("/Volumes/not here at all/c.jpg", size: 5, written: Date(), .bin)
        let e = s.elsewhere(Roots([y.root + "/one"]), skip: []); #expect(e.items.map(\.name) == ["b.jpg"]); #expect(e.away == 1)
    }
}

@Suite struct Scanning {
    @Test func skipsPackagesHiddenFilesLinksAndLeftOutFolders() throws {
        let y = Yard(); y.make("good.jpg"); y.make("sub/good.png"); y.make("notes.txt")
        y.make("My Photos.photoslibrary/originals/1/a.heic"); y.make("Renamed library/database/Photos.sqlite"); y.make("Renamed library/originals/b.jpg"); y.make("Film.fcpbundle/c.mov"); y.make("Some.app/Contents/d.png")
        y.make(".hidden.jpg"); y.make(".hidden/e.jpg"); y.make("_Swiped to delete/f.jpg"); y.make("Left out/g.jpg"); y.make("whole/h.jpg"); y.make("~$report.docx")
        let flagged = y.make("flagged.jpg"); #expect(chflags(flagged, UInt32(UF_HIDDEN)) == 0)
        try FileManager.default.createSymbolicLink(atPath: y.root + "/link.jpg", withDestinationPath: y.root + "/good.jpg")
        try FileManager.default.createSymbolicLink(atPath: y.root + "/link folder", withDestinationPath: y.root + "/sub")
        #expect(y.scan(Store(dir: y.data), skip: ["Left out", y.root + "/whole"]).map(\.name) == ["good.jpg", "good.png"])
    }
    @Test func refusesAPackageOrAnythingInIt() {
        let y = Yard(); y.make("My Photos.photoslibrary/originals/1/a.heic"); y.make("fine/a.jpg")
        #expect(Roots.refuse(y.root + "/My Photos.photoslibrary") != nil); #expect(Roots.refuse(y.root + "/My Photos.photoslibrary/originals/1") != nil); #expect(Roots.refuse(y.root + "/fine") == nil)
    }
    @Test func aFileInAPackageIsNeverTrashedOrMoved() {
        let y = Yard(); let p = y.make("X.photoslibrary/originals/a.jpg"), f = Disk.facts(p)!; let i = Item(path: p, size: f.size, written: f.written); var to: String?
        #expect(Files.trash(i) == .inPackage); #expect(Files.move(i, to: y.root, made: &to) == .inPackage); #expect(Disk.exists(p))
        let q = y.make("b.jpg"), g = Disk.facts(q)!; #expect(Files.move(Item(path: q, size: g.size, written: g.written), to: y.root + "/X.photoslibrary", made: &to) == .inPackage)
    }
    @Test func nestedAndRepeatedFoldersCountEachFileOnce() throws {
        let y = Yard(); y.make("in/a.jpg"); y.make("in/deep/b.jpg"); y.make("c.jpg"); let s = Store(dir: y.data)
        try FileManager.default.createSymbolicLink(atPath: y.data + "/way in", withDestinationPath: y.root + "/in")
        for roots in [[y.root, y.root + "/in"], [y.root + "/in", y.root], [y.root, y.root + "/", y.data + "/way in", y.root + "/in/deep"]] { #expect(y.scan(s, roots).map(\.name) == ["c.jpg", "a.jpg", "b.jpg"]) }
        #expect(Roots([y.root + "/in", y.data + "/way in", y.root + "/in/"]).chosen.count == 1)
        #expect(y.scan(s, ["/System/Volumes/Data" + y.root, y.root]).count == 3)      // the same folder by the Mac's second way to it
    }
    @Test func aFolderInsideAnotherIsDropped() {
        let y = Yard(); y.make("in/a.jpg"); y.make("in x/b.jpg"); var r = Roots([y.root + "/in"]), did: [Bool] = []
        for f in ["/in", "/in x", "", "/in"] { did.append(r.add(y.root + f)) }; #expect(did == [false, true, true, false]); #expect(r.chosen == [y.root])
        did.append(r.add("/Volumes/not here at all")); #expect(did.last == true); #expect(r.chosen.count == 2 && r.unavailable.count == 1)
    }
    @Test func aMissingFolderStaysInTheList() {
        let y = Yard(); y.make("a.jpg"); let r = Roots([y.root, "/Volumes/not here at all/Photos"])
        #expect(r.unavailable == ["/Volumes/not here at all/Photos"]); #expect(r.outer == [y.root]); let s = Store(dir: y.data); let sc = Scanner(r); sc.run(s, skip: []); #expect(sc.items.count == 1)
    }
    @Test func shortNames() {
        let y = Yard(); y.make("in/a.jpg"); y.make("other/b.jpg")
        #expect(Roots([y.root]).short(y.root + "/in") == "in"); #expect(Roots([y.root]).short(y.root) == "files"); #expect(Roots([y.root + "/in", y.root + "/other"]).short(y.root + "/in/x") == "in/x")
    }
}

@Suite(.serialized) struct Moving {
    @Test func trashesWhatWasSwipedAndNothingElse() {
        let y = Yard(); y.make("declutr dummy.jpg", "dummy " + UUID().uuidString); y.make("changed.jpg"); y.make("gone.jpg"); let s = Store(dir: y.data), i = y.scan(s)
        y.make("changed.jpg", "changed since"); unlink(y.root + "/gone.jpg")
        var made: URL?; let real = Files.toTrash; Files.toTrash = { made = try real($0); return made }; defer { Files.toTrash = real }
        #expect(Files.trash(i[1]) == .trashed); #expect(!Disk.exists(i[1].path)); #expect(made.map { Disk.exists($0.path) } == true)      // really in the Mac's Trash
        #expect(Files.trash(i[0]) == .changed); #expect(Disk.exists(i[0].path)); #expect(Files.trash(i[2]) == .missing)
    }
    @Test func sameSizeButNewerIsAlsoChanged() {
        let y = Yard(); y.make("a.jpg", "12345", at: Date(timeIntervalSinceNow: -500)); let i = y.scan(Store(dir: y.data))[0]; y.make("a.jpg", "54321"); #expect(Files.trash(i) == .changed)
    }
    @Test func withoutATrashTheFileStays() {
        let y = Yard(); y.make("a.jpg"); let i = y.scan(Store(dir: y.data))[0]; let real = Files.toTrash; defer { Files.toTrash = real }
        Files.toTrash = { _ in throw NSError(domain: NSCocoaErrorDomain, code: NSFeatureUnsupportedError) }
        #expect(Files.trash(i) == .noTrash); #expect(y.text(i.path) == "dummy")
        #expect(Files.moveToPile(i, root: y.root) == .moved); #expect(y.text(y.root + "/_Swiped to delete/a.jpg") == "dummy")
    }
    @Test func aLockedFileStaysAndSaysWhy() {
        let y = Yard(); let p = y.make("a.jpg"); let i = y.scan(Store(dir: y.data))[0]; chflags(p, UInt32(UF_IMMUTABLE)); defer { chflags(p, 0) }; let f = Files.trash(i)
        if f == .trashed { Issue.record("a locked file went to the Trash") } else { #expect(f == .failed); #expect(Disk.exists(p)) }
    }
    @Test func neverOverwrites() {
        let y = Yard(); y.make("from/a.jpg", "new"); y.make("to/a.jpg", "old"); y.make("to/a (2).jpg", "older"); let i = y.scan(Store(dir: y.data), [y.root + "/from"])[0]; var to: String?
        #expect(Files.move(i, to: y.root + "/to", made: &to) == .moved); #expect(to == y.root + "/to/a (3).jpg")
        #expect(y.text(y.root + "/to/a.jpg") == "old"); #expect(y.text(y.root + "/to/a (2).jpg") == "older"); #expect(y.text(to!) == "new")
        #expect(Files.rename(to!, y.root + "/to/a.jpg") == EEXIST)
        y.make("from/a.jpg", "a new one took its place"); #expect(Files.moveBack(to!, to: i.path, size: i.size, written: i.written) == .no); #expect(y.text(i.path) == "a new one took its place")
        unlink(i.path); #expect(Files.moveBack(to!, to: i.path, size: i.size, written: i.written) == .back); #expect(y.text(i.path) == "new")
    }
    @Test func theMoveKeyAndUndo() async {
        let y = Yard(); y.make("a.jpg"); y.make("to/x.txt"); let s = Store(dir: y.data), i = y.scan(s)[0], m = Mover(s)
        let t = m.send(i, to: y.root + "/to") { _ in Issue.record("it should have moved") }; #expect(i.status == .gone)
        let r = await withCheckedContinuation { c in DispatchQueue.main.async { m.back(t) { c.resume(returning: $0) } } }
        #expect(r == .back); #expect(i.status == .none); #expect(y.text(i.path) == "dummy"); #expect(s.total().filed == 0)
    }
    /// A real second disk: a small disk image, which is taken away again.
    @Test func toAnotherDiskAndBack() throws {
        func run(_ a: String...) -> Int32 { let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/bin/hdiutil"); p.arguments = a; p.standardOutput = nil; p.standardError = nil; try? p.run(); p.waitUntilExit(); return p.terminationStatus }
        for fs in ["APFS", "ExFAT"] {
            let y = Yard(); y.make("a.jpg", "over to the other disk", at: day(2020, 5, 6)); y.make("b.jpg", "two"); let disk = y.data + "/disk", image = y.data + "/\(fs).dmg"
            try #require(run("create", "-size", "20m", "-fs", fs, "-volname", "dummy", image) == 0); try #require(run("attach", image, "-mountpoint", disk, "-nobrowse") == 0); defer { _ = run("detach", disk, "-force") }
            let i = y.scan(Store(dir: y.data)), real = Files.toTrash; var trashed: [String] = []; Files.toTrash = { trashed.append($0.path); try FileManager.default.removeItem(at: $0); return nil }; defer { Files.toTrash = real }; var to: String?
            #expect(Files.move(i[0], to: disk, made: &to) == .moved); #expect(y.text(disk + "/a.jpg") == "over to the other disk"); #expect(trashed == [i[0].path])      // the old one goes to the Trash, not away
            #expect(Store.same(Disk.facts(disk + "/a.jpg")!.written, day(2020, 5, 6)))
            try Data("in the way".utf8).write(to: URL(fileURLWithPath: disk + "/b.jpg")); #expect(Files.move(i[1], to: disk, made: &to) == .moved); #expect(y.text(disk + "/b.jpg") == "in the way"); #expect(y.text(disk + "/b (2).jpg") == "two")
            // On the disk itself too, where ExFAT can't promise not to overwrite.
            #expect(Files.rename(disk + "/a.jpg", disk + "/b.jpg") == EEXIST); #expect(Files.rename(disk + "/a.jpg", disk + "/c.jpg") == 0); #expect(y.text(disk + "/c.jpg") == "over to the other disk")
            #expect(Files.moveBack(disk + "/c.jpg", to: i[0].path, size: i[0].size, written: i[0].written) == .back); #expect(y.text(i[0].path) == "over to the other disk")
            #expect(try FileManager.default.contentsOfDirectory(atPath: disk).filter { $0.hasSuffix("declutr-part") }.isEmpty)
        }
    }
}

@Suite struct Names {
    @Test(arguments: [("IMG_20230412_1.jpg", 2023, 4, 12), ("2024-05-06 lunch.png", 2024, 5, 6), ("image_01_24122025.jpg", 2025, 12, 24), ("PXL_20210309_101112345.jpg", 2021, 3, 9), ("31.01.2019.mov", 2019, 1, 31), ("scan 03.04.2020.pdf", 2020, 4, 3)])
    func datesInNames(_ name: String, _ y: Int, _ m: Int, _ d: Int) { #expect(Media.date(inName: name, orWritten: day(2020, 4, 4)) == day(y, m, d)) }
    @Test(arguments: ["DSC_0001.jpg", "12345678901234.jpg", "20231399.jpg", "18501212.jpg"])
    func noDate(_ name: String) { #expect(Media.date(inName: name, orWritten: day(2001, 2, 3)) == day(2001, 2, 3)) }
    @Test func kinds() {
        #expect(Media.kind(of: "a.HEIC") == .photo); #expect(Media.kind(of: "a.Mov") == .video); #expect(Media.kind(of: "a.DOCX") == .document); #expect(Media.kind(of: "a.txt") == nil)
        #expect(Media.isScreenshot("/x/Screenshot 2024.png")); #expect(Media.isScreenshot("/x/Screenshots/a.png")); #expect(!Media.isScreenshot("/x/a.png")); #expect(Media.badge("a.pptx") == "PPT")
    }
    @Test func sizes() { #expect(Say.bytes(999) == "999 B"); #expect(Say.bytes(1_000_000) == "1.0 MB" || Say.bytes(1_000_000) == "1,0 MB"); #expect(Say.bytes(52_400_000_000) == "52 GB"); #expect(Say.time(3725) == "1:02:05") }
}

@Suite struct Keys {
    @Test func neverShareAKeyAndAreRemembered() {
        let y = Yard(); let s = Settings(dir: y.data); s.setKey(.bin, "Right"); #expect(s.keys[.keep] == "Left"); #expect(s.mirrored); #expect(!s.setKey(.bin, "Escape")); s.folders = ["/a", "/b\\c"]; s.volume = 30; s.save()
        let t = Settings(dir: y.data); #expect(t.keys == s.keys); #expect(t.folders == ["/a", "/b\\c"]); #expect(t.volume == 30)
    }
}
