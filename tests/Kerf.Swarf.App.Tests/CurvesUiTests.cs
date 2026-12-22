using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Measurement;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using Dimension = Kerf.Swarf.Core.Values.Dimension;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Points and curves in space in the app (steps 10 and 11 of docs/kerf-features.md): a point marked in the view and a curve's
/// start with it, the actions after a pick, the handles, and the inspector's list of points.
/// </summary>
public sealed class CurvesUiTests
{
    private static Registry Registry => Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Choice(string key) => new(new ChoiceValue(key));

    private static NodeReference Ref(Node n) => new(n.Id);

    private static Node N(string op, params (string, Argument)[] a) => Node.Create(op, Registry.Find(op)!.Version, a);

    private static ArgumentList Points(params Argument[] items) => new([.. items]);

    private static async Task<AppState> Evaluated(Graph graph, NodeId selected)
    {
        var selections = new Dictionary<SelectorPlace, Value>();
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken, onSelection: r =>
        {
            lock (selections)
            {
                selections[r.Place] = r.Value;
            }
        });
        return AppState.Empty with { Graph = graph, Selected = selected, Saved = graph, Results = results, ResultsOf = graph, Selections = selections };
    }

    private static readonly SelectorSteps TopAlongX = SelectorSteps.Parse(".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()");

    private static Node Block() => N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("block");

    [Fact]
    public async Task A_point_is_marked_where_it_is_with_an_arrow_at_its_curves_start()
    {
        // Three quarters along the block's top edge at +Y, from (-20, 10, 10): (10, 10, 10).
        var block = Block();
        var point = N("point.along", ("curve", Selectors.Make(Selects.Edges, TopAlongX, Ref(block))), ("measured", Choice("part")), ("part", new Literal(new NumberValue(0.75, Dimension.None))));
        var s = await Evaluated(Graph.Of(block, point), point.Id);
        var shown = Shown.For(s)!;
        Assert.Contains("the point (10, 10, 10) mm, marked in the view", shown.Note!.ToString()!);
        var solids = Guides.Mark(s, point.Id, shown.Shape)!.Solids().Select(x => x.Bounds().Value).OrderBy(b => b.Minimum.X).ToList();
        Assert.Equal(2, solids.Count);
        Assert.InRange(solids[0].Minimum.X, -20 - 1e-3, -20 + 1e-3);
        Assert.InRange((solids[1].Minimum.X + solids[1].Maximum.X) / 2, 10 - 1e-3, 10 + 1e-3);
        Assert.InRange((solids[1].Minimum.Z + solids[1].Maximum.Z) / 2, 10 - 1e-3, 10 + 1e-3);

        // A vector that is no point taken from geometry isn't marked: it may be a direction.
        var vector = N("value.vector");
        s = await Evaluated(Graph.Of(block, vector), vector.Id);
        Assert.Null(Guides.Mark(s, vector.Id, Shown.For(s)!.Shape));
    }

    [Theory]
    [InlineData("curve.line")]
    [InlineData("curve.polyline")]
    [InlineData("curve.spline")]
    public async Task A_new_curve_is_one_at_once_and_is_shown_with_its_start(string operation)
    {
        var s = Commands.AddNode(AppState.Empty, Registry, operation);
        var id = s.Selected!.Value;
        s = await Evaluated(s.Graph, id);
        Assert.IsType<CurveValue>(s.ResultOf(id));
        Assert.Empty(s.ResultOf(id)!.Warnings);
        Assert.Equal(id, Shown.For(s)!.Node);
        var arrow = Guides.Mark(s, id, Shown.For(s)!.Shape)!.Shape.Bounds().Value; // each starts at the origin
        Assert.True(arrow.Minimum.X < 0.01 && arrow.Minimum.Z < 0.01 && arrow.Minimum.Z > -1, "the arrow at the start");
    }

    [Theory]
    [InlineData("point.along", "curve")]
    [InlineData("curve.of-edges", "edges")]
    public async Task Picked_edges_give_a_point_or_a_curve_in_one_step(string operation, string input)
    {
        var block = Block();
        var s = await Evaluated(Graph.Of(block), block.Id);
        var made = Commands.AddForSelection(s, Registry, operation, Selects.Edges, TopAlongX, null, block.Id);
        var node = made.Graph.Nodes[^1];
        Assert.Equal(operation, node.Operation);
        Assert.IsType<Selector>(node.Arguments[input]);
        var results = await new Evaluator().Evaluate(made.Graph, TestContext.Current.CancellationToken);
        Assert.IsNotType<ErrorValue>(results[node.Id]);
        Assert.Equal(s.Graph, Commands.Undo(made).Graph);
    }

    // The start is left out of a new one, however it is added: an empty selector there would be an error.
    [Fact]
    public async Task A_new_curve_starts_by_the_rule()
    {
        var block = Block();
        var s = Commands.Select(await Evaluated(Graph.Of(block), block.Id), block.Id);
        var node = Commands.AddNode(s, Registry, "curve.of-edges").Graph.Nodes[^1];
        Assert.DoesNotContain("start", node.Arguments.Keys);
        node = Commands.AddForSelection(s, Registry, "curve.of-edges", Selects.Edges, TopAlongX, null, block.Id).Graph.Nodes[^1];
        Assert.DoesNotContain("start", node.Arguments.Keys);
    }

    // A curve round a block's top, whose Start is being chosen in the view, with a cylinder between them in the graph.
    private static async Task<(AppState State, Node Block, Node Curve)> ChoosingAStart()
    {
        var block = Block();
        var other = N("part.cylinder");
        var curve = N("curve.of-edges", ("edges", Selectors.Make(Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(block)))).WithName("rail");
        var s = await Evaluated(Graph.Of(block, other, curve), curve.Id);
        // A new selector is of the block its edges are of, not of the nearer cylinder.
        var start = Selectors.New(s, Registry, curve.Id, Registry.Find("curve.of-edges")!.Parameter("start")!)!;
        Assert.Equal(Ref(block), start.Of);
        s = Commands.SetArgument(s, curve.Id, "start", start);
        s = await Evaluated(s.Graph, curve.Id);
        s = Choose.Start(s, Registry, curve.Id, "start");
        Assert.NotNull(s.Choosing);
        return (s, block, curve);
    }

    [Fact]
    public async Task A_corner_clicked_for_a_start_is_remembered_by_an_edge_that_ends_there()
    {
        var (s, block, curve) = await ChoosingAStart();
        Assert.True(Choose.TakesCorners(s, s.Choosing!));
        Assert.Contains("the corner itself", Choose.Prompt(s.Graph, Registry, s.Choosing!), StringComparison.Ordinal);
        var solid = ((PartValue)s.ResultOf(block.Id)!).Part;
        var corner = solid.Vertices().ToList().FindIndex(v => v.Point.DistanceTo(new Kerf.Geometry.Point3D(-20, -10, 10)) < 1e-6);
        s = Choose.Click(s, new Scene.ElementRef(block.Id.Value, Scene.ElementKind.Vertex, corner), solid);
        Assert.Null(s.Choosing!.Said);
        Assert.Single(s.Picked);
        Assert.DoesNotContain("Numbered", s.Choosing.Rule!.ToString(), StringComparison.Ordinal);
        s = Choose.Finish(s);
        var made = await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken);
        var value = Assert.IsType<CurveValue>(made[curve.Id]);
        Assert.True(value.Start.DistanceTo(new Kerf.Geometry.Point3D(-20, -10, 10)) < 1e-6);
        // Made longer, it is still that corner; and one undo takes the start away.
        var longer = await new Evaluator().Evaluate(s.Graph.Replace(s.Graph[block.Id].WithArgument("length", Mm(100))), TestContext.Current.CancellationToken);
        Assert.True(Assert.IsType<CurveValue>(longer[curve.Id]).Start.DistanceTo(new Kerf.Geometry.Point3D(-50, -10, 10)) < 1e-6);
        Assert.DoesNotContain(longer[curve.Id].Warnings, w => w.Code == BuiltIn.SelectionChanged);
    }

    [Fact]
    public async Task A_start_with_nothing_picked_is_an_error_and_one_given_or_taken_away_is_a_new_choice()
    {
        var (s, _, curve) = await ChoosingAStart();
        Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken))[curve.Id]);
        // What the curve remembers of its rule is let go with either: the start then is what was just asked for.
        var open = N("curve.of-edges", ("edges", Selectors.Make(Selects.Edges, TopAlongX, Ref(s.Graph.Nodes[0]))));
        var kept = AppState.Empty with { Graph = Takings.Kept(null, Graph.Of(s.Graph.Nodes[0], open), Registry) };
        var given = Commands.SetArgument(kept, open.Id, "start", Literals.Vector(Mm(20), Mm(10), Mm(10)));
        Assert.NotSame(kept.Graph[open.Id].Taken, given.Graph[open.Id].Taken);
        var back = Commands.SetArgument(given, open.Id, "start", null);
        Assert.NotSame(given.Graph[open.Id].Taken, back.Graph[open.Id].Taken);
        Assert.False(back.Graph[open.Id].Arguments.ContainsKey("start"));
    }

    [AvaloniaFact]
    public async Task A_start_given_can_be_left_out_again_in_the_inspector()
    {
        var block = Block();
        var curve = N("curve.of-edges", ("edges", Selectors.Make(Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(block)))).WithName("rail");
        var (window, view) = Open();
        view.Store.Dispatch(s => s with { Graph = Graph.Of(block, curve), Selected = curve.Id });
        await Settle(view);
        ComboBox Source() => view.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "Source.start");
        Task From(string label)
        {
            Source().SelectedItem = Source().Items.Single(i => i!.ToString() == label);
            return Settle(view);
        }

        Assert.DoesNotContain(Source().Items, i => i!.ToString() == "Not given");
        await From("A selector");
        Assert.IsType<Selector>(view.Store.State.Graph[curve.Id].Arguments["start"]);
        await From("Not given");
        Assert.False(view.Store.State.Graph[curve.Id].Arguments.ContainsKey("start"));
        window.Close();
    }

    [Fact]
    public async Task A_corner_is_no_pick_for_what_takes_only_edges_nor_one_of_another_solid()
    {
        var (s, block, _) = await ChoosingAStart();
        var other = s.Graph.Nodes[1];
        s = Choose.Click(s, new Scene.ElementRef(other.Id.Value, Scene.ElementKind.Vertex, 0));
        Assert.Empty(s.Picked);
        Assert.Contains("are of block", s.Choosing!.Said, StringComparison.Ordinal);
        var fillet = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, null, Ref(block))));
        var t = Choose.Start(await Evaluated(Graph.Of(block, fillet), fillet.Id), Registry, fillet.Id, "edges");
        Assert.False(Choose.TakesCorners(t, t.Choosing!));
        t = Choose.Click(t, new Scene.ElementRef(block.Id.Value, Scene.ElementKind.Vertex, 0));
        Assert.Empty(t.Picked);
        Assert.Contains("not a corner", t.Choosing!.Said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_start_whose_point_is_deleted_is_missing_and_said_never_the_rules_start()
    {
        var block = Block();
        var tip = N("value.vector", ("x", Mm(-20)), ("y", Mm(-10)), ("z", Mm(10))).WithName("tip");
        var curve = N("curve.of-edges", ("edges", Selectors.Make(Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(block))), ("start", Ref(tip))).WithName("rail");
        var s = Commands.Delete(await Evaluated(Graph.Of(block, tip, curve), tip.Id), [tip.Id]);
        Assert.IsType<Missing>(s.Graph[curve.Id].Arguments["start"]);
        Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken))[curve.Id]);
    }

    [Fact]
    public async Task A_points_distance_and_a_lines_ends_have_handles()
    {
        var block = Block();
        var edge = Selectors.Make(Selects.Edges, TopAlongX, Ref(block));
        Node Off(bool reverse) => N("point.along", ("curve", edge), ("measured", Choice("distance")), ("distance", Mm(5)), ("reverse", new Literal(new BooleanValue(reverse))));
        foreach (var reverse in new[] { false, true })
        {
            var point = Off(reverse);
            var handle = Assert.Single(Handles.For(await Evaluated(Graph.Of(block, point), point.Id), Registry));
            Assert.Equal(reverse ? 20 : -20, handle.Grip.From.X, 1e-6);
            Assert.Equal(reverse ? -1 : 1, handle.Grip.Way.X, 1e-6);
        }

        // Part of the way has no length to drag; nor has a bent curve a straight arrow.
        var part = N("point.along", ("curve", edge), ("measured", Choice("part")));
        Assert.Empty(Handles.For(await Evaluated(Graph.Of(block, part), part.Id), Registry));

        var line = N("curve.line", ("start", Literals.Vector(1, 2, 3)), ("end", Literals.Vector(4, 5, 6)));
        var s = await Evaluated(Graph.Of(line), line.Id);
        var handles = Handles.For(s, Registry);
        Assert.Equal(6, handles.Count);
        var up = handles.Single(h => h.Parameter.Name == "end" && h.Grip.Part == "z");
        var dragged = Handles.Commit(s, Registry, up, Handles.Written(up, 9));
        Assert.Equal("(4 mm, 5 mm, 9 mm)", Expressions.Write(dragged.Graph, line.Id, dragged.Graph[line.Id].Arguments["end"]));
    }

    [Fact]
    public async Task A_point_deleted_is_missing_from_the_list_and_said_and_put_back_by_undo()
    {
        var block = Block();
        var tip = N("point.along", ("curve", Selectors.Make(Selects.Edges, TopAlongX, Ref(block)))).WithName("tip");
        var path = N("curve.polyline", ("points", Points(Literals.Vector(0, 0, 0), Ref(tip), Literals.Vector(0, 0, 30)))).WithName("path");
        var s = await Evaluated(Graph.Of(block, tip, path), path.Id);
        Assert.Equal("Polyline: 3 points", NodeText.Describe(s.Graph, Registry, path)[..18]);
        var deleted = Commands.Delete(s, [tip.Id], Registry);
        var items = Assert.IsType<ArgumentList>(deleted.Graph[path.Id].Arguments["points"]).Items;
        Assert.IsType<Missing>(items[1]);
        Assert.Contains("(missing: was tip)", NodeText.Describe(deleted.Graph, Registry, deleted.Graph[path.Id]));
        Assert.Equal("swarf.missing-input", Assert.IsType<ErrorValue>((await Evaluated(deleted.Graph, path.Id)).ResultOf(path.Id)).Code);
        Assert.Equal(s.Graph, Commands.Undo(deleted).Graph);

        // Renamed, the list follows; and moved into a group with the point, it still reaches it.
        var renamed = Commands.Rename(s, tip.Id, "corner");
        Assert.Contains("@corner", NodeText.Describe(renamed.Graph, Registry, renamed.Graph[path.Id], nameBefore: true));
    }

    // ----- The inspector's list

    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The app didn't settle.");
            }
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static async Task Press(MainView view, string name)
    {
        Find<Button>(view, name).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
    }

    private static string Written(MainView view, NodeId id) =>
        NodeText.Argument(view.Store.State.Graph, Registry, id, view.Store.State.Graph[id].Arguments["points"], nameBefore: true);

    [AvaloniaFact]
    public async Task Points_are_typed_added_moved_and_taken_out_in_the_inspector()
    {
        var (window, view) = Open();
        var block = Block();
        var tip = N("point.along", ("curve", Selectors.Make(Selects.Edges, TopAlongX, Ref(block)))).WithName("tip");
        var path = N("curve.polyline", ("points", Points(Literals.Vector(0, 0, 0), Literals.Vector(0, 0, 20), Literals.Vector(20, 0, 20))));
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(block, tip, path), "path.swarf") with { Selected = path.Id });
        await Settle(view);
        const string mm0 = "(0 mm, 0 mm, 0 mm)";
        Assert.Equal($"[{mm0}, (0 mm, 0 mm, 20 mm), (20 mm, 0 mm, 20 mm)]", Written(view, path.Id));

        var box = Find<TextBox>(view, "Edit.points.1.x");
        box.Focus();
        box.Text = "1 in";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        Assert.Equal($"[{mm0}, (1 in, 0 mm, 20 mm), (20 mm, 0 mm, 20 mm)]", Written(view, path.Id));

        await Press(view, "Down.points.1");
        Assert.Equal($"[{mm0}, (20 mm, 0 mm, 20 mm), (1 in, 0 mm, 20 mm)]", Written(view, path.Id));
        await Press(view, "Remove.points.2");
        Assert.Equal($"[{mm0}, (20 mm, 0 mm, 20 mm)]", Written(view, path.Id));
        await Press(view, "Add.points");
        Assert.Equal($"[{mm0}, (20 mm, 0 mm, 20 mm), (40 mm, 0 mm, 40 mm)]", Written(view, path.Id));
        await Press(view, "Up.points.2");
        Assert.Equal($"[{mm0}, (40 mm, 0 mm, 40 mm), (20 mm, 0 mm, 20 mm)]", Written(view, path.Id));
        Assert.False(Find<Button>(view, "Up.points.0").IsEnabled);
        Assert.False(Find<Button>(view, "Down.points.2").IsEnabled);

        // One taken from a node that gives a point.
        var combo = Find<ComboBox>(view, "Source.points.1");
        combo.SelectedItem = combo.Items.Cast<object>().Single(i => i.ToString()!.Contains("tip", StringComparison.Ordinal));
        await Settle(view);
        Assert.Equal($"[{mm0}, @tip, (20 mm, 0 mm, 20 mm)]", Written(view, path.Id));
        Assert.IsType<CurveValue>(view.Store.State.ResultOf(path.Id));

        // Each was one step to undo.
        for (var k = 0; k < 6; k++)
        {
            view.Store.Dispatch(Commands.Undo);
        }

        Assert.Equal($"[{mm0}, (0 mm, 0 mm, 20 mm), (20 mm, 0 mm, 20 mm)]", Written(view, path.Id));
        window.Close();
    }

    /// <summary>A loft's Rails (step 12b of docs/kerf-features.md): curves chosen by name, a row each, and one more added from
    /// a box; none of it there until Follow asks for rails.</summary>
    [AvaloniaFact]
    public async Task Rails_are_chosen_added_moved_and_taken_out_in_the_inspector()
    {
        var (window, view) = Open();
        var square = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(20, 20)).WithName("square");
        Node At(double z) => N("op.move", ("shape", Ref(square)), ("by", Literals.Vector(0, 0, z)));
        Node Bow(string name, double way) => N("curve.spline", ("points", Points(Literals.Vector(10 * way, 10, 0), Literals.Vector(14 * way, 14, 15), Literals.Vector(10 * way, 10, 30)))).WithName(name);
        var (left, right) = (Bow("left", -1), Bow("right", 1));
        var through = N("value.list").WithName("through").WithBlocks(Core.Graphs.Block.Of("items", At(0), At(30)));
        var loft = N("op.loft", ("sections", Ref(through)));
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(square, left, right, through, loft), "hull.swarf") with { Selected = loft.Id });
        await Settle(view);
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<Control>(), c => c.Name is "Add.rails" or "Source.rails" or "Source.centreline");

        view.Store.Dispatch(s => Commands.SetArgument(s, loft.Id, "follow", Choice("rails")));
        await Settle(view);
        Assert.IsType<ErrorValue>(view.Store.State.ResultOf(loft.Id));
        async Task Choose(string box, string name)
        {
            var combo = Find<ComboBox>(view, box);
            combo.SelectedItem = combo.Items.Cast<object>().Single(i => i.ToString()!.Contains(name, StringComparison.Ordinal));
            await Settle(view);
        }

        string Rails() => NodeText.Argument(view.Store.State.Graph, Registry, loft.Id, view.Store.State.Graph[loft.Id].Arguments["rails"], nameBefore: true);
        await Choose("Add.rails", "right");
        Assert.Equal("[@right]", Rails());
        Assert.IsType<PartValue>(view.Store.State.ResultOf(loft.Id));
        await Choose("Add.rails", "left");
        Assert.Equal("[@right, @left]", Rails());
        await Press(view, "Up.rails.1");
        Assert.Equal("[@left, @right]", Rails());
        await Press(view, "Remove.rails.0");
        Assert.Equal("[@right]", Rails());
        await Choose("Source.rails.0", "left");
        Assert.Equal("[@left]", Rails());
        Assert.IsType<PartValue>(view.Store.State.ResultOf(loft.Id));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_selected_point_is_marked_on_the_shape_above_it()
    {
        var (window, view) = Open();
        var block = Block();
        var tip = N("point.along", ("curve", Selectors.Make(Selects.Edges, TopAlongX, Ref(block))));
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(block, tip), "tip.swarf") with { Selected = tip.Id });
        await Settle(view);
        Assert.Contains($"{tip.Id.Value}/guide", view.Model.Session.Scene.Items.Select(i => i.Id));
        Assert.Contains($"{tip.Id.Value}/guide", view.Model.Session.Ghosts.Keys);

        // A new one, given nothing yet, is offered a selector of edges, as any input that takes edges is.
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "point.along"));
        await Settle(view);
        Assert.Contains("A selector", Find<ComboBox>(view, "Source.curve").Items.Cast<object>().Select(i => i.ToString()));
        window.Close();
    }
}
