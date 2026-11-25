using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Graphs;

/// <summary>
/// An item of a List that is an earlier item's part again (C8, the owner's ruling of 24 November 2026). Every node of a
/// List is an item, so a later item that carries an earlier one on (a Move of the bracket, a Fillet of it, a Cut from it)
/// puts the part in the model twice: as it was, and as changed. That is rarely what was meant (moving one part of a
/// two-part model left three bodies, with nothing said), so it is warned of, on the later item, naming the part and the
/// items; and it is sometimes meant (a second bracket, moved), so the item can be kept as a copy, and the warning goes.
/// <para>
/// <b>Only a List shown as the model</b> is asked: the graph's result, a List or a Group's shape that is an item of one,
/// and so on in; a function's body's result where a call of it is one. A List given to an operation (a Loft's sections, a
/// Cut's tools, a Hole's points) is data: its items are the operation's to use, never bodies of the model.
/// </para>
/// <para>
/// <b>The same part again</b> is an item whose result carries an earlier item's shape on, as a delete and a suppress
/// judge it (<see cref="HandingOn.BaseOf"/>): a built-in step whose base is that item; a Group whose shape, or a List one
/// of whose items, carries it on; an if, a switch or a loop one of whose blocks gives what carries it on (or its From,
/// where the block is empty); a call of a function whose body's result carries on the input given it. Not the same part
/// again: an item that uses an earlier one any other way (a Cut's or a Join's tool, the face a Place against goes against,
/// a sketch on its face, a measurement), or reads it to make something else (a function or an if whose result is a new
/// part); a Mirror or a Pattern (<see cref="Operation.Copies"/>); an item kept as a copy, while that mark holds
/// (<see cref="Node.CopyOf"/>: what it names is still an item of the same List, and either is the part the item carries
/// on or carries that same part on itself); a suppressed item; a path into an earlier item.
/// </para>
/// <para>
/// A run of items each carrying the one before on (the bracket, turned, then moved) is one part shown that many times, so
/// it is said once, on the last of the run (its <b>tip</b>), naming every item of it, and edited in place as one.
/// </para>
/// </summary>
public static class PartAgain
{
    /// <summary>The warning's code.</summary>
    public const string Code = "swarf.part-again";

    /// <summary>One run of a List's items that are one part again: the List, and the items, the part as first given
    /// (the <b>root</b>) first and the item warned of (the <b>tip</b>) last, each carrying the one before it on.</summary>
    public sealed record Run(NodeId List, IReadOnlyList<NodeId> Items)
    {
        public NodeId Root => Items[0];

        public NodeId Tip => Items[^1];
    }

    /// <summary>Every run in a List shown as the model, by its tip. Worked out once for each graph.</summary>
    public static IReadOnlyDictionary<NodeId, Run> Of(Graph graph, Registry registry)
    {
        var found = Found.GetValue(graph, g => new Runs(registry, Find(g, registry)));
        return ReferenceEquals(found.Registry, registry) ? found.ByTip : Find(graph, registry);
    }

    /// <summary>The runs in a function's body (shown where a call of it is), by function id: what its calls say.</summary>
    public static IReadOnlyList<Run> InFunction(Graph graph, Registry registry, string function) =>
        [.. Of(graph, registry).Values.Where(r => graph.Find(r.List)?.Function?.Id == function)];

    private sealed record Runs(Registry Registry, IReadOnlyDictionary<NodeId, Run> ByTip);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Graph, Runs> Found = new();

    /// <summary>The earlier item of its List whose part a node carries on, leaving aside any copy mark it has (what keeping
    /// it as a copy answers); null where it is none, or its List isn't shown as the model.</summary>
    public static NodeId? Takes(Graph graph, Registry registry, NodeId id) =>
        graph.Find(id) is { Owners: [.., (var owner, "items")] } place && owner.Operation == Flow.List && Shown(graph, registry).Contains(owner.Id) &&
        Taken(graph, registry, place.Nodes, place.Index) is { } at
            ? place.Nodes[at].Id
            : null;

    /// <summary>Whether a node's copy mark counts now (<see cref="Node.CopyOf"/>): it names an item of the same List that
    /// is the part the node carries on, or carries that same part on itself.</summary>
    public static bool MarkHolds(Graph graph, Registry registry, NodeId id) =>
        graph.Find(id) is { Owners: [.., (var owner, "items")] } place && owner.Operation == Flow.List && Holds(graph, registry, place.Nodes, place.Index);

    private static bool Holds(Graph graph, Registry registry, IReadOnlyList<Node> items, int index)
    {
        if (items[index].CopyOf is not { } of || Taken(graph, registry, items, index) is not { } taken)
        {
            return false;
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (i != index && items[i].Id == of)
            {
                return i == taken || Taken(graph, registry, items, i) == taken;
            }
        }

        return false;
    }

    private static Dictionary<NodeId, Run> Find(Graph graph, Registry registry)
    {
        var runs = new Dictionary<NodeId, Run>();
        foreach (var listId in Shown(graph, registry))
        {
            if (graph.Find(listId)?.Node.Block("items")?.Nodes is not { Count: > 1 } items)
            {
                continue;
            }

            // Which earlier item each item is the part of again, by place; then the tips, those no later item takes.
            var takes = new int?[items.Count];
            for (var j = 1; j < items.Count; j++)
            {
                takes[j] = Holds(graph, registry, items, j) ? null : Taken(graph, registry, items, j);
            }

            var taken = takes.OfType<int>().ToHashSet();
            for (var j = 1; j < items.Count; j++)
            {
                if (takes[j] is null || taken.Contains(j))
                {
                    continue;
                }

                var run = new List<NodeId>();
                for (int? at = j; at is { } k; at = takes[k])
                {
                    run.Insert(0, items[k].Id);
                }

                runs[items[j].Id] = new Run(listId, run);
            }
        }

        return runs;
    }

    /// <summary>
    /// The Lists shown as the model: the graph's result, and each List or Group's shape that is an item of one, and so on
    /// in; an if's, a switch's or a loop's blocks' results where it is one; a function's body's result where a call of it
    /// is one. Never a List given to an operation as an input.
    /// </summary>
    private static HashSet<NodeId> Shown(Graph graph, Registry registry) =>
        ShownOf.GetValue(graph, g =>
        {
            var lists = new HashSet<NodeId>();
            var seen = new HashSet<NodeId>();
            var functions = new HashSet<string>();
            void Walk(Node? node)
            {
                if (node is null || !seen.Add(node.Id))
                {
                    return;
                }

                if (node.Operation == Flow.List)
                {
                    lists.Add(node.Id);
                    foreach (var item in node.Block("items")?.Nodes ?? [])
                    {
                        Walk(item);
                    }
                }
                else if (node.Operation == Flow.Group)
                {
                    Walk(ShapeOf(registry, node));
                }
                else if (node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal))
                {
                    if (g.Function(node.Operation) is { } f && functions.Add(f.Id))
                    {
                        Walk(Result(g, registry, f.Body));
                    }
                }
                else if (registry.Find(node.Operation) is { } op && Flow.HasBlocks(op) && op.Id != Flow.Sketch)
                {
                    foreach (var block in node.Blocks)
                    {
                        Walk(Result(g, registry, block.Nodes));
                    }
                }
            }

            Walk(End(g, registry));
            return new ShownLists(lists);
        }).Lists;

    private sealed record ShownLists(HashSet<NodeId> Lists);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Graph, ShownLists> ShownOf = new();

    // The model's end, as the view finds it (Shown.End): the graph's last node that gives a part, a list or a group, or
    // what can't be told, going back past those that give something else (a number, a sketch begun for the next feature,
    // a plane), by the one rule of what a node gives (Gives.Of); a suppressed one handing its base on counts as that base.
    private static Node? End(Graph graph, Registry registry)
    {
        for (var i = graph.Nodes.Count - 1; i >= 0; i--)
        {
            var node = graph.Nodes[i];
            if (HandingOn.HandsNothingOn(registry.Find, node, null))
            {
                continue;
            }

            if (node.Suppressed)
            {
                if (HandingOn.BaseOf(graph, registry, node) is (_, NodeReference r) && graph.Find(r.Node) is { } b &&
                    Gives.Of(graph, registry, b.Node) is ValueKind.Part or ValueKind.List or ValueKind.Group or ValueKind.Any)
                {
                    return b.Node;
                }

                continue;
            }

            if (Gives.Of(graph, registry, node) is ValueKind.Part or ValueKind.List or ValueKind.Group or ValueKind.Any)
            {
                return node;
            }
        }

        return null;
    }

    // A group's shape, as the group itself gives it (Flow.ShapeOf), passing over what is suppressed.
    private static Node? ShapeOf(Registry registry, Node group) => Flow.ShapeOf(group, registry.Find, id => group.Block("nodes")?.Nodes.Any(n => n.Id == id && n.Suppressed) == true);

    // A block's result: its last node that hands anything on (a suppressed one hands on its base, so what is shown is that).
    private static Node? Result(Graph graph, Registry registry, IReadOnlyList<Node> nodes)
    {
        for (var i = nodes.Count - 1; i >= 0; i--)
        {
            var node = nodes[i];
            if (HandingOn.HandsNothingOn(registry.Find, node, null))
            {
                continue;
            }

            return node.Suppressed && HandingOn.BaseOf(graph, registry, node) is (_, NodeReference r) && graph.Find(r.Node) is { } b ? b.Node : node;
        }

        return null;
    }

    // The place of the earlier item whose part the item at this place carries on, leaving aside its copy mark; or null.
    private static int? Taken(Graph graph, Registry registry, IReadOnlyList<Node> items, int index)
    {
        var item = items[index];
        if (item.Suppressed || Carried(graph, registry, item, [], 0) is not NodeReference { Node: var taken })
        {
            return null;
        }

        for (var i = 0; i < index; i++)
        {
            if (items[i].Id == taken)
            {
                // A reference image is never part of the model (D20), so nothing is shown twice by working on it.
                return HandingOn.HandsNothingOn(registry.Find, items[i], null) ? null : i;
            }
        }

        return null;
    }

    /// <summary>
    /// What a node's result carries on from outside it, by the reference it is reached by (a node, or in a function's body
    /// one of its inputs); null where it carries nothing on, or only what it holds. <paramref name="froms"/> are the Froms of
    /// the ifs and loops round it, which a reference to one of them means inside it.
    /// </summary>
    private static Argument? Carried(Graph graph, Registry registry, Node node, Dictionary<NodeId, Argument?> froms, int depth)
    {
        if (depth > Evaluation.Evaluator.MaxBlocks)
        {
            return null;
        }

        if (node.Operation == Flow.Group)
        {
            return Within(graph, registry, node, ShapeOf(registry, node), froms, depth);
        }

        if (node.Operation == Flow.List)
        {
            foreach (var item in node.Block("items")?.Nodes ?? [])
            {
                if (Within(graph, registry, node, item, froms, depth) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        if (node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal))
        {
            if (graph.Function(node.Operation) is not { } f)
            {
                return null;
            }

            foreach (var input in f.Inputs)
            {
                if (node.Arguments.GetValueOrDefault(input.Name) is { } given and (NodeReference or Input) && BodyCarries(graph, registry, f, input.Name, depth + 1))
                {
                    return Meant(given, froms);
                }
            }

            return null;
        }

        if (registry.Find(node.Operation) is not { } op || op.Copies)
        {
            return null;
        }

        if (Flow.HasBlocks(op) && op.Id != Flow.Sketch)
        {
            // An if, a switch, a loop: carried on only where every block that gives anything gives what carries the same
            // part on (an empty block gives the From; one with neither gives nothing, and fails), so an if that makes
            // something else in one branch isn't the part again. A reference to it inside means its From.
            var from = node.Arguments.GetValueOrDefault(Flow.From) is { } f and (NodeReference or Input) ? Meant(f, froms) : null;
            var inner = new Dictionary<NodeId, Argument?>(froms) { [node.Id] = from };
            Argument? carried = null;
            foreach (var block in node.Blocks.Where(b => b.Name != "condition"))
            {
                var result = Result(graph, registry, block.Nodes);
                if (result is null && from is null)
                {
                    continue;
                }

                var gives = result is null ? from : Within(graph, registry, node, result, inner, depth);
                if (gives is null || (carried is not null && !carried.Equals(gives)))
                {
                    return null;
                }

                carried = gives;
            }

            return carried;
        }

        return HandingOn.BaseOf(graph, registry, node) is (_, var @base and (NodeReference or Input)) ? Meant(@base, froms) : null;
    }

    // What a node inside another carries on from outside that one, following what it carries on through the holder's own
    // nodes; null where that ends inside it.
    private static Argument? Within(Graph graph, Registry registry, Node holder, Node? inner, Dictionary<NodeId, Argument?> froms, int depth)
    {
        var inside = new HashSet<NodeId>();
        void Collect(Node n)
        {
            foreach (var b in n.Blocks.SelectMany(b => b.Nodes))
            {
                inside.Add(b.Id);
                Collect(b);
            }
        }

        Collect(holder);
        var at = inner;
        for (var steps = 0; at is not null && steps <= inside.Count; steps++)
        {
            var carried = Carried(graph, registry, at, froms, depth + 1);
            if (carried is NodeReference r && inside.Contains(r.Node))
            {
                at = graph.Find(r.Node)?.Node;
                continue;
            }

            return carried;
        }

        return null;
    }

    // Whether a function's body's result carries on the input named.
    private static bool BodyCarries(Graph graph, Registry registry, Function f, string input, int depth)
    {
        var body = f.Body.Select(n => n.Id).ToHashSet();
        var at = Result(graph, registry, f.Body);
        for (var steps = 0; at is not null && steps <= body.Count; steps++)
        {
            switch (Carried(graph, registry, at, [], depth))
            {
                case Input i:
                    return i.Name == input;
                case NodeReference r when body.Contains(r.Node):
                    at = graph.Find(r.Node)?.Node;
                    continue;
                default:
                    return false;
            }
        }

        return false;
    }

    // A reference as it is meant where it is: to an if or a loop round it, that one's From.
    private static Argument? Meant(Argument argument, Dictionary<NodeId, Argument?> froms) =>
        argument is NodeReference r && froms.TryGetValue(r.Node, out var from) ? from : argument;

    /// <summary>
    /// The warning on a run's tip: the part, how many times it appears in the List and as which items ("bracket appears
    /// twice in parts: as item 1, and as item 2, moved1, a Move of it."), why that is so, and the two answers. Items are
    /// numbered from 1, as the graph shows them ("node 3, items 2").
    /// </summary>
    public static Notice Warning(Graph graph, Registry registry, Run run)
    {
        var list = graph.Find(run.List)!.Node;
        var items = list.Block("items")!.Nodes;
        int Position(NodeId id)
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Id == id)
                {
                    return i + 1;
                }
            }

            return 0;
        }

        string Kind(Node node) => HandingOn.OperationOf(graph, registry, node.Operation)?.DisplayName ?? "step";
        string A(string word) => "AEIOU".Contains(word[0], StringComparison.Ordinal) ? "an" : "a";
        string Called(Node node, string article) => node.Name ?? $"{article} {Kind(node)}";
        // What the item is, of what it carries on: "a Move of it", "a call of LidFor on it", "a Group made from it".
        string Is(Node node, string of) =>
            node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal) ? $"a call of {graph.Function(node.Operation)?.Name ?? "a function"} on {of}"
            : node.Operation == Flow.List ? $"a List holding {of}"
            : node.Operation is Flow.Group || Flow.TakesFrom(node.Operation) ? $"{A(Kind(node))} {Kind(node)} made from {of}"
            : $"{A(Kind(node))} {Kind(node)} of {of}";

        var root = graph[run.Root];
        var said = new List<string> { $"as item {Position(run.Root)}" };
        for (var k = 1; k < run.Items.Count; k++)
        {
            var node = graph[run.Items[k]];
            var of = k == 1 ? "it" : Called(graph[run.Items[k - 1]], "the");
            said.Add($"{(k == run.Items.Count - 1 ? "and " : "")}as item {Position(node.Id)}, {(node.Name is { } name ? $"{name}, " : "")}{Is(node, of)}");
        }

        var (part, tip) = (Called(root, "the"), Called(graph[run.Tip], "the"));
        var times = run.Items.Count == 2 ? "twice" : $"{run.Items.Count} times";
        return new Notice(Code, $"{Called(root, "The")} appears {times} in {list.Name ?? "the List"}: {string.Join(", ", said)}. " +
                                $"Every node of a List is an item, so the model has {(run.Items.Count == 2 ? "both" : "all of them")}.")
        {
            Try = $"Edit it in place, if {tip} is meant to change {part}: {part} then appears once, as changed. " +
                  $"Or keep both, if {tip} is meant to be another one: it is then kept as a copy.",
        };
    }
}
