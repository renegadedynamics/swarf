using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Geometry;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The exported code checks a selection against what its selector selected when made, as the app does (C9, D6): by the
/// app's own comparison (Expectation, written into the program), element by element, keeping the node's warning
/// (swarf.selection-changed) in the node's words where it differs, and nothing where it doesn't. Before, the code rounded
/// whatever edges its rule found and said nothing (the roadmap's known faults).
/// </summary>
public sealed class ExportSelectionCheckTests
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    // A 40 × 30 × 10 box centred on the origin, its top edges filleted by a rule that remembers what it gives here.
    private static (Graph Graph, Node Fillet) Rounded(Func<Part, ShapeList<Edge>> remembered)
    {
        var plate = Box(40, 30, 10);
        Part made = new Kerf.Modeling.Box(40, 30, 10);
        var expect = Expectation.Of(remembered(made), made);
        var fillet = Node("op.fillet", ("edges", new Selector(Selects.Edges, Ref(plate), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), expect)), ("radius", Mm(2)));
        return (Linked(plate, fillet), fillet);
    }

    [Fact]
    public async Task A_selection_unlike_what_was_remembered_warns_in_the_code_as_in_the_app()
    {
        // Remembered as eight edges where the rule now selects the four on top: the app warns, and so does the code, in the
        // same words.
        var (graph, fillet) = Rounded(part => part.Edges().Where((_, i) => i < 8).ToShapeList());
        var results = await new Evaluator().Evaluate(graph, Token);
        var said = Assert.Single(results[fillet.Id].Warnings, w => w.Code == Operations.BuiltIn.SelectionChanged);

        var code = CSharpExport.Export(graph);
        Assert.Contains("Selections.Expectation.Checked(", code, StringComparison.Ordinal);
        Assert.Contains("It checks that each selection still selects what it did when it was made", code, StringComparison.Ordinal);
        var (kept, words) = (new List<IReadOnlyList<string>>(), new List<IReadOnlyList<string>>());
        var built = ExportSweep.Build([code], kept, words: words);
        Assert.True(ExportSweep.Same(results[fillet.Id], built[0], out var why), why);
        Assert.Contains(Operations.BuiltIn.SelectionChanged, kept[0]);
        Assert.Contains(words[0], w => w.StartsWith(Operations.BuiltIn.SelectionChanged + ": ", StringComparison.Ordinal) &&
                                       said.Message.EndsWith(w[(Operations.BuiltIn.SelectionChanged.Length + 2)..], StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_selection_that_is_what_was_remembered_says_nothing_in_the_code()
    {
        var (graph, fillet) = Rounded(part => part.Edges().GroupBy(Axis3D.ZAxis).Last());
        var results = await new Evaluator().Evaluate(graph, Token);
        Assert.DoesNotContain(results[fillet.Id].Warnings, w => w.Code == Operations.BuiltIn.SelectionChanged);
        var kept = new List<IReadOnlyList<string>>();
        var built = ExportSweep.Build([CSharpExport.Export(graph)], kept);
        Assert.True(ExportSweep.Same(results[fillet.Id], built[0], out var why), why);
        Assert.Empty(kept[0]);
    }

    // A plate with a bore, tilted, and a peg turned about the bore, patterned along it and put in line with it: each axis taken from the
    // bore as it stands at 0°.
    private static Graph Bored(double angle)
    {
        var drill = Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(40))).Named("drill");
        var there = Node("op.move", ("shape", Ref(drill)), ("by", Vector(10, 0, -10))).Named("there");
        var (plate, peg, rod) = (Box(60, 30, 10).Named("plate"), Box(5, 6, 7).Named("peg"), Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(30))).Named("rod"));
        var bored = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(there))).Named("bored");
        var lid = Node("op.rotate", ("shape", Ref(bored)), ("axis", AxisOf("X")), ("angle", Deg(angle))).Named("lid");
        Selector Round(Node of, Part made)
        {
            var (steps, rule) = (SelectorSteps.Parse(".Where(GeomType.Cylinder)"), made.Faces().Where(f => f.GeometryKind == GeometryKind.Cylinder).ToShapeList());
            return new Selector(Selects.Faces, Ref(of), steps, Expectation.Of(rule, made));
        }

        var results = new Evaluator().Evaluate(Linked(plate, drill, there, bored, rod), Token).GetAwaiter().GetResult();
        var bore = Round(lid, ((PartValue)results[bored.Id]).Part);
        var turn = Node("op.rotate", ("shape", Ref(peg)), ("axis", new Call("axis.of-face", 1, Graphs.Node.Args(("face", bore), ("points", Choice("plus-z"))))), ("angle", Deg(90))).Named("turn");
        var row = Node("op.pattern-line", ("shape", Ref(turn)), ("count", Plain(2)), ("spacing", Mm(100)), ("direction", new Call("axis.of-face", 1, Graphs.Node.Args(("face", bore), ("points", Choice("plus-z")))))).Named("row");
        var fit = Node(Operations.BuiltIn.PlaceAgainst, ("face", Round(rod, ((PartValue)results[rod.Id]).Part)), ("against", bore), ("how", Choice("axes")), ("face-points", Choice("plus-z")), ("against-points", Choice("plus-z"))).Named("fit");
        return Linked(plate, drill, there, bored, lid, peg, turn, row, rod, fit);
    }

    [Fact]
    public async Task An_axis_whose_line_has_turned_past_square_warns_in_the_code_as_in_the_app()
    {
        var (still, turned) = (Bored(3), Bored(120));
        var kept = new List<IReadOnlyList<string>>();
        var words = new List<IReadOnlyList<string>>();
        var built = ExportSweep.Build([CSharpExport.Export(still), CSharpExport.Export(turned)], kept, words: words);
        Assert.Empty(kept[0]);
        // Said by each of the three; a pattern's code asks for its axis at each copy, so it says it at each.
        Assert.Equal(4, words[1].Count(w => w.Contains("a line 60° from the one it was", StringComparison.Ordinal)));
        foreach (var (graph, at) in new[] { (still, 0), (turned, 1) })
        {
            var results = await new Evaluator().Evaluate(graph, Token);
            Assert.True(ExportSweep.Same(results[graph.Nodes[^1].Id], built[at], out var why), why);
            Assert.Equal(at == 0 ? 0 : 3, results.Values.SelectMany(v => v.Warnings).Where(w => !w.IsCarried).Count(w => w.Message.Contains("a line 60° from the one it was", StringComparison.Ordinal)));
        }
    }

    [Fact]
    public async Task Parallel_to_an_edge_a_node_gives_runs_either_way_in_the_code_as_in_the_app()
    {
        var plate = Box(60, 30, 10).Named("plate");
        var rim = Node("select.edges", ("select", new Selector(Selects.Edges, Ref(plate), SelectorSteps.Parse(".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()"), null))).Named("rim");
        var soft = Node("op.fillet", ("edges", new Selector(Selects.Edges, Ref(plate), SelectorSteps.Of([new ParallelStep(Ref(rim))]), null)), ("radius", Mm(1))).Named("soft");
        var graph = Linked(plate, rim, soft);
        var results = await new Evaluator().Evaluate(graph, Token);
        Assert.IsType<PartValue>(results[soft.Id]);
        Assert.True(ExportSweep.Same(results[soft.Id], ExportSweep.Build([CSharpExport.Export(graph)])[0], out var why), why);
    }
}
