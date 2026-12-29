import DeclutrCore
import SwiftUI

/// One file on the swipe page: what it shows, and where it is on its way.
@MainActor @Observable final class Card: Identifiable {
    let item: Item
    @ObservationIgnored let app: AppModel
    var picture: CGImage?
    var note = ""
    var dim = false
    var player: Player?
    var filmReady = false
    var offset = CGSize.zero
    var tilt = 0.0
    var opacity = 1.0
    var stamp = ""
    var stampColor = Look.pink
    var stampStrength = 0.0
    var stampSide = Alignment.top
    private var aspect = 4.0 / 3
    private var natural = 0.0
    @ObservationIgnored private var gif: Gif?
    @ObservationIgnored private var loading: Task<Void, Never>?
    @ObservationIgnored private var gifShown = false
    let paper: Paper?

    init(_ i: Item, _ app: AppModel) {
        item = i; self.app = app; paper = i.document ? Paper(i) : nil
        if let p = app.pics.ready(i, Pictures.card) { take(p) } else if !i.document { loading = Task { [weak self, pics = app.pics] in let p = await pics.get(i, Pictures.card); if !Task.isCancelled { self?.take(p) } } }
        paper?.load()
    }
    var moves: Bool { item.video || item.gif }
    var started: Bool { player != nil || gif != nil }
    var failed: Bool { !note.isEmpty }

    private func take(_ p: CGImage?) {
        guard let p else {
            if !Disk.exists(item.path) { item.missing = true }
            if player?.size.width ?? 0 == 0, !dim { note = item.missing ? "This file isn't there any more." : item.video ? "No preview for this video yet." : "Your Mac can't show this file. You can still open it in another app." }; return
        }
        if !gifShown { picture = p }; natural = Double(max(p.width, p.height)); if player?.size.width ?? 0 == 0 { aspect = Double(p.width) / Double(p.height) }
    }

    func fit(_ r: CGSize) -> CGSize {
        if r.width < 40 || r.height < 40 { return CGSize(width: 60, height: 60) }
        if paper != nil { return CGSize(width: min(r.width, max(420, min(900, r.height * 1.15))), height: r.height) }
        var w = r.width, h = w / aspect; if h > r.height { h = r.height; w = h * aspect }
        // A tiny picture isn't blown up to a blur.
        if natural > 0, natural < 500, !item.video { let most = natural * 2.5, now = max(w, h); if now > most { w *= most / now; h *= most / now } }
        return CGSize(width: max(w, 60), height: max(h, 60))
    }

    func play(_ start: Bool) {
        if item.missing || started { return }
        if item.gif { gif = Gif(item.path, start: start) { [weak self] p in guard let self else { return }; self.gifShown = true; self.picture = p; self.note = ""; if self.natural == 0 { self.natural = Double(max(p.width, p.height)); self.aspect = Double(p.width) / Double(p.height) } }; return }
        guard item.video else { return }
        let p = Player(item.path, muted: app.settings.muted, volume: app.settings.volume, start: start); player = p
        p.ready = { [weak self, weak p] in guard let self, let p, self.player === p else { return }; self.aspect = p.size.width / p.size.height; self.note = ""; self.dim = false; self.filmReady = true }
        p.failed = { [weak self, weak p] in
            guard let self, self.player === p else { return }; self.player = nil; self.filmReady = false; let path = self.item.path
            Task { let s = await Task.detached { Media.whyNot(path) }.value; self.note = s; self.dim = true }
        }
    }
    func pause(_ stop: Bool) { if let gif { stop ? gif.pause() : gif.play() } else if let player { stop ? player.pause() : player.play() } }
    /// Lets go of the file, so that it can be moved.
    func close() { loading?.cancel(); gif?.pause(); gif = nil; gifShown = false; filmReady = false; player?.close(); player = nil; paper?.close() }
}

struct CardFace: View {
    let card: Card
    var body: some View {
        ZStack {
            Look.panel
            if let paper = card.paper { PaperView(paper: paper) }
            else {
                if let p = card.picture { Image(decorative: p, scale: 1).resizable().interpolation(.high).opacity(card.dim ? 0.15 : 1) }
                if card.filmReady, let v = card.player { Film(player: v.av) }
                if card.failed { Text(verbatim: card.note).font(Look.font(15)).foregroundStyle(Look.soft).multilineTextAlignment(.center).padding(24) }
            }
        }.clipShape(RoundedRectangle(cornerRadius: 22))
            .overlay(alignment: card.stampSide) {
                T(card.stamp, 26, Look.ink, bold: true).padding(.horizontal, 18).padding(.vertical, 7).background(card.stampColor, in: RoundedRectangle(cornerRadius: 14)).overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(Look.ink, lineWidth: 3))
                    .fixedSize().padding(24).opacity(min(1, max(0, card.stampStrength))).allowsHitTesting(false)
            }
    }
}
