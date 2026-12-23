using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Short ways to write assemblies in tests.</summary>
internal static class Asm
{
    public static Node Part(string? name, Argument shape, params (string, Argument)[] rest) =>
        Node("asm.part", [("shape", shape), .. rest]) is var part && name is null ? part : part.Named(name!);

    public static Node Assembly(string name, params Node[] nodes) => Node("asm.assembly").Named(name).WithBlocks(Block.Of("nodes", nodes));

    /// <summary>A pin standing on the origin, 10 mm up, so a turn that went about the wrong place, or not at all, shows.</summary>
    public static Node Pin() => Node("part.box", ("length", Mm(2)), ("width", Mm(2)), ("height", Mm(10)));

    public static (string, Argument) At(double x, double y, double z) => ("offset", Vector(x, y, z));
    public static (string, Argument) Turn(double degrees) => ("angle", Deg(degrees));
    public static (string, Argument) About(string axis) => ("axis", AxisOf(axis));
    public static (string, Argument) Grounded(bool yes = true) => ("grounded", new Literal(new BooleanValue(yes)));
    public static (string, Argument)[] Coloured(string colour) => [("colour", Choice("custom")), ("custom", new Literal(new TextValue(colour)))];

    public static PathReference Path(Node root, string name) => new(Ref(root), SchematiqList.Create<PathStep>(new NameStep(name)));

    public static async Task<IReadOnlyDictionary<NodeId, Value>> Run(params Node[] nodes) => await Run(Linked(nodes));

    public static async Task<IReadOnlyDictionary<NodeId, Value>> Run(Graph graph) => await new Evaluator().Evaluate(graph, Xunit.TestContext.Current.CancellationToken);

    /// <summary>The middle of a shape's box.</summary>
    public static (double X, double Y, double Z) Middle(Kerf.Modeling.ModelShape shape)
    {
        Xunit.Assert.True(Values.Boxes.Of(shape).TryGet(out var box));
        var c = box.Center;
        return (Math.Round(c.X, 6), Math.Round(c.Y, 6), Math.Round(c.Z, 6));
    }
}
