using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// Plane and axis arguments in the app (D10 of docs/format-4.md): taken apart into what they start from and how far
/// along the normal they are moved, put together again, and said in words, for the inspector's editors, the graph's
/// text and the assistants' tools. A plane moved along its normal is an inline <c>plane.offset</c>; anything else is a
/// standard plane, a node, or a face's selector, as written.
/// </summary>
public static class PlaneArguments
{
    /// <summary>The operation that moves a plane along its normal.</summary>
    public const string Offset = "plane.offset";

    /// <summary>The input through which an operation leads back to a solid: its plane from a face, where it has one: a Sketch's, a Text's
    /// and a Place's plane, an offset plane's plane, a plane of a face's face; and the solid a Section cuts through or a
    /// Project draws. What a target is filled from follows it back
    /// to the solid (C22).</summary>
    public static string? Through(string operation) => operation switch
    {
        Flow.Sketch or "sketch.text" or "sketch.place" or "sketch.superellipse" or Offset => "plane",
        "plane.of-face" => "face",
        // A sketch of a solid, made to go on with that solid: an outline cut into it, a boss on its section.
        "sketch.section" or "sketch.project" => "shape",
        // A new shape made of a sketch is on what that sketch is on.
        "sketch.round-corners" or "sketch.chamfer-corners" or "sketch.hull" or "sketch.line-to-shape" => "sketch",
        "sketch.full-round" => "edge",
        "op.offset" => "shape",
        _ => null,
    };

    /// <summary>The same for a node or a call as it is written: a Project leads back by whichever of its solid, its faces
    /// or its edges it is told to draw, and a Text along a path by that path, never by the plane it has no use for then.</summary>
    public static string? Through(string operation, IReadOnlyDictionary<string, Argument> arguments) => (operation, Chosen(arguments, "of"), Chosen(arguments, "lies")) switch
    {
        ("sketch.project", { } of, _) => of,
        ("sketch.text", _, "path") => "path",
        _ => Through(operation),
    };

    private static string? Chosen(IReadOnlyDictionary<string, Argument> arguments, string choice) =>
        arguments.GetValueOrDefault(choice) is Literal { Value: ChoiceValue { Choice: var chosen } } ? chosen : null;

    /// <summary>A plane argument as what it starts from and the distance it is moved along its normal (null for none).</summary>
    public static (Argument? Base, Argument? Distance) Split(Argument? argument) =>
        argument is Call { Operation: Offset } c && c.Arguments.TryGetValue("plane", out var start)
            ? (start, c.Arguments.GetValueOrDefault("distance"))
            : (argument, null);

    /// <summary>A plane argument from what it starts from and a distance: the start itself where the distance is none or
    /// nought, so a plane moved by nothing stays as it was written.</summary>
    public static Argument Join(Argument start, Argument? distance) =>
        distance is null || distance is Literal { Value: NumberValue { Number: 0 } }
            ? start
            : new Call(Offset, 1, Node.Args(("plane", start), ("distance", distance)));

    /// <summary>The selector in an argument, written straight in, as a plane moved along its normal, or as the edge or the face an
    /// axis is taken from: where the inspector's steps and the picks change it.</summary>
    public static Selector? SelectorIn(Argument? argument) => AxisWays.Taken(argument) is (var from, _) ? from as Selector : Split(argument).Base as Selector;

    /// <summary>The argument with the selector in it replaced, keeping any distance it is moved by, and any way it points.</summary>
    public static Argument WithSelector(Argument? argument, Selector selector) =>
        AxisWays.Taken(argument) is (Selector, var points) ? AxisWays.Written(selector.Selects == Core.Selection.Selects.Edges, selector, points)
        : Split(argument) is (Selector, { } distance) ? Join(selector, distance) : selector;

    /// <summary>The operation that moves an axis, keeping its direction, to pass through a point.</summary>
    public const string AxisThrough = "axis.through";

    /// <summary>
    /// A plane or an axis as the assistants' text and the graph's row write it (D19): <c>XY</c>, <c>XY + 5 mm</c>,
    /// <c>Z</c>, <c>Z through (10 mm, 0 mm, 0 mm)</c>, a node's name, or a selector; null for an argument that isn't
    /// one of these. In the tools' text (<paramref name="nameBefore"/>) a selector is written as the tools read it,
    /// <c>faces(@plate: .GroupBy(Axis.Z).Last())</c>, so whatever the tools print of a plane or an axis they read back
    /// to the same argument; the graph's row says it in words.
    /// </summary>
    public static string? Text(Graph graph, Registry registry, NodeId? from, Argument argument, bool nameBefore)
    {
        switch (argument)
        {
            case Literal { Value: PlaneValue { Key: { } plane } }:
                return plane;
            case Literal { Value: AxisValue { Key: { } axis } }:
                return axis;
            // One of the sketch's own axes (D10): as the tools read it back, or in the inspector's words on the graph's row.
            case SketchFrame { IsAxis: true } own:
                return nameBefore ? own.Text : own.Words;
            case Selector selector when nameBefore:
                return Selectors.Written(graph, from, selector);
            // Taken from an edge or a face, and which way it points.
            case Call when AxisWays.Taken(argument) is (var taken, var points):
                return points is null ? Part(taken) : $"{Part(taken)} towards {(AxisWays.KeyOf(points) is { } way ? KeptWays.Named(way) : Part(points))}";
            case Call { Operation: AxisThrough } c when c.Arguments.TryGetValue("axis", out var axis) && c.Arguments.TryGetValue("point", out var point):
                return $"{Part(axis)} through {Expressions.Write(graph, from, point)}";
            case Call { Operation: Offset } c when Split(c) is ({ } start, { } distance):
            {
                var written = Expressions.Write(graph, from, distance);
                var (sign, size) = written.StartsWith('-') && distance is Literal ? ("-", written[1..].TrimStart()) : ("+", written);
                if (size.Contains(' ', StringComparison.Ordinal) && distance is not Literal)
                {
                    size = $"({size})"; // a sum is bracketed, so XY + (width / 2) can't be read otherwise
                }

                return $"{Part(start)} {sign} {size}";
            }

            default:
                return null;
        }

        string Part(Argument a) => Text(graph, registry, from, a, nameBefore) ?? NodeText.Argument(graph, registry, from, a, nameBefore: nameBefore);
    }

    /// <summary>
    /// A plane or an axis argument in a maker's words, for the inspector: "XY", "XY, 5 mm up", "XZ, 5 mm towards −Y",
    /// "the top face of plate, 2 mm out", "the axis of the cylinder face of bore", "along the straight edge of plate",
    /// or a node's name.
    /// </summary>
    /// <param name="derived">For an axis taken from an edge, a round face or a node, the axis as it is now, so the words
    /// say which way it points ("the axis of the cylinder face of bore, pointing up (+Z)"): a turn about it goes by that
    /// way, and the maker should see it. Null where it isn't known.</param>
    public static string Words(Graph graph, Registry registry, NodeId from, Argument? argument, Parameter parameter, global::Kerf.Geometry.Axis3D? derived = null)
    {
        var (start, distance) = Split(argument ?? parameter.DefaultArgument);
        if (start is null)
        {
            return "none yet";
        }

        var axis = parameter.Kind == ValueKind.Axis;
        // One of the sketch's own axes (D10): by its name, and the line it is now, so the maker sees where it went.
        if (start is SketchFrame { IsAxis: true } own)
        {
            return derived is { } now ? $"{own.Words}: {Planes.Describe(now, graph.Settings.Length)}" : own.Words;
        }

        start = AxisWays.Taken(start)?.From ?? start;
        var said = start switch
        {
            Literal { Value: PlaneValue { Key: { } key } } => key,
            Literal { Value: AxisValue { Key: { } key } } => key,
            // No rule yet (D7): one face or edge is still to be chosen, and it says so, never "the top face".
            Selector { Steps: null } c => $"no {(c.Selects == Core.Selection.Selects.Edges ? "edge" : "face")} chosen yet",
            // Several faces may be cut along (a Split's), so they are never said as one.
            Selector c when parameter.TakesFaces => NodeText.Selector(graph, registry, from, c, nameBefore: true),
            Selector c => One(NodeText.Selector(graph, registry, from, c, nameBefore: true)) is var face
                ? axis ? c.Selects == Core.Selection.Selects.Edges ? $"along {face}" : $"the axis of {face}" : face
                : "",
            _ => NodeText.Argument(graph, registry, from, start, parameter, nameBefore: true),
        };
        if (axis && derived is { } pointed && start is not Literal)
        {
            said += ", " + Planes.Pointing(pointed);
        }

        if (distance is null)
        {
            return said;
        }

        var value = Literals.Value(distance, registry) as NumberValue;
        var amount = value is null ? Expressions.Write(graph, from, distance) : graph.Settings.Show(value with { Number = Math.Abs(value.Number) });
        var forward = value is null || value.Number >= 0;
        var way = start switch
        {
            Literal { Value: PlaneValue { Key: "XY" } } => forward ? "up" : "down",
            Literal { Value: PlaneValue { Key: "XZ" } } => forward ? "towards −Y" : "towards +Y",
            Literal { Value: PlaneValue { Key: "YZ" } } => forward ? "towards +X" : "towards −X",
            Selector => forward ? "out" : "in",
            _ => forward ? "along its normal" : "against its normal",
        };
        return value is null ? $"{said}, moved {amount} along its normal" : $"{said}, {amount} {way}";
    }

    /// <summary>
    /// The axis an axis argument stands for now, where it is taken from geometry (an edge's or a round face's selector, a
    /// node, an axis moved through a point), for the words to say which way it points; null for a standard axis, or where
    /// it can't be worked out yet (the node's own error then says why).
    /// </summary>
    public static global::Kerf.Geometry.Axis3D? Derived(AppState s, NodeId node, Argument? argument)
    {
        Value? value = argument switch
        {
            // One of the sketch's own axes (D10): of the plane of the sketch the node is given, as it is now shown.
            SketchFrame { IsAxis: true } own when s.Graph.Find(node)?.Node is { } at &&
                                                  Registry.Default.Find(at.Operation)?.Parameters.FirstOrDefault(p => p.SketchAxesOf is not null)?.SketchAxesOf is { } sketch &&
                                                  at.Arguments.GetValueOrDefault(sketch) is NodeReference given &&
                                                  s.ResultOf(Tree.Meant(s.Graph, node, given.Node) ?? given.Node) is SketchValue { Frame: { } plane } =>
                new AxisValue(Planes.OwnAxis(plane, own.Part)),
            Call { Operation: AxisThrough } c when c.Arguments.TryGetValue("axis", out var inner) => Derived(s, node, inner) is { } a ? new AxisValue(a) : null,
            Call when AxisWays.Taken(argument) is (var from, var points) && Way(points) is { } way => AxisWays.Now(s, node, from) switch
            {
                EdgesValue e => Planes.AxisOfEdges(e.Edges, "Axis", way),
                FacesValue f => Planes.AxisOfFaces(f.Faces, "Axis", way),
                _ => null,
            },
            NodeReference r => s.ResultOf(Tree.Meant(s.Graph, node, r.Node) ?? r.Node),
            _ => null,
        };
        return (value as AxisValue)?.Axis; // an edge or a face with no way said is no axis yet

        string? Way(Argument? points) => AxisWays.KeyOf(points) ?? (points is NodeReference r && s.ResultOf(Tree.Meant(s.Graph, node, r.Node) ?? r.Node) is ChoiceValue { Choice: var chosen } ? chosen : null);
    }

    // A selector's words as one face or edge, since a plane or an axis is one: "top faces of plate" is "the top face of
    // plate", "faces › cylinder of bore" "the cylinder face of bore", and "faces › the last along X of plate" "the face
    // (the last along X) of plate".
    private static string One(string selector)
    {
        foreach (var (many, one) in new[] { ("faces", "face"), ("edges", "edge") })
        {
            var at = selector.IndexOf(many, StringComparison.Ordinal);
            if (at < 0)
            {
                continue;
            }

            var (before, after) = (selector[..at], selector[(at + many.Length)..]);
            if (!after.StartsWith(" › ", StringComparison.Ordinal))
            {
                return "the " + before + one + after;
            }

            var of = after.LastIndexOf(" of ", StringComparison.Ordinal);
            var (steps, shape) = of < 0 ? (after[3..], "") : (after[3..of], after[of..]);
            return steps.Split(" › ") is [var single] && !single.Contains(' ', StringComparison.Ordinal)
                ? $"the {before}{single} {one}{shape}"
                : $"the {before}{one} ({steps.Replace(" › ", ", ", StringComparison.Ordinal)}){shape}";
        }

        return selector;
    }
}
