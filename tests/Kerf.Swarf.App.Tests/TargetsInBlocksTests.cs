using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The target a new node is given inside an if, a switch or a loop (C22; D3 of docs/format-4.md). Where what the node
/// works on comes from the block's owner, so does its target: a reference to the owner, meaning what the block works on
/// (From, or in a loop the running result). Pointing it at the From's node instead would join every pass of a loop to
/// the first pass's solid, and leave a branch's target behind when its From changes: wrong, and quiet.
/// </summary>
public sealed class TargetsInBlocksTests
{
    private static readonly Registry Registry = Registry.Default;

    private static NodeReference Ref(NodeId id) => new(id);

    private static async Task<AppState> Settled(AppState s)
    {
        var store = new PumpedStore();
        store.Dispatch(_ => s);
        await store.Settle();
        return store.State;
    }

    private static double Volume(AppState s, NodeId id) => Assert.IsType<PartValue>(s.ResultOf(id)).Part.Volume;

    // A 10 mm box, then a Repeat ×3 whose From is the box, with one node of an operation added into its empty body.
    private static (AppState State, NodeId Box, NodeId Loop, NodeId Added) InALoop(string operation)
    {
        var s = Commands.AddNode(AppState.Empty, Registry, "part.box");
        s = Commands.AddNode(s, Registry, Flow.Repeat);
        var (box, loop) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        Assert.Equal(Ref(box), s.Graph[loop].Arguments[Flow.From]);
        s = Sel.Ruled(Commands.AddInto(s, Registry, operation, loop, "body")); // its faces chosen, the top (D7 chooses none)
        return (s, box, loop, s.Graph[loop].Blocks[0].Nodes[0].Id);
    }

    [Theory]
    // Each pass adds 10 mm (an extrusion) or 2 mm (a thickening) to the top of the last pass's result: 1000 mm³ and three
    // slabs of 10 × 10, as main gives. Joined to the box instead, only the last slab stays, floating above it.
    [InlineData("op.extrude", 4000)]
    [InlineData("op.thicken", 1600)]
    public async Task In_a_loop_a_new_features_target_is_the_running_result_not_the_first_passs_solid(string operation, double volume)
    {
        var (s, box, loop, added) = InALoop(operation);
        var node = s.Graph[added];
        Assert.Equal(Ref(loop), Sel.Of(node, operation == "op.extrude" ? "profile" : "faces"));
        Assert.Equal(Ref(loop), node.Arguments["target"]); // the running result, as its faces are
        Assert.Equal("join", Assert.IsType<ChoiceValue>(((Literal)node.Arguments["result"]).Value).Choice);
        Assert.Null(s.Graph[box].Name); // nothing refers to the box from the body

        var settled = await Settled(s);
        Assert.Equal(volume, Volume(settled, loop), 6);
        // Each pass's selection is remembered as the run made it, which is noted, not warned (C14): no warning beside that.
        Assert.DoesNotContain(Assert.IsType<PartValue>(settled.ResultOf(loop)).Warnings, w => !w.Note);
    }

    [Theory]
    [InlineData("op.mirror")]
    [InlineData("op.pattern-line")]
    [InlineData("op.pattern-circle")]
    public void In_a_loop_a_copy_that_combines_is_joined_to_the_running_result(string operation)
    {
        var (s, _, loop, added) = InALoop(operation);
        Assert.Equal(Ref(loop), s.Graph[added].Arguments["shape"]);
        Assert.Equal(Ref(loop), s.Graph[added].Arguments["target"]);
    }

    // In a loop's body: a sketch, placed on the running result's top face. What is made from it (or drilled at its
    // points) has the running result for its target.
    private static (AppState State, NodeId Loop, NodeId Placed) PlacedInALoop()
    {
        var (s, _, loop, sketch) = InALoop(Flow.Sketch);
        s = Commands.AddInto(s, Registry, "sketch.place", loop, "body");
        var placed = s.Graph[loop].Blocks[0].Nodes[1].Id;
        Assert.Equal(Ref(sketch), s.Graph[placed].Arguments["sketch"]);
        s = Commands.SetArgument(s, placed, "plane", Selectors.Make(Selects.Faces, Selectors.Top, Ref(loop)));
        return (Commands.Select(s, placed), loop, placed);
    }

    [Theory]
    [InlineData("op.extrude", "target")]
    [InlineData("op.revolve", "target")]
    [InlineData("op.hole", "target")]
    public void In_a_loop_a_node_made_from_a_sketch_on_the_running_results_face_targets_the_running_result(string operation, string target)
    {
        var (s, loop, placed) = PlacedInALoop();
        s = Commands.AddInto(s, Registry, operation, loop, "body");
        var node = s.Graph[s.Selected!.Value];
        Assert.Equal(operation, node.Operation);
        Assert.Equal(Ref(placed), node.Arguments[operation switch { "op.extrude" => "profile", "op.hole" => "at", _ => "sketch" }]);
        Assert.Equal(Ref(loop), node.Arguments[target]);
    }

    [Fact]
    public void In_a_loop_a_sweeps_target_given_its_profile_is_the_running_result()
    {
        // A sweep's profile isn't its lead, so it is filled when given, as setting it fills a missing target.
        var (s, loop, placed) = PlacedInALoop();
        s = Commands.AddInto(s, Registry, "op.sweep", loop, "body");
        var sweep = s.Selected!.Value;
        s = Commands.SetArgument(s, sweep, "sketch", Ref(placed), Registry);
        Assert.Equal(Ref(loop), s.Graph[sweep].Arguments["target"]);
    }

    [Fact]
    public async Task In_an_ifs_branch_a_new_extrusions_target_is_the_if_and_follows_a_later_change_of_From()
    {
        var s = Commands.AddNode(AppState.Empty, Registry, "part.box");
        s = Commands.AddNode(s, Registry, "part.cylinder");
        s = Commands.AddNode(s, Registry, Flow.If);
        var (box, cylinder, test) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id, s.Graph.Nodes[2].Id);
        s = Commands.SetArgument(s, test, Flow.From, Ref(box));
        s = Sel.Ruled(Commands.AddInto(s, Registry, "op.extrude", test, "then")); // its faces chosen, the top (D7)
        var extrusion = s.Graph[test].Blocks[0].Nodes[0].Id;
        Assert.Equal(Ref(test), s.Graph[extrusion].Arguments["target"]); // what the if works on, not the box by name

        var settled = await Settled(s);
        Assert.Equal(1000 + 10 * 10 * 10, Volume(settled, extrusion), 6);

        // The if is given the cylinder to work on: the extrusion grows the cylinder's top and is joined to it.
        s = Commands.SetArgument(s, test, Flow.From, Ref(cylinder));
        settled = await Settled(s);
        var made = Volume(settled, cylinder);
        var radius = Math.Sqrt(made / (Math.PI * 10)); // the cylinder's own sizes, whatever its defaults
        Assert.Equal(made + Math.PI * radius * radius * 10, Volume(settled, extrusion), 6);
        Assert.Empty(Assert.IsType<PartValue>(settled.ResultOf(extrusion)).Warnings);
    }

    [Fact]
    public void A_target_further_down_a_loops_body_refers_to_the_loop_and_names_it()
    {
        // The second node in the body isn't joined to the loop by the rail, so its row must name the loop.
        var (s, _, loop, _) = InALoop("part.sphere");
        s = Commands.AddInto(s, Registry, "op.extrude", loop, "body");
        var extrusion = s.Graph[loop].Blocks[0].Nodes[1].Id;
        s = Commands.SetArgument(s, extrusion, "target", null);
        s = Commands.SetArgument(s, extrusion, "profile", Selectors.Make(Selects.Faces, Selectors.Top, Ref(loop)), Registry);
        Assert.Equal(Ref(loop), s.Graph[extrusion].Arguments["target"]);
        Assert.NotNull(s.Graph[loop].Name);
    }

    [Fact]
    public void A_target_is_left_for_the_maker_when_the_loop_has_no_From()
    {
        // With no From, what the loop works on isn't known to be a solid: never a guess.
        var s = Commands.AddNode(AppState.Empty, Registry, Flow.Repeat);
        var loop = s.Graph.Nodes[0].Id;
        Assert.False(s.Graph[loop].Arguments.ContainsKey(Flow.From));
        s = Commands.AddInto(s, Registry, "op.extrude", loop, "body");
        var node = s.Graph[loop].Blocks[0].Nodes[0];
        Assert.False(node.Arguments.ContainsKey("target"));
    }
}
