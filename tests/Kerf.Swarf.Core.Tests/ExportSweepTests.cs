using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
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
[Kerf.Swarf.Tests.RunsLong(164, "Each case goes through every kept file, its exported program built: 164 s for the longest, the three slowest classes run together (25 December 2026).")]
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

        // Found by this sweep with the Gridfinity bin, 5 December 2026: a sketch's dimension driven negative inside a function
        // (the bin's Outline, its width from a grid count made negative) is the graph's swarf.drawing, but the code hands it to
        // Kerf unchecked, which throws its own words with no code.
        ["gridfinity-bin.swarf, units_deep = -1"] = "5 December 2026: a driven sketch dimension made negative isn't checked in the code",
        ["gridfinity-bin.swarf, units_wide = -2"] = "5 December 2026: a driven sketch dimension made negative isn't checked in the code",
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
        foreach (var outcome in rows.GroupBy(r => r.File.StartsWith("sweep/", StringComparison.Ordinal) ? "the sweep's own models" : r.File.Contains(", ", StringComparison.Ordinal) ? "with a parameter changed" : "kept files as they are"))
        {
            output.WriteLine($"{outcome.Key}: {string.Join(", ", outcome.GroupBy(r => r.Outcome).Select(g => $"{g.Key} {g.Count()}"))}");
        }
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
    public async Task No_exported_program_holds_test_plumbing() => await NoPlumbing();

    /// <summary>
    /// The exported program stays a maker's program (C9): the model first, as it reads without Swarf's checks, and what
    /// Swarf adds after it under one heading, only what it uses. A centred box carries nothing; the bracket's model is
    /// within ten lines of what it was before the checks came (205 lines, 22 November 2026: the review's base).
    /// </summary>
    [Fact]
    public async Task The_exported_program_carries_only_what_it_uses_after_the_model()
    {
        var root = ExportSweep.Root();
        var counts = new Dictionary<string, (int Model, int All)>(StringComparer.Ordinal);
        foreach (var file in new[] { "forms/box-centred.swarf", "forms/join-a-list-of-tools.swarf", "hole-plate.swarf", "bracket.swarf", "spacer.swarf", "imports/svg-slot-extruded.swarf" })
        {
            var code = CSharpExport.Export(GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token)));
            var lines = code.Split('\n');
            var heading = Array.FindIndex(lines, l => l.Trim() == CSharpExport.HelpersHeading);
            counts[file] = (heading < 0 ? lines.Length : heading, lines.Length);
            output.WriteLine($"{file}: {lines.Length} lines, the model's {counts[file].Model}, Swarf's checks {lines.Length - counts[file].Model}");
            if (Environment.GetEnvironmentVariable("TIDY3_PRINT") is { } folder)
            {
                File.WriteAllText(Path.Combine(folder, file.Replace('/', '-') + ".cs"), code);
            }
            // Nothing of Swarf's between the maker's steps: no helper class or member before the heading.
            Assert.DoesNotContain("private static class", heading < 0 ? code : string.Join('\n', lines[..heading]), StringComparison.Ordinal);
        }

        Assert.Equal(counts["forms/box-centred.swarf"].Model, counts["forms/box-centred.swarf"].All); // no helper section at all
        Assert.True(counts["forms/box-centred.swarf"].All <= 20, $"A centred box is {counts["forms/box-centred.swarf"].All} lines.");
        Assert.True(counts["bracket.swarf"].Model <= 205 + 10, $"The bracket's model is {counts["bracket.swarf"].Model} lines.");
    }

    // The async-local values a program holds that are no test's: Instance's way and the call being made (C14), and what Warned
    // keeps (C9), each with the flow of the work.
    private static readonly string[] Flowing =
    [
        "System.Threading.AsyncLocal<(string Way, string Named)?> Current = new();",
        "System.Threading.AsyncLocal<(string Call, string Name)?> Calling = new();",
        "System.Threading.AsyncLocal<System.Collections.Generic.List<Warning>?> Current = new();",
    ];

    private async Task NoPlumbing()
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
                code = Flowing.Aggregate(code, (c, f) => c.Replace(f, "", StringComparison.Ordinal));
                found.AddRange(plumbing.Where(w => code.Contains(w, StringComparison.Ordinal)).Select(w => $"{file}: {w}"));
            }
        }

        output.WriteLine($"{read} programs read.");
        Assert.True(read > 200, $"Only {read} programs were read.");
        Assert.True(found.Count == 0, $"Test plumbing in exported code:\n{string.Join("\n", found.Distinct())}");
    }

    // What the sweep runs: a kept file as it is, or with one of its parameters changed (and Build given the same value),
    // or one of the sweep's own models.
    private sealed record Case(string Label, Graph Graph, IReadOnlyDictionary<string, double>? Set = null);

    private static async Task<List<Row>> Sweep()
    {
        var root = ExportSweep.Root();
        var cases = new List<Case>();
        foreach (var file in ExportSweep.KeptFiles(root))
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token));
            cases.Add(new Case(file, graph));
            // Each parameter of Build changed, the graph's node and Build's argument alike: to a value the app takes, and to
            // one it may refuse (the review: Build(length: -5) is exactly where a maker needs the app's words).
            foreach (var p in graph.Nodes.Where(n => n.IsParameter && !n.Suppressed && n.Operation == "value.number" && n.Arguments.GetValueOrDefault("value") is Literal { Value: NumberValue }))
            {
                var n = (NumberValue)((Literal)p.Arguments["value"]).Value;
                foreach (var v in new[] { n.Number * 1.25, -n.Number })
                {
                    cases.Add(new Case($"{file}, {p.Name} = {v.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
                        graph.Replace(p.WithArgument("value", new Literal(n with { Number = v }))), new Dictionary<string, double> { [p.Id.ToString()] = v }));
                }
            }
        }

        cases.AddRange(SweepModels.All().Select(m => new Case(m.Label, m.Graph)));

        var rows = new List<Row>();
        var programs = new List<(string File, string Code, Value? Expected, IReadOnlySet<string> Warned, IReadOnlyCollection<string>? Node, IReadOnlyDictionary<string, object?>? Arguments)>();
        foreach (var c in cases)
        {
            var results = await new Evaluator().Evaluate(c.Graph, Token);
            var expected = ExportSweep.Failing(c.Graph, results, out var failed);
            try
            {
                var code = CSharpExport.Export(c.Graph, out var names, results: results);
                // The node that failed, and what holds it (a call, a loop, a branch): the code's failure passes through one.
                var node = failed is { } f && c.Graph.Find(f) is { } place
                    ? place.Owners.Select(o => o.Owner.Id).Append(f).Where(names.ContainsKey).Select(id => names[id]).ToList()
                    : null;
                var arguments = c.Set?.ToDictionary(kv => names[c.Graph.AllNodes().First(n => n.Id.ToString() == kv.Key).Id], kv => (object?)kv.Value, StringComparer.Ordinal);
                programs.Add((c.Label, code, expected, ExportSweep.Warned(results), node, arguments));
            }
            catch (ExportException e)
            {
                // The graph's own failure, by its code; or nothing to export where the graph gives nothing (every node off).
                var code = e.Code;
                rows.Add(expected is ErrorValue error && error.Code == code || expected is null && code == ExportException.Nothing
                    ? new Row(c.Label, Outcome.RefusedAsTheGraphFails, code)
                    : Unwritable.TryGetValue(c.Label.Split(", ")[0], out var listed) && code == listed
                        ? new Row(c.Label, Outcome.Unwritable, code)
                        : new Row(c.Label, Outcome.Fault, $"refused ({code ?? "no code"}), where the graph gives {Said(expected)}: {e.Message}"));
            }
        }

        var kept = new List<IReadOnlyList<string>>();
        var strays = new List<string>();
        var built = ExportSweep.Build([.. programs.Select(p => p.Code)], kept, [.. programs.Select(p => p.Arguments ?? new Dictionary<string, object?>())], strays);
        // No member of the model's class is Swarf's: a stray is a fault of every program it is in.
        rows.AddRange(strays.Distinct().Select(s => new Row("stray: " + s, Outcome.Fault, "a member of the model's class is Swarf's")));
        for (var i = 0; i < programs.Count; i++)
        {
            var (file, code, expected, warned, node, _) = programs[i];
            // The warnings (C9's rule): every one Swarf gave is in the header, and the code keeps none Swarf didn't give.
            var unsaid = warned.Where(w => !code.Contains($"({w})", StringComparison.Ordinal)).ToList();
            var invented = kept[i].Where(w => !warned.Contains(w)).Distinct().ToList();
            // A selection checked against what it remembered (D6), in a function's or a loop's body against its case for each
            // call and pass (C14): where the graph says it changed, so does the code.
            var notKept = warned.Contains(Operations.BuiltIn.SelectionChanged) &&
                          (code.Contains("Selections.Expectation.Checked(", StringComparison.Ordinal) || code.Contains("Instance.Checked(", StringComparison.Ordinal)) &&
                          !kept[i].Contains(Operations.BuiltIn.SelectionChanged);
            rows.Add(!ExportSweep.Same(expected, built[i], out var why, warned, node) ? new Row(file, Outcome.Fault, why)
                : unsaid.Count > 0 ? new Row(file, Outcome.Fault, $"the header doesn't say Swarf's warnings {string.Join(", ", unsaid)}")
                : invented.Count > 0 ? new Row(file, Outcome.Fault, $"the code keeps warnings Swarf didn't give: {string.Join(", ", invented)}")
                : notKept ? new Row(file, Outcome.Fault, "Swarf says a selection changed, and the code, which checks its selections, doesn't")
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
