using Kerf.Modeling;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// The assistants' add, delete and duplicate (D2 and D19 of docs/format-4.md; pull request F3b). They do what the app
/// does, without a question, and the reply is where it is said: `add` lists every input that now uses the new node,
/// `delete` every input changed or left missing, and both what an owner now gives and what nothing uses.
/// </summary>
public sealed class AddDeleteDuplicateToolTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    private static (FileWorkspace Workspace, AssistantTools Tools) Empty()
    {
        var w = new FileWorkspace(Graph.Empty);
        return (w, new AssistantTools(w));
    }

    private static Node Named(FileWorkspace w, string name) => w.State.Graph.EveryNode().Single(n => n.Name == name);

    private static NodeReference Ref(FileWorkspace w, string name) => new(Named(w, name).Id);

    // The shape a fillet works on: the one its edges are selected of (D4), the only reference it has to it.
    private static Argument RoundedOf(FileWorkspace w) => Assert.IsType<Selector>(Named(w, "rounded").Arguments["edges"]).Of;

    // plate, rounded (a fillet of plate).
    private static async Task<(FileWorkspace Workspace, AssistantTools Tools)> PlateAndFillet()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "40 mm"), ("width", "30 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(above: .GroupBy(Axis.Z).Last())"), ("radius", "1 mm")), name: "rounded", cancellationToken: Token);
        return (w, tools);
    }

    [Fact]
    public async Task Add_says_every_input_that_now_uses_the_new_node()
    {
        var (w, tools) = await PlateAndFillet();

        // A cylinder under the plate: no base, so nothing changes, and the reply says nothing uses it.
        var cylinder = await tools.Add("part.cylinder", Args(("diameter", "6 mm"), ("height", "20 mm")), after: "plate", name: "pin", cancellationToken: Token);
        Assert.Contains("Nothing uses 2 (pin).", cylinder, StringComparison.Ordinal);
        Assert.DoesNotContain("Now using something different", cylinder, StringComparison.Ordinal);
        Assert.Equal(Ref(w, "plate"), RoundedOf(w));

        // A Cut after it, with nothing given: the pin is its tool, the plate its target, and it takes the plate's place
        // for the fillet below. The reply lists each input, with what it was and is.
        var cut = await tools.Add("op.cut", after: "pin", name: "bored", cancellationToken: Token);
        Assert.Equal(Ref(w, "pin"), Named(w, "bored").Arguments["tool"]);
        Assert.Equal(Ref(w, "plate"), Named(w, "bored").Arguments["target"]);
        Assert.Equal(Ref(w, "bored"), RoundedOf(w));
        Assert.False(Named(w, "rounded").Arguments.ContainsKey("shape")); // one input, which can't part from its edges
        Assert.Contains("Now using something different (1 input): 4 (rounded)'s edges was edges(@plate: .GroupBy(Axis.Z).Last()), " +
                        "is edges(@bored: .GroupBy(Axis.Z).Last()). Set back any you meant to keep.", cut, StringComparison.Ordinal);
        // The fillet's top edges now take in the rim of the hole, which they didn't when the selector was made: loud
        // (D6; worked case 3 of docs/format-4.md), where before F5 a selector the tools made remembered nothing.
        Assert.Contains("0 errors, 1 warning", cut, StringComparison.Ordinal);
        Assert.Contains("WARNING at 4 (rounded): Edges: This selector now selects 5 edges instead of 4", await tools.Check(Token), StringComparison.Ordinal);

        // One undo step, the re-pointing with the add.
        w.Apply(Commands.Undo);
        Assert.Equal(["plate", "pin", "rounded"], w.State.Graph.Nodes.Select(n => n.Name));
        Assert.Equal(Ref(w, "plate"), RoundedOf(w));
    }

    [Fact]
    public async Task Add_takes_the_place_of_the_base_it_is_given_not_the_one_a_new_node_would_guess()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", name: "a", cancellationToken: Token);
        await tools.Add("Box", name: "b", cancellationToken: Token);
        await tools.Add("op.move", Args(("shape", "@a")), name: "usesA", cancellationToken: Token);
        await tools.Add("op.move", Args(("shape", "@b")), name: "usesB", cancellationToken: Token);

        // After b, but of a: it is a's place it takes below, and b's users are left alone.
        var said = await tools.Add("op.rotate", Args(("shape", "@a")), after: "b", name: "turned", cancellationToken: Token);
        Assert.Equal(Ref(w, "turned"), Named(w, "usesA").Arguments["shape"]);
        Assert.Equal(Ref(w, "b"), Named(w, "usesB").Arguments["shape"]);
        Assert.Contains("Now using something different (1 input): 4 (usesA)'s shape was a, is turned.", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_cut_given_only_its_tool_takes_the_nearest_solid_above_it_that_the_tool_wasnt_made_from()
    {
        // The tool made first, then the body, then the Cut, with only the tool said: the target is the body above the
        // Cut, not something above the tool (D2, rule 2, for a tool given from further up).
        var (w, tools) = Empty();
        await tools.Add("part.cylinder", Args(("diameter", "6 mm"), ("height", "20 mm")), name: "pin", cancellationToken: Token);
        await tools.Add("op.move", Args(("by", "(5 mm, 0 mm, 0 mm)")), name: "placed", cancellationToken: Token);
        await tools.Add("Box", Args(("length", "40 mm"), ("width", "30 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
        var cut = await tools.Add("op.cut", Args(("tool", "@placed")), name: "bored", cancellationToken: Token);
        Assert.Equal(Ref(w, "placed"), Named(w, "bored").Arguments["tool"]);
        Assert.Equal(Ref(w, "plate"), Named(w, "bored").Arguments["target"]);
        Assert.Contains("No errors or warnings", cut, StringComparison.Ordinal);

        // Given only its target, the node before is its tool; unless that is the target, which is never cut from itself.
        await tools.Add("part.cylinder", Args(("diameter", "4 mm"), ("height", "20 mm")), name: "second", cancellationToken: Token);
        await tools.Add("op.cut", Args(("target", "@bored")), name: "again", cancellationToken: Token);
        Assert.Equal(Ref(w, "second"), Named(w, "again").Arguments["tool"]);
        var self = await tools.Add("op.cut", Args(("target", "@again")), name: "alone", cancellationToken: Token);
        Assert.False(Named(w, "alone").Arguments.ContainsKey("tool"));
        Assert.Contains("Cut needs Tool.", self, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_cut_given_a_tool_from_further_up_is_never_cut_from_a_later_version_of_that_tool()
    {
        // plate, pin, moved (a Move of pin); add a Cut of the pin: it cuts the pin from the plate, never from a moved
        // copy of the pin itself (the review of F3b).
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "40 mm"), ("width", "30 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
        await tools.Add("part.cylinder", Args(("diameter", "6 mm"), ("height", "20 mm")), name: "pin", cancellationToken: Token);
        await tools.Add("op.move", Args(("shape", "@pin"), ("by", "(5 mm, 0 mm, 0 mm)")), name: "moved", cancellationToken: Token);
        var said = await tools.Add("op.cut", Args(("tool", "@pin")), name: "bored", cancellationToken: Token);
        Assert.Equal(Ref(w, "plate"), Named(w, "bored").Arguments["target"]);
        Assert.Contains("Cut: target plate, tool pin", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_functions_input_that_isnt_there_is_refused_and_the_graph_still_saves()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", name: "plate", cancellationToken: Token);
        var before = w.State.Graph;
        var outside = await Assert.ThrowsAsync<AssistException>(() => tools.Set("plate", Args(("width", "input(nope)")), Token));
        Assert.Contains("isn't in one", outside.Message, StringComparison.Ordinal);
        Assert.Same(before, w.State.Graph);

        tools.NewFunction("hole", ["shape:solid", "radius:length=3 mm"]);
        var wrong = await Assert.ThrowsAsync<AssistException>(() => tools.Add("part.cylinder", Args(("diameter", "input(depth)")), into: "hole:", cancellationToken: Token));
        Assert.Equal("input(depth): hole has no input called depth; its inputs are shape, radius.", wrong.Message);
        GraphFile.Read(GraphFile.Write(w.State.Graph));
    }

    [Fact]
    public async Task Add_into_a_block_says_what_its_owner_now_gives()
    {
        var (w, tools) = await PlateAndFillet();
        await tools.Add("flow.repeat", Args(("count", "2")), name: "twice", cancellationToken: Token);
        var said = await tools.Add("op.move", Args(("by", "(1 mm, 0 mm, 0 mm)")), into: "twice.body", name: "nudged", cancellationToken: Token);
        Assert.Equal(Ref(w, "twice"), Named(w, "nudged").Arguments["shape"]); // the loop, from inside it: its running result
        Assert.Contains("Each pass of twice now gives nudged.", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Delete_asks_nothing_and_lists_every_input_changed_or_left_missing()
    {
        var (w, tools) = await PlateAndFillet();
        await tools.Add("part.cylinder", Args(("diameter", "6 mm"), ("height", "20 mm")), after: "plate", name: "pin", cancellationToken: Token);
        await tools.Add("op.cut", after: "pin", name: "bored", cancellationToken: Token);
        await tools.Add("value.number", Args(("value", "5 mm")), after: "plate", name: "size", cancellationToken: Token);
        await tools.Set("pin", Args(("diameter", "@size")), Token);

        // The Cut: the fillet is handed its target, the plate; and nothing uses the pin any more.
        var deleted = await tools.Delete("bored", Token);
        Assert.StartsWith("Deleted 4 bored", deleted, StringComparison.Ordinal);
        Assert.Equal(Ref(w, "plate"), RoundedOf(w));
        Assert.Contains("Now using something different (1 input), in place of bored: 4 (rounded)'s edges is edges(@plate: .GroupBy(Axis.Z).Last()).",
            deleted, StringComparison.Ordinal);
        Assert.Contains("Nothing uses 3 (pin).", deleted, StringComparison.Ordinal);
        Assert.Contains("No errors or warnings", deleted, StringComparison.Ordinal);

        // The number the pin's diameter used: nothing to hand on, so the input is left missing, saying what it was, and the
        // reply says so, with the error it makes. Never the cylinder's default diameter.
        var gone = await tools.Delete("size", Token);
        Assert.Equal(new Missing("size", "size"), Named(w, "pin").Arguments["diameter"]);
        Assert.Contains("Left missing (1 input): 2 (pin)'s diameter was size. Each says what it needs: set it to something else.", gone, StringComparison.Ordinal);
        Assert.Contains("1 error", gone, StringComparison.Ordinal);
        var check = await tools.Check(Token);
        Assert.Contains("ERROR at 2 (pin): Diameter needs a length: size was deleted. (swarf.missing-input)", check, StringComparison.Ordinal);
        // Said once: what it was is the node that went, so "It was size" would only repeat it.
        Assert.Contains("Try: Give Diameter something else, or undo the delete.", check, StringComparison.Ordinal);
        Assert.DoesNotContain("It was size", check, StringComparison.Ordinal);
        Assert.Contains("2 pin [yours, not yet looked over]: Cylinder: (missing: was size), 20 mm", await tools.Show(Token), StringComparison.Ordinal);

        // The file it leaves opens: nothing in it refers to a node that isn't there.
        GraphFile.Read(GraphFile.Write(w.State.Graph));
    }

    [Fact]
    public async Task Delete_of_a_blocks_last_node_says_what_the_owner_now_gives()
    {
        var (_, tools) = await PlateAndFillet();
        await tools.Add("flow.if", Args(("condition", "yes")), name: "choice", cancellationToken: Token);
        await tools.Add("op.move", Args(("by", "(1 mm, 0 mm, 0 mm)")), into: "choice.then", name: "nudged", cancellationToken: Token);
        var deleted = await tools.Delete("nudged", Token);
        Assert.Contains("Choice's then branch now gives what choice is given (rounded).", deleted, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Duplicate_copies_a_node_below_it_with_nothing_using_the_copy()
    {
        var (w, tools) = await PlateAndFillet();
        await tools.Add("op.move", Args(("by", "(1 mm, 0 mm, 0 mm)")), name: "moved", cancellationToken: Token);
        w.Apply(Commands.AcceptAll);

        var said = await tools.Duplicate("rounded", Token);
        Assert.Equal(["plate", "rounded", "rounded2", "moved"], w.State.Graph.Nodes.Select(n => n.Name));
        Assert.StartsWith("Duplicated, as 3 rounded2 [yours, not yet looked over]: Fillet: edges(@plate: .GroupBy(Axis.Z).Last()), 1 mm", said, StringComparison.Ordinal);
        Assert.Contains("Nothing uses 3 (rounded2).", said, StringComparison.Ordinal);
        Assert.Equal(Ref(w, "rounded"), Named(w, "moved").Arguments["shape"]); // nothing takes the copy
        Assert.True(Named(w, "rounded2").ByAssistant);  // the assistant's own, to be looked over
        Assert.False(Named(w, "rounded").ByAssistant);  // the original is as it was

        // The copy isn't selected in the maker's app: an assistant's edit leaves the selection alone.
        Assert.NotEqual(Named(w, "rounded2").Id, w.State.Selected);
        w.Apply(Commands.Undo);
        Assert.Equal(["plate", "rounded", "moved"], w.State.Graph.Nodes.Select(n => n.Name));
    }

    [Fact]
    public async Task On_a_graph_holding_an_id_twice_an_edit_is_refused_as_a_fault_in_swarf()
    {
        // No file holds one id twice, but code can build such a graph: the tools refuse plainly, never throw or loop.
        var box = Node.Create("part.box", 1).WithName("plate");
        var step = Node.Create("op.move", 1, ("shape", new NodeReference(box.Id))).WithName("moved");
        var group = Node.Create(Core.Operations.Flow.Group, 1).WithName("parts").WithBlocks(Block.Of("nodes", step with { Name = "copy" }));
        var w = new FileWorkspace(Graph.Of(group, box, step));
        var tools = new AssistantTools(w);
        var before = w.State.Graph;
        foreach (var call in new Func<Task<string>>[]
                 {
                     () => tools.Set("plate", Args(("length", "30 mm")), Token),
                     () => tools.Move("plate", "up", Token),
                     () => tools.Delete("plate", Token),
                 })
        {
            var refused = await Assert.ThrowsAsync<AssistException>(call);
            Assert.Contains("holds two nodes with one id", refused.Message, StringComparison.Ordinal);
            Assert.Contains("fault in Swarf", refused.Message, StringComparison.Ordinal);
            Assert.Same(before, w.State.Graph);
        }
    }
}
