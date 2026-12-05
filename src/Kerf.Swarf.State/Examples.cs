using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>Example graphs, to open from the palette and to test and take screenshots with. Every input is a reference
/// by id (D1 of docs/format-4.md): where a node works on the one before it, the list joins the two by its rail. Every
/// selector holds what it selected when the example was made (D6), as one made in the app does.</summary>
public static partial class Examples
{
    private static NodeReference Ref(Node node) => new(node.Id);

    // A primitive centred on the origin, where a new one stands on the XY plane (D13 of docs/format-4.md): a tool meant to
    // pass right through a part.
    private static Literal Centred => new(new ChoiceValue(BuiltIn.Centre));

    // The edges of a node's solid that a rule selects: what it selects is remembered by Made, below.
    private static Selector Edges(Node of, SelectorSteps steps) => Selectors.Make(Selects.Edges, steps, Ref(of));

    // Parallel to Z: a plate's upright corners.
    private static SelectorSteps Upright { get; } = SelectorSteps.Of([new ParallelStep(SelectorStep.Axis("Z"))]);

    // What each example's selectors select, in the order they are written, worked out the first time the example is
    // made: an example is made anew at each call (its nodes' ids are its own), but what its rules select is the same.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<Expectation?>> Remembered = new(StringComparer.Ordinal);

    /// <summary>
    /// An example with each selector holding what it selects (D6), so it opens with nothing to warn of. Worked out by
    /// running the example once, the first time it is asked for: never at start-up, and never again. On one thread, so
    /// it is the same in the browser; where the run can't finish there and then (the browser, should a sketch's node
    /// wait on its solve), the example is given as it is, each selector saying it remembers nothing, and the app fills
    /// them from its own evaluation of the graph, as it does for any graph.
    /// </summary>
    private static Graph Made(string example, Graph graph)
    {
        if (!Remembered.TryGetValue(example, out var expected))
        {
            var run = Selectors.Filled(graph, new Evaluator(scheduler: Evaluator.OneThread));
            if (!run.IsCompleted && OperatingSystem.IsBrowser())
            {
                return graph; // never wait on the browser's one thread
            }

            expected = [.. SelectorsOf(run.GetAwaiter().GetResult()).Select(s => s.Expect)];
            if (expected.Any(e => e is null))
            {
                return graph; // something didn't run: nothing is remembered wrongly, and nothing is kept for next time
            }

            Remembered[example] = expected;
        }

        var next = 0;
        var filled = graph;
        foreach (var node in graph.AllNodes())
        {
            var arguments = node.Arguments;
            foreach (var (name, argument) in node.Arguments)
            {
                var now = Fill(argument);
                if (!ReferenceEquals(now, argument))
                {
                    arguments = arguments.SetItem(name, now);
                }
            }

            if (!ReferenceEquals(arguments, node.Arguments))
            {
                filled = filled.Replace(filled[node.Id] with { Arguments = arguments });
            }
        }

        return filled;

        Argument Fill(Argument argument) => argument switch
        {
            // A selector, then any written inside its steps (an "of" step's faces), in the order they were collected.
            Selector selector => (selector with { Expect = expected[next++] }).Following(Fill),
            Call => Nested.With(argument, Fill),
            _ => argument,
        };
    }

    // An example's selectors, in the order Made fills them: node by node, each node's arguments in order.
    private static IEnumerable<Selector> SelectorsOf(Graph graph) =>
        graph.AllNodes().SelectMany(node => Nested.All(node.Arguments.Values)).OfType<Selector>();

    /// <summary>A bracket: a plate with rounded corners, a boss with a bore, a slot, and the boss's top edge rounded.</summary>
    public static Graph Bracket()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Node Node(string operation, params (string, Argument)[] arguments) => Core.Graphs.Node.Create(operation, 1, arguments);

        var plate = Node("part.box", ("length", Mm(80)), ("width", Mm(50)), ("height", Mm(8))).WithName("plate");
        var corners = Node("op.fillet", ("edges", Edges(plate, Upright)), ("radius", Mm(6)));
        // Standing on the bed with the plate, so the two share their bottom face: Kerf joins and cuts solids that share a
        // face cleanly (F10's review ran it: the same solid, faces and edges as a boss lifted into the plate), so the boss
        // is simply 18 mm tall, 10 mm above the plate.
        var boss = Node("part.cylinder", ("diameter", Mm(26)), ("height", Mm(18))).WithName("boss");
        var body = Node("op.join", ("target", Ref(corners)), ("tool", Ref(boss)));
        // Centred on the origin, so it reaches below the bed as far as above: a tool that goes right through (D13).
        var bore = Node("part.cylinder", ("diameter", Mm(14)), ("height", Mm(60)), ("align", Centred)).WithName("bore");
        var bored = Node("op.cut", ("target", Ref(body)), ("tool", Ref(bore)));
        // The boss's top edge, round the outside of its top face: not the bore's mouth beside it, which the top edges
        // would round too (D7 of docs/format-4.md says what it means).
        var bossTop = Selectors.Make(Selects.Faces, Selectors.Top, Ref(bored));
        var rounded = Node("op.fillet", ("edges", Edges(bored, SelectorSteps.Of([new OfStep(bossTop, EdgeLoop.Outer)]))), ("radius", Mm(1.5)));
        var slot = Node("part.box", ("length", Mm(40)), ("width", Mm(6)), ("height", Mm(20)), ("align", Centred)).WithName("slot");
        var placed = Node("op.move", ("shape", Ref(slot)), ("by", Literals.Vector(0, -18, 0)));
        var bracket = Node("op.cut", ("target", Ref(rounded)), ("tool", Ref(placed))).WithName("bracket");
        return Made(nameof(Bracket), Graph.Of(plate, corners, boss, body, bore, bored, rounded, slot, placed, bracket));
    }

    /// <summary>
    /// Sketching (C20; docs/sketch-nodes.md, part 3): a link from the palette's starter sketches, a slot with a circle cut
    /// at one end, extruded; then a rounded rectangle drawn on its top face (D11: the face is the sketch's plane) and joined,
    /// as a boss.
    /// </summary>
    public static Graph SketchedLink()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Node Node(string operation, params (string, Argument)[] arguments) => Core.Graphs.Node.Create(operation, 1, arguments);

        var outline = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Slot(50, 10)).WithName("outline");
        var circle = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(10)).WithName("circle");
        var hole = Node("op.move", ("shape", Ref(circle)), ("by", Literals.Vector(25, 0, 0))).WithName("hole"); // the right end's centre
        var cut = Node("op.cut", ("target", Ref(outline)), ("tool", Ref(hole))).WithName("profile");
        var link = Node("op.extrude", ("profile", Ref(cut)), ("distance", Mm(8))).WithName("link");
        var top = Node(BuiltIn.SelectFaces, ("select", Selectors.Make(Selects.Faces, Selectors.Top, Ref(link))));
        // Drawn on the link's top face, by the face's frame (D10, D11): its origin over the model's origin, which is the
        // slot's middle.
        var boss = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.RoundedRectangle(14, 10, 3)).WithArgument("plane", Ref(top)).WithName("boss");
        // The boss, joined to the link in the same node.
        var raised = Node("op.extrude", ("profile", Ref(boss)), ("distance", Mm(4)), ("result", new Literal(new ChoiceValue("join"))),
                         ("target", Ref(link))).WithName("part");
        return Made(nameof(SketchedLink), Graph.Of(outline, circle, hole, cut, link, top, boss, raised));
    }

    /// <summary>
    /// A sketch (C20): a link's outline as a slot, two lines and two tangent arcs, held by constraints, its
    /// length between centres a number in the sketch that refers to a number at the top; extruded.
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
        var outline = Core.Sketching.SketchNodes.Create(drawing,
            Node("value.number", ("value", new NodeReference(length.Id))).WithName("centres"),
            Node("value.number", ("value", Mm(8))).WithName("radius")).WithName("outline");
        var link = Node("op.extrude", ("profile", Ref(outline)), ("distance", Mm(4))).WithName("link");
        return Graph.Of(length, outline, link);
    }

    /// <summary>
    /// A parametric spacer (the guide's tutorial 4): the sizes a maker sets in a group named inputs, a value worked out
    /// from them, an expression, in one named derived, and every node using them by name (@inputs.length), so changing one changes the part.
    /// </summary>
    public static Graph Spacer()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Node Node(string operation, params (string, Argument)[] arguments) => Core.Graphs.Node.Create(operation, 1, arguments);
        static Node Number(string name, Argument value) => Node("value.number", ("value", value)).WithName(name);
        static Argument Of(Node owner, string name) =>
            new PathReference(new NodeReference(owner.Id), Schematiq.Collections.SchematiqList.Create<PathStep>(new NameStep(name)));

        var inputs = Node(Flow.Group).WithName("inputs").WithBlocks(Block.Of("nodes",
            Number("length", Mm(60)), Number("width", Mm(30)), Number("thickness", Mm(5)), Number("corner", Mm(4)), Number("hole", Mm(8))));
        var derived = Node(Flow.Group).WithName("derived").WithBlocks(Block.Of("nodes",
            Number("bore_length", Expression("math.add", Of(inputs, "thickness"), Mm(15)))));
        var plate = Node("part.box", ("length", Of(inputs, "length")), ("width", Of(inputs, "width")), ("height", Of(inputs, "thickness"))).WithName("plate");
        var corners = Node("op.fillet", ("edges", Edges(plate, Upright)), ("radius", Of(inputs, "corner")));
        // Centred, and longer than the plate is thick, so it goes right through.
        var bore = Node("part.cylinder", ("diameter", Of(inputs, "hole")), ("height", Of(derived, "bore_length")), ("align", Centred)).WithName("bore");
        var spacer = Node("op.cut", ("target", Ref(corners)), ("tool", Ref(bore))).WithName("spacer");
        return Made(nameof(Spacer), Graph.Of(inputs, derived, plate, corners, bore, spacer));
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
        static Node Number(string name, Argument value) => Node("value.number", ("value", value)).WithName(name);

        // The function: cut a hole of a radius from a shape, moved by a vector.
        var cylinder = Node("part.cylinder", ("diameter", new Input("diameter")), ("height", Mm(30)), ("align", Centred));
        var moved = Node("op.move", ("shape", Ref(cylinder)), ("by", new Input("at")));
        var cut = Node("op.cut", ("target", new Input("shape")), ("tool", Ref(moved)));
        var hole = new Function("fn.hole", "Hole",
        [
            new FunctionInput("shape", ValueKind.Part),
            new FunctionInput("at", ValueKind.Vector, null, Literals.Vector(0, 0, 0)),
            new FunctionInput("diameter", ValueKind.Number, Dimension.Length, Mm(6)),
        ], [cylinder, moved, cut]);

        var length = Node("value.number", ("value", Mm(90))).WithName("length") with { IsParameter = true };
        var holes = Node("value.number", ("value", Plain(5)), ("kind", new Literal(new ChoiceValue("number")))).WithName("holes") with { IsParameter = true };
        var pitch = Number("pitch", Expression("math.divide", new NodeReference(length.Id), new NodeReference(holes.Id)));
        var half = Number("half", Expression("math.divide", new NodeReference(length.Id), Plain(2)));
        var plate = Node("part.box", ("length", new NodeReference(length.Id)), ("width", Mm(24)), ("height", Mm(6))).WithName("plate");

        // Each pass: the hole's x, (pass + 0.5) × pitch − half, so the holes are spread evenly about the plate's
        // centre; then the hole cut from the running result, which starts as the plate: the loop's From.
        var loop = Node("flow.repeat", ("count", Ref(holes)), ("from", Ref(plate))).WithName("drilled");
        var x = Number("x", Expression("math.subtract",
            Expression("math.multiply", Expression("math.add", new LoopVariable(loop.Id), Plain(0.5)), new NodeReference(pitch.Id)),
            new NodeReference(half.Id)));
        var vector = Node("value.vector", ("x", Ref(x)));
        var call = Node("fn.hole", ("shape", Ref(loop)), ("at", Ref(vector)));
        loop = loop.WithBlocks(Block.Of("body", x, vector, call));
        return Graph.Of(length, holes, pitch, half, plate, loop) with { Functions = [hole] };
    }

    // An expression's call (docs/expressions.md), as the parser builds it: every number in it with its unit, or plain.
    private static Call Expression(string operation, Argument a, Argument b) =>
        new(operation, 1, Node.Args(("a", a), ("b", b)));
}
