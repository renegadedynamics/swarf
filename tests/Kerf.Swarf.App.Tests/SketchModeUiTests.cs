using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Sketch mode in the app (C20, part 3): in from the inspector, its bar, its keys, out with Finish.</summary>
public sealed class SketchModeUiTests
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

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [AvaloniaFact]
    public async Task In_from_the_inspector_the_bar_shows_keys_choose_tools_and_Delete_leaves_the_node_alone()
    {
        var (window, view) = Open();
        await view.OpenExampleAsync(Examples.ConstrainedLink(), "Constrained link example");
        view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes[1].Id));
        await Settle(view);
        Click(Find<Button>(view, "SketchMode"));
        await Settle(view);

        Assert.NotNull(view.Store.State.Sketching);
        Assert.True(Find<Border>(view, "SketchBar").IsVisible);
        Assert.NotNull(view.Model.Session.DrawingPlane);
        Assert.Contains("Click lines, circles, arcs and points", Find<TextBlock>(view, "SketchHint").Text);

        window.KeyPress(Key.L, RawInputModifiers.None, PhysicalKey.L, "l");
        await Settle(view);
        Assert.Equal(SketchTool.Line, view.Store.State.Sketching!.Tool);
        Assert.True(Find<ToggleButton>(view, "SketchLine").IsChecked);

        var nodes = view.Store.State.Graph.Nodes.Count;
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        await Settle(view);
        Assert.Equal(nodes, view.Store.State.Graph.Nodes.Count); // the node is still there

        Click(Find<Button>(view, "SketchFinish"));
        await Settle(view);
        Assert.Null(view.Store.State.Sketching);
        Assert.False(Find<Border>(view, "SketchBar").IsVisible);
        Assert.Null(view.Model.Session.DrawingPlane);
    }

    [AvaloniaFact]
    public async Task A_constraint_is_a_node_selected_in_the_graph_marked_in_the_view_and_deleted_there()
    {
        var (window, view) = Open();
        await view.OpenExampleAsync(Examples.ConstrainedLink(), "Constrained link example");
        await Settle(view);
        var sketch = view.Store.State.Graph.Nodes[1];
        var horizontal = Kerf.Swarf.Core.Sketching.SketchNodes.NodesOf(sketch).First(n => n.Operation == "constraint.horizontal");
        view.Store.Dispatch(s => Commands.Select(s, horizontal.Id));
        await Settle(view);

        // The view shows its sketch, the constraint marked; the inspector has no list of the sketch's parts any more.
        Assert.Contains(SketchView.Of(view.Store.State, sketch.Id)!.Notes, n => n.Kind == SketchMark.Selected && n.Text == "H");
        Assert.Null(view.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == "SketchState"));
        Assert.NotNull(view.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == "SketchMode"));

        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        await Settle(view);
        var node = view.Store.State.Graph.Nodes[1];
        Assert.DoesNotContain("horizontal top", Kerf.Swarf.Core.Sketching.SketchNodes.Text(node).Text);
        // Without it the slot can turn: said.
        Assert.Contains(view.Store.State.ResultOf(node.Id)!.Warnings, w => w.Message.StartsWith("Not fully constrained", StringComparison.Ordinal));
    }

    /// <summary>
    /// A constraint selected in the graph in sketch mode is shown selected, as its symbol, and the toolbar beside it offers
    /// to delete it. Selecting one threw ("The sketch has no entity 'horizontal1'"): the toolbar asked Kerf for the
    /// constraint as if it were a line or a point.
    /// </summary>
    [AvaloniaFact]
    public async Task A_constraint_selected_in_the_graph_in_sketch_mode_is_shown_selected_and_offers_only_Delete()
    {
        var (window, view) = Open();
        await view.OpenExampleAsync(Kerf.Swarf.Core.Graphs.Graph.Empty, "Example");
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "sketch.drawn"));
        await Settle(view);
        var sketch = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch));
        await Settle(view);
        var horizontal = Kerf.Swarf.Core.Sketching.SketchNodes.NodesOf(view.Store.State.Graph[sketch]).First(n => n.Operation == "constraint.horizontal");

        view.Store.Dispatch(s => Commands.Select(s, horizontal.Id));
        await Settle(view);
        var state = view.Store.State;
        Assert.Equal(sketch, state.Sketching?.Node);
        var id = Assert.Single(state.Sketching!.Selected);
        Assert.Equal([("delete", "Delete")], SketchCommands.Offers(state));
        Assert.Equal(SketchMark.Selected, SketchView.Of(state, sketch)!.Constraints.Single(c => c.Id == id).Kind);
        Assert.NotNull(view.Model.Session.ToolbarLayout());

        // Delete, from the toolbar or the key, takes the constraint away and leaves the sketch.
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        await Settle(view);
        Assert.NotNull(view.Store.State.Graph.Find(sketch));
        Assert.Null(view.Store.State.Graph.Find(horizontal.Id));
        window.Close();
    }

    /// <summary>
    /// A dimension typed over in the view (C20): Enter with it selected opens its box on the dimension, drawn by the viewer;
    /// keys typed go into it, never to the tools (L isn't Line meanwhile), and Enter keeps the value; a value that can't be
    /// read is said in the box, in the view, with the sketch left as it was.
    /// </summary>
    [AvaloniaFact]
    public async Task Enter_on_a_selected_dimension_opens_its_box_in_the_view_and_the_keys_typed_go_into_it()
    {
        var (window, view) = Open();
        await view.OpenExampleAsync(Kerf.Swarf.Core.Graphs.Graph.Empty, "Example");
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "sketch.drawn"));
        await Settle(view);
        var sketch = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch));
        await Settle(view);
        var bottom = SketchView.Of(view.Store.State, sketch)!.Constraints.Single(c => c.Line.StartsWith("length bottom", StringComparison.Ordinal)).Id;
        view.Store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, [bottom]));
        await Settle(view);

        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        var entry = Assert.IsType<Kerf.Swarf.Viewer.EntryBox>(view.Model.Session.Entry);
        Assert.Equal(("40", true, "mm"), (entry.Text, entry.Selected, entry.Suffix));
        // At the dimension's value, where it's drawn.
        Assert.Contains(view.Model.Session.Notes, n => n.At == entry.At && n.Text == "40");

        foreach (var (key, physical, symbol) in new[] { (Key.D6, PhysicalKey.Digit6, "6"), (Key.L, PhysicalKey.L, "l") })
        {
            window.KeyPress(key, RawInputModifiers.None, physical, symbol);
        }

        await Settle(view);
        Assert.Equal(SketchTool.Select, view.Store.State.Sketching!.Tool); // L typed into the box, not the Line tool
        Assert.Equal("6l", view.Model.Session.Entry!.Text);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        Assert.StartsWith("\"6l\" can't be read", view.Model.Session.Entry!.Problem);

        window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        window.KeyPress(Key.D0, RawInputModifiers.None, PhysicalKey.Digit0, "0");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        Assert.Null(view.Model.Session.Entry);
        Assert.Contains("length bottom = 60 mm", Kerf.Swarf.Core.Sketching.SketchNodes.Text(view.Store.State.Graph[sketch]).Text);
        window.Close();
    }

    /// <summary>Every constraint is in the palette while a sketch is drawn, so each is reachable from the keyboard; one
    /// chosen that doesn't fit what's selected says what it needs in the bar above the view, with its icon.</summary>
    [AvaloniaFact]
    public async Task Every_constraint_is_in_the_palette_and_one_that_cant_be_added_says_why_in_the_bar()
    {
        var (window, view) = Open();
        await view.OpenExampleAsync(Kerf.Swarf.Core.Graphs.Graph.Empty, "Example");
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "sketch.drawn"));
        await Settle(view);
        Assert.DoesNotContain(view.PaletteCommands(), c => c.Title == "Constrain: Parallel"); // only while drawing a sketch
        var sketch = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch));
        await Settle(view);
        var titles = view.PaletteCommands().Select(c => c.Title).ToList();
        foreach (var r in SketchCommands.Relations)
        {
            Assert.Contains($"{(r.IsDimension ? "Dimension" : "Constrain")}: {r.Name}", titles);
        }

        view.Store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["bottom"]));
        await Settle(view);
        view.PaletteCommands().Single(c => c.Title == "Constrain: Parallel").Run();
        await Settle(view);
        Assert.StartsWith("Parallel needs two lines selected", Find<TextBlock>(view, "SketchHint").Text);
        Assert.True(Find<Control>(view, "SketchSaidIcon").IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_bars_count_of_what_is_free_is_a_button_that_selects_it()
    {
        var (window, view) = Open();
        var sketch = Kerf.Swarf.Core.Sketching.SketchNodes.Create(Kerf.Swarf.Core.Sketching.Drawing.Rectangle.Replace("length bottom = 40 mm\n", "", StringComparison.Ordinal));
        await view.OpenExampleAsync(Kerf.Swarf.Core.Graphs.Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(view);
        var free = Find<Button>(view, "SketchFree");
        Assert.True(free.IsVisible);
        Assert.Contains(free.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "1 free");
        Assert.StartsWith("Not fully constrained: 1 degree of freedom left.", ToolTip.GetTip(free) as string);

        var marks = view.Model.Session.Marks.Count;
        Click(free);
        await Settle(view);
        Assert.Contains("right", view.Store.State.Sketching!.Selected);
        Assert.StartsWith("1 degree of freedom left:", Find<TextBlock>(view, "SketchHint").Text);
        Assert.True(view.Model.Session.Marks.Count > marks); // the arrows
        window.Close();
    }

    /// <summary>
    /// Sketch mode's legend (C24's pattern): a line in the view for each kind of the sketch's lines drawn now, its swatch
    /// drawn as those lines are, with its words; and no kind is told from another by colour alone, as each is drawn at a
    /// weight, with dashes or with grips of its own, in either theme.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Sketch_mode_has_a_legend_and_no_kind_of_line_is_told_by_colour_alone(string theme)
    {
        var (window, view) = Open();
        window.RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var sketch = Kerf.Swarf.Core.Sketching.SketchNodes.Create(Kerf.Swarf.Core.Sketching.Drawing.Rectangle.Replace("length bottom = 40 mm\n", "", StringComparison.Ordinal) +
                                                                 "\nline helper (0, 0) (40, 20) construction");
        await view.OpenExampleAsync(Kerf.Swarf.Core.Graphs.Graph.Of(sketch), "Example");
        await Settle(view);
        Assert.Empty(view.Model.Session.Legend); // only in sketch mode
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        view.Store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["right"]));
        await Settle(view);

        var legend = view.Model.Session.Legend;
        string Words(SketchMark kind) => Kerf.Swarf.App.Views.ModelView.Meanings.Single(m => m.Kind == kind).Words;
        foreach (var kind in new[] { SketchMark.Fixed, SketchMark.Free, SketchMark.Construction, SketchMark.Selected, SketchMark.Dimension })
        {
            var line = Assert.Single(legend, l => l.Text == Words(kind));
            var (width, dash) = Kerf.Swarf.App.Views.ModelView.Style(kind);
            Assert.Equal((width, dash, kind == SketchMark.Selected), (line.Width!.Value, line.Dash, line.Ends));
        }

        // Drawn as the legend says: the free lines lighter than the held ones, the construction line dashed.
        var marks = view.Model.Session.Marks;
        Assert.Contains(marks, m => m.Width == Kerf.Swarf.App.Views.ModelView.Style(SketchMark.Free).Width);
        Assert.Contains(marks, m => m.Dash > 0);

        // Every kind is drawn in a way of its own besides its colour: weight, dashes, or grips.
        var ways = Kerf.Swarf.App.Views.ModelView.Meanings.Select(m => (Kerf.Swarf.App.Views.ModelView.Style(m.Kind), m.Kind == SketchMark.Selected)).ToList();
        Assert.Equal(ways.Count, ways.Distinct().Count());

        // Drawing: what the next click makes, dotted.
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Line));
        await Settle(view);
        Assert.Contains(view.Model.Session.Legend, l => l.Text == Words(SketchMark.Preview));
        window.Close();
    }

    /// <summary>A size typed while drawing (C20): a figure starts it, beside the pointer; letters typed then are part of it,
    /// not tools; Enter places the line at that length with the dimension that holds it.</summary>
    [AvaloniaFact]
    public async Task A_size_typed_while_drawing_is_shown_in_the_view_and_its_keys_are_not_tools()
    {
        var (window, view) = Open();
        var sketch = Kerf.Swarf.Core.Sketching.SketchNodes.Create("point origin (0, 0)\nfix origin");
        await view.OpenExampleAsync(Kerf.Swarf.Core.Graphs.Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(view);
        window.KeyPress(Key.L, RawInputModifiers.None, PhysicalKey.L, "l");
        view.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(0, 0), 1, true, false));
        await Settle(view);

        window.KeyPress(Key.D2, RawInputModifiers.None, PhysicalKey.Digit2, "2");
        window.KeyPress(Key.R, RawInputModifiers.None, PhysicalKey.R, "r");
        await Settle(view);
        Assert.Equal(SketchTool.Line, view.Store.State.Sketching!.Tool); // R typed into the size, not the Rectangle tool
        var entry = Assert.IsType<Kerf.Swarf.Viewer.EntryBox>(view.Model.Session.Entry);
        Assert.Equal(("2r", "Length"), (entry.Text, entry.Label));

        window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        window.KeyPress(Key.D5, RawInputModifiers.None, PhysicalKey.Digit5, "5"); // not orthographic: a figure of the size
        await Settle(view);
        Assert.Equal("mm", view.Model.Session.Entry!.Suffix);
        Assert.False(view.Store.State.View.Orthographic);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        Assert.Null(view.Model.Session.Entry);
        Assert.Contains("length line1 = 25 mm", Kerf.Swarf.Core.Sketching.SketchNodes.Text(view.Store.State.Graph[sketch.Id]).Text);

        // Esc lets go of a size first, then the shape.
        window.KeyPress(Key.D3, RawInputModifiers.None, PhysicalKey.Digit3, "3");
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(view);
        Assert.Null(view.Store.State.Sketching!.Size);
        Assert.NotEmpty(view.Store.State.Sketching.Clicks);
        window.Close();
    }
}
