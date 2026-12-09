using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A thread cut on a cylinder, the Thread operation (proposed, 22 November 2026): a printed bolt, its form measured on a
/// section, its allowance taken the other way from a hole's (the bolt smaller), started from its free end with a chamfer,
/// every limit an error or a warning with its code, and exported as code that gives the graph's result.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(99, "A right-hand bolt less a left-hand one: 1 min 40 s to 3 min on a loaded machine (24 November 2026).")]
public sealed class ExternalThreadTests
{
    private static Graph Tabled(Graph graph) => graph with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList() };

    private static async Task<Value> Last(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        return results[graph.Nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    private static Literal Yes(bool yes) => new(new BooleanValue(yes));

    /// <summary>A bolt: a head Ø16 × 5 and a shank of the diameter given, 20 long above it, threaded on the shank.</summary>
    private static Graph Bolt(double shank, params (string, Argument)[] thread)
    {
        var head = Node("part.cylinder", ("diameter", Mm(16)), ("height", Mm(5)));
        var body = Node("part.cylinder", ("diameter", Mm(shank)), ("height", Mm(20)));
        var moved = Node("op.move", ("shape", Ref(body)), ("by", Vector(0, 0, 5)));
        var bolt = Node("op.join", ("target", Ref(head)), ("tool", Ref(moved)));
        var face = Select("select.faces", Ref(bolt), ".Where(GeomType.Cylinder).GroupBy(Axis.Z).Last()");
        return Tabled(Linked(head, body, moved, bolt, Node("op.thread", [("face", face), .. thread])));
    }

    [Fact]
    public async Task An_M10_bolt_measures_the_standards_diameters_less_the_allowance()
    {
        // Sectioned by the XZ plane, on the +X side, in the shank's middle: the outline's least radius is the minor less
        // half the allowance, (8.376202 − 0.2) / 2 = 4.088101; its most the major's, (10 − 0.2) / 2 = 4.9; and the flanks
        // cross the pitch radius, (9.025722 − 0.2) / 2 = 4.412861, half a pitch, 0.75, apart.
        var result = await Last(Bolt(10, ("thread", Choice("M10"))));
        var part = PartOf(result);
        Assert.DoesNotContain(result.Warnings, w => w.Code.StartsWith("swarf.thread", StringComparison.Ordinal));
        Assert.Single(part.Solids());
        var section = Kerf.Modeling.Operations.Section(part.Shape, Frame3D.XZ).Value;
        var edges = section.Edges().Where(e => e.Center().X > 3 && e.Center().X < 6 && e.Center().Z > 10 && e.Center().Z < 20).ToList();
        var points = edges.SelectMany(e => Enumerable.Range(0, 21).Select(k => e.PositionAt(k / 20.0))).ToList();
        Assert.Equal(4.088101, points.Min(p => p.X), 4);
        Assert.Equal(4.9, points.Max(p => p.X), 4);
        var crossings = edges.Select(e => (A: e.PositionAt(0), B: e.PositionAt(1)))
            .Where(l => Math.Abs(l.A.X - l.B.X) > 0.3 && (l.A.X - 4.412861) * (l.B.X - 4.412861) < 0)
            .Select(l => l.A.Z + (4.412861 - l.A.X) / (l.B.X - l.A.X) * (l.B.Z - l.A.Z)).Order().ToList();
        Assert.True(crossings.Count >= 8);
        foreach (var (a, b) in crossings.Zip(crossings.Skip(1)))
        {
            Assert.Equal(0.75, b - a, 4);
        }

        // The head is untouched: the thread stops short of the shoulder.
        Assert.Equal(Math.PI * 64 * 5, part.Volume - Volume(part, 5), 3);
    }

    // What lies above a height: the part cut by a box from there up.
    private static double Volume(Part part, double above) =>
        part.Intersect(new Box(40, 40, 40, align: new Alignment(Align.Center, Align.Center, Align.Minimum)).Moved(Placement.Translation(new Vector3D(0, 0, above)))).Value.Volume;

    [Fact]
    public async Task A_thread_to_a_length_stops_there()
    {
        var whole = PartOf(await Last(Bolt(10, ("thread", Choice("M10")), ("chamfer", Yes(false)))));
        var part = PartOf(await Last(Bolt(10, ("thread", Choice("M10")), ("extent", Choice("to-length")), ("length", Mm(8)), ("chamfer", Yes(false)))));
        Assert.True(part.Volume > whole.Volume + 10);
        // Below 25 − 8 − 1.5 × 1.5 = 14.75 (the thread's whole form reaches 8 mm, and runs out a pitch and a half on) the shank
        // is whole, Ø10.
        Assert.Equal(Math.PI * 25 * (14 - 5), Volume(part, 5) - Volume(part, 14), 2);
    }

    [Fact]
    public async Task A_cylinder_far_from_the_threads_size_is_refused_and_one_a_little_small_warns()
    {
        var wide = Assert.IsType<ErrorValue>(await Last(Bolt(14, ("thread", Choice("M10")))));
        Assert.Equal("swarf.thread-face", wide.Code);
        Assert.Contains("10 mm across", wide.Try);
        var small = Assert.IsType<PartValue>(await Last(Bolt(9.6, ("thread", Choice("M10")))));
        Assert.Contains(small.Warnings, w => w.Code == "swarf.thread-crests");
    }

    [Fact]
    public async Task A_flat_face_or_a_bore_is_refused()
    {
        var box = Box(20, 20, 10);
        var flat = Tabled(Linked(box, Node("op.thread", ("face", TopOf("select.faces", Ref(box))))));
        Assert.Equal("swarf.thread-face", Assert.IsType<ErrorValue>(await Last(flat)).Code);
        var bore = Node("op.hole", ("at", Vector(0, 0, 5)), ("target", Ref(box)), ("kind", Choice("plain")), ("size", Choice("custom")), ("diameter", Mm(10)));
        var inside = Tabled(Linked(box, bore, Node("op.thread", ("face", Select("select.faces", Ref(bore), ".Where(GeomType.Cylinder)")), ("thread", Choice("M10")))));
        var error = Assert.IsType<ErrorValue>(await Last(inside));
        Assert.Equal("swarf.thread-face", error.Code);
        Assert.Contains("Kind Threaded", error.Try);
    }

    [Fact]
    public async Task A_left_hand_bolt_differs_from_a_right()
    {
        var right = PartOf(await Last(Bolt(10, ("thread", Choice("M10")))));
        var left = PartOf(await Last(Bolt(10, ("thread", Choice("M10")), ("hand", Choice("left")))));
        Assert.Equal(right.Volume, left.Volume, 3);
        Assert.True(right.Subtract([left.Shape]).Value.Volume > 1);
    }

    [Fact]
    public async Task A_bolt_exports_as_code_that_gives_the_graphs_result()
    {
        var graph = Bolt(10, ("thread", Choice("M10")));
        var expected = PartOf(await Last(graph));
        var code = CSharpExport.Export(graph);
        Assert.Contains("Threads.Threaded(", code);
        var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
        Assert.Equal(expected.Volume, part.Volume, 6);
    }
}
