using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using static Kerf.Swarf.Core.Tests.MovedParts;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Whether a selection that went to other edges or faces is said (C14), counted over ordinary edits, one at a time and two at once, of
/// plates with holes and posts and of sketches with circles. Each part is described by its things, each with a name that every edit keeps, so
/// what was selected and what is can be told apart by name, whatever the comparison makes of them: a <b>silent change</b> is a selection of
/// other things with nothing said; a <b>false alarm</b> is one of the very same things that is said to have changed.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(40, "some hundreds of small parts, each built as it was and as it is.")]
public sealed class MovedSelectionSweepTests(ITestOutputHelper output)
{
    // ----- Counted

    private sealed record Taken(string[] Names, Expectation Is);

    private sealed record Made(Plate Plate, ModelShape Shape, string Looks);

    private static async Task<Made?> Build(Plate plate)
    {
        var graph = Linked(Nodes(plate));
        var value = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
        var shape = value switch { PartValue v => (ModelShape)v.Part, SketchValue s => s.Sketch, _ => null };
        return shape is null ? null : new Made(plate, shape, Seen(shape, moved: true));
    }

    private static async Task<bool> LooksUnturned(Made made) =>
        made.Plate.Motion.Length > 0 && await Build(made.Plate with { Motion = [] }) is { } still && still.Looks == made.Looks;

    private static Taken? Take(Made made, bool faces, string rule)
    {
        var steps = SelectorSteps.Parse(rule);
        try
        {
            if (faces)
            {
                var some = steps.Faces(made.Shape);
                return some.Count == 0 ? null : new([.. some.Select(f => Name(made.Plate, f)).Order(StringComparer.Ordinal)], Expectation.Of(some, made.Shape));
            }

            var edges = steps.Edges(made.Shape);
            return edges.Count == 0 ? null : new([.. edges.Select(e => Name(made.Plate, e)).Order(StringComparer.Ordinal)], Expectation.Of(edges, made.Shape));
        }
        catch (SelectorException)
        {
            return null; // refused, and so said
        }
    }

    [Fact]
    public async Task What_is_silent_and_what_is_said_for_nothing()
    {
        var (silent, falsely) = (new List<string>(), new List<string>());
        var (same, changed, alike) = (0, 0, 0);
        var random = new Random(24);
        foreach (var plate in Plates())
        {
            var was = (await Build(plate))!;
            var taken = Rules.Select(r => Take(was, r.Faces, r.Rule)).ToArray();
            var edits = Edits(plate).ToArray();
            var pairs = Enumerable.Range(0, 60).Select(_ => (A: edits[random.Next(edits.Length)], B: edits[random.Next(edits.Length)])).Where(e => e.A.What != e.B.What);
            var all = edits.Select(e => (e.What, Now: e.Made(plate))).Concat(pairs.Select(e => (What: $"{e.A.What}, {e.B.What}", Now: e.A.Made(plate) is { } a ? e.B.Made(a) : null)));
            foreach (var (what, now) in all.DistinctBy(e => e.What))
            {
                if (now is null || await Build(now) is not { } made)
                {
                    continue;
                }

                // Turned or mirrored, and just as it would look had it not been: nothing there to tell.
                // One gone and another put in, in one edit, is one moved, for all that is there to see.
                var unseen = (what.Contains("another added", StringComparison.Ordinal) && what.Contains("off ", StringComparison.Ordinal)) || was.Looks == made.Looks || await LooksUnturned(made);
                for (var i = 0; i < Rules.Length; i++)
                {
                    if (taken[i] is not { } then || Take(made, Rules[i].Faces, Rules[i].Rule) is not { } isNow)
                    {
                        continue;
                    }

                    var said = then.Is.Differences(isNow.Is, Rules[i].Faces ? "faces" : "edges");
                    var here = $"{plate.Name}: {what}: {Rules[i].Rule}";
                    if (then.Names.SequenceEqual(isNow.Names))
                    {
                        same++;
                        if (said is not null)
                        {
                            falsely.Add($"{here}: {said}");
                        }
                    }
                    else if (unseen)
                    {
                        alike++;
                    }
                    else
                    {
                        changed++;
                        if (said is null)
                        {
                            silent.Add($"{here}: {string.Join(", ", then.Names.Except(isNow.Names))} became {string.Join(", ", isNow.Names.Except(then.Names))}");
                        }
                    }
                }
            }
        }

        var counted = string.Create(CultureInfo.InvariantCulture, $"{silent.Count} silent of {changed} real changes; {falsely.Count} false alarms of {same} unchanged ({falsely.Count(f => !f.Split(": ")[1].Contains(','))} at one edit); {alike} looked the same.");
        output.WriteLine(counted);
        if (Environment.GetEnvironmentVariable("SWARF_SWEEP_TO") is { } file)
        {
            await File.WriteAllLinesAsync(file, [counted, .. silent.Select(s => $"SILENT {s}"), .. falsely.Select(s => $"FALSE {s}")], TestContext.Current.CancellationToken);
        }

        Assert.True(silent.Count == 0, $"{counted}\n{string.Join("\n", silent.Take(40))}");
    }
}
