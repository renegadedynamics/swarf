using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Selection;

/// <summary>
/// The places of a part (C14, C34): its corners and the centres of its round edges, how each looks and which way round it was made. What a
/// Joint frame (<see cref="FrameMemory"/>) and a selector (<see cref="Expectation"/>) both remember of the part they are of, and the one
/// question both ask of them: which motion puts those places where the part has them now?
/// </summary>
public abstract class PartPlaces
{
    // This lies in the exported C# too (C9), as FrameMemory and Expectation do.
    // <exported>
    /// <summary>How many places are remembered. A part with more is remembered by the picked thing's, those like it nearest to it, the
    /// outline's and then the rarest, so a change that shows only in the others isn't noticed.</summary>
    public const int Most = 40;

    /// <summary>The least the part may be turned under its frame, in degrees, to be said: less can't be told from rounding.</summary>
    public const double LeastTurn = 0.1;

    /// <summary>
    /// One place on a part, in its shape as that is drawn.
    /// </summary>
    /// <param name="Kind"><c>corner</c>, <c>ring</c> (a whole circle), <c>arc</c> (part of one), <c>ball</c>, <c>tip</c> (of a cone) or <c>bulge</c> (the far point of another closed curve).</param>
    /// <param name="Outline">Whether it is of the largest run of edges that join: what gives the part its shape, and not something on it.</param>
    /// <param name="Picked">Whether it is of the face or the edge the frame is taken from.</param>
    /// <param name="At">Where it is: a ring's or a ball's centre.</param>
    /// <param name="Size">Its radius; 0 for a corner.</param>
    /// <param name="Look">How it looks from any side: a ring's axis, either way along; for a corner, the ways its edges leave it, added up.</param>
    /// <param name="Made">Which way round it was made: where a ring starts, from its centre; for a corner, the ways its edges run, added up.</param>
    /// <param name="Run">The way a ring runs from there; nothing for the rest.</param>
    public sealed record Mark(string Kind, bool Outline, bool Picked, double[] At, double Size, double[] Look, double[] Made, double[] Run);

    // ----- A part's places

    /// <summary>Every place of a shape, rounded as it is remembered.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="item">The face or the edge of it that is picked; null for none.</param>
    /// <param name="size">The size of the box round it.</param>
    internal static Mark[] MarksOf(ModelShape shape, object? item, double[] size) =>
        [.. Found(shape, item).Select(m => m with { At = To(m.At, size), Size = To([m.Size], size)[0], Look = To(m.Look), Made = To(m.Made), Run = To(m.Run) })];

    /// <summary>A place as it is remembered, as fine as the part is small: a ten-thousandth of a millimetre is nothing of a plate and a good deal of a watch's part.</summary>
    internal static double[] To(double[] p, double[] size)
    {
        var places = System.Math.Clamp(6 - (int)System.Math.Ceiling(System.Math.Log10(System.Math.Max(Length(size), 1e-9))), 4, 12);
        return [.. p.Select(x => System.Math.Round(x, places) + 0.0)];
    }

    /// <summary>A direction as it is remembered.</summary>
    internal static double[] To(double[] way) => [.. way.Select(x => System.Math.Round(x, 6) + 0.0)];

    private static System.Collections.Generic.List<Mark> Found(ModelShape shape, object? item)
    {
        var marks = new System.Collections.Generic.List<Mark>();
        if (shape.IsEmpty)
        {
            return marks;
        }

        var graph = ShapeGraph.Of(shape.Shape);
        var picked = new System.Collections.Generic.HashSet<Shape>(ShapeComparer.Same);
        if (item is Face face)
        {
            picked.UnionWith(face.Edges().Select(e => e.AsShape()));
        }
        else if (item is Edge edge)
        {
            picked.Add(edge.AsShape());
        }

        // Each vertex by number, and which are joined by edges: a seam joins a hole's two rims, so they are of one thing.
        var number = new System.Collections.Generic.Dictionary<Shape, int>(ShapeComparer.Same);
        var (spots, joined, leaving) = (new System.Collections.Generic.List<double[]>(), new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<System.Collections.Generic.List<(double[] Out, double[] Run, bool Picked)>>());
        int Numbered(Vertex vertex, Point3D at)
        {
            if (!number.TryGetValue(vertex.AsShape(), out var n))
            {
                number[vertex.AsShape()] = n = spots.Count;
                spots.Add(Xyz(at));
                joined.Add(n);
                leaving.Add([]);
            }

            return n;
        }

        int Root(int n)
        {
            while (joined[n] != n)
            {
                n = joined[n] = joined[joined[n]];
            }

            return n;
        }

        var (seams, edged) = (new System.Collections.Generic.List<(int Vertex, Face Of)>(), new System.Collections.Generic.HashSet<int>());
        var seamed = new System.Collections.Generic.HashSet<int>();
        var extents = new System.Collections.Generic.List<(int Vertex, double[] Low, double[] High)>();
        var round = new System.Collections.Generic.List<(Mark Mark, int Vertex)>();
        foreach (var edge in shape.Edges())
        {
            if (edge.IsDegenerate || !edge.TryGetCurve(out var curve, out var range) || range.IsInfinite)
            {
                continue;
            }

            // Along the curve as it was made, whichever way round this edge is used.
            var (from, to) = (curve.Evaluate(range.Minimum), curve.Evaluate(range.Maximum));
            var (first, last) = (curve.Derivative(range.Minimum, 1), curve.Derivative(range.Maximum, 1));
            // Its first vertex is where it starts as it is used here, which for one used backwards is where its curve ends.
            var (start, end) = edge.Orientation == Orientation.Reversed ? (edge.LastVertex, edge.FirstVertex) : (edge.FirstVertex, edge.LastVertex);
            var (a, b) = (Numbered(start, from), Numbered(end, to));
            joined[Root(a)] = Root(b);
            Point3D[] along = [from, curve.Evaluate(range.At(0.25)), curve.Evaluate(range.Middle), curve.Evaluate(range.At(0.75)), to];
            extents.Add((a, [along.Min(p => p.X), along.Min(p => p.Y), along.Min(p => p.Z)], [along.Max(p => p.X), along.Max(p => p.Y), along.Max(p => p.Z)]));
            if ((graph?.Ancestors(edge.AsShape(), ShapeKind.Face) ?? []).Select(f => (Face)f).Where(f => edge.IsSeam(f)).ToArray() is [var itself, ..])
            {
                // Where a round face meets itself: nowhere a maker could see. One picked is of the round face, and so of the circles it ends at.
                seams.AddRange([(a, itself), (b, itself)]);
                seamed.UnionWith(picked.Contains(edge.AsShape()) ? [a, b] : []);
                continue;
            }

            edged.UnionWith([a, b]);

            var isPicked = picked.Contains(edge.AsShape());
            if (a != b)
            {
                // Part of a circle still has its centre: a hole another hole has cut into is still that hole.
                if (edge.GeometryKind == GeometryKind.Circle && edge.ArcCenter is { } middle)
                {
                    var arm = Minus(Xyz(from), Xyz(middle));
                    var part = new Mark("arc", false, isPicked, Xyz(middle), Length(arm), Cross(Unit(arm), Unit(Xyz(first))), [0, 0, 0], [0, 0, 0]);
                    var had = round.FindIndex(r => r.Mark.Kind == "arc" && System.Math.Abs(r.Mark.Size - part.Size) < 1e-6 && Length(Minus(r.Mark.At, part.At)) < 1e-6);
                    if (had < 0)
                    {
                        round.Add((part, a));
                    }
                    else if (isPicked)
                    {
                        round[had] = (round[had].Mark with { Picked = true }, a);
                    }
                }

                var (u, v) = (Unit(Xyz(first)), Unit(Xyz(last)));
                leaving[a].Add((u, u, isPicked));
                leaving[b].Add((Times(v, -1), v, isPicked));
            }
            else if (edge.GeometryKind == GeometryKind.Circle)
            {
                var centre = Times(Plus(Xyz(from), Xyz(along[2])), 0.5);
                var (arm, run) = (Minus(Xyz(from), centre), Unit(Xyz(first)));
                round.Add((new Mark("ring", false, isPicked, centre, Length(arm), Cross(Unit(arm), run), Unit(arm), run), a));
            }
            else
            {
                round.AddRange(Bulges(t => Xyz(curve.Evaluate(range.At(t)))).Select(p => (new Mark("bulge", false, isPicked, p, 0, [0, 0, 0], [0, 0, 0], [0, 0, 0]), a)));
            }
        }

        // The outline: of the runs of edges that join, the one that reaches furthest.
        var outline = extents.GroupBy(e => Root(e.Vertex)).Select(g => (g.Key, Reach: Length([.. Enumerable.Range(0, 3).Select(i => g.Max(e => e.High[i]) - g.Min(e => e.Low[i]))])))
                             .OrderByDescending(g => g.Reach).Select(g => g.Key).FirstOrDefault(-1);
        for (var n = 0; n < spots.Count; n++)
        {
            var ends = leaving[n];
            // None but closed edges there, or one smooth line cut in two at no corner.
            if (ends.Count == 0 || (ends.Count == 2 && Length(Plus(ends[0].Out, ends[1].Out)) < 1e-3))
            {
                continue;
            }

            double[] Sum(System.Func<(double[] Out, double[] Run, bool Picked), double[]> of) => ends.Select(of).Aggregate(Plus);
            marks.Add(new Mark("corner", Root(n) == outline, ends.Any(e => e.Picked), spots[n], 0, Sum(e => e.Out), Sum(e => e.Run), [0, 0, 0]));
        }

        marks.AddRange(round.Select(r => r.Mark with { Outline = Root(r.Vertex) == outline, Picked = r.Mark.Picked || seamed.Contains(r.Vertex) }));

        // What no edge shows: a ball's centre, a cone's tip and a ring's middle.
        foreach (var f in shape.Faces())
        {
            var isPicked = item is Face taken && taken.AsShape().IsSame(f.AsShape());
            if (f.GeometryKind == GeometryKind.Sphere && f.TryGetSurface(out var s) && s is SphericalSurface ball)
            {
                marks.Add(new Mark("ball", extents.Count == 0 || outline < 0, isPicked, Xyz(ball.Sphere.Origin), ball.Sphere.Radius, [0, 0, 0], [0, 0, 0], [0, 0, 0]));
            }
            else if (f.GeometryKind == GeometryKind.Cone)
            {
                // Where its seam ends at no edge.
                marks.AddRange(seams.Where(e => !edged.Contains(e.Vertex) && e.Of.AsShape().IsSame(f.AsShape())).Select(e => new Mark("tip", Root(e.Vertex) == outline, isPicked, spots[e.Vertex], 0, [0, 0, 0], [0, 0, 0], [0, 0, 0])));
            }
            else if (f.GeometryKind == GeometryKind.Torus && f.TryGetSurface(out var t) && t is ToroidalSurface tube && f.Edges().All(e => e.IsSeam(f)))
            {
                var (o, w) = (tube.Torus.Origin, tube.Torus.Axis.Direction);
                marks.Add(new Mark("ring", false, isPicked, Xyz(o), tube.MajorRadius, Xyz(w), [0, 0, 0], [0, 0, 0]));
            }
        }

        return marks;
    }

    // Where a closed curve is furthest from its middle: the ends of an ellipse, the same wherever the curve starts.
    internal static System.Collections.Generic.IEnumerable<double[]> Bulges(System.Func<double, double[]> at)
    {
        const int n = 96;
        double[][] points = [.. Enumerable.Range(0, n).Select(i => at((double)i / n))];
        // The middle of its length, not of its parameter, which bunches up where the curve does.
        var weights = points.Select((p, i) => Length(Minus(points[(i + 1) % n], p)) + Length(Minus(p, points[(i + n - 1) % n]))).ToArray();
        var middle = Times(points.Select((p, i) => Times(p, weights[i])).Aggregate(Plus), 1 / System.Math.Max(weights.Sum(), 1e-300));
        double Far(double t) => Length(Minus(at(t - System.Math.Floor(t)), middle));
        var far = points.Select(p => Length(Minus(p, middle))).ToArray();
        for (var i = 0; i < n; i++)
        {
            if (far[i] < far[(i + 1) % n] || far[i] <= far[(i + n - 1) % n] || far[i] - far.Min() < 1e-3 * far[i])
            {
                continue;
            }

            var (low, high) = ((i - 1.0) / n, (i + 1.0) / n);
            for (var k = 0; k < 60; k++)
            {
                var (p, q) = (low + (high - low) / 3, high - (high - low) / 3);
                _ = Far(p) < Far(q) ? low = p : high = q;
            }

            var t = (low + high) / 2;
            yield return at(t - System.Math.Floor(t));
        }
    }

    // The places remembered of a part with more than are kept: some of the picked thing's; those like them nearest to the frame, which
    // the pick's rule would find next; the outline's; then the rarest, which say most of which way round the part is.
    internal static Mark[] Chosen(System.Collections.Generic.IReadOnlyList<Mark> all, double[] origin, int most)
    {
        if (all.Count <= most)
        {
            return [.. all];
        }

        double From(Mark m) => System.Math.Round(Length(Minus(m.At, origin)), 6);
        System.Collections.Generic.IEnumerable<Mark> Furthest(System.Collections.Generic.IEnumerable<Mark> marks) => marks.OrderByDescending(From).ThenBy(m => m.At[0]).ThenBy(m => m.At[1]).ThenBy(m => m.At[2]);
        (string, double, double) Like(Mark m) => (m.Kind, System.Math.Round(m.Size, 6), System.Math.Round(Length(m.Look), 3));
        var like = all.Where(m => m.Picked).Select(Like).ToHashSet();
        var chosen = new System.Collections.Generic.HashSet<Mark>(System.Collections.Generic.ReferenceEqualityComparer.Instance);
        void Take(System.Collections.Generic.IEnumerable<Mark> from, int upTo) => chosen.UnionWith(from.Where(m => !chosen.Contains(m)).Take(System.Math.Min(upTo, most - chosen.Count)).ToList());
        Take(Furthest(all.Where(m => m.Picked)).OrderByDescending(m => m.Outline), most * 3 / 10);
        Take(all.Where(m => !m.Picked && like.Contains(Like(m))).OrderBy(From).ThenBy(m => m.At[0]).ThenBy(m => m.At[1]).ThenBy(m => m.At[2]), most / 5);
        Take(Furthest(all.Where(m => m.Outline)), most * 3 / 10);
        var counts = all.CountBy(Like).ToDictionary(p => p.Key, p => p.Value);
        Take(Furthest(all).OrderBy(m => counts[Like(m)]), most);
        return [.. all.Where(chosen.Contains)];
    }

    internal static bool Kin(string a, string b) => a == b || (a is "ring" or "arc" && b is "ring" or "arc");

    /// <summary>
    /// The places of one shape, kept once however many selectors are of it: worked out when first asked for, as most shapes are never
    /// compared. What is remembered of it is <see cref="Most"/> of them, which say which way round it is and where.
    /// </summary>
    public sealed class Whole
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModelShape, Whole> OfShape = [];

        private readonly System.Lazy<(Mark[] Kept, Mark[] All)> _marks;
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Whole, Laid> _laid = [];

        // The same with nothing but what is remembered, one for all its selectors.
        private readonly System.Lazy<Whole>? _kept;

        /// <summary>The places remembered of a shape.</summary>
        public Whole(System.Collections.Generic.IReadOnlyList<Mark> marks) => _marks = new(([.. marks], [.. marks]));

        private Whole(ModelShape shape)
        {
            _marks = new(() => Places(shape));
            _kept = new(() => new Whole(Marks));
        }

        private static (Mark[] Kept, Mark[] All) Places(ModelShape shape)
        {
            var box = Boxes.Of(shape).Known;
            double[] size = box is { IsEmpty: false } b ? [b.Maximum.X - b.Minimum.X, b.Maximum.Y - b.Minimum.Y, b.Maximum.Z - b.Minimum.Z] : [0, 0, 0];
            Mark[] all;
            try
            {
                // One too small to have a size as it is remembered says nothing, and a file refuses it.
                all = [.. MarksOf(shape, null, size).Select(m => Mark(m.Kind, m.Outline, m.At, m.Size, m.Look, m.Made))
                    .Where(m => (m.Kind is not ("ring" or "arc" or "ball") || m.Size > 0) && m.At.Append(m.Size).Concat(m.Look).Concat(m.Made).All(double.IsFinite))];
            }
            catch (System.Exception e) when (KerfFaults.Catches(e, asWas: e is System.InvalidOperationException or System.ArgumentException or System.NotSupportedException or System.ArithmeticException, out var threw))
            {
                // Asked for as late as a save: a shape whose places can't be found has none, and its selections are compared by its box alone.
                KerfFaults.Caught(e, threw, "a shape's corners and round edges, to remember how it lies");
                all = [];
            }

            return (Chosen(all, Middle(all), Most), all);
        }

        /// <summary>These, with only those remembered: what a document keeps, whatever became of the shape.</summary>
        public Whole Kept => _kept?.Value ?? this;

        /// <summary>Whether another shape's places are just these.</summary>
        internal bool Lies(Whole other, double near, bool sized = true) => Marks.Count == other.Marks.Count && Marks.All(m => other.Marks.Any(n => Lies(sized ? n : n with { Size = m.Size }, m, near)));

        /// <summary>Whether every place of this shape was one of those remembered of another.</summary>
        internal bool IsOf(Whole then, double near) => All.All(m => then.Marks.Any(n => Lies(m, n, near)));

        /// <summary>How many places remembered of another are places of this shape, made and looking as they were, once stretched from the box it had to this one's.</summary>
        internal int Stretched(Whole then, double[] centre, double[] size, double[] centreNow, double[] sizeNow, double near) => then.Marks.Count(m =>
        {
            double[] at = [.. m.At.Select((x, i) => centreNow[i] + ((x - centre[i]) * (size[i] > near ? sizeNow[i] / size[i] : 1)))];
            return All.Any(n => Lies(n with { Size = m.Size }, m with { At = at }, near));
        });

        private static bool Lies(Mark a, Mark b, double near) => a.Kind == b.Kind && Length(Minus(a.At, b.At)) <= near && System.Math.Abs(a.Size - b.Size) <= near &&
                                                                 Length(Minus(a.Look, b.Look)) < 1e-3 && Length(Minus(a.Made, b.Made)) < 1e-3;

        /// <summary>A place as one is kept here: which way a ring runs is what its axis and where it starts give, worked out alike of a shape and of what
        /// was remembered of it.</summary>
        public static Mark Mark(string kind, bool outline, double[] at, double size, double[] look, double[] made) =>
            new(kind, outline, false, at, size, look, made, kind == "ring" ? To(Cross(look, made)) : [0, 0, 0]);

        /// <summary>A shape's.</summary>
        public static Whole Of(ModelShape shape) => OfShape.GetValue(shape, s => new Whole(s));

        /// <summary>The places remembered.</summary>
        public System.Collections.Generic.IReadOnlyList<Mark> Marks => _marks.Value.Kept;

        /// <summary>Every place, of a shape as it is now; of one remembered, those that are.</summary>
        internal System.Collections.Generic.IReadOnlyList<Mark> All => _marks.Value.All;

        /// <summary>A shape as it was laid on this one as it is: worked out once for all the selectors of it.</summary>
        internal Laid From(Whole then, double size, double now) => _laid.GetValue(then, t =>
            new Laid(t.Marks, Middle(t.Marks), size, All, Middle(All), 3e-5 * System.Math.Max(size, now), Same, LeastTurn));

        private static double[] Middle(System.Collections.Generic.IReadOnlyList<Mark> marks) =>
            marks.Count == 0 ? [0, 0, 0] : [marks.Average(m => m.At[0]), marks.Average(m => m.At[1]), marks.Average(m => m.At[2])];

        /// <summary>Two are the same that hold the same places: a file's, and the same worked out again.</summary>
        public override bool Equals(object? obj) => ReferenceEquals(this, obj) || (obj is Whole other && Marks.Count == other.Marks.Count && Marks.Zip(other.Marks).All(p => Alike(p.First, p.Second)));

        public override int GetHashCode() => Marks.Count;

        private static bool Alike(Mark a, Mark b) => a.Kind == b.Kind && a.Outline == b.Outline && a.Size.Equals(b.Size) && a.At.SequenceEqual(b.At) && a.Look.SequenceEqual(b.Look) &&
                                                     a.Made.SequenceEqual(b.Made) && a.Run.SequenceEqual(b.Run);
    }

    // ----- One part laid on another

    /// <summary>
    /// A part as it was, laid on the part as it is: the motion that puts its places best where the part has them now. Staying as it was
    /// drawn is one, and going as a frame went another; every turn and mirroring the places allow is tried against those.
    /// </summary>
    internal class Laid
    {
        private readonly System.Collections.Generic.IReadOnlyList<Mark> _marks;
        private readonly double[] _from, _to, _xs;
        private readonly Mark[] _some, _looks;
        private readonly double _size;

        /// <summary>Every place of the part as it is.</summary>
        protected Mark[] All { get; }

        /// <summary>How near two places are to be one.</summary>
        protected double Near { get; }

        /// <summary>Every way tried of laying it unturned.</summary>
        internal Fit[] Stills { get; } = [];

        /// <summary>The best way of laying it: unturned, or the first of <see cref="Turns"/>; null where there is no place to go by.</summary>
        internal Fit? Best { get; }

        /// <summary>The turns and mirrorings that answer better than having stayed, and as well as one another, the likeliest first; none where it wasn't turned.</summary>
        internal System.Collections.Generic.IReadOnlyList<(Fit Fit, bool Mirrored, double Angle)> Turns { get; } = [];

        /// <summary>Whether it was turned under its frame by less than is ever said.</summary>
        public bool Barely { get; }

        /// <param name="marks">The places remembered.</param>
        /// <param name="from">What the part turned about, as it was: tried first for where it went.</param>
        /// <param name="size">How large the part was, from corner to corner.</param>
        /// <param name="all">Every place of the part as it is.</param>
        /// <param name="to">Where <paramref name="from"/> is now.</param>
        /// <param name="near">How near two places are to be one.</param>
        /// <param name="frame">The turn that isn't said, beside none: a frame's own.</param>
        /// <param name="allowed">How far from that a turn may be, in degrees, and not be said.</param>
        internal Laid(System.Collections.Generic.IReadOnlyList<Mark> marks, double[] from, double size, System.Collections.Generic.IReadOnlyList<Mark> all, double[] to, double near, double[][] frame, double allowed)
        {
            (_marks, _from, _to, _size, Near) = (marks, from, to, size, near);
            _asUnturned = new(() => Turns.Count == 0 ? null : Stills.OrderByDescending(s => s.Worth).FirstOrDefault(s => WholeBack(Turns[0].Fit, s)));
            All = [.. all.OrderBy(m => m.At[0])];
            _some = Chosen(All, to, 4 * Most);
            _xs = [.. All.Select(m => m.At[0])];
            _looks = [.. All.DistinctBy(m => (m.Kind, System.Math.Round(m.Size, 6), string.Join(",", m.Look.Concat(m.Made).Concat(m.Run).Select(x => System.Math.Round(x, 3) + 0.0))))];
            if (marks.Count == 0 || All.Length == 0)
            {
                return;
            }

            // Not turned: as it was drawn, or gone with its frame, or turned by less than is ever said.
            Fit[] plain = ReferenceEquals(frame, Same) ? Fits(Same) : [.. Fits(Same), .. Fits(frame)];
            // Its outline all just where it was, and made as it was: no turn answers better (Votes), so none is tried.
            if (plain.Any(f => marks.Any(m => m.Outline) && marks.Select((m, i) => !m.Outline || f.Found[i] is { Place: 3, Made: true }).All(x => x)) && ReferenceEquals(frame, Same))
            {
                (Stills, Best) = (plain, Better(plain));
                return;
            }

            var motions = Motions().Select(motion => (Turn: motion, Under: Times(motion, Undone(frame)))).Select(m => (m.Turn, Mirrored: Determinant(m.Turn) < 0, Angle: AngleOf(m.Under))).ToArray();
            bool Least((double[][] Turn, bool Mirrored, double Angle) m) => !m.Mirrored && (m.Angle <= allowed || AngleOf(m.Turn) <= LeastTurn);
            Fit[] least = [.. motions.Where(Least).SelectMany(m => Fits(m.Turn))];
            Stills = [.. plain, .. least];
            var still = Better(Stills);
            Barely = least.Length > 0 && Better(least).Worth > Better(plain).Worth;
            Best = still;
            // Every place back where it was and made as it was, there is nothing to tell.
            var allBack = still.Found.All(f => f.Place == 3);
            if (allBack && still.Found.All(f => f.Made))
            {
                return;
            }

            var turned = new System.Collections.Generic.List<(Fit Fit, int Votes, bool Mirrored, double Angle)>();
            foreach (var (motion, mirrored, angle) in motions.Where(m => !Least(m)))
            {
                var fits = Fits(motion);
                var fit = Better(fits);
                // Better than every way of laying it unturned, by some way of laying it turned so: one has the outline's most, and another
                // what is on it, as where the part was made longer about its middle too.
                var votes = Stills.Min(s => fits.Max(f => Votes(f, s)));
                if (votes <= 0 || (turned.Count > 0 && (votes, fit.Worth).CompareTo((turned[0].Votes, turned[0].Fit.Worth)) < 0))
                {
                    continue;
                }

                if (turned.Count > 0 && (votes, fit.Worth) != (turned[0].Votes, turned[0].Fit.Worth))
                {
                    turned.Clear();
                }

                turned.Add((fit, votes, mirrored, angle));
            }

            turned = [.. turned.OrderBy(t => t.Mirrored).ThenBy(t => System.Math.Round(t.Angle, 3))];
            // Turned so that every place remembered is back: that is nothing to tell where it is so of the whole part, and not only of
            // the places remembered of a part with more.
            if (turned.Count > 0 && !(allBack && WholeBack(turned[0].Fit, still)))
            {
                Best = turned[0].Fit;
                // Two that both put every place back differ by a turn that leaves the part looking as it did: then it is the least of them,
                // as it is no turn at all where the part looks as it did before.
                var first = turned[0];
                turned = [.. turned.Where(t => (t.Mirrored == first.Mirrored && t.Angle < first.Angle + LeastTurn) || t.Fit.Found.Any(f => f.Place < 3))];
                Turns = [.. turned.Select(t => (t.Fit, t.Mirrored, t.Angle))];
            }
        }

        /// <summary>The way of laying it unturned that leaves the whole part as it is looking just as the likeliest turn does: a plate the same on
        /// both sides, mirrored as its corners were rounded, where nobody could see that it was. Null where none does.</summary>
        internal Fit? AsUnturned => _asUnturned.Value;

        private readonly System.Lazy<Fit?> _asUnturned;

        // Whether the part as it is looks the same laid on itself by a turn made beside having stayed.
        private bool WholeBack(Fit moved, Fit still) => All.All(m =>
        {
            var (at, look) = (Applied(Undone(still.Turn), Minus(m.At, still.By)), Applied(Undone(still.Turn), m.Look));
            return Find(moved.Turn, m with { Look = look }, Plus(Applied(moved.Turn, at), moved.By), Applied(moved.Turn, look)).Place == 3;
        });

        // Whether the whole part answers better to a motion than to none, and by how much. What is on a part can't say it was turned
        // where the outline says it wasn't.
        private int Votes(Fit moved, Fit still)
        {
            var (outline, rest) = (0, 0);
            for (var i = 0; i < _marks.Count; i++)
            {
                var (a, b) = (moved.Found[i], still.Found[i]);
                var vote = !a.Made && !b.Made ? System.Math.Min(a.Place - b.Place, 0) // made the way of neither: cut afresh, so its being there says nothing
                    : a.Made == b.Made || (a.Made && a.Place < 3) ? a.Place - b.Place // made so, and not there: chance, as often as not
                    : !a.Made ? -4 // made the way it was: it moved, or stayed, and wasn't turned
                    : b.Place == 3 && a.Place < 3 ? -3 // where it was, and made another way round: a hole whose cutter was turned
                    : 4;
                _ = _marks[i].Outline ? outline += vote : rest += vote;
            }

            return outline >= 0 ? outline + rest : 0;
        }

        private static Fit Better(System.Collections.Generic.IEnumerable<Fit> fits) => fits.MaxBy(f => (f.Worth, -System.Math.Round(Length(f.By), 6)))!;

        // The part as it was, turned so and then moved to where some of its places are places of the part as it is.
        private Fit[] Fits(double[][] turn)
        {
            var moved = _marks.Select(m => (Mark: m, At: Applied(turn, m.At), Look: Applied(turn, m.Look))).ToArray();
            var tries = new System.Collections.Generic.List<double[]> { Minus(_to, Applied(turn, _from)) };
            if (ReferenceEquals(turn, Same))
            {
                tries.Add([0, 0, 0]);
            }

            var cell = 4 * Near;
            var by = new System.Collections.Generic.Dictionary<(long, long, long), (int Count, int Outline, double[] By)>();
            foreach (var m in moved)
            {
                foreach (var n in _some)
                {
                    if (Kin(n.Kind, m.Mark.Kind) && Alike(n, m.Mark, m.Look))
                    {
                        var d = Minus(n.At, m.At);
                        var key = ((long)System.Math.Round(d[0] / cell), (long)System.Math.Round(d[1] / cell), (long)System.Math.Round(d[2] / cell));
                        var outline = m.Mark.Outline && n.Outline ? 1 : 0;
                        by[key] = by.TryGetValue(key, out var had) ? (had.Count + 1, had.Outline + outline, had.By) : (1, outline, d);
                    }
                }
            }

            // What most of the places say, and what most of the outline's do: a grid of holes says so much of its own pitches that a plate
            // turned and made wider would never be tried laid end to end.
            var likely = by.Values.OrderByDescending(v => v.Count).ThenBy(v => System.Math.Round(Length(v.By), 6)).Take(6).ToArray();
            tries.AddRange(likely.Select(v => v.By));
            tries.AddRange(by.Values.Where(v => v.Outline > 0).OrderByDescending(v => v.Outline).ThenBy(v => System.Math.Round(Length(v.By), 6)).Take(2).Except(likely).Select(v => v.By));
            return [.. tries.Select(d => new Fit(turn, d, [.. moved.Select(m => Find(turn, m.Mark, Plus(m.At, d), m.Look))]))];
        }

        // What one place of the part as it was has come to: 3, the like of it where it would be; 2, something of its kind there;
        // 1, the like of it somewhere; 0, nothing. And whether that is made the way round it would be.
        protected (int Place, bool Made) Find(double[][] turn, Mark was, double[] at, double[] look)
        {
            var (made, run) = (Applied(turn, was.Made), Applied(turn, was.Run));
            bool MadeSo(Mark m) => Length(Minus(m.Made, made)) < Slack && Length(Minus(m.Run, run)) < Slack;
            (int Place, bool Made) found = (0, false);
            foreach (var m in Around(at, was.Kind))
            {
                var here = (Alike(m, was, look) ? 3 : 2, MadeSo(m));
                found = here.CompareTo(found) > 0 ? here : found;
            }

            if (found.Place == 0)
            {
                foreach (var m in _looks)
                {
                    if (Kin(m.Kind, was.Kind) && Alike(m, was, look))
                    {
                        found = (1, found.Made || MadeSo(m));
                    }
                }
            }

            return found;
        }

        protected System.Collections.Generic.IEnumerable<Mark> Around(double[] at, string kind)
        {
            var i = System.Array.BinarySearch(_xs, at[0] - Near);
            for (i = i < 0 ? ~i : i; i > 0 && _xs[i - 1] >= at[0] - Near; i--)
            {
            }

            for (; i < All.Length && _xs[i] <= at[0] + Near; i++)
            {
                if (Kin(All[i].Kind, kind) && Length(Minus(All[i].At, at)) <= Near)
                {
                    yield return All[i];
                }
            }
        }

        // How far two directions may be apart and be one: a little under the least turn that is said.
        private const double Slack = 1e-3;

        protected bool Alike(Mark m, Mark was, double[] look) => System.Math.Abs(m.Size - was.Size) <= Near &&
            (Length(Minus(m.Look, look)) < Slack || (m.Kind is "ring" or "arc" && Length(Plus(m.Look, look)) < Slack));

        // The turns and mirrorings that could have been made of the part: those that lay some place of it, as it looks and as it was
        // made, on one of the part as it is; and those that lay two on two, for a part whose places were made afresh.
        private System.Collections.Generic.IEnumerable<double[][]> Motions()
        {
            var found = new System.Collections.Generic.Dictionary<string, (double[][] Turn, int Count)>();
            void Add(double[] a, double[] b, double[] c, double[] d)
            {
                // The one turn, and the one mirroring, that take a to c and b to d.
                if (System.Math.Abs(Length(a) - Length(c)) > Slack || System.Math.Abs(Length(b) - Length(d)) > Slack * Length(b) || System.Math.Abs(Dot(a, b) - Dot(c, d)) > 2 * Slack * Length(b) ||
                    Length(Cross(a, b)) < 0.05 * Length(a) * Length(b) || Length(a) < 0.05 || Length(b) == 0)
                {
                    return;
                }

                var (p, q) = (Basis(a, b), Basis(c, d));
                foreach (var hand in new[] { 1, -1 })
                {
                    double[][] turn = [.. Enumerable.Range(0, 3).Select(i => Enumerable.Range(0, 3).Select(j => q[0][i] * p[0][j] + q[1][i] * p[1][j] + hand * q[2][i] * p[2][j]).ToArray())];
                    var key = string.Join(",", turn.SelectMany(r => r).Select(x => System.Math.Round(x, 3) + 0.0));
                    found[key] = found.TryGetValue(key, out var had) ? (had.Turn, had.Count + 1) : (turn, 1);
                }
            }

            foreach (var m in _marks)
            {
                foreach (var n in _looks)
                {
                    if (n.Kind == m.Kind)
                    {
                        Add(m.Kind == "ring" ? m.Made : m.Look, m.Kind == "ring" ? m.Run : m.Made, n.Kind == "ring" ? n.Made : n.Look, n.Kind == "ring" ? n.Run : n.Made);
                    }
                }
            }

            var (few, far) = (Chosen(_marks, _from, 6), 0.1 * _size);
            var others = Chosen(All, _to, 60);
            foreach (var (a, b) in few.SelectMany(a => few.Select(b => (a, b))).Where(p => Length(Minus(p.a.At, p.b.At)) > far && Length(p.a.Look) > 0))
            {
                var d = Minus(b.At, a.At);
                foreach (var c in others.Where(m => m.Kind == a.Kind && System.Math.Abs(m.Size - a.Size) <= Near))
                {
                    foreach (var e in others.Where(m => m.Kind == b.Kind && System.Math.Abs(m.Size - b.Size) <= Near))
                    {
                        var g = Minus(e.At, c.At);
                        if (System.Math.Abs(Length(g) - Length(d)) <= Near)
                        {
                            Add(a.Look, d, c.Look, g);
                            if (a.Kind is "ring" or "arc")
                            {
                                Add(a.Look, d, Times(c.Look, -1), g);
                            }
                        }
                    }
                }
            }

            return found.Values.OrderByDescending(f => f.Count).Take(240).Select(f => f.Turn);
        }
    }

    /// <summary>The part turned and moved so, and what each remembered place has then come to.</summary>
    internal sealed record Fit(double[][] Turn, double[] By, (int Place, bool Made)[] Found)
    {
        public int Worth { get; } = Found.Sum(f => (f.Place * f.Place * 2) + (f.Made ? 1 : 0));

        /// <summary>How many places are back where this puts them.</summary>
        public int Back { get; } = Found.Count(f => f.Place == 3);

        /// <summary>Whether that tells how the part lies: three places or more, and half of those it still has the like of; or all, of a part with fewer.</summary>
        public bool Told => Back == Found.Length || (Back >= 3 && Most);

        /// <summary>Whether it puts back at least half of the places the part still has the like of.</summary>
        public bool Most => 2 * Back >= Found.Count(f => f.Place > 0);
    }

    // ----- In words

    internal static string TurnWords(double[][] under, double angle)
    {
        double[] axis = [under[2][1] - under[1][2], under[0][2] - under[2][0], under[1][0] - under[0][1]];
        if (Length(axis) < 1e-3)
        {
            // Half a turn, whose axis is what it leaves alone.
            axis = Enumerable.Range(0, 3).Select(k => Plus([under[0][k], under[1][k], under[2][k]], Same[k])).MaxBy(Length)!;
        }

        axis = Unit(axis);
        // Of the two ways to say a turn, the one about the positive way.
        // Turned over as the part is drawn, and not as the frame points: about something that lies flat.
        var over = System.Math.Abs(axis[2]) < 0.1 && angle > 170;
        var (about, by) = axis.MaxBy(x => System.Math.Round(System.Math.Abs(x), 3)) < 0 ? (Times(axis, -1), -angle) : (axis, angle);
        var line = Way(about).TrimStart('+');
        return over ? $"turned over, about {line}," : $"turned by {(angle > 179.9 ? "" : by < 0 ? "−" : "")}{Degrees(angle)} about {line}";
    }

    internal static string Degrees(double angle) => $"{(angle < 10 ? System.Math.Round(angle, 1) : System.Math.Round(angle)).ToString(System.Globalization.CultureInfo.InvariantCulture)}°";

    // A direction as a maker reads it: a shape's own X, Y or Z where it is one.
    internal static string Way(double[] d) =>
        Enumerable.Range(0, 3).Where(i => System.Math.Abs(d[i]) > 1 - 1e-6).Select(i => (d[i] > 0 ? "+" : "−") + "XYZ"[i]).FirstOrDefault() ??
        $"({string.Join(", ", d.Select(x => (System.Math.Round(x, 2) + 0.0).ToString(System.Globalization.CultureInfo.InvariantCulture)))})";

    // ----- Turns, places and directions

    internal static readonly double[][] Same = [[1, 0, 0], [0, 1, 0], [0, 0, 1]];

    // Three directions square to each other, the first along a and the second towards b.
    internal static double[][] Basis(double[] a, double[] b)
    {
        var u = Unit(a);
        var v = Unit(Minus(b, Times(u, Dot(u, b))));
        return [u, v, Cross(u, v)];
    }

    internal static double[] Applied(double[][] turn, double[] p) => [Dot(turn[0], p), Dot(turn[1], p), Dot(turn[2], p)];

    internal static double[][] Undone(double[][] t) => [[t[0][0], t[1][0], t[2][0]], [t[0][1], t[1][1], t[2][1]], [t[0][2], t[1][2], t[2][2]]];

    internal static double[][] Times(double[][] a, double[][] b) => [.. Enumerable.Range(0, 3).Select(i => Enumerable.Range(0, 3).Select(j => Enumerable.Range(0, 3).Sum(k => a[i][k] * b[k][j])).ToArray())];

    internal static double Determinant(double[][] t) => Dot(t[0], Cross(t[1], t[2]));

    // How far a turn turns, in degrees: by its sine as well as its cosine, as near nothing the cosine alone says little.
    internal static double AngleOf(double[][] t) =>
        System.Math.Atan2(Length([t[2][1] - t[1][2], t[0][2] - t[2][0], t[1][0] - t[0][1]]) / 2, (t[0][0] + t[1][1] + t[2][2] - 1) / 2) * 180 / System.Math.PI;

    internal static double Angle(double[] a, double[] b) => System.Math.Atan2(Length(Cross(a, b)), Dot(a, b)) * 180 / System.Math.PI;

    internal static double[] Xyz(Point3D p) => [p.X, p.Y, p.Z];

    internal static double[] Xyz(Vector3D v) => [v.X, v.Y, v.Z];

    internal static double[] Xyz(Direction3D d) => [d.X, d.Y, d.Z];

    internal static double[] Plus(double[] a, double[] b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];

    internal static double[] Minus(double[] a, double[] b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];

    internal static double[] Times(double[] a, double by) => [a[0] * by, a[1] * by, a[2] * by];

    internal static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

    internal static double[] Cross(double[] a, double[] b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];

    internal static double Length(double[] v) => System.Math.Sqrt(Dot(v, v));

    internal static double[] Unit(double[] v) => Length(v) is var l && l > 1e-300 ? Times(v, 1 / l) : [0, 0, 0];
    // </exported>
}
