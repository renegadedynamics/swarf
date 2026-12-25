using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Shell (roadmap Later, owner's order, 16 November 2026): a solid hollowed to a wall, faces left open, checked
/// against volumes worked by hand, exported as the same Offset call.</summary>
public sealed class ShellTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    // A 40 × 30 × 20 box, shelled open at the top.
    private static Node[] Box(string side, double thickness = 2) =>
    [
        S.Box(40, 30, 20),
        Node("op.shell", ("openings", TopOf("select.faces", Up)), ("thickness", Mm(thickness)), ("side", Choice(side))),
    ];

    [Fact]
    public async Task Inside_keeps_the_outside_and_takes_the_walls_in()
    {
        var part = Assert.IsType<PartValue>(await Last(Box("inside"))).Part;
        // The box, less a 36 × 26 × 18 cavity open at the top.
        Assert.Equal(40 * 30 * 20 - 36 * 26 * 18, part.Volume, 6);
        Assert.Equal(40, part.Shape.Bounds().Value.Maximum.X - part.Shape.Bounds().Value.Minimum.X, 6);
    }

    [Fact]
    public async Task Outside_keeps_the_inside_and_puts_the_walls_round_it()
    {
        var part = Assert.IsType<PartValue>(await Last(Box("outside"))).Part;
        // Walls 2 mm round the box and under it, their outer edges rounded: wider than the box, the cavity the box itself.
        Assert.Equal(44, part.Shape.Bounds().Value.Maximum.X - part.Shape.Bounds().Value.Minimum.X, 6);
        Assert.InRange(part.Volume, 44 * 34 * 22 - 40 * 30 * 20 - 300, 44 * 34 * 22 - 40 * 30 * 20);
        Assert.True(part.IsValid);
    }

    // Kerf refuses to open a face whose edges were rounded first (its issue 179: until 0.13.1 it left the shell closed over, with nothing said). The node says what to do
    // about it, and the exported code fails alike; the same box rounded but for its top opens.
    [Theory]
    [InlineData("", "inside", true)] // every edge
    [InlineData(".GroupBy(Axis.Z).Last()", "inside", true)] // the top's alone
    [InlineData(".ParallelTo(Axis.Z)", "inside", false)] // the upright ones
    [InlineData(".GroupBy(Axis.Z).First()", "inside", false)] // the bottom's
    public async Task A_shell_whose_openings_edges_were_rounded_first_is_refused_saying_so(string edges, string side, bool closed)
    {
        var box = S.Box(40, 30, 20);
        var round = Node("op.fillet", ("edges", Select("select.edges", Ref(box), edges)), ("radius", Mm(3)));
        var shell = Node("op.shell", ("openings", Select("select.faces", Ref(round), ".GroupBy(Axis.Z).Last()")), ("thickness", Mm(2)), ("side", Choice(side)));
        var graph = Graph.Of(box, round, shell);
        var value = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[shell.Id];
        var code = CSharpExport.Export(graph);
        if (closed)
        {
            var refused = Assert.IsType<ErrorValue>(value);
            Assert.Equal(Shells.Rounded, refused.Code);
            Assert.StartsWith("The shell couldn't be made with walls 2 mm thick: the solid curves smoothly into an open face", refused.Message, StringComparison.Ordinal);
            Assert.StartsWith("Round those edges after the shell", refused.Try, StringComparison.Ordinal);
            var thrown = Assert.ThrowsAny<Exception>(() => ExportTests.Run(code));
            Assert.Contains(refused.Message, thrown.ToString(), StringComparison.Ordinal);
        }
        else
        {
            var part = Assert.IsType<PartValue>(value).Part;
            // Nothing lies across the middle of the opening, at the top of the box.
            Assert.DoesNotContain(part.Faces(), f => ((Kerf.Topology.Shape)f).DistanceTo(new Kerf.Geometry.Point3D(0, 0, part.Shape.Bounds().Value.Maximum.Z)) < 1e-6);
            Assert.Equal(part.Volume, ((Part)ExportTests.Run(code)!).Volume, 6);
        }
    }

    [Fact]
    public async Task Walls_too_thick_for_the_shape_are_Kerfs_error()
    {
        var value = await Last(Box("inside", thickness: 16));
        Assert.IsType<ErrorValue>(value);
    }

    // A tapered Extrude shelled inwards, open at the top. From Kerf 0.10.0-offline.9 (K3f, its decisions 3221 to 3223) a
    // taper's shell is exact: its inside walls are the taper's own sides moved in by the thickness, so the inside's section
    // at height z is the outline drawn in by z·tan θ and then by t / cos θ more (a side leaning θ, moved t square to itself,
    // is moved t / cos θ across), from the floor at z = t to the open top. The volumes in closed form: a square's section is
    // (w − 2(z·tan θ + c))², a disc's π(r − z·tan θ − c)².
    [Theory]
    [InlineData("square", 5.0)]
    [InlineData("square", 10.0)]
    [InlineData("disc", 5.0)]
    public async Task A_tapered_extrude_shells_to_the_exact_volume_of_its_walls(string outline, double taper)
    {
        const double size = 20, height = 10, t = 1;
        var tan = Math.Tan(taper * Math.PI / 180);
        var c = t / Math.Cos(taper * Math.PI / 180);
        // ∫ (a − b·z)² dz from z0 to z1, in closed form.
        static double Squared(double a, double b, double z0, double z1) =>
            (Math.Pow(a - b * z0, 3) - Math.Pow(a - b * z1, 3)) / (3 * b);
        var (outer, inner) = outline == "square"
            ? (Squared(size, 2 * tan, 0, height), Squared(size - 2 * c, 2 * tan, t, height))
            : (Math.PI * Squared(size / 2, tan, 0, height), Math.PI * Squared(size / 2 - c, tan, t, height));
        Node[] nodes =
        [
            outline == "square" ? Rect(size, size) : Disc(size / 2),
            Node("op.extrude", ("profile", Up), ("distance", Mm(height)), ("taper", Deg(taper)), ("result", Choice("new"))),
            Node("op.shell", ("openings", TopOf("select.faces", Up)), ("thickness", Mm(t)), ("side", Choice("inside"))),
        ];
        var tapered = Assert.IsType<PartValue>(await Last(nodes[..2])).Part;
        Assert.Equal(outer, tapered.Volume, 1e-6 * outer);
        var shelled = Assert.IsType<PartValue>(await Last(nodes)).Part;
        TestContext.Current.TestOutputHelper?.WriteLine($"{outline} {taper}°: {shelled.Volume:R} against {outer - inner:R}, " +
                                                        $"{shelled.Shape.Faces().Count()} faces, {shelled.Shape.Edges().Count()} edges");
        Assert.True(shelled.IsValid);
        Assert.Equal(outer - inner, shelled.Volume, 1e-6 * outer);
    }

    // From Kerf 0.10.0-offline.9 a taper's shell whose other side would cross itself is refused as a taper is
    // (modeling.taper-changes-shape), with the most thickness that keeps its shape as its limit. Kerf carries the inside
    // on past the narrow end, so a hole or a side meets sooner than at the top. A square plate 20 across with a Ø14 hole,
    // tapered 5° over 10: walls of 1 mm cross, and Kerf's limit is 0.6227 mm. A 20 mm square tapered 10° shelled 9 mm:
    // its inside loses its sides, Kerf's limit 8.1116 mm. Said in a shell's words with what to try, never Kerf's general
    // "couldn't build" (offline.9 said that until this rule).
    [Theory]
    [InlineData("ring", 5.0, 1.0, "0.6227 mm", "0.621 mm")]
    [InlineData("square", 10.0, 9.0, "8.111 mm", "8.11 mm")]
    public async Task A_tapered_extrude_too_thin_for_its_shell_is_an_error_in_a_shells_words(string outline, double taper, double t, string most, string fits)
    {
        Node[] nodes =
        [
            outline == "ring" ? Sketch(Sketching.Starters.Rectangle(20, 20) + "\ncircle hole (0, 0) 7\nfix hole") : Rect(20, 20),
            Node("op.extrude", ("profile", Up), ("distance", Mm(10)), ("taper", Deg(taper)), ("result", Choice("new"))),
            Node("op.shell", ("openings", TopOf("select.faces", Up)), ("thickness", Mm(t)), ("side", Choice("inside"))),
        ];
        Assert.IsType<PartValue>(await Last(nodes[..2]));
        var error = Assert.IsType<ErrorValue>(await Last(nodes));
        TestContext.Current.TestOutputHelper?.WriteLine($"{error.Code}: {error.Message} | {error.Try} | {error.Detail}");
        Assert.Equal("modeling.taper-changes-shape", error.Code);
        Assert.Equal($"The shell couldn't be made with walls {t:0} mm thick: the solid is a taper, and its inside, the taper's sides moved in by the walls, " +
                     $"would cross itself (a side shrinks away, or a hole meets the outline), so walls thinner than {most} keep its shape.", error.Message);
        Assert.Equal($"Make the walls {fits} thick or less.", error.Try);
        Assert.False(string.IsNullOrWhiteSpace(error.Detail));
    }

    [Fact]
    public async Task It_exports_as_Kerfs_Offset_and_gives_the_graphs_result()
    {
        foreach (var side in new[] { "inside", "outside" })
        {
            var graph = Linked(Box(side));
            var expected = (PartValue)(await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
            var code = CSharpExport.Export(graph);
            Assert.Contains("Offset(", code);
            var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
            Assert.Equal(expected.Part.Volume, part.Volume);
        }
    }

    // ----- Sharp corners inside (Kerf #180)

    // Solids of flat faces whose edges all stand out, each face by the way it faces and how far out it is; the first is the opening.
    private static readonly (Vector3D Way, double Out)[] Hopper =
        [(new(0, -3, 1), 10.5), (new(0, 0, 1), 16), (new(0, 0, -1), 0), (new(0, 1, 0), 10), (new(-2, -2, 1), 10.5), (new(2, -2, 1), 10.5)];

    private static readonly (Vector3D Way, double Out)[] Wedge = [(new(1, -2, 0), 12), (new(-2, 0, -1), 10), (new(1, 1, 1), 13), (new(2, -3, -3), 11), (new(-2, -2, 3), 13.7)];

    private static Part Within(IEnumerable<(Vector3D Way, double Out)> faces, double scale = 1)
    {
        Part part = new Kerf.Modeling.Box(200 * scale, 200 * scale, 200 * scale);
        foreach (var (way, @out) in faces)
        {
            part = (Part)(part - Towards(way, @out * scale) * new Kerf.Modeling.Box(600 * scale, 600 * scale, 600 * scale, align: new Alignment(Align.Center, Align.Center, Align.Minimum)));
        }

        return part;
    }

    // Where what stood on the origin stands so far out along a way, pointing along it.
    private static Placement Towards(Vector3D way, double @out)
    {
        var u = way * (1 / way.Magnitude);
        var side = Math.Abs(u.X) < 0.9 ? new Vector3D(1, 0, 0).Cross(u) : new Vector3D(0, 1, 0).Cross(u);
        return Placement.FromFrame(Frame3D.At(new Point3D(u.X * @out, u.Y * @out, u.Z * @out), new Direction3D(side.X, side.Y, side.Z), new Direction3D(u.X, u.Y, u.Z)));
    }

    private static Face Facing(Part part, Vector3D way) => part.Faces().Where(f => f.GeometryKind == GeometryKind.Plane).MaxBy(f => f.NormalAt().Dot(way * (1 / way.Magnitude)))!;

    private static Part Imported(Part part)
    {
        var file = Path.Combine(Path.GetTempPath(), $"swarf-shell-{Guid.NewGuid():N}.step");
        try
        {
            Exporters3D.ExportStep(part, file, cancellationToken: TestContext.Current.CancellationToken);
            return (Part)Importers.ImportStep(file, cancellationToken: TestContext.Current.CancellationToken).Value;
        }
        finally
        {
            File.Delete(file);
        }
    }

    // Kerf's own sharp shell of the hopper at 2.6 is 4921.484, a wall of 0.985 mm at one corner; and of the wedge at 3.3, 21652.590.
    [Theory]
    [InlineData("hopper", 2.6, "")]
    [InlineData("hopper", 2.6, "small")]
    [InlineData("hopper", 2.6, "far away")]
    [InlineData("hopper", 2.6, "imported")]
    [InlineData("hopper", 1, "")]
    [InlineData("wedge", 3.3, "")]
    public void Sharp_corners_inside_a_solid_whose_edges_all_stand_out_are_right(string name, double wall, string how)
    {
        var faces = name == "hopper" ? Hopper : Wedge;
        var scale = how == "small" ? 0.01 : 1;
        var solid = Within(faces, scale);
        var room = Within(faces.Select((f, i) => (f.Way, i == 0 ? f.Out : f.Out - wall)), scale);
        var expected = solid.Volume - room.Volume;
        solid = how switch
        {
            "far away" => Placement.Translation(1e4, -1e4, 1e4) * solid,
            "imported" => Imported(solid),
            _ => solid,
        };
        var made = Shells.Hollowed(solid, -wall * scale, new ModelOffsetOptions { Openings = [Facing(solid, faces[0].Way)], Join = JoinKind.Intersection });
        Assert.Equal(expected, made.Volume, 1e-6 * expected);
    }

    [Fact]
    public void A_shell_whose_walls_reach_a_flat_opening_isnt_refused_for_how_loosely_Kerf_holds_its_edges()
    {
        // Kerf's own such shells, cones cut slantwise, right to a part in a thousand million with an edge held to five times the wall, hang on the last
        // figures of their planes; so its warning is put on a box's shell here.
        Part box = new Kerf.Modeling.Box(40, 30, 20);
        var options = new ModelOffsetOptions { Openings = [Facing(box, new(0, 0, 1))] };
        using (KerfSeam.Questions(Kerf.Diagnostic.Warning(new Kerf.DiagnosticCode("offset.tolerance-grown"), "Kerf's words: grown.").WithValue("largest", 10).WithValue("asked", 1e-6)))
        {
            var shelled = KerfSeam.WithQuestion(Kerf.Modeling.Operations.Offset(box, -2, options));
            Assert.Contains(shelled.Diagnostics, d => d.Code.Value == "offset.tolerance-grown");
            Assert.Equal((null, null), Shells.Judged(shelled, box, options.Openings, -2, JoinKind.Arc));
        }
    }

    // The same hopper built of nodes: a block, and what lies past each slanted side and the back cut away.
    private static List<Node> HopperNodes()
    {
        List<Node> nodes = [Node("part.box", ("length", Mm(80)), ("width", Mm(60)), ("height", Mm(16)))];
        foreach (var (@out, lean, turn) in new[] { (10.5, Math.Atan2(3, 1), 0.0), (10.5, Math.Acos(1 / 3.0), 45), (10.5, Math.Acos(1 / 3.0), -45), (10, Math.PI / 2, 180) })
        {
            // A block as far up as the side is out, then leant over to face as it does, and turned.
            var block = Node("part.box", ("length", Mm(300)), ("width", Mm(300)), ("height", Mm(300)));
            var up = Node("op.move", ("shape", Ref(block)), ("by", Vector(0, 0, @out)));
            var leant = Node("op.rotate", ("shape", Ref(up)), ("axis", AxisOf("X")), ("angle", Deg(lean * 180 / Math.PI)));
            var tool = Node("op.rotate", ("shape", Ref(leant)), ("axis", AxisOf("Z")), ("angle", Deg(turn)));
            nodes.AddRange([block, up, leant, tool, Node("op.cut", ("target", Ref(nodes[^1])), ("tool", Ref(tool)))]);
        }

        return nodes;
    }

    private static Node Sharp(Selector openings, double wall) =>
        Node("op.shell", ("openings", openings), ("thickness", Mm(wall)), ("side", Choice("inside")), ("corners", Choice("sharp")));

    // The node's value, and the exported code's: one solid, or one refusal in the same words.
    private static async Task<Value> Alike(IEnumerable<Node> nodes)
    {
        var graph = await Filled(Linked([.. nodes]));
        var value = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
        var code = CSharpExport.Export(graph);
        if (value is ErrorValue error)
        {
            var thrown = Assert.ThrowsAny<Exception>(() => ExportTests.Run(code));
            Assert.Contains(error.Message, (thrown.InnerException ?? thrown).Message, StringComparison.Ordinal);
        }
        else
        {
            var made = Assert.IsType<PartValue>(value).Part.Volume;
            Assert.Equal(made, Assert.IsAssignableFrom<Part>(ExportTests.Run(code)).Volume, 1e-9 * made);
        }

        return value;
    }

    private static Selector Front(Node of) => Select("select.faces", Ref(of), ".GroupBy(Axis.Y).First()");

    [Fact]
    public async Task The_node_and_its_exported_code_make_a_sharp_hopper_right()
    {
        var hopper = HopperNodes();
        Assert.Equal(4927.5975, Assert.IsType<PartValue>(await Alike([.. hopper, Sharp(Front(hopper[^1]), 2.6)])).Part.Volume, 1e-3);
    }

    // With a foot, 12 × 8 × 8 under it, the hopper has corners that open out as the walls go in, so sharp isn't rounded there, and Kerf must make it as
    // sharp: at 1 right, and at 2.6 with the hopper's corner wrong still.
    [Theory]
    [InlineData(1, 2562.5893)] // 2274.5893, and the foot's own walls: 768 less 10 × 6 × 8
    [InlineData(2.6, null)]
    public async Task Sharp_corners_that_leave_a_wall_too_thin_are_refused_and_right_ones_not(double wall, double? volume)
    {
        var hopper = HopperNodes();
        var foot = S.Box(12, 8, 8);
        var under = Node("op.move", ("shape", Ref(foot)), ("by", Vector(0, 4, -4)));
        var both = Node("op.join", ("target", Ref(hopper[^1])), ("tool", Ref(under)));
        var value = await Alike([.. hopper, foot, under, both, Sharp(Front(both), wall)]);
        if (volume is { } expected)
        {
            Assert.Equal(expected, Assert.IsType<PartValue>(value).Part.Volume, 1e-3);
            Assert.Empty(value.Warnings);
            return;
        }

        var refused = Assert.IsType<ErrorValue>(value);
        Assert.Equal("swarf.shell-too-thin", refused.Code);
        Assert.Equal("The shell came out wrong: its walls, 2.6 mm thick, are only 0.985 mm at an inside corner.", refused.Message);
        Assert.False(string.IsNullOrWhiteSpace(refused.Try));
    }

    [Fact]
    public async Task Sharp_corners_Kerf_cant_measure_for_sure_are_warned_of()
    {
        Value value;
        using (KerfSeam.Adding(Kerf.Diagnostic.Warning(GeometryDiagnostics.ConversionInexact, "Kerf's words: kept past it.").WithValue("largest", 0.1).WithValue("tolerance", 1e-7)))
        {
            value = await Last(S.Box(40, 30, 20), Sharp(TopOf("select.faces", Up), 2));
        }

        Assert.Equal(40 * 30 * 20 - 36 * 26 * 18, Assert.IsType<PartValue>(value).Part.Volume, 6);
        Assert.Contains(value.Warnings, w => w.Code == "swarf.shell-corner-unsure");
    }

    // ----- A round bar cut by planes that slant across it, which came out holding up to twice what it should (Kerf #215, mended in 0.13.1)

    // A bar cut by four planes that slant across it, the first the opening, as nodes: the block they leave, and what of it is in the bar.
    private static List<Node> CutBarNodes()
    {
        List<Node> nodes = [S.Box(400, 400, 400)];
        foreach (var (way, @out) in CutBar)
        {
            nodes.AddRange(Placed(S.Box(2000, 2000, 2000), way, @out + 1000));
            nodes.Add(Node("op.cut", ("target", Ref(nodes[^5])), ("tool", Ref(nodes[^1]))));
        }

        var block = nodes[^1];
        // The cylinder stands on the origin, where the boxes are about it.
        nodes.AddRange(Placed(Node("part.cylinder", ("diameter", Mm(2 * 9.871780601270395)), ("height", Mm(300))), new(-1, -1, 1), -150));
        nodes.Add(Node("op.intersect", ("target", Ref(block)), ("tool", Ref(nodes[^1]))));
        return nodes;

        // A solid put so far out along a way, its Z along it.
        static IEnumerable<Node> Placed(Node solid, Vector3D way, double by)
        {
            var up = Node("op.move", ("shape", Ref(solid)), ("by", Vector(0, 0, by)));
            var leant = Node("op.rotate", ("shape", Ref(up)), ("axis", AxisOf("Y")), ("angle", Deg(Math.Acos(way.Z / way.Magnitude) * 180 / Math.PI)));
            return [solid, up, leant, Node("op.rotate", ("shape", Ref(leant)), ("axis", AxisOf("Z")), ("angle", Deg(Math.Atan2(way.Y, way.X) * 180 / Math.PI)))];
        }
    }

    private static readonly (Vector3D Way, double Out)[] CutBar =
        [(new(2, 1, -3), 11.22810014347923), (new(-1, 2, 0), 13.142783324300677), (new(3, 0, 3), 13.795658670736318), (new(2, -2, 1), 14.484291479217024)];

    [Fact]
    public async Task A_cut_bar_Kerf_cant_shell_is_refused_by_the_node_and_its_code()
    {
        // The opening is the face that looks (2, 1, -3): the lowest.
        var bar = CutBarNodes();
        List<Node> nodes = [.. bar, Sharp(Select("select.faces", Ref(bar[^1]), ".Where(GeomType.Plane).GroupBy(Axis.Z).First()"), 1.2626536003605713)];
        var value = await Last([.. nodes]);
        Assert.Contains("modeling.offset-failed", Assert.ThrowsAny<Exception>(() => ExportTests.Run(CSharpExport.Export(Linked([.. nodes])))).ToString(), StringComparison.Ordinal);
        var refused = Assert.IsType<ErrorValue>(value);
        Assert.Equal("modeling.offset-failed", refused.Code);
        Assert.Contains("before the cuts that slant across it", refused.Try, StringComparison.Ordinal);
    }

    // The bar as Kerf is given it, at walls it made wrong. By hand, its inside is a bar less by the wall in radius, cut by each shut plane moved in by the wall.
    [Theory]
    [InlineData(0.5, 3358.44)]
    [InlineData(1, 6430.71)]
    [InlineData(1.2626536003605713, 7934.07)]
    [InlineData(2, 11765.70)]
    public void The_cut_bar_is_right_or_refused(double wall, double byHand)
    {
        Part Bar(double moved) => (Part)(Within(CutBar.Select((c, i) => (c.Way, i == 0 ? c.Out : c.Out - moved))) & Towards(new(-1, -1, 1), 0) * new Kerf.Modeling.Cylinder(9.871780601270395 - moved, 300));
        var solid = Bar(0);
        var opening = Facing(solid, CutBar[0].Way);
        Assert.Equal(byHand, solid.Volume - Bar(wall).Volume, 0.02);
        foreach (var join in new[] { JoinKind.Intersection, JoinKind.Arc })
        {
            var made = Kerf.Modeling.Operations.Offset(solid, -wall, new ModelOffsetOptions { Openings = [opening], Join = join });
            TestContext.Current.TestOutputHelper?.WriteLine($"{wall}, {join}: {(made.IsSuccess ? made.Value.Volume : made.Error)}");
            Assert.True(!made.TryGetValue(out var shell) || Math.Abs(shell.Volume - byHand) < 0.02, $"{join}: {shell?.Volume} by Kerf, {byHand} by hand");
        }
    }

    // An outside wall that runs on over the opening from the one rounded edge beside it (left of Kerf #179).
    [Theory]
    [InlineData(0.5, true)]
    [InlineData(2, false)] // thick beside the round, and right
    public async Task A_wall_that_runs_on_over_its_opening_is_refused(double wall, bool over)
    {
        var box = S.Box(40, 30, 20);
        var round = Node("op.fillet", ("edges", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last().ParallelTo(Axis.Y).GroupBy(Axis.X).Last()")), ("radius", Mm(5)));
        var shell = Node("op.shell", ("openings", Select("select.faces", Ref(round), ".GroupBy(Axis.Z).Last()")), ("thickness", Mm(wall)), ("side", Choice("outside")));
        var value = await Alike([box, round, shell]);
        if (over)
        {
            var refused = Assert.IsType<ErrorValue>(value);
            Assert.Equal((Shells.Short, "The shell doesn't open: with walls 0.5 mm thick, one of them runs on over an open face and covers some of it, as where an edge beside it is rounded."), (refused.Code, refused.Message));
            Assert.StartsWith("Round the edges beside the opening after the shell", refused.Try, StringComparison.Ordinal);
            return;
        }

        var part = Assert.IsType<PartValue>(value).Part;
        Assert.DoesNotContain(part.Faces(), f => f.GeometryKind == GeometryKind.Plane && f.NormalAt().Z < -0.99 && Math.Abs(f.Center().Z - 20) < 1e-6);
    }

    // The walls of a pocket opened at its floor stand on that floor, as they should.
    [Fact]
    public void Walls_that_stand_on_an_open_floor_arent_taken_to_cover_it()
    {
        var up = new Alignment(Align.Center, Align.Center, Align.Minimum);
        var tray = (Part)(new Kerf.Modeling.Box(40, 30, 10, align: up) - Placement.Translation(0, 0, 4) * new Kerf.Modeling.Box(20, 16, 10, align: up));
        var floor = tray.Faces().Single(f => f.GeometryKind == GeometryKind.Plane && Math.Abs(f.Center().Z - 4) < 1e-6);
        var made = Shells.Hollowed(tray, 2, new ModelOffsetOptions { Openings = [floor], Join = JoinKind.Intersection });
        Assert.Contains(made.Faces(), f => f.GeometryKind == GeometryKind.Plane && f.NormalAt().Z < -0.99 && Math.Abs(f.Center().Z - 4) < 1e-6);
    }

    // A dish in a lid, and it left open: it meets the lid's side at a sharp edge, so nothing is said of what curves smoothly, nor of rounding.
    [Theory]
    [InlineData("inside", 2)]
    [InlineData("outside", 2)]
    [InlineData("inside", 5)]
    public async Task A_curved_opening_the_walls_dont_meet_is_said_in_words_true_of_it(string side, double wall)
    {
        var lid = Node("part.cylinder", ("diameter", Mm(40)), ("height", Mm(30)));
        var ball = Node("part.sphere", ("diameter", Mm(50)), ("align", Choice("centre")));
        var up = Node("op.move", ("shape", Ref(ball)), ("by", Vector(0, 0, 45)));
        var dished = Node("op.cut", ("target", Ref(lid)), ("tool", Ref(up)));
        var shell = Node("op.shell", ("openings", Select("select.faces", Ref(dished), ".Where(GeomType.Sphere)")), ("thickness", Mm(wall)), ("side", Choice(side)));
        var refused = Assert.IsType<ErrorValue>(await Alike([lid, ball, up, dished, shell]));
        Assert.Equal(Shells.Short, refused.Code);
        Assert.StartsWith($"The shell doesn't close: Kerf couldn't bring its walls, {wall} mm thick, and an open face together", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("smooth", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Round", refused.Try, StringComparison.Ordinal);
    }
}
