using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The exported C# with a step off builds what the graph gives (D2 of docs/format-4.md, "Suppress"), for every kept file
/// and every node in it that can be suppressed, measured as <see cref="ExportSweepTests"/> measures it (a failure by its
/// code). All of one run's code is compiled at once, each in a namespace of its own. The ordinary run takes the kept
/// files of suppressed forms and every eighth of the rest; <c>SWARF_EXPORT_ALL=1</c> takes every kept file. A file whose
/// export with nothing off is listed by <see cref="ExportSweepTests"/> (a known fault, or a graph the export can't write)
/// is named in the output and its steps off aren't compared: that is the export's own fault, not a step off's.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(73, "One case, which compiles the C# of each step suppressed in turn: 57 to 73 s on a loaded machine (25 December 2026).")]
public sealed class SuppressExportSweepTests(ITestOutputHelper output)
{
    public const string AllSwitch = "SWARF_EXPORT_ALL";

    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    private sealed record Case(string File, string Off, string Code, Value? Expected, IReadOnlySet<string> Warned);

    private const string LidOfNothing =
        "22 December 2026: the export refuses faces selected of a group with nothing in it by a code of its own (swarf.export-csharp-unwritten), where the graph gives a list whose item failed";

    private const string BinWithoutItsList =
        "22 December 2026: with a value the bin's sections are drawn from off, the graph hands on what still works, where the exported code goes on to loft an empty list and is refused";

    private const string HingeWithoutItsPart =
        "24 December 2026: with a value or a part the hinge is made from off, a joint frame's face is of a shape with none, which the graph says (swarf.selects-nothing) and the exported code throws with no code";

    private const string HingeColours =
        "24 December 2026: with the length off two of the hinge's parts come out alike, and the graph gives them one automatic colour where the code gives two; the shapes agree";

    private const string BinsBranches = "22 December 2026: with a list off in one branch of an if, its branches give a solid and a list, which the export can't write";

    /// <summary>Known faults of a step off, by file and step, each with its date; one mended fails the test (with the
    /// switch, where every file is swept) until it is taken off.</summary>
    private static readonly IReadOnlyDictionary<string, string> KnownSteps = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // Reached once the file's export with nothing off refused with the graph's code, and so was swept.
        ["problems/made-by-a-step-before.swarf, op.fillet off"] =
            "22 November 2026: the export refuses a made-by step whose selector is of a step off, which the graph follows through it",
        // Reached on 22 December 2026, when new kept files moved which one in eight is swept.
        ["lidded-box.swarf, inputs off"] = LidOfNothing, ["lidded-box.swarf, length off"] = LidOfNothing, ["lidded-box.swarf, width off"] = LidOfNothing,
        ["lidded-box.swarf, height off"] = LidOfNothing, ["lidded-box.swarf, block off"] = LidOfNothing,
        // Reached the same way by the kept files of a loft joined at named points; the commit before them gives the same nine.
        ["gridfinity-bin.swarf, value.list off"] = BinsBranches,
        ["gridfinity-bin.swarf, gridfinity off"] = BinWithoutItsList, ["gridfinity-bin.swarf, pitch off"] = BinWithoutItsList,
        ["gridfinity-bin.swarf, clearance off"] = BinWithoutItsList, ["gridfinity-bin.swarf, corner off"] = BinWithoutItsList,
        ["gridfinity-bin.swarf, foot_lower_slope off"] = BinWithoutItsList, ["gridfinity-bin.swarf, foot_upper_slope off"] = BinWithoutItsList,
        ["gridfinity-bin.swarf, outline off"] = BinWithoutItsList,
        // Reached on 24 December 2026, when the kept files of moved faces and smooth runs moved which one in eight is swept.
        ["hinged-box.swarf, length off"] = HingeColours,
        ["hinged-box.swarf, knuckle_length off"] = HingeWithoutItsPart, ["hinged-box.swarf, derived off"] = HingeWithoutItsPart,
        ["hinged-box.swarf, half off"] = HingeWithoutItsPart, ["hinged-box.swarf, part.cylinder off"] = HingeWithoutItsPart,
    };

    [Fact]
    public async Task Each_step_off_the_exported_code_builds_what_the_graph_gives()
    {
        var root = ExportSweep.Root();
        var all = Environment.GetEnvironmentVariable(AllSwitch) == "1";
        var files = ExportSweep.KeptFiles(root);
        files = all ? files : [.. files.Where((f, i) => f.StartsWith("suppressed/", StringComparison.Ordinal) || i % 8 == 0)];
        var listed = files.Where(f => ExportSweepTests.KnownFaults.ContainsKey(f) || ExportSweepTests.Unwritable.ContainsKey(f)).ToList();
        files = [.. files.Except(listed)];

        var cases = new List<Case>();
        var failures = new List<(string Step, string Why)>();
        foreach (var file in files)
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token));
            var evaluator = new Evaluator();
            foreach (var node in graph.EveryNode().Where(n => HandingOn.CanSuppress(graph, n.Id)).ToList())
            {
                var off = graph.Replace(node with { Suppressed = !node.Suppressed });
                var results = await evaluator.Evaluate(off, Token);
                var label = $"{node.Name ?? node.Operation} {(node.Suppressed ? "on" : "off")}";
                var expected = ExportSweep.Expected(off, results);
                try
                {
                    cases.Add(new Case(file, label, CSharpExport.Export(off), expected, ExportSweep.Warned(results)));
                }
                catch (ExportException e)
                {
                    // Every node off with nothing is said, by the export and the graph alike; a refusal where the graph fails
                    // (a Move of a group whose every shape is off) is the same answer where its code is the graph's.
                    var same = expected is ErrorValue failed ? failed.Code == e.Code
                        : expected is null && e.Code == ExportException.Nothing;
                    if (!same)
                    {
                        failures.Add(($"{file}, {label}", $"refused ({e.Code}), where the graph gives {expected?.Summary ?? "nothing"}: {e.Message}"));
                    }
                }
            }
        }

        var built = ExportSweep.Build([.. cases.Select(c => c.Code)]);
        for (var i = 0; i < cases.Count; i++)
        {
            if (!ExportSweep.Same(cases[i].Expected, built[i], out var why, cases[i].Warned))
            {
                failures.Add(($"{cases[i].File}, {cases[i].Off}", why));
            }
        }

        var known = failures.Where(f => KnownSteps.ContainsKey(f.Step)).ToList();
        var unlisted = failures.Except(known).Select(f => $"{f.Step}: {f.Why}").ToList();
        var steps = cases.Select(c => $"{c.File}, {c.Off}").ToHashSet(StringComparer.Ordinal);
        var mended = KnownSteps.Keys.Where(k => steps.Contains(k) && known.All(f => f.Step != k)).ToList();
        output.WriteLine($"{files.Count} kept files, {cases.Count} steps off compared by building their exported code; {known.Count} known faults, " +
                         $"{unlisted.Count} others. Not compared, as their export with nothing off is listed by ExportSweepTests: {string.Join(", ", listed)}.");
        Assert.True(unlisted.Count == 0, $"{unlisted.Count} of {cases.Count}:\n{string.Join("\n", unlisted.Take(30))}");
        Assert.True(mended.Count == 0, $"Known faults now mended: take them off the list: {string.Join("; ", mended)}");
    }
}
