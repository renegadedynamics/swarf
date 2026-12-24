using System.Reflection;
using Kerf.Construction;
using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Meshing;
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

/// <summary>
/// A sweep along a curve through many points (24 December 2026). At Kerf 0.13.0's own tolerance, finer than 0.12.1's, a rail 2.4 mm
/// across round a loop came out wrong and was called valid, so Swarf asks for a looser one (<see cref="NearSweep.Nearness"/>). What
/// each should be is known apart from Kerf's sweep: a profile square to its path sweeps its area by the path's length, whatever the bends
/// (Pappus), and a disc's side is its radius from the path everywhere. The curve is a model railway's rail, level with the middle
/// of its track and 6 mm in from it.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(159, "Sweeps along curves through many points and springs of many turns, each measured, meshed and cut, and made again in compiled C#: 2 min 39 s for the one meshed and cut, on a loaded machine (24 December 2026).")]
public sealed class SweepNearnessTests
{
    private const double Radius = 1.2;

    private static readonly Edge Middle = new Spline(Enumerable.Range(0, 12).Select(i => Track(i / 12.0)), true).Edges()[0];

    private static Point3D Track(double part)
    {
        var t = part * 2 * Math.PI;
        return new((80 + 14 * Math.Cos(2 * t)) * Math.Cos(t), (55 + 10 * Math.Cos(3 * t)) * Math.Sin(t), 34 + 16 * Math.Cos(t + 0.4) + 7 * Math.Sin(2 * t));
    }

    private static Point3D Rail(double part)
    {
        var (p, d) = (Middle.PositionAt(part), Middle.TangentAt(part));
        var s = 6 / Math.Sqrt(d.X * d.X + d.Y * d.Y);
        return new(p.X - d.Y * s, p.Y + d.X * s, p.Z);
    }

    // The rail's path as a node, all the way round or its first half, so many times its size; and the same curve to measure from.
    private static (Node Node, Edge Curve) Path(int points, bool closed = true, double size = 1)
    {
        var at = Enumerable.Range(0, closed ? points : points / 2).Select(i => Rail(i / (double)points)).Select(p => (X: p.X * size, Y: p.Y * size, Z: p.Z * size)).ToList();
        return (Node("curve.spline", ("points", new ArgumentList([.. at.Select(p => (Argument)Vector(p.X, p.Y, p.Z))])), ("ends", Choice(closed ? "closed" : "open"))),
            new Spline(at.Select(p => new Point3D(p.X, p.Y, p.Z)), closed).Edges()[0]);
    }

    private static async Task<PartValue> Made(params Node[] nodes)
    {
        var graph = Linked(nodes);
        var value = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
        var made = value as PartValue ?? throw new Xunit.Sdk.XunitException(value is ErrorValue e ? $"{e.Code}: {e.Message} / {e.Detail}" : $"Not a solid: {value}");
        // The exported code makes the same, so it asks for the same.
        var said = new List<IReadOnlyList<string>>();
        var built = ExportSweep.Build([CSharpExport.Export(graph)], said)[0];
        Assert.True(ExportSweep.Same(made, built, out var why, ExportSweep.Warned(new Dictionary<NodeId, Value> { [graph.Nodes[^1].Id] = made })), why);
        return made;
    }

    // How far a disc's side is from where it should be, at worst, at places all along it and round it.
    private static double SideOff(Part part, Edge path, double radius)
    {
        var side = part.Faces().OrderByDescending(f => f.Area).First();
        return Enumerable.Range(0, 400).SelectMany(i => Enumerable.Range(0, 6).Select(j => side.PositionAt((i + 0.5) / 400, (j + 0.3) / 6))).Max(p => Math.Abs(path.DistanceTo(p) - radius));
    }

    // The volume a mesh's triangles enclose.
    private static double Meshed(Part part, double deflection)
    {
        var mesh = part.Shape.Mesh(new MeshOptions { LinearDeflection = deflection }).Value;
        var at = mesh.ToPointArray();
        return mesh.ToPointTriangleArray().Sum(t =>
        {
            var (a, b, c) = (at[t.A], at[t.B], at[t.C]);
            return (a.X * (b.Y * c.Z - b.Z * c.Y) + a.Y * (b.Z * c.X - b.X * c.Z) + a.Z * (b.X * c.Y - b.Y * c.X)) / 6;
        });
    }

    [Theory]
    [InlineData(12, 1)]
    [InlineData(24, 1)]
    [InlineData(48, 1)]
    [InlineData(96, 1)]
    [InlineData(48, 0.3)]
    [InlineData(96, 2)] // from here on, wrong or warned of at 0.12.1's own 0.0001 too
    [InlineData(48, 3)]
    public async Task A_disc_round_a_curve_is_its_area_by_the_length_however_many_points_it_goes_through(int points, double size)
    {
        var (path, curve) = Path(points, size: size);
        var radius = Radius * size;
        var disc = Disc(radius);
        var made = await Made(path, disc, Node("op.sweep", ("path", Ref(path)), ("sketch", Ref(disc))));
        Assert.Empty(made.Warnings);
        Assert.True(made.Part.IsValid);
        Assert.InRange(made.Part.Volume / (Math.PI * radius * radius * curve.Length) - 1, -1e-5, 1e-5);
        Assert.InRange(SideOff(made.Part, curve, radius), 0, 1e-4);
    }

    [Fact]
    public async Task So_is_one_through_several_sections_and_one_of_corners()
    {
        // All alike, through Swarf's own rules for several (Sweeping), round the loop and along half of it.
        foreach (var closed in new[] { true, false })
        {
            var (path, curve) = Path(48, closed);
            var disc = Disc(Radius);
            var list = Node("value.list").WithBlocks(Block.Of("items", Disc(Radius)));
            var made = await Made(path, disc, list, Node("op.sweep", ("path", Ref(path)), ("sketch", Ref(disc)), ("sections", Ref(list))));
            Assert.Empty(made.Warnings);
            Assert.InRange(made.Part.Volume / (Math.PI * Radius * Radius * curve.Length) - 1, -1e-5, 1e-5);
        }

        var (round, along) = Path(48);
        var square = Rect(2, 2);
        var bar = await Made(round, square, Node("op.sweep", ("path", Ref(round)), ("sketch", Ref(square))));
        Assert.Empty(bar.Warnings);
        Assert.InRange(bar.Part.Volume / (4 * along.Length) - 1, -1e-5, 1e-5);
    }

    [Fact]
    public async Task What_is_cut_from_it_joined_to_it_and_meshed_is_right_too()
    {
        var (path, curve) = Path(48);
        var disc = Disc(Radius);
        var rail = (await Made(path, disc, Node("op.sweep", ("path", Ref(path)), ("sketch", Ref(disc))))).Part;
        var whole = Math.PI * Radius * Radius * curve.Length;

        // A mesh within 0.002 mm of a rod 1.2 mm in radius lies inside it by no more than twice that over the radius.
        Assert.InRange(Meshed(rail, 0.002), whole * (1 - 2 * 0.002 / Radius), whole);

        // A tie 6 by 1.6 mm across the rail and 2 mm along it: what they share is a strip of the disc 1.6 mm wide, by 2.
        var shared = 4 * (0.8 * Math.Sqrt(Radius * Radius - 0.64) + Radius * Radius * Math.Asin(0.8 / Radius));
        var way = new Curve(ShapeFactory.FromEdges([curve]).Value);
        foreach (var at in new[] { 0.5 / 36, 9.5 / 36, 20.5 / 36, 31.5 / 36 })
        {
            IShape tie = way.PlacementAt(at) * new Box(6, 1.6, 2);
            // To 0.001 mm³: a little more or less than by hand, where the rail bends within the tie.
            Assert.Equal(shared, rail.Intersect([tie]).Value.Volume, 0.001);
            Assert.Equal(whole - shared, rail.Subtract([tie]).Value.Volume, 0.002);
            Assert.Equal(whole + 19.2 - shared, rail.Add([tie]).Value.Volume, 0.002);
            var left = ((Part)tie).Subtract([(IShape)rail]).Value;
            Assert.Equal(19.2 - shared, left.Volume, 0.001);
            Assert.Equal(2, left.Solids().Count); // a piece each side of the rail
        }
    }

    [Fact]
    public async Task One_Kerf_still_cant_keep_to_its_path_is_said_to_be_likely_wrong()
    {
        // Ten times the size no tolerance helps: its side is 0.25 mm out, and Kerf calls it valid.
        var (path, curve) = Path(48, size: 10);
        var disc = Disc(10 * Radius);
        var made = await Made(path, disc, Node("op.sweep", ("path", Ref(path)), ("sketch", Ref(disc))));
        var said = Assert.Single(made.Warnings);
        Assert.Equal("geometry.conversion-inexact", said.Code);
        Assert.StartsWith("This sweep is likely wrong: Kerf couldn't keep to the path, and was off by up to 2.", said.Message, StringComparison.Ordinal);
        Assert.Contains("where it was asked for 0.0003", said.Message, StringComparison.Ordinal);
        Assert.Contains("two or more pieces", said.Try, StringComparison.Ordinal);
        Assert.True(SideOff(made.Part, curve, 10 * Radius) > 0.1, "Kerf now keeps to this path: find another for this test, or let the warning go.");

        // What it says to try does it: half of the same path, as large.
        var (half, along) = Path(48, closed: false, size: 10);
        var piece = await Made(half, disc, Node("op.sweep", ("path", Ref(half)), ("sketch", Ref(disc))));
        Assert.Empty(piece.Warnings);
        Assert.InRange(piece.Part.Volume / (100 * Math.PI * Radius * Radius * along.Length) - 1, -1e-5, 1e-5);
    }

    [Fact]
    public async Task The_exported_code_asks_for_the_same_tolerance_in_so_many_words()
    {
        var (disc, line) = (Disc(2), Node("curve.line", ("start", Vector(0, 0, 0)), ("end", Vector(0, 0, 30))));
        var graph = Linked(line, disc, Node("op.sweep", ("path", Ref(line)), ("sketch", Ref(disc))));
        Assert.IsType<PartValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]);
        var code = CSharpExport.Export(graph);
        Assert.Contains("NearSweep.Made(", code, StringComparison.Ordinal);
        Assert.Contains("const double Nearness = 3e-4;", code, StringComparison.Ordinal);
    }

    // ----- Springs, which Kerf 0.13.0 refuses some of as folding though they don't

    private static (Node Path, Wire Curve) Helix(double diameter, double pitch, double turns) =>
        (Node("curve.helix", ("diameter", Mm(diameter)), ("pitch", Mm(pitch)), ("height", Mm(pitch * turns))),
         Kerf.Modeling.Operations.ConnectEdges([new Helix(pitch, pitch * turns, diameter / 2).Edge]).Value[0]);

    private static Node Spring(Node path, Node sketch, bool facing) =>
        facing ? Node("op.sweep", ("path", Ref(path)), ("sketch", Ref(sketch)), ("up", AxisOf("Z"))) : Node("op.sweep", ("path", Ref(path)), ("sketch", Ref(sketch)));

    // How far the sides of a square spring that faces its axis are from where they should be, at worst: each place on them is brought back to the
    // place on the helix it is square to, and is half the square's side from it, towards the axis or square to that.
    private static double SquareOff(Part spring, Edge helix, double side)
    {
        var (worst, length) = (0.0, helix.Length);
        var sides = spring.Faces().Where(f => f.Area > 2 * side * side).ToList(); // and not its two ends
        var across = Math.Max(4, 96 / sides.Count); // places along each: fewer where a side is a face a turn
        var along = Enumerable.Range(0, 801).Select(i => helix.PositionAt(i / 800.0)).ToList();
        foreach (var face in sides)
        {
            foreach (var p in Enumerable.Range(0, across).SelectMany(i => Enumerable.Range(0, across).Select(j => face.PositionAt((i + 0.5) / across, (j + 0.5) / across))))
            {
                var u = Enumerable.Range(0, along.Count).MinBy(i => along[i].DistanceTo(p)) / 800.0;
                for (var n = 0; n < 8; n++)
                {
                    var way = helix.TangentAt(u);
                    u += (p - helix.PositionAt(u)).Dot(way) / way.Magnitude / length;
                }

                var c = helix.PositionAt(u);
                var towards = new Vector3D(-c.X, -c.Y, 0) * (1 / Math.Sqrt(c.X * c.X + c.Y * c.Y));
                var from = p - c;
                var (n1, n2) = (from.Dot(towards), from.Dot(towards.Cross(helix.TangentAt(u) * (1 / helix.TangentAt(u).Magnitude))));
                worst = Math.Max(worst, Math.Abs(Math.Max(Math.Abs(n1), Math.Abs(n2)) - side / 2));
            }
        }

        return worst;
    }

    [Theory]
    [InlineData(24, 6, 3, 8, 4)] // refused at 0.0003 though it doesn't fold, as are all but the last
    [InlineData(24, 6, 2.4, 8, 4)] // and at Kerf's own tolerance too
    [InlineData(12, 3, 1.2, 8, 32)] // and at every one, along the path whole: a side to each turn
    [InlineData(50, 5, 2, 12, 48)] // too long to ask for whole again
    [InlineData(24, 6, 3, 2, 4)] // and one that never was
    public async Task A_square_spring_facing_its_axis_is_its_area_by_the_length_and_its_sides_are_where_they_should_be(double diameter, double pitch, double side, double turns, int sides)
    {
        var (path, curve) = Helix(diameter, pitch, turns);
        var square = Rect(side, side);
        var made = await Made(path, square, Spring(path, square, facing: true));
        Assert.Empty(made.Warnings);
        Assert.True(made.Part.IsValid);
        Assert.Equal(sides + 2, made.Part.Faces().Count);
        Assert.Single(made.Part.Solids());
        Assert.InRange(made.Part.Volume / (side * side * curve.Length) - 1, -1e-5, 1e-5);
        Assert.InRange(SquareOff(made.Part, curve.Edges()[0], side), 0, 1e-3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_round_spring_is_right_at_eight_turns(bool facing)
    {
        var (path, curve) = Helix(24, 6, 8);
        var disc = Disc(1.2);
        var made = await Made(path, disc, Spring(path, disc, facing));
        Assert.Empty(made.Warnings);
        Assert.InRange(made.Part.Volume / (Math.PI * 1.44 * curve.Length) - 1, -1e-5, 1e-5);
        Assert.InRange(SideOff(made.Part, curve.Edges()[0], 1.2), 0, 1e-4);
    }

    [Fact]
    public async Task One_no_way_of_asking_makes_is_refused_as_Kerfs_fault_and_what_it_says_to_try_does_it()
    {
        // No spring tried comes to this, so what it is refused by is read by itself.
        var (path, curve) = Helix(12, 3, 8);
        var refused = NearSweep.Unmade(facing: true, Diagnostic.Warning(new DiagnosticCode("construction.sweep-folds"), "Kerf's words."));
        Assert.Equal(NearSweep.Mistaken, refused.Code);
        Assert.Contains("and it doesn't", refused.Message, StringComparison.Ordinal);
        Assert.Contains("half the turns, and a copy moved along", refused.Try, StringComparison.Ordinal);
        Assert.Contains("choose Not given for Keep facing", refused.Try, StringComparison.Ordinal);
        Assert.Equal("Kerf's words.", refused.Detail);
        Assert.DoesNotContain("Keep facing", NearSweep.Unmade(facing: false).Try, StringComparison.Ordinal);

        // One made on asking again that Kerf couldn't keep to its path is no answer.
        var made = Kerf.Modeling.Operations.Sweep((Sketch)new Circle(1), ShapeFactory.FromEdges([new Line(new Point3D(0, 0, 0), new Point3D(0, 0, 9)).Edges()[0]]).Value, new ModelSweepOptions());
        Assert.True(NearSweep.Answers(made));
        Assert.False(NearSweep.Answers(Kerf.Result<Swept<Part>>.Success(made.Value, [Diagnostic.Warning(new DiagnosticCode("geometry.conversion-inexact"), "Kerf's words.")])));

        var square = Rect(1.2, 1.2);
        // Half the turns, and a copy moved up to carry on from it.
        var (half, _) = Helix(12, 3, 4);
        var lower = Spring(half, square, facing: true);
        var upper = Node("op.move", ("shape", Ref(lower)), ("by", Vector(0, 0, 12)));
        var joined = await Made(half, square, lower, upper, Node("op.join", ("target", Ref(lower)), ("tool", Ref(upper))));
        Assert.Single(joined.Part.Solids());
        Assert.InRange(joined.Part.Volume / (1.44 * curve.Length) - 1, -1e-5, 1e-5);

        // Or without facing the axis.
        var plain = await Made(path, square, Spring(path, square, facing: false));
        Assert.Empty(plain.Warnings);
        Assert.InRange(plain.Part.Volume / (1.44 * curve.Length) - 1, -1e-5, 1e-5);
    }

    [Fact]
    public async Task One_that_does_fold_is_still_said_to()
    {
        // Each turn 4 mm high on a pitch of 3.
        var (path, _) = Helix(24, 3, 4);
        var square = Rect(4, 4);
        var graph = Linked(path, square, Spring(path, square, facing: true));
        var refused = Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]);
        Assert.Equal("construction.sweep-folds", refused.Code);
    }

    [Theory]
    [InlineData(12, 3, 1.2, 8, true)]
    [InlineData(24, 6, 4, 8, true)]
    [InlineData(50, 5, 2, 40, true)] // however long
    [InlineData(24, 6, 4.4, 8, false)] // its corners would reach the turn above's, were they turned that way: not known, so not said
    [InlineData(24, 3, 4, 4, false)] // folds: a turn runs into the next
    [InlineData(2, 6, 3, 4, false)] // folds: wider than the bend
    public void What_surely_does_not_fold_is_told_from_what_may(double diameter, double pitch, double side, double turns, bool clears)
    {
        var (_, wire) = Helix(diameter, pitch, turns);
        var up = new Vector3D(0, 0, 1);
        var profile = wire.PlacementAt(0, frameMode: CurveFrameMode.Frenet) * (Sketch)new Rectangle(side, side);
        Assert.Equal(clears, NearSweep.Clears(profile, wire, up));
        Assert.Equal(clears, NearSweep.Clears(profile, wire, null));
        Assert.False(NearSweep.Clears(profile, wire, new Vector3D(1, 0, 0))); // it leans from the path as it goes: not known
        Assert.False(NearSweep.Clears(new Rectangle(side, side), wire, up)); // not square to the path
    }

    [Fact]
    public void Only_what_Kerf_says_of_the_sweep_itself_makes_it_likely_wrong()
    {
        static Diagnostic Inexact() => Diagnostic.Warning(new DiagnosticCode("geometry.conversion-inexact"), "Kerf's words.").WithValue("largest", 0.02).WithValue("tolerance", 0.0001);
        static string Said(Diagnostic diagnostic) => Assert.Single(Explain.Notices("op.sweep", "Sweep", null, [Notice.From(diagnostic)])).Message;

        var sweeps = Inexact();
        Explain.IsSweeps([sweeps]);
        Assert.StartsWith("This sweep is likely wrong", Said(sweeps), StringComparison.Ordinal);
        // A Join's or a Cut's, in the same node.
        Assert.StartsWith("Kerf kept an approximation in the sweep further from the true shape", Said(Inexact()), StringComparison.Ordinal);
    }
}
