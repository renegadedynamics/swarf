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
        private FitMesh(double[] positions, int[] corners, bool closed, double[]? off)
        {
            (P, T, Closed, Off) = (positions, corners, closed, off);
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

        /// <summary>For a solid's triangles, how far each may lie from the solid's own surface: nought on a flat face, the meshing's tolerance
        /// on a curved one. Null for a mesh, whose triangles are what it is.</summary>
        public double[]? Off { get; }

        /// <summary>Each triangle's box: its least x, y, z, then its greatest.</summary>
        public double[] Boxes { get; }

        public int Count => T.Length / 3;

        public D3 Min { get; }

        public D3 Max { get; }

        /// <summary>A mesh of its nodes and triangles; a solid's with how far each triangle may be from the solid (<see cref="Off"/>).</summary>
        public static FitMesh Of(double[] positions, int[] corners, bool closed, double[]? off = null) => new(positions, corners, closed, off);

        /// <summary>Several bodies as one: what a part of several is to another part.</summary>
        public static FitMesh Joined(System.Collections.Generic.IReadOnlyList<FitMesh> bodies)
        {
            if (bodies.Count == 1)
            {
                return bodies[0];
            }

            var (positions, corners, off) = (new System.Collections.Generic.List<double>(), new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<double>());
            foreach (var body in bodies)
            {
                var first = positions.Count / 3;
                positions.AddRange(body.P);
                corners.AddRange(body.T.Select(c => first + c));
                off.AddRange(body.Off ?? []);
            }

            return new([.. positions], [.. corners], bodies.All(b => b.Closed), off.Count > 0 ? [.. off] : null);
        }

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
        /// crossings, the pairs measured, whether it stopped at its bound before the end, and whether an edge passes through by more than
        /// rounding could make it (a ten-thousandth of a millimetre either side).</summary>
        public sealed record Nearest(double Distance, D3 A, D3 B, bool Crossing, (D3 Min, D3 Max)? Crossed, long Work, bool Stopped, bool Deep = false);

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
            // Pairs measured, and what is looked through to find them, cheaper each: a long triangle at an angle has a box over thousands of cells.
            var (work, looked) = (0L, 0L);
            foreach (var t in other)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (from, to) = (Cell(b.Boxes[6 * t], b.Boxes[6 * t + 1], b.Boxes[6 * t + 2]), Cell(b.Boxes[6 * t + 3], b.Boxes[6 * t + 4], b.Boxes[6 * t + 5]));
                looked += (long)(to.Item1 - from.Item1 + 1) * (to.Item2 - from.Item2 + 1) * (to.Item3 - from.Item3 + 1);
                if (looked / 8 > maxWork)
                {
                    return new Nearest(double.MaxValue, default, default, false, null, work, true);
                }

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
            var (crossing, deep) = (false, false);
            (D3 Min, D3 Max)? crossed = null;
            Nearest Halted() => best <= reach ? new Nearest(best, bestA, bestB, crossing, crossed, work, true, deep) : new Nearest(double.MaxValue, default, default, crossing, crossed, work, true, deep);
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
                            if (++looked / 16 + work > maxWork)
                            {
                                return Halted();
                            }

                            if (!grid.TryGetValue((x, y, z), out var list))
                            {
                                continue;
                            }

                            looked += list.Count;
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
                                    return Halted();
                                }

                                var (d, pa, pb, cross) = Between(ta, b.Corners(u));
                                if (cross)
                                {
                                    crossing = true;
                                    deep = deep || Deep(ta, b.Corners(u));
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

            return best <= reach || crossing ? new Nearest(crossing ? 0 : best, bestA, bestB, crossing, crossed, work, false, deep) : null;
        }

        // Whether two triangles that cross do so by more than rounding: an edge of one with an end well clear of the other's plane on each side,
        // passing well within it.
        private static bool Deep((D3 A, D3 B, D3 C) s, (D3 A, D3 B, D3 C) t)
        {
            const double clear = 1e-4;
            bool Passes((D3 A, D3 B, D3 C) edges, (D3 A, D3 B, D3 C) face)
            {
                var n = D3.Cross(face.B - face.A, face.C - face.A);
                if (n.Length < 1e-12)
                {
                    return false;
                }

                foreach (var (from, to) in new[] { (edges.A, edges.B), (edges.B, edges.C), (edges.C, edges.A) })
                {
                    var (p, q) = (D3.Dot(from - face.A, n) / n.Length, D3.Dot(to - face.A, n) / n.Length);
                    if (Math.Min(p, q) > -clear || Math.Max(p, q) < clear || Through(from, to, face) is not { } at)
                    {
                        continue;
                    }

                    double From(D3 x, D3 y) => D3.Cross(y - x, at - x).Length / (y - x).Length;
                    if (Math.Min(From(face.A, face.B), Math.Min(From(face.B, face.C), From(face.C, face.A))) > clear)
                    {
                        return true;
                    }
                }

                return false;
            }

            return Passes(s, t) || Passes(t, s);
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
        /// <summary>They share nothing, and nothing of one is as near the other as touching; <c>Found</c> has how near, where it was asked.</summary>
        Apart,

        /// <summary>They meet, and share no more than counts (<see cref="Thinnest"/>).</summary>
        Touching,

        /// <summary>They share volume.</summary>
        Overlap,

        /// <summary>One, <c>Of</c>, lies inside the other whole.</summary>
        Inside,

        /// <summary><c>Of</c> isn't closed near the other, so what is inside it can't be told.</summary>
        Open,

        /// <summary>The meshes are too fine to compare in the work allowed.</summary>
        Stopped,

        /// <summary>A solid's curved face comes nearer than its triangles are true to, so whether they share anything can't be told.</summary>
        TooNear,

        /// <summary>Pieces of <c>Of</c> overlap one another or are inside out, so what is inside it here can't be told.</summary>
        Tangled,

        /// <summary><c>Of</c> is a solid with a face whose triangles are further from it than <see cref="Furthest"/>, or it isn't known how far.</summary>
        Unmeasured,
    }

    /// <summary>How two bodies meet, and what was found. <c>Of</c> is the body the answer is about, where it is about one; <c>Volume</c>, what they share, null
    /// where it can't be measured; <c>About</c>, whether that is only as true as a solid's curved faces are meshed; <c>AtLeast</c>, whether there may be
    /// more, by a piece that isn't closed; <c>Gap</c>, whether how near they come was measured to the end.</summary>
    public sealed record Met(Meets How, FitGeometry.Nearest? Found = null, FitMesh? Of = null, double? Volume = null, bool About = false, bool AtLeast = false, bool Gap = true)
    {
        /// <summary>How far the triangles of <c>Of</c> may be from it, where that is what leaves it in doubt: of the faces that come that near the other body, never of
        /// the worst of it wherever that is.</summary>
        public double Within { get; init; }
    }

    /// <summary>How far a solid's triangles may be from it and still be as close as they are asked for, a hundredth of a millimetre, with what is allowed over that.</summary>
    public const double Close = 0.0135;

    /// <summary>How far they may be and be compared at all: moved further, a thin wall's two sides would pass through each other.</summary>
    public const double Furthest = 0.25;

    /// <summary>The most triangle pairs measured for one pair of bodies.</summary>
    public const long MostWork = 20_000_000;

    /// <summary>The most work for one volume, in triangle pairs, with what is looked through to find them: cheaper each than a distance.</summary>
    public const long MostLayers = 100_000_000;

    /// <summary>How thin a layer of a mesh is taken for the rounding of its numbers, which hold about seven figures, in a file: a
    /// ten-millionth of how large it is or how far from the origin, and at least a millionth of a millimetre. A solid's are its own, in double precision, so only that. What two bodies share must be thicker than
    /// theirs together to count.</summary>
    public static double Thinnest(FitMesh mesh) => mesh.Off is not null ? 1e-6 : Math.Max(1e-6, 1e-7 * Math.Max((mesh.Max - mesh.Min).Length, Math.Max(mesh.Max.Length, mesh.Min.Length)));

    /// <summary>
    /// How two bodies meet, by the space they share. That is worked out from how much of each lies under every triangle, and so without asking
    /// which triangles cross: faces in one plane, an edge along a face or a body turned any way are no special case of it. A mesh is first drawn in by
    /// the rounding of its file, so what is left shared is really shared; and a solid's curved faces are moved in and out by as much as their triangles may be off
    /// the solid, so an overlap is said only where they share space at the least, and that they are clear only where they share none at the most.
    /// How near they come is measured where <paramref name="reach"/> is nought or more, bodies within <paramref name="meeting"/> of each other touching.
    /// </summary>
    public static Met Of(FitMesh a, FitMesh b, double reach, double meeting, System.Threading.CancellationToken cancellationToken)
    {
        var sharing = Sharing(a, b, meeting, cancellationToken);
        if (sharing.How != Meets.Apart || reach < 0)
        {
            return sharing;
        }

        // A little over what is touching, as faces that meet and are turned are a rounding apart.
        var found = FitGeometry.Of(a, b, Math.Max(reach, 2 * meeting), MostWork, cancellationToken);
        return found is { Stopped: true, Crossing: false } ? new Met(Meets.Apart, found, Gap: false)
            : new Met(found is not null && (found.Crossing || found.Distance <= meeting) ? Meets.Touching : Meets.Apart, found);
    }

    private static Met Sharing(FitMesh wholeA, FitMesh wholeB, double meeting, System.Threading.CancellationToken cancellationToken)
    {
        var (a, b) = (By(wholeA, wholeB), By(wholeB, wholeA));
        var met = Shared(a, b, meeting, cancellationToken);
        return met.Of is not { } of ? met : met with
        {
            Of = ReferenceEquals(of, a) ? wholeA : ReferenceEquals(of, b) ? wholeB : of,
            Within = met.How != Meets.TooNear ? 0 : ReferenceEquals(of, a) ? Nearing(a, b, cancellationToken) : Nearing(b, a, cancellationToken),
        };

        // How far off the faces that meet the other body are: the worst of those that come as near as that.
        static double Nearing(FitMesh of, FitMesh other, System.Threading.CancellationToken cancellationToken)
        {
            foreach (var off in of.Off!.Where(o => o > Close).Distinct().OrderDescending())
            {
                var face = FitMesh.Of(of.P, [.. Enumerable.Range(0, of.Count).Where(t => of.Off![t] == off).SelectMany(t => new[] { of.T[3 * t], of.T[3 * t + 1], of.T[3 * t + 2] })], closed: false);
                if (FitGeometry.Of(face, other, 2 * off, MostWork, cancellationToken) is not null)
                {
                    return off;
                }
            }

            return Close;
        }
    }

    // A body as another meets it: a face its triangles follow less closely than most, but too far from the other for that to matter, taken as any other face.
    // The solid's own face is as far from the other as that too, so nothing of it is left out.
    private static FitMesh By(FitMesh mesh, FitMesh other)
    {
        if (mesh.Off is not { Length: > 0 } off || off.Max() <= Close)
        {
            return mesh;
        }

        var slack = Math.Min(Slack(other), 2 * Furthest);
        bool Reaches(int t)
        {
            var (by, box) = (2 * off[t] + slack, mesh.Boxes);
            return !double.IsFinite(by) || Meet(new D3(box[6 * t], box[6 * t + 1], box[6 * t + 2]), new D3(box[6 * t + 3], box[6 * t + 4], box[6 * t + 5]), other.Min, other.Max, by);
        }

        return FitMesh.Of(mesh.P, mesh.T, mesh.Closed, [.. off.Select((o, t) => o <= Close || Reaches(t) ? o : Close)]);
    }

    private static Met Shared(FitMesh a, FitMesh b, double meeting, System.Threading.CancellationToken cancellationToken)
    {
        // Where a solid's face is isn't known closely enough, and it may come to the other.
        if (Slack(a) > 2 * Furthest || Slack(b) > 2 * Furthest)
        {
            return new Met(Meets.Unmeasured, Of: Slack(a) > 2 * Furthest ? a : b);
        }

        // Curved faces may bulge past their triangles' box.
        var slack = Math.Max(Slack(a), Slack(b));
        if (!Meet(a.Min, a.Max, b.Min, b.Max, slack))
        {
            return new Met(Meets.Apart);
        }

        var (sa, sb) = (Shells.Of(a, cancellationToken), Shells.Of(b, cancellationToken));
        var closed = Closed(a, sa, b, sb, cancellationToken);
        var opens = new[] { (Open: a, Shells: sa, Other: b, Its: sb), (Open: b, Shells: sb, Other: a, Its: sa) }.Where(o => o.Shells.OpenAbout(o.Open, o.Other, meeting)).ToList();
        if (opens.Count == 0 || closed.How == Meets.Stopped)
        {
            return closed;
        }

        if (closed.How is Meets.Overlap or Meets.Inside)
        {
            return closed with { How = Meets.Overlap, Of = null, AtLeast = true };
        }

        // Pieces that aren't closed, each by itself: surfaces that cross well through the other's overlap whatever they bound, and so does one inside a closed piece.
        var found = opens.Select(o => o.Shells.OpenNear(o.Open, o.Other, meeting))
            .Select((near, i) => opens[i].Open == a ? FitGeometry.Of(near, b, 2 * meeting, MostWork, cancellationToken) : FitGeometry.Of(a, near, 2 * meeting, MostWork, cancellationToken)).ToList();
        if (found.FirstOrDefault(f => f is { Deep: true }) is { } deep)
        {
            return new Met(Meets.Overlap, deep);
        }

        for (var i = 0; i < opens.Count; i++)
        {
            if (found[i] is null && opens[i].Shells.OpenIn(opens[i].Open, opens[i].Other, opens[i].Its, cancellationToken))
            {
                return new Met(Meets.Overlap, Of: opens[i].Open);
            }
        }

        // Whether a piece of the other lies in what isn't closed can't be told, where that goes round it at all.
        for (var i = 0; i < opens.Count; i++)
        {
            var held = found[i] is not null ? true : opens[i].Shells.MayHold(opens[i].Open, opens[i].Other, meeting, cancellationToken);
            if (held is not false)
            {
                return new Met(held is null || found[i] is { Stopped: true } ? Meets.Stopped : Meets.Open, found[i], opens[i].Open);
            }
        }

        return closed;
    }

    // What the closed pieces of two bodies share.
    private static Met Closed(FitMesh a, Shells sa, FitMesh b, Shells sb, System.Threading.CancellationToken cancellationToken)
    {
        if (sa.T.Length == 0 || sb.T.Length == 0)
        {
            return new Met(Meets.Apart);
        }

        var least = Clashes.Least(sa.Volume(a), sb.Volume(b));
        var exact = !Curved(a) && !Curved(b);
        var most = Layers.Between(sa.Moved(a, 1), sa, sb.Moved(b, 1), sb, cancellationToken);
        if (most is null)
        {
            return new Met(Meets.Stopped);
        }

        var (ka, kb) = (sa.SoundOf(a, cancellationToken), sb.SoundOf(b, cancellationToken));
        if (ka is null || kb is null)
        {
            return new Met(Meets.Stopped);
        }

        // Neither is inside out anywhere, so what they share can't cancel: nothing in all is nothing anywhere.
        if ((ka.Value.Whole || ka.Value.Bodies) && (kb.Value.Whole || kb.Value.Bodies) && most.Total <= least)
        {
            return new Met(Meets.Apart);
        }

        var low = exact ? most : Layers.Between(sa.Moved(a, -1), sa, sb.Moved(b, -1), sb, cancellationToken);
        var drawn = Layers.Between(sa.Points(a), sa, sb.Points(b), sb, cancellationToken);
        if (low is null || drawn is null)
        {
            return new Met(Meets.Stopped);
        }

        if (!ka.Value.Whole || !kb.Value.Whole)
        {
            // One sound body of each and no other: what they share is what those do.
            System.Collections.Generic.Dictionary<(int, int), double> ByBody(Layers layers) => layers.By.GroupBy(p => (sa.BodyOf(p.Key.A), sb.BodyOf(p.Key.B))).ToDictionary(g => g.Key, g => g.Sum(p => p.Value));
            var met = ByBody(most).Where(p => p.Value > least).ToList();
            if (!ka.Value.Bodies || !kb.Value.Bodies || met.Count != 1)
            {
                return low.Both(cancellationToken) ? new Met(Meets.Overlap) : new Met(exact || most.Both(cancellationToken) == false ? Meets.Tangled : Meets.TooNear, Of: ka.Value.Whole ? b : a);
            }

            var pair = met[0].Key;
            return Judged(Layers.Known(ByBody(low), pair), Layers.Known(ByBody(drawn), pair), met[0].Value, least, null, Curved(a) ? a : b);
        }

        // One inside the other whole is said as that.
        var (va, vb) = (sa.Volume(a), sb.Volume(b));
        var inner = drawn.Total >= Math.Min(va, vb) * (1 - 1e-6) ? va <= vb ? a : b : null;
        return Judged(low.Total, drawn.Total, most.Total, least, inner, Curved(a) ? a : b);
    }

    private static Met Judged(double low, double drawn, double most, double least, FitMesh? inner, FitMesh curved) =>
        drawn <= least ? new Met(curved.Off is null ? Meets.Apart : Meets.TooNear, Of: curved)
        : low <= least ? new Met(Meets.TooNear, Of: curved) : new Met(inner is null ? Meets.Overlap : Meets.Inside, Of: inner, Volume: drawn, About: most - low > 1e-6 * drawn);

    private static bool Curved(FitMesh mesh) => mesh.Off is { } off && off.Any(o => o > 0);

    private static double Slack(FitMesh mesh) => mesh.Off is { Length: > 0 } off ? 2 * off.Max() : 0;

    // Whether two boxes share room, with a little to spare.
    private static bool Meet(D3 amin, D3 amax, D3 bmin, D3 bmax, double slack) =>
        amin.X < bmax.X + slack && bmin.X < amax.X + slack && amin.Y < bmax.Y + slack && bmin.Y < amax.Y + slack && amin.Z < bmax.Z + slack && bmin.Z < amax.Z + slack;

    /// <summary>
    /// A mesh's pieces: triangles that share edges, however far round. Those that are closed are kept, their triangles wound one way round each; those
    /// that aren't, apart. Where more than two triangles meet at an edge (two cubes that touch along it), those with the mesh's inside between them are taken
    /// together, and a point where pieces only touch is a point of each. The same for a mesh however it is moved, so kept with its triangles and worked out once.
    /// </summary>
    private sealed class Shells
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<int[], Shells> Made = new();

        private readonly System.Threading.Lock _working = new();
        private (bool Whole, bool Bodies)? _sound;
        private int[] _body = [];
        private bool _asked;

        private readonly int[] _nodes;

        private Shells(int[] t, int[] nodes, int[] piece, int[] from, (int[] T, bool Uneven)[] open, int count) => (T, _nodes, Piece, From, Open, Count) = (t, nodes, piece, from, open, count);

        /// <summary>The closed pieces' triangles, by their places in <see cref="Points"/>.</summary>
        public int[] T { get; }

        /// <summary>Which piece each of <see cref="T"/>'s triangles is of.</summary>
        public int[] Piece { get; }

        /// <summary>Which of the mesh's triangles each of <see cref="T"/>'s is.</summary>
        public int[] From { get; }

        /// <summary>The pieces that aren't closed: the triangles of each by the mesh's own points, and whether some are wound against their neighbours.</summary>
        public (int[] T, bool Uneven)[] Open { get; }

        public int Count { get; }

        public static Shells Of(FitMesh mesh, System.Threading.CancellationToken cancellationToken)
        {
            if (!Made.TryGetValue(mesh.T, out var made))
            {
                Made.AddOrUpdate(mesh.T, made = Find(mesh.P, mesh.T, cancellationToken));
            }

            return made;
        }

        /// <summary>The volume the closed pieces bound, by their winding.</summary>
        public double Volume(FitMesh mesh) => Math.Abs(Signed(Points(mesh)));

        /// <summary>The closed pieces' points as the mesh stands.</summary>
        public double[] Points(FitMesh mesh)
        {
            var points = new double[3 * _nodes.Length];
            for (var i = 0; i < _nodes.Length; i++)
            {
                (points[3 * i], points[3 * i + 1], points[3 * i + 2]) = (mesh.P[3 * _nodes[i]], mesh.P[3 * _nodes[i] + 1], mesh.P[3 * _nodes[i] + 2]);
            }

            return points;
        }

        // Of a mesh near where it stands, so that one far from the origin loses no figures.
        public double Signed(double[] p)
        {
            var (sum, at) = (0.0, new D3(p[3 * T[0]], p[3 * T[0] + 1], p[3 * T[0] + 2]));
            for (var i = 0; i < T.Length; i += 3)
            {
                sum += D3.Dot(Node(p, T[i]) - at, D3.Cross(Node(p, T[i + 1]) - at, Node(p, T[i + 2]) - at));
            }

            return sum / 6;
        }

        private static D3 Node(double[] p, int i) => new(p[3 * i], p[3 * i + 1], p[3 * i + 2]);

        private static Shells Find(double[] p, int[] t, System.Threading.CancellationToken cancellationToken)
        {
            var count = t.Length / 3;
            bool Flat(int i) => t[3 * i] == t[3 * i + 1] || t[3 * i + 1] == t[3 * i + 2] || t[3 * i] == t[3 * i + 2];
            // Every side of every triangle, sorted so that those along one edge come together.
            var sides = Enumerable.Range(0, t.Length).Where(s => !Flat(s / 3)).ToArray();
            var keys = new long[sides.Length];
            var inside = 0.0;
            for (var k = 0; k < sides.Length; k++)
            {
                if ((k & 0xFFFF) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                var (from, to) = (t[sides[k]], t[Next(sides[k])]);
                keys[k] = ((long)Math.Min(from, to) << 32) | (uint)Math.Max(from, to);
                if (sides[k] % 3 == 0)
                {
                    inside += D3.Dot(Node(p, t[sides[k]]) - Node(p, t[0]), D3.Cross(Node(p, t[sides[k] + 1]) - Node(p, t[0]), Node(p, t[sides[k] + 2]) - Node(p, t[0])));
                }
            }

            Array.Sort(keys, sides);
            cancellationToken.ThrowIfCancellationRequested();

            // Triangles beside each other, and so the pieces; and the corners at one point of one piece's skin.
            var (parent, corner) = (Enumerable.Range(0, count).ToArray(), Enumerable.Range(0, t.Length).ToArray());
            var (links, broken) = (new System.Collections.Generic.List<(int A, int B, bool Against)>(sides.Length / 2), new System.Collections.Generic.List<int>());
            void Link(int s, int u)
            {
                var against = t[s] == t[u];
                links.Add((s / 3, u / 3, against));
                parent[Root(parent, s / 3)] = Root(parent, u / 3);
                corner[Root(corner, s)] = Root(corner, against ? u : Next(u));
                corner[Root(corner, Next(s))] = Root(corner, against ? Next(u) : u);
            }

            for (int first = 0, end; first < sides.Length; first = end)
            {
                for (end = first + 1; end < sides.Length && keys[end] == keys[first]; end++)
                {
                }

                if (end - first == 2)
                {
                    Link(sides[first], sides[first + 1]);
                }
                else
                {
                    broken.AddRange(Paired(p, t, sides.AsSpan(first, end - first), inside < 0, Link).Select(s => s / 3));
                }
            }

            // A piece whose every edge has two triangles, some wound against their neighbours, is wound again one way round, as most of it is.
            var (uneven, open) = (new System.Collections.Generic.HashSet<int>(), new System.Collections.Generic.HashSet<int>(broken.Select(i => Root(parent, i))));
            foreach (var link in links)
            {
                if (link.Against)
                {
                    uneven.Add(Root(parent, link.A));
                }
            }

            var turned = Rewound(count, links, i => uneven.Contains(Root(parent, i)) && !open.Contains(Root(parent, i)), out var twisted);
            open.UnionWith(twisted.Select(i => Root(parent, i)));
            var (number, places, nodes) = (new System.Collections.Generic.Dictionary<int, int>(), new int[t.Length], new System.Collections.Generic.List<int>());
            var (own, from2, piece, left) = (new System.Collections.Generic.List<int>(t.Length), new System.Collections.Generic.List<int>(count), new System.Collections.Generic.List<int>(count), new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<int>>());
            int Place(int c)
            {
                var root = Root(corner, c);
                if (places[root] == 0)
                {
                    nodes.Add(t[c]);
                    places[root] = nodes.Count;
                }

                return places[root] - 1;
            }

            for (var i = 0; i < count; i++)
            {
                if (Flat(i))
                {
                    continue;
                }

                var root = Root(parent, i);
                if (open.Contains(root))
                {
                    if (!left.TryGetValue(root, out var loose))
                    {
                        left[root] = loose = [];
                    }

                    loose.AddRange([t[3 * i], t[3 * i + 1], t[3 * i + 2]]);
                    continue;
                }

                if (!number.TryGetValue(root, out var n))
                {
                    number[root] = n = number.Count;
                }

                var (b, c) = turned[i] ? (3 * i + 2, 3 * i + 1) : (3 * i + 1, 3 * i + 2);
                own.AddRange([Place(3 * i), Place(b), Place(c)]);
                piece.Add(n);
                from2.Add(i);
            }

            return new([.. own], [.. nodes], [.. piece], [.. from2], [.. left.Select(l => (l.Value.ToArray(), uneven.Contains(l.Key)))], number.Count);
        }

        // The next corner round a triangle.
        private static int Next(int corner) => corner % 3 == 2 ? corner - 2 : corner + 1;

        private static int Root(int[] parent, int x)
        {
            while (parent[x] != x)
            {
                x = parent[x] = parent[parent[x]];
            }

            return x;
        }

        // The sides along one edge, where they aren't two: taken together in twos with the mesh's inside between them, going round the edge. Gives those that
        // are left, by which the mesh isn't closed.
        private static System.Collections.Generic.List<int> Paired(double[] p, int[] t, ReadOnlySpan<int> sides, bool insideOut, Action<int, int> link)
        {
            var from = Math.Min(t[sides[0]], t[Next(sides[0])]);
            var along = Node(p, Math.Max(t[sides[0]], t[Next(sides[0])])) - Node(p, from);
            along *= 1 / Math.Max(along.Length, 1e-300);
            var (u, v) = (default(D3), default(D3));
            var round = new System.Collections.Generic.List<(double Angle, bool Into, int Side)>();
            foreach (var side in sides)
            {
                var away = Node(p, t[Next(Next(side))]) - Node(p, from);
                away -= along * D3.Dot(away, along);
                if (round.Count == 0)
                {
                    (u, v) = (away, D3.Cross(along, away));
                }

                // Going round, a triangle that runs down the edge is gone in by, and one that runs up it is come out by.
                round.Add((Math.Atan2(D3.Dot(away, v), D3.Dot(away, u)), t[side] != from != insideOut, side));
            }

            // Two at one angle, to rounding, are the faces of pieces that touch: out of one, then into the other.
            round = [.. round.OrderBy(r => Math.Round(r.Angle / 1e-5)).ThenBy(r => r.Into)];
            var gone = new System.Collections.Generic.List<int>();
            var unmet = new System.Collections.Generic.List<int>();
            foreach (var (_, into, side) in round)
            {
                if (into)
                {
                    gone.Add(side);
                }
                else if (gone.Count > 0)
                {
                    link(gone[^1], side);
                    gone.RemoveAt(gone.Count - 1);
                }
                else
                {
                    unmet.Add(side);
                }
            }

            // Those round past the start.
            foreach (var side in unmet.ToList())
            {
                if (gone.Count > 0)
                {
                    link(gone[^1], side);
                    gone.RemoveAt(gone.Count - 1);
                    unmet.Remove(side);
                }
            }

            return [.. gone, .. unmet];
        }

        // Which triangles to turn round so that each of these pieces is wound one way; a triangle of each that can't be, as it has one side.
        private static bool[] Rewound(int count, System.Collections.Generic.List<(int A, int B, bool Against)> links, Func<int, bool> of, out System.Collections.Generic.List<int> twisted)
        {
            var (turn, seen) = (new bool[count], new bool[count]);
            twisted = [];
            var beside = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<(int Other, bool Against)>>();
            foreach (var link in links)
            {
                if (!of(link.A))
                {
                    continue;
                }

                foreach (var (one, other) in new[] { (link.A, link.B), (link.B, link.A) })
                {
                    if (!beside.TryGetValue(one, out var list))
                    {
                        beside[one] = list = [];
                    }

                    list.Add((other, link.Against));
                }
            }

            foreach (var start in beside.Keys)
            {
                if (seen[start])
                {
                    continue;
                }

                var (queue, piece) = (new System.Collections.Generic.Queue<int>([start]), new System.Collections.Generic.List<int>());
                seen[start] = true;
                while (queue.TryDequeue(out var i))
                {
                    piece.Add(i);
                    foreach (var (other, against) in beside[i])
                    {
                        if (!seen[other])
                        {
                            (seen[other], turn[other]) = (true, turn[i] ^ against);
                            queue.Enqueue(other);
                        }
                        else if (turn[other] != (turn[i] ^ against) && (twisted.Count == 0 || twisted[^1] != start))
                        {
                            twisted.Add(start);
                        }
                    }
                }

                if (piece.Count(i => turn[i]) * 2 > piece.Count)
                {
                    foreach (var i in piece)
                    {
                        turn[i] = !turn[i];
                    }
                }
            }

            return turn;
        }

        /// <summary>The body a piece is of, once <see cref="SoundOf"/> has told: its own, or for a hollow, the piece it is in.</summary>
        public int BodyOf(int piece) => _body.Length > 0 ? _body[piece] : piece;

        /// <summary>
        /// Whether each point is inside the closed pieces once or not at all (<c>Whole</c>), and whether that is so of each body alone (<c>Bodies</c>), a piece
        /// with the hollows in it (<see cref="BodyOf"/>): none overlaps itself, and none is inside out. Told by the space a body shares with itself, which
        /// is its volume only then. Null where that is too much work.
        /// </summary>
        public (bool Whole, bool Bodies)? SoundOf(FitMesh mesh, System.Threading.CancellationToken cancellationToken)
        {
            // A solid's one body is sound as Kerf made it.
            if (mesh.Off is not null && Count == 1)
            {
                return (true, true);
            }

            lock (_working)
            {
                if (_asked)
                {
                    return _sound;
                }

                if (Points(mesh) is var p && Layers.Between(p, this, p, this, cancellationToken) is { } own)
                {
                    var (volumes, area) = (new double[Count], 0.0);
                    var at = Node(p, T[0]);
                    for (var i = 0; i < Piece.Length; i++)
                    {
                        var (a, b, c) = (Node(p, T[3 * i]) - at, Node(p, T[3 * i + 1]) - at, Node(p, T[3 * i + 2]) - at);
                        volumes[Piece[i]] += D3.Dot(a, D3.Cross(b, c)) / 6;
                        area += D3.Cross(b - a, c - a).Length / 2;
                    }

                    // As much as the rounding of the file's numbers makes of pieces that touch.
                    var little = Math.Max(1e-6, Thinnest(mesh) * area);
                    var whole = volumes.Sum();
                    if (whole < 0)
                    {
                        (whole, volumes) = (-whole, [.. volumes.Select(v => -v)]);
                    }

                    // A piece that faces in is a hollow of the least that has it whole within, and no other hollow where it is.
                    var body = Enumerable.Range(0, Count).ToArray();
                    double Both(int one, int other) => Layers.Known(own.By, (one, other));
                    var within = own.By.Where(p => volumes[p.Key.A] < 0 && volumes[p.Key.B] > 0 && Math.Abs(p.Value - volumes[p.Key.A]) <= little).ToLookup(p => p.Key.A, p => p.Key.B);
                    foreach (var hollow in within.Select(g => g.Key).Order())
                    {
                        body[hollow] = within[hollow].OrderBy(r => volumes[r]).ThenBy(r => r)
                            .Where(r => Enumerable.Range(0, Count).All(k => k == hollow || k == r || body[k] != r || Math.Abs(Both(hollow, k)) <= little)).FirstOrDefault(hollow);
                    }

                    var (alone, bound) = (new double[Count], new double[Count]);
                    foreach (var ((a, b), both) in own.By)
                    {
                        alone[body[a]] += body[a] == body[b] ? both : 0;
                    }

                    for (var k = 0; k < Count; k++)
                    {
                        bound[body[k]] += volumes[k];
                    }

                    _body = body;
                    _sound = (Math.Abs(own.Total - whole) <= little, Enumerable.Range(0, Count).All(k => Math.Abs(alone[k] - bound[k]) <= little));
                }

                _asked = true;
                return _sound;
            }
        }

        /// <summary>
        /// The mesh's nodes with its faces moved: a mesh's and a solid's flat ones in by the rounding of its numbers, whichever way is asked; a solid's curved ones
        /// out (1) or in (-1) by as much as their triangles may be off it. Each node goes where its faces' planes, moved,
        /// come nearest to meeting.
        /// </summary>
        public double[] Moved(FitMesh mesh, int way)
        {
            var (p, thin) = (Points(mesh), Thinnest(mesh));
            var outward = Signed(p) >= 0 ? 1.0 : -1.0;
            // The flat faces a node is on settle how it moves along their directions exactly, so that a curved face beside one doesn't lift it off its plane.
            var solid = mesh.Off is not null;
            var (fixedTo, held, settled) = (new D3[solid ? p.Length : 0], new int[p.Length / 3], new D3[p.Length / 3]);
            D3 Free(int node, D3 n)
            {
                for (var k = 0; k < held[node]; k++)
                {
                    n -= fixedTo[3 * node + k] * D3.Dot(n, fixedTo[3 * node + k]);
                }

                return n;
            }

            // For each node, the sum over its other triangles of n nT (six numbers), n t (three), how many, and the furthest any goes.
            var sums = new double[p.Length / 3 * 11];
            for (var pass = solid ? 0 : 1; pass < 2; pass++)
            {
                for (var i = 0; i < Piece.Length; i++)
                {
                    var curved = mesh.Off is { } off && off[From[i]] > 0;
                    var by = curved ? way * mesh.Off![From[i]] : -thin;
                    var (a, b, c) = (Node(p, T[3 * i]), Node(p, T[3 * i + 1]), Node(p, T[3 * i + 2]));
                    var n = D3.Cross(b - a, c - a);
                    var longest = Math.Max((b - a).Length, Math.Max((c - b).Length, (a - c).Length));
                    if ((solid && !curved) != (pass == 0) || n.Length <= 1e-5 * longest)
                    {
                        continue; // the other pass's, or a sliver, whose direction is only rounding
                    }

                    n *= outward / n.Length;
                    for (var k = 0; k < 3; k++)
                    {
                        var node = T[3 * i + k];
                        var free = Free(node, n);
                        if (pass == 0)
                        {
                            if (held[node] < 3 && free.Length > 1e-3)
                            {
                                var along = free * (1 / free.Length);
                                fixedTo[3 * node + held[node]++] = along;
                                settled[node] += along * Math.Clamp((by - D3.Dot(n, settled[node])) / free.Length, -10 * thin, 10 * thin);
                            }

                            continue;
                        }

                        var s = 11 * node;
                        sums[s] += free.X * free.X;
                        sums[s + 1] += free.X * free.Y;
                        sums[s + 2] += free.X * free.Z;
                        sums[s + 3] += free.Y * free.Y;
                        sums[s + 4] += free.Y * free.Z;
                        sums[s + 5] += free.Z * free.Z;
                        sums[s + 6] += free.X * by;
                        sums[s + 7] += free.Y * by;
                        sums[s + 8] += free.Z * by;
                        sums[s + 9]++;
                        sums[s + 10] = Math.Max(sums[s + 10], Math.Abs(by));
                    }
                }
            }

            var moved = (double[])p.Clone();
            for (var i = 0; i < p.Length / 3; i++)
            {
                var s = 11 * i;
                if (sums[s + 9] == 0)
                {
                    (moved[3 * i], moved[3 * i + 1], moved[3 * i + 2]) = (p[3 * i] + settled[i].X, p[3 * i + 1] + settled[i].Y, p[3 * i + 2] + settled[i].Z);
                    continue;
                }

                // Damped a little, so that faces nearly in one plane don't send a node far along it.
                var damp = 1e-2 * sums[s + 9];
                double xx = sums[s] + damp, xy = sums[s + 1], xz = sums[s + 2], yy = sums[s + 3] + damp, yz = sums[s + 4], zz = sums[s + 5] + damp;
                double x = sums[s + 6], y = sums[s + 7], z = sums[s + 8];
                double cx = yy * zz - yz * yz, cy = xz * yz - xy * zz, cz = xy * yz - xz * yy;
                var det = xx * cx + xy * cy + xz * cz;
                var by = Free(i, new D3((cx * x + cy * y + cz * z) / det, (cy * x + (xx * zz - xz * xz) * y + (xy * xz - xx * yz) * z) / det,
                                        (cz * x + (xy * xz - xx * yz) * y + (xx * yy - xy * xy) * z) / det));
                by = by * Math.Min(1, 3 * sums[s + 10] / Math.Max(by.Length, 1e-300)) + settled[i];
                (moved[3 * i], moved[3 * i + 1], moved[3 * i + 2]) = (p[3 * i] + by.X, p[3 * i + 1] + by.Y, p[3 * i + 2] + by.Z);
            }

            return moved;
        }

        /// <summary>Whether what isn't closed of this mesh, all of it together, comes near the other's box or lies round it.</summary>
        public bool OpenAbout(FitMesh mesh, FitMesh other, double near) =>
            Open.Length > 0 && Bounds(mesh.P, Open.SelectMany(o => o.T)) is var (lo, hi) && Meet(lo, hi, other.Min, other.Max, near);

        /// <summary>The pieces that aren't closed and come near the other's box, as a mesh of their own.</summary>
        public FitMesh OpenNear(FitMesh mesh, FitMesh other, double near) =>
            FitMesh.Of(mesh.P, [.. Open.Where(o => Bounds(mesh.P, o.T) is var (lo, hi) && Meet(lo, hi, other.Min, other.Max, near)).SelectMany(o => o.T)], closed: false);

        /// <summary>Whether a piece that isn't closed of this mesh lies inside the other, where nothing of the two comes near: each is told by one place of it.</summary>
        public bool OpenIn(FitMesh mesh, FitMesh other, Shells its, System.Threading.CancellationToken cancellationToken)
        {
            if (its.T.Length == 0)
            {
                return false;
            }

            var around = its.Points(other);
            var ground = Over(around, its.T, cancellationToken);
            foreach (var (t, _) in Open)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // A place of no pattern, so that what is over it isn't an edge.
                var at = Node(mesh.P, t[0]) * 0.2137 + Node(mesh.P, t[1]) * 0.3391 + Node(mesh.P, t[2]) * 0.4472;
                if (Meet(at, at, other.Min, other.Max, 0) && (ground.Within(at) ?? (int)Math.Round(Round(around, its.T, at))) != 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static Ground Over(double[] p, int[] t, System.Threading.CancellationToken cancellationToken)
        {
            var (lo, hi) = Bounds(p, t);
            var ground = new Ground(p, t, lo.X - 1e-3, lo.Y - 1e-3, hi.X + 1e-3, hi.Y + 1e-3);
            ground.Sort(cancellationToken);
            return ground;
        }

        // How often triangles go round a place, by the angle each fills seen from it: a whole number of times where they are closed.
        private static double Round(double[] p, System.Collections.Generic.IReadOnlyList<int> t, D3 at)
        {
            var sum = 0.0;
            for (var i = 0; i < t.Count; i += 3)
            {
                var (a, b, c) = (Node(p, t[i]) - at, Node(p, t[i + 1]) - at, Node(p, t[i + 2]) - at);
                sum += Math.Atan2(D3.Dot(a, D3.Cross(b, c)), a.Length * b.Length * c.Length + D3.Dot(a, b) * c.Length + D3.Dot(b, c) * a.Length + D3.Dot(c, a) * b.Length);
            }

            return sum / (2 * Math.PI);
        }

        /// <summary>
        /// Whether any of the other, which comes near none of what isn't closed of this mesh, may lie inside that: where it goes a quarter of the way round or more, seen from
        /// there, or in the box of a piece wound both ways, which can't be asked. Null where that is too much work.
        /// </summary>
        public bool? MayHold(FitMesh mesh, FitMesh other, double meeting, System.Threading.CancellationToken cancellationToken)
        {
            var places = Places(other, Bounds(mesh.P, Open.SelectMany(o => o.T)));
            if (places.Count == 0)
            {
                return false;
            }

            var (round, work) = (new double[places.Count], 0L);
            foreach (var (open, uneven) in Open)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var t = open;
                if (uneven)
                {
                    var (lo, hi) = Bounds(mesh.P, t);
                    if (places.Any(x => Meet(x, x, lo, hi, meeting)))
                    {
                        return true;
                    }

                    continue;
                }

                // The sides that have no other triangle, by which triangles to one place close the piece. What those fill of the view is taken from the
                // whole times the closed piece goes round, which is quickly told by what is over a place.
                var bare = new System.Collections.Generic.Dictionary<(int, int), int>();
                for (var c = 0; c < t.Length; c++)
                {
                    var (from, to) = (t[c], t[Next(c)]);
                    var side = (Math.Min(from, to), Math.Max(from, to));
                    bare[side] = (bare.TryGetValue(side, out var known) ? known : 0) + (from < to ? 1 : -1);
                }

                var lid = new System.Collections.Generic.List<int>();
                var (middle, ends) = (default(D3), 0);
                foreach (var ((from, to), times) in bare)
                {
                    for (var k = 0; k < Math.Abs(times); k++)
                    {
                        lid.AddRange(times > 0 ? [to, from, mesh.P.Length / 3] : [from, to, mesh.P.Length / 3]);
                        (middle, ends) = (middle + Node(mesh.P, from) + Node(mesh.P, to), ends + 2);
                    }
                }

                var plain = t.Length <= lid.Count + 24;
                var (points, ground) = (mesh.P, default(Ground));
                if (!plain)
                {
                    middle *= 1.0 / Math.Max(1, ends);
                    // Only the points the piece uses, as a mesh may have many pieces.
                    var (own, at) = (new System.Collections.Generic.Dictionary<int, int>(), new System.Collections.Generic.List<double>());
                    int Own(int node)
                    {
                        if (!own.TryGetValue(node, out var n))
                        {
                            own[node] = n = own.Count;
                            var x = node == mesh.P.Length / 3 ? middle : Node(mesh.P, node);
                            at.AddRange([x.X, x.Y, x.Z]);
                        }

                        return n;
                    }

                    t = [.. t.Select(Own)];
                    lid = [.. lid.Select(Own)];
                    points = [.. at];
                    ground = Over(points, [.. t, .. lid], cancellationToken);
                }

                for (var i = 0; i < places.Count; i++)
                {
                    if ((i & 0xFF) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    // A little to one side, by less than the piece is away, so that what is over it isn't an edge.
                    var x = places[i] + new D3(0.37, 0.61, 0.13) * meeting;
                    var times = ground?.Within(x);
                    work += (times is null ? t.Length : lid.Count) / 3 + 1;
                    if (work > MostWork)
                    {
                        return null;
                    }

                    round[i] += Math.Abs(times is { } whole ? whole - Round(points, lid, x) : Round(points, t, x));
                    if (round[i] > 0.25)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // Places of a mesh within a box, to ask what is round them: its points, and some along each side that only passes through.
        private static System.Collections.Generic.List<D3> Places(FitMesh mesh, (D3 Lo, D3 Hi) box)
        {
            var (lo, hi) = box;
            var (places, seen) = (new System.Collections.Generic.List<D3>(), new System.Collections.Generic.HashSet<int>());
            bool In(D3 x) => x.X >= lo.X && x.X <= hi.X && x.Y >= lo.Y && x.Y <= hi.Y && x.Z >= lo.Z && x.Z <= hi.Z;
            for (var c = 0; c < mesh.T.Length; c++)
            {
                var (a, b) = (mesh.Node(mesh.T[c]), mesh.Node(mesh.T[Next(c)]));
                if (In(a) && seen.Add(mesh.T[c]))
                {
                    places.Add(a);
                }

                if ((In(a) && In(b)) || !Meet(Low(a, b), High(a, b), lo, hi, 1e-9))
                {
                    continue;
                }

                var (first, last, along) = (0.0, 1.0, b - a);
                foreach (var (at, by, least, most) in new[] { (a.X, along.X, lo.X, hi.X), (a.Y, along.Y, lo.Y, hi.Y), (a.Z, along.Z, lo.Z, hi.Z) })
                {
                    if (by != 0)
                    {
                        var (s, e) = ((least - at) / by, (most - at) / by);
                        (first, last) = (Math.Max(first, Math.Min(s, e)), Math.Min(last, Math.Max(s, e)));
                    }
                }

                if (first < last)
                {
                    places.AddRange(new[] { 0.23, 0.48, 0.77 }.Select(s => a + along * (first + s * (last - first))));
                }
            }

            return places;
        }

        private static (D3 Min, D3 Max) Bounds(double[] p, System.Collections.Generic.IEnumerable<int> corners)
        {
            var (lo, hi) = (new D3(double.MaxValue, double.MaxValue, double.MaxValue), new D3(double.MinValue, double.MinValue, double.MinValue));
            foreach (var c in corners)
            {
                (lo, hi) = (Low(lo, Node(p, c)), High(hi, Node(p, c)));
            }

            return (lo, hi);
        }

        private static D3 Low(D3 a, D3 b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));

        private static D3 High(D3 a, D3 b) => new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));
    }

    /// <summary>
    /// The space two closed meshes share. A point is inside a closed mesh by as many of its triangles above it, seen straight up, as face up less those
    /// that face down; so the space inside both is the sum, over each triangle of one and each of the other that lie over the same ground, of the ground
    /// they share times the height of the lower there, with its sign. Each of those is a small sum of its own that changes smoothly as the meshes
    /// move, so nothing hangs on whether faces are in one plane or an edge lies on a face.
    /// </summary>
    private sealed class Layers
    {
        private readonly System.Collections.Generic.List<(double X, double Y)> _places;
        private readonly Ground _a, _b;

        private Layers(double total, System.Collections.Generic.Dictionary<(int A, int B), double> by, System.Collections.Generic.List<(double X, double Y)> places, Ground a, Ground b) =>
            (Total, By, _places, _a, _b) = (total, by, places, a, b);

        /// <summary>The space inside both, counted as often as it is inside each; each mesh taken to face out.</summary>
        public double Total { get; }

        /// <summary>The same for each piece of one with each of the other.</summary>
        public System.Collections.Generic.Dictionary<(int A, int B), double> By { get; }

        /// <summary>What is kept under a pair, or nothing.</summary>
        public static double Known(System.Collections.Generic.Dictionary<(int, int), double> by, (int, int) pair) => by.TryGetValue(pair, out var known) ? known : 0;

        /// <summary>What two meshes' closed pieces share, their nodes as given; null where they are too fine for <see cref="MostLayers"/>.</summary>
        public static Layers? Between(double[] pa, Shells a, double[] pb, Shells b, System.Threading.CancellationToken cancellationToken)
        {
            var by = new System.Collections.Generic.Dictionary<(int, int), double>();
            var places = new System.Collections.Generic.List<(double, double)>();
            var (ga, gb) = (Box(pa, a.T), Box(pb, b.T));
            var (x0, y0, x1, y1) = (Math.Max(ga.X0, gb.X0), Math.Max(ga.Y0, gb.Y0), Math.Min(ga.X1, gb.X1), Math.Min(ga.Y1, gb.Y1));
            var sign = (a.Signed(pa) >= 0 ? 1.0 : -1.0) * (b.Signed(pb) >= 0 ? 1.0 : -1.0);
            var (over, under) = (new Ground(pa, a.T, x0, y0, x1, y1), new Ground(pb, b.T, x0, y0, x1, y1));
            if (x0 >= x1 || y0 >= y1)
            {
                return new Layers(0, by, places, over, under);
            }

            // Heights from the middle of what they share, so that little is lost taking one large sum from another.
            var level = (Math.Max(ga.Z0, gb.Z0) + Math.Min(ga.Z1, gb.Z1)) / 2;
            under.Sort(cancellationToken);
            var seen = new int[b.T.Length / 3];
            // Pairs taken, and all the work: what was looked through to find them too, about a thirtieth of a pair each.
            var (pairs, work, pause) = (0L, 0L, 0L);
            Span<double> poly = stackalloc double[24], spare = stackalloc double[24], heights = stackalloc double[24];
            for (var t = 0; t < a.T.Length / 3; t++)
            {
                if ((t & 0xFF) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                if (!under.Cells(over, t, out var from, out var to))
                {
                    continue;
                }

                for (var cy = from.Y; cy <= to.Y; cy++)
                {
                    for (var cx = from.X; cx <= to.X; cx++)
                    {
                        work += 1 + under.In(cx, cy).Length / 32;
                        if (work > MostLayers)
                        {
                            return null;
                        }

                        if (work > pause)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            pause = work + 0xFFFF;
                        }

                        foreach (var u in under.In(cx, cy))
                        {
                            if (seen[u] == t + 1)
                            {
                                continue;
                            }

                            seen[u] = t + 1;
                            if (!over.Near(t, under, u))
                            {
                                continue;
                            }

                            (pairs, work) = (pairs + 1, work + 1);
                            var corners = Common(over, t, under, u, ref poly, ref spare);
                            if (corners < 3)
                            {
                                continue;
                            }

                            var (space, ground) = Under(over, t, under, u, poly, corners, heights, level);
                            var key = (a.Piece[t], b.Piece[u]);
                            by[key] = Known(by, key) + sign * over.Way(t) * under.Way(u) * space;
                            if (ground > 1e-9 && (places.Count < 4096 || pairs % 64 == 0) && places.Count < 20_000)
                            {
                                var (x, y) = (0.0, 0.0);
                                for (var k = 0; k < corners; k++)
                                {
                                    (x, y) = (x + poly[2 * k] / corners, y + poly[2 * k + 1] / corners);
                                }

                                places.Add((x, y));
                            }
                        }
                    }
                }
            }

            return new Layers(by.Values.Sum(), by, places, over, under);
        }

        /// <summary>Whether a place is found that is inside both, however often it is inside either and whichever way round their pieces are: looked for straight up
        /// through the ground their triangles share.</summary>
        public bool Both(System.Threading.CancellationToken cancellationToken)
        {
            _a.Sort(cancellationToken);
            var step = Math.Max(1, _places.Count / 4096);
            for (var i = 0; i < _places.Count; i += step)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (x, y) = _places[i];
                var layers = _a.Up(x, y).Select(l => (l.Z, A: l.Way, B: 0)).Concat(_b.Up(x, y).Select(l => (l.Z, A: 0, B: l.Way))).OrderBy(l => l.Z).ToList();
                if (layers.Sum(l => l.A) != 0 || layers.Sum(l => l.B) != 0)
                {
                    continue; // through an edge, where the count can't be trusted
                }

                var (ina, inb) = (0, 0);
                for (var k = 0; k + 1 < layers.Count; k++)
                {
                    (ina, inb) = (ina + layers[k].A, inb + layers[k].B);
                    if (ina != 0 && inb != 0 && layers[k + 1].Z - layers[k].Z > 1e-6)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static (double X0, double Y0, double Z0, double X1, double Y1, double Z1) Box(double[] p, int[] t)
        {
            var (x0, y0, z0, x1, y1, z1) = (double.MaxValue, double.MaxValue, double.MaxValue, double.MinValue, double.MinValue, double.MinValue);
            foreach (var c in t)
            {
                (x0, y0, z0) = (Math.Min(x0, p[3 * c]), Math.Min(y0, p[3 * c + 1]), Math.Min(z0, p[3 * c + 2]));
                (x1, y1, z1) = (Math.Max(x1, p[3 * c]), Math.Max(y1, p[3 * c + 1]), Math.Max(z1, p[3 * c + 2]));
            }

            return (x0, y0, z0, x1, y1, z1);
        }

        // The ground two triangles share, seen from above: one cut by each side of the other. How many corners it has.
        private static int Common(Ground a, int t, Ground b, int u, ref Span<double> poly, ref Span<double> spare)
        {
            for (var k = 0; k < 3; k++)
            {
                (poly[2 * k], poly[2 * k + 1]) = a.Corner(t, k);
            }

            var count = 3;
            var way = b.Way(u);
            for (var k = 0; k < 3 && count >= 3; k++)
            {
                var (p, q) = (b.Corner(u, k), b.Corner(u, (k + 1) % 3));
                double ex = way * (q.X - p.X), ey = way * (q.Y - p.Y);
                var kept = 0;
                var (lx, ly) = (poly[2 * count - 2], poly[2 * count - 1]);
                var last = ex * (ly - p.Y) - ey * (lx - p.X);
                for (var i = 0; i < count; i++)
                {
                    var (x, y) = (poly[2 * i], poly[2 * i + 1]);
                    var side = ex * (y - p.Y) - ey * (x - p.X);
                    if (side >= 0 != last >= 0)
                    {
                        var s = last / (last - side);
                        (spare[2 * kept], spare[2 * kept + 1]) = (lx + s * (x - lx), ly + s * (y - ly));
                        kept++;
                    }

                    if (side >= 0)
                    {
                        (spare[2 * kept], spare[2 * kept + 1]) = (x, y);
                        kept++;
                    }

                    (lx, ly, last) = (x, y, side);
                }

                var was = poly;
                poly = spare;
                spare = was;
                count = kept;
            }

            return count;
        }

        // The space under the lower of two triangles over ground they share, above a level; and that ground.
        private static (double Space, double Ground) Under(Ground a, int t, Ground b, int u, Span<double> poly, int corners, Span<double> heights, double level)
        {
            for (var k = 0; k < corners; k++)
            {
                heights[2 * k] = a.Height(t, poly[2 * k], poly[2 * k + 1]) - level;
                heights[2 * k + 1] = b.Height(u, poly[2 * k], poly[2 * k + 1]) - level;
            }

            var (space, ground) = (0.0, 0.0);
            for (var k = 1; k + 1 < corners; k++)
            {
                var area = Math.Abs((poly[2 * k] - poly[0]) * (poly[2 * k + 3] - poly[1]) - (poly[2 * k + 1] - poly[1]) * (poly[2 * k + 2] - poly[0])) / 2;
                double g0 = heights[0] - heights[1], g1 = heights[2 * k] - heights[2 * k + 1], g2 = heights[2 * k + 2] - heights[2 * k + 3];
                ground += area;
                space += area * ((heights[1] + heights[2 * k + 1] + heights[2 * k + 3]) / 3 + Below(g0, g1, g2));
            }

            return (space, ground);
        }

        // The mean over a triangle of what is under nought of a height that is these at its corners.
        private static double Below(double a, double b, double c)
        {
            if (a > b)
            {
                (a, b) = (b, a);
            }

            if (b > c)
            {
                (b, c) = (c, b);
            }

            if (a > b)
            {
                (a, b) = (b, a);
            }

            return c <= 0 ? (a + b + c) / 3
                : a >= 0 ? 0
                : b >= 0 ? a * a / ((a - b) * (a - c)) * a / 3
                : (a + b + c) / 3 - c * c / ((c - a) * (c - b)) * c / 3;
        }
    }

    // Triangles seen from above, over the ground two meshes share, in a grid of it.
    private sealed class Ground(double[] p, int[] t, double x0, double y0, double x1, double y1)
    {
        private readonly int _across = Math.Clamp((int)Math.Sqrt(t.Length / 6.0), 1, 512);
        private int[]? _starts;
        private int[] _in = [];

        public (double X, double Y) Corner(int i, int k) => (p[3 * t[3 * i + k]], p[3 * t[3 * i + k] + 1]);

        private double Area(int i)
        {
            var (a, b, c) = (Corner(i, 0), Corner(i, 1), Corner(i, 2));
            return (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        }

        /// <summary>1 where a triangle faces up, -1 where it faces down, 0 on edge.</summary>
        public int Way(int i) => Math.Sign(Area(i));

        /// <summary>How high a triangle is over a place on it: never more than its corners, however steep.</summary>
        public double Height(int i, double x, double y)
        {
            var (a, b, c) = (Corner(i, 0), Corner(i, 1), Corner(i, 2));
            var area = Area(i);
            double za = p[3 * t[3 * i] + 2], zb = p[3 * t[3 * i + 1] + 2], zc = p[3 * t[3 * i + 2] + 2];
            var v = ((x - a.X) * (c.Y - a.Y) - (y - a.Y) * (c.X - a.X)) / area;
            var w = ((b.X - a.X) * (y - a.Y) - (b.Y - a.Y) * (x - a.X)) / area;
            return Math.Clamp(za + v * (zb - za) + w * (zc - za), Math.Min(za, Math.Min(zb, zc)), Math.Max(za, Math.Max(zb, zc)));
        }

        private (double X0, double Y0, double X1, double Y1) Box(int i)
        {
            var (a, b, c) = (Corner(i, 0), Corner(i, 1), Corner(i, 2));
            return (Math.Min(a.X, Math.Min(b.X, c.X)), Math.Min(a.Y, Math.Min(b.Y, c.Y)), Math.Max(a.X, Math.Max(b.X, c.X)), Math.Max(a.Y, Math.Max(b.Y, c.Y)));
        }

        public bool Near(int i, Ground other, int j)
        {
            var (a, b) = (Box(i), other.Box(j));
            return a.X0 < b.X1 && b.X0 < a.X1 && a.Y0 < b.Y1 && b.Y0 < a.Y1;
        }

        private (int X, int Y) Cell(double x, double y) =>
            (Math.Clamp((int)((x - x0) / (x1 - x0) * _across), 0, _across - 1), Math.Clamp((int)((y - y0) / (y1 - y0) * _across), 0, _across - 1));

        /// <summary>The cells of this grid a triangle, of this mesh or the other, may lie over; false for one on edge, or off the ground.</summary>
        public bool Cells(Ground of, int i, out (int X, int Y) from, out (int X, int Y) to)
        {
            var box = of.Box(i);
            (from, to) = ((0, 0), (0, 0));
            if (of.Way(i) == 0 || box.X0 >= x1 || box.X1 <= x0 || box.Y0 >= y1 || box.Y1 <= y0)
            {
                return false;
            }

            (from, to) = (Cell(box.X0, box.Y0), Cell(box.X1, box.Y1));
            return true;
        }

        /// <summary>Puts each triangle in the cells it may lie over.</summary>
        public void Sort(System.Threading.CancellationToken cancellationToken)
        {
            if (_starts is not null)
            {
                return;
            }

            var starts = new int[_across * _across + 1];
            for (var pass = 0; pass < 2; pass++)
            {
                for (var i = 0; i < t.Length / 3; i++)
                {
                    if ((i & 0xFFF) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    if (!Cells(this, i, out var from, out var to))
                    {
                        continue;
                    }

                    for (var y = from.Y; y <= to.Y; y++)
                    {
                        for (var x = from.X; x <= to.X; x++)
                        {
                            if (pass == 0)
                            {
                                starts[y * _across + x]++;
                            }
                            else
                            {
                                _in[--starts[y * _across + x]] = i;
                            }
                        }
                    }
                }

                if (pass == 0)
                {
                    for (var c = 1; c < starts.Length; c++)
                    {
                        starts[c] += starts[c - 1];
                    }

                    _in = new int[starts[^1]];
                }
            }

            _starts = starts;
        }

        public ReadOnlySpan<int> In(int x, int y) => _in.AsSpan(_starts![y * _across + x], _starts[y * _across + x + 1] - _starts[y * _across + x]);

        /// <summary>How often the triangles go round a place, by those under it; null where that is through an edge, and can't be trusted.</summary>
        public int? Within(D3 at)
        {
            var (all, under) = (0, 0);
            foreach (var (z, way) in Up(at.X, at.Y))
            {
                (all, under) = (all + way, under + (z < at.Z ? way : 0));
            }

            return all == 0 ? under : null;
        }

        /// <summary>The triangles straight up from a place: how high each is there, and 1 where going up through it goes in, -1 where it comes out.</summary>
        public System.Collections.Generic.List<(double Z, int Way)> Up(double x, double y)
        {
            var found = new System.Collections.Generic.List<(double, int)>();
            var cell = Cell(x, y);
            foreach (var i in In(cell.X, cell.Y))
            {
                var (a, b, c, way) = (Corner(i, 0), Corner(i, 1), Corner(i, 2), Way(i));
                double Side((double X, double Y) f, (double X, double Y) g) => way * ((g.X - f.X) * (y - f.Y) - (g.Y - f.Y) * (x - f.X));
                if (Side(a, b) >= 0 && Side(b, c) >= 0 && Side(c, a) >= 0)
                {
                    found.Add((Height(i, x, y), -way));
                }
            }

            return found;
        }
    }
    // </exported>
}
