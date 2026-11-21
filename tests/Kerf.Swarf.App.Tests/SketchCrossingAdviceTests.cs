using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The advice for curves that cross (C20, proposed 21 November 2026), followed as a maker would in sketch mode: four lines
/// crossing like a # make no face and say so; trimming the pieces past each crossing (Trim, X) closes the square into a
/// face, and the warning goes.
/// </summary>
public sealed class SketchCrossingAdviceTests
{
    [Fact]
    public async Task Trimming_the_pieces_past_each_crossing_of_a_hash_closes_its_square_into_a_face()
    {
        var store = new PumpedStore();
        var node = SketchNodes.Create("""
            line a (-10, 0) (30, 0)
            line b (-10, 20) (30, 20)
            line c (0, -10) (0, 30)
            line d (20, -10) (20, 30)
            fix a
            fix b
            fix c
            fix d
            """);
        store.Dispatch(_ => Commands.Opened(Graph.Of(node), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        await store.Settle();
        var before = Assert.IsType<SketchValue>(store.State.ResultOf(node.Id));
        Assert.Contains(before.Warnings, w => w.Code == Crossings.Code && w.Try!.Contains("Trim, X", StringComparison.Ordinal));
        Assert.Empty(before.Sketch.Faces());

        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Trim));
        foreach (var (x, y) in new[] { (-5.0, 0.0), (25.0, 0.0), (-5.0, 20.0), (25.0, 20.0), (0.0, -5.0), (0.0, 25.0), (20.0, -5.0), (20.0, 25.0) })
        {
            store.Dispatch(s => SketchCommands.Click(s, new Point2D(x, y), tolerance: 1, snapping: true, adding: false));
            await store.Settle();
        }

        var after = Assert.IsType<SketchValue>(store.State.ResultOf(node.Id));
        Assert.Equal([400.0], after.Sketch.Faces().Select(f => Math.Round(f.Area, 3)));
        Assert.DoesNotContain(after.Warnings, w => w.Code == Crossings.Code);
    }
}
