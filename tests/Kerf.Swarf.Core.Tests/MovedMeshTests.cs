using Kerf.Geometry;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Shape = Kerf.Topology.Shape;
using Solid = Kerf.Topology.Solid;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Kerf request 47: a solid moved by any steps meshes as its as-drawn mesh, the same triangles moved, so it is closed
/// whenever the as-drawn one is. Kerf 0.9.0 works out each face's points through that face's own placement composed with
/// the solid's; where a solid's faces carry placements of their own (a Join of parts that were moved) and the solid is then
/// turned, the two faces either side of an edge round its points apart, by about 1e-15 mm, and a point on Z = 0 is
/// 1.1e-15 on one face and 1.8e-15 on the next, which single precision keeps apart: six edges open, as measured. Swarf
/// meshes the solid without its own placement and moves the points once (SolidMesh).
/// </summary>
public sealed class MovedMeshTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Shape Box(double l, double w, double h, double x, double y, double z) =>
        Solid.MakeBox(l, w, h).Moved(new Location(new Vector3D(x, y, z)));

    // Request 47's part: a 40 × 20 × 10 block with a 5 mm boss, each moved before they are joined.
    private static Shape Joined() => (new Part(Box(40, 20, 10, -20, -10, 0)) + Box(5, 5, 5, 12.5, 2.5, 10)).Shape;

    private static readonly Axis Beside = new(new Point3D(3, 7, 2), new Vector3D(0, 1, 1));

    // The solids, each as drawn: a Join, a Cut, a Fillet's result, a solid read from a STEP file, a plain box.
    public static TheoryData<string> Drawn() => ["join", "cut", "fillet", "step", "box"];

    private static Shape Of(string drawn)
    {
        switch (drawn)
        {
            case "join":
                return Joined();
            case "cut":
                return new Part(Box(40, 20, 10, -20, -10, 0)).Subtract(new Part(Solid.MakeCylinder(4, 30).Moved(new Location(new Vector3D(10, 0, -5))))).Value.Shape;
            case "fillet":
                var joined = Joined();
                return Kerf.Modeling.Operations.Fillet(joined, joined.Edges().Where(e => e.Center().Z > 14.9).ToList(), 1).Value.Shape;
            case "step":
                using (var stream = new MemoryStream())
                {
                    Exporters3D.ExportStep(Joined(), stream, cancellationToken: Token);
                    stream.Position = 0;
                    return Importers.ImportStep(stream, cancellationToken: Token).Value.Shape;
                }

            default:
                return Solid.MakeBox(40, 20, 10);
        }
    }

    // The placements, each as Kerf's own steps make it, and the same worked by hand (never read back from Kerf).
    private static readonly string[] Placements =
        ["turned then moved", "moved then turned", "turned twice", "a half turn then moved", "turned about an axis beside it then moved", "the two as one location", "moved twice"];

    private static (Shape Placed, RigidTransform ByHand) Placed(Shape drawn, string how)
    {
        var x90 = RigidTransform.Rotation((0, 0, 0), (1, 0, 0), 90);
        var up = RigidTransform.Translation(0, 0, 10);
        return how switch
        {
            "turned then moved" => (drawn.Rotate(Axis.X, 90).Translate(new Vector3D(0, 0, 10)), Then(x90, up)),
            "moved then turned" => (drawn.Translate(new Vector3D(0, 0, 10)).Rotate(Axis.X, 90), Then(up, x90)),
            "turned twice" => (drawn.Rotate(Axis.X, 90).Rotate(Axis.Z, 90), Then(x90, RigidTransform.Rotation((0, 0, 0), (0, 0, 1), 90))),
            "a half turn then moved" => (drawn.Rotate(Axis.X, 180).Translate(new Vector3D(0, 0, 10)), Then(RigidTransform.Rotation((0, 0, 0), (1, 0, 0), 180), up)),
            "turned about an axis beside it then moved" => (drawn.Rotate(Beside, 33).Translate(new Vector3D(5, 0, 1)),
                                                             Then(RigidTransform.Rotation((3, 7, 2), (0, 1, 1), 33), RigidTransform.Translation(5, 0, 1))),
            "the two as one location" => (drawn.Moved(new Location(new Vector3D(0, 0, 10)) * new Location(Rotation(Axis.X, 90))), Then(x90, up)),
            _ => (drawn.Translate(new Vector3D(0.1, 0, 0)).Translate(new Vector3D(0.2, 0, 3)), RigidTransform.Translation(0.1 + 0.2, 0, 3)),
        };
    }

    private static Transform3D Rotation(Axis axis, double degrees) =>
        new Transform3D().WithRotation(new Axis3D(axis.Position, new Direction3D(axis.Direction.X, axis.Direction.Y, axis.Direction.Z)), degrees * Math.PI / 180);

    // a, then b.
    private static RigidTransform Then(RigidTransform a, RigidTransform b)
    {
        var m = new double[9];
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                m[3 * r + c] = b.M[3 * r] * a.M[c] + b.M[3 * r + 1] * a.M[3 + c] + b.M[3 * r + 2] * a.M[6 + c];
            }
        }

        var (tx, ty, tz) = b.Apply((a.T[0], a.T[1], a.T[2]));
        return new RigidTransform(m, [tx, ty, tz]);
    }

    private static BodyMesh Mesh(Shape solid, List<Notice> notices) => BodyMeshes.Mesh(new ExportBody(null, solid), "it", ExportSettings.Default, notices, cancellationToken: Token);

    // A 20 × 20 × 10 block with its upright edges rounded 0.3 mm, and a 10 mm cube with a Ø0.1 mm hole through it, each
    // drawn with its corner at (far, far, 0).
    private static Shape Rounded(double far)
    {
        var block = Box(20, 20, 10, far, far, 0);
        return Kerf.Modeling.Operations.Fillet(block, block.Edges().Where(e => Math.Abs(e.Center().Z - 5) < 1).ToList(), 0.3).Value.Shape;
    }

    private static Shape Holed(double far) =>
        new Part(Box(10, 10, 10, far, far, 0)).Subtract(new Part(Solid.MakeCylinder(0.05, 30).Moved(new Location(new Vector3D(far + 5, far + 5, -5))))).Value.Shape;

    // The review's finding (23 November 2026): a part drawn a long way off and moved home lost what single precision can't
    // hold where it was drawn (steps of 0.0625 mm at 1e6), as its points were first made one where they were drawn. The file
    // holds the moved points, so they are made one where they are moved to: the part is as it is drawn at home.
    [Theory]
    [InlineData(1e5)]
    [InlineData(1e6)]
    public void A_part_drawn_far_off_and_moved_home_keeps_its_small_features(double far)
    {
        foreach (var (what, make) in new (string, Func<double, Shape>)[] { ("rounded block", Rounded), ("Ø0.1 hole", Holed) })
        {
            var home = Mesh(make(0), []);
            foreach (var (how, placed) in new[]
                     {
                         ("moved home", make(far).Translate(new Vector3D(-far, -far, 0))),
                         ("moved home and turned", make(far).Translate(new Vector3D(-far, -far, 0)).Rotate(Axis.X, 90)),
                     })
            {
                var notices = new List<Notice>();
                var mesh = Mesh(placed, notices);
                var said = $"{what} drawn at {far}, {how}: {mesh.Positions.Length / 3} points and {mesh.TriangleCount} triangles, " +
                           $"{mesh.Volume} mm³, where drawn at home {home.Positions.Length / 3}, {home.TriangleCount}, {home.Volume} mm³";
                Assert.True(mesh.Positions.Length == home.Positions.Length && mesh.TriangleCount == home.TriangleCount, said);
                Assert.True(Math.Abs(mesh.Volume - home.Volume) < 1e-3, said);
                Assert.Equal(0, mesh.OpenEdges);
                Assert.Empty(notices);
            }
        }
    }

    [Fact]
    public void A_part_drawn_home_and_moved_far_off_is_said_where_single_precision_cant_hold_it()
    {
        // The other way: a Ø0.1 hole moved a million millimetres off can't be held in an STL's single precision (steps of
        // 0.0625 mm there), and the export says so, as it did before; and what it calls open is what the file holds open.
        var notices = new List<Notice>();
        var mesh = Mesh(Holed(0).Translate(new Vector3D(1e6, 1e6, 0)), notices);
        Assert.Contains(notices, n => n.Code == "swarf.export-tolerance-unkept");
        Assert.Equal(OpenByValue(mesh), mesh.OpenEdges);
    }

    // Open edges counted with the file's points made one where their single-precision values are equal, as a slicer does.
    private static int OpenByValue(BodyMesh mesh)
    {
        var index = new Dictionary<(float, float, float), int>();
        var map = new int[mesh.Positions.Length / 3];
        for (var i = 0; i < map.Length; i++)
        {
            var key = (mesh.Positions[3 * i] + 0f, mesh.Positions[3 * i + 1] + 0f, mesh.Positions[3 * i + 2] + 0f);
            map[i] = index.TryGetValue(key, out var at) ? at : index[key] = index.Count;
        }

        var triangles = new List<int>();
        for (var t = 0; t < mesh.Triangles.Length; t += 3)
        {
            var (a, b, c) = (map[mesh.Triangles[t]], map[mesh.Triangles[t + 1]], map[mesh.Triangles[t + 2]]);
            if (a != b && b != c && a != c)
            {
                triangles.AddRange([a, b, c]);
            }
        }

        return BodyMeshes.OpenEdges([.. triangles]);
    }

    [Theory]
    [MemberData(nameof(Drawn))]
    public void Each_solid_placed_by_any_steps_meshes_as_its_as_drawn_mesh_moved(string drawn)
    {
        var solid = Of(drawn);
        var asDrawn = Mesh(solid, []);
        Assert.Equal(0, asDrawn.OpenEdges);
        foreach (var how in Placements)
        {
            var (placed, byHand) = Placed(solid, how);
            var notices = new List<Notice>();
            var mesh = Mesh(placed, notices);
            Assert.True(mesh.OpenEdges == 0, $"{drawn}, {how}: {mesh.OpenEdges} edges open");
            Assert.DoesNotContain(notices, n => n.Code == "swarf.mesh-open");

            // The same triangles, corner for corner, and each point the as-drawn one moved (to single precision's rounding).
            Assert.Equal(asDrawn.Triangles, mesh.Triangles);
            Assert.Equal(asDrawn.Positions.Length, mesh.Positions.Length);
            for (var i = 0; i < asDrawn.Positions.Length; i += 3)
            {
                var (x, y, z) = byHand.Apply((asDrawn.Positions[i], asDrawn.Positions[i + 1], asDrawn.Positions[i + 2]));
                Assert.True(Math.Abs(x - mesh.Positions[i]) < 1e-5 && Math.Abs(y - mesh.Positions[i + 1]) < 1e-5 && Math.Abs(z - mesh.Positions[i + 2]) < 1e-5,
                            $"{drawn}, {how}: point {i / 3} is ({mesh.Positions[i]}, {mesh.Positions[i + 1]}, {mesh.Positions[i + 2]}), not ({x}, {y}, {z})");
            }

            Assert.Equal(asDrawn.Volume, mesh.Volume, 2);
        }
    }

    [Fact]
    public void Request_47s_part_turned_then_moved_is_closed_and_so_now_is_Kerfs_own_mesh_of_it()
    {
        // Kerf's mesh of the placed solid, welded as the STL's points are (single precision, exactly): open at six edges
        // in Kerf 0.9.0, closed from 0.10.0-offline.2 (Kerf's closed meshes, request 47). Swarf's own weld stays until a
        // lane of its own takes Kerf's in its place, and must still give the same.
        var placed = Joined().Rotate(Axis.X, 90).Translate(new Vector3D(0, 0, 10));
        var kerfs = placed.Mesh(new Kerf.Meshing.MeshOptions { LinearDeflection = 0.01, AngularDeflection = 15 * Math.PI / 180, Relative = false }, null, Token).Value;
        var positions = kerfs.Positions.Span;
        var points = new HashSet<(float, float, float)>();
        for (var n = 0; n < kerfs.NodeCount; n++)
        {
            points.Add((positions[3 * n] + 0f, positions[3 * n + 1] + 0f, positions[3 * n + 2] + 0f));
        }

        // The block's corners and the boss's, as drawn: sixteen points, in Kerf's placed mesh too now (it had more, the
        // same corner twice where two faces rounded it apart).
        Assert.Equal(16, Mesh(Joined(), []).Positions.Length / 3);
        Assert.Equal(16, points.Count);

        var mesh = Mesh(placed, []);
        Assert.Equal(16, mesh.Positions.Length / 3);
        Assert.Equal(0, mesh.OpenEdges);
    }

    [Fact]
    public void A_mirror_or_a_scale_of_a_turned_and_moved_part_meshes_closed()
    {
        // Kerf's Mirror and Scale copy the geometry but keep the placement they were given, so they mesh as drawn and moved too.
        var turned = Joined().Rotate(Axis.X, 90).Translate(new Vector3D(0, 0, 10));
        foreach (var shape in new[] { turned.Mirror(Plane.YZ), turned.Scale(2) })
        {
            var mesh = Mesh(shape, []);
            Assert.Equal(0, mesh.OpenEdges);
            Assert.Equal(shape.Volume, mesh.Volume, 6);
        }
    }

    [Fact]
    public void A_join_or_a_cut_with_a_part_turned_and_moved_is_closed_as_the_same_parts_joined_and_then_moved()
    {
        // A bracket turned, moved into place and joined to a base: the turned part's faces keep their placements inside the
        // result, whose own placement is none, so Kerf's faces round their shared points apart as drawn (Kerf request 47),
        // and the weld makes them one. The same parts joined where they were drawn and then turned and moved are the
        // same solid: the same triangles and volume.
        var turn = (Shape s) => s.Rotate(Axis.X, 90).Translate(new Vector3D(0, 0, 10));
        var unturn = (Shape s) => s.Translate(new Vector3D(0, 0, -10)).Rotate(Axis.X, -90);
        var block = Box(6, 8, 30, 15, -2, -4);
        foreach (var cut in new[] { false, true })
        {
            Shape Combine(Shape target, Shape tool) => cut ? new Part(target).Subtract(new Part(tool)).Value.Shape : (new Part(target) + tool).Shape;
            var notices = new List<Notice>();
            var mesh = Mesh(Combine(turn(Joined()), block), notices);
            var same = Mesh(turn(Combine(Joined(), unturn(block))), []);
            Assert.True(mesh.OpenEdges == 0, $"{(cut ? "Cut" : "Join")}: {mesh.OpenEdges} edges open");
            Assert.DoesNotContain(notices, n => n.Code == "swarf.mesh-open");
            Assert.Equal(same.TriangleCount, mesh.TriangleCount);
            Assert.Equal(same.Volume, mesh.Volume, 3);

            // Kerf's own mesh of it, welded only where single precision agrees, was open in Kerf 0.9.0 (what the bound
            // mends) and is closed from 0.10.0-offline.2 (request 47).
            var exact = Kerfs(Combine(turn(Joined()), block));
            Assert.Equal(0, BodyMeshes.OpenEdges(exact));
        }
    }

    // Kerf's mesh of a shape, its points welded only where their single-precision places are equal, as 0.1's export did.
    private static int[] Kerfs(Shape shape)
    {
        var mesh = shape.Mesh(new Kerf.Meshing.MeshOptions { LinearDeflection = 0.01, AngularDeflection = 15 * Math.PI / 180, Relative = false }, null, Token).Value;
        var positions = mesh.Positions.Span;
        var index = new Dictionary<(float, float, float), int>();
        var map = new int[mesh.NodeCount];
        for (var n = 0; n < mesh.NodeCount; n++)
        {
            var key = (positions[3 * n] + 0f, positions[3 * n + 1] + 0f, positions[3 * n + 2] + 0f);
            map[n] = index.TryGetValue(key, out var at) ? at : index[key] = index.Count;
        }

        var triangles = new List<int>();
        foreach (var face in mesh.Faces)
        {
            var own = face.Triangles.Span;
            for (var i = 0; i + 2 < own.Length; i += 3)
            {
                triangles.AddRange([map[face.FirstNode + own[i]], map[face.FirstNode + own[i + 1]], map[face.FirstNode + own[i + 2]]]);
            }
        }

        return [.. triangles];
    }

    // A tetrahedron as a mesher gives one: each face its own three nodes, so its four corners come three times each. The
    // corner at (0, 0, 1) is given by the last face off by the distance along X.
    private static (float[] Single, double[] Exact, int[] Triangles) Tetrahedron(double off)
    {
        double[][] corners = [[0, 0, 0], [1, 0, 0], [0, 1, 0], [0, 0, 1]];
        int[][] faces = [[0, 2, 1], [0, 1, 3], [1, 2, 3], [0, 3, 2]];
        var exact = new List<double>();
        foreach (var (face, f) in faces.Select((face, f) => (face, f)))
        {
            foreach (var c in face)
            {
                exact.AddRange([corners[c][0] + (f == 3 && c == 3 ? off : 0), corners[c][1], corners[c][2]]);
            }
        }

        return ([.. exact.Select(v => (float)v)], [.. exact], [.. Enumerable.Range(0, 12)]);
    }

    [Fact]
    public void One_point_split_by_arithmetic_is_one_and_a_gap_of_a_millionth_of_a_millimetre_stays_open_and_said()
    {
        // Split by 1e-15 mm (a part in 10^15 of the size, as Kerf's faces round a point apart): one point, closed. The same
        // point at 1.1e-15 and 1.8e-15 from zero, as request 47's corner is: one. A real gap of 1e-6 mm, a million times
        // under the finest export tolerance, still a gap: open, and said.
        foreach (var (off, open) in new[] { (1e-15, false), (1e-6, true) })
        {
            var (single, exact, nodes) = Tetrahedron(off);
            Assert.NotEqual(single[3 * 10], single[3 * 5]); // the corner differs in single precision too
            var (map, positions, bound, _, _) = SolidMesh.Weld(single, exact);
            int[] triangles = [.. nodes.Select(n => map[n])];
            Assert.Equal(open, BodyMeshes.OpenEdges(triangles) > 0);
            Assert.Equal(open ? 5 : 4, positions.Length / 3);
            Assert.InRange(bound, SolidMesh.Least, 1e-9);
            if (open)
            {
                var notices = new List<Notice>();
                BodyMeshes.Check(new BodyMesh("it", positions, triangles, BodyMeshes.OpenEdges(triangles), BodyMeshes.Volume(positions, triangles)),
                                 new Box(1, 1, 1).Solids()[0], "it", ExportSettings.Default, notices);
                Assert.Contains(notices, n => n.Code == "swarf.mesh-open");
            }
        }
    }

    [Fact]
    public void The_weld_is_the_same_whatever_order_the_nodes_come_in()
    {
        // The same nodes reversed make the same points (the same sets), each at its first node's place.
        var (single, exact, _) = Tetrahedron(1e-15);
        var forward = SolidMesh.Weld(single, exact);
        int[] reverse = [.. Enumerable.Range(0, 12).Reverse()];
        float[] rs = [.. reverse.SelectMany(n => new[] { single[3 * n], single[3 * n + 1], single[3 * n + 2] })];
        double[] re = [.. reverse.SelectMany(n => new[] { exact[3 * n], exact[3 * n + 1], exact[3 * n + 2] })];
        var backward = SolidMesh.Weld(rs, re);
        for (var a = 0; a < 12; a++)
        {
            for (var b = 0; b < 12; b++)
            {
                Assert.Equal(forward.Map[a] == forward.Map[b], backward.Map[11 - a] == backward.Map[11 - b]);
            }
        }
    }

    [Fact]
    public async Task A_makers_own_turn_then_move_of_a_joined_part_exports_closed_with_the_unmoved_parts_triangles()
    {
        var block = Node("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10)));
        var boss = Node("part.box", ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(5)));
        var bossOn = Node("op.move", ("shape", Ref(boss)), ("by", Vector(12.5, 2.5, 10)));
        var join = Node("op.join", ("target", Ref(block)), ("tool", Ref(bossOn)));
        var turned = Node("op.rotate", ("shape", Ref(join)), ("axis", AxisOf("X")), ("angle", Deg(90)));
        var moved = Node("op.move", ("shape", Ref(turned)), ("by", Vector(0, 0, 10)));
        var graph = Linked(block, boss, bossOn, join, turned, moved);
        var results = await new Evaluator().Evaluate(graph, Token);
        foreach (var format in new[] { ShapeFormat.Stl, ShapeFormat.ThreeMf })
        {
            var unmoved = ShapeExport.Write(graph, results, format, join.Id, Token);
            var file = ShapeExport.Write(graph, results, format, moved.Id, Token);
            Assert.DoesNotContain(file.Warnings, n => n.Code == "swarf.mesh-open");
            Assert.Equal(unmoved.Triangles, file.Triangles);
            var (volume, open) = format == ShapeFormat.Stl
                ? (MeshExportTests.ReadStl(file.Data).Volume, 0)
                : MeshExportTests.Closed(MeshExportTests.Read3Mf(file.Data).Objects[0].Points, MeshExportTests.Read3Mf(file.Data).Objects[0].Triangles);
            Assert.Equal(0, open);
            Assert.Equal(((PartValue)results[join.Id]).Part.Volume, volume, 3);
        }
    }
}
