using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// glTF read as meshes (C28): each mesh the scene places a body, turned Z up from Y up, from metres to millimetres, its name
/// kept; what can't be read refused in a maker's words, what is left out said, and every bound held. The files are written
/// here by hand, as the glTF 2.0 specification lays them out.
/// </summary>
public sealed class GltfImportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A box 10 × 30 × 20 mm in glTF's axes (Y up), in metres: 10 × 20 × 30 mm with Z up.
    private static byte[] Data(float scale = 0.001f)
    {
        (float X, float Y, float Z)[] corners = [(0, 0, 0), (10, 0, 0), (10, 30, 0), (0, 30, 0), (0, 0, 20), (10, 0, 20), (10, 30, 20), (0, 30, 20)];
        ushort[] triangles = [0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7];
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        foreach (var (x, y, z) in corners)
        {
            w.Write(x * scale);
            w.Write(y * scale);
            w.Write(z * scale);
        }

        foreach (var i in triangles)
        {
            w.Write(i);
        }

        return stream.ToArray();
    }

    private static JsonNode Json(string text) => JsonNode.Parse(text)!;

    private static JsonObject Document(string nodes = """[{"mesh":0,"name":"lid"}]""", string roots = "0", byte[]? data = null)
    {
        data ??= Data();
        return (JsonObject)Json($$"""
            {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[{{roots}}]}],"nodes":{{nodes}},
             "meshes":[{"name":"box","primitives":[{"attributes":{"POSITION":0},"indices":1}]}],
             "buffers":[{"byteLength":{{data.Length}},"uri":"data:application/octet-stream;base64,{{Convert.ToBase64String(data)}}"}],
             "bufferViews":[{"buffer":0,"byteLength":96},{"buffer":0,"byteOffset":96,"byteLength":72}],
             "accessors":[{"bufferView":0,"componentType":5126,"count":8,"type":"VEC3","min":[0,0,0],"max":[0.01,0.03,0.02]},
                          {"bufferView":1,"componentType":5123,"count":36,"type":"SCALAR"}]}
            """);
    }

    private static byte[] Text(JsonObject document) => Encoding.UTF8.GetBytes(document.ToJsonString());

    private static byte[] Glb(JsonObject document, byte[]? data = null)
    {
        data ??= Data();
        document["buffers"] = Json($$"""[{"byteLength":{{data.Length}}}]""");
        var json = Text(document);
        var padded = json.Length + ((4 - (json.Length % 4)) % 4);
        var bytes = new byte[12 + 8 + padded + 8 + data.Length];
        "glTF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), (uint)bytes.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), (uint)padded);
        "JSON"u8.CopyTo(bytes.AsSpan(16));
        bytes.AsSpan(20, padded).Fill((byte)' ');
        json.CopyTo(bytes, 20);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20 + padded), (uint)data.Length);
        "BIN\0"u8.CopyTo(bytes.AsSpan(24 + padded));
        data.CopyTo(bytes, 28 + padded);
        return bytes;
    }

    private static async Task<Value> Imported(byte[] bytes, string name = "part.glb", params (string, Argument)[] more) => await ImportTests.Imported(BuiltIn.ImportMeshId, name, bytes, more);

    private static async Task<MeshValue> Mesh(byte[] bytes, string name = "part.glb") => Assert.IsType<MeshValue>(await Imported(bytes, name));

    private static async Task<MeshValue> Mesh(JsonObject document) => await Mesh(Text(document), "part.gltf");

    private static async Task<string> Refused(byte[] bytes, string name = "part.gltf")
    {
        var error = Assert.IsType<ErrorValue>(await Imported(bytes, name));
        Assert.NotNull(error.Try);
        Assert.Contains(name, error.Message, StringComparison.Ordinal);
        return error.Code;
    }

    private static (double, double, double) Size(MeshValue mesh) => (Math.Round(mesh.Health.Size.X, 5), Math.Round(mesh.Health.Size.Y, 5), Math.Round(mesh.Health.Size.Z, 5));

    // ----- What comes in

    [Fact]
    public async Task A_glb_and_a_gltf_that_holds_its_data_are_one_mesh_in_millimetres_with_Z_up()
    {
        foreach (var (bytes, name) in new[] { (Glb(Document()), "part.glb"), (Text(Document()), "part.gltf"), ([.. "\uFEFF"u8, .. Text(Document())], "PART.GLTF") })
        {
            var mesh = await Mesh(bytes, name);
            Assert.Equal("lid", Assert.Single(mesh.Bodies).Name);
            Assert.Equal((10, 20, 30), Size(mesh));
            Assert.Equal(6000, mesh.Health.Volume!.Value, 2);
            Assert.True(mesh.Health.Sound);
            Assert.Contains("in metres, converted to mm", mesh.Summary, StringComparison.Ordinal);
            Assert.Empty(mesh.Warnings);
        }
    }

    [Fact]
    public async Task What_was_Y_up_in_the_file_is_Z_up_in_Swarf()
    {
        // glTF's +Y is up and its front faces +Z: a node 100 mm up is at Z 100, one 100 mm to the front at Y -100.
        var up = await Mesh(Document("""[{"mesh":0,"translation":[0,0.1,0]}]"""));
        Assert.Equal(100, up.Mesh.Box.Min.Z, 4);
        var front = await Mesh(Document("""[{"mesh":0,"translation":[0,0,0.1]}]"""));
        Assert.Equal(-100, front.Mesh.Box.Max.Y, 4);
        Assert.Equal(0, front.Mesh.Box.Min.Z, 4);
    }

    [Theory]
    [InlineData("""{"mesh":0,"scale":[2,2,2]}""", 48000)]
    [InlineData("""{"mesh":0,"scale":[2,1,1]}""", 12000)]
    [InlineData("""{"mesh":0,"scale":[-1,1,1]}""", 6000)]
    [InlineData("""{"mesh":0,"rotation":[0.7071068,0,0,0.7071068]}""", 6000)]
    [InlineData("""{"mesh":0,"matrix":[1,0,0,0,0.5,1,0,0,0,0,1,0,0.01,0.02,0.03,1]}""", 6000)]
    public async Task A_nodes_transform_is_applied_and_the_mesh_still_faces_out(string node, double volume)
    {
        var mesh = await Mesh(Document($"[{node}]"));
        Assert.Equal(volume, mesh.Health.Volume!.Value, 1);
        Assert.False(mesh.Health.InsideOut);
        Assert.True(mesh.Health.Sound);
    }

    [Fact]
    public async Task Nested_nodes_are_placed_through_every_parent_and_each_mesh_is_a_body_named_by_the_nearest_name()
    {
        // A group 100 mm along X at twice the size: its child 10 mm along stands at 120. The nameless one is named by its
        // mesh, and names said twice are numbered.
        var mesh = await Mesh(Document("""
            [{"name":"group","translation":[0.1,0,0],"scale":[2,2,2],"children":[1,2,3]},
             {"mesh":0,"name":"lid","translation":[0.01,0,0]},{"mesh":0,"name":"lid","translation":[0.1,0,0]},{"mesh":0,"translation":[0.2,0,0]}]
            """));
        Assert.Equal(["lid", "lid (2)", "box"], mesh.Bodies.Select(b => b.Name));
        Assert.Equal(120, mesh.Bodies[0].Mesh.Box.Min.X, 3);
        Assert.Equal(48000 * 3, mesh.Health.Volume!.Value, 0);
    }

    [Fact]
    public async Task A_body_with_no_name_in_the_file_is_named_after_the_file()
    {
        var document = Document("""[{"mesh":0},{"mesh":0,"translation":[1,0,0]}]""", "0,1");
        ((JsonObject)document["meshes"]![0]!).Remove("name");
        Assert.Equal(["part 1", "part 2"], (await Mesh(document)).Bodies.Select(b => b.Name));
    }

    [Fact]
    public async Task Swarfs_own_export_comes_back_the_same_size_with_its_names()
    {
        var part = new Part([(Kerf.Topology.Shape)Kerf.Construction.Primitives.Box(10, 20, 30).Value.Shape,
                             (Kerf.Topology.Shape)Kerf.Construction.Primitives.Cylinder(5, 12).Value.Shape.Moved(Kerf.Topology.Placement.Translation(new Kerf.Geometry.Vector3D(40, 0, 3)))]);
        var glb = ShapeExport.Write(new ExportTarget(new NodeId("pair"), "pair", part, [new("base", part.Solids()[0]), new("pin", part.Solids()[1])]), ShapeFormat.Gltf, ExportSettings.Default, cancellationToken: Token).Data;
        var mesh = await Mesh(glb);
        Assert.Equal(["base", "pin"], mesh.Bodies.Select(b => b.Name));
        Assert.All(mesh.Bodies, b => Assert.True(b.Health.Sound, b.Health.Said));
        Assert.Equal(6000, mesh.Bodies[0].Health.Volume!.Value, 2);
        Assert.Equal(Math.PI * 25 * 12, mesh.Bodies[1].Health.Volume!.Value, Math.PI * 25 * 12 * 0.005);
        Assert.Equal(3, mesh.Bodies[1].Mesh.Box.Min.Z, 4);
        Assert.Equal(35, mesh.Bodies[1].Mesh.Box.Min.X, 0.02);
    }

    // ----- What is said

    [Fact]
    public async Task Colours_pictures_and_animations_are_left_out_with_a_quiet_note()
    {
        var document = Document();
        document["materials"] = Json("""[{"pbrMetallicRoughness":{"baseColorFactor":[1,0,0,1]}}]""");
        document["images"] = Json("""[{"uri":"skin.png"}]""");
        document["textures"] = Json("""[{"source":0}]""");
        var note = Assert.Single((await Mesh(document)).Warnings);
        Assert.Equal((GltfReader.LooksLeftOut, true), (note.Code, note.Note));
        Assert.Contains("colours and materials, pictures on its surfaces are left out", note.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Another_scene_and_a_mesh_the_scene_doesnt_place_are_said()
    {
        var document = Document("""[{"mesh":0,"name":"shown"},{"mesh":1,"name":"other"}]""");
        document["scenes"] = Json("""[{"nodes":[0]},{"nodes":[1]}]""");
        ((JsonArray)document["meshes"]!).Add(document["meshes"]![0]!.DeepClone());
        var mesh = await Mesh(document);
        Assert.Equal("shown", Assert.Single(mesh.Bodies).Name);
        Assert.Contains("another scene", Assert.Single(mesh.Warnings, w => w.Code == "swarf.import-gltf-left-out").Message, StringComparison.Ordinal);
        document["scene"] = 1;
        Assert.Equal("other", Assert.Single((await Mesh(document)).Bodies).Name);
    }

    [Fact]
    public async Task A_posed_figure_and_copies_by_an_extension_are_warned_of()
    {
        var skinned = Document("""[{"mesh":0,"skin":0},{"name":"joint"}]""", "0,1");
        skinned["skins"] = Json("""[{"joints":[1]}]""");
        Assert.Contains((await Mesh(skinned)).Warnings, w => w.Code == "swarf.import-gltf-posed");
        var copied = Document("""[{"mesh":0,"extensions":{"EXT_mesh_gpu_instancing":{"attributes":{"TRANSLATION":0}}}}]""");
        copied["extensionsUsed"] = Json("""["EXT_mesh_gpu_instancing"]""");
        Assert.Contains((await Mesh(copied)).Warnings, w => w.Code == "swarf.import-gltf-copies");
    }

    // A node the file hides hides all it holds (KHR_node_visibility), whichever way the file is kept and whether or not it
    // says it can't be read without it; Kerf reads past it without a word.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task What_the_file_hides_is_left_out_and_said(bool glb, bool required)
    {
        const string hide = """ "extensions":{"KHR_node_visibility":{"visible":false}} """;
        JsonObject With(string nodes, string roots)
        {
            var document = Document(nodes.Replace("HIDE", hide, StringComparison.Ordinal), roots);
            document["extensionsUsed"] = Json("""["KHR_node_visibility"]""");
            if (required)
            {
                document["extensionsRequired"] = Json("""["KHR_node_visibility"]""");
            }

            return document;
        }

        async Task<Value> Read(JsonObject document) => glb ? await Imported(Glb(document)) : await Imported(Text(document), "part.gltf");

        var one = Assert.IsType<MeshValue>(await Read(With("""[{"mesh":0,"name":"a"},{"mesh":0,"name":"b",HIDE}]""", "0,1")));
        Assert.Equal(["a"], one.Bodies.Select(b => b.Name));
        Assert.Equal(6000, one.Health.Volume!.Value, 2);
        Assert.Contains("hides a part of its scene", Assert.Single(one.Warnings).Message, StringComparison.Ordinal);

        // A group hidden takes what it holds, however deep, and one shown inside it too; a child hidden leaves its parent.
        var deep = Assert.IsType<MeshValue>(await Read(With("""
            [{"name":"g",HIDE,"children":[1,2]},{"mesh":0,"name":"b","children":[3]},{"mesh":0,"name":"c","extensions":{"KHR_node_visibility":{"visible":true}}},{"mesh":0,"name":"d"},
             {"mesh":0,"name":"e","children":[5,6],"translation":[1,0,0]},{"mesh":0,"name":"f",HIDE},{"mesh":0,"name":"h","translation":[0,1,0]}]
            """, "0,4")));
        // The parent (a node of a mesh and of others goes by its mesh's name, as Kerf gives it) and the child still shown.
        Assert.Equal(["box", "h"], deep.Bodies.Select(b => b.Name).Order());
        Assert.Contains("hides 4 parts of its scene", Assert.Single(deep.Warnings, w => w.Code == GltfReader.HiddenLeftOut).Message, StringComparison.Ordinal);

        // A file of no scenes: a hidden child is no root of its own.
        var bare = With("""[{"mesh":0,"name":"a","children":[1]},{"mesh":0,"name":"b",HIDE}]""", "0");
        bare.Remove("scenes");
        bare.Remove("scene");
        Assert.Equal("a", Assert.Single(Assert.IsType<MeshValue>(await Read(bare)).Bodies).Name);

        var none = Assert.IsType<ErrorValue>(await Read(With("""[{"mesh":0,HIDE}]""", "0")));
        Assert.Equal("swarf.import-gltf-empty", none.Code);
        Assert.Contains("hides every part", none.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_extension_used_that_isnt_of_its_looks_is_named_as_not_read()
    {
        async Task<IReadOnlyList<Notice>> Using(params string[] extensions)
        {
            var document = Document();
            document["extensionsUsed"] = new JsonArray([.. extensions.Select(e => (JsonNode)e)]);
            return (await Mesh(document)).Warnings;
        }

        Assert.Contains("(MSFT_lod)", Assert.Single(await Using("MSFT_lod", "KHR_materials_unlit")).Message, StringComparison.Ordinal);
        var many = Assert.Single(await Using("A", "B\n", "C", "D", "E", "F", "G"));
        Assert.Equal((GltfReader.ExtensionUnread, false), (many.Code, many.Note));
        Assert.Contains("(A, B", many.Message, StringComparison.Ordinal);
        Assert.Contains("and 2 more)", many.Message, StringComparison.Ordinal);
        Assert.Empty(await Using("KHR_node_visibility", "KHR_texture_transform", "KHR_lights_punctual", "KHR_draco_mesh_compression", "KHR_xmp_json_ld"));
    }

    [Fact]
    public async Task A_data_address_in_capitals_is_read_and_what_cant_be_never_repeats_it()
    {
        var document = Document();
        var uri = document["buffers"]![0]!["uri"]!.GetValue<string>();
        document["buffers"]![0]!["uri"] = "DATA" + uri[4..];
        Assert.Equal((10, 20, 30), Size(await Mesh(document)));
        document["buffers"]![0]!["uri"] = "DATA:" + new string('A', 200_000);
        var error = Assert.IsType<ErrorValue>(await Imported(Text(document), "part.gltf"));
        Assert.Equal("swarf.import-gltf-unreadable", error.Code);
        Assert.InRange((error.Message + error.Try + error.Detail).Length, 1, 1000);
    }

    [Fact]
    public async Task Lines_beside_triangles_are_left_out_and_said_and_lines_alone_are_nothing_to_import()
    {
        var document = Document();
        ((JsonArray)document["meshes"]![0]!["primitives"]!).Add(Json("""{"attributes":{"POSITION":0},"mode":1}"""));
        var mesh = await Mesh(document);
        Assert.Contains(mesh.Warnings, w => w.Code == "swarf.import-gltf-not-triangles");
        Assert.Equal(12, mesh.Health.Triangles);
        ((JsonArray)document["meshes"]![0]!["primitives"]!).RemoveAt(0);
        Assert.Equal("swarf.import-gltf-empty", await Refused(Text(document)));
    }

    [Theory]
    [InlineData(1f, "large", "0.001")] // millimetres written as metres: a 30 m box
    [InlineData(0.00001f, "small", "Scale")]
    public async Task A_size_unlikely_for_a_part_is_warned_of_and_never_changed(float scale, string said, string hint)
    {
        var mesh = await Mesh(Glb(Document(), Data(scale)));
        var warning = Assert.Single(mesh.Warnings, w => w.Code == GltfReader.SizeUnlikely);
        Assert.Contains(said, warning.Message, StringComparison.Ordinal);
        Assert.Contains(hint, warning.Try!, StringComparison.Ordinal);
        Assert.Equal(30000.0 * scale, mesh.Health.Size.Z, 30.0 * scale);
    }

    [Fact]
    public async Task A_unit_chosen_isnt_used_and_that_is_said()
    {
        var mesh = Assert.IsType<MeshValue>(await Imported(Glb(Document()), more: ("unit", new Literal(new ChoiceValue("in")))));
        Assert.Equal((10, 20, 30), Size(mesh));
        Assert.Contains(mesh.Warnings, w => w.Code == "swarf.import-gltf-unit-ignored");
    }

    // ----- What is refused

    [Fact]
    public async Task Data_in_another_file_is_refused_saying_to_use_a_glb()
    {
        var document = Document();
        document["buffers"]![0]!["uri"] = "part.bin";
        var error = Assert.IsType<ErrorValue>(await Imported(Text(document), "part.gltf"));
        Assert.Equal("swarf.import-gltf-outside-file", error.Code);
        Assert.Contains("part.bin", error.Message, StringComparison.Ordinal);
        Assert.Contains(".glb", error.Try!, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("KHR_draco_mesh_compression", "swarf.import-gltf-compressed")]
    [InlineData("EXT_meshopt_compression", "swarf.import-gltf-compressed")]
    [InlineData("KHR_mesh_quantization", "swarf.import-gltf-compressed")]
    [InlineData("ACME_unknown", "swarf.import-gltf-extension")]
    public async Task An_extension_needed_for_the_shape_is_refused(string extension, string code)
    {
        var document = Document();
        document["extensionsUsed"] = Json($"[\"{extension}\"]");
        document["extensionsRequired"] = Json($"[\"{extension}\"]");
        Assert.Equal(code, await Refused(Text(document)));
    }

    [Fact]
    public async Task An_extension_of_its_looks_alone_is_read_without_it_and_said()
    {
        var document = Document();
        document["extensionsUsed"] = Json("""["KHR_materials_unlit"]""");
        document["extensionsRequired"] = Json("""["KHR_materials_unlit"]""");
        Assert.True(Assert.Single((await Mesh(document)).Warnings).Note);
    }

    [Fact]
    public async Task What_isnt_glTF_or_is_damaged_is_said_as_that()
    {
        Assert.Equal("swarf.import-gltf-not-gltf", await Refused([]));
        Assert.Equal("swarf.import-gltf-not-gltf", await Refused("hello"u8.ToArray()));
        Assert.Equal("swarf.import-gltf-not-gltf", await Refused("{}"u8.ToArray()));
        Assert.Equal("swarf.import-gltf-damaged", await Refused("{\"asset\":"u8.ToArray()));
        Assert.Equal("swarf.import-gltf-truncated", await Refused(Glb(Document())[..^20], "part.glb"));
        Assert.Equal("swarf.import-gltf-truncated", await Refused("glTF"u8.ToArray(), "part.glb"));
        var old = Document();
        old["asset"] = Json("""{"version":"1.0"}""");
        Assert.Equal("swarf.import-gltf-old", await Refused(Text(old)));
        var sparse = Document();
        sparse["accessors"]![0]!["sparse"] = Json("""{"count":1,"indices":{"bufferView":1,"componentType":5123},"values":{"bufferView":0}}""");
        Assert.Equal("swarf.import-gltf-sparse", await Refused(Text(sparse)));
        Assert.Equal("swarf.import-gltf-damaged", await Refused(Text(Document("""[{"mesh":0,"children":[1]},{"children":[0]}]"""))));
        Assert.Equal("swarf.import-gltf-damaged", await Refused(Text(Document("""[{"mesh":7}]"""))));
        Assert.Equal("swarf.import-gltf-empty", await Refused(Text(Document("""[{"name":"nothing"}]"""))));
        Assert.Equal("swarf.import-gltf-too-far", await Refused(Text(Document("""[{"mesh":0,"translation":[2000,0,0]}]"""))));
    }

    [Fact]
    public void A_small_file_that_places_far_more_than_it_holds_is_refused_before_anything_is_placed()
    {
        var nodes = $"[{string.Join(",", Enumerable.Repeat("""{"mesh":0}""", 200))}]";
        var bytes = Text(Document(nodes, string.Join(",", Enumerable.Range(0, 200))));
        string Code(GltfLimits limits) => Assert.Throws<ImportException>(() => GltfReader.Read(bytes, "part.gltf", Token, limits)).Code;
        Assert.Equal(200, GltfReader.Read(bytes, "part.gltf", Token).Bodies.Count);
        Assert.Equal("swarf.import-too-large", Code(new GltfLimits { MaxTriangles = 1000 }));
        Assert.Equal("swarf.import-too-large", Code(new GltfLimits { MaxVertices = 1000 }));
        Assert.Equal("swarf.import-too-large", Code(new GltfLimits { MaxBodies = 100 }));
        Assert.Equal("swarf.import-too-large", Code(new GltfLimits { MaxNodes = 100 }));
        Assert.Equal("swarf.import-too-large", Code(new GltfLimits { MaxTokens = 100 }));
        // A count no data could hold, past what is read.
        var claimed = Document();
        claimed["accessors"]![1]!["count"] = 2_000_000_000;
        Assert.Equal("swarf.import-too-large", Assert.Throws<ImportException>(() => GltfReader.Read(Text(claimed), "part.gltf", Token)).Code);
        // Nodes nested deeper than Kerf's model holds, under JSON's own depth, as nodes name each other by number.
        var deep = $"[{string.Join(",", Enumerable.Range(1, 2000).Select(i => $$"""{"children":[{{i}}]}"""))},{"{"}\"mesh\":0{"}"}]";
        Assert.Equal("swarf.import-too-large", Assert.Throws<ImportException>(() => GltfReader.Read(Text(Document(deep)), "part.gltf", Token)).Code);
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => GltfReader.Read(bytes, "part.gltf", stopped.Token));
    }

    // ----- What is made of it

    [Fact]
    public async Task It_is_cut_moved_made_a_solid_saved_and_exported_as_C_sharp_that_builds_the_same()
    {
        var mesh = Graphs.Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded("part.glb", Glb(Document())))));
        var moved = Graphs.Node.Create("op.move", 1, ("shape", new NodeReference(mesh.Id)), ("by", Literals.Vector(3.3, -1.7, 0.1)));
        var solid = Graphs.Node.Create(BuiltIn.MeshSolidId, 1, ("mesh", new NodeReference(moved.Id)));
        var graph = GraphFile.Read(Encoding.UTF8.GetBytes(GraphFile.Write(Graph.Of(mesh, moved, solid))));
        var results = await new Evaluator { Caches = false }.Evaluate(graph, Token);
        var part = Assert.IsType<PartValue>(results[solid.Id]).Part;
        Assert.Equal(6000, part.Volume, 2);
        Assert.Equal(6, part.Faces().Count);
        var built = (Part)ExportTests.Run(CSharpExport.Export(graph));
        Assert.Equal(part.Volume, built.Volume, 9);
        Assert.Equal(part.Faces().Count, built.Faces().Count);
    }

    [Fact]
    public void The_kinds_are_mapped_by_extension_in_any_case()
    {
        Assert.All(new[] { "a.glb", "A.GLB", "a.gltf" }, n => Assert.Equal(BuiltIn.ImportMeshId, ImportFiles.OperationFor(n)));
        Assert.All(new[] { "a.brep", "A.BRP" }, n => Assert.Equal(BuiltIn.ImportBrepId, ImportFiles.OperationFor(n)));
        Assert.Contains("glTF (.glb, .gltf)", ImportFiles.KindsSaid, StringComparison.Ordinal);
        Assert.Contains("BREP (.brep, .brp)", ImportFiles.KindsSaid, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_fault_of_Kerfs_reader_is_said_as_Kerfs_never_as_the_files()
    {
        using var planted = KerfSeam.Faults((site, _) => site == "gltf-read"
            ? [Kerf.Diagnostic.Error(new Kerf.DiagnosticCode(KerfFaults.Fault), "The glTF data couldn't be read: Kerf's reader met a fault of its own.")] : null);
        var file = ImportFiles.Embedded("part.glb", Glb(Document()));
        var node = Graphs.Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(file)));
        var fault = Assert.IsType<ErrorValue>((await new Evaluator { Caches = false }.Evaluate(Graph.Of(node), Token))[node.Id]);
        Assert.Equal(KerfFaults.Fault, fault.Code);
        Assert.EndsWith(Explain.Report, fault.Try, StringComparison.Ordinal);
    }
}
