using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of Loft as one piece of code, which the node runs and the C# export writes into the class it exports (C9: it
/// runs without Swarf), so the graph and the code can't disagree: what the node refuses, the code refuses, with the same
/// code. Between the markers only Kerf, System and LINQ are used, and every type is written as the exported file's usings
/// find it.
/// <para>
/// The loft itself is Kerf's. What is Swarf's: which of the list's items are sections and which a point; that a line gives a
/// direction and never a way along it, as only one way can leave a section (<see cref="Lofted"/>); and that an end asked for is
/// read back from Kerf's report, so a loft that didn't make it is refused rather than shown as if it had (<see cref="Held"/>).
/// </para>
/// </summary>
public static class Lofts
{
    /// <summary>What a loft is refused by where its list isn't one it can pass through.</summary>
    public const string Sections = "swarf.loft";

    /// <summary>An end that asks of a point what only a section with edges has: faces beside it, or sides to lean.</summary>
    public const string PointEnd = "swarf.loft-point-end";

    /// <summary>An end Kerf's own report says isn't as asked.</summary>
    public const string EndMissed = "swarf.loft-end-missed";

    /// <summary>The warning of a curvature end that was searched for a miss, not proved to have none.</summary>
    public const string EndUnproved = "swarf.loft-end-unproved";

    /// <summary>The warning of an end whose weight is so small that it turns away at once, and looks like a crease.</summary>
    public const string EndAbrupt = "swarf.loft-end-abrupt";

    /// <summary>A loft told to join at named points whose sections have none, or have lost them.</summary>
    public const string NoNames = "swarf.loft-no-names";

    /// <summary>A name that isn't on every section, or not on its outline.</summary>
    public const string NameMissing = "swarf.loft-name-missing";

    /// <summary>One name on two points of a section.</summary>
    public const string NameTwice = "swarf.loft-name-twice";

    /// <summary>Named points of one outline that all share a corner, so nothing says where round it the loft starts.</summary>
    public const string NamesShare = "swarf.loft-names-share";

    /// <summary>A loft built with a named point, or a corner between two, joined to another place than its own.</summary>
    public const string NamesMissed = "swarf.loft-names-missed";

    /// <summary>The warning of a loft whose sections have names it doesn't join by.</summary>
    public const string NamesUnused = "swarf.loft-names-unused";

    // <exported>
    // Kerf holds a tangent, leaning or curvature end within 1e-7 rad of what is asked, and a curvature within 1e-6 of its
    // size: a report past these is an end not made, whatever Kerf says of the rest.
    private const double AngleHeld = 1e-6, CurvatureHeld = 2e-6;

    // The least weight whose turn reads as a curve. Kerf holds an end at the section itself, however small its weight, but the
    // turn away from it tightens as the weight's square, at any size of loft: measured on lofts turning by 9, 22 and 45
    // degrees, at 1 a tenth of the turn or less is made within a hundredth of the loft's height, at 0.1 about half to three quarters, at
    // 0.01 all but a few hundredths, which nobody can tell from a crease. It is a warning and not a refusal, as a long loft
    // leaning hard builds only with a small weight.
    private const double LeastWeight = 0.1;

    /// <summary>The loft through a list's items, as the exported code makes it before any target: the node's own three steps,
    /// Kerf's warnings and Swarf's kept as every step's are (<see cref="Warned"/>).</summary>
    /// <param name="named">Join corners is At named points.</param>
    public static Part Made(System.Collections.Generic.IEnumerable<object> items, ModelLoftOptions options, bool named = false)
    {
        System.Collections.Generic.IReadOnlyList<object> given = [.. items];
        var sections = SectionsOf(given);
        var lofted = Warned.Value(named ? AtNames(given, sections, options) : Lofted(sections, options));
        Warned.Keep([.. Held(lofted, sections), .. named ? [] : Unjoined(given, sections)]);
        return lofted.Part;
    }

    /// <summary>
    /// Kerf's loft joined at the sections' named points: its tags. Every section with edges has every name, once, on its
    /// outline or a hole's, or the loft is refused; a point takes none, as the loft runs to it from everywhere. Between two
    /// neighbouring named points the corners join in order where both sections have as many there (Kerf's connectors), and
    /// by how far round they are where they haven't, which is Kerf's own rule. So one name says only where to start, and the
    /// rest follow in order. An outline or a hole with no name joins as if the loft had none.
    /// </summary>
    public static global::Kerf.Result<LoftedPart> AtNames(System.Collections.Generic.IReadOnlyList<object> items, System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options)
    {
        var outlines = sections.Select((s, n) => s.Type == ShapeKind.Vertex ? null : new Outline(n, (Sketch)items[n])).ToList();
        var edged = outlines.OfType<Outline>().ToList();
        var names = edged.SelectMany(o => o.Section.Tags).Distinct(System.StringComparer.Ordinal).Order(System.StringComparer.Ordinal).ToList();
        if (names.Count == 0)
        {
            throw new Refused("swarf.loft-no-names", "The loft joins at named points, and no section has one.",
                "Name the point to start from on every section, with the same name: in the sketch, or with Name a point, after any step that makes a new sketch of it, " +
                "as such a step doesn't keep names (it says which it dropped). Or set Join corners to By shape.");
        }

        foreach (var outline in edged)
        {
            foreach (var name in names)
            {
                outline.Find(name, edged.First(o => o.Section.Tags.Contains(name)).Number);
            }
        }

        // A point two names share, on any section, can't be where the loft starts round: another of that outline's is.
        var sharing = names.Where(a => names.Any(b => a != b && edged.Any(o => o.At[a].DistanceTo(o.At[b]) <= Same))).ToList();
        foreach (var together in edged.SelectMany(o => names.GroupBy(n => o.On[n].Loop)).Where(g => g.Count() > 1 && g.All(sharing.Contains)))
        {
            throw new Refused("swarf.loft-names-share", $"The points named {string.Join(" and ", together)} share a corner of a section, and no other point of that outline is named, so where the loft starts round it can't be told.",
                "Name one more corner of that outline, on every section, that no other name is on.");
        }

        // Which way round a section runs is seen along the loft there: from the section before it to the one after.
        var middles = sections.Select((x, n) => outlines[n]?.Centre ?? x.Center()).ToList();
        Vector3D Along(int n) => middles[System.Math.Min(n + 1, middles.Count - 1)] - middles[System.Math.Max(n - 1, 0)];
        var pairs = Enumerable.Range(0, outlines.Count - 1).Select(n => outlines[n] is { } from && outlines[n + 1] is { } to
            ? Between(from, to, names, sharing, sameWay: from.Forward(Along(n)) == to.Forward(Along(n + 1))) : []).ToList();

        // The names that share no corner first, as Kerf starts the loft's sides at the first.
        var result = Ordered(sections, options with { Tags = [.. names.OrderBy(n => sharing.Contains(n) ? 1 : 0)] }, pairs,
            [.. sections.Select((x, n) => x.Type == ShapeKind.Vertex ? x : (IShape)items[n])]);
        if (result.TryGetValue(out var lofted))
        {
            Joined(lofted.Part, outlines, names, pairs);
        }

        return result;
    }

    // Kerf's loft with the corners between names joined in order. On a bend, which way round a section runs can be nearer
    // than a rule of Swarf's can tell, and Kerf is the judge: the two ways differ only where three points or more are joined
    // round one loop, and three joined the wrong way round cross, which Kerf refuses, naming the pair, before it builds
    // anything. So a pair refused is tried the other way, once; what Kerf then builds is the right way, and what it
    // refuses both ways is refused. The way that joins more is tried first, as only a way with joins can be refused.
    private static global::Kerf.Result<LoftedPart> Ordered(System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options,
        System.Collections.Generic.List<System.Collections.Generic.List<System.Collections.Generic.List<(Point3D From, Point3D To)>>> pairs, System.Collections.Generic.IReadOnlyList<IShape> tagged)
    {
        var joined = pairs.SelectMany((ways, n) => ways.Count == 0 ? [] : ways[0].Select(c => new LoftConnector(n, new SectionPoint.Near(c.From), new SectionPoint.Near(c.To))));
        var result = Lofted(sections, options with { Connectors = [.. joined] }, tagged: tagged);
        if (result.Diagnostics.FirstOrDefault(d => d.IsError) is { } crossed && crossed.Code.Value == "modeling.loft-connectors-cross" &&
            crossed.TryGetValue("section", out var at) && (int)at < pairs.Count && pairs[(int)at].Count > 1)
        {
            pairs[(int)at].RemoveAt(0);
            return Ordered(sections, options, pairs, tagged);
        }

        return result;
    }

    // The solid held to its names: an edge of it runs from each named point, and each corner joined between two, to its own on
    // the next section, as Kerf says every joined line is an edge. Read from the solid, not from what was asked for.
    private static void Joined(Part part, System.Collections.Generic.IReadOnlyList<Outline?> outlines, System.Collections.Generic.IReadOnlyList<string> names,
        System.Collections.Generic.List<System.Collections.Generic.List<System.Collections.Generic.List<(Point3D From, Point3D To)>>> pairs)
    {
        const double near = 1e-5;
        var edges = part.Edges().Select(e => (Shape)e).ToList();
        for (var n = 0; n + 1 < outlines.Count; n++)
        {
            if (outlines[n] is not { } from || outlines[n + 1] is not { } to)
            {
                continue;
            }

            foreach (var (a, b, what) in names.Select(x => (from.At[x], to.At[x], $"the point named {x}")).Concat(pairs[n].Take(1).SelectMany(w => w).Select(c => (c.From, c.To, "a corner between named points"))))
            {
                if (!edges.Any(e => e.DistanceTo(a) <= near && e.DistanceTo(b) <= near))
                {
                    throw new Refused("swarf.loft-names-missed", $"The loft was built with {what} on section {n + 1} joined to another place on section {n + 2} than its own, so it was refused.",
                        "Name more of the corners, on every section; and please report it, with the file.");
                }
            }
        }
    }

    /// <summary>The warning where every section has a point of one name, and the loft isn't set to join at them: a name is only
    /// ever for a loft, so it was most likely meant.</summary>
    public static System.Collections.Generic.IEnumerable<global::Kerf.Diagnostic> Unjoined(System.Collections.Generic.IReadOnlyList<object> items, System.Collections.Generic.IReadOnlyList<Shape> sections)
    {
        var named = sections.Select((s, n) => s.Type == ShapeKind.Vertex ? null : ((Sketch)items[n]).Tags).OfType<System.Collections.Generic.IReadOnlyList<string>>().ToList();
        if (named.Count > 1 && named[0].FirstOrDefault(name => named.All(t => t.Contains(name))) is { } both)
        {
            yield return global::Kerf.Diagnostic.Warning(new global::Kerf.DiagnosticCode("swarf.loft-names-unused"),
                $"Every section has a point named {both}, and the loft doesn't join them, as its Join corners isn't At named points.");
        }
    }

    /// <summary>Kerf's loft through the sections, its result as Kerf gives it. An edge or an axis gives a line, and which way
    /// along it is nobody's choice: only one way leaves the first section for the next, or goes on into the last. So where
    /// Kerf finds a direction pointing back, it is turned round, and any other failure is Kerf's to say. Kerf checks both
    /// before it builds anything.</summary>
    public static global::Kerf.Result<LoftedPart> Lofted(System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options, int turned = 0,
        System.Collections.Generic.IReadOnlyList<IShape>? tagged = null)
    {
        PointEnds(sections, options);
        // The sketches themselves where the loft joins at their names, which are the sketch's, not its bare shape's.
        var result = tagged is null ? global::Kerf.Modeling.Operations.Loft(sections, options) : global::Kerf.Modeling.Operations.Loft(tagged, options);
        return turned < 2 && TurnedRound(result.Diagnostics, options) is { } round ? Lofted(sections, round, turned + 1, tagged) : result;
    }

    /// <summary>Both ends held to what was asked of them, refused where one isn't so; and what there is to warn of.</summary>
    public static System.Collections.Generic.List<global::Kerf.Diagnostic> Held(LoftedPart lofted, System.Collections.Generic.IReadOnlyList<Shape> sections) => Held(lofted.Report, sections);

    /// <summary>The same from Kerf's report alone, which a surface's loft gives too.</summary>
    public static System.Collections.Generic.List<global::Kerf.Diagnostic> Held(LoftReport report, System.Collections.Generic.IReadOnlyList<Shape> sections) =>
        [.. new[] { (End: report.Start, First: true), (End: report.End, First: false) }
            .SelectMany(e => e.End is null ? [] : Held(e.End, e.First, sections[e.First ? 0 : ^1].Type == ShapeKind.Vertex))];

    /// <summary>What Kerf is given for a list's items: sketches of one face each, and a point (a vector, or a sketch of one
    /// point alone) first or last, where the loft closes to a tip; refused by its place in the list where it is neither.</summary>
    public static System.Collections.Generic.List<Shape> SectionsOf(System.Collections.Generic.IReadOnlyList<object> items)
    {
        if (items.Count < 2)
        {
            throw new Refused("swarf.loft", $"A loft needs at least two sections; the list has {items.Count}.",
                "Put the sketches to loft through in the list's block, in order, each on a plane of its own.");
        }

        var sections = items.Select((item, n) => item switch
        {
            Vector3D v => At(new Point3D(v.X, v.Y, v.Z)),
            Point3D p => At(p),
            Sketch s when s.Faces().Count == 0 && s.Edges().Count == 0 && s.Vertices() is [var only] => At(only.Center()),
            Sketch s when s.Faces().Count == 0 => throw new Refused("swarf.no-faces", $"Section {n + 1} has no faces, so there's nothing to loft through.",
                "Draw a closed shape in its sketch; or, for a tip, one point and nothing else, first or last."),
            Sketch s when s.Faces().Count > 1 => throw new Refused("swarf.loft", $"Section {n + 1} has {s.Faces().Count} separate faces, and a loft carries one from section to section.",
                "Draw each in a sketch of its own and make a loft of each, joining them after; or join them into one shape."),
            Sketch s => (Shape)s.Shape,
            _ => throw new Refused("swarf.wrong-argument", $"Sections must all be sketches, or a point first or last; item {n} is neither."),
        }).ToList();
        for (var n = 1; n < sections.Count - 1; n++)
        {
            if (sections[n].Type == ShapeKind.Vertex)
            {
                throw new Refused("swarf.loft", $"Section {n + 1} is a point, and a loft can close to a point only at its first or last section.",
                    "Move the point to the start or the end of the list, or make two lofts that meet at it.");
            }
        }

        if (sections.All(s => s.Type == ShapeKind.Vertex))
        {
            throw new Refused("swarf.loft", "Both sections are points, so there is nothing to loft: at least one must be a sketch.",
                "Add a sketch between the two points, for a shape that closes at both ends.");
        }

        return sections;
    }

    // How near two points are to be one: as near as a named point lies to its outline (PointNames).
    private const double Same = 1e-6;

    // A section's outline and holes, each a round of edges with its corners counted along it, and its named points on them.
    private sealed class Outline
    {
        public Outline(int index, Sketch section)
        {
            (Number, Section) = (index + 1, section);
            var face = section.Faces()[0];
            Centre = face.Center();
            var normal = face.NormalAt(Centre);
            Facing = new Vector3D(normal.X, normal.Y, normal.Z);
            Loops = [.. face.InnerWires().Prepend(Warned.Value(face.OuterWire())).Select(w => new Loop([.. w.Edges()]))];
        }

        public int Number { get; }

        public Sketch Section { get; }

        public Point3D Centre { get; }

        /// <summary>The way its plane faces.</summary>
        public Vector3D Facing { get; }

        /// <summary>Whether its outline runs one way or the other, seen along a direction.</summary>
        public bool Forward(Vector3D along) => Loops[0].Turns(along);

        public System.Collections.Generic.IReadOnlyList<Loop> Loops { get; }

        public System.Collections.Generic.Dictionary<string, Point3D> At { get; } = [];

        // Which loop a name's point is on (0 the outline, then the holes), and how far round: 2.5 is half way along the edge
        // after corner 2.
        public System.Collections.Generic.Dictionary<string, (int Loop, double Round)> On { get; } = [];

        public void Find(string name, int also)
        {
            var tagged = Section.TaggedPoints(name);
            if (!tagged.IsSuccess)
            {
                // A name in other letters is likely the one meant, and joining it unasked would be a guess.
                throw Section.Tags.FirstOrDefault(t => string.Equals(t, name, System.StringComparison.OrdinalIgnoreCase)) is { } alike
                    ? new Refused("swarf.loft-name-missing", $"Section {Number} has a point named {alike}, and section {also} one named {name}: a name must be written the same on every section.",
                        $"Rename one of them, so both are {name}.")
                    : new Refused("swarf.loft-name-missing", $"Section {Number} has no point named {name}, which section {also} has. A loft that joins at named points needs each name on every section.",
                        $"Name the point of section {Number} that {name} is to join, or take the name {name} off the others. If it was named before a step that makes a new sketch of it (a Cut, a Scale, a Round corners), " +
                        "which doesn't keep names and says which it dropped, name it again after that step, with Name a point.");
            }

            // One place counts once, however many vertices are there; and only on the outline or a hole, which is all a loft joins.
            var points = Warned.Value(tagged).Select(t => t.Point).ToList();
            var on = points.Where(p => Loops.Any(l => l.Place(p) is not null)).ToList();
            if (on.Count > 0 && on.Any(p => p.DistanceTo(on[0]) > Same))
            {
                throw new Refused("swarf.loft-name-twice", $"Section {Number} has more than one point named {name}, so which one to join can't be told.", "Give each point a name of its own.");
            }

            points = on.Count > 0 ? on : points;
            At[name] = points[0];
            for (var n = 0; n < Loops.Count; n++)
            {
                if (Loops[n].Place(points[0]) is { } round)
                {
                    On[name] = (n, round);
                    return;
                }
            }

            throw new Refused("swarf.loft-name-missing", $"The point named {name} isn't on section {Number}'s outline, nor a hole's, so nothing there can be joined.", "Name a corner of the section, or a point on its edge.");
        }
    }

    // One round of a section's edges, in order.
    private sealed class Loop
    {
        private readonly System.Collections.Generic.List<(Edge Edge, bool Back)> _edges = [];

        public Loop(System.Collections.Generic.IReadOnlyList<Edge> edges)
        {
            // Kerf gives a wire's edges in order round it; which way each runs is read from where it meets the next.
            foreach (var first in new[] { false, true })
            {
                _edges.Clear();
                var back = first;
                foreach (var edge in edges)
                {
                    back = _edges.Count == 0 ? first : edge.PositionAt(0).DistanceTo(End(_edges[^1])) > Same;
                    _edges.Add((edge, back));
                }

                if (Enumerable.Range(0, edges.Count).All(n => Start(_edges[n]).DistanceTo(End(_edges[(n + edges.Count - 1) % edges.Count])) <= Same))
                {
                    break;
                }
            }

            // A circle's one vertex is where it was drawn from, not a corner.
            Corners = edges.Count == 1 ? [] : [.. _edges.Select(Start)];
        }

        public System.Collections.Generic.IReadOnlyList<Point3D> Corners { get; }

        public int Count => _edges.Count;

        private static Point3D Start((Edge Edge, bool Back) e) => e.Edge.PositionAt(e.Back ? 1 : 0);

        private static Point3D End((Edge Edge, bool Back) e) => e.Edge.PositionAt(e.Back ? 0 : 1);

        public double? Place(Point3D point)
        {
            for (var n = 0; n < Corners.Count; n++)
            {
                if (Corners[n].DistanceTo(point) <= Same)
                {
                    return n;
                }
            }

            for (var n = 0; n < _edges.Count; n++)
            {
                if (((Shape)_edges[n].Edge).DistanceTo(point) <= Same)
                {
                    var along = System.Math.Clamp(_edges[n].Edge.ParameterAtPoint(point), 0, 1);
                    return (n + (_edges[n].Back ? 1 - along : along)) % _edges.Count;
                }
            }

            return null;
        }

        // Which way round it runs, seen along a direction: the sign of the area it goes round.
        public bool Turns(Vector3D along)
        {
            var points = _edges.SelectMany(e => new[] { 0, 0.25, 0.5, 0.75 }.Select(t => e.Edge.PositionAt(e.Back ? 1 - t : t))).ToList();
            var area = 0.0;
            for (var n = 1; n + 1 < points.Count; n++)
            {
                area += (points[n] - points[0]).Cross(points[n + 1] - points[0]).Dot(along);
            }

            return area > 0;
        }
    }

    // The corners joined between neighbouring named points of two sections, where both have as many there: for each way round
    // the one can run beside the other, the likelier first (`sameWay`: both outlines run alike, or not), but the one that
    // joins more before it. A way that puts the names themselves in another order isn't one; where neither fits, the names
    // cross, and are left to Kerf, which refuses them.
    private static System.Collections.Generic.List<System.Collections.Generic.List<(Point3D From, Point3D To)>> Between(Outline from, Outline to, System.Collections.Generic.IReadOnlyList<string> names,
        System.Collections.Generic.IReadOnlyList<string> sharing, bool sameWay)
    {
        var ways = new[] { sameWay, !sameWay }.Select(same => InOrder(from, to, names, sharing, same)).OfType<System.Collections.Generic.List<(Point3D From, Point3D To)>>().ToList();
        return [.. ways.OrderByDescending(w => w.Count)];
    }

    // The same for one way round, or null where the names come in another order that way.
    private static System.Collections.Generic.List<(Point3D From, Point3D To)>? InOrder(Outline from, Outline to, System.Collections.Generic.IReadOnlyList<string> names,
        System.Collections.Generic.IReadOnlyList<string> sharing, bool same)
    {
        const double tie = 1e-9;
        var joined = new System.Collections.Generic.List<(Point3D From, Point3D To)>();
        foreach (var on in names.GroupBy(n => from.On[n].Loop))
        {
            if (on.Select(n => to.On[n].Loop).Distinct().Count() > 1)
            {
                continue; // Kerf's to refuse
            }

            var (a, b) = (from.Loops[on.Key], to.Loops[to.On[on.First()].Loop]);
            // A hole's edges may be listed the other way round from its outline's, on one section and not the other.
            var alike = same == ((a.Turns(from.Facing) == from.Loops[0].Turns(from.Facing)) == (b.Turns(to.Facing) == to.Loops[0].Turns(to.Facing)));
            var start = on.First(n => !sharing.Contains(n) || on.Count() == 1);
            static double Past(double round, double begin, int count, bool forward)
            {
                var past = ((forward ? round - begin : begin - round) % count + count) % count;
                return past > count - tie ? 0 : past;
            }

            double OnA(double round) => Past(round, from.On[start].Round, a.Count, true);
            double OnB(double round) => Past(round, to.On[start].Round, b.Count, alike);
            var order = on.Select(n => (A: OnA(from.On[n].Round), B: OnB(to.On[n].Round))).OrderBy(p => p.A).ThenBy(p => p.B).Append((A: a.Count, B: b.Count)).ToList();
            if (Enumerable.Range(1, order.Count - 1).Any(n => order[n].B < order[n - 1].B - tie))
            {
                return null;
            }

            for (var n = 0; n + 1 < order.Count; n++)
            {
                var (left, right) = (order[n], order[n + 1]);
                var cornersA = Enumerable.Range(0, a.Corners.Count).Select(c => (At: a.Corners[c], Round: OnA(c))).Where(c => c.Round > left.A + tie && c.Round < right.A - tie).OrderBy(c => c.Round).ToList();
                var cornersB = Enumerable.Range(0, b.Corners.Count).Select(c => (At: b.Corners[c], Round: OnB(c))).Where(c => c.Round > left.B + tie && c.Round < right.B - tie).OrderBy(c => c.Round).ToList();
                if (cornersA.Count == cornersB.Count)
                {
                    joined.AddRange(cornersA.Zip(cornersB, (c, d) => (c.At, d.At)));
                }
            }
        }

        return joined;
    }

    private static Shape At(Point3D p) => global::Kerf.Construction.ShapeFactory.VertexAt(p);

    // What an end asks that a point hasn't got, said as that before Kerf refuses it as options that conflict.
    public static void PointEnds(System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options)
    {
        foreach (var (section, end, name) in new[] { (sections[0], options.Start, "first"), (sections[^1], options.End, "last") })
        {
            var lacks = section.Type != ShapeKind.Vertex ? null : end switch
            {
                SectionCondition.Tangent or SectionCondition.Curvature => "there are no faces beside it to carry on",
                SectionCondition.Perpendicular { Taper: var taper } when taper != default => "it has no sides to lean: a taper there means nothing",
                _ => null,
            };
            if (lacks is not null)
            {
                throw new Refused("swarf.loft-point-end", $"The loft's {name} section is a point, so {lacks}.",
                    "Make that end Square to the section with no taper, or Along a direction, for a rounded nose; or Free, for a sharp tip.");
            }
        }
    }

    /// <summary>The options with the end whose direction points back against the loft turned round, where that is all Kerf
    /// refused; null where it isn't.</summary>
    public static ModelLoftOptions? TurnedRound(System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> said, ModelLoftOptions options) =>
        Backwards(said) is not { } at ? null : at == 0 ? options with { Start = Turned(options.Start) } : options with { End = Turned(options.End) };

    // Which end's direction points back against the loft (0 the first), where that is all Kerf refused.
    private static int? Backwards(System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> said) =>
        said.FirstOrDefault(d => d.IsError) is { } refused && refused.Code.Value == "modeling.loft-direction-not-along" &&
        refused.TryGetValue("cosine", out var cosine) && cosine < -1e-3 && refused.TryGetValue("section", out var section) ? (int)section : null;

    private static SectionCondition Turned(SectionCondition end) =>
        end is SectionCondition.Along along ? new SectionCondition.Along(along.Direction * -1, along.Weight) : end;

    // An end held to what was asked of it, by Kerf's report of the surface it made: refused where it isn't; warned of where
    // its curvature was only searched, or its weight (the one it was made with, Kerf's own where none was given) is too small
    // for anybody to see it.
    private static System.Collections.Generic.IEnumerable<global::Kerf.Diagnostic> Held(LoftReport.EndReport end, bool first, bool point)
    {
        if (end.Requested is SectionCondition.Free)
        {
            yield break;
        }

        var which = first ? "leaves its first section" : "arrives at its last section";
        if (end.AngleFromRequested is not { } off || !(off.Radians <= AngleHeld) ||
            end.Requested is SectionCondition.Curvature && !(end.CurvatureFromRequested <= CurvatureHeld))
        {
            throw new Refused("swarf.loft-end-missed", $"The loft {which} otherwise than asked, by Kerf's own measure, so it was refused.",
                "Make that end Free, or change its weight; and please report it, with the file.");
        }

        if (end.Requested is SectionCondition.Curvature && end.Proved != true)
        {
            yield return global::Kerf.Diagnostic.Warning(new global::Kerf.DiagnosticCode("swarf.loft-end-unproved"),
                $"The loft {which} bending as the faces do wherever it was measured, but Kerf can't prove it everywhere on a face of this kind.")
                .WithValue("section", first ? 0 : 1);
        }

        if (end.Weight is { } weight && weight < LeastWeight)
        {
            yield return global::Kerf.Diagnostic.Warning(new global::Kerf.DiagnosticCode("swarf.loft-end-abrupt"),
                $"The loft {which} as asked for so short a way, with a weight under {LeastWeight}, that {(point ? "its nose is as good as sharp" : "any turn there looks like a crease")}.")
                .WithValue("section", first ? 0 : 1).WithValue("weight", weight).WithValue("point", point ? 1 : 0);
        }
    }
    // </exported>
}
