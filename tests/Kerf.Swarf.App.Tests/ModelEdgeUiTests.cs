using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The model behind a sketch in sketch mode, and Model edge (D11 of docs/format-4.md, work item F11b), in the app: the
/// model ghosted behind the sketch, drawn under it, and hidden by the bar's Model; Model edge (N) drawing it solid, with
/// no drawing plane, so a click on one of its edges is a pick, and makes a model edge of it.
/// </summary>
public sealed class ModelEdgeUiTests
{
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

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    [AvaloniaFact]
    public async Task The_model_is_ghosted_behind_the_sketch_and_Model_edge_makes_it_solid_to_pick_an_edge_on()
    {
        var (window, view) = Open();
        var plate = Node.Create("part.box", 1, ("length", Mm(60)), ("width", Mm(40)), ("height", Mm(10))).WithName("plate");
        var sketch = SketchNodes.Create("circle c (0, 0) 5\ncoincident c.center origin\nradius c = 5 mm")
            .WithArgument("plane", Sel.Faces(new NodeReference(plate.Id), ".GroupBy(Axis.Z).Last()")).WithName("holes");
        await view.OpenExampleAsync(Graph.Of(plate, sketch), "Plate");
        await Settle(view);
        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        await Settle(view);

        var session = view.Model.Session;
        var behind = plate.Id.Value + SketchCommands.BehindSuffix;
        Assert.Contains(session.Scene.Items, i => i.Id == behind);
        Assert.True(session.Ghosts.ContainsKey(behind)); // quieter than the sketch, and see-through
        Assert.Equal([behind], session.Underlay); // drawn under the sketch, which is always drawn over it
        Assert.NotNull(session.DrawingPlane);
        Shot(window, "sketch-model-behind-light.png");
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        await Settle(view);
        Shot(window, "sketch-model-behind-dark.png");
        Application.Current!.RequestedThemeVariant = ThemeVariant.Light;

        // Model, in the bar, hides it, and shows it again.
        var model = Find<ToggleButton>(view, "SketchModelBehind");
        Assert.True(model.IsChecked);
        model.IsChecked = false;
        model.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.DoesNotContain(session.Scene.Items, i => i.Id == behind);
        model.IsChecked = true;
        model.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.Contains(session.Scene.Items, i => i.Id == behind);

        // N chooses Model edge: the model is solid, to pick on, and a click is no point on the plane; still under the sketch.
        window.KeyPress(Key.N, RawInputModifiers.None, PhysicalKey.N, "n");
        window.KeyRelease(Key.N, RawInputModifiers.None, PhysicalKey.N, "n");
        await Settle(view);
        Assert.Equal(SketchTool.ModelEdge, view.Store.State.Sketching!.Tool);
        Assert.False(session.Ghosts.ContainsKey(behind));
        Assert.Null(session.DrawingPlane);
        Assert.Equal([behind], session.Underlay);
        Shot(window, "sketch-model-edge-tool.png");

        // A click on the middle of the plate's left top edge makes a model edge of it (the headless view given a size, and fitted).
        session.Resize(800, 600, 1);
        session.FitAll(animate: false);
        var at = session.Camera.Project(new System.Numerics.Vector3(-30, 0, 10), session.Width, session.Height)!.Value;
        session.PointerDown(at.X, at.Y, Kerf.Swarf.Viewer.PointerButton.Left);
        session.PointerUp(at.X, at.Y, Kerf.Swarf.Viewer.PointerButton.Left, Kerf.Swarf.Viewer.Modifiers.None);
        await Settle(view);
        Assert.True(SketchNodes.NodesOf(view.Store.State.Graph[sketch.Id]).Any(ModelEdges.Is),
            $"No model edge: {view.Store.State.Sketching!.Said?.Text}; picked {string.Join(", ", view.Store.State.Picked)}; at {at}; {session.Width}×{session.Height}");
        var made = Assert.Single(SketchNodes.NodesOf(view.Store.State.Graph[sketch.Id]), ModelEdges.Is);
        Assert.Equal("edge1", made.Name);
        var line = Assert.IsType<GroupValue>(view.Store.State.ResultOf(made.Id));
        Assert.Equal(-30, Assert.IsType<VectorValue>(line.Named["start"]).X, 6);
        Assert.Contains("edge1 is an edge of plate", view.Store.State.Sketching!.Said!.Text, StringComparison.Ordinal);
        Shot(window, "sketch-model-edge-made.png");

        // A click on the sketch's own circle, over the plate's top face, picks through it to the face: four model edges
        // round its outside, the one already made said, three new.
        var middle = session.Camera.Project(new System.Numerics.Vector3(0, 0, 10), session.Width, session.Height)!.Value;
        session.PointerDown(middle.X, middle.Y, Kerf.Swarf.Viewer.PointerButton.Left);
        session.PointerUp(middle.X, middle.Y, Kerf.Swarf.Viewer.PointerButton.Left, Kerf.Swarf.Viewer.Modifiers.None);
        await Settle(view);
        Assert.Equal(4, SketchNodes.NodesOf(view.Store.State.Graph[sketch.Id]).Count(ModelEdges.Is));

        // A click on empty space says what to click.
        session.PointerDown(5, 5, Kerf.Swarf.Viewer.PointerButton.Left);
        session.PointerUp(5, 5, Kerf.Swarf.Viewer.PointerButton.Left, Kerf.Swarf.Viewer.Modifiers.None);
        await Settle(view);
        Assert.Equal(SketchCommands.ModelEdgeMissed, view.Store.State.Sketching!.Said!.Text);
        window.Close();
    }

    // A picture of the window as the headless renderer draws it, for a person to look at; nothing is compared.
    private static void Shot(Window window, string name)
    {
        using var frame = window.CaptureRenderedFrame()!;
        var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(folder);
        frame.Save(Path.Combine(folder, name), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
}
