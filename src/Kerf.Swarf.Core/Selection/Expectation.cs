using System.Globalization;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Selection;

/// <summary>
/// What a selector selected when it was made (C14; D6 of docs/format-4.md): how many, of which geometry types, and the
/// box round them all, by its centre and size in millimetres. After a change above, a large difference is a warning on
/// the node (loud, not wrong); the maker accepts the new selection or fixes the selector. A selector always holds one,
/// or says that it holds none (<see cref="Graphs.Selector.Expect"/>). A selection of one flat face also remembers its
/// frame (D10): the frame's X and normal, so a plane or a sketch on it that turns because the model changed warns.
/// <para>
/// In the file it is an object, each part by name, so that what is remembered element by element can be added beside
/// these without changing them:
/// <c>{"count": 4, "types": ["line"], "box": {"centre": [0, 0, 5], "size": [30, 20, 0]}, "frame": {"x": [1, 0, 0],
/// "normal": [0, 0, 1]}}</c>.
/// </para>
/// </summary>
/// <param name="Count">How many edges or faces.</param>
/// <param name="Types">Their geometry types, by key (<see cref="SelectorKeys"/>), each once, in order.</param>
/// <param name="Centre">The centre of the box round them all, in millimetres.</param>
/// <param name="Size">That box's size along X, Y and Z, in millimetres.</param>
public sealed record Expectation(int Count, IReadOnlyList<string> Types, double[] Centre, double[] Size)
{
    /// <summary>The frame's X, for a selection of one flat face; null otherwise.</summary>
    public double[]? FrameX { get; init; }

    /// <summary>The frame's normal, beside <see cref="FrameX"/>.</summary>
    public double[]? FrameNormal { get; init; }

    /// <summary>What a selection is now, to be remembered or compared.</summary>
    public static Expectation Of<T>(ShapeList<T> selection) where T : IShape
    {
        var types = selection.Select(s => TypeOf(s.AsShape())).Distinct().Order(StringComparer.Ordinal).ToArray();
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
        return new Expectation(selection.Count, types,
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
            return SelectorKeys.Of(s.GeomType);
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or ArgumentException)
        {
            return SelectorKeys.Of(GeomType.Other);
        }
    }

    // -0 is written as 0, so what is remembered reads the same however it was reached.
    private static double Round(double x) => Math.Round(x, 4) is var r && r == 0 ? 0 : r;

    /// <summary>In short, for a test's message or a debugger: never stored.</summary>
    public override string ToString() =>
        $"n={Count};t={string.Join("+", Types)};c={Join(Centre)};s={Join(Size)}" + (FrameX is { } x && FrameNormal is { } n ? $";fx={Join(x)};fn={Join(n)}" : "");

    private static string Join(double[] xs) => string.Join(",", xs.Select(x => x.ToString("R", CultureInfo.InvariantCulture)));

    /// <summary>
    /// Why a selection now differs a lot from what was remembered, or null if it doesn't. A lot: a different count or
    /// geometry type, or a centre or size that moved by more than the selection's old size (and a millimetre). So a
    /// parameter change that moves the same edges (a box made taller moves its top edges up) doesn't warn, but a
    /// selector that now lands on other edges does.
    /// </summary>
    public string? Differences(Expectation now, string what) =>
        Changes(now, what) is { Count: > 0 } changes ? $"This selector now selects {string.Join(", ", changes)}, unlike when it was made." : null;

    /// <summary>Each way a selection now differs a lot from what was remembered (see <see cref="Differences"/>), as a
    /// phrase: "5 edges instead of 4", "around (0, 0, 100) instead of (0, 0, 5)". None if it doesn't.</summary>
    public IReadOnlyList<string> Changes(Expectation now, string what)
    {
        var changes = new List<string>();
        if (now.Count != Count)
        {
            changes.Add($"{now.Count} {what} instead of {Count}");
        }

        if (!now.Types.SequenceEqual(Types))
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

        return changes;
    }

    private static string Describe(IReadOnlyList<string> types) => types.Count == 0 ? "nothing" : string.Join(" and ", types);

    private static double Distance(double[] a, double[] b) => Math.Sqrt(Enumerable.Range(0, 3).Sum(i => (a[i] - b[i]) * (a[i] - b[i])));

    private static string Point(double[] p, string separator = ", ") =>
        (separator == ", " ? "(" : "") + string.Join(separator, p.Select(x => Math.Round(x, 2).ToString(CultureInfo.InvariantCulture))) + (separator == ", " ? ")" : "");

    public bool Equals(Expectation? other) =>
        other is not null && Count == other.Count && Types.SequenceEqual(other.Types) && Centre.SequenceEqual(other.Centre) && Size.SequenceEqual(other.Size) &&
        (FrameX ?? []).SequenceEqual(other.FrameX ?? []) && (FrameNormal ?? []).SequenceEqual(other.FrameNormal ?? []);

    public override int GetHashCode() => ToString().GetHashCode(StringComparison.Ordinal);
}
