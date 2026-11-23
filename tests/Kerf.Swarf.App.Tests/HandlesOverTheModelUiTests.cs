using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The guard on C17's one rule for a handle shown without being asked for (the triad's second review, 23 November 2026):
/// drawn whole; over the model it takes a press only on its own drawn pixels, over empty space with the usual reach. At
/// every sampled pixel a click would pick something at, a handle taken there must be drawn there (asked of the code that
/// draws it, <see cref="ViewerSession.GripDrawnAt"/>); and, the converse, every pixel a legible handle is drawn on is
/// taken. Swept over views from above and below, at 19°, 20° and 21° either side of the 20° of legibility, square on and
/// slanting, at three zooms, every twelfth pixel; the converse every third pixel round each handle in six of the views.
/// Every handle kind shown by default has its case, and none is left out.
/// </summary>
public sealed class HandlesOverTheModelUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Degrees(double x) => new(new NumberValue(x, Dimension.Angle));

    private static NodeReference Ref(Node n) => new(n.Id);

    private static Node N(string op, params (string, Argument)[] a) => Node.Create(op, Registry.Default.Find(op)!.Version, a);

    private static Node Box(string name, double l, double w, double h) => N("part.box", ("length", Mm(l)), ("width", Mm(w)), ("height", Mm(h))).WithName(name);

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
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || !view.Model.HandlePreview.IsCompleted);
    }

    // Each case: the graph, the node selected (its handles shown without being asked for).
    private static (Graph Graph, NodeId Selected) Case(string name)
    {
        switch (name)
        {
            case "a Box's sizes":
            {
                var box = Box("plate", 40, 20, 10);
                return (Graph.Of(box), box.Id);
            }

            case "an Extrude's Distance":
            {
                var sketch = SketchNodes.Create(Starters.Rectangle(40, 20)).WithName("outline");
                var extrusion = N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(10))).WithName("extrusion1");
                return (Graph.Of(sketch, extrusion), extrusion.Id);
            }

            case "a Fillet's Radius":
            case "a Chamfer's Length":
            {
                var plate = Box("plate", 40, 20, 5);
                var edges = Sel.Edges(Ref(plate), ".GroupBy(Axis.Z).Last()");
                var feature = name == "a Fillet's Radius" ? N("op.fillet", ("edges", edges), ("radius", Mm(2))) : N("op.chamfer", ("edges", edges), ("length", Mm(2)));
                return (Graph.Of(plate, feature.WithName("feature")), feature.Id);
            }

            case "an Offset's Distance":
            {
                var sketch = SketchNodes.Create(Starters.Rectangle(40, 20)).WithName("outline");
                var offset = N("op.offset", ("shape", Ref(sketch)), ("distance", Mm(3))).WithName("grown");
                return (Graph.Of(sketch, offset), offset.Id);
            }

            case "a Pattern in a line's Spacing":
            {
                var pin = Box("pin", 6, 6, 10);
                var row = N("op.pattern-line", ("shape", Ref(pin)), ("count", new Literal(new NumberValue(3, Dimension.None))), ("spacing", Mm(12))).WithName("row");
                return (Graph.Of(pin, row), row.Id);
            }

            case "a Rotate's Angle":
            {
                var box = Box("plate", 40, 20, 10);
                var turned = N("op.rotate", ("shape", Ref(box)), ("angle", Degrees(30))).WithName("turned");
                return (Graph.Of(box, turned), turned.Id);
            }

            case "a Revolve's Angle":
            {
                var sketch = SketchNodes.Create(Starters.Rectangle(10, 10)).WithName("outline");
                var moved = N("op.move", ("shape", Ref(sketch)), ("by", Literals.Vector(20, 0, 0))).WithName("off");
                var revolve = N("op.revolve", ("sketch", Ref(moved)), ("axis", new Literal(AxisValue.Named("Y")!)), ("angle", Degrees(270))).WithName("ring");
                return (Graph.Of(sketch, moved, revolve), revolve.Id);
            }

            case "a Pattern round a circle's Angle":
            {
                var pin = Box("pin", 6, 6, 10);
                var moved = N("op.move", ("shape", Ref(pin)), ("by", Literals.Vector(20, 0, 0))).WithName("off");
                var ring = N("op.pattern-circle", ("shape", Ref(moved)), ("count", new Literal(new NumberValue(4, Dimension.None))), ("angle", Degrees(270))).WithName("ring");
                return (Graph.Of(pin, moved, ring), ring.Id);
            }

            case "a Move's By":
            {
                var box = Box("plate", 40, 20, 10);
                var moved = N("op.move", ("shape", Ref(box)), ("by", Literals.Vector(5, 0, 0))).WithName("moved");
                return (Graph.Of(box, moved), moved.Id);
            }

            case "a Place against's adjustments":
            {
                var box = Box("box", 40, 20, 10);
                var lid = Box("lid", 30, 16, 4);
                var placed = Commands.AddPlacement(AppState.Empty with { Graph = Graph.Of(box, lid) }, Registry.Default,
                    new PlacedPick(lid.Id, SelectorSteps.Parse(".GroupBy(Axis.Z).First()"), null), new PlacedPick(box.Id, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null), "on");
                return (placed.Graph, placed.Selected!.Value);
            }

            default:
                throw new ArgumentException(name);
        }
    }

    public static TheoryData<string> Cases =>
    [
        "a Box's sizes", "an Extrude's Distance", "a Fillet's Radius", "a Chamfer's Length", "an Offset's Distance", "a Pattern in a line's Spacing",
        "a Rotate's Angle", "a Revolve's Angle", "a Pattern round a circle's Angle", "a Move's By", "a Place against's adjustments",
    ];

    [AvaloniaTheory]
    [MemberData(nameof(Cases))]
    public async Task Over_the_model_a_handle_shown_unasked_takes_only_the_pixels_it_is_drawn_on_and_those_it_takes(string name)
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var kept = new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        view.UsePreferences(kept);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var (graph, selected) = Case(name);
        await view.OpenExampleAsync(graph, "Example");
        view.Store.Dispatch(s => Commands.Select(s, selected));
        view.Store.Dispatch(s => Commands.View(s, v => v with { Orthographic = true }));
        await Settle(view);
        var session = view.Model.Session;
        session.Resize(1000, 800, 1);
        Assert.NotEmpty(session.Grips); // the case has handles shown unasked
        Assert.All(session.Grips, g => Assert.False(g.Asked));

        var bounds = session.Scene.Bounds;
        var target = (bounds.Min + bounds.Max) / 2;
        var size = (bounds.Max - bounds.Min).Length();
        var (overModel, offDrawn, views, sampled, pressed, missed) = (0, 0, 0, 0, 0, 0);
        string? example = null, miss = null;
        foreach (var half in new[] { size, size * 4, size / 4 })
        {
            foreach (var yaw in new[] { 90f, 35f })
            {
                foreach (var down in new[] { 70f, 45f, 21f, 20f, 19f, 0f, -19f, -21f, -45f })
                {
                    var (y, p) = (yaw * MathF.PI / 180, -down * MathF.PI / 180);
                    session.Camera.Pose = new CameraPose(target - Camera.ForwardOf(y, p) * (size * 10), y, p, half);
                    views++;
                    for (var py = 6; py < session.Height; py += 12)
                    {
                        for (var px = 6; px < session.Width; px += 12)
                        {
                            sampled++;
                            if (session.GripAt(px, py) is not { } id || session.PickAt(px, py, session.Filter).Top is not { } hit)
                            {
                                continue;
                            }

                            // Over the model: taken only where the handle is drawn, by the code that draws it.
                            overModel++;
                            if (!session.GripDrawnAt(session.Grips.Single(g => g.Id == id), px, py))
                            {
                                offDrawn++;
                                example ??= $"{down}° down, yaw {yaw}°, half {half:0.#} mm, pixel ({px}, {py}): {id} over a {hit.Element.Kind}";
                            }
                        }
                    }

                    // The converse, in a few of the views: every pixel a legible handle is drawn on, clear of the points it
                    // measures from, is taken, over the model or not.
                    if (half != size || down is not (45f or 21f or 0f))
                    {
                        continue;
                    }

                    foreach (var grip in session.Grips.Where(session.GripLegible))
                    {
                        var points = new[] { grip.Tip, grip.From }.Select(q => session.Camera.Project(q, session.Width, session.Height)).OfType<Vector2>().ToList();
                        var tip = points[0];
                        for (var py = (int)tip.Y - 90; py <= tip.Y + 90; py += 3)
                        {
                            for (var px = (int)tip.X - 90; px <= tip.X + 90; px += 3)
                            {
                                if (px < 0 || py < 0 || px >= session.Width || py >= session.Height || !session.GripDrawnAt(grip, px, py) ||
                                    points.Any(q => Vector2.Distance(q, new Vector2(px, py)) < ViewerSession.GripGap + 2))
                                {
                                    continue;
                                }

                                pressed++;
                                if (session.GripAt(px, py) is null)
                                {
                                    missed++;
                                    miss ??= $"{down}° down, yaw {yaw}°, pixel ({px}, {py}) on {grip.Id}";
                                }
                            }
                        }
                    }
                }
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"SWEEP {name}: {sampled} pixels over {views} views; taken over the model {overModel}, of them off the handle's drawn pixels {offDrawn}; " +
            $"drawn pixels pressed {pressed}, not taken {missed}.");
        Assert.True(offDrawn == 0, $"{name}: {offDrawn} pixels over the model, off the handle as drawn, went to it; the first: {example}");
        Assert.True(pressed > 0, $"{name}: no drawn pixel was pressed");
        Assert.True(missed == 0, $"{name}: {missed} of {pressed} drawn pixels weren't taken; the first: {miss}");
        window.Close();
    }
}
