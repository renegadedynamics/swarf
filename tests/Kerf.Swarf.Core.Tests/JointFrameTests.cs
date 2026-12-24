using Kerf.Geometry;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.Asm;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A frame taken from a part, for a joint to hold it by (C34; docs/assemblies.md): where it is and which way it points for each thing that
/// may be picked, the same however the part was made; what it refuses, saying what to do instead; and that no edit moves or turns it on its
/// part with nothing said.
/// </summary>
public sealed class JointFrameTests
{
    private const string Hole = ".Where(GeomType.Cylinder)", Rim = ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()", Top = ".GroupBy(Axis.Z).Last()", End = ".GroupBy(Axis.X).Last()";

    // A plate 60 × 30 × 10 about the origin, with a hole off its middle, turned about an axis; and what cut it, turned as well.
    private sealed record Plate(double Length = 60, double Width = 30, double Height = 10, double HoleX = -10, double Radius = 4, double CutterTurn = 0, string CutterAxis = "Z", double Turn = 0, string Axis = "Z",
                                double Notch = 0, double Sink = 0, bool Mirrored = false)
    {
        public Node[] Nodes()
        {
            var body = Node("part.box", ("length", Mm(Length)), ("width", Mm(Width)), ("height", Mm(Height)), ("align", Choice("centre"))).WithId("body");
            var cutter = Node("part.cylinder", ("diameter", Mm(2 * Radius)), ("height", Mm(50)), ("align", Choice("centre"))).WithId("cutter");
            var turned = Node("op.rotate", ("shape", Ref(cutter)), ("axis", AxisOf(CutterAxis)), ("angle", Deg(CutterTurn))).WithId("cutter-turned");
            var moved = Node("op.move", ("shape", Ref(turned)), ("by", Vector(HoleX, 0, 0))).WithId("cutter-moved");
            var plate = Node("op.cut", ("target", Ref(body)), ("tool", Ref(moved))).WithId("cut");
            var nodes = new List<Node> { body, cutter, turned, moved, plate };
            void Then(Node node)
            {
                nodes.Add(node);
                plate = node;
            }

            if (Notch > 0)
            {
                // A step right across one end, half the thickness deep: the top is shorter, and the part is no smaller.
                var step = Node("part.box", ("length", Mm(2 * Notch)), ("width", Mm(100)), ("height", Mm(Height)), ("align", Choice("centre"))).WithId("step");
                var there = Node("op.move", ("shape", Ref(step)), ("by", Vector(Length / 2, 0, Height / 2))).WithId("step-moved");
                nodes.AddRange([step, there]);
                Then(Node("op.cut", ("target", Ref(plate)), ("tool", Ref(there))).WithId("stepped"));
            }

            if (Sink > 0)
            {
                Then(Node("op.chamfer", ("edges", Select("select.edges", Ref(plate), Rim)), ("length", Mm(Sink))).WithId("sunk"));
            }

            if (Mirrored)
            {
                Then(Node("op.mirror", ("shape", Ref(plate)), ("plane", PlaneOf("YZ")), ("result", Choice("new"))).WithId("mirrored"));
            }

            if (Turn != 0)
            {
                Then(Node("op.rotate", ("shape", Ref(plate)), ("axis", AxisOf(Axis)), ("angle", Deg(Turn))).WithId("turned"));
            }

            return [.. nodes, Node("op.move", ("shape", Ref(plate)), ("by", Vector(0, 0, 0))).WithId("lid-shape").Named("lid shape")];
        }
    }

    private static readonly Node Lid = Part("lid", Ref(Node("op.move").WithId("lid-shape")), At(100, 0, 0), Turn(90)).WithId("lid");

    private static Selector Of(string rule, bool edges = false, string part = "lid") => Select(edges ? "select.edges" : "select.faces", new NodeReference(new NodeId(part)), rule);

    private static Node Frame(Selector pick, string points = "out", string at = "middle", string zero = "x", params (string, Argument)[] more) =>
        Node("asm.frame", [("pick", pick), ("points", Choice(points)), ("at", Choice(at)), ("zero", Choice(zero)), .. more]).WithId("hinge").Named("hinge");

    private static Graph Model(Plate plate, Node frame, params Node[] more) => Linked([.. plate.Nodes(), Assembly("box", [Lid, .. more, frame]).WithId("box")]);

    private static async Task<Value> Run(Graph graph) => (await Asm.Run(graph))[new NodeId("hinge")];

    private static async Task<Frame3D> Made(Plate plate, Node frame) => Assert.IsType<JointFrameValue>(await Run(Model(plate, frame))).Frame;

    private static async Task<ErrorValue> Failed(Plate plate, Node frame) => Assert.IsType<ErrorValue>(await Run(Model(plate, frame)));

    private static void Is(Frame3D frame, (double X, double Y, double Z) origin, (double X, double Y, double Z) z, (double X, double Y, double Z)? x = null)
    {
        void Near(double a, double b) => Assert.True(Math.Abs(a - b) < 1e-6, $"{frame}");
        Near(origin.X, frame.Origin.X);
        Near(origin.Y, frame.Origin.Y);
        Near(origin.Z, frame.Origin.Z);
        Near(z.X, frame.ZDirection.X);
        Near(z.Y, frame.ZDirection.Y);
        Near(z.Z, frame.ZDirection.Z);
        if (x is { } way)
        {
            Near(way.X, frame.XDirection.X);
            Near(way.Y, frame.XDirection.Y);
            Near(way.Z, frame.XDirection.Z);
        }

        // Right-handed always: Y is Z across X.
        var (a, b) = (frame.ZDirection, frame.XDirection);
        Near(a.Y * b.Z - a.Z * b.Y, frame.YDirection.X);
        Near(a.Z * b.X - a.X * b.Z, frame.YDirection.Y);
        Near(a.X * b.Y - a.Y * b.X, frame.YDirection.Z);
    }

    private static void Quiet(string? said) => Assert.True(said is null, said);

    private static double Between(Direction3D a, Direction3D b) => Math.Acos(Math.Clamp(a.X * b.X + a.Y * b.Y + a.Z * b.Z, -1, 1)) * 180 / Math.PI;

    // ----- What each thing picked gives

    [Fact]
    public async Task Each_thing_picked_has_its_place_and_its_way()
    {
        var plate = new Plate();
        Is(await Made(plate, Frame(Of(Top))), (0, 0, 5), (0, 0, 1), (1, 0, 0));
        Is(await Made(plate, Frame(Of(".GroupBy(Axis.Z).First()"))), (0, 0, -5), (0, 0, -1), (1, 0, 0));
        Is(await Made(plate, Frame(Of(Top), "minus-z")), (0, 0, 5), (0, 0, -1), (1, 0, 0));
        Is(await Made(plate, Frame(Of(Rim, true))), (-10, 0, 5), (0, 0, 1), (1, 0, 0));
        Is(await Made(plate, Frame(Of(Rim, true), "minus-z", zero: "y")), (-10, 0, 5), (0, 0, -1), (0, 1, 0));
        Is(await Made(plate, Frame(Of(Hole), "plus-z")), (-10, 0, 0), (0, 0, 1), (1, 0, 0));
        Is(await Made(plate, Frame(Of(Hole), "minus-z")), (-10, 0, 0), (0, 0, -1), (1, 0, 0));
        // An upright edge at a corner: its middle, and each of its ends, whichever way Z runs.
        const string corner = ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()";
        Is(await Made(plate, Frame(Of(corner, true), "plus-z")), (30, 15, 0), (0, 0, 1), (1, 0, 0));
        Is(await Made(plate, Frame(Of(corner, true), "plus-z", "end")), (30, 15, 5), (0, 0, 1), (1, 0, 0));
        Is(await Made(plate, Frame(Of(corner, true), "plus-z", "start")), (30, 15, -5), (0, 0, 1), (1, 0, 0));
        Is(await Made(plate, Frame(Of(corner, true), "minus-z", "end")), (30, 15, -5), (0, 0, -1), (1, 0, 0));
    }

    [Theory]
    [InlineData("part.sphere")]
    [InlineData("part.cone")]
    [InlineData("part.cylinder")]
    public async Task A_ball_a_cone_and_a_pin_moved_and_turned_have_theirs(string made)
    {
        var shape = made switch
        {
            "part.sphere" => Node(made, ("diameter", Mm(16)), ("align", Choice("centre"))),
            "part.cone" => Node(made, ("diameter", Mm(16)), ("tip", Mm(8)), ("height", Mm(20)), ("align", Choice("centre"))),
            _ => Node(made, ("diameter", Mm(16)), ("height", Mm(20)), ("align", Choice("centre"))),
        };
        var turned = Node("op.rotate", ("shape", Ref(shape)), ("axis", AxisOf("Y")), ("angle", Deg(30)));
        var moved = Node("op.move", ("shape", Ref(turned)), ("by", Vector(7, -3, 11))).Named("round");
        var part = Part("lid", Ref(moved)).WithId("lid");
        var kind = made switch { "part.sphere" => "Sphere", "part.cone" => "Cone", _ => "Cylinder" };
        var value = Assert.IsType<JointFrameValue>(await Run(Linked(shape, turned, moved, Assembly("box", part, Frame(Of($".Where(GeomType.{kind})"), "plus-z", zero: "y")))));
        var (s, c) = (Math.Sin(Math.PI / 6), Math.Cos(Math.PI / 6));
        Is(value.Frame, (7, -3, 11), made == "part.sphere" ? (0, 0, 1) : (s, 0, c), (0, 1, 0));
    }

    [Fact]
    public async Task Zero_may_be_from_an_edge_or_a_face_and_the_frame_moved_and_turned_from_there()
    {
        var plate = new Plate(Turn: 25);
        var side = Of(".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()", true); // refused below
        // The plate turned 25°, so its long edges are 25° round from its X as drawn.
        var (c, s) = (Math.Cos(25 * Math.PI / 180), Math.Sin(25 * Math.PI / 180));
        var longEdge = Of(".GroupBy(ShapeKey.Length).Last().GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()", true);
        Is(await Made(plate, Frame(Of(Top), zero: "pick", more: [("zero-pick", longEdge), ("zero-points", Choice("plus-x"))])), (0, 0, 5), (0, 0, 1), (c, s, 0));
        Is(await Made(plate, Frame(Of(Top), zero: "pick", more: [("zero-pick", longEdge), ("zero-points", Choice("minus-x"))])), (0, 0, 5), (0, 0, 1), (-c, -s, 0));
        Is(await Made(plate, Frame(Of(Top), zero: "pick", more: [("zero-pick", Of(End))])), (0, 0, 5), (0, 0, 1), (c, s, 0));
        Assert.Equal((JointFrames.BadZeroPick, "zero-pick"), await Failed(plate, Frame(Of(Top), zero: "pick", more: [("zero-pick", side), ("zero-points", Choice("plus-z"))])) is var e ? (e.Code, e.Input) : default);
        // Moved along its own ways, then turned about its Z where it is.
        Is(await Made(new Plate(), Frame(Of(".GroupBy(Axis.X).Last()"), zero: "y", more: [("offset", Vector(2, 3, 4)), ("turn", Deg(90))])), (34, 2, 3), (1, 0, 0), (0, 0, 1));
        Is(await Made(new Plate(), Frame(Of(Top), more: [("offset", Vector(-2, 3, -4)), ("turn", Deg(-450))])), (-2, 3, 1), (0, 0, 1), (0, -1, 0));
    }

    [Fact]
    public async Task It_is_on_its_part_wherever_that_is_and_of_the_shape_as_it_is_drawn()
    {
        var value = Assert.IsType<JointFrameValue>(await Run(Model(new Plate(), Frame(Of(Rim, true)))));
        Assert.Equal(("lid", new NodeId("lid")), (value.PartName!, value.Part!.Value));
        Is(value.Frame, (-10, 0, 5), (0, 0, 1), (1, 0, 0));
        Is(value.Shown, (100, -10, 5), (0, 0, 1), (0, 1, 0)); // the lid is turned a quarter, then 100 along X
    }

    [Fact]
    public async Task Two_parts_of_one_shape_each_have_their_own()
    {
        var other = Part("other", Ref(Node("op.move").WithId("lid-shape"))).WithId("other");
        var second = Frame(Of(Top, part: "other")).WithId("second").Named("second");
        var results = await Asm.Run(Model(new Plate(), Frame(Of(Top)), other, second));
        var (a, b) = ((JointFrameValue)results[new NodeId("hinge")], (JointFrameValue)results[new NodeId("second")]);
        Assert.Equal(("lid", "other"), (a.PartName, b.PartName));
        Assert.Equal(a.Frame, b.Frame);
        Assert.NotEqual(a.Shown, b.Shown);
        // And one refused says its own part, though the two are worked out once.
        results = await Asm.Run(Model(new Plate(), Frame(Of(Hole)), other, Frame(Of(Hole, part: "other")).WithId("second").Named("second")));
        Assert.Contains("no way out of lid", ((ErrorValue)results[new NodeId("hinge")]).Message);
        Assert.Contains("no way out of other", ((ErrorValue)results[new NodeId("second")]).Message);
    }

    // ----- The probes: nothing of how the part was made shows

    [Theory]
    [InlineData(37, "Z")]
    [InlineData(-120, "Z")]
    [InlineData(180, "X")]
    [InlineData(180, "Y")]
    public async Task How_the_hole_was_cut_doesnt_turn_it(double turn, string axis)
    {
        var cut = new Plate(CutterTurn: turn, CutterAxis: axis);
        Is(await Made(cut, Frame(Of(Rim, true))), (-10, 0, 5), (0, 0, 1), (1, 0, 0));
        Is(await Made(cut, Frame(Of(Hole), "plus-z")), (-10, 0, 0), (0, 0, 1), (1, 0, 0));
        // Nor is it said to have changed, by what it remembers of the plate with the hole cut another way.
        // The selector's own check tells a circle and a round face by a point on them, where the cutter's seam is, so it does say they are others:
        // not a word of the frame.
        foreach (var frame in new[] { Frame(Of(Rim, true)), Frame(Of(Hole), "plus-z") })
        {
            Assert.True(await Said(new Plate(), cut, frame) is not { } said || (said.StartsWith("Face or edge: ", StringComparison.Ordinal) && !said.Contains('|')));
        }
    }

    [Fact]
    public async Task A_level_axis_tilted_a_hair_keeps_its_way()
    {
        // Laid on its side the hole's axis is level, along X, where Swarf's rule for an axis turns round.
        var ways = new List<Direction3D>();
        foreach (var turn in new[] { 85, 89.99, 89.999, 90, 90.001, 90.01, 95 })
        {
            ways.Add((await Made(new Plate(Turn: turn, Axis: "Y"), Frame(Of(Hole), "plus-x", zero: "y"))).ZDirection);
        }

        Assert.All(ways, w => Assert.True(w.X > 0.99, $"{w}"));
    }

    [Fact]
    public async Task Nothing_jumps_as_the_part_is_tilted_past_45_degrees()
    {
        Frame3D? before = null;
        for (var turn = 0.0; turn <= 80; turn += 2.5)
        {
            var now = await Made(new Plate(Turn: turn, Axis: "Y"), Frame(Of(".Where(GeomType.Plane).GroupBy(ShapeKey.Area).Last().GroupBy(Axis.Z).Last()")));
            if (before is { } was)
            {
                Assert.InRange(Between(was.XDirection, now.XDirection), 0, 2.6);
                Assert.InRange(Between(was.ZDirection, now.ZDirection), 0, 2.6);
            }

            before = now;
        }
    }

    [Fact]
    public async Task A_countersunk_holes_inner_circle_has_no_way_out_and_says_which_to_choose()
    {
        const string inner = ".Where(GeomType.Circle).GroupBy(Axis.Z)[1]";
        var error = await Failed(new Plate(Sink: 2), Frame(Of(inner, true)));
        Assert.Equal((JointFrames.BadWay, "points"), (error.Code, error.Input));
        Assert.Contains("borders no flat face", error.Message);
        Assert.Equal("Point it towards +Z, or towards −Z for the other way.", error.Try);
        Is(await Made(new Plate(Sink: 2), Frame(Of(inner, true), "plus-z")), (-10, 0, 3), (0, 0, 1), (1, 0, 0));
    }

    [Fact]
    public async Task A_hole_in_a_face_moves_nothing_of_it()
    {
        Is(await Made(new Plate(Radius: 12, HoleX: 16), Frame(Of(Top))), (0, 0, 5), (0, 0, 1), (1, 0, 0));
        Quiet(await Said(new Plate(), new Plate(HoleX: -14, Radius: 6), Frame(Of(Top))));
    }

    [Fact]
    public async Task A_slanted_faces_middle_is_on_it()
    {
        // The box of a face that slants, along the model's X, Y and Z, has its middle off the face where the outline is lopsided.
        var wedge = Node("op.rotate", ("shape", Ref(Node("op.move").WithId("lid-shape"))), ("axis", AxisOf("Y")), ("angle", Deg(33)));
        var nodes = new Plate(Notch: 9).Nodes();
        var graph = Linked([.. nodes, wedge, Assembly("box", Part("lid", Ref(wedge)).WithId("lid"), Frame(Of(".Where(GeomType.Plane).GroupBy(ShapeKey.Area)[^2]")))]);
        var made = Assert.IsType<JointFrameValue>(await Run(graph));
        var (n, o) = (made.Frame.ZDirection, made.Frame.Origin);
        Assert.Equal(5, Math.Abs(n.X * o.X + n.Y * o.Y + n.Z * o.Z), 6);
    }

    // ----- Refused, saying what to do in one step

    [Fact]
    public async Task What_it_cant_tell_it_refuses_saying_what_to_choose()
    {
        var plate = new Plate();
        async Task Refuses(Node frame, string code, string input, string says, string tries, Plate? of = null)
        {
            var error = await Failed(of ?? plate, frame);
            Assert.Equal((code, input), (error.Code, error.Input));
            Assert.Contains(says, error.Message);
            Assert.Contains("lid", error.Message);
            Assert.DoesNotContain("\u0002", error.Message + error.Try, StringComparison.Ordinal);
            Assert.Equal(tries, error.Try);
        }

        await Refuses(Frame(Of(Hole)), JointFrames.BadWay, "points", "no way out of lid", "Point it towards +Z, or towards −Z for the other way.");
        await Refuses(Frame(Of(Hole), "plus-x", zero: "y"), JointFrames.BadWay, "points", "within 5° of square to +X", "Point it towards +Z, or towards −Z for the other way.");
        await Refuses(Frame(Of(".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()", true)), JointFrames.BadWay, "points", "no way out of lid", "Point it towards +Z, or towards −Z for the other way.");
        await Refuses(Frame(Of(Top), "plus-y"), JointFrames.BadWay, "points", "within 5° of square to +Y", "Point it towards +Z, or towards −Z for the other way.");
        await Refuses(Frame(Of(Top), zero: "z"), JointFrames.BadZero, "zero", "within 5° of lid's own Z", "Set Zero from to X.");
        await Refuses(Frame(Of(End)), JointFrames.BadZero, "zero", "within 5° of lid's own X", "Set Zero from to Y.");
        await Refuses(Frame(Of(Top), at: "end"), JointFrames.BadPlace, "at", "a flat face", "Set Where to Its middle, or pick a straight edge.");
        await Refuses(Frame(Of("")), JointFrames.BadPick, "pick", "finds 7 faces", "Pick the one you mean on lid.");
        await Refuses(Frame(Of(Top), zero: "pick", more: [("zero-pick", Of(".GroupBy(ShapeKey.Length).Last().GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()", true))]), JointFrames.BadZeroWay, "zero-points", "runs two ways", "Point its zero towards +X, or towards −X for the other way.");
        await Refuses(Frame(Of(Top), zero: "pick", more: [("zero-pick", Of(Hole))]), JointFrames.BadZeroPick, "zero-pick", "a round face", "Pick a straight edge or a flat face, or set Zero from to X, Y or Z.");
        // What each of them says to do works.
        Assert.NotEqual(default, await Made(plate, Frame(Of(End), zero: "y")));
        // Either side of the 5° it is allowed: told, or refused, never turned round.
        Assert.True((await Made(new Plate(Turn: 84, Axis: "Y"), Frame(Of(Hole), "plus-z", zero: "y"))).ZDirection.Z > 0.1);
        await Refuses(Frame(Of(Hole), "plus-z", zero: "y"), JointFrames.BadWay, "points", "within 5° of square to +Z", "Point it towards +X, or towards −X for the other way.", new Plate(Turn: 86, Axis: "Y"));
    }

    [Fact]
    public async Task None_found_names_the_part()
    {
        var error = await Failed(new Plate(), Frame(Of(".Where(GeomType.Cone)")));
        Assert.Equal("swarf.selects-nothing", error.Code);
        Assert.Contains("lid", error.Message);
    }

    [Fact]
    public async Task What_is_picked_must_be_of_a_part_beside_it()
    {
        var other = Part("other", Ref(Node("op.move").WithId("lid-shape"))).WithId("other");
        async Task Fails(Selector pick, string code, params (string, Argument)[] more)
        {
            var error = Assert.IsType<ErrorValue>(await Run(Model(new Plate(), Frame(pick, zero: more.Length > 0 ? "pick" : "x", more: more), other)));
            Assert.Equal(code, error.Code);
            Assert.False(string.IsNullOrEmpty(error.Try));
        }

        await Fails(Of(Top, part: "lid-shape"), BuiltIn.FrameOfNoPart);
        await Fails(Of(Top), BuiltIn.FrameOfNoPart, ("zero-pick", Of(End, part: "lid-shape")));
        await Fails(Of(Top), BuiltIn.FrameOfTwoParts, ("zero-pick", Of(End, part: "other")));
        // A part of an assembly before this one.
        var before = Assembly("before", Part("first", Ref(Node("op.move").WithId("lid-shape")))).WithId("before");
        var graph = Linked([.. new Plate().Nodes(), before, Assembly("box", Lid, Frame(Select("select.faces", Path(before, "first"), Top)))]);
        Assert.Equal(BuiltIn.FrameOfNoPart, Assert.IsType<ErrorValue>(await Run(graph)).Code);
    }

    [Fact]
    public async Task A_part_or_its_shape_switched_off_takes_it_with_it()
    {
        var graph = Model(new Plate(), Frame(Of(Top)), Part("other", Ref(Node("op.move").WithId("lid-shape"))));
        var off = await Asm.Run(graph.Replace(graph[new NodeId("lid")] with { Suppressed = true }));
        Assert.IsType<OffValue>(off[new NodeId("hinge")]);
        Assert.IsType<AssemblyValue>(off[new NodeId("box")]);
    }

    [Fact]
    public async Task It_goes_nowhere_but_its_assembly()
    {
        var box = Assembly("box", Lid, Frame(Of(Top))).WithId("box");
        var move = Node("op.move", ("shape", Path(box, "hinge")), ("by", Vector(1, 0, 0)));
        var sketch = Node("plane.offset", ("plane", Path(box, "hinge")), ("distance", Mm(1)));
        var results = await Asm.Run(Linked([.. new Plate().Nodes(), box, move, sketch]));
        Assert.Equal(Parameter.FrameNotTaken, ((ErrorValue)results[move.Id]).Code);
        Assert.Equal(Parameter.FrameNotTaken, ((ErrorValue)results[sketch.Id]).Code);
        Assert.IsType<AssemblyValue>(results[box.Id]);
        Assert.Contains("goes only in an assembly", GraphFile.Fault(Linked([.. new Plate().Nodes(), Frame(Of(Top, part: "lid-shape"))])));
    }

    [Fact]
    public async Task A_mesh_has_no_faces_to_take_one_from()
    {
        var mesh = Node(BuiltIn.ImportMeshId, ("file", new Literal(ImportFiles.Embedded("box.stl", ImportTests.BoxStl())))).WithId("mesh");
        var error = Assert.IsType<ErrorValue>(await Run(Linked([.. new Plate().Nodes(), mesh, Assembly("box", Part("lid", Ref(mesh)).WithId("lid"), Frame(Of(Top)))])));
        Assert.Contains("mesh", error.Message);
        Assert.NotNull(error.Try);
    }

    [Fact]
    public async Task One_that_fails_fails_its_assembly_saying_so()
    {
        var results = await Asm.Run(Model(new Plate(), Frame(Of(Hole))));
        Assert.IsType<PlacedValue>(results[new NodeId("lid")]);
        Assert.Contains("hinge", Assert.IsType<ErrorValue>(results[new NodeId("box")]).Message);
    }

    [Fact]
    public async Task Inside_a_function_and_a_loop_each_has_its_own()
    {
        var frame = Frame(Of(Hole), "plus-z");
        var function = new Function("fn.f", "F", [], [.. ((Graph)Linked([.. new Plate().Nodes(), Assembly("box", Lid, frame)])).Nodes]);
        var called = Graph.Of(Node("fn.f").WithId("call")) with { Functions = [function] };
        Assert.IsType<AssemblyValue>((await Asm.Run(called))[new NodeId("call")]);
        // A loop whose passes each make the lid longer: each pass's frame is remembered for itself, and nothing is said of any.
        var loop = Node(Flow.Repeat, ("count", Plain(3))).Named("again");
        var body = Node("part.box", ("length", new Call("math.add", 1, Graphs.Node.Args(("a", Mm(20)), ("b", new Call("math.multiply", 1, Graphs.Node.Args(("a", new LoopVariable(loop.Id)), ("b", Mm(5)))))))), ("width", Mm(10)), ("height", Mm(5))).WithId("lid-shape");
        var graph = await Filled(Linked(loop.WithBlocks(Block.Of("body", body, Assembly("box", Lid, Frame(Of(End), zero: "y"))))));
        Assert.Equal(3, graph.Find(new NodeId("hinge"))!.Node.Taken!.Cases.Count);
        Assert.Equal(GraphFile.Write(graph), GraphFile.Write(GraphFile.Read(GraphFile.Write(graph))));
        Assert.DoesNotContain(Assert.IsType<AssemblyValue>((await Asm.Run(graph))[loop.Id]).Warnings, w => w.Code is BuiltIn.SelectionChanged or BuiltIn.NotRemembered);
    }

    // ----- As C#

    // The program, its frame returned in place of the model.
    private static async Task Written(Graph graph, string? contains = null)
    {
        var results = await Asm.Run(graph);
        var code = CSharpExport.Export(graph, results: results);
        if (contains is not null)
        {
            Assert.Contains(contains, code);
        }

        Assert.Contains("return box;", code);
        var warned = new List<IReadOnlyList<string>>();
        var built = ExportSweep.Build([code, code.Replace("return box;", "return hinge;", StringComparison.Ordinal).Replace("public static Assembly Build(", "public static Frame3D Build(", StringComparison.Ordinal)], warned);
        Assert.True(ExportSweep.Same(ExportSweep.Expected(graph, results), built[0], out var why, ExportSweep.Warned(results)), why + "\n" + code);
        if (results[new NodeId("hinge")] is JointFrameValue { Frame: var f })
        {
            var made = Assert.IsType<Frame3D>(built[1]);
            Is(made, (f.Origin.X, f.Origin.Y, f.Origin.Z), (f.ZDirection.X, f.ZDirection.Y, f.ZDirection.Z), (f.XDirection.X, f.XDirection.Y, f.XDirection.Z));
        }
    }

    [Fact]
    public async Task The_code_takes_the_same_frame()
    {
        await Written(await Filled(Model(new Plate(Turn: 25), Frame(Of(Top), more: [("offset", Vector(1, 2, 3)), ("turn", Deg(30))]))), "Frame3D hinge = JointFrames.Of(");
        await Written(await Filled(Model(new Plate(), Frame(Of(Rim, true), "minus-z", zero: "y"))));
        await Written(await Filled(Model(new Plate(), Frame(Of(Hole), "plus-z", zero: "pick", more: [("zero-pick", Of(End))]))));
        await Written(await Filled(Model(new Plate(), Frame(Of(".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()", true), "plus-z", "end"))));
        await Written(Model(new Plate(), Frame(Of(Top)))); // which remembers nothing, and says so
    }

    [Fact]
    public async Task The_code_refuses_and_warns_as_the_graph_does()
    {
        foreach (var frame in new[] { Frame(Of(Hole)), Frame(Of(Top), "plus-y"), Frame(Of(Top), zero: "z"), Frame(Of(Top), at: "end"), Frame(Of("")), Frame(Of(".Where(GeomType.Cone)")) })
        {
            await Written(Model(new Plate(), frame));
        }

        // Turned over, tilted, and cut short, since it was remembered.
        async Task Changed(Plate now, Node frame)
        {
            var filled = await Filled(Model(new Plate(), frame));
            var graph = Linked([.. now.Nodes(), filled[new NodeId("box")]]);
            Assert.Contains((await Run(graph)).Warnings, w => w.Code == BuiltIn.SelectionChanged);
            await Written(graph);
        }

        await Changed(new Plate(Turn: 180, Axis: "Y"), Frame(Of(Top)));
        await Changed(new Plate(Turn: 12, Axis: "Y"), Frame(Of(Hole), "plus-z"));
        await Changed(new Plate(Notch: 6), Frame(Of(Top)));

        // One whose doubt was written down at a later edit, which the code has as the file does, and gives; and one that followed its part.
        var kept = await Filled(Model(new Plate(), Frame(Of(Top))));
        var hinge = kept[new NodeId("hinge")];
        Graph With(FrameMemory.Held held) => kept.Replace(hinge with { Taken = hinge.Taken!.Paid(hinge.Taken.Expect! with { Framed = held }) });
        var first = hinge.Taken!.Expect!.Framed!;
        var turned = FrameMemory.Followed(first, (await Filled(Model(new Plate(Turn: 180, Axis: "Y"), Frame(Of(Top)))))[new NodeId("hinge")].Taken!.Expect!.Framed!);
        Assert.Contains("turned over, about Y", turned.Doubt);
        await Written(Linked([.. new Plate(Length: 70).Nodes(), With(turned)[new NodeId("box")]]), "Doubt = \"Said after an earlier change");
        await Written(With(turned)); // the part as it was answers it
        await Written(With(FrameMemory.Followed(first with { FirstX = [Math.Cos(0.05), Math.Sin(0.05), 0] }, first)), "FirstX = ");
        var no = Assert.Throws<ExportException>(() => CSharpExport.Export(Model(new Plate(), Frame(Of(Top, part: "lid-shape")))));
        Assert.Equal(BuiltIn.FrameOfNoPart, no.Code);
    }

    // ----- What it remembers

    // What it says once the plate is another, having remembered it as it was, saved and opened between.
    private static async Task<string?> Said(Plate was, Plate now, Node frame)
    {
        var filled = await Filled(Model(was, frame));
        Assert.Empty(((JointFrameValue)await Run(filled)).Warnings);
        filled = GraphFile.Read(GraphFile.Write(filled));
        // The same assembly over the plate as it is now.
        var graph = Linked([.. now.Nodes(), filled[new NodeId("box")]]);
        var value = await Run(graph);
        return value is ErrorValue error ? $"ERROR {error.Code}: {error.Message}"
            : value.Warnings.Where(w => w.Code == BuiltIn.SelectionChanged).Select(w => w.Message).ToList() is { Count: > 0 } said ? string.Join(" | ", said) : null;
    }

    [Fact]
    public async Task What_a_maker_changes_on_purpose_is_followed_and_nothing_is_said()
    {
        foreach (var frame in new[] { Frame(Of(Top)), Frame(Of(Rim, true)), Frame(Of(Hole), "plus-z"), Frame(Of(".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()", true), "plus-z", "end") })
        {
            foreach (var plate in new[] { new Plate(Length: 90), new Plate(Width: 45), new Plate(Height: 16), new Plate(HoleX: -14), new Plate(Radius: 6), new Plate(Length: 70, Height: 8, HoleX: -6) })
            {
                Assert.True(await Said(new Plate(), plate, frame) is null, $"{plate}: {await Said(new Plate(), plate, frame)}");
            }
        }
    }

    [Fact]
    public async Task A_part_turned_over_where_it_is_drawn_is_said()
    {
        // "The top" is now the face that was the bottom, at the same place and facing the same way: nothing of the face itself says so.
        var top = Frame(Of(Top));
        Assert.Contains("as if it had been turned over, about Y, where it is drawn", await Said(new Plate(), new Plate(Turn: 180, Axis: "Y"), top));
        Assert.Contains("turned by 180° about Z", await Said(new Plate(), new Plate(Turn: 180), top));
        Assert.Contains("lies as if it had been", await Said(new Plate(), new Plate(Mirrored: true), top));
        Assert.NotNull(await Said(new Plate(), new Plate(Turn: 90), top));
        // A countersink on the side that was up: all that changes sides is that.
        var sunk = new Plate(HoleX: 0, Sink: 1);
        Assert.Contains("turned over", await Said(sunk, sunk with { Turn = 180, Axis = "X" }, Frame(Of(".Where(GeomType.Plane).GroupBy(Axis.Z).Last()"))));
        // It is still said once the part has been resized as well.
        Assert.Contains("turned over", await Said(new Plate(), new Plate(Turn: 180, Axis: "Y", Length: 75), top));
        // The same all ways round, no shape can say, and nothing is: the frame is where it was on a part that looks as it did.
        Quiet(await Said(new Plate(HoleX: 0), new Plate(HoleX: 0, Turn: 180, Axis: "Y"), top));
    }

    // Every way a part may be turned or mirrored where it is drawn, for every kind of pick: the frame goes with it as a thing fixed to the
    // part would, or it is said.
    [Theory]
    [InlineData("top")]
    [InlineData("end")]
    [InlineData("rim")]
    [InlineData("hole")]
    [InlineData("corner")]
    [InlineData("zero")]
    public async Task However_the_part_is_turned_it_goes_with_it_or_is_said(string picked)
    {
        var frame = picked switch
        {
            "top" => Frame(Of(Top)),
            "end" => Frame(Of(End), zero: "y"),
            "rim" => Frame(Of(Rim, true)),
            "hole" => Frame(Of(Hole), "plus-z"),
            "corner" => Frame(Of(".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()", true), "plus-z", "end"),
            _ => Frame(Of(Top), zero: "pick", more: [("zero-pick", Of(".GroupBy(ShapeKey.Length).Last().GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()", true)), ("zero-points", Choice("plus-x"))]),
        };
        var (quiet, followed, said, refused) = (new List<string>(), 0, 0, 0);
        var was = await Made(new Plate(), frame);
        foreach (var plate in (Plate[])[.. (from axis in new[] { "X", "Y", "Z" } from turn in new[] { 3.0, 12, 45, 88, 90, 92, 135, 180, 270 } select new Plate(Turn: turn, Axis: axis)), new Plate(Mirrored: true)])
        {
            var words = await Said(new Plate(), plate, frame);
            if (words is not null)
            {
                _ = words.StartsWith("ERROR", StringComparison.Ordinal) ? refused++ : said++;
                continue;
            }

            // Where a thing fixed to the part would be.
            var now = await Made(plate, frame);
            var there = new JointFrameValue(was) { Place = Kerf.Topology.Placement.Rotation(AxisValue.Named(plate.Axis)!.Axis, Angle.FromDegrees(plate.Turn)) }.Shown;
            // Half a turn about the line its hole is on gives the plate back: there is nothing to tell, nor anything out of place to see.
            if (plate is { Axis: "X", Turn: 180, Mirrored: false })
            {
                continue;
            }

            if (plate.Mirrored || Between(there.ZDirection, now.ZDirection) > 5 || Between(there.XDirection, now.XDirection) > 5 || there.Origin.DistanceTo(now.Origin) > 0.01)
            {
                quiet.Add($"{plate.Axis} {plate.Turn}{(plate.Mirrored ? " mirrored" : "")}: {now}, where it would be {there}");
                continue;
            }

            followed++;
        }

        Assert.True(quiet.Count == 0, $"{followed} followed, {said} said, {refused} refused, and quiet:\n" + string.Join("\n", quiet));
        // An upright edge tilted at all is upright no longer, so there it is refused.
        Assert.True((followed > 0 || picked == "corner") && said > 10, $"{followed} followed, {said} said, {refused} refused");
    }

    [Fact]
    public async Task What_it_is_the_middle_of_cut_short_is_said()
    {
        // A step across the end of the plate: the top is 6 mm shorter, and its middle 3 mm along; the plate is as long as it was.
        Assert.Contains("Its origin has moved 3 mm on its part", await Said(new Plate(), new Plate(Notch: 6), Frame(Of(Top))));
        // A countersink takes the hole's own length, so half way along it is lower; its rim is no longer the edge of the flat top's round hole.
        Assert.Contains("Its origin has moved 1 mm on its part", await Said(new Plate(), new Plate(Sink: 2), Frame(Of(Hole), "plus-z")));
        // The end of an edge cut off takes the corner with it.
        Assert.Contains("has moved 6 mm", await Said(new Plate(), new Plate(Notch: 6), Frame(Of(".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()", true), "plus-x", "end", "y")));
        // The hole's centre is where it was.
        Quiet(await Said(new Plate(), new Plate(Notch: 6), Frame(Of(Hole), "plus-z")));
    }

    [Fact]
    public async Task One_that_turns_on_its_part_is_said()
    {
        var tipped = await Said(new Plate(Turn: 40, Axis: "Y"), new Plate(Turn: 50, Axis: "Y"), Frame(Of(Hole), "plus-z", zero: "y"));
        Assert.Contains("The way it points has turned by 10°", tipped);
        Quiet(await Said(new Plate(Turn: 40, Axis: "Y"), new Plate(Turn: 43, Axis: "Y"), Frame(Of(Hole), "plus-z", zero: "y")));
        // Its zero from an edge of a plate turned about the way it points.
        var zero = Frame(Of(Top), zero: "pick", more: [("zero-pick", Of(".GroupBy(ShapeKey.Length).Last().GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()", true)), ("zero-points", Choice("plus-x"))]);
        Assert.Contains("Its X, where a turn is counted from, has turned by 12°", await Said(new Plate(), new Plate(Turn: 12), zero));
    }

    [Fact]
    public async Task Another_hole_picked_by_its_rule_is_said()
    {
        const string last = ".Where(GeomType.Cylinder).GroupBy(Axis.X).Last()";
        var filled = await Filled(Model(new Plate(), Frame(Of(last), "plus-z")));
        var drill = Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(50)), ("align", Choice("centre")));
        var there = Node("op.move", ("shape", Ref(drill)), ("by", Vector(20, 0, 0)));
        var again = Node("op.cut", ("target", new NodeReference(new NodeId("lid-shape"))), ("tool", Ref(there)));
        var graph = Linked([.. new Plate().Nodes(), drill, there, again, filled[new NodeId("box")]]);
        graph = graph.Replace(graph[new NodeId("lid")].WithArgument("shape", Ref(again)));
        var value = await Run(graph);
        Is(((JointFrameValue)value).Frame, (20, 0, 0), (0, 0, 1));
        Assert.Contains(value.Warnings, w => w.Code == BuiltIn.SelectionChanged && w.Message.StartsWith("Face or edge: ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task One_that_remembers_nothing_says_so_and_a_file_says_only_what_a_frame_is()
    {
        var graph = Model(new Plate(), Frame(Of(Top)) with { Taken = Selector.OfPlaces() });
        Assert.Contains((await Run(graph)).Warnings, w => w.Code == BuiltIn.NotRemembered && w.Message.StartsWith("Where this was taken", StringComparison.Ordinal));
        var text = GraphFile.Write(await Filled(graph));
        Assert.DoesNotContain("\"corners\"", text);
        Assert.Equal(text, GraphFile.Write(GraphFile.Read(text)));
        var at = text.IndexOf("\"part-frame\"", text.IndexOf("\"taken\"", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.True(at > 0, text);
        Assert.ThrowsAny<GraphFileException>(() => GraphFile.Read(text[..at] + text[at..].Replace("\"marks\"", "\"places\"", StringComparison.Ordinal)));
        // What it has followed from and what is doubted are there only where there is any, and are read as strictly.
        Assert.DoesNotContain("\"first-x\"", text);
        Assert.DoesNotContain("\"doubt\"", text);
        var hinge = (await Filled(graph))[new NodeId("hinge")];
        string Doubting(string doubt, double[] first) => GraphFile.Write(graph.Replace(hinge with
        {
            Taken = hinge.Taken!.Paid(hinge.Taken.Expect! with { Framed = hinge.Taken.Expect!.Framed! with { Doubt = doubt, FirstX = first, FirstZ = [0, 0, 1] } }),
        }));
        var doubting = Doubting("turned over", [1, 0, 0]);
        Assert.Contains("\"doubt\": \"turned over\"", doubting);
        Assert.Equal(doubting, GraphFile.Write(GraphFile.Read(doubting)));
        Assert.Contains("isn't answered yet", Assert.ThrowsAny<GraphFileException>(() => GraphFile.Read(doubting.Replace("\"doubt\": \"turned over\"", "\"doubt\": \" \"", StringComparison.Ordinal))).Message);
        Assert.ThrowsAny<GraphFileException>(() => GraphFile.Read(doubting.Replace("\"doubt\": \"turned over\"", "\"doubt\": 3", StringComparison.Ordinal)));
        // With a length in it, its words and its lengths in turn: read back whole, however each was rounded or marked.
        var figures = $"It was {InWords.Figure(1 / 3.0, "0.33", 2)} mm × {InWords.CutDown(InWords.Figure(25.4, "25.4"))} mm, at {InWords.Alone($"({InWords.Figure(-5, "-5")}, 0)")}, \"by\" {InWords.RoundedUp(InWords.Figure(2.5, "2.5"))} mm.";
        doubting = Doubting(figures, [1, 0, 0]);
        Assert.Contains("\"doubt\": [\"It was \", {\"figure\": \"0.33\", \"mm\": 0.3333333333333333, \"places\": 2}, \" mm × \", ", doubting);
        Assert.DoesNotContain(doubting, c => c is >= '\uFDD0' and <= '\uFDEF');
        Assert.Equal(figures, GraphFile.Read(doubting)[new NodeId("hinge")].Taken!.Expect!.Framed!.Doubt);
        Assert.Equal(doubting, GraphFile.Write(GraphFile.Read(doubting)));
        Assert.Contains("Doubt = \"It was 0.33 mm × 25.4 mm, at (-5, 0)", CSharpExport.Export(GraphFile.Read(doubting)), StringComparison.Ordinal);
        foreach (var (was, wrong) in new[] { ("\"places\": 2", "\"places\": -1"), ("\"places\": 2", "\"digits\": 2"), ("\"round\": \"up\"", "\"round\": \"off\""), ("\"as\": 1", "\"as\": 9"), ("\"mm\": 25.4", "\"mm\": 1e999"), ("\"mm\": 25.4", "\"mm\": 500"), ("\"figure\": \"0.33\"", "\"figure\": \"0.34\""), ("\"figure\": \"0.33\"", "\"figure\": \"a third\""), ("\"It was \"", "4"), ("\"It was \"", "\"It was \uFDD0\"") })
        {
            Assert.Contains(was, doubting);
            Assert.ThrowsAny<GraphFileException>(() => GraphFile.Read(doubting.Replace(was, wrong, StringComparison.Ordinal)));
        }

        doubting = Doubting("turned over", [1, 0, 0]);
        Assert.Contains("a direction of length 1", Assert.ThrowsAny<GraphFileException>(() => GraphFile.Read(System.Text.RegularExpressions.Regex.Replace(doubting, "\"first-x\": *\\[[^\\]]*\\]", "\"first-x\": [2, 0, 0]"))).Message);
    }
}

file static class Ids
{
    public static Node WithId(this Node node, string id) => node with { Id = new NodeId(id) };
}
