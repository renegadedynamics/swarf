using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// Names scoped to their groups (C7, owner, 16 November 2026): a base and a lid can each have a node called body, and a
/// name doesn't reach out of its group unless qualified by the group's name.
/// </summary>
public sealed class ScopedNameTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    // A group for each part, each with a node called body: a 40 mm base and a 20 mm lid on top of it.
    private static async Task<(FileWorkspace Workspace, AssistantTools Tools)> BaseAndLid()
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("value.group", name: "base", cancellationToken: Token);
        await tools.Add("Box", Args(("length", "40 mm"), ("width", "40 mm"), ("height", "10 mm")), into: "1.nodes", name: "body", cancellationToken: Token);
        await tools.Add("value.group", name: "lid", cancellationToken: Token);
        await tools.Add("Box", Args(("length", "20 mm"), ("width", "20 mm"), ("height", "10 mm")), into: "2.nodes", name: "body", cancellationToken: Token);
        return (w, tools);
    }

    [Fact]
    public async Task Two_objects_can_each_have_a_node_called_body_and_a_node_outside_reaches_each_through_its_object()
    {
        var (w, tools) = await BaseAndLid();
        await tools.Add("op.move", Args(("shape", "@lid.body"), ("by", "(0, 0, 10)")), name: "raised", cancellationToken: Token);
        var whole = await tools.Add("op.join", Args(("target", "@base.body"), ("tool", "@raised")), name: "whole", cancellationToken: Token);
        Assert.Contains("No errors or warnings", whole);
        Assert.Equal(40 * 40 * 10 + 20 * 20 * 10, Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id)).Part.Volume, 6);
    }

    [Fact]
    public async Task A_name_doesnt_reach_out_of_its_object_and_one_object_cant_have_it_twice()
    {
        var (_, tools) = await BaseAndLid();
        var outside = await Assert.ThrowsAsync<AssistException>(() => tools.Add("op.move", Args(("shape", "@body")), cancellationToken: Token));
        Assert.Contains("\"body\" is inside groups, and names don't reach out of them: write base.body or lid.body.", outside.Message);

        var twice = await Assert.ThrowsAsync<AssistException>(() =>
            tools.Add("Sphere", into: "2.nodes", name: "body", cancellationToken: Token));
        Assert.Contains("already called \"body\"", twice.Message);
    }

    [Fact]
    public async Task Inside_an_object_a_name_is_its_own_nodes_first_and_a_qualified_name_addresses_a_node_to_change()
    {
        var (w, tools) = await BaseAndLid();
        // A body at the top as well: inside the lid, @body is still the lid's own.
        await tools.Add("Sphere", Args(("diameter", "2 mm")), name: "body", cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(@body: .GroupBy(Axis.Z).Last())"), ("radius", "1 mm")),
                        into: "2.nodes", name: "rounded", cancellationToken: Token);
        var lid = w.State.Graph.Nodes[1].Blocks[0].Nodes;
        Assert.Equal(new NodeReference(lid[0].Id), Assert.IsType<Selector>(lid[1].Arguments["edges"]).Of);

        await tools.Set("lid.body", Args(("height", "12 mm")), Token);
        Assert.Equal(new NumberValue(12, Dimension.Length), ((Literal)w.State.Graph.Nodes[1].Blocks[0].Nodes[0].Arguments["height"]).Value);
        Assert.Equal(new NumberValue(10, Dimension.Length), ((Literal)w.State.Graph.Nodes[0].Blocks[0].Nodes[0].Arguments["height"]).Value);
    }

    [Fact]
    public async Task The_csharp_names_a_repeat_after_its_object_and_gives_the_graphs_result()
    {
        var (w, tools) = await BaseAndLid();
        await tools.Add("op.join", Args(("target", "@base.body"), ("tool", "@lid.body")), cancellationToken: Token);
        var code = CSharpExport.Export(w.State.Graph);
        Assert.Contains("Part body = new Box(40.0, 40.0, 10.0, align: new Alignment(Align.Center, Align.Center, Align.Minimum));", code);
        Assert.Contains("Part lidBody = new Box(20.0, 20.0, 10.0, align: new Alignment(Align.Center, Align.Center, Align.Minimum));", code);
    }

    [Fact]
    public void Naming_a_node_to_refer_to_it_counts_only_the_names_where_it_lives()
    {
        var registry = Kerf.Swarf.Core.Operations.Registry.Default;
        var s = Commands.AddNode(AppState.Empty, registry, "part.box");
        s = Commands.Rename(s, s.Graph.Nodes[0].Id, "box1");
        s = Commands.AddNode(s with { Selected = null }, registry, "value.group");
        var obj = s.Graph.Nodes[1].Id;
        s = Commands.AddInto(s, registry, "part.box", obj, "nodes");
        var inner = s.Selected!.Value;
        Assert.Equal("box1", s.Graph.EnsureNamed(inner, "box")[inner].Name); // the top's box1 is elsewhere
    }

    [Fact]
    public async Task Renaming_a_node_inside_a_group_rewrites_the_paths_outside_that_name_it_and_clearing_it_is_refused()
    {
        var (w, tools) = await BaseAndLid();
        await tools.Add("op.move", Args(("shape", "@lid.body"), ("by", "(0, 0, 10)")), name: "raised", cancellationToken: Token);
        var named = await tools.Name("lid.body", "cap", Token);
        Assert.Contains("No errors or warnings", named);
        Assert.Contains("lid.cap", await tools.Show(Token));
        Assert.DoesNotContain("lid.body", await tools.Show(Token));
        Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id));

        var cleared = await Assert.ThrowsAsync<AssistException>(() => tools.Name("lid.cap", null, Token));
        Assert.Contains("\"cap\" can't be taken away: raised reaches this node by its name, as lid.cap.", cleared.Message);
    }

    [Fact]
    public async Task The_tools_rename_marks_the_node_renamed_and_not_the_makers_nodes_whose_paths_follow()
    {
        var (w, tools) = await BaseAndLid();
        await tools.Add("op.move", Args(("shape", "@lid.body"), ("by", "(0, 0, 10)")), name: "raised", cancellationToken: Token);
        w.Apply(s => s with { Graph = Marks.Set(s.Graph, Marks.Marked(s.Graph), byAssistant: false) }); // the maker looked it all over
        await tools.Name("lid.body", "cap", Token);
        var graph = w.State.Graph;
        Assert.True(graph.EveryNode().Single(n => n.Name == "cap").ByAssistant);
        Assert.False(graph.EveryNode().Single(n => n.Name == "raised").ByAssistant);
    }

    [Fact]
    public async Task A_rename_that_a_functions_body_may_still_need_says_so_in_the_reply()
    {
        // lift moves the node called body of the group it is given: a rename of the lid's body can't rewrite that.
        var (w, tools) = await BaseAndLid();
        var lid = w.State.Graph.Nodes[1];
        var body = Node.Create("op.move", 1, ("shape", new PathReference(new Input("part"), Schematiq.Collections.SchematiqList.Create<PathStep>(new NameStep("body")))),
                               ("by", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 1)));
        var function = new Function("fn.lift", "lift", Schematiq.Collections.SchematiqList.Create(new FunctionInput("part", ValueKind.Group)),
                                    Schematiq.Collections.SchematiqList.Create(body));
        w.Apply(s => Commands.Edit(s, s.Graph.Append(Node.Create("fn.lift", 1, ("part", new NodeReference(lid.Id))).WithName("lifted")) with
        {
            Functions = Schematiq.Collections.SchematiqList.Create(function),
        }));
        var named = await tools.Name("lid.body", "cap", Token);
        Assert.Contains("1 input still says body where Swarf can't follow it to cap", named);
        Assert.Contains("rename it back to body", named);
    }
}
