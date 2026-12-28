"""Makes thousands of full-size dummy photos for the freeze test. Usage: make_photos.py <new folder> <how many>
Twelve different 12-megapixel pictures; the rest are links to them, so it is quick and takes little space."""
import os, random, sys
from concurrent.futures import ThreadPoolExecutor
from PIL import Image, ImageDraw
root, n = sys.argv[1], int(sys.argv[2]); os.makedirs(root)
def name(k): return os.path.join(root, "photo %05d.%s" % (k, "png" if k % 12 == 0 else "jpg"))
def make(k):
    r = random.Random(k); im = Image.effect_noise((4000, 3000), 40 + k).convert("RGB"); d = ImageDraw.Draw(im)
    for _ in range(60):
        x, y, s = r.randrange(4000), r.randrange(3000), r.randrange(80, 700); d.ellipse((x, y, x + s, y + s), fill=tuple(r.randrange(256) for _ in "rgb"))
    im.save(name(k), quality=80, compress_level=1)
with ThreadPoolExecutor(4) as p: list(p.map(make, range(12)))
for k in range(12, n):
    src = k % 12 + k // 12 // 1000 * 12000      # Windows allows about a thousand links to one file
    if k == src: make(k)
    else: os.link(name(src), name(k))
