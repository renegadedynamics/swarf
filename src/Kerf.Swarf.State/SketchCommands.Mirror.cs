using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- Mirror: what's selected copied about a line, each copy held symmetric to its original.

    // Mirror chosen: what's selected (its entities: a line's end stands for its line) is what it copies. With nothing
    // selected it says what to do, rather than wait for a click that can't mirror anything.
    private static AppState MirrorTool(AppState s, SketchMode m)
    {
        var view = SketchView.Of(s, m.Node);
        var entities = view is null ? [] : m.Selected.Select(id => id.Split('.')[0]).Distinct(StringComparer.Ordinal)
                                               .Where(id => Core.Sketching.SketchGeometry.Drawn(view.Solution).Any(e => e.Id == id)).ToList();
        if (entities.Count == 0)
        {
            return s with
            {
                Sketching = m with
                {
                    Said = new SketchSaid("Mirror copies what's selected: select the lines, circles, arcs and points to mirror with Select" + KeyText.Hint("sketch.select") + ", Shift adding " +
                                          "to the selection, then choose Mirror.", Problem: true),
                },
            };
        }

        var chosen = m with { Tool = SketchTool.Mirror, Clicks = [], Editing = null, Said = null, Size = null, Held = [], Chosen = entities };
        return Selecting(s with { Sketching = chosen }, chosen, entities);
    }

    // A click with Mirror: the line it lands on is what the selection is mirrored about.
    private static AppState MirrorClick(AppState s, SketchMode m, SketchView view, Point2D at, double tolerance) =>
        EntityAt(view, at, tolerance) is { } axis && view.Solution.Entity(axis) is SketchLine line
            ? Mirror(s, m, view, axis, line.Start, line.End, [])
            : Refuse(s, m, "Mirror copies about a line: click a line (a construction line will do), or choose the X or Y axis in the bar.");

    /// <summary>What's chosen for Mirror mirrored about the X axis (<paramref name="horizontal"/>) or the Y axis, through
    /// the origin: a construction line is drawn along it, fixed, to be what the copies are held symmetric about.</summary>
    public static AppState MirrorAboutAxis(AppState s, bool horizontal)
    {
        if (s.Sketching is not { } m || SketchView.Of(s, m.Node) is not { } view)
        {
            return s;
        }

        if (m.Tool != SketchTool.Mirror)
        {
            var mirroring = MirrorTool(s, m);
            if (mirroring.Sketching is not { Tool: SketchTool.Mirror } chosen)
            {
                return mirroring;
            }

            m = chosen;
        }

        // As long as what's drawn, so it's seen to be the axis; at least 10 mm.
        var reach = Math.Max(Extent(view) / 2 + 5, 10);
        var id = DrawingOf(s, m.Node).NewId(horizontal ? "xaxis" : "yaxis");
        var (a, b) = horizontal ? (new Point2D(-reach, 0), new Point2D(reach, 0)) : (new Point2D(0, -reach), new Point2D(0, reach));
        return Mirror(s, m, view, id, a, b, [$"line {id} {P(a)} {P(b)} construction"], [$"fix {id}"]);
    }

    /// <summary>
    /// The entities chosen copied about a line through two points (its id <paramref name="axis"/>; drawn first, with what
    /// holds it, when it's an axis Swarf adds), each copy held symmetric to its original about it: a point by Symmetric; a
    /// line by its ends, each Symmetric to the original's; a circle by its centre and Equal. An arc's copy turns the other
    /// way, so its start is the original's end mirrored: it's held by its ends, each Symmetric to the original's other,
    /// and Equal; where Kerf can't hold that cleanly (a half circle, whose centre its ends and radius don't place to first
    /// order), by its centre and one end, its sweep left free, and said. Dimensions and constraints aren't copied: the
    /// copies take their sizes and shape from the originals, so changing the original changes the copy.
    /// </summary>
    private static AppState Mirror(AppState s, SketchMode m, SketchView view, string axis, Point2D a, Point2D b, IReadOnlyList<string> axisLines, IReadOnlyList<string>? axisHeld = null)
    {
        var d = Unit(Minus(b, a));
        Point2D Reflect(Point2D p)
        {
            var foot = Plus(a, d, Dot(Minus(p, a), d));
            return new Point2D(2 * foot.X - p.X, 2 * foot.Y - p.Y);
        }

        // New ids, each free among everything the sketch has, the axis (drawn first, with them) and every one given here.
        var naming = DrawingOf(s, m.Node).Namer([axis]);
        string Id(string stem) => naming.Next(stem);

        // Only what the sketch has now (sketch mode keeps its choice true of the sketch, Kept; this is the last guard, as
        // asking Kerf for an entity it hasn't got throws).
        var copies = m.Chosen.Where(id => id != axis && Core.Sketching.SketchGeometry.Drawn(view.Solution).Any(e => e.Id == id)).ToList();
        if (copies.Count == 0)
        {
            return Refuse(s, m, $"{axis} is the only thing selected, and a line can't be mirrored about itself: select what to mirror as well.");
        }

        var entities = new List<string>(axisLines);
        var held = new List<string>(axisHeld ?? []);
        var arcs = new List<(string Original, string Copy)>();
        var ellipses = new List<(string Original, string Copy)>();
        var made = new List<string>();
        foreach (var id in copies)
        {
            var construction = view.Drawing.IsConstruction(id) ? " construction" : "";
            switch (Core.Sketching.SketchGeometry.Drawn(view.Solution).First(e => e.Id == id))
            {
                case SketchPoint p:
                {
                    var copy = Id("point");
                    entities.Add($"point {copy} {P(Reflect(p.Position))}{construction}");
                    held.Add($"symmetric {id} {copy} about {axis}");
                    made.Add(copy);
                    break;
                }

                case SketchLine l:
                {
                    var copy = Id("line");
                    entities.Add($"line {copy} {P(Reflect(l.Start))} {P(Reflect(l.End))}{construction}");
                    held.AddRange([$"symmetric {id}.start {copy}.start about {axis}", $"symmetric {id}.end {copy}.end about {axis}"]);
                    made.Add(copy);
                    break;
                }

                case SketchCircle c:
                {
                    var copy = Id("circle");
                    entities.Add($"circle {copy} {P(Reflect(c.Center))} {N(c.Radius)}{construction}");
                    held.AddRange([$"symmetric {id}.center {copy}.center about {axis}", $"equal {id} {copy}"]);
                    made.Add(copy);
                    break;
                }

                case SketchArc arc:
                {
                    var copy = Id("arc");
                    entities.Add($"arc {copy} {P(Reflect(arc.Center))} {P(Reflect(arc.End))} {P(Reflect(arc.Start))}{construction}");
                    arcs.Add((id, copy));
                    made.Add(copy);
                    break;
                }

                case SketchEllipse e:
                {
                    // Its centre and its major axis's end mirrored; its minor radius drawn as the original's, but free, as Kerf
                    // has no Equal for ellipses (said below).
                    var copy = Id("ellipse");
                    entities.Add($"ellipse {copy} {P(Reflect(e.Center))} {P(Reflect(e.MajorAxisEnd))} {N(e.MinorRadius)}{construction}");
                    held.AddRange([$"symmetric {id}.center {copy}.center about {axis}", $"symmetric {id}.major {copy}.major about {axis}"]);
                    ellipses.Add((id, copy));
                    made.Add(copy);
                    break;
                }

                case SketchSpline spline:
                {
                    // Each control point mirrored, in the same order: the copy runs the same way along its points.
                    var copy = Id("spline");
                    entities.Add($"spline {copy} {string.Join(' ', spline.ControlPoints.Select(q => P(Reflect(q))))}{construction}");
                    for (var i = 0; i < spline.ControlPoints.Length; i++)
                    {
                        var name = Core.Sketching.SketchGeometry.ControlPoint(i, spline.ControlPoints.Length);
                        held.Add($"symmetric {id}.{name} {copy}.{name} about {axis}");
                    }

                    made.Add(copy);
                    break;
                }
            }
        }

        var count = copies.Count == 1 ? copies[0] : $"{copies.Count} things";
        var after = m with { Tool = SketchTool.Select, Chosen = [], Clicks = [], Selected = made };
        AppState Try(bool whole, out bool refused)
        {
            var lines = new List<string>(held);
            foreach (var (original, copy) in arcs)
            {
                lines.AddRange(whole
                    ? [$"symmetric {original}.start {copy}.end about {axis}", $"symmetric {original}.end {copy}.start about {axis}", $"equal {original} {copy}"]
                    : [$"symmetric {original}.center {copy}.center about {axis}", $"symmetric {original}.start {copy}.end about {axis}"]);
            }

            var said = $"Mirrored {count} about {axis}: {string.Join(", ", made)}, each held symmetric to its original, so moving or resizing one moves the other. " +
                       "Dimensions weren't copied: the copies take their sizes from the originals.";
            if (!whole)
            {
                said += $" {(arcs.Count == 1 ? $"The copy of {arcs[0].Original} is" : "The arcs' copies are")} held by the centre and one end only, and free to change " +
                        "how far round they go: Kerf can't hold the whole of an arc's mirror copy here without holding part of it twice. Hold that with a constraint if it matters.";
            }

            if (ellipses.Count > 0)
            {
                said += $" {(ellipses.Count == 1 ? $"The copy of {ellipses[0].Original}'s" : "The ellipses' copies'")} minor radius is drawn as the original's but " +
                        "free to change: Kerf has no Equal for ellipses. Give both the same Minor radius dimension if it matters.";
            }

            var done = Commit(s, m, "Mirror", new Rewrite { Entities = entities, Constraints = lines }, said, [], after);
            refused = ReferenceEquals(done.Graph, s.Graph);
            return done;
        }

        var result = Try(whole: true, out var failed);
        if (failed && arcs.Count > 0)
        {
            result = Try(whole: false, out _);
        }

        return result.Sketching is { Tool: SketchTool.Select } done ? Selecting(result, done, made) : result;
    }
}
