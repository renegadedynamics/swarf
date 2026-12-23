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
/// the frame's X and normal, so a plane or a sketch on it that turns because the model changed warns.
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
    /// For a node that remembers what its rule took and not a selection (C9, step 11 of docs/kerf-features.md): the places,
    /// in millimetres. <see cref="Types"/> says of what: <c>open</c> or <c>closed</c>, places along a run from its start;
    /// <c>meetings</c>, the places a curve meets a face, in order; <c>made</c>, with none, where there was nothing to choose; or
    /// <c>frame</c>, a frame taken from a part (<see cref="OfFrame"/>).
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

    /// <summary>What a frame taken from a part is remembered as (<see cref="OfFrame"/>).</summary>
    public const string FrameKind = "frame";

    /// <summary>How far a remembered frame's Z or X may turn, in degrees, before it is said: far less than a selection's
    /// (<see cref="TurnAllowed"/>), as what is held to the frame swings with it.</summary>
    public const double FrameTurnAllowed = 5;

    /// <summary>
    /// A frame taken from a face or an edge of a part (<c>JointFrames</c>), to be remembered or compared: <see cref="Places"/>
    /// holds its origin, then the size along its own X, Y and Z of what its origin is the middle or an end of (nothing for a circle's
    /// centre, which no size moves), then how the shape's edges lie about it (<see cref="LieOf"/>): how far they spread along its
    /// X, Y and Z, then between each two of those, then the length of them all; <see cref="FrameX"/> and
    /// <see cref="FrameNormal"/> which way it points; and <see cref="Mean"/> the middle of the shape's edges. The last two and the
    /// spread say which way round the shape is.
    /// </summary>
    public static Expectation OfFrame(Kerf.Geometry.Frame3D frame, double[] size, ModelShape shape)
    {
        var (o, x, z) = (frame.Origin, frame.XDirection, frame.ZDirection);
        var box = Extent.Of(shape.IsEmpty ? null : Boxes.Of(shape).Known);
        var (mean, along, across, length) = LieOf(shape, frame) ?? (box.Centre, new double[3], new double[3], 0);
        return new Expectation(1, [FrameKind])
        {
            Shape = box.Rounded(),
            Mean = [.. mean.Select(Round)],
            Places = [[Round(o.X), Round(o.Y), Round(o.Z)], [.. size.Select(Round)], [.. along.Select(Round)], [.. across.Select(Round)], [Round(length), 0, 0]],
            FrameX = [Direction(x.X), Direction(x.Y), Direction(x.Z)],
            FrameNormal = [Direction(z.X), Direction(z.Y), Direction(z.Z)],
        };

        // Finer than a place, as a direction is of length 1.
        static double Direction(double d) => Math.Round(d, 6) is var r && r == 0 ? 0 : r;
    }

    /// <summary>A frame checked in the exported code against what its node remembers, as <see cref="Checked"/> does a selection.</summary>
    public static void CheckedPlaces(string kind, Kerf.Geometry.Frame3D frame, double[] size, ModelShape shape, Expectation then)
    {
        if (then.Differences(OfFrame(frame, size, shape), kind) is { } difference)
        {
            Warned.Add(SelectionChanged, difference);
        }
    }

    /// <summary>
    /// How a shape's edges lie: the mean of each one's own middle, a circle's being its centre; how far those middles spread about
    /// it, in millimetres, along a frame's own X, Y and Z and between each two of them; and the length of them all. The length and
    /// the spread added up are the same however the shape is turned or mirrored, and nothing else is.
    /// <para>Not the mean of its vertices (<see cref="Mean"/> of a selection), as a hole's one vertex is wherever its cutter's seam
    /// was, so turning the cutter would move it; and without the seams themselves, for the same reason. Null for a shape with no
    /// other edge.</para>
    /// </summary>
    public static (double[] Mean, double[] Along, double[] Across, double Length)? LieOf(ModelShape shape, Kerf.Geometry.Frame3D frame)
    {
        if (shape.IsEmpty)
        {
            return null;
        }

        var graph = ShapeGraph.Of(shape.Shape);
        var (middles, length) = (new System.Collections.Generic.List<Kerf.Geometry.Point3D>(), 0.0);
        foreach (var edge in shape.Edges())
        {
            if ((graph?.Ancestors(edge.AsShape(), ShapeKind.Face) ?? []).Distinct(ShapeComparer.Same).Count() < 2)
            {
                continue; // a seam, which one face has on both its sides
            }

            middles.Add(edge.GeometryKind == GeometryKind.Circle && edge.ArcCenter is { } centre ? centre : edge.PositionAt(0.5));
            length += edge.Length;
        }

        if (middles.Count == 0)
        {
            return null;
        }

        double[] mean = [middles.Average(p => p.X), middles.Average(p => p.Y), middles.Average(p => p.Z)];
        var ways = new[] { frame.XDirection, frame.YDirection, frame.ZDirection };
        var from = middles.Select(p => ways.Select(w => (p.X - mean[0]) * w.X + (p.Y - mean[1]) * w.Y + (p.Z - mean[2]) * w.Z).ToArray()).ToList();
        double Both(int i, int j) => from.Average(p => p[i] * p[j]);
        double[] along = [Both(0, 0), Both(1, 1), Both(2, 2)];
        // Divided by how far they spread in all, so these are lengths, as everything else remembered is.
        var all = Math.Sqrt(along.Sum());
        return all <= Frames.Fine ? (mean, new double[3], new double[3], length)
            : (mean, [.. along.Select(a => a / all)], [Both(1, 2) / all, Both(0, 2) / all, Both(0, 1) / all], length);
    }

    /// <summary>
    /// How a frame now differs from the one remembered, in the part it was taken from, or null where nothing need be said. Three
    /// things pass every check of the selection itself, and each would move what is held to the frame:
    /// <list type="bullet">
    /// <item>its Z or its X has turned (<see cref="FrameTurnAllowed"/>), as the axis it is along did;</item>
    /// <item>its origin has moved on the part, as the face or the edge it is the middle or the end of was cut short
    /// (<see cref="Slid"/>): not where the part itself was made longer, and the origin went with it;</item>
    /// <item>it is where it was, and the part has been turned round it (<see cref="TurnedRound"/>).</item>
    /// </list>
    /// </summary>
    private string? FrameDiffers(Expectation now)
    {
        if (FrameX is not { } x || FrameNormal is not { } z || now.FrameX is not { } nowX || now.FrameNormal is not { } nowZ)
        {
            return null;
        }

        var said = new System.Collections.Generic.List<string>();
        if (Faced(z, nowZ) is var tipped && tipped > FrameTurnAllowed)
        {
            said.Add($"The way it points has turned by {Degrees(tipped)} in its part, as that is drawn: it now points along {Way(nowZ)}, where it pointed along {Way(z)} when this was made.");
        }
        else if (Turned(x, z, nowX, nowZ) is var spun && spun > FrameTurnAllowed)
        {
            said.Add($"Its X, where a turn is counted from, has turned by {Degrees(spun)} in its part, as that is drawn: it is now along {Way(nowX)}, where it was along {Way(x)} when this was made.");
        }

        if (Slid(now) is { } slid)
        {
            said.Add(slid);
        }

        if (said.Count == 0 && TurnedRound(now) is { } round)
        {
            said.Add(round);
        }

        return said.Count == 0 ? null : string.Join(" ", said);
    }

    private static string Degrees(double angle) => $"{(angle < 10 ? Math.Round(angle, 1) : Math.Round(angle)).ToString(System.Globalization.CultureInfo.InvariantCulture)}°";

    // A direction as a maker reads it: a shape's own X, Y or Z where it is one.
    private static string Way(double[] d) =>
        Enumerable.Range(0, 3).Where(i => Math.Abs(d[i]) > 1 - 1e-6).Select(i => (d[i] > 0 ? "+" : "−") + "XYZ"[i]).FirstOrDefault() ?? Point(d);

    // Whether the origin has moved on the part because what it is the middle or an end of was made longer or shorter. Along an axis
    // where that size is what it was, the origin went where the whole face or edge went, which is what a frame is for. Where the
    // part was resized, the origin is where it was from one of the part's sides, from its middle, or at the same part of the way.
    private string? Slid(Expectation now)
    {
        if (Places is not [var at, var size, ..] || now.Places is not [var atNow, var sizeNow, ..] || Shape is not { } was || now.Shape is not { } after)
        {
            return null;
        }

        // Measured along the frame's own ways, so tilting the part changes no size; then which of the part's X, Y and Z a change is along.
        double[][] ways = [now.FrameX!, Cross(now.FrameNormal!, now.FrameX!), now.FrameNormal!];
        var by = new double[3];
        for (var i = 0; i < 3; i++)
        {
            if (Enumerable.Range(0, 3).Sum(k => Math.Abs((sizeNow[k] - size[k]) * ways[k][i])) <= Frames.Fine)
            {
                continue;
            }

            var (from, fromNow, grew) = (at[i] - was.Centre[i], atNow[i] - after.Centre[i], (after.Size[i] - was.Size[i]) / 2);
            double[] kept = [atNow[i] - at[i], fromNow - from, fromNow - from + grew, fromNow - from - grew, was.Size[i] > Frames.Fine ? fromNow - from * after.Size[i] / was.Size[i] : double.MaxValue];
            by[i] = kept.Min(Math.Abs);
        }

        var moved = Math.Sqrt(by.Sum(b => b * b));
        return moved <= 2 * Frames.Fine ? null
            : $"Its origin has moved {Point([moved], "")} mm on its part, as what it is the middle or the end of is now {Long(sizeNow)}, where it was {Long(size)} when this was made.";

        static string Long(double[] size) => size.Where(s => s > Frames.Fine).ToArray() is { Length: > 0 } some ? $"{Point(some, " × ")} mm{(some.Length == 1 ? " long" : "")}" : "a point";
    }

    // Whether the shape lies about its frame another way round than it did, the frame itself having kept its ways: a lid turned over
    // where it is drawn, whose top is now the face that was its bottom. A shape that is the same either way up can't say. Told by
    // where the middle of its edges is in its box, and by the box's own sizes, read in each of the ways a box can be turned or
    // mirrored: said where one of those fits what is there now plainly better than the shape as it was does.
    private string? TurnedRound(Expectation now)
    {
        if (Shape is not { } was || now.Shape is not { } after || Mean is not { } mean || now.Mean is not { } meanNow)
        {
            return null;
        }

        // The same shape to every measure that turning it leaves alone, lying another way about the frame: turned by whatever angle, or
        // mirrored, and the frame not with it. This is told exactly.
        var turned = Rigid(now) && !LiesAsItDid(now);
        if (Rigid(now) && !turned)
        {
            return null;
        }

        static double[] Lean(double[] mean, Extent box) => [.. Enumerable.Range(0, 3).Select(i => box.Size[i] > Frames.Fine ? (mean[i] - box.Centre[i]) / box.Size[i] : 0)];
        static double Stretch(double a, double b) => Math.Abs(Math.Log(Math.Max(a, Frames.Fine) / Math.Max(b, Frames.Fine)));
        var (lean, leanNow) = (Lean(mean, was), Lean(meanNow, after));
        // How far the shape now is from the shape as it was, read with its axes in this order and these of them the other way.
        double Off(int[] order, int back) => Enumerable.Range(0, 3).Sum(i => Math.Abs(leanNow[i] - ((back >> i & 1) == 0 ? 1 : -1) * lean[order[i]]) + Stretch(after.Size[i], was.Size[order[i]]) / 4);
        int[] asItWas = [0, 1, 2];
        var still = Off(asItWas, 0);
        if (still < 5e-4 && !turned)
        {
            return null; // to rounding, as it was
        }

        int[][] orders = [asItWas, [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]];
        var (fits, best, flips) = orders.SelectMany(o => Enumerable.Range(0, 8).Select(b => (Off(o, b), o, b))).MinBy(t => t.Item1);
        // Turned over and made longer as well: the part it was made longer by says nothing of which way round it is.
        var longer = ReferenceEquals(best, asItWas) ? Enumerable.Range(0, 3).Sum(i => Stretch(after.Size[i], was.Size[i])) / 4 : 0;
        if (!turned && (still - longer < 5e-4 || fits - longer >= (still - longer) / 2))
        {
            return null;
        }

        // Said by what a maker can see: the side most of it was towards, or else its sizes.
        var quarter = fits - longer < 5e-4 || !turned; // else by some angle between, whose sizes alone are told
        var most = Enumerable.Range(0, 3).MaxBy(i => Math.Abs(lean[i]));
        var to = Array.IndexOf(best, most);
        var side = lean[most] > 0;
        var sideNow = (flips >> to & 1) == 0 ? side : !side;
        var seen = quarter && Math.Abs(lean[most]) > 5e-4 && (to != most || side != sideNow)
            ? $"more of it was towards its {Side(side, most)} side, and more is now towards its {Side(sideNow, to)} side"
            : $"it was {Point(was.Size, " × ")} mm, and is now {Point(after.Size, " × ")} mm";
        return $"Its part may have been turned round, turned over or mirrored where it is drawn: {seen}. This points as it did, so it may be on another side of the part, or the other way round on it.";

        static string Side(bool plus, int axis) => (plus ? "+" : "−") + "XYZ"[axis];
    }

    // To rounding of what is remembered, over a shape of this many millimetres of edges.
    private static bool Near(double a, double b, double length) => Math.Abs(a - b) <= 5 * Frames.Fine + 1e-6 * length;

    // Whether the shape is the one remembered however it is turned: its edges as long in all, and as far spread.
    private bool Rigid(Expectation now) =>
        Places is [_, _, var along, _, [var length, ..]] && now.Places is [_, _, var alongNow, _, [var lengthNow, ..]] && length > Frames.Fine &&
        Near(length, lengthNow, length) && Near(along.Sum(), alongNow.Sum(), length);

    // Whether the shape lies about its frame as it did: its edges spread as far along each of the frame's own ways, and their middle is
    // where it was from the frame's origin along each.
    private bool LiesAsItDid(Expectation now)
    {
        if (Places is not [var at, _, var along, var across, [var length, ..]] || now.Places is not [var atNow, _, var alongNow, var acrossNow, _])
        {
            return true;
        }

        var (from, fromNow) = (From(this, at), From(now, atNow));
        return Enumerable.Range(0, 3).All(i => Near(along[i], alongNow[i], length) && Near(across[i], acrossNow[i], length) && Near(from[i], fromNow[i], length));

        static double[] From(Expectation e, double[] origin)
        {
            var (x, z, m) = (e.FrameX!, e.FrameNormal!, e.Mean!);
            double[] d = [m[0] - origin[0], m[1] - origin[1], m[2] - origin[2]];
            double Along(double[] way) => d[0] * way[0] + d[1] * way[1] + d[2] * way[2];
            return [Along(x), Along(Cross(z, x)), Along(z)];
        }
    }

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
            Box = many ? Extent.Round(shapes.Select(s => Boxes.Of(s).Known).OfType<Kerf.Geometry.BoundingBox>()).Rounded() : null,
            FrameX = frame is { } f ? [.. f.X.Select(Round)] : null,
            FrameNormal = frame is { } g ? [.. g.Normal.Select(Round)] : null,
        };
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
    /// <param name="shape">The shape the places are told by: the curve's own, or the face's for meetings; null where that is
    /// nothing's.</param>
    /// <param name="of">The shape the curve's edges are of; null for a curve that was made.</param>
    public static Expectation OfPlaces(string kind, System.Collections.Generic.IReadOnlyList<Kerf.Geometry.Point3D> places, int chosen,
                                       System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<Kerf.Geometry.Point3D>> others,
                                       (System.Collections.Generic.IReadOnlyList<(Edge Edge, bool Down)> Run, double Into, System.Collections.Generic.IReadOnlyList<(int Edge, double Part)> On, Func<double, Kerf.Geometry.Point3D> At) course,
                                       ModelShape? shape, ModelShape? of)
    {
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
                                     ModelShape? shape, ModelShape? of, Expectation then)
    {
        if (then.Differences(OfPlaces(kind, places, chosen, others, course, shape, of), "places") is { } difference)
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
    private string? PlacesDiffer(Expectation now)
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

        if (Unmoved(now, old, places) && !(run.Numbered && other && TurnedOnto(now, run.At, other)))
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
        if (Unmoved(now, old, places) && !(run.Numbered && (moved || other) && TurnedOnto(now, run.At, other)))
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
    public static ShapeList<T> Checked<T>(ShapeList<T> selection, ModelShape shape, Expectation then, string what) where T : IShape
    {
        if (selection.Count == 0)
        {
            throw NothingSelected.Of(what);
        }

        if (then.Differences(Of(selection, shape), what) is { } difference)
        {
            Warned.Add(SelectionChanged, difference);
        }

        return selection;
    }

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
        $"n={Count};t={string.Join("+", Types)}" + (Shape is { } shape ? $";shape={shape}" : "") + (Mean is { } mean ? $";mean={Join(mean)}" : "") +
        (Box is { } box ? $";box={box}" : "") + (FrameX is { } x && FrameNormal is { } n ? $";fx={Join(x)};fn={Join(n)}" : "") +
        (Elements is { } elements ? $";e={elements.Count}" : "") + (Places is { } places ? $";p={string.Join("|", places.Select(Join))}@{Chosen};r={string.Join(",", Run)};on={string.Join("|", On.Select(o => Join([o.Edge, o.Part])))};c={string.Join("|", Corners.Select(Join))}" : "");

    internal static string Join(double[] xs) => string.Join(",", xs.Select(x => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));

    /// <summary>
    /// Why a selection now differs from what was remembered, or null if it doesn't (see <see cref="Changes"/>). Where the
    /// change fits more than one reading, naming different elements, it says that this may not be what was chosen.
    /// </summary>
    public string? Differences(Expectation now, string what)
    {
        if (Types is [FrameKind] && now.Types is [FrameKind])
        {
            return FrameDiffers(now);
        }

        if (Places is not null || now.Places is not null)
        {
            return PlacesDiffer(now);
        }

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
    /// Each way a selection now differs from what was remembered, as a phrase: "5 edges instead of 4", "the circle through
    /// (9, 0, 2.5) mm in place of the one through (-3, 0, 2.5) mm". None if it doesn't. It differs (D6) when the count or
    /// the types differ; or, element by element, when the shape as it is now doesn't give the remembered elements back,
    /// or gives them back more than one way (<see cref="Compared"/>); or, for a selection of more than
    /// <see cref="MostElements"/>, when the box round it isn't what it was in any frame; or when one flat face's frame
    /// has turned.
    /// </summary>
    public System.Collections.Generic.IReadOnlyList<string> Changes(Expectation now, string what)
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
    /// The remembered elements compared with the shape as it is now (D6), or null where the selection is the same. Each
    /// is mapped into the shape now by every frame (<see cref="Frames"/>) that could explain the change: as it was, in
    /// millimetres; as a fraction of the shape's box, then and now; frames that must give every element back exactly (an
    /// end, the centre or the fraction of the box kept along each axis); and, where the part was turned a quarter as a
    /// whole, only the turns that fit. In a frame, each remembered element's best match is the element of the shape now
    /// like it (its type, facing the same ways once turned with the frame) nearest the place it maps to; of several at
    /// that one place, the nearest in measure. A frame explains the change where every remembered element's best match
    /// is a different element, each exactly at its place and with its extent carried (an exact frame) or plainly the
    /// nearest (the other two; the fractions' frame holding extent along the axes it doesn't stretch). If no
    /// frame explains it, it differs; if those that do name the same elements, it is the same exactly when those are
    /// what is selected; if they name different elements, which was meant can't be told, and that is said.
    /// </summary>
    private Verdict? Compared(Expectation now)
    {
        var present = now.PresentOrOwn();
        return present.Cached(this, () => Verdict.Of(this, present, Frames.Of(Shape, now.Shape ?? present.Shape, Mean, now.Mean ?? present.Mean)));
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

    internal static double Distance(double[] a, double[] b) => Math.Sqrt(Enumerable.Range(0, 3).Sum(i => (a[i] - b[i]) * (a[i] - b[i])));

    internal static string Point(double[] p, string separator = ", ") =>
        (separator == ", " ? "(" : "") + string.Join(separator, p.Select(x => (Math.Round(x, 2) is var r && r == 0 ? 0 : r).ToString(System.Globalization.CultureInfo.InvariantCulture))) +
        (separator == ", " ? ")" : "");

    public bool Equals(Expectation? other) =>
        other is not null && Count == other.Count && Types.SequenceEqual(other.Types) && Equals(Shape, other.Shape) && Equals(Box, other.Box) &&
        (Mean is null) == (other.Mean is null) && (Mean ?? []).SequenceEqual(other.Mean ?? []) &&
        (FrameX ?? []).SequenceEqual(other.FrameX ?? []) && (FrameNormal ?? []).SequenceEqual(other.FrameNormal ?? []) &&
        (Elements is null) == (other.Elements is null) && (Elements ?? []).SequenceEqual(other.Elements ?? []) &&
        (Places is null) == (other.Places is null) && Chosen == other.Chosen && (Places ?? []).Count == (other.Places ?? []).Count &&
        (Places ?? []).Zip(other.Places ?? []).All(p => p.First.SequenceEqual(p.Second)) && Run.SequenceEqual(other.Run) && On.SequenceEqual(other.On) &&
        Corners.Count == other.Corners.Count && Corners.Zip(other.Corners).All(p => p.First.SequenceEqual(p.Second));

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

        /// <summary>The point remembered on an element (<see cref="Element.At"/>), alone: all a search for the nearest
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

            var p = PointOn(_all.Value[j], _faces);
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
        public Element Of(Shape s) => IndexOf(s) is var j and >= 0 ? Element(j) : Measured(s, PointOn(s, _faces));

        // An element as it is (D6): its type; a point on it; its box's size; its length or area; and the outward normals
        // there of a face, or of the faces an edge lies between, each once, in order.
        private Element Measured(Shape s, double[] at)
        {
            var size = Extent.Of(Boxes.Of(s).Known).Size;
            var point = new Kerf.Geometry.Point3D(at[0], at[1], at[2]);
            double measure = 0;
            var facing = new System.Collections.Generic.List<double[]>();
            try
            {
                if (_faces)
                {
                    var face = s.As<Face>();
                    measure = face.Area;
                    facing.Add(NormalOf(face, point));
                }
                else
                {
                    measure = s.As<Edge>().Length;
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

            return new Element(TypeOf(s), at, size, measure, [.. facing.Select(n => n.Select(Round).ToArray()).OrderBy(n => n, Lexical.Instance)]);
        }

        // The point remembered on an element: an edge's midpoint by length; the point of a face nearest the centre of its
        // box. Where Kerf can't find it, the box's centre.
        private static double[] PointOn(Shape s, bool faces)
        {
            try
            {
                // Kerf's distance itself, not the shorthand, which would raise its warning of a nearest it couldn't prove
                // into the node's scope: any point of the face Kerf finds will do to remember it by.
                var p = !faces ? s.As<Edge>().PositionAt(0.5)
                    : Checks.Hinted(s, Kerf.Construction.ShapeFactory.VertexAt((Boxes.Of(s).Known ?? throw new InvalidOperationException("Kerf can't bound the face.")).Center)).TryGetValue(out var near) && near.Solutions.Length > 0
                        ? near.Solutions[0].PointOnA
                        : throw new InvalidOperationException("Kerf found no point on the face.");
                return [p.X, p.Y, p.Z];
            }
            catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException or ArithmeticException, out var threw))
            {
                KerfFaults.Caught(e, threw, "a point on an element, to remember the selection by");
                return Extent.Of(Boxes.Of(s).Known).Centre;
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
    private sealed record Typed(int[] Index, double[][] Points);

    // Directions in order: by x, then y, then z, so an edge's facings read the same however its faces were found.
    private sealed class Lexical : System.Collections.Generic.IComparer<double[]>
    {
        public static Lexical Instance { get; } = new();

        public int Compare(double[]? a, double[]? b) =>
            a is null || b is null ? System.Collections.Generic.Comparer<object?>.Default.Compare(a, b)
            : a[0] != b[0] ? a[0].CompareTo(b[0]) : a[1] != b[1] ? a[1].CompareTo(b[1]) : a[2].CompareTo(b[2]);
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
            return new Typed([.. shape.Index, .. own.Select(k => Count + k)], [.. shape.Points, .. own.Select(k => _own[k].At)]);
        }

        public double[] At(int j) => j < Count ? _measures!.Point(j) : _own[j - Count].At;

        public Element Element(int j) => j < Count ? _measures!.Element(j) : _own[j - Count];

        public Shape? ShapeOf(int j) => j < Count ? _measures!.ShapeOf(j) : null;

        private (Expectation Then, Verdict? Verdict)? _last;
        private readonly System.Threading.Lock _gate = new();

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

            return new Present(measures, own, at, measures.Box, measures.Mean);
        }

        // An expectation built in code, with nothing of the shape: its own elements are all there is.
        public static Present Own(Expectation e) =>
            new(null, e.Elements ?? [], [.. Enumerable.Range(0, e.Elements?.Count ?? 0)], e.Shape ?? new Extent([0, 0, 0], [0, 0, 0]), e.Mean);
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

        public static Verdict? Of(Expectation then, Present now, System.Collections.Generic.IReadOnlyList<Frame> frames)
        {
            var remembered = then.Elements!;
            var selected = now.Selected.ToHashSet();
            var tolerance = frames[0].Tolerance;
            // Every frame is worked out, not just the first that agrees (D6, as changed with the second review of F7):
            // "any one frame will do" resolved an ambiguous change to silence.
            var outcomes = new System.Collections.Generic.List<Outcome>();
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
            var could = new System.Collections.Generic.List<(Element Was, System.Collections.Generic.IReadOnlyList<int> Could)>();
            for (var i = 0; i < remembered.Count; i++)
            {
                var named = explaining.Select(o => o.Matches[i].Best).Distinct().ToList();
                if (named.Count > 1)
                {
                    could.Add((remembered[i], named));
                }
            }

            var said = could.Take(3).Select(c => $"the {c.Was.Type} that was {Where(c.Was)} could now be " +
                                                   string.Join(" or ", c.Could.Select(j => "the one " + Where(now.Element(j))))).ToList();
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
        public System.Collections.Generic.HashSet<int> Names { get; } = [.. Matches.Select(m => m.Best)];

        public static Outcome? In(Frame frame, System.Collections.Generic.IReadOnlyList<Element> remembered, Present now, System.Collections.Generic.HashSet<int> selected, double tolerance)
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
            var told = matches.Select(m => m.Best >= 0 && claims[m.Best] == 1 && (frame.Exact || m.Clear)).ToArray();
            var good = matches.Select((m, i) => told[i] && selected.Contains(m.Best)).ToArray();
            return new Outcome(frame, matches, good, told.All(t => t));
        }

        // In words, each remembered element not given back, with what is selected in its place: a selected element no
        // element given back is matched to, the nearest the place it maps to first.
        public Verdict Said(System.Collections.Generic.IReadOnlyList<Element> remembered, Present now)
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

                var e = now.Element(now.Selected[j]);
                if (Matches[i].Best == now.Selected[j] && Matches[i].Rival >= 0 && AsNear(Matches[i].Place, e, was, now.Element(Matches[i].Rival)))
                {
                    // Its best match is selected, but isn't plainly the nearest: another like it is about as near.
                    said.Add($"the {e.Type} {Where(e)}, which may not be the one that was {Where(was)} (another like it, " +
                             $"{Where(now.Element(Matches[i].Rival))}, is about as near)");
                }
                else if (Matches[i].Best == now.Selected[j])
                {
                    // Its best match is selected, and nothing else like it is near: it is unclear for what changed in
                    // it, which is said (the soak, 21 November 2026: a boss's top, a ring, filled in to a disc when its
                    // bore no longer reached it, was said to have another like it about as near, and had none).
                    said.Add(Changed(e, was, Frame.Tolerance) is { Length: > 0 } changed
                        ? $"the {e.Type} {Where(e)}, which has changed since it was {Where(was)}{changed}"
                        : $"the {e.Type} {Where(e)}, which may not be the one that was {Where(was)}");
                }
                else if (Distance(e.At, was.At) <= Frame.Tolerance)
                {
                    // At the same place: only their sizes tell them apart.
                    said.Add($"the {e.Type} of {Point(e.Size, " × ")} mm {Where(e)} in place of the one of {Point(was.Size, " × ")} mm there");
                }
                else
                {
                    said.Add($"the {e.Type}{Sized(e, was, Frame.Tolerance)} {Where(e)} in place of the one{Sized(was, e, Frame.Tolerance)} {Where(was)}");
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
        public static Match Of(Frame frame, Element was, Present now, System.Collections.Generic.HashSet<int> selected, double tolerance)
        {
            var place = frame.Place(was.At);
            var facing = frame.Turn(was.Facing);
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

                    if (Alike(now.Element(typed.Index[k]).Facing, facing))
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

        // Whether two elements' facings are the same: as many directions, each within FacingAllowed of one of the other's.
        private static bool Alike(System.Collections.Generic.IReadOnlyList<double[]> a, System.Collections.Generic.IReadOnlyList<double[]> b)
        {
            if (a.Count != b.Count)
            {
                return false;
            }

            var cos = Math.Cos(FacingAllowed * Math.PI / 180);
            var used = new bool[b.Count];
            foreach (var n in a)
            {
                var k = Enumerable.Range(0, b.Count).Where(k => !used[k]).Select(k => (k, Dot: n[0] * b[k][0] + n[1] * b[k][1] + n[2] * b[k][2])).Where(x => x.Dot >= cos)
                    .OrderByDescending(x => x.Dot).Select(x => (int?)x.k).FirstOrDefault();
                if (k is not { } found)
                {
                    return false;
                }

                used[found] = true;
            }

            return true;
        }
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
        public double[] Place(double[] p) =>
            [.. Enumerable.Range(0, 3).Select(i => A[i, 0] * p[0] + A[i, 1] * p[1] + A[i, 2] * p[2] + O[i])];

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
        public static System.Collections.Generic.IReadOnlyList<Frame> Of(Extent? then, Extent? now, double[]? meanThen, double[]? meanNow)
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
            var frames = new System.Collections.Generic.List<Frame> { Kept(tolerance) with { Slack = slack } };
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
        public static Frame Kept(double tolerance) => new(Identity(), [0, 0, 0], false, tolerance);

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
/// it (an edge's midpoint by length; the point of a face nearest the centre of its box), in millimetres; <c>size</c>, its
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
        [.. Facing.Select(n => n.Select(Expectation.Round).ToArray())]);

    public bool Equals(Element? other) =>
        other is not null && Type == other.Type && At.SequenceEqual(other.At) && Size.SequenceEqual(other.Size) && Measure.Equals(other.Measure) &&
        Facing.Count == other.Facing.Count && Facing.Zip(other.Facing).All(p => p.First.SequenceEqual(p.Second));

    public override int GetHashCode() => HashCode.Combine(Type, At.Length > 0 ? At[0] : 0, Measure);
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
