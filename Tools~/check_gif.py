"""Decodes a GIF written by the tests with Pillow and compares it with the raw frames.
Usage: python3 check_gif.py test.gif test.rgb width height"""
import sys
from PIL import Image, ImageSequence

path, raw, w, h = sys.argv[1], sys.argv[2], int(sys.argv[3]), int(sys.argv[4])
data = open(raw, "rb").read()
im = Image.open(path)
frames = [f.convert("RGB") for f in ImageSequence.Iterator(im)]
n = len(data) // (w * h * 3)
assert len(frames) == n, f"{len(frames)} frames decoded, {n} expected"
assert im.info.get("loop") == 0, "does not loop"
worst = 0
mean = 0.0
for i, f in enumerate(frames):
    assert f.size == (w, h)
    got = f.tobytes()
    ref = data[i * w * h * 3:(i + 1) * w * h * 3]
    diffs = [abs(a - b) for a, b in zip(got, ref)]
    worst = max(worst, max(diffs))
    mean += sum(diffs) / len(diffs) / n
print(f"{n} frames {w}x{h}, mean channel error {mean:.2f}, worst {worst}")
# the test frames span a large part of the RGB cube on purpose; 256 colours can't get much closer than ~8
assert mean < 10 and worst < 48, "colours too far off"
# flat areas (the moving red block) must come through exactly
for i, f in enumerate(frames):
    assert f.getpixel((i * 10 + 5, 25)) == (230, 30, 30), f"frame {i}: block colour {f.getpixel((i * 10 + 5, 25))}"
print("OK")
