using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>What the graph marks as used, and as using, down to the nodes inside groups, lists and sketches (owner, 26
/// December 2026).</summary>
public sealed class NodeUsesTests
{
    private static Node Number(string name, double x) => Node.Create("value.number", 1, ("value", new Literal(new NumberValue(x, Dimension.Length)))).WithName(name);

    private static Node Group(string name, params Node[] nodes) => Node.Create(Flow.Group, 1).WithName(name).WithBlocks(Block.Of("nodes", nodes));

    private static Argument To(Node root, params string[] names) => new PathReference(new NodeReference(root.Id), [.. names.Select(n => (PathStep)new NameStep(n))]);

    // inputs holds width, a group (sizes: depth, spare) and unused; one box uses the width and the depth, the other the width.
    private static (Graph Graph, Node Inputs, Node Width, Node Sizes, Node Depth, Node Spare, Node Last, Node First, Node Second) Design()
    {
        var (width, depth, spare, last) = (Number("width", 20), Number("depth", 10), Number("spare", 5), Number("last", 1));
        var sizes = Group("sizes", depth, spare);
        var inputs = Group("inputs", width, sizes, last);
        var first = Node.Create("part.box", 1, ("length", To(inputs, "width")), ("width", To(inputs, "sizes", "depth")), ("height", Number("x", 3).Arguments["value"])).WithName("first");
        var second = Node.Create("part.box", 1, ("length", To(inputs, "width")), ("width", Number("x", 3).Arguments["value"]), ("height", Number("x", 3).Arguments["value"])).WithName("second");
        return (Graph.Of(inputs, first, second), inputs, width, sizes, depth, spare, last, first, second);
    }

    [Fact]
    public void A_path_uses_the_node_it_reaches_and_every_node_on_its_way_is_used_by_it()
    {
        var d = Design();
        var uses = new NodeUses(d.Graph);
        Assert.Equal(new HashSet<NodeId> { d.Width.Id, d.Depth.Id }, uses.Uses(d.First.Id));
        Assert.Equal(new HashSet<NodeId> { d.Width.Id }, uses.Uses(d.Second.Id));
        Assert.Equal(new HashSet<NodeId> { d.First.Id, d.Second.Id }, uses.UsedBy(d.Width.Id));
        Assert.Equal(new HashSet<NodeId> { d.First.Id }, uses.UsedBy(d.Depth.Id));
        Assert.Contains(d.First.Id, uses.UsedBy(d.Sizes.Id));
        Assert.DoesNotContain(d.Second.Id, uses.UsedBy(d.Sizes.Id));
        Assert.Contains(d.Second.Id, uses.UsedBy(d.Inputs.Id));
    }

    [Fact]
    public void A_group_used_whole_a_path_into_an_expression_and_a_lists_item_are_each_used_where_they_reach()
    {
        var (a, b) = (Number("a", 4), Number("b", 5));
        var list = Node.Create(Flow.List, 1).WithName("list").WithBlocks(Block.Of("items", a, b));
        var group = Group("group", Number("size", 2));
        var sum = Node.Create("value.number", 1, ("value", new Call("add", 1, new Dictionary<string, Argument>
        {
            ["a"] = new PathReference(new NodeReference(list.Id), [new IndexStep(0)]), ["b"] = To(group, "size"),
        }.ToSchematiqDictionary()))).WithName("sum");
        var whole = Node.Create("op.move", 1, ("shape", new NodeReference(group.Id))).WithName("whole");
        var gone = Node.Create("op.move", 1, ("shape", To(group, "nothing"))).WithName("gone");
        var uses = new NodeUses(Graph.Of(list, group, sum, whole, gone));
        Assert.Equal(new HashSet<NodeId> { a.Id, group.Block("nodes")!.Nodes[0].Id }, uses.Uses(sum.Id));
        Assert.Equal(new HashSet<NodeId> { group.Id }, uses.Uses(whole.Id));
        Assert.Equal(new HashSet<NodeId> { group.Id }, uses.Uses(gone.Id)); // as far as the path can be followed
        Assert.DoesNotContain(sum.Id, uses.UsedBy(b.Id));
    }

    [AvaloniaFact]
    public void The_graph_marks_the_children_used_while_open_and_their_group_while_folded_and_a_child_shows_what_uses_it()
    {
        var d = Design();
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        view.Store.Dispatch(_ => Commands.Opened(d.Graph, "design.swarf"));
        view.Store.Dispatch(s => Commands.Select(s with { Expanded = new HashSet<NodeId>() }, d.First.Id));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Tokens.Uses, Mark("1"));

        view.Store.Dispatch(s => Commands.Toggle(s, d.Inputs.Id));
        Dispatcher.UIThread.RunJobs();
        Assert.Null(Mark("1")); // only gone through: what it holds says which
        Assert.Equal(Tokens.Uses, Mark("1.nodes.1"));
        Assert.Equal(Tokens.Uses, Mark("1.nodes.2")); // folded, so for the depth in it
        Assert.Null(Mark("1.nodes.3"));

        view.Store.Dispatch(s => Commands.Toggle(s, d.Sizes.Id));
        Dispatcher.UIThread.RunJobs();
        Assert.Null(Mark("1.nodes.2"));
        Assert.Equal(Tokens.Uses, Mark("1.nodes.2.nodes.1"));
        Assert.Null(Mark("1.nodes.2.nodes.2"));

        Hover("1.nodes.1");
        Assert.Equal(Tokens.UsedBy, Mark("2"));
        Assert.Equal(Tokens.UsedBy, Mark("3"));
        Hover("1.nodes.2.nodes.1");
        Assert.Equal(Tokens.UsedBy, Mark("2"));
        Assert.Null(Mark("3"));
        Hover("1.nodes.2.nodes.2");
        Assert.Null(Mark("2"));
        Hover("1");
        Assert.Equal(Tokens.UsedBy, Mark("2"));
        Assert.Equal(Tokens.UsedBy, Mark("3"));
        Assert.Contains(Find("Node1.nodes.1").GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "×2");
        window.Close();

        Border Find(string name) => view.GetVisualDescendants().OfType<Border>().First(b => b.Name == name);
        object? Mark(string at) => Find("Mark" + at).Tag;
        void Hover(string at)
        {
            var row = Find("Node" + at);
            window.MouseMove(row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value);
            Dispatcher.UIThread.RunJobs();
        }
    }
}
