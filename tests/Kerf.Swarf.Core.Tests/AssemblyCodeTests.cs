using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.Asm;
using static Kerf.Swarf.Core.Tests.Jointed;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>An assembly as C# (C9), compiled against Kerf alone, run, and compared with the graph's part by part: name, colour, volume, faces and
/// where each is; and refused where the graph refuses it, by the same code.</summary>
public sealed class AssemblyCodeTests
{
    private static readonly Node Tray = Node("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(20))).Named("tray");
    private static readonly Node Bolt = Pin().Named("bolt");

    private static async Task Same(Graph graph, bool withResults = true)
    {
        var results = await Run(graph);
        var code = CSharpExport.Export(graph, results: withResults ? results : null);
        var (warned, words) = (new List<IReadOnlyList<string>>(), new List<IReadOnlyList<string>>());
        var built = ExportSweep.Build([code], warned, words: words)[0];
        Assert.True(ExportSweep.Same(ExportSweep.Expected(graph, results), built, out var why, ExportSweep.Warned(results)), why + "\n" + code);
        // What an assembly and its bill warn of, by code and as often; but where an If or a loop gives on what the assembly in it says, whether it is said.
        var once = graph.EveryNode().Any(n => n.Operation is Flow.If or Flow.Repeat);
        List<string> Told(IEnumerable<string> codes) => [.. (once ? codes.Distinct() : codes).Where(c => c is BuiltIn.SamePlace or Clashes.Clash or Clashes.Unchecked or Clashes.Excuse || c.StartsWith("swarf.bom-", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
        // An assembly in another says what it warns of once in a program, where the graph has the outer say it too.
        if (withResults && ExportSweep.Expected(graph, results) is not ErrorValue)
        {
            Assert.Equal(Told(results.Values.Where(v => v is AssemblyValue or BillValue).SelectMany(v => v.Warnings).Where(w => !w.IsCarried).Select(w => w.Code)), Told(warned[0].Select(w => w.Split(':')[0].Trim())));
            // And of what overlaps, in the same words, with the same volumes.
            List<string> Overlaps(IEnumerable<string> said) => [.. said.Where(w => !once && (w.Contains(" overlap: ", StringComparison.Ordinal) || w.Contains(" overlap isn't known", StringComparison.Ordinal) ||
                w.Contains(" one shape in one place", StringComparison.Ordinal) || w.StartsWith(BuiltIn.EmptyAssembly, StringComparison.Ordinal))).Order(StringComparer.Ordinal)];
            Assert.Equal(Overlaps(results.Values.Where(v => v is AssemblyValue or BillValue).SelectMany(v => v.Warnings).Where(w => !w.IsCarried).Select(w => $"{w.Code}: {w.Message}")), Overlaps(words[0]));
        }
    }

    private static Node Box(params Node[] more) => Assembly("box", [Part("base", Ref(Tray)), Part("pin 1", Ref(Bolt), At(5, 0, 0)), .. more]);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Every_part_is_in_its_place_with_its_name_and_colour(bool withResults)
    {
        // Turned about each axis and offset, both ways round; of its own colour; a shape written twice alike, which the graph gives one result, so one colour.
        var alike = Pin().Named("another bolt");
        await Same(Linked(Tray, Bolt, alike, Box(
            Part("pin 2", Ref(Bolt), At(1, 2, 3), Turn(90), About("X")), Part("pin 3", Ref(Bolt), At(-1e4, 0, 1e-3), Turn(-37.5), About("Y")),
            Part("pin \"four\"", Ref(Bolt), [Turn(400), .. Coloured(" #D94A4A ")]), Part(null, Ref(alike), At(0, 0, 9)))), withResults);
    }

    /// <summary>Which parts overlap is said as the graph says it, by code: those meant to, those named wrongly, those in one place, one that is off,
    /// one with no name, and those of a mesh.</summary>
    [Fact]
    public async Task What_overlaps_is_said_as_the_graph_says_it()
    {
        static (string, Argument) Meant(string names) => ("overlaps", new Literal(new TextValue(names)));
        await Same(Linked(Tray, Bolt, Assembly("box", Part("base", Ref(Tray)), Part("in", Ref(Bolt), At(5, 0, 0)), Part("pressed", Ref(Bolt), At(-5, 0, 0), Meant("base")),
            Part("clear", Ref(Bolt), At(50, 0, 0), Meant("base; nobody, clear")), Part("on top", Ref(Bolt), At(0, 0, 20)))));
        await Same(Linked(Tray, Bolt, Assembly("box", Part("base", Ref(Tray), Meant("off, part 3")), Part("off", Ref(Bolt)) with { Suppressed = true }, Part(null, Ref(Bolt)))));
        await Same(Linked(Tray, Bolt, Assembly("box", Part("alone", Ref(Tray), Meant("lid")))));
        var tetra = Clashes.Meshed((Kerf.Topology.Shape)new Kerf.Modeling.Box(6, 6, 6).Solids()[0]);
        var mesh = Node(BuiltIn.ImportMeshId, ("file", new Literal(Imports.ImportFiles.Embedded("lump.stl", Imports.MeshImport.Stl(new Imports.Triangles(tetra.P, tetra.T)))))).Named("lump");
        await Same(Linked(Tray, mesh, Assembly("box", Part("base", Ref(Tray)), Part("in", Ref(mesh), At(0, 0, 10)), Part("across", Ref(mesh), At(20, 0, 10), Turn(30)), Part("clear", Ref(mesh), At(50, 0, 0)))));
    }

    /// <summary>And in the same words where parts are in one place, two and three of them, whole assemblies and shapes in them, in the assembly and in its bill; and where nothing is in it.</summary>
    [Fact]
    public async Task What_is_in_one_place_or_empty_is_said_in_the_graphs_words()
    {
        static Node Bill(Node of) => Node(BuiltIn.BillId, ("assembly", Ref(of))).Named("bill");
        var inner = Assembly("inner", Part("hub", Ref(Tray)), Part("pin", Ref(Bolt), At(50, 0, 0)));
        foreach (var all in new[]
        {
            Assembly("all", Part("a", Ref(inner)), Part("b", Ref(inner))), Assembly("all", Part("a", Ref(inner)), Part("loose", Ref(Tray))),
            Assembly("all", Part("a", Ref(Bolt)), Part("b", Ref(Bolt)), Part("other", Ref(Tray), At(80, 0, 0)), Part("c", Ref(Bolt))),
        })
        {
            await Same(Linked(Tray, Bolt, inner, all, Bill(all)));
        }

        await Same(Linked(Tray, Assembly("all")));
        await Same(Linked(Tray, Assembly("all", Part("a", Ref(Tray)) with { Suppressed = true })));
    }

    /// <summary>And of assemblies in one another, by the way to each shape: placed and turned, held by a joint, with a mesh inside, one with no name, excused whole, by the
    /// way in, by a name that is no longer there, and by one that is off; and the bill of them all.</summary>
    [Theory]
    [InlineData("in.lump")]
    [InlineData("in")]
    [InlineData("turned.base; in.bolt; nobody.at all; in.off")]
    [InlineData("")]
    public async Task What_overlaps_inside_another_assembly_is_said_as_the_graph_says_it(string names)
    {
        static (string, Argument) Meant(string names) => ("overlaps", new Literal(new TextValue(names)));
        var tetra = Clashes.Meshed((Kerf.Topology.Shape)new Kerf.Modeling.Box(6, 6, 6).Solids()[0]);
        var mesh = Node(BuiltIn.ImportMeshId, ("file", new Literal(Imports.ImportFiles.Embedded("lump.stl", Imports.MeshImport.Stl(new Imports.Triangles(tetra.P, tetra.T)))))).Named("lump");
        var inner = Assembly("inner", Part("base", Ref(Tray)), Part("bolt", Ref(Bolt), At(5, 0, 0)), Part("lump", Ref(mesh), At(-9, 0, 2)), Part("off", Ref(Bolt)) with { Suppressed = true }, Part(null, Ref(Bolt), At(-5, 0, 0)));
        var held = Part("held", Ref(inner), ByJoints);
        var turned = Part("turned", Ref(inner), At(0, 12, 0), Turn(35));
        var (on, under) = (Frame("on", Jointed.Inside(turned, "base"), Top), Frame("under", Jointed.Inside(held, "bolt"), Bottom));
        var all = Assembly("all", Part("in", Ref(inner)), turned, held, Part("block", Ref(Tray), At(3, 2, 1), Meant(names)), on, under, Joint("hold", "rigid", under, on));
        await Same(Linked(Tray, Bolt, mesh, inner, all, Node(BuiltIn.BillId, ("assembly", Ref(all))).Named("bill")));
    }

    /// <summary>A 3MF of several bodies is one part in both, so what it shares is the same, where two of its bodies overlap too.</summary>
    [Fact]
    public async Task A_3MF_of_two_bodies_overlaps_as_the_graph_says_it()
    {
        // Two boxes of 20 mm, 8 mm apart, and two that touch.
        foreach (var apart in new[] { 8, 20 })
        {
            var file = ThreeMfImportTests.ThreeMf(ThreeMfImportTests.Model(ThreeMfImportTests.BoxObject(1, 20, 20, 20) + ThreeMfImportTests.BoxObject(2, 20, 20, 20),
                $"<item objectid=\"1\"/><item objectid=\"2\" transform=\"1 0 0 0 1 0 0 0 1 {apart} 0 0\"/>"));
            var mesh = Node(BuiltIn.ImportMeshId, ("file", new Literal(Imports.ImportFiles.Embedded("two.3mf", file)))).Named("two");
            var pip = Node("part.box", ("length", Mm(2)), ("width", Mm(2)), ("height", Mm(2))).Named("pip");
            var parts = new[] { 1.0, 2, 9, 12, 20, 27.5, 28, 40 }.Select((x, i) => Part($"pip {i}", Ref(pip), At(x, 1 + 2.5 * i, 9))).ToArray();
            await Same(Linked(mesh, pip, Assembly("all", [Part("two", Ref(mesh)), .. parts])));
        }
    }

    /// <summary>A bill gives the very text the node's CSV is, with what it warns of: kinds by shape, name and colour, a mirrored one, one that is off, one
    /// shape twice in one place, a mesh, and an assembly given through a group.</summary>
    [Fact]
    public async Task A_bill_of_materials_is_the_same_text()
    {
        static Node Bill(Argument of) => Node(BuiltIn.BillId, ("assembly", of)).Named("bill");
        var skew = Node("op.fillet", ("edges", new Selector(Selects.Edges, Ref(Tray), SelectorSteps.Parse(".ParallelTo(Axis.Z).GroupBy(Axis.X).First()"), null)), ("radius", Mm(4))).Named("=skew, \"left\"");
        var other = Node("op.mirror", ("shape", Ref(skew)), ("plane", new Literal(PlaneValue.Named("YZ")!))).Named("right");
        var box = Assembly("box", Part("base", Ref(Tray)), Part("pin 1", Ref(Bolt), At(50, 0, 0)), Part("pin 2", Ref(Bolt), At(60, 0, 0), Turn(30)), Part("red pin", Ref(Bolt), [At(70, 0, 0), .. Coloured("#D94A4A")]),
            Part("l", Ref(skew), At(0, 90, 0)), Part("r", Ref(other), At(0, 200, 0)), Part("twin", Ref(Bolt), At(50, 0, 0)), Part("spare", Ref(Bolt)) with { Suppressed = true });
        await Same(Linked(Tray, Bolt, skew, other, box, Bill(Ref(box))));
        await Same(Linked(Tray, Bolt, skew, other, box, Bill(Ref(box))), withResults: false);
        var empty = Assembly("empty");
        await Same(Linked(empty, Bill(Ref(empty))));
        var group = Node(Flow.Group).Named("design").WithBlocks(Block.Of("nodes", Box()));
        await Same(Linked(Tray, Bolt, group, Bill(Ref(group))));

        var tetra = Clashes.Meshed((Kerf.Topology.Shape)new Kerf.Modeling.Box(6, 5, 4).Solids()[0]);
        var mesh = Node(BuiltIn.ImportMeshId, ("file", new Literal(Imports.ImportFiles.Embedded("lump.stl", Imports.MeshImport.Stl(new Imports.Triangles(tetra.P, tetra.T)))))).Named("lump");
        var mixed = Assembly("mixed", Part("base", Ref(Tray)), Part("one", Ref(mesh), At(0, 0, 50)), Part("two", Ref(mesh), At(0, 0, 70), Turn(20)));
        await Same(Linked(Tray, mesh, mixed, Bill(Ref(mixed))));
    }

    [Fact]
    public async Task A_number_in_its_block_places_a_part_and_what_is_outside_reads_it()
    {
        var gap = Node("value.number", ("value", Mm(7))).Named("gap");
        var box = Assembly("box", gap, Part("lid", Ref(Tray), ("offset", Literals.Vector(Mm(0), Mm(0), Ref(gap)))));
        await Same(Linked(Tray, box));
        await Same(Linked(Tray, box, Node("part.box", ("length", Path(box, "gap"))).Named("spacer")));
    }

    [Fact]
    public async Task What_is_off_is_left_out_and_an_assembly_with_nothing_in_it_is_an_empty_one()
    {
        await Same(Linked(Tray, Bolt, Assembly("box", Part("base", Ref(Tray)) with { Suppressed = true }, Part("pin", Ref(Bolt)))));
        await Same(Linked(Tray with { Suppressed = true }, Bolt, Assembly("box", Part("base", Ref(Tray)), Part("pin", Ref(Bolt)))));
        await Same(Linked(Tray, Assembly("box")));
    }

    [Fact]
    public async Task A_group_and_a_list_hold_one()
    {
        await Same(Linked(Tray, Bolt, Node(Flow.Group).Named("design").WithBlocks(Block.Of("nodes", Box()))));
        await Same(Linked(Tray, Bolt, Node(Flow.List).Named("all").WithBlocks(Block.Of("items", Box(), Pin()))));
    }

    [Fact]
    public async Task A_loop_and_an_if_give_one()
    {
        var loop = Node(Flow.Repeat, ("count", Plain(3)), ("from", Ref(Bolt))).Named("again");
        loop = loop.WithBlocks(Block.Of("body", Assembly("box", Part("a", Ref(Bolt), ("offset", Literals.Vector(Mm(0), Mm(0), new Call("math.multiply", 1, Graphs.Node.Args(("a", new LoopVariable(loop.Id)), ("b", Mm(5))))))))));
        await Same(Linked(Tray, Bolt, Node(Flow.If, ("condition", new Literal(new BooleanValue(true)))).Named("either").WithBlocks(
            Block.Of("then", Box()), Block.Of("else", Assembly("other", Part("only", Ref(Bolt)))))));
        var results = await Run(Linked(Tray, Bolt, loop));
        // Its From is a solid and its passes give an assembly, which one C# variable can't be, as for any loop whose kinds differ.
        Assert.IsType<AssemblyValue>(results[loop.Id]);
        Assert.Equal(ExportException.Unwritten, Assert.Throws<ExportException>(() => CSharpExport.Export(Linked(Tray, Bolt, loop))).Code);
    }

    [Fact]
    public async Task Two_grounded_a_colour_that_isnt_one_and_a_part_that_fails_fail_as_the_graph_does()
    {
        await Same(Linked(Tray, Bolt, Assembly("box", Part("base", Ref(Tray), Grounded()), Part("pin", Ref(Bolt), Grounded()))));
        var bad = Assert.Throws<ExportException>(() => CSharpExport.Export(Linked(Tray, Bolt, Box(Part("pin 2", Ref(Bolt), Coloured("red"))))));
        Assert.Equal(BuiltIn.BadColour, bad.Code);
        var flat = Node("op.fillet", ("edges", new Selector(Selects.Edges, Ref(Bolt), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)), ("radius", Mm(40))).Named("flat");
        await Same(Linked(Bolt, flat, Assembly("box", Part("base", Ref(flat)))));
    }

    /// <summary>Whatever takes an assembly, a list with one in it, a group that is one, or a placed part refuses it in the code by the graph's own
    /// code, and never reads Kerf's assembly as a solid.</summary>
    [Fact]
    public async Task What_the_graph_refuses_the_code_refuses_by_the_same_code()
    {
        var box = Box();
        var list = Node(Flow.List).Named("all").WithBlocks(Block.Of("items", Box(), Pin()));
        var mixed = new PathReference(Ref(list), SchematiqList.Create<PathStep>(new IndexStep(0)));
        var group = Node(Flow.Group).Named("design").WithBlocks(Block.Of("nodes", Box()));
        var cases = new List<(string What, Graph Graph)>();
        foreach (var (what, given, nodes) in new (string, Argument, Node[])[]
                 {
                     ("the assembly", Ref(box), [box]), ("a part", Path(box, "pin 1"), [box]), ("a list's item", mixed, [list]), ("a group", Ref(group), [group]),
                     ("a list", Ref(list), [list]),
                 })
        {
            Graph Of(Node last) => Linked([Tray, Bolt, .. nodes, last]);
            cases.Add(($"Move of {what}", Of(Node("op.move", ("shape", given), ("by", Vector(1, 0, 0))))));
            cases.Add(($"Cut by {what}", Of(Node("op.cut", ("target", Ref(Tray)), ("tool", given)))));
            if (what is "a part" or "a list")
            {
                cases.Add(($"Part of {what}", Of(Assembly("outer", Part("in", given)))));
            }

            if (what != "a list")
            {
                cases.Add(($"Fillet of {what}", Of(Node("op.fillet", ("edges", new Selector(Selects.Edges, given, SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)), ("radius", Mm(1))))));
            }
        }

        var wrong = new List<string>();
        foreach (var (what, graph) in cases)
        {
            var results = await Run(graph);
            var expected = Assert.IsType<ErrorValue>(ExportSweep.Expected(graph, results));
            var code = CSharpExport.Export(graph, results: results);
            if (!ExportSweep.Same(expected, ExportSweep.Build([code])[0], out var why))
            {
                wrong.Add($"{what}: {why}");
            }
        }

        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void The_code_reads_as_a_maker_would_write_it()
    {
        var code = CSharpExport.Export(Linked(Tray, Bolt, Box()));
        Assert.Contains("ModelShape @base = tray.WithLabel(\"base\").WithColor(new Color(158 / 255.0, 173 / 255.0, 194 / 255.0));", code);
        Assert.Contains("ModelShape pin1 = (Placement.Translation(new Vector3D(5.0, 0.0, 0.0)) * bolt).WithLabel(\"pin 1\")", code);
        Assert.Contains("Assembly box = new Assembly(new ModelShape[] { @base, pin1 }, \"box\");", code);
        Assert.Contains("return box;", code);
        Assert.DoesNotContain("class Assemblies", code); // nothing of Swarf's that it doesn't need
    }
}
