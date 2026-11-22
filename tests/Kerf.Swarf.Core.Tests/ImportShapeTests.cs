using System.Globalization;
using System.Text;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The review's faults, each a figure worked by hand: what a drawing paints and what a cutter reads, closing edges,
/// DXF's world and object coordinates, a mesh's crossings at whole numbers, and the bounds that keep reading short and
/// stoppable.
/// </summary>
public sealed class ImportShapeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<Value> Svg(string body, string size = "width=\"100mm\" height=\"100mm\" viewBox=\"0 0 100 100\"") =>
        await ImportTests.Imported(BuiltIn.ImportDrawingId, "t.svg", Encoding.UTF8.GetBytes($"<svg xmlns=\"http://www.w3.org/2000/svg\" {size}>{body}</svg>"));

    private static async Task<SketchValue> SvgSketch(string body) => Assert.IsType<SketchValue>(await Svg(body));

    private static string Dxf(string entities, int units = 4) =>
        $"0\r\nSECTION\r\n2\r\nHEADER\r\n9\r\n$INSUNITS\r\n70\r\n{units}\r\n0\r\nENDSEC\r\n0\r\nSECTION\r\n2\r\nENTITIES\r\n{entities}0\r\nENDSEC\r\n0\r\nEOF\r\n";

    private static async Task<Value> DxfValue(string entities, int units = 4) =>
        await ImportTests.Imported(BuiltIn.ImportDrawingId, "t.dxf", Encoding.ASCII.GetBytes(Dxf(entities, units)));

    // ----- C1. Closing edges

    [Fact]
    public async Task A_polygon_keeps_its_last_corner_and_gets_its_closing_edge()
    {
        var l = await SvgSketch("<polygon points=\"0,0 10,0 10,2 2,2 2,10 0,10\"/>");
        Assert.Equal(36, l.Sketch.Area, 9);
        Assert.Equal(6, l.Sketch.Edges().Count);
        var triangle = await SvgSketch("<polygon points=\"0,0 10,0 0,10\"/>");
        Assert.Equal(50, triangle.Sketch.Area, 9);
        Assert.Equal(3, triangle.Sketch.Edges().Count);
        // A last point that repeats the first adds no edge of no length.
        var repeated = await SvgSketch("<polygon points=\"0,0 10,0 0,10 0,0\"/>");
        Assert.Equal(3, repeated.Sketch.Edges().Count);
        Assert.Equal(50, repeated.Sketch.Area, 9);
    }

    [Fact]
    public async Task Z_closes_a_path_a_rect_is_closed_and_a_polyline_is_not()
    {
        Assert.Equal(50, (await SvgSketch("<path d=\"M0 0 L10 0 L0 10 Z\"/>")).Sketch.Area, 9);
        Assert.Equal(4, (await SvgSketch("<rect x=\"1\" y=\"1\" width=\"4\" height=\"1\"/>")).Sketch.Area, 9);
        var polyline = await SvgSketch("<polyline points=\"0,0 10,0 0,10\" fill=\"none\" stroke=\"black\"/>");
        Assert.Empty(polyline.Sketch.Faces());
        Assert.Equal(2, polyline.Sketch.Edges().Count);
    }

    [Fact]
    public async Task An_LWPOLYLINE_closes_by_its_flag_only()
    {
        const string open = "0\r\nLWPOLYLINE\r\n90\r\n3\r\n70\r\n0\r\n10\r\n0\r\n20\r\n0\r\n10\r\n10\r\n20\r\n0\r\n10\r\n0\r\n20\r\n10\r\n";
        var drawn = Assert.IsType<SketchValue>(await DxfValue(open));
        Assert.Empty(drawn.Sketch.Faces());
        var closed = Assert.IsType<SketchValue>(await DxfValue(open.Replace("70\r\n0\r\n", "70\r\n1\r\n", StringComparison.Ordinal)));
        Assert.Equal(50, closed.Sketch.Area, 9);
        Assert.Equal(3, closed.Sketch.Edges().Count);
    }

    // ----- C2. DXF's world and object coordinates

    [Fact]
    public async Task A_LINE_is_in_world_coordinates_and_never_mirrored_by_its_extrusion()
    {
        var line = Assert.IsType<SketchValue>(await DxfValue("0\r\nLINE\r\n10\r\n0\r\n20\r\n0\r\n11\r\n10\r\n21\r\n0\r\n230\r\n-1\r\n"));
        var b = ((Shape)line.Sketch).Bounds();
        Assert.Equal((0, 10), (Math.Round(b.Min.X, 9), Math.Round(b.Max.X, 9)));
    }

    [Fact]
    public async Task A_D_of_a_LINE_and_an_ARC_seen_from_behind_is_one_face_of_its_true_area()
    {
        // The arc, in object coordinates with extrusion −Z: centre (0, 5), radius 5, from −90° to 90° in its own frame,
        // which seen from +Z is mirrored in X: the half circle to the left of x = 0, from (0, 0) to (0, 10). The line, in
        // world coordinates, from (0, 0) to (0, 10). Area: half of π·25 = 39.27 mm².
        var entities = "0\r\nLINE\r\n10\r\n0\r\n20\r\n0\r\n11\r\n0\r\n21\r\n10\r\n230\r\n-1\r\n" +
                       "0\r\nARC\r\n10\r\n0\r\n20\r\n5\r\n40\r\n5\r\n50\r\n-90\r\n51\r\n90\r\n230\r\n-1\r\n";
        var d = Assert.IsType<SketchValue>(await DxfValue(entities));
        Assert.Equal(12.5 * Math.PI, d.Sketch.Area, 6);
        Assert.Single(d.Sketch.Faces());
        Assert.True(((Shape)d.Sketch).Bounds().Max.X <= 1e-9);
    }

    [Fact]
    public async Task An_ELLIPSE_is_in_world_coordinates_too()
    {
        var e = Assert.IsType<SketchValue>(await DxfValue("0\r\nELLIPSE\r\n10\r\n20\r\n20\r\n0\r\n11\r\n6\r\n21\r\n0\r\n40\r\n0.5\r\n41\r\n0\r\n42\r\n6.283185307179586\r\n230\r\n-1\r\n"));
        Assert.Equal(20, ((Shape)e.Sketch).Bounds().Center().X, 6);
    }

    [Fact]
    public async Task A_tilted_extrusion_is_left_out_and_said()
    {
        var tilted = await DxfValue("0\r\nCIRCLE\r\n10\r\n0\r\n20\r\n0\r\n40\r\n5\r\n210\r\n0.6\r\n220\r\n0\r\n230\r\n0.8\r\n" +
                                    "0\r\nCIRCLE\r\n10\r\n20\r\n20\r\n0\r\n40\r\n1\r\n");
        var sketch = Assert.IsType<SketchValue>(tilted);
        Assert.Equal(Math.PI, sketch.Sketch.Area, 6);
        Assert.Contains(sketch.Warnings, w => w.Message.Contains("not in the drawing's plane", StringComparison.Ordinal));
    }

    // ----- C3. What an SVG paints, what a cutter reads

    [Fact]
    public async Task Two_filled_rectangles_that_overlap_are_their_union()
    {
        var both = await SvgSketch("<rect x=\"0\" y=\"0\" width=\"20\" height=\"10\"/><rect x=\"15\" y=\"2\" width=\"10\" height=\"6\"/>");
        Assert.Equal(200 + 60 - 30, both.Sketch.Area, 6);
        Assert.Single(both.Sketch.Faces());
    }

    [Fact]
    public async Task Nonzero_is_SVGs_default_and_evenodd_is_read_where_it_is_said()
    {
        // An outer square 20 and an inner square 10, drawn the same way round: nonzero paints both, 400 mm².
        const string same = "M0 0 H20 V20 H0 Z M5 5 H15 V15 H5 Z";
        Assert.Equal(400, (await SvgSketch($"<path d=\"{same}\"/>")).Sketch.Area, 6);
        Assert.Equal(300, (await SvgSketch($"<path d=\"{same}\" fill-rule=\"evenodd\"/>")).Sketch.Area, 6);
        Assert.Equal(300, (await SvgSketch($"<path d=\"{same}\" style=\"fill-rule:evenodd\"/>")).Sketch.Area, 6);
        // Drawn the other way round, the inner square is a hole under either rule.
        Assert.Equal(300, (await SvgSketch("<path d=\"M0 0 H20 V20 H0 Z M5 5 V15 H15 V5 Z\"/>")).Sketch.Area, 6);
    }

    [Fact]
    public async Task A_filled_circle_inside_another_is_a_disc()
    {
        var disc = await SvgSketch("<circle cx=\"50\" cy=\"50\" r=\"10\"/><circle cx=\"50\" cy=\"50\" r=\"5\"/>");
        Assert.Equal(100 * Math.PI, disc.Sketch.Area, 6);
    }

    [Fact]
    public async Task A_self_crossing_filled_path_is_resolved_by_its_fill_rule()
    {
        // A five-pointed star drawn as one path: nonzero fills its middle, evenodd leaves the pentagon in it empty.
        var star = "M50,10 L61.8,46.2 L23.5,23.8 L76.5,23.8 L38.2,46.2 Z";
        var nonzero = await SvgSketch($"<path d=\"{star}\"/>");
        var evenodd = await SvgSketch($"<path d=\"{star}\" fill-rule=\"evenodd\"/>");
        Assert.True(nonzero.Sketch.Area > evenodd.Sketch.Area + 1);
        Assert.NotEmpty(evenodd.Sketch.Faces());
    }

    [Fact]
    public async Task Outlines_only_nest_even_odd_as_a_cutter_reads_them_and_overlaps_are_said()
    {
        var nested = await SvgSketch("<g fill=\"none\" stroke=\"black\" stroke-width=\"0.05\"><circle cx=\"50\" cy=\"50\" r=\"10\"/><circle cx=\"50\" cy=\"50\" r=\"5\"/></g>");
        Assert.Equal(75 * Math.PI, nested.Sketch.Area, 6);
        var crossing = Assert.IsType<SketchValue>(await DxfValue(
            "0\r\nLWPOLYLINE\r\n90\r\n4\r\n70\r\n1\r\n10\r\n0\r\n20\r\n0\r\n10\r\n20\r\n20\r\n0\r\n10\r\n20\r\n20\r\n10\r\n10\r\n0\r\n20\r\n10\r\n" +
            "0\r\nLWPOLYLINE\r\n90\r\n4\r\n70\r\n1\r\n10\r\n15\r\n20\r\n2\r\n10\r\n25\r\n20\r\n2\r\n10\r\n25\r\n20\r\n8\r\n10\r\n15\r\n20\r\n8\r\n"));
        Assert.Contains(crossing.Warnings, w => w.Code == "swarf.import-drawing-loops-cross");
        // Cut where they cross (the third review: never two faces stacked): the 20 × 10 less the overlap, the overlap, and the
        // 10 × 6 less it; together their union, 200 + 60 − 30.
        Assert.Equal(3, crossing.Sketch.Faces().Count);
        Assert.Equal(230, crossing.Sketch.Area, 6);
    }

    // ----- C4. A mesh crossing itself at whole numbers

    /// <summary>A box's 12 triangles, from (x0, y0, z0) to (x1, y1, z1), wound out, as node numbers from <paramref name="at"/>.</summary>
    private static (double[] Nodes, int[] Corners) Box(double x0, double y0, double z0, double x1, double y1, double z1, int at)
    {
        double[] nodes = [x0, y0, z0, x1, y0, z0, x1, y1, z0, x0, y1, z0, x0, y0, z1, x1, y0, z1, x1, y1, z1, x0, y1, z1];
        int[][] quads = [[0, 3, 2, 1], [4, 5, 6, 7], [0, 1, 5, 4], [2, 3, 7, 6], [1, 2, 6, 5], [3, 0, 4, 7]];
        return (nodes, [.. quads.SelectMany(q => new[] { q[0], q[1], q[2], q[0], q[2], q[3] }).Select(c => c + at)]);
    }

    private static MeshHealth Health(params (double[] Nodes, int[] Corners)[] parts) =>
        MeshHealth.Of(new Triangles([.. parts.SelectMany(p => p.Nodes)], [.. parts.SelectMany(p => p.Corners)]), "mm", Token);

    [Fact]
    public void Two_boxes_through_each_other_at_whole_numbers_cross_and_aren_t_sound()
    {
        var health = Health(Box(0, 0, 0, 10, 10, 10, 0), Box(5, 5, 5, 15, 15, 15, 8));
        Assert.True(health.Crossings > 0);
        Assert.False(health.Sound);
        Assert.Equal(2, health.Pieces);
    }

    [Fact]
    public void Touching_boxes_and_a_box_beside_another_are_not_crossings()
    {
        // Face to face (sharing the plane x = 10, no corner shared), and apart.
        Assert.Equal(0, Health(Box(0, 0, 0, 10, 10, 10, 0), Box(10, 2, 2, 20, 8, 8, 8)).Crossings);
        Assert.Equal(0, Health(Box(0, 0, 0, 10, 10, 10, 0), Box(20, 0, 0, 30, 10, 10, 8)).Crossings);
    }

    [Fact]
    public void An_edge_through_a_face_and_a_corner_poking_through_are_crossings()
    {
        // A thin box whose edge runs through the middle of the other's top face, half above it and half below.
        Assert.True(Health(Box(0, 0, 0, 10, 10, 10, 0), Box(2, 4, 8, 8, 6, 12, 8)).Crossings > 0);
    }

    [Fact]
    public async Task Two_separate_pieces_or_a_shell_inside_a_shell_aren_t_made_a_solid_quietly()
    {
        var (a, b) = (Box(0, 0, 0, 10, 10, 10, 0), Box(20, 0, 0, 30, 10, 10, 8));
        var two = Health(a, b);
        Assert.Equal(2, two.Pieces);
        Assert.False(two.Sound);
        var mesh = new MeshValue(new Triangles([.. a.Nodes, .. b.Nodes], [.. a.Corners, .. b.Corners]), default, two);
        var error = Assert.IsType<ErrorValue>(MeshImport.ToSolid(mesh, Token));
        Assert.Contains("2 separate pieces", error.Message, StringComparison.Ordinal);
        await Task.CompletedTask;
    }

    // ----- B. Bounded and stoppable

    [Fact]
    public void An_SVG_nested_too_deeply_is_refused_quickly()
    {
        var deep = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\">");
        for (var i = 0; i < 150_000; i++)
        {
            deep.Append("<g>");
        }

        var counts = new ImportCounts();
        var refused = Assert.Throws<ImportException>(() => SvgReader.Read(Encoding.UTF8.GetBytes(deep.ToString()), Token, counts));
        Assert.Equal("swarf.import-too-large", refused.Code);
        // Refused by the first pass as soon as it is too deep: no more elements read than the depth allowed, and one.
        Assert.InRange(counts.Elements, 1, SvgReader.MaxDepth + 2);
    }

    [Fact]
    public void Reading_an_SVG_stops_when_asked()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => SvgReader.Read(Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><rect width=\"1\" height=\"1\"/></svg>"), stop.Token));
    }

    [Fact]
    public void A_STEP_units_come_from_its_structure_in_one_pass_and_a_comment_says_nothing()
    {
        var mm = "ISO-10303-21;\nDATA;\n/* CONVERSION_BASED_UNIT('INCH') LENGTH_UNIT */\n#1=(LENGTH_UNIT()NAMED_UNIT(*)SI_UNIT(.MILLI.,.METRE.));\n" +
                 "#2=(GEOMETRIC_REPRESENTATION_CONTEXT(3)GLOBAL_UNIT_ASSIGNED_CONTEXT((#1))REPRESENTATION_CONTEXT('',''));\nENDSEC;\n";
        Assert.Equal(("millimetres", false), StepImport.UnitOf(Encoding.ASCII.GetBytes(mm), Token));
        // A file repeating LENGTH_UNIT twenty thousand times, with no semicolon: one pass, and nothing found.
        var hostile = "ISO-10303-21;\nDATA;\n#1=" + string.Concat(Enumerable.Repeat("LENGTH_UNIT ", 20_000));
        var counts = new ImportCounts();
        var bytes = Encoding.ASCII.GetBytes(hostile);
        Assert.Equal((null, false), StepImport.UnitOf(bytes, Token, counts));
        Assert.InRange(counts.Scanned, 1, bytes.Length);
    }

    [Fact]
    public async Task One_outline_of_many_lines_comes_in_in_good_time_and_one_too_large_for_Kerf_is_refused_in_words()
    {
        // 4,000 lines round one outline, chained from separate DXF LINEs: a polygon, built in linear time.
        static string Lines(int n)
        {
            var s = new StringBuilder();
            for (var i = 0; i < n; i++)
            {
                double A(int k) => 2 * Math.PI * k / n;
                s.Append(CultureInfo.InvariantCulture, $"0\r\nLINE\r\n10\r\n{50 * Math.Cos(A(i)):R}\r\n20\r\n{50 * Math.Sin(A(i)):R}\r\n11\r\n{50 * Math.Cos(A(i + 1)):R}\r\n21\r\n{50 * Math.Sin(A(i + 1)):R}\r\n");
            }

            return s.ToString();
        }

        var counts = new ImportCounts();
        var round = Assert.IsType<SketchValue>(DrawingSketch.Build(DxfReader.Read(Encoding.ASCII.GetBytes(Dxf(Lines(4_000))), null, Token), "round", Token, counts: counts));
        Assert.Equal(Math.PI * 2500, round.Sketch.Area, 0);
        // Chained into one loop and built as Kerf's polygon and one face: two calls, not one a line; and Swarf's own work
        // in finding its crossings near linear (a few comparisons a line).
        Assert.Equal(2, counts.KerfCalls);
        Assert.InRange(counts.Comparisons, 1, 100 * 4_000);
        var refused = Assert.IsType<ErrorValue>(await DxfValue(Lines(DrawingSketch.MaxLoopLines + 1)));
        Assert.Equal("swarf.import-drawing-outline-too-large", refused.Code);
        Assert.Contains(DrawingSketch.MaxLoopLines.ToString("N0", CultureInfo.InvariantCulture), refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Many_separate_outlines_are_nested_in_near_linear_time()
    {
        var s = new StringBuilder();
        for (var i = 0; i < 4_000; i++)
        {
            var (x, y) = (i % 100 * 3.0, i / 100 * 3.0);
            s.Append(CultureInfo.InvariantCulture, $"0\r\nLWPOLYLINE\r\n90\r\n4\r\n70\r\n1\r\n10\r\n{x}\r\n20\r\n{y}\r\n10\r\n{x + 1}\r\n20\r\n{y}\r\n10\r\n{x + 1}\r\n20\r\n{y + 1}\r\n10\r\n{x}\r\n20\r\n{y + 1}\r\n");
        }

        var counts = new ImportCounts();
        var squares = Assert.IsType<SketchValue>(DrawingSketch.Build(DxfReader.Read(Encoding.ASCII.GetBytes(Dxf(s.ToString())), null, Token), "squares", Token, counts: counts));
        Assert.Equal(4_000, squares.Sketch.Area, 6);
        // Nested by a grid: the point-in-path tests and comparisons a few for each square, not one for each pair.
        Assert.InRange(counts.Comparisons, 1, 200 * 4_000);
        await Task.CompletedTask;
    }

    // ----- E. Suppress, and the exports

    [Fact]
    public async Task A_suppressed_import_hands_on_nothing_and_what_uses_it_is_off_with_it_and_its_file_isnt_read()
    {
        var folder = Directory.CreateTempSubdirectory("swarf-off-").FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(folder, "a.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"2mm\" height=\"2mm\" viewBox=\"0 0 2 2\"><rect width=\"2\" height=\"2\"/></svg>", Token);
            var drawing = Graphs.Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Graphs.Literal(new FileValue("a.svg", "sha256:" + new string('0', 64), 1) { Path = "a.svg" })));
            var extruded = Graphs.Node.Create("op.extrude", 1, ("profile", new Graphs.NodeReference(drawing.Id)), ("distance", S.Mm(2)));
            var graph = Graphs.Graph.Of(drawing with { Suppressed = true }, extruded);
            var loaded = ImportFiles.Load(graph, folder, Token);
            Assert.Null(ImportFiles.Files(loaded).Single().File.Read); // off: not read
            var results = await new Evaluation.Evaluator { Caches = false }.Evaluate(loaded, Token);
            Assert.IsType<OffValue>(results[drawing.Id]);
            Assert.IsType<OffValue>(results[extruded.Id]);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // ----- D. Each said or fixed

    [Fact]
    public async Task A_shape_hidden_by_a_class_isnt_imported_and_an_em_length_is_refused_by_kind()
    {
        var hidden = await SvgSketch("<style>.off { display: none } #gone { visibility: hidden }</style><rect width=\"5\" height=\"5\"/><rect class=\"a off\" x=\"20\" width=\"5\" height=\"5\"/><rect id=\"gone\" x=\"40\" width=\"5\" height=\"5\"/>");
        Assert.Equal(25, hidden.Sketch.Area, 9);
        Assert.Contains("2 hidden shapes", Assert.Single(hidden.Warnings, w => w.Code == "swarf.import-drawing-left-out").Message, StringComparison.Ordinal);
        var em = await SvgSketch("<rect width=\"5\" height=\"5\"/><rect x=\"20\" width=\"2em\" height=\"5\"/>");
        Assert.Equal(25, em.Sketch.Area, 9);
        Assert.Contains("em, ex or percent", Assert.Single(em.Warnings, w => w.Code == "swarf.import-drawing-left-out").Message, StringComparison.Ordinal);
        var unread = await SvgSketch("<style>g > rect { fill: none }</style><rect width=\"5\" height=\"5\"/>");
        Assert.Contains(unread.Warnings, w => w.Code == "swarf.import-svg-styles-unread");
    }

    [Fact]
    public async Task A_DXFs_shapes_of_no_size_paper_space_and_unknown_units_are_said_and_a_bad_number_is_refused_naming_its_line()
    {
        var odd = Assert.IsType<SketchValue>(await DxfValue(
            "0\r\nCIRCLE\r\n10\r\n0\r\n20\r\n0\r\n40\r\n0\r\n" +
            "0\r\nELLIPSE\r\n10\r\n0\r\n20\r\n0\r\n11\r\n5\r\n21\r\n0\r\n40\r\n1.5\r\n" +
            "0\r\nCIRCLE\r\n67\r\n1\r\n10\r\n0\r\n20\r\n0\r\n40\r\n3\r\n" +
            "0\r\nCIRCLE\r\n10\r\n0\r\n20\r\n0\r\n40\r\n1\r\n", units: 7));
        var left = Assert.Single(odd.Warnings, w => w.Code == "swarf.import-drawing-left-out").Message;
        Assert.Contains("circles and arcs of no size", left, StringComparison.Ordinal);
        Assert.Contains("ellipses of no size or with a ratio outside 0 to 1", left, StringComparison.Ordinal);
        Assert.Contains("paper space", left, StringComparison.Ordinal);
        // Kilometres: a circle of radius 1 km is a kilometre from nothing, too far to be a part, and refused as such.
        Assert.IsType<ErrorValue>(await DxfValue("0\r\nCIRCLE\r\n10\r\n0\r\n20\r\n0\r\n40\r\n2\r\n", units: 7));
        var miles = Assert.IsType<ErrorValue>(await DxfValue("0\r\nCIRCLE\r\n10\r\n0\r\n20\r\n0\r\n40\r\n1\r\n", units: 3));
        Assert.Equal("swarf.import-drawing-not-finite", miles.Code);
        var unknown = Assert.IsType<SketchValue>(await DxfValue("0\r\nCIRCLE\r\n10\r\n0\r\n20\r\n0\r\n40\r\n1\r\n", units: 99));
        Assert.Contains(unknown.Warnings, w => w.Code == "swarf.import-dxf-unit-unknown");
        var comma = Assert.IsType<ErrorValue>(await DxfValue("0\r\nCIRCLE\r\n10\r\n0\r\n20\r\n0\r\n40\r\n2,5\r\n"));
        Assert.Equal("swarf.import-dxf-unreadable", comma.Code);
        Assert.Contains("line ", comma.Message, StringComparison.Ordinal);
        // Bare CR line endings, as an old Mac wrote them.
        var cr = Encoding.ASCII.GetBytes(Dxf("0\r\nCIRCLE\r\n10\r\n0\r\n20\r\n0\r\n40\r\n1\r\n").Replace("\r\n", "\r", StringComparison.Ordinal));
        Assert.Equal(Math.PI, Assert.IsType<SketchValue>(await ImportTests.Imported(BuiltIn.ImportDrawingId, "cr.dxf", cr)).Sketch.Area, 6);
    }

    [Fact]
    public async Task An_STL_with_a_byte_order_mark_or_a_space_is_text_and_a_cut_short_or_infinite_one_is_said()
    {
        var box = ImportTests.BoxStl();
        Assert.IsType<MeshValue>(await ImportTests.Imported(BuiltIn.ImportMeshId, "bom.stl", [0xEF, 0xBB, 0xBF, .. box]));
        Assert.IsType<MeshValue>(await ImportTests.Imported(BuiltIn.ImportMeshId, "space.stl", [(byte)' ', (byte)'\n', .. box]));
        var infinite = Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(box).Replace("vertex 10 0 0", "vertex 1e999 0 0", StringComparison.Ordinal));
        Assert.IsType<ErrorValue>(await ImportTests.Imported(BuiltIn.ImportMeshId, "inf.stl", infinite));
        var cut = ImportCostTests.Grid(31);
        var truncated = Assert.IsType<ErrorValue>(await ImportTests.Imported(BuiltIn.ImportMeshId, "cut.stl", cut[..^500]));
        Assert.Equal("swarf.import-stl-truncated", truncated.Code);
        var text = Encoding.ASCII.GetString(box);
        var unfinished = Assert.IsType<MeshValue>(await ImportTests.Imported(BuiltIn.ImportMeshId, "unfinished.stl", Encoding.ASCII.GetBytes(text[..text.LastIndexOf("endsolid", StringComparison.Ordinal)])));
        Assert.Contains(unfinished.Warnings, w => w.Code == "swarf.import-stl-truncated");
    }
}
