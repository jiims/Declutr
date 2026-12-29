import Dummies
import Foundation
import Testing
@testable import DeclutrCore

@Suite struct Papers {
    let y = Yard()
    @Test func areFoundButNotWordsOwnTemporaryFiles() throws {
        try Dummy.papers(y.root); let i = y.scan(Store(dir: y.data)); #expect(i.count == 11); #expect(i.allSatisfy { $0.document }); #expect(!i.contains { $0.name.hasPrefix("~$") })
        #expect(Set(i.map { Media.badge($0.path) }) == ["PDF", "Word", "PPT"])
    }
    @Test func slidesAreCounted() throws { let p = y.root + "/a.pptx"; try Dummy.slides(p, 12); #expect(Office.slides(p) == 12); let b = y.make("b.pptx", "PK not"); #expect(Office.slides(b) == nil) }
    @Test func theReasonIsPlain() throws {
        #expect(Office.whyNot(y.make("a.docx", "nothing")).contains("damaged")); #expect(Office.whyNot(y.make("empty.pptx", "")).contains("damaged"))
        // What Office makes when a password is set: the old kind of file with the new one locked up inside.
        var d = Data([0xD0, 0xCF, 0x11, 0xE0]) + Data(count: 1200); d += Data("EncryptedPackage".utf8.flatMap { [$0, 0] }); let p = y.root + "/locked.docx"; try d.write(to: URL(fileURLWithPath: p)); #expect(Office.whyNot(p).contains("password"))
        var o = Data([0xD0, 0xCF, 0x11, 0xE0]) + Data(count: 2000); o[512] = 0xEC; o[513] = 0xA5; o[523] = 1; let q = y.root + "/old.doc"; try o.write(to: URL(fileURLWithPath: q)); #expect(Office.whyNot(q).contains("password")); o[523] = 0; try o.write(to: URL(fileURLWithPath: q)); #expect(!Office.whyNot(q).contains("password"))
    }
}
