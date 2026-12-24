using System.Diagnostics;
using System.Globalization;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What 100 copies cost about a bore's axis and along a path, joined to a plate and as separate solids (22 November
/// 2026), against today's ring about Z and row along X of the same copies: said in the test's output, and held only to
/// a bound far above what was measured, so a slow machine passes yet a cost grown out of all proportion fails. Nothing is
/// quadratic in the count beyond Kerf's Booleans: places are worked out once each, the frame carried once along the path.
/// </summary>
public sealed class AboutAnythingCostTests(ITestOutputHelper output)
{
    private static string F(double x) => x.ToString("0", CultureInfo.InvariantCulture);

    private static async Task<double> Time(params Node[] nodes)
    {
        var clock = Stopwatch.StartNew();
        var results = await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);
        var elapsed = clock.Elapsed.TotalMilliseconds;
        Assert.IsType<PartValue>(results[nodes[^1].Id]);
        return elapsed;
    }

    [Fact]
    public async Task A_hundred_copies_about_a_bores_axis_and_along_a_path_cost_what_todays_patterns_do()
    {
        var timings = new List<(string What, double Ms)>();
        foreach (var result in new[] { "new", "cut" })
        {
            // About Z through the origin, and about a bore's axis there: the same ring of 100 pins, 120 mm out.
            var plate = Box(300, 300, 4);
            var pin = Node("op.move", ("shape", Node("part.cylinder", ("diameter", Mm(2)), ("height", Mm(10)), ("align", Choice("centre"))) is var c ? Ref(c) : Up),
                ("by", Vector(120, 0, 0)));
            var aboutZ = Node("op.pattern-circle", ("shape", Ref(pin)), ("count", Plain(100)), ("axis", AxisOf("Z")), ("result", Choice(result)), ("target", Ref(plate)));
            timings.Add(($"ring about Z, {result}", await Time(plate, c, pin, aboutZ)));

            var bore = Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(10)), ("align", Choice("centre")));
            var drilled = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(bore)));
            var aboutBore = Node("op.pattern-circle", ("shape", Ref(pin)), ("count", Plain(100)), ("axis", Pointing(Select("select.faces", Ref(drilled), ".Where(GeomType.Cylinder)"), "plus-z")),
                ("result", Choice(result)), ("target", Ref(drilled)));
            timings.Add(($"ring about a bore, {result}", await Time(plate, bore, drilled, c, pin, aboutBore)));

            // Along X, 2.5 apart, and along a 250 mm sketched line, the same row.
            var start = Node("op.move", ("shape", Ref(c)), ("by", Vector(-125, 0, 0)));
            var row = Node("op.pattern-line", ("shape", Ref(start)), ("count", Plain(100)), ("spacing", Mm(2.5)), ("result", Choice(result)), ("target", Ref(plate)));
            timings.Add(($"row along X, {result}", await Time(plate, c, start, row)));
            var path = Sketch("line a (-125, 0) (122.5, 0)\nfix a");
            var along = Node("op.pattern-path", ("shape", Ref(start)), ("path", Ref(path)), ("count", Plain(100)), ("result", Choice(result)), ("target", Ref(plate)));
            timings.Add(($"along a path, {result}", await Time(plate, c, start, path, along)));
            var circle = Sketch("circle r (0, 0) 120\nfix r");
            var round = Node("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(circle)), ("count", Plain(100)), ("turn", new Literal(new BooleanValue(true))),
                ("result", Choice(result)), ("target", Ref(plate)));
            timings.Add(($"round a closed path, turned, {result}", await Time(plate, c, pin, circle, round)));
        }

        // Along a spline through 200 points, 100 copies, kept and turned: the frame carried along once, every point read
        // off the path in one pass (the review: turned took 8.2 s where kept took 1.5).
        var points = string.Join(' ', Enumerable.Range(0, 200).Select(k => FormattableString.Invariant($"({2 * k}, {(k % 2 == 0 ? 0 : 3)})")));
        foreach (var turn in new[] { false, true })
        {
            var spline = Sketch($"spline s {points}\nfix s");
            var bead = Box(0.5, 0.5, 0.5);
            var along = Node("op.pattern-path", ("shape", Ref(bead)), ("path", Ref(spline)), ("count", Plain(100)), ("turn", new Literal(new BooleanValue(turn))));
            timings.Add(($"along a 200-point spline, {(turn ? "turned" : "kept")}", await Time(spline, bead, along)));

            // The places alone, without the Booleans that join the copies.
            var sketch = Assert.IsType<SketchValue>((await new Evaluator().Evaluate(Linked(spline), TestContext.Current.CancellationToken))[spline.Id]).Sketch;
            var clock = Stopwatch.StartNew();
            _ = Operations.AlongAPath.Pattern(sketch, new Kerf.Modeling.Box(0.5, 0.5, 0.5), 100, "whole", 0, turn);
            timings.Add(($"  its places alone, {(turn ? "turned" : "kept")}", clock.Elapsed.TotalMilliseconds));
        }

        foreach (var (what, ms) in timings)
        {
            output.WriteLine($"{what}: {F(ms)} ms");
        }

        // Each well under a minute on any machine; measured in seconds at most.
        Assert.All(timings, t => Assert.True(t.Ms < 60_000, $"{t.What} took {F(t.Ms)} ms"));
    }
}
