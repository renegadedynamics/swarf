using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A graph holding one id twice (<see cref="Graph.HeldTwice"/>): no file can hold one, as reading refuses it, but code can
/// build one, and a fault could. <see cref="Graph.Find"/> then answers with one of the two, so a move that waits for the
/// node to reach its place stepped for ever, and an edit keyed a table by id and threw. Each command now ends, refusing,
/// and says the graph holds an id twice as a fault in Swarf, never as the maker's mistake.
/// </summary>
public sealed class IdHeldTwiceTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // A box, a sketch, a step on the box and a group, the group holding a copy of the step and of the sketch, ids and all.
    private static (AppState State, Node Step, Node Sketch, Node Group) Twice()
    {
        var box = Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(10)), ("height", Mm(5))).WithName("plate");
        var sketch = SketchNodes.Create("line bottom (0, 0) (40, 0)\n").WithName("outline");
        var step = Node.Create("op.move", 1, ("shape", new NodeReference(box.Id)), ("by", Literals.Vector(1, 0, 0))).WithName("moved");
        var group = Node.Create(Flow.Group, 1).WithName("parts").WithBlocks(Block.Of("nodes", step with { Name = "copy" }, sketch with { Name = "sketch copy" }));
        var graph = Graph.Of(group, box, sketch, step);
        Assert.NotNull(graph.HeldTwice());
        return (Commands.Opened(graph, "twice.swarf"), step, sketch, group);
    }

    private static void SaysTwice(string? refused) =>
        Assert.True(refused?.Contains("holds two nodes with one id", StringComparison.Ordinal) == true &&
                    refused.Contains("fault in Swarf", StringComparison.Ordinal), refused);

    [Fact]
    public void A_graph_without_an_id_held_twice_says_none()
    {
        var box = Node.Create("part.box", 1);
        Assert.Null(Graph.Of(box, Node.Create("op.move", 1, ("shape", new NodeReference(box.Id)))).HeldTwice());
        Assert.Null(Commands.HeldTwice(Graph.Of(box)));
    }

    [Fact]
    public async Task Every_move_ends_refused_and_says_so()
    {
        var (s, step, _, group) = Twice();
        var moves = new Func<MoveOutcome>[]
        {
            () => Moves.Into(s, step.Id, new Slot(null, null, 0), MoveMode.Carry),
            () => Moves.Into(s, step.Id, new Slot(group.Id, "nodes", 0), MoveMode.Carry),
            () => Moves.To(s, step.Id, 0, MoveMode.Carry),
            () => Moves.To(s, step.Id, 0, MoveMode.Run),
            () => Moves.Step(s, step.Id, -1, MoveMode.Carry),
            () => Moves.Step(s, step.Id, -1, MoveMode.Splice),
            () => Moves.In(s, step.Id, MoveMode.Carry),
            () => Moves.Out(s, step.Id, MoveMode.Carry),
            () => Moves.Dropped(s, step.Id, s.Graph, MoveMode.Carry),
            () => Moves.Splice(s, step.Id, null, null, null, "there"),
        };
        foreach (var move in moves)
        {
            // Never for ever: each on a thread of its own, given far longer than it needs (a move that loops throws here).
            var outcome = await Task.Run(move, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
            Assert.False(outcome.Moved);
            SaysTwice(outcome.Refused);
            Assert.Same(s.Graph, outcome.State.Graph);
        }
    }

    [Fact]
    public void Every_edit_is_refused_plainly_never_thrown()
    {
        var (s, step, sketch, _) = Twice();
        var other = Node.Create("part.box", 1);
        var edits = new Func<AppState>[]
        {
            () => Commands.SetArgument(s, step.Id, "by", Literals.Vector(2, 0, 0)),
            () => Commands.SetArgument(s, sketch.Id, "plane", new NodeReference(step.Id)),
            () => Commands.Rename(s, step.Id, "renamed"),
            () => Commands.AddNode(Commands.Select(s, step.Id), Registry, "op.move"),
            () => Commands.DeleteNode(s, step.Id, Registry),
            () => Commands.Duplicate(s, Registry, step.Id),
            () => Commands.Paste(Commands.Select(s, step.Id), Registry, Clip.Of(Graph.Of(other), other.Id)!).State,
        };
        foreach (var edit in edits)
        {
            var after = edit();
            Assert.Same(s.Graph, after.Graph);
            SaysTwice(after.Refusal);
        }
    }

    [Fact]
    public void Sketch_modes_edits_say_so_in_its_bar()
    {
        var (s, _, sketch, _) = Twice();
        var drawing = SketchCommands.Selecting(SketchCommands.Enter(s, sketch.Id), SketchCommands.Enter(s, sketch.Id).Sketching!, ["bottom"]);
        Assert.Null(SketchCommands.DeletionOf(drawing, Registry));
        var deleted = SketchCommands.Delete(drawing, Registry);
        Assert.Same(s.Graph, deleted.Graph);
        SaysTwice(deleted.Sketching?.Said?.Text.ToString());
        Assert.True(deleted.Sketching!.Said!.Problem);
        Assert.Equal((null, Commands.HeldTwice(s.Graph)), SketchCommands.Redrawn(s, sketch.Id, (k, _) => k));
    }

    [Fact]
    public void An_unnamed_node_held_twice_is_named_as_the_app_names_it_never_by_its_id()
    {
        var box = Node.Create("part.box", 1);
        var graph = Graph.Of(box, box);
        var said = Commands.HeldTwice(graph);
        SaysTwice(said);
        Assert.DoesNotContain(box.Id.Value, said, StringComparison.Ordinal);
        Assert.Contains($"({Tree.Label(graph, box.Id)})", said, StringComparison.Ordinal);
    }

    [Fact]
    public void An_edit_that_would_make_an_id_held_twice_is_refused()
    {
        var box = Node.Create("part.box", 1).WithName("plate");
        var s = Commands.Opened(Graph.Of(box), "one.swarf");
        var after = Commands.Edit(s, s.Graph.Append(box with { Name = "again" }), box.Id);
        Assert.Same(s.Graph, after.Graph);
        SaysTwice(after.Refusal);
    }
}
