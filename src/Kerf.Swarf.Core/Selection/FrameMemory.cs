using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Selection;

/// <summary>
/// What a Joint frame remembers of the part it is taken from (C14, C34; docs/assemblies.md), and what it says once that has changed.
/// <para>
/// It remembers the part's own <b>places</b> (<see cref="Mark"/>): its corners and the centres of its round edges, how each looks, which
/// way round each was made, and which of them the pick was. Everything it says comes of one question: which motion puts those places
/// where the part has them now? If staying as it was, or going with the frame, answers best, nothing was turned. If some other turn or
/// mirroring answers better, the part was turned under its frame. And with the part laid on itself, where the picked thing was and where
/// it is say whether it is the same thing.
/// </para>
/// <para>
/// A place's <i>made</i> way (where a circle starts, which way an edge runs) is no part of where a frame is. It is here because it
/// tells a hole that moved from a part that turned where their places can't: a moved hole starts where it did, and a turned one doesn't.
/// </para>
/// </summary>
public static class FrameMemory
{
    // <exported>
    /// <summary>The code of what is said (C14), the same as a selection's that changed.</summary>
    public const string Changed = "swarf.selection-changed";

    /// <summary>How far a frame's Z or X may turn on its part, in degrees, before it is said.</summary>
    public const double TurnAllowed = 5;

    /// <summary>The least the part may be turned under its frame, in degrees, to be said: less can't be told from rounding.</summary>
    public const double LeastTurn = 0.1;

    /// <summary>How many places are remembered. A part with more is remembered by the picked thing's, those like it nearest to it, the
    /// outline's and then the rarest, so a change that shows only in the others isn't noticed.</summary>
    public const int Most = 40;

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

    /// <summary>
    /// A frame as it is remembered.
    /// </summary>
    /// <param name="Origin">Where it is, before it is moved or turned by its own figures.</param>
    /// <param name="X">Which way its X points.</param>
    /// <param name="Z">Which way its Z points.</param>
    /// <param name="Of">The size, along its own X, Y and Z, of what its origin is the middle or an end of.</param>
    /// <param name="Centre">The middle of the box round the shape.</param>
    /// <param name="Size">That box's size.</param>
    /// <param name="How">How it was set: Points, Where, and Zero from with what that is picked from.</param>
    /// <param name="Marks">The places remembered, <see cref="Most"/> at most.</param>
    public sealed record Held(double[] Origin, double[] X, double[] Z, double[] Of, double[] Centre, double[] Size, System.Collections.Generic.IReadOnlyList<string> How, System.Collections.Generic.IReadOnlyList<Mark> Marks)
    {
        /// <summary>Every place of the shape, for one worked out now: what is remembered is looked for among them all, so which are
        /// remembered can't matter to where they are found. Never stored.</summary>
        public System.Collections.Generic.IReadOnlyList<Mark>? All { get; init; }

        /// <summary>Which way its X pointed when it was made or last remembered by the maker, where that isn't <see cref="X"/>: the places
        /// follow the part from edit to edit, and small turns that add up are still measured from the first.</summary>
        public double[]? FirstX { get; init; }

        /// <summary>The same of its Z.</summary>
        public double[]? FirstZ { get; init; }

        /// <summary>What was said of it after an earlier edit and hasn't been answered, or null. The places are then as they were before that,
        /// and only the part being so again clears it, but for the maker's answer.
        /// In the app its lengths are carried, so it is said in the document's unit, whatever that is by then; the file keeps them
        /// (<c>InWords.Pieces</c>).</summary>
        public string? Doubt { get; init; }

        public bool Equals(Held? other) => other is not null && ToString() == other.ToString();

        public override int GetHashCode() => ToString().GetHashCode(System.StringComparison.Ordinal);

        public override string ToString()
        {
            static string J(double[] xs) => string.Join(",", xs.Select(x => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
            return $"{(Doubt is null ? "" : $"{Doubt};")}{(FirstX is null ? "" : $"fx={J(FirstX)};")}{(FirstZ is null ? "" : $"fz={J(FirstZ)};")}{J(Origin)};{J(X)};{J(Z)};{J(Of)};{J(Centre)};{J(Size)};{string.Join("/", How)};" +
                   string.Join("|", Marks.Select(m => $"{m.Kind},{m.Outline},{m.Picked},{J(m.At)},{J([m.Size])},{J(m.Look)},{J(m.Made)},{J(m.Run)}"));
        }
    }

    /// <summary>A frame to be remembered, or compared with one that is.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="of">The size of what its origin is the middle or an end of.</param>
    /// <param name="item">The face or the edge it is taken from.</param>
    /// <param name="shape">The shape that is of.</param>
    /// <param name="how">How it is set.</param>
    public static Held Take(Frame3D frame, double[] of, object item, ModelShape shape, params string[] how)
    {
        var box = Boxes.Of(shape).Known;
        double[] centre = box is { IsEmpty: false } b ? [b.Center.X, b.Center.Y, b.Center.Z] : [0, 0, 0];
        double[] size = box is { IsEmpty: false } s ? [s.Maximum.X - s.Minimum.X, s.Maximum.Y - s.Minimum.Y, s.Maximum.Z - s.Minimum.Z] : [0, 0, 0];
        // As fine as the part is small: a ten-thousandth of a millimetre is nothing of a plate and a good deal of a watch's part.
        var places = System.Math.Clamp(6 - (int)System.Math.Ceiling(System.Math.Log10(System.Math.Max(Length(size), 1e-9))), 4, 12);
        double[] At(double[] p) => [.. p.Select(x => System.Math.Round(x, places) + 0.0)];
        double[] Way(double[] d) => [.. d.Select(x => System.Math.Round(x, 6) + 0.0)];
        var origin = Xyz(frame.Origin);
        Mark[] all = [.. MarksOf(shape, item).Select(m => m with { At = At(m.At), Size = At([m.Size])[0], Look = Way(m.Look), Made = Way(m.Made), Run = Way(m.Run) })];
        return new Held(At(origin), Way(Xyz(frame.XDirection)), Way(Xyz(frame.ZDirection)), At(of), At(centre), At(size), how, Chosen(all, origin, Most)) { All = all };
    }

    /// <summary>In the exported code, a frame checked against what its node remembers, and warned of as the node is.</summary>
    public static void Checked(Held now, Held then)
    {
        if (Differences(then, now) is { } said)
        {
            Warned.Add(Changed, said);
        }
    }

    // ----- A part's places

    private static System.Collections.Generic.List<Mark> MarksOf(ModelShape shape, object item)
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
    private static System.Collections.Generic.IEnumerable<double[]> Bulges(System.Func<double, double[]> at)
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
    private static Mark[] Chosen(System.Collections.Generic.IReadOnlyList<Mark> all, double[] origin, int most)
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

    // ----- What is said

    /// <summary>What is to be said of a frame that was remembered as <paramref name="then"/> and is now <paramref name="now"/>; null where it went where its part did.</summary>
    public static string? Differences(Held then, Held now)
    {
        if (then.Doubt is { } doubt)
        {
            return Back(then, now) ? null : doubt;
        }

        var said = new System.Collections.Generic.List<string>();
        var (sameWay, sameZero) = (then.How[0] == now.How[0], then.How[0] == now.How[0] && then.How[2] == now.How[2]);
        // Set to point another way since, its Z is compared as the line it is along.
        double[] Along(double[] was) => !sameWay && Dot(was, now.Z) < 0 ? Times(was, -1) : was;
        var (z, first) = (Along(then.Z), Along(then.FirstZ ?? then.Z));
        if (Angle(first, now.Z) is var tipped && tipped > TurnAllowed)
        {
            said.Add($"The way it points has turned by {Degrees(tipped)} in its part, as that is drawn: it now points along {Way(now.Z)}, where it pointed along {Way(then.FirstZ ?? then.Z)} when this was made.");
        }
        else if (sameZero && Spun(then, now) is var spun && spun > TurnAllowed)
        {
            said.Add($"Its X, where a turn is counted from, has turned by {Degrees(spun)} in its part, as that is drawn: it is now along {Way(now.X)}, where it was along {Way(then.FirstX ?? then.X)} when this was made.");
        }

        var part = new Laying(then, now, sameZero ? Turning(then.X, then.Z, now.X, now.Z) : Turning(z, now.Z), said.Count == 0);
        if (said.Count == 0 && part.Turned is { } turned)
        {
            said.Add($"{(part.Swapped is { } swapped ? $"{swapped}, or it was turned or mirrored where it is drawn. This points as it did." : $"Its part now lies as if it had been {turned} where it is drawn, and this points as it did.")} {part.Elsewhere ?? "So it may be on another side of the part, or the other way round on it."}");
        }
        else if (part.Elsewhere is { } elsewhere)
        {
            said.Insert(0, elsewhere);
        }
        else if (then.How[1] == now.How[1] && Slid(then, now) is { } slid)
        {
            said.Add(slid);
        }

        return said.Count > 0 ? string.Join(" ", said) : null;
    }

    // <not-exported>
    /// <summary>How a doubt begins that is of the pick alone, which remembering the pick answers too.</summary>
    public const string PickDoubted = "Its face or edge was warned of after an earlier change, and that isn't answered yet: ";

    /// <summary>
    /// What is to be remembered as the next edit is made, of a frame remembered as <paramref name="then"/> and worked out since as
    /// <paramref name="now"/>. With nothing to say of it, its places as they are now, so each comparison is over one edit; only the first ways
    /// it pointed are kept, so small turns still add up. With something to say, that, beside the places as they were: it stands until it is
    /// answered, whatever is changed next.
    /// </summary>
    /// <param name="then">What was remembered.</param>
    /// <param name="now">The frame since.</param>
    /// <param name="ofPick">What is said of the face or the edge it is taken from, by the selector that picks it: that is measured from when it
    /// was picked, so a later change could quieten it with nothing answered. Null where nothing is.</param>
    public static Held Followed(Held then, Held now, string? ofPick = null)
    {
        if (then with { FirstX = null, FirstZ = null } is var bare && bare.Equals(now))
        {
            return then;
        }

        if (Differences(then, now) is { } said)
        {
            return then.Doubt is null ? then with { Doubt = $"Said after an earlier change, and not answered yet: {said}", All = null } : then;
        }

        if (ofPick is not null)
        {
            return then with { Doubt = $"{PickDoubted}{ofPick}", All = null };
        }

        var sameWay = then.How[0] == now.How[0];
        if (then.Doubt is null && new Laying(then, now, Turning(then.X, then.Z, now.X, now.Z), false).Barely)
        {
            return then; // turned by less than is ever said: measured from where it was, so many of those add up too
        }

        double[]? First(double[] was, double[] isNow) => was.SequenceEqual(isNow) ? null : was;
        return now with
        {
            All = null, FirstZ = sameWay ? First(then.FirstZ ?? then.Z, now.Z) : null, FirstX = sameWay && then.How[2] == now.How[2] ? First(then.FirstX ?? then.X, now.X) : null,
        };
    }

    /// <summary>A frame put in from a copy whose original isn't there to say what its part has been through: if the part isn't as it was when
    /// that was remembered, one comparison can't be trusted, so it is said.</summary>
    public static Held Pasted(Held then) => then.Doubt is not null ? then : then with
    {
        Doubt = "It was pasted from a copy, and its part isn't now as it was when that was remembered. So it may be taken from another place on it.",
    };

    // </not-exported>
    // Whether the part, and the frame on it, are as they were: every place remembered, looking and made as it was, and no more of them.
    private static bool Back(Held then, Held now)
    {
        var fine = Fine(then, now);
        bool Near(double[] a, double[] b) => Length(Minus(a, b)) <= fine;
        bool Way(double[] a, double[] b) => Length(Minus(a, b)) < 1e-3;
        return then.Marks.Count == now.Marks.Count && Near(then.Centre, now.Centre) && Near(then.Size, now.Size) &&
               (then.How[1] != now.How[1] || Near(then.Origin, now.Origin)) && (then.How[0] != now.How[0] || (Way(then.Z, now.Z) && (then.How[2] != now.How[2] || Way(then.X, now.X)))) &&
               then.Marks.All(m => now.Marks.Any(n => n.Kind == m.Kind && n.Picked == m.Picked && Near(n.At, m.At) && System.Math.Abs(n.Size - m.Size) <= fine && Way(n.Look, m.Look) && Way(n.Made, m.Made) && Way(n.Run, m.Run)));
    }

    // Whether the part has the same things on it, each looking and made as it was, however they were moved or resized.
    private static bool SameThings(Held then, Held now)
    {
        string Thing(Mark m) => $"{m.Kind},{m.Outline},{m.Picked},{string.Join(",", m.Look.Concat(m.Made).Concat(m.Run).Select(x => System.Math.Round(x, 2) + 0.0))}";
        return then.Marks.Count == now.Marks.Count && then.Marks.Count < Most && then.Marks.Select(Thing).Order(System.StringComparer.Ordinal).SequenceEqual(now.Marks.Select(Thing).Order(System.StringComparer.Ordinal));
    }

    // How far a frame's X has turned about its Z since it was made, once its Z is laid where it is now.
    private static double Spun(Held then, Held now) => Angle(Applied(Turning(then.FirstZ ?? then.Z, now.Z), then.FirstX ?? then.X), now.X);

    // Whether the origin has moved on the part because what it is the middle or an end of was made longer or shorter. Along an axis
    // where that size is what it was, the origin went where the whole face or edge went, which is what a frame is for. Where the
    // part was resized, the origin is where it was from one of the part's sides, from its middle, or at the same part of the way.
    private static string? Slid(Held then, Held now)
    {
        // The same things on it as before, so the face or edge is the one it was, longer or shorter: a step made thicker.
        if (SameThings(then, now))
        {
            return null;
        }

        var fine = Fine(then, now);
        // Measured along the frame's own ways, so tilting the part changes no size; then which of the part's X, Y and Z a change is along.
        double[][] ways = [now.X, Cross(now.Z, now.X), now.Z];
        var by = new double[3];
        for (var i = 0; i < 3; i++)
        {
            var grown = Enumerable.Range(0, 3).Sum(k => System.Math.Abs((now.Of[k] - then.Of[k]) * ways[k][i]));
            if (grown <= fine)
            {
                continue;
            }

            var (from, fromNow, grew) = (then.Origin[i] - then.Centre[i], now.Origin[i] - now.Centre[i], (now.Size[i] - then.Size[i]) / 2);
            double[] kept = [now.Origin[i] - then.Origin[i], fromNow - from, fromNow - from + grew, fromNow - from - grew, then.Size[i] > fine ? fromNow - from * now.Size[i] / then.Size[i] : double.MaxValue];
            // Its middle, or an end, moves no further than the size did: one that went further went with the whole face, as a slope's does that is made steeper.
            by[i] = kept.Min(System.Math.Abs) is var slid && slid <= grown + fine ? slid : 0;
        }

        string Long(double[] size) => size.Where(s => s > fine).ToArray() is { Length: > 0 } some ? $"{string.Join(" × ", some.Select(x => Figure(x, now)))} mm{(some.Length == 1 ? " long" : "")}" : "a point";
        return Length(by) <= fine ? null
            : $"Its origin has moved {Figure(Length(by), now)} mm on its part, as what it is the middle or the end of is now {Long(now.Of)}, where it was {Long(then.Of)} when this was made.";
    }

    private static bool Kin(string a, string b) => a == b || (a is "ring" or "arc" && b is "ring" or "arc");

    // How near two places are to be one: finer than anything a maker would mean, and coarser than what is remembered.
    private static double Fine(Held then, Held now) => 3e-5 * System.Math.Max(Length(then.Size), Length(now.Size));

    /// <summary>The part as it was, laid on the part as it is: whether it was turned under its frame, and whether what is picked is what was.</summary>
    private sealed class Laying
    {
        private readonly Held _then, _now;
        private readonly Mark[] _all, _some;
        private readonly double[] _xs;
        private readonly Mark[] _looks;
        private readonly double _fine;

        /// <summary>How the part was turned, in words, or null.</summary>
        public string? Turned { get; }

        /// <summary>With <see cref="Turned"/>, that two of its sizes look swapped, in words, where nothing on it was made another way round.</summary>
        public string? Swapped { get; }

        /// <summary>Whether it was turned under its frame by less than is ever said.</summary>
        public bool Barely { get; }

        /// <summary>That what is picked isn't what was, in words, or null: words that follow <see cref="Turned"/>'s where that is said too.</summary>
        public string? Elsewhere { get; }

        public Laying(Held then, Held now, double[][] frame, bool tellTurned)
        {
            (_then, _now, _fine) = (then, now, Fine(then, now));
            _all = [.. (now.All ?? now.Marks).OrderBy(m => m.At[0])];
            _some = Chosen(_all, now.Origin, 4 * Most);
            _xs = [.. _all.Select(m => m.At[0])];
            _looks = [.. _all.DistinctBy(m => (m.Kind, System.Math.Round(m.Size, 6), string.Join(",", m.Look.Concat(m.Made).Concat(m.Run).Select(x => System.Math.Round(x, 3) + 0.0))))];
            if (then.Marks.Count == 0 || _all.Length == 0)
            {
                return;
            }

            // A tilted part's frame, whose X is laid flat across its Z, turns on it a little of itself.
            var allowed = LeastTurn + 0.03 * Angle(then.Z, now.Z);
            var motions = Motions().Select(motion => (Turn: motion, Under: Times(motion, Undone(frame)))).Select(m => (m.Turn, Mirrored: Determinant(m.Turn) < 0, Angle: AngleOf(m.Under))).ToArray();
            bool Least((double[][] Turn, bool Mirrored, double Angle) m) => !m.Mirrored && (m.Angle <= allowed || AngleOf(m.Turn) <= LeastTurn);
            // Not turned: as it was drawn, or gone with its frame, or turned by less than is ever said.
            Fit[] plain = [.. Fits(Same), .. Fits(frame)];
            Fit[] least = [.. motions.Where(Least).SelectMany(m => Fits(m.Turn))];
            Fit[] stills = [.. plain, .. least];
            var still = Best(stills);
            Barely = least.Length > 0 && Best(least).Worth > Best(plain).Worth;
            var best = still;
            // Every place back where it was and made as it was, there is nothing to tell.
            var allBack = still.Found.All(f => f.Place == 3);
            if (!allBack || still.Found.Any(f => !f.Made))
            {
                (Fit Fit, int Votes, bool Mirrored, double Angle)? turned = null;
                foreach (var (motion, mirrored, angle) in motions.Where(m => !Least(m)))
                {
                    var fit = Best(Fits(motion));
                    // Better than every way of laying it unturned: one of those has the outline's most, and another what is on it.
                    var votes = stills.Min(s => Votes(fit, s));
                    if (votes > 0 && (turned is not { } t || (votes, fit.Worth, !mirrored, -System.Math.Round(angle, 3)).CompareTo((t.Votes, t.Fit.Worth, !t.Mirrored, -System.Math.Round(t.Angle, 3))) > 0))
                    {
                        turned = (fit, votes, mirrored, angle);
                    }
                }

                // Turned so that every place remembered is back: that is nothing to tell where it is so of the whole part, and not only of
                // the places remembered of a part with more.
                if (turned is { } found && !(allBack && WholeBack(found.Fit, still)))
                {
                    best = found.Fit;
                    Turned = found.Mirrored ? "mirrored" : Words(Times(found.Fit.Turn, Undone(frame)), found.Angle);
                    Swapped = Exchanged(then.Marks.Select((m, i) => (m.Outline, Made: stills.Any(s => s.Found[i].Made))).Where(m => m.Outline).All(m => m.Made));
                }
            }

            Elsewhere = Gone(best, tellTurned && Turned is not null);
        }

        // Whether the part as it is looks the same laid on itself by a turn made beside having stayed.
        private bool WholeBack(Fit moved, Fit still) => _all.All(m =>
        {
            var (at, look) = (Applied(Undone(still.Turn), Minus(m.At, still.By)), Applied(Undone(still.Turn), m.Look));
            return Find(moved.Turn, m with { Look = look }, Plus(Applied(moved.Turn, at), moved.By), Applied(moved.Turn, look)).Place == 3;
        });

        // Two of the box's sizes changed for each other, and its corners made the way they were: more likely that than a turn.
        private string? Exchanged(bool madeSo)
        {
            for (var i = 0; madeSo && i < 3; i++)
            {
                var (j, k) = ((i + 1) % 3, (i + 2) % 3);
                var (a, b) = (System.Math.Min(i, j), System.Math.Max(i, j));
                if (System.Math.Abs(_then.Size[i] - _now.Size[j]) <= _fine && System.Math.Abs(_then.Size[j] - _now.Size[i]) <= _fine && System.Math.Abs(_then.Size[k] - _now.Size[k]) <= _fine &&
                    System.Math.Abs(_then.Size[i] - _then.Size[j]) > _fine)
                {
                    return $"Its part's sizes along {"XYZ"[a]} and {"XYZ"[b]} look swapped, {Figure(_then.Size[a], _now)} × {Figure(_then.Size[b], _now)} mm to {Figure(_now.Size[a], _now)} × {Figure(_now.Size[b], _now)} mm";
                }
            }

            return null;
        }

        private string Words(double[][] under, double angle)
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

        // Whether the whole part answers better to a motion than to none, and by how much. What is on a part can't say it was turned
        // where the outline says it wasn't.
        private int Votes(Fit moved, Fit still)
        {
            var (outline, rest) = (0, 0);
            for (var i = 0; i < _then.Marks.Count; i++)
            {
                var (a, b) = (moved.Found[i], still.Found[i]);
                var vote = !a.Made && !b.Made ? System.Math.Min(a.Place - b.Place, 0) // made the way of neither: cut afresh, so its being there says nothing
                    : a.Made == b.Made || (a.Made && a.Place < 3) ? a.Place - b.Place // made so, and not there: chance, as often as not
                    : !a.Made ? -4 // made the way it was: it moved, or stayed, and wasn't turned
                    : b.Place == 3 && a.Place < 3 ? -3 // where it was, and made another way round: a hole whose cutter was turned
                    : 4;
                _ = _then.Marks[i].Outline ? outline += vote : rest += vote;
            }

            return outline >= 0 ? outline + rest : 0;
        }

        private static Fit Best(System.Collections.Generic.IEnumerable<Fit> fits) => fits.MaxBy(f => (f.Worth, -System.Math.Round(Length(f.By), 6)))!;

        // The part as it was, turned so and then moved to where some of its places are places of the part as it is.
        private Fit[] Fits(double[][] turn)
        {
            var moved = _then.Marks.Select(m => (Mark: m, At: Applied(turn, m.At), Look: Applied(turn, m.Look))).ToArray();
            var tries = new System.Collections.Generic.List<double[]> { Minus(_now.Origin, Applied(turn, _then.Origin)) };
            if (ReferenceEquals(turn, Same))
            {
                tries.Add([0, 0, 0]);
            }

            var cell = 4 * _fine;
            var by = new System.Collections.Generic.Dictionary<(long, long, long), (int Count, double[] By)>();
            foreach (var m in moved)
            {
                foreach (var n in _some)
                {
                    if (Kin(n.Kind, m.Mark.Kind) && Alike(n, m.Mark, m.Look))
                    {
                        var d = Minus(n.At, m.At);
                        var key = ((long)System.Math.Round(d[0] / cell), (long)System.Math.Round(d[1] / cell), (long)System.Math.Round(d[2] / cell));
                        by[key] = by.TryGetValue(key, out var had) ? (had.Count + 1, had.By) : (1, d);
                    }
                }
            }

            tries.AddRange(by.Values.OrderByDescending(v => v.Count).ThenBy(v => System.Math.Round(Length(v.By), 6)).Take(6).Select(v => v.By));
            return [.. tries.Select(d => new Fit(turn, d, [.. moved.Select(m => Find(turn, m.Mark, Plus(m.At, d), m.Look))]))];
        }

        // What one place of the part as it was has come to: 3, the like of it where it would be; 2, something of its kind there;
        // 1, the like of it somewhere; 0, nothing. And whether that is made the way round it would be.
        private (int Place, bool Made) Find(double[][] turn, Mark was, double[] at, double[] look)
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

        private System.Collections.Generic.IEnumerable<Mark> Around(double[] at, string kind)
        {
            var i = System.Array.BinarySearch(_xs, at[0] - _fine);
            for (i = i < 0 ? ~i : i; i > 0 && _xs[i - 1] >= at[0] - _fine; i--)
            {
            }

            for (; i < _all.Length && _xs[i] <= at[0] + _fine; i++)
            {
                if (Kin(_all[i].Kind, kind) && Length(Minus(_all[i].At, at)) <= _fine)
                {
                    yield return _all[i];
                }
            }
        }

        // How far two directions may be apart and be one: a little under the least turn that is said.
        private const double Slack = 1e-3;

        private bool Alike(Mark m, Mark was, double[] look) => System.Math.Abs(m.Size - was.Size) <= _fine &&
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

            foreach (var m in _then.Marks)
            {
                foreach (var n in _looks)
                {
                    if (n.Kind == m.Kind)
                    {
                        Add(m.Kind == "ring" ? m.Made : m.Look, m.Kind == "ring" ? m.Run : m.Made, n.Kind == "ring" ? n.Made : n.Look, n.Kind == "ring" ? n.Run : n.Made);
                    }
                }
            }

            var (few, far) = (Chosen(_then.Marks, _then.Origin, 6), 0.1 * Length(_then.Size));
            var others = Chosen(_all, _now.Origin, 60);
            foreach (var (a, b) in few.SelectMany(a => few.Select(b => (a, b))).Where(p => Length(Minus(p.a.At, p.b.At)) > far && Length(p.a.Look) > 0))
            {
                var d = Minus(b.At, a.At);
                foreach (var c in others.Where(m => m.Kind == a.Kind && System.Math.Abs(m.Size - a.Size) <= _fine))
                {
                    foreach (var e in others.Where(m => m.Kind == b.Kind && System.Math.Abs(m.Size - b.Size) <= _fine))
                    {
                        var g = Minus(e.At, c.At);
                        if (System.Math.Abs(Length(g) - Length(d)) <= _fine)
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

        // Whether, the part laid on itself, what is picked is somewhere else than it was, and another thing is or was concerned: the
        // like of what was picked is still where that was; or what is picked now is where something else was. A thing that only
        // moved is followed, and nothing is said.
        private string? Gone(Fit fit, bool afterTurned)
        {
            double[] There(Mark m) => Plus(Applied(fit.Turn, m.At), fit.By);
            Mark[] was = [.. _then.Marks.Where(m => m.Picked)], now = [.. _all.Where(m => m.Picked)];
            if (was.Length == 0 || now.Length == 0 || was.Any(m => Around(There(m), m.Kind).Any(n => n.Picked)))
            {
                return null;
            }

            var others = _then.Marks.Where(m => !m.Picked).Select(m => (m.Kind, At: There(m))).ToArray();
            var stillThere = 2 * was.Count(m => Find(fit.Turn, m, There(m), Applied(fit.Turn, m.Look)).Place == 3) > was.Length;
            var anothers = 2 * now.Count(m => others.Any(o => Kin(o.Kind, m.Kind) && Length(Minus(o.At, m.At)) <= _fine)) > now.Length;
            var (from, to) = (Said(Plus(Applied(fit.Turn, _then.Origin), fit.By)), Said(_now.Origin));
            if (afterTurned)
            {
                return stillThere ? $"If it was, this is now taken from another place on it: what it was taken from is at {from}."
                    : anothers ? $"If it was, this is now taken from where another thing was, at {to}: what it was taken from, at {from}, isn't there now."
                    : null;
            }

            return stillThere ? $"It is now taken from another place on its part, at {to}: there is still one like the one it was taken from where that was, at {from}."
                : anothers ? $"It is now taken from where another thing was when this was made, at {to}: what it was taken from, at {from}, isn't there now."
                : Shifted(fit, was, now);
        }

        // Whether, the part itself having stayed, the things like what was picked have all moved and the frame has gone to another of them: a
        // ring of holes begun at another angle. Each is taken to have gone as little as may be, all of them together, which is right of any
        // made further apart, nearer, along or out from a middle, however far; and of a ring turned by up to half the way to its next.
        private string? Shifted(Fit fit, Mark[] was, Mark[] now)
        {
            // A part with more places than are remembered doesn't say where every one of them was.
            if (_then.Marks.Count >= Most || was.FirstOrDefault(m => now.Any(n => Likes(n, m, fit))) is not { } mine)
            {
                return null;
            }

            var like = _then.Marks.Select(m => Likes(m with { Look = Applied(fit.Turn, m.Look) }, mine, fit)).ToArray();
            Mark[] olds = [.. _then.Marks.Where((_, i) => like[i])], news = [.. _all.Where(n => Likes(n, mine, fit))];
            bool[] rest = [.. fit.Found.Where((_, i) => !like[i]).Select(f => f.Place == 3)];
            if (news.Length is < 2 or > 200 || 2 * rest.Count(f => f) <= rest.Length)
            {
                return null;
            }

            double[] There(Mark m) => Plus(Applied(fit.Turn, m.At), fit.By);
            double[][] cost = [.. olds.Select(o => news.Select(n => Minus(n.At, There(o)) is var d ? Dot(d, d) : 0).ToArray())];
            var at = System.Array.IndexOf(olds, mine);
            var (least, goes) = Cheapest(cost, at);
            // The least it could be with the frame on the one it was on: every other way for it costs more than all the rest together.
            var never = 1e3 * (olds.Length + 1) * cost.Max(row => row.Max());
            var kept = Enumerable.Range(0, news.Length).Where(j => news[j].Picked)
                .Min(j => Cheapest([.. cost.Select((row, i) => row.Select((c, k) => (i == at) == (k == j) ? c : never).ToArray())], at).Cost);
            if (kept - least <= 1e-3 * kept)
            {
                return null;
            }

            var instead = goes < 0 ? "" : $", and the one it was on looks to be at {Said(Plus(Plus(Applied(fit.Turn, _then.Origin), fit.By), Minus(news[goes].At, There(mine))))}";
            return $"The things like the one it was taken from have moved, and this may now be on another of them: it is at {Said(_now.Origin)}{instead}.";
        }

        private bool Likes(Mark m, Mark was, Fit fit) => Kin(m.Kind, was.Kind) && Alike(m, was, Applied(fit.Turn, was.Look));

        // The least that pairs can cost, each of the fewer with one of the more, and which one a row is given; -1 for none.
        private static (double Cost, int Of) Cheapest(double[][] cost, int of)
        {
            var (n, m) = (cost.Length, cost[0].Length);
            if (n > m)
            {
                double[][] over = [.. Enumerable.Range(0, m).Select(j => cost.Select(row => row[j]).ToArray())];
                var turned = Pairs(over);
                return (turned.Select((i, j) => cost[i][j]).Sum(), System.Array.IndexOf(turned, of));
            }

            var pairs = Pairs(cost);
            return (pairs.Select((j, i) => cost[i][j]).Sum(), pairs[of]);
        }

        // Which column each row is given, for the least sum: a row at a time, each moving those before it along where that costs less.
        private static int[] Pairs(double[][] cost)
        {
            var (n, m) = (cost.Length, cost[0].Length);
            var (rows, columns, held, from) = (new double[n + 1], new double[m + 1], new int[m + 1], new int[m + 1]);
            for (var i = 1; i <= n; i++)
            {
                held[0] = i;
                var (at, least, done) = (0, Enumerable.Repeat(double.MaxValue, m + 1).ToArray(), new bool[m + 1]);
                do
                {
                    done[at] = true;
                    var (row, by, next) = (held[at], double.MaxValue, 0);
                    for (var j = 1; j <= m; j++)
                    {
                        if (done[j])
                        {
                            continue;
                        }

                        var over = cost[row - 1][j - 1] - rows[row] - columns[j];
                        if (over < least[j])
                        {
                            (least[j], from[j]) = (over, at);
                        }

                        if (least[j] < by)
                        {
                            (by, next) = (least[j], j);
                        }
                    }

                    for (var j = 0; j <= m; j++)
                    {
                        if (done[j])
                        {
                            rows[held[j]] += by;
                            columns[j] -= by;
                        }
                        else
                        {
                            least[j] -= by;
                        }
                    }

                    at = next;
                }
                while (held[at] != 0);

                for (; at != 0; at = from[at])
                {
                    held[at] = held[from[at]];
                }
            }

            var given = new int[n];
            for (var j = 1; j <= m; j++)
            {
                if (held[j] > 0)
                {
                    given[held[j] - 1] = j - 1;
                }
            }

            return given;
        }

        private string Said(double[] p) => $"({string.Join(", ", p.Select(x => Figure(x, _now)))}) mm";
    }

    /// <summary>The part turned and moved so, and what each remembered place has then come to.</summary>
    private sealed record Fit(double[][] Turn, double[] By, (int Place, bool Made)[] Found)
    {
        public int Worth { get; } = Found.Sum(f => (f.Place * f.Place * 2) + (f.Made ? 1 : 0));
    }

    // ----- Figures

    private static string Degrees(double angle) => $"{(angle < 10 ? System.Math.Round(angle, 1) : System.Math.Round(angle)).ToString(System.Globalization.CultureInfo.InvariantCulture)}°";

    // To a hundredth of a millimetre, or as much finer as the part is small.
    private static string Figure(double x, Held of)
    {
        var places = System.Math.Clamp(3 - (int)System.Math.Floor(System.Math.Log10(System.Math.Max(Length(of.Size), 1e-9))), 2, 12);
        return /*<*/InWords.Figure(x, /*>*/(System.Math.Round(x, places) + 0.0).ToString("0.############", System.Globalization.CultureInfo.InvariantCulture)/*<*/, places)/*>*/;
    }

    // A direction as a maker reads it: a shape's own X, Y or Z where it is one.
    private static string Way(double[] d) =>
        Enumerable.Range(0, 3).Where(i => System.Math.Abs(d[i]) > 1 - 1e-6).Select(i => (d[i] > 0 ? "+" : "−") + "XYZ"[i]).FirstOrDefault() ??
        $"({string.Join(", ", d.Select(x => (System.Math.Round(x, 2) + 0.0).ToString(System.Globalization.CultureInfo.InvariantCulture)))})";

    private static readonly double[][] Same = [[1, 0, 0], [0, 1, 0], [0, 0, 1]];

    // The turn that takes one X and Z to another.
    private static double[][] Turning(double[] x, double[] z, double[] nowX, double[] nowZ)
    {
        var (p, q) = (Basis(z, x), Basis(nowZ, nowX));
        return [.. Enumerable.Range(0, 3).Select(i => Enumerable.Range(0, 3).Select(j => Enumerable.Range(0, 3).Sum(k => q[k][i] * p[k][j])).ToArray())];
    }

    // The least turn that takes one direction to another.
    private static double[][] Turning(double[] z, double[] nowZ)
    {
        var across = Cross(z, nowZ);
        if (Length(across) < 1e-9)
        {
            // Along each other, or against: then about whichever axis is most nearly square to it.
            across = Cross(z, Same.MinBy(a => System.Math.Abs(Dot(a, z)))!);
        }

        return Turning(across, z, across, nowZ);
    }

    // Three directions square to each other, the first along a and the second towards b.
    private static double[][] Basis(double[] a, double[] b)
    {
        var u = Unit(a);
        var v = Unit(Minus(b, Times(u, Dot(u, b))));
        return [u, v, Cross(u, v)];
    }

    private static double[] Applied(double[][] turn, double[] p) => [Dot(turn[0], p), Dot(turn[1], p), Dot(turn[2], p)];

    private static double[][] Undone(double[][] t) => [[t[0][0], t[1][0], t[2][0]], [t[0][1], t[1][1], t[2][1]], [t[0][2], t[1][2], t[2][2]]];

    private static double[][] Times(double[][] a, double[][] b) => [.. Enumerable.Range(0, 3).Select(i => Enumerable.Range(0, 3).Select(j => Enumerable.Range(0, 3).Sum(k => a[i][k] * b[k][j])).ToArray())];

    private static double Determinant(double[][] t) => Dot(t[0], Cross(t[1], t[2]));

    // How far a turn turns, in degrees: by its sine as well as its cosine, as near nothing the cosine alone says little.
    private static double AngleOf(double[][] t) =>
        System.Math.Atan2(Length([t[2][1] - t[1][2], t[0][2] - t[2][0], t[1][0] - t[0][1]]) / 2, (t[0][0] + t[1][1] + t[2][2] - 1) / 2) * 180 / System.Math.PI;

    private static double Angle(double[] a, double[] b) => System.Math.Atan2(Length(Cross(a, b)), Dot(a, b)) * 180 / System.Math.PI;

    private static double[] Xyz(Point3D p) => [p.X, p.Y, p.Z];

    private static double[] Xyz(Vector3D v) => [v.X, v.Y, v.Z];

    private static double[] Xyz(Direction3D d) => [d.X, d.Y, d.Z];

    private static double[] Plus(double[] a, double[] b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];

    private static double[] Minus(double[] a, double[] b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];

    private static double[] Times(double[] a, double by) => [a[0] * by, a[1] * by, a[2] * by];

    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

    private static double[] Cross(double[] a, double[] b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];

    private static double Length(double[] v) => System.Math.Sqrt(Dot(v, v));

    private static double[] Unit(double[] v) => Length(v) is var l && l > 1e-300 ? Times(v, 1 / l) : [0, 0, 0];
    // </exported>
}
