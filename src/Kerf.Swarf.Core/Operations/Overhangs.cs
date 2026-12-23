using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Whether a curved face turns back anywhere, seen along a way: proved from its surface's control points, not looked for at
/// points of a grid, between which a small overhang falls unseen (Up to the next face's second review, 22 December 2026).
/// One piece of code, which the node runs and the C# export writes into the class it exports (C9). Between the markers only
/// Kerf, System and LINQ are used, and every type is written as the exported file's usings find it.
/// </summary>
public static class Overhangs
{
    // <exported>
    // How many pieces of one face are looked at before what is left is said to be unsure: a count, never a time, so every
    // computer says the same. A plain face takes none past its spans; the count takes well under a second.
    private const int MostPieces = 20_000;

    // A normal this much (its part along the way) off square may be rounding: the allowance Up to the next face has on edges.
    private const double Rounding = 1e-4;

    /// <summary>
    /// How much of a face may look back along <paramref name="way"/>, as the area it hides seen along the way: 0 where it is
    /// proved to look back nowhere (or on less than <paramref name="allowed"/> mm² in all), infinite where Swarf can't bound
    /// it, and what is left in doubt otherwise. Seen where a point of it does look back; TooMuch where what does hides more
    /// than a strip <paramref name="width"/> mm wide, as long as the places that look back are apart: so a small lump is
    /// judged by its own size, never by the size of the face it is on.
    /// <para>
    /// Seen along the way, the surface is a flat map (x, y) of its parameters, and it looks back where the map's area turns
    /// over: where x's and y's derivatives' determinant is of the other sign. On each span between knots that determinant is a
    /// polynomial (over a power of the weights), and a polynomial is never below its least Bernstein coefficient. So a span
    /// whose coefficients are all of the right sign is proved, and any other is halved both ways and asked again, the one that
    /// may hide the most first. What lies outside the face's boundary on the surface is left out, by the boundary's own curves
    /// there, bounded by their control points alike.
    /// </para>
    /// <para><paramref name="check"/> is asked now and then, and may throw to stop: it can't change the answer.</para>
    /// </summary>
    public static (double Area, bool Seen, bool TooMuch) Unproved(Face face, Vector3D way, double allowed, double width, System.Action? check = null)
    {
        var unbounded = (double.PositiveInfinity, false, false);
        if (!face.TryGetSurface(out var whole) || !Warned.Kept(face.UVBounds()).TryGetValue(out var bounds) || !Warned.Kept(face.ToSurface()).TryGetValue(out var seen))
        {
            return unbounded;
        }

        // An offset's normal is its base surface's, but where the offset folds, which a sound face's doesn't: so it looks back
        // where its base does. How much that hides is its own: far off a tight round, it is far more than the base's.
        var (surface, off) = (whole, 0.0);
        while (surface is OffsetSurface or TrimmedSurface)
        {
            off += surface is OffsetSurface by ? System.Math.Abs(by.Offset) : 0;
            surface = surface is OffsetSurface o ? o.BasisSurface : ((TrimmedSurface)surface).BasisSurface;
        }

        if (Nets(surface, (bounds.Item1.Minimum, bounds.Item1.Maximum), (bounds.Item2.Minimum, bounds.Item2.Maximum)) is not { Count: > 0 } nets)
        {
            return unbounded;
        }

        // The control points are the surface's, or nothing proved from them is: each span's ends must be where Kerf has them.
        foreach (var net in nets)
        {
            bool Is(double[] p, double s, double t) => (new Point3D(p[0] / p[3], p[1] / p[3], p[2] / p[3]) - surface.Evaluate(net.U.At(s), net.V.At(t))).Magnitude < 1e-6;
            if (!Is(net.Points[0][0], 0, 0) || !Is(net.Points[^1][0], 1, 0) || !Is(net.Points[0][^1], 0, 1) || !Is(net.Points[^1][^1], 1, 1))
            {
                return unbounded;
            }
        }

        var along = way.Normalized();
        var first = (System.Math.Abs(along.X) < 0.6 ? new Vector3D(1, 0, 0) : new Vector3D(0, 1, 0)).Cross(along).Normalized();
        var second = along.Cross(first);
        var pieces = new System.Collections.Generic.List<Piece>();
        foreach (var net in nets)
        {
            if (net.Points.Min(r => r.Min(p => p[3])) is not > 0)
            {
                return unbounded;
            }

            double[][] weights = [.. net.Points.Select(r => r.Select(p => p[3]).ToArray())];
            double[][][] aside = off > 0 ? [Turning(net, second, along), Turning(net, along, first)] : [];
            pieces.Add(new Piece(net, Turning(net, first, second), weights, aside, off, 0, 1, 0, 1, null));
        }

        // Which way round the determinant is for the face's outward normal, asked of Kerf at every span's middle, where the
        // squarest to the way count the most.
        var outward = System.Math.Sign(pieces.Sum(p =>
        {
            var (u, v) = p.Place(0.5, 0.5);
            return seen.Normal(u, v).ToVector().Dot(along) * System.Math.Sign(p.Middle);
        }));
        if (outward == 0)
        {
            // Along the way at every span's middle: either way round, so nothing of it may turn over at all.
            var most = pieces.Sum(p => System.Math.Max(p.Hidden(1), p.Hidden(-1)));
            return (most <= allowed ? 0 : most, false, false);
        }

        var boundary = Boundary(face);
        var classify = Kerf.Measurement.MeasureOperations.ParameterClassifier(face, 1e-9);
        bool? Within(double u, double v) => !Warned.Kept(classify.Classify(new Point2D(u, v))).TryGetValue(out var held) ? null : held != Containment.Out;

        var queue = new System.Collections.Generic.PriorityQueue<Piece, double>();
        // What may look back: the area left, with the pieces of which none is known yet; of it, the pieces that surely do; and
        // how much those are themselves.
        var (left, unknown, known, sure) = (0.0, 0, 0.0, 0.0);
        var (back, steep) = (false, false);
        // The box round the points seen to look back: how far apart they are is no more than the places that do.
        var (low, high) = (new double[3], new double[3]);
        double Strip() => width * System.Math.Sqrt(low.Zip(high, (a, b) => (b - a) * (b - a)).Sum());
        void See(double u, double v)
        {
            var at = whole.Evaluate(u, v);
            double[] place = [at.X, at.Y, at.Z];
            (low, high) = back ? ([.. low.Zip(place, System.Math.Min)], [.. high.Zip(place, System.Math.Max)]) : (place, place);
            back = true;
        }

        void Take(Piece piece)
        {
            var hidden = piece.Hidden(outward);
            if (hidden > 0)
            {
                (left, unknown) = double.IsFinite(hidden) ? (left + hidden, unknown) : (left, unknown + 1);
                queue.Enqueue(piece, -hidden);
            }
        }

        // Whether what is left is no more than some area. It is added up afresh before that is believed: it has had pieces taken
        // off it that may be many times what remains, whose rounding could be all of it.
        bool Under(double most)
        {
            if (unknown > 0 || left > most)
            {
                return false;
            }

            left = known + queue.UnorderedItems.Sum(item => -item.Priority);
            return left <= most;
        }

        pieces.ForEach(Take);
        for (var n = 0; n < MostPieces && !Under(allowed) && !(back && Under(Strip())) && queue.TryDequeue(out var piece, out var hidden); n++)
        {
            if (n % 256 == 0)
            {
                check?.Invoke();
            }

            (left, unknown) = double.IsFinite(hidden) ? (System.Math.Max(0, left + hidden), unknown) : (left, unknown - 1);
            var (u, v) = piece.Place(0.5, 0.5);
            var inside = piece.Inside;
            if (inside is null && boundary is not null && !piece.Crossed(boundary))
            {
                // All of it on one side of the boundary: its middle says which.
                inside = Within(u, v);
                if (inside == false)
                {
                    continue;
                }
            }

            var facing = outward * piece.Middle < 0 ? System.Math.Abs(seen.Normal(u, v).ToVector().Dot(along)) : 0;
            if (facing > 1e-9 && (inside ?? Within(u, v)) == true)
            {
                // It does look back here. How much of it does is what is asked from now on.
                See(u, v);
                steep |= facing > Rounding;
                if (inside == true && double.IsFinite(hidden) && piece.Turned(outward) is > 0 and var turned)
                {
                    // All of it does, so there is nothing to halve it for: it stays in what may be hidden.
                    foreach (var (s, t) in new[] { (0, 0), (0, 1), (1, 0), (1, 1) })
                    {
                        var corner = piece.Place(s, t);
                        See(corner.U, corner.V);
                    }

                    if (off > 0)
                    {
                        // An offset's own area, as its corners stand: near enough to say how much, and nothing is proved by it.
                        Point3D Corner(double s, double t) => whole.Evaluate(piece.Place(s, t).U, piece.Place(s, t).V);
                        turned = facing * (Corner(1, 1) - Corner(0, 0)).Cross(Corner(1, 0) - Corner(0, 1)).Magnitude / 2;
                    }

                    (sure, known, left) = (sure + turned, known - hidden, left - hidden);
                    // Half of it settled is enough to say whether it is too much.
                    if (unknown == 0 && known >= left / 2 && (off > 0 || sure >= left / 2))
                    {
                        break;
                    }

                    continue;
                }
            }

            foreach (var part in piece.Quarters(inside))
            {
                Take(part);
            }
        }

        if (Under(allowed))
        {
            return (0, false, false);
        }

        Under(double.PositiveInfinity);
        // An offset's bound may be many times what there is, so whether it is too much goes by what there is.
        var much = unknown > 0 || (off > 0 && known >= left / 2 ? sure * left / known : left) > Strip();
        return (unknown > 0 ? double.PositiveInfinity : System.Math.Min(left, face.Area), back, steep && much);
    }

    /// <summary>
    /// The control points of all a face's surface between its bounds, times their weights (x, y, z, w), a row for each along U: a Bézier's for
    /// each span between knots, the last of one the first of the next; and the ends of the spans, each way from 0 to 1 across the face. Null for a
    /// surface Swarf can't give them for, or that isn't one spline.
    /// </summary>
    public static (double[][][] Points, int DegreeU, int DegreeV, double[] U, double[] V)? Controls(Face face)
    {
        if (!face.TryGetSurface(out var surface) || surface is not (BSplineSurface or BezierSurface) || !Warned.Kept(face.UVBounds()).TryGetValue(out var bounds) ||
            Nets(surface, (bounds.Item1.Minimum, bounds.Item1.Maximum), (bounds.Item2.Minimum, bounds.Item2.Maximum)) is not { Count: > 0 } nets)
        {
            return null;
        }

        var ((u, us), (v, vs)) = ((bounds.Item1.Minimum, bounds.Item1.Maximum - bounds.Item1.Minimum), (bounds.Item2.Minimum, bounds.Item2.Maximum - bounds.Item2.Minimum));
        // Along V within along U, as they are made.
        var columns = nets.TakeWhile(n => n.U.From == nets[0].U.From).Count();
        var (rows, degreeU, degreeV) = (nets.Count / columns, nets[0].Points.Length - 1, nets[0].Points[0].Length - 1);
        if (rows * columns != nets.Count || nets.Any(n => n.Points.Any(r => r.Any(p => !(p[3] > 0)))))
        {
            return null;
        }

        var points = Enumerable.Range(0, (rows * degreeU) + 1).Select(i => Enumerable.Range(0, (columns * degreeV) + 1).Select(j =>
        {
            var (s, t) = (System.Math.Min(i / degreeU, rows - 1), System.Math.Min(j / degreeV, columns - 1));
            return nets[(s * columns) + t].Points[i - (s * degreeU)][j - (t * degreeV)];
        }).ToArray()).ToArray();
        // They are the surface's, or nothing proved from them is: each span's corners must be where Kerf has them.
        var size = points.Max(r => r.Max(p => (new Point3D(p[0] / p[3], p[1] / p[3], p[2] / p[3]) - new Point3D(points[0][0][0] / points[0][0][3], points[0][0][1] / points[0][0][3], points[0][0][2] / points[0][0][3])).Magnitude));
        bool Is(Net net, int i, int j) => net.Points[i * degreeU][j * degreeV] is var p &&
            (new Point3D(p[0] / p[3], p[1] / p[3], p[2] / p[3]) - surface.Evaluate(net.U.At(i), net.V.At(j))).Magnitude <= 1e-7 * size;
        return !nets.All(n => Is(n, 0, 0) && Is(n, 1, 0) && Is(n, 0, 1) && Is(n, 1, 1)) ? null
            : (points, degreeU, degreeV, [.. nets.Where((_, n) => n % columns == 0).Select(n => (n.U.From - u) / us), 1], [.. nets.Take(columns).Select(n => (n.V.From - v) / vs), 1]);
    }

    /// <summary>
    /// The least an edge's points lie on the side of a plane its normal points to, at least: a bound from the edge's control
    /// points, within <paramref name="within"/> of the least there is. Negative infinity for a curve Swarf can't bound.
    /// </summary>
    public static double LeastBeyond(Edge edge, Frame3D plane, double within)
    {
        if (!edge.TryGetCurve(out var curve, out var range) || Spans(curve, range.Minimum, range.Maximum) is not { Count: > 0 } spans)
        {
            return double.NegativeInfinity;
        }

        var normal = plane.ZDirection.ToVector();
        // Each span as its heights over the plane, times its weights.
        var queue = new System.Collections.Generic.PriorityQueue<(double[] H, double[] W), double>();
        static double Bound(double[] h, double[] w) => h.Zip(w, (a, b) => a / b).Min();
        foreach (var span in spans)
        {
            var (h, w) = (span.Points.Select(p => p[0] * normal.X + p[1] * normal.Y + p[2] * normal.Z - p[3] * ((plane.Origin - Point3D.Origin).Dot(normal))).ToArray(),
                span.Points.Select(p => p[3]).ToArray());
            if (w.Min() <= 0)
            {
                return double.NegativeInfinity;
            }

            queue.Enqueue((h, w), Bound(h, w));
        }

        var least = double.PositiveInfinity;
        for (var n = 0; n < MostPieces && queue.TryDequeue(out var span, out var bound); n++)
        {
            // Its ends are points of the edge, so the least is no more than theirs.
            least = System.Math.Min(least, System.Math.Min(span.H[0] / span.W[0], span.H[^1] / span.W[^1]));
            if (bound >= least - within)
            {
                return bound;
            }

            var ((h1, h2), (w1, w2)) = (Halved(span.H), Halved(span.W));
            queue.Enqueue((h1, w1), Bound(h1, w1));
            queue.Enqueue((h2, w2), Bound(h2, w2));
        }

        return queue.TryPeek(out _, out var rest) ? rest : least;
    }

    // One curve's part over a span, as a Bézier's control points times their weights (x, y, z, w), and the parameter it runs
    // over: evenly, or round an arc of Half each side of its middle, by the tangent of half the angle.
    private sealed record Span(double[][] Points, double From, double To, double Half = 0)
    {
        public double At(double t) => Half == 0 ? From + (To - From) * t
            : (From + To) / 2 + 2 * System.Math.Atan((2 * t - 1) * System.Math.Tan(Half / 2));
    }

    // One span of a surface: its control points times their weights, a row for each along U, and the two parameters it runs over.
    private sealed record Net(double[][][] Points, Span U, Span V)
    {
        // The most its points may move for all of U, and of V. With its control points taken from one of them, c, and w their
        // weights, a point is A / w + c, so it moves by (A' - (A / w) w') / w: no more than the longest step between control
        // points times weights, and the furthest of them from c times the longest step between weights, over the least weight.
        public double MostU => Most(Points.Zip(Points.Skip(1), (a, b) => a.Zip(b, Step).Max()), Points.Length - 1);

        public double MostV => Most(Points.Select(r => r.Zip(r.Skip(1), Step).Max()), Points[0].Length - 1);

        // How far off a determinant may be worked out, over the weights' cube there: a hundred roundings of the most it is made from.
        public double Rounding => 1e-14 * (Points.Length - 1) * (Points[0].Length - 1) * Furthest * Furthest;

        private double Most(System.Collections.Generic.IEnumerable<double> steps, int degree) => degree * steps.Max() / Points.Min(r => r.Min(p => p[3]));

        private double Step(double[] a, double[] b) => (Weighed(b) - Weighed(a)).Magnitude + Furthest * System.Math.Abs(b[3] - a[3]);

        private Vector3D Weighed(double[] p) => new Vector3D(p[0], p[1], p[2]) - p[3] / Points[0][0][3] * new Vector3D(Points[0][0][0], Points[0][0][1], Points[0][0][2]);

        private double Furthest { get; } = Points.Max(r => r.Max(p => (new Vector3D(p[0], p[1], p[2]) / p[3] - new Vector3D(Points[0][0][0], Points[0][0][1], Points[0][0][2]) / Points[0][0][3]).Magnitude));
    }

    // A piece of a span: over it, the determinant's Bernstein coefficients and the weights', whose cube it is over; for an
    // offset surface, the same of the determinants seen from the two sides (with the first, a vector along the normal) and how
    // far off it is; and whether the piece lies wholly inside the face's boundary, where that is known.
    private sealed record Piece(Net Net, double[][] Turning, double[][] Weights, double[][][] Aside, double Off, double U0, double U1, double V0, double V1, bool? Inside)
    {
        public (double U, double V) Place(double s, double t) => (Net.U.At(U0 + (U1 - U0) * s), Net.V.At(V0 + (V1 - V0) * t));

        // The most area of it that may be turned over, for a face whose outward side is given; infinite where that isn't known yet.
        public double Hidden(double outward)
        {
            // Less than the rounding of what it was worked out from is no sign either way: so it counts as turned over.
            var least = Turning.Min(r => r.Min(x => outward * x));
            var rounding = Net.Rounding * System.Math.Pow(Weights.Max(r => r.Max()), 3);
            return least >= rounding ? 0
                : least < 0 && Off > 0 ? HiddenOff(rounding - least)
                : (rounding - least) / System.Math.Pow(Weights.Min(r => r.Min()), 3) * (U1 - U0) * (V1 - V0);
        }

        // The same of an offset surface: the most its unit normal leans back, times the most area it may have. Each of its
        // sides is the base's own, and as much more as the normal turns times how far off it is.
        private double HiddenOff(double back)
        {
            Vector3D[][] normals = [.. Turning.Select((r, i) => r.Select((x, j) => new Vector3D(Aside[0][i][j], Aside[1][i][j], x)).ToArray())];
            var middle = new Vector3D(Middled([.. Aside[0].Select(Middled)]), Middled([.. Aside[1].Select(Middled)]), Middle);
            var length = middle.Magnitude > 0 ? normals.Min(r => r.Min(n => n.Dot(middle))) / middle.Magnitude : 0;
            if (!(length > 0))
            {
                return double.PositiveInfinity;
            }

            var (rows, columns) = (normals.Length - 1, normals[0].Length - 1);
            var turnU = rows == 0 ? 0 : normals.Zip(normals.Skip(1), (a, b) => a.Zip(b, (p, q) => (q - p).Magnitude).Max()).Max() * rows / (U1 - U0);
            var turnV = columns == 0 ? 0 : normals.Max(r => r.Zip(r.Skip(1), (p, q) => (q - p).Magnitude).Max()) * columns / (V1 - V0);
            return back / length * (Net.MostU + Off * turnU / length) * (Net.MostV + Off * turnV / length) * (U1 - U0) * (V1 - V0);
        }

        // The least area of it that is surely turned over: nothing, unless all of it is.
        public double Turned(double outward) => System.Math.Max(0, Turning.Min(r => r.Min(x => -outward * x))) / System.Math.Pow(Weights.Max(r => r.Max()), 3) * (U1 - U0) * (V1 - V0);

        // The determinant at its middle, times the weight's cube there.
        public double Middle => Middled([.. Turning.Select(Middled)]);

        public System.Collections.Generic.IEnumerable<Piece> Quarters(bool? inside)
        {
            var (um, vm) = ((U0 + U1) / 2, (V0 + V1) / 2);
            var (turning, weights, aside) = (Quartered(Turning), Quartered(Weights), Aside.Select(Quartered).ToArray());
            for (var n = 0; n < 4; n++)
            {
                yield return this with
                {
                    Turning = turning[n],
                    Weights = weights[n],
                    Aside = [.. aside.Select(a => a[n])],
                    U0 = n % 2 == 0 ? U0 : um,
                    U1 = n % 2 == 0 ? um : U1,
                    V0 = n < 2 ? V0 : vm,
                    V1 = n < 2 ? vm : V1,
                    Inside = inside,
                };
            }
        }

        // Its four quarters: the first half of V in both halves of U, then the second.
        private static double[][][] Quartered(double[][] of)
        {
            var rows = of.Select(Halved).ToArray();
            var ((a, b), (c, d)) = (HalvedRows([.. rows.Select(r => r.First)]), HalvedRows([.. rows.Select(r => r.Second)]));
            return [a, b, c, d];
        }

        // Whether any of the boundary may cross it: each curve's box, halved until it is clear of the piece, or as small.
        public bool Crossed(System.Collections.Generic.List<double[][]> boundary)
        {
            var ((u0, v0), (u1, v1)) = (Place(0, 0), Place(1, 1));
            bool Crosses(double[][] curve, int depth)
            {
                double Least(int k) => curve.Min(p => p[k] / p[3]);
                double Most(int k) => curve.Max(p => p[k] / p[3]);
                var (a0, a1, b0, b1) = (Least(0), Most(0), Least(1), Most(1));
                if (a1 < u0 || a0 > u1 || b1 < v0 || b0 > v1)
                {
                    return false;
                }

                if (depth == 0 || a1 - a0 <= (u1 - u0) / 8 && b1 - b0 <= (v1 - v0) / 8)
                {
                    return true;
                }

                var (first, second) = HalvedRows(curve);
                return Crosses(first, depth - 1) || Crosses(second, depth - 1);
            }

            return boundary.Any(c => Crosses(c, 24));
        }
    }

    // The face's boundary as its curves on the surface, or null where Kerf or Swarf can't give one.
    private static System.Collections.Generic.List<double[][]>? Boundary(Face face)
    {
        var found = new System.Collections.Generic.List<double[][]>();
        foreach (var edge in face.SubShapes<Edge>())
        {
            // Both ways round: a seam has a curve on each side of the surface.
            foreach (var turned in new[] { edge, edge.Reversed() })
            {
                if (!Warned.Kept(turned.CurveOnFace(face)).TryGetValue(out var on) || on is not { } curve ||
                    Spans(curve.Item1, curve.Item2.Minimum, curve.Item2.Maximum) is not { } spans || spans.Any(s => s.Points.Any(p => p[3] <= 0)))
                {
                    return null;
                }

                found.AddRange(spans.Select(s => s.Points));
            }
        }

        return found;
    }

    // The spans of a surface over a box of its parameters, or null for a kind whose control points Swarf can't give.
    private static System.Collections.Generic.List<Net>? Nets(Surface surface, (double From, double To) u, (double From, double To) v)
    {
        if (surface is BSplineSurface { } spline)
        {
            // A periodic one opened out: its knots then hold every span once.
            var (roundU, roundV) = (spline.IsUPeriodic ? spline.UPeriod : 0, spline.IsVPeriodic ? spline.VPeriod : 0);
            spline = spline.IsUPeriodic ? spline.WithUNonPeriodic() : spline;
            spline = spline.IsVPeriodic ? spline.WithVNonPeriodic() : spline;
            return Knotted(spline.ControlPoints, spline.IsURational || spline.IsVRational ? spline.Weights : null, spline.UDegree, spline.VDegree,
                spline.UKnotSequence, spline.VKnotSequence, u, v, roundU, roundV);
        }

        if (surface is BezierSurface bezier)
        {
            return Knotted(bezier.ControlPoints, bezier.IsURational || bezier.IsVRational ? bezier.Weights : null, bezier.UDegree, bezier.VDegree,
                bezier.UKnotSequence, bezier.VKnotSequence, u, v, 0, 0);
        }

        if (surface is ExtrusionSurface extrusion && Spans(extrusion.BasisCurve, u.From, u.To) is { } across)
        {
            // Its curve moved along: straight from one end to the other.
            var direction = extrusion.Direction.ToVector();
            double[] Moved(double[] p, double by) => [p[0] + p[3] * by * direction.X, p[1] + p[3] * by * direction.Y, p[2] + p[3] * by * direction.Z, p[3]];
            return [.. across.Select(s => new Net([.. s.Points.Select(p => new[] { Moved(p, v.From), Moved(p, v.To) })], s, new Span([], v.From, v.To)))];
        }

        if (surface is RevolutionSurface revolution && Spans(revolution.BasisCurve, v.From, v.To) is { } profile)
        {
            return Revolved(profile, revolution.Axis.Origin, revolution.Axis.Direction.ToVector(), u);
        }

        if (surface is CylindricalSurface or ConicalSurface or SphericalSurface or ToroidalSurface)
        {
            // Each is a line or a round, where the turn starts, turned about its axis: the other way round in a mirrored frame.
            var own = (ElementarySurface)surface;
            Point3D Start(double t) => own.Evaluate(0, t);
            var made = surface switch
            {
                SphericalSurface => Rounded(own.Origin, Start, v.From, v.To),
                ToroidalSurface => Rounded(Start(0) + 0.5 * (Start(System.Math.PI) - Start(0)), Start, v.From, v.To), // its centre is half way across it
                _ => [new Span([Weighted(Start(v.From), 1), Weighted(Start(v.To), 1)], v.From, v.To)],
            };
            return Revolved(made, own.Origin, (own.CoordinateSystem.IsRightHanded ? 1 : -1) * own.Axis.Direction.ToVector(), u);
        }

        return null;
    }

    // A curve turned round an axis: each control point goes round an arc, whose own middle one is where the tangents at its ends meet.
    private static System.Collections.Generic.List<Net> Revolved(System.Collections.Generic.List<Span> profile, Point3D origin, Vector3D axis, (double From, double To) u)
    {
        var on = origin - Point3D.Origin;
        double[] Turned(double[] p, double angle, double weight)
        {
            // Times its weight throughout, so a turn of it is a turn of the point.
            var from = new Vector3D(p[0], p[1], p[2]) - p[3] * on;
            var level = from.Dot(axis) * axis;
            var outwards = from - level;
            var at = weight * (p[3] * on + level) + System.Math.Cos(angle) * outwards + System.Math.Sin(angle) * axis.Cross(outwards);
            return [at.X, at.Y, at.Z, weight * p[3]];
        }

        return [.. Arcs(u.From, u.To).SelectMany(arc => profile.Select(s => new Net(
        [
            [.. s.Points.Select(p => Turned(p, arc.From, 1))],
            [.. s.Points.Select(p => Turned(p, (arc.From + arc.To) / 2, System.Math.Cos(arc.Half)))],
            [.. s.Points.Select(p => Turned(p, arc.To, 1))],
        ], arc, s)))];
    }

    // A spline surface's spans: its rows made Béziers one way, then the other.
    private static System.Collections.Generic.List<Net>? Knotted(Grid<Point3D> points, Grid<double>? weights, int uDegree, int vDegree,
                                                                 System.Collections.Generic.IReadOnlyList<double> uKnots, System.Collections.Generic.IReadOnlyList<double> vKnots,
                                                                 (double From, double To) u, (double From, double To) v, double roundU, double roundV)
    {
        if (uKnots.Count != points.RowCount + uDegree + 1 || vKnots.Count != points.ColumnCount + vDegree + 1 ||
            Stretches(uKnots, uDegree, u.From, u.To, roundU, on: true) is not { } us || Stretches(vKnots, vDegree, v.From, v.To, roundV, on: true) is not { } vs)
        {
            return null;
        }

        var rows = Enumerable.Range(0, points.RowCount).Select(i => Enumerable.Range(0, points.ColumnCount).Select(j => Weighted(points[i, j], weights is { } w ? w[i, j] : 1)).ToArray()).ToArray();
        var columns = vs.Select(s => (Rows: rows.Select(r => Bezier(r, vKnots, vDegree, s)).ToArray(), Span: new Span([], s.From + s.Shift, s.To + s.Shift))).ToList();
        var nets = new System.Collections.Generic.List<Net>();
        foreach (var s in us)
        {
            var span = new Span([], s.From + s.Shift, s.To + s.Shift);
            foreach (var column in columns)
            {
                var across = Enumerable.Range(0, vDegree + 1).Select(j => Bezier([.. column.Rows.Select(r => r[j])], uKnots, uDegree, s)).ToArray();
                nets.Add(new Net([.. Enumerable.Range(0, uDegree + 1).Select(i => across.Select(a => a[i]).ToArray())], span, column.Span));
            }
        }

        return nets;
    }

    private static double[] Weighted(Point3D p, double w) => [p.X * w, p.Y * w, p.Z * w, w];

    // A curve's spans, or null for a kind whose control points Swarf can't give.
    private static System.Collections.Generic.List<Span>? Spans(Curve3D curve, double from, double to) => curve switch
    {
        TrimmedCurve3D trimmed => Spans(trimmed.BasisCurve, from, to),
        LineCurve3D => [new Span([Weighted(curve.Evaluate(from), 1), Weighted(curve.Evaluate(to), 1)], from, to)],
        CircleCurve3D or EllipseCurve3D => Rounded(((ConicCurve3D)curve).Origin, curve.Evaluate, from, to),
        BSplineCurve3D { IsPeriodic: true } spline => Knotted(spline.WithNonPeriodic(), from, to, spline.Period),
        BSplineCurve3D spline => Knotted(spline, from, to, 0),
        BezierCurve3D b => Knotted([.. b.ControlPoints.Select((p, n) => Weighted(p, b.IsRational ? b.Weights[n] : 1))], b.KnotSequence, b.Degree, from, to, 0),
        _ => null,
    };

    private static System.Collections.Generic.List<Span>? Knotted(BSplineCurve3D s, double from, double to, double round) =>
        Knotted([.. s.ControlPoints.Select((p, n) => Weighted(p, s.IsRational ? s.Weights[n] : 1))], s.KnotSequence, s.Degree, from, to, round);

    // The same of a curve on a surface, in its parameters.
    private static System.Collections.Generic.List<Span>? Spans(Curve2D curve, double from, double to)
    {
        static Point3D Of(Point2D p) => new(p.X, p.Y, 0);
        static double[][] All(System.Collections.Generic.IEnumerable<Point2D> points, System.Collections.Generic.IReadOnlyList<double>? weights) =>
            [.. points.Select((p, n) => Weighted(Of(p), weights is null ? 1 : weights[n]))];
        return curve switch
        {
            TrimmedCurve2D trimmed => Spans(trimmed.BasisCurve, from, to),
            LineCurve2D => [new Span([Weighted(Of(curve.Evaluate(from)), 1), Weighted(Of(curve.Evaluate(to)), 1)], from, to)],
            CircleCurve2D or EllipseCurve2D => Rounded(Of(((ConicCurve2D)curve).Origin), t => Of(curve.Evaluate(t)), from, to),
            BSplineCurve2D { IsPeriodic: true } s when s.WithNonPeriodic() is { } open => Knotted(All(open.ControlPoints, open.IsRational ? open.Weights : null), open.KnotSequence, open.Degree, from, to, s.Period),
            BSplineCurve2D s => Knotted(All(s.ControlPoints, s.IsRational ? s.Weights : null), s.KnotSequence, s.Degree, from, to, 0),
            BezierCurve2D b => Knotted(All(b.ControlPoints, b.IsRational ? b.Weights : null), b.KnotSequence, b.Degree, from, to, 0),
            _ => null,
        };
    }

    // An angle in arcs of a right angle at most, each with half its angle.
    private static System.Collections.Generic.List<Span> Arcs(double from, double to)
    {
        var count = System.Math.Max(1, (int)System.Math.Ceiling((to - from) / (System.Math.PI / 2) - 1e-9));
        var half = (to - from) / count / 2;
        return [.. Enumerable.Range(0, count).Select(n => new Span([], from + 2 * n * half, from + 2 * (n + 1) * half, half))];
    }

    // A circle's or an ellipse's arcs: the middle control point is as far past the arc's middle as the tangents' meeting is.
    private static System.Collections.Generic.List<Span> Rounded(Point3D centre, System.Func<double, Point3D> at, double from, double to) =>
        [.. Arcs(from, to).Select(arc =>
        {
            var weight = System.Math.Cos(arc.Half);
            var middle = at((arc.From + arc.To) / 2);
            return arc with { Points = [Weighted(at(arc.From), 1), Weighted(centre + 1 / weight * (middle - centre), weight), Weighted(at(arc.To), 1)] };
        })];

    private static System.Collections.Generic.List<Span>? Knotted(double[][] points, System.Collections.Generic.IReadOnlyList<double> knots, int degree, double from, double to, double round) =>
        knots.Count != points.Length + degree + 1 ? null
        : Stretches(knots, degree, from, to, round) is { } stretches
            ? [.. stretches.Select(s => new Span(Bezier(points, knots, degree, s), s.From + s.Shift, s.To + s.Shift))]
            : null;

    // The parts of a range between knots, each with its knot span's number, and how many turns of a periodic one it is along by;
    // null where the range goes past the knots, unless it may go on: an imported face often goes a little past its surface's
    // last knot, where Kerf carries on the last span's own polynomial (and the surface's ends are checked to be where Kerf has them).
    private static System.Collections.Generic.List<(int Knot, double From, double To, double Shift)>? Stretches(System.Collections.Generic.IReadOnlyList<double> knots, int degree,
                                                                                                               double from, double to, double round, bool on = false)
    {
        var (first, last) = (knots[degree], knots[knots.Count - degree - 1]);
        var slack = 1e-7 * (last - first);
        if (!on && round == 0 && (from < first - slack || to > last + slack))
        {
            return null;
        }

        var found = new System.Collections.Generic.List<(int, double, double, double)>();
        var turns = round == 0 ? 0 : System.Math.Floor((from - first) / round);
        for (; turns == 0 && round == 0 || round > 0 && first + turns * round < to; turns++)
        {
            for (var k = degree; k < knots.Count - degree - 1; k++)
            {
                var (goesBack, goesOn) = (on && round == 0 && knots[k] <= first, on && round == 0 && knots[k + 1] >= last);
                var (a, b) = (goesBack ? from : System.Math.Max(knots[k], from - turns * round), goesOn ? to : System.Math.Min(knots[k + 1], to - turns * round));
                if (knots[k + 1] <= knots[k])
                {
                    continue;
                }

                if (b - a > 1e-12 * (last - first))
                {
                    found.Add((k, a, b, turns * round));
                }
            }

            if (round == 0)
            {
                break;
            }
        }

        return found;
    }

    // A spline's part within one knot span as a Bézier's control points, by its blossom: the spline's own rule, asked with the
    // part's start and end in turn for its parameter.
    private static double[][] Bezier(double[][] points, System.Collections.Generic.IReadOnlyList<double> knots, int degree, (int Knot, double From, double To, double Shift) part)
    {
        var made = new double[degree + 1][];
        for (var j = 0; j <= degree; j++)
        {
            var d = Enumerable.Range(part.Knot - degree, degree + 1).Select(i => (double[])points[i].Clone()).ToArray();
            for (var r = 1; r <= degree; r++)
            {
                var x = r <= degree - j ? part.From : part.To;
                for (var i = degree; i >= r; i--)
                {
                    var n = part.Knot - degree + i;
                    var share = (x - knots[n]) / (knots[n + degree - r + 1] - knots[n]);
                    for (var c = 0; c < 4; c++)
                    {
                        d[i][c] = (1 - share) * d[i - 1][c] + share * d[i][c];
                    }
                }
            }

            made[j] = d[degree];
        }

        return made;
    }

    // The determinant of a span seen along the way, times the weight's cube, as Bernstein coefficients.
    private static double[][] Turning(Net net, Vector3D first, Vector3D second)
    {
        var least = net.Points.Min(r => r.Min(p => p[3]));
        var most = net.Points.Max(r => r.Max(p => p[3]));
        // From one of its own points, so that far from the origin no figures are lost.
        var from = net.Points[0][0];
        double[][] Seen(Vector3D to) => [.. net.Points.Select(r => r.Select(p =>
            (p[0] - p[3] * from[0] / from[3]) * to.X + (p[1] - p[3] * from[1] / from[3]) * to.Y + (p[2] - p[3] * from[2] / from[3]) * to.Z).ToArray())];
        var (x, y) = (Seen(first), Seen(second));
        double[][] Scaled(double[][] a, double by) => [.. a.Select(r => r.Select(c => c * by).ToArray())];
        if (most - least <= 1e-14 * most)
        {
            return Scaled(Less(Times(AlongU(x), AlongV(y)), Times(AlongV(x), AlongU(y))), most);
        }

        double[][] w = [.. net.Points.Select(r => r.Select(p => p[3]).ToArray())];
        var (xu, xv, yu, yv, wu, wv) = (AlongU(x), AlongV(x), AlongU(y), AlongV(y), AlongU(w), AlongV(w));
        var whole = Less(Times(x, Less(Times(yu, wv), Times(wu, yv))), Times(y, Less(Times(xu, wv), Times(wu, xv))));
        return Less(whole, Times(w, Less(Times(yu, xv), Times(xu, yv))));
    }

    private static double[][] Less(double[][] a, double[][] b) => [.. a.Zip(b, (r, s) => r.Zip(s, (p, q) => p - q).ToArray())];

    private static double[][] AlongU(double[][] a) => a.Length == 1 ? [new double[a[0].Length]]
        : [.. Enumerable.Range(0, a.Length - 1).Select(i => a[i].Zip(a[i + 1], (p, q) => (a.Length - 1) * (q - p)).ToArray())];

    private static double[][] AlongV(double[][] a) => [.. a.Select(r => r.Length == 1 ? new double[1]
        : [.. Enumerable.Range(0, r.Length - 1).Select(j => (r.Length - 1) * (r[j + 1] - r[j]))])];

    // Two polynomials' product, in Bernstein's form.
    private static double[][] Times(double[][] a, double[][] b)
    {
        var (m, n, k, l) = (a.Length - 1, a[0].Length - 1, b.Length - 1, b[0].Length - 1);
        var (am, an, bk, bl) = (Choices(m), Choices(n), Choices(k), Choices(l));
        var (cu, cv) = (Choices(m + k), Choices(n + l));
        var made = Enumerable.Range(0, m + k + 1).Select(_ => new double[n + l + 1]).ToArray();
        for (var i = 0; i <= m; i++)
        {
            for (var j = 0; j <= n; j++)
            {
                var p = a[i][j] * am[i] * an[j];
                for (var s = 0; s <= k; s++)
                {
                    for (var t = 0; t <= l; t++)
                    {
                        made[i + s][j + t] += p * b[s][t] * bk[s] * bl[t];
                    }
                }
            }
        }

        for (var i = 0; i <= m + k; i++)
        {
            for (var j = 0; j <= n + l; j++)
            {
                made[i][j] /= cu[i] * cv[j];
            }
        }

        return made;
    }

    // How many ways there are to choose none, one, two… of a number.
    private static double[] Choices(int of)
    {
        var made = new double[of + 1];
        made[0] = 1;
        for (var i = 1; i <= of; i++)
        {
            made[i] = made[i - 1] * (of - i + 1) / i;
        }

        return made;
    }

    // A polynomial's value at its middle, and its two halves, by de Casteljau's rule.
    private static double Middled(double[] a) => Halved(a).Second[0];

    private static (double[] First, double[] Second) Halved(double[] a)
    {
        var (first, second) = (new double[a.Length], (double[])a.Clone());
        for (var r = 0; r < a.Length; r++)
        {
            first[r] = second[0];
            for (var i = 0; i < a.Length - r - 1; i++)
            {
                second[i] = (second[i] + second[i + 1]) / 2;
            }
        }

        // What is left runs from the middle to the end.
        return (first, second);
    }

    private static (double[][] First, double[][] Second) HalvedRows(double[][] rows)
    {
        var columns = Enumerable.Range(0, rows[0].Length).Select(j => Halved([.. rows.Select(r => r[j])])).ToArray();
        return ([.. Enumerable.Range(0, rows.Length).Select(i => columns.Select(c => c.First[i]).ToArray())],
            [.. Enumerable.Range(0, rows.Length).Select(i => columns.Select(c => c.Second[i]).ToArray())]);
    }
    // </exported>
}
