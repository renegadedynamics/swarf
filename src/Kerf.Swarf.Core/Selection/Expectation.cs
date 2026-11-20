using System.Globalization;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Selection;

/// <summary>
/// What a selector selected when it was made (C14; D6 of docs/format-4.md): how many, of which geometry types, the box
/// round the shape it was of, and each element by itself (<see cref="Elements"/>): its type, where it was and how big,
/// in millimetres. After a change above, a selection that differs is a warning on the node (loud, not wrong); the maker
/// accepts the new selection or fixes the selector. A selector always holds one, or says that it holds none
/// (<see cref="Graphs.Selector.Expect"/>). A selection of one flat face also remembers its frame (D10): the frame's X and
/// normal, so a plane or a sketch on it that turns because the model changed warns.
/// <para>
/// Nothing derived is stored: no margin worked out against the neighbours there were then. Whether a selection is the
/// same is decided against the shape <i>as it is now</i> (<see cref="Changes"/>): every remembered element's best match
/// among all the shape's elements of its kind and type must be one now selected, each a different one.
/// </para>
/// <para>
/// In the file it is an object, each part by name: <c>{"count": 4, "types": ["line"], "shape": {"at": [0, 0, 5],
/// "size": [30, 20, 10]}, "elements": [{"type": "line", "at": [0, -10, 10], "size": [30, 0, 0]}, …]}</c>; or, for a
/// selection of more than <see cref="MostElements"/>, <c>"box"</c> (the box round the whole selection) in place of
/// <c>"elements"</c>. Everywhere in it, <c>at</c> is a box's centre and <c>size</c> its extent along X, Y and Z, both in
/// millimetres.
/// </para>
/// </summary>
/// <param name="Count">How many edges or faces.</param>
/// <param name="Types">Their geometry types, by key (<see cref="SelectorKeys"/>), each once, in order.</param>
public sealed record Expectation(int Count, IReadOnlyList<string> Types)
{
    /// <summary>The most elements remembered one by one. A larger selection is remembered by its count, its types and
    /// the box round it all (<see cref="Box"/>).</summary>
    public const int MostElements = 64;

    /// <summary>The bounding box of the shape the selector was of, when it was made: so that a place can be compared as
    /// a fraction of the shape too. Null only for one built in code without it.</summary>
    public Extent? Shape { get; init; }

    /// <summary>Each element as it was (D6), in the solid's order, for a selection of up to
    /// <see cref="MostElements"/>; null for a larger one, which holds <see cref="Box"/> instead.</summary>
    public IReadOnlyList<Element>? Elements { get; init; }

    /// <summary>The box round the whole selection, held only for one of more than <see cref="MostElements"/>, where no
    /// element is held by itself.</summary>
    public Extent? Box { get; init; }

    /// <summary>The box round the whole selection as remembered: <see cref="Box"/>, or worked out from the elements.
    /// Never stored beside them; for what is said, and tests.</summary>
    public Extent Around =>
        Box ?? Extent.Spanning((Elements ?? []).SelectMany(e => new[] { e.At.Select((x, i) => x - e.Size[i] / 2).ToArray(), e.At.Select((x, i) => x + e.Size[i] / 2).ToArray() }))
            .Rounded();

    /// <summary>
    /// The mean of the places of the shape's vertices, when it was made, in millimetres; null for one built in code
    /// without it, or a shape with none. It turns with the part, and is off its box's centre wherever the part has one
    /// way round, so it tells which of the quarter turns that carry the box's sizes is the one the part made (D6), where
    /// the box alone can't. Cheap (a sum of the vertices), where the centre of the solid's volume costs a quarter of a
    /// second on a plate of 400 holes.
    /// </summary>
    public double[]? Mean { get; init; }

    /// <summary>The frame's X, for a selection of one flat face; null otherwise.</summary>
    public double[]? FrameX { get; init; }

    /// <summary>The frame's normal, beside <see cref="FrameX"/>.</summary>
    public double[]? FrameNormal { get; init; }

    // The shape as it is now, for a selection worked out now: every element of its kind, and which are selected. Never
    // stored, and not part of what the expectation is; worked out only when a remembered selection is compared with it.
    private Lazy<Present>? _present;

    /// <summary>What a selection is now, of a shape, to be remembered or compared.</summary>
    public static Expectation Of<T>(ShapeList<T> selection, ModelShape shape) where T : IShape
    {
        var shapes = selection.Select(s => s.AsShape()).ToList();
        var types = shapes.Select(TypeOf).Distinct().Order(StringComparer.Ordinal).ToArray();
        var frame = Operations.Planes.FrameDirections(selection);
        var many = shapes.Count > MostElements;
        var faces = typeof(T) == typeof(Face);
        var expect = new Expectation(shapes.Count, types)
        {
            Shape = Extent.Of(shape.IsEmpty ? null : shape.AsShape().Bounds()).Rounded(),
            Mean = MeanOf(shape) is { } mean ? [.. mean.Select(Round)] : null,
            Elements = many ? null : [.. shapes.Select(s => Measured(s).Rounded())],
            Box = many ? Extent.Round(shapes.Select(s => s.Bounds())).Rounded() : null,
            FrameX = frame is { } f ? [.. f.X.Select(Round)] : null,
            FrameNormal = frame is { } g ? [.. g.Normal.Select(Round)] : null,
        };
        expect._present = new Lazy<Present>(() => Present.Of(shapes, shape, faces));
        return expect;
    }

    // An element as it is: its type, its box's centre and its box's size, in millimetres.
    private static Element Measured(Shape s)
    {
        var e = Extent.Of(s.Bounds());
        return new Element(TypeOf(s), e.At, e.Size);
    }

    // The mean of a shape's vertices' places; null for a shape with none.
    private static double[]? MeanOf(ModelShape shape)
    {
        if (shape.IsEmpty)
        {
            return null;
        }

        var (sum, n) = (new double[3], 0);
        foreach (var v in shape.Vertices())
        {
            (sum[0], sum[1], sum[2], n) = (sum[0] + v.X, sum[1] + v.Y, sum[2] + v.Z, n + 1);
        }

        return n == 0 ? null : [sum[0] / n, sum[1] / n, sum[2] / n];
    }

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

    // -0 is written as 0, so what is remembered reads the same however it was reached. A ten-thousandth of a millimetre.
    internal static double Round(double x) => Math.Round(x, 4) is var r && r == 0 ? 0 : r;

    /// <summary>In short, for a test's message or a debugger: never stored.</summary>
    public override string ToString() =>
        $"n={Count};t={string.Join("+", Types)}" + (Shape is { } shape ? $";shape={shape}" : "") + (Mean is { } mean ? $";mean={Join(mean)}" : "") + (Box is { } box ? $";box={box}" : "") +
        (FrameX is { } x && FrameNormal is { } n ? $";fx={Join(x)};fn={Join(n)}" : "") + (Elements is { } elements ? $";e={elements.Count}" : "");

    internal static string Join(double[] xs) => string.Join(",", xs.Select(x => x.ToString("R", CultureInfo.InvariantCulture)));

    /// <summary>
    /// Why a selection now differs from what was remembered, or null if it doesn't (see <see cref="Changes"/>). Where the
    /// change fits more than one reading, naming different elements, it says that this may not be what was chosen.
    /// </summary>
    public string? Differences(Expectation now, string what)
    {
        if (Unclear(now) is { } unclear)
        {
            var rest = Changes(now, what).Skip(1).ToList();
            return $"This may not be what was chosen: the part changed in a way that fits more than one of its {what}, so which was meant can't be told " +
                   $"({string.Join("; ", unclear.Said)})." + (rest.Count > 0 ? $" And it now selects {string.Join(", ", rest)}." : "");
        }

        return Changes(now, what) is { Count: > 0 } changes ? $"This selector now selects {string.Join(", ", changes)}, unlike when it was made." : null;
    }

    // The comparison, where it found that the change fits more than one reading; null otherwise.
    private Verdict? Unclear(Expectation now) =>
        now.Count == Count && now.Types.SequenceEqual(Types) && Elements is not null && Compared(now) is { Ambiguous.Count: > 0 } verdict ? verdict : null;

    /// <summary>
    /// Each way a selection now differs from what was remembered, as a phrase: "5 edges instead of 4", "the circle at
    /// (12, 0, 2.5) mm in place of the one at (0, 0, 2.5) mm". None if it doesn't. It differs (D6) when the count or the
    /// types differ; or, element by element, when the remembered elements aren't given back by the shape as it is now
    /// (<see cref="Compared"/>); or, for a selection of more than <see cref="MostElements"/>, when the box round it isn't
    /// what it was in any frame; or when one flat face's frame has turned.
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

        if (now.Count == Count && now.Types.SequenceEqual(Types))
        {
            if (Elements is not null && Compared(now) is { Ambiguous.Count: > 0 } unclear)
            {
                changes.Add($"what may not be what was chosen (the part changed in a way that fits more than one of its {what}: {string.Join("; ", unclear.Said)})");
            }
            else if (Elements is not null && Compared(now) is { } verdict)
            {
                changes.AddRange(verdict.Said);
            }
            else if (Box is { } box && now.Box is { } nowBox && !Frames.Of(Shape, now.Shape, Mean, now.Mean).Any(f => f.Holds(box, nowBox)))
            {
                changes.Add($"{what} spanning {Point(nowBox.Size, " × ")} mm around {Point(nowBox.At)} mm, not {Point(box.Size, " × ")} mm around {Point(box.At)} mm");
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
    /// Where a selection now differs from what was remembered, for the view to mark (D6): for each remembered element
    /// the shape as it is now doesn't give back, where it was when the selector was made (a point, at its centre in
    /// millimetres), and what is selected now in its place (Kerf's shape, so the view draws that very one). None where
    /// the selection is the same, or no elements are held.
    /// </summary>
    /// <param name="now">What the selection is now.</param>
    /// <param name="selected">The selection's own edges or faces, in its order.</param>
    /// <param name="what">"edges" or "faces".</param>
    public IReadOnlyList<Values.Place> Where(Expectation now, IReadOnlyList<Shape> selected, string what)
    {
        if (now.Count != Count || !now.Types.SequenceEqual(Types) || Elements is null || Compared(now) is not { } verdict)
        {
            return [];
        }

        var kind = what[..^1];
        var places = new List<Values.Place>();
        var present = now.PresentOrOwn();
        foreach (var (was, could) in verdict.Ambiguous)
        {
            // Where the change fits more than one reading: where the element was, and every element it could now be.
            places.Add(new Values.Place($"where a {was.Type} it selected was when it was made, {Where(was)}")
            {
                Kind = kind, At = new Kerf.Geometry.Point3D(was.At[0], was.At[1], was.At[2]), Source = Values.PlaceSource.WasSelected,
            });
            foreach (var j in could)
            {
                var e = present.All[j];
                places.Add(new Values.Place($"a {e.Type} {Where(e)} that the change fits as well")
                {
                    Kind = kind, Shape = present.Shapes is { } shapes ? shapes[j] : null, At = new Kerf.Geometry.Point3D(e.At[0], e.At[1], e.At[2]),
                    Source = Values.PlaceSource.Candidate,
                });
            }
        }

        foreach (var (was, inPlace) in verdict.Pairs)
        {
            places.Add(new Values.Place($"where a {was.Type} it selected was when it was made, at {Point(was.At)} mm")
            {
                Kind = kind, At = new Kerf.Geometry.Point3D(was.At[0], was.At[1], was.At[2]), Source = Values.PlaceSource.WasSelected,
            });
            if (inPlace is { } k && k < selected.Count && now.PresentOrOwn().Selected[k] is var j && j >= 0)
            {
                var e = now.PresentOrOwn().All[j];
                places.Add(new Values.Place($"the {e.Type} it selects now in its place, at {Point(e.At)} mm")
                {
                    Kind = kind, Shape = selected[k], At = new Kerf.Geometry.Point3D(e.At[0], e.At[1], e.At[2]), Source = Values.PlaceSource.NowSelected,
                });
            }
        }

        return places;
    }

    // What is now, as the comparison needs it: the shape's every element of the kind where the selection was worked out
    // of a shape; else (one built in code) only the selection's own.
    private Present PresentOrOwn() => _present?.Value ?? Present.Own(this);

    /// <summary>
    /// The remembered elements compared with the shape as it is now (D6), or null where the selection is the same. Each
    /// is mapped into the shape now by a frame (<see cref="Frames"/>): as it was, in millimetres; as a fraction of the
    /// shape's box, then and now; and frames that must give every element back exactly (an end of the box kept, a quarter
    /// turn). In a frame, each remembered element's best match is the element of the shape now, of its type, nearest the
    /// place it maps to, and of those at that place within tolerance the nearest in size. The selection is the same if in
    /// any frame every remembered element's best match is selected, each a different one (and, in the two frames that
    /// don't need an exact place, plainly the nearest: no other like it within twice the distance). Otherwise what is
    /// said is of the frame that gives most back.
    /// </summary>
    private Verdict? Compared(Expectation now)
    {
        var present = now.PresentOrOwn();
        return present.Cached(this, () => Verdict.Of(this, present, Frames.Of(Shape, now.Shape ?? present.Shape, Mean, now.Mean ?? present.Mean)));
    }

    private static string Describe(IReadOnlyList<string> types) => types.Count == 0 ? "nothing" : string.Join(" and ", types);

    // Where an element is, in words: "at (12, 0, 2.5) mm".
    private static string Where(Element e) => $"at {Point(e.At)} mm";

    internal static double Distance(double[] a, double[] b) => Math.Sqrt(Enumerable.Range(0, 3).Sum(i => (a[i] - b[i]) * (a[i] - b[i])));

    internal static string Point(double[] p, string separator = ", ") =>
        (separator == ", " ? "(" : "") + string.Join(separator, p.Select(x => (Math.Round(x, 2) is var r && r == 0 ? 0 : r).ToString(CultureInfo.InvariantCulture))) +
        (separator == ", " ? ")" : "");

    public bool Equals(Expectation? other) =>
        other is not null && Count == other.Count && Types.SequenceEqual(other.Types) && Equals(Shape, other.Shape) && Equals(Box, other.Box) &&
        (Mean ?? []).SequenceEqual(other.Mean ?? []) && (Mean is null) == (other.Mean is null) &&
        (FrameX ?? []).SequenceEqual(other.FrameX ?? []) && (FrameNormal ?? []).SequenceEqual(other.FrameNormal ?? []) &&
        (Elements is null) == (other.Elements is null) && (Elements ?? []).SequenceEqual(other.Elements ?? []);

    public override int GetHashCode() => ToString().GetHashCode(StringComparison.Ordinal);

    // ----- The shape as it is now

    private sealed class Present
    {
        public required Element[] All { get; init; }

        // For each selected element, in the selection's order, its place in All.
        public required int[] Selected { get; init; }

        public required Extent Shape { get; init; }

        /// <summary>The mean of the shape's vertices (<see cref="Expectation.Mean"/>); null where it has none.</summary>
        public double[]? Mean { get; init; }

        /// <summary>Kerf's own shape for each of <see cref="All"/>, so a mark can draw it; null for one built in code.</summary>
        public Shape[]? Shapes { get; init; }

        private (Expectation Then, Verdict? Verdict)? _last;
        private readonly Lock _gate = new();

        // A selection is compared twice over (its warning, then its marks): worked out once.
        public Verdict? Cached(Expectation then, Func<Verdict?> work)
        {
            lock (_gate)
            {
                if (_last is { } last && ReferenceEquals(last.Then, then))
                {
                    return last.Verdict;
                }
            }

            var verdict = work();
            lock (_gate)
            {
                _last = (then, verdict);
            }

            return verdict;
        }

        public static Present Of(IReadOnlyList<Shape> selected, ModelShape shape, bool faces)
        {
            var all = shape.IsEmpty ? [] : (faces ? shape.Faces().Upcast() : shape.Edges().Upcast()).ToList();
            var measured = all.Select(Measured).ToList();
            var at = new int[selected.Count];
            for (var k = 0; k < selected.Count; k++)
            {
                at[k] = all.FindIndex(s => s.IsSame(selected[k]));
                if (at[k] < 0)
                {
                    // Not one of the shape's own (it can't be, a selection being of its shape): compared as it is.
                    at[k] = measured.Count;
                    measured.Add(Measured(selected[k]));
                    all.Add(selected[k]);
                }
            }

            return new Present
            {
                All = [.. measured], Selected = at, Shape = Extent.Of(shape.IsEmpty ? null : shape.AsShape().Bounds()), Mean = MeanOf(shape), Shapes = [.. all],
            };
        }

        // An expectation built in code, with nothing of the shape: its own elements are all there is.
        public static Present Own(Expectation e) => new()
        {
            All = [.. e.Elements ?? []], Selected = [.. Enumerable.Range(0, e.Elements?.Count ?? 0)], Shape = e.Shape ?? new Extent([0, 0, 0], [0, 0, 0]), Mean = e.Mean,
        };
    }

    // ----- The comparison

    // What the comparison found where the selection isn't plainly the same: what to say, the pairs to mark (each remembered
    // element not given back, and what is selected in its place), and, where the change fits more than one reading, each
    // remembered element with the elements it could now be (Ambiguous).
    private sealed record Verdict(IReadOnlyList<string> Said, IReadOnlyList<(Element Was, int? InPlace)> Pairs)
    {
        /// <summary>Where frames that each explain the change name different elements: each remembered element they
        /// disagree on, with every element of the shape now that one of them names for it. Empty otherwise.</summary>
        public IReadOnlyList<(Element Was, IReadOnlyList<int> Could)> Ambiguous { get; init; } = [];

        public static Verdict? Of(Expectation then, Present now, IReadOnlyList<Frame> frames)
        {
            var remembered = then.Elements!;
            var selected = now.Selected.ToHashSet();
            var tolerance = frames[0].Tolerance;
            // Every frame is worked out, not just the first that agrees (D6, as changed with the second review of F7):
            // "any one frame will do" resolved an ambiguous change to silence.
            var outcomes = new List<Outcome>();
            foreach (var frame in frames)
            {
                // Null for a frame that must give every element back exactly, and doesn't.
                if (Outcome.In(frame, remembered, now, selected, tolerance) is { } outcome)
                {
                    outcomes.Add(outcome);
                }
            }

            var explaining = outcomes.Where(o => o.Explains).ToList();
            if (explaining.Count == 0)
            {
                // Nothing explains the change: said in the frame that gives most back (in millimetres as they are, where
                // the only frames were turns that fit none of it).
                return (outcomes.Count > 0 ? outcomes.MaxBy(o => o.Kept)! : Outcome.In(Frames.Kept(tolerance), remembered, now, selected, tolerance)!).Said(remembered, now);
            }

            var names = explaining[0].Names;
            if (explaining.All(o => o.Names.SetEquals(names)))
            {
                // One reading: the same if it names exactly the selection; else what is selected in place of what.
                return names.SetEquals(selected) ? null : explaining[0].Said(remembered, now);
            }

            // Several readings, naming different elements: which was meant can't be told, so it is said, never chosen.
            var could = new List<(Element Was, IReadOnlyList<int> Could)>();
            for (var i = 0; i < remembered.Count; i++)
            {
                var named = explaining.Select(o => o.Matches[i].Best).Distinct().ToList();
                if (named.Count > 1)
                {
                    could.Add((remembered[i], named));
                }
            }

            var said = could.Take(3).Select(c => $"the {c.Was.Type} that was {Expectation.Where(c.Was)} could now be " +
                                                   string.Join(" or ", c.Could.Select(j => "the one " + Expectation.Where(now.All[j])))).ToList();
            if (could.Count > 3)
            {
                said.Add($"and {could.Count - 3} more");
            }

            return new Verdict(said, []) { Ambiguous = could };
        }
    }

    // One frame's answer: each remembered element's best match, whether it is selected and no other's, and whether it is
    // plainly the nearest.
    private sealed record Outcome(Frame Frame, Match[] Matches, bool[] Good, bool Explains)
    {
        public int Kept => Good.Count(g => g);

        /// <summary>The elements this frame names, one for each remembered element.</summary>
        public HashSet<int> Names { get; } = [.. Matches.Select(m => m.Best)];

        public static Outcome? In(Frame frame, IReadOnlyList<Element> remembered, Present now, HashSet<int> selected, double tolerance)
        {
            var matches = new Match[remembered.Count];
            for (var i = 0; i < remembered.Count; i++)
            {
                matches[i] = Match.Of(frame, remembered[i], now, selected, tolerance);
                if (frame.Exact && !matches[i].Exact)
                {
                    return null;
                }
            }

            // A frame explains the change where it carries every remembered element onto one like it, each a different
            // one, plainly (an exact frame, exactly).
            var claims = matches.Where(m => m.Best >= 0).GroupBy(m => m.Best).ToDictionary(g => g.Key, g => g.Count());
            var told = matches.Select(m => m.Best >= 0 && claims[m.Best] == 1 && m.Alike && (frame.Exact || m.Plain)).ToArray();
            var good = matches.Select((m, i) => told[i] && selected.Contains(m.Best)).ToArray();
            return new Outcome(frame, matches, good, told.All(t => t));
        }

        // In words, each remembered element not given back, with what is selected in its place: a selected element no
        // element given back is matched to, the nearest the place it maps to first.
        public Verdict Said(IReadOnlyList<Element> remembered, Present now)
        {
            var claimed = Matches.Where((m, i) => Good[i]).Select(m => m.Best).ToHashSet();
            var free = Enumerable.Range(0, now.Selected.Length).Where(k => !claimed.Contains(now.Selected[k])).ToList();
            var pairs = new List<(Element Was, int? InPlace)>();
            var said = new List<string>();
            foreach (var i in Enumerable.Range(0, remembered.Count).Where(i => !Good[i])
                         .OrderBy(i => free.Count == 0 ? 0 : free.Min(k => Expectation.Distance(now.All[now.Selected[k]].At, Matches[i].Place))))
            {
                var was = remembered[i];
                int? inPlace = free.Count == 0 ? null : free.MinBy(k => Expectation.Distance(now.All[now.Selected[k]].At, Matches[i].Place));
                if (inPlace is { } k)
                {
                    free.Remove(k);
                }

                pairs.Add((was, inPlace));
                if (inPlace is not { } j)
                {
                    said.Add($"not the {was.Type} that was at {Point(was.At)} mm");
                    continue;
                }

                var e = now.All[now.Selected[j]];
                if (Matches[i].Best == now.Selected[j] && !Matches[i].Alike)
                {
                    // Its best match is selected, but isn't of the size it was: another face or edge where it was.
                    said.Add($"the {e.Type} at {Point(e.At)} mm of {Point(e.Size, " × ")} mm, where the one there was {Point(was.Size, " × ")} mm");
                }
                else if (Matches[i].Best == now.Selected[j])
                {
                    // Its best match is selected, but isn't plainly the nearest: another like it is about as near.
                    said.Add($"the {e.Type} at {Point(e.At)} mm, which may not be the one that was at {Point(was.At)} mm (another like it is about as near)");
                }
                else if (Expectation.Distance(e.At, was.At) <= Frame.Tolerance)
                {
                    // At the same place: only their sizes tell them apart.
                    said.Add($"the {e.Type} of {Point(e.Size, " × ")} mm at {Point(e.At)} mm in place of the one of {Point(was.Size, " × ")} mm there");
                }
                else
                {
                    said.Add($"the {e.Type} at {Point(e.At)} mm in place of the one at {Point(was.At)} mm");
                }
            }

            return new Verdict(said.Count <= 3 ? said : [.. said.Take(3), $"and {said.Count - 3} more"], pairs);
        }
    }

    // A remembered element's best match in a frame: the element of the shape now nearest the place it maps to, of its type;
    // of those at that place within tolerance, the nearest in size; of those as near in size, one selected if one is. -1
    // where the shape now has none of its type. It is alike where its size is within a half of the size it maps to: a
    // face at the bottom a third the size of the one that was there is another face.
    private sealed record Match(double[] Place, int Best, bool Exact, bool Plain, bool Alike)
    {
        public static Match Of(Frame frame, Element was, Present now, HashSet<int> selected, double tolerance)
        {
            var place = frame.Place(was.At);
            var size = frame.Size(was.Size);
            var (nearest, next) = (double.PositiveInfinity, double.PositiveInfinity);
            var distances = new double[now.All.Length];
            for (var j = 0; j < now.All.Length; j++)
            {
                distances[j] = now.All[j].Type == was.Type ? Expectation.Distance(now.All[j].At, place) : double.PositiveInfinity;
                nearest = Math.Min(nearest, distances[j]);
            }

            if (double.IsPositiveInfinity(nearest))
            {
                return new Match(place, -1, false, false, false);
            }

            // Those at the nearest's own place (the shared centre of a shoulder's two circles): sizes tell them apart. One
            // as near but elsewhere is no tie to break: it is the next nearest, and the match isn't plain.
            // Of several as near, at different places, a selected one is the one compared (and the match isn't plain).
            var first = Enumerable.Range(0, now.All.Length).Where(j => distances[j] <= nearest + tolerance).OrderBy(j => selected.Contains(j) ? 0 : 1).First();
            var there = Enumerable.Range(0, now.All.Length)
                .Where(j => !double.IsPositiveInfinity(distances[j]) && Expectation.Distance(now.All[j].At, now.All[first].At) <= tolerance).ToList();
            for (var j = 0; j < now.All.Length; j++)
            {
                if (!there.Contains(j))
                {
                    next = Math.Min(next, distances[j]);
                }
            }

            var sized = there.Select(j => (j, Off: Expectation.Distance(now.All[j].Size, size))).ToList();
            var closest = sized.Min(s => s.Off);
            var alike = sized.Where(s => s.Off <= closest + tolerance).Select(s => s.j).ToList();
            var best = alike.FirstOrDefault(selected.Contains, alike[0]);
            var mapped = Math.Sqrt(size.Sum(x => x * x));
            return new Match(place, best, nearest <= tolerance, 2 * nearest + tolerance < next, Expectation.Distance(now.All[best].Size, size) <= mapped / 2 + tolerance);
        }
    }

    // ----- Frames

    /// <summary>
    /// A way of carrying a place, and a size, from the shape as it was to the shape as it is (D6): p' = A p + o, and a
    /// size by A's magnitudes. <see cref="Exact"/> frames count only where they give every element back at a place where
    /// one like it is.
    /// </summary>
    /// <param name="Tolerance">Within this of each other, in millimetres, two places are the same place.</param>
    private sealed record Frame(double[,] A, double[] O, bool Exact, double Tolerance)
    {
        public double[] Place(double[] p) =>
            [.. Enumerable.Range(0, 3).Select(i => A[i, 0] * p[0] + A[i, 1] * p[1] + A[i, 2] * p[2] + O[i])];

        public double[] Size(double[] s) =>
            [.. Enumerable.Range(0, 3).Select(i => Math.Abs(A[i, 0]) * s[0] + Math.Abs(A[i, 1]) * s[1] + Math.Abs(A[i, 2]) * s[2])];

        /// <summary>Whether a selection's box as it was is carried onto the box it is now: each side within a hundredth
        /// of the shape's size that way (and a thousandth of a millimetre).</summary>
        public bool Holds(Extent then, Extent now)
        {
            var (at, size) = (Place(then.At), Size(then.Size));
            return Enumerable.Range(0, 3).All(i => Math.Abs(at[i] - now.At[i]) <= Slack[i] && Math.Abs(size[i] - now.Size[i]) <= Slack[i]);
        }

        public double[] Slack { get; init; } = [Frames.Fine, Frames.Fine, Frames.Fine];
    }

    private static class Frames
    {
        // A thousandth of a millimetre: what is remembered is rounded to a ten-thousandth, and Kerf's boxes are a hair loose.
        public const double Fine = 1e-3;

        /// <summary>
        /// The frames a shape as it was and the shape as it is now are compared in (D6), the two that look for the
        /// nearest first: as it is, in millimetres; as fractions of the shape's box. Then those that must give every
        /// element back exactly: along each axis, the box's low end, its centre or its high end kept, or its fraction
        /// (one choice for each axis); and, where the box's sizes are those it had in another order, each quarter turn
        /// about its centre that carries them so.
        /// </summary>
        public static IReadOnlyList<Frame> Of(Extent? then, Extent? now, double[]? meanThen, double[]? meanNow)
        {
            var tolerance = Fine + 1e-6 * Math.Max(Length(then?.Size), Length(now?.Size));
            var keep = new Frame(Identity(), [0, 0, 0], false, tolerance);
            if (then is null || now is null)
            {
                return [keep];
            }

            var slack = Enumerable.Range(0, 3).Select(i => Math.Max(Fine, now.Size[i] / 100)).ToArray();
            // A part turned a quarter as a whole: where a turn carries the box's sizes, and the mean of the part's
            // vertices too, the part was turned, and only the turns that fit are how it changed (another frame, reading
            // the turned box as one made longer and narrower, would name other elements, and the turn would no longer be
            // told). Where several fit (a part the same each way round), they are all the readings there are.
            var turns = Turned(then, now, tolerance, slack);
            if (meanThen is not null && meanNow is not null)
            {
                var fit = turns.Where(t => Distance(t.Place(meanThen), meanNow) <= tolerance).ToList();
                if (fit.Count > 0)
                {
                    return fit;
                }

                turns = []; // none turns the part's vertices onto where they are: it wasn't turned as a whole
            }

            var options = Enumerable.Range(0, 3).Select(i => Along(then, now, i, tolerance)).ToArray();
            var frames = new List<Frame> { keep with { Slack = slack } };
            var scaled = options.Select(o => o[^1]).ToArray();
            frames.Add(Diagonal(scaled, false, tolerance) with { Slack = slack });
            foreach (var x in options[0])
            {
                foreach (var y in options[1])
                {
                    foreach (var z in options[2])
                    {
                        (double K, double O)[] axes = [x, y, z];
                        if (axes.All(a => a == (1, 0)) || axes.SequenceEqual(scaled))
                        {
                            continue; // the two above
                        }

                        frames.Add(Diagonal(axes, true, tolerance) with { Slack = slack });
                    }
                }
            }

            frames.AddRange(turns);
            return frames;
        }

        /// <summary>The frame that keeps every place as it is, in millimetres, looking for the nearest.</summary>
        public static Frame Kept(double tolerance) => new(Identity(), [0, 0, 0], false, tolerance);

        // Where the box's sizes are those it had in another order, each quarter turn about its centre that carries them so.
        private static List<Frame> Turned(Extent then, Extent now, double tolerance, double[] slack)
        {
            var turns = new List<Frame>();
            var ordered = Enumerable.Range(0, 3).All(i => Math.Abs(then.Size[i] - now.Size[i]) <= tolerance);
            foreach (var turn in ordered ? [] : QuarterTurns)
            {
                var size = Enumerable.Range(0, 3).Select(i => Math.Abs(turn[i, 0]) * then.Size[0] + Math.Abs(turn[i, 1]) * then.Size[1] + Math.Abs(turn[i, 2]) * then.Size[2]).ToArray();
                if (Enumerable.Range(0, 3).All(i => Math.Abs(size[i] - now.Size[i]) <= tolerance))
                {
                    // About the boxes' centres: p' = c1 + R (p - c0).
                    var o = Enumerable.Range(0, 3).Select(i => now.At[i] - (turn[i, 0] * then.At[0] + turn[i, 1] * then.At[1] + turn[i, 2] * then.At[2])).ToArray();
                    turns.Add(new Frame(turn, o, true, tolerance) { Slack = slack });
                }
            }

            return turns;
        }

        // Along one axis, the ways a place there may be carried: kept, its low end's, its centre's or its high end's offset,
        // and last its fraction of the box (scaled about the low end); each once.
        private static List<(double K, double O)> Along(Extent then, Extent now, int i, double tolerance)
        {
            var (low0, high0, low1, high1) = (then.At[i] - then.Size[i] / 2, then.At[i] + then.Size[i] / 2, now.At[i] - now.Size[i] / 2, now.At[i] + now.Size[i] / 2);
            var k = then.Size[i] > tolerance ? now.Size[i] / then.Size[i] : 1;
            var options = new List<(double K, double O)>();
            foreach (var option in new[] { (1.0, 0.0), (1.0, low1 - low0), (1.0, now.At[i] - then.At[i]), (1.0, high1 - high0) })
            {
                if (!options.Any(o => Math.Abs(o.K - option.Item1) < 1e-9 && Math.Abs(o.O - option.Item2) <= tolerance))
                {
                    options.Add(option);
                }
            }

            // The fraction last, where it is another way; else the one it is the same as, moved to the end.
            var fraction = (K: k, O: low1 - k * low0);
            var same = options.FindIndex(o => Math.Abs(o.K - fraction.K) < 1e-9 && Math.Abs(o.O - fraction.O) <= tolerance);
            if (same >= 0)
            {
                fraction = options[same];
                options.RemoveAt(same);
            }

            options.Add(fraction);
            return options;
        }

        private static Frame Diagonal(IReadOnlyList<(double K, double O)> axes, bool exact, double tolerance)
        {
            var a = new double[3, 3];
            for (var i = 0; i < 3; i++)
            {
                a[i, i] = axes[i].K;
            }

            return new Frame(a, [.. axes.Select(x => x.O)], exact, tolerance);
        }

        private static double[,] Identity() => new double[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };

        private static double Length(double[]? v) => v is null ? 0 : Math.Sqrt(v.Sum(x => x * x));

        // The 23 quarter turns but none: each signed permutation of the axes that turns, not mirrors.
        private static readonly IReadOnlyList<double[,]> QuarterTurns = [.. Turns()];

        private static IEnumerable<double[,]> Turns()
        {
            int[][] permutations = [[0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]];
            foreach (var p in permutations)
            {
                for (var signs = 0; signs < 8; signs++)
                {
                    var m = new double[3, 3];
                    for (var i = 0; i < 3; i++)
                    {
                        m[i, p[i]] = (signs >> i & 1) == 0 ? 1 : -1;
                    }

                    var det = m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1]) - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0]) +
                              m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]);
                    var identity = p is [0, 1, 2] && signs == 0;
                    if (det > 0 && !identity)
                    {
                        yield return m;
                    }
                }
            }
        }
    }
}

/// <summary>
/// A box, as an expectation holds one (D6 of docs/format-4.md): <c>at</c>, its centre, and <c>size</c>, its extent
/// along X, Y and Z, both in millimetres. <c>{"at": [0, 0, 5], "size": [30, 20, 10]}</c>.
/// </summary>
public sealed record Extent(double[] At, double[] Size)
{
    /// <summary>Kerf's box as an extent; an empty box (or none) as nothing at the origin.</summary>
    public static Extent Of(Kerf.Geometry.BoundingBox? box) =>
        box is not { IsEmpty: false } b
            ? new Extent([0, 0, 0], [0, 0, 0])
            : new Extent([(b.Min.X + b.Max.X) / 2, (b.Min.Y + b.Max.Y) / 2, (b.Min.Z + b.Max.Z) / 2], [b.Max.X - b.Min.X, b.Max.Y - b.Min.Y, b.Max.Z - b.Min.Z]);

    /// <summary>The box round several.</summary>
    public static Extent Round(IEnumerable<Kerf.Geometry.BoundingBox> boxes) =>
        Spanning(boxes.Where(b => !b.IsEmpty).SelectMany(b => new[] { new[] { b.Min.X, b.Min.Y, b.Min.Z }, new[] { b.Max.X, b.Max.Y, b.Max.Z } }));

    /// <summary>The box round some points; nothing at the origin round none.</summary>
    public static Extent Spanning(IEnumerable<double[]> points)
    {
        double[] min = [double.MaxValue, double.MaxValue, double.MaxValue], max = [double.MinValue, double.MinValue, double.MinValue];
        var any = false;
        foreach (var p in points)
        {
            any = true;
            for (var i = 0; i < 3; i++)
            {
                (min[i], max[i]) = (Math.Min(min[i], p[i]), Math.Max(max[i], p[i]));
            }
        }

        return any ? new Extent([.. Enumerable.Range(0, 3).Select(i => (min[i] + max[i]) / 2)], [.. Enumerable.Range(0, 3).Select(i => max[i] - min[i])]) : new Extent([0, 0, 0], [0, 0, 0]);
    }

    /// <summary>As it is remembered: to a ten-thousandth of a millimetre.</summary>
    public Extent Rounded() => new([.. At.Select(Expectation.Round)], [.. Size.Select(Expectation.Round)]);

    public bool Equals(Extent? other) => other is not null && At.SequenceEqual(other.At) && Size.SequenceEqual(other.Size);

    public override int GetHashCode() => HashCode.Combine(At.Length > 0 ? At[0] : 0, Size.Length > 0 ? Size[0] : 0);

    public override string ToString() => $"{Expectation.Join(At)}/{Expectation.Join(Size)}";
}

/// <summary>
/// One element a selector selected when made (D6 of docs/format-4.md): its geometry type; <c>at</c>, the centre of its
/// box; and <c>size</c>, that box's extent along X, Y and Z, both in millimetres. Its size is what tells two elements at
/// one place apart (the inside corner's circle and the outer edge's at a stepped shaft's shoulder).
/// <c>{"type": "circle", "at": [0, 0, 5], "size": [6, 6, 0]}</c>.
/// </summary>
public sealed record Element(string Type, double[] At, double[] Size)
{
    /// <summary>As it is remembered: to a ten-thousandth of a millimetre.</summary>
    public Element Rounded() => new(Type, [.. At.Select(Expectation.Round)], [.. Size.Select(Expectation.Round)]);

    public bool Equals(Element? other) => other is not null && Type == other.Type && At.SequenceEqual(other.At) && Size.SequenceEqual(other.Size);

    public override int GetHashCode() => HashCode.Combine(Type, At.Length > 0 ? At[0] : 0);
}
