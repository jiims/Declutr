import Foundation
import ImageIO

/// Reads photos. Only ever reads.
public enum Photo {
    private static let raw: Set<String> = ["dng", "cr2", "cr3", "nef", "arw", "orf", "rw2", "raf"]
    /// The photo the right way up, with its long side this many pixels at most.
    public static func small(_ path: String, _ size: Int) -> CGImage? {
        guard let s = CGImageSourceCreateWithURL(URL(fileURLWithPath: path) as CFURL, [kCGImageSourceShouldCache: false] as CFDictionary), CGImageSourceGetCount(s) > 0 else { return nil }
        // Developing a camera raw file takes long, and the camera put a good picture inside.
        func get(_ make: CFString) -> CGImage? { CGImageSourceCreateThumbnailAtIndex(s, 0, [make: true, kCGImageSourceCreateThumbnailWithTransform: true, kCGImageSourceThumbnailMaxPixelSize: size, kCGImageSourceShouldCacheImmediately: true] as CFDictionary) }
        if raw.contains((path as NSString).pathExtension.lowercased()), let p = get(kCGImageSourceCreateThumbnailFromImageIfAbsent), max(p.width, p.height) >= min(size, 1000) { return p }
        return get(kCGImageSourceCreateThumbnailFromImageAlways)
    }
    /// How big the photo really is, the right way up.
    public static func pixels(_ path: String) -> (w: Int, h: Int)? {
        guard let s = CGImageSourceCreateWithURL(URL(fileURLWithPath: path) as CFURL, nil), let p = CGImageSourceCopyPropertiesAtIndex(s, 0, nil) as? [CFString: Any], let w = p[kCGImagePropertyPixelWidth] as? Int, let h = p[kCGImagePropertyPixelHeight] as? Int else { return nil }
        return (p[kCGImagePropertyOrientation] as? Int ?? 1) > 4 ? (h, w) : (w, h)
    }
}
