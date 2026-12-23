using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Values;
using Xunit;
using Kerf.Geometry;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A sketch's patterns and offsets written as SVG and DXF (C20, C27): the copies and the offset's curves come out as
/// ordinary geometry, read back by the outline tests' own readers and checked against figures worked by hand.
/// </summary>
public sealed class SketchPatternOutlineTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<SketchValue> Kept(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "files", "4", "forms", name + ".swarf");
        var graph = Files.GraphFile.Read(await File.ReadAllBytesAsync(path, Token));
        var results = await new Evaluation.Evaluator().Evaluate(graph, Token);
        return Assert.IsType<SketchValue>(results[graph.Nodes[0].Id]);
    }

    [Fact]
    public async Task A_line_pattern_of_holes_comes_out_as_a_plate_and_five_circles()
    {
        // A plate 60 × 20 and five holes of radius 3: perimeter 160 and 5 · 6π; areas 1200 less the holes, and each 9π.
        var sketch = await Kept("sketch-with-a-line-pattern-extruded");
        var outline = Outlines.Of(sketch.Sketch, sketch.Frame ?? Frame3D.XY, "The sketch", ExportSettings.Default);
        var dxf = OutlineExportTests.ReadDxfFile(Outlines.Dxf(outline, ExportSettings.Default, Token).Data);
        Assert.Equal(5, dxf.Kinds.Count(k => k == "CIRCLE"));
        Assert.Equal(4, dxf.Kinds.Count(k => k == "LINE"));
        Assert.Equal(160 + 5 * 6 * Math.PI, dxf.Length, 6);
        var svg = OutlineExportTests.ReadSvgFile(Outlines.Svg(outline));
        Assert.Equal(160 + 5 * 6 * Math.PI, svg.Length, 6);
        Assert.Equal(5, svg.Areas.Count(a => Math.Abs(a - 9 * Math.PI) < 1e-6));
    }

    [Fact]
    public async Task A_circle_pattern_comes_out_as_its_rim_and_six_holes()
    {
        // A rim of radius 30 and six holes of radius 2: length 60π + 6 · 4π.
        var sketch = await Kept("sketch-with-a-circle-pattern-extruded");
        var outline = Outlines.Of(sketch.Sketch, sketch.Frame ?? Frame3D.XY, "The sketch", ExportSettings.Default);
        var dxf = OutlineExportTests.ReadDxfFile(Outlines.Dxf(outline, ExportSettings.Default, Token).Data);
        Assert.Equal(7, dxf.Kinds.Count(k => k == "CIRCLE"));
        Assert.Equal(60 * Math.PI + 24 * Math.PI, dxf.Length, 6);
        var svg = OutlineExportTests.ReadSvgFile(Outlines.Svg(outline));
        Assert.Equal(6, svg.Areas.Count(a => Math.Abs(a - 4 * Math.PI) < 1e-6));
        Assert.Contains(svg.Areas, a => Math.Abs(a - 900 * Math.PI) < 1e-6);
    }

    [Fact]
    public async Task An_offset_comes_out_as_its_curves_beside_what_it_offsets()
    {
        // A 40 × 20 rectangle and its offset 2 outside, sharp: 44 × 24; lengths 120 and 136, eight lines.
        var sketch = await Kept("sketch-with-an-offset-extruded");
        var outline = Outlines.Of(sketch.Sketch, sketch.Frame ?? Frame3D.XY, "The sketch", ExportSettings.Default);
        var dxf = OutlineExportTests.ReadDxfFile(Outlines.Dxf(outline, ExportSettings.Default, Token).Data);
        Assert.Equal(8, dxf.Kinds.Count(k => k == "LINE"));
        Assert.Equal(120 + 136, dxf.Length, 6);
        var svg = OutlineExportTests.ReadSvgFile(Outlines.Svg(outline));
        Assert.Contains(svg.Areas, a => Math.Abs(a - 44 * 24) < 1e-6 || Math.Abs(a - (44 * 24 - 800)) < 1e-6);
        Assert.Contains(svg.Areas, a => Math.Abs(a - 800) < 1e-6);
    }
}
