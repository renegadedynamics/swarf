using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;
using static Kerf.Swarf.App.Tests.FocusKeysUiTests;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The banner and the keys (the review of the keys fix, 21 November 2026): nothing in a banner gives the node its keys;
/// Esc answers a question Cancel, or dismisses a message the focus is in; and while a question about the document waits,
/// nothing changes the document behind it, wherever the focus is, so a maker can never end with a node deleted while the
/// banner still asks about another.
/// </summary>
public sealed class BannerKeysUiTests
{
    private static NodeId Named(MainView view, string name) => Tree.AllNodes(view.Store.State.Graph).Single(n => n.Name == name).Id;

    private static int Count(MainView view) => Tree.AllNodes(view.Store.State.Graph).Count;

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    // block, then round, which rounds it; block selected and Delete pressed in the graph: the question is asked.
    private static async Task<(Window Window, MainView View, GraphPanel Graph)> Asked()
    {
        var (window, view, _) = await Open();
        var graph = view.GetVisualDescendants().OfType<GraphPanel>().Single();
        view.Store.Dispatch(s => Commands.Select(s, Named(view, "block")));
        await Settle(window, view);
        graph.Focus();
        await Press(window, view, Key.Delete, RawInputModifiers.None, PhysicalKey.Delete);
        Assert.StartsWith("Delete block?", Banners(view), StringComparison.Ordinal);
        return (window, view, graph);
    }

    private static readonly (Key Key, RawInputModifiers Modifiers, PhysicalKey Physical, string Name)[] NodesKeys =
    [
        (Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, "Down"),
        (Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, "Up"),
        (Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, "Delete"),
        (Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, "Backspace"),
        (Key.D, RawInputModifiers.Control, PhysicalKey.D, "Ctrl+D"),
        (Key.V, RawInputModifiers.Control, PhysicalKey.V, "Ctrl+V"),
        (Key.X, RawInputModifiers.Control, PhysicalKey.X, "Ctrl+X"),
        (Key.F2, RawInputModifiers.None, PhysicalKey.F2, "F2"),
    ];

    /// <summary>The review's case: on the question's Cancel or Yes, Down moved the selection, and Delete then deleted
    /// round at once while the banner still asked "Delete block?"; Ctrl+D and Ctrl+V each added a node.</summary>
    [AvaloniaTheory]
    [InlineData("BannerNo")]
    [InlineData("BannerYes")]
    public async Task On_a_questions_buttons_the_nodes_keys_do_nothing(string button)
    {
        var (window, view, graph) = await Asked();
        view.Copy(Named(view, "round")); // something to paste, so a paste taken would show
        var question = Banners(view);
        var count = Count(view);
        var round = Named(view, "round");
        foreach (var (key, modifiers, physical, name) in NodesKeys)
        {
            Find<Button>(view, button).Focus();
            await Settle(window, view);
            var selected = view.Store.State.Selected;
            await Press(window, view, key, modifiers, physical);
            Assert.True(selected == view.Store.State.Selected, $"{name} on the question's {button} moved the selection.");
            Assert.True(count == Count(view), $"{name} on the question's {button} changed the nodes.");
            Assert.True(question == Banners(view), $"{name} on the question's {button} changed the banner to \"{Banners(view)}\".");
            Assert.False(graph.Naming, $"{name} on the question's {button} began naming a node.");
        }

        Assert.NotNull(view.Store.State.Graph.Find(round));
        window.Close();
    }

    /// <summary>The worst case can't happen: while the question waits, wherever the focus is, nothing deletes, adds or
    /// moves a node behind it, and the question says to answer it first.</summary>
    [AvaloniaTheory]
    [InlineData("graph")]
    [InlineData("nothing")]
    [InlineData("view")]
    public async Task While_a_question_waits_nothing_changes_the_document_behind_it(string place)
    {
        var (window, view, graph) = await Asked();
        view.Copy(Named(view, "round"));
        var count = Count(view);
        view.Store.Dispatch(s => Commands.Select(s, Named(view, "round"))); // selecting still works
        await Settle(window, view);
        Assert.Equal(Named(view, "round"), view.Store.State.Selected);
        foreach (var (key, modifiers, physical, name) in NodesKeys.Where(k => k.Key is not (Key.F2 or Key.Up or Key.Down)).Append((Key.Up, RawInputModifiers.Alt, PhysicalKey.ArrowUp, "Alt+Up"))
                     .Append((Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "Ctrl+Z")))
        {
            switch (place)
            {
                case "graph": graph.Focus(); break;
                case "view": view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single().Focus(); break;
                default: TopLevel.GetTopLevel(window)!.FocusManager!.Focus(null); break;
            }

            await Settle(window, view);
            var before = view.Store.State.Graph;
            await Press(window, view, key, modifiers, physical);
            Assert.True(ReferenceEquals(before, view.Store.State.Graph), $"{name} from the {place} changed the document while the question waited.");
            Assert.StartsWith("Delete block?", Banners(view), StringComparison.Ordinal);
        }

        Assert.Equal(count, Count(view));
        Assert.True(Find<TextBlock>(view, "BannerFirst").IsVisible, "The question didn't say to answer it first.");
        // From the palette, too.
        view.PaletteCommands().Single(c => c.Title == "Duplicate the node").Run();
        await Settle(window, view);
        Assert.Equal(count, Count(view));

        // Answered, the delete it asked about is made, and nothing else.
        Click(Find<Button>(view, "BannerYes"));
        await Settle(window, view);
        Assert.Equal(count - 1, Count(view));
        Assert.DoesNotContain(Tree.AllNodes(view.Store.State.Graph), n => n.Name == "block");
        Assert.Contains(Tree.AllNodes(view.Store.State.Graph), n => n.Name == "round");
        window.Close();
    }

    /// <summary>Esc answers the question Cancel, wherever the focus is, before any other owner: with choosing going on
    /// behind the banner, the first Esc cancels the question and the choosing stays; a second Esc cancels the choosing.</summary>
    [AvaloniaFact]
    public async Task Esc_answers_a_question_Cancel_first_and_a_second_Esc_goes_on()
    {
        var (window, view, _) = await Open();
        view.PaletteCommands().Single(i => i.Id == "part.box").Run();
        await Settle(window, view);
        view.PaletteCommands().Single(i => i.Id == "op.fillet").Run();
        await Settle(window, view);
        Assert.NotNull(view.Store.State.Choosing);
        var block = Named(view, "block");
        var asked = view.AskThenApplyAsync(s => Deleting.Plan(s.Graph, view.Store.Registry, block), s => Commands.DeleteNode(s, block, view.Store.Registry));
        await Settle(window, view);
        Assert.StartsWith("Delete block?", Banners(view), StringComparison.Ordinal);

        Find<Button>(view, "BannerNo").Focus();
        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        Assert.Equal("", Banners(view));
        Assert.True(asked.IsCompleted);
        Assert.NotNull(view.Store.State.Graph.Find(block));
        Assert.True(view.Store.State.Choosing is not null, "Esc on the question cancelled the choosing behind it too.");

        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        Assert.Null(view.Store.State.Choosing);
        window.Close();
    }

    /// <summary>A message and a fault: the node's keys on their buttons do nothing (Delete there neither deletes nor
    /// replaces the banner with a question); Esc with the focus in the banner dismisses it.</summary>
    [AvaloniaTheory]
    [InlineData("message")]
    [InlineData("fault")]
    public async Task On_a_message_or_a_fault_the_nodes_keys_do_nothing_and_Esc_dismisses_it(string kind)
    {
        var (window, view, _) = await Open();
        view.Store.Dispatch(s => Commands.Select(s, Named(view, "block")));
        await Settle(window, view);
        if (kind == "fault")
        {
            view.SayFault(new SwarfFault(new InvalidOperationException("a test's fault"), FaultDuring.Command, DateTimeOffset.UnixEpoch));
        }
        else
        {
            view.ShowMessage("Something went wrong, as a test says.");
        }

        await Settle(window, view);
        var said = Banners(view);
        var count = Count(view);
        var button = kind == "fault" ? Find<Button>(view, "FaultReport") : Find<Button>(view, "BannerDismiss");
        foreach (var (key, modifiers, physical, name) in NodesKeys)
        {
            button.Focus();
            await Settle(window, view);
            await Press(window, view, key, modifiers, physical);
            Assert.True(count == Count(view), $"{name} on the {kind}'s button changed the nodes.");
            Assert.True(said == Banners(view), $"{name} on the {kind}'s button changed the banner to \"{Banners(view)}\".");
        }

        button.Focus();
        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        Assert.Equal("", Banners(view));
        window.Close();
    }

    /// <summary>A message the focus isn't in stays at Esc, which goes to its next owner.</summary>
    [AvaloniaFact]
    public async Task Esc_elsewhere_leaves_a_message_for_its_next_owner()
    {
        var (window, view, _) = await Open();
        view.ShowMessage("Something went wrong, as a test says.");
        await Settle(window, view);
        view.GetVisualDescendants().OfType<GraphPanel>().Single().Focus();
        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        Assert.Equal("Something went wrong, as a test says.", Banners(view));
        window.Close();
    }

    /// <summary>The arrows move the focus among a question's own controls, as the toolkit does.</summary>
    [AvaloniaFact]
    public async Task The_arrows_move_among_a_questions_controls()
    {
        var (window, view, _) = await Asked();
        Find<Button>(view, "BannerYes").Focus();
        await Press(window, view, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight);
        Assert.Equal("BannerNo", (Focused(window) as Control)?.Name);
        window.Close();
    }
}
