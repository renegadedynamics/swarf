using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// The assistants and a List's item that is an earlier item's part again (C8, the owner's ruling of 24 November 2026):
/// check says it as a warning with its code, as the app's problems list does; edit_in_place and keep_as_copy are its two
/// answers, each one step; show marks an item kept as a copy.
/// </summary>
public sealed class PartAgainToolTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Graph TwoParts()
    {
        var box = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("box");
        var lid = Node.Create("part.box", 1, ("length", Mm(30)), ("width", Mm(16)), ("height", Mm(4))).WithName("lid");
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(lid.Id)), ("by", Literals.Vector(50, 0, 0))).WithName("moved");
        return Graph.Of(Node.Create(Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", box, lid, moved)));
    }

    [Fact]
    public async Task Check_says_the_part_again_and_edit_in_place_answers_it()
    {
        var w = new FileWorkspace(TwoParts());
        var tools = new AssistantTools(w);
        var check = await tools.Check(Token);
        Assert.Contains("WARNING at 1.items.3 (moved): lid appears twice in parts: as item 2, and as item 3, moved, a Move of it.", check, StringComparison.Ordinal);
        Assert.Contains($"({PartAgain.Code})", check, StringComparison.Ordinal);
        Assert.Contains("0 errors, 1 warning.", check, StringComparison.Ordinal);

        var reply = await tools.EditInPlace("moved", Token);
        Assert.StartsWith("Edited in place: parts now holds lid once, as moved changes it", reply, StringComparison.Ordinal);
        Assert.Contains("No errors or warnings.", await tools.Check(Token), StringComparison.Ordinal);
        Assert.Equal("lid_drawn", w.State.Graph.Nodes[0].Name);
        Assert.Equal(2, w.State.Graph.Nodes[1].Block("items")!.Nodes.Count);
    }

    [Fact]
    public async Task Keep_as_copy_answers_it_the_other_way_and_show_marks_it()
    {
        var w = new FileWorkspace(TwoParts());
        var tools = new AssistantTools(w);
        var reply = await tools.KeepAsCopy("moved", true, Token);
        Assert.StartsWith("Kept as a copy:", reply, StringComparison.Ordinal);
        Assert.Contains("[kept as a copy]", await tools.Show(Token), StringComparison.Ordinal);
        Assert.Contains("No errors or warnings.", await tools.Check(Token), StringComparison.Ordinal);

        await tools.KeepAsCopy("moved", false, Token);
        Assert.Contains(PartAgain.Code, await tools.Check(Token), StringComparison.Ordinal);
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.KeepAsCopy("box", true, Token));
        Assert.Contains("there is no copy to keep", refused.Message, StringComparison.Ordinal);
    }
}
