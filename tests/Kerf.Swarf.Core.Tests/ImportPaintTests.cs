using System.Globalization;
using System.Text;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The second review's faults: a filled shape with a cut line round it, what the import's Faces from chooses, the work
/// Kerf's regions and unions would face counted and refused in good time, a bow tie, CSS's order, and the small residue.
/// Areas worked by hand.
/// </summary>
public sealed class ImportPaintTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Task<Value> Svg(string body, string faces = "automatic") =>
        ImportTests.Imported(BuiltIn.ImportDrawingId, "t.svg",
            Encoding.UTF8.GetBytes($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100mm\" height=\"100mm\" viewBox=\"0 0 100 100\">{body}</svg>"), ("faces", Choice(faces)));

    private static async Task<SketchValue> Sketch(string body, string faces = "automatic") => Assert.IsType<SketchValue>(await Svg(body, faces));

    private const string Filled20 = "<rect width=\"20\" height=\"20\" fill=\"black\"/>";
    private const string Stroked20 = "<rect width=\"20\" height=\"20\" fill=\"none\" stroke=\"red\"/>";
    private const string Filled10 = "<rect x=\"5\" y=\"5\" width=\"10\" height=\"10\" fill=\"black\"/>";

    // ----- 1. A cut line round an engraving

    [Fact]
    public async Task A_filled_square_with_a_cut_line_on_it_is_one_face_of_its_area_and_the_line_is_construction()
    {
        var both = await Sketch(Filled20 + Stroked20);
        Assert.Equal(400, both.Sketch.Area, 6);
        Assert.Single(both.Sketch.Faces());
        Assert.Contains("1 outline", Assert.Single(both.Warnings, w => w.Code == "swarf.import-drawing-construction").Message.Replace("An outline", "1 outline", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Equal(4 + 4, both.Sketch.Edges().Count); // the face's four, and the line's four, never a face
        Assert.Equal(400, (await Sketch(Filled20 + Stroked20, "filled")).Sketch.Area, 6);
        // Every closed path: both are loops, the same square twice, crossing as loops that overlap do, said.
        var every = await Sketch(Filled20 + Stroked20, "paths");
        Assert.NotEmpty(every.Sketch.Faces());
    }

    [Fact]
    public async Task A_filled_square_inside_a_cut_line_is_the_filled_square_alone_unless_every_outline_is_chosen()
    {
        Assert.Equal(100, (await Sketch(Filled10 + Stroked20)).Sketch.Area, 6);
        Assert.Equal(100, (await Sketch(Filled10 + Stroked20, "filled")).Sketch.Area, 6);
        // Every closed path: the square inside the other nests as a hole, even-odd: 400 − 100.
        Assert.Equal(300, (await Sketch(Filled10 + Stroked20, "paths")).Sketch.Area, 6);
    }

    [Fact]
    public async Task Fills_only_and_outlines_only_are_as_before()
    {
        Assert.Equal(400, (await Sketch(Filled20 + Filled10)).Sketch.Area, 6);
        Assert.Equal(300, (await Sketch(Stroked20 + "<rect x=\"5\" y=\"5\" width=\"10\" height=\"10\" fill=\"none\" stroke=\"red\"/>")).Sketch.Area, 6);
        // Outlines only, What is filled: nothing is filled, so no face; the outlines are construction.
        var none = await Sketch(Stroked20, "filled");
        Assert.Empty(none.Sketch.Faces());
    }

    [Fact]
    public async Task A_hole_drawn_as_a_separate_cut_circle_is_a_hole_only_where_every_outline_is_chosen()
    {
        const string disc = "<circle cx=\"50\" cy=\"50\" r=\"10\" fill=\"black\"/><circle cx=\"50\" cy=\"50\" r=\"5\" fill=\"none\" stroke=\"red\"/>";
        Assert.Equal(100 * Math.PI, (await Sketch(disc)).Sketch.Area, 6);
        Assert.Equal(75 * Math.PI, (await Sketch(disc, "paths")).Sketch.Area, 6);
    }

    [Fact]
    public async Task A_fill_not_drawn_or_a_shape_not_drawn_paints_nothing_and_is_said()
    {
        var transparent = await Sketch(Filled10 + "<rect x=\"50\" width=\"10\" height=\"10\" fill=\"black\" fill-opacity=\"0\" stroke=\"red\"/>");
        Assert.Equal(100, transparent.Sketch.Area, 6);
        Assert.Contains(transparent.Warnings, w => w.Code == "swarf.import-svg-fill-transparent");
        var hidden = await Sketch(Filled10 + "<rect x=\"50\" width=\"10\" height=\"10\" opacity=\"0\"/><rect x=\"70\" width=\"10\" height=\"10\" fill=\"black\" fill-opacity=\"0\"/>");
        Assert.Equal(100, hidden.Sketch.Area, 6);
        var left = Assert.Single(hidden.Warnings, w => w.Code == "swarf.import-drawing-left-out").Message;
        Assert.Contains("hidden shapes", left, StringComparison.Ordinal);
        Assert.Contains("paint nothing", left, StringComparison.Ordinal);
    }

    // ----- 2. The work Kerf would face, counted and refused in good time

    private static string Star(int n)
    {
        var step = (n / 2) - 1;
        var d = new StringBuilder("M");
        for (var i = 0; i <= n; i++)
        {
            var a = 2 * Math.PI * (i * step % n) / n;
            d.Append(CultureInfo.InvariantCulture, $" {50 + (40 * Math.Cos(a)):R},{50 + (40 * Math.Sin(a)):R}");
        }

        return $"<path d=\"{d} Z\"/>";
    }

    // A drawing built with its work counted: the comparisons Swarf made and the calls into Kerf.
    private static (Value Value, ImportCounts Counts) Counted(string body)
    {
        var counts = new ImportCounts();
        var drawing = SvgReader.Read(Encoding.UTF8.GetBytes($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100mm\" height=\"100mm\" viewBox=\"0 0 100 100\">{body}</svg>"), Token);
        return (DrawingSketch.Build(drawing, "t", Token, counts: counts), counts);
    }

    [Fact]
    public async Task A_filled_star_of_many_crossing_lines_is_refused_before_Kerf_is_called_and_a_small_one_comes_in()
    {
        Assert.NotEmpty((await Sketch(Star(41))).Sketch.Faces());
        foreach (var n in new[] { 1_999, 2_001 })
        {
            var (value, counts) = Counted(Star(n));
            Assert.Equal("swarf.import-drawing-too-tangled", Assert.IsType<ErrorValue>(value).Code);
            // Refused on its crossings, counted as found: nothing handed to Kerf, and the counting itself within its bound.
            Assert.Equal(0, counts.KerfCalls);
            Assert.InRange(counts.Comparisons, 1, DrawingSketch.MaxWork);
        }
    }

    [Fact]
    public async Task Many_overlapping_circles_in_one_shape_or_each_its_own_are_refused_in_good_time()
    {
        string Circles(int k, bool oneShape)
        {
            var s = new StringBuilder();
            if (oneShape)
            {
                s.Append("<path d=\"");
                for (var i = 0; i < k; i++)
                {
                    s.Append(CultureInfo.InvariantCulture, $"M{30 + (i * 0.05):R},50 a10,10 0 1,0 20,0 a10,10 0 1,0 -20,0 ");
                }

                return s.Append("\"/>").ToString();
            }

            for (var i = 0; i < k; i++)
            {
                s.Append(CultureInfo.InvariantCulture, $"<circle cx=\"{40 + (i * 0.01):R}\" cy=\"50\" r=\"10\"/>");
            }

            return s.ToString();
        }

        foreach (var (k, one) in new[] { (400, true), (2_000, false) })
        {
            var (value, counts) = Counted(Circles(k, one));
            var refused = Assert.IsType<ErrorValue>(value);
            Assert.Equal("swarf.import-drawing-too-tangled", refused.Code);
            Assert.Equal(0, counts.KerfCalls);
            Assert.InRange(counts.Comparisons, 1, DrawingSketch.MaxWork);
        }

        await Task.CompletedTask;
    }

    [Fact]
    public async Task Six_thousand_concentric_circles_in_a_DXF_are_refused_or_nested_in_good_time()
    {
        var s = new StringBuilder();
        for (var i = 1; i <= 6_000; i++)
        {
            s.Append(CultureInfo.InvariantCulture, $"0\r\nCIRCLE\r\n10\r\n0\r\n20\r\n0\r\n40\r\n{i * 0.01:R}\r\n");
        }

        var dxf = "0\r\nSECTION\r\n2\r\nENTITIES\r\n" + s + "0\r\nENDSEC\r\n0\r\nEOF\r\n";
        var counts = new ImportCounts();
        var result = DrawingSketch.Build(DxfReader.Read(Encoding.ASCII.GetBytes(dxf), null, Token), "rings", Token, counts: counts);
        // Each ring inside all those round it: the comparisons reach the bound, and it is refused there, before Kerf.
        Assert.Equal("swarf.import-drawing-too-tangled", Assert.IsType<ErrorValue>(result).Code);
        Assert.Equal(0, counts.KerfCalls);
        Assert.InRange(counts.Comparisons, 1, DrawingSketch.MaxWork + 100_000);
        await Task.CompletedTask;
    }

    [Fact]
    public void Planning_a_tangled_drawing_stops_when_asked()
    {
        var drawing = SvgReader.Read(Encoding.UTF8.GetBytes($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100mm\" height=\"100mm\" viewBox=\"0 0 100 100\">{Star(801)}</svg>"), Token);
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => DrawingSketch.Plan(drawing, "star", stop.Token));
    }

    [Fact]
    public void A_fan_of_twenty_thousand_triangles_is_checked_in_good_time_or_said_unchecked()
    {
        const int n = 20_000;
        var nodes = new List<double> { 0, 0, 0 };
        for (var i = 0; i <= n; i++)
        {
            var a = Math.PI * i / n;
            nodes.AddRange([10 * Math.Cos(a), 10 * Math.Sin(a), 0]);
        }

        var corners = Enumerable.Range(0, n).SelectMany(i => new[] { 0, i + 1, i + 2 }).ToArray();
        var counts = new ImportCounts();
        var health = MeshHealth.Of(new Triangles([.. nodes], corners), "mm", Token, counts: counts);
        // Every triangle meets the fan's corner: the pairs to compare are counted first and are past the bound, so it is said
        // unchecked, the work done no more than the bound's.
        Assert.Null(health.Crossings);
        Assert.InRange(counts.Comparisons, 1, MeshHealth.MaxCrossingWork + n);
    }

    // ----- 3. A bow tie paints its two halves

    [Fact]
    public async Task A_filled_bow_tie_paints_its_two_triangles_under_either_rule()
    {
        const string tie = "M0 0 L10 10 L10 0 L0 10 Z";
        Assert.Equal(50, (await Sketch($"<path d=\"{tie}\"/>")).Sketch.Area, 6);
        Assert.Equal(50, (await Sketch($"<path d=\"{tie}\" fill-rule=\"evenodd\"/>")).Sketch.Area, 6);
    }

    // ----- 4. CSS's order and specificity

    [Theory]
    [InlineData("<style>.f{fill:none} .g{fill:red}</style>", "class=\"f g\"", true)] // the later of equal specificity
    [InlineData("<style>.g{fill:red} .f{fill:none}</style>", "class=\"f g\"", false)]
    [InlineData("<style>#a{fill:red} .f{fill:none}</style>", "id=\"a\" class=\"f\"", true)] // an id above a class
    [InlineData("<style>.f{fill:red} rect{fill:none}</style>", "class=\"f\"", true)] // a class above an element's name
    [InlineData("<style>.f{fill:none}</style>", "class=\"f\" fill=\"red\"", false)] // a rule above a presentation attribute
    [InlineData("<style>#a{fill:none}</style>", "id=\"a\" style=\"fill:red\"", true)] // the style attribute above every rule
    public async Task A_style_sheet_is_read_by_specificity_and_order(string sheet, string attributes, bool filled)
    {
        // A filled square paints 100 mm²; an unfilled one with a stroke is an outline, which alone nests as a face too, so a
        // second filled shape tells them apart: unfilled, the square is a construction line.
        var sketch = await Sketch($"{sheet}<rect {attributes} x=\"0\" y=\"0\" width=\"10\" height=\"10\" stroke=\"blue\"/><path d=\"M50 0 h1 v1 h-1 Z\"/>");
        Assert.Equal(filled ? 101 : 1, sketch.Sketch.Area, 6);
    }

    // ----- 5 to 9. The residue

    [Fact]
    public async Task A_root_size_in_em_or_percent_is_said()
    {
        var value = Assert.IsType<SketchValue>(await ImportTests.Imported(BuiltIn.ImportDrawingId, "em.svg",
            Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10em\" height=\"100%\" viewBox=\"0 0 96 96\"><rect width=\"96\" height=\"96\"/></svg>")));
        Assert.Contains(value.Warnings, w => w.Code == "swarf.import-svg-size-relative");
        Assert.Equal(25.4 * 25.4, value.Sketch.Area, 6);
    }

    [Fact]
    public async Task An_LWPOLYLINE_vertex_without_its_Y_is_refused_naming_its_line()
    {
        var dxf = "0\r\nSECTION\r\n2\r\nENTITIES\r\n0\r\nLWPOLYLINE\r\n90\r\n3\r\n70\r\n1\r\n10\r\n0\r\n20\r\n0\r\n10\r\n10\r\n10\r\n10\r\n20\r\n10\r\n0\r\nENDSEC\r\n0\r\nEOF\r\n";
        var refused = Assert.IsType<ErrorValue>(await ImportTests.Imported(BuiltIn.ImportDrawingId, "gap.dxf", Encoding.ASCII.GetBytes(dxf)));
        Assert.Equal("swarf.import-dxf-unreadable", refused.Code);
        Assert.True(refused.Message.Contains("line 16", StringComparison.Ordinal), refused.Message);
        Assert.Contains("line 16", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_STL_number_that_isnt_finite_is_refused_in_words()
    {
        // A text STL's corners are Kerf's to check (Kerf 0.10.0, its decision 4802): one past a double's range is refused,
        // naming its triangle.
        var box = Encoding.ASCII.GetString(ImportTests.BoxStl());
        var infinite = Assert.IsType<ErrorValue>(await ImportTests.Imported(BuiltIn.ImportMeshId, "bad.stl",
            Encoding.ASCII.GetBytes(box.Replace("vertex 10 0 0", "vertex 1e999 0 0", StringComparison.Ordinal))));
        Assert.Equal("swarf.import-stl-not-finite", infinite.Code);
        Assert.Contains("in triangle ", infinite.Message, StringComparison.Ordinal);

        // A facet's normal isn't read by Kerf or Swarf (each works it out from the corners), so one that isn't a number
        // changes nothing of the mesh: it is read, the same as without it. Swarf refused it while it read every number itself.
        var normal = Assert.IsType<MeshValue>(await ImportTests.Imported(BuiltIn.ImportMeshId, "normal.stl",
            Encoding.ASCII.GetBytes(box.Replace("facet normal 0 0 0", "facet normal NaN 0 0", StringComparison.Ordinal))));
        var plain = Assert.IsType<MeshValue>(await ImportTests.Imported(BuiltIn.ImportMeshId, "plain.stl", Encoding.ASCII.GetBytes(box)));
        Assert.Equal(plain.Mesh.Positions, normal.Mesh.Positions);
        Assert.Equal(plain.Mesh.Corners, normal.Mesh.Corners);

        // A binary STL's corners are Kerf's to check (Kerf 0.10.0, its decision 4705), naming the first such triangle.

        var binary = ImportCostTests.Grid(30);
        BitConverter.GetBytes(float.NaN).CopyTo(binary, 84 + 12);
        var nan = Assert.IsType<ErrorValue>(await ImportTests.Imported(BuiltIn.ImportMeshId, "nan.stl", binary));
        Assert.Equal("swarf.import-stl-not-finite", nan.Code);
        Assert.Contains("in triangle 1 ", nan.Message, StringComparison.Ordinal);

        // One more than a kilometre away, which Kerf reads: Swarf's own bound, said with what to try.
        var kilometre = ImportCostTests.Grid(30);
        BitConverter.GetBytes(2e6f).CopyTo(kilometre, 84 + 12);
        var beyond = Assert.IsType<ErrorValue>(await ImportTests.Imported(BuiltIn.ImportMeshId, "kilometre.stl", kilometre));
        Assert.Equal("swarf.import-stl-not-finite", beyond.Code);
        Assert.Contains("more than a kilometre away", beyond.Message, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(beyond.Try));

        // One further than Kerf reads, a billion of the file's own unit: Kerf's exchange.out-of-range, said with the same
        // code, the limit in that unit and in kilometres.
        var far = ImportCostTests.Grid(30);
        BitConverter.GetBytes(2e9f).CopyTo(far, 84 + 12);
        foreach (var (unit, said) in new[] { ("mm", "more than 1,000,000,000 millimetres (1,000 km)"), ("in", "more than 1,000,000,000 inches (25,400 km)") })
        {
            var past = Assert.IsType<ErrorValue>(await ImportTests.Imported(BuiltIn.ImportMeshId, "far.stl", far, ("unit", Choice(unit))));
            Assert.Equal("swarf.import-stl-not-finite", past.Code);
            Assert.Contains(said, past.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_text_STL_with_a_word_that_isnt_a_number_is_refused_naming_its_line_never_read_in_part()
    {
        // Kerf's text reader stopped at a vertex line it couldn't read and kept what came before, saying nothing: two cubes
        // with "abc" in the second's first vertex came in as the first alone; "abc" in a cube's fifth triangle as 4 of its
        // 12; "1,5" as a wrong corner. Kerf now refuses the line (its decision 4802, exchange.malformed with the line), and
        // Swarf says so, naming it.
        var box = Encoding.ASCII.GetString(ImportTests.BoxStl(newline: "\n"));
        var body = box[(box.IndexOf('\n') + 1)..box.LastIndexOf("endsolid", StringComparison.Ordinal)];
        var twoBlocks = box + "solid second\n" + ReplaceAt(body, "vertex ", 0, "vertex abc ") + "endsolid second\n";
        var oneBlock = ReplaceAt(box, "vertex ", 12, "vertex abc ");
        var comma = box.Replace("vertex 10 20 0", "vertex 10 1,5 0", StringComparison.Ordinal);
        foreach (var (name, text) in new[] { ("two-blocks.stl", twoBlocks), ("one-block.stl", oneBlock), ("comma.stl", comma) })
        {
            var refused = Assert.IsType<ErrorValue>(await ImportTests.Imported(BuiltIn.ImportMeshId, name, Encoding.ASCII.GetBytes(text)));
            Assert.Equal(MeshImport.StlMalformed, refused.Code);
            var line = text[..text.IndexOf(name == "comma.stl" ? "1,5" : "abc", StringComparison.Ordinal)].Count(c => c == '\n') + 1;
            Assert.Contains($"at line {line.ToString("N0", CultureInfo.InvariantCulture)}:", refused.Message, StringComparison.Ordinal);
            Assert.NotNull(refused.Detail); // Kerf's words, under Swarf's
        }
    }

    [Fact]
    public async Task A_text_STL_facet_of_four_corners_is_refused_naming_its_line_and_one_of_no_area_is_left_out_and_said()
    {
        // A polygon's fourth corner, which STL can't hold, was dropped without a word; Kerf now refuses the line (its
        // decision 4802).
        var box = Encoding.ASCII.GetString(ImportTests.BoxStl(newline: "\n"));
        var four = ReplaceAt(box, "    endloop", 0, "      vertex 1 2 3\n    endloop");
        var refused = Assert.IsType<ErrorValue>(await ImportTests.Imported(BuiltIn.ImportMeshId, "four.stl", Encoding.ASCII.GetBytes(four)));
        Assert.Equal(MeshImport.StlMalformed, refused.Code);
        var line = four[..four.IndexOf("vertex 1 2 3", StringComparison.Ordinal)].Count(c => c == '\n') + 1;
        Assert.Contains($"at line {line.ToString("N0", CultureInfo.InvariantCulture)}:", refused.Message, StringComparison.Ordinal);

        // A 13th triangle with two corners at one point has no area: Kerf leaves it out and says so (its decision 4803),
        // where it left it out quietly; Swarf says it, naming the triangle, and the box is the 12 it was.
        var sliver = box.Replace("endsolid box", "  facet normal 0 0 0\n    outer loop\n      vertex 0 0 0\n      vertex 0 0 0\n      vertex 10 0 0\n    endloop\n  endfacet\nendsolid box", StringComparison.Ordinal);
        var mesh = Assert.IsType<MeshValue>(await ImportTests.Imported(BuiltIn.ImportMeshId, "sliver.stl", Encoding.ASCII.GetBytes(sliver)));
        var dropped = Assert.Single(mesh.Warnings, w => w.Code == MeshImport.StlDropped);
        Assert.Contains("triangle 13", dropped.Message, StringComparison.Ordinal);
        Assert.Equal(12, mesh.Health.Triangles);
        Assert.True(mesh.Health.Sound);
    }

    // The text with the given occurrence (from 0) of a word replaced.
    private static string ReplaceAt(string text, string word, int occurrence, string with)
    {
        var at = -1;
        for (var k = 0; k <= occurrence; k++)
        {
            at = text.IndexOf(word, at + 1, StringComparison.Ordinal);
        }

        return text[..at] + with + text[(at + word.Length)..];
    }

    [Fact]
    public void Embedded_text_longer_than_a_document_may_hold_is_refused_before_it_is_decoded()
    {
        var file = ImportFiles.Embedded("a.svg", Encoding.UTF8.GetBytes("<svg/>"));
        var text = Files.GraphFile.Write(Graph.Of(Graphs.Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Literal(file)))));
        var huge = text.Replace("\"<svg/>\"", "\"" + new string('a', (int)ImportFiles.MaxEmbedded + 10) + "\"", StringComparison.Ordinal);
        var message = Assert.Throws<Files.GraphFileException>(() => Files.GraphFile.Read(huge)).Message;
        Assert.Contains("holds more than the 32 MB", message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_document_whose_file_argument_is_a_list_is_refused_on_reading()
    {
        // Written by hand, as a document would come: Import drawing's file given in the list form a pattern's geometry
        // takes (C20), holding a file. The file argument takes one file, so the document is refused, naming the argument.
        var document = $$"""
            {
              "format": "swarf",
              "version": 4,
              "draft": {{Files.GraphFile.Draft}},
              "settings": {
                "units": { "length": "mm" },
                "export": { "tolerance": { "number": 0.01, "unit": "mm" }, "angle": { "number": 15, "unit": "deg" } }
              },
              "nodes": [
                {
                  "id": "a1",
                  "operation": "import.drawing",
                  "arguments": {
                    "file": {
                      "list": [
                        { "file": { "name": "a.svg", "hash": "sha256:d4dc56669143034f31aa309635d4113d9ad76a02b1739da22c965ed2049be9e6", "size": 6, "text": [ "<svg/>" ] } }
                      ]
                    }
                  }
                }
              ]
            }
            """;
        // At whatever draft this build reads, so the test is of the argument, not of the draft.
        var refused = Assert.Throws<Files.GraphFileException>(() => Files.GraphFile.Read(document.Replace("\"draft\": 23", $"\"draft\": {Files.GraphFile.Draft}", StringComparison.Ordinal)));
        // Refused by the argument's kind: a file argument holds a file, written in its own form, never a list.
        Assert.Contains("argument \"file\": File is a file", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_is_never_read_as_a_list_of_references_nor_a_list_as_a_file()
    {
        // The list form (C20) goes only where a parameter takes several; an import's file takes one.
        var file = new Literal(ImportFiles.Embedded("a.svg", Encoding.UTF8.GetBytes("<svg/>")));
        var listed = Graph.Of(Graphs.Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new ArgumentList(Schematiq.Collections.SchematiqList.ToSchematiqList(new Argument[] { file })))));
        Assert.ThrowsAny<Exception>(() => Files.GraphFile.Read(Files.GraphFile.Write(listed)));
        // Both forms in one argument: refused by the reader, not read as either.
        var text = Files.GraphFile.Write(Graph.Of(Graphs.Node.Create(BuiltIn.ImportDrawingId, 1, ("file", file))));
        // The argument "file" holds the literal {"file": {…}}: the list put beside that inner key.
        var inner = text.IndexOf("\"file\": {", text.IndexOf("\"file\": {", StringComparison.Ordinal) + 1, StringComparison.Ordinal);
        Assert.True(inner > 0, text);
        var both = text.Insert(inner, "\"list\": [], ");
        Assert.Throws<Files.GraphFileException>(() => Files.GraphFile.Read(both));
    }

    [Fact]
    public void A_link_to_another_computer_is_never_followed()
    {
        var folder = Directory.CreateTempSubdirectory("swarf-unc-").FullName;
        try
        {
            var link = Path.Combine(folder, "part.stl");
            try
            {
                File.CreateSymbolicLink(link, "//host/share/part.stl");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Assert.Skip("This machine won't make a symbolic link here.");
            }

            Assert.Null(ImportFiles.RealPath(link));
            Assert.Contains("can't be followed", ImportFiles.ReadAt(link, Token).Problem, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task A_document_saved_in_a_wide_folder_asks_before_reading_its_files()
    {
        var folder = Directory.CreateTempSubdirectory("swarf-wide-").FullName;
        var was = ImportFiles.WideFolders;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(folder, "a.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1mm\" height=\"1mm\" viewBox=\"0 0 1 1\"><rect width=\"1\" height=\"1\"/></svg>", Token);
            var node = Graphs.Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Literal(new FileValue("a.svg", "sha256:" + new string('0', 64), 1) { Path = "a.svg" })));
            Assert.NotNull(ImportFiles.Files(ImportFiles.Load(Graph.Of(node), folder, Token)).Single().File.Read!.Bytes);
            // The same folder taken as one too wide (a home folder, Downloads…): the file is outside, asked.
            ImportFiles.WideFolders = () => [.. was(), folder];
            Assert.True(ImportFiles.IsWide(folder));
            var read = ImportFiles.Files(ImportFiles.Load(Graph.Of(node), folder, Token)).Single().File.Read!;
            Assert.NotNull(read.Outside);
            Assert.True(ImportFiles.IsWide(Path.GetPathRoot(folder)!));
        }
        finally
        {
            ImportFiles.WideFolders = was;
            Directory.Delete(folder, recursive: true);
        }
    }
}
