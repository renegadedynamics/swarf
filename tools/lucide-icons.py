"""Makes src/Kerf.Swarf.Theme/Icons.g.cs from Lucide's SVGs (C16: one icon set, Lucide, ISC licence; see NOTICE).

    python tools/lucide-icons.py

Each icon becomes one SVG path string in Lucide's 24 x 24 box, drawn with a 2-unit round stroke, as Lucide draws
them: circles, rectangles, lines and polylines are turned into path commands, which Avalonia's Geometry.Parse reads.
To add an icon, add its Lucide name to ICONS and run this again. The version is pinned so the output doesn't drift.
"""
import re
import sys
import urllib.request
import xml.etree.ElementTree as ET

VERSION = "1.61.0"
ICONS = [
    # Operations (Operation.Icon in Kerf.Swarf.Core's built-ins)
    "hash", "box", "cylinder", "circle", "move", "rotate-3d", "squares-unite", "squares-subtract", "squares-intersect",
    "squircle", "diamond", "arrow-up-from-line", "mouse-pointer-click",
    # The graph as a program (C8)
    "move-3d", "calculator", "equal", "toggle-left", "toggle-right", "list-plus", "split", "list-tree", "repeat",
    "refresh-cw", "refresh-ccw", "braces", "list", "square-function",
    # Sketches (C20)
    "rectangle-horizontal", "square-round-corner", "hexagon", "pen-line", "move-right", "spline", "corner-up-right",
    "radius", "lasso", "square-dashed", "layers", "scan-line", "orbit", "layout-grid",
    # Holes for screws
    "circle-dot",
    # The app
    "file-plus", "folder-open", "save", "undo-2", "redo-2", "plus", "trash-2", "search", "arrow-up", "arrow-down",
    "maximize", "file-code", "sun-moon", "circle-alert", "x", "pencil",
    "arrow-left", "arrow-right", "sliders-horizontal", "sparkles", "loader-circle", "globe", "cone", "donut", "triangle-right", "paperclip", "file-text", "route", "tornado", "triangle-dashed", "layers-2", "scissors", "book-open", "circle-help",
    "chevron-right", "chevron-down", "chevrons-down-up", "chevrons-up-down",
    # The view's bodies, each shown or hidden
    "eye", "eye-off",
]
OUT = "src/Kerf.Swarf.Theme/Icons.g.cs"


def num(v):
    return float(v) if v is not None else 0.0


def fmt(x):
    s = f"{x:.3f}".rstrip("0").rstrip(".")
    return s if s != "-0" else "0"


NUMBER = r"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?"


def absolute_start(d):
    """SVG reads a path's first "m" as absolute, but joined after another path it would be relative: make it "M",
    with any implicit line-tos after it kept relative as "l"."""
    d = d.strip()
    m = re.match(rf"m\s*({NUMBER})[\s,]*({NUMBER})\s*,?\s*", d)
    if not m:
        return d
    rest = d[m.end():]
    if rest and re.match(r"[-+.\d]", rest):
        rest = "l" + rest
    return f"M{m.group(1)} {m.group(2)}" + ("" if not rest else (" " if rest[0].isalpha() else "") + rest)


def element_path(e):
    tag = e.tag.split("}")[-1]
    a = e.attrib
    if tag == "path":
        return absolute_start(a["d"])
    if tag == "circle":
        cx, cy, r = num(a.get("cx")), num(a.get("cy")), num(a.get("r"))
        return (f"M{fmt(cx - r)} {fmt(cy)}a{fmt(r)} {fmt(r)} 0 1 0 {fmt(2 * r)} 0"
                f"a{fmt(r)} {fmt(r)} 0 1 0 {fmt(-2 * r)} 0Z")
    if tag == "ellipse":
        cx, cy, rx, ry = num(a.get("cx")), num(a.get("cy")), num(a.get("rx")), num(a.get("ry"))
        return (f"M{fmt(cx - rx)} {fmt(cy)}a{fmt(rx)} {fmt(ry)} 0 1 0 {fmt(2 * rx)} 0"
                f"a{fmt(rx)} {fmt(ry)} 0 1 0 {fmt(-2 * rx)} 0Z")
    if tag == "rect":
        x, y, w, h = num(a.get("x")), num(a.get("y")), num(a.get("width")), num(a.get("height"))
        rx = num(a.get("rx", a.get("ry")))
        ry = num(a.get("ry", a.get("rx")))
        if rx == 0:
            return f"M{fmt(x)} {fmt(y)}h{fmt(w)}v{fmt(h)}h{fmt(-w)}Z"
        return (f"M{fmt(x + rx)} {fmt(y)}h{fmt(w - 2 * rx)}a{fmt(rx)} {fmt(ry)} 0 0 1 {fmt(rx)} {fmt(ry)}"
                f"v{fmt(h - 2 * ry)}a{fmt(rx)} {fmt(ry)} 0 0 1 {fmt(-rx)} {fmt(ry)}h{fmt(-(w - 2 * rx))}"
                f"a{fmt(rx)} {fmt(ry)} 0 0 1 {fmt(-rx)} {fmt(-ry)}v{fmt(-(h - 2 * ry))}"
                f"a{fmt(rx)} {fmt(ry)} 0 0 1 {fmt(rx)} {fmt(-ry)}Z")
    if tag == "line":
        return f"M{fmt(num(a.get('x1')))} {fmt(num(a.get('y1')))}L{fmt(num(a.get('x2')))} {fmt(num(a.get('y2')))}"
    if tag in ("polyline", "polygon"):
        pts = [float(p) for p in re.split(r"[\s,]+", a["points"].strip())]
        s = f"M{fmt(pts[0])} {fmt(pts[1])}" + "".join(f"L{fmt(pts[i])} {fmt(pts[i + 1])}" for i in range(2, len(pts), 2))
        return s + ("Z" if tag == "polygon" else "")
    raise ValueError(f"an SVG element this script doesn't know: {tag}")


def pascal(name):
    return "".join(part.capitalize() for part in name.split("-"))


def main():
    entries = []
    for name in ICONS:
        url = f"https://unpkg.com/lucide-static@{VERSION}/icons/{name}.svg"
        svg = urllib.request.urlopen(url).read().decode("utf-8")
        root = ET.fromstring(svg)
        data = " ".join(element_path(e) for e in root.iter() if e is not root)
        entries.append((name, data))
        print(name, file=sys.stderr)

    lines = [
        "// <auto-generated>",
        f"// Made by tools/lucide-icons.py from Lucide {VERSION} (ISC licence; see NOTICE). Don't edit by hand.",
        "// </auto-generated>",
        "namespace Kerf.Swarf.Theme;",
        "",
        "public static partial class Icons",
        "{",
        f"    public const string LucideVersion = \"{VERSION}\";",
        "",
        "    private static readonly Dictionary<string, string> Data = new(StringComparer.Ordinal)",
        "    {",
    ]
    for name, data in entries:
        lines.append(f"        [\"{name}\"] = \"{data}\",")
    lines += ["    };", ""]
    for name, _ in entries:
        lines.append(f"    public const string {pascal(name)} = \"{name}\";")
    lines += ["}", ""]
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines))


main()
