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

    /// <summary>Of the <see cref="Pieces"/>, those that are cavities: closed, facing in, inside another piece (a hollow part),
    /// as Kerf takes them in its solid. Not separate parts, and not a fault.</summary>
    public int Cavities { get; init; }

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
    public bool Sound => Closed && FlippedEdges == 0 && !InsideOut && Degenerate == 0 && Crossings == 0 && Pieces - Cavities == 1;

    /// <summary>
    /// The volume it encloses, in cubic millimetres, as Kerf measures it (Kerf request 38, decision 3805: exact for the
    /// triangles, checked as its solid is checked), so the figure shown and the solid a Cut takes are one; null where Kerf
    /// finds it bounds none (<see cref="VolumeWhyNot"/> says why). C28, 4 December 2026: Kerf's figure in place of Swarf's
    /// own sum *proposed*; a closed mesh with flipped triangles given a figure, its turning said beside it, *settled*.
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
    public string? VolumeSaid => Values.InWords.Plain(CarryingVolume);

    // The same with its figures carried (InWords).
    private string? CarryingVolume => Volume is { } v
        ? $"{Values.InWords.Figure(v, v.ToString("#,0.###", CultureInfo.InvariantCulture))} mm³" +
          // Kerf's bound on its rounding, where it reaches what is shown (a thousandth of a mm³): said, never hidden in the figure.
          (VolumeError >= 0.0005 ? $" (± {Values.InWords.Alone(Values.InWords.Figure(VolumeError, VolumeError.ToString("#,0.###", CultureInfo.InvariantCulture)), 3)})" : "") +
          (VolumeTurned is { } turned ? $" ({turned})" : "")
        : null;

    /// <summary>What a maker reads: the count, the size, and what is wrong or that nothing is.</summary>
    public string Said => Values.InWords.Plain(Carrying);

    /// <summary>The same in a document's unit.</summary>
    public string SaidIn(Values.NumberUnit unit) => Values.InWords.In(Carrying, unit);

    internal string Carrying
    {
        get
        {
            static string N(double x) => Values.InWords.Figure(x, x.ToString("#,0.###", CultureInfo.InvariantCulture));
            static string Count(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n.ToString("#,0", CultureInfo.InvariantCulture)} {many}";
            var parts = new List<string>
            {
                Count(Triangles, "triangle", "triangles"),
                $"{N(Size.X)} × {N(Size.Y)} × {N(Size.Z)} mm",
            };
            parts.AddRange(Faults);
            if (CarryingVolume is { } volume)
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

            if (Cavities > 0)
            {
                faults.Add(Cavities == 1 ? "hollow (1 cavity inside)" : $"hollow ({Cavities} cavities inside)");
            }

            if (Pieces - Cavities > 1)
            {
                faults.Add($"{Pieces - Cavities} separate pieces");
            }

            return faults;
        }
    }

    /// <summary>
    /// The health of several bodies together (a 3MF's), each worked out on its own: their counts summed, so one body's
    /// hole is counted once and two bodies that overlap aren't a crossing (each is a body of its own); unchecked for
    /// crossings where any is; its size the box round them all.
    /// </summary>
    public static MeshHealth Together(IReadOnlyList<MeshHealth> bodies, Triangles all, string unit,
                                      (double? Volume, double Error, string? Turned, string? WhyNot, bool InsideOut) measured) => new()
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
        // Measured together, as Kerf makes their solid (MeasuredTogether), never each alone: a body facing in is the cavity of
        // the body round it, which alone it is not.
        Volume = measured.Volume,
        VolumeError = measured.Error,
        VolumeTurned = measured.Turned,
        VolumeWhyNot = measured.WhyNot,
        Cavities = bodies.Sum(b => b.Cavities) + (measured.Volume is null || measured.InsideOut ? 0 : bodies.Count(b => b.InsideOut)),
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
            // Pieces facing in, where Kerf found the whole bounds a solid without turning a piece round: its cavities.
            Cavities = volume.Volume is null || volume.InsideOut || c.Pieces < 2 ? 0 : InwardPieces(mesh),
        };
    }

    /// <summary>
    /// A mesh's volume as Kerf measures it (Kerf's <c>TriangleMesh.Measure</c>): the figure and its rounding's bound, what
    /// was turned round to measure it, or why there is none, in Swarf's words. Every caller of Kerf's measure of a mesh's
    /// volume comes through here, so a mesh that bounds none is always said, never measured as 0.
    /// </summary>
    public static (double? Volume, double Error, string? Turned, string? WhyNot, bool InsideOut) Measured(Triangles mesh, CancellationToken cancellationToken = default)
    {
        if (mesh.TriangleCount == 0)
        {
            return (null, 0, null, "it has no triangles", false);
        }

        // The triangles Kerf leaves out (two corners at one point) have no area, so no volume: what is measured is the rest.
        var made = Kerf.Meshing.TriangleMesh.Make(mesh.Positions, mesh.Corners);
        return made.TryGetValue(out var triangles) ? Measured([triangles], cancellationToken) : (null, 0, null, "Kerf can't hold its triangles", false);
    }

    /// <summary>
    /// A 3MF's bodies measured together, as Kerf takes them to make their solid (<see cref="MeshTaken.Gather"/>: each an
    /// object of its own, a body facing in the cavity of the body round it), so the volume shown is the volume a Cut takes.
    /// </summary>
    public static (double? Volume, double Error, string? Turned, string? WhyNot, bool InsideOut) MeasuredTogether(IReadOnlyList<Values.MeshBody> bodies, CancellationToken cancellationToken = default)
    {
        if (MeshTaken.Gather(bodies).Shape is not { } shape)
        {
            return (null, 0, null, "Kerf can't hold its triangles", false);
        }

        var parts = Kerf.Meshing.MeshParts.Of(shape);
        return parts.Problem is not null ? (null, 0, null, "it mixes triangles and surfaces", false) : Measured(parts.Meshes, cancellationToken);
    }

    // The volume Kerf's meshes enclose, summed, in Swarf's words where there is none.
    private static (double? Volume, double Error, string? Turned, string? WhyNot, bool InsideOut) Measured(IReadOnlyList<Kerf.Meshing.TriangleMesh> meshes, CancellationToken cancellationToken)
    {
        double volume = 0, error = 0;
        var insideOut = false;
        var turned = new List<string>();
        foreach (var triangles in meshes)
        {
            var (one, bound, turning, why, turnedOut) = Measured(triangles, cancellationToken);
            if (one is not { } v)
            {
                return (null, 0, null, why, false);
            }

            insideOut |= turnedOut;
            (volume, error) = (volume + v, error + bound);
            if (turning is not null)
            {
                turned.Add(turning);
            }
        }

        return (volume, error, turned.Count == 0 ? null : string.Join(", ", turned), null, insideOut);
    }

    private static (double? Volume, double Error, string? Turned, string? WhyNot, bool InsideOut) Measured(Kerf.Meshing.TriangleMesh triangles, CancellationToken cancellationToken)
    {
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
            return (null, 0, null, why, false);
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

        // Whether Kerf turned a whole piece round, by its code: a piece facing in that Kerf took as a cavity wasn't.
        var insideOut = measured.Diagnostics.Any(d => d.Code.Value == "mesh.inside-out");
        return (properties.Mass, properties.EstimatedError ?? 0, turned.Count == 0 ? null : string.Join(", ", turned), null, insideOut);
    }

    // How many of a mesh's pieces (triangles joined by edges) enclose a negative volume by their winding: face in.
    private static int InwardPieces(Triangles mesh)
    {
        var t = mesh.Corners;
        var p = mesh.Positions;
        var n = t.Length / 3;
        var parent = new int[n];
        for (var i = 0; i < n; i++)
        {
            parent[i] = i;
        }

        int Find(int i)
        {
            while (parent[i] != i)
            {
                (parent[i], i) = (parent[parent[i]], parent[i]);
            }

            return i;
        }

        var first = new Dictionary<(int, int), int>();
        for (var i = 0; i < n; i++)
        {
            for (var k = 0; k < 3; k++)
            {
                var (a, b) = (t[(3 * i) + k], t[(3 * i) + ((k + 1) % 3)]);
                var edge = a < b ? (a, b) : (b, a);
                if (first.TryGetValue(edge, out var other))
                {
                    parent[Find(i)] = Find(other);
                }
                else
                {
                    first[edge] = i;
                }
            }
        }

        var volume = new Dictionary<int, double>();
        for (var i = 0; i < n; i++)
        {
            var (a, b, c) = (3 * t[3 * i], 3 * t[(3 * i) + 1], 3 * t[(3 * i) + 2]);
            var v = ((p[a] * ((p[b + 1] * p[c + 2]) - (p[b + 2] * p[c + 1]))) - (p[a + 1] * ((p[b] * p[c + 2]) - (p[b + 2] * p[c]))) + (p[a + 2] * ((p[b] * p[c + 1]) - (p[b + 1] * p[c])))) / 6;
            var root = Find(i);
            volume[root] = volume.GetValueOrDefault(root) + v;
        }

        return volume.Values.Count(v => v < 0);
    }

    /// <summary>The most work the crossing check does (<see cref="MeshCheck.MaxCrossingWork"/>).</summary>
    public const long MaxCrossingWork = MeshCheck.MaxCrossingWork;
}
