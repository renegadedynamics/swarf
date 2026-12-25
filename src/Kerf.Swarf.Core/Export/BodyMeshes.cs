using Kerf.Measurement;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Kerf.Geometry;

namespace Kerf.Swarf.Core.Export;

/// <summary>
/// One body to be written to a mesh file: a solid, and the name a slicer lists it by, where it has an honest one (null
/// where it has none, and a lone unnamed body is then left for the slicer to name after the file).
/// </summary>
public sealed record ExportBody(string? Name, Shape Solid)
{
    /// <summary>The colour a glTF gives it, from the view's palette by its place in the list of bodies; null for the format's own.</summary>
    public Kerf.Color? Colour { get; init; }
}

/// <summary>
/// One imported mesh (an STL's or a 3MF's body, D19) to be written beside the solids: its own triangles as they are, never
/// meshed again or read as a solid, with the name a slicer lists it by and its health, so what isn't sound about it is
/// said with the file. STEP can't hold one, so it is left out of a STEP, said. <paramref name="Name"/> is null for a lone
/// mesh with no name of its own, which a slicer names after the file, as a lone solid; <paramref name="Before"/> how many
/// of the target's bodies come before it, so a file lists its objects in the list's order.
/// </summary>
public sealed record ExportMesh(string? Name, Imports.Triangles Mesh, Imports.MeshHealth Health, int Before = 0)
{
    /// <summary>The mesh it is of, whole (a 3MF's bodies are each an ExportMesh of one mesh), so a STEP can write the
    /// solid it bounds (C28); null where it isn't known.</summary>
    public Values.MeshValue? Source { get; init; }

    /// <summary>One for each time the mesh is shown, its bodies' alike: a mesh shown twice is written twice, as a solid is.</summary>
    public object? Showing { get; init; }

    /// <summary>Its node as a maker reads it, to name the mesh where it can't be written; null where unnamed.</summary>
    public string? Label { get; init; }

    /// <summary>The colour a glTF gives it, as <see cref="ExportBody.Colour"/>.</summary>
    public Kerf.Color? Colour { get; init; }
}

/// <summary>
/// A body's mesh, welded so that triangles meeting at an edge share its two points, and checked: a body's mesh must be
/// closed (every edge between exactly two triangles, running opposite ways in each) and face outwards (enclose a positive
/// volume), or a slicer may print something other than the model.
/// </summary>
/// <param name="Name">The body's name, as given.</param>
/// <param name="Positions">Each point's x, y and z, in millimetres, as single-precision numbers, which is what STL and
/// 3MF readers keep.</param>
/// <param name="Triangles">Three indices into the points for each triangle, counter-clockwise seen from outside.</param>
/// <param name="OpenEdges">Edges with a triangle on one side only, or on more than two: zero for a closed mesh.</param>
/// <param name="Volume">The volume the triangles enclose, in cubic millimetres; negative where they face inwards.</param>
public sealed record BodyMesh(string? Name, float[] Positions, int[] Triangles, int OpenEdges, double Volume)
{
    /// <summary>How many triangles.</summary>
    public int TriangleCount => Triangles.Length / 3;

    /// <summary>Kerf's mesh the points and triangles are read from, which Kerf's writers write (null for a mesh made by
    /// hand, as a test makes one).</summary>
    public Kerf.Meshing.ShapeMesh? Source { get; init; }

    /// <summary>Whether it is an imported mesh's triangles, written as imported, not a solid meshed to the tolerance.</summary>
    public bool Imported { get; init; }

    /// <summary>The colour a glTF gives it (<see cref="ExportBody.Colour"/>).</summary>
    public Kerf.Color? Colour { get; init; }

    /// <summary>The solid it is the mesh of, which a glTF is written from, so its points have the surfaces' own normals; null
    /// for an imported mesh.</summary>
    public Shape? Solid { get; init; }

    /// <summary>The codes of what Kerf warned of in meshing it, each said already.</summary>
    public IReadOnlyList<Kerf.DiagnosticCode> Warned { get; init; } = [];
}

/// <summary>
/// Meshes bodies for STL and 3MF to a document's export settings (D18 of docs/format-4.md): the tolerance is a distance in
/// millimetres, the most a facet may stand off the true surface anywhere on the model, whatever the model's size, and the
/// angle the most two facets may turn from one to the next along a curve, which keeps a small hole round where the
/// tolerance alone would let it be a few flats. Each body is meshed by Kerf (<see cref="SolidMesh"/>), as drawn and placed
/// last, its faces sharing their edges' points, and checked here, as Kerf may leave a mesh open (Kerf #225) or stand off a face (Kerf #149, #178); Kerf's writers then write the meshes as they are
/// (<see cref="ShapeExport"/>), so what is checked is what is written. The 0.001 mm floor, the triangle bound and the
/// checks' words are Swarf's.
/// </summary>
public static class BodyMeshes
{
    /// <summary>
    /// The most triangles an export may make, all bodies together: Kerf's own limit for one mesh, which is about ten
    /// gigabytes while meshing. A model that would take more needs a coarser tolerance.
    /// </summary>
    public const long MaxTriangles = 10_000_000;

    /// <summary>
    /// Meshes one body. Throws <see cref="ShapeExportException"/> where Kerf can't mesh it, or the mesh would be past
    /// <see cref="MaxTriangles"/>; adds a warning to <paramref name="notices"/> for each thing that is so of the mesh
    /// and would otherwise go unsaid.
    /// </summary>
    public static BodyMesh Mesh(ExportBody body, string called, ExportSettings settings, List<Notice> notices, IProgress<double>? progress = null,
                                CancellationToken cancellationToken = default)
    {
        if (!(settings.Millimetres >= ExportSettings.Finest))
        {
            throw new ShapeExportException(InWords.Fixed($"A tolerance of {Tolerance(settings)} is finer than Swarf meshes to ({InWords.RoundedUp(InWords.Fixed("0.001 mm"))}): it would take minutes and millions of triangles for nothing a printer can show."),
                                           "swarf.export-too-fine")
            {
                Try = InWords.Fixed("Choose a tolerance of 0.001 mm or more in the document's settings; 0.01 mm is finer than any printer shows."),
            };
        }

        var options = new Kerf.Meshing.MeshOptions
        {
            LinearDeflection = settings.Millimetres,
            AngularDeflection = Angle.FromRadians(settings.Degrees * Math.PI / 180),
            IsRelative = false,
            Parallel = true,
            MaxTriangles = MaxTriangles,
        };
        // Kerf meshes it as drawn and places it last (SolidMesh): a part turned and moved is its as-drawn mesh, moved.
        var taken = SolidMesh.Of(body.Solid, options, progress: progress, cancellationToken: cancellationToken);
        var meshed = taken.Result;
        if (!meshed.TryGetValue(out var mesh))
        {
            var tooLarge = meshed.Diagnostics.Any(d => d.IsError && d.Code == MeshDiagnostics.TooLarge);
            throw tooLarge
                ? new ShapeExportException(
                      $"{called} would take more than {MaxTriangles:N0} triangles at a tolerance of {Tolerance(settings)}.",
                      "swarf.export-too-fine")
                {
                    Try = InWords.Fixed("Choose a coarser export tolerance in the document's settings (select nothing, then Export tolerance): 0.05 mm is fine for a large print."),
                }
                : new ShapeExportException($"Kerf couldn't mesh {called}.", "swarf.export-not-meshed")
                {
                    Detail = string.Join(" ", meshed.Diagnostics.Where(d => d.IsError).Select(d => d.Message)),
                };
        }

        // Kerf's own warnings of the mesh, every one, each said (SolidMesh.Said).
        notices.AddRange(taken.Said(called, Tolerance(settings)));

        var welded = new BodyMesh(body.Name, mesh.Positions, mesh.Triangles, OpenEdges(mesh.Triangles), Volume(mesh.Positions, mesh.Triangles))
        {
            Source = mesh.Source, Colour = body.Colour, Solid = body.Solid, Warned = [.. taken.Warnings.Select(w => w.Code)],
        };
        Check(welded, body.Solid, called, settings, notices);
        return welded;
    }

    /// <summary>
    /// An imported mesh's triangles as Kerf's mesh, for Kerf's writers: Kerf's face of them (MeshImport.FaceOf, placed as
    /// the export places it), meshed by Kerf, which keeps a face's own triangles where it has no surface to mesh, so its
    /// triangles are the imported ones, in their order, to single precision. Throws <see cref="ShapeExportException"/>
    /// where Kerf can't, or where what Kerf gives isn't the imported triangles: never written as if it were.
    /// </summary>
    public static BodyMesh Imported(ExportMesh mesh, Shape face, string called, ExportSettings settings, List<Notice> notices, CancellationToken cancellationToken = default)
    {
        var options = new Kerf.Meshing.MeshOptions
        {
            LinearDeflection = Math.Max(settings.Millimetres, ExportSettings.Finest),
            AngularDeflection = Angle.FromRadians(settings.Degrees * Math.PI / 180),
            IsRelative = false,
            MaxTriangles = MaxTriangles,
        };
        var taken = SolidMesh.Of(face, options, cancellationToken: cancellationToken);
        var meshed = taken.Result;
        notices.AddRange(taken.Said(called, Tolerance(settings)));
        if (!meshed.TryGetValue(out var made))
        {
            throw new ShapeExportException($"Kerf couldn't take {called}'s triangles to write them.", "swarf.export-not-meshed")
            {
                Detail = string.Join(" ", meshed.Diagnostics.Where(d => d.IsError).Select(d => d.Message)),
            };
        }

        // As many triangles as were imported, less those of no area (Kerf's STL reader passes over a triangle with two
        // corners at one point): anything else isn't the imported mesh.
        var imported = mesh.Mesh.Corners.Length / 3;
        if (made.TriangleCount > imported || made.TriangleCount < imported - mesh.Health.Degenerate)
        {
            throw new ShapeExportException($"Kerf gave {made.TriangleCount:N0} triangles for {called}, which has {imported:N0}, so it isn't written as if it were the mesh imported.",
                                           "swarf.export-not-meshed");
        }

        return new BodyMesh(mesh.Name, made.Positions, made.Triangles, OpenEdges(made.Triangles), Volume(made.Positions, made.Triangles))
        {
            Source = made.Source, Imported = true, Colour = mesh.Colour,
        };
    }

    /// <summary>
    /// The most two facets of an imported mesh may turn from one to the next, in degrees, and still be taken as one curved
    /// surface where a glTF is shaded (C27). A mesh has no faces to say so. 30 is the angle Blender's
    /// shading long began at, and coarser than a curve is usually meshed.
    /// </summary>
    public const double SmoothUpTo = 30;

    /// <summary>
    /// An imported mesh for a glTF: the same triangles in the same order, each point given once for each run of facets round
    /// it that turn by no more than <see cref="SmoothUpTo"/> across the edges between them, so Kerf, which averages a point's
    /// facets for its normal, shades a curve smooth and an edge sharp. An edge of other than two triangles running opposite
    /// ways (a hole's rim, a facet turned over) is sharp, and a triangle of no area, which faces no way, has points of its own.
    /// </summary>
    internal static Kerf.Meshing.TriangleMesh Shaded(Kerf.Meshing.TriangleMesh mesh, CancellationToken cancellationToken = default)
    {
        var p = mesh.PointPositions.Span;
        var t = mesh.Triangles.Span;

        // The points one where their numbers are, as an imported mesh may list each facet's own.
        var numbers = new Dictionary<(double, double, double), int>();
        var at = new int[t.Length];
        for (var c = 0; c < t.Length; c++)
        {
            var key = (p[3 * t[c]], p[(3 * t[c]) + 1], p[(3 * t[c]) + 2]);
            if (!numbers.TryGetValue(key, out var number))
            {
                numbers[key] = number = numbers.Count;
            }

            at[c] = number;
        }

        var normals = new (double X, double Y, double Z)[t.Length / 3];
        var edges = new Dictionary<(int, int), int>(); // each edge as its triangle runs along it: the corner it starts at, -1 where two do
        for (var i = 0; i < normals.Length; i++)
        {
            if (i % 65_536 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var (a, b, c) = (3 * t[3 * i], 3 * t[(3 * i) + 1], 3 * t[(3 * i) + 2]);
            var (ux, uy, uz) = (p[b] - p[a], p[b + 1] - p[a + 1], p[b + 2] - p[a + 2]);
            var (vx, vy, vz) = (p[c] - p[a], p[c + 1] - p[a + 1], p[c + 2] - p[a + 2]);
            var (x, y, z) = ((uy * vz) - (uz * vy), (uz * vx) - (ux * vz), (ux * vy) - (uy * vx));
            var length = Math.Sqrt((x * x) + (y * y) + (z * z));
            normals[i] = length > 0 ? (x / length, y / length, z / length) : default;
            for (var k = 0; length > 0 && k < 3; k++)
            {
                var edge = (at[(3 * i) + k], at[(3 * i) + ((k + 1) % 3)]);
                edges[edge] = edges.ContainsKey(edge) ? -1 : (3 * i) + k;
            }
        }

        // The corners that are one point, joined across each smooth edge.
        var joined = new int[t.Length];
        for (var c = 0; c < joined.Length; c++)
        {
            joined[c] = c;
        }

        int Root(int c)
        {
            while (joined[c] != c)
            {
                c = joined[c] = joined[joined[c]];
            }

            return c;
        }

        static int Next(int corner) => corner % 3 == 2 ? corner - 2 : corner + 1;
        var least = Math.Cos(SmoothUpTo * Math.PI / 180) - 1e-6; // a turn of just the angle is within it, whatever the rounding
        foreach (var ((from, to), one) in edges)
        {
            if (from > to || one < 0 || !edges.TryGetValue((to, from), out var other) || other < 0)
            {
                continue;
            }

            var (n, m) = (normals[one / 3], normals[other / 3]);
            if ((n.X * m.X) + (n.Y * m.Y) + (n.Z * m.Z) >= least)
            {
                joined[Root(one)] = Root(Next(other));
                joined[Root(Next(one))] = Root(other);
            }
        }

        var places = new Dictionary<int, int>();
        var positions = new List<double>(t.Length * 3);
        var corners = new int[t.Length];
        for (var c = 0; c < t.Length; c++)
        {
            var root = Root(c);
            if (!places.TryGetValue(root, out var place))
            {
                places[root] = place = places.Count;
                positions.AddRange([p[3 * t[c]], p[(3 * t[c]) + 1], p[(3 * t[c]) + 2]]);
            }

            corners[c] = place;
        }

        return new Kerf.Meshing.TriangleMesh(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(positions), corners);
    }

    /// <summary>The name of the value Kerf's <c>meshing.deflection-exceeded</c> carries for the bound on the furthest face's mesh.</summary>
    internal const string Bound = "largest";

    /// <summary>The name of the value it carries for that face's furthest point measured.</summary>
    internal const string Measured = "measured";

    /// <summary>
    /// The name of the value Kerf carries (from 0.10.0-offline.8, its decision 11301) saying that face is proven past the
    /// tolerance: 1 where a point of its mesh is proven further off than the tolerance, 0 where only the bound couldn't
    /// confirm it within. A warning without it (Kerf before offline.8) is never said to be further on its figures.
    /// </summary>
    internal const string Proven = "proven";

    /// <summary>
    /// Kerf's warning of faces further from their surfaces than the tolerance, in Swarf's words, read from the numbers it
    /// carries by name, never its sentence. From Kerf's measure that bounds every face's mesh (after 0.10.0-offline.5, its
    /// decisions 10209 and 10210) it comes two ways: a face is further, on a point proven so, or may be, where only the bound
    /// on its mesh is past the tolerance and Kerf couldn't confirm it within. Kerf words the two apart but carries the
    /// figures alike (<c>largest</c> the bound, <c>measured</c> the furthest point), and a point measured past the tolerance
    /// isn't always proven so (one measured only from its foot isn't), so "is further" is said only where Kerf says it is
    /// proven (<see cref="Proven"/>), and otherwise the cautious form. A warning with no figures (offline.5's) is said as
    /// before. A figure is cut to four significant figures the safe way: what is at least so, down; a bound, up.
    /// </summary>
    internal static string OffTolerance(Kerf.Diagnostic d, string called, ExportSettings settings) => OffTolerance(d, called, Tolerance(settings));

    /// <summary>The same for a mesh made to <paramref name="tolerance"/> (said, as "0.01 mm"), not an export's: the print
    /// checks' and the fit check's meshes, which measure on it.</summary>
    public static string OffTolerance(Kerf.Diagnostic d, string called, string tolerance) =>
        OffTolerance(name => d.Values.Where(v => v.Name == name).Select(v => (double?)v.Value).FirstOrDefault(), called, tolerance);

    /// <summary>The same from the warning's values by name, where only they are kept (a node's notice, said by
    /// <see cref="Values.Explain"/>).</summary>
    public static string OffTolerance(Func<string, double?> value, string called, string tolerance)
    {
        if (value(Bound) is not { } bound || !double.IsFinite(bound))
        {
            return $"Some of {called}'s faces are meshed further off the true surface than the tolerance of {tolerance}.";
        }

        var measured = value(Measured) is { } m && double.IsFinite(m) && m > 0 ? m : (double?)null;
        if (value(Proven) is > 0.5 && measured is { } past)
        {
            return $"Some of {called}'s faces are meshed further off the true surface than the tolerance of {tolerance}: " +
                   $"a point of the mesh is at least {Figure(past, up: false)} off it, and Kerf bounds it at about {Figure(Math.Max(bound, past), up: true)}.";
        }

        // Kerf's `largest` is its bound on the mesh, proved on most surfaces but sampled from curvature on some (an offset
        // surface), so it is said as "about", never as a most no point passes (a value asked of Kerf, request 54).
        return $"Some of {called}'s faces may be meshed further off the true surface than the tolerance of {tolerance}: Kerf couldn't confirm they're within it. " +
               (measured is { } furthest ? $"The furthest point of the mesh it measured is {Figure(furthest, up: false)} off it, and Kerf" : "Kerf") +
               $" bounds the mesh at about {Figure(bound, up: true)}.";
    }

    /// <summary>A distance in millimetres to four significant figures, rounded the way that keeps what is said true: what
    /// is at least so, down; a bound, up.</summary>
    internal static string Figure(double x, bool up)
    {
        if (!(x > 0))
        {
            return InWords.Fixed("0 mm");
        }

        var places = Math.Clamp(3 - (int)Math.Floor(Math.Log10(x)), 0, 15);
        // Checks' rule for a bound: strict but for the double's own last units, so no slack carries it across.
        var cut = Operations.Checks.Rounded(x, places, up);
        return InWords.Figure(x, cut.ToString("0." + new string('#', Math.Max(1, places)), System.Globalization.CultureInfo.InvariantCulture), places, up) + " mm";
    }

    /// <summary>The most exact distances an STL's check of meeting bodies asks Kerf for, so a model of many bodies close
    /// together can't make an export run on: past it, the pairs left are said as not checked.</summary>
    public const int MostMeetingDistances = 200;

    /// <summary>A distance at most this, in millimetres, is nought: the bodies meet (as Check fit counts it).</summary>
    private const double Meeting = Operations.Checks.AtTheLine;

    /// <summary>
    /// The bodies of an STL that meet one another: an STL holds every body's triangles in one list, with no word of which
    /// body each is, so two bodies that share an edge give an edge of four triangles, and two that touch face to face, a
    /// surface lying on itself, which a slicer reads as one mesh that isn't manifold and some mishandle. A 3MF keeps each
    /// body an object of its own, so this is said only of an STL. The meshes are compared where their boxes overlap, point
    /// for point as the file holds them (single precision), which is what a slicer joins; where they share no point, Kerf's
    /// exact distance between the solids says whether they meet (touching where the meshes don't line up, or overlapping).
    /// An imported mesh is compared by its points alone. Empty where no two meet and every pair was checked. The edges
    /// counted are those both bodies' meshes have, each closed (or refused or said before this), so four triangles each.
    /// </summary>
    /// <param name="meshes">The meshes, in the file's order.</param>
    /// <param name="names">Each mesh's name as a message says it.</param>
    /// <param name="solids">Each mesh's solid, or null for an imported mesh.</param>
    internal static List<Notice> Meetings(IReadOnlyList<BodyMesh> meshes, IReadOnlyList<string> names, IReadOnlyList<Shape?> solids, ExportSettings settings,
                                          CancellationToken cancellationToken = default)
    {
        var said = new List<Notice>();
        if (meshes.Count < 2)
        {
            return said;
        }

        // Each mesh's box, widened by the tolerance (the solid can lie that far outside its mesh) and a hair.
        var pad = (float)(settings.Millimetres + Meeting);
        var boxes = meshes.Select(m => Box(m.Positions, pad)).ToList();
        var met = new List<(int A, int B, int Edges)>();
        var (notChecked, notMeasured, distances) = (0, 0, 0);
        var notProved = new List<(int A, int B, Operations.Checks.Apart Apart)>();
        for (var i = 0; i < meshes.Count; i++)
        {
            for (var j = i + 1; j < meshes.Count; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (lo, hi) = (Vector(Math.Max, boxes[i].Lo, boxes[j].Lo), Vector(Math.Min, boxes[i].Hi, boxes[j].Hi));
                if (lo.X > hi.X || lo.Y > hi.Y || lo.Z > hi.Z)
                {
                    continue;
                }

                var (points, edges) = Shared(meshes[i], meshes[j], lo, hi);
                if (points > 0)
                {
                    met.Add((i, j, edges));
                    continue;
                }

                if (solids[i] is not { } a || solids[j] is not { } b)
                {
                    continue;
                }

                if (distances >= MostMeetingDistances)
                {
                    notChecked++;
                    continue;
                }

                distances++;
                // Whether they meet as Kerf proves it (Kerf 0.10.0-offline.7): a figure within touching does, one whose least
                // is further off doesn't, and one between, which Kerf couldn't prove either way, is said as not checked.
                // Kerf's other warnings on the distance are said with the export's, each once.
                var taken = Operations.Distances.Between(a, b, new DistanceOptions { Parallel = true }, cancellationToken);
                foreach (var n in taken.Said.Where(n => !said.Any(o => o.Code == n.Code && o.Message == n.Message)))
                {
                    said.Add(n);
                }

                if (taken.Apart is not { } apart)
                {
                    notMeasured++;
                }
                // Measured through an approximation Kerf kept past its tolerance, even a figure within touching is of
                // shapes Kerf moved, so whether they meet isn't settled either way.
                else if (apart.Approximated || !apart.Settles(Meeting))
                {
                    notProved.Add((i, j, apart));
                }
                else if (apart.Within(Meeting, () => false))
                {
                    met.Add((i, j, 0));
                }
            }
        }

        if (met.Count > 0)
        {
            var listed = met.Take(3).Select(p => $"{names[p.A]} and {names[p.B]}").ToList();
            var who = met.Count == 1
                ? Capital(listed[0])
                : $"Some bodies ({string.Join("; ", listed)}{(met.Count > 3 ? $"; and {met.Count - 3} more {(met.Count == 4 ? "pair" : "pairs")}" : "")})";
            var edges = met.Sum(p => p.Edges);
            said.Add(new Notice("swarf.export-stl-bodies-meet",
                                $"{who} meet (touch or overlap): an STL holds every body's triangles in one list, so a slicer reads them as one mesh, which touches or runs into itself " +
                                $"where they meet{(edges > 0 ? $" ({edges} {(edges == 1 ? "edge is" : "edges are")} each shared by four triangles, two of each body)" : "")}. " +
                                "That isn't a sound mesh, and some slicers mishandle it.")
            {
                Try = "Export as 3MF instead, which writes each body as an object of its own; or join the bodies (Join) so they're one solid; " +
                      "or move them apart if they're meant to be separate parts.",
            });
        }

        if (notChecked + notMeasured + notProved.Count > 0)
        {
            var why = new List<string>(3);
            if (notMeasured > 0)
            {
                why.Add($"Kerf couldn't measure the distance between {(notMeasured == 1 ? "one pair" : $"{notMeasured} pairs")}");
            }

            // Each pair Kerf couldn't settle, by name, with what Kerf found and the least it proved, up to three.
            if (notProved.Count > 0)
            {
                static string Of(Operations.Checks.Apart a) =>
                    $"found {a.About}{Operations.Checks.Fine(a.Found)} mm apart, {(a.Least <= Meeting ? "and may touch" : $"and at least {Operations.Checks.AtLeast(a.Least)} mm")}";
                var named = string.Join("; ", notProved.Take(3).Select(p => $"{names[p.A]} and {names[p.B]}, {Of(p.Apart)}")) +
                            (notProved.Count > 3 ? $"; and {notProved.Count - 3} more" : "");
                why.Add($"Kerf couldn't prove whether {(notProved.Count == 1 ? "one pair touches" : $"{notProved.Count} pairs touch")} ({named})");
            }

            if (notChecked > 0)
            {
                why.Add($"{(notChecked == 1 ? "one pair was" : $"{notChecked} pairs were")} past the {MostMeetingDistances} pairs Swarf measures an export");
            }

            said.Add(new Notice("swarf.export-stl-meeting-unchecked",
                                $"Whether every pair of bodies close together meets wasn't checked: {string.Join(", and ", why)}. " +
                                "In an STL, bodies that meet make one surface that touches itself, which some slicers mishandle.")
            {
                Try = "Export as 3MF, which writes each body as an object of its own, or look at the file in the slicer before printing.",
            });
        }

        return said;
    }

    // How many points the two meshes have in common within the box, as the file holds them, and how many edges.
    private static (int Points, int Edges) Shared(BodyMesh a, BodyMesh b, System.Numerics.Vector3 lo, System.Numerics.Vector3 hi)
    {
        bool Inside(float[] p, int k) => p[3 * k] >= lo.X && p[3 * k] <= hi.X && p[3 * k + 1] >= lo.Y && p[3 * k + 1] <= hi.Y && p[3 * k + 2] >= lo.Z && p[3 * k + 2] <= hi.Z;
        static (float, float, float) At(float[] p, int k) => (p[3 * k], p[3 * k + 1], p[3 * k + 2]);
        static ((float, float, float), (float, float, float)) Edge((float, float, float) u, (float, float, float) v) =>
            u.CompareTo(v) <= 0 ? (u, v) : (v, u);

        var points = new HashSet<(float, float, float)>();
        var edges = new HashSet<((float, float, float), (float, float, float))>();
        for (var t = 0; t < a.Triangles.Length; t += 3)
        {
            for (var k = 0; k < 3; k++)
            {
                int u = a.Triangles[t + k], v = a.Triangles[t + (k + 1) % 3];
                if (Inside(a.Positions, u))
                {
                    points.Add(At(a.Positions, u));
                    if (Inside(a.Positions, v))
                    {
                        edges.Add(Edge(At(a.Positions, u), At(a.Positions, v)));
                    }
                }
            }
        }

        if (points.Count == 0)
        {
            return (0, 0);
        }

        var sharedPoints = new HashSet<(float, float, float)>();
        var sharedEdges = new HashSet<((float, float, float), (float, float, float))>();
        for (var t = 0; t < b.Triangles.Length; t += 3)
        {
            for (var k = 0; k < 3; k++)
            {
                var (u, v) = (At(b.Positions, b.Triangles[t + k]), At(b.Positions, b.Triangles[t + (k + 1) % 3]));
                if (points.Contains(u))
                {
                    sharedPoints.Add(u);
                    var e = Edge(u, v);
                    if (edges.Contains(e))
                    {
                        sharedEdges.Add(e);
                    }
                }
            }
        }

        return (sharedPoints.Count, sharedEdges.Count);
    }

    private static (System.Numerics.Vector3 Lo, System.Numerics.Vector3 Hi) Box(float[] p, float pad)
    {
        var (lo, hi) = (new System.Numerics.Vector3(float.MaxValue), new System.Numerics.Vector3(float.MinValue));
        for (var k = 0; k + 2 < p.Length; k += 3)
        {
            var v = new System.Numerics.Vector3(p[k], p[k + 1], p[k + 2]);
            (lo, hi) = (System.Numerics.Vector3.Min(lo, v), System.Numerics.Vector3.Max(hi, v));
        }

        return (lo - new System.Numerics.Vector3(pad), hi + new System.Numerics.Vector3(pad));
    }

    private static System.Numerics.Vector3 Vector(Func<float, float, float> pick, System.Numerics.Vector3 a, System.Numerics.Vector3 b) =>
        new(pick(a.X, b.X), pick(a.Y, b.Y), pick(a.Z, b.Z));

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>A tolerance as a maker reads it: <c>0.01 mm</c>.</summary>
    public static string Tolerance(ExportSettings settings) => $"{InWords.Figure(settings.Millimetres, NumberValue.Format(settings.Millimetres), 4)} mm";

    /// <summary>How many edges aren't between exactly two triangles running opposite ways along them.</summary>
    internal static int OpenEdges(int[] triangles)
    {
        var directed = new Dictionary<(int, int), int>();
        for (var t = 0; t < triangles.Length; t += 3)
        {
            for (var k = 0; k < 3; k++)
            {
                var edge = (triangles[t + k], triangles[t + (k + 1) % 3]);
                directed[edge] = directed.GetValueOrDefault(edge) + 1;
            }
        }

        var open = 0;
        foreach (var ((a, b), count) in directed)
        {
            if (count != 1 || directed.GetValueOrDefault((b, a)) != 1)
            {
                open++;
            }
        }

        return open;
    }

    /// <summary>The volume triangles enclose, by the divergence theorem, in double precision.</summary>
    internal static double Volume(float[] p, int[] triangles)
    {
        double volume = 0;
        for (var t = 0; t < triangles.Length; t += 3)
        {
            int a = 3 * triangles[t], b = 3 * triangles[t + 1], c = 3 * triangles[t + 2];
            double ax = p[a], ay = p[a + 1], az = p[a + 2], bx = p[b], by = p[b + 1], bz = p[b + 2], cx = p[c], cy = p[c + 1], cz = p[c + 2];
            volume += ax * (by * cz - bz * cy) - ay * (bx * cz - bz * cx) + az * (bx * cy - by * cx);
        }

        return volume / 6;
    }

    /// <summary>
    /// The mesh's own checks. Inside out is an error: a solid can't give one, and a slicer would print its inside. Open
    /// is a warning: the file is written, as a slicer can often mend a small gap, but it is said. A mesh whose volume is
    /// further from the solid's than the tolerance allows (no facet more than the tolerance off the surface keeps the
    /// difference within the tolerance times the surface's area) is said too, as somewhere the tolerance wasn't kept.
    /// </summary>
    internal static void Check(BodyMesh mesh, Shape solid, string called, ExportSettings settings, List<Notice> notices)
    {
        if (mesh.TriangleCount == 0)
        {
            throw new ShapeExportException($"{called} gave no triangles to write.", "swarf.export-not-meshed");
        }

        // The solid's volume as Swarf shows it (Volumes): Kerf's usual figure can be quietly off on offset faces.
        var held = Operations.Volumes.OfShape(solid);
        var exact = held.Value;
        // What Kerf warned in measuring the volume the mesh is checked against, said with the file, by the body's name.
        notices.AddRange(KerfWarnings.Said(held.Warnings, "measure", $"{called}'s volume", already: notices));
        if (mesh.Volume < 0 && exact > 0)
        {
            throw new ShapeExportException($"{called}'s mesh is inside out: its triangles face inwards, so a slicer would print its inside.",
                                           Values.FaultCodes.MeshInverted)
            {
                Try = "This is a fault in Swarf or Kerf, not in your model: please report it with the file.",
            };
        }

        if (mesh.OpenEdges > 0)
        {
            notices.Add(new Notice("swarf.mesh-open",
                                   $"{called}'s mesh isn't closed: {mesh.OpenEdges} {(mesh.OpenEdges == 1 ? "edge has" : "edges have")} a triangle on one side only, or on more than two.")
            {
                Try = "Most slicers mend a small gap as they load the file; look at it there before printing. A solid touching itself along an edge gives this.",
            });
        }

        // Only the allowance of the check below: an area Kerf couldn't confirm is a coarser figure, its words among the
        // export's warnings (Volumes.AreaOf), not a refusal of the whole export.
        var area = Operations.Volumes.AreaOf(new Part(solid)).Value;
        if (exact > 0 && double.IsFinite(area) && Math.Abs(Math.Abs(mesh.Volume) - exact) > 1.25 * settings.Millimetres * area + 1e-9 * exact)
        {
            notices.Add(new Notice("swarf.mesh-off-tolerance",
                                   $"{called}'s mesh encloses {InWords.Figure(Math.Abs(mesh.Volume), NumberValue.Format(Math.Abs(mesh.Volume)), 4)} mm³ where the solid holds {held.Said($"{InWords.Figure(exact, NumberValue.Format(exact), 4)} mm³")}: " +
                                   $"more than a tolerance of {Tolerance(settings)} accounts for, so somewhere the mesh is further off the true surface.")
            {
                Try = "Look at the file in the slicer before printing; a finer tolerance may keep closer.",
            });
        }

        // A single-precision number keeps about seven figures: far from the origin it can't hold a finer step than this.
        var largest = 0f;
        foreach (var v in mesh.Positions)
        {
            largest = Math.Max(largest, Math.Abs(v));
        }

        var step = MathF.BitIncrement(largest) - largest;
        if (settings.Millimetres < 4 * step)
        {
            notices.Add(new Notice("swarf.export-tolerance-unkept",
                                   $"A tolerance of {Tolerance(settings)} is finer than STL, 3MF and glTF can hold this far from the origin (steps of about {InWords.Figure(step, NumberValue.Format(step), 4)} mm), " +
                                   $"so {called}'s points are rounded by more than the tolerance.")
            {
                Try = "Move the model nearer the origin, or choose a coarser tolerance.",
            });
        }
    }
}
