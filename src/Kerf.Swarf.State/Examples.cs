using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>Example graphs, to open from the palette and to test and take screenshots with.</summary>
public static class Examples
{
    /// <summary>A bracket: a plate with rounded corners, a boss with a bore, a slot, and the boss's top edges rounded.</summary>
    public static Graph Bracket()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Node Node(string operation, params (string, Argument)[] arguments) => Core.Graphs.Node.Create(operation, 1, arguments);
        static Call Edges(string steps) => Selectors.Inline(Core.Selection.SelectorOf.Edges, Core.Selection.SelectorSteps.Parse(steps), Above.Instance);
        var up = Above.Instance;

        var plate = Node("part.box", ("length", Mm(80)), ("width", Mm(50)), ("height", Mm(8))).WithName("plate");
        var corners = Node("op.fillet", ("shape", up), ("edges", Edges(".ParallelTo(Axis.Z)")), ("radius", Mm(6)));
        var boss = Node("part.cylinder", ("radius", Mm(13)), ("height", Mm(14))).WithName("boss");
        var raised = Node("op.move", ("shape", up), ("offset", new Literal(new VectorValue(0, 0, 7))));
        var body = Node("op.union", ("shape", new NodeReference(corners.Id)), ("tool", new NodeReference(raised.Id)));
        var bore = Node("part.cylinder", ("radius", Mm(7)), ("height", Mm(60))).WithName("bore");
        var bored = Node("op.cut", ("shape", new NodeReference(body.Id)), ("tool", new NodeReference(bore.Id)));
        var rounded = Node("op.fillet", ("shape", up), ("edges", Edges(".GroupBy(Axis.Z).Last()")), ("radius", Mm(1.5)));
        var slot = Node("part.box", ("length", Mm(40)), ("width", Mm(6)), ("height", Mm(20))).WithName("slot");
        var placed = Node("op.move", ("shape", up), ("offset", new Literal(new VectorValue(0, -18, 0))));
        var bracket = Node("op.cut", ("shape", new NodeReference(rounded.Id)), ("tool", new NodeReference(placed.Id))).WithName("bracket");
        return Graph.Of(plate, corners, boss, raised, body, bore, bored, rounded, slot, placed, bracket);
    }

    /// <summary>
    /// Sketching (C20): a link's outline drawn segment by segment (lines, and a tangent arc round its end), closed, with
    /// a hole cut from the sketch, extruded; then a boss sketched on its top face and joined.
    /// </summary>
    public static Graph SketchedLink()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Point(double x, double y) => new(new VectorValue(x, y, 0));
        static Node Node(string operation, params (string, Argument)[] arguments) => Core.Graphs.Node.Create(operation, 1, arguments);
        var up = Above.Instance;

        var start = Node("outline.line", ("from", Point(0, -10)), ("to", Point(50, -10))).WithName("outline");
        var round = Node("outline.tangent-arc-to", ("outline", up), ("to", Point(50, 10)));
        var back = Node("outline.line-to", ("outline", up), ("to", Point(0, 10)));
        var profile = Node("outline.close", ("outline", up)).WithName("profile");
        var circle = Node("sketch.circle", ("radius", Mm(5)));
        var hole = Node("sketch.move", ("sketch", up), ("offset", new Literal(new VectorValue(50, 0, 0)))).WithName("hole"); // the arc's centre
        var cut = Node("sketch.cut", ("sketch", new NodeReference(profile.Id)), ("tool", up));
        var link = Node("op.extrude-sketch", ("sketch", up), ("distance", Mm(8))).WithName("link");
        var top = Core.Graphs.Node.Create("select.faces", Core.Operations.BuiltIn.SelectorVersion, ("shape", up), ("steps", new Literal(new TextValue(".GroupBy(Axis.Z).Last()"))), ("fingerprint", new Literal(new TextValue(""))));
        var boss = Node("sketch.rounded-rectangle", ("width", Mm(14)), ("height", Mm(10)), ("radius", Mm(3)));
        var onTop = Node("sketch.on-face", ("sketch", up), ("face", new NodeReference(top.Id)));
        // The boss, joined to the link in the same node.
        var raised = Node("op.extrude-sketch", ("sketch", up), ("distance", Mm(4)), ("result", new Literal(new ChoiceValue("Join"))),
                         ("target", new NodeReference(link.Id))).WithName("part");
        return Graph.Of(start, round, back, profile, circle, hole, cut, link, top, boss, onTop, raised);
    }

    /// <summary>
    /// A constrained sketch (C20): a link's outline as a slot, two lines and two tangent arcs, held by constraints, its
    /// length between centres a dimension node that refers to a number at the top; extruded.
    /// </summary>
    public static Graph ConstrainedLink()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Node Node(string operation, params (string, Argument)[] arguments) => Core.Graphs.Node.Create(operation, 1, arguments);

        var length = Node("value.number", ("value", Mm(50))).WithName("length");
        const string drawing = """
            line top (0, 8) (50, 8)
            arc right (50, 0) (50, -8) (50, 8)
            line bottom (50, -8) (0, -8)
            arc left (0, 0) (0, 8) (0, -8)
            coincident top.end right.end
            coincident right.start bottom.start
            coincident bottom.end left.end
            coincident left.start top.start
            tangent top right
            tangent bottom right
            tangent bottom left
            tangent top left
            horizontal top
            equal left right
            fix left.center
            distance left.center right.center = centres
            radius left = radius
            """;
        var outline = Node(Flow.ConstrainedSketch, ("drawing", new Literal(new TextValue(drawing)))).WithName("outline").WithBlocks(Block.Of("dimensions",
            Node("value.number", ("value", new NodeReference(length.Id))).WithName("centres"),
            Node("value.number", ("value", Mm(8))).WithName("radius")));
        var link = Node("op.extrude-sketch", ("sketch", Above.Instance), ("distance", Mm(4))).WithName("link");
        return Graph.Of(length, outline, link);
    }

    /// <summary>
    /// A parametric spacer (the guide's tutorial 4): the sizes a maker sets in an object named inputs, a value worked out
    /// from them in one named derived, and every node using them by name (@inputs.length), so changing one changes the part.
    /// </summary>
    public static Graph Spacer()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));
        static Node Node(string operation, params (string, Argument)[] arguments) => Core.Graphs.Node.Create(operation, 1, arguments);
        static Node Number(string name, Argument value) => Node("value.number", ("value", value)).WithName(name);
        static Argument Of(Node owner, string property) =>
            new PathReference(new NodeReference(owner.Id), Schematiq.Collections.SchematiqList.Create<PathStep>(new PropertyStep(property)));
        static Call Edges(string steps) => Selectors.Inline(Core.Selection.SelectorOf.Edges, Core.Selection.SelectorSteps.Parse(steps), Above.Instance);

        var inputs = Node(Flow.Object).WithName("inputs").WithBlocks(Block.Of("properties",
            Number("length", Mm(60)), Number("width", Mm(30)), Number("thickness", Mm(5)), Number("corner", Mm(4)), Number("hole", Mm(8))));
        var derived = Node(Flow.Object).WithName("derived").WithBlocks(Block.Of("properties",
            Node("math.calculate", ("a", Of(inputs, "hole")), ("operator", new Literal(new ChoiceValue("÷"))), ("b", Plain(2))).WithName("hole_radius")));
        var plate = Node("part.box", ("length", Of(inputs, "length")), ("width", Of(inputs, "width")), ("height", Of(inputs, "thickness"))).WithName("plate");
        var corners = Node("op.fillet", ("shape", Above.Instance), ("edges", Edges(".ParallelTo(Axis.Z)")), ("radius", Of(inputs, "corner")));
        var bore = Node("part.cylinder", ("radius", Of(derived, "hole_radius")), ("height", Mm(20))).WithName("bore");
        var spacer = Node("op.cut", ("shape", new NodeReference(corners.Id)), ("tool", Above.Instance)).WithName("spacer");
        return Graph.Of(inputs, derived, plate, corners, bore, spacer);
    }

    /// <summary>
    /// The graph as a program (C8): a plate whose length is a parameter, and a row of holes along it, made by a loop
    /// that calls a function "Hole" (a cylinder, moved, cut from the shape) once a pass on its running result.
    /// </summary>
    public static Graph HolePlate()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));
        static Node Node(string operation, params (string, Argument)[] arguments) => Core.Graphs.Node.Create(operation, 1, arguments);
        static Node Calc(Argument a, string op, Argument b) => Node("math.calculate", ("a", a), ("operator", new Literal(new ChoiceValue(op))), ("b", b));
        var up = Above.Instance;

        // The function: cut a hole of a radius from a shape, at an offset.
        var cylinder = Node("part.cylinder", ("radius", new Input("radius")), ("height", Mm(30)));
        var moved = Node("op.move", ("shape", up), ("offset", new Input("at")));
        var cut = Node("op.cut", ("shape", new Input("shape")), ("tool", up));
        var hole = new Function("fn.hole", "Hole",
        [
            new FunctionInput("shape", ValueKind.Part),
            new FunctionInput("at", ValueKind.Vector, null, new VectorValue(0, 0, 0)),
            new FunctionInput("radius", ValueKind.Number, Dimension.Length, new NumberValue(3, Dimension.Length)),
        ], [cylinder, moved, cut]);

        var length = Node("value.number", ("value", Mm(90))).WithName("length") with { IsParameter = true };
        var holes = Node("value.number", ("value", Plain(5))).WithName("holes") with { IsParameter = true };
        var pitch = Calc(new NodeReference(length.Id), "÷", new NodeReference(holes.Id)).WithName("pitch");
        var half = Calc(new NodeReference(length.Id), "÷", Plain(2)).WithName("half");
        var plate = Node("part.box", ("length", new NodeReference(length.Id)), ("width", Mm(24)), ("height", Mm(6))).WithName("plate");

        // Each pass: the hole's x, (pass + ½) × pitch − half, so the holes are spread evenly about the plate's
        // centre; then the hole cut from the running result, which starts as the plate.
        var loop = Node("flow.for", ("count", new NodeReference(holes.Id))).WithName("drilled");
        var middle = Calc(new LoopVariable(loop.Id), "+", Plain(0.5));
        var along = Calc(up, "×", new NodeReference(pitch.Id));
        var x = Calc(up, "−", new NodeReference(half.Id));
        var offset = Node("value.vector", ("x", up));
        var call = Node("fn.hole", ("shape", new NodeReference(loop.Id)), ("at", up));
        loop = loop.WithBlocks(Block.Of("body", middle, along, x, offset, call));
        return Graph.Of(length, holes, pitch, half, plate, loop) with { Functions = [hole] };
    }
}
