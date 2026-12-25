using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Where a sweep's profile is drawn (24 December 2026). At the start, a sketch 10 mm above XY was swept 10 mm ahead of the path, skewed, and
/// nothing said so. Left where it is, the same came of a profile ahead of the path's start or behind it. Each here is a pipe of
/// radius 1, whose volume and box are worked out by hand, and each is held in the exported C# too, warning for warning.
/// </summary>
public sealed class SweepPlacingTests
{
    // The codes as they are shown, which exported programs carry too.
    private const string Plane = "swarf.sweep-section-plane", OffPath = "swarf.sweep-section-off-path";

    // A quarter circle of radius 20 about (0, 20), from the origin along +X to (20, 20): 10π long.
    private static Node Arc() => Sketch("arc bend (0, 20) (0, 0) (20, 20)\nfix bend.start\nfix bend.end");

    private static Node Line() => Sketch("line path (0, 0) (30, 0)\nfix path.start\nfix path.end");

    private static Node Helix(double pitch) => Node("curve.helix", ("pitch", Mm(pitch)), ("height", Mm(4 * pitch)), ("diameter", Mm(16)));

    private static Node Sweep(Node sketch, Argument path, string profile, bool facingZ) => facingZ
        ? Node("op.sweep", ("path", path), ("sketch", Ref(sketch)), ("profile", Choice(profile)), ("up", AxisOf("Z")), ("corners", Choice("mitred")), ("result", Choice("new")))
        : Node("op.sweep", ("path", path), ("sketch", Ref(sketch)), ("profile", Choice(profile)), ("corners", Choice("mitred")), ("result", Choice("new")));

    private sealed record Case(string Name, Node[] Nodes, double Volume, string? Says = null, string? Words = null, (double X, double Y)? Most = null);

    private static Case Made(string name, Node path, string plane, (double X, double Y, double Z) by, double volume, string? says = null, string? words = null,
                             bool facingZ = false, string profile = "where-it-is", Argument? along = null, (double, double)? most = null)
    {
        var circle = Disc(1);
        var placed = Node("sketch.place", ("sketch", Ref(circle)), ("plane", PlaneOf(plane)));
        var moved = Node("op.move", ("shape", Ref(placed)), ("by", Vector(by.X, by.Y, by.Z)));
        return new(name, [circle, placed, moved, path, Sweep(moved, along ?? Ref(path), profile, facingZ)], volume, says, words, most);
    }

    private static async Task Hold(params Case[] cases)
    {
        var (values, codes) = (new List<Value>(), new List<string>());
        foreach (var c in cases)
        {
            var graph = Linked(c.Nodes);
            values.Add((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[c.Nodes[^1].Id]);
            codes.Add(CSharpExport.Export(graph));
        }

        var words = new List<IReadOnlyList<string>>();
        var built = ExportSweep.Build(codes, null, words: words);
        var wrong = new List<string>();
        for (var k = 0; k < cases.Length; k++)
        {
            var (c, value) = (cases[k], values[k]);
            void Check(bool right, string what)
            {
                if (!right)
                {
                    wrong.Add($"{c.Name}: {what}");
                }
            }

            if (value is ErrorValue error)
            {
                Check(double.IsNaN(c.Volume) && error.Code == c.Says && error.Message.Contains(c.Words!, StringComparison.Ordinal), $"refused: {error.Code}: {error.Message}");
                Check(built[k] is Exception e && ExportSweep.CodeOf(e) == error.Code && e.Message.Contains(error.Message, StringComparison.Ordinal), $"the code gave {built[k]}");
                continue;
            }

            var part = ((PartValue)value).Part;
            Check(Math.Abs(part.Volume - c.Volume) < 2e-4 * Math.Abs(c.Volume), $"volume {part.Volume}, not {c.Volume}");
            var own = value.Warnings.Where(w => w.Code.StartsWith("swarf.sweep", StringComparison.Ordinal)).ToList();
            Check(own.Count == (c.Says is null ? 0 : 1) && own.All(w => w.Code == c.Says && w.Message.Contains(c.Words!, StringComparison.Ordinal) && w.Try is not null),
                $"says [{string.Join("; ", own.Select(w => w.Message))}]");
            Check(built[k] is Kerf.Modeling.Part made && Math.Abs(made.Volume - part.Volume) < 1e-9 * part.Volume, $"the code gave {built[k]}");
            Check(words[k].Where(w => w.StartsWith("swarf.sweep", StringComparison.Ordinal)).SequenceEqual(own.Select(w => $"{w.Code}: {w.Message}")), $"the code says [{string.Join("; ", words[k])}]");
            if (c.Most is { } most)
            {
                var box = Boxes.Of(part.Shape).Box.Maximum;
                Check(Math.Abs(box.X - most.X) < 1e-3 && Math.Abs(box.Y - most.Y) < 1e-3, $"reaches ({box.X}, {box.Y}), not {most}");
            }
        }

        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
    }

    private const double Bend = Math.PI * 10 * Math.PI; // the arc's pipe: its area, π, by its length

    private static double Spring(double pitch) => Math.PI * 4 * Math.Sqrt(Math.Pow(16 * Math.PI, 2) + pitch * pitch);

    [Fact]
    public Task At_the_start_a_sketch_at_any_height_goes_to_the_start() => Hold(
        [.. new[] { 0.0, 10, -10, 0.5 }.Select(z =>
             // It reaches the arc's far side and a radius past it, and no further than its end: 10 mm ahead it reached (23.2, 19.2).
             Made($"arc, drawn at {z}", Arc(), "XY", (0, 0, z), Bend, profile: "at-start", most: (21, 20))),
         // Ten ahead on a helix it was refused as too large for the bend; five ahead it held 534 of 634.8.
         .. new[] { 5.0, 10 }.Select(z => Made($"helix, drawn at {z}", Helix(5), "XY", (0, 0, z), Spring(5), profile: "at-start")),
         Made("helix facing Z, drawn at 10", Helix(5), "XY", (0, 0, 10), Spring(5), profile: "at-start", facingZ: true)]);

    [Fact]
    public async Task At_the_start_its_place_within_its_own_plane_stays()
    {
        // 3 mm to one side: a bend of radius 17, 20 or 23 as that side is in the bend, up, or out of it. The same as drawn at no height.
        async Task<double> Volume(double z)
        {
            var made = Made("", Arc(), "XY", (3, 0, z), 0, profile: "at-start");
            return Assert.IsType<PartValue>((await new Evaluator().Evaluate(Linked(made.Nodes), TestContext.Current.CancellationToken))[made.Nodes[^1].Id]).Part.Volume;
        }

        var level = await Volume(0);
        Assert.Contains(new[] { 17, 20, 23 }, r => Math.Abs(level - Math.PI * r * Math.PI / 2) < 1e-3);
        Assert.Equal(level, await Volume(10), 6);
    }

    [Fact]
    public Task At_the_start_a_sketch_that_isnt_level_is_refused()
    {
        var circle = Disc(1);
        var tilted = Node("op.rotate", ("shape", Ref(circle)), ("axis", AxisOf("X")), ("angle", Deg(30)));
        var line = Line();
        return Hold(
            Made("on XZ", Arc(), "XZ", (0, 0, 0), double.NaN, Plane, "a plane 90° from level", profile: "at-start"),
            Made("on YZ", Arc(), "YZ", (0, 0, 0), double.NaN, Plane, "a plane 90° from level", profile: "at-start"),
            // Swept as it was, it held cos 30° of the pipe, and nothing said so.
            new("tilted", [circle, tilted, line, Sweep(tilted, Ref(line), "at-start", false)], double.NaN, Plane, "a plane 30° from level"));
    }

    [Fact]
    public Task Where_it_is_a_profile_on_the_path_or_beside_it_is_swept_as_drawn_and_nothing_is_said()
    {
        var disc = Node("part.cylinder", ("diameter", Mm(40)), ("height", Mm(10)));
        var rim = Select("select.edges", Ref(disc), ".GroupBy(Axis.Z).Last()");
        var box = Box(40, 30, 10);
        var top = Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()");
        return Hold(
            Made("at the start", Arc(), "YZ", (0, 0, 0), Bend, most: (21, 20)),
            Made("above the start", Arc(), "YZ", (0, 0, 5), Bend, most: (21, 20)),
            Made("outside the start", Arc(), "YZ", (0, -5, 0), Math.PI * 25 * Math.PI / 2, most: (26, 20)), // Pappus: a bend of radius 25
            Made("at the far end", Arc(), "XZ", (20, 20, 0), Bend, most: (21, 20)),
            // The path crosses its plane 0.025 mm to its side, at 2.9°.
            Made("a little ahead", Arc(), "YZ", (1, 0, 0), Bend),
            Made("ahead on a straight path", Line(), "YZ", (10, 0, 0), Math.PI * 30, most: (30, 1)),
            Made("behind a straight path", Line(), "YZ", (-10, 0, 0), Math.PI * 30, most: (20, 1)),
            // Round a closed path it goes both ways from where it lies: the rim starts at (20, 0), and nobody can see that it does.
            Made("a quarter round a rim", disc, "YZ", (0, 20, 10), Math.PI * 40 * Math.PI, along: rim),
            Made("across a box's edge", box, "YZ", (3, 15, 10), Math.PI * 140, along: top),
            // On a plane through the helix's axis, as a thread's or a spring's profile is drawn: 5.7° off square, by the helix's slope.
            Made("a spring's, at its start", Helix(5), "XZ", (8, 0, 0), Spring(5) * Math.Cos(Math.Atan2(5, 16 * Math.PI))),
            Made("a spring's, a quarter turn on", Helix(5), "YZ", (0, 8, 1.25), Spring(5) * Math.Cos(Math.Atan2(5, 16 * Math.PI))),
            Made("a steep thread's, a quarter turn on", Helix(20), "YZ", (0, 8, 5), Spring(20) * Math.Cos(Math.Atan2(20, 16 * Math.PI)), facingZ: true));
    }

    [Fact]
    public Task Where_it_is_a_profile_off_the_path_is_refused()
    {
        var disc = Node("part.cylinder", ("diameter", Mm(40)), ("height", Mm(10)));
        var rim = Select("select.edges", Ref(disc), ".GroupBy(Axis.Z).Last()");
        return Hold(
            // Kerf carries it so far off the whole way: the pipe stopped 10 mm short, and held 110.35 for 98.70.
            Made("behind the start", Arc(), "YZ", (-10, 0, 0), double.NaN, OffPath, "the path starts at (0, 0, 0) mm, 10 mm from the plane"),
            Made("past the end", Arc(), "XZ", (20, 25, 0), double.NaN, OffPath, "the path ends at (20, 20, 0) mm, 5 mm from the plane"),
            // Its plane meets the helix a whole turn on, and Kerf took it for a profile 5 mm below that: 799.1 for 634.8.
            Made("behind a helix", Helix(5), "XZ", (8, -1, 0), double.NaN, OffPath, "the path starts at (8, 0, 0) mm, 1 mm from the plane"),
            Made("clear of a rim", disc, "YZ", (30, 0, 10), double.NaN, OffPath, "the path never crosses the plane", along: rim));
    }

    [Fact]
    public Task Where_it_is_a_profile_well_off_square_to_the_path_is_warned_of()
    {
        var disc = Node("part.cylinder", ("diameter", Mm(40)), ("height", Mm(10)));
        var rim = Select("select.edges", Ref(disc), ".GroupBy(Axis.Z).Last()");
        return Hold(
            // Ten ahead of the start: the plane x = 10 cuts the arc where its angle's sine is 10/20, at 30°. The pipe turns about the arc's centre
            // with its middle 20 mm from it measured across the profile, so holds what the right one does, but is thinner and further out.
            Made("ahead", Arc(), "YZ", (10, 0, 0), Bend, OffPath, "it leans 30° from square"),
            Made("round a rim", disc, "YZ", (10, 10 * Math.Sqrt(3), 10), Math.PI * 40 * Math.PI * Math.Cos(Math.PI / 6), OffPath, "it leans 30° from square", along: rim),
            Made("a steep helix's", Helix(20), "YZ", (0, 8, 5), Spring(20) * Math.Cos(Math.Atan2(20, 16 * Math.PI)), OffPath, "it leans 21.7° from square"));
    }

    // The same questions of a sweep with a Rail, whose rules are Sweeping's: until 0.12's fix came here nothing asked them.
    [Fact]
    public Task With_a_rail_a_profile_left_where_it_is_is_held_to_the_path_too()
    {
        Case Railed(string name, double x, double volume, string? says = null, string? words = null)
        {
            var (circle, path, over) = (Disc(1), Arc(), Arc());
            var rail = Node("sketch.place", ("sketch", Ref(over)), ("plane", PlaneOf("XY", 5)));
            var placed = Node("sketch.place", ("sketch", Ref(circle)), ("plane", PlaneOf("YZ")));
            var moved = Node("op.move", ("shape", Ref(placed)), ("by", Vector(x, 0, 0)));
            return new(name, [circle, placed, moved, path, over, rail,
                Node("op.sweep", ("path", Ref(path)), ("sketch", Ref(moved)), ("profile", Choice("where-it-is")), ("rail", Ref(rail)), ("result", Choice("new")))], volume, says, words);
        }

        return Hold(
            Railed("at the start", 0, Bend),
            Railed("ahead", 10, Bend, OffPath, "it leans 30° from square"),
            Railed("behind", -10, double.NaN, OffPath, "the path starts at (0, 0, 0) mm, 10 mm from the plane"));
    }

    [Theory]
    [InlineData(0, false)] // square to the arc half way along it
    [InlineData(30, true)]
    public async Task Of_several_sections_one_part_way_along_that_leans_is_warned_of(double lean, bool said)
    {
        var (circle, path) = (Disc(1), Arc());
        Node Put(string plane, double turn, double x, double y, out Node[] all)
        {
            var on = Node("sketch.place", ("sketch", Ref(circle)), ("plane", PlaneOf(plane)));
            var turned = Node("op.rotate", ("shape", Ref(on)), ("axis", AxisOf("Z")), ("angle", Deg(turn)));
            var moved = Node("op.move", ("shape", Ref(turned)), ("by", Vector(x, y, 0)));
            all = [on, turned, moved];
            return moved;
        }

        var half = 20 * Math.Sin(Math.PI / 4);
        var first = Put("YZ", 0, 0, 0, out var one);
        var middle = Put("YZ", 45 + lean, half, 20 - half, out var two);
        var last = Put("YZ", 90, 20, 20, out var three);
        var list = Node("value.list").WithBlocks(Block.Of("items", [Node("op.move", ("shape", Ref(middle)), ("by", Vector(0, 0, 0))), Node("op.move", ("shape", Ref(last)), ("by", Vector(0, 0, 0)))]));
        var sweep = Node("op.sweep", ("path", Ref(path)), ("sketch", Ref(first)), ("profile", Choice("where-it-is")), ("sections", Ref(list)), ("result", Choice("new")));
        var graph = Linked([circle, .. one, .. two, .. three, path, list, sweep]);
        var value = Assert.IsType<PartValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[sweep.Id]);
        var own = value.Warnings.Where(w => w.Code == OffPath).ToList();
        Assert.Equal(said ? 1 : 0, own.Count);
        Assert.All(own, w => Assert.Contains("Section 2 isn't square to the path at (14.142, 5.858, 0) mm: it leans 30° from square", w.Message, StringComparison.Ordinal));
        var words = new List<IReadOnlyList<string>>();
        var built = Assert.IsType<Kerf.Modeling.Part>(ExportSweep.Build([CSharpExport.Export(graph)], null, words: words)[0]);
        Assert.Equal(value.Part.Volume, built.Volume, 6);
        Assert.Equal(own.Select(w => $"{w.Code}: {w.Message}"), words[0].Where(w => w.StartsWith(OffPath, StringComparison.Ordinal)));
    }
}
