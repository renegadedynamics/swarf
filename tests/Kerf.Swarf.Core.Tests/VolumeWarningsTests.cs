using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Kerf's warnings in measuring a volume travel with the figure (Volumes): kept on the cache's entry, found by every later
/// reader, in a node or not, and given to a node only where its own decision reads the figure. A measure is made apart from
/// whoever asked, and a worker inherits nobody's flow, so a node that warms a solid, or starts the worker that measures
/// it, never says the measure's warnings as its own. Each test forces a warning on its own solids (Volumes.Warns), as Kerf
/// would raise one into whatever capture is open where the measure runs, touching no other test's figures.
/// </summary>
public sealed class VolumeWarningsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Diagnostic Warning(string words) => Diagnostic.Warning(ModelingDiagnostics.NotCleaned, words);

    // The leaning bowl's turned face thickened outwards: a solid with a face on an offset surface, measured by the worker.
    private static Part Skin(double thickness)
    {
        static Point3D P(double x, double y) => new(x, y, 0);
        Point3D[] side = [P(20, 0), P(35, 10), P(30, 40), P(40, 60)];
        var outline = new Curve().Add([new Bezier(side), new Polyline(side[^1], P(0, 60), P(0, 0), side[0])]).Value;
        var bowl = Kerf.Modeling.Operations.Revolve(Kerf.Modeling.Operations.MakeFace(outline).Value, Axis.Y, 360).Value;
        var turned = bowl.Faces().Single(f => f.GeomType == GeomType.Revolution);
        return Kerf.Modeling.Operations.Thicken([turned], thickness).Value;
    }

    // A node's work, as the evaluator runs it: on a thread of its own, its warnings gathered on its value.
    private static Task<Value> InNode(Func<Value> work) => Task.Run(() => KerfWarnings.Around(work), Token);

    [Fact]
    public async Task A_worker_started_by_a_nodes_warm_says_nothing_to_that_node_and_its_figure_keeps_the_warning()
    {
        var skin = Skin(1.37);
        Volumes.Warns.Add(skin, [Warning("The fine measure of the skin warned.")]);
        var inherited = new List<bool>();
        void Began(Part part, int _)
        {
            if (ReferenceEquals(part, skin) || ((Kerf.Topology.Shape)part.Shape).IsPartner((Kerf.Topology.Shape)skin.Shape))
            {
                lock (inherited)
                {
                    inherited.Add(KerfWarnings.InNode);
                }
            }
        }

        Volumes.Beginning += Began;
        try
        {
            // The node warms its own solid, which starts the worker from inside its work.
            var value = await InNode(() =>
            {
                Volumes.Warm(skin);
                return new PartValue(skin);
            }).WaitAsync(TimeSpan.FromSeconds(120), Token);

            Assert.Empty(value.Warnings);
            lock (inherited)
            {
                Assert.Equal([false], inherited); // the worker began with no node's flow
            }
        }
        finally
        {
            Volumes.Beginning -= Began;
        }

        // Every later reader outside a node finds the warning on the figure: the waiting one, the app's, a moved copy's.
        Assert.Equal(["The fine measure of the skin warned."], Volumes.Of(skin).Warnings.Select(w => w.Message));
        Assert.Equal(["The fine measure of the skin warned."], Volumes.Shown(skin)!.Value.Warnings.Select(w => w.Message));
        var moved = skin.Translate(new Vector3D(5, 0, 0));
        Assert.Equal(["The fine measure of the skin warned."], Volumes.Of(moved).Warnings.Select(w => w.Message));
    }

    [Fact]
    public async Task Kerfs_usual_figure_measured_first_in_a_node_lands_on_the_entry_not_in_the_nodes_capture()
    {
        Part box = new Box(13.37, 7.1, 3.3);
        Volumes.Warns.Add(box, [Warning("The usual measure of the box warned.")]);

        // The node's own warm and its check that it made a volume read the figure first, inside its work; neither decides
        // anything by it, so the node says nothing of it.
        var operation = Registry.Default.Find("op.move")!;
        var value = await InNode(() =>
        {
            var checkedValue = BuiltIn.WithVolume(operation, new PartValue(box));
            Volumes.Warm(box);
            return checkedValue;
        }).WaitAsync(TimeSpan.FromSeconds(60), Token);
        Assert.IsType<PartValue>(value);
        Assert.Empty(value.Warnings);

        // Measured once, in that node; read since, outside one, with its warning.
        Assert.Equal(["The usual measure of the box warned."], Volumes.Of(box).Warnings.Select(w => w.Message));
        Assert.Equal(["The usual measure of the box warned."], Volumes.Usual(box).Warnings.Select(w => w.Message));
    }

    [Fact]
    public async Task A_cached_figures_warning_reaches_a_node_that_decides_by_it_and_not_a_move_that_only_shares_it()
    {
        Part target = new Box(11.13, 9.7, 4.1);
        Part placed = new Box(2.2, 2.3, 2.4).Translate(new Vector3D(1, 1, 1));
        Volumes.Warns.Add(target, [Warning("The usual measure of the target warned.")]);

        // Measured first outside any node (the app's summary, say), so the figure is cached with its warning.
        Assert.Equal(["The usual measure of the target warned."], Volumes.Of(target).Warnings.Select(w => w.Message));

        // A part placed into it: what Placing says rests on the target's figure, so the node says the figure's warning,
        // once, though it is read from the cache and was raised in another flow.
        var said = (string?)null;
        var placing = await InNode(() =>
        {
            said = Placing.Overlap(placed, target);
            return new PartValue(placed);
        }).WaitAsync(TimeSpan.FromSeconds(60), Token);
        Assert.NotNull(said); // the small box lies inside the target: an overlap
        var warning = Assert.Single(placing.Warnings);
        Assert.Equal("The usual measure of the target warned.", warning.Detail);
        Assert.Equal(1, warning.Count);

        // A Move of the target downstream shares its entry (a moved copy is its partner): its check that it made a volume
        // and its warm read the figure, but decide nothing by it that could be wrong, so the warning isn't said again.
        var moved = target.Translate(new Vector3D(0, 0, 20));
        var operation = Registry.Default.Find("op.move")!;
        var move = await InNode(() =>
        {
            var checkedValue = BuiltIn.WithVolume(operation, new PartValue(moved));
            Volumes.Warm(moved);
            return checkedValue;
        }).WaitAsync(TimeSpan.FromSeconds(60), Token);
        Assert.Empty(move.Warnings);
        Assert.Equal(["The usual measure of the target warned."], Volumes.Of(moved).Warnings.Select(w => w.Message));
    }

    [Fact]
    public void A_compounds_figure_carries_each_parts_warnings()
    {
        Part a = new Box(3.31, 3.32, 3.33);
        Part b = new Box(4.41, 4.42, 4.43).Translate(new Vector3D(50, 0, 0));
        var skin = Skin(1.41);
        Volumes.Warns.Add(a, [Warning("Part a warned.")]);
        Volumes.Warns.Add(skin, [Warning("The skin warned.")]);
        // With a face on an offset surface among them, the compound is the sum of its parts', each measured as its own.
        var together = new Part([a.Shape, b.Shape, skin.Shape]);
        var figure = Volumes.Of(together);
        Assert.Equal(["Part a warned.", "The skin warned."], figure.Warnings.Select(w => w.Message).Order(StringComparer.Ordinal));
        // Held to the end: a solid let go of takes its kept figure and its forced warning with it.
        GC.KeepAlive(a);
        GC.KeepAlive(skin);
    }
}
