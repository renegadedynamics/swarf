using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Tests;

/// <summary>The selection following the assistant's edits while it works, and where it's left when it has finished.</summary>
public sealed class FollowingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    // Three boxes, a, b and c, with the given one selected.
    private static async Task<FileWorkspace> Boxes(string? selected)
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        foreach (var name in new[] { "a", "b", "c" })
        {
            await tools.Add("Box", Args(("length", "10 mm")), name: name, cancellationToken: Token);
        }

        w.Apply(s => Commands.Select(s, selected is null ? null : Node(s, selected)));
        return w;
    }

    private static NodeId Node(AppState s, string name) => s.Graph.Nodes.Single(r => r.Name == name).Id;

    private static string? Selected(IWorkspace w) => w.State.SelectedNode?.Name;

    [Fact]
    public async Task Each_edit_selects_the_node_it_changed()
    {
        var w = await Boxes("a");
        var following = new FollowingWorkspace(w);
        var tools = new AssistantTools(following);
        await tools.Add("Box", Args(("length", "20 mm")), name: "d", cancellationToken: Token);
        Assert.Equal("d", Selected(w));
        await tools.Set("b", Args(("length", "30 mm")), Token);
        Assert.Equal("b", Selected(w));
    }

    [Fact]
    public async Task Changes_only_above_the_selection_go_back_to_it()
    {
        var w = await Boxes("c");
        var following = new FollowingWorkspace(w);
        var tools = new AssistantTools(following);
        await tools.Set("a", Args(("length", "30 mm")), Token);
        await tools.Set("b", Args(("length", "30 mm")), Token);
        Assert.Equal("b", Selected(w));
        following.Finish();
        Assert.Equal("c", Selected(w));
    }

    [Fact]
    public async Task A_change_below_the_selection_leaves_the_furthest_down_selected()
    {
        var w = await Boxes("b");
        var following = new FollowingWorkspace(w);
        var tools = new AssistantTools(following);
        await tools.Set("c", Args(("length", "30 mm")), Token);
        await tools.Set("a", Args(("length", "30 mm")), Token); // the last change, but above
        following.Finish();
        Assert.Equal("c", Selected(w));
    }

    [Fact]
    public async Task With_nothing_selected_the_furthest_down_change_is_selected()
    {
        var w = await Boxes(null);
        var following = new FollowingWorkspace(w);
        await new AssistantTools(following).Set("b", Args(("length", "30 mm")), Token);
        following.Finish();
        Assert.Equal("b", Selected(w));
    }

    [Fact]
    public async Task No_change_leaves_the_selection_as_it_was()
    {
        var w = await Boxes("b");
        var following = new FollowingWorkspace(w);
        await new AssistantTools(following).Show(Token);
        following.Finish();
        Assert.Equal("b", Selected(w));
    }

    [Fact]
    public async Task Once_the_maker_selects_something_it_stops_following()
    {
        var w = await Boxes("a");
        var following = new FollowingWorkspace(w);
        var tools = new AssistantTools(following);
        await tools.Set("b", Args(("length", "30 mm")), Token);
        w.Apply(s => Commands.Select(s, Node(s, "a"))); // the maker, meanwhile
        await tools.Set("c", Args(("length", "30 mm")), Token);
        following.Finish();
        Assert.Equal("a", Selected(w));
    }
}
