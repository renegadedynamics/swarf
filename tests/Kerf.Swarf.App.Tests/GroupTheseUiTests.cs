using Avalonia;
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
/// Group these and Ungroup through the app (C15, proposed 23 November 2026), and a value the selected nodes share: the key
/// (Ctrl+G, Ctrl+Shift+G), the palette and the row's menu reaching the one command, its reason where it can't be done, the
/// question before the graph's last node is wrapped, and the inspector's shared value, "mixed" where they differ, written
/// to all in one undo step. A window of its own for each.
/// </summary>
public sealed class GroupTheseUiTests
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

    private static Node Box(string name, double height) => Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(10)), ("height", Mm(height))).WithName(name);

    // plate, boss and peg side by side, a step on peg, and a last box.
    private static async Task<(Window, MainView, Node Plate, Node Boss, Node Peg, Node Lifted)> Model()
    {
        var (window, view) = Open();
        var plate = Box("plate", 5);
        var boss = Box("boss", 8);
        var peg = Box("peg", 5);
        var lifted = Node.Create("op.move", 1, ("shape", new NodeReference(peg.Id)), ("by", Literals.Vector(0, 0, 5))).WithName("lifted");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, boss, peg, lifted, Box("last", 2)), "group.swarf"));
        await Settle(view);
        return (window, view, plate, boss, peg, lifted);
    }

    private static void Key(Window window, Key key, RawInputModifiers keys = RawInputModifiers.None) =>
        window.KeyPress(key, keys, PhysicalKey.None, null);

    private static T Find<T>(MainView view, string name) where T : Control =>
        view.GetVisualDescendants().OfType<T>().First(c => c.Name == name && c.IsEffectivelyVisible);

    [AvaloniaFact]
    public async Task Ctrl_G_wraps_the_selected_nodes_in_a_group_and_Ctrl_Shift_G_lets_them_out_each_one_undo_step()
    {
        var (window, view, plate, boss, peg, lifted) = await Model();
        view.Store.Dispatch(s => Selecting.Nodes(s, [plate.Id, boss.Id, peg.Id]));
        await Settle(view);
        view.Graph.Focus();
        var undos = view.Store.State.History.Undo.Count;
        Key(window, Avalonia.Input.Key.G, RawInputModifiers.Control);
        await Settle(view);
        var s = view.Store.State;
        var group = Assert.Single(s.Graph.Nodes, n => n.Operation == Flow.Group);
        Assert.Equal("group1", group.Name);
        Assert.Equal([plate.Id, boss.Id, peg.Id], group.Block("nodes")!.Nodes.Select(n => n.Id));
        Assert.Equal([group.Id], s.SelectedInOrder);
        Assert.Equal(new NodeReference(group.Id), s.Graph[lifted.Id].Arguments["shape"]); // the group hands on its shape, peg
        Assert.Equal(undos + 1, s.History.Undo.Count);
        Assert.IsType<PartValue>(s.ResultOf(lifted.Id));

        // Ungroup: the graph as it was, the three selected again.
        view.Graph.Focus();
        Key(window, Avalonia.Input.Key.G, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Settle(view);
        Assert.Equal(Core.Files.GraphFile.Write(Commands.Undo(s).Graph), Core.Files.GraphFile.Write(view.Store.State.Graph));
        Assert.Equal([plate.Id, boss.Id, peg.Id], view.Store.State.SelectedInOrder);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_palette_and_the_rows_menu_reach_the_one_command_and_say_why_not()
    {
        var (window, view, plate, _, peg, _) = await Model();
        view.Store.Dispatch(s => s with { Selection = NodeSelection.None });
        await Settle(view);
        var palette = view.PaletteCommands();
        var group = palette.Single(i => i.Title == "Group these");
        Assert.Equal(Ui.Keys("Ctrl+G"), Ui.Keys(group.Shortcut!));
        Assert.Equal("Nothing is selected to group: select a node first.", group.Unavailable);

        // Not side by side: the command's own reason, the same in the palette and the menu.
        view.Store.Dispatch(s => Selecting.Nodes(s, [plate.Id, peg.Id]));
        await Settle(view);
        var refused = view.PaletteCommands().Single(i => i.Title == "Group these").Unavailable;
        Assert.Equal("A group wraps nodes side by side, and boss is between those selected. Select it too, or drag the nodes together first (a drag gathers them), then group them.", refused);
        var entry = view.NodeMenuEntries().Single(e => e.Title == "Group these");
        Assert.Equal(refused, entry.Unavailable);
        Assert.DoesNotContain(view.NodeMenuEntries(), e => e.Title == "Ungroup"); // only on a group

        // A key pressed anyway says the reason, and nothing changes.
        var graph = view.Store.State.Graph;
        view.Graph.Focus();
        Key(window, Avalonia.Input.Key.G, RawInputModifiers.Control);
        await Settle(view);
        Assert.Same(graph, view.Store.State.Graph);

        // On a group, Ungroup is in its menu, with its key.
        view.Store.Dispatch(s => Commands.GroupThese(Selecting.Nodes(s, [plate.Id]), view.Store.Registry, [plate.Id]));
        await Settle(view);
        var ungroup = view.NodeMenuEntries().Single(e => e.Title == "Ungroup");
        Assert.Null(ungroup.Unavailable);
        Assert.Equal(Ui.Keys("Ctrl+Shift+G"), ungroup.Keys);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Wrapping_the_graphs_last_node_asks_nothing_as_the_group_gives_its_shape()
    {
        var (window, view, _, _, _, _) = await Model();
        var last = view.Store.State.Graph.Nodes[^1];
        var lifted = view.Store.State.Graph.Nodes[^2];
        view.Store.Dispatch(s => Selecting.Nodes(s, [lifted.Id, last.Id]));
        await Settle(view);
        var graph = view.Store.State.Graph;
        await view.GroupAsync();
        await Settle(view);
        Assert.NotSame(graph, view.Store.State.Graph);
        Assert.Equal(Flow.Group, view.Store.State.Graph.Nodes[^1].Operation);
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(), b => b.Name == "BannerYes" && b.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_value_they_share_is_shown_once_mixed_where_it_differs_and_written_to_all_in_one_step()
    {
        var (window, view, plate, boss, peg, _) = await Model();
        view.Store.Dispatch(s => Selecting.Nodes(s, [plate.Id, boss.Id, peg.Id]));
        await Settle(view);
        var height = Find<TextBox>(view, "Edit.height");
        Assert.Equal("", height.Text ?? "");
        Assert.Equal("mixed", height.PlaceholderText);
        Assert.Equal("Mixed: the 3 selected hold 5 mm and 8 mm.", Find<TextBlock>(view, "Shared.height").Text);
        // Length they hold alike: shown, as itself.
        Assert.StartsWith("20", Find<TextBox>(view, "Edit.length").Text);
        Assert.Contains("Height", Find<TextBlock>(view, "SeveralSelected").Text);
        Assert.Contains("shared by all 3", Find<TextBlock>(view, "SeveralSelected").Text);

        var undos = view.Store.State.History.Undo.Count;
        height.Focus();
        height.Text = "12";
        Key(window, Avalonia.Input.Key.Enter);
        await Settle(view);
        var s = view.Store.State;
        Assert.All([plate.Id, boss.Id, peg.Id], id => Assert.Equal(12, ((NumberValue)((Literal)s.Graph[id].Arguments["height"]).Value).Number));
        Assert.Equal(undos + 1, s.History.Undo.Count);
        Assert.Equal([plate.Id, boss.Id, peg.Id], s.SelectedInOrder);

        // An expression isn't written to all: said under the box, nothing changed.
        var box = Find<TextBox>(view, "Edit.height");
        box.Focus();
        box.Text = "plate.height * 2";
        Key(window, Avalonia.Input.Key.Enter);
        await Settle(view);
        Assert.Same(s.Graph, view.Store.State.Graph);
        Assert.StartsWith("\"plate.height * 2\"", Find<TextBlock>(view, "Problem.height").Text);
        window.Close();
    }

    /// <summary>B3 of the review: a mixed value has no current option, so choosing the parameter's default (what one of
    /// them holds) writes it to all; and typing the figure one of them holds writes it to the others.</summary>
    [AvaloniaFact]
    public async Task A_mixed_value_set_to_what_one_of_them_holds_is_written_to_all()
    {
        var (window, view) = Open();
        var a = Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(10)), ("height", Mm(5)), ("align", new Literal(new ChoiceValue("centre")))).WithName("a");
        var b = Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(10)), ("height", Mm(8))).WithName("b");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(a, b, Node.Create("part.box", 1).WithName("last")), "r.swarf"));
        await Settle(view);
        view.Store.Dispatch(s => Selecting.Nodes(s, [a.Id, b.Id]));
        await Settle(view);
        var p = Registry.Default.Find("part.box")!.Parameter("align")!;
        var usual = ((ChoiceValue)p.Default!).Choice;
        var combo = Find<ComboBox>(view, "Edit.align");
        Assert.Null(combo.SelectedItem); // mixed: no option shown as if all held it
        Assert.Equal("mixed", combo.PlaceholderText);
        var undos = view.Store.State.History.Undo.Count;
        combo.SelectedItem = p.Choices!.First(c => c.Key == usual);
        await Settle(view);
        var s1 = view.Store.State;
        Assert.Equal(new Literal(new ChoiceValue(usual)), s1.Graph[a.Id].Arguments["align"]);
        Assert.Equal(undos + 1, s1.History.Undo.Count);

        // The figure a holds (5 mm), typed with the heights mixed: written to b too.
        var height = Find<TextBox>(view, "Edit.height");
        height.Focus();
        height.Text = "5";
        Key(window, Avalonia.Input.Key.Enter);
        await Settle(view);
        Assert.Equal(5, ((NumberValue)((Literal)view.Store.State.Graph[b.Id].Arguments["height"]).Value).Number);
        window.Close();
    }
}
