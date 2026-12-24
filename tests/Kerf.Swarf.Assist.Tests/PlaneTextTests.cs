using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// Planes and axes in the tools' text (D10, D19 of docs/format-4.md): what the tools print of a plane or an axis, they
/// read back to the same argument, for every standard plane and axis, distances positive, negative and worked out, other
/// units, nodes, selectors, an axis moved through a point, and in an inch document.
/// </summary>
public sealed class PlaneTextTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    // A block, a wall thickness, a bore, a work plane and a pivot, then a Split and a Rotate whose plane and axis are set.
    private static async Task<(FileWorkspace Workspace, AssistantTools Tools)> Scene(NumberUnit unit)
    {
        var w = new FileWorkspace(Graph.Empty with { Settings = new Settings(unit) });
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "30 mm"), ("width", "20 mm"), ("height", "10 mm")), name: "block", cancellationToken: Token);
        await tools.Add("value.number", Args(("value", "2 mm")), name: "wall", cancellationToken: Token);
        await tools.Add("part.cylinder", Args(("diameter", "4 mm"), ("height", "10 mm")), name: "bore", cancellationToken: Token);
        await tools.Add("plane.offset", Args(("plane", "XY"), ("distance", "3 mm")), name: "work", cancellationToken: Token);
        await tools.Add("axis.through", Args(("axis", "Z"), ("point", "(10 mm, 0 mm, 0 mm)")), name: "pivot", cancellationToken: Token);
        await tools.Add("op.split", Args(("shape", "@block")), name: "halved", cancellationToken: Token);
        await tools.Add("op.rotate", Args(("shape", "@block")), name: "turned", cancellationToken: Token);
        return (w, tools);
    }

    private static Argument Stored(FileWorkspace w, string node, string parameter) =>
        w.State.Graph.Nodes.First(n => n.Name == node).Arguments[parameter];

    // What the tools' description of the node says the parameter is given.
    private static async Task<string> Printed(AssistantTools tools, string node, string parameter)
    {
        var line = (await tools.Describe(node, Token)).Split('\n').First(l => l.TrimStart().StartsWith($"{parameter} = ", StringComparison.Ordinal));
        var given = line.TrimStart()[$"{parameter} = ".Length..];
        return given[..given.IndexOf("   (", StringComparison.Ordinal)];
    }

    private static async Task RoundTrip(FileWorkspace w, AssistantTools tools, string node, string parameter, string typed, string? expected)
    {
        await tools.Set(node, Args((parameter, typed)), Token);
        var first = Stored(w, node, parameter);
        var printed = await Printed(tools, node, parameter);
        if (expected is not null)
        {
            Assert.Equal(expected, printed);
        }

        await tools.Set(node, Args((parameter, printed)), Token);
        Assert.True(Literals.Same(first, Stored(w, node, parameter)), $"\"{typed}\" printed as \"{printed}\", which read back as another argument.");
        Assert.Equal(printed, await Printed(tools, node, parameter));
    }

    [Theory]
    [InlineData("XY", "XY")]
    [InlineData("XZ", "XZ")]
    [InlineData("YZ", "YZ")]
    [InlineData("xy", "XY")]
    [InlineData("XY + 5 mm", "XY + 5 mm")]
    [InlineData("XZ - 2 mm", "XZ - 2 mm")]
    [InlineData("YZ + 1.5 in", "YZ + 1.5 in")]
    [InlineData("XY + 2 cm", "XY + 2 cm")]
    [InlineData("XY − 4 mm", "XY - 4 mm")]
    [InlineData("XY - (1 mm + 2 mm)", null)]
    [InlineData("XY + (2 * 3 mm - 1 mm)", null)]
    [InlineData("XY + wall", null)]
    [InlineData("XY - (wall / 2)", null)]
    [InlineData("@work", "work")]
    [InlineData("@work + 3 mm", "work + 3 mm")]
    [InlineData("faces(@block: .GroupBy(Axis.X).Last())", "faces(@block: .GroupBy(Axis.X).Last())")]
    [InlineData("faces(@block: .GroupBy(Axis.Z).Last()) + 2 mm", "faces(@block: .GroupBy(Axis.Z).Last()) + 2 mm")]
    [InlineData("faces(@block: .GroupBy(Axis.Z).Last()) - (wall + 1 mm)", null)]
    public async Task A_plane_the_tools_print_reads_back_as_the_same_plane(string typed, string? printed)
    {
        var (w, tools) = await Scene(NumberUnit.Millimetre);
        await RoundTrip(w, tools, "halved", "plane", typed, printed);
    }

    [Theory]
    [InlineData("+X", "plus-x")]
    [InlineData("-X", "minus-x")]
    [InlineData("−X", "minus-x")]
    [InlineData("minus-x", "minus-x")]
    [InlineData("towards -X", "minus-x")]
    [InlineData("towards minus-x", "minus-x")]
    [InlineData("towards +X", "plus-x")]
    public async Task A_way_is_read_however_it_is_said_wherever_one_goes(string said, string way)
    {
        const string level = "edges(@block: .ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last())";
        var (w, tools) = await Scene(NumberUnit.Millimetre);
        await tools.Add("axis.of-edge", Args(("edge", level), ("points", said)), name: "hinge", cancellationToken: Token);
        Assert.Equal(way, AxisWays.KeyOf(Stored(w, "hinge", "points")));
        await tools.Set("turned", Args(("axis", $"{level} {(said.StartsWith("towards", StringComparison.Ordinal) ? said : "towards " + said)}")), Token);
        Assert.Equal(way, AxisWays.KeyOf(AxisWays.Taken(Stored(w, "turned", "axis"))!.Value.Points));
    }

    [Fact]
    public async Task A_new_edge_or_face_is_given_a_way_of_its_own_unless_the_call_says_one()
    {
        const string level = "edges(@block: .ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last())", upright = "edges(@block: .ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last())";
        var (w, tools) = await Scene(NumberUnit.Millimetre);
        string? Way(string node, string points = "points") => AxisWays.KeyOf(w.State.Graph.Nodes.First(n => n.Name == node).Arguments.GetValueOrDefault(points));
        await tools.Add("axis.of-edge", Args(("edge", level), ("points", "-X")), name: "hinge", cancellationToken: Token);
        await tools.Set("hinge", Args(("edge", level)), Token);
        Assert.Equal("minus-x", Way("hinge")); // the same edge
        await tools.Set("hinge", Args(("edge", upright)), Token);
        Assert.Equal("plus-z", Way("hinge"));
        await tools.Set("hinge", Args(("points", "minus-x"), ("edge", level)), Token); // whichever comes first
        Assert.Equal("minus-x", Way("hinge"));

        await tools.Add("part.cylinder", Args(("diameter", "3 mm"), ("height", "40 mm")), name: "pin", cancellationToken: Token);
        await tools.Add("op.rotate", Args(("shape", "@pin"), ("axis", "Y"), ("angle", "90")), name: "lying", cancellationToken: Token);
        await tools.Add("op.place-against", Args(("face", "faces(@pin: .Where(GeomType.Cylinder))"), ("against", "faces(@bore: .Where(GeomType.Cylinder))"), ("how", "axes")), name: "fit", cancellationToken: Token);
        await tools.Set("fit", Args(("face-points", "-Z"), ("against-points", "-Z")), Token);
        await tools.Set("fit", Args(("face", "faces(@lying: .Where(GeomType.Cylinder))")), Token);
        Assert.Equal(("plus-x", "minus-z"), (Way("fit", "face-points"), Way("fit", "against-points")));
    }

    [Fact]
    public async Task The_same_bare_edge_given_again_to_an_axis_with_no_way_is_given_one()
    {
        const string level = "edges(@block: .ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last())";
        var (from, made) = await Scene(NumberUnit.Millimetre);
        await made.Set("turned", Args(("axis", level)), Token);
        var turned = from.State.Graph.Nodes.First(n => n.Name == "turned");
        var bare = AxisWays.Taken(turned.Arguments["axis"])!.Value.From;
        var w = new FileWorkspace(from.State.Graph.Replace(turned.WithArgument("axis", bare)));
        var tools = new AssistantTools(w);
        await tools.Set("turned", Args(("axis", level)), Token);
        Assert.Equal("plus-x", AxisWays.KeyOf(AxisWays.Taken(Stored(w, "turned", "axis"))?.Points));
    }

    [Theory]
    [InlineData("X", "X")]
    [InlineData("Y", "Y")]
    [InlineData("Z", "Z")]
    [InlineData("@pivot", "pivot")]
    [InlineData("edges(@block: .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last())", "edges(@block: .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()) towards +Y")]
    [InlineData("edges(@block: .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()) towards -Y", "edges(@block: .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()) towards −Y")]
    [InlineData("faces(@bore: .Where(GeomType.Cylinder))", "faces(@bore: .Where(GeomType.Cylinder)) towards +Z")]
    [InlineData("Z through (10 mm, 0 mm, 0 mm)", "Z through (10 mm, 0 mm, 0 mm)")]
    [InlineData("Z through (5, 0, 0) mm", "Z through (5 mm, 0 mm, 0 mm)")] // as an axis's result reads
    [InlineData("X through (0 mm, 5 mm, 1 in)", "X through (0 mm, 5 mm, 1 in)")]
    [InlineData("@pivot through (0 mm, wall, 0 mm)", null)]
    [InlineData("faces(@bore: .Where(GeomType.Cylinder)) towards −Z through (3 mm, 4 mm, 0 mm)", null)]
    public async Task An_axis_the_tools_print_reads_back_as_the_same_axis(string typed, string? printed)
    {
        var (w, tools) = await Scene(NumberUnit.Millimetre);
        await RoundTrip(w, tools, "turned", "axis", typed, printed);
    }

    [Theory]
    [InlineData("halved", "plane", "XY + 1 in", "XY + 1 in")]
    [InlineData("halved", "plane", "XY + 2 mm", "XY + 2 mm")]
    [InlineData("halved", "plane", "XZ - 0.5 in", "XZ - 0.5 in")]
    [InlineData("halved", "plane", "XY + (1 in + 2 mm)", null)]
    [InlineData("turned", "axis", "Z through (1 in, 0 in, 0 in)", "Z through (1 in, 0 in, 0 in)")]
    [InlineData("turned", "axis", "Z", "Z")]
    public async Task In_an_inch_document_too(string node, string parameter, string typed, string? printed)
    {
        var (w, tools) = await Scene(NumberUnit.Inch);
        await RoundTrip(w, tools, node, parameter, typed, printed);
    }

    [Fact]
    public async Task What_an_axis_node_shows_reads_back_as_the_same_axis()
    {
        // The pivot's result reads "Z through (10, 0, 0) mm"; written where an axis goes, it is that axis again.
        var (w, tools) = await Scene(NumberUnit.Millimetre);
        var pivot = w.State.Graph.Nodes.First(n => n.Name == "pivot").Id;
        var shown = Assert.IsType<AxisValue>(w.ResultOf(pivot));
        Assert.Equal("Z through (10, 0, 0) mm", shown.Summary);
        await tools.Set("turned", Args(("axis", shown.Summary)), Token);
        var turned = w.State.Graph.Nodes.First(n => n.Name == "turned").Id;
        await tools.Describe("turned", Token); // settles
        var rotated = Assert.IsType<PartValue>(w.ResultOf(turned));
        await tools.Set("turned", Args(("axis", "@pivot")), Token);
        await tools.Describe("turned", Token);
        Assert.Equal(rotated.Part.Bounds().Value, Assert.IsType<PartValue>(w.ResultOf(turned)).Part.Bounds().Value);
    }

    [Fact]
    public async Task A_reversed_axis_is_refused_saying_to_give_a_negative_angle()
    {
        var (_, tools) = await Scene(NumberUnit.Millimetre);
        var e = await Assert.ThrowsAsync<AssistException>(() => tools.Set("turned", Args(("axis", "-Z")), Token));
        Assert.Contains("give a negative angle", e.Message);
    }
}
