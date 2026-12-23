using Kerf.Exchange;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Mirror and the patterns given what an import brings in (D19): a STEP's solid is a solid like any other, so it is
/// mirrored and patterned; an imported drawing's sketch is a path to pattern along and has a plane to mirror about; a
/// mesh is refused in words, as every operation that makes a solid refuses one, since a pattern or a mirror joins, cuts
/// or intersects its copies, which a mesh can't take part in (Kerf request 38), and there is Mesh to solid for it.
/// </summary>
public sealed class AboutAnythingImportTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(params Node[] nodes) =>
        await new Evaluator { Caches = false }.Evaluate(Graph.Of(nodes), TestContext.Current.CancellationToken);

    private static byte[] Step(IShape shape)
    {
        using var stream = new MemoryStream();
        Assert.True(Exporters3D.ExportStep(shape, stream, StepWriteOptions.Default with { Timestamp = "2026-11-22T00:00:00" }).IsSuccess);
        return stream.ToArray();
    }

    private static Node Imported(string operation, string name, byte[] bytes) =>
        Graphs.Node.Create(operation, 1, ("file", new Literal(ImportFiles.Embedded(name, bytes))));

    // A closed 2 mm square, in millimetres, as ImportTests draws it.
    private const string Square = "0\r\nSECTION\r\n2\r\nHEADER\r\n9\r\n$INSUNITS\r\n70\r\n4\r\n0\r\nENDSEC\r\n0\r\nSECTION\r\n2\r\nENTITIES\r\n" +
                                  "0\r\nLWPOLYLINE\r\n8\r\n0\r\n90\r\n4\r\n70\r\n1\r\n10\r\n0\r\n20\r\n0\r\n10\r\n2\r\n20\r\n0\r\n10\r\n2\r\n20\r\n2\r\n10\r\n0\r\n20\r\n2\r\n" +
                                  "0\r\nENDSEC\r\n0\r\nEOF\r\n";

    [Fact]
    public async Task A_STEP_solid_is_mirrored_and_patterned_as_any_solid_is()
    {
        // Kerf's box 10 × 20 × 30 from the origin, through a STEP file: mirrored about YZ it runs −10 to 0; three in a
        // row 10 apart along X make one bar 30 long, 18,000 mm³.
        var step = Imported(BuiltIn.ImportStepId, "box.step", Step(global::Kerf.Construction.Primitives.Box(10, 20, 30).Value.Shape));
        var mirror = Graphs.Node.Create("op.mirror", 1, ("shape", Ref(step)), ("plane", PlaneOf("YZ")));
        var row = Graphs.Node.Create("op.pattern-line", 1, ("shape", Ref(step)), ("count", Plain(3)), ("spacing", Mm(10)));
        var results = await Run(step, mirror, row);
        var mirrored = Assert.IsType<PartValue>(results[mirror.Id]).Part.Shape.Bounds().Value;
        var box = ((Shape)Assert.IsType<PartValue>(results[step.Id]).Part).Bounds().Value;
        Assert.Equal(-box.Maximum.X, mirrored.Minimum.X, 6);
        Assert.Equal(-box.Minimum.X, mirrored.Maximum.X, 6);
        Assert.Equal(18000, ((Shape)Assert.IsType<PartValue>(results[row.Id]).Part).Volume, 6);
    }

    [Fact]
    public async Task An_imported_drawing_is_a_path_to_pattern_along_and_a_plane_to_mirror_about()
    {
        // The square's outline, 8 mm round, closed: four pins spread evenly round it land on its four corners.
        var drawing = Imported(BuiltIn.ImportDrawingId, "square.dxf", System.Text.Encoding.ASCII.GetBytes(Square));
        var pin = Graphs.Node.Create("part.box", 1, ("length", Mm(0.5)), ("width", Mm(0.5)), ("height", Mm(0.5)), ("align", Choice("centre")));
        var round = Graphs.Node.Create("op.pattern-path", 1, ("shape", Ref(pin)), ("path", Ref(drawing)), ("count", Plain(4)));
        var plane = Graphs.Node.Create("plane.of-sketch", 1, ("sketch", Ref(drawing)));
        var lifted = Graphs.Node.Create("op.move", 1, ("shape", Ref(pin)), ("by", Vector(0, 0, 3)));
        var mirror = Graphs.Node.Create("op.mirror", 1, ("shape", Ref(lifted)), ("plane", Ref(plane)));
        var results = await Run(drawing, pin, round, plane, lifted, mirror);

        var pins = Assert.IsType<PartValue>(results[round.Id]).Part;
        Assert.Equal(4, pins.Solids().Count);
        Assert.Equal(4 * 0.125, ((Shape)pins).Volume, 9);
        var corners = pins.Solids().Select(s => s.Bounds().Value).Select(b => (Math.Round((b.Minimum.X + b.Maximum.X) / 2, 6), Math.Round((b.Minimum.Y + b.Maximum.Y) / 2, 6))).ToHashSet();
        // Moved by where each corner is from the outline's start: the four positions are a 2 mm square's corners, shifted
        // so the first pin (the solid itself) stays at the origin.
        var xs = corners.Select(c => c.Item1).Distinct().Order().ToList();
        var ys = corners.Select(c => c.Item2).Distinct().Order().ToList();
        Assert.Equal(2, xs[^1] - xs[0], 6);
        Assert.Equal(2, ys[^1] - ys[0], 6);
        Assert.Contains((0.0, 0.0), corners);

        // The drawing lies on XY: a pin lifted to z = 3 mirrors to z = −3.
        var mirrored = Assert.IsType<PartValue>(results[mirror.Id]).Part.Shape.Bounds().Value;
        Assert.Equal(-3, (mirrored.Minimum.Z + mirrored.Maximum.Z) / 2, 6);
    }

    [Fact]
    public async Task A_mesh_is_mirrored_and_patterned_as_its_solid()
    {
        // C28 as the owner ruled on 4 December 2026: a closed mesh is copied as the solid it bounds, where it was refused.
        var mesh = Imported(BuiltIn.ImportMeshId, "box.stl", ImportTests.BoxStl());
        var path = Sketch("line a (0, 0) (40, 0)\nfix a");
        foreach (var node in new[]
                 {
                     Graphs.Node.Create("op.mirror", 1, ("shape", Ref(mesh))),
                     Graphs.Node.Create("op.pattern-line", 1, ("shape", Ref(mesh))),
                     Graphs.Node.Create("op.pattern-circle", 1, ("shape", Ref(mesh))),
                     Graphs.Node.Create("op.pattern-path", 1, ("shape", Ref(mesh)), ("path", Ref(path))),
                 })
        {
            var made = (await Run(mesh, path, node))[node.Id];
            Assert.True(made is PartValue, $"{node.Operation}: {made.Summary}");
        }

        // An open one is refused on the copying node, in words that name the mesh and say why.
        var open = Imported(BuiltIn.ImportMeshId, "open.stl", ImportTests.BoxStl(without: 2));
        var mirror = Graphs.Node.Create("op.mirror", 1, ("shape", Ref(open)));
        var refused = Assert.IsType<ErrorValue>((await Run(open, mirror))[mirror.Id]);
        Assert.Equal("swarf.mesh-open", refused.Code);
        Assert.StartsWith("Mirror can't take the mesh node 1 (open.stl) as a solid: it isn't closed", refused.Message, StringComparison.Ordinal);
    }
}
