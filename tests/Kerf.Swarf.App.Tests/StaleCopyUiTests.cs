using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Selectors = Kerf.Swarf.State.Selectors;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// An editor commits onto the state its command is given, never onto a copy of what it showed when it was built: each
/// writes only what was typed or chosen, so another value changed meanwhile (by an assistant, through the store, or a
/// pick in the view) stands. Each test in the same order: something typed and not committed (or a list's control held);
/// the other value changed through the store; the box commits (or the old list is chosen from); the other value stands.
/// And where what was typed is for something no longer there, that is said, never dropped quietly. Headless.
/// </summary>
public sealed class StaleCopyUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)) { Strict = true }, new FakeFiles());
        var window = new Window { Width = 1440, Height = 1200, Content = view };
        window.Show();
        return (window, view);
    }

    private static async Task Settle(MainView view)
    {
        // Rounds of the UI thread's work, not a clock.
        var rounds = 0;
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            if (++rounds > 10_000)
            {
                throw new Xunit.Sdk.XunitException("The app didn't settle.");
            }
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static double Number(Argument? argument) => ((NumberValue)Assert.IsType<Literal>(argument).Value).Number;

    // Typed into a box, and not committed: the focus is in it, nothing pressed.
    private static void Typing(TextBox box, string text)
    {
        box.Focus();
        box.Text = text;
    }

    // The box commits: Enter, where the focus still is (a box the change rebuilt has committed already, losing it).
    private static async Task Commit(Window window, MainView view)
    {
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
    }

    private static Node Added(MainView view, string operation)
    {
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, operation));
        return view.Store.State.SelectedNode!;
    }

    [AvaloniaFact]
    public async Task A_choices_options_typed_keep_the_choice_made_meanwhile()
    {
        var (window, view) = Open();
        var screw = Added(view, Core.Operations.BuiltIn.ChoiceNode);
        view.Store.Dispatch(s => Commands.SetArgument(s, screw.Id, "value", new Literal(new ChoiceValue("M3") { Of = ["M3", "M5"] })));
        await Settle(view);

        Typing(Find<TextBox>(view, "Edit.options"), "M3, M5, M6");
        view.Store.Dispatch(s => Commands.SetArgument(s, screw.Id, "value", new Literal(new ChoiceValue("M5") { Of = ["M3", "M5"] })));
        await Settle(view);
        await Commit(window, view);

        var held = Assert.IsType<ChoiceValue>(Assert.IsType<Literal>(view.Store.State.Graph[screw.Id].Arguments["value"]).Value);
        Assert.Equal(["M3", "M5", "M6"], held.Of);
        Assert.Equal("M5", held.Choice);
    }

    [AvaloniaFact]
    public async Task A_vectors_x_typed_keeps_the_y_set_meanwhile()
    {
        var (window, view) = Open();
        Added(view, "part.box");
        var moved = Added(view, "op.move");
        view.Store.Dispatch(s => Commands.SetArgument(s, moved.Id, "by", Core.Operations.Literals.Vector(0, 0, 10)));
        await Settle(view);

        Typing(Find<TextBox>(view, "Edit.by.x"), "5 mm");
        view.Store.Dispatch(s => Commands.SetArgument(s, moved.Id, "by", Core.Operations.Literals.Vector(0, 7, 10)));
        await Settle(view);
        await Commit(window, view);

        var by = Assert.IsType<Call>(view.Store.State.Graph[moved.Id].Arguments["by"]);
        Assert.Equal((5, 7, 10), (Number(by.Arguments["x"]), Number(by.Arguments["y"]), Number(by.Arguments["z"])));
    }

    [AvaloniaFact]
    public async Task A_planes_distance_typed_keeps_the_plane_chosen_meanwhile()
    {
        var (window, view) = Open();
        Added(view, "part.box");
        var split = Added(view, "op.split");
        await Settle(view);

        Typing(Find<TextBox>(view, "Edit.plane.distance"), "5 mm");
        view.Store.Dispatch(s => Commands.SetArgument(s, split.Id, "plane", new Literal(PlaneValue.Named("XZ")!)));
        await Settle(view);
        await Commit(window, view);

        var (start, distance) = PlaneArguments.Split(view.Store.State.Graph[split.Id].Arguments["plane"]);
        Assert.Equal(new Literal(PlaneValue.Named("XZ")!), start);
        Assert.Equal(5, Number(distance));
    }

    [AvaloniaFact]
    public async Task A_planes_source_chosen_keeps_the_distance_typed_meanwhile()
    {
        var (_, view) = Open();
        Added(view, "part.box");
        var split = Added(view, "op.split");
        view.Store.Dispatch(s => Commands.SetArgument(s, split.Id, "plane", PlaneArguments.Join(new Literal(PlaneValue.Named("XY")!), Mm(3))));
        await Settle(view);

        var source = Find<ComboBox>(view, "Source.plane");
        view.Store.Dispatch(s => Commands.SetArgument(s, split.Id, "plane", PlaneArguments.Join(new Literal(PlaneValue.Named("XY")!), Mm(7))));
        await Settle(view);
        source.SelectedItem = source.Items.First(i => i!.ToString() == "XZ");
        await Settle(view);

        var (start, distance) = PlaneArguments.Split(view.Store.State.Graph[split.Id].Arguments["plane"]);
        Assert.Equal(new Literal(PlaneValue.Named("XZ")!), start);
        Assert.Equal(7, Number(distance));
    }

    [AvaloniaFact]
    public async Task A_selectors_shape_chosen_keeps_the_steps_set_meanwhile()
    {
        // A fillet in a function's body, of its input shape; the function has another, other.
        var round = Node.Create("op.fillet", 1, ("edges", new Selector(Selects.Edges, new Input("shape"), null, null)), ("radius", Mm(1))).WithName("eased");
        var function = new Function("fn.ease", "Ease", [new FunctionInput("shape", ValueKind.Part), new FunctionInput("other", ValueKind.Part)], [round]);
        var (_, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Graph.Empty with { Functions = [function] }, "ease.swarf") with { Editing = function.Id });
        view.Store.Dispatch(s => Commands.Select(s, round.Id));
        await Settle(view);

        var of = Find<ComboBox>(view, "Source.edges.shape");
        view.Store.Dispatch(s => Commands.SetSteps(s, round.Id, "edges", SelectorSteps.Parse(".GroupBy(Axis.Z).Last()")));
        await Settle(view);
        of.SelectedItem = of.Items.First(i => i!.ToString() == "Input other");
        await Settle(view);

        var selector = Sel.In(view.Store.State.Graph.Functions[0].Body[0]);
        Assert.Equal(new Input("other"), selector.Of);
        Assert.Equal(".GroupBy(Axis.Z).Last()", Selectors.Text(Graph.Empty, null, selector.Steps));
    }

    [AvaloniaFact]
    public async Task A_functions_input_default_typed_for_an_input_renamed_meanwhile_says_it_wasnt_made()
    {
        var body = Node.Create("part.box", 1, ("length", new Input("size"))).WithName("body");
        var function = new Function("fn.plate", "Plate", [new FunctionInput("size", ValueKind.Number, Dimension.Length, Default: Mm(10))], [body]);
        var (window, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Graph.Empty with { Functions = [function] }, "plate.swarf") with { Editing = function.Id });
        await Settle(view);

        Typing(Find<TextBox>(view, "InputDefault1"), "12 mm");
        view.Store.Dispatch(s => Commands.SetFunction(s, s.Graph.Functions[0] with { Inputs = s.Graph.Functions[0].Inputs.SetItem(0, s.Graph.Functions[0].Inputs[0] with { Name = "width" }) }, view.Store.Registry));
        await Settle(view);
        await Commit(window, view);

        // The input as renamed, its default as it was: the 12 mm was for an input no longer there, and that is said.
        var input = Assert.Single(view.Store.State.Graph.Functions[0].Inputs);
        Assert.Equal("width", input.Name);
        Assert.Equal(10, Number(input.Default));
        var note = Find<TextBlock>(view, "InputNote").Text;
        Assert.Contains("size", note);
        Assert.Contains("12 mm", note);
    }
}
