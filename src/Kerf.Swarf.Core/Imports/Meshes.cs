using System.Globalization;
using Kerf.Geometry;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// A mesh's triangles, in millimetres: each node once (x, y, z), and three node numbers a triangle, wound counter-clockwise
/// seen from outside where the file has it so. Immutable once made.
/// </summary>
public sealed class Triangles
{
    public Triangles(double[] positions, int[] corners)
    {
        if (positions.Length % 3 != 0 || corners.Length % 3 != 0)
        {
            throw new ArgumentException("A mesh is three numbers a node and three nodes a triangle.");
        }

        Positions = positions;
        Corners = corners;
        var (min, max) = (new[] { double.MaxValue, double.MaxValue, double.MaxValue }, new[] { double.MinValue, double.MinValue, double.MinValue });
        for (var i = 0; i < positions.Length; i++)
        {
            min[i % 3] = Math.Min(min[i % 3], positions[i]);
            max[i % 3] = Math.Max(max[i % 3], positions[i]);
        }

        Box = positions.Length == 0 ? (default, default) : (new Point3D(min[0], min[1], min[2]), new Point3D(max[0], max[1], max[2]));
    }

    /// <summary>x, y, z of each node.</summary>
    public double[] Positions { get; }

    /// <summary>Three node numbers a triangle.</summary>
    public int[] Corners { get; }

    public int NodeCount => Positions.Length / 3;

    public int TriangleCount => Corners.Length / 3;

    /// <summary>The box round every node.</summary>
    public (Point3D Min, Point3D Max) Box { get; }

    public Point3D Node(int i) => new(Positions[3 * i], Positions[(3 * i) + 1], Positions[(3 * i) + 2]);

    /// <summary>Several meshes as one, each's nodes its own (a 3MF's bodies together).</summary>
    public static Triangles Joined(IReadOnlyList<Triangles> meshes)
    {
        var positions = new double[meshes.Sum(m => m.Positions.Length)];
        var corners = new int[meshes.Sum(m => m.Corners.Length)];
        int p = 0, c = 0;
        foreach (var m in meshes)
        {
            var first = p / 3;
            m.Positions.CopyTo(positions, p);
            for (var i = 0; i < m.Corners.Length; i++)
            {
                corners[c + i] = first + m.Corners[i];
            }

            p += m.Positions.Length;
            c += m.Corners.Length;
        }

        return new Triangles(positions, corners);
    }

    /// <summary>The same triangles with every node mapped (a mesh moved or turned), in the same order.</summary>
    public Triangles Mapped(Func<Point3D, Point3D> map)
    {
        var positions = new double[Positions.Length];
        for (var i = 0; i < NodeCount; i++)
        {
            var q = map(Node(i));
            (positions[3 * i], positions[(3 * i) + 1], positions[(3 * i) + 2]) = (q.X, q.Y, q.Z);
        }

        return new Triangles(positions, Corners);
    }
}

/// <summary>
/// What is sound about a mesh and what isn't (the roadmap's "a report of its health"), worked out from its triangles: how
/// many, its size, whether it is closed (every edge shared by two triangles), how many holes it has (loops of edges with
/// one triangle), edges shared by more than two (not one surface), triangles wound against their neighbours (flipped),
/// whether it is inside out, triangles of no area, how many separate pieces, triangles that cross each other (checked up
/// to <see cref="MeshHealth.CrossingLimit"/> triangles, said where not), and its volume where it is closed.
/// </summary>
public sealed record MeshHealth
{
    /// <summary>The most triangles checked for crossing each other: past it the check is skipped and that is said, as it
    /// would take too long to be worth it (measured: 200,000 triangles in about a second on the owner's Mac).</summary>
    public const int CrossingLimit = 200_000;

    public required int Triangles { get; init; }

    public required int Nodes { get; init; }

    /// <summary>Its size along X, Y and Z, in millimetres.</summary>
    public required Vector3D Size { get; init; }

    /// <summary>Edges with one triangle: the edges of its holes.</summary>
    public required int OpenEdges { get; init; }

    /// <summary>Loops of open edges: its holes.</summary>
    public required int Holes { get; init; }

    /// <summary>Edges shared by more than two triangles.</summary>
    public required int OverSharedEdges { get; init; }

    /// <summary>Edges whose two triangles run along them the same way: one is wound against the other (flipped).</summary>
    public required int FlippedEdges { get; init; }

    /// <summary>Triangles with no area (two corners at one place, or all three in a line).</summary>
    public required int Degenerate { get; init; }

    /// <summary>Separate pieces: groups of triangles joined by edges.</summary>
    public required int Pieces { get; init; }

    /// <summary>Pairs of triangles found crossing each other, or null where not checked (past <see cref="CrossingLimit"/>).</summary>
    public required int? Crossings { get; init; }

    /// <summary>The volume enclosed, in cubic millimetres, by the triangles' winding: negative for one inside out. Only
    /// meaningful where <see cref="Closed"/>.</summary>
    public required double SignedVolume { get; init; }

    /// <summary>The unit it was read in, by key (<c>mm</c>, <c>in</c>…), and how that was decided, in words.</summary>
    public required string Unit { get; init; }

    /// <summary>Closed: every edge shared by exactly two triangles.</summary>
    public bool Closed => OpenEdges == 0 && OverSharedEdges == 0;

    /// <summary>Closed and wound consistently, but enclosing a negative volume: every triangle faces in.</summary>
    public bool InsideOut => Closed && FlippedEdges == 0 && SignedVolume < 0;

    /// <summary>Whether it is sound enough to be made a solid: closed, wound one way, facing out, no triangle of no area and
    /// none crossing another, as checked.</summary>
    public bool Sound => Closed && FlippedEdges == 0 && !InsideOut && Degenerate == 0 && Crossings == 0 && Pieces == 1;

    /// <summary>The volume where it encloses one, in cubic millimetres; null where it isn't closed and wound one way.</summary>
    public double? Volume => Closed && FlippedEdges == 0 ? Math.Abs(SignedVolume) : null;

    /// <summary>What a maker reads: the count, the size, and what is wrong or that nothing is.</summary>
    public string Said
    {
        get
        {
            static string N(double x) => x.ToString("#,0.###", CultureInfo.InvariantCulture);
            static string Count(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n.ToString("#,0", CultureInfo.InvariantCulture)} {many}";
            var parts = new List<string>
            {
                Count(Triangles, "triangle", "triangles"),
                $"{N(Size.X)} × {N(Size.Y)} × {N(Size.Z)} mm",
            };
            parts.AddRange(Faults);
            if (Volume is { } volume)
            {
                parts.Add($"{N(volume)} mm³");
            }

            return string.Join(", ", parts);
        }
    }

    /// <summary>Each thing wrong with it, in words; "closed" where nothing is.</summary>
    public IReadOnlyList<string> Faults
    {
        get
        {
            static string Count(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n.ToString("#,0", CultureInfo.InvariantCulture)} {many}";
            var faults = new List<string>();
            if (OpenEdges > 0)
            {
                faults.Add($"not closed: {Count(Holes, "hole", "holes")} ({Count(OpenEdges, "open edge", "open edges")})");
            }

            if (OverSharedEdges > 0)
            {
                faults.Add($"{Count(OverSharedEdges, "edge", "edges")} shared by more than two triangles");
            }

            if (FlippedEdges > 0)
            {
                faults.Add($"triangles wound against their neighbours along {Count(FlippedEdges, "edge", "edges")} (flipped)");
            }

            if (InsideOut)
            {
                faults.Add("inside out (every triangle faces in)");
            }

            if (Degenerate > 0)
            {
                faults.Add(Count(Degenerate, "triangle", "triangles") + " of no area");
            }

            if (Crossings is > 0)
            {
                faults.Add($"crossing itself ({Count(Crossings.Value, "pair", "pairs")} of triangles)");
            }

            if (faults.Count == 0)
            {
                faults.Add(Crossings is null ? "closed (not checked for crossing itself: too many triangles)" : "closed");
            }

            if (Pieces > 1)
            {
                faults.Add($"{Pieces} separate pieces");
            }

            return faults;
        }
    }

    /// <summary>
    /// The health of several bodies together (a 3MF's), each worked out on its own: their counts summed, so one body's
    /// hole is counted once and two bodies that overlap aren't a crossing (each is a body of its own); unchecked for
    /// crossings where any is; its size the box round them all.
    /// </summary>
    public static MeshHealth Together(IReadOnlyList<MeshHealth> bodies, Triangles all, string unit) => new()
    {
        Triangles = bodies.Sum(b => b.Triangles),
        Nodes = bodies.Sum(b => b.Nodes),
        Size = all.TriangleCount == 0 ? default : all.Box.Max - all.Box.Min,
        OpenEdges = bodies.Sum(b => b.OpenEdges),
        Holes = bodies.Sum(b => b.Holes),
        OverSharedEdges = bodies.Sum(b => b.OverSharedEdges),
        FlippedEdges = bodies.Sum(b => b.FlippedEdges),
        Degenerate = bodies.Sum(b => b.Degenerate),
        Pieces = bodies.Sum(b => b.Pieces),
        Crossings = bodies.Any(b => b.Crossings is null) ? null : bodies.Sum(b => b.Crossings!.Value),
        SignedVolume = bodies.Sum(b => b.SignedVolume),
        Unit = unit,
    };

    /// <summary>Works out a mesh's health. Cancellable: the crossing check is the long part.</summary>
    /// <param name="mesh">The triangles.</param>
    /// <param name="unit">The unit it was read in, and how that was decided.</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <param name="crossings">How many pairs cross, where that is known already (the same mesh placed elsewhere), so the
    /// long check isn't made again; worked out where null.</param>
    /// <param name="counts">Where given, the crossing check's work is counted in it (for the tests of its bound).</param>
    public static MeshHealth Of(Triangles mesh, string unit, CancellationToken cancellationToken = default, int? crossings = null, ImportCounts? counts = null)
    {
        var corners = mesh.Corners;
        var count = mesh.TriangleCount;
        // Each undirected edge: how many triangles have it, and the sum of their directions along it (+1 a→b with a < b,
        // −1 b→a), so two triangles wound alike sum to ±2 and two wound against each other to 0.
        // Keyed by the pair of nodes as a tuple, whose hash mixes the two: a long of the two halves hashes to their exclusive
        // or, which on a grid collides so often the dictionary takes quadratic time (measured: 25 s for 200,000 triangles).
        var edges = new Dictionary<(int Lo, int Hi), (int Uses, int Way)>(count * 3 / 2 + 1);
        var pieces = new UnionFind(mesh.NodeCount);
        var degenerate = 0;
        double volume = 0;
        for (var t = 0; t < count; t++)
        {
            if ((t & 0xFFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var (a, b, c) = (corners[3 * t], corners[(3 * t) + 1], corners[(3 * t) + 2]);
            var (pa, pb, pc) = (mesh.Node(a), mesh.Node(b), mesh.Node(c));
            var cross = (pb - pa).Crossed(pc - pa);
            if (a == b || b == c || a == c || cross.Magnitude <= 1e-12 * Math.Max(1, (pb - pa).Magnitude * (pc - pa).Magnitude))
            {
                degenerate++;
            }

            // The divergence theorem: each triangle with the origin a tetrahedron, signed by its winding.
            volume += new Vector3D(pa.X, pa.Y, pa.Z).Dot((new Vector3D(pb.X, pb.Y, pb.Z)).Crossed(new Vector3D(pc.X, pc.Y, pc.Z))) / 6;
            Add(a, b);
            Add(b, c);
            Add(c, a);
            pieces.Join(a, b);
            pieces.Join(b, c);
        }

        void Add(int from, int to)
        {
            if (from == to)
            {
                return;
            }

            var (lo, hi, way) = from < to ? (from, to, 1) : (to, from, -1);
            var key = (lo, hi);
            edges[key] = edges.TryGetValue(key, out var e) ? (e.Uses + 1, e.Way + way) : (1, way);
        }

        int open = 0, over = 0, flipped = 0;
        var holes = new UnionFind(mesh.NodeCount);
        var onHoles = new HashSet<int>();
        foreach (var (key, (uses, way)) in edges)
        {
            if (uses == 1)
            {
                open++;
                var (lo, hi) = key;
                holes.Join(lo, hi);
                onHoles.Add(lo);
                onHoles.Add(hi);
            }
            else if (uses > 2)
            {
                over++;
            }
            else if (way != 0)
            {
                flipped++;
            }
        }

        var used = new HashSet<int>(corners);
        crossings ??= count <= CrossingLimit ? Crossing(mesh, cancellationToken, counts) : null;
        return new MeshHealth
        {
            Triangles = count,
            Nodes = mesh.NodeCount,
            Size = mesh.TriangleCount == 0 ? default : mesh.Box.Max - mesh.Box.Min,
            OpenEdges = open,
            Holes = onHoles.Select(holes.Find).Distinct().Count(),
            OverSharedEdges = over,
            FlippedEdges = flipped,
            Degenerate = degenerate,
            Pieces = used.Select(pieces.Find).Distinct().Count(),
            Crossings = crossings,
            SignedVolume = volume,
            Unit = unit,
        };
    }

    // How many pairs of triangles cross each other, where they share no corner: each triangle's box put in the cells of a
    // grid it covers, and the pairs in a cell tested once, an edge of one through the other.
    /// <summary>The most pairs of triangles compared for crossing, and the most places in the grid they are put: about a
    /// second. A mesh whose triangles crowd together past it (a fan of thousands round one corner) isn't checked, said.</summary>
    public const long MaxCrossingWork = 20_000_000;

    private static int? Crossing(Triangles mesh, CancellationToken cancellationToken, ImportCounts? counts)
    {
        var count = mesh.TriangleCount;
        if (count < 2)
        {
            return 0;
        }

        var (min, max) = mesh.Box;
        var size = max - min;
        // About one triangle a cell, on average, over the box's volume (or area, for a flat one).
        var extent = Math.Max(size.X, Math.Max(size.Y, size.Z));
        var cell = Math.Max(extent / Math.Max(1, Math.Cbrt(count) * 2), 1e-9);
        int Cells(double length) => Math.Clamp((int)Math.Ceiling(length / cell), 1, 512);
        var (nx, ny, nz) = (Cells(size.X), Cells(size.Y), Cells(size.Z));
        var grid = new Dictionary<int, List<int>>();
        int Index(double v, double lo, int n) => Math.Clamp((int)((v - lo) / cell), 0, n - 1);
        long placed = 0;
        for (var t = 0; t < count; t++)
        {
            var (a, b, c) = Corners(mesh, t);
            var (x0, x1) = (Index(Math.Min(a.X, Math.Min(b.X, c.X)), min.X, nx), Index(Math.Max(a.X, Math.Max(b.X, c.X)), min.X, nx));
            var (y0, y1) = (Index(Math.Min(a.Y, Math.Min(b.Y, c.Y)), min.Y, ny), Index(Math.Max(a.Y, Math.Max(b.Y, c.Y)), min.Y, ny));
            var (z0, z1) = (Index(Math.Min(a.Z, Math.Min(b.Z, c.Z)), min.Z, nz), Index(Math.Max(a.Z, Math.Max(b.Z, c.Z)), min.Z, nz));
            placed += (long)(x1 - x0 + 1) * (y1 - y0 + 1) * (z1 - z0 + 1);
            if (placed > MaxCrossingWork)
            {
                counts?.Comparisons += placed;
                return null;
            }

            for (var x = x0; x <= x1; x++)
            {
                for (var y = y0; y <= y1; y++)
                {
                    for (var z = z0; z <= z1; z++)
                    {
                        var key = (((x * ny) + y) * nz) + z;
                        if (!grid.TryGetValue(key, out var list))
                        {
                            grid[key] = list = [];
                        }

                        list.Add(t);
                    }
                }
            }
        }

        // How many pairs there are to compare, before any is: past the bound, not checked.
        var pairs = grid.Values.Sum(l => (long)l.Count * (l.Count - 1) / 2);
        counts?.Comparisons += placed + grid.Count;
        if (pairs > MaxCrossingWork)
        {
            return null;
        }

        var found = new HashSet<(int, int)>();
        var tested = 0L;
        foreach (var list in grid.Values)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if ((++tested & 0xFFFF) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                for (var j = i + 1; j < list.Count; j++)
                {
                    var (s, t) = list[i] < list[j] ? (list[i], list[j]) : (list[j], list[i]);
                    var key = (s, t);
                    if (!found.Contains(key) && !SharesCorner(mesh, s, t) && Cross(mesh, s, t))
                    {
                        found.Add(key);
                    }
                }
            }
        }

        counts?.Comparisons += tested;
        return found.Count;
    }

    private static (Point3D A, Point3D B, Point3D C) Corners(Triangles mesh, int t) =>
        (mesh.Node(mesh.Corners[3 * t]), mesh.Node(mesh.Corners[(3 * t) + 1]), mesh.Node(mesh.Corners[(3 * t) + 2]));

    private static bool SharesCorner(Triangles mesh, int s, int t)
    {
        var c = mesh.Corners;
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                if (c[(3 * s) + i] == c[(3 * t) + j])
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Whether two triangles that share no corner cross: each has corners strictly on both sides of the other's plane (so
    // one only touching the other, a corner or an edge on it, or lying in its plane, doesn't), and the two segments where
    // each meets the other's plane overlap along the line the planes share by more than nothing. At whole-number
    // coordinates the crossing often passes exactly through edges and corners, which a test of an edge through the other's
    // inside misses: this one doesn't.
    private static bool Cross(Triangles mesh, int s, int t)
    {
        var (a, b, c) = Corners(mesh, s);
        var (d, e, f) = Corners(mesh, t);
        var n1 = (b - a).Crossed(c - a);
        var n2 = (e - d).Crossed(f - d);
        var (l1, l2) = (n1.Magnitude, n2.Magnitude);
        if (l1 <= 0 || l2 <= 0)
        {
            return false; // a triangle of no area: counted as that, not as a crossing
        }

        var scale = Math.Max(Math.Max((b - a).Magnitude, (c - a).Magnitude), Math.Max((e - d).Magnitude, (f - d).Magnitude));
        var eps = 1e-9 * scale;
        double D(Vector3D n, double l, Point3D o, Point3D p) => n.Dot(p - o) / l;
        var (da, db, dc) = (D(n2, l2, d, a), D(n2, l2, d, b), D(n2, l2, d, c));
        var (dd, de, df) = (D(n1, l1, a, d), D(n1, l1, a, e), D(n1, l1, a, f));
        static bool BothSides(double x, double y, double z, double eps) => Math.Max(x, Math.Max(y, z)) > eps && Math.Min(x, Math.Min(y, z)) < -eps;
        if (!BothSides(da, db, dc, eps) || !BothSides(dd, de, df, eps))
        {
            return false;
        }

        var line = n1.Crossed(n2);
        if (line.Magnitude <= 1e-12 * l1 * l2)
        {
            return false; // in parallel planes
        }

        var (s0, s1) = Interval(line, (a, da), (b, db), (c, dc));
        var (t0, t1) = Interval(line, (d, dd), (e, de), (f, df));
        var overlap = Math.Min(s1, t1) - Math.Max(s0, t0);
        return overlap > eps * line.Magnitude;
    }

    // Where a triangle meets a plane, as an interval along a line's direction: the points on its edges where the signed
    // distances change sign (a corner on the plane is such a point itself).
    private static (double From, double To) Interval(Vector3D line, (Point3D P, double D) a, (Point3D P, double D) b, (Point3D P, double D) c)
    {
        var points = new List<double>(3);
        foreach (var ((p, dp), (q, dq)) in new[] { (a, b), (b, c), (c, a) })
        {
            if (dp == 0)
            {
                points.Add(line.Dot(new Vector3D(p.X, p.Y, p.Z)));
            }

            if (dp * dq < 0)
            {
                var k = dp / (dp - dq);
                var x = new Vector3D(p.X + ((q.X - p.X) * k), p.Y + ((q.Y - p.Y) * k), p.Z + ((q.Z - p.Z) * k));
                points.Add(line.Dot(x));
            }
        }

        return points.Count == 0 ? (0, -1) : (points.Min(), points.Max());
    }

    private sealed class UnionFind(int size)
    {
        private readonly int[] _parent = [.. Enumerable.Range(0, size)];

        public int Find(int x)
        {
            while (_parent[x] != x)
            {
                _parent[x] = _parent[_parent[x]];
                x = _parent[x];
            }

            return x;
        }

        public void Join(int a, int b)
        {
            var (ra, rb) = (Find(a), Find(b));
            if (ra != rb)
            {
                _parent[ra] = rb;
            }
        }
    }
}
