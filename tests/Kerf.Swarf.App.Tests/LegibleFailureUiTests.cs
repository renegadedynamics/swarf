using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Failure made legible (the roadmap's phase 2): the places a failure concerns drawn on the model, named apart from
/// given; one list of problems, root first; going to a cause; check in the app; and the message as the inspector and a
/// node's row show it. Through the app's controls, on Avalonia's headless platform (no window opens).
/// </summary>
[Kerf.Swarf.Tests.RunsLong(25, "Screenshots in both themes and a failure drawn in each place: 1 min 20 s in all, up to 25 s a case (24 November 2026).")]
public sealed class LegibleFailureUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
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

    private static async Task<(Window Window, MainView View)> Failing(string name)
    {
        var (window, view) = Open();
        await DocScenes.Failure(view, name);
        await Settle(view);
        return (window, view);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static bool Has<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Any(c => c.Name == name && c.IsEffectivelyVisible);

    /// <summary>Runs the UI thread's work and lays the window out, so what was just shown is in the visual tree.</summary>
    private static void Layout(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static Node Named(MainView view, string name) => Tree.AllNodes(view.Store.State.Graph).Single(n => n.Name == name);

    [AvaloniaFact]
    public async Task Edges_Kerf_named_are_drawn_solid_labelled_as_the_message_numbers_them_on_the_shape_the_node_was_given()
    {
        var (_, view) = await Failing("failure-named");
        var block = Named(view, "block");
        var error = Assert.IsType<ErrorValue>(view.Store.State.ResultOf(Named(view, "round").Id));

        // The view shows the box the fillet was given, and its edges 9 and 11 marked, as the message says.
        Assert.Contains("showing node 1, the shape it was given", Find<TextBlock>(view, "ViewStatus").Text);
        var marks = view.Model.Session.ProblemMarks;
        Assert.Equal(2, marks.Count);
        Assert.All(marks, m => Assert.False(m.Given));
        Assert.Equal([new ElementRef(block.Id.Value, ElementKind.Edge, 9), new ElementRef(block.Id.Value, ElementKind.Edge, 11)], marks.Select(m => m.Element!.Value));
        Assert.Equal(["edge 9", "edge 11"], marks.Select(m => m.Label));
        Assert.Contains("edges 9 and 11", error.Message);
        var legend = Assert.Single(view.Model.Session.Legend);
        Assert.Equal("Edges 9 and 11: where Kerf says the fillet failed", legend.Text);
        Assert.False(legend.Given);

        // The inspector names them as Kerf's, in the same words.
        Assert.Equal("Where Kerf says it failed:", Find<TextBlock>(view, "Result.error.where").Text);
        Assert.StartsWith("edge 9, a 40 mm line", Find<TextBlock>(view, "Result.error.place.0").Text, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task Edges_only_given_are_drawn_dashed_and_said_to_be_only_given_never_as_the_ones_at_fault()
    {
        var (_, view) = await Failing("failure-given");
        var error = Assert.IsType<ErrorValue>(view.Store.State.ResultOf(Named(view, "corner").Id));
        var place = Assert.Single(error.Where);
        Assert.Equal(PlaceSource.Given, place.Source);

        var mark = Assert.Single(view.Model.Session.ProblemMarks);
        Assert.True(mark.Given);
        Assert.Equal(ElementKind.Edge, mark.Element!.Value.Kind);
        var legend = Assert.Single(view.Model.Session.Legend);
        Assert.True(legend.Given);
        Assert.Contains("given to the fillet; Kerf didn't say which failed", legend.Text);
        Assert.DoesNotContain("failed here", legend.Text);
        Assert.Equal("What it was given (Kerf didn't say which of these failed):", Find<TextBlock>(view, "Result.error.where").Text);

        // The given colour is quieter than the error's: never the same as a place Kerf named.
        var named = Theme.Tokens.ViewerColour(Theme.Tokens.Error, view.Model.ActualThemeVariant);
        Assert.NotEqual(named, mark.Colour);
    }

    [AvaloniaFact]
    public async Task A_failure_with_no_places_draws_none_and_says_so_in_words()
    {
        var (_, view) = await Failing("failure-shell");
        Assert.Empty(view.Model.Session.ProblemMarks);
        var legend = Assert.Single(view.Model.Session.Legend); // said, so an unmarked model isn't read as nothing wrong
        Assert.Equal("Kerf didn't say where this failed, so nothing is marked", legend.Text);
        Assert.False(legend.Swatch);
        Assert.StartsWith("The shell couldn't be made with walls 4 mm thick: the solid curves smoothly into an open face", Find<TextBlock>(view, "Result.error").Text, StringComparison.Ordinal);
        Assert.False(Has<Button>(view, "Result.error.frame")); // nothing to frame
        Assert.True(Has<Button>(view, "Result.error.copy"));
    }

    [AvaloniaFact]
    public async Task A_problem_fixed_is_gone_from_the_view_the_list_and_the_count_at_once()
    {
        var (_, view) = await Failing("failure-named");
        view.Model.Problems.IsVisible = true;
        Assert.Single(view.Model.Problems.Current.Items);
        Assert.Equal("1 error", Find<TextBlock>(view, "ProblemsCountText").Text);

        var round = Named(view, "round").Id;
        view.Store.Dispatch(s => Commands.SetArgument(s, round, "radius", new Literal(new NumberValue(2, Dimension.Length))));
        Dispatcher.UIThread.RunJobs();
        // Before it's worked out: nothing alarming, and nothing of the old failure left anywhere.
        Assert.Empty(view.Model.Session.ProblemMarks);
        Assert.Empty(view.Model.Problems.Current.Items);
        Assert.NotEqual("1 error", Find<TextBlock>(view, "ProblemsCountText").Text);

        await Settle(view);
        Assert.Empty(view.Model.Session.ProblemMarks);
        Assert.Equal("No problems", Find<TextBlock>(view, "ProblemsCountText").Text);
        Assert.Equal("No problems: every node worked, with no warnings.", Find<TextBlock>(view, "ProblemsNone").Text);
    }

    [AvaloniaFact]
    public async Task A_node_not_run_names_what_it_waits_on_and_goes_to_it()
    {
        var (_, view) = await Failing("failure-chain");
        var placed = Named(view, "placed");
        Assert.Equal(placed.Id, view.Store.State.Selected);

        // Its row and the inspector say what it waits on, by name; "Go to" selects that, and the view marks its edges.
        var row = Find<Border>(view, "Node5");
        Assert.Contains(row.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Not run: waits on round");
        Assert.Equal("Not run: waits on round.", Find<TextBlock>(view, "Result.error").Text);
        Assert.StartsWith("round failed, and nothing after a failure runs", Find<TextBlock>(view, "Result.waiting").Text, StringComparison.Ordinal);
        Assert.Contains("Node 5 didn't run, as an input failed", Find<TextBlock>(view, "ViewStatus").Text);
        Click(Find<Button>(view, "GoToCause"));
        await Settle(view);
        Assert.Equal(Named(view, "round").Id, view.Store.State.Selected);
        Assert.Equal(2, view.Model.Session.ProblemMarks.Count);
    }

    [AvaloniaFact]
    public async Task The_list_shows_one_failure_with_what_waits_on_it_folded_and_choosing_it_frames_its_places()
    {
        var (window, view) = await Failing("failure-chain");
        Click(Find<Button>(view, "ProblemsCount"));
        Assert.True(view.Model.Problems.IsVisible);
        Layout(window);
        Assert.Equal("1 error", Find<TextBlock>(view, "ProblemsSummary").Text);
        var waiting = Find<Button>(view, "ProblemWaiting.0");
        Assert.Contains(waiting.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "3 nodes wait on this");
        Assert.False(Has<Button>(view, "WaitingNode.0.0")); // folded

        Click(waiting);
        Layout(window);
        Assert.True(Has<Button>(view, "WaitingNode.0.2"));

        // Choosing it (F8, from the node waiting on it) selects the failure, and frames its edges.
        var before = view.Model.Session.Camera.Pose;
        window.KeyPress(Key.F8, RawInputModifiers.None, PhysicalKey.F8, null);
        await Settle(view);
        Assert.Equal(Named(view, "round").Id, view.Store.State.Selected);
        Assert.True(view.Model.Session.Animating); // moving to frame them; headless, nothing draws the frames, so finish it
        await Task.Delay(Viewer.ViewerSession.MoveTime * 1.5, TestContext.Current.CancellationToken);
        view.Model.Session.Render();
        Assert.NotEqual(before, view.Model.Session.Camera.Pose);
    }

    [AvaloniaFact]
    public async Task Two_independent_failures_are_two_entries_errors_before_the_warning_and_F8_steps_through_them()
    {
        var (window, view) = await Failing("failure-several");
        var items = view.Model.Problems.Current.Items;
        Assert.Equal([Named(view, "round").Id, Named(view, "hollow").Id, Named(view, "missed").Id], items.Select(p => p.Node));
        Assert.Equal([ProblemKind.Error, ProblemKind.Error, ProblemKind.Warning], items.Select(p => p.Kind));
        Assert.Equal("2 errors, 1 warning", Find<TextBlock>(view, "ProblemsCountText").Text);

        view.Store.Dispatch(s => Commands.Select(s, Named(view, "round").Id));
        window.KeyPress(Key.F8, RawInputModifiers.None, PhysicalKey.F8, null);
        Assert.Equal(Named(view, "hollow").Id, view.Store.State.Selected);
        window.KeyPress(Key.F8, RawInputModifiers.None, PhysicalKey.F8, null);
        Assert.Equal(Named(view, "missed").Id, view.Store.State.Selected);
        window.KeyPress(Key.F8, RawInputModifiers.Shift, PhysicalKey.F8, null);
        Assert.Equal(Named(view, "hollow").Id, view.Store.State.Selected);
    }

    [AvaloniaFact]
    public async Task Shift_F8_from_a_node_waiting_on_a_failure_goes_to_the_failure_as_F8_does()
    {
        var (window, view) = await Failing("failure-chain");
        Assert.Equal(Named(view, "placed").Id, view.Store.State.Selected);
        window.KeyPress(Key.F8, RawInputModifiers.Shift, PhysicalKey.F8, null);
        Assert.Equal(Named(view, "round").Id, view.Store.State.Selected);
    }

    [AvaloniaFact]
    public async Task F8_does_nothing_while_a_text_box_is_typed_in_and_Ctrl_quote_steps_too()
    {
        var (window, view) = await Failing("failure-several");
        var round = Named(view, "round").Id;
        view.Store.Dispatch(s => Commands.Select(s, round));
        Layout(window);
        // Typing in the palette's search box (a text box, as the inspector's are).
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, "k");
        Layout(window);
        Assert.True(Theme.Ui.Typing(window));
        window.KeyPress(Key.F8, RawInputModifiers.None, PhysicalKey.F8, null);
        window.KeyPress(Key.OemQuotes, RawInputModifiers.Control, PhysicalKey.Quote, null);
        Assert.Equal(round, view.Store.State.Selected); // the edit isn't pulled out from under the maker

        view.Graph.Focus();
        Layout(window);
        Assert.False(Theme.Ui.Typing(window));
        window.KeyPress(Key.OemQuotes, RawInputModifiers.Control, PhysicalKey.Quote, null);
        Assert.Equal(Named(view, "hollow").Id, view.Store.State.Selected);
        window.KeyPress(Key.OemQuotes, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Quote, null);
        Assert.Equal(round, view.Store.State.Selected);
    }

    [AvaloniaFact]
    public async Task The_list_is_used_by_keyboard_and_Escape_takes_the_focus_back()
    {
        var (window, view) = await Failing("failure-several");
        var hollow = Named(view, "hollow").Id;
        view.Store.Dispatch(s => Commands.Select(s, hollow));
        view.Model.Problems.IsVisible = false;
        view.Graph.Focus();
        Layout(window);
        var before = TopLevel.GetTopLevel(view)!.FocusManager!.GetFocusedElement();
        Assert.NotNull(before);

        // Opened by its palette command: the focus goes to the selected node's entry.
        view.PaletteCommands().Single(c => c.Title == "Problems, shown or hidden").Run();
        Layout(window);
        var focused = () => TopLevel.GetTopLevel(view)!.FocusManager!.GetFocusedElement() as Control;
        Assert.Equal("Problem.1", focused()?.Name);

        // Up and Down move between the entries; Enter chooses one, as a click does.
        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        Layout(window);
        Assert.Equal("Problem.0", focused()?.Name);
        Assert.Equal(hollow, view.Store.State.Selected); // moving isn't choosing
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Layout(window);
        Assert.Equal(Named(view, "round").Id, view.Store.State.Selected);
        Assert.Equal("Problem.0", focused()?.Name); // still there, the list built again round it
        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        Layout(window);
        Assert.Equal("Problem.2", focused()?.Name);
        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
        Layout(window);
        Assert.Equal(Named(view, "missed").Id, view.Store.State.Selected);

        // Escape: the focus goes back to where it was before the list was opened.
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Layout(window);
        Assert.False(view.Model.Problems.IsKeyboardFocusWithin);
        Assert.Same(before, TopLevel.GetTopLevel(view)!.FocusManager!.GetFocusedElement());
    }

    [AvaloniaFact]
    public async Task Right_unfolds_what_waits_on_a_failure_and_the_arrows_reach_it()
    {
        var (window, view) = await Failing("failure-chain");
        view.Model.Problems.IsVisible = false;
        view.Model.Problems.Toggle();
        Layout(window);
        var focused = () => TopLevel.GetTopLevel(view)!.FocusManager!.GetFocusedElement() as Control;
        Assert.Equal("Problem.0", focused()?.Name);
        Assert.False(Has<Button>(view, "WaitingNode.0.0"));
        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        Layout(window);
        Assert.True(Has<Button>(view, "WaitingNode.0.2"));
        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        Layout(window);
        Assert.Equal("WaitingNode.0.0", focused()?.Name);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Layout(window);
        Assert.Equal(Named(view, "lifted").Id, view.Store.State.Selected);
        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        Layout(window);
        Assert.False(Has<Button>(view, "WaitingNode.0.0"));
    }

    [AvaloniaFact]
    public async Task The_list_shows_Kerf_s_words_folded_and_what_to_try_says_the_most_that_fits_as_a_number()
    {
        var (window, view) = await Failing("failure-named");
        view.Model.Problems.IsVisible = true;
        Layout(window);
        // Kerf carries the most that fits as a number (Kerf 0.10.0), so what to try says it: the words needn't be read.
        Assert.Matches(@"^Try: Make the radius [0-9.]+ mm or less\.$", Find<TextBlock>(view, "ProblemMessage.0").FindAncestorOfType<StackPanel>()!
            .Children.OfType<TextBlock>().Select(t => t.Text).First(t => t?.StartsWith("Try:", StringComparison.Ordinal) == true));
        Assert.False(Has<SelectableTextBlock>(view, "ProblemDetail.0"));
        Click(Find<Button>(view, "ProblemKerf.0"));
        Layout(window);
        Assert.StartsWith("The fillet", Find<SelectableTextBlock>(view, "ProblemDetail.0").Text, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task Check_the_model_lists_the_problems_and_says_what_check_says_beside_them()
    {
        var (window, view) = await Failing("failure-several");
        var check = view.PaletteCommands().Single(c => c.Title == "Check the model");
        check.Run();
        await Settle(view);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Layout(window);
        Assert.True(view.Model.Problems.IsVisible);
        var said = Find<TextBlock>(view, "ProblemsChecked").Text!;
        Assert.StartsWith("Checked: 2 errors and 1 warning.", said, StringComparison.Ordinal);
        Assert.Contains("The graph's result (node 7) is", said);
        // The ' key's label is a US keyboard's until it's pressed, so it says so (C15's keys step 1).
        Assert.Contains(view.PaletteCommands(), c => c.Title == "Next problem" && c.Shortcut == "F8 or Ctrl+' (US label)");
        Assert.Contains(view.PaletteCommands(), c => c.Title == "Previous problem" && c.Shortcut == "Shift+F8 or Ctrl+Shift+' (US label)");
    }

    [AvaloniaFact]
    public async Task Hovering_a_place_in_the_inspector_shows_its_mark_and_the_view_shows_its_mention()
    {
        var (window, view) = await Failing("failure-named");
        var row = Find<Border>(view, "Place.1");
        row.BringIntoView();
        Layout(window);
        var centre = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;
        window.MouseMove(centre, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, view.Model.Session.HoveredMark);
        Assert.Contains("hovered", row.Classes);

        window.MouseMove(new Point(5, 5), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(view.Model.Session.HoveredMark);
        Assert.DoesNotContain("hovered", row.Classes);
    }

    [AvaloniaFact]
    public async Task A_mixture_of_named_and_given_places_links_each_mention_to_its_own_mark()
    {
        // An error whose places are a mixture, the given one first: the inspector lists Kerf's named one first, under its
        // heading, and each row must still light the mark of the same edge.
        var (window, view) = await Failing("failure-named");
        var round = Named(view, "round").Id;
        var error = Assert.IsType<ErrorValue>(view.Store.State.ResultOf(round));
        var (nine, eleven) = (error.Where[0], error.Where[1]);
        var mixed = error with { Where = [nine with { Source = PlaceSource.Given }, eleven] };
        view.Store.Dispatch(s => s with { Results = s.Results.ToDictionary(r => r.Key, r => r.Key == round ? mixed : r.Value) });
        await Settle(view);
        Layout(window);

        var marks = view.Model.Session.ProblemMarks;
        foreach (var (row, edge) in new[] { ("Place.0", 11), ("Place.1", 9) })
        {
            var border = Find<Border>(view, row);
            Assert.StartsWith($"edge {edge},", border.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name?.Contains("place") == true).Text,
                              StringComparison.Ordinal);
            border.BringIntoView();
            Layout(window);
            var centre = border.TranslatePoint(new Point(border.Bounds.Width / 2, border.Bounds.Height / 2), window)!.Value;
            window.MouseMove(centre, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            var hovered = marks[Assert.IsType<int>(view.Model.Session.HoveredMark)];
            Assert.Equal($"edge {edge}", hovered.Label);
            Assert.Equal(edge == 9, hovered.Given);
            window.MouseMove(new Point(5, 5), RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public async Task A_long_message_wraps_and_can_be_selected_and_the_tooltip_reads_in_order()
    {
        var (_, view) = await Failing("failure-named");
        var message = Find<TextBlock>(view, "Result.error");
        Assert.IsType<SelectableTextBlock>(message);
        Assert.Equal(Avalonia.Media.TextWrapping.Wrap, message.TextWrapping);
        Assert.IsType<SelectableTextBlock>(Find<TextBlock>(view, "Result.error.detail"));

        // Message, what to try, the places, Kerf's words, the code: in that order.
        var s = view.Store.State;
        var round = Named(view, "round").Id;
        var text = Views.ProblemText.Of(s, round, Assert.IsType<ErrorValue>(s.ResultOf(round)));
        var order = new[] { "A fillet of radius 16 mm", "Try: ", "Where Kerf says it failed: edge 9", "Kerf (numbering", "(modeling.fillet-failed)" }
            .Select(t => text.IndexOf(t, StringComparison.Ordinal)).ToList();
        Assert.All(order, i => Assert.True(i >= 0));
        Assert.Equal(order.Order(), order);
    }

    [AvaloniaTheory]
    [InlineData(1280, 800)]
    [InlineData(900, 700)]
    public async Task The_status_line_gives_its_sentence_room_and_hides_nothing(int width, int height)
    {
        var (window, view) = await Failing("failure-chain");
        window.Width = width;
        window.Height = height;
        Layout(window);
        var status = Find<TextBlock>(view, "ViewStatus");
        var bar = Find<Views.StatusBarPanel>(view, "ViewBar");
        // The sentence on a line of its own above the options when it doesn't fit beside them, and then on one line (or
        // two at most in a narrow window), never squeezed into three or four short ones.
        Assert.True(bar.Stacked);
        var line = status.FontSize * 1.6;
        Assert.True(status.Bounds.Height <= (width >= 1280 ? 1 : 2) * line, $"{status.Bounds.Height} for \"{status.Text}\"");
        Assert.True(status.Bounds.Width >= bar.Bounds.Width * 0.6, $"{status.Bounds.Width} of {bar.Bounds.Width}");
        // Every option is still there, inside the bar.
        foreach (var option in new[] { "Filter", "Section", "Orthographic", "HiddenEdges", "Grid", "Origin", "Bed" })
        {
            var control = Find<Control>(view, option);
            var at = control.TranslatePoint(default, bar)!.Value;
            Assert.True(control.IsEffectivelyVisible && at.X >= 0 && at.X + control.Bounds.Width <= bar.Bounds.Width + 0.5, option);
        }

        Assert.True(Find<Button>(view, "ProblemsCount").IsEffectivelyVisible);
        var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(folder);
        using var frame = window.CaptureRenderedFrame()!;
        frame.Save(Path.Combine(folder, $"status-{width}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    // ----- Screenshots, in both themes, for looking at (the view stays empty headless; tools/web/guide-screens.mjs
    // photographs the failure scenes with the view drawn).

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Screenshots(string theme)
    {
        Application.Current!.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
            Directory.CreateDirectory(folder);
            foreach (var name in DocScenes.Failures.Keys)
            {
                var (window, view) = Open();
                await DocScenes.Failure(view, name, open: name is "failure-chain" or "failure-several" or "failure-none");
                await Settle(view);
                Layout(window);
                // The result in the inspector in sight, as a maker scrolls to it.
                if (view.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name is "Result.error" or "Result.warning") is { } result &&
                    result.FindAncestorOfType<ScrollViewer>() is { Content: Visual content } scroll &&
                    result.TranslatePoint(default, content) is { } at)
                {
                    scroll.Offset = new Vector(0, Math.Max(0, at.Y - 40));
                    Layout(window);
                }

                if (name == "failure-chain")
                {
                    Click(Find<Button>(view, "ProblemWaiting.0"));
                    Layout(window);
                }

                using var frame = window.CaptureRenderedFrame()!;
                frame.Save(Path.Combine(folder, $"{name}-{theme}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                window.Close();
            }
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }
}
