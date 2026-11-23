using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Tests;

/// <summary>What the export sweeps share (linked here from the core's tests), and one more measure: two of the graph's
/// own values compared as the sweep compares a value with what the code gave.</summary>
internal static partial class ExportSweep
{
    /// <summary>Whether two values of the graph's are the same, measured as <see cref="Same(Value?, object?, out string, IReadOnlySet{string}?)"/>
    /// measures one (a solid by its volume, faces and box; a group by its named values); a failure by its code; what is off
    /// by what it hands on. Why not, where they differ.</summary>
    public static bool SameValue(Value? a, Value? b, out string why)
    {
        (a, b) = (OffValue.Shown(a), OffValue.Shown(b));
        if (a is ErrorValue || b is ErrorValue)
        {
            why = $"{a?.Summary ?? "nothing"} against {b?.Summary ?? "nothing"}";
            return a is ErrorValue e && b is ErrorValue f && e.Code == f.Code;
        }

        if (a is null || b is null)
        {
            why = $"{a?.Summary ?? "nothing"} against {b?.Summary ?? "nothing"}";
            return a is null && b is null;
        }

        var p = Measure(a);
        var q = Measure(b);
        why = $"{string.Join(' ', p)}; against {string.Join(' ', q)}";
        return p.Count == q.Count && p.Zip(q).All(m => m.First is double u && m.Second is double v ? Close(u, v) : Equals(m.First, m.Second));
    }
}
