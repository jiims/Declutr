"""Makes dummy photos and videos for the tests. Needs Pillow and ffmpeg. Usage: make_dummies.py <new folder>"""
import os, subprocess, sys, shutil, random
from PIL import Image, ImageDraw
root = sys.argv[1]; os.makedirs(root)
def p(*a):
    f = os.path.join(root, *a); os.makedirs(os.path.dirname(f), exist_ok=True); return f
def pic(f, w, h, col, text, **k):
    im = Image.new("RGB", (w, h), col); d = ImageDraw.Draw(im); d.rectangle((0, 0, w, h // 8), fill="white"); d.text((w // 20, h // 40), text + " TOP", fill="black", font_size=h // 14)
    for i in range(0, w, 40): d.line((i, h, w - i, h // 3), fill="white")
    im.save(f, **k)
pic(p("Trips", "IMG_20230412_1.jpg"), 3000, 2000, "#4477aa", "wide", quality=95)
pic(p("Trips", "image_01_24122025.jpg"), 1200, 1800, "#aa7744", "tall")
ex = Image.Exif(); ex[274] = 6
im = Image.new("RGB", (1600, 1000), "#338855"); d = ImageDraw.Draw(im); d.rectangle((0, 0, 125, 1000), fill="white")   # white band must end up on top... after a 90 degree turn
im.save(p("Trips", "turned.jpg"), exif=ex)
pic(p("Phone", "Screenshot 2024-05-06.png"), 1080, 1920, "#222233", "screenshot")
pic(p("Phone", "Ünïcode ñame 写真.webp"), 900, 900, "#883388", "webp")
pic(p("Phone", "tiny.gif"), 90, 60, "#ff0000", "gif")
frames = [Image.new("RGB", (640, 400), c) for c in ("#ff0000", "#00ff00", "#0000ff")]
for n, f in enumerate(frames): ImageDraw.Draw(f).rectangle((n * 200 + 20, 20, n * 200 + 180, 120), fill="white")
frames[0].save(p("Phone", "moving.gif"), save_all=True, append_images=frames[1:], duration=150, loop=0)
pic(p("Phone", "read only.jpg"), 800, 600, "#776655", "read only"); os.chmod(p("Phone", "read only.jpg"), 0o444)
open(p("Broken", "broken.jpg"), "wb").write(b"\xff\xd8 not really a picture" * 50)
open(p("Broken", "broken.mp4"), "wb").write(b"nothing to play" * 500)
open(p("Broken", "notes.txt"), "w").write("not a photo")
shutil.copy2(p("Trips", "IMG_20230412_1.jpg"), p("Copies", "copy A.jpg")); shutil.copy2(p("Trips", "IMG_20230412_1.jpg"), p("Copies", "copy B.jpg"))
b = random.Random(1).randbytes(300000)
open(p("Copies", "same size 1.bmp"), "wb").write(b); open(p("Copies", "same size 2.bmp"), "wb").write(b[:150000] + b"X" + b[150001:])   # differs only in the middle
def vid(f, *a): subprocess.run(["ffmpeg", "-v", "error", "-f", "lavfi", "-i", "testsrc=s=1280x720:d=6:r=30", "-f", "lavfi", "-i", "sine=d=6,volume=0.0003", *a, "-pix_fmt", "yuv420p", "-shortest", f], check=True)   # a tone far too soft to hear: the tests play these clips
vid(p("Clips", "wide clip.mp4"), "-c:v", "libx264", "-c:a", "aac", "-b:v", "6M")
vid(p("Clips", "hevc clip.mp4"), "-c:v", "libx265", "-x265-params", "log-level=error", "-tag:v", "hvc1", "-c:a", "aac")
vid(p("Clips", "mkv clip.mkv"), "-c:v", "libx264", "-c:a", "aac")
subprocess.run(["ffmpeg", "-v", "error", "-display_rotation", "-90", "-i", p("Clips", "wide clip.mp4"), "-c", "copy", p("Clips", "phone turned.mov")], check=True)
# one scene shot four times (moved a little, brighter, smaller, blurred), and one other scene
from PIL import ImageFilter, ImageEnhance
def scene(seed):
    r = random.Random(seed); im = Image.new("RGB", (1300, 900), (r.randrange(60, 200), r.randrange(60, 200), r.randrange(60, 200))); d = ImageDraw.Draw(im)
    for n in range(40):
        x, y, s = r.randrange(1300), r.randrange(900), r.randrange(60, 320); (d.ellipse if n % 2 else d.rectangle)((x, y, x + s, y + s), fill=(r.randrange(256), r.randrange(256), r.randrange(256)))
    return im
a = scene(5)
for n, im in enumerate([a.crop((40, 30, 1240, 830)).filter(ImageFilter.GaussianBlur(5)), a.crop((48, 34, 1248, 834)), ImageEnhance.Brightness(a.crop((36, 40, 1236, 840))).enhance(1.08), a.crop((40, 30, 1240, 830)).resize((600, 400))]): im.save(p("Burst", "burst %d.jpg" % (n + 1)), quality=90)
scene(6).crop((40, 30, 1240, 830)).save(p("Burst", "another scene.jpg"), quality=90)
pic(p("_Swiped to delete", "old.jpg"), 300, 300, "red", "skip me"); pic(p("Left out", "x.jpg"), 300, 300, "red", "skip me")
pic(p("Clips", "hidden.jpg"), 300, 300, "red", "hidden"); subprocess.run(["attrib", "+h", p("Clips", "hidden.jpg")])
subprocess.run(["cmd", "/c", "mklink", "/J", os.path.join(root, "link to trips"), os.path.join(root, "Trips")], stdout=subprocess.DEVNULL)
long = "\\\\?\\" + os.path.abspath(os.path.join(root, *["a long folder name number %d padded out" % i for i in range(7)])); os.makedirs(long); shutil.copy2(p("Phone", "tiny.gif"), long + "\\deep picture.gif")
