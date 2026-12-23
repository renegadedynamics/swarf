using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Which way an axis taken from an edge or a face points, in the app (D10): written in by the edit that picks it, kept by
/// every edit after, said anew by picking again, and never lost unsaid.</summary>
public sealed class AxisWaysStateTests
{
    private static readonly Registry Registry = Registry.Default;

    private const string Level = ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()"; // a level edge along X
    private const string Upright = ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()";

    private static Node N(string operation, params (string, Argument)[] arguments) => Assembled.N(operation, arguments);

    private static readonly Node Plate = Assembled.Box("plate", 60, 30, 10);
    private static readonly Node Peg = Assembled.Box("peg", 5, 6, 7);
    private static readonly Node Turn = N("op.rotate", ("shape", Assembled.Ref(Peg)), ("angle", Assembled.Deg(90))).WithName("turn");

    // A state with its graph worked out, and with what each selector selected, as the app has it.
    private static async Task<AppState> Now(AppState s)
    {
        var told = new Dictionary<SelectorPlace, Value>();
        var results = await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken, onSelection: r =>
        {
            lock (told)
            {
                told[r.Place] = r.Value;
            }
        });
        return Commands.WithResults(s, s.Graph, results, evaluating: false, told);
    }

    private static Task<AppState> Start(params Node[] nodes) => Now(AppState.Empty with { Graph = Graph.Of(nodes.Length == 0 ? [Plate, Peg, Turn] : nodes), Selected = nodes.Length == 0 ? Turn.Id : nodes[^1].Id });

    private static AppState Use(AppState s, string steps, NodeId? node = null, string parameter = "axis") =>
        Commands.UseSelection(s, Registry, node ?? Turn.Id, parameter, Selects.Edges, SelectorSteps.Parse(steps), null, Plate.Id);

    private static string? Way(AppState s, NodeId? node = null, string parameter = "axis") => AxisWays.KeyOf(AxisWays.PointsOf(s.Graph[node ?? Turn.Id], parameter));

    private static ErrorValue Refused(AppState s, NodeId? node = null)
    {
        var e = Assert.IsType<ErrorValue>(s.ResultOf(node ?? Turn.Id));
        Assert.Equal(KeptWays.BadAxis, e.Code);
        return e;
    }

    // Where a node's solid is: the least corner of the box round it.
    private static Point3D Corner(AppState s, NodeId node) => Assert.IsType<PartValue>(s.ResultOf(node)).Part.Bounds().Value.Minimum;

    [Fact]
    public async Task The_edit_that_picks_an_edge_writes_the_way_it_runs_in_with_it_in_one_step()
    {
        var before = await Start();
        var s = Use(before, Level);
        Assert.Equal("plus-x", Way(s));
        Assert.IsType<PartValue>((await Now(s)).ResultOf(Turn.Id));
        Assert.Same(before.Graph, Commands.Undo(s).Graph);
        Assert.Equal("plus-x", Way(Commands.Redo(Commands.Undo(s))));

        // Saved and opened, it says the same.
        var text = GraphFile.Write(s.Graph);
        Assert.Contains("\"plus-x\"", text, StringComparison.Ordinal);
        Assert.Equal(text, GraphFile.Write(GraphFile.Read(text)));
    }

    [Fact]
    public async Task Turned_round_it_stays_round_until_it_is_picked_again()
    {
        var s = await Now(Use(await Start(), Level));
        Assert.Equal(("minus-x", true), AxisWays.Offered(s, s.Graph[Turn.Id], "axis"));
        s = await Now(AxisWays.Point(s, Turn.Id, "axis", "minus-x"));
        Assert.Equal("minus-x", Way(s));
        Assert.IsType<PartValue>(s.ResultOf(Turn.Id));

        // Another rule for the same input, typed or chosen in its steps, is the same axis meant.
        Assert.Equal("minus-x", Way(Commands.SetSteps(s, Turn.Id, "axis", SelectorSteps.Parse(Level.Replace("Axis.Y).Last", "Axis.Y).First", StringComparison.Ordinal)))));
        Assert.Equal("minus-x", Way(Commands.Remember(s, Turn.Id, "axis")));

        // Picked again it is said anew, whether it is another edge or the same one.
        Assert.Equal("plus-x", Way(Use(s, Level)));
        Assert.Equal("plus-z", Way(Use(s, Upright)));
    }

    [Fact]
    public async Task A_rule_that_finds_an_edge_square_to_the_way_is_an_error_with_one_button_out()
    {
        var s = await Now(Use(await Start(), Level));
        s = await Now(Commands.SetSteps(s, Turn.Id, "axis", SelectorSteps.Parse(Upright)));
        Assert.Equal("plus-x", Way(s));
        var e = Refused(s);
        Assert.Equal("axis", e.Input);
        Assert.Contains("+Z", e.Try, StringComparison.Ordinal);
        Assert.Equal(("plus-z", false), AxisWays.Offered(s, s.Graph[Turn.Id], "axis"));
        Assert.IsType<PartValue>((await Now(AxisWays.Point(s, Turn.Id, "axis", "plus-z"))).ResultOf(Turn.Id));
    }

    [Fact]
    public async Task A_file_with_no_way_said_is_refused_and_no_other_edit_fills_it_in()
    {
        var bare = Turn.WithArgument("axis", Sel.Edges(Assembled.Ref(Plate), Level));
        var s = await Start(Plate, Peg, bare);
        Assert.Contains("nothing says which", Refused(s).Message, StringComparison.Ordinal);
        s = await Now(Commands.SetArgument(s, Turn.Id, "angle", Assembled.Deg(30), Registry));
        Refused(s);
        Assert.Equal(("plus-x", false), AxisWays.Offered(s, s.Graph[Turn.Id], "axis"));
        Assert.Equal("plus-x", Way(AxisWays.Point(s, Turn.Id, "axis", "plus-x")));
    }

    [Fact]
    public async Task An_edge_that_isnt_worked_out_when_it_is_given_is_refused_and_not_guessed()
    {
        var s = AppState.Empty with { Graph = Graph.Of(Plate, Peg, Turn), Selected = Turn.Id };
        s = Commands.SetArgument(s, Turn.Id, "axis", Sel.Edges(Assembled.Ref(Plate), Level), Registry);
        Assert.Null(Way(s));
        Refused(await Now(s));
    }

    [Fact]
    public async Task What_a_node_gives_is_written_in_with_its_way_as_a_pick_is()
    {
        var edges = N("select.edges", ("select", Sel.Edges(Assembled.Ref(Plate), Level))).WithName("rim");
        var s = Commands.SetArgument(await Start(Plate, Peg, edges, Turn), Turn.Id, "axis", Assembled.Ref(edges), Registry);
        Assert.Equal("plus-x", Way(s));
        Assert.IsType<PartValue>((await Now(s)).ResultOf(Turn.Id));

        // An axis node needs none, and an Axis of an edge fills its own.
        var axis = N(BuiltIn.AxisOfEdgeId).WithName("hinge");
        s = await Start(Plate, Peg, axis, Turn);
        s = Commands.SetArgument(s, axis.Id, "edge", Sel.Edges(Assembled.Ref(Plate), Level), Registry);
        Assert.Equal("plus-x", Way(s, axis.Id, "edge"));
        s = Commands.SetArgument(await Now(s), Turn.Id, "axis", Assembled.Ref(axis), Registry);
        Assert.Equal(Assembled.Ref(axis), s.Graph[Turn.Id].Arguments["axis"]);
        Assert.IsType<PartValue>((await Now(s)).ResultOf(Turn.Id));
    }

    [Fact]
    public async Task Copied_pasted_duplicated_or_left_by_a_deleted_step_it_keeps_its_way()
    {
        var s = await Now(AxisWays.Point(await Now(Use(await Start(), Level)), Turn.Id, "axis", "minus-x"));
        var (pasted, refused) = Commands.Paste(s, Registry, Clip.Of(s.Graph, Turn.Id)!);
        Assert.Null(refused);
        Assert.Equal("minus-x", Way(pasted, pasted.Selected));
        var twin = Commands.Duplicate(s, Registry, Turn.Id);
        Assert.Equal("minus-x", Way(twin, twin.Selected));

        // The step its edge is of deleted or suppressed: the rule is of the solid before, and the way with it.
        var round = N("op.fillet", ("edges", Sel.Edges(Assembled.Ref(Plate), ".ParallelTo(Axis.Z)")), ("radius", Assembled.Mm(1))).WithName("round");
        var of = Turn.WithArgument("axis", Sel.Pointing(Sel.Edges(Assembled.Ref(round), ".Where(GeomType.Line)." + Level.TrimStart('.')), "minus-x"));
        s = await Start(Plate, Peg, round, of);
        Assert.IsType<PartValue>(s.ResultOf(Turn.Id));
        var deleted = await Now(Commands.DeleteNode(s, round.Id, Registry));
        Assert.Equal("minus-x", Way(deleted));
        Assert.IsType<PartValue>(deleted.ResultOf(Turn.Id));
        var suppressed = await Now(Commands.Suppress(s, round.Id, true));
        Assert.Equal("minus-x", Way(suppressed));
        Assert.IsType<PartValue>(suppressed.ResultOf(Turn.Id));
    }

    [Fact]
    public async Task An_edge_tilted_a_hair_either_side_turns_what_is_turned_about_it_the_same_way()
    {
        var tilted = N("op.rotate", ("shape", Assembled.Ref(Plate)), ("axis", new Literal(AxisValue.Named("Y")!)), ("angle", Assembled.Deg(0))).WithName("tilted");
        var s = await Start(Plate, Peg, tilted, Turn);
        // An edge along X by its number, which a tilt doesn't change, where a rule of what is parallel to X would find none.
        var along = Enumerable.Range(0, 12).Select(n => $".Numbered({n})").First(n => AxisWays.Picked(s, tilted.Id, Sel.Edges(Assembled.Ref(tilted), n)) == "plus-x");
        s = await Now(Commands.UseSelection(s, Registry, Turn.Id, "axis", Selects.Edges, SelectorSteps.Parse(along), null, tilted.Id));
        var level = Corner(s, Turn.Id);
        foreach (var hair in new[] { 0.001, -0.001 })
        {
            var now = await Now(Commands.SetArgument(s, tilted.Id, "angle", Assembled.Deg(hair), Registry));
            Assert.True(Corner(now, Turn.Id).DistanceTo(level) < 0.01, $"tilted {hair}°");
        }
    }

    [Fact]
    public async Task Turned_past_square_in_one_step_it_points_the_way_it_says_and_what_it_was_picked_of_says_it_changed()
    {
        var tilted = N("op.rotate", ("shape", Assembled.Ref(Plate)), ("axis", new Literal(AxisValue.Named("Y")!)), ("angle", Assembled.Deg(0))).WithName("tilted");
        var s = await Start(Plate, Peg, tilted, Turn);
        var along = Enumerable.Range(0, 12).Select(n => $".Numbered({n})").First(n => AxisWays.Picked(s, tilted.Id, Sel.Edges(Assembled.Ref(tilted), n)) == "plus-x");
        var steps = SelectorSteps.Parse(along);
        var expect = Selectors.Picked(((PartValue)s.ResultOf(tilted.Id)!).Part, Selects.Edges, steps);
        s = await Now(Commands.UseSelection(s, Registry, Turn.Id, "axis", Selects.Edges, steps, expect, tilted.Id));
        var way = Assert.IsType<Axis3D>(PlaneArguments.Derived(s, Turn.Id, s.Graph[Turn.Id].Arguments["axis"])).Direction;
        Assert.True(way.X > 0.99);
        s = await Now(Commands.SetArgument(s, tilted.Id, "angle", Assembled.Deg(120), Registry));
        way = Assert.IsType<Axis3D>(PlaneArguments.Derived(s, Turn.Id, s.Graph[Turn.Id].Arguments["axis"])).Direction;
        Assert.True(way.X > 0.4); // still towards +X, as its choice says, though the edge was carried past it
        Assert.Contains(s.ResultOf(Turn.Id)!.Warnings, w => w.Code == BuiltIn.SelectionChanged);
    }

    [Fact]
    public async Task In_a_loop_and_in_a_function_the_way_is_kept_with_the_edge()
    {
        // About an edge of what the loop has so far, which every pass takes up again: the turn goes on the one way.
        var way = AxisWays.Picked(await Start(Plate), Plate.Id, Sel.Edges(Assembled.Ref(Plate), ".Numbered(0)"))!;
        var step = N("op.rotate").WithName("step");
        var loop = N("flow.repeat", ("count", new Literal(new NumberValue(3, Dimension.None))), ("from", Assembled.Ref(Plate))).WithBlocks(Block.Of("body", step)).WithName("again");
        step = step.WithArgument("shape", Assembled.Ref(loop)).WithArgument("angle", Assembled.Deg(10)).WithArgument("axis", Sel.Pointing(Sel.Edges(Assembled.Ref(loop), ".Numbered(0)"), way));
        loop = loop with { Blocks = [Block.Of("body", step)] };
        var s = await Start(Plate, loop);
        var about = AxisWays.Written(true, Sel.Edges(Assembled.Ref(Plate), ".Numbered(0)"), AxisWays.Way(way));
        var once = N("op.rotate", ("shape", Assembled.Ref(Plate)), ("axis", about), ("angle", Assembled.Deg(30)));
        var whole = await Start(Plate, once);
        Assert.True(Corner(s, loop.Id).DistanceTo(Corner(whole, once.Id)) < 1e-6);

        // A function given the edges: what it takes them as says the way.
        var edges = N("select.edges", ("select", Sel.Edges(Assembled.Ref(Plate), Level))).WithName("rim");
        var inside = N("op.rotate", ("shape", new Input("solid")), ("axis", AxisWays.Written(true, new Input("rim"), AxisWays.Way("minus-x"))), ("angle", Assembled.Deg(90)));
        var function = new Function("fn.swing", "Swing", [new FunctionInput("solid", ValueKind.Part), new FunctionInput("rim", ValueKind.Edges)], [inside]);
        var call = N("fn.swing", ("solid", Assembled.Ref(Peg)), ("rim", Assembled.Ref(edges)));
        var graph = Graph.Of(Plate, Peg, edges, call) with { Functions = [function] };
        var turned = await Now(AppState.Empty with { Graph = graph });
        Assert.IsType<PartValue>(turned.ResultOf(call.Id));
        Assert.Equal(GraphFile.Write(graph), GraphFile.Write(GraphFile.Read(GraphFile.Write(graph))));
    }

    [Fact]
    public async Task Two_round_faces_put_in_line_are_given_their_ways_when_that_is_asked_and_flat_ones_none()
    {
        var (rod, hole) = (N("part.cylinder", ("diameter", Assembled.Mm(6)), ("height", Assembled.Mm(30))).WithName("rod"), N("part.cylinder", ("diameter", Assembled.Mm(8)), ("height", Assembled.Mm(10))).WithName("sleeve"));
        Selector Round(Node of) => Sel.Faces(Assembled.Ref(of), ".Where(GeomType.Cylinder)");
        var place = N(BuiltIn.PlaceAgainst);
        var s = await Start(rod, hole, place);
        s = Commands.Edit(s, s.Graph.Replace(place.WithArgument("face", Round(rod)).WithArgument("against", Round(hole))));
        Assert.Null(Way(s, place.Id, "face")); // On it: nothing to ask
        s = Commands.SetArgument(await Now(s), place.Id, "how", new Literal(new ChoiceValue("axes")), Registry);
        Assert.Equal(("plus-z", "plus-z"), (Way(s, place.Id, "face"), Way(s, place.Id, "against")));
        Assert.IsType<PartValue>((await Now(s)).ResultOf(place.Id));

        // Made from two picks, as the picks' Align axes makes one, and an axis made from one.
        var (mine, theirs) = (new PlacedPick(rod.Id, SelectorSteps.Parse(".Where(GeomType.Cylinder)"), null), new PlacedPick(hole.Id, SelectorSteps.Parse(".Where(GeomType.Cylinder)"), null));
        var made = Commands.AddPlacement(await Start(rod, hole), Registry, mine, theirs, "axes");
        Assert.Equal(("plus-z", "plus-z"), (Way(made, made.Selected, "face"), Way(made, made.Selected, "against")));
        made = Commands.AddForSelection(await Start(rod, hole), Registry, BuiltIn.AxisOfFaceId, Selects.Faces, SelectorSteps.Parse(".Where(GeomType.Cylinder)"), null, rod.Id);
        Assert.Equal("plus-z", Way(made, made.Selected, "face"));

        var bare = place.WithArgument("face", Round(rod)).WithArgument("against", Round(hole)).WithArgument("how", new Literal(new ChoiceValue("axes")));
        Assert.Equal(BuiltIn.PlaceFacePoints, Refused(await Start(rod, hole, bare), place.Id).Input);
    }

    [Fact]
    public async Task An_edge_through_a_point_has_its_way_filled_too_and_a_written_axis_none()
    {
        var s = await Start();
        var through = new Call("axis.through", 1, Node.Args(("axis", Sel.Edges(Assembled.Ref(Plate), Level)), ("point", Literals.Vector(1, 2, 3))));
        s = Commands.SetArgument(s, Turn.Id, "axis", through, Registry);
        Assert.Equal("plus-x", AxisWays.KeyOf(AxisWays.Taken(((Call)s.Graph[Turn.Id].Arguments["axis"]).Arguments["axis"])!.Value.Points));
        Assert.IsType<PartValue>((await Now(s)).ResultOf(Turn.Id));
        s = Commands.SetArgument(s, Turn.Id, "axis", new Literal(AxisValue.Named("Y")!), Registry);
        Assert.Null(AxisWays.Offered(await Now(s), s.Graph[Turn.Id], "axis"));
    }
}
