using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>A constrained sketch as the view shows it (C20, part 2): geometry fixed, free or in conflict, constraint
/// symbols, dimension lines and values, and its state in words for the inspector.</summary>
public sealed class SketchViewTests
{
    // The constrained link example with its drawing changed, evaluated.
    private static async Task<(AppState State, NodeId Sketch)> Link(Func<string, string>? change = null)
    {
        var store = new PumpedStore();
        var graph = Examples.ConstrainedLink();
        var sketch = graph.Nodes[1];
        if (change is not null)
        {
            var drawing = ((TextValue)((Literal)sketch.Arguments["drawing"]).Value).Text;
            graph = graph.Replace(sketch.WithArgument("drawing", new Literal(new TextValue(change(drawing)))));
        }

        store.Dispatch(_ => Commands.Opened(graph, "link.swarf"));
        await store.Settle();
        return (store.State, sketch.Id);
    }

    [Fact]
    public async Task A_finished_sketch_is_all_fixed_with_its_symbols_and_its_dimensions_values()
    {
        var (s, id) = await Link();
        var view = Assert.IsType<SketchView>(SketchView.Of(s, id));
        Assert.Equal("Fully constrained.", view.State);
        Assert.All(view.Lines.Where(l => l.Kind is not SketchMark.Dimension), l => Assert.Equal(SketchMark.Fixed, l.Kind));
        var texts = view.Notes.Select(n => n.Text).ToList();
        Assert.Contains("centres 50", texts); // a dimension node's name and value
        Assert.Contains("radius 8", texts);
        Assert.Equal(4, texts.Count(t => t == "T")); // four tangents
        Assert.Equal(2, texts.Count(t => t == "=")); // equal: on both arcs
        Assert.Contains("H", texts);
        Assert.Contains("⚓", texts);
        Assert.All(view.Entities, e => Assert.Empty(e.Free));
    }

    [Fact]
    public async Task What_is_free_is_drawn_free_and_listed()
    {
        // By line, not by "…\n": checked out on Windows the example's lines end in "\r\n" (it passed only because the
        // preview over-counted the slot's freedoms, which Kerf 0.8.0 fixed).
        var (s, id) = await Link(d => string.Join('\n', d.Split('\n').Where(line => line.Trim() != "equal left right")));
        var view = Assert.IsType<SketchView>(SketchView.Of(s, id));
        Assert.StartsWith("1 degree of freedom left", view.State);
        Assert.Contains(view.Lines, l => l.Kind == SketchMark.Free);
        Assert.Contains(view.Entities, e => e.Id == "right" && e.Free.Count > 0);
    }

    [Fact]
    public async Task A_conflict_shows_where_the_solve_stopped_in_red_naming_the_constraints()
    {
        var (s, id) = await Link(d => d + "\nangle top bottom = 30°");
        Assert.IsType<ErrorValue>(s.ResultOf(id));
        var view = Assert.IsType<SketchView>(SketchView.Of(s, id));
        Assert.StartsWith("Not solved: ", view.State);
        Assert.All(view.Lines.Where(l => l.Kind is not SketchMark.Dimension and not SketchMark.Conflict), l => Assert.Fail($"{l.Kind} in a failed solve"));
        Assert.Contains(view.Constraints, c => c.Kind == SketchMark.Conflict);
    }

    [Fact]
    public async Task A_node_that_isnt_a_constrained_sketch_has_no_sketch_view()
    {
        var (s, _) = await Link();
        Assert.Null(SketchView.Of(s, s.Graph.Nodes[^1].Id));
    }
}
