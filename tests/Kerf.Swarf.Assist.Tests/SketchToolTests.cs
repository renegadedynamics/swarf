using Kerf.Modeling;
using Kerf.Swarf.Cli;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>The sketch tools (C20, C21; docs/constrained-sketches.md part 5): a sketch built and checked as
/// an assistant would, every edit one undo step, mistakes refused with nothing changed.</summary>
public sealed class SketchToolTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("swarf-sketch-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    // A slot drawn roughly, joined and tangent, but not yet sized or fixed.
    private const string Slot = """
        line top (0, 8) (50, 8)
        arc right (50, 0) (50, -8) (50, 8)
        line bottom (50, -8) (0, -8)
        arc left (0, 0) (0, 8) (0, -8)
        coincident top.end right.end
        coincident right.start bottom.start
        coincident bottom.end left.end
        coincident left.start top.start
        tangent top right
        tangent bottom right
        tangent bottom left
        tangent top left
        horizontal top
        """;

    private static async Task<(FileWorkspace Workspace, AssistantTools Tools)> Started()
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("value.number", Args(("value", "8 mm")), name: "r", cancellationToken: Token);
        await tools.Add("sketch.drawn", Args(("drawing", Slot)), name: "outline", cancellationToken: Token);
        return (w, tools);
    }

    [Fact]
    public async Task A_new_sketch_is_empty_and_one_on_a_face_is_drawn_there_held_to_its_origin()
    {
        // D11: a Sketch added with nothing drawn is an empty sketch, not a rectangle; given a face as its plane, what is
        // drawn in it lands on the face, and its origin is a point to hold things to.
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "40 mm"), ("width", "20 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
        var added = await tools.Add("Sketch", Args(("plane", "faces(@plate: .GroupBy(Axis.Z).Last())")), name: "boss", cancellationToken: Token);
        Assert.Contains("an empty sketch", added);
        Assert.Contains("No errors or warnings", added);

        var drawn = await tools.SketchAdd("boss", "circle c (2, 3) 4\ncoincident c.center origin\ndiameter c = 8 mm", Token);
        Assert.Contains("Sketch: Fully constrained.", drawn);
        var boss = w.State.Graph.Nodes[1];
        var placed = Assert.IsType<SketchValue>(w.ResultOf(boss.Id)).Sketch.Bounds().Value;
        Assert.Equal(10, placed.Minimum.Z, 9);
        Assert.Equal(0, (placed.Minimum.X + placed.Maximum.X) / 2, 9);
        Assert.Contains("coincident c.center origin", await tools.Sketch("boss", Token));

        // Extruded, it joins the plate it stands on: the face is followed back to its solid.
        var raised = await tools.Add("Extrude", Args(("distance", "5 mm")), cancellationToken: Token);
        Assert.Equal(new NodeReference(w.State.Graph.Nodes[0].Id), w.State.Graph.Nodes[^1].Arguments["target"]);
        Assert.Contains("No errors or warnings", raised);
        Assert.Equal(40 * 20 * 10 + Math.PI * 16 * 5, Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id)).Part.Volume, 6);

        // An entity can't take the origin's name.
        await Assert.ThrowsAsync<AssistException>(() => tools.SketchAdd("boss", "point origin (0, 0)", Token));
    }

    [Fact]
    public async Task A_model_edge_is_added_by_its_selector_held_to_and_described()
    {
        // F11b: a model edge added into the sketch, a selector of the plate's left top edge; a hole dimensioned 10 mm from
        // it and centred across; the sketch tool says what the model edge is, by its selector.
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "60 mm"), ("width", "40 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
        await tools.Add("Sketch", Args(("plane", "faces(@plate: .GroupBy(Axis.Z).Last())")), name: "holes", cancellationToken: Token);
        var added = await tools.Add("geometry.model-edge", Args(("of", "edges(@plate: .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First())")),
            into: "2.nodes", name: "left", cancellationToken: Token);
        Assert.Contains("an empty sketch", added); // model edges alone draw nothing of the maker's
        var drawn = await tools.SketchAdd("holes", "circle c (-18, 1) 3\ndistance c.center left = 10 mm\nhorizontal c.center origin\nradius c = 3 mm", Token);
        Assert.Contains("Sketch: Fully constrained.", drawn);
        var report = await tools.Sketch("holes", Token);
        // Its start the end with the smaller y, the line being upright on the top face.
        Assert.Contains("left: line (-30, -20) to (-30, 20)", report);
        Assert.Contains("(a model edge, held where the model puts it: edges(@plate: .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()))", report);
        Assert.Contains("model-edge left", report);
        var hole = Assert.IsType<SketchValue>(w.ResultOf(w.State.Graph.Nodes[1].Id));
        Assert.Equal(-20, (hole.Sketch.Bounds().Value.Minimum.X + hole.Sketch.Bounds().Value.Maximum.X) / 2, 6);

        // The text form keeps it but can't make one.
        await Assert.ThrowsAsync<AssistException>(() => tools.SketchAdd("holes", "model-edge other", Token));
    }

    [Fact]
    public async Task A_hole_added_after_the_model_changed_lands_where_it_was_asked_for_not_beside_an_old_drawing()
    {
        // The second review's fault 3, by the assistants' tool. A hole 10 mm from the left top edge of a 60 mm plate, at
        // (−20, −10), the edge stored at x = −30 beside it. The plate made 140 long: the edge is at −70 and the hole at
        // (−60, −10). A second hole added where the solve shows the first, (−60, 10), 10 mm from the edge: the drawing is
        // brought up to date with the edge before it is added (the first hole stored at −60, the edge at −70), so it lands
        // at (−60, 10), not at (−80, 10), 10 mm outside the plate, as when it was stored beside the drawing of the 60 plate.
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "60 mm"), ("width", "40 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
        await tools.Add("Sketch", Args(("plane", "faces(@plate: .GroupBy(Axis.Z).Last())")), name: "holes", cancellationToken: Token);
        await tools.Add("geometry.model-edge", Args(("of", "edges(@plate: .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First())")),
            into: "2.nodes", name: "left", cancellationToken: Token);
        await tools.SketchAdd("holes", "circle h1 (-20, -10) 3\ndistance h1.center left = 10 mm\nvdistance origin h1.center = 10 mm\nradius h1 = 3 mm", Token);
        await tools.Set("plate", Args(("length", "140 mm")), Token);
        Assert.Contains("h1: circle at (-60, -10), radius 3", await tools.Sketch("holes", Token));

        await tools.SketchAdd("holes", "circle h2 (-60, 10) 3\ndistance h2.center left = 10 mm\nvdistance origin h2.center = 10 mm\nradius h2 = 3 mm", Token);
        var report = await tools.Sketch("holes", Token);
        Assert.Contains("h2: circle at (-60, 10), radius 3", report);
        Assert.Contains("h1: circle at (-60, -10), radius 3", report);
        var check = await tools.Check(Token);
        Assert.DoesNotContain("swarf.sketch-side-changed", check);
        Assert.DoesNotContain("swarf.sketch-not-followed", check);
    }

    [Fact]
    public async Task In_a_sketch_that_doesnt_solve_against_the_model_now_the_assistant_can_still_add_and_is_told_the_sketch_still_fails()
    {
        // Never stuck: a hole fixed and held 10 mm from the left edge, the plate then made 140 long, so the two can't both
        // hold. sketch_add and an add into the sketch's nodes each go through, the drawing stored as it was with the edge
        // where it now is; the reply says the sketch still doesn't solve.
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "60 mm"), ("width", "40 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
        await tools.Add("Sketch", Args(("plane", "faces(@plate: .GroupBy(Axis.Z).Last())")), name: "holes", cancellationToken: Token);
        await tools.Add("geometry.model-edge", Args(("of", "edges(@plate: .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First())")),
            into: "2.nodes", name: "left", cancellationToken: Token);
        await tools.SketchAdd("holes", "circle h1 (-20, -10) 3\nfix h1.center\ndistance h1.center left = 10 mm\nradius h1 = 3 mm", Token);
        await tools.Set("plate", Args(("length", "140 mm")), Token);

        var added = await tools.SketchAdd("holes", "circle h2 (0, 0) 2", Token);
        Assert.Contains("Sketch: Not solved", added);
        Assert.Contains("h2", await tools.Sketch("holes", Token));

        // An add into the sketch's nodes: the circle is added, given its centre, and the sketch is not touched otherwise.
        var into = await tools.Add("geometry.circle", Args(("center", "(5, 5)"), ("radius", "2 mm")), into: "2.nodes", name: "h3", cancellationToken: Token);
        Assert.Contains("h3", into);
        Assert.Contains("circle h3 (5, 5) 2", await tools.Sketch("holes", Token));
        Assert.DoesNotContain("has no parameter", into);
    }

    [Fact]
    public async Task An_add_that_is_refused_says_why_and_changes_nothing_else()
    {
        // A model edge into a sketch with nothing above it: there is no shape for it to be an edge of, so nothing is added,
        // and the reply says why. Nothing goes on to the node that was selected.
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Sketch", null, name: "alone", cancellationToken: Token);
        var before = w.State.Graph;
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.Add("geometry.model-edge", null, into: "1.nodes", name: "edge1", cancellationToken: Token));
        Assert.StartsWith("No model edge was added: a model edge is an edge of a shape made before the sketch", refused.Message, StringComparison.Ordinal);
        Assert.Same(before, w.State.Graph);
    }

    [Fact]
    public async Task A_slot_is_built_to_fully_constrained_and_the_state_says_so_at_each_step()
    {
        var (w, tools) = await Started();
        var report = await tools.Sketch("outline", Token);
        Assert.Contains("State: 5 degrees of freedom left", report); // moving it two ways, its length, and two radii
        Assert.Contains("top: line (0, 8) to (50, 8), 50 long", report);
        Assert.Contains("tangent1: tangent top right", report);
        Assert.Contains("Drawing:\nline top (0, 8) (50, 8)", report.Replace("\r", "", StringComparison.Ordinal));

        var added = await tools.SketchAdd("outline", "equal left right\nfix left.center\ndistance left.center right.center = 50 mm", Token);
        Assert.Contains("Sketch: 1 degree of freedom left", added);

        var undos = w.State.History.Undo.Count;
        var dimensioned = await tools.SketchDimension("outline", "radius left", "radius", "@r", Token);
        Assert.Contains("Sketch: Fully constrained.", dimensioned);
        Assert.Equal(undos + 1, w.State.History.Undo.Count); // one step
        var sketch = w.State.Graph.Nodes[1];
        var radius = Core.Sketching.SketchNodes.NodesOf(sketch).Single(n => n.Name == "radius");
        Assert.Equal("dimension.radius", radius.Operation); // a named dimension: one of the sketch's sizes
        Assert.IsType<NodeReference>(radius.Arguments["value"]); // driven by the node r above
        Assert.Equal(50 * 16 + Math.PI * 64, ((SketchValue)w.ResultOf(sketch.Id)!).Sketch.Area, 6);
    }

    [Fact]
    public async Task A_pattern_and_an_offset_are_added_by_their_lines_and_their_geometry_said_as_made_by_them()
    {
        // C20, 22 November 2026: four holes of radius 2 in a line, 10 apart, and a 20 × 10 rectangle offset 1 outside.
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Sketch", Args(), name: "plate", cancellationToken: Token);
        await tools.SketchAdd("plate", "circle hole (0, 0) 2\nfix hole\npattern-line row of hole count 4 spacing 10 mm", Token);
        var said = await tools.Sketch("plate", Token);
        Assert.Contains("row[3]/hole: circle at (30, 0), radius 2 (made by row, from hole", said);
        Assert.Contains("pattern-line row of hole count 4 spacing 10 mm", said);
        Assert.Equal(4 * Math.PI * 4, ((SketchValue)w.ResultOf(w.State.Graph.Nodes[0].Id)!).Sketch.Area, 6);
        // Held to a copy, as to any geometry.
        await tools.SketchAdd("plate", "point p (35, 5)\ncoincident p row[2]/hole.center", Token);
        Assert.Contains("p: point (20, 0)", await tools.Sketch("plate", Token));
    }

    [Fact]
    public async Task An_ellipse_and_a_spline_are_added_by_their_lines_and_said_as_what_they_are()
    {
        // C20, 22 November 2026: an assistant draws both as the maker does, and the sketch's description says what each is,
        // the spline by its control points, through only its ends.
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Sketch", Args(), name: "curves", cancellationToken: Token);
        await tools.SketchAdd("curves", "ellipse oval (0, 0) (20, 0) 5\nfix oval.center\nhorizontal oval\nmajor-radius oval = 20 mm\nminor-radius oval = 5 mm\n" +
                                        "spline wave (30, 0) (40, 10) (50, -10) (60, 0)\nfix wave", Token);
        var said = await tools.Sketch("curves", Token);
        Assert.Contains("ellipse about (0, 0), its major axis to (20, 0), radii 20 and 5", said);
        Assert.Contains("spline of 4 control points from (30, 0) to (60, 0), through only its ends", said);
        Assert.Equal(Math.PI * 100, ((SketchValue)w.ResultOf(w.State.Graph.Nodes[0].Id)!).Sketch.Area, 6);
    }

    [Fact]
    public async Task A_line_that_cant_be_read_is_refused_by_its_number_in_what_was_given_and_nothing_changes()
    {
        var (w, tools) = await Started();
        var before = w.State.Graph;
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.SketchAdd("outline", "equal left right\nhyperbola s (0, 0)", Token));
        Assert.StartsWith("Nothing added. Line 2 of what you added: \"hyperbola\" isn't part of a sketch.", refused.Message);
        Assert.Same(before, w.State.Graph);
    }

    [Fact]
    public async Task Removing_by_id_takes_an_entity_with_what_refers_to_it_or_one_constraint()
    {
        var (w, tools) = await Started();
        await tools.SketchRemove("outline", "horizontal1", Token);
        var drawing = Core.Sketching.SketchNodes.Text(w.State.Graph.Nodes[1]).Text;
        Assert.DoesNotContain("horizontal top", drawing);
        await tools.SketchRemove("outline", "right", Token);
        drawing = Core.Sketching.SketchNodes.Text(w.State.Graph.Nodes[1]).Text;
        Assert.DoesNotContain("right", drawing);
        await Assert.ThrowsAsync<AssistException>(() => tools.SketchRemove("outline", "nothing", Token));
    }

    [Fact]
    public async Task Removing_an_entity_a_path_from_outside_uses_leaves_it_missing_saying_so_and_the_reply_says_what()
    {
        // C7, D2: as a delete in sketch mode leaves it. Before, the path was left naming nothing, said nothing, and failed
        // as a bad path ("Can't take .top of an empty sketch") once another top was added, or quietly came to mean it.
        var (w, tools) = await Started();
        await tools.Add("value.number", Args(("value", "@outline.top.length")), name: "span", cancellationToken: Token);
        var span = w.State.Graph.Nodes[^1];
        Assert.Equal(50, Assert.IsType<NumberValue>(w.ResultOf(span.Id)).Number, 6);

        var undos = w.State.History.Undo.Count;
        var removed = await tools.SketchRemove("outline", "top", Token);
        Assert.True(removed.Contains("Left missing (1 input): 3 (span)'s value was outline.top.length.", StringComparison.Ordinal), removed);
        Assert.Equal(undos + 1, w.State.History.Undo.Count); // one step
        var missing = Assert.IsType<Missing>(w.State.Graph[span.Id].Arguments["value"]);
        Assert.Equal(Missing.WasDeleted, missing.Gone);
        var error = Assert.IsType<ErrorValue>(w.ResultOf(span.Id));
        Assert.Equal("swarf.missing-input", error.Code);
        Assert.EndsWith(": top was deleted.", error.Message, StringComparison.Ordinal);

        // Another top drawn afterwards is another line: the missing input stays missing, never quietly meaning it.
        await tools.SketchAdd("outline", "line top (0, 8) (50, 8)", Token);
        Assert.IsType<Missing>(w.State.Graph[span.Id].Arguments["value"]);
        Assert.Equal("swarf.missing-input", Assert.IsType<ErrorValue>(w.ResultOf(span.Id)).Code);

        // A constraint that nothing outside uses goes as before, and the reply says nothing was left missing.
        Assert.DoesNotContain("Left missing", await tools.SketchRemove("outline", "tangent1", Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Removing_a_named_dimension_a_node_after_uses_leaves_that_missing_and_says_so()
    {
        var (w, tools) = await Started();
        await tools.SketchDimension("outline", "length top", "span", "50 mm", Token);
        await tools.Add("value.number", Args(("value", "@outline.span")), name: "half", cancellationToken: Token);
        var half = w.State.Graph.Nodes[^1];
        var removed = await tools.SketchRemove("outline", "span", Token);
        Assert.Contains("Left missing (1 input): 3 (half)'s value was outline.span.", removed, StringComparison.Ordinal);
        Assert.IsType<Missing>(w.State.Graph[half.Id].Arguments["value"]);
    }

    [Fact]
    public async Task On_the_command_line_a_removal_says_what_it_left_missing()
    {
        var data = Path.Combine(_folder, "data");
        var graph = Path.Combine(_folder, "slot.swarf");
        await Program.Run(["new", graph], data);
        await Program.Run(["add", graph, "sketch.drawn", $"drawing={Slot}", "--name", "outline"], data);
        await Program.Run(["add", graph, "value.number", "value=@outline.top.length", "--name", "span"], data);
        var removed = await Program.Run(["sketch-remove", graph, "outline", "top"], data);
        Assert.Contains("Left missing (1 input): 2 (span)'s value was outline.top.length.", removed, StringComparison.Ordinal);
        var saved = Core.Files.GraphFile.Read(await File.ReadAllTextAsync(graph, Token));
        Assert.IsType<Missing>(saved.Nodes[1].Arguments["value"]);
    }

    [Fact]
    public async Task A_sketch_from_a_file_with_two_circles_of_one_name_removes_neither_by_that_name_and_says_why()
    {
        // A file can hold two of one name (Swarf never gives them): "circle1" could mean either, so nothing is guessed.
        var made = Core.Sketching.SketchNodes.Create("circle circle1 (0, 0) 5\ncircle other (20, 0) 5\n");
        var nodes = Core.Sketching.SketchNodes.NodesOf(made);
        var sketch = made.WithName("holes").WithBlocks(Block.Of(Core.Sketching.SketchNodes.Nodes, [nodes[0], nodes[1].WithName("circle1")]));
        var w = new FileWorkspace(Graph.Of(sketch));
        var tools = new AssistantTools(w);

        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.SketchRemove("holes", "circle1", Token));
        Assert.StartsWith("Nothing removed. Two things in the sketch are called circle1", refused.Message, StringComparison.Ordinal);
        Assert.Equal(2, Core.Sketching.SketchNodes.NodesOf(w.State.Graph.Nodes[0]).Count);
    }

    [Fact]
    public async Task A_node_that_isnt_a_sketch_and_a_dimension_given_a_value_are_refused()
    {
        var (_, tools) = await Started();
        Assert.Contains("isn't a sketch", (await Assert.ThrowsAsync<AssistException>(() => tools.Sketch("r", Token))).Message);
        Assert.Contains("isn't a dimension", (await Assert.ThrowsAsync<AssistException>(() => tools.SketchDimension("outline", "length top = 5 mm", "d", "5 mm", Token))).Message);
    }

    [Fact]
    public async Task The_command_line_has_the_same_tools()
    {
        var graph = Path.Combine(_folder, "slot.swarf");
        await Program.Run(["new", graph], Path.Combine(_folder, "data"));
        await Program.Run(["add", graph, "sketch.drawn", $"drawing={Slot}", "--name", "outline"], Path.Combine(_folder, "data"));
        await Program.Run(["sketch-add", graph, "outline", "equal left right", "fix left.center", "distance left.center right.center = 50 mm"], Path.Combine(_folder, "data"));
        var done = await Program.Run(["sketch-dimension", graph, "outline", "radius left", "radius", "8 mm"], Path.Combine(_folder, "data"));
        Assert.Contains("Sketch: Fully constrained.", done);
        Assert.Contains("State: Fully constrained.", await Program.Run(["sketch", graph, "outline"], Path.Combine(_folder, "data")));
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData("row[2]")]
    public async Task An_assistant_naming_a_sketchs_line_as_a_copy_is_named_is_refused_with_the_words(string name)
    {
        // Commands.Rename alone changes nothing for such a name, without words; the name tool asks CheckName first, as the
        // graph's name box does, and says why (C20): a / or a bracket is how a pattern's copy is named.
        var (w, tools) = await Started();
        var before = w.State.Graph;
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.Name("outline.top", name, Token));
        Assert.Contains("can't be a name: a dot, a / or a bracket", refused.Message, StringComparison.Ordinal);
        Assert.Same(before, w.State.Graph);
    }
}
