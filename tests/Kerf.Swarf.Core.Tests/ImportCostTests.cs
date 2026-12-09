using Kerf.Exchange;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Kerf.Modeling;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using Kerf.Topology;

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
                var triangles = MeshImport.Of(read.Value.SingleFace());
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
                var solid = MeshTaken.Of(sound, null, null);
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
            var boxes = Enumerable.Range(0, count).Select(i => (Kerf.Topology.Shape)(Solid)global::Kerf.Construction.Primitives.Box(10, 10, 10).Value.Shape.Moved(Placement.Translation(new Kerf.Geometry.Vector3D(15 * i, 0, 0)))).ToList();
            using var stream = new MemoryStream();
            Exporters3D.ExportStep(new Part(boxes), stream, StepWriteOptions.Default with { Timestamp = "2026-11-22T00:00:00" }, Token);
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

    /// <summary>
    /// The reviews' drawings, timed: what is refused and what comes in, with the memory allocated and how soon a run asked to
    /// stop stops. Written to swarf-import-drawings.txt in the temporary folder. The checks that hold these bounds count work,
    /// not time (<see cref="ImportPaintTests"/>, <see cref="ImportOverlapTests"/>).
    /// </summary>
    [Fact]
    public void Drawings()
    {
        if (!On)
        {
            return;
        }

        static string Svg(string body, double size = 100) => string.Create(CultureInfo.InvariantCulture,
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{size}mm\" height=\"{size}mm\" viewBox=\"0 0 {size} {size}\">{body}</svg>");
        static string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);
        static string StarD(int n, double cx = 50)
        {
            var step = (n / 2) - 1;
            return "M" + string.Concat(Enumerable.Range(0, n + 1).Select(i => 2 * Math.PI * (i * step % n) / n).Select(a => $" {N(cx + (40 * Math.Cos(a)))},{N(50 + (40 * Math.Sin(a)))}")) + " Z";
        }

        var qr = new List<(int I, int J)>();
        for (var i = 0; i < 60 && qr.Count < 986; i++)
        {
            for (var j = 0; j < 60 && qr.Count < 986; j++)
            {
                if (((i * 7) + (j * 13) + (i * j)) % 5 < 3)
                {
                    qr.Add((i, j));
                }
            }
        }

        var rings = new StringBuilder("0\r\nSECTION\r\n2\r\nENTITIES\r\n");
        for (var i = 1; i <= 6_000; i++)
        {
            rings.Append(CultureInfo.InvariantCulture, $"0\r\nCIRCLE\r\n10\r\n0\r\n20\r\n0\r\n40\r\n{N(i * 0.01)}\r\n");
        }

        rings.Append("0\r\nENDSEC\r\n0\r\nEOF\r\n");
        var cases = new List<(string Name, Func<CancellationToken, DrawingData> Read)>
        {
            ("a filled star of 1,999 lines", t => SvgReader.Read(Encoding.UTF8.GetBytes(Svg($"<path d=\"{StarD(1_999)}\"/>")), t)),
            ("400 overlapping circles in one path", t => SvgReader.Read(Encoding.UTF8.GetBytes(Svg("<path d=\"" + string.Concat(Enumerable.Range(0, 400).Select(i => $"M{N(30 + (i * 0.05))},50 a10,10 0 1,0 20,0 a10,10 0 1,0 -20,0 ")) + "\"/>")), t)),
            ("50 stars of 399 lines", t => SvgReader.Read(Encoding.UTF8.GetBytes(Svg(string.Concat(Enumerable.Range(0, 50).Select(i => $"<path d=\"{StarD(399, 10 + (i * 1.5))}\"/>")))), t)),
            ("2,000 overlapping circles, each its own", t => SvgReader.Read(Encoding.UTF8.GetBytes(Svg(string.Concat(Enumerable.Range(0, 2_000).Select(i => $"<circle cx=\"{N(40 + (i * 0.01))}\" cy=\"50\" r=\"10\"/>")))), t)),
            ("a DXF of 6,000 concentric circles", t => DxfReader.Read(Encoding.ASCII.GetBytes(rings.ToString()), null, t)),
            ("500 letters, each with its counter", t => SvgReader.Read(Encoding.UTF8.GetBytes(Svg(string.Concat(Enumerable.Range(0, 500).Select(i => (X: i % 25 * 5.0, Y: i / 25 * 5.0)).Select(p => $"<path d=\"M{N(p.X)} {N(p.Y)} h4 v4 h-4 Z M{N(p.X + 1)} {N(p.Y + 1)} v2 h2 v-2 Z\"/>")), 200)), t)),
            ("a QR code of 986 squares as rectangles", t => SvgReader.Read(Encoding.UTF8.GetBytes(Svg(string.Concat(qr.Select(c => $"<rect x=\"{c.I}\" y=\"{c.J}\" width=\"1\" height=\"1\"/>")))), t)),
            ("a QR code of 986 squares in one path", t => SvgReader.Read(Encoding.UTF8.GetBytes(Svg("<path d=\"" + string.Concat(qr.Select(c => $"M{c.I} {c.J} h1 v1 h-1 Z ")) + "\"/>")), t)),
            ("a chain of 300 circles", t => SvgReader.Read(Encoding.UTF8.GetBytes(Svg(string.Concat(Enumerable.Range(0, 300).Select(i => $"<circle cx=\"{N(5 + (i * 1.8))}\" cy=\"50\" r=\"1\"/>")), 600)), t)),
            // The worst accepted: the most shapes united in one piece, and another making up the drawing's most.
            ("chains of 1,000 and 200 circles", t => SvgReader.Read(Encoding.UTF8.GetBytes(Svg(string.Concat(new[] { 1_000, 200 }
                .SelectMany((n, c) => Enumerable.Range(0, n).Select(i => $"<circle cx=\"{N(5 + (i * 1.8))}\" cy=\"{N(10 + (c * 10))}\" r=\"1\"/>"))), 2_000)), t)),
            ("a grille of 40 thin outlines crossing", t => SvgReader.Read(Encoding.UTF8.GetBytes(Svg(string.Concat(Enumerable.Range(0, 20).Select(i =>
                $"<rect x=\"{N(5 + (i * 4.5))}\" y=\"5\" width=\"1\" height=\"90\" fill=\"none\" stroke=\"black\"/><rect x=\"5\" y=\"{N(5 + (i * 4.5))}\" width=\"90\" height=\"1\" fill=\"none\" stroke=\"black\"/>")))), t)),
        };
        var said = new Said(Path.Combine(Path.GetTempPath(), "swarf-import-drawings.txt"));
        foreach (var (name, read) in cases)
        {
            GC.Collect();
            var before = GC.GetTotalAllocatedBytes(true);
            var clock = Stopwatch.StartNew();
            var counts = new ImportCounts();
            var value = DrawingSketch.Build(read(Token), "t", Token, counts: counts);
            var (ms, mb) = (clock.ElapsedMilliseconds, (GC.GetTotalAllocatedBytes(true) - before) >> 20);
            using var stop = new CancellationTokenSource(50);
            clock.Restart();
            string stopped;
            try
            {
                stopped = DrawingSketch.Build(read(stop.Token), "t", stop.Token) is ErrorValue ? "refused first" : "made first";
            }
            catch (OperationCanceledException)
            {
                stopped = "stopped";
            }

            said.AppendLine(CultureInfo.InvariantCulture,
                $"{name}: {(value is ErrorValue e ? e.Code : value.Summary)}, {ms} ms, {mb} MB allocated, {counts.Comparisons:N0} comparisons, {counts.KerfCalls} Kerf calls; asked to stop at 50 ms: {stopped} at {clock.ElapsedMilliseconds} ms");
        }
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
