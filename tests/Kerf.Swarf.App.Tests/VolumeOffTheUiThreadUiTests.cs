using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using Kerf.Geometry;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A solid's volume measured finely (Volumes: the leaning bowl turned from a spline and shelled outside, whose volume Kerf's
/// usual measure gives 0.15% low) through the one measuring queue: the graph and the inspector show it once measured, the
/// app's thread never waits for a measure (the first can take seconds), and one shown as working clears by itself when it
/// lands, with no further edit.
/// </summary>
public sealed class VolumeOffTheUiThreadUiTests
{
    private static Node Op(string id, string name, params (string, Argument)[] args) => Node.Create(id, Registry.Default.Find(id)!.Version, args).WithName(name);

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(120);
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

    private static List<string> Texts(MainView view) => [.. view.GetVisualDescendants().OfType<TextBlock>().Select(b => b.Text ?? "")];

    // Runs the app's jobs until the texts hold what is looked for, within a minute: no edit made meanwhile.
    private static async Task UntilShown(MainView view, Func<List<string>, bool> done, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (!done(Texts(view)))
        {
            Assert.True(DateTime.UtcNow < deadline, $"{what} wasn't shown within a minute.");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    private static Node Bowl() => SketchNodes.Create("""
        spline side (20, 0) (35, 10) (30, 40) (40, 60)
        line rim (40, 60) (0, 60)
        line axis (0, 60) (0, 0)
        line floor (0, 0) (20, 0)
        coincident side.end rim.start
        coincident rim.end axis.start
        coincident axis.end floor.start
        coincident floor.end side.start
        fix side
        fix axis
        """).WithName("outline");

    private static Node Shell(Node turned, string name, double t) =>
        Op("op.shell", name, ("openings", new Selector(Core.Selection.Selects.Faces, new NodeReference(turned.Id), Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Y).Last()"), null)),
           ("thickness", new Literal(new NumberValue(t, Dimension.Length))), ("side", new Literal(new ChoiceValue("outside"))));

    [AvaloniaFact]
    public async Task The_graph_the_inspector_and_a_lists_items_show_fine_volumes_and_working_clears_by_itself()
    {
        var ui = Environment.CurrentManagedThreadId;
        var waited = new System.Collections.Concurrent.ConcurrentBag<int>();
        void Waited(int thread) => waited.Add(thread); // a thread that waited for a fine measure
        Volumes.Waiting += Waited;
        try
        {
            var sketch = Bowl();
            var turned = Op("op.revolve", "bowl", ("sketch", new NodeReference(sketch.Id)));
            var cup = Shell(turned, "cup", 0.5);
            // Two shells made inside a list's own block: its items, not nodes of the graph's top level.
            var cups = Op("value.list", "cups").WithBlocks(Block.Of("items", [Shell(turned, "thin", 0.4), Shell(turned, "thick", 0.6)]));

            var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
            var window = new Window { Width = 1440, Height = 1200, Content = view };
            window.Show();
            view.Store.Dispatch(_ => Commands.Opened(Graph.Of(sketch, turned, cup, cups), "cup.swarf"));
            await Settle(view);
            view.Store.Dispatch(s => Commands.Select(s, cup.Id));
            await Settle(view);

            // The shell: its fine figure in the graph's row and the inspector, never working, never Kerf's usual figure.
            var part = Assert.IsType<PartValue>(view.Store.State.ResultOf(cup.Id)).Part;
            var fine = Assert.NotNull(Volumes.Shown(part));
            var settings = view.Store.State.Graph.Settings;
            var row = NodeText.Output(new PartValue(part), "op.shell", settings);
            Assert.DoesNotContain("working…", row, StringComparison.Ordinal);
            Assert.Contains(Texts(view), x => x.Contains(settings.Volume(fine.Value), StringComparison.Ordinal));
            Assert.Contains(Texts(view), x => x.Contains(row, StringComparison.Ordinal));
            // Kerf's usual figure was off on the shell's offset faces until Kerf 0.12 (its changes 3.2); where it still
            // differs from the fine one at the places shown, it is never shown.
            if (NumberValue.Format(part.Volume) != NumberValue.Format(fine.Value))
            {
                Assert.DoesNotContain(Texts(view), x => x.Contains(NumberValue.Format(part.Volume), StringComparison.Ordinal));
            }

            // The list's items, each said in the inspector with its fine figure.
            view.Store.Dispatch(s => Commands.Select(s, cups.Id));
            await Settle(view);
            var items = Assert.IsType<ListValue>(view.Store.State.ResultOf(cups.Id)).Items.Cast<PartValue>().ToList();
            Assert.Equal(2, items.Count);
            foreach (var item in items)
            {
                await UntilShown(view, t => Volumes.Shown(item.Part) is not null && t.Contains(NodeText.Output(item)), "a list's item");
                Assert.DoesNotContain("working…", NodeText.Output(item), StringComparison.Ordinal);
            }

            // A result the evaluator never measured (made apart from it, put in the state as a node's result): the inspector
            // says working at once, without waiting, and the figure appears by itself when the measure lands.
            var apart = KerfBowlShell(0.45);
            view.Store.Dispatch(s => Commands.WithResults(s, s.Graph, new Dictionary<NodeId, Value>(s.Results) { [cup.Id] = new PartValue(apart) }, evaluating: false));
            view.Store.Dispatch(s => Commands.Select(s, cup.Id));
            Dispatcher.UIThread.RunJobs();
            await UntilShown(view, t => Volumes.Shown(apart) is { } landed && t.Any(x => x.Contains(settings.Volume(landed.Value), StringComparison.Ordinal)),
                             "the measure, once landed,");
            Assert.DoesNotContain(Texts(view), x => x.Contains("working…", StringComparison.Ordinal));

            // And never did the app's thread wait for a measure.
            Assert.DoesNotContain(ui, waited);
            window.Close();
        }
        finally
        {
            Volumes.Waiting -= Waited;
        }
    }

    [AvaloniaFact]
    public async Task A_measure_overtaken_while_it_waits_for_a_fine_volume_stops_and_holds_the_next_up_for_nothing()
    {
        // A node shown whose result is a solid never measured finely (the leaning bowl shelled inside 2 mm, some seconds to
        // measure): Measure's size of it waits for that volume. Overtaken by showing a box instead, it stops at once, under
        // its own cancellation, and the box's size follows within a moment, not after the bowl's measure ends. Kerf 0.11
        // measures the bowl in a quarter of a second (7.6 s before), so its measure is made as slow as it was, by a stand-in
        // that doesn't stop when cancelled, as Kerf's integration doesn't (Kerf request 61).
        var plate = Op("part.box", "plate", ("length", new Literal(new NumberValue(40, Dimension.Length))), ("width", new Literal(new NumberValue(30, Dimension.Length))),
                       ("height", new Literal(new NumberValue(10, Dimension.Length))));
        var slot = Op("part.box", "slot", ("length", new Literal(new NumberValue(4, Dimension.Length))), ("width", new Literal(new NumberValue(3, Dimension.Length))),
                      ("height", new Literal(new NumberValue(1, Dimension.Length))));
        var bowl = KerfBowlShell(-2);
        Volumes.StandIns.Add(bowl, () =>
        {
            Thread.Sleep(8000);
            return Kerf.Measurement.MeasureOperations.IntegrateVolume((Kerf.Topology.Shape)bowl.Shape, new Kerf.Measurement.MassOptions { Tolerance = 1e-10 }).Value;
        });
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 1200, Content = view };
        window.Show();
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, slot), "measure.swarf"));
        // The slot selected before its result is the bowl, as opening selected it before a file opened with nothing selected
        // (the owner's ruling of 7 December 2026).
        view.Store.Dispatch(s => Commands.Select(s, slot.Id));
        await Settle(view);
        view.Store.Dispatch(s => Commands.WithResults(s, s.Graph, new Dictionary<NodeId, Value>(s.Results) { [slot.Id] = new PartValue(bowl) }, evaluating: false));
        view.Store.Dispatch(s => Commands.Select(s, slot.Id));
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (view.Model.Measures.Idle.IsCompleted && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.False(view.Model.Measures.Idle.IsCompleted, "Measure isn't waiting for the bowl's volume");
        Assert.False(Volumes.StateOf(bowl).Kept, "the bowl measured too soon to overtake");

        var clock = System.Diagnostics.Stopwatch.StartNew();
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        deadline = DateTime.UtcNow.AddSeconds(30);
        while (!(view.Model.Measures.Idle.IsCompleted && view.Model.Measures.Current is { Pending: false } m && m.Title.Contains("plate", StringComparison.Ordinal)))
        {
            Assert.True(DateTime.UtcNow < deadline, "the box's size never came");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"the box measured {clock.ElapsedMilliseconds} ms after the bowl's measure was overtaken");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2 * Machine.Slower), $"the box waited {clock.ElapsedMilliseconds} ms behind the overtaken measure");
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_inspector_never_measures_an_area_nor_retries_a_volume_Kerf_cant_confirm_on_the_apps_thread()
    {
        // A result the evaluator never measured, whose area takes seconds to measure (a stand-in for Kerf's coarser tries
        // on NIST CTC-02 with PMI, about 25 s) and whose usual volume Kerf can't confirm on the app's thread (Kerf's own
        // switch, set on it alone): the inspector says "working…" for both at once, and each lands by itself, measured off
        // the app's thread, where Kerf confirms them.
        var plate = Op("part.box", "plate", ("length", new Literal(new NumberValue(40, Dimension.Length))), ("width", new Literal(new NumberValue(30, Dimension.Length))),
                       ("height", new Literal(new NumberValue(10, Dimension.Length))));
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 1200, Content = view };
        window.Show();
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate), "plate.swarf"));
        await Settle(view);

        Part apart = new Box(12, 34, 56);
        Volumes.AreaStandIns.Add(apart, () =>
        {
            Thread.Sleep(3000 * Machine.Slower);
            return ((Kerf.Topology.Shape)apart.Shape).Area;
        });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Kerf.Swarf.Tests.KerfConfirmsNothing.While(() =>
        {
            view.Store.Dispatch(s => Commands.WithResults(s, s.Graph, new Dictionary<NodeId, Value>(s.Results) { [plate.Id] = new PartValue(apart) }, evaluating: false));
            view.Store.Dispatch(s => Commands.Select(s, plate.Id));
            Dispatcher.UIThread.RunJobs();
        });
        clock.Stop();
        string PropertyText(string property) => view.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(b => b.Name == $"Property.{property}")?.Text ?? "";
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2 * Machine.Slower), $"the app's thread took {clock.ElapsedMilliseconds} ms to show the inspector");
        Assert.Equal("working…", PropertyText("Surface area"));
        // The volume's coarser tries, made on the app's thread under the switch, would have shown "(unconfirmed)": made off
        // it, where Kerf confirms the box, it is working, or already landed (another reader of it off the app's thread,
        // Measure, may have measured it first), and confirmed.
        var settings = view.Store.State.Graph.Settings;
        Assert.Contains(PropertyText("Volume"), new[] { "working…", settings.Volume(22848) });

        await UntilShown(view, _ => PropertyText("Surface area") == settings.Area(5968) && PropertyText("Volume") == settings.Volume(22848), "the area and the volume, once landed,");
        window.Close();
    }

    // The leaning bowl turned and shelled by Kerf alone, outside the evaluator: by t outwards, or −t inwards.
    private static Part KerfBowlShell(double t)
    {
        static Kerf.Geometry.Point3D P(double x, double y) => new(x, y, 0);
        Kerf.Geometry.Point3D[] side = [P(20, 0), P(35, 10), P(30, 40), P(40, 60)];
        var outline = new Curve().Add([new Bezier(side), new Polyline(side[^1], P(0, 60), P(0, 0), side[0])]).Value;
        var bowl = Kerf.Modeling.Operations.Revolve(Kerf.Modeling.Operations.FillOutline(outline).Value, Axis3D.YAxis, Angle.FromDegrees(360)).Value;
        var top = bowl.Faces().Where(f => f.GeometryKind == GeometryKind.Plane).MaxBy(f => f.Center().Y)!;
        return Kerf.Modeling.Operations.Offset(bowl, t, new Kerf.Modeling.ModelOffsetOptions { Openings = [top] }).Value;
    }
}
