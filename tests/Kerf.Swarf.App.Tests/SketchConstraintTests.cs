using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Every constraint reachable from the canvas (C20): each constraint and dimension Kerf's solver supports that a drawing
/// can say is offered beside every kind of selection it applies to, with its symbol and name, and in the palette; one that
/// can't be added (it doesn't fit what's selected, it would clash with what's there, or it already holds) says why.
/// </summary>
public sealed class SketchConstraintTests
{
    private static readonly Registry Registry = Registry.Default;

    // Two lines, a circle, an arc and two points, nothing holding them: so each relation can be tried on its own.
    private const string Loose = """
        line a (0, 0) (30, 30)
        line b (0, 10) (40, 30)
        circle c (60, 10) 5
        arc d (90, 10) (95, 10) (85, 10)
        point p (10, 40)
        point q (30, 45)
        """;

    private static async Task<PumpedStore> Sketching(string drawing)
    {
        var store = new PumpedStore();
        var node = SketchNodes.Create(drawing);
        store.Dispatch(_ => Commands.Opened(Graph.Of(node), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        await store.Settle();
        return store;
    }

    private static string Text(AppState s) => SketchNodes.Text(s.Graph.Nodes[0]).Text;

    // A thing of each kind, for a selection a relation fits: the first of a kind, then the second.
    private static IReadOnlyList<string> Example(string[] fit)
    {
        var used = new Dictionary<string, int>();
        string Next(string kind)
        {
            var n = used[kind] = used.GetValueOrDefault(kind) + 1;
            return (kind, n) switch
            {
                ("point", 1) => "p", ("point", 2) => "q", ("point", _) => "a.start",
                ("line", 1) => "a", ("line", _) => "b",
                ("curve", 1) => "c", ("curve", _) => "d",
                _ => "d", // an arc
            };
        }

        return [.. fit.Select(Next)];
    }

    public static TheoryData<string, int> Fits()
    {
        var data = new TheoryData<string, int>();
        foreach (var r in SketchCommands.Relations)
        {
            for (var i = 0; i < r.Fits.Length; i++)
            {
                data.Add(r.Id, i);
            }
        }

        return data;
    }

    /// <summary>Each relation, on each kind of selection it applies to, is offered with its symbol and name, and adds
    /// that relation to the drawing: the solver takes it.</summary>
    [Theory]
    [MemberData(nameof(Fits))]
    public async Task Each_relation_is_offered_beside_each_selection_it_fits_and_adds_itself(string relation, int fit)
    {
        var store = await Sketching(Loose);
        var r = SketchCommands.Relations.Single(x => x.Id == relation);
        var selection = Example(r.Fits[fit]);
        // Picked in the other order too, for a pair: a point and a line are a point and a line whichever came first.
        foreach (var picked in selection.Count == 2 ? [selection, [selection[1], selection[0]]] : new[] { selection })
        {
            store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, picked));
            Assert.Contains((r.Id, r.Label), SketchCommands.Offers(store.State));
        }

        var before = Text(store.State);
        store.Dispatch(s => SketchCommands.Apply(s, Registry, relation));
        await store.Settle();
        var said = store.State.Sketching!.Said;
        Assert.True(said is null or { Problem: false }, $"{r.Name} on {string.Join(", ", selection)} wasn't added: {said?.Text}");
        Assert.NotEqual(before, Text(store.State));
        Assert.StartsWith(relation + " ", Text(store.State).Split('\n')[^1]);
        Assert.Null(SketchView.Of(store.State, store.State.Sketching.Node)!.State.StartsWith("Not solved", StringComparison.Ordinal) ? "not solved" : null);
    }

    /// <summary>Every kind of constraint Kerf's solver has is one a sketch offers, but the ellipse's, as a drawing has no
    /// ellipses: so none is reachable only by typing the drawing.</summary>
    [Fact]
    public void Every_kind_of_constraint_the_solver_has_is_offered()
    {
        var word = new Dictionary<SketchConstraintKind, string>
        {
            [SketchConstraintKind.HorizontalDistance] = "hdistance", [SketchConstraintKind.VerticalDistance] = "vdistance",
            [SketchConstraintKind.Sweep] = "arc-angle",
        };
        SketchConstraintKind[] ellipses = [SketchConstraintKind.MajorRadius, SketchConstraintKind.MinorRadius];
        foreach (var kind in Enum.GetValues<SketchConstraintKind>().Except(ellipses))
        {
            var id = word.GetValueOrDefault(kind) ?? kind.ToString().ToLowerInvariant();
            Assert.Contains(SketchCommands.Relations, r => r.Id == id);
        }

        Assert.All(SketchCommands.Relations, r => Assert.True(SketchNodes.InSketchOnly(SketchNodes.OperationOf(r.Id)), $"{r.Id} isn't a word of a drawing"));
    }

    [Fact]
    public async Task One_that_does_not_fit_what_is_selected_says_what_it_needs()
    {
        var store = await Sketching(Loose);
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["a"]));
        var before = Text(store.State);
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "parallel")); // from the palette, which lists them all
        var said = Assert.IsType<SketchSaid>(store.State.Sketching!.Said);
        Assert.True(said.Problem);
        Assert.Equal("Parallel needs two lines selected, and a line is selected. Click them with Select; Shift adds to the selection.", said.Text);
        Assert.Equal(before, Text(store.State));

        // With nothing selected too; and the next thing done takes it away.
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, []));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "radius"));
        Assert.Contains("nothing is selected", store.State.Sketching!.Said!.Text, StringComparison.Ordinal);
        store.Dispatch(SketchCommands.Escape);
        Assert.Null(store.State.Sketching!.Said);
    }

    [Fact]
    public async Task One_that_would_clash_with_what_holds_the_sketch_says_so_and_isnt_added()
    {
        var store = await Sketching(Kerf.Swarf.Core.Sketching.Drawing.Rectangle);
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["bottom"]));
        var before = Text(store.State);
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "vertical"));
        var said = Assert.IsType<SketchSaid>(store.State.Sketching!.Said);
        Assert.True(said.Problem);
        Assert.StartsWith("Vertical wasn't added: the sketch couldn't be solved with it.", said.Text);
        Assert.Equal(before, Text(store.State));
    }

    [Fact]
    public async Task One_that_already_holds_says_so_and_isnt_added()
    {
        var store = await Sketching(Kerf.Swarf.Core.Sketching.Drawing.Rectangle);
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["bottom", "top"]));
        var before = Text(store.State);
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "parallel")); // both are horizontal already
        var said = Assert.IsType<SketchSaid>(store.State.Sketching!.Said);
        Assert.StartsWith("Parallel wasn't added: it already holds", said.Text);
        Assert.Equal(before, Text(store.State));
    }

    /// <summary>Two lines joined end to start at an angle, made collinear: the join already puts one end on the line, so
    /// Kerf calls Collinear partly redundant, yet it still takes away a freedom. It's added as what isn't redundant of it,
    /// Parallel, which with the join puts the lines in line; nothing warns, and the polyline is straight.</summary>
    [Fact]
    public async Task Collinear_on_a_joined_polyline_straightens_it_with_no_warning()
    {
        var store = await Sketching("line a (0, 0) (10, 0)\nline b (10, 0) (20, 5)\ncoincident a.end b.start\nfix a");
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["a", "b"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "collinear"));
        await store.Settle();
        var said = Assert.IsType<SketchSaid>(store.State.Sketching!.Said);
        Assert.False(said.Problem, said.Text);
        Assert.StartsWith("Collinear added as Parallel", said.Text);
        Assert.EndsWith("\nparallel a b", Text(store.State));
        var b = Assert.IsType<SketchLine>(SketchView.Of(store.State, store.State.Graph.Nodes[0].Id)!.Solution.Entity("b"));
        Assert.Equal(0, b.End.Y, 6);
        Assert.DoesNotContain(store.State.ResultOf(store.State.Graph.Nodes[0].Id)!.Warnings, w => w.Code == "sketching.redundant");
    }

    /// <summary>Fix on a point that's held on a fixed line: the line already holds it across, so part of the fix is
    /// redundant, but it still stops the point sliding along. It's added, and the On it makes wholly redundant is taken away
    /// in the same step, said, so nothing warns.</summary>
    [Fact]
    public async Task Fix_on_a_point_on_a_fixed_line_is_added_and_the_on_it_holds_is_taken_away()
    {
        var store = await Sketching("line l (0, 0) (20, 0)\nfix l\npoint p (5, 0)\non p l");
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["p"]));
        var undos = store.State.History.Undo.Count;
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "fix"));
        await store.Settle();
        var said = Assert.IsType<SketchSaid>(store.State.Sketching!.Said);
        Assert.False(said.Problem, said.Text);
        Assert.StartsWith("Fix added; On (on1) was taken away", said.Text);
        Assert.Equal(undos + 1, store.State.History.Undo.Count);
        var text = Text(store.State);
        Assert.Contains("\nfix p", text);
        Assert.DoesNotContain("on p l", text);
        var view = SketchView.Of(store.State, store.State.Graph.Nodes[0].Id)!;
        Assert.Equal(0, view.Solution.DegreesOfFreedom);
        Assert.DoesNotContain(store.State.ResultOf(store.State.Graph.Nodes[0].Id)!.Warnings, w => w.Code == "sketching.redundant");
    }

    /// <summary>A constraint wholly redundant is still refused, and what's said is true: it takes away nothing, as what's
    /// there holds it already.</summary>
    [Fact]
    public async Task One_wholly_redundant_is_refused_saying_it_already_holds()
    {
        var store = await Sketching("line a (0, 0) (10, 0)\nline b (10, 0) (20, 0)\ncoincident a.end b.start\nhorizontal a\nhorizontal b");
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["a", "b"]));
        var before = Text(store.State);
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "collinear")); // level and joined: in line already
        var said = Assert.IsType<SketchSaid>(store.State.Sketching!.Said);
        Assert.True(said.Problem);
        Assert.StartsWith("Collinear wasn't added: it already holds", said.Text);
        Assert.Equal(before, Text(store.State));
    }

    /// <summary>A dimension of a size the sketch already holds is added driven (it measures, in brackets), and said: a value
    /// would hold the size twice, which Kerf warns of as redundant.</summary>
    [Fact]
    public async Task A_dimension_of_a_size_already_held_is_added_driven_and_said()
    {
        var store = await Sketching(Kerf.Swarf.Core.Sketching.Drawing.Rectangle);
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["top"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "length"));
        await store.Settle();
        Assert.EndsWith("\nlength top", Text(store.State));
        var said = Assert.IsType<SketchSaid>(store.State.Sketching!.Said);
        Assert.False(said.Problem);
        Assert.StartsWith("Length added driven", said.Text);
        Assert.DoesNotContain(store.State.ResultOf(store.State.Graph.Nodes[0].Id)!.Warnings, w => w.Code == "sketching.redundant");
    }

    [Fact]
    public async Task A_size_of_nothing_is_refused_saying_what_holds_that_instead()
    {
        var store = await Sketching(Loose);
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["c.center", "d.center"])); // level: no vertical distance
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "vdistance"));
        Assert.StartsWith("Vertical distance wasn't added: it measures nothing now", store.State.Sketching!.Said!.Text);
    }
}
