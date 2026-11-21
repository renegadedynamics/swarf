// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever a sketch has a model edge: so the app and the exported code start the solve, name a
// line's ends and check sides by the very same code, not two copies that could drift apart. It uses only Kerf and System,
// with names written in full where the exported file has no using for them.
using Kerf.Geometry;
using Kerf.Sketching;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// How a sketch keeps the side of every signed relation when the model under it changes (D11 and C20, as the directing
/// session decided after the second review of F11b). Kerf's solve keeps the side of a point's distance from a line, of a
/// horizontal or vertical distance, of an angle's sense and of a tangency as they are where the solve <b>starts</b>, and the
/// solve starts from the sketch as it was last drawn, stored with where each model edge then was (the snapshot). A model
/// edge can since have moved, so:
/// <list type="number">
/// <item><b>The start</b> (<see cref="Start"/>): the drawing as stored, with one exact correction. Each point that a driving
/// distance holds from a model edge's line starts moved across that line by exactly as much as the line has moved across
/// itself since the snapshot, so it starts on the side, and at the distance, it was drawn at. Nothing else moves: not the
/// entity's other points, not what is joined to it, not what is held to a model edge by a constraint that fixes no side.</item>
/// <item><b>A line's ends</b> (<see cref="Ends"/>): where a model edge's place is stored, its start is the end nearer where
/// its start was; the geometry's rule (smaller x, then smaller y) decides only where nothing is stored yet.</item>
/// <item><b>The check</b> (<see cref="Flips"/>): after the solve, every signed relation's side in the solution is compared
/// with its side in the snapshot (a model edge taken as it was then and as it is now). Any that has changed is said: a
/// warning in the app, an exception in exported code. One start, one solve, an honest check: no retry.</item>
/// </list>
/// </summary>
internal static class SketchSides
{
    // <exported>
    /// <summary>Where a model edge was when the sketch was last drawn, in the sketch's own coordinates: a line's start and
    /// end; a circle's centre and radius; an arc's centre, start and end. Nothing stored is all null: nothing is followed.</summary>
    public sealed record Was(string Id, Point2D? Start = null, Point2D? End = null, Point2D? Center = null, double? Radius = null);

    /// <summary>A relation whose side has changed since the sketch was last drawn: its constraint's id, the geometry that went
    /// across, what it went across (a model edge, a line, the origin), and the words that say so.</summary>
    public sealed record Flip(string Constraint, string Geometry, string About, string Words);

    // How far from a line a point must be to be on a side of it: within this, it is on the line and has no side to keep.
    private const double OnTheLine = 1e-6;

    /// <summary>
    /// A line seen in a sketch as a model edge, its ends named: where its place is stored, start is the end nearer where
    /// the start was (judged on both ends together, so a turn of a hair swaps nothing); where nothing is stored, or the two
    /// ends are as near either way (a line turned a quarter about its middle), the geometry's rule: start is the end with
    /// the smaller x, or, where the two differ in x by no more than the tolerance, the smaller y. Unclear says that the
    /// stored place couldn't decide, which the caller must say.
    /// </summary>
    public static (Point2D Start, Point2D End, bool Unclear) Ends(Point2D a, Point2D b, Was? was)
    {
        var unclear = false;
        if (was is { Start: { } s0, End: { } e0 })
        {
            var kept = Apart(a, s0) + Apart(b, e0);
            var swapped = Apart(a, e0) + Apart(b, s0);
            // Told apart by more than a thousandth of the line's length: a turn of a hair, or a slide along, can't swing it.
            var margin = System.Math.Max(ConstrainedSketch.Tolerance, 1e-3 * System.Math.Max(Apart(a, b), Apart(s0, e0)));
            if (System.Math.Abs(kept - swapped) > margin)
            {
                return kept < swapped ? (a, b, false) : (b, a, false);
            }

            unclear = true;
        }

        var backwards = System.Math.Abs(a.X - b.X) <= ConstrainedSketch.Tolerance ? a.Y > b.Y : a.X > b.X;
        return backwards ? (b, a, unclear) : (a, b, unclear);
    }

    /// <summary>
    /// The sketch to solve from: as drawn, each point that a driving distance holds from a model edge's line (a point, a
    /// line's or an arc's end or centre; or, of two lines, the start of the first, or the second line whole where the
    /// model edge is first, as Kerf measures them) moved across that line by as much as the line has moved across itself
    /// since <paramref name="was"/>, so it starts on the side and at the distance it was drawn at. A point held so from
    /// several edges takes the one move that best fits them all (each exactly, where the edges cross).
    /// </summary>
    public static ConstrainedSketch Start(ConstrainedSketch sketch, System.Collections.Generic.IReadOnlyList<Was> was)
    {
        var rows = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<(double Nx, double Ny, double D)>>(System.StringComparer.Ordinal);
        var order = new System.Collections.Generic.List<string>(); // the points in the constraints' order, so the same sketch starts the same way
        void Ask(string point, double nx, double ny, double d)
        {
            if (!rows.TryGetValue(point, out var list))
            {
                rows[point] = list = [];
                order.Add(point);
            }

            list.Add((nx, ny, d));
        }

        foreach (var c in sketch.Constraints)
        {
            if (c.Kind != SketchConstraintKind.Distance || c.IsDriven || c.References.Length != 2)
            {
                continue;
            }

            var first = EdgeLine(sketch, c.References[0], was);
            var second = EdgeLine(sketch, c.References[1], was);
            if ((first is null) == (second is null))
            {
                continue; // neither is a model edge's line followed, or both are, and neither moves
            }

            var (edge, other, edgeFirst) = first is { } f ? (f, c.References[1], true) : (second!.Value, c.References[0], false);
            if (IsDrawnLine(sketch, other))
            {
                if (!edgeFirst)
                {
                    // From the drawn line's start to the edge's line.
                    AskAcross(other + ".start", edge);
                    continue;
                }

                // From the edge's start to the drawn line's line: the drawn line moved across itself, both its ends, so the
                // edge's start keeps its side of it and its distance from it.
                var (a, b) = (sketch.Position(other + ".start"), sketch.Position(other + ".end"));
                var (nx, ny) = Normal(a, b);
                var then = nx * (edge.ThenA.X - a.X) + ny * (edge.ThenA.Y - a.Y);
                var now = nx * (edge.NowA.X - a.X) + ny * (edge.NowA.Y - a.Y);
                Ask(other + ".start", nx, ny, now - then);
                Ask(other + ".end", nx, ny, now - then);
                continue;
            }

            if (IsDrawnPoint(sketch, other))
            {
                AskAcross(other, edge);
            }
        }

        foreach (var point in order)
        {
            var (x, y) = Fit(rows[point]);
            if (x != 0 || y != 0)
            {
                var p = sketch.Position(point);
                sketch = sketch.WithPoint(point, new Point2D(p.X + x, p.Y + y));
            }
        }

        return sketch;

        // A point's move across the edge's line as it is now, so it is as far from it, on the same side, as it was from the
        // edge as it was then.
        void AskAcross(string point, (Point2D ThenA, Point2D ThenB, Point2D NowA, Point2D NowB) edge)
        {
            var p = sketch.Position(point);
            var (tx, ty) = Normal(edge.ThenA, edge.ThenB);
            var (nx, ny) = Normal(edge.NowA, edge.NowB);
            var then = tx * (p.X - edge.ThenA.X) + ty * (p.Y - edge.ThenA.Y);
            var now = nx * (p.X - edge.NowA.X) + ny * (p.Y - edge.NowA.Y);
            Ask(point, nx, ny, then - now);
        }
    }

    /// <summary>
    /// Every signed relation of the sketch whose side in <paramref name="solution"/> isn't its side in the snapshot:
    /// <paramref name="drawn"/> is the sketch as stored (its model edges where they are now, and <paramref name="was"/>
    /// where they were then). A point's distance from a line, of a point or a line's start; a horizontal or vertical
    /// distance; an angle's sense; a tangency's side (a line's side of a circle's centre; two circles outside each other or
    /// one inside). Driving ones, which Kerf keeps as they start, and driven ones, which hold nothing and so can go anywhere:
    /// the snapshot is a solved drawing, so a measurement that now reads the other way has changed. Each pair of geometry
    /// and what it went across, once.
    /// </summary>
    public static System.Collections.Generic.IReadOnlyList<Flip> Flips(ConstrainedSketch drawn, System.Collections.Generic.IReadOnlyList<Was> was, SketchSolution solution)
    {
        var flips = new System.Collections.Generic.List<Flip>();
        foreach (var c in drawn.Constraints)
        {
            var refs = c.References;
            if (refs.Length < 2)
            {
                continue;
            }

            Flip? flip = c.Kind switch
            {
                SketchConstraintKind.Distance => DistanceFlip(drawn, was, solution, c.Id, refs[0], refs[1]),
                SketchConstraintKind.HorizontalDistance => AxisFlip(drawn, was, solution, c.Id, refs[0], refs[1], 0),
                SketchConstraintKind.VerticalDistance => AxisFlip(drawn, was, solution, c.Id, refs[0], refs[1], 1),
                SketchConstraintKind.Angle => AngleFlip(drawn, was, solution, c.Id, refs[0], refs[1]),
                SketchConstraintKind.Tangent => TangentFlip(drawn, was, solution, c.Id, refs[0], refs[1]),
                _ => null,
            };
            if (flip is not null && !System.Linq.Enumerable.Any(flips, x => x.Geometry == flip.Geometry && x.About == flip.About))
            {
                flips.Add(flip);
            }
        }

        return flips;
    }

    /// <summary>
    /// The exported code's solve of a sketch with model edges (C9): from the start <see cref="Start"/> makes, once, and then
    /// the check <see cref="Flips"/> makes; a side changed throws, naming the geometry and what it went across, since
    /// exported code has no warnings to show. A solve that fails throws as any exported solve does.
    /// </summary>
    public static SketchSolution Solve(ConstrainedSketch sketch, Was[] was)
    {
        var solution = Start(sketch, was).Solve().Value;
        var flips = Flips(sketch, was, solution);
        return flips.Count == 0 ? solution
            : throw new System.InvalidOperationException(string.Join(" ", System.Linq.Enumerable.Select(flips, f => $"{f.Words} (swarf.sketch-side-changed).")));
    }

    // A reference that is a followed model edge's line: the line as it was then, and as it is now in the sketch.
    private static (Point2D ThenA, Point2D ThenB, Point2D NowA, Point2D NowB)? EdgeLine(ConstrainedSketch sketch, string reference, System.Collections.Generic.IReadOnlyList<Was> was) =>
        !reference.Contains('.', System.StringComparison.Ordinal) && WasOf(was, reference) is { Start: { } s0, End: { } e0 } &&
        sketch.Contains(reference) && sketch.Entity(reference) is SketchLine { IsReference: true } now
            ? (s0, e0, now.Start, now.End)
            : null;

    private static Was? WasOf(System.Collections.Generic.IReadOnlyList<Was> was, string reference)
    {
        var head = Head(reference);
        return System.Linq.Enumerable.FirstOrDefault(was, w => w.Id == head && (w.Start is not null || w.Center is not null));
    }

    private static string Head(string reference) =>
        reference.Contains('.', System.StringComparison.Ordinal) ? reference[..reference.IndexOf('.', System.StringComparison.Ordinal)] : reference;

    private static bool IsDrawnLine(ConstrainedSketch sketch, string reference) =>
        !reference.Contains('.', System.StringComparison.Ordinal) && sketch.Contains(reference) && sketch.Entity(reference) is SketchLine { IsReference: false };

    // A point of the maker's own geometry (never of a model edge, nor the origin, which the solve never moves).
    private static bool IsDrawnPoint(ConstrainedSketch sketch, string reference) =>
        sketch.Contains(Head(reference)) && sketch.Entity(Head(reference)) is { IsReference: false } entity &&
        (reference.Contains('.', System.StringComparison.Ordinal) || entity is SketchPoint);

    private static double Apart(Point2D a, Point2D b) => System.Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

    // A line's unit normal, to its left: n · (P − A) is P's signed distance from it, Kerf's cross(B − A, P − A)/|B − A|.
    private static (double X, double Y) Normal(Point2D a, Point2D b)
    {
        var length = Apart(a, b);
        return length == 0 ? (0, 0) : (-(b.Y - a.Y) / length, (b.X - a.X) / length);
    }

    /// <summary>The one move that best fits what the rows ask (each n · move = d), in least squares; along a direction none
    /// of them says anything about, no move.</summary>
    private static (double X, double Y) Fit(System.Collections.Generic.IReadOnlyList<(double Nx, double Ny, double D)> rows)
    {
        double a = 0, b = 0, c = 0, bx = 0, by = 0;
        foreach (var (nx, ny, d) in rows)
        {
            (a, b, c, bx, by) = (a + nx * nx, b + nx * ny, c + ny * ny, bx + nx * d, by + ny * d);
        }

        var trace = a + c;
        if (trace < 1e-12)
        {
            return (0, 0);
        }

        var det = a * c - b * b;
        if (det > 1e-9 * trace * trace)
        {
            return ((c * bx - b * by) / det, (a * by - b * bx) / det);
        }

        // Every row asks along one direction (the lines are parallel): moved along it only, by the mean of what they ask.
        var (ux, uy) = a >= c ? (a, b) : (b, c);
        var length = System.Math.Sqrt(ux * ux + uy * uy);
        (ux, uy) = (ux / length, uy / length);
        var along = (ux * bx + uy * by) / trace;
        return (ux * along, uy * along);
    }

    // ----- Where a reference is, in the snapshot and in the solution

    // A point, then: a model edge's from where it was stored; the maker's (or the origin) where the drawing has it.
    private static Point2D? PointThen(ConstrainedSketch drawn, System.Collections.Generic.IReadOnlyList<Was> was, string reference)
    {
        if (WasOf(was, reference) is { } w)
        {
            var part = reference.Contains('.', System.StringComparison.Ordinal) ? reference[(reference.IndexOf('.', System.StringComparison.Ordinal) + 1)..] : "";
            return part switch { "start" => w.Start, "end" => w.End, "center" => w.Center, _ => null };
        }

        return drawn.Contains(Head(reference)) && (reference.Contains('.', System.StringComparison.Ordinal) || drawn.Entity(reference) is SketchPoint)
            ? drawn.Position(reference) : null;
    }

    private static Point2D? PointNow(SketchSolution solution, string reference)
    {
        try
        {
            return solution.Position(reference);
        }
        catch (System.ArgumentException)
        {
            return null; // not a point: nothing to compare
        }
    }

    // A line, then and now.
    private static (Point2D A, Point2D B)? LineThen(ConstrainedSketch drawn, System.Collections.Generic.IReadOnlyList<Was> was, string reference) =>
        reference.Contains('.', System.StringComparison.Ordinal) ? null
        : WasOf(was, reference) is { } w ? (w is { Start: { } s, End: { } e, Center: null } ? (s, e) : null)
        : drawn.Contains(reference) && drawn.Entity(reference) is SketchLine l ? (l.Start, l.End) : null;

    private static (Point2D A, Point2D B)? LineNow(SketchSolution solution, string reference) =>
        !reference.Contains('.', System.StringComparison.Ordinal) && Entity(solution, reference) is SketchLine l ? (l.Start, l.End) : null;

    // A circle or an arc, then and now: its centre and radius.
    private static (Point2D C, double R)? RoundThen(ConstrainedSketch drawn, System.Collections.Generic.IReadOnlyList<Was> was, string reference) =>
        reference.Contains('.', System.StringComparison.Ordinal) ? null
        : WasOf(was, reference) is { } w ? (w.Center is { } c ? (c, w.Radius ?? (w.Start is { } s ? Apart(c, s) : 0)) : null)
        : drawn.Contains(reference) ? Round(drawn.Entity(reference)) : null;

    private static (Point2D C, double R)? RoundNow(SketchSolution solution, string reference) =>
        reference.Contains('.', System.StringComparison.Ordinal) ? null : Round(Entity(solution, reference));

    private static (Point2D C, double R)? Round(SketchEntity? entity) => entity switch
    {
        SketchCircle c => (c.Center, c.Radius),
        SketchArc a => (a.Center, a.Radius),
        _ => null,
    };

    private static SketchEntity? Entity(SketchSolution solution, string id) =>
        System.Linq.Enumerable.FirstOrDefault(solution.Entities, e => e.Id == id);

    private static double Cross(Point2D a, Point2D b, Point2D p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);

    // A signed distance from a line, by its length, so that "on the line" means the same for every line.
    private static double SideOf((Point2D A, Point2D B) line, Point2D p) =>
        Apart(line.A, line.B) == 0 ? 0 : Cross(line.A, line.B, p) / Apart(line.A, line.B);

    private static bool Changed(double then, double now) =>
        System.Math.Abs(then) > OnTheLine && System.Math.Abs(now) > OnTheLine && then > 0 != now > 0;

    // What a reference is called in the words: its geometry's name, or the origin.
    private static string Called(string reference) => Head(reference) == "origin" ? "the origin" : Head(reference);

    // Of two references, which is the geometry that went across: the maker's own, rather than a model edge or the origin.
    private static (string Geometry, string About) Mover(ConstrainedSketch drawn, string first, string second) =>
        drawn.Contains(Head(first)) && drawn.Entity(Head(first)).IsReference && !(drawn.Contains(Head(second)) && drawn.Entity(Head(second)).IsReference)
            ? (Head(second), Called(first))
            : (Head(first), Called(second));

    private static Flip? DistanceFlip(ConstrainedSketch drawn, System.Collections.Generic.IReadOnlyList<Was> was, SketchSolution solution, string id, string first, string second)
    {
        // As Kerf measures it: of two lines, the first's start from the second's line; else the point from the line.
        var (point, line) = LineThen(drawn, was, first) is not null && LineThen(drawn, was, second) is not null ? (first + ".start", second)
            : LineThen(drawn, was, second) is not null ? (first, second)
            : LineThen(drawn, was, first) is not null ? (second, first)
            : (null, null);
        if (point is null || line is null || PointThen(drawn, was, point) is not { } p0 || PointNow(solution, point) is not { } p1 ||
            LineThen(drawn, was, line) is not { } l0 || LineNow(solution, line) is not { } l1 || !Changed(SideOf(l0, p0), SideOf(l1, p1)))
        {
            return null;
        }

        var (geometry, about) = Mover(drawn, point, line);
        return new Flip(id, geometry, about, $"{geometry} is now on the other side of {about} from where it was drawn");
    }

    private static Flip? AxisFlip(ConstrainedSketch drawn, System.Collections.Generic.IReadOnlyList<Was> was, SketchSolution solution, string id, string first, string second, int axis)
    {
        if (PointThen(drawn, was, first) is not { } a0 || PointThen(drawn, was, second) is not { } b0 ||
            PointNow(solution, first) is not { } a1 || PointNow(solution, second) is not { } b1)
        {
            return null;
        }

        var (then, now) = axis == 0 ? (b0.X - a0.X, b1.X - a1.X) : (b0.Y - a0.Y, b1.Y - a1.Y);
        if (!Changed(then, now))
        {
            return null;
        }

        // The second point is on the other side of the first, along x or y: said of the maker's geometry.
        var (geometry, about) = Mover(drawn, second, first);
        var way = axis == 0 ? (then > 0 ? "right" : "left") : (then > 0 ? "above" : "below");
        return new Flip(id, geometry, about, $"{geometry} is now on the other side of {about} from where it was drawn ({(axis == 0 ? $"to its {way}" : way + " it")})");
    }

    private static Flip? AngleFlip(ConstrainedSketch drawn, System.Collections.Generic.IReadOnlyList<Was> was, SketchSolution solution, string id, string first, string second)
    {
        if (LineThen(drawn, was, first) is not { } u0 || LineThen(drawn, was, second) is not { } v0 ||
            LineNow(solution, first) is not { } u1 || LineNow(solution, second) is not { } v1)
        {
            return null;
        }

        // The sense of the turn from the first line's direction to the second's: the sign of their cross product, by lengths.
        static double Sense((Point2D A, Point2D B) u, (Point2D A, Point2D B) v)
        {
            var (ux, uy, vx, vy) = (u.B.X - u.A.X, u.B.Y - u.A.Y, v.B.X - v.A.X, v.B.Y - v.A.Y);
            var lengths = System.Math.Sqrt(ux * ux + uy * uy) * System.Math.Sqrt(vx * vx + vy * vy);
            return lengths == 0 ? 0 : (ux * vy - uy * vx) / lengths;
        }

        if (!Changed(Sense(u0, v0), Sense(u1, v1)))
        {
            return null;
        }

        var (geometry, about) = Mover(drawn, first, second);
        return new Flip(id, geometry, about, $"the angle between {geometry} and {about} now turns the other way from how it was drawn");
    }

    private static Flip? TangentFlip(ConstrainedSketch drawn, System.Collections.Generic.IReadOnlyList<Was> was, SketchSolution solution, string id, string first, string second)
    {
        // A line and a circle or an arc: the side of the line the centre is on.
        var (line, round) = LineThen(drawn, was, first) is not null ? (first, second) : (second, first);
        if (LineThen(drawn, was, line) is { } l0 && LineNow(solution, line) is { } l1 && RoundThen(drawn, was, round) is { } c0 && RoundNow(solution, round) is { } c1)
        {
            if (!Changed(SideOf(l0, c0.C), SideOf(l1, c1.C)))
            {
                return null;
            }

            var (geometry, about) = Mover(drawn, round, line);
            return new Flip(id, geometry, about, $"{geometry} is now on the other side of {about} from where it was drawn");
        }

        // Two circles or arcs: outside each other, or one inside the other, whichever the drawing is nearer (as Kerf judges it).
        if (RoundThen(drawn, was, first) is not { } a0 || RoundThen(drawn, was, second) is not { } b0 ||
            RoundNow(solution, first) is not { } a1 || RoundNow(solution, second) is not { } b1)
        {
            return null;
        }

        static bool Outside((Point2D C, double R) a, (Point2D C, double R) b)
        {
            var d = Apart(a.C, b.C);
            return System.Math.Abs(d - (a.R + b.R)) <= System.Math.Abs(d - System.Math.Abs(a.R - b.R));
        }

        var (wasOutside, isOutside) = (Outside(a0, b0), Outside(a1, b1));
        if (wasOutside == isOutside)
        {
            return null;
        }

        var (g, about2) = Mover(drawn, first, second);
        return new Flip(id, g, about2, $"{g} now touches {about2} from {(isOutside ? "outside" : "inside")}, where it was drawn touching it from {(wasOutside ? "outside" : "inside")}");
    }

    // </exported>

    /// <summary>The members between the markers, as the exported code's nested class <c>SketchSides</c> (C9): this very file,
    /// embedded in Swarf, so the code that runs there is the code that runs here.</summary>
    public static string ExportedCode()
    {
        using var stream = typeof(SketchSides).Assembly.GetManifestResourceStream("Kerf.Swarf.Core.Sketching.SketchSides.cs")
                           ?? throw new InvalidOperationException("Swarf's own SketchSides.cs isn't embedded in it.");
        using var reader = new StreamReader(stream);
        // Read whatever line endings the file was checked out with (Windows writes \r\n), and written with \n.
        var lines = reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var from = Array.FindIndex(lines, l => l.Trim() == "// <exported>");
        var to = Array.FindIndex(lines, l => l.Trim() == "// </exported>");
        var body = lines[(from + 1)..to].Select(l => l.Length == 0 ? l : "    " + l);
        return "\n    /// <summary>How a sketch with model edges keeps its sides (C9, C20): Swarf's own code, as Swarf runs it.</summary>\n" +
               "    private static class SketchSides\n    {\n" + string.Join('\n', body).TrimEnd() + "\n    }\n";
    }
}
