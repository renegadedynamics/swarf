using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The guard for Kerf request 47 (23 November 2026): to every kept file whose result is a solid, a Rotate then a Move, a
/// Move then a Rotate, and a Rotate about an axis beside the origin are appended in turn; its STL and 3MF must then be
/// closed wherever the unmoved part's are, with the same triangles and the volume unchanged within the document's
/// tolerance; and the exported program's result must write the same STL as the app does, byte for byte, wherever the
/// unmoved part's program does. <c>SWARF_EXPORT_ALL=1</c> runs every kept file; the ordinary run a fixed sample, every
/// tenth, and the kept files that are a Join of moved parts (the case request 47 was found on).
/// </summary>
public sealed class MovedExportSweepTests(ITestOutputHelper output)
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    // The placements appended after the graph's last node, each a name and its nodes.
    private static IEnumerable<(string Label, Node[] Nodes)> Placements(Node last)
    {
        var turned = Node("op.rotate", ("shape", Ref(last)), ("axis", AxisOf("X")), ("angle", Deg(90)));
        yield return ("turned about X, then moved up", [turned, Node("op.move", ("shape", Ref(turned)), ("by", Vector(0, 0, 10)))]);
        var moved = Node("op.move", ("shape", Ref(last)), ("by", Vector(0, 0, 10)));
        yield return ("moved up, then turned about X", [moved, Node("op.rotate", ("shape", Ref(moved)), ("axis", AxisOf("X")), ("angle", Deg(90)))]);
        var beside = Node("axis.through", ("axis", AxisOf("Y")), ("point", Vector(10, 0, 5)));
        yield return ("turned about an axis beside it", [beside, Node("op.rotate", ("shape", Ref(last)), ("axis", Ref(beside)), ("angle", Deg(90)))]);
    }

    private sealed record Case(string Label, Graph Graph, IReadOnlyDictionary<NodeId, Value> Results, string? Code);

    [Fact]
    public async Task Every_solid_turned_and_moved_exports_closed_wherever_it_was_unmoved()
    {
        var root = ExportSweep.Root();
        var all = Environment.GetEnvironmentVariable(SuppressExportSweepTests.AllSwitch) == "1";
        var files = ExportSweep.KeptFiles(root);
        var evaluator = new Evaluator();
        var failures = new List<string>();
        var (solids, variants, openUnmoved) = (0, 0, new List<string>());
        // Per file: the unmoved case first, then each placement's.
        var cases = new List<List<Case>>();
        for (var f = 0; f < files.Count; f++)
        {
            var file = files[f];
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token));
            if (graph.Nodes.Count == 0)
            {
                continue;
            }

            var results = await evaluator.Evaluate(graph, Token);
            if (ExportSweep.Expected(graph, results) is not PartValue part || !(all || f % 10 == 0 || JoinsMovedParts(graph)))
            {
                continue;
            }

            var unmoved = Files(graph, results, out _);
            if (unmoved is null)
            {
                continue;
            }

            solids++;
            var group = new List<Case> { new(file, graph, results, Program(graph, results)) };
            // The graph's result: its last node but those off with nothing to hand on (D2, "Suppress").
            var last = graph.Nodes.Last(n => results[n.Id] is not OffValue { Passed: null });
            foreach (var (label, nodes) in Placements(last))
            {
                var variant = graph with { Nodes = Schematiq.Collections.SchematiqList.Create<Node>([.. graph.Nodes, .. nodes]) };
                var moved = await evaluator.Evaluate(variant, Token);
                var name = $"{file}, {label}";
                variants++;
                if (Files(variant, moved, out var refused) is not { } placed)
                {
                    failures.Add($"{name}: not written ({refused}), where the unmoved part is");
                    continue;
                }

                if (placed.Stl.Node != nodes[^1].Id)
                {
                    failures.Add($"{name}: the graph's result isn't the placement appended");
                    continue;
                }

                foreach (var (format, (was, now)) in new[] { (ShapeFormat.Stl, (unmoved.Value.Stl, placed.Stl)), (ShapeFormat.ThreeMf, (unmoved.Value.ThreeMf, placed.ThreeMf)) })
                {
                    var open = (Open(was), Open(now));
                    if (open.Item1 && format == ShapeFormat.Stl)
                    {
                        openUnmoved.Add(file);
                    }

                    if (!open.Item1 && open.Item2)
                    {
                        failures.Add($"{name}: its {format} is open (swarf.mesh-open), where the unmoved part's is closed");
                    }

                    if (was.Triangles != now.Triangles)
                    {
                        failures.Add($"{name}: its {format} has {now.Triangles} triangles, where the unmoved part's has {was.Triangles}");
                    }
                }

                var (before, after) = (MeshExportTests.ReadStl(unmoved.Value.Stl.Data).Volume, MeshExportTests.ReadStl(placed.Stl.Data).Volume);
                var allowed = graph.Settings.Export.Millimetres * part.Part.Area;
                if (Math.Abs(after - before) > allowed)
                {
                    failures.Add($"{name}: its STL encloses {after} mm³, where the unmoved part's encloses {before} mm³ (at most {allowed} apart)");
                }

                group.Add(new(name, variant, moved, Program(variant, moved)));
            }

            cases.Add(group);
        }

        // The programs, all compiled at once: each one's result written as the app writes the graph's.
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

        output.WriteLine($"{files.Count} kept files, {solids} solids, {variants} placed, {compared} programs compared; unmoved and open: {string.Join(", ", openUnmoved.Distinct())}");
        Assert.True(variants > 0, "No solid was placed.");
        Assert.True(compared > 0, "No program was compared.");
        Assert.True(failures.Count == 0, $"{failures.Count} of {variants}:\n{string.Join("\n", failures.Take(30))}");
    }

    // Whether a graph joins (or cuts) parts that were moved first: the shape request 47 was met on, so the ordinary run
    // always has some.
    private static bool JoinsMovedParts(Graph graph) =>
        graph.Nodes.Any(n => n.Operation is "op.join" or "op.cut") && graph.Nodes.Any(n => n.Operation is "op.move" or "op.rotate" or "op.place-against");

    // The graph's result written as STL and as 3MF; null where it isn't written (refused).
    private static (ShapeFile Stl, ShapeFile ThreeMf)? Files(Graph graph, IReadOnlyDictionary<NodeId, Value> results, out string? refused)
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

    private static bool Open(ShapeFile file) => file.Warnings.Any(w => w.Code == "swarf.mesh-open");

    private static string? Program(Graph graph, IReadOnlyDictionary<NodeId, Value> results)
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
    private static bool Same(Case c, Part built)
    {
        var app = ShapeExport.Write(c.Graph, c.Results, ShapeFormat.Stl, Token);
        try
        {
            var program = ShapeExport.Write(built, app.Node, "The program's result", ShapeFormat.Stl, c.Graph.Settings.Export, Token);
            return program.Data.AsSpan().SequenceEqual(app.Data);
        }
        catch (ShapeExportException)
        {
            return false;
        }
    }
}
