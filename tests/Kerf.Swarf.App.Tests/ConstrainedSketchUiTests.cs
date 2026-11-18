using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The constrained sketch node in the app (C20, docs/constrained-sketches.md part 1): from the palette, as an
/// example, read in the graph, with dimension names its own.</summary>
public sealed class ConstrainedSketchUiTests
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

    // Kerf's volumes agree with hand-worked ones to a few parts in 10¹².
    private static void Near(double expected, double actual) => Assert.InRange(actual, expected * (1 - 1e-9), expected * (1 + 1e-9));

    [AvaloniaFact]
    public async Task From_the_palette_a_sketch_starts_collapsed_as_a_finished_40_by_20_rectangle_of_nodes()
    {
        var (window, view) = Open();
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
        Find<TextBox>(view, "PaletteSearch").Text = "sketch";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        var node = Assert.Single(view.Store.State.Graph.Nodes);
        var value = Assert.IsType<SketchValue>(view.Store.State.ResultOf(node.Id));
        Assert.Equal(800, value.Sketch.Area, 9);
        Assert.Empty(value.Warnings);
        Assert.Equal("Sketch: 4 lines; 9 constraints, 2 dimensions", NodeText.Describe(view.Store.State.Graph, view.Store.Registry, node));
        Assert.DoesNotContain(node.Id, view.Store.State.Expanded); // filled by drawing, not in the graph
        Assert.Equal(4, Kerf.Swarf.Core.Sketching.SketchNodes.NodesOf(node).Count(Kerf.Swarf.Core.Sketching.SketchNodes.IsGeometry));
        Assert.Equal(11, Kerf.Swarf.Core.Sketching.SketchNodes.NodesOf(node).Count(Kerf.Swarf.Core.Sketching.SketchNodes.IsConstraint));
    }

    [AvaloniaFact]
    public async Task The_constrained_link_example_is_the_link_worked_out_by_hand()
    {
        var (window, view) = Open();
        await view.OpenExampleAsync(Examples.ConstrainedLink(), "Constrained link example");
        await Settle(view);
        var s = view.Store.State;
        var link = Assert.IsType<PartValue>(s.ResultOf(s.Graph.Nodes[^1].Id));
        Near((50 * 16 + Math.PI * 64) * 4, link.Part.Volume);
        Assert.All(s.Graph.Nodes, r => Assert.Empty(s.ResultOf(r.Id)!.Warnings));

        // Its length is the number at the top: change it, and the sketch follows.
        view.Store.Dispatch(st => Commands.SetArgument(st, st.Graph.Nodes[0].Id, "value", new Literal(new NumberValue(70, Dimension.Length))));
        await Settle(view);
        s = view.Store.State;
        Near((70 * 16 + Math.PI * 64) * 4, Assert.IsType<PartValue>(s.ResultOf(s.Graph.Nodes[^1].Id)).Part.Volume);

        view.Store.Dispatch(st => Commands.Select(st, st.Graph.Nodes[1].Id));
        await Settle(view);
        using var frame = window.CaptureRenderedFrame()!;
        var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(folder);
        frame.Save(Path.Combine(folder, "constrained-sketch.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    [AvaloniaFact]
    public void Two_sketches_can_each_have_a_dimension_called_radius()
    {
        var registry = Registry.Default;
        var s = Commands.AddNode(AppState.Empty, registry, Flow.ConstrainedSketch);
        var first = s.Graph.Nodes[0].Id;
        s = Commands.AddNode(s, registry, Flow.ConstrainedSketch);
        var second = s.Graph.Nodes[1].Id;
        s = Commands.AddInto(s, registry, "value.number", first, "dimensions");
        s = Commands.Rename(s, s.Selected!.Value, "radius");
        s = Commands.AddInto(s, registry, "value.number", second, "dimensions");
        var other = s.Selected!.Value;
        Assert.Null(Commands.CheckName(s.Graph, other, "radius"));
    }
}
