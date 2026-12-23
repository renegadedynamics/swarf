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

    // Kerf's constraints, one by one from its equations.md, with every selection each takes that a drawing can have
    // (a circle and an arc told apart, as Kerf tells them apart): written out here, not read from the table it checks, so
    // a pairing the toolbar leaves out fails. An ellipse's major axis is a line wherever a direction is taken; a spline is
    // tangent only at its ends, by its end point.
    private static readonly (SketchConstraintKind Kind, string Relation, string[] Selection)[] Equations =
    [
        (SketchConstraintKind.Coincident, "coincident", ["point", "point"]),
        (SketchConstraintKind.On, "on", ["point", "line"]), (SketchConstraintKind.On, "on", ["point", "circle"]),
        (SketchConstraintKind.On, "on", ["point", "arc"]),
        (SketchConstraintKind.On, "on-within", ["point", "line"]), (SketchConstraintKind.On, "on-within", ["point", "arc"]),
        (SketchConstraintKind.Horizontal, "horizontal", ["line"]), (SketchConstraintKind.Horizontal, "horizontal", ["point", "point"]),
        (SketchConstraintKind.Vertical, "vertical", ["line"]), (SketchConstraintKind.Vertical, "vertical", ["point", "point"]),
        (SketchConstraintKind.Parallel, "parallel", ["line", "line"]),
        (SketchConstraintKind.Perpendicular, "perpendicular", ["line", "line"]),
        (SketchConstraintKind.Collinear, "collinear", ["line", "line"]),
        (SketchConstraintKind.Tangent, "tangent", ["line", "circle"]), (SketchConstraintKind.Tangent, "tangent", ["line", "arc"]),
        (SketchConstraintKind.Tangent, "tangent", ["circle", "circle"]), (SketchConstraintKind.Tangent, "tangent", ["circle", "arc"]),
        (SketchConstraintKind.Tangent, "tangent", ["arc", "arc"]),
        (SketchConstraintKind.Equal, "equal", ["line", "line"]), (SketchConstraintKind.Equal, "equal", ["circle", "circle"]),
        (SketchConstraintKind.Equal, "equal", ["circle", "arc"]), (SketchConstraintKind.Equal, "equal", ["arc", "arc"]),
        (SketchConstraintKind.Concentric, "concentric", ["circle", "circle"]), (SketchConstraintKind.Concentric, "concentric", ["circle", "arc"]),
        (SketchConstraintKind.Concentric, "concentric", ["arc", "arc"]),
        (SketchConstraintKind.Midpoint, "midpoint", ["point", "line"]), (SketchConstraintKind.Midpoint, "midpoint", ["point", "arc"]),
        (SketchConstraintKind.Symmetric, "symmetric", ["point", "point", "line"]),
        (SketchConstraintKind.Symmetric, "symmetric", ["point", "point", "point"]),
        (SketchConstraintKind.Fix, "fix", ["point"]), (SketchConstraintKind.Fix, "fix", ["line"]),
        (SketchConstraintKind.Fix, "fix", ["circle"]), (SketchConstraintKind.Fix, "fix", ["arc"]),
        (SketchConstraintKind.Distance, "distance", ["point", "point"]), (SketchConstraintKind.Distance, "distance", ["point", "line"]),
        (SketchConstraintKind.Distance, "distance", ["line", "line"]),
        (SketchConstraintKind.HorizontalDistance, "hdistance", ["point", "point"]),
        (SketchConstraintKind.VerticalDistance, "vdistance", ["point", "point"]),
        (SketchConstraintKind.Length, "length", ["line"]),
        (SketchConstraintKind.Radius, "radius", ["circle"]), (SketchConstraintKind.Radius, "radius", ["arc"]),
        (SketchConstraintKind.Diameter, "diameter", ["circle"]), (SketchConstraintKind.Diameter, "diameter", ["arc"]),
        (SketchConstraintKind.Angle, "angle", ["line", "line"]),
        (SketchConstraintKind.SweepAngle, "arc-angle", ["arc"]),
        (SketchConstraintKind.Horizontal, "horizontal", ["ellipse"]), (SketchConstraintKind.Vertical, "vertical", ["ellipse"]),
        (SketchConstraintKind.Parallel, "parallel", ["line", "ellipse"]), (SketchConstraintKind.Parallel, "parallel", ["ellipse", "ellipse"]),
        (SketchConstraintKind.Perpendicular, "perpendicular", ["line", "ellipse"]), (SketchConstraintKind.Perpendicular, "perpendicular", ["ellipse", "ellipse"]),
        (SketchConstraintKind.Collinear, "collinear", ["line", "ellipse"]), (SketchConstraintKind.Collinear, "collinear", ["ellipse", "ellipse"]),
        (SketchConstraintKind.Tangent, "tangent", ["line", "ellipse"]), (SketchConstraintKind.Tangent, "tangent", ["point", "point"]),
        (SketchConstraintKind.Concentric, "concentric", ["ellipse", "circle"]), (SketchConstraintKind.Concentric, "concentric", ["ellipse", "arc"]),
        (SketchConstraintKind.Concentric, "concentric", ["ellipse", "ellipse"]),
        (SketchConstraintKind.On, "on", ["point", "ellipse"]), (SketchConstraintKind.On, "on", ["point", "spline"]),
        (SketchConstraintKind.Symmetric, "symmetric", ["point", "point", "ellipse"]),
        (SketchConstraintKind.Fix, "fix", ["ellipse"]), (SketchConstraintKind.Fix, "fix", ["spline"]),
        (SketchConstraintKind.MajorRadius, "major-radius", ["ellipse"]), (SketchConstraintKind.MinorRadius, "minor-radius", ["ellipse"]),
        (SketchConstraintKind.Angle, "angle", ["line", "ellipse"]), (SketchConstraintKind.Angle, "angle", ["ellipse", "ellipse"]),
    ];

    // Offered, as Kerf takes them, but only where a point is held on both (its equations.md: no equation says where an
    // ellipse touches a circle otherwise), so they can't be added from TwoOfEach alone: offered is what's checked.
    private static readonly (string Relation, string[] Selection)[] OfferedOnly =
    [
        ("tangent", ["ellipse", "circle"]), ("tangent", ["ellipse", "arc"]), ("tangent", ["ellipse", "ellipse"]),
    ];

    // Two of each kind, nothing holding them, for the selections above. Lines a and b are parallel, so the gap between them
    // is a distance (it's offered only between parallel lines); a and h aren't, for what turns one line to another
    // (Perpendicular from lines exactly parallel is a solve Kerf can't start, as it can't tell which way to turn).
    private const string TwoOfEach = """
        line a (0, 0) (30, 3)
        line b (0, 10) (30, 13)
        line h (0, 20) (30, 26)
        circle c (60, 10) 5
        circle e (80, 10) 3
        arc d (110, 10) (115, 10) (105, 10)
        arc g (140, 10) (144, 10) (136, 10)
        point p (10, 2)
        point q (30, 45)
        point r (50, 50)
        point s (111, 16)
        ellipse el (170, 10) (180, 12) 4
        ellipse em (200, 10) (208, 16) 3
        spline sp (230, 0) (240, 10) (250, -10) (260, 3)
        point u (245, 1)
        point w (169, 14)
        """;

    public static TheoryData<string, string> Pairings()
    {
        var data = new TheoryData<string, string>();
        foreach (var (_, relation, selection) in Equations)
        {
            data.Add(relation, string.Join(' ', selection));
        }

        return data;
    }

    /// <summary>Every constraint Kerf's solver has, on every selection it takes, is offered on the toolbar beside that
    /// selection (whichever order it was picked in) and in the palette, and adds itself: none is reachable only by typing
    /// the drawing.</summary>
    [Theory]
    [MemberData(nameof(Pairings))]
    public async Task Every_constraint_Kerf_has_is_offered_for_every_selection_it_takes(string relation, string selection)
    {
        var store = await Sketching(TwoOfEach);
        var used = new Dictionary<string, int>();
        string Pick(string kind)
        {
            var n = used[kind] = used.GetValueOrDefault(kind) + 1;
            return (kind, n) switch
            {
                // Near what it goes on, so the solve moves little: on a line, p; on an arc, s, over its middle.
                ("point", 1) when relation == "on" && selection.EndsWith("spline", StringComparison.Ordinal) => "u",
                ("point", 1) when relation == "on" && selection.EndsWith("ellipse", StringComparison.Ordinal) => "w",
                ("point", 1) => selection.Contains("arc", StringComparison.Ordinal) && !selection.Contains("line", StringComparison.Ordinal) ? "s" : "p",
                ("point", 2) => "q", ("point", _) => "r",
                ("line", 1) => "a", ("line", _) => relation == "distance" ? "b" : "h",
                ("circle", 1) => "c", ("circle", _) => "e",
                ("arc", 1) => "d", ("arc", _) => "g",
                ("ellipse", 1) => "el", ("ellipse", _) => "em",
                (_, _) => "sp",
            };
        }

        // A spline's end held along a line's: by their end points.
        var picks = relation == "tangent" && selection == "point point" ? ["sp.start", "a.end"] : selection.Split(' ').Select(Pick).ToList();
        var r = Assert.Single(SketchCommands.Relations, x => x.Id == relation);
        foreach (var picked in picks.Count == 2 ? [picks, [picks[1], picks[0]]] : new[] { picks })
        {
            store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, picked));
            Assert.Contains((r.Id, r.Label), SketchCommands.Offers(store.State));
            Assert.Null(SketchCommands.WhyNot(store.State, relation)); // the palette's route agrees
        }

        var before = Text(store.State);
        store.Dispatch(s => SketchCommands.Apply(s, Registry, relation));
        await store.Settle();
        var said = store.State.Sketching!.Said;
        Assert.True(said is null or { Problem: false }, $"{r.Name} on {selection} wasn't added: {said?.Text}");
        Assert.NotEqual(before, Text(store.State));
        // What's written is what was chosen ("on p a within" for On, within its ends), so a regression that writes another
        // constraint fails; the one substitution allowed is Collinear as Parallel, and only where it's said.
        var last = Text(store.State).Split('\n')[^1];
        var word = relation == "on-within" ? "on" : relation;
        Assert.True(last.StartsWith(word + " ", StringComparison.Ordinal) ||
                    relation == "collinear" && last.StartsWith("parallel ", StringComparison.Ordinal) && said?.Text.ToString().StartsWith("Collinear added as Parallel", StringComparison.Ordinal) == true,
                    $"{r.Name} on {selection} wrote \"{last}\"");
        Assert.DoesNotContain("Not solved", SketchView.Of(store.State, store.State.Sketching.Node)!.State);
    }

    /// <summary>
    /// The kinds Kerf's solver has that the toolbar doesn't offer, as they aren't picked: a pattern's or an offset's copy is
    /// held to what it copies by its node (C20, Kerf request 36), Pattern in a line by Translated, Pattern round a circle by
    /// Rotated, Offset by Offset, each made by that node and by nothing else.
    /// </summary>
    private static readonly Dictionary<SketchConstraintKind, string> MadeByCopyTools = new()
    {
        [SketchConstraintKind.Translated] = "pattern-line row of c count 2 spacing 10 mm",
        [SketchConstraintKind.Rotated] = "pattern-circle ring of c count 3",
        [SketchConstraintKind.Offset] = "offset wall of c distance 1 mm outside",
    };

    /// <summary>The list above covers every kind of constraint Kerf's solver has but those the copy tools make, and the
    /// toolbar offers nothing that isn't a word of a drawing: so any other kind Kerf adds fails here until it's offered or
    /// named, with why. Each kind the copy tools make is made by its node, Swarf's own, never the maker's.</summary>
    [Fact]
    public void Every_kind_of_constraint_the_solver_has_is_in_the_list_of_pairings()
    {
        Assert.Empty(MadeByCopyTools.Keys.Intersect(Equations.Select(e => e.Kind)));
        Assert.Equal(Enum.GetValues<SketchConstraintKind>().Except(MadeByCopyTools.Keys).Order(), Equations.Select(e => e.Kind).Distinct().Order());
        Assert.Equal(SketchCommands.Relations.Select(r => r.Id).Order(), Equations.Select(e => e.Relation).Distinct().Order());
        Assert.All(SketchCommands.Relations, r =>
            Assert.True(SketchNodes.InSketchOnly(SketchNodes.OperationOf(r.Id == "on-within" ? "on" : r.Id)), $"{r.Id} isn't a word of a drawing"));
        foreach (var (kind, line) in MadeByCopyTools)
        {
            var solving = SketchInput.Of(SketchNodes.Create("circle c (5, 0) 2\nfix c\n" + line)).Input!.Solve(new Dictionary<string, Kerf.Swarf.Core.Values.Value>());
            Assert.True(solving.Solved!.Value.TryGetValue(out var solution), $"{line}: {solving.Solved.Value.Error?.Message}");
            var made = solution.Sketch.Constraints.Where(c => c.Kind == kind).ToList();
            Assert.NotEmpty(made);
            Assert.All(made, c => Assert.True(SketchDerived.IsOwn(c.Id), $"{kind} is made as {c.Id}, not one of Swarf's own ids"));
        }
    }

    /// <summary>An ellipse tangent to a circle, an arc or another ellipse is offered, though Kerf holds it only where a point
    /// is held on both; without one, choosing it is refused in Kerf's words, never added to fail.</summary>
    [Fact]
    public async Task An_ellipse_tangent_to_a_curve_is_offered_and_refused_saying_why_without_a_point_on_both()
    {
        var store = await Sketching(TwoOfEach);
        foreach (var (relation, selection) in OfferedOnly)
        {
            var picks = selection.Select(k => k switch { "ellipse" => "el", "circle" => "c", "arc" => "d", _ => k }).ToList();
            if (selection is ["ellipse", "ellipse"])
            {
                picks = ["el", "em"];
            }

            store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, picks));
            Assert.Contains(SketchCommands.Offers(store.State), o => o.Id == relation);
        }

        var before = Text(store.State);
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["el", "c"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "tangent"));
        await store.Settle();
        Assert.True(store.State.Sketching!.Said is { Problem: true }, store.State.Sketching.Said?.Text.ToString());
        Assert.Equal(before, Text(store.State));
    }

    /// <summary>On, within its ends, is written as the drawing says it, and the solver keeps the point between them.</summary>
    [Fact]
    public async Task On_within_its_ends_is_written_with_within()
    {
        var store = await Sketching(TwoOfEach);
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["p", "a"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "on-within"));
        await store.Settle();
        Assert.EndsWith("\non p a within", Text(store.State));
    }

    /// <summary>"Change the dimension's value" from the palette with no dimension selected says why, as every other
    /// constraint chosen there does, rather than doing nothing.</summary>
    [Fact]
    public async Task Change_value_with_no_dimension_selected_says_why()
    {
        var store = await Sketching(Loose);
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "edit"));
        var said = Assert.IsType<SketchSaid>(store.State.Sketching!.Said);
        Assert.True(said.Problem);
        Assert.Equal("Change value needs one dimension selected, and nothing is selected. Click a dimension's value to select it.", said.Text);
        Assert.Null(store.State.Sketching.Editing);

        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["a"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "edit"));
        Assert.StartsWith("Change value needs one dimension selected, and a line is selected.", store.State.Sketching!.Said!.Text.ToString());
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
        Assert.Equal("Parallel needs two lines or ellipses (their major axes) selected, and a line is selected. Click them with Select; Shift adds to the selection.", said.Text);
        Assert.Equal(before, Text(store.State));

        // With nothing selected too; and the next thing done takes it away.
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, []));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "radius"));
        Assert.Contains("nothing is selected", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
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
        Assert.StartsWith("Vertical wasn't added: the sketch couldn't be solved with it.", said.Text.ToString());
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
        Assert.StartsWith("Parallel wasn't added: it already holds", said.Text.ToString());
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
        Assert.False(said.Problem, said.Text.ToString());
        Assert.Equal("Collinear added as Parallel: the lines are joined, so Parallel puts them in line, and Collinear would repeat the join.", said.Text);
        Assert.EndsWith("\nparallel a b", Text(store.State));
        var b = Assert.IsType<SketchLine>(SketchView.Of(store.State, store.State.Graph.Nodes[0].Id)!.Solution.Entity("b"));
        Assert.Equal(0, b.End.Y, 6);
        Assert.DoesNotContain(store.State.ResultOf(store.State.Graph.Nodes[0].Id)!.Warnings, w => w.Code == "sketching.redundant");
    }

    /// <summary>Collinear where one line's end is only On the other, not joined to it: the substitution applies as well, and
    /// says what is so, the On, not a join that isn't there.</summary>
    [Fact]
    public async Task Collinear_where_an_end_is_on_the_other_line_says_so_not_that_they_are_joined()
    {
        var store = await Sketching("line a (0, 0) (10, 0)\nline b (5, 0) (20, 5)\non b.start a\nfix a");
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["a", "b"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "collinear"));
        await store.Settle();
        Assert.Equal("Collinear added as Parallel: b.start is already on a, so Parallel puts the lines in line, and Collinear would repeat that On.",
                     store.State.Sketching!.Said!.Text);
        Assert.EndsWith("\nparallel a b", Text(store.State));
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
        Assert.False(said.Problem, said.Text.ToString());
        Assert.StartsWith("Fix added; On: p on l was taken away", said.Text.ToString());
        Assert.Equal([new SketchTaken(store.State.Graph.Nodes[0].Id, "On: p on l", "on p l", "Fix")], said.Taken);
        Assert.Equal(undos + 1, store.State.History.Undo.Count);
        var text = Text(store.State);
        Assert.Contains("\nfix p", text);
        Assert.DoesNotContain("on p l", text);
        var view = SketchView.Of(store.State, store.State.Graph.Nodes[0].Id)!;
        Assert.Equal(0, view.Solution.DegreesOfFreedom);
        Assert.DoesNotContain(store.State.ResultOf(store.State.Graph.Nodes[0].Id)!.Warnings, w => w.Code == "sketching.redundant");
    }

    /// <summary>
    /// A constraint taken away is named by what it held, never by Kerf's id: ids are a kind and a count, so once on1 is
    /// gone the On that was on2 is on1, and "On (on1) was taken away" named a constraint that was still there. Put back,
    /// it's as it was, one undo step, and the sketch warns of what's now held twice, said.
    /// </summary>
    [Fact]
    public async Task A_constraint_taken_away_is_named_by_what_it_held_and_can_be_put_back()
    {
        var store = await Sketching("line l (0, 0) (20, 0)\nfix l\npoint p (5, 0)\non p l\nline k (0, 5) (20, 5)\nfix k\npoint q (10, 5)\non q k");
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["p"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "fix"));
        await store.Settle();
        var said = store.State.Sketching!.Said!;
        Assert.DoesNotContain("on1", said.Text.ToString(), StringComparison.Ordinal);
        Assert.Contains("On: p on l was taken away", said.Text.ToString(), StringComparison.Ordinal);
        var taken = Assert.Single(said.Taken);
        Assert.Equal("On: p on l was taken away when you added Fix, as Fix holds what it held. Put it back to keep both: " +
                     "the sketch then warns that part of what they hold is held twice. Or undo, to have neither.", SketchCommands.TakenText(taken));
        var text = Text(store.State);
        Assert.Contains("on q k", text); // the other On, now Kerf's on1, is still there
        Assert.DoesNotContain("on p l", text);

        var undos = store.State.History.Undo.Count;
        var (back, words, problem, warns) = SketchCommands.PutBack(store.State, taken);
        Assert.False(problem, words);
        Assert.True(warns);
        Assert.StartsWith("On: p on l was put back. With Fix, part of what it holds is held twice", words);
        store.Dispatch(_ => back);
        await store.Settle();
        Assert.Contains("\non p l", Text(store.State));
        Assert.Equal(undos + 1, store.State.History.Undo.Count);
        Assert.Contains(store.State.ResultOf(store.State.Graph.Nodes[0].Id)!.Warnings, w => w.Code == "sketching.redundant");

        // Again, once it's back (or undone): nothing to put back.
        var (again, twice, _, _) = SketchCommands.PutBack(store.State, taken);
        Assert.Same(store.State, again);
        Assert.Equal("On: p on l is in the sketch already, so nothing was put back.", twice);
    }

    // A point on two fixed circles that touch: Kerf counts its freedoms to second order (none), but says it can't be sure
    // of them, as a change smaller than its tolerance could give two such points or none (sketching.ambiguous).
    private const string Touching = "circle a (0, 0) 10\nfix a\ncircle b (20, 0) 10\nfix b\npoint p (10, 0)\non p a\non p b";

    /// <summary>
    /// Where Kerf can't count the freedoms for certain, nothing clever: Fix on the point where two circles touch isn't
    /// refused as already holding (which the count would say), nor stands in for anything or takes anything away. It's
    /// added as chosen, Kerf's warnings standing, and the bar says so; the count in the bar says it's not certain.
    /// </summary>
    [Fact]
    public async Task Where_Kerf_cant_count_the_freedoms_for_certain_a_constraint_is_added_as_chosen()
    {
        var store = await Sketching(Touching);
        var node = store.State.Graph.Nodes[0].Id;
        Assert.Contains(SketchView.Of(store.State, node)!.Solution.Diagnostics, i => i.Code.Value == "sketching.ambiguous");
        Assert.EndsWith(", not certain", SketchCommands.Freedom(SketchView.Of(store.State, node)!).Label);

        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["p"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "fix"));
        await store.Settle();
        var said = Assert.IsType<SketchSaid>(store.State.Sketching!.Said);
        Assert.False(said.Problem, said.Text.ToString());
        Assert.StartsWith("Fix added; Kerf can't count the sketch's freedoms here for certain, so it's added as you chose it and Kerf's warnings stand.", said.Text.ToString());
        Assert.Empty(said.Taken);
        var text = Text(store.State);
        Assert.EndsWith("\nfix p", text);
        Assert.Contains("on p a", text);
        Assert.Contains("on p b", text);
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
        Assert.StartsWith("Collinear wasn't added: it already holds", said.Text.ToString());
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
        Assert.StartsWith("Length added driven", said.Text.ToString());
        Assert.DoesNotContain(store.State.ResultOf(store.State.Graph.Nodes[0].Id)!.Warnings, w => w.Code == "sketching.redundant");
    }

    /// <summary>
    /// Distance between two lines is the gap between parallel lines. Kerf measures the first line's start from the second's
    /// line, so between lines that cross it's a number that depends on which was picked first and means nothing (this pair
    /// wrote "distance a b = 8.944 mm", saying nothing): it isn't offered, and chosen from the palette it says the lines
    /// must be parallel and how to make them so, adding nothing.
    /// </summary>
    [Fact]
    public async Task Distance_between_lines_that_are_not_parallel_is_not_offered_and_says_they_must_be()
    {
        var store = await Sketching(Loose); // a and b cross
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["a", "b"]));
        Assert.DoesNotContain(SketchCommands.Offers(store.State), o => o.Id == "distance");
        Assert.Contains(SketchCommands.Offers(store.State), o => o.Id == "parallel");
        var before = Text(store.State);
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "distance"));
        var said = Assert.IsType<SketchSaid>(store.State.Sketching!.Said);
        Assert.True(said.Problem);
        Assert.StartsWith("Distance between two lines is the gap between parallel lines, and a and b aren't parallel. Make them parallel first", said.Text.ToString());
        Assert.Equal(before, Text(store.State));
    }

    /// <summary>Two lines parallel as drawn, but held so by nothing: the gap is held with Parallel added in the same step,
    /// said, so dragging one can't quietly turn the gap into the distance of one line's start from the other.</summary>
    [Fact]
    public async Task Distance_between_parallel_lines_nothing_holds_parallel_adds_Parallel_with_it()
    {
        var store = await Sketching("line a (0, 0) (30, 3)\nline b (0, 10) (30, 13)");
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["a", "b"]));
        Assert.Contains(SketchCommands.Offers(store.State), o => o.Id == "distance");
        var undos = store.State.History.Undo.Count;
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "distance"));
        await store.Settle();
        Assert.EndsWith("\nparallel a b\ndistance a b = 9.95 mm", Text(store.State));
        Assert.Equal(undos + 1, store.State.History.Undo.Count);
        Assert.StartsWith("Distance added with Parallel", store.State.Sketching!.Said!.Text.ToString());

        // Held parallel already: only the distance.
        store = await Sketching("line a (0, 0) (30, 3)\nline b (0, 10) (30, 13)\nparallel a b");
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["b", "a"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "distance"));
        await store.Settle();
        Assert.EndsWith("\nparallel a b\ndistance b a = 9.95 mm", Text(store.State));
        Assert.Null(store.State.Sketching!.Said);
    }

    [Fact]
    public async Task A_size_of_nothing_is_refused_saying_what_holds_that_instead()
    {
        var store = await Sketching(Loose);
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["c.center", "d.center"])); // level: no vertical distance
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "vdistance"));
        Assert.StartsWith("Vertical distance wasn't added: it measures nothing now", store.State.Sketching!.Said!.Text.ToString());
    }
}
