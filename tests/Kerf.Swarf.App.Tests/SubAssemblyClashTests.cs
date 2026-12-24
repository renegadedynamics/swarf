using Kerf.Swarf.Core;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.App.Tests.Assembled;

namespace Kerf.Swarf.App.Tests;

/// <summary>Overlaps and bills of an assembly that has assemblies in it (C33, C36): every shape counts, by the way to it.</summary>
public sealed class SubAssemblyClashTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly Node Cube = Box("cube", 10, 10, 10), Peg = Box("peg", 2, 2, 30);

    // A cube with a peg through it.
    private static Node Pegged(string meant) => Assembly("pegged", Part("hub", Cube, Meant(meant)), Part("pin", Peg));

    private static (string, Argument) Meant(string names) => ("overlaps", new Literal(new TextValue(names)));

    private static async Task<T> Of<T>(params Node[] nodes)
        where T : Value
    {
        var results = await new Evaluator().Evaluate(Graph.Of(nodes), Token);
        return results[nodes[^1].Id] as T ?? throw new Xunit.Sdk.XunitException(((ErrorValue)results[nodes[^1].Id]).Message);
    }

    private static string[] Said(AssemblyValue made) => [.. made.Warnings.Where(w => w.Code.StartsWith("swarf.", StringComparison.Ordinal)).Select(w => w.Message)];

    private static string[] Pairs(AssemblyValue made) => [.. made.Overlaps.Select(o => $"{made.Every[o.A].Part.Name} {made.Every[o.B].Part.Name} {(o.Meant ? "meant" : "not")}")];

    [Fact]
    public async Task A_shape_inside_an_assembly_is_compared_with_the_parts_beside_it()
    {
        var inner = Pegged("pin");
        var made = await Of<AssemblyValue>(Cube, Peg, inner, Assembly("all", Part("left", inner), Part("block", Cube, At(8, 0, 0))));
        Assert.Contains("left.hub and block overlap: they share 200 mm³. Two parts can't be in one place.", Said(made));
        Assert.Contains("left.hub block not", Pairs(made));
        // What the inner found of its own two is shown here with the rest, by their places in the whole.
        Assert.Contains("left.hub left.pin meant", Pairs(made));
        Assert.Contains(made.Warnings, w => w.Try?.Contains("write block in left's Meant to overlap", StringComparison.Ordinal) == true);
    }

    [Theory]
    [InlineData("left.hub", true)]
    [InlineData("LEFT.HUB", true)]
    [InlineData("left", true)]
    [InlineData("left.pin", false)]
    [InlineData("hub", false)]
    [InlineData("left.nut", false)]
    public async Task A_pair_is_excused_by_the_way_to_a_shape_or_by_the_whole_assembly(string names, bool excused)
    {
        var inner = Pegged("pin");
        var made = await Of<AssemblyValue>(Cube, Peg, inner, Assembly("all", Part("left", inner), Part("block", Cube, At(8, 0, 0), Meant(names))));
        Assert.Contains($"left.hub block {(excused ? "meant" : "not")}", Pairs(made));
        Assert.Equal(!excused, Said(made).Any(w => w.StartsWith("left.hub and block overlap", StringComparison.Ordinal)));
        Assert.Equal(!excused, Said(made).Any(w => w.StartsWith("block's Meant to overlap names", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Two_of_one_assembly_are_not_compared_again_out_here_and_two_copies_are()
    {
        var inner = Pegged("");
        var apart = await Of<AssemblyValue>(Cube, Peg, inner, Assembly("all", Part("left", inner), Part("right", inner, At(50, 0, 0))));
        Assert.Equal(["left.hub left.pin not", "right.hub right.pin not"], Pairs(apart));
        // Said once, as that assembly's own, though it is there twice.
        Assert.StartsWith("In pegged: hub and pin overlap: they share 40 mm³.", Assert.Single(Said(apart)), StringComparison.Ordinal);

        var over = await Of<AssemblyValue>(Cube, Peg, inner, Assembly("all", Part("left", inner), Part("right", inner, At(8, 0, 0))));
        Assert.Contains("left.hub right.hub not", Pairs(over));
        Assert.DoesNotContain(Pairs(over), p => p.StartsWith("left.pin right.pin", StringComparison.Ordinal));
    }

    [Fact]
    public async Task One_assembly_deep_in_another_is_compared_by_its_whole_way()
    {
        var inner = Pegged("pin");
        var middle = Assembly("middle", Part("near", inner), Part("far", inner, At(0, 40, 0)));
        var made = await Of<AssemblyValue>(Cube, Peg, inner, middle, Assembly("all", Part("wing", middle, At(100, 0, 0)), Part("block", Cube, At(108, 40, 0), Meant("wing.far"))));
        Assert.Contains("wing.far.hub block meant", Pairs(made));
        Assert.DoesNotContain(Pairs(made), p => p.Contains("wing.near.hub block", StringComparison.Ordinal));
        Assert.Empty(Said(made));
    }

    [Fact]
    public async Task A_bill_counts_every_shape_inside()
    {
        var inner = Pegged("pin");
        var all = Assembly("all", Part("left", inner), Part("right", inner, At(50, 0, 0)), Part("block", Cube, At(100, 0, 0)));
        var bill = await Of<BillValue>(Cube, Peg, inner, all, N(BuiltIn.BillId, ("assembly", Ref(all))).WithName("bill"));
        Assert.Equal(["cube 3", "peg 2"], bill.Rows.Select(r => $"{r.Name} {r.Parts.Count}"));
    }
}
