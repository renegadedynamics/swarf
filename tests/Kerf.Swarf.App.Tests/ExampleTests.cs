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
    public static TheoryData<string> Names => ["Bracket", "SketchedLink", "ConstrainedLink", "HolePlate", "Spacer", "GridfinityBin", "InsertMount", "LiddedBox"];

    private static Graph Example(string name) => name switch
    {
        "Bracket" => Examples.Bracket(),
        "SketchedLink" => Examples.SketchedLink(),
        "ConstrainedLink" => Examples.ConstrainedLink(),
        "HolePlate" => Examples.HolePlate(),
        "GridfinityBin" => Examples.GridfinityBin(),
        "InsertMount" => Examples.InsertMount(),
        "LiddedBox" => Examples.LiddedBox(),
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

        // A part, or parts side by side in a List (the lidded box: the box, a group whose shape is a part, and its lid on it).
        var last = results[graph.Nodes[^1].Id];
        Assert.True(last is PartValue || last is ListValue { Items: var items } && items.All(i => i is PartValue or GroupValue { Shape: PartValue }),
            $"{name} ends in {last.Summary}");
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
