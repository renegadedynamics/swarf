using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Short ways to write graphs in tests.</summary>
internal static class S
{
    public static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
    public static Literal Deg(double x) => new(new NumberValue(x, Dimension.Angle));
    public static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));
    public static Literal Choice(string c) => new(new ChoiceValue(c));
    // A standard plane or axis written in, by its key (D10 of docs/format-4.md): XY, Z.
    public static Literal PlaneOf(string key) => new(PlaneValue.Named(key)!);
    public static Literal AxisOf(string key) => new(AxisValue.Named(key)!);
    // A standard plane moved along its normal, as the inspector and the tools write XY + 5 mm.
    public static Argument PlaneOf(string key, double offset) =>
        offset == 0 ? PlaneOf(key) : new Call("plane.offset", 1, Graphs.Node.Args(("plane", PlaneOf(key)), ("distance", Mm(offset))));
    // A vector written in, as the file holds one (D9 of docs/format-4.md): three numbers in millimetres, inline.
    public static Call Vector(double x, double y, double z) => Operations.Literals.Vector(x, y, z);
    public static NodeReference Ref(Node node) => new(node.Id);

    // An axis taken from an edge or a face written in, and which way along it it points (KeptWays), as a pick is held.
    public static Call Pointing(Selector from, string points) => PointingOf(from, from.Selects == Kerf.Swarf.Core.Selection.Selects.Edges, points);

    public static Call PointingOf(Argument from, bool edge, string points) =>
        new(edge ? "axis.of-edge" : "axis.of-face", 1, Graphs.Node.Args((edge ? "edge" : "face", from), ("points", Choice(points))));

    // A line pattern's step as a maker gives it (the pattern's Direction and Spacing): along X, Y or Z by its key, the
    // spacing signed; any other way by an Axis along a direction, the spacing the step's length.
    public static (string, Argument) Dir(double x, double y, double z) => Along(x, y, z) is { } key
        ? ("direction", AxisOf(key))
        : ("direction", new Call("axis.along", 1, Graphs.Node.Args(("point", Vector(0, 0, 0)), ("direction", Vector(x, y, z)))));

    public static (string, Argument) Spacing(double x, double y, double z) =>
        ("spacing", Mm(Along(x, y, z) is not null ? x + y + z : Math.Sqrt(x * x + y * y + z * z)));

    private static string? Along(double x, double y, double z) =>
        (x, y, z) switch { (_, 0, 0) => "X", (0, _, 0) => "Y", (0, 0, _) => "Z", _ => null };

    /// <summary>
    /// "The node before", in these tests' shorthand, as <c>above</c> is in the assistants' text: a placeholder that
    /// <see cref="Linked"/> turns into a reference by id as the graph is put together. A graph holds no such thing
    /// (docs/format-4.md, D1), and one that reached the evaluator or the file would be refused as an unknown argument.
    /// </summary>
    public static Argument Up => TheNodeBefore.Instance;

    private sealed record TheNodeBefore : Argument
    {
        public static TheNodeBefore Instance { get; } = new();
    }

    /// <summary>
    /// A graph of these nodes, each <see cref="Up"/> made the reference it stands for: to the node before it in its
    /// block; for the first node of a branch or of a loop's block, to the block's owner (what it works on, D3), which
    /// is given the node before it as its From unless it has one; for the first node of a group or a list, to the node
    /// before that. This is the rule by which every graph that held "the node above" was converted, so what these tests
    /// expect of a graph is what it gave before inputs were references by id.
    /// </summary>
    public static Graph Linked(params Node[] nodes) => new(Body(nodes));

    /// <summary>A function's body, linked as <see cref="Linked"/> links a graph's nodes.</summary>
    public static ISchematiqList<Node> Body(params Node[] nodes) => Link(nodes, null);

    private static ISchematiqList<Node> Link(IReadOnlyList<Node> nodes, NodeId? start)
    {
        var linked = new List<Node>();
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            var before = i > 0 ? nodes[i - 1].Id : start;
            var arguments = node.Arguments.ToSchematiqDictionary(a => a.Key, a => Link(a.Value, before, node), StringComparer.Ordinal);
            var takesFrom = Flow.TakesFrom(node.Operation);
            if (takesFrom && before is { } given && !arguments.ContainsKey(Flow.From))
            {
                arguments = arguments.SetItem(Flow.From, new NodeReference(given));
            }

            var inside = takesFrom ? node.Id : before;
            linked.Add(node with
            {
                Arguments = arguments,
                Blocks = node.Blocks.Select(b => b with { Nodes = Link(b.Nodes, inside) }).ToSchematiqList(),
            });
        }

        return linked.ToSchematiqList();
    }

    private static Argument Link(Argument argument, NodeId? before, Node node) => argument switch
    {
        TheNodeBefore => before is { } b
            ? new NodeReference(b)
            : throw new InvalidOperationException($"Up in a {node.Operation} node with no node before it: give the input, or leave it out."),
        PathReference p => p with { Root = Link(p.Root, before, node) },
        Selector s => s with { Of = Link(s.Of, before, node) },
        Call c => c with { Arguments = c.Arguments.ToSchematiqDictionary(a => a.Key, a => Link(a.Value, before, node), StringComparer.Ordinal) },
        _ => argument,
    };

    // At the operation's current version (every one is at 1 in format 4), or 1 for a test's own operations.
    private static int VersionOf(string operation) => Operations.Registry.Default.Find(operation)?.Version ?? 1;

    public static Node Node(string operation, params (string, Argument)[] arguments) => Graphs.Node.Create(operation, VersionOf(operation), arguments);

    /// <summary>
    /// A selector (D4 of docs/format-4.md) of a shape's edges (<c>select.edges</c>) or faces (<c>select.faces</c>), its
    /// steps written as the tools' text writes them (none: every one; null: no rule yet). It remembers nothing unless
    /// <paramref name="expect"/> is given, so its node warns of that: a test that counts warnings gives it what it
    /// selects, or asks <see cref="Filled"/> to.
    /// </summary>
    public static Selector Select(string selector, Argument of, string? steps = "", Selection.Expectation? expect = null) =>
        new(selector == Operations.BuiltIn.SelectEdges ? Selection.Selects.Edges : Selection.Selects.Faces, of,
            steps is null ? null : Selection.SelectorSteps.Parse(steps), expect);

    /// <summary>A selector node: a named selection of a shape's edges or faces.</summary>
    public static Node Selecting(string selector, Argument of, string? steps = "", Selection.Expectation? expect = null) =>
        Node(selector, ("select", Select(selector, of, steps, expect)));

    /// <summary>
    /// A graph with every selector that has a rule and remembers nothing given what it selects now, as the app fills one
    /// from its graph's own evaluation (D6): so a test's nodes warn only of what the test is about. A selector whose
    /// shape has no good result is left as it is.
    /// </summary>
    public static async Task<Graph> Filled(Graph graph)
    {
        // Each node whose own rule takes something (Operation.Takes) owed what it takes, as the app gives it on opening.
        graph = graph.ReplaceAll([.. graph.EveryNode().Where(n => n.Taken is null && Operations.Registry.Default.Find(n.Operation) is { Takes.Count: > 0 }).Select(n => n with { Taken = Selector.OfPlaces() })]);
        // What each selector gave, by where it is written and, inside a loop or a function, each pass and call (C14): what
        // the app fills from, its graph's own evaluation.
        var told = new System.Collections.Concurrent.ConcurrentDictionary<SelectorPlace, Value>();
        await new Evaluation.Evaluator().Evaluate(graph, Xunit.TestContext.Current.CancellationToken, onSelection: r => told[r.Place] = r.Value);
        var filled = graph;
        foreach (var node in graph.EveryNode())
        {
            var now = node;
            foreach (var (path, selector) in SelectorPlace.In(node))
            {
                if (selector.Steps is null)
                {
                    continue;
                }

                if (Ways.Container(graph, node.Id) is null)
                {
                    if (selector.Expect is null && told.GetValueOrDefault(new SelectorPlace(node.Id, path)) is SelectionValue { Now: { } remembered })
                    {
                        now = SelectorPlace.With(now, path, s => s.Paid(remembered));
                    }

                    continue;
                }

                var cases = told.Where(t => t.Key.Node == node.Id && t.Key.Path == path && t.Key.Way is { } way && !selector.Cases.Has(way) && t.Value is SelectionValue { Now: not null })
                    .Select(t => new KeyValuePair<string, Selection.CaseEntry>(t.Key.Way!, new Selection.CaseEntry(((SelectionValue)t.Value).Now!))).ToList();
                if (cases.Count > 0)
                {
                    now = SelectorPlace.With(now, path, s => s.PaidFor(cases));
                }
            }

            if (!ReferenceEquals(now, node))
            {
                filled = filled.Replace(now);
            }
        }

        return filled;
    }

    /// <summary>What some steps select of a shape, as a selector remembers it; null if they select nothing or can't be
    /// applied.</summary>
    public static Selection.Expectation? Expected(Kerf.Modeling.ModelShape shape, Selection.Selects of, Selection.SelectorSteps steps) =>
        Operations.BuiltIn.Select(shape, of, steps) is SelectionValue selection ? selection.Now : null;

    /// <summary>The same, of a selector written as <see cref="Select"/> takes it.</summary>
    public static Selection.Expectation? Expected(Kerf.Modeling.ModelShape shape, string selector, string steps) =>
        Expected(shape, selector == Operations.BuiltIn.SelectEdges ? Selection.Selects.Edges : Selection.Selects.Faces, Selection.SelectorSteps.Parse(steps));

    public static Node Named(this Node node, string name) => node.WithName(name);

    public static Call Call(string operation, params (string, Argument)[] arguments) => new(operation, VersionOf(operation), Graphs.Node.Args(arguments));

    // Expressions (docs/expressions.md): a Number node working out a op b, and a Yes or no node comparing them.
    private static string OperationOf(string op) => op switch
    {
        "+" => "math.add", "−" => "math.subtract", "×" => "math.multiply", "÷" => "math.divide",
        "<" => "math.less", "≤" => "math.at-most", "=" => "math.equal", "≠" => "math.not-equal", "≥" => "math.at-least", _ => "math.greater",
    };

    public static Call Expression(Argument a, string op, Argument b) => Call(OperationOf(op), ("a", a), ("b", b));

    // A Number node of a kind (owner's ruling on #158): a sum of numbers written in is of the kind it comes to; else a length unless given.
    public static Node Calc(Argument a, string op, Argument b, string? kind = null) =>
        Node("value.number", ("value", Expression(a, op, b)),
            ("kind", Choice(kind ?? (Operations.Literals.Value(Expression(a, op, b)) is NumberValue v ? Operations.BuiltIn.NumberKindOf(v.Dimension) : "length"))));

    public static Node Compare(Argument a, string op, Argument b) => Node("value.boolean", ("value", Expression(a, op, b)));

    // Centred on the origin: these tests were written about a box that straddles the XY plane (a split at XY, a draft
    // about it). A new box stands on the plane (D13 of docs/format-4.md), which PrimitiveTests holds.
    public static Node Box(double l, double w, double h) =>
        Node("part.box", ("length", Mm(l)), ("width", Mm(w)), ("height", Mm(h)), ("align", Choice("centre")));

    // Sketches from the starters (docs/sketch-nodes.md, part 3), centred as 0.1's construction nodes were.
    public static Node Sketch(string drawing) => Sketching.SketchNodes.Create(drawing);

    public static Node Rect(double width, double height) => Sketch(Sketching.Starters.Rectangle(width, height));

    public static Node Disc(double radius) => Sketch(Sketching.Starters.Circle(2 * radius));

    /// <summary>A selector of a shape's top edges or faces: grouped along Z, the last group.</summary>
    public static Selector TopOf(string selector, Argument shape) => Select(selector, shape, ".GroupBy(Axis.Z).Last()");
}
