namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Bodies met on their triangles, where one of them is a mesh: what Check fit and an assembly's clashes both ask, so the two can't
/// answer differently, and written as it is into a program exported with a mesh in an assembly (C9).
/// </summary>
public static class MeshMeeting
{
    // <exported>
    /// <summary>
    /// Triangles to check fit on, where a body is a mesh (an imported STL's or 3MF's) and so has no exact surface for Kerf to
    /// measure: the mesh's own triangles, or a solid's meshed for the purpose where it is paired with a mesh. In millimetres, in
    /// double precision; with each triangle's box, for the search.
    /// </summary>
    public sealed class FitMesh
    {
        private FitMesh(double[] positions, int[] corners, bool closed)
        {
            (P, T, Closed) = (positions, corners, closed);
            Boxes = new double[Count * 6];
            var (min, max) = (new[] { double.MaxValue, double.MaxValue, double.MaxValue }, new[] { double.MinValue, double.MinValue, double.MinValue });
            for (var t = 0; t < Count; t++)
            {
                for (var k = 0; k < 3; k++)
                {
                    var lo = Math.Min(P[3 * T[3 * t] + k], Math.Min(P[3 * T[3 * t + 1] + k], P[3 * T[3 * t + 2] + k]));
                    var hi = Math.Max(P[3 * T[3 * t] + k], Math.Max(P[3 * T[3 * t + 1] + k], P[3 * T[3 * t + 2] + k]));
                    Boxes[6 * t + k] = lo;
                    Boxes[6 * t + 3 + k] = hi;
                    min[k] = Math.Min(min[k], lo);
                    max[k] = Math.Max(max[k], hi);
                }
            }

            Min = new D3(min[0], min[1], min[2]);
            Max = new D3(max[0], max[1], max[2]);
        }

        /// <summary>x, y, z of each node.</summary>
        public double[] P { get; }

        /// <summary>Three node numbers a triangle.</summary>
        public int[] T { get; }

        /// <summary>Whether every edge is shared by two triangles, so inside can be told from outside.</summary>
        public bool Closed { get; }

        /// <summary>Each triangle's box: its least x, y, z, then its greatest.</summary>
        public double[] Boxes { get; }

        public int Count => T.Length / 3;

        public D3 Min { get; }

        public D3 Max { get; }

        public static FitMesh Of(double[] positions, int[] corners, bool closed) => new(positions, corners, closed);

        /// <summary>Each piece of the mesh (triangles that share points, however far round), as a point of it and its box, so that a mesh of
        /// several pieces lying apart, one of them inside another body, is found inside it by whichever piece is.</summary>
        public System.Collections.Generic.IReadOnlyList<(D3 Point, D3 Min, D3 Max)> Pieces => _pieces ??= OfEachPiece();

        private System.Collections.Generic.IReadOnlyList<(D3 Point, D3 Min, D3 Max)>? _pieces;

        private System.Collections.Generic.List<(D3 Point, D3 Min, D3 Max)> OfEachPiece()
        {
            var parent = Enumerable.Range(0, P.Length / 3).ToArray();
            int Root(int x)
            {
                while (parent[x] != x)
                {
                    x = parent[x] = parent[parent[x]];
                }

                return x;
            }

            for (var t = 0; t < Count; t++)
            {
                parent[Root(T[3 * t + 1])] = Root(T[3 * t]);
                parent[Root(T[3 * t + 2])] = Root(T[3 * t]);
            }

            var at = new System.Collections.Generic.Dictionary<int, int>();
            var pieces = new System.Collections.Generic.List<(D3 Point, D3 Min, D3 Max)>();
            for (var t = 0; t < Count; t++)
            {
                var (lo, hi) = (new D3(Boxes[6 * t], Boxes[6 * t + 1], Boxes[6 * t + 2]), new D3(Boxes[6 * t + 3], Boxes[6 * t + 4], Boxes[6 * t + 5]));
                if (!at.TryGetValue(Root(T[3 * t]), out var n))
                {
                    at[Root(T[3 * t])] = pieces.Count;
                    pieces.Add((Node(T[3 * t]), lo, hi));
                    continue;
                }

                var (point, min, max) = pieces[n];
                pieces[n] = (point, new D3(Math.Min(min.X, lo.X), Math.Min(min.Y, lo.Y), Math.Min(min.Z, lo.Z)), new D3(Math.Max(max.X, hi.X), Math.Max(max.Y, hi.Y), Math.Max(max.Z, hi.Z)));
            }

            return pieces;
        }

        public static FitMesh Of(float[] positions, int[] corners, bool closed) => new([.. positions.Select(v => (double)v)], corners, closed);

        public D3 Node(int i) => new(P[3 * i], P[3 * i + 1], P[3 * i + 2]);

        public (D3 A, D3 B, D3 C) Corners(int t) => (Node(T[3 * t]), Node(T[3 * t + 1]), Node(T[3 * t + 2]));

        /// <summary>The volume a closed mesh bounds (by the divergence theorem).</summary>
        public double Volume => Math.Abs(SignedVolume);

        /// <summary>The volume with its sign: positive where the triangles are wound outward (counter-clockwise seen from
        /// outside), negative where inward.</summary>
        public double SignedVolume
        {
            get
            {
                var sum = 0.0;
                for (var t = 0; t < Count; t++)
                {
                    var (a, b, c) = Corners(t);
                    sum += D3.Dot(a, D3.Cross(b, c));
                }

                return sum / 6;
            }
        }
    }

    /// <summary>A point or a direction in double precision: the meshes' arithmetic needs more than a float's seven digits
    /// to tell a contact from a gap of a thousandth.</summary>
    public readonly record struct D3(double X, double Y, double Z)
    {
        public static D3 operator +(D3 a, D3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

        public static D3 operator -(D3 a, D3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        public static D3 operator *(D3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);

        public static double Dot(D3 a, D3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        public static D3 Cross(D3 a, D3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        public double Length => Math.Sqrt(Dot(this, this));
    }

    /// <summary>
    /// Where two meshes come nearest, and whether their triangles cross (so they overlap), within a reach: the least distance
    /// between their triangles, found exactly for the triangles (each pair's nearest points, by Ericson's closest-point
    /// routines), searched through a grid so only triangles whose boxes come within the reach are measured. Bounded by the
    /// count of triangle pairs measured; past it the search stops, and says so.
    /// </summary>
    public static class FitGeometry
    {
        /// <summary>What the search found: the least distance and its points, whether triangles cross, the box round the
        /// crossings, the pairs measured, and whether it stopped at its bound before the end.</summary>
        public sealed record Nearest(double Distance, D3 A, D3 B, bool Crossing, (D3 Min, D3 Max)? Crossed, long Work, bool Stopped);

        /// <summary>
        /// The least distance between two meshes' triangles where it is at most <paramref name="reach"/>, with whether any of
        /// them cross; null where nothing comes within the reach (and none cross). Stops after <paramref name="maxWork"/>
        /// triangle pairs, saying so (<see cref="Nearest.Stopped"/>), with what it found by then.
        /// </summary>
        public static Nearest? Of(FitMesh a, FitMesh b, double reach, long maxWork, System.Threading.CancellationToken cancellationToken)
        {
            var near = Candidates(a, b.Min, b.Max, reach);
            var other = Candidates(b, a.Min, a.Max, reach);
            if (near.Count == 0 || other.Count == 0)
            {
                return null;
            }

            // A grid over the other's triangles near this one, its cells no smaller than the reach and at most 64 a side.
            var (lo, hi) = (new D3(double.MaxValue, double.MaxValue, double.MaxValue), new D3(double.MinValue, double.MinValue, double.MinValue));
            foreach (var t in other)
            {
                lo = new D3(Math.Min(lo.X, b.Boxes[6 * t]), Math.Min(lo.Y, b.Boxes[6 * t + 1]), Math.Min(lo.Z, b.Boxes[6 * t + 2]));
                hi = new D3(Math.Max(hi.X, b.Boxes[6 * t + 3]), Math.Max(hi.Y, b.Boxes[6 * t + 4]), Math.Max(hi.Z, b.Boxes[6 * t + 5]));
            }

            var extent = hi - lo;
            var cell = Math.Max(Math.Max(reach, 1e-3), Math.Max(extent.X, Math.Max(extent.Y, extent.Z)) / 64);
            var grid = new System.Collections.Generic.Dictionary<(int, int, int), System.Collections.Generic.List<int>>();
            (int, int, int) Cell(double x, double y, double z) => ((int)Math.Floor((x - lo.X) / cell), (int)Math.Floor((y - lo.Y) / cell), (int)Math.Floor((z - lo.Z) / cell));
            foreach (var t in other)
            {
                var (from, to) = (Cell(b.Boxes[6 * t], b.Boxes[6 * t + 1], b.Boxes[6 * t + 2]), Cell(b.Boxes[6 * t + 3], b.Boxes[6 * t + 4], b.Boxes[6 * t + 5]));
                for (var x = from.Item1; x <= to.Item1; x++)
                {
                    for (var y = from.Item2; y <= to.Item2; y++)
                    {
                        for (var z = from.Item3; z <= to.Item3; z++)
                        {
                            if (!grid.TryGetValue((x, y, z), out var list))
                            {
                                grid[(x, y, z)] = list = [];
                            }

                            list.Add(t);
                        }
                    }
                }
            }

            var best = double.MaxValue;
            D3 bestA = default, bestB = default;
            var crossing = false;
            (D3 Min, D3 Max)? crossed = null;
            long work = 0;
            var seen = new int[b.Count];
            var stamp = 0;
            foreach (var t in near)
            {
                cancellationToken.ThrowIfCancellationRequested();
                stamp++;
                var within = Math.Min(best, reach);
                var (from, to) = (Cell(a.Boxes[6 * t] - within, a.Boxes[6 * t + 1] - within, a.Boxes[6 * t + 2] - within),
                                  Cell(a.Boxes[6 * t + 3] + within, a.Boxes[6 * t + 4] + within, a.Boxes[6 * t + 5] + within));
                var ta = a.Corners(t);
                for (var x = from.Item1; x <= to.Item1; x++)
                {
                    for (var y = from.Item2; y <= to.Item2; y++)
                    {
                        for (var z = from.Item3; z <= to.Item3; z++)
                        {
                            if (!grid.TryGetValue((x, y, z), out var list))
                            {
                                continue;
                            }

                            foreach (var u in list)
                            {
                                if (seen[u] == stamp)
                                {
                                    continue;
                                }

                                seen[u] = stamp;
                                within = Math.Min(best, reach);
                                if (BoxGap(a.Boxes, t, b.Boxes, u) > within)
                                {
                                    continue;
                                }

                                if (++work > maxWork)
                                {
                                    return best <= reach ? new Nearest(best, bestA, bestB, crossing, crossed, work, true) : new Nearest(double.MaxValue, default, default, crossing, crossed, work, true);
                                }

                                var (d, pa, pb, cross) = Between(ta, b.Corners(u));
                                if (cross)
                                {
                                    crossing = true;
                                    var (cmin, cmax) = (pa, pa);
                                    crossed = crossed is { } c ? (Min(c.Min, cmin), Max(c.Max, cmax)) : (cmin, cmax);
                                }

                                if (d < best)
                                {
                                    (best, bestA, bestB) = (d, pa, pb);
                                }
                            }
                        }
                    }
                }
            }

            return best <= reach || crossing ? new Nearest(crossing ? 0 : best, bestA, bestB, crossing, crossed, work, false) : null;
        }

        /// <summary>
        /// Whether a point is inside a closed mesh, by how many times rays from it cross the mesh (odd: inside), three rays
        /// voting so one grazing an edge can't decide alone; null where the mesh isn't closed, so has no inside.
        /// </summary>
        public static bool? Inside(FitMesh mesh, D3 point)
        {
            if (!mesh.Closed)
            {
                return null;
            }

            // Directions no face of a drawn part is likely to lie along.
            D3[] rays = [new(0.5773, 0.5774, 0.5776), new(-0.7071, 0.2357, 0.6667), new(0.1543, -0.8729, 0.4627)];
            var votes = 0;
            foreach (var ray in rays)
            {
                var hits = 0;
                for (var t = 0; t < mesh.Count; t++)
                {
                    var (a, b, c) = mesh.Corners(t);
                    if (Hit(point, ray, a, b, c) is { } along && along > 1e-9)
                    {
                        hits++;
                    }
                }

                votes += hits % 2;
            }

            return votes >= 2;
        }

        /// <summary>
        /// A point of <paramref name="inner"/> lying inside <paramref name="outer"/>: the middle of one of its triangles near the
        /// other, moved a ten-thousandth of a millimetre into it (along its inward normal, by the way the mesh is wound), found
        /// inside the other by <see cref="Inside"/>; at most 256 triangles tried, evenly through those near. Null where none is,
        /// or the other isn't closed (it has no inside). Where two meshes meet without crossing, this tells an overlap (faces
        /// in one plane, half of one inside the other) from a touch (each point moved in lies outside the other).
        /// </summary>
        public static D3? Shares(FitMesh inner, FitMesh outer, System.Threading.CancellationToken cancellationToken)
        {
            if (!outer.Closed || !inner.Closed || inner.Count == 0)
            {
                return null;
            }

            var near = Candidates(inner, outer.Min, outer.Max, 1e-6);
            var step = Math.Max(1, near.Count / 256);
            var inward = inner.SignedVolume > 0 ? -1.0 : 1.0;
            for (var k = 0; k < near.Count; k += step)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (a, b, c) = inner.Corners(near[k]);
                var n = D3.Cross(b - a, c - a);
                if (n.Length < 1e-12)
                {
                    continue;
                }

                var middle = (a + b + c) * (1.0 / 3);
                var point = middle + n * (inward * 1e-4 / n.Length);
                if (Inside(outer, point) == true)
                {
                    return point;
                }
            }

            return null;
        }

        // The triangles of a mesh whose boxes reach within a distance of a box.
        private static System.Collections.Generic.List<int> Candidates(FitMesh mesh, D3 min, D3 max, double reach)
        {
            var found = new System.Collections.Generic.List<int>();
            for (var t = 0; t < mesh.Count; t++)
            {
                var x = mesh.Boxes;
                if (x[6 * t] <= max.X + reach && x[6 * t + 3] >= min.X - reach && x[6 * t + 1] <= max.Y + reach && x[6 * t + 4] >= min.Y - reach &&
                    x[6 * t + 2] <= max.Z + reach && x[6 * t + 5] >= min.Z - reach)
                {
                    found.Add(t);
                }
            }

            return found;
        }

        // The distance between two triangles' boxes (0 where they meet): no pair nearer than it.
        private static double BoxGap(double[] a, int t, double[] b, int u)
        {
            var sum = 0.0;
            for (var k = 0; k < 3; k++)
            {
                var gap = Math.Max(a[6 * t + k] - b[6 * u + 3 + k], b[6 * u + k] - a[6 * t + 3 + k]);
                if (gap > 0)
                {
                    sum += gap * gap;
                }
            }

            return Math.Sqrt(sum);
        }

        private static D3 Min(D3 a, D3 b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));

        private static D3 Max(D3 a, D3 b) => new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));

        /// <summary>
        /// Two triangles' least distance and the nearest points on each, and whether they cross (an edge of one passes through
        /// the other's inside: they overlap there). Triangles that lie in one plane and meet are touching, not crossing.
        /// </summary>
        public static (double Distance, D3 A, D3 B, bool Crossing) Between((D3 A, D3 B, D3 C) s, (D3 A, D3 B, D3 C) t)
        {
            D3[] p = [s.A, s.B, s.C];
            D3[] q = [t.A, t.B, t.C];
            for (var i = 0; i < 3; i++)
            {
                if (Through(p[i], p[(i + 1) % 3], t) is { } at)
                {
                    return (0, at, at, true);
                }

                if (Through(q[i], q[(i + 1) % 3], s) is { } on)
                {
                    return (0, on, on, true);
                }
            }

            var best = double.MaxValue;
            D3 ba = default, bb = default;
            void Keep(D3 x, D3 y)
            {
                var d = (x - y).Length;
                if (d < best)
                {
                    (best, ba, bb) = (d, x, y);
                }
            }

            for (var i = 0; i < 3; i++)
            {
                Keep(p[i], Closest(p[i], t));
                Keep(Closest(q[i], s), q[i]);
                for (var j = 0; j < 3; j++)
                {
                    var (x, y) = Segments(p[i], p[(i + 1) % 3], q[j], q[(j + 1) % 3]);
                    Keep(x, y);
                }
            }

            return (best, ba, bb, false);
        }

        // Where a segment passes through a triangle's inside, strictly (not along its plane, not grazing its edges); null if not.
        private static D3? Through(D3 from, D3 to, (D3 A, D3 B, D3 C) t)
        {
            var dir = to - from;
            if (Hit(from, dir, t.A, t.B, t.C, strict: true) is { } along && along > 1e-12 && along < 1 - 1e-12)
            {
                return from + dir * along;
            }

            return null;
        }

        // Möller and Trumbore: how far along a ray (as a multiple of its direction) it meets a triangle, or null.
        private static double? Hit(D3 origin, D3 dir, D3 a, D3 b, D3 c, bool strict = false)
        {
            var (e1, e2) = (b - a, c - a);
            var h = D3.Cross(dir, e2);
            var det = D3.Dot(e1, h);
            var scale = e1.Length * e2.Length * dir.Length;
            if (Math.Abs(det) <= 1e-12 * scale)
            {
                return null; // along the triangle's plane
            }

            var f = 1 / det;
            var s = origin - a;
            var u = f * D3.Dot(s, h);
            var edge = strict ? 1e-9 : 0;
            if (u < edge || u > 1 - edge)
            {
                return null;
            }

            var qv = D3.Cross(s, e1);
            var v = f * D3.Dot(dir, qv);
            if (v < edge || u + v > 1 - edge)
            {
                return null;
            }

            return f * D3.Dot(e2, qv);
        }

        // Ericson, Real-Time Collision Detection 5.1.5: the point of a triangle nearest a point.
        private static D3 Closest(D3 p, (D3 A, D3 B, D3 C) t)
        {
            var (a, b, c) = t;
            var (ab, ac, ap) = (b - a, c - a, p - a);
            double d1 = D3.Dot(ab, ap), d2 = D3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0)
            {
                return a;
            }

            var bp = p - b;
            double d3 = D3.Dot(ab, bp), d4 = D3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3)
            {
                return b;
            }

            var vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0)
            {
                return a + ab * (d1 / (d1 - d3));
            }

            var cp = p - c;
            double d5 = D3.Dot(ab, cp), d6 = D3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6)
            {
                return c;
            }

            var vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0)
            {
                return a + ac * (d2 / (d2 - d6));
            }

            var va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
            {
                return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            }

            var denom = 1 / (va + vb + vc);
            return a + ab * (vb * denom) + ac * (vc * denom);
        }

        // Ericson 5.1.9: the nearest points of two segments.
        private static (D3, D3) Segments(D3 p1, D3 q1, D3 p2, D3 q2)
        {
            var (d1, d2, r) = (q1 - p1, q2 - p2, p1 - p2);
            double a = D3.Dot(d1, d1), e = D3.Dot(d2, d2), f = D3.Dot(d2, r);
            double s, t;
            const double tiny = 1e-18;
            if (a <= tiny && e <= tiny)
            {
                return (p1, p2);
            }

            if (a <= tiny)
            {
                (s, t) = (0, Math.Clamp(f / e, 0, 1));
            }
            else
            {
                var c = D3.Dot(d1, r);
                if (e <= tiny)
                {
                    (s, t) = (Math.Clamp(-c / a, 0, 1), 0);
                }
                else
                {
                    var b = D3.Dot(d1, d2);
                    var denom = a * e - b * b;
                    s = denom > tiny ? Math.Clamp((b * f - c * e) / denom, 0, 1) : 0;
                    t = (b * s + f) / e;
                    if (t < 0)
                    {
                        (t, s) = (0, Math.Clamp(-c / a, 0, 1));
                    }
                    else if (t > 1)
                    {
                        (t, s) = (1, Math.Clamp((b - c) / a, 0, 1));
                    }
                }
            }

            return (p1 + d1 * s, p2 + d2 * t);
        }
    }

    /// <summary>What two bodies on their triangles are to each other, or why that can't be told.</summary>
    public enum Meets
    {
        /// <summary>Nothing of one comes within the reach of the other, or not as near as touching: <c>Found</c> has how near.</summary>
        Apart,

        /// <summary>They meet, with nothing shared.</summary>
        Touching,

        /// <summary>Their surfaces cross.</summary>
        Crossing,

        /// <summary>One, <c>Of</c>, lies inside the other whole; or, of a mesh of several pieces, one of them does.</summary>
        Inside,

        /// <summary>Faces of the two lie in one plane, and part of one, <c>Of</c>, lies inside the other.</summary>
        PartInside,

        /// <summary><c>Of</c> isn't closed, so what is inside it can't be told.</summary>
        Open,

        /// <summary>The meshes are too fine near each other: the search stopped at its bound, with no crossing found by then.</summary>
        Stopped,
    }

    /// <summary>How two bodies meet, and what was found: <c>Of</c> is the mesh the answer is about, where it is about one of them, and
    /// <c>At</c> a point of it inside the other.</summary>
    public sealed record Met(Meets How, FitGeometry.Nearest? Found, FitMesh? Of = null, D3 At = default);

    /// <summary>The most triangle pairs measured for one pair of bodies.</summary>
    public const long MostWork = 20_000_000;

    /// <summary>How two bodies meet, those within <paramref name="reach"/> measured, bodies within <paramref name="meeting"/> of each other
    /// touching.</summary>
    public static Met Of(FitMesh a, FitMesh b, double reach, double meeting, System.Threading.CancellationToken cancellationToken)
    {
        // Surfaces found crossing overlap, wherever the search stopped.
        var found = FitGeometry.Of(a, b, reach, MostWork, cancellationToken);
        if (found is { Stopped: true } or { Crossing: true })
        {
            return new Met(found.Crossing ? Meets.Crossing : Meets.Stopped, found);
        }

        // Nothing crosses: one may still be wholly inside the other, told by whether a point of a piece of it is inside.
        foreach (var (inner, outer) in new[] { (a, b), (b, a) })
        {
            foreach (var (point, min, max) in inner.Pieces)
            {
                if (min.X < outer.Min.X || min.Y < outer.Min.Y || min.Z < outer.Min.Z || max.X > outer.Max.X || max.Y > outer.Max.Y || max.Z > outer.Max.Z)
                {
                    continue;
                }

                switch (FitGeometry.Inside(outer, point))
                {
                    case null:
                        return new Met(Meets.Open, found, outer);
                    case true:
                        return new Met(Meets.Inside, found, inner, point);
                }
            }
        }

        if (found is null || found.Distance > meeting)
        {
            return new Met(Meets.Apart, found);
        }

        // Meeting with no surfaces crossing strictly (faces lying in one plane, edges along faces) may still be an overlap: two cubes
        // side by side, half into each other, share their top and side planes. A point just inside one, by a face of it the other
        // comes near, lying inside the other says so; an open mesh can't say.
        foreach (var (inner, outer) in new[] { (a, b), (b, a) })
        {
            if (!inner.Closed || !outer.Closed)
            {
                return new Met(Meets.Open, found, inner.Closed ? outer : inner);
            }

            if (FitGeometry.Shares(inner, outer, cancellationToken) is { } inside)
            {
                return new Met(Meets.PartInside, found, inner, inside);
            }
        }

        return new Met(Meets.Touching, found);
    }
    // </exported>
}
