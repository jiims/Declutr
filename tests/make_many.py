"""Makes many tiny dummy files for the speed test. Usage: make_many.py <new folder> <how many>"""
import os, sys
from concurrent.futures import ThreadPoolExecutor
root, n = sys.argv[1], int(sys.argv[2])
def folder(k):
    d = os.path.join(root, "folder %03d" % k); os.makedirs(d)
    for i in range(500): open(os.path.join(d, "IMG_%04d%02d%02d_%d.%s" % (2015 + k % 10, i % 12 + 1, i % 28 + 1, i, "mp4" if i % 5 == 0 else "jpg")), "wb").write(b"x" * (i + 1))
with ThreadPoolExecutor(8) as p: list(p.map(folder, range(n // 500)))
