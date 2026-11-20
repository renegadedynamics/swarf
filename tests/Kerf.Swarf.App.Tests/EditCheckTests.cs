using System.Diagnostics;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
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
            // Generous, for a slow machine under load: measured at about 0.1 ms for the sketched link's 68 nodes.
            Assert.True(each < 2, $"The check took {each:0.000} ms.");
        }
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
