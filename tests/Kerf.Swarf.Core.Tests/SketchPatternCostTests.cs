using System.Diagnostics;
using System.Globalization;
using Kerf.Sketching;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What a pattern of 100 circles and an offset of a 50-sided profile cost to solve and to follow a drag (C20, 22 November
/// 2026), against 100 circles drawn by hand: said in the test's output, and held to bounds far above what was measured so
/// a slow machine passes, yet a cost grown tenfold fails.
/// </summary>
public sealed class SketchPatternCostTests(ITestOutputHelper output)
{
    private static string F(double x) => x.ToString("0.###", CultureInfo.InvariantCulture);

    private static (double Ms, SketchInput.Solving Solving) Solve(string text)
    {
        var input = SketchInput.Of(Sketch(text)).Input!;
        var clock = Stopwatch.StartNew();
        var solving = input.Solve(new Dictionary<string, Value>());
        return (clock.Elapsed.TotalMilliseconds, solving);
    }

    [Fact]
    public void A_pattern_of_100_circles_and_an_offset_of_50_sides_solve_and_follow_a_drag_without_a_wait()
    {
        // Warmed once, so the figures are the solve's, not the first call's.
        Solve("circle c (0, 0) 1\nfix c\npattern-line row of c count 3 spacing 3 mm");

        var hand = string.Join('\n', Enumerable.Range(0, 100).Select(k => FormattableString.Invariant($"circle c{k} ({3 * k}, 0) 1\nfix c{k}")));
        var (byHand, _) = Solve(hand);
        var (patterned, solving) = Solve("circle c (0, 0) 1\nfix c\npattern-line row of c count 100 spacing 3 mm");
        Assert.Equal(99, solving.Derived.Count);

        // A drag step of the circle (free here), its 99 copies in the solve, checked against their rule.
        var (_, free) = Solve("circle c (0, 0) 1\nradius c = 1 mm\npattern-line row of c count 100 spacing 3 mm");
        Assert.True(free.Solved!.Value.TryGetValue(out var start));
        var clock = Stopwatch.StartNew();
        var step = start.Sketch.Solve(new SketchSolveOptions { Drags = [new SketchDrag("c.center", new Kerf.Geometry.Point2D(1, 1))] }, TestContext.Current.CancellationToken).Value;
        var again = SketchDerived.Again(step, start);
        var dragged = clock.Elapsed.TotalMilliseconds;
        Assert.NotNull(again);
        Assert.Equal(298, ((SketchCircle)again.Entity("row[99]/c")).Center.X, 6);

        // A 50-sided profile, each side fixed, offset 1 outside.
        var corners = Enumerable.Range(0, 50).Select(k => (X: 40 * Math.Cos(2 * Math.PI * k / 50), Y: 40 * Math.Sin(2 * Math.PI * k / 50))).ToList();
        var sides = string.Join('\n', Enumerable.Range(0, 50).Select(k => FormattableString.Invariant(
            $"line s{k} ({corners[k].X}, {corners[k].Y}) ({corners[(k + 1) % 50].X}, {corners[(k + 1) % 50].Y})\nfix s{k}")));
        var (offset, made) = Solve(sides + "\noffset wall of " + string.Join(' ', Enumerable.Range(0, 50).Select(k => $"s{k}")) + " distance 1 mm outside");
        Assert.Equal(50, made.Derived.Count);
        var (plain, _) = Solve(sides);

        output.WriteLine($"100 circles by hand: {F(byHand)} ms; a pattern of 100: {F(patterned)} ms; a drag step of it: {F(dragged)} ms; " +
                         $"50 sides: {F(plain)} ms; offset: {F(offset)} ms");
        Assert.True(patterned < 2000 && dragged < 2000 && offset < 2000, $"{patterned}, {dragged}, {offset}");
    }
}
