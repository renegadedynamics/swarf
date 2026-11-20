using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// F7 in the app (docs/format-4.md, D6 and D7): no selection is chosen for the maker, and rules are offered in its
/// place, each with what it would select; and where a selection has changed, the view marks where it was beside where it
/// is, with a legend, in both themes. Through the app's controls, on Avalonia's headless platform (no window opens).
/// </summary>
public sealed class RulesAndRememberingUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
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

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

    [AvaloniaFact]
    public async Task A_new_fillet_rounds_nothing_until_a_rule_is_chosen_from_those_offered_with_their_counts()
    {
        var (_, view) = Open();
        // A drilled plate: its top edges are the four lines and the bore's mouth, which a chosen-for-you "top edges"
        // rounded together (D7's case).
        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
        var bore = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(40)), ("origin", new Literal(new ChoiceValue("centre")))).WithName("bore");
        var drilled = N("op.cut", ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(bore.Id))).WithName("drilled");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, bore, drilled), "rules.swarf"));
        await Settle(view);
        view.Store.Dispatch(s => Commands.AddNode(Commands.Select(s, drilled.Id), view.Store.Registry, "op.fillet"));
        await Settle(view);

        var fillet = view.Store.State.Graph.Nodes[^1];
        Assert.Null(Sel.In(fillet).Steps); // nothing chosen for the maker
        Assert.Equal(new NodeReference(drilled.Id), Sel.Of(fillet));
        Assert.Equal(BuiltIn.NothingChosen, Assert.Single(view.Store.State.ResultOf(fillet.Id)!.Warnings).Code);

        // The rules offered, each with what it would select of the drilled plate; the outer edges of the top first.
        var outer = Find<Button>(view, "Suggestion.edges.1");
        Assert.Equal("Outer edges of the top faces · 4", ((outer.Content as TextBlock)?.Text) ?? outer.Content?.ToString());
        var top = Find<Button>(view, "Suggestion.edges.2");
        Assert.Equal("Top edges · 5", ((top.Content as TextBlock)?.Text) ?? top.Content?.ToString());
        Assert.NotNull(Find<Button>(view, "All.edges"));

        Click(outer);
        await Settle(view);
        var chosen = Sel.In(view.Store.State.Graph[fillet.Id]);
        Assert.IsType<OfStep>(Assert.Single(chosen.Steps!.Steps));
        Assert.Equal(4, chosen.Expect!.Count); // owed, and paid by the graph it was chosen in
        Assert.Empty(view.Store.State.ResultOf(fillet.Id)!.Warnings);
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task A_changed_selection_marks_where_it_was_beside_where_it_is_with_a_legend(string theme)
    {
        var (window, view) = Open();
        window.RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        // A fillet that remembers the box's top edges, where its rule now gives the bottom ones.
        var box = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(20))).WithName("box");
        var remembered = Sel.Remembered(40, 30, 20, ".GroupBy(Axis.Z).Last()");
        var fillet = N("op.fillet", ("edges", State.Selectors.Make(Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).First()"), new NodeReference(box.Id), remembered)),
            ("radius", Mm(2))).WithName("eased");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(box, fillet), "marks.swarf"));
        await Settle(view);
        view.Store.Dispatch(s => Commands.Select(s, fillet.Id));
        await Settle(view);

        var warning = Assert.Single(view.Store.State.ResultOf(fillet.Id)!.Warnings);
        Assert.Equal(BuiltIn.SelectionChanged, warning.Code);
        Assert.Contains("in place of the one through", warning.Message); // what is selected in place of what, never "moved"
        Assert.Equal(4, warning.Where.Count(p => p.Source == PlaceSource.WasSelected));
        Assert.Equal(4, warning.Where.Count(p => p.Source == PlaceSource.NowSelected));

        // In the view: where it was, as points, dashed and quieter; what it selects now, solid; never colour alone.
        var marks = view.Model.Session.ProblemMarks;
        Assert.Equal(8, marks.Count);
        Assert.Equal(4, marks.Count(m => m.Given && m.Element is null));
        Assert.Equal(4, marks.Count(m => !m.Given));
        Assert.NotEqual(marks.First(m => m.Given).Colour, marks.First(m => !m.Given).Colour);
        var legend = view.Model.Session.Legend;
        Assert.Contains(legend, l => l.Text.EndsWith("what its selector selects now, unlike when it was made", StringComparison.Ordinal) && !l.Given);
        Assert.Contains(legend, l => l.Text.EndsWith("where that selection was when its selector was made", StringComparison.Ordinal) && l.Given);
        Assert.DoesNotContain(legend, l => l.Text.Contains("not on the shape shown", StringComparison.Ordinal)); // where it was is a point, not lost
    }
}
