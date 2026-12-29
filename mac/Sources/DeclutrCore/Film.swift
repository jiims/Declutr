import AVFoundation
import Foundation

/// What only the index of an MP4 or MOV file says: when it was filmed, and marks of things that must not get lost.
public struct FilmIndex: Sendable {
    private var spots: [(at: Int64, wide: Bool)] = []
    /// Seconds since 1904, as these files count. 0 if it isn't there.
    public private(set) var created: UInt64 = 0
    /// Views all around, 3D and Dolby Vision are written down with these words.
    public private(set) var special = false

    public init?(_ path: String) {
        let fd = open(path, O_RDONLY | O_NOFOLLOW); if fd < 0 { return nil }; defer { close(fd) }; let end = lseek(fd, 0, SEEK_END); var at: Int64 = 0, found = false
        while at + 8 <= end {
            guard let h = Self.read(fd, at, Int(min(16, end - at))) else { return nil }; var size = Int64(Self.num(h, 0, 4)), head = 8; let kind = Self.word(h, 4)
            if size == 1 { if h.count < 16 { return nil }; size = Int64(bitPattern: Self.num(h, 8, 8)); head = 16 } else if size == 0 { size = end - at }
            if size < head || size > end - at { return nil }
            if kind == "moov" { if size > 400 << 20 { return nil }; guard let b = Self.read(fd, at, Int(size)) else { return nil }; found = true; walk(b, head, b.count, at, 0); special = special || ["GSpherical", "sv3d", "st3d", "vexu", "dvcC", "dvvC", "dvh1"].contains { Data(b).range(of: Data($0.utf8)) != nil } }
            if kind == "uuid", size < 1 << 20, let b = Self.read(fd, at, Int(size)), Data(b).range(of: Data("GSpherical".utf8)) != nil { special = true }
            at += size
        }
        if !found { return nil }
    }
    private static func read(_ fd: Int32, _ at: Int64, _ n: Int) -> [UInt8]? { var b = [UInt8](repeating: 0, count: n), got = 0; while got < n { let k = b.withUnsafeMutableBytes { pread(fd, $0.baseAddress! + got, n - got, at + Int64(got)) }; if k <= 0 { return nil }; got += k }; return b }
    private static func num(_ b: [UInt8], _ at: Int, _ n: Int) -> UInt64 { var v: UInt64 = 0; for k in 0..<n { v = v << 8 | UInt64(b[at + k]) }; return v }
    private static func word(_ b: [UInt8], _ at: Int) -> String { String(decoding: b[at..<at + 4], as: UTF8.self) }
    private mutating func walk(_ b: [UInt8], _ from: Int, _ to: Int, _ file: Int64, _ deep: Int) {
        var at = from
        while at + 8 <= to {
            var size = Int(Self.num(b, at, 4)), head = 8; let kind = Self.word(b, at + 4); if size == 1, at + 16 <= to { let s = Self.num(b, at + 8, 8); if s > UInt64(to) { return }; size = Int(s); head = 16 } else if size == 0 { size = to - at }
            if size < head || size > to - at { return }; let body = at + head
            if ["moov", "trak", "mdia"].contains(kind), deep < 6 { walk(b, body, at + size, file, deep + 1) }
            else if ["mvhd", "tkhd", "mdhd"].contains(kind), size >= head + 20 { let wide = b[body] == 1; spots.append((file + Int64(body), wide)); if kind == "mvhd" { created = Self.num(b, body + 4, wide ? 8 : 4) } }
            at += size
        }
    }
    /// Gives a new file, one that this app just made, the filming date of the old one.
    static func setDate(_ path: String, _ created: UInt64) {
        guard created != 0, let m = FilmIndex(path) else { return }; let fd = open(path, O_WRONLY | O_NOFOLLOW); if fd < 0 { return }; defer { close(fd) }
        for s in m.spots where s.wide || created <= UInt64(UInt32.max) { let n = s.wide ? 8 : 4, one = (0..<n).map { UInt8(truncatingIfNeeded: created >> UInt64(8 * (n - 1 - $0))) }; _ = (one + one).withUnsafeBytes { pwrite(fd, $0.baseAddress, $0.count, s.at + 4) } }
    }
}

/// A new file that was made from an old one.
public struct Made: Sendable { public let item: Item, replaced: Bool }

enum Clips {
    struct Wrong: Error { let why: String; init(_ w: String) { why = w } }

    static func room(_ dir: String) -> Int64 { let v = try? URL(fileURLWithPath: dir).resourceValues(forKeys: [.volumeAvailableCapacityKey, .volumeAvailableCapacityForImportantUsageKey]); return max(Int64(v?.volumeAvailableCapacity ?? 0), v?.volumeAvailableCapacityForImportantUsage ?? 0) }

    /// Everything that can be known before the work rather than after it.
    static func before(_ i: Item, needs: Int64, trash: Bool) throws {
        if let no = Files.check(i) { throw Wrong(no == .changed ? "It changed since the folder was opened" : no.why!) }
        if Packages.around(i.folder) != nil { throw Wrong(Fate.inPackage.why!) }
        if trash, !Files.hasTrash(i.path) { throw Wrong("This disk has no Trash to keep the original in") }
        if access(i.folder, W_OK) != 0 { throw Wrong("This folder can't be changed") }
        if room(i.folder) < needs { throw Wrong("There isn't enough free space on this disk to make the new one") }
    }
    static func unfinished(_ i: Item, _ ext: String) -> String { i.folder + "/." + UUID().uuidString + ".declutr-part." + ext }

    /// Takes a free name in the same folder.
    static func settle(_ part: String, _ i: Item, _ add: String, _ ext: String) throws -> String {
        let base = (i.name as NSString).deletingPathExtension + add
        for n in 1..<10000 { let to = i.folder + "/" + base + (n == 1 ? "" : " \(n)") + "." + ext; if Disk.exists(to) { continue }; switch Files.rename(part, to) { case 0: Own.done(part); return to; case EEXIST: continue; default: throw Wrong("The new one couldn't be given its name") } }
        throw Wrong("The new one couldn't be given its name")
    }
    static func dates(_ from: String, _ to: String) throws -> Date {
        let a = try FileManager.default.attributesOfItem(atPath: from); var d: [FileAttributeKey: Any] = [:]; d[.creationDate] = a[.creationDate]; d[.modificationDate] = a[.modificationDate]; try FileManager.default.setAttributes(d, ofItemAtPath: to)
        guard let f = Disk.facts(to) else { throw Wrong("The new one couldn't be given its date") }; return f.written
    }

    /// The original to the Trash. If it can't go there, the new file, which was made a moment ago, goes instead.
    static func swap(_ i: Item, for new: String) throws {
        let f = Files.trash(i); if f != .trashed { Own.start(new); Own.remove(new); throw Wrong((f.why ?? "The original couldn't go to the Trash") + ". The original is untouched") }
    }
    /// Writes down what happened. The choice made about the old file, also one made in the meantime, now counts for the new one.
    @MainActor static func note(_ store: Store, _ i: Item, _ path: String, _ size: Int64, _ written: Date, replaced: Bool) -> Made {
        let new = Item(path: path, size: size, written: written, taken: i.taken); if !replaced { return Made(item: new, replaced: false) }
        let was = i.status; if was != .none { store.record(i, .none) }; store.record(i.path, size: max(0, i.size - size), written: i.written, .shrunk); i.status = .gone; if was != .none, was != .gone { store.set(new, was) }; return Made(item: new, replaced: true)
    }

    /// A tiny grey picture of one moment, the right way up.
    static func glimpse(_ asset: AVAsset, _ at: Double) async -> [UInt8]? {
        let g = AVAssetImageGenerator(asset: asset); g.appliesPreferredTrackTransform = true; g.maximumSize = CGSize(width: 200, height: 200); g.requestedTimeToleranceBefore = .zero; g.requestedTimeToleranceAfter = .zero
        guard let i = try? await g.image(at: CMTime(seconds: at, preferredTimescale: 6000)).image else { return nil }; var b = [UInt8](repeating: 0, count: 1024)
        let ok = b.withUnsafeMutableBytes { m -> Bool in guard let c = CGContext(data: m.baseAddress, width: 32, height: 32, bitsPerComponent: 8, bytesPerRow: 32, space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.none.rawValue) else { return false }; c.interpolationQuality = .medium; c.draw(i, in: CGRect(x: 0, y: 0, width: 32, height: 32)); return true }
        return ok ? b : nil
    }
    /// Compares a few moments from the start to the end of the new video with the same moments in the old one.
    static func same(_ old: AVAsset, from: Double, _ new: AVAsset, seconds: Double) async -> Bool {
        var seen = 0
        for p in [0.02, 0.27, 0.5, 0.73, 0.96] {
            let at = seconds * p; guard let b = await glimpse(new, at) else { return false }; guard let a = await glimpse(old, from + at) else { continue }
            if zip(a, b).reduce(0, { $0 + abs(Int($1.0) - Int($1.1)) }) > 12 * a.count { return false }; seen += 1
        }
        return seen > 0
    }
    static func samples(_ asset: AVAsset, _ t: AVAssetTrack, stop: () -> Bool) throws -> Int {
        let r = try AVAssetReader(asset: asset), o = AVAssetReaderTrackOutput(track: t, outputSettings: nil); o.alwaysCopiesSampleData = false; r.add(o); guard r.startReading() else { return -1 }; var n = 0
        while let b = o.copyNextSampleBuffer() { n += CMSampleBufferGetNumSamples(b); if stop() { r.cancelReading(); return -1 } }; return r.status == .completed ? n : -1
    }
    static func words(_ e: Error) -> String { (e as? Wrong)?.why ?? "It didn't work (" + e.localizedDescription.trimmingCharacters(in: CharacterSet(charactersIn: ". \n")) + "). The original is untouched" }
}

/// Cuts a piece out of a video. Picture and sound are copied as they are, so nothing gets worse.
public enum Trimmer {
    public static func kind(_ i: Item) -> Bool { ["mp4", "mov", "m4v", "3gp"].contains(i.ext) }

    /// Where a clip can start: at a full picture. The ones between only hold what changed. Throws why it can't be trimmed.
    public static func starts(_ path: String) async throws -> [Double] {
        let a = AVURLAsset(url: URL(fileURLWithPath: path)); guard let t = try? await a.loadTracks(withMediaType: .video).first else { throw Clips.Wrong("There is no picture in it") }
        if try await a.load(.hasProtectedContent) { throw Clips.Wrong("It is copy protected") }
        let (parts, can) = try await (t.load(.segments), t.load(.canProvideSampleCursors)); guard can, let c = t.makeSampleCursorAtFirstSampleInDecodeOrder() else { throw Clips.Wrong("Your Mac can't look through its pictures") }
        let real = parts.filter { !$0.isEmpty }; if real.count > 1 { throw Clips.Wrong("It was edited before, in a way that can't be cut again here") }
        if let m = real.first?.timeMapping, abs(m.source.duration.seconds - m.target.duration.seconds) > 0.05 { throw Clips.Wrong("It was edited before, in a way that can't be cut again here") }
        // The samples count from the start of the track, which an earlier cut can have moved.
        let off = real.first.map { $0.timeMapping.target.start.seconds - $0.timeMapping.source.start.seconds } ?? 0; var o: [Double] = []
        repeat { if c.currentSampleSyncInfo.sampleIsFullSync.boolValue { o.append(max(0, c.presentationTimeStamp.seconds + off)) } } while c.stepInDecodeOrder(byCount: 1) == 1 && !Task.isCancelled
        if o.isEmpty { throw Clips.Wrong("It has no place where it can be cut") }; return Array(Set(o)).sorted()
    }
    public static func why(_ e: Error) -> String { ((e as? Clips.Wrong)?.why ?? "Your Mac can't look through its pictures") + ", so it can't be trimmed here." }
    public static func snap(_ starts: [Double], _ at: Double) -> Double { starts.last { $0 <= at + 0.1 } ?? starts.first ?? 0 }

    /// Makes the clip beside the original. When it replaces the original, that goes to the Trash first and the clip gets its name. Nothing at all if it was stopped.
    public static func save(_ store: Store, _ i: Item, from: Double, to: Double, of all: Double, replace: Bool, part: @escaping @Sendable (Double) -> Void, stop: @escaping @Sendable () -> Bool) async -> (Made?, String?) {
        let temp = Clips.unfinished(i, i.ext); defer { Own.remove(temp) }
        do {
            do { try Clips.before(i, needs: Int64(Double(i.size) * min(1, (to - from) / all * 1.3)) + 100 << 20, trash: replace) } catch { return (nil, Clips.words(error) + (replace && !Files.hasTrash(i.path) ? ". You can save a new clip instead" : "")) }
            let a = AVURLAsset(url: i.url, options: [AVURLAssetPreferPreciseDurationAndTimingKey: true]), start = snap(try await starts(i.path), from), long = to - start
            guard let s = AVAssetExportSession(asset: a, presetName: AVAssetExportPresetPassthrough) else { throw Clips.Wrong("Your Mac can't copy this kind of video") }
            let type: AVFileType = i.ext == "mov" ? .mov : i.ext == "m4v" ? .m4v : i.ext == "3gp" ? .mobile3GPP : .mp4; guard s.supportedFileTypes.contains(type) else { throw Clips.Wrong("Your Mac can't copy this kind of video") }
            Own.start(temp); s.outputURL = URL(fileURLWithPath: temp); s.outputFileType = type; s.timeRange = CMTimeRange(start: CMTime(seconds: start, preferredTimescale: 90000), end: CMTime(seconds: to, preferredTimescale: 90000))
            let ended = Shared(false); s.exportAsynchronously { ended.now = true }; while !ended.now { if stop() { s.cancelExport() }; part(Double(s.progress)); try? await Task.sleep(for: .milliseconds(40)) }
            if stop() { return (nil, nil) }; if s.status != .completed { throw s.error ?? Clips.Wrong("Your Mac couldn't make the clip") }; part(1)
            guard try await good(a, temp, start, long) else { return (nil, "The clip didn't come out right, so nothing was changed") }
            if let d = FilmIndex(i.path)?.created { FilmIndex.setDate(temp, d) }; var written = try Clips.dates(i.path, temp); guard let size = Disk.facts(temp)?.size else { throw Clips.Wrong("The clip is gone") }
            if stop() { return (nil, nil) }; if let no = Files.check(i) { throw Clips.Wrong(no.why!) }
            var clip = try Clips.settle(temp, i, " (trimmed)", (i.name as NSString).pathExtension)
            if replace { try Clips.swap(i, for: clip); if Files.rename(clip, i.path) == 0 { clip = i.path } }      // if the name was taken at that moment, the clip keeps its own
            written = Disk.facts(clip)?.written ?? written; return (await Clips.note(store, i, clip, size, written, replaced: replace), nil)
        } catch { return (nil, Clips.words(error)) }
    }

    /// Reads the clip again from the start: as long as asked, with every track, and with the same pictures.
    static func good(_ old: AVAsset, _ path: String, _ start: Double, _ long: Double) async throws -> Bool {
        let new = AVURLAsset(url: URL(fileURLWithPath: path)); guard try await new.load(.isPlayable), abs(try await new.load(.duration).seconds - long) < 0.5 else { return false }; let part = CMTimeRange(start: CMTime(seconds: start + 0.1, preferredTimescale: 600), duration: CMTime(seconds: max(0.1, long - 0.2), preferredTimescale: 600))
        for k in [AVMediaType.video, .audio] { var n = 0; for t in try await old.loadTracks(withMediaType: k) where try await !t.load(.timeRange).intersection(part).isEmpty { n += 1 }; let l = try await new.loadTracks(withMediaType: k); if l.count != n { return false }; for t in l where try Clips.samples(new, t, stop: { false }) <= 0 { return false } }
        if let a = try await old.loadTracks(withMediaType: .video).first, let b = try await new.loadTracks(withMediaType: .video).first { let x = try await a.load(.preferredTransform), y = try await b.load(.preferredTransform); if abs(x.a - y.a) + abs(x.b - y.b) > 0.01 { return false } }
        return await Clips.same(old, from: start, new, seconds: long)
    }
}

public enum Step: Sendable { case idle, waiting, working, done, failed }
/// A video that could be smaller.
public final class Clip: @unchecked Sendable, Identifiable {
    public struct State: Sendable { public var step = Step.idle, part = 0.0, note = "", cancel = false, now: Int64 = 0 }
    public let item: Item, w: Int, h: Int, fps: Double, seconds: Double, sound: Bool, turned: Bool, created: UInt64; let state = Shared(State()); public var now: State { state.now }
    init(_ i: Item, _ w: Int, _ h: Int, _ fps: Double, _ seconds: Double, _ sound: Bool, _ turned: Bool, _ created: UInt64) { item = i; self.w = w; self.h = h; self.fps = fps; self.seconds = seconds; self.sound = sound; self.turned = turned; self.created = created }
    public var id: ObjectIdentifier { ObjectIdentifier(self) }
    /// How big the picture gets. "Full" keeps it as it is, otherwise the short side is 1080 at most.
    public func target(_ full: Bool) -> (w: Int, h: Int, rate: Int) {
        let s = full ? 1 : min(1, 1080 / Double(min(w, h))), a = Int((Double(w) * s / 2).rounded()) * 2, b = Int((Double(h) * s / 2).rounded()) * 2; return (a, b, Int(8e6 * pow(Double(a * b) / (1920 * 1080), 0.85) * pow(max(24, fps) / 30, 0.6)))
    }
    public func after(_ full: Bool) -> Int64 { Int64((Double(target(full).rate) + (sound ? 192e3 : 0)) / 8 * seconds * 1.03) }
    public func worth(_ full: Bool) -> Bool { let a = after(full); return Double(a) < Double(item.size) * 0.7 && item.size - a >= Shrinker.leastSaving }
    public func cancel() { state.with { $0.cancel = true } }
}

/// Makes big videos smaller with the converter that is part of every Mac. The original goes to the Trash only after the new one is checked.
public final class Shrinker: @unchecked Sendable {
    nonisolated(unsafe) public static var leastSaving: Int64 = 10 << 20
    struct State { var clips: [Clip] = [], looked = false, seen = 0, queue: [Clip] = [], going = false, stop = false, full = false }
    let store: Store, state = Shared(State()); public private(set) var all = 0; public var busy: (Int) -> Void = { _ in }, made: (Clip, Made) -> Void = { _, _ in }
    public init(_ store: Store, full: Bool) { self.store = store; state.with { $0.full = full } }
    public var clips: [Clip] { state.now.clips }
    public var looked: Bool { state.now.looked }
    public var seen: Int { state.now.seen }
    public var going: Bool { state.now.going }
    public var full: Bool { get { state.now.full } set { state.with { $0.full = newValue } } }
    public func stop() { state.with { $0.stop = true } }
    public func has(_ i: Item) -> Bool { clips.contains { $0.item == i && ($0.now.step == .waiting || $0.now.step == .working) } }
    public static func kind(_ i: Item) -> Bool { ["mp4", "mov", "m4v"].contains(i.ext) }

    // ----- looking for videos that are worth it -----
    @MainActor public func look(_ items: [Item]) {
        let todo = items.filter { $0.video && !$0.missing && $0.status != .gone && $0.status != .bin && $0.size > Self.leastSaving && Self.kind($0) }.sorted { $0.size > $1.size }; all = todo.count
        Task.detached(priority: .utility) { [state] in for i in todo { if state.now.stop { return }; let c = try? await Self.probe(i); state.with { if let c { $0.clips.append(c) }; $0.seen += 1 } }; state.with { $0.looked = true } }
    }
    /// Nothing if the video would lose something: HDR colours, a second sound track or picture, words, surround sound, or a view all around.
    public static func probe(_ i: Item) async throws -> Clip? {
        guard let m = FilmIndex(i.path), !m.special else { return nil }; let a = AVURLAsset(url: i.url); if try await a.load(.hasProtectedContent) { return nil }
        let v = try await a.loadTracks(withMediaType: .video), s = try await a.loadTracks(withMediaType: .audio); guard v.count == 1, s.count <= 1 else { return nil }
        for k in [AVMediaType.subtitle, .closedCaption, .text, .auxiliaryPicture, .depthData] where try await !a.loadTracks(withMediaType: k).isEmpty { return nil }
        let t = v[0], (size, turn, rate, seconds, forms, parts) = try await (t.load(.naturalSize), t.load(.preferredTransform), t.load(.nominalFrameRate), a.load(.duration).seconds, t.load(.formatDescriptions), t.load(.segments)), kinds = try await t.load(.mediaCharacteristics)
        if kinds.contains(where: { [.containsHDRVideo, .containsAlphaChannel, .containsStereoMultiviewVideo].contains($0) }) || forms.count != 1 || parts.filter({ !$0.isEmpty }).count > 1 { return nil }
        let e = CMFormatDescriptionGetExtensions(forms[0]) as? [String: Any] ?? [:]; if let b = e[kCMFormatDescriptionExtension_BitsPerComponent as String] as? Int, b > 8 { return nil }
        if let c = e[kCMFormatDescriptionExtension_TransferFunction as String] as? String, c.contains("2100") || c.contains("2084") || c.contains("HLG") { return nil }
        if let p = e[kCMFormatDescriptionExtension_PixelAspectRatio as String] as? [String: Any], let x = p[kCMFormatDescriptionKey_PixelAspectRatioHorizontalSpacing as String] as? Int, let y = p[kCMFormatDescriptionKey_PixelAspectRatioVerticalSpacing as String] as? Int, x != y { return nil }
        for f in try await s.first?.load(.formatDescriptions) ?? [] { if (f.audioStreamBasicDescription?.mChannelsPerFrame ?? 0) > 2 { return nil } }
        let w = Int(size.width), h = Int(size.height), fps = Double(rate); guard w >= 16, h >= 16, seconds >= 1, seconds.isFinite, fps >= 5, fps <= 245 else { return nil }
        return Clip(i, w, h, fps, seconds, !s.isEmpty, abs(turn.b) > 0.5, m.created != 0 ? m.created : UInt64(max(0, i.written.timeIntervalSince1970 + 2_082_844_800)))
    }

    // ----- shrinking, one at a time -----
    @MainActor public func add(_ c: Clip) {
        if c.state.with({ s -> Bool in if s.step != .idle && s.step != .failed { return true }; s = Clip.State(); s.step = .waiting; return false }) { return }; busy(1)
        if state.with({ s -> Bool in s.queue.append(c); let was = s.going; s.going = true; return was }) { return }
        Task.detached(priority: .utility) { [self] in
            let awake = ProcessInfo.processInfo.beginActivity(options: [.idleSystemSleepDisabled, .suddenTerminationDisabled, .automaticTerminationDisabled], reason: "Shrinking videos"); defer { ProcessInfo.processInfo.endActivity(awake) }
            while let n = state.with({ s -> Clip? in if s.queue.isEmpty { s.going = false; return nil }; return s.queue.removeFirst() }) {
                let off: @Sendable () -> Bool = { [state] in n.state.now.cancel || state.now.stop }; var made: Made?, why: String?
                if !off() { n.state.with { $0.step = .working }; (made, why) = await work(n, full, off) }
                let m = made, w = why, stopped = off(); n.state.with { $0.step = m != nil ? .done : stopped ? .idle : .failed; $0.note = w ?? ""; $0.cancel = false; if let m { $0.now = m.item.size } }
                await MainActor.run { if let m { self.made(n, m) }; busy(-1) }
            }
        }
    }

    func work(_ c: Clip, _ full: Bool, _ stop: @escaping @Sendable () -> Bool) async -> (Made?, String?) {
        let i = c.item, part = Clips.unfinished(i, "mp4"); defer { Own.remove(part) }
        do {
            try Clips.before(i, needs: c.after(full) * 3 / 2 + 200 << 20, trash: true); Own.start(part)
            let frames = try await Self.convert(c, full, part, stop); if stop() { return (nil, nil) }; c.state.with { $0.part = 1 }
            FilmIndex.setDate(part, c.created); guard let size = Disk.facts(part)?.size else { throw Clips.Wrong("The new one is gone") }
            if Double(size) > Double(i.size) * 0.9 { return (nil, "It wouldn't get much smaller, so it was left alone") }
            guard try await Self.good(c, full, part, frames, stop) else { return stop() ? (nil, nil) : (nil, "The new one didn't come out right, so the original stays") }
            let written = try Clips.dates(i.path, part); if stop() { return (nil, nil) }
            if await MainActor.run(body: { i.status == .bin || i.status == .gone }) { return (nil, "You binned it in the meantime") }
            if let no = Files.check(i) { throw Clips.Wrong(no.why!) }
            let to = try Clips.settle(part, i, " (small)", "mp4"); try Clips.swap(i, for: to); return (await Clips.note(store, i, to, size, written, replaced: true), nil)
        } catch { return stop() ? (nil, nil) : (nil, Clips.words(error)) }
    }

    private final class Pump: @unchecked Sendable { let i: AVAssetWriterInput, o: AVAssetReaderOutput; let lock = NSLock(); var n = 0, over = false; init(_ i: AVAssetWriterInput, _ o: AVAssetReaderOutput) { self.i = i; self.o = o } }
    /// Returns how many pictures went in.
    static func convert(_ c: Clip, _ full: Bool, _ part: String, _ stop: @escaping @Sendable () -> Bool) async throws -> Int {
        let a = AVURLAsset(url: c.item.url, options: [AVURLAssetPreferPreciseDurationAndTimingKey: true]), r = try AVAssetReader(asset: a), w = try AVAssetWriter(outputURL: URL(fileURLWithPath: part), fileType: .mp4), t = c.target(full)
        guard let v = try await a.loadTracks(withMediaType: .video).first else { throw Clips.Wrong("There is no picture in it") }; let (turn, scale, forms, all) = try await (v.load(.preferredTransform), v.load(.naturalTimeScale), v.load(.formatDescriptions), a.load(.duration))
        var set: [String: Any] = [AVVideoCodecKey: AVVideoCodecType.h264, AVVideoWidthKey: t.w, AVVideoHeightKey: t.h, AVVideoScalingModeKey: AVVideoScalingModeResize, AVVideoCompressionPropertiesKey: [AVVideoAverageBitRateKey: t.rate, AVVideoExpectedSourceFrameRateKey: Int(c.fps.rounded()), AVVideoMaxKeyFrameIntervalDurationKey: 2, AVVideoProfileLevelKey: AVVideoProfileLevelH264HighAutoLevel]]
        let e = CMFormatDescriptionGetExtensions(forms[0]) as? [String: Any] ?? [:]; if let p = e[kCMFormatDescriptionExtension_ColorPrimaries as String], let f = e[kCMFormatDescriptionExtension_TransferFunction as String], let m = e[kCMFormatDescriptionExtension_YCbCrMatrix as String] { set[AVVideoColorPropertiesKey] = [AVVideoColorPrimariesKey: p, AVVideoTransferFunctionKey: f, AVVideoYCbCrMatrixKey: m] }
        guard w.canApply(outputSettings: set, forMediaType: .video) else { throw Clips.Wrong("Your Mac can't make a video like this") }
        let vi = AVAssetWriterInput(mediaType: .video, outputSettings: set), vo = AVAssetReaderTrackOutput(track: v, outputSettings: [kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange]); vi.transform = turn; vi.mediaTimeScale = scale; var pumps = [Pump(vi, vo)]
        if let s = try await a.loadTracks(withMediaType: .audio).first {
            let d = try await s.load(.formatDescriptions).first?.audioStreamBasicDescription, ch = max(1, min(2, Int(d?.mChannelsPerFrame ?? 2))), hz = d?.mSampleRate == 44100 ? 44100 : 48000
            pumps.append(Pump(AVAssetWriterInput(mediaType: .audio, outputSettings: [AVFormatIDKey: kAudioFormatMPEG4AAC, AVSampleRateKey: hz, AVNumberOfChannelsKey: ch, AVEncoderBitRateKey: 96000 * ch]), AVAssetReaderTrackOutput(track: s, outputSettings: [AVFormatIDKey: kAudioFormatLinearPCM, AVSampleRateKey: hz, AVNumberOfChannelsKey: ch, AVLinearPCMBitDepthKey: 16, AVLinearPCMIsFloatKey: false, AVLinearPCMIsBigEndianKey: false, AVLinearPCMIsNonInterleaved: false])))
        }
        for p in pumps { p.i.expectsMediaDataInRealTime = false; p.o.alwaysCopiesSampleData = false; guard w.canAdd(p.i), r.canAdd(p.o) else { throw Clips.Wrong("Your Mac can't convert this kind of video") }; w.add(p.i); r.add(p.o) }
        guard r.startReading() else { throw r.error ?? Clips.Wrong("Your Mac can't read it") }; guard w.startWriting() else { r.cancelReading(); throw w.error ?? Clips.Wrong("Your Mac can't write the new one") }; w.startSession(atSourceTime: .zero)
        // Both must run side by side. If one of them breaks off, its block is never called again, so this looks for itself how things stand.
        let steps = Shared((n: 0, left: pumps.count))
        for (k, p) in pumps.enumerated() {
            p.i.requestMediaDataWhenReady(on: DispatchQueue(label: "shrink \(k)", qos: .utility)) {
                p.lock.lock(); defer { p.lock.unlock() }
                while !p.over, p.i.isReadyForMoreMediaData {
                    if let b = p.o.copyNextSampleBuffer() { let n = CMSampleBufferGetNumSamples(b); steps.with { $0.n += 1 }; if n > 0, p.i.append(b), k == 0 { p.n += n; let at = CMSampleBufferGetPresentationTimeStamp(b).seconds; c.state.with { $0.part = min(0.998, at / c.seconds) } } }
                    else { p.over = true; p.i.markAsFinished(); steps.with { $0.left -= 1 } }
                }
            }
        }
        var last = -1, since = Date(), stuck = false
        while steps.now.left > 0, !stop(), w.status == .writing, r.status != .failed, !stuck { let n = steps.now.n; if n != last { last = n; since = Date() } else { stuck = Date().timeIntervalSince(since) > 60 }; try? await Task.sleep(for: .milliseconds(30)) }
        if steps.now.left > 0 || stop() || r.status != .completed || w.status != .writing {
            let e = r.error ?? w.error; r.cancelReading(); for p in pumps { p.lock.withLock { p.over = true } }; w.cancelWriting(); if stop() { return 0 }; throw e ?? Clips.Wrong("Your Mac couldn't read all of it")
        }
        w.endSession(atSourceTime: all); await w.finishWriting(); if w.status != .completed { throw w.error ?? Clips.Wrong("Your Mac couldn't finish the new one") }; return pumps[0].n
    }

    /// The new one has to be as long as the old one, with every picture, the sound and the same things to see, before the old one may go.
    static func good(_ c: Clip, _ full: Bool, _ part: String, _ frames: Int, _ stop: () -> Bool) async throws -> Bool {
        let new = AVURLAsset(url: URL(fileURLWithPath: part)), old = AVURLAsset(url: c.item.url), v = try await new.loadTracks(withMediaType: .video), s = try await new.loadTracks(withMediaType: .audio), t = c.target(full); guard try await new.load(.isPlayable), v.count == 1, s.count == (c.sound ? 1 : 0) else { return false }
        let long = try await new.load(.duration).seconds, size = try await v[0].load(.naturalSize); if abs(long - c.seconds) > max(0.5, c.seconds * 0.01) || Int(size.width) != t.w || Int(size.height) != t.h { return false }
        if try Clips.samples(new, v[0], stop: stop) != frames || frames == 0 { return false }
        if let x = s.first { let a = try await x.load(.timeRange).duration.seconds, b = try await old.loadTracks(withMediaType: .audio).first?.load(.timeRange).duration.seconds ?? 0; let n = try Clips.samples(new, x, stop: stop); if a < b - max(0.5, b * 0.01) || n <= 0 { return false } }
        return await Clips.same(old, from: 0, new, seconds: min(long, c.seconds))
    }
}
