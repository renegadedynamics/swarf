using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The one check of C9's promise over every kept file: its exported C# compiles, runs, and gives what the graph gives (the
/// same solids, sketch, curve or value, measured alike: <see cref="ExportSweep.Same"/>; the same failure, by its code).
/// Each file is one of three, and none is passed over: it agrees (or the export refuses it with the very code the graph
/// fails with); the export refuses to write it, with a code, as the graph can't be expressed in C# (<see cref="Unwritable"/>,
/// the table in C9); or it is a known fault (<see cref="KnownFaults"/>), listed with its date, on which this test fails
/// once it is mended, so that list can only shrink.
/// </summary>
public sealed class ExportSweepTests(ITestOutputHelper output)
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    /// <summary>The files whose graph the C# export can't express, refused with a code of the export's own (C9's table).</summary>
    public static readonly IReadOnlyDictionary<string, string> Unwritable = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // A loop with no From: its running result has nothing to start as in C#; the graph runs it, here giving no passes.
        ["operations/flow.repeat.swarf"] = ExportException.Unwritten,
        ["operations/flow.until.swarf"] = ExportException.Unwritten,
        ["operations/flow.while.swarf"] = ExportException.Unwritten,
    };

    /// <summary>Known faults of the export, by file, each with its date and what is wrong; mended ones are taken off.</summary>
    public static readonly IReadOnlyDictionary<string, string> KnownFaults = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // The roadmap's known faults (22 November 2026): an empty intersection is a part in the code; a choice that isn't
        // one, with a step off, doesn't compile.

        // Found by this sweep, 22 November 2026: the app's own check isn't in the code, which throws Kerf's or .NET's words, or
        // builds what the graph refuses.
        ["problems/ellipse-without-an-axis.swarf"] = "22 November 2026: the app's check of a drawing isn't in the code",
        ["problems/selector-by-radius.swarf"] = "22 November 2026: the app's check of a selector isn't in the code",
        ["problems/model-edge-gone-held-to-nothing.swarf"] = "22 November 2026: the code throws where the graph gives the sketch",

        // Found when the sweep began reading what the code keeps of the warnings, 22 November 2026: a mirror that is its solid
        // itself, which Swarf says (swarf.mirror-same) in place of the join adding nothing, is said by the code as the join.
        ["operations/op.mirror.swarf"] = "22 November 2026: the code keeps swarf.join-nothing where Swarf says swarf.mirror-same",
    };

    private enum Outcome
    {
        Agrees,
        RefusedAsTheGraphFails,
        Unwritable,
        Fault,
    }

    private sealed record Row(string File, Outcome Outcome, string Why);

    /// <summary>Every kept file exported and its code built, each said as one of the three; known faults that agree now
    /// fail the test, so the list is kept true.</summary>
    [Fact]
    public async Task Every_kept_file_exports_code_that_gives_the_graphs_result()
    {
        var rows = await Sweep();
        foreach (var group in rows.GroupBy(r => r.Outcome).OrderBy(g => g.Key))
        {
            output.WriteLine($"{group.Key}: {group.Count()}");
        }

        foreach (var row in rows.Where(r => r.Outcome != Outcome.Agrees || r.Why.Length > 0))
        {
            output.WriteLine($"  {row.Outcome} {row.File}: {row.Why}");
        }

        var unlisted = rows.Where(r => r.Outcome == Outcome.Fault && !KnownFaults.ContainsKey(r.File)).Select(r => $"{r.File}: {r.Why}").ToList();
        var mended = rows.Where(r => r.Outcome != Outcome.Fault && KnownFaults.ContainsKey(r.File)).Select(r => $"{r.File} ({r.Outcome})").ToList();
        var gone = KnownFaults.Keys.Concat(Unwritable.Keys).Where(f => rows.All(r => r.File != f)).ToList();
        Assert.True(unlisted.Count == 0, $"{unlisted.Count} files whose code doesn't give the graph's result:\n{string.Join("\n", unlisted)}");
        Assert.True(mended.Count == 0, $"Known faults now mended: take them off the list:\n{string.Join("\n", mended)}");
        Assert.True(gone.Count == 0, $"Listed files that aren't kept files: {string.Join(", ", gone)}");
    }

    /// <summary>
    /// No exported program holds what only a test uses (ExportedSource's <c>&lt;not-exported&gt;</c> parts): every kept
    /// file's code, with nothing off and with each step that can be suppressed toggled, is read for the words that mark
    /// test plumbing, so a hook written into the exported region is caught; and for <c>dynamic</c>, as nothing in exported
    /// code is bound only where it runs (a value the exporter can't type is an object, cast to what takes it).
    /// </summary>
    [Fact]
    public async Task No_exported_program_holds_test_plumbing()
    {
        string[] plumbing = ["Probe", "endRule", "not-exported", "Zz", "AsyncLocal", "InternalsVisibleTo", "withoutTheEndRule", "dynamic"];
        var root = ExportSweep.Root();
        var found = new List<string>();
        var read = 0;
        foreach (var file in ExportSweep.KeptFiles(root))
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token));
            var variants = graph.EveryNode().Where(n => Core.Graphs.HandingOn.CanSuppress(graph, n.Id)).Select(n => graph.Replace(n with { Suppressed = !n.Suppressed })).Prepend(graph);
            foreach (var variant in variants)
            {
                string code;
                try
                {
                    code = CSharpExport.Export(variant);
                }
                catch (ExportException)
                {
                    continue;
                }

                read++;
                found.AddRange(plumbing.Where(w => code.Contains(w, StringComparison.Ordinal)).Select(w => $"{file}: {w}"));
            }
        }

        output.WriteLine($"{read} programs read.");
        Assert.True(read > 200, $"Only {read} programs were read.");
        Assert.True(found.Count == 0, $"Test plumbing in exported code:\n{string.Join("\n", found.Distinct())}");
    }

    private static async Task<List<Row>> Sweep()
    {
        var root = ExportSweep.Root();
        var rows = new List<Row>();
        var programs = new List<(string File, string Code, Value? Expected, IReadOnlySet<string> Warned)>();
        foreach (var file in ExportSweep.KeptFiles(root))
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token));
            var results = await new Evaluator().Evaluate(graph, Token);
            var expected = ExportSweep.Expected(graph, results);
            try
            {
                programs.Add((file, CSharpExport.Export(graph, results: results), expected, ExportSweep.Warned(results)));
            }
            catch (ExportException e)
            {
                // The graph's own failure, by its code; or nothing to export where the graph gives nothing (every node off).
                var code = e.Code;
                rows.Add(expected is ErrorValue failed && failed.Code == code || expected is null && code == ExportException.Nothing
                    ? new Row(file, Outcome.RefusedAsTheGraphFails, code)
                    : Unwritable.TryGetValue(file, out var listed) && code == listed
                        ? new Row(file, Outcome.Unwritable, code)
                        : new Row(file, Outcome.Fault, $"refused ({code ?? "no code"}), where the graph gives {Said(expected)}: {e.Message}"));
            }
        }

        var kept = new List<IReadOnlyList<string>>();
        var built = ExportSweep.Build([.. programs.Select(p => p.Code)], kept);
        for (var i = 0; i < programs.Count; i++)
        {
            var (file, code, expected, warned) = programs[i];
            // The warnings (C9's rule): every one Swarf gave is in the header, and the code keeps none Swarf didn't give.
            var unsaid = warned.Where(w => !code.Contains($"({w})", StringComparison.Ordinal)).ToList();
            var invented = kept[i].Where(w => !warned.Contains(w)).Distinct().ToList();
            rows.Add(!ExportSweep.Same(expected, built[i], out var why, warned) ? new Row(file, Outcome.Fault, why)
                : unsaid.Count > 0 ? new Row(file, Outcome.Fault, $"the header doesn't say Swarf's warnings {string.Join(", ", unsaid)}")
                : invented.Count > 0 ? new Row(file, Outcome.Fault, $"the code keeps warnings Swarf didn't give: {string.Join(", ", invented)}")
                : new Row(file, Outcome.Agrees, kept[i].Count > 0 ? $"kept {string.Join(", ", kept[i].Distinct())}" : ""));
        }

        return [.. rows.OrderBy(r => r.File, StringComparer.Ordinal)];
    }

    private static string Said(Value? value) => value switch
    {
        null => "nothing",
        ErrorValue e => $"an error ({e.Code})",
        _ => value.Kind.ToString(),
    };
}
