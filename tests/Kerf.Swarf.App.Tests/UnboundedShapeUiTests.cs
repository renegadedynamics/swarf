using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Tests;
using Kerf.Topology;
using Schematiq.Collections;
using Xunit;
using Kerf.Geometry;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A solid whose box Kerf gives as the whole space (a damaged face it can't read, Kerf 0.10.0-offline.18's decision
/// 12602): the view meshes it by its edges' extent, never at the absurd deflection Kerf's own tolerance would give, and says
/// so on its status line; the inspector says its size is unknown rather than show a figure of 2e100 mm.
/// </summary>
public sealed class UnboundedShapeUiTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static async Task Settle(MainView view, Func<bool>? until = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, Token);
            Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The app didn't settle.");
            }
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || (until is not null && !until()));
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    // The damaged bowl's triangles at a thousandth of its edges' extent: what the view must draw, no coarser, no finer.
    private static int AtEdges(ModelShape bowl)
    {
        var edges = bowl.Shape.AllEdges().Aggregate(Kerf.Geometry.BoundingBox.Empty, (b, e) => b.Union(Boxes.Of((Shape)e).Box));
        return bowl.Triangulate(new MeshOptions { LinearDeflection = edges.Diagonal * 0.1 / 100, AngularDeflection = Angle.FromRadians(0.2) }).TriangleCount;
    }

    private static Part Bowl() => new(DamagedShapes.UnboundedBowl().Solids().Select(s => (Shape)s));

    private static Node Box(string name, double size = 10) =>
        Node.Create("part.box", 1, ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(size))).WithName(name);

    [AvaloniaFact]
    public async Task A_list_shown_whole_with_a_solid_Kerf_cant_bound_among_it_says_so()
    {
        var store = new AppStore(OnUi.Post());
        var view = new MainView(store, new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        try
        {
            var a = Box("a");
            var list = Node.Create(Core.Operations.Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", [a, Box("b", 5)]));
            store.Dispatch(_ => Commands.Opened(Graph.Of(list), "parts.swarf"));
            await Settle(view);
            var bowl = Bowl();
            Value[] items = [new PartValue(bowl), new PartValue(new Kerf.Modeling.Box(5, 5, 5))];
            // The list's first item, and so the list, the damaged bowl: the view shows each item's own result.
            store.Dispatch(s => Commands.Select(Commands.WithResults(s, s.Graph, new Dictionary<NodeId, Value>(s.Results) { [a.Id] = items[0], [list.Id] = new ListValue(items.ToSchematiqList()) }, evaluating: false), list.Id));
            await Settle(view, () => view.Model.Session.Scene.Items.Count == 2);

            Assert.Contains(view.Model.Session.Scene.Items, i => i.TriangleCount == AtEdges(bowl)); // the box beside it has 12
            Assert.Contains(ViewTolerances.Unbounded[1..], Find<TextBlock>(view, "ViewStatus").Text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task The_rest_of_the_model_behind_a_step_Kerf_cant_bound_is_drawn_by_its_edges_and_said()
    {
        var store = new AppStore(OnUi.Post());
        var view = new MainView(store, new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        try
        {
            // A block, and the model it leads to (joined onto a plate), the model's result the damaged bowl: with the block
            // selected, the model is drawn behind it.
            var block = Box("block");
            var plate = Box("plate", 60);
            var end = Node.Create("op.join", 1, ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(block.Id))).WithName("model");
            store.Dispatch(_ => Commands.Opened(Graph.Of(block, plate, end), "model.swarf"));
            await Settle(view);
            store.Dispatch(s => Commands.Select(Commands.WithResults(s, s.Graph, new Dictionary<NodeId, Value>(s.Results) { [end.Id] = new PartValue(Bowl()) }, evaluating: false), block.Id));
            await Settle(view, () => view.Model.Session.Scene.Items.Count > 1);

            Assert.Contains(ViewTolerances.Unbounded[1..], Find<TextBlock>(view, "ViewStatus").Text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void Measure_says_a_size_Kerf_cant_give_is_unknown_as_the_inspector_does()
    {
        var measured = Measuring.Overall(Bowl(), Settings.Default, "the bowl");
        var size = Assert.Single(measured.Readings, r => r.Label == "Size");
        Assert.Empty(size.Figures);
        Assert.StartsWith($"unknown: {Boxes.Words}. Kerf: The box may be larger than the shape", size.Note, StringComparison.Ordinal);
        Assert.Equal("size unknown", measured.Headline);
        Assert.DoesNotContain(measured.Readings, r => r.Label == "From");
    }

    [AvaloniaFact]
    public async Task A_solid_Kerf_cant_bound_is_drawn_by_its_edges_said_on_the_status_line_and_its_size_unknown()
    {
        var store = new AppStore(OnUi.Post());
        var view = new MainView(store, new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        try
        {
            var node = Box("bowl");
            store.Dispatch(_ => Commands.Opened(Graph.Of(node), "bowl.swarf"));
            await Settle(view);
            var status = Find<TextBlock>(view, "ViewStatus");
            Assert.DoesNotContain(ViewTolerances.Unbounded[1..], status.Text, StringComparison.Ordinal);

            // The damaged bowl as the node's result, as a Kerf fault could give it.
            var bowl = Bowl();
            Assert.Equal("measurement.box-unknown", bowl.Bounds().Error!.Code.Value); // from Kerf 0.11, its decision 3036
            store.Dispatch(s => Commands.Select(Commands.WithResults(s, s.Graph, new Dictionary<NodeId, Value>(s.Results) { [node.Id] = new PartValue(bowl) }, evaluating: false), node.Id));
            await Settle(view, () => view.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Name == "Property.Size"));

            var item = Assert.Single(view.Model.Session.Scene.Items);
            Assert.Equal(AtEdges(bowl), item.TriangleCount); // six at Kerf's own tolerance; exactly as its edges' extent meshes it
            Assert.Contains(ViewTolerances.Unbounded[1..], status.Text, StringComparison.Ordinal);
            // Said here too, with Kerf's reason, as a part whose tight box alone fell back has no node's warning to say it.
            Assert.StartsWith($"unknown: {Boxes.Words}. Kerf: ", Find<TextBlock>(view, "Property.Size").Text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }
}
