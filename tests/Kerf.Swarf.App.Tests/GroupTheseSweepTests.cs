using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Tests;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Group these never changes the model, and Ungroup undoes it to the file as it was (C15, proposed 23 November 2026;
/// <see cref="Grouping"/>), over the kept files (<c>tests/files/4</c>): in every block of each (the graph, a group's, a
/// list's, a branch's, a loop's, a function's body; not a sketch's drawing), every run of one, two and three siblings side
/// by side, and the whole block. Each run Group these takes is held to four things: the file it writes reads back the same;
/// every node outside the group (and what holds it) gives what it gave, and the graph's result the same shape; Ungroup of
/// the group made gives the file as it was, byte for byte, but for a name given on the way; and the exported C# builds
/// what the graph gave (compiled, as <see cref="ExportSweep"/> builds it), where the file's own export did. A run whose
/// group is the graph's result gives the group's shape, in the graph and the exported C# alike, as it gave the node. Every
/// refusal is counted by its reason. The ordinary run takes every eighth kept file without a thread; <c>SWARF_EXPORT_ALL=1</c>
/// takes them all, and the slow suite (<c>SWARF_SLOW_SUITE=1</c>) the threaded ones of the eighth too.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(104, "Every run of a sample of the kept files grouped and its program built: an M8 bolt's 1 min 45 s on a loaded machine (24 November 2026).")]
public sealed class GroupTheseSweepTests(ITestOutputHelper output)
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;
    private static readonly Registry Registry = Registry.Default;

    private sealed record Case(string Run, string Code, Value? Expected, IReadOnlySet<string> Warned);

    // The cases: the sample's files without a thread together, then each threaded one on its own. All in one test took two
    // and a half minutes (24 November 2026), past the run's two-minute hang limit when it was the last test running; a
    // threaded file is most of that, its thread worked out again for each run grouped and for each program.
    private const string Unthreaded = "every kept file in the sample without a thread";

    /// <summary>The cases: <see cref="Unthreaded"/>, then each threaded kept file in the sample, with the slow suite
    /// (<see cref="SlowSuite"/>) or every kept file. The ordinary run's sample holds one, the M8 bolt, a case of 1 min 55 s
    /// on a loaded machine (25 November 2026). Grouping a thread and putting it back byte for byte is held in the ordinary
    /// run by GroupTheseReviewTests (GroupCheck), over every run of the threaded kept files it picks (the bolt's first
    /// only).</summary>
    public static TheoryData<string> Groups()
    {
        var root = ExportSweep.Root();
        var data = new TheoryData<string> { Unthreaded };
        var threaded = SlowSuite.On || Environment.GetEnvironmentVariable("SWARF_EXPORT_ALL") == "1";
        foreach (var file in Sample(root).Where(f => threaded && ExportSweep.Threaded(root, f)))
        {
            data.Add(file);
        }

        return data;
    }

    // The ordinary run's sample, every eighth kept file; every one with SWARF_EXPORT_ALL=1.
    private static List<string> Sample(string root)
    {
        var all = Environment.GetEnvironmentVariable("SWARF_EXPORT_ALL") == "1";
        var files = ExportSweep.KeptFiles(root);
        return all ? files : [.. files.Where((_, i) => i % 8 == 0)];
    }

    [Theory]
    [MemberData(nameof(Groups))]
    public async Task Group_these_changes_nothing_and_ungroup_puts_every_kept_file_back_byte_for_byte(string which)
    {
        var root = ExportSweep.Root();
        List<string> files = which == Unthreaded ? [.. Sample(root).Where(f => !ExportSweep.Threaded(root, f))] : [which];

        var failures = new List<string>();
        var refusals = new SortedDictionary<string, int>(StringComparer.Ordinal);
        // The graph's last node refused, by what it is: the node the result would no longer be.
        var lasts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var cases = new List<Case>();
        var baselines = new List<Case>();
        int grouped = 0, last = 0, named = 0;
        foreach (var file in files)
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token));
            var written = GraphFile.Write(graph);
            var evaluator = new Evaluator();
            var before = await evaluator.Evaluate(graph, Token);
            // The file's own export, built beside the runs': a run's code is compared only where this agrees.
            var exported = Export(graph);
            if (exported is not null)
            {
                baselines.Add(new Case(file, exported, ExportSweep.Expected(graph, before), ExportSweep.Warned(before)));
            }

            foreach (var run in Runs(graph))
            {
                var label = $"{file}, {string.Join(" ", run.Select(id => graph.Find(id)!.Node.Name ?? graph.Find(id)!.Node.Operation))}";
                var plan = Grouping.These(graph, Registry, run, before);
                if (plan.Refused is { } refused)
                {
                    var reason = Reason(refused);
                    refusals[reason] = refusals.GetValueOrDefault(reason) + 1;
                    if (reason == "The graph's result is its last node")
                    {
                        var what = graph.Find(run[^1])!.Node.Operation;
                        lasts[what] = lasts.GetValueOrDefault(what) + 1;
                    }

                    continue;
                }

                grouped++;
                var after = plan.Graph!;
                var text = GraphFile.Write(after);
                if (GraphFile.Write(GraphFile.Read(text)) != text)
                {
                    failures.Add($"{label}: the grouped file doesn't read back as it was written");
                }

                // Ungroup: the file as it was, with only the names given on the way.
                var expected = graph;
                foreach (var (id, _) in plan.Named)
                {
                    expected = expected.Replace(expected[id].WithName(after[id].Name));
                }

                named += plan.Named.Count > 0 ? 1 : 0;
                var back = Grouping.Ungroup(after, Registry, plan.Group!.Value);
                if (back.Refused is { } notBack)
                {
                    failures.Add($"{label}: Ungroup refused: {notBack}");
                }
                else if (GraphFile.Write(back.Graph!) is var again && again != GraphFile.Write(expected))
                {
                    failures.Add($"{label}: Ungroup didn't give the file back as it was{(plan.Named.Count > 0 ? " (with the names given)" : "")}: {FirstDifference(GraphFile.Write(expected), again)}");
                }

                // The model: every node outside the group and what holds it, and the graph's result.
                var results = await evaluator.Evaluate(after, Token);
                var holders = graph.Find(run[0])!.Owners.Select(o => o.Owner.Id).ToHashSet();
                var inside = run.SelectMany(id => Deleting.Inside(graph[id])).ToHashSet();
                foreach (var node in graph.AllNodes().Where(n => !inside.Contains(n.Id) && !holders.Contains(n.Id)))
                {
                    if (!ExportSweep.SameValue(before.GetValueOrDefault(node.Id), results.GetValueOrDefault(node.Id), out var why))
                    {
                        failures.Add($"{label}: {node.Name ?? node.Operation} changed: {why}");
                    }
                }

                if (after.Nodes[^1].Id == plan.Group)
                {
                    last++;
                }

                var result = ExportSweep.Expected(after, results);
                var was = ExportSweep.Expected(graph, before);
                // A group as the graph's result is its shape (ExportSweep.Expected), as the view, the exports and the code take it.
                if (!ExportSweep.SameValue(was, result, out var whyResult))
                {
                    failures.Add($"{label}: the graph's result changed: {whyResult}");
                }

                // The exported C#: what the graph gave before it was grouped.
                try
                {
                    cases.Add(new Case(label + " | " + file, CSharpExport.Export(after), was, ExportSweep.Warned(results)));
                }
                catch (ExportException e) when (exported is not null)
                {
                    failures.Add($"{label}: the export refused the grouped graph ({e.Code}: {e.Message}) where it wrote the file's own");
                }
                catch (ExportException)
                {
                    // Refused with the file's own: the export's own fault, not the group's.
                }
            }
        }

        // Every program at once, the files' own first.
        var built = ExportSweep.Build([.. baselines.Select(b => b.Code), .. cases.Select(c => c.Code)]);
        var agreeing = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < baselines.Count; i++)
        {
            if (ExportSweep.Same(baselines[i].Expected, built[i], out _, baselines[i].Warned))
            {
                agreeing.Add(baselines[i].Run);
            }
        }

        var compared = 0;
        for (var i = 0; i < cases.Count; i++)
        {
            var file = cases[i].Run[(cases[i].Run.LastIndexOf(" | ", StringComparison.Ordinal) + 3)..];
            if (!agreeing.Contains(file))
            {
                continue;
            }

            compared++;
            if (!ExportSweep.Same(cases[i].Expected, built[baselines.Count + i], out var why, cases[i].Warned))
            {
                failures.Add($"{cases[i].Run[..cases[i].Run.LastIndexOf(" | ", StringComparison.Ordinal)]}: the exported C# changed: {why}");
            }
        }

        output.WriteLine($"{which}, {files.Count} kept files: {grouped} runs grouped ({last} with the graph's last node, the group then its result; {named} with a node named on the way), " +
                         $"each ungrouped back; {compared} of them compared by building their exported C# ({agreeing.Count} files whose own export agrees). Refused:");
        foreach (var (reason, count) in refusals)
        {
            output.WriteLine($"  {count} × {reason}");
        }

        output.WriteLine($"The graph's last node refused, by the last of the run: {string.Join(", ", lasts.Select(l => $"{l.Value} × {l.Key}"))}.");

        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(30))}");
        Assert.True(grouped > 0, "Nothing was grouped.");
    }

    // The exported C#, or null where the export refuses.
    private static string? Export(Graph graph)
    {
        try
        {
            return CSharpExport.Export(graph);
        }
        catch (ExportException)
        {
            return null;
        }
    }

    // A refusal by its kind: its first words, up to the first name.
    private static string Reason(string refused)
    {
        string[] kinds =
        [
            "is between those selected", "gives the last node of its block", "gives its body's last node", "is the graph's last node, and so its result",
            "The graph's result is its last node", "of the graph, which only a node at the top can be",
            "In a List a group is one item", "What ", "Every node among them that makes a shape is off", "fails (", "A sketch's lines",
            "couldn't be written", "aren't in one block",
        ];
        return kinds.FirstOrDefault(k => refused.Contains(k, StringComparison.Ordinal)) is { } kind ? kind : refused;
    }

    // Every run of one, two and three siblings side by side, and each whole block, in every block but a sketch's drawing.
    private static IEnumerable<NodeId[]> Runs(Graph graph)
    {
        var blocks = new List<IReadOnlyList<Node>> { graph.Nodes };
        blocks.AddRange(graph.Functions.Select(f => (IReadOnlyList<Node>)f.Body));
        foreach (var node in graph.EveryNode().Where(n => n.Operation != Flow.Sketch))
        {
            blocks.AddRange(node.Blocks.Select(b => (IReadOnlyList<Node>)b.Nodes));
        }

        foreach (var nodes in blocks.Where(b => b.Count > 0))
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var length in new[] { 1, 2, 3, nodes.Count })
            {
                for (var i = 0; i + length <= nodes.Count; i++)
                {
                    var run = nodes.Skip(i).Take(length).Select(n => n.Id).ToArray();
                    if (seen.Add(string.Join(",", run.Select(r => r.Value))))
                    {
                        yield return run;
                    }
                }
            }
        }
    }

    private static string FirstDifference(string a, string b)
    {
        var i = 0;
        while (i < a.Length && i < b.Length && a[i] == b[i])
        {
            i++;
        }

        string Around(string s) => s.Substring(Math.Max(0, i - 60), Math.Min(140, s.Length - Math.Max(0, i - 60)));
        return $"at {i}: expected …{Around(a)}… got …{Around(b)}…";
    }
}
