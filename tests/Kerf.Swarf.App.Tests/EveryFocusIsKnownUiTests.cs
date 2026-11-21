using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Every control the app shows that can take the keyboard's focus is of a kind whose keys the rule names (Ui.Kinds), so
/// the rule's last resort for a kind it doesn't know (keeps every key but the window's chords) is never met: a pane's
/// divider fell to it, and after a resize every key did nothing (the review of the keys fix). Each view the app can show
/// is walked: the main view, every example and every node of each selected (the inspector for each kind of node and
/// editor), a node of every operation, a function edited, sketch mode with each tool, choosing, the palette, the chat,
/// the problems list, the welcome and about panels, and the banner with a question, an offer, a message and a fault.
/// </summary>
public sealed class EveryFocusIsKnownUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static Task Settle(Window window, MainView view) => FocusKeysUiTests.Settle(window, view);

    // The controls showing that can take the focus and are of no kind the rule names, by type and name and where.
    private static readonly HashSet<string> Unknown = new(StringComparer.Ordinal);

    private static void Walk(Window window, string where)
    {
        window.UpdateLayout();
        foreach (var c in window.GetVisualDescendants().OfType<InputElement>().Where(c => c.Focusable && c.IsEffectivelyVisible && c.IsEffectivelyEnabled))
        {
            // In a banner, the banner's row comes first; the control's own kind is what it keeps there, so it must be known too.
            if (ReferenceEquals(Ui.KindOf(c), Ui.Unknown) || (Ui.InBanner(c) || Ui.InViewOnly(c)) && ReferenceEquals(Ui.OwnKindOf(c), Ui.Unknown))
            {
                Unknown.Add($"{c.GetType().Name}{(c is Control { Name: { Length: > 0 } name } ? $" {name}" : "")} ({where})");
            }
        }
    }

    private static async Task Each(Window window, MainView view, string what)
    {
        Walk(window, what);
        foreach (var node in Tree.AllNodes(view.Store.State.Graph))
        {
            view.Store.Dispatch(s => Commands.Select(s, node.Id));
            await Settle(window, view);
            Walk(window, $"{what}, {node.Name ?? node.Operation} selected");
        }
    }

    [AvaloniaFact]
    public async Task Every_control_that_can_take_the_focus_is_of_a_kind_the_rule_names()
    {
        Unknown.Clear();
        var (window, view) = Open();
        await Settle(window, view);
        Walk(window, "the main view");
        view.ShowWelcome();
        await Settle(window, view);
        Walk(window, "the welcome");
        view.ShowAbout();
        await Settle(window, view);
        Walk(window, "about");

        foreach (var (name, graph) in new[]
                 {
                     ("the bracket", Examples.Bracket()), ("the sketched link", Examples.SketchedLink()), ("the constrained link", Examples.ConstrainedLink()),
                     ("the spacer", Examples.Spacer()), ("the hole plate", Examples.HolePlate()),
                 })
        {
            view.Store.Dispatch(_ => Commands.Opened(graph, "example.swarf"));
            view.Store.Dispatch(Commands.ExpandAll);
            await Settle(window, view);
            await Each(window, view, name);
            view.Model.Problems.IsVisible = true;
            await Settle(window, view);
            Walk(window, $"{name}, its problems");
            view.Model.Problems.IsVisible = false;
        }

        // A function edited: the graph's header.
        view.Store.Dispatch(s => Commands.EditFunction(s, "fn.hole"));
        await Settle(window, view);
        await Each(window, view, "the hole plate's function");
        view.Store.Dispatch(s => Commands.EditFunction(s, null));

        // A node of every operation, alone: the inspector for each kind of editor.
        foreach (var op in view.Store.Registry.All.Where(o => o.Category != Core.Operations.BuiltIn.ExpressionCategory && !Core.Sketching.SketchNodes.InSketchOnly(o.Id)))
        {
            view.Store.Dispatch(_ => Commands.New());
            view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, op.Id));
            await Settle(window, view);
            Walk(window, $"a new {op.DisplayName}");
        }

        // Sketch mode, with each tool.
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle);
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(sketch), "sketch.swarf"));
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(window, view);
        foreach (var (tool, label, _, _, _) in ModelView.SketchTools)
        {
            view.Store.Dispatch(s => SketchCommands.Tool(s, tool));
            await Settle(window, view);
            Walk(window, $"sketch mode, {label}");
        }

        view.Store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["bottom"]));
        await Settle(window, view);
        Walk(window, "sketch mode, a line selected");
        view.Store.Dispatch(s => Commands.Select(s, null));

        // A dimension typed over in the view: the box it goes into.
        var dimension = SketchView.Of(view.Store.State, sketch.Id)!.Constraints.First(c => c.Line.StartsWith("length", StringComparison.Ordinal)).Id;
        view.Store.Dispatch(s => SketchCommands.EditDimension(s, view.Store.Registry, dimension));
        await Settle(window, view);
        Walk(window, "sketch mode, a dimension typed over");
        view.Store.Dispatch(SketchCommands.EditCancel);
        view.Store.Dispatch(s => Commands.Select(s, null));

        // The picks and what they measure, and what an edit changed.
        view.Store.Dispatch(_ => Commands.Opened(Examples.Bracket(), "bracket.swarf"));
        await Settle(window, view);
        var solid = Tree.AllNodes(view.Store.State.Graph)[0].Id;
        view.Store.Dispatch(s => Commands.Select(s, solid));
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef> { new(solid.Value, Scene.ElementKind.Face, 0), new(solid.Value, Scene.ElementKind.Face, 1) }));
        await Settle(window, view);
        Walk(window, "two faces picked, measured");
        view.Store.Dispatch(s => Commands.DeleteNode(s, solid, view.Store.Registry));
        await Settle(window, view);
        Walk(window, "what a delete changed");
        view.ShowAssistants(1, () => { });
        await Settle(window, view);
        Walk(window, "an assistant connected");

        // Choosing, the palette, the chat.
        view.PaletteCommands().Single(i => i.Id == "part.box").Run();
        await Settle(window, view);
        view.PaletteCommands().Single(i => i.Id == "op.fillet").Run();
        await Settle(window, view);
        Walk(window, "choosing");
        view.ShowPalette("box");
        await Settle(window, view);
        Walk(window, "the palette");
        view.ToggleChat();
        await Settle(window, view);
        Walk(window, "the chat");

        // The banner: a question, an offer, a message, a fault.
        _ = view.AskAsync("A question, as a test asks?", "Yes");
        view.ShowOffer("An offer, as a test makes.", "Take it", () => { }, "Test");
        view.ShowMessage("A message, as a test says.");
        view.SayFault(new SwarfFault(new InvalidOperationException("a test's fault"), FaultDuring.Command, DateTimeOffset.UnixEpoch));
        await Settle(window, view);
        Walk(window, "the banner's question");
        foreach (var expander in view.GetVisualDescendants().OfType<Expander>())
        {
            expander.IsExpanded = true;
        }

        await Settle(window, view);
        Walk(window, "the banner, expanded");

        // Two bodies: the sidebar's list of them, each with its eye, and the view's Model switch, the rest of the model shown.
        Node Made(string op, params (string, Argument)[] arguments) => Node.Create(op, view.Store.Registry.Find(op)!.Version, arguments);
        var left = Made("part.box").WithName("left");
        var right = Made("part.box").WithName("right");
        var moved = Made("op.move", ("shape", new NodeReference(right.Id)), ("by", Core.Operations.Literals.Vector(40, 0, 0)));
        var pair = Made("op.join", ("target", new NodeReference(left.Id)), ("tool", new NodeReference(moved.Id))).WithName("pair");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(left, right, moved, pair), "pair.swarf") with { Selected = pair.Id });
        await Settle(window, view);
        Assert.True(view.Model.BodiesPanel.IsEffectivelyVisible, "The bodies list didn't show for two bodies.");
        Walk(window, "two bodies listed");
        view.Store.Dispatch(s => Commands.View(Commands.Select(s, left.Id), v => v with { ModelBehind = true }));
        await Settle(window, view);
        Walk(window, "the rest of the model behind a step");

        // Recovered work, offered at start.
        var folder = Path.Combine(Path.GetTempPath(), "swarf-walk-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var crashed = new FileRecoveryStore(folder))
            {
                crashed.Write(crashed.Claim("untitled"), new RecoveryCopy(Core.Files.GraphFile.Write(Examples.Bracket()), null, null, DateTimeOffset.UnixEpoch, null).ToJson());
            }

            using var store = new FileRecoveryStore(folder);
            view.UseRecovery(store, new ManualTimer());
            await Settle(window, view);
            Walk(window, "recovered work");
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        Assert.True(Unknown.Count == 0, "Controls that can take the focus, of no kind the keys' rule names (Ui.Kinds): add each kind there:\n  " + string.Join("\n  ", Unknown.Order(StringComparer.Ordinal)));
        window.Close();
    }

    /// <summary>The review's case: after a pane's divider was dragged, every key did nothing. Now a divider keeps only the
    /// arrows, and a drag gives the focus back to where it was.</summary>
    [AvaloniaFact]
    public async Task A_dragged_divider_gives_the_focus_back_and_keeps_only_the_arrows()
    {
        var (window, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Examples.Bracket(), "bracket.swarf"));
        await Settle(window, view);
        var graph = view.GetVisualDescendants().OfType<GraphPanel>().Single();
        graph.Focus();
        await Settle(window, view);
        var splitter = view.GetVisualDescendants().OfType<GridSplitter>().First(s => s.ResizeDirection == GridResizeDirection.Columns);
        var at = Pointing.On(window, splitter, new Point(splitter.Bounds.Width / 2, splitter.Bounds.Height / 2), "the divider");
        window.MouseDown(at, MouseButton.Left);
        window.MouseMove(at + new Point(30, 0));
        window.MouseUp(at + new Point(30, 0), MouseButton.Left);
        await Settle(window, view);
        Assert.Same(graph, TopLevel.GetTopLevel(window)!.FocusManager!.GetFocusedElement());

        // Focused all the same (by Tab), it keeps the arrows; the view's keys and undo still work.
        splitter.Focus();
        await Settle(window, view);
        var orthographic = view.Store.State.View.Orthographic;
        window.KeyPress(Key.D5, RawInputModifiers.None, PhysicalKey.Digit5, "5");
        await Settle(window, view);
        Assert.NotEqual(orthographic, view.Store.State.View.Orthographic);
        var selected = view.Store.State.Selected;
        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        await Settle(window, view);
        Assert.Equal(selected, view.Store.State.Selected);
        Assert.False(Ui.Keeps(splitter, Key.Z, KeyModifiers.Control));
        Assert.True(Ui.Keeps(splitter, Key.Left, KeyModifiers.None));
        window.Close();
    }
}
