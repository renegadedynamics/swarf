using System.Globalization;
using Kerf.Swarf.Core.Operations;

namespace Kerf.Swarf.Core.Graphs;

/// <summary>
/// The way to one instance of a block (C14, the owner's decision of 3 December 2026): which call of which function, and
/// which pass of which loop, from the graph down, by their ids joined by "/". A call's segment is its node's id
/// (<c>czfyvgxhxp</c>); a loop's pass is the loop's id, "#", and the pass counted from 0 (<c>again#2</c>); a function's
/// body previewed with its defaults starts with the function's id (<c>fn.round</c>). A selector inside a loop's or a
/// function's body remembers what it selected for each instance under its way (<see cref="Selection.CaseMap"/>).
/// <para>
/// Only a run knows which ways there are (a While's passes, a count from an expression), so nothing here lists them: a
/// way is only ever checked, segment by segment, against the graph as it stands (<see cref="Problem"/>).
/// </para>
/// </summary>
public static class Ways
{
    /// <summary>The way to a call made from the block at <paramref name="around"/> (null: the graph's own).</summary>
    public static string Call(string? around, NodeId call) => around is null ? call.Value : $"{around}/{call.Value}";

    /// <summary>A loop's instance, its way without its pass: the loop in the block at <paramref name="around"/>.</summary>
    public static string Within(string? around, NodeId loop) => around is null ? loop.Value : $"{around}/{loop.Value}";

    /// <summary>The way to one pass of a loop in the block at <paramref name="around"/>.</summary>
    public static string Pass(string? around, NodeId loop, int pass) =>
        $"{(around is null ? "" : around + "/")}{loop.Value}#{pass.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>The way of a function's body previewed with its defaults.</summary>
    public static string Defaults(string function) => function;

    /// <summary>A way's segments.</summary>
    public static string[] Segments(string way) => way.Split('/');

    /// <summary>The way with every pass taken out (<c>again/czfyvgxhxp</c>): what a warning raised in it is raised in
    /// (<see cref="Values.Notice.RaisedIn"/>), so one call's passes say one warning, and two calls say two.</summary>
    public static string WithoutPasses(string way) =>
        string.Join('/', Segments(way).Select(s => s.IndexOf('#', StringComparison.Ordinal) is var h and >= 0 ? s[..h] : s));

    /// <summary>A segment's loop and pass, where it is one.</summary>
    public static (NodeId Loop, int Pass)? AsPass(string segment) =>
        segment.IndexOf('#', StringComparison.Ordinal) is var h and > 0 &&
        int.TryParse(segment.AsSpan(h + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var pass) &&
        // One way to write each pass (the code review): "again#1", never "again#01".
        segment.AsSpan(h + 1).SequenceEqual(pass.ToString(CultureInfo.InvariantCulture))
            ? (new NodeId(segment[..h]), pass)
            : null;

    /// <summary>Whether a way passes through a node, as a call or a loop of it.</summary>
    public static bool Through(string way, NodeId node) =>
        Segments(way).Any(s => s == node.Value || (AsPass(s) is { } p && p.Loop == node));

    /// <summary>A way with each node it names replaced by another (a copy's, a move's); the same where none is.</summary>
    public static string Mapped(string way, IReadOnlyDictionary<NodeId, NodeId> ids)
    {
        var segments = Segments(way);
        var changed = false;
        for (var i = 0; i < segments.Length; i++)
        {
            if (AsPass(segments[i]) is { } p && ids.TryGetValue(p.Loop, out var loop))
            {
                segments[i] = $"{loop.Value}#{p.Pass.ToString(CultureInfo.InvariantCulture)}";
                changed = true;
            }
            else if (ids.TryGetValue(new NodeId(segments[i]), out var call))
            {
                segments[i] = call.Value;
                changed = true;
            }
        }

        return changed ? string.Join('/', segments) : way;
    }

    /// <summary>The block a way is an instance of: the loop's id for a pass, the called function's id for a call, the
    /// function's id for its defaults; null where the way's last call isn't in the graph.</summary>
    public static string? ContainerOf(Graph graph, string way)
    {
        var last = Segments(way)[^1];
        return last.StartsWith(Function.Prefix, StringComparison.Ordinal) ? last
            : AsPass(last) is { } p ? p.Loop.Value
            : graph.Find(new NodeId(last))?.Node.Operation is { } op && graph.Function(op) is not null ? op : null;
    }

    /// <summary>Every call and loop with where it is, and every function's id: all a way is checked against, so two graphs of
    /// the same skeleton resolve every way alike. Worked out once a graph.</summary>
    public static string Skeleton(Graph graph) =>
        Skeletons.GetValue(graph, g => string.Join(";", g.EveryNode().Where(n => IsLoop(n.Operation) || g.Function(n.Operation) is not null)
            .Select(n => $"{n.Id.Value}:{n.Operation}:{Container(g, n.Id)}").Concat(g.Functions.Select(f => f.Id))));

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Graph, string> Skeletons = new();

    /// <summary>Whether an operation is a loop: its block is worked out once for each pass, each an instance.</summary>
    public static bool IsLoop(string operation) => operation is Flow.Repeat or Flow.While or Flow.Until;

    /// <summary>
    /// The instance a node is written in, as the graph stands: the innermost loop round it (its id), else the function
    /// whose body it is in (its id), else the graph's own (null). Blocks that aren't instances (an if's, a group's, a
    /// list's, a sketch's) don't count. Null too where the node isn't in the graph.
    /// </summary>
    public static string? Container(Graph graph, NodeId node) =>
        graph.Find(node) is not { } place ? null
            : place.Owners.LastOrDefault(o => IsLoop(o.Owner.Operation)) is { Owner: { } loop } ? loop.Id.Value
            : place.Function?.Id;

    /// <summary>
    /// Why a way doesn't resolve for a selector written in <paramref name="node"/>, or null where it does: every segment
    /// must be, in order, a function's id (first only), a call of a function in the instance before it, or a pass (from
    /// 0) of a loop in it, and the node must be in the instance the last segment opens. Pass counts aren't checked, as
    /// only a run knows them.
    /// </summary>
    public static string? Problem(Graph graph, string way, NodeId node)
    {
        var segments = Segments(way);
        string? at = null; // the graph's own
        var first = 0;
        if (segments[0].StartsWith(Function.Prefix, StringComparison.Ordinal))
        {
            if (graph.Function(segments[0]) is null)
            {
                return $"the way \"{way}\" starts with {segments[0]}, which isn't a function of the graph";
            }

            at = segments[0];
            first = 1;
        }

        for (var i = first; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment.Length == 0)
            {
                return $"the way \"{way}\" has an empty step";
            }

            var pass = AsPass(segment);
            var id = pass?.Loop ?? new NodeId(segment);
            if (segment.Contains('#', StringComparison.Ordinal) && pass is null)
            {
                return $"the way \"{way}\" names {segment}, whose pass isn't a whole number from 0";
            }

            if (graph.Find(id) is not { Node: var found } || Container(graph, id) != at)
            {
                return $"the way \"{way}\" names {id}, which isn't {(pass is null ? "a call" : "a loop")} {(at is null ? "in the graph" : $"in {Where(graph, at)}")}";
            }

            if (pass is not null)
            {
                if (!IsLoop(found.Operation))
                {
                    return $"the way \"{way}\" names a pass of {id}, which isn't a loop";
                }

                at = id.Value;
            }
            else
            {
                if (graph.Function(found.Operation) is not { } function)
                {
                    return $"the way \"{way}\" names {id}, which isn't a call of a function";
                }

                at = function.Id;
            }
        }

        return Container(graph, node) == at ? null : $"the way \"{way}\" doesn't lead to where the selector is written";
    }

    private static string Where(Graph graph, string at) =>
        graph.Function(at) is { } f ? $"{f.Name}'s body" : $"the loop {at}'s body";

    /// <summary>
    /// The way in words, after what is in it: "as big calls it", "in pass 3 of again", "as big calls it in pass 3 of
    /// again", "with Round's defaults".
    /// </summary>
    public static string Named(Graph graph, string way)
    {
        string Name(NodeId id) => graph.Find(id)?.Node is { } n ? n.Name ?? Apart.Label(graph, id) : id.Value;
        var said = new List<string>();
        foreach (var segment in Segments(way).Reverse())
        {
            if (segment.StartsWith(Function.Prefix, StringComparison.Ordinal))
            {
                said.Add($"with {graph.Function(segment)?.Name ?? segment}'s defaults");
            }
            else if (AsPass(segment) is { } p)
            {
                said.Add(Selection.Instance.PassWords(Name(p.Loop), p.Pass));
            }
            else
            {
                said.Add(Selection.Instance.CallWords(Name(new NodeId(segment))));
            }
        }

        return string.Join(" ", said);
    }
}
