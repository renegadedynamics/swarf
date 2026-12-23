using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A threaded hole made from its sleeve is, face for face, the hole the cut makes (the review, 22 November 2026: the
/// sleeve's end rings stayed faces of their own, so "the top face" was two, and a sketch or a Shell on it failed). Over a
/// sample of the table and both hands: the same faces and edges, the top one face, and the next steps a maker takes work.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(72, "Shells and faces of sleeved and cut threads: 10 minutes in all, up to 1 min 10 s a case on a loaded machine (24 November 2026).")]
public sealed class SleeveFaceTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static (Graph Graph, Node Plate, Node Hole) Tapped(string size, bool left, bool leadIn = true, bool blind = false)
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
        var hole = Node.Create("op.hole", Registry.Find("op.hole")!.Version, ("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)),
            ("kind", new Literal(new ChoiceValue("threaded"))), ("thread", new Literal(new ChoiceValue(size))),
            ("hand", new Literal(new ChoiceValue(left ? "left" : "right"))), ("lead-in", new Literal(new BooleanValue(leadIn))),
            ("extent", new Literal(new ChoiceValue(blind ? "to-depth" : "through"))), ("depth", Mm(6))).WithName("tapped");
        return (Graph.Of(plate, hole).WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, size)!), plate, hole);
    }

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(Graph graph, bool cut)
    {
        Threads.CutOnly.Value = cut;
        try
        {
            return await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        }
        finally
        {
            Threads.CutOnly.Value = false;
        }
    }

    private static Selector Top(NodeId of, Selects selects, string more = "") =>
        new(selects, new NodeReference(of), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()" + more), null);

    /// <summary>The sample of the table for the faces. In the ordinary run: a right-hand metric thread through with a
    /// lead-in, a left-hand imperial one through, and a right-hand one blind with none, so both hands, a lead-in and none,
    /// through and blind, metric and imperial. The slow suite (<see cref="SlowSuite"/>) adds the M3s and the left-hand
    /// M5s, more of the same sweep at 25 to 32 s each on a loaded machine (25 November 2026).</summary>
    public static TheoryData<string, bool, bool, bool> Holes()
    {
        var data = new TheoryData<string, bool, bool, bool>();
        foreach (var (size, left, leadIn, blind, slow) in new[]
                 {
                     ("M3", false, true, false, true), ("M5", true, true, false, true), ("M8x1", false, true, false, false), ("1/4-20", true, true, false, false),
                     ("M3", true, true, true, true), ("M3", false, false, false, true), ("M5", true, false, false, true), ("M5", false, false, true, false),
                 })
        {
            if (SlowSuite.On || !slow)
            {
                data.Add(size, left, leadIn, blind);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Holes))]
    public async Task A_sleeved_hole_is_face_for_face_the_cut_one_and_the_next_steps_work(string size, bool left, bool leadIn, bool blind)
    {
        var (graph, _, hole) = Tapped(size, left, leadIn, blind);
        var sleeved = Assert.IsType<PartValue>((await Run(graph, cut: false))[hole.Id]).Part;
        var cut = Assert.IsType<PartValue>((await Run(graph, cut: true))[hole.Id]).Part;
        Assert.Equal(cut.Faces().Count, sleeved.Faces().Count);
        Assert.Equal(cut.Edges().Count, sleeved.Edges().Count);
        Assert.Equal(cut.Volume, sleeved.Volume, 6);

        // The top is one face, with the same edges, as the cut gives; and a selector of it finds that.
        var faces = Node.Create(BuiltIn.SelectFaces, 1, ("select", Top(hole.Id, Selects.Faces)));
        var edges = Node.Create(BuiltIn.SelectEdges, 1, ("select", Top(hole.Id, Selects.Edges)));
        var picked = await Run(graph.InsertAfter(hole.Id, faces).InsertAfter(faces.Id, edges), cut: false);
        Assert.Equal(1, ((SelectionValue)picked[faces.Id]).Count);
        var cutPicked = await Run(graph.InsertAfter(hole.Id, faces).InsertAfter(faces.Id, edges), cut: true);
        Assert.Equal(((SelectionValue)cutPicked[edges.Id]).Count, ((SelectionValue)picked[edges.Id]).Count);

        // Through, the face it leaves by is one face too, both ways (the placement review: Place against refused "the
        // bottom" of a tapped plate as two faces, the thread's crest cut off there a sliver of its own).
        if (!blind)
        {
            var bottom = Node.Create(BuiltIn.SelectFaces, 1, ("select", new Selector(Selects.Faces, new NodeReference(hole.Id), SelectorSteps.Parse(".GroupBy(Axis.Z).First()"), null)));
            foreach (var cutting in new[] { false, true })
            {
                var found = await Run(graph.InsertAfter(hole.Id, bottom), cut: cutting);
                Assert.True(((SelectionValue)found[bottom.Id]).Count == 1, $"the {(cutting ? "cut" : "sleeved")} hole's bottom is {((SelectionValue)found[bottom.Id]).Count} faces");
            }
        }

        // A sketch on the top face, a Shell with the top open, a fillet of the plate's top outer edges: each works.
        var sketch = Core.Sketching.SketchNodes.Create("point p (10, 5)\nfix p") with { };
        sketch = sketch.WithArgument("plane", Top(hole.Id, Selects.Faces));
        var fillet = Node.Create("op.fillet", 1, ("edges", Top(hole.Id, Selects.Edges, ".Where(GeomType.Line)")), ("radius", Mm(1)));
        foreach (var cutting in new[] { false, true })
        {
            var top = await Run(graph.InsertAfter(hole.Id, faces), cut: cutting);
            Assert.True(((SelectionValue)top[faces.Id]).Count == 1, $"the {(cutting ? "cut" : "sleeved")} hole's top is {((SelectionValue)top[faces.Id]).Count} faces");
            foreach (var next in new[] { sketch, fillet })
            {
                var results = await Run(graph.InsertAfter(hole.Id, next), cut: cutting);
                Assert.False(results[next.Id] is ErrorValue, $"{next.Operation} on the {(cutting ? "cut" : "sleeved")} hole's top: {(results[next.Id] as ErrorValue)?.Code} {(results[next.Id] as ErrorValue)?.Message}");
            }
        }
    }

    // Apart from the faces, so neither test runs past the hang limit. Not an M3 through: Kerf 0.9.0 takes about 50 s to
    // offset its fine thread each way (1 min 48 s the pair, near the two-minute limit); the M5s cover lead-in on and off.
    // A through thread's shell is a case each way, as it is a solid either way (so the same): the pair of an M5 left-hand
    // with no lead-in took 1 min 50 s on a loaded machine (24 November 2026). A blind one's two ways are compared in one
    // case, as Kerf refuses both (quickly), and the same refusal is what is held.
    //
    // In the ordinary run, the imperial left-hand one through (17 to 19 s a way) and both blind ones. The slow suite
    // (SlowSuite) adds the M5s and the M8x1 through, more of the same sweep at 35 s to a minute a way on a loaded machine
    // (25 November 2026): a through thread's shell is taken either way, as the one kept shows.
    public static TheoryData<string, bool, bool, bool, string> Shells()
    {
        var data = new TheoryData<string, bool, bool, bool, string>();
        foreach (var (size, left, leadIn, blind, slow) in new[]
                 {
                     ("M5", true, true, false, true), ("M8x1", false, true, false, true), ("1/4-20", true, true, false, false), ("M3", true, true, true, false),
                     ("M5", true, false, false, true), ("M5", false, false, true, false),
                 })
        {
            if (slow && !SlowSuite.On)
            {
                continue;
            }

            foreach (var way in blind ? new[] { "both" } : new[] { "sleeved", "cut" })
            {
                data.Add(size, left, leadIn, blind, way);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_shell_with_a_sleeved_holes_top_open_is_the_cut_ones(string size, bool left, bool leadIn, bool blind, string way)
    {
        var (graph, _, hole) = Tapped(size, left, leadIn, blind);
        var shell = Node.Create("op.shell", 1, ("openings", Top(hole.Id, Selects.Faces)), ("thickness", Mm(1)));

        // A Shell with the top open: the same either way. Kerf 0.9.0's offset can't take a blind thread's faces in (an M5 with no
        // lead-in, an M3 left-hand with one, by either way: modeling.offset-failed), and where it can't, it can't for both; a
        // through thread it takes, either way.
        if (!blind)
        {
            Assert.IsType<PartValue>((await Run(graph.InsertAfter(hole.Id, shell), cut: way == "cut"))[shell.Id]);
            return;
        }

        var shelled = await Run(graph.InsertAfter(hole.Id, shell), cut: false);
        var shelledCut = await Run(graph.InsertAfter(hole.Id, shell), cut: true);
        Assert.Equal((shelledCut[shell.Id] as ErrorValue)?.Code, (shelled[shell.Id] as ErrorValue)?.Code);
    }

    [Fact]
    public async Task Hole_here_on_a_sleeved_tops_face_works()
    {
        var (graph, _, hole) = Tapped("M5", false);
        var s = AppState.Empty with { Graph = graph };
        var results = await Run(s.Graph, cut: false);
        s = Commands.WithResults(s, s.Graph, results, evaluating: false);
        var solid = Assert.IsType<PartValue>(results[hole.Id]).Part;
        var top = Enumerable.Range(0, solid.Faces().Count).Single(i => solid.Faces()[i].GeometryKind == GeometryKind.Plane && Math.Abs(solid.Faces()[i].Center().Z - 10) < 1e-6);
        var rule = SelectorSearch.Suggest(solid, Selects.Faces, [top], count: 1)[0];
        var spot = Assert.IsType<HoleSpot>(Commands.HoleSpotOn(solid, top, new System.Numerics.Vector3(12, 8, 10), tolerance: 1));
        var added = Commands.AddHoleHere(s, Registry, hole.Id, solid, top, rule, null, spot);
        var made = await Run(added.Graph, cut: false);
        Assert.IsType<PartValue>(made[added.Selected!.Value]);
    }
}
