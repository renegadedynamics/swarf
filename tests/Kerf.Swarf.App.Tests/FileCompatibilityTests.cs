using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The kept files (docs/format-4.md, D16; tests/files/README.md). tests/files/&lt;format&gt;/ holds graphs saved in that
/// format, each example and a graph for every operation as a new node makes it, each beside its recorded results: every
/// top-level node's kind and measures. Every build opens every one and must get the same model: the same kinds and counts
/// of solids, faces and edges exactly; volumes, areas and bounds to a part in a million (bounds to 1e-6 mm at least);
/// errors by their codes and causes, and warnings by their codes.
/// <para>
/// Until format 4 is released, the current format's files are written again from the build, never merged by hand: run
/// this test with <c>SWARF_REWRITE_CORPUS=1</c>. A file in the current format must also be written exactly as this build
/// writes it, so a change to the file that forgot the rewrite (and the draft, <see cref="GraphFile.Draft"/>) is caught.
/// </para>
/// </summary>
public sealed class FileCompatibilityTests
{
    /// <summary>The switch that writes the current format's kept files again from this build.</summary>
    public const string RewriteSwitch = "SWARF_REWRITE_CORPUS";

    private static readonly string Current = GraphFile.Version.ToString(CultureInfo.InvariantCulture);

    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "files");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("No tests/files folder above the tests.");
    }

    [Fact]
    public async Task Every_kept_file_opens_and_gives_its_recorded_results()
    {
        var root = Root();
        if (Environment.GetEnvironmentVariable(RewriteSwitch) == "1")
        {
            await Rewrite(Path.Combine(root, Current));
        }

        Assert.True(Directory.Exists(Path.Combine(root, Current)), $"tests/files/{Current} is missing: run this test with {RewriteSwitch}=1 to write it.");
        var (count, failures) = await Check(root);
        Assert.True(count > 0, "No kept files were found.");
        Assert.True(failures.Count == 0,
            $"{failures.Count} of {count} kept files differ (if the change is meant, run this test with {RewriteSwitch}=1):\n{string.Join("\n", failures)}");
    }

    [Fact]
    public void Every_not_run_in_the_kept_results_names_its_cause()
    {
        // Wrong must be loud (D17): a node that didn't run always says which failure it waits on.
        foreach (var path in Directory.EnumerateFiles(Path.Combine(Root(), Current), "*.results.json", SearchOption.AllDirectories))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var node in document.RootElement.EnumerateObject())
            {
                if (node.Value.TryGetProperty("code", out var code) && code.GetString() == ErrorValue.NotRunCode)
                {
                    Assert.True(node.Value.GetProperty("cause").GetString() != "none", $"{Path.GetFileName(path)}, node {node.Name}: a not run with no cause.");
                }
            }
        }
    }

    [Fact]
    public void The_kept_files_are_at_this_builds_draft()
    {
        // A pull request that changes the format raises GraphFile.Draft and writes the kept files again; one that raises
        // it alone, or writes them alone, is caught here by name.
        var folder = Path.Combine(Root(), Current);
        foreach (var path in Directory.EnumerateFiles(folder, "*.swarf", SearchOption.AllDirectories))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var draft = document.RootElement.TryGetProperty("draft", out var d) ? d.GetInt32() : (int?)null;
            Assert.True(draft == GraphFile.Draft,
                $"{Path.GetRelativePath(folder, path)} is at draft {draft?.ToString(CultureInfo.InvariantCulture) ?? "none"}, the build at {GraphFile.Draft}: " +
                $"write the kept files again with {RewriteSwitch}=1.");
        }
    }

    [Fact]
    public async Task The_rewrite_writes_files_that_pass_and_a_changed_result_is_caught()
    {
        // The switch's own work, into a folder of its own, so the kept files aren't touched: what it writes must pass,
        // and the same files with one recorded volume changed must not, naming the file and the node.
        var root = Path.Combine(Path.GetTempPath(), "swarf-kept-" + Guid.NewGuid().ToString("N"));
        try
        {
            var folder = Path.Combine(root, Current);
            await Rewrite(folder, operations: false);
            var (count, failures) = await Check(root);
            Assert.Equal(5, count);
            Assert.Empty(failures);

            // Written again, the same graph gives the same file: ids are made from the file's name, not at random, so a
            // rewrite changes only what the build changed.
            var bracket = Path.Combine(folder, "bracket.swarf");
            var first = await File.ReadAllTextAsync(bracket, TestContext.Current.CancellationToken);
            await Rewrite(folder, operations: false);
            Assert.Equal(first, await File.ReadAllTextAsync(bracket, TestContext.Current.CancellationToken));

            var results = Path.ChangeExtension(bracket, ".results.json");
            var recorded = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, JsonElement>>>(
                await File.ReadAllTextAsync(results, TestContext.Current.CancellationToken))!;
            var volume = recorded["1"]["volume"].GetDouble();
            var changed = (await File.ReadAllTextAsync(results, TestContext.Current.CancellationToken))
                .Replace(Number(volume), Number(volume * 1.001), StringComparison.Ordinal);
            await File.WriteAllTextAsync(results, changed, TestContext.Current.CancellationToken);
            var (_, caught) = await Check(root);
            Assert.Contains(caught, f => f.StartsWith($"{Current}/bracket.swarf, node 1: volume", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Every kept file under the root, opened and worked out: how many, and each difference found.</summary>
    private static async Task<(int Count, List<string> Failures)> Check(string root)
    {
        var failures = new List<string>();
        var files = Directory.EnumerateFiles(root, "*.swarf", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();
        foreach (var path in files)
        {
            var name = Path.GetRelativePath(root, path).Replace('\\', '/');
            var text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
            Graph graph;
            try
            {
                graph = GraphFile.Read(text);
            }
            catch (GraphFileException e)
            {
                failures.Add($"{name}: doesn't open: {e.Message}");
                continue;
            }

            if (name.StartsWith(Current + "/", StringComparison.Ordinal) && Normalised(GraphFile.Write(graph)) != Normalised(text))
            {
                failures.Add($"{name}: this build writes it differently");
            }

            var expected = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, JsonElement>>>(
                await File.ReadAllTextAsync(Path.ChangeExtension(path, ".results.json"), TestContext.Current.CancellationToken))!;
            var actual = await Results(graph);
            if (!expected.Keys.Order(StringComparer.Ordinal).SequenceEqual(actual.Keys.Order(StringComparer.Ordinal)))
            {
                failures.Add($"{name}: recorded {expected.Count} nodes, has {actual.Count}");
                continue;
            }

            foreach (var (node, want) in expected)
            {
                failures.AddRange(Differences(want, actual[node]).Select(d => $"{name}, node {node}: {d}"));
            }
        }

        return (files.Count, failures);
    }

    // Git may check a text file out with Windows line ends.
    private static string Normalised(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>Writes the kept files of the current format again from this build: each example, and (unless asked not
    /// to) a graph for every operation as a new node makes it. What was there goes first, so a file for an operation
    /// that's gone goes with it.</summary>
    private static async Task Rewrite(string folder, bool operations = true)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        Directory.CreateDirectory(folder);
        var examples = new (string Name, Graph Graph)[]
        {
            ("bracket", Examples.Bracket()), ("sketched-link", Examples.SketchedLink()), ("constrained-link", Examples.ConstrainedLink()),
            ("hole-plate", Examples.HolePlate()), ("spacer", Examples.Spacer()),
        };
        foreach (var (name, graph) in examples)
        {
            await Save(folder, name, graph);
        }

        if (!operations)
        {
            return;
        }

        Directory.CreateDirectory(Path.Combine(folder, "operations"));
        var registry = Registry.Default;
        // A sketch's own nodes go only in a sketch, so have no graph of their own (docs/sketch-nodes.md).
        foreach (var op in registry.All.Where(o => !Core.Sketching.SketchNodes.InSketchOnly(o.Id) && o.Category != BuiltIn.ExpressionCategory)
                                       .OrderBy(o => o.Id, StringComparer.Ordinal))
        {
            var s = AppState.Empty;
            if (op.Parameters.FirstOrDefault(p => p.Lead)?.Kind switch
                {
                    ValueKind.Part or ValueKind.Faces or ValueKind.Edges => "part.box",
                    ValueKind.Sketch => "sketch.drawn",
                    ValueKind.Curve => "curve.helix",
                    _ => null,
                } is { } first)
            {
                s = Commands.AddNode(s, registry, first);
            }

            s = Commands.AddNode(s, registry, op.Id);
            await Save(folder, Path.Combine("operations", op.Id), s.Graph);
        }
    }

    private static async Task Save(string folder, string name, Graph graph)
    {
        var path = Path.Combine(folder, name + ".swarf");
        var json = StableIds(GraphFile.Write(graph), graph, name);
        await File.WriteAllTextAsync(path, json);
        // Read back, as a maker's file is: the results are those of the file, not of the graph in memory.
        var results = await Results(GraphFile.Read(json));
        await File.WriteAllTextAsync(Path.ChangeExtension(path, ".results.json"), Write(results));
    }

    /// <summary>
    /// The file with each node's random id replaced by one made from the file's name and the node's place, so writing the
    /// kept files again changes only what the build changed, not every id. Ids are ten letters from their own alphabet,
    /// quoted, so replacing them as text touches nothing else.
    /// </summary>
    private static string StableIds(string json, Graph graph, string name)
    {
        const string alphabet = "abcdefghijkmnpqrstuvwxyz23456789";
        var ids = new List<NodeId>();
        void Walk(IEnumerable<Node> nodes)
        {
            foreach (var node in nodes)
            {
                ids.Add(node.Id);
                foreach (var block in node.Blocks)
                {
                    Walk(block.Nodes);
                }
            }
        }

        Walk(graph.Nodes);
        foreach (var f in graph.Functions)
        {
            Walk(f.Body);
        }

        for (var i = 0; i < ids.Count; i++)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{name.Replace('\\', '/')}#{i}"));
            var stable = new string([.. hash.Take(10).Select(b => alphabet[b % alphabet.Length])]);
            json = json.Replace($"\"{ids[i].Value}\"", $"\"{stable}\"", StringComparison.Ordinal);
        }

        return json;
    }

    /// <summary>Each top-level node's result, by its place from 1: its kind and its measures (D16).</summary>
    private static async Task<Dictionary<string, Dictionary<string, JsonElement>>> Results(Graph graph)
    {
        var values = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        var results = new Dictionary<string, Dictionary<string, JsonElement>>(StringComparer.Ordinal);
        for (var i = 0; i < graph.Nodes.Count; i++)
        {
            var value = values[graph.Nodes[i].Id];
            var r = new Dictionary<string, object> { ["kind"] = value.Kind.ToString().ToLowerInvariant() };
            switch (value)
            {
                case PartValue p:
                    r["solids"] = p.Part.Solids().Count;
                    r["faces"] = p.Part.Faces().Count;
                    r["edges"] = p.Part.Edges().Count;
                    r["volume"] = p.Part.Volume;
                    r["area"] = p.Part.Area;
                    r["bounds"] = Bounds(p.Part);
                    break;
                case SketchValue k:
                    r["faces"] = k.Sketch.Faces().Count;
                    r["edges"] = k.Sketch.Edges().Count;
                    r["area"] = k.Sketch.Area;
                    r["bounds"] = Bounds(k.Sketch);
                    break;
                case NumberValue n:
                    r["number"] = n.Number;
                    r["dimension"] = n.Dimension.ToString().ToLowerInvariant();
                    break;
                case BooleanValue b:
                    r["boolean"] = b.Boolean;
                    break;
                case TextValue t:
                    r["text"] = t.Text;
                    break;
                case ChoiceValue c:
                    r["choice"] = c.Choice;
                    break;
                case VectorValue v:
                    r["vector"] = new[] { v.X, v.Y, v.Z };
                    break;
                case EdgesValue e:
                    r["count"] = e.Edges.Count;
                    break;
                case FacesValue f:
                    r["count"] = f.Faces.Count;
                    break;
                case CurveValue o:
                    r["count"] = o.Segments.Count;
                    break;
                case ListValue l:
                    r["count"] = l.Items.Count;
                    break;
                case GroupValue o:
                    r["count"] = o.Named.Count;
                    break;
                case ErrorValue e:
                    r["code"] = e.Code;
                    // The node whose failure is the root (D17): by its place from 1 at the top level, or "inside" a
                    // block; a "not run" must always name one.
                    r["cause"] = e.Cause is { } cause ? graph.Nodes.ToList().FindIndex(n => n.Id == cause) is var at and >= 0
                        ? (at + 1).ToString(CultureInfo.InvariantCulture) : "inside" : "none";
                    break;
            }

            // Warnings by their codes, in order (D17).
            r["warnings"] = value.Warnings.Select(w => w.Code).ToArray();
            results[(i + 1).ToString(CultureInfo.InvariantCulture)] = r.ToDictionary(x => x.Key, x => JsonSerializer.SerializeToElement(x.Value));
        }

        return results;
    }

    private static double[] Bounds(ModelShape shape)
    {
        if (shape.Faces().Count == 0 && shape.Edges().Count == 0)
        {
            return []; // an empty shape has no bounds
        }

        var b = shape.Bounds();
        return [b.Min.X, b.Min.Y, b.Min.Z, b.Max.X, b.Max.Y, b.Max.Z];
    }

    private static string Write(Dictionary<string, Dictionary<string, JsonElement>> results) =>
        JsonSerializer.Serialize(results.OrderBy(r => int.Parse(r.Key, CultureInfo.InvariantCulture)).ToDictionary(r => r.Key, r => r.Value),
                                 new JsonSerializerOptions { WriteIndented = true }) + "\n";

    private static string Number(double x) => x.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>What differs between a node's recorded result and its result now, within D16's tolerances.</summary>
    private static IEnumerable<string> Differences(Dictionary<string, JsonElement> saved, Dictionary<string, JsonElement> now)
    {
        foreach (var key in saved.Keys.Union(now.Keys).Order(StringComparer.Ordinal))
        {
            if (!saved.TryGetValue(key, out var a) || !now.TryGetValue(key, out var b))
            {
                yield return $"{key}: recorded {(saved.ContainsKey(key) ? saved[key] : "nothing")}, now {(now.ContainsKey(key) ? now[key] : "nothing")}";
                continue;
            }

            var same = key switch
            {
                "volume" or "area" or "number" => Close(a.GetDouble(), b.GetDouble(), absolute: 0),
                "bounds" or "vector" => a.GetArrayLength() == b.GetArrayLength() &&
                                        a.EnumerateArray().Zip(b.EnumerateArray()).All(p => Close(p.First.GetDouble(), p.Second.GetDouble(), absolute: 1e-6)),
                _ => a.GetRawText() == b.GetRawText(),
            };
            if (!same)
            {
                yield return $"{key}: recorded {a.GetRawText()}, now {b.GetRawText()}";
            }
        }
    }

    // A part in a million of the larger, or the absolute margin, whichever is more; a newer Kerf may differ in the last bits.
    private static bool Close(double x, double y, double absolute) =>
        Math.Abs(x - y) <= Math.Max(absolute, 1e-6 * Math.Max(1, Math.Max(Math.Abs(x), Math.Abs(y))));
}
