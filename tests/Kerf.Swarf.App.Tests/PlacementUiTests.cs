using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Xunit;
using Dimension = Kerf.Swarf.Core.Values.Dimension;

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
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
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
        var bounds = ((PartValue)s.ResultOf(placed.Id)!).Part.Shape.Bounds().Value;
        Assert.Equal(10, bounds.Minimum.Z, 6);
        Assert.Equal(14, bounds.Maximum.Z, 6);
        Assert.Equal(-15, bounds.Minimum.X, 6);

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

    // A lid placed on a box, selected, seen from the front square on (orthographic, looking along +Y, half the view's
    // height 50 mm at 800 pixels: a pixel is 0.125 mm), so Slide X runs across the screen and Slide Y along the sight.
    private static async Task<(Node Placed, ViewerSession Session)> Placed(MainView view)
    {
        var box = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("box");
        var lid = Node.Create("part.box", 1, ("length", Mm(30)), ("width", Mm(16)), ("height", Mm(4))).WithName("lid");
        static Selector Faces(Node of, string steps) => Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(steps), new NodeReference(of.Id));
        var placed = Node.Create(BuiltIn.PlaceAgainst, 1, ("face", Faces(lid, ".GroupBy(Axis.Z).First()")), ("against", Faces(box, ".GroupBy(Axis.Z).Last()"))).WithName("placed1");
        await view.OpenExampleAsync(Graph.Of(box, lid, placed), "Example");
        view.Store.Dispatch(s => Commands.Select(s, placed.Id));
        view.Store.Dispatch(s => Commands.View(s, v => v with { Orthographic = true }));
        await Settle(view);
        var session = view.Model.Session;
        session.Resize(1000, 800, 1);
        session.Camera.Pose = new CameraPose(new System.Numerics.Vector3(0, -200, 10), MathF.PI / 2, 0, 50);
        await Settle(view);
        return (placed, session);
    }

    private static Argument? Slide(MainView view, Node placed) => view.Store.State.Graph[placed.Id].Arguments.GetValueOrDefault("slide-x");

    [AvaloniaFact]
    public async Task A_slide_drag_snaps_to_edges_in_line_names_it_and_writes_the_exact_figure_alt_takes_none_esc_leaves_the_file()
    {
        var (window, view) = Open();
        var (placed, session) = await Placed(view);
        // Only the legible handles are drawn: Slide Y runs along the line of sight, so it isn't, and takes no press.
        var along = session.Grips.Single(g => g.Id.EndsWith("/slide-y", StringComparison.Ordinal));
        var seen = session.Camera.Project(along.Tip, session.Width, session.Height)!.Value;
        foreach (var (dx, dy) in new[] { (20, 0), (-20, 0), (0, 20), (0, -20), (0, 0) })
        {
            Assert.NotEqual(along.Id, session.GripAt(seen.X + dx, seen.Y + dy));
        }

        var grip = session.Grips.Single(g => g.Id.EndsWith("/slide-x", StringComparison.Ordinal));
        var tip = session.Camera.Project(grip.Tip, session.Width, session.Height)!.Value;
        var (x, y) = (tip.X + 20, tip.Y); // on the arrow's head, right of its tip
        Assert.Equal(grip.Id, session.GripAt(x, y));
        var before = Core.Files.GraphFile.Write(view.Store.State.Graph);

        // 38 pixels right is 4.75 mm: within half a 1 mm step of 5, where the lid's right edge is on the box's: snapped there,
        // and the label says so; written as exactly 5 mm.
        session.PointerDown(x, y, PointerButton.Left);
        session.PointerMove(x + 38, y);
        await Settle(view);
        Assert.Contains("edges in line", session.Grips.Single(g => g.Id == grip.Id).Label);
        session.PointerUp(x + 38, y, PointerButton.Left, Modifiers.None);
        await Settle(view);
        Assert.Equal(Mm(5), Slide(view, placed));

        // Alt: no snap, the figure where the pointer is (4.75 mm from where it was, so 9.75).
        grip = session.Grips.Single(g => g.Id == grip.Id);
        tip = session.Camera.Project(grip.Tip, session.Width, session.Height)!.Value;
        (x, y) = (tip.X + 20, tip.Y);
        session.PointerDown(x, y, PointerButton.Left, Modifiers.Alt);
        session.PointerMove(x + 38, y, Modifiers.Alt);
        await Settle(view);
        session.PointerUp(x + 38, y, PointerButton.Left, Modifiers.Alt);
        await Settle(view);
        Assert.Equal(9.75, Assert.IsType<NumberValue>(Assert.IsType<Literal>(Slide(view, placed)).Value).Number, 4);

        // Esc in the middle of a drag: the file byte for byte as it was before it.
        var held = Core.Files.GraphFile.Write(view.Store.State.Graph);
        grip = session.Grips.Single(g => g.Id == grip.Id);
        tip = session.Camera.Project(grip.Tip, session.Width, session.Height)!.Value;
        (x, y) = (tip.X + 20, tip.Y);
        session.PointerDown(x, y, PointerButton.Left);
        session.PointerMove(x - 60, y);
        await Settle(view);
        view.Model.Focus();
        window.KeyPress(Avalonia.Input.Key.Escape, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
        session.PointerUp(x - 60, y, PointerButton.Left, Modifiers.None);
        await Settle(view);
        Assert.Equal(held, Core.Files.GraphFile.Write(view.Store.State.Graph));
        Assert.NotEqual(before, held);
        window.Close();
    }

    // A List of a box, a lid and lid_raised, a Rotate of the lid: lid_raised uses lid inside the List.
    private static async Task<(Node Box, Node Raised, Node Parts)> TurnedLidInAList(MainView view)
    {
        var box = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("box");
        var lid = Node.Create("part.box", 1, ("length", Mm(30)), ("width", Mm(16)), ("height", Mm(4))).WithName("lid");
        var raised = Node.Create("op.rotate", 1, ("shape", new NodeReference(lid.Id)), ("axis", new Literal(AxisValue.Named("Z")!)),
            ("angle", new Literal(new NumberValue(10, Dimension.Angle)))).WithName("lid_raised");
        var parts = Node.Create(Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", box, lid, raised));
        await view.OpenExampleAsync(Graph.Of(parts), "Example");
        await Settle(view);
        return (box, raised, parts);
    }

    [AvaloniaFact]
    public async Task Putting_on_a_part_that_uses_another_item_says_so_in_the_window()
    {
        // The maker's own words at that moment: the message shown with the edit (and heard), read from the window.
        var (window, view) = Open();
        var (box, raised, parts) = await TurnedLidInAList(view);
        PickInOrder(view, (raised, Face(view, raised, f => f.NormalAt().Z < -0.5)), (box, Face(view, box, f => f.NormalAt().Z > 0.5)));
        var pair = PicksPanel.ReadPair(view.Store.State).Pair!;
        PickActions.ForPair(view.Store, pair).Single(a => a.Id == "place-on").Invoke(_ => { });
        await Settle(view);
        Assert.Equal(4, view.Store.State.Graph[parts.Id].Blocks[^1].Nodes.Count);
        var told = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ToldText" && t.IsEffectivelyVisible).Text;
        Assert.Contains("parts now holds both lid_raised as it was and lid_raised placed: lid_raised uses lid, which only exists inside parts", told);
        Assert.Contains("Hide or suppress lid_raised as it was, or draw lid_raised outside parts.", told);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Move_in_the_view_on_a_Move_in_a_List_shows_its_own_arrows_which_edit_it_and_never_a_second_Move()
    {
        var (window, view) = Open();
        var box = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("box");
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(box.Id)), ("by", Core.Operations.Literals.Vector(5, 0, 0))).WithName("moved");
        var parts = Node.Create(Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", box, moved));
        await view.OpenExampleAsync(Graph.Of(parts), "Example");
        view.Store.Dispatch(s => Commands.Select(s, moved.Id));
        await Settle(view);
        var item = view.PaletteCommands().Single(i => i.Title == "Move in the view");
        // The triad on a Move: its own arrows and squares edit its By (none adds a Move); its rings add a Rotate.
        Assert.Null(item.Unavailable);
        item.Run();
        await Settle(view);
        var handles = view.Model.NodeHandles;
        Assert.All(handles.Where(h => h.Parameter.Name == "by"), h => Assert.Null(h.Adds));
        Assert.Equal(3, handles.Count(h => h.Adds == Handles.RotateOperation));
        Assert.DoesNotContain(handles, h => h.Adds == Handles.MoveOperation);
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
        // Beside Put on the bed (one face: which way up the part prints), read apart: a move in the model names its parts.
        Assert.Equal("Put on the bed", offered.Single(a => a.Id == "bed").Label);
        Assert.Equal("Put on that face", offered.Single(a => a.Id == "place-on").Label);

        // Two faces on two parts: the placements, named from the picks, and no Put on the bed (that takes one face).
        PickInOrder(view, (lid, 0), (box, 1));
        var pair = PickActions.ForPair(view.Store, PicksPanel.ReadPair(view.Store.State).Pair!);
        Assert.Equal("Put lid on box", pair.Single(a => a.Id == "place-on").Label);
        Assert.Equal("Put lid on box", pair.Single(a => a.Id == "place-on").Toolbar);
        Assert.DoesNotContain(pair, a => a.Label.Contains("bed", StringComparison.Ordinal));

        // Three faces on two parts.
        PickInOrder(view, (lid, 0), (lid, 1), (box, 0));
        Assert.Null(PicksPanel.ReadPair(view.Store.State).Pair);
        Assert.Contains("3 faces are picked on 2 parts", PicksPanel.ReadPair(view.Store.State).Problem);
        window.Close();
    }
}
