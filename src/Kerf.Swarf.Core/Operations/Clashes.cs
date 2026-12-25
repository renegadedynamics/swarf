// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a graph is
// exported as (C9), where the program has an assembly of two parts or more: so it says of the parts what the assembly's node says. It
// uses only Kerf and System, with names written in full where the exported file has no using for them.
using Kerf.Modeling;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Which parts of an assembly overlap (C33): two solid things can't be in one place, so parts that share any volume are warned of, by
/// name and with what they share, but for those the maker says are meant to (a press fit). Parts that only touch don't clash. A pair
/// that couldn't be judged is said, never taken as clear, and so is an excuse that no longer applies.
/// <para>
/// Check fit asks the same questions of the same bodies with the same least volume (<see cref="Counts"/>, <see cref="MeshMeeting.Of"/>),
/// and a test holds the two to one answer. This one is a node's: worked out as the assembly is, a pair at a time and only where a pair changed.
/// </para>
/// </summary>
public static class Clashes
{
    // <exported>
    /// <summary>Two parts share volume.</summary>
    public const string Clash = "swarf.parts-overlap";

    /// <summary>Whether two parts overlap couldn't be worked out.</summary>
    public const string Unchecked = "swarf.overlap-unchecked";

    /// <summary>A part's Meant to overlap names one that isn't there, or that it no longer overlaps.</summary>
    public const string Excuse = "swarf.overlap-excuse";

    /// <summary>How many pairs of one kind are said each on its own; the rest are counted.</summary>
    public const int Most = 8;

    /// <summary>What two parts are to each other.</summary>
    public enum Verdict
    {
        /// <summary>They share nothing: apart, or only touching.</summary>
        Clear,

        /// <summary>They share volume.</summary>
        Overlap,

        /// <summary>It couldn't be told.</summary>
        Unknown,
    }

    /// <summary>What two parts share. <c>Volume</c> is null where they overlap and it can't be measured (a mesh whose own pieces overlap); <c>Confirmed</c>, whether
    /// Kerf confirmed it; <c>AtLeast</c>, whether there may be more, as some of their bodies couldn't be judged; <c>Why</c>, why it isn't
    /// known, with {0} and {1} where the parts' names go, as a pair is judged once however often it is placed so, and whatever it is called.</summary>
    public sealed record Shared(Verdict Is, double? Volume = null, bool Confirmed = true, bool AtLeast = false, string Why = "")
    {
        /// <summary>The bug in Kerf the judging met, where it met one.</summary>
        public KerfFaulted? Fault { get; init; }

        /// <summary>Whether the volume is only as true as a solid's curved faces are meshed.</summary>
        public bool About { get; init; }

        /// <summary>Whether the only doubt is how near two surfaces lie, where it isn't known: they meet, or all but do.</summary>
        public bool Near { get; init; }

        /// <summary>The volume in words, with how far it is to be trusted; null where there is none.</summary>
        public string? Much => Volume is not { } volume ? null : $"{(AtLeast ? "at least " : "")}{(About ? "about " : "")}{Amount(volume)}{(Confirmed ? "" : " (not confirmed)")}";
    }

    /// <summary>Two parts that don't clear each other, by their places in the list of shapes.</summary>
    public sealed record Pair(int A, int B, Shared Shared);

    /// <summary>A shape as the words name it, by the whole way to it ("left hinge.pin"): whether that is names of their own all the way, and what the Meant to
    /// overlap of the assembly's own part says, which it is or is in.</summary>
    public sealed record Named(string Name, bool Own, string Meant)
    {
        /// <summary>For one in an assembly in this one, the part of this one that places that: "left hinge".</summary>
        public string? In { get; init; }

        /// <summary>The first on the way to it with no name of its own, as that is called; null where none is.</summary>
        public string? Bare { get; init; } = Own ? null : Name;

        /// <summary>For a program's part that places an assembly, those in that with no name of their own, by their whole ways.</summary>
        public string[] Unnamed { get; init; } = [];

        /// <summary>The assembly's own part it is, or is in: the one whose Meant to overlap is its.</summary>
        public string Top => In ?? Name;
    }

    /// <summary>What is said of the parts.</summary>
    public sealed record Finding(string Code, string Said, string Try)
    {
        /// <summary>The bug in Kerf it is about, where it is about one: as serious as an error.</summary>
        public KerfFaulted? Fault { get; init; }
    }

    /// <summary>Whether a volume two bodies share is an overlap, and not what arithmetic leaves of a touch: more than a millionth of a cubic
    /// millimetre, and than a thousand-millionth of the smaller body.</summary>
    public static bool Counts(double shared, double a, double b) => shared > Least(a, b);

    /// <summary>The least volume that counts, of bodies of these.</summary>
    public static double Least(double a, double b) => Math.Max(1e-6, 1e-9 * Math.Min(a, b));

    /// <summary>A volume as a clash says it, with its unit; carried, so that it reads in the document's.</summary>
    public static string Amount(double mm3)
    {
        var size = Math.Abs(mm3);
        var places = size >= 10 ? 1 : size >= 0.01 ? 3 : size == 0 ? 0 : Math.Clamp(2 - (int)Math.Floor(Math.Log10(size)), 0, 15);
        return /*<*/Values.InWords.Figure(mm3, /*>*/Math.Round(mm3, places).ToString("0.###############", System.Globalization.CultureInfo.InvariantCulture)/*<*/, places)/*>*/ + " mm³";
    }

    /// <summary>What two parts of solids share, a body of one with a body of the other at a time; bodies whose boxes don't meet aren't asked about.</summary>
    public static Shared OfSolids(System.Collections.Generic.IReadOnlyList<Shape> a, System.Collections.Generic.IReadOnlyList<Shape> b) =>
        Together(a.SelectMany(x => b.Where(y => MayMeet(Boxes.Loose(x), Boxes.Loose(y))).Select(y => OfTwo(x, y))));

    /// <summary>Whether two boxes share any room, so what is in them may overlap. A box that isn't known may reach anywhere.</summary>
    public static bool MayMeet(Boxed a, Boxed b)
    {
        if (!a.TryGetQuietly(out var p) || !b.TryGetQuietly(out var q))
        {
            return true;
        }

        return p.Minimum.X < q.Maximum.X && q.Minimum.X < p.Maximum.X && p.Minimum.Y < q.Maximum.Y && q.Minimum.Y < p.Maximum.Y && p.Minimum.Z < q.Maximum.Z && q.Minimum.Z < p.Maximum.Z;
    }

    // Two parts' bodies, pair by pair, as one answer: what any share is shared, and what isn't known of the rest leaves it a least.
    private static Shared Together(System.Collections.Generic.IEnumerable<Shared> pairs)
    {
        var all = pairs.Where(p => p.Is != Verdict.Clear).ToList();
        var overlaps = all.Where(p => p.Is == Verdict.Overlap).ToList();
        if (overlaps.Count == 0)
        {
            return all.FirstOrDefault(p => p.Fault is not null) ?? all.FirstOrDefault() ?? new Shared(Verdict.Clear);
        }

        var measured = overlaps.All(p => p.Volume is not null);
        return new Shared(Verdict.Overlap, measured ? overlaps.Sum(p => p.Volume!.Value) : null, overlaps.All(p => p.Confirmed), overlaps.Count < all.Count);
    }

    // Two solids. Kerf's distance first, which clears most pairs that come near without touching, and is quicker than a Boolean; where it
    // doesn't prove them apart, or fails, what they share decides.
    private static Shared OfTwo(Shape a, Shape b)
    {
        try
        {
            var measured = Checks.Hinted(a, b);
            // <not-exported>
            measured = KerfSeam.Planted("clash-distance", measured);
            // </not-exported>
            KerfFaults.Check(measured.Diagnostics, "a distance it asked of Kerf, to see whether two parts overlap");
            if (Checks.Proof(measured) is { } apart && apart.Least > Checks.AtTheLine)
            {
                return new Shared(Verdict.Clear);
            }

            var result = Kerf.Booleans.BooleanOperations.Intersect([a], [b], null, null, default);
            // <not-exported>
            result = KerfSeam.Planted("clash", KerfSeam.WithBoolean(result, a, b)); // a test's warning or failure (Swarf alone)
            // </not-exported>
            KerfFaults.Check(result.Diagnostics, "an intersection it asked of Kerf, to see whether two parts overlap");
            if (!result.TryGetValue(out var common))
            {
                return new Shared(Verdict.Unknown, Why: "Kerf couldn't intersect them");
            }

            var warnings = result.Diagnostics.Where(d => d.Severity == Kerf.Severity.Warning && d.Code != Kerf.Booleans.BooleanDiagnostics.EmptyResult).ToList();
            Warned.KeepOnce(warnings);
            if (Checks.Doubts(warnings))
            {
                return new Shared(Verdict.Unknown, Why: "Kerf intersected them only with a warning that leaves the answer in doubt");
            }

            if (common.Shape.IsEmpty)
            {
                return new Shared(Verdict.Clear);
            }

            var (volume, confirmed) = Measured(common.Shape);
            return double.IsNaN(volume) ? new Shared(Verdict.Unknown, Why: "Kerf couldn't measure what they share")
                : volume > 1e-6 && Counts(volume, Measured(a).Volume, Measured(b).Volume) ? new Shared(Verdict.Overlap, volume, confirmed)
                : new Shared(Verdict.Clear);
        }
        catch (KerfFaulted fault)
        {
            return new Shared(Verdict.Unknown, Why: "Kerf met a fault (a bug) as they were compared") { Fault = fault };
        }
    }

    // A solid's volume, and whether Kerf confirmed it.
    private static (double Volume, bool Confirmed) Measured(Shape solid)
    {
        // <not-exported>
        // As every volume Swarf shows, and Check fit's, is measured (Volumes).
        if (Volumes.OfShape(solid) is var figure)
        {
            return (figure.Value, figure.Confirmed);
        }

        // </not-exported>
        return (new Part(solid).Volume, true);
    }

    /// <summary>What two parts share where either is a mesh: by their triangles, each part's as one, as Check fit judges two bodies.</summary>
    public static Shared OfMeshes(MeshMeeting.FitMesh a, MeshMeeting.FitMesh b)
    {
        var met = MeshMeeting.Of(a, b, -1, Checks.AtTheLine, Kerf.Cancellation.Current);
        string Of() => ReferenceEquals(met.Of, a) ? "{0}" : "{1}";
        return met.How switch
        {
            MeshMeeting.Meets.Apart or MeshMeeting.Meets.Touching => new Shared(Verdict.Clear),
            MeshMeeting.Meets.Open => new Shared(Verdict.Unknown, Why: Of() + " isn't closed (its mesh has holes) near the other, so what is inside it can't be told"),
            MeshMeeting.Meets.Stopped => new Shared(Verdict.Unknown, Why: "their meshes are too fine where they come near each other to compare"),
            MeshMeeting.Meets.TooNear => new Shared(Verdict.Unknown, Why: "a curved face of " + Of() + " comes within " + Far(met.Within) + " mm of " + (ReferenceEquals(met.Of, a) ? "{1}" : "{0}") + ", which is as near as its triangles follow it") { Near = met.Within <= MeshMeeting.Close },
            MeshMeeting.Meets.Unmeasured => new Shared(Verdict.Unknown, Why: "a face of " + Of() + " can't be turned into triangles that follow it closely enough to compare with a mesh"),
            MeshMeeting.Meets.Tangled => new Shared(Verdict.Unknown, Why: "pieces of the mesh in " + Of() + " overlap one another or are inside out where the other is, so what is inside it can't be told"),
            _ => new Shared(Verdict.Overlap, met.Volume, true, met.AtLeast) { About = met.About },
        };
    }

    /// <summary>How near a doubt is, for the words: a hundredth of a millimetre, or what the triangles are really true to where that is more, rounded up.</summary>
    public static string Far(double within)
    {
        var mm = within <= MeshMeeting.Close ? 0.01 : Math.Ceiling(within * 100) / 100;
        return /*<*/Values.InWords.Figure(mm, /*>*/mm.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 2, up: true)/*>*/;
    }

    /// <summary>A solid's triangles, to compare with a mesh's: at the tolerance Check fit and the print checks use, 0.01 mm.</summary>
    public static MeshMeeting.FitMesh Meshed(Shape solid)
    {
        var options = new Kerf.Meshing.MeshOptions { LinearDeflection = 0.01, AngularDeflection = Kerf.Geometry.Angle.FromDegrees(15), IsRelative = false, Parallel = true, MaxTriangles = 4_000_000 };
        return Finer(solid, Meshed(Warned.Value(Kerf.Meshing.Mesher.Mesh(solid, options)), 0.01));
    }

    /// <summary>A solid's triangles, or, where those of a face are too far off it to compare with a mesh, finer ones if they are nearer: all of it again, as
    /// one face meshed apart wouldn't close with the rest. Tried once, and not used if Kerf warns of anything in them but how far off they are, which is measured
    /// here: a face left out would only seem nearer. For the mesh of a hollowed loft (Kerf #149) or a turned spline (Kerf #178). The first triangles' warnings are said either way.</summary>
    public static MeshMeeting.FitMesh Finer(Shape solid, MeshMeeting.FitMesh meshed)
    {
        if (meshed.Off is not { Length: > 0 } off || off.Max() <= MeshMeeting.Furthest)
        {
            return meshed;
        }

        var options = new Kerf.Meshing.MeshOptions { LinearDeflection = 0.002, AngularDeflection = Kerf.Geometry.Angle.FromDegrees(15), IsRelative = false, Parallel = true, MaxTriangles = 1_000_000 };
        var again = Kerf.Meshing.Mesher.Mesh(solid, options);
        return again.TryGetValue(out var mesh) && again.Diagnostics.All(d => d.Severity != global::Kerf.Severity.Warning || d.Code == Kerf.Meshing.MeshDiagnostics.DeflectionExceeded) && Meshed(mesh, 0.01) is var finer && finer.Off!.Max() < off.Max() ? finer : meshed;
    }

    /// <summary>
    /// A solid's triangles as Kerf meshed it to a tolerance, with how far each may be from the solid. That is measured here, face by face, and never taken to be
    /// the tolerance asked for: Kerf's mesh of a face can be several times further off, and it doesn't always say so.
    /// </summary>
    public static MeshMeeting.FitMesh Meshed(Kerf.Meshing.ShapeMesh mesh, double tolerance)
    {
        // In double precision: a solid's own figures, which single precision would move by half a thousandth of a millimetre ten metres away.
        var (points, places) = (mesh.NodePointIndices.ToArray(), mesh.ToPointArray());
        var (corners, off) = (new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<double>());
        foreach (var face in mesh.Faces)
        {
            var own = face.Triangles.ToArray();
            var by = From(face, own, tolerance);
            for (var i = 0; i + 2 < own.Length; i += 3)
            {
                var (p, q, r) = (points[face.FirstNode + own[i]], points[face.FirstNode + own[i + 1]], points[face.FirstNode + own[i + 2]]);
                if (p != q && q != r && p != r)
                {
                    corners.AddRange([p, q, r]);
                    off.Add(by);
                }
            }
        }

        return MeshMeeting.FitMesh.Of([.. places.SelectMany(p => new[] { p.X, p.Y, p.Z })], [.. corners], closed: true, [.. off]);
    }

    // How far a face's triangles may lie from the face. Each corner, the middle of each side and the middle of each triangle is held against the place on the
    // face's own surface with the same two parameters: at a corner how far off that is, elsewhere how far off the triangle's plane, as along it is only
    // another place on the same face. The most found, and a quarter more, as the furthest place may be between those; and never less than a little over the
    // tolerance, as the nodes are moved a little less than asked (Moved). Where it can't be measured, no distance is enough.
    private static double From(Kerf.Meshing.FaceMesh face, int[] corners, double tolerance)
    {
        if (corners.Length == 0)
        {
            return 0;
        }

        var (at, nodes) = (face.ToSurfaceParameterArray(), face.ToNodeArray());
        if (at.Length != nodes.Length || !face.Face.TryGetSurface(out var surface))
        {
            return double.PositiveInfinity;
        }

        // The most off a triangle's plane, and the most counting what is along it.
        var (most, whole) = (0.0, 0.0);
        for (var i = 0; i < nodes.Length; i++)
        {
            whole = Math.Max(whole, (surface.Evaluate(at[i].X, at[i].Y) - nodes[i]).Magnitude);
        }

        most = whole;
        if (face.Kind == Kerf.Geometry.SurfaceKind.Plane)
        {
            // Its corners alone can be off it, where an edge is only near it.
            return most <= 1e-6 ? 0 : 1.25 * most;
        }

        for (var i = 0; i + 2 < corners.Length; i += 3)
        {
            if (i % 3072 == 0)
            {
                Kerf.Cancellation.Current.ThrowIfCancellationRequested();
            }

            var (a, b, c) = (nodes[corners[i]], nodes[corners[i + 1]], nodes[corners[i + 2]]);
            var (p, q, r) = (at[corners[i]], at[corners[i + 1]], at[corners[i + 2]]);
            var found = Middles(surface, (a, b, c), (p.X, p.Y), (q.X, q.Y), (r.X, r.Y), closer: false);
            if (1.25 * found.Off > 1.1 * tolerance && found.Off > most)
            {
                // The worst so far, so looked at again. Every value of one parameter is one place at a ball's pole or a cone's tip, so its corner's may be any: the
                // others' then. And round one the middle of two corners' parameters is well to the side of the middle between them, so the nearest place is looked for.
                var tips = (Tip(surface, a, (p.X, p.Y), (q.X, q.Y), (r.X, r.Y)), Tip(surface, b, (q.X, q.Y), (p.X, p.Y), (r.X, r.Y)), Tip(surface, c, (r.X, r.Y), (p.X, p.Y), (q.X, q.Y)));
                found = Middles(surface, (a, b, c), tips.Item1, tips.Item2, tips.Item3, closer: true);
            }

            (most, whole) = (Math.Max(most, found.Off), Math.Max(whole, found.Whole));
        }

        // Kerf's own figure for the face, where it found one that nothing here explains.
        most = Math.Max(1.25 * most, face.Deflection > 1.25 * whole ? face.Deflection : 0);
        return double.IsFinite(most) ? Math.Max(1.1 * tolerance, most) : double.PositiveInfinity;
    }

    // How far the face is off a triangle's plane at the middles of its sides and its own, and how far counting what is along it.
    private static (double Off, double Whole) Middles(Kerf.Geometry.Surface surface, (Kerf.Geometry.Point3D A, Kerf.Geometry.Point3D B, Kerf.Geometry.Point3D C) at, (double U, double V) p, (double U, double V) q, (double U, double V) r, bool closer)
    {
        var (side, other) = (at.B - at.A, at.C - at.A);
        var across = side.Cross(other);
        var area = across.Magnitude;
        var (off, whole) = (0.0, 0.0);
        foreach (var (x, y, z) in new[] { (1 / 3.0, 1 / 3.0, 1 / 3.0), (0.5, 0.5, 0.0), (0.0, 0.5, 0.5), (0.5, 0.0, 0.5) })
        {
            var there = surface.Evaluate(x * p.U + y * q.U + z * r.U, x * p.V + y * q.V + z * r.V) - at.A;
            var far = (there - side * y - other * z).Magnitude;
            whole = Math.Max(whole, far);
            // A sliver has no plane to speak of.
            var by = area > 1e-9 ? Math.Min(far, Math.Abs(there.Dot(across)) / area) : far;
            off = Math.Max(off, closer ? Math.Min(by, Nearest(surface, at.A + side * y + other * z, (x * p.U + y * q.U + z * r.U, x * p.V + y * q.V + z * r.V),
                1e-3 * Math.Max(Math.Max(Math.Abs(p.U - q.U), Math.Abs(p.U - r.U)), 1e-3), 1e-3 * Math.Max(Math.Max(Math.Abs(p.V - q.V), Math.Abs(p.V - r.V)), 1e-3))) : by);
        }

        return (off, whole);
    }

    // How far a place is from the nearest on a face's surface, looked for from parameters near it by steps along the face, each kept only where it comes nearer:
    // so never less than it is, wherever the looking stops.
    private static double Nearest(Kerf.Geometry.Surface surface, Kerf.Geometry.Point3D place, (double U, double V) from, double du, double dv)
    {
        var (u, v) = from;
        var here = surface.Evaluate(u, v);
        var best = (here - place).Magnitude;
        for (var (step, damp) = (0, 1e-9); step < 12 && best > 1e-6; step++)
        {
            var (along, up, back) = ((surface.Evaluate(u + du, v) - here) * (1 / du), (surface.Evaluate(u, v + dv) - here) * (1 / dv), place - here);
            var (uu, uv, vv) = (along.Dot(along) * (1 + damp) + 1e-12, along.Dot(up), up.Dot(up) * (1 + damp) + 1e-12);
            var (bu, bv, det) = (along.Dot(back), up.Dot(back), uu * vv - uv * uv);
            var (nu, nv) = (u + (bu * vv - bv * uv) / det, v + (bv * uu - bu * uv) / det);
            if (!double.IsFinite(nu) || !double.IsFinite(nv))
            {
                break;
            }

            var next = surface.Evaluate(nu, nv);
            var far = (next - place).Magnitude;
            if (far < best)
            {
                var gained = best - far;
                (u, v, here, best, damp) = (nu, nv, next, far, damp / 10);
                if (gained < 1e-7)
                {
                    break;
                }
            }
            else
            {
                damp = Math.Max(1e-3, damp * 10);
            }
        }

        return best;
    }

    // A corner's parameters, with one of them taken from the other two corners where that is the same place on the face.
    private static (double U, double V) Tip(Kerf.Geometry.Surface surface, Kerf.Geometry.Point3D at, (double U, double V) own, (double U, double V) a, (double U, double V) b)
    {
        var (u, v) = ((a.U + b.U) / 2, (a.V + b.V) / 2);
        return (surface.Evaluate(u, own.V) - at).Magnitude <= 1e-6 ? (u, own.V) : (surface.Evaluate(own.U, v) - at).Magnitude <= 1e-6 ? (own.U, v) : own;
    }

    /// <summary>
    /// What is said of the parts: each pair that overlaps and isn't meant to, each that couldn't be judged, and each name in a Meant to
    /// overlap that excuses nothing. <paramref name="together"/> are pairs already said to be one shape twice in one place, which overlap and aren't
    /// said again; <paramref name="off"/>, the names of parts that are off, whose excuses wait for them.
    /// </summary>
    public static System.Collections.Generic.IReadOnlyList<Finding> Say(System.Collections.Generic.IReadOnlyList<Named> parts, System.Collections.Generic.IReadOnlyList<Pair> pairs,
        System.Collections.Generic.IReadOnlyCollection<(int A, int B)> together, System.Collections.Generic.IReadOnlyCollection<string> off)
    {
        var said = new System.Collections.Generic.List<Finding>();
        var met = new System.Collections.Generic.Dictionary<(int, int), Verdict>();
        foreach (var pair in pairs)
        {
            met[(pair.A, pair.B)] = pair.Shared.Is;
        }

        foreach (var (a, b) in together)
        {
            met[(a, b)] = Verdict.Overlap;
        }

        var meant = Meant(parts);
        var clashes = pairs.Where(p => p.Shared.Is == Verdict.Overlap && !meant.Contains((p.A, p.B))).ToList();
        foreach (var (a, b, shared) in clashes.Take(Most))
        {
            var (one, other) = (parts[a].Name, parts[b].Name);
            var much = shared.Much is { } volume ? $"they share {volume}"
                : "how much they share can't be measured, as a mesh here isn't closed or has pieces that overlap one another";
            said.Add(new Finding(Clash, $"{one} and {other} overlap: {much}. Two parts can't be in one place.",
                $"Move one of them, or cut room for it in the other. If they are meant to (a press fit, or a plain rod standing in for a thread), " +
                (Sole(parts, b) ? $"write {other} in {parts[a].Top}'s Meant to overlap." : Sole(parts, a) ? $"write {one} in {parts[b].Top}'s Meant to overlap."
                    : $"give {parts[b].Bare ?? other} a name no other part has, then write {(parts[b].Bare is null || parts[b].Bare == other ? "it" : "the way to it")} in {parts[a].Top}'s Meant to overlap.")));
        }

        if (clashes.Count > Most)
        {
            said.Add(new Finding(Clash, $"{More(clashes.Count - Most)} overlap: {Few(parts, clashes)}.", "Check fit lists every pair, and shows where each overlaps."));
        }

        // Of a pair meant to overlap too, as whether it still does isn't known either.
        // But one whose only doubt is how near two surfaces lie (a peg made to its hole's size) may overlap a little, which is what was said of it.
        var unknown = pairs.Where(p => p.Shared.Is == Verdict.Unknown && !(p.Shared.Near && meant.Contains((p.A, p.B)))).ToList();
        foreach (var (a, b, shared) in unknown.Take(Most))
        {
            var why = shared.Why.Replace("{0}", parts[a].Name, StringComparison.Ordinal).Replace("{1}", parts[b].Name, StringComparison.Ordinal);
            said.Add(new Finding(Unchecked, $"Whether {parts[a].Name} and {parts[b].Name} overlap isn't known: {why}.",
                shared.Fault is not null ? KerfFaulted.UnknownTry
                    : shared.Near ? /*<*/Values.InWords.Fixed(/*>*/"Turn the mesh into a solid with Mesh to solid, which is compared exactly; or move one a little (0.03 mm will do), so they are clearly apart or clearly overlap. If they are meant to meet so closely, write one in the other's Meant to overlap."/*<*/)/*>*/
                    : /*<*/Values.InWords.Fixed(/*>*/"Look at where they meet in a section view, or move one a little (0.03 mm will do), so they are clearly apart or clearly overlap."/*<*/)/*>*/) { Fault = shared.Fault });
        }

        if (unknown.Count > Most)
        {
            said.Add(new Finding(Unchecked, $"Whether {More(unknown.Count - Most)} overlap isn't known either: {Few(parts, unknown)}.", "Check fit says why for each pair."));
        }

        var known = Known(parts, off);
        foreach (var own in Tops(parts))
        {
            var name = parts[own[0]].Top;
            foreach (var other in NamesIn(parts[own[0]].Meant, known))
            {
                var (at, bare) = Find(parts, other);
                var (words, attempt) = Called(parts, other) is > 1 and var many ? ($"names {other}, and {many} parts here are called that, so which is meant can't be told", "Give each a name of its own (capitals alone don't tell two apart), and write the one that is meant.")
                    : at.Count > 0 && at.All(own.Contains) ? string.Equals(other, name, StringComparison.OrdinalIgnoreCase) ? ("names itself", "Name the other part there.")
                        : ($"names {other}, which is in {name} itself", $"Say it in the assembly {name} places, on the part there that is meant to overlap.")
                    : at.Count == 0 && off.Any(o => string.Equals(o, other, StringComparison.OrdinalIgnoreCase) || Within(o, other)) ? ("", "")
                    : at.Count == 0 ? ($"names \"{other}\", and no part here is called that", "Write the part's name as it is now, or take it out.")
                    : bare is not null ? ($"names {other}, {(bare.Length == other.Length ? "which has" : $"and {bare} has")} no name of its own: \"{bare[(bare.LastIndexOf('.') + 1)..]}\" is only its place in the list", "Name that part, and write its name there.")
                    : !at.Any(b => own.Any(a => met.ContainsKey((Math.Min(a, b), Math.Max(a, b))))) ? ($"names {Whole(parts, at, other)}, but they don't overlap now", "Take it out, or put them back where they overlap.")
                    : ("", "");
                if (words.Length > 0)
                {
                    said.Add(new Finding(Excuse, $"{name}'s Meant to overlap {words}.", attempt));
                }
            }
        }

        return said;
    }

    /// <summary>The pairs a Meant to overlap excuses, by either part's. One of a part that places an assembly is of every shape in it, and one that names such a part
    /// is met by any in it; two in one assembly are that one's to excuse.</summary>
    public static System.Collections.Generic.HashSet<(int A, int B)> Meant(System.Collections.Generic.IReadOnlyList<Named> parts)
    {
        var meant = new System.Collections.Generic.HashSet<(int A, int B)>();
        var known = Known(parts, []);
        foreach (var own in Tops(parts))
        {
            foreach (var other in NamesIn(parts[own[0]].Meant, known))
            {
                if (Find(parts, other) is (var at, null) && Called(parts, other) <= 1)
                {
                    meant.UnionWith(at.Where(b => !own.Contains(b)).SelectMany(b => own.Select(a => (Math.Min(a, b), Math.Max(a, b)))));
                }
            }
        }

        return meant;
    }

    // The assembly's own parts, each as the shapes it is.
    private static System.Collections.Generic.List<System.Collections.Generic.List<int>> Tops(System.Collections.Generic.IReadOnlyList<Named> parts)
    {
        var tops = new System.Collections.Generic.List<System.Collections.Generic.List<int>>();
        for (var i = 0; i < parts.Count; i++)
        {
            if (i > 0 && parts[i].In is not null && parts[i].In == parts[i - 1].In)
            {
                tops[^1].Add(i);
            }
            else
            {
                tops.Add([i]);
            }
        }

        return tops;
    }

    // Whether a name is of something in what another names: "left hinge.pin", of "left hinge".
    private static bool Within(string name, string of) => name.Length > of.Length && name[of.Length] == '.' && name.StartsWith(of, StringComparison.OrdinalIgnoreCase);

    // Every name that means something here: the shapes', and those of the assemblies they are in.
    private static System.Collections.Generic.HashSet<string> Known(System.Collections.Generic.IReadOnlyList<Named> parts, System.Collections.Generic.IReadOnlyCollection<string> off)
    {
        var known = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in parts.Select(p => p.Name).Concat(off))
        {
            known.Add(name);
            for (var dot = name.LastIndexOf('.'); dot > 0; dot = name.LastIndexOf('.', dot - 1))
            {
                known.Add(name[..dot]);
            }
        }

        return known;
    }

    // The shapes a name means: the one of that name, one with a name of its own before one that is only called that by its place; or every one in the assembly
    // of that name. And the first on the way with no name of its own, by which the name means nothing.
    private static (System.Collections.Generic.IReadOnlyList<int> At, string? Bare) Find(System.Collections.Generic.IReadOnlyList<Named> parts, string name)
    {
        var called = Enumerable.Range(0, parts.Count).Where(i => string.Equals(parts[i].Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (called.Count > 0)
        {
            var one = called.Where(i => parts[i].Own).Concat(called).First();
            return ([one], parts[one].Bare);
        }

        var within = Enumerable.Range(0, parts.Count).Where(i => Within(parts[i].Name, name)).ToList();
        return (within, within.Count > 0 && parts[within[0]].Bare is { } bare && bare.Length <= name.Length ? bare : null);
    }

    // A name as the parts have it, whatever its capitals here.
    private static string Whole(System.Collections.Generic.IReadOnlyList<Named> parts, System.Collections.Generic.IReadOnlyList<int> at, string name) => parts[at[0]].Name[..name.Length];

    // Whether a part has a name of its own that no other here has, so that name means it.
    private static bool Sole(System.Collections.Generic.IReadOnlyList<Named> parts, int at) => parts[at].Own && Called(parts, parts[at].Name) == 1;

    private static int Called(System.Collections.Generic.IReadOnlyList<Named> parts, string name) =>
        parts.Count(p => p.Own && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    // The names written in a Meant to overlap, a comma, a semicolon or a line between them. A name may have a comma in it, so the longest run that
    // is a part's name is taken as one.
    private static System.Collections.Generic.IReadOnlyList<string> NamesIn(string written, System.Collections.Generic.HashSet<string> known)
    {
        var names = new System.Collections.Generic.List<string>();
        var ends = Enumerable.Range(0, written.Length).Where(i => written[i] is ',' or ';' or '\n' or '\r').Append(written.Length).ToList();
        for (var (from, k) = (0, 0); k < ends.Count; k++)
        {
            var last = Enumerable.Range(k, ends.Count - k).LastOrDefault(j => known.Contains(written[from..ends[j]].Trim()), k);
            var name = written[from..ends[last]].Trim();
            if (name.Length > 0 && !names.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                names.Add(name);
            }

            (from, k) = (ends[last] + 1, last);
        }

        return names;
    }

    private static string More(int pairs) => pairs == 1 ? "1 more pair of parts" : $"{pairs} more pairs of parts";

    private static string Few(System.Collections.Generic.IReadOnlyList<Named> parts, System.Collections.Generic.IReadOnlyList<Pair> pairs) =>
        string.Join("; ", pairs.Skip(Most).Take(3).Select(p => $"{parts[p.A].Name} and {parts[p.B].Name}")) + (pairs.Count > Most + 3 ? $"; and {pairs.Count - Most - 3} more" : "");

    /// <summary>The check as a program runs it, its assembly's parts all of solids: what the node warns of is kept in <c>Warned.Said</c>.</summary>
    public static void Check(Assembly assembly, Named[] parts, params string[] off) => Checked(assembly, parts, off, OfSolidsOnly);

    /// <summary>As <see cref="Check"/>, of an assembly with a mesh in it.</summary>
    public static void CheckWithMeshes(Assembly assembly, Named[] parts, params string[] off) => Checked(assembly, parts, off, OfEither);

    private static void Checked(Assembly assembly, Named[] parts, string[] off, Func<ModelShape, ModelShape, Shared> judge)
    {
        var (shapes, named, of) = (new System.Collections.Generic.List<ModelShape>(), new System.Collections.Generic.List<Named>(), new System.Collections.Generic.List<int>());
        var children = assembly.Children.OfType<ModelShape>().ToList();
        for (var i = 0; i < children.Count; i++)
        {
            foreach (var (name, shape) in Every(children[i], parts[i].Name))
            {
                shapes.Add(shape);
                of.Add(i);
                named.Add(name == parts[i].Name ? parts[i] : new Named(name, true, parts[i].Meant)
                {
                    In = parts[i].Name, Bare = parts[i].Own ? parts[i].Unnamed.FirstOrDefault(u => u == name || Within(name, u)) : parts[i].Name,
                });
            }
        }

        named = [.. named.Select(n => n with { Own = n.Bare is null })];
        var (pairs, together) = (new System.Collections.Generic.List<Pair>(), new System.Collections.Generic.List<(int, int)>());
        var whole = new System.Collections.Generic.HashSet<(int, int)>();
        // Those in one place, each lot said once.
        var ones = new System.Collections.Generic.List<System.Collections.Generic.List<string>>();
        void One(string first, string second)
        {
            var lot = ones.Find(o => o.Contains(first) || o.Contains(second));
            if (lot is null)
            {
                ones.Add(lot = []);
            }

            lot.AddRange(new[] { first, second }.Except(lot).ToList());
        }

        bool Same(int a, int b) => InOnePlace(shapes[a], shapes[b], OneShape(shapes[a].Shape, shapes[b].Shape));
        // One assembly placed twice in one place is said whole, and each of its shapes is on its own copy.
        for (var i = 0; i < children.Count; i++)
        {
            for (var k = i + 1; k < children.Count; k++)
            {
                var (first, second) = (of.IndexOf(i), of.IndexOf(k));
                var count = of.Count(o => o == i);
                if (first >= 0 && named[first].In is not null && second >= 0 && named[second].In is not null && count == of.Count(o => o == k) && Enumerable.Range(0, count).All(n => Same(first + n, second + n)))
                {
                    whole.Add((i, k));
                    One(parts[i].Name, parts[k].Name);
                }
            }
        }

        for (var a = 0; a < shapes.Count; a++)
        {
            for (var b = a + 1; b < shapes.Count; b++)
            {
                if (of[a] == of[b])
                {
                    continue; // said by the assembly they are in, where it was made
                }

                if (Same(a, b))
                {
                    together.Add((a, b));
                    if (!whole.Contains((of[a], of[b])))
                    {
                        One(named[a].Name, named[b].Name);
                    }
                }
                else if (!whole.Contains((of[a], of[b])) && judge(shapes[a], shapes[b]) is { Is: not Verdict.Clear } shared)
                {
                    pairs.Add(new Pair(a, b, shared));
                }
            }
        }

        foreach (var lot in ones)
        {
            Warned.Add("swarf.parts-in-one-place", OnePlace(lot));
        }

        foreach (var found in Say(named, pairs, together, off))
        {
            Warned.Add(found.Code, found.Said);
        }
    }

    /// <summary>What is said of parts of one shape in one place.</summary>
    public static string OnePlace(System.Collections.Generic.IReadOnlyList<string> names) =>
        $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]} are one shape in one place, so they look like one part.";

    /// <summary>Every shape of what a part places, where it stands in the assembly, called by the whole way to it: the part itself, or each in the assembly it is.</summary>
    public static System.Collections.Generic.IEnumerable<(string Name, ModelShape Shape)> Every(ModelShape part, string name)
    {
        // A mesh is an assembly to Kerf too, of its one face, and has no children.
        if (part is not Assembly { Children.Count: > 0 } whole)
        {
            // An assembly with nothing in it is no shape.
            return part is Assembly && part.Faces().Count == 0 ? [] : [(name, part)];
        }

        // A child is where it is in what holds it.
        return whole.Children.OfType<ModelShape>().SelectMany(child => Every(whole.Placement.IsIdentity ? child : (ModelShape)(whole.Placement * child), $"{name}.{child.Label}"));
    }

    /// <summary>Whether two parts of one shape stand in one place, to a millionth of a millimetre, however each came to be there. A mesh is moved by its
    /// points, so two of one are told by those.</summary>
    public static bool InOnePlace(ModelShape a, ModelShape b, bool alike)
    {
        const double near = 1e-6;
        if (a.Shape.Solids().Count > 0)
        {
            return alike && b.Shape.Solids().Count > 0 && Standing(a.Shape).Zip(Standing(b.Shape)).All(n => Math.Abs(n.First - n.Second) < near);
        }

        return b.Shape.Solids().Count == 0 && Triangles(a).P is var one && Triangles(b).P is var other && one.Length == other.Length &&
               Enumerable.Range(0, one.Length).All(i => Math.Abs(one[i] - other[i]) < near);
    }

    // One shape, wherever each of it stands.
    private static bool OneShape(Shape a, Shape b) => a.Located(new Placement()).IsSame(b.Located(new Placement()));

    private static double[] Standing(Shape shape)
    {
        var at = shape.Placement.Frame;
        return [at.Origin.X, at.Origin.Y, at.Origin.Z, at.XDirection.X, at.XDirection.Y, at.XDirection.Z, at.ZDirection.X, at.ZDirection.Y, at.ZDirection.Z];
    }

    private static Shared OfSolidsOnly(ModelShape a, ModelShape b) =>
        MayMeet(Boxes.Loose(a), Boxes.Loose(b)) ? OfSolids([.. a.Shape.Solids().Select(s => (Shape)s)], [.. b.Shape.Solids().Select(s => (Shape)s)]) : new Shared(Verdict.Clear);

    private static Shared OfEither(ModelShape a, ModelShape b) =>
        a.Shape.Solids().Count > 0 && b.Shape.Solids().Count > 0 ? OfSolidsOnly(a, b) : MayMeet(Boxes.Loose(a), Boxes.Loose(b)) ? OfMeshes(Triangles(a), Triangles(b)) : new Shared(Verdict.Clear);

    /// <summary>A part's triangles: its solids', or a mesh's own, its points at one place made one.</summary>
    public static MeshMeeting.FitMesh Triangles(ModelShape part)
    {
        if (part.Shape.Solids().Count > 0)
        {
            return MeshMeeting.FitMesh.Joined([.. part.Shape.Solids().Select(s => Meshed((Shape)s))]);
        }

        var mesh = part.Shape.Triangulate(0.1);
        Warned.KeepOnce(mesh.Warnings);
        var (positions, corners) = (new System.Collections.Generic.List<double>(), new System.Collections.Generic.List<int>());
        foreach (var face in mesh.Faces)
        {
            var first = positions.Count / 3;
            foreach (var x in face.NodePositions.ToArray())
            {
                positions.Add(x);
            }

            foreach (var corner in face.Triangles.ToArray())
            {
                corners.Add(first + corner);
            }
        }

        var (points, welded) = MeshCheck.Weld([.. positions], [.. corners]);
        return MeshMeeting.FitMesh.Of(points, welded, MeshCheck.Count(points, welded, default).OpenEdges == 0);
    }
    // </exported>
}
