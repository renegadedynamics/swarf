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
    public bool Sound => Closed && FlippedEdges == 0 && !InsideOut && Degenerate == 0 && Crossings == 0;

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

    /// <summary>Works out a mesh's health. Cancellable: the crossing check is the long part.</summary>
    /// <param name="mesh">The triangles.</param>
    /// <param name="unit">The unit it was read in, and how that was decided.</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <param name="crossings">How many pairs cross, where that is known already (the same mesh placed elsewhere), so the
    /// long check isn't made again; worked out where null.</param>
    public static MeshHealth Of(Triangles mesh, string unit, CancellationToken cancellationToken = default, int? crossings = null)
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
        crossings ??= count <= CrossingLimit ? Crossing(mesh, cancellationToken) : null;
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
    private static int Crossing(Triangles mesh, CancellationToken cancellationToken)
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
        for (var t = 0; t < count; t++)
        {
            var (a, b, c) = Corners(mesh, t);
            var (x0, x1) = (Index(Math.Min(a.X, Math.Min(b.X, c.X)), min.X, nx), Index(Math.Max(a.X, Math.Max(b.X, c.X)), min.X, nx));
            var (y0, y1) = (Index(Math.Min(a.Y, Math.Min(b.Y, c.Y)), min.Y, ny), Index(Math.Max(a.Y, Math.Max(b.Y, c.Y)), min.Y, ny));
            var (z0, z1) = (Index(Math.Min(a.Z, Math.Min(b.Z, c.Z)), min.Z, nz), Index(Math.Max(a.Z, Math.Max(b.Z, c.Z)), min.Z, nz));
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

    // Whether two triangles that share no corner cross: an edge of either passes through the other's inside.
    private static bool Cross(Triangles mesh, int s, int t)
    {
        var (a, b, c) = Corners(mesh, s);
        var (d, e, f) = Corners(mesh, t);
        return Through(a, b, d, e, f) || Through(b, c, d, e, f) || Through(c, a, d, e, f) ||
               Through(d, e, a, b, c) || Through(e, f, a, b, c) || Through(f, d, a, b, c);
    }

    // Möller and Trumbore's test, of the segment p→q against the triangle's inside (its edges and corners excluded, so a
    // touch isn't a crossing).
    private static bool Through(Point3D p, Point3D q, Point3D a, Point3D b, Point3D c)
    {
        var dir = q - p;
        var (ab, ac) = (b - a, c - a);
        var h = (dir).Crossed(ac);
        var det = (ab).Dot(h);
        var scale = ab.Magnitude * ac.Magnitude * dir.Magnitude;
        if (Math.Abs(det) <= 1e-12 * scale)
        {
            return false; // parallel, or a triangle of no area
        }

        const double inside = 1e-9;
        var s = p - a;
        var u = (s).Dot(h) / det;
        if (u <= inside || u >= 1 - inside)
        {
            return false;
        }

        var k = (s).Crossed(ab);
        var v = (dir).Dot(k) / det;
        if (v <= inside || u + v >= 1 - inside)
        {
            return false;
        }

        var along = (ac).Dot(k) / det;
        return along > inside && along < 1 - inside;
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
