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

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    // A key that types, as a real keyboard gives it: the key pressed, then its text.
    private static void Type(Window window, Key key, PhysicalKey physical, string text)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, text);
        window.KeyTextInput(text);
        window.KeyRelease(key, RawInputModifiers.None, physical, text);
    }

    // A sketch to draw in, opened in sketch mode with the Rectangle starter's drawing.
    private static async Task<(Window Window, MainView View, Kerf.Swarf.Core.Graphs.NodeId Sketch)> Rectangle()
    {
        var (window, view) = Open();
        var sketch = Kerf.Swarf.Core.Sketching.SketchNodes.Create(Kerf.Swarf.Core.Sketching.Drawing.Rectangle);
        await view.OpenExampleAsync(Kerf.Swarf.Core.Graphs.Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(view);
        return (window, view, sketch.Id);
    }

    private static string Text(MainView view, Kerf.Swarf.Core.Graphs.NodeId sketch) => Kerf.Swarf.Core.Sketching.SketchNodes.Text(view.Store.State.Graph[sketch]).Text;

    // Headless, nothing draws the view, so it has no size until given one (every point of it would be one pixel), and the
    // turn to look down at the sketch never finishes: both done here, as frames would.
    private static void LookingDown(MainView view)
    {
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.LookAlong(new System.Numerics.Vector3(0, 0, -1), animate: false);
    }

    // A left drag in the view between two points of the sketch's plane (XY here), in steps, the keys held from the press.
    private static async Task DragOnPlane(MainView view, (float X, float Y) from, (float X, float Y) to, Kerf.Swarf.Viewer.Modifiers keys = Kerf.Swarf.Viewer.Modifiers.None)
    {
        var session = view.Model.Session;
        var a = session.Camera.Project(new System.Numerics.Vector3(from.X, from.Y, 0), session.Width, session.Height)!.Value;
        var b = session.Camera.Project(new System.Numerics.Vector3(to.X, to.Y, 0), session.Width, session.Height)!.Value;
        session.PointerDown(a.X, a.Y, Kerf.Swarf.Viewer.PointerButton.Left, keys);
        for (var i = 1; i <= 6; i++)
        {
            session.PointerMove(a.X + (b.X - a.X) * i / 6, a.Y + (b.Y - a.Y) * i / 6, keys);
        }

        session.PointerUp(b.X, b.Y, Kerf.Swarf.Viewer.PointerButton.Left, keys);
        await Settle(view);
    }

    /// <summary>
    /// Keys 3 (D5; owner, 2 December 2026, point e): with the Select tool, a left drag boxes the sketch's own lines and
    /// points, left to right what is wholly inside, right to left what it crosses; with no keys it replaces what's
    /// selected, with Ctrl it toggles. The camera never moves.
    /// </summary>
    [AvaloniaFact]
    public async Task A_left_drag_with_the_select_tool_boxes_the_sketchs_lines_and_moves_nothing()
    {
        var (window, view, sketch) = await Rectangle();
        LookingDown(view);
        var pose = view.Model.Session.Camera.Pose;
        await DragOnPlane(view, (-30, 50), (70, -30)); // left to right, round all of it, from well clear of it
        Assert.Equal(["bottom", "right", "top", "left"], view.Store.State.Sketching!.Selected);
        Assert.Empty(view.Store.State.Picked); // in sketch mode a box is never the model's picks, the sketch's face included

        await DragOnPlane(view, (-12, -12), (48, 6), Kerf.Swarf.Viewer.Modifiers.Control); // wholly inside: only the bottom, toggled off
        Assert.Equal(["right", "top", "left"], view.Store.State.Sketching!.Selected);

        await DragOnPlane(view, (52, -12), (32, 6)); // right to left: what it crosses, in place of what was selected
        Assert.Equal(["bottom", "right"], view.Store.State.Sketching!.Selected);

        await DragOnPlane(view, (60, 50), (70, -30)); // nothing caught: nothing selected
        Assert.Empty(view.Store.State.Sketching!.Selected);
        Assert.Equal(pose, view.Model.Session.Camera.Pose);
        Assert.Contains("length bottom = 40 mm", Text(view, sketch));
        window.Close();
    }

    /// <summary>The mode decides a left drag ahead of the preset and Left drag orbits (the review of keys 3): Select boxes the
    /// sketch, every other tool (Model edge too) takes it as its own, and out of sketch mode the preset says.</summary>
    [AvaloniaFact]
    public async Task Sketch_mode_decides_a_left_drag_whatever_left_drag_orbits_says()
    {
        var (window, view, _) = await Rectangle();
        view.Model.Session.Navigation = Kerf.Swarf.Viewer.NavigationSettings.Default with { LeftOrbits = true };
        Assert.Equal(Kerf.Swarf.Viewer.LeftDrag.Box, view.Model.LeftDragNow(view.Store.State));
        foreach (var tool in new[] { Kerf.Swarf.State.SketchTool.Line, Kerf.Swarf.State.SketchTool.ModelEdge, Kerf.Swarf.State.SketchTool.Trim })
        {
            view.Store.Dispatch(s => SketchCommands.Tool(s, tool));
            await Settle(view);
            Assert.Equal(Kerf.Swarf.Viewer.LeftDrag.Tool, view.Model.LeftDragNow(view.Store.State));
        }

        Assert.Equal(Kerf.Swarf.Viewer.LeftDrag.Preset, view.Model.LeftDragNow(view.Store.State with { Sketching = null }));
        window.Close();
    }

    /// <summary>With a drawing tool chosen, a left drag is the tool's: no box and no orbit, and where it is let go is a click,
    /// as the tool takes it (owner, 2 December 2026, point e).</summary>
    [AvaloniaFact]
    public async Task A_left_drag_with_a_drawing_tool_is_the_tools_a_click_where_it_is_let_go()
    {
        var (window, view, _) = await Rectangle();
        view.Store.Dispatch(s => SketchCommands.Tool(s, Kerf.Swarf.State.SketchTool.Line));
        await Settle(view);
        LookingDown(view);
        var pose = view.Model.Session.Camera.Pose;
        await DragOnPlane(view, (-55, 57), (-45, 47));
        var m = view.Store.State.Sketching!;
        Assert.Equal(pose, view.Model.Session.Camera.Pose); // no orbit
        Assert.Empty(m.Selected);
        var click = Assert.Single(m.Clicks);
        Assert.Equal(-45, click.At.X, 0.05);
        Assert.Equal(47, click.At.Y, 0.05);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Enter_with_too_few_spline_points_says_so_and_with_three_finishes_the_spline()
    {
        var (window, view, sketch) = await Rectangle();
        window.KeyPress(Key.L, RawInputModifiers.Shift, PhysicalKey.L, "L");
        await Settle(view);
        Assert.Equal(SketchTool.Spline, view.Store.State.Sketching!.Tool);
        foreach (var (x, y) in new[] { (5.0, 30.0), (15.0, 40.0) })
        {
            view.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(x, y), 0.5, snapping: false, adding: false));
        }

        await Settle(view);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        Assert.StartsWith("A spline needs 3 or more control points", view.Store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.Contains("A spline needs 3", Find<TextBlock>(view, "SketchHint").Text);
        view.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(25, 30), 0.5, snapping: false, adding: false));
        await Settle(view);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        Assert.Contains("spline spline1 (5, 30) (15, 40) (25, 30)", Text(view, sketch));
        window.Close();
    }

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
        view.Store.Dispatch(s => Drawings.Rectangle(Commands.AddNode(s, view.Store.Registry, "sketch.drawn")));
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
        view.Store.Dispatch(s => Drawings.Rectangle(Commands.AddNode(s, view.Store.Registry, "sketch.drawn")));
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

        // The keys go into the text box the value is typed in, out of sight, which the viewer draws.
        Assert.Equal("SketchEntry", Assert.IsType<TextBox>(TopLevel.GetTopLevel(view)!.FocusManager!.GetFocusedElement()).Name);
        Type(window, Key.D6, PhysicalKey.Digit6, "6");
        Type(window, Key.L, PhysicalKey.L, "l");
        await Settle(view);
        Assert.Equal(SketchTool.Select, view.Store.State.Sketching!.Tool); // L typed into the box, not the Line tool
        Assert.Equal("6l", view.Model.Session.Entry!.Text);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        Assert.StartsWith("\"6l\" can't be read", view.Model.Session.Entry!.Problem);

        window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        Type(window, Key.D0, PhysicalKey.Digit0, "0");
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
        view.Store.Dispatch(s => Drawings.Rectangle(Commands.AddNode(s, view.Store.Registry, "sketch.drawn")));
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
        Assert.StartsWith("Parallel needs two lines or ellipses (their major axes) selected", Find<TextBlock>(view, "SketchHint").Text);
        Assert.True(Find<Control>(view, "SketchSaidIcon").IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_bars_count_of_what_is_free_is_a_button_that_selects_it()
    {
        var (window, view) = Open();
        var sketch = Kerf.Swarf.Core.Sketching.SketchNodes.Create(Drawings.Without(Kerf.Swarf.Core.Sketching.Drawing.Rectangle, "length bottom"));
        await view.OpenExampleAsync(Kerf.Swarf.Core.Graphs.Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(view);
        var free = Find<Button>(view, "SketchFree");
        Assert.True(free.IsVisible);
        Assert.Contains(free.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "1 free");
        Assert.StartsWith("Not fully constrained: 1 degree of freedom left.", Kerf.Swarf.Theme.Ui.TooltipWords(free)); // its words, as a block of text so they aren't its help as well (C26)

        var marks = view.Model.Session.Marks.Count;
        Click(free);
        await Settle(view);
        Assert.Contains("right", view.Store.State.Sketching!.Selected);
        Assert.StartsWith("1 degree of freedom left:", Find<TextBlock>(view, "SketchHint").Text);
        Assert.True(view.Model.Session.Marks.Count > marks); // the arrows

        // The arrows keep their size on screen as the view zooms: shorter in the sketch's millimetres, zoomed in.
        static float Arrow(MainView v) => v.Model.Session.Marks.Where(m => m.Width == 2.5f).Max(m => System.Numerics.Vector3.Distance(m.From, m.To));
        var before = Arrow(view);
        view.Model.Session.Wheel(view.Model.Session.Width / 2.0, view.Model.Session.Height / 2.0, 3);
        await Settle(view);
        Assert.True(Arrow(view) < before * 0.8f, $"The arrows were {before} long and are {Arrow(view)} zoomed in.");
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
        var sketch = Kerf.Swarf.Core.Sketching.SketchNodes.Create(Drawings.Without(Kerf.Swarf.Core.Sketching.Drawing.Rectangle, "length bottom") +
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
        var sketch = Kerf.Swarf.Core.Sketching.SketchNodes.Create("point o (0, 0)\nfix o");
        await view.OpenExampleAsync(Kerf.Swarf.Core.Graphs.Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(view);
        window.KeyPress(Key.L, RawInputModifiers.None, PhysicalKey.L, "l");
        view.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(0, 0), 1, true, false));
        await Settle(view);

        Type(window, Key.D2, PhysicalKey.Digit2, "2"); // its text, after the key that started the size, isn't typed twice
        Type(window, Key.R, PhysicalKey.R, "r");
        await Settle(view);
        Assert.Equal(SketchTool.Line, view.Store.State.Sketching!.Tool); // R typed into the size, not the Rectangle tool
        var entry = Assert.IsType<Kerf.Swarf.Viewer.EntryBox>(view.Model.Session.Entry);
        Assert.Equal(("2r", "Length"), (entry.Text, entry.Label));

        window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        Type(window, Key.D5, PhysicalKey.Digit5, "5"); // not orthographic: a figure of the size
        await Settle(view);
        Assert.Equal("mm", view.Model.Session.Entry!.Suffix);
        Assert.False(view.Store.State.View.Orthographic);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        Assert.Null(view.Model.Session.Entry);
        Assert.Contains("length line1 = 25 mm", Kerf.Swarf.Core.Sketching.SketchNodes.Text(view.Store.State.Graph[sketch.Id]).Text);

        // Esc lets go of a size first, then the shape.
        Type(window, Key.D3, PhysicalKey.Digit3, "3");
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(view);
        Assert.Null(view.Store.State.Sketching!.Size);
        Assert.NotEmpty(view.Store.State.Sketching.Clicks);
        window.Close();
    }

    /// <summary>
    /// The dimension's box behaves as a text box does: the arrows and Home move the caret, Shift selects, Delete deletes
    /// forwards, and paste pastes; the viewer draws the caret and the selection where the text box has them.
    /// </summary>
    [AvaloniaFact]
    public async Task The_dimensions_box_moves_its_caret_deletes_forwards_and_pastes()
    {
        var (window, view, sketch) = await Rectangle();
        var bottom = SketchView.Of(view.Store.State, sketch)!.Constraints.Single(c => c.Line.StartsWith("length bottom", StringComparison.Ordinal)).Id;
        view.Store.Dispatch(s => SketchCommands.EditDimension(s, view.Store.Registry, bottom));
        await Settle(view);
        Assert.True(view.Model.Session.Entry!.Selected);

        window.KeyPress(Key.End, RawInputModifiers.None, PhysicalKey.End, null); // "40", the caret at its end
        window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        Type(window, Key.D5, PhysicalKey.Digit5, "5"); // "450"
        await Settle(view);
        Assert.Equal(("450", 2), (view.Model.Session.Entry!.Text, view.Model.Session.Entry.Caret));

        window.KeyPress(Key.Home, RawInputModifiers.None, PhysicalKey.Home, null);
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null); // forwards: "50"
        await Settle(view);
        Assert.Equal(("50", 0), (view.Model.Session.Entry!.Text, view.Model.Session.Entry.Caret));

        window.KeyPress(Key.Right, RawInputModifiers.Shift, PhysicalKey.ArrowRight, null);
        await Settle(view);
        Assert.Equal((0, 1), view.Model.Session.Entry!.Selection);

        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(TopLevel.GetTopLevel(view)!.Clipboard!, "3");
        window.KeyPress(Key.V, RawInputModifiers.Control, PhysicalKey.V, null); // the selected 5 replaced: "30"
        await Settle(view);
        Assert.Equal("30", view.Model.Session.Entry!.Text);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        Assert.Contains("length bottom = 30 mm", Text(view, sketch));
        window.Close();
    }

    /// <summary>
    /// While the dimension's box is open, the window's chords it has no use for still act: Save saves; undo closes the box
    /// first, then undoes. A click in the graph closes it, applying nothing, and says nothing was changed.
    /// </summary>
    [AvaloniaFact]
    public async Task With_the_box_open_save_saves_undo_undoes_and_a_click_elsewhere_closes_it()
    {
        var (window, view, sketch) = await Rectangle();
        var files = (FakeFiles)view.Files;
        var bottom = SketchView.Of(view.Store.State, sketch)!.Constraints.Single(c => c.Line.StartsWith("length bottom", StringComparison.Ordinal)).Id;
        view.Store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["top"]));
        view.Store.Dispatch(s => SketchCommands.Apply(s, view.Store.Registry, "vertical")); // something to undo: refused, so nothing
        view.Store.Dispatch(s => SketchCommands.Apply(s, view.Store.Registry, "length")); // a driven length of the top, to undo
        await Settle(view);
        Assert.EndsWith("\nlength top", Text(view, sketch));

        view.Store.Dispatch(s => SketchCommands.EditDimension(s, view.Store.Registry, bottom));
        await Settle(view);
        window.KeyPress(Key.S, RawInputModifiers.Control, PhysicalKey.S, null);
        await Settle(view);
        Assert.NotNull(files.Saved);

        Type(window, Key.D9, PhysicalKey.Digit9, "9");
        window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, null);
        await Settle(view);
        Assert.Null(view.Store.State.Sketching!.Editing);
        Assert.DoesNotContain("length top", Text(view, sketch)); // undone
        Assert.Contains("length bottom = 40 mm", Text(view, sketch)); // nothing typed was kept

        view.Store.Dispatch(s => SketchCommands.EditDimension(s, view.Store.Registry, bottom));
        await Settle(view);
        Type(window, Key.D7, PhysicalKey.Digit7, "7");
        await Settle(view);
        view.GetVisualDescendants().OfType<Kerf.Swarf.App.Views.GraphPanel>().First().Focus(); // a click in the graph
        await Settle(view);
        Assert.Null(view.Store.State.Sketching!.Editing);
        Assert.Null(view.Model.Session.Entry);
        Assert.Contains("length bottom = 40 mm", Text(view, sketch));
        Assert.StartsWith("Nothing was changed", view.Store.State.Sketching.Said!.Text.ToString());
        window.Close();
    }

    /// <summary>
    /// A constraint taken away because the one chosen holds what it held is said in the banner, named by what it held, and
    /// the banner keeps it, past clicks on the view that take away what the bar said, until it's dismissed; its button puts
    /// the constraint back, and what that did is said in its place.
    /// </summary>
    [AvaloniaFact]
    public async Task A_constraint_taken_away_waits_in_the_banner_and_can_be_put_back()
    {
        var (window, view) = Open();
        var sketch = Kerf.Swarf.Core.Sketching.SketchNodes.Create("line l (0, 0) (20, 0)\nfix l\npoint p (5, 0)\non p l");
        await view.OpenExampleAsync(Kerf.Swarf.Core.Graphs.Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        view.Store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["p"]));
        view.Store.Dispatch(s => SketchCommands.Apply(s, view.Store.Registry, "fix"));
        await Settle(view);
        Assert.DoesNotContain("on p l", Text(view, sketch.Id));
        Assert.StartsWith("On: p on l was taken away when you added Fix", Find<TextBlock>(view, "BannerText").Text);

        var session = view.Model.Session;
        var empty = session.Camera.Project(new System.Numerics.Vector3(10, 40, 0), session.Width, session.Height)!.Value;
        session.PointerDown(empty.X, empty.Y, Kerf.Swarf.Viewer.PointerButton.Left);
        session.PointerUp(empty.X, empty.Y, Kerf.Swarf.Viewer.PointerButton.Left, Kerf.Swarf.Viewer.Modifiers.None);
        await Settle(view);
        Assert.Null(view.Store.State.Sketching!.Said); // the bar's words go at the click; the banner's stay
        Assert.True(Find<Border>(view, "Banner").IsVisible);
        Assert.StartsWith("On: p on l was taken away", Find<TextBlock>(view, "BannerText").Text);

        Click(Find<Button>(view, "SketchPutBack"));
        await Settle(view);
        Assert.Contains("\non p l", Text(view, sketch.Id));
        Assert.StartsWith("On: p on l was put back.", Find<TextBlock>(view, "BannerText").Text);
        window.Close();
    }

    /// <summary>
    /// Sketch mode on the sketch's plane (D11 of docs/format-4.md): on a box's front face, its normal −Y, the drawing
    /// plane is the face's, the camera turns to look along +Y at it, the sketch's marks are drawn on the face, and a
    /// click on the face is read in the sketch's own XY (the model's X across, its Z up), so the point lands where it was
    /// clicked.
    /// </summary>
    [AvaloniaFact]
    public async Task On_a_face_sketch_mode_draws_and_reads_clicks_on_the_faces_plane_looking_square_at_it()
    {
        var (window, view) = Open();
        var box = Kerf.Swarf.Core.Graphs.Node.Create("part.box", 1, ("length", new Kerf.Swarf.Core.Graphs.Literal(new Kerf.Swarf.Core.Values.NumberValue(40, Kerf.Swarf.Core.Values.Dimension.Length))),
            ("width", new Kerf.Swarf.Core.Graphs.Literal(new Kerf.Swarf.Core.Values.NumberValue(20, Kerf.Swarf.Core.Values.Dimension.Length))), ("height", new Kerf.Swarf.Core.Graphs.Literal(new Kerf.Swarf.Core.Values.NumberValue(10, Kerf.Swarf.Core.Values.Dimension.Length))));
        var front = Sel.Faces(new Kerf.Swarf.Core.Graphs.NodeReference(box.Id), ".GroupBy(Axis.Y).First()");
        var sketch = Kerf.Swarf.Core.Sketching.SketchNodes.Create("circle c (0, 5) 3\nfix c").WithArgument("plane", front);
        await view.OpenExampleAsync(Kerf.Swarf.Core.Graphs.Graph.Of(box, sketch), "Example");
        await Settle(view); // the model shown, as a maker sees it before drawing
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(view);
        var session = view.Model.Session;

        // The face's plane: y = −10, facing −Y.
        var plane = session.DrawingPlane!.Value;
        Assert.Equal(-1, plane.Normal.Y, 5);
        Assert.Equal(-10, -plane.D / plane.Normal.Y, 5);

        // The circle's marks are on the face: every point at y = −10, its centre 5 mm up the model's Z. (The sketch's
        // origin is marked too, on the face at the model's origin dropped onto it: left out of the circle's average.)
        Assert.All(session.Marks.SelectMany(m => new[] { m.From, m.To }), p => Assert.Equal(-10, p.Y, 4));
        var marks = session.Marks.Where(m => System.Numerics.Vector3.Distance((m.From + m.To) / 2, new System.Numerics.Vector3(0, -10, 0)) > 1e-3)
            .SelectMany(m => new[] { m.From, m.To }).ToList();
        Assert.NotEmpty(marks);
        Assert.Equal(5, marks.Average(p => p.Z), 1);

        // The camera is turned to look at the face, along +Y: headless, nothing draws the move's frames, so it is finished.
        Assert.True(session.Animating);
        await Task.Delay(Kerf.Swarf.Viewer.ViewerSession.MoveTime * 1.5, TestContext.Current.CancellationToken);
        session.Render();

        Assert.Equal(1, session.Camera.Forward.Y, 3);

        // A point clicked on the face, 12 mm along X and 7 mm up, is the sketch's (12, 7).
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Point));
        await Settle(view);
        var at = session.Camera.Project(new System.Numerics.Vector3(12, -10, 7), session.Width, session.Height)!.Value;
        session.PointerDown(at.X, at.Y, Kerf.Swarf.Viewer.PointerButton.Left, Kerf.Swarf.Viewer.Modifiers.Alt);
        session.PointerUp(at.X, at.Y, Kerf.Swarf.Viewer.PointerButton.Left, Kerf.Swarf.Viewer.Modifiers.Alt);
        await Settle(view);
        var point = Kerf.Swarf.Core.Sketching.SketchNodes.NodesOf(view.Store.State.Graph[sketch.Id]).Single(n => n.Operation == "geometry.point");
        var drawn = Assert.IsType<Kerf.Swarf.Core.Values.VectorValue>(Assert.IsType<Kerf.Swarf.Core.Graphs.Literal>(point.Arguments["at"]).Value);
        Assert.Equal(12, drawn.X, 1);
        Assert.Equal(7, drawn.Y, 1);
        window.Close();
    }

    /// <summary>
    /// The sketch's own origin is shown in sketch mode, on its plane, where it is (decision c of F11's review): on a box's
    /// top face, 10 mm up, as a cross along the sketch's X and Y with its name beside it, so not by colour alone. Outside
    /// sketch mode it isn't shown.
    /// </summary>
    [AvaloniaFact]
    public async Task Sketch_mode_shows_the_sketchs_origin_on_its_plane_with_its_name()
    {
        var (window, view) = Open();
        var box = Kerf.Swarf.Core.Graphs.Node.Create("part.box", 1, ("length", new Kerf.Swarf.Core.Graphs.Literal(new Kerf.Swarf.Core.Values.NumberValue(40, Kerf.Swarf.Core.Values.Dimension.Length))),
            ("width", new Kerf.Swarf.Core.Graphs.Literal(new Kerf.Swarf.Core.Values.NumberValue(20, Kerf.Swarf.Core.Values.Dimension.Length))), ("height", new Kerf.Swarf.Core.Graphs.Literal(new Kerf.Swarf.Core.Values.NumberValue(10, Kerf.Swarf.Core.Values.Dimension.Length))));
        var top = Sel.Faces(new Kerf.Swarf.Core.Graphs.NodeReference(box.Id), ".GroupBy(Axis.Z).Last()");
        var sketch = Kerf.Swarf.Core.Sketching.SketchNodes.Create("circle c (12, 4) 3\nfix c.center").WithArgument("plane", top);
        await view.OpenExampleAsync(Kerf.Swarf.Core.Graphs.Graph.Of(box, sketch), "Example");
        await Settle(view);
        var session = view.Model.Session;
        Assert.DoesNotContain(session.Notes, n => n.Text == "origin");

        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(view);
        var word = Assert.Single(session.Notes, n => n.Text == "origin");
        Assert.Equal(10, word.At.Z, 3);
        // The cross: two marks through (0, 0, 10), one along X and one along Y.
        var through = session.Marks.Where(m => System.Numerics.Vector3.Distance((m.From + m.To) / 2, new System.Numerics.Vector3(0, 0, 10)) < 1e-3).ToList();
        Assert.Contains(through, m => Math.Abs(m.From.Y - m.To.Y) < 1e-4 && Math.Abs(m.From.X - m.To.X) > 0);
        Assert.Contains(through, m => Math.Abs(m.From.X - m.To.X) < 1e-4 && Math.Abs(m.From.Y - m.To.Y) > 0);
        Assert.All(through, m => Assert.Equal(word.Colour, m.Colour));

        view.Store.Dispatch(SketchCommands.Exit);
        await Settle(view);
        Assert.DoesNotContain(session.Notes, n => n.Text == "origin");
        window.Close();
    }

    /// <summary>
    /// Leaving sketch mode gives the maker back the view they had before it turned the camera to look square at the
    /// sketch's plane (decision d of F11's review): the view's destination is read, so no time passes in the test.
    /// </summary>
    [AvaloniaFact]
    public async Task Leaving_sketch_mode_gives_back_the_view_the_maker_had()
    {
        var (window, view) = Open();
        var sketch = Kerf.Swarf.Core.Sketching.SketchNodes.Create("circle c (0, 5) 3\nfix c.center")
            .WithArgument("plane", new Kerf.Swarf.Core.Graphs.Literal(Kerf.Swarf.Core.Values.PlaneValue.Named("XZ")!));
        await view.OpenExampleAsync(Kerf.Swarf.Core.Graphs.Graph.Of(sketch), "Example");
        await Settle(view);
        var session = view.Model.Session;
        var mine = new Kerf.Swarf.Viewer.CameraPose(new System.Numerics.Vector3(80, -60, 50), 0.7f, -0.4f, 40);
        session.MoveTo(mine, animate: false);

        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(view);
        Assert.NotEqual(mine, session.Destination); // turned to look along +Y at XZ

        view.Store.Dispatch(SketchCommands.Exit);
        await Settle(view);
        Assert.Equal(mine, session.Destination);
        window.Close();
    }

    /// <summary>
    /// The commonest way out of the dimension's box, a click on the view, keeps the bar's "Nothing was changed": the press
    /// closes the box and says so, and the click it begins mustn't take that away at once (it did). The click after it
    /// does, as any click takes away what the bar said.
    /// </summary>
    [AvaloniaFact]
    public async Task A_click_on_the_view_closing_the_box_keeps_the_bar_saying_nothing_was_changed()
    {
        var (window, view, sketch) = await Rectangle();
        var bottom = SketchView.Of(view.Store.State, sketch)!.Constraints.Single(c => c.Line.StartsWith("length bottom", StringComparison.Ordinal)).Id;
        view.Store.Dispatch(s => SketchCommands.EditDimension(s, view.Store.Registry, bottom));
        await Settle(view);
        Type(window, Key.D7, PhysicalKey.Digit7, "7");
        await Settle(view);

        // Clear of the rectangle and its box: at (0, 60) on the sketch's plane, nothing is drawn.
        var session = view.Model.Session;
        var empty = session.Camera.Project(new System.Numerics.Vector3(0, 60, 0), session.Width, session.Height)!.Value;
        Assert.Null(session.EntryAt(empty.X, empty.Y));
        session.PointerDown(empty.X, empty.Y, Kerf.Swarf.Viewer.PointerButton.Left);
        session.PointerUp(empty.X, empty.Y, Kerf.Swarf.Viewer.PointerButton.Left, Kerf.Swarf.Viewer.Modifiers.None);
        await Settle(view);
        Assert.Null(view.Store.State.Sketching!.Editing);
        Assert.Contains("length bottom = 40 mm", Text(view, sketch));
        Assert.StartsWith("Nothing was changed: \"7\" wasn't kept.", view.Store.State.Sketching.Said?.Text.ToString());
        Assert.StartsWith("Nothing was changed", Find<TextBlock>(view, "SketchHint").Text);

        session.PointerDown(empty.X, empty.Y, Kerf.Swarf.Viewer.PointerButton.Left);
        session.PointerUp(empty.X, empty.Y, Kerf.Swarf.Viewer.PointerButton.Left, Kerf.Swarf.Viewer.Modifiers.None);
        await Settle(view);
        Assert.Null(view.Store.State.Sketching!.Said);
        window.Close();
    }

    /// <summary>
    /// A press on the box drawn in the view is the box's: it stays open with what was typed (it closed, dropping it, as
    /// nothing hit-tested the box), the caret where it was pressed, between the characters nearest; and the click after it
    /// places nothing.
    /// </summary>
    [AvaloniaFact]
    public async Task A_press_on_the_drawn_box_keeps_it_open_and_puts_the_caret_there()
    {
        var (window, view, sketch) = await Rectangle();
        var bottom = SketchView.Of(view.Store.State, sketch)!.Constraints.Single(c => c.Line.StartsWith("length bottom", StringComparison.Ordinal)).Id;
        view.Store.Dispatch(s => SketchCommands.EditDimension(s, view.Store.Registry, bottom));
        await Settle(view);
        Type(window, Key.D4, PhysicalKey.Digit4, "4");
        Type(window, Key.D5, PhysicalKey.Digit5, "5"); // "45", the caret at its end
        await Settle(view);

        var session = view.Model.Session;
        var entry = session.Entry!;
        var rect = Kerf.Swarf.Viewer.EntryLayout.Placed(entry, session.Camera.Project(entry.At, session.Width, session.Height)!.Value, session.Scale, session.Width, session.Height);
        var start = Kerf.Swarf.Viewer.EntryLayout.TextStart(entry, rect, session.Scale);
        var (x, y) = (start + 1, rect.Y + rect.Height / 2); // just inside the text's start: before the 4
        Assert.Equal(0, session.EntryAt(x, y));
        session.PointerDown(x, y, Kerf.Swarf.Viewer.PointerButton.Left);
        session.PointerUp(x, y, Kerf.Swarf.Viewer.PointerButton.Left, Kerf.Swarf.Viewer.Modifiers.None);
        await Settle(view);
        Assert.NotNull(view.Store.State.Sketching!.Editing);
        Assert.Equal(("45", 0), (session.Entry!.Text, session.Entry.Caret));
        Assert.Null(view.Store.State.Sketching.Said);

        Type(window, Key.D1, PhysicalKey.Digit1, "1"); // where the caret was put: "145"
        await Settle(view);
        Assert.Equal("145", session.Entry!.Text);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        Assert.Contains("length bottom = 145 mm", Text(view, sketch));
        window.Close();
    }

    /// <summary>
    /// A press on the view takes the keyboard's focus from a text box elsewhere (the inspector's), in both heads: the press
    /// is told by the viewer's session, which is all the browser's canvas tells. So the keys typed after a click on the
    /// view are the sketch's (a tool's letter, a size), never the inspector box's, whose value is left alone.
    /// </summary>
    [AvaloniaFact]
    public async Task A_press_on_the_view_takes_the_focus_from_a_text_box_so_the_keys_after_are_the_sketchs()
    {
        var (window, view, sketch) = await Rectangle();
        var bottom = SketchView.Of(view.Store.State, sketch)!.Constraints.Single(c => c.Line.StartsWith("length bottom", StringComparison.Ordinal)).Id;
        view.Store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, [bottom])); // the inspector shows its value's box
        await Settle(view);
        var inspectorBox = view.GetVisualDescendants().OfType<Kerf.Swarf.App.Views.Inspector>().Single()
                               .GetVisualDescendants().OfType<TextBox>().First(b => b.IsEffectivelyVisible);
        inspectorBox.Focus();
        await Settle(view);
        var before = inspectorBox.Text;

        // The press, as either head's viewer reports it to its session (the browser's canvas tells Avalonia nothing).
        view.Model.Session.PointerDown(5, 5, Kerf.Swarf.Viewer.PointerButton.Middle, Kerf.Swarf.Viewer.Modifiers.None);
        view.Model.Session.PointerUp(5, 5, Kerf.Swarf.Viewer.PointerButton.Middle, Kerf.Swarf.Viewer.Modifiers.None);
        await Settle(view);
        Assert.False(inspectorBox.IsFocused);

        Type(window, Key.L, PhysicalKey.L, "l"); // the Line tool, not an l in the box
        await Settle(view);
        Assert.Equal(SketchTool.Line, view.Store.State.Sketching!.Tool);
        view.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(60, 0), 1, true, false));
        await Settle(view);
        Assert.Single(view.Store.State.Sketching!.Clicks);
        Type(window, Key.D3, PhysicalKey.Digit3, "3");
        Type(window, Key.D0, PhysicalKey.Digit0, "0");
        await Settle(view);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        Assert.Equal(before, inspectorBox.Text);
        Assert.Contains("length bottom = 40 mm", Text(view, sketch));
        Assert.Contains("length line1 = 30 mm", Text(view, sketch));
        window.Close();
    }

    /// <summary>
    /// The preview's Alt is the pointer's, as the click's is: a latch left set by an Alt pressed before the window lost
    /// the focus (Alt+Tab: its release never seen) is put right by the pointer's next move, and let go of when the window
    /// loses the focus.
    /// </summary>
    [AvaloniaFact]
    public async Task The_preview_takes_Alt_from_the_pointer_as_the_click_does()
    {
        var (window, view, _) = await Rectangle();
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Point));
        await Settle(view);
        window.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null); // then away with Alt+Tab
        await Settle(view);
        Assert.True(view.Model.AltHeld);

        var session = view.Model.Session;
        var origin = session.Camera.Project(System.Numerics.Vector3.Zero, session.Width, session.Height)!.Value;
        session.PointerMove(origin.X + 2, origin.Y, Kerf.Swarf.Viewer.Modifiers.None); // back, Alt no longer held
        await Settle(view);
        Assert.False(view.Model.AltHeld);
        Assert.Contains(session.Notes, n => n.Text == "● End"); // the corner there would be joined, as the click would join it

        session.PointerMove(origin.X + 2, origin.Y, Kerf.Swarf.Viewer.Modifiers.Alt);
        Assert.True(view.Model.AltHeld);
        view.Model.LetGoOfKeys(); // the window lost the focus
        Assert.False(view.Model.AltHeld);
        window.Close();
    }

    /// <summary>A size typed far bigger than the document makes sense of is warned of beside the pointer, in the warning
    /// colour, and can still be placed.</summary>
    [AvaloniaFact]
    public async Task A_size_with_no_sense_to_it_is_warned_of_beside_the_pointer()
    {
        var (window, view, sketch) = await Rectangle();
        window.KeyPress(Key.L, RawInputModifiers.None, PhysicalKey.L, "l");
        view.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(60, 0), 1, true, false));
        await Settle(view);
        foreach (var c in "1e9")
        {
            Type(window, c == 'e' ? Key.E : c == '1' ? Key.D1 : Key.D9, c == 'e' ? PhysicalKey.E : c == '1' ? PhysicalKey.Digit1 : PhysicalKey.Digit9, c.ToString());
        }

        await Settle(view);
        var entry = view.Model.Session.Entry!;
        Assert.Null(entry.Problem);
        Assert.StartsWith("That's 1000000000 mm: far bigger than what's drawn (40 mm across).", entry.Warning);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        Assert.Contains("length line1 = 1e9", Text(view, sketch).Replace("1000000000 mm", "1e9", StringComparison.Ordinal));
        window.Close();
    }
}
