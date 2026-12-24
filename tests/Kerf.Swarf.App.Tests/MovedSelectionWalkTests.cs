using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.MovedParts;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Whether a selection that went to other edges or faces is said (C14) as a maker works: edits made one at a time through the app's own
/// store, up to six of them, each worked out before the next. What was selected and what is are told apart by name
/// (<see cref="Core.Tests.MovedParts"/>). A <b>silent change</b> is a selection of other things than when it was last chosen with nothing
/// said; a <b>false alarm</b>, one of the very same things that warns. Once either is counted the selection is remembered, and the walk goes on.
/// <para>
/// The other walks are those where selections miss edits: two to four at a time made while the selectors are <c>suppressed</c>, while their part
/// is in error (<c>broken</c>), or each before the last is worked out (<c>overtaken</c>); and one where nothing said is ever answered
/// (<c>unanswered</c>), whose selections are held to what was first chosen.
/// </para>
/// </summary>
[Kerf.Swarf.Tests.RunsLong(120, "some hundreds of small parts, each edited through the app's store.")]
public sealed class MovedSelectionWalkTests(ITestOutputHelper output)
{
    private static readonly NodeId Tail = new("tail");

    private static NodeId Selecting(int rule) => new($"rule{rule}");

    // The part's nodes, a last one that every selector is of, and the selectors as the graph before the edit has them.
    private static Graph Drawn(Plate plate, Graph? before, bool broken = false)
    {
        var nodes = Nodes(plate);
        var tail = Node.Create("op.move", 1, ("shape", new NodeReference(nodes[^1].Id)), ("by", broken ? new Missing("by", "what it moved by") : Literals.Vector(0, 0, 0))) with { Id = Tail };
        var selectors = Rules.Select((r, i) => before?.Find(Selecting(i))?.Node ??
            Node.Create(r.Faces ? "select.faces" : "select.edges", 1, ("select", r.Faces ? Sel.Faces(new NodeReference(Tail), r.Rule) : Sel.Edges(new NodeReference(Tail), r.Rule))) with { Id = Selecting(i) });
        return Graph.Of([.. nodes, tail, .. selectors]);
    }

    private static string[]? Names(Plate plate, Value? value) => value switch
    {
        EdgesValue e => [.. e.Edges.Select(x => Name(plate, x)).Order(StringComparer.Ordinal)],
        FacesValue f => [.. f.Faces.Select(x => Name(plate, x)).Order(StringComparer.Ordinal)],
        _ => null,
    };

    // Two run together are one thing, and neither by name.
    private static bool Overlapping(Plate p) => p.Things.Index().Any(a => p.Things.Take(a.Index).Any(b => Math.Sqrt(Math.Pow(a.Item.X - b.X, 2) + Math.Pow(a.Item.Y - b.Y, 2)) < (a.Item.D + b.D) / 2));

    // How the part looks, wherever it is: one that looks as it did but for having moved may have been moved, turned or mirrored, for all
    // that is there to see.
    private static string Looks(AppState s) => s.ResultOf(Tail) switch
    {
        PartValue p => Seen(p.Part, moved: true),
        SketchValue p => Seen(p.Sketch, moved: true),
        _ => "",
    };

    // Whether some of these look just alike though turned or mirrored otherwise, so that the part was turned onto itself: no one could say which
    // of its like things is which after that, whatever else was done.
    private static async Task<bool> OntoItself(IReadOnlyList<Plate> plates)
    {
        var looks = new Dictionary<string, Plate>(StringComparer.Ordinal);
        foreach (var plate in plates)
        {
            var store = new PumpedStore();
            store.Dispatch(_ => Commands.Opened(Drawn(plate, null), "walk.swarf"));
            await store.Settle();
            if (!looks.TryAdd(Looks(store.State), plate) && !looks[Looks(store.State)].Motion.SequenceEqual(plate.Motion))
            {
                return true;
            }
        }

        return false;
    }

    private static Plate? Allowed(Plate? next) =>
        next is null || next.Things.Select(t => t.Id).Distinct().Count() < next.Things.Length || next.Motion.Length > 4 || Overlapping(next) ? null : next;

    [Theory]
    [InlineData("plain", 20)]
    [InlineData("suppressed", 5)]
    [InlineData("broken", 5)]
    [InlineData("overtaken", 5)]
    [InlineData("unanswered", 5)]
    public async Task A_walk_of_edits_says_every_selection_that_moved(string how, int walks)
    {
        walks = int.TryParse(Environment.GetEnvironmentVariable("SWARF_WALKS"), CultureInfo.InvariantCulture, out var n) ? n : walks;
        var seed = int.TryParse(Environment.GetEnvironmentVariable("SWARF_SEED"), CultureInfo.InvariantCulture, out var given) ? given : 1000;
        NodeId[] selectors = [.. Rules.Select((_, i) => Selecting(i))];
        var (silent, falsely, onto) = (new List<string>(), new List<string>(), new List<string>());
        var (same, changed, alike, steps) = (0, 0, 0, 0);
        var plates = Plates();
        await Parallel.ForEachAsync(Enumerable.Range(0, plates.Length * walks), new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = TestContext.Current.CancellationToken }, async (k, _) =>
        {
            var random = new Random(seed + k);
            var plate = plates[k % plates.Length];
            var store = new PumpedStore();
            store.Dispatch(_ => Commands.Opened(Drawn(plate, null), "walk.swarf"));
            await store.Settle();
            var chosen = Rules.Select((_, i) => Names(plate, store.State.ResultOf(Selecting(i)))).ToArray();
            var looks = Rules.Select(_ => Looks(store.State)).ToArray();
            var lost = new bool[Rules.Length];
            var walked = new List<string>();
            var gone = Rules.Select(_ => new List<Plate> { plate }).ToArray();
            for (var length = 2 + random.Next(5); length > 0; length--)
            {
                // One edit; or, where the selections are to miss some, two to four.
                var next = plate;
                var several = new List<(string What, Plate Plate)>();
                for (var more = how is "plain" or "unanswered" ? 1 : 2 + random.Next(3); more > 0; more--)
                {
                    var edits = Edits(next).ToArray();
                    var (what, made) = edits[random.Next(edits.Length)];
                    if (Allowed(made(next)) is { } then)
                    {
                        several.Add((what, next = then));
                    }
                }

                if (several.Count == 0)
                {
                    continue;
                }

                async Task Hide(bool off)
                {
                    if (how == "suppressed")
                    {
                        store.Dispatch(s => Commands.Edit(s, s.Graph.ReplaceAll([.. selectors.Select(r => s.Graph[r] with { Suppressed = off })])));
                    }
                    else if (how == "broken")
                    {
                        store.Dispatch(s => Commands.Edit(s, Drawn(off ? plate : next, s.Graph, broken: off)));
                    }

                    await store.Settle();
                }

                await Hide(true);
                foreach (var (what, made) in several)
                {
                    store.Dispatch(s => Commands.Edit(s, Drawn(made, s.Graph, how == "broken")));
                    walked.Add(what);
                    if (how != "overtaken")
                    {
                        await store.Settle();
                    }
                }

                await Hide(false);
                if (store.State.ResultOf(Tail) is null or ErrorValue)
                {
                    return; // nothing is there, and that is said
                }

                plate = next;
                Array.ForEach(gone, g => g.AddRange(several.Select(e => e.Plate)));
                var now = Looks(store.State);
                var answered = new List<SelectorPlace>();
                for (var i = 0; i < Rules.Length; i++)
                {
                    var value = store.State.ResultOf(Selecting(i));
                    if (chosen[i] is not { } then || Names(plate, value) is not { } isNow)
                    {
                        lost[i] = true;
                        continue;
                    }

                    var said = value!.Warnings.FirstOrDefault(w => w.Code == BuiltIn.SelectionChanged)?.Message;
                    var turned = said is null && !then.SequenceEqual(isNow) && looks[i] != now && gone[i].Count > 2 && await OntoItself(gone[i]);
                    var here = $"{plate.Name}: {string.Join(", then ", walked)}: {Rules[i].Rule}";
                    lock (silent)
                    {
                        steps += i == 0 ? 1 : 0;
                        if (then.SequenceEqual(isNow))
                        {
                            same++;
                            if (said is not null)
                            {
                                falsely.Add($"{here}: {said}");
                            }
                        }
                        else if (looks[i] == now)
                        {
                            alike++; // turned onto itself: nothing there to tell
                        }
                        else if (turned)
                        {
                            onto.Add(here); // turned onto itself on the way, and nothing said of what else was done
                        }
                        else
                        {
                            changed++;
                            if (said is null)
                            {
                                silent.Add($"{(lost[i] ? "(found nothing for a while) " : "")}{here}: {string.Join(", ", then.Except(isNow))} became {string.Join(", ", isNow.Except(then))}");
                            }
                        }
                    }

                    lost[i] = false;
                    if (how == "unanswered")
                    {
                        continue;
                    }

                    gone[i] = [plate];
                    looks[i] = now;
                    chosen[i] = isNow;
                    if (said is not null || !then.SequenceEqual(isNow))
                    {
                        answered.Add(new SelectorPlace(Selecting(i), "select"));
                    }
                }

                if (answered.Count > 0)
                {
                    store.Dispatch(s => Commands.Remember(s, answered).State);
                    await store.Settle();
                }
            }
        });

        var counted = string.Create(CultureInfo.InvariantCulture, $"{steps} edits; {silent.Count} silent of {changed} real changes, {silent.Count(x => x.StartsWith('('))} of them once the rule had found nothing for a while; {falsely.Count} false alarms of {same} unchanged; {alike} looked the same; {onto.Count} turned onto itself on the way ({how}, {seed})");
        output.WriteLine(counted);
        if (Environment.GetEnvironmentVariable("SWARF_WALK_TO") is { } file)
        {
            await File.WriteAllLinesAsync($"{file}-{how}-{seed}.txt", [counted, .. silent.Order(StringComparer.Ordinal).Select(s => $"SILENT {s}"), .. falsely.Order(StringComparer.Ordinal).Select(s => $"FALSE {s}"), .. onto.Order(StringComparer.Ordinal).Select(s => $"ONTO ITSELF {s}")], TestContext.Current.CancellationToken);
        }

        Assert.True(silent.Count == 0, $"{counted}\n{string.Join("\n", silent.Take(40))}");
    }
}
