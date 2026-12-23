using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// An assistant holding an old operation or parameter name is told what replaced it (F10's review): an operation merged
/// with D12 by its old id or name, and a parameter renamed in format 4's drafts, each refused naming the replacement and
/// how it is given, never "there is no operation" alone, and never taken as something else. And a new Split, added by
/// the tools after a box, starts through its middle, as the app's does.
/// </summary>
public sealed class OldNamesToolTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    private static AssistantTools Tools() => new(new FileWorkspace(Graph.Empty));

    [Theory]
    [InlineData("op.extrude-sketch", "Extrude sketch (op.extrude-sketch) is gone: Extrude (op.extrude) does its work now; give profile: the sketch; extent: symmetric")]
    [InlineData("Union all", "Union all (op.union-all) is gone: Join (op.join) does its work now; give target: the first solid; tool: a list of the rest.")]
    [InlineData("union all", "Union all (op.union-all) is gone: Join (op.join) does its work now")]
    [InlineData("sketch.move", "Move sketch (sketch.move) is gone: Move (op.move) does its work now; give shape: the sketch; by: the vector.")]
    [InlineData("Cut all", "Cut all (op.cut-all) is gone: Cut (op.cut) does its work now; give target: the solid; tool: a list of the solids cut from it.")]
    [InlineData("sketch.offset", "Offset sketch (sketch.offset) is gone: Offset (op.offset) does its work now; give shape: the sketch; distance.")]
    public async Task An_operation_that_went_is_refused_naming_the_one_that_does_its_work(string old, string said)
    {
        var refused = await Assert.ThrowsAsync<AssistException>(() => Tools().Add(old, cancellationToken: Token));
        Assert.StartsWith(said, refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("part.cylinder", "radius", "Cylinder has no parameter \"radius\". radius is now diameter: the diameter, twice the radius.")]
    [InlineData("part.cone", "bottom", "Cone has no parameter \"bottom\". bottom is now diameter: the diameter at the bottom")]
    [InlineData("part.cone", "top", "Cone has no parameter \"top\". top is now tip: the diameter at the top")]
    [InlineData("part.torus", "ring", "Torus has no parameter \"ring\". ring is now diameter: the outside diameter")]
    [InlineData("op.extrude", "both", "Extrude has no parameter \"both\". both is now extent: a choice: symmetric")]
    [InlineData("op.extrude", "sketch", "Extrude has no parameter \"sketch\". sketch is now profile")]
    [InlineData("part.cylinder", "origin", "Cylinder has no parameter \"origin\". origin is now align: how it sits against the origin")]
    [InlineData("op.hole", "ends", "Hole has no parameter \"ends\". ends is now extent: how far the hole goes")]
    public async Task A_parameter_renamed_is_refused_saying_what_it_is_now(string operation, string parameter, string said)
    {
        var refused = await Assert.ThrowsAsync<AssistException>(() => Tools().Add(operation, Args((parameter, "10 mm")), cancellationToken: Token));
        Assert.StartsWith(said, refused.Message, StringComparison.Ordinal);
        Assert.Contains("Its parameters are", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("union", "op.join")]
    [InlineData("extrude sketch", "op.extrude")]
    [InlineData("cut all", "op.cut")]
    [InlineData("offset sketch", "op.offset")]
    public void The_operations_search_finds_a_merged_operation_by_its_old_name(string words, string id)
    {
        Assert.Contains($"  {id} (", Tools().Operations(words), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_split_added_after_a_box_cuts_through_its_middle()
    {
        var tools = Tools();
        await tools.Add("Box", Args(("height", "20 mm")), cancellationToken: Token);
        var reply = await tools.Add("op.split", cancellationToken: Token);
        Assert.Contains("XY + 10 mm", reply, StringComparison.Ordinal);
        Assert.DoesNotContain("swarf.split-nothing", reply, StringComparison.Ordinal);
    }
}
