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
    public static Literal Vector(double x, double y, double z) => new(new VectorValue(x, y, z));
    public static Above Up => Above.Instance;
    public static NodeReference Ref(Node node) => new(node.Id);

    // At the operation's current version (selectors are at 2), or 1 for a test's own operations.
    private static int VersionOf(string operation) => Operations.Registry.Default.Find(operation)?.Version ?? 1;

    public static Node Node(string operation, params (string, Argument)[] arguments) => Graphs.Node.Create(operation, VersionOf(operation), arguments);

    /// <summary>A selector's steps, in Kerf's text.</summary>
    public static Literal Steps(string text) => new(new TextValue(text));

    public static Node Named(this Node node, string name) => node.WithName(name);

    public static Call Call(string operation, params (string, Argument)[] arguments) => new(operation, VersionOf(operation), Graphs.Node.Args(arguments));

    public static Node Box(double l, double w, double h) => Node("part.box", ("length", Mm(l)), ("width", Mm(w)), ("height", Mm(h)));

    // Sketches from the starters (docs/sketch-nodes.md, part 3), centred as 0.1's construction nodes were.
    public static Node Sketch(string drawing) => Sketching.SketchNodes.Create(drawing);

    public static Node Rect(double width, double height) => Sketch(Sketching.Starters.Rectangle(width, height));

    public static Node Disc(double radius) => Sketch(Sketching.Starters.Circle(2 * radius));

    /// <summary>An inline selector of the shape above: edges or faces grouped along Z, the last group.</summary>
    public static Call TopOf(string selector, Argument shape) =>
        Call(selector, ("shape", shape), ("steps", Steps(".GroupBy(Axis.Z).Last()")));
}
