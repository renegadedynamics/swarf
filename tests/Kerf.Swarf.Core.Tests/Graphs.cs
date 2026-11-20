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
        Call c => c with { Arguments = c.Arguments.ToSchematiqDictionary(a => a.Key, a => Link(a.Value, before, node), StringComparer.Ordinal) },
        _ => argument,
    };

    // At the operation's current version (every one is at 1 in format 4), or 1 for a test's own operations.
    private static int VersionOf(string operation) => Operations.Registry.Default.Find(operation)?.Version ?? 1;

    public static Node Node(string operation, params (string, Argument)[] arguments) => Graphs.Node.Create(operation, VersionOf(operation), arguments);

    /// <summary>A selector's steps, in Kerf's text.</summary>
    public static Literal Steps(string text) => new(new TextValue(text));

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

    public static Node Box(double l, double w, double h) => Node("part.box", ("length", Mm(l)), ("width", Mm(w)), ("height", Mm(h)));

    // Sketches from the starters (docs/sketch-nodes.md, part 3), centred as 0.1's construction nodes were.
    public static Node Sketch(string drawing) => Sketching.SketchNodes.Create(drawing);

    public static Node Rect(double width, double height) => Sketch(Sketching.Starters.Rectangle(width, height));

    public static Node Disc(double radius) => Sketch(Sketching.Starters.Circle(2 * radius));

    /// <summary>An inline selector of the shape above: edges or faces grouped along Z, the last group.</summary>
    public static Call TopOf(string selector, Argument shape) =>
        Call(selector, ("shape", shape), ("steps", Steps(".GroupBy(Axis.Z).Last()")));
}
