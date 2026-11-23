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
    public const int CrossingLimit = MeshCheck.CrossingLimit;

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
        // The one check (MeshCheck), which the exported program's Mesh to solid runs too, on the same arrays.
        var c = MeshCheck.Count(mesh.Positions, mesh.Corners, cancellationToken);
        crossings ??= MeshCheck.Crossings(mesh.Positions, mesh.Corners, cancellationToken, counts is null ? null : work => counts.Comparisons += work);
        return new MeshHealth
        {
            Triangles = mesh.TriangleCount,
            Nodes = mesh.NodeCount,
            Size = mesh.TriangleCount == 0 ? default : mesh.Box.Max - mesh.Box.Min,
            OpenEdges = c.OpenEdges,
            Holes = c.Holes,
            OverSharedEdges = c.OverShared,
            FlippedEdges = c.Flipped,
            Degenerate = c.Degenerate,
            Pieces = c.Pieces,
            Crossings = crossings,
            SignedVolume = c.SignedVolume,
            Unit = unit,
        };
    }

    /// <summary>The most work the crossing check does (<see cref="MeshCheck.MaxCrossingWork"/>).</summary>
    public const long MaxCrossingWork = MeshCheck.MaxCrossingWork;
}
