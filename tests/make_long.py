"""Makes a short and a long dummy video for the timeline test, and one that was never finished. Usage: make_long.py <new folder>"""
import os, struct, subprocess, sys
root = sys.argv[1]; os.makedirs(root)
def vid(name, secs, *a):
    f = os.path.join(root, name); subprocess.run(["ffmpeg", "-v", "error", "-f", "lavfi", "-i", "testsrc=s=640x360:d=%d:r=10" % secs, "-f", "lavfi", "-i", "sine=d=%d,volume=0.0003" % secs, "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "aac", *a, "-pix_fmt", "yuv420p", "-shortest", f], check=True); return f   # a tone far too soft to hear: the tests play these clips
short = vid("short.mp4", 4); vid("long.mp4", 1200, "-g", "250")      # few places to jump to, like many screen recordings
# A big one with a full picture only every 4 seconds, like a screen recording.
subprocess.run(["ffmpeg", "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=1920x1080:d=90:r=60", "-f", "lavfi", "-i", "sine=d=90,volume=0.0003", "-c:v", "libx264", "-preset", "ultrafast", "-crf", "12", "-g", "250", "-sc_threshold", "0", "-c:a", "aac", "-pix_fmt", "yuv420p", os.path.join(root, "heavy.mp4")], check=True)
# What a recorder leaves behind when it is stopped too early: the pictures without the index.
b = open(short, "rb").read(); at, film = 0, b""
while at < len(b):
    size, name = struct.unpack(">I4s", b[at:at + 8]);
    if name == b"mdat": film = b[at + 8:at + size]
    at += size
open(os.path.join(root, "unfinished.mp4"), "wb").write(struct.pack(">I4s4sI4s4s4s4s", 32, b"ftyp", b"isom", 512, b"isom", b"iso2", b"avc1", b"mp41") + struct.pack(">I4s", 8, b"free") + struct.pack(">I4s", 0, b"mdat") + film)
