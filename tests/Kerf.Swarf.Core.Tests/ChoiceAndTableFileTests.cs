using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Choices that can be driven, the document's tables and its export settings in the file (D15, D16 and D18 of
/// docs/format-4.md): each written and read back as it was, and everything the app and the tools couldn't have made
/// refused, saying what and where.
/// </summary>
public sealed class ChoiceAndTableFileTests
{
    private static string File(string nodes, string more = "") =>
        $$"""{ "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}}, {{FileSettings.Or(more)}} "nodes": [ {{nodes}} ] }""";

    private static Literal Offering(string choice, params string[] of) => new(new ChoiceValue(choice) { Of = of });

    [Fact]
    public void A_Choice_node_its_options_and_a_choice_driven_by_it_are_written_and_read_back()
    {
        var screw = Node("value.choice", ("value", Offering("M4", "M3", "M4"))).Named("screw") with { IsParameter = true };
        var plate = Box(40, 20, 5);
        var hole = Node("op.hole", ("at", Vector(0, 0, 2.5)), ("target", Ref(plate)), ("size", Ref(screw)));
        var graph = Linked(screw, plate, hole).WithRow(TableKind.Screws, TableLibrary.Swarf.Row(TableKind.Screws, "M3")!)
            .WithRow(TableKind.Screws, TableLibrary.Swarf.Row(TableKind.Screws, "M4")!);
        var json = GraphFile.Write(graph);
        Assert.Contains("\"choice\": \"M4\",\n          \"of\": [\n            \"M3\",\n            \"M4\"\n          ]", json.ReplaceLineEndings("\n"));
        Assert.Contains("\"tables\": {\n    \"screws\": {\n      \"M3\": {\n        \"clearance\": {\n          \"number\": 3.4,\n          \"unit\": \"mm\"", json.ReplaceLineEndings("\n"));

        var read = GraphFile.Read(json);
        Assert.Equal(json, GraphFile.Write(read));
        Assert.Equal(["M3", "M4"], ((ChoiceValue)((Literal)read.Nodes[0].Arguments["value"]).Value).Of!);
        Assert.Equal(TableLibrary.Swarf.Row(TableKind.Screws, "M4"), read.Row(TableKind.Screws, "M4"));
        Assert.True(read.Nodes[0].IsParameter);
    }

    [Fact]
    public void An_imperial_rows_inches_are_kept_as_written()
    {
        var graph = Graph.Empty.WithRow(TableKind.Screws, TableLibrary.Swarf.Row(TableKind.Screws, "#8-32")!);
        var json = GraphFile.Write(graph);
        Assert.Contains("\"#8-32\": {\n        \"clearance\": {\n          \"number\": 0.177,\n          \"unit\": \"in\"", json.ReplaceLineEndings("\n"));
        Assert.Equal(0.177 * 25.4, GraphFile.Read(json).Row(TableKind.Screws, "#8-32")!.Number("clearance"), 12);
    }

    [Fact]
    public void The_export_settings_are_written_out_from_the_start_and_read_with_their_units()
    {
        var json = GraphFile.Write(Graph.Empty with { Settings = Settings.Default with { Export = new ExportSettings(Literal.Number(0.001, NumberUnit.Inch), Deg(10)) } });
        var read = GraphFile.Read(json).Settings.Export;
        Assert.Equal(0.0254, read.Millimetres, 12);
        Assert.Equal(10, read.Degrees);
        Assert.Contains("\"tolerance\": {\n        \"number\": 0.001,\n        \"unit\": \"in\"", json.ReplaceLineEndings("\n"));
    }

    public static TheoryData<string, string> Faults => new()
    {
        // Choices (D15).
        { File("""{ "id": "a", "operation": "op.hole", "arguments": { "kind": { "choice": "drilled" } } }"""),
          "node 1, argument \"kind\": \"drilled\" isn't one of Kind's choices (plain, counterbored, countersunk)." },
        { File("""{ "id": "a", "operation": "value.number", "arguments": {} }, { "id": "b", "operation": "op.hole", "arguments": { "kind": { "node": "a" } } }"""),
          "node 2, argument \"kind\": Kind is a choice, and the node \"a\" isn't a Choice node: a choice is taken from one by name." },
        { File("""{ "id": "a", "name": "finish", "operation": "value.choice", "arguments": { "value": { "choice": "plain", "of": ["plain", "drilled"] } } }, """ +
               """{ "id": "b", "operation": "op.hole", "arguments": { "kind": { "node": "a" } } }"""),
          "node 2, argument \"kind\": \"finish\" offers \"drilled\", which isn't one of Kind's choices (plain, counterbored, countersunk)." },
        { File("""{ "id": "a", "operation": "value.choice", "arguments": { "value": { "choice": "M3" } } }"""),
          "node 1, argument \"value\": a Choice node's value says the options it offers: {\"choice\": \"M3\", \"of\": [\"M3\", …]}." },
        { File("""{ "id": "a", "operation": "value.choice", "arguments": { "value": { "choice": "M5", "of": ["M3", "M4"] } } }"""),
          "node 1, argument \"value\": \"M5\" isn't one of its options (M3, M4)." },
        { File("""{ "id": "a", "operation": "value.choice", "arguments": { "value": { "choice": "M3", "of": ["M3", "M3"] } } }"""),
          "node 1, argument \"value\": the option \"M3\" is there twice." },
        { File("""{ "id": "a", "operation": "op.hole", "arguments": { "kind": { "choice": "plain", "of": ["plain"] } } }"""),
          "node 1, argument \"kind\": only a Choice node's value says the options it offers (\"of\"); Kind has its own." },
        { File("""{ "id": "a", "operation": "op.hole", "arguments": { "kind": { "call": "math.add", "arguments": {} } } }"""),
          "node 1, argument \"kind\": Kind is a choice: one of its options, written in, or a Choice node by name." },
        { File("""{ "id": "a", "operation": "op.hole", "arguments": { "size": { "choice": " M3" } } }"""),
          "node 1, argument \"size\": \" M3\" can't be a row of the screw table: the row \" M3\" can't be a key: it has spaces round it." },
        // Tables (D18).
        { File("", """ "tables": { "bolts": {} }, """), "the file's tables: unknown table \"bolts\" (Swarf's tables are screws)." },
        { File("", """ "tables": { "screws": { "M3": { "source": "mine" } } }, """), "the file's tables, \"screws\", row \"M3\": \"clearance\" is missing." },
        { File("", """ "tables": { "screws": { "custom": {} } }, """), "the file's tables, \"screws\": \"custom\" is the word for sizes typed by hand, and can't name a row." },
        { File("", Row("M3", "\"clearance\": { \"number\": 3.4 }")),
          "the file's tables, \"screws\", row \"M3\", \"clearance\": it is a length more than nothing, written in with its unit." },
        { File("", Row("M3", "\"clearance\": { \"number\": 3.4, \"unit\": \"mm\" }, \"thread\": \"coarse\"")),
          "the file's tables, \"screws\", row \"M3\": unknown field \"thread\"." },
        // Settings (D18).
        { File("", """ "settings": { "units": { "length": "mm" } }, """), "settings: \"export\" is missing." },
        { File("", """ "settings": { "units": { "length": "mm" }, "export": { "tolerance": { "number": 0, "unit": "mm" }, "angle": { "number": 15, "unit": "deg" } } }, """),
          "settings, export, \"tolerance\": the tolerance must be more than 0 mm and at most 10 mm; it is 0 mm." },
        { File("", """ "settings": { "units": { "length": "mm" }, "export": { "tolerance": { "number": 0.02, "unit": "mm" }, "angle": { "number": 15 } } }, """),
          "settings, export, \"angle\": the angle is an angle, in degrees." },
    };

    // A screw row with every column but the one given replaced by the given text, for a fault in one column.
    private static string Row(string key, string clearance) =>
        $$""" "tables": { "screws": { "{{key}}": { {{clearance}}, "tap": { "number": 2.5, "unit": "mm" }, "counterbore": { "number": 6.5, "unit": "mm" }, "counterbore-depth": { "number": 3.4, "unit": "mm" }, "countersink": { "number": 6.72, "unit": "mm" }, "countersink-angle": { "number": 90, "unit": "deg" }, "source": "mine" } } }, """;

    [Theory]
    [MemberData(nameof(Faults))]
    public void What_the_app_and_the_tools_couldnt_have_made_is_refused_saying_what_and_where(string json, string expected) =>
        Assert.Equal(expected, Assert.Throws<GraphFileException>(() => GraphFile.Read(json.Replace("[  ]", "[]", StringComparison.Ordinal))).Message);

    [Fact]
    public void Swarfs_own_table_reads_from_its_data_file_with_a_source_for_every_row()
    {
        var rows = TableLibrary.Swarf.Rows(TableKind.Screws);
        Assert.Equal(["M2", "M2.5", "M3", "M4", "M5", "M6", "M8", "M10", "M12", "#4-40", "#6-32", "#8-32", "#10-24", "1/4-20", "5/16-18", "3/8-16"],
                     rows.Select(r => r.Key));
        Assert.All(rows, r => Assert.False(string.IsNullOrWhiteSpace(r.Source)));
        // Each row's head is wider than its hole, and its tapping hole narrower than its clearance: a row that weren't
        // would make every hole of it an error.
        Assert.All(rows, r =>
        {
            Assert.True(r.Number("counterbore") > r.Number("clearance"), r.Key);
            Assert.True(r.Number("countersink") > r.Number("clearance"), r.Key);
            Assert.True(r.Number("tap") < r.Number("clearance"), r.Key);
        });
    }

    [Fact]
    public void A_makers_own_rows_add_to_Swarfs_and_replace_them_by_key()
    {
        var mine = TableLibrary.Swarf.Row(TableKind.Screws, "M3")!.With("clearance", Mm(3.5));
        var extra = new TableRow("M3 insert", TableLibrary.Swarf.Row(TableKind.Screws, "M3")!.Values, "heat-set insert, my printer");
        var library = TableLibrary.Swarf.WithMakers(GraphFile.ReadTables(GraphFile.WriteTables([new Table(TableKind.Screws, SchematiqList.Create(mine, extra))])));
        Assert.Equal(3.5, library.Row(TableKind.Screws, "M3")!.Number("clearance"));
        Assert.True(library.IsMakers(TableKind.Screws, "M3"));
        Assert.Equal("M3 insert", library.Rows(TableKind.Screws)[^1].Key);
        Assert.Equal(17, library.Rows(TableKind.Screws).Count);
    }

    [Fact]
    public void A_mesh_is_made_to_the_documents_tolerance_whatever_the_shape()
    {
        // Kerf 0.9.0 takes a deflection relative to each edge's size: the tolerance over the shape's largest size keeps
        // every facet within it. A 200 mm part at 0.02 mm is 0.0001; a finer tolerance meshes finer.
        var part = new Kerf.Modeling.Cylinder(10, 200);
        var (linear, angular) = ShapeExport.Deflections(part, ExportSettings.Default);
        Assert.Equal(0.02 / 200, linear, 12);
        Assert.Equal(15 * Math.PI / 180, angular, 12);

        var coarse = ShapeExport.Write(part, new NodeId("a"), "it", ShapeFormat.Stl, new ExportSettings(Mm(0.5), Deg(45)), TestContext.Current.CancellationToken);
        var fine = ShapeExport.Write(part, new NodeId("a"), "it", ShapeFormat.Stl, ExportSettings.Default, TestContext.Current.CancellationToken);
        Assert.True(fine.Data.Length > coarse.Data.Length);
        Assert.Equal(fine.Data, ShapeExport.Write(part, new NodeId("a"), "it", ShapeFormat.Stl, ExportSettings.Default, TestContext.Current.CancellationToken).Data);
    }

    [Theory]
    [InlineData("M3,5", "it has a comma in it")]
    [InlineData("M3 of 4", "it has \" of \" in it")]
    [InlineData(" M3", "it has spaces round it")]
    public void A_rows_key_and_a_Choice_nodes_option_follow_one_rule(string key, string problem)
    {
        // So every row can be offered by a Choice node, and every option written in the tools' text, "M3 of M3, M4".
        Assert.Equal($"the row \"{key}\" can't be a key: {problem}", TableKind.KeyProblem(key));
        Assert.Equal($"the option \"{key}\" can't be one: {problem}", Operations.BuiltIn.ChoiceProblem(new ChoiceValue("M3") { Of = ["M3", key] }));
    }
}
