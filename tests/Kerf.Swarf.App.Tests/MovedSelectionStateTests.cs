using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The chamfer of the last hole, whose cut is then suppressed (C14), through the app: said, marked where it was and where it went, undone,
/// remembered, copied, and saved and opened again.
/// </summary>
public sealed class MovedSelectionStateTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node node) => new(node.Id);

    private static Node N(string name, string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments).WithName(name);

    private static Graph Plate()
    {
        List<Node> nodes = [N("plate", "part.box", ("length", Mm(100)), ("width", Mm(40)), ("height", Mm(10)))];
        foreach (var x in new[] { -30, 0, 30 })
        {
            var drill = N($"drill{x}", "part.cylinder", ("diameter", Mm(8)), ("height", Mm(100)), ("align", new Literal(new ChoiceValue("centre"))));
            var there = N($"there{x}", "op.move", ("shape", Ref(drill)), ("by", new Call("value.vector", 1, Node.Args(("x", Mm(x)), ("y", Mm(0)), ("z", Mm(0))))));
            nodes.AddRange([drill, there, N($"hole{x}", "op.cut", ("target", Ref(nodes[^1])), ("tool", Ref(there)))]);
        }

        nodes.Add(N("chamfer", "op.chamfer", ("edges", Sel.Edges(Ref(nodes[^1]), ".Where(GeomType.Circle).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()")), ("length", Mm(0.5))));
        return Graph.Of([.. nodes]);
    }

    private static NodeId Id(AppState s, string name) => s.Graph.EveryNode().Single(n => n.Name == name).Id;

    private static Notice? Changed(AppState s, NodeId node) => s.ResultOf(node)?.Warnings.FirstOrDefault(w => w.Code == BuiltIn.SelectionChanged);

    [Fact]
    public async Task The_last_hole_suppressed_is_said_and_marked_undone_remembered_copied_and_opened_again()
    {
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Plate(), "holes.swarf"));
        await store.Settle();
        var (chamfer, last) = (Id(store.State, "chamfer"), Id(store.State, "hole30"));
        Assert.Null(Changed(store.State, chamfer));

        // Made thicker and longer, an edit at a time: it follows its hole.
        foreach (var (input, size) in new[] { ("height", 14.0), ("length", 120.0) })
        {
            store.Dispatch(s => Commands.SetArgument(s, Id(s, "plate"), input, Mm(size)));
            await store.Settle();
            Assert.Null(Changed(store.State, chamfer));
        }

        // Suppressed and thickened before either result is in: what it remembers is what was chosen, not what was last worked out.
        store.Dispatch(s => Commands.Suppress(s, last, true));
        store.Dispatch(s => Commands.SetArgument(s, Id(s, "plate"), "height", Mm(18)));
        await store.Settle();
        var said = Assert.IsType<Notice>(Changed(store.State, chamfer));
        Assert.Contains(said.Where, p => p.Source == PlaceSource.WasSelected);
        Assert.Contains(said.Where, p => p is { Source: PlaceSource.NowSelected, Shape: not null });

        // Saved so and opened again, it still says it: the file holds what was chosen.
        var text = GraphFile.Write(store.State.Graph);
        var opened = new PumpedStore();
        opened.Dispatch(_ => Commands.Opened(GraphFile.Read(text), "holes.swarf"));
        await opened.Settle();
        Assert.Equal(said.Message, Changed(opened.State, chamfer)?.Message);

        // A copy of the chamfer is of the same choice.
        store.Dispatch(s => Commands.Duplicate(s, Registry, chamfer));
        await store.Settle();
        var copy = store.State.Graph.EveryNode().Single(n => n.Operation == "op.chamfer" && n.Id != chamfer);
        Assert.NotNull(Changed(store.State, copy.Id));
        store.Dispatch(Commands.Undo);

        // Unsuppressed, it stands, the plate not being as it was; that put back too, there is nothing to say. Nor is what was said lost by undoing.
        store.Dispatch(s => Commands.Suppress(s, last, false));
        await store.Settle();
        Assert.NotNull(Changed(store.State, chamfer));
        store.Dispatch(s => Commands.SetArgument(s, Id(s, "plate"), "height", Mm(14)));
        await store.Settle();
        Assert.Null(Changed(store.State, chamfer));
        store.Dispatch(Commands.Undo);
        store.Dispatch(Commands.Undo);
        await store.Settle();
        Assert.NotNull(Changed(store.State, chamfer));

        // Remembered, the hole it has now is the one that was chosen, and the other's coming back is what is said.
        store.Dispatch(s => Commands.Remember(s, chamfer, "edges"));
        await store.Settle();
        Assert.Null(Changed(store.State, chamfer));
        store.Dispatch(s => Commands.Suppress(s, last, false));
        await store.Settle();
        Assert.NotNull(Changed(store.State, chamfer));
    }
}
