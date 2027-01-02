"""Makes dummy videos for the trim test: two sound tracks, a turned HEVC one, plain sound, and an MKV. Usage: make_trim.py <new folder>"""
import os, subprocess, sys
root = sys.argv[1]; os.makedirs(root); f = lambda n: os.path.join(root, n)
def run(*a): subprocess.run(["ffmpeg", "-v", "error", *a], check=True)
src = ["-f", "lavfi", "-i", "testsrc2=s=1280x720:d=20:r=30", "-f", "lavfi", "-i", "sine=d=20,volume=0.0003", "-f", "lavfi", "-i", "sine=f=900:d=20,volume=0.0003"]   # a tone far too soft to hear: the tests play these clips
run(*src, "-map", "0", "-map", "1", "-map", "2", "-c:v", "libx264", "-preset", "veryfast", "-g", "60", "-c:a", "aac", "-pix_fmt", "yuv420p", "-metadata", "creation_time=2022-03-04T05:06:07Z", f("game.mp4"))
run(*src[:8], "-c:v", "libx265", "-preset", "ultrafast", "-x265-params", "log-level=error:keyint=60", "-tag:v", "hvc1", "-c:a", "aac", "-pix_fmt", "yuv420p", f("flat.mp4"))
run("-display_rotation", "-90", "-i", f("flat.mp4"), "-c", "copy", f("turned.mov")); os.remove(f("flat.mp4"))
run("-i", f("game.mp4"), "-map", "0:v", "-map", "0:a:0", "-c:v", "copy", "-c:a", "pcm_s16le", f("plain sound.mov")); run("-i", f("game.mp4"), "-map", "0:v", "-map", "0:a:0", "-c", "copy", f("other.mkv"))
