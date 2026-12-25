using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The app's surfaces outside a node say Kerf's warnings (warnings PR B): Measure, the inspector and the graph's row. A
/// volume's warning, kept with its figure, is raised by a rule for a size no other test uses, as Kerf raises one into
/// whatever is open where the measure runs; a Move after the box says nothing of it, so only the surfaces can.
/// </summary>
public sealed class SurfaceWarningsUiTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Op(string id, string name, params (string, Argument)[] args) => Node.Create(id, Registry.Default.Find(id)!.Version, args).WithName(name);

    private static Diagnostic Warning(string words) => Diagnostic.Warning(new DiagnosticCode("measurement.surface-test"), words);

    private static Graph Moved(double length, string words)
    {
        Volumes.WarnsWhen.Value = (shape => shape.Bounds().Value is var b && !b.IsEmpty && Math.Abs(b.Size.X - length) < 1e-9 && Math.Abs(b.Size.Y - 3.19) < 1e-9,
                                   [Warning(words)]);

        var box = Op("part.box", "box", ("length", Mm(length)), ("width", Mm(3.19)), ("height", Mm(2.9)));
        return Graph.Of(box, Op("op.move", "moved", ("shape", new NodeReference(box.Id)), ("by", Literals.Vector(5, 0, 0))));
    }

    [Fact]
    public async Task Measure_says_a_figures_warning_and_what_a_box_would_raise_each_once()
    {
        const string words = "The surfaces' box measure warned (Measure).";
        var graph = Moved(31.81, words);
        var results = await new Core.Evaluation.Evaluator().Evaluate(graph, Token);
        var moved = ((PartValue)results[graph.Nodes[^1].Id]).Part;
        using (KerfSeam.Raising(Warning("Raised as a box would (Measure).")))
        {
            var m = Measuring.Overall(moved, Settings.Default, "moved");
            Assert.Single(m.Warnings, w => w.Contains(words, StringComparison.Ordinal));
            Assert.Single(m.Warnings, w => w.Contains("Raised as a box would (Measure).", StringComparison.Ordinal) && w.EndsWith("(measurement.surface-test)", StringComparison.Ordinal));
            Assert.Contains("(Kerf warned)", m.Readings.Single(r => r.Label == "Volume").Figures[0].Text, StringComparison.Ordinal);

            Assert.DoesNotContain(HowSure.AddedUp, m.Sure);

            var picked = Measuring.Picks(moved, [new Scene.ElementRef(graph.Nodes[^1].Id.Value, Scene.ElementKind.Face, 0)], Settings.Default, "moved");
            Assert.Single(picked.Warnings, w => w.Contains("Raised as a box would (Measure).", StringComparison.Ordinal));
        }
    }

    private static async Task Settle(MainView view, Func<bool>? until = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, Token);
            Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The app didn't settle.");
            }
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || (until is not null && !until()));
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    [AvaloniaFact]
    public async Task The_inspector_and_the_graphs_row_say_the_volumes_warning_of_a_move_that_said_none()
    {
        const string words = "The surfaces' box measure warned (inspector).";
        var store = new AppStore(OnUi.Post());
        var view = new MainView(store, new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        try
        {
            store.Dispatch(_ => Commands.Opened(Moved(31.82, words), "moved.swarf"));
            await Settle(view);
            var move = store.State.Graph.Nodes[^1];
            Assert.Empty(store.State.ResultOf(move.Id)!.Warnings); // the Move said nothing of it (PR A)
            store.Dispatch(s => Commands.Select(s, move.Id));
            await Settle(view, () => view.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Name == "Property.warning.0"));

            var said = Find<TextBlock>(view, "Property.warning.0").Text!;
            Assert.Equal($"Kerf warns about this volume. Kerf: {words} (measurement.surface-test)", said);
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "Property.warning.1");
            Assert.Contains("(Kerf warned)", Find<TextBlock>(view, "Property.Volume").Text, StringComparison.Ordinal);
            // How closely a volume is added up isn't said of one Kerf warned of.
            Find<Button>(view, "Property.howSure").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Settle(view, () => view.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Name == "Property.howSure.said"));
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "Property.howSure.more");

            // The row's figure is marked, with Kerf's words on hover, though the node warned of nothing.
            var marked = Find<DockPanel>(view, "VolumeWarned");
            Assert.Contains(words, ((TextBlock)ToolTip.GetTip(marked)!).Text, StringComparison.Ordinal);
            // Read aloud once, by the figure's own mark, not again in words of the row's.
            var words2 = GraphPanel.RowWords(store.State, move, 1, "Move", 0, []);
            Assert.Equal(1, words2.Split("Kerf warned").Length - 1);
        }
        finally
        {
            window.Close();
        }
    }
}
