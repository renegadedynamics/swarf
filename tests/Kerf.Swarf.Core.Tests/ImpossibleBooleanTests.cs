using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

using Booleans = Kerf.Swarf.Core.Operations.Booleans;

/// <summary>A join, a cut or an intersection whose size can't be right is refused, by the node and by the exported code alike (C37; Kerf #242).</summary>
public sealed class ImpossibleBooleanTests
{
    private static Part Block(double size, double x = 0) => (Part)(Placement.Translation(x, 0, 0) * new Box(size, size, size));

    private static Booleans.Finding? Judged(string id, Part before, Part tool, Part after) => Booleans.Impossible(id, before, tool, after, "tool", "target");

    // What Kerf might give, judged by itself: these stay whatever Kerf mends.
    [Fact]
    public void A_result_of_a_size_it_cant_have_is_refused()
    {
        var (target, tool) = (Block(10), Block(4, 5)); // half in: they share 32 of the tool's 64
        Assert.Null(Judged("op.join", target, tool, (Part)(target + tool)));
        Assert.Null(Judged("op.cut", target, tool, (Part)(target - tool)));
        Assert.Null(Judged("op.intersect", target, tool, (Part)(target & tool)));

        // The tool alone; more than both; a cut that adds; a cut that takes more than the tool; more in common than the tool.
        Assert.Equal(Booleans.Wrong, Judged("op.join", target, tool, tool)?.Code);
        Assert.Equal(Booleans.Wrong, Judged("op.join", target, tool, Block(11))?.Code);
        Assert.Equal(Booleans.Wrong, Judged("op.cut", target, tool, Block(10.1))?.Code);
        Assert.Equal(Booleans.Wrong, Judged("op.cut", target, tool, Block(9))?.Code);
        Assert.Equal(Booleans.Wrong, Judged("op.intersect", target, tool, Block(5))?.Code);

        // The whole tool taken, though half of it is outside; and the target alone, as if the tool lay in it.
        var whole = (Part)(target - Block(4));
        Assert.Equal(Booleans.Wrong, Judged("op.cut", target, tool, whole)?.Code);
        Assert.Equal(Booleans.Wrong, Judged("op.intersect", target, tool, Block(4))?.Code);
        Assert.Equal(Booleans.Wrong, Judged("op.join", target, tool, target)?.Code);
    }

    [Fact]
    public void A_tool_wholly_inside_or_just_flush_or_holding_the_target_is_not()
    {
        var target = Block(10);
        foreach (var tool in new[] { Block(4), Block(4, 3), Block(12), Block(4, 20), Block(10), (Part)(Placement.Translation(1, 0, 0) * new Sphere(4)) })
        {
            Assert.Null(Judged("op.join", target, tool, (Part)(target + tool)));
            if (target.Subtract(tool).Value is var cut && !Booleans.IsEmpty(cut))
            {
                Assert.Null(Judged("op.cut", target, tool, cut));
            }

            if (target.Intersect(tool).Value is var common && !Booleans.IsEmpty(common))
            {
                Assert.Null(Judged("op.intersect", target, tool, common));
            }
        }
    }

    // Kerf #242: when it is mended this gives the right figure instead, and KerfStillTests says so.
    [Fact]
    public async Task A_ball_sunk_in_a_bar_is_refused_where_Kerf_takes_it_whole()
    {
        var bar = Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(20)), ("align", Choice("centre")));
        var ball = Node("part.sphere", ("diameter", Mm(8)));
        var moved = Node("op.move", ("shape", Ref(ball)), ("by", Vector(-4.9, 0, 0)));
        foreach (var id in new[] { "op.cut", "op.intersect" })
        {
            var made = Node(id, ("target", Ref(bar)), ("tool", Ref(moved)));
            var value = (await new Evaluator().Evaluate(Linked(bar, ball, moved, made), TestContext.Current.CancellationToken))[made.Id];
            var error = Assert.IsType<ErrorValue>(value);
            Assert.Equal(Booleans.Wrong, error.Code);
            TestContext.Current.TestOutputHelper?.WriteLine($"{error.Message} | {error.Try}");
        }

        // As the exported code runs them.
        var (post, sunk) = ((Part)new Cylinder(5, 20), (Part)(Placement.Translation(-4.9, 0, 0) * new Sphere(4)));
        Assert.Equal(Booleans.Wrong, Assert.Throws<Refused>(() => Booleans.Cut(post, sunk)).Code);
        Assert.Equal(Booleans.Wrong, Assert.Throws<Refused>(() => Booleans.Intersect(post, sunk)).Code);
        Assert.Equal(Booleans.Wrong, Assert.Throws<Refused>(() => Booleans.CutEach(post, [sunk])).Code);
    }
}
