using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;

namespace Kerf.Swarf.State;

/// <summary>
/// Where each selector's memory lives, kept true by one structural pass over every edit's result (C14, the owner's
/// decision of 3 December 2026; the second review's first MUST): outside every loop and function body a selector remembers
/// in <c>expect</c>; inside one, for each pass and call, in its cases, by a way that leads where it is written. Every edit
/// goes through <see cref="Commands.Edit"/>, which runs <see cref="Kept"/> inside the edit's own undo step, so no command
/// keeps cases by hand and none added later can forget to: undo brings back what an edit took, with what it was for.
/// <para>
/// It is linear in the graph's selectors and their cases, and never lists ways: only a run knows which there are. A way is
/// only checked (<see cref="Ways.Problem"/>), and one that no longer leads anywhere is moved where the instance it named
/// went (a call dragged into a loop is that loop's first pass; out of one, the pass that was shown, its last), mapped to a
/// copy, or else dropped, in this edit.
/// </para>
/// </summary>
public static class Cases
{
    /// <summary>
    /// The graph an edit made, with every selector's memory where it belongs. <paramref name="copies"/> maps the ids of
    /// nodes copied (Duplicate, Paste: old to new) and <paramref name="source"/> is the graph they were copied from: every
    /// case there whose way passes through a copied call or loop is given to the copy too, as it was, a note and all, and
    /// never a note added (a copy doesn't nag). A cut pasted is the same with the originals gone: a move. The same graph
    /// where nothing needs it.
    /// </summary>
    /// <param name="shown">The instance of each loop and function shown when the edit was made (<see cref="AppState.ShownInstances"/>):
    /// what a selector picked there, or moved into a block, remembers is that instance's, the one the maker saw.</param>
    public static Graph Kept(Graph after, IReadOnlyDictionary<NodeId, NodeId>? copies = null, Graph? source = null,
                             IReadOnlyDictionary<string, string>? shown = null)
    {
        var changed = new List<Node>();
        foreach (var node in after.EveryNode())
        {
            var paths = SelectorPlace.In(node).Where(found => found.Selector.Expect is not null || !found.Selector.Cases.IsEmpty ||
                                                              (copies is not null && source is not null)).ToList();
            if (paths.Count == 0)
            {
                continue;
            }

            var container = Ways.Container(after, node.Id);
            var now = node;
            foreach (var (path, _) in paths)
            {
                now = SelectorPlace.With(now, path, selector => Placed(after, node.Id, path, container, selector, copies, source, shown));
            }

            if (!ReferenceEquals(now, node))
            {
                changed.Add(now);
            }
        }

        return changed.Count == 0 ? after : after.ReplaceAll(changed);
    }

    private static Selector Placed(Graph graph, NodeId node, string path, string? container, Selector selector,
                                   IReadOnlyDictionary<NodeId, NodeId>? copies, Graph? source, IReadOnlyDictionary<string, string>? shown)
    {
        // Outside every block: what it remembers is its expect. One that has just left a block keeps what the instance shown
        // there remembered (a loop's last pass, the last call), as the same selector.
        if (container is null)
        {
            if (selector.Cases.IsEmpty)
            {
                return selector;
            }

            // The instance the maker saw, else the first in reading order (never the ordinal last). One remembered as made,
            // and not looked at, has no form outside a block: the selector is owed, and the graph pays it.
            var outOf = selector.Cases.Entries.FirstOrDefault(e => shown?.Values.Contains(e.Key, StringComparer.Ordinal) == true) is { Key: not null } seen
                ? seen.Value
                : selector.Cases.Entries.First().Value;
            return selector.Moved(selector.Expect ?? (outOf.AsMade ? null : outOf.Expect), CaseMap.Empty);
        }

        // Checked before against a graph of the same calls and loops, at the same node, and nothing copied: each way leads
        // where it did, so nothing is worked out again (the cost of an edit is what it changed, not every pass remembered).
        var skeleton = Ways.Skeleton(graph);
        if (selector.Expect is null && copies is null && Resolved.TryGetValue(selector.Cases, out var resolved) && resolved.Skeleton == skeleton && resolved.Node == node &&
            resolved.Container == container)
        {
            return selector;
        }

        var cases = selector.Cases;
        // Just made inside a block from picks, or entered one with what it remembered outside: that is what the instance
        // the maker sees there remembers (the one picked on), else the block's first instance.
        if (selector.Expect is { } expect)
        {
            // Never the first instance by default (the code review): what was picked is the instance the maker saw's, and
            // where that isn't known (results stale, a loop just made), nothing is remembered, and the run that reaches
            // each instance pays it, noted as not checked yet.
            var at = shown is not null && shown.TryGetValue(container, out var seen) && Ways.Problem(graph, seen, node) is null ? seen : null;
            cases = at is not null && !cases.Has(at) ? cases.With(at, new CaseEntry(expect)) : cases;
        }

        // Each way checked; one that no longer leads here is mapped to a copy, or moved where its instance went, or dropped.
        // The ways in reverse order, so where several come to one (a call dragged out of a loop: every pass to one), the
        // last pass, the one shown, is the one kept.
        var kept = new List<KeyValuePair<string, CaseEntry>>();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var moved = false;
        var lost = new List<KeyValuePair<string, CaseEntry>>();
        foreach (var (way, entry) in cases.Entries.Reverse())
        {
            if (Ways.Problem(graph, way, node) is null)
            {
                taken.Add(way);
                kept.Add(new(way, entry));
                continue;
            }

            moved = true;
            var to = copies is not null && Ways.Mapped(way, copies) is var mapped && mapped != way && Ways.Problem(graph, mapped, node) is null
                ? mapped
                : Moved(graph, way, node) ?? Wrapped(graph, way, node, container);
            if (to is not null && taken.Add(to))
            {
                kept.Add(new(to, entry));
            }
            else if (to is null)
            {
                lost.Add(new(way, entry));
            }
        }

        // A step moved from one block to another whose ways all went: the instance shown (the last) is its first there.
        if (kept.Count == 0 && lost.Count > 0 && FirstWay(graph, container) is { } firstThere)
        {
            var seenLost = lost.FirstOrDefault(e => shown?.Values.Contains(e.Key, StringComparer.Ordinal) == true);
            kept.Add(new(firstThere, seenLost.Key is not null ? seenLost.Value : lost[^1].Value)); // lost is in reverse: [^1] is the first
        }

        // A copy: each case of the original, through a copied call or loop, given to the copy's way too.
        if (copies is not null && source?.Find(node) is { Node: var was } &&
            SelectorPlace.In(was).FirstOrDefault(found => found.Path == path).Selector is { } original)
        {
            foreach (var (way, entry) in original.Cases.Entries)
            {
                if (Ways.Mapped(way, copies) is var copied && copied != way && !taken.Contains(copied) && Ways.Problem(graph, copied, node) is null)
                {
                    taken.Add(copied);
                    kept.Add(new(copied, entry));
                    moved = true;
                }
            }
        }

        var now = moved || selector.Expect is not null ? CaseMap.Of(kept) : cases;
        var placed = now.Count == cases.Count && now.Equals(cases) ? cases : now;
        Resolved.AddOrUpdate(placed, new Checked(skeleton, node, container));
        return selector.Moved(null, placed);
    }

    // Maps whose every way was found to lead where its selector is written: in a graph of which skeleton, at which node, in
    // which block (a step moved between loops, or into a body, keeps its node and the skeleton: the code review).
    private sealed record Checked(string Skeleton, NodeId Node, string? Container);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CaseMap, Checked> Resolved = new();

    // Each function's calls, in reading order: one walk of a graph, however many selectors ask (the code review).
    private static IReadOnlyList<Node> CallsOf(Graph graph, string function) =>
        CallsByFunction.GetValue(graph, g => Tree.AllNodes(g).Where(n => g.Function(n.Operation) is not null).GroupBy(n => n.Operation)
            .ToDictionary(c => c.Key, c => (IReadOnlyList<Node>)[.. c], StringComparer.Ordinal)).GetValueOrDefault(function) ?? [];

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Graph, Dictionary<string, IReadOnlyList<Node>>> CallsByFunction = new();

    /// <summary>A node, and the nodes in its blocks, with every selector's cases left out: what it is, without what it
    /// remembers for each pass and call.</summary>
    public static Node Forgotten(Node node)
    {
        var now = node;
        foreach (var (path, selector) in SelectorPlace.In(node))
        {
            if (!selector.Cases.IsEmpty)
            {
                now = SelectorPlace.With(now, path, s => s.WithCases(CaseMap.Empty));
            }
        }

        return now.Blocks.Count == 0 ? now : now with { Blocks = Schematiq.Collections.SchematiqList.Create(now.Blocks.Select(b => b with { Nodes = Schematiq.Collections.SchematiqList.Create(b.Nodes.Select(Forgotten).ToArray()) }).ToArray()) };
    }

    /// <summary>
    /// Where an instance a way named went, as the graph now stands: the longest end of the way that still leads to the
    /// selector, after the way to the first instance of where its first node now is. A call dragged into a Repeat is in its
    /// first pass; dragged out, in the graph again; from one loop to another, in the other's first pass. Null where no end
    /// of it leads there (its call or loop deleted, or the selector moved elsewhere).
    /// </summary>
    private static string? Moved(Graph graph, string way, NodeId node)
    {
        var segments = Ways.Segments(way);
        for (var j = 0; j < segments.Length; j++)
        {
            var first = Ways.AsPass(segments[j])?.Loop ?? new NodeId(segments[j]);
            if (segments[j].StartsWith(Core.Graphs.Function.Prefix, StringComparison.Ordinal) || graph.Find(first) is null)
            {
                continue;
            }

            var around = Ways.Container(graph, first);
            var prefix = around is null ? null : FirstWay(graph, around);
            if (around is not null && prefix is null)
            {
                continue;
            }

            var candidate = string.Join('/', prefix is null ? segments[j..] : [prefix, .. segments[j..]]);
            if (Ways.Problem(graph, candidate, node) is null)
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>
    /// Where a step taken into a function's body now is, for a way that led to it where it was (Make a function, steps in a
    /// loop: each pass's case is the new call's in that pass, <c>again#2</c> becoming <c>again#2/call</c>): the way with
    /// a call of that function after it, where that leads to the step. Null where none does.
    /// </summary>
    private static string? Wrapped(Graph graph, string way, NodeId node, string container) =>
        graph.Function(container) is null ? null
            : CallsOf(graph, container).Select(call => $"{way}/{call.Id.Value}").FirstOrDefault(candidate => Ways.Problem(graph, candidate, node) is null);

    /// <summary>
    /// The way to the first instance of a block, as the graph stands: a loop's first pass, within the first instance of
    /// what it is in; a function's first call in reading order (or, with none, its defaults where every input has one).
    /// Null where there is none.
    /// </summary>
    public static string? FirstWay(Graph graph, string container, int depth = 0)
    {
        if (depth > Core.Evaluation.Evaluator.MaxBlocks)
        {
            return null;
        }

        if (graph.Function(container) is { } function)
        {
            foreach (var call in CallsOf(graph, function.Id))
            {
                var around = Ways.Container(graph, call.Id);
                if (around is null)
                {
                    return call.Id.Value;
                }

                if (around != container && FirstWay(graph, around, depth + 1) is { } outer)
                {
                    return $"{outer}/{call.Id.Value}";
                }
            }

            return function.Inputs.All(i => i.DefaultValue is { } d && d is not Core.Values.ErrorValue) ? Ways.Defaults(function.Id) : null;
        }

        var loop = new NodeId(container);
        if (graph.Find(loop) is null)
        {
            return null;
        }

        var outside = Ways.Container(graph, loop);
        var pass = Ways.Pass(null, loop, 0);
        return outside is null ? pass : FirstWay(graph, outside, depth + 1) is { } prefix ? $"{prefix}/{pass}" : null;
    }
}
