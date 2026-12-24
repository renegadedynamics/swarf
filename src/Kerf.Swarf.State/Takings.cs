using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// What each node remembers of what its own rule took (<see cref="Node.Taken"/>: where a curve of picked edges starts, which of
/// several meetings a point is at), kept true by one pass over every edit, as <see cref="Cases"/> keeps where a selector's
/// memory lives. A node whose rule takes something is given a memory, which is then owed and paid as any selector's is. One
/// whose own inputs the maker chose anew (<see cref="Operation.Takes"/>: another edge, the switch that runs it the other way) is
/// given a new one, as a selector with another rule is another selector: what it takes now is what was just chosen. Any other
/// edit leaves it as it is, and it is then that it warns. Where only some of its inputs answer that warning
/// (<see cref="Operation.Answers"/>), choosing another anew while it warns leaves it as it is too.
/// <para>
/// A Joint frame's memory follows its part (<see cref="Followed"/>): the edit after one that was worked out with nothing to say of the frame
/// takes its places as they then were, and the edit after one that was warned of writes the warning down beside the places before it: one of
/// the frame's own, or one of what it is picked by, which is measured from when that was picked and could go quiet by itself. It is
/// done inside the edit, from what the graph before it gave, so it is in that edit's undo step and nothing waits. Where the graph before gave
/// nothing yet (an edit made before the last was worked out, a suppressed part, an error), what is remembered stays as it was, and the next
/// comparison is over all the edits since.
/// </para>
/// </summary>
public static class Takings
{
    /// <summary>The graph an edit made of <paramref name="before"/>, with what each node remembers of its rule there and
    /// true. The same graph where nothing needs it.</summary>
    /// <param name="before">The graph before the edit; null for one opened or built.</param>
    /// <param name="after">The graph after it.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="gave">What each selector gave in the graph before; null where that isn't known.</param>
    public static Graph Kept(Graph? before, Graph after, Registry registry, Func<SelectorPlace, Value?>? gave = null)
    {
        var changed = new List<Node>();
        foreach (var held in after.EveryNode())
        {
            var node = before is null || held.Taken is null || registry.Find(held.Operation) is not { Answers: not null } ? held : Following(before, after, held, gave);
            if (registry.Find(node.Operation) is not { Takes: { Count: > 0 } takes } operation)
            {
                continue;
            }

            if (node.Taken is null)
            {
                changed.Add(node with { Taken = Selector.OfPlaces() });
                continue;
            }

            if (before?.Find(node.Id) is { Node: var was } && !ReferenceEquals(was.Arguments, node.Arguments) &&
                     (operation.Answers is { } answers && InDoubt(node, gave) ? answers : takes).Any(name => Chosen(before, after, node.Id, was.Arguments.GetValueOrDefault(name), node.Arguments.GetValueOrDefault(name), operation.Parameter(name) is { Default: not null } or { Optional: true })))
            {
                changed.Add(node with { Taken = Selector.OfPlaces() });
            }
            else if (!ReferenceEquals(node, held))
            {
                changed.Add(node);
            }
        }

        return changed.Count == 0 ? after : after.ReplaceAll(changed);
    }

    /// <summary>
    /// A graph whose frames and selectors remember what they would after an edit: for a copy to be pasted later, whose part may be changed first.
    /// </summary>
    public static Graph Followed(AppState s, Registry registry)
    {
        var gave = Gave(s);
        var changed = s.Graph.EveryNode().Where(n => n.Taken is not null && registry.Find(n.Operation) is { Answers: not null }).Select(n => (Was: n, Now: Following(s.Graph, s.Graph, n, gave)))
            .Where(n => !ReferenceEquals(n.Was, n.Now)).Select(n => n.Now).ToList();
        return Followings.Kept(s, changed.Count == 0 ? s.Graph : s.Graph.ReplaceAll(changed), gave, out _);
    }

    /// <summary>What each selector gave in the graph a state shows, where its results are that graph's.</summary>
    public static Func<SelectorPlace, Value?>? Gave(AppState s) => ReferenceEquals(s.ResultsOf, s.Graph) ? at => s.Selections.GetValueOrDefault(at) : null;

    // A node with what it remembers brought up to the graph before the edit. One the edit itself gave a memory (Remember) keeps that. A copy
    // put in by the edit is given its original's; where that is gone, only the part being as it was can vouch for it. One whose part was put in
    // with it, and all that is made from, keeps what it had: nothing done to the original since was done to that.
    private static Node Following(Graph before, Graph after, Node node, Func<SelectorPlace, Value?>? gave)
    {
        var taken = node.Taken!;
        if (before.Find(node.Id) is { Node: var was })
        {
            return was.Taken is not null && ReferenceEquals(was.Taken.Owed, taken.Owed) ? With(node, Following(was.Id, taken, gave, Picked(was, node))) : node;
        }

        if (taken.Expect?.Framed is not { } held || PutInWithItsPart(before, after, Apart.Uses(node.Arguments.Values)))
        {
            return node;
        }

        return before.EveryNode().FirstOrDefault(n => n.Taken is { Expect: not null } t && ReferenceEquals(t.Owed, taken.Owed)) is { } original
            ? With(node, taken.Paid(Following(original.Id, original.Taken!, gave, false).Expect!))
            : With(node, taken.Paid(taken.Expect with { Framed = FrameMemory.Pasted(held) }));
    }

    private static Node With(Node node, Selector taken) => Equals(node.Taken, taken) ? node : node with { Taken = taken };

    // The input a frame is picked by.
    private const string Pick = "pick";

    // Whether the edit remembered its pick anew, or picked again: that answers what was said of the pick before it.
    private static bool Picked(Node was, Node now) => was.Arguments.GetValueOrDefault(Pick) is Selector a && now.Arguments.GetValueOrDefault(Pick) is Selector b &&
        !(Equals(a.Expect, b.Expect) && Equals(a.Cases, b.Cases));

    // Whether what a node put in by an edit uses was all put in with it.
    internal static bool PutInWithItsPart(Graph before, Graph after, IEnumerable<NodeId> uses)
    {
        var seen = new HashSet<NodeId>();
        var next = new Stack<NodeId>(uses);
        while (next.TryPop(out var id))
        {
            if (!seen.Add(id))
            {
                continue;
            }

            if (before.Find(id) is not null || after.Find(id) is not { Node: var used })
            {
                return false;
            }

            foreach (var inside in Tree.Flatten([used]))
            {
                if (before.Function(inside.Operation) is not null)
                {
                    return false;
                }

                foreach (var of in Apart.Uses(inside.Arguments.Values))
                {
                    next.Push(of);
                }
            }
        }

        return seen.Count > 0;
    }

    private static Selector Following(NodeId node, Selector taken, Func<SelectorPlace, Value?>? gave, bool picked)
    {
        string? OfPick(string? way) => picked ? null : gave?.Invoke(new SelectorPlace(node, Pick) { Way = way })?.Warnings.FirstOrDefault(w => w.Code == BuiltIn.SelectionChanged)?.Carrying.Message;
        Expectation? Next(Expectation? then, string? way) => then?.Framed is { } was && Now(gave, node, way) is { } now && FrameMemory.Followed(was, now, OfPick(way)) is var held && !ReferenceEquals(held, was)
            ? then with { Framed = held } : then;
        var expect = Next(taken.Expect, null);
        var next = ReferenceEquals(expect, taken.Expect) ? taken : taken.Paid(expect!);
        var cases = taken.Cases.Entries.Select(e => (e.Key, Was: e.Value, Now: Next(e.Value.Expect, e.Key)!)).Where(e => !ReferenceEquals(e.Now, e.Was.Expect))
            .Select(e => new KeyValuePair<string, CaseEntry>(e.Key, e.Was with { Expect = e.Now })).ToList();
        return cases.Count == 0 ? next : next.Moved(next.Expect, next.Cases.WithMany(cases));
    }

    private static FrameMemory.Held? Now(Func<SelectorPlace, Value?>? gave, NodeId node, string? way) =>
        (gave?.Invoke(new SelectorPlace(node, SelectorPlace.Taken) { Way = way }) as SelectionValue)?.Now?.Framed;

    // Whether what a node remembers has something said of it that isn't answered, or it isn't known yet that it hasn't.
    private static bool InDoubt(Node node, Func<SelectorPlace, Value?>? gave) =>
        node.Taken is { } taken && taken.Cases.Entries.Select(e => (Way: (string?)e.Key, e.Value.Expect)).Append((null, taken.Expect!)).Any(e => e.Expect?.Framed is { } held && (held.Doubt is not null || Now(gave, node.Id, e.Way) is null));

    // Whether an input was chosen anew, and not only followed to where the edit moved what it uses: a rename, a step taking
    // its source's place, an input made of it, or its source deleted leave it the input it was.
    private static bool Chosen(Graph before, Graph after, NodeId node, Argument? was, Argument? now, bool defaults) => (was, now) switch
    {
        _ when Equals(was, now) => false,
        (_, Missing) => false,
        // Left with nothing, as deleting what it used leaves it: nothing is chosen until it is given something. Where the
        // input has a default, or may be left out, taking it away chooses that.
        (_, null) => defaults,
        // The same selector followed, or one that only remembers its selection anew: its edges are those it had.
        (Selector a, Selector b) => !ReferenceEquals(a.Owed, b.Owed) && !Selectors.SameButRemembered(b, a),
        // Written another way: another choice where it reaches something else, that was there before, and what it reached is
        // still there; else a rename, or a move, has only been followed.
        (NodeReference or PathReference, NodeReference or PathReference) when (References.Resolve(before, was), References.Resolve(after, now)) is ({ } a, { } b) =>
            (a.Target != b.Target || !a.Left.SequenceEqual(b.Left)) && before.Find(b.Target) is not null && after.Find(a.Target) is not null,
        (Input a, Input b) => Has(before, node, b) && Has(after, node, a),
        (NodeReference or PathReference or Input, NodeReference or PathReference or Input) => false,
        _ => true,
    };

    private static bool Has(Graph graph, NodeId node, Input input) => Tree.FunctionOf(graph, node)?.Inputs.Any(i => i.Name == input.Name) == true;
}
