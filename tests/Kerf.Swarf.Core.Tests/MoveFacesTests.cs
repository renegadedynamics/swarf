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
using static Kerf.Modeling.Operations;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Move faces (step 22 of docs/kerf-features.md): each result against a volume worked by hand, what is refused and in what words, and the two things
/// Kerf gets wrong with nothing said (<see cref="FaceMoves"/>). A block here is 40 × 30 × 10, standing on nought.
/// </summary>
public sealed class MoveFacesTests
{
    private static readonly Alignment Up = new(Align.Center, Align.Center, Align.Minimum);

    private static Placement At(double x, double y, double z) => Placement.Translation(x, y, z);

    private static Part Block => new Box(40, 30, 10, align: Up);

    private static Part Bored => (Part)(Block - At(0, 0, -1) * new Cylinder(4, 20, align: Up));

    private static Part Pocketed => (Part)(Block - At(0, 0, 6) * new Cylinder(5, 10, align: Up));

    // Three straight sides and one a spline through four points: 1011.580 across, by its own area.
    private static Part Wavy => Extrude(FillOutline([new Spline([new(-20, 0, 0), new(-8, 9, 0), new(6, 5, 0), new(20, 0, 0)]),
        new Polyline([new(20, 0, 0), new(20, -20, 0), new(-20, -20, 0), new(-20, 0, 0)])]).Value, 10).Value;

    private static Part Boss => (Part)(Block + At(0, 0, 10) * new Cylinder(5, 8, align: Up));

    private static Part Round(Part part, Func<Edge, bool> edges, double radius) => Fillet(part, part.Edges().Where(edges).ToList(), radius).Value;

    private static bool Level(Shape s, double z) => Math.Abs(s.Bounds().Value.Minimum.Z - z) < 1e-6 && Math.Abs(s.Bounds().Value.Maximum.Z - z) < 1e-6;

    private static List<Face> Flat(Part part, double z) => [.. part.Faces().Where(f => f.GeometryKind == GeometryKind.Plane && Level(f, z))];

    private static List<Face> Curved(Part part) => [.. part.Faces().Where(f => f.GeometryKind == GeometryKind.Cylinder)];

    private static List<Face> Right(Part part) => [part.Faces().OrderByDescending(f => f.Center().X).First()];

    // A solid with its faces moved, and what its volume should have changed by.
    public static TheoryData<string, double, double> Sound => new()
    {
        { "top", 2, 40 * 30 * 2 },
        { "top", -2, -40 * 30 * 2 },
        { "top", 0.0001, 0.12 },
        { "top and right", 2, 42 * 30 * 12 - 12000 },
        { "every face", 1, 42 * 32 * 12 - 12000 },
        { "bore", -1, -Math.PI * 9 * 10 }, // in is into the solid, so the hole is wider
        { "bore", 1, Math.PI * 7 * 10 },
        { "bore far away and turned", -1, -Math.PI * 9 * 10 },
        { "pocket's floor", -3, -Math.PI * 25 * 3 },
        { "pocket's floor", 2, Math.PI * 25 * 2 },
        { "rounded block's side", 2, 30 * 10 * 2 }, // the rounds beside go with it
        { "rounded block's top", 2, 2 * (1200 - (4 - Math.PI) * 9) },
        { "boss's side with a round at its foot", 1, 2 * 0 + BossGrown(5, 6, 1.5) },
        { "ball", 1, 4 / 3.0 * Math.PI * (216 - 125) },
        { "one body of two", 2, 200 },
        { "wavy plate's top", 2, 2 * 1011.580 }, // its side one spline, extruded
        { "wavy plate's bore", -1, -Math.PI * 7 * 10 },
    };

    // A boss of radius r, 8 high, its foot rounded by f, made R: the boss's own ring, and the round's, whose section is the square less the
    // quarter circle, its middle that far out from the wall (Pappus).
    private static double BossGrown(double r, double R, double f)
    {
        double Foot(double at)
        {
            var (square, disc) = (f * f, Math.PI * f * f / 4);
            var middle = ((square * f / 2) - (disc * (f - (4 * f / (3 * Math.PI))))) / (square - disc);
            return (square - disc) * 2 * Math.PI * (at + middle);
        }

        return Math.PI * ((R * R) - (r * r)) * 8 + Foot(R) - Foot(r);
    }

    private static (Part Solid, List<Face> Faces) Case(string name)
    {
        var part = name switch
        {
            "bore" => Bored,
            "bore far away and turned" => At(1e5, 0, 0) * (Placement.Rotation(Angle.FromDegrees(33), Angle.FromDegrees(21), Angle.FromDegrees(10)) * Bored),
            "pocket's floor" => Pocketed,
            "rounded block's side" or "rounded block's top" => Round(Block, e => e.GeometryKind == GeometryKind.Line && Math.Abs(e.TangentAt(0.5).Z) > 0.9, 3),
            "boss's side with a round at its foot" => Round(Boss, e => e.GeometryKind == GeometryKind.Circle && Level(e, 10), 1.5),
            "ball" => new Sphere(5),
            "wavy plate's top" => Wavy,
            "wavy plate's bore" => (Part)(Wavy - At(0, -8, -5) * new Cylinder(3, 40, align: Up)),
            "one body of two" => (Part)(Block + At(100, 0, 0) * new Box(10, 10, 10, align: Up)),
            _ => Block,
        };
        return (part, name switch
        {
            "top" or "rounded block's top" or "wavy plate's top" => Flat(part, 10),
            "top and right" => [.. Flat(part, 10), .. Right(part)],
            "every face" or "ball" => [.. part.Faces()],
            "pocket's floor" => Flat(part, 6),
            "rounded block's side" or "one body of two" => Right(part),
            _ => Curved(part),
        });
    }

    [Theory]
    [MemberData(nameof(Sound))]
    public void Faces_moved_change_the_volume_by_what_is_worked_by_hand_and_are_found_sound(string name, double distance, double change)
    {
        var (solid, faces) = Case(name);
        var moved = FaceMoves.Moved(solid, faces, distance);
        Assert.Equal(change, moved.Volume - solid.Volume, 1e-6 * solid.Volume);
        Assert.True(moved.IsValid);
        Assert.Equal(solid.Solids().Count, moved.Solids().Count);
        Assert.Equal((null, null), FaceMoves.Judged(solid, moved));
    }

    // Each refused by Kerf (its issue 192: until 0.13.1 it made them, and called them valid), with how far there is room for where it proves that.
    [Theory]
    [InlineData("a pocket's floor through the bottom", -7.0, "6")]
    [InlineData("a pocket's floor onto the bottom", -6.0, "6")]
    [InlineData("a square pocket's floor through the bottom", -7.0, "6")]
    [InlineData("a bore's floor through a ball", -25.0, null)]
    [InlineData("a bore's floor part way through a ball", -19.7, null)]
    [InlineData("one body into another", 85.0, "75")]
    [InlineData("one body through another", 120.0, "75")]
    public void A_face_that_goes_through_another_is_refused_saying_how_far_there_is_room_for(string name, double distance, string? room)
    {
        Part Two() => (Part)(Block + At(100, 0, 0) * new Box(10, 10, 10, align: Up));
        var (solid, faces) = name switch
        {
            "a square pocket's floor through the bottom" => ((Part)(Block - At(0, 0, 6) * new Box(10, 10, 10, align: Up)), 6.0) is var (p, z) ? (p, Flat(p, z)) : default,
            "a bore's floor through a ball" or "a bore's floor part way through a ball" => (Part)(new Sphere(20) - new Cylinder(4, 40, align: Up)) is { } b ? (b, Flat(b, 0)) : default,
            "one body into another" => Two() is { } two ? (two, new List<Face> { two.Faces().Where(f => f.Center().X > 90).OrderBy(f => f.Center().X).First() }) : default,
            "one body through another" => Two() is { } two ? (two, new List<Face> { two.Faces().Where(f => f.Center().X < 50).OrderByDescending(f => f.Center().X).First() }) : default,
            _ => Pocketed is { } p ? (p, Flat(p, 6)) : default,
        };
        var refused = Assert.Throws<Refused>(() => FaceMoves.Moved(solid, faces, distance));
        TestContext.Current.TestOutputHelper?.WriteLine($"{refused.Said} | {refused.Try} | {refused.Detail}");
        Assert.Equal(FaceMoves.RunsInto, refused.Code);
        Assert.Equal($"Moved {(distance < 0 ? "in" : "out")} {Math.Abs(distance)} mm, the faces run into another face of the solid, or into another body{(room is null ? "" : $": there is room for less than {room} mm")}.", refused.Said);
        Assert.StartsWith(room is null ? "Move them less far. To go" : $"Move them less far, by less than {room} mm. To go", refused.Try, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(refused.Detail));
    }

    [Fact]
    public async Task The_room_there_is_is_said_in_the_documents_unit_and_never_rounded_past()
    {
        // 6 mm is 0.23622 in and a little more.
        var plate = Box(40, 30, 10).Named("plate");
        var tool = Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(10)));
        var up = Node("op.move", ("shape", Ref(tool)), ("by", Vector(0, 0, 1))); // its floor 6 mm above the plate's foot, which is at -5
        var graph = await Filled(Moving([plate, tool, up, Node("op.cut", ("target", Ref(plate)), ("tool", Ref(up)))], ".Where(GeomType.Plane).GroupBy(Axis.Z)[2]", -7));
        var refused = Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]);
        Assert.Equal(FaceMoves.RunsInto, refused.Code);
        Assert.Contains("room for less than 6 mm.", refused.Message, StringComparison.Ordinal);
        var inches = InWords.In(refused.Carrying.Message, NumberUnit.Inch);
        TestContext.Current.TestOutputHelper?.WriteLine(inches);
        Assert.InRange(double.Parse(System.Text.RegularExpressions.Regex.Match(inches, "less than ([0-9.]+) in").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), 0.236, 6 / 25.4);
        await Alike(graph, FaceMoves.RunsInto);
    }

    // Two bores that cut partly across each other, and a third face moved: Kerf loses the edge where they meet, and gives a solid passing through itself. Where one
    // cuts right through the other it is right.
    [Theory]
    [InlineData(0.5)]
    [InlineData(-1)]
    public void A_move_that_loses_where_two_bores_cross_is_refused(double distance)
    {
        var solid = (Part)(new Box(60, 40, 12, align: Up) - At(0, 0, 5) * Placement.Rotation(Angle.Zero, Angle.FromDegrees(90), Angle.Zero) * At(0, 0, -50) * new Cylinder(2, 100, align: Up)
            - At(4, 3, -5) * new Cylinder(2, 40, align: Up) - At(-20, 12, -5) * new Cylinder(3, 40, align: Up));
        var bore = solid.Faces().Where(f => f.GeometryKind == GeometryKind.Cylinder).OrderByDescending(f => f.Center().Y).Take(1).ToList();
        var refused = Assert.Throws<Refused>(() => FaceMoves.Moved(solid, bore, distance));
        Assert.Equal(FaceMoves.Wrong, refused.Code);
        Assert.StartsWith("The faces came out wrong: Kerf lost an edge", refused.Said, StringComparison.Ordinal);
    }

    // Nearer each other, the same bores make Kerf fail inside itself, whichever face is moved: said for what it is, not in Kerf's words alone.
    [Fact]
    public void A_fault_inside_Kerf_where_two_bores_cross_is_said_in_a_makers_words()
    {
        var solid = (Part)(new Box(60, 40, 12, align: Up) - At(0, 0, 5) * Placement.Rotation(Angle.Zero, Angle.FromDegrees(90), Angle.Zero) * At(0, 0, -50) * new Cylinder(2, 100, align: Up)
            - At(4, 2, -5) * new Cylinder(2, 40, align: Up) - At(-20, 12, -5) * new Cylinder(3, 40, align: Up));
        var bore = solid.Faces().Where(f => f.GeometryKind == GeometryKind.Cylinder).OrderByDescending(f => f.Center().Y).Take(1).ToList();
        var refused = Assert.Throws<Refused>(() => FaceMoves.Moved(solid, bore, 1));
        Assert.Equal("swarf.move-faces-stuck", refused.Code);
        Assert.Contains("two holes run into one another", refused.Said, StringComparison.Ordinal);
    }

    // A block's top with a ball cut out of it: raised, the dish goes on straight; lowered, it is only cut back, and right.
    [Theory]
    [InlineData(1, true)]
    [InlineData(-1, false)]
    public void A_dish_carried_on_past_its_edge_is_warned_of(double distance, bool warned)
    {
        Part Dished(double high) => (Part)(new Box(40, 40, high, align: Up) - At(0, 0, 24) * new Sphere(8));
        var solid = Dished(20);
        var moved = OffsetFaces(solid, Flat(solid, 20), distance).Value;
        var (refused, said) = FaceMoves.Judged(solid, moved);
        Assert.Null(refused);
        Assert.Equal(warned ? FaceMoves.Straightened : null, said?.Code);
        Assert.Equal(warned, Math.Abs(moved.Volume - Dished(20 + distance).Volume) > 1);
    }

    [Fact]
    public void A_move_Kerf_cant_be_sure_of_is_warned_of_in_a_makers_words()
    {
        // A pocket's floor a hair short of the block's bottom.
        var solid = Pocketed;
        var made = OffsetFaces(solid, Flat(solid, 6), -5.9999999);
        Assert.Contains(made.Diagnostics, d => d.Code.Value == "offset.unverified");
        var said = Assert.Single(KerfWarnings.Said(made.Diagnostics, "op.move-faces"), w => w.Code == "offset.unverified");
        Assert.StartsWith("Kerf couldn't tell whether the moved faces run into something", said.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("top", -10.0, FaceMoves.TooFar)]
    [InlineData("top", -12.0, FaceMoves.TooFar)]
    [InlineData("bore", 4.0, FaceMoves.TooFar)] // the hole closed up
    [InlineData("bore", -12.0, FaceMoves.TooFar)] // out through the front
    [InlineData("pocket's floor", 5.0, FaceMoves.TooFar)]
    public void A_face_moved_too_far_says_so_with_Kerfs_words_under_it(string name, double distance, string code)
    {
        var (solid, faces) = Case(name);
        var refused = Assert.Throws<Refused>(() => FaceMoves.Moved(solid, faces, distance));
        Assert.Equal(code, refused.Code);
        Assert.StartsWith($"Moving the face {(distance < 0 ? "in" : "out")} {Math.Abs(distance)} mm is too far", refused.Said, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(refused.Detail));
    }

    [Fact]
    public void Faces_that_cant_follow_and_faces_of_two_bodies_say_which_it_is()
    {
        // A round alone, tangent to both sides; and the top of a block whose every edge is rounded.
        var (rounded, _) = Case("rounded block's side");
        Assert.Equal(FaceMoves.Stuck, Assert.Throws<Refused>(() => FaceMoves.Moved(rounded, [Curved(rounded)[0]], 1)).Code);
        var all = Round(Block, _ => true, 2);
        Assert.Equal(FaceMoves.Stuck, Assert.Throws<Refused>(() => FaceMoves.Moved(all, Flat(all, 10), 1)).Code);

        // A hollow closed inside; and a loft from a square to a round, of free-curved faces.
        var hollow = (Part)(Block - At(0, 0, 3) * new Box(10, 10, 4, align: Up));
        var closed = Assert.Throws<Refused>(() => FaceMoves.Moved(hollow, Flat(hollow, 10), 1));
        Assert.Equal((FaceMoves.Stuck, "The face can't be moved: the solid has a hollow closed inside it, and Kerf can't move a face of such a solid."), (closed.Code, closed.Said));
        var lofted = Loft([(Sketch)new Rectangle(40, 30), At(0, 0, 10) * new Circle(12)]).Value.Part;
        var free = Assert.Throws<Refused>(() => FaceMoves.Moved(lofted, Flat(lofted, 10), 1));
        Assert.StartsWith("The face can't be moved out 1 mm: the solid has free-curved faces", free.Said, StringComparison.Ordinal);

        var two = (Part)(Block + At(100, 0, 0) * new Box(10, 10, 10, align: Up));
        Assert.Equal("The faces picked are on 2 separate bodies, and only one body's faces can be moved at once.", Assert.Throws<Refused>(() => FaceMoves.Moved(two, Flat(two, 10), 1)).Said);
        Assert.Equal("swarf.zero-distance", Assert.Throws<Refused>(() => FaceMoves.Moved(Block, Flat(Block, 10), 0)).Code);
    }

    private static Graph Moving(Node[] solid, string faces, double distance) =>
        Linked([.. solid, Node("op.move-faces", ("faces", Select("select.faces", Ref(solid[^1]), faces)), ("distance", Mm(distance)))]);

    private static Node[] Drilled()
    {
        var plate = Box(40, 30, 10).Named("plate");
        var bore = Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(40)), ("align", Choice("centre"))).Named("bore");
        return [plate, bore, Node("op.cut", ("target", Ref(plate)), ("tool", Ref(bore))).Named("drilled")];
    }

    [Theory]
    [InlineData(".Where(GeomType.Cylinder)", -1, null)]
    [InlineData(".GroupBy(Axis.Z).Last()", 5, null)]
    [InlineData(".GroupBy(Axis.Z).Last()", -10, FaceMoves.TooFar)]
    [InlineData(".GroupBy(Axis.Z).Last()", 0, "swarf.zero-distance")]
    public async Task The_node_and_its_exported_code_give_one_solid_or_one_refusal(string faces, double distance, string? code)
    {
        var graph = await Filled(Moving(Drilled(), faces, distance));
        var value = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
        var csharp = CSharpExport.Export(graph);
        if (code is null)
        {
            var made = Assert.IsType<PartValue>(value);
            Assert.Empty(made.Warnings);
            Assert.Equal(made.Part.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(csharp)).Volume, 1e-9 * made.Part.Volume);
            return;
        }

        var refused = Assert.IsType<ErrorValue>(value);
        TestContext.Current.TestOutputHelper?.WriteLine($"{refused.Code}: {refused.Message} | {refused.Try} | {refused.Detail}");
        Assert.Equal(code, refused.Code);
        Assert.False(refused.Message.Contains("Kerf", StringComparison.Ordinal));
        var thrown = Assert.ThrowsAny<Exception>(() => ExportTests.Run(csharp));
        Assert.Contains(refused.Message, (thrown.InnerException ?? thrown).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_step_after_it_follows_the_moved_faces_and_so_does_a_rule_made_by_it()
    {
        // The plate made taller, then the hole's rim bevelled at its new height: a ring of 1 by 1 about a hole of 8.
        var nodes = Drilled();
        var taller = Node("op.move-faces", ("faces", Select("select.faces", Ref(nodes[^1]), ".GroupBy(Axis.Z).Last()")), ("distance", Mm(5))).Named("taller");
        var rim = Node("op.chamfer", ("edges", Select("select.edges", Ref(taller), ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()")), ("length", Mm(1)));
        var results = await new Evaluator().Evaluate(Linked([.. nodes, taller, rim]), TestContext.Current.CancellationToken);
        var (before, after) = (Assert.IsType<PartValue>(results[taller.Id]).Part, Assert.IsType<PartValue>(results[rim.Id]).Part);
        Assert.Equal((40 * 30 - Math.PI * 16) * 15, before.Volume, 1e-6);
        Assert.Equal(Math.PI * ((25 + 20 + 16) / 3.0 - 16), before.Volume - after.Volume, 1e-6);
    }

    [Fact]
    public async Task In_a_loop_it_moves_what_the_pass_before_moved_and_turned_off_it_gives_the_solid_as_it_was()
    {
        // The top raised 1 mm, three times over: 3 mm in all; then the same node turned off in a group.
        var plate = Box(40, 30, 10).Named("plate");
        var loop = Node("flow.repeat", ("count", Plain(3)), ("from", Ref(plate)));
        Node Raise(Node of) => Node("op.move-faces", ("faces", Select("select.faces", Ref(of), ".GroupBy(Axis.Z).Last()")), ("distance", Mm(1)));
        var graph = Linked(plate, loop.WithBlocks(Graphs.Block.Of("body", Raise(loop))));
        var made = Assert.IsType<PartValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[loop.Id]);
        Assert.Equal(40 * 30 * 13, made.Part.Volume, 1e-6);
        Assert.Equal(made.Part.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(graph))).Volume, 1e-6);

        var off = Raise(plate) with { Suppressed = true };
        var after = Node("op.move", ("shape", Ref(off)), ("by", Vector(5, 0, 0)));
        var group = Node("value.group").WithBlocks(Graphs.Block.Of("nodes", plate, off, after));
        var kept = Assert.IsType<PartValue>((await new Evaluator().Evaluate(Linked(group), TestContext.Current.CancellationToken))[after.Id]);
        Assert.Equal(12000, kept.Part.Volume, 1e-6);
    }

    [Fact]
    public void An_imported_solids_faces_move_as_its_own_do()
    {
        var (solid, _) = Case("boss's side with a round at its foot");
        var file = Path.Combine(Path.GetTempPath(), $"swarf-move-faces-{Guid.NewGuid():N}.step");
        try
        {
            Exporters3D.ExportStep(solid, file, cancellationToken: TestContext.Current.CancellationToken);
            var read = (Part)Importers.ImportStep(file, cancellationToken: TestContext.Current.CancellationToken).Value;
            Assert.Equal(BossGrown(5, 6, 1.5), FaceMoves.Moved(read, Curved(read), 1).Volume - read.Volume, 1e-3);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static Part Bodies(params IEnumerable<ModelShape> parts) => new([.. parts.SelectMany(p => p.Solids())]);

    private static Part Imported(Part part)
    {
        var file = Path.Combine(Path.GetTempPath(), $"swarf-move-faces-{Guid.NewGuid():N}.step");
        try
        {
            Exporters3D.ExportStep(part, file, cancellationToken: TestContext.Current.CancellationToken);
            return Bodies(Importers.ImportStep(file, cancellationToken: TestContext.Current.CancellationToken).Value);
        }
        finally
        {
            File.Delete(file);
        }
    }

    // The flat face furthest along a way, in the body whose middle is nearest a place.
    private static List<Face> Furthest(Part part, Vector3D way, Point3D near)
    {
        var body = part.Solids().OrderBy(s => new Part([s]).Bounds().Value.Center.DistanceTo(near)).First();
        double Along(Face f) => f.Center() is var c ? (c.X * way.X) + (c.Y * way.Y) + (c.Z * way.Z) : 0;
        return [body.Faces().Where(f => f.GeometryKind == GeometryKind.Plane && f.NormalAt().Dot(way) > 0.99).OrderByDescending(Along).First()];
    }

    private static readonly Vector3D X = new(1, 0, 0), Z = new(0, 0, 1);

    // Bodies in one part, whose moved face takes in or runs into one that was clear of it, or that only stood against it.
    [Theory]
    [InlineData("a cube 8 mm off", 20, 1)]
    [InlineData("a cube 8 mm off", 20, 0.01)]
    [InlineData("a cube 8 mm off, far away", 20, 1)]
    [InlineData("a cube 8 mm off, imported", 20, 1)]
    [InlineData("a ball 8 mm off", 20, 1)]
    [InlineData("a cube 8 mm off", 9, 1)] // part of the way through it
    [InlineData("a cube 8 mm off", 8, 1)] // just up to it
    [InlineData("a block against it", 1, 1)]
    [InlineData("a block against it, imported", 0.01, 1)]
    [InlineData("a block against its edge", 1, 1)]
    public void A_body_taken_in_whole_or_run_into_is_refused(string name, double distance, double scale)
    {
        Part Cube(double x, double y, double z, double a, double b, double c) => At(x * scale, y * scale, z * scale) * new Box(a * scale, b * scale, c * scale, align: Up);
        var block = Cube(0, 0, 0, 40, 30, 10);
        var part = name.Split(',')[0] switch
        {
            "a ball 8 mm off" => Bodies(block, At(30, 0, 5) * new Sphere(2)),
            "a block against it" => Bodies(block, Cube(40, 0, 0, 40, 30, 10)),
            "a block against its edge" => Bodies(block, Cube(40, 0, 10, 40, 30, 10)),
            _ => Bodies(block, Cube(30, 0, 3, 4, 4, 4)),
        };
        var at = name.EndsWith("far away", StringComparison.Ordinal) ? new Vector3D(1e5, -1e5, 0) : new Vector3D(0, 0, 0);
        part = At(at.X, at.Y, at.Z) * part;
        part = name.EndsWith("imported", StringComparison.Ordinal) ? Imported(part) : part;
        // Against its edge, the top goes up past the edge and then the side into the other, in two moves: the first is sound, the second isn't.
        var middle = new Point3D(at.X, at.Y, at.Z + (5 * scale));
        if (name == "a block against its edge")
        {
            part = FaceMoves.Moved(part, Furthest(part, Z, middle), 2);
        }

        Assert.Equal(FaceMoves.RunsInto, Assert.Throws<Refused>(() => FaceMoves.Moved(part, Furthest(part, X, middle), distance * scale)).Code);
    }

    // Bodies that stand against each other, or lie one in another's hollow, before the move and after it.
    [Theory]
    [InlineData("side by side", 2.0)]
    [InlineData("side by side", -2.0)]
    [InlineData("side by side, imported", 0.1)]
    [InlineData("side by side, imported", -0.1)]
    [InlineData("side by side, far away", 2.0)]
    [InlineData("by an edge", 2.0)]
    [InlineData("by an edge, imported", 2.0)]
    [InlineData("a peg in its hole", 2.0)]
    [InlineData("a peg in its hole", -2.0)]
    [InlineData("already into each other", -2.0)]
    public void Bodies_that_touched_already_dont_stop_a_move(string name, double distance)
    {
        var part = name.Split(',')[0] switch
        {
            "side by side" => Bodies(Block, At(40, 0, 0) * Block),
            "by an edge" => Bodies(Block, At(40, 0, 10) * Block),
            "a peg in its hole" => Bodies((Part)(Block - At(0, 0, -5) * new Cylinder(4, 40, align: Up)), At(0, 0, -5) * new Cylinder(4, 40, align: Up)),
            _ => Bodies(Block, At(39, 0, 0) * Block),
        };
        var far = name.EndsWith("far away", StringComparison.Ordinal) ? 1e5 : 0;
        part = At(far, far, 0) * part;
        part = name.EndsWith("imported", StringComparison.Ordinal) ? Imported(part) : part;
        var faces = Furthest(part, Z, new Point3D(far - 1, far, 5));
        var moved = FaceMoves.Moved(part, faces, distance);
        Assert.Equal(distance * faces[0].Area, moved.Volume - part.Volume, 1e-6 * part.Volume);
        Assert.Equal((null, null), FaceMoves.Judged(part, moved));
    }

    [Theory]
    [InlineData(1.0, null)]
    [InlineData(1.9, null)]
    [InlineData(3.0, "swarf.move-faces-crosses")]
    [InlineData(20.0, "swarf.move-faces-crosses")] // out past the whole block, and round it
    public void A_ball_in_a_blocks_hollow_grows_until_it_meets_the_hollows_wall(double distance, string? code)
    {
        var part = Bodies((Part)(Block - At(0, 0, 5) * new Sphere(4)), At(0, 0, 5) * new Sphere(2));
        var ball = part.Solids().OrderBy(s => s.Faces().Count).First().Faces().ToList();
        Assert.Equal(code, Record.Exception(() => FaceMoves.Moved(part, ball, distance)) is Refused refused ? refused.Code : null);
    }

    // Kerf threw this right move away for its volume until 0.13.1 (its issue 183): 285.333 more, by hand.
    [Fact]
    public void A_face_whose_sides_slant_some_in_and_some_out_moves()
    {
        var bar = Slanting();
        Assert.Equal(856 / 3.0, FaceMoves.Moved(bar, Flat(bar, 2), 2).Volume - bar.Volume, 1e-6);
    }

    [Fact]
    public void A_boss_grown_wider_than_its_block_is_refused()
    {
        var boss = (Part)(Block + At(0, 0, 10) * new Cylinder(4, 5, align: Up));
        var refused = Assert.Throws<Refused>(() => FaceMoves.Moved(boss, Curved(boss), 20));
        TestContext.Current.TestOutputHelper?.WriteLine($"{refused.Code}: {refused.Said} | {refused.Try} | {refused.Detail}");
        Assert.Contains(refused.Code, new[] { FaceMoves.TooFar, FaceMoves.RunsInto });
    }

    // 2 high, its ends leaning out as they rise and its sides in, 45° each: at height z it is 2(3 + z) by 2(9 − z).
    private static Part Slanting()
    {
        // A section 2 high, half as wide at its foot and at its top, drawn out along Y.
        static Part Along(double foot, double top) => At(0, 30, 0) * (Placement.Rotation(Angle.FromDegrees(90), Angle.FromDegrees(0), Angle.FromDegrees(0)) *
            Extrude(FillOutline([new Polyline([new(-foot, 0, 0), new(foot, 0, 0), new(top, 2, 0), new(-top, 2, 0), new(-foot, 0, 0)])]).Value, 60).Value);
        return (Part)(Along(3, 5) & Placement.Rotation(Angle.FromDegrees(0), Angle.FromDegrees(0), Angle.FromDegrees(90)) * Along(9, 7));
    }

    [Theory]
    [InlineData(20, "swarf.move-faces-crosses")]
    [InlineData(5, null)]
    public async Task A_body_taken_in_is_refused_by_the_node_and_its_exported_code_alike(double distance, string? code)
    {
        var (block, cube) = (Box(40, 30, 10), Box(4, 4, 4));
        var set = Node("op.move", ("shape", Ref(cube)), ("by", Vector(30, 0, 0)));
        var both = Node("op.join", ("target", Ref(block)), ("tool", Ref(set)));
        await Alike(await Filled(Moving([block, cube, set, both], ".GroupBy(Axis.X)[2]", distance)), code);
    }

    private static async Task Alike(Graph graph, string? code)
    {
        var value = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
        var csharp = CSharpExport.Export(graph);
        if (code is null)
        {
            Assert.Equal(Assert.IsType<PartValue>(value).Part.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(csharp)).Volume, 1e-6);
            return;
        }

        var refused = Assert.IsType<ErrorValue>(value);
        Assert.Equal(code, refused.Code);
        var thrown = Assert.ThrowsAny<Exception>(() => ExportTests.Run(csharp));
        Assert.Contains(refused.Message, (thrown.InnerException ?? thrown).Message, StringComparison.Ordinal);
    }
}
