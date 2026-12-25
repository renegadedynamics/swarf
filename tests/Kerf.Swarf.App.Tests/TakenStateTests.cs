using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using Dimension = Kerf.Swarf.Core.Values.Dimension;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What a node remembers of its own rule (<see cref="Node.Taken"/>) as the maker edits: filled as the model settles, kept
/// through edits that aren't about it, renewed by a new choice of its own inputs, accepted by Remember in one undo step, and
/// carried by a copy. And a list pasted where one of its items can't be seen, which keeps the rest.
/// </summary>
public sealed class TakenStateTests
{
    private static Registry Registry => Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Deg(double x) => new(new NumberValue(x, Dimension.Angle));

    private static NodeReference Ref(Node n) => new(n.Id);

    private static Node N(string op, params (string, Argument)[] a) => Node.Create(op, Registry.Find(op)!.Version, a);

    // The top edge of a block's +Y face, whichever way the block is tilted: along X when it is level.
    private static readonly SelectorSteps Edge = SelectorSteps.Parse(".GroupBy(Axis.Y).Last().GroupBy(Axis.Z).Last()");

    // A block tilted about Y by -1 degree, so that its top edge runs up towards +X, and a point a quarter of the way along that.
    private static async Task<(PumpedStore Store, Node Tilted, Node Point)> Tilted()
    {
        var block = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("block");
        var tilted = N("op.rotate", ("shape", Ref(block)), ("axis", new Literal(AxisValue.Named("Y")!)), ("angle", Deg(-1))).WithName("tilted");
        var point = N("point.along", ("curve", Selectors.Make(Selects.Edges, Edge, Ref(tilted))), ("measured", new Literal(new ChoiceValue("part"))), ("part", new Literal(new NumberValue(0, Dimension.None))))
            .WithName("corner");
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(block, tilted, point), "taken.swarf"));
        await store.Settle();
        return (store, tilted, point);
    }

    private static Expectation? Remembers(PumpedStore store, Node node) => store.State.Graph[node.Id].Taken?.Expect;

    private static string? Says(PumpedStore store, Node node) =>
        store.State.ResultOf(node.Id)!.Warnings.SingleOrDefault(w => w.Code == BuiltIn.SelectionChanged && w.Message.StartsWith("The curve", StringComparison.Ordinal))?.Message;

    private static async Task Tilt(PumpedStore store, Node tilted, double angle)
    {
        store.Dispatch(s => Commands.SetArgument(s, tilted.Id, "angle", Deg(angle), Registry));
        await store.Settle();
    }

    [Fact]
    public async Task A_flip_warns_until_it_is_remembered_and_undo_brings_it_back()
    {
        var (store, tilted, point) = await Tilted();
        var was = Remembers(store, point);
        Assert.Equal(["open"], was!.Types);
        Assert.False(store.State.Dirty); // a fill, not an edit
        Assert.Null(Says(store, point));

        await Tilt(store, tilted, -3);
        Assert.Null(Says(store, point));
        Assert.Equal(was, Remembers(store, point)); // never overwritten by the fill

        await Tilt(store, tilted, 1);
        Assert.Contains("runs the other way", Says(store, point), StringComparison.Ordinal);
        Assert.Equal(was, Remembers(store, point));

        var undo = store.State.History.Undo.Count;
        store.Dispatch(s => Commands.Remember(s, point.Id, SelectorPlace.Taken));
        await store.Settle();
        Assert.Null(Says(store, point));
        Assert.Equal(undo + 1, store.State.History.Undo.Count);
        Assert.Same(store.State, Commands.Remember(store.State, point.Id, SelectorPlace.Taken));

        store.Dispatch(Commands.Undo);
        await store.Settle();
        Assert.NotNull(Says(store, point));
        Assert.Equal(was, Remembers(store, point));
    }

    [Fact]
    public async Task A_new_choice_of_its_own_is_remembered_afresh_and_another_edit_is_not()
    {
        var (store, tilted, point) = await Tilted();
        var was = Remembers(store, point);
        await Tilt(store, tilted, 1);
        Assert.NotNull(Says(store, point));

        // How far along it, its name, and its edges remembered anew are not about where it starts.
        store.Dispatch(s => Commands.SetArgument(s, point.Id, "part", new Literal(new NumberValue(0.5, Dimension.None)), Registry));
        store.Dispatch(s => Commands.Rename(s, point.Id, "middle"));
        await store.Settle();
        store.Dispatch(s => Commands.Remember(s, point.Id, "curve"));
        await store.Settle();
        Assert.NotNull(Says(store, point));
        Assert.Equal(was, Remembers(store, point));

        // The switch that runs it the other way is.
        store.Dispatch(s => Commands.SetArgument(s, point.Id, "reverse", new Literal(new BooleanValue(true)), Registry));
        await store.Settle();
        Assert.Null(Says(store, point));
        Assert.NotEqual(was, Remembers(store, point));

        // And so is another edge.
        was = Remembers(store, point);
        store.Dispatch(s => Commands.SetSteps(s, point.Id, "curve", SelectorSteps.Parse(".GroupBy(Axis.Y).Last().GroupBy(Axis.Z).First()")));
        await store.Settle();
        Assert.Null(Says(store, point));
        Assert.NotEqual(was, Remembers(store, point));
    }

    // Four walls made taller: the mouth the point is nearest is the other one, which is said until it is accepted, or the point is put on the one meant.
    [Fact]
    public async Task Another_opening_taken_is_said_until_it_is_remembered_or_the_point_is_moved()
    {
        static Argument At(double z) => Literals.Vector(10, 0, z);
        var box = N("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(20))).WithName("box");
        var mouth = N("curve.opening", ("faces", Selectors.Make(Selects.Faces, SelectorSteps.Parse(".GroupBy(Axis.Z)[1]"), Ref(box))), ("which", new Literal(new ChoiceValue("near"))), ("near", At(20))).WithName("mouth");
        var filled = N("op.patch", ("edges", Ref(mouth))).WithName("filled");
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(box, mouth, filled), "taken.swarf"));
        await store.Settle();
        string? Said(Node of) => store.State.ResultOf(of.Id)!.Warnings.SingleOrDefault(w => w.Code is BuiltIn.SelectionChanged or BuiltIn.MadeFromChangedSelection)?.Message;
        var was = Remembers(store, mouth)!;
        Assert.Equal("number " + (was.AmongChosen + 1) + " of 2, about (0, 0, 20) mm", Selectors.Took(was, NumberUnit.Millimetre));
        Assert.Null(Said(mouth));

        store.Dispatch(s => Commands.SetArgument(s, box.Id, "height", Mm(45), Registry));
        await store.Settle();
        Assert.StartsWith("Another one is taken than when this was made", Said(mouth), StringComparison.Ordinal);
        Assert.NotNull(Said(filled));
        Assert.Equal(was, Remembers(store, mouth));

        store.Dispatch(s => Commands.Remember(s, mouth.Id, SelectorPlace.Taken));
        await store.Settle();
        Assert.Null(Said(mouth));
        Assert.Null(Said(filled));
        store.Dispatch(Commands.Undo);
        await store.Settle();
        Assert.NotNull(Said(mouth));

        store.Dispatch(s => Commands.SetArgument(s, mouth.Id, "near", At(45), Registry));
        await store.Settle();
        Assert.Null(Said(mouth));
        Assert.Empty(store.State.ResultOf(mouth.Id)!.Warnings);
        Assert.Equal([0, 0, 45], Remembers(store, mouth)!.Among![Remembers(store, mouth)!.AmongChosen][..3].Zip([10, 10, 0], (a, b) => a + b));
    }

    [Fact]
    public async Task Another_curve_chosen_out_of_a_group_is_remembered_afresh_and_a_rename_is_not()
    {
        // Two selectors of edges in a group, one running up towards +X and one level, along Y.
        var block = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10)));
        var tilted = N("op.rotate", ("shape", Ref(block)), ("axis", new Literal(AxisValue.Named("Y")!)), ("angle", Deg(-1)));
        Node Picked(string steps) => N("select.edges", ("select", Selectors.Make(Selects.Edges, SelectorSteps.Parse(steps), Ref(tilted))));
        var (one, two) = (Picked(".GroupBy(Axis.Y).Last().GroupBy(Axis.Z).Last()").WithName("e1"), Picked(".GroupBy(Axis.X).Last().GroupBy(Axis.Z).Last()").WithName("e2"));
        var group = N("value.group").WithName("group1").WithBlocks(Block.Of("nodes", one, two));
        PathReference In(string name) => new(Ref(group), Schematiq.Collections.SchematiqList.Create<PathStep>(new NameStep(name)));
        var point = N("point.along", ("curve", In("e1")), ("part", new Literal(new NumberValue(0, Dimension.None)))).WithName("corner");
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(block, tilted, group, point), "taken.swarf"));
        await store.Settle();
        Assert.False(store.State.ResultOf(point.Id) is ErrorValue, (store.State.ResultOf(point.Id) as ErrorValue)?.Message);
        var was = Remembers(store, point);

        // Renamed, the path is written again and the edge is the one it was.
        store.Dispatch(s => Commands.Rename(s, one.Id, "front"));
        await store.Settle();
        Assert.Equal(In("front"), store.State.Graph[point.Id].Arguments["curve"]);
        Assert.Same(was, Remembers(store, point));

        store.Dispatch(s => Commands.SetArgument(s, point.Id, "curve", In("e2"), Registry));
        await store.Settle();
        Assert.Null(Says(store, point));
        Assert.NotEqual(was, Remembers(store, point));
    }

    [Fact]
    public async Task The_problems_of_a_loop_say_what_its_rule_took_beside_what_its_edges_were()
    {
        // Five passes, each tilting the block 5 degrees more: tilted 8 more in all, passes 2 and 3 run the other way, and the last,
        // tipped past the box's own slope, picks another edge, whose way can't be told from the first's.
        var block = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("block");
        var tilted = N("op.rotate", ("shape", Ref(block)), ("axis", new Literal(AxisValue.Named("Y")!)), ("angle", Deg(-12))).WithName("base");
        var start = N("value.list");
        var loop = N("flow.repeat", ("count", new Literal(new NumberValue(5, Dimension.None))), ("from", Ref(start))).WithName("rep");
        var turned = N("op.rotate", ("shape", Ref(tilted)), ("axis", new Literal(AxisValue.Named("Y")!)),
            ("angle", new Call("math.multiply", 1, Node.Args(("a", new LoopVariable(loop.Id)), ("b", Deg(5))))));
        var point = N("point.along", ("curve", Selectors.Make(Selects.Edges, Edge, Ref(turned))), ("part", new Literal(new NumberValue(0, Dimension.None)))).WithName("corner");
        loop = loop.WithBlocks(Block.Of("body", turned, point, N("list.push", ("list", Ref(loop)), ("item", Ref(point)))));
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(block, tilted, start, loop), "taken.swarf"));
        await store.Settle();
        store.Dispatch(s => Commands.SetArgument(s, tilted.Id, "angle", Deg(-4), Registry));
        await store.Settle();
        var said = Problems.Of(store.State).Items.Where(p => p.Code == BuiltIn.SelectionChanged).Select(p => p.Message).ToList();
        Assert.Contains(said, m => m.Contains("The curve now runs", StringComparison.Ordinal) && m.EndsWith("(in 3 passes)", StringComparison.Ordinal));
        Assert.Contains(said, m => m.Contains("This selector now selects", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_step_put_in_below_the_edge_keeps_what_is_remembered_and_a_copy_has_it()
    {
        var (store, tilted, point) = await Tilted();
        var was = Remembers(store, point);
        // A Rotate after the tilted block, which takes its place: the point follows it, and warns when it flips the edge.
        store.Dispatch(s => Commands.Select(s, tilted.Id));
        store.Dispatch(s => Commands.AddNode(s, Registry, "op.rotate"));
        await store.Settle();
        Assert.Equal(was, Remembers(store, point));

        store.Dispatch(s => Commands.Duplicate(s, Registry, [point.Id]));
        await store.Settle();
        Assert.All(store.State.Graph.Nodes.Where(n => n.Operation == "point.along"), n => Assert.Equal(was, n.Taken!.Expect));
        Assert.Equal(2, store.State.Graph.Nodes.Count(n => n.Operation == "point.along"));
    }

    [Fact]
    public async Task It_is_not_remembered_through_a_suppressed_step()
    {
        var (store, tilted, point) = await Tilted();
        store.Dispatch(s => Commands.Suppress(s, tilted.Id, true));
        await store.Settle();
        store.Dispatch(s => Commands.SetArgument(s, point.Id, "reverse", new Literal(new BooleanValue(true)), Registry));
        await store.Settle();
        Assert.Null(Remembers(store, point));
        store.Dispatch(s => Commands.Suppress(s, tilted.Id, false));
        await store.Settle();
        Assert.NotNull(Remembers(store, point));
        Assert.Null(Says(store, point));
    }

    [AvaloniaFact]
    public async Task The_inspector_says_it_and_accepts_it()
    {
        var (made, tilted, point) = await Tilted();
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Content = view, Width = 1400, Height = 900 };
        window.Show();
        view.Store.Dispatch(_ => Commands.Opened(made.State.Graph, "taken.swarf"));
        await Settle(view);
        view.Store.Dispatch(s => Commands.SetArgument(Commands.Select(s, point.Id), tilted.Id, "angle", Deg(1), Registry));
        view.Store.Dispatch(s => Commands.Select(s, point.Id));
        await Settle(view);
        var button = Named<Button>(view, "Remember.taken")!;
        Assert.Contains("runs the other way", Named<TextBlock>(view, "Remembered.taken")!.Text, StringComparison.Ordinal);
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.Null(Named<Button>(view, "Remember.taken"));
        window.Close();
    }

    private static T? Named<T>(MainView view, string name) where T : Control =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<T>().FirstOrDefault(c => c.Name == name);

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.True(DateTime.UtcNow < deadline, "The app didn't settle.");
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
    }

    // ----- A list pasted

    [Fact]
    public void A_list_pasted_where_one_item_cant_be_seen_keeps_the_rest()
    {
        var tip = N("value.vector", ("x", Mm(5))).WithName("tip");
        Argument first = Core.Operations.Literals.Vector(Mm(0), Mm(0), Mm(0)), last = Core.Operations.Literals.Vector(Mm(1), Mm(2), Mm(3));
        var path = N("curve.polyline", ("points", new ArgumentList([first, Ref(tip), last]))).WithName("path");
        var s = AppState.Empty with { Graph = Graph.Of(tip, path), Selected = path.Id };
        var (pasted, _) = Commands.Paste(AppState.Empty, Registry, Clip.Of(s.Graph, path.Id)!);
        var items = Assert.IsType<ArgumentList>(Assert.Single(pasted.Graph.Nodes).Arguments["points"]).Items;
        Assert.Equal(3, items.Count);
        Assert.Equal(first, items[0]);
        Assert.Equal(new Missing("tip", "tip", Missing.NotWherePasted), items[1]);
        Assert.Equal(last, items[2]);
        Assert.Equal("points", Assert.Single(pasted.Told!.Missing).Parameter);
        // The file holds it, and it is put back whole by undo.
        Assert.Contains("missing", Core.Files.GraphFile.Write(Core.Files.GraphFile.Read(Core.Files.GraphFile.Write(pasted.Graph))), StringComparison.Ordinal);
        Assert.Empty(Commands.Undo(pasted).Graph.Nodes);
    }
}
