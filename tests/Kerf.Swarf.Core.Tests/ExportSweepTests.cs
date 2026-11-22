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
    public static readonly IReadOnlyDictionary<string, string> Unwritable = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Known faults of the export, by file, each with its date and what is wrong; mended ones are taken off.</summary>
    public static readonly IReadOnlyDictionary<string, string> KnownFaults = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // Found by this sweep, 22 November 2026: the export refuses where the graph fails, but with no code to say it is the
        // graph's own failure.
        ["operations/axis.of-edge.swarf"] = "22 November 2026: refused with no code",
        ["operations/axis.of-face.swarf"] = "22 November 2026: refused with no code",
        ["operations/flow.if.swarf"] = "22 November 2026: refused with no code",
        ["operations/flow.repeat.swarf"] = "22 November 2026: refused with no code",
        ["operations/flow.switch.swarf"] = "22 November 2026: refused with no code",
        ["operations/flow.until.swarf"] = "22 November 2026: refused with no code",
        ["operations/flow.while.swarf"] = "22 November 2026: refused with no code",
        ["operations/list.count.swarf"] = "22 November 2026: refused with no code",
        ["operations/list.push.swarf"] = "22 November 2026: refused with no code",
        ["operations/op.cut.swarf"] = "22 November 2026: refused with no code",
        ["operations/op.hole.swarf"] = "22 November 2026: refused with no code",
        ["operations/op.intersect.swarf"] = "22 November 2026: refused with no code",
        ["operations/op.join.swarf"] = "22 November 2026: refused with no code",
        ["operations/op.loft.swarf"] = "22 November 2026: refused with no code",
        ["operations/op.sweep.swarf"] = "22 November 2026: refused with no code",
        ["operations/op.thicken.swarf"] = "22 November 2026: refused, where the graph gives the solid unchanged with nothing chosen",
        ["operations/plane.of-face.swarf"] = "22 November 2026: refused with no code",
        ["operations/select.edges.swarf"] = "22 November 2026: refused with no code",
        ["operations/select.faces.swarf"] = "22 November 2026: refused with no code",
        ["operations/sketch.regions.swarf"] = "22 November 2026: refused with no code",
        ["operations/value.is-error.swarf"] = "22 November 2026: refused with no code",
        ["problems/hole-size-with-no-row.swarf"] = "22 November 2026: refused with no code",
        ["problems/input-missing.swarf"] = "22 November 2026: refused with no code",
        ["problems/made-by-a-move.swarf"] = "22 November 2026: refused with no code",
        ["problems/made-by-a-step-before.swarf"] = "22 November 2026: refused with no code",
        ["problems/model-edge-shape-deleted.swarf"] = "22 November 2026: refused with no code",
        ["problems/selector-shape-deleted.swarf"] = "22 November 2026: refused with no code",
        ["problems/selector-with-no-rule.swarf"] = "22 November 2026: refused with no code",
        ["problems/spline-of-two-points.swarf"] = "22 November 2026: refused with no code",
        ["suppressed/a-number.swarf"] = "22 November 2026: refused with no code",

        // The roadmap's known faults (22 November 2026): an empty intersection is a part in the code; a choice that isn't
        // one, with a step off, doesn't compile.
        ["problems/empty-intersection.swarf"] = "22 November 2026: an empty intersection gives an empty part",
        ["problems/empty-intersection-of-an-extrusion.swarf"] = "22 November 2026: an empty intersection gives an empty part",
        ["problems/empty-intersection-of-sketches.swarf"] = "22 November 2026: an empty intersection gives an empty sketch",
        ["problems/hole-kind-not-a-choice.swarf"] = "22 November 2026: doesn't compile",
        ["problems/hole-kind-not-an-option.swarf"] = "22 November 2026: doesn't compile",

        // Found by this sweep, 22 November 2026: Kerf's failure is thrown in Kerf's words, its code read from them by nothing.
        ["problems/chamfer-too-large.swarf"] = "22 November 2026: Kerf's failure thrown with no code",
        ["problems/failure-in-a-function.swarf"] = "22 November 2026: Kerf's failure thrown with no code",
        ["problems/failure-in-a-loop.swarf"] = "22 November 2026: Kerf's failure thrown with no code",
        ["problems/fillet-and-what-waits.swarf"] = "22 November 2026: Kerf's failure thrown with no code",
        ["problems/shell-too-thick.swarf"] = "22 November 2026: Kerf's failure thrown with no code",
        ["problems/sketch-in-conflict.swarf"] = "22 November 2026: Kerf's failure thrown with no code",
        ["problems/three-fillets-at-a-corner.swarf"] = "22 November 2026: Kerf's failure thrown with no code",

        // Found by this sweep, 22 November 2026: Swarf's own code written into the program throws the app's refusal with no code.
        ["problems/copy-held-to-its-own-source.swarf"] = "22 November 2026: the sketch's refusal thrown with no code",
        ["problems/offset-collapses.swarf"] = "22 November 2026: the sketch's refusal thrown with no code",
        ["problems/offset-of-an-ellipse.swarf"] = "22 November 2026: the sketch's refusal thrown with no code",
        ["problems/pattern-copy-gone.swarf"] = "22 November 2026: the sketch's refusal thrown with no code",
        ["problems/pattern-count-not-whole.swarf"] = "22 November 2026: the sketch's refusal thrown with no code",
        ["problems/pattern-on-itself.swarf"] = "22 November 2026: the sketch's refusal thrown with no code",
        ["problems/pattern-turned-about-its-own-centre.swarf"] = "22 November 2026: the sketch's refusal thrown with no code",
        ["problems/made-by-a-shell.swarf"] = "22 November 2026: the selector's refusal thrown with no code",
        ["problems/made-by-nothing.swarf"] = "22 November 2026: the selector's refusal thrown with no code",
        ["problems/near-a-tie.swarf"] = "22 November 2026: the selector's refusal thrown with no code",
        ["problems/model-edge-gone.swarf"] = "22 November 2026: the model edge's refusal thrown with no code",
        ["problems/model-edge-to-four-edges.swarf"] = "22 November 2026: the model edge's refusal thrown with no code",

        // Found by this sweep, 22 November 2026: the app's own check isn't in the code, which throws Kerf's or .NET's words, or
        // builds what the graph refuses.
        ["problems/draft-a-sphere.swarf"] = "22 November 2026: the app's check of a draft isn't in the code",
        ["problems/ellipse-without-an-axis.swarf"] = "22 November 2026: the app's check of a drawing isn't in the code",
        ["problems/selector-by-radius.swarf"] = "22 November 2026: the app's check of a selector isn't in the code",
        ["problems/tool-of-the-other-kind.swarf"] = "22 November 2026: the app's check of a Boolean's kinds isn't in the code",
        ["problems/model-edge-edge-on.swarf"] = "22 November 2026: the app's check of a model edge seen edge on isn't in the code",
        ["problems/model-edge-end-on.swarf"] = "22 November 2026: the app's check of a model edge seen end on isn't in the code",
        ["problems/model-edge-ellipse.swarf"] = "22 November 2026: the app's check of a model edge seen as an ellipse isn't in the code, which builds a sketch",
        ["problems/model-edge-gone-held-to-nothing.swarf"] = "22 November 2026: the code throws where the graph gives the sketch",
        ["problems/model-edge-side-lost.swarf"] = "22 November 2026: the code throws the graph's warning with no code to match",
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

        foreach (var row in rows.Where(r => r.Outcome != Outcome.Agrees))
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

    private static async Task<List<Row>> Sweep()
    {
        var root = ExportSweep.Root();
        var rows = new List<Row>();
        var programs = new List<(string File, string Code, Value? Expected)>();
        foreach (var file in ExportSweep.KeptFiles(root))
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token));
            var expected = ExportSweep.Expected(graph, await new Evaluator().Evaluate(graph, Token));
            try
            {
                programs.Add((file, CSharpExport.Export(graph), expected));
            }
            catch (ExportException e)
            {
                var code = ExportSweep.CodeOf(e);
                rows.Add(expected is ErrorValue failed && code is not null && failed.Code == code
                    ? new Row(file, Outcome.RefusedAsTheGraphFails, code)
                    : Unwritable.TryGetValue(file, out var listed) && code == listed
                        ? new Row(file, Outcome.Unwritable, code)
                        : new Row(file, Outcome.Fault, $"refused ({code ?? "no code"}), where the graph gives {Said(expected)}: {e.Message}"));
            }
        }

        var built = ExportSweep.Build([.. programs.Select(p => p.Code)]);
        for (var i = 0; i < programs.Count; i++)
        {
            rows.Add(ExportSweep.Same(programs[i].Expected, built[i], out var why)
                ? new Row(programs[i].File, Outcome.Agrees, "")
                : new Row(programs[i].File, Outcome.Fault, why));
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
