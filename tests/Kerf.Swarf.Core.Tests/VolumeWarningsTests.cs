using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Kerf's warnings in measuring a volume travel with the figure (Volumes): kept on the cache's entry, found by every later
/// reader, in a node or not. A node is given them where its own asking measured the figure (the node that made a shell),
/// and where its own decision reads it (a part placed into another), each once; a node that only reads a figure kept
/// already (a Move after the shell) says nothing. A measure is made apart from whoever asked, and a worker inherits nobody's
/// flow. Each test forces a warning on its own solids (Volumes.Warns), as Kerf would raise one into whatever capture is open
/// where the measure runs, touching no other test's figures.
/// </summary>
public sealed class VolumeWarningsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Diagnostic Warning(string words) => Diagnostic.Warning(ModelingDiagnostics.NotCleaned, words);

    // The leaning bowl's turned face thickened outwards: a solid with a face on an offset surface, measured by the worker.
    internal static Part Skin(double thickness)
    {
        static Point3D P(double x, double y) => new(x, y, 0);
        Point3D[] side = [P(20, 0), P(35, 10), P(30, 40), P(40, 60)];
        var outline = new Curve().Add([new Bezier(side), new Polyline(side[^1], P(0, 60), P(0, 0), side[0])]).Value;
        var bowl = Kerf.Modeling.Operations.Revolve(Kerf.Modeling.Operations.FillOutline(outline).Value, Axis3D.YAxis, Angle.FromDegrees(360)).Value;
        var turned = bowl.Faces().Single(f => f.GeometryKind == GeometryKind.Revolution);
        return Kerf.Modeling.Operations.Thicken([turned], thickness).Value;
    }

    // A node's work, as the evaluator runs it: on a thread of its own, its warnings gathered on its value.
    private static Task<Value> InNode(Func<Value> work) => Task.Run(() => KerfWarnings.Around(work), Token);

    [Fact]
    public async Task The_node_whose_warm_measured_a_shell_says_its_warning_once_and_a_move_or_a_reader_after_it_none()
    {
        var skin = Skin(1.37);
        // The fine measure alone warns (a stand-in for it, raising as Kerf would into whatever is open where it runs).
        Volumes.StandIns.Add(skin, () =>
        {
            Core.Warned.Relay?.Invoke([Warning("The fine measure of the skin warned.")]);
            return 1234;
        });
        var inherited = new List<bool>();
        void Began(Part part, int _)
        {
            if (((Kerf.Topology.Shape)part.Shape).SharesGeometryWith((Kerf.Topology.Shape)skin.Shape))
            {
                lock (inherited)
                {
                    inherited.Add(KerfWarnings.InNode);
                }
            }
        }

        var move = Registry.Default.Find("op.move")!;
        Volumes.Beginning += Began;
        try
        {
            // The shell's node, as the evaluator runs it: its check that it made a volume, then its warm, which starts the
            // worker from inside its work and waits for the fine measure it asked for.
            var value = await InNode(() =>
            {
                var checkedValue = BuiltIn.WithVolume(move, new PartValue(skin));
                Volumes.Warm(skin);
                return checkedValue;
            }).WaitAsync(TimeSpan.FromSeconds(120), Token);

            var said = Assert.Single(value.Warnings);
            Assert.Equal("The fine measure of the skin warned.", said.Detail);
            Assert.Equal(1, said.Count);
            lock (inherited)
            {
                Assert.Equal([false], inherited); // the worker began with no node's flow
            }
        }
        finally
        {
            Volumes.Beginning -= Began;
        }

        // A Move after it: its figure is the shell's, kept, so it says nothing of it.
        var moved = skin.Translated(new Vector3D(5, 0, 0));
        var after = await InNode(() =>
        {
            var checkedValue = BuiltIn.WithVolume(move, new PartValue(moved));
            Volumes.Warm(moved);
            return checkedValue;
        }).WaitAsync(TimeSpan.FromSeconds(60), Token);
        Assert.Empty(after.Warnings);

        // A second node that only reads the kept figure (its summary, say) says nothing either.
        var reader = await InNode(() =>
        {
            _ = Volumes.Of(skin);
            return new PartValue(skin);
        }).WaitAsync(TimeSpan.FromSeconds(60), Token);
        Assert.Empty(reader.Warnings);

        // Every reader outside a node finds the warning on the figure: the waiting one, the app's, the moved copy's.
        Assert.Equal(["The fine measure of the skin warned."], Volumes.Of(skin).Warnings.Select(w => w.Message));
        Assert.Equal(["The fine measure of the skin warned."], Volumes.Shown(skin)!.Value.Warnings.Select(w => w.Message));
        Assert.Equal(["The fine measure of the skin warned."], Volumes.Of(moved).Warnings.Select(w => w.Message));
    }

    [Fact]
    public async Task Kerfs_usual_figure_measured_in_a_node_is_said_by_it_once_and_kept_on_the_entry()
    {
        Part box = new Box(13.37, 7.1, 3.3);
        Volumes.Warns.Add(box, [Warning("The usual measure of the box warned.")]);

        // The node's check that it made a volume measures the usual figure; its warm reads the same figure, kept.
        var move = Registry.Default.Find("op.move")!;
        var value = await InNode(() =>
        {
            var checkedValue = BuiltIn.WithVolume(move, new PartValue(box));
            Volumes.Warm(box);
            return checkedValue;
        }).WaitAsync(TimeSpan.FromSeconds(60), Token);
        Assert.IsType<PartValue>(value);
        var said = Assert.Single(value.Warnings);
        Assert.Equal("The usual measure of the box warned.", said.Detail);
        Assert.Equal(1, said.Count);

        // Measured once, in that node; read since, outside one, with its warning.
        Assert.Equal(["The usual measure of the box warned."], Volumes.Of(box).Warnings.Select(w => w.Message));
        Assert.Equal(["The usual measure of the box warned."], Volumes.Usual(box, out _).Warnings.Select(w => w.Message));
    }

    [Fact]
    public async Task Measured_in_place_where_no_empty_flow_can_be_had_the_node_says_it_once_and_the_entry_keeps_it()
    {
        Part box = new Box(13.38, 7.2, 3.4);
        Volumes.Warns.Add(box, [Warning("The usual measure in place warned.")]);
        var move = Registry.Default.Find("op.move")!;
        var value = await InNode(() =>
        {
            Volumes.InPlace.Value = true; // as a browser without threads measures: in the node's own flow
            var checkedValue = BuiltIn.WithVolume(move, new PartValue(box));
            Volumes.Warm(box);
            return checkedValue;
        }).WaitAsync(TimeSpan.FromSeconds(60), Token);
        var said = Assert.Single(value.Warnings);
        Assert.Equal("The usual measure in place warned.", said.Detail);
        Assert.Equal(1, said.Count);
        Assert.Equal(["The usual measure in place warned."], Volumes.Of(box).Warnings.Select(w => w.Message));
    }

    [Fact]
    public async Task A_decision_reading_cached_figures_that_share_a_warning_says_it_once()
    {
        Part target = new Box(11.13, 9.7, 4.1);
        Volumes.Warns.Add(target, [Warning("The usual measure of the target warned.")]);
        // The placed part is the target moved half into it: its partner, so its figure shares the target's warning.
        var placed = target.Translated(new Vector3D(5, 0, 0));

        // Measured first outside any node (the app's summary, say), so the figure is cached with its warning.
        Assert.Equal(["The usual measure of the target warned."], Volumes.Of(target).Warnings.Select(w => w.Message));

        // What Placing says rests on the figures, so the node says their warning, raised in another flow: once, for both.
        var said = (string?)null;
        var placing = await InNode(() =>
        {
            said = Placing.Overlap(placed, target);
            return new PartValue(placed);
        }).WaitAsync(TimeSpan.FromSeconds(60), Token);
        Assert.NotNull(said); // half of one inside the other: an overlap
        var warning = Assert.Single(placing.Warnings);
        Assert.Equal("The usual measure of the target warned.", warning.Detail);
        Assert.Equal(1, warning.Count);
    }

    [Fact]
    public async Task A_decision_resting_on_a_cached_figure_says_its_warning_every_time_it_is_made()
    {
        // From Kerf 0.11 a node says only the warnings no node has said before it (KerfWarnings.Owned), told by the
        // diagnostic itself. A cached figure gives every reader the same diagnostics, so the rule must not silence a node
        // whose decision rests on the figure: the same node made again after an edit, or a second node resting on it.
        Part target = new Box(12.13, 8.7, 4.3);
        Volumes.Warns.Add(target, [Warning("The usual measure of the second target warned.")]);
        Assert.Equal(["The usual measure of the second target warned."], Volumes.Of(target).Warnings.Select(w => w.Message));

        async Task<Value> Placed(double by) => await InNode(() =>
        {
            var placed = target.Translated(new Vector3D(by, 0, 0));
            Assert.NotNull(Placing.Overlap(placed, target)); // part of one inside the other: an overlap
            return new PartValue(placed);
        }).WaitAsync(TimeSpan.FromSeconds(60), Token);

        // The Placing node, made; then made again, as an edit to its own gap makes it; then a second Placing node.
        var first = await Placed(5);
        var again = await Placed(6);
        var second = await Placed(7);

        // Each says it once: the count of times said, by the node first made, made again, and the second node.
        int Said(Value made) => made.Warnings.Where(w => w.Detail == "The usual measure of the second target warned.").Sum(w => w.Count);
        Assert.Equal([1, 1, 1], new[] { Said(first), Said(again), Said(second) });

        GC.KeepAlive(target);
    }

    [Fact]
    public void A_compounds_figure_carries_each_parts_warnings()
    {
        Part a = new Box(3.31, 3.32, 3.33);
        Part b = new Box(4.41, 4.42, 4.43).Translated(new Vector3D(50, 0, 0));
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
