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
/// waiting. Where the graph before gave nothing yet (an edit made before the last was worked out, an error, a selection of nothing), what
/// is remembered stays as it was, and the next comparison is over all the edits since.
/// <para>
/// Which memories the edit itself gave (Remember, another rule) is told by the memory: one the graph before didn't hold is left alone. A
/// copy holds its original's, so it follows what that selected.
/// </para>
/// </summary>
public static class Followings
{
    /// <summary>The graph an edit made of <paramref name="before"/>, with what its selectors remember brought up to that. The same graph
    /// where nothing needs it.</summary>
    /// <param name="before">The graph before the edit.</param>
    /// <param name="after">The graph after it.</param>
    /// <param name="gave">What each selector gave in the graph before; null where that isn't known.</param>
    public static Graph Kept(Graph before, Graph after, Func<SelectorPlace, Value?>? gave)
    {
        if (gave is null)
        {
            return after;
        }

        // Each memory of the graph before, and what is to be remembered in its place, worked out once for it and its copies.
        var held = new Dictionary<Expectation, List<SelectorPlace>>(ReferenceEqualityComparer.Instance);
        foreach (var node in before.EveryNode())
        {
            foreach (var (path, selector) in SelectorPlace.In(node))
            {
                if (path == SelectorPlace.Taken)
                {
                    continue;
                }

                if (selector.Expect is { } expect)
                {
                    Hold(expect, new SelectorPlace(node.Id, path));
                }

                foreach (var (way, entry) in selector.Cases.Entries)
                {
                    Hold(entry.Expect, new SelectorPlace(node.Id, path, way));
                }
            }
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

        return changed.Count == 0 ? after : after.ReplaceAll(changed);

        void Hold(Expectation expect, SelectorPlace at) => (held.TryGetValue(expect, out var places) ? places : held[expect] = []).Add(at);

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
                next = gave(from) is SelectionValue { NoRule: false, Now: { } now } value
                    ? then.Followed(now, value.Warnings.FirstOrDefault(w => w.Code == BuiltIn.SelectionChanged)?.Carrying.Message) : then;
                followed[from] = next;
            }

            return next;
        }
    }

    /// <summary>
    /// A graph some nodes were just pasted into, with what their selectors remember true of the part as it is now. One whose original is
    /// still there holds what that does. Where it is gone, nothing says what the part has been through since, so unless the part was
    /// pasted with it, only its being just as it was can vouch for the selection (<see cref="Expectation.Pasted"/>).
    /// </summary>
    /// <param name="before">The graph before the paste.</param>
    /// <param name="after">The graph after it.</param>
    /// <param name="pasted">The nodes put in.</param>
    public static Graph Pasted(Graph before, Graph after, IEnumerable<NodeId> pasted)
    {
        var owed = new Dictionary<Owed, Selector>(ReferenceEqualityComparer.Instance);
        foreach (var (_, selector) in before.EveryNode().SelectMany(SelectorPlace.In))
        {
            owed.TryAdd(selector.Owed, selector);
        }

        var changed = new List<Node>();
        foreach (var node in pasted.Select(id => after[id]))
        {
            var now = node;
            foreach (var (path, selector) in SelectorPlace.In(node).Where(p => p.Path != SelectorPlace.Taken).ToList())
            {
                if (selector.Expect is null && selector.Cases.IsEmpty)
                {
                    continue;
                }

                if (owed.TryGetValue(selector.Owed, out var original))
                {
                    now = original.Expect is { } its && selector.Expect is not null ? SelectorPlace.With(now, path, s => s.Paid(its)) : now;
                }
                else if (!Takings.PutInWithItsPart(before, after, Apart.Uses([selector])))
                {
                    now = SelectorPlace.With(now, path, s => s.Moved(s.Expect?.Pasted(), s.Cases.WithMany(s.Cases.Entries.Select(e => new KeyValuePair<string, CaseEntry>(e.Key, e.Value with { Expect = e.Value.Expect.Pasted() })).ToList())));
                }
            }

            if (!ReferenceEquals(now, node))
            {
                changed.Add(now);
            }
        }

        return changed.Count == 0 ? after : after.ReplaceAll(changed);
    }
}
