using Kerf.Meshing;
using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Values;
using Shape = Kerf.Topology.Shape;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Topology;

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
        new(new Shape[] { new Box(30, 20, 10).Shape, (Placement.At(new Kerf.Geometry.Point3D(50, 0, 0)) * new Cylinder(8, 12)).Shape });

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
        var far = new Part(new Shape[] { small.Shape, (Placement.At(new Kerf.Geometry.Point3D(990, 0, 0)) * new Box(10, 10, 5)).Shape });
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
    public void A_tolerance_finer_than_a_thousandth_of_a_millimetre_is_refused_before_anything_is_meshed()
    {
        // 0.0001 mm took 172 s and a million triangles on a ball 20 mm across, for nothing a printer shows.
        var ball = new Part(new Sphere(10).Shape);
        var refused = Assert.Throws<ShapeExportException>(() =>
            ShapeExport.Write(ball, new("n"), "The ball", ShapeFormat.Stl, new ExportSettings(Mm(0.0001), Deg(15)), Token));
        Assert.Equal("swarf.export-too-fine", refused.Code);
        Assert.Contains("0.001 mm or more", refused.Try);
        Assert.Equal("the tolerance must be from 0.001 mm to 10 mm; it is 0.0001 mm", Values.InWords.Plain(ExportSettings.Problem("tolerance", Mm(0.0001))));
        Assert.Null(ExportSettings.Problem("tolerance", Mm(0.001)));
    }

    [Fact]
    public void An_STL_of_bodies_that_meet_says_so_and_a_3MF_of_them_doesnt()
    {
        // An STL is one list of triangles: two boxes sharing an edge give edges of four triangles; sharing a face, a surface
        // on itself; a small box standing on a large one's top, where no point of the meshes is shared, meets by Kerf's
        // distance. A 3MF writes each as an object of its own, so says nothing; bodies apart say nothing either.
        static Shape Cube(double size, double x, double y, double z) => (Placement.At(new Kerf.Geometry.Point3D(x, y, z)) * new Box(size, size, size)).Shape;
        static IReadOnlyList<Notice> Written(ShapeFormat format, Shape a, Shape b) =>
            ShapeExport.Write(new ExportTarget(new("n"), "The parts", new Part(new[] { a, b }), [new("base", a), new("lid", b)]), format, ExportSettings.Default, cancellationToken: Token).Warnings;

        var byEdge = Assert.Single(Written(ShapeFormat.Stl, Cube(10, 0, 0, 0), Cube(10, 10, 10, 0)), w => w.Code == "swarf.export-stl-bodies-meet");
        Assert.StartsWith("Base and lid meet (touch or overlap): an STL holds every body's triangles in one list, so a slicer reads them as one mesh, which touches or runs into itself where they meet (",
                          byEdge.Message, StringComparison.Ordinal);
        Assert.Matches(@"\(\d+ edges? (is|are) each shared by four triangles, two of each body\)\. That isn't a sound mesh, and some slicers mishandle it\.$", byEdge.Message);
        Assert.StartsWith("Export as 3MF instead", byEdge.Try, StringComparison.Ordinal);
        Assert.Contains("join the bodies", byEdge.Try, StringComparison.Ordinal);

        Assert.Single(Written(ShapeFormat.Stl, Cube(10, 0, 0, 0), Cube(10, 10, 0, 0)), w => w.Code == "swarf.export-stl-bodies-meet");
        var standing = Assert.Single(Written(ShapeFormat.Stl, Cube(20, 0, 0, 0), Cube(4, 1.3, 2.7, 12)), w => w.Code == "swarf.export-stl-bodies-meet");
        Assert.DoesNotContain("four triangles", standing.Message, StringComparison.Ordinal);

        Assert.DoesNotContain(Written(ShapeFormat.ThreeMf, Cube(10, 0, 0, 0), Cube(10, 10, 10, 0)), w => w.Code.StartsWith("swarf.export-stl-", StringComparison.Ordinal));
        Assert.DoesNotContain(Written(ShapeFormat.Stl, Cube(10, 0, 0, 0), Cube(10, 10.01, 0, 0)), w => w.Code.StartsWith("swarf.export-stl-", StringComparison.Ordinal));
        Assert.Empty(ShapeExport.Write(TwoBodies(), new("n"), "The parts", ShapeFormat.Stl, ExportSettings.Default, Token).Warnings);
    }

    [Fact]
    public void An_STL_of_bodies_Kerf_cant_prove_meet_or_part_names_them_with_what_Kerf_found()
    {
        // Two 1 mm cubes 1.05e-6 apart: over touching's 1e-6 by Kerf's figure, but Kerf proves a distance only to within its
        // deflection, 1e-7, so they may be 0.95e-6 apart, and touch. Their meshes share no point (single precision holds
        // 0.5 and 0.50000105 apart). Said as not checked, by name, with both figures; never as apart.
        static Shape Cube(double x) => (Placement.At(new Kerf.Geometry.Point3D(x, 0, 0)) * new Box(1, 1, 1)).Shape;
        var (a, b) = (Cube(0), Cube(1 + 1.05e-6));
        var warnings = ShapeExport.Write(new ExportTarget(new("n"), "The parts", new Part(new[] { a, b }), [new("base", a), new("lid", b)]), ShapeFormat.Stl,
                                         ExportSettings.Default, cancellationToken: Token).Warnings;
        Assert.DoesNotContain(warnings, w => w.Code == "swarf.export-stl-bodies-meet");
        var notChecked = Assert.Single(warnings, w => w.Code == "swarf.export-stl-meeting-unchecked");
        Assert.Contains("Kerf couldn't prove whether one pair touches (base and lid, found 0.00000105 mm apart, and may touch)", notChecked.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Meshes_with_no_solid_meet_by_their_points_and_many_pairs_are_named_a_few_at_a_time()
    {
        // Imported meshes have no solid to measure, so meet by the points the file holds: tetrahedra along the x axis, each
        // meeting the next at a corner only, and one far off, which meets nothing; and a tetrahedron on another's slanted
        // face, sharing its three edges.
        static BodyMesh Tetrahedron(string name, float x) =>
            new(name, [x, 0, 0, x + 1, 0, 0, x, 1, 0, x, 0, 1], [0, 2, 1, 0, 1, 3, 1, 2, 3, 0, 3, 2], 0, 1.0 / 6) { Imported = true };

        BodyMesh[] chain = [Tetrahedron("a", 0), Tetrahedron("b", 1), Tetrahedron("c", 2), Tetrahedron("d", 3), Tetrahedron("e", 4), Tetrahedron("far", 40)];
        var said = Assert.Single(BodyMeshes.Meetings(chain, [.. chain.Select(m => m.Name!)], [.. chain.Select(_ => (Shape?)null)], ExportSettings.Default, Token));
        Assert.Equal("swarf.export-stl-bodies-meet", said.Code);
        Assert.Equal("Some bodies (a and b; b and c; c and d; and 1 more pair) meet (touch or overlap): an STL holds every body's triangles in one list, " +
                     "so a slicer reads them as one mesh, which touches or runs into itself where they meet. That isn't a sound mesh, and some slicers mishandle it.", said.Message);
        Assert.Empty(BodyMeshes.Meetings([chain[0], chain[5]], ["a", "far"], [null, null], ExportSettings.Default, Token));
        Assert.Empty(BodyMeshes.Meetings([chain[0]], ["a"], [null], ExportSettings.Default, Token));

        var cap = new BodyMesh("cap", [1, 0, 0, 0, 1, 0, 0, 0, 1, 1, 1, 1], [0, 1, 2, 0, 3, 1, 1, 3, 2, 0, 2, 3], 0, 1.0 / 3) { Imported = true };
        var onFace = Assert.Single(BodyMeshes.Meetings([chain[0], cap], ["a", "cap"], [null, null], ExportSettings.Default, Token));
        Assert.StartsWith("A and cap meet (touch or overlap)", onFace.Message, StringComparison.Ordinal);
        Assert.Contains("(3 edges are each shared by four triangles, two of each body)", onFace.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Kerfs_mesh_warning_is_said_with_its_figures_is_further_only_where_proven()
    {
        // Kerf's meshing.deflection-exceeded read by its numbers, never its words: with none (Kerf 0.10.0-offline.5) as
        // before; with the bound and the point measured, "may be", both figures; "is further" only where Kerf says the point
        // is proven past. An "at least" figure is cut down and a bound up, so neither says more than Kerf proved.
        static string Said(params (string Name, double Value)[] values)
        {
            var d = Kerf.Diagnostic.Warning(MeshDiagnostics.DeflectionExceeded, "Kerf's words.");
            foreach (var (name, value) in values)
            {
                d = d.WithValue(name, value);
            }

            return Values.InWords.Plain(BodyMeshes.OffTolerance(d, "lid", ExportSettings.Default));
        }

        Assert.Equal("Some of lid's faces are meshed further off the true surface than the tolerance of 0.01 mm.", Said());
        Assert.Equal("Some of lid's faces may be meshed further off the true surface than the tolerance of 0.01 mm: Kerf couldn't confirm they're within it. " +
                     "The furthest point of the mesh it measured is 0.009991 mm off it, and Kerf bounds the mesh at about 0.01007 mm.",
                     Said(("largest", 0.0100612), ("measured", 0.00999192), ("tolerance", 0.01)));
        Assert.Equal("Some of lid's faces may be meshed further off the true surface than the tolerance of 0.01 mm: Kerf couldn't confirm they're within it. " +
                     "Kerf bounds the mesh at about 0.0106 mm.",
                     Said(("largest", 0.0106), ("measured", 0), ("tolerance", 0.01)));
        // Measured past the tolerance but not said proven (one measured only from its foot isn't): still "may be".
        Assert.StartsWith("Some of lid's faces may be meshed further", Said(("largest", 0.0107), ("measured", 0.0103), ("tolerance", 0.01)), StringComparison.Ordinal);
        Assert.StartsWith("Some of lid's faces may be meshed further", Said(("largest", 0.0107), ("measured", 0.0103), ("tolerance", 0.01), ("proven", 0)), StringComparison.Ordinal);
        Assert.Equal("Some of lid's faces are meshed further off the true surface than the tolerance of 0.01 mm: " +
                     "a point of the mesh is at least 0.01036 mm off it, and Kerf bounds it at about 0.01062 mm.",
                     Said(("largest", 0.0106101), ("measured", 0.0103699), ("tolerance", 0.01), ("proven", 1)));
    }

    // A step narrower than its facets, which Kerf leaves open in its mesh and in the file it writes, saying nothing (Kerf #225).
    [Theory]
    [InlineData(ShapeFormat.Stl)]
    [InlineData(ShapeFormat.ThreeMf)]
    public void A_mesh_left_open_at_a_narrow_step_is_said(ShapeFormat format)
    {
        static Kerf.Topology.Placement At(double x, double y, double z) => Kerf.Topology.Placement.Translation(x, y, z);
        static Sketch Ring(double r, double z) => At(0, 0, z) * new Ellipse(r, r);
        var up = new Alignment(Align.Center, Align.Center, Align.Minimum);
        var post = (Part)(Kerf.Modeling.Operations.Loft([Ring(16.5, 38), Ring(15.5, 74)]).Value.Part + At(0, 0, 74) * new Cylinder(15.4919, 6, align: up) +
            At(-4, 0, 60) * Kerf.Topology.Placement.Rotation(Kerf.Geometry.Angle.Zero, Kerf.Geometry.Angle.FromDegrees(-62), Kerf.Geometry.Angle.Zero) * new Cylinder(8, 25, align: up));
        var written = ShapeExport.Write(post, new("n"), "The post", format, new ExportSettings(Mm(0.05), Deg(0.25 * 180 / Math.PI)), Token);
        var said = Assert.Single(written.Warnings, w => w.Code == "swarf.mesh-open");
        TestContext.Current.TestOutputHelper?.WriteLine($"{said.Message} | {said.Try}");
    }

    [Fact]
    public void A_mesh_Kerf_cant_confirm_within_its_tolerance_may_be_off_and_one_it_proves_past_is_off()
    {
        // End to end, through Kerf's own measure (Kerf 0.10.0-offline.6, its decisions 10209 and 10210). A cubic whose knot
        // spans are 0.01 long, a bump in a straight edge, lofted to a gentler one 10 mm above (the review's bump loft, closed
        // into a solid): at 0.001 mm Kerf's bound on the mesh is past the tolerance, though no point it measured is, so it
        // "may be" further. (Kerf 0.12's loft is its controlled loft, with surfaces of its own, so its figures moved: the
        // furthest measured 0.0001666 mm to 0.0005168, the bound 0.009655 mm to 0.009869.) The same bump extruded: Kerf finds a point past it and proves it (its value `proven`, from Kerf
        // 0.10.0-offline.8, its decision 11301), so Swarf says it "is" further, with the least it is off and the most.
        static Kerf.Topology.Edge Bump(double z, double width, double height) => new BSpline([P(-10, 0, z), P(-5, 0, z), P(-width, 0, z), P(0, height, z), P(width, 0, z), P(5, 0, z), P(10, 0, z)], [0, 0, 0, 0, 1, 1.01, 1.02, 2, 2, 2, 2], 3).Edge;
        static Kerf.Topology.Wire Closed(Kerf.Topology.Edge bump, double z) => global::Kerf.Construction.ShapeFactory.FromEdgesInAnyOrder([
            bump, global::Kerf.Construction.ShapeFactory.Line(P(10, 0, z), P(10, -5, z)).Value, global::Kerf.Construction.ShapeFactory.Line(P(10, -5, z), P(-10, -5, z)).Value, global::Kerf.Construction.ShapeFactory.Line(P(-10, -5, z), P(-10, 0, z)).Value]).Value;
        static Kerf.Geometry.Point3D P(double x, double y, double z) => new(x, y, z);
        var fine = new ExportSettings(Mm(0.001), Deg(15));

        var loft = Kerf.Modeling.Operations.Loft([(Shape)global::Kerf.Construction.ShapeFactory.FromWire(Closed(Bump(0, 0.05, 3), 0), planarOnly: true, fix: true).Value, (Shape)global::Kerf.Construction.ShapeFactory.FromWire(Closed(Bump(10, 0.5, 1), 10), planarOnly: true, fix: true).Value]).Value.Part;
        var lofted = ShapeExport.Write(loft, new("n"), "The bump", ShapeFormat.Stl, fine, Token);
        var off = Assert.Single(lofted.Warnings, w => w.Code == "swarf.mesh-off-tolerance");
        Assert.Equal("Some of the bump's faces may be meshed further off the true surface than the tolerance of 0.001 mm: Kerf couldn't confirm they're within it. " +
                     "The furthest point of the mesh it measured is 0.0005168 mm off it, and Kerf bounds the mesh at about 0.009869 mm.", off.Message);
        Assert.Contains("may be further", off.Detail, StringComparison.Ordinal); // Kerf's own words, the detail

        var extruded = Kerf.Modeling.Operations.Extrude([global::Kerf.Construction.ShapeFactory.FromWire(Closed(Bump(0, 0.05, 3), 0), planarOnly: true, fix: true).Value], 5).Value;
        var past = Assert.Single(ShapeExport.Write(extruded, new("n"), "The bump", ShapeFormat.Stl, fine, Token).Warnings, w => w.Code == "swarf.mesh-off-tolerance");
        Assert.Equal("Some of the bump's faces are meshed further off the true surface than the tolerance of 0.001 mm: " +
                     "a point of the mesh is at least 0.007258 mm off it, and Kerf bounds it at about 0.007298 mm.", past.Message);
        Assert.Contains("is further", past.Detail, StringComparison.Ordinal);

        // As glTF, where Kerf meshes the solid again as it writes it: the same said, and once.
        foreach (var shape in new[] { loft, extruded })
        {
            string[] Said(ShapeFormat format) => [.. ShapeExport.Write(shape, new("n"), "The bump", format, fine, Token).Warnings.Select(w => w.Code + w.Message)];
            Assert.Equal(Said(ShapeFormat.Stl), Said(ShapeFormat.Gltf));
        }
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

    [Fact]
    public void An_inside_out_mesh_is_refused_by_its_check()
    {
        // A hand-made tetrahedron turned inside out, checked against a solid of positive volume: a slicer would print
        // its inside, so it is refused, never written.
        float[] p = [0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1];
        int[] inverted = [0, 1, 2, 0, 3, 1, 1, 3, 2, 0, 2, 3];
        var mesh = new BodyMesh("lid", p, inverted, BodyMeshes.OpenEdges(inverted), BodyMeshes.Volume(p, inverted));
        var solid = new Box(1, 1, 1).Solids()[0];
        var refused = Assert.Throws<ShapeExportException>(() => BodyMeshes.Check(mesh, solid, "lid", ExportSettings.Default, []));
        Assert.Equal("swarf.mesh-inverted", refused.Code);
    }

    [Fact]
    public async Task No_kept_examples_3MF_holds_an_exponent()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "files", "4");
        foreach (var name in new[] { "bracket", "hole-plate", "spacer", "sketched-link", "constrained-link" })
        {
            var graph = Files.GraphFile.Read(await File.ReadAllBytesAsync(Path.Combine(root, name + ".swarf"), Token));
            var results = await new Evaluation.Evaluator().Evaluate(graph, Token);
            var last = graph.Nodes.Last(n => results.GetValueOrDefault(n.Id) is PartValue);
            var file = ShapeExport.Write(graph, results, ShapeFormat.ThreeMf, last.Id, Token);
            using var zip = new ZipArchive(new MemoryStream(file.Data));
            using var reader = new StreamReader(zip.GetEntry("3D/3dmodel.model")!.Open());
            var xml = await reader.ReadToEndAsync(Token);
            Assert.False(System.Text.RegularExpressions.Regex.IsMatch(xml, "=\"-?[0-9.]+[eE]"), $"{name} holds an exponent");
            Assert.Empty(file.Warnings); // every kept example's mesh passes its checks
        }
    }

    [Fact]
    public async Task A_document_whose_tolerance_is_finer_than_Swarf_meshes_to_opens_and_its_export_says_what_to_set()
    {
        // An earlier draft took any tolerance more than nothing: the document opens, shows its model, and only the
        // export refuses, saying what to set.
        var graph = Linked(Box(10, 10, 10)) with { Settings = Settings.Default with { Export = new ExportSettings(Mm(0.0005), Deg(15)) } };
        var read = Files.GraphFile.Read(System.Text.Encoding.UTF8.GetBytes(Files.GraphFile.Write(graph)));
        Assert.Equal(0.0005, read.Settings.Export.Millimetres);
        Assert.Contains("0.001 mm or more", Values.InWords.Plain(read.Settings.Export.Unmet));
        var results = await new Evaluation.Evaluator().Evaluate(read, Token);
        Assert.IsType<PartValue>(results[read.Nodes[0].Id]);
        var refused = Assert.Throws<ShapeExportException>(() => ShapeExport.Write(read, results, ShapeFormat.Stl, Token));
        Assert.Equal("swarf.export-too-fine", refused.Code);
        Assert.Contains("0.001 mm or more", refused.Try);
        Assert.Null(ExportSettings.Default.Unmet);
    }

    [Fact]
    public void A_whole_file_appears_whole_or_not_at_all()
    {
        var folder = Directory.CreateTempSubdirectory("swarf-whole-").FullName;
        try
        {
            var path = Path.Combine(folder, "part.3mf");
            WholeFiles.Write(path, [1, 2, 3]);
            WholeFiles.Write(path, [4]);
            Assert.Equal([4], File.ReadAllBytes(path));
            Assert.Equal(["part.3mf"], Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName)); // nothing half-written left
            Assert.ThrowsAny<IOException>(() => WholeFiles.Write(Path.Combine(folder, "missing", "part.3mf"), [1]));
            Assert.Equal(["part.3mf"], Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
