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
    /// <summary>Whether a value holds a part, as the view shows it: a part, or an imported mesh (D19; the owner's ruling of
    /// 6 December 2026: what an STL or a 3MF writes, so the model it ends); a List one of whose items does; a Group whose
    /// shape does; a node that is off, what it hands on.</summary>
    public static bool HoldsPart(Value? value) => value switch
    {
        PartValue or MeshValue => true,
        // An assembly is the model once it has a part in it; an empty one never hides what is above it.
        AssemblyValue assembly => assembly.Parts.Count > 0,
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

    /// <summary>
    /// A way a List is shown other than as the graph's own, as it stands: through <paramref name="Call"/>, one of the graph's
    /// calls, and <paramref name="Functions"/>, the functions it goes through, the call's first and the one whose body
    /// holds the List last; and through <paramref name="Earlier"/>, a loop of the graph's own in an earlier pass of which
    /// it is shown, whose nodes' results (and calls') are the last pass's, so the loop is where it can be said where they
    /// can't. A List of the graph's own shown only in an earlier pass has no call.
    /// </summary>
    public sealed record Showing(NodeId? Call, IReadOnlyList<string> Functions, NodeId? Earlier = null);

    // Where the walk is: the way the nodes are worked out (null for the graph's own outside any loop); whether the run's
    // results are this way's (the graph's own nodes, and a loop's last pass, each loop round it at its last); the call
    // shown through and the functions through; the nodes that ran this way (null where not known); the graph's loop in an
    // earlier pass of which it is; and the loops round it, innermost first, within this body or the graph.
    private sealed record At(string? Path, bool ByResults, NodeId? Top, IReadOnlyList<string> Functions, IReadOnlySet<NodeId>? Done, NodeId? Earlier, Frame? Loops);

    // A loop being walked: the loop, where it stands (its own way, outside its passes), which of its passes (null where its
    // run isn't known) of how many, and the loops round it.
    private sealed record Frame(Node Loop, At Outer, int? Pass, int Count, Frame? Parent);

    /// <summary>
    /// The Lists shown as the model, by the results of a run: its end; each List or Group's shape that is an item of one,
    /// and so on in; the taken block's result of an if or a switch that is one; a Push's list and its item; a loop's
    /// result, its last pass's, and where that leads to the loop's running result (a Push onto the loop, an off node
    /// handing it on), the pass before's, and so back to its From; and in a function's body, the body's result, for each of
    /// the graph's calls that is one. Each is walked as its own run went (<paramref name="ran"/>: the nodes that ran, by the
    /// way they were worked out, <see cref="Way"/> and <see cref="Pass"/>: "c0/inner", "again#1/pick"; <paramref name="passes"/>:
    /// how many passes each loop ran, by its way), or from the graph where that isn't known, every block then walked, so a
    /// mistake is a false alarm. With each List, the ways it is shown other than as the graph's own (<see cref="Showing"/>).
    /// </summary>
    public static IReadOnlyDictionary<NodeId, IReadOnlyList<Showing>> Shown(Graph graph, Registry registry, Func<NodeId, Value?> result,
                                                                           Func<string, IReadOnlySet<NodeId>?>? ran = null, bool unsure = true,
                                                                           IReadOnlyList<Node>? from = null, Func<string, int?>? passes = null)
    {
        var lists = new Dictionary<NodeId, List<Showing>>();
        var seen = new HashSet<(string? Path, NodeId Node)>();
        // A loop's running result in a pass is the pass before's result: walked after the walk that met it, not inside it,
        // so a thousand passes back to the From are a thousand turns of this list, never a thousand frames of the stack.
        var later = new Stack<Action>();

        void Walk(Node? node, At at)
        {
            if (node is null || !seen.Add((at.Path, node.Id)))
            {
                return;
            }

            Value? Of(NodeId id) => at.ByResults ? result(id) : null;
            if (node.Suppressed || Of(node.Id) is OffValue)
            {
                // Off: what it hands on is shown, as its base.
                if (HandingOn.BaseOf(graph, registry, node) is (_, NodeReference r))
                {
                    Reach(r.Node, at);
                }

                return;
            }

            if (node.Operation == Flow.List)
            {
                if (at.Top is not null || at.Earlier is not null)
                {
                    var by = lists.TryGetValue(node.Id, out var known) ? known : lists[node.Id] = [];
                    if (!by.Any(x => x.Call == at.Top && x.Earlier == at.Earlier && x.Functions.SequenceEqual(at.Functions)))
                    {
                        by.Add(new Showing(at.Top, at.Functions, at.Earlier));
                    }
                }
                else
                {
                    lists.TryAdd(node.Id, []);
                }

                foreach (var item in node.Block("items")?.Nodes ?? [])
                {
                    Walk(item, at);
                }
            }
            else if (node.Operation == Flow.Group)
            {
                Walk(at.ByResults ? Flow.ShapeOf(node, registry.Find, id => graph.Find(id)?.Node is { } n && HandingOn.HandsNothingOn(registry.Find, n, Of(id)))
                         : Gives.ShapeOf(node, registry), at);
            }
            else if (node.Operation == Push)
            {
                // A Push gives its list with its item after: both are shown.
                foreach (var argument in new[] { "list", "item" })
                {
                    if (node.Arguments.GetValueOrDefault(argument) is NodeReference r)
                    {
                        Reach(r.Node, at);
                    }
                }
            }
            else if (node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal))
            {
                // A body is walked for each path of calls that shows it, by that path's own run; it sees nothing round the
                // call, so no loop round it either.
                if (graph.Function(node.Operation) is { } f && at.Functions.Count <= Evaluation.Evaluator.MaxBlocks)
                {
                    var inner = Way(at.Path, node.Id);
                    Walk(Own(f.Body), new At(inner, false, at.Top ?? node.Id, [.. at.Functions, f.Id], ran?.Invoke(inner), at.Earlier, null));
                }
            }
            else if (node.Operation is Flow.Repeat or Flow.While or Flow.Until)
            {
                // Met within one of its own passes (an off node's block giving on what the block works on, the loop's
                // running result), it is that: the pass before's.
                for (var around = at.Loops; around is not null; around = around.Parent)
                {
                    if (around.Loop.Id == node.Id)
                    {
                        Running(around);
                        return;
                    }
                }

                // Its result: its last pass's; the From where it ran none; its body walked from the graph, once, where how
                // it ran isn't known.
                var count = passes?.Invoke(Way(at.Path, node.Id));
                if (count is null)
                {
                    var frame = new Frame(node, at, null, 0, at.Loops);
                    Walk(Own(node.Block("body")?.Nodes ?? []), Inside(frame));
                }
                else
                {
                    After(node, at, count.Value - 1, count.Value);
                }
            }
            else if (registry.Find(node.Operation) is { } op && Flow.HasBlocks(op) && op.Id is not (Flow.Sketch or Flow.Assembly))
            {
                foreach (var block in node.Blocks.Where(b => b.Name != "condition"))
                {
                    // Only the block taken: by the graph's results, a block not taken gives its nodes "not taken"; in a
                    // body or a loop's earlier pass, by which of its nodes ran that way, every block where that isn't known.
                    if (Own(block.Nodes) is not { } last ||
                        (at.ByResults ? Of(last.Id) is ErrorValue { Code: "swarf.not-taken" } : at.Done is not null && !at.Done.Contains(last.Id)))
                    {
                        continue;
                    }

                    Walk(last, at);
                }
            }
        }

        // A node a reference leads to, walked where it stands: the loop being walked itself is its running result (the pass
        // before's); a node inside a loop being walked, in that loop's pass; any other, where the loops round the walk
        // stand (a node of the graph's, or of this body, outside them all).
        void Reach(NodeId target, At at)
        {
            if (graph.Find(target) is not { } place)
            {
                return;
            }

            var outermost = at;
            for (var frame = at.Loops; frame is not null; frame = frame.Parent)
            {
                if (frame.Loop.Id == target)
                {
                    Running(frame);
                    return;
                }

                if (place.Owners.Any(o => o.Owner.Id == frame.Loop.Id))
                {
                    Walk(place.Node, Inside(frame));
                    return;
                }

                outermost = frame.Outer;
            }

            Walk(place.Node, outermost);
        }

        // A loop's running result within a pass: the pass before's result; the From in its first pass, or where how it ran
        // isn't known.
        void Running(Frame frame)
        {
            later.Push(frame.Pass is { } pass ? () => After(frame.Loop, frame.Outer, pass - 1, frame.Count) : () => From(frame.Loop, frame.Outer));
        }

        // A loop's result after a pass: what its body's last node gave in that pass (an empty body hands on the running
        // result); before its first, its From.
        void After(Node loop, At outer, int pass, int count)
        {
            if (pass < 0)
            {
                From(loop, outer);
                return;
            }

            var frame = new Frame(loop, outer, pass, count, outer.Loops);
            if (Own(loop.Block("body")?.Nodes ?? []) is { } last)
            {
                Walk(last, Inside(frame));
            }
            else
            {
                Running(frame);
            }
        }

        void From(Node loop, At outer)
        {
            if (loop.Arguments.GetValueOrDefault(Flow.From) is NodeReference r)
            {
                Reach(r.Node, outer);
            }
        }

        // The walk inside a loop's pass: its own way, the run's results only for the last pass (each loop round it at its
        // last), and, for an earlier pass of a loop of the graph's own, that loop to say what can't be said on its items.
        At Inside(Frame frame)
        {
            var outer = frame.Outer;
            if (frame.Pass is not { } pass)
            {
                return outer with { Path = UnknownPass(outer.Path, frame.Loop.Id), ByResults = false, Done = null, Loops = frame };
            }

            var way = Pass(outer.Path, frame.Loop.Id, pass);
            var last = pass == frame.Count - 1;
            return outer with
            {
                Path = way, ByResults = outer.ByResults && last, Done = ran?.Invoke(way), Loops = frame,
                Earlier = outer.Earlier ?? (!last && outer.Functions.Count == 0 ? frame.Loop.Id : null),
            };
        }

        // A block's result as the block's own node: its last that hands anything on, an off one standing as itself where
        // it hands something on (its base reached from it, where the base stands), and passed over where it hands nothing.
        // Never the base in its place (Gives.Result), as which nodes ran in a pass, and which block a pass took, are told by
        // the block's own nodes: an off node's base may be the loop, or a node outside the block, which no pass's record
        // holds.
        Node? Own(IReadOnlyList<Node> nodes)
        {
            for (var i = nodes.Count - 1; i >= 0; i--)
            {
                var node = nodes[i];
                if (HandingOn.HandsNothingOn(registry.Find, node, null))
                {
                    continue;
                }

                if (!node.Suppressed || (HandingOn.BaseOf(graph, registry, node) is (_, NodeReference r) && graph.Find(r.Node) is not null))
                {
                    return node;
                }
            }

            return null;
        }

        // From the graph's end; or, previewing a function's body as it is edited, from the body's.
        Walk(Of(graph, registry, from ?? graph.Nodes, result, unsure), new At(null, true, null, [], null, null, null));
        while (later.Count > 0)
        {
            later.Pop()();
        }

        return lists.ToDictionary(l => l.Key, l => (IReadOnlyList<Showing>)l.Value);
    }

    // A Push onto a list (BuiltIn's list.push).
    private const string Push = "list.push";
}
