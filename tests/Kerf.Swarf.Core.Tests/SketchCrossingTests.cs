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

    [Fact]
    public async Task Four_lines_crossing_like_a_hash_say_they_make_no_face_and_regions_takes_the_square_they_close()
    {
        var sketch = await Sketched(Hash);
        Assert.Empty(Areas(sketch));
        var said = Said(sketch, Crossings.Code);
        Assert.NotNull(said);
        Assert.StartsWith("Curves of the sketch cross where they aren't joined: a crosses c at (0 mm, 0 mm); a crosses d at (20 mm, 0 mm); " +
                          "b crosses c at (0 mm, 20 mm); b crosses d at (20 mm, 20 mm).", said.Message, StringComparison.Ordinal);
        Assert.Contains("makes no face", said.Message, StringComparison.Ordinal);
        Assert.Contains("add a Regions node after the sketch", said.Try, StringComparison.Ordinal);
        Assert.Equal(["a", "c", "d", "b"], said.Where.Select(p => p.Description));

        // The advice followed: Regions after the sketch makes a face of the square the lines close.
        var drawn = SketchNodes.Create(Hash);
        var graph = Linked(drawn, Node("sketch.regions", ("curves", Up)));
        var regions = (await new Evaluator().Evaluate(graph, Token))[graph.Nodes[1].Id];
        Assert.Equal([400.0], Areas(regions));
        Assert.Empty(regions.Warnings);
    }

    [Fact]
    public async Task A_profile_whose_notch_is_driven_through_its_base_says_its_faces_are_the_pieces_between_the_crossings()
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
        Assert.StartsWith("Curves of the sketch cross where they aren't joined: ab crosses cd at (20 mm, 0 mm); ab crosses de at (10 mm, 0 mm). " +
                          "A sketch's faces are split wherever its curves cross, so its 3 faces are the areas between the crossings", said.Message, StringComparison.Ordinal);
        Assert.Contains("move them apart", said.Try, StringComparison.Ordinal);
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
        Assert.NotEmpty(Areas(sketch));
    }

    [Fact]
    public async Task An_outline_left_just_open_says_why_it_has_no_face_and_a_path_says_nothing()
    {
        var open = await Sketched("""
            line ab (0, 0) (30, 0)
            line bc (30, 0) (30, 20)
            line cd (30, 20) (0, 20)
            line da (0, 20) (0, 0.2)
            coincident ab.end bc.start
            coincident bc.end cd.start
            coincident cd.end da.start
            """);
        Assert.Empty(Areas(open));
        var said = Said(open, Crossings.EndsApartCode)!;
        Assert.Equal("The sketch has no face: ab.start and da.end are 0.2 mm apart, not joined, so its outline doesn't close. A face is made only " +
                     "where curves are joined end to end.", said.Message);
        Assert.StartsWith("Drag one end onto the other", said.Try, StringComparison.Ordinal);

        // A path to sweep along, its ends far apart: a path, nothing said (docs/sketch-nodes.md, decision 2).
        var path = await Sketched("""
            line up (0, 0) (0, 30)
            line over (0, 30) (40, 30)
            coincident up.end over.start
            """);
        Assert.Null(Said(path, Crossings.EndsApartCode));
        Assert.Null(Said(path, Crossings.Code));
    }
}
