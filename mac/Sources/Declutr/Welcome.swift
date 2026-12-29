import DeclutrCore
import SwiftUI

/// Three quick steps for someone new. It can be opened again from Settings.
@MainActor @Observable final class Welcome {
    struct Card: Identifiable { let id: Int; var way = CGSize.zero, tilt = 0.0 }
    let app: AppModel
    var step = 0
    private(set) var card = Card(id: 0)
    private(set) var gone: [Card] = []
    private(set) var did = Set<Act>()
    private(set) var says = ""
    @ObservationIgnored private var past: [Act] = []
    static let acts: [Act] = [.bin, .keep, .later, .undo]
    init(_ app: AppModel) { self.app = app }

    func next() { if step < 2 { withAnimation(.easeOut(duration: 0.2)) { step += 1 } } else { done() } }
    func done() { app.settings.welcomed = true; app.settings.save(); app.home() }
    func choose() { if let f = app.pick("Choose one or more folders with photos, videos or documents", many: true, start: app.roots.chosen.first) { app.open(f, stay: true); if !app.roots.chosen.isEmpty { step = 1 } } }
    func act(_ a: Act) {
        if a == .undo {
            guard let was = past.popLast() else { says = "Swipe one first, then undo it."; return }; did.insert(.undo); says = "It came back."
            card = Card(id: card.id - 1, way: way(was), tilt: tilt(was)); DispatchQueue.main.async { withAnimation(.easeOut(duration: 0.22)) { self.card.way = .zero; self.card.tilt = 0 } }; return
        }
        did.insert(a); past.append(a); says = a == .bin ? "Into the Bin. Nothing is erased." : a == .keep ? "Kept. The file stays where it is." : "Saved for later, on its own tile."
        let id = card.id; gone.append(card); card = Card(id: id + 1); withAnimation(.easeIn(duration: 0.23)) { if let n = gone.firstIndex(where: { $0.id == id }) { gone[n].way = way(a); gone[n].tilt = tilt(a) } } completion: { self.gone.removeAll { $0.id == id } }
    }
    private var turned: Double { app.settings.mirrored ? -1 : 1 }
    private func way(_ a: Act) -> CGSize { a == .later ? CGSize(width: 0, height: -700) : CGSize(width: (a == .bin ? -900 : 900) * turned, height: 30) }
    private func tilt(_ a: Act) -> Double { a == .later ? 0 : (a == .bin ? -16 : 16) * turned }
    func press(_ key: String, held: Bool) -> Bool {
        if key == "Escape" { done(); return true }
        if step == 1, let a = app.settings.act(for: key), Self.acts.contains(a) { if !held { act(a) }; return true }
        if key == "Return" { if !held { if step == 0, app.roots.chosen.isEmpty { choose() } else { next() } }; return true }
        return false
    }
}

struct WelcomeView: View {
    let w: Welcome; var app: AppModel { w.app }
    var body: some View {
        let _ = app.tick
        VStack(spacing: 0) {
            HStack { HStack(spacing: 6) { ForEach(0..<3, id: \.self) { n in Capsule().fill(n == w.step ? Look.strong : Look.hair).frame(width: n == w.step ? 26 : 8, height: 8) } }.accessibilityElement().accessibilityLabel("Step \(w.step + 1) of 3"); Spacer(); if w.step < 2 { Quiet("Skip", go: w.done) } }.frame(height: 44)
            Spacer(minLength: 10); switch w.step { case 0: first; case 1: second; default: third }; Spacer(minLength: 10)
        }.frame(maxWidth: 900).padding(28).frame(maxWidth: .infinity, maxHeight: .infinity)
    }
    func head(_ a: String, _ b: String) -> some View { VStack(spacing: 6) { T(a, 34, bold: true); W(b, 17, Look.soft).multilineTextAlignment(.center) } }
    var first: some View {
        let have = app.roots.chosen
        return VStack(spacing: 22) {
            head("Choose a folder", "Declutr shows you the photos, videos and documents in it, one at a time. You can add more folders later."); W("Everything stays on your Mac.", 15, Look.soft)
            if have.isEmpty { Bold("Choose a folder", go: w.choose); Quiet("Later", go: w.next) } else { T(have.count == 1 ? "Open now: " + (have[0] as NSString).lastPathComponent : "Open now: \(have.count) folders", 15, bold: true); HStack(spacing: 10) { Quiet("Choose another", go: w.choose); Bold("Next", go: w.next) } }
        }
    }
    var second: some View {
        VStack(spacing: 14) {
            head("Try the keys", "These pictures are made up, so press away. You can drag them too.")
            ZStack { made(w.card.id + 1).scaleEffect(0.96).opacity(0.5); ForEach([w.card] + w.gone) { c in made(c.id).rotationEffect(.degrees(c.tilt)).offset(c.way).gesture(DragGesture().onEnded { v in let t = v.translation; if -t.height > max(130, abs(t.width)) { w.act(.later) } else if abs(t.width) > 130 { w.act((t.width < 0) != app.settings.mirrored ? .bin : .keep) } }) } }.frame(width: 420, height: 280)
            T(w.says.isEmpty ? " " : w.says, 15, Look.soft)
            HStack(spacing: 12) { ForEach(Welcome.acts, id: \.self) { a in
                let c = a == .bin ? Look.pink : a == .keep ? Look.green : a == .later ? Look.lilac : Look.yellow
                Button { w.act(a) } label: { VStack(spacing: 3) { T(app.keyName(a), 22, Look.ink, bold: true); T((w.did.contains(a) ? "✓ " : "") + (a == .bin ? "Bin" : a == .keep ? "Keep" : a == .later ? "Later" : "Undo"), 15, Look.ink, bold: true) }.frame(width: 110) }.pressable(c, 20, h: 10, v: 10)
            } }
            Bold(w.did.count == 4 ? "Next" : "Skip this step", go: w.next).padding(.top, 8)
        }
    }
    var third: some View {
        VStack(spacing: 26) {
            head("Nothing is erased for good", "What you swipe away only waits in the Bin. When you empty that, it goes to the Mac Trash, and you can still get it back from there.")
            HStack(spacing: 14) { box(Look.pink, "1", "You bin a file", "It stays in its folder"); T("→", 24, Look.soft); box(Look.lilac, "2", "You empty the Bin", "It goes to the Mac Trash"); T("→", 24, Look.soft); box(Look.green, "3", "You empty the Trash", "Only then is the space free") }
            Bold(app.roots.chosen.isEmpty ? "Done" : "Start swiping", go: w.done)
        }
    }
    func box(_ c: Color, _ n: String, _ a: String, _ b: String) -> some View { VStack(spacing: 4) { T(n, 28, Look.ink, bold: true); T(a, 16, Look.ink, bold: true); W(b, 14, Look.inkSoft).multilineTextAlignment(.center) }.padding(18).frame(width: 220, height: 140).background(c, in: RoundedRectangle(cornerRadius: 24)) }
    /// A drawn picture: a sun over hills, in other colours each time.
    func made(_ n: Int) -> some View {
        let sky = [Look.blue, Look.peach, Look.lilac, Look.yellow][abs(n) % 4], hill = [Look.green, Look.lilac, Look.pink, Look.blue][abs(n) % 4]
        return Canvas { c, s in
            c.fill(Path(CGRect(origin: .zero, size: s)), with: .color(sky)); c.fill(Path(ellipseIn: CGRect(x: 60 + Double(abs(n) * 67 % 240), y: 40, width: 70, height: 70)), with: .color(.white))
            c.fill(Path(ellipseIn: CGRect(x: -80, y: 150, width: 380, height: 300)), with: .color(hill)); c.fill(Path(ellipseIn: CGRect(x: 180, y: 180, width: 400, height: 300)), with: .color(hill)); c.stroke(Path(ellipseIn: CGRect(x: 180, y: 180, width: 400, height: 300)), with: .color(Look.ink.opacity(0.12)), lineWidth: 2)
        }.frame(width: 420, height: 280).clipShape(RoundedRectangle(cornerRadius: 22)).contentShape(Rectangle()).accessibilityLabel("A made-up picture")
    }
}
