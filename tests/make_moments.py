"""Makes dummy photos of a few moments: made-up people who move between the shots, in made-up places. Needs Pillow. Usage: make_moments.py <new folder>"""
import datetime, os, random, sys
from PIL import Image, ImageDraw
root = sys.argv[1]; os.makedirs(root); r = random.Random(7); start = datetime.datetime(2025, 5, 1, 10)
def place(seed, w=1700, h=1000):
    q = random.Random(seed); im = Image.new("RGB", (w, h), tuple(q.randrange(90, 200) for _ in "rgb")); d = ImageDraw.Draw(im)
    for n in range(w // 30):
        x, y, s, t = q.randrange(w), q.randrange(h), q.randrange(50, 260), q.randrange(50, 260); (d.ellipse if n % 3 == 0 else d.rectangle)((x, y, x + s, y + t), fill=tuple(q.randrange(40, 230) for _ in "rgb"))
    return im
def people(im, at):
    d = ImageDraw.Draw(im)
    for x, c in at:
        x += r.randrange(-25, 25); lean = r.randrange(-40, 40); d.ellipse((x + lean - 38, 330, x + lean + 38, 430), fill="#c89678"); d.polygon([(x + lean - 70, 430), (x + lean + 70, 430), (x + 60, 650), (x - 60, 650)], fill=c)
        for s in (-1, 1): d.line((x + lean + s * 65, 455, x + s * r.randrange(20, 140), 430 + r.randrange(80, 220)), fill=c, width=32); d.line((x + s * 30, 640, x + s * r.randrange(10, 110), 940), fill="#323c46", width=46)
def shot(im, at, move=1.0):
    im = im.copy(); people(im, at); w, h = im.size; z = 0.9 + r.uniform(-.03, .03) * move; cw, ch = int(1500 * z), int(1000 * z); x, y = (w - cw) // 2 + int(r.uniform(-45, 45) * move), (h - ch) // 2 + int(r.uniform(-35, 35) * move)
    return im.rotate(r.uniform(-1.2, 1.2) * move, Image.BICUBIC, center=(w // 2, h // 2)).crop((x, y, x + cw, y + ch)).resize((1500, 1000), Image.LANCZOS)
def save(name, im, taken, saved=None):
    ex = Image.Exif(); ex.get_ifd(0x8769)[36867] = taken.strftime("%Y:%m:%d %H:%M:%S"); f = os.path.join(root, name + ".jpg"); im.save(f, quality=90, exif=ex); t = (saved or taken).timestamp(); os.utime(f, (t, t))
three = [(480, "#28282d"), (850, "#e6e6eb"), (1220, "#aa1e1e")]
# Four places within three minutes, five poses in each. Saved a month later in a mixed-up order, as after editing, so only the camera's own date tells when they were taken.
later = list(range(20)); r.shuffle(later)
for p in range(4):
    im = place(p)
    for s in range(5): save("place %d, %d" % (p, s), shot(im, three), start + datetime.timedelta(seconds=p * 45 + s * 7), start + datetime.timedelta(days=30, hours=later[p * 5 + s]))
save("place 0, a year later", shot(place(0), three), start + datetime.timedelta(days=365))
# A double of one pose: only a hair apart.
a = shot(place(8), three); save("double 1", a, start + datetime.timedelta(days=2)); save("double 2", a.transform(a.size, Image.AFFINE, (1, 0, 4, 0, 1, 3)), start + datetime.timedelta(days=2, seconds=1)); save("double, other pose", shot(place(8), three, 1.6), start + datetime.timedelta(days=2, seconds=9))
# A walk along a street, one shot every few steps: the ends have nothing in common.
street = place(20, 9000)
for n in range(16): save("walk %02d" % n, street.crop((n * 420, 0, n * 420 + 1500, 1000)), start + datetime.timedelta(days=3, seconds=n * 5))
