using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>An assembly made, read, checked and drawn by the assistants' tools, as the command line has them too (step 16 of docs/kerf-features.md).</summary>
public sealed class AssemblyToolTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string, string)[] args) => args.ToDictionary(a => a.Item1, a => a.Item2);

    private static async Task<(FileWorkspace W, AssistantTools T)> Made()
    {
        var w = new FileWorkspace(Graph.Empty);
        var t = new AssistantTools(w);
        await t.Add("part.box", Args(("length", "40 mm"), ("width", "30 mm"), ("height", "10 mm")), name: "tray", cancellationToken: Token);
        await t.Add("part.cylinder", Args(("diameter", "4 mm"), ("height", "10 mm")), name: "pin", cancellationToken: Token);
        await t.Add("asm.assembly", name: "box", cancellationToken: Token);
        await t.Add("asm.part", Args(("shape", "@tray")), into: "box.nodes", name: "base", cancellationToken: Token);
        await t.Add("asm.part", Args(("shape", "@pin"), ("offset", "(30 mm, 0 mm, 0 mm)"), ("axis", "X"), ("angle", "90°")), into: "box.nodes", name: "hinge pin", cancellationToken: Token);
        return (w, t);
    }

    [Fact]
    public async Task It_is_made_and_described_part_by_part_with_where_each_is()
    {
        var (_, t) = await Made();
        var whole = await t.Describe("box", Token);
        Assert.Contains("Result: an assembly, 2 parts; base is grounded.", whole);
        Assert.Contains("  base: tray, where it was drawn, from (-20, -15, 0) to (20, 15, 10) mm", whole);
        Assert.Contains("  hinge pin: pin, turned 90° about ", whole);
        Assert.Contains("then offset (30, 0, 0) mm, from (28, -10, -2) to (32, 0, 2) mm", whole);
        var part = await t.Describe("box.hinge pin", Token);
        Assert.Contains("Result: a part of an assembly, pin turned 90°", part);
        Assert.Contains("change pin: every part of that shape has it", part);
        Assert.DoesNotContain("ERROR", await t.Check(Token));
        Assert.Contains("asm.part", t.Operations("assembly"));
    }

    [Fact]
    public async Task A_shape_added_at_the_end_goes_above_the_assembly_and_a_step_says_which_shape()
    {
        var (w, t) = await Made();
        await t.Add("part.box", name: "lid", cancellationToken: Token);
        // An input said is what it works on, wherever the assembly is.
        await t.Add("op.fillet", Args(("edges", "edges(@tray: .ParallelTo(Axis.Z))"), ("radius", "2 mm")), name: "rounded", cancellationToken: Token);
        Assert.Equal(["tray", "pin", "lid", "rounded", "box"], w.State.Graph.Nodes.Select(n => n.Name));
        Assert.DoesNotContain("ERROR", await t.Check(Token));
        Assert.Contains("box is an assembly", (await Assert.ThrowsAsync<AssistException>(() => t.Add("op.fillet", Args(("radius", "2 mm")), cancellationToken: Token))).Message);
    }

    [Fact]
    public async Task A_step_of_a_shape_made_after_the_assembly_goes_after_that_shape()
    {
        var (w, t) = await Made();
        await t.Add("sketch.drawn", after: "box", name: "outline", cancellationToken: Token);
        await t.Add("op.extrude", Args(("profile", "@outline"), ("distance", "3 mm")), name: "raised", cancellationToken: Token);
        Assert.Equal(["tray", "pin", "box", "outline", "raised"], w.State.Graph.Nodes.Select(n => n.Name));
    }

    [Fact]
    public async Task What_goes_nowhere_else_is_refused_and_the_print_check_says_to_check_a_shape()
    {
        var (w, t) = await Made();
        Assert.Contains("a part goes in an assembly", (await Assert.ThrowsAsync<AssistException>(() => t.Add("asm.part", Args(("shape", "@tray")), cancellationToken: Token))).Message);
        Assert.Contains("an assembly holds only parts and numbers",
                        (await Assert.ThrowsAsync<AssistException>(() => t.Add("part.box", into: "box.nodes", cancellationToken: Token))).Message);
        Assert.Equal(3, w.State.Graph.Nodes.Count);
        Assert.Contains("Select a part's shape", (await Assert.ThrowsAsync<AssistException>(() => t.PrintCheck(cancellationToken: Token))).Message);
        var fit = await t.FitCheck(cancellationToken: Token);
        Assert.Contains("hinge pin", fit);
    }

    [Fact]
    public async Task What_overlaps_is_warned_of_and_a_bill_is_written_and_only_written_over_its_own()
    {
        var (_, t) = await Made();
        Assert.Contains("Parts that overlap: none", await t.Describe("box", Token));
        await t.Set("box.hinge pin", Args(("offset", "(0 mm, 0 mm, 0 mm)")), cancellationToken: Token);
        Assert.Contains("swarf.parts-overlap", await t.Check(Token));
        await t.Set("box.hinge pin", Args(("overlaps", "base")), cancellationToken: Token);
        Assert.DoesNotContain("swarf.parts-overlap", await t.Check(Token));
        Assert.Contains("as meant", await t.Describe("box", Token));

        await t.Add("asm.bom", name: "bill", cancellationToken: Token);
        var said = await t.Describe("bill", Token);
        Assert.Contains("tray", said);
        Assert.Contains("bill of materials, 2 kinds, 2 parts", said);
        var folder = Directory.CreateTempSubdirectory("swarf-bill").FullName;
        try
        {
            var path = Path.Combine(folder, "bill.csv");
            await t.Export("csv", path, "bill", cancellationToken: Token);
            Assert.StartsWith("Part,Count,Volume each (mm³)", await File.ReadAllTextAsync(path, Token), StringComparison.Ordinal);
            await t.Export("csv", path, "bill", cancellationToken: Token);
            await File.WriteAllTextAsync(path, "Name,Price\r\nbolt,3\r\n", Token);
            Assert.Contains("swarf.export-would-overwrite", (await Assert.ThrowsAsync<AssistException>(() => t.Export("csv", path, "bill", cancellationToken: Token))).Message);
            Assert.Contains("swarf.export-no-bill", (await Assert.ThrowsAsync<AssistException>(() => t.Export("csv", Path.Combine(folder, "b.csv"), "box", cancellationToken: Token))).Message);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
