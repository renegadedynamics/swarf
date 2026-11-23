using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What threads cost a maker (22 November 2026): a plate with 1, 4 and 8 M6 holes 20 deep, through, in one evaluator as the
/// app keeps it; the first evaluation, an edit upstream of the holes (the plate made wider), an edit downstream (a Move
/// after them changed), and meshing the result at the default tolerance. Off unless <c>SWARF_THREAD_COST=1</c>, as it
/// reads the clock and only reports.
/// </summary>
public sealed class ThreadCostTests(ITestOutputHelper output)
{
    [Fact]
    public async Task What_threads_cost()
    {
        if (Environment.GetEnvironmentVariable("SWARF_THREAD_COST") != "1")
        {
            return;
        }

        var token = TestContext.Current.CancellationToken;
        foreach (var count in (Environment.GetEnvironmentVariable("SWARF_THREAD_COST_COUNTS") ?? "1,4,8").Split(',').Select(int.Parse))
        {
            Graph Model(double length, double lift)
            {
                var plate = Node("part.box", ("length", Mm(length)), ("width", Mm(30)), ("height", Mm(20)), ("align", Choice("centre"))).WithName("plate");
                var points = Node("value.list").WithBlocks(Block.Of("items",
                    [.. Enumerable.Range(0, count).Select(n => Node("value.vector", ("x", Mm(-length / 2 + 15 + 25 * n)), ("z", Mm(10))))]));
                var tapped = Node("op.hole", ("at", Ref(points)), ("target", Ref(plate)), ("kind", Choice("threaded")), ("thread", Choice("M6")));
                var lifted = Node("op.move", ("shape", Ref(tapped)), ("by", Vector(0, 0, lift)));
                return Linked(plate, points, tapped, lifted) with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList() };
            }

            var first = Model(25 * count + 10, 0);
            var evaluator = new Evaluator();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var results = await evaluator.Evaluate(first, token);
            var cold = clock.ElapsedMilliseconds;
            clock.Restart();
            // Upstream: the plate made wider (the holes stay where they are). Downstream: the Move after them changed.
            var wider = first.Replace(first.Nodes[0].WithArgument("width", Mm(34)));
            results = await evaluator.Evaluate(wider, token);
            var upstream = clock.ElapsedMilliseconds;
            clock.Restart();
            results = await evaluator.Evaluate(wider.Replace(wider.Nodes[^1].WithArgument("by", Vector(0, 0, 3))), token);
            var downstream = clock.ElapsedMilliseconds;
            var part = Assert.IsType<PartValue>(results[first.Nodes[^1].Id]).Part;
            clock.Restart();
            var mesh = BodyMeshes.Mesh(new ExportBody(null, part.Solids()[0]), "the plate", ExportSettings.Default, [], cancellationToken: token);
            var meshed = clock.ElapsedMilliseconds;
            output.WriteLine($"{count} M6 × 20: first {cold} ms; upstream edit {upstream} ms; downstream edit {downstream} ms; mesh {meshed} ms, " +
                             $"{mesh.Triangles.Length / 3} triangles, {part.Faces().Count} faces; made {Kerf.Swarf.Core.Operations.Threads.SleeveUsed}");
        }
    }

    [Fact]
    public async Task What_judging_threads_costs()
    {
        // The review's figure (round 5): a plate of 100 tapped M3 holes, 10 by 10 at 8 mm, cut by a box over a quarter of it.
        // What the evaluator's judge of the threads left costs, on the cut's result, against what the cut itself costs.
        if (Environment.GetEnvironmentVariable("SWARF_THREAD_COST") != "1")
        {
            return;
        }

        var token = TestContext.Current.CancellationToken;
        var plate = Node("part.box", ("length", Mm(84)), ("width", Mm(84)), ("height", Mm(5)), ("align", Choice("centre"))).WithName("plate");
        var points = Node("value.list").WithBlocks(Block.Of("items",
            [.. Enumerable.Range(0, 100).Select(n => Node("value.vector", ("x", Mm(-36 + 8 * (n % 10))), ("y", Mm(-36 + 8 * (n / 10))), ("z", Mm(2.5))))]));
        var tapped = Node("op.hole", ("at", Ref(points)), ("target", Ref(plate)), ("kind", Choice("threaded")), ("thread", Choice("M3"))).WithName("tapped");
        var box = Node("part.box", ("length", Mm(42)), ("width", Mm(42)), ("height", Mm(20)), ("align", Choice("centre")));
        var over = Node("op.move", ("shape", Ref(box)), ("by", Vector(21, 21, 0)));
        var cut = Node("op.cut", ("target", Ref(tapped)), ("tool", Ref(over)));
        var graph = Linked(plate, points, tapped, box, over, cut) with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList() };
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var results = await new Evaluator().Evaluate(graph, token);
        var all = clock.ElapsedMilliseconds;
        var held = Assert.IsType<PartValue>(results[tapped.Id]);
        var part = Assert.IsType<PartValue>(results[cut.Id]);
        clock.Restart();
        var kept = ThreadsOnSolid.Kept(part.Part, held.Threads);
        var judged = clock.ElapsedMilliseconds;
        // A thousand marks (the hundred, ten times over) on the same result: the judge goes as the marks.
        clock.Restart();
        var many = ThreadsOnSolid.Kept(part.Part, [.. Enumerable.Repeat(held.Threads, 10).SelectMany(t => t)]);
        var thousand = clock.ElapsedMilliseconds;
        output.WriteLine($"100 M3 holes, a quarter cut away: whole evaluation {all} ms; the judge alone {judged} ms over {part.Part.Faces().Count} faces; " +
                         $"{kept.Count} threads kept of {held.Threads.Count} (the result holds {part.Threads.Count}); 1,000 marks {thousand} ms, {many.Count} kept");
        Assert.Equal(part.Threads.Count, kept.Count);
    }
}
