using System.Globalization;
using System.Text.Json;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Graphs saved by a release open and give the same results (release-0.1.0.md, B2). tests/files/&lt;release&gt;/ holds graphs
/// that release saved, each example and a graph for every operation as a new node makes it, with each top-level node's
/// result beside them (its kind and its measure: a volume, an area, a number, an error's code). The folder of the
/// release being made is written again (<see cref="Write_this_releases_files"/>) when its format changes, until it's
/// released. 0.1's folder went with 0.1's format (owner, 17 November 2026: 0.2 doesn't open 0.1's files).
/// </summary>
public sealed class FileCompatibilityTests
{
    private const string Release = "0.2";

    private static string Folder(string release)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "files", release);
            if (Directory.Exists(Path.Combine(dir.FullName, "tests", "files")))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("No tests/files folder above the tests.");
    }

    public static TheoryData<string> Saved()
    {
        var data = new TheoryData<string>();
        var root = Path.GetDirectoryName(Folder(Release))!;
        foreach (var file in Directory.EnumerateFiles(root, "*.swarf", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetRelativePath(root, file).Replace('\\', '/'));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Saved))]
    public async Task A_saved_graph_opens_and_gives_the_same_results(string file)
    {
        var root = Path.GetDirectoryName(Folder(Release))!;
        var path = Path.Combine(root, file);
        var graph = GraphFile.Read(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        var expected = JsonSerializer.Deserialize<Dictionary<string, string>>(await File.ReadAllTextAsync(Path.ChangeExtension(path, ".results.json"), TestContext.Current.CancellationToken))!;
        var actual = await Results(graph);
        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), actual.Keys.Order(StringComparer.Ordinal));
        foreach (var (node, want) in expected)
        {
            Assert.True(Same(want, actual[node]), $"{file}, node {node}: saved {want}, now {actual[node]}");
        }
    }

    /// <summary>Writes this release's files: run by hand, once, when a release is made (never to change an older one).</summary>
    [Fact(Explicit = true)]
    public async Task Write_this_releases_files()
    {
        var folder = Folder(Release);
        Directory.CreateDirectory(Path.Combine(folder, "operations"));
        var examples = new (string Name, Graph Graph)[]
        {
            ("bracket", Examples.Bracket()), ("sketched-link", Examples.SketchedLink()), ("constrained-link", Examples.ConstrainedLink()),
            ("hole-plate", Examples.HolePlate()), ("spacer", Examples.Spacer()),
        };
        foreach (var (name, graph) in examples)
        {
            await Save(Path.Combine(folder, name + ".swarf"), graph);
        }

        var registry = Registry.Default;
        // A sketch's own nodes go only in a sketch, so have no graph of their own (docs/sketch-nodes.md).
        foreach (var op in registry.All.Where(o => !Core.Sketching.SketchNodes.InSketchOnly(o.Id) && o.Category != BuiltIn.ExpressionCategory))
        {
            var s = AppState.Empty;
            if (op.Parameters.FirstOrDefault(p => p.TakesAbove)?.Kind switch
                {
                    ValueKind.Part or ValueKind.Faces or ValueKind.Edges => "part.box",
                    ValueKind.Sketch => "sketch.constrained",
                    ValueKind.Outline => "outline.helix",
                    _ => null,
                } is { } first)
            {
                s = Commands.AddNode(s, registry, first);
            }

            s = Commands.AddNode(s, registry, op.Id);
            await Save(Path.Combine(folder, "operations", op.Id + ".swarf"), s.Graph);
        }
    }

    private static async Task Save(string path, Graph graph)
    {
        await File.WriteAllTextAsync(path, GraphFile.Write(graph));
        // Read back, as a maker's file is: the results are those of the file, not of the graph in memory.
        var results = await Results(GraphFile.Read(await File.ReadAllTextAsync(path)));
        await File.WriteAllTextAsync(Path.ChangeExtension(path, ".results.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Each top-level node's result, by its place from 1: its kind and its measure.</summary>
    private static async Task<Dictionary<string, string>> Results(Graph graph)
    {
        var values = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        var results = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < graph.Nodes.Count; i++)
        {
            results[(i + 1).ToString(CultureInfo.InvariantCulture)] = values[graph.Nodes[i].Id] switch
            {
                PartValue p => $"solid {Number(p.Part.Volume)}",
                SketchValue k => $"sketch {Number(k.Sketch.Area)}",
                NumberValue n => $"number {Number(n.Number)} {n.Dimension}",
                ErrorValue e => $"error {e.Code}",
                var v => v.Kind.ToString(),
            };
        }

        return results;
    }

    private static string Number(double x) => x.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>The same kind and, for a measure, the same to a millionth (a newer Kerf may differ in the last bits).</summary>
    private static bool Same(string saved, string now)
    {
        var (a, b) = (saved.Split(' '), now.Split(' '));
        if (a.Length != b.Length || a[0] != b[0])
        {
            return false;
        }

        if (a[0] is "solid" or "sketch" or "number")
        {
            var (x, y) = (double.Parse(a[1], CultureInfo.InvariantCulture), double.Parse(b[1], CultureInfo.InvariantCulture));
            return Math.Abs(x - y) <= 1e-6 * Math.Max(1, Math.Abs(x)) && a.Skip(2).SequenceEqual(b.Skip(2));
        }

        return saved == now;
    }
}
