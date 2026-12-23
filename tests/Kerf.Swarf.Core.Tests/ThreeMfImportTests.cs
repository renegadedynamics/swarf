using System.Globalization;
using System.IO.Compression;
using System.Text;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// 3MF read as meshes (C28; the roadmap's "Import", 3MF): each body its build places, named from the file, transforms
/// applied, in its own unit converted; what isn't read said; every bound held. The fixtures are written here by hand, as
/// the XML the 3MF Core Specification lays out, in a zip of a fixed order, for the cases Swarf's own writer never makes
/// (components, a build item's transform, inches, two objects, an object the build doesn't place, no unit); Swarf's own
/// exports of every kept model are read back too. Nothing is fetched from the network.
/// </summary>
public sealed class ThreeMfImportTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const string Core = "http://schemas.microsoft.com/3dmanufacturing/core/2015/02";

    private const string Rels = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
        <Relationship Id="rel0" Target="/3D/3dmodel.model" Type="http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel"/>
        </Relationships>
        """;

    private const string Types = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
        <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
        <Default Extension="model" ContentType="application/vnd.ms-package.3dmanufacturing-3dmodel+xml"/>
        </Types>
        """;

    /// <summary>A zip of named texts, in the order given (no test depends on the order a zip's directory lists them).</summary>
    internal static byte[] Zip(params (string Name, string Text)[] entries)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in entries)
            {
                var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using var w = entry.Open();
                w.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        return stream.ToArray();
    }

    /// <summary>A 3MF of a model part's text, with the package's content types and relationship.</summary>
    internal static byte[] ThreeMf(string model, params (string Name, string Text)[] more) =>
        Zip([("[Content_Types].xml", Types), ("_rels/.rels", Rels), ("3D/3dmodel.model", model), .. more]);

    /// <summary>A box's mesh as a 3MF object: 8 vertices and 12 triangles wound to face out.</summary>
    internal static string BoxObject(int id, double x, double y, double z, string? name = null, string extra = "") =>
        $"<object id=\"{id}\" type=\"model\"{(name is null ? "" : $" name=\"{name}\"")}{extra}><mesh><vertices>" +
        string.Concat(new[] { (0, 0, 0), (x, 0, 0), (x, y, 0), (0, y, 0), (0, 0, z), (x, 0, z), (x, y, z), (0, y, z) }
                          .Select(p => string.Create(CultureInfo.InvariantCulture, $"<vertex x=\"{p.Item1}\" y=\"{p.Item2}\" z=\"{p.Item3}\"/>"))) +
        "</vertices><triangles>" +
        string.Concat(new[] { (0, 2, 1), (0, 3, 2), (4, 5, 6), (4, 6, 7), (0, 1, 5), (0, 5, 4), (1, 2, 6), (1, 6, 5), (2, 3, 7), (2, 7, 6), (3, 0, 4), (3, 4, 7) }
                          .Select(t => $"<triangle v1=\"{t.Item1}\" v2=\"{t.Item2}\" v3=\"{t.Item3}\"/>")) +
        "</triangles></mesh></object>";

    internal static string Model(string resources, string build, string unit = " unit=\"millimeter\"", string extra = "") =>
        $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<model xmlns=\"{Core}\"{unit} xml:lang=\"en-US\"{extra}><resources>{resources}</resources><build>{build}</build></model>";

    private static async Task<Value> Imported(byte[] bytes, string name = "part.3mf", string unit = "mm") =>
        await ImportTests.Imported(BuiltIn.ImportMeshId, name, bytes, ("unit", new Literal(new ChoiceValue(unit))));

    private static MeshFileModel Read(byte[] bytes, ThreeMfLimits? limits = null) => ThreeMfReader.Read(bytes, "part.3mf", Token, limits);

    private static ImportException Refused(byte[] bytes, ThreeMfLimits? limits = null) => Assert.Throws<ImportException>(() => Read(bytes, limits));

    // ----- What comes in

    [Fact]
    public async Task A_box_comes_in_as_a_mesh_named_from_the_file_in_millimetres()
    {
        var mesh = Assert.IsType<MeshValue>(await Imported(ThreeMf(Model(BoxObject(1, 10, 20, 30, "plate"), "<item objectid=\"1\"/>"))));
        var body = Assert.Single(mesh.Bodies);
        Assert.Equal("plate", body.Name);
        Assert.Equal(12, mesh.Health.Triangles);
        Assert.Equal(6000, mesh.Health.Volume!.Value, 9);
        Assert.True(mesh.Health.Sound);
        Assert.Contains("from part.3mf, in millimetres", mesh.Summary, StringComparison.Ordinal);
        // The file says its unit: nothing is assumed, so nothing is said of it.
        Assert.DoesNotContain(mesh.Warnings, w => w.Code == "swarf.mesh-unit-assumed");
        Assert.Empty(mesh.Warnings);
    }

    [Fact]
    public async Task A_3MF_in_inches_comes_in_at_its_true_size_and_says_so()
    {
        var mesh = Assert.IsType<MeshValue>(await Imported(ThreeMf(Model(BoxObject(1, 1, 2, 3), "<item objectid=\"1\"/>", unit: " unit=\"inch\""))));
        Assert.Equal(6 * 25.4 * 25.4 * 25.4, mesh.Health.Volume!.Value, 6);
        Assert.Equal(3 * 25.4, mesh.Health.Size.Z, 9);
        Assert.Contains("in inches, converted to mm", mesh.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_3MF_that_states_no_unit_is_in_millimetres_as_the_specification_says()
    {
        var mesh = Assert.IsType<MeshValue>(await Imported(ThreeMf(Model(BoxObject(1, 10, 20, 30), "<item objectid=\"1\"/>", unit: ""))));
        Assert.Equal(6000, mesh.Health.Volume!.Value, 9);
        Assert.Contains("in millimetres", mesh.Summary, StringComparison.Ordinal);
        // A lone object with no name is named after the file.
        Assert.Equal("part", Assert.Single(mesh.Bodies).Name);
    }

    [Fact]
    public async Task The_unit_chosen_for_an_STL_isnt_used_for_a_3MF_and_that_is_said()
    {
        var mesh = Assert.IsType<MeshValue>(await Imported(ThreeMf(Model(BoxObject(1, 10, 20, 30), "<item objectid=\"1\"/>")), unit: "in"));
        Assert.Equal(6000, mesh.Health.Volume!.Value, 9);
        Assert.Contains(mesh.Warnings, w => w.Code == "swarf.import-3mf-unit-ignored");
    }

    [Fact]
    public async Task Two_objects_are_two_bodies_named_from_the_file_and_Mesh_to_solid_makes_a_solid_of_each()
    {
        var bytes = ThreeMf(Model(BoxObject(1, 10, 10, 10, "base") + BoxObject(2, 5, 5, 5, ""), "<item objectid=\"1\"/><item objectid=\"2\" transform=\"1 0 0 0 1 0 0 0 1 20 0 0\"/>"));
        var mesh = Assert.IsType<MeshValue>(await Imported(bytes));
        Assert.Equal(["base", "part 2"], mesh.Bodies.Select(b => b.Name));
        Assert.Equal(1125, mesh.Health.Volume!.Value, 9);
        Assert.Contains("mesh of 2 bodies (base, part 2)", mesh.Summary, StringComparison.Ordinal);
        // Two bodies that are each sound: their health is theirs, never one crossing or one hole between them.
        Assert.All(mesh.Bodies, b => Assert.True(b.Health.Sound));

        var solid = Assert.IsType<PartValue>(MeshTaken.Of(mesh, null, null));
        Assert.Equal(2, solid.Part.Solids().Count);
        Assert.Equal(1125, solid.Part.Volume, 6);
        Assert.Equal(["base", "part 2"], solid.BodyNames);
    }

    [Fact]
    public async Task One_unsound_body_is_named_in_its_warning_and_Mesh_to_solid_says_which()
    {
        // The second box missing its last triangle: a hole in that body alone.
        var open = BoxObject(2, 5, 5, 5, "lid").Replace("<triangle v1=\"3\" v2=\"4\" v3=\"7\"/>", "", StringComparison.Ordinal);
        var mesh = Assert.IsType<MeshValue>(await Imported(ThreeMf(Model(BoxObject(1, 10, 10, 10, "base") + open, "<item objectid=\"1\"/><item objectid=\"2\"/>"))));
        var warning = Assert.Single(mesh.Warnings, w => w.Code == "swarf.mesh-open");
        Assert.Contains("part.3mf's lid", warning.Message, StringComparison.Ordinal);
        var refused = Assert.IsType<ErrorValue>(MeshTaken.Of(mesh, null, null));
        Assert.Equal("swarf.mesh-open", refused.Code);
        Assert.Contains("its body lid", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_build_items_transform_is_applied_and_a_mirror_keeps_the_mesh_facing_out()
    {
        // Turned a quarter about Z and moved: the box's corner at (10, 0, 0) goes to (0, 10, 0) + (100, 200, 300).
        var turned = Read(ThreeMf(Model(BoxObject(1, 10, 20, 30), "<item objectid=\"1\" transform=\"0 1 0 -1 0 0 0 0 1 100 200 300\"/>")));
        var mesh = Assert.Single(turned.Bodies).Mesh;
        Assert.Contains(Enumerable.Range(0, mesh.NodeCount).Select(mesh.Node), n => Math.Abs(n.X - 100) < 1e-9 && Math.Abs(n.Y - 210) < 1e-9 && Math.Abs(n.Z - 300) < 1e-9);
        Assert.Equal((100, 200, 300), (mesh.Box.Min.X + 20, mesh.Box.Min.Y, mesh.Box.Min.Z));
        Assert.Equal(6000, MeshHealth.Of(mesh, "mm", Token).Volume!.Value, 9);

        // Mirrored in X: wound the other way so it still encloses a positive volume, facing out.
        var mirrored = Read(ThreeMf(Model(BoxObject(1, 10, 20, 30), "<item objectid=\"1\" transform=\"-1 0 0 0 1 0 0 0 1 0 0 0\"/>")));
        var health = MeshHealth.Of(Assert.Single(mirrored.Bodies).Mesh, "mm", Token);
        Assert.False(health.InsideOut);
        Assert.Equal(6000, health.Volume!.Value, 9);
    }

    [Fact]
    public void Components_are_placed_by_their_own_transforms_within_the_build_items()
    {
        // Object 3 is two of object 1, side by side; the build places it twice more, once moved.
        var model = Model(BoxObject(1, 10, 10, 10, "cube") +
                          "<object id=\"3\" type=\"model\" name=\"pair\"><components><component objectid=\"1\"/>" +
                          "<component objectid=\"1\" transform=\"1 0 0 0 1 0 0 0 1 20 0 0\"/></components></object>",
                          "<item objectid=\"3\"/><item objectid=\"3\" transform=\"1 0 0 0 1 0 0 0 1 0 50 0\"/>");
        var read = Read(ThreeMf(model));
        Assert.Equal(["pair", "pair (2)"], read.Bodies.Select(b => b.Name));
        foreach (var (_, mesh) in read.Bodies)
        {
            Assert.Equal(24, mesh.TriangleCount);
            Assert.Equal(2000, MeshHealth.Of(mesh, "mm", Token).Volume!.Value, 9);
        }

        Assert.Equal(30, read.Bodies[0].Mesh.Box.Max.X, 9);
        Assert.Equal(50, read.Bodies[1].Mesh.Box.Min.Y, 9);
    }

    [Fact]
    public void An_object_the_build_doesnt_place_is_left_out_and_said()
    {
        var read = Read(ThreeMf(Model(BoxObject(1, 10, 10, 10, "kept") + BoxObject(2, 5, 5, 5, "spare"), "<item objectid=\"1\"/>")));
        Assert.Equal("kept", Assert.Single(read.Bodies).Name);
        var said = Assert.Single(read.Notes, n => n.Code == "swarf.import-3mf-left-out");
        Assert.Contains("meshes the build doesn't place", said.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Colours_materials_thumbnails_and_slicer_settings_are_left_out_and_said()
    {
        const string m = "http://schemas.microsoft.com/3dmanufacturing/material/2015/02";
        var model = Model("<basematerials id=\"9\"><base name=\"PLA\" displaycolor=\"#FF0000\"/></basematerials>" +
                          $"<m:colorgroup id=\"8\" xmlns:m=\"{m}\"><m:color color=\"#00FF00\"/></m:colorgroup>" +
                          BoxObject(1, 10, 10, 10, "red", " pid=\"9\" pindex=\"0\""), "<item objectid=\"1\"/>");
        var read = Read(ThreeMf(model, ("Metadata/thumbnail.png", "not really a picture"), ("Metadata/Slic3r_PE.config", "; settings")));
        var said = Assert.Single(read.Notes, n => n.Code == "swarf.import-3mf-left-out").Message;
        foreach (var what in new[] { "materials", "colours", "thumbnails", "slicer settings" })
        {
            Assert.Contains(what, said, StringComparison.Ordinal);
        }

        Assert.Equal(1000, MeshHealth.Of(Assert.Single(read.Bodies).Mesh, "mm", Token).Volume!.Value, 9);
    }

    [Fact]
    public void A_beam_lattice_and_a_slice_stack_are_left_out_and_said()
    {
        const string b = "http://schemas.microsoft.com/3dmanufacturing/beamlattice/2017/02";
        var box = BoxObject(1, 10, 10, 10).Replace("</triangles>", $"</triangles><b:beamlattice xmlns:b=\"{b}\" radius=\"1\"><b:beams><b:beam v1=\"0\" v2=\"6\"/></b:beams></b:beamlattice>", StringComparison.Ordinal);
        var read = Read(ThreeMf(Model(box, "<item objectid=\"1\"/>", extra: $" xmlns:b=\"{b}\" requiredextensions=\"b\"")));
        Assert.Contains("beam lattices", Assert.Single(read.Notes, n => n.Code == "swarf.import-3mf-left-out").Message, StringComparison.Ordinal);
        Assert.Single(read.Bodies);
    }

    [Fact]
    public void An_extension_the_file_requires_that_Swarf_doesnt_know_is_refused_and_encrypted_content_too()
    {
        Assert.Equal("swarf.import-3mf-extension",
            Refused(ThreeMf(Model(BoxObject(1, 1, 1, 1), "<item objectid=\"1\"/>", extra: " xmlns:q=\"http://example.com/unknown\" requiredextensions=\"q\""))).Code);
        Assert.Equal("swarf.import-3mf-encrypted",
            Refused(ThreeMf(Model(BoxObject(1, 1, 1, 1), "<item objectid=\"1\"/>", extra: " xmlns:sc=\"http://schemas.microsoft.com/3dmanufacturing/securecontent/2019/04\" requiredextensions=\"sc\""))).Code);
        var keystore = Rels.Replace("</Relationships>",
            "<Relationship Id=\"k\" Target=\"/Secure/keystore.xml\" Type=\"http://schemas.microsoft.com/3dmanufacturing/2019/04/keystore\"/></Relationships>", StringComparison.Ordinal);
        Assert.Equal("swarf.import-3mf-encrypted",
            Refused(Zip(("[Content_Types].xml", Types), ("_rels/.rels", keystore), ("3D/3dmodel.model", Model(BoxObject(1, 1, 1, 1), "<item objectid=\"1\"/>")))).Code);
    }

    [Fact]
    public void The_production_extensions_objects_in_another_model_part_are_read()
    {
        const string p = "http://schemas.microsoft.com/3dmanufacturing/production/2015/06";
        var root = Model($"<object id=\"5\" type=\"model\" name=\"wrapper\"><components><component p:path=\"/3D/Objects/object_1.model\" objectid=\"1\"/></components></object>",
                         "<item objectid=\"5\"/>", extra: $" xmlns:p=\"{p}\" requiredextensions=\"p\"");
        var part = Model(BoxObject(1, 10, 10, 10, "inner"), "");
        var read = Read(ThreeMf(root, ("3D/Objects/object_1.model", part)));
        Assert.Equal("wrapper", Assert.Single(read.Bodies).Name);
        Assert.Equal(1000, MeshHealth.Of(read.Bodies[0].Mesh, "mm", Token).Volume!.Value, 9);

        // A path leaving the package is refused, never followed.
        var away = root.Replace("/3D/Objects/object_1.model", "/../../etc/passwd", StringComparison.Ordinal);
        Assert.Equal("swarf.import-3mf-unsafe-path", Refused(ThreeMf(away)).Code);
    }

    [Fact]
    public void A_3MF_reads_the_same_in_a_culture_with_a_decimal_comma()
    {
        var bytes = ThreeMf(Model(BoxObject(1, 1.5, 2.5, 3.5), "<item objectid=\"1\" transform=\"1 0 0 0 1 0 0 0 1 0.5 0 0\"/>"));
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var mesh = Assert.Single(Read(bytes).Bodies).Mesh;
            Assert.Equal(2, mesh.Box.Max.X, 9);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    // ----- Hostile files: each refused quickly with a code, before the work it would cost

    [Fact]
    public void A_zip_claiming_more_entries_than_Swarf_reads_is_refused_before_its_directory_is_read()
    {
        // An end record alone claiming 65,000 entries: refused from those 22 bytes, with nothing else read.
        var end = new byte[22];
        BitConverter.TryWriteBytes(end.AsSpan(0), 0x06054b50u);
        BitConverter.TryWriteBytes(end.AsSpan(10), (ushort)65_000);
        Assert.Equal(65_000, ThreeMfReader.EntryCount(end));
        Assert.Equal("swarf.import-too-large", Refused(end).Code);
        // And a real one with more than a small bound.
        Assert.Equal("swarf.import-too-large", Refused(ThreeMf(Model(BoxObject(1, 1, 1, 1), "<item objectid=\"1\"/>")), new ThreeMfLimits { MaxEntries = 2 }).Code);
    }

    [Fact]
    public void A_zip_bomb_is_refused_as_it_decompresses_past_the_bound_whatever_it_claims()
    {
        // A megabyte of spaces (broken by empty elements) in the model compresses to about a kilobyte; the bound of 64 KB stops it there.
        var bomb = Model(BoxObject(1, 1, 1, 1) + string.Concat(Enumerable.Repeat(new string(' ', 1020) + "<x/>", 1024)), "<item objectid=\"1\"/>");
        var bytes = ThreeMf(bomb);
        Assert.True(bytes.Length < 16 * 1024);
        Assert.Equal("swarf.import-too-large", Refused(bytes, new ThreeMfLimits { MaxPartBytes = 64 * 1024 }).Code);
        Assert.Equal("swarf.import-too-large", Refused(bytes, new ThreeMfLimits { MaxTotalBytes = 64 * 1024 }).Code);
        Assert.Single(Read(bytes).Bodies); // within the default bounds, it is an ordinary file
    }

    [Fact]
    public void Too_many_vertices_triangles_or_too_deep_a_nesting_are_refused_as_they_are_read()
    {
        var box = ThreeMf(Model(BoxObject(1, 1, 1, 1), "<item objectid=\"1\"/>"));
        Assert.Equal("swarf.import-too-large", Refused(box, new ThreeMfLimits { MaxVertices = 7 }).Code);
        Assert.Equal("swarf.import-too-large", Refused(box, new ThreeMfLimits { MaxTriangles = 11 }).Code);
        Assert.Equal("swarf.import-too-large", Refused(box, new ThreeMfLimits { MaxDepth = 4 }).Code);
        var deep = Model(BoxObject(1, 1, 1, 1), "<item objectid=\"1\"/>").Replace("</resources>", string.Concat(Enumerable.Repeat("<x>", 40)) + string.Concat(Enumerable.Repeat("</x>", 40)) + "</resources>", StringComparison.Ordinal);
        Assert.Equal("swarf.import-too-large", Refused(ThreeMf(deep)).Code);
    }

    [Fact]
    public void Components_that_would_place_too_many_triangles_are_refused_before_any_is_placed()
    {
        // Ten of ten of ten of a box: 12,000 triangles placed from 12 read, refused at a bound of 10,000 by counting alone.
        static string Of(int id, int inner) => $"<object id=\"{id}\" type=\"model\"><components>{string.Concat(Enumerable.Repeat($"<component objectid=\"{inner}\"/>", 10))}</components></object>";
        var model = Model(BoxObject(1, 1, 1, 1) + Of(2, 1) + Of(3, 2) + Of(4, 3), "<item objectid=\"4\"/>");
        Assert.Equal("swarf.import-too-large", Refused(ThreeMf(model), new ThreeMfLimits { MaxTriangles = 10_000 }).Code);
        // An object made of itself is refused by the nesting's bound, never followed for ever.
        var loop = Model("<object id=\"1\" type=\"model\"><components><component objectid=\"1\"/></components></object>", "<item objectid=\"1\"/>");
        Assert.Equal("swarf.import-too-large", Refused(ThreeMf(loop)).Code);
    }

    [Fact]
    public void Indices_names_and_numbers_are_checked_before_use()
    {
        var past = BoxObject(1, 1, 1, 1).Replace("v3=\"7\"/>", "v3=\"8\"/>", StringComparison.Ordinal);
        Assert.Equal("swarf.import-3mf-unreadable", Refused(ThreeMf(Model(past, "<item objectid=\"1\"/>"))).Code);
        Assert.Equal("swarf.import-3mf-unreadable", Refused(ThreeMf(Model(BoxObject(1, 1, 1, 1), "<item objectid=\"2\"/>"))).Code);
        var nan = BoxObject(1, 1, 1, 1).Replace("x=\"1\"", "x=\"NaN\"", StringComparison.Ordinal);
        Assert.Equal("swarf.import-3mf-not-finite", Refused(ThreeMf(Model(nan, "<item objectid=\"1\"/>"))).Code);
        Assert.Equal("swarf.import-3mf-unreadable", Refused(ThreeMf(Model(BoxObject(1, 1, 1, 1), "<item objectid=\"1\" transform=\"0 0 0 0 0 0 0 0 0 0 0 0\"/>"))).Code);
        Assert.Equal("swarf.import-3mf-empty", Refused(ThreeMf(Model(BoxObject(1, 1, 1, 1), ""))).Code);
        Assert.Equal("swarf.import-3mf-unreadable", Refused(Encoding.ASCII.GetBytes("solid not a zip")).Code);
    }

    [Fact]
    public void A_DTD_an_entity_or_a_file_named_to_leave_the_archive_is_refused()
    {
        var dtd = "<?xml version=\"1.0\"?><!DOCTYPE model [<!ENTITY e SYSTEM \"file:///etc/passwd\">]>" + Model(BoxObject(1, 1, 1, 1), "<item objectid=\"1\"/>")[38..];
        Assert.Equal("swarf.import-3mf-unreadable", Refused(ThreeMf(dtd)).Code);
        Assert.Equal("swarf.import-3mf-unsafe-path", Refused(ThreeMf(Model(BoxObject(1, 1, 1, 1), "<item objectid=\"1\"/>"), ("../outside.txt", "x"))).Code);
        Assert.Equal("swarf.import-3mf-unreadable", Refused(Zip(("[Content_Types].xml", Types), ("_rels/.rels", Rels), ("3D/3dmodel.model", Model(BoxObject(1, 1, 1, 1), "<item objectid=\"1\"/>")),
                                                               ("3D/3DMODEL.model", "x"))).Code);
    }

    // ----- Round trips

    [Fact]
    public async Task Every_kept_models_3MF_as_Swarf_writes_it_reads_back_as_the_same_bodies()
    {
        var root = ExportSweep.Root();
        var all = Environment.GetEnvironmentVariable(SuppressExportSweepTests.AllSwitch) == "1";
        var files = ExportSweep.KeptFiles(root);
        files = all ? files : [.. files.Where((f, i) => !f.Contains('/') || i % 8 == 0)];
        var read = 0;
        foreach (var file in files)
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token));
            var results = await new Evaluator().Evaluate(graph, Token);
            if (graph.Nodes.LastOrDefault(n => results.GetValueOrDefault(n.Id) is PartValue) is not { } last)
            {
                continue;
            }

            ShapeFile written;
            try
            {
                written = ShapeExport.Write(graph, results, ShapeFormat.ThreeMf, last.Id, Token);
            }
            catch (ShapeExportException)
            {
                continue; // a model the export refuses (inside out, too fine) is its own test's
            }

            var mesh = Assert.IsType<MeshValue>(await Imported(written.Data, Path.GetFileNameWithoutExtension(file) + ".3mf"));
            var part = ((PartValue)results[last.Id]).Part;
            Assert.Equal(written.Bodies, mesh.Bodies.Count);
            var names = written.BodyNames.Select((n, i) => n ?? (written.Bodies == 1 ? Path.GetFileNameWithoutExtension(file) : $"{Path.GetFileNameWithoutExtension(file)} {i + 1}")).Select(n => ImportNames.Body(n, out bool _)).ToList(); // by the one rule for names from a file
            Assert.Equal(names, mesh.Bodies.Select(b => b.Name));
            var tolerance = graph.Settings.Export.Millimetres;
            var solids = part.Solids();
            Assert.Equal(solids.Count, mesh.Bodies.Count);
            for (var i = 0; i < solids.Count; i++)
            {
                // Kerf's mesh of a cone's side has triangles of no width along a straight edge that ends at its tip (Kerf request
                // 133), which the import reads as crossing and so gives no volume. The mesh is closed, and its volume is looked at.
                var health = mesh.Bodies[i].Health;
                var volume = health.Volume ?? (health is { Closed: true, Degenerate: > 0, FlippedEdges: 0, OverSharedEdges: 0 } ? health.SignedVolume : null);
                Assert.True(volume is not null, $"{file}: body {i + 1} has no volume as read back: {health.Said}");
                Assert.InRange(volume!.Value, solids[i].Volume - (tolerance * solids[i].Area) - 1e-3, solids[i].Volume + (tolerance * solids[i].Area) + 1e-3);
            }

            read++;
        }

        output.WriteLine($"{read} kept models written as 3MF and read back.");
        Assert.True(read >= 5);
    }
}
