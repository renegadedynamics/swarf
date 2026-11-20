using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Planes and axes as values (D10 of docs/format-4.md): the face's frame on every face of a box in several orientations,
/// either side of 45°, on a tilted and a turned solid, and as a face grows or is filleted; what a face, an edge or a
/// round face given for a plane or an axis becomes, and what is refused; and a frame that turns, which warns.
/// </summary>
public sealed class PlaneTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    private static void Near(double[] expected, Direction3D actual, string what)
    {
        Assert.True(Math.Abs(expected[0] - actual.X) < 1e-9 && Math.Abs(expected[1] - actual.Y) < 1e-9 && Math.Abs(expected[2] - actual.Z) < 1e-9,
            $"{what}: ({actual.X}, {actual.Y}, {actual.Z}), not ({expected[0]}, {expected[1]}, {expected[2]})");
    }

    private static void Near(double[] expected, Point3D actual, string what)
    {
        Assert.True(Math.Abs(expected[0] - actual.X) < 1e-9 && Math.Abs(expected[1] - actual.Y) < 1e-9 && Math.Abs(expected[2] - actual.Z) < 1e-9,
            $"{what}: ({actual.X}, {actual.Y}, {actual.Z}), not ({expected[0]}, {expected[1]}, {expected[2]})");
    }

    // The face of a solid whose outward normal is nearest a direction.
    private static Face Facing(Part part, double x, double y, double z) =>
        part.Faces().Where(f => f.IsPlanar is not null).OrderByDescending(f => f.NormalAt().X * x + f.NormalAt().Y * y + f.NormalAt().Z * z).First();

    private static Plane FrameOf(Face face) => Planes.FrameOf(face) ?? throw new Xunit.Sdk.XunitException("Not flat.");

    private static double Dot(Direction3D a, Direction3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    [Fact]
    public void A_boxs_top_front_and_right_faces_are_XY_XZ_and_YZ_moved_along_their_normals()
    {
        var box = new Box(30, 20, 10);
        // Top: XY, 5 mm up.
        var top = FrameOf(Facing(box, 0, 0, 1));
        Near([1, 0, 0], top.XDir, "top X");
        Near([0, 0, 1], top.ZDir, "top normal");
        Near([0, 0, 5], top.Origin, "top origin");
        Assert.Equal("XY + 5 mm", Planes.Describe(top, NumberUnit.Millimetre));
        // Front: XZ (its normal −Y, as Kerf's), 10 mm towards −Y.
        var front = FrameOf(Facing(box, 0, -1, 0));
        Near([1, 0, 0], front.XDir, "front X");
        Near([0, -1, 0], front.ZDir, "front normal");
        Near([0, -10, 0], front.Origin, "front origin");
        Assert.Equal("XZ + 10 mm", Planes.Describe(front, NumberUnit.Millimetre));
        // Right: YZ, 15 mm towards +X.
        var right = FrameOf(Facing(box, 1, 0, 0));
        Near([0, 1, 0], right.XDir, "right X");
        Near([1, 0, 0], right.ZDir, "right normal");
        Assert.Equal("YZ + 15 mm", Planes.Describe(right, NumberUnit.Millimetre));
    }

    [Fact]
    public void Every_face_of_a_box_has_its_normal_out_of_the_solid_and_every_side_stands_upright()
    {
        foreach (var turn in new[] { 0.0, 30, 90, 135, -60 })
        {
            var box = new Box(30, 20, 10).Rotate(Axis.Z, turn);
            foreach (var face in box.Faces())
            {
                var frame = FrameOf(face);
                var n = face.NormalAt();
                Near([n.X, n.Y, n.Z], frame.ZDir, $"turned {turn}°, the normal");
                // The origin is the model's origin dropped onto the face's plane.
                var p = face.Center();
                var d = n.X * p.X + n.Y * p.Y + n.Z * p.Z;
                Near([n.X * d, n.Y * d, n.Z * d], frame.Origin, $"turned {turn}°, the origin");
                if (Math.Abs(n.Z) < 0.5)
                {
                    // A side: its Y is the model's Z, so a sketch on it stands up.
                    Near([0, 0, 1], frame.YDir, $"turned {turn}°, a side's Y");
                }
                else
                {
                    // The top and the bottom: X is the model's X, whatever the turn.
                    Near([1, 0, 0], frame.XDir, $"turned {turn}°, {(n.Z > 0 ? "the top" : "the bottom")}'s X");
                }
            }
        }
    }

    [Theory]
    [InlineData(44, true)]
    [InlineData(46, false)]
    [InlineData(-44, true)]
    [InlineData(-46, false)]
    public void The_frame_changes_rule_only_where_a_face_crosses_45_degrees(double tilt, bool flat)
    {
        // A box tilted about Y: its top face's normal is the tilt from Z.
        // The face that was the top, its normal now (sin t, 0, cos t): a side may be nearer Z past 45°.
        var top = Facing(new Box(30, 20, 10).Rotate(Axis.Y, tilt), Math.Sin(tilt * Math.PI / 180), 0, Math.Cos(tilt * Math.PI / 180));
        var frame = FrameOf(top);
        var n = frame.ZDir;
        if (flat)
        {
            // X is the model's X dropped onto the plane: square to Y, leaning with the face.
            Assert.Equal(0, frame.XDir.Y, 9);
            Assert.True(frame.XDir.X > 0);
        }
        else
        {
            // Y is the model's Z dropped onto the plane: X is level.
            Assert.Equal(0, frame.XDir.Z, 9);
            Assert.True(frame.YDir.Z > 0);
        }

        Assert.Equal(0, Dot(frame.XDir, n), 9);
    }

    [Fact]
    public void A_top_face_tilted_by_a_hair_keeps_its_frame()
    {
        var level = FrameOf(Facing(new Box(30, 20, 10), 0, 0, 1));
        var tilted = FrameOf(Facing(new Box(30, 20, 10).Rotate(Axis.Y, 0.01).Rotate(Axis.X, 0.01), 0, 0, 1));
        Assert.True(Dot(level.XDir, tilted.XDir) > Math.Cos(0.05 * Math.PI / 180));
    }

    [Fact]
    public void On_a_tilted_and_turned_solid_the_frame_follows_the_rule()
    {
        var part = new Box(30, 20, 10).Rotate(Axis.X, 20).Rotate(Axis.Z, 30);
        var top = FrameOf(Facing(part, 0, 0, 1));
        var n = top.ZDir;
        // Nearer flat: X is the model's X dropped onto the plane, normalised.
        var (x, y, z) = (1 - n.X * n.X, -n.X * n.Y, -n.X * n.Z);
        var length = Math.Sqrt(x * x + y * y + z * z);
        Near([x / length, y / length, z / length], top.XDir, "the top's X");
        var side = FrameOf(Facing(part, 1, 0, 0));
        // Nearer upright: X is level, and Y climbs.
        Assert.Equal(0, side.XDir.Z, 9);
        Assert.True(side.YDir.Z > 0);
    }

    [Fact]
    public async Task The_frame_doesnt_move_when_the_face_grows_or_its_solid_is_filleted()
    {
        var small = FrameOf(Facing(new Box(30, 20, 10), 0, 0, 1));
        var large = FrameOf(Facing(new Box(80, 50, 10), 0, 0, 1));
        Assert.Equal(small, large);
        var side = FrameOf(Facing(new Box(30, 20, 10), 1, 0, 0));
        var longer = FrameOf(Facing(new Box(30, 60, 10), 1, 0, 0));
        Assert.Equal(side, longer);

        var rounded = PartOf(await Last(Box(30, 20, 10), Node("op.fillet", ("shape", Up), ("edges", Call("select.edges", ("shape", Up), ("steps", Steps(".ParallelTo(Axis.Z)")))),
                                                      ("radius", Mm(4)))));
        Assert.Equal(small, FrameOf(Facing(rounded, 0, 0, 1)));
    }

    [Fact]
    public void A_curved_face_isnt_a_plane()
    {
        var cylinder = new Cylinder(5, 10);
        Assert.Null(Planes.FrameOf(cylinder.Faces().First(f => f.GeomType == GeomType.Cylinder)));
    }

    // ----- Conversion, in the graph

    [Fact]
    public async Task A_part_mirrors_about_its_own_side_face()
    {
        // A 10 mm box from x = 0 to 10, mirrored about its +X face and joined: 0 to 20.
        var box = Box(10, 4, 4);
        var moved = Node("op.move", ("shape", Up), ("by", Vector(5, 0, 0)));
        var side = Call("select.faces", ("shape", Up), ("steps", Steps(".GroupBy(Axis.X).Last()")));
        var whole = PartOf(await Last(box, moved, Node("op.mirror", ("shape", Up), ("plane", side), ("result", Choice("join")), ("target", Ref(moved)))));
        Assert.Equal(320, whole.Volume, 6);
        Assert.Equal(0, whole.Bounds().Min.X, 6);
        Assert.Equal(20, whole.Bounds().Max.X, 6);
    }

    [Fact]
    public async Task A_part_turns_about_a_holes_axis()
    {
        // A plate with a hole at x = 10, turned 180° about the hole: the plate swings to the other side of it.
        var plate = Box(30, 20, 4);
        var drill = Node("part.cylinder", ("radius", Mm(2)), ("height", Mm(10)));
        var placed = Node("op.move", ("shape", Up), ("by", Vector(10, 0, 0)));
        var bored = Node("op.cut", ("target", Ref(plate)), ("tool", Up));
        var bore = Call("select.faces", ("shape", Up), ("steps", Steps(".Where(GeomType.Cylinder)")));
        var turned = PartOf(await Last(plate, drill, placed, bored, Node("op.rotate", ("shape", Up), ("axis", bore), ("angle", Deg(180)))));
        Assert.Equal(5, turned.Bounds().Min.X, 6);
        Assert.Equal(35, turned.Bounds().Max.X, 6);
    }

    [Fact]
    public async Task A_named_work_plane_is_used_by_several_nodes()
    {
        var box = Box(20, 20, 20);
        var work = Node("plane.offset", ("plane", PlaneOf("XY")), ("distance", Mm(5))).Named("work");
        var lid = Node("op.split", ("shape", Ref(box)), ("plane", Ref(work)), ("keep", Choice("top")));
        var body = Node("op.split", ("shape", Ref(box)), ("plane", Ref(work)), ("keep", Choice("bottom")));
        var results = await new Evaluator().Evaluate(Linked(box, work, lid, body), TestContext.Current.CancellationToken);
        Assert.Equal("XY + 5 mm", results[work.Id].Summary);
        Assert.Equal(20 * 20 * 5, PartOf(results[lid.Id]).Volume, 6);
        Assert.Equal(20 * 20 * 15, PartOf(results[body.Id]).Volume, 6);
    }

    [Fact]
    public async Task A_plane_of_a_face_has_the_models_origin_or_the_faces_centre()
    {
        // A box off the origin: its top's frame origin is over the model's origin; its centre is over the box's.
        var box = Box(10, 10, 10);
        var moved = Node("op.move", ("shape", Up), ("by", Vector(20, 0, 0)));
        Task<Value> Plane(string origin) => Last(box, moved, Node("plane.of-face", ("face", TopOf("select.faces", Up)), ("origin", Choice(origin))));
        var model = Assert.IsType<PlaneValue>(await Plane("model")).Plane;
        var centre = Assert.IsType<PlaneValue>(await Plane("centre")).Plane;
        Near([0, 0, 5], model.Origin, "the model's origin, dropped");
        Near([20, 0, 5], centre.Origin, "the face's centre");
        Assert.Equal(model.XDir, centre.XDir);
    }

    [Fact]
    public async Task What_cant_stand_for_a_plane_or_an_axis_is_an_error_naming_it()
    {
        var round = Node("part.cylinder", ("radius", Mm(5)), ("height", Mm(10)));
        var curved = Call("select.faces", ("shape", Up), ("steps", Steps(".Where(GeomType.Cylinder)")));
        var e = Assert.IsType<ErrorValue>(await Last(round, Node("op.mirror", ("shape", Up), ("plane", curved))));
        Assert.Equal("swarf.not-a-plane", e.Code);
        Assert.Equal("Plane takes a plane, or one flat face; it was given a cylinder face, which isn't flat.", e.Message);

        var all = Call("select.faces", ("shape", Up), ("steps", Steps(".Where(GeomType.Plane)")));
        e = Assert.IsType<ErrorValue>(await Last(round, Node("op.mirror", ("shape", Up), ("plane", all))));
        Assert.Equal("Plane takes a plane, or one flat face; it was given 2 faces.", e.Message);

        var rim = Call("select.edges", ("shape", Up), ("steps", Steps(".GroupBy(Axis.Z).Last()")));
        e = Assert.IsType<ErrorValue>(await Last(round, Node("op.rotate", ("shape", Up), ("axis", rim))));
        Assert.Equal("swarf.not-an-axis", e.Code);
        Assert.Equal("Axis takes an axis, one straight edge or one round face; it was given a circle edge, which isn't straight.", e.Message);

        var flat = Call("select.faces", ("shape", Up), ("steps", Steps(".GroupBy(Axis.Z).Last()")));
        e = Assert.IsType<ErrorValue>(await Last(round, Node("op.rotate", ("shape", Up), ("axis", flat))));
        Assert.Equal("Axis takes an axis, one straight edge or one round face; it was given a flat face, which has no one axis.", e.Message);
    }

    [Fact]
    public async Task A_straight_edge_is_an_axis()
    {
        // Turned 90° about the box's edge along Y at x = 5, z = 5 (the top right one): it swings round that edge.
        var box = Box(10, 10, 10);
        var edge = Call("select.edges", ("shape", Up), ("steps", Steps(".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()")));
        var turned = PartOf(await Last(box, Node("op.rotate", ("shape", Up), ("axis", edge), ("angle", Deg(90)))));
        // Swung a quarter turn round the edge, one way or the other: past it in x, or above it in z.
        Assert.Equal(1000, turned.Volume, 6);
        var b = turned.Bounds();
        Assert.True(Math.Abs(b.Min.X - 5) < 1e-6 || Math.Abs(b.Min.Z - 5) < 1e-6, $"From ({b.Min.X}, {b.Min.Z}) to ({b.Max.X}, {b.Max.Z}).");
    }

    // ----- A frame that turns warns (D10): remembered with the selection

    [Fact]
    public void A_frame_that_changes_rule_across_45_degrees_warns_and_one_carried_round_doesnt()
    {
        // The face that was the top, tilted by t about Y.
        static Fingerprint Top(Part part, double t = 0) => Fingerprint.Of(new ShapeList<Face>([Facing(part, Math.Sin(t * Math.PI / 180), 0, Math.Cos(t * Math.PI / 180))]));
        var before = Top(new Box(30, 20, 10).Rotate(Axis.Y, 44), 44);
        Assert.NotNull(before.FrameX);
        // Across 45° about Y the frame's X turns by a right angle: loud.
        var across = before.Differences(Top(new Box(30, 20, 10).Rotate(Axis.Y, 46), 46), "faces");
        Assert.NotNull(across);
        Assert.Contains("frame has turned by", across);
        // Tilting the same way without crossing, or turning the part about Z, carries the frame with it: quiet.
        Assert.Null(before.Differences(Top(new Box(30, 20, 10).Rotate(Axis.Y, 40), 40), "faces"));
        var level = Top(new Box(30, 20, 10));
        Assert.Null(level.Differences(Top(new Box(30, 20, 10).Rotate(Axis.Z, 90)), "faces"));
        // And it survives the file's text.
        Assert.Equal(before, Fingerprint.Parse(before.ToString()));
    }

    [Fact]
    public void Planes_and_axes_read_as_a_maker_says_them()
    {
        Assert.Equal("XY", PlaneValue.Named("XY")!.Summary);
        Assert.Equal("XZ - 2 mm", Planes.Describe(Plane.XZ.Offset(-2), NumberUnit.Millimetre));
        Assert.Equal("XY + 1 in", Planes.Describe(Plane.XY.Offset(25.4), NumberUnit.Inch));
        Assert.Equal("Z", AxisValue.Named("Z")!.Summary);
        Assert.Equal("Z through (5, 0, 0) mm", Planes.Describe(Axis.Z.WithPosition(new Point3D(5, 0, 7)), NumberUnit.Millimetre));
        Assert.Equal("-X", Planes.Describe(Axis.X.Reverse(), NumberUnit.Millimetre));
    }
}
