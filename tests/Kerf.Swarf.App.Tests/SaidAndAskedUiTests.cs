using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Graphs;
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
        view.Store.Dispatch(s => Commands.SetArgument(Commands.SetArgument(s, s.Selected!.Value, "radius", Mm(3)), s.Selected!.Value, "height", Mm(20)));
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
        Assert.Equal(new NodeReference(Id(view, "cut1")), view.Store.State.Graph[Id(view, "fillet1")].Arguments["shape"]);
        Assert.Null(Maybe<TextBlock>(view, "BannerText")); // no question
        // The changed input is marked in its row (the fourth), and no other row is.
        Assert.NotNull(Maybe<Control>(view, "Changed4"));
        Assert.Null(Maybe<Control>(view, "Changed3"));

        // Put back from the message: the fillet rounds the plate again, in one undo step, and then nothing uses the Cut.
        Click(Find<Button>(view, "PutBack.fillet1"));
        await Settle(view);
        Assert.Equal(new NodeReference(Id(view, "plate")), view.Store.State.Graph[Id(view, "fillet1")].Arguments["shape"]);
        Assert.Equal("Nothing uses cut1.", Find<TextBlock>(view, "ToldText").Text);
        Assert.Null(Maybe<Control>(view, "Changed4"));
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.Equal(new NodeReference(Id(view, "cut1")), view.Store.State.Graph[Id(view, "fillet1")].Arguments["shape"]);

        // Until the next edit: any other edit says its own, or nothing.
        Assert.Null(Maybe<TextBlock>(view, "ToldText"));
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
        Assert.Equal(new NodeReference(Id(view, "plate")), view.Store.State.Graph[Id(view, "fillet1")].Arguments["shape"]);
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
        Assert.Equal(new NodeReference(Id(view, "cut1")), view.Store.State.Graph[Id(view, "fillet1")].Arguments["shape"]);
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
        Assert.Equal("Length is missing: size was deleted. It was size.", Find<TextBlock>(view, "Missing.length").Text);
        Assert.Equal("Length needs a length: size was deleted.", Assert.IsType<ErrorValue>(view.Store.State.ResultOf(Id(view, "plate"))).Message);
        window.Close();
    }
}
