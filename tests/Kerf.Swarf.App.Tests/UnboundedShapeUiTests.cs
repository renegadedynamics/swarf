using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Tests;
using Kerf.Topology;
using Xunit;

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

    [AvaloniaFact]
    public async Task A_solid_Kerf_cant_bound_is_drawn_by_its_edges_said_on_the_status_line_and_its_size_unknown()
    {
        var store = new AppStore(OnUi.Post());
        var view = new MainView(store, new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        try
        {
            var node = Node.Create("part.box", 1, ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10))).WithName("bowl");
            store.Dispatch(_ => Commands.Opened(Graph.Of(node), "bowl.swarf"));
            await Settle(view);
            var status = Find<TextBlock>(view, "ViewStatus");
            Assert.DoesNotContain(ViewTolerances.Unbounded[1..], status.Text, StringComparison.Ordinal);

            // The damaged bowl as the node's result, as a Kerf fault could give it.
            var bowl = new Part(DamagedShapes.UnboundedBowl().Solids().Select(s => (Shape)s));
            Assert.True(bowl.Bounds().IsInfinite);
            store.Dispatch(s => Commands.Select(Commands.WithResults(s, s.Graph, new Dictionary<NodeId, Value>(s.Results) { [node.Id] = new PartValue(bowl) }, evaluating: false), node.Id));
            await Settle(view, () => view.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Name == "Property.Size"));

            var item = Assert.Single(view.Model.Session.Scene.Items);
            Assert.InRange(item.TriangleCount, 100, 100_000); // six at Kerf's own tolerance (122 by its edges' extent)
            Assert.Contains(ViewTolerances.Unbounded[1..], status.Text, StringComparison.Ordinal);
            Assert.Equal($"unknown: {ViewTolerances.Unbounded}", Find<TextBlock>(view, "Property.Size").Text);
        }
        finally
        {
            window.Close();
        }
    }
}
