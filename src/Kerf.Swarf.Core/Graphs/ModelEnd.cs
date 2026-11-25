using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Graphs;

/// <summary>
/// The model's end, the one rule the view (Shown.End) and the warning of a part twice in a List (<see cref="PartAgain"/>)
/// both read: the last node of a block that gives a part, or a List or a Group holding one, going back past those that
/// give something else (a number, a sketch begun for the next feature, a plane, a List of sketches). Decided by what each
/// node gave where it has been worked out, and only where it hasn't (or failed) by what the graph says it gives
/// (<see cref="Gives.Part"/>), so what is shown and what is warned of can't disagree once the model has run.
/// </summary>
public static class ModelEnd
{
    /// <summary>Whether a value holds a part, as the view shows it: a part; a List one of whose items does; a Group whose
    /// shape does; a node that is off, what it hands on.</summary>
    public static bool HoldsPart(Value? value) => value switch
    {
        PartValue => true,
        OffValue { Passed: { } passed } => HoldsPart(passed),
        ListValue list => list.Items.Any(HoldsPart),
        GroupValue group => HoldsPart(group.Shape),
        _ => false,
    };

    /// <summary>
    /// The model's end among <paramref name="nodes"/>, by their results (<paramref name="result"/>; null where not yet
    /// worked out). A node that is off counts where what it hands on holds a part, or failed; one that failed, or isn't
    /// worked out, where the graph says it gives a part, a node whose kind can't be told counting
    /// (<paramref name="unsure"/>) for the view, so an earlier part is never shown in the place of one being worked out.
    /// </summary>
    public static Node? Of(Graph graph, Registry registry, IReadOnlyList<Node> nodes, Func<NodeId, Value?> result, bool unsure = true)
    {
        for (var i = nodes.Count - 1; i >= 0; i--)
        {
            var node = nodes[i];
            switch (result(node.Id))
            {
                case OffValue { Passed: ErrorValue }:
                    return node;
                case OffValue { Passed: { } passed } when HoldsPart(passed):
                    return node;
                case OffValue:
                    continue;
                case ErrorValue or null when Gives.Part(graph, registry, node, unsure):
                    return node;
                case ErrorValue or null:
                    continue;
                case var value when HoldsPart(value):
                    return node;
            }
        }

        return null;
    }

    /// <summary>The way to a node from the graph, the evaluator's and the walk's alike: the way round it (null for the
    /// graph's own nodes outside any loop) and its id, "c0/inner".</summary>
    public static string Way(string? around, NodeId node) => around is null ? node.Value : $"{around}/{node.Value}";

    /// <summary>The way to one pass of a loop, numbered from 0: "c0/again#1". What ran in it is kept under it.</summary>
    public static string Pass(string? around, NodeId loop, int pass) => $"{Way(around, loop)}#{pass.ToString(System.Globalization.CultureInfo.InvariantCulture)}";

    // A pass that isn't known (the loop failed, or nothing ran): no way of the evaluator's, so what ran in it is never
    // found, and every block is walked.
    private static string UnknownPass(string? around, NodeId loop) => $"{Way(around, loop)}#?";

    /// <summary>One of the graph's calls through which a List in a function's body is shown, and the functions it is
    /// shown through, the graph's call's first and the one whose body holds the List last; or, with no functions, a loop
    /// of the graph's own in an earlier pass of which a List of the graph's is shown (its running list holds every pass),
    /// whose nodes' results are the last pass's.</summary>
    public sealed record Showing(NodeId Call, IReadOnlyList<string> Functions);

    /// <summary>
    /// The Lists shown as the model, by the results of a run: its end; each List or Group's shape that is an item of one,
    /// and so on in; the taken block's result of an if or a switch that is one; a loop's last pass's, or, where its passes
    /// push to its running list, every pass's item; and in a function's body, the body's result, for each of the graph's
    /// calls that is one. Each is walked as its own run went (<paramref name="ran"/>: the nodes that ran, by the way they
    /// were worked out, <see cref="Way"/> and <see cref="Pass"/>: "c0/inner", "again#1/pick"; <paramref name="passes"/>:
    /// how many passes each loop ran, by its way), or from the graph where that isn't known, every block then walked, so a
    /// mistake is a false alarm. With each List, the calls through which it is shown (none for one of the graph's own).
    /// </summary>
    public static IReadOnlyDictionary<NodeId, IReadOnlyList<Showing>> Shown(Graph graph, Registry registry, Func<NodeId, Value?> result,
                                                                           Func<string, IReadOnlySet<NodeId>?>? ran = null, bool unsure = true,
                                                                           IReadOnlyList<Node>? from = null, Func<string, int?>? passes = null)
    {
        var lists = new Dictionary<NodeId, List<Showing>>();
        // The loops being walked, each with how many functions deep: a node of a loop's body may lead back to the loop
        // itself (a reference to it from inside is its running result, as an off last node's base), which is already being
        // walked, and whose passes' ways would otherwise grow without end. A function calling itself meets its loop again
        // one function deeper, which is walked.
        var walking = new HashSet<(NodeId Loop, int Depth)>();
        var seen = new HashSet<(string? Path, NodeId Node)>();
        // In: the way the node is worked out (null for the graph's own nodes outside any loop); whether the run's results
        // are this way's (the graph's own nodes, and a loop's last pass, each loop round it at its last); the call shown
        // through, the functions through, and the nodes that ran this way (null where not known).
        void Walk(Node? node, string? path, bool byResults, NodeId? top, IReadOnlyList<string> functions, IReadOnlySet<NodeId>? done)
        {
            if (node is null || !seen.Add((path, node.Id)))
            {
                return;
            }

            Value? Of(NodeId id) => byResults ? result(id) : null;
            if (node.Suppressed || Of(node.Id) is OffValue)
            {
                // Off: what it hands on is shown, as its base.
                if (HandingOn.BaseOf(graph, registry, node) is (_, NodeReference r) && graph.Find(r.Node) is { } b)
                {
                    Walk(b.Node, path, byResults, top, functions, done);
                }

                return;
            }

            if (node.Operation == Flow.List)
            {
                var by = lists.TryGetValue(node.Id, out var known) ? known : lists[node.Id] = [];
                if (top is { } t && !by.Any(x => x.Call == t && x.Functions.SequenceEqual(functions)))
                {
                    by.Add(new Showing(t, functions));
                }

                foreach (var item in node.Block("items")?.Nodes ?? [])
                {
                    Walk(item, path, byResults, top, functions, done);
                }
            }
            else if (node.Operation == Flow.Group)
            {
                Walk(byResults ? Flow.ShapeOf(node, registry.Find, id => graph.Find(id)?.Node is { } n && HandingOn.HandsNothingOn(registry.Find, n, Of(id)))
                         : Gives.ShapeOf(node, registry), path, byResults, top, functions, done);
            }
            else if (node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal))
            {
                // A body is walked for each path of calls that shows it, by that path's own run.
                if (graph.Function(node.Operation) is { } f && functions.Count <= Evaluation.Evaluator.MaxBlocks)
                {
                    var inner = Way(path, node.Id);
                    // Shown through the graph's call first met (a loop's earlier pass is no call: a call within it is).
                    Walk(Gives.Result(graph, registry, f.Body), inner, false, top is { } t && functions.Count > 0 ? t : node.Id, [.. functions, f.Id], ran?.Invoke(inner));
                }
            }
            else if (node.Operation is Flow.Repeat or Flow.While or Flow.Until)
            {
                if (!walking.Add((node.Id, functions.Count)))
                {
                    return;
                }

                try
                {
                    // A loop gives its last pass's result, so that pass alone is shown; but where each pass pushes onto the
                    // loop's running list, the list holds every pass's item, so every pass is.
                    if (node.Block("body") is not { } body || Gives.Result(graph, registry, body.Nodes) is not { } last ||
                        (byResults && Of(last.Id) is ErrorValue { Code: "swarf.not-taken" or "swarf.no-passes" }))
                    {
                        return;
                    }

                    var count = passes?.Invoke(Way(path, node.Id));
                    var pushed = Pushed(node, body, last);
                    if (count is null)
                    {
                        // Not known how it ran: walked from the graph, every block, as one pass, so a mistake is a false alarm.
                        var unknown = UnknownPass(path, node.Id);
                        foreach (var item in pushed ?? [last])
                        {
                            Walk(item, unknown, false, top, functions, null);
                        }

                        return;
                    }

                    for (var pass = pushed is null ? count.Value - 1 : 0; pass < count.Value; pass++)
                    {
                        var way = Pass(path, node.Id, pass);
                        var lastPass = pass == count.Value - 1;
                        foreach (var item in pushed ?? [last])
                        {
                            // The run's results are the last pass's alone; a List of the graph's own shown in an earlier pass
                            // is shown through the loop, as its items' results aren't that pass's.
                            Walk(item, way, byResults && lastPass, top ?? (lastPass ? null : node.Id), functions, ran?.Invoke(way));
                        }
                    }
                }
                finally
                {
                    walking.Remove((node.Id, functions.Count));
                }
            }
            else if (registry.Find(node.Operation) is { } op && Flow.HasBlocks(op) && op.Id != Flow.Sketch)
            {
                foreach (var block in node.Blocks.Where(b => b.Name != "condition"))
                {
                    // Only the block taken: by the graph's results, a block not taken gives its nodes "not taken"; in a
                    // body or a loop's earlier pass, by which of its nodes ran that way, every block where that isn't known.
                    if (Gives.Result(graph, registry, block.Nodes) is not { } last ||
                        (byResults ? Of(last.Id) is ErrorValue { Code: "swarf.not-taken" } : done is not null && !done.Contains(last.Id)))
                    {
                        continue;
                    }

                    Walk(last, path, byResults, top, functions, done);
                }
            }
        }

        // From the graph's end; or, previewing a function's body as it is edited, from the body's.
        Walk(Of(graph, registry, from ?? graph.Nodes, result, unsure), null, true, null, [], null);
        return lists.ToDictionary(l => l.Key, l => (IReadOnlyList<Showing>)l.Value);
    }

    /// <summary>
    /// Where a loop's body ends in pushing onto the loop's running list (a Push whose list is the loop itself, or a Push
    /// onto such a Push), the nodes of the body each pass pushes, in the order pushed; else null. Only an item that is a
    /// node of the body is one: a value from outside it is the same in every pass.
    /// </summary>
    private static List<Node>? Pushed(Node loop, Block body, Node last)
    {
        var items = new List<Node>();
        for (var at = last; ;)
        {
            if (at.Operation != Push || at.Arguments.GetValueOrDefault("list") is not NodeReference onto)
            {
                return null;
            }

            if (at.Arguments.GetValueOrDefault("item") is NodeReference { Node: var item } && body.Nodes.FirstOrDefault(n => n.Id == item) is { } pushed)
            {
                items.Insert(0, pushed);
            }

            if (onto.Node == loop.Id)
            {
                return items;
            }

            if (body.Nodes.FirstOrDefault(n => n.Id == onto.Node) is not { } before)
            {
                return null;
            }

            at = before;
        }
    }

    // A Push onto a list (BuiltIn's list.push).
    private const string Push = "list.push";
}
