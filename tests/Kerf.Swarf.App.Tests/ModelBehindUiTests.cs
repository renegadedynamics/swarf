using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The rest of the model behind the selected node, and the bodies' bar, in the app (headless): ghosted, never
/// picked, turned off and on by Model and G; each body its own colour, hidden by its eye and shown again by A.</summary>
public sealed class ModelBehindUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node N(string op, params (string, Argument)[] arguments) => Node.Create(op, 1, arguments);

    private static Node Box(string name, double size) =>
        N("part.box", ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(size))).WithName(name);

    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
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

    private static T Find<T>(Avalonia.Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    [AvaloniaFact]
    public async Task A_step_in_the_middle_has_the_model_ghosted_behind_it_which_isnt_picked_and_G_hides()
    {
        var (_, view) = Open();
        // A small block, and the model it leads to: the block moved up onto a big plate, joined.
        var block = Box("block", 10);
        var plate = Box("plate", 60);
        var up = N("op.move", ("shape", new NodeReference(block.Id)), ("by", Literals.Vector(0, 0, 60))).WithName("raised");
        var end = N("op.join", ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(up.Id))).WithName("model");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(block, plate, up, end), "model.swarf") with { Selected = block.Id });
        await Settle(view);
        var session = view.Model.Session;

        var ghost = end.Id.Value + Shown.ContextSuffix;
        Assert.Equal([block.Id.Value, ghost], session.Scene.Items.Select(i => i.Id));
        Assert.True(session.Ghosts.ContainsKey(ghost));
        Assert.False(session.Ghosts.ContainsKey(block.Id.Value)); // the step itself solid
        Assert.Contains("the rest of the model ghosted behind it", Find<TextBlock>(view, "ViewStatus").Text);
        Assert.True(Find<Avalonia.Controls.Primitives.ToggleButton>(view, "ModelBehind").IsChecked);

        // The plate is only the ghost's: a point on it picks nothing, and the block, solid, is picked.
        session.Resize(800, 600, 1);
        session.FitAll(animate: false);
        var onPlate = session.Camera.Project(new Vector3(25, 25, 60), 800, 600)!.Value;
        Assert.Null(session.PickAt(onPlate.X, onPlate.Y, ElementKinds.All).Top);
        var onBlock = session.Camera.Project(new Vector3(5, 5, 10), 800, 600)!.Value;
        Assert.Equal(block.Id.Value, session.PickAt(onBlock.X, onBlock.Y, ElementKinds.All).Top?.Element.Item);

        // What's measured is the step: its size, never the model's.
        Assert.Same(Shown.ShapeOf(view.Store.State.ResultOf(block.Id)), Shown.For(view.Store.State)!.Shape);

        // G, as Model in the bar: gone, then back.
        view.Model.ToggleModelBehind();
        await Settle(view);
        Assert.False(view.Store.State.View.ModelBehind);
        Assert.Equal([block.Id.Value], session.Scene.Items.Select(i => i.Id));
        Assert.Empty(session.Ghosts);
        Assert.False(Find<Avalonia.Controls.Primitives.ToggleButton>(view, "ModelBehind").IsChecked);
        view.Model.ToggleModelBehind();
        await Settle(view);
        Assert.Contains(ghost, session.Scene.Items.Select(i => i.Id));

        // The model's result selected: the view as it always was, its own shape and (a join) its tool, no rest of the
        // model, no bar of bodies.
        view.Store.Dispatch(s => Commands.Select(s, end.Id));
        await Settle(view);
        Assert.Equal([end.Id.Value, end.Id.Value + "/tool"], session.Scene.Items.Select(i => i.Id));
        Assert.Equal([end.Id.Value + "/tool"], session.Ghosts.Keys);
        Assert.Empty(session.Bodies);
        Assert.False(Find<Border>(view, "BodiesBar").IsVisible);
    }

    [AvaloniaFact]
    public async Task Each_body_has_its_colour_and_an_eye_that_hides_it_in_the_view_only()
    {
        var (_, view) = Open();
        var left = Box("left", 10);
        var right = Box("right", 10);
        var moved = N("op.move", ("shape", new NodeReference(right.Id)), ("by", Literals.Vector(40, 0, 0)));
        var pair = N("op.join", ("target", new NodeReference(left.Id)), ("tool", new NodeReference(moved.Id))).WithName("pair");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(left, right, moved, pair), "pair.swarf") with { Selected = pair.Id });
        await Settle(view);
        var session = view.Model.Session;

        Assert.True(Find<Border>(view, "BodiesBar").IsVisible);
        var bodies = Assert.Single(session.Bodies);
        Assert.Equal(pair.Id.Value, bodies.Key);
        Assert.Equal([0, 1], bodies.Value.Colours);
        Assert.Empty(bodies.Value.Hidden);
        var graph = view.Store.State.Graph;

        Find<Button>(view, $"Body.{pair.Id.Value}.1").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.Equal([1], session.Bodies[pair.Id.Value].Hidden);
        Assert.Same(graph, view.Store.State.Graph); // the view's alone: no edit, nothing to undo or save
        Assert.False(view.Store.State.Dirty);
        Assert.Contains("1 body hidden in the view", Find<TextBlock>(view, "ViewStatus").Text);
        Assert.True(Find<Button>(view, "ShowAll").IsVisible);

        view.Store.Dispatch(Commands.ShowAll); // A
        await Settle(view);
        Assert.Empty(session.Bodies[pair.Id.Value].Hidden);
    }

    [AvaloniaFact]
    public async Task The_guides_picture_shows_the_bracket_ghosted_round_its_boss()
    {
        var (_, view) = Open();
        var run = DocScenes.Run(view, "view-model-behind");
        var deadline = DateTime.UtcNow.AddSeconds(120);
        while (!run.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.True(DateTime.UtcNow < deadline, "The scene didn't finish.");
        }

        await run;
        await Settle(view);
        var s = view.Store.State;
        Assert.Equal("boss", s.SelectedNode?.Name);
        var end = s.Graph.Nodes[^1];
        Assert.Equal("bracket", end.Name);
        Assert.Contains(end.Id.Value + Shown.ContextSuffix, view.Model.Session.Ghosts.Keys);
    }
}
