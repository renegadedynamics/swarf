using System.Globalization;
using System.Xml.Linq;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Edge = Kerf.Topology.Edge;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Geometry;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// SVG and DXF of a flat outline, read back by the tests' own readers: the SVG's path taken apart command by command, the
/// DXF's entities pair by pair, their lengths and areas compared with the shape's own, at true size in millimetres.
/// </summary>
public sealed class OutlineExportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>An SVG's paths: the length of all of them, each subpath's enclosed area, its size, and its commands.</summary>
    internal sealed record ReadSvg(double Length, IReadOnlyList<double> Areas, string Width, string Height, string ViewBox, string Commands);

    internal static ReadSvg ReadSvgFile(byte[] data)
    {
        var svg = XDocument.Parse(System.Text.Encoding.UTF8.GetString(data));
        XNamespace ns = "http://www.w3.org/2000/svg";
        double length = 0;
        var areas = new List<double>();
        var commands = new System.Text.StringBuilder();
        foreach (var path in svg.Descendants(ns + "path"))
        {
            var t = ((string)path.Attribute("d")!).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            double D(int i) => double.Parse(t[i], NumberStyles.Float, CultureInfo.InvariantCulture);
            (double X, double Y) at = (0, 0);
            double area = 0;
            for (var i = 0; i < t.Length;)
            {
                commands.Append(t[i]);
                switch (t[i])
                {
                    case "M":
                        if (i > 0)
                        {
                            areas.Add(Math.Abs(area));
                            area = 0;
                        }

                        at = (D(i + 1), -D(i + 2)); // Y back to the model's, up
                        i += 3;
                        break;
                    case "L":
                    {
                        var to = (D(i + 1), -D(i + 2));
                        length += Math.Sqrt(Math.Pow(to.Item1 - at.X, 2) + Math.Pow(to.Item2 - at.Y, 2));
                        area += (at.X * to.Item2 - to.Item1 * at.Y) / 2;
                        at = to;
                        i += 3;
                        break;
                    }

                    case "A":
                    {
                        var r = D(i + 1);
                        Assert.Equal(r, D(i + 2)); // a circle's arc
                        var large = t[i + 4] == "1";
                        var counterClockwise = t[i + 5] == "0"; // in the model, Y up
                        var to = (D(i + 6), -D(i + 7));
                        var chord = Math.Sqrt(Math.Pow(to.Item1 - at.X, 2) + Math.Pow(to.Item2 - at.Y, 2));
                        var small = 2 * Math.Asin(Math.Min(1, chord / (2 * r)));
                        var angle = large ? 2 * Math.PI - small : small;
                        length += r * angle;
                        // The chord's share, then the circular segment's on the side the arc bulges.
                        area += (at.X * to.Item2 - to.Item1 * at.Y) / 2 + (counterClockwise ? 1 : -1) * r * r / 2 * (angle - Math.Sin(angle));
                        at = to;
                        i += 8;
                        break;
                    }

                    default:
                        throw new InvalidOperationException($"A command the reader doesn't know: {t[i]}");
                }
            }

            areas.Add(Math.Abs(area));
        }

        var root = svg.Root!;
        return new ReadSvg(length, areas, (string)root.Attribute("width")!, (string)root.Attribute("height")!, (string)root.Attribute("viewBox")!, commands.ToString());
    }

    /// <summary>A DXF's entities, read as its group codes and values, two lines each, whatever the line ends.</summary>
    internal static (IReadOnlyList<string> Kinds, double Length, int Units) ReadDxfFile(byte[] data)
    {
        var lines = System.Text.Encoding.UTF8.GetString(data).Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        var pairs = new List<(int Code, string Value)>();
        for (var i = 0; i + 1 < lines.Count; i += 2)
        {
            pairs.Add((int.Parse(lines[i].Trim(), CultureInfo.InvariantCulture), lines[i + 1].Trim()));
        }

        var units = pairs.SkipWhile(p => p != (9, "$INSUNITS")).Skip(1).First().Value;
        var entities = pairs.SkipWhile(p => p != (2, "ENTITIES")).Skip(1).TakeWhile(p => p != (0, "ENDSEC")).ToList();
        var kinds = new List<string>();
        double length = 0;
        for (var i = 0; i < entities.Count; i++)
        {
            if (entities[i].Code != 0)
            {
                continue;
            }

            var kind = entities[i].Value;
            kinds.Add(kind);
            var fields = entities.Skip(i + 1).TakeWhile(p => p.Code != 0).GroupBy(p => p.Code).ToDictionary(g => g.Key, g => g.First().Value);
            double F(int code) => double.Parse(fields[code], NumberStyles.Float, CultureInfo.InvariantCulture);
            length += kind switch
            {
                "LINE" => Math.Sqrt(Math.Pow(F(11) - F(10), 2) + Math.Pow(F(21) - F(20), 2)),
                "CIRCLE" => 2 * Math.PI * F(40),
                "ARC" => F(40) * (((F(51) - F(50)) % 360 + 360) % 360) * Math.PI / 180,
                _ => 0,
            };
        }

        return (kinds, length, int.Parse(units, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void A_plate_with_a_hole_is_written_at_true_size_as_lines_and_a_circle()
    {
        var plate = new Rectangle(40, 20) - (Placement.At(new Kerf.Geometry.Point3D(10, 0, 0)) * new Circle(3)).Shape;
        var outline = Outlines.Of(plate, Frame3D.XY, "The plate", ExportSettings.Default);
        var svg = ReadSvgFile(Outlines.Svg(outline));
        Assert.Equal(120 + 6 * Math.PI, svg.Length, 6);
        Assert.Equal("40.0254mm", svg.Width);
        Assert.Equal("20.0254mm", svg.Height);
        Assert.Equal("-20.0127 -10.0127 40.0254 20.0254", svg.ViewBox);
        Assert.DoesNotContain(svg.Commands.Distinct(), c => c is not ('M' or 'L' or 'A'));
        Assert.Contains(svg.Areas, a => Math.Abs(a - 800) < 1e-6);
        Assert.Contains(svg.Areas, a => Math.Abs(a - 9 * Math.PI) < 1e-6);

        var (data, notes) = Outlines.Dxf(outline, ExportSettings.Default, Token);
        var dxf = ReadDxfFile(data);
        Assert.Equal(4, dxf.Units); // millimetres
        Assert.Equal(["CIRCLE", "LINE", "LINE", "LINE", "LINE"], dxf.Kinds.Order(StringComparer.Ordinal));
        Assert.Equal(120 + 6 * Math.PI, dxf.Length, 6);
        Assert.Empty(notes);
        Assert.Empty(outline.Notes);
        // No number of the outline in either file has an exponent, which some cutters' programs can't read. (The DXF's
        // header holds AutoCAD's own placeholder extents, 1E+20, as AutoCAD writes them: every reader takes those.)
        var exponent = new System.Text.RegularExpressions.Regex(@"\d[eE][+-]?\d");
        var text = System.Text.Encoding.UTF8.GetString(data);
        var entities = text[System.Text.RegularExpressions.Regex.Match(text, @"\n\s*2\r?\nENTITIES").Index..];
        Assert.DoesNotMatch(exponent, entities[..entities.IndexOf("ENDSEC", StringComparison.Ordinal)]);
        Assert.DoesNotMatch(exponent, System.Text.Encoding.UTF8.GetString(Outlines.Svg(outline)));
    }

    [Fact]
    public void A_slots_arcs_are_written_as_arcs_turning_the_right_way()
    {
        var slot = new SlotOverall(40, 10);
        var outline = Outlines.Of(slot, Frame3D.XY, "The slot", ExportSettings.Default);
        var svg = ReadSvgFile(Outlines.Svg(outline));
        Assert.Equal(60 + 10 * Math.PI, svg.Length, 6);
        // One path, joined end to end; its area is the slot's only if each arc bulges the right way.
        Assert.Equal(300 + 25 * Math.PI, Assert.Single(svg.Areas), 6);
        var dxf = ReadDxfFile(Outlines.Dxf(outline, ExportSettings.Default, Token).Data);
        // Kerf's slot is its edges as it makes them (each side may be two lines): arcs as arcs, lines as lines, no points.
        Assert.Equal(2, dxf.Kinds.Count(k => k == "ARC"));
        Assert.All(dxf.Kinds, k => Assert.True(k is "ARC" or "LINE", k));
        Assert.Equal(60 + 10 * Math.PI, dxf.Length, 6);
    }

    [Fact]
    public void An_arc_knows_which_way_it_turns()
    {
        // A quarter of a circle counter-clockwise from 0° to 90°, and three quarters from 90° round to 0°.
        var quarter = global::Kerf.Construction.ShapeFactory.FromCurve(TrimmedCurve3D.Arc(new Circle3D(Frame3D.XY, 10), Angle.FromDegrees(0), Angle.FromDegrees(90)).Value).Value;
        var (q, kind, exact) = Outlines.Segment(quarter, 0.01);
        Assert.Equal(("arc", true), (kind, exact));
        Assert.Equal(Math.PI / 2, Assert.IsType<Arc2D>(q).Sweep, 9);
        var most = global::Kerf.Construction.ShapeFactory.FromCurve(TrimmedCurve3D.Arc(new Circle3D(Frame3D.XY, 10), Angle.FromDegrees(90), Angle.FromDegrees(360)).Value).Value;
        Assert.Equal(3 * Math.PI / 2, Assert.IsType<Arc2D>(Outlines.Segment(most, 0.01).Segment).Sweep, 9);
    }

    [Fact]
    public void An_ellipse_is_exact_in_DXF_and_points_in_SVG_said_with_the_tolerance()
    {
        var oval = new Ellipse(20, 10);
        var outline = Outlines.Of(oval, Frame3D.XY, "The oval", ExportSettings.Default);
        var note = Assert.Single(outline.Notes);
        Assert.Equal("swarf.curve-approximated", note.Code);
        Assert.Contains("0.01 mm", note.Message);
        Assert.Empty(outline.NotExactInDxf);
        var dxf = ReadDxfFile(Outlines.Dxf(outline, ExportSettings.Default, Token).Data);
        Assert.Equal(["ELLIPSE"], dxf.Kinds);

        // The points are within the tolerance: the polygon's length is a little short of the ellipse's, by no more.
        var svg = ReadSvgFile(Outlines.Svg(outline));
        var perimeter = oval.Edges()[0].Length;
        Assert.InRange(svg.Length, perimeter - 0.01 * 10, perimeter + 1e-9);
        var file = Outlines.Write(outline, new NodeId("n"), ShapeFormat.Dxf, ExportSettings.Default, Token);
        Assert.Empty(file.Warnings); // DXF holds it exactly: SVG's note isn't carried over
    }

    [Fact]
    public void A_shape_not_in_its_plane_is_refused()
    {
        var box = new Box(10, 10, 10);
        var refused = Assert.Throws<ShapeExportException>(() => Outlines.Of(box, Frame3D.XY, "The box", ExportSettings.Default));
        Assert.Equal("swarf.export-not-flat", refused.Code);
    }

    [Fact]
    public void An_outline_is_the_same_byte_for_byte_in_any_culture()
    {
        var outline = Outlines.Of(new SlotOverall(40.5, 10.25), Frame3D.XY, "The slot", ExportSettings.Default);
        var (svg, dxf) = (Outlines.Svg(outline), Outlines.Dxf(outline, ExportSettings.Default, Token).Data);
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Assert.Equal(svg, Outlines.Svg(outline));
            Assert.Equal(dxf, Outlines.Dxf(outline, ExportSettings.Default, Token).Data);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        Assert.DoesNotContain(",", System.Text.Encoding.UTF8.GetString(svg).Split('"').Where((_, i) => i % 2 == 1 && i > 6));
    }

    [Fact]
    public void A_sketch_written_where_it_is_drawn_reads_in_its_own_plane()
    {
        // A sketch on a plane up and turned is written as it is drawn on that plane, not as seen from above.
        var plane = Frame3D.At(new Kerf.Geometry.Point3D(5, 5, 30), new Kerf.Geometry.Vector3D(0, 1, 0), new Kerf.Geometry.Vector3D(1, 0, 0));
        var drawn = Placement.FromFrame(plane) * new Rectangle(40, 20);
        var svg = ReadSvgFile(Outlines.Svg(Outlines.Of(drawn, plane, "The sketch", ExportSettings.Default)));
        Assert.Equal("40.0254mm", svg.Width);
        Assert.Equal(800, Assert.Single(svg.Areas), 6);
    }

    /// <summary>A DXF's ELLIPSE entities' areas, π·a·b, from the major axis's end (11, 21) and the ratio of the axes (40).</summary>
    private static List<double> EllipseAreas(byte[] data)
    {
        var lines = System.Text.Encoding.UTF8.GetString(data).Split('\n').Select(l => l.Trim()).ToList();
        var areas = new List<double>();
        for (var i = 0; i + 1 < lines.Count; i += 2)
        {
            if (lines[i] != "0" || lines[i + 1] != "ELLIPSE")
            {
                continue;
            }

            var fields = new Dictionary<string, double>();
            for (var j = i + 2; j + 1 < lines.Count && lines[j] != "0"; j += 2)
            {
                if (double.TryParse(lines[j + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                {
                    fields.TryAdd(lines[j], v);
                }
            }

            var major = Math.Sqrt(fields["11"] * fields["11"] + fields["21"] * fields["21"]);
            areas.Add(Math.PI * major * major * fields["40"]);
        }

        return areas;
    }

    [Theory]
    [InlineData("sketch-with-an-ellipse-extruded", "ELLIPSE", "ellipse")]
    [InlineData("sketch-with-a-spline-extruded", "SPLINE", "spline")]
    public async Task A_sketchs_ellipse_and_spline_are_exact_in_DXF_and_points_within_the_tolerance_in_SVG(string name, string entity, string kind)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "files", "4", "forms", name + ".swarf");
        var graph = Files.GraphFile.Read(await File.ReadAllBytesAsync(path, Token));
        var results = await new Evaluation.Evaluator().Evaluate(graph, Token);
        var sketch = Assert.IsType<SketchValue>(results[graph.Nodes[0].Id]);
        var settings = graph.Settings.Export;
        var outline = Outlines.Of(sketch.Sketch, sketch.Frame ?? Frame3D.XY, "The sketch", settings);
        var edge = Assert.Single(sketch.Sketch.Edges());

        // DXF: the curve as one entity of its own kind, never as lines.
        var dxf = ReadDxfFile(Outlines.Dxf(outline, settings, Token).Data);
        Assert.Equal([entity], dxf.Kinds);
        if (entity == "ELLIPSE")
        {
            Assert.Equal(Math.PI * 20 * 5, Assert.Single(EllipseAreas(Outlines.Dxf(outline, settings, Token).Data)), 6); // π·a·b, a 20, b 5
            Assert.Equal(Math.PI * 20 * 5, sketch.Sketch.Area, 6);
        }

        // SVG: points along it, none further off than the tolerance, so its length and area fall short by no more, said.
        var svg = ReadSvgFile(Outlines.Svg(outline));
        Assert.InRange(svg.Length, edge.Length - settings.Millimetres * edge.Length / 2, edge.Length + 1e-9);
        Assert.InRange(Assert.Single(svg.Areas), sketch.Sketch.Area - settings.Millimetres * edge.Length, sketch.Sketch.Area + settings.Millimetres * edge.Length);
        var note = Assert.Single(outline.Notes);
        Assert.Equal("swarf.curve-approximated", note.Code);
        Assert.Contains($"1 {kind}", note.Message);
        Assert.Empty(Outlines.Write(outline, graph.Nodes[0].Id, ShapeFormat.Dxf, settings, Token).Warnings); // exact in DXF: nothing to say
    }
}
