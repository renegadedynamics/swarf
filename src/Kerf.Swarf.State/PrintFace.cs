using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Geometry;
using Face = Kerf.Topology.Face;

namespace Kerf.Swarf.State;

/// <summary>
/// Which way up the printed part goes, worked out from the face the maker chose, now: the face found again on the part
/// by its rule and checked against what it selected when chosen (D6), its outward normal the way down. Where the face
/// can't be found, or what is found isn't what was chosen, the way up is <see cref="Doubt"/>: said, and nothing is turned
/// by guesswork.
/// </summary>
/// <param name="Down">The way down onto the bed, a unit direction in the model's coordinates: −Z as drawn, and while in
/// doubt.</param>
public sealed record PrintWayUp(Vector3 Down)
{
    /// <summary>As drawn: −Z down.</summary>
    public static PrintWayUp AsDrawn { get; } = new(-Vector3.UnitZ);

    /// <summary>Why the face chosen for the bed can't be trusted now, in Swarf's words; null where it can (or there is
    /// none: as drawn).</summary>
    public string? Doubt { get => InWords.Plain(DoubtCarrying); init => DoubtCarrying = value; }

    // The same with its figures carried (InWords).
    internal string? DoubtCarrying { get; private init; }

    /// <summary>What Kerf warned in finding the way up (the part's and the face's boxes, the turn), in Swarf's words: said
    /// with it by whoever shows it. None where it was worked out within another's taking (the print checks, an export),
    /// which says them itself.</summary>
    public IReadOnlyList<Notice> Warnings { get; init; } = [];

    /// <summary>The face on the bed now, by its number in the printed part's faces; null as drawn or in doubt.</summary>
    public int? Face { get; init; }

    /// <summary>Whether a face was chosen and found, so the part is turned.</summary>
    public bool Turned => Face is not null && Doubt is null;

    /// <summary>In words: "as drawn, its Z up", or "on the face chosen for the bed (its outward normal (0, −1, 0))".</summary>
    public string Said => InWords.In(SaidCarrying, Unit);

    /// <summary>The way up with its words in a document's unit.</summary>
    public PrintWayUp In(NumberUnit unit) => this with { Unit = unit, DoubtCarrying = InWords.In(DoubtCarrying, unit), Warnings = [.. Warnings.Select(w => w.In(unit))] };

    // The unit its words are in: millimetres, until it is shown.
    private NumberUnit Unit { get; init; } = NumberUnit.Millimetre;

    internal string SaidCarrying => !Turned ? "as drawn, its Z up"
        : FaceHidden ? $"with the face chosen for the bed down (it faces {Describe(Down)} in the model), though that face is on a body hidden in the view"
        : Above > PrintGeometry.OnBed ? $"printed with the face chosen for the bed downwards (it faces {Describe(Down)} in the model), though it doesn't touch the bed: the part rests on what lies lower, {InWords.Figure(Above, NumberValue.Format(Math.Round(Above, 2)), 2)} mm below it"
        : $"with the face chosen for the bed down (it faces {Describe(Down)} in the model)";

    /// <summary>How far the face chosen stands above where the part rests on the bed, in millimetres: 0 where it is on it.</summary>
    public double Above { get; init; }

    /// <summary>Whether the face chosen is on a solid that is hidden, so it isn't in the file or the checks: the part goes the
    /// same way up, resting on what is shown.</summary>
    public bool FaceHidden { get; init; }

    /// <summary>"−Y" for an axis, "(0.71, 0, −0.71)" for any other direction.</summary>
    public static string Describe(Vector3 d)
    {
        foreach (var (axis, v) in new[] { ("X", Vector3.UnitX), ("Y", Vector3.UnitY), ("Z", Vector3.UnitZ) })
        {
            if (Vector3.Distance(d, v) < 1e-5f)
            {
                return "+" + axis;
            }

            if (Vector3.Distance(d, -v) < 1e-5f)
            {
                return "−" + axis;
            }
        }

        return $"({NumberValue.Format(Math.Round(d.X, 3))}, {NumberValue.Format(Math.Round(d.Y, 3))}, {NumberValue.Format(Math.Round(d.Z, 3))})";
    }
}

/// <summary>
/// The face on the bed (C29): chosen on a pick, kept as a selector of the printed part, found again each time it is
/// needed. One place, for the checks, the exports and the panel.
/// </summary>
public static class PrintFace
{
    /// <summary>The printed part: what an export of the graph writes (the model, its end as the view shows it,
    /// <see cref="ModelTaken"/>; or a list's or a group's shapes together), and its node; null where it is no solid.</summary>
    public static (NodeId Node, ModelShape Shape)? Printed(AppState s, NodeId? node = null)
    {
        try
        {
            var (id, _, shape, items) = Exports.Items(s, ShapeFormat.ThreeMf, node ?? ModelTaken.For(s, ShapeFormat.ThreeMf)?.Id);
            return shape is Part && items.All(i => i.Part is null) ? (id, shape) : null;
        }
        catch (ShapeExportException)
        {
            return null;
        }
    }

    /// <summary>
    /// Which way up the printed part (<paramref name="shape"/>, the result of <paramref name="node"/>) goes, by the
    /// document's print settings: as drawn; or the face chosen. Where the node the face was picked on (its selector's
    /// <c>of</c>) is on the way to <paramref name="node"/>, step by step through what each hands on, the face is found on
    /// that node by its rule (what is upstream of it decides it, so a change there is judged by <see cref="Found"/>) and
    /// carried forward, node by node (<see cref="Carried"/>); otherwise it is found on the printed part afresh, judged the
    /// same way. In doubt wherever it can't be told which face it is.
    /// </summary>
    public static PrintWayUp Of(AppState s) => Printed(s) is var (node, shape) ? Of(s, node, shape) : PrintWayUp.AsDrawn;

    /// <summary>Which way up the printed part goes (<see cref="Of(AppState)"/>), for a given node's shape, with what Kerf
    /// warned in working it out (<see cref="PrintWayUp.Warnings"/>).</summary>
    /// <param name="shown">The solids of the shape that are printed, a hidden one left out: only they rest on the bed. Null for all.</param>
    public static PrintWayUp Of(AppState s, NodeId node, ModelShape shape, IReadOnlyList<Kerf.Topology.Shape>? shown = null)
    {
        // Every box, turn and face found here is Kerf's measuring, outside any node: taken, so its warnings are said.
        var taken = KerfWarnings.Taken(() => Finding(s, node, shape, shown));
        return taken.Warnings.Count == 0 ? taken.Value : taken.Value with { Warnings = KerfWarnings.Said(taken.Warnings, "measure", "print orientation") };
    }

    private static PrintWayUp Finding(AppState s, NodeId node, ModelShape shape, IReadOnlyList<Kerf.Topology.Shape>? shown)
    {
        var print = s.Graph.Settings.Print;
        if (print.Face is not { } face)
        {
            return PrintWayUp.AsDrawn;
        }

        // The steps from the face's node to the printed one, along what each hands on: null where it isn't on the way. The
        // face's node by the node its Of reaches (a path into a group too), and a group by its shape's node, as a group
        // gives its shape wherever a shape goes.
        var path = HandingOn.Resolve(s.Graph, face.Of) is { Left.Count: 0 } reached ? PathFrom(s, ShapeNode(s, reached.Target), node) : null;
        Face found;
        if (path is null)
        {
            var (f, doubt) = Found(print, shape);
            if (doubt is not null)
            {
                return PrintWayUp.AsDrawn with { Doubt = doubt };
            }

            found = f;
        }
        else
        {
            var at = path[0];
            // A list (or a group showing several) picked on: its printed part, the solids it shows together, as the face
            // was found on when it was put on the bed (PutOnBed); a list's value is no one shape.
            var there = Shown.ShapeOf(OffValue.Shown(s.ResultOf(at))) ??
                        (s.ResultOf(at) is ListValue or GroupValue or OffValue { Passed: ListValue or GroupValue } ? Printed(s, at)?.Shape : null);
            if (there is null)
            {
                return PrintWayUp.AsDrawn with { Doubt = $"The face chosen for the bed was picked on {Telling.Name(s.Graph, at)}, which is off or failed now, so it can't be found." };
            }

            var (f, doubt) = Found(print, there);
            if (doubt is not null)
            {
                return PrintWayUp.AsDrawn with { Doubt = doubt };
            }

            var carried = f;
            var originalArea = carried.Area;
            for (var k = 1; k < path.Count; k++)
            {
                var step = path[k];
                if (s.Graph.Find(step)?.Node.Operation == Flow.Group)
                {
                    continue; // a group hands on its shape, unchanged
                }

                var result = Shown.ShapeOf(OffValue.Shown(s.ResultOf(step)));
                if (s.ResultOf(step) is OffValue)
                {
                    continue; // switched off: it hands on what it worked on, unchanged
                }

                if (result is null)
                {
                    return PrintWayUp.AsDrawn with { Doubt = $"The face chosen for the bed can't be followed through {Telling.Name(s.Graph, step)}." };
                }

                var (next, lost) = Carried(s, step, carried, result, originalArea);
                if (lost is not null)
                {
                    return PrintWayUp.AsDrawn with { Doubt = lost };
                }

                carried = next;
            }

            found = carried;
        }

        if (!found.TryGetPlane(out _))
        {
            return PrintWayUp.AsDrawn with { Doubt = "The face chosen for the bed isn't flat now, so it can't lie on the bed." };
        }

        var index = shape.Faces().Select((f, i) => (f, i)).Where(x => x.f.IsSame(found)).Select(x => x.i).DefaultIfEmpty(-1).First();
        if (index < 0)
        {
            return PrintWayUp.AsDrawn with { Doubt = "The face chosen for the bed isn't on the part being printed." };
        }

        var n = found.NormalAt();
        // How far the face stands above where the part rests needs the part's box (C32): where Kerf can't bound it, the part
        // isn't turned onto the face, as where it lies on the bed then can't be known; said, never a figure 1e100 below it.
        // The part is its solids: a sketch or a curve beside them in a list isn't what rests on the bed, however low it is.
        // Nor is a hidden solid: it isn't written.
        IReadOnlyList<Kerf.Topology.Shape> solids = shown ?? [.. shape.Solids().Select(x => (Kerf.Topology.Shape)x)];
        var hidden = shown is not null && !shown.Any(x => new Part(x).Faces().Any(f => f.IsSame(found)));
        var (above, why) = Above(solids.Count == 0 ? shape : new Part(solids), found);
        if (above is null)
        {
            return PrintWayUp.AsDrawn with { Doubt = $"The part can't be turned onto the face chosen for the bed: {why}" };
        }

        return new PrintWayUp(Vector3.Normalize(new Vector3((float)n.X, (float)n.Y, (float)n.Z))) { Face = index, Above = hidden ? 0 : above.Value, FaceHidden = hidden };
    }

    // How far a flat face stands above the lowest point of the part, the way up it puts the part: both turned by the one
    // turn, by Kerf's tight bounds.
    // Null where Kerf can't bound the part, as drawn or as turned (C32), with why: the reason of the box that failed, the
    // turned part's where only that one did.
    private static (double? Above, string Why) Above(ModelShape shape, Face face)
    {
        var n = face.NormalAt();
        if (PrintGeometry.TurningExactly((n.X, n.Y, n.Z)) is not var (axis, degrees))
        {
            var boxed = Boxes.Of(shape);
            return boxed.TryGet(out var part) ? (Boxes.Of((Kerf.Topology.Shape)face).Box.Minimum.Z - part.Minimum.Z, "") : (null, boxed.Said);
        }

        var turn = Axis3D.Through(Kerf.Geometry.Point3D.Origin, axis);
        var turnedBox = Boxes.Of(shape.Shape.Rotated(turn, Angle.FromDegrees(degrees)));
        return turnedBox.TryGet(out var turned)
            ? (Boxes.Of(((Kerf.Topology.Shape)face).Rotated(turn, Angle.FromDegrees(degrees))).Box.Minimum.Z - turned.Minimum.Z, "")
            : (null, turnedBox.Said);
    }

    // A node, or, for a group, its shape's node, as deep as groups nest (passing over what hands nothing on).
    private static NodeId ShapeNode(AppState s, NodeId id)
    {
        for (var guard = 0; guard < 256 && s.Graph.Find(id)?.Node is { Operation: Flow.Group } group &&
                            Flow.ShapeOf(group, Registry.Default.Find, n => s.Graph.Find(n)?.Node is { } x && HandingOn.HandsNothingOn(x, s.ResultOf(n))) is { } made; guard++)
        {
            id = made.Id;
        }

        return id;
    }

    // The nodes from the face's node to the printed one, each handing its shape to the next (its base, or a rigid step's
    // moved shape); null where the printed node isn't reached from the face's node so.
    private static List<NodeId>? PathFrom(AppState s, NodeId of, NodeId node)
    {
        var path = new List<NodeId> { node };
        var at = node;
        for (var guard = 0; at != of && guard < 4096; guard++)
        {
            if (s.Graph.Find(at)?.Node is not { } n || Previous(s, n) is not { } before)
            {
                return null;
            }

            path.Add(before);
            at = before;
        }

        if (at != of)
        {
            return null;
        }

        path.Reverse();
        return path;
    }

    // The node whose shape a node carries on: a group's shape's node (it gives its shape, as everywhere a shape goes); a
    // rigid step's moved shape; else its base, where that is a plain reference.
    private static NodeId? Previous(AppState s, Node node)
    {
        var registry = Registry.Default;
        if (node.Operation == Flow.Group)
        {
            return Flow.ShapeOf(node, registry.Find, id => s.Graph.Find(id)?.Node is { } n && HandingOn.HandsNothingOn(n, s.ResultOf(id)))?.Id;
        }

        if (registry.Find(node.Operation) is { Rigid: var (shapeName, transform) } operation && Inputs(s, node, operation) is { } inputs &&
            transform(inputs) is not null && node.Arguments.GetValueOrDefault(shapeName) is NodeReference moved)
        {
            return moved.Node;
        }

        return HandingOn.BaseOf(s.Graph, registry, node) is { Reference: NodeReference r } ? r.Node : null;
    }

    // The face carried through one step to its result: through a rigid one, moved with it and found where it lies (the
    // same plane, centre and area: exact); through any other, the face of the result on the same plane whose extent overlaps
    // it, one only, much the same size as the face chosen. Null with why where it can't be told.
    private static (Face Face, string? Doubt) Carried(AppState s, NodeId step, Face face, ModelShape result, double originalArea)
    {
        var node = s.Graph.Find(step)!.Node;
        var name = Telling.Name(s.Graph, step);
        if (Registry.Default.Find(node.Operation) is { Rigid: var (_, transformOf) } operation && Inputs(s, node, operation) is { } inputs &&
            transformOf(inputs) is { } transform)
        {
            // The face's centre, outward normal and area carried by the step's own transform (a reflection of the whole
            // solid reflects its outward normals with it), and the result's face found exactly there; else in doubt,
            // never a face nearby.
            var c = face.Center();
            var n = face.NormalAt();
            var centre = transform.Apply((c.X, c.Y, c.Z));
            var normal = transform.Direction((n.X, n.Y, n.Z));
            var area = face.Area * transform.Factor * transform.Factor;
            var scale = Math.Max(1, Math.Sqrt(area));
            var match = result.Faces().Where(f => f.TryGetPlane(out _) && f.NormalAt() is var fn &&
                                                  fn.X * normal.X + fn.Y * normal.Y + fn.Z * normal.Z > 1 - 1e-6 &&
                                                  Math.Abs(f.Area - area) <= 1e-6 * Math.Max(1, area) &&
                                                  f.Center() is var fc && Math.Sqrt((fc.X - centre.X) * (fc.X - centre.X) + (fc.Y - centre.Y) * (fc.Y - centre.Y) +
                                                                                    (fc.Z - centre.Z) * (fc.Z - centre.Z)) <= 1e-6 * scale).ToList();
            return match is [var one] ? (one, null) : (default, $"The face chosen for the bed, carried through {name}, isn't a face of its result where it should be.");
        }

        // Any other step: the face on the same plane that overlaps the one carried.
        // Flat faces, which Kerf always bounds (C32).
        var box = Boxes.Of(face).Box;
        var candidates = result.Faces().Where(f => f.TryGetPlane(out _) && Same(f, face) && Overlap(box, Boxes.Of(f).Box)).ToList();
        if (candidates is not [var only])
        {
            return (default, candidates.Count == 0
                ? $"The face chosen for the bed is gone after {name}: nothing of it is left on its plane."
                : $"The face chosen for the bed is {candidates.Count} faces after {name}, so which goes down can't be told.");
        }

        return only.Area < originalArea / 1.5 || only.Area > originalArea * 1.5
            ? (default, $"The face chosen for the bed isn't the face it was after {name}: it is {InWords.Figure(only.Area, NumberValue.Format(Math.Round(only.Area, 1)), 1)} mm², where the face chosen was {InWords.Figure(originalArea, NumberValue.Format(Math.Round(originalArea, 1)), 1)} mm².")
            : (only, null);
    }

    // An argument's value now: as the inspector works it out, and an inline call (a vector written in) by its operation.
    private static Value? ValueOf(AppState s, Node node, Argument argument)
    {
        if (argument is Selector selector)
        {
            return SelectionOf(s, node, selector);
        }

        if (Expressions.Value(s, argument) is { } known)
        {
            return known;
        }

        if (argument is not Call call || Registry.Default.Find(call.Operation) is not { } op)
        {
            return null;
        }

        var values = new Dictionary<string, Value>(StringComparer.Ordinal);
        foreach (var p in op.Parameters)
        {
            if ((call.Arguments.TryGetValue(p.Name, out var a) ? ValueOf(s, node, a) : p.Default) is not { } v || v is ErrorValue)
            {
                if (a is null && p.Optional)
                {
                    continue; // it may be left out, and is
                }

                return null;
            }

            values[p.Name] = v;
        }

        return op.Evaluate(new Core.Operations.Inputs(values));
    }

    // What a node's selector selects now: as the evaluation said it, else its rule applied to its shape's result.
    private static Value? SelectionOf(AppState s, Node node, Selector selector) =>
        Selectors.Selection(s, node.Id, selector) ??
        (selector is { Of: NodeReference of, Steps: { } steps } && Shown.ShapeOf(OffValue.Shown(s.ResultOf(of.Node))) is { } shape
            ? BuiltIn.Select(shape, selector.Selects, steps.On(shape))
            : null);

    // A node's inputs, from its arguments' values now; null where one isn't known.
    private static Core.Operations.Inputs? Inputs(AppState s, Node node, Operation operation)
    {
        var values = new Dictionary<string, Value>(StringComparer.Ordinal);
        foreach (var p in operation.Parameters)
        {
            // A selection (a Place against's faces) as the node was given it; any other argument as worked out now.
            var value = node.Arguments.TryGetValue(p.Name, out var a) ? ValueOf(s, node, a) : p.Default;
            if (value is null && a is null && p.Optional)
            {
                continue; // it may be left out, and is: the step says what it does without it
            }

            if (value is null or ErrorValue)
            {
                return null;
            }

            values[p.Name] = OffValue.Shown(value) ?? value;
        }

        return new Core.Operations.Inputs(values);
    }

    // Two flat faces on one plane facing one way: their normals within a millionth, and the one's centre on the other's
    // plane within a ten-thousandth of a millimetre.
    private static bool Same(Face a, Face b)
    {
        var (na, nb) = (a.NormalAt(), b.NormalAt());
        if (na.X * nb.X + na.Y * nb.Y + na.Z * nb.Z < 1 - 1e-6)
        {
            return false;
        }

        var (ca, cb) = (a.Center(), b.Center());
        return Math.Abs((ca.X - cb.X) * na.X + (ca.Y - cb.Y) * na.Y + (ca.Z - cb.Z) * na.Z) <= 1e-4;
    }

    private static bool Overlap(Kerf.Geometry.BoundingBox a, Kerf.Geometry.BoundingBox b)
    {
        // Overlapping along at least two axes by more than a hair (a flat box has no extent along its normal).
        var (x, y, z) = (Math.Min(a.Maximum.X, b.Maximum.X) - Math.Max(a.Minimum.X, b.Minimum.X), Math.Min(a.Maximum.Y, b.Maximum.Y) - Math.Max(a.Minimum.Y, b.Minimum.Y),
                         Math.Min(a.Maximum.Z, b.Maximum.Z) - Math.Max(a.Minimum.Z, b.Minimum.Z));
        return x >= -1e-6 && y >= -1e-6 && z >= -1e-6 && new[] { x, y, z }.Count(v => v > 1e-3) >= 2;
    }

    /// <summary>
    /// The face chosen, found by its rule on a shape, and judged: in doubt where its rule finds nothing, more than one
    /// face, one D6 calls changed, one of another size by more than half as much again (or two thirds), or facing another
    /// way, or where the part lies otherwise from it than when chosen (<see cref="See"/>: the mean of the part's corners
    /// and of their products, in the face's own frame, within a hundredth of the part's diagonal, at least 0.1 mm).
    /// </summary>
    private static (Face Face, string? Doubt) Found(PrintSettings print, ModelShape shape)
    {
        if (print.Face is not { Steps: { } steps } face)
        {
            return (default, "The face chosen for the bed has no rule, so it can't be found.");
        }

        var selected = BuiltIn.Select(shape, Selects.Faces, steps);
        if (selected is ErrorValue error)
        {
            return (default, $"The face chosen for the bed can't be found on the part now: {error.Carrying.Message}");
        }

        var faces = ((FacesValue)selected).Faces;
        if (faces.Count != 1)
        {
            return (default, $"The face chosen for the bed is {faces.Count} faces on the part now, so which goes down can't be told.");
        }

        if (BuiltIn.Remembered(selected, face.Expect, Selects.Faces).Warnings.FirstOrDefault(w => w.Code is BuiltIn.SelectionChanged or BuiltIn.NotRemembered) is { } changed)
        {
            return (default, $"The face chosen for the bed isn't the face it was: {changed.Carrying.Message}");
        }

        // Beyond D6's judgement, which takes "the top face" for the top face however it changed (right for a fillet's
        // edges): a face for the bed must still be that face.
        if (face.Expect?.Elements is [var was] && Expectation.Of(faces, shape).Elements is [var now])
        {
            if (was.Measure > 0 && (now.Measure < was.Measure / 1.5 || now.Measure > was.Measure * 1.5))
            {
                return (default, $"The face chosen for the bed isn't the face it was: its rule finds a face of {InWords.Figure(now.Measure, NumberValue.Format(Math.Round(now.Measure, 1)), 1)} mm², where the face chosen was {InWords.Figure(was.Measure, NumberValue.Format(Math.Round(was.Measure, 1)), 1)} mm².");
            }

            if (was.Facing.Count > 0 && now.Facing.Count > 0 && Dot(was.Facing[0], now.Facing[0]) < Math.Cos(Math.PI / 180))
            {
                return (default, "The face chosen for the bed isn't the face it was: its rule finds a face facing another way.");
            }
        }

        // Another face can sit just where the chosen one was, as large and facing the same way (the part turned half round,
        // mirrored, or a square part turned a quarter, upstream of the face's node). What tells them apart is how the rest
        // of the part lies from the face: seen from it, the part's corners' mean and the means of their products.
        if (print.Seen is { Count: 7 } then && See(shape, faces[0]) is { } seenNow)
        {
            // The part's size sets how near is near (C32): where Kerf can't bound it, the face can't be confirmed by it, and
            // is in doubt, never confirmed against a tolerance of 3e98.
            if (Boxes.Of(shape) is var boxed && !boxed.TryGet(out var box))
            {
                return (default, $"The face chosen for the bed can't be confirmed: {boxed.Said}");
            }

            var diagonal = box.Minimum.DistanceTo(box.Maximum);
            var tolerance = Math.Max(0.1, diagonal / 100);
            // Each figure compared in its own units: the means in millimetres, the products in square and cubic ones.
            double[] scale = [1, 1, 1, diagonal, diagonal, diagonal, diagonal * diagonal];
            for (var k = 0; k < 7; k++)
            {
                if (Math.Abs(then[k] - seenNow[k]) > tolerance * Math.Max(1, scale[k]))
                {
                    return (default, "The face chosen for the bed isn't the face it was: the face its rule finds now is where the chosen one was, but the rest of the part lies otherwise from it (the part was turned or mirrored).");
                }
            }
        }

        return (faces[0], null);
    }

    /// <summary>
    /// The part as seen from a flat face (<see cref="PrintSettings.Seen"/>): its corners, in the face's frame (origin the
    /// face's centre; u the model's X laid into the face, or Y where the face faces along X; v square to it in the face; w
    /// its outward normal), their mean along u, v and w, and the means of uv, vw, wu and uvw.
    /// </summary>
    public static double[]? See(ModelShape shape, Face face)
    {
        var n = face.NormalAt();
        var w = (n.X, n.Y, n.Z);
        var axis = Math.Abs(n.X) < 0.9 ? (1.0, 0.0, 0.0) : (0.0, 1.0, 0.0);
        var along = axis.Item1 * w.X + axis.Item2 * w.Y + axis.Item3 * w.Z;
        var u = (axis.Item1 - along * w.X, axis.Item2 - along * w.Y, axis.Item3 - along * w.Z);
        var length = Math.Sqrt(u.Item1 * u.Item1 + u.Item2 * u.Item2 + u.Item3 * u.Item3);
        u = (u.Item1 / length, u.Item2 / length, u.Item3 / length);
        var v = (w.Y * u.Item3 - w.Z * u.Item2, w.Z * u.Item1 - w.X * u.Item3, w.X * u.Item2 - w.Y * u.Item1);
        var c = face.Center();
        var corners = shape.Vertices();
        if (corners.Count == 0)
        {
            return null;
        }

        var sum = new double[7];
        foreach (var vertex in corners)
        {
            var (x, y, z) = (vertex.X - c.X, vertex.Y - c.Y, vertex.Z - c.Z);
            var (pu, pv, pw) = (x * u.Item1 + y * u.Item2 + z * u.Item3, x * v.Item1 + y * v.Item2 + z * v.Item3, x * w.X + y * w.Y + z * w.Z);
            sum[0] += pu;
            sum[1] += pv;
            sum[2] += pw;
            sum[3] += pu * pv;
            sum[4] += pv * pw;
            sum[5] += pw * pu;
            sum[6] += pu * pv * pw;
        }

        return [.. sum.Select(x => Math.Round(x / corners.Count, 9))];
    }

    private static double[] Minus(double[] a, double[] b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];

    private static double Dot(double[] a, double[] b) => a.Length == 3 && b.Length == 3 ? a[0] * b[0] + a[1] * b[1] + a[2] * b[2] : 1;

    /// <summary>
    /// The document's face on the bed set from a face picked on a node's result: found on the printed part (the graph's
    /// result) as the same face, a rule found for it there that selects it alone, and what it selects remembered. Refused,
    /// saying why, for a face that isn't flat, or isn't on the printed part (a later step makes it another face, or none).
    /// </summary>
    public static AppState PutOnBed(AppState s, ModelShape pickedOn, int faceIndex)
    {
        var all = pickedOn.Faces();
        if (faceIndex < 0 || faceIndex >= all.Count)
        {
            return s with { Refusal = "That face isn't on the part any more: pick it again." };
        }

        Face picked = all[faceIndex];
        if (!picked.TryGetPlane(out _))
        {
            return s with { Refusal = "Only a flat face can lie on the bed: pick a flat one." };
        }

        if (Printed(s) is not var (node, printed))
        {
            return s with
            {
                Refusal = ModelTaken.For(s, ShapeFormat.ThreeMf)?.Id is { } end && Exports.Assembled(s, end) is not null
                    ? $"{Telling.Name(s.Graph, end)} is an assembly, whose parts are printed apart, so it has no one way up. Select a part's shape, then put this face on the bed."
                    : "The model's result isn't a solid, so there's nothing to put on the bed.",
            };
        }

        var index = printed.Faces().Select((f, i) => (f, i)).Where(x => x.f.IsSame(picked)).Select(x => x.i).DefaultIfEmpty(-1).First();
        if (index < 0)
        {
            return s with
            {
                Refusal = "That face isn't on the finished part: a later step changes it or moves it. Pick the face on the model's last step (select nothing, or the last node) and put that on the bed.",
            };
        }

        // A rule of the part's own geometry that selects this face alone: no step naming another node, nor numbers.
        foreach (var steps in SelectorSearch.Suggest(printed, Selects.Faces, [index], count: 12))
        {
            if (steps.Numbers is not null || steps.Steps.Any(st => st.Arguments.Any(a => a.Value is not Literal)))
            {
                continue;
            }

            try
            {
                if (SelectorSearch.Selected(printed, Selects.Faces, steps) is not [var only] || only != index)
                {
                    continue;
                }

                var faces = steps.Faces(printed);
                var face = new Selector(Selects.Faces, new NodeReference(node), steps, Expectation.Of(faces, printed));
                return Commands.SetPrint(s, s.Graph.Settings.Print with { Face = face, Seen = See(printed, faces[0]) });
            }
            catch (SelectorException)
            {
                // Not a rule this part can take: the next.
            }
        }

        return s with { Refusal = "No rule could be found that picks out that face alone on the part, so it can't be kept for the bed: try another flat face." };
    }

    /// <summary>The face on the bed remembered anew as what its rule finds now (the selectors' remedy, Remember this
    /// selection): an edit, undone as any is. Nothing where there is no face or its rule finds nothing.</summary>
    public static AppState Remember(AppState s)
    {
        if (s.Graph.Settings.Print.Face is not { Steps: { } steps } face || Printed(s) is not var (printedNode, printed))
        {
            return s;
        }

        try
        {
            var faces = steps.Faces(printed);
            return faces.Count == 1 ? Commands.SetPrint(s, s.Graph.Settings.Print with { Face = new Selector(Selects.Faces, new NodeReference(printedNode), steps, Expectation.Of(faces, printed)), Seen = See(printed, faces[0]) })
                : s with { Refusal = "The face chosen for the bed isn't one face on the part now: put another on the bed." };
        }
        catch (SelectorException)
        {
            return s with { Refusal = "The face chosen for the bed can't be found on the part now: put another on the bed." };
        }
    }
}
