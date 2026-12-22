using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Try again, on a node Kerf ran out of time for (C12): the same graph worked out again, that node tried afresh, with no
/// edit made. An operation of the tests' own runs out, as a maker's least limit for a loft is 20 seconds. Headless.
/// </summary>
public sealed class TryAgainUiTests
{
    private sealed class Hurried(bool extrude = false)
    {
        public volatile bool Quiet;
        public int Tries;
        public ManualResetEventSlim Go { get; } = new(true);

        public AppStore Store()
        {
            var registry = new Registry(BuiltIn.All.Append(new Operation
            {
                Id = "test.hurried", DisplayName = "Hurried", Category = "Test", NameStem = "hurried", Parameters = [],
                Output = ValueKind.Number, Chain = Chain.None, Export = _ => "1",
                Evaluate = _ =>
                {
                    Interlocked.Increment(ref Tries);
                    Go.Wait(TimeSpan.FromSeconds(30));
                    return Quiet ? new NumberValue(1, Dimension.None)
                        : extrude ? ErrorValue.Of(new Core.Refused(FeatureDepth.NextOutOfTime, "Swarf ran out of time.") { RanOutOfTime = true })
                        : ErrorValue.From(Kerf.Diagnostic.Error(new Kerf.DiagnosticCode("modeling.loft-not-proved"), "Kerf's words.").WithValue("time-limit", 20));
                },
            }));
            return new AppStore(OnUi.Post(), registry, new Evaluator(registry));
        }
    }

    private static async Task Settle(AppStore store)
    {
        for (var rounds = 0; rounds < 3000; rounds++)
        {
            Dispatcher.UIThread.RunJobs();
            if (store.Idle.IsCompleted)
            {
                return;
            }

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        throw new Xunit.Sdk.XunitException("The app didn't settle.");
    }

    private static Button? Again(MainView view) => view.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "TryAgain" && b.IsEffectivelyVisible);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Try_again_on_the_node_works_it_out_again_and_edits_nothing(bool extrude)
    {
        var hurried = new Hurried(extrude);
        var store = hurried.Store();
        var view = new MainView(store, new FakeFiles());
        new Window { Width = 1440, Height = 1000, Content = view }.Show();
        store.Dispatch(s => Commands.AddNode(s, store.Registry, "test.hurried"));
        var id = store.State.Selected!.Value;
        await Settle(store);
        Assert.True(Assert.IsType<ErrorValue>(store.State.ResultOf(id)).RanOutOfTime);

        // An edit elsewhere doesn't spend the time again.
        store.Dispatch(s => Commands.AddNode(s, store.Registry, "value.number") with { Selected = id });
        await Settle(store);
        Assert.Equal(1, hurried.Tries);

        var (graph, undo, edits) = (store.State.Graph, store.State.History.Undo.Count, store.State.Edits);
        hurried.Quiet = true;
        Again(view)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Settle(store);
        Assert.IsType<NumberValue>(store.State.ResultOf(id));
        Assert.Equal(2, hurried.Tries);
        Assert.Null(Again(view));
        Assert.Same(graph, store.State.Graph);
        Assert.Equal((undo, edits), (store.State.History.Undo.Count, store.State.Edits));
    }

    [AvaloniaFact]
    public async Task While_it_is_tried_again_edits_and_another_try_are_taken_as_ever()
    {
        var hurried = new Hurried();
        var store = hurried.Store();
        store.Dispatch(s => Commands.AddNode(s, store.Registry, "test.hurried"));
        var id = store.State.Selected!.Value;
        await Settle(store);

        hurried.Quiet = true;
        hurried.Go.Reset();
        Assert.Null(store.TryAgain());
        Assert.Null(store.State.ResultOf(id)); // being worked out, never the old refusal
        store.Dispatch(s => Commands.AddNode(s, store.Registry, "value.number"));
        Assert.Equal(2, store.State.Graph.Nodes.Count);
        Assert.Null(store.TryAgain());
        hurried.Go.Set();
        await Settle(store);
        Assert.IsType<NumberValue>(store.State.ResultOf(id));
        Assert.All(store.State.Graph.Nodes, n => Assert.False(store.State.ResultOf(n.Id) is ErrorValue));
    }
}
