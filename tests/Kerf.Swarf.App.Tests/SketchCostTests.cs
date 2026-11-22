using System.Diagnostics;
using System.Globalization;
using Kerf.Geometry;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What ellipses and splines cost against circles and arcs (C20, 22 November 2026): a sketch of 20 ellipses against one of
/// 20 circles, and a spline of 30 control points against a chain of 30 arcs, each solved and evaluated as the evaluator
/// does (uncached), and drawn as sketch mode draws it (its view, and the preview and snapping a pointer's move asks for).
/// Off unless <c>SWARF_COSTS=1</c>, as it reads the clock; it decides nothing, and writes its figures to the test's
/// output.
/// </summary>
public sealed class SketchCostTests
{
    private static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private static string Ellipses(int n) => string.Join('\n', Enumerable.Range(0, n).SelectMany(i => new[]
    {
        Line($"ellipse e{i} ({30 * i}, 0) ({30 * i + 10}, 0) 4"), Line($"fix e{i}.center"), Line($"horizontal e{i}"),
        Line($"major-radius e{i} = 10 mm"), Line($"minor-radius e{i} = 4 mm"),
    }));

    // n ellipses each overlapping the next, every one held, so the warning of curves that cross has every pair to try.
    private static string Overlapping(int n) => string.Join('\n', Enumerable.Range(0, n).SelectMany(i => new[]
    {
        Line($"ellipse o{i} ({3 * i}, {i % 5}) ({3 * i + 10}, {i % 5}) 4"), Line($"fix o{i}"),
    }));

    private static string Circles(int n) => string.Join('\n', Enumerable.Range(0, n).SelectMany(i => new[]
    {
        Line($"circle c{i} ({30 * i}, 0) 4"), Line($"fix c{i}.center"), Line($"radius c{i} = 4 mm"),
    }));

    // A spline of n control points along a wave, closed by a line, its points fixed.
    private static string Spline(int n) =>
        "spline s " + string.Join(' ', Enumerable.Range(0, n).Select(i => Line($"({5 * i}, {(i % 2 == 0 ? 0 : 6)})"))) + "\n" +
        Line($"line base ({5 * (n - 1)}, 0) (0, 0)") + "\ncoincident s.end base.start\ncoincident base.end s.start\n" +
        string.Join('\n', Enumerable.Range(0, n).Select(i => Line($"fix s.{SketchGeometry.ControlPoint(i, n)}")));

    // A chain of n arcs, each a half circle of radius 2.5, closed by a line, the first fixed.
    private static string Arcs(int n) =>
        string.Join('\n', Enumerable.Range(0, n).Select(i => Line($"arc a{i} ({5 * i + 2.5}, 0) ({5 * i + 5}, 0) ({5 * i}, 0)"))) + "\n" +
        string.Join('\n', Enumerable.Range(0, n - 1).Select(i => Line($"coincident a{i}.start a{i + 1}.end"))) + "\n" +
        Line($"line base ({5 * n}, 0) (0, 0)") + Line($"\ncoincident a{n - 1}.start base.start\ncoincident base.end a0.end\n") +
        "fix a0";

    [Fact]
    public async Task Ellipses_and_a_long_spline_solve_and_draw_without_a_wait()
    {
        if (Environment.GetEnvironmentVariable("SWARF_COSTS") != "1")
        {
            return;
        }

        foreach (var (name, drawing) in new[] { ("20 ellipses", Ellipses(20)), ("20 circles", Circles(20)), ("a 30-point spline", Spline(30)), ("30 arcs", Arcs(30)), ("100 overlapping ellipses", Overlapping(100)), ("a 200-point spline", Spline(200)) })
        {
            var store = new PumpedStore();
            var node = SketchNodes.Create(drawing);
            var graph = Graph.Of(node);
            // The evaluation, uncached, best of five (the first warms up).
            var best = double.MaxValue;
            for (var k = 0; k < 5; k++)
            {
                var clock = Stopwatch.StartNew();
                var results = await new Evaluator { Caches = false }.Evaluate(graph, TestContext.Current.CancellationToken);
                best = Math.Min(best, clock.Elapsed.TotalMilliseconds);
                Assert.IsType<Core.Values.SketchValue>(results[node.Id]);
            }

            // Of which the solve alone, and the faces and the warning of crossings once solved.
            var solving = Stopwatch.StartNew();
            var solution = SketchInput.Of(node).Input!.Solve(new Dictionary<string, Core.Values.Value>()).Solved!.Value.Value;
            var solveOnly = solving.Elapsed.TotalMilliseconds;
            var crossing = Stopwatch.StartNew();
            _ = Crossings.Of(SketchInput.Of(node).Input!.Profile.Order(StringComparer.Ordinal), solution);
            var crossingsOnly = crossing.Elapsed.TotalMilliseconds;
            store.Dispatch(_ => Commands.Opened(graph, "costs.swarf"));
            store.Dispatch(s => SketchCommands.Enter(s, node.Id));
            await store.Settle();
            var view = Stopwatch.StartNew();
            Assert.NotNull(SketchView.Of(store.State with { Results = new Dictionary<NodeId, Core.Values.Value>(store.State.Results) }, node.Id));
            var drawn = view.Elapsed.TotalMilliseconds;
            store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Line));
            var move = Stopwatch.StartNew();
            for (var i = 0; i < 100; i++)
            {
                SketchCommands.Preview(store.State, new Point2D(i * 3.1, 2.2), 1, snapping: true);
            }

            TestContext.Current.TestOutputHelper?.WriteLine(Line($"{name}: evaluated in {best:0.0} ms (the solve {solveOnly:0.0}, the crossings {crossingsOnly:0.0}), its view in {drawn:0.0} ms, a pointer's move {move.Elapsed.TotalMilliseconds / 100:0.00} ms"));
        }
    }
}
