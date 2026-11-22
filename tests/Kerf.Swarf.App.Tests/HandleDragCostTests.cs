using System.Diagnostics;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What a drag of a handle costs a step (C15's handles, proposed): each figure the pointer reaches is worked out as the
/// view works it out (the state letting go would make, evaluated with the evaluator that worked the document, its cache
/// shared), timed to the dragged node's own result, which the view shows at once, and to the whole model settled. Two
/// models: the bracket, the largest example, dragged by its corners' Fillet Radius (a join, a cut, a fillet and a cut
/// follow it); and an Extrude followed by a Fillet and a Pattern round a circle of eight. Only reported, in
/// handle-drag-cost.txt in the test output: a busy machine's clock never fails the test. Checked: only what follows the
/// dragged node is worked out again.
/// </summary>
public sealed class HandleDragCostTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static async Task<(AppState State, Evaluator Evaluator)> Worked(Graph graph, NodeId selected)
    {
        var evaluator = new Evaluator();
        var selections = new Dictionary<SelectorPlace, Value>();
        var results = await evaluator.Evaluate(graph, TestContext.Current.CancellationToken, onSelection: r =>
        {
            lock (selections)
            {
                selections[r.Place] = r.Value;
            }
        });
        return (Commands.Select(AppState.Empty with { Graph = graph, Saved = graph, Results = results, ResultsOf = graph, Selections = selections }, selected), evaluator);
    }

    // Twenty figures of a drag, each worked out from the last: the mean time to the dragged node's result and to the whole.
    private static async Task<(double Own, double Whole, long Computed)> Drag(AppState s, Evaluator evaluator, decimal from, decimal by)
    {
        var handle = Handles.For(s).First(h => h.Unavailable is null);
        var node = handle.Writes;
        double own = 0, whole = 0;
        var before = evaluator.Computations;
        const int steps = 20;
        for (var i = 1; i <= steps; i++)
        {
            var graph = Handles.Previewed(s, Registry.Default, handle, from + by * i).Graph;
            var clock = Stopwatch.StartNew();
            double? first = null;
            await evaluator.Evaluate(graph, TestContext.Current.CancellationToken, r =>
            {
                if (r.Node == node)
                {
                    first ??= clock.Elapsed.TotalMilliseconds;
                }
            });
            own += first ?? clock.Elapsed.TotalMilliseconds;
            whole += clock.Elapsed.TotalMilliseconds;
        }

        return (own / steps, whole / steps, (evaluator.Computations - before) / steps);
    }

    [Fact]
    public async Task A_drag_works_out_only_what_follows_the_dragged_node_and_its_frames_are_reported()
    {
        var bracket = Examples.Bracket();
        var corners = bracket.Nodes[1]; // the plate's upright corners rounded: four nodes after it, the shape kept
        var (s, evaluator) = await Worked(bracket, corners.Id);
        var a = await Drag(s, evaluator, 6m, 0.1m);
        var after = bracket.Nodes.Count - 1 - bracket.Nodes.ToList().FindIndex(n => n.Id == corners.Id);

        var sketch = SketchNodes.Create(Starters.Rectangle(30, 16)).WithName("outline");
        var extrusion = Node.Create("op.extrude", 1, ("profile", new NodeReference(sketch.Id)), ("distance", Mm(10))).WithName("extrusion1");
        var fillet = Node.Create("op.fillet", 1, ("edges", Sel.Edges(new NodeReference(extrusion.Id), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(2))).WithName("rounded");
        var moved = Node.Create("op.move", 1, ("shape", (Argument)new NodeReference(fillet.Id)), ("by", Literals.Vector(40, 0, 0))).WithName("out");
        var ring = Node.Create("op.pattern-circle", 1, ("shape", new NodeReference(moved.Id)), ("count", new Literal(new NumberValue(8, Dimension.None)))).WithName("ring");
        var (t, second) = await Worked(Graph.Of(sketch, extrusion, fillet, moved, ring), extrusion.Id);
        var b = await Drag(t, second, 10m, 0.5m);

        var report =
            $"A handle dragged, 20 figures, each worked out as the view does it, mean of each (a report, not checked):\n" +
            $"  the bracket, its corners' Fillet Radius ({after} nodes follow): {a.Own:F1} ms to the fillet's own result " +
            $"({1000 / Math.Max(a.Own, 1e-3):F0} a second), {a.Whole:F1} ms to the whole model ({1000 / Math.Max(a.Whole, 1e-3):F0} a second), {a.Computed} operations worked out a figure\n" +
            $"  an Extrude's Distance, with a Fillet, a Move and a Pattern round a circle of 8 after it: {b.Own:F1} ms to the extrusion " +
            $"({1000 / Math.Max(b.Own, 1e-3):F0} a second), {b.Whole:F1} ms to the whole ({1000 / Math.Max(b.Whole, 1e-3):F0} a second), {b.Computed} operations worked out a figure\n";
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "handle-drag-cost.txt"), report);
        TestContext.Current.TestOutputHelper?.WriteLine(report);

        // Only the dragged node and what follows it are worked out again (with a selector each that reads them): never the
        // plate, the boss, the bore or the slot above, nor the sketch.
        Assert.InRange(a.Computed, 1, after + 1 + 3);
        Assert.InRange(b.Computed, 1, 4 + 2);
    }
    [Fact]
    public async Task With_one_thread_a_figure_works_out_only_the_dragged_step_and_what_it_needs()
    {
        // The browser's single-threaded build: a ring of 100 copies after the Extrude would run on the page's own thread at
        // every figure. Only the Extrude (and the sketch before it) is worked out; the ring waits for the drag to be let go.
        var sketch = SketchNodes.Create(Starters.Rectangle(30, 16)).WithName("outline");
        var extrusion = Node.Create("op.extrude", 1, ("profile", new NodeReference(sketch.Id)), ("distance", Mm(10))).WithName("extrusion1");
        var moved = Node.Create("op.move", 1, ("shape", (Argument)new NodeReference(extrusion.Id)), ("by", Literals.Vector(60, 0, 0))).WithName("out");
        var ring = Node.Create("op.pattern-circle", 1, ("shape", new NodeReference(moved.Id)), ("count", new Literal(new NumberValue(100, Dimension.None)))).WithName("ring");
        var graph = Graph.Of(sketch, extrusion, moved, ring);
        var evaluator = new Evaluator(scheduler: Evaluator.OneThread);
        var store = new AppStore(_ => { }, evaluator: evaluator);
        Assert.False(store.PreviewsWhole);
        Assert.True(new AppStore(_ => { }).PreviewsWhole);

        var first = await store.Preview(graph, TestContext.Current.CancellationToken, upTo: extrusion.Id);
        Assert.False(first.ContainsKey(ring.Id));
        Assert.False(first.ContainsKey(moved.Id));
        foreach (var distance in new[] { 11.0, 12, 13 })
        {
            var before = evaluator.Computations;
            var figure = graph.Replace(graph[extrusion.Id].WithArgument("distance", Mm(distance)));
            var results = await store.Preview(figure, TestContext.Current.CancellationToken, upTo: extrusion.Id);
            Assert.Equal(1, evaluator.Computations - before); // the Extrude alone: the sketch is the cache's
            Assert.IsType<PartValue>(results[extrusion.Id]);
            Assert.False(results.ContainsKey(ring.Id));
        }
    }
}
