using System.Text;
using Kerf.Exchange;
using Kerf.Geometry;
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
/// BREP, Open CASCADE's own text format, read as solids (C28): each solid a body, its numbers millimetres and the size said,
/// what isn't a solid left out and said, and what can't be read refused in a maker's words.
/// </summary>
public sealed class BrepImportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Shape Box(double x, double y, double z, double at = 0) =>
        Kerf.Construction.Primitives.Box(x, y, z).Value.Shape.Moved(Placement.Translation(new Vector3D(at, 0, 0)));

    private static byte[] Written(Shape shape, bool binary = false)
    {
        using var stream = new MemoryStream();
        Assert.True(Brep.Write(shape, stream, new BrepWriteOptions { Binary = binary }).IsSuccess);
        return stream.ToArray();
    }

    private static async Task<Value> Imported(byte[] bytes) => await ImportTests.Imported(BuiltIn.ImportBrepId, "part.brep", bytes);

    private static async Task<PartValue> Part(Shape shape)
    {
        var value = await Imported(Written(shape));
        return value as PartValue ?? throw new Xunit.Sdk.XunitException($"{value}");
    }

    private static async Task<string> Refused(byte[] bytes)
    {
        var error = Assert.IsType<ErrorValue>(await Imported(bytes));
        Assert.NotNull(error.Try);
        Assert.Contains("part.brep", error.Message, StringComparison.Ordinal);
        return error.Code;
    }

    [Fact]
    public async Task A_box_comes_in_as_a_solid_with_a_quiet_note_of_the_unit_and_the_size()
    {
        var value = await Part(Box(10, 20, 30, 5));
        Assert.Equal(6000, value.Part.Volume, 6);
        Assert.Equal(6, value.Part.Faces().Count);
        Assert.Empty(value.BodyNames);
        var note = Assert.Single(value.Warnings);
        Assert.Equal((BrepImport.UnitAssumed, true), (note.Code, note.Note));
        Assert.Contains("read as millimetres (10 × 20 × 30 mm)", note.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Lines_ended_as_Windows_ends_them_and_Swarfs_own_mark_read_the_same()
    {
        var text = Encoding.ASCII.GetString(Written(Box(10, 20, 30)));
        Assert.Equal(6000, Assert.IsType<PartValue>(await Imported(Encoding.ASCII.GetBytes(text.Replace("\n", "\r\n", StringComparison.Ordinal)))).Part.Volume, 6);
        var own = ShapeExport.Write(new Part(Box(10, 20, 30)), new NodeId("box"), "box", ShapeFormat.Brep, ExportSettings.Default, cancellationToken: Token);
        Assert.StartsWith(ShapeExport.BrepMark + "\n", Encoding.ASCII.GetString(own.Data), StringComparison.Ordinal);
        Assert.Equal(6000, Assert.IsType<PartValue>(await Imported(own.Data)).Part.Volume, 6);
    }

    [Fact]
    public async Task Several_solids_are_bodies_and_what_isnt_a_solid_is_left_out_and_said()
    {
        var value = await Part(Compound.Create([Box(10, 10, 10), Box(5, 5, 5, 20), (Shape)Box(3, 3, 3, 40).Faces()[0], (Shape)Box(3, 3, 3, 60).Edges()[0]]));
        Assert.Equal(2, value.Part.Solids().Count);
        Assert.Equal(1125, value.Part.Volume, 6);
        Assert.Contains("1 face that is part of no solid (a surface) and 1 curve left out", Assert.Single(value.Warnings, w => w.Code == "swarf.import-brep-left-out").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Faces_a_shell_or_nothing_alone_are_refused_saying_what_there_is()
    {
        Assert.Equal("swarf.import-brep-no-solid", await Refused(Written((Shape)Box(3, 3, 3).Faces()[0])));
        Assert.Equal("swarf.import-brep-no-solid", await Refused(Written((Shape)Box(3, 3, 3).Shells()[0])));
        Assert.Equal("swarf.import-brep-no-solid", await Refused(Written(Compound.Create(Array.Empty<Shape>()))));
        var shell = Assert.IsType<ErrorValue>(await Imported(Written((Shape)Box(3, 3, 3).Shells()[0])));
        Assert.Contains("6 faces that are part of no solid (surfaces)", shell.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_solid_inside_out_is_said()
    {
        // One among sound ones is a warning, as a STEP's is; a file of nothing else has no volume to use, so is refused as what it is.
        var mixed = await Part(Compound.Create([Box(20, 20, 20), Box(10, 10, 10, 40).Reversed()]));
        Assert.Contains("Body 2 of part.brep", Assert.Single(mixed.Warnings, w => w.Code == "swarf.import-brep-inside-out").Message, StringComparison.Ordinal);
        Assert.Equal("swarf.import-brep-inside-out", await Refused(Written(Box(10, 10, 10).Reversed())));
    }

    [Fact]
    public async Task Binary_BREP_and_other_files_are_refused_in_a_makers_words()
    {
        Assert.Equal("swarf.import-brep-binary", await Refused(Written(Box(10, 10, 10), binary: true)));
        Assert.Equal("swarf.import-brep-unreadable", await Refused([]));
        Assert.Equal("swarf.import-brep-unreadable", await Refused("ISO-10303-21;\nHEADER;"u8.ToArray()));
        var whole = Written(Box(10, 10, 10));
        Assert.Equal("swarf.import-brep-unreadable", await Refused(whole[..(whole.Length / 2)]));
        Assert.Equal("swarf.import-brep-too-far", await Refused(Written(Box(10, 10, 10, 2e7))));
    }

    [Fact]
    public void A_file_that_holds_far_more_than_it_weighs_is_refused_by_what_it_holds()
    {
        // A compound of ten of a compound of ten of … a box: a few hundred bytes a level, ten times the solids each.
        var nested = Box(1, 1, 1);
        for (var level = 0; level < 7; level++)
        {
            nested = Compound.Create(Enumerable.Range(0, 10).Select(i => nested.Moved(Placement.Translation(new Vector3D(i * Math.Pow(10, level + 0.5), 0, 0)))));
        }

        var bytes = Written(nested);
        Assert.True(bytes.Length < 200_000, $"{bytes.Length} bytes");
        var error = Assert.IsType<ErrorValue>(BrepImport.Read(ImportFiles.Embedded("part.brep", bytes), bytes, Token));
        Assert.Equal("swarf.import-too-large", error.Code);
        // Each bound, by a smaller one.
        var box = Written(Box(1, 1, 1));
        string Code(FreeCadDocument.FreeCadLimits limits) => Assert.IsType<ErrorValue>(BrepImport.Read(ImportFiles.Embedded("part.brep", box), box, Token, limits)).Code;
        Assert.Equal("swarf.import-too-large", Code(new() { MaxShapeParts = 10 }));
        Assert.Equal("swarf.import-too-large", Code(new() { MaxSolids = 0 }));
        Assert.Equal("swarf.import-too-large", Code(new() { MaxWalkSteps = 1 }));
    }

    [Fact]
    public async Task It_is_drilled_saved_and_exported_as_C_sharp_that_builds_the_same()
    {
        var brep = Graphs.Node.Create(BuiltIn.ImportBrepId, 1, ("file", new Literal(ImportFiles.Embedded("part.brep", Written(Compound.Create([Box(10, 10, 10), Box(5, 5, 5, 20)]))))));
        var moved = Graphs.Node.Create("op.move", 1, ("shape", new NodeReference(brep.Id)), ("by", Literals.Vector(3, -2, 1)));
        var graph = GraphFile.Read(Encoding.UTF8.GetBytes(GraphFile.Write(Graph.Of(brep, moved))));
        var part = Assert.IsType<PartValue>((await new Evaluator { Caches = false }.Evaluate(graph, Token))[moved.Id]).Part;
        Assert.Equal(1125, part.Volume, 6);
        var code = CSharpExport.Export(graph);
        Assert.Contains("ImportedBrep(Convert.FromBase64String(", code, StringComparison.Ordinal);
        var built = (Part)ExportTests.Run(code);
        Assert.Equal(part.Volume, built.Volume, 9);
        Assert.Equal(2, built.Solids().Count);
    }

    [Fact]
    public async Task Inside_a_group_and_a_loop_and_suppressed_it_is_as_any_import_and_the_code_agrees()
    {
        var file = new Literal(ImportFiles.Embedded("part.brep", Written(Box(10, 10, 10))));
        // A group holding the import, and a loop that takes a slot out of it three times, each 3 mm on.
        var brep = Graphs.Node.Create(BuiltIn.ImportBrepId, 1, ("file", file)).WithName("block");
        var group = Graphs.Node.Create(Flow.Group, 1).WithName("feature").WithBlocks(Block.Of("nodes", brep));
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        var from = new PathReference(new NodeReference(group.Id), Schematiq.Collections.SchematiqList.Create<PathStep>(new NameStep("block")));
        var loop = Graphs.Node.Create(Flow.Repeat, 1, ("count", new Literal(new NumberValue(3, Dimension.None))), (Flow.From, from));
        var pin = Graphs.Node.Create("part.box", 1, ("length", Mm(1)), ("width", Mm(20)), ("height", Mm(20)));
        var placed = Graphs.Node.Create("op.move", 1, ("shape", new NodeReference(pin.Id)), ("by", new Call("value.vector", 1, Graphs.Node.Args(
            ("x", new Call("math.multiply", 1, Graphs.Node.Args(("a", new LoopVariable(loop.Id)), ("b", Mm(3))))), ("y", Mm(0)), ("z", Mm(0))))));
        var cut = Graphs.Node.Create("op.cut", 1, ("target", new NodeReference(loop.Id)), ("tool", new NodeReference(placed.Id)));
        var graph = GraphFile.Read(Encoding.UTF8.GetBytes(GraphFile.Write(Graph.Of(group, pin, loop.WithBlocks(Block.Of("body", placed, cut))))));
        var made = (await new Evaluator { Caches = false }.Evaluate(graph, Token))[loop.Id];
        var part = (made as PartValue ?? throw new Xunit.Sdk.XunitException($"{made}")).Part;
        Assert.InRange(part.Volume, 700, 850); // two slots whole and one at its edge or beyond it, by where the block stands
        Assert.Equal(part.Volume, ((Part)ExportTests.Run(CSharpExport.Export(graph))).Volume, 9);

        // Suppressed: a source hands nothing on, as a suppressed box does.
        var off = Graph.Of(brep with { Suppressed = true });
        Assert.IsNotType<PartValue>((await new Evaluator().Evaluate(off, Token))[brep.Id]);
    }

    [Fact]
    public async Task A_fault_of_Kerfs_reader_is_said_as_Kerfs_never_as_the_files()
    {
        using var planted = KerfSeam.Faults((site, _) => site == "brep-file-read"
            ? [Kerf.Diagnostic.Error(new Kerf.DiagnosticCode(KerfFaults.Fault), "The BREP data couldn't be read: Kerf's reader met a fault of its own.")] : null);
        var fault = Assert.IsType<ErrorValue>(await Imported(Written(Box(1, 1, 1))));
        Assert.Equal(KerfFaults.Fault, fault.Code);
        Assert.EndsWith(Explain.Report, fault.Try, StringComparison.Ordinal);
        Assert.True(FaultCodes.Of(fault));
    }
}
