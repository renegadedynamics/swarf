using System.Collections.Concurrent;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.App.Tests.Assembled;

namespace Kerf.Swarf.App.Tests;

/// <summary>An assembly is there as soon as its parts are placed, and which of them overlap follows (C33): said to be still looked for until it is known, and never in what a run gives.</summary>
public sealed class OverlapsFollowTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly Node Slab = Box("slab", 60, 60, 10), Post = Box("post", 10, 10, 30);

    private static async Task<(IReadOnlyDictionary<NodeId, Value> Results, List<(NodeId Node, Value Value)> Told)> Told(Evaluator evaluator, Graph graph)
    {
        var told = new List<(NodeId, Value)>();
        var results = await evaluator.Evaluate(graph, Token, r =>
        {
            lock (told)
            {
                told.Add((r.Node, r.Value));
            }
        });
        return (results, told);
    }

    [Fact]
    public async Task The_assembly_comes_first_and_then_what_overlaps_and_only_once_when_it_is_known()
    {
        var inner = Assembly("inner", Part("slab", Slab), Part("post", Post, At(0, 0, 5)));
        var all = Assembly("all", Part("one", inner), Part("two", inner, At(100, 0, 0)));
        var bill = N(BuiltIn.BillId, ("assembly", Ref(all))).WithName("bill");
        var graph = Graph.Of([Slab, Post, inner, all, bill]);
        var evaluator = new Evaluator();
        var (results, told) = await Told(evaluator, graph);
        foreach (var node in new[] { inner, all })
        {
            var said = told.Where(t => t.Node == node.Id).Select(t => (AssemblyValue)t.Value).ToList();
            Assert.Equal([true, false], said.Select(a => a.Checking));
            Assert.Equal("still looking for any", said[0].ClashesSaid);
            Assert.DoesNotContain(said[0].Warnings, w => w.Code == Clashes.Clash);
            Assert.Contains(said[1].Warnings, w => w.Code == Clashes.Clash);
        }

        Assert.DoesNotContain(results.Values, v => v is AssemblyValue { Checking: true });
        Assert.Equal(2, ((AssemblyValue)results[all.Id]).Overlaps.Count);
        Assert.Single(told, t => t.Node == bill.Id);
        Assert.Single(told, t => t.Node == Slab.Id);

        // Known already, it is there at once and nothing is said to be looked for.
        (_, told) = await Told(evaluator, graph);
        Assert.DoesNotContain(told, t => t.Value is AssemblyValue { Checking: true });
        Assert.Equal(graph.Nodes.Count, told.Count(t => graph.Nodes.Any(n => n.Id == t.Node)));
    }

    /// <summary>In a function's body and out of a loop, what is given at the end is what was found.</summary>
    [Fact]
    public async Task Nothing_that_comes_out_of_a_block_is_left_looking()
    {
        var both = Assembly("both", Part("slab", Slab), Part("post", Post, At(0, 0, 5)));
        var made = new Function(Function.Prefix + "made", "Made", SchematiqList.Empty<FunctionInput>(), SchematiqList.Create<Node>(Slab, Post, both));
        var call = Node.Create(made.Id, 1).WithName("called");
        var results = await new Evaluator().Evaluate(Graph.Of([call]) with { Functions = SchematiqList.Create<Function>(made) }, Token);
        var given = Assert.IsType<AssemblyValue>(results[call.Id]);
        Assert.Equal((false, 1), (given.Checking, given.Overlaps.Count));
    }

    [Fact]
    public async Task A_newer_edit_stops_the_looking()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var all = Assembly("all", Part("slab", Slab), Part("post", Post, At(0, 0, 5)));
        var evaluator = new Evaluator();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => evaluator.Evaluate(Graph.Of([Slab, Post, all]), stop.Token, r =>
        {
            if (r.Value is AssemblyValue { Checking: true })
            {
                stop.Cancel();
            }
        }));
    }

    /// <summary>As a part is dragged, the first thing shown has the rest of the assembly round it, though they touch and are still to be compared.</summary>
    [Theory]
    [InlineData(200)]
    [InlineData(10)]
    public async Task A_dragged_part_is_never_shown_without_its_assembly(double z)
    {
        var (still, moving) = (Part("fixed", Slab), Part("moving", Post));
        var all = Assembly("all");
        Graph With(double x) => Graph.Of([Slab, Post, all.WithBlocks(Block.Of("nodes", [still, moving with { Arguments = moving.Arguments.SetItem("offset", Literals.Vector(x, 0, z)) }]))]);
        var evaluator = new Evaluator();
        await evaluator.Evaluate(With(0), Token);
        for (var k = 1; k <= 12; k++)
        {
            var results = new ConcurrentDictionary<NodeId, Value>();
            AppState? first = null;
            var graph = With(0.37 * k);
            await evaluator.Evaluate(graph, Token, r =>
            {
                results[r.Node] = r.Value;
                if (first is null && results.ContainsKey(moving.Id) && results.ContainsKey(all.Id))
                {
                    first = Commands.Focus(Commands.Select(AppState.Empty with
                    {
                        Graph = graph, Results = new Dictionary<NodeId, Value>(results), ResultsOf = graph, Evaluating = true,
                    }, moving.Id), all.Id);
                    Assert.True(z > 100 || ((AssemblyValue)r.Value).Checking);
                }
            });
            var shown = Shown.For(first!)!;
            Assert.Single(shown.Others);
            Assert.NotNull(shown.FocusedAmong);
        }
    }

    /// <summary>The inspector says nothing for a check of a few milliseconds, which would only flash, then that overlaps are being looked for, and never "none" before it is known.</summary>
    [AvaloniaFact]
    public async Task The_inspector_says_they_are_looked_for_once_that_takes_a_moment()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        new Window { Width = 1440, Height = 900, Content = view }.Show();
        async Task Until(Func<bool> met)
        {
            var deadline = DateTime.UtcNow.AddSeconds(60);
            do
            {
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(10, Token);
                Dispatcher.UIThread.RunJobs();
                Assert.True(DateTime.UtcNow < deadline, "It never came.");
            }
            while (!met());
        }

        string? Line() => view.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(t => t.Name == "Property.Overlaps")?.Text;
        var all = Assembly("all", Part("slab", Slab), Part("post", Post, At(100, 0, 0)));
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of([Slab, Post, all]), "all.swarf") with { Selected = all.Id });
        await Until(() => view.Store.Idle.IsCompleted && Line() is { Length: > 0 });
        var known = Line();
        Assert.NotEqual("still looking for any", known);

        void Show(bool checking) => view.Store.Dispatch(s => s with
        {
            Evaluating = checking, Results = new Dictionary<NodeId, Value>(s.Results) { [all.Id] = (AssemblyValue)s.Results[all.Id] with { Checking = checking } },
        });
        Show(checking: true);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Line() is "" or "still looking for any", Line()); // the words only if this machine took a quarter of a second to get here
        await Until(() => Line() == "still looking for any");
        Show(checking: false);
        await Until(() => Line() == known);
    }
}
