using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// A mesh taken as its solid, in the graph (C28 as the owner ruled on 4 December 2026): where a mesh is given to an input
/// that takes one as its solid (a Cut's tool, a Result's target, a pattern's shape), by Mesh to solid and by a STEP file.
/// Kerf makes the solid (<see cref="MeshSolids"/>, which says what it found in Swarf's words); this keeps it for the mesh,
/// gives a 3MF's bodies to Kerf each as its own, and names the solids by their bodies.
/// </summary>
public static class MeshTaken
{
    // Kerf's solids of a mesh, and the part made of them, kept with its triangles: a mesh's triangles never change once
    // made (a Move, a reload or Take the new file makes new ones), so the same triangles always give the same part (the
    // same object, so whatever is worked out from it is found in the evaluator's cache again), and a mesh read again from a
    // changed file can never be given the old one. A conversion stopped part way throws and keeps nothing.
    private static readonly ConditionalWeakTable<Triangles, Kept> Solids = new();

    // One gate a mesh, so two nodes taking one mesh at once (evaluated side by side) make its solid once: the second
    // waits for the first, and finds it kept; where the first was stopped, the second makes it. The wait is stopped by the
    // waiting node's own cancellation (the token in force), so a node stopped while another makes the solid stops at once.
    private static readonly ConditionalWeakTable<Triangles, SemaphoreSlim> Gates = new();

    // How many times each mesh's solid was made, for the tests that hold it is made once (per mesh, so tests running side
    // by side don't count each other's).
    private static readonly ConditionalWeakTable<Triangles, StrongBox<int>> Counted = new();

    private sealed record Kept(Result<ImmutableArray<MeshSolid>>? Made, Gathered? Bodies, Part? Part);

    /// <summary>A 3MF's bodies given to Kerf: one face each, as one shape; where each body's triangles start in Kerf's
    /// numbering of them all; and what Kerf said of each body's triangles (those left out, or data it can't hold).</summary>
    internal sealed record Gathered(Shape? Shape, IReadOnlyList<int> Starts, IReadOnlyList<(string Name, IReadOnlyList<Diagnostic> Said)> Said);

    /// <summary>How many times the solid of these triangles has been made.</summary>
    public static int TimesMade(Triangles mesh) => Counted.TryGetValue(mesh, out var n) ? n.Value : 0;

    /// <summary>
    /// The mesh as a solid, said for what takes it: a <see cref="PartValue"/> (<see cref="PartValue.FromMesh"/>) with what
    /// Kerf warned of as its warnings; or the error that stops it, with its code. <paramref name="node"/> is the mesh's
    /// node as the maker reads it (null where none is known); <paramref name="op"/> what takes it ("Cut"), null for Mesh
    /// to solid itself.
    /// </summary>
    public static Value Of(MeshValue mesh, string? node, string? op)
    {
        var kept = KeptOf(mesh);
        var who = Who(mesh, node);
        var said = new List<MeshSolids.Said>();
        foreach (var (name, diagnostics) in kept.Bodies?.Said ?? [])
        {
            said.AddRange(MeshSolids.BodyWords(diagnostics, who, op, name));
        }

        var made = MeshSolids.Make(kept.Made, who, op, kept.Bodies is { } bodies && mesh.Bodies.Count > 1 ? t => mesh.Bodies[BodyAt(bodies.Starts, t)].Name : null, kept.Part);
        said.AddRange(made.Findings);
        if (said.FirstOrDefault(f => f.Error) is { } error)
        {
            return new ErrorValue(error.Code, error.Words) { Try = error.Try, Detail = error.Detail is null ? null : ErrorValue.Words(error.Detail) };
        }

        var part = made.Part!;
        return new PartValue(part)
        {
            Warnings = [.. said.Select(f => new Notice(f.Code, f.Words) { Try = f.Try, Detail = f.Detail is null ? null : ErrorValue.Words(f.Detail), Note = f.Note })],
            FromMesh = true,
            BodyNames = mesh.Bodies.Count == 0 ? [] : [.. part.Solids().Select(s => NameOf(s, mesh))],
        };
    }

    /// <summary>How a mesh is named to a maker: "the mesh bracket (bracket.stl)", or "the mesh (bracket.stl)".</summary>
    public static string Who(MeshValue mesh, string? node)
    {
        var file = mesh.File is { } f ? $" ({f})" : "";
        // An item of a list is named by its place, then as a mesh: "item 1 of \"pegs\" (numbered from 0), the mesh (peg.stl),".
        return node is null ? $"the mesh{file}" : node.StartsWith("item ", StringComparison.Ordinal) ? $"{node}, the mesh{file}," : $"the mesh {node}{file}";
    }

    /// <summary>The body (by its place) that Kerf's triangle <paramref name="triangle"/> (from 1, numbered across them all)
    /// is in, where each body's triangles start at <paramref name="starts"/> (from 0).</summary>
    internal static int BodyAt(IReadOnlyList<int> starts, int triangle)
    {
        var at = 0;
        for (var b = 0; b < starts.Count; b++)
        {
            // Triangle t (from 1) is the last body's whose first triangle, from 0, is less than t.
            if (starts[b] < triangle)
            {
                at = b;
            }
        }

        return at;
    }

    /// <summary>
    /// A 3MF's bodies as Kerf takes them, to make their solid and to measure them alike (C28): each body a face of its own
    /// triangles, as read (doubles, never rounded through an STL), so each is an object of its own to Kerf: bodies side by
    /// side are separate solids, and a body facing in is the cavity of the body round it (Kerf's decisions 3807 to 3809).
    /// Kerf numbers the triangles of all of them together, in order. Its shape is null where Kerf can't hold a body's data.
    /// </summary>
    internal static Gathered Gather(IReadOnlyList<MeshBody> bodies)
    {
        var faces = new List<Shape>();
        var starts = new List<int>();
        var said = new List<(string, IReadOnlyList<Diagnostic>)>();
        var count = 0;
        var whole = true;
        foreach (var body in bodies)
        {
            var (triangles, diagnostics) = MeshSolids.Body(body.Mesh.Positions, body.Mesh.Corners);
            if (diagnostics.Count > 0)
            {
                said.Add((body.Name, diagnostics));
            }

            if (triangles is null)
            {
                whole = false;
                continue;
            }

            starts.Add(count);
            count += triangles.TriangleCount;
            faces.Add(triangles.ToFace());
        }

        return new Gathered(!whole || faces.Count == 0 ? null : faces.Count == 1 ? faces[0] : Compound.Create(faces), starts, said);
    }

    private static Kept KeptOf(MeshValue mesh)
    {
        if (Solids.TryGetValue(mesh.Mesh, out var kept))
        {
            return kept;
        }

        var gate = Gates.GetValue(mesh.Mesh, _ => new SemaphoreSlim(1, 1));
        gate.Wait(Kerf.Cancellation.Current);
        try
        {
            return Solids.TryGetValue(mesh.Mesh, out var made) ? made : Make(mesh);
        }
        finally
        {
            gate.Release();
        }
    }

    private static Kept Make(MeshValue mesh)
    {
        Kerf.Cancellation.Current.ThrowIfCancellationRequested();
        Interlocked.Increment(ref Counted.GetValue(mesh.Mesh, _ => new StrongBox<int>()).Value);
        Kept kept;
        if (mesh.Bodies.Count == 0)
        {
            kept = Built(MeshSolids.Solids(mesh.Shape), null);
        }
        else
        {
            var bodies = Gather(mesh.Bodies);
            // A body Kerf can't hold is said by its words (MeshSolids.BodyWords), and nothing else is made of the mesh.
            kept = bodies.Shape is { } shape ? Built(MeshSolids.Solids(shape), bodies) : new Kept(null, bodies, null);
        }

        Solids.AddOrUpdate(mesh.Mesh, kept);
        return kept;
    }

    // Kerf's solids and the one part made of them, for every taker of this mesh.
    private static Kept Built(Result<ImmutableArray<MeshSolid>>? made, Gathered? bodies) =>
        new(made, bodies, MeshSolids.Make(made, "", null).Part);

    // A 3MF solid's body: the one whose points hold the solid's outermost corner (a solid's corners are its mesh's points,
    // exactly, and its outermost corner is on its outer shell, never a cavity's). Where no body, or two, hold it, the solid
    // is left unnamed rather than named wrongly.
    private static string? NameOf(Shape solid, MeshValue mesh)
    {
        var corners = solid.Vertices().Select(v => (v.X, v.Y, v.Z)).ToList();
        if (corners.Count == 0)
        {
            return null;
        }

        var outermost = corners.Aggregate((a, b) => a.X > b.X || a.X == b.X && (a.Y > b.Y || a.Y == b.Y && a.Z > b.Z) ? a : b);
        var holding = new List<string>();
        foreach (var body in mesh.Bodies)
        {
            var p = body.Mesh.Positions;
            for (var i = 0; i < p.Length; i += 3)
            {
                if (p[i] == outermost.X && p[i + 1] == outermost.Y && p[i + 2] == outermost.Z)
                {
                    holding.Add(body.Name);
                    break;
                }
            }
        }

        return holding.Count == 1 ? holding[0] : null;
    }
}
