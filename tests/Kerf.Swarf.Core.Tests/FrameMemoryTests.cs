using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.Asm;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What a Joint frame says once its part has changed (C34, <see cref="FrameMemory"/>): that the part was turned under it, or that it has
/// gone to another hole; and nothing where a thing was only moved, resized or added. Each case is a part as it was and as it is.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(20, "hundreds of small parts, each built as it was and as it is: 21 s alone, 63 s in all on a loaded machine (23 December 2026).")]
public sealed class FrameMemoryTests
{
    // A part built up step by step, each thing about the middle unless it is put elsewhere.
    private sealed class Built
    {
        private readonly List<Node> _nodes = [];
        private Node _at = null!;

        private Node Add(Node node)
        {
            node = node with { Id = new NodeId($"s{_nodes.Count}") };
            _nodes.Add(node);
            return node;
        }

        private Built Then(Node node)
        {
            _at = Add(node);
            return this;
        }

        private static Node Block(double l, double w, double h) => Node("part.box", ("length", Mm(l)), ("width", Mm(w)), ("height", Mm(h)), ("align", Choice("centre")));

        private static Node Pin(double d, double h) => Node("part.cylinder", ("diameter", Mm(d)), ("height", Mm(h)), ("align", Choice("centre")));

        public static Built Box(double l, double w, double h) => new Built().Then(Block(l, w, h));

        public static Built Disc(double d, double h) => new Built().Then(Pin(d, h));

        public static Built Cone(double d, double tip, double h) => new Built().Then(Node("part.cone", ("diameter", Mm(d)), ("tip", Mm(tip)), ("height", Mm(h)), ("align", Choice("centre"))));

        public static Built Oval(double l, double w, double h)
        {
            var made = new Built();
            var sketch = made.Add(Node("sketch.superellipse", ("width", Mm(l)), ("height", Mm(w)), ("order", Plain(3))));
            return made.Then(Node("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(h)), ("result", Choice("new"))));
        }

        private Built With(string operation, Node tool, double x, double y, double z, double turned = 0)
        {
            var made = Add(tool);
            var turn = turned == 0 ? made : Add(Node("op.rotate", ("shape", Ref(made)), ("axis", AxisOf("Z")), ("angle", Deg(turned))));
            var there = Add(Node("op.move", ("shape", Ref(turn)), ("by", Vector(x, y, z))));
            return Then(operation == "op.cut" ? Node("op.cut", ("target", Ref(_at)), ("tool", Ref(there))) : Node("op.join", ("target", Ref(_at)), ("tool", Ref(there))));
        }

        public Built Hole(double x, double y, double d, double cutterTurned = 0) => With("op.cut", Pin(d, 400), x, y, 0, cutterTurned);

        public Built Pocket(double x, double y, double z, double l, double w, double h) => With("op.cut", Block(l, w, h), x, y, z);

        public Built Boss(double x, double y, double z, double l, double w, double h) => With("op.join", Block(l, w, h), x, y, z);

        public Built Post(double x, double y, double z, double d, double h) => With("op.join", Pin(d, h), x, y, z);

        /// <summary>Holes round a circle, the first at an angle.</summary>
        public Built Ring(int n, double from, double d = 6, double radius = 20)
        {
            for (var i = 0; i < n; i++)
            {
                var a = (from + (360.0 * i / n)) * Math.PI / 180;
                Hole(radius * Math.Cos(a), radius * Math.Sin(a), d);
            }

            return this;
        }

        public Built Turn(string axis, double angle) => angle == 0 ? this : Then(Node("op.rotate", ("shape", Ref(_at)), ("axis", AxisOf(axis)), ("angle", Deg(angle))));

        public Built Move(double x, double y, double z) => Then(Node("op.move", ("shape", Ref(_at)), ("by", Vector(x, y, z))));

        public Built Mirror(string plane) => Then(Node("op.mirror", ("shape", Ref(_at)), ("plane", PlaneOf(plane)), ("result", Choice("new"))));

        public Built Fillet(string rule, double r) => Then(Node("op.fillet", ("edges", Select("select.edges", Ref(_at), rule)), ("radius", Mm(r))));

        public Built Chamfer(string rule, double r) => Then(Node("op.chamfer", ("edges", Select("select.edges", Ref(_at), rule)), ("length", Mm(r))));

        public Node[] Nodes() => [.. _nodes, Node("op.move", ("shape", Ref(_at)), ("by", Vector(0, 0, 0))) with { Id = new NodeId("lid-shape"), Name = "lid shape" }];
    }

    private const string Top = ".GroupBy(Axis.Z).Last()", Hole = ".Where(GeomType.Cylinder)", LastHole = ".Where(GeomType.Cylinder).GroupBy(Axis.X).Last()", LastRim = ".Where(GeomType.Circle).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()",
                         Upright = ".ParallelTo(Axis.Z)", End = ".GroupBy(Axis.X).Last()";

    private static readonly Node Lid = Part("lid", Ref(Node("op.move") with { Id = new NodeId("lid-shape") }), At(100, 0, 0)) with { Id = new NodeId("lid") };

    private static Node Frame(string rule, string points = "out", string zero = "x", bool edges = false, string at = "middle") =>
        Node("asm.frame", ("pick", Select(edges ? "select.edges" : "select.faces", new NodeReference(new NodeId("lid")), rule)), ("points", Choice(points)), ("at", Choice(at)), ("zero", Choice(zero)))
            with { Id = new NodeId("hinge"), Name = "hinge" };

    private static readonly Node OnTop = Frame(Top);

    // What the frame itself says, not its selector.
    private static async Task<string?> Said(Built was, Built now, Node frame)
    {
        var kept = await Filled(Linked([.. was.Nodes(), Assembly("box", Lid, frame) with { Id = new NodeId("box") }]));
        Assert.Empty((await Asm.Run(kept))[new NodeId("hinge")].Warnings);
        kept = GraphFile.Read(GraphFile.Write(kept));
        var value = (await Asm.Run(Linked([.. now.Nodes(), kept[new NodeId("box")]])))[new NodeId("hinge")];
        Assert.True(value is JointFrameValue, (value as ErrorValue)?.Message);
        var said = value.Warnings.Where(w => w.Code == BuiltIn.SelectionChanged && !w.Message.StartsWith("Face or edge: ", StringComparison.Ordinal)).Select(w => w.Message).ToList();
        return said.Count == 0 ? null : string.Join(" | ", said);
    }

    private sealed class Cases
    {
        private readonly List<string> _wrong = [];

        public async Task Says(string what, string part, Built was, Built now, Node? frame = null)
        {
            var said = await Said(was, now, frame ?? OnTop);
            if (said?.Contains(part, StringComparison.Ordinal) != true)
            {
                _wrong.Add($"{what}: wanted \"{part}\", and it said {said ?? "nothing"}");
            }
        }

        public async Task Quiet(string what, Built was, Built now, Node? frame = null)
        {
            if (await Said(was, now, frame ?? OnTop) is { } said)
            {
                _wrong.Add($"{what}: wanted nothing, and it said {said}");
            }
        }

        public void All() => Assert.True(_wrong.Count == 0, string.Join("\n", _wrong));
    }

    private static Built Plate(double l = 60, double w = 30, double h = 10, double x = -10, double y = 0, double d = 8) => Built.Box(l, w, h).Hole(x, y, d);

    private static Built Square() => Built.Box(40, 40, 8).Hole(12, 12, 4).Hole(-12, -12, 4).Hole(12, -12, 4).Hole(-12, 12, 4);

    private static Built Flange(int n, double from) => Built.Disc(60, 8).Hole(0, 0, 16).Ring(n, from);

    private const string Under = "lies as if it had been", Like = "still one like the one it was taken from", Anothers = "where another thing was";

    [Fact]
    public async Task A_part_turned_under_its_frame_is_said()
    {
        var c = new Cases();
        foreach (var a in new[] { 0.5, 1, 3, 30, 90, 120, 180 })
        {
            await c.Says($"plate turned {a}", a == 180 ? "turned by 180° about Z" : $"turned by {a.ToString(System.Globalization.CultureInfo.InvariantCulture)}° about Z", Plate(), Plate().Turn("Z", a));
        }

        await c.Says("over", "turned over, about Y", Plate(), Plate().Turn("Y", 180));
        await c.Says("over, and what it was on", "what it was taken from is at (0, 0, -5) mm", Plate(), Plate().Turn("Y", 180));
        foreach (var a in new[] { 30.0, 45 })
        {
            await c.Says($"plain square turned {a}", Under, Built.Box(40, 40, 8), Built.Box(40, 40, 8).Turn("Z", a));
            await c.Says($"square with holes turned {a}", Under, Square(), Square().Turn("Z", a));
        }

        foreach (var n in new[] { 1, 2, 3, 4, 6 })
        {
            await c.Says($"flange of {n} turned", "turned by 20° about Z", Flange(n, 0), Flange(n, 0).Turn("Z", 20));
        }

        await c.Says("block about its frame's way", "° about X", Built.Box(60, 40, 40), Built.Box(60, 40, 40).Turn("X", 45), Frame(End, zero: "y"));
        Built Handed() => Built.Box(40, 40, 10).Hole(10, 5, 4).Hole(-10, -5, 4).Hole(-5, 10, 4).Hole(5, -10, 4);
        await c.Says("handed, mirrored", "mirrored", Handed(), Handed().Mirror("YZ"));
        foreach (var plane in new[] { "XZ", "YZ" })
        {
            await c.Says($"one hole, mirrored {plane}", Under, Plate(y: 5), Plate(y: 5).Mirror(plane));
        }

        await c.Says("hole off both middles, turned over X", Under, Plate(y: 5), Plate(y: 5).Turn("X", 180));
        Built Sunk() => Plate(x: 0).Chamfer(".Where(GeomType.Circle).GroupBy(Axis.Z).Last()", 1);
        await c.Says("countersunk, over", "turned over", Sunk(), Sunk().Turn("X", 180), Frame(".Where(GeomType.Plane).GroupBy(Axis.Z).Last()"));
        await c.Says("slotted square, over", Under, Built.Box(40, 40, 8).Pocket(10, 0, 0, 6, 6, 50), Built.Box(40, 40, 8).Pocket(10, 0, 0, 6, 6, 50).Turn("Y", 180));
        await c.Says("a cone, over", "turned over", Built.Cone(16, 0, 20), Built.Cone(16, 0, 20).Turn("X", 180), Frame(".Where(GeomType.Cone)", "plus-z"));
        await c.Says("a taper, over", "turned over", Built.Cone(16, 8, 20), Built.Cone(16, 8, 20).Turn("X", 180), Frame(".Where(GeomType.Cone)", "plus-z"));
        await c.Says("an oval turned", Under, Built.Oval(40, 24, 8), Built.Oval(40, 24, 8).Turn("Z", 30));
        Built Stepped() => Built.Box(60, 30, 10).Pocket(30, 0, -5, 12, 100, 10).Hole(-10, 5, 4);
        await c.Says("stepped, turned round", "turned by 180° about Z", Stepped(), Stepped().Turn("Z", 180));
        await c.Says("stepped, turned 30", "turned by 30° about Z", Stepped(), Stepped().Turn("Z", 30));
        await c.Says("about the way the part is drawn, for a frame on its end", "turned by 180° about Z", Plate(), Plate().Turn("Z", 180), Frame(".Where(GeomType.Plane).GroupBy(Axis.X).Last()", zero: "y"));
        await c.Says("length and width swapped", "sizes along X and Y look swapped, 60 × 30 mm to 30 × 60 mm, or it was turned or mirrored", Plate(), Plate(30, 60));
        await c.Says("a plain one swapped", "sizes along X and Y look swapped", Built.Box(60, 30, 10), Built.Box(30, 60, 10));
        await c.Says("a plain one turned", "turned by 90° about Z", Built.Box(60, 30, 10), Built.Box(60, 30, 10).Turn("Z", 90));
        await c.Says("frame on the hole", Under, Plate(), Plate().Turn("Y", 180), Frame(Hole, "plus-z"));
        c.All();
    }

    [Fact]
    public async Task Turned_and_changed_together_is_said()
    {
        var c = new Cases();
        foreach (var a in new[] { 0.5, 3, 30, 60, 90, 120, 180 })
        {
            await c.Says($"{a} and a bigger hole", Under, Plate(), Plate(d: 9).Turn("Z", a));
            await c.Says($"{a} and longer", Under, Plate(), Plate(65).Turn("Z", a));
        }

        await c.Says("over and bigger hole", "turned over", Plate(), Plate(d: 10).Turn("Y", 180));
        await c.Says("over and hole moved", "turned over", Plate(), Plate(x: -5).Turn("Y", 180));
        await c.Says("over and filleted", "turned over", Plate(), Plate().Fillet(".ParallelTo(Axis.Z).Where(GeomType.Line)", 3).Turn("Y", 180));
        await c.Says("round, longer and wider", Under, Plate(), Plate(65, 34).Turn("Z", 30));
        c.All();
    }

    [Fact]
    public async Task Gone_to_another_hole_is_said()
    {
        var c = new Cases();
        Built Two(double a, double b, double d = 8) => Built.Box(100, 30, 10).Hole(a, 0, d).Hole(b, 0, 8);
        foreach (var frame in new[] { Frame(LastHole, "plus-z"), Frame(LastRim, edges: true) })
        {
            var on = frame.Arguments["points"] is Literal { Value: ChoiceValue { Choice: "out" } } ? "rim" : "wall";
            await c.Says($"last gone, {on}", Anothers, Two(-20, 10), Built.Box(100, 30, 10).Hole(-20, 0, 8), frame);
            await c.Says($"last gone, of two sizes, {on}", Anothers, Two(-20, 10, 5), Built.Box(100, 30, 10).Hole(-20, 0, 5), frame);
            await c.Says($"the last of three gone, {on}", Anothers, Two(-20, 10).Hole(30, 0, 8), Two(-20, 10), frame);
            await c.Says($"first moved past, {on}", Like, Two(-20, 10), Two(15, 10), frame);
            await c.Says($"first moved well past, {on}", Like, Two(-20, 10), Two(30, 10), frame);
            await c.Says($"one added past, {on}", Like, Built.Box(100, 30, 10).Hole(-20, 0, 8), Two(-20, 10), frame);
        }

        await c.Says("a boss added on the face", Like, Built.Box(60, 30, 10), Built.Box(60, 30, 10).Boss(20, 0, 7, 10, 10, 6));
        await c.Says("a taller boss elsewhere", Like, Built.Box(60, 30, 10).Boss(-20, 0, 7, 10, 10, 6), Built.Box(60, 30, 10).Boss(-20, 0, 7, 10, 10, 6).Boss(20, 0, 8, 10, 10, 8));
        await c.Says("the boss it was on gone", Anothers, Built.Box(60, 30, 10).Boss(20, 0, 7, 10, 10, 6), Built.Box(60, 30, 10));
        c.All();
    }

    [Fact]
    public async Task What_is_moved_resized_or_added_is_followed()
    {
        var c = new Cases();
        foreach (var frame in new[] { OnTop, Frame(Hole, "plus-z") })
        {
            foreach (var (x, y) in new[] { (10.0, 0.0), (0, 10), (-8, 6), (-6, 0), (-10.01, 0), (6, -8) })
            {
                await c.Quiet($"hole to {x}, {y}", Plate(), Plate(x: x, y: y), frame);
            }

            await c.Quiet("hole across", Plate(y: 3), Plate(y: -3), frame);
            await c.Quiet("hole bigger", Plate(), Plate(d: 11), frame);
            await c.Quiet("longer", Plate(), Plate(75), frame);
            await c.Quiet("another shape altogether", Plate(), Plate(40, 55), frame);
            await c.Quiet("another shape, and the hole elsewhere", Plate(), Plate(40, 55, x: 6, y: 9), frame);
        }

        await c.Quiet("square, hole round a quarter", Built.Box(40, 40, 8).Hole(10, 0, 4), Built.Box(40, 40, 8).Hole(0, 10, 4));
        await c.Quiet("square, hole across the diagonal", Built.Box(40, 40, 8).Hole(10, 5, 4), Built.Box(40, 40, 8).Hole(5, 10, 4));
        foreach (var n in new[] { 1, 2, 3, 4, 6 })
        {
            await c.Quiet($"{n} holes started 20 round", Flange(n, 0), Flange(n, 20));
        }

        await c.Quiet("a plain plate of another shape", Built.Box(60, 30, 10), Built.Box(40, 55, 10));
        await c.Quiet("a hole added opposite", Plate(), Plate().Hole(20, 0, 8));
        await c.Quiet("one added as its mirror", Plate(), Plate().Hole(10, 0, 8));
        await c.Quiet("a small one added", Plate(), Plate().Hole(20, 8, 3));
        await c.Quiet("a boss added beneath", Plate(), Plate().Boss(20, 0, -8, 8, 8, 8));
        await c.Quiet("a pocket beneath", Plate(), Plate().Pocket(12, 0, -5, 20, 20, 6));
        await c.Quiet("a square pocket moved to the other side", Built.Box(60, 30, 10).Pocket(-10, 0, 0, 6, 6, 50), Built.Box(60, 30, 10).Pocket(10, 0, 0, 6, 6, 50));
        await c.Quiet("corners rounded", Plate(), Plate().Fillet(".ParallelTo(Axis.Z).Where(GeomType.Line)", 3));
        await c.Quiet("bottom chamfered", Plate(), Plate().Chamfer(".GroupBy(Axis.Z).First().Where(GeomType.Line)", 1));
        await c.Quiet("the step moved to the other end", Built.Box(60, 30, 10).Pocket(30, 0, -5, 12, 100, 10), Built.Box(60, 30, 10).Pocket(-30, 0, -5, 12, 100, 10));
        var corner = Frame(".Where(GeomType.Line).ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()", "plus-z", edges: true, at: "end");
        Built Bracket(double thick) => Built.Box(80, 38, thick).Boss(-36, 0, 14, 8, 38, 40);
        await c.Quiet("a step made thicker", Bracket(8), Bracket(11), corner);
        // The line down a round face where it meets itself, which a rule for upright edges finds where a part has no other: it is of that round face.
        await c.Says("a hole drilled in a turned part, whose line the rule then finds", Like, Built.Disc(90, 9).Post(0, 0, 14, 24, 20).Turn("Z", 180), Built.Disc(90, 9).Post(0, 0, 14, 24, 20).Hole(-27, -29, 5).Turn("Z", 180), corner);
        // A shaft with a flange round it, the frame on a hole's rim in the flange, on the shaft's end and on the flange's face.
        Built Shaft(double thick, double across = 40) => Built.Disc(across, thick).Post(0, 0, 20, 12, 60).Hole(15, 0, 4);
        foreach (var (on, frame) in new[]
        {
            ("rim", Frame(".Where(GeomType.Circle).GroupBy(Axis.X).Last().GroupBy(Axis.Z).Last()", edges: true)), ("end", OnTop), ("face", Frame(".Where(GeomType.Plane).GroupBy(Axis.Z)[^2]")),
        })
        {
            await c.Quiet($"a flange made thicker, {on}", Shaft(18), Shaft(20), frame);
            await c.Quiet($"a flange made wider, {on}", Shaft(8), Shaft(8, 44), frame);
        }
        // Like things all moved at once, each still the one it was: put further apart or nearer, out from the middle, or a little round it.
        Built Row(int n, double apart, double from = 0) => Enumerable.Range(0, n).Aggregate(Built.Box(160, 30, 10).Pocket(0, 10, 5, 8, 6, 4), (b, i) => b.Hole((i - ((n - 1) / 2.0)) * apart + from, 0, 5));
        Built Round(int n, double from, double radius = 26) => Built.Disc(70, 8).Hole(0, 0, 16).Pocket(0, 13, 4, 8, 6, 4).Ring(n, from, 5, radius);
        var last = Frame(LastHole, "plus-z");
        await c.Quiet("a row put further apart", Row(6, 10), Row(6, 15), last);
        await c.Quiet("a row put nearer", Row(6, 20), Row(6, 9), last);
        await c.Quiet("a row moved along", Row(6, 10), Row(6, 10, 7), last);
        await c.Quiet("a row of one more", Row(4, 15), Row(5, 15), last);
        await c.Quiet("a row of one fewer", Row(5, 15), Row(4, 15), last);
        await c.Quiet("a ring made wider", Round(6, 10), Round(6, 10, 30), last);
        await c.Quiet("a ring of one more", Round(6, 0), Round(7, 0), last);
        await c.Quiet("a ring begun a little round", Round(6, 5), Round(6, 25), last);
        await c.Quiet("a ring turned past half way, which is the next one's turning back", Round(4, 10), Round(4, 70), last);
        await c.Says("a ring turned to where the rule finds the one before", "have moved, and this may now be on another of them", Round(6, 20), Round(6, 40), last);
        await c.Quiet("a raised pad moved", Built.Box(60, 30, 10).Boss(0, 0, 7, 20, 20, 6), Built.Box(60, 30, 10).Boss(10, 0, 7, 20, 20, 6));
        // Turned so that everything is where it was, there is nothing to tell.
        await c.Quiet("a square turned a quarter", Square(), Square().Turn("Z", 90));
        await c.Quiet("a pin turned about itself", Built.Disc(16, 20), Built.Disc(16, 20).Turn("Z", 33), Frame(Hole, "plus-z"));
        await c.Quiet("a hole whose cutter was turned", Plate(), Built.Box(60, 30, 10).Hole(-10, 0, 8, cutterTurned: 180));
        c.All();
    }

    // Only some of its places are remembered (FrameMemory.Most), and what matters to the frame is always among them.
    [Fact]
    public async Task A_part_with_more_places_than_are_remembered_says_the_same()
    {
        var c = new Cases();
        Built Holes(int but = -1, double moved = 0)
        {
            var part = Built.Box(200, 90, 10);
            for (var i = 0; i < 24; i++)
            {
                _ = i == but ? part : part.Hole(-85 + (15 * (i % 12)) + (i == 3 ? moved : 0), i < 12 ? 20 : -15, 6);
            }

            return part;
        }

        var last = Frame(LastHole + ".GroupBy(Axis.Y).Last()", "plus-z");
        foreach (var frame in new[] { OnTop, last })
        {
            await c.Quiet("the same", Holes(), Holes(), frame);
            await c.Quiet("a hole moved", Holes(), Holes(moved: 4), frame);
            await c.Quiet("another hole gone", Holes(), Holes(but: 15), frame);
            await c.Says("turned over", "turned over", Holes(), Holes().Turn("Y", 180), frame);
            await c.Says("full but for one, round", "turned by 180° about Z", Holes(but: 15), Holes(but: 15).Turn("Z", 180), OnTop);
            await c.Says("full but for one, over", "turned over", Holes(but: 15), Holes(but: 15).Turn("X", 180), OnTop);
            await c.Says("turned 7", "turned by 7° about Z", Holes(), Holes().Turn("Z", 7), OnTop);
        }

        await c.Says("its hole gone", Anothers, Holes(), Holes(but: 11), last);
        c.All();
    }

    [Fact]
    public async Task A_memory_of_another_kind_is_refused_in_a_file_by_what_it_is()
    {
        var plate = Plate().Nodes();
        var chamfer = Node("op.chamfer", ("edges", Select("select.edges", Ref(plate[0]), Top + ".Where(GeomType.Line)")), ("length", Mm(1))) with { Id = new NodeId("edged") };
        var graph = await Filled(Linked([.. plate, chamfer, Assembly("box", Lid, OnTop) with { Id = new NodeId("box") }]));
        var (hinge, edged) = (graph.Find(new NodeId("hinge"))!.Node, graph[new NodeId("edged")]);
        var edges = ((Selector)edged.Arguments["edges"]).Expect!;
        var ofFrame = Assert.ThrowsAny<GraphFileException>(() => GraphFile.Write(graph.Replace(hinge with { Taken = hinge.Taken! with { Expect = edges } })));
        Assert.Contains("what it remembers isn't of a frame", ofFrame.Message);
        var ofEdges = Assert.ThrowsAny<GraphFileException>(() => GraphFile.Write(graph.Replace(edged.WithArgument("edges", ((Selector)edged.Arguments["edges"]) with { Expect = hinge.Taken!.Expect }))));
        Assert.Contains("a joint's frame", ofEdges.Message);
        // Built in code and never written, it says so and compares nothing.
        var said = (await Asm.Run(graph.Replace(hinge with { Taken = hinge.Taken! with { Expect = edges } })))[hinge.Id];
        Assert.Contains(said.Warnings, w => w.Message.Contains("of another kind of thing", StringComparison.Ordinal));
    }

    // Drawn a long way from its shape's own middle, and turned about that, a part is as far from the frame as it is turned.
    [Fact]
    public async Task A_part_drawn_far_away_says_the_same_and_the_least_turn_is_said()
    {
        var c = new Cases();
        Built Away(double x = -10) => Plate(x: x).Boss(20, 0, 7, 6, 6, 8).Move(5000, -3000, 0);
        await c.Quiet("the same", Away(), Away());
        await c.Quiet("moved", Away(), Plate().Boss(20, 0, 7, 6, 6, 8).Move(-400, 20, 7));
        await c.Quiet("hole moved", Away(), Away(3), Frame(".Where(GeomType.Plane).GroupBy(Axis.Z).Last()"));
        await c.Says("turned about far away", Under, Away(), Away().Turn("Z", 10));
        await c.Says("turned over far away", Under, Plate().Move(5000, 0, 0), Plate().Turn("Y", 180).Move(5000, 0, 0));
        await c.Says("0.2 of a degree", "turned by 0.2° about Z", Plate(), Plate().Turn("Z", 0.2));
        foreach (var a in new[] { 0.01, 0.05, 0.09 })
        {
            await c.Quiet($"{a} of a degree", Plate(), Plate().Turn("Z", a));
            await c.Quiet($"{a} of a degree, square", Square(), Square().Turn("Z", a));
        }

        c.All();
    }

    [Fact]
    public async Task A_part_of_any_size_says_the_same()
    {
        var c = new Cases();
        foreach (var k in new[] { 0.001, 0.005, 0.05, 166, 1000 })
        {
            Built Of(double x = -10) => Built.Box(60 * k, 30 * k, 10 * k).Hole(x * k, 0, 8 * k);
            await c.Quiet($"× {k}, the same", Of(), Of());
            await c.Quiet($"× {k}, hole moved", Of(), Of(10));
            await c.Says($"× {k}, turned over", "turned over, about Y", Of(), Of().Turn("Y", 180));
            await c.Says($"× {k}, turned 10°", "turned by 10° about Z", Of(), Of().Turn("Z", 10));
            await c.Says($"× {k}, cut short", $"has moved {(3 * k).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)} mm", Of(), Of().Pocket(30 * k, 0, 5 * k, 12 * k, 100 * k, 10 * k));
        }

        c.All();
    }
}
