using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A new Sweep fills from the sketch before it by what that sketch holds (C7, C11, 21 November 2026): a closed shape is a
/// profile, never a path, so it is the Sweep's Sketch and the Path is asked for; open curves are the Path, and the Sketch is
/// asked for; and what is asked for says what to do next, in the words on screen. A Loft, whose one input is a List of
/// sketches, says how to make that list.
/// </summary>
public sealed class NewSweepTests
{
    private static readonly Registry Registry = Registry.Default;

    private const string Disc = "circle round (0, 0) 3\n";

    private const string Bend = """
        line up (0, 0) (0, 30)
        arc turn (10, 30) (10, 40) (0, 30)
        coincident up.end turn.end
        """;

    private static async Task<(PumpedStore Store, Node Sketch, Node Sweep)> SweepAfter(string drawing)
    {
        var store = new PumpedStore();
        var sketch = SketchNodes.Create(drawing).WithName("drawn");
        store.Dispatch(_ => Commands.Opened(Graph.Of(sketch), "sweep.swarf"));
        store.Dispatch(s => Commands.AddNode(s with { Selected = sketch.Id }, Registry, "op.sweep"));
        await store.Settle();
        return (store, sketch, store.State.Graph.Nodes[^1]);
    }

    [Fact]
    public async Task A_sweep_after_a_closed_sketch_takes_it_as_its_profile_and_asks_for_its_path()
    {
        var (store, sketch, sweep) = await SweepAfter(Disc);
        Assert.Equal(new NodeReference(sketch.Id), sweep.Arguments["sketch"]);
        Assert.False(sweep.Arguments.ContainsKey("path"));

        var error = Assert.IsType<ErrorValue>(store.State.ResultOf(sweep.Id));
        Assert.Equal("Sweep needs Path.", error.Message);
        Assert.Equal("Draw the path the profile follows in a sketch of its own above the Sweep, as lines, arcs and splines that don't close into a shape " +
                     "(or add a Helix), then choose it as the Sweep's Path in the inspector.", error.Try);
    }

    [Fact]
    public async Task A_sweep_after_open_curves_takes_them_as_its_path_and_asks_for_its_profile()
    {
        var (store, sketch, sweep) = await SweepAfter(Bend);
        Assert.Equal(new NodeReference(sketch.Id), sweep.Arguments["path"]);
        Assert.False(sweep.Arguments.ContainsKey("sketch"));

        var error = Assert.IsType<ErrorValue>(store.State.ResultOf(sweep.Id));
        Assert.Equal("Sweep needs Sketch.", error.Message);
        Assert.StartsWith("Draw the profile to sweep, a closed shape, in a sketch of its own above the Sweep", error.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Given_both_a_sweep_after_a_closed_sketch_is_made()
    {
        // The advice followed: a path drawn in a sketch above, chosen as the Sweep's Path.
        var (store, sketch, sweep) = await SweepAfter(Disc);
        var path = SketchNodes.Create(Bend).WithName("path");
        store.Dispatch(s => Commands.Edit(s, s.Graph.InsertAfter(sketch.Id, path)));
        store.Dispatch(s => Commands.SetArgument(s, sweep.Id, "path", new NodeReference(path.Id)));
        await store.Settle();
        var made = store.State.ResultOf(sweep.Id);
        Assert.True(made is PartValue, (made as ErrorValue)?.Message + " " + (made as ErrorValue)?.Detail);
    }

    [Fact]
    public async Task A_loft_after_a_sketch_says_its_sections_are_a_list_and_how_to_make_one()
    {
        // A Loft takes a List of sketches, which a sketch alone isn't: "choose its Sections" would leave a newcomer stuck.
        var store = new PumpedStore();
        var sketch = SketchNodes.Create(Disc);
        store.Dispatch(_ => Commands.Opened(Graph.Of(sketch), "loft.swarf"));
        store.Dispatch(s => Commands.AddNode(s with { Selected = sketch.Id }, Registry, "op.loft"));
        await store.Settle();
        var error = Assert.IsType<ErrorValue>(store.State.ResultOf(store.State.Graph.Nodes[^1].Id));
        Assert.Equal("Loft needs Sections.", error.Message);
        Assert.StartsWith("Add a List (under Structure) above the Loft and put the sketches to loft through in its block", error.Try, StringComparison.Ordinal);
    }
}
