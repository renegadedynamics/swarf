using System.Collections.Concurrent;
using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Core.Evaluation;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>A store whose posted work runs when the test pumps it, standing in for the UI thread.</summary>
internal sealed class PumpedStore
{
    private readonly ConcurrentQueue<Action> _queue = new();
    // Released once for each action posted, so settling waits for the store's own work and never for the clock.
    private readonly SemaphoreSlim _posted = new(0);

    /// <param name="registry">The operations, if not the usual ones.</param>
    /// <param name="time">The store's clock: by default one that never moves, so that nothing the store times (how
    /// long it waits for an earlier graph's evaluation) happens unless a test makes it.</param>
    /// <param name="strict">Whether the store throws a fault on, as every test's does (<see cref="AppStore.StrictByDefault"/>),
    /// or catches and says it, as the app's does: false only for the tests of that net.</param>
    /// <param name="evaluator">The evaluator, where a test needs its own (to clear its cache).</param>
    public PumpedStore(Registry? registry = null, ManualTime? time = null, bool strict = true, Evaluator? evaluator = null) => Store = new AppStore(action =>
    {
        _queue.Enqueue(action);
        _posted.Release();
    }, registry, evaluator, time: time ?? new ManualTime()) { Strict = strict };

    public AppStore Store { get; }
    public AppState State => Store.State;

    public SwarfFault? Dispatch(Func<AppState, AppState> command) => Store.Dispatch(command);

    /// <summary>How many posted actions are waiting to be run: results that have arrived and not yet been taken.</summary>
    public int Waiting => _queue.Count;

    /// <summary>Runs the posted work there is now, and no more: what a UI thread would have done by this moment.</summary>
    public void Pump()
    {
        while (_queue.TryDequeue(out var action))
        {
            action();
        }
    }

    /// <summary>Runs posted work until a condition holds, waiting on the store's own posts, never on time (the minute is
    /// only so a store that never gets there fails the test).</summary>
    public async Task Until(Func<bool> condition)
    {
        while (true)
        {
            Pump();
            if (condition())
            {
                return;
            }

            if (!await _posted.WaitAsync(TimeSpan.FromSeconds(60)))
            {
                throw new TimeoutException("It never came to pass.");
            }
        }
    }

    /// <summary>Runs posted work until the store is idle: the latest evaluation finished, and nothing owed one. It
    /// waits on the store's own posts, not on time; the minute is only so a store that never settles fails the test.</summary>
    public async Task Settle()
    {
        while (true)
        {
            Pump();
            if (Store.Idle.IsCompleted && _queue.IsEmpty)
            {
                return;
            }

            if (!await _posted.WaitAsync(TimeSpan.FromSeconds(60)))
            {
                throw new TimeoutException("The evaluation didn't finish.");
            }
        }
    }
}

/// <summary>A clock for a store that moves only when a test says: a timer it makes goes off when <see cref="Fire"/> is
/// called, never by itself.</summary>
internal sealed class ManualTime : TimeProvider
{
    private readonly List<Timer> _timers = [];

    /// <summary>Whether a timer is set and hasn't gone off or been stopped.</summary>
    public bool Armed
    {
        get
        {
            lock (_timers)
            {
                return _timers.Any(t => !t.Stopped);
            }
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new Timer(callback, state);
        lock (_timers)
        {
            _timers.Add(timer);
        }

        return timer;
    }

    /// <summary>Sets off every timer that is set, as though its time had come.</summary>
    public void Fire()
    {
        List<Timer> due;
        lock (_timers)
        {
            due = [.. _timers.Where(t => !t.Stopped)];
        }

        foreach (var timer in due)
        {
            timer.Stopped = true;
            timer.Callback(timer.State);
        }
    }

    private sealed class Timer(TimerCallback callback, object? state) : ITimer
    {
        public TimerCallback Callback { get; } = callback;
        public object? State { get; } = state;
        public bool Stopped { get; set; }

        public bool Change(TimeSpan dueTime, TimeSpan period) => !Stopped;

        public void Dispose() => Stopped = true;

        public ValueTask DisposeAsync()
        {
            Stopped = true;
            return ValueTask.CompletedTask;
        }
    }
}

public sealed class CommandsTests
{
    private static readonly Registry Registry = Registry.Default;

    private static AppState Add(AppState s, params string[] operations) =>
        operations.Aggregate(s, (st, op) => Commands.AddNode(st, Registry, op));

    [Fact]
    public void A_new_node_goes_after_the_selected_one_and_is_selected()
    {
        var s = Add(AppState.Empty, "part.box", "part.sphere");
        s = Commands.Select(s, s.Graph.Nodes[0].Id);
        s = Commands.AddNode(s, Registry, "part.cylinder");
        Assert.Equal(["part.box", "part.cylinder", "part.sphere"], s.Graph.Nodes.Select(r => r.Operation));
        Assert.Equal(s.Graph.Nodes[1].Id, s.Selected);
    }

    [Fact]
    public void A_new_node_is_filled_in_as_a_maker_would_expect()
    {
        var s = Add(AppState.Empty, "part.box", "op.fillet");
        var box = s.Graph.Nodes[0];
        Assert.Equal(new Literal(new NumberValue(10, Dimension.Length)), box.Arguments["length"]);

        // Its lead is the node before it, by id (D1 of docs/format-4.md): a default when the node is made, then an input
        // like any other. The box needs no name for it: the row is joined to it by the rail.
        var fillet = s.Graph.Nodes[1];
        Assert.False(fillet.Arguments.ContainsKey("shape")); // no shape of its own (D4): its lead is its selector
        var edges = Sel.In(fillet); // edges of the node before, with no rule chosen for the maker (D7)
        Assert.Equal(Core.Selection.Selects.Edges, edges.Selects);
        Assert.Equal(new NodeReference(box.Id), edges.Of);
        Assert.Equal("unset", Selectors.Text(Graph.Empty, null, edges.Steps));
        Assert.Null(box.Name);

        // A Join takes the node before as its tool, and as its target the nearest solid above the tool that isn't on
        // the tool's own chain (D2 of docs/format-4.md, rule 2). Here the fillet's chain is the fillet and the box, so
        // there is none: the target is left for the maker, and shown as missing. (It took the node before as its
        // target, and had no tool, until F3b.)
        var join = Commands.AddNode(s, Registry, "op.join").Graph.Nodes[2];
        Assert.Equal(new NodeReference(fillet.Id), join.Arguments["tool"]);
        Assert.False(join.Arguments.ContainsKey("target"));

        // With a solid of its own after them, that is the tool, and the fillet the target.
        var built = Commands.AddNode(Commands.AddNode(s, Registry, "part.cylinder"), Registry, "op.join").Graph;
        Assert.Equal(new NodeReference(built.Nodes[2].Id), built.Nodes[3].Arguments["tool"]);
        Assert.Equal(new NodeReference(fillet.Id), built.Nodes[3].Arguments["target"]);
    }

    [Fact]
    public void Extrude_after_a_faces_node_takes_it_and_after_a_solid_selects_its_top_faces()
    {
        var withFaces = Add(AppState.Empty, "part.box", "select.faces", "op.extrude").Graph;
        Assert.Equal(new NodeReference(withFaces.Nodes[1].Id), withFaces.Nodes[2].Arguments["profile"]);
        var afterSolid = Add(AppState.Empty, "part.box", "op.extrude").Graph.Nodes[1];
        Assert.Equal(Core.Selection.Selects.Faces, Sel.In(afterSolid, "profile").Selects);
    }

    [Fact]
    public void A_new_extrusion_joins_the_solid_its_faces_came_from()
    {
        // Its top faces, inline: the box is the node before, so the target refers to it, and it needs no name.
        var graph = Add(AppState.Empty, "part.box", "op.extrude").Graph;
        var inline = graph.Nodes[1];
        Assert.Equal(new ChoiceValue("join"), Assert.IsType<Literal>(inline.Arguments["result"]).Value);
        Assert.Equal(new NodeReference(graph.Nodes[0].Id), inline.Arguments["target"]);
        Assert.Null(graph.Nodes[0].Name);

        // Through a faces node: the box, two nodes up, named so the reference shows its name (C7).
        var s = Add(AppState.Empty, "part.box", "select.faces", "op.extrude");
        var box = s.Graph.Nodes[0];
        Assert.Equal(new NodeReference(box.Id), s.Graph.Nodes[2].Arguments["target"]);
        Assert.NotNull(box.Name);
    }

    // A box, a circle placed on its top face (as picking the face does), and the circle extruded.
    private static AppState OnTheBoxsTop()
    {
        var s = Add(AppState.Empty, "part.box", "sketch.drawn", "sketch.place");
        var box = s.Graph.Nodes[0].Id;
        s = Commands.SetArgument(s, s.Graph.Nodes[2].Id, "plane",
            Selectors.Make(Kerf.Swarf.Core.Selection.Selects.Faces, Selectors.Top, new NodeReference(box)));
        return Add(s, "op.extrude");
    }

    [Fact]
    public void A_sketch_extruded_joins_the_solid_whose_face_it_is_on_and_a_free_sketch_stays_a_new_solid()
    {
        var onFace = OnTheBoxsTop();
        var extrusion = onFace.Graph.Nodes[^1];
        Assert.Equal(new ChoiceValue("join"), Assert.IsType<Literal>(extrusion.Arguments["result"]).Value);
        Assert.Equal(new NodeReference(onFace.Graph.Nodes[0].Id), extrusion.Arguments["target"]);

        var free = Add(AppState.Empty, "part.box", "sketch.drawn", "op.extrude").Graph.Nodes[^1];
        Assert.Equal(new ChoiceValue("new"), Assert.IsType<Literal>(free.Arguments["result"]).Value);
        Assert.False(free.Arguments.ContainsKey("target"));
    }

    [Fact]
    public void A_hole_node_drills_the_solid_whose_face_its_points_are_on_and_a_free_sketch_leaves_it_to_the_maker()
    {
        var s = Add(AppState.Empty, "part.box", "sketch.drawn", "sketch.place");
        var box = s.Graph.Nodes[0].Id;
        s = Commands.SetArgument(s, s.Graph.Nodes[2].Id, "plane",
            Selectors.Make(Kerf.Swarf.Core.Selection.Selects.Faces, Selectors.Top, new NodeReference(box)));
        var hole = Add(s, "op.hole").Graph.Nodes[^1];
        Assert.Equal(new NodeReference(box), hole.Arguments["target"]);
        Assert.Equal(new NodeReference(s.Graph.Nodes[2].Id), hole.Arguments["at"]); // its lead: the placed sketch before it

        var free = Add(AppState.Empty, "part.box", "sketch.drawn", "op.hole").Graph.Nodes[^1];
        Assert.False(free.Arguments.ContainsKey("target"));
    }

    [Fact]
    public void Choosing_to_cut_fills_in_a_missing_target_in_the_same_step()
    {
        var s = OnTheBoxsTop();
        var id = s.Graph.Nodes[^1].Id;
        s = Commands.SetArgument(s, id, "target", null);
        s = Commands.SetArgument(s, id, "result", new Literal(new ChoiceValue("new")));
        var undos = s.History.Undo.Count;
        s = Commands.SetArgument(s, id, "result", new Literal(new ChoiceValue("cut")), Registry);
        Assert.Equal(new NodeReference(s.Graph.Nodes[0].Id), s.Graph[id].Arguments["target"]);
        Assert.Equal(undos + 1, s.History.Undo.Count);
    }

    [Fact]
    public async Task Shell_for_picked_faces_leaves_them_open_on_the_solid_they_were_picked_from()
    {
        var store = new PumpedStore();
        store.Dispatch(s => Add(s, "part.box"));
        await store.Settle();
        var box = store.State.Graph.Nodes[0].Id;
        var steps = Kerf.Swarf.Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");
        store.Dispatch(s => Commands.AddForSelection(s, Registry, "op.shell", Kerf.Swarf.Core.Selection.Selects.Faces, steps, null, box));
        await store.Settle();
        var shell = store.State.Graph.Nodes[1];
        Assert.Equal("op.shell", shell.Operation);
        Assert.Equal(new NodeReference(box), Sel.Of(shell, "openings")); // the solid it hollows is the one its openings are of
        Assert.Equal(Core.Selection.Selects.Faces, Sel.In(shell, "openings").Selects);
        // The new node's 10 mm box, walls 2 mm in, open at the top.
        Assert.Equal(1000 - 6 * 6 * 8, ((PartValue)store.State.ResultOf(shell.Id)!).Part.Volume, 6);
    }

    [Theory]
    [InlineData("faces", ".GroupBy(Axis.Z).Last()", 100.0)]
    [InlineData("edges", ".GroupBy(Axis.Z).Last()", 100.0)]
    public async Task Project_for_what_is_picked_draws_just_that_and_an_extrude_of_it_is_about_the_solid_it_was_picked_on(string picked, string rule, double area)
    {
        var store = new PumpedStore();
        store.Dispatch(s => Add(s, "part.box"));
        await store.Settle();
        var box = store.State.Graph.Nodes[0].Id;
        var of = picked == "faces" ? Kerf.Swarf.Core.Selection.Selects.Faces : Kerf.Swarf.Core.Selection.Selects.Edges;
        store.Dispatch(s => Commands.AddForSelection(s, Registry, "sketch.project", of, Kerf.Swarf.Core.Selection.SelectorSteps.Parse(rule), null, box));
        await store.Settle();
        var project = store.State.Graph.Nodes[1];
        Assert.Equal(new Literal(new ChoiceValue(picked)), project.Arguments["of"]);
        Assert.Equal(new NodeReference(box), Sel.Of(project, picked));
        Assert.Equal(area, ((SketchValue)store.State.ResultOf(project.Id)!).Sketch.Area, 6);

        store.Dispatch(s => Add(s, "op.extrude"));
        await store.Settle();
        var extrude = store.State.Graph.Nodes[2];
        store.Dispatch(s => Commands.SetArgument(s, extrude.Id, "result", new Literal(new ChoiceValue("cut")), Registry));
        await store.Settle();
        Assert.Equal(new NodeReference(box), store.State.Graph[extrude.Id].Arguments["target"]);
    }

    [Fact]
    public void A_text_along_a_path_is_about_the_solid_its_path_is_on_never_the_plane_it_was_on_before()
    {
        // Two boxes; the text is first on the one's face, then along a circle on the other's.
        static Argument Top(NodeId of) => new Selector(Kerf.Swarf.Core.Selection.Selects.Faces, new NodeReference(of), Kerf.Swarf.Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null);
        static Literal Choice(string key) => new(new ChoiceValue(key));
        var (first, second) = (Node.Create("part.box", 1), Node.Create("part.box", 1));
        var ring = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(6)).WithArgument("plane", Top(second.Id));
        var words = Node.Create("sketch.text", 1, ("lies", Choice("path")), ("path", new NodeReference(ring.Id)), ("plane", Top(first.Id)));
        Assert.Equal(new NodeReference(second.Id), TargetOf(words));
        Assert.Equal(new NodeReference(first.Id), TargetOf(words.WithArgument("lies", Choice("plane"))));

        Argument? TargetOf(Node text)
        {
            var store = new PumpedStore();
            store.Dispatch(s => Commands.Select(s with { Graph = Graph.Of(first, second, ring, text) }, text.Id));
            store.Dispatch(s => Add(s, "op.extrude"));
            return store.State.Graph.Nodes[^1].Arguments.GetValueOrDefault("target");
        }
    }

    [Theory]
    [InlineData("sketch.round-corners")]
    [InlineData("sketch.chamfer-corners")]
    [InlineData("sketch.hull")]
    [InlineData("sketch.line-to-shape")]
    [InlineData("sketch.full-round")]
    [InlineData("op.offset")]
    public void A_cut_finds_its_target_through_a_shape_made_of_a_section(string operation)
    {
        var box = Node.Create("part.box", 1);
        var section = Node.Create("sketch.section", 1, ("shape", new NodeReference(box.Id)));
        var input = operation switch { "op.offset" => "shape", "sketch.full-round" => "edge", _ => "sketch" };
        Argument from = operation == "sketch.full-round"
            ? new Selector(Kerf.Swarf.Core.Selection.Selects.Edges, new NodeReference(section.Id), Kerf.Swarf.Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.X).Last()"), null)
            : new NodeReference(section.Id);
        var shape = Node.Create(operation, 1, (input, from));
        var store = new PumpedStore();
        store.Dispatch(s => Commands.Select(s with { Graph = Graph.Of(box, section, shape) }, shape.Id));
        store.Dispatch(s => Add(s, "op.extrude"));
        var extrude = store.State.Graph.Nodes[^1];
        Assert.Equal(new NodeReference(shape.Id), extrude.Arguments["profile"]);
        Assert.Equal(new NodeReference(box.Id), extrude.Arguments["target"]);
    }

    [Fact]
    public async Task Full_round_for_a_picked_edge_of_a_sketch_rounds_that_end()
    {
        var store = new PumpedStore();
        store.Dispatch(s => Add(s, "sketch.superellipse"));
        await store.Settle();
        store.Dispatch(s => Commands.SetArgument(s, store.State.Graph.Nodes[0].Id, "order", new Literal(new NumberValue(1, Dimension.None)), Registry)); // a diamond
        store.Dispatch(s => Add(s, "sketch.chamfer-corners"));
        await store.Settle();
        var cut = store.State.Graph.Nodes[1];
        Assert.Equal(new NodeReference(store.State.Graph.Nodes[0].Id), cut.Arguments["sketch"]);
        store.Dispatch(s => Commands.AddForSelection(s, Registry, "sketch.full-round", Kerf.Swarf.Core.Selection.Selects.Edges,
            Kerf.Swarf.Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.X).Last()"), null, cut.Id));
        await store.Settle();
        var round = store.State.Graph.Nodes[2];
        Assert.Equal(new NodeReference(cut.Id), Sel.Of(round, "edge"));
        var (before, after) = (((SketchValue)store.State.ResultOf(cut.Id)!).Sketch, (SketchValue)store.State.ResultOf(round.Id)!);
        Assert.NotEqual(before.Area, after.Sketch.Area, 3);
        Assert.Single(after.Sketch.Edges(), e => e.GeometryKind == Kerf.Modeling.GeometryKind.Circle);
        Assert.NotNull(after.Frame);
    }

    [Fact]
    public async Task Draft_and_thicken_for_picked_faces_work_on_the_solid_they_were_picked_from()
    {
        var store = new PumpedStore();
        store.Dispatch(s => Add(s, "part.box"));
        await store.Settle();
        var box = store.State.Graph.Nodes[0].Id;
        var of = Kerf.Swarf.Core.Selection.Selects.Faces;

        // The 10 mm box's four sides, tilted 3° about z = 0, its bottom, as it stands on the XY plane: narrower going up.
        var sides = Kerf.Swarf.Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z)[1]");
        store.Dispatch(s => Commands.AddForSelection(s, Registry, "op.draft", of, sides, null, box));
        await store.Settle();
        var draft = store.State.Graph.Nodes[1];
        Assert.Equal(new NodeReference(box), Sel.Of(draft, "faces"));
        Assert.Equal(of, Sel.In(draft, "faces").Selects);
        var t = Math.Tan(3 * Math.PI / 180);
        Assert.Equal(1000 - 2000 * t + 4000 * t * t / 3, ((PartValue)store.State.ResultOf(draft.Id)!).Part.Volume, 6);

        // The box's top thickened joins the box it was picked from: 2 mm taller.
        var top = Kerf.Swarf.Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");
        store.Dispatch(s => Commands.AddForSelection(s, Registry, "op.thicken", of, top, null, box));
        await store.Settle();
        var thicken = store.State.Graph.Nodes[1];
        Assert.Equal("op.thicken", thicken.Operation);
        Assert.Equal(new ChoiceValue("join"), Assert.IsType<Literal>(thicken.Arguments["result"]).Value);
        Assert.Equal(10 * 10 * 12, ((PartValue)store.State.ResultOf(thicken.Id)!).Part.Volume, 6);

        // The draft came straight after the box and worked on it, so it now works on the thickened box: its faces are
        // the thickened box's, which is the one reference there is.
        var drafted = store.State.Graph.Nodes[2];
        Assert.Equal(draft.Id, drafted.Id);
        Assert.Equal(new NodeReference(thicken.Id), Sel.Of(drafted, "faces"));
    }

    [Fact]
    public async Task Sweep_along_picked_edges_takes_them_as_its_path_and_asks_for_a_sketch()
    {
        // The path takes edges as well as a curve (AlsoAccepts), and the picks go there; the sketch to sweep is the
        // user's to choose, so the node says it needs one rather than guessing.
        var store = new PumpedStore();
        store.Dispatch(s => Add(s, "part.box"));
        await store.Settle();
        var box = store.State.Graph.Nodes[0].Id;
        var steps = Kerf.Swarf.Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");
        store.Dispatch(s => Commands.AddForSelection(s, Registry, "op.sweep", Kerf.Swarf.Core.Selection.Selects.Edges, steps, null, box));
        await store.Settle();
        var sweep = store.State.Graph.Nodes[1];
        Assert.Equal("op.sweep", sweep.Operation);
        Assert.Equal(Kerf.Swarf.Core.Selection.Selects.Edges, Sel.In(sweep, "path").Selects);
        Assert.False(sweep.Arguments.ContainsKey("sketch"));
        Assert.IsType<ErrorValue>(store.State.ResultOf(sweep.Id));
    }

    [Fact]
    public async Task A_draft_added_from_the_palette_offers_the_sides_first_and_works_with_them()
    {
        // A new Draft has no faces chosen (D7); the faces halfway up (a box's four sides) are offered first, not the top,
        // which can't be drafted about a plane it's parallel to: chosen, it's a solid, narrower at the top.
        var store = new PumpedStore();
        store.Dispatch(s => Add(s, "part.box", "op.draft"));
        await store.Settle();
        var draft = store.State.Graph.Nodes[1];
        Assert.Equal("unset", Sel.Steps(draft, "faces"));
        var first = Selectors.Suggestions(Registry.Default.Find("op.draft")!.Parameter("faces"), Core.Selection.Selects.Faces, Sel.Of(draft, "faces"))[0];
        store.Dispatch(s => Commands.SetSteps(s, draft.Id, "faces", first));
        await store.Settle();
        draft = store.State.Graph.Nodes[1];
        Assert.Equal(".GroupBy(Axis.Z)[1]", Sel.Steps(draft, "faces"));
        var part = Assert.IsType<PartValue>(store.State.ResultOf(draft.Id)).Part;
        Assert.True(part.IsValid);
        Assert.NotEqual(1000, part.Volume, 3);
    }

    [Fact]
    public void A_new_mirror_or_pattern_joins_the_solid_it_copies()
    {
        foreach (var op in new[] { "op.mirror", "op.pattern-line", "op.pattern-circle" })
        {
            var node = Add(AppState.Empty, "part.box", op).Graph.Nodes[1];
            Assert.Equal(new ChoiceValue("join"), Assert.IsType<Literal>(node.Arguments["result"]).Value);
            Assert.Equal(node.Arguments["shape"], node.Arguments["target"]); // the box before it, by id
            Assert.IsType<NodeReference>(node.Arguments["target"]);
        }
    }

    [Fact]
    public void Undo_and_redo_walk_the_history_of_graphs()
    {
        var s = Add(AppState.Empty, "part.box", "part.sphere");
        var two = s.Graph;
        s = Commands.DeleteNode(s, s.Graph.Nodes[1].Id);
        Assert.Single(s.Graph.Nodes);
        s = Commands.Undo(s);
        Assert.Same(two, s.Graph);
        Assert.True(s.CanRedo);
        s = Commands.Redo(s);
        Assert.Single(s.Graph.Nodes);
        s = Commands.Undo(Commands.Undo(Commands.Undo(s)));
        Assert.Empty(s.Graph.Nodes);
        Assert.False(s.CanUndo);
        Assert.Same(s, Commands.Undo(s)); // nothing to undo: nothing changes
    }

    [Fact]
    public void An_edit_after_undo_drops_the_redo_history()
    {
        var s = Commands.Undo(Add(AppState.Empty, "part.box", "part.sphere"));
        Assert.True(s.CanRedo);
        Assert.False(Commands.AddNode(s, Registry, "part.cylinder").CanRedo);
    }

    [Fact]
    public void A_command_that_changes_nothing_returns_the_same_state()
    {
        var s = Add(AppState.Empty, "part.box");
        var id = s.Graph.Nodes[0].Id;
        Assert.Same(s, Commands.SetArgument(s, id, "length", s.Graph[id].Arguments["length"]));
        Assert.Same(s, Moves.Step(s, id, -1, MoveMode.Carry).State);
        Assert.Same(s, Commands.Rename(s, id, null));
        Assert.Same(s, Commands.Select(s, id));
    }

    [Fact]
    public void Names_are_unique_and_blank_means_none()
    {
        var s = Add(AppState.Empty, "part.box", "part.sphere");
        var (a, b) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        s = Commands.Rename(s, a, "  base ");
        Assert.Equal("base", s.Graph[a].Name);
        Assert.Contains("already called \"base\"", Commands.CheckName(s.Graph, b, "Base"));
        Assert.Same(s, Commands.Rename(s, b, "base"));
        Assert.Null(Commands.Rename(s, a, " ").Graph[a].Name);
    }

    [Fact]
    public void Referring_to_an_unnamed_node_names_it_in_the_same_step_unless_it_is_the_node_before()
    {
        var s = Add(AppState.Empty, "part.box", "part.cylinder", "op.cut");
        var (box, cylinder, cut) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id, s.Graph.Nodes[2].Id);
        var before = s.Graph;
        s = Commands.Reference(s, Registry, cut, "target", box);
        Assert.Equal("box1", s.Graph[box].Name); // further away than directly before: the row must name it
        Assert.Equal(new NodeReference(box), s.Graph[cut].Arguments["target"]);
        Assert.Same(before, Commands.Undo(s).Graph); // one step

        // The node directly before, in an input the rail shows, needs no name (D1 of docs/format-4.md).
        s = Commands.Reference(s, Registry, cut, "tool", cylinder);
        Assert.Null(s.Graph[cylinder].Name);
        Assert.Equal(new NodeReference(cylinder), s.Graph[cut].Arguments["tool"]);

        // A path into it is one of its values, written by name however near it is.
        s = Add(s, "value.group");
        var group = s.Graph.Nodes[^1].Id;
        s = Commands.AddInto(s, Registry, "value.number", group, "nodes");
        s = Commands.Rename(s, s.Graph[group].Blocks[0].Nodes[0].Id, "size");
        s = Commands.Select(s, group);
        s = Add(s, "part.box");
        s = Commands.Reference(s, Registry, s.Graph.Nodes[^1].Id, "length", group, [new NameStep("size")]);
        Assert.Equal("group1", s.Graph[group].Name);
    }

    [Fact]
    public void Moving_a_node_keeps_its_references()
    {
        var s = Add(AppState.Empty, "part.box", "part.sphere", "part.cylinder");
        var last = s.Graph.Nodes[2].Id;
        s = Moves.Step(s, last, -1, MoveMode.Carry).State; // three shapes using nothing: each step keeps the graph
        s = Moves.Step(s, last, -1, MoveMode.Carry).State;
        Assert.Equal(last, s.Graph.Nodes[0].Id);
        Assert.Equal(last, s.Selected);
    }

    [Fact]
    public void Deleting_selects_the_next_node_or_the_last()
    {
        var s = Add(AppState.Empty, "part.box", "part.sphere", "part.cylinder");
        var ids = s.Graph.Nodes.Select(r => r.Id).ToArray();
        Assert.Equal(ids[2], Commands.DeleteNode(Commands.Select(s, ids[1]), ids[1]).Selected);
        Assert.Equal(ids[1], Commands.DeleteNode(s, ids[2]).Selected);
    }

    [Fact]
    public void Saving_and_undoing_back_to_the_saved_graph_is_clean()
    {
        var s = Commands.Saved(Add(AppState.Empty, "part.box"), "a.swarf");
        Assert.False(s.Dirty);
        Assert.Equal("a.swarf – Swarf", s.Title);
        s = Commands.AddNode(s, Registry, "part.sphere");
        Assert.True(s.Dirty);
        Assert.StartsWith("• a.swarf", s.Title);
        Assert.False(Commands.Undo(s).Dirty);
    }

    [Fact]
    public void Results_for_an_older_graph_are_ignored()
    {
        var s = Add(AppState.Empty, "part.box");
        var old = s.Graph;
        s = Commands.AddNode(s, Registry, "part.sphere");
        var results = new Dictionary<NodeId, Value> { [old.Nodes[0].Id] = new NumberValue(1, Dimension.None) };
        Assert.Same(s, Commands.WithResults(s, old, results, false));
        Assert.Null(s.ResultOf(old.Nodes[0].Id));
    }
}

public sealed class StoreTests
{
    [Fact]
    public async Task An_edit_is_evaluated_and_each_result_shown()
    {
        var p = new PumpedStore();
        p.Dispatch(s => Commands.AddNode(s, Registry.Default, "part.box"));
        Assert.True(p.State.Evaluating);
        Assert.Null(p.State.ResultOf(p.State.Graph.Nodes[0].Id)); // never an older result in the meantime
        await p.Settle();
        Assert.False(p.State.Evaluating);
        Assert.Equal(1000, Assert.IsType<PartValue>(p.State.ResultOf(p.State.Graph.Nodes[0].Id)).Part.Volume, 6);
    }

    [Fact]
    public async Task A_failing_node_shows_its_error_and_the_nodes_after_it_say_they_couldnt_run()
    {
        var p = new PumpedStore();
        p.Dispatch(s => Commands.AddNode(s, Registry.Default, "part.box"));
        p.Dispatch(s => Sel.Ruled(Commands.AddNode(s, Registry.Default, "op.fillet")));
        var fillet = p.State.Graph.Nodes[1].Id;
        p.Dispatch(s => Commands.SetArgument(s, fillet, "radius", new Literal(new NumberValue(50, Dimension.Length))));
        p.Dispatch(s => Commands.AddNode(s, Registry.Default, "op.move"));
        await p.Settle();
        Assert.IsType<ErrorValue>(p.State.ResultOf(fillet));
        Assert.Equal("swarf.not-run", Assert.IsType<ErrorValue>(p.State.ResultOf(p.State.Graph.Nodes[2].Id)).Code);
    }

    [Fact]
    public async Task The_bracket_example_evaluates_without_errors()
    {
        var p = new PumpedStore();
        var graph = Examples.Bracket();
        p.Dispatch(_ => Commands.Opened(graph, "bracket"));
        await p.Settle();
        Assert.All(graph.Nodes, r => Assert.IsNotType<ErrorValue>(p.State.ResultOf(r.Id)));
    }
}

public sealed class ShownTests
{
    [Fact]
    public async Task The_view_shows_the_selected_nodes_solid_or_what_a_selector_selects()
    {
        var p = new PumpedStore();
        var graph = Examples.Bracket();
        p.Dispatch(_ => Commands.Opened(graph, "bracket"));
        await p.Settle();

        p.Dispatch(s => Commands.Select(s, graph.Nodes[0].Id));
        var plate = Shown.For(p.State)!;
        Assert.NotNull(plate);
        Assert.Equal(graph.Nodes[0].Id, plate.Node);
        Assert.Empty(plate.Edges);

        // Add a selector of the plate's vertical edges after the plate: the view shows the plate, four edges marked.
        p.Dispatch(s => Commands.AddNode(s, Registry.Default, "select.edges"));
        var selector = p.State.Selected!.Value;
        p.Dispatch(s => Commands.SetSteps(s, selector, null, Core.Selection.SelectorSteps.Parse(".ParallelTo(Axis.Z)")));
        await p.Settle();
        var edges = Shown.For(p.State)!;
        Assert.NotNull(edges);
        Assert.Equal(graph.Nodes[0].Id, edges.Node);
        Assert.Equal(4, edges.Edges.Count);
        Assert.Equal(4, edges.Edges.Distinct().Count());
    }

    [Fact]
    public async Task A_failed_node_shows_the_solid_above_and_says_why()
    {
        var p = new PumpedStore();
        p.Dispatch(s => Commands.AddNode(s, Registry.Default, "part.box"));
        p.Dispatch(s => Commands.AddNode(s, Registry.Default, "op.join")); // no tool: missing
        await p.Settle();
        var shown = Shown.For(p.State)!;
        Assert.NotNull(shown);
        Assert.Equal(p.State.Graph.Nodes[0].Id, shown.Node);
        Assert.Equal("Node 2 failed; showing node 1.", shown.Note);
    }
}

public sealed class NodeTextTests
{
    [Fact]
    public void Nodes_read_as_the_vision_shows_them()
    {
        var graph = Examples.Bracket();
        string Text(int i) => NodeText.Describe(graph, Registry.Default, graph.Nodes[i]);
        Assert.Equal("Box: 80 × 50 × 8 mm", Text(0));
        Assert.Equal("Fillet: edges › parallel to Z, 6 mm", Text(1));
        // The tool is the node before, joined by the rail, and a Join's lead is its tool (D1; it was its target until
        // F3b): so it is left out of the text, and the target is written, labelled.
        Assert.Equal("Join: target node 2", Text(3));
        Assert.Equal("Fillet: outer edges of the top faces, 1.5 mm", Text(6)); // the boss's top edge, not the bore's mouth (D7)
        Assert.Equal("Fillet: edges(above: .OuterEdgesOf(faces(above: .GroupBy(Axis.Z).Last()))), 1.5 mm", NodeText.Describe(graph, Registry.Default, graph.Nodes[6], nameBefore: true));
        Assert.Equal("Cut: target node 7", Text(9));

        // For the assistants every input is named: an unseen one once hid a cut with the wrong tool.
        Assert.Equal("Cut: target node 7, tool node 9", NodeText.Describe(graph, Registry.Default, graph.Nodes[9], nameBefore: true));
        // A selector is written for them as they read it (D19): its shape first, then its steps in Kerf's spelling.
        Assert.Equal("Fillet: edges(@plate: .ParallelTo(Axis.Z)), 6 mm", NodeText.Describe(graph, Registry.Default, graph.Nodes[1], nameBefore: true));
    }

    [Fact]
    public void Dependencies_count_the_node_above_and_references_inside_selectors()
    {
        var graph = Examples.Bracket();
        var d = new Dependencies(graph);
        var nodes = graph.Nodes;
        Assert.Equal([nodes[0].Id], d.Uses(nodes[1].Id));                 // the fillet works on the plate above, its selector too
        Assert.Equal([nodes[1].Id, nodes[2].Id], d.Uses(nodes[3].Id).OrderBy(id => graph.IndexOf(id)));
        Assert.Contains(nodes[3].Id, d.UsedBy(nodes[2].Id));
        Assert.Equal([nodes[5].Id], d.UsedBy(nodes[3].Id));                  // only the cut: the bore below it takes nothing
    }
}
