using System.Diagnostics;
using System.Globalization;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What Make editable costs on large drawings, and what the sketch it makes then costs to work out: a report, off by default
/// (<c>SWARF_EDITABLE_COST=1</c>), never a bound held by the clock. The figures chose <see cref="EditableDrawing.MaxCurves"/>.
/// </summary>
public sealed class EditableCostTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);

    // So many squares in a grid, each four LINEs, as a laser file of separate parts; and so many cubic Béziers round blobs.
    private static string Squares(int n) => EditableDrawingTests.Dxf(string.Concat(Enumerable.Range(0, n).Select(i =>
    {
        var (x, y) = (i % 50 * 3.0, i / 50 * 3.0);
        return EditableDrawingTests.Line((x, y), (x + 2, y)) + EditableDrawingTests.Line((x + 2, y), (x + 2, y + 2)) +
               EditableDrawingTests.Line((x + 2, y + 2), (x, y + 2)) + EditableDrawingTests.Line((x, y + 2), (x, y));
    })));

    private static string Blobs(int n) => EditableDrawingTests.Svg(string.Concat(Enumerable.Range(0, n).Select(i =>
    {
        var (x, y) = (i % 25 * 4.0, i / 25 * 4.0);
        return $"<path d=\"M{N(x)} {N(y)} C {N(x + 1)} {N(y - 1)} {N(x + 2)} {N(y - 1)} {N(x + 3)} {N(y)} C {N(x + 3)} {N(y + 2)} {N(x)} {N(y + 2)} {N(x)} {N(y)} Z\"/>";
    })), 120);

    [Fact]
    public async Task Report()
    {
        if (Environment.GetEnvironmentVariable("SWARF_EDITABLE_COST") != "1")
        {
            return;
        }

        foreach (var (label, text, name) in new[]
                 {
                     ("100 squares (400 lines)", Squares(100), "s.dxf"), ("250 squares (1,000 lines)", Squares(250), "s.dxf"),
                     ("500 squares (2,000 lines)", Squares(500), "s.dxf"), ("250 blobs (500 splines)", Blobs(250), "b.svg"),
                     ("1,000 blobs (2,000 splines)", Blobs(1000), "b.svg"),
                 })
        {
            var import = EditableDrawingTests.Import(name, text);
            var watch = Stopwatch.StartNew();
            var (made, refused) = EditableDrawing.Of(import, Token);
            var making = watch.Elapsed.TotalSeconds;
            if (made is null)
            {
                output.WriteLine($"{label}: refused, {refused!.Code}, {making:0.00} s");
                continue;
            }

            watch.Restart();
            var results = await new Evaluator { Caches = false }.Evaluate(Graph.Of(made.Sketch), Token);
            output.WriteLine($"{label}: made in {making:0.00} s; the sketch worked out in {watch.Elapsed.TotalSeconds:0.00} s ({results[made.Sketch.Id].Kind})");
        }

        // The second review: a plate with many holes by Every closed path against Every region (12.5 s against 0.9 s for
        // 1,600 holes then); the target, within twice Every region.
        foreach (var holes in new[] { 100, 400, 1600 })
        {
            var side = (int)Math.Sqrt(holes);
            var text = string.Join('\n', new[]
                {
                    "line b (0, 0) (100, 0)", "line r (100, 0) (100, 100)", "line t (100, 100) (0, 100)", "line l (0, 100) (0, 0)",
                    "coincident b.end r.start", "coincident r.end t.start", "coincident t.end l.start", "coincident l.end b.start",
                }.Concat(Enumerable.Range(0, holes).Select(k =>
                    string.Create(CultureInfo.InvariantCulture, $"circle h{k} ({(100.0 / side * ((k % side) + 0.5)):R}, {(100.0 / side * ((k / side) + 0.5)):R}) {(100.0 / side * 0.16):R}"))));
            var times = new List<double>();
            foreach (var paths in new[] { false, true })
            {
                var node = Sketching.SketchNodes.Create(text);
                if (paths)
                {
                    node = node.WithArgument(Sketching.SketchNodes.FacesFrom, new Literal(new Values.ChoiceValue(Sketching.SketchNodes.ClosedPaths)));
                }

                // Twice, the second timed: the first pays for what loads once.
                for (var run = 0; run < 2; run++)
                {
                    var watch = Stopwatch.StartNew();
                    var value = (await new Evaluator { Caches = false }.Evaluate(Graph.Of(node), Token))[node.Id];
                    if (run == 1)
                    {
                        times.Add(watch.Elapsed.TotalSeconds);
                        output.WriteLine($"{holes:N0} holes in a plate by {(paths ? "Every closed path" : "Every region")}: {watch.Elapsed.TotalSeconds:0.00} s ({value.Kind}{(value is Values.SketchValue s ? $", {s.Sketch.Faces().Count} faces" : "")})");
                    }
                }
            }

            output.WriteLine($"   Every closed path takes {times[1] / times[0]:0.0} times Every region's time");
        }
    }
}
