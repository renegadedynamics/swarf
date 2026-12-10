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
        var fault = Kerf.Swarf.Core.KerfMarks.DiagnosticOf(new NullReferenceException("planted in a test"));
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
        var fault = Kerf.Swarf.Core.KerfMarks.DiagnosticOf(new NullReferenceException("planted in a test"));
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

    private static Node Move(Argument shape, double x) => Op("op.move", ("shape", shape), ("by", Core.Operations.Literals.Vector(x, 0, 0)));

    private static Node FaultedRow(Node cube, string name) =>
        Op("op.pattern-line", ("shape", new NodeReference(cube.Id)), ("count", new Literal(new NumberValue(4, Dimension.None))), ("spacing", Mm(5)),
           ("spacing-is", new Literal(new ChoiceValue("between"))), ("result", new Literal(new ChoiceValue("new")))).WithName(name);

    private static IDisposable FaultOnFirstBoolean(Diagnostic fault) =>
        KerfSeam.Faults((site, n) => site == "boolean" && n == 1 ? [Diagnostic.Error(new DiagnosticCode("boolean.failed"), "The Boolean failed."), fault] : null);

    // Every way a value holds another: a list, a list of lists, a group holding a list. The node holding it and a Join made
    // from it carry the row's grave warning, raised at the row, and an export of the Join and Check fit of it name the row;
    // the problems list says it once (the review of kerf/offline-14, whose own case was the list).
    [Theory]
    [InlineData("list")]
    [InlineData("list of lists")]
    [InlineData("group holding a list")]
    public async Task A_grave_warning_goes_through_what_holds_a_value_to_what_is_made_from_it(string holding)
    {
        var fault = Kerf.Swarf.Core.KerfMarks.DiagnosticOf(new NullReferenceException("planted in a test"));
        var cube = Op("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)), ("align", new Literal(new ChoiceValue("centre"))));
        var row = FaultedRow(cube, "row");
        var other = Op("part.box", ("length", Mm(3)), ("width", Mm(3)), ("height", Mm(3)));
        var inner = Op("value.list").WithBlocks(Block.Of("items", Move(new NodeReference(row.Id), 100), Move(new NodeReference(other.Id), 200)));
        var holder = holding switch
        {
            "list" => inner,
            "list of lists" => Op("value.list").WithBlocks(Block.Of("items", inner)),
            _ => Op("value.group").WithBlocks(Block.Of("nodes", inner)),
        };
        var apart = Move(new NodeReference(other.Id), 50);
        var join = Op("op.join", ("target", new NodeReference(apart.Id)), ("tool", new NodeReference(holder.Id)));
        using (FaultOnFirstBoolean(fault))
        {
            var w = new FileWorkspace(Graph.Of(cube, row, other, holder, apart, join));
            await new AssistantTools(w).Check(Token);
            var s = w.State;
            // The holder carries it as its own, so its row and the inspector mark it; and the Join made from it.
            Assert.Contains(s.ResultOf(holder.Id)!.Warnings, n => n.Grave && n.RaisedAt == row.Id);
            // What is made from it: the Join (a Join takes a list or a group as its tool, not a list of lists, which is
            // exported and fit-checked itself).
            var made = holding == "list of lists" ? holder.Id : join.Id;
            if (made == join.Id)
            {
                Assert.IsType<PartValue>(s.ResultOf(join.Id));
                Assert.Contains(s.ResultOf(join.Id)!.Warnings, n => n.Grave && n.RaisedAt == row.Id);
            }

            // Said once, where it was raised.
            Assert.Equal(row.Id, Assert.Single(Problems.Of(s).Items, p => p.Grave).Node);
            Assert.StartsWith("On row (", Exports.Write(s, Core.Export.ShapeFormat.Stl, made, cancellationToken: Token).Warnings[0].Message, StringComparison.Ordinal);
            Assert.StartsWith("On row (", Assert.Single(FitChecks.Run(s, 0.2, made, cancellationToken: Token).Grave).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Two_like_grave_warnings_raised_at_two_nodes_are_two_each_named()
    {
        // Two faulted patterns of like cubes, in the same words, joined: each origin is named, never merged into one.
        var fault = Kerf.Swarf.Core.KerfMarks.DiagnosticOf(new NullReferenceException("planted in a test"));
        var cube = Op("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)), ("align", new Literal(new ChoiceValue("centre"))));
        var first = FaultedRow(cube, "first");
        var second = FaultedRow(cube, "second");
        var lifted = Move(new NodeReference(second.Id), 0);
        var raised = Op("op.move", ("shape", new NodeReference(lifted.Id)), ("by", Core.Operations.Literals.Vector(0, 0, 50)));
        var join = Op("op.join", ("target", new NodeReference(first.Id)), ("tool", new NodeReference(raised.Id)));
        // Every Boolean faults: each row's overlap check meets it, in the same words.
        using (KerfSeam.Faults((site, n) => site == "boolean" ? [Diagnostic.Error(new DiagnosticCode("boolean.failed"), "The Boolean failed."), fault] : null))
        {
            var w = new FileWorkspace(Graph.Of(cube, first, second, lifted, raised, join));
            await new AssistantTools(w).Check(Token);
            var s = w.State;
            var carried = s.ResultOf(join.Id)!.Warnings.Where(n => n.Grave && (n.RaisedAt == first.Id || n.RaisedAt == second.Id)).ToList();
            Assert.Equal(2, carried.Count);
            Assert.Equal(carried[0].Message, carried[1].Message); // the same words, two origins
            var notes = Exports.Write(s, Core.Export.ShapeFormat.Stl, join.Id, cancellationToken: Token).Warnings.Where(n => n.Grave).Select(n => n.Message).ToList();
            Assert.Contains(notes, m => m.StartsWith("On first (", StringComparison.Ordinal));
            Assert.Contains(notes, m => m.StartsWith("On second (", StringComparison.Ordinal));
            var fit = FitChecks.Run(s, 0.2, join.Id, cancellationToken: Token).Grave.Select(n => n.Message).ToList();
            Assert.Contains(fit, m => m.StartsWith("On first (", StringComparison.Ordinal));
            Assert.Contains(fit, m => m.StartsWith("On second (", StringComparison.Ordinal));
        }
    }
}
