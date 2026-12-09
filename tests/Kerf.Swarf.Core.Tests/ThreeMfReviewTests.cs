using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using static Kerf.Swarf.Core.Tests.ThreeMfImportTests;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What the first review of 3MF found, each kept: a damaged file never lets an exception of .NET's through (one boundary,
/// and a seeded mutation of every fixture); the work a file can cost is bounded before it is done (placed vertices, a
/// string's length), measured by what is allocated; bodies that touch are made solid in the C# as in the graph; and the
/// slicers' files, part names in another case, small scales, names a body can't hold and the words for a bad number.
/// </summary>
public sealed class ThreeMfReviewTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ThreeMfModel Read(byte[] bytes, ThreeMfLimits? limits = null, string name = "part.3mf") => ThreeMfReader.Read(bytes, name, Token, limits);

    private static Value Imported(byte[] bytes) => MeshImport.ReadThreeMf(ImportFiles.Embedded("part.3mf", bytes), bytes, "mm", Token);

    /// <summary>The outcome of reading a file, by the reader's own words: read, or refused with a code; anything else fails.</summary>
    private static string Outcome(byte[] bytes, ThreeMfLimits? limits = null)
    {
        try
        {
            return $"read {Read(bytes, limits).Bodies.Count}";
        }
        catch (ImportException e)
        {
            Assert.StartsWith("swarf.", e.Code, StringComparison.Ordinal);
            Assert.DoesNotContain("Exception", e.Words, StringComparison.Ordinal);
            return e.Code;
        }
    }

    private static string Verts(int n) =>
        string.Concat(Enumerable.Range(0, n).Select(i => string.Create(CultureInfo.InvariantCulture, $"<vertex x=\"{i % 100}\" y=\"{i / 100 % 100}\" z=\"{i / 10000}\"/>")));

    // ----- 2. Damaged files: the reader's own refusal, never .NET's

    [Fact]
    public void A_mesh_inside_a_mesh_is_refused_and_its_indices_are_checked_whatever_follows()
    {
        const string three = "<vertices><vertex x=\"0\" y=\"0\" z=\"0\"/><vertex x=\"1\" y=\"0\" z=\"0\"/><vertex x=\"0\" y=\"1\" z=\"0\"/></vertices>";
        var empty = $"<object id=\"1\" type=\"model\"><mesh>{three}<triangles><triangle v1=\"0\" v2=\"1\" v3=\"999999\"/></triangles></mesh><object id=\"7\"/></object>";
        var full = $"<object id=\"1\" type=\"model\"><mesh>{three}<triangles><triangle v1=\"0\" v2=\"1\" v3=\"5\"/></triangles></mesh><object id=\"7\"><mesh/></object></object>";
        foreach (var model in new[] { empty, full })
        {
            var refused = Assert.IsType<ErrorValue>(Imported(ThreeMf(Model(model, "<item objectid=\"1\"/>"))));
            Assert.Equal("swarf.import-3mf-unreadable", refused.Code);
            Assert.Null(refused.Detail);
        }
    }

    [Fact]
    public void A_damaged_directory_or_relationships_part_is_the_readers_refusal_in_its_words()
    {
        var good = ThreeMf(Model(BoxObject(1, 10, 10, 10), "<item objectid=\"1\"/>"));
        var eocd = good.Length - 22;
        byte[] With(Action<byte[]> change)
        {
            var b = (byte[])good.Clone();
            change(b);
            return b;
        }

        var cases = new[]
        {
            With(b => { BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(eocd + 8), 1); BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(eocd + 10), 1); }),
            With(b => { BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(eocd + 8), 9); BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(eocd + 10), 9); }),
            With(b => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(eocd + 16), 5)),
            With(b => b[(int)BinaryPrimitives.ReadUInt32LittleEndian(good.AsSpan(eocd + 16)) + 30] ^= 0xFF),
            Zip(("_rels/.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship"), ("3D/3dmodel.model", Model(BoxObject(1, 1, 1, 1), "<item objectid=\"1\"/>"))),
            Zip(("_rels/.rels", "<?xml version=\"1.0\"?><!DOCTYPE r [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">&x;</Relationships>"),
                ("3D/3dmodel.model", Model(BoxObject(1, 1, 1, 1), "<item objectid=\"1\"/>"))),
        };
        foreach (var bytes in cases)
        {
            var refused = Assert.IsType<ErrorValue>(Imported(bytes));
            Assert.Contains(refused.Code, new[] { ThreeMfReader.Damaged, "swarf.import-3mf-unreadable" });
            Assert.Null(refused.Detail);
            Assert.DoesNotContain("End Of Central Directory", refused.Message, StringComparison.Ordinal);
        }

        // The C# export of a damaged 3MF refuses with the node's own code, never .NET's exception.
        var node = Graphs.Node.Create(BuiltIn.ImportMeshId, 1, [("file", new Literal(ImportFiles.Embedded("part.3mf", cases[0])))]);
        var refusal = Assert.Throws<ExportException>(() => CSharpExport.Export(Graph.Of(node)));
        Assert.Equal(ThreeMfReader.Damaged, refusal.Code);
    }

    [Fact]
    public void A_few_hundred_changes_to_each_fixture_are_read_or_refused_by_the_reader_never_anything_else()
    {
        const string P = " xmlns:p=\"http://schemas.microsoft.com/3dmanufacturing/production/2015/06\" requiredextensions=\"p\"";
        var fixtures = new List<byte[]>
        {
            ThreeMf(Model(BoxObject(1, 10, 20, 30, "plate"), "<item objectid=\"1\"/>")),
            ThreeMf(Model(BoxObject(1, 10, 10, 10, "cube") + "<object id=\"3\" type=\"model\"><components><component objectid=\"1\"/><component objectid=\"1\" transform=\"1 0 0 0 1 0 0 0 1 20 0 0\"/></components></object>",
                          "<item objectid=\"3\" transform=\"0 1 0 -1 0 0 0 0 1 5 5 5\"/>")),
            ThreeMf(Model("<object id=\"5\" type=\"model\" name=\"w\"><components><component p:path=\"/3D/Objects/o.model\" objectid=\"1\"/></components></object>", "<item objectid=\"5\"/>", extra: P),
                    ("3D/Objects/o.model", Model(BoxObject(1, 10, 10, 10), ""))),
        };
        // Small bounds, so no change can make the reading long.
        var limits = new ThreeMfLimits { MaxPartBytes = 1 << 20, MaxTotalBytes = 4 << 20, MaxVertices = 10_000, MaxTriangles = 10_000, MaxObjects = 1_000, MaxItems = 1_000, MaxRun = 4_096 };
        var random = new Random(20261123);
        var outcomes = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var fixture in fixtures)
        {
            // Changes to the zip's own bytes: its headers, its directory, its compressed data.
            for (var n = 0; n < 200; n++)
            {
                var bytes = (byte[])fixture.Clone();
                for (var k = random.Next(1, 4); k > 0; k--)
                {
                    bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
                }

                var o = Outcome(bytes, limits);
                outcomes[o] = outcomes.GetValueOrDefault(o) + 1;
            }

            // Changes to the XML itself, zipped again: a character changed, taken out or doubled.
            using var zip = new ZipArchive(new MemoryStream(fixture));
            var parts = zip.Entries.Select(e => (e.FullName, Text: new StreamReader(e.Open()).ReadToEnd())).ToList();
            for (var n = 0; n < 150; n++)
            {
                var which = random.Next(parts.Count);
                var text = parts[which].Text;
                var at = random.Next(text.Length);
                text = random.Next(3) switch
                {
                    0 => text.Remove(at, 1).Insert(at, "<>\"'/=0-9 x"[random.Next(11)].ToString()),
                    1 => text.Remove(at, 1),
                    _ => text.Insert(at, text.Substring(at, Math.Min(8, text.Length - at))),
                };
                var mutated = parts.Select((p, i) => (p.FullName, i == which ? text : p.Text)).ToArray();
                var o = Outcome(Zip(mutated), limits);
                outcomes[o] = outcomes.GetValueOrDefault(o) + 1;
            }
        }

        output.WriteLine(string.Join("\n", outcomes.Select(kv => $"{kv.Key}: {kv.Value}")));
        Assert.True(outcomes.Keys.Count(k => k.StartsWith("read", StringComparison.Ordinal)) > 0);
    }

    // ----- 3. The work bounded before it is done, measured by what is allocated

    private static long Allocated(Action work)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            work();
        }
        catch (ImportException)
        {
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Fact]
    public void Vertices_fanned_out_by_components_or_items_are_counted_before_any_is_placed()
    {
        // An object of 5,000 vertices, two of it a level, ten levels: 1,024 placings.
        string Fan(bool used)
        {
            var triangles = used ? string.Concat(Enumerable.Range(0, 4998).Select(i => $"<triangle v1=\"{i}\" v2=\"{i + 1}\" v3=\"{i + 2}\"/>")) : "<triangle v1=\"0\" v2=\"1\" v3=\"2\"/>";
            var sb = new StringBuilder($"<object id=\"1\" type=\"model\"><mesh><vertices>{Verts(5_000)}</vertices><triangles>{triangles}</triangles></mesh></object>");
            for (var d = 2; d <= 8; d++)
            {
                sb.Append(CultureInfo.InvariantCulture, $"<object id=\"{d}\" type=\"model\"><components><component objectid=\"{d - 1}\"/><component objectid=\"{d - 1}\" transform=\"1 0 0 0 1 0 0 0 1 0 0 1\"/></components></object>");
            }

            return Model(sb.ToString(), "<item objectid=\"8\"/>");
        }

        // Its triangles using three vertices: only those are copied for each of the 128 placings.
        var sparse = ThreeMf(Fan(used: false));
        var sparseCost = Allocated(() => Assert.Equal(128 * 3, Read(sparse).Bodies[0].Mesh.NodeCount));
        // Using all 5,000: 640,000 placed, past a bound of 100,000, refused having placed none.
        var dense = ThreeMf(Fan(used: true));
        var limits = new ThreeMfLimits { MaxVertices = 100_000, MaxTriangles = 1_000_000 };
        Assert.Equal("swarf.import-too-large", Outcome(dense, limits));
        var denseCost = Allocated(() => Read(dense, limits));
        // A thousand items of the 5,000-vertex object: 5 million placed, refused at the bound by counting.
        var items = ThreeMf(Model($"<object id=\"1\" type=\"model\"><mesh><vertices>{Verts(5_000)}</vertices><triangles>{string.Concat(Enumerable.Range(0, 4998).Select(i => $"<triangle v1=\"{i}\" v2=\"{i + 1}\" v3=\"{i + 2}\"/>"))}</triangles></mesh></object>",
                                    string.Concat(Enumerable.Repeat("<item objectid=\"1\"/>", 1_000))));
        Assert.Equal("swarf.import-too-large", Outcome(items, limits));
        var itemsCost = Allocated(() => Read(items, limits));
        output.WriteLine($"allocated: sparse fan {sparseCost / 1e6:0.0} MB, dense fan refused {denseCost / 1e6:0.0} MB, many items refused {itemsCost / 1e6:0.0} MB");
        // What was read is a few megabytes; what placing would have made (tens to hundreds) is never made.
        Assert.True(denseCost < 40_000_000, $"{denseCost:N0} bytes");
        Assert.True(itemsCost < 40_000_000, $"{itemsCost:N0} bytes");
        Assert.True(sparseCost < 40_000_000, $"{sparseCost:N0} bytes");
    }

    [Fact]
    public void A_string_longer_than_any_3MF_holds_is_refused_as_it_is_read_never_made()
    {
        var bytes = ThreeMf(Model(BoxObject(1, 1, 1, 1), "<item objectid=\"1\"/>", extra: $" junk=\"{new string('A', 16 * 1024 * 1024)}\""));
        Assert.Equal("swarf.import-too-large", Outcome(bytes));
        // Said as what it is: a text between tags is read past, never refused, so the words name only what is bounded.
        var words = Assert.Throws<ImportException>(() => Read(bytes)).Words;
        Assert.Contains("a name or an attribute's value", words, StringComparison.Ordinal);
        Assert.DoesNotContain("text", words, StringComparison.Ordinal);
        var cost = Allocated(() => Read(bytes));
        output.WriteLine($"allocated refusing a 16-million-character attribute: {cost / 1e6:0.0} MB");
        Assert.True(cost < 40_000_000, $"{cost:N0} bytes");
    }

    [Fact]
    public void A_chain_of_components_deeper_than_the_bound_is_refused_from_any_item_whatever_was_counted_first()
    {
        // The review's file: a chain of links each one component of the next, the last a triangle, the build naming every
        // eighth link from the end back to the first, so each count before the first met one done within eight levels.
        // Before, placing the first link recursed the whole chain and overflowed the stack, ending Swarf.
        foreach (var n in new[] { 2_000, 5_000 })
        {
            var sb = new StringBuilder($"<object id=\"{n}\" type=\"model\"><mesh><vertices><vertex x=\"0\" y=\"0\" z=\"0\"/><vertex x=\"1\" y=\"0\" z=\"0\"/><vertex x=\"0\" y=\"1\" z=\"0\"/></vertices><triangles><triangle v1=\"0\" v2=\"1\" v3=\"2\"/></triangles></mesh></object>");
            for (var k = n - 1; k >= 1; k--)
            {
                sb.Append(CultureInfo.InvariantCulture, $"<object id=\"{k}\" type=\"model\"><components><component objectid=\"{k + 1}\"/></components></object>");
            }

            var items = new StringBuilder();
            for (var k = n; k >= 1; k -= 8)
            {
                items.Append(CultureInfo.InvariantCulture, $"<item objectid=\"{k}\"/>");
            }

            items.Append("<item objectid=\"1\"/>");
            Assert.Equal("swarf.import-too-large", Outcome(ThreeMf(Model(sb.ToString(), items.ToString()))));
        }

        // A chain exactly as deep as the bound comes in; one deeper doesn't.
        string Chain(int levels)
        {
            var sb = new StringBuilder(BoxObject(1, 1, 1, 1));
            for (var d = 2; d <= levels + 1; d++)
            {
                sb.Append(CultureInfo.InvariantCulture, $"<object id=\"{d}\" type=\"model\"><components><component objectid=\"{d - 1}\"/></components></object>");
            }

            return Model(sb.ToString(), $"<item objectid=\"{levels + 1}\"/><item objectid=\"1\"/>");
        }

        Assert.Equal("read 2", Outcome(ThreeMf(Chain(ThreeMfLimits.Default.MaxComponentDepth))));
        Assert.Equal("swarf.import-too-large", Outcome(ThreeMf(Chain(ThreeMfLimits.Default.MaxComponentDepth + 1))));
    }

    [Fact]
    public void Long_metadata_descriptions_are_read_past_without_being_built_and_long_attributes_still_refused()
    {
        string With(string metadata) => Model(BoxObject(1, 1, 1, 1), "<item objectid=\"1\"/>").Replace("<resources>", metadata + "<resources>", StringComparison.Ordinal);
        // What model sites write (the second review): 100 KB of text, escaped HTML, a base64 picture; all ordinary.
        var text = string.Concat(Enumerable.Repeat("A bracket for the shelf. ", 4000));
        var html = string.Concat(Enumerable.Repeat("&lt;p&gt;A bracket for the shelf.&lt;/p&gt;", 3000));
        var picture = Convert.ToBase64String(new byte[100_000]);
        foreach (var metadata in new[] { $"<metadata name=\"Description\">{text}</metadata>", $"<metadata name=\"Description\">{html}</metadata>",
                                         $"<metadata name=\"Thumbnail\">{picture}</metadata>", $"<metadata name=\"Description\"><![CDATA[{text}]]></metadata>",
                                         $"<!-- {text} --><metadata name=\"Title\">a</metadata>" })
        {
            Assert.Equal("read 1", Outcome(ThreeMf(With(metadata))));
        }

        // Forty megabytes of description are read past in bounded memory, never made one string.
        var huge = ThreeMf(With($"<metadata name=\"Description\">{new string('A', 40 * 1024 * 1024)}</metadata>"));
        var cost = Allocated(() => Assert.Equal("read 1", Outcome(huge)));
        output.WriteLine($"allocated reading past a 40 MB description: {cost / 1e6:0.0} MB");
        Assert.True(cost < 40_000_000, $"{cost:N0} bytes");

        // An attribute, which the reader makes a string of, is still bounded; so is a name.
        Assert.Equal("swarf.import-too-large", Outcome(ThreeMf(With($"<metadata name=\"{new string('A', 100_000)}\">a</metadata>"))));
        Assert.Equal("swarf.import-too-large", Outcome(ThreeMf(With($"<m{new string('A', 100_000)}>a</m{new string('A', 100_000)}>"))));
        Assert.Equal("swarf.import-too-large", Outcome(ThreeMf(With($"<metadata name=\"a\" junk=\">{new string('A', 100_000)}\">a</metadata>"))));
    }

    // ----- 6. Bodies that touch, made solid: the code as the graph

    [Fact]
    public async Task Bodies_that_touch_made_solid_are_the_same_in_the_code_as_in_the_graph()
    {
        var cases = new List<(string What, Graph Graph, Value? Expected)>();
        async Task Add(string what, byte[] file, string name)
        {
            var mesh = Graphs.Node.Create(BuiltIn.ImportMeshId, 1, [("file", new Literal(ImportFiles.Embedded(name, file)))]);
            var solid = Graphs.Node.Create(BuiltIn.MeshSolidId, 1, [("mesh", new NodeReference(mesh.Id))]);
            var graph = Graph.Of(mesh, solid);
            var results = await new Evaluator { Caches = false }.Evaluate(graph, Token);
            cases.Add((what, graph, ExportSweep.Expected(graph, results)));
        }

        foreach (var (what, at) in new[] { ("apart", "15 0 0"), ("face to face", "10 0 0"), ("sharing an edge", "10 10 0"), ("sharing a corner", "10 10 10"), ("one inside the other", "2 2 2") })
        {
            var second = what == "one inside the other" ? BoxObject(2, 5, 5, 5, name: "b") : BoxObject(2, 10, 10, 10, name: "b");
            await Add(what, ThreeMf(Model(BoxObject(1, 10, 10, 10, name: "a") + second, $"<item objectid=\"1\"/><item objectid=\"2\" transform=\"1 0 0 0 1 0 0 0 1 {at}\"/>")), "pair.3mf");
        }

        // An STL of two cubes face to face: one mesh, its corners shared, so edges of four triangles: not sound, and refused.
        var twoCubes = new Part([(Kerf.Topology.Shape)global::Kerf.Construction.Primitives.Box(10, 10, 10).Value.Shape, (Kerf.Topology.Shape)(Solid)global::Kerf.Construction.Primitives.Box(10, 10, 10).Value.Shape.Moved(Placement.Translation(new Kerf.Geometry.Vector3D(10, 0, 0)))]);
        await Add("an STL of two touching cubes", ShapeExport.Write(twoCubes, new NodeId("t"), "t", ShapeFormat.Stl, ExportSettings.Default, Token).Data, "two.stl");
        // A box with a top corner pushed through its bottom: closed, one piece, crossing itself. Before (the second review),
        // the code built a 500 mm³ solid of it where the graph refused.
        var crossing = BoxObject(1, 10, 10, 10, name: "c").Replace("<vertex x=\"10\" y=\"10\" z=\"10\"/>", "<vertex x=\"10\" y=\"10\" z=\"-5\"/>", StringComparison.Ordinal);
        await Add("a body crossing itself, a 3MF", ThreeMf(Model(crossing, "<item objectid=\"1\"/>")), "c.3mf");
        var box = ImportTests.BoxStl(10, 10, 10);
        await Add("a body crossing itself, an STL", Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(box).Replace("vertex 10 10 10", "vertex 10 10 -5", StringComparison.Ordinal)), "c.stl");
        var apart = new Part([(Kerf.Topology.Shape)global::Kerf.Construction.Primitives.Box(10, 10, 10).Value.Shape, (Kerf.Topology.Shape)(Solid)global::Kerf.Construction.Primitives.Box(10, 10, 10).Value.Shape.Moved(Placement.Translation(new Kerf.Geometry.Vector3D(20, 0, 0)))]);
        await Add("an STL of two cubes apart", ShapeExport.Write(apart, new NodeId("t"), "t", ShapeFormat.Stl, ExportSettings.Default, Token).Data, "apart.stl");

        var built = ExportSweep.Build([.. cases.Select(c => CSharpExport.Export(c.Graph))]);
        for (var i = 0; i < cases.Count; i++)
        {
            output.WriteLine($"{cases[i].What}: the graph gives {cases[i].Expected?.Summary}");
            Assert.True(ExportSweep.Same(cases[i].Expected, built[i], out var why), $"{cases[i].What}: {why}");
        }

        Assert.All(cases.Take(5), c => Assert.Equal(2, Assert.IsType<PartValue>(c.Expected).Part.Solids().Count));
        // Kerf's checks (C28, request 38), each fault by its own code: an STL of two cubes face to face shares edges of four
        // triangles; the bodies crossing themselves cross; an STL of two cubes apart is two solids, as Kerf makes it.
        Assert.Equal(["swarf.mesh-not-manifold", "swarf.mesh-self-crossing", "swarf.mesh-self-crossing"], cases.Skip(5).Take(3).Select(c => Assert.IsType<ErrorValue>(c.Expected).Code));
        Assert.Equal(2000, Assert.IsType<PartValue>(cases[8].Expected).Part.Volume, 6);
    }

    // ----- The third review: which points are one point, for the graph and the code alike

    private static readonly (int, int, int)[] BoxTriangles = [(0, 2, 1), (0, 3, 2), (4, 5, 6), (4, 6, 7), (0, 1, 5), (0, 5, 4), (1, 2, 6), (1, 6, 5), (2, 3, 7), (2, 7, 6), (3, 0, 4), (3, 4, 7)];
    private static readonly (double X, double Y, double Z)[] BoxCorners = [(0, 0, 0), (10, 0, 0), (10, 10, 0), (0, 10, 0), (0, 0, 10), (10, 0, 10), (10, 10, 10), (0, 10, 10)];

    private static string MeshObject(IEnumerable<(double X, double Y, double Z)> points, IEnumerable<(int, int, int)> triangles) =>
        "<object id=\"1\" type=\"model\" name=\"b\"><mesh><vertices>" +
        string.Concat(points.Select(q => string.Create(CultureInfo.InvariantCulture, $"<vertex x=\"{q.X:R}\" y=\"{q.Y:R}\" z=\"{q.Z:R}\"/>"))) + "</vertices><triangles>" +
        string.Concat(triangles.Select(t => $"<triangle v1=\"{t.Item1}\" v2=\"{t.Item2}\" v3=\"{t.Item3}\"/>")) + "</triangles></mesh></object>";

    // Half the box's triangles use a second point for the corner at (10, 10, 10), at that place or a little off it.
    private static string CornerTwice(double off) =>
        MeshObject(BoxCorners.Append((10 + off, 10, 10)), BoxTriangles.Select((t, i) => i % 2 == 0 ? (t.Item1 == 6 ? 8 : t.Item1, t.Item2 == 6 ? 8 : t.Item2, t.Item3 == 6 ? 8 : t.Item3) : t));

    [Fact]
    public async Task Points_at_exactly_one_place_are_one_point_for_the_graph_and_the_code_alike_and_nothing_near_is_welded()
    {
        var cases = new List<(string What, Graph Graph, Value? Expected)>();
        async Task Add(string what, byte[] file, string name, Func<Graphs.Node, Graphs.Node[]>? then = null)
        {
            var mesh = Graphs.Node.Create(BuiltIn.ImportMeshId, 1, [("file", new Literal(ImportFiles.Embedded(name, file)))]);
            var placed = then?.Invoke(mesh) ?? [];
            var solid = Graphs.Node.Create(BuiltIn.MeshSolidId, 1, [("mesh", new NodeReference((placed.LastOrDefault() ?? mesh).Id))]);
            var graph = Graph.Of([mesh, .. placed, solid]);
            var results = await new Evaluator { Caches = false }.Evaluate(graph, Token);
            cases.Add((what, graph, ExportSweep.Expected(graph, results)));
        }

        // A soup: every triangle its own three points, as many programs write a mesh; an STL is always one.
        var soup = new List<(double, double, double)>();
        foreach (var (a, b, c) in BoxTriangles)
        {
            soup.AddRange([BoxCorners[a], BoxCorners[b], BoxCorners[c]]);
        }

        var soupFile = ThreeMf(Model(MeshObject(soup, Enumerable.Range(0, 12).Select(i => (3 * i, (3 * i) + 1, (3 * i) + 2))), "<item objectid=\"1\"/>"));
        await Add("a 3MF soup", soupFile, "soup.3mf");
        await Add("an STL of the same box", ImportTests.BoxStl(10, 10, 10), "box.stl");
        await Add("a 3MF soup moved", soupFile, "soup.3mf", m => [Graphs.Node.Create("op.move", 1, [("shape", new NodeReference(m.Id)), ("by", new Literal(new VectorValue(3.3, -1.7, 0.1)))])]);
        await Add("a 3MF soup turned", soupFile, "soup.3mf", m => [Graphs.Node.Create("op.rotate", 1, [("shape", new NodeReference(m.Id)), ("angle", new Literal(new NumberValue(33, Dimension.Angle)))])]);
        await Add("a corner given twice, at one place", ThreeMf(Model(CornerTwice(0), "<item objectid=\"1\"/>")), "twice.3mf");
        foreach (var off in new[] { 1e-12, 1e-9, 1e-6, 1e-3 })
        {
            await Add($"a corner given twice, {off:R} mm apart", ThreeMf(Model(CornerTwice(off), "<item objectid=\"1\"/>")), "near.3mf");
        }

        // Two cubes as one body touching along an edge: one point shared by number, the edge's top given twice.
        var second = BoxCorners.Select(q => (q.X + 10, q.Y + 10, q.Z));
        static int Shifted(int i) => i == 0 ? 2 : 8 + i;
        await Add("two cubes as one body along an edge", ThreeMf(Model(MeshObject(BoxCorners.Concat(second), BoxTriangles.Concat(BoxTriangles.Select(t => (Shifted(t.Item1), Shifted(t.Item2), Shifted(t.Item3))))), "<item objectid=\"1\"/>")), "two.3mf");

        var built = ExportSweep.Build([.. cases.Select(c => CSharpExport.Export(c.Graph))]);
        for (var i = 0; i < cases.Count; i++)
        {
            output.WriteLine($"{cases[i].What}: the graph gives {(cases[i].Expected is ErrorValue e ? e.Code : cases[i].Expected?.Summary)}");
            Assert.True(ExportSweep.Same(cases[i].Expected, built[i], out var why), $"{cases[i].What}: {why}");
        }

        // Equal points are one: the soups, the STL and the corner given twice at one place are the box.
        foreach (var made in cases.Take(5))
        {
            Assert.Equal(1000, Assert.IsType<PartValue>(made.Expected).Part.Solids().Single().Volume, 6);
        }

        // Nothing near is welded: a copy any distance off is another point, so the box has a hole, in both.
        // Two cubes as one body along an edge: four triangles at the edge, not one surface.
        Assert.All(cases.Skip(5).Take(4), c => Assert.Equal("swarf.mesh-open", Assert.IsType<ErrorValue>(c.Expected).Code));
        Assert.Equal("swarf.mesh-not-manifold", Assert.IsType<ErrorValue>(cases[9].Expected).Code);
    }

    // ----- 8 to 13. The slicers' files, part names, scales, names and words

    [Fact]
    public void A_slicers_empty_builds_are_nothing_and_paint_on_triangles_is_said_by_what_it_is()
    {
        const string P = " xmlns:p=\"http://schemas.microsoft.com/3dmanufacturing/production/2015/06\" xmlns:BambuStudio=\"http://schemas.bambulab.com/package/2021\" requiredextensions=\"p\"";
        var sub = Model(BoxObject(1, 10, 10, 10).Replace("v3=\"1\"/>", "v3=\"1\" paint_color=\"4\"/>", StringComparison.Ordinal), "", extra: P);
        var root = Model("<object id=\"2\" type=\"model\"><components><component p:path=\"/3D/Objects/object_1.model\" objectid=\"1\"/></components></object>", "<item objectid=\"2\"/>", extra: P);
        var read = Read(ThreeMf(root, ("3D/Objects/object_1.model", sub)));
        var said = Assert.Single(read.Notes, n => n.Code == "swarf.import-3mf-left-out").Message;
        Assert.DoesNotContain("a build in a model part", said, StringComparison.Ordinal);
        Assert.Contains("data given to triangles that Swarf doesn't read (paint_color)", said, StringComparison.Ordinal);
    }

    [Fact]
    public void A_part_named_in_another_case_is_the_same_part()
    {
        const string P = " xmlns:p=\"http://schemas.microsoft.com/3dmanufacturing/production/2015/06\" requiredextensions=\"p\"";
        var root = Model("<object id=\"5\" type=\"model\"><components><component p:path=\"/3d/3DMODEL.model\" objectid=\"6\"/></components></object>" + BoxObject(6, 1, 1, 1), "<item objectid=\"5\"/>", extra: P);
        Assert.Single(Read(ThreeMf(root)).Bodies);
        var other = Model("<object id=\"5\" type=\"model\"><components><component p:path=\"/3D/objects/Object_1.model\" objectid=\"1\"/></components></object>", "<item objectid=\"5\"/>", extra: P);
        Assert.Single(Read(ThreeMf(other, ("3D/Objects/object_1.model", Model(BoxObject(1, 10, 10, 10), "")))).Bodies);
    }

    [Fact]
    public void A_small_uniform_scale_is_a_scale_and_only_a_flattening_is_refused()
    {
        var tiny = Read(ThreeMf(Model(BoxObject(1, 10, 10, 10), "<item objectid=\"1\" transform=\"1e-5 0 0 0 1e-5 0 0 0 1e-5 0 0 0\"/>")));
        Assert.Equal(1e-4, tiny.Bodies[0].Mesh.Box.Max.X, 12);
        Assert.Equal("swarf.import-3mf-unreadable", Outcome(ThreeMf(Model(BoxObject(1, 10, 10, 10), "<item objectid=\"1\" transform=\"1 0 0 0 1 0 1 1 0 0 0 0\"/>"))));
    }

    [Fact]
    public void A_bodys_name_is_a_label_kept_as_the_file_gives_it_but_for_what_no_label_shows()
    {
        // A body's name is a label (shown, and written as the body's name in an export), never a step of a path, so the
        // third review's slicer names keep their dots, slashes and brackets, and say nothing.
        var read = Read(ThreeMf(Model(BoxObject(1, 1, 1, 1, name: "a/b[1] &amp; &lt;x&gt; &quot;q&quot;"), "<item objectid=\"1\"/>")));
        Assert.Equal("a/b[1] & <x> \"q\"", read.Bodies[0].Name);
        Assert.DoesNotContain(read.Notes, n => n.Code == "swarf.import-name-changed");
        foreach (var (given, kept) in new[]
        {
            ("ring 2.5mm", "ring 2.5mm"), ("M2.5", "M2.5"), ("bracket v2.3", "bracket v2.3"), ("a.b.c", "a.b.c"), ("Component1:1", "Component1:1"),
            ("Shape-Box (2), Component1:1 & nut", "Shape-Box (2), Component1:1 & nut"), ("\u00D86 pin", "\u00D86 pin"),
            // A model file's extension at the end, as a slicer names an object after its file, is dropped without a word.
            ("3DBenchy.stl", "3DBenchy"), ("cube.STL", "cube"), ("Plate_1.obj", "Plate_1"), ("model.3mf", "model"), ("part.step", "part"), ("part.stp", "part"),
            ("bolt.iges", "bolt"), ("bolt.igs", "bolt"), ("vase.amf", "vase"), ("scan.ply", "scan"), ("v1.2.stl", "v1.2"),
            // Only at the end, and only where something is left.
            (".stl", ".stl"), ("stl", "stl"), ("my.stl.files", "my.stl.files"),
        })
        {
            Assert.Equal(kept, ImportNames.Body(given, out bool said));
            Assert.False(said, given);
        }

        var benchy = Read(ThreeMf(Model(BoxObject(1, 1, 1, 1, name: "3DBenchy.stl"), "<item objectid=\"1\"/>")));
        Assert.Equal("3DBenchy", benchy.Bodies[0].Name);
        Assert.DoesNotContain(benchy.Notes, n => n.Code == "swarf.import-name-changed");

        // What no label shows, a line's end or a control character, is a space, and said with why.
        Assert.Equal("a b", ImportNames.Body("a\u2028b", out bool changed));
        Assert.True(changed);
        var marked = Read(ThreeMf(Model(BoxObject(1, 1, 1, 1, name: "lid&#x9;left"), "<item objectid=\"1\"/>")));
        Assert.Equal("lid left", marked.Bodies[0].Name);
        Assert.Contains("(a control character or a line's end made a space)", Assert.Single(marked.Notes, n => n.Code == "swarf.import-name-changed").Message, StringComparison.Ordinal);

        // A name cut short is said to have been cut, not to have held marks (the second review).
        var cut = Read(ThreeMf(Model(BoxObject(1, 1, 1, 1, name: new string('n', 100)), "<item objectid=\"1\"/>")));
        Assert.Equal(ImportNames.MaxLength, cut.Bodies[0].Name.Length);
        var told = Assert.Single(cut.Notes, n => n.Code == "swarf.import-name-changed").Message;
        Assert.Contains($"(cut to {ImportNames.MaxLength} characters)", told, StringComparison.Ordinal);
        Assert.DoesNotContain("made a space", told, StringComparison.Ordinal);
    }

    [Fact]
    public void A_decimal_comma_and_a_vertex_with_no_coordinates_are_said_as_what_they_are()
    {
        string Vertex(string attributes) => Model($"<object id=\"1\" type=\"model\"><mesh><vertices><vertex {attributes}/><vertex x=\"1\" y=\"0\" z=\"0\"/><vertex x=\"0\" y=\"1\" z=\"0\"/></vertices>" +
                                                  "<triangles><triangle v1=\"0\" v2=\"1\" v3=\"2\"/></triangles></mesh></object>", "<item objectid=\"1\"/>");
        var comma = Assert.Throws<ImportException>(() => Read(ThreeMf(Vertex("x=\"1,5\" y=\"0\" z=\"0\""))));
        Assert.Contains("a comma where a decimal point belongs", comma.Words, StringComparison.Ordinal);
        var none = Assert.Throws<ImportException>(() => Read(ThreeMf(Vertex(""))));
        Assert.Contains("a vertex with no coordinates", none.Words, StringComparison.Ordinal);
        var nan = Assert.Throws<ImportException>(() => Read(ThreeMf(Vertex("x=\"NaN\" y=\"0\" z=\"0\""))));
        Assert.Equal("swarf.import-3mf-not-finite", nan.Code);
    }
}
