// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever it imports a file's exact solids: so the node and the exported code turn round the
// same solids, refuse the same files and say so with one code and the same words. It uses only Kerf and System, with names
// written in full where the exported file has no using for them.
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// What is so of the solids of any file that holds exact shapes (STEP, BREP, a FreeCAD document's; C28), by one rule: a
/// solid stored inside out is turned round and said, one Kerf finds invalid comes in and is said, and what isn't a solid is
/// counted by kind, to be left out and said.
/// </summary>
public static class ExactSolids
{
    // <exported>
    /// <summary>Something said of a file's solids: Swarf's code, its words, and what to try.</summary>
    public sealed record Said(string Code, string Words, string Try = "");

    /// <summary>
    /// A solid facing out. One stored inside out (its faces all facing in, so its volume is negative) is never meant: it
    /// would be everything but the part. So it is turned round, as Kerf turns a STEP's as it reads it and a closed mesh is
    /// (C28). One placed mirrored has the mirror made part of its geometry first, as Kerf's STEP reader does, whichever way
    /// it then faces: left in the placement, Kerf's volume of it is negative while its mesh faces out, so it could be neither
    /// used nor turned round. <paramref name="roughly"/> is whether Kerf couldn't confirm the volume (NIST's CTC-02 in its AP203 file with
    /// PMI), so that its sign was read by Kerf's fixed rule, which gives one for any solid.
    /// </summary>
    public static global::Kerf.Topology.Shape FacingOut(global::Kerf.Topology.Shape solid, out double volume, out bool turned, out bool roughly)
    {
        roughly = false;
        if (solid.Placement.Transform is { IsNegative: true } mirror)
        {
            solid = global::Kerf.Construction.ShapeTransforms.Transformed(solid.Located(new global::Kerf.Topology.Placement()), mirror, copyGeometry: true).Value;
        }

        try
        {
            volume = solid.Volume;
        }
        catch (ModelingException e) when (e.Error.Code == global::Kerf.Measurement.MeasurementDiagnostics.AccuracyUnconfirmed)
        {
            roughly = true;
            volume = global::Kerf.Measurement.MeasureOperations.IntegrateVolume(solid, new global::Kerf.Measurement.MassOptions { Tolerance = 0 }).Value;
        }

        turned = volume < 0;
        volume = System.Math.Abs(volume);
        return turned ? solid.Reversed() : solid;
    }

    /// <summary>A file's solids as they come in, in its order, each facing out (<see cref="FacingOut"/>), with what is said
    /// of those turned round and those Kerf finds invalid, by their place among the bodies, under the import's own code
    /// (<c>swarf.import-step</c>, <c>swarf.import-brep</c>); and the volume of them all.</summary>
    public static (System.Collections.Generic.List<global::Kerf.Topology.Shape> Solids, System.Collections.Generic.List<Said> Said, double Volume) Of(
        string file, string code, System.Collections.Generic.IEnumerable<global::Kerf.Topology.Shape> stored)
    {
        var solids = new System.Collections.Generic.List<global::Kerf.Topology.Shape>();
        var said = new System.Collections.Generic.List<Said>();
        var (invalid, turned) = (new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<int>());
        var (total, guessed) = (0.0, false);
        foreach (var given in stored)
        {
            var solid = FacingOut(given, out var volume, out var wasInsideOut, out var roughly);
            solids.Add(solid);
            // A mirror kept inside a solid, on a face alone, which no program is known to write: Kerf would measure it one way
            // and mesh it the other.
            if (System.Linq.Enumerable.Any(solid.Faces(), f => ((global::Kerf.Topology.Shape)f).Placement.Transform.IsNegative))
            {
                throw new Refused(code + "-mirrored", $"Body {solids.Count} of {file} holds a face placed mirrored within it, which Swarf doesn't read, as it couldn't be shown as the file means it.",
                    "Make the mirror part of the shape in the program that made it (in FreeCAD, a simple copy), and export it again.");
            }

            total += volume;
            if (!solid.IsValid)
            {
                invalid.Add(solids.Count);
            }

            if (wasInsideOut)
            {
                turned.Add(solids.Count);
                guessed |= roughly;
            }
        }

        if (invalid.Count > 0)
        {
            var one = invalid.Count == 1;
            said.Add(new Said(code + "-invalid-solid",
                $"{(one ? $"Body {invalid[0]} of {file} isn't" : $"{invalid.Count} bodies of {file} aren't")} a valid solid as read: a cut, a fillet or a hole on {(one ? "it" : "them")} may fail, and {(one ? "its" : "their")} volume may be wrong.",
                "Repair it in the program that made it and export it again."));
        }

        if (turned.Count > 0)
        {
            var one = turned.Count == 1;
            said.Add(new Said(code + "-inside-out",
                $"{(one ? $"Body {turned[0]} of {file} was" : $"{turned.Count} bodies of {file} were")} stored inside out (a negative volume), so Swarf turned {(one ? "it" : "them")} round." +
                (guessed ? " Kerf couldn't confirm the volume, so its sign was read by Kerf's fixed rule." : ""),
                "Check the shape is the one you expect. To have the file right, reverse the solid in the program that made it (in FreeCAD, Part, Reverse shapes)."));
        }

        return (solids, said, total);
    }

    /// <summary>The solids of a file as the exported code takes them: what is said of them kept (<c>Warned</c>), and solids
    /// of no volume refused, as the node (<paramref name="operation"/>) is.</summary>
    public static Part Taken(string file, string code, string operation, System.Collections.Generic.IEnumerable<global::Kerf.Topology.Shape> stored)
    {
        var (solids, said, volume) = Of(file, code, stored);
        foreach (var s in said)
        {
            Warned.Add(s.Code, s.Words);
        }

        return volume >= 1e-9 ? new Part(solids)
            : throw new Refused("swarf.no-volume", $"{operation} made a solid with no volume.", "Check its sizes, and that what it works on has a volume.");
    }

    /// <summary>What of a file's shapes is in no solid, by kind: a face, an edge or a point that a solid beside it has isn't
    /// counted, as nothing of it is lost.</summary>
    public sealed record Loose(int Faces, int Edges, int Points)
    {
        /// <summary>Whether there is anything.</summary>
        public bool Any => Faces + Edges + Points > 0;

        /// <summary>What a shape holds beside its solids.</summary>
        public static Loose Of(global::Kerf.Topology.Shape shape)
        {
            static System.Collections.Generic.HashSet<global::Kerf.Topology.Shape> Set(System.Collections.Generic.IEnumerable<global::Kerf.Topology.Shape> of) =>
                new(of, global::Kerf.Topology.ShapeComparer.Same);
            static System.Collections.Generic.IEnumerable<global::Kerf.Topology.Shape> Faces(global::Kerf.Topology.Shape of) => System.Linq.Enumerable.Select(of.Faces(), f => (global::Kerf.Topology.Shape)f);
            static System.Collections.Generic.IEnumerable<global::Kerf.Topology.Shape> Edges(global::Kerf.Topology.Shape of) => System.Linq.Enumerable.Select(of.Edges(), e => (global::Kerf.Topology.Shape)e);
            static System.Collections.Generic.IEnumerable<global::Kerf.Topology.Shape> Points(global::Kerf.Topology.Shape of) => System.Linq.Enumerable.Select(of.Vertices(), v => (global::Kerf.Topology.Shape)v);
            var inSolids = Set(System.Linq.Enumerable.SelectMany(shape.Solids(), s => Faces(s)));
            var onFaces = Set(System.Linq.Enumerable.SelectMany(Faces(shape), Edges));
            var onEdges = Set(System.Linq.Enumerable.SelectMany(Edges(shape), Points));
            return new Loose(System.Linq.Enumerable.Count(Faces(shape), f => !inSolids.Contains(f)), System.Linq.Enumerable.Count(Edges(shape), e => !onFaces.Contains(e)),
                             System.Linq.Enumerable.Count(Points(shape), v => !onEdges.Contains(v)));
        }

        /// <summary>Both together.</summary>
        public static Loose operator +(Loose a, Loose b) => new(a.Faces + b.Faces, a.Edges + b.Edges, a.Points + b.Points);

        /// <summary>It in words between <paramref name="before"/> and <paramref name="after"/>; "" for nothing.</summary>
        public string Said(string before = "", string after = "")
        {
            static string Count(int n, string one, string many) => n == 1 ? "1 " + one : n + " " + many;
            var parts = new System.Collections.Generic.List<string>();
            if (Faces > 0)
            {
                parts.Add(Count(Faces, "face that is part of no solid (a surface)", "faces that are part of no solid (surfaces)"));
            }

            if (Edges > 0)
            {
                parts.Add(Count(Edges, "curve", "curves"));
            }

            if (Points > 0)
            {
                parts.Add(Count(Points, "point", "points"));
            }

            return parts.Count == 0 ? "" : before + string.Join(", ", parts) + after;
        }
    }
    // </exported>
}
