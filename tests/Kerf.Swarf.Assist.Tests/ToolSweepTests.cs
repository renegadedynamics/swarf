using System.Text.Json;
using Kerf.Swarf.Chat;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// No assistant tool call may leave a graph Swarf can't save (the review of F3b: twice in that series an edit could
/// make a file the app then refused). Every tool is driven, through the same entry the chat and the MCP server use, with
/// a spread of good arguments and deliberately wrong ones: references to nodes that aren't there, a function's input
/// outside a function or one its function hasn't got, a loop's variable outside its loop, the name of a node just
/// deleted, and places and blocks that don't exist. Each call is either refused with a message, the graph as it was,
/// or leaves a graph that saves and opens again.
/// </summary>
public sealed class ToolSweepTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A graph with something of each kind to aim at: numbers, a plate, a pin and a Cut, a fillet, a loop with a body,
    // a switch with a case, a function with two inputs and a body, a call of it, and a sketch.
    private static async Task<Graph> Start()
    {
        var w = new FileWorkspace(Graph.Empty);
        (string Tool, string Json)[] calls =
        [
            ("add", """{"operation":"value.number","name":"size","arguments":{"value":"5 mm"}}"""),
            ("add", """{"operation":"Box","name":"plate","arguments":{"length":"40 mm","width":"30 mm","height":"@size"}}"""),
            ("add", """{"operation":"part.cylinder","name":"pin","arguments":{"diameter":"6 mm","height":"20 mm"}}"""),
            ("add", """{"operation":"op.cut","name":"cut1"}"""),
            ("add", """{"operation":"op.fillet","name":"rounded","arguments":{"radius":"1 mm"}}"""),
            ("add", """{"operation":"flow.repeat","name":"twice","arguments":{"count":"2"}}"""),
            ("add", """{"operation":"op.move","name":"nudged","into":"twice.body","arguments":{"by":"(1 mm, 0 mm, 0 mm)"}}"""),
            ("add", """{"operation":"flow.switch","name":"sw","arguments":{"value":"\"a\""}}"""),
            ("add_case", """{"node":"sw","key":"a"}"""),
            ("add", """{"operation":"op.move","name":"lifted","into":"sw.case-a","arguments":{"by":"(0 mm, 0 mm, 2 mm)"}}"""),
            ("new_function", """{"name":"hole","inputs":["shape:solid","diameter:length=6 mm"]}"""),
            ("add", """{"operation":"part.cylinder","name":"drill","into":"hole:","arguments":{"diameter":"input(diameter)","height":"40 mm"}}"""),
            ("add", """{"operation":"op.cut","name":"bore","into":"hole:","arguments":{"target":"input(shape)","tool":"@drill"}}"""),
            ("add", """{"operation":"hole","name":"bored","arguments":{"shape":"@sw","diameter":"4 mm"}}"""),
            ("add", """{"operation":"Circle","name":"disc"}"""),
        ];
        foreach (var (tool, json) in calls)
        {
            var outcome = await Run(w, tool, json);
            Assert.False(outcome.IsError, $"{tool} {json}: {outcome.Text}");
        }

        GraphFile.Read(GraphFile.Write(w.State.Graph));
        return w.State.Graph;
    }

    private static Task<ToolOutcome> Run(IWorkspace w, string tool, string json) =>
        ChatTools.Run(w, tool, JsonDocument.Parse(json).RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone()), Token);

    /// <summary>Calls, each run on its own copy of the graph; a call of several steps runs them in turn.</summary>
    public static TheoryData<string> Calls =>
    [
        // add: in the right place, and with references to what isn't there or can't be used there
        """add {"operation":"op.fillet","after":"plate"}""",
        """add {"operation":"op.cut","arguments":{"tool":"@pin"}}""",
        """add {"operation":"op.cut","after":"rounded","arguments":{"tool":"@plate","target":"@plate"}}""",
        """add {"operation":"Box","name":"wide","arguments":{"width":"input(nope)"}}""",
        """add {"operation":"part.cylinder","into":"hole:","arguments":{"diameter":"input(nope)"}}""",
        """add {"operation":"part.cylinder","into":"hole:","arguments":{"diameter":"input(diameter)"}}""",
        """add {"operation":"op.move","arguments":{"shape":"@gone"}}""",
        """add {"operation":"op.move","after":"99"}""",
        """add {"operation":"op.move","into":"plate.body"}""",
        """add {"operation":"op.move","into":"nope:"}""",
        """add {"operation":"nonsense"}""",
        """add {"operation":"value.number","arguments":{"value":"pass(@twice) * 2"}}""",
        """add {"operation":"value.number","into":"twice.body","arguments":{"value":"pass(@twice) * 2"}}""",
        """add {"operation":"value.number","arguments":{"value":"pass(@plate)"}}""",
        """add {"operation":"op.fillet","into":"twice.body"}""",
        """add {"operation":"op.fillet","into":"sw.default"}""",
        """add {"operation":"op.move","into":"hole:","arguments":{"shape":"@plate"}}""",
        """add {"operation":"op.move","arguments":{"shape":"@bore"}}""",
        """add {"operation":"op.move","arguments":{"shape":"@nudged"}}""",
        """add {"operation":"hole","arguments":{"shape":"@plate","nope":"1 mm"}}""",
        // set
        """set {"node":"plate","arguments":{"width":"input(diameter)"}}""",
        """set {"node":"plate","arguments":{"width":"input(nope)"}}""",
        """set {"node":"drill","arguments":{"diameter":"input(nope)"}}""",
        """set {"node":"hole:1","arguments":{"diameter":"input(shape)"}}""",
        """set {"node":"plate","arguments":{"length":"pass(@twice)"}}""",
        """set {"node":"pin","arguments":{"radius":"@size"}}""",
        """set {"node":"pin","arguments":{"radius":"@rounded"}}""",
        """set {"node":"rounded","arguments":{"shape":"@bored"}}""",
        // selectors: of nodes that are and aren't there, of what isn't a shape, with no rule, and where they don't go
        """set {"node":"rounded","arguments":{"edges":"edges(@bored: .ParallelTo(Axis.Z))"}}""",
        """set {"node":"rounded","arguments":{"edges":"edges(@gone: .ParallelTo(Axis.Z))"}}""",
        """set {"node":"rounded","arguments":{"edges":"edges(@size: .ParallelTo(Axis.Z))"}}""",
        """set {"node":"rounded","arguments":{"edges":"edges(@plate: unset)"}}""",
        """set {"node":"rounded","arguments":{"edges":"edges(@plate)"}}""",
        """set {"node":"rounded","arguments":{"edges":"edges(input(shape): .ParallelTo(Axis.Z))"}}""",
        """set {"node":"rounded","arguments":{"edges":"edges((missing: was plate): .ParallelTo(Axis.Z))"}}""",
        """set {"node":"rounded","arguments":{"edges":"edges(@nudged: .ParallelTo(Axis.Z))"}}""",
        """set {"node":"rounded","arguments":{"edges":"faces(@plate: .GroupBy(Axis.Z).Last())"}}""",
        """set {"node":"plate","arguments":{"length":"edges(@plate: .ParallelTo(Axis.Z))"}}""",
        """add {"operation":"select.edges","arguments":{"select":"edges(@plate: .ParallelTo(Axis.Z))"}}""",
        """add {"operation":"select.edges","arguments":{"select":"@plate"}}""",
        """add {"operation":"select.faces"}""",
        """add {"operation":"op.shell","into":"hole:","arguments":{"openings":"faces(input(shape): .GroupBy(Axis.Z).Last())"}}""",
        """add {"operation":"op.draft","into":"twice.body","arguments":{"faces":"faces(@twice: unset)"}}""",
        """add {"operation":"op.chamfer","arguments":{"edges":"edges(above: .GroupBy(Axis.Z).Last())"}}""",
        """delete {"node":"plate"} | set {"node":"cut1","arguments":{"target":"@pin"}} | describe {"node":"rounded"}""",
        """set {"node":"plate","arguments":{"length":"@gone"}}""",
        """set {"node":"plate","arguments":{"length":"30°"}}""",
        """set {"node":"nope","arguments":{"length":"3 mm"}}""",
        """set {"node":"plate","arguments":{"nope":"3 mm"}}""",
        """set {"node":"nudged","arguments":{"shape":"@sw"}}""",
        // delete: every node, and what isn't there
        .. new[] { "size", "plate", "pin", "cut1", "rounded", "twice", "nudged", "sw", "lifted", "hole:1", "hole:2", "bored", "disc", "99", "gone" }
            .Select(n => $$"""delete {"node":"{{n}}"}"""),
        // a deleted node's name, used straight after
        """delete {"node":"size"} | set {"node":"pin","arguments":{"radius":"@size"}}""",
        """delete {"node":"pin"} | add {"operation":"op.cut","arguments":{"tool":"@pin"}}""",
        """delete {"node":"drill"} | set {"node":"bore","arguments":{"tool":"@drill"}}""",
        """delete {"node":"twice"} | add {"operation":"value.number","arguments":{"value":"pass(@twice)"}}""",
        // duplicate: every node, and what isn't there
        .. new[] { "size", "plate", "cut1", "twice", "nudged", "sw", "hole:2", "bored", "disc", "99" }
            .Select(n => $$"""duplicate {"node":"{{n}}"}"""),
        // the rest
        """name {"node":"pin","name":"plate"}""",
        """name {"node":"pin","name":"mm"}""",
        """name {"node":"pin","name":"peg"}""",
        """move {"node":"rounded","how":"up"}""",
        """move {"node":"nudged","how":"out"}""",
        """move {"node":"pin","how":"in"}""",
        """move {"node":"size","how":"sideways"}""",
        """parameter {"node":"size","on":true}""",
        """parameter {"node":"plate","on":true}""",
        """add_case {"node":"sw","key":"b"}""",
        """add_case {"node":"sw","key":"a"}""",
        """add_case {"node":"plate","key":"a"}""",
        """new_function {"name":"twin","inputs":["shape:solid","shape:solid"]}""",
        """new_function {"name":"bad","inputs":["x:colour"]}""",
        """new_function {"name":"ok","inputs":["shape:solid"]}""",
        """sketch {"node":"disc"}""",
        """sketch_add {"node":"disc","lines":"point extra (5, 5)"}""",
        """sketch_add {"node":"disc","lines":"line nonsense"}""",
        """sketch_remove {"node":"disc","id":"nope"}""",
        """sketch_dimension {"node":"disc","dimension":"nope","name":"d","value":"@size"}""",
        """sketch_dimension {"node":"plate","dimension":"nope","name":"d","value":"3 mm"}""",
        """show {}""",
        """check {}""",
        """describe {"node":"99"}""",
    ];

    [Theory]
    [MemberData(nameof(Calls))]
    public async Task Each_call_is_refused_or_leaves_a_graph_that_saves(string calls)
    {
        var w = new FileWorkspace(await Start());
        foreach (var call in calls.Split(" | "))
        {
            var space = call.IndexOf(' ', StringComparison.Ordinal);
            var before = w.State.Graph;
            var outcome = await Run(w, call[..space], call[(space + 1)..]);
            if (outcome.IsError)
            {
                // Refused in words, as the tools refuse: never a failure inside Swarf, and nothing changed.
                Assert.False(string.IsNullOrWhiteSpace(outcome.Text));
                Assert.DoesNotContain("Swarf failed", outcome.Text, StringComparison.Ordinal);
                Assert.Same(before, w.State.Graph);
            }

            var fault = GraphFile.Fault(w.State.Graph);
            Assert.True(fault is null, $"{call}: {(outcome.IsError ? "refused" : "made")}, and left a graph that can't be saved: {fault}\n{outcome.Text}");
            GraphFile.Read(GraphFile.Write(w.State.Graph));
        }
    }

    [Fact]
    public async Task A_functions_input_is_refused_where_it_is_read_outside_a_function_or_not_its_functions()
    {
        var w = new FileWorkspace(await Start());
        var outside = await Run(w, "set", """{"node":"plate","arguments":{"width":"input(nope)"}}""");
        Assert.True(outside.IsError);
        Assert.Contains("isn't in one", outside.Text, StringComparison.Ordinal);

        var wrong = await Run(w, "set", """{"node":"drill","arguments":{"diameter":"input(depth)"}}""");
        Assert.True(wrong.IsError);
        Assert.Contains("hole has no input called depth; its inputs are shape, diameter.", wrong.Text, StringComparison.Ordinal);
    }
}
