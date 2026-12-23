using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What the second review of a sketch's Faces from found (23 November 2026), kept: by Every closed path every face is
/// bounded by closed paths alone, an outline left open is refused with its gap, ends meet within one tolerance (a corner
/// open by less than it is closed, for the loops and Kerf's regions alike), a path crossing itself is refused in Swarf's
/// own words, never Kerf's exception; curves that branch are named, and two along each other said so; and a sketch whose
/// curve is named "at" is exported as code that compiles.
/// </summary>
public sealed class EveryClosedPathTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string I(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    private static Graphs.Node Paths(Graphs.Node sketch) => sketch.WithArgument(SketchNodes.FacesFrom, new Literal(new ChoiceValue(SketchNodes.ClosedPaths)));

    private static string Rect(string n, double x0, double y0, double x1, double y1) => string.Join('\n',
        I($"line {n}b ({x0:R}, {y0:R}) ({x1:R}, {y0:R})"), I($"line {n}r ({x1:R}, {y0:R}) ({x1:R}, {y1:R})"),
        I($"line {n}t ({x1:R}, {y1:R}) ({x0:R}, {y1:R})"), I($"line {n}l ({x0:R}, {y1:R}) ({x0:R}, {y0:R})"),
        $"coincident {n}b.end {n}r.start", $"coincident {n}r.end {n}t.start", $"coincident {n}t.end {n}l.start", $"coincident {n}l.end {n}b.start");

    // A sketch's value by Every closed path: evaluating it never throws (no exception's text reaches a maker).
    private static async Task<Value> ByPaths(string text)
    {
        var node = Paths(SketchNodes.Create(text));
        return (await new Evaluator { Caches = false }.Evaluate(Graph.Of(node), Token))[node.Id];
    }

    // A 20 mm square whose last side stops short of the first corner by a gap, with a hole of radius 3 inside it.
    private static string OpenCorner(double gap) => string.Join('\n',
        "line b (0, 0) (20, 0)", "line r (20, 0) (20, 20)", "line t (20, 20) (0, 20)", I($"line l (0, 20) (0, {gap:R})"), "circle h (10, 10) 3");

    [Theory]
    [InlineData(1.0000001e-6, "0.000001")]
    [InlineData(2e-6, "0.000002")]
    [InlineData(1e-5, "0.00001")]
    [InlineData(1e-3, "0.001")]
    public async Task An_outline_left_open_by_more_than_ends_meet_is_refused_with_its_gap_never_the_hole_alone(double gap, string said)
    {
        // The review: open by a thousandth, Kerf's regions closed the outline that the loops didn't, and the plate went
        // without a word (its hole the only face). Every face must be bounded by closed paths: refused, naming the gap.
        var refused = Assert.IsType<ErrorValue>(await ByPaths(OpenCorner(gap)));
        Assert.Equal(SketchFaces.NotClosed, refused.Code);
        Assert.Contains($"are {said} mm apart", refused.Message, StringComparison.Ordinal);
        // At the join's own tolerance as written, said as just more than it, never "0.000001 mm apart, more than a sketch
        // joins (0.000001 mm)" (the review's fourth round).
        Assert.Contains(said == "0.000001" ? "apart, just more than a sketch joins" : "apart, more than a sketch joins", refused.Message, StringComparison.Ordinal);
        Assert.Contains("at (0, ", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Every region", refused.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_corner_open_by_less_than_ends_meet_is_closed_for_the_loops_and_the_regions_alike()
    {
        // The review: open by 5e-7, within the sketch's tolerance but outside Kerf's own, the loop was made and threw.
        var sketch = Assert.IsType<SketchValue>(await ByPaths(OpenCorner(5e-7)));
        var face = Assert.Single(sketch.Sketch.Faces());
        Assert.Equal(400 - (Math.PI * 9), face.Area, 4);
    }

    [Fact]
    public async Task A_closed_path_crossing_itself_is_refused_in_Swarfs_words_never_thrown()
    {
        // The review: a bow tie inside a plate threw Kerf's ModelingException out of the evaluation.
        var refused = Assert.IsType<ErrorValue>(await ByPaths(Rect("a", 0, 0, 100, 100) + "\n" + string.Join('\n',
            "line x1 (10, 10) (30, 30)", "line x2 (30, 30) (30, 10)", "line x3 (30, 10) (10, 30)", "line x4 (10, 30) (10, 10)")));
        Assert.Equal(SketchFaces.CrossesItself, refused.Code);
        Assert.Contains("cross themselves at (20, 20)", refused.Message, StringComparison.Ordinal);
        Assert.Contains("x1", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Curves_that_branch_are_named_and_two_along_each_other_said_so()
    {
        var branch = Assert.IsType<ErrorValue>(await ByPaths(Rect("a", 0, 0, 40, 20) + "\nline o (0, 0) (10, 10)"));
        Assert.Equal(SketchFaces.Branches, branch.Code);
        Assert.Contains("3 ends meet at (0, 0)", branch.Message, StringComparison.Ordinal);
        Assert.Contains("ab", branch.Message, StringComparison.Ordinal);
        Assert.Contains("al", branch.Message, StringComparison.Ordinal);
        Assert.Contains(" o ", branch.Message + " ", StringComparison.Ordinal);

        // A line drawn again along a side, sharing its ends.
        var along = Assert.IsType<ErrorValue>(await ByPaths(Rect("a", 0, 0, 40, 20) + "\nline d (0, 0) (40, 0)"));
        Assert.Equal(SketchFaces.Branches, along.Code);
        Assert.Contains("lie along each other", along.Message, StringComparison.Ordinal);
        Assert.Contains("ab", along.Message, StringComparison.Ordinal);
        Assert.Contains("d", along.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sketch_with_a_point_held_on_a_curve_named_at_is_exported_as_code_that_compiles()
    {
        // The review: "on o.end at" was exported as On(id, "o.end") with no curve, as "at" was taken for fix's own word.
        var node = SketchNodes.Create(Rect("a", 0, 0, 40, 20) + "\nline o (10, 0) (10, 20)\non o.start ab\non o.end at");
        var extrude = Graphs.Node.Create("op.extrude", 1, ("profile", Ref(node)), ("distance", Mm(5)));
        var graph = Graph.Of(node, extrude);
        var results = await new Evaluator().Evaluate(graph, Token);
        Assert.IsType<PartValue>(results[extrude.Id]);
        var code = CSharpExport.Export(graph, out _, results: results);
        Assert.Contains(".On(", code, StringComparison.Ordinal);
        Assert.Contains("\"o.end\", \"at\"", code, StringComparison.Ordinal);
        var built = ExportSweep.Build([code]);
        Assert.True(ExportSweep.Same(ExportSweep.Expected(graph, results), built[0], out var why, ExportSweep.Warned(results)), why);
    }
}
