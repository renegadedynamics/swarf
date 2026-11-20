using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Short ways to write graphs in tests.</summary>
internal static class S
{
    public static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
    public static Literal Deg(double x) => new(new NumberValue(x, Dimension.Angle));
    public static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));
    public static Literal Choice(string c) => new(new ChoiceValue(c));
    // A vector written in, as the file holds one (D9 of docs/format-4.md): three numbers in millimetres, inline.
    public static Call Vector(double x, double y, double z) => Operations.Literals.Vector(x, y, z);
    public static Above Up => Above.Instance;
    public static NodeReference Ref(Node node) => new(node.Id);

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
