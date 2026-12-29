import AppKit
import Foundation

/// Dummy documents.
extension Dummy {
    static func words(_ n: Int, _ page: Int) -> String { (0..<n).map { ["Lorem", "ipsum", "dolor", "sit", "amet", "sed", "do", "eiusmod", "tempor", "incididunt"][($0 * 7 + page * 3) % 10] }.joined(separator: " ") }

    public static func pdf(_ path: String, pages: Int, password: String? = nil, wide: Bool = false) {
        var box = wide ? CGRect(x: 0, y: 0, width: 960, height: 540) : CGRect(x: 0, y: 0, width: 595, height: 842)
        let c = CGContext(URL(fileURLWithPath: path) as CFURL, mediaBox: &box, password.map { [kCGPDFContextUserPassword: $0, kCGPDFContextOwnerPassword: $0 + "owner"] as CFDictionary })!
        for p in 1...pages {
            c.beginPDFPage(nil); NSGraphicsContext.current = NSGraphicsContext(cgContext: c, flipped: false)
            c.setFillColor(CGColor(red: Double(p % 3) * 0.4, green: 0.5, blue: 0.8, alpha: 1)); c.fill(CGRect(x: 40, y: box.height - 60, width: box.width - 80, height: 14))
            NSAttributedString(string: "Page \(p) of \(pages)", attributes: [.font: NSFont.boldSystemFont(ofSize: 34), .foregroundColor: NSColor.black]).draw(at: CGPoint(x: 40, y: box.height - 120))
            NSAttributedString(string: words(220, p), attributes: [.font: NSFont.systemFont(ofSize: 14), .foregroundColor: NSColor.black]).draw(in: CGRect(x: 40, y: 60, width: box.width - 80, height: box.height - 200)); NSGraphicsContext.current = nil; c.endPDFPage()
        }
        c.closePDF()
    }

    /// Word: .docx or .doc by the name.
    public static func word(_ path: String, parts: Int) throws {
        let s = NSMutableAttributedString()
        for p in 1...parts {
            s.append(NSAttributedString(string: "Part \(p) of \(parts)\n", attributes: [.font: NSFont.boldSystemFont(ofSize: 26)])); s.append(NSAttributedString(string: words(260, p) + "\n\n", attributes: [.font: NSFont(name: "Helvetica", size: 13)!]))
        }
        try s.data(from: NSRange(location: 0, length: s.length), documentAttributes: [.documentType: path.hasSuffix(".doc") ? NSAttributedString.DocumentType.docFormat : .officeOpenXML]).write(to: URL(fileURLWithPath: path))
    }

    /// PowerPoint, .pptx only: written part by part, as nothing on a Mac makes one.
    public static func slides(_ path: String, _ n: Int) throws {
        let fm = FileManager.default, dir = NSTemporaryDirectory() + "pptx-" + UUID().uuidString; defer { try? fm.removeItem(atPath: dir) }
        let head = #"<?xml version="1.0" encoding="UTF-8" standalone="yes"?>"# + "\n", ns = #"xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main""#
        let rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/", ct = "application/vnd.openxmlformats-officedocument.presentationml."
        func put(_ name: String, _ s: String) throws { let p = dir + "/" + name; try fm.createDirectory(atPath: (p as NSString).deletingLastPathComponent, withIntermediateDirectories: true); try (head + s).write(toFile: p, atomically: true, encoding: .utf8) }
        func rels(_ l: [(String, String)]) -> String { #"<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">"# + l.enumerated().map { #"<Relationship Id="rId\#($0 + 1)" Type="\#(rel)\#($1.0)" Target="\#($1.1)"/>"# }.joined() + "</Relationships>" }
        let empty = #"<p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/><a:chOff x="0" y="0"/><a:chExt cx="0" cy="0"/></a:xfrm></p:grpSpPr>"#
        func box(_ id: Int, _ y: Int, _ h: Int, _ size: Int, _ text: String) -> String { #"<p:sp><p:nvSpPr><p:cNvPr id="\#(id)" name="Text \#(id)"/><p:cNvSpPr txBox="1"/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x="600000" y="\#(y)"/><a:ext cx="10900000" cy="\#(h)"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></p:spPr><p:txBody><a:bodyPr wrap="square"/><a:lstStyle/><a:p><a:r><a:rPr lang="en-US" sz="\#(size)"><a:solidFill><a:srgbClr val="203040"/></a:solidFill></a:rPr><a:t>\#(text)</a:t></a:r></a:p></p:txBody></p:sp>"# }
        try put("[Content_Types].xml", #"<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/ppt/presentation.xml" ContentType="\#(ct)presentation.main+xml"/><Override PartName="/ppt/slideMasters/slideMaster1.xml" ContentType="\#(ct)slideMaster+xml"/><Override PartName="/ppt/slideLayouts/slideLayout1.xml" ContentType="\#(ct)slideLayout+xml"/><Override PartName="/ppt/theme/theme1.xml" ContentType="application/vnd.openxmlformats-officedocument.theme+xml"/>"# + (1...n).map { #"<Override PartName="/ppt/slides/slide\#($0).xml" ContentType="\#(ct)slide+xml"/>"# }.joined() + "</Types>")
        try put("_rels/.rels", rels([("officeDocument", "ppt/presentation.xml")]))
        try put("ppt/presentation.xml", "<p:presentation \(ns)>" + #"<p:sldMasterIdLst><p:sldMasterId id="2147483648" r:id="rId1"/></p:sldMasterIdLst><p:sldIdLst>"# + (1...n).map { #"<p:sldId id="\#(255 + $0)" r:id="rId\#($0 + 1)"/>"# }.joined() + #"</p:sldIdLst><p:sldSz cx="12192000" cy="6858000"/><p:notesSz cx="6858000" cy="9144000"/></p:presentation>"#)
        try put("ppt/_rels/presentation.xml.rels", rels([("slideMaster", "slideMasters/slideMaster1.xml")] + (1...n).map { ("slide", "slides/slide\($0).xml") } + [("theme", "theme/theme1.xml")]))
        try put("ppt/slideMasters/slideMaster1.xml", "<p:sldMaster \(ns)>" + #"<p:cSld><p:bg><p:bgPr><a:solidFill><a:srgbClr val="FFF6E0"/></a:solidFill><a:effectLst/></p:bgPr></p:bg><p:spTree>"# + empty + #"</p:spTree></p:cSld><p:clrMap bg1="lt1" tx1="dk1" bg2="lt2" tx2="dk2" accent1="accent1" accent2="accent2" accent3="accent3" accent4="accent4" accent5="accent5" accent6="accent6" hlink="hlink" folHlink="folHlink"/><p:sldLayoutIdLst><p:sldLayoutId id="2147483649" r:id="rId1"/></p:sldLayoutIdLst></p:sldMaster>"#)
        try put("ppt/slideMasters/_rels/slideMaster1.xml.rels", rels([("slideLayout", "../slideLayouts/slideLayout1.xml"), ("theme", "../theme/theme1.xml")]))
        try put("ppt/slideLayouts/slideLayout1.xml", "<p:sldLayout \(ns)><p:cSld><p:spTree>" + empty + "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>")
        try put("ppt/slideLayouts/_rels/slideLayout1.xml.rels", rels([("slideMaster", "../slideMasters/slideMaster1.xml")]))
        let colors = [("dk1", "000000"), ("lt1", "FFFFFF"), ("dk2", "203040"), ("lt2", "EEEEEE"), ("accent1", "4472C4"), ("accent2", "ED7D31"), ("accent3", "A5A5A5"), ("accent4", "FFC000"), ("accent5", "5B9BD5"), ("accent6", "70AD47"), ("hlink", "0563C1"), ("folHlink", "954F72")].map { #"<a:\#($0.0)><a:srgbClr val="\#($0.1)"/></a:\#($0.0)>"# }.joined(), fill = #"<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>"#, line = #"<a:ln w="6350">\#(fill)</a:ln>"#, effect = "<a:effectStyle><a:effectLst/></a:effectStyle>", font = #"<a:latin typeface="Helvetica"/><a:ea typeface=""/><a:cs typeface=""/>"#
        try put("ppt/theme/theme1.xml", #"<a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="Dummy"><a:themeElements><a:clrScheme name="Dummy">\#(colors)</a:clrScheme><a:fontScheme name="Dummy"><a:majorFont>\#(font)</a:majorFont><a:minorFont>\#(font)</a:minorFont></a:fontScheme><a:fmtScheme name="Dummy"><a:fillStyleLst>\#(fill)\#(fill)\#(fill)</a:fillStyleLst><a:lnStyleLst>\#(line)\#(line)\#(line)</a:lnStyleLst><a:effectStyleLst>\#(effect)\#(effect)\#(effect)</a:effectStyleLst><a:bgFillStyleLst>\#(fill)\#(fill)\#(fill)</a:bgFillStyleLst></a:fmtScheme></a:themeElements></a:theme>"#)
        for k in 1...n {
            try put("ppt/slides/slide\(k).xml", "<p:sld \(ns)><p:cSld><p:spTree>" + empty + box(2, 500000, 1200000, 5400, "Slide \(k) of \(n)") + box(3, 2000000, 3600000, 2400, words(40, k)) + "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sld>")
            try put("ppt/slides/_rels/slide\(k).xml.rels", rels([("slideLayout", "../slideLayouts/slideLayout1.xml")]))
        }
        try? fm.removeItem(atPath: path)      // zip would add to it
        let z = Process(); z.executableURL = URL(fileURLWithPath: "/usr/bin/zip"); z.currentDirectoryURL = URL(fileURLWithPath: dir); z.arguments = ["-q", "-X", "-r", path, "[Content_Types].xml", "_rels", "ppt"]; try z.run(); z.waitUntilExit()
    }

    /// Several pages, a password, damaged ones, and the file Word keeps beside an open document.
    public static func papers(_ dir: String) throws {
        try FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
        pdf(dir + "/report 7 pages.pdf", pages: 7); pdf(dir + "/wide deck.pdf", pages: 3, wide: true); pdf(dir + "/secret.pdf", pages: 2, password: "dummy")
        try word(dir + "/letter.docx", parts: 6); try word(dir + "/old letter.doc", parts: 6); try slides(dir + "/talk.pptx", 5)
        try Data("%PDF-1.4\nnot really".utf8).write(to: URL(fileURLWithPath: dir + "/damaged.pdf")); if let d = FileManager.default.contents(atPath: dir + "/report 7 pages.pdf") { try d.prefix(d.count / 2).write(to: URL(fileURLWithPath: dir + "/damaged, half a download.pdf")) }; try Data("PK\u{3}\u{4} not really".utf8).write(to: URL(fileURLWithPath: dir + "/damaged.docx")); try Data([0xD0, 0xCF, 0x11, 0xE0] + [UInt8](repeating: 7, count: 900)).write(to: URL(fileURLWithPath: dir + "/damaged.ppt")); try Data("PK not".utf8).write(to: URL(fileURLWithPath: dir + "/damaged.pptx"))
        try Data(repeating: 1, count: 162).write(to: URL(fileURLWithPath: dir + "/~$letter.docx"))
    }
}
