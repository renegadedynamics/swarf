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
        // As many as the maker clicks: finished by Enter, a double-click, or a click on its first point (SplineClick).
        SketchTool.Spline => int.MaxValue,
        _ => 3,
    };

    /// <summary>The fewest control points the Spline tool finishes a spline with: three, a quadratic (Drawing).</summary>
    public const int FewestSplinePoints = SketchDrawing.FewestSplinePoints;

    // The relation of the Spline tool's last click where it closes the spline, on its first point.
    private const string ClosingClick = "close";

    /// <summary>
    /// A click for the Spline tool: the next control point; or, on the last one again (the second click of a double-click
    /// is one), the spline finished there; or, on the first one with three or more clicked, the spline closed. Too few to
    /// finish is said, and the clicks kept. What's clicked is held in sketch mode, the view's, until the spline is added in
    /// one undo step: the store goes on taking every command meanwhile.
    /// </summary>
    private static AppState SplineClick(AppState s, SketchMode m, SketchClick click, double tolerance, bool snapping)
    {
        var c = m.Clicks;
        if (c.Count > 0 && Distance(c[^1].At, click.At) <= tolerance)
        {
            return FinishSpline(s, m, c, tolerance, snapping);
        }

        if (c.Count > 0 && Distance(c[0].At, click.At) <= tolerance)
        {
            // On the first point: closed, with three or more; with fewer there's nothing to close round, said, and no
            // point added there (a spline can't end where it began without closing).
            return c.Count >= FewestSplinePoints
                ? FinishSpline(s, m, [.. c, click with { Relation = ClosingClick, Reference = null }], tolerance, snapping)
                : s with
                {
                    Sketching = m with
                    {
                        Said = new SketchSaid($"Closing a spline needs {FewestSplinePoints} or more control points before the click on the first: " +
                                              $"it has {c.Count}. Click {FewestSplinePoints - c.Count} more elsewhere first.", Problem: true),
                    },
                };
        }

        return s with { Sketching = m with { Clicks = [.. c, click], Said = null } };
    }

    /// <summary>Whether the Spline tool has a spline being drawn, for Enter to finish it: with too few points, Enter says
    /// so, never does nothing.</summary>
    public static bool DrawingSpline(AppState s) => s.Sketching is { Tool: SketchTool.Spline, Clicks.Count: > 0, Size: null, Editing: null };

    /// <summary>Whether the Spline tool has enough control points clicked to finish.</summary>
    public static bool CanFinish(AppState s) => DrawingSpline(s) && s.Sketching!.Clicks.Count >= FewestSplinePoints;

    /// <summary>Enter while a spline is drawn: it's added with the control points clicked so far, open; with too few,
    /// said.</summary>
    public static AppState FinishSpline(AppState s, double tolerance = 0, bool snapping = true) =>
        s.Sketching is { Tool: SketchTool.Spline } m ? FinishSpline(s, m, m.Clicks, tolerance, snapping) : s;

    private static AppState FinishSpline(AppState s, SketchMode m, IReadOnlyList<SketchClick> clicks, double tolerance, bool snapping)
    {
        var points = clicks.Count(k => k.Relation != ClosingClick);
        if (points < FewestSplinePoints)
        {
            var more = FewestSplinePoints - points;
            return s with
            {
                Sketching = m with
                {
                    Said = new SketchSaid($"A spline needs {FewestSplinePoints} or more control points: click {more} more{(points == 0 ? "" : $" (it has {points})")}, " +
                                          "or press Esc to stop.", Problem: true),
                },
            };
        }

        var (shaped, inferred, _, held) = Shape(s, m, [.. clicks], snapping, tolerance);
        var edited = AddHeld(s, m.Node, Admitted(s, m.Node, shaped, inferred), held);
        return edited with { Sketching = (edited.Sketching ?? m) with { Clicks = [], Held = [] } };
    }

    /// <summary>
    /// The ellipse three clicks draw: its centre, the end of its major axis, and its minor radius. The second click gives
    /// one axis's end; the third, how far the other reaches (its distance from the first axis). Whichever reaches further is
    /// the major axis, so the ellipse's major radius is always the larger, as its name says. Null where there's none: the
    /// second click on the centre, or the third on the line of the first axis.
    /// </summary>
    public static (Point2D Centre, Point2D Major, double Minor)? EllipseOf(Point2D centre, Point2D axis, Point2D reach)
    {
        var (mx, my) = (axis.X - centre.X, axis.Y - centre.Y);
        var a = Math.Sqrt(mx * mx + my * my);
        if (a <= 1e-9)
        {
            return null;
        }

        var (ux, uy) = (mx / a, my / a);
        var across = (reach.X - centre.X) * -uy + (reach.Y - centre.Y) * ux; // signed distance from the first axis
        var b = Math.Abs(across);
        if (b <= 1e-6 * a)
        {
            return null;
        }

        if (b <= a)
        {
            return (centre, axis, b);
        }

        // The other axis reaches further: it is the major, towards the side the third click was on.
        var side = Math.Sign(across);
        return (centre, new Point2D(centre.X - uy * b * side, centre.Y + ux * b * side), a);
    }

    /// <summary>
    /// The drawing's lines for an ellipse and its axes: the ellipse, then its major axis and its minor axis as construction
    /// lines through its centre, each held there (the major's end on the ellipse's own, its middle the centre; the minor's
    /// middle the centre, square to the major, its end on the ellipse), so their four ends are the ellipse's quadrant
    /// points, to snap to, join and dimension, and they take away none of its five freedoms.
    /// </summary>
    private static IEnumerable<string> EllipseLines(string id, Point2D centre, Point2D major, double minor, string construction, Func<string, string> name)
    {
        var (mx, my) = (major.X - centre.X, major.Y - centre.Y);
        var a = Math.Sqrt(mx * mx + my * my);
        var (nx, ny) = (-my / a * minor, mx / a * minor);
        var (majorAxis, minorAxis) = (name($"{id}_major_axis"), name($"{id}_minor_axis"));
        yield return $"ellipse {id} {P(centre)} {P(major)} {N(minor)}{construction}";
        yield return $"line {majorAxis} {P(new Point2D(centre.X - mx, centre.Y - my))} {P(major)} construction";
        yield return $"line {minorAxis} {P(new Point2D(centre.X - nx, centre.Y - ny))} {P(new Point2D(centre.X + nx, centre.Y + ny))} construction";
        yield return $"coincident {majorAxis}.end {id}.major";
        yield return $"midpoint {id}.center {majorAxis}";
        yield return $"midpoint {id}.center {minorAxis}";
        yield return $"perpendicular {minorAxis} {id}";
        yield return $"on {minorAxis}.end {id}";
    }

    /// <summary>Whether a tool changes what's drawn rather than drawing something new: its clicks pick what to change.</summary>
    public static bool Edits(SketchTool tool) => tool is SketchTool.Fillet or SketchTool.Mirror or SketchTool.Trim or SketchTool.Extend or SketchTool.PatternLine or SketchTool.PatternCircle or SketchTool.Offset;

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
                // Drawn by Kerf's own entity of each, so the preview is the very curve the click adds.
                case "ellipse" when points.Count >= 2 && Distance(points[0], points[1]) > 0 &&
                                    double.TryParse(line[(line.LastIndexOf(')') + 1)..].Trim().Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture, out var minor) && minor > 0:
                    foreach (var stroke in Along(new Kerf.Sketching.ConstrainedSketch().Ellipse("preview", points[0], points[1], minor).Entity("preview")))
                    {
                        yield return stroke;
                    }

                    break;
                case "spline" when points.Count >= FewestSplinePoints:
                    foreach (var stroke in Along(new Kerf.Sketching.ConstrainedSketch().Spline("preview", points, SketchDrawing.SplineDegree(points.Count)).Entity("preview")))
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

    // A curve of any kind as the preview's strokes, along it.
    private static IEnumerable<SketchStroke> Along(Kerf.Sketching.SketchEntity entity)
    {
        static Vector3 V(Point2D p) => new((float)p.X, (float)p.Y, 0);
        var path = Core.Sketching.SketchGeometry.Path(entity);
        for (var i = 0; i + 1 < path.Count; i++)
        {
            yield return new SketchStroke(V(path[i]), V(path[i + 1]), SketchMark.Preview);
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
