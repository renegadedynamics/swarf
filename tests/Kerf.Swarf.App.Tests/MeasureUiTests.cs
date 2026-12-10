using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;
using Dimension = Kerf.Swarf.Core.Values.Dimension;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Measuring in the app (the roadmap's "Measure and context"): what's picked measured in the sidebar, each figure copied
/// with a click, a few words on the view's status line, the measurement drawn in the view, kept on screen with M and
/// measured again when the model changes, and saying so plainly when what it measured has gone. Measuring changes no
/// node, selector or pick, and nothing of it is saved.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(22, "Measurements made and pinned through the view: 1 min 15 s to 2 min 30 s in all, up to 22 s a case (24 November 2026).")]
public sealed class MeasureUiTests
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
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || !view.Model.Measures.Idle.IsCompleted);
    }

    /// <summary>
    /// Measuring work held until the test says, so the order things finish in is the test's, not the machine's: each piece
    /// is run (worked out) and completed (its result handed back) when the test chooses, with no waiting on the clock.
    /// </summary>
    private sealed class Held
    {
        private readonly List<(Action Work, TaskCompletionSource Done, CancellationToken Token)> _held = [];

        public int Count => _held.Count;

        public Task Schedule(Action work, CancellationToken token)
        {
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _held.Add((work, done, token));
            return done.Task;
        }

        /// <summary>Works a piece out, as Kerf would off the UI thread, without handing its result back yet. It runs
        /// whatever happens meanwhile, as work already under way does.</summary>
        public void Run(int i) => _held[i].Work();

        /// <summary>Hands a piece's result back.</summary>
        public void Complete(int i)
        {
            _held[i].Done.SetResult();
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>Works a piece out and hands it back at once.</summary>
        public void Release(int i)
        {
            Run(i);
            Complete(i);
        }

        /// <summary>Releases the piece being waited for, and each that follows it, until nothing is being measured. A
        /// piece cancelled before it ran ends cancelled, as Task.Run's would. Throws rather than waits if measuring isn't
        /// done and nothing is left to release.</summary>
        public void Drain(ViewMeasures measures)
        {
            while (!measures.Idle.IsCompleted)
            {
                var (_, done, token) = _held[^1];
                if (done.Task.IsCompleted)
                {
                    throw new Xunit.Sdk.XunitException("Measuring isn't done, yet nothing is left to measure.");
                }

                if (token.IsCancellationRequested)
                {
                    done.SetCanceled(token);
                    Dispatcher.UIThread.RunJobs();
                }
                else
                {
                    Release(_held.Count - 1);
                }
            }
        }
    }

    /// <summary>Whether anything on screen still says it's being measured: a pin, the current readout, the sidebar or
    /// the status line.</summary>
    private static void NothingSaysBeingMeasured(MainView view)
    {
        Assert.All(view.Model.Measures.Pinned, p =>
        {
            Assert.NotEqual(PinState.Working, p.State);
            Assert.DoesNotContain("being measured", p.Measured.Problem ?? "", StringComparison.OrdinalIgnoreCase);
        });
        Assert.False(view.Model.Measures.Current?.Pending ?? false);
        Assert.DoesNotContain("being measured", Find<TextBlock>(view, "ViewStatus").Text ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("being measured", Text(Find<MeasurePanel>(view, "Measure")), StringComparison.OrdinalIgnoreCase);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static string Text(Control c) => c switch
    {
        TextBlock t => t.Text ?? "",
        Button { Content: TextBlock t } => t.Text ?? "",
        _ => string.Join(" ", c.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)),
    };

    private static void Click(Button button) => button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    /// <summary>A scene's recipe built, its picks made and kept as the scene says (DocScenes.Measures).</summary>
    private static async Task<MainView> Scene(string name)
    {
        var (_, view) = Open();
        await DocScenes.Measure(view, name);
        await Settle(view);
        return view;
    }

    private static Node Node(MainView view, string name) => view.Store.State.Graph.Nodes.Single(n => n.Name == name);

    [AvaloniaFact]
    public async Task An_edge_picked_says_its_length_in_the_sidebar_and_on_the_status_line()
    {
        var view = await Scene("measure-edge");
        var title = Find<TextBlock>(view, "Measure.title").Text!;
        Assert.StartsWith("Edge ", title, StringComparison.Ordinal);
        Assert.Contains("of block (node 1)", title, StringComparison.Ordinal); // which node's result it measured
        Assert.Equal("40 mm", Text(Find<Button>(view, "Measure.0.0")));
        Assert.Contains(": 40 mm long", Find<TextBlock>(view, "ViewStatus").Text, StringComparison.Ordinal);
        Assert.Empty(view.Model.Session.Measures); // one edge: its highlight is enough
    }

    [AvaloniaFact]
    public async Task A_click_on_a_figure_copies_it_with_its_unit()
    {
        var view = await Scene("measure-holes");
        var figure = Find<Button>(view, "Measure.0.0");
        Assert.Equal("25 mm", Text(figure));
        Click(figure);
        await Settle(view);
        var clipboard = TopLevel.GetTopLevel(view)!.Clipboard!;
        Assert.Equal("25 mm", await clipboard.TryGetTextAsync());
        Assert.Equal("Copied 25 mm", Find<TextBlock>(view, "Measure.copied").Text);
    }

    [AvaloniaFact]
    public async Task Two_holes_are_drawn_centre_to_centre_in_the_view_where_the_shape_is()
    {
        var view = await Scene("measure-holes");
        Assert.Contains("25 mm centre to centre", Find<TextBlock>(view, "ViewStatus").Text, StringComparison.Ordinal);
        var mark = Assert.Single(view.Model.Session.Measures);
        Assert.Equal("25 mm", mark.Label);
        Assert.Equal(25, System.Numerics.Vector3.Distance(mark.Lines[0].From, mark.Lines[0].To), 4);
        // Not part of the scene: the model alone is in it (beside the pattern's direction, drawn ghosted within the model's
        // box while the pattern is selected), and its bounds are the model's.
        Assert.Single(view.Model.Session.Scene.Items, i => !i.Id.EndsWith("/guide", StringComparison.Ordinal));
        Assert.Equal(60, view.Model.Session.Scene.Bounds.Max.X - view.Model.Session.Scene.Bounds.Min.X, 3);
    }

    [AvaloniaFact]
    public async Task Measuring_changes_no_node_selector_or_pick()
    {
        var view = await Scene("measure-holes");
        var before = view.Store.State;
        var file = Core.Files.GraphFile.Write(before.Graph);
        Assert.Null(view.Model.PinMeasurement());
        await Settle(view);
        var after = view.Store.State;
        Assert.Same(before.Graph, after.Graph);
        Assert.Same(before.Picked, after.Picked);
        Assert.Equal(before.Selected, after.Selected);
        Assert.Same(before.History, after.History); // nothing to undo: it isn't an edit
        Assert.Equal(before.View, after.View);
        // Nothing of it in the file.
        Assert.Equal(file, Core.Files.GraphFile.Write(after.Graph));
        Assert.DoesNotContain("measure", file, StringComparison.OrdinalIgnoreCase);
    }

    [AvaloniaFact]
    public async Task Three_kept_measurements_stay_while_other_things_are_picked()
    {
        var view = await Scene("measure-pinned");
        var pins = view.Model.Measures.Pinned;
        Assert.Equal([1, 2, 3], pins.Select(p => p.Number));
        Assert.Equal(["25 mm centre to centre", "17.5 mm from the axis", "10 mm apart, parallel"], pins.Select(p => p.Measured.Headline));
        // Drawn, numbered as the sidebar lists them; the fourth pick is one face, which draws nothing of its own.
        Assert.Equal(["1: 25 mm", "2: 17.5 mm", "3: 10 mm"], view.Model.Session.Measures.Select(m => m.Label));
        Assert.Equal("17.5 mm", Text(Find<Button>(view, "Measure.pin.2.0")));
        Assert.Contains("3 measurements pinned", Find<TextBlock>(view, "ViewStatus").Text, StringComparison.Ordinal);

        // Keeping the same one twice, or more than five, is said rather than done quietly.
        view.Store.Dispatch(s => Commands.Pick(s, pins[0].Picks.ToHashSet()));
        await Settle(view);
        Assert.Equal("That measurement is pinned already.", view.Model.PinMeasurement());

        // Each removed by its ×, all by one command.
        Click(Find<Button>(view, "Measure.unpin.2"));
        await Settle(view);
        Assert.Equal([1, 3], view.Model.Measures.Pinned.Select(p => p.Number));
        view.Model.Measures.Clear();
        await Settle(view);
        Assert.Empty(view.Model.Measures.Pinned);
        Assert.DoesNotContain(view.Model.Session.Measures, m => m.Label.Contains(":", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task No_more_than_five_are_kept()
    {
        var view = await Scene("measure-pinned");
        var shape = (Part)view.Model.Measures.Pinned[0].Shape;
        var node = view.Model.Measures.Pinned[0].Node;
        for (var face = 0; view.Model.Measures.Pinned.Count < ViewMeasures.MostPinned; face++)
        {
            view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef> { new(node.Value, ElementKind.Face, face), new(node.Value, ElementKind.Face, face + 1) }));
            await Settle(view);
            view.Model.PinMeasurement();
        }

        Assert.True(shape.Faces().Count > 6);
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef> { new(node.Value, ElementKind.Face, 0) }));
        await Settle(view);
        Assert.StartsWith("5 measurements are pinned already", view.Model.PinMeasurement(), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task A_kept_measurement_is_measured_again_when_the_model_changes_and_says_what_it_was()
    {
        var view = await Scene("measure-pinned");
        var plate = Node(view, "plate");
        // The plate made thicker: 10 mm to 14 mm. Its faces are made afresh, so they're found again by their numbers (the
        // plate keeps its count of faces, and each its kind).
        view.Store.Dispatch(s => Commands.SetArgument(s, plate.Id, "height", new Literal(new NumberValue(14, Dimension.Length))));
        await Settle(view);
        var pins = view.Model.Measures.Pinned;
        Assert.All(pins, p => Assert.Equal(PinState.Current, p.State));
        Assert.Equal("25 mm centre to centre", pins[0].Measured.Headline);
        Assert.Null(pins[0].Was); // the same as before: nothing to say
        Assert.Equal("14 mm apart, parallel", pins[2].Measured.Headline);
        Assert.Equal("10 mm apart, parallel", pins[2].Was);
        Assert.Contains("was 10 mm apart, parallel", Text(Find<Control>(view, "Measure.pinned.3")), StringComparison.Ordinal);
        Assert.Contains($"3: 14 mm {ModelView.FollowedMark}", view.Model.Session.Measures.Select(m => m.Label)); // followed by its number: a warning
    }

    [AvaloniaFact]
    public async Task A_kept_measurement_says_so_plainly_when_what_it_measured_is_gone_and_shows_no_number()
    {
        var view = await Scene("measure-pinned");
        var drilled = Node(view, "drilled");
        // One hole: the right one is gone, so the holes' measurement can't be made. The pattern made the drilled plate
        // afresh, so no face of it is the very same face as before, and as it has fewer faces now none can be followed by
        // its number either: every pin says to pick again, rather than measuring whichever faces now have those numbers.
        // (The side the left hole was measured from is the very same face, but its hole isn't.)
        view.Store.Dispatch(s => Commands.SetArgument(s, drilled.Id, "count", new Literal(new NumberValue(1, Dimension.None))));
        await Settle(view);
        var pins = view.Model.Measures.Pinned;
        Assert.All(pins, p => Assert.Equal(PinState.Gone, p.State));
        Assert.All(pins, p => Assert.False(p.Followed));
        Assert.Equal(["25 mm centre to centre", "17.5 mm from the axis", "10 mm apart, parallel"], pins.Select(p => p.Was)); // what each read
        foreach (var gone in pins.Where(p => p.State == PinState.Gone))
        {
            Assert.Empty(gone.Measured.Readings);
            Assert.Contains("pick it again", gone.Measured.Problem, StringComparison.Ordinal);
            Assert.DoesNotContain(view.Model.Session.Measures, m => m.Label.StartsWith($"{gone.Number}:", StringComparison.Ordinal)); // not drawn
            Assert.Contains("pick it again", Text(Find<Control>(view, $"Measure.pinned.{gone.Number}")), StringComparison.Ordinal);
        }

        // A deleted node: said by name.
        view.Store.Dispatch(s => Commands.DeleteNode(s, drilled.Id));
        await Settle(view);
        Assert.All(view.Model.Measures.Pinned, p => Assert.Equal(PinState.Gone, p.State));
        Assert.All(view.Model.Measures.Pinned, p => Assert.Contains("was deleted", p.Measured.Problem, StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task A_failed_node_s_kept_measurement_says_it_failed_and_comes_back_when_it_works()
    {
        var view = await Scene("measure-pinned");
        var plate = Node(view, "plate");
        view.Store.Dispatch(s => Commands.SetArgument(s, plate.Id, "height", new Literal(new NumberValue(-1, Dimension.Length))));
        await Settle(view);
        Assert.All(view.Model.Measures.Pinned, p =>
        {
            Assert.Equal(PinState.Gone, p.State);
            Assert.Empty(p.Measured.Readings);
        });

        view.Store.Dispatch(s => Commands.SetArgument(s, plate.Id, "height", new Literal(new NumberValue(10, Dimension.Length))));
        await Settle(view);
        Assert.All(view.Model.Measures.Pinned, p => Assert.Equal(PinState.Current, p.State));
        Assert.Equal("10 mm apart, parallel", view.Model.Measures.Pinned[2].Measured.Headline);
    }

    [AvaloniaFact]
    public async Task Nothing_picked_the_selected_node_s_overall_size_volume_and_area()
    {
        var view = await Scene("measure-overall");
        var m = Assert.IsType<Measurement>(view.Model.Measures.Current);
        Assert.StartsWith("Size of ", m.Title, StringComparison.Ordinal);
        Assert.Equal(["Size", "Volume", "Area", "From"], m.Readings.Select(r => r.Label));
        var bounds = Shown.For(view.Store.State)!.Shape.Shape.Bounds().Value;
        Assert.Equal(Measuring.Length(Settings.Default, bounds.Size.X), m.Readings[0].Figures[0].Text);
        Assert.Contains(m.Headline, Find<TextBlock>(view, "ViewStatus").Text, StringComparison.Ordinal);
        Assert.True(Find<MeasurePanel>(view, "Measure").IsVisible);
        Assert.Empty(view.Model.Session.Measures);
    }

    [AvaloniaFact]
    public async Task An_inch_document_measures_in_inches()
    {
        var view = await Scene("measure-holes");
        var picked = view.Store.State.Picked;
        view.Store.Dispatch(s => Commands.SetLengthUnit(s, NumberUnit.Inch));
        await Settle(view);
        Assert.Contains("2.362205 × 1.181102 × 0.393701 in", Find<TextBlock>(view, "ViewStatus").Text, StringComparison.Ordinal); // an edit lets go of the picks
        view.Store.Dispatch(s => Commands.Pick(s, picked));
        await Settle(view);
        var m = view.Model.Measures.Current!;
        Assert.Equal("0.984252 in", m.Readings[0].Figures[0].Text); // 25 / 25.4
        Assert.Equal("0.984252 in", Text(Find<Button>(view, "Measure.0.0")));
    }

    [AvaloniaFact]
    public async Task While_the_model_is_worked_out_no_number_is_shown()
    {
        // The evaluator's work held behind a gate the test opens, so the model stays being worked out for as long as the
        // test looks at it.
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        gate.SetResult();
        Core.Evaluation.Scheduler held = async (work, token) =>
        {
            await gate.Task.WaitAsync(token).ConfigureAwait(false);
            return await Task.Run(work, token).ConfigureAwait(false);
        };
        var view = new MainView(new AppStore(OnUi.Post(), evaluator: new Core.Evaluation.Evaluator(scheduler: held)), new FakeFiles());
        new Window { Width = 1440, Height = 900, Content = view }.Show();
        await DocScenes.Measure(view, "measure-pinned");
        await Settle(view);
        var drilled = Node(view, "drilled");
        Assert.All(view.Model.Measures.Pinned, p => Assert.Equal(PinState.Current, p.State));

        gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        view.Store.Dispatch(s => Commands.SetArgument(s, Node(view, "plate").Id, "height", new Literal(new NumberValue(14, Dimension.Length))));
        await view.Model.Measures.Idle;
        Dispatcher.UIThread.RunJobs();

        Assert.True(view.Store.State.Evaluating);
        Assert.Null(view.Store.State.ResultOf(drilled.Id)); // held: being worked out, and stays so while the gate is shut
        Assert.All(view.Model.Measures.Pinned, p =>
        {
            Assert.Equal(PinState.Working, p.State);
            Assert.Empty(p.Measured.Readings);
            Assert.Contains("being worked out", p.Measured.Problem, StringComparison.Ordinal);
        });
        Assert.Empty(view.Model.Session.Measures); // nothing drawn
        foreach (var pin in view.Model.Measures.Pinned)
        {
            Assert.Contains("being worked out", Text(Find<Control>(view, $"Measure.pinned.{pin.Number}")), StringComparison.Ordinal);
        }

        // With nothing picked, no size is given for the node being worked out: the shape shown in its place, if any, is
        // named, and the note says why it's shown.
        if (view.Model.Measures.Current is { Readings.Count: > 0 } current)
        {
            Assert.DoesNotContain("drilled", current.Title, StringComparison.Ordinal);
            Assert.Contains("being worked out", current.Note?.ToString(), StringComparison.Ordinal);
        }

        gate.SetResult();
        await Settle(view);
        Assert.All(view.Model.Measures.Pinned, p => Assert.Equal(PinState.Current, p.State));
        Assert.Equal("14 mm apart, parallel", view.Model.Measures.Pinned[2].Measured.Headline);
    }

    [AvaloniaFact]
    public async Task A_result_that_comes_back_after_the_picks_or_the_node_have_moved_on_is_dropped_and_quick_picking_doesnt_queue()
    {
        var view = await Scene("measure-holes");
        var holes = view.Store.State.Picked;
        var node = holes.First().Item;
        var held = new Held();
        view.Model.Measures.Scheduler = held.Schedule;
        HashSet<ElementRef> Face(int i) => [new(node, ElementKind.Face, i)];

        // A face picked: measured off the UI thread, and until then said to be, with no number and nothing drawn.
        view.Store.Dispatch(s => Commands.Pick(s, Face(0)));
        Assert.Equal(1, held.Count);
        var pending = view.Model.Measures.Current!;
        Assert.True(pending.Pending);
        Assert.Empty(pending.Readings);
        Assert.Empty(view.Model.Session.Measures);
        Assert.Contains("Being measured", Find<TextBlock>(view, "ViewStatus").Text, StringComparison.Ordinal);
        Assert.Contains("Being measured", Text(Find<TextBlock>(view, "Measure.problem")), StringComparison.Ordinal);
        Assert.StartsWith("It's still being measured", view.Model.PinMeasurement(), StringComparison.Ordinal);

        // Worked out, but before it's handed back the picks move on, twice: nothing more is started while it runs.
        held.Run(0);
        view.Store.Dispatch(s => Commands.Pick(s, Face(1)));
        view.Store.Dispatch(s => Commands.Pick(s, holes));
        Assert.Equal(1, held.Count);

        // Its result, for picks no longer picked, is dropped, never shown; the newest picks are measured next, and the ones
        // in between never.
        held.Complete(0);
        Assert.True(view.Model.Measures.Current!.Pending);
        Assert.Empty(view.Model.Session.Measures);
        Assert.Equal(2, held.Count);
        held.Release(1);
        Assert.Equal("25 mm centre to centre", view.Model.Measures.Current!.Headline);
        Assert.Single(view.Model.Session.Measures);

        // The selected node moving on: the same, by the node.
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef>()));
        Assert.Equal(3, held.Count);
        held.Run(2);
        var plate = Node(view, "plate");
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        held.Complete(2);
        Assert.True(view.Model.Measures.Current!.Pending);
        Assert.Equal(4, held.Count);
        held.Release(3);
        Assert.StartsWith("Size of plate", view.Model.Measures.Current!.Title, StringComparison.Ordinal);
        Assert.Equal(4, held.Count);
    }

    [AvaloniaFact]
    public async Task A_pin_s_result_that_comes_back_after_the_unit_has_changed_is_dropped()
    {
        var view = await Scene("measure-holes");
        Assert.Null(view.Model.PinMeasurement());
        var held = new Held();
        view.Model.Measures.Scheduler = held.Schedule;

        // Inches: the pin is measured again (the document's settings and the results both change).
        view.Store.Dispatch(s => Commands.SetLengthUnit(s, NumberUnit.Inch));
        Assert.Equal(1, held.Count);
        held.Run(0); // worked out against the graph before its results came

        await view.Store.Idle;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, held.Count); // the newer state waits for the one running, rather than piling up beside it
        held.Complete(0);
        var pin = Assert.Single(view.Model.Measures.Pinned);
        Assert.Equal(PinState.Working, pin.State);
        Assert.Contains("Being measured again", pin.Measured.Problem, StringComparison.Ordinal); // the old result dropped
        Assert.Empty(view.Model.Session.Measures);

        while (!view.Model.Measures.Idle.IsCompleted)
        {
            held.Release(held.Count - 1);
        }

        pin = Assert.Single(view.Model.Measures.Pinned);
        Assert.Equal("0.984252 in centre to centre", pin.Measured.Headline);
        Assert.Null(pin.Was);
    }

    [AvaloniaFact]
    public async Task A_pin_being_measured_again_is_measured_even_if_the_model_goes_back_to_what_it_was_before_the_result_comes()
    {
        // The evaluator's cache gives back the very same results on undo, so after the plate is made thicker and the edit
        // undone, each pin's node has the result it was last measured against. A pin said to be being measured again
        // must be measured all the same: its earlier work was overtaken, and its result dropped.
        var view = await Scene("measure-pinned");
        var held = new Held();
        view.Model.Measures.Scheduler = held.Schedule;
        view.Store.Dispatch(s => Commands.SetArgument(s, Node(view, "plate").Id, "height", new Literal(new NumberValue(14, Dimension.Length))));
        await view.Store.Idle;
        Dispatcher.UIThread.RunJobs();
        view.Store.Dispatch(Commands.Undo);
        await view.Store.Idle;
        Dispatcher.UIThread.RunJobs();

        held.Drain(view.Model.Measures);
        var pins = view.Model.Measures.Pinned;
        Assert.All(pins, p => Assert.Equal(PinState.Current, p.State));
        Assert.Equal(["25 mm centre to centre", "17.5 mm from the axis", "10 mm apart, parallel"], pins.Select(p => p.Measured.Headline));
        NothingSaysBeingMeasured(view);
    }

    [AvaloniaFact]
    public async Task Once_measuring_is_done_nothing_is_left_saying_it_is_being_measured_however_results_were_dropped()
    {
        var view = await Scene("measure-pinned");
        var held = new Held();
        view.Model.Measures.Scheduler = held.Schedule;
        var plate = Node(view, "plate").Id;
        var picked = view.Store.State.Picked;
        async Task Evaluated()
        {
            await view.Store.Idle;
            Dispatcher.UIThread.RunJobs();
        }

        // Edits, undo and redo, quick and slow, picks changed, and work worked out but handed back only after the state
        // has moved on: every kind of result that's dropped.
        view.Store.Dispatch(s => Commands.SetArgument(s, plate, "height", new Literal(new NumberValue(14, Dimension.Length))));
        Assert.Equal(1, held.Count);
        held.Run(0); // worked out against the graph before its results came, and handed back after they did
        await Evaluated();
        held.Complete(0);
        view.Store.Dispatch(Commands.Undo);
        view.Store.Dispatch(Commands.Redo);
        await Evaluated();
        view.Store.Dispatch(Commands.Undo);
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef>()));
        await Evaluated();
        view.Store.Dispatch(s => Commands.Pick(s, picked));
        view.Store.Dispatch(s => Commands.SetLengthUnit(s, NumberUnit.Inch));
        view.Store.Dispatch(s => Commands.SetLengthUnit(s, NumberUnit.Millimetre));
        await Evaluated();

        held.Drain(view.Model.Measures);
        NothingSaysBeingMeasured(view);
        Assert.Equal(["25 mm centre to centre", "17.5 mm from the axis", "10 mm apart, parallel"], view.Model.Measures.Pinned.Select(p => p.Measured.Headline));
    }

    [AvaloniaFact]
    public async Task A_result_whose_showing_fails_says_measuring_failed_and_the_next_change_is_measured()
    {
        var view = await Scene("measure-holes");
        var holes = view.Store.State.Picked;
        var node = holes.First().Item;
        var held = new Held();
        view.Model.Measures.Scheduler = held.Schedule;

        // Something showing the result throws, once: said where the number would be and in the message bar, never left
        // saying it's being measured, and measuring carries on.
        var armed = false;
        view.Model.Measures.Changed += () =>
        {
            if (armed)
            {
                armed = false;
                throw new InvalidOperationException("Showing it went wrong.");
            }
        };
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef> { new(node, ElementKind.Face, 0) }));
        armed = true;
        held.Release(0);
        var failed = view.Model.Measures.Current!;
        Assert.False(failed.Pending);
        Assert.Empty(failed.Readings);
        Assert.Contains("Measuring failed: Showing it went wrong.", failed.Problem, StringComparison.Ordinal);
        Assert.Null(view.Model.Measures.CurrentOf);
        Assert.Contains("Measuring failed", Text(Find<TextBlock>(view, "Measure.problem")), StringComparison.Ordinal);
        Assert.Contains("Measuring failed", Find<TextBlock>(view, "BannerText").Text, StringComparison.Ordinal);
        NothingSaysBeingMeasured(view);

        view.Store.Dispatch(s => Commands.Pick(s, holes));
        Assert.Equal(2, held.Count);
        held.Release(1);
        Assert.Equal("25 mm centre to centre", view.Model.Measures.Current!.Headline);
    }

    [AvaloniaFact]
    public async Task With_nothing_picked_the_size_stays_shown_until_something_that_can_change_it_changes()
    {
        var view = await Scene("measure-holes");
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef>()));
        await Settle(view);
        var size = view.Model.Measures.Current!;
        Assert.Equal("60 × 30 × 10 mm", size.Headline);
        var held = new Held();
        view.Model.Measures.Scheduler = held.Schedule;

        // The results published again, the very same ones (as each evaluation publishes): nothing to measure again, so
        // the number stays rather than flickering to "being measured".
        view.Store.Dispatch(s => s with { Results = new Dictionary<NodeId, Value>(s.Results) });
        Assert.Equal(0, held.Count);
        Assert.Same(size, view.Model.Measures.Current);
        Assert.NotNull(view.Model.Measures.CurrentOf);

        // The unit changed: the answer can change, so it's measured again, and no number meanwhile.
        view.Store.Dispatch(s => Commands.SetLengthUnit(s, NumberUnit.Inch));
        await view.Store.Idle;
        Dispatcher.UIThread.RunJobs();
        Assert.True(view.Model.Measures.Current!.Pending);
        held.Drain(view.Model.Measures);
        Assert.Equal("2.362205 × 1.181102 × 0.393701 in", view.Model.Measures.Current!.Headline);
    }

    [AvaloniaFact]
    public async Task Changing_the_unit_alone_never_says_a_pin_changed()
    {
        var view = await Scene("measure-pinned");
        view.Store.Dispatch(s => Commands.SetLengthUnit(s, NumberUnit.Inch));
        await Settle(view);
        var pins = view.Model.Measures.Pinned;
        Assert.All(pins, p => Assert.Equal(PinState.Current, p.State));
        Assert.Equal(["0.984252 in centre to centre", "0.688976 in from the axis", "0.393701 in apart, parallel"], pins.Select(p => p.Measured.Headline));
        Assert.All(pins, p => Assert.Null(p.Was));
        foreach (var pin in pins)
        {
            Assert.DoesNotContain("was ", Text(Find<Control>(view, $"Measure.pinned.{pin.Number}")), StringComparison.Ordinal);
        }

        // And back.
        view.Store.Dispatch(s => Commands.SetLengthUnit(s, NumberUnit.Millimetre));
        await Settle(view);
        Assert.Equal(["25 mm centre to centre", "17.5 mm from the axis", "10 mm apart, parallel"], view.Model.Measures.Pinned.Select(p => p.Measured.Headline));
        Assert.All(view.Model.Measures.Pinned, p => Assert.Null(p.Was));
    }

    [AvaloniaFact]
    public async Task With_nothing_picked_I_and_the_panel_pin_the_node_s_size_which_follows_the_node()
    {
        var (window, view) = Open();
        await DocScenes.Measure(view, "measure-holes");
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef>()));
        await Settle(view);
        Assert.Equal("60 × 30 × 10 mm", view.Model.Measures.Current!.Headline);

        // The panel offers it, as M does.
        Click(Find<Button>(view, "Measure.pin"));
        await Settle(view);
        var pin = Assert.Single(view.Model.Measures.Pinned);
        Assert.True(pin.IsOverall);
        Assert.Equal("60 × 30 × 10 mm", pin.Measured.Headline);
        view.Model.Measures.Clear();
        window.KeyPress(Key.I, RawInputModifiers.None, PhysicalKey.I, "i");
        await Settle(view);
        pin = Assert.Single(view.Model.Measures.Pinned);
        Assert.Equal("60 × 30 × 10 mm", pin.Measured.Headline);

        // The plate made thicker: the pin is on the node, so it's measured again on its new shape, saying what it was.
        var plate = Node(view, "plate");
        view.Store.Dispatch(s => Commands.SetArgument(s, plate.Id, "height", new Literal(new NumberValue(14, Dimension.Length))));
        await Settle(view);
        pin = Assert.Single(view.Model.Measures.Pinned);
        Assert.Equal(PinState.Current, pin.State);
        Assert.Equal("60 × 30 × 14 mm", pin.Measured.Headline);
        Assert.Equal("60 × 30 × 10 mm", pin.Was);
        Assert.False(pin.Followed); // there's nothing to follow: it's the node's size
        Assert.Contains("H 14 mm", Text(Find<Control>(view, "Measure.pinned.1")), StringComparison.Ordinal);
        Assert.Contains("was 60 × 30 × 10 mm", Text(Find<Control>(view, "Measure.pinned.1")), StringComparison.Ordinal);

        // Failed, then deleted: said, with no number.
        view.Store.Dispatch(s => Commands.SetArgument(s, plate.Id, "height", new Literal(new NumberValue(-1, Dimension.Length))));
        await Settle(view);
        pin = Assert.Single(view.Model.Measures.Pinned);
        Assert.Equal(PinState.Gone, pin.State);
        Assert.Empty(pin.Measured.Readings);
        Assert.Contains("failed", pin.Measured.Problem, StringComparison.Ordinal);
        var drilled = Node(view, "drilled");
        view.Store.Dispatch(s => Commands.DeleteNode(s, drilled.Id));
        await Settle(view);
        Assert.Contains("was deleted", Assert.Single(view.Model.Measures.Pinned).Measured.Problem, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task A_pin_followed_by_its_number_is_a_warning_in_the_sidebar_and_the_view_until_it_is_pinned_again()
    {
        var view = await Scene("measure-pinned");
        var warning = Tokens.ViewerColour(Tokens.Warning, view.ActualThemeVariant);
        Assert.All(view.Model.Measures.Pinned, p => Assert.False(p.Followed));
        Assert.DoesNotContain(view.Model.Session.Measures, m => m.Colour == warning);

        // The plate made thicker: its faces are made afresh, so the thickness is followed by its faces' numbers.
        view.Store.Dispatch(s => Commands.SetArgument(s, Node(view, "plate").Id, "height", new Literal(new NumberValue(14, Dimension.Length))));
        await Settle(view);
        var thickness = view.Model.Measures.Pinned[2];
        Assert.True(thickness.Followed);
        Assert.Contains("check it is still the one you meant", Text(Find<Control>(view, "Measure.pin.3.followed")), StringComparison.Ordinal);
        Assert.NotEmpty(Find<Control>(view, "Measure.pin.3.check").GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()); // its icon, not colour alone
        var mark = view.Model.Session.Measures.Single(m => m.Label.StartsWith("3:", StringComparison.Ordinal));
        Assert.Equal($"3: 14 mm {ModelView.FollowedMark}", mark.Label);
        Assert.Equal(warning, mark.Colour);
        Assert.All(mark.Lines, l => Assert.True(l.Dashed));
        Assert.Contains("to check", Find<TextBlock>(view, "ViewStatus").Text, StringComparison.Ordinal);

        // It stays a warning through another change...
        view.Store.Dispatch(s => Commands.SetArgument(s, Node(view, "plate").Id, "height", new Literal(new NumberValue(12, Dimension.Length))));
        await Settle(view);
        Assert.True(view.Model.Measures.Pinned[2].Followed);

        // ...until it's picked and pinned again: certain, and drawn as such.
        view.Store.Dispatch(s => Commands.Pick(s, view.Model.Measures.Pinned[2].Picks.ToHashSet()));
        await Settle(view);
        Assert.Null(view.Model.PinMeasurement());
        await Settle(view);
        var again = view.Model.Measures.Pinned.Single(p => p.Number == 3);
        Assert.False(again.Followed);
        Assert.Equal("3: 12 mm", view.Model.Session.Measures.Single(m => m.Label.StartsWith("3:", StringComparison.Ordinal)).Label);
        Assert.Equal(3, view.Model.Measures.Pinned.Count);
    }

    [AvaloniaFact]
    public async Task A_pin_survives_undo_and_redo_and_reads_rightly_after_each()
    {
        var view = await Scene("measure-pinned");
        view.Store.Dispatch(s => Commands.SetArgument(s, Node(view, "plate").Id, "height", new Literal(new NumberValue(14, Dimension.Length))));
        await Settle(view);
        Assert.Equal(("14 mm apart, parallel", "10 mm apart, parallel"), (view.Model.Measures.Pinned[2].Measured.Headline, view.Model.Measures.Pinned[2].Was));

        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        var pins = view.Model.Measures.Pinned;
        Assert.Equal(3, pins.Count);
        Assert.All(pins, p => Assert.Equal(PinState.Current, p.State));
        Assert.Equal(("10 mm apart, parallel", "14 mm apart, parallel"), (pins[2].Measured.Headline, pins[2].Was));
        Assert.Equal("25 mm centre to centre", pins[0].Measured.Headline);

        view.Store.Dispatch(Commands.Redo);
        await Settle(view);
        pins = view.Model.Measures.Pinned;
        Assert.Equal(3, pins.Count);
        Assert.Equal(("14 mm apart, parallel", "10 mm apart, parallel"), (pins[2].Measured.Headline, pins[2].Was));
        Assert.Contains("3: 14 mm", view.Model.Session.Measures.Select(m => m.Label.Replace($" {ModelView.FollowedMark}", "", StringComparison.Ordinal)));
    }

    [AvaloniaFact]
    public async Task Pins_are_let_go_when_another_document_is_opened_or_a_new_one_started()
    {
        var view = await Scene("measure-pinned");
        Assert.Equal(3, view.Model.Measures.Pinned.Count);
        // As opening a file, an example or recovered work does.
        view.Store.Dispatch(_ => Commands.Opened(Examples.Bracket(), "Bracket"));
        await Settle(view);
        Assert.Empty(view.Model.Measures.Pinned);
        Assert.DoesNotContain(view.Model.Session.Measures, m => m.Label.Contains(':', StringComparison.Ordinal));

        // The same scene built again, then a new document.
        view = await Scene("measure-pinned");
        view.Store.Dispatch(_ => Commands.New());
        await Settle(view);
        Assert.Empty(view.Model.Measures.Pinned);
    }

    [AvaloniaFact]
    public async Task I_keeps_and_Shift_M_clears_and_the_palette_has_both()
    {
        var (window, view) = Open();
        await DocScenes.Measure(view, "measure-holes");
        await Settle(view);
        window.KeyPress(Key.I, RawInputModifiers.None, PhysicalKey.I, "i"); // the common core's (it was M)
        await Settle(view);
        Assert.Single(view.Model.Measures.Pinned);
        window.KeyPress(Key.M, RawInputModifiers.Shift, PhysicalKey.M, "M");
        await Settle(view);
        Assert.Empty(view.Model.Measures.Pinned);

        var commands = view.PaletteCommands();
        Assert.Equal("I", commands.Single(c => c.Title == "Pin the measurement").Shortcut);
        Assert.Equal("Shift+M", commands.Single(c => c.Title == "Clear the pinned measurements").Shortcut);
    }

    [AvaloniaFact]
    public async Task In_an_exploded_view_a_measurement_is_the_model_s_and_drawn_on_the_shape_where_it_is()
    {
        var (_, view) = Open();
        await view.OpenExampleAsync(Graph.Empty, "Example");
        var tools = new Assist.AssistantTools(new Assist.StoreWorkspace(view.Store, a => a()));
        await tools.Add("value.list", null, name: "parts");
        await Settle(view);
        var list = view.Store.State.Graph.Nodes[0].Id;
        await tools.Add("part.box", new Dictionary<string, string> { ["length"] = "40 mm", ["width"] = "30 mm", ["height"] = "20 mm" }, into: "1.items");
        await tools.Add("part.box", new Dictionary<string, string> { ["length"] = "10 mm", ["width"] = "10 mm", ["height"] = "10 mm" }, into: "1.items");
        view.Store.Dispatch(Commands.AcceptAll);
        await Settle(view);
        var block = view.Store.State.Graph.Nodes[0].Block("items")!.Nodes[0];
        view.Store.Dispatch(s => Commands.Focus(Commands.Select(s, block.Id), list));
        view.Store.Dispatch(s => Commands.View(s, v => v with { Exploded = (list, 1f) }));
        await Settle(view);
        var shape = Shown.ShapeOf(view.Store.State.ResultOf(block.Id))!;
        int Facing(double z) => shape.Faces().Select((f, i) => (f, i)).First(p => p.f.GeometryKind == GeometryKind.Plane && Math.Abs(p.f.NormalAt().Z - z) < 1e-9).i;
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef> { new(block.Id.Value, ElementKind.Face, Facing(1)), new(block.Id.Value, ElementKind.Face, Facing(-1)) }));
        await Settle(view);

        var m = view.Model.Measures.Current!;
        Assert.Equal("20 mm", m.Readings[0].Figures[0].Text); // the model's, not stretched by exploding
        Assert.Contains("Exploded", m.Note?.ToString(), StringComparison.Ordinal);
        var offset = view.Model.Session.Scene.OffsetOf(block.Id.Value);
        Assert.NotEqual(System.Numerics.Vector3.Zero, offset);
        var mark = Assert.Single(view.Model.Session.Measures);
        Assert.Equal(m.Mark!.Lines[0].From + offset, mark.Lines[0].From); // drawn on the shape where it's drawn
    }

    // ----- Screenshots, in both themes, for looking at: the sidebar's readout (the view stays empty headless;
    // tools/web/guide-screens.mjs photographs these scenes with the view drawn).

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
            foreach (var name in DocScenes.Measures.Keys)
            {
                var (window, view) = Open();
                await DocScenes.Measure(view, name);
                await Settle(view);
                Dispatcher.UIThread.RunJobs();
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
