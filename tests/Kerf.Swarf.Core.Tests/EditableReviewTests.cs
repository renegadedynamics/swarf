using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.EditableDrawingTests;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What the review of Make editable and a sketch's Faces from found (23 November 2026), kept: faces that share a side or
/// cross made editable by the Faces from that holds them, nothing drawn twice; Every closed path decided from the
/// sketch's own loops and Kerf's regions, so a hole level with another plate's middle drops nothing, and curves that branch
/// are refused naming the place; a thin ring given or refused, never lost; Béziers whose handles are pulled back to their
/// ends; ends chained further than a sketch joins; a drawing counted before any of its faces is made.
/// </summary>
public sealed class EditableReviewTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static EditableDrawing.Made Made(Graphs.Node import)
    {
        var (made, refused) = EditableDrawing.Of(import, Token);
        Assert.True(made is not null, refused?.Message);
        return made!;
    }

    private static Dictionary<string, int> Kinds(Graphs.Node sketch) =>
        SketchNodes.NodesOf(sketch).GroupBy(n => SketchNodes.KindOf(n.Operation)!).ToDictionary(g => g.Key, g => g.Count());

    private static async Task<Value> Evaluated(Graphs.Node node) => (await new Evaluator { Caches = false }.Evaluate(Graph.Of(node), Token))[node.Id];

    private static Graphs.Node Paths(Graphs.Node sketch) => sketch.WithArgument(SketchNodes.FacesFrom, new Literal(new ChoiceValue(SketchNodes.ClosedPaths)));

    private static string Rect(string n, double x0, double y0, double x1, double y1) => string.Join('\n',
        string.Create(CultureInfo.InvariantCulture, $"line {n}b ({x0}, {y0}) ({x1}, {y0})"), string.Create(CultureInfo.InvariantCulture, $"line {n}r ({x1}, {y0}) ({x1}, {y1})"),
        string.Create(CultureInfo.InvariantCulture, $"line {n}t ({x1}, {y1}) ({x0}, {y1})"), string.Create(CultureInfo.InvariantCulture, $"line {n}l ({x0}, {y1}) ({x0}, {y0})"),
        $"coincident {n}b.end {n}r.start", $"coincident {n}r.end {n}t.start", $"coincident {n}t.end {n}l.start", $"coincident {n}l.end {n}b.start");

    private static string Circle(double x, double y, double r) => string.Create(CultureInfo.InvariantCulture, $"0\r\nCIRCLE\r\n10\r\n{x}\r\n20\r\n{y}\r\n40\r\n{r}\r\n");

    // ----- B1: faces that share a side, outlines that cross: by the Faces from that holds them, each side once

    public static TheoryData<string, string> SharedAndCrossing() => new()
    {
        { "DXF squares sharing a side", Dxf(Lw((0, 0, 0), (20, 0, 0), (20, 20, 0), (0, 20, 0)) + Lw((20, 0, 0), (40, 0, 0), (40, 20, 0), (20, 20, 0))) },
        { "DXF squares crossing", Dxf(Lw((0, 0, 0), (30, 0, 0), (30, 30, 0), (0, 30, 0)) + Lw((20, 20, 0), (50, 20, 0), (50, 50, 0), (20, 50, 0))) },
        { "SVG outline squares touching", Svg("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"none\" stroke=\"black\"/><rect x=\"30\" y=\"10\" width=\"20\" height=\"20\" fill=\"none\" stroke=\"black\"/>") },
        { "SVG outline squares crossing", Svg("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"none\" stroke=\"black\"/><rect x=\"20\" y=\"20\" width=\"20\" height=\"20\" fill=\"none\" stroke=\"black\"/>") },
        { "DXF plates sharing an arc", Dxf(Lw((0, 0, 0), (20, 0, 0.5), (20, 20, 0), (0, 20, 0)) + Lw((20, 0, 0), (40, 0, 0), (40, 20, 0), (20, 20, -0.5))) },
    };

    [Theory]
    [MemberData(nameof(SharedAndCrossing))]
    public async Task Faces_that_share_a_side_or_cross_are_made_editable_by_Every_region_each_side_once(string what, string text)
    {
        var import = Import(what.StartsWith("SVG", StringComparison.Ordinal) ? "d.svg" : "d.dxf", text);
        var made = Made(import);
        Assert.False(made.Tally.EveryClosedPath, what);
        Assert.False(made.Sketch.Arguments.ContainsKey(SketchNodes.FacesFrom), what);
        await SameModel(import, made.Sketch);
        // No curve drawn twice: no two lines with the same ends, either way along.
        var lines = SketchNodes.NodesOf(made.Sketch).Where(n => n.Operation == "geometry.line")
                               .Select(n => (A: (VectorValue)((Literal)n.Arguments["start"]).Value, B: (VectorValue)((Literal)n.Arguments["end"]).Value))
                               .Select(l => string.Join(";", new[] { $"{l.A.X},{l.A.Y}", $"{l.B.X},{l.B.Y}" }.Order(StringComparer.Ordinal))).ToList();
        Assert.Equal(lines.Count, lines.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Seven_lines_that_meet_three_at_a_point_are_open_curves_in_the_drawing_and_refused_saying_why()
    {
        // Two squares as seven LINEs, the middle once: three meet at each end of it, so the importer chains none of them
        // there, and the drawing is seven open curves with no face. A sketch of them has faces by Every region, and branches
        // by Every closed path: refused, saying each, never as Swarf's fault.
        var seven = Line((0, 0), (20, 0)) + Line((20, 0), (40, 0)) + Line((40, 0), (40, 20)) + Line((40, 20), (20, 20)) + Line((20, 20), (0, 20)) + Line((0, 20), (0, 0)) + Line((20, 0), (20, 20));
        var (made, refused) = EditableDrawing.Of(Import("seven.dxf", Dxf(seven)), Token);
        Assert.Null(made);
        Assert.Equal(EditableDrawing.FacesCode, refused!.Code);
        Assert.Contains("By Every closed path, Every closed path needs each curve's end to meet exactly one other", refused.Message, StringComparison.Ordinal);
        Assert.Contains("By Every region, it would have 2 faces where the drawing has 0", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Plates_with_holes_touching_along_a_side_are_refused_saying_why_neither_Faces_from_holds_them()
    {
        // Their faces nest (holes) and meet side by side (the shared side): by Every closed path the side branches, and by
        // Every region the holes' insides would be faces. Never a side drawn twice to get round it.
        var (made, refused) = EditableDrawing.Of(Import("touching.dxf",
            Dxf(Lw((0, 0, 0), (20, 0, 0), (20, 20, 0), (0, 20, 0)) + Circle(10, 10, 3) + Lw((20, 0, 0), (40, 0, 0), (40, 20, 0), (20, 20, 0)) + Circle(30, 10, 3))), Token);
        Assert.Null(made);
        Assert.Equal(EditableDrawing.FacesCode, refused!.Code);
        Assert.Contains("By Every closed path, Every closed path needs each curve's end to meet exactly one other", refused.Message, StringComparison.Ordinal);
        Assert.Contains("By Every region, it would have 4 faces where the drawing has 2", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("fault in Swarf", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_squares_sharing_a_side_are_seven_lines_and_the_shared_side_is_held_upright_once()
    {
        var made = Made(Import("share.dxf", Dxf(Lw((0, 0, 0), (20, 0, 0), (20, 20, 0), (0, 20, 0)) + Lw((20, 0, 0), (40, 0, 0), (40, 20, 0), (20, 20, 0)))));
        var kinds = Kinds(made.Sketch);
        Assert.Equal(7, kinds["line"]);
        Assert.Equal(4, kinds["horizontal"]);
        Assert.Equal(3, kinds["vertical"]);
        Assert.Equal(1, made.Tally.Shared);
    }

    // ----- B2: Every closed path decided from loops and regions, not rays through sampled points

    [Fact]
    public async Task Two_plates_with_holes_level_with_each_other_are_two_faces_by_Every_closed_path()
    {
        var sketch = Paths(SketchNodes.Create(string.Join('\n', Rect("a", 0, 0, 40, 20), "circle h (10, 10) 3", Rect("b", 60, 0, 100, 20), "circle k (80, 10) 3")));
        var value = Assert.IsType<SketchValue>(await Evaluated(sketch));
        Assert.Equal(2, value.Sketch.Faces().Count);
        Assert.Equal(1600 - (18 * Math.PI), value.Sketch.Area, 6);
    }

    [Fact]
    public async Task A_drawing_of_two_plates_with_holes_level_is_made_editable_by_Every_closed_path()
    {
        var import = Import("level.dxf", Dxf(Lw((0, 0, 0), (40, 0, 0), (40, 20, 0), (0, 20, 0)) + Circle(10, 10, 3) + Lw((60, 0, 0), (100, 0, 0), (100, 20, 0), (60, 20, 0)) + Circle(80, 10, 3)));
        var made = Made(import);
        Assert.True(made.Tally.EveryClosedPath);
        await SameModel(import, made.Sketch);
    }

    // ----- B3: curves that branch are refused under Every closed path, naming the place

    [Theory]
    [InlineData("vertical", "(20, 0)")]
    [InlineData("horizontal", "(0, 10)")]
    public async Task A_rectangle_divided_by_a_joined_line_is_refused_by_Every_closed_path_naming_where_it_branches(string way, string place)
    {
        var text = way == "vertical"
            ? string.Join('\n',
                "line b1 (0, 0) (20, 0)", "line b2 (20, 0) (40, 0)", "line r (40, 0) (40, 20)", "line t2 (40, 20) (20, 20)", "line t1 (20, 20) (0, 20)", "line l (0, 20) (0, 0)",
                "line m (20, 0) (20, 20)",
                "coincident b1.end b2.start", "coincident b2.end r.start", "coincident r.end t2.start", "coincident t2.end t1.start", "coincident t1.end l.start", "coincident l.end b1.start",
                "coincident m.start b1.end", "coincident m.end t1.start")
            : string.Join('\n',
                "line b (0, 0) (40, 0)", "line r1 (40, 0) (40, 10)", "line r2 (40, 10) (40, 20)", "line t (40, 20) (0, 20)", "line l2 (0, 20) (0, 10)", "line l1 (0, 10) (0, 0)",
                "line m (0, 10) (40, 10)",
                "coincident b.end r1.start", "coincident r1.end r2.start", "coincident r2.end t.start", "coincident t.end l2.start", "coincident l2.end l1.start", "coincident l1.end b.start",
                "coincident m.start l1.start", "coincident m.end r1.end");
        var refused = Assert.IsType<ErrorValue>(await Evaluated(Paths(SketchNodes.Create(text))));
        Assert.Equal(SketchFaces.Branches, refused.Code);
        Assert.Contains("3 ends meet at", refused.Message, StringComparison.Ordinal);
        Assert.True(refused.Message.Contains(place, StringComparison.Ordinal) || refused.Message.Contains(way == "vertical" ? "(20, 20)" : "(40, 10)", StringComparison.Ordinal), refused.Message);
        // By Every region, its two halves, as ever.
        var regions = Assert.IsType<SketchValue>(await Evaluated(SketchNodes.Create(text)));
        Assert.Equal(2, regions.Sketch.Faces().Count);
        Assert.Equal(800, regions.Sketch.Area, 6);
    }

    // ----- N2: a thin ring is its face, or refused; never nothing

    [Fact]
    public async Task A_ring_a_hundredth_wide_at_a_metre_is_its_face_or_refused_never_nothing()
    {
        var value = await Evaluated(Paths(SketchNodes.Create("circle o (0, 0) 1000.01\ncircle i (0, 0) 1000")));
        if (value is ErrorValue error)
        {
            Assert.Equal(SketchFaces.TooThin, error.Code);
            return;
        }

        var sketch = Assert.IsType<SketchValue>(value).Sketch;
        Assert.Single(sketch.Faces());
        Assert.Equal(Math.PI * ((1000.01 * 1000.01) - (1000 * 1000)), sketch.Area, 3);
    }

    // ----- N1: Béziers whose handles are pulled back to their ends

    public static TheoryData<string, string> Handles() => new()
    {
        { "P0 = P1", "M10 10 C 10 10 40 0 50 10 L 50 50 L 10 50 Z" },
        { "P2 = P3", "M10 10 C 20 0 50 10 50 10 L 50 50 L 10 50 Z" },
        { "P1 = P2", "M10 10 C 30 0 30 0 50 10 L 50 50 L 10 50 Z" },
        { "P0 = P1 and P2 = P3", "M10 10 C 10 10 50 10 50 10 L 50 50 L 10 50 Z" },
        { "a quadratic's P0 = P1", "M10 10 Q 10 10 50 10 L 50 50 L 10 50 Z" },
    };

    [Theory]
    [MemberData(nameof(Handles))]
    public async Task A_Bezier_with_a_handle_on_its_end_is_made_exactly_or_refused_naming_it(string what, string d)
    {
        var import = Import("b.svg", Svg($"<path d=\"{d}\"/>"));
        var (made, refused) = EditableDrawing.Of(import, Token);
        if (made is null)
        {
            Assert.True(refused!.Code == EditableDrawing.InexactCode, $"{what}: {refused.Code} {refused.Message}");
            Assert.Contains("from (", refused.Message, StringComparison.Ordinal);
            return;
        }

        Assert.True(made.Tally.Deviation <= EditableDrawing.Exactly, $"{what}: {made.Tally.Deviation}");
        await SameModel(import, made.Sketch);
    }

    // ----- N6: ends chained further than a sketch joins

    [Fact]
    public void Ends_chained_wider_than_a_sketch_joins_are_refused_naming_where()
    {
        const double e = 0.9e-6;
        var lines = Line((0, 0), (10, 0)) + Line((10 + e, 0), (10, 10)) + Line((10 + (2 * e), 0), (20, -10)) + Line((10 + (3 * e), 0), (20, 10)) + Line((10 + (4 * e), 0), (10, -10));
        var (made, refused) = EditableDrawing.Of(Import("chain.dxf", Dxf(lines)), Token);
        Assert.Null(made);
        Assert.Equal(EditableDrawing.EndsCode, refused!.Code);
        Assert.Contains("(10, 0)", refused.Message, StringComparison.Ordinal);
    }

    // ----- N8: counted before any face is made

    [Fact]
    public void Twenty_thousand_lines_in_closed_squares_are_refused_by_their_count()
    {
        var squares = string.Concat(Enumerable.Range(0, 5_000).Select(i => Lw((i * 3, 0, 0), ((i * 3) + 1, 0, 0), ((i * 3) + 1, 1, 0), (i * 3, 1, 0))));
        var (made, refused) = EditableDrawing.Of(Import("squares.dxf", Dxf(squares)), Token);
        Assert.Null(made);
        Assert.Equal(EditableDrawing.TooLargeCode, refused!.Code);
        Assert.Contains("20,000 curves", refused.Message, StringComparison.Ordinal);
    }
}
