using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Text (owner's order, 16 November 2026): the letters as a sketch, to emboss or engrave; what can be checked
/// by hand (sizes scale areas by their square, holes are holes), the loud cases, and the export.</summary>
public sealed class TextTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    private static Node TextNode(string text, double size = 10, string font = "Liberation Sans") =>
        Node("sketch.text", ("text", new Literal(new TextValue(text))), ("size", Mm(size)), ("font", new Literal(new TextValue(font))));

    private static Sketch SketchOf(Value v) => v is SketchValue s ? s.Sketch : throw new Xunit.Sdk.XunitException($"Not a sketch: {v}");

    [Fact]
    public async Task Twice_the_size_is_four_times_the_area()
    {
        var small = SketchOf(await Last(TextNode("Swarf", 10)));
        var large = SketchOf(await Last(TextNode("Swarf", 20)));
        Assert.True(small.Area > 0);
        Assert.Equal(4, large.Area / small.Area, 6);
    }

    [Fact]
    public async Task An_o_has_its_hole_and_an_l_has_none()
    {
        var o = SketchOf(await Last(TextNode("o"))).Faces().Single();
        var l = SketchOf(await Last(TextNode("l"))).Faces().Single();
        Assert.Equal(2, o.Wires().Count); // the outline and the hole
        Assert.Single(l.Wires());
    }

    [Fact]
    public async Task A_font_that_isnt_there_is_replaced_and_said()
    {
        var value = await Last(TextNode("Swarf", font: "No Such Font"));
        Assert.IsType<SketchValue>(value);
        Assert.NotEmpty(value.Warnings);
    }

    [Fact]
    public async Task Empty_text_and_a_character_the_font_lacks_are_errors()
    {
        Assert.Equal("font.text-empty", Assert.IsType<ErrorValue>(await Last(TextNode(""))).Code);
        Assert.Equal("font.missing-glyph", Assert.IsType<ErrorValue>(await Last(TextNode("\U0001F600"))).Code);
    }

    [Fact]
    public async Task Engraved_into_a_box_it_takes_its_area_times_its_depth()
    {
        // 1 mm deep into the top of a 60 × 20 × 5 box: the box less the letters' area × 1 mm.
        var box = Box(60, 20, 5);
        var text = TextNode("Swarf");
        var onTop = Node("sketch.place", ("sketch", Up), ("plane", PlaneOf("XY", 2.5)));
        var engraved = Node("op.extrude", ("profile", Up), ("distance", Mm(1)), ("result", Choice("cut")), ("target", Ref(box)));
        var letters = SketchOf(await Last(text));
        var part = Assert.IsType<PartValue>(await Last(box, text, onTop, engraved)).Part;
        Assert.Equal(60 * 20 * 5 - letters.Area * 1, part.Volume, 4);
    }

    [Fact]
    public async Task It_exports_as_Kerfs_MakeText_and_gives_the_graphs_result()
    {
        var graph = Linked(Node("sketch.text", ("text", new Literal(new TextValue("Kerf"))), ("size", Mm(12)), ("style", Choice("bold")), ("across", Choice("left"))),
                             Node("op.extrude", ("profile", Up), ("distance", Mm(2))));
        var expected = ((PartValue)(await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]).Part;
        var code = CSharpExport.Export(graph);
        Assert.Contains("Text.Make(\"Kerf\", 12.0, new ModelTextOptions { Font = \"Liberation Sans\", FontStyle = Kerf.Fonts.FontStyle.Bold", code);
        Assert.Equal(expected.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(code)).Volume, 9);
    }
}
