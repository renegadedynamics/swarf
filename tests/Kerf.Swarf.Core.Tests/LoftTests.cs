using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Loft (owner's order, 16 November 2026): a solid through sketches placed one above another, checked against
/// volumes worked by hand, the loud cases, and the export.</summary>
public sealed class LoftTests
{
    private static async Task<Value> Last(params Row[] rows)
    {
        var results = await new Evaluator().Evaluate(Sheet.Of(rows), TestContext.Current.CancellationToken);
        return results[rows[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    // A sketch placed on XY at a height: an item of the sections list.
    private static Row At(Row sketch, double height) =>
        Row("sketch.place", ("sketch", Ref(sketch)), ("plane", Choice("XY")), ("offset", Mm(height)));

    private static Row Sections(params Row[] items) => Row("value.list").WithBlocks(Block.Of("items", items));

    private static Row LoftRow(bool ruled = false) =>
        Row("op.loft", ("sections", Up), ("ruled", new Literal(new BooleanValue(ruled))), ("result", Choice("New solid")));

    [Fact]
    public async Task A_square_to_a_smaller_square_is_a_frustum()
    {
        var big = Row("sketch.rectangle", ("width", Mm(20)), ("height", Mm(20)));
        var small = Row("sketch.rectangle", ("width", Mm(10)), ("height", Mm(10)));
        var part = PartOf(await Last(big, small, Sections(At(big, 0), At(small, 10)), LoftRow()));
        // A square frustum: h/3 (A₁ + A₂ + √(A₁A₂)).
        Assert.Equal(10.0 / 3 * (400 + 100 + 200), part.Volume, 6);
    }

    [Fact]
    public async Task Through_three_circles_ruled_is_two_cone_frusta_and_smooth_is_not()
    {
        var wide = Row("sketch.circle", ("radius", Mm(10)));
        var narrow = Row("sketch.circle", ("radius", Mm(5)));
        Row[] Rows(bool ruled) => [wide, narrow, Sections(At(wide, 0), At(narrow, 10), At(wide, 20)), LoftRow(ruled)];
        var ruled = PartOf(await Last(Rows(true)));
        Assert.Equal(2 * Math.PI * 10 / 3 * (100 + 50 + 25), ruled.Volume, 6);
        var smooth = PartOf(await Last(Rows(false)));
        Assert.NotEqual(ruled.Volume, smooth.Volume, 3); // curved through the waist, not straight
        Assert.True(smooth.IsValid);
    }

    [Fact]
    public async Task Fewer_than_two_sections_or_a_solid_among_them_is_an_error()
    {
        var circle = Row("sketch.circle", ("radius", Mm(5)));
        Assert.Contains("at least two sections", Assert.IsType<ErrorValue>(await Last(circle, Sections(At(circle, 0)), LoftRow())).Message);
        var box = Box(4, 4, 4);
        var mixed = await Last(circle, box, Sections(At(circle, 0), Row("op.move", ("shape", Ref(box)), ("offset", Vector(0, 0, 10)))), LoftRow());
        Assert.Contains("Sections must all be sketches; item 1 is solid", Assert.IsType<ErrorValue>(mixed).Message);
    }

    [Fact]
    public async Task Sections_with_different_numbers_of_holes_are_refused_saying_so()
    {
        var square = Row("sketch.rectangle", ("width", Mm(20)), ("height", Mm(20)));
        var hole = Row("sketch.circle", ("radius", Mm(3)));
        var holed = Row("sketch.cut", ("sketch", Ref(square)), ("tool", Ref(hole)));
        var value = await Last(square, hole, holed, Sections(At(holed, 0), At(square, 10)), LoftRow());
        Assert.StartsWith("The sections can't be lofted:", Assert.IsType<ErrorValue>(value).Message);
    }

    [Fact]
    public async Task It_exports_as_Kerfs_Loft_and_gives_the_sheets_result()
    {
        var big = Row("sketch.rectangle", ("width", Mm(20)), ("height", Mm(20)));
        var small = Row("sketch.circle", ("radius", Mm(5)));
        var sheet = Sheet.Of(big, small, Sections(At(big, 0), At(small, 15)), LoftRow());
        var expected = PartOf((await new Evaluator().Evaluate(sheet, TestContext.Current.CancellationToken))[sheet.Rows[^1].Id]);
        var code = CSharpExport.Export(sheet);
        Assert.Contains("Loft(", code);
        Assert.Equal(expected.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(code)).Volume, 9);
    }
}
