using System.Globalization;
using System.Text;
using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Sketching;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Make editable (C28): an imported drawing made an ordinary sketch of Swarf's own geometry, each curve the same curve, joined
/// where the file's ends meet, level or upright only where the file is exactly, unmoved when first solved, and the model the
/// same; or refused, saying which curve or which face can't be, and why. Figures are the files' own, worked by hand.
/// </summary>
public sealed class EditableDrawingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);

    internal static string Svg(string body, double size = 100) =>
        string.Create(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{size}mm\" height=\"{size}mm\" viewBox=\"0 0 {size} {size}\">{body}</svg>");

    internal static string Dxf(string entities) =>
        $"0\r\nSECTION\r\n2\r\nHEADER\r\n9\r\n$INSUNITS\r\n70\r\n4\r\n0\r\nENDSEC\r\n0\r\nSECTION\r\n2\r\nENTITIES\r\n{entities}0\r\nENDSEC\r\n0\r\nEOF\r\n";

    internal static string Line((double X, double Y) a, (double X, double Y) b) => $"0\r\nLINE\r\n10\r\n{N(a.X)}\r\n20\r\n{N(a.Y)}\r\n11\r\n{N(b.X)}\r\n21\r\n{N(b.Y)}\r\n";

    // A closed LWPOLYLINE through the points given, each with its bulge (0: a straight side to the next).
    internal static string Lw(params (double X, double Y, double Bulge)[] points) =>
        $"0\r\nLWPOLYLINE\r\n90\r\n{points.Length}\r\n70\r\n1\r\n" + string.Concat(points.Select(p => $"10\r\n{N(p.X)}\r\n20\r\n{N(p.Y)}\r\n" + (p.Bulge != 0 ? $"42\r\n{N(p.Bulge)}\r\n" : "")));

    // A DXF SPLINE: its degree, knots, control points and weights (none: all one).
    internal static string Spline(int degree, double[] knots, (double X, double Y)[] points, double[]? weights = null) =>
        $"0\r\nSPLINE\r\n70\r\n{(weights is null ? 8 : 12)}\r\n71\r\n{degree}\r\n72\r\n{knots.Length}\r\n73\r\n{points.Length}\r\n" +
        string.Concat(knots.Select(k => $"40\r\n{N(k)}\r\n")) + (weights is null ? "" : string.Concat(weights.Select(w => $"41\r\n{N(w)}\r\n"))) +
        string.Concat(points.Select(p => $"10\r\n{N(p.X)}\r\n20\r\n{N(p.Y)}\r\n"));

    internal static Graphs.Node Import(string name, string text) =>
        Graphs.Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Literal(ImportFiles.Embedded(name, Encoding.UTF8.GetBytes(text))))).WithName("drawing");

    private static EditableDrawing.Made Made(Graphs.Node import)
    {
        var (made, refused) = EditableDrawing.Of(import, Token);
        Assert.True(made is not null, refused?.Message);
        return made!;
    }

    private static ErrorValue Refused(Node import, string code)
    {
        var (made, refused) = EditableDrawing.Of(import, Token);
        Assert.Null(made);
        Assert.Equal(code, refused!.Code);
        return refused;
    }

    // The geometry of a sketch by kind, and its constraints by kind.
    private static Dictionary<string, int> Kinds(Graphs.Node sketch) =>
        SketchNodes.NodesOf(sketch).GroupBy(n => SketchNodes.KindOf(n.Operation)!).ToDictionary(g => g.Key, g => g.Count());

    // The model before and after: the import and an Extrude of it (where it has faces to extrude), and the same with the
    // sketch in the import's place, each worked out by the evaluator that caches nothing. Every node's result the same: its
    // kind, its faces, its area, its volume, and where it is (what one has that the other hasn't, by Kerf's Booleans).
    internal static async Task<(Graph Before, Graph After)> SameModel(Graphs.Node import, Graphs.Node sketch)
    {
        var alone = await new Evaluator { Caches = false }.Evaluate(Graph.Of(import), Token);
        var extrude = Graphs.Node.Create("op.extrude", 1, ("profile", Ref(import)), ("distance", Mm(5))).WithName("extruded");
        var before = alone[import.Id] is SketchValue { Sketch: var s } && s.Faces().Count > 0 ? Graph.Of(import, extrude) : Graph.Of(import);
        var after = before.Replace(sketch);
        var was = await new Evaluator { Caches = false }.Evaluate(before, Token);
        var now = await new Evaluator { Caches = false }.Evaluate(after, Token);
        foreach (var node in before.Nodes)
        {
            Same(was[node.Id], now[node.Id], node.Name!);
        }

        return (before, after);
    }

    internal static void Same(Value was, Value now, string what)
    {
        Assert.False(was is ErrorValue, $"{what} failed before: {(was as ErrorValue)?.Message}");
        Assert.False(now is ErrorValue, $"{what} failed after: {(now as ErrorValue)?.Message}");
        Assert.Equal(was.Kind, now.Kind);
        switch (was, now)
        {
            case (SketchValue a, SketchValue b):
                Assert.Equal(a.Sketch.Faces().Count, b.Sketch.Faces().Count);
                Assert.Equal(a.Sketch.Area, b.Sketch.Area, 6);
                if (a.Sketch.Faces().Count > 0)
                {
                    // Their faces alone (a drawing's construction lines are edges of its result; a sketch's aren't).
                    var (x, y) = (new Sketch(a.Sketch.Faces()), new Sketch(b.Sketch.Faces()));
                    var apart = x.Subtract(y).Value.Area + y.Subtract(x).Value.Area;
                    Assert.True(apart <= 1e-6 * Math.Max(1, x.Area), $"{what}: {apart} mm² is in one and not the other");
                }

                break;
            case (PartValue a, PartValue b):
                Assert.Equal(a.Part.Volume, b.Part.Volume, 6);
                Assert.Equal(((Shape)a.Part).Area, ((Shape)b.Part).Area, 6);
                Assert.Equal(a.Part.Faces().Count, b.Part.Faces().Count);
                // Where Kerf can cut one from the other: a drawing's degenerate Bézier (a straight one, its handles on its
                // ends) makes a face Kerf's Booleans can't always cut, and then its sketch's faces, compared above by
                // Boolean, stand for it.
                if (a.Part.Subtract(b.Part).TryGetValue(out var ab) && b.Part.Subtract(a.Part).TryGetValue(out var ba))
                {
                    var off = ab.Volume + ba.Volume;
                    Assert.True(off <= 1e-6 * Math.Max(1, a.Part.Volume), $"{what}: {off} mm³ is in one and not the other");
                }
                break;
        }
    }

    // How far the sketch's first solve moves any point from where its nodes hold it, worked out here, apart from the check.
    private static double FirstSolveMoves(Graphs.Node sketch)
    {
        var (input, problem, _) = SketchInput.Of(sketch);
        Assert.True(input is not null, problem);
        var solved = ConstrainedSketches.Solve(input!, new Dictionary<string, Value>());
        Assert.NotNull(solved.Solution);
        var worst = 0.0;
        foreach (var item in input!.Items.Where(i => i.IsEntity))
        {
            var entity = solved.Solution!.Entities.Single(e => e.Id == item.Id);
            var solvedPoints = SketchGeometry.Points(entity).Select(p => p.At).ToList();
            // A spline's points are its control points; an arc's ends then its centre, as its node holds centre, start, end.
            var held = item.Points.Select(v => new Point2D(v.X, v.Y)).ToList();
            if (item.Kind == "arc")
            {
                held = [held[1], held[2], held[0]];
            }

            for (var i = 0; i < held.Count; i++)
            {
                worst = Math.Max(worst, Math.Sqrt(Math.Pow(held[i].X - solvedPoints[i].X, 2) + Math.Pow(held[i].Y - solvedPoints[i].Y, 2)));
            }
        }

        return worst;
    }

    // ----- What each curve becomes, exactly

    [Fact]
    public void An_arc_too_short_for_Kerf_dropped_as_left_out_is_counted_once_though_the_drawing_is_planned_twice()
    {
        // Make editable plans the drawing, then builds it, which plans again; a tiny arc (radius 1, 10° to 10.00000000001°)
        // read as its chord, too short to keep, was counted on the drawing at each, "2 circles and arcs of no size". Planning
        // tallies its own now, never changing the drawing.
        var square = Lw((0, 0, 0), (10, 0, 0), (10, 10, 0), (0, 10, 0));
        const string tiny = "0\r\nARC\r\n10\r\n50\r\n20\r\n0\r\n40\r\n1\r\n50\r\n10\r\n51\r\n10.00000000001\r\n";
        var import = Import("tiny.dxf", Dxf(square + tiny));
        var made = Made(import);
        Assert.Equal(1, made.LeftOut["circles and arcs of no size"]);
        Assert.Equal(1, Made(import).LeftOut["circles and arcs of no size"]);
    }

    [Fact]
    public async Task A_DXF_outline_of_lines_and_arcs_becomes_lines_and_arcs_joined_and_held_level_and_upright_where_the_file_is()
    {
        // A 40 × 20 plate with corners rounded 5 mm, as a closed LWPOLYLINE with bulges (tan 22.5° for a quarter turn).
        var bulge = Math.Tan(Math.PI / 8);
        var import = Import("plate.dxf", Dxf(Lw((5, 0, 0), (35, 0, bulge), (40, 5, 0), (40, 15, bulge), (35, 20, 0), (5, 20, bulge), (0, 15, 0), (0, 5, bulge))));
        var made = Made(import);
        var kinds = Kinds(made.Sketch);
        Assert.Equal(4, kinds["line"]);
        Assert.Equal(4, kinds["arc"]);
        Assert.Equal(8, kinds["coincident"]);
        Assert.Equal(2, kinds["horizontal"]);
        Assert.Equal(2, kinds["vertical"]);
        Assert.Equal((4, 4, 8, 2, 2), (made.Tally.Lines, made.Tally.Arcs, made.Tally.Coincident, made.Tally.Horizontal, made.Tally.Vertical));
        Assert.Equal(import.Id, made.Sketch.Id);
        Assert.Equal("drawing", made.Sketch.Name);
        Assert.Equal(Flow.Sketch, made.Sketch.Operation);
        Assert.True(made.Tally.Deviation <= EditableDrawing.Exactly, $"{made.Tally.Deviation}");
        Assert.True(FirstSolveMoves(made.Sketch) <= 1e-12);
        var (_, after) = await SameModel(import, made.Sketch);
        // 40 × 20 less the four corners' squares of 5, plus the four quarter discs.
        var area = Assert.IsType<SketchValue>((await new Evaluator { Caches = false }.Evaluate(after, Token))[import.Id]).Sketch.Area;
        Assert.Equal(800 - 100 + (25 * Math.PI), area, 6);
    }

    [Fact]
    public async Task An_SVG_of_Beziers_becomes_splines_of_their_own_points_and_degree()
    {
        var import = Import("blob.svg", Svg("<path d=\"M10 10 C 20 0 40 0 50 10 Q 60 30 50 50 L 10 50 Z\"/>"));
        var made = Made(import);
        var splines = SketchNodes.NodesOf(made.Sketch).Where(n => n.Operation == "geometry.spline").ToList();
        Assert.Equal(2, splines.Count);
        // The cubic's four points and the quadratic's three, as the file gives them (Y up: the file's own coordinates, Y turned over, never moved onto the page).
        var counts = splines.Select(s => ((ListValue)((Literal)s.Arguments["points"]).Value).Items.Count).Order().ToList();
        Assert.Equal([3, 4], counts);
        var cubic = splines.Single(s => ((ListValue)((Literal)s.Arguments["points"]).Value).Items.Count == 4);
        var points = ((ListValue)((Literal)cubic.Arguments["points"]).Value).Items.Cast<VectorValue>().Select(v => (v.X, v.Y)).ToList();
        // Either way along: the drawing's face is run counter-clockwise, so this clockwise path comes the other way.
        (double, double)[] file = [(10.0, -10.0), (20.0, 0.0), (40.0, 0.0), (50.0, -10.0)];
        Assert.True(points.SequenceEqual(file) || points.SequenceEqual(file.Reverse()), string.Join(" ", points));
        Assert.Equal(2, made.Tally.Lines);
        Assert.True(made.Tally.Deviation <= EditableDrawing.Exactly, $"{made.Tally.Deviation}");
        Assert.True(FirstSolveMoves(made.Sketch) <= 1e-12);
        await SameModel(import, made.Sketch);
    }

    [Fact]
    public async Task Circles_ellipses_and_circular_arcs_are_themselves()
    {
        var import = Import("round.svg", Svg(
            "<circle cx=\"20\" cy=\"20\" r=\"5\"/><ellipse cx=\"60\" cy=\"20\" rx=\"10\" ry=\"5\"/>" +
            "<path d=\"M10 60 A 10 10 0 0 1 30 60 Z\"/>"));
        var made = Made(import);
        Assert.Equal((1, 1, 1, 1), (made.Tally.Circles, made.Tally.Ellipses, made.Tally.Arcs, made.Tally.Lines));
        var circle = SketchNodes.NodesOf(made.Sketch).Single(n => n.Operation == "geometry.circle");
        Assert.Equal(5, ((NumberValue)((Literal)circle.Arguments["radius"]).Value).Number, 12);
        var ellipse = SketchNodes.NodesOf(made.Sketch).Single(n => n.Operation == "geometry.ellipse");
        Assert.Equal(5, ((NumberValue)((Literal)ellipse.Arguments["minor"]).Value).Number, 12);
        Assert.True(made.Tally.Deviation <= EditableDrawing.Exactly, $"{made.Tally.Deviation}");
        var (_, after) = await SameModel(import, made.Sketch);
        var area = Assert.IsType<SketchValue>((await new Evaluator { Caches = false }.Evaluate(after, Token))[import.Id]).Sketch.Area;
        Assert.Equal((25 * Math.PI) + (50 * Math.PI) + (50 * Math.PI), area, 6);
    }

    [Fact]
    public async Task A_DXF_spline_with_even_knots_is_one_spline_of_its_points_and_one_with_uneven_knots_its_spans()
    {
        // Open curves only: a path, as the drawing has it.
        (double, double)[] six = [(0, 0), (10, 20), (20, -10), (30, 20), (40, -10), (50, 0)];
        var even = Spline(3, [0, 0, 0, 0, 1, 2, 3, 3, 3, 3], six);
        var uneven = Spline(3, [0, 0, 0, 0, 0.5, 2.5, 3, 3, 3, 3], [.. six.Select(p => (p.Item1, p.Item2 + 50))]);
        var import = Import("splines.dxf", Dxf(even + uneven));
        var made = Made(import);
        var lists = SketchNodes.NodesOf(made.Sketch).Where(n => n.Operation == "geometry.spline")
                               .Select(s => ((ListValue)((Literal)s.Arguments["points"]).Value).Items.Count).Order().ToList();
        // The even one whole (6 points); the uneven one cut at its two inner knots into three cubic Béziers.
        Assert.Equal([4, 4, 4, 6], lists);
        Assert.Equal(2, made.Tally.Coincident);
        Assert.True(made.Tally.Deviation <= EditableDrawing.Exactly, $"{made.Tally.Deviation}");
        await SameModel(import, made.Sketch);
    }

    [Fact]
    public void A_DXF_spline_of_degree_one_is_lines_and_a_quadratic_of_many_points_is_quadratic_spans()
    {
        var polyline = Spline(1, [0, 0, 1, 2, 3, 3], [(0, 0), (10, 0), (10, 10), (0, 10)]);
        var quadratic = Spline(2, [0, 0, 0, 1, 2, 3, 3, 3], [(0, 30), (10, 40), (20, 30), (30, 40), (40, 30)]);
        var made = Made(Import("two.dxf", Dxf(polyline + quadratic)));
        // Its three legs, the first and last level, the middle upright, each a line exactly.
        Assert.Equal(3, made.Tally.Lines);
        Assert.Equal(2, made.Tally.Horizontal);
        Assert.Equal(1, made.Tally.Vertical);
        var lists = SketchNodes.NodesOf(made.Sketch).Where(n => n.Operation == "geometry.spline")
                               .Select(s => ((ListValue)((Literal)s.Arguments["points"]).Value).Items.Count).ToList();
        Assert.Equal([3, 3, 3], lists);
        Assert.True(made.Tally.Deviation <= EditableDrawing.Exactly, $"{made.Tally.Deviation}");
    }

    [Theory]
    [InlineData("M10 10 H 30 V 30 H 10 Z")]
    [InlineData("M10 10 V 30 H 30 V 10 Z")]
    public async Task A_drawings_face_faces_up_whichever_way_its_path_runs_so_an_extrusion_goes_above_the_plane(string path)
    {
        // Found by Make editable: a path drawn one way round made a face facing down, extruded below the plane, where the
        // sketch of the same curves faces up. Both ways round, with a hole the other way, now face up.
        var import = Import("square.svg", Svg($"<path d=\"{path} M 15 15 H 25 V 25 H 15 Z\" fill-rule=\"evenodd\"/>"));
        var extrude = Graphs.Node.Create("op.extrude", 1, ("profile", Ref(import)), ("distance", Mm(5)));
        var results = await new Evaluator { Caches = false }.Evaluate(Graph.Of(import, extrude), Token);
        var part = Assert.IsType<PartValue>(results[extrude.Id]).Part;
        Assert.Equal((400 - 100) * 5, part.Volume, 6);
        var box = ((Shape)part).Bounds().Value;
        Assert.Equal(0, box.Minimum.Z, 9);
        Assert.Equal(5, box.Maximum.Z, 9);
    }

    // ----- Never approximated: refused, naming the curve

    [Fact]
    public void An_elliptical_arc_is_refused_by_name_and_place_never_approximated()
    {
        var refused = Refused(Import("oval.svg", Svg("<path d=\"M10 50 A 20 10 0 0 1 50 50 Z\"/>")), EditableDrawing.InexactCode);
        Assert.Contains("an elliptical arc", refused.Message, StringComparison.Ordinal);
        Assert.Contains("from (", refused.Message, StringComparison.Ordinal);
        Assert.Contains("doesn't approximate", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_rational_spline_and_one_of_degree_four_are_refused_naming_why()
    {
        var rational = Spline(2, [0, 0, 0, 1, 1, 1], [(0, 0), (10, 10), (20, 0)], [1, 2, 1]);
        Assert.Contains("rational", Refused(Import("r.dxf", Dxf(rational)), EditableDrawing.InexactCode).Message, StringComparison.Ordinal);
        var quartic = Spline(4, [0, 0, 0, 0, 0, 1, 1, 1, 1, 1], [(0, 0), (10, 10), (20, 0), (30, 10), (40, 0)]);
        Assert.Contains("degree 4", Refused(Import("q.dxf", Dxf(quartic)), EditableDrawing.InexactCode).Message, StringComparison.Ordinal);
    }

    // ----- Faces with holes, letters with counters, fills united: by the sketch's Every closed path

    private static double AreaOf(Value value) => Assert.IsType<SketchValue>(value).Sketch.Area;

    [Fact]
    public async Task A_plate_with_holes_is_a_sketch_whose_faces_nest_so_the_holes_stay_holes()
    {
        // A 40 mm square with a 5 mm hole and a 10 × 10 square hole holding a 4 mm island: 1600 − 25π − 100 + 16.
        var import = Import("plate.dxf", Dxf(Lw((0, 0, 0), (40, 0, 0), (40, 40, 0), (0, 40, 0)) + "0\r\nCIRCLE\r\n10\r\n10\r\n20\r\n10\r\n40\r\n5\r\n" +
                                            Lw((20, 20, 0), (30, 20, 0), (30, 30, 0), (20, 30, 0)) + Lw((23, 23, 0), (27, 23, 0), (27, 27, 0), (23, 27, 0))));
        var made = Made(import);
        Assert.Equal(SketchNodes.ClosedPaths, ((ChoiceValue)((Literal)made.Sketch.Arguments[SketchNodes.FacesFrom]).Value).Choice);
        Assert.Equal((12, 1, 0), (made.Tally.Lines, made.Tally.Circles, made.Tally.Outlined));
        var (_, after) = await SameModel(import, made.Sketch);
        var value = (await new Evaluator { Caches = false }.Evaluate(after, Token))[import.Id];
        Assert.Equal(1600 - (25 * Math.PI) - 100 + 16, AreaOf(value), 6);
        Assert.Equal(2, Assert.IsType<SketchValue>(value).Sketch.Faces().Count);
    }

    [Fact]
    public async Task A_letter_with_a_counter_keeps_its_counter()
    {
        // An O filled by the nonzero rule, its inside drawn the other way round: a ring.
        var import = Import("o.svg", Svg("<path d=\"M 10 10 H 40 V 50 H 10 Z M 20 20 V 40 H 30 V 20 Z\"/>"));
        var made = Made(import);
        await SameModel(import, made.Sketch);
        Assert.Equal(1200 - 200, AreaOf((await new Evaluator { Caches = false }.Evaluate(Graph.Of(made.Sketch), Token))[made.Sketch.Id]), 6);
    }

    [Fact]
    public async Task Filled_shapes_the_drawing_unites_are_one_face_taken_by_its_outline()
    {
        // Two 20 mm squares overlapping by a 10 mm square: one face of 700 mm², its outline the pieces of both that bound it.
        var import = Import("two.svg", Svg("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/><rect x=\"20\" y=\"20\" width=\"20\" height=\"20\"/>"));
        var made = Made(import);
        Assert.Equal(1, made.Tally.Outlined);
        Assert.Equal(8, made.Tally.Lines);
        await SameModel(import, made.Sketch);
        var value = Assert.IsType<SketchValue>((await new Evaluator { Caches = false }.Evaluate(Graph.Of(made.Sketch), Token))[made.Sketch.Id]);
        Assert.Single(value.Sketch.Faces());
        Assert.Equal(700, value.Sketch.Area, 6);
    }

    [Fact]
    public void A_star_whose_points_meet_only_at_corners_is_refused_saying_why_neither_Faces_from_holds_it()
    {
        // A five-pointed star by the even-odd rule: its points, not its middle. Its points meet only at corners, so by Every
        // closed path its outline branches there, and by Every region its middle would be a face.
        var refused = Refused(Import("star.svg", Svg("<path d=\"M 50 10 L 74 84 L 11 38 L 89 38 L 26 84 Z\" fill-rule=\"evenodd\"/>")), EditableDrawing.FacesCode);
        // Said plainly first (the review), with how each Faces from fails as the detail.
        Assert.Contains("round a middle left unpainted", refused.Message, StringComparison.Ordinal);
        Assert.Contains("A sketch can't hold that.", refused.Message, StringComparison.Ordinal);
        Assert.Contains("By Every closed path, Every closed path needs each curve's end to meet exactly one other", refused.Detail, StringComparison.Ordinal);
        Assert.Contains("By Every region, it would have 6 faces where the drawing has 5", refused.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_filled_circle_with_a_bite_kept_by_its_fill_rule_is_its_outline()
    {
        // Two circles in one even-odd path: each crescent is painted, the lens not; each crescent its outline, by Every
        // closed path: the lens is a hole inside neither crescent's... no: each crescent alone, and they meet at corners.
        var import = Import("moon.svg", Svg("<path fill-rule=\"evenodd\" d=\"M 10 30 A 10 10 0 1 1 30 30 A 10 10 0 1 1 10 30 Z M 20 30 A 10 10 0 1 1 40 30 A 10 10 0 1 1 20 30 Z\"/>"));
        var (made, refused) = EditableDrawing.Of(import, Token);
        if (made is not null)
        {
            await SameModel(import, made.Sketch);
        }
        else
        {
            Assert.Equal(EditableDrawing.FacesCode, refused!.Code);
        }
    }

    [Fact]
    public async Task A_sketch_by_its_closed_paths_exports_as_SVG_and_DXF_and_reads_back_as_the_same_plate()
    {
        // Made editable from the plate with its holes, its faces exported as outlines, and those imported again.
        var import = Import("plate.dxf", Dxf(Lw((0, 0, 0), (40, 0, 0), (40, 40, 0), (0, 40, 0)) + "0\r\nCIRCLE\r\n10\r\n10\r\n20\r\n10\r\n40\r\n5\r\n"));
        var made = Made(import);
        var sketch = Assert.IsType<SketchValue>((await new Evaluator { Caches = false }.Evaluate(Graph.Of(made.Sketch), Token))[made.Sketch.Id]).Sketch;
        var outline = Outlines.Of(sketch, Frame3D.XY, "plate", ExportSettings.Default);
        foreach (var (name, bytes) in new[] { ("again.svg", Outlines.Svg(outline)), ("again.dxf", Outlines.Dxf(outline, ExportSettings.Default, Token).Data) })
        {
            var again = Graphs.Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Literal(ImportFiles.Embedded(name, bytes))));
            var read = Assert.IsType<SketchValue>((await new Evaluator { Caches = false }.Evaluate(Graph.Of(again), Token))[again.Id]).Sketch;
            Assert.Single(read.Faces());
            Assert.Equal(1600 - (25 * Math.PI), read.Area, 6);
        }
    }

    // ----- A sketch drawn by hand takes Faces from too

    [Fact]
    public async Task By_its_closed_paths_two_squares_drawn_side_by_side_branch_and_by_every_region_are_two_faces()
    {
        // Each square its own four lines, the middle side drawn twice: four ends meet at each end of it, so Every closed
        // path can't say which side is inside (the review: a side drawn twice came apart when one copy was dragged).
        static IEnumerable<string> Square(string n, int x) =>
        [
            $"line {n}1 ({x}, 0) ({x + 20}, 0)", $"line {n}2 ({x + 20}, 0) ({x + 20}, 20)", $"line {n}3 ({x + 20}, 20) ({x}, 20)", $"line {n}4 ({x}, 20) ({x}, 0)",
            $"coincident {n}1.end {n}2.start", $"coincident {n}2.end {n}3.start", $"coincident {n}3.end {n}4.start", $"coincident {n}4.end {n}1.start",
        ];
        var regions = SketchNodes.Create(string.Join('\n', Square("a", 0).Concat(Square("b", 20))));
        var sketch = regions.WithArgument(SketchNodes.FacesFrom, new Literal(new ChoiceValue(SketchNodes.ClosedPaths)));
        var refused = Assert.IsType<ErrorValue>((await new Evaluator { Caches = false }.Evaluate(Graph.Of(sketch), Token))[sketch.Id]);
        Assert.Equal(SketchFaces.Branches, refused.Code);
        Assert.Contains("4 ends meet at (20, 0)", refused.Message, StringComparison.Ordinal);
        var value = Assert.IsType<SketchValue>((await new Evaluator { Caches = false }.Evaluate(Graph.Of(regions), Token))[regions.Id]);
        Assert.Equal(2, value.Sketch.Faces().Count);
        Assert.Equal(800, value.Sketch.Area, 6);
    }

    [Theory]
    [InlineData(null, 2, 800)]
    [InlineData("regions", 2, 800)]
    [InlineData("paths", 1, 800 - 100)]
    public async Task A_sketchs_Faces_from_says_whether_a_circle_inside_a_rectangle_is_a_disc_or_a_hole(string? faces, int count, double area)
    {
        var square = Math.Sqrt(100 / Math.PI);
        var sketch = SketchNodes.Create(string.Join('\n',
            "line bottom (0, 0) (40, 0)", "line right (40, 0) (40, 20)", "line top (40, 20) (0, 20)", "line left (0, 20) (0, 0)",
            "coincident bottom.end right.start", "coincident right.end top.start", "coincident top.end left.start", "coincident left.end bottom.start",
            $"circle hole (20, 10) {square.ToString("R", CultureInfo.InvariantCulture)}"));
        if (faces is not null)
        {
            sketch = sketch.WithArgument(SketchNodes.FacesFrom, new Literal(new ChoiceValue(faces)));
        }

        var extrude = Graphs.Node.Create("op.extrude", 1, ("profile", Ref(sketch)), ("distance", Mm(5)));
        var graph = Graph.Of(sketch, extrude);
        var results = await new Evaluator { Caches = false }.Evaluate(graph, Token);
        var value = Assert.IsType<SketchValue>(results[sketch.Id]);
        Assert.Equal(count, value.Sketch.Faces().Count);
        Assert.Equal(faces == "paths" ? area : 800, value.Sketch.Area, 6);
        Assert.Equal(area * 5, Assert.IsType<PartValue>(results[extrude.Id]).Part.Volume, 5);

        // The file keeps it, and the exported C# gives the same.
        var read = GraphFile.Read(GraphFile.Write(graph));
        Assert.Equal(faces == "paths", SketchNodes.EveryClosedPath(read.Nodes[0]));
        var code = CSharpExport.Export(graph, out _, results: results);
        Assert.Equal(faces == "paths", code.Contains("SketchFaces.Nested(", StringComparison.Ordinal));
        var built = ExportSweep.Build([code]);
        Assert.True(ExportSweep.Same(ExportSweep.Expected(graph, results), built[0], out var why, ExportSweep.Warned(results)), why);
    }

    [Fact]
    public void An_open_curve_that_would_divide_a_face_in_a_sketch_is_refused()
    {
        // A square and a line right across it: the drawing's face is the square, a sketch's regions its two halves.
        var refused = Refused(Import("cut.dxf", Dxf(Lw((0, 0, 0), (20, 0, 0), (20, 20, 0), (0, 20, 0)) + Line((-5, 10), (25, 10)))), EditableDrawing.FacesCode);
        Assert.Contains("2 faces where the drawing has 1", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Open_curves_alone_stay_a_path_as_the_drawing_has_them()
    {
        // A # of four lines: no face in the drawing, and none in a sketch, whose curves enclose nothing as none is joined.
        var hash = Line((10, 0), (10, 40)) + Line((30, 0), (30, 40)) + Line((0, 10), (40, 10)) + Line((0, 30), (40, 30));
        var made = Made(Import("hash.dxf", Dxf(hash)));
        Assert.Equal((4, 0, 2, 2), (made.Tally.Lines, made.Tally.Coincident, made.Tally.Horizontal, made.Tally.Vertical));
    }

    [Fact]
    public void Past_the_bound_it_is_refused_with_the_count_before_anything_is_solved()
    {
        var lines = string.Concat(Enumerable.Range(0, EditableDrawing.MaxCurves + 1).Select(i => Line((i * 3, 0), (i * 3 + 1, 1))));
        var refused = Refused(Import("many.dxf", Dxf(lines)), EditableDrawing.TooLargeCode);
        Assert.Contains("2,001 curves", refused.Message, StringComparison.Ordinal);
        Assert.Contains("2,000", refused.Message, StringComparison.Ordinal);
    }

    // ----- Constraints, conservatively

    [Fact]
    public void Only_what_is_exact_in_the_file_is_held_level_or_upright()
    {
        // A triangle: one side exactly level, one a billionth off upright, one at a slant.
        var made = Made(Import("t.dxf", Dxf(Line((0, 0), (30, 0)) + Line((30, 0), (30.000000001, 20)) + Line((30.000000001, 20), (0, 0)))));
        Assert.Equal(1, made.Tally.Horizontal);
        Assert.Equal(0, made.Tally.Vertical);
        Assert.Equal(3, made.Tally.Coincident);
        Assert.Equal(1, Kinds(made.Sketch)["horizontal"]);
        Assert.False(Kinds(made.Sketch).ContainsKey("vertical"));
        Assert.Equal(0, FirstSolveMoves(made.Sketch));
    }

    [Fact]
    public void Ends_a_hair_apart_in_the_file_are_made_one_point_and_the_first_solve_moves_nothing_further()
    {
        // A square whose corners miss by 4e-7 mm (within the importer's own joining, 1e-6): joined, one point each.
        const double e = 4e-7;
        var square = Line((0, 0), (20, 0)) + Line((20 + e, 0), (20, 20)) + Line((20, 20 + e), (0, 20)) + Line((0, 20 - e), (0, e));
        var made = Made(Import("square.dxf", Dxf(square)));
        Assert.Equal(4, made.Tally.Coincident);
        Assert.True(made.Tally.Moved <= DrawingSketch.Closes, $"{made.Tally.Moved}");
        Assert.True(FirstSolveMoves(made.Sketch) <= DrawingSketch.Closes);
    }

    [Fact]
    public void Shapes_whose_ends_meet_are_joined_there_and_no_point_is_held_twice()
    {
        // Two triangles sharing a corner, and three open lines meeting at one point: each meeting a chain of joins.
        var made = Made(Import("meet.dxf", Dxf(
            Line((0, 0), (10, 0)) + Line((10, 0), (5, 8)) + Line((5, 8), (0, 0)) +
            Line((10, 0), (20, 0)) + Line((20, 0), (15, 8)) + Line((15, 8), (10, 0)) +
            Line((50, 0), (60, 0)) + Line((50, 0), (50, 10)) + Line((50, 0), (40, -5)))));
        // Triangles: 3 corners each, the shared corner of four ends taking three joins; the fan's point of three ends, two.
        Assert.Equal(2 + 2 + 3 + 2, made.Tally.Coincident);
    }

    [Fact]
    public async Task A_stroke_only_outline_beside_a_filled_shape_stays_construction()
    {
        var import = Import("engraving.svg", Svg("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/><circle cx=\"20\" cy=\"20\" r=\"18\" fill=\"none\" stroke=\"black\"/>"));
        var made = Made(import);
        Assert.Equal(1, made.Tally.Construction);
        var circle = SketchNodes.NodesOf(made.Sketch).Single(n => n.Operation == "geometry.circle");
        Assert.Equal(new BooleanValue(true), ((Literal)circle.Arguments["construction"]).Value);
        await SameModel(import, made.Sketch);
    }

    [Fact]
    public void Its_plane_and_suppression_are_the_imports()
    {
        var import = Import("square.dxf", Dxf(Lw((0, 0, 0), (10, 0, 0), (10, 10, 0), (0, 10, 0)))).WithArgument("plane", PlaneOf("XZ", 5));
        var made = Made(import);
        Assert.Equal(import.Arguments["plane"], made.Sketch.Arguments["plane"]);
        // Its plane, and its Faces from: nothing of the import's (its file, Unit, the import's own Faces from) goes with it.
        Assert.Equal(["faces", "plane"], made.Sketch.Arguments.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_file_that_isnt_read_is_refused_by_the_files_own_words()
    {
        var file = ImportFiles.Embedded("x.dxf", Encoding.UTF8.GetBytes(Dxf(Line((0, 0), (1, 1))))) with { Embedded = null, Path = "x.dxf", Read = null };
        var import = Graphs.Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Literal(file)));
        var (made, refused) = EditableDrawing.Of(import, Token);
        Assert.Null(made);
        Assert.Equal("swarf.import-file-not-read", refused!.Code);
    }

    // ----- The model the same, and the exported C# the same result

    /// <summary>Drawings that are made editable, each in its own words: the sweep's fixtures beside the kept files.</summary>
    internal static IReadOnlyList<(string Name, string Text)> Fixtures()
    {
        var bulge = Math.Tan(Math.PI / 8);
        return
        [
            ("plate.dxf", Dxf(Lw((5, 0, 0), (35, 0, bulge), (40, 5, 0), (40, 15, bulge), (35, 20, 0), (5, 20, bulge), (0, 15, 0), (0, 5, bulge)))),
            ("blob.svg", Svg("<path d=\"M10 10 C 20 0 40 0 50 10 Q 60 30 50 50 L 10 50 Z\"/>")),
            ("round.svg", Svg("<circle cx=\"20\" cy=\"20\" r=\"5\"/><ellipse cx=\"60\" cy=\"20\" rx=\"10\" ry=\"5\" transform=\"rotate(30 60 20)\"/><path d=\"M10 60 A 10 10 0 0 1 30 60 Z\"/>")),
            ("arch.dxf", Dxf(Spline(3, [0, 0, 0, 0, 0.5, 2.5, 3, 3, 3, 3], [(0, 0), (10, 20), (20, 30), (30, 30), (40, 20), (50, 0)]) + Line((50, 0), (0, 0)))),
            ("letters.svg", Svg("<path d=\"M10 10 L 20 10 L 15 30 Z M 30 10 C 30 30 50 30 50 10 Z\" fill-rule=\"evenodd\"/>")),
            ("path.svg", Svg("<path d=\"M 0 50 Q 25 0 50 50 T 100 50\" fill=\"none\" stroke=\"black\"/>")),
            ("engraving.svg", Svg("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/><circle cx=\"20\" cy=\"20\" r=\"18\" fill=\"none\" stroke=\"black\"/>")),
            ("holes.dxf", Dxf(Lw((0, 0, 0), (40, 0, 0), (40, 40, 0), (0, 40, 0)) + "0\r\nCIRCLE\r\n10\r\n10\r\n20\r\n10\r\n40\r\n5\r\n" +
                              Lw((20, 20, 0), (30, 20, 0), (30, 30, 0), (20, 30, 0)) + Lw((23, 23, 0), (27, 23, 0), (27, 27, 0), (23, 27, 0)))),
            ("o.svg", Svg("<path d=\"M 10 10 H 40 V 50 H 10 Z M 20 20 V 40 H 30 V 20 Z\"/>")),
            ("united.svg", Svg("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/><circle cx=\"30\" cy=\"30\" r=\"8\"/>")),
        ];
    }

    [Fact]
    public async Task Every_fixture_gives_the_same_model_and_its_exported_CSharp_the_same_result()
    {
        var programs = new List<(string Name, string Code, Value? Expected, IReadOnlySet<string> Warned)>();
        foreach (var (name, text) in Fixtures())
        {
            var import = Import(name, text);
            var made = Made(import);
            var (_, after) = await SameModel(import, made.Sketch);
            var results = await new Evaluator().Evaluate(after, Token);
            programs.Add((name, CSharpExport.Export(after, out _, results: results), ExportSweep.Expected(after, results), ExportSweep.Warned(results)));
        }

        var built = ExportSweep.Build([.. programs.Select(p => p.Code)]);
        for (var i = 0; i < programs.Count; i++)
        {
            Assert.True(ExportSweep.Same(programs[i].Expected, built[i], out var why, programs[i].Warned), $"{programs[i].Name}: {why}");
        }
    }

    [Fact]
    public async Task Every_kept_import_of_a_drawing_is_made_editable_with_the_same_model()
    {
        var root = ExportSweep.Root();
        var seen = 0;
        foreach (var file in ExportSweep.KeptFiles(root).Where(f => f.StartsWith("imports/", StringComparison.Ordinal)))
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token));
            foreach (var import in graph.Nodes.Where(n => n.Operation == BuiltIn.ImportDrawingId))
            {
                seen++;
                var (made, refused) = EditableDrawing.Of(import, Token);
                Assert.True(made is not null, $"{file}: {refused?.Message}");
                var after = graph.Replace(made!.Sketch);
                var was = await new Evaluator { Caches = false }.Evaluate(graph, Token);
                var now = await new Evaluator { Caches = false }.Evaluate(after, Token);
                foreach (var node in graph.Nodes)
                {
                    Same(was[node.Id], now[node.Id], $"{file}: {node.Name}");
                }
            }
        }

        Assert.True(seen >= 3, $"Only {seen} drawings were found among the kept imports.");
    }
}
