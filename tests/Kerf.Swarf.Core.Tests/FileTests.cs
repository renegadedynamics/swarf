using Kerf;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>The <c>.swarf</c> file (C13): it round-trips, old versions keep loading, and bad files say why.</summary>
public sealed class FileTests
{
    /// <summary>A sheet with every kind of argument: numbers in each unit, choices, a vector, names, references, the
    /// row above and an inline call.</summary>
    private static Sheet Everything()
    {
        var width = Row("value.number", ("value", Mm(30))).Named("width");
        var turn = Row("value.number", ("value", Deg(15))).Named("turn");
        var box = Row("part.box", ("length", Ref(width)), ("width", Mm(20)), ("height", Mm(10))).Named("block");
        var fillet = Row("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(2)));
        var rotated = Row("op.rotate", ("shape", Up), ("axis", Choice("Z")), ("angle", Ref(turn)));
        var moved = Row("op.move", ("shape", Up), ("offset", Vector(1.5, -2, 0.25)));
        return Sheet.Of(width, turn, box, fillet, rotated, moved);
    }

    [Fact]
    public async Task A_sheet_survives_writing_and_reading_and_gives_the_same_result()
    {
        var sheet = Everything();
        var json = SheetFile.Write(sheet);
        var read = SheetFile.Read(json);

        Assert.Equal(json, SheetFile.Write(read));
        Assert.Equal(sheet.Rows.Select(r => (r.Id, r.Name, r.Operation)), read.Rows.Select(r => (r.Id, r.Name, r.Operation)));

        var token = TestContext.Current.CancellationToken;
        var a = (PartValue)(await new Evaluator().Evaluate(sheet, token))[sheet.Rows[^1].Id];
        var b = (PartValue)(await new Evaluator().Evaluate(read, token))[read.Rows[^1].Id];
        Assert.Equal(a.Part.Volume, b.Part.Volume);
    }

    [Fact]
    public void The_file_is_readable_JSON_with_units_and_ids()
    {
        var json = SheetFile.Write(Everything());
        Assert.Contains("\"format\": \"swarf\"", json);
        Assert.Contains("\"version\": 2", json);
        Assert.Contains("\"unit\": \"mm\"", json);
        Assert.Contains("\"unit\": \"deg\"", json);
        Assert.Contains("\"shape\": \"above\"", json);
        Assert.Contains("\"call\": \"select.edges\"", json);
        Assert.DoesNotContain("volume", json, StringComparison.OrdinalIgnoreCase); // results are never saved
    }

    /// <summary>Format version 1, written by hand: it must always load (C13: a loader for every older version).</summary>
    private const string Version1 = """
        {
          "format": "swarf",
          "version": 1,
          "rows": [
            { "id": "w0000001", "name": "width", "operation": "value.number", "version": 1,
              "arguments": { "value": { "number": 30, "unit": "mm" } } },
            { "id": "b0000002", "operation": "part.box", "version": 1,
              "arguments": { "length": { "row": "w0000001" }, "width": { "number": 20, "unit": "mm" }, "height": { "number": 10, "unit": "mm" } } },
            { "id": "f0000003", "operation": "op.fillet", "version": 1,
              "arguments": {
                "shape": "above",
                "edges": { "call": "select.edges", "version": 1, "arguments": { "shape": "above", "group": { "choice": "Z" }, "pick": { "choice": "last" } } },
                "radius": { "number": 2, "unit": "mm" } } }
          ]
        }
        """;

    [Fact]
    public async Task A_version_1_file_loads_and_gives_Kerfs_result()
    {
        var sheet = SheetFile.Read(Version1);
        var result = (PartValue)(await new Evaluator().Evaluate(sheet, TestContext.Current.CancellationToken))[new RowId("f0000003")];
        Part box = new Box(30, 20, 10);
        Assert.Equal(Kerf.Modeling.Operations.Fillet(box, box.Edges().GroupBy(Axis.Z).Last(), 2).Value.Volume, result.Part.Volume);
    }

    [Theory]
    [InlineData("not json", "isn't valid JSON")]
    [InlineData("""{ "format": "other", "version": 1, "rows": [] }""", "\"format\" isn't \"swarf\"")]
    [InlineData("""{ "format": "swarf", "version": 99, "rows": [] }""", "newer than this Swarf reads")]
    [InlineData("""{ "format": "swarf", "version": 1 }""", "\"rows\" is missing")]
    [InlineData("""{ "format": "swarf", "version": 1, "rows": [ { "id": "a", "version": 1, "arguments": {} } ] }""", "row 1: \"operation\" is missing")]
    [InlineData("""{ "format": "swarf", "version": 1, "rows": [ { "id": "a", "operation": "part.box", "version": 1, "arguments": {} }, { "id": "a", "operation": "part.box", "version": 1, "arguments": {} } ] }""", "used by an earlier row")]
    [InlineData("""{ "format": "swarf", "version": 1, "rows": [ { "id": "a", "operation": "part.box", "version": 1, "arguments": { "length": { "number": 1, "unit": "inch" } } } ] }""", "unknown unit \"inch\"")]
    public void A_bad_file_says_where_and_why(string json, string expected)
    {
        var e = Assert.Throws<SheetFileException>(() => SheetFile.Read(json));
        Assert.Contains(expected, e.Message);
    }

    [Fact]
    public void A_result_cant_be_written_as_a_literal()
    {
        // Shapes are results, recalculated on loading, never saved (C13).
        var row = Row("op.move", ("shape", new Literal(new PartValue(new Box(1, 1, 1)))));
        Assert.Throws<InvalidOperationException>(() => SheetFile.Write(Sheet.Of(row)));
    }
}
