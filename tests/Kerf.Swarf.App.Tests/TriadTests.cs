using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using Dimension = Kerf.Swarf.Core.Values.Dimension;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The triad (the roadmap's phase 3, "handles and placement"; C15, proposed): on a solid asked for with Move in the view,
/// three arrows and three squares that move it and three rings that turn it about X, Y and Z through the middle of its box,
/// each adding a Move or a Rotate after it by Move in the view's one rule (a Move's own arrows and squares, and a Rotate's
/// own ring, edit it; a drag straight after an add edits what was added); and a Box's sizes and a Hole's Depth by handle.
/// Pure: the state and the commands, as the view uses them; the figures worked out by hand.
/// </summary>
public sealed class TriadTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Degrees(double x) => new(new NumberValue(x, Dimension.Angle));

    private static Node Box(string name, double l, double w, double h) =>
        Node.Create("part.box", 1, ("length", Mm(l)), ("width", Mm(w)), ("height", Mm(h))).WithName(name);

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

    // A point where it should be, to a millionth of a millimetre (a bounding box carries Kerf's tolerance).
    private static void Near(double x, double y, double z, Kerf.Geometry.Point3D p)
    {
        Assert.Equal(x, p.X, 6);
        Assert.Equal(y, p.Y, 6);
        Assert.Equal(z, p.Z, 6);
    }

    private static Kerf.Geometry.BoundingBox BoundsOf(AppState s, NodeId id) => ((PartValue)s.ResultOf(id)!).Part.Shape.Bounds().Value;

    [Fact]
    public async Task The_triad_on_a_box_is_three_arrows_three_squares_and_three_rings_through_its_middle_and_its_sizes_are_put_away()
    {
        var box = Box("plate", 40, 20, 10);
        var s = await Worked(Graph.Of(box), box.Id);

        // Asked for no triad: the box's own sizes, and nothing that adds a node.
        Assert.Equal(["length", "width", "height"], Handles.For(s, Registry).Select(h => h.Parameter.Name));

        var triad = Handles.For(s, Registry, moving: true);
        Assert.Equal(9, triad.Count);
        Assert.DoesNotContain(triad, h => h.Parameter.Name is "length" or "width" or "height");
        Assert.Equal(["x", "y", "z"], triad.Where(h => h.Grip.Kind == GripKind.Along).Select(h => h.Grip.Part));
        Assert.Equal(["xy", "yz", "zx"], triad.Where(h => h.Twofold).Select(h => h.Grip.Part + h.Grip.Second));
        Assert.All(triad.Where(h => !h.Angle), h => Assert.Equal(Handles.MoveOperation, h.Adds));
        var rings = triad.Where(h => h.Angle).ToList();
        Assert.Equal(["Turn about X", "Turn about Y", "Turn about Z"], rings.Select(h => h.Name));
        Assert.All(rings, h => Assert.Equal(Handles.RotateOperation, h.Adds));
        // Through the middle of its box, (0, 0, 5), each as wide as half the box's diagonal: √(40² + 20² + 10²) / 2.
        foreach (var ring in rings)
        {
            Near(0, 0, 5, ring.Grip.From);
            Assert.Equal(Math.Sqrt(2100) / 2, ring.Grip.Radius, 9);
        }

        // Every handle has its own id, so a drag is never heard as another's.
        Assert.Equal(triad.Count, triad.Select(h => h.Id).Distinct().Count());
        Assert.Contains("Drag to add a Rotate after plate, turning it about Z", rings[2].Does(s.Graph), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_ring_adds_a_rotate_about_the_axis_through_the_parts_middle_and_that_rotates_own_ring_then_edits_it()
    {
        var box = Box("plate", 40, 20, 10);
        var s = await Worked(Graph.Of(box), box.Id);
        var aboutX = Handles.For(s, Registry, moving: true).Single(h => h.Name == "Turn about X");

        // Dragged 90°: one step, a Rotate after the box, selected, about X through (0, 0, 5).
        var added = Handles.Commit(s, Registry, aboutX, Handles.Written(aboutX, 90m));
        Assert.Equal(s.History.Undo.Count + 1, added.History.Undo.Count);
        var rotate = Assert.Single(added.Graph.Nodes, n => n.Operation == "op.rotate");
        Assert.Equal(rotate.Id, added.Selected);
        Assert.Equal(new NodeReference(box.Id), rotate.Arguments["shape"]);
        Assert.Equal(Degrees(90), rotate.Arguments["angle"]);
        var axis = Assert.IsType<Call>(rotate.Arguments["axis"]);
        Assert.Equal(PlaneArguments.AxisThrough, axis.Operation);
        Assert.Equal("X through (0 mm, 0 mm, 5 mm)", PlaneArguments.Text(added.Graph, Registry, rotate.Id, axis, nameBefore: true));

        // By hand, a quarter turn about X through (0, 0, 5): y' = −(z − 5), z' = 5 + y, so Y −5 to 5 and Z −5 to 15.
        var worked = await Worked(added.Graph, rotate.Id);
        var bounds = BoundsOf(worked, rotate.Id);
        Near(-20, -5, -5, bounds.Minimum);
        Near(20, 5, 15, bounds.Maximum);

        // The Rotate selected, with the triad: its own ring, where the ring dragged was (it doesn't jump as it's added),
        // which edits it; no ring adds a second Rotate; its arrows and squares add a Move.
        var triad = Handles.For(worked, Registry, moving: true);
        var own = Assert.Single(triad, h => h.Angle);
        Assert.Null(own.Adds);
        Assert.Equal(90, own.Value);
        Assert.Equal((aboutX.Grip.From, aboutX.Grip.Way, aboutX.Grip.Zero), (own.Grip.From, own.Grip.Way, own.Grip.Zero));
        Assert.Equal(aboutX.Grip.Radius, own.Grip.Radius, 9);
        Assert.All(triad.Where(h => !h.Angle), h => Assert.Equal(Handles.MoveOperation, h.Adds));
        var again = Handles.Commit(worked, Registry, own, Handles.Written(own, 45m));
        Assert.Single(again.Graph.Nodes, n => n.Operation == "op.rotate");
        Assert.Equal(Degrees(45), again.Graph[rotate.Id].Arguments["angle"]);
        Assert.Equal(worked.History.Undo.Count + 1, again.History.Undo.Count);
    }

    [Fact]
    public async Task A_part_standing_on_an_axis_turns_about_that_axis_written_as_it_is_and_one_off_it_about_a_line_through_its_middle()
    {
        var box = Box("plate", 40, 20, 10);
        var s = await Worked(Graph.Of(box), box.Id);
        var aboutZ = Handles.For(s, Registry, moving: true).Single(h => h.Name == "Turn about Z");
        var added = Handles.Commit(s, Registry, aboutZ, Handles.Written(aboutZ, 30m));
        // The box's middle, (0, 0, 5), is on Z: the axis is Z itself, as a maker would write it.
        Assert.Equal(new Literal(AxisValue.Named("Z")!), Assert.Single(added.Graph.Nodes, n => n.Operation == "op.rotate").Arguments["axis"]);

        // Moved off to (30, −12.5, 0) first: about Z through its middle, (30, −12.5, 5), in the document's unit.
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(box.Id)), ("by", Literals.Vector(30, -12.5, 0))).WithName("moved");
        var t = await Worked(Graph.Of(box, moved), moved.Id);
        var ring = Handles.For(t, Registry, moving: true).Single(h => h.Name == "Turn about Z");
        Near(30, -12.5, 5, ring.Grip.From);
        var turned = Handles.Commit(t, Registry, ring, Handles.Written(ring, 30m));
        var rotate = Assert.Single(turned.Graph.Nodes, n => n.Operation == "op.rotate");
        Assert.Equal(new NodeReference(moved.Id), rotate.Arguments["shape"]);
        Assert.Equal("Z through (30 mm, -12.5 mm, 5 mm)", PlaneArguments.Text(turned.Graph, Registry, rotate.Id, rotate.Arguments["axis"], nameBefore: true));
        // Turned about its own middle, the middle stays where it was.
        var worked = await Worked(turned.Graph, rotate.Id);
        var bounds = BoundsOf(worked, rotate.Id);
        Assert.Equal(30, (bounds.Minimum.X + bounds.Maximum.X) / 2, 6);
        Assert.Equal(-12.5, (bounds.Minimum.Y + bounds.Maximum.Y) / 2, 6);
    }

    [Fact]
    public async Task A_square_adds_a_move_by_two_figures_in_one_step_and_on_that_move_edits_both_of_them()
    {
        var box = Box("cube", 10, 10, 10);
        var s = await Worked(Graph.Of(box), box.Id);
        var xy = Handles.For(s, Registry, moving: true).Single(h => h.Name == "Move in XY");
        Assert.Contains("Drag to add a Move after cube, moving it in XY", xy.Does(s.Graph), StringComparison.Ordinal);

        var added = Handles.Commit(s, Registry, xy, Handles.Written(xy, 12m), Handles.WrittenSecond(xy, 5m));
        Assert.Equal(s.History.Undo.Count + 1, added.History.Undo.Count);
        var move = Assert.Single(added.Graph.Nodes, n => n.Operation == "op.move");
        Assert.Equal(move.Id, added.Selected);
        Assert.Equal(new VectorValue(12, 5, 0), Literals.Value(move.Arguments["by"], Registry));

        // The Move selected: three arrows only, until the triad is asked for; with it, its own squares edit its By.
        var worked = await Worked(added.Graph, move.Id);
        Assert.Equal(3, Handles.For(worked, Registry).Count);
        var triad = Handles.For(worked, Registry, moving: true);
        var yz = triad.Single(h => h.Twofold && h.Grip.Part == "y");
        Assert.Null(yz.Adds);
        Assert.Equal(5, yz.Value);
        Assert.Equal(0, yz.Second);
        Assert.Equal($"Drag to change {Handles.Called(worked.Graph, move.Id)}'s By in YZ", yz.Does(worked.Graph));
        var again = Handles.Commit(worked, Registry, yz, Handles.Written(yz, 7m), Handles.WrittenSecond(yz, -3m));
        Assert.Single(again.Graph.Nodes, n => n.Operation == "op.move"); // no second Move
        Assert.Equal(new VectorValue(12, 7, -3), Literals.Value(again.Graph[move.Id].Arguments["by"], Registry));
        Assert.Equal(worked.History.Undo.Count + 1, again.History.Undo.Count);
        // The Move's rings add a Rotate after it, never another Move.
        Assert.All(triad.Where(h => h.Angle), h => Assert.Equal(Handles.RotateOperation, h.Adds));
    }

    [Fact]
    public async Task A_moves_squares_where_its_by_is_another_nodes_vector_are_not_dragged_and_say_why_and_its_rings_still_turn_it()
    {
        var box = Box("cube", 10, 10, 10);
        var offset = Node.Create("value.vector", 1, ("x", Mm(1)), ("y", Mm(4)), ("z", Mm(0))).WithName("offset");
        var move = Node.Create("op.move", 1, ("shape", new NodeReference(box.Id)), ("by", new NodeReference(offset.Id))).WithName("moved");
        var s = await Worked(Graph.Of(box, offset, move), move.Id);
        var triad = Handles.For(s, Registry, moving: true);
        // Its By is the vector node's: no arrow or square writes it, and each says what drives it.
        var by = triad.Where(h => h.Parameter.Name == "by").ToList();
        Assert.Equal(6, by.Count);
        Assert.All(by, h => Assert.Contains("is worked out (offset)", h.Unavailable, StringComparison.Ordinal));
        Assert.Equal(3, triad.Count(h => h.Adds == Handles.RotateOperation && h.Unavailable is null));
    }

    [Fact]
    public async Task A_box_in_a_list_is_turned_in_its_place_by_the_same_rule_as_a_move()
    {
        var box = Box("box", 40, 20, 10);
        var lid = Box("lid", 30, 16, 4);
        var parts = Node.Create(Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", box, lid));
        var s = await Worked(Graph.Of(parts), lid.Id);
        var before = GraphFile.Write(s.Graph);
        var ring = Handles.For(s, Registry, moving: true).Single(h => h.Name == "Turn about Z");
        var after = Handles.Commit(s, Registry, ring, Handles.Written(ring, 90m));
        var items = after.Graph[parts.Id].Blocks[^1].Nodes;
        Assert.Equal(2, items.Count);
        Assert.Equal("op.rotate", items[1].Operation);
        Assert.Equal("lid", items[1].Name); // the item keeps its name, and the lid as drawn moves out before the List
        Assert.Equal("lid_drawn", after.Graph.Nodes[0].Name);
        Assert.Equal(before, GraphFile.Write(Commands.Undo(after).Graph));
    }

    [Fact]
    public async Task Steps_added_in_turn_to_a_lists_item_are_named_for_what_they_are_and_only_the_part_as_drawn_is_drawn()
    {
        // A lid in a List turned, then moved, then turned again by the triad: each step takes the lid's slot, and what it
        // moves out is the part as drawn (lid_drawn) the first time, then the step before, named after the lid by its
        // operation's stem (lid_rotated, lid_moved), as the app names a new node of its kind.
        var box = Box("box", 40, 20, 10);
        var lid = Box("lid", 30, 16, 4);
        var parts = Node.Create(Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", box, lid));
        var s = await Worked(Graph.Of(parts), lid.Id);
        foreach (var name in new[] { "Turn about Z", "Move along X", "Turn about X" })
        {
            var handle = Handles.For(s, Registry, moving: true).Single(h => h.Name == name);
            var after = Handles.Commit(s, Registry, handle, Handles.Written(handle, handle.Angle ? 30m : 5m));
            Assert.Equal(Items(after, parts)[1].Id, after.Selected);
            s = await Worked(after.Graph, after.Selected!.Value);
        }

        Assert.Equal(["lid_drawn", "lid_rotated", "lid_moved", "parts"], s.Graph.Nodes.Select(n => n.Name));
        Assert.Equal(["part.box", "op.rotate", "op.move"], s.Graph.Nodes.Take(3).Select(n => n.Operation));
        var item = Items(s, parts)[1];
        Assert.Equal(("lid", "op.rotate"), (item.Name, item.Operation));
        Assert.Equal(new NodeReference(s.Graph.Nodes[2].Id), item.Arguments["shape"]);

        // Deleting the last step puts the one before back in its slot, by its name, as it stood before.
        var deleted = Commands.DeleteNode(s, item.Id, Registry);
        Assert.Equal(["lid_drawn", "lid_rotated", "parts"], deleted.Graph.Nodes.Select(n => n.Name));
        Assert.Equal(("lid", "op.move"), (Items(deleted, parts)[1].Name, Items(deleted, parts)[1].Operation));
        Assert.Contains("lid goes back into parts as it stood before this step", deleted.Told?.Said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_lid_turned_in_its_place_then_put_on_its_box_moves_the_turn_out_named_lid_rotated_by_the_same_rule()
    {
        // Place against and the triad share the rule (Commands.InItsPlace): the lid turned in its List, then put on the
        // box, moves the Rotate out of the slot named for what it is; the part as drawn keeps lid_drawn.
        var box = Box("box", 40, 20, 10);
        var lid = Box("lid", 30, 16, 4);
        var parts = Node.Create(Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", box, lid));
        var s = await Worked(Graph.Of(parts), lid.Id);
        var ring = Handles.For(s, Registry, moving: true).Single(h => h.Name == "Turn about Z");
        s = await Worked(Handles.Commit(s, Registry, ring, Handles.Written(ring, 90m)).Graph, lid.Id);
        var turned = Items(s, parts)[1];
        Assert.Equal(("lid", "op.rotate"), (turned.Name, turned.Operation));
        var put = Commands.AddPlacement(s, Registry, new PlacedPick(turned.Id, Kerf.Swarf.Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).First()"), null),
                                        new PlacedPick(box.Id, Kerf.Swarf.Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null), "on");
        Assert.Equal(["lid_drawn", "lid_rotated", "parts"], put.Graph.Nodes.Select(n => n.Name));
        Assert.Equal(("lid", BuiltIn.PlaceAgainst), (Items(put, parts)[1].Name, Items(put, parts)[1].Operation));
        Assert.True(put.Told?.InPlaceStep);
        var told = Telling.Text(put.Graph, Registry, put.Told!);
        Assert.Contains("lid_rotated sits before parts", told, StringComparison.Ordinal);
        Assert.DoesNotContain("as drawn", told, StringComparison.Ordinal);
    }

    private static IReadOnlyList<Node> Items(AppState s, Node list) => [.. s.Graph[list.Id].Blocks[^1].Nodes];

    [Fact]
    public void A_figure_not_snapped_is_written_to_the_figures_the_app_shows_never_a_floats_tail()
    {
        // An Alt-drag's ring said 37.29999 (a float's): written as the 37.3 the label shows.
        var ring = new Handle
        {
            Node = new NodeId("n"), Parameter = Registry.Find("op.rotate")!.Parameter("angle")!, Grip = new Grip(GripKind.Turn, default, new Kerf.Geometry.Vector3D(0, 0, 1)),
            Value = 0, Name = "Angle", Writes = new NodeId("n"), WritesParameter = "angle", Unit = NumberUnit.Degree,
        };
        Assert.Equal(37.3m, Handles.Unsnapped(ring, 37.29999237060547));
        Assert.Equal("37.3°", ring.Shown(37.29999237060547));
    }

    [Fact]
    public async Task A_slide_snapped_to_a_named_position_that_is_no_round_figure_is_written_exactly_and_is_still_that_position()
    {
        // A lid 30.123456 long on a box 40 long: its edges in line at a slide of ±4.938272 mm, more figures than are shown.
        var box = Box("box", 40, 20, 10);
        var lid = Box("lid", 30.123456, 16, 4);
        var placed = Commands.AddPlacement(AppState.Empty with { Graph = Graph.Of(box, lid) }, Registry,
            new PlacedPick(lid.Id, Kerf.Swarf.Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).First()"), null),
            new PlacedPick(box.Id, Kerf.Swarf.Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null), "on");
        var s = await Worked(placed.Graph, placed.Selected!.Value);
        var slide = Handles.For(s, Registry).Single(h => h.Parameter.Name == "slide-x");
        var edges = slide.Grip.Snaps.First(n => n.Name == "edges in line" && n.Value > 0);
        Assert.Equal(4.938272, edges.Value, 6);

        // A drag that comes within half a step of it takes it, and writes its own figure, not 4.9383.
        var (typed, named) = Handles.Dragged(slide, edges.Value + 0.1, 0.5m, exact: false);
        Assert.Equal("edges in line", named?.Name);
        var after = await Worked(Handles.Commit(s, Registry, slide, Handles.Written(slide, typed)).Graph, placed.Selected!.Value);
        var now = Handles.For(after, Registry).Single(h => h.Parameter.Name == "slide-x");
        Assert.Equal(edges.Value, now.Value, 9);
        Assert.StartsWith("At edges in line", Handles.Positions(now, now.Value), StringComparison.Ordinal);

        // Centred is nought: written so, it stays centred when the box changes size.
        var (centre, _) = Handles.Dragged(slide, 0.1, 0.5m, exact: false);
        Assert.Equal(0m, centre);
        var centred = Handles.Commit(s, Registry, slide, Handles.Written(slide, centre));
        var bigger = await Worked(centred.Graph.Replace(centred.Graph[box.Id].WithArgument("length", Mm(55))), placed.Selected!.Value);
        var shown = Handles.For(bigger, Registry).Single(h => h.Parameter.Name == "slide-x");
        Assert.StartsWith("At centred", Handles.Positions(shown, shown.Value), StringComparison.Ordinal);
        // A free drag (Alt) is written to the figures shown.
        Assert.Equal(4.9383m, Handles.Dragged(slide, edges.Value, 0.5m, exact: true).Typed);
    }

    [Fact]
    public async Task A_holes_depth_is_shown_only_when_asked_for()
    {
        var plate = Box("plate", 40, 20, 10);
        var hole = Node.Create("op.hole", 1, ("at", Literals.Vector(5, 0, 10)), ("target", new NodeReference(plate.Id)), ("size", new Literal(new ChoiceValue("custom"))),
            ("extent", new Literal(new ChoiceValue("to-depth"))), ("depth", Mm(6))).WithName("holes");
        var s = await Worked(Graph.Of(plate, hole), hole.Id);
        // Down the hole, inside the part wherever it is seen: it would take the clicks on the faces round it.
        Assert.Empty(Handles.For(s, Registry));
        Assert.True(Assert.Single(Handles.For(s, Registry, asked: "depth")).Grip.Asked);
        Assert.Single(Handles.For(s, Registry, asked: Handles.EveryAsked));
        Assert.Empty(Handles.For(s, Registry, asked: "diameter"));
    }

    [Theory]
    [InlineData("base")]
    [InlineData("centre")]
    public async Task A_boxs_sizes_are_arrows_out_to_its_faces(string align)
    {
        var box = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10)), ("align", new Literal(new ChoiceValue(align)))).WithName("plate");
        var s = await Worked(Graph.Of(box), box.Id);
        var sizes = Handles.For(s, Registry).ToDictionary(h => h.Parameter.Name);
        var b = BoundsOf(s, box.Id);
        var middle = (b.Minimum.Z + b.Maximum.Z) / 2;
        // Each tip on the face it sizes, at that face's middle: +X, +Y and the top.
        Near(b.Maximum.X, 0, middle, sizes["length"].Grip.At(40));
        Near(0, b.Maximum.Y, middle, sizes["width"].Grip.At(20));
        Near(0, 0, b.Maximum.Z, sizes["height"].Grip.At(10));
        // A millimetre of tip is two of a size centred across it (length and width; a centred height), one of one standing.
        Assert.Equal(2, sizes["length"].Grip.Per);
        Assert.Equal(align == "base" ? 1 : 2, sizes["height"].Grip.Per);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-6)]
    public async Task A_boxs_size_dragged_to_nought_or_past_it_is_written_with_its_error_as_typing_it_would(double figure)
    {
        var box = Box("plate", 40, 20, 10);
        var s = await Worked(Graph.Of(box), box.Id);
        var length = Handles.For(s, Registry).Single(h => h.Parameter.Name == "length");
        var after = Handles.Commit(s, Registry, length, Handles.Written(length, (decimal)figure));
        Assert.Equal(Mm(figure), after.Graph[box.Id].Arguments["length"]);
        var worked = await Worked(after.Graph, box.Id);
        var error = Assert.IsType<ErrorValue>(worked.ResultOf(box.Id));
        Assert.Contains("Length", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_holes_depth_is_an_arrow_down_the_hole_from_its_point_and_nought_is_its_error()
    {
        var plate = Box("plate", 40, 20, 10);
        var hole = Node.Create("op.hole", 1, ("at", Literals.Vector(5, 0, 10)), ("target", new NodeReference(plate.Id)), ("size", new Literal(new ChoiceValue("custom"))),
            ("extent", new Literal(new ChoiceValue("to-depth"))), ("depth", Mm(6))).WithName("holes");
        var s = await Worked(Graph.Of(plate, hole), hole.Id);
        Assert.IsType<PartValue>(s.ResultOf(hole.Id));
        var depth = Assert.Single(Handles.For(s, Registry, asked: "depth"));
        Assert.Equal("depth", depth.Parameter.Name);
        // From the point on the top, straight down into the plate: its tip at the hole's bottom, 6 mm down.
        Near(5, 0, 10, depth.Grip.From);
        Assert.Equal(-1, depth.Grip.Way.Z, 9);
        Assert.Equal(4, depth.Grip.At(6).Z, 9);

        var deeper = Handles.Commit(s, Registry, depth, Handles.Written(depth, 8m));
        Assert.Equal(Mm(8), deeper.Graph[hole.Id].Arguments["depth"]);
        var nought = Handles.Commit(s, Registry, depth, Handles.Written(depth, 0m));
        Assert.IsType<ErrorValue>((await Worked(nought.Graph, hole.Id)).ResultOf(hole.Id));

        // Right through, Depth isn't used: no handle.
        var through = await Worked(s.Graph.Replace(s.Graph[hole.Id].WithArgument("extent", new Literal(new ChoiceValue("through")))), hole.Id);
        Assert.Empty(Handles.For(through, Registry, asked: "depth"));
    }
}
