using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Where a thread's form is (proposed, 22 November 2026): its whole form reaches the Thread depth asked, a blind thread
/// the whole hole ends a pitch and a half above the floor, and every thread of one pitch on one axis line is one helix
/// (<see cref="Threads.Phase"/>), so coaxial tapped parts take one bolt.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(155, "Two Commons of a threaded bolt with tapped plates: 2 min 20 s to 3 min 40 s on a loaded machine (24 November 2026).")]
public sealed class ThreadPhaseTests
{
    private static Graph Tabled(Graph graph) => graph with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList() };

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(Graph graph) =>
        await new Evaluator().Evaluate(Tabled(graph), TestContext.Current.CancellationToken);

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    // The heights at which the hole's section, on the +X side of the XZ plane, reaches out to a radius.
    private static List<double> Reaching(Part part, double radius)
    {
        var section = Kerf.Modeling.Operations.Section(part.Shape, Frame3D.XZ).Value;
        return [.. section.Edges().SelectMany(e => Enumerable.Range(0, 41).Select(k => e.PositionAt(k / 40.0)))
            .Where(p => p.X >= radius - 1e-4 && p.X <= radius + 1e-4).Select(p => p.Z)];
    }

    [Fact]
    public async Task A_threads_whole_form_reaches_its_thread_depth()
    {
        // M5, a blind hole 8 deep in a 10 mm plate (its top at 5), its thread 4 deep: the groove's full depth, the major radius
        // 2.6, is found 4 mm down or lower, and no lower than the hole.
        var plate = Box(30, 30, 10);
        var hole = Node("op.hole", ("at", Vector(0, 0, 5)), ("target", Ref(plate)), ("kind", Choice("threaded")), ("thread", Choice("M5")),
            ("extent", Choice("to-depth")), ("depth", Mm(8)), ("thread-extent", Choice("to-depth")), ("thread-depth", Mm(4)), ("lead-in", new Literal(new BooleanValue(false))));
        var graph = Linked(plate, hole);
        var heights = Reaching(PartOf((await Run(graph))[hole.Id]), 2.6);
        Assert.True(heights.Min() <= 5 - 4, $"the full form reaches {5 - heights.Min():0.###} mm deep");
        Assert.True(heights.Min() >= 5 - 8);
    }

    [Fact]
    public async Task A_blind_whole_hole_threads_whole_form_ends_a_pitch_and_a_half_above_the_floor_at_most()
    {
        var plate = Box(30, 30, 12);
        var hole = Node("op.hole", ("at", Vector(0, 0, 6)), ("target", Ref(plate)), ("kind", Choice("threaded")), ("thread", Choice("M5")),
            ("extent", Choice("to-depth")), ("depth", Mm(8)), ("lead-in", new Literal(new BooleanValue(false))));
        var heights = Reaching(PartOf((await Run(Linked(plate, hole)))[hole.Id]), 2.6);
        var deepest = 6 - heights.Min();
        Assert.True(deepest <= 8 && deepest >= 8 - 2 * 0.8, $"the full form reaches {deepest:0.###} mm deep in a hole 8 deep");
    }

    [Fact]
    public async Task A_thread_depth_with_no_room_below_for_its_run_out_is_refused()
    {
        // M5's run-out is 1.5 × 0.8 = 1.2 mm: a thread 4 deep needs a hole 5.2 deep.
        var plate = Box(30, 30, 10);
        var hole = Node("op.hole", ("at", Vector(0, 0, 5)), ("target", Ref(plate)), ("kind", Choice("threaded")), ("thread", Choice("M5")),
            ("extent", Choice("to-depth")), ("depth", Mm(5)), ("thread-extent", Choice("to-depth")), ("thread-depth", Mm(4)));
        var error = Assert.IsType<ErrorValue>((await Run(Linked(plate, hole)))[hole.Id]);
        Assert.Equal("swarf.thread-length", error.Code);
        Assert.Contains("at most 3.8 mm", error.Try);
    }

    [Fact]
    public async Task Two_plates_tapped_on_one_axis_take_one_bolt()
    {
        // A plate 5 thick and one 7 thick stacked on it, each tapped M5 through on the Z axis from its own top; a bolt Ø5 on
        // the same axis threaded M5, each with 0.2 mm of allowance: the bolt meets neither plate, as its crests sit in both
        // plates' grooves (a quarter pitch out of step, they would meet).
        var lower = Node("part.box", ("length", Mm(30)), ("width", Mm(30)), ("height", Mm(5)));
        var upperBox = Node("part.box", ("length", Mm(30)), ("width", Mm(30)), ("height", Mm(7)));
        var upper = Node("op.move", ("shape", Ref(upperBox)), ("by", Vector(0, 0, 5)));
        var tapLower = Node("op.hole", ("at", Vector(0, 0, 5)), ("target", Ref(lower)), ("kind", Choice("threaded")), ("thread", Choice("M5")));
        var tapUpper = Node("op.hole", ("at", Vector(0, 0, 12)), ("target", Ref(upper)), ("kind", Choice("threaded")), ("thread", Choice("M5")));
        var rod = Node("part.cylinder", ("diameter", Mm(5)), ("height", Mm(20)));
        var raised = Node("op.move", ("shape", Ref(rod)), ("by", Vector(0, 0, -4)));
        var bolt = Node("op.thread", ("face", Select("select.faces", Ref(raised), ".Where(GeomType.Cylinder)")), ("thread", Choice("M5")), ("chamfer", new Literal(new BooleanValue(false))));
        var results = await Run(Linked(lower, upperBox, upper, tapLower, tapUpper, rod, raised, bolt));
        var screw = PartOf(results[bolt.Id]);
        foreach (var plate in new[] { tapLower, tapUpper })
        {
            var met = PartOf(results[plate.Id]).Intersect(screw);
            Assert.True(!met.TryGetValue(out var both) || both.Volume < 1e-6, $"the bolt meets {plate.Id} by {(met.TryGetValue(out var b) ? b.Volume : 0):E2} mm³");
        }
    }

    [Fact]
    public void The_phase_is_one_helix_along_an_axis_whichever_way_it_is_drilled()
    {
        // A hole drilled down from z = 5 and one drilled up from z = −5 on the same axis: the crest a right-hand thread has
        // at angle 0, height h, in one is where the other has it.
        var down = Placement.FromFrame(Frame3D.At(new Point3D(0, 0, 5), new Vector3D(1, 0, 0), new Vector3D(0, 0, 1)));
        var up = Placement.FromFrame(Frame3D.At(new Point3D(0, 0, -5), new Vector3D(1, 0, 0), new Vector3D(0, 0, -1)));
        // In each frame, the crest at local angle 0 is at local height bottom + P/2 turned by the phase; in the world, z.
        static double CrestAtAngleZero(Placement place, double pitch, bool left, double bottom, double sign)
        {
            var phase = Threads.Phase(place, pitch, left, bottom);
            var hand = left ? -1 : 1;
            var local = bottom + pitch / 2 - hand * pitch * phase / (2 * Math.PI);
            return place.Frame.Origin.Z + sign * local;
        }

        foreach (var left in new[] { false, true })
        {
            // Down: local X is world X, angle 0 at +X. Up: local Z is −Z and local X is +X, so local angle 0 is at +X too.
            var a = CrestAtAngleZero(down, 0.8, left, -5.2, 1);
            var b = CrestAtAngleZero(up, 0.8, left, -7.3, -1);
            var gap = (a - b) / 0.8;
            Assert.Equal(Math.Round(gap), gap, 9);
        }
    }
}
