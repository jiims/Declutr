import DeclutrCore
import PDFKit
import Quartz
import SwiftUI

/// A document on a card: PDFs with PDFKit, Word and PowerPoint with Quick Look. It never takes the keys or the mouse, only scrolling.
@MainActor @Observable final class Paper {
    enum State { case looking, pdf(PDFDocument), office(CGImage), no(String) }
    let item: Item
    private(set) var state = State.looking
    var page = 1
    private(set) var pages = 0
    @ObservationIgnored private var job: Task<Void, Never>?
    @ObservationIgnored weak var holder: Holder?
    init(_ i: Item) { item = i }

    func load() {
        let path = item.path
        job = Task { [weak self] in
            let (f, n) = await Self.look(path); guard let self, !Task.isCancelled else { return }
            switch f { case .pdf(let d): self.pages = d.pageCount; self.state = .pdf(d); case .office(let p): self.pages = n; self.state = .office(p); case .no(let s): if !Disk.exists(path) { self.item.missing = true }; self.state = .no(s) }
        }
    }
    // Quick Look can take seconds, so this has threads of its own and never holds up swiping.
    private static let line = DispatchQueue(label: "papers", qos: .userInitiated, attributes: .concurrent)
    private static func look(_ path: String) async -> (Papers.Found, Int) { await withCheckedContinuation { c in line.async { let f = Papers.look(path); c.resume(returning: (f, path.lowercased().hasSuffix(".pptx") ? Office.slides(path) ?? 0 : 0)) } } }
    /// What is on screen stays there while the card flies away.
    func close() { job?.cancel() }

    var turns: Bool { switch state { case .pdf: return pages > 1; case .office: return pages != 1; default: return false } }
    func turn(_ by: Int) { holder?.turn(by) }
    func press(_ key: String) -> Bool {
        guard turns else { return false }
        switch key { case "Page Down": turn(1); case "Page Up": turn(-1); case "Home": holder?.end(false); case "End": holder?.end(true); case "Down": holder?.nudge(1); case "Up": holder?.nudge(-1); default: return false }
        return true
    }
    var words: String {
        switch state {
        case .pdf: return "Page " + Say.n(page) + " of " + Say.n(pages)
        case .office: return item.ext.hasPrefix("ppt") ? "Slide " + Say.n(page) + (pages > 0 ? " of " + Say.n(pages) : "") : "Scroll to read on"
        default: return ""
        }
    }
}

/// Holds the document's own view. Clicks and drags go through to the card.
@MainActor final class Holder: NSView {
    private let paper: Paper, inside: NSView; private var watch: NSObjectProtocol?
    init(_ p: Paper) {
        paper = p
        if case .pdf(let d) = p.state { let v = PDFView(); v.displayMode = .singlePageContinuous; v.autoScales = true; v.displaysPageBreaks = true; v.backgroundColor = .clear; v.document = d; inside = v }
        else { let v = QLPreviewView(frame: .zero, style: .normal)!; v.shouldCloseWithWindow = false; v.autostarts = false; v.previewItem = p.item.url as NSURL; inside = v }
        super.init(frame: .zero); inside.autoresizingMask = [.width, .height]; addSubview(inside); p.holder = self
        if let v = inside as? PDFView { watch = NotificationCenter.default.addObserver(forName: .PDFViewPageChanged, object: v, queue: .main) { [weak self] _ in MainActor.assumeIsolated { self?.count() } } }
    }
    required init?(coder: NSCoder) { fatalError() }
    private func count() { if let v = inside as? PDFView, let p = v.currentPage, let n = v.document?.index(for: p) { paper.page = n + 1 } }
    #if TOUR
    static var scrolling = false      // the tour's events don't come through the queue
    #else
    private static let scrolling = false
    #endif
    override func hitTest(_ p: NSPoint) -> NSView? { let t = NSApp.currentEvent?.type; return Self.scrolling || t == .scrollWheel || t == .magnify || t == .smartMagnify ? (super.hitTest(p) == nil ? nil : slides ? self : super.hitTest(p)) : nil }
    // Slides turn one at a time, however fast the wheel or trackpad goes.
    private var pulled = 0.0, turned = Date.distantPast
    override func scrollWheel(with e: NSEvent) {
        if !slides { super.scrollWheel(with: e); return }; if e.phase == .began { pulled = 0 }; if !e.momentumPhase.isEmpty { return }
        pulled += e.hasPreciseScrollingDeltas ? e.scrollingDeltaY : e.scrollingDeltaY * 40
        if abs(pulled) >= 40, Date().timeIntervalSince(turned) > 0.15 { turn(pulled < 0 ? 1 : -1); pulled = 0; turned = Date() }
    }
    private var topped = false
    override func layout() { super.layout(); inside.frame = bounds; if !topped, bounds.height > 100, let v = inside as? PDFView { topped = true; v.layoutDocumentView(); v.goToFirstPage(nil) } }
    func close() { if let watch { NotificationCenter.default.removeObserver(watch) }; watch = nil; (inside as? QLPreviewView)?.close(); inside.removeFromSuperview() }

    func turn(_ by: Int) {
        if let v = inside as? PDFView { guard let d = v.document else { return }; let n = min(d.pageCount - 1, max(0, paper.page - 1 + by)); if let p = d.page(at: n) { let b = p.bounds(for: v.displayBox); v.go(to: PDFDestination(page: p, at: CGPoint(x: b.minX, y: b.maxY))); paper.page = n + 1 } }
        else if slides { let to = paper.page + by; if to < 1 || paper.pages > 0 && to > paper.pages { return }; paper.page = to; key(by > 0 ? 125 : 126, by > 0 ? NSDownArrowFunctionKey : NSUpArrowFunctionKey) } else { wheel(-Double(by) * bounds.height * 0.85) }
    }
    func nudge(_ by: Int) { if let v = inside as? PDFView { by > 0 ? v.scrollLineDown(nil) : v.scrollLineUp(nil); if let s = v.documentView?.enclosingScrollView { let c = s.contentView; c.scroll(to: c.constrainBoundsRect(c.bounds.offsetBy(dx: 0, dy: Double(by) * (c.isFlipped ? 60 : -60))).origin); s.reflectScrolledClipView(c) } } else if slides { turn(by) } else { wheel(-Double(by) * 60) } }
    func end(_ last: Bool) { if let v = inside as? PDFView { last ? v.goToLastPage(nil) : v.goToFirstPage(nil); count() } else if slides { for _ in 0..<max(1, min(300, paper.pages)) { turn(last ? 1 : -1) } } else { wheel(last ? -1e6 : 1e6) } }
    private var slides: Bool { paper.item.ext.hasPrefix("ppt") }
    /// The view Quick Look shows this in.
    private var core: NSView? { inside.hitTest(CGPoint(x: bounds.midX, y: bounds.midY)) }
    private func wheel(_ y: Double) { if let e = CGEvent(scrollWheelEvent2Source: nil, units: .pixel, wheelCount: 1, wheel1: Int32(y), wheel2: 0, wheel3: 0), let n = NSEvent(cgEvent: e) { core?.scrollWheel(with: n) } }
    private func key(_ code: UInt16, _ c: Int) { let s = String(UnicodeScalar(c)!); if let w = window, let e = NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: .function, timestamp: ProcessInfo.processInfo.systemUptime, windowNumber: w.windowNumber, context: nil, characters: s, charactersIgnoringModifiers: s, isARepeat: false, keyCode: code) { core?.keyDown(with: e) } }
}
private struct Shown: NSViewRepresentable {
    let paper: Paper
    func makeNSView(context: Context) -> Holder { Holder(paper) }
    func updateNSView(_ v: Holder, context: Context) {}
    static func dismantleNSView(_ v: Holder, coordinator: ()) { v.close() }
}

struct PaperView: View {
    let paper: Paper
    var body: some View {
        switch paper.state {
        case .looking: T("Opening the document", 15, Look.soft)
        case .no(let s): VStack(spacing: 12) { Badge(s: Media.badge(paper.item.path), back: Look.peach, ink: Look.ink); Text(verbatim: s).font(Look.font(15)).foregroundStyle(Look.soft).multilineTextAlignment(.center) }.padding(24)
        case .office(let p): ZStack { Image(decorative: p, scale: 1).resizable().interpolation(.high).scaledToFit(); Shown(paper: paper) }
        case .pdf: Shown(paper: paper)
        }
    }
}
/// Page buttons under a document, for who doesn't scroll.
struct PaperBar: View {
    let paper: Paper
    var body: some View {
        if paper.turns {
            let ppt = paper.item.ext.hasPrefix("ppt"), counted = { if case .pdf = paper.state { return true }; return ppt }(), one = ppt ? "slide" : "page"
            HStack(spacing: 12) {
                Btn("↑ Back", size: 13, radius: 14, h: 12, v: 4) { paper.turn(-1) }.disabled(counted && paper.page <= 1).help("The \(one) before (Page Up)")
                T(paper.words, 13, Look.soft).monospacedDigit()
                Btn("↓ Next", size: 13, radius: 14, h: 12, v: 4) { paper.turn(1) }.disabled(counted && paper.pages > 0 && paper.page >= paper.pages).help("The next \(one) (Page Down)")
            }
        }
    }
}
