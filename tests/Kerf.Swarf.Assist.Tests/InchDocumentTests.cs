using Kerf.Swarf.Core;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>A document in inches said as one in millimetres is (the review of 23 December 2026): a warning counted once, a
/// limit taken as it is said, a place with its unit.</summary>
public sealed class InchDocumentTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Node Op(string id, params (string, Argument)[] args) => Node.Create(id, Registry.Default.Find(id)!.Version, args);

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Cube(double size) => Op("part.box", ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(size)));

    private static Graph In(NumberUnit unit, params Node[] nodes) => Graph.Of(nodes) is var g ? g with { Settings = g.Settings with { Length = unit } } : null!;

    public static TheoryData<string> Units() => ["mm", "in", "ft"];

    /// <summary>A grave warning a list carries from its item is one warning in any unit, to Check fit and an export.</summary>
    [Theory]
    [MemberData(nameof(Units))]
    public async Task AGraveWarningInAListIsSaidOnce(string key)
    {
        var unit = NumberUnit.Find(key)!;
        var fault = KerfMarks.DiagnosticOf(new NullReferenceException("planted 3 in a test"));
        var cube = Op("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)), ("align", new Literal(new ChoiceValue("centre"))));
        var row = Op("op.pattern-line", ("shape", new NodeReference(cube.Id)), ("count", new Literal(new NumberValue(4, Dimension.None))), ("spacing", Mm(5)),
            ("spacing-is", new Literal(new ChoiceValue("between"))), ("result", new Literal(new ChoiceValue("new")))).WithName("row");
        var list = Op("value.list").WithBlocks(Block.Of("items", Op("op.move", ("shape", new NodeReference(row.Id)), ("by", Literals.Vector(100, 0, 0)))));
        using (KerfSeam.Faults((site, n) => site == "boolean" && n == 1 ? [Diagnostic.Error(new DiagnosticCode("boolean.failed"), "The Boolean failed."), fault] : null))
        {
            var workspace = new FileWorkspace(In(unit, cube, row, list));
            await new AssistantTools(workspace).Check(Token);
            Assert.Single(FitChecks.Run(workspace.State, 0.2, list.Id, cancellationToken: Token).Grave);
            Assert.Single(Exports.Write(workspace.State, ShapeFormat.Stl, list.Id, cancellationToken: Token).Warnings, w => w.Grave);
        }
    }

    /// <summary>The least export tolerance said in the refusal of a finer one is taken when it is typed.</summary>
    [Theory]
    [MemberData(nameof(Units))]
    public async Task TheLeastToleranceIsTakenAsItIsSaid(string key)
    {
        var unit = NumberUnit.Find(key)!;
        var box = Cube(10);
        var graph = In(unit, box);
        graph = graph with { Settings = graph.Settings with { Export = graph.Settings.Export with { Tolerance = Mm(0.0005) } } };
        var workspace = new FileWorkspace(graph);
        await new AssistantTools(workspace).Check(Token);
        var refused = Assert.Throws<ShapeExportException>(() => Exports.Write(workspace.State, ShapeFormat.Stl, box.Id, cancellationToken: Token)).In(unit);
        foreach (var said in new[] { After(refused.Try!, "tolerance of "), After(InWords.In(graph.Settings.Export.Unmet, unit)!, "until it is ") })
        {
            var typed = Assert.IsType<Literal>(Expressions.ParseField(graph, null, said, Dimension.Length).Argument);
            Assert.Null(ExportSettings.Problem("tolerance", typed));
        }

        string After(string words, string before) => words[(words.IndexOf(before, StringComparison.Ordinal) + before.Length)..].Split(' ') is [var figure, var named, ..] ? $"{figure} {named}" : "";
    }

    /// <summary>A gap at the limit reads as the limit does, a unit is taken in any case, and one past the limit is refused
    /// for its size.</summary>
    [Fact]
    public async Task AGapReadsWithinTheLimitItIsGivenTo()
    {
        var tools = new AssistantTools(new FileWorkspace(In(NumberUnit.Inch, Cube(10).WithName("a"))));
        Assert.Contains("a least gap of 0.19685 in.", await tools.FitCheck(gap: "5 mm", cancellationToken: Token));
        Assert.Contains("a least gap of 0.19685 in.", await tools.FitCheck(gap: "0.19685 in", cancellationToken: Token));
        Assert.Contains("a least gap of 0.1 in.", await tools.FitCheck(gap: "0.1 IN", cancellationToken: Token));
        Assert.Contains("a least gap of 0.007875 in.", await tools.FitCheck(gap: "0.2MM", cancellationToken: Token));
        Assert.Equal("gap can't be \"0.2 IN\": the least gap must be from 0 in to 0.19685 in; it is 0.2 in.",
            (await Assert.ThrowsAsync<AssistException>(() => tools.FitCheck(gap: "0.2 IN", cancellationToken: Token))).Message);
        Assert.StartsWith("gap is a length with its unit, from 0 to 0.19685 in, such as 0.0079 in, not",
            (await Assert.ThrowsAsync<AssistException>(() => tools.FitCheck(gap: "lots", cancellationToken: Token))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void APictureSaysWhereASurfacesOutIsInTheDocumentsUnit()
    {
        // A cube's sides, the first's middle 127 mm from the origin.
        var surface = SurfaceValue.From(new Kerf.Modeling.Box(254, 254, 254).Shells()[0]).Shown;
        Assert.Contains("at (-127, 0, 0) mm: ", Pictures.Draw(surface, length: NumberUnit.Millimetre).Note!, StringComparison.Ordinal);
        Assert.Contains("at (-5, 0, 0) in: ", Pictures.Draw(surface, length: NumberUnit.Inch).Note!, StringComparison.Ordinal);
    }

    /// <summary>Words no one said in the document's unit reach an assistant as they read in millimetres.</summary>
    [Fact]
    public void WhatIsMissedReadsInMillimetresToAnAssistant()
    {
        var was = InWords.Left;
        InWords.Left = null;
        try
        {
            var missed = $"It is {InWords.Figure(25.4, "25.4")} mm.";
            Assert.Equal("It is 25.4 mm.", new Chat.ToolOutcome(missed).Text);
            Assert.Equal("It is 25.4 mm.", new AssistException(missed).Message);
        }
        finally
        {
            InWords.Left = was;
        }
    }
}
