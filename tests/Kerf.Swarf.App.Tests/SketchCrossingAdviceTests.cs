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
        Assert.Contains(before.Warnings, w => w.Code == Crossings.NoFaceCode && w.Try!.Contains("Trim, X", StringComparison.Ordinal));
        Assert.Empty(before.Sketch.Faces());

        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Trim));
        foreach (var (x, y) in new[] { (-5.0, 0.0), (25.0, 0.0), (-5.0, 20.0), (25.0, 20.0), (0.0, -5.0), (0.0, 25.0), (20.0, -5.0), (20.0, 25.0) })
        {
            store.Dispatch(s => SketchCommands.Click(s, new Point2D(x, y), tolerance: 1, snapping: true, adding: false));
            await store.Settle();
        }

        var after = Assert.IsType<SketchValue>(store.State.ResultOf(node.Id));
        Assert.Equal([400.0], after.Sketch.Faces().Select(f => Math.Round(f.Area, 3)));
        Assert.DoesNotContain(after.Warnings, w => w.Code is Crossings.Code or Crossings.NoFaceCode);
    }

    private static async Task<(PumpedStore Store, NodeId Sketch)> Sketching(string drawing)
    {
        var store = new PumpedStore();
        var node = SketchNodes.Create(drawing);
        store.Dispatch(_ => Commands.Opened(Graph.Of(node), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        await store.Settle();
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Trim));
        return (store, node.Id);
    }

    private static async Task Trim(PumpedStore store, double x, double y)
    {
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Trim));
        store.Dispatch(s => SketchCommands.Click(s, new Point2D(x, y), tolerance: 0.5, snapping: true, adding: false));
        await store.Settle();
    }

    [Fact]
    public async Task A_fixed_u_trimmed_through_its_base_says_why_it_has_no_face_and_trimming_the_notch_past_the_base_closes_it()
    {
        // The U whose notch was driven through its base, every line fixed. Trimming away the base's middle leaves its new ends
        // held where they are, not joined (Trim's rule for what's fixed), lying on the notch's lines: no face, which was once
        // said nowhere.
        var (store, sketch) = await Sketching("""
            line ab (0, 0) (30, 0)
            line bc (30, 0) (30, 10)
            line cd (30, 10) (15, -5)
            line de (15, -5) (0, 10)
            line ea (0, 10) (0, 0)
            coincident ab.end bc.start
            coincident bc.end cd.start
            coincident cd.end de.start
            coincident de.end ea.start
            coincident ea.end ab.start
            fix ab
            fix bc
            fix cd
            fix de
            fix ea
            """);
        await Trim(store, 15, 0);
        var trimmed = Assert.IsType<SketchValue>(store.State.ResultOf(sketch));
        Assert.Empty(trimmed.Sketch.Faces());
        var said = Assert.Single(trimmed.Warnings, w => w.Code == Crossings.NoFaceCode);
        Assert.Contains("lies on cd at (20 mm, 0 mm), away from its ends", said.Message, StringComparison.Ordinal);
        Assert.Contains("lies on de at (10 mm, 0 mm), away from its ends", said.Message, StringComparison.Ordinal);

        // The advice followed: the notch's tip trimmed away past the base, so each end meets the next.
        await Trim(store, 17.5, -2.5);
        await Trim(store, 12.5, -2.5);
        var closed = Assert.IsType<SketchValue>(store.State.ResultOf(sketch));
        Assert.Equal([50.0, 50.0], closed.Sketch.Faces().Select(f => Math.Round(f.Area, 3)));
        Assert.DoesNotContain(closed.Warnings, w => w.Code is Crossings.Code or Crossings.NoFaceCode);
    }

    [Fact]
    public async Task A_tee_meant_to_close_trimmed_past_the_end_has_its_face()
    {
        var (store, sketch) = await Sketching("""
            line ab (-5, 0) (30, 0)
            line bc (30, 0) (30, 20)
            line cd (30, 20) (0, 20)
            line da (0, 20) (0, 0)
            coincident ab.end bc.start
            coincident bc.end cd.start
            coincident cd.end da.start
            """);
        Assert.Contains(Assert.IsType<SketchValue>(store.State.ResultOf(sketch)).Warnings, w => w.Code == Crossings.NoFaceCode);
        await Trim(store, -2.5, 0);
        var closed = Assert.IsType<SketchValue>(store.State.ResultOf(sketch));
        Assert.Single(closed.Sketch.Faces());
        Assert.DoesNotContain(closed.Warnings, w => w.Code is Crossings.Code or Crossings.NoFaceCode);
    }
}
