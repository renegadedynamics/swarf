using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Geometry;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A sketch whose curves cross, written as SVG or DXF (the roadmap's known fault, after the phase 3 reviews): a sketch's
/// faces are the regions of its curves, so where its curves cross (a pattern's copies overlapping, a line drawn across)
/// Kerf splits each curve at every crossing. The file held those pieces, which a reader joined into loops never drawn
/// (six overlapping circles came back as nothing, the import's every path failed); it now holds the curves as drawn, each
/// copy whole, so a cutter cuts what was drawn and a round trip reads back the same curves and the same faces.
/// </summary>
public sealed class CrossingOutlineTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<SketchValue> Made(string drawing)
    {
        var sketch = Sketch(drawing);
        return Assert.IsType<SketchValue>((await new Evaluator().Evaluate(Linked(sketch), Token))[sketch.Id]);
    }

    private static Outline Of(SketchValue sketch) => Outlines.Of(sketch.Sketch, sketch.Frame ?? Frame3D.XY, "The sketch", ExportSettings.Default);

    [Fact]
    public async Task A_pattern_whose_copies_overlap_is_written_as_each_copy_whole_and_reads_back_the_same()
    {
        // A rim of radius 30 and six holes of radius 12, 20 from its middle: each hole overlaps its neighbours, so the
        // sketch's curves cross and it warns so; its faces are the 25 regions they make.
        var sketch = await Made("circle rim (0, 0) 30\nfix rim\ncircle hole (20, 0) 12\nfix hole\npattern-circle ring of hole count 6 about origin");
        Assert.Contains(sketch.Warnings, w => w.Code == "swarf.sketch-curves-cross");
        var outline = Of(sketch);

        // Seven circles, each as drawn: the rim, 60π round, and six holes, 24π each.
        var length = (60 * Math.PI) + (6 * 24 * Math.PI);
        var dxf = OutlineExportTests.ReadDxfFile(Outlines.Dxf(outline, ExportSettings.Default, Token).Data);
        Assert.Equal(Enumerable.Repeat("CIRCLE", 7), dxf.Kinds);
        Assert.Equal(length, dxf.Length, 6);
        var svg = OutlineExportTests.ReadSvgFile(Outlines.Svg(outline));
        Assert.Equal(7, svg.Areas.Count);
        Assert.Equal(6, svg.Areas.Count(a => Math.Abs(a - (144 * Math.PI)) < 1e-6));
        Assert.Single(svg.Areas, a => Math.Abs(a - (900 * Math.PI)) < 1e-6);
        Assert.Equal(length, svg.Length, 6);

        // Read back, the same curves cut into the same faces, as many and of the same area, and edges of the same length.
        foreach (var data in new[] { Outlines.Svg(outline), Outlines.Dxf(outline, ExportSettings.Default, Token).Data })
        {
            var drawing = data[0] == (byte)'<' ? SvgReader.Read(data, Token) : DxfReader.Read(data, null, Token);
            var back = Assert.IsType<SketchValue>(DrawingSketch.Build(drawing, "back", Token));
            Assert.Equal(sketch.Sketch.Faces().Count, back.Sketch.Faces().Count);
            Assert.Equal(sketch.Sketch.Area, back.Sketch.Area, 4);
            Assert.Equal(sketch.Sketch.Edges().Count, back.Sketch.Edges().Count);
            Assert.Equal(sketch.Sketch.Edges().Sum(e => e.Length), back.Sketch.Edges().Sum(e => e.Length), 6);
        }
    }

    [Fact]
    public async Task A_line_drawn_across_a_rectangle_and_an_arc_are_each_written_whole()
    {
        // A 40 × 20 rectangle with a line across it from (−30, 0) to (30, 0), crossing its two short sides: five lines as
        // drawn (120 round and 60 across), never the pieces they are cut into, nor the line between the two faces it
        // parts the rectangle into again, where the line itself is (a cutter would cut it twice).
        var across = await Made(string.Join('\n', "line a (-20, -10) (20, -10)", "line b (20, -10) (20, 10)", "line c (20, 10) (-20, 10)", "line d (-20, 10) (-20, -10)",
                                            "fix a", "fix b", "fix c", "fix d", "line l (-30, 0) (30, 0)", "fix l"));
        var dxf = OutlineExportTests.ReadDxfFile(Outlines.Dxf(Of(across), ExportSettings.Default, Token).Data);
        Assert.Equal(Enumerable.Repeat("LINE", 5), dxf.Kinds);
        Assert.Equal(180, dxf.Length, 6);

        // A half circle of radius 10 with a line up through its top: one arc, 10π, and one line, 25.
        var arc = await Made(string.Join('\n', "arc a (0, 0) (10, 0) (-10, 0)", "fix a", "line l (0, -5) (0, 20)", "fix l"));
        var written = OutlineExportTests.ReadDxfFile(Outlines.Dxf(Of(arc), ExportSettings.Default, Token).Data);
        Assert.Equal(["ARC", "LINE"], written.Kinds.Order(StringComparer.Ordinal));
        Assert.Equal((10 * Math.PI) + 25, written.Length, 6);
        Assert.Equal((10 * Math.PI) + 25, OutlineExportTests.ReadSvgFile(Outlines.Svg(Of(arc))).Length, 6);
    }
}
