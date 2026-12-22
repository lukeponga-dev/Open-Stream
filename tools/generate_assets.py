# Open Stream - Native media discovery and playback for Windows and Xbox.
# Copyright (C) 2026 Kiwi Cloud
# SPDX-License-Identifier: GPL-3.0-only
"""Regenerates the Open Stream package visual assets from a vector redraw of the brand mark.

Usage: python tools/generate_assets.py "Open Stream/Assets"
Requires Pillow (pip install pillow). The mark is drawn once at high resolution and
downsampled per size so every scale-*/targetsize-* asset is a clean render rather than
an upscaled bitmap.

The mark (outlined play triangle with an inner play triangle joined by an arc) is traced
from design/asset-pack/OpenStream_Splash_Transparent_1920x1080.png. Palette from the
asset pack README: #00DCF4 (mark), #176BDE (accent), #0B1120 (plate).
"""
import math
import sys
from pathlib import Path

from PIL import Image, ImageDraw

PLATE = (11, 17, 32, 255)             # #0B1120 - tile/splash background
CYAN = (0, 220, 244, 255)             # #00DCF4 - mark on dark plates / dark taskbar
BLUE = (23, 107, 222, 255)            # #176BDE - mark on light (lightunplated) surfaces
WHITE = (255, 255, 255, 255)          # monochrome lock-screen mark

SCALES = (100, 125, 150, 200, 400)
TARGET_SIZES = (16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256)

# Mark geometry in reference units (stroke centre lines), fitted to the 277x320 mark in the
# 1920x1080 transparent splash artwork.
OUTER = [(13.4, 8.3), (275.3, 158.6), (13.7, 312.0)]
OUTER_RADIUS = 18.8
INNER = [(76.6, 98.9), (176.9, 158.6), (76.8, 217.1)]
INNER_RADIUS = 11.4
ARC = [(14.4, 169.4), (26.8, 125.2), (87.4, 106.1)]  # quadratic Bezier: start, control, end
STROKE = 22.6
SUPERSAMPLE = 16
CANVAS = (300, 330)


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


def _bezier(p0, c, p1, steps=64):
    return [
        ((1 - t) ** 2 * p0[0] + 2 * (1 - t) * t * c[0] + t ** 2 * p1[0],
         (1 - t) ** 2 * p0[1] + 2 * (1 - t) * t * c[1] + t ** 2 * p1[1])
        for t in (s / steps for s in range(steps + 1))
    ]


def _stroke(draw, path, width, closed):
    if closed:
        path = path + path[:2]  # overlap the start so the closing join is rounded too
    draw.line(path, fill=255, width=round(width))
    # Round caps on every vertex: PIL leaves hairline gaps at polyline joints otherwise.
    half = width / 2
    for x, y in path:
        draw.ellipse((x - half, y - half, x + half, y + half), fill=255)


def render_mark(colour):
    """Renders the mark in a single colour on transparency, cropped to its bounds."""
    k = SUPERSAMPLE
    mask = Image.new("L", (CANVAS[0] * k, CANVAS[1] * k), 0)
    draw = ImageDraw.Draw(mask)

    def scale(points):
        return [(x * k, y * k) for x, y in points]

    _stroke(draw, scale(_rounded_path(OUTER, OUTER_RADIUS)), STROKE * k, True)
    _stroke(draw, scale(_rounded_path(INNER, INNER_RADIUS)), STROKE * k, True)
    _stroke(draw, scale(_bezier(*ARC)), STROKE * k, False)

    mark = Image.new("RGBA", mask.size, (0, 0, 0, 0))
    mark.paste(Image.new("RGBA", mask.size, colour), (0, 0), mask)
    return mark.crop(mask.getbbox())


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
    marks = {"color": render_mark(CYAN), "light": render_mark(BLUE), "mono": render_mark(WHITE)}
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
