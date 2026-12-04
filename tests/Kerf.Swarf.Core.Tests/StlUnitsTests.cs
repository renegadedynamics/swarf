using System.Globalization;
using System.Text;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// An STL's unit (C28; the owner's ruling of 2 December 2026): given, the mesh is read in it, Millimetres included, and not
/// warned of; not given, it is read as millimetres with <c>swarf.mesh-unit-assumed</c> in the owner's words. The scale is
/// Kerf's, as it reads the file, so the mesh's numbers are the file's times the unit's size; the exported code reads the
/// same way; the file keeps Millimetres given apart from none given, and refuses another draft as D16 says; and the guess
/// an import offers first, with why.
/// </summary>
public sealed class StlUnitsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A box from the origin to (x, y, z), its twelve triangles facing out, as text or binary: written here by hand, so the
    // figures are the test's own and not Swarf's writer's.
    private static readonly int[][] Faces =
    [
        [0, 2, 1], [0, 3, 2], [4, 5, 6], [4, 6, 7], [0, 1, 5], [0, 5, 4],
        [1, 2, 6], [1, 6, 5], [2, 3, 7], [2, 7, 6], [3, 0, 4], [3, 4, 7],
    ];

    private static double[][] Corners(double x, double y, double z) =>
        [[0, 0, 0], [x, 0, 0], [x, y, 0], [0, y, 0], [0, 0, z], [x, 0, z], [x, y, z], [0, y, z]];

    internal static byte[] Box(double x, double y, double z, bool binary)
    {
        var v = Corners(x, y, z);
        if (!binary)
        {
            var s = new StringBuilder("solid box\n");
            foreach (var t in Faces)
            {
                s.Append("facet normal 0 0 0\nouter loop\n");
                foreach (var c in t)
                {
                    s.Append(CultureInfo.InvariantCulture, $"vertex {v[c][0]:R} {v[c][1]:R} {v[c][2]:R}\n");
                }

                s.Append("endloop\nendfacet\n");
            }

            return Encoding.ASCII.GetBytes(s.Append("endsolid box\n").ToString());
        }

        var bytes = new byte[84 + (50 * Faces.Length)];
        BitConverter.GetBytes((uint)Faces.Length).CopyTo(bytes, 80);
        var at = 84;
        foreach (var t in Faces)
        {
            at += 12; // the normal, which no reader reads
            foreach (var c in t)
            {
                foreach (var k in v[c])
                {
                    BitConverter.GetBytes((float)k).CopyTo(bytes, at);
                    at += 4;
                }
            }

            at += 2;
        }

        return bytes;
    }

    private static async Task<Value> Read(byte[] stl, string? unit)
    {
        (string, Argument)[] more = unit is null ? [] : [("unit", Choice(unit))];
        return await ImportTests.Imported(BuiltIn.ImportMeshId, "box.stl", stl, more);
    }

    public static TheoryData<string, double, bool> EveryUnit()
    {
        var data = new TheoryData<string, double, bool>();
        foreach (var (key, mm) in new[] { ("mm", 1.0), ("cm", 10.0), ("m", 1000.0), ("in", 25.4) })
        {
            data.Add(key, mm, false);
            data.Add(key, mm, true);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryUnit))]
    public async Task Each_unit_given_reads_the_box_that_many_millimetres_to_the_number_and_warns_of_none(string unit, double mm, bool binary)
    {
        var mesh = Assert.IsType<MeshValue>(await Read(Box(1, 2, 3, binary), unit));
        Assert.Equal(1 * mm, mesh.Health.Size.X, 1e-6 * mm);
        Assert.Equal(2 * mm, mesh.Health.Size.Y, 1e-6 * mm);
        Assert.Equal(3 * mm, mesh.Health.Size.Z, 1e-6 * mm);
        Assert.Equal(6 * mm * mm * mm, mesh.Health.Volume!.Value, 1e-5 * mm * mm * mm);
        // Given, Millimetres too: the maker's answer, not an assumption.
        Assert.DoesNotContain(mesh.Warnings, w => w.Code == MeshImport.UnitAssumed);
        Assert.Contains("as chosen", mesh.Health.Unit, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Not_given_it_is_millimetres_and_warned_with_its_code_in_the_owners_words(bool binary)
    {
        var mesh = Assert.IsType<MeshValue>(await Read(Box(10, 20, 30, binary), null));
        Assert.Equal(new Vector3D(10, 20, 30), mesh.Health.Size);
        var warned = Assert.Single(mesh.Warnings, w => w.Code == MeshImport.UnitAssumed);
        Assert.Equal("swarf.mesh-unit-assumed", warned.Code);
        Assert.StartsWith("STL has no unit; box.stl is read as millimetres (10 × 20 × 30 mm).", warned.Message, StringComparison.Ordinal);
        Assert.EndsWith("Give `units` to be sure.", warned.Message, StringComparison.Ordinal);
        Assert.Contains("Unit in the inspector", warned.Try, StringComparison.Ordinal);
        Assert.Contains("assumed", mesh.Health.Unit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_scale_is_Kerfs_as_it_reads_so_its_own_face_is_scaled_and_every_number_is_the_files_times_the_unit()
    {
        // Numbers a float can't hold exactly (0.1, 0.3), so a scale applied anywhere but as the file is read would show.
        var stl = Box(0.1, 0.2, 0.3, binary: true);
        var mm = Assert.IsType<MeshValue>(await Read(stl, "mm"));
        var inches = Assert.IsType<MeshValue>(await Read(stl, "in"));
        Assert.Equal(mm.Mesh.Positions.Length, inches.Mesh.Positions.Length);
        for (var i = 0; i < mm.Mesh.Positions.Length; i++)
        {
            // Kerf reads the file's single-precision number and multiplies it by 25.4 in double precision; the mesh shown
            // and measured holds that in single precision, as every mesh Kerf shows does. Nothing else touches it.
            var file = (float)mm.Mesh.Positions[i];
            Assert.Equal((double)(float)((double)file * 25.4), inches.Mesh.Positions[i]);
        }

        // Kerf's own face, which is what a later Kerf's mesh work takes its precision from, is the scaled one: never a mesh
        // in the file's numbers scaled afterwards by a placement (which Kerf refuses), so its precision is that of the numbers
        // in millimetres.
        Assert.Equal(inches.Mesh.Positions, MeshImport.Of(inches.Shape).Positions);
        Assert.NotEqual(mm.Mesh.Positions, MeshImport.Of(inches.Shape).Positions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_tiny_part_reads_in_every_unit_and_a_huge_one_read_in_metres_is_refused_naming_the_unit(bool binary)
    {
        // A twentieth of a millimetre: read, said as it is, its unit offered for the guess.
        var tiny = Assert.IsType<MeshValue>(await Read(Box(0.05, 0.05, 0.05, binary), null));
        Assert.Equal(0.05, tiny.Health.Size.X, 1e-7);
        Assert.Equal("mm", MeshImport.Guess(0.05, null).Key);
        // Two metres of numbers: a large print in millimetres; read in metres, two kilometres, refused, and what to try names the unit.
        var huge = Box(2000, 1500, 900, binary);
        Assert.IsType<MeshValue>(await Read(huge, "mm"));
        var refused = Assert.IsType<ErrorValue>(await Read(huge, "m"));
        Assert.Equal("swarf.import-stl-not-finite", refused.Code);
        Assert.Contains("Unit", refused.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_3MF_says_its_own_unit_so_not_given_is_neither_warned_nor_said_ignored()
    {
        var bytes = ThreeMfImportTests.ThreeMf(ThreeMfImportTests.Model(ThreeMfImportTests.BoxObject(1, 10, 20, 30), "<item objectid=\"1\"/>", unit: " unit=\"inch\""));
        var mesh = Assert.IsType<MeshValue>(await ImportTests.Imported(BuiltIn.ImportMeshId, "box.3mf", bytes));
        Assert.Equal(254, mesh.Health.Size.X, 1e-6);
        Assert.DoesNotContain(mesh.Warnings, w => w.Code is MeshImport.UnitAssumed or "swarf.import-3mf-unit-ignored");
    }

    // ----- The guess an import offers first

    [Theory]
    [InlineData(2, null, "in", "About 2 mm across in millimetres, so likely inches (51 mm).")]
    [InlineData(120, null, "mm", "About 120 mm across in millimetres: a likely size.")]
    [InlineData(120, "in", "mm", "About 3 m across in inches, so likely millimetres (120 mm).")]
    [InlineData(4, "in", "in", "About 102 mm across in inches: a likely size.")]
    [InlineData(2, "cm", "cm", "About 20 mm across in centimetres: a likely size.")]
    [InlineData(0.05, null, "mm", "About 0.05 mm across in millimetres, and no unit offered makes it a usual size: check it.")]
    [InlineData(5000, null, "mm", "About 5 m across in millimetres, and no unit offered makes it a usual size: check it.")]
    [InlineData(60, "m", "mm", "About 60 mm across in millimetres: a likely size.")]
    [InlineData(3, null, "mm", "About 3 mm across in millimetres: a likely size.")]
    [InlineData(2.99, null, "in", "About 2.99 mm across in millimetres, so likely inches (76 mm).")]
    [InlineData(2.996, null, "in", "About 3 mm across in millimetres, so likely inches (76 mm).")]
    public void The_guess_is_the_last_unit_where_the_part_is_a_likely_size_in_it_else_the_first_that_makes_it_one(double across, string? last, string key, string why)
    {
        var guess = MeshImport.Guess(across, last);
        Assert.Equal(key, guess.Key);
        Assert.Equal(why, guess.Why);
    }

    [Theory]
    [InlineData(30, "30 mm in millimetres, 762 mm in inches or 300 mm in centimetres")]
    [InlineData(2, "2 mm in millimetres, 51 mm in inches or 20 mm in centimetres")]
    [InlineData(0.05, "0.05 mm in millimetres, 1.27 mm in inches or 0.5 mm in centimetres")]
    public void Every_reading_is_said_in_every_unit_asked(double across, string said) => Assert.Equal(said, MeshImport.SizesSaid(across));

    [Theory]
    [InlineData("mm", "mm")]
    [InlineData("IN", "in")]
    [InlineData("Inches", "in")]
    [InlineData(" cm ", "cm")]
    [InlineData("centimetres", "cm")]
    [InlineData("Metres", "m")]
    [InlineData("feet", null)]
    [InlineData("inch", null)]
    [InlineData("", null)]
    public void A_unit_is_given_by_its_key_or_name_in_any_case_and_nothing_else(string text, string? key) =>
        Assert.Equal(key, MeshImport.UnitKey(text));

    // ----- The exported code

    [Theory]
    [InlineData(null)]
    [InlineData("mm")]
    [InlineData("in")]
    public async Task The_exported_code_reads_it_in_the_same_unit_and_keeps_the_same_warning_where_none_was_given(string? unit)
    {
        (string, Argument)[] more = unit is null ? [] : [("unit", Choice(unit))];
        var mesh = Graphs.Node.Create(BuiltIn.ImportMeshId, 1, [("file", new Literal(ImportFiles.Embedded("box.stl", Box(1, 2, 3, true)))), .. more]);
        var solid = Graphs.Node.Create(BuiltIn.MeshSolidId, 1, ("mesh", Ref(mesh)));
        var graph = Graph.Of(mesh, solid);
        var code = CSharpExport.Export(graph);
        Assert.Contains(unit is null ? "name: \"box.stl\")" : $"units: \"{unit}\")", code, StringComparison.Ordinal);
        var results = await new Evaluator { Caches = false }.Evaluate(graph, Token);
        string results0() => results[mesh.Id].Warnings.Single(w => w.Code == MeshImport.UnitAssumed).Message;
        var warned = new List<IReadOnlyList<string>>();
        var words = new List<IReadOnlyList<string>>();
        var built = ExportSweep.Build([code], warned, words: words);
        if (unit is null)
        {
            // The node's own words, its file's name and size among them.
            Assert.Contains($"{MeshImport.UnitAssumed}: {results0()}", words[0]);
        }
        Assert.Equal(((PartValue)results[solid.Id]).Part.Volume, ((Shape)(Part)built[0]!).Volume, 6);
        Assert.Equal(unit is null, warned[0].Contains(MeshImport.UnitAssumed));
        Assert.Equal(unit is null, results[mesh.Id].Warnings.Any(w => w.Code == MeshImport.UnitAssumed));
    }

    // ----- The file

    private static Graph Meshes(string? first, string? inFunction)
    {
        Graphs.Node Mesh(string? unit, string name)
        {
            (string, Argument)[] more = unit is null ? [] : [("unit", Choice(unit))];
            return Graphs.Node.Create(BuiltIn.ImportMeshId, 1, [("file", new Literal(ImportFiles.Embedded("box.stl", Box(1, 2, 3, false)))), .. more]).WithName(name);
        }

        var body = Mesh(inFunction, "inner");
        return Graph.Of(Mesh(first, "outer")) with
        {
            Functions = SchematiqList.Create([new Function("fn.f", "f", SchematiqList.Empty<FunctionInput>(), SchematiqList.Create([body]))]),
        };
    }

    private static string? UnitOf(Graphs.Node node) => (node.Arguments.GetValueOrDefault("unit") as Literal)?.Value is ChoiceValue c ? c.Choice : null;

    [Fact]
    public void This_drafts_Millimetres_is_the_makers_and_is_kept()
    {
        var read = GraphFile.Read(GraphFile.Write(Meshes("mm", "mm")));
        Assert.Equal("mm", UnitOf(read.Nodes[0]));
        Assert.Equal("mm", UnitOf(read.Functions[0].Body[0]));
    }

    [Fact]
    public void Written_and_read_none_given_stays_none_given()
    {
        var read = GraphFile.Read(GraphFile.Write(Meshes(null, "in")));
        Assert.Null(UnitOf(read.Nodes[0]));
        Assert.Equal("in", UnitOf(read.Functions[0].Body[0]));
    }

    [Fact]
    public void A_draft_35_file_is_refused_as_another_development_builds_as_D16_says()
    {
        var older = GraphFile.Write(Meshes("mm", "in")).Replace($"\"draft\": {GraphFile.Draft}", "\"draft\": 35", StringComparison.Ordinal);
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(older));
        Assert.StartsWith("This file was made by a development build of Swarf (format 4, draft 35)", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_released_format_3_file_naming_an_Import_mesh_with_no_unit_is_refused_by_format_3s_own_message()
    {
        // Swarf 0.1's files are format 3, which had no imports (they came with format 4). Whatever such a file names, it
        // is refused before any node is read, with the message every format 3 file gets, never read with a unit guessed.
        var json = """
            { "format": "swarf", "version": 3,
              "nodes": [ { "id": "a", "operation": "import.mesh", "version": 1, "arguments": {} } ] }
            """;
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(json));
        Assert.Contains("format 3, made by an earlier Swarf", e.Message, StringComparison.Ordinal);
    }
}
