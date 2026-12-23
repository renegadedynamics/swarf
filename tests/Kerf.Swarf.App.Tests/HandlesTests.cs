using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using Dimension = Kerf.Swarf.Core.Values.Dimension;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The selected node's handles (the roadmap's phase 3, "handles and placement, on one pattern for every tool"; C15 and
/// C17, proposed): where each parameter's declaration puts them, what they write, their snap, and the rule for editing a
/// Move against adding one. Pure: the state and the commands, as the view uses them.
/// </summary>
public sealed class HandlesTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Degrees(double x) => new(new NumberValue(x, Dimension.Angle));

    // A graph worked out as the store works it out, its selections kept, with a node selected.
    private static async Task<AppState> Worked(Graph graph, NodeId selected)
    {
        var selections = new Dictionary<SelectorPlace, Value>();
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken, onSelection: r =>
        {
            lock (selections)
            {
                selections[r.Place] = r.Value;
            }
        });
        return Commands.Select(AppState.Empty with { Graph = graph, Saved = graph, Results = results, ResultsOf = graph, Selections = selections }, selected);
    }

    private static Node Rectangle() => SketchNodes.Create(Starters.Rectangle(40, 20)).WithName("outline");

    private static Node Extrude(Node sketch, params (string, Argument)[] more) =>
        Node.Create("op.extrude", 1, [("profile", new NodeReference(sketch.Id)), ("distance", Mm(10)), .. more]).WithName("extrusion1");

    [Fact]
    public async Task An_extrudes_distance_is_an_arrow_along_its_sketchs_normal_from_its_middle()
    {
        var sketch = Rectangle();
        var extrusion = Extrude(sketch);
        var s = await Worked(Graph.Of(sketch, extrusion), extrusion.Id);

        var handle = Assert.Single(Handles.For(s, Registry));
        Assert.Equal(GripKind.Along, handle.Grip.Kind);
        Assert.Equal("distance", handle.Parameter.Name);
        Assert.Equal(10, handle.Value);
        Assert.Equal(extrusion.Id, handle.Writes);
        Assert.Null(handle.Unavailable);
        // The rectangle is centred on the origin on XY: its middle, and up its normal.
        Assert.Equal(0, handle.Grip.From.X, 6);
        Assert.Equal(0, handle.Grip.From.Y, 6);
        Assert.Equal(0, handle.Grip.From.Z, 6);
        Assert.Equal(1, handle.Grip.Way.Z, 6);
        Assert.Equal(10, handle.Grip.At(handle.Value).Z, 6); // the tip at the top of the solid
    }

    [Fact]
    public async Task A_cut_points_into_the_material_and_a_symmetric_one_is_half_way()
    {
        var sketch = Rectangle();
        var cut = Extrude(sketch, ("result", new Literal(new ChoiceValue("cut"))), ("target", new NodeReference(sketch.Id)));
        var symmetric = Extrude(sketch, ("extent", new Literal(new ChoiceValue("symmetric"))));
        var s = await Worked(Graph.Of(sketch, cut), cut.Id);
        // Whatever the cut's result (its target here is a sketch, which it can't cut), the handle is worked out from its inputs.
        var down = Assert.Single(Handles.For(s with { Results = new Dictionary<NodeId, Value>(s.Results) { [cut.Id] = new NumberValue(0, Dimension.None) } }, Registry));
        Assert.Equal(-1, down.Grip.Way.Z, 6);

        var t = await Worked(Graph.Of(sketch, symmetric), symmetric.Id);
        var half = Assert.Single(Handles.For(t, Registry));
        Assert.Equal(2, half.Grip.Per);
        Assert.Equal(5, half.Grip.At(10).Z, 6); // the solid goes 5 each way; the tip is at its top
    }

    [Fact]
    public async Task A_fillets_radius_is_across_its_first_edge_into_its_face_and_square_faces_reach_their_radius()
    {
        var box = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        var fillet = Node.Create("op.fillet", 1, ("edges", Sel.Edges(new NodeReference(box.Id), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(2))).WithName("rounded");
        var s = await Worked(Graph.Of(box, fillet), fillet.Id);

        var handle = Assert.Single(Handles.For(s, Registry));
        Assert.Equal(GripKind.Across, handle.Grip.Kind);
        Assert.Equal(2, handle.Value);
        Assert.Equal(1, handle.Grip.Per, 6); // the faces meet square: the rounding reaches its radius along the face
        var plate = ((PartValue)s.ResultOf(box.Id)!).Part.Shape.Bounds().Value;
        Assert.Equal(plate.Maximum.Z, handle.Grip.From.Z, 6); // on a top edge
        // Along one of the edge's two faces, into it: the top (level, towards its middle) or the side (straight down).
        var tip = handle.Grip.At(handle.Value);
        Assert.True(Math.Abs(handle.Grip.Way.Z) < 1e-6 || Math.Abs(handle.Grip.Way.Z + 1) < 1e-6);
        Assert.InRange(tip.X, plate.Minimum.X - 1e-6, plate.Maximum.X + 1e-6);
        Assert.InRange(tip.Y, plate.Minimum.Y - 1e-6, plate.Maximum.Y + 1e-6);
        Assert.InRange(tip.Z, plate.Minimum.Z - 1e-6, plate.Maximum.Z + 1e-6);
        Assert.Equal(2, Math.Sqrt(Math.Pow(tip.X - handle.Grip.From.X, 2) + Math.Pow(tip.Y - handle.Grip.From.Y, 2) + Math.Pow(tip.Z - handle.Grip.From.Z, 2)), 6);
    }

    [Fact]
    public async Task A_rotates_angle_is_a_ring_about_its_axis()
    {
        var box = Node.Create("part.box", 1, ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10))).WithName("cube");
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(box.Id)), ("by", Literals.Vector(20, 0, 0))).WithName("moved");
        var turned = Node.Create("op.rotate", 1, ("shape", new NodeReference(moved.Id)), ("angle", Degrees(30))).WithName("turned");
        var s = await Worked(Graph.Of(box, moved, turned), turned.Id);

        var handle = Assert.Single(Handles.For(s, Registry));
        Assert.Equal(GripKind.Turn, handle.Grip.Kind);
        Assert.True(handle.Angle);
        Assert.Equal(30, handle.Value);
        Assert.Equal(1, handle.Grip.Way.Z, 6); // about Z, its default
        Assert.Equal(0, handle.Grip.From.X, 6);
        // Out to the moved cube's middle, where nought points.
        var middle = GripsOf.CentreOf(s.ResultOf(moved.Id))!.Value;
        var out_ = Math.Sqrt(middle.X * middle.X + middle.Y * middle.Y);
        Assert.Equal(out_, handle.Grip.Radius, 6);
        Assert.Equal(middle.X / out_, handle.Grip.Zero.X, 6);
        Assert.Equal(middle.Y / out_, handle.Grip.Zero.Y, 6);
    }

    [Fact]
    public async Task A_value_a_plain_number_gives_is_written_there_and_one_worked_out_has_no_handle_and_says_why()
    {
        var sketch = Rectangle();
        var depth = Node.Create("value.number", 1, ("value", Mm(12))).WithName("depth");
        var byName = Node.Create("op.extrude", 1, ("profile", new NodeReference(sketch.Id)), ("distance", new NodeReference(depth.Id))).WithName("extrusion1");
        var s = await Worked(Graph.Of(sketch, depth, byName), byName.Id);
        var handle = Assert.Single(Handles.For(s, Registry));
        Assert.Equal(depth.Id, handle.Writes);
        Assert.Equal("value", handle.WritesParameter);
        Assert.Contains("Drag to change depth", handle.Does(s.Graph), StringComparison.Ordinal);
        var committed = Handles.Commit(s, Registry, handle, Handles.Written(handle, 15m));
        Assert.Equal(Mm(15), committed.Graph[depth.Id].Arguments["value"]);
        Assert.Equal(new NodeReference(depth.Id), committed.Graph[byName.Id].Arguments["distance"]);

        var sum = Expressions.Parse(s.Graph, byName.Id, "depth * 2", Dimension.Length).Argument!;
        var worked = await Worked(s.Graph.Replace(s.Graph[byName.Id].WithArgument("distance", sum)), byName.Id);
        var driven = Assert.Single(Handles.For(worked, Registry));
        Assert.NotNull(driven.Unavailable);
        Assert.Contains("(depth × 2)", driven.Unavailable, StringComparison.Ordinal);
        Assert.Same(worked, Handles.Commit(worked, Registry, driven, Mm(3))); // nothing is written through it
    }

    [Theory]
    [InlineData(0.01, 0.1)] // 6 px is 0.06 mm: the next round figure is 0.1
    [InlineData(0.05, 0.5)] // 0.3 mm
    [InlineData(0.125, 1)]  // 0.75 mm
    [InlineData(0.5, 5)]    // 3 mm
    [InlineData(1, 10)]     // 6 mm
    public async Task The_snap_is_the_smallest_round_figure_six_pixels_long(double perPixel, double step)
    {
        var sketch = Rectangle();
        var extrusion = Extrude(sketch);
        var handle = Assert.Single(Handles.For(await Worked(Graph.Of(sketch, extrusion), extrusion.Id), Registry));
        Assert.Equal((decimal)step, Handles.Step(handle, perPixel));
    }

    [Fact]
    public async Task A_snapped_figure_is_exactly_the_decimal_shown_in_the_unit_it_is_written_in()
    {
        var sketch = Rectangle();
        var extrusion = Extrude(sketch);
        var handle = Assert.Single(Handles.For(await Worked(Graph.Of(sketch, extrusion), extrusion.Id), Registry));
        Assert.Equal(12.3m, Handles.Snapped(handle, 12.2999999, 0.1m));
        Assert.Equal(12.5m, Handles.Snapped(handle, 12.34, 0.5m));
        Assert.Equal(0.3, (double)Handles.Snapped(handle, 0.31, 0.1m)); // never 0.30000000000000004

        // Written in inches: snapped in inches, and written so.
        var inches = Node.Create("op.extrude", 1, ("profile", new NodeReference(sketch.Id)), ("distance", Literal.Number(0.5, NumberUnit.Inch))).WithName("extrusion1");
        var s = await Worked(Graph.Of(sketch, inches), inches.Id);
        var inInches = Assert.Single(Handles.For(s, Registry));
        Assert.Equal(NumberUnit.Inch, inInches.Unit);
        Assert.Equal(0.55m, Handles.Snapped(inInches, 25.4 * 0.5512, 0.05m));
        var written = Handles.Commit(s, Registry, inInches, Handles.Written(inInches, 0.55m));
        Assert.Equal(Literal.Number(0.55, NumberUnit.Inch), written.Graph[inches.Id].Arguments["distance"]);
    }

    [Fact]
    public async Task Letting_go_writes_the_value_as_one_undo_step()
    {
        var sketch = Rectangle();
        var extrusion = Extrude(sketch);
        var s = await Worked(Graph.Of(sketch, extrusion), extrusion.Id);
        var handle = Assert.Single(Handles.For(s, Registry));
        var after = Handles.Commit(s, Registry, handle, Handles.Written(handle, 20m));
        Assert.Equal(Mm(20), after.Graph[extrusion.Id].Arguments["distance"]);
        Assert.Equal(s.History.Undo.Count + 1, after.History.Undo.Count);
        Assert.Same(s.Graph, Commands.Undo(after).Graph);
    }

    [Fact]
    public async Task A_solid_with_no_move_asked_to_move_is_moved_by_a_move_added_after_it_and_dragged_again_that_move_is_edited()
    {
        var box = Node.Create("part.box", 1, ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10))).WithName("cube");
        var s = await Worked(Graph.Of(box), box.Id);
        // Its own sizes only, until asked for: arrows always at its middle would take the clicks on its faces.
        Assert.All(Handles.For(s, Registry), h => Assert.Null(h.Adds));
        var arrows = Handles.For(s, Registry, moving: true).Where(h => h.Grip.Kind == GripKind.Along).ToList();
        Assert.Equal(["x", "y", "z"], arrows.Select(h => h.Grip.Part));
        Assert.All(arrows, h => Assert.Equal("op.move", h.Adds));
        Assert.Contains("Drag to add a Move after cube", arrows[0].Does(s.Graph), StringComparison.Ordinal);

        // Dragged 12 mm along X: one step, a Move after the cube, selected.
        var added = Handles.Commit(s, Registry, arrows[0], Handles.Written(arrows[0], 12m));
        Assert.Equal(s.History.Undo.Count + 1, added.History.Undo.Count);
        var move = Assert.Single(added.Graph.Nodes, n => n.Operation == "op.move");
        Assert.Equal(move.Id, added.Selected);
        Assert.Equal(new NodeReference(box.Id), move.Arguments["shape"]);
        Assert.Equal(new VectorValue(12, 0, 0), Literals.Value(move.Arguments["by"], Registry));

        // The Move selected: its own arrows edit its By, and add nothing.
        var worked = await Worked(added.Graph, move.Id);
        var own = Handles.For(worked, Registry);
        Assert.Equal(3, own.Count);
        Assert.All(own, h => Assert.Null(h.Adds));
        Assert.Equal(12, own[0].Value);
        Assert.Equal($"Drag to change {Handles.Called(worked.Graph, move.Id)}'s By along Y", own[1].Does(worked.Graph));
        var again = Handles.Commit(worked, Registry, own[1], Handles.Written(own[1], 5m));
        Assert.Single(again.Graph.Nodes, n => n.Operation == "op.move"); // no second Move
        Assert.Equal(new VectorValue(12, 5, 0), Literals.Value(again.Graph[move.Id].Arguments["by"], Registry));
    }

    [Fact]
    public async Task A_moves_by_with_a_reference_in_one_part_has_handles_for_its_figures_and_says_why_of_the_rest()
    {
        // By (1 mm, step, 0 mm): it had no handles at all, and the view didn't say why (found with the triad, 23 November
        // 2026). Each figure written in has its arrow; a part that is a plain Number is written there, as a whole value's is.
        var box = Node.Create("part.box", 1, ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10))).WithName("cube");
        var step = Node.Create("value.number", 1, ("value", Mm(7))).WithName("step");
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(box.Id)), ("by", Literals.Vector(Mm(1), new NodeReference(step.Id), Mm(0)))).WithName("moved");
        var s = await Worked(Graph.Of(box, step, moved), moved.Id);
        var arrows = Handles.For(s, Registry);
        Assert.Equal(["x", "y", "z"], arrows.Select(h => h.Grip.Part));
        Assert.Equal([1.0, 7.0, 0.0], arrows.Select(h => h.Value));
        Assert.All(arrows, h => Assert.Null(h.Unavailable));
        Assert.Equal(moved.Id, arrows[0].Writes);
        Assert.Equal(step.Id, arrows[1].Writes);
        Assert.Equal("value", arrows[1].WritesParameter);
        var dragged = Handles.Commit(s, Registry, arrows[1], Handles.Written(arrows[1], 9m));
        Assert.Equal(Mm(9), dragged.Graph[step.Id].Arguments["value"]);

        // The triad's squares write two parts: the two that are figures have one, the two with the Number say why not.
        var squares = Handles.For(s, Registry, moving: true).Where(h => h.Twofold).ToList();
        Assert.Equal(3, squares.Count);
        Assert.Single(squares, h => h.Unavailable is null);

        // One Number in two parts, (step, step, 0 mm): the first part's arrow writes it; the second says both move by it.
        var twice = await Worked(s.Graph.Replace(s.Graph[moved.Id].WithArgument("by", Literals.Vector(new NodeReference(step.Id), new NodeReference(step.Id), Mm(0)))), moved.Id);
        var shared = Handles.For(twice, Registry);
        Assert.Null(shared[0].Unavailable);
        Assert.Equal(step.Id, shared[0].Writes);
        Assert.Equal("moved's By along Y is step, as its By along X is: drag the By along X arrow, which changes step, and both move.", shared[1].Unavailable);

        // A part worked out from others (step × 2) has no arrow, and says why; the figures beside it keep theirs.
        var doubled = Expressions.Parse(s.Graph, moved.Id, "step * 2", Dimension.Length).Argument!;
        var worked = await Worked(s.Graph.Replace(s.Graph[moved.Id].WithArgument("by", Literals.Vector(Mm(1), doubled, Mm(0)))), moved.Id);
        var mixed = Handles.For(worked, Registry);
        Assert.Equal(3, mixed.Count);
        Assert.Null(mixed[0].Unavailable);
        Assert.Contains("worked out", mixed[1].Unavailable, StringComparison.Ordinal);
        Assert.Equal(14, mixed[1].Value);
        Assert.Null(mixed[2].Unavailable);
    }

    [Fact]
    public async Task No_handle_in_sketch_mode_or_while_the_result_is_not_worked_out()
    {
        var sketch = Rectangle();
        var extrusion = Extrude(sketch);
        var s = await Worked(Graph.Of(sketch, extrusion), extrusion.Id);
        Assert.Empty(Handles.For(s with { Results = new Dictionary<NodeId, Value>() }, Registry));
        Assert.Empty(Handles.For(s with { Stale = true }, Registry));
        Assert.Empty(Handles.For(SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id), Registry));
    }
    [Fact]
    public async Task On_an_edge_whose_faces_meet_at_60_degrees_a_fillets_tip_is_r_over_tan_30_along_the_face()
    {
        // A triangular prism (an equilateral triangle, extruded): its upright edges' faces meet at 60°. A fillet of r
        // touches each face r / tan(60° / 2) = r × √3 from the edge, by hand.
        var triangle = SketchNodes.Create(Starters.Polygon(3, 20)).WithName("triangle");
        var prism = Node.Create("op.extrude", 1, ("profile", new NodeReference(triangle.Id)), ("distance", Mm(10))).WithName("prism");
        var fillet = Node.Create("op.fillet", 1, ("edges", Sel.Edges(new NodeReference(prism.Id), ".ParallelTo(Axis.Z)")), ("radius", Mm(2))).WithName("rounded");
        var s = await Worked(Graph.Of(triangle, prism, fillet), fillet.Id);

        var handle = Assert.Single(Handles.For(s, Registry));
        Assert.Equal(Math.Tan(Math.PI / 6), handle.Grip.Per, 6);
        var tip = handle.Grip.At(2);
        var (dx, dy, dz) = (tip.X - handle.Grip.From.X, tip.Y - handle.Grip.From.Y, tip.Z - handle.Grip.From.Z);
        Assert.Equal(2 * Math.Sqrt(3), Math.Sqrt(dx * dx + dy * dy + dz * dz), 6);
        Assert.Equal(0, handle.Grip.Way.Z, 6); // along a side face, square to the upright edge
    }

    [Fact]
    public async Task A_fillets_handle_is_on_the_larger_face_beside_its_edge()
    {
        // A plate's top edge: the top (40 × 20) is larger than the side (40 × 5), so the arrow lies along the top.
        var box = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        var fillet = Node.Create("op.fillet", 1, ("edges", Sel.Edges(new NodeReference(box.Id), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(2))).WithName("rounded");
        var handle = Assert.Single(Handles.For(await Worked(Graph.Of(box, fillet), fillet.Id), Registry));
        Assert.Equal(0, handle.Grip.Way.Z, 6);
    }

    [Fact]
    public async Task With_several_selected_there_is_no_handle_and_the_reason_says_to_select_one()
    {
        var sketch = Rectangle();
        var extrusion = Extrude(sketch);
        var s = await Worked(Graph.Of(sketch, extrusion), extrusion.Id);
        var both = Selecting.ExtendBy(s, -1);
        Assert.True(both.Selection.Several);
        Assert.Empty(Handles.For(both, Registry));
        Assert.Equal("2 nodes are selected, and handles are one node's: select one.", Handles.Unavailable(both));
        Assert.StartsWith("Finish the sketch first", Handles.Unavailable(SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id))?.ToString(), StringComparison.Ordinal);
        Assert.Null(Handles.Unavailable(s));
    }
}
