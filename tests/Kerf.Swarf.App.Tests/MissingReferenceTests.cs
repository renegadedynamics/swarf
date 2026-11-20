using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Kerf.Modeling;
using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A graph may hold a reference to a node that isn't in it. No edit leaves one, and a file holding one is refused on
/// opening and on saving (C13; D2 of docs/format-4.md, pull request F3b), but a graph built in code can, and nothing
/// that reads such a reference may throw: it is an error on the node that holds it, and every command, view and tool
/// goes on working round it. One graph holds one in every place a reference can be.
/// </summary>
public sealed class MissingReferenceTests
{
    private static readonly Registry Registry = Registry.Default;
    private static readonly NodeId Gone = new("gone000000");

    private static NodeReference Ref(NodeId id) => new(id);

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // A plate, then a node holding a missing reference in each place: a lead, a selector's solid, a target, a tool, a
    // From, a selector node's solid, a path's root, a loop's variable.
    private static Graph Dangling()
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("plate");
        var fillet = Node.Create("op.fillet", 1, ("shape", Ref(Gone)), ("edges", Selectors.Inline(SelectorOf.Edges, Selectors.Top, Ref(Gone))), ("radius", Mm(1)));
        var extrusion = Node.Create("op.extrude", 1, ("faces", Selectors.Inline(SelectorOf.Faces, Selectors.Top, Ref(plate.Id))), ("distance", Mm(5)),
                                    ("result", new Literal(new ChoiceValue("join"))), ("target", Ref(Gone)));
        var cut = Node.Create("op.cut", 1, ("target", Ref(plate.Id)), ("tool", Ref(Gone)));
        var test = Node.Create(Flow.If, 1, (Flow.From, Ref(Gone))).WithBlocks(Block.Of("then"), Block.Of("else"));
        var loop = Node.Create(Flow.Repeat, 1, (Flow.From, Ref(Gone))).WithBlocks(
            Block.Of("body", Node.Create("op.move", 1, ("shape", Ref(Gone)), ("by", Literals.Vector(1, 0, 0)))));
        var edges = Node.Create("select.edges", 1, ("shape", Ref(Gone)), ("steps", new Literal(new TextValue(".ParallelTo(Axis.Z)"))));
        var sized = Node.Create("part.box", 1, ("length", new PathReference(Ref(Gone), [new NameStep("width")])), ("width", Mm(20)), ("height", Mm(10)));
        var passed = Node.Create("value.number", 1, ("kind", new Literal(new ChoiceValue("length"))), ("value", new Call("math.multiply", 1, Node.Args(("a", new LoopVariable(Gone)), ("b", Mm(10))))));
        return Graph.Of(plate, fillet, extrusion, cut, test, loop, edges, sized, passed);
    }

    private static async Task<AppState> Settled(AppState s)
    {
        var store = new PumpedStore();
        store.Dispatch(_ => s);
        await store.Settle();
        return store.State;
    }

    [Fact]
    public void The_graph_isnt_saved_with_its_missing_references_and_the_save_says_where()
    {
        // Rewritten with D2's delete (F3b): such a graph was read and written, as a delete could still leave one. Now no
        // edit does, so a save refuses it, naming the first, before a byte is written.
        var refused = Assert.Throws<GraphFileException>(() => GraphFile.Write(Dangling()));
        Assert.Contains("node 2, argument \"shape\": it refers to a node, \"gone000000\", that isn't in the file.", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Deleting_a_node_takes_no_part_of_what_is_already_missing_and_leaves_none_of_its_own()
    {
        // The plate, which the extrusion and the cut use: after the delete neither refers to it, and what was missing
        // before is as it was.
        var graph = Dangling();
        var plate = graph.Nodes[0].Id;
        var s = Commands.DeleteNode(Commands.Opened(graph, "dangling.swarf"), plate, Registry);
        Assert.DoesNotContain(plate.Value, string.Join(" ", Tree.AllNodes(s.Graph).SelectMany(n => n.Arguments.Values).Select(a => a.ToString())), StringComparison.Ordinal);
        Assert.Equal(Ref(Gone), s.Graph.Nodes[0].Arguments["shape"]);
    }

    [Fact]
    public async Task Each_node_that_uses_a_missing_node_is_an_error_and_the_rest_evaluate()
    {
        var s = await Settled(Commands.Opened(Dangling(), "dangling.swarf"));
        var graph = s.Graph;
        Assert.IsType<PartValue>(s.ResultOf(graph.Nodes[0].Id));
        foreach (var node in graph.Nodes.Skip(1))
        {
            Assert.IsType<ErrorValue>(s.ResultOf(node.Id));
        }
    }

    [Fact]
    public void Adding_deleting_moving_renaming_and_the_rails_never_throw()
    {
        var graph = Dangling();
        var opened = Commands.Opened(graph, "dangling.swarf");
        foreach (var node in Tree.AllNodes(graph))
        {
            var s = Commands.Select(opened, node.Id);

            // Add after it: a feature, a Boolean, a selector node, a flow node.
            foreach (var operation in new[] { "op.extrude", "op.thicken", "op.fillet", "op.cut", "op.mirror", "op.hole", "select.edges", Flow.If })
            {
                Commands.AddNode(s, Registry, operation);
            }

            Commands.DeleteNode(s, node.Id, Registry);
            Commands.Rename(s, node.Id, "renamed");
            foreach (var mode in new[] { MoveMode.Carry, MoveMode.Relink })
            {
                Moves.Step(s, node.Id, -1, mode);
                Moves.Step(s, node.Id, 1, mode);
                Moves.Out(s, node.Id, mode);
                Moves.In(s, node.Id, mode);
            }

            // What the list draws and writes: the rail, the row, the names a row needs.
            Tree.Joined(graph, Registry, node, Tree.Before(graph, node.Id));
            Tree.Leads(graph, Registry, node).ToList();
            NodeText.Describe(graph, Registry, node);
            NodeText.Describe(graph, Registry, node, nameBefore: true);
            Shown.For(s);
            foreach (var parameter in node.Arguments.Keys)
            {
                Shown.For(Commands.Inspect(s, parameter));
            }
        }

        Names.OnDemand(graph, Registry);
        for (var i = 0; i < graph.Nodes.Count; i++)
        {
            Moves.Joined(graph, graph.Nodes, i);
        }

        // Into each block of the if and the loop, whose From is missing: the case that threw.
        var test = graph.Nodes[4].Id;
        var loop = graph.Nodes[5].Id;
        foreach (var operation in new[] { "op.extrude", "op.thicken", "op.fillet", "op.mirror", "op.cut", "sketch.on-face", "op.revolve", "op.extrude-sketch" })
        {
            var added = Commands.AddInto(opened, Registry, operation, test, "then");
            Assert.NotSame(opened, added);
            var node = added.Graph[added.Selected!.Value];
            if (Registry.Find(operation)!.Parameter("target") is { Lead: false })
            {
                Assert.False(node.Arguments.ContainsKey("target")); // nothing known to target: never a guess
            }
            Commands.AddInto(opened, Registry, operation, loop, "body");
        }
    }

    [Fact]
    public void The_csharp_export_refuses_saying_what_is_missing()
    {
        // Refused with the reason, which the app and the command line show: not a crash, and not a misleading reason.
        var refused = Assert.Throws<ExportException>(() => CSharpExport.Export(Dangling()));
        Assert.Contains("isn't in the graph", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_assistants_tools_check_describe_show_and_edit_round_it()
    {
        var w = new FileWorkspace(Dangling());
        var tools = new AssistantTools(w);
        var token = TestContext.Current.CancellationToken;
        var check = await tools.Check(token);
        Assert.Contains("isn't in the graph", check, StringComparison.Ordinal);
        await tools.Show(token);
        for (var i = 1; i <= Dangling().Nodes.Count; i++)
        {
            var described = await tools.Describe(i.ToString(System.Globalization.CultureInfo.InvariantCulture), token);
            Assert.False(string.IsNullOrEmpty(described));
        }

        await tools.Add("op.extrude", after: "5", cancellationToken: token);
        await tools.Add("op.fillet", into: "5.then", cancellationToken: token);
        await tools.Name("2", "rounded", token);
        try
        {
            await tools.Move("2", "down", token);
        }
        catch (AssistException)
        {
            // Refused, saying why: a tool's answer, not a crash.
        }

        await tools.Delete("3", token);
        await tools.Check(token);
    }

    // ----- The window, headless: the list and the inspector for every node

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
    public async Task The_list_and_the_inspector_show_every_node_that_uses_a_missing_node()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var graph = Dangling();
        view.Store.Dispatch(_ => Commands.ExpandAll(Commands.Opened(graph, "dangling.swarf")));
        await Settle(view);
        foreach (var node in Tree.AllNodes(graph))
        {
            view.Store.Dispatch(s => Commands.Select(s, node.Id));
            await Settle(view);
            foreach (var parameter in node.Arguments.Keys)
            {
                view.Store.Dispatch(s => Commands.Inspect(s, parameter));
                await Settle(view);
            }
        }

        view.Store.Dispatch(s => Commands.AddInto(s, view.Store.Registry, "op.extrude", graph.Nodes[4].Id, "then"));
        await Settle(view);
        window.Close();
    }
}
