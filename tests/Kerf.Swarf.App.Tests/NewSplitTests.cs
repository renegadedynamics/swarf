using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A new Split's plane starts through the middle of the solid it splits (F10's review): XY, its default, is the bottom
/// face of every primitive standing on the bed, so a Split added after a Box gave the whole box back.
/// </summary>
public sealed class NewSplitTests
{
    private static readonly Registry Registry = Registry.Default;

    private static async Task<AppState> Shown(AppState s) =>
        Commands.WithResults(s, s.Graph, await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken), evaluating: false);

    [Fact]
    public async Task A_new_split_cuts_through_the_middle_of_the_solid_and_says_nothing()
    {
        var s = await Shown(Commands.AddNode(AppState.Empty, Registry, "part.box"));
        s = Commands.AddNode(s, Registry, "op.split");
        var split = s.Graph.Nodes[^1];

        // An ordinary plane argument the maker sees and can change: XY moved up 5 mm, the middle of a 10 mm box.
        var (start, distance) = PlaneArguments.Split(split.Arguments["plane"]);
        Assert.Equal(new Literal(PlaneValue.Named("XY")!), start);
        Assert.Equal(new Literal(new NumberValue(5, Dimension.Length)), distance);
        Assert.Equal("XY + 5 mm", PlaneArguments.Text(s.Graph, Registry, split.Id, split.Arguments["plane"], nameBefore: true));

        var result = Assert.IsType<PartValue>((await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken))[split.Id]);
        Assert.Equal(500, result.Part.Volume, 6); // the top half
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public async Task A_new_split_of_a_moved_solid_follows_it()
    {
        // The middle of the solid where it is, not where it was made: a box raised 20 mm is split at 25.
        var s = Commands.AddNode(AppState.Empty, Registry, "part.box");
        s = Commands.AddNode(s, Registry, "op.move");
        s = Commands.SetArgument(s, s.Selected!.Value, "by", Literals.Vector(0, 0, 20));
        s = Commands.AddNode(await Shown(s), Registry, "op.split");
        Assert.Equal("XY + 25 mm", PlaneArguments.Text(s.Graph, Registry, s.Graph.Nodes[^1].Id, s.Graph.Nodes[^1].Arguments["plane"], nameBefore: true));
    }

    [Fact]
    public void Where_the_solid_isnt_known_yet_the_default_stands()
    {
        // Nothing worked out yet: the plane is XY, and the split, when it runs, says it misses the solid.
        var s = Commands.AddNode(Commands.AddNode(AppState.Empty, Registry, "part.box"), Registry, "op.split");
        Assert.Equal(new Literal(PlaneValue.Named("XY")!), s.Graph.Nodes[^1].Arguments["plane"]);
    }
}
