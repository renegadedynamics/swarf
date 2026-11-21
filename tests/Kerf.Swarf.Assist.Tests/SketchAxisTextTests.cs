using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// A sketch's own axes in the tools' text (F9b of docs/format-4.md, D10, D19): <c>sketch vertical</c> and
/// <c>sketch horizontal</c>, read as the inspector says them too ("the sketch's vertical"), printed so they read back,
/// with the line each is now beside them; the Revolve's default said as one; refused, saying why, where nothing takes a
/// sketch; and what check says when the sketch crosses the axis, in the inspector's words.
/// </summary>
public sealed class SketchAxisTextTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    // A square beside its sketch's vertical, above its horizontal, x from 10 to 20 and y from 5 to 15.
    private const string Square = "line a (10, 5) (20, 5)\nline b (20, 5) (20, 15)\nline c (20, 15) (10, 15)\nline d (10, 15) (10, 5)\n" +
                                  "coincident a.end b.start\ncoincident b.end c.start\ncoincident c.end d.start\ncoincident d.end a.start";

    private static async Task<(FileWorkspace Workspace, AssistantTools Tools)> Scene(string drawing = Square)
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "30 mm"), ("width", "20 mm"), ("height", "10 mm")), name: "block", cancellationToken: Token);
        await tools.Add("sketch.drawn", Args(("drawing", drawing), ("plane", "XZ")), name: "profile", cancellationToken: Token);
        await tools.Add("op.revolve", Args(("result", "New solid")), name: "turned", cancellationToken: Token);
        return (w, tools);
    }

    private static Argument? Stored(FileWorkspace w, string node, string parameter) =>
        w.State.Graph.Nodes.First(n => n.Name == node).Arguments.GetValueOrDefault(parameter);

    private static async Task<string> Line(AssistantTools tools, string node, string parameter) =>
        (await tools.Describe(node, Token)).Split('\n').First(l => l.TrimStart().StartsWith($"{parameter} = ", StringComparison.Ordinal)).Trim();

    private static async Task<string> Printed(AssistantTools tools, string node, string parameter)
    {
        var given = (await Line(tools, node, parameter))[$"{parameter} = ".Length..];
        return given[..given.IndexOf("   (", StringComparison.Ordinal)];
    }

    [Fact]
    public async Task A_new_revolve_is_given_the_sketchs_vertical_printed_with_where_it_is_now()
    {
        var (w, tools) = await Scene();
        Assert.Same(SketchFrame.Vertical, Stored(w, "turned", "axis"));
        var line = await Line(tools, "turned", "axis");
        Assert.StartsWith("axis = sketch vertical   (now Z; ", line, StringComparison.Ordinal);
        Assert.Contains("default sketch vertical (the sketch's vertical: its plane's Y through its origin", line, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", await tools.Check(Token), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sketch horizontal", "sketch horizontal")]
    [InlineData("Sketch Vertical", "sketch vertical")]
    [InlineData("the sketch's vertical", "sketch vertical")]
    [InlineData("the sketch’s horizontal", "sketch horizontal")]
    [InlineData("Y", "Y")]
    [InlineData("Z through (0, 0, 10) mm", "Z through (0 mm, 0 mm, 10 mm)")]
    public async Task What_is_printed_reads_back_as_the_same_axis(string typed, string expected)
    {
        var (w, tools) = await Scene();
        await tools.Set("turned", Args(("axis", typed)), Token);
        var first = Stored(w, "turned", "axis");
        var printed = await Printed(tools, "turned", "axis");
        Assert.Equal(expected, printed);
        await tools.Set("turned", Args(("axis", printed)), Token);
        Assert.True(Core.Operations.Literals.Same(first, Stored(w, "turned", "axis")), $"\"{typed}\" printed as \"{printed}\", which read back as another axis.");
    }

    [Fact]
    public async Task Left_out_it_is_the_default_and_said_so()
    {
        var (w, tools) = await Scene();
        await tools.Set("turned", Args(("axis", "default")), Token);
        Assert.Null(Stored(w, "turned", "axis"));
        Assert.StartsWith("axis = not given: its default, sketch vertical   (now Z; ", await Line(tools, "turned", "axis"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Where_nothing_takes_a_sketch_it_is_refused_saying_why()
    {
        var (_, tools) = await Scene();
        await tools.Add("op.rotate", Args(("shape", "@block")), name: "spun", cancellationToken: Token);
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.Set("spun", Args(("axis", "sketch vertical")), Token));
        Assert.Contains("Axis can't be sketch vertical: only an axis of an operation that takes a sketch (op.revolve's axis)", refused.Message, StringComparison.Ordinal);
        var through = await Assert.ThrowsAsync<AssistException>(() => tools.Set("turned", Args(("axis", "sketch vertical through (1, 0, 0) mm")), Token));
        Assert.Contains("isn't moved through a point", through.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sketch_across_it_is_checked_in_the_inspectors_words()
    {
        var (_, tools) = await Scene("line a (-5, 5) (5, 5)\nline b (5, 5) (5, 15)\nline c (5, 15) (-5, 15)\nline d (-5, 15) (-5, 5)\n" +
                                     "coincident a.end b.start\ncoincident b.end c.start\ncoincident c.end d.start\ncoincident d.end a.start");
        var check = await tools.Check(Token);
        Assert.Contains("The sketch crosses the Axis, the sketch's vertical: a shape can only be turned about an axis it lies to one side of. (swarf.axis-crosses)",
            check, StringComparison.Ordinal);
        Assert.Contains("the sketch's horizontal, which lies in the sketch's plane with the sketch to one side", check, StringComparison.Ordinal);
    }

    [Fact]
    public void The_operations_list_says_the_revolves_default()
    {
        var tools = new AssistantTools(new FileWorkspace(Graph.Empty));
        Assert.Contains("default sketch vertical", tools.Operations("revolve"), StringComparison.Ordinal);
    }
}
