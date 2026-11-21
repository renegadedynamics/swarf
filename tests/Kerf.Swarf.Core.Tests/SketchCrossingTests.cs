using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Curves that cross where they aren't joined (C20, proposed 21 November 2026). Kerf makes a sketch's faces from every
/// bounded area its curves enclose (MakeRegions), so curves crossing split the faces there; and Swarf takes curves whose
/// ends are joined to nothing as open (a path), so a # of four lines makes no face. Each is said, with what it means and
/// what to do; construction, touching and a plain path say nothing.
/// </summary>
public sealed class SketchCrossingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<Value> Sketched(string drawing)
    {
        var sketch = SketchNodes.Create(drawing);
        return (await new Evaluator().Evaluate(Linked(sketch), Token))[sketch.Id];
    }

    private static IReadOnlyList<double> Areas(Value v) =>
        [.. Assert.IsType<SketchValue>(v).Sketch.Faces().Select(f => Math.Round(f.Area, 3))];

    private static Notice? Said(Value v, string code) => v.Warnings.SingleOrDefault(w => w.Code == code);

    // Four lines crossing like a #, none joined: the middle is 20 × 20.
    public const string Hash = """
        line a (-10, 0) (30, 0)
        line b (-10, 20) (30, 20)
        line c (0, -10) (0, 30)
        line d (20, -10) (20, 30)
        fix a
        fix b
        fix c
        fix d
        """;

    private static async Task<Value> Regions(string drawing)
    {
        var graph = Linked(SketchNodes.Create(drawing), Node("sketch.regions", ("curves", Up)));
        return (await new Evaluator().Evaluate(graph, Token))[graph.Nodes[1].Id];
    }

    [Fact]
    public async Task Four_lines_crossing_like_a_hash_say_why_there_is_no_face_and_regions_takes_the_square_they_close()
    {
        var sketch = await Sketched(Hash);
        Assert.Empty(Areas(sketch));
        Assert.Null(Said(sketch, Crossings.Code));
        var said = Said(sketch, Crossings.NoFaceCode);
        Assert.NotNull(said);
        Assert.Equal("The sketch has no face: a face is made where curves join end to end into an outline, and these don't: a crosses c at (0 mm, 0 mm); " +
                     "a crosses d at (20 mm, 0 mm); b crosses c at (0 mm, 20 mm); b crosses d at (20 mm, 20 mm), where neither ends.", said.Message);
        Assert.Contains("trim back to the crossing (Trim, X", said.Try, StringComparison.Ordinal);
        Assert.Contains("add a Regions node after the sketch", said.Try, StringComparison.Ordinal);
        Assert.Equal(["a", "c", "d", "b"], said.Where.Select(p => p.Description));

        // The advice followed: Regions after the sketch makes a face of the square the lines close.
        var regions = await Regions(Hash);
        Assert.Equal([400.0], Areas(regions));
        Assert.Empty(regions.Warnings);
    }

    [Fact]
    public async Task A_profile_whose_notch_is_driven_through_its_base_says_its_faces_are_the_areas_between_the_crossings()
    {
        // The notch's tip at (15, -5), below the base: the two notch lines cross the base at x = 10 and x = 20.
        var sketch = await Sketched("""
            line ab (0, 0) (30, 0)
            line bc (30, 0) (30, 10)
            line cd (30, 10) (15, -5)
            line de (15, -5) (0, 10)
            line ea (0, 10) (0, 0)
            coincident ab.end bc.start
            coincident bc.end cd.start
            coincident cd.end de.start
            coincident de.end ea.start
            coincident ea.end ab.start
            """);
        Assert.Equal([50.0, 50.0, 25.0], Areas(sketch)); // Kerf's regions: the three pieces, largest first
        var said = Said(sketch, Crossings.Code)!;
        Assert.Equal("Curves of the sketch cross where they aren't joined: ab crosses cd at (20 mm, 0 mm); ab crosses de at (10 mm, 0 mm). " +
                     "Its faces are the areas the curves enclose between the crossings: 3 faces.", said.Message);
        Assert.Equal("If those are the areas you want, leave it as it is. If not: move the curves apart (drag them, or change a dimension); make a " +
                     "helper line Construction (select it and choose Construction); or trim away the piece you don't want (Trim, X, in sketch mode).", said.Try);
    }

    [Fact]
    public async Task Two_crossing_circles_say_their_three_faces()
    {
        var said = Said(await Sketched("circle a (0, 0) 10\ncircle b (12, 0) 10\n"), Crossings.Code)!;
        Assert.EndsWith("Its faces are the areas the curves enclose between the crossings: 3 faces.", said.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_short_lines_crossed_at_a_circles_centre_say_the_faces_are_as_drawn_and_made_construction_say_nothing()
    {
        const string Marked = "circle round (0, 0) 10\nline h (-2, 0) (2, 0)\nline v (0, -2) (0, 2)\n";
        var sketch = await Sketched(Marked);
        Assert.Equal([Math.Round(Math.PI * 100, 3)], Areas(sketch));
        var said = Said(sketch, Crossings.Code)!;
        Assert.Equal("Curves of the sketch cross where they aren't joined: h crosses v at (0 mm, 0 mm). h and v are open curves, enclosing nothing, so " +
                     "the faces are as drawn, and the open curves are kept beside them.", said.Message);
        Assert.DoesNotContain("between the crossings", said.Message, StringComparison.Ordinal);
        // Construction is offered for one thing selected at a time, so two are made so each in turn.
        Assert.StartsWith("If they're helper lines, make them Construction (select each and choose Construction)", said.Try, StringComparison.Ordinal);
        // Said once, by Swarf: Kerf's own warning that the same open curves enclose nothing isn't said beside it.
        Assert.Null(Said(sketch, EncloseNothing));

        // The advice followed: helpers made construction say nothing of crossing.
        var helpers = await Sketched(Marked.Replace("(2, 0)\n", "(2, 0) construction\n", StringComparison.Ordinal).Replace("(0, 2)\n", "(0, 2) construction\n", StringComparison.Ordinal));
        Assert.Null(Said(helpers, Crossings.Code));
    }

    // Kerf's code for curves that enclose nothing (MakeRegions' warning).
    private const string EncloseNothing = "modeling.curves-enclose-nothing";

    [Fact]
    public async Task A_line_poking_into_a_rectangle_is_said_once_as_a_helper_line_to_make_construction()
    {
        var sketch = await Sketched(Core.Sketching.Drawing.Rectangle + "\nline poke (-10, 10) (10, 10)\nfix poke\n");
        var said = Said(sketch, Crossings.Code)!;
        Assert.Contains("poke is an open curve", said.Message, StringComparison.Ordinal);
        Assert.StartsWith("If it's a helper line, make it Construction (select it and choose Construction)", said.Try, StringComparison.Ordinal);
        Assert.Null(Said(sketch, EncloseNothing));
    }

    [Fact]
    public async Task An_open_line_beside_a_rectangle_crossing_nothing_says_kerfs_warning_with_what_to_do()
    {
        // Nothing crosses, so Swarf's warning isn't said, and Kerf's that the line encloses nothing stands: with advice.
        var sketch = await Sketched(Core.Sketching.Drawing.Rectangle + "\nline stray (60, 0) (80, 10)\nfix stray\n");
        Assert.Null(Said(sketch, Crossings.Code));
        var said = Said(sketch, EncloseNothing)!;
        Assert.Equal("Some of the sketch's curves enclose nothing, so they make no face.", said.Message);
        Assert.Contains("make it Construction (select it and choose Construction)", said.Try, StringComparison.Ordinal);
        Assert.Contains("close the outline", said.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_slot_whose_ends_pass_each_other_says_its_curves_cross()
    {
        // A slot 10 long drawn backwards: each end's arc bulges past the other's centre, so the two arcs cross, at x = -5.
        var sketch = await Sketched("""
            line top (0, 8) (-10, 8)
            arc right (-10, 0) (-10, -8) (-10, 8)
            line bottom (-10, -8) (0, -8)
            arc left (0, 0) (0, 8) (0, -8)
            coincident top.end right.end
            coincident right.start bottom.start
            coincident bottom.end left.end
            coincident left.start top.start
            """);
        var said = Said(sketch, Crossings.Code);
        Assert.NotNull(said);
        Assert.Contains("right crosses left at (-5 mm, 6.245 mm); right crosses left at (-5 mm, -6.245 mm)", said.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Construction_that_crosses_the_outline_and_curves_that_only_touch_say_nothing()
    {
        // A rectangle with a construction diagonal through it, a circle touching its sides from inside, and a line from
        // the bottom's middle ending on the top: crossing construction is how a centreline is drawn, and touching leaves
        // the faces as drawn.
        var sketch = await Sketched(Core.Sketching.Drawing.Rectangle + """

            line diagonal (-5, -5) (45, 25) construction
            circle round (10, 10) 10
            line divide (20, 0) (20, 20)
            on divide.start bottom
            on divide.end top
            """);
        Assert.Null(Said(sketch, Crossings.Code));
        Assert.Null(Said(sketch, Crossings.NoFaceCode));
        Assert.NotEmpty(Areas(sketch));
    }

    private const string LeftOpen = """
        line ab (0, 0) (30, 0)
        line bc (30, 0) (30, 20)
        line cd (30, 20) (0, 20)
        line da (0, 20) (0, 0.2)
        coincident ab.end bc.start
        coincident bc.end cd.start
        coincident cd.end da.start
        """;

    [Fact]
    public async Task An_outline_left_just_open_says_why_it_has_no_face_and_joined_it_has_one()
    {
        var open = await Sketched(LeftOpen);
        Assert.Empty(Areas(open));
        var said = Said(open, Crossings.NoFaceCode)!;
        Assert.Equal("The sketch has no face: a face is made where curves join end to end into an outline, and these don't: ab.start and da.end are " +
                     "0.2 mm apart, not joined.", said.Message);
        Assert.StartsWith("Where ends are apart, join them: drag one onto the other", said.Try, StringComparison.Ordinal);
        // Its own start and finish: as a path, they needn't meet.
        Assert.Contains("its own start and finish needn't meet", said.Try, StringComparison.Ordinal);
        Assert.DoesNotContain("Regions", said.Try, StringComparison.Ordinal); // Regions finds nothing in a gap

        // The advice followed: the ends joined (Coincident), a face.
        var joined = await Sketched(LeftOpen + "\ncoincident da.end ab.start");
        Assert.Single(Areas(joined)); // where the solve meets them, near (0, 0.1)
        Assert.Null(Said(joined, Crossings.NoFaceCode));
    }

    [Fact]
    public async Task Two_pieces_apart_say_a_path_must_join_end_to_end_too()
    {
        // Two lines in one line, half a millimetre apart: never "doesn't matter", as a Sweep refuses two pieces.
        foreach (var drawing in new[] { "line a (0, 0) (20, 0)\nline b (20.5, 0) (40, 0)\n", "line a (0, 0) (20, 0)\nline b (20.5, 0) (20.5, 20)\n" })
        {
            var said = Said(await Sketched(drawing), Crossings.NoFaceCode)!;
            Assert.Contains("a.end and b.start are 0.5 mm apart", said.Message, StringComparison.Ordinal);
            Assert.Contains("A path to sweep along must join end to end too", said.Try, StringComparison.Ordinal);
            Assert.DoesNotContain("needn't meet", said.Try, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task An_arc_drawn_nearly_round_says_its_ends_are_apart()
    {
        // From 1° to 359°: its ends 0.35 mm apart on a 10 mm radius, a fiftieth of its own size (its circle's), not of its ends' box.
        var start = (10 * Math.Cos(Math.PI / 180), 10 * Math.Sin(Math.PI / 180));
        var drawing = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"arc nearly (0, 0) ({start.Item1}, {start.Item2}) ({start.Item1}, {-start.Item2})\n");
        var said = Said(await Sketched(drawing), Crossings.NoFaceCode)!;
        Assert.Contains("nearly.start and nearly.end are 0.349 mm apart", said.Message, StringComparison.Ordinal);
    }

    // A rectangle whose left side runs down onto the bottom, which starts 5 mm further left: a T meant to close.
    private const string Tee = """
        line ab (-5, 0) (30, 0)
        line bc (30, 0) (30, 20)
        line cd (30, 20) (0, 20)
        line da (0, 20) (0, 0)
        coincident ab.end bc.start
        coincident bc.end cd.start
        coincident cd.end da.start
        """;

    [Fact]
    public async Task An_end_lying_on_a_curve_says_so_and_regions_takes_the_area()
    {
        var sketch = await Sketched(Tee);
        Assert.Empty(Areas(sketch));
        var said = Said(sketch, Crossings.NoFaceCode)!;
        Assert.Contains("da.end lies on ab at (0 mm, 0 mm), away from its ends, and isn't joined to it", said.Message, StringComparison.Ordinal);
        Assert.Contains("trim away the piece of that curve past it", said.Try, StringComparison.Ordinal);
        Assert.Contains("Regions", said.Try, StringComparison.Ordinal);
        Assert.Equal([600.0], Areas(await Regions(Tee)));
    }

    [Fact]
    public async Task A_path_says_nothing()
    {
        // A path to sweep along, its ends far apart: a path, nothing said (docs/sketch-nodes.md, decision 2).
        var path = await Sketched("""
            line up (0, 0) (0, 30)
            line over (0, 30) (40, 30)
            coincident up.end over.start
            """);
        Assert.Null(Said(path, Crossings.NoFaceCode));
        Assert.Null(Said(path, Crossings.Code));
    }
}
