import Dummies
import Foundation

// make-dummies <new folder>: a folder of dummy files to try the app on.
let root = CommandLine.arguments[1]; precondition(!FileManager.default.fileExists(atPath: root), "The folder has to be a new one")
func p(_ s: String) -> String { root + "/" + s }
Dummy.write(Dummy.scene(1, 3000, 2000), p("Trips/IMG_20230412_1.jpg"), quality: 0.97)
Dummy.write(Dummy.scene(2, 1200, 1800), p("Trips/image_01_24122025.heic")); Dummy.write(Dummy.scene(3), p("Trips/turned.jpg"), turn: 6); Dummy.write(Dummy.scene(4, 2400, 1600), p("Trips/lake.png"))
Dummy.write(Dummy.scene(8, 1080, 1920), p("Phone/Screenshot 2024-05-06.png")); Dummy.write(Dummy.scene(9, 900, 900), p("Phone/Ünïcode ñame 写真.tiff")); Dummy.write(Dummy.scene(10, 90, 60), p("Phone/tiny.png")); Dummy.gif(p("Phone/moving.gif"))
let base = Dummy.scene(5, 1300, 900)
for (n, r) in [CGRect(x: 40, y: 30, width: 1200, height: 800), CGRect(x: 48, y: 34, width: 1200, height: 800), CGRect(x: 36, y: 40, width: 1200, height: 800)].enumerated() { Dummy.write(base.cropping(to: r)!, p("Burst/burst \(n + 1).jpg"), quality: [0.6, 0.95, 0.8][n]) }
Dummy.write(Dummy.scene(6, 1200, 800), p("Burst/another scene.jpg"))
for f in ["Broken/broken.jpg", "Broken/broken.mp4"] { try FileManager.default.createDirectory(atPath: p("Broken"), withIntermediateDirectories: true); try Data(String(repeating: "nothing to see ", count: 500).utf8).write(to: URL(fileURLWithPath: p(f))) }
try FileManager.default.createDirectory(atPath: p("Copies"), withIntermediateDirectories: true); for n in ["copy A.jpg", "copy B.jpg"] { try FileManager.default.copyItem(atPath: p("Trips/IMG_20230412_1.jpg"), toPath: p("Copies/" + n)) }
Dummy.write(Dummy.scene(77), p("Fake.photoslibrary/originals/never shown.jpg"))
try await Dummy.video(p("Clips/wide clip.mp4")); try await Dummy.video(p("Clips/hevc clip.mov"), codec: .hevc); try await Dummy.video(p("Clips/phone turned.mov"), turned: true); try await Dummy.video(p("Clips/no sound.mp4"), seconds: 3, sound: false)
try await Dummy.video(p("Clips/big noisy.mp4"), w: 1920, h: 1080, seconds: 12, rate: 60_000_000, noise: true)
let shot = Dummy.scene(31, 1800, 1200); Dummy.write(shot, p("Went wrong/fine.jpg")); Dummy.write(Dummy.blur(Dummy.scene(32, 1800, 1200), 6), p("Went wrong/soft.jpg")); Dummy.write(Dummy.shake(Dummy.scene(33, 1800, 1200), 12), p("Went wrong/shaken.jpg")); Dummy.write(Dummy.light(Dummy.scene(34, 1800, 1200), 0.07), p("Went wrong/black.jpg")); Dummy.write(Dummy.night(35), p("Went wrong/night.jpg")); Dummy.write(Dummy.portrait(36), p("Went wrong/portrait.jpg"))
try Dummy.papers(p("Papers"))
print("made", root)
