using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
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

    [Fact]
    public async Task A_loft_follows_rails_and_a_centreline_and_goes_round_a_ring_as_the_skill_says()
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Rectangle", Args(("width", "20 mm"), ("height", "20 mm")), name: "square", cancellationToken: Token);
        await tools.Add("value.list", name: "through", cancellationToken: Token);
        await tools.Add("sketch.place", Args(("sketch", "@square"), ("plane", "XY")), into: "through.items", cancellationToken: Token);
        await tools.Add("sketch.place", Args(("sketch", "@square"), ("plane", "XY + 30 mm")), into: "through.items", cancellationToken: Token);
        await tools.Add("curve.spline", Args(("points", "[(10 mm, 10 mm, 0 mm), (14 mm, 14 mm, 15 mm), (10 mm, 10 mm, 30 mm)]")), name: "a", cancellationToken: Token);
        await tools.Add("curve.spline", Args(("points", "[(-10 mm, -10 mm, 0 mm), (-14 mm, -14 mm, 15 mm), (-10 mm, -10 mm, 30 mm)]")), name: "b", cancellationToken: Token);
        await tools.Add("curve.line", Args(("start", "(0 mm, 0 mm, 0 mm)"), ("end", "(0 mm, 0 mm, 30 mm)")), name: "path", cancellationToken: Token);
        var reply = await tools.Add("op.loft", Args(("sections", "@through"), ("follow", "Rails"), ("rails", "[@a, @b]"), ("result", "New solid")), name: "hull", cancellationToken: Token);
        var hull = w.State.Graph.Nodes.Single(n => n.Name == "hull").Id;
        Assert.True(w.State.ResultOf(hull) is PartValue, reply + (w.State.ResultOf(hull) as ErrorValue)?.Message);
        var said = await tools.Describe("hull", Token);
        Assert.Contains("rails = [@a, @b]", said, StringComparison.Ordinal);
        Assert.Contains("centreline: not used, as follow isn't A centreline, Rails and a centreline", said, StringComparison.Ordinal);
        // What it did (step 12d), as the inspector says it.
        Assert.Contains("  Twist: none.", said, StringComparison.Ordinal);
        Assert.Contains("  Rails: its sides run along all 2, within 0.001 mm.", said, StringComparison.Ordinal);
        Assert.Contains("  Bulge: about ", said, StringComparison.Ordinal);

        await tools.Set("hull", Args(("follow", "Rails and a centreline"), ("centreline", "@path")), Token);
        Assert.IsType<PartValue>(w.State.ResultOf(hull));
        await tools.Set("hull", Args(("follow", "A centreline")), Token);
        Assert.IsType<PartValue>(w.State.ResultOf(hull));

        await tools.Set("hull", Args(("ends", "Joined in a ring")), Token);
        Assert.Equal("swarf.loft-ring", Assert.IsType<ErrorValue>(w.State.ResultOf(hull)).Code);
        said = await tools.Describe("hull", Token);
        Assert.Contains("follow: not used, as ends isn't Open", said, StringComparison.Ordinal);
        Assert.Contains("start: not used, as ends isn't Open", said, StringComparison.Ordinal);
    }

    // An operation that runs out of time as a loft can, in Kerf's words, or as an Extrude to the next face can, in Swarf's, until it is quiet (a maker's least limit is 20 seconds).
    private static Registry Hurried(Func<bool> quiet, bool extrude) => new(BuiltIn.All.Append(new Operation
    {
        Id = "test.hurried", DisplayName = "Hurried", Category = "Test", NameStem = "hurried",
        Parameters = [new Parameter("tag", "Tag", ValueKind.Number) { Default = new NumberValue(1, Dimension.None) }],
        Output = ValueKind.Number, Chain = Chain.None, Export = e => e["tag"],
        Evaluate = i => quiet() ? i["tag"] : extrude ? ErrorValue.Of(new Core.Refused(FeatureDepth.NextOutOfTime, "Swarf ran out of time.") { RanOutOfTime = true })
            : ErrorValue.From(Kerf.Diagnostic.Error(new Kerf.DiagnosticCode("modeling.loft-not-proved"), "Kerf's words.").WithValue("time-limit", 20)),
    }));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_ran_out_of_time_says_how_to_try_again_by_what_the_reader_can_do(bool extrude)
    {
        // A file is worked out afresh at each call, so asking again is trying again: never a button that isn't there.
        var quiet = false;
        var registry = Hurried(() => quiet, extrude);
        var file = new FileWorkspace(Graph.Empty, registry: registry);
        var tools = new AssistantTools(file);
        await tools.Add("test.hurried", name: "slow", cancellationToken: Token);
        foreach (var said in new[] { await tools.Describe("slow", Token), await tools.Check(Token) })
        {
            Assert.Contains("To try the same again: ask again", said, StringComparison.Ordinal);
            Assert.DoesNotContain("inspector", said, StringComparison.Ordinal);
        }

        var graph = file.State.Graph;
        quiet = true;
        Assert.DoesNotContain("ERROR", await new AssistantTools(new FileWorkspace(graph, registry: registry)).Check(Token), StringComparison.Ordinal);

        // In the graph open in the app the last try is remembered: two edits try it again, as it says.
        quiet = false;
        var store = new AppStore(a => a(), registry, new Evaluator(registry));
        store.Dispatch(s => Commands.Opened(graph, "Untitled.swarf"));
        tools = new AssistantTools(new FollowingWorkspace(new StoreWorkspace(store, a => a())));
        Assert.Contains("set one of its inputs in use to something else, then back", await tools.Describe("slow", Token), StringComparison.Ordinal);
        Assert.Contains("set one of its inputs in use to something else, then back", await tools.Check(Token), StringComparison.Ordinal);
        await tools.Set("slow", Args(("tag", "2")), Token);
        quiet = true;
        await tools.Set("slow", Args(("tag", "1")), Token);
        Assert.DoesNotContain("ERROR", await tools.Check(Token), StringComparison.Ordinal);
    }
}
