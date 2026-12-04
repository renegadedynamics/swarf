using System.Diagnostics;
using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Sketching;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Another answer near (Kerf request 24; C20, proposed 4 December 2026): a sketch that follows its model edges is asked,
/// on the answer following ends on, whether another answer lies within the 0.01 mm following can't tell apart, and says
/// so in Swarf's words; a drag, a step on the way and a sketch that follows no model edge aren't asked.
/// </summary>
public sealed class SketchNearnessTests(ITestOutputHelper output)
{
    // The 60 × 40 plate's left edge, as stored: from (−30, −20) to (−30, 20).
    private static readonly SketchFollow.Was[] Left = [new("left", Start: new(-30, -20), End: new(-30, 20))];

    // The plate's left edge slid by dx, and a hole of radius 3 held 5 mm from it and `fromStart` from its start: two answers,
    // the hole's centre either side of the edge's start's level, 2·√(fromStart² − 25) apart.
    private static ConstrainedSketch Hole(double fromStart, double dx = 0) => new ConstrainedSketch(Kerf.Modeling.Plane.XY)
        .Line("left", new Point2D(-30 + dx, -20), new Point2D(-30 + dx, 20)).Reference("left")
        .Circle("hole", new Point2D(-25, -19.99), 3).Radius("r", "hole", 3)
        .Distance("d1", "hole.center", "left.start", fromStart).Distance("d2", "hole.center", "left", 5);

    [Fact]
    public void A_hole_whose_other_answer_is_0_006_mm_away_is_said_with_how_far_whether_the_edge_moved_or_not()
    {
        foreach (var dx in new[] { 0.0, 5.0 })
        {
            var followed = SketchFollow.Follow(Hole(5.000001, dx), Left);
            Assert.True(followed.Solved.TryGetValue(out var solution), followed.Stopped?.Words);
            var near = Assert.Single(solution.Issues, i => i.Code == SketchCodes.OtherAnswerNear);
            Assert.True(near.TryGetValue(SketchValues.Apart, out var apart));
            Assert.Equal(2 * Math.Sqrt(5.000001 * 5.000001 - 25), apart, 4);

            var notice = ConstrainedSketches.Nearness(near);
            Assert.Contains("0.006325 mm", notice.Message, StringComparison.Ordinal);
            Assert.Contains("within the 0.01 mm Swarf can tell apart", notice.Message, StringComparison.Ordinal);
            Assert.Contains("d1", notice.Message, StringComparison.Ordinal);
            Assert.NotNull(notice.Try);
        }
    }

    [Fact]
    public void A_hole_whose_other_answer_is_well_away_says_nothing()
    {
        var followed = SketchFollow.Follow(Hole(5.1), Left);
        Assert.True(followed.Solved.TryGetValue(out var solution));
        Assert.DoesNotContain(solution.Issues, i => i.Code == SketchCodes.OtherAnswerNear);
    }

    [Fact]
    public void A_drag_frame_and_a_sketch_that_follows_no_model_edge_are_not_asked()
    {
        var plain = Hole(5.000001).Solve();
        Assert.True(plain.TryGetValue(out var solution));
        Assert.DoesNotContain(solution.Issues, i => i.Code == SketchCodes.OtherAnswerNear);
        var frame = solution.Sketch.Solve(new SketchSolveOptions { Drag = [new SketchDrag("hole.center", new Point2D(-24, -19))] }, TestContext.Current.CancellationToken);
        Assert.True(frame.TryGetValue(out var dragged));
        Assert.DoesNotContain(dragged.Issues, i => i.Code == SketchCodes.OtherAnswerNear);
    }

    [Fact]
    public void What_asking_costs_on_a_sketch_that_follows_its_model_edges()
    {
        // A slot of 4 curves and 3 holes held from the edge, a pattern of 5 of it: the cost of the answer asked against not.
        var sketch = Hole(5.5);
        for (var k = 0; k < 20; k++)
        {
            sketch = sketch.Circle($"h{k}", new Point2D(-20 + 2 * k, 0), 0.5).Radius($"rh{k}", $"h{k}", 0.5)
                .Distance($"dx{k}", $"h{k}.center", "left", 10 + 2 * k).Distance($"dy{k}", $"h{k}.center", "left.start", 25 + k);
        }

        double Time(Func<ConstrainedSketch, object> solve)
        {
            solve(sketch);
            var clock = Stopwatch.StartNew();
            for (var i = 0; i < 10; i++)
            {
                solve(sketch);
            }

            return clock.Elapsed.TotalMilliseconds / 10;
        }

        var plain = Time(s => s.Solve());
        var asked = Time(s => s.Solve(SketchFollow.Nearness));
        output.WriteLine($"{sketch.Entities.Length} entities: {plain:0.00} ms a solve, {asked:0.00} ms asked ({asked / plain:0.0}×)");
        Assert.True(asked < 50 * plain + 50, $"{plain} ms, {asked} ms");
    }
}
