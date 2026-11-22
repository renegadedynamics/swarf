using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Several nodes selected at once, through the app (C15; D2 of docs/format-4.md, "Several selected"; C26): the clicks and
/// keys that select them, how the rows, the inspector, the status line and assistive technology show them, and the
/// keys that act on them all, each one undo step; the delete's one question kept true while it waits; and a drag of one
/// of them moving them all.
/// </summary>
public sealed class SeveralSelectedUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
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

    // plate, three steps on it (a run), a box apart, and a step on the box.
    private static async Task<(Window, MainView, Node[] Nodes)> Model()
    {
        var (window, view) = Open();
        var plate = Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(10)), ("height", Mm(5))).WithName("plate");
        var a = Node.Create("op.move", 1, ("shape", new NodeReference(plate.Id)), ("by", Literals.Vector(1, 0, 0))).WithName("a");
        var b = Node.Create("op.move", 1, ("shape", new NodeReference(a.Id)), ("by", Literals.Vector(2, 0, 0))).WithName("b");
        var boss = Node.Create("part.box", 1, ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(4))).WithName("boss");
        var lifted = Node.Create("op.move", 1, ("shape", new NodeReference(boss.Id)), ("by", Literals.Vector(0, 0, 5))).WithName("lifted");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, a, b, boss, lifted), "several.swarf"));
        await Settle(view);
        return (window, view, [plate, a, b, boss, lifted]);
    }

    private static GraphPanel Panel(MainView view) => view.GetVisualDescendants().OfType<GraphPanel>().Single();

    private static Border Row(MainView view, int number) =>
        Panel(view).GetVisualDescendants().OfType<Border>().First(b => b.Name == $"Node{number}");

    private static async Task Click(Window window, MainView view, int number, RawInputModifiers keys = RawInputModifiers.None)
    {
        var row = Row(view, number);
        var at = row.TranslatePoint(new Point(300, row.Bounds.Height / 2), window)!.Value;
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left, keys);
        window.MouseUp(at, MouseButton.Left, keys);
        await Settle(view);
    }

    private static void Key(Window window, Key key, RawInputModifiers keys = RawInputModifiers.None) =>
        window.KeyPress(key, keys, PhysicalKey.None, null);

    private static IReadOnlyList<string?> Names(AppState s) => [.. s.SelectedInOrder.Select(i => s.Graph[i].Name)];

    [AvaloniaFact]
    public async Task Ctrl_and_shift_clicks_select_several_and_every_view_of_them_says_so_once()
    {
        var (window, view, _) = await Model();
        var heard = new List<string>();
        view.Announcer.Announced += (words, _) => heard.Add(words);
        await Click(window, view, 2);
        await Click(window, view, 4, RawInputModifiers.Control);
        Assert.Equal(["a", "boss"], Names(view.Store.State));
        Assert.Equal("boss", view.Store.State.SelectedNode!.Name); // the last clicked is the primary

        // Shift+click from the anchor (boss) to b: b and boss, b the primary.
        await Click(window, view, 3, RawInputModifiers.Shift);
        Assert.Equal(["b", "boss"], Names(view.Store.State));
        Assert.Equal("b", view.Store.State.SelectedNode!.Name);

        // The rows: both shaded; the primary outlined, the other not.
        Assert.Equal(Row(view, 3).Background?.ToString(), Row(view, 4).Background?.ToString());
        Assert.True(Row(view, 3).BorderThickness.Left > 0);
        Assert.Equal(0, Row(view, 4).BorderThickness.Left);

        // The inspector says how many and which, and offers what acts on them all; the status line counts them.
        var inspector = view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "SeveralSelected");
        Assert.StartsWith("2 nodes selected: b, boss.", inspector.Text, StringComparison.Ordinal);
        Assert.Contains(view.GetVisualDescendants().OfType<Button>(), b => b.Name == "SeveralDelete" && b.IsEffectivelyVisible);
        Assert.Contains("2 nodes selected", view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "ViewStatus").Text, StringComparison.Ordinal);

        // Assistive technology: a list of several choices, its selection both rows, the change said once in words.
        var peer = (ISelectionProvider)ControlAutomationPeer.CreatePeerForElement(Panel(view));
        Assert.True(peer.CanSelectMultiple);
        Assert.Equal(2, peer.GetSelection().Count);
        Assert.Equal(2, view.GetVisualDescendants().OfType<ListRow>().Count(r => r.IsSelected));
        Assert.Contains("2 nodes selected: b, boss; showing b.", heard);
        Assert.Single(heard, w => w.StartsWith("2 nodes selected: b, boss", StringComparison.Ordinal));

        // A plain click on one of them selects it alone.
        await Click(window, view, 4);
        Assert.Equal(["boss"], Names(view.Store.State));
        Assert.Single(view.GetVisualDescendants().OfType<ListRow>(), r => r.IsSelected);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_keys_select_all_extend_and_go_back_to_one_and_act_on_them_all_in_one_step()
    {
        var (window, view, nodes) = await Model();
        await Click(window, view, 4);
        Panel(view).Focus();
        Key(window, Avalonia.Input.Key.Down, RawInputModifiers.Shift);
        await Settle(view);
        Assert.Equal(["boss", "lifted"], Names(view.Store.State));
        Key(window, Avalonia.Input.Key.Escape);
        await Settle(view);
        Assert.Equal(["lifted"], Names(view.Store.State)); // the primary, which Shift moved on

        Key(window, Avalonia.Input.Key.A, RawInputModifiers.Control);
        await Settle(view);
        Assert.Equal(5, view.Store.State.Selection.Count);

        // Ctrl+E: all suppressed (none was), in one step; again, all back on.
        var undo = view.Store.State.History.Undo.Count;
        Key(window, Avalonia.Input.Key.E, RawInputModifiers.Control);
        await Settle(view);
        Assert.All(nodes, n => Assert.True(view.Store.State.Graph[n.Id].Suppressed));
        Assert.Equal(undo + 1, view.Store.State.History.Undo.Count);
        Key(window, Avalonia.Input.Key.E, RawInputModifiers.Control);
        await Settle(view);
        Assert.All(nodes, n => Assert.False(view.Store.State.Graph[n.Id].Suppressed));

        // Ctrl+D on boss and lifted: their copies together, below them, selected, lifted2 working on boss2.
        await Click(window, view, 4);
        await Click(window, view, 5, RawInputModifiers.Shift);
        Key(window, Avalonia.Input.Key.D, RawInputModifiers.Control);
        await Settle(view);
        var s = view.Store.State;
        Assert.Equal(["plate", "a", "b", "boss", "lifted", "boss2", "lifted2"], s.Graph.Nodes.Select(n => n.Name));
        Assert.Equal(["boss2", "lifted2"], Names(s));
        Assert.Equal(new NodeReference(s.Graph.Nodes[5].Id), s.Graph.Nodes[6].Arguments["shape"]);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Delete_asks_once_for_them_all_and_the_question_is_withdrawn_if_one_of_them_goes_meanwhile()
    {
        var (window, view, nodes) = await Model();
        await Click(window, view, 1);
        await Click(window, view, 2, RawInputModifiers.Shift);
        Panel(view).Focus();
        Key(window, Avalonia.Input.Key.Delete);
        await Settle(view);
        var question = view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "BannerText" && t.IsEffectivelyVisible).Text!;
        Assert.StartsWith("Delete 2 nodes (plate, a)?", question, StringComparison.Ordinal);

        // An assistant (or anything) deletes a meanwhile: the question about both no longer applies, and is withdrawn.
        view.Store.Dispatch(st => Commands.DeleteNode(st, nodes[1].Id, view.Store.Registry) with { Selection = st.Selection });
        await Settle(view);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "BannerText" && t.IsEffectivelyVisible && t.Text!.StartsWith("Withdrawn:", StringComparison.Ordinal));
        Assert.NotNull(view.Store.State.Graph.Find(nodes[0].Id)); // nothing more was deleted

        // Asked again, and answered yes: both go, in one step, and undo brings both back.
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        view.Store.Dispatch(st => Selecting.Nodes(st, [nodes[0].Id, nodes[1].Id]));
        await Settle(view);
        Panel(view).Focus();
        Key(window, Avalonia.Input.Key.Delete);
        await Settle(view);
        var yes = view.GetVisualDescendants().OfType<Button>().First(b => b.Name == "BannerYes" && b.IsEffectivelyVisible);
        yes.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.Null(view.Store.State.Graph.Find(nodes[0].Id));
        Assert.Null(view.Store.State.Graph.Find(nodes[1].Id));
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.NotNull(view.Store.State.Graph.Find(nodes[0].Id));
        Assert.NotNull(view.Store.State.Graph.Find(nodes[1].Id));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Folding_a_group_with_two_selected_says_so_and_a_delete_then_asks_naming_what_it_holds()
    {
        var (window, view) = Open();
        var inner = Node.Create("part.box", 1, ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(4))).WithName("inner");
        var lid = Node.Create("part.box", 1, ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(1))).WithName("lid");
        var parts = Node.Create(Flow.Group, 1).WithName("parts").WithBlocks(Block.Of("nodes", inner, lid));
        var plate = Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(10)), ("height", Mm(5))).WithName("plate");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, parts), "fold.swarf"));
        view.Store.Dispatch(s => Selecting.Nodes(Commands.Expand(s, parts.Id, true), [inner.Id, lid.Id]));
        await Settle(view);
        view.Store.Dispatch(s => Commands.Expand(s, parts.Id, false));
        await Settle(view);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "BannerText" && t.IsEffectivelyVisible &&
                                                                              t.Text!.StartsWith("The selection is now parts, which holds the 2 you had selected", StringComparison.Ordinal));
        Panel(view).Focus();
        Key(window, Avalonia.Input.Key.Delete);
        await Settle(view);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "BannerText" && t.IsEffectivelyVisible &&
                                                                              t.Text == "Delete parts, and the 2 nodes it holds (the 2 you had selected among them, before it was folded)? Nothing else uses it.");
        Assert.NotNull(view.Store.State.Graph.Find(parts.Id)); // asked, not done
        window.Close();
    }

    // Grabs a row, holds Ctrl+Shift (as they are), and goes the given distance: the legend while held, then let go.
    private static async Task<string> DragAsTheyAre(Window window, MainView view, int number, double by)
    {
        var row = Row(view, number);
        var from = row.TranslatePoint(new Point(300, row.Bounds.Height / 2), window)!.Value;
        var held = RawInputModifiers.LeftMouseButton;
        window.MouseDown(from, MouseButton.Left);
        await Settle(view);
        window.MouseMove(from + new Point(0, 3), held);
        window.MouseMove(from + new Point(0, 6), held);
        await Settle(view);
        var keys = RawInputModifiers.Control | RawInputModifiers.Shift;
        window.KeyPress(Avalonia.Input.Key.LeftShift, RawInputModifiers.Shift, PhysicalKey.ShiftLeft, null);
        window.KeyPress(Avalonia.Input.Key.LeftCtrl, keys, PhysicalKey.ControlLeft, null);
        await Settle(view);
        var legend = string.Join(" / ", Panel(view).GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
        for (var k = 1; k <= 20; k++)
        {
            window.MouseMove(from + new Point(0, 6 + (by - 6) * k / 20.0), held | keys);
            Dispatcher.UIThread.RunJobs();
        }

        await Settle(view);
        window.MouseUp(from + new Point(0, by), MouseButton.Left, keys);
        await Settle(view);
        return legend;
    }

    [AvaloniaFact]
    public async Task A_gather_that_moves_nothing_holds_what_comes_between_and_a_drop_in_place_moves_nothing()
    {
        // a, b and j joining them: a and j selected, as they are, grabbed by a: b, which j uses, sits between them and is
        // held with them; let go where it began, nothing moves, and no step is added.
        var (window, view) = Open();
        var a = Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(10)), ("height", Mm(5))).WithName("a");
        var b = Node.Create("part.box", 1, ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(9))).WithName("b");
        var j = Node.Create("op.join", 1, ("target", new NodeReference(a.Id)), ("tool", new NodeReference(b.Id))).WithName("j");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(a, b, j), "join.swarf"));
        await Settle(view);
        await Click(window, view, 1);
        await Click(window, view, 3, RawInputModifiers.Control);
        var steps = view.Store.State.History.Undo.Count;
        var legend = await DragAsTheyAre(window, view, 1, 6);
        Assert.Contains("holding the 2 nodes selected, as they are, and between them b", legend, StringComparison.Ordinal);
        Assert.Equal(["a", "b", "j"], view.Store.State.Graph.Nodes.Select(n => n.Name));
        Assert.Equal(steps, view.Store.State.History.Undo.Count);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_gather_with_a_node_between_moves_all_it_holds_and_says_so()
    {
        // p, z, r (of z) and q (of r): z and q, as they are, grabbed by z and dragged up past p: z, r and q go, and the
        // account names all three.
        var (window, view) = Open();
        var p = Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(10)), ("height", Mm(5))).WithName("p");
        var z = Node.Create("part.box", 1, ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(4))).WithName("z");
        var r = Node.Create("op.move", 1, ("shape", new NodeReference(z.Id)), ("by", Literals.Vector(1, 0, 0))).WithName("r");
        var q = Node.Create("op.move", 1, ("shape", new NodeReference(r.Id)), ("by", Literals.Vector(2, 0, 0))).WithName("q");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(p, z, r, q), "zrq.swarf"));
        await Settle(view);
        await Click(window, view, 2);
        await Click(window, view, 4, RawInputModifiers.Control);
        var legend = await DragAsTheyAre(window, view, 2, -45);
        Assert.Contains("and between them r", legend, StringComparison.Ordinal);
        var s = view.Store.State;
        Assert.Equal(["z", "r", "q", "p"], s.Graph.Nodes.Select(n => n.Name));
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text?.Contains("z, r, q", StringComparison.Ordinal) == true);
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.Equal(["p", "z", "r", "q"], view.Store.State.Graph.Nodes.Select(n => n.Name)); // one step
        window.Close();
    }

    [AvaloniaFact]
    public async Task Dragging_one_of_several_moves_them_all_and_scattered_ones_are_gathered()
    {
        var (window, view, nodes) = await Model();
        // a (with its run, plate and b) and lifted (with its run, boss) are the whole graph; a and lifted as they are
        // (Ctrl+Shift) are scattered: gathered round lifted, b (which uses a) coming down with a, boss staying.
        await Click(window, view, 2);
        await Click(window, view, 5, RawInputModifiers.Control);
        var row = Row(view, 5);
        var from = row.TranslatePoint(new Point(300, row.Bounds.Height / 2), window)!.Value;
        var held = RawInputModifiers.LeftMouseButton;
        window.MouseDown(from, MouseButton.Left);
        await Settle(view);
        window.MouseMove(from + new Point(0, 3), held);
        window.MouseMove(from + new Point(0, 6), held);
        await Settle(view);
        Assert.True(Panel(view).Dragging);
        var keys = RawInputModifiers.Control | RawInputModifiers.Shift;
        window.KeyPress(Avalonia.Input.Key.LeftShift, RawInputModifiers.Shift, PhysicalKey.ShiftLeft, null);
        window.KeyPress(Avalonia.Input.Key.LeftCtrl, keys, PhysicalKey.ControlLeft, null);
        await Settle(view);
        Assert.Contains("holding the 2 nodes selected, as they are", string.Join(" / ", Panel(view).GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)), StringComparison.Ordinal);
        window.MouseUp(from + new Point(0, 6), MouseButton.Left, keys);
        await Settle(view);
        var s = view.Store.State;
        Assert.Equal(["plate", "boss", "a", "b", "lifted"], s.Graph.Nodes.Select(n => n.Name));
        Assert.Equal(["a", "lifted"], Names(s)); // still selected
        Assert.Empty(References.InputsChanged(Commands.Undo(s).Graph, s.Graph));
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.Equal(nodes.Select(n => n.Name), view.Store.State.Graph.Nodes.Select(n => n.Name)); // one step

        // b and boss are side by side: Alt+Down moves both with their runs, said; Alt+Shift (a splice) is refused, said.
        await Click(window, view, 3);
        await Click(window, view, 4, RawInputModifiers.Control);
        Panel(view).Focus();
        Key(window, Avalonia.Input.Key.Down, RawInputModifiers.Alt | RawInputModifiers.Shift);
        await Settle(view);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text?.StartsWith("A splice takes one node", StringComparison.Ordinal) == true);
        window.Close();
    }
}
