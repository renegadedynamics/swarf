using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Assist;

/// <summary>
/// A workspace whose selection follows the assistant's edits while it works, so the maker watches the model being built
/// (owner, 16 November 2026): after each edit, the node it changed is selected, and the view shows its result. When the
/// assistant has finished, <see cref="Finish"/> chooses where to leave the selection. If the maker selects something
/// themselves meanwhile, following stops and their choice is left alone.
/// </summary>
public sealed class FollowingWorkspace(IWorkspace inner) : IWorkspace
{
    private readonly NodeId? _original = inner.State.Selected;
    private readonly List<NodeId> _changed = [];
    private NodeId? _lastSet = inner.State.Selected;
    private bool _takenOver;

    public Registry Registry => inner.Registry;

    public AppState State => inner.State;

    public IPreferences? Makers => inner.Makers;

    public string? Folder => inner.Folder;

    public bool Afresh => inner.Afresh;

    public event Action<string>? Noticed
    {
        add => inner.Noticed += value;
        remove => inner.Noticed -= value;
    }

    // The selection is set in the same command as the edit: one state change, and nothing extra to undo (the selection
    // isn't part of the history).
    public void Apply(Func<AppState, AppState> command) => inner.Apply(s => Follow(s, command(s)));

    public Task Settle(CancellationToken cancellationToken = default) => inner.Settle(cancellationToken);

    /// <summary>
    /// Leaves the selection where the maker would expect it, once the assistant has finished. If every node it changed is
    /// above the node the maker had selected, the maker goes back to that node: their place in the graph. Otherwise the
    /// changed node furthest down the graph is selected, which is usually the finished result. With no change, or if the
    /// maker took over, the selection stays as it is.
    /// </summary>
    public void Finish() => inner.Apply(s => _takenOver ? s : Commands.Select(s, Final(s, _original, _changed)));

    private AppState Follow(AppState before, AppState after)
    {
        // A selection that isn't the one this last set is the maker's: from then on, leave it alone.
        _takenOver |= before.Selected != _lastSet;
        if (_takenOver)
        {
            return after;
        }

        var changed = Changed(before, after);
        _changed.AddRange(changed);
        var next = changed.Count > 0 ? Commands.Select(after, changed[^1]) : after;
        _lastSet = next.Selected;
        return next;
    }

    /// <summary>The nodes a command added or changed, in reading order (a block's node before the nodes inside it, so the
    /// last is the most specific).</summary>
    internal static IReadOnlyList<NodeId> Changed(AppState before, AppState after)
    {
        // The first of an id held twice (no file can hold one, but a graph built in code can; every edit of it is refused,
        // saying so, and this runs after each command, refused or not), never a throw.
        var was = new Dictionary<NodeId, Node>();
        foreach (var r in Tree.Flat(before))
        {
            was.TryAdd(r.Id, r);
        }

        // Nodes are immutable: a node left alone is the same object after an edit.
        return [.. Tree.Flat(after).Where(r => !was.TryGetValue(r.Id, out var old) || !ReferenceEquals(old, r)).Select(r => r.Id)];
    }

    /// <summary>Where the selection ends up (see <see cref="Finish"/>).</summary>
    internal static NodeId? Final(AppState s, NodeId? original, IReadOnlyCollection<NodeId> changed)
    {
        var flat = Tree.Flat(s).Select(r => r.Id).ToList();
        var furthest = changed.Select(id => flat.IndexOf(id)).DefaultIfEmpty(-1).Max();
        var at = original is { } o ? flat.IndexOf(o) : -1;
        return furthest < 0 || (at >= 0 && furthest < at) ? (at >= 0 ? original : s.Selected) : flat[furthest];
    }
}
