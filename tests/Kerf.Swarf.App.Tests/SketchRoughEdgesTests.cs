using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Kerf.Swarf.Viewer.Drawing;
using Xunit;
using SketchDrawing = Kerf.Swarf.Core.Sketching.Drawing;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Sketch mode's rough edges (release 0.1.0, B10): a dimension's label placed by hand and kept in the drawing; a tangent
/// arc from a line's end; a line's end selected by itself; the faces keeping up with a drag; the notes drawn sharp. Each
/// through the app, with the pointer on the viewer as a maker's would be, and its commands on their own.
/// </summary>
public sealed class SketchRoughEdgesTests
{
    private static readonly Registry Registry = Registry.Default;

    // ----- The app, headless, with a sketch in sketch mode, the view looking straight down at it.

    private static async Task<MainView> Sketching(string drawing)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var node = Core.Sketching.SketchNodes.Create(drawing);
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(node), "sketch.swarf"));
        view.Store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.LookAlong(new Vector3(0, 0, -1), animate: false);
        return view;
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

    // Where a point of the sketch is on screen.
    private static Vector2 Screen(MainView view, double x, double y) =>
        view.Model.Session.Camera.Project(new Vector3((float)x, (float)y, 0), view.Model.Session.Width, view.Model.Session.Height)!.Value;

    private static void Click(MainView view, Vector2 at, Viewer.Modifiers modifiers = Viewer.Modifiers.None)
    {
        view.Model.Session.PointerDown(at.X, at.Y, Viewer.PointerButton.Left, modifiers);
        view.Model.Session.PointerUp(at.X, at.Y, Viewer.PointerButton.Left, modifiers);
    }

    private static string Text(AppState s) => Core.Sketching.SketchNodes.Text(s.Graph.Nodes[0]).Text;

    private static SketchView View(AppState s) => SketchView.Of(s, s.Graph.Nodes[0].Id)!;

    // The new node's 40 × 20 rectangle, its corner fixed at the origin, with some of its lines taken out.
    private static string Rectangle(params string[] without) =>
        string.Join('\n', SketchDrawing.Rectangle.Split('\n').Where(l => !without.Contains(l.Trim())));

    // ----- 1. A dimension's label placed by hand

    [Fact]
    public void A_dimensions_label_is_read_written_and_put_back_and_older_drawings_read_as_before()
    {
        var (old, _) = SketchDrawing.Read(SketchDrawing.Rectangle);
        Assert.All(old!.Lines, l => Assert.Null(l.Label)); // drawings from before labels have none

        var (drawing, problem) = SketchDrawing.Read("line bottom (0, 0) (40, 0)\nlength bottom label (3, -8) = 40 mm  # the width");
        Assert.Null(problem);
        var length = drawing!.Lines[1];
        Assert.Equal(new Point2D(3, -8), length.Label);
        Assert.Equal(["bottom"], length.Words); // the label isn't a reference
        var nodes = Core.Sketching.SketchNodes.Create("line bottom (0, 0) (40, 0)\nlength bottom label (3, -8) = 40 mm");
        Assert.NotNull(Core.Sketching.SketchInput.Of(nodes).Input!.Build(new Dictionary<string, Value>()).Sketch); // the solve takes it as it was
        Assert.DoesNotContain("label", drawing.CSharp(n => n, ""), StringComparison.Ordinal); // a view's matter, not Kerf's

        // Moved again, then put back beside what it measures; the value and the comment stay.
        var moved = drawing.WithLabel("length1", new Point2D(-2.5, 6));
        Assert.EndsWith("length bottom label (-2.5, 6) = 40 mm # the width", moved, StringComparison.Ordinal);
        Assert.EndsWith("length bottom = 40 mm # the width", SketchDrawing.Read(moved).Drawing!.WithLabel("length1", null), StringComparison.Ordinal);
        // A driven dimension, with no value, takes one too.
        Assert.Equal("length bottom label (1, 2)", SketchDrawing.Read("line bottom (0, 0) (40, 0)\nlength bottom").Drawing!.WithLabel("length1", new Point2D(1, 2)).Split('\n')[1]);

        // Wrong is loud: a label on what isn't a dimension, or one that isn't an offset.
        Assert.Contains("only a dimension has a label", SketchDrawing.Read("horizontal bottom label (1, 2)").Problem);
        Assert.Contains("label (dx, dy)", SketchDrawing.Read("length bottom label (1) = 4 mm").Problem);
    }

    [AvaloniaFact]
    public async Task A_dimensions_label_dragged_stays_where_it_was_put_one_undo_step_and_follows_the_geometry()
    {
        var view = await Sketching(Rectangle());
        var note = View(view.Store.State).Notes.Single(n => n.Dimension == "length1"); // the bottom's 40 mm
        var from = Screen(view, note.At.X, note.At.Y);
        var undos = view.Store.State.History.Undo.Count;

        // Pressed on the label and dragged 150 pixels down, below the bottom line: the label goes, nothing else moves.
        var session = view.Model.Session;
        session.PointerDown(from.X, from.Y, Viewer.PointerButton.Left);
        session.PointerMove(from.X, from.Y + 75);
        session.PointerMove(from.X, from.Y + 150);
        session.PointerUp(from.X, from.Y + 150, Viewer.PointerButton.Left, Viewer.Modifiers.None);
        await Settle(view);

        var perPixel = session.WorldPerPixel(note.At);
        var text = Text(view.Store.State);
        Assert.True(System.Text.RegularExpressions.Regex.IsMatch(text, @"length bottom label \(0, -[\d.]+\) = 40 mm"), text);
        Assert.Contains("line bottom (0, 0) (40, 0)", text); // the geometry didn't move
        Assert.Equal(undos + 1, view.Store.State.History.Undo.Count);
        var placed = View(view.Store.State).Notes.Single(n => n.Dimension == "length1");
        Assert.Equal(note.At.X, placed.At.X, 3);
        Assert.Equal(note.At.Y - 150 * perPixel, placed.At.Y, 1);
        // The dimension line went with it: it now runs at the label's height, below the rectangle.
        Assert.Contains(View(view.Store.State).Lines, l => l.Kind == SketchMark.Dimension && Math.Abs(l.From.Y - placed.At.Y) < 1e-3 && Math.Abs(l.To.Y - placed.At.Y) < 1e-3);
        Assert.Equal(placed.At, view.Model.Session.Notes[View(view.Store.State).Notes.ToList().IndexOf(placed)].At); // and the view shows it there

        // Saved with the graph and read back, it's still there.
        var saved = Core.Files.GraphFile.Write(view.Store.State.Graph);
        Assert.Contains("label (0, -", Text(view.Store.State with { Graph = Core.Files.GraphFile.Read(saved) }));

        // The geometry moves (the width made 60 mm): the label keeps its place below the bottom's middle.
        view.Store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(Core.Sketching.SketchNodes.WithText(s.Graph.Nodes[0],
            text.Replace("= 40 mm", "= 60 mm", StringComparison.Ordinal)).Sketch!), s.Graph.Nodes[0].Id));
        await Settle(view);
        Assert.Equal(30, View(view.Store.State).Notes.Single(n => n.Dimension == "length1").At.X, 3);

        view.Store.Dispatch(Commands.Undo);
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.DoesNotContain("label", Text(view.Store.State), StringComparison.Ordinal);
    }

    // ----- 2. A tangent arc from a line's end

    // A line along X from the origin, held, to carry on from.
    private const string OneLine = "line a (0, 0) (20, 0)\nfix a.start\nhorizontal a\nlength a = 20 mm\n";

    [Fact]
    public async Task A_tangent_arc_leaves_a_lines_end_tangent_turning_either_way_and_carries_on()
    {
        var store = await StoreSketching(OneLine);
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.TangentArc));

        // Not from a line's end: nothing happens.
        await Click(store, 10, 0);
        Assert.Empty(store.State.Sketching!.Clicks);

        // From a's end, to up and right: a quarter turning left, counter-clockwise, its centre above the end.
        await Click(store, 20.1, 0.1);
        Assert.Equal("a.end", Assert.Single(store.State.Sketching!.Clicks).Reference);
        await Click(store, 30, 0); // straight on: no arc goes there, so it waits
        Assert.Single(store.State.Sketching!.Clicks);
        await Click(store, 30, 10);
        var text = Text(store.State);
        Assert.Contains("arc arc1 (20, 10) (20, 0) (30, 10)", text);
        Assert.Contains("coincident a.end arc1.start", text);
        Assert.Contains("tangent a arc1", text);
        Assert.Equal("arc1.end", Assert.Single(store.State.Sketching!.Clicks).Reference); // carrying on from its end

        // On from there, turning right this time: the clockwise arc, written as the counter-clockwise one from its far
        // end, joined at its end.
        await Click(store, 40, 20);
        text = Text(store.State);
        Assert.Contains("arc arc2 (40, 10) (40, 20) (30, 10)", text);
        Assert.Contains("coincident arc1.end arc2.end", text);
        Assert.Contains("tangent arc1 arc2", text);

        // It solves as drawn: nothing in conflict, nothing flipped.
        var view = View(store.State);
        Assert.DoesNotContain("Not solved", view.State, StringComparison.Ordinal);
        Assert.DoesNotContain(view.Constraints, c => c.Kind is SketchMark.Conflict or SketchMark.Warning);
        Assert.Equal(new Point2D(30, 10), view.Solution.Position("arc1.end"));
    }

    [AvaloniaFact]
    public async Task The_tangent_arc_tool_is_on_the_bar_and_Shift_A_and_its_preview_follows_the_pointer()
    {
        var view = await Sketching(OneLine);
        var window = (Window)TopLevel.GetTopLevel(view)!;
        window.KeyPress(Key.A, RawInputModifiers.Shift, PhysicalKey.A, "A"); // Onshape's (the common core's; it was T)
        await Settle(view);
        Assert.Equal(SketchTool.TangentArc, view.Store.State.Sketching!.Tool);
        Assert.True(Find<ToggleButton>(view, "SketchTangentArc").IsChecked);
        Assert.Contains("end of a line", Find<TextBlock>(view, "SketchHint").Text);

        Click(view, Screen(view, 20, 0));
        await Settle(view);
        var (strokes, _) = SketchCommands.Preview(view.Store.State, new Point2D(30, 10), 0.5, snapping: true);
        Assert.InRange(strokes.Count, 8, 40); // the quarter circle to come
        Assert.All(strokes, s => Assert.Equal(10, Vector3.Distance(s.From, new Vector3(20, 10, 0)), 3));

        Click(view, Screen(view, 30, 10));
        await Settle(view);
        Assert.Contains("tangent a arc1", Text(view.Store.State));
    }

    // ----- 3. A line's end selected by itself

    [Fact]
    public async Task Near_a_lines_end_a_click_selects_the_end_and_it_can_be_constrained_by_itself()
    {
        var store = await StoreSketching(Rectangle("length left = 20 mm")); // its height free
        await Click(store, 40.3, 20.2); // near the top right corner: right.end and top.start meet there
        var corner = Assert.Single(store.State.Sketching!.Selected);
        Assert.Contains(corner, new[] { "right.end", "top.start" });
        var offers = SketchCommands.Offers(store.State).Select(o => o.Id).ToList();
        Assert.Contains("fix", offers);
        Assert.DoesNotContain("construction", offers); // that's for whole lines
        // Drawn selected: a small square round the corner, in the selection's colour.
        Assert.Contains(View(store.State).Lines, l => l.Kind == SketchMark.Selected && Vector3.Distance(l.From, new Vector3(40, 20, 0)) < 2);

        // With the bottom's start added, a distance between the two points: the height is held again.
        await Click(store, 0.2, -0.3, adding: true);
        Assert.Equal(2, store.State.Sketching!.Selected.Count);
        Assert.Contains("distance", SketchCommands.Offers(store.State).Select(o => o.Id));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "distance"));
        await store.Settle();
        Assert.Contains($"distance {corner} ", Text(store.State));
        Assert.Equal("Fully constrained.", View(store.State).State);

        // In the middle of the line, the line.
        await Click(store, 20, 0.2);
        Assert.Equal(["bottom"], store.State.Sketching!.Selected);
    }

    [Fact]
    public async Task Deleting_a_selected_end_deletes_its_line()
    {
        var store = await StoreSketching(Rectangle());
        await Click(store, 40.2, -0.2);
        var end = Assert.Single(store.State.Sketching!.Selected);
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "delete"));
        await store.Settle();
        Assert.DoesNotContain($"line {end.Split('.')[0]} ", Text(store.State));
    }

    [AvaloniaFact]
    public async Task Clicking_in_the_view_near_a_corner_selects_the_corner_and_its_toolbar_offers_fix()
    {
        var view = await Sketching(Rectangle());
        Click(view, Screen(view, 40, 0) + new Vector2(3, -2)); // three pixels off the corner
        await Settle(view);
        Assert.Contains(Assert.Single(view.Store.State.Sketching!.Selected), new[] { "bottom.end", "right.start" });
        Assert.NotNull(view.Model.Session.ToolbarLayout());
        Assert.Contains(SketchCommands.Offers(view.Store.State), o => o.Id == "fix");
    }

    // ----- 4. The faces keeping up with a drag

    [AvaloniaFact]
    public async Task While_a_corner_is_dragged_the_faces_follow_before_it_is_let_go()
    {
        var view = await Sketching(Rectangle("length bottom = 40 mm")); // its width free
        var session = view.Model.Session;
        Assert.Equal(40, session.Scene.Bounds.Max.X, 3);

        var corner = Screen(view, 40, 0);
        var to = Screen(view, 60, 0);
        session.PointerDown(corner.X, corner.Y, Viewer.PointerButton.Left);
        session.PointerMove((corner.X + to.X) / 2, corner.Y);
        session.PointerMove(to.X, to.Y);
        await Settle(view); // the step, then its faces, worked out off the UI thread

        // Still held, the sketch's faces are already 60 wide, not the node's 40.
        Assert.Contains("(40, 0)", Text(view.Store.State)); // nothing written yet
        Assert.Equal(60, session.Scene.Bounds.Max.X, 1);
        Assert.Equal(20, session.Scene.Bounds.Max.Y, 3);

        session.PointerUp(to.X, to.Y, Viewer.PointerButton.Left, Viewer.Modifiers.None);
        await Settle(view);
        Assert.Equal(60, session.Scene.Bounds.Max.X, 1);
        Assert.Equal(60 * 20, ((SketchValue)view.Store.State.ResultOf(view.Store.State.Graph.Nodes[0].Id)!).Sketch.Area, 0);
    }

    [Fact]
    public async Task The_faces_a_drag_shows_are_the_nodes_own_from_the_same_solution()
    {
        var store = await StoreSketching(Rectangle("length bottom = 40 mm"));
        var grab = SketchCommands.Grab(store.State, new Point2D(40, 0), tolerance: 1)!;
        grab = SketchCommands.DragTo(grab, new Point2D(55, 0));
        Assert.True(Core.Sketching.ConstrainedSketches.Faces(grab.Drawing, grab.Solution).TryGetValue(out var faces));
        Assert.Equal(55 * 20, faces.Area, 6);
    }

    // ----- 5. The notes drawn sharp

    [AvaloniaFact]
    public void A_note_is_drawn_on_whole_pixels_at_its_size_with_the_apps_small_text()
    {
        foreach (var scale in new[] { 1.0, 1.25, 2.0 })
        {
            foreach (var text in new[] { "H", "40", "width 40" })
            {
                // Its pill on whole pixels wherever its point falls, and its texture's cell exactly the pill's size.
                var rect = NoteLayout.Rect(new Vector2(101.37f, 57.81f), text, scale);
                Assert.Equal(Math.Round(rect.X), rect.X);
                Assert.Equal(Math.Round(rect.Y), rect.Y);
                var (w, h) = NoteLayout.Size(text, scale);
                Assert.Equal((w, h), ((int)rect.Width, (int)rect.Height));

                // The text drawn at the app's small size, not shrunk from a bigger cell: about a capital's height.
                var (rgba, width, height) = AvaloniaLabels.Draw([text], w, h, NoteLayout.TextSize * scale);
                Assert.Equal((w, h), (width, height));
                var ink = Enumerable.Range(0, height).Count(y => Enumerable.Range(0, width).Any(x => rgba[(y * width + x) * 4 + 3] > 64));
                Assert.InRange(ink, (int)(6 * scale), (int)Math.Ceiling(12 * scale));
            }
        }
    }

    // ----- Helpers for the commands on their own

    private static async Task<PumpedStore> StoreSketching(string drawing)
    {
        var store = new PumpedStore();
        var node = Core.Sketching.SketchNodes.Create(drawing);
        store.Dispatch(_ => Commands.Opened(Graph.Of(node), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        await store.Settle();
        return store;
    }

    private static async Task Click(PumpedStore store, double x, double y, bool adding = false)
    {
        store.Dispatch(s => SketchCommands.Click(s, new Point2D(x, y), tolerance: 1, snapping: true, adding));
        await store.Settle();
    }
}
