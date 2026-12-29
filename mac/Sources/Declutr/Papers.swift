import AppKit
import DeclutrCore
import PDFKit
import QuickLookThumbnailing

/// Pictures of documents. Everything is read only, and made on this Mac.
enum Papers {
    enum Found { case pdf(PDFDocument), office(CGImage), no(String) }

    /// The first page. Called from the picture threads.
    static func first(_ path: String, _ size: Int) -> CGImage? {
        if Media.badge(path) != "PDF" { return office(path, size) }
        guard case .pdf(let d) = pdf(path), let p = d.page(at: 0) else { return nil }
        var r = CGRect.zero; let i = p.thumbnail(of: CGSize(width: size, height: size), for: .cropBox); r.size = i.size; return i.cgImage(forProposedRect: &r, context: nil, hints: nil)
    }
    /// On an Intel Mac, Apple's PDF reader crashes on some files that it can't open, such as half a download. So a copy of this app that nobody sees tries each one first, and only what it could open is opened here.
    static let trying = "--try-pdf"
    static func opens(_ path: String) -> Bool {
        #if arch(x86_64)
        guard let me = Bundle.main.executableURL else { return false }; let p = Process(), wait = DispatchSemaphore(value: 0); p.executableURL = me; p.arguments = [trying, path]; p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice; p.terminationHandler = { _ in wait.signal() }
        guard (try? p.run()) != nil else { return false }; if wait.wait(timeout: .now() + 20) == .timedOut { p.terminate(); return false }; return p.terminationReason == .exit && p.terminationStatus == 0
        #else
        return true
        #endif
    }
    /// What that copy does. If it crashes, it ends quietly, without the Mac's message about it.
    static func tryOne(_ path: String) -> Never {
        for s in [SIGSEGV, SIGBUS, SIGILL, SIGTRAP, SIGABRT] { signal(s) { _ in _exit(3) } }
        guard let d = PDFDocument(url: URL(fileURLWithPath: path)) else { _exit(1) }; if !d.isLocked { _ = d.page(at: 0)?.thumbnail(of: CGSize(width: 64, height: 64), for: .cropBox) }; _exit(0)
    }
    static func pdf(_ path: String) -> Found {
        if !opens(path) { return .no("This PDF is damaged, so it can't be shown.") }
        guard let d = PDFDocument(url: URL(fileURLWithPath: path)) else { return .no("This PDF is damaged, so it can't be shown.") }
        if d.isLocked { return .no("This PDF needs a password, so it can't be shown here. You can still open it in another app.") }
        return d.pageCount > 0 ? .pdf(d) : .no("This PDF is damaged, so it can't be shown.")
    }
    /// Quick Look's picture of the first page or slide. Nothing if it can't read the file: then it would only show an icon.
    private static func office(_ path: String, _ size: Int) -> CGImage? {
        let r = QLThumbnailGenerator.Request(fileAt: URL(fileURLWithPath: path), size: CGSize(width: size, height: size), scale: 1, representationTypes: .thumbnail), wait = DispatchSemaphore(value: 0), got = Shared<CGImage?>(nil)
        QLThumbnailGenerator.shared.generateBestRepresentation(for: r) { t, _ in got.now = t?.cgImage; wait.signal() }
        if wait.wait(timeout: .now() + 25) == .timedOut { QLThumbnailGenerator.shared.cancel(r) }
        return got.now
    }
    static func look(_ path: String) -> Found {
        guard let f = Disk.facts(path) else { return .no("This file isn't there any more.") }; if f.online { return .no("This file is only in iCloud now.") }
        if Media.badge(path) == "PDF" { return pdf(path) }
        if let p = office(path, 1200) { return .office(p) }; return .no(Office.whyNot(path))
    }
}
