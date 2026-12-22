# Open Stream - Native media discovery and playback for Windows and Xbox.
# Copyright (C) 2026 Kiwi Cloud
# SPDX-License-Identifier: GPL-3.0-only
"""Regenerates the Open Stream package visual assets from a vector redraw of the brand mark.

Usage: python tools/generate_assets.py "Open Stream/Assets"
Requires Pillow (pip install pillow). The mark is drawn once at high resolution and
downsampled per size so every scale-*/targetsize-* asset is a clean render rather than
an upscaled bitmap.
"""
import math
import sys
from pathlib import Path

from PIL import Image, ImageDraw

PLATE = (12, 15, 33, 255)            # #0C0F21 - existing tile/splash background
GRAD_LEFT = (5, 176, 255)            # #05B0FF
GRAD_RIGHT = (119, 81, 255)          # #7751FF
WHITE = (255, 255, 255, 255)
NAVY = PLATE                          # play glyph colour on light (lightunplated) surfaces

SCALES = (100, 125, 150, 200, 400)
TARGET_SIZES = (16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256)

# Mark geometry in reference units, traced from the original 1240x600 wide tile:
# a rounded trapezoid outline (stroke centre line) and a play triangle.
OUTLINE = [(422, 124), (824, 175), (824, 389), (422, 499)]
STROKE = 46
CORNER_RADIUS = 62
TRIANGLE = [(590, 222), (590, 378), (716, 300)]
SUPERSAMPLE = 6


def _rounded_path(points, radius, steps=24):
    """Returns a closed polyline with each corner replaced by a quadratic Bezier."""
    path = []
    count = len(points)
    for i, (vx, vy) in enumerate(points):
        ax, ay = points[i - 1]
        bx, by = points[(i + 1) % count]
        da = math.hypot(ax - vx, ay - vy)
        db = math.hypot(bx - vx, by - vy)
        r = min(radius, da / 2, db / 2)
        p1 = (vx + (ax - vx) * r / da, vy + (ay - vy) * r / da)
        p2 = (vx + (bx - vx) * r / db, vy + (by - vy) * r / db)
        for s in range(steps + 1):
            t = s / steps
            x = (1 - t) ** 2 * p1[0] + 2 * (1 - t) * t * vx + t ** 2 * p2[0]
            y = (1 - t) ** 2 * p1[1] + 2 * (1 - t) * t * vy + t ** 2 * p2[1]
            path.append((x, y))
    return path


def render_mark(variant):
    """Renders the mark on transparency, cropped to its bounds.

    variant: 'color' (white play glyph), 'light' (navy glyph for light surfaces) or 'mono' (all white).
    """
    k = SUPERSAMPLE
    w, h = 1240 * k, 600 * k
    mask = Image.new("L", (w, h), 0)
    path = [(x * k, y * k) for x, y in _rounded_path(OUTLINE, CORNER_RADIUS)]
    path += path[:2]  # overlap the start so the closing join is rounded too
    draw = ImageDraw.Draw(mask)
    draw.line(path, fill=255, width=STROKE * k)
    # Round caps on every vertex: PIL leaves hairline gaps at polyline joints otherwise.
    half = STROKE * k / 2
    for x, y in path:
        draw.ellipse((x - half, y - half, x + half, y + half), fill=255)

    left, top, right, bottom = mask.getbbox()
    if variant == "mono":
        ring = Image.new("RGBA", (w, h), WHITE)
    else:
        ramp = Image.linear_gradient("L").rotate(90, expand=True).resize((right - left, 1))
        row = Image.new("RGBA", (right - left, 1))
        row.putdata([
            tuple(round(GRAD_LEFT[c] + (GRAD_RIGHT[c] - GRAD_LEFT[c]) * v / 255) for c in range(3)) + (255,)
            for v in list(ramp.tobytes())
        ])
        ring = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        ring.paste(row.resize((right - left, h)), (left, 0))

    mark = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    mark.paste(ring, (0, 0), mask)
    glyph = WHITE if variant in ("color", "mono") else NAVY
    ImageDraw.Draw(mark).polygon([(x * k, y * k) for x, y in TRIANGLE], fill=glyph)
    return mark.crop((left, top, right, bottom))


def compose(size, mark, fit, plated):
    """Centres the mark on a canvas, fitting it within `fit` of the canvas height and width."""
    cw, ch = size
    mw, mh = mark.size
    scale = min(ch * fit / mh, cw * fit / mw)
    tw, th = max(1, round(mw * scale)), max(1, round(mh * scale))
    small = mark.resize((tw, th), Image.LANCZOS)
    canvas = Image.new("RGBA", size, PLATE if plated else (0, 0, 0, 0))
    canvas.alpha_composite(small, ((cw - tw) // 2, (ch - th) // 2))
    return canvas


def scaled(base, scale):
    return tuple(int(v * scale / 100 + 0.5) for v in base)


def main(out_dir):
    out = Path(out_dir)
    out.mkdir(parents=True, exist_ok=True)
    marks = {v: render_mark(v) for v in ("color", "light", "mono")}
    written = []

    def save(img, name):
        img.save(out / name, optimize=True)
        written.append(name)

    # name, base size, mark fit, plated
    scaled_assets = [
        ("Square150x150Logo", (150, 150), 0.62, True),
        ("Wide310x150Logo", (310, 150), 0.62, True),
        ("Square71x71Logo", (71, 71), 0.66, True),
        ("Square310x310Logo", (310, 310), 0.52, True),
        ("Square44x44Logo", (44, 44), 0.80, True),
        ("StoreLogo", (50, 50), 0.74, True),
        ("SplashScreen", (620, 300), 0.50, True),
    ]
    for name, base, fit, plated in scaled_assets:
        for s in SCALES:
            save(compose(scaled(base, s), marks["color"], fit, plated), f"{name}.scale-{s}.png")

    for s in (100, 200, 400):
        save(compose(scaled((24, 24), s), marks["mono"], 0.92, False), f"LockScreenLogo.scale-{s}.png")

    for t in TARGET_SIZES:
        save(compose((t, t), marks["color"], 0.80, True), f"Square44x44Logo.targetsize-{t}.png")
        save(compose((t, t), marks["color"], 0.94, False), f"Square44x44Logo.altform-unplated_targetsize-{t}.png")
        save(compose((t, t), marks["light"], 0.94, False), f"Square44x44Logo.altform-lightunplated_targetsize-{t}.png")

    print(f"Wrote {len(written)} assets to {out}")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit("usage: generate_assets.py <output Assets folder>")
    main(sys.argv[1])
