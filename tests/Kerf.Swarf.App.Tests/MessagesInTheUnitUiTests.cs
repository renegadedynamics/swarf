using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What the app shows of a message is in the document's own unit (owner, 23 December 2026), and changing the unit changes
/// the words at once with the model not worked out again: no length's mark (<see cref="InWords"/>) is ever left in what is
/// shown, whatever shows it.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(100, "Every kept problem opened in the view in inches (23 December 2026).")]
public sealed class MessagesInTheUnitUiTests
{
    private const int Slices = 6;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // A box, and a fillet too large for it.
    private static Graph TooRound(out Node box, out Node fillet)
    {
        box = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10)));
        fillet = Node.Create("op.fillet", 1, ("edges", new Selector(Selects.Edges, new NodeReference(box.Id), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)), ("radius", Mm(50)));
        var registry = Core.Operations.Registry.Default;
        (box, fillet) = (box with { Version = registry.Find("part.box")!.Version }, fillet with { Version = registry.Find("op.fillet")!.Version });
        return Graph.Of(box, fillet);
    }

    [Fact]
    public async Task ChangingTheUnitChangesTheWordsWithNothingWorkedOutAgain()
    {
        var evaluator = new Core.Evaluation.Evaluator(Core.Operations.Registry.Default);
        var store = new AppStore(a => a(), evaluator: evaluator);
        var graph = TooRound(out var box, out var fillet);
        store.Dispatch(_ => Commands.Opened(graph, "round.swarf"));
        await store.Idle.WaitAsync(Token);
        var (solid, failed) = (store.State.Results[box.Id], Assert.IsType<ErrorValue>(store.State.Results[fillet.Id]));
        var mm = Assert.IsType<ErrorValue>(store.State.ResultOf(fillet.Id));
        Assert.Contains(" mm", mm.Message, StringComparison.Ordinal);

        var worked = evaluator.Computations;

        store.Dispatch(s => Commands.SetLengthUnit(s, NumberUnit.Inch));
        await store.Idle.WaitAsync(Token);
        // Nothing worked out again, and the very results there were: the evaluator never knows the unit.
        Assert.Equal(worked, evaluator.Computations);
        Assert.Same(solid, store.State.Results[box.Id]);
        Assert.Equal(failed.Carrying, Assert.IsType<ErrorValue>(store.State.Results[fillet.Id]).Carrying);
        var inch = Assert.IsType<ErrorValue>(store.State.ResultOf(fillet.Id));
        Assert.DoesNotContain(" mm", inch.Message + inch.Try, StringComparison.Ordinal);
        Assert.Contains(" in", inch.Message, StringComparison.Ordinal);
        Assert.Equal(InWords.In(failed.Carrying.Message, NumberUnit.Inch), inch.Message);

        store.Dispatch(Commands.Undo);
        await store.Idle.WaitAsync(Token);
        Assert.Equal(mm.Message, Assert.IsType<ErrorValue>(store.State.ResultOf(fillet.Id)).Message);
        Assert.Equal(worked, evaluator.Computations);
    }

    [Fact]
    public void ARefusalIsInTheDocumentsUnitAndANameInItIsLeftAlone()
    {
        var refused = AppState.Empty with { Refusal = $"{InWords.AsTyped("plate 10 mm")} is {InWords.Figure(25.4, "25.4")} mm long" };
        Assert.Equal("plate 10 mm is 25.4 mm long", refused.Refusal);
        Assert.Equal("plate 10 mm is 1 in long", Commands.SetLengthUnit(refused, NumberUnit.Inch).Refusal ?? (refused with { Graph = refused.Graph with { Settings = new(NumberUnit.Inch) } }).Refusal);
    }

    // What is said under a number's box isn't a result's message but the parameter's own check, made as the box is drawn.
    [AvaloniaFact]
    public async Task ANumberOutOfItsBoundsIsSaidUnderItsBoxInTheDocumentsUnit()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var graph = TooRound(out var box, out _);
        view.Store.Dispatch(_ => Commands.Opened(graph.Replace(box.WithArgument("length", Mm(-50.8))), "less.swarf"));
        view.Store.Dispatch(s => Commands.Select(s, box.Id));
        await FocusKeysUiTests.Settle(window, view);
        Assert.Equal("Length must be more than 0; it is -50.8 mm.", Under());

        view.Store.Dispatch(s => Commands.SetLengthUnit(s, NumberUnit.Inch));
        await FocusKeysUiTests.Settle(window, view);
        Assert.Equal("Length must be more than 0; it is -2 in.", Under());
        window.Close();

        string? Under() => window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "Problem.length").Text;
    }

    public static TheoryData<int> EverySlice() => [.. Enumerable.Range(0, Slices)];

    [AvaloniaTheory]
    [MemberData(nameof(EverySlice))]
    public async Task NothingShownOfAnyKeptProblemHasAMarkLeftInIt(int slice)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var wrong = new List<string>();
        var read = 0;
        void Look(string where)
        {
            foreach (var control in window.GetVisualDescendants().OfType<Control>())
            {
                foreach (var said in new[] { (control as TextBlock)?.Text, (control as TextBox)?.Text, Tip(control), AutomationProperties.GetName(control), AutomationProperties.GetHelpText(control) })
                {
                    read += said is null ? 0 : 1;
                    if (said?.Any(c => c is >= '\uFDD0' and <= '\uFDEF') == true)
                    {
                        wrong.Add($"{where}: {control.GetType().Name} {control.Name}: {said}");
                    }
                }
            }
        }

        foreach (var file in Directory.EnumerateFiles(Path.Combine(ExportSweepRoot(), "problems"), "*.swarf").Order(StringComparer.Ordinal).Where((_, i) => i % Slices == slice))
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(file, Token));
            view.Store.Dispatch(_ => Commands.Opened(graph with { Settings = graph.Settings with { Length = NumberUnit.Inch } }, Path.GetFileName(file)));
            view.Store.Dispatch(Commands.ExpandAll);
            view.Model.Problems.IsVisible = true;
            await FocusKeysUiTests.Settle(window, view);
            Look($"{Path.GetFileName(file)}, its problems");
            foreach (var problem in view.Model.Problems.Current.Items)
            {
                view.Store.Dispatch(s => Commands.Select(s, problem.Node));
                await FocusKeysUiTests.Settle(window, view);
                Look($"{Path.GetFileName(file)}, {problem.Node} selected");
            }
        }

        window.Close();
        Assert.True(wrong.Count == 0, string.Join('\n', wrong.Distinct().Take(30)));
        Assert.True(read > 100, $"only {read} texts were read");
    }

    private static string? Tip(Control control) => ToolTip.GetTip(control) switch { string s => s, TextBlock t => t.Text, _ => null };

    private static string ExportSweepRoot() => Core.Tests.ExportSweep.Root();
}
