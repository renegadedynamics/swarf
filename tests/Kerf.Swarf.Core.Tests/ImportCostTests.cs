using System.Diagnostics;
using System.Globalization;
using System.Text;
using Kerf.Modeling;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What importing large files costs, measured (C28): a report, not a check, off unless <c>SWARF_IMPORT_COST=1</c>, as the
/// times depend on the machine. Each figure is written to the test's output.
/// </summary>
public sealed class ImportCostTests
{
    private static bool On => Environment.GetEnvironmentVariable("SWARF_IMPORT_COST") == "1";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A binary STL of a closed grid of quads on a box's six faces, n × n each: 12·n² triangles.</summary>
    internal static byte[] Grid(int n)
    {
        var tris = new List<float[]>();
        void Face(Func<double, double, (double, double, double)> at, bool flip)
        {
            for (var i = 0; i < n; i++)
            {
                for (var j = 0; j < n; j++)
                {
                    var (a, b, c, d) = (at((double)i / n, (double)j / n), at((double)(i + 1) / n, (double)j / n), at((double)(i + 1) / n, (double)(j + 1) / n), at((double)i / n, (double)(j + 1) / n));
                    foreach (var t in flip ? new[] { new[] { a, c, b }, new[] { a, d, c } } : new[] { new[] { a, b, c }, new[] { a, c, d } })
                    {
                        tris.Add([.. t.SelectMany(p => new[] { (float)(p.Item1 * 100), (float)(p.Item2 * 100), (float)(p.Item3 * 100) })]);
                    }
                }
            }
        }

        Face((u, v) => (u, v, 0), true);
        Face((u, v) => (u, v, 1), false);
        Face((u, v) => (u, 0, v), false);
        Face((u, v) => (u, 1, v), true);
        Face((u, v) => (0, u, v), true);
        Face((u, v) => (1, u, v), false);
        using var s = new MemoryStream();
        using var w = new BinaryWriter(s);
        w.Write(new byte[80]);
        w.Write((uint)tris.Count);
        foreach (var t in tris)
        {
            w.Write(0f);
            w.Write(0f);
            w.Write(0f);
            foreach (var x in t)
            {
                w.Write(x);
            }

            w.Write((ushort)0);
        }

        return s.ToArray();
    }

    // A file as a head gives it, read from a path: no limit on keeping it in the document applies.
    private static async Task<Value> Imported(string operation, string name, byte[] bytes)
    {
        var hash = ImportFiles.Hash(bytes);
        var file = new FileValue(name, hash, bytes.Length) { Path = name, Read = new FileRead(bytes, hash, null, name) };
        var node = Graphs.Node.Create(operation, 1, ("file", new Graphs.Literal(file)));
        return (await new Evaluation.Evaluator { Caches = false }.Evaluate(Graphs.Graph.Of(node), Token))[node.Id];
    }

    [Fact]
    public async Task Costs()
    {
        if (!On)
        {
            return;
        }

        var said = new Said(Path.Combine(Path.GetTempPath(), "swarf-import-costs.txt"));
        foreach (var n in new[] { 30, 31, 128, 290 })
        {
            var stl = Grid(n);
            said.AppendLine(CultureInfo.InvariantCulture, $"STL of n {n}: starting");
            var clock = Stopwatch.StartNew();
            var read = Importers.ImportStl(new MemoryStream(stl), cancellationToken: Token);
            said.AppendLine(CultureInfo.InvariantCulture, $"  Kerf's read: {clock.ElapsedMilliseconds} ms");
            if (read.IsSuccess)
            {
                clock.Restart();
                var triangles = MeshImport.Of(read.Value);
                said.AppendLine(CultureInfo.InvariantCulture, $"  triangles: {clock.ElapsedMilliseconds} ms");
                clock.Restart();
                MeshHealth.Of(triangles, "mm", Token);
                said.AppendLine(CultureInfo.InvariantCulture, $"  health: {clock.ElapsedMilliseconds} ms");
            }

            clock.Restart();
            var mesh = await Imported(BuiltIn.ImportMeshId, "grid.stl", stl);
            said.AppendLine(CultureInfo.InvariantCulture, $"STL {12 * n * n:N0} triangles, {stl.Length / 1e6:0.0} MB: {clock.ElapsedMilliseconds} ms, {mesh.Summary} {(mesh as ErrorValue)?.Detail}");
            if (n == 31 && mesh is MeshValue sound)
            {
                said.AppendLine("  Mesh to solid: starting");
                clock.Restart();
                var solid = MeshImport.ToSolid(sound, Token);
                said.AppendLine(CultureInfo.InvariantCulture, $"  Mesh to solid of {12 * n * n:N0} triangles: {clock.ElapsedMilliseconds} ms, {solid.Summary}");
            }
        }

        // The review's case: thirty nodes naming one 20 MB file, read once and shared, worked out once (the cache's key is
        // the content's hash, so every node shares the one mesh).
        {
            var folder = Directory.CreateTempSubdirectory("swarf-cost-").FullName;
            try
            {
                var stl = Grid(180);
                await File.WriteAllBytesAsync(Path.Combine(folder, "big.stl"), stl, Token);
                var nodes = Enumerable.Range(0, 30).Select(_ => Graphs.Node.Create(BuiltIn.ImportMeshId, 1,
                    ("file", new Graphs.Literal(new FileValue("big.stl", "sha256:" + new string('0', 64), stl.Length) { Path = "big.stl" })))).ToArray();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                var before = GC.GetTotalMemory(forceFullCollection: true);
                var clock = Stopwatch.StartNew();
                var graph = ImportFiles.Load(Graphs.Graph.Of(nodes), folder, Token);
                var evaluator = new Evaluation.Evaluator();
                var results = await evaluator.Evaluate(graph, Token);
                var after = GC.GetTotalMemory(forceFullCollection: true);
                said.AppendLine(CultureInfo.InvariantCulture,
                    $"30 nodes naming one {stl.Length / 1e6:0.0} MB STL: {clock.ElapsedMilliseconds} ms, {(after - before) / 1e6:0} MB held, {evaluator.Computations} computations, {results.Values.OfType<MeshValue>().Count()} meshes");
                GC.KeepAlive(graph);
                GC.KeepAlive(results);
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        // A STEP of many filleted boxes in a row, by Kerf's writer.
        foreach (var count in new[] { 10, 200 })
        {
            var boxes = Enumerable.Range(0, count).Select(i => (Kerf.Topology.Shape)Kerf.Topology.Solid.MakeBox(10, 10, 10).Moved(new Location(new Kerf.Geometry.Vector3D(15 * i, 0, 0)))).ToList();
            using var stream = new MemoryStream();
            Exporters3D.ExportStep(new Part(boxes), stream, StepExportOptions.Default with { Timestamp = "2026-11-22T00:00:00" }, Token);
            var step = stream.ToArray();
            var clock = Stopwatch.StartNew();
            var value = await Imported(BuiltIn.ImportStepId, "row.step", step);
            said.AppendLine(CultureInfo.InvariantCulture, $"STEP of {count} solids, {step.Length / 1e6:0.00} MB: {clock.ElapsedMilliseconds} ms, {value.Summary}");
        }

        // An SVG logo of 2,000 cubic Béziers: 500 circles of four each.
        var svg = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"500mm\" height=\"500mm\" viewBox=\"0 0 500 500\">");
        for (var i = 0; i < 500; i++)
        {
            var (x, y, r) = (10 + (20 * (i % 25)), 10 + (20 * (i / 25)), 8.0);
            var k = 0.5523 * r;
            svg.Append(CultureInfo.InvariantCulture, $"<path d=\"M{x + r},{y} C{x + r},{y + k} {x + k},{y + r} {x},{y + r} C{x - k},{y + r} {x - r},{y + k} {x - r},{y} C{x - r},{y - k} {x - k},{y - r} {x},{y - r} C{x + k},{y - r} {x + r},{y - k} {x + r},{y} Z\"/>");
        }

        svg.Append("</svg>");
        var started = Stopwatch.StartNew();
        var logo = await Imported(BuiltIn.ImportDrawingId, "logo.svg", Encoding.UTF8.GetBytes(svg.ToString()));
        said.AppendLine(CultureInfo.InvariantCulture, $"SVG of 2,000 Béziers: {started.ElapsedMilliseconds} ms, {logo.Summary}");
        await Task.CompletedTask;
    }

    // Each figure written as it is measured, so a long or stuck step shows where it got to.
    private sealed class Said
    {
        private readonly string _path;

        public Said(string path)
        {
            _path = path;
            File.WriteAllText(path, "");
        }

        public void AppendLine(IFormatProvider culture, FormattableString line) => File.AppendAllText(_path, line.ToString(culture) + Environment.NewLine);

        public void AppendLine(string line) => File.AppendAllText(_path, line + Environment.NewLine);
    }
}
