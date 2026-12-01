using Kerf.Swarf.Core;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// A check made after a node built that met a bug in Kerf keeps the node's result with a warning as serious as an error
/// (the owner's ruling of 1 December 2026, C10), said so wherever warnings are said in words: the problems list and its
/// count, a hover's and the inspector's words, the assistants' check and description, and the command line, which prints
/// the assistants' check. The fault is planted where Swarf reads Kerf's result (KerfSeam.Faults), as no input is known to
/// make Kerf fault.
/// </summary>
public sealed class GraveWarningTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Node Op(string id, params (string, Argument)[] args) => Node.Create(id, Registry.Default.Find(id)!.Version, args);

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    [Fact]
    public async Task A_patterns_check_that_met_a_bug_is_said_as_seriously_as_an_error_in_every_word_surface()
    {
        var fault = Diagnostic.FromException(new NullReferenceException("planted in a test"));
        var cube = Op("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)), ("align", new Literal(new ChoiceValue("centre"))));
        var row = Op("op.pattern-line", ("shape", new NodeReference(cube.Id)), ("count", new Literal(new NumberValue(4, Dimension.None))), ("spacing", Mm(5)),
                     ("spacing-is", new Literal(new ChoiceValue("between"))), ("result", new Literal(new ChoiceValue("new"))));
        using (KerfSeam.Faults((site, n) => site == "boolean" && n == 1 ? [Diagnostic.Error(new DiagnosticCode("boolean.failed"), "The Boolean failed."), fault] : null))
        {
            var w = new FileWorkspace(Graph.Of(cube, row));
            var tools = new AssistantTools(w);
            var check = await tools.Check(Token);
            var value = w.ResultOf(row.Id);
            Assert.IsType<PartValue>(value); // the pattern is kept

            var grave = Assert.Single(value!.Warnings, n => n.Grave);
            Assert.StartsWith($"{NodeText.GraveLabel}: This pattern's copies overlap each other: their joined volume is less than theirs together. Which of them do, and what stands them apart, isn't known", NodeText.Explained(grave), StringComparison.Ordinal);
            Assert.Contains($"Kerf: While Swarf tried ", NodeText.Explained(grave), StringComparison.Ordinal);
            Assert.EndsWith(fault.Message, NodeText.Explained(grave), StringComparison.Ordinal);

            var problems = Problems.Of(w.State);
            var problem = Assert.Single(problems.Items, p => p.Grave);
            Assert.True(problem.Serious);
            Assert.Equal(KerfFaults.Interrupted, problem.Code);
            Assert.Equal("1 warning as serious as an error", problems.Counted);

            // The assistants' check, which the command line's `swarf check` prints.
            Assert.Contains("WARNING, AS SERIOUS AS AN ERROR, at ", check, StringComparison.Ordinal);
            Assert.Contains("This pattern's copies overlap each other: their joined volume is less than theirs together. Which of them do, and what stands them apart, isn't known: a check on it met a bug in Kerf. Report Kerf's fault. (swarf.search-interrupted)", check, StringComparison.Ordinal);
            Assert.Contains(fault.Message, check, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_grave_warning_never_vanishes_downstream_in_an_export_or_check_fit_of_what_is_made_from_it()
    {
        // The faulted pattern, joined to a box apart from it: the Join exported and fit-checked, and the whole model (its
        // result, the Join) exported. Each says the pattern's grave warning first, naming the pattern.
        var fault = Diagnostic.FromException(new NullReferenceException("planted in a test"));
        var cube = Op("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)), ("align", new Literal(new ChoiceValue("centre"))));
        var row = Op("op.pattern-line", ("shape", new NodeReference(cube.Id)), ("count", new Literal(new NumberValue(4, Dimension.None))), ("spacing", Mm(5)),
                     ("spacing-is", new Literal(new ChoiceValue("between"))), ("result", new Literal(new ChoiceValue("new")))).WithName("row");
        var block = Op("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)));
        var moved = Op("op.move", ("shape", new NodeReference(block.Id)), ("by", Core.Operations.Literals.Vector(0, 40, 0)));
        var join = Op("op.join", ("target", new NodeReference(row.Id)), ("tool", new NodeReference(moved.Id)));
        using (KerfSeam.Faults((site, n) => site == "boolean" && n == 1 ? [Diagnostic.Error(new DiagnosticCode("boolean.failed"), "The Boolean failed."), fault] : null))
        {
            var w = new FileWorkspace(Graph.Of(cube, row, block, moved, join));
            var tools = new AssistantTools(w);
            await tools.Check(Token);
            var s = w.State;
            Assert.IsType<PartValue>(s.ResultOf(join.Id));
            Assert.Contains(s.ResultOf(join.Id)!.Warnings, n => n.Grave); // carried to what is made from it

            // Said once in the problems list, where it was raised.
            Assert.Single(Problems.Of(s).Items, p => p.Grave);

            var file = Exports.Write(s, Core.Export.ShapeFormat.Stl, join.Id, cancellationToken: Token);
            var first = file.Warnings[0];
            Assert.True(first.Grave);
            Assert.StartsWith("On row (", first.Message, StringComparison.Ordinal);
            Assert.Contains("This pattern's copies overlap each other", first.Message, StringComparison.Ordinal);

            var whole = Exports.Write(s, Core.Export.ShapeFormat.ThreeMf, cancellationToken: Token);
            Assert.True(whole.Warnings[0].Grave);
            Assert.StartsWith("On row (", whole.Warnings[0].Message, StringComparison.Ordinal);

            var fit = FitChecks.Run(s, 0.2, join.Id, cancellationToken: Token);
            Assert.StartsWith("On row (", Assert.Single(fit.Grave).Message, StringComparison.Ordinal);
            Assert.Contains("WARNING, AS SERIOUS AS AN ERROR: On row (", FitChecks.Text(fit, id => id.ToString()), StringComparison.Ordinal);
        }
    }
}
