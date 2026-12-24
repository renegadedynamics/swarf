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
/// Move faces (step 22 of docs/kerf-features.md): each result against a volume worked by hand, what is refused and in what words, and the results
/// Kerf calls valid that aren't (<see cref="FaceMoves"/>). A block here is 40 × 30 × 10, standing on nought.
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
        Assert.Equal((null, null), FaceMoves.Judged(solid, faces, distance, moved));
    }

    // Each of these Kerf 0.13.0 makes, calls valid, and gives no word of.
    [Theory]
    [InlineData("a pocket's floor through the bottom", -7.0)]
    [InlineData("a pocket's floor onto the bottom", -6.0)]
    [InlineData("a square pocket's floor through the bottom", -7.0)]
    [InlineData("a bore's floor through a ball", -25.0)]
    [InlineData("a bore's floor part way through a ball", -19.7)]
    [InlineData("one body into another", 85.0)]
    [InlineData("one body through another", 120.0)]
    public void A_face_that_goes_through_another_is_refused_though_Kerf_calls_it_valid(string name, double distance)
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
        var made = OffsetFaces(solid, faces, distance);
        Assert.True(made.IsSuccess && made.Value.IsValid, "Kerf refuses it now: this check may not be needed.");
        var refused = Assert.Throws<Refused>(() => FaceMoves.Moved(solid, faces, distance));
        Assert.Equal(FaceMoves.RunsInto, refused.Code);
        Assert.Equal($"Moved {(distance < 0 ? "in" : "out")} {Math.Abs(distance)} mm, the faces run into another face of the solid, or into another body.", refused.Said);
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
}
