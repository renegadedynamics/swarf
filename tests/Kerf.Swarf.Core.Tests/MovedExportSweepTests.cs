using Kerf.Geometry;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.MovedExportSweepTests;
using static Kerf.Swarf.Core.Tests.S;
using Shape = Kerf.Topology.Shape;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The guard for Kerf request 47 (23 November 2026). To every kept file whose result is a solid, a Rotate then a Move, a
/// Move then a Rotate, a Rotate about an axis beside the origin, and a Rotate and a Move then a Join to itself moved 1 mm
/// are appended in turn. Its STL and 3MF must then be closed wherever its baseline's are (the unmoved part; for the Join,
/// the same parts joined where they were drawn and then turned and moved), with the same triangle count and the volume
/// within the document's tolerance; and the exported program's result must write the app's STL byte for byte wherever the
/// unmoved part's program does. And every kept solid's mesh, and its turned and moved ones, are what the exact weld gave
/// wherever that was closed: Kerf's shared points change nothing else. <c>SWARF_EXPORT_ALL=1</c> runs every kept file; the
/// ordinary run a fixed sample, every tenth, and the kept files that are a Join of moved parts (the case request 47 was
/// found on) or threaded (a thread's tools are moved before they are cut or joined).
/// </summary>
[Kerf.Swarf.Tests.RunsLong(132, "Each threaded file's placements mesh its thread again: up to 1 min 20 s a case on a loaded machine (24 November 2026).")]
public sealed class MovedExportSweepTests(ITestOutputHelper output)
{
    internal static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    // The placements appended after the graph's result, each a name, its nodes, and the nodes of the baseline it is held
    // to (none: the unmoved part).
    internal static IEnumerable<(string Label, Node[] Nodes, Node[]? Baseline)> Placements(Node last)
    {
        var turned = Node("op.rotate", ("shape", Ref(last)), ("axis", AxisOf("X")), ("angle", Deg(90)));
        var up = Node("op.move", ("shape", Ref(turned)), ("by", Vector(0, 0, 10)));
        yield return ("turned about X, then moved up", [turned, up], null);
        var moved = Node("op.move", ("shape", Ref(last)), ("by", Vector(0, 0, 10)));
        yield return ("moved up, then turned about X", [moved, Node("op.rotate", ("shape", Ref(moved)), ("axis", AxisOf("X")), ("angle", Deg(90)))], null);
        var beside = Node("axis.through", ("axis", AxisOf("Y")), ("point", Vector(10, 0, 5)));
        yield return ("turned about an axis beside it", [beside, Node("op.rotate", ("shape", Ref(last)), ("axis", Ref(beside)), ("angle", Deg(90)))], null);

        // A part turned, moved into place and joined (here to itself 1 mm along Z), held to the same parts joined where
        // they were drawn (the copy 1 mm along Y, which the quarter turn about X takes to Z) and then turned and moved.
        var t2 = Node("op.rotate", ("shape", Ref(last)), ("axis", AxisOf("X")), ("angle", Deg(90)));
        var u2 = Node("op.move", ("shape", Ref(t2)), ("by", Vector(0, 0, 10)));
        var copy = Node("op.move", ("shape", Ref(u2)), ("by", Vector(0, 0, 1)));
        var drawnCopy = Node("op.move", ("shape", Ref(last)), ("by", Vector(0, 1, 0)));
        var drawnJoin = Node("op.join", ("target", Ref(last)), ("tool", Ref(drawnCopy)));
        var t3 = Node("op.rotate", ("shape", Ref(drawnJoin)), ("axis", AxisOf("X")), ("angle", Deg(90)));
        yield return ("turned, moved, then joined to itself moved 1 mm",
                      [t2, u2, copy, Node("op.join", ("target", Ref(u2)), ("tool", Ref(copy)))],
                      [drawnCopy, drawnJoin, t3, Node("op.move", ("shape", Ref(t3)), ("by", Vector(0, 0, 10)))]);
    }

    internal sealed record Case(string Label, Graph Graph, ShapeFile Stl, string? Code);

    // The run's cases (24 November 2026). All in one test took six minutes: past the run's two-minute hang limit once it
    // was the last test still running, so the run was aborted with the test unfinished, and its process went on working
    // with nothing to report to. A threaded file is most of that, as each of its programs cuts its thread again (3 to 4 s
    // apiece compiled and run) and each placement meshes it twice: an M8 bolt took two minutes on its own. So every kept
    // file without a thread is one case (under half a minute), and each threaded one is a case of its own, for the sweeps
    // one for each placement. The slowest, an M8 bolt joined to itself, then takes 1 min 20 s alone, and more on a loaded
    // machine, so these classes are started first (RunsLong). A threaded file under problems/ is a refusal, no solid: it
    // stays with the rest.
    internal const string Unthreaded = "every kept file in the sample without a thread";

    internal const string EveryPlacement = "every placement";

    private static bool Threaded(string root, string file) => ExportSweep.Threaded(root, file);

    /// <summary>The sweep's cases: the kept files without a thread, every placement; then each threaded file with each.</summary>
    public static TheoryData<string, string> Placed()
    {
        var root = ExportSweep.Root();
        var data = new TheoryData<string, string> { { Unthreaded, EveryPlacement } };
        foreach (var file in ExportSweep.KeptFiles(root).Where(f => Threaded(root, f)))
        {
            foreach (var (label, _, _) in Placements(Node("part.box")))
            {
                data.Add(file, label);
            }
        }

        return data;
    }

    /// <summary>The weld's cases: the kept files without a thread, then each threaded file.</summary>
    public static TheoryData<string> Meshed()
    {
        var root = ExportSweep.Root();
        var data = new TheoryData<string> { Unthreaded };
        foreach (var file in ExportSweep.KeptFiles(root).Where(f => Threaded(root, f)))
        {
            data.Add(file);
        }

        return data;
    }

    // The kept files a case is of: for the unthreaded, the ordinary run's sample, every tenth file and those that join
    // moved parts (every one with SWARF_EXPORT_ALL=1), picked by their place in the folder's order; or the one file named.
    internal static List<string> Files(string root, string which)
    {
        if (which != Unthreaded)
        {
            return [which];
        }

        var all = Environment.GetEnvironmentVariable(SuppressExportSweepTests.AllSwitch) == "1";
        return [.. ExportSweep.KeptFiles(root).Where((f, i) => !Threaded(root, f) && (all || i % 10 == 0 || JoinsMovedParts(root, f)))];
    }

    // As many faces and edges, and the same volume and area to a part in a million.
    private static bool SameSolid(Value? a, Value? b) =>
        a is PartValue { Part: var x } && b is PartValue { Part: var y } && x.Faces().Count == y.Faces().Count && x.Edges().Count == y.Edges().Count &&
        Math.Abs(x.Volume - y.Volume) <= 1e-6 * x.Volume && Math.Abs(x.Area - y.Area) <= 1e-6 * x.Area;

    [Theory]
    [MemberData(nameof(Placed))]
    public async Task Every_solid_turned_and_moved_exports_closed_wherever_it_was_unmoved(string which, string placement)
    {
        var root = ExportSweep.Root();
        var evaluator = new Evaluator();
        var failures = new List<string>();
        var (solids, variants, openUnmoved, refusedBoth) = (0, 0, new List<string>(), 0);
        foreach (var file in Files(root, which))
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token));
            if (graph.Nodes.Count == 0)
            {
                continue;
            }

            var results = await evaluator.Evaluate(graph, Token);
            if (ExportSweep.Expected(graph, results) is not PartValue part)
            {
                continue;
            }

            var unmoved = Files(graph, results, out _);
            if (unmoved is null)
            {
                continue;
            }

            solids++;
            // The graph's result, found as the export finds it: its last node but those stepped over (off with nothing to
            // hand on, D2's "Suppress"; a reference image).
            var last = graph.Nodes.Last(n => !ShapeExport.SteppedOver(n, results[n.Id]));
            foreach (var (label, nodes, baselineNodes) in Placements(last).Where(p => placement == EveryPlacement || p.Label == placement))
            {
                var name = $"{file}, {label}";
                var baseline = unmoved.Value;
                Value? joinedDrawn = null;
                if (baselineNodes is not null)
                {
                    var drawn = graph with { Nodes = Schematiq.Collections.SchematiqList.Create<Node>([.. graph.Nodes, .. baselineNodes]) };
                    var drawnResults = await evaluator.Evaluate(drawn, Token);
                    if (Files(drawn, drawnResults, out _) is not { } joinedFirst || joinedFirst.Stl.Node != baselineNodes[^1].Id)
                    {
                        // The Join itself refused or failed where the parts were drawn: held below to fail the same way.
                        var refusedToo = Files(graph with { Nodes = Schematiq.Collections.SchematiqList.Create<Node>([.. graph.Nodes, .. nodes]) },
                                               await evaluator.Evaluate(graph with { Nodes = Schematiq.Collections.SchematiqList.Create<Node>([.. graph.Nodes, .. nodes]) }, Token), out _);
                        if (refusedToo is { } r && r.Stl.Node == nodes[^1].Id)
                        {
                            failures.Add($"{name}: joined, where the same parts joined as drawn aren't");
                        }

                        refusedBoth++;
                        continue;
                    }

                    baseline = joinedFirst;
                    joinedDrawn = drawnResults[baselineNodes[^1].Id];
                }

                var variant = graph with { Nodes = Schematiq.Collections.SchematiqList.Create<Node>([.. graph.Nodes, .. nodes]) };
                var moved = await evaluator.Evaluate(variant, Token);
                variants++;
                if (Files(variant, moved, out var refused) is not { } placed)
                {
                    failures.Add($"{name}: not written ({refused}), where its baseline is");
                    continue;
                }

                if (placed.Stl.Node != nodes[^1].Id)
                {
                    failures.Add($"{name}: the graph's result isn't the placement appended");
                    continue;
                }

                foreach (var (format, (was, now)) in new[] { (ShapeFormat.Stl, (baseline.Stl, placed.Stl)), (ShapeFormat.ThreeMf, (baseline.ThreeMf, placed.ThreeMf)) })
                {
                    var open = (Open(was), Open(now));
                    if (open.Item1 && format == ShapeFormat.Stl)
                    {
                        openUnmoved.Add(baselineNodes is null ? file : $"{file} (joined as drawn)");
                    }

                    if (!open.Item1 && open.Item2)
                    {
                        failures.Add($"{name}: its {format} is open (swarf.mesh-open), where its baseline's is closed");
                    }

                    // The same triangles, moved; for the Join, two Booleans made where the parts stood differently, which Kerf
                    // may lay a little otherwise across a curved face (an M5 thread: 5,374 triangles and 5,376, the same 111
                    // faces, edges and volume, the weld dropping none of either), so within a thousandth, or past that only
                    // where the two are the same solid by Kerf's own measure (a bar along a bent path: 1,894 and 1,910).
                    if (baselineNodes is null ? was.Triangles != now.Triangles
                            : Math.Abs(was.Triangles - now.Triangles) > was.Triangles / 1000 && !SameSolid(joinedDrawn, moved[nodes[^1].Id]))
                    {
                        failures.Add($"{name}: its {format} has {now.Triangles} triangles, where its baseline's has {was.Triangles}");
                    }
                }

                var (before, after) = (MeshExportTests.ReadStl(baseline.Stl.Data).Volume, MeshExportTests.ReadStl(placed.Stl.Data).Volume);
                var allowed = graph.Settings.Export.Millimetres * part.Part.Area * (baselineNodes is null ? 1 : 2);
                if (Math.Abs(after - before) > allowed)
                {
                    failures.Add($"{name}: its STL encloses {after} mm³, where its baseline's encloses {before} mm³ (at most {allowed} apart)");
                }
            }
        }

        output.WriteLine($"{which}, {placement}: {solids} solids, {variants} placed ({refusedBoth} Joins refused as drawn); " +
                         $"baseline open: {string.Join(", ", openUnmoved.Distinct())}");
        Assert.True(variants > 0, "No solid was placed.");
        Assert.True(failures.Count == 0, $"{failures.Count} of {variants}:\n{string.Join("\n", failures.Take(30))}");
    }

    // Whether a graph joins (or cuts) parts that were moved first, the shape request 47 was met on, or threads a part (a
    // thread or a threaded hole, which moves its tools before it cuts or joins them): so the ordinary run always has some.
    private static bool JoinsMovedParts(string root, string file) =>
        JoinsMovedParts(GraphFile.Read(File.ReadAllText(Path.Combine(root, file))));

    private static bool JoinsMovedParts(Graph graph) =>
        graph.Nodes.Any(n => n.Operation is "op.join" or "op.cut") && graph.Nodes.Any(n => n.Operation is "op.move" or "op.rotate" or "op.place-against") ||
        graph.Nodes.Any(n => n.Operation == "op.thread" || n.Arguments.ContainsKey("thread"));

    // The graph's result written as STL and as 3MF; null where it isn't written (refused).
    internal static (ShapeFile Stl, ShapeFile ThreeMf)? Files(Graph graph, IReadOnlyDictionary<NodeId, Value> results, out string? refused)
    {
        refused = null;
        try
        {
            return (ShapeExport.Write(graph, results, ShapeFormat.Stl, Token), ShapeExport.Write(graph, results, ShapeFormat.ThreeMf, Token));
        }
        catch (ShapeExportException e)
        {
            refused = $"{e.Code}: {e.Said}";
            return null;
        }
    }

    // The graph's result written as STL; null where it isn't written (refused).
    internal static ShapeFile? Stl(Graph graph, IReadOnlyDictionary<NodeId, Value> results)
    {
        try
        {
            return ShapeExport.Write(graph, results, ShapeFormat.Stl, Token);
        }
        catch (ShapeExportException)
        {
            return null;
        }
    }

    private static bool Open(ShapeFile file) => file.Warnings.Any(w => w.Code == "swarf.mesh-open");

    internal static string? Program(Graph graph, IReadOnlyDictionary<NodeId, Value> results)
    {
        try
        {
            return CSharpExport.Export(graph, out _, results: results);
        }
        catch (ExportException)
        {
            return null;
        }
    }

    // Whether the program's part writes the STL the app writes of the graph's result, byte for byte.
    internal static bool Same(Case c, Part built)
    {
        try
        {
            var program = ShapeExport.Write(built, c.Stl.Node, "The program's result", ShapeFormat.Stl, c.Graph.Settings.Export, Token);
            return program.Data.AsSpan().SequenceEqual(c.Stl.Data);
        }
        catch (ShapeExportException)
        {
            return false;
        }
    }
}

/// <summary>
/// The sweep's exported programs (<see cref="MovedExportSweepTests"/>): a class of its own, so its cases run beside the
/// meshes' rather than after them (all of the sweep in one class took ten minutes on a loaded machine, 24 November 2026).
/// </summary>
[Kerf.Swarf.Tests.RunsLong(137, "Each threaded file's programs cut its thread again: up to 1 min 30 s a case on a loaded machine (24 November 2026).")]
public sealed class MovedExportProgramTests(ITestOutputHelper output)
{
    // Each placement's exported program, held to the app's STL of it wherever the unmoved part's program writes the app's
    // STL. A test of its own, apart from the meshes (MovedExportSweepTests): a threaded file's Join was three to four Booleans of two threads
    // in one case (two minutes for an M8 bolt), and each half needs only two.
    [Theory]
    [MemberData(nameof(Placed), MemberType = typeof(MovedExportSweepTests))]
    public async Task Every_solid_turned_and_moved_exports_code_that_writes_the_apps_STL_wherever_it_did_unmoved(string which, string placement)
    {
        var root = ExportSweep.Root();
        var evaluator = new Evaluator();
        // Per file: the unmoved case first, then each placement's that the app writes.
        var cases = new List<List<Case>>();
        foreach (var file in MovedExportSweepTests.Files(root, which))
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token));
            if (graph.Nodes.Count == 0)
            {
                continue;
            }

            var results = await evaluator.Evaluate(graph, Token);
            if (ExportSweep.Expected(graph, results) is not PartValue || Stl(graph, results) is not { } unmoved)
            {
                continue;
            }

            var group = new List<Case> { new(file, graph, unmoved, Program(graph, results)) };
            var last = graph.Nodes.Last(n => !ShapeExport.SteppedOver(n, results[n.Id]));
            foreach (var (label, nodes, _) in Placements(last).Where(p => placement == EveryPlacement || p.Label == placement))
            {
                var variant = graph with { Nodes = Schematiq.Collections.SchematiqList.Create<Node>([.. graph.Nodes, .. nodes]) };
                var moved = await evaluator.Evaluate(variant, Token);
                // Not written, or not of the placement: the test above says so.
                if (Stl(variant, moved) is { } placed && placed.Node == nodes[^1].Id)
                {
                    group.Add(new($"{file}, {label}", variant, placed, Program(variant, moved)));
                }
            }

            cases.Add(group);
        }

        // The programs, all compiled at once: each one's result written as the app writes the graph's.
        var failures = new List<string>();
        var programs = cases.SelectMany(g => g).Where(c => c.Code is not null).ToList();
        var built = ExportSweep.Build([.. programs.Select(c => c.Code!)]);
        var byLabel = programs.Select((c, i) => (c.Label, Built: built[i])).ToDictionary(p => p.Label, p => p.Built, StringComparer.Ordinal);
        var compared = 0;
        foreach (var group in cases)
        {
            if (!(byLabel.GetValueOrDefault(group[0].Label) is Part first && Same(group[0], first)))
            {
                continue; // the unmoved part's program doesn't write the app's STL: nothing to hold the moved ones to
            }

            foreach (var c in group.Skip(1))
            {
                compared++;
                if (byLabel.GetValueOrDefault(c.Label) is not Part built1 || !Same(c, built1))
                {
                    failures.Add($"{c.Label}: the exported program's STL isn't the app's, where the unmoved part's is");
                }
            }
        }

        output.WriteLine($"{which}, {placement}: {cases.Count} solids, {compared} programs compared");
        Assert.True(compared > 0, "No program was compared.");
        Assert.True(failures.Count == 0, $"{failures.Count} of {compared}:\n{string.Join("\n", failures.Take(30))}");
    }
}

/// <summary>The shared points' half of <see cref="MovedExportSweepTests"/>, a class of its own for the same reason as
/// <see cref="MovedExportProgramTests"/>.</summary>
[Kerf.Swarf.Tests.RunsLong(46, "A threaded solid joined to itself: up to 40 s a case on a loaded machine (24 November 2026).")]
public sealed class MovedExportWeldTests(ITestOutputHelper output)
{
    [Theory]
    [MemberData(nameof(Meshed), MemberType = typeof(MovedExportSweepTests))]
    public async Task Every_kept_solids_mesh_is_what_the_exact_weld_gave_wherever_that_was_closed(string which)
    {
        // Each body of each kept solid, as it is, turned and moved, and turned, moved and joined to itself moved 1 mm: where
        // its nodes welded only where single precision agrees (as Swarf did before Kerf shared them) make a closed mesh, the
        // mesh on Kerf's shared points (Kerf 0.10.0, its decision 4701) is the same points and triangles exactly; except a
        // solid placed in the file itself, which is its as-drawn mesh moved (closed, as many points and triangles, listed).
        var root = ExportSweep.Root();
        var evaluator = new Evaluator();
        var failures = new List<string>();
        var (bodies, compared, renumbered) = (0, 0, 0);
        var placed = new List<string>();
        foreach (var file in MovedExportSweepTests.Files(root, which))
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token));
            if (graph.Nodes.Count == 0)
            {
                continue;
            }

            if (ExportSweep.Expected(graph, await evaluator.Evaluate(graph, Token)) is not PartValue part)
            {
                continue;
            }

            var settings = graph.Settings.Export;
            var options = new Kerf.Meshing.MeshOptions
            {
                LinearDeflection = settings.Millimetres, AngularDeflection = Angle.FromRadians(settings.Degrees * Math.PI / 180), IsRelative = false, Parallel = true,
                MaxTriangles = BodyMeshes.MaxTriangles,
            };
            foreach (var body in ShapeExport.BodiesOf(part.Part, null))
            {
                bodies++;
                var turned = body.Solid.Rotated(Axis3D.XAxis, Angle.FromDegrees(90)).Translated(new Vector3D(0, 0, 10));
                var joined = Joined(turned);
                foreach (var (how, shape) in new[] { ("as it is", (Shape?)body.Solid), ("turned and moved", turned), ("turned, moved and joined", joined) })
                {
                    if (shape is not { } solid || !SolidMesh.Of(solid, options, cancellationToken: Token).Result.TryGetValue(out var mesh) ||
                        !solid.Mesh(options, null, Token).TryGetValue(out var kerfs))
                    {
                        continue;
                    }

                    var where = $"{file}, {body.Name ?? "its body"}, {how}";

                    if (how == "turned and moved")
                    {
                        // Placed by this test: as drawn and moved, which isn't Kerf's own mesh of it placed; held by the sweep above.
                        continue;
                    }

                    var (positions, triangles) = ExactWeld(kerfs);
                    if (solid.Placement.IsIdentity && triangles.Length != mesh.Triangles.Length)
                    {
                        // Unplaced, Kerf shares only what is one point: it never makes a triangle's corners one
                        // that single precision kept apart, so it drops none.
                        failures.Add($"{where}: the shared points dropped {(triangles.Length - mesh.Triangles.Length) / 3} triangles single precision kept");
                    }

                    if (BodyMeshes.OpenEdges(triangles) > 0)
                    {
                        continue; // open before: the shared points may close it
                    }

                    compared++;
                    // The same triangles at the same corners, as an STL holds them; Kerf numbers its points in its own order
                    // (vertices, then edges, then faces' insides), so a 3MF lists the same vertices in another order.
                    if (triangles.AsSpan().SequenceEqual(mesh.Triangles) && positions.AsSpan().SequenceEqual(mesh.Positions))
                    {
                        continue;
                    }

                    if (Corners(positions, triangles).SequenceEqual(Corners(mesh.Positions, mesh.Triangles)))
                    {
                        renumbered++;
                        continue;
                    }

                    if (solid.Placement.IsIdentity)
                    {
                        // Unplaced: exactly what it was, or the shared points changed something they shouldn't have.
                        failures.Add($"{where}: unplaced, and not what the exact weld gave ({positions.Length / 3} points and {triangles.Length / 3} triangles, now {mesh.Positions.Length / 3} and {mesh.TriangleCount})");
                    }
                    else if (positions.Length != mesh.Positions.Length || triangles.Length != mesh.Triangles.Length || BodyMeshes.OpenEdges(mesh.Triangles) > 0)
                    {
                        failures.Add($"{where}: placed in the file, and not as many points and triangles, or not closed ({positions.Length / 3} and {triangles.Length / 3}, now {mesh.Positions.Length / 3} and {mesh.TriangleCount})");
                    }
                    else
                    {
                        // A solid placed in the file itself (a Move at its end, a body of a part moved) is its as-drawn mesh
                        // moved: its points rounded from the as-drawn ones, and its triangles the as-drawn ones, which Kerf
                        // may lay otherwise across a face once it is placed (another diagonal of a rectangle). Closed, and as
                        // many of each.
                        placed.Add(where);
                    }
                }
            }
        }

        output.WriteLine($"{which}: {bodies} bodies, {compared} meshes compared with the exact weld, {renumbered} the same triangles at the same corners, their points numbered otherwise; " +
                         "placed in the file, as drawn and moved where Kerf meshed them otherwise: " +
                         $"{placed.Count} ({string.Join("; ", placed)})");
        Assert.True(compared > 0, "No mesh was compared.");
        Assert.True(failures.Count == 0, $"{failures.Count} of {compared}:\n{string.Join("\n", failures.Take(30))}");
    }

    // Each triangle's corners in turn, x, y and z each: what an STL of the mesh holds.
    private static IEnumerable<float> Corners(float[] positions, int[] triangles) =>
        triangles.SelectMany(t => new[] { positions[3 * t], positions[3 * t + 1], positions[3 * t + 2] });

    // The solid joined to itself 1 mm along Z; none where Kerf can't join them.
    private static Shape? Joined(Shape solid)
    {
        try
        {
            return (new Part(solid) + solid.Translated(new Vector3D(0, 0, 1))) is { IsEmpty: false } j ? j.Shape : null;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return null;
        }
    }

    // Kerf's mesh welded only where single precision agrees, as Swarf welded before Kerf shared them: the points and triangles.
    private static (float[] Positions, int[] Triangles) ExactWeld(Kerf.Meshing.ShapeMesh mesh)
    {
        var source = mesh.NodePositions.Span;
        var index = new Dictionary<(float, float, float), int>();
        var positions = new List<float>();
        var map = new int[mesh.NodeCount];
        for (var n = 0; n < mesh.NodeCount; n++)
        {
            var key = (source[3 * n] + 0.0f, source[3 * n + 1] + 0.0f, source[3 * n + 2] + 0.0f);
            if (!index.TryGetValue(key, out var at))
            {
                at = positions.Count / 3;
                index.Add(key, at);
                positions.AddRange([key.Item1, key.Item2, key.Item3]);
            }

            map[n] = at;
        }

        var triangles = new List<int>();
        foreach (var face in mesh.Faces)
        {
            var own = face.Triangles.Span;
            for (var i = 0; i + 2 < own.Length; i += 3)
            {
                var (a, b, c) = (map[face.FirstNode + own[i]], map[face.FirstNode + own[i + 1]], map[face.FirstNode + own[i + 2]]);
                if (a != b && b != c && a != c)
                {
                    triangles.AddRange([a, b, c]);
                }
            }
        }

        return ([.. positions], [.. triangles]);
    }
}
