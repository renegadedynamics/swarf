using System.Collections.Concurrent;
using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>A store whose posted work runs when the test pumps it, standing in for the UI thread.</summary>
internal sealed class PumpedStore
{
    private readonly ConcurrentQueue<Action> _queue = new();

    public PumpedStore() => Store = new AppStore(_queue.Enqueue);

    public AppStore Store { get; }
    public AppState State => Store.State;

    public void Dispatch(Func<AppState, AppState> command) => Store.Dispatch(command);

    /// <summary>Runs posted work until the latest evaluation has finished.</summary>
    public async Task Settle()
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (!Store.Idle.IsCompleted || !_queue.IsEmpty)
        {
            while (_queue.TryDequeue(out var action))
            {
                action();
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The evaluation didn't finish.");
            }

            await Task.Delay(5);
        }
    }
}

public sealed class CommandsTests
{
    private static readonly Registry Registry = Registry.Default;

    private static AppState Add(AppState s, params string[] operations) =>
        operations.Aggregate(s, (st, op) => Commands.AddRow(st, Registry, op));

    [Fact]
    public void A_new_row_goes_after_the_selected_one_and_is_selected()
    {
        var s = Add(AppState.Empty, "part.box", "part.sphere");
        s = Commands.Select(s, s.Sheet.Rows[0].Id);
        s = Commands.AddRow(s, Registry, "part.cylinder");
        Assert.Equal(["part.box", "part.cylinder", "part.sphere"], s.Sheet.Rows.Select(r => r.Operation));
        Assert.Equal(s.Sheet.Rows[1].Id, s.Selected);
    }

    [Fact]
    public void A_new_row_is_filled_in_as_a_maker_would_expect()
    {
        var s = Add(AppState.Empty, "part.box", "op.fillet");
        var box = s.Sheet.Rows[0];
        Assert.Equal(new Literal(new NumberValue(10, Dimension.Length)), box.Arguments["length"]);

        var fillet = s.Sheet.Rows[1];
        Assert.IsType<Above>(fillet.Arguments["shape"]);
        var edges = Assert.IsType<Call>(fillet.Arguments["edges"]); // the top edges of the row above
        Assert.Equal("select.edges", edges.Operation);
        Assert.Equal(new Literal(new TextValue(".GroupBy(Axis.Z).Last()")), edges.Arguments["steps"]);

        var union = Commands.AddRow(s, Registry, "op.union").Sheet.Rows[2];
        Assert.IsType<Above>(union.Arguments["shape"]);
        Assert.False(union.Arguments.ContainsKey("tool")); // left for the user, and shown as missing
    }

    [Fact]
    public void Extrude_after_a_faces_row_takes_it_and_after_a_solid_selects_its_top_faces()
    {
        var afterFaces = Add(AppState.Empty, "part.box", "select.faces", "op.extrude").Sheet.Rows[2];
        Assert.IsType<Above>(afterFaces.Arguments["faces"]);
        var afterSolid = Add(AppState.Empty, "part.box", "op.extrude").Sheet.Rows[1];
        Assert.Equal("select.faces", Assert.IsType<Call>(afterSolid.Arguments["faces"]).Operation);
    }

    [Fact]
    public void A_new_extrusion_joins_the_solid_its_faces_came_from()
    {
        // Its top faces, inline: the box is the row above, so the target is too.
        var inline = Add(AppState.Empty, "part.box", "op.extrude").Sheet.Rows[1];
        Assert.Equal(new ChoiceValue("Join"), Assert.IsType<Literal>(inline.Arguments["result"]).Value);
        Assert.IsType<Above>(inline.Arguments["target"]);

        // Through a faces row: the box, two rows up, named so the reference shows its name (C7).
        var s = Add(AppState.Empty, "part.box", "select.faces", "op.extrude");
        var box = s.Sheet.Rows[0];
        Assert.Equal(new RowReference(box.Id), s.Sheet.Rows[2].Arguments["target"]);
        Assert.NotNull(box.Name);
    }

    // A box, a circle placed on its top face (as picking the face does), and the circle extruded.
    private static AppState OnTheBoxsTop()
    {
        var s = Add(AppState.Empty, "part.box", "sketch.circle", "sketch.on-face");
        var box = s.Sheet.Rows[0].Id;
        s = Commands.SetArgument(s, s.Sheet.Rows[2].Id, "face",
            Selectors.Inline(Kerf.Swarf.Core.Selection.SelectorOf.Faces, Selectors.Top, new RowReference(box)));
        return Add(s, "op.extrude-sketch");
    }

    [Fact]
    public void A_sketch_extruded_joins_the_solid_whose_face_it_is_on_and_a_free_sketch_stays_a_new_solid()
    {
        var onFace = OnTheBoxsTop();
        var extrusion = onFace.Sheet.Rows[^1];
        Assert.Equal(new ChoiceValue("Join"), Assert.IsType<Literal>(extrusion.Arguments["result"]).Value);
        Assert.Equal(new RowReference(onFace.Sheet.Rows[0].Id), extrusion.Arguments["target"]);

        var free = Add(AppState.Empty, "part.box", "sketch.circle", "op.extrude-sketch").Sheet.Rows[^1];
        Assert.Equal(new ChoiceValue("New solid"), Assert.IsType<Literal>(free.Arguments["result"]).Value);
        Assert.False(free.Arguments.ContainsKey("target"));
    }

    [Fact]
    public void A_hole_row_drills_the_solid_whose_face_its_points_are_on_and_a_free_sketch_leaves_it_to_the_maker()
    {
        var s = Add(AppState.Empty, "part.box", "sketch.constrained", "sketch.on-face");
        var box = s.Sheet.Rows[0].Id;
        s = Commands.SetArgument(s, s.Sheet.Rows[2].Id, "face",
            Selectors.Inline(Kerf.Swarf.Core.Selection.SelectorOf.Faces, Selectors.Top, new RowReference(box)));
        var hole = Add(s, "op.hole").Sheet.Rows[^1];
        Assert.Equal(new RowReference(box), hole.Arguments["shape"]);
        Assert.Equal(Above.Instance, hole.Arguments["sketch"]);

        var free = Add(AppState.Empty, "part.box", "sketch.constrained", "op.hole").Sheet.Rows[^1];
        Assert.False(free.Arguments.ContainsKey("shape"));
    }

    [Fact]
    public void Choosing_to_cut_fills_in_a_missing_target_in_the_same_step()
    {
        var s = OnTheBoxsTop();
        var id = s.Sheet.Rows[^1].Id;
        s = Commands.SetArgument(s, id, "target", null);
        s = Commands.SetArgument(s, id, "result", new Literal(new ChoiceValue("New solid")));
        var undos = s.History.Undo.Count;
        s = Commands.SetArgument(s, id, "result", new Literal(new ChoiceValue("Cut")), Registry);
        Assert.Equal(new RowReference(s.Sheet.Rows[0].Id), s.Sheet[id].Arguments["target"]);
        Assert.Equal(undos + 1, s.History.Undo.Count);
    }

    [Fact]
    public async Task Shell_for_picked_faces_leaves_them_open_on_the_solid_they_were_picked_from()
    {
        var store = new PumpedStore();
        store.Dispatch(s => Add(s, "part.box"));
        await store.Settle();
        var box = store.State.Sheet.Rows[0].Id;
        var steps = Kerf.Swarf.Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");
        store.Dispatch(s => Commands.AddForSelection(s, Registry, "op.shell", Kerf.Swarf.Core.Selection.SelectorOf.Faces, steps, "", box));
        await store.Settle();
        var shell = store.State.Sheet.Rows[1];
        Assert.Equal("op.shell", shell.Operation);
        Assert.IsType<Above>(shell.Arguments["shape"]);
        Assert.Equal("select.faces", Assert.IsType<Call>(shell.Arguments["openings"]).Operation);
        // The new row's 10 mm box, walls 2 mm in, open at the top.
        Assert.Equal(1000 - 6 * 6 * 8, ((PartValue)store.State.ResultOf(shell.Id)!).Part.Volume, 6);
    }

    [Fact]
    public async Task Draft_and_thicken_for_picked_faces_work_on_the_solid_they_were_picked_from()
    {
        var store = new PumpedStore();
        store.Dispatch(s => Add(s, "part.box"));
        await store.Settle();
        var box = store.State.Sheet.Rows[0].Id;
        var of = Kerf.Swarf.Core.Selection.SelectorOf.Faces;

        // The 10 mm box's four sides, tilted 3° about z = 0: narrower at the top, wider at the bottom.
        var sides = Kerf.Swarf.Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z)[1]");
        store.Dispatch(s => Commands.AddForSelection(s, Registry, "op.draft", of, sides, "", box));
        await store.Settle();
        var draft = store.State.Sheet.Rows[1];
        Assert.IsType<Above>(draft.Arguments["shape"]);
        Assert.Equal("select.faces", Assert.IsType<Call>(draft.Arguments["faces"]).Operation);
        var t = Math.Tan(3 * Math.PI / 180);
        Assert.Equal(1000 + 4 * t * t * 250 / 3, ((PartValue)store.State.ResultOf(draft.Id)!).Part.Volume, 6);

        // The box's top thickened joins the box it was picked from: 2 mm taller.
        var top = Kerf.Swarf.Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");
        store.Dispatch(s => Commands.AddForSelection(s, Registry, "op.thicken", of, top, "", box));
        await store.Settle();
        var thicken = store.State.Sheet.Rows[1];
        Assert.Equal("op.thicken", thicken.Operation);
        Assert.Equal(new ChoiceValue("Join"), Assert.IsType<Literal>(thicken.Arguments["result"]).Value);
        Assert.Equal(10 * 10 * 12, ((PartValue)store.State.ResultOf(thicken.Id)!).Part.Volume, 6);
    }

    [Fact]
    public async Task Sweep_along_picked_edges_takes_them_as_its_path_and_asks_for_a_sketch()
    {
        // The path takes edges as well as an outline (AlsoAccepts), and the picks go there; the sketch to sweep is the
        // user's to choose, so the row says it needs one rather than guessing.
        var store = new PumpedStore();
        store.Dispatch(s => Add(s, "part.box"));
        await store.Settle();
        var box = store.State.Sheet.Rows[0].Id;
        var steps = Kerf.Swarf.Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");
        store.Dispatch(s => Commands.AddForSelection(s, Registry, "op.sweep", Kerf.Swarf.Core.Selection.SelectorOf.Edges, steps, "", box));
        await store.Settle();
        var sweep = store.State.Sheet.Rows[1];
        Assert.Equal("op.sweep", sweep.Operation);
        Assert.Equal("select.edges", Assert.IsType<Call>(sweep.Arguments["path"]).Operation);
        Assert.False(sweep.Arguments.ContainsKey("sketch"));
        Assert.IsType<ErrorValue>(store.State.ResultOf(sweep.Id));
    }

    [Fact]
    public async Task A_draft_added_from_the_palette_tilts_the_sides_and_works()
    {
        // A new Draft starts with the faces halfway up (a box's four sides), not the top, which can't be drafted about a
        // plane it's parallel to: added after a box, it's a solid at once, narrower at the top.
        var store = new PumpedStore();
        store.Dispatch(s => Add(s, "part.box", "op.draft"));
        await store.Settle();
        var draft = store.State.Sheet.Rows[1];
        Assert.Equal(".GroupBy(Axis.Z)[1]", Kerf.Swarf.State.Selectors.StepsOf(Assert.IsType<Call>(draft.Arguments["faces"]).Arguments)!.ToString());
        var part = Assert.IsType<PartValue>(store.State.ResultOf(draft.Id)).Part;
        Assert.True(part.IsValid);
        Assert.NotEqual(1000, part.Volume, 3);
    }

    [Fact]
    public void A_new_mirror_or_pattern_joins_the_solid_it_copies()
    {
        foreach (var op in new[] { "op.mirror", "op.pattern-line", "op.pattern-circle" })
        {
            var row = Add(AppState.Empty, "part.box", op).Sheet.Rows[1];
            Assert.Equal(new ChoiceValue("Join"), Assert.IsType<Literal>(row.Arguments["result"]).Value);
            Assert.IsType<Above>(row.Arguments["target"]);
        }
    }

    [Fact]
    public void Undo_and_redo_walk_the_history_of_sheets()
    {
        var s = Add(AppState.Empty, "part.box", "part.sphere");
        var two = s.Sheet;
        s = Commands.DeleteRow(s, s.Sheet.Rows[1].Id);
        Assert.Single(s.Sheet.Rows);
        s = Commands.Undo(s);
        Assert.Same(two, s.Sheet);
        Assert.True(s.CanRedo);
        s = Commands.Redo(s);
        Assert.Single(s.Sheet.Rows);
        s = Commands.Undo(Commands.Undo(Commands.Undo(s)));
        Assert.Empty(s.Sheet.Rows);
        Assert.False(s.CanUndo);
        Assert.Same(s, Commands.Undo(s)); // nothing to undo: nothing changes
    }

    [Fact]
    public void An_edit_after_undo_drops_the_redo_history()
    {
        var s = Commands.Undo(Add(AppState.Empty, "part.box", "part.sphere"));
        Assert.True(s.CanRedo);
        Assert.False(Commands.AddRow(s, Registry, "part.cylinder").CanRedo);
    }

    [Fact]
    public void A_command_that_changes_nothing_returns_the_same_state()
    {
        var s = Add(AppState.Empty, "part.box");
        var id = s.Sheet.Rows[0].Id;
        Assert.Same(s, Commands.SetArgument(s, id, "length", s.Sheet[id].Arguments["length"]));
        Assert.Same(s, Commands.MoveRow(s, id, -1));
        Assert.Same(s, Commands.Rename(s, id, null));
        Assert.Same(s, Commands.Select(s, id));
    }

    [Fact]
    public void Names_are_unique_and_blank_means_none()
    {
        var s = Add(AppState.Empty, "part.box", "part.sphere");
        var (a, b) = (s.Sheet.Rows[0].Id, s.Sheet.Rows[1].Id);
        s = Commands.Rename(s, a, "  base ");
        Assert.Equal("base", s.Sheet[a].Name);
        Assert.Contains("already called \"base\"", Commands.CheckName(s.Sheet, b, "Base"));
        Assert.Same(s, Commands.Rename(s, b, "base"));
        Assert.Null(Commands.Rename(s, a, " ").Sheet[a].Name);
    }

    [Fact]
    public void Referring_to_an_unnamed_row_names_it_in_the_same_step()
    {
        var s = Add(AppState.Empty, "part.box", "part.cylinder", "op.cut");
        var (box, cylinder, cut) = (s.Sheet.Rows[0].Id, s.Sheet.Rows[1].Id, s.Sheet.Rows[2].Id);
        s = Commands.SetArgument(s, cut, "shape", new RowReference(box));
        var before = s.Sheet;
        s = Commands.Reference(s, Registry, cut, "tool", cylinder);
        Assert.Equal("cylinder1", s.Sheet[cylinder].Name);
        Assert.Equal(new RowReference(cylinder), s.Sheet[cut].Arguments["tool"]);
        Assert.Same(before, Commands.Undo(s).Sheet); // one step
    }

    [Fact]
    public void Moving_a_row_keeps_its_references()
    {
        var s = Add(AppState.Empty, "part.box", "part.sphere", "part.cylinder");
        var last = s.Sheet.Rows[2].Id;
        s = Commands.MoveRow(s, last, -2);
        Assert.Equal(last, s.Sheet.Rows[0].Id);
        Assert.Equal(last, s.Selected);
    }

    [Fact]
    public void Deleting_selects_the_next_row_or_the_last()
    {
        var s = Add(AppState.Empty, "part.box", "part.sphere", "part.cylinder");
        var ids = s.Sheet.Rows.Select(r => r.Id).ToArray();
        Assert.Equal(ids[2], Commands.DeleteRow(Commands.Select(s, ids[1]), ids[1]).Selected);
        Assert.Equal(ids[1], Commands.DeleteRow(s, ids[2]).Selected);
    }

    [Fact]
    public void Saving_and_undoing_back_to_the_saved_sheet_is_clean()
    {
        var s = Commands.Saved(Add(AppState.Empty, "part.box"), "a.swarf");
        Assert.False(s.Dirty);
        Assert.Equal("a.swarf – Swarf", s.Title);
        s = Commands.AddRow(s, Registry, "part.sphere");
        Assert.True(s.Dirty);
        Assert.StartsWith("• a.swarf", s.Title);
        Assert.False(Commands.Undo(s).Dirty);
    }

    [Fact]
    public void Results_for_an_older_sheet_are_ignored()
    {
        var s = Add(AppState.Empty, "part.box");
        var old = s.Sheet;
        s = Commands.AddRow(s, Registry, "part.sphere");
        var results = new Dictionary<RowId, Value> { [old.Rows[0].Id] = new NumberValue(1, Dimension.None) };
        Assert.Same(s, Commands.WithResults(s, old, results, false));
        Assert.Null(s.ResultOf(old.Rows[0].Id));
    }
}

public sealed class StoreTests
{
    [Fact]
    public async Task An_edit_is_evaluated_and_each_result_shown()
    {
        var p = new PumpedStore();
        p.Dispatch(s => Commands.AddRow(s, Registry.Default, "part.box"));
        Assert.True(p.State.Evaluating);
        Assert.Null(p.State.ResultOf(p.State.Sheet.Rows[0].Id)); // never an older result in the meantime
        await p.Settle();
        Assert.False(p.State.Evaluating);
        Assert.Equal(1000, Assert.IsType<PartValue>(p.State.ResultOf(p.State.Sheet.Rows[0].Id)).Part.Volume, 6);
    }

    [Fact]
    public async Task A_failing_row_shows_its_error_and_the_rows_after_it_say_they_couldnt_run()
    {
        var p = new PumpedStore();
        p.Dispatch(s => Commands.AddRow(s, Registry.Default, "part.box"));
        p.Dispatch(s => Commands.AddRow(s, Registry.Default, "op.fillet"));
        var fillet = p.State.Sheet.Rows[1].Id;
        p.Dispatch(s => Commands.SetArgument(s, fillet, "radius", new Literal(new NumberValue(50, Dimension.Length))));
        p.Dispatch(s => Commands.AddRow(s, Registry.Default, "op.move"));
        await p.Settle();
        Assert.IsType<ErrorValue>(p.State.ResultOf(fillet));
        Assert.Equal("swarf.not-run", Assert.IsType<ErrorValue>(p.State.ResultOf(p.State.Sheet.Rows[2].Id)).Code);
    }

    [Fact]
    public async Task The_bracket_example_evaluates_without_errors()
    {
        var p = new PumpedStore();
        var sheet = Examples.Bracket();
        p.Dispatch(_ => Commands.Opened(sheet, "bracket"));
        await p.Settle();
        Assert.All(sheet.Rows, r => Assert.IsNotType<ErrorValue>(p.State.ResultOf(r.Id)));
    }
}

public sealed class ShownTests
{
    [Fact]
    public async Task The_view_shows_the_selected_rows_solid_or_what_a_selector_selects()
    {
        var p = new PumpedStore();
        var sheet = Examples.Bracket();
        p.Dispatch(_ => Commands.Opened(sheet, "bracket"));
        await p.Settle();

        p.Dispatch(s => Commands.Select(s, sheet.Rows[0].Id));
        var plate = Shown.For(p.State)!;
        Assert.NotNull(plate);
        Assert.Equal(sheet.Rows[0].Id, plate.Row);
        Assert.Empty(plate.Edges);

        // Add a selector of the plate's vertical edges after the plate: the view shows the plate, four edges marked.
        p.Dispatch(s => Commands.AddRow(s, Registry.Default, "select.edges"));
        var selector = p.State.Selected!.Value;
        p.Dispatch(s => Commands.SetSteps(s, selector, null, Core.Selection.SelectorSteps.Parse(".ParallelTo(Axis.Z)"), ""));
        await p.Settle();
        var edges = Shown.For(p.State)!;
        Assert.NotNull(edges);
        Assert.Equal(sheet.Rows[0].Id, edges.Row);
        Assert.Equal(4, edges.Edges.Count);
        Assert.Equal(4, edges.Edges.Distinct().Count());
    }

    [Fact]
    public async Task A_failed_row_shows_the_solid_above_and_says_why()
    {
        var p = new PumpedStore();
        p.Dispatch(s => Commands.AddRow(s, Registry.Default, "part.box"));
        p.Dispatch(s => Commands.AddRow(s, Registry.Default, "op.union")); // no tool: missing
        await p.Settle();
        var shown = Shown.For(p.State)!;
        Assert.NotNull(shown);
        Assert.Equal(p.State.Sheet.Rows[0].Id, shown.Row);
        Assert.Equal("Row 2 failed; showing row 1.", shown.Note);
    }
}

public sealed class RowTextTests
{
    [Fact]
    public void Rows_read_as_the_vision_shows_them()
    {
        var sheet = Examples.Bracket();
        string Text(int i) => RowText.Describe(sheet, Registry.Default, sheet.Rows[i]);
        Assert.Equal("Box: 80 × 50 × 8 mm", Text(0));
        Assert.Equal("Fillet: edges › parallel to Z, 6 mm", Text(1));
        Assert.Equal("Union: fillet1, moved1", Text(4).Replace("row 2", "fillet1").Replace("row 4", "moved1"));
        Assert.Equal("Fillet: top edges, 1.5 mm", Text(7));
        Assert.Equal("Cut: row 8, row 10", Text(10));
    }

    [Fact]
    public void Dependencies_count_the_row_above_and_references_inside_selectors()
    {
        var sheet = Examples.Bracket();
        var d = new Dependencies(sheet);
        var rows = sheet.Rows;
        Assert.Equal([rows[0].Id], d.Uses(rows[1].Id));                 // the fillet works on the plate above, its selector too
        Assert.Equal([rows[1].Id, rows[3].Id], d.Uses(rows[4].Id).OrderBy(id => sheet.IndexOf(id)));
        Assert.Contains(rows[4].Id, d.UsedBy(rows[3].Id));
        Assert.Equal([rows[6].Id], d.UsedBy(rows[4].Id));                  // only the cut: the bore below it takes nothing
    }
}
