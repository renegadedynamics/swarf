using System.Collections.Immutable;

namespace Kerf.Swarf.Core.Selection;

/// <summary>
/// What a selector inside a loop's or a function's body remembers for one instance of that body (C14, the owner's
/// decision of 3 December 2026): what it selected there, and whether it was remembered as that instance was made and
/// hasn't been looked at since (<see cref="AsMade"/>).
/// </summary>
public sealed record CaseEntry(Expectation Expect, bool AsMade = false);

/// <summary>
/// A selector's cases (C14): what it remembers for each instance of the block it is written in, by that instance's way
/// (<see cref="Graphs.Ways"/>). Immutable and built whole, so its hash is worked out once, and two selectors that keep
/// the same map (every change that keeps a selector keeps its map) compare in constant time: a loop of a thousand passes
/// is never compared entry by entry unless two different maps really meet. Ordered by way, a pass by its number, so the
/// file is stable and "the highest passes" means the same whatever the history.
/// </summary>
public sealed class CaseMap : IEquatable<CaseMap>
{
    /// <summary>The most cases one selector holds: an instance beyond it can't be checked, and says so
    /// (<c>swarf.selection-cases-full</c>), which travels.</summary>
    public const int Most = 8192;

    public static CaseMap Empty { get; } = new(ImmutableSortedDictionary.Create<string, CaseEntry>(WayOrder.Instance));

    private readonly ImmutableSortedDictionary<string, CaseEntry> _entries;
    private readonly int _hash;

    private CaseMap(ImmutableSortedDictionary<string, CaseEntry> entries)
    {
        _entries = entries;
        var hash = new HashCode();
        foreach (var (way, entry) in entries)
        {
            hash.Add(way, StringComparer.Ordinal);
            hash.Add(entry.AsMade);
            hash.Add(entry.Expect.Count);
        }

        _hash = hash.ToHashCode();
        Last = entries.IsEmpty ? null : entries.Keys.Last();
    }

    /// <summary>The last way it holds, in way order; null when empty. An instance after it, when the map is full, is one
    /// beyond the most a selector keeps.</summary>
    public string? Last { get; }

    public int Count => _entries.Count;

    public bool IsEmpty => _entries.IsEmpty;

    public IEnumerable<KeyValuePair<string, CaseEntry>> Entries => _entries;

    public IEnumerable<string> Ways => _entries.Keys;

    public CaseEntry? this[string way] => _entries.TryGetValue(way, out var entry) ? entry : null;

    public bool Has(string way) => _entries.ContainsKey(way);

    public CaseMap With(string way, CaseEntry entry) =>
        _entries.TryGetValue(way, out var was) && was.Equals(entry) ? this : new(_entries.SetItem(way, entry));

    /// <summary>This map with many entries set at once: one map built, not one per entry (a thousand passes paid
    /// together).</summary>
    public CaseMap WithMany(IEnumerable<KeyValuePair<string, CaseEntry>> entries)
    {
        var builder = _entries.ToBuilder();
        var changed = false;
        foreach (var (way, entry) in entries)
        {
            if (!builder.TryGetValue(way, out var was) || !was.Equals(entry))
            {
                builder[way] = entry;
                changed = true;
            }
        }

        return changed ? new(builder.ToImmutable()) : this;
    }

    /// <summary>This map without the entries a test picks; the same map if it picks none.</summary>
    public CaseMap Without(Func<string, bool> drop)
    {
        var gone = _entries.Keys.Where(drop).ToList();
        return gone.Count == 0 ? this : new(_entries.RemoveRange(gone));
    }

    /// <summary>This map with each way rewritten by <paramref name="map"/> (null drops it); where two come to one way,
    /// the first in order is kept. The same map if nothing changes.</summary>
    public CaseMap Rewritten(Func<string, string?> map)
    {
        var builder = ImmutableSortedDictionary.CreateBuilder<string, CaseEntry>(WayOrder.Instance);
        var changed = false;
        foreach (var (way, entry) in _entries)
        {
            var now = map(way);
            changed |= !string.Equals(now, way, StringComparison.Ordinal);
            if (now is not null && !builder.ContainsKey(now))
            {
                builder[now] = entry;
            }
        }

        return changed ? new(builder.ToImmutable()) : this;
    }

    /// <summary>A map of these entries.</summary>
    public static CaseMap Of(IEnumerable<KeyValuePair<string, CaseEntry>> entries) => Empty.WithMany(entries);

    public bool Equals(CaseMap? other) =>
        other is not null && (ReferenceEquals(this, other) ||
                              (_hash == other._hash && _entries.Count == other._entries.Count &&
                               _entries.Zip(other._entries).All(p => p.First.Key == p.Second.Key && p.First.Value.Equals(p.Second.Value))));

    public override bool Equals(object? obj) => Equals(obj as CaseMap);

    public override int GetHashCode() => _hash;

    public override string ToString() => $"{_entries.Count} case(s)";

    /// <summary>
    /// The order of ways: segment by segment, a loop's pass by its number (so <c>again#10</c> comes after
    /// <c>again#9</c>), anything else ordinally. Instances beyond <see cref="Most"/> are then always the last passes,
    /// whatever order they were remembered in.
    /// </summary>
    public sealed class WayOrder : IComparer<string?>
    {
        public static WayOrder Instance { get; } = new();

        public int Compare(string? x, string? y)
        {
            if (ReferenceEquals(x, y))
            {
                return 0;
            }

            if (x is null || y is null)
            {
                return x is null ? -1 : 1;
            }

            var (a, b) = (x.Split('/'), y.Split('/'));
            for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
            {
                var c = Segment(a[i], b[i]);
                if (c != 0)
                {
                    return c;
                }
            }

            return a.Length.CompareTo(b.Length);
        }

        private static int Segment(string a, string b)
        {
            var (ha, hb) = (a.IndexOf('#', StringComparison.Ordinal), b.IndexOf('#', StringComparison.Ordinal));
            if (ha >= 0 && hb >= 0 && string.CompareOrdinal(a, 0, b, 0, Math.Max(ha, hb)) == 0 && ha == hb &&
                int.TryParse(a.AsSpan(ha + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var pa) &&
                int.TryParse(b.AsSpan(hb + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var pb))
            {
                return pa.CompareTo(pb);
            }

            return string.CompareOrdinal(a, b);
        }
    }
}
