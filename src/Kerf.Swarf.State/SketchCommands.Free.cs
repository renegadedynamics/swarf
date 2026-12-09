using Kerf.Geometry;
using Kerf.Sketching;

namespace Kerf.Swarf.State;

/// <summary>How a sketch stands, for the count in sketch mode's bar: what it says, its tip, and whether it's a problem.</summary>
public sealed record SketchFreedom(string Label, string Tip, bool Problem, int Free);

/// <summary>A way a point of the sketch is free to move, as Kerf says it: where, along which direction (a unit vector),
/// and which coordinate it is ("bottom.start.x", "rim.radius").</summary>
public sealed record SketchFreeWay(Point2D At, Point2D Direction, string Coordinate);

public static partial class SketchCommands
{
    // ----- What's free (C20, editing a sketch in the view: "N free" is a button)

    /// <summary>
    /// How the sketch stands, for the count in the bar: how many degrees of freedom are left ("2 free"), or that it's fully
    /// constrained, or that it isn't solved; and where Kerf didn't count them, that it didn't, never a guess.
    /// </summary>
    public static SketchFreedom Freedom(SketchView view)
    {
        var n = view.Solution.DegreesOfFreedom;
        if (view.State.StartsWith(NotSolved, StringComparison.Ordinal))
        {
            return new("Not solved", $"{view.State} Click to select what's in conflict.", true, 0);
        }

        // Nothing drawn but points held where they are (the origin's, say): nothing for a newcomer to constrain yet, so not
        // "fully constrained", which would read as done.
        if (n == 0 && !Core.Sketching.SketchGeometry.Drawn(view.Solution).Any(e => e is not SketchPoint))
        {
            return new("Nothing drawn yet", "Nothing drawn yet: draw with Line, Rectangle, Circle or another tool, then hold it with constraints and dimensions.", false, 0);
        }

        SketchFreedom counted = n switch
        {
            < 0 => new("Freedom not counted", "Kerf didn't count the degrees of freedom left for this solve, so what's free can't be said.", true, 0),
            0 => new("Fully constrained", "Fully constrained: nothing can move. Every size and place is held.", false, 0),
            _ => new($"{n} free", $"Not fully constrained: {n} degree{(n == 1 ? "" : "s")} of freedom left. Click to select what can still move, " +
                                  "and see which ways.", false, n),
        };

        // Kerf counts the freedoms where curves only just touch, but says it can't be certain of them: said, never shown as
        // if it were sure.
        return n >= 0 && Ambiguous(view) is { } unsure
            ? counted with { Label = $"{counted.Label}, not certain", Tip = $"{counted.Tip} Kerf can't count them here for certain: {unsure}" }
            : counted;
    }

    /// <summary>
    /// The count in the bar clicked: what's still free to move selected, and shown in the view by the ways Kerf says each
    /// of its coordinates can move, so a newcomer can see what to dimension next; with nothing free, that it's fully
    /// constrained; not solved, what's in conflict selected and the solver's words said. What Kerf can't say is said too:
    /// it gives each free coordinate on its own, so a point that can only slide along a slanted line shows both ways.
    /// </summary>
    public static AppState ShowFree(AppState s)
    {
        if (s.Sketching is not { } m || SketchView.Of(s, m.Node) is not { } view)
        {
            return s;
        }

        var freedom = Freedom(view);
        SketchMode Said(SketchMode mode, string text, bool problem) => mode with { Said = new SketchSaid(text, problem) };
        if (view.State.StartsWith(NotSolved, StringComparison.Ordinal))
        {
            var chosen = Selecting(s, m, Conflicting(view));
            return chosen with { Sketching = Said(chosen.Sketching!, view.State, true) };
        }

        if (freedom.Free == 0)
        {
            var words = freedom.Problem || freedom.Label == "Nothing drawn yet" || Ambiguous(view) is not null ? freedom.Tip : "Nothing is free: the sketch is fully constrained.";
            return s with { Sketching = Said(m, words, freedom.Problem) };
        }

        var free = view.Entities.Where(e => e.Free.Count > 0).Select(e => e.Id).ToList();
        if (free.Count == 0)
        {
            // Counted but not named: said as it is, not shown as if nothing moved.
            return s with
            {
                Sketching = Said(m, $"Kerf counts {freedom.Free} degree{(freedom.Free == 1 ? "" : "s")} of freedom left, but didn't say what can move.", true),
            };
        }

        var selected = Selecting(s, m, free);
        var names = free.Count <= 4 ? And(free) : $"{free.Count} things";
        return selected with
        {
            Sketching = Said(selected.Sketching!, $"{freedom.Free} degree{(freedom.Free == 1 ? "" : "s")} of freedom left: {names} can still move, " +
                                                  "selected, the arrows showing which ways. Kerf says each way on its own, so a point that " +
                                                  "only slides along a slanted line shows both. A dimension or a constraint holds one.", false) with { ShowingFree = true },
        };
    }

    // The entities in conflict where a failed solve stopped: those Kerf names, and those the constraints it names hold.
    private static IReadOnlyList<string> Conflicting(SketchView view)
    {
        var named = Core.Sketching.ConstrainedSketches.InConflict(view.Solution.Diagnostics).ToHashSet(StringComparer.Ordinal);
        var held = view.Solution.Sketch.Constraints.Where(c => named.Contains(c.Id)).SelectMany(c => c.References).Select(r => r.Split('.')[0]);
        var entities = view.Entities.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        return [.. named.Concat(held).Where(entities.Contains).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    private static string And(IReadOnlyList<string> items) =>
        items.Count <= 1 ? string.Concat(items) : $"{string.Join(", ", items.Take(items.Count - 1))} and {items[^1]}";

    /// <summary>
    /// The ways the sketch's points are free to move, as Kerf names its free coordinates: a point's x across, its y up
    /// and down, a circle's or an arc's radius out from its centre. Each where the point is now.
    /// </summary>
    public static IReadOnlyList<SketchFreeWay> FreeWays(SketchView view)
    {
        var ways = new List<SketchFreeWay>();
        foreach (var free in view.Solution.FreeEntities)
        {
            foreach (var coordinate in free.Coordinates)
            {
                var cut = coordinate.LastIndexOf('.');
                var (point, axis) = cut < 0 ? (free.Id, coordinate) : (coordinate[..cut], coordinate[(cut + 1)..]);
                switch (axis)
                {
                    case "x" or "y":
                        ways.Add(new SketchFreeWay(view.Solution.Position(point), axis == "x" ? new Point2D(1, 0) : new Point2D(0, 1), coordinate));
                        break;
                    case "radius" when view.Solution.Entity(free.Id) is SketchCircle or SketchArc:
                    {
                        var (centre, radius) = view.Solution.Entity(free.Id) switch
                        {
                            SketchCircle c => (c.Center, c.Radius),
                            SketchArc a => (a.Center, a.Radius),
                            _ => (default(Point2D), 0d),
                        };
                        // Out from the centre, at the arc's middle or a circle's top right, where the radius would grow.
                        var angle = view.Solution.Entity(free.Id) is SketchArc arc
                            ? Math.Atan2(arc.Start.Y - arc.Center.Y, arc.Start.X - arc.Center.X) + arc.SweepAngle.Degrees * Math.PI / 360
                            : Math.PI / 4;
                        var d = new Point2D(Math.Cos(angle), Math.Sin(angle));
                        ways.Add(new SketchFreeWay(new Point2D(centre.X + d.X * radius, centre.Y + d.Y * radius), d, coordinate));
                        break;
                    }

                    case "minor" when view.Solution.Entity(free.Id) is SketchEllipse ellipse && Core.Sketching.SketchGeometry.Quadrants(ellipse) is [_, _, var rim, _]:
                    {
                        // Out from the centre along the minor axis, at its end, where the minor radius would grow.
                        var (dx, dy) = (rim.X - ellipse.Center.X, rim.Y - ellipse.Center.Y);
                        var length = Math.Sqrt(dx * dx + dy * dy);
                        ways.Add(new SketchFreeWay(rim, length > 0 ? new Point2D(dx / length, dy / length) : new Point2D(0, 1), coordinate));
                        break;
                    }
                }
            }
        }

        return ways;
    }
}
