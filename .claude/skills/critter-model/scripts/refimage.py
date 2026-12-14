#!/usr/bin/env python3
"""Helpers for matching a creature to a reference image (needs numpy and Pillow).

  refimage.py palette REF.png [-n 8]
      The main colours of the subject (background left out) as #rrggbb with their share, darkest last.

  refimage.py compare REF.png RENDER.png OUT.png
      RENDER is a single view from `critter ... --view YAW PITCH --preview-only`, taken from the same angle as the
      reference. Writes reference | render | overlay (reference outline red, render outline blue), both cropped to
      the subject and scaled to the same height, and prints the silhouette overlap (IoU) and width:height ratios.
      The numbers only mean something when the reference subject stands on a fairly plain background.
"""
import sys
import numpy as np
from PIL import Image, ImageFilter


def load(path):
    im = Image.open(path)
    if im.mode in ("RGBA", "LA", "P"):
        im = im.convert("RGBA")
        bg = Image.new("RGBA", im.size, (255, 255, 255, 255))
        bg.alpha_composite(im)
        im = bg
    return np.asarray(im.convert("RGB")).astype(np.float32)


def subject_mask(a):
    """Pixels that differ from the background, estimated per row from the left and right borders (handles gradients)."""
    h, w, _ = a.shape
    b = max(2, w // 50)
    border = np.concatenate([a[:, :b], a[:, -b:]], axis=1)          # h x 2b x 3
    bg_row = np.median(border, axis=1)                                # h x 3
    top = np.median(np.concatenate([a[:b], a[-b:]], axis=0).reshape(-1, 3), axis=0)
    bg_row = 0.7 * bg_row + 0.3 * top
    d = np.linalg.norm(a - bg_row[:, None, :], axis=2)
    spread = np.linalg.norm(border - bg_row[:, None, :], axis=2)
    thr = max(18.0, float(np.percentile(spread, 95)) * 1.5)
    m = d > thr
    # close small holes and drop specks
    im = Image.fromarray((m * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(5)).filter(ImageFilter.MinFilter(5))
    im = im.filter(ImageFilter.MinFilter(3)).filter(ImageFilter.MaxFilter(3))
    return np.asarray(im) > 127


def crop(a, m):
    ys, xs = np.nonzero(m)
    if len(xs) == 0:
        raise SystemExit("could not find the subject (is the background plain?)")
    y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
    return a[y0:y1, x0:x1], m[y0:y1, x0:x1]


def fit(a, m, H, W):
    """Scale to height H, centre on a W wide canvas (background white, mask false)."""
    h, w = m.shape
    nw = max(1, round(w * H / h))
    im = Image.fromarray(a.astype(np.uint8)).resize((nw, H), Image.LANCZOS)
    mm = Image.fromarray((m * 255).astype(np.uint8)).resize((nw, H), Image.NEAREST)
    canvas = np.full((H, W, 3), 255, np.uint8)
    mask = np.zeros((H, W), bool)
    ox = (W - nw) // 2
    sx0, sx1 = max(0, -ox), min(nw, W - ox)
    canvas[:, max(0, ox):max(0, ox) + (sx1 - sx0)] = np.asarray(im)[:, sx0:sx1]
    mask[:, max(0, ox):max(0, ox) + (sx1 - sx0)] = (np.asarray(mm) > 127)[:, sx0:sx1]
    return canvas, mask


def edge(m):
    im = Image.fromarray((m * 255).astype(np.uint8))
    return (np.asarray(im.filter(ImageFilter.MaxFilter(3))) > 127) & ~(np.asarray(im.filter(ImageFilter.MinFilter(3))) > 127)


def compare(ref_path, render_path, out_path):
    ra = load(ref_path); rm = subject_mask(ra)
    pa = load(render_path); pm = subject_mask(pa)
    ra, rm = crop(ra, rm)
    pa, pm = crop(pa, pm)
    H = 600
    W = max(round(rm.shape[1] * H / rm.shape[0]), round(pm.shape[1] * H / pm.shape[0])) + 40
    rc, rmask = fit(ra, rm, H, W)
    pc, pmask = fit(pa, pm, H, W)
    over = (0.35 * pc + 0.65 * 255).astype(np.uint8)
    over[edge(rmask)] = (220, 30, 30)
    over[edge(pmask)] = (30, 60, 220)
    gap = np.full((H, 12, 3), 255, np.uint8)
    Image.fromarray(np.concatenate([rc, gap, pc, gap, over], axis=1)).save(out_path)
    iou = (rmask & pmask).sum() / max(1, (rmask | pmask).sum())
    ar_r = rm.shape[1] / rm.shape[0]
    ar_p = pm.shape[1] / pm.shape[0]
    print(f"saved {out_path}  (reference | render | overlay: red = reference outline, blue = render outline)")
    print(f"silhouette overlap (IoU, both scaled to the same height): {iou:.2f}")
    print(f"width:height  reference {ar_r:.2f}   render {ar_p:.2f}" +
          ("   -> render is too narrow" if ar_p < ar_r * 0.93 else "   -> render is too wide" if ar_p > ar_r * 1.07 else ""))
    # where the silhouettes disagree, by horizontal band (top to bottom)
    bands = ["top", "upper", "middle", "lower", "bottom"]
    for i, name in enumerate(bands):
        y0, y1 = i * H // 5, (i + 1) * H // 5
        r = rmask[y0:y1].sum(); p = pmask[y0:y1].sum()
        if max(r, p) == 0:
            continue
        diff = (p - r) / max(r, p)
        if abs(diff) > 0.12:
            print(f"  {name:6} band: render has {'more' if diff > 0 else 'less'} mass than the reference ({diff:+.0%})")


def palette(ref_path, n=8):
    a = load(ref_path)
    m = subject_mask(a)
    px = a[m]
    if len(px) == 0:
        raise SystemExit("could not find the subject")
    if len(px) > 200000:
        px = px[np.random.default_rng(1).choice(len(px), 200000, replace=False)]
    side = int(np.ceil(np.sqrt(len(px))))
    buf = np.zeros((side * side, 3), np.uint8)
    buf[:len(px)] = px.astype(np.uint8)
    q = Image.fromarray(buf.reshape(side, side, 3)).quantize(colors=n, method=Image.MEDIANCUT)
    idx = np.asarray(q).reshape(-1)[:len(px)]
    pal = np.array(q.getpalette()[:n * 3]).reshape(-1, 3)
    counts = np.bincount(idx, minlength=n)
    order = sorted(range(n), key=lambda i: -counts[i])
    print("subject colours (share, hex, rgb 0-1):")
    for i in order:
        if counts[i] == 0:
            continue
        r, g, b = pal[i]
        print(f"  {100 * counts[i] / len(px):5.1f}%  #{r:02x}{g:02x}{b:02x}  [{r / 255:.2f}, {g / 255:.2f}, {b / 255:.2f}]")


if __name__ == "__main__":
    args = sys.argv[1:]
    if len(args) >= 2 and args[0] == "palette":
        n = int(args[args.index("-n") + 1]) if "-n" in args else 8
        palette(args[1], n)
    elif len(args) == 4 and args[0] == "compare":
        compare(args[1], args[2], args[3])
    else:
        print(__doc__)
        sys.exit(2)
