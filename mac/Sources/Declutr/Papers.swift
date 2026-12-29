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
    static func pdf(_ path: String) -> Found {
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
