using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Measuring in the app (the roadmap's "Measure and context"): what's picked measured in the sidebar, each figure copied
/// with a click, a few words on the view's status line, the measurement drawn in the view, kept on screen with M and
/// measured again when the model changes, and saying so plainly when what it measured has gone. Measuring changes no
/// node, selector or pick, and nothing of it is saved.
/// </summary>
public sealed class MeasureUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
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
        // Not part of the scene: the model alone is in it, and its bounds are the model's.
        Assert.Single(view.Model.Session.Scene.Items);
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
        Assert.Contains("3: 14 mm", view.Model.Session.Measures.Select(m => m.Label));
    }

    [AvaloniaFact]
    public async Task A_kept_measurement_says_so_plainly_when_what_it_measured_is_gone_and_shows_no_number()
    {
        var view = await Scene("measure-pinned");
        var drilled = Node(view, "drilled");
        // One hole: the right one is gone, so the holes' measurement can't be made; it isn't found by its number either, as
        // the plate has fewer faces now. The left hole and the side it was measured from are the very same faces (Kerf
        // keeps a face an operation leaves alone), so that one stands, as does the thickness.
        view.Store.Dispatch(s => Commands.SetArgument(s, drilled.Id, "count", new Literal(new NumberValue(1, Dimension.None))));
        await Settle(view);
        var pins = view.Model.Measures.Pinned;
        Assert.Equal(PinState.Gone, pins[0].State);
        Assert.Equal((PinState.Current, "17.5 mm from the axis"), (pins[1].State, pins[1].Measured.Headline));
        Assert.Equal("10 mm apart, parallel", pins[2].Measured.Headline);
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
        var bounds = Shown.For(view.Store.State)!.Shape.Shape.Bounds();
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
        var (_, view) = Open();
        await DocScenes.Measure(view, "measure-overall");
        await Settle(view);
        // A change: until it's worked out, the size says so rather than showing the old one.
        var first = view.Store.State.Graph.Nodes[0];
        view.Store.Dispatch(s => Commands.SetArgument(s, first.Id, "length", new Literal(new NumberValue(70, Dimension.Length))));
        Dispatcher.UIThread.RunJobs();
        if (view.Store.State.Evaluating)
        {
            var m = view.Model.Measures.Current;
            Assert.True(m is null || m.Problem is not null || ReferenceEquals(view.Store.State.ResultsOf, view.Store.State.Graph),
                        "A size was shown for a graph not yet worked out.");
        }

        await Settle(view);
        Assert.Null(view.Model.Measures.Current!.Problem);
    }

    [AvaloniaFact]
    public async Task M_keeps_and_Shift_M_clears_and_the_palette_has_both()
    {
        var (window, view) = Open();
        await DocScenes.Measure(view, "measure-holes");
        await Settle(view);
        window.KeyPress(Key.M, RawInputModifiers.None, PhysicalKey.M, "m");
        await Settle(view);
        Assert.Single(view.Model.Measures.Pinned);
        window.KeyPress(Key.M, RawInputModifiers.Shift, PhysicalKey.M, "M");
        await Settle(view);
        Assert.Empty(view.Model.Measures.Pinned);

        var commands = view.PaletteCommands();
        Assert.Equal("M", commands.Single(c => c.Title == "Pin the measurement").Shortcut);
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
        int Facing(double z) => shape.Faces().Select((f, i) => (f, i)).First(p => p.f.GeomType == GeomType.Plane && Math.Abs(p.f.NormalAt().Z - z) < 1e-9).i;
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef> { new(block.Id.Value, ElementKind.Face, Facing(1)), new(block.Id.Value, ElementKind.Face, Facing(-1)) }));
        await Settle(view);

        var m = view.Model.Measures.Current!;
        Assert.Equal("20 mm", m.Readings[0].Figures[0].Text); // the model's, not stretched by exploding
        Assert.Contains("Exploded", m.Note, StringComparison.Ordinal);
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
