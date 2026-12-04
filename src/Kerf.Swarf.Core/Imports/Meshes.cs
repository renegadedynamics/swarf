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

    /// <summary>
    /// The volume it encloses, in cubic millimetres, as Kerf measures it (Kerf request 38, decision 3805: exact for the
    /// triangles, checked as its solid is checked), so the figure shown and the solid a Cut takes are one; null where Kerf
    /// finds it bounds none (<see cref="VolumeWhyNot"/> says why). C28, *proposed* 4 December 2026: Swarf's own sum is
    /// no longer shown.
    /// </summary>
    public double? Volume { get; init; }

    /// <summary>Kerf's bound on the rounding of <see cref="Volume"/>, in cubic millimetres (its <c>MassProperties.Error</c>).</summary>
    public double VolumeError { get; init; }

    /// <summary>What Kerf turned round to measure it, in words ("4 triangles turned round to face out"), which is said
    /// beside the volume wherever it is shown, never a bare figure; null where nothing was.</summary>
    public string? VolumeTurned { get; init; }

    /// <summary>Why it has no volume, in words ("it isn't closed"), where <see cref="Volume"/> is null.</summary>
    public string? VolumeWhyNot { get; init; }

    /// <summary>The volume as said beside it: "6,000 mm³", "6,000 mm³ (4 triangles turned round to face out)".</summary>
    public string? VolumeSaid => Volume is { } v ? $"{v.ToString("#,0.###", CultureInfo.InvariantCulture)} mm³" + (VolumeTurned is { } turned ? $" ({turned})" : "") : null;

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
            if (VolumeSaid is { } volume)
            {
                parts.Add(volume);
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
        Volume = bodies.All(b => b.Volume is not null) ? bodies.Sum(b => b.Volume!.Value) : null,
        VolumeError = bodies.Sum(b => b.VolumeError),
        VolumeTurned = bodies.Any(b => b.VolumeTurned is not null) ? string.Join("; ", bodies.Select(b => b.VolumeTurned).OfType<string>()) : null,
        VolumeWhyNot = bodies.Select(b => b.VolumeWhyNot).OfType<string>().FirstOrDefault(),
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
        var volume = Measured(mesh, cancellationToken);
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
            Volume = volume.Volume,
            VolumeError = volume.Error,
            VolumeTurned = volume.Turned,
            VolumeWhyNot = volume.WhyNot,
        };
    }

    /// <summary>
    /// A mesh's volume as Kerf measures it (Kerf's <c>TriangleMesh.Measure</c>): the figure and its rounding's bound, what
    /// was turned round to measure it, or why there is none, in Swarf's words. Every caller of Kerf's measure of a mesh's
    /// volume comes through here, so a mesh that bounds none is always said, never measured as 0.
    /// </summary>
    public static (double? Volume, double Error, string? Turned, string? WhyNot) Measured(Triangles mesh, CancellationToken cancellationToken = default)
    {
        if (mesh.TriangleCount == 0)
        {
            return (null, 0, null, "it has no triangles");
        }

        var made = Kerf.Meshing.TriangleMesh.Make(mesh.Positions, mesh.Corners);
        if (!made.TryGetValue(out var triangles))
        {
            return (null, 0, null, "Kerf can't hold its triangles");
        }

        var measured = triangles.Measure(Kerf.Measurement.Dimension.Volume, cancellationToken);
        static double? Count(Kerf.Diagnostic d) => d.Values.Where(v => v.Name == "count").Select(v => (double?)v.Value).FirstOrDefault();
        if (!measured.TryGetValue(out var properties))
        {
            var why = measured.Diagnostics.FirstOrDefault(d => d.IsError)?.Code.Value switch
            {
                "mesh.open" => "it isn't closed",
                "mesh.non-manifold" => "some edges or corners are shared by more than one surface",
                "mesh.non-orientable" => "its triangles can't all face one way",
                "mesh.degenerate" => "some triangles have no area",
                "mesh.self-intersecting" => "it crosses or touches itself",
                "mesh.nested" => "a piece lies inside another facing the same way",
                var code => $"Kerf can't measure it ({code ?? "no reason given"})",
            };
            return (null, 0, null, why);
        }

        var turned = new List<string>();
        foreach (var d in measured.Diagnostics)
        {
            if (d.Code.Value == "mesh.flipped")
            {
                turned.Add(Count(d) is { } n && n != 1 ? $"{n.ToString("#,0", CultureInfo.InvariantCulture)} triangles turned round to face out" : "1 triangle turned round to face out");
            }
            else if (d.Code.Value == "mesh.inside-out")
            {
                turned.Add(Count(d) is { } n && n != 1 ? $"{n.ToString("#,0", CultureInfo.InvariantCulture)} pieces inside out, turned round" : "inside out, turned round");
            }
        }

        return (properties.Mass, properties.Error ?? 0, turned.Count == 0 ? null : string.Join(", ", turned), null);
    }

    /// <summary>The most work the crossing check does (<see cref="MeshCheck.MaxCrossingWork"/>).</summary>
    public const long MaxCrossingWork = MeshCheck.MaxCrossingWork;
}
