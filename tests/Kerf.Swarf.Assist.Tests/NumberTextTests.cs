using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// Numbers and vectors in the tools' text (D8, D9 of docs/format-4.md): every unit; a bare length in the document's unit;
/// a vector as three numbers or expressions; never a decimal comma, so a list of numbers can't be misread.
/// </summary>
public sealed class NumberTextTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    private static (FileWorkspace Workspace, AssistantTools Tools) Empty(NumberUnit? unit = null)
    {
        var w = new FileWorkspace(Graph.Empty with { Settings = new Settings(unit ?? NumberUnit.Millimetre) });
        return (w, new AssistantTools(w));
    }

    private static string Written(FileWorkspace w, int node, string parameter) =>
        Expressions.Write(w.State.Graph, w.State.Graph.Nodes[node].Id, w.State.Graph.Nodes[node].Arguments[parameter]);

    [Theory]
    [InlineData("40 mm", "mm", "40 mm")]
    [InlineData("40", "mm", "40 mm")]
    [InlineData("4 cm", "mm", "4 cm")]
    [InlineData("1.5 in", "mm", "1.5 in")]
    [InlineData("2 in", "in", "2 in")]
    [InlineData("0.1 m", "in", "0.1 m")]
    [InlineData("1 ft", "mm", "1 ft")]
    public async Task A_length_is_read_in_its_unit_and_a_bare_one_in_the_documents(string typed, string document, string written)
    {
        var (w, tools) = Empty(NumberUnit.Find(document));
        await tools.Add("Box", Args(("length", typed)), cancellationToken: Token);
        Assert.Equal(written, Written(w, 0, "length"));
    }

    [Fact]
    public async Task An_angle_is_degrees_and_a_length_unit_for_one_is_refused()
    {
        var (w, tools) = Empty(NumberUnit.Inch);
        await tools.Add("Box", cancellationToken: Token);
        await tools.Add("op.rotate", Args(("angle", "45")), cancellationToken: Token);
        Assert.Equal("45°", Written(w, 1, "angle"));
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.Set("2", Args(("angle", "45 mm")), Token));
        Assert.Contains("takes an angle, not a length", refused.Message);
    }

    [Fact]
    public async Task A_vector_is_three_numbers_or_expressions_and_never_reads_a_decimal_comma()
    {
        var (w, tools) = Empty();
        await tools.Add("value.number", Args(("value", "2 mm")), name: "wall", cancellationToken: Token);
        await tools.Add("Box", cancellationToken: Token);
        await tools.Add("op.move", Args(("by", "(wall * 2, 0.5, min(1 mm, 3 mm))")), cancellationToken: Token);
        Assert.True(Literals.IsVector(w.State.Graph.Nodes[2].Arguments["by"]));
        Assert.Equal("(wall × 2, 0.5 mm, min(1 mm, 3 mm))", Written(w, 2, "by"));
        Assert.Contains("(wall × 2, 0.5 mm, min(1 mm, 3 mm))", await tools.Show(Token));

        // (2,5, 0, 1) is four numbers, never two and a half: refused, and the vector is as it was.
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.Set("3", Args(("by", "(2,5, 0, 1)")), Token));
        Assert.Contains("takes a vector, three numbers or expressions", refused.Message);
        Assert.Equal("(wall × 2, 0.5 mm, min(1 mm, 3 mm))", Written(w, 2, "by"));
        await Assert.ThrowsAsync<AssistException>(() => tools.Set("wall", Args(("value", "2,5")), Token));
    }

    public static TheoryData<string, Func<AssistantTools, Task>> BareInInches => new()
    {
        { "an argument", t => t.Add("Box", Args(("length", "25.4")), cancellationToken: Token) },
        { "an expression", t => t.Add("Box", Args(("length", "2 * 3")), cancellationToken: Token) },
        { "a vector", t => t.Add("op.move", Args(("by", "(1 in, 0, 0 mm)")), cancellationToken: Token) },
        { "a starter's size", t => t.Add("Rectangle", Args(("width", "40")), cancellationToken: Token) },
        { "a sketch's point", t => t.SketchAdd("1", "line extra (0, 0) (10, 0)", Token) },
        { "a sketch's radius", t => t.SketchAdd("1", "circle c (0 mm, 0 mm) 5", Token) },
        { "a sketch's dimension", t => t.SketchAdd("1", "length bottom = 40", Token) },
    };

    [Theory]
    [MemberData(nameof(BareInInches))]
    public async Task In_an_inch_document_the_tools_refuse_a_bare_length_wherever_it_is(string where, Func<AssistantTools, Task> write)
    {
        // An assistant reading 25.4 mm and writing 25.4 back would get 645 mm (owner's ruling on #158): refused, saying so.
        var (w, tools) = Empty(NumberUnit.Inch);
        await tools.Add("Rectangle", Args(("width", "1 in"), ("height", "20 mm")), cancellationToken: Token);
        await tools.Add("Box", cancellationToken: Token);
        var before = w.State.Graph;
        var refused = await Assert.ThrowsAsync<AssistException>(() => write(tools));
        Assert.True(refused.Message.Contains("inches", StringComparison.Ordinal) || refused.Message.Contains("isn't in millimetres", StringComparison.Ordinal), $"{where}: {refused.Message}");
        Assert.Same(before, w.State.Graph);
    }

    [Fact]
    public async Task In_an_inch_document_the_tools_read_units_and_report_in_inches()
    {
        var (w, tools) = Empty(NumberUnit.Inch);
        await tools.Add("Rectangle", Args(("width", "1 in"), ("height", "20 mm")), cancellationToken: Token);
        await tools.SketchAdd("1", "circle c (0.5 in, 5 mm) 0.1 in\nlength bottom = 1 in", Token);
        var box = await tools.Add("Box", Args(("length", "1 in"), ("width", "25.4 mm"), ("height", "2 in")), cancellationToken: Token);
        Assert.Contains("solid, 2 in³", box);
        var described = await tools.Describe("2", Token);
        Assert.StartsWith("This document's lengths are in inches (in).", described);
        Assert.Contains("from (-0.5, -0.5, -1) to (0.5, 0.5, 1) in", described);
        // The sketch's text, as the tools show it, has every length's unit, so what's read can be written back.
        var sketch = await tools.Sketch("1", Token);
        Assert.Contains(" mm, ", sketch);
        Assert.Contains("Entities, where the solve put them (in):", sketch);
    }

    [Fact]
    public async Task A_function_inputs_default_can_be_a_vector()
    {
        var (w, tools) = Empty();
        var made = tools.NewFunction("Peg", ["shape:solid", "at:vector=(0, 0, 5 mm)", "size:length=2 * 3 mm"]);
        Assert.Contains("at (a vector, default (0 mm, 0 mm, 5 mm))", made);
        Assert.Contains("size (a number, a length, default 2 × 3 mm)", made);
        Assert.Equal(new VectorValue(0, 0, 5), w.State.Graph.Functions[0].Inputs[1].DefaultValue);
        Assert.Equal(new NumberValue(6, Dimension.Length), w.State.Graph.Functions[0].Inputs[2].DefaultValue);
        Assert.Throws<AssistException>(() => tools.NewFunction("Bad", ["at:vector=(width, 0, 0)"]));
    }
}
