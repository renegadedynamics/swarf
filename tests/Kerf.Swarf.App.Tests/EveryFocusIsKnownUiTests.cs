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
/// is walked (<see cref="EveryView"/>).
/// </summary>
public sealed class EveryFocusIsKnownUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static Task Settle(Window window, MainView view) => FocusKeysUiTests.Settle(window, view);

    // The controls showing that can take the focus and are of no kind the rule names, by type and name and where.
    private static readonly HashSet<string> Unknown = new(StringComparer.Ordinal);

    private static void Walk(TopLevel window, string where)
    {
        foreach (var c in window.GetVisualDescendants().OfType<InputElement>().Where(c => c.Focusable && c.IsEffectivelyVisible && c.IsEffectivelyEnabled))
        {
            // In a banner, the banner's row comes first; the control's own kind is what it keeps there, so it must be known too.
            if (ReferenceEquals(Ui.KindOf(c), Ui.Unknown) || (Ui.InBanner(c) || Ui.InViewOnly(c)) && ReferenceEquals(Ui.OwnKindOf(c), Ui.Unknown))
            {
                Unknown.Add($"{c.GetType().Name}{(c is Control { Name: { Length: > 0 } name } ? $" {name}" : "")} ({where})");
            }
        }
    }

    [AvaloniaFact]
    public async Task Every_control_that_can_take_the_focus_is_of_a_kind_the_rule_names()
    {
        Unknown.Clear();
        await EveryView.Walk((window, view, where) =>
        {
            Walk(window, where);
            // A menu open is a window of its own (a popup): its items are walked too.
            if (view.OpenMenu is { } menu && TopLevel.GetTopLevel(menu) is { } root && !ReferenceEquals(root, window))
            {
                Walk(root, where);
            }
        });
        Assert.True(Unknown.Count == 0, "Controls that can take the focus, of no kind the keys' rule names (Ui.Kinds): add each kind there:\n  " + string.Join("\n  ", Unknown.Order(StringComparer.Ordinal)));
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

        // Focused all the same (by Tab), it keeps the arrows; undo still works, and the view's one-character keys act only
        // with the view or the graph focused (C15's keys step 1, *proposed*), so 5 switches nothing here.
        splitter.Focus();
        await Settle(window, view);
        var orthographic = view.Store.State.View.Orthographic;
        window.KeyPress(Key.D5, RawInputModifiers.None, PhysicalKey.Digit5, "5");
        await Settle(window, view);
        Assert.Equal(orthographic, view.Store.State.View.Orthographic);
        var selected = view.Store.State.Selected;
        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        await Settle(window, view);
        Assert.Equal(selected, view.Store.State.Selected);
        Assert.False(Ui.Keeps(splitter, Key.Z, KeyModifiers.Control));
        Assert.True(Ui.Keeps(splitter, Key.Left, KeyModifiers.None));
        window.Close();
    }
}
