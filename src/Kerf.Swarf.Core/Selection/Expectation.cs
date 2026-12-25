using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Selection;

// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever the program selects edges or faces that their selector remembers: so the node and the
// exported code compare a selection with what was remembered by the very same code, element by element (D6), and warn with
// one code and the same words. Between the markers only Kerf, System and LINQ are used, with names written in full where
// the exported file has no using for them.

// <exported>
/// <summary>
/// What a selector selected when it was made (C14; D6 of docs/format-4.md): how many, of which geometry types, the shape
/// it was of (its box, and the mean of its vertices), and each element by itself (<see cref="Elements"/>): what it is,
/// where it was, and which ways the faces at it faced. After a change above, a selection that differs is a warning on the
/// node (loud, not wrong); the maker accepts the new selection or fixes the selector. A selector always holds one, or says
/// that it holds none (<see cref="Graphs.Selector.Expect"/>). A selection of one flat face also remembers its frame (D10):
/// the frame's X and normal, so a plane or a sketch on it that turns because the model changed warns; and one of a straight
/// edge or a round face, its line, so an axis taken from it warns the same (<see cref="Line"/>).
/// <para>
/// Nothing derived is stored: no margin worked out against the neighbours there were then. Whether a selection is the
/// same is decided against the shape <i>as it is now</i> (<see cref="Changes"/>), in every frame that could explain the
/// change; where those frames disagree about which elements are meant, that is said, never chosen.
/// </para>
/// <para>
/// In the file it is an object, each part by name: <c>{"count": 4, "types": ["line"], "shape": {"centre": [0, 0, 0],
/// "size": [30, 20, 10], "mean": [0, 0, 0]}, "elements": [{"type": "line", "at": [0, -10, 5], "size": [30, 0, 0],
/// "measure": 30, "facing": [[0, -1, 0], [0, 0, 1]]}, …]}</c>; or, for a selection of more than
/// <see cref="MostElements"/>, <c>"box"</c> (the box round the whole selection, <c>centre</c> and <c>size</c>) in place
/// of <c>"elements"</c>; and, in a loop's body, <c>"pass"</c>. Everywhere in it, <c>centre</c> is a box's centre,
/// <c>size</c> a box's extent along X, Y and Z, and <c>at</c> a point on an element, all in millimetres.
/// </para>
/// </summary>
/// <param name="Count">How many edges or faces.</param>
/// <param name="Types">Their geometry types, by key (<see cref="SelectorKeys"/>), each once, in order.</param>
public sealed record Expectation(int Count, System.Collections.Generic.IReadOnlyList<string> Types)
{
    /// <summary>The most elements remembered one by one. A larger selection is remembered by its count, its types and
    /// the box round it all (<see cref="Box"/>). (Raised from 64 with the second review of F7: comparing 256 against a
    /// shape of some thousands of edges costs tens of milliseconds, D6.)</summary>
    public const int MostElements = 256;

    /// <summary>The bounding box of the shape the selector was of, when it was made: so that a place can be compared as
    /// a fraction of the shape too. Null only for one built in code without it.</summary>
    public Extent? Shape { get; init; }

    /// <summary>
    /// The mean of the places of the shape's vertices, when it was made, in millimetres; null for one built in code
    /// without it. It turns with the part, and is off its box's centre wherever the part has one way round, so it tells
    /// which of the quarter turns that carry the box's sizes is the one the part made (D6), where the box alone can't.
    /// Cheap (a sum over the vertices), where the centre of the solid's volume costs a quarter of a second on a plate of
    /// 400 holes.
    /// </summary>
    public double[]? Mean { get; init; }

    /// <summary>
    /// The places of the shape, when it was made (<see cref="PartPlaces"/>): which way round it was, and where, so that what the part
    /// did can be told from what the selection did. One object for every selector of the shape. Null only for one built in code.
    /// </summary>
    public PartPlaces.Whole? Part { get; init; }

    /// <summary>
    /// The elements there were like those selected and that weren't (of one's type, facing the ways it did), at most
    /// <see cref="MostElements"/> of them: an element selected now that was one of these was never chosen. Null for a selection of
    /// more than is remembered one by one, and for one built in code.
    /// </summary>
    public Unchosen? Others
    {
        get => _unchosen.Value;
        init => _unchosen = new(value);
    }

    private Lazy<Unchosen?> _unchosen = new((Unchosen?)null);

    /// <summary>Each element as it was (D6), in the solid's order, for a selection of up to
    /// <see cref="MostElements"/>; null for a larger one, which holds <see cref="Box"/> instead.</summary>
    public System.Collections.Generic.IReadOnlyList<Element>? Elements { get; init; }

    /// <summary>The box round the whole selection, held only for one of more than <see cref="MostElements"/>, where no
    /// element is held by itself.</summary>
    public Extent? Box { get; init; }

    /// <summary>The box round the whole selection as remembered: <see cref="Box"/>, or, from the elements, the box round
    /// each element's box laid about the point remembered on it (exact for straight lines and flat faces about their
    /// middle; about right for a curve). Never stored beside them; for tests.</summary>
    public Extent Around =>
        Box ?? Extent.Spanning((Elements ?? []).SelectMany(e => new[] { e.At.Select((x, i) => x - e.Size[i] / 2).ToArray(), e.At.Select((x, i) => x + e.Size[i] / 2).ToArray() }))
            .Rounded();

    /// <summary>The frame's X, for a selection of one flat face; null otherwise.</summary>
    public double[]? FrameX { get; init; }

    /// <summary>The frame's normal, beside <see cref="FrameX"/>.</summary>
    public double[]? FrameNormal { get; init; }

    /// <summary>
    /// Which line one straight edge runs along, or one cylinder's or cone's face turns about, as a direction of length one; null for
    /// any other selection. Said either way along the line, as nothing says which: so an axis taken from it (D10), which keeps the
    /// way it was given, can be said to have turned, where the elements themselves can't tell (a bore about its own axis, a bar the
    /// same each way round). Compared only where an axis is taken from the selection.
    /// </summary>
    public double[]? Line { get; init; }

    /// <summary>
    /// What was said of the selection after an earlier change and isn't answered yet (C14): it stands, beside the elements as they were
    /// before that change, until the maker remembers the selection or picks again, or the part and the selection are just as they were.
    /// Null where nothing is.
    /// </summary>
    public string? Doubt { get; init; }

    /// <summary>
    /// Whether its part was changed more than once since this was remembered, with no selection worked out between (a step above in error, its
    /// own node off with its shape, edits made faster than they were worked out, a rule that found nothing). One comparison over several
    /// changes may find a motion that fits by chance, so nothing found is then no proof: only the part being plainly as it was is.
    /// </summary>
    public bool Missed { get; init; }

    // <not-exported>
    /// <summary>What a frame taken from a part is remembered as: <see cref="Types"/> says so, and <see cref="Framed"/> holds it.</summary>
    public const string FrameKind = "frame";

    /// <summary>What a Joint frame remembers (C34), with none of the rest of this. An exported program holds one by itself, and
    /// nothing of it otherwise.</summary>
    public FrameMemory.Held? Framed { get; init; }

    /// <summary>A Joint frame's memory, held as every node's is.</summary>
    public static Expectation OfFrame(FrameMemory.Held frame) => new(1, [FrameKind]) { Framed = frame };

    // </not-exported>
    /// <summary>
    /// For a node that remembers what its rule took and not a selection (C9, step 11 of docs/kerf-features.md): the places,
    /// in millimetres. <see cref="Types"/> says of what: <c>open</c> or <c>closed</c>, places along a run from its start;
    /// <c>meetings</c>, the places a curve meets a face, in order; or <c>made</c>, with none, where there was nothing to choose.
    /// </summary>
    public System.Collections.Generic.IReadOnlyList<double[]>? Places { get; init; }

    /// <summary>Of <see cref="Places"/>, the one chosen: 0 for a run, its start. Which of all the meetings there were, from 0,
    /// where they are too many to hold and only that one is.</summary>
    public int Chosen { get; init; }

    /// <summary>Where the one chosen is; null where there is none.</summary>
    public double[]? ChosenAt => Places is not { Count: > 0 } places ? null : places.Count == 1 ? places[0] : places[Chosen];

    /// <summary>
    /// The curve's edges in order from its start, each by its number among those of the shape they were picked on, counted from
    /// 1, and negative where the curve runs against the edge's own way; for a curve that was made, its segments, counted. Empty
    /// where they have none. An edit of a size, or a turn, leaves a solid's edges numbered as they were, so this says which
    /// corner of the part a loop started at, which no measuring of a shape that is the same each way round can.
    /// </summary>
    public System.Collections.Generic.IReadOnlyList<int> Run { get; init; } = [];

    /// <summary>
    /// Where each of <see cref="Run"/>'s edges begins, the way the curve goes, and for an open curve where its last ends. An edge
    /// may be given another's number (points listed afresh, a part made another way), so the numbers alone prove nothing: they
    /// are believed only where the edges numbered alike also lie alike.
    /// </summary>
    public System.Collections.Generic.IReadOnlyList<double[]> Corners { get; init; } = [];

    /// <summary>Where on <see cref="Run"/> each of <see cref="Places"/> is (for a run, only its start): which of its edges, from
    /// 0, and what part of its length along it, the way the curve goes. Round one closed edge it is counted from the edge's own
    /// end, or on a circle, whose own end is no place on it a maker could tell, from where the curve starts.</summary>
    public System.Collections.Generic.IReadOnlyList<(int Edge, double Part)> On { get; init; } = [];

    /// <summary>
    /// For a node whose rule took one whole curve of several (an opening, a piece of a curve laid on faces): each there was, by the box round it, its
    /// least corner then its greatest, and how long it is, in millimetres. Null where there was no such choice. Beside <see cref="Places"/>, as such a
    /// curve may have a start to remember too.
    /// </summary>
    public System.Collections.Generic.IReadOnlyList<double[]>? Among { get; init; }

    /// <summary>Which of <see cref="Among"/> was taken, from 0.</summary>
    public int AmongChosen { get; init; }

    /// <summary>The point that <see cref="AmongChosen"/> was the nearest to; null where no point chose it (it was the largest).</summary>
    public double[]? AmongNear { get; init; }

    /// <summary>Whether a node's rule had nothing to choose, so that nothing of it is missed or checked: a curve that was made, and wasn't one of several.</summary>
    public bool NothingChosen => Types is ["made"] && Among is null;

    // For a run worked out now: its places as they would be, had it started elsewhere or run the other way. Never stored.
    private System.Collections.Generic.IReadOnlyList<double[][]> _others = [];

    // The curve worked out now: each edge's length, how far along the first it starts, the point a distance from its start, and
    // whether it was made, not picked.
    private (double[] Lengths, double Into, Func<double, Kerf.Geometry.Point3D> At, bool Made)? _course;

    // For a run worked out now: whether the maker gave where it starts, by a point or by edges, so that only which way it goes was the
    // rule's; and whether by a point, which is where they put it, on whichever part of the shape that now is. Edges say a corner of
    // the part, and a rule for them may find another one once the part is turned, so that corner is still looked for.
    private bool _given, _placed;

    // For a run worked out now: every edge of the shape it is of, in the order of their numbers, whether or not the run has them.
    private Func<System.Collections.Generic.IReadOnlyList<Edge>> _numbers = () => [];

    // The shape as it is now, for a selection worked out now: every element of its kind, and which are selected. Never
    // stored, and not part of what the expectation is; worked out only when a remembered selection is compared with it.
    private Lazy<Present>? _present;

    /// <summary>What a selection is now, of a shape, to be remembered or compared.</summary>
    public static Expectation Of<T>(ShapeList<T> selection, ModelShape shape) where T : IShape
    {
        var shapes = selection.Select(s => s.AsShape()).ToList();
        var types = shapes.Select(TypeOf).Distinct().Order(StringComparer.Ordinal).ToArray();
        var frame = FrameDirections(selection);
        var many = shapes.Count > MostElements;
        var faces = typeof(T) == typeof(Face);
        var measures = Measures.For(shape, faces);
        var expect = new Expectation(shapes.Count, types)
        {
            Shape = Extent.Of(shape.IsEmpty ? null : Boxes.Of(shape).Known).Rounded(),
            Mean = measures.Mean is { } mean ? [.. mean.Select(Round)] : null,
            Elements = many ? null : [.. shapes.Select(s => measures.Of(s).Rounded())],
            Part = PartPlaces.Whole.Of(shape),
            Box = many ? Extent.Round(shapes.Select(s => Boxes.Of(s).Known).OfType<Kerf.Geometry.BoundingBox>()).Rounded() : null,
            FrameX = frame is { } f ? [.. f.X.Select(Round)] : null,
            FrameNormal = frame is { } g ? [.. g.Normal.Select(Round)] : null,
            Line = LineOf(selection) is { } line ? [.. line.Select(Round)] : null,
        };
        // Only what is remembered is ever asked for these, and that is seldom: most selections are only compared.
        expect._unchosen = new(() => many ? null : UnchosenOf(shapes, measures));
        expect._present = new Lazy<Present>(() => Present.Of(shapes, measures));
        return expect;
    }

    /// <summary>What a node's rule took, to be remembered or compared.</summary>
    /// <param name="kind">What it is (<see cref="Places"/>); <c>made-start</c> or <c>closed-start</c> for a run whose start the maker
    /// gave by a point, <c>closed-corner</c> for one given by edges, kept as <c>made</c> or <c>closed</c>.</param>
    /// <param name="places">The places.</param>
    /// <param name="chosen">Which was chosen.</param>
    /// <param name="others">For a run, its places had it started elsewhere or run the other way.</param>
    /// <param name="course">The curve: its edges from its start, each with whether it is run against its own way; how far along
    /// the first it starts; where on them each place is (<see cref="On"/>); and the point a distance from its start.</param>
    /// <param name="among">Where a whole curve was one of several: each there was, which was taken and the point that chose it (<see cref="Among"/>).</param>
    /// <param name="shape">The shape the places are told by: the curve's own, or the face's for meetings; null where that is
    /// nothing's.</param>
    /// <param name="of">The shape the curve's edges are of; null for a curve that was made.</param>
    public static Expectation OfPlaces(string kind, System.Collections.Generic.IReadOnlyList<Kerf.Geometry.Point3D> places, int chosen,
                                       System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<Kerf.Geometry.Point3D>> others,
                                       (System.Collections.Generic.IReadOnlyList<(Edge Edge, bool Down)> Run, double Into, System.Collections.Generic.IReadOnlyList<(int Edge, double Part)> On, Func<double, Kerf.Geometry.Point3D> At) course,
                                       (System.Collections.Generic.IReadOnlyList<double[]> All, int Chosen, Kerf.Geometry.Vector3D? Near)? among, ModelShape? shape, ModelShape? of)
    {
        var all = among is { All: var each, Chosen: var one } ? (Boxes: each.Select(b => b.Select(Round).ToArray()).ToList(), One: one) : default;
        if (all.Boxes is { Count: > MostElements } crowd)
        {
            // Beyond the most kept, those nearest the one taken, which are the ones it could be mistaken for.
            var kept = Enumerable.Range(0, crowd.Count).OrderBy(k => k == all.One ? -1 : Apart(crowd[k], crowd[all.One])).Take(MostElements).ToList();
            all = ([.. kept.Select(k => crowd[k])], 0);
        }

        static double[] At(Kerf.Geometry.Point3D p) => [Round(p.X), Round(p.Y), Round(p.Z)];
        var (placed, given) = (kind.EndsWith("-start", StringComparison.Ordinal), kind.Contains('-', StringComparison.Ordinal));
        kind = kind.Split('-')[0];
        var many = places.Count > MostElements;
        int[] run = [.. course.Run.Select((r, k) => (of is null ? k : Measures.For(of, false).IndexOf(r.Edge.AsShape())) + 1 is var n && r.Down ? -n : n)];
        // Beyond the most remembered one by one, the chosen place alone, with how many there were.
        var on = many ? [course.On[chosen]] : course.On;
        // An edge that isn't the shape's own has no number, and then none is any use.
        run = run.Contains(0) || run.Select(Math.Abs).Distinct().Count() < run.Length ? [] : run;
        var length = course.Run.Sum(r => r.Edge.Length);
        var open = run.Length > 0 && course.At(0).DistanceTo(course.At(length)) >= 1e-4;
        var corners = new System.Collections.Generic.List<double[]>();
        var along = -course.Into;
        for (var k = 0; k < run.Length + (open ? 1 : 0); k++)
        {
            corners.Add(At(course.At(along < 0 ? along + length : Math.Min(along, length))));
            along += k < run.Length ? course.Run[k].Edge.Length : 0;
        }

        return new Expectation(kind == "meetings" ? places.Count : 1, [kind])
        {
            Shape = Extent.Of(shape is null || shape.IsEmpty ? null : Boxes.Of(shape).Known).Rounded(),
            Mean = shape is not null && Measures.For(shape, false).Mean is { } mean ? [.. mean.Select(Round)] : [0, 0, 0],
            Places = many ? [At(places[chosen])] : [.. places.Select(At)],
            Chosen = chosen,
            Run = run,
            Corners = corners,
            On = [.. on.Select(o => (o.Edge, Math.Clamp(Math.Round(o.Part, 6), 0, 1)))],
            Among = all.Boxes,
            AmongChosen = all.One,
            AmongNear = among is { Near: { } near } ? [Round(near.X), Round(near.Y), Round(near.Z)] : null,
            _others = [.. others.Select(o => o.Select(At).ToArray())],
            _course = ([.. course.Run.Select(r => r.Edge.Length)], course.Into, course.At, of is null),
            _given = given,
            _placed = placed,
            _numbers = () => of is null ? [] : [.. of.Edges()],
        };
    }

    /// <summary>What a node's rule took, checked in the exported code against what the node remembers, its warning kept where it
    /// differs, as <see cref="Checked"/> keeps a selection's.</summary>
    public static void CheckedPlaces(string kind, System.Collections.Generic.IReadOnlyList<Kerf.Geometry.Point3D> places, int chosen,
                                     System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<Kerf.Geometry.Point3D>> others,
                                     (System.Collections.Generic.IReadOnlyList<(Edge Edge, bool Down)> Run, double Into, System.Collections.Generic.IReadOnlyList<(int Edge, double Part)> On, Func<double, Kerf.Geometry.Point3D> At) course,
                                     (System.Collections.Generic.IReadOnlyList<double[]> All, int Chosen, Kerf.Geometry.Vector3D? Near)? among,
                                     ModelShape? shape, ModelShape? of, Expectation then)
    {
        if (then.Differences(OfPlaces(kind, places, chosen, others, course, among, shape, of), "places") is { } difference)
        {
            Warned.Add(SelectionChanged, difference);
        }
    }

    /// <summary>
    /// How what a rule took differs from what was remembered, or null where it is shown to be the same: anything else is said,
    /// that it can't be told included, and nothing is said as a fact that isn't shown.
    /// <para>
    /// Which corner of the part a run starts at, and which way it goes, is told by its edges twice over: by their numbers
    /// (<see cref="Followed"/>), and by how the edges so numbered lie (<see cref="Lies"/>). Neither will do alone. An edit that moves
    /// the start changes the lengths and places too, so no measuring tells it; and an edit that makes the part another way may
    /// give each edge another's number. Where the numbers are lost (a hole or a rounded corner added), it is the same only
    /// where the run is plainly where it was, or its edges are in the same order and lie so and no other way.
    /// </para>
    /// <para>
    /// A meeting is the same where there are as many, it is the same one counted along the curve, and the curve, told as above, has
    /// it on the same part of its edges or, the face having moved, on the same part of the face (<see cref="Frames"/>).
    /// </para>
    /// </summary>
    private string? PlacesDiffer(Expectation now) =>
        (AmongDiffers(now), StartDiffers(now)) is var (which, start) && which is not null && start is not null ? $"{which} {start}" : which ?? start;

    // How far apart two of several are: how far the corners of the one's box would have to move to be the other's.
    private static double Apart(double[] a, double[] b) => Math.Max(Distance(a[..3], b[..3]), Distance(a[3..6], b[3..6]));

    /// <summary>
    /// Why the one of several taken now isn't the one that was taken when this was made, or that it can't be told; null where it is shown to be the same.
    /// <para>
    /// It is told by where each of them lies. First as if nothing were resized: all where they were, or all moved alike, with the point or by themselves. Then by
    /// their lengths, which no turning changes, where no two are alike. Then with all the others where they were, when the one left over is the same however it has
    /// grown or moved. Last, by which is plainly the nearest to where which was, there or scaled as the whole was: one half as near again isn't plain.
    /// </para>
    /// </summary>
    public string? AmongDiffers(Expectation now)
    {
        if (now.Among is not { Count: > 0 } today)
        {
            return null; // the only one there is, by a choice that refuses more
        }

        if (Among is not { Count: > 0 } then)
        {
            return "Which of several was taken when this was made isn't recorded, so whether it is still that one can't be told.";
        }

        const double plain = 1.5;
        var (was, at) = (then[AmongChosen], today[now.AmongChosen]);
        static string Of(double[] b) => $"about {Mm([(b[0] + b[3]) / 2, (b[1] + b[4]) / 2, (b[2] + b[5]) / 2])}, {Point([b[6]], " ")} mm long";
        var another = $"Another one is taken than when this was made: it is now the one {Of(at)}, and was the one {Of(was)}.";
        var count = then.Count == today.Count;
        static double[] Whole(System.Collections.Generic.IReadOnlyList<double[]> of) => [.. Enumerable.Range(0, 6).Select(i => i < 3 ? of.Min(b => b[i]) : of.Max(b => b[i]))];
        var (outer, outerNow) = (Whole(then), Whole(today));
        static Func<double[], double[]> Moved(double[] from, double[] to) => b => [.. Enumerable.Range(0, 6).Select(i => b[i] + to[i % 3] - from[i % 3])];
        // Carried by the point, where that moved: with the part, as a point made from it does.
        var point = AmongNear is { } p && now.AmongNear is { } q && Distance(p, q) > Frames.Fine ? Moved(p, q) : b => b;
        Func<double[], double[]>[] ways = [b => b, point, Moved(outer, outerNow)];
        if (count)
        {
            var all = ways.Where(put => then.All(b => today.Any(t => Apart(put(b), t) <= Frames.Fine)) && today.All(t => then.Any(b => Apart(put(b), t) <= Frames.Fine))).ToList();
            if (all.Count > 0)
            {
                return all.Any(put => Apart(put(was), at) <= Frames.Fine) ? null : another;
            }

            // Turned whole, each is as long as it was.
            bool Long(double[] a, double[] b) => Math.Abs(a[6] - b[6]) <= Frames.Fine + (1e-6 * a[6]);
            if (then.All(b => today.Count(t => Long(b, t)) == 1) && today.All(t => then.Count(b => Long(b, t)) == 1))
            {
                return Long(was, at) ? null : another;
            }
        }

        // The one that was taken is there still, and isn't the one taken.
        if (today.Where((t, k) => k != now.AmongChosen).Any(t => Apart(was, t) <= Frames.Fine))
        {
            return another;
        }

        if (count && then.Count > 1 && then.Where((_, k) => k != AmongChosen).All(b => today.Where((_, k) => k != now.AmongChosen).Any(t => Apart(point(b), t) <= Frames.Fine)))
        {
            return null;
        }

        // Which of the old is plainly the one taken now, and the other way about; null where none is.
        static double Size(double[] b) => Distance(b[..3], b[3..6]);
        int? Plainly(Func<double[], double[]> put)
        {
            var moved = then.Select(put).ToList();
            var near = moved.Select((b, k) => (K: k, Off: Apart(b, at))).OrderBy(x => x.Off).ToList();
            var back = today.Select((t, k) => (K: k, Off: Apart(moved[near[0].K], t))).OrderBy(x => x.Off).ToList();
            return back[0].K == now.AmongChosen && near[0].Off <= Math.Max(Size(moved[near[0].K]), Size(at)) &&
                   (near.Count == 1 || near[1].Off >= plain * near[0].Off) && (back.Count == 1 || back[1].Off >= plain * back[0].Off) ? near[0].K : null;
        }

        double[] Scaled(double[] b) => [.. Enumerable.Range(0, 6).Select(i => i % 3 is var a && outer[a + 3] - outer[a] is var wide && wide > Frames.Fine
            ? outerNow[a] + ((b[i] - outer[a]) * (outerNow[a + 3] - outerNow[a]) / wide) : b[i] + outerNow[a] - outer[a])];
        return (Plainly(point) ?? (count && then.Count > 1 ? Plainly(Scaled) : null)) is { } same ? same == AmongChosen ? null : another
            : $"Whether this is the one that was taken when this was made can't be told: it is now the one {Of(at)}, and was the one {Of(was)}.";
    }

    private string? StartDiffers(Expectation now)
    {
        var (was, is_) = (Types.Count == 1 ? Types[0] : "", now.Types.Count == 1 ? now.Types[0] : "");
        if (was == "made" && is_ == "made" || Places is not { } old || now.Places is not { } places)
        {
            return null;
        }

        if (now._given && was != is_)
        {
            return is_ == "made" ? "The curve is now open, where it was closed when this was made: it runs from its Start to its other end."
                : $"The curve is now closed, where it wasn't when this was made: it still starts where its Start says, at {Mm(places[0])}, and which way round it goes is by Swarf's rule.";
        }

        if (was == "made" || is_ == "made" || was == "meetings" != (is_ == "meetings"))
        {
            return is_ == "made" ? "The curve now starts where it was made or drawn from, not where Swarf's rule for picked edges started it when this was made."
                : $"The curve now starts at {Mm(places[now.Chosen])}, by Swarf's rule for picked edges, not where it was made or drawn from as when this was made.";
        }

        if (is_ == "meetings")
        {
            return MeetingDiffers(now, old, places);
        }

        // Another number of places: a run that closes where it was open, or the reverse.
        if (was != is_ || old.Count != places.Count)
        {
            return $"The curve is now {is_}, where it was {was} when this was made: it starts at {Mm(places[0])}, and started at {Mm(old[0])}.";
        }

        return is_ == "open" ? OpenDiffers(now, old, places) : LoopDiffers(now, old, places);
    }

    private static string Mm(double[] p) => $"{Point(p)} mm";

    private static double[] Xyz(Kerf.Geometry.Point3D p) => [p.X, p.Y, p.Z];

    private string? OpenDiffers(Expectation now, System.Collections.Generic.IReadOnlyList<double[]> old, System.Collections.Generic.IReadOnlyList<double[]> places)
    {
        var unsure = Distance(old[0], places[0]) <= Frames.Fine ? $"The curve still starts at {Mm(places[0])}, but its part has changed since this was made: whether it runs the same way along its edges can't be told."
            : $"The curve now runs from {Mm(places[0])} to {Mm(places[^1])}, where it ran from {Mm(old[0])} to {Mm(old[^1])} when this was made: whether that is the same way along its edges can't be told.";
        if (Followed(now) is not { Other: { } other } run)
        {
            return Unmoved(now, old, places) || InPlace(now, old, places) ? null : unsure;
        }

        // Given no start, the rule goes by place, so a curve just where it was is the same, whichever of the part's corners are there now.
        if (Unmoved(now, old, places) && !(now._given && run.Numbered && other && TurnedOnto(now, run.At, other)))
        {
            return null;
        }

        var (alike, alone) = Lies(now, run.At, other);
        if (!run.Numbered)
        {
            return !other && (alone || InPlace(now, old, places)) ? null : unsure;
        }

        return other && alone ? $"The curve now runs the other way along its edges: it starts at {Mm(places[0])}, the end it ended at when this was made ({Mm(old[^1])} then)."
            : other || !alike ? unsure : null;
    }

    private string? LoopDiffers(Expectation now, System.Collections.Generic.IReadOnlyList<double[]> old, System.Collections.Generic.IReadOnlyList<double[]> places)
    {
        var way = $"The loop starts where its Start says, at {Mm(places[0])}, but its part has changed since this was made: whether it goes the same way round can't be told.";
        var unsure = now._placed ? way
            : Distance(old[0], places[0]) <= Frames.Fine ? $"The loop still starts at {Mm(places[0])}, but its part has changed since this was made: whether that is the same place on the part can't be told."
            : $"The loop now starts at {Mm(places[0])}. It started at {Mm(old[0])} when this was made, and whether that is the same place on the part can't be told.";
        var over = now._given && !now._placed && TurnedOver(now);
        if (Followed(now) is not { Other: { } other } run || now._course is not { } course)
        {
            return (Unmoved(now, old, places) || InPlace(now, old, places)) && !over ? null : unsure;
        }

        // Where the place it started from is now, round the loop from where it starts now. A start part-way along an edge (a slot's
        // rounded end) moves a little along it as the part is turned or resized, and more so round one smooth edge.
        var (start, length) = (Position(course, run.At[On[0].Edge], On[0].Part, other), course.Lengths.Sum());
        var one = Run.Count == 1;
        var most = one ? length / 16 : On[0].Part == 0 && now.On[0].Part == 0 ? Frames.Fine : Math.Min(length / 100, course.Lengths[run.At[On[0].Edge]] / 4);
        var moved = !now._placed && Math.Min(start, length - start) > most; // a point goes where the maker put it
        unsure = now._given && !moved && other ? way : unsure; // the corner picked, by its edges: only its way is in doubt
        if (Unmoved(now, old, places) && !(now._given && run.Numbered && (moved || other) && TurnedOnto(now, run.At, other)))
        {
            return over ? unsure : null;
        }

        var (alike, alone) = Lies(now, run.At, other);
        if (moved || other)
        {
            return !run.Numbered || !alone || moved && one ? unsure
                : moved ? $"The loop now starts at {Mm(places[0])}: the place it started from when this was made ({Mm(old[0])} then) is now at {Mm(Xyz(course.At(start)))}."
                : $"The loop now runs the other way round from its start at {Mm(places[0])}.";
        }

        if (one ? !alike : run.Numbered ? !alike : !alone && !InPlace(now, old, places))
        {
            return unsure;
        }

        // Its edges say it is the same, and its shape that it was turned (a box whose two sides changed places): which can't be told.
        return !now._given && !Congruent(old, places) && now._others.Any(o => Congruent(old, o)) ? unsure : null;
    }

    private string? MeetingDiffers(Expectation now, System.Collections.Generic.IReadOnlyList<double[]> old, System.Collections.Generic.IReadOnlyList<double[]> places)
    {
        // Beyond the most kept one by one, only the chosen place is held.
        var (was, at) = (ChosenAt!, now.ChosenAt!);
        if (now.Count != Count)
        {
            return $"The curve now meets the face {Times(now.Count)}, not {Times(Count)} as when this was made. The place taken is at {Mm(at)}; it was at {Mm(was)}.";
        }

        // Another number is another choice, made where nobody saw this one: said whatever else is so.
        if (now.Chosen != Chosen)
        {
            return $"Which place the curve meets the face is taken has changed: it is now number {now.Chosen + 1} along the curve, at {Mm(at)}, not number {Chosen + 1}, which was at {Mm(was)} when this was made.";
        }

        if (Count <= 1 || Count > old.Count)
        {
            return null;
        }

        // The same places, and the one taken where it was; or the same places, and it is another of them.
        var still = places.All(p => old.Any(o => Distance(o, p) <= Frames.Fine)) && old.All(o => places.Any(p => Distance(o, p) <= Frames.Fine));
        var here = Distance(was, at) <= Frames.Fine;
        var followed = Followed(now);
        var (same, another) = (false, false);
        if (followed is { Other: { } other } run && now._course is { } course)
        {
            var (alike, alone) = Lies(now, run.At, other, turns: !course.Made);
            if (course.Made && (Relisted(now) || !alike))
            {
                // Typed points say nothing of which end they were typed from but by how they lie. Only the lot turned whole, curve and
                // face, is the same however far it is turned.
                alike = !still && !Relisted(now) && Turned(now, old, places);
            }

            if (run.Numbered ? alike : alone)
            {
                var length = course.Lengths.Sum();
                // Past the end of a closed curve is its start.
                var closed = Corners.Count == Run.Count;
                double Apart(double a, double b) => Math.Abs(a - b) is var d && closed ? Math.Min(d, length - d) : d;
                double[] then = [.. On.Select(o => Position(course, run.At[o.Edge], o.Part, other))], today = [.. now.On.Select(o => Position(course, o.Edge, o.Part, false))];
                int Nearest(double[] all, double to) => Enumerable.Range(0, all.Length).MinBy(i => Apart(all[i], to));
                same = Nearest(today, then[Chosen]) == now.Chosen && Nearest(then, today[now.Chosen]) == Chosen;
                // A typed curve moved so that this meeting is where another was can't be told from one that lost its first point and gained a last.
                same &= !course.Made || !old.Where((o, i) => i != Chosen && Distance(o, at) <= Frames.Fine).Any();
                var faceMoved = !(Equals(Shape, now.Shape) && Mean!.SequenceEqual(now.Mean!));
                var starts = run.At[0] == 0 && !other;
                another = !same && run.Numbered && alone && On[Chosen].Edge is var edge && run.At[edge] != now.On[now.Chosen].Edge && !(starts && faceMoved);
                // Or the face is what moved, along a curve that still starts where it did: a pin slid along the line through it is
                // entered where it was, on another part of the line.
                same = same || starts && faceMoved && Frames.Of(Shape, now.Shape, Mean, now.Mean).Any(f =>
                    Expectation.Nearest(places, f.Place(was)) == now.Chosen && Expectation.Nearest([.. old.Select(f.Place)], at) == Chosen);
                same &= !still || here;
            }
        }

        if (followed is not { Numbered: true })
        {
            // Its edges can't be followed: the same only where nothing moved, on a curve that fits itself no other way.
            same = same || still && here && followed is not { Other: true } && !FitsItself();
        }

        // Or curve and meetings all lie just where they did: then it is the place that was accepted, whatever the edges' numbers say.
        same = same || still && here && Lie(Corners, now.Corners);
        return same ? null
            : another ? $"Which place the curve meets the face is taken has changed: it is at {Mm(at)}, not the one that was at {Mm(was)} when this was made."
            : here ? $"Which place the curve meets the face is taken may have changed: it is still at {Mm(at)}, but the curve's part has changed since this was made, and whether it is the same one can't be told."
            : $"Which place the curve meets the face is taken may have changed: it is at {Mm(at)}. It was at {Mm(was)} when this was made, and whether that is the same one can't be told.";
    }

    // Whether half a typed curve's points, or more, are just where others of its points were: a comb that lost a tooth and gained
    // one, or was moved by its own pitch. Which it was can't be told.
    private bool Relisted(Expectation now) =>
        now.Corners.Where((c, k) => (k >= Corners.Count || Distance(Corners[k], c) > Frames.Fine) && Corners.Any(o => Distance(o, c) <= Frames.Fine)).Count() * 2 >= now.Corners.Count;

    // Whether the curve, the places and the face are all as far from one another as they were: everything moved or turned as one.
    private bool Turned(Expectation now, System.Collections.Generic.IReadOnlyList<double[]> old, System.Collections.Generic.IReadOnlyList<double[]> places) =>
        Corners.Count == now.Corners.Count && Congruent([.. Corners, .. old, Mean!], [.. now.Corners, .. places, now.Mean!]);

    /// <summary>
    /// Whether the edges numbered alike also lie alike (Alike), and whether they lie so and no other way (Alone, which is what a
    /// thing said as a fact needs). An edit of a size leaves each edge the way it faced, and a turn turns them all as one, so either
    /// will do; an edge given another's number faces another way. Edges that every reading fits as well, as a turned
    /// rectangle's do, are alike and not alone. A typed curve's edges are numbered as they come, whichever end they were typed
    /// from, so a turn is no reading of it (<paramref name="turns"/> false): a line given its ends the other way round would be one.
    /// </summary>
    private (bool Alike, bool Alone) Lies(Expectation now, System.Collections.Generic.IReadOnlyList<int> at, bool other, bool turns = true)
    {
        // How far the edges may be off, on the whole, in degrees: said to be alike with no more asked; at most, where no other
        // reading fits better (a polygon whose corners were dragged), nor exactly; and how plainly the others must be worse to say it as a fact.
        const double exact = 1, near = 5, most = 60, plain = 15;
        var n = Run.Count;
        if (Corners.Count == 0 || Corners.Count != now.Corners.Count)
        {
            return (false, false);
        }

        var closed = Corners.Count == n;
        if (closed && n == 1)
        {
            // One closed edge faces no way. That it runs the other way round is seen where it is in the model.
            return (true, other && Types is ["closed"] && Dot(Area(Places!), Area(now.Places!)) < 0);
        }

        double[][] then = Ways(Corners, n), today = Ways(now.Corners, n);
        double[] area = Area(Corners), areaNow = Area(now.Corners);
        double[][] Read(int from, bool back) => [.. Enumerable.Range(0, n).Select(k => back ? [.. today[(((from - k) % n) + n) % n].Select(x => -x)] : today[(from + k) % n])];
        (double Kept, double Turned) Fit(int from, bool back) => Read(from, back) is var read
            ? (Off(then, read), turns ? OffTurned(then, read, area, back ? [.. areaNow.Select(x => -x)] : areaNow) : 180) : default;
        var (kept, turned) = Fit(at[0], other);
        if (n > MostElements)
        {
            return (kept <= near || turned <= near, false); // too many to try each against each
        }

        var (keptElse, turnedElse) = (double.MaxValue, double.MaxValue);
        for (var from = 0; from < n; from++)
        {
            foreach (var back in new[] { false, true })
            {
                if (from == at[0] && back == other || !closed && from != (back ? n - 1 : 0))
                {
                    continue;
                }

                var fit = Fit(from, back);
                (keptElse, turnedElse) = (Math.Min(keptElse, fit.Kept), Math.Min(turnedElse, fit.Turned));
            }
        }

        // The best of its own kind, but not where another reading fits almost exactly and this doesn't: a loft's top, made larger and turned a
        // quarter, takes its edges' numbers from the ones they now lie nearest.
        var (best, bestElse) = (Math.Min(kept, turned), Math.Min(keptElse, turnedElse));
        var rough = best <= most && (kept <= Math.Min(most, keptElse) || turned <= Math.Min(most, turnedElse)) && bestElse > exact;
        return (best <= near || rough, kept <= plain && keptElse > 2 * kept + plain);
    }

    // Whether a run lies just where it was remembered, every corner in place, the same way round and from the same point. Then it is the
    // one that was accepted, though a hole put in the part has numbered its edges afresh; but for a part turned onto itself (below).
    private bool Unmoved(Expectation now, System.Collections.Generic.IReadOnlyList<double[]> old, System.Collections.Generic.IReadOnlyList<double[]> places) =>
        Lie(Corners, now.Corners) && Lie(old, places);

    // Whether the part, its edges numbered as they were, was turned onto itself, so that another corner has come to where the start was:
    // its middle stayed (a plate turned under a hole that stands still), or went with the turn that carries each edge onto the one that has
    // its number now. A blind hole may give a plate's edges one another's numbers just as a half turn does, but its corners move the middle.
    private bool TurnedOnto(Expectation now, System.Collections.Generic.IReadOnlyList<int> at, bool other)
    {
        var (n, count) = (Run.Count, now.Corners.Count);
        double[] Begins(int k) => now.Corners[other ? (at[k] + 1) % count : at[k]];
        double[] Ends(int k) => now.Corners[other ? at[k] : (at[k] + 1) % count];
        System.Collections.Generic.IEnumerable<double[]> then = Corners, today = Enumerable.Range(0, n).Select(Begins);
        today = count > n ? today.Append(Ends(n - 1)) : today;
        return FitsItself() && (Distance(Mean!, now.Mean!) <= Frames.Fine || Congruent([.. then, Mean!], [.. today, now.Mean!]));
    }

    // Whether the part was turned over (or mirrored), so that others of its edges are where the loop's were: the edges with the loop's old
    // numbers still make the same loop, elsewhere, and the part's middle is where the turn that took them there took it. The corner the
    // maker picked went with them, and the start is at another. A hole put in the part numbers its edges afresh too, but not so.
    private bool TurnedOver(Expectation now)
    {
        var edges = now._numbers();
        if (Corners.Count != Run.Count || Run.Any(k => Math.Abs(k) > edges.Count) || Run.Select(Math.Abs).Order().SequenceEqual(now.Run.Select(Math.Abs).Order()))
        {
            return false;
        }

        // Each corner is where an edge meets the one before it: the edges' own ways aren't asked, since a turn may leave them changed.
        double[][] Ends(int k) => [Xyz(edges[Math.Abs(k) - 1].StartPoint()), Xyz(edges[Math.Abs(k) - 1].EndPoint())];
        double[][][] ends = [.. Run.Select(Ends)];
        double[][] corners = [.. Enumerable.Range(0, ends.Length).SelectMany(k => ends[k].Where(p => ends[(k + ends.Length - 1) % ends.Length].Any(q => Distance(p, q) <= Frames.Fine)))];
        return corners.Length == Corners.Count && Congruent([.. Corners, Mean!], [.. corners, now.Mean!]);
    }

    private static bool Lie(System.Collections.Generic.IReadOnlyList<double[]> then, System.Collections.Generic.IReadOnlyList<double[]> now) =>
        then.Count > 0 && then.Count == now.Count && then.Zip(now).All(p => Distance(p.First, p.Second) <= Frames.Fine);

    // Whether the curve as it was fits itself another way: turned, or run backwards. Then where it is doesn't say which way it is.
    private bool FitsItself()
    {
        var n = Run.Count;
        if (Corners.Count == 0 || n > MostElements || Corners.Count == n && n == 1)
        {
            return true;
        }

        var closed = Corners.Count == n;
        var ways = Ways(Corners, n);
        double[] lengths = [.. Enumerable.Range(0, n).Select(k => Distance(Corners[k], Corners[(k + 1) % Corners.Count]))], area = Area(Corners);
        for (var from = 0; from < n; from++)
        {
            foreach (var back in new[] { false, true })
            {
                if (from == 0 && !back || !closed && from != (back ? n - 1 : 0))
                {
                    continue;
                }

                int At(int k) => back ? (((from - k) % n) + n) % n : (from + k) % n;
                if (Enumerable.Range(0, n).All(k => Math.Abs(lengths[k] - lengths[At(k)]) <= 2 * Frames.Fine) &&
                    OffTurned(ways, [.. Enumerable.Range(0, n).Select(k => back ? [.. ways[At(k)].Select(x => -x)] : ways[At(k)])], area, back ? [.. area.Select(x => -x)] : area) < 0.5)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The way each edge goes, from its start to its end; nothing for one that ends where it starts.
    private static double[][] Ways(System.Collections.Generic.IReadOnlyList<double[]> corners, int n) =>
        [.. Enumerable.Range(0, n).Select(k => Unit(Enumerable.Range(0, 3).Select(i => corners[(k + 1) % corners.Count][i] - corners[k][i]).ToArray()))];

    private static double[] Unit(double[] v) => Math.Sqrt(Dot(v, v)) is var size && size > 1e-9 ? [.. v.Select(x => x / size)] : [0, 0, 0];

    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

    private static double[] Cross(double[] a, double[] b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];

    // Which way a loop of places faces, as big as twice its area: the way it is seen to run anticlockwise from.
    private static double[] Area(System.Collections.Generic.IReadOnlyList<double[]> places)
    {
        var sum = new double[3];
        for (var k = 1; k + 1 < places.Count; k++)
        {
            var c = Cross([.. places[k].Zip(places[0], (a, b) => a - b)], [.. places[k + 1].Zip(places[0], (a, b) => a - b)]);
            sum = [sum[0] + c[0], sum[1] + c[1], sum[2] + c[2]];
        }

        return sum;
    }

    // How far, on the whole, some ways are off others, in degrees.
    private static double Off(double[][] a, double[][] b) => Math.Sqrt(a.Zip(b).Average(p => Math.Pow(Math.Atan2(Math.Sqrt(Dot(Cross(p.First, p.Second), Cross(p.First, p.Second))), Dot(p.First, p.Second)) * 180 / Math.PI, 2)));

    // The same once the first have been turned as one to fit: by the turn that carries one edge's way, and the way the loop faces,
    // onto the other's, tried from several of the edges. A turn never mirrors.
    private static double OffTurned(double[][] a, double[][] b, double[] areaA, double[] areaB)
    {
        static double[][]? Axes(double[] way, double[] area)
        {
            var side = Unit(Cross(Unit(area), way));
            if (Dot(way, way) < 0.5)
            {
                return null;
            }

            // A straight run faces no way: any side of it will do.
            side = Dot(side, side) > 0.5 ? side : Unit(Cross(way, Math.Abs(way[2]) < 0.7 ? [0, 0, 1] : [1, 0, 0]));
            return [way, side, Cross(way, side)];
        }

        var best = double.MaxValue;
        for (var k = 0; k < a.Length; k += Math.Max(1, a.Length / 8))
        {
            if (Axes(a[k], areaA) is { } from && Axes(b[k], areaB) is { } to)
            {
                best = Math.Min(best, Off([.. a.Select(v => Enumerable.Range(0, 3).Select(i => Enumerable.Range(0, 3).Sum(j => Dot(v, from[j]) * to[j][i])).ToArray())], b));
            }
        }

        return best;
    }

    // Whether the curve now is of the edges it was, in the order it was: where each remembered is among those now, and whether
    // it runs the other way round them. Told by their numbers; or, where something added to the part has numbered them all
    // afresh (Numbered false), by the order they are in among themselves. Null where neither tells, Other too where only the way
    // can't be told.
    private (int[] At, bool? Other, bool Numbered)? Followed(Expectation now)
    {
        int[] then = [.. Run.Select(Math.Abs)], today = [.. now.Run.Select(Math.Abs)];
        var n = then.Length;
        if (n == 0 || n != today.Length)
        {
            return null;
        }

        var numbered = then.Order().SequenceEqual(today.Order());
        if (!numbered)
        {
            static int[] Ranks(int[] run)
            {
                var sorted = run.Order().ToArray();
                return [.. run.Select(k => Array.BinarySearch(sorted, k))];
            }

            (then, today) = (Ranks(then), Ranks(today));
        }

        var from = Array.IndexOf(today, then[0]);
        int At(int k, int step) => (((from + (step * k)) % n) + n) % n;
        bool Goes(int step) => Enumerable.Range(0, n).All(k => today[At(k, step)] == then[k]);
        // Two edges end to end, or more, are in one order one way and another the other. One edge, or two that close, are not:
        // their own ways tell it, where they agree. (Of more, an edge's own way doesn't count: a tool turned before it cuts
        // gives the edge it leaves the other.)
        var open = Types is ["open"];
        if (n == 1 || n == 2 && !open)
        {
            var against = Enumerable.Range(0, n).Select(k => Run[k] > 0 != now.Run[At(k, 1)] > 0).Distinct().ToList();
            return ([.. Enumerable.Range(0, n).Select(k => At(k, 1))], against.Count == 1 ? against[0] : null, numbered);
        }

        return Goes(1) && (!open || from == 0) ? ([.. Enumerable.Range(0, n).Select(k => At(k, 1))], false, numbered)
            : Goes(-1) && (!open || from == n - 1) ? ([.. Enumerable.Range(0, n).Select(k => At(k, -1))], true, numbered)
            : null;
    }

    // How far along the curve now, from its start, a part of the way along one of its edges is: counted the way the curve went when
    // it was remembered, which may be against the way it goes now.
    private static double Position((double[] Lengths, double Into, Func<double, Kerf.Geometry.Point3D> At, bool Made) course, int edge, double part, bool other)
    {
        var length = course.Lengths.Sum();
        var at = course.Lengths.Take(edge).Sum() + ((other ? 1 - part : part) * course.Lengths[edge]) - course.Into;
        return at < -Frames.Fine ? at + length : at;
    }

    // Whether a run whose edges' numbers can't tell it is plainly the one remembered: just where it was, or nearly and nowhere near as
    // well any other way (a corner rounded), or the same shape moved. Never one that fits itself another way: that it is where it was
    // is then so of one turned round too.
    private bool InPlace(Expectation now, System.Collections.Generic.IReadOnlyList<double[]> old, System.Collections.Generic.IReadOnlyList<double[]> places)
    {
        if (FitsItself())
        {
            return false;
        }

        var by = Shift(old, places);
        var size = Enumerable.Range(1, old.Count - 1).Sum(k => Distance(old[k - 1], old[k]));
        return by <= 2 * Frames.Fine || Congruent(old, places) && !now._others.Any(o => Congruent(old, o)) || by <= size / 50 && by <= now._others.Min(o => Shift(old, o)) / 4;
    }

    // Whether two runs' places are as far from one another in each: the one moved or turned whole, by any angle.
    private static bool Congruent(System.Collections.Generic.IReadOnlyList<double[]> a, System.Collections.Generic.IReadOnlyList<double[]> b) =>
        Enumerable.Range(0, a.Count).All(i => Enumerable.Range(i + 1, a.Count - i - 1).All(j => Distance(a[i], a[j]) is var d && Math.Abs(d - Distance(b[i], b[j])) <= 2 * Frames.Fine + 1e-6 * d));

    // How far one run's places are off another's, on the whole, once moved so that their middles meet, and not turned or stretched.
    private static double Shift(System.Collections.Generic.IReadOnlyList<double[]> a, System.Collections.Generic.IReadOnlyList<double[]> b)
    {
        double[] by = [.. Enumerable.Range(0, 3).Select(i => b.Average(p => p[i]) - a.Average(p => p[i]))];
        return Math.Sqrt(a.Zip(b).Average(p => Enumerable.Range(0, 3).Sum(i => Math.Pow(p.Second[i] - p.First[i] - by[i], 2))));
    }

    private static string Times(int n) => n == 1 ? "once" : n == 2 ? "twice" : $"{n} times";

    private static int Nearest(System.Collections.Generic.IReadOnlyList<double[]> places, double[] to) =>
        Enumerable.Range(0, places.Count).MinBy(i => Distance(places[i], to));

    /// <summary>A geometry type's key, as a selector's steps and a remembered element name it ("line", "plane"):
    /// <see cref="SelectorKeys.Of(GeometryKind)"/> is this.</summary>
    public static string Key(GeometryKind type) => type.ToString().ToLowerInvariant();

    /// <summary>The warning on a selection unlike what it selected when made (C14, D6), in the graph and the exported code.</summary>
    public const string SelectionChanged = "swarf.selection-changed";

    /// <summary>
    /// A selection checked against what its selector selected when made (D6), as the node checks it: where it now differs,
    /// the node's warning, its code and words, is kept (<see cref="Warned"/>), and the selection is given back as it is. One of
    /// nothing is refused, as the node refuses it (<see cref="NothingSelected"/>). What the exported code calls where it
    /// selects (C9).
    /// </summary>
    /// <param name="axis">Whether an axis is taken from it, so that which way its line runs matters.</param>
    public static ShapeList<T> Checked<T>(ShapeList<T> selection, ModelShape shape, Expectation then, string what, bool axis = false) where T : IShape
    {
        if (selection.Count == 0)
        {
            throw NothingSelected.Of(what);
        }

        if (then.Differences(Of(selection, shape), what, axis) is { } difference)
        {
            Warned.Add(SelectionChanged, difference);
        }

        return selection;
    }

    // The line of a selection of one straight edge or one round face (Line); null for any other. Of its two ways, always the same
    // one, so what is remembered doesn't depend on which way the edge happened to be made.
    private static double[]? LineOf<T>(ShapeList<T> selection) where T : IShape
    {
        try
        {
            var axis = selection.Count != 1 ? null
                : (object)selection[0] is Edge { GeometryKind: GeometryKind.Line } edge ? Kerf.Geometry.Axis3D.Of(edge)
                : (object)selection[0] is Face { GeometryKind: GeometryKind.Cylinder or GeometryKind.Cone } face ? face.AxisOfRotation
                : (Kerf.Geometry.Axis3D?)null;
            if (axis is not { Direction: var d })
            {
                return null;
            }

            double[] way = [d.X, d.Y, d.Z];
            return way.Last(x => Math.Abs(x) > 1e-6) < 0 ? [-d.X, -d.Y, -d.Z] : way;
        }
        catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException, out var threw))
        {
            KerfFaults.Caught(e, threw, "the line of an edge or a round face, to remember which way it ran");
            return null;
        }
    }

    /// <summary>How far a line has turned (degrees), from 0 to 90: the two ways along it aren't told apart, so one turned end for end
    /// hasn't turned.</summary>
    public static double LineTurned(double[] old, double[] now) =>
        Math.Acos(Math.Clamp(Math.Abs(old[0] * now[0] + old[1] * now[1] + old[2] * now[2]), 0, 1)) * 180 / Math.PI;

    /// <summary>The X and normal of the frame (D10) of a selection of one flat face, remembered so a frame that turns warns;
    /// null for anything else. The frame is <see cref="FrameXOf"/>'s, the one rule a flat face stands for a plane by.</summary>
    public static (double[] X, double[] Normal)? FrameDirections<T>(ShapeList<T> selection) where T : IShape
    {
        if (selection.Count != 1 || (object)selection[0] is not Face face)
        {
            return null;
        }

        try
        {
            if (!face.TryGetPlane(out _))
            {
                return null;
            }

            var n = face.NormalAt(); // with the face's orientation: out of the solid
            var length = Math.Sqrt(n.X * n.X + n.Y * n.Y + n.Z * n.Z);
            var (nx, ny, nz) = (n.X / length, n.Y / length, n.Z / length);
            var (xx, xy, xz) = FrameXOf(nx, ny, nz);
            return ([xx, xy, xz], [nx, ny, nz]);
        }
        catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException, out var threw))
        {
            KerfFaults.Caught(e, threw, "a flat face's normal, to remember its frame");
            return null; // a face with no normal to speak of: nothing to remember
        }
    }

    /// <summary>
    /// The X of a flat face's frame (D10) for its unit normal: a face nearer flat than upright (|n · Z| at least cos 45°, to
    /// a hair) has the model's X dropped onto its plane; any other, Y the model's Z dropped onto it and X = Y × n. The rule
    /// <c>Planes.Frame</c> gives a face's frame by, kept here so the exported check of a remembered face turns as the app's.
    /// </summary>
    public static (double X, double Y, double Z) FrameXOf(double nx, double ny, double nz)
    {
        double xx, xy, xz;
        // A 45° face is taken as nearer flat, whatever its last bit: an exact test would turn a chamfer's frame by a right
        // angle as its size changed. Neither branch can drop its direction to nothing: on the flat side |nx| ≤ cos 45°, on
        // the upright side |nz| < cos 45°, so the dropped direction is at least cos 45° long.
        if (Math.Abs(nz) >= Math.Sqrt(0.5) - 1e-9)
        {
            (xx, xy, xz) = (1 - nx * nx, -nx * ny, -nx * nz);
        }
        else
        {
            var (yx, yy, yz) = (-nz * nx, -nz * ny, 1 - nz * nz);
            (xx, xy, xz) = (yy * nz - yz * ny, yz * nx - yx * nz, yx * ny - yy * nx);
        }

        var x = Math.Sqrt(xx * xx + xy * xy + xz * xz);
        return (xx / x, xy / x, xz / x);
    }

    /// <summary>
    /// How far a frame's X has turned in its plane (degrees) between what was remembered and now, after the old frame is
    /// carried onto the new normal by the smallest turn (D10): a part turned about Z carries its side face's frame with
    /// it, and doesn't count; a face that crosses 45°, where the frame changes rule, does. A face that now faces another
    /// way is <see cref="Faced"/>'s to catch: a half turn has no one smallest turn, so here X is compared as it stands.
    /// </summary>
    public static double Turned(double[] oldX, double[] oldNormal, double[] newX, double[] newNormal)
    {
        // The smallest turn taking the old normal to the new: about their cross product, by the angle between them.
        var (ax, ay, az) = (oldNormal[1] * newNormal[2] - oldNormal[2] * newNormal[1], oldNormal[2] * newNormal[0] - oldNormal[0] * newNormal[2],
                            oldNormal[0] * newNormal[1] - oldNormal[1] * newNormal[0]);
        var sin = Math.Sqrt(ax * ax + ay * ay + az * az);
        var cos = oldNormal[0] * newNormal[0] + oldNormal[1] * newNormal[1] + oldNormal[2] * newNormal[2];
        double[] carried;
        if (sin < 1e-9)
        {
            // Parallel, to rounding: no turn, or a half turn about any axis square to it, which flips the face (Faced says
            // so); either way X is compared as it stands.
            carried = oldX;
        }
        else
        {
            // Rodrigues' formula: v cos θ + (k × v) sin θ + k (k · v)(1 − cos θ), with k the unit axis.
            var (kx, ky, kz) = (ax / sin, ay / sin, az / sin);
            var (vx, vy, vz) = (oldX[0], oldX[1], oldX[2]);
            var (cx, cy, cz) = (ky * vz - kz * vy, kz * vx - kx * vz, kx * vy - ky * vx);
            var dot = kx * vx + ky * vy + kz * vz;
            carried = [vx * cos + cx * sin + kx * dot * (1 - cos), vy * cos + cy * sin + ky * dot * (1 - cos), vz * cos + cz * sin + kz * dot * (1 - cos)];
        }

        var c = Math.Clamp(carried[0] * newX[0] + carried[1] * newX[1] + carried[2] * newX[2], -1, 1);
        return Math.Acos(c) * 180 / Math.PI;
    }

    /// <summary>How far a face's normal has turned (degrees) between what was remembered and now: a face that now faces
    /// another way, which turns a plane or a sketch on it over and changes which side Split keeps (D10).</summary>
    public static double Faced(double[] oldNormal, double[] newNormal)
    {
        var c = Math.Clamp(oldNormal[0] * newNormal[0] + oldNormal[1] * newNormal[1] + oldNormal[2] * newNormal[2], -1, 1);
        return Math.Acos(c) * 180 / Math.PI;
    }

    /// <summary>How far a frame's X, or a face's normal, may turn before what it was made on warns (D10).</summary>
    public const double TurnAllowed = 30;

    internal static string TypeOf(Shape s)
    {
        try
        {
            return Key(s.GeometryKind);
        }
        catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException, out var threw))
        {
            KerfFaults.Caught(e, threw, "an element's kind of geometry, to remember the selection by");
            return Key(GeometryKind.Other);
        }
    }

    // -0 is written as 0, so what is remembered reads the same however it was reached. A ten-thousandth of a millimetre.
    internal static double Round(double x) => Math.Round(x, 4) is var r && r == 0 ? 0 : r;

    /// <summary>In short, for a test's message or a debugger: never stored.</summary>
    public override string ToString() =>
        // <not-exported>
        (Framed is { } frame ? $"frame={frame};" : "") +
        // </not-exported>
        (Doubt is null ? "" : $"{Doubt};") + (Missed ? "missed;" : "") + $"n={Count};t={string.Join("+", Types)}" + (Shape is { } shape ? $";shape={shape}" : "") + (Mean is { } mean ? $";mean={Join(mean)}" : "") +
        (Box is { } box ? $";box={box}" : "") + (FrameX is { } x && FrameNormal is { } n ? $";fx={Join(x)};fn={Join(n)}" : "") + (Line is { } line ? $";line={Join(line)}" : "") +
        (Elements is { } elements ? $";e={elements.Count}" : "") + (Places is { } places ? $";p={string.Join("|", places.Select(Join))}@{Chosen};r={string.Join(",", Run)};on={string.Join("|", On.Select(o => Join([o.Edge, o.Part])))};c={string.Join("|", Corners.Select(Join))}" : "") +
        (Among is { } among ? $";a={string.Join("|", among.Select(Join))}@{AmongChosen}{(AmongNear is { } near ? $"~{Join(near)}" : "")}" : "");

    internal static string Join(double[] xs) => string.Join(",", xs.Select(x => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));

    /// <summary>
    /// Why a selection now differs from what was remembered, or null if it doesn't (see <see cref="Changes"/>). Where the
    /// change fits more than one reading, naming different elements, it says that this may not be what was chosen.
    /// </summary>
    /// <param name="axis">Whether an axis is taken from the selection: then its line having turned is a change too, and so is not
    /// knowing which way it ran.</param>
    public string? Differences(Expectation now, string what, bool axis = false)
    {
        // <not-exported>
        if (Framed is not null || now.Framed is not null)
        {
            return Framed is { } was && now.Framed is { } isNow ? FrameMemory.Differences(was, isNow)
                : "What it remembers is of another kind of thing, so it can't be compared with what it takes now.";
        }

        // </not-exported>
        if (Places is not null || now.Places is not null)
        {
            return PlacesDiffer(now);
        }

        return Fresh(now, what, axis) ?? (Doubt is { } doubt ? Back(now) ? null : doubt : Missed && !Still(now)
            ? $"These may not be the {what} that were chosen: the part was changed more than once while what this selects wasn't worked out, so it couldn't be followed through those changes. Check which {what} it selects now."
            : null);
    }

    // Whether what was chosen is plainly where it was, with no motion to be guessed: every place of the part, made and looking as it was, every
    // element chosen and every one like them, and no more of any. Their sizes may differ: a hole made larger is where it was.
    private bool Still(Expectation now)
    {
        if (Elements is not { } mine || now.Elements is not { } theirs || Others is not { More: 0 } others || now.Others is not { More: 0 } today || Shape is not { } was || now.Shape is not { } box)
        {
            return Back(now);
        }

        var tolerance = Tolerance(was, box);
        return now.Count == Count && now.Types.SequenceEqual(Types) && (Part is null || now.Part is null || Part.Lies(now.Part, tolerance, sized: false)) &&
               mine.All(e => theirs.Any(n => n.Type == e.Type && Distance(n.Place, e.Place) <= tolerance && Alike(e, e.Facing, n))) &&
               others.Like.Sum(o => o.At.Count) == today.Like.Sum(o => o.At.Count) &&
               others.Like.SelectMany(o => o.At).All(o => today.Like.SelectMany(t => t.At).Any(t => Distance(o, t) <= tolerance));
    }

    // What the comparison itself finds, whatever was said before it.
    private string? Fresh(Expectation now, string what, bool axis)
    {
        if (Unclear(now) is { } unclear)
        {
            var rest = Changes(now, what, axis).Skip(1).ToList();
            return $"This may not be what was chosen: the part changed in a way that fits more than one of its {what}, so which was meant can't be told " +
                   $"({string.Join("; ", unclear.Said)}).{Since(now)}" + (rest.Count > 0 ? $" And it now selects {string.Join(", ", rest)}." : "");
        }

        return Changes(now, what, axis) is { Count: > 0 } changes ? $"This selector now selects {string.Join(", ", changes)}, unlike when it was made.{Since(now)}"
            : axis && Line is null && now.Line is not null ? "Which way its line ran when it was picked isn't recorded, so an axis taken from it can't warn if a change turns it round."
            : null;
    }

    // Whether the part and the selection on it are just as they were: every place remembered and no more like those chosen, and each element
    // where it was and of the size it was.
    private bool Back(Expectation now)
    {
        if (now.Count != Count || !now.Types.SequenceEqual(Types) || Shape is not { } was || now.Shape is not { } box)
        {
            return false;
        }

        var tolerance = Tolerance(was, box);
        bool Near(double[] a, double[] b) => Distance(a, b) <= tolerance;
        bool Way(double[]? a, double[]? b) => a is null || b is null || Distance(a, b) < 1e-3;
        return Near(was.Centre, box.Centre) && Near(was.Size, box.Size) && Way(FrameX, now.FrameX) && Way(FrameNormal, now.FrameNormal) &&
               (Part is null || now.Part is null || Part.Lies(now.Part, tolerance)) &&
               (Box is null || (now.Box is { } around && Near(Box.Centre, around.Centre) && Near(Box.Size, around.Size))) &&
               (Elements ?? []).All(e => (now.Elements ?? []).Any(n => n.Type == e.Type && Near(n.Place, e.Place) && Near(n.Size, e.Size) && Math.Abs(n.Measure - e.Measure) <= tolerance * (1 + Math.Sqrt(Math.Abs(e.Measure))))) &&
               (Others is not { } others || (now.Others is { } today && others.More == today.More && others.Like.Sum(o => o.At.Count) == today.Like.Sum(o => o.At.Count)));
    }

    // <not-exported>
    /// <summary>
    /// What is to be remembered as the next edit is made, of a selection remembered as this and worked out since as <paramref name="now"/>
    /// (C14, as proposed 24 December 2026). With nothing said of it, the same elements where they are now, with the part as it is, so
    /// that each comparison is over one edit: over several, chance comes to fit a changed part as well as the truth does. What the maker
    /// chose is as it was: how many, of which kinds, and the ways they faced and the frame and the line taken from them ran at first, so
    /// small turns still add up. With something said, that, beside all as it was: it stands until it is answered, whatever is changed next.
    /// </summary>
    /// <param name="now">The selection since.</param>
    /// <param name="said">What was said of it then; null where nothing was.</param>
    public Expectation Followed(Expectation now, string? said)
    {
        if (Places is not null || Framed is not null || now.Places is not null || now.Framed is not null)
        {
            return this;
        }

        if (said is not null)
        {
            return Doubt is null ? this with { Doubt = $"{NotAnswered}{said}", Missed = false, _present = null } : this;
        }

        if (now.Count != Count || !now.Types.SequenceEqual(Types) || now.Shape is null || now.Mean is null || now.Part is not { } part)
        {
            return this;
        }

        System.Collections.Generic.IReadOnlyList<Element>? elements = null;
        if (Elements is { } mine)
        {
            var present = now.PresentOrOwn();
            if (now.Elements is not { } theirs || theirs.Count != present.Selected.Length || Weighed(now) is not { Verdict: null, Went: { } went })
            {
                return this;
            }

            var next = theirs.ToArray();
            foreach (var (was, k) in mine.Select((e, i) => (e, Array.IndexOf(present.Selected, went.Best[i]))))
            {
                if (k < 0)
                {
                    return this;
                }

                // Where on it the ways it faced were measured, turned as they are.
                var there = was.Middle is { } middle ? was with { At = went.Forth([[.. was.At.Select((x, i) => x - middle[i])]])[0], Middle = [0, 0, 0] } : was;
                var faced = Seamed(there, went.Forth(was.Facing), present.Element(present.Selected[k]));
                next[k] = Facing(faced, next[k].Facing) is { } kept ? next[k] with { Facing = kept } : next[k];
            }

            elements = next;
        }
        else if (Box is not { } box || now.Box is not { } around || !Frames.Of(Shape, now.Shape, Mean, now.Mean).Any(f => (f with { Slack = [f.Tolerance, f.Tolerance, f.Tolerance] }).Holds(box, around)))
        {
            return this; // carried only about: measured from where it was, so that many of those add up
        }

        var followed = new Expectation(Count, Types)
        {
            Shape = now.Shape, Mean = now.Mean, Part = part.Kept, Elements = elements, Box = now.Box, Others = now.Others, FrameX = FrameX, FrameNormal = FrameNormal, Line = Line,
        };
        return followed.Equals(this) ? this : followed;

        // The ways one faced at first, taken where its part went; null where they are those it faces now, to more than can be told.
        static System.Collections.Generic.IReadOnlyList<double[]>? Facing(System.Collections.Generic.IReadOnlyList<double[]> first, System.Collections.Generic.IReadOnlyList<double[]> now) =>
            first.All(f => now.Any(n => Distance(f, n) < 3e-4)) ? null
            : [.. first.Select(f => Unit(f).Select(Round).ToArray()).OrderBy(f => f, Lexical.Instance)];
    }

    /// <summary>Of a selector put in from a copy whose original isn't there to say what its part has been through: if the part isn't as it
    /// was when this was remembered, one comparison over all of that can't be trusted, so it is said.</summary>
    public Expectation Pasted() => Doubt is not null || Places is not null || Framed is not null ? this : this with
    {
        Missed = false, Doubt = "It was pasted from a copy, and its part isn't now as it was when that was remembered. So it may select something else on it.",
    };

    /// <summary>Finds all that remembering this would take from the shape it is of.</summary>
    public void Prepare() => _ = Places is null && Framed is null ? (Others, Part?.Kept.Marks.Count) : default;

    /// <summary>How a doubt begins that was said after a change and isn't answered.</summary>
    public const string NotAnswered = "Said after an earlier change, and not answered yet: ";

    // </not-exported>
    // Where the part looks to have been turned since, that, as why another of its edges or faces is where the one chosen was.
    private string Since(Expectation now) =>
        now.Count == Count && now.Types.SequenceEqual(Types) && Elements is not null && Compared(now) is { Turned: { } turned } ? $" Its part looks to have been {turned} since." : "";

    // The comparison, where it found that the change fits more than one reading; null otherwise.
    private Verdict? Unclear(Expectation now) =>
        now.Count == Count && now.Types.SequenceEqual(Types) && Elements is not null && Compared(now) is { Ambiguous.Count: > 0 } verdict ? verdict : null;

    /// <summary>
    /// Each way a selection now differs from what was remembered, as a phrase: "5 edges instead of 4", "the circle through
    /// (9, 0, 2.5) mm in place of the one through (-3, 0, 2.5) mm". None if it doesn't. It differs (D6) when the count or
    /// the types differ; or, element by element, when the shape as it is now doesn't give the remembered elements back,
    /// or gives them back more than one way (<see cref="Compared"/>); or, for a selection of more than
    /// <see cref="MostElements"/>, when the box round it isn't what it was in any frame; or when one flat face's frame
    /// has turned.
    /// </summary>
    public System.Collections.Generic.IReadOnlyList<string> Changes(Expectation now, string what, bool axis = false)
    {
        var changes = new System.Collections.Generic.List<string>();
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
                changes.Add($"{what} spanning {Point(nowBox.Size, " × ")} mm around {Point(nowBox.Centre)} mm, not {Point(box.Size, " × ")} mm around {Point(box.Centre)} mm");
            }
        }

        // A frame that turns (D10): a face that now faces another way (flipped over, or tipped), which turns a plane or a
        // sketch on it over and changes which side Split keeps; or, facing the same way, one whose X has turned in its
        // plane once the old frame is carried onto the new normal by the smallest turn.
        if (FrameX is { } oldX && FrameNormal is { } oldN && now.FrameX is { } newX && now.FrameNormal is { } newN)
        {
            if (Faced(oldN, newN) is var faced && faced > TurnAllowed)
            {
                changes.Add($"a face that now faces another way, its normal turned by {Math.Round(faced)}° (a plane or a sketch on it turns over with it, " +
                            "and a Split on it keeps another side)");
            }
            else if (Turned(oldX, oldN, newX, newN) is var turned && turned > TurnAllowed)
            {
                changes.Add($"a face whose frame has turned by {Math.Round(turned)}° in its plane (a plane or a sketch on it turns with it)");
            }
        }

        // The line an axis is taken from, turned (D10): the axis keeps the way it was given, so a line carried past square to that in
        // one step has its axis pointing the other way along it, and nothing else may have changed that the elements could tell.
        if (axis && Line is { } oldLine && now.Line is { } newLine && LineTurned(oldLine, newLine) is var by && by >= (Types is ["line"] ? FacingAllowed : TurnAllowed) - 0.01)
        {
            changes.Add($"a line {Math.Round(by)}° from the one it was (an axis taken from it keeps the way it was given, which may now be the other way along it: check which way it points)");
        }
        else if (axis && changes.Count == 0 && Line is { } first && now.Line is { } last && Elements is not null && Weighed(now).Went is { } went &&
                 Dot(went.Forth([first])[0], last) * Dot(first, last) < -1e-6)
        {
            // Along the same line as it was, or near it, while the part went half round: the line can't tell, and what went with the part can.
            changes.Add("a line that went end for end with its part (an axis taken from it keeps the way it was given, so on the part it now runs the other way: check which way it points)");
        }

        return changes;
    }

    // <not-exported>
    /// <summary>
    /// Where a selection now differs from what was remembered, for the view to mark (D6): for each remembered element
    /// the shape as it is now doesn't give back, where it was when the selector was made (the point remembered on it, in
    /// millimetres), and what is selected now in its place (Kerf's shape, so the view draws that very one); and where the
    /// change fits more than one reading, each element it could be. None where the selection is the same, or no
    /// elements are held.
    /// </summary>
    /// <param name="now">What the selection is now.</param>
    /// <param name="selected">The selection's own edges or faces, in its order.</param>
    /// <param name="what">"edges" or "faces".</param>
    public System.Collections.Generic.IReadOnlyList<Values.Place> Where(Expectation now, System.Collections.Generic.IReadOnlyList<Shape> selected, string what)
    {
        if (ChosenAt is { } old && now.ChosenAt is { } took)
        {
            // Where a run started, or the meeting taken was, and where it is.
            static Values.Place Mark(string said, double[] p, Values.PlaceSource source) => new(said) { At = new Kerf.Geometry.Point3D(p[0], p[1], p[2]), Source = source };
            return [Mark($"where it was when this was made, {Point(old)} mm", old, Values.PlaceSource.WasSelected),
                Mark($"where it is now, {Point(took)} mm", took, Values.PlaceSource.NowSelected)];
        }

        if (now.Count != Count || !now.Types.SequenceEqual(Types) || Elements is null || Compared(now) is not { } verdict)
        {
            return [];
        }

        var kind = what[..^1];
        var places = new System.Collections.Generic.List<Values.Place>();
        var present = now.PresentOrOwn();
        foreach (var (was, could) in verdict.Ambiguous)
        {
            // Where the change fits more than one reading: where the element was, and every element it could now be.
            places.Add(Was(was, kind));
            foreach (var j in could)
            {
                var e = present.Element(j);
                places.Add(new Values.Place($"a {e.Type} {Where(e)} that the change fits as well")
                {
                    Kind = kind, Shape = present.ShapeOf(j), At = new Kerf.Geometry.Point3D(e.At[0], e.At[1], e.At[2]), Source = Values.PlaceSource.Candidate,
                });
            }
        }

        foreach (var (was, inPlace) in verdict.Pairs)
        {
            places.Add(Was(was, kind));
            if (inPlace is { } k && k < selected.Count)
            {
                var e = present.Element(present.Selected[k]);
                places.Add(new Values.Place($"the {e.Type} it selects now in its place, {Where(e)}")
                {
                    Kind = kind, Shape = selected[k], At = new Kerf.Geometry.Point3D(e.At[0], e.At[1], e.At[2]), Source = Values.PlaceSource.NowSelected,
                });
            }
        }

        return places;

        static Values.Place Was(Element was, string kind) => new($"where a {was.Type} it selected was when it was made, {Where(was)}")
        {
            Kind = kind, At = new Kerf.Geometry.Point3D(was.At[0], was.At[1], was.At[2]), Source = Values.PlaceSource.WasSelected,
        };
    }
    // </not-exported>

    // What is now, as the comparison needs it: the shape's every element of the kind where the selection was worked out
    // of a shape; else (one built in code) only the selection's own.
    private Present PresentOrOwn() => _present?.Value ?? Present.Own(this);

    /// <summary>
    /// The remembered elements compared with the shape as it is now (D6), or null where the selection is the same. First, what the part
    /// did as a whole: its places (<see cref="Part"/>) say whether it was turned or mirrored, and it is then seen as though it hadn't
    /// been (<see cref="Seen"/>). Each element is then mapped into the shape now by every frame (<see cref="Frames"/>) that could explain
    /// the rest: as it was, in millimetres; as a fraction of the shape's box, then and now; and frames that must give every element back
    /// exactly (an end, the centre or the fraction of the box kept along each axis). In a frame, each remembered element's best match is
    /// the element of the shape now like it (its type, facing the same ways) nearest the place it maps to; of several at that one place,
    /// the nearest in measure. A frame explains the change where every remembered element's best match is a different element, each
    /// exactly at its place and with its extent carried (an exact frame) or plainly the nearest (the other two; the fractions' frame
    /// holding extent along the axes it doesn't stretch), and <b>none of them was there already, unchosen</b> (<see cref="Others"/>). If
    /// no frame explains it, it differs; if those that do name the same elements, it is the same exactly when those are what is
    /// selected; if they name different elements, which was meant can't be told, and that is said.
    /// </summary>
    private Verdict? Compared(Expectation now) => Weighed(now).Verdict;

    // What a comparison came to: the verdict, and where there is nothing to say, which element each remembered one went to and how it was turned.
    private sealed record Comparison(Verdict? Verdict, (int[] Best, Func<System.Collections.Generic.IReadOnlyList<double[]>, System.Collections.Generic.IReadOnlyList<double[]>> Forth)? Went);

    private Comparison Weighed(Expectation now)
    {
        var present = now.PresentOrOwn();
        return present.Cached(this, () =>
        {
            var readings = Readings(now, present, out var doubtful);
            if (OnlyLess(now, readings) is { } same)
            {
                return new(null, (same, facing => facing));
            }

            var verdict = Verdict.Of(this, readings, out var by) ?? (doubtful.Count > 0 ? Verdict.Of(this, doubtful, out _) : null);
            // Of more look-alikes than are held, one that isn't held may be what is selected now: only where there are as many as there
            // were, or everything selected is just where it was, does nothing say so.
            verdict ??= (Others is { More: > 0 } then && LikeThese(then) != (now.Others is { } others ? LikeThese(others) : 0) && !Verdict.JustThere(this, readings[0])
                       ? new Verdict([$"what may not be what was chosen: there were {LikeThese(then) + Count} like it and are now {(now.Others is { } many ? LikeThese(many) : 0) + Count}, too many to tell which is which"], []) : null);
            return new(verdict, verdict is null && by is { } way ? ([.. way.Is.Matches.Select(m => m.Best)], facing => [.. way.Is.Frame.Turn(facing).Select(way.In.Seen.Forth)]) : null);
        });

        static int LikeThese(Unchosen others) => others.Like.Sum(o => o.At.Count) + others.More;
    }

    // Whether nothing was done but to take things away, and what was chosen is just as it was: one of several bodies gone, whose going moves
    // the ends and the middle of the box, by which one body lies where another did. Which each is now; null where that isn't so.
    private int[]? OnlyLess(Expectation now, System.Collections.Generic.IReadOnlyList<Reading> readings)
    {
        if (readings.Any(r => r.Turned is not null) || Shape is null || now.Shape is not { } box || Others is not { More: 0 } others || Part is not { } was || now._present?.Value is not { Part: { } part } present ||
            Equals(Shape, box))
        {
            return null;
        }

        var tolerance = Tolerance(Shape, box);
        if (was.Marks.Count >= PartPlaces.Most || !part.IsOf(was, tolerance))
        {
            return null;
        }

        var went = new int[Elements!.Count];
        for (var i = 0; i < went.Length; i++)
        {
            var e = Elements[i];
            var at = Array.FindIndex(present.Selected, j => present.Element(j) is var n && n.Type == e.Type && Distance(n.Place, e.Place) <= tolerance && Distance(n.Size, e.Size) <= tolerance &&
                                                            Math.Abs(n.Measure - e.Measure) <= tolerance * (1 + Math.Sqrt(Math.Abs(e.Measure))) && Alike(e, e.Facing, n));
            if (at < 0)
            {
                return null;
            }

            went[i] = present.Selected[at];
        }

        return went.Distinct().Count() == went.Length ? went : null;
    }

    // The shape as it is, seen as one turn or none leaves it, with the frames it is then compared in.
    private sealed record Reading(Seen Seen, System.Collections.Generic.IReadOnlyList<Frame> Frames, string? Turned);

    private System.Collections.Generic.IReadOnlyList<Reading> Readings(Expectation now, Present present, out System.Collections.Generic.IReadOnlyList<Reading> doubtful)
    {
        doubtful = [];
        var box = now.Shape ?? present.Shape;
        if (Shape is null || Part is not { Marks.Count: > 0 } was || present.Part is not { All.Count: > 0 } part || part.From(was, Size(Shape), Size(box)) is not { Best: { } best } laid)
        {
            // Nothing to say how it was turned: a ball, or one built in code. Its box and its corners' mean are asked.
            return [new(new Seen(present, null), Frames.Of(Shape, box, Mean, now.Mean ?? present.Mean), null)];
        }

        // The outline all back, and the box the size it was: the part went whole, and there is no other frame to it.
        bool Whole(PartPlaces.Fit fit, Extent size) => Distance(size.Size, Shape.Size) <= Tolerance(Shape, box) &&
            was.Marks.Any(m => m.Outline) && was.Marks.Select((m, i) => !m.Outline || fit.Found[i].Place == 3).All(x => x);
        best = laid.AsUnturned ?? best;
        // A turn that puts back only a few of the places there still are the like of may be chance: a part made larger, whose holes come to
        // lie where others would have. Then nothing is known of how it lies but its box and its corners' mean, and the turn may only
        // speak, never silence; nor that, where the part stretched as its box was puts more of them back.
        var known = laid.Turns.Where(t => t.Fit.Told).ToList();
        if (laid.Turns.Count > 0 && known.Count == 0 && laid.AsUnturned is null)
        {
            var stretched = part.Stretched(was, Shape.Centre, Shape.Size, box.Centre, box.Size, 10 * Tolerance(Shape, box));
            var likely = laid.Turns.Where(t => t.Fit.Back >= stretched).ToList();
            doubtful = likely.Count > 0 ? Turned(likely) : [];
            return [new(new Seen(present, null), Frames.Of(Shape, box, Mean, now.Mean ?? present.Mean), null)];
        }

        if (laid.Turns.Count == 0 || laid.AsUnturned is not null)
        {
            return [new(new Seen(present, null), Distance(best.By, [0, 0, 0]) > Tolerance(Shape, box) && Whole(best, box)
                ? [Frames.Moved(best.By, Tolerance(Shape, box))] : Frames.Of(Shape, box), null)];
        }

        return Turned(known);

        System.Collections.Generic.List<Reading> Turned(System.Collections.Generic.IReadOnlyList<(PartPlaces.Fit Fit, bool Mirrored, double Angle)> turns)
        {
            var readings = new System.Collections.Generic.List<Reading>();
            foreach (var (fit, mirrored, angle) in turns)
            {
                var seen = new Seen(present, fit.Turn);
                var by = seen.Back(fit.By);
                // The box as it would be, unturned: the same box where the turn is by quarters; else the one round the places themselves,
                // where that is what the shape's box was before.
                var unturned = seen.Quarters ? seen.Back(box)
                    : Reach(was.Marks) is { } then && Distance(then.Size, Shape.Size) <= 10 * Tolerance(Shape, box) ? Reach([.. part.All.Select(m => m with { At = seen.Back(m.At), Look = seen.Back(m.Look) })]) : null;
                readings.Add(new(seen, unturned is null || Whole(fit, unturned) ? [Frames.Moved(by, Tolerance(Shape, box))] : Frames.Of(Shape, unturned, by: by),
                    mirrored ? "mirrored" : PartPlaces.TurnWords(fit.Turn, angle).TrimEnd(',')));
            }

            return readings;
        }

        static double Size(Extent of) => Distance(of.Size, [0, 0, 0]);
    }

    private static double Tolerance(Extent then, Extent now) => Frames.Fine + 1e-6 * Math.Max(Distance(then.Size, [0, 0, 0]), Distance(now.Size, [0, 0, 0]));

    // The box round a part's places; null where one of them doesn't say how far it reaches (a curve that is no circle).
    private static Extent? Reach(System.Collections.Generic.IReadOnlyList<PartPlaces.Mark> marks) => marks.Any(m => m.Kind == "bulge") ? null
        : Extent.Spanning(marks.SelectMany(m => Enumerable.Range(0, m.Kind is "ring" or "ball" ? 3 : 1).SelectMany(i =>
        {
            var reach = m.Kind is "ring" or "ball" ? m.Size * Math.Sqrt(Math.Max(0, 1 - m.Look[i] * m.Look[i])) : 0;
            return new[] { -reach, reach }.Select(by => m.At.Select((x, k) => k == i ? x + by : x).ToArray());
        })));

    // The elements of the shape like those selected, that aren't: each told by its place and its measure.
    private static Unchosen UnchosenOf(System.Collections.Generic.IReadOnlyList<Shape> selected, Measures measures)
    {
        Element[] chosen = [.. selected.Select(measures.Of)];
        var taken = selected.Select(measures.IndexOf).ToHashSet();
        var all = new System.Collections.Generic.List<(int Of, double[] At, double From)>();
        foreach (var kind in chosen.Select((e, i) => (e, i)).GroupBy(p => p.e.Type))
        {
            // One of each way of facing: the rest of the selected would only find the same others again.
            var looks = new System.Collections.Generic.List<(Element Is, int Of)>();
            foreach (var (e, i) in kind)
            {
                if (looks.Count < 24 && !looks.Any(l => Alike(e, e.Facing, l.Is)))
                {
                    looks.Add((e, i));
                }
            }

            foreach (var j in measures.OfType(kind.Key).Index)
            {
                if (!taken.Contains(j) && measures.Element(j) is var e && looks.FindIndex(l => Alike(l.Is, l.Is.Facing, e)) is var k and >= 0)
                {
                    all.Add((looks[k].Of, [.. e.Place.Select(Round), Round(e.Measure)], Distance(e.Place, chosen[0].Place)));
                }
            }
        }

        // Of more than are held, the nearest: what the rule would most likely find next.
        return new([.. all.OrderBy(o => Round(o.From)).ThenBy(o => o.At, Lexical.Instance).Take(MostElements).GroupBy(o => o.Of).OrderBy(g => g.Key)
            .Select(g => (g.Key, (System.Collections.Generic.IReadOnlyList<double[]>)[.. g.Select(o => o.At).OrderBy(p => p, Lexical.Instance)]))], Math.Max(0, all.Count - MostElements));
    }

    // Whether two elements face the same ways (one of them as a frame turns it): as many directions, each within FacingAllowed of one of
    // the other's. One that goes all the way round faces, at the point remembered on it, whichever way its seam puts that: so the ways
    // the first faced are taken round to where the second's point is.
    private static bool Alike(Element was, System.Collections.Generic.IReadOnlyList<double[]> a, Element now)
    {
        var b = now.Facing;
        if (a.Count != b.Count)
        {
            return false;
        }

        a = Seamed(was, a, now);
        var cos = Math.Cos(FacingAllowed * Math.PI / 180);
        var used = new bool[b.Count];
        foreach (var n in a)
        {
            var k = Enumerable.Range(0, b.Count).Where(k => !used[k]).Select(k => (k, Dot: Dot(n, b[k]))).Where(x => x.Dot >= cos)
                .OrderByDescending(x => x.Dot).Select(x => (int?)x.k).FirstOrDefault();
            if (k is not { } found)
            {
                return false;
            }

            used[found] = true;
        }

        return true;
    }

    // The ways one element faced, taken round to where the point remembered on another is that goes all the way round: its seam.
    private static System.Collections.Generic.IReadOnlyList<double[]> Seamed(Element was, System.Collections.Generic.IReadOnlyList<double[]> a, Element now)
    {
        if (now.Axis is { } axis && was.Middle is not null)
        {
            double[] Arm(Element e)
            {
                double[] out_ = [.. e.At.Select((x, i) => x - e.Place[i])];
                return Unit([.. out_.Select((x, i) => x - Dot(out_, axis) * axis[i])]);
            }

            var (from, to) = (Arm(was), Arm(now));
            var (cos1, sin1) = (Dot(from, to), Dot(axis, Cross(from, to)));
            if (cos1 * cos1 + sin1 * sin1 > 0.99)
            {
                return [.. a.Select(n => Cross(axis, n) is var across ? Enumerable.Range(0, 3).Select(i => n[i] * cos1 + across[i] * sin1 + axis[i] * Dot(axis, n) * (1 - cos1)).ToArray() : n)];
            }
        }

        return a;
    }

    private static string Describe(System.Collections.Generic.IReadOnlyList<string> types) => types.Count == 0 ? "nothing" : string.Join(" and ", types);

    // Where an element is, in words, by the point remembered on it: "through (12, 0, 2.5) mm".
    private static string Where(Element e) => $"through {Point(e.At)} mm";

    // Its size, where it differs from another's: " of 20 × 20 × 0 mm"; else nothing.
    private static string Sized(Element e, Element other, double tolerance) =>
        Distance(e.Size, other.Size) > tolerance ? $" of {Point(e.Size, " × ")} mm" : "";

    // How an element changed, said where it did, with a colon before it: ": it is now 26 × 26 × 0 mm, where it was 26 × 13
    // × 0 mm; its area is now 530.93 mm², where it was 376.99 mm²". A face's measure is its area and an edge's its length;
    // where its type doesn't say which (a B-spline may be either), only its size is said.
    private static string Changed(Element e, Element was, double tolerance)
    {
        var parts = new System.Collections.Generic.List<string>();
        if (Distance(e.Size, was.Size) > tolerance)
        {
            parts.Add($"it is now {Point(e.Size, " × ")} mm, where it was {Point(was.Size, " × ")} mm");
        }

        var measure = e.Type switch
        {
            "plane" or "cylinder" or "cone" or "sphere" or "torus" or "revolution" or "extrusion" => ("area", "mm²"),
            "line" or "circle" or "ellipse" or "hyperbola" or "parabola" => ("length", "mm"),
            _ => default,
        };
        if (measure.Item1 is { } word && Math.Abs(e.Measure - was.Measure) > tolerance * (1 + Math.Sqrt(Math.Abs(was.Measure))))
        {
            parts.Add($"its {word} is now {Point([e.Measure], "")} {measure.Item2}, where it was {Point([was.Measure], "")} {measure.Item2}");
        }

        return parts.Count == 0 ? "" : ": " + string.Join("; ", parts);
    }

    internal static double Distance(double[] a, double[] b)
    {
        var (x, y, z) = (a[0] - b[0], a[1] - b[1], a[2] - b[2]);
        return Math.Sqrt(x * x + y * y + z * z);
    }

    internal static string Point(double[] p, string separator = ", ") =>
        (separator == ", " ? "(" : "") + string.Join(separator, p.Select(x => /*<*/Values.InWords.Figure(x, /*>*/(Math.Round(x, 2) is var r && r == 0 ? 0 : r).ToString(System.Globalization.CultureInfo.InvariantCulture)/*<*/, 2)/*>*/)) +
        (separator == ", " ? ")" : "");

    public bool Equals(Expectation? other) =>
        other is not null && Count == other.Count && Types.SequenceEqual(other.Types) && Equals(Shape, other.Shape) && Equals(Box, other.Box) &&
        // <not-exported>
        Equals(Framed, other.Framed) &&
        // </not-exported>
        Doubt == other.Doubt && Missed == other.Missed && (Mean is null) == (other.Mean is null) && (Mean ?? []).SequenceEqual(other.Mean ?? []) &&
        (FrameX ?? []).SequenceEqual(other.FrameX ?? []) && (FrameNormal ?? []).SequenceEqual(other.FrameNormal ?? []) &&
        (Line ?? []).SequenceEqual(other.Line ?? []) &&
        (Elements is null) == (other.Elements is null) && (Elements ?? []).SequenceEqual(other.Elements ?? []) &&
        Equals(Part, other.Part) && Equals(Others, other.Others) &&
        (Places is null) == (other.Places is null) && Chosen == other.Chosen && (Places ?? []).Count == (other.Places ?? []).Count &&
        (Places ?? []).Zip(other.Places ?? []).All(p => p.First.SequenceEqual(p.Second)) && Run.SequenceEqual(other.Run) && On.SequenceEqual(other.On) &&
        Corners.Count == other.Corners.Count && Corners.Zip(other.Corners).All(p => p.First.SequenceEqual(p.Second)) &&
        (Among is null) == (other.Among is null) && AmongChosen == other.AmongChosen && (AmongNear is null) == (other.AmongNear is null) && (AmongNear ?? []).SequenceEqual(other.AmongNear ?? []) &&
        (Among ?? []).Count == (other.Among ?? []).Count && (Among ?? []).Zip(other.Among ?? []).All(p => p.First.SequenceEqual(p.Second));

    public override int GetHashCode() => ToString().GetHashCode(StringComparison.Ordinal);

    // ----- An element as it is

    /// <summary>The largest angle, in degrees, between two directions for an element to face the same way: a face's
    /// normal, or one of an edge's faces' (D6). Wide enough for a part tipped a little, or a draft's angle eased; narrow
    /// enough that what a maker makes at different angles (a fillet's top and side, a chamfer's two edges, 45° apart, a
    /// polygon's sides) never face alike. A face tipped further faces another way, and isn't the same element.</summary>
    public const double FacingAllowed = 10;

    /// <summary>
    /// Every element of one kind (edges or faces) of one shape, measured as an element is remembered (D6), each when
    /// first asked: so a shape of thousands of edges costs only what a comparison looks at, and is measured once however
    /// many selectors of it are compared.
    /// </summary>
    private sealed class Measures
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModelShape, Measures> EdgesOf = [], FacesOf = [];

        private readonly ModelShape _shape;
        private readonly bool _faces;
        private readonly System.Threading.Lock _gate = new();
        private readonly Lazy<Shape[]> _all;
        private readonly Lazy<System.Collections.Generic.Dictionary<Shape, int>> _index;
        private readonly Lazy<ShapeGraph?> _graph;
        private readonly Lazy<double[]?> _mean;
        private readonly Lazy<Extent> _box;
        private readonly System.Collections.Generic.Dictionary<string, Typed> _ofType = [];
        private double[]?[]? _points;
        private Element?[]? _elements;

        private Measures(ModelShape shape, bool faces)
        {
            (_shape, _faces) = (shape, faces);
            _all = new(() => shape.IsEmpty ? [] : [.. (faces ? shape.Faces().AsShapes() : shape.Edges().AsShapes())]);
            _index = new(() => _all.Value.Select((s, i) => (s, i)).GroupBy(p => p.s, ShapeComparer.Same).ToDictionary(g => g.Key, g => g.First().i, ShapeComparer.Same));
            // An edge's faces, from the shape's own topology: built once for the shape.
            _graph = new(() => faces || shape.IsEmpty ? null : ShapeGraph.Of(shape.Shape));
            _mean = new(() => MeanOf(shape));
            _box = new(() => Extent.Of(shape.IsEmpty ? null : Boxes.Of(shape).Known));
        }

        public static Measures For(ModelShape shape, bool faces) => (faces ? FacesOf : EdgesOf).GetValue(shape, s => new Measures(s, faces));

        public int Count => _all.Value.Length;

        public Extent Box => _box.Value;

        public double[]? Mean => _mean.Value;

        public PartPlaces.Whole Part => PartPlaces.Whole.Of(_shape);

        public Shape ShapeOf(int j) => _all.Value[j];

        public int IndexOf(Shape s) => _index.Value.TryGetValue(s, out var j) ? j : -1;

        /// <summary>The elements of a type, by key, each with the point remembered on it: worked out once for the shape,
        /// as every search for the nearest needs them.</summary>
        public Typed OfType(string type)
        {
            lock (_gate)
            {
                if (_ofType.TryGetValue(type, out var found))
                {
                    return found;
                }
            }

            int[] index = [.. Enumerable.Range(0, Count).Where(j => TypeOf(_all.Value[j]) == type)];
            var typed = new Typed(index, [.. index.Select(Point)]);
            lock (_gate)
            {
                _ofType[type] = typed;
            }

            return typed;
        }

        /// <summary>The place an element is known by (<see cref="Element.Place"/>), alone: all a search for the nearest
        /// needs of most of the shape.</summary>
        public double[] Point(int j)
        {
            lock (_gate)
            {
                _points ??= new double[]?[Count];
                if (_points[j] is { } known)
                {
                    return known;
                }
            }

            var p = PlaceOf(_all.Value[j], _faces);
            lock (_gate)
            {
                _points[j] = p;
            }

            return p;
        }

        /// <summary>An element of the shape, whole.</summary>
        public Element Element(int j)
        {
            lock (_gate)
            {
                _elements ??= new Element?[Count];
                if (_elements[j] is { } known)
                {
                    return known;
                }
            }

            var e = Measured(_all.Value[j], Point(j));
            lock (_gate)
            {
                _elements[j] = e;
            }

            return e;
        }

        /// <summary>Any element, of this shape or not, whole.</summary>
        public Element Of(Shape s) => IndexOf(s) is var j and >= 0 ? Element(j) : Measured(s, PlaceOf(s, _faces));

        // An element as it is (D6): its type; a point on it; its box's size; its length or area; and the outward normals
        // there of a face, or of the faces an edge lies between, each once, in order.
        private Element Measured(Shape s, double[] place)
        {
            var at = PointOn(s, _faces, place);
            var size = Extent.Of(Boxes.Of(s).Known).Size;
            var point = new Kerf.Geometry.Point3D(at[0], at[1], at[2]);
            double measure = 0;
            double[]? axis = null;
            var facing = new System.Collections.Generic.List<double[]>();
            try
            {
                if (_faces)
                {
                    var face = s.As<Face>();
                    measure = face.Area;
                    facing.Add(NormalOf(face, point));
                    axis = AllRound(face) && face.AxisOfRotation is { Direction: var d } ? [d.X, d.Y, d.Z] : null;
                }
                else
                {
                    var edge = s.As<Edge>();
                    measure = edge.Length;
                    axis = (Circle(edge) ?? Seam(edge))?.Axis;
                    foreach (var f in _graph.Value?.Ancestors(s, ShapeKind.Face) ?? [])
                    {
                        facing.Add(NormalOf(f.As<Face>(), point));
                    }
                }
            }
            catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException or ArithmeticException, out var threw))
            {
                // An element Kerf can't measure (a degenerate edge) is remembered by what could be: it faces no way, so
                // nothing is like it, and a change near it warns rather than passes. A bug in Kerf is said as Kerf's (C10).
                KerfFaults.Caught(e, threw, "an element's measure and the way it faces, to remember the selection by");
                facing.Clear();
            }

            return new Element(TypeOf(s), at, size, measure, [.. facing.Select(n => n.Select(Round).ToArray()).OrderBy(n => n, Lexical.Instance)])
            {
                Middle = Distance(at, place) > 0 ? place : null, Axis = axis,
            };
        }

        // The place an element is known by, which goes with it however its part is turned, and stays where it is whatever its seam
        // does: an open edge's midpoint by length, a closed one's middle; of a face, the middle of its outline (for one all the way
        // round, on its axis). The point on it (PointOn) goes round with its seam, so it is only for a maker to look at.
        private double[] PlaceOf(Shape s, bool faces)
        {
            try
            {
                if (faces)
                {
                    return MiddleOf(s.As<Face>());
                }

                var edge = s.As<Edge>();
                if (edge.IsClosed)
                {
                    return Circle(edge)?.Centre ?? Middle([edge], out _) ?? Extent.Of(Boxes.Of(s).Known).Centre;
                }

                if (Seam(edge) is { } seam)
                {
                    return seam.Centre;
                }

                var p = edge.PositionAt(0.5);
                return [p.X, p.Y, p.Z];
            }
            catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException or ArithmeticException, out var threw))
            {
                KerfFaults.Caught(e, threw, "the middle of an element, to remember the selection by");
                return Extent.Of(Boxes.Of(s).Known).Centre;
            }
        }

        // A whole circle's middle, and the way its axis runs; null for anything else.
        private static (double[] Centre, double[] Axis)? Circle(Edge edge)
        {
            if (edge.GeometryKind != GeometryKind.Circle || !edge.TryGetCurve(out var curve, out var range) || !edge.IsClosed)
            {
                return null;
            }

            var (a, b, c) = (Xyz(curve.Evaluate(range.Minimum)), Xyz(curve.Evaluate(range.Middle)), Xyz(curve.Evaluate(range.At(0.25))));
            double[] centre = [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2];
            return (centre, Expectation.Unit(Cross([a[0] - centre[0], a[1] - centre[1], a[2] - centre[2]], [c[0] - centre[0], c[1] - centre[1], c[2] - centre[2]])));
        }

        // For a line where a round face meets itself, the middle of that face's axis beside it, and the way that runs: where on the face
        // the line is depends only on how it was made. Null for any other edge.
        private (double[] Centre, double[] Axis)? Seam(Edge edge)
        {
            if (edge.GeometryKind != GeometryKind.Line ||
                (_graph.Value?.Ancestors(edge.AsShape(), ShapeKind.Face) ?? []).Select(f => f.As<Face>()).FirstOrDefault(f => edge.IsSeam(f)) is not { AxisOfRotation: { Origin: var o, Direction: var d } })
            {
                return null;
            }

            var p = edge.PositionAt(0.5);
            var along = (p.X - o.X) * d.X + (p.Y - o.Y) * d.Y + (p.Z - o.Z) * d.Z;
            return ([o.X + along * d.X, o.Y + along * d.Y, o.Z + along * d.Z], [d.X, d.Y, d.Z]);
        }

        // Whether a face goes all the way round its axis, and so meets itself at a seam.
        private static bool AllRound(Face face) => face.GeometryKind is GeometryKind.Cylinder or GeometryKind.Cone && face.Edges().Any(e => e.IsSeam(face));

        private static double[] MiddleOf(Face face)
        {
            double[]? middle;
            if (face.GeometryKind == GeometryKind.Plane)
            {
                // Its outline alone: a hole more in a plate's top leaves the top where it was.
                middle = face.Wires().Select(w => (Middle: Middle(w.Edges(), out var length), Length: length)).OrderByDescending(w => w.Length).Select(w => w.Middle).FirstOrDefault();
            }
            else
            {
                middle = Middle(face.Edges().Where(e => !e.IsSeam(face)), out _);
                if (middle is not null && AllRound(face) && face.AxisOfRotation is { Origin: var o, Direction: var d })
                {
                    var along = (middle[0] - o.X) * d.X + (middle[1] - o.Y) * d.Y + (middle[2] - o.Z) * d.Z;
                    middle = [o.X + along * d.X, o.Y + along * d.Y, o.Z + along * d.Z];
                }
            }

            return middle ?? Extent.Of(Boxes.Of(face.AsShape()).Known).Centre;
        }

        // The middle of some edges, by their length, and how long they are; null for none.
        private static double[]? Middle(System.Collections.Generic.IEnumerable<Edge> edges, out double length)
        {
            var (sum, all) = (new double[3], 0.0);
            foreach (var edge in edges)
            {
                if (edge.IsDegenerate || !edge.TryGetCurve(out var curve, out var range) || range.IsInfinite)
                {
                    continue;
                }

                var pieces = edge.GeometryKind == GeometryKind.Line ? 1 : 16;
                var from = Xyz(curve.Evaluate(range.Minimum));
                for (var k = 1; k <= pieces; k++)
                {
                    var to = Xyz(curve.Evaluate(range.At((double)k / pieces)));
                    var by = Distance(from, to);
                    (sum, all) = ([.. sum.Select((x, i) => x + by * (from[i] + to[i]) / 2)], all + by);
                    from = to;
                }
            }

            length = all;
            return all > 0 ? [.. sum.Select(x => x / all)] : null;
        }

        // The point remembered on an element: an edge's midpoint by length; the point of a face nearest its middle. Where Kerf
        // can't find it, the middle.
        private static double[] PointOn(Shape s, bool faces, double[] place)
        {
            try
            {
                // Kerf's distance itself, not the shorthand, which would raise its warning of a nearest it couldn't prove
                // into the node's scope: any point of the face Kerf finds will do to remember it by.
                var p = !faces ? s.As<Edge>().PositionAt(0.5)
                    : Checks.Hinted(s, Kerf.Construction.ShapeFactory.VertexAt(new Kerf.Geometry.Point3D(place[0], place[1], place[2]))).TryGetValue(out var near) && near.Solutions.Length > 0
                        ? near.Solutions[0].PointOnA
                        : throw new InvalidOperationException("Kerf found no point on the face.");
                return [p.X, p.Y, p.Z];
            }
            catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException or ArithmeticException, out var threw))
            {
                KerfFaults.Caught(e, threw, "a point on an element, to remember the selection by");
                return place;
            }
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

        // A face's outward normal at a point on it: a flat face's is the same everywhere, so it needn't be found by
        // projecting the point onto the face, which is most of what measuring an element costs.
        private static double[] NormalOf(Face face, Kerf.Geometry.Point3D at) => Unit(face.GeometryKind == GeometryKind.Plane ? face.NormalAt(0.5, 0.5) : face.NormalAt(at));

        private static double[] Unit(Kerf.Geometry.Vector3D v)
        {
            var length = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
            return length > 1e-12 ? [v.X / length, v.Y / length, v.Z / length] : throw new ArithmeticException("A normal of no length.");
        }
    }

    // Elements of one type, by their places among the shape's, each with the point remembered on it.
    private sealed record Typed(int[] Index, double[][] Points)
    {
        // The points along X, as every frame asks of every other like those chosen whether one is there.
        private readonly Lazy<double[][]> _along = new(() => [.. Points.OrderBy(p => p[0])]);

        /// <summary>Whether one of the points is within so much of a place.</summary>
        public bool Has(double[] place, double near)
        {
            var points = _along.Value;
            var (low, high) = (0, points.Length);
            while (low < high)
            {
                var middle = (low + high) / 2;
                (low, high) = points[middle][0] < place[0] - near ? (middle + 1, high) : (low, middle);
            }

            for (; low < points.Length && points[low][0] <= place[0] + near; low++)
            {
                if (Distance(points[low], place) <= near)
                {
                    return true;
                }
            }

            return false;
        }
    }

    // Directions in order: by x, then y, then z, so an edge's facings read the same however its faces were found.
    private sealed class Lexical : System.Collections.Generic.IComparer<double[]>
    {
        public static Lexical Instance { get; } = new();

        public int Compare(double[]? a, double[]? b) =>
            a is null || b is null ? System.Collections.Generic.Comparer<object?>.Default.Compare(a, b)
            : a.Zip(b, (x, y) => x.CompareTo(y)).FirstOrDefault(c => c != 0);
    }

    // ----- The shape as it is now

    private sealed class Present
    {
        private readonly Measures? _measures;
        private readonly System.Collections.Generic.IReadOnlyList<Element> _own;

        private Present(Measures? measures, System.Collections.Generic.IReadOnlyList<Element> own, int[] selected, Extent shape, double[]? mean) =>
            (_measures, _own, Selected, Shape, Mean) = (measures, own, selected, shape, mean);

        // For each selected element, in the selection's order, its place among the shape's.
        public int[] Selected { get; }

        public Extent Shape { get; }

        /// <summary>The mean of the shape's vertices (<see cref="Expectation.Mean"/>); null where it has none.</summary>
        public double[]? Mean { get; }

        private int Count => _measures?.Count ?? 0;

        public Typed OfType(string type)
        {
            var own = Enumerable.Range(0, _own.Count).Where(k => _own[k].Type == type).ToList();
            if (_measures?.OfType(type) is { } typed && own.Count == 0)
            {
                return typed;
            }

            var shape = _measures?.OfType(type) ?? new Typed([], []);
            return new Typed([.. shape.Index, .. own.Select(k => Count + k)], [.. shape.Points, .. own.Select(k => _own[k].Place)]);
        }

        /// <summary>The place an element is known by.</summary>
        public double[] At(int j) => j < Count ? _measures!.Point(j) : _own[j - Count].Place;

        /// <summary>The shape's own places, all of them; null for a selection built in code.</summary>
        public PartPlaces.Whole? Part { get; private init; }

        public Element Element(int j) => j < Count ? _measures!.Element(j) : _own[j - Count];

        public Shape? ShapeOf(int j) => j < Count ? _measures!.ShapeOf(j) : null;

        private (Expectation Then, Comparison Is)? _last;
        private readonly System.Threading.Lock _gate = new();

        // A selection is compared twice over (its warning, then its marks): worked out once.
        public Comparison Cached(Expectation then, Func<Comparison> work)
        {
            lock (_gate)
            {
                if (_last is { } last && ReferenceEquals(last.Then, then))
                {
                    return last.Is;
                }
            }

            var found = work();
            lock (_gate)
            {
                _last = (then, found);
            }

            return found;
        }

        public static Present Of(System.Collections.Generic.IReadOnlyList<Shape> selected, Measures measures)
        {
            var own = new System.Collections.Generic.List<Element>();
            var at = new int[selected.Count];
            for (var k = 0; k < selected.Count; k++)
            {
                at[k] = measures.IndexOf(selected[k]);
                if (at[k] < 0)
                {
                    // Not one of the shape's own (it can't be, a selection being of its shape): compared as it is.
                    at[k] = measures.Count + own.Count;
                    own.Add(measures.Of(selected[k]));
                }
            }

            return new Present(measures, own, at, measures.Box, measures.Mean) { Part = measures.Part };
        }

        // An expectation built in code, with nothing of the shape: its own elements are all there is.
        public static Present Own(Expectation e) =>
            new(null, e.Elements ?? [], [.. Enumerable.Range(0, e.Elements?.Count ?? 0)], e.Shape ?? new Extent([0, 0, 0], [0, 0, 0]), e.Mean);
    }

    // The shape as it is, seen as though its part hadn't been turned: every place and way put back, so that what is remembered can be
    // compared with it along the axes it was measured along.
    private sealed class Seen
    {
        private readonly Present _now;
        private readonly double[][]? _back;
        private readonly System.Collections.Generic.Dictionary<string, Typed> _typed = [];
        private readonly System.Collections.Generic.Dictionary<int, Element> _elements = [];

        public Seen(Present now, double[][]? turn)
        {
            _now = now;
            // A turn by quarters is made exactly one: worked out from places as they are remembered, it is a hair off.
            Quarters = turn is null || turn.All(r => r.All(x => Math.Abs(x) < 1e-5 || Math.Abs(x) > 1 - 1e-5));
            _back = turn is null ? null : PartPlaces.Undone(Quarters ? [.. turn.Select(r => r.Select(x => Math.Round(x) + 0.0).ToArray())] : turn);
        }

        /// <summary>Whether it was turned by quarters only, so that a box is still a box.</summary>
        public bool Quarters { get; }

        public int[] Selected => _now.Selected;

        /// <summary>A way as the part was before it was turned, turned as it was.</summary>
        public double[] Forth(double[] way) => _back is null ? way : PartPlaces.Applied(PartPlaces.Undone(_back), way);

        public double[] Back(double[] p) => _back is null ? p : PartPlaces.Applied(_back, p);

        public Extent Back(Extent box) => new(Back(box.Centre), Sized(box.Size));

        // What isn't known (an extent along axes it wasn't measured along) is no number, which is never found to differ.
        private double[] Sized(double[] size) => _back is null ? size
            : Quarters ? [.. _back.Select(r => Math.Abs(r[0]) * size[0] + Math.Abs(r[1]) * size[1] + Math.Abs(r[2]) * size[2])] : [double.NaN, double.NaN, double.NaN];

        public Typed OfType(string type)
        {
            if (!_typed.TryGetValue(type, out var found))
            {
                var real = _now.OfType(type);
                _typed[type] = found = _back is null ? real : new Typed(real.Index, [.. real.Points.Select(Back)]);
            }

            return found;
        }

        /// <summary>The place an element is known by, put back.</summary>
        public double[] At(int j) => Back(_now.At(j));

        /// <summary>An element put back.</summary>
        public Element Element(int j)
        {
            if (_back is null)
            {
                return _now.Element(j);
            }

            if (!_elements.TryGetValue(j, out var found))
            {
                var e = _now.Element(j);
                _elements[j] = found = e with { At = Back(e.At), Size = Sized(e.Size), Facing = [.. e.Facing.Select(Back)], Middle = e.Middle is { } m ? Back(m) : null, Axis = e.Axis is { } a ? Back(a) : null };
            }

            return found;
        }

        /// <summary>An element as it is, for a maker to look at.</summary>
        public Element Real(int j) => _now.Element(j);
    }

    // ----- The comparison

    // What the comparison found where the selection isn't plainly the same: what to say, the pairs to mark (each remembered
    // element not given back, and what is selected in its place), and, where the change fits more than one reading, each
    // remembered element with the elements it could now be (Ambiguous).
    private sealed record Verdict(System.Collections.Generic.IReadOnlyList<string> Said, System.Collections.Generic.IReadOnlyList<(Element Was, int? InPlace)> Pairs)
    {
        /// <summary>Where frames that each explain the change name different elements: each remembered element they
        /// disagree on, with every element of the shape now that one of them names for it. Empty otherwise.</summary>
        public System.Collections.Generic.IReadOnlyList<(Element Was, System.Collections.Generic.IReadOnlyList<int> Could)> Ambiguous { get; init; } = [];

        /// <summary>How the part was turned, in words, where that is the reading this was found in.</summary>
        public string? Turned { get; init; }

        /// <summary>Whether every element remembered is selected and just where it was, or where the part took it.</summary>
        public static bool JustThere(Expectation then, Reading reading) =>
            Outcome.In(reading.Frames[0], then.Elements!, [], reading.Seen, [.. reading.Seen.Selected], reading.Frames[0].Tolerance) is { } outcome && outcome.Matches.All(m => m.Exact);

        /// <param name="then">What was remembered.</param>
        /// <param name="readings">The shape as it is, each way it may be seen.</param>
        /// <param name="by">The reading that explains the change, where there is but one answer.</param>
        public static Verdict? Of(Expectation then, System.Collections.Generic.IReadOnlyList<Reading> readings, out (Outcome Is, Reading In)? by)
        {
            by = null;
            var remembered = then.Elements!;
            var others = (then.Others?.Like ?? []).SelectMany(l => l.At.Select(p => (l.Of, At: p))).ToArray();
            var selected = readings[0].Seen.Selected.ToHashSet();
            var tolerance = readings[0].Frames[0].Tolerance;
            // Every frame is worked out, not just the first that agrees (D6, as changed with the second review of F7):
            // "any one frame will do" resolved an ambiguous change to silence.
            var outcomes = new System.Collections.Generic.List<(Outcome Is, Reading In)>();
            foreach (var reading in readings)
            {
                foreach (var frame in reading.Frames)
                {
                    // Null for a frame that must give every element back exactly, and doesn't.
                    if (Outcome.In(frame, remembered, others, reading.Seen, selected, tolerance) is { } outcome)
                    {
                        outcomes.Add((outcome, reading));
                    }
                }
            }

            var explaining = outcomes.Where(o => o.Is.Explains).ToList();
            if (explaining.Count == 0)
            {
                // Nothing explains the change: said in the frame that gives most back (in millimetres as they are, where
                // the only frames were turns that fit none of it).
                var (most, at) = outcomes.Count > 0 ? outcomes.MaxBy(o => o.Is.Kept)
                    : (Outcome.In(Frames.Kept(tolerance), remembered, others, readings[0].Seen, selected, tolerance)!, readings[0]);
                return most.Said(remembered, at.Seen) with { Turned = at.Turned };
            }

            // One that puts every element there was like those chosen, and them, just where one is now, before one that puts only some of them
            // there: a row of holes left where it was on a plate made three times as long, where as a fraction of it one lies where another was.
            var every = others.Length == 0 || then.Others!.More > 0 ? [] : explaining.Where(o => o.Is.Back(remembered, others, o.In.Seen, tolerance) == remembered.Count + others.Length).ToList();
            explaining = every.Count > 0 ? every : explaining;
            var names = explaining[0].Is.Names;
            if (explaining.All(o => o.Is.Names.SetEquals(names)))
            {
                by = explaining[0];
                // One reading: the same if it names exactly the selection; else what is selected in place of what.
                return !names.SetEquals(selected) ? explaining[0].Is.Said(remembered, explaining[0].In.Seen) with { Turned = explaining[0].In.Turned }
                    : Already(remembered, others, readings, explaining, selected, tolerance);
            }

            // Several readings, naming different elements: which was meant can't be told, so it is said, never chosen.
            var could = new System.Collections.Generic.List<(Element Was, System.Collections.Generic.IReadOnlyList<int> Could)>();
            for (var i = 0; i < remembered.Count; i++)
            {
                var named = explaining.Select(o => o.Is.Matches[i].Best).Distinct().ToList();
                if (named.Count > 1)
                {
                    could.Add((remembered[i], named));
                }
            }

            var seen = readings[0].Seen;
            var said = could.Take(3).Select(c => $"the {c.Was.Type} that was {Where(c.Was)} could now be " +
                                                   string.Join(" or ", c.Could.Select(j => "the one " + Where(seen.Real(j))))).ToList();
            if (could.Count > 3)
            {
                said.Add($"and {could.Count - 3} more");
            }

            return new Verdict(said, []) { Ambiguous = could };
        }

        // Whether, though a frame gives back just what is selected, another that gives as much of the part's like back says that one of
        // those selected was there already, unchosen: a hole suppressed as the plate is made shorter, so that its neighbour lies as far
        // from the end as it did. Which it is can't be told by the frames, so it is said.
        private static Verdict? Already(System.Collections.Generic.IReadOnlyList<Element> remembered, (int Of, double[] At)[] others, System.Collections.Generic.IReadOnlyList<Reading> readings,
                                        System.Collections.Generic.List<(Outcome Is, Reading In)> explaining, System.Collections.Generic.HashSet<int> selected, double tolerance)
        {
            if (others.Length == 0)
            {
                return null;
            }

            var most = explaining.Max(o => o.Is.Back(remembered, others, o.In.Seen, tolerance));
            foreach (var reading in readings)
            {
                (Element Is, double[] At)[] now = [.. selected.Select(j => (reading.Seen.Element(j), reading.Seen.At(j)))];
                foreach (var frame in reading.Frames.Where(f => !explaining.Any(e => ReferenceEquals(e.Is.Frame, f))))
                {
                    if (others.Any(o => frame.Place(o.At) is var place && now.Any(n => n.Is.Type == remembered[o.Of].Type && Distance(n.At, place) <= tolerance && !Chosen(frame, n.Is, n.At, o.At[3]))) &&
                        Outcome.In(frame with { Exact = false }, remembered, others, reading.Seen, selected, tolerance) is { Explains: false } outcome && outcome.Back(remembered, others, reading.Seen, tolerance) >= most)
                    {
                        return outcome.Said(remembered, reading.Seen) with { Turned = reading.Turned };
                    }
                }
            }

            return null;

            // Whether what lies there is one that was chosen, and not the other there with it: a step of a shaft made larger, and the thinner
            // step that stands on it, whose circles have one middle.
            bool Chosen(Frame frame, Element at, double[] place, double other) => remembered.Any(r => r.Type == at.Type && Distance(frame.Place(r.Place), place) <= tolerance &&
                                                                                                     Math.Abs(at.Measure - r.Measure) < Math.Abs(at.Measure - other));
        }
    }

    // One frame's answer: each remembered element's best match, whether it is selected and no other's, and whether it is
    // plainly the nearest.
    private sealed record Outcome(Frame Frame, Match[] Matches, bool[] Good, bool Explains)
    {
        public int Kept => Good.Count(g => g);

        /// <summary>The elements this frame names, one for each remembered element.</summary>
        public System.Collections.Generic.HashSet<int> Names { get; } = [.. Matches.Select(m => m.Best)];

        /// <summary>How many of the elements remembered, those that weren't chosen with them, are just where this frame puts them.</summary>
        public int Back(System.Collections.Generic.IReadOnlyList<Element> remembered, (int Of, double[] At)[] others, Seen now, double tolerance) =>
            Matches.Count(m => m.Exact) + others.Count(o => now.OfType(remembered[o.Of].Type).Has(Frame.Place(o.At), tolerance));

        public static Outcome? In(Frame frame, System.Collections.Generic.IReadOnlyList<Element> remembered, (int Of, double[] At)[] others, Seen now, System.Collections.Generic.HashSet<int> selected, double tolerance)
        {
            var matches = new Match[remembered.Count];
            for (var i = 0; i < remembered.Count; i++)
            {
                matches[i] = Match.Of(frame, remembered[i], now, selected, tolerance);
                if (frame.Exact && !matches[i].Exact)
                {
                    return null;
                }

                if (matches[i].Best >= 0 && !(frame.Exact && others.Length == 0) && Taken(frame, remembered, others, matches[i], remembered[i], now, tolerance))
                {
                    matches[i] = matches[i] with { Clear = false, Taken = true };
                }
            }

            // A frame explains the change where it carries every remembered element onto one like it, each a different
            // one, plainly (an exact frame, exactly).
            var claims = matches.Where(m => m.Best >= 0).GroupBy(m => m.Best).ToDictionary(g => g.Key, g => g.Count());
            var told = matches.Select(m => m.Best >= 0 && claims[m.Best] == 1 && !m.Taken && (frame.Exact || m.Clear)).ToArray();
            var good = matches.Select((m, i) => told[i] && selected.Contains(m.Best)).ToArray();
            return new Outcome(frame, matches, good, told.All(t => t));
        }

        // Whether the element one is matched to is as likely one that was there already and wasn't chosen: one of those is matched to it
        // too, and what was chosen isn't plainly the nearer. The hole that is left, once the one that was picked is suppressed.
        private static bool Taken(Frame frame, System.Collections.Generic.IReadOnlyList<Element> remembered, (int Of, double[] At)[] others, Match match, Element was, Seen now, double tolerance)
        {
            var (at, best) = (now.At(match.Best), now.Element(match.Best));
            var mine = Distance(match.Place, at);
            foreach (var (of, other) in others)
            {
                if (remembered[of].Type != was.Type)
                {
                    continue;
                }

                var place = frame.Place(other);
                var theirs = Distance(place, at);
                // At the very place this one was at too, their lengths or areas tell them apart.
                var plain = Distance(place, match.Place) <= tolerance
                    ? 2 * Math.Abs(best.Measure - was.Measure) + tolerance + 1e-6 * was.Measure < Math.Abs(best.Measure - other[3])
                    : 2 * mine + tolerance < theirs;
                if ((mine <= tolerance && Uncovered(frame, was, best, other, now, tolerance)) || !plain && ((mine > tolerance && Swapped(best.Measure, was.Measure, other[3])) || Match.Of(frame with { Exact = false }, remembered[of] with { At = [.. other.Take(3)], Middle = null, Measure = other[3], Size = [double.NaN, double.NaN, double.NaN] },
                                       remembered[of], now, [], tolerance).Best == match.Best))
                {
                    return true;
                }
            }

            return false;
        }

        // Whether what lies just where the one chosen did is another that was in line with it, of the very size that was, and is there no
        // more: a counterbore filled in, and the rim of the hole it was round come up to where its own was.
        private static bool Uncovered(Frame frame, Element was, Element best, double[] other, Seen now, double tolerance)
        {
            bool Same(double a, double b) => Math.Abs(a - b) <= tolerance * (1 + Math.Sqrt(Math.Abs(b)));
            if (best.Axis is not { } axis || !Same(best.Measure, other[3]) || Same(best.Measure, was.Measure))
            {
                return false;
            }

            var place = frame.Place(other);
            double[] from = [.. place.Select((x, i) => x - best.Place[i])];
            return Distance(place, best.Place) > tolerance && Math.Sqrt(Dot(Cross(from, axis), Cross(from, axis))) <= tolerance && !now.OfType(was.Type).Has(place, tolerance);
        }

        // Whether what is there now is of nothing like the size of the one chosen, and of about that of one that wasn't: a sketch's outline,
        // where a circle in it was.
        private static bool Swapped(double now, double chosen, double other)
        {
            static bool Near(double a, double b) => Math.Max(a, b) < 2 * Math.Min(a, b);
            return Near(now, other) && !Near(now, chosen);
        }

        // In words, each remembered element not given back, with what is selected in its place: a selected element no
        // element given back is matched to, the nearest the place it maps to first.
        public Verdict Said(System.Collections.Generic.IReadOnlyList<Element> remembered, Seen now)
        {
            var claimed = Matches.Where((m, i) => Good[i]).Select(m => m.Best).ToHashSet();
            var free = Enumerable.Range(0, now.Selected.Length).Where(k => !claimed.Contains(now.Selected[k])).ToList();
            var pairs = new System.Collections.Generic.List<(Element Was, int? InPlace)>();
            var said = new System.Collections.Generic.List<string>();
            foreach (var i in Enumerable.Range(0, remembered.Count).Where(i => !Good[i])
                         .OrderBy(i => free.Count == 0 ? 0 : free.Min(k => Distance(now.At(now.Selected[k]), Matches[i].Place))))
            {
                var was = remembered[i];
                int? inPlace = free.Count == 0 ? null : free.MinBy(k => Distance(now.At(now.Selected[k]), Matches[i].Place));
                if (inPlace is { } k)
                {
                    free.Remove(k);
                }

                pairs.Add((was, inPlace));
                if (inPlace is not { } j)
                {
                    said.Add($"not the {was.Type} that was {Where(was)}");
                    continue;
                }

                // Its sizes as they compare with those remembered; where it is, as a maker sees it.
                var (e, real) = (now.Element(now.Selected[j]), now.Real(now.Selected[j]));
                if (Matches[i].Best == now.Selected[j] && Matches[i].Taken)
                {
                    said.Add($"the {e.Type}{Sized(e, was, Frame.Tolerance)} {Where(real)}, where another like it was, in place of the one{Sized(was, e, Frame.Tolerance)} {Where(was)}");
                }
                else if (Matches[i].Best == now.Selected[j] && Matches[i].Rival >= 0 && AsNear(Matches[i].Place, e, was, now.Element(Matches[i].Rival)))
                {
                    // Its best match is selected, but isn't plainly the nearest: another like it is about as near.
                    said.Add($"the {e.Type} {Where(real)}, which may not be the one that was {Where(was)} (another like it, " +
                             $"{Where(now.Real(Matches[i].Rival))}, is about as near)");
                }
                else if (Matches[i].Best == now.Selected[j])
                {
                    // Its best match is selected, and nothing else like it is near: it is unclear for what changed in
                    // it, which is said (the soak, 21 November 2026: a boss's top, a ring, filled in to a disc when its
                    // bore no longer reached it, was said to have another like it about as near, and had none).
                    said.Add(Changed(e, was, Frame.Tolerance) is { Length: > 0 } changed
                        ? $"the {e.Type} {Where(real)}, which has changed since it was {Where(was)}{changed}"
                        : $"the {e.Type} {Where(real)}, which may not be the one that was {Where(was)}");
                }
                else if (Distance(real.At, was.At) <= Frame.Tolerance)
                {
                    // At the same place: only their sizes tell them apart.
                    said.Add($"the {e.Type} of {Point(e.Size, " × ")} mm {Where(real)} in place of the one of {Point(was.Size, " × ")} mm there");
                }
                else
                {
                    said.Add($"the {e.Type}{Sized(e, was, Frame.Tolerance)} {Where(real)} in place of the one{Sized(was, e, Frame.Tolerance)} {Where(was)}");
                }
            }

            return new Verdict(said.Count <= 3 ? said : [.. said.Take(3), $"and {said.Count - 3} more"], pairs);
        }

        // Whether a rival may be said to be "another like it … about as near" (the words, not whether to warn, which the
        // match decides): within twice the selected one's distance of the place, and its size within a quarter of the
        // remembered one's (or no further from it than the selected one's). A plate's top along the line from a boss's
        // top, 80 × 50 to its 26 × 26, isn't; a 7 mm hole beside a 6 mm one remembered is (the review).
        private bool AsNear(double[] place, Element best, Element was, Element rival) =>
            Distance(rival.At, place) <= 2 * Distance(best.At, place) + Frame.Tolerance &&
            (Distance(rival.Size, was.Size) <= 0.25 * Math.Sqrt(was.Size.Sum(x => x * x)) + Frame.Tolerance ||
             Distance(rival.Size, was.Size) <= Distance(best.Size, was.Size) + Frame.Tolerance);
    }

    /// <summary>
    /// A remembered element's best match in a frame (D6): of the elements of the shape now like it (its type, and facing
    /// the same ways once turned with the frame), the one nearest the place it maps to; of several at that one place, the
    /// nearest in measure, then in size, then a selected one. -1 where nothing now is like it. Size is no veto: a feature
    /// resized is still that feature, except in an exact frame, where only one whose extent is carried counts
    /// (<see cref="Frame.Carries"/>). It is <see cref="Exact"/> where it is at the place, and <see cref="Clear"/> where no
    /// other like it could be meant: along the line between the two, the place is less than half as far from the best
    /// as from the other (so what both moved by together, a change of radius, say, doesn't count), and, of two at one
    /// place, its measure is plainly the nearer.
    /// </summary>
    private sealed record Match(double[] Place, int Best, bool Exact, bool Clear)
    {
        /// <summary>Whether what it is matched to was there already, unchosen, as likely as not.</summary>
        public bool Taken { get; init; }

        public static Match Of(Frame frame, Element was, Seen now, System.Collections.Generic.HashSet<int> selected, double tolerance) => Of(frame, was, was, now, selected, tolerance);

        /// <param name="looks">The one it looks like: itself, or for one of those not chosen, of which only its place and measure are held, the chosen one it is like.</param>
        public static Match Of(Frame frame, Element was, Element looks, Seen now, System.Collections.Generic.HashSet<int> selected, double tolerance)
        {
            var place = frame.Place(was.Place);
            var facing = frame.Turn(looks.Facing);
            var typed = now.OfType(was.Type);
            var distances = new double[typed.Index.Length];
            var nearest = double.PositiveInfinity;
            for (var k = 0; k < distances.Length; k++)
            {
                distances[k] = Distance(typed.Points[k], place);
                nearest = Math.Min(nearest, distances[k]);
            }

            // Those like it, nearest first, as far as could matter: beyond four times the nearest like one's distance, no
            // other can make it unclear (along any line, the place is then plainly the nearest's), so nothing further
            // need be measured. A frame that must give it back exactly looks only at its place.
            var like = new System.Collections.Generic.List<(int j, double Distance)>();
            var reach = frame.Exact ? tolerance : 4 * nearest + 4 * tolerance;
            while (true)
            {
                like.Clear();
                foreach (var k in Enumerable.Range(0, distances.Length).Where(k => distances[k] <= reach).OrderBy(k => distances[k]))
                {
                    if (like.Count > 0 && distances[k] > 4 * like[0].Distance + 4 * tolerance)
                    {
                        break;
                    }

                    if (Alike(looks, facing, now.Element(typed.Index[k])))
                    {
                        like.Add((typed.Index[k], distances[k]));
                    }
                }

                // The nearest like it may be further than first looked: look as far as it needs.
                var needed = like.Count == 0 ? double.PositiveInfinity : 4 * like[0].Distance + 4 * tolerance;
                if (frame.Exact || needed <= reach || reach >= distances.DefaultIfEmpty(0).Max())
                {
                    break;
                }

                reach = needed;
            }

            if (like.Count == 0)
            {
                return new Match(place, -1, false, false);
            }

            var first = now.At(like[0].j);
            var size = frame.Size(was.Size);
            if (frame.Exact)
            {
                // An exact frame says how the whole part changed, so an element is given back exactly only where its extent
                // is carried too (D6, as changed with the third round of F11): a 12 mm boss's top found where a 60 × 40
                // plate's top is carried to is another face, not that one moved.
                like.RemoveAll(c => !frame.Carries(was, now.Element(c.j), tolerance));
                if (like.Count == 0)
                {
                    return new Match(place, -1, false, false);
                }

                first = now.At(like[0].j);
            }

            var best = like.Where(c => Distance(now.At(c.j), first) <= tolerance)
                .OrderBy(c => Math.Abs(now.Element(c.j).Measure - was.Measure)).ThenBy(c => Distance(now.Element(c.j).Size, size)).ThenBy(c => selected.Contains(c.j) ? 0 : 1)
                .First().j;
            var at = now.At(best);
            bool Differs(Element e) => Math.Abs(e.Measure - was.Measure) > tolerance + 1e-6 * was.Measure;
            var clear = true;
            var rival = -1;
            foreach (var (j, _) in like.Where(c => c.j != best))
            {
                var other = now.At(j);
                var apart = Distance(other, at);
                bool plain;
                if (apart <= tolerance)
                {
                    // At one place: the measure tells them apart, if plainly.
                    var (mine, theirs) = (Math.Abs(now.Element(best).Measure - was.Measure), Math.Abs(now.Element(j).Measure - was.Measure));
                    plain = 2 * mine + tolerance + 1e-6 * was.Measure < theirs;
                }
                else
                {
                    // How far along the line from the best to the other the place lies, from the best.
                    var along = Enumerable.Range(0, 3).Sum(i => (place[i] - at[i]) * (other[i] - at[i])) / apart;
                    plain = 2 * Math.Abs(along) + tolerance < Math.Abs(apart - along);
                    // Nearer, but of another size and not at the place, where one of the very size is about: which of the two moved can't be told.
                    plain = plain && !(Distance(at, place) > tolerance && Differs(now.Element(best)) && !Differs(now.Element(j)));
                }

                if (!plain)
                {
                    clear = false;
                    rival = rival < 0 ? j : rival;
                }
            }

            // The fractions' frame reads the part as stretched only where its box was: an element whose extent changed
            // along an axis it wasn't stretched along is no part of that reading (a 12 mm boss's top where a 60 × 40
            // plate's top was, on a plate made taller), so it isn't plainly that one. Along a stretched axis, size is no
            // veto: a hole keeps its size on a plate made longer. (A feature resized in place is the millimetres' frame's.)
            if (frame.Held is { } held && Enumerable.Range(0, 3).Any(i => held[i] && Math.Abs(now.Element(best).Size[i] - size[i]) > tolerance))
            {
                clear = false;
            }

            return new Match(place, best, Distance(at, place) <= tolerance, clear) { Rival = rival };
        }

        /// <summary>The first other element like it that makes the best not plainly the nearest, or -1 where none does (it
        /// is unclear for its own change of size, or plainly the nearest).</summary>
        public int Rival { get; init; } = -1;
    }

    // ----- Frames

    /// <summary>
    /// A way of carrying a place, and a size, from the shape as it was to the shape as it is (D6): p' = A p + o, and a
    /// size by A's magnitudes; a direction (a face's facing) by A's signs alone, as a feature keeps its angles when the
    /// part around it is made longer. <see cref="Exact"/> frames count only where they give every element back at a
    /// place where one like it is.
    /// </summary>
    /// <param name="Tolerance">Within this of each other, in millimetres, two places are the same place.</param>
    private sealed record Frame(double[,] A, double[] O, bool Exact, double Tolerance)
    {
        public double[] Place(double[] p)
        {
            var placed = new double[3];
            for (var i = 0; i < 3; i++)
            {
                placed[i] = A[i, 0] * p[0] + A[i, 1] * p[1] + A[i, 2] * p[2] + O[i];
            }

            return placed;
        }

        public double[] Size(double[] s) =>
            [.. Enumerable.Range(0, 3).Select(i => Math.Abs(A[i, 0]) * s[0] + Math.Abs(A[i, 1]) * s[1] + Math.Abs(A[i, 2]) * s[2])];

        /// <summary>
        /// Whether an element now has the extent a remembered one has once carried by this frame: its size along each axis
        /// as the frame carries it (unchanged along a kept end or centre, scaled by the box's ratio along a kept fraction,
        /// turned with a quarter turn), to the tolerance a place is held to; and its length or area as that extent gives it
        /// (<see cref="Measure"/>), to a band of that tolerance round its box. What an exact frame asks of a match.
        /// </summary>
        public bool Carries(Element was, Element now, double tolerance)
        {
            var size = Size(was.Size);
            if (Enumerable.Range(0, 3).Any(i => Math.Abs(now.Size[i] - size[i]) > tolerance))
            {
                return false;
            }

            return Measure(was, tolerance) is not { } measure || Math.Abs(now.Measure - measure) <= tolerance * (1 + 2 * size.Sum());
        }

        /// <summary>
        /// A remembered element's length or area once carried by this frame: as it was, where no axis it spans is scaled;
        /// a straight line's by how its box's diagonal scales; a flat face's by how the frame scales an area in its plane.
        /// Null for a curve or a curved face scaled, whose measure its box doesn't give: its extent alone is held.
        /// </summary>
        private double? Measure(Element was, double tolerance)
        {
            // How much the frame stretches each of the old axes.
            var k = Enumerable.Range(0, 3).Select(j => Math.Abs(A[0, j]) + Math.Abs(A[1, j]) + Math.Abs(A[2, j])).ToArray();
            if (Enumerable.Range(0, 3).All(j => was.Size[j] <= tolerance || Math.Abs(k[j] - 1) < 1e-9))
            {
                return was.Measure;
            }

            var length = Math.Sqrt(was.Size.Sum(s => s * s));
            if (was.Type == Key(GeometryKind.Line) && length > tolerance)
            {
                return was.Measure * Math.Sqrt(Size(was.Size).Sum(s => s * s)) / length;
            }

            if (was.Type == Key(GeometryKind.Plane) && was.Facing.Count == 1 && k.All(x => x > 1e-9))
            {
                // A flat face of normal n under a stretch K: its area times det K and the length of n divided by K.
                var n = was.Facing[0];
                return was.Measure * k[0] * k[1] * k[2] * Math.Sqrt(Enumerable.Range(0, 3).Sum(j => n[j] / k[j] * (n[j] / k[j])));
            }

            return null;
        }

        public System.Collections.Generic.IReadOnlyList<double[]> Turn(System.Collections.Generic.IReadOnlyList<double[]> facing) =>
            [.. facing.Select(n => Enumerable.Range(0, 3).Select(i => Math.Sign(A[i, 0]) * n[0] + Math.Sign(A[i, 1]) * n[1] + Math.Sign(A[i, 2]) * n[2]).ToArray())];

        /// <summary>Whether a selection's box as it was is carried onto the box it is now: each side within a hundredth
        /// of the shape's size that way (and a thousandth of a millimetre).</summary>
        public bool Holds(Extent then, Extent now)
        {
            var (at, size) = (Place(then.Centre), Size(then.Size));
            return Enumerable.Range(0, 3).All(i => Math.Abs(at[i] - now.Centre[i]) <= Slack[i] && Math.Abs(size[i] - now.Size[i]) <= Slack[i]);
        }

        /// <summary>Whether it turns the shape (a quarter turn), and doesn't only move and stretch it.</summary>
        public bool Turns => Enumerable.Range(0, 3).Any(i => A[i, i] <= 0);

        public double[] Slack { get; init; } = [Frames.Fine, Frames.Fine, Frames.Fine];

        /// <summary>For the frame of the shape's fractions, the axes it doesn't stretch (the box the same size that way):
        /// along those it reads the part as unchanged, so an element whose extent changed along one isn't plainly given
        /// back by it. Null for every other frame.</summary>
        public bool[]? Held { get; init; }
    }

    private static class Frames
    {
        // A thousandth of a millimetre: what is remembered is rounded to a ten-thousandth, and Kerf's boxes are a hair loose.
        public const double Fine = 1e-3;

        /// <summary>
        /// The frames a shape as it was and the shape as it is now are compared in (D6), the two that look for the
        /// nearest first: as it is, in millimetres; as fractions of the shape's box. Then those that must give every
        /// element back exactly: along each axis, the box's low end, its centre or its high end kept, or its fraction
        /// (one choice for each axis). But where the box's sizes are those it had in another order, and a quarter turn
        /// about its centre carries them so and the mean of the part's vertices too, the part was turned as a whole, and
        /// the turns that fit are the only frames.
        /// </summary>
        public static System.Collections.Generic.IReadOnlyList<Frame> Of(Extent? then, Extent? now, double[]? meanThen = null, double[]? meanNow = null, double[]? by = null)
        {
            var tolerance = Fine + 1e-6 * Math.Max(Length(then?.Size), Length(now?.Size));
            if (then is null || now is null)
            {
                return [Kept(tolerance)];
            }

            var slack = Enumerable.Range(0, 3).Select(i => Math.Max(Fine, now.Size[i] / 100)).ToArray();
            // A part turned a quarter as a whole: where a turn carries the box's sizes, and the mean of the part's
            // vertices too, the part was turned, and only the turns that fit are how it changed (another frame, reading
            // the turned box as one made longer and narrower, would name other elements, and the turn would no longer be
            // told). Where several fit (a part the same each way round), they are all the readings there are.
            var turns = meanThen is null ? [] : Turned(then, now, tolerance, slack);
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
            var frames = new System.Collections.Generic.List<Frame> { Moved(by ?? [0, 0, 0], tolerance) with { Slack = slack } };
            var scaled = options.Select(o => o[^1]).ToArray();
            frames.Add(Diagonal(scaled, false, tolerance) with { Slack = slack, Held = [.. scaled.Select(a => Math.Abs(a.K - 1) < 1e-9)] });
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
        public static Frame Kept(double tolerance) => Moved([0, 0, 0], tolerance);

        /// <summary>The frame that moves every place as the part was moved, looking for the nearest.</summary>
        public static Frame Moved(double[] by, double tolerance) => new(Identity(), by, false, tolerance);

        // Where the box's sizes are those it had in another order, each quarter turn about its centre that carries them so.
        private static System.Collections.Generic.List<Frame> Turned(Extent then, Extent now, double tolerance, double[] slack)
        {
            var turns = new System.Collections.Generic.List<Frame>();
            var ordered = Enumerable.Range(0, 3).All(i => Math.Abs(then.Size[i] - now.Size[i]) <= tolerance);
            foreach (var turn in ordered ? [] : QuarterTurns)
            {
                var size = Enumerable.Range(0, 3).Select(i => Math.Abs(turn[i, 0]) * then.Size[0] + Math.Abs(turn[i, 1]) * then.Size[1] + Math.Abs(turn[i, 2]) * then.Size[2]).ToArray();
                if (Enumerable.Range(0, 3).All(i => Math.Abs(size[i] - now.Size[i]) <= tolerance))
                {
                    // About the boxes' centres: p' = c1 + R (p - c0).
                    var o = Enumerable.Range(0, 3).Select(i => now.Centre[i] - (turn[i, 0] * then.Centre[0] + turn[i, 1] * then.Centre[1] + turn[i, 2] * then.Centre[2])).ToArray();
                    turns.Add(new Frame(turn, o, true, tolerance) { Slack = slack });
                }
            }

            return turns;
        }

        // Along one axis, the ways a place there may be carried: kept, its low end's, its centre's or its high end's offset,
        // and last its fraction of the box (scaled about the low end); each once.
        private static System.Collections.Generic.List<(double K, double O)> Along(Extent then, Extent now, int i, double tolerance)
        {
            var (low0, high0, low1, high1) = (then.Centre[i] - then.Size[i] / 2, then.Centre[i] + then.Size[i] / 2, now.Centre[i] - now.Size[i] / 2, now.Centre[i] + now.Size[i] / 2);
            var k = then.Size[i] > tolerance ? now.Size[i] / then.Size[i] : 1;
            var options = new System.Collections.Generic.List<(double K, double O)>();
            foreach (var option in new[] { (1.0, 0.0), (1.0, low1 - low0), (1.0, now.Centre[i] - then.Centre[i]), (1.0, high1 - high0) })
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

        private static Frame Diagonal(System.Collections.Generic.IReadOnlyList<(double K, double O)> axes, bool exact, double tolerance)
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
        private static readonly System.Collections.Generic.IReadOnlyList<double[,]> QuarterTurns = [.. Turns()];

        private static System.Collections.Generic.IEnumerable<double[,]> Turns()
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
/// A box, as an expectation holds one (D6 of docs/format-4.md): <c>centre</c>, its centre, and <c>size</c>, its extent
/// along X, Y and Z, both in millimetres. <c>{"centre": [0, 0, 5], "size": [30, 20, 10]}</c>.
/// </summary>
public sealed record Extent(double[] Centre, double[] Size)
{
    /// <summary>Kerf's box as an extent; an empty box (or none) as nothing at the origin.</summary>
    public static Extent Of(Kerf.Geometry.BoundingBox? box) =>
        box is not { IsEmpty: false } b
            ? new Extent([0, 0, 0], [0, 0, 0])
            : new Extent([b.Center.X, b.Center.Y, b.Center.Z], [b.Maximum.X - b.Minimum.X, b.Maximum.Y - b.Minimum.Y, b.Maximum.Z - b.Minimum.Z]);

    /// <summary>The box round several.</summary>
    public static Extent Round(System.Collections.Generic.IEnumerable<Kerf.Geometry.BoundingBox> boxes) =>
        Spanning(boxes.Where(b => !b.IsEmpty).SelectMany(b => new[] { new[] { b.Minimum.X, b.Minimum.Y, b.Minimum.Z }, new[] { b.Maximum.X, b.Maximum.Y, b.Maximum.Z } }));

    /// <summary>The box round some points; nothing at the origin round none.</summary>
    public static Extent Spanning(System.Collections.Generic.IEnumerable<double[]> points)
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
    public Extent Rounded() => new([.. Centre.Select(Expectation.Round)], [.. Size.Select(Expectation.Round)]);

    public bool Equals(Extent? other) => other is not null && Centre.SequenceEqual(other.Centre) && Size.SequenceEqual(other.Size);

    public override int GetHashCode() => HashCode.Combine(Centre.Length > 0 ? Centre[0] : 0, Size.Length > 0 ? Size[0] : 0);

    public override string ToString() => $"{Expectation.Join(Centre)}/{Expectation.Join(Size)}";
}

/// <summary>
/// One element a selector selected when made (D6 of docs/format-4.md), as it is: its geometry type; <c>at</c>, a point on
/// it (an edge's midpoint by length; the point of a face nearest its middle), in millimetres; <c>size</c>, its
/// box's extent along X, Y and Z, in millimetres; <c>measure</c>, its length (an edge, in millimetres) or area (a face,
/// in square millimetres); and <c>facing</c>, which ways it faces: a face's outward normal at <c>at</c>, or the outward
/// normals there of the faces an edge lies between, each once (none for a sketch's edge, which lies on no face), in
/// order. Facing is what tells the line where a fillet meets the top from the one where it meets the side, whatever the
/// radius. <c>{"type": "line", "at": [0, -10, 5], "size": [30, 0, 0], "measure": 30, "facing": [[0, -1, 0], [0, 0, 1]]}</c>.
/// </summary>
public sealed record Element(string Type, double[] At, double[] Size, double Measure, System.Collections.Generic.IReadOnlyList<double[]> Facing)
{
    /// <summary>As it is remembered: to a ten-thousandth (of a millimetre, a square millimetre, or of a direction's
    /// length).</summary>
    public Element Rounded() => new(Type, [.. At.Select(Expectation.Round)], [.. Size.Select(Expectation.Round)], Expectation.Round(Measure),
        [.. Facing.Select(n => n.Select(Expectation.Round).ToArray())])
    {
        Middle = Middle is { } middle && middle.Select(Expectation.Round).ToArray() is var m && !m.SequenceEqual(At.Select(Expectation.Round)) ? m : null,
    };

    /// <summary>
    /// The place it is known by, where that isn't <see cref="At"/>: a closed edge's middle; of a face, the middle of its outline, for one all
    /// the way round on its axis. It goes with the element however the part is turned, and doesn't go round with a seam.
    /// </summary>
    public double[]? Middle { get; init; }

    /// <summary>The place it is known by.</summary>
    public double[] Place => Middle ?? At;

    /// <summary>For one worked out now that goes all the way round, the way its axis runs: which way it faces at <see cref="At"/> depends
    /// only on where its seam is. Never stored.</summary>
    internal double[]? Axis { get; init; }

    public bool Equals(Element? other) =>
        other is not null && Type == other.Type && At.SequenceEqual(other.At) && (Middle ?? []).SequenceEqual(other.Middle ?? []) && Size.SequenceEqual(other.Size) && Measure.Equals(other.Measure) &&
        Facing.Count == other.Facing.Count && Facing.Zip(other.Facing).All(p => p.First.SequenceEqual(p.Second));

    public override int GetHashCode() => HashCode.Combine(Type, At.Length > 0 ? At[0] : 0, Measure);
}

/// <summary>
/// The elements a shape had like those selected and that weren't (C14): one selected now that was one of these was never chosen. Told by
/// the place each is known by and its length or area alone, as the rest is what makes it like the one it is like.
/// </summary>
/// <param name="Like">For each selected element that others are like, by its number from 0, those others: each its place, X, Y and Z, and then
/// its length or area.</param>
/// <param name="More">How many more there were than are held.</param>
public sealed record Unchosen(System.Collections.Generic.IReadOnlyList<(int Of, System.Collections.Generic.IReadOnlyList<double[]> At)> Like, int More)
{
    public bool Equals(Unchosen? other) => other is not null && More == other.More && Like.Count == other.Like.Count &&
        Like.Zip(other.Like).All(p => p.First.Of == p.Second.Of && p.First.At.Count == p.Second.At.Count && p.First.At.Zip(p.Second.At).All(q => q.First.SequenceEqual(q.Second)));

    public override int GetHashCode() => System.HashCode.Combine(Like.Count, More);
}

/// <summary>A selection of nothing, refused as Swarf refuses it (C14): the node's error, and the exported code's, in the same
/// words.</summary>
public static class NothingSelected
{
    /// <summary>Its code.</summary>
    public const string Code = "swarf.selects-nothing";

    /// <summary>The refusal of a selection of nothing: "edges" or "faces".</summary>
    public static Refused Of(string what) =>
        new(Code, $"These {what} are none: the selector selects nothing.",
            $"Check the steps against the solid as it is now (the shape above may have changed), or pick the {what} again in the view.");
}
// </exported>
