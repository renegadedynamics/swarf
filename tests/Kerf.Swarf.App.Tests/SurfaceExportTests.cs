using System.Buffers.Binary;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A list of a solid, an imported mesh, a sketch, a curve and a surface, in every combination: a STEP and a BREP hold all that
/// was in it, and a mesh format what has a volume, the rest said by name; nothing is ever left out without a word.
/// </summary>
public sealed class SurfaceExportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly string[] Kinds = ["solid", "mesh", "sketch", "curve", "surface"];

    public static TheoryData<int> Mixes => [.. Enumerable.Range(1, (1 << Kinds.Length) - 1)];

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Argument At(double x, double y, double z) => Literals.Vector(Mm(x), Mm(y), Mm(z));

    private static Node Make(string operation, params (string, Argument)[] arguments) => Node.Create(operation, Registry.Default.Find(operation)!.Version, arguments);

    private static Node Line(double y, double z, double length = 10) => Make("curve.line", ("start", At(30, y, z)), ("end", At(30 + length, y, z)));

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

    private static async Task<AppState> State(Graph graph)
    {
        var results = await new Core.Evaluation.Evaluator().Evaluate(graph, Token);
        Assert.DoesNotContain(results.Values, v => v is ErrorValue);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    private static async Task<AppState> Mixed(IReadOnlyList<string> kinds, double sheet = 0)
    {
        var through = Make(Flow.List).WithName("through").WithBlocks(Block.Of("items", Line(0, sheet), Line(0, sheet + 20)));
        var items = kinds.Select(k => k switch
        {
            "solid" => Make("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10))).WithName("block"),
            "mesh" => Make(BuiltIn.ImportMeshId, ("file", new Literal(ImportFiles.Embedded("lump.stl", Tetrahedron())))).WithName("lump"),
            "sketch" => Make("sketch.superellipse").WithName("plate"),
            "curve" => Line(50, 0, 7).WithName("wire"),
            _ => Make("op.surface-loft", ("sections", new NodeReference(through.Id))).WithName("skin"),
        }).ToArray();
        return await State(Graph.Of(through, Make(Flow.List).WithName("all").WithBlocks(Block.Of("items", items))));
    }

    [Theory]
    [MemberData(nameof(Mixes))]
    public async Task An_exact_file_holds_everything_in_the_list(int mix)
    {
        var kinds = Kinds.Where((_, n) => (mix & (1 << n)) != 0).ToList();
        var state = await Mixed(kinds);
        foreach (var format in new[] { ShapeFormat.Step, ShapeFormat.Brep })
        {
            if (kinds is ["curve"])
            {
                var refused = Assert.Throws<ShapeExportException>(() => Exports.Write(state, format, cancellationToken: Token));
                Assert.DoesNotContain("hidden", refused.Message, StringComparison.Ordinal);
                Assert.Contains("curve", refused.Message, StringComparison.Ordinal);
                continue;
            }

            var file = Exports.Write(state, format, cancellationToken: Token);
            using var stream = new MemoryStream(file.Data);
            var read = format == ShapeFormat.Step ? Importers.ImportStep(stream, cancellationToken: Token) : Importers.ImportBrep(stream, cancellationToken: Token);
            Assert.True(read.IsSuccess, read.Error?.Message);
            var faces = (kinds.Contains("solid") ? 6 : 0) + (kinds.Contains("mesh") ? 4 : 0) + (kinds.Contains("sketch") ? 1 : 0) + (kinds.Contains("surface") ? 1 : 0);
            var solids = kinds.Count(k => k is "solid" or "mesh");
            Assert.Equal((format, solids, faces), (format, read.Value.Solids().Count, read.Value.Faces().Count));
            Assert.Equal(solids, file.Bodies);
            Assert.Equal(kinds.Contains("curve"), read.Value.Edges().Any(e => Math.Abs(e.Length - 7) < 1e-9));
        }
    }

    [Theory]
    [MemberData(nameof(Mixes))]
    public async Task A_mesh_file_says_what_it_leaves_out_and_never_that_anything_is_hidden(int mix)
    {
        var kinds = Kinds.Where((_, n) => (mix & (1 << n)) != 0).ToList();
        var state = await Mixed(kinds);
        Dictionary<string, string> names = new() { ["sketch"] = "plate", ["curve"] = "wire", ["surface"] = "skin" };
        foreach (var format in new[] { ShapeFormat.Stl, ShapeFormat.ThreeMf, ShapeFormat.Gltf })
        {
            if (kinds.Any(k => k is "solid" or "mesh"))
            {
                var file = Exports.Write(state, format, cancellationToken: Token);
                Assert.Equal(kinds.Count(k => k is "solid" or "mesh"), file.Bodies);
                var said = string.Join(" ", file.Warnings.Concat(file.Noted).Select(w => w.Message));
                Assert.All(names, n => Assert.Equal(kinds.Contains(n.Key), said.Contains(n.Value, StringComparison.Ordinal)));
            }
            else
            {
                var refused = Assert.Throws<ShapeExportException>(() => Exports.Write(state, format, cancellationToken: Token));
                Assert.DoesNotContain("hidden", refused.Message, StringComparison.Ordinal);
                Assert.All(kinds, k => Assert.Contains(k, refused.Message, StringComparison.Ordinal));
                Assert.False(string.IsNullOrEmpty(refused.Try));
            }
        }
    }

    // A sheet hanging 38 mm below the box it is beside, once the box's own underside is on the bed: written there, and said.
    [Fact]
    public async Task Turned_for_printing_a_surface_below_the_bed_is_said()
    {
        foreach (var (sheet, below) in new[] { (-38.0, true), (0.0, false) })
        {
            var state = await Mixed(["solid", "sketch", "surface"], sheet);
            var printed = PrintFace.Printed(state)!.Value.Shape;
            var faces = printed.Faces();
            var put = PrintFace.PutOnBed(state, printed, Enumerable.Range(0, faces.Count).Where(i => faces[i].NormalAt().Z < -0.99).MinBy(i => faces[i].Center().Z));
            Assert.Null(put.Refusal);
            var file = Exports.Write(await State(put.Graph), ShapeFormat.Step, cancellationToken: Token);
            Assert.True(file.Turned);
            var read = Importers.ImportStep(new MemoryStream(file.Data), cancellationToken: Token).Value;
            Assert.Equal(8, read.Faces().Count); // the sketch is not lost for the turn
            var said = file.Warnings.Concat(file.Noted).Where(w => w.Code == "swarf.export-beside-below-bed").ToList();
            Assert.Equal(below, said.Any(w => w.Message.Contains("skin", StringComparison.OrdinalIgnoreCase) && w.Message.Contains("38", StringComparison.Ordinal)));
        }
    }
}
