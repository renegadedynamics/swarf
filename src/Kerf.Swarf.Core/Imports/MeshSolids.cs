// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever a mesh is taken as its solid: so the node and the exported code make a mesh's solid
// by Kerf's one conversion and say what stops it, or what it turned round, with one code and the same words. It uses
// only Kerf and System, with names written in full where the exported file has no using for them.
using Kerf.Modeling;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// A closed mesh taken as the solid it bounds (Kerf request 38, C28 as the owner ruled on 4 December 2026): by Kerf's
/// <c>MakeMeshSolids</c>, which checks the triangles exactly and merges those in one plane into faces. Every <c>mesh.*</c>
/// code Kerf gives is said here in Swarf's words, naming the mesh (its node and its file) and what took it; Kerf's own
/// words are the detail. Wherever a mesh goes where a solid goes (a Cut's tool, a Result's target, Mesh to solid, a STEP
/// file) it is made a solid through this, and nowhere else.
/// </summary>
public static class MeshSolids
{
    // <exported>
    /// <summary>What a mesh's conversion said: Swarf's code, its words, what to try, Kerf's words as the detail, and
    /// whether it stops the conversion (an error) or not (a warning; a note where <see cref="Note"/>).</summary>
    public sealed record Said(string Code, string Words, string? Try, string? Detail, bool Error, bool Note = false);

    /// <summary>A mesh's solid, or why there is none: the part (null on a failure) and what was said.</summary>
    public sealed record Made(Part? Part, System.Collections.Generic.IReadOnlyList<Said> Findings);

    /// <summary>Past this, in millimetres, how far a merged face's corners are off its plane is a warning
    /// (<c>swarf.mesh-faces-merged</c>), Kerf's <c>MergeWarningThreshold</c> as the owner set it (4 December 2026); below
    /// it, a note whose figures are its detail.</summary>
    public const double MergeWarning = 0.001;

    private const string Repair = "Repair it in a mesh program (Meshmixer, PrusaSlicer's repair, Blender's 3D-Print toolbox) and import it again, or use it as a mesh: shown, measured and placed.";

    /// <summary>
    /// The solid a mesh's triangles bound, by Kerf, with what it said in Swarf's words. <paramref name="mesh"/> is the mesh
    /// (a face of triangles, or a compound of one for each body); <paramref name="who"/> names it as a maker reads it ("the
    /// mesh bracket (bracket.stl)"); <paramref name="op"/> is what takes it ("Cut"), null for Mesh to solid itself;
    /// <paramref name="bodyOf"/>, where given, names the body a triangle (Kerf's number, from 1) is in.
    /// </summary>
    public static Made Make(global::Kerf.Topology.IShape mesh, string who, string? op, System.Func<int, string?>? bodyOf = null) => Make(Solids(mesh), who, op, bodyOf);

    /// <summary>Kerf's solids of a mesh, as <see cref="Make(global::Kerf.Topology.IShape, string, string?, System.Func{int, string?}?)"/>
    /// takes them, so what they are can be kept and said again for whatever takes the mesh next; null where Kerf says it
    /// is no mesh (faces with surfaces beside its triangles, which no import of Swarf's makes).</summary>
    public static global::Kerf.Result<System.Collections.Immutable.ImmutableArray<global::Kerf.Meshing.MeshSolid>>? Solids(global::Kerf.Topology.IShape mesh)
    {
        try
        {
            return global::Kerf.Modeling.Operations.MeshToSolids(mesh, new global::Kerf.Meshing.MeshSolidOptions { MergeWarningThreshold = MergeWarning });
        }
        catch (System.Exception e) when (KerfFaults.Catches(e, asWas: e is System.ArgumentException, out var threw))
        {
            // Kerf refusing the shape as a mesh is no mesh, said by the caller; a bug in Kerf is said as Kerf's (C10).
            KerfFaults.Caught(e, threw, "a mesh's solids");
            return null;
        }
    }

    /// <summary>Kerf's solids of a mesh (<see cref="Solids"/>) as the solid and what was said, in the words of what takes it:
    /// every diagnostic Kerf gave is said here, by its code (<see cref="Words"/>). <paramref name="kept"/>, where given, is
    /// the part made of these solids before, given back again so the same mesh is always the same part.</summary>
    public static Made Make(global::Kerf.Result<System.Collections.Immutable.ImmutableArray<global::Kerf.Meshing.MeshSolid>>? solids, string who, string? op, System.Func<int, string?>? bodyOf = null, Part? kept = null)
    {
        if (solids is not { } made)
        {
            return new Made(null, [new Said("swarf.mesh-mixed", $"{Cannot(who, op)}: it holds faces with surfaces beside its triangles.", Repair, null, true)]);
        }

        var findings = new System.Collections.Generic.List<Said>();
        foreach (var d in made.Diagnostics)
        {
            findings.Add(Words(d, who, op, bodyOf));
        }

        if (!made.IsSuccess)
        {
            if (!System.Linq.Enumerable.Any(findings, f => f.Error))
            {
                findings.Insert(0, new Said("swarf.mesh-solid-wrong", $"{Cannot(who, op)}: Kerf failed to make it without saying why, which is a fault in Kerf.", "Please report it (Report a problem…), with the file.", null, true));
            }

            return new Made(null, findings);
        }

        var shapes = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Select(made.Value, s => s.Solid));
        // Below the warning, what merging did is said quietly, its figures the detail (the owner, 4 December 2026), and only
        // where a merged face's corners are off its plane by more than Kerf's own tolerance at all.
        var raised = System.Linq.Enumerable.Sum(made.Value, s => s.FacesWithRaisedTolerance);
        if (raised > 0 && !System.Linq.Enumerable.Any(findings, f => f.Code == "swarf.mesh-faces-merged"))
        {
            var largest = System.Linq.Enumerable.Max(made.Value, s => s.LargestTolerance);
            var tolerance = System.Linq.Enumerable.Max(made.Value, s => s.PlanarTolerance);
            findings.Add(new Said("swarf.mesh-faces-merged", $"{Took(op)} merged the flat triangles of {who} into faces, each within {/*<*/Values.InWords.Figure(MergeWarning, $"{MergeWarning:0.###}")/*>*//*=MergeWarning:0.###=*/} mm of its plane.", null,
                Invariant($"Merged to within {/*<*/Values.InWords.Figure(tolerance, Invariant($"{tolerance:G3}"))/*>*//*=tolerance:G3=*/} mm of their planes: {raised} {(raised == 1 ? "face's" : "faces'")} corners are off its plane by up to {/*<*/Values.InWords.Figure(largest, Invariant($"{largest:G3}"))/*>*//*=largest:G3=*/} mm."), false, Note: true));
        }

        // Each solid its own, in Kerf's order, as a part of several bodies holds them.
        var part = kept ?? new Part(System.Linq.Enumerable.ToList(System.Linq.Enumerable.SelectMany(shapes, s => System.Linq.Enumerable.Select(s.Solids(), b => (global::Kerf.Topology.Shape)b))));
        return new Made(part, findings);
    }

    /// <summary>The solid as the exported code takes it: Kerf's, its warnings kept (<c>Warned</c>), or refused as the node
    /// refuses it, with the same code and words.</summary>
    public static Part Solid(global::Kerf.Topology.IShape mesh, string who, string? op)
    {
        var made = Make(mesh, who, op);
        foreach (var f in made.Findings)
        {
            if (f.Error)
            {
                throw new Refused(f.Code, f.Words, f.Try ?? "") { Detail = f.Detail };
            }

            if (!f.Note)
            {
                Warned.Add(f.Code, f.Words);
            }
        }

        return made.Part!;
    }

    /// <summary>
    /// A body's triangles as Kerf holds them (a 3MF's body, given to Kerf as an object of its own), or null where Kerf can't
    /// hold them; and what Kerf said of them (<c>exchange.triangles-dropped</c> for triangles with two corners at one point,
    /// left out; or why it can't hold them), every one of which <see cref="BodyWords"/> says.
    /// </summary>
    public static (global::Kerf.Meshing.TriangleMesh? Mesh, System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> Said) Body(double[] p, int[] t)
    {
        var made = global::Kerf.Meshing.TriangleMesh.Make(p, t);
        return (made.IsSuccess ? made.Value : null, made.Diagnostics);
    }

    /// <summary>What Kerf said of a body's triangles (<see cref="Body"/>), in Swarf's words: those left out (a warning), or
    /// data Kerf can't hold (the error, with Kerf's code and words in the detail). <paramref name="body"/> names the body as
    /// its file does.</summary>
    public static System.Collections.Generic.IReadOnlyList<Said> BodyWords(System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> diagnostics, string who, string? op, string body)
    {
        var said = new System.Collections.Generic.List<Said>();
        foreach (var d in diagnostics)
        {
            double? count = null;
            foreach (var v in d.Values)
            {
                count = v.Name == "count" ? v.Value : count;
            }

            var words = d.IsError
                ? new Said("swarf.mesh-unreadable", $"{Cannot($"{who}, its body {body},", op)}: Kerf can't hold its triangles (a corner that isn't a finite number, or too far away).",
                    "Export it again from the program that made it, nearer the origin.", null, true)
                : new Said("swarf.mesh-triangles-dropped",
                    Invariant($"{(count is { } n && n != 1 ? $"{n:#,0} triangles" : "A triangle")} of {who}, its body {body}, {(count is { } m && m != 1 ? "have" : "has")} two corners at one point: no area, so left out of its solid."),
                    "Nothing is lost from the surface.", null, false);
            // Kerf's own words, the detail only.
            said.Add(words with { Detail = $"{d.Code.Value}: {d.Message}" });
        }

        return said;
    }

    private static string Cannot(string who, string? op) => op is null ? $"{Capital(who)} can't be made a solid" : $"{op} can't take {who} as a solid";

    private static string Took(string? op) => op ?? "Mesh to solid";

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

    private static string Invariant(System.FormattableString s) => System.FormattableString.Invariant(s);

    // One of Kerf's mesh codes in Swarf's words, by code (never by Kerf's words, which are the detail).
    private static Said Words(global::Kerf.Diagnostic d, string who, string? op, System.Func<int, string?>? bodyOf)
    {
        double? Value(string key)
        {
            foreach (var v in d.Values)
            {
                if (v.Name == key)
                {
                    return v.Value;
                }
            }

            return null;
        }

        string Counted(string key, string one, string many) => Value(key) is { } n ? (n == 1 ? $"1 {one}" : Invariant($"{n:#,0} {many}")) : many;
        string Count(string one, string many) => Value("count") is { } n ? (n == 1 ? $"1 {one}" : Invariant($"{n:#,0} {many}")) : many;
        // A 3MF's body, where Kerf's triangle number places it in one.
        var named = Value("triangle") is { } t && bodyOf?.Invoke((int)t) is { } body ? $"{who}, its body {body}," : who;
        var cannot = Cannot(named, op);
        var took = Took(op);
        var said = d.Code.Value switch
        {
            "mesh.open" => new Said("swarf.mesh-open", $"{cannot}: it isn't closed ({Count("open edge", "open edges")}), so it bounds no inside.", Repair, null, true),
            "mesh.non-manifold" => new Said("swarf.mesh-not-manifold",
                $"{cannot}: {Count("edge or corner is", "edges or corners are")} shared by more than one surface (more than two triangles along an edge, or two fans of triangles at a corner).", Repair, null, true),
            "mesh.non-orientable" => new Said("swarf.mesh-one-sided", $"{cannot}: its triangles can't all face one way, as a surface with one side (a Möbius strip) can't.", Repair, null, true),
            "mesh.degenerate" => new Said("swarf.mesh-degenerate", $"{cannot}: {Count("triangle has", "triangles have")} no area, or {(Value("count") == 1 ? "is" : "are")} too thin to be a face.", Repair, null, true),
            "mesh.self-intersecting" => new Said("swarf.mesh-self-crossing",
                $"{cannot}: it crosses or touches itself ({Count("pair", "pairs")} of triangles meet where they share no edge).", Repair, null, true),
            "mesh.nested" => new Said("swarf.mesh-nested", $"{cannot}: one of its pieces lies inside another facing the same way, so the space between would be inside twice.",
                "Turn the inner piece round in a mesh program (a piece facing in is a cavity), or make the pieces separate files.", null, true),
            "mesh.limit-exceeded" => new Said("swarf.mesh-too-large-for-solid",
                Value("faces") is { } faces && Value("estimate") is { } bytes
                    ? Invariant($"{cannot}: its solid would have {faces:#,0} faces and take about {bytes / 1e6:#,0} MB, more than Swarf models with ({(Value("limit") ?? 1073741824) / 1e6:#,0} MB).")
                    : $"{cannot}: its solid would take more memory than Swarf models with.",
                "Reduce it to fewer triangles in a mesh program (decimate), or use it as a mesh: shown, measured and placed.", null, true),
            "mesh.mixed-with-faces" => new Said("swarf.mesh-mixed", $"{cannot}: it holds faces with surfaces beside its triangles in one shell.", Repair, null, true),
            "mesh.flipped" => new Said("swarf.mesh-flipped", $"{Count("triangle", "triangles")} of {named} faced against {(Value("count") == 1 ? "its" : "their")} neighbours; {took} took {(Value("count") == 1 ? "it" : "them")} turned round.",
                "Nothing is wrong with the solid. To quiet this, repair the mesh in a mesh program and import it again.", null, false),
            "mesh.inside-out" => new Said("swarf.mesh-inside-out", $"{Capital(named)} was inside out ({Count("piece faced", "pieces faced")} in); {took} took it turned round.",
                "Nothing is wrong with the solid. To quiet this, turn the mesh's triangles round (flip normals) in a mesh program and import it again.", null, false),
            "mesh.faces-merged" => new Said("swarf.mesh-faces-merged",
                Invariant($"{took} merged the flat triangles of {named} into faces whose corners are up to {/*<*/Values.InWords.Figure(Value("largest") ?? 0, Invariant($"{Value("largest") ?? 0:G3}"))/*>*//*=Value("largest") ?? 0:G3=*/} mm off their planes ({Counted("faces", "face", "faces")}), more than Swarf's {/*<*/Values.InWords.Figure(MergeWarning, $"{MergeWarning:0.###}")/*>*//*=MergeWarning:0.###=*/} mm."),
                "Sizes measured on those faces may be off by that much. Where that matters, use a mesh made more exactly, or measure the mesh itself.", null, false),
            "mesh.cavity-ambiguous" => new Said("swarf.mesh-cavity-ambiguous",
                $"A cavity of {named} lies inside {Count("piece", "pieces")} of it that overlap there; {took} made it the cavity of the smallest alone.",
                "Check the result is hollow where you meant. Separate overlapping pieces in a mesh program to say which holds it.", null, false),
            "kerf.invalid-result" => new Said("swarf.mesh-solid-wrong", $"{cannot}: Kerf's solid of it wasn't valid, which is a fault in Kerf.", "Please report it (Report a problem…), with the file.", null, true),
            _ => new Said(d.Code.Value, d.IsError ? $"{cannot}: Kerf refused it ({d.Code.Value})." : $"Kerf warned of {named} ({d.Code.Value}).", null, null, d.IsError),
        };

        // Kerf's own words, the detail only.
        return said with { Detail = d.Message };
    }
    // </exported>
}
