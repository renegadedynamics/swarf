using System.Globalization;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Selection;

/// <summary>
/// The selector steps Swarf applies itself, over Kerf's topology (D5 of docs/format-4.md): the edges round some faces,
/// a chain of edges that meet smoothly, and the nearest to a point. Kerf 0.9.0's <c>Selector</c> has none of them; if
/// it gains them, the export becomes Kerf's text and nothing in the file changes. The C# export writes the same three
/// as small helpers in the exported class (<see cref="ExportedCode"/>), which do exactly what these do.
/// </summary>
public static class SwarfSteps
{
    /// <summary>The largest turn, in degrees, from one edge to the next that a run carries on through: Kerf's own, for its
    /// <c>TangentChain</c>. An imported part's smooth edges meet a few hundredths of a degree out; a corner that shows is well past it.</summary>
    public const double Smooth = 0.5;

    /// <summary>How close two ends are to be one: Kerf's own tolerance.</summary>
    public const double Meet = 1e-6;

    // A shape's distance to a point. Kerf 0.10.0 asks whether the point is in a solid, and where it can't decide (a point
    // grazing a curved face) it fails rather than guess: the step can't choose, said in the selector's words, never taken
    // as near or as far.
    private static double Measured(Shape shape, Point3D point, string step)
    {
        try
        {
            return shape.DistanceTo(point);
        }
        catch (ModelingException e) when (e.Error.Code == Kerf.Measurement.MeasurementDiagnostics.ClassificationUnknown)
        {
            throw new SelectorException($"The step .{step} can't choose the nearest: Kerf couldn't tell whether the point is inside a solid, as it lies too near a curved face.")
            {
                Try = Values.InWords.Fixed("Move the step's point a little (0.01 mm will do), off the curved face."),
                Detail = e.Error.Message,
            };
        }
    }

    /// <summary>
    /// The edges so far that are round the faces an <see cref="OfStep"/> was given, taken together as the region they
    /// make (D5): all of their edges, each once; the edges on the region's outside boundary; or those round the openings
    /// inside it. An edge between two of the faces (or a face's own seam) is inside the region, so in neither of the
    /// last two. The faces must be of the same shape as the edges: faces of another solid share no edge with it, and
    /// that is said, not shown as nothing.
    /// </summary>
    public static ShapeList<Shape> EdgesRound(ModelShape part, ShapeList<Shape> current, OfStep step)
    {
        if (step.Faces is not Literal { Value: FacesValue faces })
        {
            throw new SelectorException($"The step .{step.Text} needs its faces worked out first.");
        }

        var own = part.Faces();
        if (faces.Faces.Any(f => !own.Any(o => o.IsSame(f))))
        {
            throw new SelectorException($"The faces the step .{OfStep.Name(step.Loop)}(…) takes are another shape's than the edges it narrows.")
            {
                Try = "Select the faces of the same solid as the edges.",
            };
        }

        var round = Region([.. faces.Faces], step.Loop);
        return new ShapeList<Shape>(current.Where(e => round.Any(r => r.IsSame(e))));
    }

    /// <summary>
    /// The edges of some faces taken together (D5): all, each once; or the boundary of the region they make, sorted into
    /// the outside and the openings. It goes by the faces' topology, never by where things happen to be. An edge is on
    /// the region's boundary where just one of the faces has it, once (an edge between two of them, or a face's own seam,
    /// which its face has twice, is inside). The boundary's loops follow the vertices the edges share, but a vertex where
    /// two loops touch doesn't join them unless the faces round it say so: two of a face's edges join there only if they
    /// are of the same wire (a hole touching the outside at a corner stays a hole), and two of different faces only if
    /// those faces meet at that vertex through edges between them. Then, within each region (faces joined by edges
    /// between them), the loop of greatest extent (the diagonal of the box round it) is the outside, and so is any as
    /// great (both rims of a cylinder's side); the rest are openings. That holds of a region that isn't flat too: a
    /// plate's top with a hole's wall has the hole's bottom rim for its opening.
    /// </summary>
    public static List<Shape> Region(IReadOnlyList<Face> faces, EdgeLoop loop)
    {
        // Every use of an edge by a face: by which face, and which of its wires. A seam is used twice by its face.
        var uses = new Dictionary<Shape, List<(int Face, int Wire)>>(ShapeComparer.Same);
        var all = new List<Shape>();
        for (var i = 0; i < faces.Count; i++)
        {
            var wires = faces[i].Wires().ToList();
            for (var w = 0; w < wires.Count; w++)
            {
                foreach (var edge in wires[w].Edges().Select(e => e.AsShape()))
                {
                    if (!uses.TryGetValue(edge, out var used))
                    {
                        uses[edge] = used = [];
                        all.Add(edge);
                    }

                    used.Add((i, w));
                }
            }
        }

        if (loop == EdgeLoop.All)
        {
            return all;
        }

        // The regions: faces joined by an edge between two of them.
        var region = Enumerable.Range(0, faces.Count).ToArray();
        int Root(int i) => region[i] == i ? i : region[i] = Root(region[i]);
        foreach (var used in uses.Values)
        {
            foreach (var (other, _) in used.Skip(1))
            {
                region[Root(other)] = Root(used[0].Face);
            }
        }

        // At each vertex, the faces that meet there through an edge between them (or a seam): which loops may join there.
        var meeting = new Dictionary<Shape, List<(int, int)>>(ShapeComparer.Same);
        var boundary = new List<(Shape Edge, int Face, int Wire)>();
        var at = new Dictionary<Shape, List<int>>(ShapeComparer.Same);
        foreach (var edge in all)
        {
            var used = uses[edge];
            var ends = Vertices(edge);
            if (used.Count > 1)
            {
                foreach (var v in ends)
                {
                    if (!meeting.TryGetValue(v, out var pairs))
                    {
                        meeting[v] = pairs = [];
                    }

                    pairs.AddRange(used.Skip(1).Select(u => (used[0].Face, u.Face)));
                }

                continue;
            }

            foreach (var v in ends)
            {
                if (!at.TryGetValue(v, out var here))
                {
                    at[v] = here = [];
                }

                here.Add(boundary.Count);
            }

            boundary.Add((edge, used[0].Face, used[0].Wire));
        }

        // The boundary, in loops.
        var loops = Enumerable.Range(0, boundary.Count).ToArray();
        int Loop(int i) => loops[i] == i ? i : loops[i] = Loop(loops[i]);
        foreach (var (v, here) in at)
        {
            var pairs = meeting.GetValueOrDefault(v) ?? [];
            for (var a = 0; a < here.Count; a++)
            {
                for (var b = a + 1; b < here.Count; b++)
                {
                    var (x, y) = (boundary[here[a]], boundary[here[b]]);
                    if (x.Face == y.Face ? x.Wire == y.Wire : MeetThere(x.Face, y.Face, pairs))
                    {
                        loops[Loop(here[b])] = Loop(here[a]);
                    }
                }
            }
        }

        var grouped = Enumerable.Range(0, boundary.Count).GroupBy(Loop).Select(g =>
        {
            var members = g.ToList();
            var box = Extent.Round(members.Select(i => Boxes.Of(boundary[i].Edge).Box));
            return (Edges: members.Select(i => boundary[i].Edge).ToList(), Region: Root(boundary[members[0]].Face), Extent: Length(box.Size));
        }).ToList();
        var greatest = grouped.GroupBy(l => l.Region).ToDictionary(g => g.Key, g => g.Max(l => l.Extent));
        var outside = grouped.Where(l => l.Extent >= greatest[l.Region] - Meet - 1e-9 * greatest[l.Region]).ToList();
        return [.. (loop == EdgeLoop.Outer ? outside : grouped.Except(outside)).SelectMany(l => l.Edges)];
    }

    // Whether two faces meet at a vertex through edges between faces there: joined, one to the next, by those edges.
    private static bool MeetThere(int a, int b, List<(int, int)> pairs)
    {
        var reached = new HashSet<int> { a };
        for (var grew = true; grew && !reached.Contains(b);)
        {
            grew = false;
            foreach (var (x, y) in pairs)
            {
                if (reached.Contains(x) != reached.Contains(y))
                {
                    reached.Add(x);
                    reached.Add(y);
                    grew = true;
                }
            }
        }

        return reached.Contains(b);
    }

    // An edge's vertices, each once (a closed edge's one).
    private static List<Shape> Vertices(Shape edge) =>
        [.. edge.Vertices().Select(v => v.AsShape()).GroupBy(v => v, ShapeComparer.Same).Select(g => g.Key)];

    private static double Length(double[] v) => Math.Sqrt(v.Sum(x => x * x));

    /// <summary>
    /// The edges so far, each with the whole smooth run it is part of (Kerf's <c>TangentChain</c>), in the shape's own order: at
    /// each end the run goes on along the one edge there that carries on from the last, turning by no more than
    /// <see cref="Smooth"/>. It stops at a corner, and where two edges carry on alike, never choosing between them
    /// (<see cref="Stops"/> says where).
    /// </summary>
    public static ShapeList<Shape> Chained(ModelShape part, ShapeList<Shape> current)
    {
        var (run, closed) = (new HashSet<Shape>(ShapeComparer.Same), new HashSet<Shape>(ShapeComparer.Same));
        foreach (var edge in current)
        {
            // Every edge is followed, one already in another's run too: where edges fork, a run in along one arm goes on where one
            // back from beyond the fork stops, so which came first must not matter. A run that closes is the same from each of its edges.
            if (closed.Contains(edge))
            {
                continue;
            }

            var followed = Kerf.Modeling.Operations.TangentChain(part, edge.As<Edge>());
            if (!followed.TryGetValue(out var wire))
            {
                throw new SelectorException("Kerf couldn't follow the smooth run from an edge.") { Detail = followed.Error?.Message };
            }

            run.UnionWith(wire.Edges().Select(e => e.AsShape()));
            if (wire.IsClosed)
            {
                closed.UnionWith(wire.Edges().Select(e => e.AsShape()));
            }
        }

        return new ShapeList<Shape>(part.Edges().Select(e => e.AsShape()).Where(run.Contains));
    }

    /// <summary>Why a run of edges ends where it does, where a maker might have thought it went on.</summary>
    /// <param name="At">Where it stops.</param>
    /// <param name="Turn">How sharply the straightest edge there turns from it, in degrees; null where two or more carry on smoothly alike.</param>
    public sealed record Stop(Point3D At, double? Turn);

    /// <summary>The sharpest corner, in degrees, that a run stopping at it is said to be nearly smooth: a turn few would see.</summary>
    public const double NearlySmooth = 5;

    /// <summary>
    /// Where the runs some edges make (<see cref="Chained"/>) stop though something nearly carries them on: at a fork, or at a corner of no more
    /// than <see cref="NearlySmooth"/>. A plain corner is no surprise, so isn't told.
    /// </summary>
    public static IReadOnlyList<Stop> Stops(ModelShape part, ShapeList<Shape> run)
    {
        var all = part.Edges().Select(e => e.AsShape()).ToList();
        var ends = all.Select(Ends).ToList();
        var inRun = all.Select(e => run.Any(r => r.IsSame(e))).ToArray();
        var stops = new List<Stop>();
        for (var i = 0; i < all.Count; i++)
        {
            for (var end = 0; inRun[i] && end < ends[i].Length; end++)
            {
                var (at, away) = ends[i][end];
                // How far each other end there is from carrying straight on, and whether the run has it.
                var turns = Enumerable.Range(0, all.Count).SelectMany(j => ends[j].Select((e, n) => (Edge: j, End: n, e.At, e.Away)))
                    .Where(o => (o.Edge != i || o.End != end) && o.At.DistanceTo(at) <= Meet)
                    .Select(o => (o.Edge, Turn: 180 - Degrees(away, o.Away))).ToList();
                var smooth = turns.Count(t => t.Turn <= Smooth);
                if (smooth == 1 || turns.Count == 0 || smooth == 0 && turns.Min(t => t.Turn) > NearlySmooth || stops.Any(s => s.At.DistanceTo(at) <= Meet))
                {
                    continue;
                }

                // Past a fork or a slight corner that is taken in already, by a pick of its own, there is nothing to say.
                if (!turns.Where(t => t.Turn <= (smooth > 1 ? Smooth : NearlySmooth)).All(t => inRun[t.Edge]))
                {
                    stops.Add(new Stop(at, smooth > 1 ? null : turns.Min(t => t.Turn)));
                }
            }
        }

        return stops;
    }

    private static double Degrees(Vector3D a, Vector3D b) => Math.Acos(Math.Clamp(a.X * b.X + a.Y * b.Y + a.Z * b.Z, -1, 1)) * 180 / Math.PI;

    // An edge's two ends, each with the direction the edge leaves it in; none for an edge Kerf can't follow.
    private static (Point3D At, Vector3D Away)[] Ends(Shape edge)
    {
        try
        {
            var e = edge.As<Edge>();
            var (start, end) = (e.PositionAt(0), e.PositionAt(1));
            var (leaving, arriving) = (Unit(e.TangentAt(0)), Unit(e.TangentAt(1)));
            return leaving is { } l && arriving is { } a ? [(start, l), (end, new Vector3D(-a.X, -a.Y, -a.Z))] : [];
        }
        catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException, out var threw))
        {
            KerfFaults.Caught(e, threw, "an edge's ends and the way it leaves them, to follow a chain");
            return [];
        }
    }

    private static Vector3D? Unit(Vector3D v)
    {
        var length = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
        return length > 1e-12 ? new Vector3D(v.X / length, v.Y / length, v.Z / length) : null;
    }

    /// <summary>
    /// The nearest of the edges or faces so far to the step's point, as many as its count, in order of distance (Kerf's
    /// distance, to the nearest place on each). Where the last one kept and the first one left are as near as each other,
    /// which is kept would be a coin toss: an error, saying so.
    /// </summary>
    public static ShapeList<Shape> Nearest(ShapeList<Shape> current, NearStep step, string what)
    {
        if (step.Point is not Literal { Value: VectorValue p })
        {
            throw new SelectorException($"The step .{step.Text} needs a point: three lengths, a vector from the origin.");
        }

        if (SelectorStep.PlaceOf(step.Count) is not { } count || count < 1)
        {
            throw new SelectorException($"The step .{step.Text} keeps a whole number of the nearest, 1 or more.");
        }

        var point = new Point3D(p.X, p.Y, p.Z);
        var measured = current.Select(s => (Shape: s, Distance: Measured(s, point, step.Text))).OrderBy(x => x.Distance).ToList();
        if (count < measured.Count && measured[count].Distance - measured[count - 1].Distance <= Meet)
        {
            throw new SelectorException($"The step .{step.Text} can't choose: {(count == 1 ? $"two {what}" : $"the {Nth(count)} and the {Nth(count + 1)} of the {what}")} " +
                                        $"nearest the point are as near as each other, {InWords.Figure(measured[count].Distance, NumberValue.Format(measured[count].Distance), 4)} mm from it.")
            {
                Try = "Give a point nearer the one you mean, or keep more of them.",
            };
        }

        return new ShapeList<Shape>(measured.Take(count).Select(x => x.Shape));
    }

    /// <summary>The code of a made-by step naming another shape than the selector's own (F14).</summary>
    public const string MadeByElsewhere = "swarf.made-by-elsewhere";

    /// <summary>The code of a made-by step whose node's operation has no record Swarf can trust for what it made.</summary>
    public const string MadeByUnrecorded = "swarf.made-by-unrecorded";

    /// <summary>The code of a made-by step whose node made none of the kind selected.</summary>
    public const string MadeByNothing = "swarf.made-by-nothing";

    /// <summary>
    /// The edges or faces so far that the step's node made (D5; F14): <see cref="Made"/> of its result. The node must have
    /// been given its value, and is judged as the evaluator judges it (<see cref="Problem"/>), so a rule applied in hand
    /// (a count, a suggestion's proof) and the graph's evaluation answer alike.
    /// </summary>
    public static ShapeList<Shape> MadeBy(ModelShape part, Selects of, ShapeList<Shape> current, MadeByStep step)
    {
        if (step.Node is not Literal { Value: PartValue or SketchValue } given)
        {
            throw new SelectorException("A made-by step needs the node it names worked out first.");
        }

        if (Problem(given.Value, of, step.Name ?? "the node it names", part) is { } problem)
        {
            throw problem;
        }

        var made = Made(ModelOf(given.Value)!, of);
        return new ShapeList<Shape>(current.Where(e => made.Any(m => m.IsSame(e))));
    }

    /// <summary>
    /// What a node's result says its operation made (D5; F14), of edges or of faces. Kerf's record of the operation answers
    /// (<c>Select.Last</c>): what it brought in or created, not what descends only from what was there before it. One
    /// thing Swarf reads more fully, from the same record: where the operation's inputs held no solid (an Extrude, a
    /// Revolve or a Loft made a new solid of a sketch or of faces), everything of the result is the operation's, the
    /// profile's own face and a full turn's seams too, which <c>Last</c> counts as the profile's.
    /// </summary>
    public static ShapeList<Shape> Made(ModelShape model, Selects of)
    {
        var all = of == Selects.Edges ? model.Edges().AsShapes() : model.Faces().AsShapes();
        // A solid made from what held no solid: the rule is for a solid's result only, never a sketch's (a Round corners'
        // record is of the sketch it reshaped, and calling all of it made would count the lines it only trimmed).
        return model.History is { AddedInputs.Count: 0, ExistingInputs: { Count: > 0 } before } && before.All(b => b.Solids().Count == 0) && model.Solids().Count > 0
            ? all
            : of == Selects.Edges ? Last(model.Edges(Select.Last)).AsShapes() : Last(model.Faces(Select.Last)).AsShapes();
    }

    // Kerf's record of what the operation made (Kerf 0.10.0 gives it as a result): it fails only where there is no record
    // (modeling.no-history), which Problem refuses first; met anyway, it is the same refusal, never "made nothing".
    // Its warnings are the selection's, kept as the node's (Warned.Kept), as the exported code keeps them.
    private static ShapeList<T> Last<T>(Result<ShapeList<T>> made) where T : IShape =>
        Warned.Kept(made).TryGetValue(out var list) ? list
        : throw Unrecorded("Swarf can't say what the node made: Kerf keeps no record of what that operation makes.", "Choose another rule for them.");

    /// <summary>
    /// The one answer to "can this node be named for what it made, and is it this selector's shape" (D5; F14), for the
    /// evaluator, the inspector, the rule finder and the tools alike: null where it can, else the error saying why and what
    /// to do, in the maker's words. Judged from the node's result, never from a list of operations.
    /// </summary>
    /// <param name="result">The node's result.</param>
    /// <param name="of">What is selected.</param>
    /// <param name="name">The node, as a maker reads it.</param>
    /// <param name="shape">The shape the selector selects of; null to ask only whether the node can be named at all.</param>
    /// <param name="shapeName">That shape's node, as a maker reads it, where it is one.</param>
    /// <param name="here">The node the selector is written in, as a maker reads it.</param>
    /// <param name="inside">Where the node's result is made by nodes inside it: what it is ("a Repeat", "a call of a
    /// function"); null for an operation's node.</param>
    public static SelectorException? Problem(Value result, Selects of, string name, ModelShape? shape = null, string? shapeName = null, string? here = null,
                                             string? inside = null)
    {
        var what = of == Selects.Edges ? "edges" : "faces";
        // A result the nodes inside its node made says so wherever it goes (PartValue.MadeInside): named or given through
        // an input, a path or a list's item, the same error, in the same words, naming that node.
        if (inside is null && ((result as PartValue)?.MadeInside ?? (result as SketchValue)?.MadeInside) is { } mark)
        {
            (name, inside) = mark;
        }

        if (inside is not null)
        {
            var where = inside.Contains("function", StringComparison.Ordinal) ? "inside the function" : $"inside {name}'s block";
            return Unrecorded($"Swarf can't say which {what} {name} made: it is {inside}, whose result the nodes inside it made, and Kerf's record is of one operation.",
                $"Make the selection {where}, of the node there that made them, or choose another rule for them.");
        }

        if (ModelOf(result) is not { } model)
        {
            return Unrecorded($"Swarf can't say which {what} {name} made: it gives no solid or sketch.", "Choose another rule for them.");
        }

        if (shape is not null && !Own(model, shape))
        {
            var after = shapeName is null ? "another shape, made after it" : shapeName;
            var it = here ?? "this node";
            return new SelectorException($"Swarf can't yet follow the {what} {name} made through the steps after it: these {what} are selected of {after}.")
            {
                Code = MadeByElsewhere,
                Try = $"Choose another rule for the {what}. Only one step can sit straight after {name} and select by what it made: if this is " +
                      $"to be that one, splice {it} up to straight after {name} (Alt+Shift+Up, or Shift as you drag), so the steps after it work on " +
                      $"its result; any other step that selects by what {name} made then needs another rule.",
            };
        }

        if (Unrecorded(result) is { } why)
        {
            return Unrecorded($"Swarf can't say which {what} {name} made: {why}.", "Choose another rule for them.");
        }

        if (model.History is not { } record)
        {
            return Unrecorded($"Swarf can't say which {what} {name} made: Kerf keeps no record of what that operation makes.",
                "Choose another rule for them. Kerf records what an Extrude by a distance or through (tapered, only where it drafts or rules its sides exactly; " +
                "up to a face only when it joins or cuts), a Revolve, a Loft, a Sweep, a Shell, a Thicken one way, a Join, a Cut, an Intersect, a Hole, a " +
                "Fillet, a Chamfer, a Draft, a Mirror joined to its solid, a Pattern and the primitives make; not a Split, a Scale, an Offset of a " +
                "sketch, a Thicken each side, a taper Kerf had to loft or made both ways, or an Extrude up to a face made a new solid.");
        }

        // A sketch's operation whose record names no input at all (Round corners' does so) can't be told from what it
        // reshaped: every line would be "new", the straight ones it only trimmed too.
        if (model is Sketch && record is { ExistingInputs.Count: 0, AddedInputs.Count: 0 })
        {
            return Unrecorded($"Swarf can't say which {what} {name} made: Kerf records the sketch it gives as made from nothing, so what it made " +
                              "can't be told from what it was given.", "Choose another rule for them.");
        }

        // What happened decides, never a warning's code: it made something where some of what it made is its own (new, or
        // only from what it brought). A Boolean that changed nothing, its tool only touching, holds only faces that were
        // there and that the tool's touch merely split; one copy of a pattern missing its target doesn't stop the rest.
        if (Made(model, of) is { Count: > 0 } made)
        {
            return MadeAll(model) || Own(record, made) ? null : Nothing($"{Capital(name)} made no {what} of its own: what it touched was all there before it, and it changed nothing.", what);
        }

        // Nothing brought, and every face and edge a rebuilt one of the solid it was given: a mirror, made as a new
        // solid, records its copy so. Which of them it "made" is all or none, and the record can't say which a maker means.
        // Both records read only to word this refusal (tried: their warnings aren't a result's), as the exported code reads them.
        if (record is { AddedInputs.Count: 0, ExistingInputs.Count: > 0 } && Warned.Trying(() => Last(model.Faces(Select.Last)).Count == 0 && Last(model.Edges(Select.Last)).Count == 0))
        {
            return Unrecorded($"Swarf can't say which {what} {name} made: Kerf records every face and edge of its result as one of the solid it was given, " +
                              "rebuilt where it went, so the record can't tell what it made from what it was given.",
                "Choose another rule for them; or join it to the solid it copies, where what the copy brings is told apart.");
        }

        return Nothing($"{Capital(name)} made no {what}: everything of its result was there before it.", what);
    }

    // Whether any of what a record calls made is the operation's own: not what was there before it kept or rebuilt (a
    // face of the target split by a tool that only touched it). What it generated from what was there (a fillet's face,
    // from an edge it rounded) is its own.
    private static bool Own(ModelHistory record, ShapeList<Shape> made)
    {
        var before = record.TraceOf(record.ExistingInputs);
        return made.Any(s => !before.IsUntouched(s) && !before.IsModified(s));
    }

    // Whether all of a result is the operation's: a solid made from what held no solid.
    private static bool MadeAll(ModelShape model) =>
        model.History is { AddedInputs.Count: 0, ExistingInputs: { Count: > 0 } before } && before.All(b => b.Solids().Count == 0) && model.Solids().Count > 0;

    private static SelectorException Unrecorded(string message, string tryThis) => new(message) { Code = MadeByUnrecorded, Try = tryThis };

    private static SelectorException Nothing(string message, string what) =>
        new(message) { Code = MadeByNothing, Try = $"Choose another rule for the {what}, or select of the node that made them." };

    /// <summary>
    /// The node a maker or a selector's shape reaches (F14): the node a reference names, or the node a path into a
    /// group or a list reaches, by its names and places; null for a function's input, or where there is none.
    /// </summary>
    public static Graphs.Node? Reached(Argument argument, Func<Graphs.NodeId, Graphs.Node?> find)
    {
        switch (argument)
        {
            case NodeReference r:
                return find(r.Node);
            case PathReference { Root: NodeReference root } path:
            {
                var node = find(root.Node);
                foreach (var step in path.Steps)
                {
                    var inside = node?.Blocks.SelectMany(b => b.Nodes).ToList();
                    node = step switch
                    {
                        NameStep n when node is { Operation: Operations.Flow.Assembly } => Graphs.AssemblyShapes.Step(node, n.Name).Node,
                        NameStep n => inside?.FirstOrDefault(x => x.Name == n.Name),
                        IndexStep i when inside is not null && i.Position >= 0 && i.Position < inside.Count => inside[i.Position],
                        _ => null,
                    };
                }

                return node;
            }

            default:
                return null;
        }
    }

    /// <summary>A maker or a selector's shape as a maker reads it: a node by its name, a path as the inspector shows one
    /// (feature.drilled, holes[2]), a function's input by its name; null where it has no name to say.</summary>
    public static string? Called(Argument argument, Func<Graphs.NodeId, Graphs.Node?> find) => argument switch
    {
        NodeReference r => find(r.Node)?.Name,
        PathReference { Root: NodeReference root } p when find(root.Node)?.Name is { } name => name + string.Concat(p.Steps.Select(s => s.ToString())),
        Input i => $"the input {i.Name}",
        _ => null,
    };

    /// <summary>A solid's or a sketch's shape, of a node's result; null for anything else.</summary>
    public static ModelShape? ModelOf(Value value) => value switch
    {
        PartValue p => p.Part,
        SketchValue s => s.Sketch,
        _ => null,
    };

    /// <summary>Whether a maker's shape is the selector's own: the same shape, with the same record, so the record answers
    /// for what is selected.</summary>
    public static bool Own(ModelShape maker, ModelShape part) =>
        ReferenceEquals(maker, part) || maker.Equals(part) && ReferenceEquals(maker.History, part.History) && maker.GetType() == part.GetType();

    /// <summary>Why a node's result, though it carries Kerf's record, doesn't say what that node made (see
    /// <see cref="PartValue.Unrecorded"/>); null where it does.</summary>
    public static string? Unrecorded(Value value) => value switch
    {
        PartValue p => p.Unrecorded,
        SketchValue s => s.Unrecorded,
        _ => null,
    };

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static string Nth(int n) => n.ToString(CultureInfo.InvariantCulture) + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    /// <summary>Whether exported code calls one of the helpers.</summary>
    public static bool Used(string code) =>
        System.Text.RegularExpressions.Regex.IsMatch(code, @"(?<![\w.])(EdgesOf|OuterEdgesOf|HoleEdgesOf|Chain|Near|MadeBy|MadeEdges|MadeFaces|Maker)\(");

    /// <summary>
    /// The three steps as C#, written into the exported class where it uses one (C9; D5): the same rules as above, so the
    /// code gives the graph's result. A step that can't choose throws, as the graph's node fails.
    /// </summary>
    public const string ExportedCode = """

            /// <summary>The edges so far that are round some faces taken together: all of their edges.</summary>
            private static ShapeList<Edge> EdgesOf(ShapeList<Edge> edges, ShapeList<Face> faces) => Round(edges, Region(faces, null));

            /// <summary>The edges so far on the outside boundary of the region the faces make together.</summary>
            private static ShapeList<Edge> OuterEdgesOf(ShapeList<Edge> edges, ShapeList<Face> faces) => Round(edges, Region(faces, true));

            /// <summary>The edges so far round the openings in the region the faces make together.</summary>
            private static ShapeList<Edge> HoleEdgesOf(ShapeList<Edge> edges, ShapeList<Face> faces) => Round(edges, Region(faces, false));

            private static ShapeList<Edge> Round(ShapeList<Edge> edges, System.Collections.Generic.List<Edge> round) =>
                new(edges.Where(e => round.Any(x => x.IsSame(e))));

            // All the faces' edges (outer null); or the region's boundary: each edge just one face has, once (a seam, twice
            // in its face, is inside), in loops along shared vertices, two of a face's edges joining only within one wire
            // and two of different faces only where those faces meet at that vertex through edges between them. In each
            // region the loop of greatest extent is the outside (and any as great); the rest are openings.
            private static System.Collections.Generic.List<Edge> Region(ShapeList<Face> faces, bool? outer)
            {
                var same = Kerf.Topology.ShapeComparer<Edge>.Same;
                var list = faces.ToList();
                var uses = new System.Collections.Generic.Dictionary<Edge, System.Collections.Generic.List<(int Face, int Wire)>>(same);
                var all = new System.Collections.Generic.List<Edge>();
                for (var i = 0; i < list.Count; i++)
                {
                    var wires = list[i].Wires().ToList();
                    for (var w = 0; w < wires.Count; w++)
                        foreach (var edge in wires[w].Edges())
                        {
                            if (!uses.TryGetValue(edge, out var used)) { uses[edge] = used = new(); all.Add(edge); }
                            used.Add((i, w));
                        }
                }

                if (outer is null) return all;
                var region = Enumerable.Range(0, list.Count).ToArray();
                int Root(int i) => region[i] == i ? i : region[i] = Root(region[i]);
                foreach (var used in uses.Values) foreach (var u in used.Skip(1)) region[Root(u.Face)] = Root(used[0].Face);
                var vertex = Kerf.Topology.ShapeComparer<Vertex>.Same;
                var meeting = new System.Collections.Generic.Dictionary<Vertex, System.Collections.Generic.List<(int, int)>>(vertex);
                var at = new System.Collections.Generic.Dictionary<Vertex, System.Collections.Generic.List<int>>(vertex);
                var boundary = new System.Collections.Generic.List<(Edge Edge, int Face, int Wire)>();
                foreach (var edge in all)
                {
                    var used = uses[edge];
                    var ends = edge.Vertices().Distinct(vertex).ToList();
                    foreach (var v in ends)
                    {
                        if (used.Count > 1)
                        {
                            if (!meeting.TryGetValue(v, out var pairs)) meeting[v] = pairs = new();
                            pairs.AddRange(used.Skip(1).Select(u => (used[0].Face, u.Face)));
                        }
                        else
                        {
                            if (!at.TryGetValue(v, out var here)) at[v] = here = new();
                            here.Add(boundary.Count);
                        }
                    }

                    if (used.Count == 1) boundary.Add((edge, used[0].Face, used[0].Wire));
                }

                var loops = Enumerable.Range(0, boundary.Count).ToArray();
                int Loop(int i) => loops[i] == i ? i : loops[i] = Loop(loops[i]);
                foreach (var (v, here) in at)
                {
                    var pairs = meeting.TryGetValue(v, out var p) ? p : new();
                    bool Meet(int a, int b)
                    {
                        var reached = new System.Collections.Generic.HashSet<int> { a };
                        for (var grew = true; grew && !reached.Contains(b);)
                        {
                            grew = false;
                            foreach (var (x, y) in pairs)
                                if (reached.Contains(x) != reached.Contains(y)) { reached.Add(x); reached.Add(y); grew = true; }
                        }

                        return reached.Contains(b);
                    }

                    for (var a = 0; a < here.Count; a++)
                        for (var b = a + 1; b < here.Count; b++)
                        {
                            var (x, y) = (boundary[here[a]], boundary[here[b]]);
                            if (x.Face == y.Face ? x.Wire == y.Wire : Meet(x.Face, y.Face)) loops[Loop(here[b])] = Loop(here[a]);
                        }
                }

                var grouped = Enumerable.Range(0, boundary.Count).GroupBy(Loop).Select(g =>
                {
                    var members = g.Select(i => boundary[i]).ToList();
                    var min = new[] { members.Min(m => Boxes.Of(m.Edge).Box.Minimum.X), members.Min(m => Boxes.Of(m.Edge).Box.Minimum.Y), members.Min(m => Boxes.Of(m.Edge).Box.Minimum.Z) };
                    var max = new[] { members.Max(m => Boxes.Of(m.Edge).Box.Maximum.X), members.Max(m => Boxes.Of(m.Edge).Box.Maximum.Y), members.Max(m => Boxes.Of(m.Edge).Box.Maximum.Z) };
                    return (Edges: members.Select(m => m.Edge).ToList(), Region: Root(members[0].Face), Extent: Math.Sqrt(Enumerable.Range(0, 3).Sum(i => Math.Pow(max[i] - min[i], 2))));
                }).ToList();
                var greatest = grouped.GroupBy(l => l.Region).ToDictionary(g => g.Key, g => g.Max(l => l.Extent));
                var outside = grouped.Where(l => l.Extent >= greatest[l.Region] - 1e-6 - 1e-9 * greatest[l.Region]).ToList();
                return (outer.Value ? outside : grouped.Except(outside)).SelectMany(l => l.Edges).ToList();
            }

            /// <summary>The edges so far, each with the whole smooth run it is part of: on along the one edge at each end that carries on
            /// from the last, stopping at a corner and where two carry on alike.</summary>
            private static ShapeList<Edge> Chain(ModelShape shape, ShapeList<Edge> edges)
            {
                var run = edges.SelectMany(e => Warned.Kept(TangentChain(shape, e)).Value.Edges()).ToHashSet(Kerf.Topology.ShapeComparer<Edge>.Same);
                return new ShapeList<Edge>(shape.Edges().Where(run.Contains));
            }

            /// <summary>A shape's distance to a point; where Kerf can't decide whether the point is in a solid (Kerf 0.10.0),
            /// the step's refusal in the selector's words, as the node's.</summary>
            private static double Measured(Kerf.Topology.Shape shape, Point3D point)
            {
                try
                {
                    return shape.DistanceTo(point);
                }
                catch (ModelingException e) when (e.Error.Code == Kerf.Measurement.MeasurementDiagnostics.ClassificationUnknown)
                {
                    throw new Refused("swarf.bad-selector", $"The nearest can't be chosen: Kerf couldn't tell whether the point is inside a solid, as it lies too near a curved face.");
                }
            }

            /// <summary>The nearest of the shapes so far to a point, as many as count; a tie at the last kept throws.</summary>
            private static ShapeList<T> Near<T>(ShapeList<T> shapes, Vector3D at, double count) where T : IShape
            {
                var point = new Point3D(at.X, at.Y, at.Z);
                var n = (int)count;
                var measured = shapes.Select(s => (Shape: s, Distance: Measured(s.AsShape(), point))).OrderBy(x => x.Distance).ToList();
                if (n < measured.Count && measured[n].Distance - measured[n - 1].Distance <= 1e-6)
                {
                    throw new Refused("swarf.bad-selector", $"Two are as near the point as each other, {measured[n].Distance} mm from it.");
                }

                return new ShapeList<T>(measured.Take(n).Select(x => x.Shape));
            }

            /// <summary>The shapes so far that an operation made (made: MadeEdges or MadeFaces of its result).</summary>
            private static ShapeList<T> MadeBy<T>(ShapeList<T> shapes, ShapeList<T> made) where T : IShape =>
                new(shapes.Where(s => made.Any(m => m.AsShape().IsSame(s.AsShape()))));

            /// <summary>A node's result, checked as the graph checks it before asking what it made: Kerf keeps a record of
            /// it, and the record isn't merely that of the shape the node was given.</summary>
            private static T Maker<T>(T made, ModelShape? given, string name) where T : ModelShape =>
                made.History is null ? throw new Refused("swarf.made-by-unrecorded", $"Swarf can't say what {name} made: Kerf keeps no record of what that operation makes.")
                : given is not null && ReferenceEquals(made.History, given.History) ? throw new Refused("swarf.made-by-unrecorded", $"Swarf can't say what {name} made: it gives back the shape it was given, so it made nothing of its own.")
                : made;

            /// <summary>The edges an operation made, by Kerf's record: what it brought in or created; everything, where what it
            /// was given held no solid (an extrusion of a sketch). None is an error, as in the graph. Kerf's record fails only
            /// where there is none, which Maker refuses first, so its Value is there.</summary>
            private static ShapeList<Edge> MadeEdges(ModelShape made) => Made(made, made.Edges(), Warned.Kept(made.Edges(Select.Last)).Value, () => Warned.Trying(() => made.Faces(Select.Last).Value.Count));

            /// <summary>The faces an operation made, by the same rule.</summary>
            private static ShapeList<Face> MadeFaces(ModelShape made) => Made(made, made.Faces(), Warned.Kept(made.Faces(Select.Last)).Value, () => Warned.Trying(() => made.Edges(Select.Last).Value.Count));

            // The other kind's record is read only to word a refusal, as the node reads it (tried: its warnings aren't a result's).
            private static ShapeList<T> Made<T>(ModelShape made, ShapeList<T> all, ShapeList<T> last, System.Func<int> otherLast) where T : IShape
            {
                var record = made.History!;
                var result = record.AddedInputs.Count == 0 && record.ExistingInputs.Count > 0 && record.ExistingInputs.All(b => b.Solids().Count == 0) && made.Solids().Count > 0 ? all : last;
                var before = record.TraceOf(record.ExistingInputs);
                if (result.Count > 0 && !ReferenceEquals(result, all) && !result.Any(s => !before.IsUntouched(s.AsShape()) && !before.IsModified(s.AsShape())))
                {
                    throw new Refused("swarf.made-by-nothing", "It made none of its own: what it touched was all there before it, and it changed nothing.");
                }

                return result.Count > 0 ? result
                    : record.AddedInputs.Count == 0 && record.ExistingInputs.Count > 0 && otherLast() == 0
                        ? throw new Refused("swarf.made-by-unrecorded", "Swarf can't say what it made: Kerf records its result as the solid it was given, rebuilt where it went.")
                        : throw new Refused("swarf.made-by-nothing", "It made none: everything of its result was there before it.");
            }

        """;
}
