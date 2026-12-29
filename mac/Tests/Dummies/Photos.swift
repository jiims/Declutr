import AppKit
import CoreImage

/// Dummy photos that went right or wrong, for the check that finds blurry and dark ones.
extension Dummy {
    static let ci = CIContext(options: [.workingColorSpace: CGColorSpace(name: CGColorSpace.sRGB)!])
    static func filter(_ i: CGImage, _ name: String, _ set: [String: Any]) -> CGImage { let c = CIImage(cgImage: i); let f = CIFilter(name: name, parameters: set)!; f.setValue(c.clampedToExtent(), forKey: kCIInputImageKey); return ci.createCGImage(f.outputImage!, from: c.extent)! }
    /// Blurred all over. `by` is in dots of a photo 1024 wide.
    public static func blur(_ i: CGImage, _ by: Double) -> CGImage { filter(i, "CIGaussianBlur", [kCIInputRadiusKey: by * Double(max(i.width, i.height)) / 1024]) }
    public static func shake(_ i: CGImage, _ by: Double) -> CGImage { filter(i, "CIMotionBlur", [kCIInputRadiusKey: by * Double(max(i.width, i.height)) / 1024, kCIInputAngleKey: 0]) }
    public static func light(_ i: CGImage, _ by: Double) -> CGImage { let c = CIImage(cgImage: i); return ci.createCGImage(c.applyingFilter("CIColorMatrix", parameters: ["inputRVector": CIVector(x: by, y: 0, z: 0), "inputGVector": CIVector(x: 0, y: by, z: 0), "inputBVector": CIVector(x: 0, y: 0, z: by)]), from: c.extent)! }
    /// The grain of a camera.
    public static func grain(_ i: CGImage, _ by: Int) -> CGImage {
        var d = Dice(i.width + by); let c = CGContext(data: nil, width: i.width, height: i.height, bitsPerComponent: 8, bytesPerRow: i.width * 4, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.noneSkipFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)!
        c.draw(i, in: CGRect(x: 0, y: 0, width: i.width, height: i.height)); let p = c.data!.assumingMemoryBound(to: UInt8.self); for k in 0..<(i.width * i.height * 4) { p[k] = UInt8(max(0, min(255, Int(p[k]) + Int(d.next() % UInt64(by * 2 + 1)) - by))) }; return c.makeImage()!
    }
    /// Something sharp in the middle, in front of a soft background.
    public static func portrait(_ n: Int) -> CGImage {
        let b = blur(scene(n, 2400, 1600), 14), f = scene(n + 50, 2400, 1600); return draw(2400, 1600) { c in c.draw(b, in: CGRect(x: 0, y: 0, width: 2400, height: 1600)); c.addEllipse(in: CGRect(x: 900, y: 350, width: 600, height: 850)); c.clip(); c.draw(f, in: CGRect(x: 0, y: 0, width: 2400, height: 1600)) }
    }
    /// A dark street with lamps.
    public static func night(_ n: Int) -> CGImage {
        var d = Dice(n + 99); return draw(2400, 1600) { c in c.draw(light(scene(n, 2400, 1600), 0.07), in: CGRect(x: 0, y: 0, width: 2400, height: 1600)); for _ in 0..<14 { c.setFillColor(red: 1, green: 0.9, blue: 0.6, alpha: 1); let s = CGFloat.random(in: 12...40, using: &d); c.fillEllipse(in: CGRect(x: .random(in: 0...2350, using: &d), y: .random(in: 700...1500, using: &d), width: s, height: s)) } }
    }
}
