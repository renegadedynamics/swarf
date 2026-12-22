using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Kerf.Exchange;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The exports for showing a model (glTF) and for programs built on Open CASCADE (BREP), C27: each file read back by Kerf's
/// own reader, which shares nothing with Swarf's words for it, and a glTF's JSON read as the specification lays it out.
/// </summary>
public sealed class GltfAndBrepExportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Box(string? name, double x, double y, double z) =>
        Node.Create("part.box", 1, ("length", Mm(x)), ("width", Mm(y)), ("height", Mm(z))) with { Name = name };

    private static Node List(params Node[] items) => Node.Create(Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", items));

    private static Task<AppState> Evaluated(params Node[] nodes) => Evaluated(Graph.Of(nodes));

    private static async Task<AppState> Evaluated(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    private static JsonElement GltfJson(byte[] glb)
    {
        Assert.Equal("glTF", Encoding.ASCII.GetString(glb, 0, 4));
        Assert.Equal((uint)glb.Length, BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(8)));
        return JsonDocument.Parse(glb.AsMemory(20, (int)BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(12)))).RootElement;
    }

    private static List<(string? Name, Kerf.Color? Colour)> Parts(ModelNode node) =>
        node.IsPart ? [(node.Name, node.Color)] : [.. node.Children.SelectMany(Parts)];

    private static BoundingBox Bounds(Shape shape) => Kerf.Measurement.MeasureOperations.CheckedBounds(shape, optimal: true).Box;

    private static ModelNode Read(byte[] glb) => Gltf.Read(new MemoryStream(glb), cancellationToken: Token).Value;

    [Fact]
    public async Task A_glTF_is_in_metres_with_Y_up_and_reads_back_at_its_size_and_volume()
    {
        var s = await Evaluated(Box("plate", 10, 20, 30));
        var file = Exports.Write(s, ShapeFormat.Gltf, cancellationToken: Token);
        var root = GltfJson(file.Data);
        Assert.Equal("2.0", root.GetProperty("asset").GetProperty("version").GetString());
        Assert.Equal(ShapeExport.Mark, root.GetProperty("asset").GetProperty("generator").GetString());
        // As any other reader has it: the box 30 mm tall is 0.03 along Y, the axis glTF says is up.
        var bounds = root.GetProperty("accessors").EnumerateArray().Where(a => a.TryGetProperty("max", out _)).Select(a => (Low: a.GetProperty("min"), High: a.GetProperty("max"))).ToList();
        double Across(int axis) => bounds.Max(b => b.High[axis].GetDouble()) - bounds.Min(b => b.Low[axis].GetDouble());
        Assert.Equal((0.01, 0.03, 0.02), (Math.Round(Across(0), 6), Math.Round(Across(1), 6), Math.Round(Across(2), 6)));
        var shape = Read(file.Data).ToShape().Value;
        var box = Bounds(shape);
        Assert.Equal(30, box.Maximum.Z - box.Minimum.Z, 4);
        Assert.Equal(12, file.Triangles);
        Assert.Empty(file.Warnings);
        // The same file every time.
        Assert.Equal(file.Data, Exports.Write(s, ShapeFormat.Gltf, cancellationToken: Token).Data);
    }

    // One body of a .glb as any viewer has it, read from the file's own bytes and never by Kerf: each point's place and normal,
    // placed by its nodes, in millimetres with Z up, and its triangles.
    private sealed record Drawn(string Name, List<Vector3> Points, List<Vector3> Normals, List<int> Corners)
    {
        private static double Degrees(Vector3 a, Vector3 b) => Math.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1, 1)) * 180 / Math.PI;

        /// <summary>The most a corner's normal is turned from its own facet's, in degrees: past 90 it faces away.</summary>
        public double Off => Enumerable.Range(0, Corners.Count).Max(c =>
        {
            var first = c / 3 * 3;
            var (p, q, r) = (Points[Corners[first]], Points[Corners[first + 1]], Points[Corners[first + 2]]);
            return Degrees(Vector3.Cross(q - p, r - p), Normals[Corners[c]]);
        });

        /// <summary>The normals at each place, as far as they differ: the points a place is given as, and the widest angle between two.</summary>
        public List<(int Points, double Widest)> Places => [.. Corners.Distinct().GroupBy(i => (MathF.Round(Points[i].X, 3), MathF.Round(Points[i].Y, 3), MathF.Round(Points[i].Z, 3)))
            .Select(g => (g.Count(), g.SelectMany(a => g.Select(b => Degrees(Normals[a], Normals[b]))).Max()))];

        public double Volume => Enumerable.Range(0, Corners.Count / 3).Sum(t => (double)Vector3.Dot(Points[Corners[3 * t]], Vector3.Cross(Points[Corners[(3 * t) + 1]], Points[Corners[(3 * t) + 2]])) / 6);
    }

    private static List<Drawn> Raw(byte[] glb)
    {
        var root = GltfJson(glb);
        var data = 28 + (int)BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(12));
        List<float> Floats(int accessor, int each)
        {
            var a = root.GetProperty("accessors")[accessor];
            var view = root.GetProperty("bufferViews")[a.GetProperty("bufferView").GetInt32()];
            static int At(JsonElement of) => of.TryGetProperty("byteOffset", out var o) ? o.GetInt32() : 0;
            var type = a.GetProperty("componentType").GetInt32();
            var size = type switch { 5126 or 5125 => 4, 5123 => 2, _ => 1 };
            Assert.True(!view.TryGetProperty("byteStride", out var stride) || stride.GetInt32() == size * each, "packed");
            var from = data + At(a) + At(view);
            var values = new List<float>();
            for (var i = 0; i < a.GetProperty("count").GetInt32() * each; i++)
            {
                var at = glb.AsSpan(from + (i * size));
                values.Add(type switch
                {
                    5126 => BinaryPrimitives.ReadSingleLittleEndian(at),
                    5125 => BinaryPrimitives.ReadUInt32LittleEndian(at),
                    5123 => BinaryPrimitives.ReadUInt16LittleEndian(at),
                    _ => at[0],
                });
            }

            return values;
        }

        var bodies = new List<Drawn>();
        void Walk(int at, Matrix4x4 outer)
        {
            var node = root.GetProperty("nodes")[at];
            Assert.False(node.TryGetProperty("rotation", out _) || node.TryGetProperty("translation", out _) || node.TryGetProperty("scale", out _), "a matrix");
            var own = Matrix4x4.Identity;
            if (node.TryGetProperty("matrix", out var m))
            {
                var x = m.EnumerateArray().Select(v => v.GetSingle()).ToArray(); // columns, as a row-vector matrix's rows
                own = new(x[0], x[1], x[2], x[3], x[4], x[5], x[6], x[7], x[8], x[9], x[10], x[11], x[12], x[13], x[14], x[15]);
            }

            var place = own * outer;
            if (node.TryGetProperty("mesh", out var mesh))
            {
                var body = new Drawn(node.TryGetProperty("name", out var name) ? name.GetString()! : "", [], [], []);
                foreach (var primitive in root.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives").EnumerateArray())
                {
                    var first = body.Points.Count;
                    var attributes = primitive.GetProperty("attributes");
                    var (points, normals) = (Floats(attributes.GetProperty("POSITION").GetInt32(), 3), Floats(attributes.GetProperty("NORMAL").GetInt32(), 3));
                    Assert.Equal(points.Count, normals.Count);
                    static Vector3 Up(Vector3 v) => new(v.X, -v.Z, v.Y); // Y up to Z up
                    for (var i = 0; i < points.Count; i += 3)
                    {
                        var normal = new Vector3(normals[i], normals[i + 1], normals[i + 2]);
                        Assert.Equal(1, normal.Length(), 3); // as glTF demands
                        body.Points.Add(1000 * Up(Vector3.Transform(new Vector3(points[i], points[i + 1], points[i + 2]), place)));
                        body.Normals.Add(Up(Vector3.TransformNormal(normal, place)));
                    }

                    var corners = Floats(primitive.GetProperty("indices").GetInt32(), 1).Select(c => first + (int)c).ToList();
                    for (var t = 0; t < corners.Count; t += 3)
                    {
                        // A mirroring matrix turns each triangle over, as glTF says.
                        body.Corners.AddRange(place.GetDeterminant() < 0 ? [corners[t], corners[t + 2], corners[t + 1]] : [corners[t], corners[t + 1], corners[t + 2]]);
                    }
                }

                bodies.Add(body);
            }

            foreach (var child in node.TryGetProperty("children", out var children) ? children.EnumerateArray().Select(c => c.GetInt32()).ToList() : [])
            {
                Walk(child, place);
            }
        }

        foreach (var node in root.GetProperty("scenes")[0].GetProperty("nodes").EnumerateArray())
        {
            Walk(node.GetInt32(), Matrix4x4.Identity);
        }

        return bodies;
    }

    private static ShapeFile Glb(params (string Name, Shape Solid)[] bodies) =>
        ShapeExport.Write(new ExportTarget(new NodeId("part"), "The part", new Part(bodies.Select(b => b.Solid)), [.. bodies.Select(b => new ExportBody(b.Name, b.Solid))]),
                          ShapeFormat.Gltf, ExportSettings.Default, cancellationToken: Token);

    private static Shape Solid(string what)
    {
        Shape box = Kerf.Construction.Primitives.Box(10, 20, 30).Value.Shape, cylinder = Kerf.Construction.Primitives.Cylinder(5, 12).Value.Shape;
        return what switch
        {
            "box" => box,
            "cylinder" => cylinder,
            "cone" => Kerf.Construction.Primitives.Cone(10, 3, 15).Value.Shape,
            "cone to a point" => Kerf.Construction.Primitives.Cone(10, 0, 15).Value.Shape,
            "ball" => Kerf.Construction.Primitives.Sphere(10).Value.Shape,
            "filleted box" => Kerf.Modeling.Operations.Fillet(new Part(box), new Part(box).Edges(), 2).Value.Shape,
            "cylinder moved and turned" => cylinder.Rotated(Axis3D.Through(Point3D.Origin, new Vector3D(1, 1, 0)), Angle.FromDegrees(33)).Translated(new Vector3D(100, -50, 7)),
            "cylinder mirrored" => Kerf.Construction.ShapeTransforms.Transformed(cylinder, Transform3D.FromValues(-1, 0, 0, 40, 0, 1, 0, 0, 0, 0, 1, 0), copyGeometry: true).Value,
            _ => throw new ArgumentOutOfRangeException(nameof(what)),
        };
    }

    // The file's own normals (the review of 22 December 2026): each face lit by its own surface, so an edge is sharp and a
    // curve smooth. Welded points gave a box normals 81.5 degrees off its faces, and a cone's faced away from them.
    [Theory]
    [InlineData("box", 0.1, 3, 90)]
    [InlineData("cylinder", 8, 3, 90)]
    [InlineData("cone", 8, 3, 130)]
    [InlineData("ball", 8, 9, 1)]
    [InlineData("filleted box", 8, 9, 2)]
    [InlineData("cylinder moved and turned", 8, 3, 90)]
    [InlineData("cylinder mirrored", 8, 3, 90)]
    public void A_glTFs_normals_are_each_faces_own_sharp_at_an_edge_and_smooth_on_a_curve(string what, double off, int mostPoints, double widest)
    {
        var solid = Solid(what);
        var file = Glb((what, solid));
        var body = Assert.Single(Raw(file.Data));
        Assert.Empty(file.Warnings);
        Assert.Equal(file.Triangles, body.Corners.Count / 3);
        Assert.InRange(body.Volume, solid.Volume * 0.99, solid.Volume * 1.01); // faces out, at its size
        Assert.InRange(body.Off, 0, off);
        Assert.InRange(body.Places.Max(p => p.Widest), 0, widest + 0.1);
        Assert.InRange(body.Places.Max(p => p.Points), 1, mostPoints);
        // Three at the most round a rim: the end's, and the wall's two where it meets itself.
        if (what == "box")
        {
            Assert.Equal((24, 8), (body.Points.Count, body.Places.Count));
        }

        // On the wall of a cylinder a point has the one normal whichever facet, and the seam doesn't show.
        if (what.StartsWith("cylinder", StringComparison.Ordinal))
        {
            Assert.All(body.Places, p => Assert.True(p.Widest < 0.1 || Math.Abs(p.Widest - 90) < 0.1, $"{p.Widest}"));
        }
    }

    [Fact]
    public void A_cones_point_faces_no_facet_away()
    {
        Assert.InRange(Assert.Single(Raw(Glb(("cone", Solid("cone to a point"))).Data)).Off, 0, 89);
    }

    [Fact]
    public void Several_bodies_each_have_their_own_normals_and_what_Kerf_warns_of_a_mesh_is_said_once()
    {
        var bodies = Raw(Glb(("box", Solid("box")), ("cone", Solid("cone")), ("turned", Solid("cylinder moved and turned"))).Data);
        Assert.Equal(["box", "cone", "turned"], bodies.Select(b => b.Name));
        Assert.All(bodies, b => Assert.InRange(b.Off, 0, 8));
        // Two of one solid: Kerf may keep its mesh once, and each is written where it is.
        var box = Solid("box");
        var pair = Raw(Glb(("a", box), ("b", box.Translated(new Vector3D(50, 0, 0)))).Data);
        Assert.Equal([12, 12], pair.Select(b => b.Corners.Count / 3));
        Assert.Equal(50, pair[1].Points.Min(p => p.X) - pair[0].Points.Min(p => p.X), 3);
    }

    // An imported mesh has no faces to say where it is sharp, so an angle does (BodyMeshes.SmoothUpTo).
    [Theory]
    [InlineData("box", 0.1, 24)]
    [InlineData("cylinder", 8, null)]
    [InlineData("cone", 8, null)]
    public async Task An_imported_meshs_normals_are_sharp_where_it_turns_sharply_and_smooth_where_it_curves(string what, double off, int? points)
    {
        var stl = ShapeExport.Write(new Part(Solid(what)), new NodeId("n"), what, ShapeFormat.Stl, ExportSettings.Default, Token).Data;
        var scan = Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded("scan.stl", stl))), ("unit", new Literal(new ChoiceValue("mm")))).WithName("scan");
        var file = Exports.Write(await Evaluated(scan), ShapeFormat.Gltf, cancellationToken: Token);
        var body = Assert.Single(Raw(file.Data));
        Assert.Equal((file.Triangles, (stl.Length - 84) / 50), (body.Corners.Count / 3, file.Triangles));
        Assert.InRange(body.Off, 0, off);
        Assert.InRange(body.Volume, 0.98 * Solid(what).Volume, 1.02 * Solid(what).Volume);
        Assert.Equal(points ?? body.Points.Count, body.Points.Count);
        // Smooth: no place has a normal for each facet round it, only one for each side of an edge.
        Assert.InRange(body.Places.Max(p => p.Points), 1, what == "box" ? 3 : 2);
        // And as its bodies are written beside a solid, each its own.
        var beside = Raw(Exports.Write(await Evaluated(List(Box("plate", 10, 20, 30), scan)), ShapeFormat.Gltf, cancellationToken: Token).Data);
        Assert.Equal(["plate", "scan"], beside.Select(b => b.Name));
        Assert.All(beside, b => Assert.InRange(b.Off, 0, 8));
    }

    [Fact]
    public void Where_a_mesh_turns_by_just_the_angle_or_has_a_hole_or_a_triangle_of_no_area_its_points_are_as_said()
    {
        // A roof of two slopes, each of two triangles, turning by an angle along its ridge.
        static Kerf.Meshing.TriangleMesh Roof(double degrees)
        {
            var (s, c) = Math.SinCos(degrees * Math.PI / 180);
            return new([0, 0, 0, 0, 10, 0, -10, 0, 0, -10, 10, 0, 10 * c, 0, -10 * s, 10 * c, 10, -10 * s], [0, 1, 2, 2, 1, 3, 0, 4, 1, 1, 4, 5]);
        }

        Assert.Equal(6, BodyMeshes.Shaded(Roof(30), Token).PointCount);
        Assert.Equal(8, BodyMeshes.Shaded(Roof(30.1), Token).PointCount);
        Assert.Equal(8, BodyMeshes.Shaded(Roof(-90), Token).PointCount);
        // A triangle of no area lying along the ridge joins nothing and has points of its own.
        var flat = BodyMeshes.Shaded(new Kerf.Meshing.TriangleMesh([0, 0, 0, 10, 0, 0, 0, 10, 0, 5, 0, 0], [0, 1, 2, 0, 3, 1]), Token);
        Assert.Equal((6, 2), (flat.PointCount, flat.TriangleCount));
    }

    [Fact]
    public async Task Each_body_has_its_name_and_the_colour_the_view_gives_it_a_hidden_one_beside_it_or_not()
    {
        var s = await Evaluated(List(Box("lid", 10, 10, 4), Box("base", 20, 20, 20), Box("pin", 2, 2, 9)));
        var parts = Parts(Read(Exports.Write(s, ShapeFormat.Gltf, cancellationToken: Token).Data));
        Assert.Equal(["lid", "base", "pin"], parts.Select(p => p.Name));
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(BodyPalette.Of(i).X, parts[i].Colour!.Value.R, 2);
            Assert.Equal(BodyPalette.Of(i).Y, parts[i].Colour!.Value.G, 2);
            Assert.Equal(BodyPalette.Of(i).Z, parts[i].Colour!.Value.B, 2);
        }

        var lid = Bodies.Of(s, Shown.For(s)).Bodies[0];
        var hidden = Bodies.Show(s, lid, shown: false);
        var file = Exports.Write(hidden, ShapeFormat.Gltf, cancellationToken: Token);
        var rest = Parts(Read(file.Data));
        Assert.Equal(["base", "pin"], rest.Select(p => p.Name));
        Assert.Equal(BodyPalette.Of(1).X, rest[0].Colour!.Value.R, 2);
        Assert.Contains(file.Warnings, w => w.Code == "swarf.export-hidden-left-out");
    }

    [Fact]
    public async Task A_body_with_no_name_is_said_for_a_glTF_in_words_for_what_opens_one()
    {
        var file = Exports.Write(await Evaluated(List(Box(null, 10, 10, 4), Box("base", 20, 20, 20))), ShapeFormat.Gltf, cancellationToken: Token);
        var note = Assert.Single(file.Warnings, w => w.Code == "swarf.export-body-unnamed");
        Assert.Contains("a program that opens it", note.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("slicer", note.Message + note.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sketch_is_refused_as_a_glTF_and_written_as_a_BREP()
    {
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(10, 5));
        var s = await Evaluated(sketch);
        s = s with { Selected = sketch.Id };
        Assert.Contains("needs a solid", Assert.Throws<ShapeExportException>(() => Exports.Write(s, ShapeFormat.Gltf, cancellationToken: Token)).Message, StringComparison.Ordinal);
        var brep = Brep.Read(new MemoryStream(Exports.Write(s, ShapeFormat.Brep, cancellationToken: Token).Data), cancellationToken: Token).Value;
        Assert.Equal(50, brep.Area, 6);
    }

    [Fact]
    public async Task A_BREP_holds_the_exact_shape_and_says_what_it_doesnt_hold()
    {
        var plate = Box("plate", 30, 20, 10);
        var bore = Node.Create("part.cylinder", 1, ("diameter", Mm(6)), ("height", Mm(40))).WithName("bore");
        var cut = Node.Create("op.cut", 1, ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(bore.Id))).WithName("drilled");
        var s = await Evaluated(plate, bore, cut);
        var made = (s.ResultOf(cut.Id) as PartValue ?? throw new Xunit.Sdk.XunitException($"{s.ResultOf(cut.Id)}")).Part;
        var file = Exports.Write(s, ShapeFormat.Brep, cancellationToken: Token);
        var read = Brep.Read(new MemoryStream(file.Data), cancellationToken: Token).Value;
        Assert.True(read.IsValid);
        Assert.Equal(made.Volume, read.Volume, 9);
        Assert.Equal(made.Faces().Count, read.Faces().Count);
        Assert.Contains(ShapeExport.BrepHoldsShapesAlone, file.Remarks);
        Assert.Empty(file.Warnings);
        Assert.Equal(file.Data, Exports.Write(s, ShapeFormat.Brep, cancellationToken: Token).Data);
    }

    [Fact]
    public async Task A_mesh_is_written_as_it_is_to_a_glTF_and_as_its_solid_to_a_BREP_or_refused_by_name()
    {
        var plate = Box("plate", 30, 20, 10);
        var stl = Exports.Write(await Evaluated(plate), ShapeFormat.Stl, cancellationToken: Token).Data;
        static Node Mesh(byte[] bytes) => Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded("plate.stl", bytes))), ("unit", new Literal(new ChoiceValue("mm")))).WithName("scan");
        var closed = await Evaluated(Mesh(stl));
        Assert.Equal(12, Exports.Write(closed, ShapeFormat.Gltf, cancellationToken: Token).Triangles);
        var solid = Brep.Read(new MemoryStream(Exports.Write(closed, ShapeFormat.Brep, cancellationToken: Token).Data), cancellationToken: Token).Value;
        Assert.Equal(6000, solid.Volume, 6);
        // One triangle taken out: it bounds nothing, so a BREP refuses it, and a glTF, which is for looking at, takes it, said.
        var open = stl[..^50];
        BinaryPrimitives.WriteUInt32LittleEndian(open.AsSpan(80), 11);
        var holed = await Evaluated(Mesh(open));
        Assert.Contains("scan", Assert.Throws<ShapeExportException>(() => Exports.Write(holed, ShapeFormat.Brep, cancellationToken: Token)).Message, StringComparison.Ordinal);
        Assert.Contains(Exports.Write(holed, ShapeFormat.Gltf, cancellationToken: Token).Warnings, w => w.Code == "swarf.export-mesh-unsound");
    }

    [Fact]
    public async Task A_part_moved_and_turned_is_written_where_it_stands()
    {
        var plate = Box("plate", 30, 20, 10);
        var turned = Node.Create("op.rotate", 1, ("shape", new NodeReference(plate.Id)), ("angle", new Literal(new NumberValue(33, Dimension.Angle))));
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(turned.Id)), ("by", Literals.Vector(100, -50, 7)));
        var s = await Evaluated(plate, turned, moved);
        var made = Bounds(((PartValue)s.ResultOf(moved.Id)!).Part.Shape);
        foreach (var format in new[] { ShapeFormat.Gltf, ShapeFormat.Brep })
        {
            var data = Exports.Write(s, format, cancellationToken: Token).Data;
            var box = Bounds(format == ShapeFormat.Gltf ? Read(data).ToShape().Value : Brep.Read(new MemoryStream(data), cancellationToken: Token).Value);
            Assert.Equal(made.Minimum.X, box.Minimum.X, 3);
            Assert.Equal(made.Maximum.Y, box.Maximum.Y, 3);
            Assert.Equal(made.Minimum.Z, box.Minimum.Z, 3);
        }
    }

    [Fact]
    public async Task A_part_turned_for_printing_is_turned_in_each_and_nothing_is_said_of_a_slicer_or_print_checks()
    {
        var plate = Box("plate", 10, 20, 30);
        var s = await Evaluated(plate);
        // Its side face, all of it at the one X.
        var part = ((PartValue)s.ResultOf(plate.Id)!).Part;
        var side = part.Faces().Select((f, i) => (Box: Bounds(f), i)).First(x => x.Box.Maximum.X - x.Box.Minimum.X < 0.001).i;
        var put = PrintFace.PutOnBed(s, part, side);
        Assert.Null(put.Refusal);
        s = await Evaluated(put.Graph);
        foreach (var format in new[] { ShapeFormat.Gltf, ShapeFormat.Brep })
        {
            var file = Exports.Write(s, format, cancellationToken: Token);
            Assert.True(file.Turned);
            Assert.DoesNotContain(file.Remarks.Concat(file.Warnings.Select(w => w.Message)).Concat(file.Noted.Select(n => n.Message)), t => t.Contains("slicer", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task A_loops_result_and_a_groups_are_written_as_shown_and_the_largest_and_the_smallest_true_to_size()
    {
        // Each pass joins another block on, 20 mm along.
        var plate = Box("plate", 10, 10, 10);
        var loop = Node.Create(Flow.Repeat, 1, ("count", new Literal(new NumberValue(2, Dimension.None))), (Flow.From, new NodeReference(plate.Id))).WithName("row");
        var placed = Node.Create("op.move", 1, ("shape", new NodeReference(plate.Id)), ("by", new Call("value.vector", 1, Node.Args(
            ("x", new Call("math.multiply", 1, Node.Args(("a", new Call("math.add", 1, Node.Args(("a", new LoopVariable(loop.Id)), ("b", new Literal(new NumberValue(1, Dimension.None)))))), ("b", Mm(20))))),
            ("y", Mm(0)), ("z", Mm(0))))));
        var joined = Node.Create("op.join", 1, ("target", new NodeReference(loop.Id)), ("tool", new NodeReference(placed.Id)));
        var row = await Evaluated(Graph.Of(plate, loop.WithBlocks(Block.Of("body", placed, joined))));
        Assert.True(row.ResultOf(loop.Id) is PartValue, $"{row.ResultOf(loop.Id)}");
        Assert.Equal(3000, Brep.Read(new MemoryStream(Exports.Write(row, ShapeFormat.Brep, cancellationToken: Token).Data), cancellationToken: Token).Value.Volume, 6);
        Assert.Equal(3, Parts(Read(Exports.Write(row, ShapeFormat.Gltf, cancellationToken: Token).Data)).Count);

        // A group is its last shape (C8), so that is what is written of it.
        var group = await Evaluated(Node.Create(Flow.Group, 1).WithName("feature").WithBlocks(Block.Of("nodes", Box("core", 5, 5, 5), Box("shell", 10, 10, 10))));
        Assert.Single(Parts(Read(Exports.Write(group, ShapeFormat.Gltf, cancellationToken: Token).Data)));
        Assert.Equal(1000, Brep.Read(new MemoryStream(Exports.Write(group, ShapeFormat.Brep, cancellationToken: Token).Data), cancellationToken: Token).Value.Volume, 6);

        var pair = await Evaluated(List(Box("beam", 90000, 20, 20), Box("bead", 0.1, 0.1, 0.1)));
        var glb = Exports.Write(pair, ShapeFormat.Gltf, cancellationToken: Token);
        var bodies = Read(glb.Data).Children;
        Assert.Equal(["beam", "bead"], bodies.Select(b => b.Name));
        Assert.Equal(0.1, Bounds(bodies[1].ToShape().Value) is var bead ? bead.Maximum.X - bead.Minimum.X : 0, 6);
        Assert.Equal(90000, Bounds(bodies[0].ToShape().Value) is var beam ? beam.Maximum.X - beam.Minimum.X : 0, 1);
        Assert.Equal(90000 * 400 + 0.001, Brep.Read(new MemoryStream(Exports.Write(pair, ShapeFormat.Brep, cancellationToken: Token).Data), cancellationToken: Token).Value.Volume, 3);
    }
}
