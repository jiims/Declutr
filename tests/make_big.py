"""Makes the dummy videos for the shrink test. Usage: make_big.py <new folder>"""
import os, subprocess, sys
root = sys.argv[1]; os.makedirs(root)
def ff(name, *a): subprocess.run(["ffmpeg", "-v", "error", *a, os.path.join(root, name)], check=True)
def src(size, sec): return ["-f", "lavfi", "-i", "testsrc2=s=%s:d=%d:r=30" % (size, sec), "-f", "lavfi", "-i", "sine=d=%d,volume=0.0003" % sec]   # a tone far too soft to hear: the tests play these clips
x = ["-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p", "-b:v", "50M", "-minrate", "50M", "-maxrate", "50M", "-bufsize", "50M", "-x264-params", "nal-hrd=cbr"]
ff("filmed 4k.mp4", *src("3840x2160", 5), *x, "-c:a", "aac", "-metadata", "creation_time=2023-05-06T07:08:09Z")
ff("turned.mov", "-display_rotation", "-90", "-i", os.path.join(root, "filmed 4k.mp4"), "-c", "copy", "-map_metadata", "0")
ff("silent.mp4", "-f", "lavfi", "-i", "testsrc2=s=1920x1080:d=5:r=60", *x)
ff("two sounds.mp4", *src("1920x1080", 3), "-map", "0:v", "-map", "1:a", "-map", "1:a", *x, "-c:a", "aac")
ff("hdr.mp4", *src("1280x720", 3), "-c:v", "libx265", "-preset", "ultrafast", "-pix_fmt", "yuv420p10le", "-x265-params", "log-level=error:bitrate=40000:strict-cbr=1:vbv-maxrate=40000:vbv-bufsize=40000", "-color_primaries", "bt2020", "-color_trc", "arib-std-b67", "-colorspace", "bt2020nc", "-tag:v", "hvc1", "-c:a", "aac")
ff("already small.mp4", *src("1920x1080", 5), "-c:v", "libx264", "-pix_fmt", "yuv420p", "-b:v", "2M", "-c:a", "aac")
for n in ("filmed 4k.mp4", "turned.mov", "silent.mp4"): os.utime(os.path.join(root, n), (1683356889, 1683356889))
