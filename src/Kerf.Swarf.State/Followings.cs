using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// What each selector remembers, brought up to the graph before an edit as the edit is made (C14, as proposed 24 December 2026), as a Joint
/// frame's memory is (<see cref="Takings"/>): after an edit that was worked out with nothing to say of its selection, the same elements as
/// they then were; after one that was warned of, the warning, beside the elements as they were before it, until the maker answers it. So each
/// comparison is over one edit. It is done inside the edit, from what the graph before it gave: in that edit's undo step, with nothing
/// waiting.
/// <para>
/// Where the graph before gave nothing to go by (an edit made before the last was worked out, an error, a selection of nothing, a node off with
/// what holds it), what is remembered stays as it was. Once its part has then been changed more than once (<see cref="SeveralSince"/>) it is
/// marked so (<see cref="Expectation.Missed"/>), and from then on only the part being plainly as it was is taken for the same. That is the one
/// rule, whatever the reason was.
/// </para>
/// <para>
/// Which memories the edit itself gave (Remember, another rule) is told by the memory: one the graph before didn't hold is left alone. A
/// copy holds its original's, so it follows what that selected.
/// </para>
/// </summary>
public static class Followings
{
    /// <summary>The graph an edit made, with what its selectors remember brought up to the graph before it. The same graph
    /// where nothing needs it.</summary>
    /// <param name="s">The state before the edit, with the graphs before that.</param>
    /// <param name="after">The graph after it.</param>
    /// <param name="gave">What each selector gave in the graph before; null where that isn't known.</param>
    /// <param name="same">Those that were true of the graph before and stay as they are, for its undo step; null for none.</param>
    public static Graph Kept(AppState s, Graph after, Func<SelectorPlace, Value?>? gave, out IReadOnlySet<Expectation>? same)
    {
        var trues = new HashSet<Expectation>(ReferenceEqualityComparer.Instance);
        same = null;
        // Each memory of the graph before, and what is to be remembered in its place, worked out once for it and its copies.
        var before = s.Graph;
        var held = new Dictionary<Expectation, List<SelectorPlace>>(ReferenceEqualityComparer.Instance);
        foreach (var (at, expect) in before.EveryNode().SelectMany(Memories))
        {
            (held.TryGetValue(expect, out var places) ? places : held[expect] = []).Add(at);
        }

        if (held.Count == 0)
        {
            return after;
        }

        var followed = new Dictionary<SelectorPlace, Expectation>();
        var changed = new List<Node>();
        foreach (var node in after.EveryNode())
        {
            var now = node;
            foreach (var (path, selector) in SelectorPlace.In(node).Where(p => p.Path != SelectorPlace.Taken && (p.Selector.Expect is not null || !p.Selector.Cases.IsEmpty)).ToList())
            {
                var expect = selector.Expect is { } its ? Next(its, new SelectorPlace(node.Id, path)) : null;
                var cases = selector.Cases.Entries.Select(e => (e.Key, Was: e.Value, Now: Next(e.Value.Expect, new SelectorPlace(node.Id, path, e.Key)))).Where(e => !ReferenceEquals(e.Now, e.Was.Expect))
                    .Select(e => new KeyValuePair<string, CaseEntry>(e.Key, e.Was with { Expect = e.Now })).ToList();
                if (!ReferenceEquals(expect, selector.Expect) || cases.Count > 0)
                {
                    now = SelectorPlace.With(now, path, s => s.Moved(expect, s.Cases.WithMany(cases)));
                }
            }

            if (!ReferenceEquals(now, node))
            {
                changed.Add(now);
            }
        }

        same = trues.Count == 0 ? null : trues;
        return changed.Count == 0 ? after : after.ReplaceAll(changed);

        // One and its copies may hold the same memory: its own selection is asked for, else, for a copy the edit made, its original's.
        Expectation Next(Expectation then, SelectorPlace at)
        {
            if (!held.TryGetValue(then, out var places))
            {
                return then;
            }

            var from = places.Contains(at) ? at : places[0];
            if (!followed.TryGetValue(from, out var next))
            {
                // Of a node that is off, what it would select (OffValue.Would).
                var now = gave?.Invoke(from) is { } value ? (value is OffValue { Would: { } would } ? would : value) as SelectionValue : null;
                next = now is { NoRule: false, Now: { } selected }
                    ? then.Followed(selected, now.Warnings.FirstOrDefault(w => w.Code == BuiltIn.SelectionChanged)?.Carrying.Message)
                    : then.Doubt is null && !then.Missed && SeveralSince(s, after, then, from, at) ? then with { Missed = true } : then;
                if (now is not null && ReferenceEquals(next, then) && then is { Doubt: null, Missed: false })
                {
                    trues.Add(then);
                }

                followed[from] = next;
            }

            return next;
        }
    }

    // Every memory a node's selectors hold, with where.
    private static IEnumerable<(SelectorPlace At, Expectation Expect)> Memories(Node node) =>
        SelectorPlace.In(node).Where(p => p.Path != SelectorPlace.Taken).SelectMany(p =>
            p.Selector.Cases.Entries.Select(e => (new SelectorPlace(node.Id, p.Path, e.Key), e.Value.Expect)).Concat(p.Selector.Expect is { } expect ? [(new SelectorPlace(node.Id, p.Path), expect)] : []));

    // ----- Edits it wasn't compared after

    /// <summary>
    /// Whether more than one change was made to what a selector's shape is made from since what it remembers was true, the edit now made among
    /// them. The graphs since are those of the undo steps that hold the same memory, back to one it was found true of
    /// (<see cref="Step.True"/>), or to the graph before the first of them, whose edit gave it. Changes that come to one figure set are one, as setting a length twice is setting it once; and those that undo one another are none. Where the steps don't go back so
    /// far (a file opened with its part in error), there was one before them.
    /// </summary>
    private static bool SeveralSince(AppState s, Graph after, Expectation then, SelectorPlace from, SelectorPlace at)
    {
        var graphs = new List<Graph> { after, s.Graph };
        var undo = s.History.Undo;
        var known = false;
        for (var i = undo.Count - 1; i >= 0; i--)
        {
            var (graph, next) = (undo[i].Graph, graphs[^1]);
            if (graph.Find(from.Node) is { Node: var node } ? Memories(node).Any(m => ReferenceEquals(m.Expect, then)) : graph.EveryNode().SelectMany(Memories).Any(m => ReferenceEquals(m.Expect, then)))
            {
                graphs.Add(graph);
                if (undo[i].True?.Contains(then) == true)
                {
                    known = true;
                    break;
                }

                continue;
            }

            // The edit that gave it: of this graph where it was brought up to it or remembered; of the next where its rule was new there.
            known = true;
            if (Written(graph, from) is { } was && Written(next, from) is { } isNow && (from.Way is { } way ? was.Cases[way] is not null : was.Expect is not null) &&
                (ReferenceEquals(was.Owed, isNow.Owed) || Selectors.SameButRemembered(isNow, was)))
            {
                graphs.Add(graph);
            }

            break;
        }

        graphs.Reverse();
        var changes = Enumerable.Range(1, graphs.Count - 1).Select(i => Changed(graphs[i - 1], graphs[i], i == graphs.Count - 1 ? (from, at) : (from, from))).Where(c => c.Count > 0).ToList();
        return changes.Count > 0 && (!known || (changes.Count > 1 && Changed(graphs[0], after, (from, at)).Count > 1));
    }

    private static Selector? Written(Graph graph, SelectorPlace at) =>
        graph.Find(at.Node) is { Node: var node } ? SelectorPlace.In(node).FirstOrDefault(p => p.Path == at.Path).Selector : null;

    // What one edit changed of what a selector's shape is made from: each node's input, or the node itself.
    private static HashSet<(NodeId? Node, string What)> Changed(Graph a, Graph b, (SelectorPlace Was, SelectorPlace Is) at)
    {
        var changed = new HashSet<(NodeId?, string)>();
        if (ReferenceEquals(a, b) || Written(a, at.Was) is not { } was || Written(b, at.Is) is not { } now)
        {
            return changed;
        }

        if (!Selectors.SameButRemembered(now.Of, was.Of) && at.Was == at.Is)
        {
            changed.Add((at.Was.Node, "of"));
        }

        foreach (var id in MadeFrom(a, at.Was.Node, was).Union(MadeFrom(b, at.Is.Node, now)))
        {
            var (x, y) = (a.Find(id)?.Node, b.Find(id)?.Node);
            if (ReferenceEquals(x, y))
            {
                continue;
            }

            if (x is null || y is null || x.Operation != y.Operation || x.Version != y.Version)
            {
                changed.Add((id, ""));
                continue;
            }

            if (x.Suppressed != y.Suppressed)
            {
                changed.Add((id, "suppressed"));
            }

            changed.UnionWith(x.Arguments.Keys.Union(y.Arguments.Keys).Where(name => !(x.Arguments.GetValueOrDefault(name) is var p && y.Arguments.GetValueOrDefault(name) is var q &&
                (Equals(p, q) || Selectors.SameButRemembered(q, p)))).Select(name => ((NodeId?)id, name)));
            if (!x.Blocks.SelectMany(k => k.Nodes).Select(n => n.Id).SequenceEqual(y.Blocks.SelectMany(k => k.Nodes).Select(n => n.Id)))
            {
                changed.Add((id, "blocks"));
            }
        }

        // The document's tables (a screw's figures), and what a function's inputs are when they aren't given, are read by whatever names them.
        if (!a.Tables.SequenceEqual(b.Tables))
        {
            changed.Add((null, "tables"));
        }

        if (!a.Functions.SelectMany(f => f.Inputs).SequenceEqual(b.Functions.SelectMany(f => f.Inputs)))
        {
            changed.Add((null, "inputs"));
        }

        return changed;
    }

    // Every node a selector's shape is made from: those it uses, at any depth. Written in a function, what each call gives it too; and in a
    // block, what the nodes round it use.
    private static HashSet<NodeId> MadeFrom(Graph graph, NodeId node, Selector selector)
    {
        var uses = Apart.Uses([selector]).ToList();
        if (graph.Find(node) is { } place)
        {
            uses.AddRange(place.Owners.SelectMany(o => Apart.Uses(o.Owner.Arguments.Values)));
            if (place.Function is { } function)
            {
                uses.AddRange(graph.EveryNode().Where(n => n.Operation == function.Id).SelectMany(n => Apart.Uses(n.Arguments.Values).Append(n.Id)));
            }
        }

        return [.. uses.Distinct().SelectMany(id => Selectors.MadeFrom(graph, id))];
    }

    // ----- A copy

    /// <summary>
    /// A graph some nodes were just pasted into, with what is remembered for them true of the part as it is now: by their own selectors, and by
    /// those of a function a pasted node calls, outside every block and for each pass and call. One whose original is
    /// still there holds what that does. Where it is gone, nothing says what the part has been through since, so unless the part was
    /// pasted with it, only its being just as it was can vouch for the selection (<see cref="Expectation.Pasted"/>).
    /// </summary>
    /// <param name="before">The graph before the paste.</param>
    /// <param name="after">The graph after it.</param>
    /// <param name="pasted">The nodes put in, by those they were copied from.</param>
    public static Graph Pasted(Graph before, Graph after, IReadOnlyDictionary<NodeId, NodeId> pasted)
    {
        var owed = new Dictionary<Owed, Selector>(ReferenceEqualityComparer.Instance);
        foreach (var (_, selector) in before.EveryNode().SelectMany(SelectorPlace.In))
        {
            owed.TryAdd(selector.Owed, selector);
        }

        var from = pasted.ToDictionary(p => p.Value, p => p.Key);
        var changed = new List<Node>();
        foreach (var node in after.EveryNode())
        {
            var now = node;
            foreach (var (path, selector) in SelectorPlace.In(node).ToList())
            {
                // A Joint frame outside every block is brought up to date as the edit is made (Takings.Kept).
                var original = owed.GetValueOrDefault(selector.Owed);
                var expect = from.ContainsKey(node.Id) && path != SelectorPlace.Taken && selector.Expect is { } its
                    ? original?.Expect ?? (WithItsPart(node, selector) ? its : Unvouched(its)) : selector.Expect;
                var cases = new List<KeyValuePair<string, CaseEntry>>();
                foreach (var (way, entry) in selector.Cases.Entries)
                {
                    var was = Ways.Mapped(way, from);
                    if (was == way && !from.ContainsKey(node.Id))
                    {
                        continue; // of a pass or a call that was there
                    }

                    // The call or the loop put in, whose use of the part it is where the selector itself is of an input or of what the loop works on.
                    var remembered = original?.Cases[was]?.Expect ?? original?.Expect ?? (WithItsPart(node, selector) ||
                        from.Keys.Any(id => Ways.Through(way, id) && after.Find(id) is { Node: var round } && PutInWithItsPart(round.Arguments.Values)) ? entry.Expect : Unvouched(entry.Expect));
                    if (!ReferenceEquals(remembered, entry.Expect))
                    {
                        cases.Add(new(way, entry with { Expect = remembered }));
                    }
                }

                now = ReferenceEquals(expect, selector.Expect) && cases.Count == 0 ? now : SelectorPlace.With(now, path, s => s.Moved(expect, s.Cases.WithMany(cases)));
            }

            if (!ReferenceEquals(now, node))
            {
                changed.Add(now);
            }
        }

        return changed.Count == 0 ? after : after.ReplaceAll(changed);

        static Expectation Unvouched(Expectation its) => its.Framed is { } frame ? its with { Framed = FrameMemory.Pasted(frame) } : its.Pasted();

        bool WithItsPart(Node node, Selector selector) => PutInWithItsPart(selector.Selects == Selects.Places ? node.Arguments.Values : [selector]);

        bool PutInWithItsPart(IEnumerable<Argument> given) => Takings.PutInWithItsPart(before, after, Apart.Uses(given));
    }
}
