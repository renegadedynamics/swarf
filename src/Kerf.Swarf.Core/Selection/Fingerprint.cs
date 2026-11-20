using System.Globalization;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Selection;

/// <summary>
/// What a selector selected when it was made (C14): how many, of which geometry types, and roughly where and how big.
/// After an upstream change, a large difference is a warning on the node (loud, not wrong); the user accepts the new
/// selection or fixes the selector. Stored as short text in the selector's arguments, so it travels with the file:
/// <c>n=4;t=Line;c=0,0,5;s=30,20,0</c>. A selection of one flat face also remembers its frame (D10 of
/// docs/format-4.md): the frame's X and normal, <c>fx=1,0,0;fn=0,0,1</c>, so a plane or a sketch on it that turns because
/// the model changed warns.
/// </summary>
public sealed record Fingerprint(int Count, string Types, double[] Centre, double[] Size)
{
    /// <summary>The frame's X, for a selection of one flat face; null otherwise.</summary>
    public double[]? FrameX { get; init; }

    /// <summary>The frame's normal, beside <see cref="FrameX"/>.</summary>
    public double[]? FrameNormal { get; init; }

    /// <summary>The fingerprint of a selection.</summary>
    public static Fingerprint Of<T>(ShapeList<T> selection) where T : IShape
    {
        var types = selection.Select(s => TypeOf(s.AsShape())).Distinct().Order(StringComparer.Ordinal);
        double[] min = [double.MaxValue, double.MaxValue, double.MaxValue], max = [double.MinValue, double.MinValue, double.MinValue];
        foreach (var s in selection)
        {
            var b = s.Bounds();
            (min[0], min[1], min[2]) = (Math.Min(min[0], b.Min.X), Math.Min(min[1], b.Min.Y), Math.Min(min[2], b.Min.Z));
            (max[0], max[1], max[2]) = (Math.Max(max[0], b.Max.X), Math.Max(max[1], b.Max.Y), Math.Max(max[2], b.Max.Z));
        }

        if (selection.Count == 0)
        {
            (min, max) = ([0, 0, 0], [0, 0, 0]);
        }

        var frame = Operations.Planes.FrameDirections(selection);
        return new Fingerprint(selection.Count, string.Join("+", types),
            [.. Enumerable.Range(0, 3).Select(i => Round((min[i] + max[i]) / 2))], [.. Enumerable.Range(0, 3).Select(i => Round(max[i] - min[i]))])
        {
            FrameX = frame is { } f ? [.. f.X.Select(Round)] : null,
            FrameNormal = frame is { } g ? [.. g.Normal.Select(Round)] : null,
        };
    }

    private static string TypeOf(Shape s)
    {
        try
        {
            return s.GeomType.ToString();
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or ArgumentException)
        {
            return "Other";
        }
    }

    private static double Round(double x) => Math.Round(x, 4);

    public override string ToString() =>
        $"n={Count};t={Types};c={Join(Centre)};s={Join(Size)}" + (FrameX is { } x && FrameNormal is { } n ? $";fx={Join(x)};fn={Join(n)}" : "");

    private static string Join(double[] xs) => string.Join(",", xs.Select(x => x.ToString("R", CultureInfo.InvariantCulture)));

    /// <summary>Reads <see cref="ToString"/>'s text; null for empty text (no fingerprint) or text it can't read.</summary>
    public static Fingerprint? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var parts = text.Split(';').Select(p => p.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0].Trim(), p => p[1].Trim());
        double[]? Vector(string key) =>
            parts.TryGetValue(key, out var v) && v.Split(',') is { Length: 3 } xs &&
            xs.All(x => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                ? [.. xs.Select(x => double.Parse(x, CultureInfo.InvariantCulture))]
                : null;
        return parts.TryGetValue("n", out var n) && int.TryParse(n, CultureInfo.InvariantCulture, out var count) &&
               Vector("c") is { } centre && Vector("s") is { } size
            ? new Fingerprint(count, parts.GetValueOrDefault("t", ""), centre, size) { FrameX = Vector("fx"), FrameNormal = Vector("fn") }
            : null;
    }

    /// <summary>
    /// Why a selection now differs a lot from this fingerprint, or null if it doesn't. A lot: a different count or
    /// geometry type, or a centre or size that moved by more than the selection's old size (and a millimetre). So a
    /// parameter change that moves the same edges (a box made taller moves its top edges up) doesn't warn, but a
    /// selector that now lands on other edges does.
    /// </summary>
    public string? Differences(Fingerprint now, string what)
    {
        var changes = new List<string>();
        if (now.Count != Count)
        {
            changes.Add($"{now.Count} {what} instead of {Count}");
        }

        if (now.Types != Types)
        {
            changes.Add($"{Describe(now.Types)} instead of {Describe(Types)}");
        }

        var scale = Math.Max(1, Math.Sqrt(Size.Sum(x => x * x)));
        if (Distance(now.Centre, Centre) > scale)
        {
            changes.Add($"around {Point(now.Centre)} instead of {Point(Centre)}");
        }

        if (Distance(now.Size, Size) > scale)
        {
            changes.Add($"spanning {Point(now.Size, " × ")} mm instead of {Point(Size, " × ")} mm");
        }

        // A frame that turns (D10): a face that now faces another way (flipped over, or tipped), which turns a plane or a
        // sketch on it over and changes which side Split keeps; or, facing the same way, one whose X has turned in its
        // plane once the old frame is carried onto the new normal by the smallest turn.
        if (FrameX is { } oldX && FrameNormal is { } oldN && now.FrameX is { } newX && now.FrameNormal is { } newN)
        {
            if (Operations.Planes.Faced(oldN, newN) is var faced && faced > Operations.Planes.TurnAllowed)
            {
                changes.Add($"a face that now faces another way, its normal turned by {Math.Round(faced)}° (a plane or a sketch on it turns over with it, " +
                            "and a Split on it keeps another side)");
            }
            else if (Operations.Planes.Turned(oldX, oldN, newX, newN) is var turned && turned > Operations.Planes.TurnAllowed)
            {
                changes.Add($"a face whose frame has turned by {Math.Round(turned)}° in its plane (a plane or a sketch on it turns with it)");
            }
        }

        return changes.Count == 0 ? null : $"This selector now selects {string.Join(", ", changes)}, unlike when it was made.";
    }

    private static string Describe(string types) => types.Length == 0 ? "nothing" : types.Replace("+", " and ", StringComparison.Ordinal).ToLowerInvariant();

    private static double Distance(double[] a, double[] b) => Math.Sqrt(Enumerable.Range(0, 3).Sum(i => (a[i] - b[i]) * (a[i] - b[i])));

    private static string Point(double[] p, string separator = ", ") =>
        (separator == ", " ? "(" : "") + string.Join(separator, p.Select(x => Math.Round(x, 2).ToString(CultureInfo.InvariantCulture))) + (separator == ", " ? ")" : "");

    public bool Equals(Fingerprint? other) =>
        other is not null && Count == other.Count && Types == other.Types && Centre.SequenceEqual(other.Centre) && Size.SequenceEqual(other.Size) &&
        (FrameX ?? []).SequenceEqual(other.FrameX ?? []) && (FrameNormal ?? []).SequenceEqual(other.FrameNormal ?? []);

    public override int GetHashCode() => ToString().GetHashCode(StringComparison.Ordinal);
}
