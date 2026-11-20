using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Sketching (C20, roadmap step 10) through the app: sketches and curves in the graph, the view and the
/// inspector.</summary>
public sealed class SketchUiTests
{
    private readonly FakeFiles _files = new();

    private (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), _files);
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

    private static void Choose(Window window, MainView view, string search)
    {
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
        Find<TextBox>(view, "PaletteSearch").Text = search;
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    }

    [AvaloniaFact]
    public async Task A_sketch_from_the_palette_is_shown_and_extruded_from_the_node_above()
    {
        var (window, view) = Open();
        Choose(window, view, "rectangle");
        await Settle(view);
        var rectangle = view.Store.State.Graph.Nodes[0];
        Assert.Equal("sketch.drawn", rectangle.Operation); // the starter: a sketch holding a rectangle
        Assert.Equal(800, Assert.IsType<SketchValue>(view.Store.State.ResultOf(rectangle.Id)).Sketch.Area, 6);
        Assert.IsAssignableFrom<Sketch>(State.Shown.For(view.Store.State)!.Shape);

        Choose(window, view, "extrude sketch");
        await Settle(view);
        var solid = view.Store.State.Graph.Nodes[1];
        Assert.Equal(new NodeReference(rectangle.Id), solid.Arguments["profile"]); // works on the sketch before it
        Assert.Equal(8000, Assert.IsType<PartValue>(view.Store.State.ResultOf(solid.Id)).Part.Volume, 6);
    }

    [AvaloniaFact]
    public async Task A_polygon_from_the_palette_asks_how_many_sides()
    {
        var (window, view) = Open();
        Choose(window, view, "polygon");
        await Settle(view);
        Assert.Empty(view.Store.State.Graph.Nodes); // not yet: it asks first
        Assert.Contains("6 sides, a hexagon", view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Find<TextBox>(view, "PaletteSearch").Text = "8";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        var polygon = Assert.Single(view.Store.State.Graph.Nodes);
        Assert.Equal(8, Core.Sketching.SketchNodes.NodesOf(polygon).Count(Core.Sketching.SketchNodes.IsGeometry) - 1); // and its rim
        Assert.Equal(2 * Math.Sqrt(2) * 400, Assert.IsType<SketchValue>(view.Store.State.ResultOf(polygon.Id)).Sketch.Area, 6);
        Assert.Empty(view.Store.State.ResultOf(polygon.Id)!.Warnings); // fully constrained
    }

    [AvaloniaFact]
    public async Task The_sketched_link_example_is_the_part_worked_out_by_hand()
    {
        var (_, view) = Open();
        await view.OpenExampleAsync(Examples.SketchedLink(), "Sketched link example");
        await Settle(view);
        var s = view.Store.State;
        var results = string.Join('\n', s.Graph.Nodes.Select((r, i) => $"node {i + 1}: {s.ResultOf(r.Id)?.Summary}"));
        var part = (s.ResultOf(s.Graph.Nodes[^1].Id) as PartValue)?.Part ?? throw new Xunit.Sdk.XunitException(results);
        var link = (50 * 20 + Math.PI * 100 - Math.PI * 25) * 8; // a slot, its ends' radius 10, with a hole of radius 5
        var boss = (14 * 10 - 4 * (9 - Math.PI * 9 / 4)) * 4;
        Assert.Equal(link + boss, part.Volume, 3);
    }

    [AvaloniaFact]
    public async Task A_picked_face_of_a_sketch_is_extruded_alone()
    {
        var (_, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddStarter(s, registry, "Circle"));
        view.Store.Dispatch(s => Commands.AddStarter(s, registry, "Rectangle"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.move"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.join"));
        var nodes = view.Store.State.Graph.Nodes;
        view.Store.Dispatch(s => Commands.SetArgument(s, nodes[3].Id, "target", new NodeReference(nodes[0].Id)));
        view.Store.Dispatch(s => Commands.SetArgument(s, nodes[3].Id, "tool", new NodeReference(nodes[2].Id))); // the moved rectangle
        view.Store.Dispatch(s => Commands.SetArgument(s, nodes[2].Id, "by", Kerf.Swarf.Core.Operations.Literals.Vector(40, 0, 0)));
        await Settle(view);
        var union = view.Store.State.Graph.Nodes[3];
        var sketch = Assert.IsType<SketchValue>(view.Store.State.ResultOf(union.Id)).Sketch;
        Assert.Equal(2, sketch.Faces().Count);

        // Pick the circle's face (the one nearer the origin) and extrude it, as the toolbar's Extrude does.
        var circle = Enumerable.Range(0, 2).First(i => Math.Abs(sketch.Faces()[i].Area - Math.PI * 100) < 1e-6);
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef> { new(union.Id.Value, Scene.ElementKind.Face, circle) }));
        var picks = Assert.IsType<Views.PicksPanel.Picks>(Views.PicksPanel.Read(view.Store.State).Picks);
        Views.PicksPanel.Act(view.Store, picks, "extrude");
        await Settle(view);

        var extrusion = view.Store.State.Graph.Nodes[4];
        Assert.Equal("op.extrude", extrusion.Operation);
        Assert.Equal(Math.PI * 100 * 10, Assert.IsType<PartValue>(view.Store.State.ResultOf(extrusion.Id)).Part.Volume, 6); // Extrude's 10 mm
    }

    /// <summary>Screenshots in both themes: the link example's outline being drawn, and its sketch with the hole cut.</summary>
    [AvaloniaFact]
    public async Task The_inspector_shows_the_target_only_when_it_joins_cuts_or_intersects()
    {
        var (_, view) = Open();
        await view.OpenExampleAsync(Examples.SketchedLink(), "Sketched link example");
        await Settle(view);
        var boss = view.Store.State.Graph.Nodes[^1].Id;
        view.Store.Dispatch(st => Commands.Select(st, boss));
        await Settle(view);
        Assert.NotNull(view.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == "Source.target"));

        view.Store.Dispatch(st => Commands.SetArgument(st, boss, "result", new Literal(new ChoiceValue("new")), view.Store.Registry));
        await Settle(view);
        Assert.Null(view.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == "Source.target"));
        Assert.Equal((14 * 10 - 4 * (9 - Math.PI * 9 / 4)) * 4, ((PartValue)view.Store.State.ResultOf(boss)!).Part.Volume, 3);
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Screenshots(string theme)
    {
        Application.Current!.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var (window, view) = Open();
            await view.OpenExampleAsync(Examples.SketchedLink(), "Sketched link example");
            await Settle(view);
            var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
            Directory.CreateDirectory(folder);
            view.Store.Dispatch(st => Commands.Select(st, st.Graph.Nodes[1].Id));
            await Settle(view);
            using (var frame = window.CaptureRenderedFrame()!)
            {
                frame.Save(Path.Combine(folder, $"sketch-{theme}-outline.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }

            view.Store.Dispatch(st => Commands.Select(st, st.Graph.Nodes[6].Id));
            await Settle(view);
            using (var sketch = window.CaptureRenderedFrame()!)
            {
                sketch.Save(Path.Combine(folder, $"sketch-{theme}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }

            // The boss, extruded and joined to the link in one node: its result and target in the inspector.
            view.Store.Dispatch(st => Commands.Select(st, st.Graph.Nodes[^1].Id));
            await Settle(view);
            using var joined = window.CaptureRenderedFrame()!;
            joined.Save(Path.Combine(folder, $"sketch-{theme}-joined.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }
}
