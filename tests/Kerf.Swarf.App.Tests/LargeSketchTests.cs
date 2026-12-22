using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A large sketch (a drawing of up to 2,000 curves made editable) opened and shown in the app: the review of 23 November
/// 2026 found 400 curves took 10 s and 1,800 more than two minutes, the UI thread held throughout. The cause: the store
/// published each of the sketch's nodes' results as it came, copying every result each time, and the graph's rows were
/// drawn again for each, the sketch's summary written afresh from its thousands of nodes every time. Now partial results
/// are published one at a time, the latest together, and a sketch's summary is kept for its graph. A guard that counts,
/// never times, and doesn't depend on when the threads run; and a report, off by default (<c>SWARF_EDITABLE_COST=1</c>).
/// </summary>
public sealed class LargeSketchTests(ITestOutputHelper output)
{
    private static string I(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    // A plate of so many straight sides round a hole, made editable: the review's drawing.
    private static Node Plate(int curves)
    {
        var sides = curves - 1;
        var outline = I($"0\r\nLWPOLYLINE\r\n90\r\n{sides}\r\n70\r\n1\r\n") +
                      string.Concat(Enumerable.Range(0, sides).Select(i => I($"10\r\n{50 * Math.Cos(2 * Math.PI * i / sides):R}\r\n20\r\n{50 * Math.Sin(2 * Math.PI * i / sides):R}\r\n")));
        var dxf = "0\r\nSECTION\r\n2\r\nHEADER\r\n9\r\n$INSUNITS\r\n70\r\n4\r\n0\r\nENDSEC\r\n0\r\nSECTION\r\n2\r\nENTITIES\r\n" + outline +
                  "0\r\nCIRCLE\r\n10\r\n0\r\n20\r\n0\r\n40\r\n10\r\n0\r\nENDSEC\r\n0\r\nEOF\r\n";
        var import = Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Literal(Core.Imports.ImportFiles.Embedded("big.dxf", Encoding.ASCII.GetBytes(dxf))))).WithName("big");
        return Core.Imports.EditableDrawing.Of(import, TestContext.Current.CancellationToken).Made!.Sketch;
    }

    [Fact]
    public async Task A_sketch_of_hundreds_of_curves_is_published_together_while_the_UI_thread_is_busy_not_one_for_each_of_its_nodes()
    {
        var sketch = Plate(400);
        var extrude = Node.Create("op.extrude", 1, ("profile", new NodeReference(sketch.Id)), ("distance", new Literal(new NumberValue(5, Dimension.Length))));
        var store = new PumpedStore();
        var published = 0;
        store.Store.Changed += (before, after) => published += ReferenceEquals(before.Results, after.Results) ? 0 : 1;
        store.Dispatch(_ => Commands.Opened(Graph.Of(sketch, extrude), "big.swarf"));
        published = 0; // opening it showed it with no results
        // The UI thread is busy with something else until the run has finished: its 1,200 nodes' results are then one
        // publication, and the finished run's another. How many there are where the UI thread is free between depends on how
        // often it looks (5 to 397 were seen), which is right: each is shown as soon as there is time to. What must not be
        // is a queue of them, each drawn in turn, so what waits is counted. (The second post is the finished run's only if
        // results that come while one waits join it; where they don't, the rest of them are published too, and counted.)
        while (store.Waiting < 2)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        await store.Settle();
        Assert.IsType<PartValue>(store.State.ResultOf(extrude.Id));
        Assert.Equal(2, published);

        // Its summary, written once for the graph, however often its row is drawn.
        var node = store.State.Graph.Find(sketch.Id)!.Node;
        Assert.Same(NodeText.Describe(store.State.Graph, store.Store.Registry, node), NodeText.Describe(store.State.Graph, store.Store.Registry, node));
    }

    [AvaloniaFact]
    public async Task Report()
    {
        if (Environment.GetEnvironmentVariable("SWARF_EDITABLE_COST") != "1")
        {
            return;
        }

        foreach (var curves in new[] { 10, 400, 1_800, 2_000 })
        {
            var sketch = Plate(curves);
            var extrude = Node.Create("op.extrude", 1, ("profile", new NodeReference(sketch.Id)), ("distance", new Literal(new NumberValue(5, Dimension.Length))));
            var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
            var window = new Window { Width = 1440, Height = 900, Content = view };
            window.Show();
            var total = Stopwatch.StartNew();
            var (jobs, longest) = (0.0, 0.0);
            view.Store.Dispatch(_ => Commands.Opened(Graph.Of(sketch, extrude), "big.swarf"));
            var deadline = DateTime.UtcNow.AddSeconds(120);
            while (DateTime.UtcNow < deadline)
            {
                var w = Stopwatch.StartNew();
                Dispatcher.UIThread.RunJobs();
                (jobs, longest) = (jobs + w.Elapsed.TotalMilliseconds, Math.Max(longest, w.Elapsed.TotalMilliseconds));
                await Task.Delay(10, TestContext.Current.CancellationToken);
                if (view.Store.Idle.IsCompleted && view.Model.Shown.IsCompleted && view.Store.State.ResultOf(extrude.Id) is not null)
                {
                    break;
                }
            }

            var opened = total.ElapsedMilliseconds;
            view.Store.Dispatch(s => s with { Selected = sketch.Id });
            total.Restart();
            while (DateTime.UtcNow < deadline && !(view.Store.Idle.IsCompleted && view.Model.Shown.IsCompleted))
            {
                var w = Stopwatch.StartNew();
                Dispatcher.UIThread.RunJobs();
                (jobs, longest) = (jobs + w.Elapsed.TotalMilliseconds, Math.Max(longest, w.Elapsed.TotalMilliseconds));
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }

            output.WriteLine(I($"{curves} curves: opened and shown in {opened} ms, the sketch selected and shown in {total.ElapsedMilliseconds} ms; the UI thread busy {jobs:0} ms in all, at most {longest:0} ms at a time"));
            window.Close();
        }
    }
}
