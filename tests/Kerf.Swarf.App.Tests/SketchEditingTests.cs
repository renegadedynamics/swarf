using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Editing a sketch in the view (C20): a dimension typed over where it's drawn, read as the inspector reads a value (the
/// same path, Typing), kept with its unit as typed, one undo step; and a value that can't be read, or that the solver
/// can't satisfy, said in its box with the sketch left as it was.
/// </summary>
public sealed class SketchEditingTests
{
    private static readonly Registry Registry = Registry.Default;

    // A sketch with the given drawing (or the new node's rectangle), after any nodes given, evaluated, in sketch mode.
    private static async Task<PumpedStore> Sketching(string? drawing = null, params Node[] before)
    {
        var store = new PumpedStore();
        var node = SketchNodes.Create(drawing ?? Core.Sketching.Drawing.Rectangle);
        store.Dispatch(_ => Commands.Opened(Graph.Of([.. before, node]), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        await store.Settle();
        return store;
    }

    private static Node Sketch(AppState s) => s.Graph.Find(s.Sketching!.Node)!.Node;

    // The id the solve knows a dimension by, from its line in the drawing (length bottom).
    private static string Id(AppState s, string line) =>
        SketchView.Of(s, s.Sketching!.Node)!.Constraints.Single(c => c.Line.StartsWith(line, StringComparison.Ordinal)).Id;

    private static Argument ValueOf(AppState s, string line) =>
        SketchNodes.NodesOf(Sketch(s)).Single(n => n.Id == SketchText.Ids(s.Graph, Sketch(s))[Id(s, line)]).Arguments["value"];

    private static async Task Type(PumpedStore store, string line, string text)
    {
        store.Dispatch(s => SketchCommands.EditDimension(s, Registry, Id(s, line)));
        store.Dispatch(s => SketchCommands.EditType(s, text));
        store.Dispatch(s => SketchCommands.EditApply(s, Registry));
        await store.Settle();
    }

    [Fact]
    public async Task A_dimension_opens_with_its_value_selected_and_what_is_typed_replaces_it_in_one_undo_step()
    {
        var store = await Sketching();
        store.Dispatch(s => SketchCommands.EditDimension(s, Registry, Id(s, "length bottom")));
        var edit = Assert.IsType<SketchEdit>(store.State.Sketching!.Editing);
        Assert.Equal(("40", true), (edit.Text, edit.Whole));
        Assert.Equal("mm", SketchCommands.EditUnit(store.State, edit.Text));
        Assert.Equal([edit.Dimension], store.State.Sketching.Selected); // and the dimension selected, in the graph too

        store.Dispatch(s => SketchCommands.EditType(s, "5"));
        store.Dispatch(s => SketchCommands.EditType(s, "5"));
        Assert.Equal("55", store.State.Sketching!.Editing!.Text);
        var history = store.State.History.Undo.Count;
        store.Dispatch(s => SketchCommands.EditApply(s, Registry));
        await store.Settle();

        Assert.Null(store.State.Sketching!.Editing);
        Assert.Equal(55, Assert.IsType<NumberValue>(Assert.IsType<Literal>(ValueOf(store.State, "length bottom")).Value).Number);
        Assert.Equal(history + 1, store.State.History.Undo.Count);
        store.Dispatch(Commands.Undo);
        await store.Settle();
        Assert.Equal(40, Assert.IsType<NumberValue>(Assert.IsType<Literal>(ValueOf(store.State, "length bottom")).Value).Number);
    }

    [Fact]
    public async Task What_is_typed_is_read_as_the_inspector_reads_it_and_kept_with_its_unit()
    {
        var length = Node.Create("value.number", 1, ("value", Literal.Number(50, NumberUnit.Millimetre))).WithName("length");
        var store = await Sketching(null, length);

        // With its unit, kept in it, as the inspector keeps it.
        await Type(store, "length bottom", "2 in");
        var typed = Assert.IsType<Literal>(ValueOf(store.State, "length bottom"));
        Assert.Equal((2, NumberUnit.Inch), typed.Written);
        var dimension = store.State.Graph[SketchText.Ids(store.State.Graph, Sketch(store.State))[Id(store.State, "length bottom")]];
        var inspector = Typing.Read(store.State.Graph, dimension, Registry.Find("dimension.length")!.Parameter("value")!, "2 in");
        Assert.True(Literals.Same(inspector.Argument, typed));

        // A number's name, as a reference to it; an expression of it.
        await Type(store, "length bottom", "length");
        Assert.Equal(length.Id, Assert.IsType<NodeReference>(ValueOf(store.State, "length bottom")).Node);
        await Type(store, "length bottom", "length / 2");
        Assert.True(Expressions.Is(ValueOf(store.State, "length bottom")));
        Assert.Equal(25, SketchView.Of(store.State, store.State.Sketching!.Node)!.Solution.Measure(Id(store.State, "length bottom")).Distance!.Value, 9);
    }

    [Fact]
    public async Task A_bare_number_is_in_the_documents_unit()
    {
        var store = await Sketching();
        store.Dispatch(s => Commands.SetLengthUnit(s, NumberUnit.Inch));
        await store.Settle();
        await Type(store, "length bottom", "2");
        Assert.Equal((2, NumberUnit.Inch), Assert.IsType<Literal>(ValueOf(store.State, "length bottom")).Written);
    }

    [Fact]
    public async Task What_cannot_be_read_is_said_in_its_box_and_nothing_changes()
    {
        var store = await Sketching();
        var graph = store.State.Graph;
        await Type(store, "length bottom", "forty");
        var edit = Assert.IsType<SketchEdit>(store.State.Sketching!.Editing);
        Assert.StartsWith("\"forty\" can't be read:", edit.Problem);
        Assert.Same(graph, store.State.Graph);

        // Typing again takes the problem away; Esc leaves the box as it was, the sketch unchanged.
        store.Dispatch(s => SketchCommands.EditBack(s));
        Assert.Null(store.State.Sketching!.Editing!.Problem);
        store.Dispatch(SketchCommands.Escape);
        Assert.Null(store.State.Sketching!.Editing);
        Assert.Same(graph, store.State.Graph);
    }

    [Fact]
    public async Task A_value_the_solver_cannot_satisfy_is_said_in_its_box_and_the_sketch_is_left_as_it_was()
    {
        // The top is held as long as the bottom by the rectangle's corners, so its own 40 mm length can only agree with 40.
        var store = await Sketching(Core.Sketching.Drawing.Rectangle + "\nlength top = 40 mm");
        var graph = store.State.Graph;
        await Type(store, "length bottom", "50");
        var edit = Assert.IsType<SketchEdit>(store.State.Sketching!.Editing);
        Assert.StartsWith("The sketch can't be solved with 50:", edit.Problem);
        Assert.EndsWith("It's left as it was.", edit.Problem);
        Assert.Same(graph, store.State.Graph);
    }

    [Fact]
    public async Task A_driven_dimension_opens_with_what_it_measures_and_typing_drives_it()
    {
        var store = await Sketching(Core.Sketching.Drawing.Rectangle.Replace("length left = 20 mm", "length left", StringComparison.Ordinal));
        store.Dispatch(s => SketchCommands.EditDimension(s, Registry, Id(s, "length left")));
        Assert.Equal("20", store.State.Sketching!.Editing!.Text);
        store.Dispatch(s => SketchCommands.EditType(s, "25"));
        store.Dispatch(s => SketchCommands.EditApply(s, Registry));
        await store.Settle();
        Assert.Equal(25, Assert.IsType<NumberValue>(Assert.IsType<Literal>(ValueOf(store.State, "length left")).Value).Number);
    }

    [Fact]
    public async Task One_dimension_selected_offers_its_value_to_change()
    {
        var store = await Sketching();
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, [Id(s, "length bottom")]));
        Assert.Equal(["edit", "delete"], SketchCommands.Offers(store.State).Select(o => o.Id));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "edit"));
        Assert.Equal("40", store.State.Sketching!.Editing!.Text);
    }

    // ----- "N free" is a button

    [Fact]
    public async Task The_count_of_what_is_free_selects_it_and_shows_which_ways_it_can_move()
    {
        // The rectangle's width freed: the right side can move across, and the top and bottom stretch with it.
        var store = await Sketching(Drawings.Without(Core.Sketching.Drawing.Rectangle, "length bottom"));
        var view = SketchView.Of(store.State, store.State.Sketching!.Node)!;
        Assert.Equal(new SketchFreedom("1 free", SketchCommands.Freedom(view).Tip, false, 1), SketchCommands.Freedom(view));
        Assert.StartsWith("Not fully constrained: 1 degree of freedom left.", SketchCommands.Freedom(view).Tip);

        store.Dispatch(SketchCommands.ShowFree);
        var m = store.State.Sketching!;
        Assert.True(m.ShowingFree);
        // What Kerf says is free, and nothing else: the right side, and the top and bottom that stretch with it.
        var free = view.Solution.FreeEntities.Select(f => f.Id).ToList();
        Assert.Equal(free, m.Selected);
        Assert.Contains("right", free);
        Assert.DoesNotContain("left", free);
        Assert.False(m.Said!.Problem);
        Assert.StartsWith("1 degree of freedom left:", m.Said.Text.ToString());
        // Each free coordinate a way to move, at its point: here only across (x), never up and down.
        var ways = SketchCommands.FreeWays(view);
        Assert.NotEmpty(ways);
        Assert.All(ways, w => Assert.Equal(new Kerf.Geometry.Point2D(1, 0), w.Direction));
        Assert.Contains(ways, w => w.Coordinate == "right.start.x" && Math.Abs(w.At.X - 40) < 1e-6);

        // Another selection lets go of it.
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["left"]));
        Assert.False(store.State.Sketching!.ShowingFree);
    }

    [Fact]
    public async Task With_nothing_free_the_count_says_the_sketch_is_fully_constrained()
    {
        var store = await Sketching();
        var view = SketchView.Of(store.State, store.State.Sketching!.Node)!;
        Assert.Equal("Fully constrained", SketchCommands.Freedom(view).Label);
        store.Dispatch(SketchCommands.ShowFree);
        Assert.Equal("Nothing is free: the sketch is fully constrained.", store.State.Sketching!.Said!.Text);
        Assert.Empty(store.State.Sketching.Selected);
    }

    [Fact]
    public async Task A_sketch_that_isnt_solved_says_so_and_the_count_selects_what_is_in_conflict()
    {
        var store = await Sketching(Core.Sketching.Drawing.Rectangle + "\nlength top = 30 mm");
        var view = SketchView.Of(store.State, store.State.Sketching!.Node)!;
        var freedom = SketchCommands.Freedom(view);
        Assert.Equal(("Not solved", true), (freedom.Label, freedom.Problem));
        store.Dispatch(SketchCommands.ShowFree);
        Assert.True(store.State.Sketching!.Said!.Problem);
        Assert.NotEmpty(store.State.Sketching.Selected);
    }

    /// <summary>A driven dimension opened and closed with Enter, nothing typed, is left driven: Enter with the text as it
    /// opened changes nothing, for any dimension. (It used to write the value it showed, making the dimension drive the
    /// size the sketch already held, which Kerf warns of as redundant.)</summary>
    [Fact]
    public async Task Enter_on_a_driven_dimension_with_nothing_typed_changes_nothing()
    {
        var store = await Sketching();
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["top"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "length"));
        await store.Settle();
        var before = SketchNodes.Text(Sketch(store.State)).Text;
        Assert.EndsWith("\nlength top", before);
        var history = store.State.History.Undo.Count;

        store.Dispatch(s => SketchCommands.EditDimension(s, Registry, Id(s, "length top")));
        store.Dispatch(s => SketchCommands.EditApply(s, Registry));
        await store.Settle();
        Assert.Null(store.State.Sketching!.Editing);
        Assert.Equal(before, SketchNodes.Text(Sketch(store.State)).Text);
        Assert.Equal(history, store.State.History.Undo.Count);
        Assert.DoesNotContain(store.State.ResultOf(store.State.Graph.Nodes[0].Id)!.Warnings, w => w.Code == "sketching.redundant");
    }

    /// <summary>A value typed into a driven dimension that would only hold a size already held (40 mm, where the sketch
    /// holds the top at 40) is refused in the box, saying why, and the dimension stays driven.</summary>
    [Fact]
    public async Task A_value_that_would_make_a_dimension_redundant_is_refused_in_its_box()
    {
        var store = await Sketching();
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["top"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "length"));
        await store.Settle();
        var before = SketchNodes.Text(Sketch(store.State)).Text;

        store.Dispatch(s => SketchCommands.EditDimension(s, Registry, Id(s, "length top")));
        store.Dispatch(s => SketchCommands.EditType(s, "40 mm"));
        store.Dispatch(s => SketchCommands.EditApply(s, Registry));
        var edit = Assert.IsType<SketchEdit>(store.State.Sketching!.Editing);
        Assert.StartsWith("40 mm would hold a size the sketch already holds", edit.Problem);
        Assert.Contains("It stays driven", edit.Problem, StringComparison.Ordinal);
        Assert.Equal(before, SketchNodes.Text(Sketch(store.State)).Text);
    }

    /// <summary>A value typed into a driven dimension that the sketch can take makes it drive, and the bar says so.</summary>
    [Fact]
    public async Task A_value_typed_into_a_driven_dimension_makes_it_drive_and_says_so()
    {
        var store = await Sketching("line a (0, 0) (30, 0)\nfix a.start at (0, 0)\nhorizontal a\nlength a");
        await Type(store, "length a", "25");
        Assert.Null(store.State.Sketching!.Editing);
        Assert.Contains("length a = 25 mm", SketchNodes.Text(Sketch(store.State)).Text);
        var said = Assert.IsType<SketchSaid>(store.State.Sketching.Said);
        Assert.False(said.Problem);
        Assert.Contains("now drives the sketch", said.Text.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A driven dimension's box opens on what it measures as the app shows a computed value elsewhere (the measure tool):
    /// millimetres to four places, so the solver's noise never shows as a size; and Enter with it as it opened changes
    /// nothing, so no rounded value can be written by accident.
    /// </summary>
    [Fact]
    public async Task A_driven_dimension_opens_as_the_app_shows_a_computed_value_and_enter_writes_nothing()
    {
        var store = await Sketching("line a (0, 0) (0.1, 0.2)\nfix a\nlength a"); // √0.05 = 0.2236067977…
        var before = SketchNodes.Text(Sketch(store.State)).Text;
        var history = store.State.History.Undo.Count;
        store.Dispatch(s => SketchCommands.EditDimension(s, Registry, Id(s, "length a")));
        Assert.Equal("0.2236", store.State.Sketching!.Editing!.Text);
        store.Dispatch(s => SketchCommands.EditApply(s, Registry));
        await store.Settle();
        Assert.Null(store.State.Sketching!.Editing);
        Assert.Equal(before, SketchNodes.Text(Sketch(store.State)).Text);
        Assert.Equal(history, store.State.History.Undo.Count);
    }

    /// <summary>In inches, to six places, so a binary fraction down to 1/64 in reads back exactly: 0.79375 mm is 0.03125 in,
    /// never a rounded copy such as 0.031.</summary>
    [Fact]
    public async Task A_driven_dimension_in_inches_opens_to_six_places()
    {
        var store = new PumpedStore();
        var node = SketchNodes.Create("line a (0, 0) (0.79375, 0)\nfix a\nlength a");
        store.Dispatch(_ => Commands.Opened(Graph.Of(node) with { Settings = new Settings(NumberUnit.Inch) }, "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        await store.Settle();
        store.Dispatch(s => SketchCommands.EditDimension(s, Registry, Id(s, "length a")));
        Assert.Equal("0.03125", store.State.Sketching!.Editing!.Text);
    }

    /// <summary>A sketch with nothing drawn, or only a point held where it is, says so: "Fully constrained" would read as
    /// done to a newcomer who hasn't begun.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("point o (0, 0)\nfix o")]
    public async Task A_sketch_with_nothing_drawn_says_so_not_fully_constrained(string drawing)
    {
        var store = await Sketching(drawing);
        var freedom = SketchCommands.Freedom(SketchView.Of(store.State, store.State.Sketching!.Node)!);
        Assert.Equal(("Nothing drawn yet", false), (freedom.Label, freedom.Problem));
        store.Dispatch(SketchCommands.ShowFree);
        Assert.StartsWith("Nothing drawn yet: draw with Line", store.State.Sketching!.Said!.Text.ToString());
    }

    /// <summary>Esc doesn't spend a press on a passing notice: it goes with the next step back. A refusal (why something
    /// wasn't done) is dismissed first, so it's been seen.</summary>
    [Fact]
    public async Task Esc_takes_a_notice_with_the_next_step_and_dismisses_a_refusal_first()
    {
        var store = await Sketching();
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["top"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "length")); // "Length added driven": a notice
        await store.Settle();
        Assert.False(store.State.Sketching!.Said!.Problem);
        store.Dispatch(SketchCommands.Escape);
        Assert.Null(store.State.Sketching!.Said);
        Assert.Empty(store.State.Sketching.Selected); // the selection let go of, in the same press

        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["bottom"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "vertical")); // refused: a problem
        Assert.True(store.State.Sketching!.Said!.Problem);
        store.Dispatch(SketchCommands.Escape);
        Assert.Null(store.State.Sketching!.Said);
        Assert.Equal(["bottom"], store.State.Sketching.Selected); // only the refusal dismissed
    }

    /// <summary>While what's free is shown, it's drawn in the free style (the legend's Free), told as selected by its grips
    /// alone, not in the selection's colour.</summary>
    [Fact]
    public async Task What_is_free_is_drawn_as_free_with_grips_once_shown()
    {
        var store = await Sketching(Drawings.Without(Core.Sketching.Drawing.Rectangle, "length bottom"));
        store.Dispatch(SketchCommands.ShowFree);
        var view = SketchView.Of(store.State, store.State.Sketching!.Node)!;
        Assert.Contains("right", store.State.Sketching!.Selected);
        Assert.Contains(view.Lines, l => l.Kind == SketchMark.Free);
        // Only the grips (small squares at the free entities' points) are in the selection's style.
        var selected = view.Lines.Where(l => l.Kind == SketchMark.Selected).ToList();
        Assert.NotEmpty(selected);
        Assert.All(selected, l => Assert.True(System.Numerics.Vector3.Distance(l.From, l.To) < 10, "a selected line longer than a grip's side"));
    }
}
