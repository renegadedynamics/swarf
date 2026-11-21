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
/// Esc answers a question Cancel, or dismisses a message the focus is in; and a question about the document is kept true
/// while it waits, so a maker can never be asked about a node already gone, or answer words that no longer hold. Nothing
/// is refused because a question waits: the question is worked out again as the graph or the document changes, and shown
/// anew or withdrawn.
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

    // With "Delete block?" showing, on files the test controls; the document saved (clean) unless asked otherwise.
    private static async Task<(Window Window, MainView View, FakeFiles Files)> AskedOn(bool clean)
    {
        var files = new FakeFiles();
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), files) { BackspaceDeletesNode = true };
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        await DocScenes.Failure(view, "failure-named");
        await Settle(window, view);
        if (clean)
        {
            view.Store.Dispatch(s => s with { Saved = s.Graph });
        }

        view.Store.Dispatch(s => Commands.Select(s, Named(view, "block")));
        await Settle(window, view);
        view.GetVisualDescendants().OfType<GraphPanel>().Single().Focus();
        await Press(window, view, Key.Delete, RawInputModifiers.None, PhysicalKey.Delete);
        Assert.StartsWith("Delete block?", Banners(view), StringComparison.Ordinal);
        return (window, view, files);
    }

    private static string Spacer => Core.Files.GraphFile.Write(Examples.Spacer());

    /// <summary>The review's first case: Ctrl+O on a clean document while the question waits opens the file, which is
    /// then the document, and Ctrl+S saves it as itself; the question, about a document no longer open, is withdrawn.</summary>
    [AvaloniaFact]
    public async Task Open_then_save_while_a_question_waits_saves_the_opened_file_as_itself()
    {
        var (window, view, files) = await AskedOn(clean: true);
        files.ToOpen = ("spacer.swarf", System.Text.Encoding.UTF8.GetBytes(Spacer));
        await Press(window, view, Key.O, RawInputModifiers.Control, PhysicalKey.O);
        Assert.Equal("spacer.swarf", view.Store.State.FileName);
        Assert.DoesNotContain(Tree.AllNodes(view.Store.State.Graph), n => n.Name == "block");
        Assert.StartsWith("Withdrawn: \"Delete block?", Banners(view), StringComparison.Ordinal);
        Assert.DoesNotContain("BannerYes", view.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => b.Name));

        view.Store.Dispatch(s => Commands.Select(s, Tree.AllNodes(s.Graph)[0].Id)); // a change, so there is something to save
        await Press(window, view, Key.S, RawInputModifiers.Control, PhysicalKey.S);
        var saved = Core.Files.GraphFile.Read(files.Saved!);
        Assert.Equal(Tree.AllNodes(Examples.Spacer()).Select(n => n.Name), Tree.AllNodes(saved).Select(n => n.Name));
        window.Close();
    }

    /// <summary>Ctrl+N and Open example while the question waits: on a clean document the new one is made and the
    /// question withdrawn; on an unsaved one, the question to discard withdraws the waiting one first, said, then asks.</summary>
    [AvaloniaTheory]
    [InlineData("new", true)]
    [InlineData("new", false)]
    [InlineData("example", true)]
    [InlineData("example", false)]
    public async Task New_or_an_example_while_a_question_waits_makes_the_new_document(string what, bool clean)
    {
        var (window, view, _) = await AskedOn(clean);
        var started = what == "new" ? view.NewAsync() : view.OpenExampleAsync(Examples.Spacer(), "Spacer example");
        await Settle(window, view);
        if (!clean)
        {
            Assert.Contains("has unsaved changes", Banners(view), StringComparison.Ordinal);
            Assert.Contains(view.Waiting, w => w.StartsWith("Withdrawn: \"Delete block?", StringComparison.Ordinal));
            Click(view.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "Discard") && b.IsEffectivelyVisible));
            await Settle(window, view);
        }

        await started;
        Assert.DoesNotContain(Tree.AllNodes(view.Store.State.Graph), n => n.Name == "block");
        Assert.DoesNotContain("Delete block?", Banners(view).Replace("Withdrawn: \"Delete block?", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("Withdrawn: \"Delete block?", Banners(view) + string.Join("|", view.Waiting), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>The showcase while the question waits plays into its own new document, never the maker's.</summary>
    [AvaloniaFact]
    public async Task The_showcase_while_a_question_waits_plays_into_its_own_document()
    {
        var (window, view, _) = await AskedOn(clean: true);
        var before = view.Store.State.Document;
        var playing = view.ShowcaseAsync(TimeSpan.Zero);
        while (!playing.IsCompleted)
        {
            await Settle(window, view);
        }

        await playing;
        Assert.NotSame(before, view.Store.State.Document);
        Assert.DoesNotContain(Tree.AllNodes(view.Store.State.Graph), n => n.Name is "block" or "round");
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(), b => b.Name == "BannerYes" && b.IsEffectivelyVisible);
        window.Close();
    }

    /// <summary>A value typed in the inspector while the question waits is applied when the maker clicks Cancel; the
    /// question was still true, so it stayed as it was until answered.</summary>
    [AvaloniaFact]
    public async Task A_value_typed_while_a_question_waits_is_applied()
    {
        var (window, view, _) = await AskedOn(clean: true);
        var question = Banners(view);
        var box = Find<TextBox>(view, "Edit.length"); // block's length, in the inspector
        box.Focus();
        box.Text = "55";
        await Settle(window, view);
        Find<Button>(view, "BannerNo").Focus(); // the click on Cancel takes the focus first, committing the box
        await Settle(window, view);
        Assert.Equal(question, Banners(view)); // still true: round still rounds block
        Click(Find<Button>(view, "BannerNo"));
        await Settle(window, view);
        var length = Assert.IsType<Literal>(view.Store.State.Graph[Named(view, "block")].Arguments["length"]);
        Assert.Equal(55, Assert.IsType<Core.Values.NumberValue>(length.Value).Number, 9);
        Assert.NotNull(view.Store.State.Graph.Find(Named(view, "block")));
        window.Close();
    }

    /// <summary>Ctrl+X cuts while the question waits; the question, no longer needing to be asked (nothing uses block now),
    /// is withdrawn, and says so.</summary>
    [AvaloniaFact]
    public async Task Cut_while_a_question_waits_cuts_and_the_question_is_withdrawn()
    {
        var (window, view, _) = await AskedOn(clean: true);
        view.Store.Dispatch(s => Commands.Select(s, Named(view, "round")));
        view.GetVisualDescendants().OfType<GraphPanel>().Single().Focus();
        await Settle(window, view);
        await Press(window, view, Key.X, RawInputModifiers.Control, PhysicalKey.X);
        Assert.DoesNotContain(Tree.AllNodes(view.Store.State.Graph), n => n.Name == "round");
        Assert.Equal("round", view.CopiedNode?.Node.Name);
        Assert.StartsWith("Withdrawn: \"Delete block?", Banners(view), StringComparison.Ordinal);
        Assert.Contains("nothing uses it now", Banners(view), StringComparison.Ordinal);
        Assert.NotNull(view.Store.State.Graph.Find(Named(view, "block")));
        window.Close();
    }

    /// <summary>Undo while the question waits: the question is worked out again on the graph undone to, and withdrawn
    /// where its node is no longer there.</summary>
    [AvaloniaFact]
    public async Task Undo_while_a_question_waits_keeps_it_true()
    {
        var (window, view, _) = await AskedOn(clean: true);
        for (var undo = 0; undo < 3 && view.Store.State.History.Undo.Count > 0; undo++)
        {
            view.GetVisualDescendants().OfType<GraphPanel>().Single().Focus();
            await Press(window, view, Key.Z, RawInputModifiers.Control, PhysicalKey.Z);
            // What the banner shows is what a delete of block would ask now, or that the question was withdrawn.
            var block = Tree.AllNodes(view.Store.State.Graph).FirstOrDefault(n => n.Name == "block");
            var plan = block is null ? null : Deleting.Plan(view.Store.State.Graph, view.Store.Registry, block.Id);
            if (plan is { Asks: true })
            {
                Assert.Equal(Deleting.Question(view.Store.State.Graph, view.Store.Registry, plan), Banners(view));
            }
            else
            {
                Assert.StartsWith("Withdrawn: \"Delete block?", Banners(view), StringComparison.Ordinal);
                break;
            }
        }

        window.Close();
    }

    /// <summary>A Yes on words that have been taken down counts for nothing: it was on its way as the question was shown
    /// anew, and only a yes on words showing is made.</summary>
    [AvaloniaFact]
    public async Task A_yes_on_words_taken_down_counts_for_nothing()
    {
        var (window, view, _) = await AskedOn(clean: true);
        var stale = Find<Button>(view, "BannerYes");
        // An assistant's edit: a second node uses block, so the delete now says more.
        view.Store.Dispatch(s => Commands.AddNode(Commands.Select(s, Named(view, "round")), view.Store.Registry, "op.move"));
        view.Store.Dispatch(s => Commands.SetArgument(s, s.Selected!.Value, "shape", new NodeReference(Named(view, "block"))));
        await Settle(window, view);
        Assert.StartsWith("Delete block?", Banners(view), StringComparison.Ordinal);
        Assert.Contains("move", Banners(view), StringComparison.Ordinal);
        Click(stale);
        await Settle(window, view);
        Assert.NotNull(view.Store.State.Graph.Find(Named(view, "block")));
        Assert.StartsWith("Delete block?", Banners(view), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>Enter in the graph while the question waits begins naming the node, as it does with none waiting.</summary>
    [AvaloniaFact]
    public async Task Enter_while_a_question_waits_names_the_node()
    {
        var (window, view, _) = await AskedOn(clean: true);
        var graph = view.GetVisualDescendants().OfType<GraphPanel>().Single();
        graph.Focus();
        await Press(window, view, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
        Assert.True(graph.Naming);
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
