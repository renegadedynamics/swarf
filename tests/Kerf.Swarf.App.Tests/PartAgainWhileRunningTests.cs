using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The warning of a part twice in a List while the model is worked out again (C8): through the real store, every state it
/// shows between an action and the run's end holds the warning where it held it before and holds it after, so the problems
/// list and the inspector's Edit it in place and Keep both never flicker away. The evaluator carries what the last run
/// said over to a result that comes back the same; the store holds nothing for it.
/// </summary>
public sealed class PartAgainWhileRunningTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Box(string name, double l = 40) =>
        Node.Create("part.box", 1, ("length", Mm(l)), ("width", Mm(20)), ("height", Mm(10))).WithName(name);

    private static int Warned(AppState s) => Problems.Of(s).Items.Count(p => p.Code == PartAgain.Code);

    // Runs an action through the store and gives the problems list's count of the warning in every state shown until the
    // store settles, the last state's included, wherever the warned item's result is in: before it is, nothing is known
    // of it, as of any node still being worked out (an edit's own state has no results yet, for any problem). Once its
    // result is in, the warning must be with it.
    private static async Task<List<int>> Through(PumpedStore store, NodeId item, params Func<AppState, AppState>[] commands)
    {
        var seen = new List<int>();
        void Record(AppState before, AppState after)
        {
            if (after.ResultOf(item) is not null)
            {
                seen.Add(Warned(after));
            }
        }

        store.Store.Changed += Record;
        try
        {
            foreach (var command in commands)
            {
                store.Dispatch(command);
            }

            await store.Settle();
        }
        finally
        {
            store.Store.Changed -= Record;
        }

        return seen;
    }

    [Fact]
    public async Task The_warning_never_goes_missing_while_the_model_is_worked_out_again()
    {
        var box = Box("box");
        var lid = Box("lid", 30);
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(lid.Id)), ("by", Literals.Vector(50, 0, 0))).WithName("moved");
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(Node.Create(Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", box, lid, moved))), "parts.swarf"));
        await store.Settle();
        Assert.Equal(1, Warned(store.State));

        Func<AppState, AppState> Length(double l) => s => Commands.SetArgument(s, box.Id, "length", Mm(l), Registry);
        foreach (var (what, commands) in new (string, Func<AppState, AppState>[])[]
                 {
                     ("an unrelated edit", [Length(41)]),
                     ("undo", [Commands.Undo]),
                     ("redo", [Commands.Redo]),
                     ("two quick edits", [Length(42), Length(43)]),
                 })
        {
            var seen = await Through(store, moved.Id, commands);
            Assert.True(seen.Count > 0, what);
            Assert.True(seen.All(n => n == 1), $"{what}: {string.Join(" ", seen)}");
        }
    }

    [Fact]
    public async Task An_if_in_a_functions_body_is_walked_as_its_run_left_it()
    {
        // The body gives a box by its true if; its else, not taken, holds a List of a part twice, which is never shown.
        var drawn = Box("drawn");
        var twice = Node.Create(Flow.List, 1).WithName("pair").WithBlocks(Block.Of("items", drawn,
            Node.Create("op.move", 1, ("shape", new NodeReference(drawn.Id)), ("by", Literals.Vector(50, 0, 0))).WithName("moved")));
        var pick = Node.Create(Flow.If, 1, ("condition", new Literal(new BooleanValue(true)))).WithName("pick")
                       .WithBlocks(Block.Of("then", Box("plain")), Block.Of("else", twice));
        var f = new Function("fn.pick", "Pick", SchematiqList.Empty<FunctionInput>(), SchematiqList.Create(pick));
        var graph = Graph.Of(Node.Create("fn.pick", 1).WithName("call")) with { Functions = SchematiqList.Create(f) };
        var results = await new Core.Evaluation.Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(results.Values.SelectMany(v => v.Warnings), w => w.Code == PartAgain.Code);
    }
}
