using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// A mesh taken as its solid, in the graph (C28 as the owner ruled on 4 December 2026): where a mesh is given to an input
/// that takes one as its solid (a Cut's tool, a Result's target, a pattern's shape), and by Mesh to solid. Kerf makes the
/// solid (<see cref="MeshSolids"/>, which says what it found in Swarf's words); this keeps it for the mesh, gives a 3MF's
/// bodies to Kerf each as its own, and names the solids by their bodies.
/// </summary>
public static class MeshTaken
{
    // Kerf's solids of a mesh, kept with its triangles: a mesh's triangles never change once made (a Move, a reload or Take
    // the new file makes new ones), so the same triangles always make the same solid, and a mesh read again from a changed
    // file can never be given the old one. A conversion stopped part way throws and keeps nothing.
    private static readonly ConditionalWeakTable<Triangles, Kept> Solids = new();

    private sealed record Kept(Result<ImmutableArray<MeshSolid>>? Made, Func<int, string?>? BodyOf, IReadOnlyList<string> Names);

    /// <summary>How many times Kerf was asked for a mesh's solid, for the tests that hold it is made once.</summary>
    public static int Made => s_made;

    private static int s_made;

    /// <summary>
    /// The mesh as a solid, said for what takes it: a <see cref="PartValue"/> (<see cref="PartValue.FromMesh"/>) with what
    /// Kerf warned of as its warnings; or the error that stops it, with its code. <paramref name="node"/> is the mesh's
    /// node as the maker reads it (null where none is known); <paramref name="op"/> what takes it ("Cut"), null for Mesh
    /// to solid itself.
    /// </summary>
    public static Value Of(MeshValue mesh, string? node, string? op)
    {
        var kept = KeptOf(mesh);
        var made = MeshSolids.Make(kept.Made, Who(mesh, node), op, kept.BodyOf);
        if (made.Findings.FirstOrDefault(f => f.Error) is { } error)
        {
            return new ErrorValue(error.Code, error.Words) { Try = error.Try, Detail = error.Detail is null ? null : ErrorValue.Words(error.Detail) };
        }

        var notices = made.Findings.Select(f => new Notice(f.Code, f.Words) { Try = f.Try, Detail = f.Detail is null ? null : ErrorValue.Words(f.Detail), Note = f.Note }).ToList();
        var part = made.Part!;
        return new PartValue(part)
        {
            Warnings = notices,
            FromMesh = true,
            BodyNames = kept.Names.Count == 0 ? [] : [.. part.Solids().Select(s => NameOf(s, mesh, kept.Names))],
        };
    }

    /// <summary>How a mesh is named to a maker: "the mesh bracket (bracket.stl)", or "the mesh (bracket.stl)".</summary>
    public static string Who(MeshValue mesh, string? node)
    {
        var file = mesh.File is { } f ? $" ({f})" : "";
        // An item of a list is named by its place, then as a mesh: "item 1 of \"pegs\" (numbered from 0), the mesh (peg.stl),".
        return node is null ? $"the mesh{file}" : node.StartsWith("item ", StringComparison.Ordinal) ? $"{node}, the mesh{file}," : $"the mesh {node}{file}";
    }

    // One gate a mesh, so two nodes taking one mesh at once (evaluated side by side) make its solid once: the second
    // waits for the first, and finds it kept; where the first was stopped, the second makes it.
    private static readonly ConditionalWeakTable<Triangles, object> Gates = new();

    private static Kept KeptOf(MeshValue mesh)
    {
        if (Solids.TryGetValue(mesh.Mesh, out var kept))
        {
            return kept;
        }

        lock (Gates.GetValue(mesh.Mesh, _ => new object()))
        {
            return Solids.TryGetValue(mesh.Mesh, out var made) ? made : Make(mesh);
        }
    }

    private static Kept Make(MeshValue mesh)
    {
        Kept kept;

        Kerf.Cancellation.Current.ThrowIfCancellationRequested();
        Interlocked.Increment(ref s_made);
        if (mesh.Bodies.Count == 0)
        {
            kept = new Kept(MeshSolids.Solids(mesh.Shape), null, []);
        }
        else
        {
            // A 3MF's bodies each a face of its own triangles, as read (doubles, never rounded through an STL), so each is an
            // object of its own to Kerf: bodies side by side are separate solids, and a body facing in is the cavity of the
            // body round it (Kerf's decisions 3807 to 3809). Kerf numbers the triangles of all of them together, in order.
            var faces = new List<Shape>();
            var starts = new List<int>();
            var count = 0;
            foreach (var body in mesh.Bodies)
            {
                var read = TriangleMesh.Make(body.Mesh.Positions, body.Mesh.Corners);
                if (!read.TryGetValue(out var triangles))
                {
                    // A body Kerf can't hold at all: said as the conversion's failure, with Kerf's code.
                    kept = new Kept(Result<ImmutableArray<MeshSolid>>.Failure([.. read.Diagnostics]), null, []);
                    Solids.AddOrUpdate(mesh.Mesh, kept);
                    return kept;
                }

                starts.Add(count);
                count += triangles.TriangleCount;
                faces.Add(triangles.ToFace());
            }

            var names = mesh.Bodies.Select(b => b.Name).ToList();
            string? BodyOf(int triangle)
            {
                var at = starts.FindLastIndex(s => s < triangle);
                return names.Count > 1 && at >= 0 ? names[at] : null;
            }

            kept = new Kept(MeshSolids.Solids(faces.Count == 1 ? faces[0] : Compound.Make(faces)), BodyOf, names);
        }

        Solids.AddOrUpdate(mesh.Mesh, kept);
        return kept;
    }

    // A 3MF solid's body: the one whose points hold the solid's outermost corner (a solid's corners are its mesh's points,
    // exactly, and its outermost corner is on its outer shell, never a cavity's). Where no body, or two, hold it, the solid
    // is left unnamed rather than named wrongly.
    private static string? NameOf(Shape solid, MeshValue mesh, IReadOnlyList<string> names)
    {
        var corners = solid.Vertices().Select(v => (v.X, v.Y, v.Z)).ToList();
        if (corners.Count == 0)
        {
            return null;
        }

        var outermost = corners.Aggregate((a, b) => a.X > b.X || a.X == b.X && (a.Y > b.Y || a.Y == b.Y && a.Z > b.Z) ? a : b);
        var holding = new List<string>();
        for (var b = 0; b < mesh.Bodies.Count; b++)
        {
            var p = mesh.Bodies[b].Mesh.Positions;
            for (var i = 0; i < p.Length; i += 3)
            {
                if (p[i] == outermost.X && p[i + 1] == outermost.Y && p[i + 2] == outermost.Z)
                {
                    holding.Add(names[b]);
                    break;
                }
            }
        }

        return holding.Count == 1 ? holding[0] : null;
    }
}
