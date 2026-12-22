using System.Globalization;
using Kerf.Geometry;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// The shapes a sketch starts from (docs/sketch-nodes.md, part 3), in the drawing's text form: a rectangle, a circle, a
/// polygon, a slot, a rounded rectangle and a trapezoid. <see cref="Lines(string, IReadOnlyList{Point2D}, Func{string, string}, string, int, bool)"/>
/// draws one where sketch mode's clicks put it, held in shape (joined, square, tangent) but not placed or sized;
/// the starters (<see cref="Rectangle"/> and the rest) are whole drawings, fully constrained, centred on the sketch's own
/// origin (D11 of docs/format-4.md: held to it by name, where they had a construction point fixed at (0, 0)), their sizes
/// named dimensions, which replace 0.1's construction nodes.
/// </summary>
public static class Starters
{
    /// <summary>The starters, by what the palette calls them.</summary>
    public static readonly IReadOnlyList<string> Kinds = ["Rectangle", "Circle", "Polygon", "Slot", "Rounded rectangle", "Trapezoid"];

    private static string N(double x) => (Math.Round(x, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture); // + 0.0: never "-0"

    private static string P(Point2D p) => $"({N(p.X)}, {N(p.Y)})";

    /// <summary>
    /// A shape's lines, from the points sketch mode's clicks gave: a rectangle's two corners, a polygon's centre and a
    /// corner, a slot's two centres, a rounded rectangle's two corners, held in shape. <paramref name="id"/> gives each
    /// new entity a name from a stem; <paramref name="construction"/> is " construction" or "". A polygon has
    /// <paramref name="sides"/> sides, and is <paramref name="circumscribed"/> (its second point the middle of a side) or
    /// not (a corner).
    /// </summary>
    public static List<string> Lines(string kind, IReadOnlyList<Point2D> at, Func<string, string> id, string construction, int sides = 6, bool circumscribed = false)
    {
        var lines = new List<string>();
        switch (kind)
        {
            case "Rectangle":
            {
                var (a, b) = (at[0], at[1]);
                Point2D[] corners = [a, new(b.X, a.Y), b, new(a.X, b.Y)];
                var s = Enumerable.Range(0, 4).Select(_ => id("line")).ToArray();
                for (var i = 0; i < 4; i++)
                {
                    lines.Add($"line {s[i]} {P(corners[i])} {P(corners[(i + 1) % 4])}{construction}");
                }

                for (var i = 0; i < 4; i++)
                {
                    lines.Add($"coincident {s[i]}.end {s[(i + 1) % 4]}.start");
                }

                lines.AddRange([$"horizontal {s[0]}", $"horizontal {s[2]}", $"vertical {s[1]}", $"vertical {s[3]}"]);
                break;
            }

            case "Polygon":
            {
                // Corners on a construction circle, every side equal: regular, with nothing hidden, each constraint one the
                // maker can see and delete. Round a circle (circumscribed), the second point is the middle of the first
                // side, and a second construction circle, concentric and tangent to that side, is the one its sides touch,
                // whose diameter is across the flats. (Sides tangent to one circle and equal aren't enough alone: with an
                // even number of sides they'd let it lean into a rhombus.)
                var (c, corner) = (at[0], at[1]);
                var reach = Math.Max(Distance(c, corner), 1e-3);
                var half = Math.PI / sides;
                var r = circumscribed ? reach / Math.Cos(half) : reach;
                var start = Math.Atan2(corner.Y - c.Y, corner.X - c.X) - (circumscribed ? half : 0);
                var rim = id("circle");
                lines.Add($"circle {rim} {P(c)} {N(r)} construction");
                var inner = circumscribed ? id("circle") : null;
                if (inner is not null)
                {
                    lines.Add($"circle {inner} {P(c)} {N(reach)} construction");
                }

                var s = Enumerable.Range(0, sides).Select(_ => id("line")).ToArray();
                Point2D Corner(int k) => new(c.X + r * Math.Cos(start + 2 * Math.PI * k / sides), c.Y + r * Math.Sin(start + 2 * Math.PI * k / sides));
                for (var k = 0; k < sides; k++)
                {
                    lines.Add($"line {s[k]} {P(Corner(k))} {P(Corner(k + 1))}{construction}");
                }

                for (var k = 0; k < sides; k++)
                {
                    lines.Add($"coincident {s[k]}.end {s[(k + 1) % sides]}.start");
                    lines.Add($"on {s[k]}.start {rim}");
                }

                for (var k = 1; k < sides; k++)
                {
                    lines.Add($"equal {s[0]} {s[k]}");
                }

                if (inner is not null)
                {
                    lines.Add($"concentric {inner} {rim}");
                    lines.Add($"tangent {s[0]} {inner}");
                }

                break;
            }

            case "Slot":
            {
                // Two lines and two half-circle arcs about the two centres, tangent where they meet.
                var (a, b) = (at[0], at[1]);
                var length = Math.Max(Distance(a, b), 1e-3);
                var (ux, uy) = ((b.X - a.X) / length, (b.Y - a.Y) / length);
                var r = at.Count > 2 ? Distance(at[1], at[2]) : length / 4;
                var (nx, ny) = (-uy * r, ux * r);
                var (top, right, bottom, left) = (id("line"), id("arc"), id("line"), id("arc"));
                lines.Add($"line {top} {P(new(a.X + nx, a.Y + ny))} {P(new(b.X + nx, b.Y + ny))}{construction}");
                lines.Add($"arc {right} {P(b)} {P(new(b.X - nx, b.Y - ny))} {P(new(b.X + nx, b.Y + ny))}{construction}");
                lines.Add($"line {bottom} {P(new(b.X - nx, b.Y - ny))} {P(new(a.X - nx, a.Y - ny))}{construction}");
                lines.Add($"arc {left} {P(a)} {P(new(a.X + nx, a.Y + ny))} {P(new(a.X - nx, a.Y - ny))}{construction}");
                lines.AddRange([
                    $"coincident {top}.end {right}.end", $"coincident {right}.start {bottom}.start",
                    $"coincident {bottom}.end {left}.end", $"coincident {left}.start {top}.start",
                    $"tangent {top} {right}", $"tangent {bottom} {right}", $"tangent {bottom} {left}", $"tangent {top} {left}",
                    $"equal {left} {right}",
                ]);
                break;
            }

            case "Rounded rectangle":
            {
                // Four sides and four quarter arcs at the corners, tangent where they meet, the arcs equal.
                var (a, b) = (new Point2D(Math.Min(at[0].X, at[1].X), Math.Min(at[0].Y, at[1].Y)), new Point2D(Math.Max(at[0].X, at[1].X), Math.Max(at[0].Y, at[1].Y)));
                var r = Math.Max(Math.Min(b.X - a.X, b.Y - a.Y) * 0.2, 1e-3);
                var (bottom, right, top, left) = (id("line"), id("line"), id("line"), id("line"));
                var (br, tr, tl, bl) = (id("arc"), id("arc"), id("arc"), id("arc"));
                lines.Add($"line {bottom} {P(new(a.X + r, a.Y))} {P(new(b.X - r, a.Y))}{construction}");
                lines.Add($"arc {br} {P(new(b.X - r, a.Y + r))} {P(new(b.X - r, a.Y))} {P(new(b.X, a.Y + r))}{construction}");
                lines.Add($"line {right} {P(new(b.X, a.Y + r))} {P(new(b.X, b.Y - r))}{construction}");
                lines.Add($"arc {tr} {P(new(b.X - r, b.Y - r))} {P(new(b.X, b.Y - r))} {P(new(b.X - r, b.Y))}{construction}");
                lines.Add($"line {top} {P(new(b.X - r, b.Y))} {P(new(a.X + r, b.Y))}{construction}");
                lines.Add($"arc {tl} {P(new(a.X + r, b.Y - r))} {P(new(a.X + r, b.Y))} {P(new(a.X, b.Y - r))}{construction}");
                lines.Add($"line {left} {P(new(a.X, b.Y - r))} {P(new(a.X, a.Y + r))}{construction}");
                lines.Add($"arc {bl} {P(new(a.X + r, a.Y + r))} {P(new(a.X, a.Y + r))} {P(new(a.X + r, a.Y))}{construction}");
                string[] ring = [bottom, br, right, tr, top, tl, left, bl];
                for (var i = 0; i < 8; i++)
                {
                    var (x, y) = (ring[i], ring[(i + 1) % 8]);
                    // A line ends where the next arc starts; an arc ends where the next line starts.
                    lines.Add($"coincident {x}.end {y}.start");
                    lines.Add($"tangent {x} {y}");
                }

                lines.AddRange([$"horizontal {bottom}", $"horizontal {top}", $"vertical {left}", $"vertical {right}"]);
                lines.AddRange([$"equal {br} {tr}", $"equal {br} {tl}", $"equal {br} {bl}"]);
                break;
            }

            case "Circle":
                lines.Add($"circle {id("circle")} {P(at[0])} {N(Math.Max(at.Count > 1 ? Distance(at[0], at[1]) : 10, 1e-3))}{construction}");
                break;
        }

        return lines;
    }

    private static double Distance(Point2D a, Point2D b) => Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));

    // Names for a starter's entities, as given: the starters name them for what they are.
    private static Func<string, string> Named(params string[] names)
    {
        var queue = new Queue<string>(names);
        return _ => queue.Dequeue();
    }

    // A starter's centre, where it has no entity there: a construction point held to the sketch's origin (D11), named so
    // that a graph can use it (rectangle1.centre), as it could when the point was fixed at (0, 0).
    private static readonly string[] CentreLines = ["point centre (0, 0) construction", "coincident centre origin"];

    /// <summary>A rectangle, centred: <c>width</c> and <c>height</c>.</summary>
    public static string Rectangle(double width = 40, double height = 20)
    {
        var lines = Lines("Rectangle", [new(-width / 2, -height / 2), new(width / 2, height / 2)], Named("bottom", "right", "top", "left"), "");
        lines.AddRange([
            .. CentreLines, "symmetric bottom.start top.start about centre",
            $"width: length bottom = {N(width)} mm", $"height: length left = {N(height)} mm",
        ]);
        return string.Join('\n', lines);
    }

    /// <summary>A circle, centred: <c>diameter</c>.</summary>
    public static string Circle(double diameter = 20) =>
        string.Join('\n', [$"circle circle {P(new(0, 0))} {N(diameter / 2)}", "coincident circle.center origin", $"diameter: diameter circle = {N(diameter)} mm"]);

    /// <summary>A polygon of so many sides, centred, flat at the bottom: <c>radius</c>, to its corners.</summary>
    public static string Polygon(int sides = 6, double radius = 20)
    {
        // The first corner where the bottom side starts, so that side is level.
        var start = -Math.PI / 2 - Math.PI / sides;
        var names = new List<string> { "rim" };
        names.AddRange(Enumerable.Range(1, sides).Select(k => $"side{k}"));
        var lines = Lines("Polygon", [new(0, 0), new(radius * Math.Cos(start), radius * Math.Sin(start))], Named([.. names]), "", sides);
        lines.AddRange(["coincident rim.center origin", "horizontal side1", $"radius: radius rim = {N(radius)} mm"]);
        return string.Join('\n', lines);
    }

    /// <summary>A slot, centred, along X: <c>centres</c> (how far apart its ends' centres are) and <c>radius</c>.</summary>
    public static string Slot(double centres = 40, double radius = 8)
    {
        var lines = Lines("Slot", [new(-centres / 2, 0), new(centres / 2, 0), new(centres / 2, radius)], Named("top", "right", "bottom", "left"), "");
        lines.AddRange([
            .. CentreLines, "symmetric left.center right.center about centre", "horizontal top",
            $"centres: distance left.center right.center = {N(centres)} mm", $"radius: radius left = {N(radius)} mm",
        ]);
        return string.Join('\n', lines);
    }

    /// <summary>A rounded rectangle, centred: <c>width</c>, <c>height</c> and the corners' <c>radius</c>.</summary>
    public static string RoundedRectangle(double width = 40, double height = 20, double radius = 4)
    {
        var lines = Lines("Rounded rectangle", [new(-width / 2, -height / 2), new(width / 2, height / 2)],
            Named("bottom", "right", "top", "left", "corner1", "corner2", "corner3", "corner4"), "");
        // Lines' rounding is a fifth of the short side; the radius dimension makes it what's asked.
        lines.AddRange([
            .. CentreLines, "symmetric corner1.center corner3.center about centre",
            $"width: distance left.start right = {N(width)} mm", $"height: distance bottom.start top = {N(height)} mm",
            $"radius: radius corner1 = {N(radius)} mm",
        ]);
        return string.Join('\n', lines);
    }

    /// <summary>
    /// A trapezoid, the same both sides, centred: <c>width</c> along the bottom, <c>topWidth</c> along the top (more than the
    /// width makes it wider at the top) and <c>height</c>. Its top line is <c>top</c>, so the top's length can't be too.
    /// </summary>
    public static string Trapezoid(double width = 40, double topWidth = 24, double height = 20)
    {
        // Lines has no trapezoid: sketch mode has no tool for one, so it is drawn here alone. What keeps it the same both
        // sides is a line up its middle, one the maker can see, from the middle of the bottom to the middle of the top.
        Point2D[] corners = [new(-width / 2, -height / 2), new(width / 2, -height / 2), new(topWidth / 2, height / 2), new(-topWidth / 2, height / 2)];
        string[] sides = ["bottom", "right", "top", "left"];
        var lines = sides.Select((side, i) => $"line {side} {P(corners[i])} {P(corners[(i + 1) % 4])}").ToList();
        lines.AddRange(sides.Select((side, i) => $"coincident {side}.end {sides[(i + 1) % 4]}.start"));
        lines.AddRange([
            $"line middle {P(new(0, -height / 2))} {P(new(0, height / 2))} construction",
            "horizontal bottom", "horizontal top", "vertical middle", "midpoint middle.start bottom", "midpoint middle.end top",
            .. CentreLines, "midpoint centre middle",
            $"width: length bottom = {N(width)} mm", $"topWidth: length top = {N(topWidth)} mm", $"height: length middle = {N(height)} mm",
        ]);
        return string.Join('\n', lines);
    }

    /// <summary>A starter by its kind, at its usual sizes (a polygon of so many sides).</summary>
    public static string Of(string kind, int sides = 6) => kind switch
    {
        "Rectangle" => Rectangle(),
        "Circle" => Circle(),
        "Polygon" => Polygon(sides),
        "Slot" => Slot(),
        "Rounded rectangle" => RoundedRectangle(),
        "Trapezoid" => Trapezoid(),
        _ => throw new ArgumentException($"There's no starter sketch called {kind}.", nameof(kind)),
    };
}
