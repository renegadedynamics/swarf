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

/// <summary>A choice in the view whose picks were kept by number because the search for their rule failed
/// (<see cref="Choose.Failed"/>; <paramref name="Fault"/>, what went wrong): the node, its name, what it picks and how
/// many were picked, for the message of that step to say so once, with how to get a rule later.</summary>
public sealed record ChoiceKept(NodeId Node, string Name, Core.Selection.Selects Selects, int Picked, string Fault, Core.FaultOf Whose = Core.FaultOf.Swarf);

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

    /// <summary>How many nodes <see cref="Deleted"/> names: one, or several deleted at once (D2, "Several selected").</summary>
    public int DeletedCount { get; init; } = 1;

    /// <summary>The inputs that now use something else: the new node (an add), or the deleted node's base (a delete).</summary>
    public IReadOnlyList<InputChange> Changes { get; init; } = [];

    /// <summary>After a delete: the inputs left with nothing, each saying what it needs.</summary>
    public IReadOnlyList<InputChange> Missing { get; init; } = [];

    /// <summary>After a delete: the parts of an assembly a joint placed that none does now, so the assembly isn't made until one does.</summary>
    public IReadOnlyList<NodeId> Unheld { get; init; } = [];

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

    /// <summary>The graph's parameters, where the edit put them in another order: the arguments of the method the C#
    /// export makes, in their new order.</summary>
    public IReadOnlyList<NodeId> Parameters { get; init; } = [];

    /// <summary>After a paste: the functions brought with it.</summary>
    public IReadOnlyList<BroughtFunction> Functions { get; init; } = [];

    /// <summary>After a paste: the sizes whose row here has other figures than where the nodes were copied from; this
    /// document's stands (D18), and that is said, with a way to keep the copied figures.</summary>
    public IReadOnlyList<RowDiffers> Rows { get; init; } = [];

    /// <summary>The nodes nothing uses now, and that aren't the last of their block: the new node, or what only a
    /// deleted node used.</summary>
    public IReadOnlyList<NodeId> Unused { get; init; } = [];

    /// <summary>The steps the edit made pass one of <see cref="Unused"/> over (it made the step, gave it another
    /// base, or put it after the node): each is the step a message names as why nothing uses a node now, before any
    /// step that passed it over already.</summary>
    public IReadOnlyList<NodeId> Passing { get; init; } = [];

    /// <summary>The sketches the edit solved afresh against the model as it now is (D11, C20): each had model edges that
    /// had moved since it was last drawn and didn't follow them there, so the edit stored the drawing as it was with its
    /// model edges where they now are, and from there it is solved in one go, from a drawing made against another model.
    /// Said once, by this edit, as what is held to its model edges may have landed on another side of them.</summary>
    public IReadOnlyList<NodeId> Afresh { get; init; } = [];

    /// <summary>After a rename: the node renamed, and what it was called.</summary>
    public (NodeId Node, string Was)? Renamed { get; init; }

    /// <summary>After a rename: the inputs whose paths still say the old name where Swarf can't follow them to the
    /// node before the model runs (in a function's body, through its input; or into what an if, a switch, a loop or a
    /// call gives), so couldn't be rewritten. Said, never left silent: each may now find nothing by that name.</summary>
    public IReadOnlyList<InputChange> Unfollowed { get; init; } = [];

    /// <summary>A choice in the view whose picks this step kept by number, the search for their rule having failed:
    /// said, so the maker knows why the node warns, and how to give it a rule. Only ever this step's: an edit after it
    /// that says nothing of its own leaves the rest of what was said, never this (<see cref="Inherited"/>).</summary>
    public ChoiceKept? Kept { get; init; }

    /// <summary>What an edit that says nothing of its own leaves of this: all of it, but that a choice's picks were kept
    /// by number, and what still said a renamed node's old name (<see cref="Unfollowed"/>): each true of the step that
    /// said it and not repeated after it (nor, for picks, by a later pick that replaces that step with a rule found). The rest of what that step said (what the add before the choice said,
    /// <see cref="Choose.Failed"/> keeps it) stays; null where nothing else was said.</summary>
    public Told? Inherited => Kept is null && Unfollowed.Count == 0 ? this
        : (this with { Kept = null, Renamed = null, Unfollowed = [] }) is { Any: true } rest ? rest : null;

    /// <summary>Whether there is anything to say.</summary>
    /// <summary>
    /// After a step put in a List's or a Group's item's place (<see cref="Commands.InItsPlace"/>): the item it took the
    /// place of, now outside the List, and that List, so it is said once that the item is now the step and where the part
    /// as drawn went.
    /// </summary>
    public (NodeId Item, NodeId Outside)? InPlace { get; init; }

    /// <summary>Whether what moved out of the List for <see cref="InPlace"/> was a step put there before (a Rotate the triad
    /// added), not the part as drawn: said for what it is.</summary>
    public bool InPlaceStep { get; init; }

    /// <summary>What the edit says of itself in words no other field says: a placement re-placed ("lid was on box; now on
    /// shelf"), a part placed beside itself in a List it couldn't leave, a part put back into its List. Said first.</summary>
    public string? Said { get; init; }

    public bool Any => Said is not null || InPlace is not null || Kept is not null || Changes.Count > 0 || Missing.Count > 0 || Restored.Count > 0 || Owners.Count > 0 || Case is not null || Unused.Count > 0 ||
                       Functions.Count > 0 || Parameters.Count > 0 || Rows.Count > 0 || Afresh.Count > 0 || Unfollowed.Count > 0 || Unheld.Count > 0;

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

    /// <summary>What an input is given, as a message about a changed input names it: the node it refers to; for a
    /// selector, the shape it selects of, which is what changed (D4): "fillet1 will round plate instead", not its edges.
    /// A reference to a block's owner from inside it is worded as anywhere (<see cref="Argument"/>): "what test works on
    /// (plate)".</summary>
    public static string Given(Graph graph, Registry registry, NodeId node, Argument argument) =>
        Argument(graph, registry, node, Picks(argument) is { } selector ? selector.Of : argument);

    // The selector an input is given, straight in or as the edge or the face an axis is taken from.
    private static Selector? Picks(Argument? argument) => (AxisWays.Taken(argument)?.From ?? argument) as Selector;

    /// <summary>
    /// What an input is given, in a message, from the node that has it: as its row writes it, but for a reference to an
    /// if, a switch or a loop from inside its blocks, what that means there (D3), as the inspector names it: "what test
    /// works on (plate)", "drilled's running result". The same name means the owner's output from outside, so a
    /// message that names both (a splice out of a branch) would otherwise name one thing for two (the review of F4).
    /// </summary>
    public static string Argument(Graph graph, Registry registry, NodeId node, Argument argument, Parameter? parameter = null, bool nameBefore = false)
    {
        if (argument is NodeReference r && graph.Find(r.Node)?.Node is { } owner && Flow.TakesFrom(owner.Operation) && References.Holds(graph, r.Node, node))
        {
            var name = Name(graph, r.Node);
            if (owner.Operation is not (Flow.If or Flow.Switch))
            {
                return $"{name}'s running result";
            }

            return owner.Arguments.GetValueOrDefault(Flow.From) is { } from and (NodeReference or PathReference)
                ? $"what {name} works on ({Argument(graph, registry, r.Node, from)})"
                : $"what {name} works on";
        }

        return NodeText.Argument(graph, registry, node, argument, parameter, nameBefore);
    }

    /// <summary>
    /// The inputs changed, as a message names them, with the changes each stands for: a node by its name alone where its
    /// lead changed ("fillet1": a fillet's lead is its edges, whose selector says which solid, D4), else the node and
    /// the input ("part's target").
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
            var others = new List<(string, IReadOnlyList<InputChange>)>();
            foreach (var change in group)
            {
                if (ReferenceEquals(change, lead))
                {
                    continue;
                }

                var display = op?.Parameter(change.Parameter)?.DisplayName.ToLowerInvariant() ?? change.Parameter;
                others.Add(($"{name}'s {display}", [change]));
            }

            if (lead is not null)
            {
                labels.Add((name, [lead]));
            }

            labels.AddRange(others);
        }

        return labels;
    }

    /// <summary>
    /// After a rename, what still says the old name where Swarf can't follow it to the node before the model runs, so
    /// couldn't be rewritten (<see cref="Told.Unfollowed"/>), or null: "1 input still says drilled where Swarf can't
    /// follow it to bored (…), so it was left as it was: node 1 of lift's shape. If it meant this one, write bored there,
    /// or rename it back to drilled." The app's message and the assistants' reply alike.
    /// </summary>
    public static string? Unfollowed(Graph graph, Registry registry, Told told)
    {
        if (told is not { Renamed: var (renamed, called), Unfollowed.Count: > 0 })
        {
            return null;
        }

        var labels = Labels(graph, registry, told.Unfollowed);
        var one = labels.Count == 1;
        var now = graph.Find(renamed)?.Node.Name;
        return $"{Count(labels.Count, "input")} still {(one ? "says" : "say")} {called} where Swarf can't follow {(one ? "it" : "them")} to {now ?? "this node"} " +
               $"(through a function's input, or what an if, a switch, a loop or a call gives), so {(one ? "it was" : "they were")} left as " +
               $"{(one ? "it was" : "they were")}: {string.Join(", ", labels.Select(l => l.Label))}. If {(one ? "it meant" : "they meant")} this one, " +
               (now is null ? $"give it back its name {called}." : $"write {now} there, or rename it back to {called}.");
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
        if (told.Said is { } itself)
        {
            sentences.Add(itself);
        }

        // A step in an item's place: the item is now the step, and the part as drawn sits outside the List.
        if (told.InPlace is { } inPlace && told.Node is { } step)
        {
            var what = graph.Find(step)?.Node is { } made && registry.Find(made.Operation) is { } op ? op.DisplayName : "the step";
            sentences.Add($"{Name(graph, step)} ({what}) now stands in {Name(graph, inPlace.Outside)} where {Name(graph, inPlace.Item)} was; " +
                          $"{Name(graph, inPlace.Item)}{(told.InPlaceStep ? "" : " as drawn")} sits before {Name(graph, inPlace.Outside)}.");
        }

        // A splice, said afterwards where it wasn't asked ("Don't ask again"): in the question's own sentences, made
        // by the same code, so what is said can't differ from what would have been asked.
        if (!asked && told.Moved is { } moved && (told.Changes.Count > 0 || told.Missing.Count > 0))
        {
            sentences.Add($"Spliced {Name(graph, moved)}: {string.Join("; ", Will(graph, registry, told, instead: false, done: true))}.");
        }
        else if (!asked)
        {
            if (told.Changes.Count > 0)
            {
                // What each input now uses, as written from that input's own node: a delete's base, handed to nodes
                // inside an if's branch and outside it, means two things, and is said as two.
                foreach (var group in told.Changes.GroupBy(c => told.Node is { } node ? Name(graph, node)
                             : (told.Base ?? c.Now) is { } given ? Given(graph, registry, c.Node, given) : "something else"))
                {
                    var labels = Labels(graph, registry, [.. group]);
                    sentences.Add($"{Count(labels.Count, "input")} now {(labels.Count == 1 ? "uses" : "use")} {group.Key}: {string.Join(", ", labels.Select(l => l.Label))}.");
                }
            }

            if (told.Restored.Count > 0)
            {
                // After Swap: what the old base's place had been taken for goes back to it.
                var labels = Labels(graph, registry, told.Restored);
                var back = told.Restored[0].Now is { } was ? Given(graph, registry, told.Restored[0].Node, was) : "what it used";
                sentences.Add($"{Count(labels.Count, "input")} {(labels.Count == 1 ? "goes" : "go")} back to {back}: {string.Join(", ", labels.Select(l => l.Label))}.");
            }

            if (told.Missing.Count > 0)
            {
                var labels = Labels(graph, registry, told.Missing);
                var why = told.Pasted ? $"as what {(labels.Count == 1 ? "it" : "they")} used can't be seen where {(labels.Count == 1 ? "it was" : "they were")} pasted"
                    : $"as {told.Deleted ?? "a node"} {(told.DeletedCount > 1 ? "were" : "was")} {told.Gone}";
                sentences.Add($"{Count(labels.Count, "input")} {(labels.Count == 1 ? "is" : "are")} missing, {why}: {string.Join(", ", labels.Select(l => l.Label))}.");
            }

            if (told.Unheld.Count > 0)
            {
                sentences.Add(NothingHolds(graph, told.Unheld, now: true) + ".");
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

        // A pasted size whose row here differs from the copied one: this document's row stands, and the figures that
        // differ are named, since the pasted holes are now drilled to them (D18).
        foreach (var differs in told.Rows)
        {
            if (graph.Row(differs.Kind, differs.Key) is { } here)
            {
                sentences.Add($"The pasted {differs.Key} takes this document's {differs.Key}, whose figures differ: " +
                              $"{Kerf.Swarf.State.Rows.Differences(graph, differs.Kind, here, differs.Copied)}. A size means one thing in a document.");
            }
        }

        if (told.Kept is { } kept)
        {
            sentences.Add(Kept(kept));
        }

        // A rename whose old name some path still says: never asked about (a rename takes nothing away, and undo puts it
        // back), but always said.
        if (Unfollowed(graph, registry, told) is { } unfollowed)
        {
            sentences.Add(unfollowed);
        }

        // Never in a question, so said whether or not the edit was asked about.
        if (Afresh(graph, told) is { } afresh)
        {
            sentences.Add(afresh);
        }

        if (Parameters(graph, told) is { } order)
        {
            sentences.Add(order);
        }

        if (Unused(graph, registry, told, id => Name(graph, id)) is { } unused)
        {
            sentences.Add(unused);
        }

        return sentences.Count == 0 ? null : string.Join(" ", sentences);
    }

    /// <summary>A choice's picks kept by number because the search for their rule failed (<see cref="Choose.Failed"/>):
    /// said once, plainly, with why the node warns and how to get a rule later.</summary>
    public static string Kept(ChoiceKept kept)
    {
        var name = kept.Name;
        var kind = kept.Selects == Core.Selection.Selects.Edges ? "edges" : "faces";
        var noun = kept.Picked == 1 ? kind[..^1] : kind;
        var picks = $"the {(kept.Picked == 1 ? "" : $"{kept.Picked} ")}{noun} you picked for {name}";
        var them = kept.Picked == 1 ? "It is" : "They are";
        return $"Swarf couldn't find the rule for {picks}, {Choose.FaultSaid(kept.Whose)} ({Core.Values.FaultCodes.RuleNotFound}: {kept.Fault}). {them} kept by number, so {name} warns: " +
               $"after a change above, the numbers can mean other {kind}. For a rule, select {name} and press Choose in the view: the picks begin as these, and their rule is found again.";
    }

    /// <summary>
    /// What an edit left with a result nothing uses (D2, rule 4), said by name: "Nothing uses cylinder1." Where a
    /// step just added is why, because it works on an earlier version of the same solid, that is said too, since it
    /// is what the maker or the assistant must look at: "Nothing uses drilled now: rounded works on plate, the step
    /// before it." Null if there is none. Kept until another edit says something, so only what is still true is said:
    /// a node used since isn't unused.
    /// </summary>
    /// <param name="graph">The graph after the edit.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="told">What the edit changed.</param>
    /// <param name="name">How a node is named: the app by its name, the tools by its place and name.</param>
    public static string? Unused(Graph graph, Registry registry, Told told, Func<NodeId, string> name)
    {
        var unused = told.Unused.Where(id => Deleting.Unused(graph, registry, id)).ToList();
        if (unused.Count == 0)
        {
            return null;
        }

        // A step after one of these works on a solid that it is a later version of: that step passed it over, and is
        // what to look at. Said for each such step, with what it works on; the rest are said plainly.
        // The step named is one the edit made, where there is one: an older step that passed the node over too was
        // said when it was made, and isn't what to look at now.
        var passed = unused.Select(id => (Id: id, By: Deleting.PassedOverBy(graph, registry, id, told.Passing) ?? Deleting.PassedOverBy(graph, registry, id)))
                           .Where(p => p.By is not null).ToList();
        if (passed.Count > 0)
        {
            var sentences = passed.GroupBy(p => p.By!.Value).Select(group =>
            {
                var (step, worksOn) = group.Key;
                var names = Listed([.. group.Select(p => name(p.Id))]).Replace(" or ", " and ", StringComparison.Ordinal);
                // Inside an if or a loop, the node the step works on may be the block's owner, meaning what the block
                // works on (D3): said as that, and the step passed over works on it too.
                if (References.Holds(graph, worksOn, step))
                {
                    return $"Nothing uses {names} now: {name(step)} works on {Argument(graph, registry, step, new NodeReference(worksOn))}, " +
                           $"as {names} {(group.Count() == 1 ? "does" : "do")}.";
                }

                var directly = group.All(p => graph.Find(p.Id)?.Node is { } node && Chains.BaseOf(graph, registry, node) is var (_, its) &&
                                              References.Resolve(graph, its) is { Left.Count: 0, Target: var before } && before == worksOn);
                return $"Nothing uses {names} now: {name(step)} works on {name(worksOn)}, " +
                       $"{(directly ? $"the step before {(group.Count() == 1 ? "it" : "them")}" : "an earlier step")}.";
            }).ToList();
            var others = unused.Except(passed.Select(p => p.Id)).Select(name).ToList();
            return string.Join(" ", others.Count == 0 ? sentences : [.. sentences, $"Nothing uses {Listed(others)}."]);
        }

        return $"Nothing uses {Listed([.. unused.Select(name)])}.";
    }

    /// <summary>The sketches an edit solved afresh against the model as it now is (<see cref="Told.Afresh"/>), said once:
    /// "holes has been solved afresh against the model as it now is: …"; null if there are none.</summary>
    public static string? Afresh(Graph graph, Told told) =>
        told.Afresh.Count == 0 ? null
            : $"{Listed([.. told.Afresh.Select(id => Name(graph, id))]).Replace(" or ", " and ", StringComparison.Ordinal)} " +
              $"{(told.Afresh.Count == 1 ? "has" : "have")} been solved afresh against the model as it now is, in one go, from a drawing made against the model as it " +
              $"was: {(told.Afresh.Count == 1 ? "its model edges had" : "their model edges had")} moved since it was last drawn, and it couldn't follow them there. " +
              "What is held to a model edge may have landed on another side of it: look.";

    /// <summary>The parameters' new order, as the exported method's arguments: "The exported method's arguments are now
    /// holes, length."; null if the edit left their order alone.</summary>
    public static string? Parameters(Graph graph, Told told) =>
        told.Parameters.Count == 0 ? null : $"The exported method's arguments are now {string.Join(", ", told.Parameters.Select(p => Name(graph, p)))}.";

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
    /// <param name="done">Whether the edit has been made: each said as now so ("fillet1 now rounds plate"), as a splice
    /// that wasn't asked is said afterwards in the question's words.</param>
    public static List<string> Will(Graph graph, Registry registry, Told told, bool instead, bool done = false)
    {
        var sentences = new List<string>();
        var tail = instead ? " instead" : "";
        foreach (var (_, changes) in Labels(graph, registry, told.Changes))
        {
            var change = changes[0];
            var parameter = Commands.OperationOf(graph, registry, graph[change.Node].Operation)?.Parameter(change.Parameter);
            // What this input will use: as the edit writes it for this node (a case's nodes may hand on different bases).
            // Where a word says what the operation does to it, the shape alone ("fillet1 will round plate"); where the
            // input is named, a selector whole, or "raised's faces will be plate" would call a solid faces.
            var given = Picks(change.Now) is { } selected && parameter?.Verb is null
                ? $"{Selectors.Describe(selected.Steps, selected.Selects, graph)} of {Argument(graph, registry, change.Node, selected.Of)}"
                : change.Now is { } now ? Given(graph, registry, change.Node, now)
                : told.Base is null ? "something else" : Given(graph, registry, change.Node, told.Base);
            var name = Name(graph, change.Node);
            sentences.Add(parameter?.Verb is { } verb
                ? done ? $"{name} now {Does(verb)} {given}" : $"{name} will {verb} {given}{tail}"
                : done ? $"{Input(change, parameter)} is now {given}" : $"{Input(change, parameter)} will be {given}{tail}");
        }

        foreach (var (_, changes) in Labels(graph, registry, told.Missing))
        {
            var change = changes[0];
            var parameter = Commands.OperationOf(graph, registry, graph[change.Node].Operation)?.Parameter(change.Parameter);
            // What it was, where that says more than the deleted node's name: a path into it, a sum.
            var was = change.Was is null or NodeReference or Call or Selector or Core.Graphs.Input ? "" : $" (it was {NodeText.Argument(graph, registry, change.Node, change.Was, parameter)})";
            // A selector stays when what it referred to goes (D4): it isn't missing, its shape is (or a number one of its
            // steps took). Said as it is: "top will have no shape to select of".
            var selector = Picks(change.Now) is { } kept
                ? (BuiltIn.IsSelectorNode(graph[change.Node].Operation) ? Name(graph, change.Node) : Input(change, parameter),
                   kept.Of is Missing ? "no shape to select of" : "a step with no number to go by")
                : ((string Who, string Lacks)?)null;
            sentences.Add(parameter?.Verb is { } verb && parameter.Lead
                ? done ? $"{Name(graph, change.Node)} now has nothing to {verb}" : $"{Name(graph, change.Node)} will have nothing to {verb}"
                : selector is var (who, lacks) ? done ? $"{who} now has {lacks}" : $"{who} will have {lacks}"
                : done ? $"{Input(change, parameter)} is now missing{was}" : $"{Input(change, parameter)} will be missing{was}");
        }

        if (told.Unheld.Count > 0)
        {
            sentences.Add(NothingHolds(graph, told.Unheld, done));
        }

        if (told.Case is { } @case && Case(graph, @case, now: done) is { } changed)
        {
            sentences.Add(changed);
        }

        foreach (var owner in told.Owners)
        {
            if (Owner(graph, owner, now: done) is { } said)
            {
                sentences.Add(said);
            }
        }

        return sentences;

        string Input(InputChange change, Parameter? parameter) =>
            $"{Name(graph, change.Node)}'s {parameter?.DisplayName.ToLowerInvariant() ?? change.Parameter}";
    }

    // What a delete left with no joint: "flap will have no joint to hold it, so hinge can't be made".
    private static string NothingHolds(Graph graph, IReadOnlyList<NodeId> parts, bool now)
    {
        var made = Core.Values.AssemblyValue.Listed(parts.Select(p => graph.Find(p)).OfType<NodePlace>().Select(p => Name(graph, p.Owners[^1].Owner.Id)).Distinct());
        return $"{Core.Values.AssemblyValue.Listed(parts.Select(p => Name(graph, p)))} {(now ? parts.Count == 1 ? "has" : "have" : "will have")} no joint to hold {(parts.Count == 1 ? "it" : "them")}, " +
               $"so {made} can't be made until {(parts.Count == 1 ? "it has" : "they have")} one";
    }

    /// <summary>A verb as a node does it: "rounds", "copies", "cuts from".</summary>
    private static string Does(string verb)
    {
        var space = verb.IndexOf(' ', StringComparison.Ordinal);
        var (word, rest) = space < 0 ? (verb, "") : (verb[..space], verb[space..]);
        word = word.EndsWith('y') && word.Length > 1 && !"aeiou".Contains(word[^2], StringComparison.Ordinal) ? word[..^1] + "ies"
            : word.EndsWith('s') || word.EndsWith('x') || word.EndsWith('z') || word.EndsWith("sh", StringComparison.Ordinal) || word.EndsWith("ch", StringComparison.Ordinal) ? word + "es"
            : word + "s";
        return word + rest;
    }

    /// <summary>"1 input", "3 inputs".</summary>
    public static string Count(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : "s")}";

    /// <summary>"a", "a or b", "a, b or c".</summary>
    public static string Listed(IReadOnlyList<string> names) =>
        names.Count <= 1 ? string.Concat(names) : $"{string.Join(", ", names.Take(names.Count - 1))} or {names[^1]}";
}
