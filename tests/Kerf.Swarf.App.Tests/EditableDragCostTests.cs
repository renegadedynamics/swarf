using System.Diagnostics;
using System.Globalization;
using System.Text;
using Kerf.Geometry;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What dragging a drawing made editable costs, by its size: the grab, each step's solve, and the faces worked out for a
/// step under each Faces from. A report, off by default (<c>SWARF_EDITABLE_COST=1</c>), never a bound held by the clock;
/// the figures chose <see cref="Views.ModelView.LargeSketch"/>, past which a drag shows the curves alone.
/// </summary>
public sealed class EditableDragCostTests(ITestOutputHelper output)
{
    private static string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);

    // So many 2 mm squares in a grid, each a closed polyline, a Ø1 hole in every other one.
    private static string Squares(int n)
    {
        var text = new StringBuilder("0\r\nSECTION\r\n2\r\nHEADER\r\n9\r\n$INSUNITS\r\n70\r\n4\r\n0\r\nENDSEC\r\n0\r\nSECTION\r\n2\r\nENTITIES\r\n");
        for (var i = 0; i < n; i++)
        {
            var (x, y) = (i % 25 * 4.0, i / 25 * 4.0);
            text.Append("0\r\nLWPOLYLINE\r\n90\r\n4\r\n70\r\n1\r\n");
            foreach (var (px, py) in new[] { (x, y), (x + 3, y), (x + 3, y + 3), (x, y + 3) })
            {
                text.Append($"10\r\n{N(px)}\r\n20\r\n{N(py)}\r\n");
            }

            if (i % 2 == 0)
            {
                text.Append($"0\r\nCIRCLE\r\n10\r\n{N(x + 1.5)}\r\n20\r\n{N(y + 1.5)}\r\n40\r\n0.5\r\n");
            }
        }

        return text.Append("0\r\nENDSEC\r\n0\r\nEOF\r\n").ToString();
    }

    [Fact]
    public async Task Report()
    {
        if (Environment.GetEnvironmentVariable("SWARF_EDITABLE_COST") != "1")
        {
            return;
        }

        foreach (var n in new[] { 20, 40, 60, 120, 400 })
        {
            var import = Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Literal(ImportFiles.Embedded("s.dxf", Encoding.ASCII.GetBytes(Squares(n))))));
            var (made, refused) = EditableDrawing.Of(import, TestContext.Current.CancellationToken);
            if (made is null)
            {
                output.WriteLine($"{n} squares: refused {refused!.Code}");
                continue;
            }

            var store = new PumpedStore();
            store.Dispatch(_ => Commands.Opened(Graph.Of(made.Sketch), "s.swarf"));
            store.Dispatch(s => SketchCommands.Enter(s, made.Sketch.Id));
            await store.Settle();
            // The view draws the sketch's marks on entering sketch mode, which solves it once and keeps it: what a press grabs
            // from is that, so the first solve is timed apart from the grab.
            var watch = Stopwatch.StartNew();
            _ = SketchView.Of(store.State, made.Sketch.Id);
            var drawing = watch.Elapsed.TotalMilliseconds;
            watch.Restart();
            var grab = SketchCommands.Grab(store.State, new Point2D(0, 0), tolerance: 0.1)!;
            var grabbing = watch.Elapsed.TotalMilliseconds;
            var (steps, paths, regions) = (new List<double>(), new List<double>(), new List<double>());
            for (var i = 1; i <= 5; i++)
            {
                watch.Restart();
                grab = SketchCommands.DragTo(grab, new Point2D(-0.1 * i, -0.05 * i));
                steps.Add(watch.Elapsed.TotalMilliseconds);
                watch.Restart();
                _ = ConstrainedSketches.Faces(grab.Drawing, grab.Solution, everyClosedPath: true);
                paths.Add(watch.Elapsed.TotalMilliseconds);
                watch.Restart();
                _ = ConstrainedSketches.Faces(grab.Drawing, grab.Solution, everyClosedPath: false);
                regions.Add(watch.Elapsed.TotalMilliseconds);
            }

            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{n} squares, {made.Tally.Curves} curves: sketch mode's first solve {drawing:0} ms; grab {grabbing:0} ms; a step's solve {steps.Skip(1).Average():0} ms; faces by Every closed path {paths.Skip(1).Average():0} ms, by Every region {regions.Skip(1).Average():0} ms"));
        }
    }
}
