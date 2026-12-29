import CoreGraphics
import Dummies
import Foundation
import Testing
@testable import DeclutrCore

@Suite struct ExactCopies {
    let y = Yard()
    func find(_ items: [Item], _ s: Store) -> [[Item]] { let c = Copies(); c.run(items, s); return c.groups }
    @Test func onlyTheSameByteForByte() {
        let big = String(repeating: "x", count: 300_000); y.make("a.jpg", big + "1" + big); y.make("sub/b.jpg", big + "1" + big); y.make("near.jpg", big + "2" + big); y.make("one.pdf", "paper"); y.make("two.pdf", "paper"); y.make("empty.jpg", ""); y.make("empty2.jpg", "")
        let s = Store(dir: y.data), g = find(y.scan(s), s); #expect(g.count == 2); #expect(g.map { $0.map(\.name).sorted() } == [["a.jpg", "b.jpg"], ["one.pdf", "two.pdf"]])
        #expect(find(y.scan(Store(dir: y.data)), Store(dir: y.data)).count == 2)      // and again from what was remembered
    }
    @Test func oneAlwaysStaysAndIsLookedUpOnTheDisk() throws {
        for n in ["a", "b", "c"] { y.make(n + ".jpg", "same") }; let s = Store(dir: y.data), i = y.scan(s), g = find(i, s)[0]
        #expect(Copies.sure(g).count == 2); s.set(g[0], .bin); #expect(Copies.sure(g) == [g[2]])      // the first is in the Bin, so another one stays
        s.set(g[0], .none); try Data("changed!".utf8).write(to: g[0].url); #expect(Copies.sure(g).isEmpty)      // the one that would stay is different now
        try FileManager.default.removeItem(at: g[0].url); #expect(Copies.sure(g).isEmpty); g[0].missing = true; #expect(Copies.sure(g) == [g[2]])
    }
    @Test func keptOnesAreNeverExtra() { for n in ["a", "b", "c"] { y.make(n + ".jpg", "same") }; let s = Store(dir: y.data), i = y.scan(s); s.set(i[1], .keep); s.set(i[2], .keep); let g = Copies.now(find(i, s))[0]; #expect(g[0] == i[1]); #expect(Copies.extras(g) == [i[0]]) }
    @Test func aFileIsNeverACopyOfItself() throws {
        let a = y.make("in/a.jpg", "same"); #expect(link(a, y.root + "/in/linked.jpg") == 0); let s = Store(dir: y.data)
        #expect(find(y.scan(s), s).isEmpty)
        // The same folder twice, a folder inside it, and one reached through a link.
        try FileManager.default.createSymbolicLink(atPath: y.root + "/way in", withDestinationPath: y.root + "/in"); let i = y.scan(s, [y.root, y.root + "/in", y.root + "/way in", y.root + "/./in"]); #expect(i.count == 2); #expect(find(i, s).isEmpty)
        #expect(find(i + i.map { Item(path: $0.path, size: $0.size, written: $0.written) }, s).isEmpty)
    }
    @Test func acrossSeveralFolders() { y.make("one/a.jpg", "same"); y.make("two/b.jpg", "same"); let s = Store(dir: y.data); #expect(find(y.scan(s, [y.root + "/one", y.root + "/two"]), s).count == 1) }
}

@Suite struct LikeAndUnlike {
    let y = Yard()
    @Test func shotsOfOneMomentAreGroupedWithTheBestFirst() throws {
        let b = Dummy.scene(5, 1300, 900); for (n, x) in [40, 48, 36].enumerated() { Dummy.write(b.cropping(to: CGRect(x: x, y: 30, width: 1200, height: 800))!, y.root + "/burst \(n).jpg", quality: 0.8) }
        Dummy.write(Dummy.scene(6, 1200, 800), y.root + "/other.jpg"); Dummy.write(b, y.root + "/bigger.png"); Dummy.write(b, y.root + "/Screenshot 1.png"); y.make("broken.jpg"); try Dummy.papers(y.root + "/papers")
        let s = Store(dir: y.data), i = y.scan(s), c = Similar(); c.run(i, s); #expect(c.groups.count == 1); #expect(Set(c.groups[0].map(\.name)) == ["burst 0.jpg", "burst 1.jpg", "burst 2.jpg", "bigger.png"]); #expect(c.groups[0][0].name == "bigger.png"); #expect(s.look(i.first { $0.name == "broken.jpg" }!) == Looks.version)
        let again = Similar(); again.run(i, s); #expect(again.groups == c.groups)
    }
    @Test func looksAreRememberedExactly() { let l = Looks.of(Dummy.scene(3), 1600, 1100)!; #expect(Looks(l.text) == l); #expect(Looks("nonsense") == nil) }

    @Test(arguments: [1, 5]) func onlyPhotosThatWentWrongAreNamed(_ n: Int) {
        let s = Dummy.scene(n, 2400, 1600); func f(_ i: CGImage) -> Flaw? { Looks.of(Photo.small({ let p = y.root + "/" + UUID().uuidString + ".jpg"; Dummy.write(i, p, quality: 0.85); return p }(), Looks.side)!, i.width, i.height)!.flaw }
        #expect(f(s) == nil); #expect(f(Dummy.grain(s, 12)) == nil); #expect(f(Dummy.blur(s, 1)) == nil); #expect(f(Dummy.portrait(n)) == nil); #expect(f(Dummy.night(n)) == nil); #expect(f(Dummy.light(s, 0.3)) == nil)
        #expect(f(Dummy.blur(s, 3)) == .blurry); #expect(f(Dummy.blur(s, 8)) == .blurry); #expect(f(Dummy.shake(s, 12)) == .blurry); #expect(f(Dummy.light(s, 0.08)) == .dark); #expect(f(Dummy.grain(Dummy.light(s, 0.05), 6)) == .dark)
        #expect(f(Dummy.draw(1600, 1000) { c in c.setFillColor(gray: 0.7, alpha: 1); c.fill(CGRect(x: 0, y: 0, width: 1600, height: 1000)) }) == nil)      // a wall
        #expect(f(Dummy.draw(1600, 1000) { c in for k in 0..<25 { c.setFillColor(gray: k % 2 == 0 ? 0.2 : 0.8, alpha: 1); c.fill(CGRect(x: 0, y: k * 40, width: 1600, height: 40)) } }) == nil)      // blinds
    }
    @Test func screenshotsAndMovingPicturesAreLeftOut() {
        let b = Dummy.blur(Dummy.scene(1, 1600, 1100), 8); Dummy.write(b, y.root + "/Screenshot 2.png"); Dummy.write(b, y.root + "/bad.jpg"); Dummy.gif(y.root + "/a.gif"); let s = Store(dir: y.data), c = Similar(); c.run(y.scan(s), s); #expect(c.bad.map(\.0.name) == ["bad.jpg"]); #expect(c.bad.map(\.1) == [.blurry])
    }
}

@Suite struct Statistics {
    func e(_ d: Date, _ s: Status, _ size: Int64 = 1000, _ p: String = "/x/a.jpg") -> Event { Event(when: d, written: d, status: s, size: size, path: p) }
    @Test func addUp() {
        let t = day(2026, 5, 20), l = [e(day(2026, 5, 20), .bin), e(day(2026, 5, 19), .keep, 5, "/x/b.mp4"), e(day(2026, 5, 18), .later, 5, "/x/c.pdf"), e(day(2026, 5, 18), .gone, 9000), e(day(2026, 5, 1), .bin, 7, "/x/Screenshot 1.png"), e(day(2024, 1, 1), .shrunk, 50, "/y/v.mp4")]
        let w = Sums(l, .week, today: t); #expect(w.slots.count == 7); #expect(w.all.swipes == 3); #expect(w.all.clearedBytes == 9000); #expect(w.kinds.map(\.swipes) == [1, 0, 1, 1]); #expect(w.longestRun == 3); #expect(w.folders.map(\.0) == ["/x"])
        #expect(Sums(l, .month, today: t).all.swipes == 4); let a = Sums(l, .all, today: t); #expect(a.slots.count == 29); #expect(a.slots[0].t.shrunk == 1); #expect(Sums([], .all, today: t).slots.count == 14); #expect(Sums(l, .year, today: t).slots.count == 12)
        #expect(Sums.csv(l).split(whereSeparator: \.isNewline).count == 6); #expect(!Sums.csv(l).contains("/x")); #expect(Sums.step(7, bytes: false) == 2); #expect(Sums.step(7_300_000, bytes: true) == 2_000_000)
    }
}
