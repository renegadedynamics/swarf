using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// How far a path pattern's doubt about its start reaches (<c>swarf.path-start-unclear</c>): a closed path starts at its
/// point nearest the solid, so a solid about as near two places may swing every copy round the path as it moves. Within a
/// hundredth of the path's length, unless the solid is plainly nearer one (the farther half as far again as the nearer),
/// it is said; it once reached only a micron either side of an exact tie. Tried on a plate's top loop at three sizes: 40
/// by 20 (120 round), one 2 mm round and one 2 m round, the same shape, a small cube above the loop.
/// </summary>
public sealed class PathStartReachTests
{
    // A plate 40s by 20s by 4s, centred, and a cube of side s at (0, y, 3s): four copies round the plate's top loop.
    private static async Task<Value> OnPlate(double s, double y, bool reverse = false)
    {
        var plate = Box(40 * s, 20 * s, 4 * s);
        var cube = Box(s, s, s);
        var moved = Node("op.move", ("shape", Ref(cube)), ("by", Vector(0, y, 3 * s)));
        var along = Node("op.pattern-path", ("shape", Ref(moved)), ("path", Select("select.edges", Ref(plate), ".GroupBy(Axis.Z).Last()")), ("count", Plain(4)),
            ("reverse", new Literal(new BooleanValue(reverse))));
        var graph = Linked(plate, cube, moved, along);
        return (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[along.Id];
    }

    [Theory]
    [InlineData(120.0)]
    [InlineData(2.0)]
    [InlineData(2000.0)]
    public async Task A_solid_half_a_hundredth_off_the_middle_line_is_said_and_one_plainly_nearer_a_side_is_not(double round)
    {
        var s = round / 120;
        // 0.5 mm off the middle on the 40 by 20 plate: 9.5 mm from the back edge and 10.5 from the front (and s up), a
        // difference of 1 against a reach of 1.2. Moved across the line, every copy swings to the other side.
        foreach (var y in new[] { 0.5 * s, -0.5 * s })
        {
            var made = await OnPlate(s, y);
            Assert.IsType<PartValue>(made);
            var said = Assert.Single(made.Warnings, w => w.Code == BuiltIn.PathStartUnclear);
            Assert.Contains($"(0, {F(-10 * s)}, {F(2 * s)}) mm", said.Message, StringComparison.Ordinal);
            Assert.Contains($"(0, {F(10 * s)}, {F(2 * s)}) mm", said.Message, StringComparison.Ordinal);
            Assert.Contains("Run the other way", said.Try, StringComparison.Ordinal);
            Assert.Contains("Move the solid nearer", said.Try, StringComparison.Ordinal);
        }

        // 2 mm off it (8 against 12, beyond the reach), and on the front edge itself: plainly nearer one side, nothing said.
        foreach (var y in new[] { 2 * s, -10 * s, -9 * s })
        {
            var made = await OnPlate(s, y);
            Assert.IsType<PartValue>(made);
            Assert.DoesNotContain(made.Warnings, w => w.Code == BuiltIn.PathStartUnclear);
        }
    }

    [Fact]
    public async Task The_exported_code_says_the_doubt_with_what_settles_it()
    {
        var plate = Box(40, 20, 4);
        var cube = Box(1, 1, 1);
        var moved = Node("op.move", ("shape", Ref(cube)), ("by", Vector(0, 0.5, 3)));
        var along = Node("op.pattern-path", ("shape", Ref(moved)), ("path", Select("select.edges", Ref(plate), ".GroupBy(Axis.Z).Last()")), ("count", Plain(4)));
        var graph = Linked(plate, cube, moved, along);
        var words = new List<IReadOnlyList<string>>();
        Assert.IsAssignableFrom<Part>(ExportSweep.Build([Export.CSharpExport.Export(graph)], null, words: words)[0]);
        var said = Assert.Single(words[0], w => w.StartsWith(BuiltIn.PathStartUnclear + ": ", StringComparison.Ordinal));
        Assert.Contains("about as near two places on the path", said, StringComparison.Ordinal);
        Assert.EndsWith(AlongAPath.Settles(closed: true), said, StringComparison.Ordinal);
    }

    // As the warning writes a figure: up to four places.
    private static string F(double x) => (Math.Round(x, 4) is var r && r == 0 ? 0 : r).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
}
