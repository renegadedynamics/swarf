using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The example graphs the app opens and the guide's tutorials end with: each evaluates with no error or warning,
/// and the parametric spacer's volume, worked by hand, follows its inputs.</summary>
public sealed class ExampleTests
{
    public static TheoryData<string> Names => ["Bracket", "SketchedLink", "ConstrainedLink", "HolePlate", "Spacer", "GridfinityBin", "InsertMount", "LiddedBox", "HingedBox"];

    private static Graph Example(string name) => name switch
    {
        "Bracket" => Examples.Bracket(),
        "SketchedLink" => Examples.SketchedLink(),
        "ConstrainedLink" => Examples.ConstrainedLink(),
        "HolePlate" => Examples.HolePlate(),
        "GridfinityBin" => Examples.GridfinityBin(),
        "InsertMount" => Examples.InsertMount(),
        "LiddedBox" => Examples.LiddedBox(),
        "HingedBox" => Examples.HingedBox(),
        _ => Examples.Spacer(),
    };

    [Theory]
    [MemberData(nameof(Names))]
    public async Task An_example_evaluates_with_nothing_to_fix(string name)
    {
        var graph = Example(name);
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        foreach (var (id, value) in results)
        {
            // A branch an If didn't take isn't a problem (the problems list leaves it out too): the sample models choose options so.
            Assert.False(value is ErrorValue { Code: not "swarf.not-taken" }, $"{name}, node {id.Value}: {value.Summary}");
            Assert.True(value.Warnings.Count == 0, $"{name}, node {id.Value}: {string.Join(" ", value.Warnings)}");
        }

        // An assembly; or a part, or parts side by side in a List (the lidded box: the box, a group whose shape is a part, and its lid on it).
        var last = results[graph.Nodes[^1].Id];
        Assert.True(last is PartValue or AssemblyValue || last is ListValue { Items: var items } && items.All(i => i is PartValue or GroupValue { Shape: PartValue }),
            $"{name} ends in {last.Summary}");
    }

    /// <summary>The hinged box: four parts of three shapes, the pin's placed twice; nothing overlaps, shut, open or past open; and turned by the
    /// one number, the lid's far edge goes up and over as a hinged one does.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(45)]
    [InlineData(110)]
    [InlineData(180)]
    public async Task The_hinged_box_opens_with_nothing_overlapping(double angle)
    {
        var graph = Examples.HingedBox();
        var asked = graph.AllNodes().Single(n => n.Name == "lid_angle");
        graph = graph.Replace(asked.WithArgument("value", new Literal(new NumberValue(angle, Dimension.Angle))));
        var s = await Assembled.Evaluated(graph);
        var box = Assert.IsType<AssemblyValue>(s.ResultOf(graph.Nodes[^1].Id));
        Assert.Equal(["base", "lid", "pin 1", "pin 2"], box.Parts.Select(p => p.Name));
        Assert.Equal(3, box.Parts.Select(p => p.Kind).Distinct().Count());
        Assert.All(box.Parts, p => Assert.Single(p.Placed.Shown.Solids()));
        var report = FitChecks.Run(s, 0.05, cancellationToken: TestContext.Current.CancellationToken);
        Assert.DoesNotContain(report.Pairs, p => p.Kind == FitKind.Overlap);

        // The lid's front edge, shut at Y -20 and Z 25 to 28, 43.3 mm from the axis at Y 23.3 and Z 25, turned about it.
        var turn = angle * Math.PI / 180;
        var high = new[] { (Y: -43.3, Z: 0.0), (-43.3, 3), (0, 3) }.Max(c => (-c.Y * Math.Sin(turn)) + (c.Z * Math.Cos(turn))) is var top ? Math.Max(top, 3) + 25 : 0;
        Assert.Equal(high, Boxes.Of(box.Parts[1].Placed.Shown).Box.Maximum.Z, 3);
    }

    [Fact]
    public async Task The_spacer_follows_its_inputs()
    {
        // 60 × 30 × 5, its four upright corners rounded to 4 (each takes 16 − 4π mm² off the plan), an 8 mm hole (16π):
        // 9000 − 4 × (16 − 4π) × 5 − 16π × 5 = 9000 − 320 = 8680 mm³, the π terms cancelling.
        var s = AppState.Empty with { Graph = Examples.Spacer() };
        var spacer = s.Graph.Nodes[^1].Id;
        var results = await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken);
        Assert.Equal(8680, Assert.IsType<PartValue>(results[spacer]).Part.Volume, 6);

        // The length 100: everything follows, 100 × 30 × 5 − 320.
        var length = s.Graph.Nodes[0].Block("nodes")!.Nodes.Single(r => r.Name == "length");
        s = Commands.SetArgument(s, length.Id, "value", new Literal(new NumberValue(100, Dimension.Length)));
        results = await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken);
        Assert.Equal(14680, Assert.IsType<PartValue>(results[spacer]).Part.Volume, 6);
    }
}
