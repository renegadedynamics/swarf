using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>The assistants' move (F4 of docs/format-4.md): the plain move, which never changes an input; its reply says
/// so and lists what moved with it, and a move that can't keep every input is refused, saying to set it instead.</summary>
public sealed class MoveToolTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    [Fact]
    public async Task A_move_changes_no_input_and_says_what_came_with_it()
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "40 mm"), ("width", "30 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(above: .GroupBy(Axis.Z).Last())"), ("radius", "1 mm")), name: "rounded", cancellationToken: Token);
        await tools.Add("part.cylinder", Args(("diameter", "4 mm"), ("height", "20 mm")), name: "pin", cancellationToken: Token);
        var before = w.State.Graph;

        // The plate down: the fillet uses it, so it goes down with it, past the pin.
        var reply = await tools.Move("plate", "down", Token);
        Assert.Contains("No input changed. Moved with it: 3 (rounded).", reply);
        Assert.Equal(["pin", "plate", "rounded"], w.State.Graph.Nodes.Select(n => n.Name));
        Assert.Empty(References.Changed(before, w.State.Graph));

        // The fillet up: it brings the plate it rounds up with it, past the pin; and no further, saying why.
        var up = await tools.Move("rounded", "up", Token);
        Assert.Contains("Moved with it: 1 (plate).", up);
        Assert.Equal(["plate", "rounded", "pin"], w.State.Graph.Nodes.Select(n => n.Name));
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.Move("rounded", "up", Token));
        Assert.Contains("as high as what it uses", refused.Message);
    }

    [Fact]
    public async Task A_move_that_reorders_the_parameters_says_so_in_its_reply()
    {
        // The exported method takes the parameters in the graph's order: moving holes above length reorders its arguments.
        var w = new FileWorkspace(Examples.HolePlate());
        var reply = await new AssistantTools(w).Move("holes", "up", Token);
        Assert.Contains("The exported method's arguments are now holes, length.", reply);
    }

    [Fact]
    public async Task A_node_with_no_base_used_outside_refused_going_into_an_if_is_told_to_duplicate_it_or_set_its_user()
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("flow.if", Args(("condition", "true")), name: "test", cancellationToken: Token);
        await tools.Add("Box", Args(("length", "40 mm"), ("width", "30 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
        await tools.Add("op.move", Args(("shape", "@plate")), name: "user", cancellationToken: Token);
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.Move("plate", "in", Token));
        Assert.Contains("To have one inside, duplicate it and move the copy in; or first set what uses it to something else.", refused.Message);
    }
}
