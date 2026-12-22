using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- Trim: the piece of a line, arc or circle clicked taken away, up to where it crosses its neighbours. Extend: a
    // line or an arc carried on to the next thing it meets.

    // How near two points must be to be one place, and a parameter to an end, for trimming: well above the solver's
    // tolerance, well below anything drawn.
    private const double Near = 1e-6;

    /// <summary>Where a curve is cut: how far along it (a line's 0 to 1; an arc's angle from its start, or a circle's
    /// from the +X axis, in radians), the point, what cuts it there, and that one's end if the cut is at it (to join).</summary>
    private sealed record Cut(double At, Point2D Point, string By, string? ByEnd);

    // ----- Where curves meet

    // Where two curves meet, within both their extents.
    private static IEnumerable<Point2D> Meet(SketchEntity a, SketchEntity b)
    {
        if (a is SketchEllipse or SketchEllipseArc or SketchSpline || b is SketchEllipse or SketchEllipseArc or SketchSpline)
        {
            // An ellipse or a spline: where the curves cross (or one ends on the other), found on the curves themselves.
            return SketchGeometry.Crossing(a, b).Where(p => a is SketchEllipse or SketchEllipseArc or SketchSpline || Within(a, p));
        }

        IEnumerable<Point2D> all = (a, b) switch
        {
            (SketchLine p, SketchLine q) => LinesMeet(p.Start, p.End, q.Start, q.End),
            (SketchLine p, _) when Round(b) is var (c, r) => LineMeetsCircle(p.Start, p.End, c, r),
            (_, SketchLine q) when Round(a) is var (c, r) => LineMeetsCircle(q.Start, q.End, c, r),
            _ when Round(a) is var (c1, r1) && Round(b) is var (c2, r2) => CirclesMeet(c1, r1, c2, r2),
            _ => [],
        };
        return all.Where(p => Within(a, p) && Within(b, p));
    }

    // A circle's or an arc's centre and radius; null for anything else.
    private static (Point2D Centre, double Radius)? Round(SketchEntity e) => e switch
    {
        SketchCircle c => (c.Center, c.Radius),
        SketchArc a => (a.Center, a.Radius),
        _ => null,
    };

    // Whether a point on a curve's whole line or circle is within its extent: between a line's ends, within an arc's sweep.
    private static bool Within(SketchEntity e, Point2D p) => e switch
    {
        SketchLine l => Along(l, p) is var t && t >= -Near / Math.Max(l.Length, Near) && t <= 1 + Near / Math.Max(l.Length, Near),
        SketchArc a => Round(a, p) is var u && (u <= a.SweepAngle.Degrees * Math.PI / 180 + Near / a.Radius || u >= 2 * Math.PI - Near / a.Radius),
        SketchCircle => true,
        // Where an ellipse or a spline is met is found on it, within its ends (SketchGeometry.Crossing).
        SketchEllipse or SketchEllipseArc or SketchSpline => true,
        _ => false,
    };

    // How far along a line a point is, 0 at its start and 1 at its end.
    private static double Along(SketchLine l, Point2D p)
    {
        var d = Minus(l.End, l.Start);
        return Dot(Minus(p, l.Start), d) / Math.Max(Dot(d, d), 1e-300);
    }

    // How far round an arc from its start a point is, counter-clockwise, in radians from 0 to 2π.
    private static double Round(SketchArc a, Point2D p) => Turn(Math.Atan2(p.Y - a.Center.Y, p.X - a.Center.X) - Math.Atan2(a.Start.Y - a.Center.Y, a.Start.X - a.Center.X));

    // An angle taken into 0 to 2π.
    private static double Turn(double angle)
    {
        var turned = angle % (2 * Math.PI);
        return turned < 0 ? turned + 2 * Math.PI : turned;
    }

    private static IEnumerable<Point2D> LinesMeet(Point2D a, Point2D b, Point2D c, Point2D d)
    {
        var (u, v) = (Minus(b, a), Minus(d, c));
        var across = Cross(u, v);
        if (Math.Abs(across) <= 1e-12 * Math.Sqrt(Dot(u, u) * Dot(v, v)))
        {
            yield break; // parallel: no one place
        }

        yield return Plus(a, u, Cross(Minus(c, a), v) / across);
    }

    private static IEnumerable<Point2D> LineMeetsCircle(Point2D a, Point2D b, Point2D centre, double r)
    {
        var d = Minus(b, a);
        var f = Minus(a, centre);
        var (qa, qb, qc) = (Dot(d, d), 2 * Dot(f, d), Dot(f, f) - r * r);
        var disc = qb * qb - 4 * qa * qc;
        if (qa == 0 || disc < -1e-12 * qb * qb)
        {
            yield break;
        }

        var root = Math.Sqrt(Math.Max(disc, 0));
        yield return Plus(a, d, (-qb - root) / (2 * qa));
        if (root > 0)
        {
            yield return Plus(a, d, (-qb + root) / (2 * qa));
        }
    }

    private static IEnumerable<Point2D> CirclesMeet(Point2D c1, double r1, Point2D c2, double r2)
    {
        var d = Distance(c1, c2);
        if (d == 0 || d > r1 + r2 + Near || d < Math.Abs(r1 - r2) - Near)
        {
            yield break;
        }

        var a = (r1 * r1 - r2 * r2 + d * d) / (2 * d);
        var h = Math.Sqrt(Math.Max(r1 * r1 - a * a, 0));
        var u = Unit(Minus(c2, c1));
        var m = Plus(c1, u, a);
        yield return new Point2D(m.X - u.Y * h, m.Y + u.X * h);
        if (h > 0)
        {
            yield return new Point2D(m.X + u.Y * h, m.Y - u.X * h);
        }
    }

    // How far along a curve a point is: a line's 0 to 1, an arc's radians from its start, a circle's from +X.
    private static double At(SketchEntity e, Point2D p) => e switch
    {
        SketchLine l => Along(l, p),
        SketchArc a => Round(a, p),
        SketchCircle c => Turn(Math.Atan2(p.Y - c.Center.Y, p.X - c.Center.X)),
        _ => 0,
    };

    // The point of a curve that far along it.
    private static Point2D PointAt(SketchEntity e, double at) => e switch
    {
        SketchLine l => Plus(l.Start, Minus(l.End, l.Start), at),
        SketchArc a => Angle(a.Center, a.Radius, Math.Atan2(a.Start.Y - a.Center.Y, a.Start.X - a.Center.X) + at),
        SketchCircle c => Angle(c.Center, c.Radius, at),
        _ => default,
    };

    private static Point2D Angle(Point2D centre, double r, double angle) => new(centre.X + r * Math.Cos(angle), centre.Y + r * Math.Sin(angle));

    // How far a curve runs: a line 1, an arc its sweep, a circle all the way round.
    private static double Span(SketchEntity e) => e switch
    {
        SketchArc a => a.SweepAngle.Degrees * Math.PI / 180,
        SketchCircle => 2 * Math.PI,
        _ => 1,
    };

    // Every place a curve is cut by the others (construction too: it's there to trim to), in order along it, its own ends
    // left out; each with what cuts it and, where that's at one of its ends, the end.
    private static List<Cut> Cuts(SketchView view, SketchEntity x)
    {
        var cuts = new List<Cut>();
        var span = Span(x);
        var scale = x is SketchLine l ? Math.Max(l.Length, Near) : Round(x)!.Value.Radius;
        // Every curve cuts it: an ellipse or a spline too, where it crosses (SketchGeometry), so a piece is never taken
        // away past one that crosses it unseen.
        foreach (var y in Core.Sketching.SketchGeometry.Drawn(view.Solution).Where(e => e.Id != x.Id && e is not SketchPoint))
        {
            foreach (var p in Meet(x, y))
            {
                var at = At(x, p);
                if (x is not SketchCircle && (at * scale <= Near * 10 || (span - at) * scale <= Near * 10 || at > span))
                {
                    continue; // at its own end, or (an arc's) beyond it
                }

                var end = SketchGeometry.Ends(y) switch
                {
                    var (start, _) when Distance(start, p) <= Near * 10 => $"{y.Id}.start",
                    var (_, finish) when Distance(finish, p) <= Near * 10 => $"{y.Id}.end",
                    _ => null,
                };
                cuts.Add(new Cut(at, p, y.Id, end));
            }
        }

        // One cut for each place (several things may cross at one), an end to join preferred.
        return [.. cuts.OrderBy(c => c.At).ThenBy(c => c.ByEnd is null).Aggregate(new List<Cut>(), (kept, c) =>
        {
            if (kept.Count == 0 || Math.Abs(kept[^1].At - c.At) * scale > Near * 10)
            {
                kept.Add(c);
            }

            return kept;
        })];
    }

    // The piece of a curve a point is on, between the cuts either side of it (or its ends): from, to, and the cuts there
    // (null at an end). A circle's piece may run past +X: then to is less than from.
    private static (double From, double To, Cut? Low, Cut? High) PieceAt(SketchEntity x, List<Cut> cuts, Point2D p)
    {
        var at = Math.Clamp(At(x, p), 0, Span(x));
        if (x is SketchCircle)
        {
            var after = cuts.FirstOrDefault(c => c.At > at) ?? cuts[0];
            var before = cuts.LastOrDefault(c => c.At < at) ?? cuts[^1];
            return (before.At, after.At, before, after);
        }

        var low = cuts.LastOrDefault(c => c.At < at);
        var high = cuts.FirstOrDefault(c => c.At > at);
        return (low?.At ?? 0, high?.At ?? Span(x), low, high);
    }

    // The curve a click is on, if it's a line, an arc or a circle of the maker's: a model edge (F11b) is where the model puts
    // it, so it is never trimmed or carried on, though it cuts and stops what is.
    private static SketchEntity? CurveAt(SketchView view, Point2D at, double tolerance) =>
        EntityAt(view, at, tolerance) is { } id && view.Solution.Entity(id) is var e && e is SketchLine or SketchArc or SketchCircle && !e.IsReference ? e : null;

    // A piece of a curve as the preview draws it.
    private static IEnumerable<SketchStroke> PieceStrokes(SketchEntity x, double from, double to)
    {
        static System.Numerics.Vector3 V(Point2D p) => new((float)p.X, (float)p.Y, 0);
        if (x is SketchLine)
        {
            return [new SketchStroke(V(PointAt(x, from)), V(PointAt(x, to)), SketchMark.Preview)];
        }

        var (centre, r) = Round(x)!.Value;
        var start = Math.Atan2(PointAt(x, from).Y - centre.Y, PointAt(x, from).X - centre.X) * 180 / Math.PI;
        var sweep = Turn(to - from) * 180 / Math.PI;
        return Ring(centre, r, start, sweep == 0 ? 360 : sweep);
    }

    private static IEnumerable<SketchStroke> TrimPreview(SketchView view, Point2D pointer, double tolerance)
    {
        if (CurveAt(view, pointer, tolerance) is not { } x)
        {
            return [];
        }

        var cuts = Cuts(view, x);
        if (x is SketchCircle && cuts.Count < 2)
        {
            return cuts.Count == 0 ? PieceStrokes(x, 0, 2 * Math.PI) : [];
        }

        var (from, to, _, _) = PieceAt(x, cuts, pointer);
        return PieceStrokes(x, from, to);
    }

    // ----- What depends on where a curve's ends are, not on its line or circle (Kerf's equations.md)
    //
    // Moving an end along a line, or round an arc's circle, keeps its line (or circle), so what's written on the line or
    // the circle still holds as it did: On, Horizontal and Vertical, Parallel, Perpendicular, Collinear, Angle, Tangent
    // (as a distance from the line or the circle), Symmetric about it, Distance from a point to it, Concentric, Radius,
    // Equal radii. What reads the ends doesn't: what names the end itself; a Length or Equal lengths (|B − A|); a Midpoint
    // ((A + B)/2, or an arc's bisector of its ends); an arc's angle; a Fix of the whole (both its points); and a Distance
    // between two lines, which Kerf measures from the first one's start to the second's line, so it changes as that start
    // moves along a line that isn't parallel to the other. (A tangency written at a point the curves share is held at
    // that point, so it goes with the end that is that point: see Trim.)

    // Whether a Distance between two lines is measured from this line's start, and the lines aren't parallel now (then
    // moving that start along the line changes what it measures).
    private static bool MeasuredFromStart(SketchView view, IReadOnlyDictionary<NodeId, string> kerf, Node n, NodeId self, SketchEntity x) =>
        Kind(n) == "distance" && n.Arguments.TryGetValue("a", out var a) && IsEntity(a, self) && n.Arguments.TryGetValue("b", out var b) &&
        b is NodeReference r && kerf.TryGetValue(r.Node, out var other) && Core.Sketching.SketchGeometry.Drawn(view.Solution).FirstOrDefault(e => e.Id == other) is SketchLine o &&
        x is SketchLine l && !Parallel(l, o);

    // ----- Trim

    private static AppState TrimClick(AppState s, SketchMode m, SketchView view, Point2D at, double tolerance)
    {
        if (EntityAt(view, at, tolerance) is { } id && view.Solution.Entity(id) is { IsReference: false } whole && whole is SketchEllipse or SketchSpline)
        {
            // Cut nowhere, it goes whole, as any curve does; cut, there's no piece of it Swarf can keep (below).
            return CutAnywhere(view, whole) ? Refuse(s, m, TrimCurve(whole)) : TrimAll(s, m, view, whole);
        }

        if (CurveAt(view, at, tolerance) is not { } x)
        {
            return Refuse(s, m, "Trim takes away a piece of a line, arc or circle: click the piece to take away.");
        }

        var cuts = Cuts(view, x);
        if (cuts.Count == 0)
        {
            return TrimAll(s, m, view, x);
        }

        if (x is SketchCircle && cuts.Count < 2)
        {
            return Refuse(s, m, $"{x.Id} crosses only one thing, so there's no piece of it between two to take away: a circle is trimmed between two places it's cut.");
        }

        return Trim(s, m, view, x, cuts, PieceAt(x, cuts, at));
    }

    // Whether anything crosses an ellipse or a spline, or ends on it, away from its own ends.
    private static bool CutAnywhere(SketchView view, SketchEntity x) =>
        Core.Sketching.SketchGeometry.Drawn(view.Solution).Where(e => e.Id != x.Id && e is not SketchPoint).SelectMany(e => SketchGeometry.Crossing(x, e))
            .Any(p => SketchGeometry.Ends(x) is not var (start, end) || Distance(p, start) > Near * 10 && Distance(p, end) > Near * 10);

    /// <summary>Why Trim can't take a piece of an ellipse or a spline that something crosses: what's left of an ellipse would
    /// be an elliptical arc, which a drawing hasn't got, and a spline's ends are its first and last control points, which no
    /// cut can move along it.</summary>
    public static string TrimCurve(SketchEntity x) => x is SketchEllipse
        ? $"Trim can't take a piece of {x.Id} away: what's left of an ellipse would be an elliptical arc, which Swarf's sketches can't draw yet. " +
          "Trim the curves that cross it instead, or delete it and draw what's wanted with arcs."
        : $"Trim can't take a piece of {x.Id} away: a spline ends at its first and last control points, so it can't be cut short where something " +
          "crosses it. Move its end point to where it should end (drag it, or join it there with Coincident), or trim the curves that cross it instead.";

    // A curve that crosses nothing, taken away whole, as other programs' trim does, with what held it, each said.
    private static AppState TrimAll(AppState s, SketchMode m, SketchView view, SketchEntity x)
    {
        if (s.Graph.Find(m.Node) is not { } place)
        {
            return s;
        }

        var sketch = place.Node;
        var node = SketchText.Ids(s.Graph, sketch)[x.Id];
        var kerf = KerfIds(s, sketch);
        var lost = SketchNodes.NodesOf(sketch).Where(n => SketchNodes.IsConstraint(n) && n.Arguments.Values.Any(a => Refers(a, node)))
                              .Select(n => Described(s, m.Node, view, kerf, n)).ToList();
        var gone = new HashSet<NodeId> { node };
        gone.UnionWith(SketchNodes.NodesOf(sketch).Where(n => SketchNodes.IsConstraint(n) && n.Arguments.Values.Any(a => Refers(a, node))).Select(n => n.Id));
        return Commit(s, m, "Trim", new Rewrite { Removing = gone }, $"Trimmed: {x.Id} crossed nothing, so all of it was taken away.", lost);
    }

    /// <summary>
    /// The piece of a curve between two cuts (or a cut and an end) taken away, one undo step. A line or an arc cut at one
    /// end of the piece is shortened; one cut at both is split in two, the new part held in line with the old (Collinear),
    /// or on its circle (Concentric and Equal); a circle becomes the arc that's left, keeping its name and what holds it.
    /// Where a new end lands on what cut it, it's joined there (Coincident at an end, else On). What still means what it
    /// did is kept (a direction, a radius, a point on the whole line or circle, a dimension to an end still there, moved to
    /// the part that has that end now); what can't (anything on an end that's gone; a length, an equality of lengths, a
    /// midpoint, an arc's angle, a point within the piece taken away) is taken away, each said by what it held.
    /// </summary>
    private static AppState Trim(AppState s, SketchMode m, SketchView view, SketchEntity x, List<Cut> cuts, (double From, double To, Cut? Low, Cut? High) piece)
    {
        if (s.Graph.Find(m.Node) is not { } place)
        {
            return s;
        }

        var sketch = place.Node;
        var ids = SketchText.Ids(s.Graph, sketch);
        var kerf = KerfIds(s, sketch);
        var self = ids[x.Id];
        var nodes = SketchNodes.NodesOf(sketch);
        var on = nodes.Where(n => SketchNodes.IsConstraint(n) && n.Arguments.Values.Any(a => Refers(a, self))).ToList();
        var drawing = DrawingOf(s, m.Node);
        var construction = view.Drawing.IsConstruction(x.Id) ? " construction" : "";

        // Where each point referred to is, to tell whether a point within the curve is in the piece taken away.
        Point2D? Where(Argument a) => a switch
        {
            NodeReference r when kerf.TryGetValue(r.Node, out var id) && view.Solution.Entity(id) is SketchPoint p => p.Position,
            PathReference { Root: NodeReference r } p when kerf.TryGetValue(r.Node, out var id) && p.Steps.Count == 1 && p.Steps[0] is NameStep step =>
                view.Solution.Position($"{id}.{step.Name}"),
            _ => null,
        };

        bool InPiece(Point2D p)
        {
            var at = At(x, p);
            return x is SketchCircle ? Turn(at - piece.From) < Turn(piece.To - piece.From) : at > piece.From && at < piece.To;
        }

        // Joins at the new ends: Coincident with what cut it if that's its end, else On it. An On already holding that
        // end of the other on this curve says the same as the join, so it goes, as the join holds it.
        var joins = new List<string>();
        var implied = new HashSet<NodeId>();
        // A curve fixed whole stays fixed, its new ends where they're cut: a join there too would hold them twice.
        var fixedWhole = on.Any(n => Kind(n) == "fix" && n.Arguments.TryGetValue("target", out var t) && IsEntity(t, self));
        void Join(string point, Cut cut)
        {
            if (fixedWhole)
            {
                return;
            }

            if (cut.ByEnd is { } end)
            {
                joins.Add($"coincident {point} {end}");
                foreach (var n in on.Where(n => Kind(n) == "on" && n.Arguments.TryGetValue("point", out var p) && Where(p) is { } at && Distance(at, cut.Point) <= Near * 10 &&
                                                n.Arguments.TryGetValue("curve", out var c) && IsEntity(c, self)))
                {
                    implied.Add(n.Id);
                }
            }
            else
            {
                joins.Add($"on {point} {cut.By}");
            }
        }

        var lost = new List<Node>();
        var kept = new HashSet<NodeId>();
        var rewrite = new Rewrite();
        string said;
        var span = Span(x);
        var whole = new[] { "length", "equal", "midpoint", "arc-angle" };
        bool WholeOf(Node n) => Kind(n) is { } kind && whole.Contains(kind) && n.Arguments.Values.Any(a => IsEntity(a, self)) &&
                                !(Kind(n) == "equal" && x is not SketchLine) && !(Kind(n) == "midpoint" && x is SketchCircle);
        bool Within(Node n) => Kind(n) == "on" && n.Arguments.TryGetValue("within", out var w) && w is Literal { Value: BooleanValue { Boolean: true } } &&
                               n.Arguments.TryGetValue("curve", out var c) && IsEntity(c, self);

        if (x is SketchCircle circle)
        {
            // What's left runs counter-clockwise from the piece's far cut round to its near one. All that held the circle
            // (its centre, its radius, a point on it, a tangency) holds the arc as it did: none of it was about ends.
            var (start, end) = (piece.High!, piece.Low!);
            Join($"{x.Id}.start", start);
            Join($"{x.Id}.end", end);
            rewrite = rewrite with
            {
                Constraints = joins,
                Removing = implied,
                Change = (n, _) => n.Id != self ? n
                    : n with
                    {
                        Operation = SketchNodes.OperationOf("arc"),
                        Arguments = Node.Args([
                            ("center", Vector(circle.Center)), ("start", Vector(start.Point)), ("end", Vector(end.Point)),
                            .. n.Arguments.TryGetValue("construction", out var k) ? [("construction", k)] : Array.Empty<(string, Argument)>(),
                        ]),
                    },
            };
            said = $"Trimmed: {x.Id} is now an arc, from where {start.By} cuts it round to where {end.By} does, joined there.";
        }
        else if (piece.Low is null || piece.High is null)
        {
            // Cut at one end of the piece: shortened to the cut, the end beyond it gone.
            var (end, cut) = piece.Low is null ? ("start", piece.High!) : ("end", piece.Low);
            foreach (var n in on)
            {
                var onGoneEnd = n.Arguments.Values.Any(a => IsPoint(a, self, end));
                var within = Within(n) && n.Arguments.TryGetValue("point", out var p) && Where(p) is { } at && InPiece(at);
                if (onGoneEnd || WholeOf(n) || within || end == "start" && MeasuredFromStart(view, kerf, n, self, x))
                {
                    lost.Add(n);
                }
            }

            Join($"{x.Id}.{end}", cut);
            rewrite = rewrite with
            {
                Constraints = joins,
                Removing = lost.Select(n => n.Id).Concat(implied).ToHashSet(),
                Change = (n, _) => n.Id == self ? n.WithArgument(end, Vector(cut.Point)) : n,
            };
            said = $"Trimmed: {x.Id} now ends where {cut.By} cuts it, joined there.";
        }
        else
        {
            // Cut at both ends of the piece: split in two, the part after it a new curve held to this one.
            var (low, high) = (piece.Low, piece.High);
            var part = drawing.NewId(x is SketchLine ? "line" : "arc");
            var entity = x switch
            {
                SketchLine l => $"line {part} {P(high.Point)} {P(l.End)}{construction}",
                SketchArc a => $"arc {part} {P(a.Center)} {P(high.Point)} {P(a.End)}{construction}",
                _ => "",
            };
            var holds = fixedWhole ? [$"fix {part}"]
                : x is SketchLine ? [$"collinear {part} {x.Id}"]
                : new List<string> { $"concentric {part} {x.Id}", $"equal {part} {x.Id}" };
            // A tangency to a curve that ends where this one ends is held at that shared end (Kerf writes it there,
            // equations.md), so it goes with the end to the new part: left on the first part, which no longer meets that
            // curve, it would be a second, different hold on the same tangency (a rounded rectangle's side, a slot's).
            var far = x is SketchLine fl ? fl.End : ((SketchArc)x).End;
            var near = x is SketchLine nl ? nl.Start : ((SketchArc)x).Start;
            bool EndsAt(SketchEntity e, Point2D p) => e switch
            {
                SketchLine q => Distance(q.Start, p) <= Near * 10 || Distance(q.End, p) <= Near * 10,
                SketchArc q => Distance(q.Start, p) <= Near * 10 || Distance(q.End, p) <= Near * 10,
                _ => false,
            };
            bool TangentAtFarEnd(Node n) => Kind(n) == "tangent" &&
                n.Arguments.Values.FirstOrDefault(a => a is NodeReference r && r.Node != self) is NodeReference other &&
                kerf.TryGetValue(other.Node, out var otherId) && Core.Sketching.SketchGeometry.Drawn(view.Solution).FirstOrDefault(e => e.Id == otherId) is { } curve &&
                EndsAt(curve, far) && !EndsAt(curve, near);

            var moving = new HashSet<NodeId>();
            foreach (var n in on)
            {
                var within = Within(n) && n.Arguments.TryGetValue("point", out var p) && Where(p) is { } at ? at : (Point2D?)null;
                if (WholeOf(n) || within is { } inside && InPiece(inside))
                {
                    lost.Add(n);
                }
                else if (n.Arguments.Values.Any(a => IsPoint(a, self, "end")) || within is { } there && At(x, there) >= high.At || TangentAtFarEnd(n))
                {
                    moving.Add(n.Id); // its end, a point within it, or a tangency held at its end, is the new part's now
                }
            }

            Join($"{x.Id}.end", low);
            Join($"{part}.start", high);
            rewrite = rewrite with
            {
                Entities = [entity],
                Constraints = [.. holds, .. joins],
                Removing = lost.Select(n => n.Id).Concat(implied).ToHashSet(),
                Change = (n, named) =>
                {
                    if (n.Id == self)
                    {
                        return n.WithArgument("end", Vector(low.Point));
                    }

                    if (moving.Contains(n.Id))
                    {
                        var to = named[part];
                        return Mapped(n, a => IsPoint(a, self, "end") ? PointOf(to, "end") : IsEntity(a, self) && (Within(n) || Kind(n) == "tangent") ? new NodeReference(to) : a);
                    }

                    return n;
                },
            };
            said = $"Trimmed: {x.Id} is in two, {x.Id} and {part}, ending where {(low.By == high.By ? low.By : $"{low.By} and {high.By}")} cut{(low.By == high.By ? "s" : "")} it, joined there; " +
                   (fixedWhole ? $"{part} is fixed, as {x.Id} was." : x is SketchLine ? $"{part} is held in line with {x.Id}." : $"{part} is held on {x.Id}'s circle.");
        }

        if (fixedWhole)
        {
            said = said.Replace(", joined there", "", StringComparison.Ordinal) +
                   $" {x.Id} is fixed, so its new ends are held where they are, not joined to what cut them: a join would hold them twice.";
        }

        var words = lost.Select(n => Described(s, m.Node, view, kerf, n)).ToList();
        if (implied.Count > 0)
        {
            said += " " + string.Join("; ", nodes.Where(n => implied.Contains(n.Id)).Select(n => Described(s, m.Node, view, kerf, n))) +
                    " is now the join, which holds it.";
        }

        if (words.Count > 0)
        {
            said += $" {words.Count} {(words.Count == 1 ? "constraint or dimension" : "constraints and dimensions")} no longer meant anything and went: see the message above the graph.";
        }

        return Commit(s, m, "Trim", rewrite, said, words);
    }

    // ----- Extend

    // Where a line or an arc carried on from one of its ends first meets something: which end, the cut there, and how far
    // round an arc goes to reach it (radians past the end); null if it meets nothing.
    private static (string End, Cut Cut)? Reach(SketchView view, SketchEntity x, Point2D near)
    {
        string end;
        Point2D from;
        switch (x)
        {
            case SketchLine l:
                end = Distance(near, l.Start) < Distance(near, l.End) ? "start" : "end";
                from = End(l, end);
                break;
            case SketchArc a:
                end = Distance(near, a.Start) < Distance(near, a.End) ? "start" : "end";
                from = end == "start" ? a.Start : a.End;
                break;
            default:
                return null;
        }

        Cut? best = null;
        var bestBy = double.MaxValue;
        // Every curve stops it: an ellipse or a spline too, where the way on crosses it, so an extension never runs on
        // through one unseen.
        foreach (var y in Core.Sketching.SketchGeometry.Drawn(view.Solution).Where(e => e.Id != x.Id && e is not SketchPoint))
        {
            // The whole line (or circle) of this one, met within the other's extent, beyond this end.
            IEnumerable<Point2D> meets = x switch
            {
                _ when y is SketchEllipse or SketchEllipseArc or SketchSpline => SketchGeometry.Crossing(OnFrom(x, end, y), y),
                SketchLine l when y is SketchLine q => LinesMeet(l.Start, l.End, q.Start, q.End),
                SketchLine l when Round(y) is var (c, r) => LineMeetsCircle(l.Start, l.End, c, r),
                SketchArc a when y is SketchLine q => LineMeetsCircle(q.Start, q.End, a.Center, a.Radius),
                SketchArc a when Round(y) is var (c, r) => CirclesMeet(a.Center, a.Radius, c, r),
                _ => [],
            };
            foreach (var p in meets.Where(p => Within(y, p) && Distance(p, from) > Near * 10))
            {
                double by;
                if (x is SketchLine line)
                {
                    var t = Along(line, p);
                    by = end == "end" ? t - 1 : -t;
                }
                else
                {
                    var arc = (SketchArc)x;
                    var u = Round(arc, p); // from the start, counter-clockwise
                    var sweep = arc.SweepAngle.Degrees * Math.PI / 180;
                    by = end == "end" ? u - sweep : 2 * Math.PI - u;
                    if (u <= sweep)
                    {
                        continue; // on the arc already
                    }
                }

                if (by > 0 && by < bestBy)
                {
                    var joinEnd = SketchGeometry.Ends(y) switch
                    {
                        var (start, _) when Distance(start, p) <= Near * 10 => $"{y.Id}.start",
                        var (_, finish) when Distance(finish, p) <= Near * 10 => $"{y.Id}.end",
                        _ => null,
                    };
                    (best, bestBy) = (new Cut(by, p, y.Id, joinEnd), by);
                }
            }
        }

        return best is null ? null : (end, best);
    }

    // The way a line or an arc would carry on from one of its ends, as a curve of its own, to find where it crosses an
    // ellipse or a spline: a line straight on, past the furthest of the other's box; an arc round the rest of its circle.
    private static SketchEntity OnFrom(SketchEntity x, string end, SketchEntity other)
    {
        var sketch = new ConstrainedSketch();
        if (x is SketchArc a)
        {
            return sketch.Arc("on", a.Center, a.End, a.Start).Entity("on");
        }

        var l = (SketchLine)x;
        var (from, away) = end == "end" ? (l.End, l.Start) : (l.Start, l.End);
        var d = Unit(Minus(from, away));
        var (min, max) = SketchGeometry.Box(other);
        var reach = new[] { min, max, new Point2D(min.X, max.Y), new Point2D(max.X, min.Y) }.Max(c => Distance(c, from)) + 1;
        return sketch.Line("on", from, Plus(from, d, reach)).Entity("on");
    }

    private static AppState ExtendClick(AppState s, SketchMode m, SketchView view, Point2D at, double tolerance)
    {
        if (EntityAt(view, at, tolerance) is { } id && view.Solution.Entity(id) is { IsReference: false } curve && curve is SketchEllipse or SketchSpline)
        {
            return Refuse(s, m, curve is SketchEllipse
                ? $"Extend carries a line or an arc on, and {curve.Id} is an ellipse, which has no ends to carry on from."
                : $"Extend can't carry {curve.Id} on: a spline ends at its last control point, and carried on it would be another curve. Drag its end point to " +
                  "where it should end, or join it there with Coincident.");
        }

        if (CurveAt(view, at, tolerance) is not { } x || x is SketchCircle)
        {
            return Refuse(s, m, "Extend carries a line or an arc on: click near the end of one to carry on.");
        }

        if (Reach(view, x, at) is not var (end, cut))
        {
            return Refuse(s, m, $"{x.Id} carried on from that end meets nothing, so there's nowhere to extend it to.");
        }

        if (s.Graph.Find(m.Node) is not { } place)
        {
            return s;
        }

        // Carrying an end on that something holds would part it from what holds it, or fight what holds it: said, so
        // the maker takes that away first, knowing what it was. So would anything that depends on where the ends are (a
        // length, equal lengths, a midpoint, an arc's angle, a fix of the whole, a distance between lines measured from
        // this start: above), which would hold it back, or quietly move what hangs on it.
        var sketch = place.Node;
        var self = SketchText.Ids(s.Graph, sketch)[x.Id];
        var kerf = KerfIds(s, sketch);
        // A point's name holds nothing: it goes on with the end it names.
        var holding = SketchNodes.NodesOf(sketch).Where(n => SketchNodes.IsConstraint(n) && n.Operation != SketchNodes.RelationPrefix + SketchNodes.NameKind &&
                                                             (n.Arguments.Values.Any(a => IsPoint(a, self, end)) ||
                                                              Kind(n) is "length" or "arc-angle" or "midpoint" or "fix" && n.Arguments.Values.Any(a => IsEntity(a, self)) ||
                                                              Kind(n) == "equal" && x is SketchLine && n.Arguments.Values.Any(a => IsEntity(a, self)) ||
                                                              end == "start" && MeasuredFromStart(view, kerf, n, self, x)))
                                  .ToList();
        if (holding.Count > 0)
        {
            var them = holding.Count == 1 ? "that" : "those";
            return Refuse(s, m, $"Extend wasn't done: carrying {x.Id} on from its {end} would change or part what holds it, " +
                                $"{string.Join("; ", holding.Select(n => Described(s, m.Node, view, kerf, n)))}. Take {them} away first (select it and press Delete), then extend.");
        }

        var join = cut.ByEnd is { } other ? $"coincident {x.Id}.{end} {other}" : $"on {x.Id}.{end} {cut.By}";
        var rewrite = new Rewrite
        {
            Constraints = [join],
            Change = (n, _) => n.Id == self ? n.WithArgument(end, Vector(cut.Point)) : n,
        };
        return Commit(s, m, "Extend", rewrite, $"Extended: {x.Id} now carries on to {cut.By}, joined there.", []);
    }

    /// <summary>Where Extend would stop for a click at the pointer, and what it stops at, in words for the preview: a
    /// construction line is a wall like any other, so the maker sees before the click that it stops at a centreline short
    /// of the edge beyond. Null where a click would extend nothing.</summary>
    public static (Point2D At, string Words)? ExtendStop(SketchView view, Point2D pointer, double tolerance) =>
        CurveAt(view, pointer, tolerance) is { } x && x is not SketchCircle && Reach(view, x, pointer) is var (_, cut)
            ? (cut.Point, $"Stops at {cut.By}{(view.Drawing.IsConstruction(cut.By) ? " (construction)" : "")}")
            : null;

    private static IEnumerable<SketchStroke> ExtendPreview(SketchView view, Point2D pointer, double tolerance)
    {
        if (CurveAt(view, pointer, tolerance) is not { } x || x is SketchCircle || Reach(view, x, pointer) is not var (end, cut))
        {
            return [];
        }

        if (x is SketchLine l)
        {
            var from = End(l, end);
            return [new SketchStroke(new((float)from.X, (float)from.Y, 0), new((float)cut.Point.X, (float)cut.Point.Y, 0), SketchMark.Preview)];
        }

        var a = (SketchArc)x;
        var start = end == "end" ? a.End : cut.Point;
        var angle = Math.Atan2(start.Y - a.Center.Y, start.X - a.Center.X) * 180 / Math.PI;
        return Ring(a.Center, a.Radius, angle, cut.At * 180 / Math.PI);
    }
}
