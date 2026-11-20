using System.Globalization;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Selection;

/// <summary>
/// What a selector selected when it was made (C14; D6 of docs/format-4.md): how many, of which geometry types, the box
/// round them all, and each element by itself (<see cref="Elements"/>): its type, where it was and how big, relative to
/// the shape's own bounding box, and how far it may move before it could be another element (its margin). After a
/// change above, a selection that differs is a warning on the node (loud, not wrong); the maker accepts the new
/// selection or fixes the selector. A selector always holds one, or says that it holds none
/// (<see cref="Graphs.Selector.Expect"/>). A selection of one flat face also remembers its frame (D10): the frame's X
/// and normal, so a plane or a sketch on it that turns because the model changed warns.
/// <para>
/// In the file it is an object, each part by name: <c>{"count": 4, "types": ["line"], "box": {"centre": [0, 0, 5],
/// "size": [30, 20, 0]}, "frame": {"x": [1, 0, 0], "normal": [0, 0, 1]}, "elements": [{"type": "line", "centre":
/// [0.5, 0, 1], "size": [1, 0, 0], "margin": 0.1, "at": [0, -10, 5]}, …]}</c>.
/// </para>
/// </summary>
/// <param name="Count">How many edges or faces.</param>
/// <param name="Types">Their geometry types, by key (<see cref="SelectorKeys"/>), each once, in order.</param>
/// <param name="Centre">The centre of the box round them all, in millimetres.</param>
/// <param name="Size">That box's size along X, Y and Z, in millimetres.</param>
public sealed record Expectation(int Count, IReadOnlyList<string> Types, double[] Centre, double[] Size)
{
    /// <summary>The most elements remembered one by one: the first of the selection, in the solid's order. A larger
    /// selection is still checked by its count and types, and by these.</summary>
    public const int MostElements = 64;

    /// <summary>The largest margin, as a fraction of the shape's box: a tenth of it, whatever is near (D6).</summary>
    public const double WidestMargin = 0.1;

    /// <summary>The frame's X, for a selection of one flat face; null otherwise.</summary>
    public double[]? FrameX { get; init; }

    /// <summary>The frame's normal, beside <see cref="FrameX"/>.</summary>
    public double[]? FrameNormal { get; init; }

    /// <summary>
    /// Each element as it was (D6), up to <see cref="MostElements"/>, in the solid's order; null only for one built in
    /// code without them (a file always holds them, and every selection Swarf works out has them). Where they are
    /// known, they, not the box, say whether a selection has moved: the box round a whole selection lets a look-alike
    /// nearby pass (a numbered pick on a box narrowed from 20 to 14 mm took another edge in silence, sixteen ways), and
    /// warns at a box made taller.
    /// </summary>
    public IReadOnlyList<Element>? Elements { get; init; }

    /// <summary>What a selection is now, of a shape, to be remembered or compared. Each element's place and size are
    /// taken relative to the shape's bounding box, and its margin from the elements of the shape it wasn't (D6).</summary>
    public static Expectation Of<T>(ShapeList<T> selection, ModelShape shape) where T : IShape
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
            Elements = ElementsOf(selection.Select(s => s.AsShape()).ToList(), shape, typeof(T) == typeof(Face)),
        };
    }

    // Each selected element, with its margin: half the relative distance to the nearest element of the shape it wasn't
    // that looks like it (the same type, its size within a half), and at most a tenth of the box (D6). So an element with
    // a look-alike 15 mm away on a 200 mm plate may move 7.5 mm before it warns, not 20.
    private static IReadOnlyList<Element> ElementsOf(List<Shape> selected, ModelShape shape, bool faces)
    {
        var box = shape.AsShape().Bounds();
        double[] origin = [box.Min.X, box.Min.Y, box.Min.Z];
        double[] span = [box.Max.X - box.Min.X, box.Max.Y - box.Min.Y, box.Max.Z - box.Min.Z];
        var all = (faces ? shape.Faces().Upcast() : shape.Edges().Upcast()).ToList();
        var others = all.Where(s => !selected.Any(p => p.IsSame(s))).Select(s => Measured(s, origin, span)).ToList();
        var elements = new List<Element>();
        foreach (var s in selected.Take(MostElements))
        {
            var e = Measured(s, origin, span);
            var nearest = others.Where(o => o.Type == e.Type && LooksAlike(e.Magnitude, o.Magnitude))
                .Select(o => Distance(o.Centre, e.Centre)).DefaultIfEmpty(double.PositiveInfinity).Min();
            elements.Add(new Element(e.Type, [.. e.Centre.Select(Fine)], [.. e.Size.Select(Fine)], Fine(Math.Min(WidestMargin, nearest / 2)), [.. e.At.Select(Round)]));
        }

        return elements;
    }

    private sealed record Measure(string Type, double[] Centre, double[] Size, double[] At)
    {
        public double Magnitude => Length(Size);
    }

    // An element's centre and size relative to the shape's box: 0 at the box's low side, 1 at its high side. Along an
    // axis the box has no size in (a flat sketch's Z) every element is at 0 and has no size, so nothing there can move.
    private static Measure Measured(Shape s, double[] origin, double[] span)
    {
        var b = s.Bounds();
        double[] low = [b.Min.X, b.Min.Y, b.Min.Z], high = [b.Max.X, b.Max.Y, b.Max.Z];
        double Relative(double x, int i) => span[i] > Flat ? x / span[i] : 0;
        var at = Enumerable.Range(0, 3).Select(i => (low[i] + high[i]) / 2).ToArray();
        return new Measure(TypeOf(s), [.. Enumerable.Range(0, 3).Select(i => Relative(at[i] - origin[i], i))],
            [.. Enumerable.Range(0, 3).Select(i => Relative(high[i] - low[i], i))], at);
    }

    // Below this a box has no size along an axis, in millimetres.
    private const double Flat = 1e-9;

    // Two sizes, as fractions of the box, are alike when they differ by no more than half the first (D6).
    private static bool LooksAlike(double size, double other) => Math.Abs(other - size) <= size / 2 + Tiny;

    // What a relative number is allowed to differ by and still be the same: rounding, and Kerf's own tolerance.
    private const double Tiny = 1e-6;

    private static string TypeOf(Shape s)
    {
        try
        {
            return SelectorKeys.Of(s.GeomType);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return SelectorKeys.Of(GeomType.Other);
        }
    }

    // -0 is written as 0, so what is remembered reads the same however it was reached.
    private static double Round(double x) => Math.Round(x, 4) is var r && r == 0 ? 0 : r;

    // A fraction of the box, kept finer: a ten-thousandth of a 1 m part is 0.1 mm.
    private static double Fine(double x) => Math.Round(x, 6) is var r && r == 0 ? 0 : r;

    /// <summary>In short, for a test's message or a debugger: never stored.</summary>
    public override string ToString() =>
        $"n={Count};t={string.Join("+", Types)};c={Join(Centre)};s={Join(Size)}" + (FrameX is { } x && FrameNormal is { } n ? $";fx={Join(x)};fn={Join(n)}" : "") +
        (Elements is { } elements ? $";e={elements.Count}" : "");

    private static string Join(double[] xs) => string.Join(",", xs.Select(x => x.ToString("R", CultureInfo.InvariantCulture)));

    /// <summary>
    /// Why a selection now differs from what was remembered, or null if it doesn't (see <see cref="Changes"/>).
    /// </summary>
    public string? Differences(Expectation now, string what) =>
        Changes(now, what) is { Count: > 0 } changes ? $"This selector now selects {string.Join(", ", changes)}, unlike when it was made." : null;

    /// <summary>
    /// Each way a selection now differs from what was remembered, as a phrase: "5 edges instead of 4", "the line at
    /// (15, 0, 10) mm now at (0, 0, 10) mm". None if it doesn't. It differs (D6) when the count or the types differ;
    /// or when its elements, matched to the remembered ones nearest first, include one that moved by more than its
    /// margin, or whose size changed by more than a half, both relative to the shape's box, so a box made taller, wider
    /// or moved doesn't warn; or when one flat face's frame has turned. Where either side has no elements (only one
    /// built in code), the box round the whole selection is compared instead, as before F7.
    /// </summary>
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

        if (Elements is { } then && now.Elements is { } elements)
        {
            if (now.Count == Count)
            {
                changes.AddRange(Moved(then, elements));
            }
        }
        else
        {
            var scale = Math.Max(1, Length(Size));
            if (Distance(now.Centre, Centre) > scale)
            {
                changes.Add($"around {Point(now.Centre)} instead of {Point(Centre)}");
            }

            if (Distance(now.Size, Size) > scale)
            {
                changes.Add($"spanning {Point(now.Size, " × ")} mm instead of {Point(Size, " × ")} mm");
            }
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

    /// <summary>
    /// The remembered elements matched to those now, nearest first (D6): of every pair of the same type, the closest is
    /// matched, then the closest of what is left, and so on. So a pick that swapped to a look-alike is matched to
    /// wherever the old element nearest it was, and a selection that is the same elements in another order (Kerf's
    /// numbering) is matched element to element. Each remembered element is matched to at most one now.
    /// </summary>
    public static IReadOnlyList<(Element Then, Element? Now)> Matched(IReadOnlyList<Element> then, IReadOnlyList<Element> now)
    {
        var pairs = new List<(double Distance, int Then, int Now)>();
        for (var i = 0; i < then.Count; i++)
        {
            for (var j = 0; j < now.Count; j++)
            {
                if (then[i].Type == now[j].Type)
                {
                    pairs.Add((Distance(then[i].Centre, now[j].Centre), i, j));
                }
            }
        }

        var to = new int?[then.Count];
        var taken = new bool[now.Count];
        foreach (var (_, i, j) in pairs.OrderBy(p => p.Distance).ThenBy(p => p.Then).ThenBy(p => p.Now))
        {
            if (to[i] is null && !taken[j])
            {
                (to[i], taken[j]) = (j, true);
            }
        }

        return [.. then.Select((e, i) => (e, to[i] is { } j ? now[j] : null))];
    }

    // How the elements now differ from those remembered: each that moved by more than its margin, or changed size by more
    // than a half, or has nothing now like it. At most three are named, then how many more.
    private static IEnumerable<string> Moved(IReadOnlyList<Element> then, IReadOnlyList<Element> now)
    {
        var said = new List<string>();
        foreach (var (was, @is) in Matched(then, now))
        {
            if (@is is null)
            {
                said.Add($"nothing like the {was.Type} that was at {Point(was.At)} mm");
            }
            else if (Distance(was.Centre, @is.Centre) > was.Margin + Tiny)
            {
                said.Add($"the {was.Type} at {Point(was.At)} mm now at {Point(@is.At)} mm");
            }
            else if (Length(was.Size) is var before && Math.Abs(Length(@is.Size) - before) > before / 2 + Tiny)
            {
                said.Add($"the {was.Type} at {Point(was.At)} mm at {Math.Round(Length(@is.Size) / before, 2).ToString(CultureInfo.InvariantCulture)} times its size");
            }
        }

        return said.Count <= 3 ? said : [.. said.Take(3), $"and {said.Count - 3} more that moved"];
    }

    /// <summary>
    /// Where a selection now differs from what was remembered, for the view to mark (D6): each element that moved, grew
    /// or has nothing like it now, where it was when the selector was made (at its centre in millimetres), and, where it
    /// is matched, the element it selects now in its place (Kerf's shape, so the view draws that very one). None where
    /// either side holds no elements.
    /// </summary>
    /// <param name="now">What the selection is now.</param>
    /// <param name="selected">The selection's own edges or faces, in its order, as <paramref name="now"/>'s elements are.</param>
    /// <param name="what">"edges" or "faces".</param>
    public IReadOnlyList<Values.Place> Where(Expectation now, IReadOnlyList<Shape> selected, string what)
    {
        if (Elements is not { } then || now.Elements is not { } elements)
        {
            return [];
        }

        var kind = what[..^1];
        var places = new List<Values.Place>();
        foreach (var (was, @is) in Matched(then, elements))
        {
            var differs = @is is null || Distance(was.Centre, @is.Centre) > was.Margin + Tiny ||
                          Length(was.Size) is var before && Math.Abs(Length(@is.Size) - before) > before / 2 + Tiny;
            if (!differs)
            {
                continue;
            }

            places.Add(new Values.Place($"where a {was.Type} it selected was when it was made, at {Point(was.At)} mm")
            {
                Kind = kind, At = new Kerf.Geometry.Point3D(was.At[0], was.At[1], was.At[2]), Source = Values.PlaceSource.WasSelected,
            });
            if (@is is not null && elements.ToList().IndexOf(@is) is var j and >= 0 && j < selected.Count)
            {
                places.Add(new Values.Place($"the {@is.Type} it selects now in its place, at {Point(@is.At)} mm")
                {
                    Kind = kind, Shape = selected[j], At = new Kerf.Geometry.Point3D(@is.At[0], @is.At[1], @is.At[2]), Source = Values.PlaceSource.NowSelected,
                });
            }
        }

        return places;
    }

    private static string Describe(IReadOnlyList<string> types) => types.Count == 0 ? "nothing" : string.Join(" and ", types);

    private static double Distance(double[] a, double[] b) => Math.Sqrt(Enumerable.Range(0, 3).Sum(i => (a[i] - b[i]) * (a[i] - b[i])));

    private static double Length(double[] v) => Math.Sqrt(v.Sum(x => x * x));

    private static string Point(double[] p, string separator = ", ") =>
        (separator == ", " ? "(" : "") + string.Join(separator, p.Select(x => Math.Round(x, 2).ToString(CultureInfo.InvariantCulture))) + (separator == ", " ? ")" : "");

    public bool Equals(Expectation? other) =>
        other is not null && Count == other.Count && Types.SequenceEqual(other.Types) && Centre.SequenceEqual(other.Centre) && Size.SequenceEqual(other.Size) &&
        (FrameX ?? []).SequenceEqual(other.FrameX ?? []) && (FrameNormal ?? []).SequenceEqual(other.FrameNormal ?? []) &&
        (Elements is null) == (other.Elements is null) && (Elements ?? []).SequenceEqual(other.Elements ?? []);

    public override int GetHashCode() => ToString().GetHashCode(StringComparison.Ordinal);
}

/// <summary>
/// One element a selector selected when made (D6 of docs/format-4.md): its geometry type; its centre and size as
/// fractions of the shape's bounding box (0 at the box's low side, 1 at its high side), so a box made taller moves
/// nothing; its margin, how far (as such a fraction) it may move before it might be another element: half the
/// distance to the nearest element of the shape it wasn't that looks like it, and at most a tenth of the box; and its
/// centre in millimetres, so the view can mark where the old selection was beside the new one.
/// <c>{"type": "circle", "centre": [0.5, 0.5, 1], "size": [0.03, 0.12, 0], "margin": 0.0375, "at": [0, 0, 5]}</c>.
/// </summary>
public sealed record Element(string Type, double[] Centre, double[] Size, double Margin, double[] At)
{
    public bool Equals(Element? other) =>
        other is not null && Type == other.Type && Centre.SequenceEqual(other.Centre) && Size.SequenceEqual(other.Size) && Margin.Equals(other.Margin) && At.SequenceEqual(other.At);

    public override int GetHashCode() => HashCode.Combine(Type, Margin, At.Length > 0 ? At[0] : 0);
}
