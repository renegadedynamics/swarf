using Kerf.Geometry;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Every id in a sketch means one thing (C20, 21 November 2026): a constraint, a dimension, a removal, the assistants'
/// tools and a model edge find geometry by its id, so on every way geometry is added the id given is free among
/// everything the sketch has (its geometry, its constraints and its Numbers, ignoring case as the graph's names are), and a
/// file that already holds two of one name is loud, never solved as one of them.
/// </summary>
public sealed class SketchIdsTests
{
    private static Registry Registry => Registry.Default;

    private static async Task<(PumpedStore Store, NodeId Sketch)> Opened(Node sketch)
    {
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(sketch), "sketch.swarf"));
        await store.Settle();
        return (store, sketch.Id);
    }

    private static string Text(AppState s, NodeId sketch) => SketchNodes.Text(s.Graph[sketch]).Text;

    private static async Task DrawCircle(PumpedStore store, NodeId sketch, double x)
    {
        store.Dispatch(s => SketchCommands.Enter(s, sketch));
        await store.Settle();
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Circle));
        store.Dispatch(s => SketchCommands.Click(s, new Point2D(x, 0), tolerance: 1, snapping: false, adding: false));
        store.Dispatch(s => SketchCommands.Click(s, new Point2D(x + 3, 0), tolerance: 1, snapping: false, adding: false));
        await store.Settle();
    }

    private static async Task Draw(PumpedStore store, NodeId sketch, SketchTool tool, params (double X, double Y)[] clicks)
    {
        store.Dispatch(s => s.Sketching is null ? SketchCommands.Enter(s, sketch) : s);
        await store.Settle();
        store.Dispatch(s => SketchCommands.Tool(s, tool));
        foreach (var (x, y) in clicks)
        {
            store.Dispatch(s => SketchCommands.Click(s, new Point2D(x, y), tolerance: 0.5, snapping: false, adding: false));
            await store.Settle();
        }
    }

    private static List<string> Entities(AppState s, NodeId sketch) =>
        [.. Text(s, sketch).Split('\n').Select(l => l.Split(' ')).Where(w => w.Length > 1 && Core.Sketching.Drawing.Entities.Contains(w[0])).Select(w => w[1])];

    // A tool that makes several ids at once takes each free among everything the sketch has, not the first free and then
    // counting on into one it has (line2 free, line3 taken).
    [Theory]
    [InlineData("rectangle beside line1, line3 and line4", "line line1 (0, 0) (10, 0)\nline line3 (10, 10) (0, 10)\nline line4 (0, 10) (0, 0)\n")]
    [InlineData("rectangle beside a renamed Line2", "line Line2 (0, 0) (10, 0)\n")]
    public async Task A_rectangle_drawn_beside_ids_with_gaps_is_drawn_with_ids_all_free(string _, string drawing)
    {
        var (store, sketch) = await Opened(SketchNodes.Create(drawing));
        var before = Entities(store.State, sketch);
        await Draw(store, sketch, SketchTool.Rectangle, (20, 0), (30, 10));
        var after = Entities(store.State, sketch);
        Assert.Equal(before.Count + 4, after.Count);
        Assert.Equal(after.Count, after.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.False(store.State.Sketching!.Said?.Problem == true, store.State.Sketching.Said?.Text.ToString());
    }

    [Fact]
    public async Task A_polygon_beside_a_line2_is_drawn_with_six_free_ids()
    {
        var (store, sketch) = await Opened(SketchNodes.Create("line line2 (0, 0) (10, 0)\n"));
        await Draw(store, sketch, SketchTool.Polygon, (30, 0), (35, 0));
        var after = Entities(store.State, sketch);
        Assert.Equal(7, after.Count(id => id.StartsWith("line", StringComparison.Ordinal)));
        Assert.Equal(after.Count, after.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task Mirroring_line2_and_line3_gives_copies_with_free_ids()
    {
        var (store, sketch) = await Opened(SketchNodes.Create("line axis (0, -20) (0, 20) construction\nfix axis\nline line2 (5, 0) (15, 5)\nline line3 (5, 10) (15, 15)\n"));
        store.Dispatch(s => SketchCommands.Enter(s, sketch));
        await store.Settle();
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["line2", "line3"]));
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Mirror));
        store.Dispatch(s => SketchCommands.Click(s, new Point2D(0, 15), tolerance: 1, snapping: true, adding: false));
        await store.Settle();
        Assert.False(store.State.Sketching!.Said?.Problem == true, store.State.Sketching.Said?.Text.ToString());
        var after = Entities(store.State, sketch);
        Assert.Equal(5, after.Count);
        Assert.Equal(5, after.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task A_shape_the_sketch_wont_take_is_said_never_dropped_in_silence()
    {
        // A file whose sketch has a point called origin (the sketch's own origin's name): nothing can be added to it until it's
        // renamed, and a line drawn there says so, where it once vanished without a word.
        var made = SketchNodes.Create("point p (5, 5)\n");
        var sketch = made.WithBlocks(Block.Of(SketchNodes.Nodes, [SketchNodes.NodesOf(made)[0].WithName("origin")]));
        var (store, id) = await Opened(sketch);
        await Draw(store, id, SketchTool.Line, (0, 0), (10, 0));
        Assert.Single(SketchNodes.NodesOf(store.State.Graph[id]));
        var said = store.State.Sketching!.Said;
        Assert.NotNull(said);
        Assert.True(said.Problem);
        Assert.StartsWith("Nothing was drawn: Something in the sketch is called origin", said.Text.ToString(), StringComparison.Ordinal);
        Assert.EndsWith(". The sketch is as it was.", said.Text.ToString(), StringComparison.Ordinal); // the cause says what to do; undo wouldn't help
    }

    [Fact]
    public async Task A_join_the_sketch_wont_take_when_a_point_is_dropped_is_said_and_the_move_kept()
    {
        // An end grabbed and dragged onto the other line's start, where letting go would join it; meanwhile the sketch comes to
        // hold a point called origin (a file read in its place, as a test makes it: no command of Swarf's names one so), which
        // takes nothing new until renamed. The move is made; the join that isn't is said, where it was once dropped in silence.
        var (store, id) = await Opened(SketchNodes.Create("point p (50, 50)\nline a (0, 0) (10, 0)\nline b (20, 0) (30, 0)\n"));
        store.Dispatch(s => SketchCommands.Enter(s, id));
        await store.Settle();
        var grab = Assert.IsType<SketchGrab>(SketchCommands.Grab(store.State, new Point2D(10, 0), tolerance: 0.5));
        Assert.Equal(["a.end"], grab.Points);
        grab = SketchCommands.DragTo(grab, new Point2D(19.9, 0));

        store.Dispatch(s =>
        {
            var sketch = s.Graph[id];
            var nodes = SketchNodes.NodesOf(sketch);
            var renamed = sketch.WithBlocks(Block.Of(SketchNodes.Nodes, [.. nodes.Select(n => n.Name == "p" ? n.WithName("origin") : n)]));
            return s with { Graph = s.Graph.Replace(renamed) };
        });
        await store.Settle();
        store.Dispatch(s => SketchCommands.Drop(s, grab, new Point2D(19.9, 0), tolerance: 0.5, snapping: true));
        await store.Settle();

        Assert.Contains("line a (0, 0) (19.9, 0)", Text(store.State, id), StringComparison.Ordinal); // moved
        Assert.DoesNotContain("coincident", Text(store.State, id), StringComparison.Ordinal); // not joined
        var said = store.State.Sketching!.Said;
        Assert.NotNull(said);
        Assert.True(said.Problem);
        Assert.StartsWith("Moved, but not joined: Something in the sketch is called origin", said.Text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_circle_from_the_palette_beside_a_drawn_circle1_never_takes_its_id_and_removing_circle1_removes_the_drawn_one()
    {
        var (store, sketch) = await Opened(SketchNodes.Create("circle circle1 (0, 0) 5\n"));
        store.Dispatch(s => Commands.AddInto(s, Registry, "geometry.circle", sketch, SketchNodes.Nodes));
        var palette = store.State.Selected!.Value;
        store.Dispatch(s => Commands.SetArgument(s, palette, "center", new Literal(new VectorValue(20, 0, 0))));
        await store.Settle();

        // The palette's circle has no name, so its drawing calls it by its node (circle_…): never circle1.
        var ids = SketchText.Ids(store.State.Graph, store.State.Graph[sketch]);
        Assert.Equal(2, ids.Count);
        Assert.NotEqual(ids["circle1"], palette);

        store.Dispatch(s => SketchCommands.Enter(s, sketch));
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["circle1"]));
        store.Dispatch(s => SketchCommands.Delete(s, Registry));
        var left = SketchNodes.NodesOf(store.State.Graph[sketch]).Single(SketchNodes.IsGeometry);
        Assert.Equal(palette, left.Id);
    }

    [Fact]
    public async Task A_drawn_circle_never_takes_the_name_of_a_number_in_the_sketch()
    {
        // A Number of the sketch called circle1 shares the sketch's names (C7): before, the text knew nothing of it, and the
        // circle drawn next was called circle1 too.
        var (store, sketch) = await Opened(SketchNodes.Create(""));
        store.Dispatch(s => Commands.AddInto(s, Registry, "value.number", sketch, SketchNodes.Nodes));
        var number = store.State.Selected!.Value;
        store.Dispatch(s => Commands.Rename(s, number, "circle1"));
        Assert.Equal("circle1", store.State.Graph[number].Name);

        await DrawCircle(store, sketch, 0);

        Assert.Contains("circle circle2 (0, 0) 3", Text(store.State, sketch));
        Assert.Null(store.State.ResultOf(sketch) as ErrorValue);
    }

    [Fact]
    public async Task A_drawn_circle_is_never_named_as_another_is_but_for_its_case()
    {
        var (store, sketch) = await Opened(SketchNodes.Create("circle Circle1 (0, 0) 5\n"));
        await DrawCircle(store, sketch, 20);
        Assert.Contains("circle circle2 (20, 0) 3", Text(store.State, sketch));
    }

    [Fact]
    public void Lines_added_to_a_sketch_are_refused_a_name_it_has_already_whatever_its_case_or_kind()
    {
        var sketch = SketchNodes.Create("circle Circle1 (0, 0) 5\n");
        Assert.Contains("already a point, line, circle, arc, ellipse or spline called Circle1", SketchNodes.Add(sketch, ["circle circle1 (9, 0) 2"]).Problem, StringComparison.Ordinal);

        // A Number of the sketch is called width: a line can't be too, since `length bottom = width` would mean either.
        var number = Node.Create("value.number", 1, ("value", new Literal(new NumberValue(40, Dimension.Length)))).WithName("width");
        var withNumber = sketch.WithBlocks(Block.Of(SketchNodes.Nodes, [number, .. SketchNodes.NodesOf(sketch)]));
        Assert.Contains("already something in the sketch called width", SketchNodes.Add(withNumber, ["line width (0, 0) (1, 0)"]).Problem, StringComparison.Ordinal);
        Assert.Contains("already something in the sketch called width", SketchNodes.WithText(withNumber, "line width (0, 0) (1, 0)").Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_node_cant_be_renamed_to_the_name_an_unnamed_one_goes_by_in_the_drawing()
    {
        var (store, sketch) = await Opened(SketchNodes.Create("circle circle1 (0, 0) 5\n"));
        store.Dispatch(s => Commands.AddInto(s, Registry, "geometry.circle", sketch, SketchNodes.Nodes));
        var palette = store.State.Selected!.Value;
        var drawn = SketchNodes.NodesOf(store.State.Graph[sketch]).Single(n => n.Name == "circle1").Id;
        var called = SketchNodes.Names(store.State.Graph[sketch])[palette];

        Assert.Contains("goes by in its drawing", Commands.CheckName(store.State.Graph, drawn, called), StringComparison.Ordinal);
        store.Dispatch(s => Commands.Rename(s, drawn, called.ToUpperInvariant()));
        Assert.Equal("circle1", store.State.Graph[drawn].Name);
    }

    [Fact]
    public async Task A_file_with_two_circles_of_one_name_is_the_sketchs_error_and_neither_is_removed_by_that_name()
    {
        // Swarf never gives two things one name, but a file can hold them (written by hand, or by another program).
        var made = SketchNodes.Create("circle a (0, 0) 5\ncircle b (20, 0) 5\n");
        var nodes = SketchNodes.NodesOf(made);
        var second = nodes[1].WithName("a");
        var sketch = made.WithBlocks(Block.Of(SketchNodes.Nodes, [nodes[0], second]));
        var (store, id) = await Opened(sketch);

        var error = Assert.IsType<ErrorValue>(store.State.ResultOf(id));
        Assert.Equal("swarf.drawing", error.Code);
        Assert.Contains("Two things in the sketch are called a, so what refers to that name could mean either", error.Message, StringComparison.Ordinal);
        Assert.Contains("rename one of them in the graph", error.Message, StringComparison.Ordinal);
        Assert.Equal(second.Id, Assert.IsType<ErrorValue>(store.State.ResultOf(second.Id)).Cause);

        store.Dispatch(s => SketchCommands.Enter(s, id));
        store.Dispatch(s => s.Sketching is { } m ? SketchCommands.Selecting(s, m, ["a"]) : s);
        store.Dispatch(s => SketchCommands.Delete(s, Registry));
        Assert.Equal(2, SketchNodes.NodesOf(store.State.Graph[id]).Count);
        Assert.Contains("Nothing was deleted: two things in the sketch are called a,", store.State.Sketching?.Said?.Text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_with_names_that_differ_only_by_case_solves_as_it_did_and_each_is_found_by_its_own()
    {
        // The graph accepts two nodes whose names differ only by case (its reader and its checks refuse neither), so a sketch
        // read from a file does too: Kerf's ids are exact, and the sketch solves as before this check. Swarf itself never
        // makes such a pair, nor renames to one.
        var made = SketchNodes.Create("circle c1 (0, 0) 5\ncircle other (20, 0) 5\n");
        var nodes = SketchNodes.NodesOf(made);
        var sketch = made.WithBlocks(Block.Of(SketchNodes.Nodes, [nodes[0], nodes[1].WithName("C1")]));
        var (store, id) = await Opened(sketch);
        Assert.Equal(2, Assert.IsType<SketchValue>(store.State.ResultOf(id)).Sketch.Faces().Count);

        store.Dispatch(s => SketchCommands.Enter(s, id));
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["C1"]));
        store.Dispatch(s => SketchCommands.Delete(s, Registry));
        Assert.Equal("c1", Assert.Single(SketchNodes.NodesOf(store.State.Graph[id])).Name);
    }
}
