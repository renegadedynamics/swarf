using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Kerf.Exchange;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The exports for showing a model (glTF) and for programs built on Open CASCADE (BREP), C27: each file read back by Kerf's
/// own reader, which shares nothing with Swarf's words for it, and a glTF's JSON read as the specification lays it out.
/// </summary>
public sealed class GltfAndBrepExportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Box(string? name, double x, double y, double z) =>
        Node.Create("part.box", 1, ("length", Mm(x)), ("width", Mm(y)), ("height", Mm(z))) with { Name = name };

    private static Node List(params Node[] items) => Node.Create(Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", items));

    private static Task<AppState> Evaluated(params Node[] nodes) => Evaluated(Graph.Of(nodes));

    private static async Task<AppState> Evaluated(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    private static JsonElement GltfJson(byte[] glb)
    {
        Assert.Equal("glTF", Encoding.ASCII.GetString(glb, 0, 4));
        Assert.Equal((uint)glb.Length, BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(8)));
        return JsonDocument.Parse(glb.AsMemory(20, (int)BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(12)))).RootElement;
    }

    private static List<(string? Name, Kerf.Color? Colour)> Parts(ModelNode node) =>
        node.IsPart ? [(node.Name, node.Color)] : [.. node.Children.SelectMany(Parts)];

    private static BoundingBox Bounds(Shape shape) => Kerf.Measurement.MeasureOperations.CheckedBounds(shape, optimal: true).Box;

    private static ModelNode Read(byte[] glb) => Gltf.Read(new MemoryStream(glb), cancellationToken: Token).Value;

    [Fact]
    public async Task A_glTF_is_in_metres_with_Y_up_and_reads_back_at_its_size_and_volume()
    {
        var s = await Evaluated(Box("plate", 10, 20, 30));
        var file = Exports.Write(s, ShapeFormat.Gltf, cancellationToken: Token);
        var root = GltfJson(file.Data);
        Assert.Equal("2.0", root.GetProperty("asset").GetProperty("version").GetString());
        Assert.Equal(ShapeExport.Mark, root.GetProperty("asset").GetProperty("generator").GetString());
        // As any other reader has it: the box 30 mm tall is 0.03 along Y, the axis glTF says is up.
        var bounds = root.GetProperty("accessors").EnumerateArray().Where(a => a.TryGetProperty("max", out _)).Select(a => (Low: a.GetProperty("min"), High: a.GetProperty("max"))).ToList();
        double Across(int axis) => bounds.Max(b => b.High[axis].GetDouble()) - bounds.Min(b => b.Low[axis].GetDouble());
        Assert.Equal((0.01, 0.03, 0.02), (Math.Round(Across(0), 6), Math.Round(Across(1), 6), Math.Round(Across(2), 6)));
        var shape = Read(file.Data).ToShape().Value;
        var box = Bounds(shape);
        Assert.Equal(30, box.Maximum.Z - box.Minimum.Z, 4);
        Assert.Equal(12, file.Triangles);
        Assert.Empty(file.Warnings);
        // The same file every time.
        Assert.Equal(file.Data, Exports.Write(s, ShapeFormat.Gltf, cancellationToken: Token).Data);
    }

    [Fact]
    public async Task Each_body_has_its_name_and_the_colour_the_view_gives_it_a_hidden_one_beside_it_or_not()
    {
        var s = await Evaluated(List(Box("lid", 10, 10, 4), Box("base", 20, 20, 20), Box("pin", 2, 2, 9)));
        var parts = Parts(Read(Exports.Write(s, ShapeFormat.Gltf, cancellationToken: Token).Data));
        Assert.Equal(["lid", "base", "pin"], parts.Select(p => p.Name));
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(BodyPalette.Of(i).X, parts[i].Colour!.Value.R, 2);
            Assert.Equal(BodyPalette.Of(i).Y, parts[i].Colour!.Value.G, 2);
            Assert.Equal(BodyPalette.Of(i).Z, parts[i].Colour!.Value.B, 2);
        }

        var lid = Bodies.Of(s, Shown.For(s)).Bodies[0];
        var hidden = Bodies.Show(s, lid, shown: false);
        var file = Exports.Write(hidden, ShapeFormat.Gltf, cancellationToken: Token);
        var rest = Parts(Read(file.Data));
        Assert.Equal(["base", "pin"], rest.Select(p => p.Name));
        Assert.Equal(BodyPalette.Of(1).X, rest[0].Colour!.Value.R, 2);
        Assert.Contains(file.Warnings, w => w.Code == "swarf.export-hidden-left-out");
    }

    [Fact]
    public async Task A_body_with_no_name_is_said_for_a_glTF_in_words_for_what_opens_one()
    {
        var file = Exports.Write(await Evaluated(List(Box(null, 10, 10, 4), Box("base", 20, 20, 20))), ShapeFormat.Gltf, cancellationToken: Token);
        var note = Assert.Single(file.Warnings, w => w.Code == "swarf.export-body-unnamed");
        Assert.Contains("a program that opens it", note.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("slicer", note.Message + note.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sketch_is_refused_as_a_glTF_and_written_as_a_BREP()
    {
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(10, 5));
        var s = await Evaluated(sketch);
        s = s with { Selected = sketch.Id };
        Assert.Contains("needs a solid", Assert.Throws<ShapeExportException>(() => Exports.Write(s, ShapeFormat.Gltf, cancellationToken: Token)).Message, StringComparison.Ordinal);
        var brep = Brep.Read(new MemoryStream(Exports.Write(s, ShapeFormat.Brep, cancellationToken: Token).Data), cancellationToken: Token).Value;
        Assert.Equal(50, brep.Area, 6);
    }

    [Fact]
    public async Task A_BREP_holds_the_exact_shape_and_says_what_it_doesnt_hold()
    {
        var plate = Box("plate", 30, 20, 10);
        var bore = Node.Create("part.cylinder", 1, ("diameter", Mm(6)), ("height", Mm(40))).WithName("bore");
        var cut = Node.Create("op.cut", 1, ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(bore.Id))).WithName("drilled");
        var s = await Evaluated(plate, bore, cut);
        var made = (s.ResultOf(cut.Id) as PartValue ?? throw new Xunit.Sdk.XunitException($"{s.ResultOf(cut.Id)}")).Part;
        var file = Exports.Write(s, ShapeFormat.Brep, cancellationToken: Token);
        var read = Brep.Read(new MemoryStream(file.Data), cancellationToken: Token).Value;
        Assert.True(read.IsValid);
        Assert.Equal(made.Volume, read.Volume, 9);
        Assert.Equal(made.Faces().Count, read.Faces().Count);
        Assert.Contains(ShapeExport.BrepHoldsShapesAlone, file.Remarks);
        Assert.Empty(file.Warnings);
        Assert.Equal(file.Data, Exports.Write(s, ShapeFormat.Brep, cancellationToken: Token).Data);
    }

    [Fact]
    public async Task A_mesh_is_written_as_it_is_to_a_glTF_and_as_its_solid_to_a_BREP_or_refused_by_name()
    {
        var plate = Box("plate", 30, 20, 10);
        var stl = Exports.Write(await Evaluated(plate), ShapeFormat.Stl, cancellationToken: Token).Data;
        static Node Mesh(byte[] bytes) => Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded("plate.stl", bytes))), ("unit", new Literal(new ChoiceValue("mm")))).WithName("scan");
        var closed = await Evaluated(Mesh(stl));
        Assert.Equal(12, Exports.Write(closed, ShapeFormat.Gltf, cancellationToken: Token).Triangles);
        var solid = Brep.Read(new MemoryStream(Exports.Write(closed, ShapeFormat.Brep, cancellationToken: Token).Data), cancellationToken: Token).Value;
        Assert.Equal(6000, solid.Volume, 6);
        // One triangle taken out: it bounds nothing, so a BREP refuses it, and a glTF, which is for looking at, takes it, said.
        var open = stl[..^50];
        BinaryPrimitives.WriteUInt32LittleEndian(open.AsSpan(80), 11);
        var holed = await Evaluated(Mesh(open));
        Assert.Contains("scan", Assert.Throws<ShapeExportException>(() => Exports.Write(holed, ShapeFormat.Brep, cancellationToken: Token)).Message, StringComparison.Ordinal);
        Assert.Contains(Exports.Write(holed, ShapeFormat.Gltf, cancellationToken: Token).Warnings, w => w.Code == "swarf.export-mesh-unsound");
    }

    [Fact]
    public async Task A_part_moved_and_turned_is_written_where_it_stands()
    {
        var plate = Box("plate", 30, 20, 10);
        var turned = Node.Create("op.rotate", 1, ("shape", new NodeReference(plate.Id)), ("angle", new Literal(new NumberValue(33, Dimension.Angle))));
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(turned.Id)), ("by", Literals.Vector(100, -50, 7)));
        var s = await Evaluated(plate, turned, moved);
        var made = Bounds(((PartValue)s.ResultOf(moved.Id)!).Part.Shape);
        foreach (var format in new[] { ShapeFormat.Gltf, ShapeFormat.Brep })
        {
            var data = Exports.Write(s, format, cancellationToken: Token).Data;
            var box = Bounds(format == ShapeFormat.Gltf ? Read(data).ToShape().Value : Brep.Read(new MemoryStream(data), cancellationToken: Token).Value);
            Assert.Equal(made.Minimum.X, box.Minimum.X, 3);
            Assert.Equal(made.Maximum.Y, box.Maximum.Y, 3);
            Assert.Equal(made.Minimum.Z, box.Minimum.Z, 3);
        }
    }

    [Fact]
    public async Task A_part_turned_for_printing_is_turned_in_each_and_nothing_is_said_of_a_slicer_or_print_checks()
    {
        var plate = Box("plate", 10, 20, 30);
        var s = await Evaluated(plate);
        // Its side face, all of it at the one X.
        var part = ((PartValue)s.ResultOf(plate.Id)!).Part;
        var side = part.Faces().Select((f, i) => (Box: Bounds(f), i)).First(x => x.Box.Maximum.X - x.Box.Minimum.X < 0.001).i;
        var put = PrintFace.PutOnBed(s, part, side);
        Assert.Null(put.Refusal);
        s = await Evaluated(put.Graph);
        foreach (var format in new[] { ShapeFormat.Gltf, ShapeFormat.Brep })
        {
            var file = Exports.Write(s, format, cancellationToken: Token);
            Assert.True(file.Turned);
            Assert.DoesNotContain(file.Remarks.Concat(file.Warnings.Select(w => w.Message)).Concat(file.Noted.Select(n => n.Message)), t => t.Contains("slicer", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task A_loops_result_and_a_groups_are_written_as_shown_and_the_largest_and_the_smallest_true_to_size()
    {
        // Each pass joins another block on, 20 mm along.
        var plate = Box("plate", 10, 10, 10);
        var loop = Node.Create(Flow.Repeat, 1, ("count", new Literal(new NumberValue(2, Dimension.None))), (Flow.From, new NodeReference(plate.Id))).WithName("row");
        var placed = Node.Create("op.move", 1, ("shape", new NodeReference(plate.Id)), ("by", new Call("value.vector", 1, Node.Args(
            ("x", new Call("math.multiply", 1, Node.Args(("a", new Call("math.add", 1, Node.Args(("a", new LoopVariable(loop.Id)), ("b", new Literal(new NumberValue(1, Dimension.None)))))), ("b", Mm(20))))),
            ("y", Mm(0)), ("z", Mm(0))))));
        var joined = Node.Create("op.join", 1, ("target", new NodeReference(loop.Id)), ("tool", new NodeReference(placed.Id)));
        var row = await Evaluated(Graph.Of(plate, loop.WithBlocks(Block.Of("body", placed, joined))));
        Assert.True(row.ResultOf(loop.Id) is PartValue, $"{row.ResultOf(loop.Id)}");
        Assert.Equal(3000, Brep.Read(new MemoryStream(Exports.Write(row, ShapeFormat.Brep, cancellationToken: Token).Data), cancellationToken: Token).Value.Volume, 6);
        Assert.Equal(3, Parts(Read(Exports.Write(row, ShapeFormat.Gltf, cancellationToken: Token).Data)).Count);

        // A group is its last shape (C8), so that is what is written of it.
        var group = await Evaluated(Node.Create(Flow.Group, 1).WithName("feature").WithBlocks(Block.Of("nodes", Box("core", 5, 5, 5), Box("shell", 10, 10, 10))));
        Assert.Single(Parts(Read(Exports.Write(group, ShapeFormat.Gltf, cancellationToken: Token).Data)));
        Assert.Equal(1000, Brep.Read(new MemoryStream(Exports.Write(group, ShapeFormat.Brep, cancellationToken: Token).Data), cancellationToken: Token).Value.Volume, 6);

        var pair = await Evaluated(List(Box("beam", 90000, 20, 20), Box("bead", 0.1, 0.1, 0.1)));
        var glb = Exports.Write(pair, ShapeFormat.Gltf, cancellationToken: Token);
        var bodies = Read(glb.Data).Children;
        Assert.Equal(["beam", "bead"], bodies.Select(b => b.Name));
        Assert.Equal(0.1, Bounds(bodies[1].ToShape().Value) is var bead ? bead.Maximum.X - bead.Minimum.X : 0, 6);
        Assert.Equal(90000, Bounds(bodies[0].ToShape().Value) is var beam ? beam.Maximum.X - beam.Minimum.X : 0, 1);
        Assert.Equal(90000 * 400 + 0.001, Brep.Read(new MemoryStream(Exports.Write(pair, ShapeFormat.Brep, cancellationToken: Token).Data), cancellationToken: Token).Value.Volume, 3);
    }
}
