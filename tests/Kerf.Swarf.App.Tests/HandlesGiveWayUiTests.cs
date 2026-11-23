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
/// The guard on C15's one rule for a handle shown without being asked for (the triad review, 23 November 2026): no pixel
/// where a click would pick a face, an edge or a point of the model goes to such a handle. Swept over views from above and
/// below, at 19°, 20° and 21° either side of the 20° of legibility, square on and slanting, at three zooms, every
/// twelfth pixel. Every handle kind shown by default has its case; the earlier lane's that don't keep the rule are left
/// out of the assertion by name, with their figures, until the owner decides (each is said where it is listed).
/// </summary>
public sealed class HandlesGiveWayUiTests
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

    /// <summary>
    /// The earlier lane's handles that don't keep the rule (measured on this branch, 23 November 2026, with this sweep):
    /// left out of the assertion until the owner decides, not changed in the triad's round. Each is drawn over its own
    /// part's faces from views looking down on them, as an Extrude's arrow over its top: what to do is the owner's
    /// (give way, as a Box's sizes do, or show only when asked for).
    /// </summary>
    public static readonly IReadOnlySet<string> NotYet = new HashSet<string>(StringComparer.Ordinal)
    {
        // Pixels a click would pick that went to the handle, of 300,294 sampled over 54 views, and the first found:
        "an Extrude's Distance", // 128: 45° down, (498, 318), the arrow's head over the top face at (−0.2, 8.3, 10)
        "a Fillet's Radius", // 250: 70° down, (366, 390), over the top face at (−15.1, 0.3, 5)
        "a Chamfer's Length", // 250: the same as the Fillet's, its arrow being the same
        "an Offset's Distance", // 8: side on, (342, 402), over a corner of the sketch at (−23, 10, 0)
        "a Pattern in a line's Spacing", // 229: 70° down, (522, 402), over the first pin's top at (13.8, −2, 10)
        "a Rotate's Angle", // 1,604: 70° down, (582, 270), its ring over a corner at (12.3, 18.7, 10)
        "a Revolve's Angle", // 3,746: 45° down, (462, 318), its ring over the ring's face at (−6.8, −3.3, 24)
        "a Pattern round a circle's Angle", // 1,510: 70° down, (486, 282), over a pin's edge at (−3, 18.8, 10)
        "a Move's By", // 591: 70° down, (498, 342), the Y arrow's head over the top at (4.8, 5.3, 10)
        "a Place against's adjustments", // 2,174: 70° down, (354, 306), its Turn ring over the lid's edge at (−12.5, 8, 14)
    };

    public static TheoryData<string> Cases =>
    [
        "a Box's sizes", "an Extrude's Distance", "a Fillet's Radius", "a Chamfer's Length", "an Offset's Distance", "a Pattern in a line's Spacing",
        "a Rotate's Angle", "a Revolve's Angle", "a Pattern round a circle's Angle", "a Move's By", "a Place against's adjustments",
    ];

    [AvaloniaTheory]
    [MemberData(nameof(Cases))]
    public async Task No_pixel_a_click_would_pick_goes_to_a_handle_shown_without_being_asked_for(string name)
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

        var bounds = session.Scene.Bounds;
        var target = (bounds.Min + bounds.Max) / 2;
        var size = (bounds.Max - bounds.Min).Length();
        var (taken, views, sampled) = (0, 0, 0);
        string? example = null;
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
                            if (session.GripAt(px, py) is not { } grip || session.PickAt(px, py, session.Filter).Top is not { } hit)
                            {
                                continue;
                            }

                            taken++;
                            example ??= $"{down}° down, yaw {yaw}°, half {half:0.#} mm, pixel ({px}, {py}): {grip} over a {hit.Element.Kind} at ({hit.Point.X:0.#}, {hit.Point.Y:0.#}, {hit.Point.Z:0.#})";
                        }
                    }
                }
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"SWEEP {name}: {taken} of {sampled} pixels over {views} views taken from the model. {example}");
        if (!NotYet.Contains(name))
        {
            Assert.True(taken == 0, $"{name}: {taken} pixels a click would pick went to a handle; the first: {example}");
        }
        else
        {
            // So the list can't outlive its reason: a case mended comes off it.
            Assert.True(taken > 0, $"{name} now keeps the rule: take it off NotYet.");
        }

        window.Close();
    }
}
