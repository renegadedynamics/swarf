using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- Fillet: a corner of two lines rounded by an arc tangent to both, the lines shortened to meet it.

    /// <summary>
    /// The corner a fillet rounds: two lines, the end of each nearer where their lines meet, that place, the way along
    /// each from it (unit vectors), how far each line reaches from it, and the angle between them there (radians, inside
    /// the corner).
    /// </summary>
    private sealed record FilletCorner(string A, string AEnd, string B, string BEnd, Point2D At, Point2D AlongA, Point2D AlongB, double ReachA, double ReachB, double Angle)
    {
        /// <summary>The largest radius that fits: the arc's ends no further from the corner than the shorter line reaches.</summary>
        public double Largest => Math.Min(ReachA, ReachB) * Math.Tan(Angle / 2);

        /// <summary>The radius whose arc meets each line this far from the corner.</summary>
        public double RadiusAt(double setback) => setback * Math.Tan(Angle / 2);

        /// <summary>The arc of a radius: its centre, and where it meets each line.</summary>
        public (Point2D Centre, Point2D OnA, Point2D OnB) Arc(double radius)
        {
            var setback = radius / Math.Tan(Angle / 2);
            var bisector = Unit(Plus(AlongA, AlongB));
            return (Plus(At, bisector, radius / Math.Sin(Angle / 2)), Plus(At, AlongA, setback), Plus(At, AlongB, setback));
        }
    }

    // The corner of two lines, or why they make none: parallel, crossing, or one of no length.
    private static (FilletCorner? Corner, string? Why) CornerOf(SketchView view, string a, string b)
    {
        if (Core.Sketching.SketchGeometry.Drawn(view.Solution).FirstOrDefault(e => e.Id == a) is not SketchLine la || Core.Sketching.SketchGeometry.Drawn(view.Solution).FirstOrDefault(e => e.Id == b) is not SketchLine lb)
        {
            return (null, "Fillet rounds a corner of two lines.");
        }

        var (da, db) = (Minus(la.End, la.Start), Minus(lb.End, lb.Start));
        var across = Cross(da, db);
        var scale = Math.Sqrt(Dot(da, da) * Dot(db, db));
        if (scale == 0 || Math.Abs(across) <= scale * 1e-9)
        {
            return (null, $"{a} and {b} are parallel, so they make no corner to round.");
        }

        // Where their lines meet: la.Start + da·t.
        var t = Cross(Minus(lb.Start, la.Start), db) / across;
        var at = Plus(la.Start, da, t);
        (string End, Point2D Along, double Reach)? Side(SketchLine l, string id)
        {
            var (toStart, toEnd) = (Distance(at, l.Start), Distance(at, l.End));
            var near = toStart <= toEnd ? "start" : "end";
            var far = End(l, Other(near));
            // Lines that cross, rather than meet or would meet: which side to keep is a trim's question, not a fillet's.
            if (Dot(Minus(l.Start, at), Minus(l.End, at)) < 0 && Math.Min(toStart, toEnd) > ConstrainedSketch.Tolerance * 10)
            {
                return null;
            }

            return (near, Unit(Minus(far, at)), Distance(at, far));
        }

        if (Side(la, a) is not var (aEnd, alongA, reachA) || Side(lb, b) is not var (bEnd, alongB, reachB))
        {
            return (null, $"{a} and {b} cross each other: trim them to the corner first (Trim, X), then round it.");
        }

        var angle = Math.Acos(Math.Clamp(Dot(alongA, alongB), -1, 1));
        return (new FilletCorner(a, aEnd, b, bEnd, at, alongA, alongB, reachA, reachB, angle), null);
    }

    // A click with Fillet: a corner (a point where two lines end), or one line then another; then, with the corner chosen,
    // the radius, as far from the corner as the click.
    private static AppState FilletClick(AppState s, SketchMode m, SketchView view, Point2D at, double tolerance)
    {
        if (m.Chosen is [var a, var b])
        {
            if (CornerOf(view, a, b).Corner is not { } corner)
            {
                return s with { Sketching = m with { Chosen = [], Clicks = [] } };
            }

            return Fillet(s, m, view, corner, corner.RadiusAt(Distance(at, corner.At)), null);
        }

        if (RoundedAt(view, at, tolerance) is var (arc, ra, rb))
        {
            return Refuse(s, m, AlreadyRounded(arc, ra, rb));
        }

        if (PointAt(view, at, tolerance) is { } point)
        {
            var where = view.Solution.Position(point);
            // What ends here: a curve's start or end (never a centre, an ellipse's axis's end, or a spline's control point
            // between its ends, which nothing ends at).
            var meeting = Points(view).Where(p => Distance(p.At, where) <= ConstrainedSketch.Tolerance * 10 &&
                                                  (p.Reference.EndsWith(".start", StringComparison.Ordinal) || p.Reference.EndsWith(".end", StringComparison.Ordinal)))
                                      .Select(p => p.Reference.Split('.')[0]).Distinct(StringComparer.Ordinal)
                                      // A model edge (F11b) is the model's: never a side to round.
                                      .Where(id => Core.Sketching.SketchGeometry.Drawn(view.Solution).FirstOrDefault(e => e.Id == id) is not { IsReference: true }).ToList();
            // What ends here that's drawn, not construction: a construction line ending at a corner (one a fillet added,
            // the line as it was; a centreline) is a helper, not a side to round. Only where nothing else ends here are
            // construction lines the corner (a construction fillet).
            var drawn = meeting.Where(id => !view.Drawing.IsConstruction(id)).ToList();
            var counted = drawn.Count > 0 ? drawn : meeting;
            if (counted.Count != 2 || counted.Any(id => Core.Sketching.SketchGeometry.Drawn(view.Solution).First(e => e.Id == id) is not SketchLine))
            {
                return Refuse(s, m, $"Fillet rounds a corner where two lines end, and {Ending(view, counted)}. Click a corner where two lines meet, or click each of the two lines to round.");
            }

            return ChooseCorner(s, m, view, counted[0], counted[1]);
        }

        if (EntityAt(view, at, tolerance) is { } entity && view.Solution.Entity(entity) is SketchLine { IsReference: false })
        {
            return m.Clicks is [{ Reference: { } first }] && first != entity
                ? ChooseCorner(s, m, view, first, entity)
                : s with { Sketching = m with { Clicks = [new SketchClick(at, entity)], Said = null } };
        }

        return Refuse(s, m, "Fillet rounds a corner of two lines: click the corner where they meet, or click each line.");
    }

    // What ends at a place, in words that read: "no line ends here", "only one line ends here: a", "three lines end here:
    // a, b and c", "a line and an arc end here: a and r".
    private static string Ending(SketchView view, IReadOnlyList<string> ids)
    {
        if (ids.Count == 0)
        {
            return "no line ends here";
        }

        static string Count(int n, string one, string many) => n switch
        {
            1 => one.StartsWith("arc", StringComparison.Ordinal) ? $"an {one}" : $"a {one}",
            2 => $"two {many}", 3 => $"three {many}", 4 => $"four {many}", 5 => $"five {many}", 6 => $"six {many}",
            _ => $"{n} {many}",
        };
        // Each kind that ends here, lines first, then arcs, then splines (and any other kind with ends), counted.
        string KindOf(string id) => Core.Sketching.SketchGeometry.Drawn(view.Solution).FirstOrDefault(e => e.Id == id) is { } e ? Core.Sketching.SketchGeometry.Kind(e) : "line";
        var kinds = ids.GroupBy(KindOf).OrderBy(g => g.Key switch { "line" => 0, "arc" => 1, "spline" => 2, _ => 3 }).ThenBy(g => g.Key, StringComparer.Ordinal)
                       .Select(g => Count(g.Count(), g.Key, g.Key + "s")).ToList();

        var what = string.Join(" and ", kinds);
        return ids.Count == 1 ? $"only {what} ends here: {ids[0]}" : $"{what} end here: {And(ids)}";
    }

    // The arc already rounding the corner of two lines, if one does: an arc whose ends are the lines' ends nearer their
    // corner.
    private static string? Rounding(SketchView view, FilletCorner k)
    {
        var (la, lb) = ((SketchLine)Core.Sketching.SketchGeometry.Drawn(view.Solution).First(e => e.Id == k.A), (SketchLine)Core.Sketching.SketchGeometry.Drawn(view.Solution).First(e => e.Id == k.B));
        var (p, q) = (End(la, k.AEnd), End(lb, k.BEnd));
        bool Same(Point2D u, Point2D v) => Distance(u, v) <= ConstrainedSketch.Tolerance * 10;
        return Core.Sketching.SketchGeometry.Drawn(view.Solution).OfType<SketchArc>().FirstOrDefault(r => Same(r.Start, p) && Same(r.End, q) || Same(r.Start, q) && Same(r.End, p))?.Id;
    }

    // A corner already rounded by a fillet, where a click is: on the arc itself, or where its two lines would meet. The arc
    // and the two lines, or null.
    private static (string Arc, string A, string B)? RoundedAt(SketchView view, Point2D at, double tolerance)
    {
        bool Same(Point2D u, Point2D v) => Distance(u, v) <= ConstrainedSketch.Tolerance * 10;
        var lines = Core.Sketching.SketchGeometry.Drawn(view.Solution).OfType<SketchLine>().Where(l => !view.Drawing.IsConstruction(l.Id)).ToList();
        var under = EntityAt(view, at, tolerance);
        foreach (var arc in Core.Sketching.SketchGeometry.Drawn(view.Solution).OfType<SketchArc>())
        {
            var (a, b) = (lines.FirstOrDefault(l => Same(l.Start, arc.Start) || Same(l.End, arc.Start)), lines.FirstOrDefault(l => Same(l.Start, arc.End) || Same(l.End, arc.End)));
            if (a is null || b is null || a.Id == b.Id || CornerOf(view, a.Id, b.Id).Corner is not { } k || Rounding(view, k) != arc.Id)
            {
                continue;
            }

            if (under == arc.Id || Distance(at, k.At) <= tolerance)
            {
                return (arc.Id, a.Id, b.Id);
            }
        }

        return null;
    }

    private static string AlreadyRounded(string arc, string a, string b) =>
        $"The corner of {a} and {b} is already rounded, by {arc}. To make it rounder or sharper, change {arc}'s radius: double-click its size in the view and type the new one.";

    private static AppState ChooseCorner(AppState s, SketchMode m, SketchView view, string a, string b) => CornerOf(view, a, b) switch
    {
        ({ } corner, _) when corner.Angle >= Math.PI * (1 - 1e-6) => Refuse(s, m with { Clicks = [] }, $"{a} and {b} carry on in a straight line: there's no corner to round."),
        ({ } corner, _) when Rounding(view, corner) is { } arc => Refuse(s, m with { Clicks = [] }, AlreadyRounded(arc, a, b)),
        (not null, _) => s with { Sketching = m with { Chosen = [a, b], Clicks = [], Said = null } },
        (_, var why) => Refuse(s, m with { Clicks = [] }, why!),
    };

    /// <summary>A radius typed for the corner chosen, read as a dimension's value is: the fillet at that size, held by a
    /// radius dimension with the value as typed.</summary>
    private static AppState FilletTyped(AppState s, SketchMode m)
    {
        if (m is not { Chosen: [var a, var b], Size: { } size } || SketchView.Of(s, m.Node) is not { } view || CornerOf(view, a, b).Corner is not { } corner)
        {
            return s;
        }

        var (argument, radius, problem) = Length(s, m.Node, size.Text);
        if (problem is not null || radius <= 0)
        {
            return s with { Sketching = m with { Size = size with { Problem = problem is null ? $"Radius must be more than nothing: {size.Text} isn't." : $"Radius: \"{size.Text}\" can't be read: {problem}" } } };
        }

        return Fillet(s, m, view, corner, radius, argument);
    }

    /// <summary>
    /// The corner rounded: an arc of the radius, tangent to both lines and joined to them, the lines shortened to meet it,
    /// and a radius dimension holding its size (as typed, or as dragged). What held the old corner is handled
    /// deliberately, so nothing points at a corner that's gone: the join between the lines is the arc now; anything else
    /// on the corner point (a dimension to it, a fix) is moved to a construction point where the lines' extensions meet,
    /// and a line's length, its equality to another, a midpoint of it or a point within it, or a fix of it, all of which
    /// meant the whole line, are kept on a construction line that is the line as it was (its far end joined, its corner
    /// end where the lines' extensions meet), so each still holds what it did.
    /// </summary>
    private static AppState Fillet(AppState s, SketchMode m, SketchView view, FilletCorner k, double radius, Argument? typed)
    {
        var settings = s.Graph.Settings;
        var largest = k.Largest * (1 - 1e-6);
        if (radius <= 0 || radius >= largest)
        {
            // What fits is said by a figure cut down, never rounded up past it: to its nearest, a radius between the true
            // largest and the figure said (4.04149 under "4.0415") would read as fitting, and be refused. And it is said as
            // what fits under it, not as the largest, which lies a little over the figure (4.04145 over "4.0414").
            var shorter = k.ReachA <= k.ReachB ? k.A : k.B;
            return Refuse(s, m, $"A radius of {settings.ShowLength(radius)} doesn't fit this corner: {shorter} reaches only {settings.ShowLength(Math.Min(k.ReachA, k.ReachB))} " +
                                $"from it, so a radius under {settings.ShowLengthUnder(largest)} fits.");
        }

        if (s.Graph.Find(m.Node) is not { } place)
        {
            return s;
        }

        var sketch = place.Node;
        var ids = SketchText.Ids(s.Graph, sketch);
        var (aNode, bNode) = (ids[k.A], ids[k.B]);
        var nodes = SketchNodes.NodesOf(sketch);
        // New ids, each free among everything the sketch has and every one given here.
        var naming = DrawingOf(s, m.Node).Namer();
        string Id(string stem) => naming.Next(stem);

        // What Swarf adds to keep what held the corner and the lines is named for what it is, so it explains itself where
        // the sketch's nodes are listed: bottom_as_was, the construction line that is bottom as it was; bottom_right_corner,
        // the construction point where bottom and right met. Counted on (bottom_as_was2) only if the name is taken.
        string NameFor(string name) => naming.Named(name);

        bool AtCorner(Argument x) => IsPoint(x, aNode, k.AEnd) || IsPoint(x, bNode, k.BEnd);
        var onCorner = nodes.Where(n => SketchNodes.IsConstraint(n) && n.Arguments.Values.Any(AtCorner)).ToList();

        // What joined the two lines at the corner: a Coincident of their ends, or an On of one's end on the other. The arc
        // joins them now (its ends on theirs, tangent to both), so each goes, and an On is said, as it was the maker's.
        bool Joins(Node n) => Kind(n) == "coincident" && n.Arguments.Values.Count(AtCorner) == 2 ||
                              Kind(n) == "on" && n.Arguments.TryGetValue("point", out var p) && n.Arguments.TryGetValue("curve", out var c) &&
                              (IsPoint(p, aNode, k.AEnd) && IsEntity(c, bNode) || IsPoint(p, bNode, k.BEnd) && IsEntity(c, aNode));
        var joins = onCorner.Where(Joins).ToList();

        // The rest of what held the corner goes to where the corner was (below). Two that say the same there (each line's end
        // joined to one point, p: Coincident a.end p and Coincident b.start p) would hold it twice, so the first is kept.
        static string Key(Argument a) => a switch
        {
            NodeReference r => r.Node.ToString(),
            PathReference { Root: NodeReference r } p => r.Node + "." + string.Join(".", p.Steps.Select(step => step is NameStep name ? name.Name : step.ToString())),
            Literal l => l.Value.ToString() ?? "",
            _ => a.ToString() ?? "",
        };
        string Meaning(Node n) => n.Operation + "(" + string.Join(", ", n.Arguments.Select(a => $"{a.Key}={(AtCorner(a.Value) ? "corner" : Key(a.Value))}")) + ")";
        var moving = onCorner.Where(n => !joins.Contains(n)).ToList();
        var moved = moving.GroupBy(Meaning).Select(g => g.First()).ToList();
        var same = moving.Except(moved).ToList();

        // What meant the whole of a line: its length, its equality to another line, a point at its middle or within its ends,
        // a fix of it. Kept on the line as it was, drawn as construction.
        bool Whole(Node n, NodeId line) => Kind(n) switch
        {
            "length" or "fix" => n.Arguments.Values.Any(x => IsEntity(x, line)),
            "equal" or "midpoint" => n.Arguments.Values.Any(x => IsEntity(x, line)),
            "on" => n.Arguments.TryGetValue("within", out var w) && w is Literal { Value: Core.Values.BooleanValue { Boolean: true } } &&
                    n.Arguments.TryGetValue("curve", out var c) && IsEntity(c, line),
            _ => false,
        };

        var wholeA = nodes.Where(n => SketchNodes.IsConstraint(n) && Whole(n, aNode)).Select(n => n.Id).ToHashSet();
        var wholeB = nodes.Where(n => SketchNodes.IsConstraint(n) && Whole(n, bNode)).Select(n => n.Id).ToHashSet();

        var (centre, onA, onB) = k.Arc(radius);
        var arc = Id("arc");
        var counter = Cross(Minus(onA, centre), Minus(onB, centre)) > 0; // counter-clockwise from the end on a to the end on b
        var construction = view.Drawing.IsConstruction(k.A) && view.Drawing.IsConstruction(k.B) ? " construction" : "";
        var entities = new List<string> { counter ? $"arc {arc} {P(centre)} {P(onA)} {P(onB)}{construction}" : $"arc {arc} {P(centre)} {P(onB)} {P(onA)}{construction}" };
        var (arcA, arcB) = counter ? ("start", "end") : ("end", "start");
        var constraints = new List<string>
        {
            $"coincident {k.A}.{k.AEnd} {arc}.{arcA}", $"coincident {k.B}.{k.BEnd} {arc}.{arcB}",
            $"tangent {k.A} {arc}", $"tangent {k.B} {arc}",
        };

        // The line as it was, as construction, when anything meant all of it; its corner end where the lines meet.
        var la = (SketchLine)Core.Sketching.SketchGeometry.Drawn(view.Solution).First(e => e.Id == k.A);
        var lb = (SketchLine)Core.Sketching.SketchGeometry.Drawn(view.Solution).First(e => e.Id == k.B);
        string? WholeLine(SketchLine l, string end, bool needed)
        {
            if (!needed)
            {
                return null;
            }

            var id = NameFor($"{l.Id}_as_was");
            var (from, to) = end == "end" ? (l.Start, k.At) : (k.At, l.End);
            entities.Add($"line {id} {P(from)} {P(to)} construction");
            constraints.Add($"coincident {id}.{Other(end)} {l.Id}.{Other(end)}");
            return id;
        }

        var fullA = WholeLine(la, k.AEnd, wholeA.Count > 0);
        var fullB = WholeLine(lb, k.BEnd, wholeB.Count > 0);
        string? corner = null; // where what held the corner goes: a point, or a whole line's corner end
        if (fullA is not null)
        {
            corner = $"{fullA}.{k.AEnd}";
            constraints.AddRange([$"on {corner} {k.A}", $"on {corner} {k.B}"]);
            if (fullB is not null)
            {
                constraints.Add($"coincident {fullB}.{k.BEnd} {corner}");
            }
        }
        else if (fullB is not null)
        {
            corner = $"{fullB}.{k.BEnd}";
            constraints.AddRange([$"on {corner} {k.A}", $"on {corner} {k.B}"]);
        }
        else if (moved.Count > 0)
        {
            corner = NameFor($"{k.A}_{k.B}_corner");
            entities.Add($"point {corner} {P(k.At)} construction");
            constraints.AddRange([$"on {corner} {k.A}", $"on {corner} {k.B}"]);
        }

        constraints.Add(typed is null ? $"radius {arc} = {N(radius)} mm" : $"radius {arc}");
        var values = typed is null ? new Dictionary<int, Argument>() : new Dictionary<int, Argument> { [constraints.Count - 1] = typed };
        var rewrite = new Rewrite
        {
            Entities = entities,
            Constraints = constraints,
            Values = values,
            Removing = joins.Concat(same).Select(n => n.Id).ToHashSet(),
            Change = (n, named) =>
            {
                if (n.Id == aNode)
                {
                    return n.WithArgument(k.AEnd, Vector(onA));
                }

                if (n.Id == bNode)
                {
                    return n.WithArgument(k.BEnd, Vector(onB));
                }

                if (corner is not null && moved.Any(x => x.Id == n.Id))
                {
                    var to = corner.Split('.') is [var e, var part] ? PointOf(named[e], part) : new NodeReference(named[corner]);
                    n = Mapped(n, x => AtCorner(x) ? to : x);
                }

                if (fullA is not null && wholeA.Contains(n.Id))
                {
                    n = Mapped(n, x => IsEntity(x, aNode) ? new NodeReference(named[fullA]) : x);
                }

                if (fullB is not null && wholeB.Contains(n.Id))
                {
                    n = Mapped(n, x => IsEntity(x, bNode) ? new NodeReference(named[fullB]) : x);
                }

                return n;
            },
        };

        // Said in the bar, briefly; and, when anything held moved onto what the fillet added, in the banner too, which waits
        // until it's dismissed, each by what it held: the bar's words go at the next click, and what moved onto a line the
        // maker never drew mustn't go unseen.
        var kerf = KerfIds(s, sketch);
        string Words(IEnumerable<Node> list) => string.Join("; ", list.Select(n => Described(s, m.Node, view, kerf, n)));
        var size = typed is null ? settings.ShowLength(radius) : m.Size?.Text.Trim();
        var said = $"Fillet added: {arc}, of radius {size}, tangent to {k.A} and {k.B}, which were shortened to meet it; the radius is held by a dimension.";
        var joinedBy = joins.Where(n => Kind(n) == "on").ToList();
        if (joinedBy.Count > 0)
        {
            said += $" {Words(joinedBy)} joined them at the corner, and {arc} joins them now, so it went.";
        }

        var account = new List<string>();
        if (moved.Count > 0)
        {
            var holder = (fullA ?? fullB) is null ? $"{corner}, a construction point where {k.A} and {k.B} met" : $"{corner}, the corner end of {(fullA ?? fullB)!.Split('.')[0]}";
            account.Add($"what held the corner now holds {holder}: {Words(moved.Concat(same))}");
        }

        foreach (var (full, line, whole) in new[] { (fullA, k.A, wholeA), (fullB, k.B, wholeB) })
        {
            if (full is not null)
            {
                account.Add($"what held the whole of {line} now holds {full}, a construction line that is {line} as it was: {Words(nodes.Where(n => whole.Contains(n.Id)))}");
            }
        }

        string? banner = null;
        if (account.Count > 0)
        {
            said += " What held the corner, or the whole of a line, now holds what the fillet added: see the message above the graph.";
            banner = $"Fillet rounded the corner of {k.A} and {k.B} with {arc}, and kept everything that held them: " + string.Join("; and ", account) +
                     $". Each still holds what it did. Undo puts the corner back as it was.";
        }

        return Commit(s, m, "Fillet", rewrite, said, [], m with { Chosen = [], Clicks = [] }, banner);
    }

    private static Literal Vector(Point2D p) => new(new Core.Values.VectorValue(Math.Round(p.X, 3) + 0.0, Math.Round(p.Y, 3) + 0.0, 0));

    // The fillet a click would make, from the corner chosen to as far as the pointer: its arc and the lines shortened.
    private static IEnumerable<SketchStroke> FilletPreview(AppState s, SketchMode m, SketchView view, Point2D pointer)
    {
        if (m.Chosen is not [var a, var b] || CornerOf(view, a, b).Corner is not { } k)
        {
            return [];
        }

        var radius = m.Size is { } size && Length(s, m.Node, size.Text) is { Problem: null, Millimetres: > 0 } typed ? typed.Millimetres : k.RadiusAt(Distance(pointer, k.At));
        radius = Math.Min(radius, k.Largest * 0.999);
        if (radius <= 0)
        {
            return [];
        }

        var (centre, onA, onB) = k.Arc(radius);
        var la = (SketchLine)view.Solution.Entity(a);
        var lb = (SketchLine)view.Solution.Entity(b);
        var counter = Cross(Minus(onA, centre), Minus(onB, centre)) > 0;
        return Outline([
            $"line pa {P(End(la, Other(k.AEnd)))} {P(onA)}", $"line pb {P(End(lb, Other(k.BEnd)))} {P(onB)}",
            counter ? $"arc pc {P(centre)} {P(onA)} {P(onB)}" : $"arc pc {P(centre)} {P(onB)} {P(onA)}",
        ]);
    }
}
