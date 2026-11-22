using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Put on that face, Make flush and Align axes from two faces picked on two parts (the roadmap's phase 3, "put this on
/// that face"; C15, proposed): the order picked decides which part moves; each is one edit and one undo step, the new
/// Place against selected with its handles showing; each is unavailable, saying why, where the faces don't fit.
/// </summary>
public sealed class PlacementUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var kept = new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        view.UsePreferences(kept);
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
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || !view.Model.HandlePreview.IsCompleted);
    }

    // A box 40 × 20 × 10 and a lid 30 × 16 × 4, both standing on XY over the origin: the picks are made as the view would.
    private static async Task<(Node Box, Node Lid)> BoxAndLid(MainView view)
    {
        var box = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("box");
        var lid = Node.Create("part.box", 1, ("length", Mm(30)), ("width", Mm(16)), ("height", Mm(4))).WithName("lid");
        await view.OpenExampleAsync(Graph.Of(box, lid), "Example");
        await Settle(view);
        return (box, lid);
    }

    private static int Face(MainView view, Node node, Func<Kerf.Topology.Face, bool> which) =>
        ((PartValue)view.Store.State.ResultOf(node.Id)!).Part.Faces().ToList().FindIndex(f => which(f));

    private static void PickInOrder(MainView view, params (Node Node, int Face)[] picks) =>
        view.Store.Dispatch(s => Commands.Pick(s, new PickList(picks.Select(p => new ElementRef(p.Node.Id.Value, ElementKind.Face, p.Face)))));

    [AvaloniaFact]
    public async Task Put_on_that_face_puts_the_first_picked_on_the_second_in_one_step_selected_with_its_handles()
    {
        var (window, view) = Open();
        var (box, lid) = await BoxAndLid(view);
        var steps = view.Store.State.History.Undo.Count;
        PickInOrder(view, (lid, Face(view, lid, f => f.NormalAt().Z < -0.5)), (box, Face(view, box, f => f.NormalAt().Z > 0.5)));
        var pair = Assert.IsType<PicksPanel.Pair>(PicksPanel.ReadPair(view.Store.State).Pair);
        Assert.Equal(lid.Id, pair.Placed.Source);
        var actions = PickActions.ForPair(view.Store, pair);
        Assert.Null(actions.Single(a => a.Id == "place-on").Unavailable);
        Assert.Null(actions.Single(a => a.Id == "place-flush").Unavailable);
        Assert.Contains("isn't round", actions.Single(a => a.Id == "place-axes").Unavailable);

        actions.Single(a => a.Id == "place-on").Invoke(_ => { });
        await Settle(view);
        var s = view.Store.State;
        Assert.Equal(steps + 1, s.History.Undo.Count);
        var placed = Assert.IsType<Node>(s.SelectedNode);
        Assert.Equal(BuiltIn.PlaceAgainst, placed.Operation);
        // The lid's bottom (z = 0) on the box's top (z = 10): the lid from z = 10 to 14, centred on the box.
        var bounds = ((PartValue)s.ResultOf(placed.Id)!).Part.Shape.Bounds();
        Assert.Equal(10, bounds.Min.Z, 6);
        Assert.Equal(14, bounds.Max.Z, 6);
        Assert.Equal(-15, bounds.Min.X, 6);

        // Its handles: the turn's ring, the two slides and the gap, the slides snapping to centred and edges in line.
        var handles = Handles.For(s, view.Store.Registry);
        Assert.Equal(["turn", "slide-x", "slide-y", "gap"], handles.Select(h => h.Parameter.Name));
        var slide = handles.Single(h => h.Parameter.Name == "slide-x");
        Assert.Equal([0.0, -5, 5], slide.Grip.Snaps.Select(n => n.Value));
        // A drag to 4.8 mm, with 1 mm steps, is within half a step of 5: edges in line.
        Assert.Equal("edges in line", Handles.Named(slide, 4.8, 1m)?.Name);
        Assert.Null(Handles.Named(slide, 3.2, 1m));

        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.DoesNotContain(view.Store.State.Graph.Nodes, n => n.Operation == BuiltIn.PlaceAgainst);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Picks_that_dont_make_a_placement_say_what_to_pick()
    {
        var (window, view) = Open();
        var (box, lid) = await BoxAndLid(view);
        // One face: the three are there, saying to pick the face it goes against next.
        PickInOrder(view, (lid, 0));
        var one = PicksPanel.Read(view.Store.State).Picks!;
        var offered = PickActions.For(view.Store, one, () => PicksPanel.Simplest(view.Store, one));
        Assert.Contains("Shift+click the face it goes against", offered.Single(a => a.Id == "place-on").Unavailable);

        // Three faces on two parts.
        PickInOrder(view, (lid, 0), (lid, 1), (box, 0));
        Assert.Null(PicksPanel.ReadPair(view.Store.State).Pair);
        Assert.Contains("3 faces are picked on 2 parts", PicksPanel.ReadPair(view.Store.State).Problem);
        window.Close();
    }
}
