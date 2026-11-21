using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Deleting in sketch mode asks as deleting in the graph does (D2 of docs/format-4.md; C15): what goes is worked out as
/// one delete before it is done (SketchCommands.DeletionOf), so where something else uses it (a Number a dimension takes,
/// a named dimension another dimension uses) the maker is asked, and what used it is left missing, never referring to
/// nothing; where nothing does, it goes at once.
/// </summary>
public sealed class SketchDeletingTests
{
    private static readonly Registry Registry = Registry.Default;

    // A rectangle whose bottom is as long as the Number width, and a named dimension (size) that the left's length uses.
    internal const string Rectangle = """
        line bottom (0, 0) (40, 0)
        line right (40, 0) (40, 20)
        line top (40, 20) (0, 20)
        line left (0, 20) (0, 0)
        coincident bottom.end right.start
        coincident right.end top.start
        coincident top.end left.start
        coincident left.end bottom.start
        horizontal bottom
        horizontal top
        vertical left
        vertical right
        fix bottom.start
        size: length bottom = width
        length left = size
        length top
        """;

    internal static Node Sketch() =>
        SketchNodes.Create(Rectangle, Node.Create("value.number", 1, ("value", new Literal(new NumberValue(40, Dimension.Length)))).WithName("width"));

    private static async Task<PumpedStore> Sketching()
    {
        var store = new PumpedStore();
        var node = Sketch();
        store.Dispatch(_ => Commands.Opened(Graph.Of(node), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        await store.Settle();
        return store;
    }

    private static Node Sketch(AppState s) => s.Graph.Nodes[0];

    private static Node? Named(AppState s, string name) => SketchNodes.NodesOf(Sketch(s)).FirstOrDefault(n => n.Name == name);

    // A dimension, by how its line in the drawing starts: its id in the sketch (Kerf's), and its node.
    private static (string Id, NodeId Node) DimensionOf(AppState s, string starts)
    {
        var id = SketchView.Of(s, Sketch(s).Id)!.Constraints.Single(c => c.Line.StartsWith(starts, StringComparison.Ordinal)).Id;
        return (id, SketchText.Ids(s.Graph, Sketch(s))[id]);
    }

    [Fact]
    public async Task A_Number_a_dimension_uses_is_asked_about_and_left_missing_where_it_was()
    {
        var store = await Sketching();
        var width = Named(store.State, "width")!.Id;
        store.Dispatch(s => Commands.Select(s, width)); // selected in the graph: nothing is selected in the sketch
        Assert.Empty(store.State.Sketching!.Selected);

        var plan = SketchCommands.DeletionOf(store.State, Registry);
        Assert.NotNull(plan);
        Assert.True(plan.Asks);
        Assert.Equal("Delete width? size's value will be missing.", Deleting.Question(store.State.Graph, Registry, plan));

        var undos = store.State.History.Undo.Count;
        store.Dispatch(s => SketchCommands.Delete(s, Registry));
        await store.Settle();
        Assert.Null(Named(store.State, "width"));
        Assert.IsType<Missing>(Named(store.State, "size")!.Arguments["value"]);
        Assert.Equal(undos + 1, store.State.History.Undo.Count);
        Assert.NotNull(store.State.Sketching); // still drawing
        Assert.NotNull(store.State.Told); // what it changed, said as a delete's
    }

    [Fact]
    public async Task A_named_dimension_another_uses_is_asked_about_and_deleting_it_is_no_fault()
    {
        var store = await Sketching();
        var size = DimensionOf(store.State, "length bottom");
        var left = DimensionOf(store.State, "length left");
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, [size.Id]));
        var plan = SketchCommands.DeletionOf(store.State, Registry)!;
        Assert.True(plan.Asks);
        Assert.Contains(plan.Told.Missing, m => m.Node == left.Node);

        store.Dispatch(s => SketchCommands.Apply(s, Registry, "delete")); // as the bar's Delete does, once agreed
        await store.Settle();
        Assert.Null(store.State.Graph.Find(size.Node));
        Assert.IsType<Missing>(store.State.Graph[left.Node].Arguments["value"]);
        Assert.Empty(store.State.Sketching!.Selected);
    }

    [Fact]
    public async Task What_nothing_else_uses_goes_without_a_question()
    {
        var store = await Sketching();
        var top = DimensionOf(store.State, "length top");
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, [top.Id]));
        var plan = SketchCommands.DeletionOf(store.State, Registry)!;
        Assert.False(plan.Asks);
        store.Dispatch(s => SketchCommands.Delete(s, Registry));
        await store.Settle();
        Assert.Null(store.State.Graph.Find(top.Node));
    }

    [Fact]
    public async Task An_entity_goes_with_what_holds_it_and_is_asked_about_where_its_dimension_is_used()
    {
        var store = await Sketching();
        var left = DimensionOf(store.State, "length left");
        var bottom = Named(store.State, "bottom")!;
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["bottom.end"])); // a point: its entity goes
        var plan = SketchCommands.DeletionOf(store.State, Registry)!;
        Assert.True(plan.Asks); // size goes with bottom, and the left's length uses it
        Assert.Equal([left.Node], plan.Told.Missing.Select(m => m.Node));
        // What the maker did, and what follows, in the sketch's words: never "the 6 selected", never "node 1, nodes 16".
        Assert.Equal("Delete bottom (the line the point bottom.end is on), with the 5 constraints and dimensions on it? The length of left's value will be missing.",
            Deleting.Question(store.State.Graph, Registry, plan));

        store.Dispatch(s => SketchCommands.Delete(s, Registry));
        await store.Settle();
        // The line and every constraint on it gone, the rest kept; the left's length left missing, which the sketch says.
        var nodes = SketchNodes.NodesOf(Sketch(store.State));
        Assert.Null(Named(store.State, "bottom"));
        Assert.NotNull(Named(store.State, "right"));
        Assert.DoesNotContain(nodes, n => n.Arguments.Values.Any(a => a is NodeReference r && r.Node == bottom.Id || a is PathReference { Root: NodeReference p } && p.Node == bottom.Id));
        Assert.IsType<Missing>(store.State.Graph[left.Node].Arguments["value"]);
        // The sketch says what is missing by the name the question used, never in general terms.
        var problem = (store.State.ResultOf(Sketch(store.State).Id) as ErrorValue)?.Message ?? "";
        Assert.True(problem.Contains("The length of left: Value needs a length: size was deleted.", StringComparison.Ordinal), problem);
        Assert.Contains("The length of left's value is missing", SketchNodes.Text(Sketch(store.State)).Problem, StringComparison.Ordinal);
    }

    /// <summary>The review's second case: a Number two unnamed dimensions use. Each is named by what it measures, and the
    /// sketch's problem afterwards names the one left missing the same way.</summary>
    [Fact]
    public async Task Each_dimension_left_missing_is_named_by_what_it_measures()
    {
        var store = new PumpedStore();
        var width = Node.Create("value.number", 1, ("value", new Literal(new NumberValue(40, Dimension.Length)))).WithName("width");
        var node = SketchNodes.Create(Rectangle.Replace("size: length bottom = width", "length bottom = width", StringComparison.Ordinal)
            .Replace("length left = size", "length left = 20 mm", StringComparison.Ordinal).Replace("length top", "length top = width", StringComparison.Ordinal), width);
        store.Dispatch(_ => Commands.Opened(Graph.Of(node), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        await store.Settle();
        store.Dispatch(s => Commands.Select(s, Named(s, "width")!.Id));
        var plan = SketchCommands.DeletionOf(store.State, Registry)!;
        Assert.Equal("Delete width? The length of bottom's value will be missing; the length of top's value will be missing.",
            Deleting.Question(store.State.Graph, Registry, plan));

        store.Dispatch(s => SketchCommands.Delete(s, Registry));
        await store.Settle();
        var problems = string.Join(" | ", SketchNodes.NodesOf(Sketch(store.State)).Select(n => store.State.ResultOf(n.Id)).OfType<ErrorValue>().Select(e => e.Message)
            .Append((store.State.ResultOf(node.Id) as ErrorValue)?.Message ?? ""));
        Assert.True(problems.Contains("The length of bottom", StringComparison.Ordinal), problems);
        Assert.DoesNotContain("node 1,", problems, StringComparison.Ordinal);
        // The sketch's own problem names each dimension left without its value, not only the first; so does its drawing's.
        var own = (store.State.ResultOf(node.Id) as ErrorValue)?.Message ?? "";
        Assert.True(own.Contains("The length of bottom: ", StringComparison.Ordinal) && own.Contains("The length of top: ", StringComparison.Ordinal), own);
        Assert.Equal("2 dimensions' values are missing: the length of bottom and the length of top, as width was deleted. Give each a value, or undo the delete.",
            SketchNodes.Text(Sketch(store.State)).Problem);
    }

    [Fact]
    public async Task An_entity_a_path_from_outside_uses_is_asked_about_and_left_missing_in_sketch_mode_and_in_the_graph()
    {
        // A Number after the sketch takes the length of its bottom by a path (sketch.bottom.length): a delete of bottom, in
        // sketch mode or of its node in the graph, leaves that missing, saying bottom was deleted, never a path naming
        // nothing (C7, D2).
        var sketch = Sketch().WithName("outline");
        var span = Node.Create("value.number", 1, ("value", new PathReference(new NodeReference(sketch.Id), [new NameStep("bottom"), new NameStep("length")]))).WithName("span");
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(sketch, span), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await store.Settle();
        Assert.IsType<NumberValue>(store.State.ResultOf(span.Id));
        var graph = store.State.Graph;

        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["bottom"]));
        var plan = SketchCommands.DeletionOf(store.State, Registry)!;
        Assert.True(plan.Asks);
        Assert.Contains(plan.Told.Missing, m => m.Node == span.Id);
        Assert.Contains("span's value will be missing", Deleting.Question(store.State.Graph, Registry, plan), StringComparison.Ordinal);
        store.Dispatch(s => SketchCommands.Delete(s, Registry));
        await store.Settle();
        var missing = Assert.IsType<Missing>(store.State.Graph[span.Id].Arguments["value"]);
        Assert.Equal("bottom", missing.Deleted);
        Assert.EndsWith(": bottom was deleted.", Assert.IsType<ErrorValue>(store.State.ResultOf(span.Id)).Message, StringComparison.Ordinal);

        // In the graph: the line's own node deleted, as any node is.
        var bottom = SketchNodes.NodesOf(graph.Nodes[0]).Single(n => n.Name == "bottom");
        var deleted = Commands.DeleteNode(Commands.Opened(graph, "sketch.swarf"), bottom.Id, Registry);
        Assert.IsType<Missing>(deleted.Graph[span.Id].Arguments["value"]);
        Assert.Contains(deleted.Told!.Missing, m => m.Node == span.Id);
    }

    [Fact]
    public void An_edit_that_removes_and_adds_at_once_keeps_what_it_adds_and_leaves_what_used_what_went_missing()
    {
        // As a drawing given whole would be: bottom taken out and a line c drawn in one edit (SketchCommands.Rewritten).
        var sketch = Sketch().WithName("outline");
        var span = Node.Create("value.number", 1, ("value", new PathReference(new NodeReference(sketch.Id), [new NameStep("bottom"), new NameStep("length")]))).WithName("span");
        var s = Commands.Opened(Graph.Of(sketch, span), "sketch.swarf");
        var bottom = SketchNodes.NodesOf(sketch).Single(n => n.Name == "bottom").Id;

        var (after, refused) = SketchCommands.Rewritten(s, Registry, sketch.Id,
            k => SketchNodes.Add(SketchNodes.Without(k, bottom), ["line c (0, 40) (40, 40)"]).Sketch!);
        Assert.Null(refused);
        var nodes = SketchNodes.NodesOf(after!.Graph[sketch.Id]);
        Assert.Contains(nodes, n => n.Name == "c"); // what it added is kept
        Assert.DoesNotContain(nodes, n => n.Name == "bottom");
        Assert.Contains(nodes, n => n.Name == "right"); // and what it left alone
        Assert.IsType<Missing>(after.Graph[span.Id].Arguments["value"]);
        Assert.Contains(after.Told!.Missing, m => m.Node == span.Id);
    }

    [Fact]
    public async Task With_nothing_to_delete_the_bar_says_so()
    {
        var store = await Sketching();
        Assert.Null(SketchCommands.DeletionOf(store.State, Registry));
        var graph = store.State.Graph;
        store.Dispatch(s => SketchCommands.Delete(s, Registry));
        Assert.Same(graph, store.State.Graph);
        Assert.True(store.State.Sketching!.Said is { Problem: true });
    }
}
