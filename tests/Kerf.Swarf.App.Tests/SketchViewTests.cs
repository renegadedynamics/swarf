using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>A sketch as the view shows it (C20, part 2): geometry fixed, free or in conflict, constraint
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
            var drawing = Core.Sketching.SketchNodes.Text(sketch).Text;
            graph = graph.Replace(Core.Sketching.SketchNodes.WithText(sketch, change(drawing)).Sketch!);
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
        Assert.Contains("Fix", texts);
        Assert.All(view.Entities, e => Assert.Empty(e.Free));
    }

    // To a line it is measured square to it, and was drawn slanting to the line's middle (25 December 2026).
    [Theory]
    [InlineData("distance p wall = 10 mm")] // beside the line
    [InlineData("distance wall p = 10 mm")] // the line named first
    [InlineData("distance far wall = 10 mm")] // past the line's end, which is carried on to it
    [InlineData("distance p y-axis = 10 mm")] // an axis, which has no end
    public async Task A_distance_to_a_line_is_drawn_square_to_it(string distance)
    {
        var store = new PumpedStore();
        var side = distance.Contains("far", StringComparison.Ordinal) ? 45 : distance.StartsWith("distance wall", StringComparison.Ordinal) ? -10 : 0;
        var made = Core.Sketching.SketchNodes.Add(Node.Create(Flow.Sketch, 1).WithBlocks(Block.Of(Core.Sketching.SketchNodes.Nodes)),
            ["line wall (0, -20) (0, 40)", "fix wall", $"point {(side == 45 ? "far" : "p")} (10, {side})", distance]).Sketch!;
        store.Dispatch(_ => Commands.Opened(Graph.Of(made), "square.swarf"));
        await store.Settle();
        var view = Assert.IsType<SketchView>(SketchView.Of(store.State, made.Id));
        var lines = view.Lines.Where(l => l.Kind == SketchMark.Dimension).Select(l => (l.From, l.To)).ToList();
        // The dimension's own line is level and as long as the distance, its two legs upright: none slants.
        Assert.Contains(lines, l => Math.Abs(l.From.Y - l.To.Y) < 1e-4 && Math.Abs(Math.Abs(l.From.X - l.To.X) - 10) < 1e-4);
        Assert.All(lines, l => Assert.True(Math.Abs(l.From.Y - l.To.Y) < 1e-4 || Math.Abs(l.From.X - l.To.X) < 1e-4, $"{l}"));
        // Past the line's end, the end is joined to the place across from the point.
        Assert.Equal(side == 45, lines.Any(l => Math.Abs(l.From.X) < 1e-4 && Math.Abs(l.To.X) < 1e-4 && Math.Abs(l.From.Y - 40) < 1e-4 && Math.Abs(l.To.Y - 45) < 1e-4));
        Assert.Contains(view.Notes, n => n.Text == "10");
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
