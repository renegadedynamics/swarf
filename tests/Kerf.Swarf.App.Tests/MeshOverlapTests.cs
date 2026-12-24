using System.Diagnostics;
using Kerf.Swarf.Core;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using static Kerf.Swarf.App.Tests.Assembled;

namespace Kerf.Swarf.App.Tests;

/// <summary>Parts that are meshes: that a real overlap is said and a touch is not, however they are turned or made, by the assembly and by Check fit alike.</summary>
public sealed class MeshOverlapTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<Triangles> Of(params Node[] shapes)
    {
        var solid = ((PartValue)(await new Evaluator().Evaluate(Graph.Of(shapes), Token))[shapes[^1].Id]).Part;
        var mesh = Clashes.Meshed((Kerf.Topology.Shape)solid.Solids()[0]);
        return new Triangles(mesh.P, mesh.T);
    }

    private static Node Mesh(string name, params Triangles[] pieces)
    {
        var (positions, corners) = (new List<double>(), new List<int>());
        foreach (var piece in pieces)
        {
            var first = positions.Count / 3;
            positions.AddRange(piece.Positions);
            corners.AddRange(piece.Corners.Select(c => c + first));
        }

        return N(BuiltIn.ImportMeshId, ("file", new Literal(ImportFiles.Embedded($"{name}.stl", MeshImport.Stl(new Triangles([.. positions], [.. corners])))))).WithName(name);
    }

    private static Triangles Moved(Triangles mesh, double x, double y, double z) => new([.. mesh.Positions.Select((v, i) => v + (i % 3) switch { 0 => x, 1 => y, _ => z })], mesh.Corners);

    private static (string, Argument) Turned(double degrees) => ("angle", Deg(degrees));

    // What the assembly says of its two parts, and Check fit with its gap at 0.2 and at nought: the same, or this fails.
    private async Task<Clashes.Shared> Judged(Node a, (string, Argument)[] placeA, Node b, (string, Argument)[] placeB, params Node[] before)
    {
        var both = Assembly("both", Part("left", a, placeA), Part("right", b, placeB));
        var s = await Evaluated(Graph.Of([.. before, a, .. a.Id == b.Id ? Array.Empty<Node>() : [b], both]), both.Id);
        var made = s.Results[both.Id] as AssemblyValue ?? throw new Xunit.Sdk.XunitException(((ErrorValue)s.Results[both.Id]).Message);
        var shared = made.Overlaps.SingleOrDefault()?.Shared ?? new Clashes.Shared(Clashes.Verdict.Clear);
        foreach (var gap in new[] { 0.2, 0 })
        {
            var fit = FitChecks.Run(s, gap, both.Id, cancellationToken: Token).Pairs.SingleOrDefault();
            output.WriteLine($"{shared.Is}: {string.Join(" ", made.Warnings.Select(w => w.Message))}\n   gap {gap}: {fit?.Message}");
            var kind = fit?.Kind switch { FitKind.Overlap => Clashes.Verdict.Overlap, FitKind.Unchecked => Clashes.Verdict.Unknown, _ => Clashes.Verdict.Clear };
            Assert.True(kind == shared.Is, $"Check fit with a gap of {gap} says {fit?.Message}; the assembly, {shared}");
        }

        return shared;
    }

    private static void Shares(double volume, Clashes.Shared shared)
    {
        Assert.Equal(Clashes.Verdict.Overlap, shared.Is);
        Assert.InRange(shared.Volume!.Value, volume * 0.9999, volume * 1.0001);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(37)]
    public async Task Boxes_on_one_bed_that_share_their_planes_overlap_however_they_are_turned(double turn)
    {
        var (a, b) = (Box("a", 16, 14, 4), Box("b", 10, 6, 4));
        var (sin, cos) = Math.SinCos(turn * Math.PI / 180);
        var (ma, mb, at) = (Mesh("ma", await Of(a)), Mesh("mb", await Of(b)), At(2 * cos + sin, 2 * sin - cos, 0));
        Shares(240, await Judged(ma, [Turned(turn)], mb, [at, Turned(turn)]));
        Shares(240, await Judged(a, [Turned(turn)], mb, [at, Turned(turn)]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public async Task Plates_that_overlap_at_a_corner_overlap(double turn)
    {
        var plate = Box("plate", 10, 10, 1);
        var mesh = Mesh("mesh", await Of(plate));
        var (sin, cos) = Math.SinCos(turn * Math.PI / 180);
        var at = At(9 * cos - 9 * sin, 9 * sin + 9 * cos, 0);
        Shares(1, await Judged(mesh, [Turned(turn)], mesh, [at, Turned(turn)]));
        Shares(1, await Judged(plate, [Turned(turn)], mesh, [at, Turned(turn)]));
    }

    [Fact]
    public async Task A_part_where_two_pieces_of_a_mesh_overlap_is_said()
    {
        var (cube, pip) = (Box("cube", 20, 20, 20), Box("pip", 2, 2, 2));
        var piece = await Of(cube);
        var two = Mesh("two", piece, Moved(piece, 8, 0, 0));
        var both = await Judged(two, [], pip, [At(4, 0, 9)]);
        Assert.Equal((Clashes.Verdict.Overlap, null), (both.Is, both.Volume)); // its volume can't be told, and isn't given
        Shares(8, await Judged(two, [], pip, [At(-5, 0, 9)]));
        Assert.Equal(Clashes.Verdict.Clear, (await Judged(two, [], pip, [At(0, 0, 20)])).Is);
        Assert.Equal(Clashes.Verdict.Clear, (await Judged(two, [], pip, [At(19, 0, 9)])).Is);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public async Task A_part_that_touches_the_roof_of_a_channel_or_a_hollow_is_not_inside_it(double turn)
    {
        var (block, cube) = (Box("block", 20, 20, 20), Box("cube", 6, 6, 6));
        foreach (var (length, name) in new[] { (30.0, "channel"), (10.0, "hollow") })
        {
            var tool = N("part.box", ("length", Mm(length)), ("width", Mm(10)), ("height", Mm(10))).WithName("tool");
            var raised = N("op.move", ("shape", Ref(tool)), ("by", Literals.Vector(0, 0, 5))).WithName("raised");
            var holed = N("op.cut", ("target", Ref(block)), ("tool", Ref(raised))).WithName(name);
            var (mesh, small) = (Mesh("mesh", await Of(block, tool, raised, holed)), Mesh("small", await Of(cube)));
            foreach (var other in new[] { small, cube })
            {
                foreach (var height in new[] { 9.0, 5, 7 })
                {
                    Assert.Equal(Clashes.Verdict.Clear, (await Judged(mesh, [Turned(turn)], other, [At(0, 0, height), Turned(turn)])).Is);
                }

                Shares(36, await Judged(mesh, [Turned(turn)], other, [At(0, 0, 10), Turned(turn)])); // a millimetre into the roof
            }
        }
    }

    [Fact]
    public async Task Meshes_that_only_touch_do_not_overlap_however_they_are_turned()
    {
        var mesh = Mesh("mesh", await Of(Box("cube", 10, 10, 10)));
        // Without Check fit, which is asked of a few above: one assembly of many pairs.
        var parts = new List<Node>();
        for (var i = 0; i < 100; i++)
        {
            var (turn, far) = (360.0 * i / 97, 100 * i);
            var (sin, cos) = Math.SinCos(turn * Math.PI / 180);
            var (x, y, z) = (i % 4) switch { 0 => (10.0, 0.0, 0.0), 1 => (10, 10, 0), 2 => (3, 2, 10), _ => (10, 4, 0) };
            parts.Add(Part($"a{i}", mesh, At(far, 0, 0), Turned(turn)));
            parts.Add(Part($"b{i}", mesh, At(far + x * cos - y * sin, x * sin + y * cos, z), Turned(turn)));
        }

        var all = Assembly("all", [.. parts]);
        var clock = Stopwatch.StartNew();
        var made = (AssemblyValue)(await new Evaluator().Evaluate(Graph.Of(mesh, all), Token))[all.Id];
        output.WriteLine($"{clock.Elapsed.TotalSeconds:0.00} s");
        Assert.True(made.Overlaps.Count == 0, string.Join("\n", made.Warnings.Select(w => w.Message)));
    }

    /// <summary>A rod in a hole nearer than its triangles follow it, by the meshing: never said to overlap or to be clear, whichever way it is turned.</summary>
    [Theory]
    [InlineData(3.005)]
    [InlineData(3)]
    public async Task A_rod_that_just_fits_a_round_hole_is_said_to_be_in_doubt(double radius)
    {
        var (block, tool, rod) = (Box("block", 20, 20, 10), N("part.cylinder", ("diameter", Mm(2 * radius)), ("height", Mm(30))).WithName("tool"), N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(30))).WithName("rod"));
        var holed = N("op.cut", ("target", Ref(block)), ("tool", Ref(tool))).WithName("holed");
        var mesh = Mesh("mesh", await Of(rod));
        foreach (var turn in new[] { 0.0, 3, 7.5, 11 })
        {
            var said = await Judged(holed, [], mesh, [At(0, 0, -10), Turned(turn)], block, tool);
            Assert.Equal(Clashes.Verdict.Unknown, said.Is);
            Assert.Contains("0.01 mm", InWords.Plain(said.Why), StringComparison.Ordinal);
        }
    }

    /// <summary>A mesh peg made to its hole's size: said, with Mesh to solid as the way to an exact answer, until it is written that they are meant to overlap.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(0.02)]
    public async Task A_peg_that_all_but_fits_is_quiet_once_it_is_meant_to_overlap(double under)
    {
        var (block, tool, rod) = (Box("block", 20, 20, 10), N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(30))).WithName("tool"), N("part.cylinder", ("diameter", Mm(6 - under)), ("height", Mm(30))).WithName("rod"));
        var holed = N("op.cut", ("target", Ref(block)), ("tool", Ref(tool))).WithName("holed");
        var peg = Mesh("peg", await Of(rod));
        async Task<AssemblyValue> Made(string meant)
        {
            var both = Assembly("both", Part("plate", holed), Part("peg", peg, At(0, 0, -10), ("overlaps", new Literal(new TextValue(meant)))));
            return (AssemblyValue)(await new Evaluator().Evaluate(Graph.Of(block, tool, holed, peg, both), Token))[both.Id];
        }

        var made = await Made("");
        Assert.True(made.Overlaps[0].Shared is { Is: Clashes.Verdict.Unknown, Near: true }, made.Overlaps[0].ToString());
        Assert.Contains("Mesh to solid", Assert.Single(made.Warnings).Try, StringComparison.Ordinal);
        Assert.Contains("move one a little", made.Warnings[0].Try, StringComparison.Ordinal);
        made = await Made("plate");
        Assert.Empty(made.Warnings);
        Assert.Equal("plate and peg come too close to tell whether they overlap, as meant", made.Said(made.Overlaps[0], NumberUnit.Millimetre));
    }

    /// <summary>A pair meant to overlap that couldn't be checked at all is still said, as is one piece of a mesh that isn't closed among others.</summary>
    [Fact]
    public async Task An_open_mesh_that_is_meant_to_overlap_is_still_said()
    {
        static Triangles Open(Triangles mesh) => new(mesh.Positions, mesh.Corners[..^3]);
        var (small, large) = (await Of(Box("s", 3, 3, 3)), await Of(Box("l", 20, 20, 20)));
        var shell = Mesh("shell", Open(large));
        var bits = Mesh("bits", Open(small), Moved(Open(small), 100, 0, 0));
        Assert.Contains("isn't closed", (await Judged(shell, [], bits, [])).Why, StringComparison.Ordinal);
        var both = Assembly("both", Part("shell", shell), Part("bits", bits, ("overlaps", new Literal(new TextValue("shell")))));
        var made = (AssemblyValue)(await new Evaluator().Evaluate(Graph.Of(shell, bits, both), Token))[both.Id];
        Assert.Equal(Clashes.Unchecked, Assert.Single(made.Warnings).Code);
    }

    [Fact]
    public async Task Two_hundred_meshes_are_judged_quickly()
    {
        var (plate, bolt) = (Mesh("plate", await Of(Box("p", 300, 150, 5))), Mesh("bolt", await Of(N("part.cylinder", ("diameter", Mm(5)), ("height", Mm(12))).WithName("b"))));
        var all = Assembly("all", [Part("plate", plate), .. Enumerable.Range(0, 199).Select(i => Part($"bolt {i}", bolt, At(-140 + 14 * (i % 20), -65 + 14 * (i / 20), i % 6)))]);
        var clock = Stopwatch.StartNew();
        var made = (AssemblyValue)(await new Evaluator().Evaluate(Graph.Of(plate, bolt, all), Token))[all.Id];
        output.WriteLine($"200 meshes, {made.Overlaps.Count} overlaps: {clock.Elapsed.TotalSeconds:0.00} s");
        Assert.Equal(Enumerable.Range(0, 199).Count(i => i % 6 < 5), made.Overlaps.Count);
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 60 * Machine.Slower);
    }
}
