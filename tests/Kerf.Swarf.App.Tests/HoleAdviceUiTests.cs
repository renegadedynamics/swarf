using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What a Hole says to do about points off the face is followed, step by step, in the words on screen, and ends with the
/// holes made (the review of fix/small-loud-fixes: its advice said to pick the face with the sketch selected, which the
/// view doesn't allow, since it shows only the sketch then). And the inspector's own hint under a Sketch's Plane says the
/// same way. Headless.
/// </summary>
public sealed class HoleAdviceUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Window { Width = 1440, Height = 1000, Content = view };
        window.Show();
        return (window, view);
    }

    // Rounds of the UI thread's work, not a clock, as ChoosingUiTests settles.
    private static async Task Settle(MainView view, Func<bool>? until = null)
    {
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
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || (until is not null && !until()));
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name && c.IsEffectivelyVisible)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name} is shown.");

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void ClickAt(MainView view, Kerf.Geometry.Point3D point)
    {
        var session = view.Model.Session;
        var at = session.Camera.Project(new Vector3((float)point.X, (float)point.Y, (float)point.Z), session.Width, session.Height)!.Value;
        session.PointerMove(at.X, at.Y, Viewer.Modifiers.None);
        session.PointerDown(at.X, at.Y, Viewer.PointerButton.Left, Viewer.Modifiers.None);
        session.PointerUp(at.X, at.Y, Viewer.PointerButton.Left, Viewer.Modifiers.None);
    }

    private const string Points = "point a (-20, -7)\npoint b (20, -7)\npoint c (-20, 7)\npoint d (20, 7)\nfix a\nfix b\nfix c\nfix d";

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    [AvaloniaFact]
    public async Task The_advice_for_points_off_the_face_is_followed_step_by_step_to_the_holes()
    {
        var (_, view) = Open();
        var registry = view.Store.Registry;

        // A 60 × 30 × 8 plate centred on the origin, a sketch of four points on XY (inside the plate, on no face), and a
        // Hole drilling the plate at them.
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        await Settle(view);
        var plate = view.Store.State.Graph.Nodes[0].Id;
        view.Store.Dispatch(s => Commands.SetArgument(Commands.SetArgument(Commands.SetArgument(Commands.SetArgument(s,
            plate, "length", Mm(60)), plate, "width", Mm(30)), plate, "height", Mm(8)), plate, "align", new Literal(new ChoiceValue("centre"))));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, Flow.Sketch));
        var sketch = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => SketchCommands.Exit(s) with { Graph = s.Graph.Replace(SketchNodes.WithText(s.Graph[sketch], Points).Sketch!) });
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.hole"));
        var hole = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.SetArgument(s, hole, "target", new NodeReference(plate), registry));
        await Settle(view);

        var error = Assert.IsType<ErrorValue>(view.Store.State.ResultOf(hole));
        Assert.Equal(Holes.HolePoint, error.Code);
        Assert.Equal("Put the sketch on the face to drill: select the target, click that face in the view and choose Selector node; then " +
                     "select the sketch and choose the new Faces node in its Plane list. Or move the point onto the face.", error.Try);
        // The holes how-to gives the same way, which this test follows (the review: a way through the sketch's own Plane
        // can't be followed, as a selected sketch shows only itself).
        new GuidePage("how-to/make-holes-for-screws").States("select the target, click that face in the view and choose Selector node; then select the " +
                                                            "sketch and choose the new Faces node in its Plane list");

        // "select the target"
        view.Store.Dispatch(s => Commands.Select(s, plate));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.FitAll(animate: false);
        await Settle(view);

        // "click that face in the view": the plate's top
        var part = Assert.IsType<PartValue>(view.Store.State.ResultOf(plate)).Part;
        var top = part.Faces().MaxBy(f => f.Center().Z)!;
        ClickAt(view, top.Center());
        await Settle(view, () => view.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "Action.Selector node"));
        Assert.Single(view.Store.State.Picked);

        // "and choose Selector node"
        Click(Find<Button>(view, "Action.Selector node"));
        await Settle(view);
        var faces = view.Store.State.Selected!.Value;
        Assert.Equal("select.faces", view.Store.State.Graph[faces].Operation);

        // "then select the sketch and choose the new Faces node in its Plane list"
        view.Store.Dispatch(s => Commands.Select(s, sketch));
        await Settle(view);
        var list = Find<ComboBox>(view, "Source.plane");
        var named = view.Store.State.Graph[faces].Name ?? "faces";
        var choice = list.Items.Single(i => i!.ToString()!.Contains(named, StringComparison.Ordinal));
        list.SelectedItem = choice;
        await Settle(view);

        // The holes are made: four 3.4 mm (M3 clearance) holes through the plate.
        var drilled = Assert.IsType<PartValue>(view.Store.State.ResultOf(hole));
        Assert.Equal(60 * 30 * 8 - 4 * Math.PI * 1.7 * 1.7 * 8, drilled.Part.Volume, 3);
    }

    [AvaloniaFact]
    public async Task With_the_sketch_drawn_before_the_target_the_advice_says_to_move_it_first_and_is_followed_to_the_hole()
    {
        var (_, view) = Open();
        var registry = view.Store.Registry;

        // A maker who draws the hole positions first: a Sketch with a point at (5, 3), then the plate, then a Hole drilling
        // the plate at the sketch's point. The plate's faces are below the sketch, where its Plane can't reach them.
        view.Store.Dispatch(s => Commands.AddNode(s, registry, Flow.Sketch));
        var sketch = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => SketchCommands.Exit(s) with { Graph = s.Graph.Replace(SketchNodes.WithText(s.Graph[sketch], "point a (5, 3)\nfix a").Sketch!) });
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        var plate = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.SetArgument(Commands.SetArgument(Commands.SetArgument(Commands.SetArgument(s,
            plate, "length", Mm(60)), plate, "width", Mm(30)), plate, "height", Mm(8)), plate, "align", new Literal(new ChoiceValue("centre"))));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.hole"));
        var hole = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.SetArgument(Commands.SetArgument(s, hole, "target", new NodeReference(plate), registry), hole, "at",
                                                      new NodeReference(sketch), registry));
        await Settle(view);

        var error = Assert.IsType<ErrorValue>(view.Store.State.ResultOf(hole));
        Assert.Equal(Holes.HolePoint, error.Code);
        Assert.Equal("The sketch comes before the target in the graph, so the target's faces can't be its Plane yet: first select the " +
                     "sketch and move it below the target (Move the node down, Alt+Down, until it is after the target). Then select the " +
                     "target, click that face in the view and choose Selector node; then select the sketch and choose the new Faces node " +
                     "in its Plane list. Or move the point onto the face.", error.Try);

        // "first select the sketch and move it below the target (Move the node down …)"
        view.Store.Dispatch(s => Commands.Select(s, sketch));
        await Settle(view);
        view.PaletteCommands().Single(c => c.Title == "Move the node down").Run();
        await Settle(view);
        var order = view.Store.State.Graph.Nodes.Select(n => n.Id).ToList();
        Assert.True(order.IndexOf(sketch) > order.IndexOf(plate), "The sketch is after the plate.");
        Assert.Equal(new NodeReference(sketch), view.Store.State.Graph[hole].Arguments["at"]); // a move changes no input
        Assert.Equal(new NodeReference(plate), view.Store.State.Graph[hole].Arguments["target"]);

        // "Then select the target, click that face in the view and choose Selector node"
        view.Store.Dispatch(s => Commands.Select(s, plate));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.FitAll(animate: false);
        await Settle(view);
        var top = Assert.IsType<PartValue>(view.Store.State.ResultOf(plate)).Part.Faces().MaxBy(f => f.Center().Z)!;
        ClickAt(view, top.Center());
        await Settle(view, () => view.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "Action.Selector node"));
        Click(Find<Button>(view, "Action.Selector node"));
        await Settle(view);
        var faces = view.Store.State.Selected!.Value;

        // "then select the sketch and choose the new Faces node in its Plane list"
        view.Store.Dispatch(s => Commands.Select(s, sketch));
        await Settle(view);
        var list = Find<ComboBox>(view, "Source.plane");
        var named = view.Store.State.Graph[faces].Name ?? "faces";
        list.SelectedItem = list.Items.Single(i => i!.ToString()!.Contains(named, StringComparison.Ordinal));
        await Settle(view);

        var drilled = Assert.IsType<PartValue>(view.Store.State.ResultOf(hole));
        Assert.Equal(60 * 30 * 8 - Math.PI * 1.7 * 1.7 * 8, drilled.Part.Volume, 3);
    }

    [AvaloniaFact]
    public async Task A_sketch_before_any_solid_is_told_to_move_below_one_first()
    {
        var (_, view) = Open();
        view.Store.Dispatch(s => SketchCommands.Exit(Commands.AddNode(s, view.Store.Registry, Flow.Sketch)));
        var sketch = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        view.Store.Dispatch(s => Commands.Select(s, sketch));
        await Settle(view);
        Assert.Equal("To draw it on a face, the solid must come before it: move the sketch below the solid (Move the node down, " +
                     "Alt+Down). Then select the solid, click the face in the view and choose Selector node, then choose that node here. " +
                     "Or, with the solid selected, click the face and choose Sketch here, for a new sketch there.",
                     Find<TextBlock>(view, "Hint.plane").Text);
    }

    [AvaloniaFact]
    public async Task A_sketchs_plane_hint_says_the_way_that_works()
    {
        var (_, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        view.Store.Dispatch(s => SketchCommands.Exit(Commands.AddNode(s, view.Store.Registry, Flow.Sketch)));
        await Settle(view);
        Assert.Equal("To draw it on a face: select the solid, click the face in the view and choose Selector node, then choose that " +
                     "node here. Or, with the solid selected, click the face and choose Sketch here, for a new sketch there.",
                     Find<TextBlock>(view, "Hint.plane").Text);
    }
}
