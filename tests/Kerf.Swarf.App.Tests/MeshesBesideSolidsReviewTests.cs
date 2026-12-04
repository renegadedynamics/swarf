using System.Buffers.Binary;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A mesh beside solids after its review (24 November 2026): each case found said wrongly, now said truly. The size of a
/// list with a mesh is the whole's, its volume said by kind; a STEP keeps the sketches beside a mesh; turned for printing,
/// the solids rest on the face chosen and a mesh below the bed is said; Put on the bed works on a list; meshes alone are
/// said not turned; a sketch left out of an STL is said; objects follow the list's order; separate pieces are no fault;
/// a copy of a mesh shows its own shape.
/// </summary>
public sealed class MeshesBesideSolidsReviewTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly float[][] TetCorners = [[0, 0, 0], [10, 0, 0], [0, 10, 0], [0, 0, 10]];
    private static readonly int[][] TetFaces = [[0, 2, 1], [0, 1, 3], [0, 3, 2], [1, 2, 3]];

    // A binary STL of closed tetrahedra 10 mm along each axis, each moved along X by its offset.
    private static byte[] Stl(params float[] offsets)
    {
        var data = new byte[84 + 50 * 4 * offsets.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(80), (uint)(4 * offsets.Length));
        var t = 0;
        foreach (var dx in offsets)
        {
            foreach (var face in TetFaces)
            {
                for (var k = 0; k < 3; k++)
                {
                    var at = 84 + 50 * t + 12 + 12 * k;
                    BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), TetCorners[face[k]][0] + dx);
                    BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at + 4), TetCorners[face[k]][1]);
                    BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at + 8), TetCorners[face[k]][2]);
                }

                t++;
            }
        }

        return data;
    }

    // The Z of every corner of each triangle an STL holds, from the first given on.
    private static IEnumerable<float> Zs(byte[] stl, int from, int count)
    {
        for (var t = from; t < from + count; t++)
        {
            for (var k = 0; k < 3; k++)
            {
                yield return BinaryPrimitives.ReadSingleLittleEndian(stl.AsSpan(84 + 50 * t + 12 + 12 * k + 8));
            }
        }
    }

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Mesh(string name, byte[] bytes) => Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded(name + ".stl", bytes)))).WithName(name);

    private static Node Box(string name = "block") =>
        Node.Create("part.box", Registry.Default.Find("part.box")!.Version, ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(4))).WithName(name);

    private static Node Text() => Node.Create("sketch.text", Registry.Default.Find("sketch.text")!.Version).WithName("label");

    private static Node List(string name, params Node[] items) =>
        Node.Create(Flow.List, Registry.Default.Find(Flow.List)!.Version).WithName(name).WithBlocks(Block.Of("items", items));

    private static async Task<AppState> Worked(Graph graph)
    {
        var results = await new Core.Evaluation.Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    // The graph with its printed part's outermost +X face put on the bed.
    private static async Task<AppState> OnItsSide(Graph graph)
    {
        var s = await Worked(graph);
        var printed = PrintFace.Printed(s)!.Value.Shape;
        var faces = printed.Faces();
        // The outermost face looking along +X, so the part rests on it.
        var face = Enumerable.Range(0, faces.Count).Where(i => faces[i].NormalAt().X > 0.99).MaxBy(i => faces[i].Center().X);
        var put = PrintFace.PutOnBed(s, printed, face);
        Assert.Null(put.Refusal);
        return await Worked(put.Graph);
    }

    [Fact]
    public async Task The_size_of_a_list_with_a_mesh_is_the_wholes_and_its_volume_is_said_by_kind()
    {
        // A 4 mm box from −2 to 2 and the tetrahedron from 0 to 10: 12 × 12 × 10 mm, never the box's 4 × 4 × 4.
        var s = await Worked(Graph.Of(List("parts", Box(), Mesh("tet", Stl(0)))));
        var size = Measuring.Overall(Shown.For(s)!.Shape, s.Graph.Settings, "parts");
        Assert.Equal(["12 mm", "12 mm", "10 mm"], size.Readings.Single(r => r.Label == "Size").Figures.Select(f => f.Text));
        var volume = size.Readings.Single(r => r.Label == "Volume");
        Assert.Contains("of solids, exactly", volume.Note, StringComparison.Ordinal);
        Assert.Contains("of imported meshes, by their triangles", volume.Note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_STEP_keeps_the_sketch_beside_a_mesh_and_writes_the_mesh_as_its_solid()
    {
        // C28, 4 December 2026: a closed mesh is written as its solid, where it was left out.
        var withMesh = Exports.Write(await Worked(Graph.Of(List("parts", Box(), Text(), Mesh("tet", Stl(20))))), ShapeFormat.Step, cancellationToken: Token);
        var without = Exports.Write(await Worked(Graph.Of(List("parts", Box(), Text()))), ShapeFormat.Step, cancellationToken: Token);
        Assert.True(withMesh.Data.Length > without.Data.Length);
        Assert.Equal(2, withMesh.Bodies);
        Assert.DoesNotContain(withMesh.Warnings, w => w.Code == "swarf.export-mesh-left-out");

        // A sketch and a mesh alone: both written, never refused for the mesh.
        var sketch = Exports.Write(await Worked(Graph.Of(List("parts", Text(), Mesh("tet", Stl(0))))), ShapeFormat.Step, cancellationToken: Token);
        Assert.Equal(1, sketch.Bodies);
        Assert.DoesNotContain(sketch.Warnings, w => w.Code == "swarf.export-mesh-left-out");
        var back = Kerf.Modeling.Importers.ImportStep(new MemoryStream(sketch.Data), cancellationToken: Token);
        Assert.True(back.IsSuccess);
    }

    [Fact]
    public async Task A_sketch_beside_what_is_printed_is_said_left_out_of_an_STL_or_a_3MF()
    {
        foreach (var items in new[] { new[] { Text(), Box() }, [Text(), Mesh("tet", Stl(0))] })
        {
            var file = Exports.Write(await Worked(Graph.Of(List("parts", items))), ShapeFormat.Stl, cancellationToken: Token);
            Assert.Contains("(label)", Assert.Single(file.Warnings, w => w.Code == "swarf.export-sketch-left-out").Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Put_on_the_bed_works_on_a_list_of_solids_and_the_export_is_turned()
    {
        var block = Box("b0");
        var moved = Node.Create("op.move", Registry.Default.Find("op.move")!.Version, ("shape", new NodeReference(block.Id)), ("by", Literals.Vector(20, 0, 0))).WithName("b1");
        var s = await OnItsSide(Graph.Of(List("solids", block, moved)));
        var file = Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token);
        Assert.True(file.Turned);
        Assert.Contains(file.Warnings, w => w.Code == "swarf.export-turned-for-print" && w.Message.Contains("resting on the bed", StringComparison.Ordinal));
        Assert.Equal(0, Zs(file.Data, 0, 24).Min(), 4);
        Assert.Null(PrintChecks.Run(s, Printer.Default, cancellationToken: Token).Orientation.Doubt);
    }

    [Fact]
    public async Task Turned_for_printing_the_solids_rest_on_the_face_chosen_and_a_mesh_below_the_bed_is_said()
    {
        // The box's +X face down: the box rests on the bed (z 0 to 4); the tetrahedron, moved with it, reaches 8 mm below.
        var s = await OnItsSide(Graph.Of(List("parts", Mesh("tet", Stl(0)), Box())));
        var file = Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token);
        Assert.True(file.Turned);
        Assert.Equal(["tet", "block"], file.BodyNames);
        var box = Zs(file.Data, 4, 12).ToList();
        Assert.Equal((0, 4), (Math.Round(box.Min(), 4), Math.Round(box.Max(), 4)));
        Assert.Equal(-8, Zs(file.Data, 0, 4).Min(), 4);
        var below = Assert.Single(file.Warnings, w => w.Code == "swarf.export-mesh-below-bed");
        Assert.StartsWith("Tet, an imported mesh, reaches 8 mm below the bed", below.Message, StringComparison.Ordinal);
        Assert.Contains("a slicer lifts the whole onto the bed", below.Message, StringComparison.Ordinal);
        Assert.StartsWith("Move the mesh up in the model", below.Try, StringComparison.Ordinal);
        var threeMf = Exports.Write(s, ShapeFormat.ThreeMf, cancellationToken: Token);
        Assert.Contains("Most slicers drop that object onto the bed on its own", Assert.Single(threeMf.Warnings, w => w.Code == "swarf.export-mesh-below-bed").Message, StringComparison.Ordinal);
        Assert.Null(PrintChecks.Run(s, Printer.Default, cancellationToken: Token).Orientation.Doubt);
    }

    [Fact]
    public async Task Meshes_alone_are_said_not_turned_where_the_document_turns_exports()
    {
        var put = await OnItsSide(Graph.Of(Box("b0")));
        var graph = Graph.Of([.. put.Graph.Nodes, List("meshes", Mesh("tet", Stl(0)))]) with { Settings = put.Graph.Settings };
        var file = Exports.Write(await Worked(graph), ShapeFormat.Stl, cancellationToken: Token);
        Assert.False(file.Turned);
        Assert.Contains("only imported meshes", Assert.Single(file.Warnings, w => w.Code == "swarf.export-not-turned").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Separate_pieces_of_an_STL_are_no_fault_and_a_lone_mesh_is_named_as_its_node()
    {
        var s = await Worked(Graph.Of(List("parts", Box(), Mesh("pair", Stl(0, 30)))));
        Assert.DoesNotContain(Exports.Write(s, ShapeFormat.ThreeMf, cancellationToken: Token).Warnings, w => w.Code == "swarf.export-mesh-unsound");

        // Core's own export of a graph names a lone mesh as its node, or leaves it unnamed as a lone solid is.
        var named = Graph.Of(Mesh("tet", Stl(0)));
        Assert.Equal(["tet"], ShapeExport.Write(named, await new Core.Evaluation.Evaluator().Evaluate(named, Token), ShapeFormat.ThreeMf, Token).BodyNames);
        var plain = Graph.Of(Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded("tet.stl", Stl(0))))));
        Assert.Equal([null], ShapeExport.Write(plain, await new Core.Evaluation.Evaluator().Evaluate(plain, Token), ShapeFormat.ThreeMf, Token).BodyNames);
    }

    [Fact]
    public async Task An_imported_mesh_is_written_by_Kerf_as_its_own_triangles_in_their_order_to_single_precision()
    {
        // Corners no tolerance would keep, so meshing anew or a slip through another precision shows.
        var source = Stl(0);
        for (var t = 0; t < 4; t++)
        {
            for (var k = 0; k < 9; k++)
            {
                var at = 84 + 50 * t + 12 + 4 * k;
                var v = BinaryPrimitives.ReadSingleLittleEndian(source.AsSpan(at));
                BinaryPrimitives.WriteSingleLittleEndian(source.AsSpan(at), v + (k % 3) switch { 0 => 0.1f, 1 => 1.2345678f, _ => 0.3333333f });
            }
        }

        var s = await Worked(Graph.Of(List("parts", Mesh("tet", source), Box())));
        var stl = Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token);
        Assert.Equal(16, stl.Triangles);
        for (var t = 0; t < 4; t++)
        {
            // Every corner of every triangle, in the file's order, the very number the source held.
            Assert.Equal(source.AsSpan(84 + 50 * t + 12, 36).ToArray(), stl.Data.AsSpan(84 + 50 * t + 12, 36).ToArray());
        }

        var threeMf = Exports.Write(s, ShapeFormat.ThreeMf, cancellationToken: Token);
        var back = Assert.IsType<MeshValue>(MeshImport.ReadThreeMf(ImportFiles.Embedded("back.3mf", threeMf.Data), threeMf.Data, "mm", Token));
        var tet = back.Bodies.Single(b => b.Name == "tet").Mesh;
        Assert.Equal(4, tet.Corners.Length / 3);
        for (var t = 0; t < 4; t++)
        {
            for (var k = 0; k < 3; k++)
            {
                var n = tet.Node(tet.Corners[3 * t + k]);
                var at = 84 + 50 * t + 12 + 12 * k;
                Assert.Equal((BinaryPrimitives.ReadSingleLittleEndian(source.AsSpan(at)), BinaryPrimitives.ReadSingleLittleEndian(source.AsSpan(at + 4)), BinaryPrimitives.ReadSingleLittleEndian(source.AsSpan(at + 8))),
                             ((float)n.X, (float)n.Y, (float)n.Z));
            }
        }
    }

    [Fact]
    public async Task A_copy_of_a_mesh_shows_its_own_shape()
    {
        var node = Mesh("tet", Stl(0));
        var mesh = Assert.IsType<MeshValue>((await new Core.Evaluation.Evaluator().Evaluate(Graph.Of(node), Token))[node.Id]);
        var shown = mesh.Shown;
        var copy = mesh with { Warnings = [] };
        Assert.NotSame(shown, copy.Shown);
        Assert.Same(copy, MeshValue.Of(copy.Shown));
        Assert.Same(mesh, MeshValue.Of(shown));
    }
}
