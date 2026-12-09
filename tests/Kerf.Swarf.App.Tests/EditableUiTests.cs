using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using Kerf.Topology;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Make editable in the app (C28): reached by the palette, the node's menu and the inspector, all one command of the one
/// shape; the drawing made a sketch in its place, what used it using the sketch, said to no longer follow its file, one undo
/// step; and refused, saying why, where a sketch can't be the same drawing. A fresh window each case, headless.
/// </summary>
public sealed class EditableUiTests
{
    private readonly FakeFiles _files = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), _files);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    // Until the store and the view are idle and the condition holds (the work is off the UI thread, so it is waited for).
    private static async Task Until(MainView view, Func<bool> done, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (true)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, Token);
            Dispatcher.UIThread.RunJobs();
            if (view.Store.Idle.IsCompleted && view.Model.Shown.IsCompleted && done())
            {
                return;
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"The app didn't settle: {what}.");
            }
        }
    }

    private static T Find<T>(Avalonia.Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name && c.IsEffectivelyVisible)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static string Svg(string body) =>
        $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100mm\" height=\"100mm\" viewBox=\"0 0 100 100\">{body}</svg>";

    // A drawing imported, and an Extrude of it after it, the drawing selected: as a maker would have it.
    private async Task<(Window Window, MainView View, NodeId Drawing, NodeId Extrude)> Imported(string name, string svg)
    {
        var (window, view) = Open();
        _files.ToImport = (name, null, Encoding.UTF8.GetBytes(svg));
        await view.ImportAsync();
        await Until(view, () => view.Store.State.Graph.Nodes.Count == 1 && view.Store.State.ResultOf(view.Store.State.Graph.Nodes[0].Id) is not null, "the import");
        var drawing = view.Store.State.Graph.Nodes[0].Id;
        var extrude = Node.Create("op.extrude", 1, ("profile", new NodeReference(drawing)), ("distance", new Literal(new NumberValue(5, Dimension.Length))));
        view.Store.Dispatch(s => Commands.Edit(s, s.Graph.Append(extrude), drawing));
        await Until(view, () => view.Store.State.ResultOf(extrude.Id) is not null, "the extrusion");
        return (window, view, drawing, extrude.Id);
    }

    private static string Told(MainView view) =>
        view.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "ToldText" && t.IsEffectivelyVisible)?.Text ?? "";

    [AvaloniaFact]
    public async Task The_inspectors_button_makes_the_drawing_a_sketch_in_its_place_said_and_undone_in_one_step()
    {
        var (window, view, drawing, extrude) = await Imported("blob.svg", Svg("<path d=\"M10 10 C 20 0 40 0 50 10 Q 60 30 50 50 L 10 50 Z\"/>"));
        var volume = Assert.IsType<PartValue>(view.Store.State.ResultOf(extrude)).Part.Volume;
        var edits = view.Store.State.History.Undo.Count;
        var button = Find<Button>(view, "MakeEditable");
        Assert.Equal(Editable.Command, button.Content);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(view, () => view.Store.State.Graph.Find(drawing)?.Node.Operation == Flow.Sketch && view.Store.State.ResultOf(extrude) is not null, "the sketch");

        var s = view.Store.State;
        Assert.Equal(edits + 1, s.History.Undo.Count);
        Assert.Equal("blob", s.Graph.Find(drawing)!.Node.Name);
        Assert.Equal(volume, Assert.IsType<PartValue>(s.ResultOf(extrude)).Part.Volume, 6);
        // Said, in words, and kept with the step in the undo history.
        Assert.Contains("Made blob editable: it is a sketch now, of 2 lines and 2 splines", Told(view), StringComparison.Ordinal);
        Assert.Contains("It no longer follows blob.svg, and blob.svg is no longer kept in the document", Told(view), StringComparison.Ordinal);
        Assert.Contains("no longer follows blob.svg", s.Told!.Said, StringComparison.Ordinal);
        // The inspector now shows a sketch, with no file and no Make editable.
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(), b => b.Name == "MakeEditable" && b.IsEffectivelyVisible);

        view.Store.Dispatch(Commands.Undo);
        await Until(view, () => view.Store.State.Graph.Find(drawing)?.Node.Operation == BuiltIn.ImportDrawingId, "the undo");
        Assert.Equal(edits, view.Store.State.History.Undo.Count);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_palette_and_the_node_menu_offer_it_as_one_command_and_say_why_not_elsewhere()
    {
        var (window, view, drawing, extrude) = await Imported("square.svg", Svg("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/>"));
        var item = view.PaletteCommands().Single(i => i.Title == Editable.Command);
        Assert.Null(item.Unavailable);
        var entry = view.NodeMenuEntries().Single(e => e.Title == Editable.Command);
        Assert.Null(entry.Unavailable);

        // On the Extrude: not in its menu, and the palette says why.
        view.Store.Dispatch(s => s with { Selected = extrude });
        await Until(view, () => true, "the selection");
        Assert.DoesNotContain(view.NodeMenuEntries(), e => e.Title == Editable.Command);
        Assert.Contains("isn't an imported drawing", view.PaletteCommands().Single(i => i.Title == Editable.Command).Unavailable, StringComparison.Ordinal);

        // From the menu, on the drawing: the same command, made.
        view.Store.Dispatch(s => s with { Selected = drawing });
        await Until(view, () => true, "the selection");
        view.NodeMenuEntries().Single(e => e.Title == Editable.Command).Invoke(_ => { });
        await Until(view, () => view.Store.State.Graph.Find(drawing)?.Node.Operation == Flow.Sketch, "the sketch");
        var kinds = Core.Sketching.SketchNodes.NodesOf(view.Store.State.Graph.Find(drawing)!.Node).GroupBy(n => n.Operation).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(4, kinds["geometry.line"]);
        Assert.Equal(4, kinds["constraint.coincident"]);
        Assert.Equal(2, kinds["constraint.horizontal"]);
        Assert.Equal(2, kinds["constraint.vertical"]);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_drawing_with_an_elliptical_arc_is_refused_saying_which_and_nothing_changes()
    {
        var (window, view, drawing, _) = await Imported("oval.svg", Svg("<path d=\"M10 50 A 20 10 0 0 1 50 50 Z\"/>"));
        var graph = view.Store.State.Graph;
        var said = new List<string>();
        view.Store.Refused += said.Add;
        view.PaletteCommands().Single(i => i.Title == Editable.Command).Invoke(_ => { });
        await Until(view, () => said.Count > 0, "the refusal");
        Assert.Contains("can't be made editable", said[0], StringComparison.Ordinal);
        Assert.Contains("an elliptical arc", said[0], StringComparison.Ordinal);
        Assert.Contains("(swarf.editable-inexact)", said[0], StringComparison.Ordinal);
        Assert.Same(graph, view.Store.State.Graph);
        Assert.Equal(BuiltIn.ImportDrawingId, view.Store.State.Graph.Find(drawing)!.Node.Operation);
        window.Close();
    }

    // A 60 × 40 plate with two 4 mm holes, as a DXF: a closed LWPOLYLINE and two CIRCLEs.
    private static string PlateWithTwoHoles()
    {
        static string P(double x, double y) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"10\r\n{x}\r\n20\r\n{y}\r\n");
        static string Circle(double x, double y, double r) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"0\r\nCIRCLE\r\n10\r\n{x}\r\n20\r\n{y}\r\n40\r\n{r}\r\n");
        var outline = "0\r\nLWPOLYLINE\r\n90\r\n4\r\n70\r\n1\r\n" + P(0, 0) + P(60, 0) + P(60, 40) + P(0, 40);
        return "0\r\nSECTION\r\n2\r\nHEADER\r\n9\r\n$INSUNITS\r\n70\r\n4\r\n0\r\nENDSEC\r\n0\r\nSECTION\r\n2\r\nENTITIES\r\n" +
               outline + Circle(15, 20, 4) + Circle(45, 20, 4) + "0\r\nENDSEC\r\n0\r\nEOF\r\n";
    }

    // A 5 mm plate and holes, as Kerf makes them: what the extrusion should be.
    private static Kerf.Topology.Shape Plate(params (double X, double Y)[] holes)
    {
        Kerf.Topology.Shape plate = global::Kerf.Construction.Primitives.Box(60, 40, 5).Value.Shape;
        foreach (var (x, y) in holes)
        {
            plate = plate - (Solid)global::Kerf.Construction.Primitives.Cylinder(4, 5).Value.Shape.Moved(Placement.Translation(new Kerf.Geometry.Vector3D(x, y, 0)));
        }

        return plate;
    }

    // How much of one solid isn't in the other, either way.
    private static double Apart(Part a, Kerf.Topology.Shape b) =>
        a.Subtract(b).Value.Volume + new Part(b).Subtract(a).Value.Volume;

    // A DXF imported, an Extrude of it, and Make editable from the inspector: the window, the view, the sketch and the extrusion.
    private async Task<(Window Window, MainView View, NodeId Sketch, NodeId Extrude)> MadeEditable(string name, string dxf)
    {
        var (window, view) = Open();
        _files.ToImport = (name, null, Encoding.ASCII.GetBytes(dxf));
        await view.ImportAsync();
        await Until(view, () => view.Store.State.Graph.Nodes.Count == 1 && view.Store.State.ResultOf(view.Store.State.Graph.Nodes[0].Id) is not null, "the import");
        var drawing = view.Store.State.Graph.Nodes[0].Id;
        var extrude = Node.Create("op.extrude", 1, ("profile", new NodeReference(drawing)), ("distance", new Literal(new NumberValue(5, Dimension.Length))));
        view.Store.Dispatch(s => Commands.Edit(s, s.Graph.Append(extrude), drawing));
        await Until(view, () => view.Store.State.ResultOf(extrude.Id) is not null, "the extrusion");
        Find<Button>(view, "MakeEditable").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(view, () => view.Store.State.Graph.Find(drawing)?.Node.Operation == Flow.Sketch && view.Store.State.ResultOf(extrude.Id) is not null, "the sketch");
        return (window, view, drawing, extrude.Id);
    }

    // A point of the sketch grabbed in sketch mode, dragged in steps to where it goes, let go, and sketch mode left.
    private static async Task Drag(MainView view, NodeId sketch, NodeId extrude, Kerf.Geometry.Point2D from, Kerf.Geometry.Point2D to)
    {
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch));
        await Until(view, () => view.Store.State.Sketching is not null, "sketch mode");
        var grab = Assert.IsType<SketchGrab>(SketchCommands.Grab(view.Store.State, from, tolerance: 0.5));
        for (var i = 1; i <= 4; i++)
        {
            grab = SketchCommands.DragTo(grab, new Kerf.Geometry.Point2D(from.X + ((to.X - from.X) * i / 4), from.Y + ((to.Y - from.Y) * i / 4)));
        }

        view.Store.Dispatch(s => SketchCommands.Drop(s, grab));
        view.Store.Dispatch(SketchCommands.Exit);
        await Until(view, () => view.Store.State.Sketching is null && view.Store.State.ResultOf(extrude) is not null, "the drop");
    }

    private static string Circle(double x, double y, double r) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"0\r\nCIRCLE\r\n10\r\n{x}\r\n20\r\n{y}\r\n40\r\n{r}\r\n");

    private static string Lw(params (double X, double Y)[] points) =>
        "0\r\nLWPOLYLINE\r\n90\r\n" + points.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\r\n70\r\n1\r\n" +
        string.Concat(points.Select(p => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"10\r\n{p.X}\r\n20\r\n{p.Y}\r\n")));

    private static string DxfOf(string entities) =>
        "0\r\nSECTION\r\n2\r\nHEADER\r\n9\r\n$INSUNITS\r\n70\r\n4\r\n0\r\nENDSEC\r\n0\r\nSECTION\r\n2\r\nENTITIES\r\n" + entities + "0\r\nENDSEC\r\n0\r\nEOF\r\n";

    [AvaloniaFact]
    public async Task A_hole_dragged_level_with_another_plates_hole_leaves_both_plates_whole()
    {
        // The review's B2: two plates, each with a Ø6 hole; the right one dragged down level with the left. Every closed path
        // decides from loops and regions, so neither plate goes.
        var (window, view, sketch, extrude) = await MadeEditable("two.dxf",
            DxfOf(Lw((0, 0), (40, 0), (40, 20), (0, 20)) + Circle(10, 10, 3) + Lw((60, 0), (100, 0), (100, 20), (60, 20)) + Circle(80, 13, 3)));
        await Drag(view, sketch, extrude, new Kerf.Geometry.Point2D(80, 13), new Kerf.Geometry.Point2D(80, 10));
        var part = Assert.IsType<PartValue>(view.Store.State.ResultOf(extrude)).Part;
        Assert.Equal(2 * ((800 - (9 * Math.PI)) * 5), part.Volume, 4);
        Assert.Equal(2, part.Solids().Count);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_side_two_squares_share_is_one_line_and_dragging_it_moves_both_faces()
    {
        // The review's B1 and N4: two DXF squares sharing a side come in by Every region, the side drawn once, so dragging it
        // 3 mm right widens one face and narrows the other, and nothing comes apart.
        var (window, view, sketch, extrude) = await MadeEditable("share.dxf",
            DxfOf(Lw((0, 0), (20, 0), (20, 20), (0, 20)) + Lw((20, 0), (40, 0), (40, 20), (20, 20))));
        Assert.False(Core.Sketching.SketchNodes.EveryClosedPath(view.Store.State.Graph.Find(sketch)!.Node));
        await Drag(view, sketch, extrude, new Kerf.Geometry.Point2D(20, 10), new Kerf.Geometry.Point2D(23, 10));
        var faces = ((SketchValue)view.Store.State.ResultOf(sketch)!).Sketch.Faces().Select(f => f.Area).Order().ToList();
        Assert.Equal(2, faces.Count);
        Assert.Equal(340, faces[0], 6);
        Assert.Equal(460, faces[1], 6);
        Assert.Equal(800 * 5, Assert.IsType<PartValue>(view.Store.State.ResultOf(extrude)).Part.Volume, 4);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Letting_go_of_a_hole_rounds_only_where_it_moved_never_its_radius()
    {
        // The review's N3: a hole of radius 4.123456789 dragged by its centre keeps its radius to the last digit; its centre,
        // moved, is written to the thousandth.
        var (window, view, sketch, extrude) = await MadeEditable("hole.dxf", DxfOf(Lw((0, 0), (40, 0), (40, 40), (0, 40)) + Circle(20, 20, 4.123456789)));
        await Drag(view, sketch, extrude, new Kerf.Geometry.Point2D(20, 20), new Kerf.Geometry.Point2D(21.2345, 21.2345));
        var circle = Core.Sketching.SketchNodes.NodesOf(view.Store.State.Graph.Find(sketch)!.Node).Single(n => n.Operation == "geometry.circle");
        Assert.Equal(4.123456789, ((NumberValue)((Literal)circle.Arguments["radius"]).Value).Number);
        var centre = (VectorValue)((Literal)circle.Arguments["center"]).Value;
        foreach (var c in new[] { centre.X, centre.Y })
        {
            Assert.True(Math.Abs(c - 21.2345) <= 6e-4 && c == Math.Round(c, 3), $"{c}");
        }
        window.Close();
    }

    [AvaloniaFact]
    public async Task Letting_go_of_a_corner_writes_its_two_ends_as_one_point_so_the_result_is_the_preview()
    {
        // The second review: a corner dragged and let go was written as its two lines' ends, each rounded on its own, and
        // the faces after differed from the preview's. Joined ends are written as one point, to the thousandth.
        var (window, view, sketch, extrude) = await MadeEditable("corner.dxf", DxfOf(Lw((0, 0), (40, 0), (40, 20), (0, 20)) + Circle(10, 10, 3)));
        Assert.True(Core.Sketching.SketchNodes.EveryClosedPath(view.Store.State.Graph.Find(sketch)!.Node));
        await Drag(view, sketch, extrude, new Kerf.Geometry.Point2D(40, 20), new Kerf.Geometry.Point2D(43.2104951, 22.3455049));
        var lines = Core.Sketching.SketchNodes.NodesOf(view.Store.State.Graph.Find(sketch)!.Node).Where(n => n.Operation == "geometry.line")
                        .Select(n => (Start: (VectorValue)((Literal)n.Arguments["start"]).Value, End: (VectorValue)((Literal)n.Arguments["end"]).Value)).ToList();
        // The outline's sides held level and upright move the corners next to the one dragged too: at every corner, the two
        // ends there are one point, exactly, and each moved one is written to the thousandth.
        Assert.Equal(4, lines.Count);
        foreach (var corner in lines.SelectMany(l => new[] { l.Start, l.End }).GroupBy(v => (Math.Round(v.X, 2), Math.Round(v.Y, 2))))
        {
            Assert.Equal(2, corner.Count());
            Assert.Equal(corner.First(), corner.Last());
            var (cx, cy) = (corner.First().X, corner.First().Y);
            Assert.True(cx == Math.Round(cx, 3) && cy == Math.Round(cy, 3), $"({cx}, {cy})");
        }

        Assert.Contains(lines.SelectMany(l => new[] { l.Start, l.End }), v => Math.Abs(v.X - 43.2105) < 1e-3 && Math.Abs(v.Y - 22.3455) < 1e-3);
        var face = Assert.Single(((SketchValue)view.Store.State.ResultOf(sketch)!).Sketch.Faces());
        // The outline by its lines' starts (shoelace), less the hole.
        var area = (0.5 * Math.Abs(lines.Select((l, i) => (l.Start.X * lines[(i + 1) % 4].Start.Y) - (lines[(i + 1) % 4].Start.X * l.Start.Y)).Sum())) - (9 * Math.PI);
        Assert.Equal(area, face.Area, 6);
        Assert.Equal(area * 5, Assert.IsType<PartValue>(view.Store.State.ResultOf(extrude)).Part.Volume, 4);
        window.Close();
    }

    // A point dragged as Drag does, and the faces the view shows of the last step (its preview) compared with the result's
    // once let go: as many faces, the same area, and the extrusion of them 5 mm deep.
    private static async Task DragAsPreviewed(MainView view, NodeId sketch, NodeId extrude, Kerf.Geometry.Point2D from, Kerf.Geometry.Point2D to)
    {
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch));
        await Until(view, () => view.Store.State.Sketching is not null, "sketch mode");
        var grab = Assert.IsType<SketchGrab>(SketchCommands.Grab(view.Store.State, from, tolerance: 0.5));
        for (var i = 1; i <= 4; i++)
        {
            grab = SketchCommands.DragTo(grab, new Kerf.Geometry.Point2D(from.X + ((to.X - from.X) * i / 4), from.Y + ((to.Y - from.Y) * i / 4)));
        }

        var everyClosedPath = Core.Sketching.SketchNodes.EveryClosedPath(view.Store.State.Graph.Find(sketch)!.Node);
        var preview = Core.Sketching.ConstrainedSketches.Faces(grab.Drawing, grab.Solution, everyClosedPath).Value;
        view.Store.Dispatch(s => SketchCommands.Drop(s, grab));
        view.Store.Dispatch(SketchCommands.Exit);
        await Until(view, () => view.Store.State.Sketching is null && view.Store.State.ResultOf(extrude) is not null, "the drop");
        var result = Assert.IsType<SketchValue>(view.Store.State.ResultOf(sketch));
        Assert.DoesNotContain(result.Warnings, w => w.Code == "swarf.sketch-curves-cross");
        Assert.Equal(preview.Faces().Count, result.Sketch.Faces().Count);
        // Letting go writes what moved to the thousandth, so the area may differ by what that rounding moves (up to
        // 0.0005 mm along some tens of millimetres of outline), never more.
        Assert.Equal(preview.Area, result.Sketch.Area, tolerance: 0.1);
        Assert.Equal(preview.Area * 5, Assert.IsType<PartValue>(view.Store.State.ResultOf(extrude)).Part.Volume, tolerance: 0.5);
        // Every arc as written has both its ends on its circle: the defect itself (radii 5.5085 and 5.5087).
        foreach (var arc in Core.Sketching.SketchNodes.NodesOf(view.Store.State.Graph.Find(sketch)!.Node).Where(n => n.Operation == "geometry.arc"))
        {
            static double Apart(VectorValue a, VectorValue b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));
            var (c, s0, e0) = ((VectorValue)((Literal)arc.Arguments["center"]).Value, (VectorValue)((Literal)arc.Arguments["start"]).Value, (VectorValue)((Literal)arc.Arguments["end"]).Value);
            Assert.True(Math.Abs(Apart(c, s0) - Apart(c, e0)) <= 1e-9, $"an arc's radii {Apart(c, s0)} and {Apart(c, e0)}");
        }
    }

    // An 80 × 40 plate with corners rounded 5 mm, as one closed LWPOLYLINE with bulges (a quarter circle each).
    private static string RoundedPlate()
    {
        const double q = 0.41421356237309503; // tan(22.5°)
        (double X, double Y, double B)[] points = [(5, 0, 0), (75, 0, q), (80, 5, 0), (80, 35, q), (75, 40, 0), (5, 40, q), (0, 35, 0), (0, 5, q)];
        return DxfOf("0\r\nLWPOLYLINE\r\n90\r\n8\r\n70\r\n1\r\n" + string.Concat(points.Select(p =>
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"10\r\n{p.X}\r\n20\r\n{p.Y}\r\n42\r\n{p.B:R}\r\n"))));
    }

    [AvaloniaFact]
    public async Task Dragging_a_line_end_joined_to_a_corner_arc_gives_the_preview_when_let_go()
    {
        // The review's fourth round: the arc's centre was rounded on its own, its ends left its circle, and the result was
        // two faces with curves crossing where the preview was one.
        var (window, view, sketch, extrude) = await MadeEditable("rounded.dxf", RoundedPlate());
        await DragAsPreviewed(view, sketch, extrude, new Kerf.Geometry.Point2D(75, 0), new Kerf.Geometry.Point2D(78.3456789, 0));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Dragging_a_corner_arcs_own_end_gives_the_preview_when_let_go()
    {
        var (window, view, sketch, extrude) = await MadeEditable("rounded.dxf", RoundedPlate());
        await DragAsPreviewed(view, sketch, extrude, new Kerf.Geometry.Point2D(80, 5), new Kerf.Geometry.Point2D(81.2345678, 7.3456789));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Dragging_an_arc_held_tangent_to_its_lines_gives_the_preview_when_let_go()
    {
        // Drawn by hand: a slot of two lines and two arcs, each arc tangent to both lines, its ends joined to theirs.
        var (window, view) = Open();
        var node = Core.Sketching.SketchNodes.Create(string.Join('\n',
            "line a (10, 0) (40, 0)", "arc r (40, 10) (40, 0) (40, 20)", "line b (40, 20) (10, 20)", "arc l (10, 10) (10, 20) (10, 0)",
            "coincident a.end r.start", "coincident r.end b.start", "coincident b.end l.start", "coincident l.end a.start",
            "tangent a r", "tangent r b", "tangent b l", "tangent l a"));
        var extrude = Node.Create("op.extrude", 1, ("profile", new NodeReference(node.Id)), ("distance", new Literal(new NumberValue(5, Dimension.Length))));
        view.Store.Dispatch(_ => Commands.Opened(Core.Graphs.Graph.Of(node, extrude), "slot.swarf"));
        await Until(view, () => view.Store.State.ResultOf(extrude.Id) is PartValue, "the slot");
        await DragAsPreviewed(view, node.Id, extrude.Id, new Kerf.Geometry.Point2D(40, 20), new Kerf.Geometry.Point2D(43.2107, 23.4561));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Import_a_DXF_plate_make_it_editable_drag_a_hole_and_the_plate_has_its_hole_there_and_nothing_else_moved()
    {
        // The simple case (the owner's): import a DXF, Make editable, drag a hole.
        var (window, view) = Open();
        _files.ToImport = ("plate.dxf", null, Encoding.ASCII.GetBytes(PlateWithTwoHoles()));
        await view.ImportAsync();
        await Until(view, () => view.Store.State.Graph.Nodes.Count == 1 && view.Store.State.ResultOf(view.Store.State.Graph.Nodes[0].Id) is not null, "the import");
        var drawing = view.Store.State.Graph.Nodes[0].Id;
        var extrude = Node.Create("op.extrude", 1, ("profile", new NodeReference(drawing)), ("distance", new Literal(new NumberValue(5, Dimension.Length))));
        view.Store.Dispatch(s => Commands.Edit(s, s.Graph.Append(extrude), drawing));
        await Until(view, () => view.Store.State.ResultOf(extrude.Id) is not null, "the extrusion");
        var before = Assert.IsType<PartValue>(view.Store.State.ResultOf(extrude.Id)).Part;
        Assert.True(Apart(before, Plate((15, 20), (45, 20))) < 1e-6);

        Find<Button>(view, "MakeEditable").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(view, () => view.Store.State.Graph.Find(drawing)?.Node.Operation == Flow.Sketch && view.Store.State.ResultOf(extrude.Id) is not null, "the sketch");
        var made = Assert.IsType<PartValue>(view.Store.State.ResultOf(extrude.Id)).Part;
        Assert.True(Apart(made, Plate((15, 20), (45, 20))) < 1e-6, "Make editable changed the plate");
        var sketch = view.Store.State.Graph.Find(drawing)!.Node;
        var other = Core.Sketching.SketchNodes.NodesOf(sketch).Where(n => n.Operation != "geometry.circle" || n.Arguments["center"] is not Literal { Value: VectorValue { X: 15 } }).ToList();

        // In sketch mode, the left hole's centre grabbed and dragged 5 mm right and 5 mm up, then let go.
        view.Store.Dispatch(s => SketchCommands.Enter(s, drawing));
        await Until(view, () => view.Store.State.Sketching is not null, "sketch mode");
        var grab = Assert.IsType<SketchGrab>(SketchCommands.Grab(view.Store.State, new Kerf.Geometry.Point2D(15.1, 20.1), tolerance: 1));
        Assert.Single(grab.Points);
        foreach (var (x, y) in new[] { (16.0, 21.0), (18.0, 23.0), (20.0, 25.0) })
        {
            grab = SketchCommands.DragTo(grab, new Kerf.Geometry.Point2D(x + 0.1, y + 0.1));
        }

        view.Store.Dispatch(s => SketchCommands.Drop(s, grab));
        view.Store.Dispatch(SketchCommands.Exit);
        await Until(view, () => view.Store.State.Sketching is null && view.Store.State.ResultOf(extrude.Id) is PartValue, "the drop");

        // The plate has its hole where it was dragged, the other hole and the outline where they were.
        var dragged = Assert.IsType<PartValue>(view.Store.State.ResultOf(extrude.Id)).Part;
        Assert.True(Apart(dragged, Plate((20, 25), (45, 20))) < 1e-6, $"{Apart(dragged, Plate((20, 25), (45, 20)))} mm³ is not where it should be");
        // Nothing of the sketch but that circle changed, to the last bit.
        var now = Core.Sketching.SketchNodes.NodesOf(view.Store.State.Graph.Find(drawing)!.Node);
        foreach (var node in other)
        {
            Assert.Equal(node, now.Single(n => n.Id == node.Id));
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task A_sketch_drawn_by_hand_has_Faces_from_under_More_options_named_for_assistive_technology()
    {
        // A rectangle with a circle in it: two faces by Every region, as a sketch always was; a plate with a hole by Every
        // closed path, chosen in the inspector.
        var (window, view) = Open();
        var sketch = Core.Sketching.SketchNodes.Create(string.Join('\n',
            "line bottom (0, 0) (40, 0)", "line right (40, 0) (40, 20)", "line top (40, 20) (0, 20)", "line left (0, 20) (0, 0)",
            "coincident bottom.end right.start", "coincident right.end top.start", "coincident top.end left.start", "coincident left.end bottom.start",
            "circle hole (20, 10) 5"));
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(sketch), "plate.swarf"));
        view.Store.Dispatch(s => s with { Selected = sketch.Id });
        await Until(view, () => view.Store.State.ResultOf(sketch.Id) is SketchValue, "the sketch");
        Assert.Equal(2, ((SketchValue)view.Store.State.ResultOf(sketch.Id)!).Sketch.Faces().Count);

        var more = view.GetVisualDescendants().OfType<Expander>().First(e => e.Name == "MoreOptions" && e.IsEffectivelyVisible);
        more.IsExpanded = true;
        await Until(view, () => true, "More options");
        var box = view.GetVisualDescendants().OfType<ComboBox>().First(c => c.Name == "Edit.faces");
        Assert.Equal("Faces from", Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(box).GetName());

        box.SelectedIndex = box.Items.Cast<object>().Select((o, i) => (o, i)).Single(x => x.o.ToString()!.Contains("Every closed path", StringComparison.Ordinal)).i;
        await Until(view, () => view.Store.State.ResultOf(sketch.Id) is SketchValue v && v.Sketch.Faces().Count == 1, "Every closed path");
        Assert.True(Core.Sketching.SketchNodes.EveryClosedPath(view.Store.State.Graph.Find(sketch.Id)!.Node));
        Assert.Equal(800 - (25 * Math.PI), ((SketchValue)view.Store.State.ResultOf(sketch.Id)!).Sketch.Area, 6);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_inspectors_button_is_named_for_assistive_technology_and_says_what_it_does()
    {
        var (window, view, _, _) = await Imported("square.svg", Svg("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/>"));
        var button = Find<Button>(view, "MakeEditable");
        var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(button);
        Assert.Equal(Editable.Command, peer.GetName());
        Assert.Equal(Editable.Description, Avalonia.Automation.AutomationProperties.GetHelpText(button));
        window.Close();
    }
}
