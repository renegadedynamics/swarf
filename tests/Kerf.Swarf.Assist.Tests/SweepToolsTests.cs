using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>A sweep's sections, rail and report by the assistants' tools (step 15 of docs/kerf-features.md), given as the skill
/// says to; the command line's describe is the same words.</summary>
public sealed class SweepToolsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    [Fact]
    public async Task A_sweep_takes_sections_and_a_rail_says_what_it_did_and_gives_them_up_again()
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("curve.line", Args(("start", "(0, 0, 0)"), ("end", "(0, 0, 30)")), name: "path", cancellationToken: Token);
        await tools.Add("curve.helix", Args(("pitch", "120 mm"), ("height", "30 mm"), ("diameter", "20 mm")), name: "beside", cancellationToken: Token);
        await tools.Add("Rectangle", Args(("width", "6 mm"), ("height", "4 mm")), name: "bar", cancellationToken: Token);
        await tools.Add("value.list", name: "through", cancellationToken: Token);
        await tools.Add("Rectangle", Args(("width", "3 mm"), ("height", "2 mm")), into: "through.items", cancellationToken: Token);
        var reply = await tools.Add("op.sweep", Args(("path", "@path"), ("sketch", "@bar"), ("sections", "@through"), ("rail", "@beside")), name: "twisted", cancellationToken: Token);
        Value? Now() => w.State.ResultOf(w.State.Graph.Nodes.Single(n => n.Name == "twisted").Id);
        Assert.True(Now() is PartValue, reply + (Now() as ErrorValue)?.Message);

        var said = await tools.Describe("twisted", Token);
        Assert.Contains("  Turn: as much as 90° about the path.", said, StringComparison.Ordinal);
        Assert.Contains("  Sections: 2, at 0 mm, 30 mm along the path.", said, StringComparison.Ordinal);
        Assert.Contains("  Rail: 10 mm from the path all the way.", said, StringComparison.Ordinal);
        Assert.Contains("may be left out, or given \"default\" to take it away", tools.Operations("sweep"), StringComparison.Ordinal);

        await tools.Set("twisted", Args(("rail", "default"), ("sections", "default")), Token);
        Assert.Contains("720 mm³", Assert.IsType<PartValue>(Now()).Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("  Turn:", await tools.Describe("twisted", Token), StringComparison.Ordinal);
    }
}
