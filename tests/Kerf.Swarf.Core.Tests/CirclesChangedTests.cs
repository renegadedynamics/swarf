using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.BothWays;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Circles of one size, where an edit puts another in place of the one selected and the numbers agree with its having only been turned
/// about its own axis: the part's box is as it was, and the corners' mean moved as such a turn would move it. A rule that kept quiet about
/// turned cutters (C14) took each for that, so each is held here to be said.
/// </summary>
public sealed class CirclesChangedTests
{
    private static string Drawn(double length, double width, params (double X, double Y)[] circles)
    {
        var (x, y) = (length / 2, width / 2);
        FormattableString outline = $"line a ({-x}, {-y}) ({x}, {-y})\nline b ({x}, {-y}) ({x}, {y})\nline c ({x}, {y}) ({-x}, {y})\nline d ({-x}, {y}) ({-x}, {-y})\ncoincident a.end b.start\ncoincident b.end c.start\ncoincident c.end d.start\ncoincident d.end a.start\n";
        return FormattableString.Invariant(outline) + string.Join("\n", circles.Select((c, i) => FormattableString.Invariant($"circle c{i} ({c.X}, {c.Y}) 4")));
    }

    private static async Task<bool> Said(Graph graph)
    {
        var value = await Last(graph);
        Assert.False(value is ErrorValue, (value as ErrorValue)?.Message);
        return value.Warnings.Any(w => w.Code == BuiltIn.SelectionChanged);
    }

    // A row dimensioned from its first hole, its pitch made 20 from 16; and two sketches with the circles moved about.
    [Theory]
    [InlineData(120, 80, "-36 16 -20 16 -4 16 12 16", "-36 16 -16 16 4 16 24 16", "12, 16, 0")]
    [InlineData(60, 40, "-8 8 -12 0 16 8", "8 8 12 0 -16 8", "16, 8, 0")]
    [InlineData(60, 40, "4 4 -12 12", "-4 4 12 12", "4, 4, 0")]
    public async Task Another_circle_of_a_sketch_selected_is_said(double length, double width, string was, string now, string near)
    {
        static (double, double)[] At(string text) => [.. text.Split(' ').Select(t => double.Parse(t, System.Globalization.CultureInfo.InvariantCulture)).Chunk(2).Select(p => (p[0], p[1]))];
        var outline = SketchNodes.Create(Drawn(length, width, At(was)));
        var graph = await Filled(Linked(outline, Node("curve.of-edges", ("edges", Select("select.edges", Ref(outline), $".Where(GeomType.Circle).Near({near})")))));
        Assert.False(await Said(graph));
        var (moved, problem) = SketchNodes.WithText(graph[outline.Id], Drawn(length, width, At(now)));
        Assert.Null(problem);
        Assert.True(await Said(graph.Replace(moved!)));
    }

    // A plate turned half round, which puts its other hole where the one chamfered was; two pockets, unlike, keep the box and the mean.
    [Fact]
    public async Task A_part_turned_half_round_with_its_other_hole_selected_is_said()
    {
        var nodes = new List<Node> { Box(60, 40, 10) };
        void Cut(Node tool, double x, double y)
        {
            var placed = Node("op.move", ("shape", Ref(tool)), ("by", Vector(x, y, 0)));
            nodes.AddRange([tool, placed, Node("op.cut", ("target", Ref(nodes[^1])), ("tool", Ref(placed)))]);
        }

        Cut(Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(40))), 20, 0);
        Cut(Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(40))), -20, 0);
        Cut(Box(4, 4, 40), 8, 10);
        Cut(Box(9, 9, 40), -8, -10);
        var turned = Node("op.rotate", ("shape", Ref(nodes[^1])), ("axis", AxisOf("Z")), ("angle", Deg(0)));
        var rim = Select("select.edges", Ref(turned), ".Where(GeomType.Circle).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()");
        var graph = await Filled(Linked([.. nodes, turned, Node("op.chamfer", ("edges", rim), ("length", Mm(0.5)))]));
        Assert.False(await Said(graph));
        Assert.True(await Said(graph.Replace(graph[turned.Id].WithArgument("angle", Deg(180)))));
    }
}
