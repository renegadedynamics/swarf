using System.Numerics;
using Kerf.Geometry;
using Kerf.Swarf.Scene;
using SketchDrawing = Kerf.Swarf.Core.Sketching.Drawing;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- The drawing tools' own geometry, and their choices (the sketch tools every rival has, 20 November 2026)

    /// <summary>How many clicks a drawing tool takes to finish its shape.</summary>
    private static int Needed(SketchTool tool) => tool switch
    {
        SketchTool.Point => 1,
        SketchTool.Line or SketchTool.Rectangle or SketchTool.Circle or SketchTool.TangentArc or SketchTool.Polygon or SketchTool.RoundedRectangle
            or SketchTool.CentreRectangle => 2,
        _ => 3,
    };

    /// <summary>Whether a tool changes what's drawn rather than drawing something new: its clicks pick what to change.</summary>
    public static bool Edits(SketchTool tool) => tool is SketchTool.Fillet or SketchTool.Mirror or SketchTool.Trim or SketchTool.Extend;

    /// <summary>The fewest and the most sides the Polygon tool draws.</summary>
    public const int FewestSides = 3, MostSides = 64;

    /// <summary>The Polygon tool's number of sides set (typed, or chosen in the bar), within 3 to 64; said in the bar.</summary>
    public static AppState Sides(AppState s, int sides) => s.Sketching is { } m
        ? s with { Sketching = m with { Sides = Math.Clamp(sides, FewestSides, MostSides), Size = null, Said = null } }
        : s;

    /// <summary>The Polygon tool's number of sides one more or one fewer (+ and −), within 3 to 64.</summary>
    public static AppState StepSides(AppState s, int by) => s.Sketching is { } m ? Sides(s, m.Sides + by) : s;

    /// <summary>Whether the Polygon tool draws round its circle (its sides touching it, sized across the flats) or in it
    /// (its corners on it, sized across the corners).</summary>
    public static AppState Circumscribe(AppState s, bool round) =>
        s.Sketching is { } m ? s with { Sketching = m with { Circumscribed = round, Clicks = m.Tool == SketchTool.Polygon ? [] : m.Clicks } } : s;

    /// <summary>
    /// The arc through three points, from the first to the second by way of the third: its centre, start and end,
    /// counter-clockwise as Kerf takes arcs, and whether that's reversed (the first point is its end). Null where there's
    /// none: the three in line, or two of them in one place.
    /// </summary>
    public static (Point2D Centre, Point2D Start, Point2D End, bool Reversed)? ThreePoint(Point2D a, Point2D b, Point2D through)
    {
        // The centre is where the perpendicular bisectors of ab and a-through meet.
        var (bx, by) = (b.X - a.X, b.Y - a.Y);
        var (cx, cy) = (through.X - a.X, through.Y - a.Y);
        var d = 2 * (bx * cy - by * cx);
        var scale = Math.Max(bx * bx + by * by, cx * cx + cy * cy);
        // In line within about 0.06° as seen from the first point (or two points in one place): no arc.
        if (scale == 0 || Math.Abs(d) <= 2e-3 * scale || Distance(b, through) <= 1e-9 * Math.Sqrt(scale))
        {
            return null;
        }

        var (b2, c2) = (bx * bx + by * by, cx * cx + cy * cy);
        var centre = new Point2D(a.X + (cy * b2 - by * c2) / d, a.Y + (bx * c2 - cx * b2) / d);
        // Counter-clockwise from a to b passes through the third point when it's to the right of a → b, d < 0 (d is twice
        // the signed area of a, b, through); to the left, the arc runs counter-clockwise from b back to a.
        return d < 0 ? (centre, a, b, false) : (centre, b, a, true);
    }

    /// <summary>The preview's strokes for lines of the drawing: each line, circle and arc among them, in the preview's
    /// style (construction too, as it helps to see where a polygon's circle goes).</summary>
    private static IEnumerable<SketchStroke> Outline(IEnumerable<string> lines)
    {
        static Vector3 V(Point2D p) => new((float)p.X, (float)p.Y, 0);
        foreach (var line in lines)
        {
            var words = line.Split(' ');
            if (words.Length < 3 || !SketchDrawing.Entities.Contains(words[0]))
            {
                continue;
            }

            var points = PointsIn(line);
            switch (words[0])
            {
                case "line" when points.Count >= 2:
                    yield return new SketchStroke(V(points[0]), V(points[1]), SketchMark.Preview);
                    break;
                case "circle" when points.Count >= 1 && double.TryParse(RadiusIn(line), System.Globalization.CultureInfo.InvariantCulture, out var r):
                    foreach (var stroke in Ring(points[0], r, 0, 360))
                    {
                        yield return stroke;
                    }

                    break;
                case "arc" when points.Count >= 3:
                {
                    var (c, a, b) = (points[0], points[1], points[2]);
                    var from = Math.Atan2(a.Y - c.Y, a.X - c.X) * 180 / Math.PI;
                    var sweep = Math.Atan2(b.Y - c.Y, b.X - c.X) * 180 / Math.PI - from;
                    while (sweep <= 0)
                    {
                        sweep += 360;
                    }

                    foreach (var stroke in Ring(c, Distance(c, a), from, sweep))
                    {
                        yield return stroke;
                    }

                    break;
                }
            }
        }
    }

    // The points written in a line of the drawing, "(x, y)", in order.
    private static List<Point2D> PointsIn(string line)
    {
        var points = new List<Point2D>();
        var at = 0;
        while ((at = line.IndexOf('(', at)) >= 0 && line.IndexOf(')', at) is var close and > 0)
        {
            if (line[(at + 1)..close].Split(',') is [var x, var y] &&
                double.TryParse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var px) &&
                double.TryParse(y, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var py))
            {
                points.Add(new Point2D(px, py));
            }

            at = close + 1;
        }

        return points;
    }

    // A circle's radius as written in its line: the word after its centre.
    private static string RadiusIn(string line) => line[(line.IndexOf(')', StringComparison.Ordinal) + 1)..].Trim().Split(' ')[0];
}
