using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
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
    public async Task A_joints_frame_is_made_described_and_remembered()
    {
        var (w, t) = await Made();
        Assert.Contains("asm.frame", t.Operations("assembly"));
        await t.Add("asm.frame", Args(("pick", "faces(@hinge pin: .Where(GeomType.Cylinder))"), ("points", "plus-z")), into: "box.nodes", name: "axis", cancellationToken: Token);
        var said = await t.Describe("box.axis", Token);
        // The pin is turned a quarter about X, and 30 along X.
        Assert.True(said.Contains("Result: a joint's frame on hinge pin. In hinge pin as that is drawn: at (0, 0, 5) mm, pointing along (0, 0, 1), its X along (1, 0, 0).", StringComparison.Ordinal), said);
        Assert.Contains("Where hinge pin is: at (30, -5, 0) mm, pointing along (0, -1, 0), its X along (1, 0, 0).", said);
        Assert.DoesNotContain("ERROR", await t.Check(Token));
        // Pointed the other way by whoever says so: that is what it then remembers, and nothing is warned of.
        await t.Set("box.axis", Args(("points", "minus-z")), cancellationToken: Token);
        Assert.Contains("a frame at (0, 0, 5) mm, pointing along (0, 0, -1), its X along (1, 0, 0), in its part as that is drawn", await t.Remember("box.axis", cancellationToken: Token));
        Assert.DoesNotContain("WARNING", await t.Describe("box.axis", Token));
        Assert.Contains("Point it towards", (await t.Set("box.axis", Args(("points", "out")), cancellationToken: Token)) + await t.Describe("box.axis", Token));
        Assert.NotNull(w.State.Graph);
    }

    [Fact]
    public async Task A_joint_is_made_and_described_with_what_is_free_and_refused_by_name()
    {
        var (_, t) = await Made();
        Assert.Contains("asm.joint", t.Operations("assembly"));
        await t.Add("asm.frame", Args(("pick", "faces(@base: .GroupBy(Axis.X).Last())"), ("points", "out"), ("zero", "y")), into: "box.nodes", name: "side", cancellationToken: Token);
        await t.Add("asm.frame", Args(("pick", "faces(@hinge pin: .GroupBy(Axis.Z).First())"), ("points", "out")), into: "box.nodes", name: "end", cancellationToken: Token);
        await t.Add("asm.joint", Args(("type", "revolute"), ("move", "@end"), ("against", "@side")), into: "box.nodes", name: "hinge", cancellationToken: Token);
        // Both parts fixed still: the joint has nothing to place, and it says so.
        Assert.Contains("hinge has nothing to place", await t.Describe("box", Token));
        await t.Set("box.hinge pin", Args(("placed-by", "joints")), cancellationToken: Token);
        Assert.DoesNotContain("ERROR", await t.Check(Token));
        var free = await t.Describe("box", Token);
        Assert.Contains("by hinge", free);
        Assert.Contains("free", free);
        await t.Set("box.hinge", Args(("angle", "30°"), ("angle-most", "20°")), cancellationToken: Token);
        Assert.Contains("30°, past the most it may be, 20°", await t.Describe("box.hinge", Token));
        await t.Set("box.hinge", Args(("angle-most", "45°")), cancellationToken: Token);
        Assert.DoesNotContain("ERROR", await t.Check(Token));
    }

    // As the app has it from two picks: two axes run the same way, so a part drawn the right way up isn't turned over; two faces meet.
    [Fact]
    public async Task Ways_left_out_is_what_the_app_would_have_set()
    {
        var (w, t) = await Made();
        await t.Set("box.hinge pin", Args(("axis", "Z"), ("angle", "0°")), cancellationToken: Token);
        await t.Add("asm.frame", Args(("pick", "faces(@base: .GroupBy(Axis.Z).Last())"), ("points", "out")), into: "box.nodes", name: "top", cancellationToken: Token);
        await t.Add("asm.frame", Args(("pick", "faces(@base: .GroupBy(Axis.Z).Last())"), ("points", "plus-z")), into: "box.nodes", name: "up", cancellationToken: Token);
        await t.Add("asm.frame", Args(("pick", "faces(@hinge pin: .Where(GeomType.Cylinder))"), ("points", "plus-z")), into: "box.nodes", name: "axis", cancellationToken: Token);
        await t.Add("asm.frame", Args(("pick", "faces(@hinge pin: .GroupBy(Axis.Z).First())"), ("points", "out")), into: "box.nodes", name: "foot", cancellationToken: Token);
        async Task<string> Ways(string name, params (string, string)[] args)
        {
            await t.Add("asm.joint", Args([("type", "revolute"), .. args]), into: "box.nodes", name: name, cancellationToken: Token);
            return ((ChoiceValue)((Literal)w.State.Graph.EveryNode().Single(n => n.Name == name).Arguments["ways"]).Value).Choice;
        }

        Assert.Equal("same", await Ways("a", ("move", "@axis"), ("against", "@up")));
        Assert.Equal("facing", await Ways("b", ("move", "@foot"), ("against", "@top")));
        // An axis and a face say neither: as the parts lie now, which are the same way up.
        Assert.Equal("same", await Ways("c", ("move", "@axis"), ("against", "@top")));
        Assert.Equal("facing", await Ways("d", ("move", "@axis"), ("against", "@up"), ("ways", "facing")));
    }

    // Each call opens the file afresh, as the command line does: what was said at one is written down by the next, and stands.
    [Fact]
    public async Task A_part_turned_under_its_frame_is_said_at_every_call_after_until_it_is_answered()
    {
        foreach (var afresh in new[] { true, false })
        {
            var w = new FileWorkspace(Graph.Empty);
            AssistantTools Tools() => new(w = afresh ? new FileWorkspace(Core.Files.GraphFile.Read(Core.Files.GraphFile.Write(w.State.Graph))) : w);
            var t = Tools();
            await t.Add("part.box", Args(("length", "60 mm"), ("width", "40 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
            await t.Add("part.cylinder", Args(("diameter", "6 mm"), ("height", "50 mm"), ("align", "centre")), name: "pin", cancellationToken: Token);
            await t.Add("op.move", Args(("shape", "@pin"), ("by", "(20 mm, 10 mm, 0 mm)")), name: "there", cancellationToken: Token);
            await t.Add("op.cut", Args(("target", "@plate"), ("tool", "@there")), name: "drilled", cancellationToken: Token);
            await t.Add("op.rotate", Args(("shape", "@drilled"), ("axis", "Y"), ("angle", "0°")), name: "turned", cancellationToken: Token);
            await t.Add("asm.assembly", name: "box", cancellationToken: Token);
            await t.Add("asm.part", Args(("shape", "@turned")), into: "box.nodes", name: "lid", cancellationToken: Token);
            await t.Add("asm.frame", Args(("pick", "faces(@lid: .Where(GeomType.Plane).GroupBy(Axis.Z).Last())")), into: "box.nodes", name: "hinge", cancellationToken: Token);

            async Task<string> After(Func<AssistantTools, Task> edit)
            {
                await edit(Tools());
                return await Tools().Describe("box.hinge", Token);
            }

            const string over = "turned over, about Y", standing = "Said after an earlier change, and not answered yet";
            Assert.DoesNotContain("WARNING", await After(t => t.Set("plate", Args(("length", "62 mm")), cancellationToken: Token)));
            Assert.DoesNotContain("WARNING", await After(t => t.Set("plate", Args(("length", "64 mm")), cancellationToken: Token)));
            Assert.Contains(over, await After(t => t.Set("turned", Args(("angle", "180°")), cancellationToken: Token)));
            Assert.Contains(over, await After(t => t.Name("box.lid", "cover", Token)));
            Assert.Contains(standing, await After(t => t.Set("plate", Args(("length", "66 mm")), cancellationToken: Token)));
            Assert.Contains(standing, await After(t => t.Set("box.hinge", Args(("zero", "y")), cancellationToken: Token)));
            Assert.Contains(standing, await After(t => t.Set("plate", Args(("width", "44 mm")), cancellationToken: Token)));
            Assert.DoesNotContain("WARNING", await After(t => t.Remember("box.hinge", cancellationToken: Token)));
            Assert.DoesNotContain("WARNING", await After(t => t.Set("plate", Args(("width", "46 mm")), cancellationToken: Token)));
        }
    }

    // An assembly inside another (C36), used twice, a joint outside holding a part inside by its names.
    [Fact]
    public async Task An_assembly_inside_another_is_made_joined_described_and_checked_for_fit_by_whole_names()
    {
        var (w, t) = await Made();
        await t.Add("part.box", Args(("length", "6 mm"), ("width", "6 mm"), ("height", "6 mm")), name: "knob", cancellationToken: Token);
        await t.Add("asm.assembly", name: "case", after: "box", cancellationToken: Token);
        await t.Add("asm.part", Args(("shape", "@box")), into: "case.nodes", name: "left", cancellationToken: Token);
        await t.Add("asm.part", Args(("shape", "@box"), ("offset", "(0 mm, 10 mm, 0 mm)")), into: "case.nodes", name: "right", cancellationToken: Token);
        await t.Add("asm.part", Args(("shape", "@knob"), ("placed-by", "joints")), into: "case.nodes", name: "knob", cancellationToken: Token);
        await t.Add("asm.frame", Args(("pick", "faces(@left.base: .GroupBy(Axis.Z).Last())")), into: "case.nodes", name: "top", cancellationToken: Token);
        await t.Add("asm.frame", Args(("pick", "faces(@knob: .GroupBy(Axis.Z).First())")), into: "case.nodes", name: "foot", cancellationToken: Token);
        await t.Add("asm.joint", Args(("type", "slider"), ("move", "@foot"), ("against", "@top")), into: "case.nodes", name: "slide", cancellationToken: Token);
        Assert.DoesNotContain("ERROR", await t.Check(Token));
        var whole = await t.Describe("case", Token);
        Assert.True(whole.Contains("Result: an assembly, 5 parts, 1 joint, 1 degree of freedom; left is grounded.", StringComparison.Ordinal), whole);
        Assert.Contains("  left: box, an assembly, 2 parts, placed as one rigid thing, where it was drawn, from (-20, -15, -2) to (32, 15, 10) mm.", whole);
        Assert.Contains("  right.hinge pin: pin, from (28, 0, -2) to (32, 10, 2) mm, ", whole);
        Assert.Contains("slider joint, knob to left.base", whole);
        Assert.Contains("frame on left.base", await t.Describe("case.top", Token));
        var part = await t.Describe("case.right", Token);
        Assert.Contains("To change what is in it, change box", part);
        Assert.Contains("  hinge pin: pin, from (28, 0, -2)", part);

        // Read again as it is written, the path and all.
        var again = new AssistantTools(new FileWorkspace(Core.Files.GraphFile.Read(Core.Files.GraphFile.Write(w.State.Graph))));
        Assert.Equal(whole, await again.Describe("case", Token));
        // The two trays pass through each other, and the pins, 10 long and 10 apart, touch: said by whole names.
        var fit = await t.FitCheck(cancellationToken: Token);
        Assert.True(fit.Contains("Left.base and right.base overlap: 8000 mm³", StringComparison.Ordinal), fit);
        Assert.DoesNotContain("  base ", fit);
        // A name that isn't there, a face of the whole, and itself in itself.
        Assert.Contains("ERROR", await t.Set("case.top", Args(("pick", "faces(@left.lid: .GroupBy(Axis.Z).Last())")), cancellationToken: Token) + await t.Describe("case.top", Token));
    }

    // "part 2" is only what a part with no name is shown as (C36): a path by it would be on another part once one before it was gone.
    [Fact]
    public async Task A_part_with_no_name_inside_another_assembly_is_named_before_a_joint_can_hold_it()
    {
        var (w, t) = await Made();
        await t.Add("asm.assembly", name: "case", after: "box", cancellationToken: Token);
        await t.Add("asm.part", Args(("shape", "@box")), into: "case.nodes", name: "left", cancellationToken: Token);
        await t.Name("box.hinge pin", null, Token);
        Assert.DoesNotContain(w.State.Graph.EveryNode(), n => n.Name == "hinge pin");
        var said = await t.Add("asm.frame", Args(("pick", "faces(@left.part 2: .GroupBy(Axis.Z).Last())")), into: "case.nodes", name: "top", cancellationToken: Token) + await t.Check(Token);
        Assert.Contains("Give it a name, and use that", said);
        Assert.DoesNotContain("frame on left.part 2", said);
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
        Assert.Contains("an assembly holds only parts, their joints and frames, and numbers",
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
            // Asked for proof, it is refused, not written as if it had been looked at; and it says what to ask of.
            var proof = await Assert.ThrowsAsync<AssistException>(() => t.Export("csv", Path.Combine(folder, "proved.csv"), "bill", cancellationToken: Token, proof: "say"));
            Assert.Contains("swarf.export-proof-of-drawing", proof.Message);
            Assert.False(File.Exists(Path.Combine(folder, "proved.csv")));
            Assert.Contains("whose assembly is what to ask of", await t.HowSure("bill", Token));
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
