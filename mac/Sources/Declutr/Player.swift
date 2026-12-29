import AVFoundation
import DeclutrCore
import Observation
import SwiftUI

/// Plays one video, round and round.
@MainActor @Observable final class Player {
    @ObservationIgnored let av = AVPlayer()
    @ObservationIgnored private var ended: NSObjectProtocol?
    @ObservationIgnored private var broke: NSKeyValueObservation?
    @ObservationIgnored private var clock: Any?
    @ObservationIgnored private var closed = false
    @ObservationIgnored private var playing: Bool
    private(set) var length = 0.0
    private(set) var at = 0.0
    private(set) var size = CGSize.zero
    @ObservationIgnored var ready: () -> Void = {}
    @ObservationIgnored var failed: () -> Void = {}
    @ObservationIgnored private(set) var held = false
    @ObservationIgnored private var busy = false
    @ObservationIgnored private var next: (Double, Bool)?

    init(_ path: String, muted: Bool, volume: Int, start: Bool) {
        playing = start; av.isMuted = muted; av.volume = Float(volume) / 100; av.actionAtItemEnd = .none; av.allowsExternalPlayback = false; av.preventsDisplaySleepDuringVideoPlayback = true
        let asset = AVURLAsset(url: URL(fileURLWithPath: path))
        Task { [weak self] in
            do {
                let (d, ok, tracks) = try await (asset.load(.duration), asset.load(.isPlayable), asset.loadTracks(withMediaType: .video))
                guard ok, let t = tracks.first else { self?.fail(); return }
                let (n, turn) = try await t.load(.naturalSize, .preferredTransform)
                self?.begin(asset, d.seconds, CGRect(origin: .zero, size: n).applying(turn))
            } catch { self?.fail() }
        }
    }
    private func begin(_ asset: AVURLAsset, _ seconds: Double, _ r: CGRect) {
        if closed { return }; guard abs(r.width) > 0, abs(r.height) > 0 else { fail(); return }
        let item = AVPlayerItem(asset: asset); av.replaceCurrentItem(with: item); length = seconds.isFinite ? seconds : 0; size = CGSize(width: abs(r.width), height: abs(r.height))
        ended = NotificationCenter.default.addObserver(forName: AVPlayerItem.didPlayToEndTimeNotification, object: item, queue: .main) { [weak self] _ in MainActor.assumeIsolated { self?.again() } }
        broke = item.observe(\.status) { [weak self] i, _ in if i.status == .failed { DispatchQueue.main.async { self?.fail() } } }
        clock = av.addPeriodicTimeObserver(forInterval: CMTime(value: 1, timescale: 15), queue: .main) { [weak self] t in MainActor.assumeIsolated { guard let self, !self.held, !self.busy else { return }; self.at = t.seconds } }
        ready(); if playing { av.play() }
    }
    private func fail() { if closed { return }; close(); failed() }
    private func again() { if held { return }; av.seek(to: .zero, toleranceBefore: .zero, toleranceAfter: .zero) { [weak self] _ in DispatchQueue.main.async { if self?.playing == true { self?.av.play() } } } }

    /// Only one jump runs at a time, and the last one asked for always comes next.
    func jump(_ s: Double, exact: Bool = true) {
        if closed { return }; at = min(max(0, s), max(0, length - 0.05)); if busy { next = (at, exact); return }
        busy = true; let near = CMTime(seconds: exact ? 0 : min(0.5, length / 150), preferredTimescale: 600)
        av.seek(to: CMTime(seconds: at, preferredTimescale: 6000), toleranceBefore: near, toleranceAfter: near) { [weak self] _ in DispatchQueue.main.async { guard let self else { return }; self.busy = false; if let n = self.next { self.next = nil; self.jump(n.0, exact: n.1) } else if !self.held, self.playing { self.av.play() } } }
    }
    /// For every move of a drag. The video stands still until `release`.
    func scrub(_ s: Double) { if !held { held = true; av.pause() }; jump(s, exact: false) }
    func release() { if !held { return }; held = false; jump(at) }
    var muted: Bool { get { av.isMuted } set { av.isMuted = newValue } }
    var volume: Int { get { Int(av.volume * 100) } set { av.volume = Float(newValue) / 100 } }
    func play() { playing = true; if !held { av.play() } }
    func pause() { playing = false; av.pause() }
    var running: Bool { av.timeControlStatus == .playing }
    /// Lets go of the file, so that it can be moved.
    func close() {
        if closed { return }; closed = true; av.pause()
        if let ended { NotificationCenter.default.removeObserver(ended) }; broke?.invalidate(); if let clock { av.removeTimeObserver(clock) }; ended = nil; broke = nil; clock = nil; av.replaceCurrentItem(with: nil)
    }
}

/// Where a video is drawn. The mouse goes to the card underneath.
struct Film: NSViewRepresentable {
    let player: AVPlayer
    final class Screen: NSView {
        let film = AVPlayerLayer()
        override init(frame: NSRect) { super.init(frame: frame); wantsLayer = true; layer = CALayer(); layer!.addSublayer(film); film.videoGravity = .resize }
        required init?(coder: NSCoder) { fatalError() }
        override func layout() { super.layout(); CATransaction.begin(); CATransaction.setDisableActions(true); film.frame = bounds; CATransaction.commit() }
        override func hitTest(_ p: NSPoint) -> NSView? { nil }
    }
    func makeNSView(context: Context) -> Screen { let s = Screen(); s.film.player = player; return s }
    func updateNSView(_ s: Screen, context: Context) { if s.film.player !== player { s.film.player = player } }
}

/// Plays a GIF by handing over one picture after the other.
@MainActor final class Gif {
    private final class Flag { var stop = false }
    private let path: String, each: (CGImage) -> Void; private var run: Flag?, frame = 0
    init(_ path: String, start: Bool, each: @escaping (CGImage) -> Void) { self.path = path; self.each = each; if start { play() } }
    func play() {
        if run != nil { return }; let f = Flag(); run = f
        CGAnimateImageAtURLWithBlock(URL(fileURLWithPath: path) as CFURL, [kCGImageAnimationStartIndex: frame, kCGImageAnimationLoopCount: Double.infinity] as CFDictionary) { [weak self] n, image, stop in
            MainActor.assumeIsolated { if f.stop || self == nil { stop.pointee = true; return }; self!.frame = n; self!.each(image) }
        }
    }
    func pause() { run?.stop = true; run = nil }
}

/// What is under a playing video: the timeline, the time and the sound.
struct PlayerBar: View {
    let app: AppModel, player: Player?, item: Item?; var trim: (() -> Void)?
    var body: some View {
        let on = player.map { $0.size.width > 0 } ?? false, long = player?.length ?? 0, at = player?.at ?? 0
        HStack(spacing: 12) {
            // Stops just short of the end, where the video would start again.
            Slide(value: long > 0 ? min(1, at / long) : 0, says: "Place in the video", moved: { if on { player?.scrub(max(0, min(long - 0.3, long * $0))) } }, done: { player?.release() })
            T(on ? Say.time(at) + " / " + Say.time(long) : "", 13, Look.soft).monospacedDigit().fixedSize()
            SoundBar(app: app, player: player)
            if let trim, let item {
                let kind = app.canTrim(item), busy = app.isShrinking(item)
                Btn("Trim", size: 13, radius: 14, h: 12, v: 4, go: trim).disabled(!kind || busy).help(busy ? "It is being shrunk" : kind ? "Keep only a part of this video" : "Only MP4 and MOV videos can be trimmed")
            }
        }.frame(maxWidth: 720).frame(height: 30)
    }
}

/// The sound button with the volume beside it. All the way down is the same as off, and turning it on again brings the old level back.
struct SoundBar: View {
    let app: AppModel, player: Player?
    var body: some View {
        let _ = app.tick; let off = app.settings.muted
        HStack(spacing: 10) {
            Btn(off ? "Sound: off" : "Sound: on", off ? Look.yellow : Look.panel, off ? Look.ink : Look.text, size: 13, radius: 14, h: 12, v: 4, width: 68) { app.toggleSound(player) }.help((off ? "Turn the sound on (" : "Turn the sound off (") + app.keyName(.mute) + ")")
            Slide(value: off ? 0 : Double(app.settings.volume) / 100, says: "Volume", moved: { app.setVolume(Int(($0 * 100).rounded()), player) }, done: { app.settings.save() }).frame(width: 100).help(off ? "Volume" : "Volume: \(app.settings.volume)%")
        }
    }
}
