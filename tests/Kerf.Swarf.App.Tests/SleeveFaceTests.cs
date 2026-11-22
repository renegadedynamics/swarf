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
public sealed class SleeveFaceTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static (Graph Graph, Node Plate, Node Hole) Tapped(string size, bool left)
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
        var hole = Node.Create("op.hole", Registry.Find("op.hole")!.Version, ("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)),
            ("kind", new Literal(new ChoiceValue("threaded"))), ("thread", new Literal(new ChoiceValue(size))),
            ("hand", new Literal(new ChoiceValue(left ? "left" : "right")))).WithName("tapped");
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

    [Theory]
    [InlineData("M3", false)]
    [InlineData("M5", true)]
    [InlineData("M8x1", false)]
    [InlineData("1/4-20", true)]
    public async Task A_sleeved_hole_is_face_for_face_the_cut_one_and_the_next_steps_work(string size, bool left)
    {
        var (graph, _, hole) = Tapped(size, left);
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

        // A sketch on the top face, a Shell with the top open, a fillet of the plate's top outer edges: each works.
        var sketch = Core.Sketching.SketchNodes.Create("point p (10, 5)\nfix p") with { };
        sketch = sketch.WithArgument("plane", Top(hole.Id, Selects.Faces));
        var shell = Node.Create("op.shell", 1, ("openings", Top(hole.Id, Selects.Faces)), ("thickness", Mm(1)));
        var fillet = Node.Create("op.fillet", 1, ("edges", Top(hole.Id, Selects.Edges, ".Where(GeomType.Line)")), ("radius", Mm(1)));
        foreach (var next in new[] { sketch, shell, fillet })
        {
            var results = await Run(graph.InsertAfter(hole.Id, next), cut: false);
            Assert.False(results[next.Id] is ErrorValue, $"{next.Operation} on the sleeved hole's top: {(results[next.Id] as ErrorValue)?.Message}");
        }
    }

    [Fact]
    public async Task Hole_here_on_a_sleeved_tops_face_works()
    {
        var (graph, _, hole) = Tapped("M5", false);
        var s = AppState.Empty with { Graph = graph };
        var results = await Run(s.Graph, cut: false);
        s = Commands.WithResults(s, s.Graph, results, evaluating: false);
        var solid = Assert.IsType<PartValue>(results[hole.Id]).Part;
        var top = Enumerable.Range(0, solid.Faces().Count).Single(i => solid.Faces()[i].GeomType == GeomType.Plane && Math.Abs(solid.Faces()[i].Center().Z - 10) < 1e-6);
        var rule = SelectorSearch.Suggest(solid, Selects.Faces, [top], count: 1)[0];
        var spot = Assert.IsType<HoleSpot>(Commands.HoleSpotOn(solid, top, new System.Numerics.Vector3(12, 8, 10), tolerance: 1));
        var added = Commands.AddHoleHere(s, Registry, hole.Id, solid, top, rule, null, spot);
        var made = await Run(added.Graph, cut: false);
        Assert.IsType<PartValue>(made[added.Selected!.Value]);
    }
}
