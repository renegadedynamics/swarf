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

    /// <summary>A solid as Swarf takes it (<see cref="FacingOut"/>): its volume, never negative; whether it was turned round;
    /// whether its volume is unsure, so which way it faces was read by Kerf's fixed rule; whether Kerf found it valid, as
    /// stored and as taken; and, where its faces don't close so it has no volume at all, Kerf's words on it.</summary>
    public sealed record Facing(global::Kerf.Topology.Shape Solid, double Volume, bool Turned, bool Unsure, bool Valid, string? Open);

    /// <summary>Whether a solid's faces are placed mirrored, each counted by all the placements above it: <c>true</c> where
    /// every one is, <c>false</c> where none is (a mirror within a mirror is none), null where only some are.</summary>
    public static bool? Mirrored(global::Kerf.Topology.Shape solid)
    {
        var (mirrored, plain) = (false, false);
        foreach (var face in solid.Faces())
        {
            var over = ((global::Kerf.Topology.Shape)face).Placement.Transform.IsNegative;
            mirrored |= over;
            plain |= !over;
        }

        return mirrored && plain ? null : mirrored;
    }

    /// <summary>
    /// A solid facing out. One stored inside out (its faces all facing in, so its volume is negative) is never meant: it
    /// would be everything but the part. So it is turned round, as Kerf turns a STEP's as it reads it and a closed mesh is
    /// (C28). One whose faces are all placed mirrored has the mirror made part of its geometry first, as Kerf's STEP reader
    /// does, whichever way it then faces: left in the placement, Kerf's volume of it is negative while its mesh faces out,
    /// so it could be neither used nor turned round. Where Kerf can't confirm the volume (NIST's CTC-02 in its AP203 file
    /// with PMI), its sign is read by Kerf's fixed rule, which is said, whichever way it says; and where its faces don't
    /// close, no rule gives one. Whether it is valid is asked as it is stored too: turned round, a solid of two shells that
    /// don't agree can pass as valid.
    /// </summary>
    public static Facing FacingOut(global::Kerf.Topology.Shape solid)
    {
        var valid = solid.IsValid;
        var taken = solid;
        var mirrored = Mirrored(solid) == true;
        if (mirrored)
        {
            // Kerf makes a mirror part of a shape's geometry as it moves it, from 0.13.0, but only the shape's own, not its shells' (Kerf #155): so
            // each shell is moved by a mirror and back, and the solid made of them again.
            var mirror = global::Kerf.Topology.Placement.FromTransform(global::Kerf.Geometry.Transform3D.FromValues(-1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0));
            taken = global::Kerf.Topology.Solid.Create(solid.Shells().Select(shell => (Shell)((global::Kerf.Topology.Shape)shell).Moved(mirror).Moved(mirror)));
        }

        var (volume, unsure) = (0.0, false);
        try
        {
            volume = taken.Volume;
        }
        catch (ModelingException e) when (e.Error.Code == global::Kerf.Measurement.MeasurementDiagnostics.AccuracyUnconfirmed)
        {
            // Its warning (on curved faces, that its figure isn't checked) is kept, as the figure decides which way it faces.
            var fixedRule = Warned.Kept(global::Kerf.Measurement.MeasureOperations.IntegrateVolume(taken, new global::Kerf.Measurement.MassOptions { Tolerance = 0 }));
            if (!fixedRule.TryGetValue(out volume))
            {
                if (fixedRule.Error?.Code != global::Kerf.Measurement.MeasurementDiagnostics.AccuracyUnconfirmed)
                {
                    throw new KerfRefused(fixedRule.Diagnostics);
                }

                return new Facing(taken, 0, false, true, false, fixedRule.Error?.Message);
            }

            unsure = true;
        }

        var turned = volume < 0;
        if (turned)
        {
            taken = taken.Reversed();
        }

        return new Facing(taken, System.Math.Abs(volume), turned, unsure, valid && (!(mirrored || turned) || taken.IsValid), null);
    }

    /// <summary>A file's solids as they come in, in its order, each facing out (<see cref="FacingOut"/>), with what is said
    /// of those turned round and those Kerf finds invalid, by their place among the bodies, under the import's own code
    /// (<c>swarf.import-step</c>, <c>swarf.import-brep</c>); and the volume of them all.</summary>
    public static (System.Collections.Generic.List<global::Kerf.Topology.Shape> Solids, System.Collections.Generic.List<Said> Said, double Volume) Of(
        string file, string code, System.Collections.Generic.IEnumerable<global::Kerf.Topology.Shape> stored)
    {
        var solids = new System.Collections.Generic.List<global::Kerf.Topology.Shape>();
        var said = new System.Collections.Generic.List<Said>();
        var (invalid, turned, unsure) = (new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<int>());
        var total = 0.0;
        foreach (var given in stored)
        {
            var number = solids.Count + 1;
            // A mirror kept inside a solid, on some of its faces alone or on each by itself, which no program is known to write: Kerf
            // would measure it one way and mesh it the other.
            var facing = Mirrored(given) is null ? null : FacingOut(given);
            if (facing is null || Mirrored(facing.Solid) != false)
            {
                throw new Refused(code + "-mirrored", $"Body {number} of {file} has faces placed mirrored within it, which Swarf doesn't read, as it couldn't be shown as the file means it.",
                    "Make the mirror part of the shape in the program that made it (in FreeCAD, a simple copy), and export it again.");
            }

            if (facing.Open is { } kerfs)
            {
                throw new Refused(code + "-open", $"Body {number} of {file} isn't a closed solid: a face is missing or damaged, or its faces don't meet, so it has no volume.",
                    "Close it in the program that made it (in FreeCAD, Part, Check geometry finds the gap), and export it again.") { Detail = kerfs };
            }

            solids.Add(facing.Solid);
            total += facing.Volume;
            if (!facing.Valid)
            {
                invalid.Add(number);
            }

            if (facing.Turned)
            {
                turned.Add(number);
            }

            if (facing.Unsure)
            {
                unsure.Add(number);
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
                $"{(one ? $"Body {turned[0]} of {file} was" : $"{turned.Count} bodies of {file} were")} stored inside out (a negative volume), so Swarf turned {(one ? "it" : "them")} round.",
                "Check the shape is the one you expect. To have the file right, reverse the solid in the program that made it (in FreeCAD, Part, Reverse shapes)."));
        }

        if (unsure.Count > 0)
        {
            var one = unsure.Count == 1;
            said.Add(new Said(code + "-volume-unsure",
                $"Kerf couldn't confirm the volume of {(one ? $"body {unsure[0]}" : $"{unsure.Count} bodies")} of {file}, so which way {(one ? "it faces" : "they face")} was read by Kerf's quicker rule, which could be wrong.",
                "Check the shape is the one you expect: one read the wrong way round is cut and joined as the space around it."));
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
