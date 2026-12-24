using Kerf.Geometry;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// One handle of the selected node, as the view draws it (the roadmap's phase 3: "handles and placement, on one pattern
/// for every tool"): where it is (<see cref="Grip"/>, declared on the parameter), what it shows now, and what letting go
/// of it writes, as typing would. Worked out from the state by <see cref="Handles.For"/>; never saved, never undone.
/// </summary>
public sealed record Handle
{
    /// <summary>The node selected, whose parameter it is (or, for <see cref="Adds"/>, whose shape it moves).</summary>
    public required NodeId Node { get; init; }

    /// <summary>The parameter it changes (a Move's By, for the arrows that add one).</summary>
    public required Parameter Parameter { get; init; }

    public required Grip Grip { get; init; }

    /// <summary>The value now: millimetres or degrees.</summary>
    public required double Value { get; init; }

    /// <summary>A square's (<see cref="GripKind.Plane"/>): the value now of the second part it writes, in millimetres;
    /// null for every other handle, which writes one figure.</summary>
    public double? Second { get; init; }

    /// <summary>A square's: the unit its second figure is written and snapped in (each part of a vector keeps its own).</summary>
    public NumberUnit? SecondUnit { get; init; }

    /// <summary>Whether it writes two figures at once (a square of the triad).</summary>
    public bool Twofold => Grip.Kind == GripKind.Plane;

    /// <summary>What it is called, in the inspector's words: "Distance", "By along X".</summary>
    public required string Name { get; init; }

    /// <summary>The node letting go writes: the node itself, or a plain Number its parameter takes (that number is what
    /// changes, and every other node that takes it follows, as typing a new value into the Number would do).</summary>
    public required NodeId Writes { get; init; }

    /// <summary>The parameter of <see cref="Writes"/> that is written.</summary>
    public required string WritesParameter { get; init; }

    /// <summary>The unit it is written and snapped in: the one its number is written in, else the document's.</summary>
    public required NumberUnit Unit { get; init; }

    /// <summary>Where it adds a node rather than editing one: the operation (a Move, for a solid that has none; a Rotate,
    /// for the triad's rings), put after <see cref="Node"/> in the same undo step as its value.</summary>
    public string? Adds { get; init; }

    /// <summary>What else the node it adds is given, besides its value: a Rotate's axis through the part's middle.</summary>
    public IReadOnlyList<(string Parameter, Argument Value)> AddsWith { get; init; } = [];

    /// <summary>A triad's ring's: the point it turns the part about (the middle of its box, as written), to be said.</summary>
    public Point3D? Pivot { get; init; }

    /// <summary>Why it can't be dragged, in words for the maker (its parameter is worked out from others); null where it
    /// can. Such a handle is not drawn: the view says what drives it instead.</summary>
    public string? Unavailable { get; init; }

    /// <summary>Its name among the node's handles, which the view hears back from a drag.</summary>
    public string Id => $"{Node.Value}/{(Adds is { } adds ? adds + ":" : "")}{Parameter.Name}{(Grip.Part is { } part ? "." + part + Grip.Second : "")}{(Adds is not null && Angle ? " " + Grip.Called : "")}";

    /// <summary>Whether it measures an angle.</summary>
    public bool Angle => Grip.Kind == GripKind.Turn;

    /// <summary>The value as the maker reads it, in its unit: "12.5 mm", "30°".</summary>
    public string Shown(double value) => Unit.Show(Handles.Exact(Unit.FromValue(value)));

    /// <summary>A square's two values as the maker reads them, each in its unit: "10 mm, 5 mm".</summary>
    public string Shown(double first, double second) => $"{Shown(first)}, {(SecondUnit ?? Unit).Show(Handles.Exact((SecondUnit ?? Unit).FromValue(second)))}";

    /// <summary>Its value now as the maker reads it: one figure, or a square's two.</summary>
    public string ShownNow => Second is { } second ? Shown(Value, second) : Shown(Value);

    /// <summary>What a drag of it does to the part, in words: "moving it along X", "turning it about Z".</summary>
    public string Doing => $"{(Angle ? "turning" : "moving")} it {Grip.Called}";

    /// <summary>What a drag of it will do, said before it is begun (C15: which node a drag edits, and when it adds one).</summary>
    public string Does(Graph graph) => Adds is { } op
        ? $"Drag to add a {Registry.Default.Find(op)?.DisplayName ?? op} after {Handles.Called(graph, Node)}, {Doing}"
        : Writes != Node
            ? $"Drag to change {Handles.Called(graph, Writes)}, which {Handles.Called(graph, Node)}'s {Parameter.DisplayName} takes"
            : $"Drag to change {Handles.Called(graph, Node)}'s {Name}";
}

/// <summary>
/// The handles of the selected node (<see cref="Handle"/>), the snap of a drag, and what letting go writes. Pure: the
/// view asks, draws and drags, and only letting go (or a typed value) is an edit, one undo step through the commands
/// typing uses (<see cref="Commands.SetArgument"/>), so the store is never held or asked to wait while a handle is held.
/// </summary>
public static class Handles
{
    /// <summary>The pixels a snap step is at least, on screen at the handle: so the value moves in round figures, never
    /// finer than the pointer can place.</summary>
    public const double StepPixels = 6;

    /// <summary>A node as a handle's words name it: by its name, else as the graph's rows call it.</summary>
    public static string Called(Graph graph, NodeId id) => graph.Find(id)?.Node.Name ?? Tree.Label(graph, id);

    /// <summary>
    /// The selected node's handles: one or more for each parameter that declares them (<see cref="Parameter.Grips"/>) and
    /// is used as the node is set, while its result is worked out and current; and, asked for, the triad (<see cref="Triad"/>).
    /// None in sketch mode, while choosing, while a function's body is edited, or for a node that is off or failed to find
    /// its inputs: a handle is drawn only where it is the truth about the node shown. A Move's squares (two figures of its
    /// By at once) are the triad's, drawn only with it: they sit over the part's middle, where its faces are clicked.
    /// </summary>
    /// <param name="s">The state.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="moving">Whether the maker asked for the triad on a solid ("Move in the view"): only then its arrows,
    /// squares and rings are drawn, as handles always there at a part's middle would take the clicks meant for its faces.</param>
    /// <param name="asked">The parameter whose handle, shown only when asked for (<see cref="Grip.Asked"/>: a Hole's
    /// Depth), was asked for; <see cref="EveryAsked"/> for every such handle (what the palette offers to ask for); null for
    /// none.</param>
    public static IReadOnlyList<Handle> For(AppState s, Registry? registry = null, bool moving = false, string? asked = null)
    {
        registry ??= Registry.Default;
        if (s.Sketching is not null || s.Choosing is not null || s.Editing is not null || s.Stale || s.Inspecting is not null ||
            s.Selection.Several || s.SelectedNode is not { } node || s.ResultOf(node.Id) is not { } result || result is OffValue ||
            registry.Find(node.Operation) is not { } op || s.Graph.Find(node.Id) is not { } place || place.Owners is [.., (var owner, _)] && owner.Operation == Flow.Sketch)
        {
            return [];
        }

        var handles = new List<Handle>();
        Value? Input(string name) => name == GripsOf.JointSize ? JointSize(s, node) : name == GripsOf.JointSide ? new NumberValue(JointSide(s, node), Dimension.Angle) : InputOf(s, registry, node, op, name);
        var inputs = new GripInputs(Input);
        foreach (var p in op.Parameters)
        {
            if (p.Grips is not { } grips || !op.Uses(p, node.Arguments))
            {
                continue;
            }

            foreach (var grip in grips(inputs))
            {
                if (grip.Asked && asked != EveryAsked && asked != p.Name)
                {
                    continue; // inside the part wherever it is seen: only when asked for
                }

                if (HandleOf(s, registry, node, p, grip, Input(p.Name)) is { } handle)
                {
                    handles.Add(handle);
                }
            }
        }

        // One Number written in two parts of a vector ((step, step, 0 mm)) moves both when either is dragged: the first part's
        // arrow writes it, and each later one says so rather than seem to move one part alone (the review).
        for (var i = 0; i < handles.Count; i++)
        {
            if (handles[i] is { Unavailable: null } h && h.Writes != h.Node &&
                handles.Take(i).FirstOrDefault(e => e.Unavailable is null && e.Writes == h.Writes && e.Parameter == h.Parameter && !e.Twofold) is { } first)
            {
                handles[i] = h with
                {
                    Unavailable = $"{Called(s.Graph, node.Id)}'s {h.Name} is {Called(s.Graph, h.Writes)}, as its {first.Name} is: drag the {first.Name} arrow, which " +
                                  $"changes {Called(s.Graph, h.Writes)}, and both move.",
                };
            }
        }

        if (!moving || result is not (PartValue or MeshValue or SurfaceValue))
        {
            return [.. handles.Where(h => !h.Twofold)];
        }

        return Triad(s, registry, node, op, result, handles);
    }

    /// <summary>What <see cref="For"/> is asked with for every handle shown only when asked for.</summary>
    public const string EveryAsked = "*";

    /// <summary>The figures a handle writes and shows: as many as the app shows a number with
    /// (<see cref="NumberValue.Format"/>), so what is written is what the label said, never a float's tail.</summary>
    public const int ShownDecimals = 4;

    /// <summary>The operation the triad's arrows and squares add, or edit where it is the node selected.</summary>
    public const string MoveOperation = "op.move";

    /// <summary>The operation the triad's rings add, or edit where it is the node selected.</summary>
    public const string RotateOperation = "op.rotate";

    /// <summary>
    /// The triad on a solid, a mesh or a surface, asked for (C15's handles; the roadmap's phase 3): three arrows along X, Y and Z and
    /// three squares between them in XY, YZ and ZX, which move it; three rings about X, Y and Z through the middle of its
    /// box, which turn it. One rule, Move in the view's: a Move's own arrows and squares edit its By, and on anything else
    /// they add a Move after it; a Rotate's own ring edits its Angle, and on anything that is no Rotate the rings add a
    /// Rotate after it; so a drag straight after an add, on the node added and selected, edits it and never stacks a
    /// second. The node's other handles (a Box's sizes) are put away while the triad is up, as they would stand on its
    /// arrows. The world's axes always: a part turned keeps them (its own axes would write figures no one typed).
    /// </summary>
    private static List<Handle> Triad(AppState s, Registry registry, Node node, Operation op, Value result, List<Handle> own)
    {
        var triad = new List<Handle>();
        var unit = s.Graph.Settings.Length;
        if (op.Id == MoveOperation)
        {
            triad.AddRange(own);
        }
        else if (registry.Find(MoveOperation) is { } move && move.Parameter("by") is { } by && move.Parameter("shape") is { } shape && shape.Accepts(result.Kind))
        {
            foreach (var grip in GripsOf.MoveBy(new GripInputs(name => name == "shape" ? result : name == "by" ? new VectorValue(0, 0, 0) : null)))
            {
                var plane = grip.Kind == GripKind.Plane;
                triad.Add(new Handle
                {
                    Node = node.Id, Parameter = by, Grip = grip, Value = 0, Second = plane ? 0 : null, Name = $"Move {grip.Called}",
                    Writes = node.Id, WritesParameter = "by", Unit = unit, SecondUnit = plane ? unit : null, Adds = move.Id,
                });
            }
        }

        if (op.Id == RotateOperation)
        {
            triad.AddRange(own.Where(h => h.Angle));
        }
        else if (registry.Find(RotateOperation) is { } rotate && rotate.Parameter("angle") is { } angle && rotate.Parameter("shape") is { } turned &&
                 turned.Accepts(result.Kind) && Pivot(s, result) is { } pivot)
        {
            foreach (var key in new[] { "X", "Y", "Z" })
            {
                var (axis, written) = AxisThrough(registry, key, pivot, unit);
                foreach (var grip in GripsOf.TurnAbout(new GripInputs(name => name == "axis" ? new AxisValue(axis) : name == "shape" ? result : null), "shape"))
                {
                    triad.Add(new Handle
                    {
                        Node = node.Id, Parameter = angle, Grip = grip with { Called = $"about {key}" }, Value = 0, Name = $"Turn about {key}", Writes = node.Id,
                        WritesParameter = "angle", Unit = NumberUnit.Degree, Adds = rotate.Id, AddsWith = [("axis", written)], Pivot = pivot,
                    });
                }
            }
        }

        return triad;
    }

    /// <summary>
    /// Where the triad's rings turn a part about: the middle of its box, as figures in the document's unit rounded to what
    /// is shown, so the point the Rotate added is written with is exactly the one its ring was drawn about.
    /// </summary>
    public static Point3D? Pivot(AppState s, Value result)
    {
        if (GripsOf.CentreOf(result) is not { } centre)
        {
            return null;
        }

        var unit = s.Graph.Settings.Length;
        double Round(double mm) => unit.ToValue(Exact(unit.FromValue(mm)));
        return new Point3D(Round(centre.X), Round(centre.Y), Round(centre.Z));
    }

    // A standard axis moved to pass through a point, and how it is written: the axis itself where the point is on it (a
    // box standing on the origin turns about Z as it is), else axis.through it, the point in the document's unit.
    private static (global::Kerf.Geometry.Axis3D Axis, Argument Written) AxisThrough(Registry registry, string key, Point3D at, NumberUnit unit)
    {
        var standard = AxisValue.Named(key)!;
        var axis = standard.Axis.WithOrigin(at);
        var off = key switch
        {
            "X" => Math.Abs(at.Y) + Math.Abs(at.Z),
            "Y" => Math.Abs(at.X) + Math.Abs(at.Z),
            _ => Math.Abs(at.X) + Math.Abs(at.Y),
        };
        if (off == 0)
        {
            return (axis, new Literal(standard));
        }

        var point = Literals.Vector(Exact(unit.FromValue(at.X)), Exact(unit.FromValue(at.Y)), Exact(unit.FromValue(at.Z)), unit);
        var version = registry.Find(PlaneArguments.AxisThrough)?.Version ?? 1;
        return (axis, new Call(PlaneArguments.AxisThrough, version, Node.Args(("axis", new Literal(standard)), ("point", point))));
    }

    // A handle for one grip: what it shows and what it writes, or why it can't be dragged.
    private static Handle? HandleOf(AppState s, Registry registry, Node node, Parameter p, Grip grip, Value? now)
    {
        var argument = node.Arguments.GetValueOrDefault(p.Name) ?? p.DefaultArgument;
        var name = grip.Called is { } called ? $"{p.DisplayName} {called}" : p.DisplayName;
        static double? PartOf(Value? now, string? part) => (now, part) switch
        {
            (NumberValue n, null) => n.Number,
            (VectorValue v, "x") => v.X,
            (VectorValue v, "y") => v.Y,
            (VectorValue v, "z") => v.Z,
            _ => null,
        };
        var value = PartOf(now, grip.Part) ?? (argument is null ? grip.Stands : null);
        var second = grip.Kind == GripKind.Plane ? PartOf(now, grip.Second) : null;
        if (value is not { } shown || grip.Kind == GripKind.Plane && second is null)
        {
            return null; // not known yet, or not a number: nothing to draw
        }

        var dimension = grip.Kind == GripKind.Turn ? Dimension.Angle : Dimension.Length;
        var natural = dimension == Dimension.Angle ? NumberUnit.Degree : s.Graph.Settings.Length;
        var handle = new Handle
        {
            Node = node.Id, Parameter = p, Grip = grip, Value = shown, Second = second, Name = name, Writes = node.Id, WritesParameter = p.Name, Unit = natural,
        };

        // What is written: the number in the node, a part of a vector written in, or a plain Number the parameter takes.
        Argument? WrittenAt(string? part) =>
            part is not null ? (argument as Call) is { Operation: Literals.VectorOperation } vector ? vector.Arguments.GetValueOrDefault(part) : null : argument;
        var written = WrittenAt(grip.Part);
        // A square writes two parts, each in its own unit: both must be figures written in, or it can't be dragged.
        if (grip.Kind == GripKind.Plane)
        {
            var other = WrittenAt(grip.Second) as Literal;
            written = other is { Value: NumberValue } ? written : null;
            handle = handle with { SecondUnit = other?.Written.Unit ?? natural };
        }

        switch (written)
        {
            // Left out, and standing where it is shown all the same: a drag writes it in.
            case null when grip.Stands is not null:
                return handle;
            case Literal { Value: NumberValue } literal:
                return handle with { Unit = literal.Written.Unit ?? natural };
            // A plain Number the parameter, or one part of a vector, takes (a Move by (1 mm, step, 0 mm)): that number is what
            // changes. A square writes two parts into the node itself, so a Number in either has no square.
            case NodeReference r when grip.Kind != GripKind.Plane && (Tree.Meant(s.Graph, node.Id, r.Node) ?? r.Node) is var target &&
                                      s.Graph.Find(target)?.Node is { Operation: "value.number" } number &&
                                      number.Arguments.GetValueOrDefault("value") is Literal { Value: NumberValue } plain:
                return handle with { Writes = target, WritesParameter = "value", Unit = plain.Written.Unit ?? natural };
            default:
                // The part that isn't a figure, where a part is dragged: "step × 2", not the whole vector.
                var driving = grip.Part is not null && WrittenAt(grip.Part) is { } part && part is not Literal { Value: NumberValue } ? part
                    : grip.Kind == GripKind.Plane && WrittenAt(grip.Second) is { } other and not Literal { Value: NumberValue } ? other
                    : argument;
                var source = driving is null ? "its default" : Expressions.Write(s.Graph, node.Id, driving);
                return handle with
                {
                    Unavailable = $"{Called(s.Graph, node.Id)}'s {name} is worked out ({source}), so it has no handle: change it in the inspector, or what it is worked out from.",
                };
        }
    }

    // How big a joint's handles are drawn (GripsOf.JointSize): null where either part isn't placed.
    internal static NumberValue? JointSize(AppState s, Node joint)
    {
        var least = double.PositiveInfinity;
        foreach (var input in new[] { "move", "against" })
        {
            if (joint.Arguments.GetValueOrDefault(input) is not NodeReference { Node: var frame } || s.ResultOf(frame) is not JointFrameValue { Part: { } part } ||
                s.ResultOf(part) is not PlacedValue { Shape: var shape })
            {
                return null;
            }

            least = Math.Min(least, GripsOf.SizeOf(shape));
        }

        return new NumberValue(Math.Max(least / 2, 1), Dimension.Length);
    }

    // Which way round its axis a joint's part lies (GripsOf.JointSide). Worked out in the part's own shape, so it is the same wherever the
    // joint has turned it, and nought never moves as the handle is dragged. A quarter turn at a time, so the marks lie along the frame's X or
    // Y, as the part's own edges mostly do, and not at a slant to them.
    internal static double JointSide(AppState s, Node joint)
    {
        if (joint.Arguments.GetValueOrDefault("move") is not NodeReference { Node: var move } || s.ResultOf(move) is not JointFrameValue { Part: { } part } on ||
            joint.Arguments.GetValueOrDefault("against") is not NodeReference { Node: var against } || s.ResultOf(against) is not JointFrameValue other ||
            s.ResultOf(part) is not PlacedValue { Shape: var shape } || GripsOf.CentreOf(shape) is not { } middle)
        {
            return 0;
        }

        static Vector3D V(Direction3D d) => new(d.X, d.Y, d.Z);
        var (x, z) = (V(on.OnPart.XDirection), V(on.OnPart.ZDirection));
        // Anticlockwise is seen from the tip of the frame it is held to, which two that face each other see from opposite ends.
        var y = V(on.Shown.ZDirection).Dot(V(other.Shown.ZDirection)) < 0 ? x.Cross(z) : z.Cross(x);
        var out_ = middle - on.OnPart.Origin;
        var (a, b) = (out_.Dot(x), out_.Dot(y));
        if (Math.Max(Math.Abs(a), Math.Abs(b)) <= 1e-3 * GripsOf.SizeOf(shape))
        {
            return 0; // round its own axis, as a knob is: its X says as much as any way
        }

        // X where the two are as near as makes no difference, so a rounding never chooses.
        return Math.Abs(b) > Math.Abs(a) * (1 + 1e-6) ? b > 0 ? 90 : -90 : a > 0 ? 0 : 180;
    }

    /// <summary>One of a node's inputs as the evaluator gave it, for its handles: a value written in, a reference's result,
    /// a selector's selection, an axis or a plane written in, one of its sketch's own axes; null where it isn't known.</summary>
    private static Value? InputOf(AppState s, Registry registry, Node node, Operation op, string name)
    {
        var p = op.Parameter(name);
        var argument = node.Arguments.GetValueOrDefault(name) ?? p?.DefaultArgument;
        return argument switch
        {
            null => null,
            Literal l => l.Value,
            NodeReference r => s.ResultOf(Tree.Meant(s.Graph, node.Id, r.Node) ?? r.Node),
            Selector selector => Selectors.Selection(s, node.Id, selector),
            SketchFrame { IsAxis: true } frame when p?.SketchAxesOf is { } of && InputOf(s, registry, node, op, of) is SketchValue { Frame: { } plane } =>
                new AxisValue(Planes.OwnAxis(plane, frame.Part)),
            _ when p?.Kind == ValueKind.Axis && Guides.AxisOf(s, node.Id, argument) is { } axis => new AxisValue(axis),
            _ when p?.Kind == ValueKind.Plane && Guides.PlaneOf(s, node.Id, argument) is { } plane => new PlaneValue(plane),
            // A vector with a reference or an expression in a part (a Move by (1 mm, step, 0 mm)): each part worked out as
            // the evaluator gives it, so its figures have handles, and the rest say why they haven't.
            Call { Operation: Literals.VectorOperation } v when Literals.Value(v, registry) is null =>
                Part(s, node, v, "x") is { } x && Part(s, node, v, "y") is { } y && Part(s, node, v, "z") is { } z ? new VectorValue(x, y, z) : null,
            Call c => Literals.Value(c, registry) ?? Expressions.Value(s, c),
            _ => Expressions.Value(s, argument),
        };
    }

    // One part of a vector written with references, as a number: a figure, a Number's value, an expression worked out.
    private static double? Part(AppState s, Node node, Call vector, string part) =>
        vector.Arguments.GetValueOrDefault(part) switch
        {
            null => 0,
            NodeReference r => s.ResultOf(Tree.Meant(s.Graph, node.Id, r.Node) ?? r.Node) is NumberValue n ? n.Number : null,
            var a => Expressions.Value(s, a) is NumberValue n ? n.Number : null,
        };

    /// <summary>
    /// The snap step at a handle, in its unit: the smallest of 1 or 5 times a power of ten (0.1, 0.5, 1, 5, 10 …) of the
    /// handle's unit for a length, or of 0.1°, 0.5°, 1°, 5°, 15°, 45° and 90° for an angle, that is at least
    /// <see cref="StepPixels"/> on screen, where one pixel there is <paramref name="perPixel"/> (millimetres, or for a turn
    /// degrees, which the view works out from the ring's size on screen).
    /// </summary>
    public static decimal Step(Handle handle, double perPixel)
    {
        var least = StepPixels * Math.Max(perPixel, 1e-9) / (handle.Angle ? 1 : handle.Unit.Size);
        if (handle.Angle)
        {
            foreach (var step in new[] { 0.1m, 0.5m, 1m, 5m, 15m, 45m, 90m })
            {
                if ((double)step >= least)
                {
                    return step;
                }
            }

            return 90m;
        }

        var power = 0.0001m;
        while (power < 1_000_000m)
        {
            if ((double)power >= least)
            {
                return power;
            }

            if ((double)(power * 5) >= least)
            {
                return power * 5;
            }

            power *= 10;
        }

        return power;
    }

    /// <summary>A value (millimetres or degrees) put to the nearest whole step, in the handle's unit, as a figure in that
    /// unit: exactly the decimal shown, never a float beside it (2.5, not 2.4999999999999996).</summary>
    public static decimal Snapped(Handle handle, double value, decimal step)
    {
        var typed = (decimal)handle.Unit.FromValue(value);
        return Math.Round(typed / step, MidpointRounding.AwayFromZero) * step;
    }

    /// <summary>
    /// The named position a drag at <paramref name="value"/> snaps to (<see cref="Grip.Snaps"/>: a placement's "centred",
    /// "edges in line"), where it is within half a snap step of one, the nearest; null where none is near. A named position
    /// wins over the round figures, so a centre that is no round figure is still found; it is written to what the box
    /// shows (<see cref="Unsnapped"/>), so what is written is what the label says.
    /// </summary>
    public static GripSnap? Named(Handle handle, double value, decimal step)
    {
        var reach = handle.Unit.ToValue((double)step) / 2;
        return handle.Grip.Snaps.Where(n => Math.Abs(n.Value - value) <= reach).OrderBy(n => Math.Abs(n.Value - value)).FirstOrDefault();
    }

    /// <summary>
    /// What the inspector says beside a value whose handle has named positions (a placement's slides): which it is at now,
    /// if any, that it is a figure and stays as typed if the faces change size (a snap writes a figure, never a rule), and
    /// where each named position is now, so a maker sees when a figure no longer lines up. Null for a handle with none.
    /// </summary>
    public static string? Positions(Handle handle, double value)
    {
        if (handle.Grip.Snaps.Count == 0)
        {
            return null;
        }

        var at = handle.Grip.Snaps.FirstOrDefault(n => Math.Abs(n.Value - value) < 1e-6);
        var now = string.Join("; ", handle.Grip.Snaps.GroupBy(n => n.Name).Select(g => $"{g.Key} at {string.Join(" or ", g.Select(n => handle.Shown(n.Value)))}"));
        return (at is null ? "At no named position" : $"At {at.Name}") +
               $": a figure, which stays as it is if the faces change size. Now {now}.";
    }

    /// <summary>
    /// The figure a drag at <paramref name="value"/> writes, and the named position it is at, if any: Alt held
    /// (<paramref name="exact"/>), where the pointer is, to the figures the app shows (<see cref="Unsnapped"/>); within
    /// half a step of a named position (<see cref="Named"/>), that position's own figure, written exactly, so it is still
    /// that position when read back (a slide centred at a third of a length isn't 3.3333); else the nearest round figure.
    /// </summary>
    public static (decimal Typed, GripSnap? Named) Dragged(Handle handle, double value, decimal step, bool exact)
    {
        if (Past(handle, value) is { } limit)
        {
            return ((decimal)handle.Unit.FromValue(limit.Value), limit);
        }

        if (exact)
        {
            return (Unsnapped(handle, value), null);
        }

        return Named(handle, value, step) is { } named ? ((decimal)handle.Unit.FromValue(named.Value), named) : (Snapped(handle, value, step), null);
    }

    /// <summary>The limit a value has gone past, or reached (<see cref="Grip.Least"/>): where a drag or an arrow key stops, in words said there. Null within them.</summary>
    public static GripSnap? Past(Handle handle, double value) =>
        handle.Grip.Most is { } most && value >= most ? new GripSnap(most, "its most") : handle.Grip.Least is { } least && value <= least ? new GripSnap(least, "its least") : null;

    /// <summary>A value in the handle's unit, not snapped: rounded only to what is shown (a millionth of a unit), so what
    /// is written is what the box shows.</summary>
    public static decimal Unsnapped(Handle handle, double value) => Math.Round((decimal)handle.Unit.FromValue(value), ShownDecimals, MidpointRounding.AwayFromZero);

    /// <summary>A figure as shown: every figure it has, nothing more.</summary>
    public static double Exact(double x) => (double)Math.Round((decimal)x, ShownDecimals, MidpointRounding.AwayFromZero);

    /// <summary>A figure in the handle's unit as the number written: in that unit, as typing it would write it.</summary>
    public static Literal Written(Handle handle, decimal typed) => Literal.Number((double)typed, handle.Unit);

    /// <summary>The value, millimetres or degrees, of a figure in the handle's unit.</summary>
    public static double ValueOf(Handle handle, decimal typed) => handle.Unit.ToValue((double)typed);

    /// <summary>
    /// What letting go of the handle (or typing its value) does, as one edit and one undo step: the number written into
    /// its node, its vector's part, or the Number it takes; or, for the arrows of a solid with no Move, a Move added after
    /// it by that much along the axis, selected. A handle whose node has gone, or that can't be dragged, changes nothing.
    /// </summary>
    /// <param name="s">The state.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="handle">The handle let go of, or typed into.</param>
    /// <param name="value">Its figure, as written.</param>
    /// <param name="second">A square's second figure (<see cref="Handle.Second"/>), written in the same edit; null for
    /// every other handle, and for a square leaves its second part as it is.</param>
    public static AppState Commit(AppState s, Registry registry, Handle handle, Argument value, Argument? second = null)
    {
        if (handle.Unavailable is not null || s.Graph.Find(handle.Writes)?.Node is not { } node)
        {
            return s;
        }

        if (handle.Adds is { } adds)
        {
            Argument given = handle.Angle ? value
                : Part(Part(Literals.Vector(0, 0, 0, handle.Unit), handle.Grip.Part, value), handle.Grip.Second, second ?? Literal.Number(0, handle.SecondUnit ?? handle.Unit));
            return Commands.AddPlaced(s, registry, handle.Node, adds, [.. handle.AddsWith, (handle.WritesParameter, given)]);
        }

        var now = node.Arguments.GetValueOrDefault(handle.WritesParameter) ?? registry.Find(node.Operation)?.Parameter(handle.WritesParameter)?.DefaultArgument;
        Argument written = handle.Grip.Part is { } part && now is Call vector
            ? second is not null ? Part(Part(vector, part, value), handle.Grip.Second, second) : Part(vector, part, value)
            : value;
        return Commands.SetArgument(s, handle.Writes, handle.WritesParameter, written, registry);
    }

    // A vector written in with one of its parts replaced (none, where the part is none).
    private static Call Part(Call vector, string? part, Argument value) =>
        part is null ? vector : vector with { Arguments = vector.Arguments.SetItem(part, value) };

    /// <summary>The graph letting go there would make, worked out without making it: what a drag shows meanwhile.</summary>
    public static AppState Previewed(AppState s, Registry registry, Handle handle, decimal typed, decimal? second = null) =>
        Commit(s, registry, handle, Written(handle, typed), second is { } other ? WrittenSecond(handle, other) : null);

    /// <summary>A square's second figure, in its own unit, as the number written.</summary>
    public static Literal WrittenSecond(Handle handle, decimal typed) => Literal.Number((double)typed, handle.SecondUnit ?? handle.Unit);

    /// <summary>A square's second value (millimetres) as a figure in its unit, rounded to what is shown.</summary>
    public static decimal UnsnappedSecond(Handle handle, double value) =>
        Math.Round((decimal)(handle.SecondUnit ?? handle.Unit).FromValue(value), ShownDecimals, MidpointRounding.AwayFromZero);

    /// <summary>A square's second value put to the nearest whole step, in its own unit.</summary>
    public static decimal SnappedSecond(Handle handle, double value, decimal step) =>
        Math.Round((decimal)(handle.SecondUnit ?? handle.Unit).FromValue(value) / step, MidpointRounding.AwayFromZero) * step;

    /// <summary>The value, millimetres, of a square's second figure in its unit.</summary>
    public static double ValueOfSecond(Handle handle, decimal typed) => (handle.SecondUnit ?? handle.Unit).ToValue((double)typed);

    /// <summary>
    /// The value a drag puts the handle at, from how far along its line (or round its ring) the pointer is: the viewer
    /// gives millimetres along <see cref="Grip.Way"/> from <see cref="Grip.From"/>, or degrees from
    /// <see cref="Grip.Zero"/>, and the grip's ratio makes it the parameter's value.
    /// </summary>
    public static double ValueAt(Handle handle, double along) => handle.Angle ? along : along * handle.Grip.Per;

    /// <summary>How far along its line (or round its ring) the handle's tip is at a value: what the viewer is given.</summary>
    public static double AlongAt(Handle handle, double value) => handle.Angle ? value : value / handle.Grip.Per;

    /// <summary>
    /// Why the selected node can have no handle now, in words for the maker, as the palette's "Change … in the view" and
    /// "Move in the view" say it (C15: a command's one shape); null where it can. The same tests <see cref="For"/> makes.
    /// </summary>
    public static Words? Unavailable(AppState s)
    {
        if (s.Sketching is not null)
        {
            return "Finish the sketch first: handles are for a step of the model, and in sketch mode its own lines are dragged.";
        }

        if (s.Choosing is not null)
        {
            return "Finish choosing the edges or faces first (Enter keeps them, Esc leaves them).";
        }

        if (s.Editing is not null)
        {
            return "Handles aren't drawn while a function's body is edited: change its values in the inspector.";
        }

        if (s.Selection.Several)
        {
            return $"{s.Selection.Count} nodes are selected, and handles are one node's: select one.";
        }

        if (s.SelectedNode is not { } node)
        {
            return "Nothing is selected to change in the view: select a node first.";
        }

        return s.ResultOf(node.Id) is null || s.Stale ? $"{Called(s.Graph, node.Id)} is still being worked out: try again when it is."
            : s.ResultOf(node.Id) is OffValue ? $"{Called(s.Graph, node.Id)} is suppressed: switch it back on ({KeyText.Key("node.suppress-toggle")}) to change it in the view."
            : null;
    }

    /// <summary>The view's words for the handles, for assistive technology and the status line: what can be changed here,
    /// and what can't, with why.</summary>
    public static string? Words(AppState s, IReadOnlyList<Handle> handles)
    {
        if (handles.Count == 0)
        {
            return null;
        }

        var can = handles.Where(h => h.Unavailable is null).ToList();
        var words = new List<string>();
        if (can.Count > 0)
        {
            var moving = can.Where(h => h.Adds == MoveOperation).ToList();
            var turning = can.Where(h => h.Adds == RotateOperation).ToList();
            var own = can.Where(h => h.Adds is null).Select(h => $"{h.Name} ({h.ShownNow})").Distinct().ToList();
            if (own.Count > 0)
            {
                words.Add($"Handles in the view change {string.Join(", ", own)}: drag one, or use the palette's \"Change … in the view\" to type it");
            }

            if (moving.Count > 0)
            {
                words.Add($"Arrows and squares in the view move {Called(s.Graph, moving[0].Node)} along X, Y or Z or in XY, YZ or ZX, adding a Move after it");
            }

            if (turning.Count > 0)
            {
                words.Add($"Rings in the view turn {Called(s.Graph, turning[0].Node)} about X, Y or Z through the middle of its box, adding a Rotate after it");
            }
        }

        words.AddRange(handles.Where(h => h.Unavailable is not null).Select(h => h.Unavailable!.TrimEnd('.')));
        return string.Join(". ", words) + ".";
    }
}
