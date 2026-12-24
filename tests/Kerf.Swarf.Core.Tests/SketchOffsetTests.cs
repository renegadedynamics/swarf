using System.Globalization;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A sketch's offset keeps its distance from the whole chain it offsets (C20, 22 November 2026), or is refused: an open
/// chain's end piece that would drop out is a collapse, and every offset, however it was made, is measured against its chain
/// before it is given. Every figure is worked by hand: a rectangle's offset by its sides, a corner's arc by its circle, a
/// rounded corner by Steiner's formula.
/// </summary>
public sealed class SketchOffsetTests
{
    private static async Task<Value> Of(string drawing)
    {
        var sketch = Sketch(drawing);
        return (await new Evaluator().Evaluate(Linked(sketch), TestContext.Current.CancellationToken))[sketch.Id];
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    // A closed chain of lines through the corners, every line fixed.
    private static string Loop(params (double X, double Y)[] corners) => string.Join('\n', corners.Select((c, i) =>
    {
        var n = corners[(i + 1) % corners.Length];
        return F($"line e{i + 1} ({c.X}, {c.Y}) ({n.X}, {n.Y})\nfix e{i + 1}");
    }));

    private static string Names(int count) => string.Join(' ', Enumerable.Range(1, count).Select(i => $"e{i}"));

    private static (double X, double Y) End(Value value, string piece, string end)
    {
        var at = Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(Assert.IsType<GroupValue>(Assert.IsType<SketchValue>(value).Parts["w"]).Named[piece]).Named[end]);
        return (Math.Round(at.X, 9), Math.Round(at.Y, 9));
    }

    private static string[] Pieces(Value value) => [.. Assert.IsType<GroupValue>(Assert.IsType<SketchValue>(value).Parts["w"]).Named.Keys.Order(StringComparer.Ordinal)];

    // ----- An open chain keeps both its ends, or is refused

    private const string Corner = "line a (0, 0) (1, 0)\nline b (1, 0) (1, 10)\ncoincident a.end b.start\nfix a\nfix b\n";

    [Fact]
    public async Task An_open_chains_offset_that_would_drop_its_end_piece_is_refused_saying_how_far_would_work()
    {
        // a is 1 long and turns up into b: left of it, its offset ends where b's meets it, d from the corner, so at 1 or
        // more nothing is left of a. Before, a dropped out and w/b ran from (−1, 0), 1 mm from a's start.
        var error = Assert.IsType<ErrorValue>(await Of(Corner + "offset w of a b distance 2 mm left"));
        Assert.Equal(SketchDerived.Collapses, error.Code);
        Assert.Contains("collapses at a, an end of its chain", error.Message, StringComparison.Ordinal);
        Assert.Contains("at most 0.999 mm would work", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_same_corner_at_half_a_millimetre_and_to_its_right_is_given_where_it_is_worked_by_hand()
    {
        var half = await Of(Corner + "offset w of a b distance 0.5 mm left");
        Assert.Equal(["a", "b"], Pieces(half));
        Assert.Equal((0, 0.5), End(half, "a", "start"));
        Assert.Equal((0.5, 0.5), End(half, "a", "end"));
        Assert.Equal((0.5, 10), End(half, "b", "end"));

        var right = await Of(Corner + "offset w of a b distance 2 mm right");
        Assert.Equal((0, -2), End(right, "a", "start"));
        Assert.Equal((3, -2), End(right, "a", "end"));
        Assert.Equal((3, 10), End(right, "b", "end"));
    }

    // Along (0, 0)–(10, 0), back to (0, 1), on to (10, 1). b turns back from a by atan(1/10), so left of a its offset ends
    // where b's meets it, d / tan(atan(0.1) / 2) from the corner: all of a's 10 is gone at d = 10·tan(atan(0.1) / 2) = 0.498756.
    private const string Zigzag = "line a (0, 0) (10, 0)\nline b (10, 0) (0, 1)\nline c (0, 1) (10, 1)\ncoincident a.end b.start\ncoincident b.end c.start\nfix a\nfix b\nfix c\n";

    [Theory]
    [InlineData(4)]
    [InlineData(0.5)]
    public async Task A_zigzag_whose_first_piece_would_drop_is_refused_at_the_most_that_works(double d)
    {
        // Before, at 4, a dropped out and w/b ran out to (−80.2, 5), within 4 mm of a: accepted.
        var error = Assert.IsType<ErrorValue>(await Of(Zigzag + F($"offset w of a b c distance {d} mm left")));
        Assert.Equal(SketchDerived.Collapses, error.Code);
        Assert.Contains("at most 0.498 mm would work", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_zigzag_offset_within_the_most_that_works_keeps_every_piece_where_it_is_worked_by_hand()
    {
        // At 0.25: w/a at y = 0.25 from x = 0 to 10 − 0.25 / tan(θ/2); w/c at y = 1.25, from where b's offset meets it.
        var value = await Of(Zigzag + "offset w of a b c distance 0.25 mm left");
        Assert.Equal(["a", "b", "c"], Pieces(value));
        var half = Math.Atan(0.1) / 2;
        Assert.Equal((0, 0.25), End(value, "a", "start"));
        Assert.Equal(Math.Round(10 - 0.25 / Math.Tan(half), 6), Math.Round(End(value, "a", "end").X, 6));
        Assert.Equal((10, 1.25), End(value, "c", "end"));
    }

    [Theory]
    // A short first piece: a is 0.5 long, so its offset is gone at 0.5.
    [InlineData("line a (0, 0) (0.5, 0)\nline b (0.5, 0) (0.5, 10)", "a", 0.25, 0.25)]
    // A short last piece: b is 0.5 long.
    [InlineData("line a (0, 0) (10, 0)\nline b (10, 0) (10, 0.5)", "b", 0.25, 9.75)]
    public async Task An_open_chain_with_a_short_end_piece_is_given_within_its_length_and_refused_past_it(string lines, string end, double d, double corner)
    {
        var chain = lines + "\ncoincident a.end b.start\nfix a\nfix b\n";
        var error = Assert.IsType<ErrorValue>(await Of(chain + "offset w of a b distance 1 mm left"));
        Assert.Equal(SketchDerived.Collapses, error.Code);
        Assert.Contains($"collapses at {end}, an end of its chain", error.Message, StringComparison.Ordinal);
        Assert.Contains("at most 0.499 mm would work", error.Message, StringComparison.Ordinal);

        var value = await Of(chain + F($"offset w of a b distance {d} mm left"));
        Assert.Equal(["a", "b"], Pieces(value));
        Assert.Equal((corner, d), End(value, "a", "end"));
    }

    [Fact]
    public async Task An_open_chain_of_arcs_is_offset_to_the_radii_worked_by_hand_and_refused_where_one_goes_to_nothing()
    {
        // p goes round (0, 0) counter-clockwise, radius 10, from (10, 0) to (0, 10); q on round (0, 20) clockwise, radius 10,
        // to (−10, 20), smoothly. Left is towards p's centre and away from q's: radii 10 − d and 10 + d.
        var chain = "arc p (0, 0) (10, 0) (0, 10)\narc q (0, 20) (-10, 20) (0, 10)\nfix p\nfix q\n";
        var value = await Of(chain + "offset w of p q distance 2 mm left");
        Assert.Equal(["p", "q"], Pieces(value));
        Assert.Equal(new[] { (0.0, 8.0), (8.0, 0.0) }, new[] { End(value, "p", "start"), End(value, "p", "end") }.Order());
        Assert.Equal(new[] { (-12.0, 20.0), (0.0, 8.0) }, new[] { End(value, "q", "start"), End(value, "q", "end") }.Order());

        var error = Assert.IsType<ErrorValue>(await Of(chain + "offset w of p q distance 10 mm left"));
        Assert.Equal(SketchDerived.Collapses, error.Code);
        Assert.Contains("at most 9.999 mm would work", error.Message, StringComparison.Ordinal);
    }

    // ----- The measuring of every offset, alone

    private static (string, SketchDerived.Shape) LineShape(string id, double x0, double y0, double x1, double y1) =>
        (id, new SketchDerived.Shape(id, "line", [new Point2D(x0, y0), new Point2D(x1, y1)], 0, id));

    [Fact]
    public void Without_the_end_rule_the_measuring_alone_refuses_both_faults_the_reviewer_found()
    {
        var corner = SketchDerived.OffsetWithoutTheEndRule(new SketchDerived.Offset("w", ["a", "b"], 2, "left"),
            [LineShape("a", 0, 0, 1, 0), LineShape("b", 1, 0, 1, 10)]);
        Assert.Null(corner.Made);
        Assert.Equal(SketchDerived.Near, corner.Refused!.Code);
        Assert.Contains("would pass 1 mm from a, at (-1, 0) mm, nearer than its distance of 2 mm", Values.InWords.Plain(corner.Refused.Words), StringComparison.Ordinal);

        var zigzag = SketchDerived.OffsetWithoutTheEndRule(new SketchDerived.Offset("w", ["a", "b", "c"], 4, "left"),
            [LineShape("a", 0, 0, 10, 0), LineShape("b", 10, 0, 0, 1), LineShape("c", 0, 1, 10, 1)]);
        Assert.Null(zigzag.Made);
        Assert.Equal(SketchDerived.Near, zigzag.Refused!.Code);

        // And what it passes, it passes: the same corner at half a millimetre.
        var half = SketchDerived.OffsetWithoutTheEndRule(new SketchDerived.Offset("w", ["a", "b"], 0.5, "left"),
            [LineShape("a", 0, 0, 1, 0), LineShape("b", 1, 0, 1, 10)]);
        Assert.Null(half.Refused);
        Assert.Equal(2, half.Made!.Length);
    }

    // ----- Closed figures, as they were

    private const string Rounded = "line e1 (2, 0) (38, 0)\narc br (38, 2) (38, 0) (40, 2)\nline e2 (40, 2) (40, 18)\narc tr (38, 18) (40, 18) (38, 20)\n" +
                                   "line e3 (38, 20) (2, 20)\narc tl (2, 18) (2, 20) (0, 18)\nline e4 (0, 18) (0, 2)\narc bl (2, 2) (0, 2) (2, 0)\n" +
                                   "fix e1\nfix e2\nfix e3\nfix e4\nfix br\nfix tr\nfix tl\nfix bl";

    // A slot 20 between its ends' centres, its ends of radius 5.
    private const string Slot = "line e1 (0, 0) (20, 0)\narc r (20, 5) (20, 0) (20, 10)\nline e2 (20, 10) (0, 10)\narc l (0, 5) (0, 10) (0, 0)\nfix e1\nfix r\nfix e2\nfix l";

    // The dip a round inside offset of 2 makes under a 1 × 0.5 notch: the notch's width at 2.5 down, and either side a half
    // of the segment of a circle of radius 2 that y = 2 below the top cuts off 1.5 from its centre.
    private static readonly double NotchDip = 1 * 0.5 + (4 * Math.Acos(0.75) - 1.5 * Math.Sqrt(1.75));

    public static TheoryData<string, string, double> Figures() => new()
    {
        // A 40 × 20 rectangle with a 0.5 chamfer: inside 2 it drops out, 36 × 16; inside 0.5, 39 × 19 less the corner the
        // chamfer's offset cuts, whose legs are 0.5 − 0.5·(2 − √2).
        { Loop((0, 0), (39.5, 0), (40, 0.5), (40, 20), (0, 20)), "2 mm inside", 36 * 16 },
        { Loop((0, 0), (39.5, 0), (40, 0.5), (40, 20), (0, 20)), "0.5 mm inside", 39 * 19 - Math.Pow(0.5 - 0.5 * (2 - Math.Sqrt(2)), 2) / 2 },
        // Outward 2: sharp, 44 × 24 less the corner, legs 0.5 + 2·(2 − √2); rounded, Steiner's A + P·d + π·d².
        { Loop((0, 0), (39.5, 0), (40, 0.5), (40, 20), (0, 20)), "2 mm outside", 44 * 24 - Math.Pow(0.5 + 2 * (2 - Math.Sqrt(2)), 2) / 2 },
        { Loop((0, 0), (39.5, 0), (40, 0.5), (40, 20), (0, 20)), "2 mm outside round", 800 - 0.125 + 2 * (119 + Math.Sqrt(0.5)) + Math.PI * 4 },
        // An L 40 × 40, arms 10 wide (A 700, P 160, five corners out and one in): outward 2 sharp, A + P·d + 4·d²; rounded,
        // each corner out d²(1 − π/4) less; inside 4.999, A − P·d + 4·d².
        { Loop((0, 0), (40, 0), (40, 10), (10, 10), (10, 40), (0, 40)), "2 mm outside", 700 + 160 * 2 + 4 * 4 },
        { Loop((0, 0), (40, 0), (40, 10), (10, 10), (10, 40), (0, 40)), "2 mm outside round", 700 + 160 * 2 + 4 * 4 - 5 * 4 * (1 - Math.PI / 4) },
        { Loop((0, 0), (40, 0), (40, 10), (10, 10), (10, 40), (0, 40)), "4.999 mm inside", 700 - 160 * 4.999 + 4 * 4.999 * 4.999 },
        // The rounded rectangle, corners of radius 2: inside 1, (38 × 18) less four corners of (1 − π/4)·1²; at 2 and 3 the
        // arcs drop out and the corners are sharp.
        { Rounded, "1 mm inside", 38 * 18 - (4 - Math.PI) },
        { Rounded, "2 mm inside", 36 * 16 },
        { Rounded, "3 mm inside", 34 * 14 },
        // The slot inside 2: 20 × 6 and its ends a circle of radius 3; outside 2 round, 20 × 14 and a circle of radius 7.
        { Slot, "2 mm inside", 20 * 6 + Math.PI * 9 },
        { Slot, "2 mm outside round", 20 * 14 + Math.PI * 49 },
        // A dumbbell: two 20 × 20 squares and a neck 10 × 2 (A 820, P 176, eight corners out and four in): inside 0.9,
        // A − P·d + 4·d², 664.84.
        { Loop((0, 0), (20, 0), (20, 9), (30, 9), (30, 0), (50, 0), (50, 20), (30, 20), (30, 11), (20, 11), (20, 20), (0, 20)), "0.9 mm inside", 820 - 176 * 0.9 + 4 * 0.81 },
        // A notch 1 × 0.5 in a 40 × 20 rectangle's top: inside 2 sharp, 36 × 16 less 5 × 0.5; rounded, less the dip.
        { Loop((0, 0), (40, 0), (40, 20), (20.5, 20), (20.5, 19.5), (19.5, 19.5), (19.5, 20), (0, 20)), "2 mm inside", 576 - 2.5 },
        { Loop((0, 0), (40, 0), (40, 20), (20.5, 20), (20.5, 19.5), (19.5, 19.5), (19.5, 20), (0, 20)), "2 mm inside round", 576 - NotchDip },
    };

    [Theory]
    [MemberData(nameof(Figures))]
    public async Task A_closed_offset_has_the_area_worked_by_hand(string drawing, string how, double area)
    {
        // Every curve of the drawing, in the order drawn, is the chain.
        var names = string.Join(' ', drawing.Split('\n').Where(l => l.StartsWith("line ", StringComparison.Ordinal) || l.StartsWith("arc ", StringComparison.Ordinal)).Select(l => l.Split(' ')[1]));
        var value = Assert.IsType<SketchValue>(await Of(drawing + $"\noffset w of {names} distance {how}"));
        var faces = value.Sketch.Faces().Select(f => f.Area).ToList();
        // Inside, the offset's loop is a face of its own; outside, the faces together are the offset's loop.
        if (how.Contains("inside", StringComparison.Ordinal))
        {
            Assert.Contains(faces, f => Math.Abs(f - area) < 1e-6);
        }
        else
        {
            Assert.Equal(area, faces.Sum(), 6);
        }
    }

    [Theory]
    [InlineData("L", "5 mm inside", "at most 4.999 mm would work")]
    [InlineData("dumbbell", "1 mm inside", "at most 0.999 mm would work")]
    public async Task A_closed_offset_past_its_narrowest_is_refused(string figure, string how, string most)
    {
        var drawing = figure == "L"
            ? Loop((0, 0), (40, 0), (40, 10), (10, 10), (10, 40), (0, 40))
            : Loop((0, 0), (20, 0), (20, 9), (30, 9), (30, 0), (50, 0), (50, 20), (30, 20), (30, 11), (20, 11), (20, 20), (0, 20));
        var error = Assert.IsType<ErrorValue>(await Of(drawing + $"\noffset w of {Names(figure == "L" ? 6 : 12)} distance {how}"));
        Assert.Contains(error.Code, new[] { SketchDerived.Collapses, SketchDerived.Crosses, SketchDerived.Near });
        Assert.Contains(most, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_round_offset_inside_past_a_notch_rounds_about_its_corners_as_the_sharp_one_meets()
    {
        // Was refused as collapsing at the corner of the notch's sides. Now the notch's sides drop out, and the arcs about its
        // bottom corners are cut where the top's offset meets them: 1.3229 = √(2² − 1.5²) either side of each corner.
        var drawing = Loop((0, 0), (40, 0), (40, 20), (20.5, 20), (20.5, 19.5), (19.5, 19.5), (19.5, 20), (0, 20));
        var value = await Of(drawing + $"\noffset w of {Names(8)} distance 2 mm inside round");
        Assert.Equal(["e1", "e2", "e3", "e4_e5", "e5", "e5_e6", "e7", "e8"], Pieces(value));
        Assert.Equal(Math.Round(20.5 + Math.Sqrt(1.75), 6), Math.Round(End(value, "e3", "end").X, 6));
    }
}
