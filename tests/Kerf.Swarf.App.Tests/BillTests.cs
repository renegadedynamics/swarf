using System.Globalization;
using System.Text;
using Kerf.Swarf.Core;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.App.Tests.Assembled;

namespace Kerf.Swarf.App.Tests;

/// <summary>A bill of materials (C33): what is one kind of part and what isn't, that a doubtful count is said, and the CSV it is written as.</summary>
public sealed class BillTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Node Bill(Node of) => N(BuiltIn.BillId, ("assembly", Ref(of))).WithName("bill");

    private static async Task<BillValue> Made(params Node[] nodes)
    {
        var bill = Bill(nodes[^1]);
        var value = (await new Evaluator().Evaluate(Graph.Of([.. nodes, bill]), Token))[bill.Id];
        return value as BillValue ?? throw new Xunit.Sdk.XunitException(((ErrorValue)value).Message);
    }

    private static string[] Rows(BillValue bill) => [.. bill.Rows.Select(r => $"{r.Name} {r.Parts.Count}")];

    [Fact]
    public async Task Parts_are_one_kind_by_shape_name_and_colour_however_they_are_turned()
    {
        var (plate, bolt, twin) = (Box("plate", 40, 30, 5), Box("bolt", 4, 6, 20), Box("other bolt", 4, 6, 20));
        var bill = await Made(plate, bolt, twin, Assembly("all", Part("base", plate), Part("bolt 1", bolt, At(50, 0, 0)), Part("bolt 2", bolt, At(70, 0, 0), ("angle", Deg(90))),
            Part("bolt 3", twin, At(90, 0, 0)), Part("bolt 4", bolt, [At(110, 0, 0), .. Coloured("#D94A4A")])));
        Assert.Equal(["plate 1", "bolt 2", "other bolt 1", "bolt 1"], Rows(bill));
        // One drawing twice, called differently, is counted apart, and that is said though the two share one result.
        var said = Assert.Single(bill.Warnings);
        Assert.Equal((Bills.Alike, true), (said.Code, said.Note));
        Assert.StartsWith("bolt and other bolt have the same volume and size, and are counted apart, as each is drawn or named on its own.", said.Message, StringComparison.Ordinal);
        Assert.Equal("#d94a4a", bill.Rows[3].Colour);
        // As drawn, not as turned.
        Assert.Equal((4.0, 6.0, 20.0), (Math.Round(bill.Rows[1].Measured.Size!.Value.X, 6), Math.Round(bill.Rows[1].Measured.Size!.Value.Y, 6), Math.Round(bill.Rows[1].Measured.Size!.Value.Z, 6)));
        Assert.Equal("bill of materials, 4 kinds, 5 parts", bill.Summary);
    }

    [Fact]
    public async Task One_shape_in_two_colours_is_counted_apart_without_a_word()
    {
        var bolt = Box("bolt", 4, 6, 20);
        var bill = await Made(bolt, Assembly("all", Part("a", bolt), Part("b", bolt, [At(50, 0, 0), .. Coloured("#D94A4A")])));
        Assert.Equal(["bolt 1", "bolt 1"], Rows(bill));
        Assert.Empty(bill.Warnings);
    }

    [Fact]
    public async Task Kinds_that_look_alike_and_are_counted_apart_are_pointed_out()
    {
        var bolt = Box("bolt", 4, 6, 20);
        var hand = N("op.fillet", ("edges", new Selector(Selects.Edges, Ref(bolt), SelectorSteps.Parse(".ParallelTo(Axis.Z).GroupBy(Axis.X).First()"), null)), ("radius", Mm(1))).WithName("left hand");
        var other = N("op.mirror", ("shape", Ref(hand)), ("plane", new Literal(PlaneValue.Named("YZ")!))).WithName("right hand");
        var bill = await Made(bolt, hand, other, Assembly("all", Part("l", hand), Part("r", other, At(50, 0, 0))));
        Assert.Equal(["left hand 1", "right hand 1"], Rows(bill));
        var said = Assert.Single(bill.Warnings);
        Assert.Equal((Bills.Alike, true), (said.Code, said.Note));
        Assert.StartsWith("left hand and right hand have the same volume and size, and are counted apart", said.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_is_off_and_what_is_twice_in_one_place_are_said()
    {
        var bolt = Box("bolt", 4, 6, 20);
        var bill = await Made(bolt, Assembly("all", Part("a", bolt), Part("b", bolt), Part("spare", bolt, At(50, 0, 0)) with { Suppressed = true }));
        Assert.Equal(["bolt 2"], Rows(bill));
        Assert.Equal(["swarf.bom-left-out Not counted, as it is suppressed: spare.", "swarf.bom-twice a and b are one shape in one place, and each is counted. If one is a slip, delete it."],
            bill.Warnings.Select(w => $"{w.Code} {w.Message}"));
        Assert.Equal(Bills.Nothing, Assert.Single((await Made(Assembly("none"))).Warnings).Code);
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("bolt, M3", "\"bolt, M3\"")]
    [InlineData("the \"long\" one", "\"the \"\"long\"\" one\"")]
    [InlineData("two\nlines", "\"two\nlines\"")]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+x", "'+x")]
    [InlineData("-x", "'-x")]
    [InlineData("@x", "'@x")]
    [InlineData("＝x", "'＝x")]
    [InlineData("  =x", "'  =x")]
    [InlineData("=a,\"b\"", "\"'=a,\"\"b\"\"\"")]
    [InlineData("Bolzen ø3 é", "Bolzen ø3 é")]
    public void A_name_is_written_so_a_spreadsheet_shows_it_and_never_runs_it(string name, string cell)
    {
        var csv = Bills.Csv([new Bills.Row(name, ["p"], new Bills.Measure(1, true, (1, 2, 3)), "#000000", 0)], "mm", 1);
        Assert.Equal($"Part,Count,Volume each (mm³),Size X (mm),Size Y (mm),Size Z (mm),Colour,Used as\r\n{cell},1,1,1,2,3,#000000,p\r\n", csv);
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(1234567.891, "1234568")]
    [InlineData(1e12, "1000000000000")]
    [InlineData(0.1 + 0.2, "0.3")]
    [InlineData(12.3456789, "12.34568")]
    [InlineData(1.23456789e-7, "0.0000001234568")]
    [InlineData(-2.5, "-2.5")]
    public void A_figure_has_seven_places_and_never_an_exponent_in_any_language(double x, string said)
    {
        var was = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.Equal(said, Bills.Number(x));
        }
        finally
        {
            CultureInfo.CurrentCulture = was;
        }
    }

    [Fact]
    public async Task The_csv_is_in_the_documents_unit_and_written_through_the_export()
    {
        var cube = Box("cube", 25.4, 50.8, 25.4);
        var box = Assembly("all", Part("a", cube), Part("b", cube, At(100, 0, 0)));
        var bill = Bill(box);
        var graph = Graph.Of(cube, box, bill);
        graph = graph with { Settings = graph.Settings with { Length = NumberUnit.Inch } };
        var s = await Evaluated(graph);
        var file = Exports.Write(s, ShapeFormat.Csv, cancellationToken: Token);
        Assert.Equal(bill.Id, file.Node);
        Assert.Equal([0xEF, 0xBB, 0xBF], file.Data[..3]);
        Assert.Equal("Part,Count,Volume each (in³),Size X (in),Size Y (in),Size Z (in),Colour,Used as\r\ncube,2,2,1,2,1,#9eadc2,a; b\r\n", Encoding.UTF8.GetString(file.Data[3..]));

        // The bill is never the model: the assembly still is, for every other file.
        Assert.Equal(box.Id, Exports.NodeFor(s, ShapeFormat.Step));
        // Asked of something else, or of none, it says what to do.
        Assert.Equal("swarf.export-no-bill", Assert.Throws<ShapeExportException>(() => Exports.Write(s, ShapeFormat.Csv, box.Id, cancellationToken: Token)).Code);
        Assert.Equal("swarf.export-no-bill", Assert.Throws<ShapeExportException>(() => Exports.Write(s with { Graph = Graph.Of(cube, box) }, ShapeFormat.Csv, cancellationToken: Token)).Code);
    }

    /// <summary>The same rows wherever it is: in a group, a function's body, a loop's (one bill for each time round), and saved and opened again.</summary>
    [Fact]
    public async Task It_counts_the_same_in_a_group_a_function_and_a_loop_and_once_reopened()
    {
        var bolt = Box("bolt", 4, 6, 20);
        var box = Assembly("all", Part("a", bolt), Part("b", bolt, At(50, 0, 0)));
        var bill = Bill(box);
        static void Counts(Value? value) => Assert.Equal(["bolt 2"], Rows(Assert.IsType<BillValue>(value)));

        var file = GraphFile.Write(Graph.Of(bolt, box, bill));
        var read = GraphFile.Read(file);
        Assert.Equal(file, GraphFile.Write(read));
        Counts((await new Evaluator().Evaluate(read, Token))[bill.Id]);

        var group = N(Flow.Group).WithName("whole").WithBlocks(Block.Of("nodes", bolt, box, bill));
        Counts((await new Evaluator().Evaluate(Graph.Of(group), Token))[bill.Id]);

        var made = new Function("fn.made", "Made", [], SchematiqList.Create(bolt, box, bill));
        Counts((await new Evaluator().Preview(Graph.Of(N("fn.made")) with { Functions = [made] }, made, Token))[bill.Id]);

        var loop = N(Flow.Repeat, ("count", new Literal(new NumberValue(2, Dimension.None)))).WithName("twice").WithBlocks(Block.Of("body", box, bill));
        var each = (await new Evaluator().Evaluate(Graph.Of(bolt, loop), Token))[loop.Id];
        Assert.IsNotType<ErrorValue>(each);

        // Off, it isn't there, and the assembly is as it was.
        Assert.False((await new Evaluator().Evaluate(Graph.Of(bolt, box, bill with { Suppressed = true }), Token)).GetValueOrDefault(bill.Id) is BillValue);
    }

    [Fact]
    public async Task A_part_of_several_bodies_is_one_and_what_fails_above_is_not_counted_as_nothing()
    {
        var bolt = Box("bolt", 4, 6, 20);
        var pair = N("op.pattern-line", ("shape", Ref(bolt)), ("count", new Literal(new NumberValue(3, Dimension.None))), ("spacing", Mm(30))).WithName("three");
        var bill = await Made(bolt, pair, Assembly("all", Part("a", pair)));
        Assert.Equal(["three 1"], Rows(bill));
        Assert.Equal(1440, bill.Rows[0].Measured.Volume!.Value, 6);

        var none = Box("none", 0, 6, 20);
        var box = Assembly("all", Part("a", none));
        var of = Bill(box);
        Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(Graph.Of(none, box, of), Token))[of.Id]);
    }

    [Fact]
    public async Task Only_an_assembly_can_be_counted()
    {
        var cube = Box("cube", 10, 10, 10);
        var bill = N(BuiltIn.BillId, ("assembly", Ref(cube))).WithName("bill");
        Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(Graph.Of(cube, bill), Token))[bill.Id]);
    }
}
