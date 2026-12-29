import AppKit
import AVFoundation
import DeclutrCore
import ImageIO

/// Loads pictures on background threads: small ones for lists, large ones for cards. The newest request goes first, and one whose row or card has left the screen drops out.
final class Pictures: @unchecked Sendable {
    static let thumb = 256, middle = 512, card = 2000
    private final class Job { let path: String, id: String, kind: Kind, size: Int, then: (CGImage?) -> Void; var wanted = true; init(_ i: Item, _ id: String, _ size: Int, _ then: @escaping (CGImage?) -> Void) { path = i.path; kind = i.kind; self.id = id; self.size = size; self.then = then } }
    private var jobs: [Job] = []; private let lock = NSCondition(), cache = NSCache<NSString, CGImage>()

    init() {
        cache.totalCostLimit = 250 << 20
        for _ in 0..<max(3, min(6, ProcessInfo.processInfo.activeProcessorCount / 2)) { let t = Thread { [weak self] in while let self { self.work() } }; t.qualityOfService = .userInitiated; t.stackSize = 4 << 20; t.start() }
    }
    private func id(_ i: Item, _ size: Int) -> String { "\(size)|\(i.size)|\(i.written.timeIntervalSince1970)|\(i.path)" }
    func ready(_ i: Item, _ size: Int) -> CGImage? { cache.object(forKey: id(i, size) as NSString) }

    func get(_ i: Item, _ size: Int, last: Bool = false) async -> CGImage? {
        if let hit = ready(i, size) { return hit }
        let box = Shared<Job?>(nil)
        return await withTaskCancellationHandler {
            await withCheckedContinuation { c in
                let j = Job(i, id(i, size), size) { c.resume(returning: $0) }; box.now = j
                if Task.isCancelled { j.wanted = false }
                lock.lock(); if last { jobs.insert(j, at: 0) } else { jobs.append(j) }; lock.signal(); lock.unlock()
            }
        } onCancel: { box.now?.wanted = false }
    }

    private func work() {
        lock.lock(); while jobs.isEmpty { lock.wait() }; let j = jobs.removeLast(); lock.unlock()
        if !j.wanted { j.then(nil); return }
        autoreleasepool {
            var p = cache.object(forKey: j.id as NSString)
            if p == nil { p = Self.make(j.path, j.kind, j.size); if let p { cache.setObject(p, forKey: j.id as NSString, cost: p.bytesPerRow * p.height) } }
            j.then(p)
        }
    }

    static func make(_ path: String, _ kind: Kind, _ size: Int) -> CGImage? {
        guard let f = Disk.facts(path), !f.online else { return nil }
        switch kind {
        case .photo: return Photo.small(path, size)
        case .video: return still(path, size)
        case .document: return Papers.first(path, size)
        }
    }

    static func still(_ path: String, _ size: Int) -> CGImage? {
        let a = AVURLAsset(url: URL(fileURLWithPath: path)), g = AVAssetImageGenerator(asset: a); g.appliesPreferredTrackTransform = true; g.maximumSize = CGSize(width: size, height: size)
        let wait = DispatchSemaphore(value: 0), got = Shared<CGImage?>(nil)
        // A little way in, because many videos start black. The very start if that doesn't work.
        g.generateCGImagesAsynchronously(forTimes: [NSValue(time: CMTime(seconds: 0.7, preferredTimescale: 600)), NSValue(time: .zero)]) { at, image, _, _, _ in if let image { got.with { if $0 == nil { $0 = image } } }; if at == .zero { wait.signal() } }
        if wait.wait(timeout: .now() + 20) == .timedOut { g.cancelAllCGImageGeneration() }
        return got.now
    }
}
