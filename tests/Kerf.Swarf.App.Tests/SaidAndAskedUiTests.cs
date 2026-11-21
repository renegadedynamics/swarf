using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// In the app (D2 of docs/format-4.md; pull request F3b): adding a step is said, with what now uses it, each input
/// marked in its row and able to be put back from the message; deleting what others use is asked first, with "Don't
/// ask again"; Duplicate has a command and a key; and a Boolean's target and tool can be swapped in the inspector.
/// </summary>
public sealed class SaidAndAskedUiTests
{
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

    private static T? Maybe<T>(Avalonia.Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name && c.IsEffectivelyVisible);

    private static T Find<T>(Avalonia.Visual root, string name) where T : Control =>
        Maybe<T>(root, name) ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name} showing.");

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    // plate, fillet1 (of plate), then a cylinder and a Cut put between them: worked cases 2 and 3, in the window.
    private static async Task<(Window Window, MainView View)> HoleInAChain()
    {
        var (window, view) = Open();
        var registry = view.Store.Registry;
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.Rename(s, s.Selected!.Value, "plate"));
        view.Store.Dispatch(s => Commands.SetArgument(Commands.SetArgument(s, s.Selected!.Value, "length", Mm(40)), s.Selected!.Value, "width", Mm(30)));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.fillet"));
        view.Store.Dispatch(s => Commands.Rename(s, s.Selected!.Value, "fillet1"));
        view.Store.Dispatch(s => Commands.AddNode(Commands.Select(s, s.Graph.Nodes[0].Id), registry, "part.cylinder"));
        view.Store.Dispatch(s => Commands.SetArgument(Commands.SetArgument(s, s.Selected!.Value, "diameter", Mm(6)), s.Selected!.Value, "height", Mm(20)));
        view.Store.Dispatch(s => Commands.AddNode(Commands.Select(s, s.Graph.Nodes[1].Id), registry, "op.cut"));
        await Settle(view);
        return (window, view);
    }

    private static NodeId Id(MainView view, string name) => view.Store.State.Graph.Nodes.Single(n => n.Name == name).Id;

    [AvaloniaFact]
    public async Task Adding_a_step_is_said_with_what_now_uses_it_marked_in_its_row_and_able_to_be_put_back()
    {
        var (window, view) = await HoleInAChain();

        // Said, not asked: the graph has changed already, and the message says what now uses the Cut.
        Assert.Equal("1 input now uses cut1: fillet1.", Find<TextBlock>(view, "ToldText").Text);
        Assert.Equal(new NodeReference(Id(view, "cut1")), Sel.Of(view.Store.State.Graph[Id(view, "fillet1")]));
        Assert.Null(Maybe<TextBlock>(view, "BannerText")); // no question
        // The changed input is marked in its row (the fourth), and no other row is.
        Assert.NotNull(Maybe<Control>(view, "Changed4"));
        Assert.Null(Maybe<Control>(view, "Changed3"));

        // Put back from the message: the fillet rounds the plate again, in one undo step, and then nothing uses the Cut.
        Click(Find<Button>(view, "PutBack.fillet1"));
        await Settle(view);
        Assert.Equal(new NodeReference(Id(view, "plate")), Sel.Of(view.Store.State.Graph[Id(view, "fillet1")]));
        Assert.Equal("Nothing uses cut1 now: fillet1 works on plate, the step before it.", Find<TextBlock>(view, "ToldText").Text);
        Assert.Null(Maybe<Control>(view, "Changed4"));
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.Equal(new NodeReference(Id(view, "cut1")), Sel.Of(view.Store.State.Graph[Id(view, "fillet1")]));

        // Undone, the account of the add is back with the graph it made, the button with it.
        Assert.Equal("1 input now uses cut1: fillet1.", Find<TextBlock>(view, "ToldText").Text);

        // It stays through a selection and an edit that says nothing (another rule for the fillet's edges, still of the
        // cut); changed since, its button says so.
        view.Store.Dispatch(s => Commands.Select(s, Id(view, "plate")));
        view.Store.Dispatch(s => Commands.SetSteps(s, Id(view, "fillet1"), "edges", SelectorSteps.Parse(".ParallelTo(Axis.Z)")));
        await Settle(view);
        Assert.Equal("1 input now uses cut1: fillet1.", Find<TextBlock>(view, "ToldText").Text);
        Assert.False(Find<Button>(view, "PutBack.fillet1").IsEnabled);
        Assert.Equal("fillet1: changed since", Find<Button>(view, "PutBack.fillet1").Content);

        // Dismissed, it goes, and an edit that says nothing doesn't bring it back.
        Click(Find<Button>(view, "ToldDismiss"));
        view.Store.Dispatch(s => Commands.Rename(s, Id(view, "plate"), "base"));
        await Settle(view);
        Assert.Null(Maybe<TextBlock>(view, "ToldText"));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_delete_question_gone_stale_while_open_is_asked_again()
    {
        var (window, view) = await HoleInAChain();
        var cut = Id(view, "cut1");
        view.Store.Dispatch(s => Commands.Select(s, cut));
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        await Settle(view);
        Assert.Equal("Delete cut1? fillet1 will round plate instead.", Find<TextBlock>(view, "BannerText").Text);

        // While it is open, an assistant puts a Move under the cut, of it: deleting the cut now changes that too. An
        // assistant's call isn't held behind the maker's question (AppStore.Unheld, as StoreWorkspace makes it).
        view.Store.Unheld(() => view.Store.Dispatch(s => Commands.AddNode(Commands.Select(s, Id(view, "fillet1")), view.Store.Registry, "op.move")));
        view.Store.Unheld(() => view.Store.Dispatch(s => Commands.SetArgument(s, s.Selected!.Value, "shape", new NodeReference(cut))));
        view.Store.Unheld(() => view.Store.Dispatch(s => Commands.Rename(Commands.Select(s, cut), s.Selected!.Value, "moved")));
        await Settle(view);

        // The answer is to the question asked: what the delete would do is worked out again, and asked again.
        Click(Find<Button>(view, "BannerYes"));
        await Settle(view);
        Assert.NotNull(view.Store.State.Graph.Find(cut));
        Assert.Equal("Delete cut1? fillet1 will round plate instead; moved will move plate instead.", Find<TextBlock>(view, "BannerText").Text);
        Click(Find<Button>(view, "BannerYes"));
        await Settle(view);
        Assert.Null(view.Store.State.Graph.Find(cut));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Removing_a_switchs_case_is_asked_first()
    {
        var (window, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "flow.switch"));
        var id = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.AddCase(s, id, "a"));
        view.Store.Dispatch(s => Commands.AddInto(s, registry, "op.move", id, Flow.CasePrefix + "a"));
        view.Store.Dispatch(s => Commands.Select(s, id));
        await Settle(view);

        Click(Find<Button>(view, "RemoveCase.a"));
        await Settle(view);
        Assert.Matches("^Remove .+'s case a\\? ", Find<TextBlock>(view, "BannerText").Text);
        Assert.NotNull(view.Store.State.Graph[id].Block(Flow.CasePrefix + "a"));
        Click(Find<Button>(view, "BannerYes"));
        await Settle(view);
        Assert.Null(view.Store.State.Graph[id].Block(Flow.CasePrefix + "a"));
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_edit_that_would_leave_a_graph_that_cant_be_saved_is_refused_and_said()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)) { Strict = false }, new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        var before = view.Store.State;

        // Wrong on purpose: a reference to a node that isn't there, as no command makes.
        view.Store.Dispatch(s => Commands.SetArgument(s, s.Selected!.Value, "length", new NodeReference(NodeId.New())));
        await Settle(view);
        Assert.Same(before.Graph, view.Store.State.Graph);
        Assert.Same(before.History, view.Store.State.History);
        Assert.Contains("Swarf didn't make that change", Find<TextBlock>(view, "BannerText").Text, StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Deleting_what_others_use_is_asked_first_and_can_be_told_not_to_ask_again()
    {
        var (window, view) = await HoleInAChain();
        var cut = Id(view, "cut1");
        view.Store.Dispatch(s => Commands.Select(s, cut));
        await Settle(view);

        // Delete: asked, naming its user and what becomes of it. Nothing is deleted until answered.
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        await Settle(view);
        Assert.Equal("Delete cut1? fillet1 will round plate instead.", Find<TextBlock>(view, "BannerText").Text);
        Assert.NotNull(view.Store.State.Graph.Find(cut));
        Click(Find<Button>(view, "BannerNo"));
        await Settle(view);
        Assert.NotNull(view.Store.State.Graph.Find(cut));

        // Asked again, and agreed to: deleted, the fillet handed the plate; afterwards only what is news is said.
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        await Settle(view);
        Click(Find<Button>(view, "BannerYes"));
        await Settle(view);
        Assert.Null(view.Store.State.Graph.Find(cut));
        Assert.Equal(new NodeReference(Id(view, "plate")), Sel.Of(view.Store.State.Graph[Id(view, "fillet1")]));
        Assert.Equal("Nothing uses cylinder1.", Find<TextBlock>(view, "ToldText").Text);

        // A node nothing uses goes at once, with no question: the cylinder.
        view.Store.Dispatch(s => Commands.Select(s, Id(view, "cylinder1")));
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        await Settle(view);
        Assert.Null(Maybe<TextBlock>(view, "BannerText"));
        Assert.Equal(["plate", "fillet1"], view.Store.State.Graph.Nodes.Select(n => n.Name));

        // "Don't ask again": the next delete of a used node isn't asked, and so all of it is said afterwards.
        view.Store.Dispatch(s => Commands.Select(s, Id(view, "plate")));
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        await Settle(view);
        Assert.Equal("Delete plate? fillet1 will have nothing to round.", Find<TextBlock>(view, "BannerText").Text);
        Find<CheckBox>(view, "BannerDontAsk").IsChecked = true;
        Click(Find<Button>(view, "BannerYes"));
        await Settle(view);
        Assert.Equal(["fillet1"], view.Store.State.Graph.Nodes.Select(n => n.Name));

        view.Store.Dispatch(Commands.Undo);
        view.Store.Dispatch(s => Commands.Select(s, Id(view, "plate")));
        await Settle(view);
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        await Settle(view);
        Assert.Null(Maybe<TextBlock>(view, "BannerText"));
        Assert.Equal(["fillet1"], view.Store.State.Graph.Nodes.Select(n => n.Name));
        Assert.Equal("1 input is missing, as plate was deleted: fillet1.", Find<TextBlock>(view, "ToldText").Text);
        Assert.NotNull(Maybe<Control>(view, "Changed1"));

        // And "Ask again before surprises" turns the question back on.
        view.AskAgain();
        view.Store.Dispatch(Commands.Undo);
        view.Store.Dispatch(s => Commands.Select(s, Id(view, "plate")));
        await Settle(view);
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        await Settle(view);
        Assert.StartsWith("Delete plate?", Find<TextBlock>(view, "BannerText").Text, StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Duplicate_has_a_key_and_a_command_and_the_copy_is_below_the_original()
    {
        var (window, view) = await HoleInAChain();
        view.Store.Dispatch(s => Commands.Select(s, Id(view, "cut1")));
        await Settle(view);
        var command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
        window.KeyPress(Key.D, command, PhysicalKey.D, null);
        await Settle(view);
        Assert.Equal(["plate", "cylinder1", "cut1", "cut2", "fillet1"], view.Store.State.Graph.Nodes.Select(n => n.Name));
        Assert.Equal(Id(view, "cut2"), view.Store.State.Selected);
        // Nothing takes the copy: the fillet still rounds the original.
        Assert.Equal(new NodeReference(Id(view, "cut1")), Sel.Of(view.Store.State.Graph[Id(view, "fillet1")]));
        Assert.Equal("Nothing uses cut2.", Find<TextBlock>(view, "ToldText").Text);
        Assert.Null(Maybe<WrapPanel>(view, "ToldPutBack")); // nothing was taken over, so nothing to put back

        var item = view.PaletteCommands().Single(c => c.Title == "Duplicate the node");
        Assert.Equal("Ctrl+D", item.Shortcut); // shown as Cmd+D where the command key is Cmd, as every shortcut is
        item.Run();
        await Settle(view);
        Assert.Equal(6, view.Store.State.Graph.Nodes.Count);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_inspector_swaps_a_cuts_target_and_tool_and_says_what_a_missing_input_was()
    {
        var (window, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "value.number"));
        view.Store.Dispatch(s => Commands.Rename(s, s.Selected!.Value, "size"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.Rename(s, s.Selected!.Value, "plate"));
        view.Store.Dispatch(s => Commands.SetArgument(s, s.Selected!.Value, "length", new NodeReference(s.Graph.Nodes[0].Id)));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.cut"));
        await Settle(view);

        // A plate and then a Cut: the plate is taken as the tool, with no solid above it for a target. Swap puts it right.
        var cut = view.Store.State.Selected!.Value;
        Assert.Equal(new NodeReference(Id(view, "plate")), view.Store.State.Graph[cut].Arguments["tool"]);
        Assert.False(view.Store.State.Graph[cut].Arguments.ContainsKey("target"));
        Assert.Equal("Swap target and tool", Find<Button>(view, "Swap").Content);
        Click(Find<Button>(view, "Swap"));
        await Settle(view);
        Assert.Equal(new NodeReference(Id(view, "plate")), view.Store.State.Graph[cut].Arguments["target"]);
        Assert.False(view.Store.State.Graph[cut].Arguments.ContainsKey("tool"));

        // A Box has nothing to swap.
        view.Store.Dispatch(s => Commands.Select(s, Id(view, "plate")));
        await Settle(view);
        Assert.Null(Maybe<Button>(view, "Swap"));

        // Delete the number the plate's length uses: the inspector says what the input was, where it is given another.
        view.Store.Dispatch(s => Commands.DeleteNode(s, Id(view, "size"), registry));
        view.Store.Dispatch(s => Commands.Select(s, Id(view, "plate")));
        await Settle(view);
        Assert.Equal("Length is missing: size was deleted.", Find<TextBlock>(view, "Missing.length").Text);
        Assert.Equal("Length needs a length: size was deleted.", Assert.IsType<ErrorValue>(view.Store.State.ResultOf(Id(view, "plate"))).Message);
        window.Close();
    }
}
