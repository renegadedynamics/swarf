"""Makes Swarf's logo and icons from one geometry, into assets/logo.

    python tools/logo.py

Swarf is the curl of metal a cutter peels off, so the mark is one white shaving on the app's orange (C16's accent),
in a rounded square: a ribbon curled both ways into an S, widest in the middle and thinning into its curls, as a real
shaving does. Everything is drawn from the same outline: the SVG fills it as a path, and Pillow fills it at 8x and
scales down, so the PNGs and icons match the SVG. The document icon (for .swarf files) is a page with a folded corner
carrying the mark. The browser head's favicon and splash mark are copied from these. Run it again after changing anything here; the outputs are checked in.
"""
import math
import os
import shutil
from PIL import Image, ImageDraw

OUT = "assets/logo"
WEB = "src/Kerf.Swarf.Browser/wwwroot"
ACCENT = (0xE8, 0x69, 0x0F)  # C16's accent, light theme
WHITE = (255, 255, 255)
PAPER = (0xFA, 0xF8, 0xF5)
EDGE = (0xD6, 0xD0, 0xC8)

# The design is drawn on a 1024 grid: the rounded square from 64 to 960, the ribbon about its centre.
SIZE = 1024
CORNER = 224
WIDE, NARROW = 118, 34   # the ribbon's width in the middle, and at the tips of its curls
REACH, TIP, TURNS = 205, 46, 1.2
ROTATE, MIRROR = 0.0, True  # chosen from a sheet of turns and mirrors: the upright S reads best


def shaving():
    """The ribbon's centre line, as (x, y, width). Each half is a logarithmic spiral (evenly tightening) of a little
    over a turn; the other half is the same turned half a turn about the centre, so they meet there with one tangent."""
    steps = 240
    half = []
    end = math.pi / 2  # the centre is straight below the upper spiral's centre (screen y runs down)
    for i in range(steps + 1):
        t = i / steps  # 0 at the curl's tip, 1 at the centre
        a = end - (1 - t) * TURNS * 2 * math.pi
        r = REACH * (TIP / REACH) ** (1 - t)
        half.append((512 + r * math.cos(a), 512 - REACH + r * math.sin(a), NARROW + (WIDE - NARROW) * t ** 0.8))
    other = [(SIZE - x, SIZE - y, w) for x, y, w in reversed(half)]
    # Turned so the spine runs diagonally, and mirrored if need be, so the ribbon reads as an S.
    c, sn = math.cos(math.radians(ROTATE)), math.sin(math.radians(ROTATE))
    turned = [(512 + (x - 512) * c - (y - 512) * sn, 512 + (x - 512) * sn + (y - 512) * c, w) for x, y, w in half + other[1:]]
    return [(SIZE - x, y, w) for x, y, w in turned] if MIRROR else turned


def outline(points):
    """The ribbon's edges, half its width either side of its centre line, as one closed polygon with round ends."""
    left, right = [], []
    for k, (x, y, w) in enumerate(points):
        (xa, ya, _), (xb, yb, _) = points[max(0, k - 1)], points[min(len(points) - 1, k + 1)]
        n = math.hypot(xb - xa, yb - ya) or 1
        nx, ny = -(yb - ya) / n, (xb - xa) / n
        left.append((x + nx * w / 2, y + ny * w / 2))
        right.append((x - nx * w / 2, y - ny * w / 2))

    def cap(end, before):
        # A half disc round an end, from one edge to the other, bulging outwards.
        (x, y, w), (xb, yb, _) = end, before
        a = math.atan2(y - yb, x - xb)
        return [(x + w / 2 * math.cos(a + math.pi / 2 - math.pi * k / 12), y + w / 2 * math.sin(a + math.pi / 2 - math.pi * k / 12)) for k in range(13)]

    return left + cap(points[-1], points[-2]) + right[::-1] + cap(points[0], points[1])


def place(points, factor, drop):
    """The mark scaled about the grid's centre and moved down: for the document icon."""
    return [((x - 512) * factor + 512, (y - 512) * factor + 512 + drop) for x, y in points]


# The document icon's mark: half size, a little below the page's centre.
DOC_FACTOR, DOC_DROP = 0.5, 96


def write_svg(path, document=False):
    def poly(points):
        return "M" + " L".join(f"{x:.1f} {y:.1f}" for x, y in points) + " Z"

    if document:
        (x0, y0), side = place([(64, 64)], DOC_FACTOR, DOC_DROP)[0], 896 * DOC_FACTOR
        body = (
            '<path d="M224 64 H640 L864 288 V896 a64 64 0 0 1 -64 64 H224 a64 64 0 0 1 -64 -64 V128 a64 64 0 0 1 64 -64 Z" '
            f'fill="rgb{PAPER}" stroke="rgb{EDGE}" stroke-width="16"/>'
            f'<path d="M640 64 V288 H864 Z" fill="rgb{EDGE}"/>'
            f'<rect x="{x0:.1f}" y="{y0:.1f}" width="{side:.1f}" height="{side:.1f}" rx="{CORNER * DOC_FACTOR:.1f}" fill="rgb{ACCENT}"/>'
            f'<path d="{poly(place(outline(shaving()), DOC_FACTOR, DOC_DROP))}" fill="rgb{WHITE}"/>'
        )
    else:
        body = (
            f'<rect x="64" y="64" width="896" height="896" rx="{CORNER}" fill="rgb{ACCENT}"/>'
            f'<path d="{poly(outline(shaving()))}" fill="rgb{WHITE}"/>'
        )
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {SIZE} {SIZE}">{body}</svg>\n')


def render(size, document=False):
    s = 8 * size / SIZE  # drawn at 8x, then scaled down: smooth edges
    big = Image.new("RGBA", (8 * size, 8 * size), (0, 0, 0, 0))
    d = ImageDraw.Draw(big)

    def scaled(points):
        return [(x * s, y * s) for x, y in points]

    if document:
        d.rounded_rectangle([160 * s, 64 * s, 864 * s, 960 * s], radius=64 * s, fill=PAPER + (255,), outline=EDGE + (255,), width=max(1, round(16 * s)))
        d.polygon(scaled([(640, 64), (864, 288), (864, 64)]), fill=(0, 0, 0, 0))
        d.polygon(scaled([(640, 64), (640, 288), (864, 288)]), fill=EDGE + (255,))
        x0, y0 = place([(64, 64)], DOC_FACTOR, DOC_DROP)[0]
        side = 896 * DOC_FACTOR
        d.rounded_rectangle([x0 * s, y0 * s, (x0 + side) * s, (y0 + side) * s], radius=CORNER * DOC_FACTOR * s, fill=ACCENT + (255,))
        d.polygon(scaled(place(outline(shaving()), DOC_FACTOR, DOC_DROP)), fill=WHITE + (255,))
    else:
        d.rounded_rectangle([64 * s, 64 * s, 960 * s, 960 * s], radius=CORNER * s, fill=ACCENT + (255,))
        d.polygon(scaled(outline(shaving())), fill=WHITE + (255,))
    return big.resize((size, size), Image.LANCZOS)


def main():
    os.makedirs(OUT, exist_ok=True)
    write_svg(f"{OUT}/swarf.svg")
    write_svg(f"{OUT}/swarf-document.svg", document=True)
    for size in (16, 32, 48, 64, 128, 256, 512, 1024):
        render(size).save(f"{OUT}/swarf-{size}.png")
    render(256, document=True).save(f"{OUT}/swarf-document-256.png")
    render(1024, document=True).save(f"{OUT}/swarf-document-1024.png")  # the macOS sheet icon (packaging/macos)
    sizes = [16, 24, 32, 48, 64, 128, 256]
    # Each size drawn for itself, not scaled from the largest, so small icons stay crisp.
    render(256).save(f"{OUT}/swarf.ico", sizes=[(n, n) for n in sizes], append_images=[render(n) for n in sizes])
    render(256, document=True).save(f"{OUT}/swarf-document.ico", sizes=[(n, n) for n in sizes],
                                    append_images=[render(n, document=True) for n in sizes])
    # The browser head's favicon and splash mark.
    shutil.copyfile(f"{OUT}/swarf.ico", f"{WEB}/favicon.ico")
    shutil.copyfile(f"{OUT}/swarf.svg", f"{WEB}/logo.svg")
    print("written to", OUT, "and", WEB)


if __name__ == "__main__":
    main()
