import AVFoundation
import Dummies
import Foundation
import Testing
@testable import DeclutrCore

/// What a video is like, to compare it before and after.
struct Shape: Equatable {
    var long = 0.0, w = 0, h = 0, turned = false, sounds = 0, codec = ""
    init(_ path: String) async throws {
        let a = AVURLAsset(url: URL(fileURLWithPath: path)), v = try await a.loadTracks(withMediaType: .video)[0], (s, t, f) = try await v.load(.naturalSize, .preferredTransform, .formatDescriptions)
        long = (try await a.load(.duration).seconds * 10).rounded() / 10; w = Int(s.width); h = Int(s.height); turned = abs(t.b) > 0.5; sounds = try await a.loadTracks(withMediaType: .audio).count; codec = f[0].mediaSubType.description
    }
}
func unfinished(_ y: Yard) -> [String] { (try? FileManager.default.contentsOfDirectory(atPath: y.root))?.filter { $0.contains("declutr-part") } ?? ["?"] }
let old = day(2020, 2, 3)

@Suite struct Trimming {
    let y = Yard()
    func film(_ n: String, _ seconds: Double = 6, codec: AVVideoCodecType = .h264, turned: Bool = false, sound: Bool = true, keys: Int = 30, about: Bool = false) async throws -> (Store, Item) {
        let p = y.root + "/" + n; try await Dummy.video(p, w: 640, h: 360, seconds: seconds, codec: codec, rate: 1_500_000, sound: sound, turned: turned, keys: keys, about: about); try FileManager.default.setAttributes([.modificationDate: old, .creationDate: old], ofItemAtPath: p)
        let s = Store(dir: y.data); return (s, y.scan(s).first { $0.name == n }!)
    }
    func cut(_ s: Store, _ i: Item, _ a: Double, _ b: Double, replace: Bool = false) async -> (Made?, String?) { await Trimmer.save(s, i, from: a, to: b, of: 6, replace: replace, part: { _ in }, stop: { false }) }

    @Test(arguments: ["a.mp4", "turned.mov", "hevc.mov", "quiet.m4v"]) func keepsThePartAndTheOriginal(_ n: String) async throws {
        let (s, i) = try await film(n, codec: n == "hevc.mov" ? .hevc : .h264, turned: n == "turned.mov", sound: n != "quiet.m4v", about: true), before = Files.digest(i.path); FilmIndex.setDate(i.path, 3_700_000_000); try FileManager.default.setAttributes([.modificationDate: old], ofItemAtPath: i.path)
        let was = try await Shape(i.path), (made, why) = await cut(s, i, 2.4, 5); let m = try #require(made, "\(why ?? "")"); var want = was; want.long = ((5 - (try await Trimmer.starts(i.path)).last { $0 <= 2.4 }!) * 10).rounded() / 10      // the start goes back to the full picture before it
        #expect(try await Shape(m.item.path) == want); #expect(m.item.name == (n as NSString).deletingPathExtension + " (trimmed)." + (n as NSString).pathExtension); #expect(!m.replaced); #expect(Store.same(m.item.written, old)); #expect(FilmIndex(m.item.path)?.created == 3_700_000_000); #expect(before != nil && Disk.exists(i.path)); #expect(unfinished(y).isEmpty)
        if n.hasSuffix("mov") { #expect(try await AVURLAsset(url: m.item.url).load(.metadata).contains { $0.identifier == .quickTimeMetadataCreationDate }) }
        let (again, no) = await cut(s, m.item, 1, 2.5); #expect(again != nil, "a clip of a clip: \(no ?? "")"); let (third, _) = await cut(s, i, 2, 5); #expect(third?.item.name == (n as NSString).deletingPathExtension + " (trimmed) 2." + (n as NSString).pathExtension)
    }
    @Test func replacingKeepsNameAndChoice() async throws {
        let (s, i) = try await film("Declutr test film.mp4"); s.set(i, .later); let (made, why) = await cut(s, i, 1, 3, replace: true); let m = try #require(made, "\(why ?? "")")
        #expect(m.replaced && m.item.path == i.path && i.status == .gone && m.item.status == .later); #expect(m.item.size < i.size); #expect(y.scan(Store(dir: y.data)).map(\.status) == [.later]); #expect(s.total().shrunk == 1); #expect(s.total().clearedBytes == i.size - m.item.size)
    }
    @Test func changedOrStoppedLeavesEverything() async throws {
        let (s, i) = try await film("a.mp4"); let (a, b) = await Trimmer.save(s, i, from: 1, to: 3, of: 6, replace: true, part: { _ in }, stop: { true }); #expect(a == nil && b == nil && Disk.exists(i.path)); #expect(unfinished(y).isEmpty)
        try FileManager.default.setAttributes([.modificationDate: Date()], ofItemAtPath: i.path); let (c, why) = await cut(s, i, 1, 3, replace: true); #expect(c == nil && why == "It changed since the folder was opened"); #expect(y.scan(s).count == 1)
    }
    @Test func damagedOnesSayWhy() async { let p = y.make("bad.mp4", "no video"); await #expect(throws: (any Error).self) { try await Trimmer.starts(p) } }
}

@Suite struct Shrinking {
    let y = Yard()
    func film(_ n: String, _ s: Store, w: Int = 1280, h: Int = 720, codec: AVVideoCodecType = .h264, sounds: Int = 1, turned: Bool = false, noise: Bool = true, hdr: Bool = false) async throws -> Item {
        let p = y.root + "/" + n; try await Dummy.video(p, w: w, h: h, seconds: 3, codec: codec, rate: 60_000_000, sound: sounds > 0, sounds: max(1, sounds), turned: turned, noise: noise, hdr: hdr); FilmIndex.setDate(p, 3_600_000_000); try FileManager.default.setAttributes([.modificationDate: old, .creationDate: old], ofItemAtPath: p); return y.scan(s).first { $0.name == n }!
    }
    func go(_ s: Store, _ c: Clip, stop: @escaping @Sendable () -> Bool = { false }) async -> (Made?, String?) { await Shrinker(s, full: false).work(c, false, stop) }

    @Test(arguments: [0, 1, 2]) func smallerWithNothingLost(_ n: Int) async throws {
        let s = Store(dir: y.data), i = try await film("Declutr test \(n).mov", s, w: n == 2 ? 2560 : 1280, h: n == 2 ? 1440 : 720, codec: n == 1 ? .hevc : .h264, sounds: n == 1 ? 0 : 1, turned: n == 1), was = try await Shape(i.path); s.set(i, .keep)
        let c = try #require(try await Shrinker.probe(i)); #expect(c.turned == (n == 1)); let (made, why) = await go(s, c); let m = try #require(made, "\(why ?? "")"), now = try await Shape(m.item.path)
        #expect(now.long == was.long && now.sounds == was.sounds && now.turned == was.turned); #expect(now.w == (n == 2 ? 1920 : 1280) && now.h == (n == 2 ? 1080 : 720)); #expect(m.item.size < i.size * 7 / 10); #expect(abs(m.item.size - c.after(false)) < c.after(false) / 2, "guess \(c.after(false)), real \(m.item.size)")
        #expect(m.item.name == "Declutr test \(n) (small).mp4"); #expect(!Disk.exists(i.path) && i.status == .gone && m.item.status == .keep); #expect(Store.same(m.item.written, old)); #expect(FilmIndex(m.item.path)?.created == 3_600_000_000); #expect(unfinished(y).isEmpty); #expect(y.scan(Store(dir: y.data)).map(\.status) == [.keep])
    }
    @Test func whatWouldLoseSomethingIsLeftAlone() async throws {
        let s = Store(dir: y.data); #expect(try await Shrinker.probe(film("hdr.mov", s, w: 320, h: 180, codec: .hevc, sounds: 0, noise: false, hdr: true)) == nil); #expect(try await Shrinker.probe(film("two.mov", s, sounds: 2, noise: false)) == nil)
        let i = try await film("round.mov", s, noise: false), f = FileHandle(forWritingAtPath: i.path)!; f.seekToEndOfFile(); f.write(Data([0, 0, 0, 24] + Array("uuid".utf8) + Array("GSpherical123456".utf8))); try f.close(); #expect(try await Shrinker.probe(Item(path: i.path, size: i.size + 24, written: i.written)) == nil)
    }
    @Test func stoppedChangedOrBinnedStays() async throws {
        let s = Store(dir: y.data), i = try await film("a.mov", s), c = try #require(try await Shrinker.probe(i)), n = Shared(0); let (a, b) = await go(s, c, stop: { n.with { $0 += 1; return $0 > 20 } }); #expect(a == nil && b == nil)
        i.status = .bin; let (d, e) = await go(s, c); #expect(d == nil && e == "You binned it in the meantime"); i.status = .none; try FileManager.default.setAttributes([.modificationDate: Date()], ofItemAtPath: i.path); let (g, h) = await go(s, c); #expect(g == nil && h == "It changed since the folder was opened"); #expect(Disk.exists(i.path)); #expect(try FileManager.default.contentsOfDirectory(atPath: y.root) == ["a.mov"])
    }
    @Test func aWrongCopyIsNoticed() async throws {
        let s = Store(dir: y.data), i = try await film("a.mov", s), c = try #require(try await Shrinker.probe(i)), p = y.data + "/x.mp4"; let n = try await Shrinker.convert(c, false, p) { false }; #expect(try await Shrinker.good(c, false, p, n) { false }); #expect(try await !Shrinker.good(c, false, p, n + 1) { false })
        try await Dummy.video(p, seconds: 3); #expect(try await !Shrinker.good(c, false, p, 90) { false }, "other pictures"); try await Dummy.video(p, seconds: 2, noise: true); #expect(try await !Shrinker.good(c, false, p, 60) { false }, "too short"); let d = try Data(contentsOf: URL(fileURLWithPath: p)); try d.prefix(d.count / 2).write(to: URL(fileURLWithPath: p)); let ok = (try? await Shrinker.good(c, false, p, 60) { false }) ?? false; #expect(!ok, "cut off")
    }
}
