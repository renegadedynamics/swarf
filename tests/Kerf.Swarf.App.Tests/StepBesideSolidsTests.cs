using System.Buffers.Binary;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A list's sketches, curves and meshes in a STEP beside its solids, with a body hidden or the whole turned for printing: the
/// solids alone were written then, and nothing said so. Every file is read back and counted.
/// </summary>
public sealed class StepBesideSolidsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Make(string operation, params (string, Argument)[] arguments) => Node.Create(operation, Registry.Default.Find(operation)!.Version, arguments);

    private static Node Box(string name, double width) => Make("part.box", ("length", Mm(10)), ("width", Mm(width)), ("height", Mm(10))).WithName(name);

    // 4 mm square about the origin.
    private const string Square =
        "line a (-2, -2) (2, -2)\nline b (2, -2) (2, 2)\nline c (2, 2) (-2, 2)\nline d (-2, 2) (-2, -2)\n" +
        "coincident a.end b.start\ncoincident b.end c.start\ncoincident c.end d.start\ncoincident d.end a.start";

    private static Node Drawn(string name, string drawing) => SketchNodes.WithText(Make(Flow.Sketch).WithName(name), drawing).Sketch!;

    private static Node Item(string name) => name switch
    {
        "one" => Box("one", 10),
        "two" => Box("two", 20),
        "plate" => Drawn("plate", Square),
        "disc" => Drawn("disc", "circle c (0, 0) 5"),
        "blank" => Make(Flow.Sketch).WithName("blank"), // nothing drawn in it yet
        "holes" => Drawn("holes", "point p (3, 3)\npoint q (30, 3)"), // points alone, as hole centres are: no edges
        "mixed" => Drawn("mixed", "circle c (0, 0) 5\npoint p (30, 3)\npoint q (3, 3)"), // a face, and points off it and on it
        "lump" => Make(BuiltIn.ImportMeshId, ("file", new Literal(ImportFiles.Embedded("lump.stl", Tetrahedron())))).WithName("lump"),
        "wire2" => Make("curve.helix").WithName("wire2"),
        _ => Make("curve.helix").WithName("wire"), // 16 mm across, 20 mm tall
    };

    // A closed tetrahedron, 10 mm along each axis from (60, 0, 0).
    private static byte[] Tetrahedron()
    {
        float[][] corners = [[60, 0, 0], [70, 0, 0], [60, 10, 0], [60, 0, 10]];
        int[][] faces = [[0, 2, 1], [0, 1, 3], [0, 3, 2], [1, 2, 3]];
        var data = new byte[84 + (50 * 4)];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(80), 4);
        for (var t = 0; t < 4; t++)
        {
            for (var n = 0; n < 9; n++)
            {
                BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(84 + (50 * t) + 12 + (4 * n)), corners[faces[t][n / 3]][n % 3]);
            }
        }

        return data;
    }

    private static async Task<AppState> Worked(Graph graph)
    {
        var results = await new Core.Evaluation.Evaluator().Evaluate(graph, Token);
        Assert.DoesNotContain(results.Values, v => v is ErrorValue);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    private static Task<AppState> Listed(string items) =>
        Worked(Graph.Of(Make(Flow.List).WithName("all").WithBlocks(Block.Of("items", [.. items.Split(' ').Select(Item)]))));

    // With the outermost +X (or -X) face of its solids chosen for the bed, and exports turned onto it.
    private static async Task<AppState> Turned(AppState s, int side = 1)
    {
        var printed = PrintFace.Printed(s)!.Value.Shape;
        var faces = printed.Faces();
        var put = PrintFace.PutOnBed(s, printed, Enumerable.Range(0, faces.Count).Where(i => faces[i].NormalAt().X * side > 0.99).MaxBy(i => faces[i].Center().X * side));
        Assert.Null(put.Refusal);
        return await Worked(put.Graph);
    }

    private static AppState Hide(AppState s, string names) =>
        names.Split(' ', StringSplitOptions.RemoveEmptyEntries).Aggregate(s, (now, name) =>
            Bodies.Show(now, Assert.Single(Bodies.Of(now, Shown.For(now)).Bodies, b => b.Name == name), shown: false));

    private static (int Solids, int Faces, int Edges) Held(ShapeFile file)
    {
        var read = Read(file);
        return (read.Solids().Count, read.Faces().Count, read.Edges().Count);
    }

    private static ModelShape Read(ShapeFile file)
    {
        var read = Importers.ImportStep(new MemoryStream(file.Data), cancellationToken: Token);
        Assert.True(read.IsSuccess, read.Error?.Message);
        return read.Value;
    }

    [Theory]
    [InlineData("one two plate wire", "", 2, 13, 29)]
    [InlineData("one two plate wire", "one", 1, 7, 17)]
    [InlineData("one two plate wire", "plate", 2, 12, 25)]
    [InlineData("one two plate wire", "wire", 2, 13, 28)]
    [InlineData("one two plate wire", "one plate", 1, 6, 13)]
    [InlineData("one two plate wire", "one two", 0, 1, 5)]
    [InlineData("one two plate wire", "one two wire", 0, 1, 4)]
    [InlineData("one lump plate wire", "", 2, 11, 23)]
    [InlineData("one lump plate wire", "one", 1, 5, 11)]
    [InlineData("one lump plate wire", "lump", 1, 7, 17)]
    [InlineData("one lump plate wire", "plate", 2, 10, 19)]
    [InlineData("lump plate", "lump", 0, 1, 4)]
    [InlineData("lump plate", "plate", 1, 4, 6)]
    [InlineData("plate disc", "", 0, 2, 5)]
    [InlineData("plate disc", "disc", 0, 1, 4)]
    [InlineData("one blank", "", 1, 6, 12)]
    [InlineData("one two blank plate", "one", 1, 7, 16)]
    [InlineData("plate disc blank", "disc", 0, 1, 4)]
    public async Task A_STEP_holds_all_that_is_shown_and_says_what_is_hidden(string items, string hide, int solids, int faces, int edges)
    {
        var drawn = Hide(await Listed(items), hide);
        var hidden = hide.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var file = Exports.Write(drawn, ShapeFormat.Step, cancellationToken: Token);
        Assert.Equal((solids, faces, edges), Held(file));
        Assert.Equal(solids, file.Bodies);
        Said(file, hidden);
        if (hidden.Length > 0)
        {
            // Asked for, the hidden ones too: the same as with nothing hidden.
            Assert.Equal(Exports.Write(await Listed(items), ShapeFormat.Step, cancellationToken: Token).Data.Length,
                         Exports.Write(drawn, ShapeFormat.Step, withHidden: true, cancellationToken: Token).Data.Length);
        }

        if (items.Contains("one", StringComparison.Ordinal))
        {
            var turned = Exports.Write(Hide(await Turned(await Listed(items)), hide), ShapeFormat.Step, cancellationToken: Token);
            Assert.Equal((solids, faces, edges), Held(turned));
            Said(turned, hidden);
            // Turned only where a solid of the model's own is written, else said why not.
            var written = items.Split(' ').Except(hidden).Any(i => i is "one" or "two");
            Assert.Equal(written, turned.Turned);
            Assert.Equal(!written, turned.Warnings.Any(w => w.Code == "swarf.export-not-turned" && w.Message.Contains("every solid in it is hidden", StringComparison.Ordinal)));
        }
    }

    private static void Said(ShapeFile file, string[] hidden)
    {
        var said = file.Warnings.Where(w => w.Code == "swarf.export-hidden-left-out").ToList();
        Assert.Equal(hidden.Length > 0 ? 1 : 0, said.Count);
        Assert.All(hidden, h => Assert.Contains(h, said[0].Message, StringComparison.Ordinal));
        Assert.DoesNotContain(file.Warnings, w => w.Code == "swarf.export-sketch-left-out");
    }

    [Fact]
    public async Task The_print_checks_check_the_one_left_shown_of_two_that_show_the_same_solid()
    {
        var first = Item("one");
        var again = Make("op.move", ("shape", new NodeReference(first.Id))).WithName("again") with { Suppressed = true };
        var state = await Worked(Graph.Of(Make(Flow.List).WithName("all").WithBlocks(Block.Of("items", [first, again]))));
        Assert.True(PrintChecks.Run(Hide(state, "one"), Printer.Default, cancellationToken: Token).Finished);
    }

    // On its +X face the boxes stand 0 to 10 mm up. The sketch, drawn on the plane of their undersides about the origin, stands
    // on edge 5 mm up, and the helix, 8 mm out from the Z axis, reaches 3 mm below the bed, which is said.
    [Theory]
    [InlineData("")]
    [InlineData("one")]
    public async Task Turned_for_printing_the_sketch_and_the_curve_stay_where_they_are_beside_the_solids(string hide)
    {
        var file = Exports.Write(Hide(await Turned(await Listed("one two plate wire")), hide), ShapeFormat.Step, cancellationToken: Token);
        Assert.True(file.Turned);
        var read = Read(file);
        var sketch = Assert.Single(read.Faces(), f => Math.Abs(f.Area - 16) < 1e-6);
        Assert.Equal(5, sketch.Center().Z, 6);
        Assert.Equal(0, sketch.NormalAt().Z, 6);
        // Still in the middle of an underside: a 10 by 20 mm face of the box it was drawn on, wherever the turn put it.
        Assert.Contains(read.Faces(), f => Math.Abs(f.Area - 200) < 1e-6 && f.Center().DistanceTo(sketch.Center()) < 1e-6);
        Assert.Equal(0, read.Solids().Min(s => Boxes.Of(s).Box.Minimum.Z), 6);
        // The solids do rest on the face chosen, however low the helix hangs.
        Assert.Contains("resting on the bed", Assert.Single(file.Warnings, w => w.Code == "swarf.export-turned-for-print").Message, StringComparison.Ordinal);
        var below = Assert.Single(file.Warnings, w => w.Code == "swarf.export-beside-below-bed");
        Assert.StartsWith("Wire, a curve, reaches 3 mm below the bed", below.Message, StringComparison.Ordinal);
        Assert.Equal("Export as drawn.", below.Try); // no file is of a curve alone
    }

    [Theory]
    [InlineData("one plate", "one plate", ShapeFormat.Step, "swarf.export-all-hidden", "Every body")]
    [InlineData("plate disc", "plate disc", ShapeFormat.Step, "swarf.export-all-hidden", "Every body")]
    [InlineData("lump plate", "lump plate", ShapeFormat.Step, "swarf.export-all-hidden", "Every body")]
    [InlineData("one wire", "one", ShapeFormat.Step, "swarf.export-all-hidden", "Every solid")]
    [InlineData("one plate", "one", ShapeFormat.Stl, "swarf.export-all-hidden", "Every solid")]
    [InlineData("plate wire", "plate", ShapeFormat.Step, "swarf.export-all-hidden", "Every solid, mesh or sketch of what node 1 shows")]
    [InlineData("lump wire", "lump", ShapeFormat.Step, "swarf.export-all-hidden", "Every solid, mesh or sketch")]
    [InlineData("lump wire", "lump", ShapeFormat.Stl, "swarf.export-all-hidden", "Every solid or mesh")]
    [InlineData("one blank", "one", ShapeFormat.Step, "swarf.export-all-hidden", "Every body")]
    [InlineData("plate blank", "plate", ShapeFormat.Step, "swarf.export-all-hidden", "Every body")]
    [InlineData("wire", "", ShapeFormat.Step, "swarf.export-not-a-solid", "curves only")]
    [InlineData("wire wire2", "wire2", ShapeFormat.Step, "swarf.export-not-a-solid", "curves only")] // showing it would be no way out
    [InlineData("holes wire", "holes", ShapeFormat.Step, "swarf.export-all-hidden", "Every solid, mesh or sketch")]
    [InlineData("plate wire", "", ShapeFormat.Stl, "swarf.export-not-a-solid", "sketches or curves, not solids")]
    public async Task With_nothing_shown_that_the_file_holds_it_is_refused_in_true_words(string items, string hide, ShapeFormat format, string code, string words)
    {
        var state = Hide(await Listed(items), hide);
        var refused = Assert.Throws<ShapeExportException>(() => Exports.Write(state, format, cancellationToken: Token));
        Assert.Equal(code, refused.Code);
        Assert.Contains(words, refused.Message, StringComparison.Ordinal);
        Assert.Equal(code == "swarf.export-all-hidden", refused.Try?.Contains("Show all", StringComparison.Ordinal) ?? false);
    }

    // Points alone (hole centres) have no edges, and are still something drawn: a STEP holds them where they are shown.
    [Theory]
    [InlineData("one holes", "", 1, 2)]
    [InlineData("one two holes", "one", 1, 2)]
    [InlineData("one holes", "holes", 1, 0)]
    [InlineData("one holes", "one", 0, 2)]
    [InlineData("one holes blank", "blank", 1, 2)]
    public async Task A_sketch_of_points_alone_is_written_where_shown_and_said_where_hidden(string items, string hide, int solids, int points)
    {
        var hidden = hide.Split(' ', StringSplitOptions.RemoveEmptyEntries).Except(["blank"]).ToArray();
        foreach (var state in new[] { await Listed(items), await Turned(await Listed(items)) })
        {
            var file = Exports.Write(Hide(state, hide), ShapeFormat.Step, cancellationToken: Token);
            var read = Read(file);
            Assert.Equal((solids, (8 * solids) + points), (read.Solids().Count, read.Vertices().Count));
            Said(file, hidden);
        }
    }

    // Points in a sketch that has a face too: Kerf's STEP loses one that is in a compound within another beside a solid, and says
    // nothing (Kerf request 131), so each is looked for by its place.
    [Theory]
    [InlineData("mixed", "")]
    [InlineData("one mixed", "")]
    [InlineData("one two mixed", "one")]
    [InlineData("one mixed", "one")]
    [InlineData("mixed disc", "")]
    [InlineData("lump mixed", "")]
    [InlineData("one lump mixed", "")]
    [InlineData("one lump mixed", "lump")]
    public async Task A_sketchs_points_are_written_beside_its_face_and_beside_solids(string items, string hide)
    {
        var listed = await Listed(items);
        foreach (var state in items.Contains("one", StringComparison.Ordinal) ? new[] { listed, await Turned(listed) } : [listed])
        {
            var file = Exports.Write(Hide(state, hide), ShapeFormat.Step, cancellationToken: Token);
            var read = Read(file);
            var circle = read.Faces().First(f => Math.Abs(f.Area - (25 * Math.PI)) < 1e-6).Center();
            Assert.Equal(items.Split(' ').Except(hide.Split(' ')).Count(i => i is "one" or "two" or "lump"), read.Solids().Count);
            // 30.15 and 4.24 mm from the circle's middle, however the export was turned.
            foreach (var away in new[] { Math.Sqrt(909), Math.Sqrt(18) })
            {
                Assert.Contains(read.Vertices(), v => Math.Abs(v.Center().DistanceTo(circle) - away) < 1e-6);
            }
        }
    }

    // A sketch, or a solid, and a step after it switched off, which hands the very same one on: two bodies, each its own eye.
    [Theory]
    [InlineData("plate", 1, 7, 16)]
    [InlineData("one", 1, 7, 16)]
    public async Task Hiding_one_of_two_that_show_the_same_shape_leaves_the_other(string twice, int solids, int faces, int edges)
    {
        var first = Item(twice);
        var again = Make("op.move", ("shape", new NodeReference(first.Id))).WithName("again") with { Suppressed = true };
        var state = await Worked(Graph.Of(Make(Flow.List).WithName("all").WithBlocks(Block.Of("items", [first, again, Item(twice == "one" ? "plate" : "one")]))));
        var file = Exports.Write(Hide(state, twice), ShapeFormat.Step, cancellationToken: Token);
        Assert.Equal((solids, faces, edges), Held(file));
        Assert.StartsWith("1 body hidden", Assert.Single(file.Warnings, w => w.Code == "swarf.export-hidden-left-out").Message, StringComparison.Ordinal);
    }

    // A mesh shown with every solid hidden, turned: an STL holds it as drawn, said.
    [Fact]
    public async Task A_mesh_left_alone_by_hiding_the_solids_is_written_as_drawn()
    {
        var file = Exports.Write(Hide(await Turned(await Listed("one lump")), "one"), ShapeFormat.Stl, cancellationToken: Token);
        Assert.Equal((4, false), (file.Triangles, file.Turned));
        Assert.Contains("every solid in it is hidden", Assert.Single(file.Warnings, w => w.Code == "swarf.export-not-turned").Message, StringComparison.Ordinal);
    }

    // A sketch hidden or not, an STL says it holds none, and never that exporting the hidden bodies would add it.
    [Fact]
    public async Task A_hidden_sketch_is_said_left_out_of_an_STL_as_a_sketch()
    {
        var file = Exports.Write(Hide(await Listed("one plate"), "plate"), ShapeFormat.Stl, cancellationToken: Token);
        var said = Assert.Single(file.Warnings, w => w.Code == "swarf.export-sketch-left-out");
        Assert.Contains("(plate)", said.Message, StringComparison.Ordinal);
        Assert.StartsWith("Show what is hidden, and export as STEP", said.Try, StringComparison.Ordinal);
        Assert.DoesNotContain(file.Warnings, w => w.Code == "swarf.export-hidden-left-out");
    }

    // The mesh, 60 to 70 mm out along X, is beyond the boxes' +X side at 5 mm: below the bed with +X
    // down, above it with -X down. A STEP stands where an STL of the same export does, solids and mesh alike.
    [Theory]
    [InlineData(1, -65, "Lump, an imported mesh, reaches 65 mm below the bed")]
    [InlineData(-1, 65, null)] // above it, as a mesh on top of a solid is: a normal design, not said
    public async Task A_turned_STEP_is_set_down_by_its_solids_as_the_STL_is(int side, double low, string? words)
    {
        var state = await Turned(await Listed("lump one two plate"), side);
        var step = Exports.Write(state, ShapeFormat.Step, cancellationToken: Token);
        var stl = Exports.Write(state, ShapeFormat.Stl, cancellationToken: Token);
        Assert.True(step.Turned && stl.Turned);

        var solids = Read(step).Solids();
        var mesh = Assert.Single(solids, s => s.Faces().Count == 4);
        var boxes = solids.Where(s => s.Faces().Count == 6).Select(s => Boxes.Of(s).Box).ToList();
        Assert.Equal(2, boxes.Count);
        Assert.All(boxes, b => Assert.Equal((0.0, 10.0), (Math.Round(b.Minimum.Z, 6) + 0.0, Math.Round(b.Maximum.Z, 6))));
        Assert.Equal(low, Boxes.Of(mesh).Box.Minimum.Z, 4);

        // The STL's triangles, in the list's order: the mesh's 4, then 12 of each box.
        float[] Zs(int from, int count) => [.. Enumerable.Range(from, count).SelectMany(t => Enumerable.Range(0, 3).Select(k =>
            BinaryPrimitives.ReadSingleLittleEndian(stl.Data.AsSpan(84 + (50 * t) + 20 + (12 * k)))))];
        Assert.Equal((Boxes.Of(mesh).Box.Minimum.Z, Boxes.Of(mesh).Box.Maximum.Z), (Zs(0, 4).Min(), Zs(0, 4).Max()), Near);
        Assert.Equal((0, 10), (Zs(4, 24).Min(), Zs(4, 24).Max()), Near);

        Assert.Contains("the solids resting on the bed", Assert.Single(step.Warnings, w => w.Code == "swarf.export-turned-for-print").Message, StringComparison.Ordinal);
        foreach (var file in new[] { step, stl })
        {
            var said = file.Warnings.Where(w => w.Code.StartsWith("swarf.export-mesh-", StringComparison.Ordinal)).ToList();
            Assert.Equal(words is null ? [] : ["swarf.export-mesh-below-bed"], said.Select(w => w.Code));
            Assert.All(said, w => Assert.StartsWith(words!, w.Message, StringComparison.Ordinal));
        }
    }

    private static readonly IEqualityComparer<(double, double)> Near = EqualityComparer<(double, double)>.Create(
        (a, b) => Math.Abs(a.Item1 - b.Item1) < 1e-4 && Math.Abs(a.Item2 - b.Item2) < 1e-4, _ => 0);
}
