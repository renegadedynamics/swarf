using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A line pattern's spacing in the inspector (C20, Kerf request 36, draft 38): emptied, it is taken out, so it is driven, set
/// by the sketch's solve, as a dimension without a value is; typed again, it is given.
/// </summary>
public sealed class SketchCopiesUiTests
{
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

    [AvaloniaFact]
    public async Task A_line_patterns_spacing_emptied_in_the_inspector_is_driven_and_typed_again_is_given()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 1200, Content = view };
        window.Show();
        var sketch = SketchNodes.Create("circle hole (10, 10) 3\nfix hole\npattern-line row of hole count 3 spacing 10 mm");
        var row = SketchNodes.NodesOf(sketch).First(n => n.Name == "row");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(sketch), "row.swarf") with { Selected = row.Id });
        await Settle(view);

        TextBox Box() => view.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "Edit.spacing");
        void Commit(string text)
        {
            var box = Box();
            box.Focus();
            box.Text = text;
            view.GetVisualDescendants().OfType<GraphPanel>().Single().Focus();
        }

        Commit("");
        await Settle(view);
        string Text() => SketchNodes.Text(view.Store.State.Graph.Nodes[0]).Text;
        Assert.Contains("pattern-line row of hole count 3", Text(), StringComparison.Ordinal);
        Assert.DoesNotContain("spacing", Text(), StringComparison.Ordinal);

        Commit("12 mm");
        await Settle(view);
        Assert.Contains("pattern-line row of hole count 3 spacing 12 mm", Text(), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("50 mm", "50", 110)]
    [InlineData("-10 mm", "-10", -10)]
    public async Task A_spacing_emptied_keeps_the_row_where_it_was_storing_its_step_and_undo_and_a_spacing_typed_again_take_the_step_away(string spacing, string step, double last)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 1200, Content = view };
        window.Show();
        var sketch = SketchNodes.Create($"circle hole (10, 10) 3\nfix hole\npattern-line row of hole count 3 spacing {spacing}");
        var row = SketchNodes.NodesOf(sketch).First(n => n.Name == "row");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(sketch), "row.swarf") with { Selected = row.Id });
        await Settle(view);
        string Text() => SketchNodes.Text(view.Store.State.Graph.Nodes[0]).Text;
        double Last() => ((Kerf.Sketching.SketchCircle)SketchView.Of(view.Store.State, view.Store.State.Graph.Nodes[0].Id)!.Solution.Entity("row[2]/hole")).Center.X;
        void Commit(string text)
        {
            var box = view.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "Edit.spacing");
            box.Focus();
            box.Text = text;
            view.GetVisualDescendants().OfType<GraphPanel>().Single().Focus();
        }

        Assert.Equal(last, Last(), 6);
        Commit("");
        await Settle(view);
        Assert.Contains($"pattern-line row of hole count 3 step {step} mm", Text(), StringComparison.Ordinal);
        Assert.Equal(last, Last(), 6); // nothing moved

        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.Contains($"pattern-line row of hole count 3 spacing {spacing}", Text(), StringComparison.Ordinal);
        Assert.DoesNotContain("step", Text(), StringComparison.Ordinal);

        Commit("");
        await Settle(view);
        Commit("12 mm");
        await Settle(view);
        Assert.Contains("pattern-line row of hole count 3 spacing 12 mm", Text(), StringComparison.Ordinal);
        Assert.DoesNotContain("step", Text(), StringComparison.Ordinal);
        window.Close();
    }
}
