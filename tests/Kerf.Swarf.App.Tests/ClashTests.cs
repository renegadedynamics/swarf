using System.Diagnostics;
using Kerf.Geometry;
using Kerf.Modeling;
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

/// <summary>Parts of an assembly that overlap (C33): which are warned of and in what words, what is meant to, what couldn't be told, and that
/// Check fit says the same of every pair.</summary>
public sealed class ClashTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static (string, Argument) Meant(string names) => ("overlaps", new Literal(new TextValue(names)));

    private static async Task<AssemblyValue> Made(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Graph.Of(nodes), Token);
        return results[nodes[^1].Id] as AssemblyValue ?? throw new Xunit.Sdk.XunitException(((ErrorValue)results[nodes[^1].Id]).Message);
    }

    private static string[] Said(AssemblyValue made) => [.. made.Warnings.Select(w => w.Message)];

    [Fact]
    public async Task Parts_that_overlap_are_named_with_what_they_share_and_parts_that_touch_are_not()
    {
        var cube = Box("cube", 10, 10, 10);
        var over = await Made(cube, Assembly("both", Part("left", cube), Part("right", cube, At(8, 0, 0))));
        var said = Assert.Single(over.Warnings);
        Assert.Equal((Clashes.Clash, "left and right overlap: they share 200 mm³. Two parts can't be in one place."), (said.Code, said.Message));
        Assert.Contains("write right in left's Meant to overlap", said.Try, StringComparison.Ordinal);
        Assert.Equal((0, 1, false), (over.Overlaps[0].A, over.Overlaps[0].B, over.Overlaps[0].Meant));

        foreach (var place in new[] { At(10, 0, 0), At(10, 10, 0), At(10, 10, 10), At(10.1, 0, 0), At(0, 0, -10) })
        {
            Assert.Empty((await Made(cube, Assembly("both", Part("left", cube), Part("right", cube, place)))).Warnings);
        }
    }

    [Fact]
    public async Task A_part_with_no_name_is_to_be_named_first()
    {
        var cube = Box("cube", 10, 10, 10);
        var made = await Made(cube, Assembly("both", N(Flow.Part, ("shape", Ref(cube))), N(Flow.Part, ("shape", Ref(cube)), At(8, 0, 0))));
        Assert.StartsWith("part 1 and part 2 overlap", made.Warnings[0].Message, StringComparison.Ordinal);
        Assert.Contains("give part 2 a name no other part has, then", made.Warnings[0].Try, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("right", "")]
    [InlineData("  RIGHT ;", "")]
    [InlineData("", "left")]
    [InlineData("right", "left")]
    public async Task A_pair_meant_to_overlap_is_not_warned_of(string left, string right)
    {
        var cube = Box("cube", 10, 10, 10);
        var made = await Made(cube, Assembly("both", Part("left", cube, Meant(left)), Part("right", cube, At(8, 0, 0), Meant(right))));
        Assert.Empty(made.Warnings);
        Assert.Equal((true, 200.0), (made.Overlaps[0].Meant, Math.Round(made.Overlaps[0].Shared.Volume!.Value, 6)));
    }

    [Fact]
    public async Task A_name_with_a_comma_in_it_is_one_name()
    {
        var cube = Box("cube", 10, 10, 10);
        var made = await Made(cube, Assembly("all", Part("pin", cube, Meant("plate, left, post")), Part("plate, left", cube, At(8, 0, 0)), Part("post", cube, At(-8, 0, 0))));
        Assert.Empty(made.Warnings);
    }

    [Theory]
    [InlineData("lid", "pin's Meant to overlap names \"lid\", and no part here is called that.")]
    [InlineData("pin", "pin's Meant to overlap names itself.")]
    [InlineData("far", "pin's Meant to overlap names far, but they don't overlap now.")]
    [InlineData("part 3", "pin's Meant to overlap names part 3, which has no name of its own: \"part 3\" is only its place in the list.")]
    public async Task An_excuse_that_excuses_nothing_is_said(string names, string words)
    {
        var cube = Box("cube", 10, 10, 10);
        var made = await Made(cube, Assembly("all", Part("pin", cube, Meant(names)), Part("far", cube, At(30, 0, 0)), N(Flow.Part, ("shape", Ref(cube)), At(60, 0, 0))));
        var said = Assert.Single(made.Warnings);
        Assert.Equal((Clashes.Excuse, words), (said.Code, said.Message));
        Assert.NotNull(said.Try);
    }

    /// <summary>A name two parts have means neither: the pair is still warned of, and the excuse says it can't tell which.</summary>
    [Theory]
    [InlineData("pin", "pin")]
    [InlineData("Pin", "pin")]
    public async Task An_excuse_by_a_name_two_parts_have_goes_to_neither(string first, string second)
    {
        var cube = Box("cube", 10, 10, 10);
        var made = await Made(cube, Assembly("all", Part("hub", cube, Meant("pin")), Part(first, cube, At(8, 0, 0)), Part(second, cube, At(-9, 0, 0))));
        Assert.Equal(["hub and " + first + " overlap: they share 200 mm³. Two parts can't be in one place.", "hub and " + second + " overlap: they share 100 mm³. Two parts can't be in one place.",
                      "hub's Meant to overlap names pin, and 2 parts here are called that, so which is meant can't be told."], Said(made));
        Assert.Contains("write hub in " + first + "'s Meant to overlap", made.Warnings[0].Try, StringComparison.Ordinal);
        Assert.All(made.Overlaps, o => Assert.False(o.Meant));

        // Written by them, it is plain.
        made = await Made(cube, Assembly("all", Part("hub", cube), Part(first, cube, At(8, 0, 0), Meant("hub")), Part(second, cube, At(-9, 0, 0), Meant("hub"))));
        Assert.Empty(made.Warnings);
    }

    [Fact]
    public async Task An_excuse_waits_for_a_part_that_is_off()
    {
        var cube = Box("cube", 10, 10, 10);
        var made = await Made(cube, Assembly("all", Part("pin", cube, Meant("hub")), Part("hub", cube, At(8, 0, 0)) with { Suppressed = true }, Part("far", cube, At(30, 0, 0))));
        Assert.Empty(made.Warnings);
    }

    [Fact]
    public async Task What_could_not_be_told_is_said_and_never_taken_as_clear()
    {
        var cube = Box("cube", 10, 10, 10);
        Node[] nodes = [cube, Assembly("both", Part("left", cube, Meant("right")), Part("right", cube, At(8, 0, 0)))];
        using (KerfSeam.Faults((site, _) => site == "clash" ? [Diagnostic.Error(new DiagnosticCode("boolean.failed"), "Kerf's words.")] : null))
        {
            var said = Assert.Single((await Made(nodes)).Warnings);
            Assert.Equal((Clashes.Unchecked, "Whether left and right overlap isn't known: Kerf couldn't intersect them."), (said.Code, said.Message));
        }

        using (KerfSeam.Faults((site, _) => site == "clash" ? [Diagnostic.Error(new DiagnosticCode(KerfFaults.Fault), "Kerf's words.")] : null))
        {
            var said = Assert.Single((await Made(nodes)).Warnings);
            Assert.True(said.Grave);
            Assert.StartsWith("Whether left and right overlap isn't known", said.Message, StringComparison.Ordinal);
        }

        // A distance Kerf couldn't measure leaves it to what they share.
        using (KerfSeam.Faults((site, _) => site == "clash-distance" ? [Diagnostic.Error(new DiagnosticCode("measurement.failed"), "Kerf's words.")] : null))
        {
            var made = await Made(nodes);
            Assert.Empty(made.Warnings);
            Assert.Equal(200, made.Overlaps[0].Shared.Volume!.Value, 6);
        }
    }

    [Fact]
    public async Task Only_what_moved_is_judged_again_and_pairs_that_lie_alike_are_judged_once()
    {
        var (plate, bolt) = (Box("plate", 200, 20, 5), Box("bolt", 4, 4, 20));
        var parts = Enumerable.Range(0, 6).Select(i => Part($"bolt {i}", bolt, At(-50 + 20 * i, 0, 0))).ToArray();
        // Two of a kind that lie alike to each other, twice.
        var (a, b) = (Part("a", bolt, At(0, 100, 0)), Part("b", bolt, At(3, 100, 0)));
        var (c, d) = (Part("c", bolt, At(0, 200, 0)), Part("d", bolt, At(3, 200, 0)));
        var graph = Graph.Of(plate, bolt, Assembly("all", [Part("plate", plate), .. parts, a, b, c, d]));
        var evaluator = new Evaluator();
        var before = (AssemblyValue)(await evaluator.Evaluate(graph, Token))[graph.Nodes[^1].Id];
        Assert.Equal(8, before.Overlaps.Count);
        var first = evaluator.Computations;
        Assert.Equal(2 + 11 + 10 + 7, first); // two shapes, eleven parts and the offsets of ten, six bolts in the plate and one pair for the two that lie alike

        await evaluator.Evaluate(graph.Replace(parts[0].WithArgument("offset", Literals.Vector(-51, 0, 0))), Token);
        Assert.Equal(first + 3, evaluator.Computations); // its offset, the part, and it with the plate
        await evaluator.Evaluate(graph.Replace(parts[0].WithArgument("overlaps", new Literal(new TextValue("plate")))), Token);
        Assert.Equal(first + 4, evaluator.Computations); // the part alone
    }

    [Fact]
    public async Task Many_clashes_are_said_in_a_few_lines()
    {
        var (plate, bolt) = (Box("plate", 400, 20, 5), Box("bolt", 4, 4, 20));
        var made = await Made(plate, bolt, Assembly("all", [Part("plate", plate), .. Enumerable.Range(0, 30).Select(i => Part($"bolt {i}", bolt, At(-150 + 10 * i, 0, 0)))]));
        Assert.Equal(Clashes.Most + 1, made.Warnings.Count);
        Assert.Equal("22 more pairs of parts overlap: plate and bolt 8; plate and bolt 9; plate and bolt 10; and 19 more.", made.Warnings[^1].Message);
        Assert.Equal(30, made.Overlaps.Count);
    }

    // The brief's measure: two hundred parts, each bolt in a hole a tenth clear of it, a plate over the top touching, and one bolt that clashes.
    [Fact]
    public async Task Two_hundred_parts_are_judged_quickly()
    {
        var plate = Box("plate", 300, 150, 5);
        var bolt = N("part.cylinder", ("diameter", Mm(5)), ("height", Mm(12))).WithName("bolt");
        var graph = Graph.Of(plate, bolt, Assembly("all", [Part("plate", plate), .. Enumerable.Range(0, 199).Select(i => Part($"bolt {i}", bolt, At(-140 + 14 * (i % 20), -65 + 14 * (i / 20), i % 3)))]));
        var evaluator = new Evaluator();
        var clock = Stopwatch.StartNew();
        var made = (AssemblyValue)(await evaluator.Evaluate(graph, Token))[graph.Nodes[^1].Id];
        var whole = clock.Elapsed;
        clock.Restart();
        var moved = graph.Nodes[^1].Block("nodes")!.Nodes[7];
        await evaluator.Evaluate(graph.Replace(moved.WithArgument("offset", Literals.Vector(3, 3, 1.5))), Token);
        var one = clock.Elapsed;
        output.WriteLine($"200 parts, {made.Overlaps.Count} overlaps: {whole.TotalSeconds:0.00} s; one moved: {one.TotalMilliseconds:0} ms");
        Assert.Equal(199, made.Overlaps.Count);
        Assert.InRange(whole.TotalSeconds, 0, 60 * Machine.Slower);
        Assert.InRange(one.TotalSeconds, 0, 10 * Machine.Slower);
    }

    [Fact]
    public async Task A_check_can_be_stopped()
    {
        var bolt = N("part.cylinder", ("diameter", Mm(5)), ("height", Mm(12))).WithName("bolt");
        var graph = Graph.Of(bolt, Assembly("all", [.. Enumerable.Range(0, 120).Select(i => Part($"bolt {i}", bolt, At(2.0 * i + 0.001 * i * i, 0, 0)))]));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var running = new Evaluator().Evaluate(graph, stop.Token, r => stop.CancelAfter(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
    }

    // ----- Check fit says the same


    public static TheoryData<string> Pairs => [.. Cases.Keys];

    private static readonly Node Cube = Box("cube", 10, 10, 10), Small = Box("small", 4, 4, 4), Rod = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(30))).WithName("rod"),
        Ball = N("part.sphere", ("diameter", Mm(12))).WithName("ball");

    private static Node Bored(double radius)
    {
        var tool = N("part.cylinder", ("diameter", Mm(2 * radius)), ("height", Mm(40)));
        return N("op.cut", ("target", new Call(Cube.Operation, 1, Cube.Arguments)), ("tool", new Call(tool.Operation, 1, tool.Arguments))).WithName("bored");
    }

    private static readonly Dictionary<string, Func<(Node A, Node B, (string, Argument)[] Place)>> Cases = new()
    {
        ["apart"] = () => (Cube, Cube, [At(10.5, 0, 0)]),
        ["a hair apart"] = () => (Cube, Cube, [At(10.0001, 0, 0)]),
        ["face to face"] = () => (Cube, Cube, [At(10, 0, 0)]),
        ["by an edge"] = () => (Cube, Cube, [At(10, 10, 0)]),
        ["by a corner"] = () => (Cube, Cube, [At(10, 10, 10)]),
        ["overlapping by a thousandth"] = () => (Cube, Cube, [At(9.999, 0, 0)]),
        ["overlapping by a hundred-thousandth"] = () => (Cube, Cube, [At(9.99999, 0, 0)]),
        ["overlapping by a hundred-millionth"] = () => (Cube, Cube, [At(9.99999999, 0, 0)]),
        ["half in each other"] = () => (Cube, Cube, [At(5, 0, 0)]),
        ["turned into each other"] = () => (Cube, Cube, [At(11, 0, 0), ("angle", Deg(45))]),
        ["turned clear"] = () => (Cube, Cube, [At(12.2, 0, 0), ("angle", Deg(45))]),
        ["one inside the other"] = () => (Cube, Small, [At(0, 0, 0)]),
        ["one inside, clear of every face"] = () => (Cube, Small, [At(1, 1, 1)]),
        ["a rod through a cube"] = () => (Cube, Rod, [At(0, 0, -10)]),
        ["a loose rod in a bore"] = () => (Bored(3.1), Rod, [At(0, 0, -10)]),
        ["a rod the size of its bore"] = () => (Bored(3), Rod, [At(0, 0, -10)]),
        ["a press fit"] = () => (Bored(2.98), Rod, [At(0, 0, -10)]),
        ["a ball touching a cube"] = () => (Cube, Ball, [At(11, 0, 0)]),
        ["a ball in a cube"] = () => (Cube, Ball, [At(9, 0, 0)]),
        ["far from the origin"] = () => (Cube, Cube, [At(10009, 0, 0)]),
    };

    [Theory]
    [MemberData(nameof(Pairs))]
    public async Task Check_fit_says_the_same_of_each_pair(string which)
    {
        var (a, b, place) = Cases[which]();
        foreach (var asMesh in new[] { false, true })
        {
            var solids = a.Id == b.Id ? [a] : new[] { a, b };
            // The second as a mesh, where asked: its own triangles, written and read again.
            Node? mesh = null;
            if (asMesh)
            {
                var shape = ((PartValue)(await new Evaluator().Evaluate(Graph.Of(b), Token))[b.Id]).Part;
                var triangles = Clashes.Meshed((Kerf.Topology.Shape)shape.Solids()[0]);
                mesh = N(BuiltIn.ImportMeshId, ("file", new Literal(ImportFiles.Embedded("b.stl", MeshImport.Stl(new Triangles(triangles.P, triangles.T)))))).WithName("mesh");
            }

            var box = Assembly("both", Part("left", a, At(which == "far from the origin" ? 10000 : 0, 0, 0)), Part("right", mesh ?? b, place));
            var s = await Evaluated(Graph.Of([.. solids, .. mesh is null ? Array.Empty<Node>() : [mesh], box]), box.Id);
            var made = s.Results[box.Id] as AssemblyValue ?? throw new Xunit.Sdk.XunitException(((ErrorValue)s.Results[box.Id]).Message);
            var fit = Assert.Single(FitChecks.Run(s, 1000, box.Id, cancellationToken: Token).Pairs);
            var expected = fit.Kind switch { FitKind.Overlap => Clashes.Verdict.Overlap, FitKind.Unchecked => Clashes.Verdict.Unknown, _ => Clashes.Verdict.Clear };
            var shared = made.Overlaps.SingleOrDefault()?.Shared;
            Assert.True(expected == (shared?.Is ?? Clashes.Verdict.Clear), $"{which}{(asMesh ? ", a mesh" : "")}: Check fit says {fit.Message} The node says: {string.Join(" ", Said(made))}");
            if (!asMesh && fit.Volume is { } volume)
            {
                Assert.Equal(volume, shared!.Volume!.Value, 9);
            }

            output.WriteLine($"{(asMesh ? "mesh " : "solid")} {fit.Kind,-10} {fit.Message}\n      {string.Join(" ", Said(made))}");
        }
    }
}
