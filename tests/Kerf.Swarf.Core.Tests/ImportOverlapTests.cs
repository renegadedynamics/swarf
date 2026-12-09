using System.Globalization;
using System.Text;
using Kerf.Modeling;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The third review's faults: a closed path drawn twice came in as two faces stacked, twice its area; and ordinary files
/// (text made paths, a QR code, a chain of circles) were refused as too many overlapping shapes. Every area is worked out
/// independently, by hand; and the invariant behind it: no face of an imported drawing overlaps another. What is bounded
/// is held by counts of the work done and of calls into Kerf, never by the clock.
/// </summary>
public sealed class ImportOverlapTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Svg(string body, double size = 100) =>
        string.Create(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{size}mm\" height=\"{size}mm\" viewBox=\"0 0 {size} {size}\">{body}</svg>");

    private static string Dxf(string entities) =>
        $"0\r\nSECTION\r\n2\r\nHEADER\r\n9\r\n$INSUNITS\r\n70\r\n4\r\n0\r\nENDSEC\r\n0\r\nSECTION\r\n2\r\nENTITIES\r\n{entities}0\r\nENDSEC\r\n0\r\nEOF\r\n";

    private static string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);

    // A closed LWPOLYLINE through the points given.
    private static string Lw(params (double X, double Y)[] points) =>
        $"0\r\nLWPOLYLINE\r\n90\r\n{points.Length}\r\n70\r\n1\r\n" + string.Concat(points.Select(p => $"10\r\n{N(p.X)}\r\n20\r\n{N(p.Y)}\r\n"));

    private static string Line((double X, double Y) a, (double X, double Y) b) => $"0\r\nLINE\r\n10\r\n{N(a.X)}\r\n20\r\n{N(a.Y)}\r\n11\r\n{N(b.X)}\r\n21\r\n{N(b.Y)}\r\n";

    private static (double, double)[] Square(double x, double y, double s) => [(x, y), (x + s, y), (x + s, y + s), (x, y + s)];

    private static (Value Value, ImportCounts Counts) Built(DrawingData drawing, string faces = "automatic")
    {
        var counts = new ImportCounts();
        var from = faces switch { "filled" => DrawingSketch.FacesFrom.Filled, "paths" => DrawingSketch.FacesFrom.Outlines, _ => DrawingSketch.FacesFrom.Automatic };
        return (DrawingSketch.Build(drawing, "t", Token, from, counts), counts);
    }

    private static SketchValue FromSvg(string body, string faces = "automatic", double size = 100) =>
        Assert.IsType<SketchValue>(Built(SvgReader.Read(Encoding.UTF8.GetBytes(Svg(body, size)), Token), faces).Value);

    private static SketchValue FromDxf(string entities, string faces = "automatic") =>
        Assert.IsType<SketchValue>(Built(DxfReader.Read(Encoding.ASCII.GetBytes(Dxf(entities)), null, Token), faces).Value);

    private static string? Said(SketchValue value, string code) => value.Warnings.FirstOrDefault(w => w.Code == code)?.Message;

    // No face overlaps another: the sum of the faces' areas is the area of their union, by Kerf's union of them all.
    private static void NoneOverlap(SketchValue value)
    {
        var faces = value.Sketch.Faces();
        var sum = faces.Sum(f => new Sketch([f]).Area);
        var union = faces.Count == 0 ? 0 : faces.Skip(1).Aggregate(new Sketch([faces[0]]), (a, f) => a.Add(new Sketch([f])).Value).Area;
        Assert.Equal(union, sum, 6);
    }

    // ----- 1. A closed path drawn twice is one

    [Fact]
    public void A_DXF_square_drawn_twice_is_one_face_and_said()
    {
        var twice = FromDxf(Lw(Square(0, 0, 20)) + Lw(Square(0, 0, 20)));
        Assert.Single(twice.Sketch.Faces());
        Assert.Equal(400, twice.Sketch.Area, 6);
        Assert.Contains("1 closed path", Said(twice, "swarf.import-drawing-duplicates"), StringComparison.Ordinal);

        // The same square, once as a polyline and once as four LINEs the other way round.
        var lines = FromDxf(Lw(Square(0, 0, 20)) + Line((0, 0), (0, 20)) + Line((0, 20), (20, 20)) + Line((20, 20), (20, 0)) + Line((20, 0), (0, 0)));
        Assert.Equal(400, lines.Sketch.Area, 6);
        Assert.Single(lines.Sketch.Faces());
        Assert.NotNull(Said(lines, "swarf.import-drawing-duplicates"));
    }

    [Theory]
    [InlineData("reversed")]
    [InlineData("another start")]
    [InlineData("other pieces")]
    [InlineData("1e-9 away")]
    public void A_duplicate_however_it_is_drawn_is_one(string how)
    {
        (double, double)[] copy = how switch
        {
            "reversed" => [(0, 0), (0, 20), (20, 20), (20, 0)],
            "another start" => [(20, 20), (0, 20), (0, 0), (20, 0)],
            "other pieces" => [(0, 0), (10, 0), (20, 0), (20, 7), (20, 20), (5, 20), (0, 20), (0, 3)],
            _ => [(1e-9, 0), (20 + 1e-9, 0), (20 + 1e-9, 20), (1e-9, 20)],
        };
        var value = FromDxf(Lw(Square(0, 0, 20)) + Lw(copy));
        Assert.Single(value.Sketch.Faces());
        Assert.Equal(400, value.Sketch.Area, 6);
        Assert.NotNull(Said(value, "swarf.import-drawing-duplicates"));
    }

    [Fact]
    public void A_circle_drawn_again_as_two_arcs_is_one()
    {
        var circle = "0\r\nCIRCLE\r\n10\r\n50\r\n20\r\n50\r\n40\r\n10\r\n";
        var arcs = "0\r\nARC\r\n10\r\n50\r\n20\r\n50\r\n40\r\n10\r\n50\r\n0\r\n51\r\n180\r\n0\r\nARC\r\n10\r\n50\r\n20\r\n50\r\n40\r\n10\r\n50\r\n180\r\n51\r\n360\r\n";
        var value = FromDxf(circle + arcs);
        Assert.Single(value.Sketch.Faces());
        Assert.Equal(100 * Math.PI, value.Sketch.Area, 6);
        Assert.NotNull(Said(value, "swarf.import-drawing-duplicates"));
    }

    [Fact]
    public void A_square_a_millimetre_thousandth_off_its_copy_is_two_paths_that_cross_cut_where_they_cross_and_said()
    {
        var value = FromDxf(Lw(Square(0, 0, 20)) + Lw(Square(1e-3, 0, 20)));
        Assert.Null(Said(value, "swarf.import-drawing-duplicates"));
        Assert.NotNull(Said(value, "swarf.import-drawing-loops-cross"));
        // Their union, painted once: 20.001 × 20.
        Assert.Equal(20.001 * 20, value.Sketch.Area, 6);
        NoneOverlap(value);
    }

    [Fact]
    public void An_SVG_outline_drawn_twice_and_a_fill_with_its_cut_line_under_every_closed_path_are_one()
    {
        const string cut = "<rect width=\"20\" height=\"20\" fill=\"none\" stroke=\"red\"/>";
        var outlines = FromSvg(cut + cut);
        Assert.Equal(400, outlines.Sketch.Area, 6);
        Assert.Single(outlines.Sketch.Faces());
        Assert.NotNull(Said(outlines, "swarf.import-drawing-duplicates"));

        var every = FromSvg("<rect width=\"20\" height=\"20\"/>" + cut, "paths");
        Assert.Equal(400, every.Sketch.Area, 6);
        Assert.NotNull(Said(every, "swarf.import-drawing-duplicates"));

        var fills = FromSvg("<rect width=\"20\" height=\"20\"/><rect width=\"20\" height=\"20\" fill=\"blue\"/>");
        Assert.Equal(400, fills.Sketch.Area, 6);
        Assert.Single(fills.Sketch.Faces());
    }

    [Fact]
    public void A_shapes_own_subpath_drawn_twice_paints_as_the_fill_rule_says()
    {
        // The same way round twice: winding 2, painted, once. The other way round: winding 0, so SVG paints nothing there.
        Assert.Equal(400, FromSvg("<path d=\"M0 0 H20 V20 H0 Z M0 0 H20 V20 H0 Z\"/>").Sketch.Area, 6);
        Assert.Equal(0, FromSvg("<path d=\"M0 0 H20 V20 H0 Z M0 0 V20 H20 V0 Z\"/><path d=\"M50 50 h1 v1 h-1 Z\"/>").Sketch.Area - 1, 6);
        // Even-odd, twice: painted twice over is not painted.
        Assert.Equal(1, FromSvg("<path fill-rule=\"evenodd\" d=\"M0 0 H20 V20 H0 Z M0 0 H20 V20 H0 Z\"/><path d=\"M50 50 h1 v1 h-1 Z\"/>").Sketch.Area, 6);
    }

    [Fact]
    public void A_line_drawn_twice_is_one_and_said()
    {
        var value = FromDxf(Line((0, 0), (10, 0)) + Line((10, 0), (0, 0)) + Lw(Square(50, 50, 1)));
        Assert.Equal(4 + 1, value.Sketch.Edges().Count);
        Assert.NotNull(Said(value, "swarf.import-drawing-duplicates"));
    }

    [Fact]
    public void Two_squares_that_share_an_edge_are_two_faces_each_painted_once()
    {
        var side = FromDxf(Lw(Square(0, 0, 20)) + Lw(Square(20, 0, 20)));
        Assert.Equal(2, side.Sketch.Faces().Count);
        Assert.Equal(800, side.Sketch.Area, 6);
        Assert.Null(Said(side, "swarf.import-drawing-duplicates"));
        NoneOverlap(side);

        // Filled, they are what the file paints: one face of their union.
        var filled = FromSvg("<rect width=\"20\" height=\"20\"/><rect x=\"20\" width=\"20\" height=\"20\"/>");
        Assert.Equal(800, filled.Sketch.Area, 6);
        Assert.Single(filled.Sketch.Faces());
    }

    [Fact]
    public void A_path_traced_partly_along_the_one_round_it_is_a_hole_that_touches_its_edge()
    {
        // [0, 10] × [0, 20] inside [0, 20]², sharing three sides: even-odd, the face is the other half, 200.
        var value = FromDxf(Lw(Square(0, 0, 20)) + Lw((0, 0), (10, 0), (10, 20), (0, 20)));
        Assert.Equal(200, value.Sketch.Area, 6);
        NoneOverlap(value);
    }

    [Fact]
    public void Faces_that_overlap_are_measured_by_the_check_behind_every_import()
    {
        var a = new Kerf.Modeling.Rectangle(10, 10).Shape;
        var b = a.Moved(Placement.Translation(new Kerf.Geometry.Vector3D(5, 0, 0)));
        Assert.Equal(50, DrawingSketch.Overlap([a, b], Token), 6);
        Assert.Equal(0, DrawingSketch.Overlap([a, a.Moved(Placement.Translation(new Kerf.Geometry.Vector3D(10, 0, 0)))], Token), 6);
    }

    // ----- 2. Ordinary files are not refused

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Five_hundred_letters_each_with_its_counter_come_in_outer_less_inner(bool evenOdd)
    {
        // Each 4 × 4 with a 2 × 2 hole: 12 mm² a letter; the hole drawn the other way round (nonzero), or the same way (evenodd).
        var s = new StringBuilder();
        for (var i = 0; i < 500; i++)
        {
            var (x, y) = (i % 25 * 5.0, i / 25 * 5.0);
            var inner = evenOdd ? $"M{N(x + 1)} {N(y + 1)} h2 v2 h-2 Z" : $"M{N(x + 1)} {N(y + 1)} v2 h2 v-2 Z";
            s.Append(CultureInfo.InvariantCulture, $"<path{(evenOdd ? " fill-rule=\"evenodd\"" : "")} d=\"M{N(x)} {N(y)} h4 v4 h-4 Z {inner}\"/>");
        }

        var value = FromSvg(s.ToString(), size: 200);
        Assert.Equal(500, value.Sketch.Faces().Count);
        Assert.Equal(500 * 12, value.Sketch.Area, 6);
    }

    private static List<(int I, int J)> QrCells()
    {
        var cells = new List<(int, int)>();
        for (var i = 0; i < 60 && cells.Count < 986; i++)
        {
            for (var j = 0; j < 60 && cells.Count < 986; j++)
            {
                if (((i * 7) + (j * 13) + (i * j)) % 5 < 3)
                {
                    cells.Add((i, j));
                }
            }
        }

        return cells;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_QR_code_of_986_squares_touching_comes_in_as_what_it_paints(bool onePath)
    {
        var cells = QrCells();
        Assert.Equal(986, cells.Count);
        var body = onePath
            ? "<path d=\"" + string.Concat(cells.Select(c => $"M{c.I} {c.J} h1 v1 h-1 Z ")) + "\"/>"
            : string.Concat(cells.Select(c => $"<rect x=\"{c.I}\" y=\"{c.J}\" width=\"1\" height=\"1\"/>"));
        var value = FromSvg(body);
        Assert.Equal(986, value.Sketch.Area, 6);
        Assert.True(value.Sketch.Faces().Count < 986);
        NoneOverlap(value);
    }

    [Fact]
    public void A_chain_of_300_circles_each_overlapping_its_neighbours_is_their_union()
    {
        const double r = 1, d = 1.8;
        var body = string.Concat(Enumerable.Range(0, 300).Select(i => $"<circle cx=\"{N(5 + (i * d))}\" cy=\"50\" r=\"{N(r)}\"/>"));
        var value = FromSvg(body, size: 600);
        // Inclusion and exclusion: only neighbours overlap, each pair in a lens of 2r²·acos(d/2r) − (d/2)·√(4r² − d²).
        var lens = (2 * r * r * Math.Acos(d / (2 * r))) - (d / 2 * Math.Sqrt((4 * r * r) - (d * d)));
        Assert.Equal((300 * Math.PI * r * r) - (299 * lens), value.Sketch.Area, 6);
        Assert.Single(value.Sketch.Faces());
    }

    [Fact]
    public void Thousands_of_shapes_all_overlapping_are_still_refused_before_Kerf_is_called()
    {
        var body = string.Concat(Enumerable.Range(0, 2_000).Select(i => $"<circle cx=\"{N(40 + (i * 0.01))}\" cy=\"50\" r=\"10\"/>"));
        var (value, counts) = Built(SvgReader.Read(Encoding.UTF8.GetBytes(Svg(body)), Token));
        var refused = Assert.IsType<ErrorValue>(value);
        Assert.Equal("swarf.import-drawing-too-tangled", refused.Code);
        Assert.DoesNotContain("Every closed path", refused.Try ?? "", StringComparison.Ordinal);
        Assert.Equal(0, counts.KerfCalls);
        Assert.InRange(counts.Comparisons, 1, DrawingSketch.MaxWork);
    }

    [Fact]
    public void A_grille_of_outlines_crossing_too_often_is_said_as_the_drawings_outlines_not_one_shape()
    {
        // 20 tall and 20 wide thin rectangles, drawn as outlines with no fill: 40 shapes, whose outlines cross one another
        // far more often than Swarf cuts them apart at. It said "a shape whose curves cross 3,042 times".
        var tall = Enumerable.Range(0, 20).Select(i => $"<rect x=\"{N(5 + (i * 4.5))}\" y=\"5\" width=\"1\" height=\"90\" fill=\"none\" stroke=\"black\"/>");
        var wide = Enumerable.Range(0, 20).Select(j => $"<rect x=\"5\" y=\"{N(5 + (j * 4.5))}\" width=\"90\" height=\"1\" fill=\"none\" stroke=\"black\"/>");
        var (value, counts) = Built(SvgReader.Read(Encoding.UTF8.GetBytes(Svg(string.Concat(tall.Concat(wide)))), Token));
        var refused = Assert.IsType<ErrorValue>(value);
        Assert.Equal("swarf.import-drawing-too-tangled", refused.Code);
        Assert.StartsWith("t's outlines cross one another ", refused.Message, StringComparison.Ordinal);
        Assert.EndsWith($" times or more, more than the {DrawingSketch.MaxRegionCrossings:N0} Swarf cuts them apart at in good time to make their faces.",
                        refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("a shape", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Unite the outlines", refused.Try, StringComparison.Ordinal);
        Assert.Equal(0, counts.KerfCalls);
    }

    // Chains of circles of radius 1, each overlapping its neighbours, one row a chain.
    private static string Chains(params int[] lengths) =>
        string.Concat(lengths.SelectMany((n, c) => Enumerable.Range(0, n).Select(i => $"<circle cx=\"{N(5 + (i * 1.8))}\" cy=\"{N(10 + (c * 10))}\" r=\"1\"/>")));

    // A QR-like grid of side n, its modules separate unit squares, about three in five dark, nearly all of them touching
    // in one piece (the 986 squares above are this pattern's first 986).
    private static List<(int I, int J)> Grid(int n) =>
        [.. Enumerable.Range(0, n * n).Select(k => (I: k / n, J: k % n)).Where(c => ((c.I * 7) + (c.J * 13) + (c.I * c.J)) % 5 < 3)];

    [Theory]
    [InlineData(57)]
    [InlineData(77)]
    public void A_QR_code_of_thousands_of_squares_comes_in_as_its_uniting_is_cheap(int side)
    {
        // Version 10 (57 x 57) and version 15 (77 x 77): what bounds uniting is its cost, estimated from each shape's pieces,
        // and a square of four lines along X and Y is cheap (a 57 x 57 code was refused when the count of shapes was
        // bounded at 1,000). Each square's wire and face made, and a union for each but the first of each piece; the area
        // every square's.
        var cells = Grid(side);
        var (value, counts) = Built(SvgReader.Read(Encoding.UTF8.GetBytes(Svg(string.Concat(cells.Select(c => $"<rect x=\"{c.I}\" y=\"{c.J}\" width=\"1\" height=\"1\"/>")))), Token));
        var sketch = Assert.IsType<SketchValue>(value);
        Assert.Equal(cells.Count, sketch.Sketch.Area, 6);
        Assert.InRange(counts.KerfCalls, 2 * cells.Count, 3 * cells.Count);
    }

    [Fact]
    public void Uniting_is_bounded_by_its_cost_and_what_passes_is_refused_before_Kerf_is_called()
    {
        // A chain of 1,000 circles comes in (about two seconds): each circle's wire and face, a union for each but the first.
        var (chain, counts) = Built(SvgReader.Read(Encoding.UTF8.GetBytes(Svg(Chains(1_000), size: 2_000)), Token));
        Assert.Single(Assert.IsType<SketchValue>(chain).Sketch.Faces());
        Assert.Equal((3 * 1_000) - 1, counts.KerfCalls);

        // Chains of 1,000 and 200 (about two and a half seconds) come in too.
        var (two, both) = Built(SvgReader.Read(Encoding.UTF8.GetBytes(Svg(Chains(1_000, 200), size: 2_000)), Token));
        Assert.Equal(2, Assert.IsType<SketchValue>(two).Sketch.Faces().Count);
        Assert.Equal((3 * 1_200) - 2, both.KerfCalls);

        // 2,000 circles in one piece, and chains of 1,000 and 400, pass what takes about two and a half seconds: refused,
        // saying how many, before anything is handed to Kerf.
        foreach (var (lengths, said) in new[] { (new[] { 2_000 }, "has 2,000 filled shapes that overlap or touch one another in one piece, too many"),
                                               ([1_000, 400], "has 1,400 filled shapes overlapping or touching others, too many") })
        {
            var (more, refused) = Built(SvgReader.Read(Encoding.UTF8.GetBytes(Svg(Chains(lengths), size: 2_000)), Token));
            var error = Assert.IsType<ErrorValue>(more);
            Assert.Equal("swarf.import-drawing-too-many-overlapping", error.Code);
            Assert.Contains(said, error.Message, StringComparison.Ordinal);
            Assert.Equal(0, refused.KerfCalls);
        }
    }
}
