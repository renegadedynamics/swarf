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
        part.Faces().Where(f => f.TryGetPlane(out _)).OrderByDescending(f => f.NormalAt().X * x + f.NormalAt().Y * y + f.NormalAt().Z * z).First();

    private static Frame3D FrameOf(Face face) => Planes.FrameOf(face) ?? throw new Xunit.Sdk.XunitException("Not flat.");

    private static double Dot(Direction3D a, Direction3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    [Fact]
    public void A_boxs_top_front_and_right_faces_are_XY_XZ_and_YZ_moved_along_their_normals()
    {
        var box = new Box(30, 20, 10);
        // Top: XY, 5 mm up.
        var top = FrameOf(Facing(box, 0, 0, 1));
        Near([1, 0, 0], top.XDirection, "top X");
        Near([0, 0, 1], top.ZDirection, "top normal");
        Near([0, 0, 5], top.Origin, "top origin");
        Assert.Equal("XY + 5 mm", Planes.Describe(top, NumberUnit.Millimetre));
        // Front: XZ (its normal −Y, as Kerf's), 10 mm towards −Y.
        var front = FrameOf(Facing(box, 0, -1, 0));
        Near([1, 0, 0], front.XDirection, "front X");
        Near([0, -1, 0], front.ZDirection, "front normal");
        Near([0, -10, 0], front.Origin, "front origin");
        Assert.Equal("XZ + 10 mm", Planes.Describe(front, NumberUnit.Millimetre));
        // Right: YZ, 15 mm towards +X.
        var right = FrameOf(Facing(box, 1, 0, 0));
        Near([0, 1, 0], right.XDirection, "right X");
        Near([1, 0, 0], right.ZDirection, "right normal");
        Assert.Equal("YZ + 15 mm", Planes.Describe(right, NumberUnit.Millimetre));
    }

    [Fact]
    public void Every_face_of_a_box_has_its_normal_out_of_the_solid_and_every_side_stands_upright()
    {
        foreach (var turn in new[] { 0.0, 30, 90, 135, -60 })
        {
            var box = new Box(30, 20, 10).Rotated(Axis3D.ZAxis, Angle.FromDegrees(turn));
            foreach (var face in box.Faces())
            {
                var frame = FrameOf(face);
                var n = face.NormalAt();
                Near([n.X, n.Y, n.Z], frame.ZDirection, $"turned {turn}°, the normal");
                // The origin is the model's origin dropped onto the face's plane.
                var p = face.Center();
                var d = n.X * p.X + n.Y * p.Y + n.Z * p.Z;
                Near([n.X * d, n.Y * d, n.Z * d], frame.Origin, $"turned {turn}°, the origin");
                if (Math.Abs(n.Z) < 0.5)
                {
                    // A side: its Y is the model's Z, so a sketch on it stands up.
                    Near([0, 0, 1], frame.YDirection, $"turned {turn}°, a side's Y");
                }
                else
                {
                    // The top and the bottom: X is the model's X, whatever the turn.
                    Near([1, 0, 0], frame.XDirection, $"turned {turn}°, {(n.Z > 0 ? "the top" : "the bottom")}'s X");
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
        var top = Facing(new Box(30, 20, 10).Rotated(Axis3D.YAxis, Angle.FromDegrees(tilt)), Math.Sin(tilt * Math.PI / 180), 0, Math.Cos(tilt * Math.PI / 180));
        var frame = FrameOf(top);
        var n = frame.ZDirection;
        if (flat)
        {
            // X is the model's X dropped onto the plane: square to Y, leaning with the face.
            Assert.Equal(0, frame.XDirection.Y, 9);
            Assert.True(frame.XDirection.X > 0);
        }
        else
        {
            // Y is the model's Z dropped onto the plane: X is level.
            Assert.Equal(0, frame.XDirection.Z, 9);
            Assert.True(frame.YDirection.Z > 0);
        }

        Assert.Equal(0, Dot(frame.XDirection, n), 9);
    }

    [Fact]
    public void A_top_face_tilted_by_a_hair_keeps_its_frame()
    {
        var level = FrameOf(Facing(new Box(30, 20, 10), 0, 0, 1));
        var tilted = FrameOf(Facing(new Box(30, 20, 10).Rotated(Axis3D.YAxis, Angle.FromDegrees(0.01)).Rotated(Axis3D.XAxis, Angle.FromDegrees(0.01)), 0, 0, 1));
        Assert.True(Dot(level.XDirection, tilted.XDirection) > Math.Cos(0.05 * Math.PI / 180));
    }

    [Fact]
    public void On_a_tilted_and_turned_solid_the_frame_follows_the_rule()
    {
        var part = new Box(30, 20, 10).Rotated(Axis3D.XAxis, Angle.FromDegrees(20)).Rotated(Axis3D.ZAxis, Angle.FromDegrees(30));
        var top = FrameOf(Facing(part, 0, 0, 1));
        var n = top.ZDirection;
        // Nearer flat: X is the model's X dropped onto the plane, normalised.
        var (x, y, z) = (1 - n.X * n.X, -n.X * n.Y, -n.X * n.Z);
        var length = Math.Sqrt(x * x + y * y + z * z);
        Near([x / length, y / length, z / length], top.XDirection, "the top's X");
        var side = FrameOf(Facing(part, 1, 0, 0));
        // Nearer upright: X is level, and Y climbs.
        Assert.Equal(0, side.XDirection.Z, 9);
        Assert.True(side.YDirection.Z > 0);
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

        var rounded = PartOf(await Last(Box(30, 20, 10), Node("op.fillet", ("edges", Select("select.edges", Up, ".ParallelTo(Axis.Z)")),
                                                      ("radius", Mm(4)))));
        Assert.Equal(small, FrameOf(Facing(rounded, 0, 0, 1)));
    }

    [Fact]
    public void A_curved_face_isnt_a_plane()
    {
        var cylinder = new Cylinder(5, 10);
        Assert.Null(Planes.FrameOf(cylinder.Faces().First(f => f.GeometryKind == GeometryKind.Cylinder)));
    }

    // ----- Conversion, in the graph

    [Fact]
    public async Task A_part_mirrors_about_its_own_side_face()
    {
        // A 10 mm box from x = 0 to 10, mirrored about its +X face and joined: 0 to 20.
        var box = Box(10, 4, 4);
        var moved = Node("op.move", ("shape", Up), ("by", Vector(5, 0, 0)));
        var side = Select("select.faces", Up, ".GroupBy(Axis.X).Last()");
        var whole = PartOf(await Last(box, moved, Node("op.mirror", ("shape", Up), ("plane", side), ("result", Choice("join")), ("target", Ref(moved)))));
        Assert.Equal(320, whole.Volume, 6);
        Assert.Equal(0, whole.Bounds().Value.Minimum.X, 6);
        Assert.Equal(20, whole.Bounds().Value.Maximum.X, 6);
    }

    [Fact]
    public async Task A_part_turns_about_a_holes_axis()
    {
        // A plate with a hole at x = 10, turned 180° about the hole: the plate swings to the other side of it.
        var plate = Box(30, 20, 4);
        var drill = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(10)), ("align", Choice("centre")));
        var placed = Node("op.move", ("shape", Up), ("by", Vector(10, 0, 0)));
        var bored = Node("op.cut", ("target", Ref(plate)), ("tool", Up));
        var bore = Pointing(Select("select.faces", Up, ".Where(GeomType.Cylinder)"), "plus-z");
        var turned = PartOf(await Last(plate, drill, placed, bored, Node("op.rotate", ("shape", Up), ("axis", bore), ("angle", Deg(180)))));
        Assert.Equal(5, turned.Bounds().Value.Minimum.X, 6);
        Assert.Equal(35, turned.Bounds().Value.Maximum.X, 6);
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
        Assert.Equal(model.XDirection, centre.XDirection);
    }

    [Fact]
    public async Task What_cant_stand_for_a_plane_or_an_axis_is_an_error_naming_it()
    {
        var round = Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(10)), ("align", Choice("centre")));
        var curved = Select("select.faces", Up, ".Where(GeomType.Cylinder)");
        var e = Assert.IsType<ErrorValue>(await Last(round, Node("op.mirror", ("shape", Up), ("plane", curved))));
        Assert.Equal("swarf.not-a-plane", e.Code);
        Assert.Equal("Plane takes a plane, or one flat face; it was given a cylinder face, which isn't flat.", e.Message);

        var all = Select("select.faces", Up, ".Where(GeomType.Plane)");
        e = Assert.IsType<ErrorValue>(await Last(round, Node("op.mirror", ("shape", Up), ("plane", all))));
        Assert.Equal("Plane takes a plane, or one flat face; it was given 2 faces.", e.Message);

        var rim = Select("select.edges", Up, ".GroupBy(Axis.Z).Last()");
        e = Assert.IsType<ErrorValue>(await Last(round, Node("op.rotate", ("shape", Up), ("axis", rim))));
        Assert.Equal("swarf.not-an-axis", e.Code);
        Assert.Equal("Axis takes an axis: one straight edge, one round face (its axis) or one flat face (its normal); it was given a circle edge, which isn't straight.", e.Message);

        // A flat face is an axis now (its normal, through its centre); a ball's face has no one axis.
        var ball = Node("part.sphere", ("diameter", Mm(10)));
        var ballFace = Select("select.faces", Up, "");
        e = Assert.IsType<ErrorValue>(await Last(ball, Node("op.rotate", ("shape", Up), ("axis", ballFace))));
        Assert.Equal("Axis takes an axis: one straight edge, one round face (its axis) or one flat face (its normal); it was given a sphere face, which has no one axis.", e.Message);
    }

    [Fact]
    public async Task A_straight_edge_is_an_axis()
    {
        // Turned 90° about the box's edge along Y at x = 5, z = 5 (the top right one), its axis kept
        // towards +Y, so the turn is anticlockwise seen from +Y, Z towards X: the box swings up over
        // the edge, x from −5 to 5 and z from 5 to 15, whichever way the edge's curve runs.
        var box = Box(10, 10, 10);
        var edge = Pointing(Select("select.edges", Up, ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()"), "plus-y");
        var turned = PartOf(await Last(box, Node("op.rotate", ("shape", Up), ("axis", edge), ("angle", Deg(90)))));
        Assert.Equal(1000, turned.Volume, 6);
        var b = turned.Bounds().Value;
        Assert.Equal(-5, b.Minimum.X, 6);
        Assert.Equal(5, b.Maximum.X, 6);
        Assert.Equal(5, b.Minimum.Z, 6);
        Assert.Equal(15, b.Maximum.Z, 6);
    }

    // ----- An axis from geometry points, when picked, up, else towards +X, else +Y, whatever the history (D10)

    private static Axis3D Given(Value v) => Assert.IsType<AxisValue>(v).Axis;

    [Theory]
    [InlineData(0, 0, 0, 0, 0, 7, 0, 0, 1)] // along Z
    [InlineData(3, 1, 0, 4, 5, 9, 0.10101525445522108, 0.4040610178208843, 0.9091372900969897)] // climbing
    [InlineData(0, 0, 5, 10, 0, 5, 1, 0, 0)] // level, along X
    [InlineData(0, 0, 0, 3, 4, 0, 0.6, 0.8, 0)] // level, across
    [InlineData(0, 0, 0, -3, 4, 0, 0.6, -0.8, 0)] // level, the other way across: towards +X still
    [InlineData(2, 0, 1, 2, 6, 1, 0, 1, 0)] // along Y
    public void An_edge_and_the_same_edge_reversed_give_the_same_axis(double ax, double ay, double az, double bx, double by, double bz, double dx, double dy, double dz)
    {
        var (a, b) = (new Point3D(ax, ay, az), new Point3D(bx, by, bz));
        var forward = Given(Planes.AxisOfEdges(new ShapeList<Edge>([global::Kerf.Construction.ShapeFactory.Line(a, b).Value]), "Axis", KeptWays.Picked(b - a)));
        var backward = Given(Planes.AxisOfEdges(new ShapeList<Edge>([global::Kerf.Construction.ShapeFactory.Line(b, a).Value]), "Axis", KeptWays.Picked(a - b)));
        Near([dx, dy, dz], forward.Direction, "forward");
        Near([dx, dy, dz], backward.Direction, "backward");
        Assert.True(forward.IsCoaxial(backward, Constants.AngularTolerance, 1e-5), "the same line");
    }

    [Fact]
    public void An_edge_level_to_rounding_points_towards_X_not_by_its_last_bit()
    {
        // A level edge whose ends differ in z by rounding alone: towards +X either way, not up or down by the noise.
        foreach (var noise in new[] { 1e-13, -1e-13 })
        {
            var axis = Given(Planes.AxisOfEdges(new ShapeList<Edge>([global::Kerf.Construction.ShapeFactory.Line(new Point3D(10, 0, 5), new Point3D(0, 0, 5 + noise)).Value]), "Axis", KeptWays.Picked(new Vector3D(-10, 0, noise))));
            Assert.True(axis.Direction.X > 0.999, $"noise {noise}: ({axis.Direction.X}, {axis.Direction.Y}, {axis.Direction.Z})");
        }
    }

    // A plate with a hole at x = 8, drilled by a cylinder pointing up, or one turned over to point down.
    private static (Node[] Nodes, Call Bore) Drilled(bool down)
    {
        var plate = Box(30, 20, 4);
        var drill = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(10)), ("align", Choice("centre")));
        var turned = Node("op.rotate", ("shape", Up), ("axis", AxisOf("X")), ("angle", Deg(down ? 180 : 0)));
        var placed = Node("op.move", ("shape", Up), ("by", Vector(8, 0, 0)));
        var bored = Node("op.cut", ("target", Ref(plate)), ("tool", Up));
        return ([plate, drill, turned, placed, bored], Pointing(Select("select.faces", Up, ".Where(GeomType.Cylinder)"), "plus-z"));
    }

    [Fact]
    public async Task A_hole_drilled_down_and_one_drilled_up_have_the_same_axis_and_turn_the_same_way()
    {
        var parts = new List<Part>();
        var raw = new List<double>();
        foreach (var down in new[] { false, true })
        {
            var (nodes, bore) = Drilled(down);
            var bored = PartOf(await Last(nodes));
            var face = bored.Faces().First(f => f.GeometryKind == GeometryKind.Cylinder);
            raw.Add(face.AxisOfRotation!.Value.Direction.Z);
            Near([0, 0, 1], Given(Planes.AxisOfFaces(new ShapeList<Face>([face]), "Axis", "plus-z")).Direction, down ? "drilled down" : "drilled up");
            parts.Add(PartOf(await Last([.. nodes, Node("op.rotate", ("shape", Up), ("axis", bore), ("angle", Deg(90)))])));
        }

        // The surfaces themselves point opposite ways, which is what the rule is for.
        Assert.True(raw[0] * raw[1] < 0, $"The bores' own axes: {raw[0]}, {raw[1]}.");
        // Turned 90° anticlockwise seen from above, about x = 8: the plate (x −15 to 15, y −10 to 10) swings to x −2 to 18,
        // y −23 to 7, both times.
        foreach (var turned in parts)
        {
            var b = turned.Bounds().Value;
            Assert.Equal(-2, b.Minimum.X, 6);
            Assert.Equal(18, b.Maximum.X, 6);
            Assert.Equal(-23, b.Minimum.Y, 6);
            Assert.Equal(7, b.Maximum.Y, 6);
        }
    }

    [Fact]
    public void A_cylinder_and_its_mirror_image_have_the_same_axis()
    {
        var cylinder = new Cylinder(5, 10).Translated(new Vector3D(3, 4, 0));
        var mirrored = cylinder.Mirrored(Frame3D.XY);
        Face Side(Part p) => p.Faces().First(f => f.GeometryKind == GeometryKind.Cylinder);
        Assert.True(Side(cylinder).AxisOfRotation!.Value.Direction.Z * Side(mirrored).AxisOfRotation!.Value.Direction.Z < 0, "the surfaces' own axes are opposite");
        var a = Given(Planes.AxisOfFaces(new ShapeList<Face>([Side(cylinder)]), "Axis", "plus-z"));
        var b = Given(Planes.AxisOfFaces(new ShapeList<Face>([Side(mirrored)]), "Axis", "plus-z"));
        Near([0, 0, 1], a.Direction, "the cylinder");
        Near([0, 0, 1], b.Direction, "its mirror image");
        Assert.True(a.IsCoaxial(b, Constants.AngularTolerance, 1e-5));
    }

    [Theory]
    [InlineData(0, 0, -1, 0, 0, 1)]
    [InlineData(-1, 0, 0, 1, 0, 0)]
    [InlineData(0, -1, 0, 0, 1, 0)]
    [InlineData(-0.6, 0, -0.8, 0.6, 0, 0.8)]
    [InlineData(0.6, 0, -0.8, -0.6, 0, 0.8)]
    [InlineData(1e-12, -1, 0, 0, 1, 0)] // across Z and X only by rounding: by +Y
    public void A_pick_points_an_axis_up_else_towards_X_else_Y(double x, double y, double z, double px, double py, double pz)
    {
        var axis = KeptWays.Of(Axis3D.Through(new Point3D(1, 2, 3), new Vector3D(x, y, z)), KeptWays.Picked(new Vector3D(x, y, z)), "The edge");
        Assert.True(Math.Abs(axis.Direction.X - px) < 1e-9 && Math.Abs(axis.Direction.Y - py) < 1e-9 && Math.Abs(axis.Direction.Z - pz) < 1e-9,
            $"({axis.Direction.X}, {axis.Direction.Y}, {axis.Direction.Z})");
        Assert.Equal(new Point3D(1, 2, 3), axis.Origin);
    }

    [Fact]
    public void A_derived_axis_says_which_way_it_points()
    {
        Assert.Equal("pointing up (+Z)", Planes.Pointing(Axis3D.ZAxis));
        Assert.Equal("pointing along +X", Planes.Pointing(Axis3D.XAxis));
        Assert.Equal("pointing along +Y", Planes.Pointing(Axis3D.YAxis));
        Assert.Equal("pointing upward, along (0.6, 0, 0.8)", Planes.Pointing(Axis3D.Through(Point3D.Origin, new Vector3D(0.6, 0, 0.8))));
        Assert.Equal("pointing level, along (0.6, 0.8, 0)", Planes.Pointing(Axis3D.Through(Point3D.Origin, new Vector3D(0.6, 0.8, 0))));
    }

    [Theory]
    [InlineData(90)]
    [InlineData(-90)]
    public async Task Revolve_and_a_pattern_round_a_circle_turn_the_other_way_for_a_negative_angle(double angle)
    {
        // A pattern of three copies of a small block at x = 10, over the angle about Z: positive goes anticlockwise seen
        // from above, towards +Y; negative towards −Y.
        var block = Node("op.move", ("shape", Up), ("by", Vector(10, 0, 0)));
        var pattern = PartOf(await Last(Box(2, 2, 2), block, Node("op.pattern-circle", ("shape", Up), ("count", Plain(3)), ("axis", AxisOf("Z")), ("angle", Deg(angle)))));
        var b = pattern.Bounds().Value;
        Assert.Equal(angle > 0 ? 11 : 1, b.Maximum.Y, 6);
        Assert.Equal(angle > 0 ? -1 : -11, b.Minimum.Y, 6);

        // A square in XY, revolved about X through y = 5: positive turns anticlockwise seen from +X, Y towards Z, so the
        // square, below the axis in y, swings down in z; negative swings it up.
        var about = Call("axis.through", ("axis", AxisOf("X")), ("point", Vector(0, 5, 0)));
        var revolved = PartOf(await Last(Rect(2, 2), Node("op.revolve", ("sketch", Up), ("axis", about), ("angle", Deg(angle)))));
        var r = revolved.Bounds().Value;
        Assert.True(angle > 0 ? r.Maximum.Z < 1e-6 && r.Minimum.Z < -3 : r.Minimum.Z > -1e-6 && r.Maximum.Z > 3, $"z from {r.Minimum.Z} to {r.Maximum.Z}");
    }

    [Fact]
    public async Task A_turn_of_nothing_is_refused()
    {
        var e = Assert.IsType<ErrorValue>(await Last(Box(2, 2, 2), Node("op.pattern-circle", ("shape", Up), ("count", Plain(3)), ("angle", Deg(0)))));
        Assert.Equal("swarf.zero-angle", e.Code);
    }

    // ----- A 45° face, an ordinary chamfer, keeps one frame whatever its size (D10)

    [Theory]
    [InlineData(10, 2)]
    [InlineData(10, 3)]
    [InlineData(10, 4.1)]
    [InlineData(10, 3.7)]
    [InlineData(11.3, 2.7)]
    [InlineData(10, 0.5)]
    [InlineData(10, 1.1)]
    [InlineData(10, 2.2)]
    [InlineData(12, 5.3)]
    [InlineData(7.5, 1.25)]
    [InlineData(13.7, 3.3)]
    [InlineData(20, 6.6)]
    [InlineData(9.9, 0.7)]
    public async Task A_chamfers_frame_doesnt_turn_with_its_size(double height, double length)
    {
        // The chamfer on the top edge along Y at +X: its face's normal is (1, 0, 1)/√2, at 45° exactly, so on a knife-edge
        // to the last bit. Taken as nearer flat, always: X is the model's X dropped onto it, (1, 0, −1)/√2.
        var edge = Select("select.edges", Up, ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()");
        var chamfered = PartOf(await Last(Box(30, 20, height), Node("op.chamfer", ("edges", edge), ("length", Mm(length)))));
        var frame = FrameOf(Facing(chamfered, 1, 0, 1));
        var h = Math.Sqrt(0.5);
        Near([h, 0, h], frame.ZDirection, "the normal");
        Near([h, 0, -h], frame.XDirection, "X");
        Near([0, 1, 0], frame.YDirection, "Y");
    }

    [Theory]
    [InlineData(44.999, true)]
    [InlineData(45, true)]
    [InlineData(45.001, false)]
    [InlineData(-44.999, true)]
    [InlineData(-45, true)]
    [InlineData(-45.001, false)]
    [InlineData(134.999, false)]
    [InlineData(135, true)]
    [InlineData(135.001, true)]
    public void A_face_at_45_degrees_is_nearer_flat_tilted_about_X_or_Y(double tilt, bool flat)
    {
        var t = tilt * Math.PI / 180;
        // Tilted about Y, normal (sin t, 0, cos t); about X, (0, −sin t, cos t); worked out, and on a box turned so.
        foreach (var (about, n) in new[] { (Axis3D.YAxis, (Math.Sin(t), 0.0, Math.Cos(t))), (Axis3D.XAxis, (0.0, -Math.Sin(t), Math.Cos(t))) })
        {
            var sums = Planes.Frame(n.Item1, n.Item2, n.Item3, 0, 0, 0);
            var face = FrameOf(Facing(new Box(30, 20, 10).Rotated(about, Angle.FromDegrees(tilt)), n.Item1, n.Item2, n.Item3));
            foreach (var (frame, what) in new[] { (sums, "sums"), (face, "face") })
            {
                var label = $"{tilt}° about {(about == Axis3D.YAxis ? "Y" : "X")}, {what}";
                if (flat)
                {
                    // X is the model's X dropped onto the plane: no Y in it.
                    Assert.True(Math.Abs(frame.XDirection.Y) < 1e-9 && frame.XDirection.X > 0, $"{label}: X ({frame.XDirection.X}, {frame.XDirection.Y}, {frame.XDirection.Z})");
                }
                else
                {
                    // Y is the model's Z dropped onto the plane: X is level.
                    Assert.True(Math.Abs(frame.XDirection.Z) < 1e-9 && frame.YDirection.Z > 0, $"{label}: X ({frame.XDirection.X}, {frame.XDirection.Y}, {frame.XDirection.Z})");
                }
            }
        }
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(0, 0, -1)]
    [InlineData(1, 0, 0)]
    [InlineData(-1, 0, 0)]
    [InlineData(0, 1, 0)]
    [InlineData(0, -1, 0)]
    public void A_normal_along_an_axis_to_rounding_keeps_its_frame(double x, double y, double z)
    {
        // A normal exactly along an axis is no knife-edge: the frame of one a hair off it, either way, is the same to a hair.
        var exact = Planes.Frame(x, y, z, 0, 0, 5);
        foreach (var (dx, dy, dz) in new[] { (1e-12, 0.0, 0.0), (-1e-12, 0, 0), (0, 1e-12, 0), (0, -1e-12, 0), (0, 0, 1e-12), (0, 0, -1e-12) })
        {
            var near = Planes.Frame(x + dx, y + dy, z + dz, 0, 0, 5);
            Assert.True(Dot(exact.XDirection, near.XDirection) > 1 - 1e-12 && Dot(exact.ZDirection, near.ZDirection) > 1 - 1e-12, $"({x}, {y}, {z}) moved by ({dx}, {dy}, {dz})");
        }
    }

    [Fact]
    public void Every_normal_gives_a_square_frame_its_X_never_dropped_to_nothing()
    {
        // The model's X (or Z) dropped onto the plane is at least cos 45° long on the side of 45° it is used, so no normal,
        // even one along X under the flat rule's knife-edge, makes it vanish. Swept over the sphere, and the 45° cone.
        var angles = Enumerable.Range(0, 73).Select(i => i * 5.0).Concat([44.9999999, 45, 45.0000001, 134.9999999, 135, 135.0000001]).ToList();
        foreach (var polar in angles.Where(a => a <= 180))
        {
            foreach (var azimuth in angles)
            {
                var (p, a) = (polar * Math.PI / 180, azimuth * Math.PI / 180);
                var frame = Planes.Frame(Math.Sin(p) * Math.Cos(a), Math.Sin(p) * Math.Sin(a), Math.Cos(p), 0, 0, 0);
                var label = $"polar {polar}°, azimuth {azimuth}°";
                Assert.True(Math.Abs(Dot(frame.XDirection, frame.XDirection) - 1) < 1e-9, label);
                Assert.True(Math.Abs(Dot(frame.XDirection, frame.ZDirection)) < 1e-9, label);
                Assert.True(double.IsFinite(frame.XDirection.X) && double.IsFinite(frame.Origin.X), label);
            }
        }
    }

    // ----- A frame that turns warns (D10): remembered with the selection

    [Fact]
    public void A_frame_that_changes_rule_across_45_degrees_warns_and_one_carried_round_doesnt()
    {
        // The face that was the top, tilted by t about Y.
        static Expectation Top(Part part, double t = 0) => Expectation.Of(new ShapeList<Face>([Facing(part, Math.Sin(t * Math.PI / 180), 0, Math.Cos(t * Math.PI / 180))]), part);
        var before = Top(new Box(30, 20, 10).Rotated(Axis3D.YAxis, Angle.FromDegrees(44)), 44);
        Assert.NotNull(before.FrameX);
        // Across 45° about Y the frame's X turns by a right angle: loud.
        var across = Values.InWords.Plain(before.Differences(Top(new Box(30, 20, 10).Rotated(Axis3D.YAxis, Angle.FromDegrees(46)), 46), "faces"));
        Assert.NotNull(across);
        Assert.Contains("frame has turned by", across);
        // Tilting the same way without crossing, or turning the part about Z, carries the frame with it: quiet.
        Assert.Null(before.Differences(Top(new Box(30, 20, 10).Rotated(Axis3D.YAxis, Angle.FromDegrees(40)), 40), "faces"));
        // (A part with one way round, a hole off its centre: a plain box turned a quarter is the same box turned over too,
        // so which face was its top can't be told, and that warns, D6.)
        Part holed = ((Part)new Box(30, 20, 10)).Subtract(Placement.At(new Point3D(8, 3, 0)) * new Cylinder(2, 20)).Value;
        var level = Top(holed);
        Assert.Null(level.Differences(Top(holed.Rotated(Axis3D.ZAxis, Angle.FromDegrees(90))), "faces"));
        Assert.Contains("may not be what was chosen", Top(new Box(30, 20, 10)).Differences(Top(new Box(30, 20, 10).Rotated(Axis3D.ZAxis, Angle.FromDegrees(90))), "faces"));
        // And it survives the file: both directions are kept in the selector's "expect", as its frame.
        var graph = Linked(Box(30, 20, 10), Selecting("select.faces", Up, ".GroupBy(Axis.Z).Last()", before));
        var json = Files.GraphFile.Write(graph);
        Assert.Contains("\"frame\"", json);
        var read = Assert.IsType<Selector>(Files.GraphFile.Read(json).Nodes[1].Arguments["select"]);
        Assert.Equal(before, read.Expect);
        Assert.Equal(before.FrameX, read.Expect!.FrameX);
        Assert.Equal(before.FrameNormal, read.Expect.FrameNormal);
    }

    [Fact]
    public void A_face_that_flips_over_warns_that_it_faces_another_way()
    {
        // The same X, the normal reversed: a top face become a bottom one. A plane or a sketch on it turns over, and a Split
        // on it keeps the other side, so it is loud, though X hasn't turned at all.
        static Expectation Face(double[] normal) => new(1, ["plane"]) { Elements = [new Element("plane", [0, 0, 5], [30, 20, 0], 600, [[0, 0, 1]])], FrameX = [1, 0, 0], FrameNormal = normal };
        var flipped = Values.InWords.Plain(Face([0, 0, 1]).Differences(Face([0, 0, -1]), "faces"));
        Assert.NotNull(flipped);
        Assert.Contains("faces another way, its normal turned by 180°", flipped);
        Assert.DoesNotContain("in its plane", flipped);
        // Tipped by more than 30°, X carried with it: the same warning, for the normal.
        var tipped = Values.InWords.Plain(Face([0, 0, 1]).Differences(Face([0, Math.Sin(40 * Math.PI / 180), Math.Cos(40 * Math.PI / 180)]), "faces"));
        Assert.NotNull(tipped);
        Assert.Contains("its normal turned by 40°", tipped);
        // Tipped by less, quiet.
        Assert.Null(Face([0, 0, 1]).Differences(Face([0, Math.Sin(20 * Math.PI / 180), Math.Cos(20 * Math.PI / 180)]), "faces"));
        // Turned in its plane, facing the same way: said as a turn in its plane.
        var turned = new Expectation(1, ["plane"]) { Elements = [new Element("plane", [0, 0, 5], [30, 20, 0], 600, [[0, 0, 1]])], FrameX = [1, 0, 0], FrameNormal = [0, 0, 1] }
            .Differences(new Expectation(1, ["plane"]) { Elements = [new Element("plane", [0, 0, 5], [30, 20, 0], 600, [[0, 0, 1]])], FrameX = [0, 1, 0], FrameNormal = [0, 0, 1] }, "faces");
        Assert.NotNull(turned);
        Assert.Contains("frame has turned by 90° in its plane", turned);
    }

    [Fact]
    public void Planes_and_axes_read_as_a_maker_says_them()
    {
        Assert.Equal("XY", PlaneValue.Named("XY")!.Summary);
        Assert.Equal("XZ - 2 mm", Planes.Describe(Frame3D.XZ.Offset(-2), NumberUnit.Millimetre));
        Assert.Equal("XY + 1 in", Planes.Describe(Frame3D.XY.Offset(25.4), NumberUnit.Inch));
        Assert.Equal("Z", AxisValue.Named("Z")!.Summary);
        Assert.Equal("Z through (5, 0, 0) mm", Planes.Describe(Axis3D.ZAxis.WithOrigin(new Point3D(5, 0, 7)), NumberUnit.Millimetre));
        // Only a standard axis's own way is written by its key, so what is printed reads back (no -X, which isn't read).
        Assert.Equal("an axis through the origin, along (-1, 0, 0)", Planes.Describe(Axis3D.XAxis.Reversed(), NumberUnit.Millimetre));
    }
}
