using System.Collections.Concurrent;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// An axis taken from an edge or a round face whose line has turned (D10): it keeps the way it was given, which may by then be the
/// other way along the line, so the node says that the line has turned, once, until it is answered. And the way of an edge given
/// before it was known, and of one picked back while choosing.
/// </summary>
public sealed class AxisTurnedTests
{
    private static readonly Registry Registry = Registry.Default;
    private const string Round = ".Where(GeomType.Cylinder)", Turned = "from the one it was (an axis";
    private const string Level = ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()";

    private static Node N(string operation, params (string, Argument)[] arguments) => Assembled.N(operation, arguments);

    private static readonly Node Plate = Assembled.Box("plate", 60, 30, 10), Peg = Assembled.Box("peg", 5, 6, 7);
    private static readonly Node Drill = N("part.cylinder", ("diameter", Assembled.Mm(8)), ("height", Assembled.Mm(40))).WithName("drill");
    private static readonly Node There = N("op.move", ("shape", Assembled.Ref(Drill)), ("by", Literals.Vector(10, 0, -10))).WithName("there");
    private static readonly Node Bored = N("op.cut", ("target", Assembled.Ref(Plate)), ("tool", Assembled.Ref(There))).WithName("bored");
    private static readonly Node Lid = N("op.rotate", ("shape", Assembled.Ref(Bored)), ("axis", new Literal(AxisValue.Named("X")!)), ("angle", Assembled.Deg(0))).WithName("lid");
    private static readonly Node Turn = N("op.rotate", ("shape", Assembled.Ref(Peg)), ("angle", Assembled.Deg(90))).WithName("turn");
    private static readonly Node Row = N("op.pattern-line", ("shape", Assembled.Ref(Peg)), ("count", new Literal(new NumberValue(2, Dimension.None))), ("spacing", Assembled.Mm(100))).WithName("row");
    private static readonly Node Rod = N("part.cylinder", ("diameter", Assembled.Mm(8)), ("height", Assembled.Mm(30))).WithName("rod");
    private static readonly Node Fit = N(BuiltIn.PlaceAgainst, ("how", new Literal(new ChoiceValue("axes")))).WithName("fit");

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

    private static Task<AppState> Start(params Node[] nodes) => Now(AppState.Empty with { Graph = Graph.Of(nodes), Selected = nodes[^1].Id });

    private static Selector Pick(AppState s, Node of, string steps, Selects selects = Selects.Faces)
    {
        var rule = SelectorSteps.Parse(steps);
        return Selectors.Make(selects, rule, Assembled.Ref(of), Selectors.Picked(Assert.IsType<PartValue>(s.ResultOf(of.Id)).Part, selects, rule));
    }

    private static Task<AppState> Angle(AppState s, double angle) => Now(Commands.SetArgument(s, Lid.Id, "angle", Assembled.Deg(angle), Registry));

    private static List<string> Said(AppState s, NodeId node) => [.. s.ResultOf(node)!.Warnings.Where(w => w.Code == BuiltIn.SelectionChanged && !w.IsCarried).Select(w => w.Message)];

    private static string? Way(AppState s, NodeId? node = null, string parameter = "axis") => AxisWays.KeyOf(AxisWays.PointsOf(s.Graph[node ?? Turn.Id], parameter));

    // The bored plate, its bore the axis of a turn, of a pattern along it, and what a rod is put in line with.
    private static async Task<AppState> Bore()
    {
        var s = await Start(Plate, Drill, There, Bored, Lid, Peg, Turn, Row, Rod, Fit);
        s = Commands.SetArgument(s, Turn.Id, "axis", Pick(s, Lid, Round), Registry);
        s = Commands.SetArgument(await Now(s), Row.Id, "direction", Pick(await Now(s), Lid, Round), Registry);
        s = await Now(s);
        s = await Now(Commands.SetArgument(s, Fit.Id, "face", Pick(s, Rod, Round), Registry));
        s = await Now(Commands.SetArgument(s, Fit.Id, "against", Pick(s, Lid, Round), Registry));
        Assert.Equal("plus-z", Way(s));
        Assert.Equal("plus-z", Way(s, Fit.Id, "against"));
        return s;
    }

    [Theory]
    [InlineData(100)]
    [InlineData(120)]
    [InlineData(140)]
    public async Task Carried_past_square_in_one_step_every_axis_taken_from_the_bore_says_so_once(double angle)
    {
        var s = await Bore();
        foreach (var node in new[] { Turn, Row, Fit })
        {
            Assert.Empty(Said(s, node.Id));
        }

        s = await Angle(s, angle);
        foreach (var node in new[] { Turn, Row, Fit })
        {
            Assert.IsNotType<ErrorValue>(s.ResultOf(node.Id));
            var said = Assert.Single(Said(s, node.Id));
            Assert.Contains($"a line {180 - angle}° {Turned}", said, StringComparison.Ordinal);
            Assert.Contains("check which way it points", said, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("Axis: Face:", Said(s, Turn.Id)[0], StringComparison.Ordinal);
        // Kept as it was written: the way is never changed for the maker.
        Assert.Equal("plus-z", Way(s));

        // Answered by putting the plate back, by remembering, and by picking again.
        Assert.Empty(Said(await Angle(s, 0), Turn.Id));
        var remembered = await Now(Commands.Remember(s, Turn.Id, "axis"));
        Assert.Empty(Said(remembered, Turn.Id));
        Assert.Equal("plus-z", Way(remembered));
        Assert.Single(Said(remembered, Row.Id));
        Assert.Empty(Said(await Now(Commands.SetArgument(s, Turn.Id, "axis", Pick(s, Lid, Round), Registry)), Turn.Id));
    }

    [Fact]
    public async Task Turned_a_little_or_end_for_end_nothing_is_said()
    {
        var s = await Bore();
        foreach (var angle in new[] { 5.0, 20, 29 })
        {
            Assert.Empty(Said(await Angle(s, angle), Turn.Id));
        }

        // What can't be told (D10): a line turned end for end is the same line.
        Assert.Empty(Said(await Angle(s, 180), Turn.Id));
    }

    [Fact]
    public async Task What_a_selection_warned_of_already_is_said_in_the_one_warning_with_the_line()
    {
        var s = await Start(Plate, Drill, There, Bored, Lid, Peg, Turn);
        s = await Now(Commands.SetArgument(s, Turn.Id, "axis", Pick(s, Lid, Level, Selects.Edges), Registry));
        s = await Now(Commands.SetArgument(s, Lid.Id, "axis", new Literal(AxisValue.Named("Z")!), Registry));
        s = await Angle(s, 30);
        Assert.True(Said(s, Turn.Id).Count <= 1);
        s = await Now(Commands.SetSteps(s, Turn.Id, "axis", SelectorSteps.Parse(".Numbered(0)")));
        Assert.True(Said(s, Turn.Id).Count <= 1);
    }

    [Fact]
    public async Task An_edge_that_is_no_axis_turned_with_its_part_is_never_warned_of()
    {
        var fillet = N("op.fillet", ("radius", Assembled.Mm(1))).WithName("soft");
        var s = await Start(Plate, Drill, There, Bored, Lid, fillet);
        s = await Now(Commands.SetArgument(s, fillet.Id, "edges", Pick(s, Lid, ".Numbered(3)", Selects.Edges), Registry));
        Assert.Empty(Said(s, fillet.Id));
        Assert.DoesNotContain(Said(await Angle(s, 60), fillet.Id), m => m.Contains(Turned, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_line_is_saved_and_a_file_from_before_it_says_that_it_isnt_known_until_it_is_remembered()
    {
        var s = await Bore();
        var text = GraphFile.Write(s.Graph);
        Assert.Contains("\"line\"", text, StringComparison.Ordinal);
        Assert.Equal(text, GraphFile.Write(GraphFile.Read(text)));

        var axis = Assert.IsType<Call>(s.Graph[Turn.Id].Arguments["axis"]);
        var from = Assert.IsType<Selector>(axis.Arguments["face"]);
        var old = s.Graph[Turn.Id].WithArgument("axis", axis with { Arguments = axis.Arguments.SetItem("face", Selectors.Make(from.Selects, from.Steps, from.Of, from.Expect! with { Line = null })) });
        s = await Now(s with { Graph = s.Graph.Replace(old) });
        Assert.Contains("isn't recorded", Assert.Single(s.ResultOf(Turn.Id)!.Warnings).Message, StringComparison.Ordinal);
        Assert.Empty((await Now(Commands.Remember(s, Turn.Id, "axis"))).ResultOf(Turn.Id)!.Warnings);

        // Pointing it is saying which way it runs: remembered with it, not asked again.
        Assert.Empty((await Now(AxisWays.Point(s, Turn.Id, "axis", "minus-z"))).ResultOf(Turn.Id)!.Warnings);
    }

    [Fact]
    public async Task While_choosing_the_way_of_the_edge_it_began_with_comes_back_with_the_edge()
    {
        var s = await Start(Plate, Peg, Turn);
        var part = Assert.IsType<PartValue>(s.ResultOf(Plate.Id)).Part;
        var rules = Choose.Suggest(part, Selects.Edges, [11]);
        s = await Now(Commands.UseSelection(s, Registry, Turn.Id, "axis", Selects.Edges, rules[0], Selectors.Picked(part, Selects.Edges, rules[0]), Plate.Id));
        var round = KeptWays.Other(Way(s)!);
        s = await Now(AxisWays.Point(s, Turn.Id, "axis", round));

        ElementRef Edge(int i) => new(Plate.Id.Value, ElementKind.Edge, i);
        var chosen = Choose.Start(s, Registry, Turn.Id, "axis");
        chosen = await Now(Choose.Click(chosen, Edge(6), part));
        chosen = await Now(Choose.Click(chosen, Edge(6), part));
        Assert.Equal(round, Way(Choose.Finish(chosen)));

        Assert.True(rules.Count > 1);
        var other = Choose.Rule(Choose.Start(s, Registry, Turn.Id, "axis"), Choose.Start(s, Registry, Turn.Id, "axis").Picked!, rules[1], Selectors.Picked(part, Selects.Edges, rules[1]), rules);
        Assert.Same(s.Graph, other.Graph); // not the choice's own picks: nothing done
        var began = Choose.Start(s, Registry, Turn.Id, "axis");
        other = Choose.Rule(began, began.Picked!, rules[1], Selectors.Picked(part, Selects.Edges, rules[1]), rules);
        Assert.NotSame(s.Graph, other.Graph);
        Assert.Equal(round, Way(other));

        // Another edge is given a way of its own.
        var another = Choose.Click(Choose.Click(began, Edge(11), part), Edge(6), part);
        Assert.Equal(KeptWays.Picked(Direction(part, 6)), Way(another));
    }

    private static Vector3D Direction(Part part, int edge)
    {
        var d = Axis3D.Of(part.Edges().ToList()[edge]).Direction;
        return new Vector3D(d.X, d.Y, d.Z);
    }

    [Fact]
    public async Task Escape_leaves_an_axis_found_with_no_way_as_it_was_found()
    {
        var bare = Turn.WithArgument("axis", Sel.Edges(Assembled.Ref(Plate), Level));
        var s = await Start(Plate, Peg, bare);
        var part = Assert.IsType<PartValue>(s.ResultOf(Plate.Id)).Part;
        var chosen = await Now(Choose.Click(Choose.Start(s, Registry, Turn.Id, "axis"), new ElementRef(Plate.Id.Value, ElementKind.Edge, 6), part));
        Assert.Null(Way(Choose.Cancel(chosen)));

        // The angle typed between, so the choice's step isn't the last.
        chosen = await Now(Commands.SetArgument(chosen, Turn.Id, "angle", Assembled.Deg(20), Registry));
        chosen = await Now(Choose.Click(chosen, new ElementRef(Plate.Id.Value, ElementKind.Edge, 7), part));
        var left = Choose.Cancel(chosen);
        Assert.Null(Way(left));
        left = await Now(left);
        Assert.Same(left, AxisWays.Known(left, Registry)); // nor is one owed
        Assert.Equal(KeptWays.BadAxis, Assert.IsType<ErrorValue>(left.ResultOf(Turn.Id)).Code);
    }

    // A store worked by hand, as the app's is by its UI thread.
    private sealed class Worked
    {
        private readonly BlockingCollection<Action> _queue = [];

        public Worked() => Store = new AppStore(_queue.Add) { Strict = true };

        public AppStore Store { get; }

        public void Settle()
        {
            var time = System.Diagnostics.Stopwatch.StartNew();
            while (!Store.Idle.IsCompleted || _queue.Count > 0)
            {
                Assert.True(time.Elapsed < TimeSpan.FromMinutes(1), "The store never settled.");
                if (_queue.TryTake(out var work, 20))
                {
                    work();
                }
            }
        }
    }

    [Fact]
    public void An_edge_of_a_functions_input_is_given_its_way_when_it_is_known_and_is_never_an_error_first()
    {
        var inner = N("op.rotate", ("shape", new Input("solid")), ("angle", Assembled.Deg(90))).WithName("inner");
        var function = new Function("fn.swing", "Swing", [new FunctionInput("solid", ValueKind.Part)], [inner]);
        var call = N("fn.swing", ("solid", Assembled.Ref(Plate))).WithName("call");
        var worked = new Worked();
        worked.Store.Dispatch(s => Commands.Edit(s, Graph.Of(Plate, call) with { Functions = [function] }));
        worked.Settle();
        var wrong = new List<string>();
        worked.Store.Changed += (_, now) => wrong.AddRange(new[] { call.Id, inner.Id }.Select(now.ResultOf).OfType<ErrorValue>().Select(e => e.Message));
        worked.Store.Dispatch(s => Commands.SetArgument(s, inner.Id, "axis", Sel.Edges(new Input("solid"), Level), Registry));
        var steps = worked.Store.State.History.Undo.Count;
        worked.Settle();
        Assert.Equal("plus-x", Way(worked.Store.State, inner.Id));
        Assert.IsType<PartValue>(worked.Store.State.ResultOf(call.Id));
        Assert.Empty(wrong);

        // Part of the edit that gave it: one undo step, and redone with it.
        Assert.Equal(steps, worked.Store.State.History.Undo.Count);
        worked.Store.Dispatch(Commands.Undo);
        worked.Settle();
        Assert.False(worked.Store.State.Graph[inner.Id].Arguments.ContainsKey("axis"));
        worked.Store.Dispatch(Commands.Redo);
        worked.Settle();
        Assert.Equal("plus-x", Way(worked.Store.State, inner.Id));
    }

    [Fact]
    public void An_axis_a_file_came_with_and_no_way_stays_refused_in_the_store()
    {
        var bare = Turn.WithArgument("axis", Sel.Edges(Assembled.Ref(Plate), Level));
        var worked = new Worked();
        worked.Store.Dispatch(_ => Commands.Opened(Graph.Of(Plate, Peg, bare), "bare.swarf"));
        worked.Settle();
        worked.Store.Dispatch(s => Commands.SetArgument(s, Turn.Id, "angle", Assembled.Deg(20), Registry));
        worked.Settle();
        Assert.Equal(KeptWays.BadAxis, Assert.IsType<ErrorValue>(worked.Store.State.ResultOf(Turn.Id)).Code);
    }

    [Fact]
    public async Task An_edge_picked_while_its_shape_is_worked_out_is_given_its_way_at_once()
    {
        var s = await Start(Plate, Peg, Turn);
        var pick = Pick(s, Plate, Level, Selects.Edges);
        s = Commands.SetArgument(s, Plate.Id, "height", Assembled.Mm(12), Registry); // its results are on their way
        s = s with { Results = new Dictionary<NodeId, Value>(), Selections = new Dictionary<SelectorPlace, Value>() };
        Assert.Equal("plus-x", Way(Commands.SetArgument(s, Turn.Id, "axis", pick, Registry)));
    }

    [Fact]
    public async Task Inside_an_axis_through_a_point_the_way_is_offered_and_turned_round_too()
    {
        var through = new Call(PlaneArguments.AxisThrough, 1, Node.Args(("axis", Sel.Edges(Assembled.Ref(Plate), Level)), ("point", Literals.Vector(1, 2, 3))));
        var s = await Now(Commands.SetArgument(await Start(Plate, Peg, Turn), Turn.Id, "axis", through, Registry));
        Assert.Equal(("minus-x", true), AxisWays.Offered(s, s.Graph[Turn.Id], "axis"));
        s = AxisWays.Point(s, Turn.Id, "axis", "minus-x");
        Assert.Equal("minus-x", Way(s));
        Assert.Equal(PlaneArguments.AxisThrough, Assert.IsType<Call>(s.Graph[Turn.Id].Arguments["axis"]).Operation);
    }

    [Fact]
    public async Task Deleting_the_edges_an_axis_is_taken_from_leaves_an_error_that_names_them()
    {
        var edges = N("select.edges", ("select", Sel.Edges(Assembled.Ref(Plate), Level))).WithName("rim");
        var s = await Start(Plate, Peg, edges, Turn);
        s = await Now(Commands.SetArgument(s, Turn.Id, "axis", Assembled.Ref(edges), Registry));
        Assert.Equal("plus-x", Way(s));
        s = await Now(Commands.DeleteNode(s, edges.Id, Registry));
        var e = Assert.IsType<ErrorValue>(s.ResultOf(Turn.Id));
        Assert.Contains("rim", e.Message + e.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Parallel_to_an_edge_asks_for_no_way()
    {
        var edges = N("select.edges", ("select", Sel.Edges(Assembled.Ref(Plate), Level))).WithName("rim");
        var all = N("select.edges", ("select", new Selector(Selects.Edges, Assembled.Ref(Plate), SelectorSteps.Of([new ParallelStep(Assembled.Ref(edges))]), null))).WithName("along");
        var s = await Start(Plate, edges, all);
        Assert.Equal(4, Assert.IsType<EdgesValue>(s.ResultOf(all.Id)).Count);
    }
}
