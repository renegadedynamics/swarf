using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>A loft's ends by the assistants' tools (step 12a of docs/kerf-features.md), given as the skill says to.</summary>
public sealed class LoftToolsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    [Fact]
    public async Task A_loft_carries_on_a_box_and_closes_to_a_point_as_the_skill_says()
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "20 mm"), ("width", "20 mm"), ("height", "10 mm")), name: "box", cancellationToken: Token);
        await tools.Add("Rectangle", Args(("width", "20 mm"), ("height", "20 mm")), name: "square", cancellationToken: Token);
        await tools.Add("value.list", name: "through", cancellationToken: Token);
        await tools.Add("sketch.place", Args(("sketch", "@square"), ("plane", "XY + 10 mm")), into: "through.items", cancellationToken: Token);
        await tools.Add("value.vector", Args(("x", "0 mm"), ("y", "0 mm"), ("z", "30 mm")), into: "through.items", cancellationToken: Token);
        var reply = await tools.Add("op.loft", Args(("sections", "@through"), ("between", "Don't bulge"), ("start", "Carry on faces"),
            ("start-faces", "faces(@box: .GroupBy(Axis.Z)[1])"), ("start-weight", "0.5"), ("result", "Join"), ("target", "@box")), name: "spire", cancellationToken: Token);
        var spire = w.State.Graph.Nodes.Single(n => n.Name == "spire");
        var value = w.State.ResultOf(spire.Id);
        Assert.True(value is PartValue, reply + (value as ErrorValue)?.Message);

        var said = await tools.Describe("spire", Token);
        Assert.Contains("start-faces = faces(@box: .GroupBy(Axis.Z)[1])", said, StringComparison.Ordinal);
        Assert.Contains("try-for: not used, as start isn't Carry on faces, curvature too and end isn't Carry on faces, curvature too", said, StringComparison.Ordinal);
        Assert.Contains("start carry on faces", await tools.Show(Token), StringComparison.Ordinal);

        var listed = tools.Operations("loft");
        Assert.Contains("only when start is not Free", listed, StringComparison.Ordinal);
        Assert.Contains("may be left out (not given: 1,", listed, StringComparison.Ordinal);
        await tools.Set("spire", Args(("end", "Square to the section")), Token);
        Assert.IsType<PartValue>(w.State.ResultOf(spire.Id));

        // Straight keeps the Start it had and uses none of it: what goes unused goes unused for being Straight.
        await tools.Set("spire", Args(("start", "Square to the section"), ("between", "Straight")), Token);
        said = await tools.Describe("spire", Token);
        foreach (var unused in new[] { "start", "start-taper", "start-faces", "start-weight", "try-for" })
        {
            Assert.Contains($"  {unused}: not used, as between isn't Smooth, Don't bulge{Environment.NewLine}", said, StringComparison.Ordinal);
        }
    }
}
