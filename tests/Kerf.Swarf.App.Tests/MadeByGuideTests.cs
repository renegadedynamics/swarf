using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The guide's worked example of the made-by step (concepts/picking-and-selectors, "What a node made"), followed from the
/// page: a boss extruded onto a plate, its upright edges rounded by what the boss made, and the plate made thinner; and
/// beside it the rule of length that picked the same edges until then.
/// </summary>
public sealed class MadeByGuideTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node node) => new(node.Id);

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

    // The page's model, with the plate the thickness given, and the fillet's edges by the rule given; the fillet's volume.
    private static async Task<double> Rounded(double thickness, string rule)
    {
        var plate = N("part.box", ("length", Mm(60)), ("width", Mm(40)), ("height", Mm(thickness))).WithName("plate");
        var top = new Selector(Selects.Faces, Ref(plate), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null);
        var sketch = SketchNodes.Create(Starters.Rectangle(20, 10)).WithArgument("plane", top).WithName("outline");
        var boss = N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(8)), ("result", new Literal(new ChoiceValue("join"))), ("target", Ref(plate))).WithName("boss");
        var steps = rule == "made by"
            ? SelectorSteps.Of([new MadeByStep(Ref(boss)), new ParallelStep(SelectorStep.Axis("Z"))])
            : SelectorSteps.Parse(".ParallelTo(Axis.Z).GroupBy(ShapeKey.Length).First()");
        var fillet = N("op.fillet", ("edges", new Selector(Selects.Edges, Ref(boss), steps, null)), ("radius", Mm(1)));
        var graph = Graph.Of(plate, sketch, boss, fillet);
        var result = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[fillet.Id];
        return Assert.IsType<PartValue>(result).Part.Volume;
    }

    [Fact]
    public async Task The_guide_s_boss_keeps_its_rounded_edges_when_the_plate_is_made_thinner()
    {
        var page = new GuidePage("concepts/picking-and-selectors");
        page.States("a fillet of 1 mm on edges(@boss: .MadeBy(@boss).ParallelTo(Axis.Z)): the boss's four upright edges.");

        // A fillet of r on an edge L long takes (1 − π/4)·r²·L: the boss's four upright edges are 8 mm long.
        var thick = await Rounded(10, "made by");
        Assert.Equal(60 * 40 * 10 + 20 * 10 * 8 - 4 * (1 - Math.PI / 4) * 8, thick, 6);
        page.Figure(thick, "mm³");

        var thin = await Rounded(6, "made by");
        Assert.Equal(60 * 40 * 6 + 20 * 10 * 8 - 4 * (1 - Math.PI / 4) * 8, thin, 6);
        page.Figure(thin, "mm³");
        page.States("Make the plate 6 mm thick, and the fillet still rounds the boss's four upright edges");

        // The rule of length: the same edges while the plate is the thicker, the plate's corners (6 mm long) once thinner.
        Assert.Equal(thick, await Rounded(10, "shortest"), 6);
        Assert.Equal(60 * 40 * 6 + 20 * 10 * 8 - 4 * (1 - Math.PI / 4) * 6, await Rounded(6, "shortest"), 6);
        page.States("\"The shortest upright edges\", which picked the same four while the plate was thicker than the boss was tall, rounds the plate's corners instead.");
        page.Done();
    }
}
