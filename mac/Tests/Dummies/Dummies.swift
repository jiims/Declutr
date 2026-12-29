import AppKit
import AVFoundation
import ImageIO
import UniformTypeIdentifiers

/// Draws dummy photos, GIFs and videos.
public enum Dummy {
    public struct Dice: RandomNumberGenerator { var s: UInt64; public init(_ n: Int) { s = UInt64(n) &* 0x9E37_79B9_7F4A_7C15 | 1 }; public mutating func next() -> UInt64 { s ^= s << 13; s ^= s >> 7; s ^= s << 17; return s } }

    public static func draw(_ w: Int, _ h: Int, _ f: (CGContext) -> Void) -> CGImage {
        let c = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)!
        f(c); return c.makeImage()!
    }
    /// A made-up scene of shapes. The same number gives the same scene.
    public static func scene(_ n: Int, _ w: Int = 1600, _ h: Int = 1100) -> CGImage {
        var d = Dice(n + 7); func r(_ a: CGFloat, _ b: CGFloat) -> CGFloat { CGFloat.random(in: a...b, using: &d) }
        return draw(w, h) { c in
            c.setFillColor(red: r(0.3, 0.8), green: r(0.3, 0.8), blue: r(0.3, 0.8), alpha: 1); c.fill(CGRect(x: 0, y: 0, width: w, height: h))
            for k in 0..<60 { let s = r(40, 340), b = CGRect(x: r(-50, CGFloat(w)), y: r(-50, CGFloat(h)), width: s, height: s * r(0.5, 1.5)); c.setFillColor(red: r(0, 1), green: r(0, 1), blue: r(0, 1), alpha: 1); k % 2 == 0 ? c.fillEllipse(in: b) : c.fill(b) }
        }
    }
    public static func write(_ i: CGImage, _ path: String, quality: Double = 0.9, turn: Int = 1) {
        folder(path); let type = UTType(filenameExtension: (path as NSString).pathExtension)!
        let d = CGImageDestinationCreateWithURL(URL(fileURLWithPath: path) as CFURL, type.identifier as CFString, 1, nil)!
        CGImageDestinationAddImage(d, i, [kCGImageDestinationLossyCompressionQuality: quality, kCGImagePropertyOrientation: turn] as CFDictionary); precondition(CGImageDestinationFinalize(d), path)
    }
    public static func gif(_ path: String) {
        folder(path); let d = CGImageDestinationCreateWithURL(URL(fileURLWithPath: path) as CFURL, UTType.gif.identifier as CFString, 12, nil)!
        CGImageDestinationSetProperties(d, [kCGImagePropertyGIFDictionary: [kCGImagePropertyGIFLoopCount: 0]] as CFDictionary)
        for n in 0..<12 { let i = draw(640, 400) { c in c.setFillColor(red: 0.2, green: 0.3, blue: 0.6, alpha: 1); c.fill(CGRect(x: 0, y: 0, width: 640, height: 400)); c.setFillColor(red: 1, green: 0.8, blue: 0.3, alpha: 1); c.fillEllipse(in: CGRect(x: 20 + n * 45, y: 150, width: 100, height: 100)) }; CGImageDestinationAddImage(d, i, [kCGImagePropertyGIFDictionary: [kCGImagePropertyGIFDelayTime: 0.1]] as CFDictionary) }
        precondition(CGImageDestinationFinalize(d))
    }
    static func folder(_ p: String) { try! FileManager.default.createDirectory(atPath: (p as NSString).deletingLastPathComponent, withIntermediateDirectories: true) }

    /// A video with a moving block, a clock bar and a tone.
    public static func video(_ path: String, w: Int = 1280, h: Int = 720, seconds: Double = 6, fps: Int = 30, codec: AVVideoCodecType = .h264, rate: Int = 6_000_000, sound: Bool = true, sounds: Int = 1, turned: Bool = false, noise: Bool = false, keys: Int = 30, hdr: Bool = false, about: Bool = false) async throws {
        folder(path); try? FileManager.default.removeItem(atPath: path)
        let o = try AVAssetWriter(outputURL: URL(fileURLWithPath: path), fileType: path.hasSuffix("mov") ? .mov : .mp4)
        var set: [String: Any] = [AVVideoCodecKey: codec, AVVideoWidthKey: w, AVVideoHeightKey: h, AVVideoCompressionPropertiesKey: [AVVideoAverageBitRateKey: rate, AVVideoMaxKeyFrameIntervalKey: keys]]
        if hdr { set[AVVideoColorPropertiesKey] = [AVVideoColorPrimariesKey: AVVideoColorPrimaries_ITU_R_2020, AVVideoTransferFunctionKey: AVVideoTransferFunction_ITU_R_2100_HLG, AVVideoYCbCrMatrixKey: AVVideoYCbCrMatrix_ITU_R_2020]; set[AVVideoCompressionPropertiesKey] = [AVVideoAverageBitRateKey: rate, AVVideoProfileLevelKey: "HEVC_Main10_AutoLevel"] }
        let v = AVAssetWriterInput(mediaType: .video, outputSettings: set), format = hdr ? kCVPixelFormatType_420YpCbCr10BiPlanarVideoRange : kCVPixelFormatType_32BGRA
        v.expectsMediaDataInRealTime = false; if turned { v.transform = CGAffineTransform(rotationAngle: .pi / 2).concatenating(CGAffineTransform(translationX: CGFloat(h), y: 0)) }
        let a = AVAssetWriterInputPixelBufferAdaptor(assetWriterInput: v, sourcePixelBufferAttributes: [kCVPixelBufferPixelFormatTypeKey as String: format, kCVPixelBufferWidthKey as String: w, kCVPixelBufferHeightKey as String: h]); o.add(v)
        let s = (0..<(sound ? sounds : 0)).map { _ in AVAssetWriterInput(mediaType: .audio, outputSettings: [AVFormatIDKey: kAudioFormatMPEG4AAC, AVSampleRateKey: 44100, AVNumberOfChannelsKey: 2, AVEncoderBitRateKey: 128_000]) }; for x in s { x.expectsMediaDataInRealTime = false; if s.count > 1 { x.marksOutputTrackAsEnabled = x === s[0] }; o.add(x) }
        if about { let d = AVMutableMetadataItem(), l = AVMutableMetadataItem(); d.identifier = .quickTimeMetadataCreationDate; d.value = "2021-07-03T10:20:30+0200" as NSString; l.identifier = .quickTimeMetadataLocationISO6709; l.value = "+50.0000+004.0000/" as NSString; o.metadata = [d, l] }
        o.startWriting(); o.startSession(atSourceTime: .zero); var d = Dice(3); let grain = (0..<(1 << 20)).map { _ in UInt8.random(in: 96...160, using: &d) }
        let all = Int(seconds * Double(fps)); var heard = [Int](repeating: 0, count: s.count)
        // Whichever track is ready gets its next part. In strict turns the two can end up waiting for each other.
        func speak() -> Bool { var did = false; for (k, x) in s.enumerated() where Double(heard[k]) / 44100 < seconds && x.isReadyForMoreMediaData { x.append(tone(heard[k], 4410)); heard[k] += 4410; if Double(heard[k]) / 44100 >= seconds { x.markAsFinished() }; did = true }; return did }
        for n in 0..<all {
            while !v.isReadyForMoreMediaData { if o.status == .failed { throw o.error! }; if !speak() { try await Task.sleep(for: .milliseconds(2)) } }
            var pb: CVPixelBuffer?; CVPixelBufferPoolCreatePixelBuffer(nil, a.pixelBufferPool!, &pb); CVPixelBufferLockBaseAddress(pb!, [])
            if hdr { for p in 0..<2 { let base = CVPixelBufferGetBaseAddressOfPlane(pb!, p)!.assumingMemoryBound(to: UInt16.self), len = CVPixelBufferGetBytesPerRowOfPlane(pb!, p) * CVPixelBufferGetHeightOfPlane(pb!, p) / 2; for k in 0..<len { base[k] = UInt16(p == 0 ? 300 + (k + n * 7) % 400 : 512) << 6 } } }
            else {
                let base = CVPixelBufferGetBaseAddress(pb!)!, row = CVPixelBufferGetBytesPerRow(pb!)
                let c = CGContext(data: base, width: w, height: h, bitsPerComponent: 8, bytesPerRow: row, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)!
                if noise { grain.withUnsafeBytes { g in for y in 0..<h { memcpy(base + y * row, g.baseAddress! + (y * 7919 + n * 104_729) % (grain.count - w * 4 - 1), w * 4) } } } else { c.setFillColor(red: 0.15, green: 0.35, blue: 0.5, alpha: 1); c.fill(CGRect(x: 0, y: 0, width: w, height: h)) }
                c.setFillColor(red: 1, green: 0.85, blue: 0.4, alpha: 1); c.fill(CGRect(x: 0, y: h - h / 12, width: w * (n + 1) / all, height: h / 12)); c.setFillColor(red: 0.95, green: 0.5, blue: 0.55, alpha: 1); c.fill(CGRect(x: (n * w / 90) % w, y: h / 3, width: h / 4, height: h / 4))
            }
            CVPixelBufferUnlockBaseAddress(pb!, []); a.append(pb!, withPresentationTime: CMTime(value: CMTimeValue(n), timescale: CMTimeScale(fps)))
        }
        v.markAsFinished(); while heard.contains(where: { Double($0) / 44100 < seconds }) { if o.status == .failed { throw o.error! }; if !speak() { try await Task.sleep(for: .milliseconds(2)) } }; o.endSession(atSourceTime: CMTime(seconds: seconds, preferredTimescale: 600)); await o.finishWriting(); if o.status != .completed { throw o.error ?? CocoaError(.fileWriteUnknown) }
    }
    static func tone(_ at: Int, _ n: Int) -> CMSampleBuffer {
        var d = AudioStreamBasicDescription(mSampleRate: 44100, mFormatID: kAudioFormatLinearPCM, mFormatFlags: kAudioFormatFlagIsSignedInteger | kAudioFormatFlagIsPacked, mBytesPerPacket: 4, mFramesPerPacket: 1, mBytesPerFrame: 4, mChannelsPerFrame: 2, mBitsPerChannel: 16, mReserved: 0), f: CMAudioFormatDescription?, b: CMBlockBuffer?, s: CMSampleBuffer?
        CMAudioFormatDescriptionCreate(allocator: nil, asbd: &d, layoutSize: 0, layout: nil, magicCookieSize: 0, magicCookie: nil, extensions: nil, formatDescriptionOut: &f)
        let x = (0..<n * 2).map { Int16(3000 * sin(Double(at + $0 / 2) * 440 * 2 * .pi / 44100)) }
        CMBlockBufferCreateWithMemoryBlock(allocator: nil, memoryBlock: nil, blockLength: n * 4, blockAllocator: nil, customBlockSource: nil, offsetToData: 0, dataLength: n * 4, flags: 0, blockBufferOut: &b); x.withUnsafeBytes { _ = CMBlockBufferReplaceDataBytes(with: $0.baseAddress!, blockBuffer: b!, offsetIntoDestination: 0, dataLength: n * 4) }
        CMAudioSampleBufferCreateReadyWithPacketDescriptions(allocator: nil, dataBuffer: b!, formatDescription: f!, sampleCount: n, presentationTimeStamp: CMTime(value: CMTimeValue(at), timescale: 44100), packetDescriptions: nil, sampleBufferOut: &s); return s!
    }
}
