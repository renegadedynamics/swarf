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
}
