using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The exported C# takes a group as the graph does (C9, 23 November 2026): a graph whose result is a group gives the
/// group's shape; a group reached by a path (a list's item) goes where a shape goes as its shape; a sketch's plane is
/// followed through a group to its shape's; and a made-by step agrees with a group and the path to its shape. Each graph
/// is built, and what the code gives is what the graph gives, and what it gave before the group was drawn.
/// </summary>
public sealed class GroupExportTests
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Box(string name, double size) => Node.Create("part.box", 1, ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(size))).WithName(name);

    private static Node Group(string name, params Node[] nodes) => Node.Create(Flow.Group, 1).WithName(name).WithBlocks(Block.Of("nodes", nodes));

    // Each graph's code built, and held to what the graph gives, and to what the first graph gives.
    private static async Task Agree(Graph before, params Graph[] graphs)
    {
        var was = ExportSweep.Expected(before, await new Evaluator().Evaluate(before, Token));
        var expected = new List<Value?>();
        foreach (var graph in graphs)
        {
            expected.Add(ExportSweep.Expected(graph, await new Evaluator().Evaluate(graph, Token)));
        }

        var built = ExportSweep.Build([CSharpExport.Export(before), .. graphs.Select(g => CSharpExport.Export(g))]);
        Assert.True(ExportSweep.Same(was, built[0], out var whyBefore), whyBefore);
        for (var i = 0; i < graphs.Length; i++)
        {
            Assert.True(ExportSweep.Same(expected[i], built[i + 1], out var why), $"graph {i + 1}: {why}");
            Assert.True(ExportSweep.Same(was, built[i + 1], out var whySame), $"graph {i + 1}, against the graph before: {whySame}");
        }
    }

    [Fact]
    public async Task A_graph_whose_result_is_a_group_gives_the_groups_shape()
    {
        var plate = Box("plate", 20);
        var pin = Node.Create("part.cylinder", 1, ("diameter", Mm(4)), ("height", Mm(30))).WithName("pin");
        var cut = Node.Create("op.cut", 1, ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(pin.Id))).WithName("drilled");
        var grouped = Graph.Of(plate, Group("part", pin, cut));
        Assert.Contains("return drilled;", CSharpExport.Export(grouped));
        await Agree(Graph.Of(plate, pin, cut), grouped);
    }

    [Fact]
    public async Task A_group_reached_as_a_lists_item_goes_where_a_shape_goes_as_its_shape()
    {
        var bottom = Box("bottom", 20);
        var peg = Box("peg", 5);
        var pin = Box("pin", 3);
        var plain = Node.Create(Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", peg, pin));
        var join = Node.Create("op.join", 1, ("target", new NodeReference(bottom.Id)), ("tool", new PathReference(new NodeReference(plain.Id), SchematiqList.Create<PathStep>(new IndexStep(0))))).WithName("joined");
        var inGroup = plain.WithBlocks(Block.Of("items", Group("held", peg), pin));
        await Agree(Graph.Of(bottom, plain, join), Graph.Of(bottom, inGroup, join));
    }

    [Fact]
    public async Task A_sketchs_plane_is_followed_through_a_group_to_its_shape()
    {
        var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(ExportSweep.Root(), "operations", "op.revolve.swarf"), Token));
        var sketch = graph.Nodes.Single(n => n.Operation == Flow.Sketch);
        var revolve = graph.Nodes.Single(n => n.Operation == "op.revolve");
        var group = Group("profile", sketch.WithName("outline"));
        var grouped = Graph.Of(group, revolve.WithArgument("sketch", new NodeReference(group.Id)));
        var byPath = Graph.Of(group, revolve.WithArgument("sketch", new PathReference(new NodeReference(group.Id), SchematiqList.Create<PathStep>(new NameStep("outline")))));
        await Agree(graph, grouped, byPath);
    }

    [Fact]
    public async Task A_made_by_step_agrees_with_a_group_and_the_path_to_its_shape_and_a_maker_given_a_group()
    {
        var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(ExportSweep.Root(), "selectors", "made-by.swarf"), Token));
        var box = graph.Nodes.Single(n => n.Operation == "part.box");
        var cut = graph.Nodes.Single(n => n.Operation == "op.cut").WithName("drilled");
        var fillet = graph.Nodes.Single(n => n.Operation == "op.fillet");
        var edges = (Selector)fillet.Arguments["edges"];

        // The cut in a group: the selector of the group, its made-by step naming the cut by a path into it.
        var drilledGroup = Group("part", cut);
        var toCut = new PathReference(new NodeReference(drilledGroup.Id), SchematiqList.Create<PathStep>(new NameStep("drilled")));
        var ofGroup = new Selector(edges.Selects, new NodeReference(drilledGroup.Id),
                                   SelectorSteps.Of(edges.Steps!.Steps.Select(s => s is MadeByStep ? new MadeByStep(toCut) : s)), edges.Expect);
        var cutInGroup = Graph.Of(box, graph.Nodes[1], drilledGroup, fillet.WithArgument("edges", ofGroup));

        // The box in a group: the cut, the maker, given the group as its target.
        var boxGroup = Group("plate", box);
        var givenGroup = Graph.Of(boxGroup, graph.Nodes[1], cut.WithArgument("target", new NodeReference(boxGroup.Id)), fillet);
        await Agree(graph, cutInGroup, givenGroup);
    }

    /// <summary>A made-by step whose maker is a List's item by its number (the review's N7, older than groups): the
    /// maker written as the node it reaches, so the code compiles and selects what the graph does.</summary>
    [Fact]
    public async Task A_made_by_step_whose_maker_is_a_lists_item_builds()
    {
        var plate = Box("plate", 20);
        var pin = Node.Create("part.cylinder", 1, ("diameter", Mm(4)), ("height", Mm(30))).WithName("pin");
        var cut = Node.Create("op.cut", 1, ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(pin.Id))).WithName("drilled");
        var parts = Node.Create(Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", plate, pin, cut));
        var item = new PathReference(new NodeReference(parts.Id), SchematiqList.Create<PathStep>(new IndexStep(2)));
        var edges = new Selector(Selects.Edges, item, SelectorSteps.Of([new MadeByStep(item)]), null);
        var fillet = Node.Create("op.fillet", 1, ("edges", edges), ("radius", Mm(0.5))).WithName("eased");
        await Agree(Graph.Of(parts, fillet));
    }
}
