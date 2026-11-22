using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Suppress through the app's controls (D2 of docs/format-4.md, "Suppress"): the inspector's switch, the key, the
/// palette; the rows, plainly different and naming the root of what is off; the view's bar counting what is off, a
/// press selecting each; what the view shows; and undo.
/// </summary>
public sealed class SuppressUiTests
{
    private readonly FakeFiles _files = new();

    private (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), _files);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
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

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static bool Has(Visual root, string name) => root.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible);

    private static async Task<(Window, MainView, NodeId Plate, NodeId Sketch, NodeId Peg)> Model(SuppressUiTests test)
    {
        var (window, view) = test.Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        await Settle(view);
        var plate = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.Rename(s, plate, "plate"));
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(4)).WithName("boss");
        var peg = Node.Create("op.extrude", 1, ("profile", new NodeReference(sketch.Id)), ("distance", new Literal(new NumberValue(5, Dimension.Length)))).WithName("peg");
        view.Store.Dispatch(s => Commands.Edit(s, s.Graph.Append(sketch).Append(peg), peg.Id));
        await Settle(view);
        return (window, view, plate, sketch.Id, peg.Id);
    }

    [AvaloniaFact]
    public async Task The_switch_suppresses_the_rows_say_so_and_the_bar_counts_and_selects_them()
    {
        var (_, view, plate, sketch, peg) = await Model(this);
        view.Store.Dispatch(s => Commands.Select(s, sketch));
        await Settle(view);
        Find<CheckBox>(view, "Edit.suppressed").IsChecked = true;
        await Settle(view);

        var s = view.Store.State;
        Assert.True(s.Graph[sketch].Suppressed);
        Assert.Equal(new OffValue(sketch, null), s.ResultOf(peg));
        Assert.True(Has(view, "Suppressed2"));
        Assert.True(Has(view, "OffWith3"));
        var rows = view.GetVisualDescendants().OfType<Control>().Where(c => c.Name is "Suppressed2" or "OffWith3").ToList();
        Assert.Contains(rows, r => r.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "off with boss"));
        Assert.Contains("suppressed", AutomationProperties.GetName(Rows(view).First(r => Equals(r.Key, sketch))), StringComparison.Ordinal);
        Assert.Contains("off with boss", AutomationProperties.GetName(Rows(view).First(r => Equals(r.Key, peg))), StringComparison.Ordinal);
        Assert.DoesNotContain(Problems.Of(s).Items, p => p.Kind == ProblemKind.Error);

        // The bar: how many, and a press selects the next.
        var count = Find<Button>(view, "SuppressedCount");
        Assert.True(count.IsVisible);
        Assert.Equal("1 node suppressed, 1 off with it", Find<TextBlock>(view, "SuppressedCountText").Text);
        view.Store.Dispatch(st => Commands.Select(st, plate));
        count.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.Equal(sketch, view.Store.State.Selected);

        // Undo puts it back on, as any edit.
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.False(view.Store.State.Graph[sketch].Suppressed);
        Assert.IsType<PartValue>(view.Store.State.ResultOf(peg));
        Assert.False(Find<Button>(view, "SuppressedCount").IsVisible);
    }

    [AvaloniaFact]
    public async Task Ctrl_E_switches_the_selected_node_and_a_selected_fillet_shows_what_it_hands_on()
    {
        var (window, view, plate, _, _) = await Model(this);
        view.Store.Dispatch(s => Commands.Select(s, plate));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.move"));
        await Settle(view);
        var moved = view.Store.State.Selected!.Value;
        window.KeyPress(Key.E, RawInputModifiers.Control, PhysicalKey.E, null);
        await Settle(view);
        var s = view.Store.State;
        Assert.True(s.Graph[moved].Suppressed);
        Assert.Same(s.ResultOf(plate), Assert.IsType<OffValue>(s.ResultOf(moved)).Passed);
        Assert.Contains("is suppressed; showing the model without it", State.Shown.For(s)!.Note, StringComparison.Ordinal);
        Assert.True(Has(view, "OffNote"));
        window.KeyPress(Key.E, RawInputModifiers.Control, PhysicalKey.E, null);
        await Settle(view);
        Assert.False(view.Store.State.Graph[moved].Suppressed);
    }

    private static IEnumerable<ListRow> Rows(MainView view) => view.GetVisualDescendants().OfType<ListRow>();
}
