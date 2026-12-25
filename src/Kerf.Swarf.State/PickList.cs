using System.Collections;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.State;

/// <summary>
/// Picks in the order they were made: a set, as <see cref="AppState.Picked"/> is, that also says which came first. A
/// placement's two faces are read in that order (the face of the part to move first, then the face it goes against),
/// which no set's own order may be trusted for.
/// </summary>
public sealed class PickList : IReadOnlySet<ElementRef>
{
    private readonly List<ElementRef> _order = [];
    private readonly HashSet<ElementRef> _set = [];

    /// <summary>The picks given, in their own order where they have one (another <see cref="PickList"/>).</summary>
    public PickList(IEnumerable<ElementRef> picks)
    {
        foreach (var pick in picks)
        {
            Add(pick);
        }
    }

    /// <summary>The rule these were picked by, where they were asked for by one (a whole smooth run, <see cref="SmoothRuns"/>): offered first among
    /// those that select exactly them. Null for picks made one by one.</summary>
    public SelectorSteps? Rule { get; init; }

    /// <summary>Adds a pick at the end; false where it is picked already.</summary>
    public bool Add(ElementRef pick)
    {
        if (!_set.Add(pick))
        {
            return false;
        }

        _order.Add(pick);
        return true;
    }

    /// <summary>Takes a pick away; false where it wasn't picked.</summary>
    public bool Remove(ElementRef pick) => _set.Remove(pick) && _order.Remove(pick);

    /// <summary>The picks of a set in the order they were made, where it knows it; otherwise null.</summary>
    public static IReadOnlyList<ElementRef>? Ordered(IReadOnlySet<ElementRef> picks) => picks is PickList list ? list._order : null;

    public int Count => _order.Count;

    public bool Contains(ElementRef item) => _set.Contains(item);

    public IEnumerator<ElementRef> GetEnumerator() => _order.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public bool IsProperSubsetOf(IEnumerable<ElementRef> other) => _set.IsProperSubsetOf(other);

    public bool IsProperSupersetOf(IEnumerable<ElementRef> other) => _set.IsProperSupersetOf(other);

    public bool IsSubsetOf(IEnumerable<ElementRef> other) => _set.IsSubsetOf(other);

    public bool IsSupersetOf(IEnumerable<ElementRef> other) => _set.IsSupersetOf(other);

    public bool Overlaps(IEnumerable<ElementRef> other) => _set.Overlaps(other);

    public bool SetEquals(IEnumerable<ElementRef> other) => _set.SetEquals(other);
}
