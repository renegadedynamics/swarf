using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// A list of points in the tools' text (step 11 of docs/kerf-features.md): <c>[(0, 0, 0), @corner, (width, 0, 5 mm)]</c>,
/// what the tools print of one read back to the same list, and what can't be one refused by its place, changing nothing.
/// </summary>
public sealed class PointListTextTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    private static async Task<(FileWorkspace Workspace, AssistantTools Tools)> Scene()
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("value.number", Args(("value", "12 mm")), name: "width", cancellationToken: Token);
        await tools.Add("Box", Args(("length", "40 mm"), ("width", "20 mm"), ("height", "10 mm")), name: "block", cancellationToken: Token);
        await tools.Add("point.along", Args(("curve", "edges(@block: .ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last())"), ("part", "1")), name: "corner", cancellationToken: Token);
        await tools.Add("curve.polyline", Args(("points", "[(0, 0, 0), (0, 0, 20)]")), name: "path", cancellationToken: Token);
        return (w, tools);
    }

    private static Argument Stored(FileWorkspace w) => w.State.Graph.EveryNode().Single(n => n.Name == "path").Arguments["points"];

    [Theory]
    [InlineData("[(0, 0, 0), (0, 0, 20)]", "[(0 mm, 0 mm, 0 mm), (0 mm, 0 mm, 20 mm)]")]
    [InlineData("[ ( 0,0,1in ) ,@corner ]", "[(0 mm, 0 mm, 1 in), @corner]")]
    [InlineData("[(width, 0, 5 mm), @corner, (max(1 mm, width), 0, -2.5)]", "[(width, 0 mm, 5 mm), @corner, (max(1 mm, width), 0 mm, -2.5 mm)]")]
    public async Task A_list_of_points_reads_back_as_it_is_printed(string typed, string printed)
    {
        var (w, tools) = await Scene();
        await tools.Set("path", Args(("points", typed)), Token);
        var first = Stored(w);
        Assert.Contains(printed, await tools.Describe("path", Token));
        Assert.Contains(printed, await tools.Show(Token));
        await tools.Set("path", Args(("points", printed)), Token);
        Assert.True(Literals.Same(first, Stored(w)));
        GraphFile.Read(GraphFile.Write(w.State.Graph));
    }

    [Theory]
    [InlineData("[(0, 0, 0), 5 mm]", "Points, item 2")]
    [InlineData("[(0, 0, 0), ]", "Points, item 2 is empty")]
    [InlineData("[(0, 0, 0), (0, 0, 20)", "no closing bracket")]
    [InlineData("(0, 0, 0)", "takes a list of points in square brackets")]
    [InlineData("[(0, 0, 0), @nowhere]", "nowhere")]
    [InlineData("[(0, 0, 0), @path]", "can't refer to @path")]
    public async Task What_is_no_list_of_points_is_refused_and_changes_nothing(string typed, string says)
    {
        var (w, tools) = await Scene();
        var before = w.State.Graph;
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.Set("path", Args(("points", typed)), Token));
        Assert.Contains(says, refused.Message);
        Assert.Same(before, w.State.Graph);
    }

    [Fact]
    public async Task A_deleted_point_is_printed_as_missing_and_kept_when_set_again()
    {
        var (w, tools) = await Scene();
        await tools.Set("path", Args(("points", "[(0, 0, 0), @corner]")), Token);
        await tools.Delete("corner", Token);
        var lost = Stored(w);
        Assert.Contains("[(0 mm, 0 mm, 0 mm), (missing: was corner)]", await tools.Describe("path", Token));
        await tools.Set("path", Args(("points", "[(0, 0, 0), (missing: was corner)]")), Token);
        Assert.True(Literals.Same(lost, Stored(w)));
    }

    [Fact]
    public async Task A_curve_is_described_by_its_ends_and_length()
    {
        var (_, tools) = await Scene();
        Assert.Contains("a curve of 1 segment, 20 mm long, from (0, 0, 0) to (0, 0, 20) mm; open.", await tools.Describe("path", Token));
    }
}
