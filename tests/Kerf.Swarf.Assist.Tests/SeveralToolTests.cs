using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// The assistants' delete, duplicate, suppress and move on several siblings named together (D2 of docs/format-4.md,
/// "Several selected"): each one step, by the app's own commands, with the same refusals; and nodes in different blocks,
/// or not side by side for a move, refused, saying why.
/// </summary>
public sealed class SeveralToolTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    // plate, then a and b moving it on, then boss apart, in a group with its own box inside.
    private static async Task<(FileWorkspace Workspace, AssistantTools Tools)> Model()
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "40 mm"), ("width", "30 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
        await tools.Add("op.move", Args(("shape", "@plate"), ("by", "(1 mm, 0 mm, 0 mm)")), name: "a", cancellationToken: Token);
        await tools.Add("op.move", Args(("shape", "@a"), ("by", "(2 mm, 0 mm, 0 mm)")), name: "b", cancellationToken: Token);
        await tools.Add("op.move", Args(("shape", "@b"), ("by", "(3 mm, 0 mm, 0 mm)")), name: "c", cancellationToken: Token);
        await tools.Add("value.group", name: "parts", cancellationToken: Token);
        await tools.Add("Box", Args(("length", "4 mm"), ("width", "4 mm"), ("height", "4 mm")), into: "5.nodes", name: "inner", cancellationToken: Token);
        return (w, tools);
    }

    private static IReadOnlyList<string?> Names(FileWorkspace w) => [.. w.State.Graph.Nodes.Select(n => n.Name)];

    [Fact]
    public async Task Delete_of_several_is_one_step_and_hands_on_past_what_goes_too()
    {
        var (w, tools) = await Model();
        var steps = w.State.History.Undo.Count;
        var reply = await tools.Delete("a, b", Token);
        Assert.StartsWith("Deleted 2 nodes, in one step: 2 (a), 3 (b)", reply, StringComparison.Ordinal);
        Assert.Equal(["plate", "c", "parts"], Names(w));
        Assert.Equal(new NodeReference(w.State.Graph.Nodes[0].Id), w.State.Graph.Nodes[1].Arguments["shape"]); // c works on the plate
        Assert.Equal(steps + 1, w.State.History.Undo.Count);

        // In two blocks: refused, saying why, and nothing deleted.
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.Delete("plate, parts.inner", Token));
        Assert.Contains("aren't in one block", refused.Message, StringComparison.Ordinal);
        Assert.Equal(["plate", "c", "parts"], Names(w));
    }

    [Fact]
    public async Task A_delete_marks_only_what_it_changed_never_a_node_only_named_on_the_way()
    {
        // plate, an unnamed move of it, a spare box, and a, joining the spare to the move: deleting the move (alone, or with the
        // spare box's neighbour) hands a the plate, which a's row must name: a, whose input changed, is the assistant's; the
        // plate, only named on the way, isn't.
        foreach (var several in new[] { false, true })
        {
            var w = new FileWorkspace(Graph.Empty);
            var tools = new AssistantTools(w);
            await tools.Add("Box", Args(("length", "40 mm"), ("width", "30 mm"), ("height", "10 mm")), cancellationToken: Token);
            await tools.Add("op.move", Args(("shape", "@1"), ("by", "(1 mm, 0 mm, 0 mm)")), cancellationToken: Token);
            await tools.Add("Box", Args(("length", "4 mm"), ("width", "4 mm"), ("height", "4 mm")), name: "spare", cancellationToken: Token);
            await tools.Add("op.join", Args(("target", "@2"), ("tool", "@spare")), name: "a", cancellationToken: Token);
            w.Apply(st => Commands.AcceptAll(st));
            Assert.Empty(Marks.Marked(w.State.Graph));
            await tools.Delete(several ? "2, 3" : "2", Token);
            var g = w.State.Graph;
            var a = g.EveryNode().Single(n => n.Name == "a");
            Assert.Equal([a.Id], Marks.Marked(g)); // the one whose input changed; never the plate, named so a's row can name it
            Assert.False(g.Nodes[0].ByAssistant);
        }
    }

    [Fact]
    public void A_node_only_named_on_the_way_is_not_the_assistants_and_one_named_on_purpose_is()
    {
        var plate = Node.Create("part.box", 1);
        var user = Node.Create("op.move", 1, ("shape", new NodeReference(plate.Id)));
        var before = Graph.Of(plate, user);
        var after = Graph.Of(plate.WithName("box1"), user with { Arguments = user.Arguments.SetItem("by", Kerf.Swarf.Core.Operations.Literals.Vector(1, 0, 0)) });
        Assert.Equal([user.Id], Marks.Marked(Marks.ByAssistant(before, after)));
        Assert.Equal([plate.Id, user.Id], Marks.Marked(Marks.ByAssistant(before, after, [plate.Id])));
        // A name changed from one to another is a change, named on purpose or not.
        var renamed = Graph.Of(plate.WithName("a"), user);
        Assert.Equal([plate.Id], Marks.Marked(Marks.ByAssistant(Graph.Of(plate.WithName("b"), user), renamed)));
    }

    [Fact]
    public async Task Duplicate_suppress_and_move_of_several_are_each_one_step()
    {
        var (w, tools) = await Model();
        await tools.Duplicate("a, b", Token);
        Assert.Equal(["plate", "a", "b", "a2", "b2", "c", "parts"], Names(w));
        var g = w.State.Graph;
        Assert.Equal(new NodeReference(g.Nodes[3].Id), g.Nodes[4].Arguments["shape"]); // b2 works on a2

        await tools.Suppress("a2, b2", true, Token);
        Assert.True(w.State.Graph.Nodes[3].Suppressed && w.State.Graph.Nodes[4].Suppressed);
        await tools.Suppress("a2, b2", false, Token);
        Assert.False(w.State.Graph.Nodes[3].Suppressed || w.State.Graph.Nodes[4].Suppressed);

        // a2 and b2 side by side, down one: past c, which doesn't use them.
        var moved = await tools.Move("a2, b2", "down", Token);
        Assert.Contains("No input changed", moved, StringComparison.Ordinal);
        Assert.Equal(["plate", "a", "b", "c", "a2", "b2", "parts"], Names(w));

        // The reply says how many moved and which.
        Assert.StartsWith("Moved 2 nodes down, together, in one step: 5 (a2), 6 (b2).", moved, StringComparison.Ordinal);

        // Not side by side: refused, saying why.
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.Move("plate, c", "down", Token));
        Assert.Contains("aren't side by side", refused.Message, StringComparison.Ordinal);
    }
}
