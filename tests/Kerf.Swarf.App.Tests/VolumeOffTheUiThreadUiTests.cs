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

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A solid's volume measured finely (Volumes: the leaning bowl turned from a spline and shelled outside, whose volume Kerf's
/// usual measure gives 0.15% low) is measured by the evaluator, off the app's thread, and the graph and the inspector show
/// it once measured, never measuring it themselves: the first measure can take seconds, which on the app's thread froze it.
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

    [AvaloniaFact]
    public async Task The_graph_and_the_inspector_show_a_shells_fine_volume_measured_off_the_app_thread()
    {
        var ui = Environment.CurrentManagedThreadId;
        var threads = new System.Collections.Concurrent.ConcurrentBag<int>();
        void Seen(int thread) => threads.Add(thread); // the thread that asked for a fine measure
        Volumes.Measuring += Seen;
        try
        {
            var sketch = SketchNodes.Create("""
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
            var turned = Op("op.revolve", "bowl", ("sketch", new NodeReference(sketch.Id)));
            var top = new Selector(Core.Selection.Selects.Faces, new NodeReference(turned.Id), Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Y).Last()"), null);
            var shell = Op("op.shell", "cup", ("openings", top), ("thickness", new Literal(new NumberValue(0.5, Dimension.Length))),
                           ("side", new Literal(new ChoiceValue("outside"))));

            var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
            var window = new Window { Width = 1440, Height = 1200, Content = view };
            window.Show();
            view.Store.Dispatch(_ => Commands.Opened(Graph.Of(sketch, turned, shell), "cup.swarf"));
            await Settle(view);
            view.Store.Dispatch(s => Commands.Select(s, shell.Id));
            await Settle(view);

            // Measured, and never asked for on the app's thread (which would wait seconds for it).
            Assert.NotEmpty(threads);
            Assert.DoesNotContain(ui, threads);

            // Shown, the fine figure, in the graph's row and the inspector; never working, and never Kerf's usual figure.
            var cup = Assert.IsType<PartValue>(view.Store.State.ResultOf(shell.Id)).Part;
            var fine = Assert.NotNull(Volumes.Shown(cup));
            var settings = view.Store.State.Graph.Settings;
            var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(b => b.Text ?? "").ToList();
            Assert.Contains(texts, x => x.Contains(settings.Volume(fine.Value), StringComparison.Ordinal));
            var row = NodeText.Output(new PartValue(cup), "op.shell", settings);
            Assert.StartsWith("solid, ", row, StringComparison.Ordinal);
            Assert.DoesNotContain("working…", row, StringComparison.Ordinal);
            Assert.Contains(texts, x => x.Contains(row, StringComparison.Ordinal));
            Assert.DoesNotContain(texts, x => x.Contains("working…", StringComparison.Ordinal));
            Assert.DoesNotContain(texts, x => x.Contains(NumberValue.Format(cup.Volume), StringComparison.Ordinal));
            Assert.DoesNotContain(ui, threads);
            window.Close();
        }
        finally
        {
            Volumes.Measuring -= Seen;
        }
    }
}
