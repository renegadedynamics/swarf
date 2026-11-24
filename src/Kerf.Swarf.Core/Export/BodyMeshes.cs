using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Export;

/// <summary>
/// One body to be written to a mesh file: a solid, and the name a slicer lists it by, where it has an honest one (null
/// where it has none, and a lone unnamed body is then left for the slicer to name after the file).
/// </summary>
public sealed record ExportBody(string? Name, Shape Solid);

/// <summary>
/// One imported mesh (an STL's or a 3MF's body, D19) to be written beside the solids: its own triangles as they are, never
/// meshed again or read as a solid, with the name a slicer lists it by and its health, so what isn't sound about it is
/// said with the file. STEP can't hold one, so it is left out of a STEP, said. <paramref name="Name"/> is null for a lone
/// mesh with no name of its own, which a slicer names after the file, as a lone solid; <paramref name="Before"/> how many
/// of the target's bodies come before it, so a file lists its objects in the list's order.
/// </summary>
public sealed record ExportMesh(string? Name, Imports.Triangles Mesh, Imports.MeshHealth Health, int Before = 0);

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
}

/// <summary>
/// Meshes bodies for STL and 3MF to a document's export settings (D18 of docs/format-4.md): the tolerance is a distance in
/// millimetres, the most a facet may stand off the true surface anywhere on the model, whatever the model's size, and the
/// angle the most two facets may turn from one to the next along a curve, which keeps a small hole round where the
/// tolerance alone would let it be a few flats. Each body is meshed by Kerf (<see cref="SolidMesh"/>), as drawn and placed
/// last, its faces sharing their edges' points, and checked here; Kerf's writers then write the meshes as they are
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
            throw new ShapeExportException($"A tolerance of {Tolerance(settings)} is finer than Swarf meshes to (0.001 mm): it would take minutes and millions of triangles for nothing a printer can show.",
                                           "swarf.export-too-fine")
            {
                Try = "Choose a tolerance of 0.001 mm or more in the document's settings; 0.01 mm is finer than any printer shows.",
            };
        }

        var options = new Kerf.Meshing.MeshOptions
        {
            LinearDeflection = settings.Millimetres,
            AngularDeflection = settings.Degrees * Math.PI / 180,
            Relative = false,
            Parallel = true,
            MaxTriangles = MaxTriangles,
        };
        // Kerf meshes it as drawn and places it last (SolidMesh): a part turned and moved is its as-drawn mesh, moved.
        var meshed = SolidMesh.Of(body.Solid, options, progress: progress, cancellationToken: cancellationToken);
        if (!meshed.TryGetValue(out var mesh))
        {
            var tooLarge = meshed.Diagnostics.Any(d => d.IsError && d.Code == Mesher.TooLarge);
            throw tooLarge
                ? new ShapeExportException(
                      $"{called} would take more than {MaxTriangles:N0} triangles at a tolerance of {Tolerance(settings)}.",
                      "swarf.export-too-fine")
                {
                    Try = "Choose a coarser export tolerance in the document's settings (select nothing, then Export tolerance): 0.05 mm is fine for a large print.",
                }
                : new ShapeExportException($"Kerf couldn't mesh {called}.", "swarf.export-not-meshed")
                {
                    Detail = string.Join(" ", meshed.Diagnostics.Where(d => d.IsError).Select(d => d.Message)),
                };
        }

        // Kerf's own warnings of the mesh (a face further off than the tolerance, edges whose points it couldn't share
        // between their faces, a face it couldn't mesh), each said.
        foreach (var d in meshed.Diagnostics.Where(d => !d.IsError))
        {
            var (code, said) = d.Code == Mesher.DeflectionExceeded
                ? ("swarf.mesh-off-tolerance", $"Some of {called}'s faces are meshed further off the true surface than the tolerance of {Tolerance(settings)}.")
                : d.Code == Mesher.PointsUnshared
                    ? ("swarf.mesh-points-unshared", $"Kerf couldn't share the points of some of {called}'s edges between the faces either side, so its mesh may be open there.")
                    : ("swarf.mesh-faces-left-out", $"Kerf couldn't mesh some of {called}'s faces, so the mesh has holes where they are.");
            notices.Add(new Notice(code, said)
            {
                Detail = d.Message,
                Try = "Look at the file in the slicer before printing; a slightly different tolerance may mesh it.",
            });
        }

        var welded = new BodyMesh(body.Name, mesh.Positions, mesh.Triangles, OpenEdges(mesh.Triangles), Volume(mesh.Positions, mesh.Triangles)) { Source = mesh.Source };
        Check(welded, body.Solid, called, settings, notices);
        return welded;
    }

    /// <summary>
    /// An imported mesh's triangles as Kerf's mesh, for Kerf's writers: Kerf's face of them (MeshImport.FaceOf, placed as
    /// the export places it), meshed by Kerf, which keeps a face's own triangles where it has no surface to mesh, so its
    /// triangles are the imported ones, in their order, to single precision. Throws <see cref="ShapeExportException"/>
    /// where Kerf can't, or where what Kerf gives isn't the imported triangles: never written as if it were.
    /// </summary>
    public static BodyMesh Imported(ExportMesh mesh, Shape face, string called, ExportSettings settings, CancellationToken cancellationToken = default)
    {
        var options = new Kerf.Meshing.MeshOptions
        {
            LinearDeflection = Math.Max(settings.Millimetres, ExportSettings.Finest),
            AngularDeflection = settings.Degrees * Math.PI / 180,
            Relative = false,
            MaxTriangles = MaxTriangles,
        };
        var meshed = SolidMesh.Of(face, options, cancellationToken: cancellationToken);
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
            Source = made.Source, Imported = true,
        };
    }

    /// <summary>A tolerance as a maker reads it: <c>0.01 mm</c>.</summary>
    public static string Tolerance(ExportSettings settings) => $"{NumberValue.Format(settings.Millimetres)} mm";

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

        var exact = solid.Volume;
        if (mesh.Volume < 0 && exact > 0)
        {
            throw new ShapeExportException($"{called}'s mesh is inside out: its triangles face inwards, so a slicer would print its inside.",
                                           "swarf.mesh-inverted")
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

        var area = solid.Area;
        if (exact > 0 && double.IsFinite(area) && Math.Abs(Math.Abs(mesh.Volume) - exact) > 1.25 * settings.Millimetres * area + 1e-9 * exact)
        {
            notices.Add(new Notice("swarf.mesh-off-tolerance",
                                   $"{called}'s mesh encloses {NumberValue.Format(Math.Abs(mesh.Volume))} mm³ where the solid holds {NumberValue.Format(exact)} mm³: " +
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
                                   $"A tolerance of {Tolerance(settings)} is finer than STL and 3MF can hold this far from the origin (steps of about {NumberValue.Format(step)} mm), " +
                                   $"so {called}'s points are rounded by more than the tolerance.")
            {
                Try = "Move the model nearer the origin, or choose a coarser tolerance.",
            });
        }
    }
}
