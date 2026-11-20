using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;

namespace Kerf.Swarf.State;

/// <summary>One input an edit changed: the node, its parameter, and what the parameter was given before and after
/// (null where it had, or has, nothing).</summary>
public sealed record InputChange(NodeId Node, string Parameter, Argument? Was, Argument? Now);

/// <summary>What a block's owner gives, where an edit changed it (D2 of docs/format-4.md, and the review of F3a): the
/// last node of an if's branch, a loop's body or a function is its result, a group's last shape is its shape, and every
/// node of a list is an item.</summary>
public enum OwnerGives
{
    /// <summary>A branch of an if or a switch, a loop's body, or a function: its last node.</summary>
    Result,

    /// <summary>A while's or an until's condition: its last node.</summary>
    Condition,

    /// <summary>A group: its last node that makes a shape.</summary>
    Shape,

    /// <summary>A list: its items.</summary>
    Items,
}

/// <summary>
/// A change to what a block's owner gives: which owner (a node, or a function by id), which of its blocks, in what way,
/// and what it gives now: a node, or nothing (an empty branch gives what its if is given; an empty function, nothing);
/// for a list, how many items.
/// </summary>
/// <param name="Reordered">For a list whose items are the same in number: that they are in another order (a move).</param>
public sealed record OwnerChange(NodeId? Owner, string? Function, string Block, OwnerGives Gives, NodeId? Now, int Items = 0, bool Reordered = false);

/// <summary>A function brought into the graph with a pasted call of it (F4, as the review found): a call means the
/// function it called, so where this graph had none of that name it comes with the call, and where this graph's of that
/// name is another function (<paramref name="Instead"/>, its name), the copy's comes under a free name.</summary>
public sealed record BroughtFunction(string Id, string? Instead);

/// <summary>A switch's case added or removed (D2 of docs/format-4.md, as the review of F3b found): either changes what
/// the switch gives when its value is that case's, so it is said, or asked first.</summary>
public sealed record CaseChange(NodeId Switch, string Key, bool Added);

/// <summary>
/// What the last edit changed besides the node it was about, for the maker to be told (D2 of docs/format-4.md): adding
/// a step that carries a shape on takes its base's place for everything below, and that is said, not asked, with the
/// count and the names; deleting hands a node's users on, or leaves their inputs missing; and either may change what a
/// block's owner gives. It is part of the state until the next edit, so the rows it names can be marked and each
/// change put back. Nothing in it is words: <see cref="Telling"/> says it, from the graph as it stands.
/// </summary>
public sealed record Told
{
    /// <summary>The node added or duplicated; null after a delete or a move.</summary>
    public NodeId? Node { get; init; }

    /// <summary>The node moved (F4 of docs/format-4.md): spliced, so that the inputs below say what each now uses; or
    /// moved plainly, changing only what a block's owner gives.</summary>
    public NodeId? Moved { get; init; }

    /// <summary>After a paste: the inputs of the pasted nodes that referred to what can't be seen where they landed, and
    /// were taken away (<see cref="Missing"/>), are said as such, not as "deleted".</summary>
    public bool Pasted { get; init; }

    /// <summary>Whether <see cref="Node"/> is a copy (Duplicate), not a new node.</summary>
    public bool Copy { get; init; }

    /// <summary>After a delete: what the deleted node was called; after a case or a function's input is removed, which.</summary>
    public string? Deleted { get; init; }

    /// <summary>What happened to <see cref="Deleted"/>: "deleted", or "removed" for a case or a function's input.</summary>
    public string Gone { get; init; } = "deleted";

    /// <summary>The inputs that now use something else: the new node (an add), or the deleted node's base (a delete).</summary>
    public IReadOnlyList<InputChange> Changes { get; init; } = [];

    /// <summary>After a delete: the inputs left with nothing, each saying what it needs.</summary>
    public IReadOnlyList<InputChange> Missing { get; init; } = [];

    /// <summary>After a delete: what the handed-on inputs now use, as the deleted node used it.</summary>
    public Argument? Base { get; init; }

    /// <summary>After Swap: the inputs that went back to what they used before the node took the old base's place.</summary>
    public IReadOnlyList<InputChange> Restored { get; init; } = [];

    /// <summary>What blocks' owners now give, where the edit changed it: one for an add or a delete; for a move, the
    /// block it left and the block it went into may both change.</summary>
    public IReadOnlyList<OwnerChange> Owners { get; init; } = [];

    /// <summary>What a block's owner now gives, if the edit changed it: the first of <see cref="Owners"/>.</summary>
    public OwnerChange? Owner
    {
        get => Owners.Count > 0 ? Owners[0] : null;
        init => Owners = value is null ? [] : [value];
    }

    /// <summary>A switch's case added or removed.</summary>
    public CaseChange? Case { get; init; }

    /// <summary>After a paste: the functions brought with it.</summary>
    public IReadOnlyList<BroughtFunction> Functions { get; init; } = [];

    /// <summary>The nodes nothing uses now, and that aren't the last of their block: the new node, or what only a
    /// deleted node used.</summary>
    public IReadOnlyList<NodeId> Unused { get; init; } = [];

    /// <summary>Whether there is anything to say.</summary>
    public bool Any => Changes.Count > 0 || Missing.Count > 0 || Restored.Count > 0 || Owners.Count > 0 || Case is not null || Unused.Count > 0 ||
                       Functions.Count > 0;

    /// <summary>Every input the edit changed, said or marked.</summary>
    public IEnumerable<InputChange> Inputs => Changes.Concat(Restored).Concat(Missing);

    /// <summary>Every node the edit touched, said or marked: for the rows' marks.</summary>
    public IEnumerable<NodeId> Marked => Inputs.Select(c => c.Node).Distinct();
}

/// <summary>The words for what an edit changed (D2 of docs/format-4.md), from the graph as it stands, so a node renamed
/// since reads by its name now: what is said after an add, a delete or a duplicate, and what is asked before a delete.</summary>
public static class Telling
{
    /// <summary>What a node is called in a message: its name, or its place ("node 4") where it has none.</summary>
    public static string Name(Graph graph, NodeId id) => graph.Find(id)?.Node.Name ?? Tree.Label(graph, id);

    /// <summary>
    /// The inputs changed, as a message names them, with the changes each stands for: a node by its name alone where its
    /// lead changed ("fillet1"), else the node and the input ("part's target"). A selector written into another input
    /// of a node whose lead changed too is the same change (a fillet's edges are its solid's), and is said once.
    /// </summary>
    public static IReadOnlyList<(string Label, IReadOnlyList<InputChange> Changes)> Labels(Graph graph, Registry registry, IReadOnlyList<InputChange> changes)
    {
        var labels = new List<(string, IReadOnlyList<InputChange>)>();
        foreach (var group in changes.GroupBy(c => c.Node))
        {
            if (graph.Find(group.Key) is not { } place)
            {
                continue;
            }

            var op = Commands.OperationOf(graph, registry, place.Node.Operation);
            var lead = group.FirstOrDefault(c => op?.Parameter(c.Parameter)?.Lead == true);
            var name = Name(graph, group.Key);
            var folded = new List<InputChange>();
            var others = new List<(string, IReadOnlyList<InputChange>)>();
            foreach (var change in group)
            {
                if (ReferenceEquals(change, lead))
                {
                    continue;
                }

                // A selector of the same solid as the lead: one input, as it will be when a selection carries its shape (D4).
                if (lead is not null && (change.Was ?? change.Now) is Call call && Selectors.OfOperation(call.Operation) is not null)
                {
                    folded.Add(change);
                    continue;
                }

                var display = op?.Parameter(change.Parameter)?.DisplayName.ToLowerInvariant() ?? change.Parameter;
                others.Add(($"{name}'s {display}", [change]));
            }

            if (lead is not null)
            {
                labels.Add((name, [lead, .. folded]));
            }

            labels.AddRange(others);
        }

        return labels;
    }

    /// <summary>
    /// What an edit changed, in a sentence or two, or null if it changed nothing else: "2 inputs now use fillet1: boss's
    /// plane, part's target." "Nothing uses cylinder1." "if1's then branch now gives fillet1."
    /// </summary>
    /// <param name="graph">The graph after the edit.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="told">What the edit changed.</param>
    /// <param name="asked">Whether the maker was asked first, and agreed: what the question said isn't said again,
    /// only what is news since (what nothing uses now).</param>
    public static string? Text(Graph graph, Registry registry, Told told, bool asked = false)
    {
        var sentences = new List<string>();
        if (!asked)
        {
            if (told.Changes.Count > 0 && told.Moved is not null)
            {
                // A splice changes inputs to different things: what is handed on, what the node now works on, and what
                // now uses it. One sentence for each thing now used, as an add says its one.
                foreach (var group in told.Changes.GroupBy(c => c.Now is null ? "nothing" : NodeText.Argument(graph, registry, c.Node, c.Now)))
                {
                    var labels = Labels(graph, registry, [.. group]);
                    sentences.Add($"{Count(labels.Count, "input")} now {(labels.Count == 1 ? "uses" : "use")} {group.Key}: {string.Join(", ", labels.Select(l => l.Label))}.");
                }
            }
            else if (told.Changes.Count > 0)
            {
                var labels = Labels(graph, registry, told.Changes);
                var uses = told.Node is { } node ? Name(graph, node)
                    : told.Base is { } given ? NodeText.Argument(graph, registry, told.Changes[0].Node, given) : "something else";
                sentences.Add($"{Count(labels.Count, "input")} now {(labels.Count == 1 ? "uses" : "use")} {uses}: {string.Join(", ", labels.Select(l => l.Label))}.");
            }

            if (told.Restored.Count > 0)
            {
                // After Swap: what the old base's place had been taken for goes back to it.
                var labels = Labels(graph, registry, told.Restored);
                var back = told.Restored[0].Now is { } was ? NodeText.Argument(graph, registry, told.Restored[0].Node, was) : "what it used";
                sentences.Add($"{Count(labels.Count, "input")} {(labels.Count == 1 ? "goes" : "go")} back to {back}: {string.Join(", ", labels.Select(l => l.Label))}.");
            }

            if (told.Missing.Count > 0)
            {
                var labels = Labels(graph, registry, told.Missing);
                var why = told.Pasted ? $"as what {(labels.Count == 1 ? "it" : "they")} used can't be seen where {(labels.Count == 1 ? "it was" : "they were")} pasted"
                    : $"as {told.Deleted ?? "a node"} was {told.Gone}";
                sentences.Add($"{Count(labels.Count, "input")} {(labels.Count == 1 ? "is" : "are")} missing, {why}: {string.Join(", ", labels.Select(l => l.Label))}.");
            }

            if (told.Case is { } @case && Case(graph, @case, now: true) is { } changed)
            {
                sentences.Add(changed + ".");
            }

            foreach (var function in told.Functions)
            {
                var name = graph.Function(function.Id)?.Name ?? function.Id;
                sentences.Add(function.Instead is { } other
                    ? $"This graph's {other} is another function, so the one it calls was brought with it as {name}."
                    : $"The function {name} was brought with it.");
            }

            foreach (var owner in told.Owners)
            {
                if (Owner(graph, owner, now: true) is { } said)
                {
                    sentences.Add(said + ".");
                }
            }
        }

        // Kept until another edit says something, so only what is still true is said: a node used since isn't "unused".
        var unused = told.Unused.Where(id => Deleting.Unused(graph, registry, id)).Select(id => Name(graph, id)).ToList();
        if (unused.Count > 0)
        {
            sentences.Add($"Nothing uses {Listed(unused)}.");
        }

        return sentences.Count == 0 ? null : string.Join(" ", sentences);
    }

    /// <summary>
    /// What a block's owner gives, in words: "if1's then branch now gives fillet1" after an edit
    /// (<paramref name="now"/>), or "if1's then branch will give what if1 is given (plate) instead" before a delete.
    /// </summary>
    public static string? Owner(Graph graph, OwnerChange change, bool now)
    {
        var owner = change.Owner is { } id ? graph.Find(id)?.Node : null;
        var name = change.Function is { } f ? graph.Function(f)?.Name ?? f : change.Owner is { } o ? Name(graph, o) : null;
        if (name is null)
        {
            return null;
        }

        var gives = change.Now is { } n ? Name(graph, n) : null;
        switch (change.Gives)
        {
            case OwnerGives.Items:
                return change.Reordered ? $"{name}'s items {(now ? "are now" : "will be")} in another order"
                    : $"{name} {(now ? "now has" : "will have")} {Count(change.Items, "item")}";
            case OwnerGives.Shape:
                return gives is null ? $"{name} {(now ? "now has" : "will have")} no shape"
                    : now ? $"{name}'s shape is now {gives}" : $"{name}'s shape will be {gives} instead";
            case OwnerGives.Condition:
                return gives is null ? $"{name} {(now ? "now has" : "will have")} no condition"
                    : now ? $"{name}'s condition is now {gives}" : $"{name}'s condition will be {gives} instead";
        }

        var subject = change.Function is not null ? name : owner?.Operation switch
        {
            Flow.If => $"{name}'s {change.Block} branch",
            Flow.Switch => $"{name}'s {change.Block}",
            _ => $"each pass of {name}",
        };
        if (subject is null)
        {
            return null;
        }

        // An empty branch or body gives what its node is given, its From (D3); an empty function gives nothing.
        gives ??= owner is null ? "nothing"
            : owner.Arguments.GetValueOrDefault(Flow.From) is NodeReference from && graph.Find(from.Node) is not null ? $"what {name} is given ({Name(graph, from.Node)})"
            : owner.Arguments.ContainsKey(Flow.From) ? $"what {name} is given"
            : "nothing";
        var said = now ? $"{subject} now gives {gives}" : $"{subject} will give {gives} instead";
        return said.StartsWith("each ", StringComparison.Ordinal) && now ? "E" + said[1..] : said;
    }

    /// <summary>
    /// What a switch gives for a case's value, once the case is added or removed: "switch1 has a new case b: for b it
    /// now gives what switch1 is given (plate), not its default" after an add; "for a, switch1 will give its default
    /// instead" before a removal, and "now gives its default" after one.
    /// </summary>
    public static string? Case(Graph graph, CaseChange change, bool now)
    {
        if (graph.Find(change.Switch)?.Node is not { } node)
        {
            return null;
        }

        var name = Name(graph, change.Switch);
        if (change.Added)
        {
            var given = node.Arguments.GetValueOrDefault(Flow.From) is NodeReference from && graph.Find(from.Node) is not null ? $" ({Name(graph, from.Node)})" : "";
            return $"{name} has a new case {change.Key}: for {change.Key} it now gives what {name} is given{given}, not its default";
        }

        return now ? $"For {change.Key}, {name} now gives its default" : $"for {change.Key}, {name} will give its default instead";
    }

    /// <summary>
    /// What an edit about to be made would change, a sentence for each input a message would name, as a question puts
    /// it: by what the operation does to it where a word says that ("fillet1 will round plate"), else by the input
    /// ("cut1's tool will be cylinder1"); each input left missing; what a switch and each block's owner would give. A
    /// delete's question says "instead" (<see cref="Deleting.Question"/>); a splice's names the new thing alone, as
    /// worked case 10 of docs/format-4.md has it.
    /// </summary>
    /// <param name="graph">The graph the names are read from.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="told">What the edit would change.</param>
    /// <param name="instead">Whether each change is said as "… instead".</param>
    public static List<string> Will(Graph graph, Registry registry, Told told, bool instead)
    {
        var sentences = new List<string>();
        var tail = instead ? " instead" : "";
        foreach (var (_, changes) in Labels(graph, registry, told.Changes))
        {
            var change = changes[0];
            var parameter = Commands.OperationOf(graph, registry, graph[change.Node].Operation)?.Parameter(change.Parameter);
            // What this input will use: as the edit writes it for this node (a case's nodes may hand on different bases).
            var given = change.Now is { } now ? NodeText.Argument(graph, registry, change.Node, now)
                : told.Base is null ? "something else" : NodeText.Argument(graph, registry, change.Node, told.Base);
            sentences.Add(parameter?.Verb is { } verb ? $"{Name(graph, change.Node)} will {verb} {given}{tail}" : $"{Input(change, parameter)} will be {given}{tail}");
        }

        foreach (var (_, changes) in Labels(graph, registry, told.Missing))
        {
            var change = changes[0];
            var parameter = Commands.OperationOf(graph, registry, graph[change.Node].Operation)?.Parameter(change.Parameter);
            // What it was, where that says more than the deleted node's name: a path into it, a sum.
            var was = change.Was is null or NodeReference or Call or Core.Graphs.Input ? "" : $" (it was {NodeText.Argument(graph, registry, change.Node, change.Was, parameter)})";
            sentences.Add(parameter?.Verb is { } verb && parameter.Lead ? $"{Name(graph, change.Node)} will have nothing to {verb}" : $"{Input(change, parameter)} will be missing{was}");
        }

        if (told.Case is { } @case && Case(graph, @case, now: false) is { } changed)
        {
            sentences.Add(changed);
        }

        foreach (var owner in told.Owners)
        {
            if (Owner(graph, owner, now: false) is { } said)
            {
                sentences.Add(said);
            }
        }

        return sentences;

        string Input(InputChange change, Parameter? parameter) =>
            $"{Name(graph, change.Node)}'s {parameter?.DisplayName.ToLowerInvariant() ?? change.Parameter}";
    }

    /// <summary>"1 input", "3 inputs".</summary>
    public static string Count(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : "s")}";

    /// <summary>"a", "a or b", "a, b or c".</summary>
    public static string Listed(IReadOnlyList<string> names) =>
        names.Count <= 1 ? string.Concat(names) : $"{string.Join(", ", names.Take(names.Count - 1))} or {names[^1]}";
}
