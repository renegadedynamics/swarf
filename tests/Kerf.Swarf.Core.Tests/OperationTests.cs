using Kerf;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Every built-in operation, through the evaluator, against the same Kerf.Modeling call made directly: Swarf's result
/// must be Kerf's, to the last digit. Volumes worked by hand where that's easy.
/// </summary>
public sealed class OperationTests
{
    private static async Task<Value> Last(params Row[] rows)
    {
        var results = await new Evaluator().Evaluate(Sheet.Of(rows), TestContext.Current.CancellationToken);
        return results[rows[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    [Fact]
    public void Every_choice_lists_its_options_and_its_default_is_one_of_them()
    {
        // Choices drive the inspector's lists and the checking of a choice; null ones once slipped through, unchecked.
        foreach (var op in Kerf.Swarf.Core.Operations.BuiltIn.All)
        {
            foreach (var p in op.Parameters.Where(p => p.Kind == ValueKind.Choice))
            {
                Assert.True(p.Choices is { Count: > 0 }, $"{op.Id}'s {p.Name} has no choices");
                Assert.Contains(((ChoiceValue)p.Default!).Choice, p.Choices!);
            }
        }
    }

    [Fact]
    public async Task An_unknown_choice_is_an_error_saying_what_the_choices_are()
    {
        var v = await Last(Box(30, 20, 10), Row("op.rotate", ("shape", Up), ("axis", Choice("W")), ("angle", Deg(30))));
        Assert.Contains("must be one of X, Y, Z", Assert.IsType<ErrorValue>(v).Message);
    }

    [Fact]
    public async Task A_number_is_its_value_with_its_unit()
    {
        var v = await Last(Row("value.number", ("value", Deg(30))));
        Assert.Equal(new NumberValue(30, Dimension.Angle), v);
    }

    [Fact]
    public async Task The_primitives_have_their_volumes()
    {
        Assert.Equal(6000, PartOf(await Last(Box(30, 20, 10))).Volume, 6);
        Assert.Equal(Math.PI * 25 * 10, PartOf(await Last(Row("part.cylinder", ("radius", Mm(5)), ("height", Mm(10))))).Volume, 6);
        Assert.Equal(4.0 / 3 * Math.PI * 125, PartOf(await Last(Row("part.sphere", ("radius", Mm(5))))).Volume, 3);
    }

    [Fact]
    public async Task Move_offsets_and_rotate_turns()
    {
        var box = Box(30, 20, 10);
        var moved = PartOf(await Last(box, Row("op.move", ("shape", Up), ("offset", Vector(10, 0, 5)))));
        Assert.Equal(-5, moved.Shape.Bounds().Min.X, 6);
        Assert.Equal(0, moved.Shape.Bounds().Min.Z, 6);

        var rotated = PartOf(await Last(box, Row("op.rotate", ("shape", Up), ("axis", Choice("Z")), ("angle", Deg(90)))));
        var b = rotated.Shape.Bounds();
        Assert.Equal(20, b.Max.X - b.Min.X, 6);
        Assert.Equal(30, b.Max.Y - b.Min.Y, 6);
    }

    [Fact]
    public async Task The_Booleans_are_Kerfs()
    {
        var box = Box(30, 20, 10);
        var tool = Row("part.cylinder", ("radius", Mm(5)), ("height", Mm(30))).Named("hole");
        Part kBox = new Box(30, 20, 10);
        Part kTool = new Cylinder(5, 30);

        var union = PartOf(await Last(tool, box, Row("op.union", ("shape", Up), ("tool", Ref(tool)))));
        var cut = PartOf(await Last(tool, box, Row("op.cut", ("shape", Up), ("tool", Ref(tool)))));
        var common = PartOf(await Last(tool, box, Row("op.intersect", ("shape", Up), ("tool", Ref(tool)))));

        Assert.Equal(kBox.Add(kTool).Value.Volume, union.Volume);
        Assert.Equal(6000 - Math.PI * 25 * 10, cut.Volume, 6);
        Assert.Equal(kBox.Subtract(kTool).Value.Volume, cut.Volume);
        Assert.Equal(Math.PI * 25 * 10, common.Volume, 6);
    }

    [Fact]
    public async Task Fillet_and_chamfer_of_selected_edges_are_Kerfs()
    {
        var box = Box(30, 20, 10);
        Part kBox = new Box(30, 20, 10);
        var top = kBox.Edges().GroupBy(Axis.Z).Last();

        var fillet = PartOf(await Last(box, Row("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(2)))));
        var chamfer = PartOf(await Last(box, Row("op.chamfer", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("length", Mm(2)))));

        Assert.Equal(Kerf.Modeling.Operations.Fillet(kBox, top, 2).Value.Volume, fillet.Volume);
        Assert.Equal(Kerf.Modeling.Operations.Chamfer(kBox, top, 2).Value.Volume, chamfer.Volume);
        Assert.True(fillet.IsValid && chamfer.IsValid);
    }

    [Fact]
    public async Task Extrude_raises_a_face_into_a_solid()
    {
        var box = Box(30, 20, 10);
        var top = Row("select.faces", ("shape", Up), ("group", Choice("Z")), ("pick", Choice("last")));
        var extrusion = PartOf(await Last(box, top, Row("op.extrude", ("faces", Up), ("distance", Mm(5)))));
        Assert.Equal(30 * 20 * 5, extrusion.Volume, 6);
        Assert.Equal(5, extrusion.Shape.Bounds().Min.Z, 6);
    }

    [Theory]
    [InlineData("select.edges", "any", "none", "none", 12)]
    [InlineData("select.edges", "line", "none", "none", 12)]
    [InlineData("select.edges", "any", "Z", "none", 4)]
    [InlineData("select.edges", "any", "none", "Z", 4)]
    [InlineData("select.faces", "plane", "none", "none", 6)]
    [InlineData("select.faces", "any", "none", "Z", 1)]
    public async Task Selectors_select_what_Kerfs_selector_language_does(string selector, string type, string parallel, string group, int count)
    {
        var v = await Last(Box(30, 20, 10), Row(selector, ("shape", Up), ("type", Choice(type)), ("parallel", Choice(parallel)), ("group", Choice(group))));
        Assert.Equal(count, v switch { EdgesValue e => e.Edges.Count, FacesValue f => f.Faces.Count, _ => -1 });
    }

    [Fact]
    public async Task A_selector_that_selects_nothing_is_an_error_not_an_empty_selection()
    {
        // Loud, not wrong: a fillet of no edges would quietly do nothing.
        var v = await Last(Box(30, 20, 10), Row("select.edges", ("shape", Up), ("type", Choice("circle"))));
        Assert.Equal("swarf.selects-nothing", Assert.IsType<ErrorValue>(v).Code);
    }
}
