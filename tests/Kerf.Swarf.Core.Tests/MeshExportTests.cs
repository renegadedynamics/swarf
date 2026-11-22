using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Values;
using Shape = Kerf.Topology.Shape;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// STL and 3MF as Swarf writes them, read back by readers of the tests' own (and Kerf's STL reader), never by the writer:
/// a 3MF to the core specification's structure (its content types, its relationship, objects and build items, millimetres),
/// each body its own named object, each mesh closed and facing out, and within the tolerance of the true surface.
/// </summary>
public sealed class MeshExportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A 3MF read as the specification lays it out; fails the test where it doesn't.</summary>
    internal sealed record Read3mf(string Unit, IReadOnlyList<(int Id, string? Name, double[] Points, int[] Triangles)> Objects, IReadOnlyList<int> Items);

    internal static Read3mf Read3Mf(byte[] data)
    {
        using var zip = new ZipArchive(new MemoryStream(data));
        // OPC: the content types name the model's type, and the root relationship points at the model part.
        var types = XDocument.Load(zip.GetEntry("[Content_Types].xml")!.Open());
        XNamespace ct = "http://schemas.openxmlformats.org/package/2006/content-types";
        Assert.Contains(types.Root!.Elements(ct + "Default"),
                        d => (string?)d.Attribute("Extension") == "model" && (string?)d.Attribute("ContentType") == "application/vnd.ms-package.3dmanufacturing-3dmodel+xml");
        Assert.Contains(types.Root!.Elements(ct + "Default"), d => (string?)d.Attribute("Extension") == "rels");
        var rels = XDocument.Load(zip.GetEntry("_rels/.rels")!.Open());
        XNamespace r = "http://schemas.openxmlformats.org/package/2006/relationships";
        var start = Assert.Single(rels.Root!.Elements(r + "Relationship"));
        Assert.Equal("http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel", (string?)start.Attribute("Type"));
        var target = ((string)start.Attribute("Target")!).TrimStart('/');
        var model = XDocument.Load(zip.GetEntry(target)!.Open());

        XNamespace m = "http://schemas.microsoft.com/3dmanufacturing/core/2015/02";
        Assert.Equal(m + "model", model.Root!.Name);
        var objects = new List<(int, string?, double[], int[])>();
        foreach (var o in model.Root.Element(m + "resources")!.Elements(m + "object"))
        {
            var mesh = o.Element(m + "mesh")!;
            double[] points = [.. mesh.Element(m + "vertices")!.Elements(m + "vertex")
                                      .SelectMany(v => new[] { (string)v.Attribute("x")!, (string)v.Attribute("y")!, (string)v.Attribute("z")! })
                                      .Select(t => double.Parse(t, NumberStyles.Float, CultureInfo.InvariantCulture))];
            int[] triangles = [.. mesh.Element(m + "triangles")!.Elements(m + "triangle")
                                      .SelectMany(t => new[] { (int)t.Attribute("v1")!, (int)t.Attribute("v2")!, (int)t.Attribute("v3")! })];
            Assert.All(triangles, i => Assert.InRange(i, 0, points.Length / 3 - 1));
            objects.Add(((int)o.Attribute("id")!, (string?)o.Attribute("name"), points, triangles));
        }

        Assert.Equal(objects.Count, objects.Select(o => o.Item1).Distinct().Count());
        var items = model.Root.Element(m + "build")!.Elements(m + "item").Select(i => (int)i.Attribute("objectid")!).ToList();
        Assert.All(items, id => Assert.Contains(objects, o => o.Item1 == id));
        Assert.All(model.Root.Element(m + "build")!.Elements(m + "item"), i => Assert.Null(i.Attribute("transform"))); // where the model has it
        return new Read3mf((string?)model.Root.Attribute("unit") ?? "millimeter", objects, items);
    }

    /// <summary>The volume a mesh encloses, and how many of its edges aren't between two triangles running opposite ways.</summary>
    internal static (double Volume, int Open) Closed(double[] p, int[] t)
    {
        double volume = 0;
        var edges = new Dictionary<(int, int), int>();
        for (var i = 0; i < t.Length; i += 3)
        {
            int a = 3 * t[i], b = 3 * t[i + 1], c = 3 * t[i + 2];
            volume += (p[a] * (p[b + 1] * p[c + 2] - p[b + 2] * p[c + 1]) - p[a + 1] * (p[b] * p[c + 2] - p[b + 2] * p[c]) + p[a + 2] * (p[b] * p[c + 1] - p[b + 1] * p[c])) / 6;
            for (var k = 0; k < 3; k++)
            {
                var e = (t[i + k], t[i + (k + 1) % 3]);
                edges[e] = edges.GetValueOrDefault(e) + 1;
            }
        }

        return (volume, edges.Count(e => e.Value != 1 || edges.GetValueOrDefault((e.Key.Item2, e.Key.Item1)) != 1));
    }

    /// <summary>A binary STL's triangles as points, read byte by byte to its layout.</summary>
    internal static (int Count, double Volume) ReadStl(byte[] data)
    {
        Assert.False(System.Text.Encoding.ASCII.GetString(data, 0, 5) == "solid"); // never taken for text
        var count = BitConverter.ToUInt32(data, 80);
        Assert.Equal(84 + 50 * count, (uint)data.Length);
        double volume = 0;
        for (var t = 0; t < count; t++)
        {
            var at = 84 + 50 * t + 12;
            double V(int corner, int axis) => BitConverter.ToSingle(data, at + 12 * corner + 4 * axis);
            volume += (V(0, 0) * (V(1, 1) * V(2, 2) - V(1, 2) * V(2, 1)) - V(0, 1) * (V(1, 0) * V(2, 2) - V(1, 2) * V(2, 0)) + V(0, 2) * (V(1, 0) * V(2, 1) - V(1, 1) * V(2, 0))) / 6;
        }

        return ((int)count, volume);
    }

    private static Part TwoBodies() =>
        new(new Shape[] { new Box(30, 20, 10).Shape, (new Location(new Kerf.Geometry.Point3D(50, 0, 0)) * new Cylinder(8, 12)).Shape });

    [Fact]
    public void Each_body_is_its_own_named_object_in_a_3MF_that_reads_back_to_the_specification()
    {
        var part = TwoBodies();
        var solids = part.Solids();
        var target = new ExportTarget(new("n"), "The parts", part, [new("base", solids[0]), new("lid", solids[1])]);
        var file = ShapeExport.Write(target, ShapeFormat.ThreeMf, ExportSettings.Default, cancellationToken: Token);

        var read = Read3Mf(file.Data);
        Assert.Equal("millimeter", read.Unit);
        Assert.Equal(["base", "lid"], read.Objects.Select(o => o.Name));
        Assert.Equal(2, read.Items.Count);
        Assert.Equal(2, file.Bodies);
        Assert.Equal(read.Objects.Sum(o => o.Triangles.Length / 3), file.Triangles);
        for (var i = 0; i < 2; i++)
        {
            var (volume, open) = Closed(read.Objects[i].Points, read.Objects[i].Triangles);
            Assert.Equal(0, open);
            var exact = solids[i].Volume;
            // No facet further off than the tolerance: the volume is within the tolerance times the area.
            Assert.InRange(volume, exact - 0.01 * solids[i].Area, exact + 1e-6);
        }

        Assert.Empty(file.Warnings);
    }

    [Fact]
    public void An_STL_holds_every_body_and_reads_back_by_the_tests_reader_and_by_Kerfs()
    {
        var part = TwoBodies();
        var file = ShapeExport.Write(part, new("n"), "The parts", ShapeFormat.Stl, ExportSettings.Default, Token);
        var (count, volume) = ReadStl(file.Data);
        Assert.Equal(file.Triangles, count);
        Assert.InRange(volume, part.Volume - 0.01 * part.Area, part.Volume + 1e-6);

        var kerf = Kerf.Exchange.Stl.Read(new MemoryStream(file.Data), cancellationToken: Token);
        Assert.True(kerf.IsSuccess);
        Assert.Equal(count, kerf.Value.TriangleCount);
    }

    [Fact]
    public void The_tolerance_is_a_distance_whatever_the_size_of_the_part()
    {
        // A small hole on a large plate is meshed as a small hole on a small one: the distance, not a share of the size.
        var small = new Cylinder(1.5, 5);
        var far = new Part(new Shape[] { small.Shape, (new Location(new Kerf.Geometry.Point3D(990, 0, 0)) * new Box(10, 10, 5)).Shape });
        int Sides(Part p) => ShapeExport.Write(new ExportTarget(new("n"), "it", p, [new(null, p.Solids()[0])]), ShapeFormat.Stl, ExportSettings.Default, cancellationToken: Token).Triangles;
        Assert.Equal(Sides(new Part(small.Shape)), Sides(far));

        // Finer is more triangles, by about √2 from 0.02 mm to 0.01 mm on a curved part.
        var round = new Part(new Cylinder(40, 10).Shape);
        var fine = ShapeExport.Write(round, new("n"), "it", ShapeFormat.Stl, ExportSettings.Default, Token).Triangles;
        var coarse = ShapeExport.Write(round, new("n"), "it", ShapeFormat.Stl, ExportSettings.Default with { Tolerance = Mm(0.02) }, Token).Triangles;
        Assert.InRange(fine / (double)coarse, 1.2, 1.6);
    }

    [Fact]
    public void A_file_is_the_same_byte_for_byte_in_any_culture_and_at_any_time()
    {
        var part = TwoBodies();
        var target = new ExportTarget(new("n"), "it", part, [new("a, b & <c>", part.Solids()[0]), new("lid", part.Solids()[1])]);
        var before = CultureInfo.CurrentCulture;
        byte[] Write(ShapeFormat f) => ShapeExport.Write(target, f, ExportSettings.Default, cancellationToken: Token).Data;
        var (threeMf, stl, step) = (Write(ShapeFormat.ThreeMf), Write(ShapeFormat.Stl), Write(ShapeFormat.Step));
        try
        {
            // A decimal comma would be a silent wrong result in a file read anywhere else.
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.Equal(threeMf, Write(ShapeFormat.ThreeMf));
            Assert.Equal(stl, Write(ShapeFormat.Stl));
            Assert.Equal(step, Write(ShapeFormat.Step));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        Assert.Contains(ShapeExport.StepTimestamp, System.Text.Encoding.Latin1.GetString(step));
        Assert.Equal("a, b & <c>", Read3Mf(threeMf).Objects[0].Name); // a name as it is, escaped by the writer
    }

    [Fact]
    public void A_tolerance_that_would_take_too_many_triangles_is_refused_with_what_to_do()
    {
        var huge = new Part(new Sphere(500).Shape);
        var refused = Assert.Throws<ShapeExportException>(() =>
            ShapeExport.Write(huge, new("n"), "The ball", ShapeFormat.Stl, new ExportSettings(Mm(0.00001), Deg(15)), Token));
        Assert.Equal("swarf.export-too-fine", refused.Code);
        Assert.Contains("coarser", refused.Try);
    }

    [Fact]
    public void A_mesh_is_checked_closed_and_facing_out()
    {
        // The checks themselves: a closed tetrahedron, one with a face missing, and one turned inside out.
        float[] p = [0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1];
        int[] closed = [0, 2, 1, 0, 1, 3, 1, 2, 3, 0, 3, 2];
        Assert.Equal(0, BodyMeshes.OpenEdges(closed));
        Assert.Equal(1.0 / 6, BodyMeshes.Volume(p, closed), 9);
        Assert.Equal(3, BodyMeshes.OpenEdges(closed[..9]));
        int[] inverted = [0, 1, 2, 0, 3, 1, 1, 3, 2, 0, 2, 3];
        Assert.Equal(-1.0 / 6, BodyMeshes.Volume(p, inverted), 9);
    }

    [Fact]
    public void Every_body_hidden_is_refused_saying_how_to_show_one()
    {
        var part = TwoBodies();
        var refused = Assert.Throws<ShapeExportException>(() =>
            ShapeExport.Write(new ExportTarget(new("n"), "The parts", part, []), ShapeFormat.ThreeMf, ExportSettings.Default, cancellationToken: Token));
        Assert.Equal("swarf.export-all-hidden", refused.Code);
    }

    [Fact]
    public void An_export_can_be_cancelled_and_says_how_far_it_has_got()
    {
        var part = TwoBodies();
        var target = new ExportTarget(new("n"), "it", part, [new("base", part.Solids()[0]), new("lid", part.Solids()[1])]);
        var said = new List<ExportProgress>();
        ShapeExport.Write(target, ShapeFormat.ThreeMf, ExportSettings.Default, new Reports(said), Token);
        Assert.Equal([new(1, 2, "base"), new(2, 2, "lid")], said);

        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => ShapeExport.Write(target, ShapeFormat.ThreeMf, ExportSettings.Default, cancellationToken: cancel.Token));
    }

    // Reported at once, on the thread that reports (Progress<T> would post to a context).
    private sealed class Reports(List<ExportProgress> said) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value) => said.Add(value);
    }
}
