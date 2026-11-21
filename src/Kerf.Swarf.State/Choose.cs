using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// The view choosing for a selector (D7 of docs/format-4.md): which node's, which input's, and what the picks so far
/// make of it. The picks themselves are <see cref="AppState.Picked"/>, on the shape the selector is of; what is stored
/// is never the picks but the rule they make (<see cref="Choose.Rule"/>), the one the maker is shown.
/// </summary>
/// <param name="Node">The node the selector is written in.</param>
/// <param name="Parameter">The input it is written into; null for an Edges or a Faces node's own.</param>
/// <param name="Selects">Edges or faces: the only kind a click here picks.</param>
public sealed record Choosing(NodeId Node, string? Parameter, Selects Selects)
{
    /// <summary>Whether choosing has changed the graph since it began, or since the last edit of the node's other
    /// inputs. Its changes are one undo step: the first pushes the graph as it was, the rest replace what the first
    /// made (<see cref="Choose.Rule"/>).</summary>
    public bool Changed { get; init; }

    /// <summary>The picks <see cref="Rule"/> and <see cref="Offered"/> were found for. While it isn't the very set
    /// picked now, a rule for the new picks is still being found (<see cref="Choose.Pending"/>).</summary>
    public IReadOnlySet<ElementRef>? RuleFor { get; init; }

    /// <summary>The rule the picks make, as the selector now holds it: null with nothing picked.</summary>
    public SelectorSteps? Rule { get; init; }

    /// <summary>Every rule that selects exactly the picks, simplest first (C14), the one chosen among them; or, where
    /// none does, the picks by number alone, which warns.</summary>
    public IReadOnlyList<SelectorSteps> Offered { get; init; } = [];

    /// <summary>What the last click, or the start, left out and why, in the maker's words; null if nothing.</summary>
    public string? Said { get; init; }

    /// <summary>The selector as choosing found it: what Esc puts back, and, where it had a rule, what picks unchanged
    /// keep (finishing with the picks it began with changes nothing).</summary>
    public Selector? Was { get; init; }

    /// <summary>The picks choosing began with: what <see cref="Was"/>'s rule selected, where it had one; else none.</summary>
    public IReadOnlySet<ElementRef> Began { get; init; } = new HashSet<ElementRef>();

    /// <summary>The shape the picks are on, as the view showed it when they were made: the rule is found on it, even
    /// while the graph is worked out again after a change and the shape isn't known afresh yet.</summary>
    public ModelShape? On { get; init; }

    /// <summary>The maker left while the rule for the latest picks was still being found (Enter, Done, selecting
    /// another node, any way out that isn't an edit): the choice finishes first. The bar says so and offers two ways out,
    /// keeping the picks by number at once (<see cref="Choose.KeepAsPicked"/>) or cancelling; when the rule arrives it is
    /// kept, as the choice's own step, and choosing ends (<see cref="Choose.Rule"/>). Nothing else changes meanwhile.</summary>
    public bool Finishing { get; init; }

    /// <summary>What the maker did to leave while the choice finishes, done once it has (another node selected, say):
    /// one, never a queue, since nothing else can be done while it finishes. Null where leaving asks for nothing more
    /// (Enter, Done, M).</summary>
    public Intention? Then { get; init; }

    /// <summary>Finding the rule failed, unexpectedly (a fault in Swarf): what went wrong, for the bar to say; the picks
    /// are then kept by number, which warns. Null if it didn't.</summary>
    public string? Fault { get; init; }
}

/// <summary>A way of leaving a choice, remembered while it finishes (<see cref="Choosing.Then"/>): what happens then, in
/// the bar's words ("box1 is selected"), and the command that does it, run on the state once choosing has ended; or,
/// with no command, what the maker must do again then (another choice, which begins from what its selector selects
/// once the graph just kept has been worked out again, so can't be begun in the same moment).</summary>
public sealed record Intention(string Words, Func<AppState, AppState>? Run);

/// <summary>What the search found for a set of picks: every rule that selects exactly them, the one to keep first, with
/// what it selects on the shape picked on; or, where the search failed (a fault in Swarf), the picks by number and what
/// went wrong.</summary>
public sealed record Found(IReadOnlyList<SelectorSteps> Offered, Expectation? Expect, string? Fault)
{
    /// <summary>The rule kept: the first offered.</summary>
    public SelectorSteps Rule => Offered[0];
}

/// <summary>
/// Choosing in the view (D7 of docs/format-4.md, V1 of its work): a node added with a selector that has no rule, or
/// asked to by "Choose in the view", puts the view in picking for that selector. Each click on the shape the selector
/// is of adds an edge or a face, or takes it away again; the rule that selects exactly the picks is found (by the view,
/// off the UI thread: <see cref="SelectorSearch.Suggest"/>) and written into the selector at once, so the node's result
/// follows the choice, and shown beside the picks with the other rules they could be. Finishing keeps the rule;
/// <see cref="Cancel"/> puts the selector back as choosing found it. All the choice's changes to the graph are one undo
/// step. What is kept is always the rule the maker saw, and nothing picked is lost without a word.
/// <para>
/// <b>Nothing arrives after a choice has ended</b> (D7 of docs/format-4.md, settled 21 November 2026), and nothing is
/// written into the undo history after the fact: whenever choosing ends, the graph holds exactly what the bar showed.
/// It ends in one of four ways. With the rule in, any way of leaving keeps the rule shown. Leaving while the rule is
/// being found (<see cref="Leaving"/>) puts the choice in <see cref="Choosing.Finishing"/>: it ends when the rule
/// arrives, kept in the ordinary way, and nothing else can be done meanwhile but the two ways out. Kept as picked
/// (<see cref="KeepAsPicked"/>): the picks by number, as an edit of the choice's own; which is also what happens, first,
/// to an edit that arrives while the rule is being found (<see cref="KeptFirst"/>; the store's
/// <see cref="AppStore.DispatchFromOutside"/> for an assistant's). And <see cref="Cancel"/>.
/// </para>
/// <para>
/// <b>Who a click belongs to.</b> In sketch mode, the sketch's; otherwise, while choosing, the choice's
/// (<see cref="Click"/>); otherwise it picks, and what is picked is measured. Choosing never starts in sketch mode,
/// and entering sketch mode, an edit to another node, undo, redo and selecting another node all end it. An edit to the
/// same node's other inputs (its radius, typed beside the picks) leaves it on.
/// </para>
/// <para>
/// Nothing here chooses a rule the maker hasn't seen, and nothing here is the assistants': their nodes start with
/// nothing chosen, and stay so until someone chooses.
/// </para>
/// </summary>
public static class Choose
{
    private static readonly IReadOnlySet<ElementRef> None = new HashSet<ElementRef>();

    /// <summary>
    /// The selector with no rule yet that a node would be chosen for in the view, with the input it is written in (null
    /// for an Edges or a Faces node's own): the operation's lead first (a Fillet's edges, a Shell's openings, an
    /// Extrude's profile given a solid), then any other input in order. Found from what the node holds and the
    /// operation declares, never from a list of operations. Null where there is none, or its shape is missing.
    /// </summary>
    public static (string? Parameter, Selector Selector)? Unchosen(Graph graph, Registry registry, Node node)
    {
        if (Selectors.In(node, null) is { Steps: null } own)
        {
            return own.Of is Missing ? null : (null, own);
        }

        if (Commands.OperationOf(graph, registry, node.Operation) is not { } op)
        {
            return null;
        }

        foreach (var p in op.Parameters.OrderBy(p => p.Lead ? 0 : 1))
        {
            if (Selectors.In(node, p.Name) is { Steps: null } selector && selector.Of is not Missing)
            {
                return (p.Name, selector);
            }
        }

        return null;
    }

    /// <summary>
    /// Why a node's selector can't be chosen for in the view, in the maker's words; null where it can. Not where its
    /// shape is no node's result (a function's input, a loop's running result), since every click there would be
    /// refused: the inspector says so, and offers its rules. Not where its shape is missing, nor in sketch mode.
    /// </summary>
    public static string? CannotStart(AppState s, NodeId node, string? parameter)
    {
        if (s.Graph.Find(node) is not { } place || Selectors.In(place.Node, parameter) is not { } selector || selector.Of is Missing)
        {
            return "There is no shape to pick on.";
        }

        if (s.Sketching is not null)
        {
            return "Sketch mode has the view's clicks: leave it first.";
        }

        var c = new Choosing(node, parameter, selector.Selects);
        if (Source(s, c) is not { } source || s.Graph.Find(source) is null)
        {
            var what = Plural(selector.Selects);
            return $"These {what} are of a shape the node is given, which is no one node's result, so they can't be picked in the view: choose a rule here instead.";
        }

        if (selector.Steps is not null && Shown.Picks(s, place.Node, selector) is null)
        {
            // Begun from what its rule selects now, which must be known to begin from.
            return s.Evaluating
                ? $"What its rule selects is still being worked out: a moment, then pick in the view."
                : $"Its rule selects no {Plural(selector.Selects)} just now, so there are no picks to begin from: choose a rule here, or take the rule away to pick afresh.";
        }

        return null;
    }

    /// <summary>
    /// Starts choosing in the view for a node's selector (<see cref="Unchosen"/>, or the one in
    /// <paramref name="parameter"/>, which may have a rule already), selecting the node. A selector with a rule begins
    /// with what it selects now as the picks; one with none, with the picks given that are on its shape and of its kind
    /// (made before the node was added), and any others are named, with why they were left out. Nothing changes where
    /// there is no such selector, where nothing can be picked (<see cref="CannotStart"/>), in sketch mode, or where a
    /// rule's selection isn't worked out yet.
    /// </summary>
    public static AppState Start(AppState s, Registry registry, NodeId node, string? parameter = null, IReadOnlySet<ElementRef>? picked = null)
    {
        if (s.Sketching is not null || s.Graph.Find(node) is not { } place)
        {
            return s;
        }

        (string? Parameter, Selector Selector)? found = parameter is null
            ? Unchosen(s.Graph, registry, place.Node)
            : Selectors.In(place.Node, parameter) is { } given && given.Of is not Missing ? (parameter, given) : null;
        if (found is not { } chosen || CannotStart(s, node, chosen.Parameter) is not null)
        {
            return s;
        }

        // Choosing for another selector first ends this choice, as any other way out does: at once with the rule in,
        // and this choice begins; else the choice finishes (Leaving), and the bar says to ask again once it has.
        if (Leaving(s, $"press Choose in the view again to choose the {Plural(chosen.Selector.Selects)} for {Name(s.Graph, node)}", null) is { } held)
        {
            return held;
        }

        var choosing = new Choosing(node, chosen.Parameter, chosen.Selector.Selects) { Was = chosen.Selector, On = Part(s, node, chosen.Selector) };
        var ended = s with { Choosing = null };
        var selected = Commands.Select(ended, node);
        if (chosen.Selector.Steps is { } rule)
        {
            // What the rule selects now, as picks: a pick added or taken away finds the rule again; none, and it stays.
            if (Shown.Picks(s, place.Node, chosen.Selector) is not { } now)
            {
                return s;
            }

            return selected with
            {
                Choosing = choosing with { Began = now.Picks, RuleFor = now.Picks, Rule = rule, Offered = [rule], On = now.Part },
                Picked = now.Picks,
                Inspecting = null,
            };
        }

        IReadOnlySet<ElementRef> kept = None;
        string? said = null;
        if (picked is { Count: > 0 })
        {
            var fits = picked.Where(p => Refusal(selected, choosing, p) is null).ToHashSet();
            kept = fits;
            said = LeftOut(selected, choosing, [.. picked.Where(p => !fits.Contains(p))]);
        }

        return selected with
        {
            Choosing = choosing with { RuleFor = kept.Count == 0 ? kept : null, Said = said },
            Picked = kept,
            Inspecting = null,
        };
    }

    // Whether a selector is still what choosing found it: the same, or the same with what it selects filled in since.
    private static bool Still(Selector now, Selector held) => Equals(now, held) || Selectors.SameButFilled(now, held);

    /// <summary>After the palette adds a node: choosing for its selector with no rule, if it has one, with the picks
    /// made before it was added kept where they are on that selector's shape. Otherwise as it was added.</summary>
    public static AppState Added(AppState before, AppState added, Registry registry) =>
        added.Selected is { } id && before.Graph.Find(id) is null && !ReferenceEquals(before, added)
            ? Start(added, registry, id, picked: before.Picked)
            : added;

    /// <summary>
    /// The node whose shape the picks are made on: the one the selector is of, as the graph's evaluation gave it
    /// (<see cref="Shown.SolidOf"/>), or, before that is known, the node its reference means. A shape that is no node's
    /// result (a function's input) has an id no node has, and a pick on it is refused. Null where there is none.
    /// </summary>
    public static NodeId? Source(AppState s, Choosing c)
    {
        if (s.Graph.Find(c.Node) is not { } place || Selectors.In(place.Node, c.Parameter) is not { } selector)
        {
            return null;
        }

        if (Shown.SolidOf(s, c.Node, selector) is { } given)
        {
            return given.Node;
        }

        return selector.Of switch
        {
            NodeReference r => Tree.Meant(s.Graph, c.Node, r.Node),
            PathReference path when References.Resolve(s.Graph, path) is { Left.Count: 0 } reached => reached.Target,
            _ => null,
        };
    }

    /// <summary>The shape the choice's picks are on, as the graph's evaluation gave it; else the one the view showed
    /// when they were made; null while neither is known.</summary>
    public static ModelShape? Part(AppState s, Choosing c) =>
        s.Graph.Find(c.Node) is { } place && Selectors.In(place.Node, c.Parameter) is { } selector ? Part(s, c.Node, selector) ?? c.On : c.On;

    private static ModelShape? Part(AppState s, NodeId node, Selector selector) => Shown.SolidOf(s, node, selector)?.Part;

    /// <summary>
    /// A click on the view while choosing: the edge or face clicked is added to the picks, or taken from them if it was
    /// picked already. A click on another shape, or on the wrong kind of element, is refused, and why is said beside the
    /// picks; a click on nothing changes nothing, so a stray click never loses a choice. Picks back to none, or back to
    /// those choosing began with, need no rule found: none is nothing chosen, and the first are the rule it began with.
    /// </summary>
    /// <param name="on">The shape the view showed the click on, where it is the choice's: what the rule is found on.</param>
    public static AppState Click(AppState s, ElementRef? element, ModelShape? on = null)
    {
        if (s.Choosing is not { } c || element is not { } e)
        {
            return s;
        }

        if (c.Finishing)
        {
            return Nudge(s); // the maker has left: the picks are what they were, until the choice has finished
        }

        if (Refusal(s, c, e) is { } why)
        {
            return s with { Choosing = c with { Said = why } };
        }

        var picked = new HashSet<ElementRef>(s.Picked);
        if (!picked.Remove(e))
        {
            picked.Add(e);
        }

        var clicked = s with { Picked = picked, Choosing = c with { Said = null, Fault = null, On = on ?? c.On } };
        return Known(clicked, picked);
    }

    /// <summary>A box drawn while choosing: what it holds of the right kind on the shape is added to the picks; if it
    /// holds nothing that can be, that is said.</summary>
    public static AppState Box(AppState s, IReadOnlySet<ElementRef> box, ModelShape? on = null)
    {
        if (s.Choosing is not { } c || box.Count == 0)
        {
            return s;
        }

        if (c.Finishing)
        {
            return Nudge(s);
        }

        var fits = box.Where(e => Refusal(s, c, e) is null).ToList();
        if (fits.Count == 0)
        {
            return s with { Choosing = c with { Said = Refusal(s, c, box.First()) } };
        }

        var picked = s.Picked.Concat(fits).ToHashSet();
        return Known(s with { Picked = picked, Choosing = c with { Said = null, Fault = null, On = on ?? c.On } }, picked);
    }

    // Picks whose rule needs no finding, written at once: none (nothing chosen), or those choosing began with (the rule
    // it began with, as it was).
    private static AppState Known(AppState s, IReadOnlySet<ElementRef> picked)
    {
        if (s.Choosing is not { } c)
        {
            return s;
        }

        if (picked.Count == 0)
        {
            return Rule(s, picked, null, null, []);
        }

        return c.Was is { Steps: { } rule } was && picked.SetEquals(c.Began) ? Rule(s, picked, rule, was.Expect, [rule]) : s;
    }

    /// <summary>
    /// The rule found for a set of picks written into the selector, with what it selects now (<paramref name="expect"/>:
    /// picks are made on the shape, so what they select is known) and the other rules they could be. Nothing changes if
    /// the picks have changed since (the rule is for picks no longer there). No picks is no rule: nothing chosen. Each
    /// change is the same undo step as the first, and one that brings the selector back to what it was before that step
    /// takes the step away: no step where nothing changed. Where Enter is waiting for it, choosing then ends.
    /// </summary>
    public static AppState Rule(AppState s, IReadOnlySet<ElementRef> picks, SelectorSteps? rule, Expectation? expect, IReadOnlyList<SelectorSteps> offered)
    {
        if (s.Choosing is not { } c || !ReferenceEquals(s.Picked, picks) || s.Graph.Find(c.Node) is not { } place ||
            Selectors.In(place.Node, c.Parameter) is not { } selector)
        {
            return s;
        }

        // In a function's body previewed with another call: what it selects is remembered from the reference case (D6),
        // so the store pays it from there, not from the shape picked on.
        expect = Remembers(s, c.Node) ? expect : null;
        // A suggestion's faces (an "of" step) are of the shape picked on, which is the selector's own.
        var bound = rule?.Bound(selector.Of);
        var changed = Equals(bound, selector.Steps) && (rule is null || Equals(expect, selector.Expect))
            ? s
            : Edited(s, c.Node, c.Parameter, Selectors.Make(selector.Selects, bound, selector.Of, expect));
        var edited = !ReferenceEquals(changed.Graph, s.Graph);
        var stepped = c.Changed || edited;
        if (edited && c.Changed)
        {
            // The choice's step already holds the graph as it was: this change is part of it.
            changed = changed with { History = s.History };
        }

        if (stepped && changed.History.Undo.Count > 0 && changed.History.Undo[^1].Graph is var before && Holds(before, c, changed.Graph))
        {
            // Back to what the step began with (a pick and then the same unpicked): the step goes, as nothing changed.
            changed = changed with { Graph = before, History = new History(changed.History.Undo.RemoveAt(changed.History.Undo.Count - 1), changed.History.Redo), Told = changed.History.Undo[^1].Told };
            stepped = false;
        }

        var after = changed with
        {
            Picked = picks,
            Choosing = c with { Changed = stepped, Rule = rule, RuleFor = picks, Offered = offered, Said = c.Said },
        };
        return c.Finishing ? Finished(after, c, null) : after;
    }

    // A finishing choice's end: the rule now in is what is kept, choosing ends, what was said of the keeping is said, and
    // what the maker did to leave is done.
    private static AppState Finished(AppState after, Choosing c, ChoiceKept? kept)
    {
        var ended = Ended(after);
        if (kept is not null)
        {
            ended = ended with { Told = (ended.Told ?? new Told()) with { Kept = kept } };
        }

        return c.Then is { Run: { } run } ? run(ended) : ended;
    }

    private static AppState Ended(AppState s) => s with { Choosing = null, Picked = None };

    // Whether two graphs are the same but for the choosing node's selector, which is the same too: the choice changed
    // nothing between them.
    private static bool Holds(Graph before, Choosing c, Graph now) =>
        before.Find(c.Node) is { } was && now.Find(c.Node) is { } then && Equals(Selectors.In(was.Node, c.Parameter), Selectors.In(then.Node, c.Parameter)) &&
        was.Node.Operation == then.Node.Operation && SameArguments(was.Node, then.Node) && OnlyNode(before, now, c.Node);

    private static bool SameArguments(Node a, Node b) =>
        a.Arguments.Count == b.Arguments.Count &&
        a.Arguments.All(pair => b.Arguments.TryGetValue(pair.Key, out var other) && (ReferenceEquals(pair.Value, other) || Equals(pair.Value, other)));

    // Whether two graphs differ at most in one node's own inputs: every other node, function, table and setting the very
    // same. An edit keeps what it doesn't change by reference (Graph.Replace), so this is exact, and cheap.
    private static bool OnlyNode(Graph a, Graph b, NodeId id) =>
        Equals(a.Settings, b.Settings) && (ReferenceEquals(a.Tables, b.Tables) || a.Tables.SequenceEqual(b.Tables)) &&
        a.Functions.Count == b.Functions.Count &&
        a.Functions.Zip(b.Functions).All(p => ReferenceEquals(p.First, p.Second) || (Equals(p.First with { Body = p.Second.Body }, p.Second) && OnlyNode(p.First.Body, p.Second.Body, id))) &&
        OnlyNode(a.Nodes, b.Nodes, id);

    private static bool OnlyNode(IReadOnlyList<Node> a, IReadOnlyList<Node> b, NodeId id) =>
        a.Count == b.Count && a.Zip(b).All(p => ReferenceEquals(p.First, p.Second) ||
            (p.First.Id == p.Second.Id && (p.First.Id == id || Equals(p.First with { Blocks = p.Second.Blocks }, p.Second)) &&
             p.First.Blocks.Count == p.Second.Blocks.Count &&
             p.First.Blocks.Zip(p.Second.Blocks).All(q => ReferenceEquals(q.First, q.Second) || (q.First.Name == q.Second.Name && OnlyNode(q.First.Nodes, q.Second.Nodes, id)))));

    // The selector written as an edit: the choice's own, made out of choosing, so the edit is no other's to keep the
    // picks before (KeptFirst); Rule puts choosing back.
    private static AppState Edited(AppState s, NodeId node, string? parameter, Selector selector) =>
        Commands.Edit(s with { Choosing = null }, s.Graph.Replace(Selectors.With(s.Graph[node], parameter, selector)!));

    /// <summary>
    /// Finding the rule for the picks failed, unexpectedly (a fault in Swarf): the bar says so, with what went wrong, and
    /// the picks are kept by number, which warns, so the maker can still finish, or cancel. While the choice finishes,
    /// they are kept so and it ends, the message after the edit saying why (<see cref="KeepAsPicked"/>). Nothing
    /// changes if the picks have changed since.
    /// </summary>
    public static AppState Failed(AppState s, IReadOnlySet<ElementRef> picks, string fault)
    {
        if (s.Choosing is not { } c || !ReferenceEquals(s.Picked, picks))
        {
            return s;
        }

        if (c.Finishing)
        {
            return Kept(s, fault);
        }

        var numbered = Numbered(picks);
        var kept = Rule(s, picks, numbered, null, [numbered]);
        return kept.Choosing is { } now ? kept with { Choosing = now with { Fault = fault } } : kept;
    }

    private static SelectorSteps Numbered(IReadOnlySet<ElementRef> picks) => SelectorSteps.Numbered(picks.Select(p => p.Index).Order());

    /// <summary>Whether a rule for the picks is still being found: the one shown is for picks made before.</summary>
    public static bool Pending(AppState s) => s.Choosing is { } c && !ReferenceEquals(c.RuleFor, s.Picked);

    /// <summary>Whether the maker has left a choice whose rule is still being found, so that it is finishing: nothing but
    /// its two ways out, and its rule arriving, changes anything until it has (the store holds the rest back).</summary>
    public static bool Finishing(AppState s) => s.Choosing is { Finishing: true };

    /// <summary>
    /// Finishing (Enter, Done): the rule shown is kept, and the view shows the node's result again. While the rule for
    /// the latest picks is still being found, the choice finishes first (<see cref="Leaving"/>), with no second press:
    /// what is kept is always the rule shown.
    /// </summary>
    public static AppState Finish(AppState s) => s.Choosing is null ? s : Leaving(s, null, null) ?? Ended(s);

    /// <summary>Leaves choosing: what doing something else does (M). The rule shown is kept; one still being found, once
    /// it is (<see cref="Leaving"/>).</summary>
    public static AppState Leave(AppState s) => s.Choosing is null ? s : Leaving(s, null, null) ?? Ended(s);

    /// <summary>
    /// What a way of leaving choosing that isn't an edit (Enter, selecting another node, another choice, sketch mode)
    /// does while the rule for the picks is still being found: the choice finishes first (<see cref="Choosing.Finishing"/>),
    /// remembering what the maker did, to be done once it has (<paramref name="then"/>, said in the bar in
    /// <paramref name="words"/>; or, with no command, what to do again then). While it
    /// finishes, any such way only has the bar's line said again (<see cref="Nudge"/>). Null where nothing needs to
    /// wait: not choosing, or the rule in, so the caller ends choosing at once, keeping the rule shown.
    /// </summary>
    public static AppState? Leaving(AppState s, string? words, Func<AppState, AppState>? then)
    {
        if (s.Choosing is not { } c)
        {
            return null;
        }

        if (c.Finishing)
        {
            return Nudge(s);
        }

        return Pending(s)
            ? s with { Choosing = c with { Finishing = true, Then = words is null ? null : new Intention(words, then), Said = null } }
            : null;
    }

    /// <summary>
    /// The bar's line said again, plainly, for something the maker did that waits on the choice: while it finishes,
    /// anything but its two ways out; while its rule is being found, undo and redo. Nothing else changes, so a click is
    /// never swallowed without a word.
    /// </summary>
    public static AppState Nudge(AppState s)
    {
        if (s.Choosing is not { } c)
        {
            return s;
        }

        var what = Plural(c.Selects);
        var line = c.Finishing
            ? $"Finishing: the rule for the {what} picked is still being found, and nothing else can be done until it is. Keep them as picked ({Keys.Keep}) or cancel ({Keys.Cancel}) to go on now."
            : $"The rule for the {what} picked is still being found: undo and redo wait until it is in. Keep them as picked ({Keys.Keep}) or cancel ({Keys.Cancel}) to go on now.";
        return s with { Choosing = c with { Said = line } };
    }

    /// <summary>The keys the bar names for its two ways out of a choice whose rule is being found.</summary>
    public static class Keys
    {
        /// <summary>Keep as picked.</summary>
        public const string Keep = "K";

        /// <summary>Cancel.</summary>
        public const string Cancel = "Esc";
    }

    /// <summary>
    /// Keep as picked: the picks whose rule is still being found are kept by number, as one ordinary edit, the choice's
    /// own step (as a failed search keeps them), with what they select owed and remembered as any selector's is, so a
    /// later change to the model is loud in the usual way (the node warns that they are kept by number). Choosing ends,
    /// the message after the edit says so once with how to get a rule later, and what the maker did to leave, if
    /// anything, is done. A rule arriving afterwards changes nothing. Nothing changes where no rule is being found.
    /// </summary>
    public static AppState KeepAsPicked(AppState s) => Kept(s, null);

    private static AppState Kept(AppState s, string? fault)
    {
        if (s.Choosing is not { } c || !Pending(s))
        {
            return s;
        }

        var picks = s.Picked;
        var numbered = Numbered(picks);
        var name = Telling.Name(s.Graph, c.Node);
        var kept = Rule(s with { Choosing = c with { Finishing = false } }, picks, numbered, null, [numbered]);
        return Finished(kept, c, new ChoiceKept(c.Node, name, c.Selects, picks.Count, fault));
    }

    /// <summary>
    /// What an edit leaves of choosing: an edit of the same node's other inputs (its radius, typed beside the picks)
    /// leaves it on, the picks kept, as a step of its own, after which the choice's next change is a step again;
    /// anything else ends it, keeping the rule in (an edit that arrives while a rule is being found has kept the picks
    /// by number first: <see cref="KeptFirst"/>).
    /// </summary>
    public static Choosing? AfterEdit(AppState s, Graph graph) =>
        s.Choosing is { } c && OthersOnly(s, c, graph) ? c with { Changed = false } : null;

    // Whether an edit changes only the choosing node's other inputs: its operation and the selector the same.
    private static bool OthersOnly(AppState s, Choosing c, Graph graph) =>
        s.Graph.Find(c.Node) is { } was && graph.Find(c.Node) is { } now && was.Node.Operation == now.Node.Operation &&
        Equals(Selectors.In(was.Node, c.Parameter), Selectors.In(now.Node, c.Parameter)) && OnlyNode(s.Graph, graph, c.Node);

    /// <summary>
    /// An edit that arrives while the rule for the picks is still being found, other than one of the same node's other
    /// inputs (another node changed, the node deleted, an assistant's or a file's change): the picks are kept by number
    /// first, as an edit of their own (<see cref="KeepAsPicked"/>), and the edit is then made on top, its graph given the
    /// kept selector where it left that selector as it was. So the graph holds, at each step, what the bar showed, and
    /// nothing the maker picked waits to be written later. Null where there is nothing to keep first.
    /// </summary>
    public static (AppState Kept, Graph Graph)? KeptFirst(AppState s, Graph graph)
    {
        if (s.Choosing is not { } c || !Pending(s) || OthersOnly(s, c, graph))
        {
            return null;
        }

        var kept = KeepAsPicked(s);
        if (kept.Choosing is not null)
        {
            return null;
        }

        // The edit's graph was made from the one before the picks were kept: it is given what was kept, unless it changed
        // that selector itself (then it is the edit's), or deleted the node.
        return !ReferenceEquals(kept.Graph, s.Graph) && s.Graph.Find(c.Node) is { } was && kept.Graph.Find(c.Node) is { } numbered &&
               graph.Find(c.Node) is { } there && Equals(Selectors.In(there.Node, c.Parameter), Selectors.In(was.Node, c.Parameter)) &&
               Selectors.In(numbered.Node, c.Parameter) is { } selector
            ? (kept, graph.Replace(Selectors.With(there.Node, c.Parameter, selector)!))
            : (kept, graph);
    }

    /// <summary>
    /// The rule found for a set of picks, arrived: written into the choice under way if these are still its picks
    /// (<see cref="Rule"/>, or <see cref="Failed"/> where the search failed). For any other picks it is nothing: a choice
    /// that has ended has nothing more to come.
    /// </summary>
    public static AppState Arrived(AppState s, IReadOnlySet<ElementRef> picks, Found found) =>
        found.Fault is { } fault ? Failed(s, picks, fault) : Rule(s, picks, found.Rule, found.Expect, found.Offered);

    /// <summary>
    /// Escape, or Cancel: leaves choosing with the selector as choosing found it (<see cref="Choosing.Was"/>), always,
    /// finishing or not; what the maker did to leave is not done. Where the choice's step is the last and began with that
    /// selector, it is taken back as undo takes it back, so redo brings back the rule last shown (never picks whose rule
    /// was still being found, which were never kept): Esc is a reflex, and a reflex can be taken back. Otherwise (an edit
    /// of the node's other inputs came between, its radius typed, and the steps of the choice before and after it stay in
    /// the history) the selector is put back by an edit of its own, which undo takes back, to the rule last shown, and
    /// redo makes again; what was typed stays. Nothing comes later: a rule still being found is for a choice that has
    /// ended, and changes nothing and says nothing when it arrives.
    /// </summary>
    public static AppState Cancel(AppState s)
    {
        if (s.Choosing is not { } c)
        {
            return s;
        }

        var left = s with { Choosing = null, Picked = None };
        if (c.Was is not { } was || s.Graph.Find(c.Node) is not { } place || Selectors.In(place.Node, c.Parameter) is not { } now || Still(now, was))
        {
            return left;
        }

        if (c.Changed && s.CanUndo && s.History.Undo[^1] is var before && before.Graph.Find(c.Node) is { } then &&
            Selectors.In(then.Node, c.Parameter) is { } held && Still(held, was))
        {
            return left with
            {
                Graph = before.Graph,
                History = new History(s.History.Undo.RemoveAt(s.History.Undo.Count - 1), s.History.Redo.Push(new Step(s.Graph, s.Told))),
                Told = before.Told,
            };
        }

        // Out of choosing first, so the edit is no choice's (Commands.Edit would keep picks still being found first).
        return Commands.Edit(left, s.Graph.Replace(Selectors.With(place.Node, c.Parameter, was)!));
    }

    /// <summary>Whether what a node's selector selects is remembered from the shape it is picked on: everywhere but a
    /// function's body previewed with another call than its reference case, where it is the reference case's (D6).</summary>
    public static bool Remembers(AppState s, NodeId node) =>
        Tree.FunctionOf(s.Graph, node) is not { } function || Tree.PreviewsReference(s.Graph, function.Id, s.Editing, s.PreviewWith);

    /// <summary>Where a choice's rule is remembered from another case than the one shown (D6), the words that say so,
    /// as the inspector's Remember says it; null where it is remembered from what is shown.</summary>
    public static string? RememberedFrom(AppState s, Choosing c) =>
        Remembers(s, c.Node) || Tree.FunctionOf(s.Graph, c.Node) is not { } function
            ? null
            : $"What the rule selects is remembered {Lower(Selectors.ReferenceCase(s.Graph, function))}, the function's reference case, whichever call is previewed.";

    /// <summary>
    /// What the maker is asked to do, in a line, in the operation's own words (<see cref="Parameter.Picking"/>, else its
    /// <see cref="Parameter.Verb"/>): "Click the edges to round." Shift is never needed: each click adds or takes away.
    /// </summary>
    public static string Prompt(Graph graph, Registry registry, Choosing c)
    {
        var what = Plural(c.Selects);
        var parameter = c.Parameter is { } name && graph.Find(c.Node) is { } place ? Commands.OperationOf(graph, registry, place.Node.Operation)?.Parameter(name) : null;
        var why = parameter switch
        {
            { Picking: { } picking } => picking,
            { Verb: { } verb } => $"to {verb}",
            null => "to select",
            _ => $"for {parameter.DisplayName}",
        };
        return $"Click the {what} {why}.";
    }

    /// <summary>"edges" or "faces".</summary>
    public static string Plural(Selects selects) => selects == Selects.Edges ? "edges" : "faces";

    private static ElementKind KindOf(Selects selects) => selects == Selects.Edges ? ElementKind.Edge : ElementKind.Face;

    // A node as messages name it: its name, or its place.
    private static string Name(Graph graph, NodeId id) => graph.Find(id)?.Node.Name ?? Tree.Label(graph, id);

    private static string One(ElementKind kind) => kind switch
    {
        ElementKind.Edge => "an edge",
        ElementKind.Face => "a face",
        _ => "a corner",
    };

    private static string Noun(ElementKind kind, int count) => (kind, count == 1) switch
    {
        (ElementKind.Edge, true) => "edge",
        (ElementKind.Edge, false) => "edges",
        (ElementKind.Face, true) => "face",
        (ElementKind.Face, false) => "faces",
        (_, true) => "corner",
        _ => "corners",
    };

    // Picks made before the node was added that can't be its picks, named with why: the rest are kept, never all let go
    // for one that doesn't fit.
    private static string? LeftOut(AppState s, Choosing c, IReadOnlyList<ElementRef> refused)
    {
        if (refused.Count == 0)
        {
            return null;
        }

        var name = Name(s.Graph, c.Node);
        var what = Plural(c.Selects);
        var source = Source(s, c);
        var parts = new List<string>();
        foreach (var kind in refused.Where(r => r.Kind != KindOf(c.Selects)).GroupBy(r => r.Kind).OrderBy(g => g.Key))
        {
            parts.Add($"{kind.Count()} {Noun(kind.Key, kind.Count())}, as {name} takes {what}");
        }

        foreach (var item in refused.Where(r => r.Kind == KindOf(c.Selects)).GroupBy(r => r.Item).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var on = s.Graph.Find(new NodeId(item.Key)) is not null ? Name(s.Graph, new NodeId(item.Key)) : "another shape";
            var of = source is { } id ? $"{name}'s {what} are of {Name(s.Graph, id)}" : $"{name}'s {what} have no shape yet";
            parts.Add($"{item.Count()} {Noun(KindOf(c.Selects), item.Count())} on {on}, as {of}");
        }

        return $"Left out of what was picked before: {string.Join("; ", parts)}.";
    }

    /// <summary>Why a click can't be one of the picks, in the maker's words; null if it can.</summary>
    private static string? Refusal(AppState s, Choosing c, ElementRef e)
    {
        var name = Name(s.Graph, c.Node);
        var what = Plural(c.Selects);
        if (e.Kind != KindOf(c.Selects))
        {
            return $"{Capital(name)} takes {what}: click {One(KindOf(c.Selects))}, not {One(e.Kind)}.";
        }

        if (Source(s, c) is not { } source)
        {
            return $"{Capital(name)}'s {what} have no shape to be of yet, so there is nothing to pick on.";
        }

        if (s.Graph.Find(source) is null)
        {
            return $"{Capital(name)}'s {what} are of a shape it was given, which is no one node's result, so it can't be picked on. Choose a rule in the inspector instead.";
        }

        if (e.Item != source.Value)
        {
            var on = s.Graph.Find(new NodeId(e.Item)) is not null ? Name(s.Graph, new NodeId(e.Item)) : "another shape";
            return $"That {(e.Kind == ElementKind.Edge ? "edge" : "face")} is on {on}; {name}'s {what} are of {Name(s.Graph, source)}. Click one of {Name(s.Graph, source)}'s {what}.";
        }

        return null;
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static string Lower(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];
}
