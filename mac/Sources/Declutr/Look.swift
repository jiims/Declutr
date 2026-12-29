import AppKit
import SwiftUI

/// Colours and the few building blocks every page is made of.
enum Look {
    static func rgb(_ h: UInt32) -> NSColor { NSColor(srgbRed: CGFloat(h >> 16 & 255) / 255, green: CGFloat(h >> 8 & 255) / 255, blue: CGFloat(h & 255) / 255, alpha: 1) }
    static func both(_ light: UInt32, _ dark: UInt32) -> NSColor { NSColor(name: nil) { $0.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua ? rgb(dark) : rgb(light) } }
    static let windowBack = both(0xFFFFFF, 0x1B1C20)
    static let back = Color(nsColor: windowBack), panel = Color(nsColor: both(0xF0F0F3, 0x2C2D33)), text = Color(nsColor: both(0x17181C, 0xF5F5F7)), soft = Color(nsColor: both(0x5C5E68, 0xA9ABB5))
    static let strong = Color(nsColor: both(0x17181C, 0xF5F5F7)), onStrong = Color(nsColor: both(0xFFFFFF, 0x17181C)), hair = Color(nsColor: both(0xDCDDE3, 0x43454D))
    // Chart colours, checked for colour-blind readers in both looks.
    static let markBin = Color(nsColor: both(0xD6456B, 0xE8678A)), markMove = Color(nsColor: both(0xB8740F, 0xC98A2B)), markLater = Color(nsColor: both(0x7A5BD0, 0x9A7FE8)), markKeep = Color(nsColor: both(0x1F8F5F, 0x3DA876)), markOne = Color(nsColor: both(0x2F7FD1, 0x4F97E3))
    // Tiles stay pastel in the dark too, always with dark text on them.
    static let ink = Color(nsColor: rgb(0x17181C)), inkSoft = Color(nsColor: rgb(0x4A4C55)), white = Color.white
    static let yellow = Color(nsColor: rgb(0xFFE08A)), blue = Color(nsColor: rgb(0xBFE0F7)), lilac = Color(nsColor: rgb(0xD9CCF8)), pink = Color(nsColor: rgb(0xF9C0CD)), green = Color(nsColor: rgb(0xB9E8CA)), peach = Color(nsColor: rgb(0xFFD0B0))

    /// Host Grotesk travels inside the app.
    static func loadLetters() {
        for name in ["HostGrotesk-Medium", "HostGrotesk-Bold"] { if let u = Bundle.main.url(forResource: name, withExtension: "ttf") { CTFontManagerRegisterFontsForURL(u as CFURL, .process, nil) } }
        haveLetters = NSFont(name: "HostGrotesk-Medium", size: 12) != nil
    }
    private(set) static var haveLetters = false
    static func font(_ size: CGFloat, _ bold: Bool = false) -> Font { haveLetters ? .custom(bold ? "HostGrotesk-Bold" : "HostGrotesk-Medium", fixedSize: size) : .system(size: size, weight: bold ? .bold : .medium) }
}

/// One line of text that ends in dots when there is no room for it.
func T(_ s: String, _ size: CGFloat, _ color: Color = Look.text, bold: Bool = false) -> some View { Text(verbatim: s).font(Look.font(size, bold)).foregroundStyle(color).lineLimit(1).truncationMode(.tail) }
/// Text that goes on to the next line.
func W(_ s: String, _ size: CGFloat, _ color: Color = Look.text, bold: Bool = false) -> some View { Text(verbatim: s).font(Look.font(size, bold)).foregroundStyle(color).fixedSize(horizontal: false, vertical: true) }

struct Pressable: ButtonStyle {
    let back: Color, radius: CGFloat, pad: EdgeInsets; var fill = false
    struct Face: View {
        let c: Configuration, s: Pressable; @State private var over = false; @Environment(\.isEnabled) private var on
        var body: some View {
            c.label.padding(s.pad).frame(maxWidth: s.fill ? .infinity : nil, maxHeight: s.fill ? .infinity : nil, alignment: s.fill ? .leading : .center)
                .background(s.back, in: RoundedRectangle(cornerRadius: s.radius)).contentShape(RoundedRectangle(cornerRadius: s.radius))
                .opacity(!on ? 0.4 : c.isPressed ? 0.7 : over ? 0.86 : 1).onHover { over = $0 }
        }
    }
    func makeBody(configuration: Configuration) -> some View { Face(c: configuration, s: self) }
}
extension View {
    func pressable(_ back: Color, _ radius: CGFloat = 20, h: CGFloat = 20, v: CGFloat = 11, fill: Bool = false) -> some View { buttonStyle(Pressable(back: back, radius: radius, pad: EdgeInsets(top: v, leading: h, bottom: v, trailing: h), fill: fill)) }
}
/// A rounded button with words on it.
struct Btn: View {
    let s: String; var back = Look.panel, ink = Look.text, size: CGFloat = 14, radius: CGFloat = 20, h: CGFloat = 20, v: CGFloat = 11, width: CGFloat?; let go: () -> Void
    init(_ s: String, _ back: Color = Look.panel, _ ink: Color = Look.text, size: CGFloat = 14, radius: CGFloat = 20, h: CGFloat = 20, v: CGFloat = 11, width: CGFloat? = nil, go: @escaping () -> Void) { self.s = s; self.back = back; self.ink = ink; self.size = size; self.radius = radius; self.h = h; self.v = v; self.width = width; self.go = go }
    var body: some View { Button(action: go) { T(s, size, ink, bold: true).frame(width: width) }.pressable(back, radius, h: h, v: v).fixedSize() }
}
func Bold(_ s: String, go: @escaping () -> Void) -> Btn { Btn(s, Look.strong, Look.onStrong, size: 15, radius: 24, h: 26, v: 12, go: go) }
func Quiet(_ s: String, go: @escaping () -> Void) -> Btn { Btn(s, go: go) }

/// The drawn icons, as in the Windows app: lines in a 24 by 24 square.
struct Icon: Shape {
    enum Name { case back, gear, bin, check, save, undo, move, picture }
    let name: Name
    func path(in r: CGRect) -> Path {
        var p = Path()
        func line(_ a: CGFloat...) { p.move(to: CGPoint(x: a[0], y: a[1])); for k in stride(from: 2, to: a.count, by: 2) { p.addLine(to: CGPoint(x: a[k], y: a[k + 1])) } }
        switch name {
        case .back: line(14, 4, 6, 12, 14, 20)
        case .gear: line(4, 7, 13, 7); line(19, 7, 20, 7); line(4, 17, 5, 17); line(11, 17, 20, 17); p.addEllipse(in: CGRect(x: 13, y: 4, width: 6, height: 6)); p.addEllipse(in: CGRect(x: 5, y: 14, width: 6, height: 6))
        case .bin: line(4, 7, 20, 7); line(9, 7, 9, 4, 15, 4, 15, 7); line(6, 7, 7, 20, 17, 20, 18, 7); line(10, 11, 10, 16); line(14, 11, 14, 16)
        case .check: line(5, 13, 10, 18, 20, 6)
        case .save: line(7, 4, 17, 4, 17, 20, 12, 16, 7, 20); p.closeSubpath()
        case .undo: line(8, 5, 4, 9, 8, 13); line(4, 9, 14, 9); p.addArc(center: CGPoint(x: 14, y: 14), radius: 5, startAngle: .degrees(-90), endAngle: .degrees(90), clockwise: false); p.addLine(to: CGPoint(x: 9, y: 19))
        case .move: line(3, 6, 9, 6, 11, 8, 21, 8, 21, 19, 3, 19); p.closeSubpath(); line(9, 13.5, 15, 13.5); line(12.5, 11, 15, 13.5, 12.5, 16)
        case .picture: p.addRect(CGRect(x: 3, y: 4, width: 18, height: 16)); line(3, 16, 9, 10, 15, 16, 18, 13, 21, 16)
        }
        let b = p.boundingRect, k = min(r.width / b.width, r.height / b.height)
        return p.applying(CGAffineTransform(translationX: r.midX - b.midX * k, y: r.midY - b.midY * k).scaledBy(x: k, y: k))
    }
}
func Drawn(_ n: Icon.Name, _ size: CGFloat, _ color: Color = Look.text) -> some View { Icon(name: n).stroke(color, style: StrokeStyle(lineWidth: size / 9, lineCap: .round, lineJoin: .round)).frame(width: size, height: size) }
struct RoundButton: View {
    let icon: Icon.Name, says: String, go: () -> Void
    var body: some View { Button(action: go) { Drawn(icon, 18).frame(width: 47, height: 47) }.pressable(Look.panel, 24, h: 0, v: 0).help(says).accessibilityLabel(says) }
}

/// A slider that goes where you click, and can be dragged from there. From 0 to 1.
struct Slide: View {
    let value: Double, says: String; var moved: (Double) -> Void, done: () -> Void = {}
    var body: some View {
        GeometryReader { g in
            let long = max(1, g.size.width - 14)
            ZStack(alignment: .leading) {
                Capsule().fill(Look.hair).frame(height: 5).padding(.horizontal, 7)
                Capsule().fill(Look.soft).frame(width: max(0, long * value), height: 5).padding(.leading, 7)
                Circle().fill(Look.strong).frame(width: 14, height: 14).offset(x: long * value)
            }.frame(maxHeight: .infinity).contentShape(Rectangle())
                .gesture(DragGesture(minimumDistance: 0).onChanged { moved(min(1, max(0, ($0.location.x - 7) / long))) }.onEnded { _ in done() })
        }.frame(height: 24).accessibilityElement().accessibilityLabel(says).accessibilityValue("\(Int(value * 100))%").accessibilityAdjustableAction { moved(min(1, max(0, value + ($0 == .increment ? 0.05 : -0.05)))); done() }
    }
}

/// A few choices side by side, with the one in use filled in.
struct Options: View {
    let names: [String], chosen: Int; var back = Look.panel; let pick: (Int) -> Void
    var body: some View {
        HStack(spacing: 6) { ForEach(names.indices, id: \.self) { n in Btn(names[n], n == chosen ? Look.strong : back, n == chosen ? Look.onStrong : Look.text, h: 16, v: 9) { if n != chosen { pick(n) } }.accessibilityAddTraits(n == chosen ? .isSelected : []) } }
    }
}
struct Badge: View { let s: String, back: Color, ink: Color; var body: some View { T(s, 11, ink, bold: true).padding(.horizontal, 7).padding(.vertical, 2).background(back, in: RoundedRectangle(cornerRadius: 8)).fixedSize() } }
