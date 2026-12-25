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
        Assert.Contains("1 face that is part of no solid (a surface), 1 curve left out", Assert.Single(value.Warnings, w => w.Code == "swarf.import-brep-left-out").Message, StringComparison.Ordinal);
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

    // What the program a graph is exported as does with a file: the part it builds, or the refusal it throws.
    private static async Task<(Value Node, Part? Built, string? Refused)> Both(byte[] bytes, string operation = BuiltIn.ImportBrepId, string name = "part.brep")
    {
        var node = Graphs.Node.Create(operation, 1, ("file", new Literal(ImportFiles.Embedded(name, bytes))));
        var graph = Graph.Of(node);
        var value = (await new Evaluator { Caches = false }.Evaluate(graph, Token))[node.Id];
        try
        {
            return (value, (Part)ExportTests.Run(CSharpExport.Export(graph)), null);
        }
        catch (Exception e) when ((e.InnerException ?? e) is var thrown and not Xunit.Sdk.XunitException)
        {
            return (value, null, thrown.Message);
        }
    }

    // A solid stored inside out is turned round and said, however many there are and however much they outweigh the sound
    // ones, by the one rule for every exact file (ExactSolids); the program builds the same.
    [Theory]
    [InlineData(10, 40, 1125)] // one inside out, smaller or larger than the sound one beside it, or as large
    [InlineData(5, 40, 250)]
    [InlineData(2, 40, 133)]
    public async Task A_solid_inside_out_is_turned_round_and_said(double sound, double at, double volume)
    {
        var other = Math.Cbrt(volume - Math.Pow(sound, 3));
        var (value, built, _) = await Both(Written(Compound.Create([Box(sound, sound, sound), Box(other, other, other, at).Reversed()])));
        var part = Assert.IsType<PartValue>(value);
        Assert.Equal(volume, part.Part.Volume, 6);
        Assert.All(part.Part.Solids(), s => Assert.True(((Shape)s).Volume > 0 && ((Shape)s).IsValid));
        Assert.Contains("Body 2 of part.brep was stored inside out", Assert.Single(part.Warnings, w => w.Code == "swarf.import-brep-inside-out").Message, StringComparison.Ordinal);
        Assert.Equal(volume, built!.Volume, 6);
    }

    [Fact]
    public async Task A_file_of_nothing_but_solids_inside_out_or_mirrored_comes_in_facing_out_and_is_cut_and_meshed_as_any_is()
    {
        var mirror = Placement.FromTransform(Transform3D.FromValues(-1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0));
        // The mirrored one isn't inside out: it is the solid's mirror image, made so (as Kerf makes a STEP's).
        foreach (var (shape, said) in new[] { (Box(10, 20, 30).Reversed(), true), (Box(10, 20, 30, 5).Moved(mirror), false), (Box(10, 20, 30, 5).Moved(mirror).Reversed(), true), (Compound.Create([Box(10, 20, 30, 5)]).Moved(mirror), false), (((Shape)Compound.Create([Box(10, 20, 15), Box(10, 20, 15, 50)])).Reversed(), true) })
        {
            var (value, built, _) = await Both(Written(shape));
            var part = Assert.IsType<PartValue>(value).Part;
            Assert.Equal(6000, part.Volume, 6);
            Assert.Equal(6000, built!.Volume, 6);
            Assert.Equal(said, value.Warnings.Any(w => w.Code == "swarf.import-brep-inside-out" && w.Try is not null));
            var mesh = SolidMesh.Of(part.Shape, new Kerf.Meshing.MeshOptions(), cancellationToken: Token).Result.Value;
            Assert.InRange(BodyMeshes.Volume(mesh.Positions, mesh.Triangles), 5999, 6001); // its mesh faces out too
            var bounds = part.Bounds().Value;
            var (x, y) = ((bounds.Minimum.X + bounds.Maximum.X) / 2, (bounds.Minimum.Y + bounds.Maximum.Y) / 2);
            var bar = Kerf.Construction.Primitives.Box(200, 2, 2).Value.Shape.Translated(new Vector3D(x, y, 0));
            Assert.InRange(Core.Operations.Booleans.Cut(part, new Part(bar)).Volume, 5900, 5999);
        }
    }

    [Fact]
    public async Task A_STEPs_solids_and_a_BREPs_are_judged_by_one_rule()
    {
        var (solids, said, volume) = ExactSolids.Of("part.step", "swarf.import-step", [Box(1, 1, 1), Box(10, 10, 10, 5).Reversed()]);
        Assert.Equal((2, 1001), (solids.Count, Math.Round(volume, 6)));
        Assert.All(solids, s => Assert.True(s.Volume > 0));
        Assert.Equal("swarf.import-step-inside-out", Assert.Single(said).Code);
        // A STEP written of one: Kerf's reader turns it round itself.
        using var stream = new MemoryStream();
        Assert.True(Exporters3D.ExportStep(new Part(Box(10, 20, 30).Reversed()), stream, StepWriteOptions.Default, Token).IsSuccess);
        var (value, built, _) = await Both(stream.ToArray(), BuiltIn.ImportStepId, "part.step");
        Assert.Equal((6000, 6000), (Math.Round(Assert.IsType<PartValue>(value).Part.Volume, 6), Math.Round(built!.Volume, 6)));
    }

    private static Shape Solid(params Shape[] shells) => (Shape)Kerf.Topology.Solid.Create(shells.Select(s => (Shell)s));

    private static Shape Shell(Shape box) => (Shape)box.Shells()[0];

    // Where a mirror is to be stored in a file: a move no shape here has, which <see cref="Mirroring"/> makes the mirror. Kerf 0.13 makes a
    // mirror part of the shape as it moves it, so none it writes holds one; other programs' files do.
    internal static Placement Mirror => Placement.Translation(new Vector3D(1234.5, 0, 0));

    // A shape written as text, its places by <see cref="Mirror"/> made mirrors across x = 0.
    internal static byte[] Mirroring(Shape shape)
    {
        var text = Encoding.ASCII.GetString(Written(shape));
        var mirrored = System.Text.RegularExpressions.Regex.Replace(text, @"(?m)^(\s*)1\s+0\s+0\s+1234\.5\s*$", "$1-1 0 0 0");
        Assert.NotEqual(text, mirrored);
        return Encoding.ASCII.GetBytes(mirrored);
    }

    // A solid that is no mirror image of itself, so one shown mirrored is told: a box with a smaller one at a corner of it.
    private static Shape Handed => Core.Operations.Booleans.Join(new Part(Box(30, 4, 4)), new Part(Box(4, 20, 9))).Shape;

    // A mirror anywhere in a solid's placements, in its shell's, or in both, where one undoes the other: read as the file means
    // it, its volume and its mesh agreeing, and nothing said of a solid that was never inside out. One reversed is told of where the mirror is over the whole solid; one with a mirror within
    // Kerf 0.13.1 reads facing out, whether or not its writer had allowed for the mirror, and says nothing of it.
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public async Task A_mirror_in_a_solids_placements_is_read_right_however_it_is_nested(bool outer, bool inner, bool reversed)
    {
        var shell = Shell(Handed);
        var solid = Solid(inner ? shell.Moved(Mirror) : shell);
        solid = outer ? solid.Moved(Mirror) : solid;
        solid = reversed ? solid.Reversed() : solid;
        var (value, built, _) = await Both(Mirroring(solid));
        var part = Assert.IsType<PartValue>(value).Part;
        Assert.Equal(Handed.Volume, part.Volume, 6);
        Assert.Equal(Handed.Volume, built!.Volume, 6);
        Assert.Equal(reversed && !inner, value.Warnings.Any(w => w.Code == "swarf.import-brep-inside-out"));
        var mesh = SolidMesh.Of(part.Shape, new Kerf.Meshing.MeshOptions(), cancellationToken: Token).Result.Value;
        Assert.Equal(Handed.Volume, BodyMeshes.Volume(mesh.Positions, mesh.Triangles), 2);
        Assert.Equal(outer != inner ? (-30, 0) : (0, 30), (Math.Round(part.Bounds().Value.Minimum.X, 6), Math.Round(part.Bounds().Value.Maximum.X, 6)));
    }

    [Fact]
    public async Task Some_faces_mirrored_and_not_the_rest_is_refused()
    {
        Assert.Equal("swarf.import-brep-mirrored", await Refused(Mirroring(Solid(Shell(Box(10, 10, 10)), Shell(Box(20, 20, 20, 40)).Moved(Mirror)))));
    }

    // Two shells apart, the larger facing in: Kerf finds it invalid as stored and valid once turned round, though the smaller
    // then faces in.
    [Fact]
    public async Task A_solid_invalid_as_stored_is_said_so_though_turned_round_it_would_pass()
    {
        var (value, built, _) = await Both(Written(Solid(Shell(Box(10, 10, 10)), Shell(Box(20, 20, 20, 50)).Reversed())));
        Assert.Contains(value.Warnings, w => w.Code == "swarf.import-brep-inside-out");
        Assert.Contains("Body 1 of part.brep isn't a valid solid", Assert.Single(value.Warnings, w => w.Code == "swarf.import-brep-invalid-solid").Message, StringComparison.Ordinal);
        Assert.NotNull(built);
    }

    [Fact]
    public async Task A_solid_missing_a_face_is_refused_as_not_closed()
    {
        var open = Solid((Shape)Kerf.Topology.Shell.Create(Box(10, 10, 10).Faces().Skip(1)));
        var (value, _, refused) = await Both(Written(Compound.Create([Box(5, 5, 5, 50), open])));
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Equal("swarf.import-brep-open", error.Code);
        Assert.StartsWith("Body 2 of part.brep isn't a closed solid: a face is missing", error.Message, StringComparison.Ordinal);
        Assert.Contains("don't close", error.Detail, StringComparison.Ordinal);
        Assert.StartsWith($"{error.Code}: {error.Message}", refused, StringComparison.Ordinal);
    }

    // Where Kerf can't confirm a volume (KerfConfirmsNothing), which way the solid faces rests on its fixed rule: said, whether
    // or not it was turned round, and Kerf's own warning kept with it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_volume_Kerf_cant_confirm_is_said_whichever_way_the_solid_faces(bool reversed)
    {
        var box = reversed ? Box(10, 20, 30).Reversed() : Box(10, 20, 30);
        var (solids, said, volume) = Kerf.Swarf.Tests.KerfConfirmsNothing.While(() => ExactSolids.Of("part.brep", "swarf.import-brep", [box]));
        Assert.Equal(6000, volume, 6);
        Assert.Equal(6000, Assert.Single(solids).Volume, 6);
        Assert.Contains("couldn't confirm the volume of body 1 of part.brep", Assert.Single(said, s => s.Code == "swarf.import-brep-volume-unsure").Words, StringComparison.Ordinal);
        Assert.Equal(reversed, said.Any(s => s.Code == "swarf.import-brep-inside-out"));
    }

    // What Kerf warns of as it reads is kept (ExportedWarningsTests holds the code to it), but its scaled root, said by Swarf alone.
    [Fact]
    public void A_scaled_root_is_said_once_in_Swarfs_words()
    {
        var scaled = FreeCadImportTests.RootPlaced([FreeCadImportTests.Twice], 1); // Kerf places nothing at a scale itself
        var said = KerfWarnings.Around(() => BrepImport.Read(ImportFiles.Embedded("part.brep", scaled), scaled, Token));
        Assert.Equal(["swarf.import-brep-scaled"], said.Warnings.Where(w => !w.Note).Select(w => w.Code));
        Assert.Equal(8000, Assert.IsType<PartValue>(said).Part.Volume, 6);
    }

    // What the node refuses, the exported program refuses, by the same code (C9).
    [Fact]
    public async Task The_exported_code_refuses_what_the_node_refuses_and_warns_of_what_it_warns()
    {
        var whole = Written(Box(10, 10, 10));
        var nested = Box(1, 1, 1);
        for (var level = 0; level < 5; level++)
        {
            nested = Compound.Create(Enumerable.Range(0, 10).Select(i => nested.Moved(Placement.Translation(new Vector3D(i * Math.Pow(10, level + 0.5), 0, 0)))));
        }

        foreach (var (bytes, code) in new[]
                 {
                     (Written(Box(10, 10, 10), binary: true), "swarf.import-brep-binary"), (Written(nested), "swarf.import-too-large"),
                     (Written((Shape)Box(3, 3, 3).Faces()[0]), "swarf.import-brep-no-solid"), (whole[..(whole.Length / 2)], "swarf.import-brep-unreadable"),
                     (Written(Box(10, 10, 10, 2e7)), "swarf.import-brep-too-far"), ([], "swarf.import-brep-unreadable"),
                 })
        {
            var (value, built, refused) = await Both(bytes);
            var error = Assert.IsType<ErrorValue>(value);
            Assert.Equal(code, error.Code);
            Assert.Null(built);
            Assert.StartsWith($"{code}: {error.Message}", refused, StringComparison.Ordinal);
        }

        using var stream = new MemoryStream();
        Assert.True(Step.Write(ModelNode.Part((Shape)Box(3, 3, 3).Faces()[0]), stream, cancellationToken: Token).IsSuccess);
        var (step, none, said) = await Both(stream.ToArray(), BuiltIn.ImportStepId, "part.step");
        Assert.Equal("swarf.import-step-no-solid", Assert.IsType<ErrorValue>(step).Code);
        Assert.Null(none);
        Assert.StartsWith("swarf.import-step-no-solid: part.step holds no solid (only 1 face", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_solid_listed_beside_a_face_of_its_own_loses_nothing_and_says_nothing()
    {
        var box = Box(10, 10, 10);
        Assert.Single((await Part(Compound.Create([box, (Shape)box.Faces()[0], (Shape)box.Edges()[0], (Shape)box.Vertices()[0]]))).Warnings); // the unit's note
        var point = await Part(Compound.Create([box, (Shape)Box(1, 1, 1, 50).Vertices()[0]]));
        Assert.Contains("1 point left out", Assert.Single(point.Warnings, w => w.Code == "swarf.import-brep-left-out").Message, StringComparison.Ordinal);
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
