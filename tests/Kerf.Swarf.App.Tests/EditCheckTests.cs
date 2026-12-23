using System.Diagnostics;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// No edit may leave a graph that can't be saved (the review of F3b): the store checks every edit's graph as reading a
/// file would (GraphFile.Fault) before making it. An edit is user-paced, but a drag may make many; this measures what the
/// check costs on the largest example, so that running it on every edit is a choice made knowing the price.
/// </summary>
public sealed class EditCheckTests
{
    [Fact]
    public void The_check_costs_well_under_a_millisecond_on_the_largest_example()
    {
        // The sketched link is the largest example (its kept file is the largest), and the program graph the most varied.
        foreach (var graph in new[] { Examples.SketchedLink(), Examples.ConstrainedLink(), EditSweepTests.Program() })
        {
            Assert.Null(GraphFile.Fault(graph));
            for (var i = 0; i < 50; i++)
            {
                GraphFile.Fault(graph); // warm up
            }

            const int runs = 1000;
            var clock = Stopwatch.StartNew();
            for (var i = 0; i < runs; i++)
            {
                GraphFile.Fault(graph);
            }

            var each = clock.Elapsed.TotalMilliseconds / runs;
            TestContext.Current.TestOutputHelper?.WriteLine($"{Tree.AllNodes(graph).Count} nodes: {each:0.000} ms a check.");
            // Generous, for a slow machine under load: measured at about 0.1 ms for the sketched link's 68 nodes. Counting
            // its depths adds next to nothing once its nodes have been counted (about 0.5 ms at 8,400 nodes).
            Assert.True(each < 2, $"The check took {each:0.000} ms.");
        }
    }

    // Groups inside groups, a box in the innermost.
    private static Graph Groups(int n, Node inner)
    {
        for (var i = 0; i < n; i++)
        {
            inner = Node.Create(Flow.Group, 1).WithBlocks(Block.Of("nodes", inner));
        }

        return Graph.Of(inner);
    }

    [Fact]
    public void An_edit_that_would_nest_blocks_deeper_than_Swarf_works_out_is_refused_plainly_and_changes_nothing()
    {
        // Strict, as every test's store is: this is no fault in Swarf, so it is said, not thrown.
        var store = new AppStore(_ => { });
        string? refused = null;
        store.Refused += said => refused = said;
        var box = Node.Create("part.box", 1);
        var most = 0;
        while (GraphFile.Fault(Groups(most + 1, box)) is null)
        {
            most++;
        }

        Assert.Equal(Evaluator.MaxBlocks, most);
        store.Dispatch(s => Commands.Edit(s, Groups(most, box)));
        Assert.Null(refused);
        var before = store.State;
        var saved = GraphFile.Write(before.Graph);
        Assert.Equal(saved, GraphFile.Write(GraphFile.Read(saved))); // the deepest allowed saves and opens the same

        // One group more round it all.
        store.Dispatch(s => Commands.Edit(s, Graph.Of(Node.Create(Flow.Group, 1).WithBlocks(Block.Of("nodes", s.Graph.Nodes[0])))));
        Assert.Same(before, store.State);
        Assert.NotNull(refused);
        Assert.Equal("Swarf didn't make that change: node 1, at node 1 inside it: this would put blocks (groups, lists, loops, ifs, switches and sketches) " +
                     $"more than {Evaluator.MaxBlocks} inside each other, and Swarf works them out at most {Evaluator.MaxBlocks} deep. Take something out of the blocks " +
                     "round it.", refused);

        // The same by a group put round a node from inside, and by a paste of a group into the innermost one.
        refused = null;
        var innermost = Tree.AllNodes(before.Graph).Single(n => n.Operation == "part.box");
        store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(Node.Create(Flow.Group, 1).WithBlocks(Block.Of("nodes", innermost)) with { Id = innermost.Id })));
        Assert.Same(before, store.State);
        Assert.NotNull(refused);
    }

    // A Split by a plane offset from a block's top face, as many times over as a file holds: its face's selector
    // remembering nothing yet, so its expectation (written raw, several levels deep) isn't in the file.
    private static (Graph Graph, SelectorPlace Place) Split(int offsets)
    {
        var box = Node.Create("part.box", 1).WithName("block");
        Argument plane = new Selector(Selects.Faces, new NodeReference(box.Id), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null);
        for (var i = 0; i < offsets; i++)
        {
            plane = new Call("plane.offset", 1, Node.Args(("plane", plane), ("distance", new Literal(new NumberValue(0, Dimension.Length)))));
        }

        var split = Node.Create("op.split", 1, ("shape", new NodeReference(box.Id)), ("plane", plane));
        var graph = Graph.Of(box, split);
        return (graph, Selectors.All(graph).Single().Place);
    }

    [Fact]
    public async Task A_fill_that_would_nest_deeper_than_a_file_holds_isnt_made_and_the_selector_stays_owed()
    {
        // The review's case, through the store: an edit makes a graph as deep as a file holds with its selector owed; once
        // it settles, the selector would be given what it selects, which would take the file past what it holds. The fill
        // isn't made, so nothing the store does leaves a document it couldn't save, nor one it would refuse to open.
        var most = 0;
        while (GraphFile.Fits(Split(most + 1).Graph))
        {
            most++;
        }

        var (graph, place) = Split(most);
        var store = new PumpedStore();
        store.Dispatch(s => Commands.Edit(s, graph));
        Assert.Same(graph, store.State.Graph); // the edit is made: it fits
        await store.Settle();

        var now = store.State.Graph;
        var selector = Selectors.All(now).Single(s => s.Place == place).Selector;
        Assert.True(selector.IsOwed);                     // the fill wasn't made
        var filled = Selectors.Filled(now, (_, at, _) => at == place ? Expected(store.State, now) : null);
        Assert.False(GraphFile.Fits(filled));             // as it would have gone too deep
        Assert.True(GraphFile.Fits(now));
        var text = GraphFile.Write(now);                  // and the graph saves, and opens the same
        Assert.Equal(text, GraphFile.Write(GraphFile.Read(text)));
    }

    // What the block's top face selector selects, as a fill would give it.
    private static Expectation Expected(AppState s, Graph graph)
    {
        var box = Tree.AllNodes(graph).Single(n => n.Name == "block");
        var part = ((PartValue)s.ResultOf(box.Id)!).Part;
        return ((SelectionValue)BuiltIn.Select(part, Selects.Faces, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"))).Now!;
    }

    [Fact]
    public void A_file_whose_blocks_nest_deeper_than_Swarf_works_out_opens_and_says_so_once()
    {
        var store = new PumpedStore();
        var told = new List<string>();
        store.Store.Noticed += told.Add;
        store.Dispatch(_ => Commands.Opened(Groups(Evaluator.MaxBlocks + 3, Node.Create("part.box", 1)), "deep.swarf"));
        Assert.Equal(Evaluator.MaxBlocks + 4, Tree.AllNodes(store.State.Graph).Count); // opened as it is
        var said = Assert.Single(told);
        Assert.Equal("This model can't all be worked out as it is. node 1, at node 1 inside it: it puts blocks (groups, lists, loops, ifs, switches and " +
                     $"sketches) more than {Evaluator.MaxBlocks} inside each other, and Swarf works them out at most {Evaluator.MaxBlocks} deep. Take something " +
                     "out of the blocks round it.", said);
    }

    [Fact]
    public void An_edit_from_a_graph_that_saves_to_one_that_doesnt_is_refused_by_the_store_and_said()
    {
        var store = new AppStore(_ => { }) { Strict = false };
        string? refused = null;
        store.Refused += said => refused = said;
        store.Dispatch(s => Commands.AddNode(s, store.Registry, "part.box"));
        var before = store.State;

        store.Dispatch(s => Commands.SetArgument(s, s.Selected!.Value, "length", new NodeReference(NodeId.New())));
        Assert.Same(before, store.State);
        Assert.StartsWith("Swarf didn't make that change: it would have left a graph it couldn't save. node 1, argument \"length\": it refers to a node",
                          refused, StringComparison.Ordinal);

        // In the tests, every store is strict: the same edit throws, so no test can make one unnoticed.
        var strict = new AppStore(_ => { });
        strict.Dispatch(s => Commands.AddNode(s, strict.Registry, "part.box"));
        Assert.Throws<InvalidOperationException>(() => strict.Dispatch(s => Commands.SetArgument(s, s.Selected!.Value, "length", new NodeReference(NodeId.New()))));
    }
}
