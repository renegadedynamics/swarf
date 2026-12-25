// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever it thickens faces: so the node and the exported code warn of a corner by the very same
// code. It uses only Kerf and System, with names written in full where the exported file has no using for them.
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// What Thicken's faces make where they meet at a corner. Kerf thickens each face square to itself and joins them, so on the
/// outside of a corner the thicknesses part and leave a gap, and on the inside of one sharper than a right angle each runs on
/// past the other face. Kerf calls either valid, and from 0.13.0 warns that the corner isn't joined (Kerf #113); Swarf says which it is, where, and
/// what is left there once it is joined to a target or cut from one, and its words stand for Kerf's (Warned.Instead). The faces' normals say only where to look:
/// whether to warn is judged by the solid that was built, so faces a hair off tangent are caught and exact ones are not.
/// </summary>
public static class ThickenedFaces
{
    /// <summary>The warning of thicknesses that part on the outside of a corner, leaving a gap, a groove or a rib.</summary>
    public const string CornerOpen = "swarf.thicken-corner-open";

    /// <summary>The warning of a thickness whose end comes out through the face beside it, at a sharp corner.</summary>
    public const string CornerPast = "swarf.thicken-corner-past";

    /// <summary>The warning of a surface thickened so far that two of its walls run into each other, which Kerf calls valid (Kerf #130).</summary>
    public const string WallsMeet = "swarf.thicken-walls-meet";

    // <exported>
    // What Kerf's own classifier takes as on a solid: a gap narrower than this isn't one.
    private const double Touching = 1e-6;

    /// <summary>Faces thickened into a new solid, what came out wrong at a corner kept as a warning.</summary>
    /// <param name="given">A sketch, a surface, faces, or faces with the shape they are of.</param>
    /// <param name="of">The shape the faces are of; null for a sketch, whose faces lie flat, or where <paramref name="given"/> says it.</param>
    public static Part New(object given, ModelShape? of, double thickness, bool eachSide) => Combined("new", null, given, of, thickness, eachSide, null);

    /// <summary>Faces thickened and combined with a target (<paramref name="how"/>: join, cut or intersect).</summary>
    public static Part Combined(string how, Part? target, object given, ModelShape? of, double thickness, bool eachSide, System.Func<Part, Part, string, Part>? combine) =>
        Finished(Made(given, thickness, eachSide), how, target, given, of, thickness, eachSide, null, combine);

    /// <summary>The same, all to one side: the way <paramref name="towards"/> points.</summary>
    public static Part NewTowards(object given, ModelShape? of, double thickness, Axis3D towards) => CombinedTowards("new", null, given, of, thickness, towards, null);

    /// <summary>The same, all to one side, and combined with a target.</summary>
    public static Part CombinedTowards(string how, Part? target, object given, ModelShape? of, double thickness, Axis3D towards, System.Func<Part, Part, string, Part>? combine) =>
        Finished(MadeTowards(given, thickness, towards), how, target, given, of, thickness, false, towards, combine);

    private static Part Finished(global::Kerf.Result<Part> thickened, string how, Part? target, object given, ModelShape? of, double thickness, bool eachSide, Axis3D? towards,
        System.Func<Part, Part, string, Part>? combine)
    {
        var made = Warned.Kept(thickened).Value;
        var part = combine is null ? made : combine(target!, made, "thickening");
        foreach (var (code, said, _) in Corners(given, of, thickness, eachSide, towards, how, target, part))
        {
            Warned.Add(code, said);
        }

        return part;
    }

    /// <summary>The solid of a thickness, by Kerf's Thicken, which thickens each face square to itself and joins them.</summary>
    public static global::Kerf.Result<Part> Made(object given, double thickness, bool eachSide) => given is Assembly surface
        ? Kerf.Modeling.Operations.Thicken((Shape)surface.Shells()[0], thickness, new ModelThickenOptions { BothDirections = eachSide })
        : Kerf.Modeling.Operations.Thicken(FacesOf(given), thickness, new ModelThickenOptions { BothDirections = eachSide });

    /// <summary>The same, all to one side. A surface goes the whole of it one way, so every face of it must face that way, or
    /// every one away.</summary>
    public static global::Kerf.Result<Part> MadeTowards(object given, double thickness, Axis3D towards)
    {
        if (given is not Assembly surface)
        {
            return FaceRules.ThickenedTowards(FacesOf(given), thickness, towards);
        }

        var ways = surface.Faces().Select(f => FaceRules.FacesAlong(f, towards.Direction.ToVector())).Distinct().ToList();
        return ways.Count == 1 ? Made(given, ways[0] ? thickness : -thickness, false)
            : throw new Refused(FaceRules.ThickenNoSide, "Part of the surface faces that way and part of it away, so it has no one side to thicken to.",
                "Choose another way for Towards, or choose Out or In for the Direction.");
    }

    private static System.Collections.Generic.List<Face> FacesOf(object given) => (given switch
    {
        Sketch sketch => sketch.Faces(),
        Assembly surface => surface.Faces(),
        System.ValueTuple<ModelShape, ShapeList<Face>> carried => carried.Item2,
        _ => (System.Collections.Generic.IEnumerable<Face>)given,
    }).ToList();

    /// <summary>What to warn of at the corners of faces thickened: at most one of each kind, at the first corner it is found.</summary>
    /// <param name="towards">The way they were all thickened; null where each went by its own normal.</param>
    /// <param name="part">What the thickening made, combined with the target where there is one.</param>
    public static System.Collections.Generic.IEnumerable<(string Code, string Said, string? Try)> Corners(
        object given, ModelShape? of, double thickness, bool eachSide, Axis3D? towards, string how, Part? target, Part part)
    {
        of ??= given is Assembly surface ? surface : given is System.ValueTuple<ModelShape, ShapeList<Face>> tuple ? tuple.Item1 : null;
        if (of is null)
        {
            return [];
        }

        var faces = FacesOf(given);
        // How far a face goes along its own normal: all of them alike, unless all go one way, when it is whichever way it faces.
        double Way(Face f) => towards is { } side && f.NormalAt().Dot(side.Direction.ToVector()) < 0 ? -thickness : thickness;
        (string, string, string?)? open = null, past = null;
        // The faces on each edge, by the edges' hashes, which leave out which way round a face has it, as IsSame does.
        var around = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<(Edge Edge, Face Face)>>();
        foreach (var face in of.Faces())
        {
            foreach (var edge in face.Wires().SelectMany(w => w.Edges()))
            {
                if (!around.TryGetValue(edge.GetHashCode(), out var list))
                {
                    around[edge.GetHashCode()] = list = [];
                }

                list.Add((edge, face));
            }
        }

        var picked = faces.ToLookup(f => f.GetHashCode());
        bool Picked(Face f) => picked[f.GetHashCode()].Any(p => p.IsSame(f));
        // A flat face's normal is the same all over it, and asked for once: finding it at a place takes a search of the face.
        var flat = new System.Collections.Generic.Dictionary<Face, Vector3D?>();
        Vector3D Normal(Face f, Point3D at)
        {
            if (!flat.TryGetValue(f, out var all))
            {
                flat[f] = all = f.TryGetPlane(out _) ? f.NormalAt() : null;
            }

            return all ?? f.NormalAt(at);
        }

        var solid = of as Part;
        // What is cut or kept of the very solid the faces are of is inside it, and what is joined to it is outside.
        var kept = target is not null && solid is not null && target.IsSame(solid);
        bool Can(double way) => !kept || (way < 0 ? how == "join" : how != "join");
        var leaning = new System.Collections.Generic.List<(double Lean, double T, double Way, Edge Edge, Edge Back, Face Face, Face Beside)>();
        foreach (var on in around.Values.SelectMany(l => l.Where((x, i) => l.FindIndex(y => y.Edge.IsSame(x.Edge)) == i).Select(x => l.Where(y => y.Edge.IsSame(x.Edge)).ToList())))
        {
            // Two faces: an edge one face alone has is where that face closes on itself, and Kerf fills a corner there across,
            // so nothing is left open.
            if (on is not [var (edge, first), var (back, second)] || first.IsSame(second))
            {
                continue;
            }

            var (p1, p2) = (Picked(first), Picked(second));
            // Thickened to both sides, a face beside it that is thickened too covers the end that comes through it.
            var (through1, through2) = (p1 && !(eachSide && p2), p2 && !(eachSide && p1));
            if (!(p1 && p2 && open is null) && !through1 && !through2 || edge.Length < Touching)
            {
                continue;
            }

            (double, double)[] ways = eachSide ? [(thickness, thickness), (-thickness, -thickness)] : [(Way(first), Way(second))];
            foreach (var t in Judged)
            {
                if (Meet(edge, back, first, second, t, Normal) is not var (at, one, other))
                {
                    continue;
                }

                foreach (var (way1, way2) in ways)
                {
                    if (open is null && p1 && p2 && Parts(at, one, other, way1, way2, how, target, part))
                    {
                        open = Open(at, one, other, way1, how, target, part, eachSide, solid is not null);
                    }
                }

                // Only the angle is asked of every edge, which is quick: a solid with hundreds of faces has mostly right angles.
                foreach (var (way1, way2) in ways)
                {
                    if (through1 && Can(way1) && Leans(one, other, way1) is { } lean)
                    {
                        leaning.Add((lean, t, way1, edge, back, first, second));
                    }
                    else if (through2 && Can(way2) && Leans(other, one, way2) is { } lean2)
                    {
                        // The other face walks the edge from its other end.
                        leaning.Add((lean2, 1 - t, way2, back, edge, second, first));
                    }
                }
            }
        }

        // The sharpest first, so the first that is so in what was built is the worst of them.
        foreach (var l in leaning.OrderByDescending(l => System.Math.Round(l.Lean, 9)))
        {
            (Point3D At, (Vector3D Normal, Vector3D Into) One, (Vector3D Normal, Vector3D Into) Other)? Place(double t) => Meet(l.Edge, l.Back, l.Face, l.Beside, t, Normal);
            if (Place(l.T) is not { } place || Passes(place, l.Beside, l.Way, how, target, part, solid) is not { } deep)
            {
                continue;
            }

            // Along a curved edge the angle changes, and the worst is between the places asked: found by thirds.
            double Lean(double t) => Place(t) is { } p ? Leans(p.One, p.Other, l.Way) ?? 0 : 0;
            var (low, high) = (l.T - 0.2, l.T + 0.2);
            if (!l.Edge.IsClosed)
            {
                (low, high) = (System.Math.Max(low, 0.001), System.Math.Min(high, 0.999));
            }

            double Around(double t) => t - System.Math.Floor(t);
            for (var i = 0; i < 40; i++)
            {
                var third = (high - low) / 3;
                (low, high) = Lean(Around(low + third)) < Lean(Around(high - third)) ? (low + third, high) : (low, high - third);
            }

            var worst = Around((low + high) / 2);
            if (Lean(worst) > l.Lean + 1e-9 && Place(worst) is { } sharper && Passes(sharper, l.Beside, l.Way, how, target, part, solid) is { } deeper)
            {
                (place, deep) = (sharper, deeper);
            }

            // How far its end's own corner is from the face beside it, where the thickness is there nearly to its end.
            var far = deep < 0.9 ? (double?)null : ((Shape)l.Beside).DistanceTo(place.At + place.One.Normal * l.Way);
            past = Past(place.At, far, l.Way, how, eachSide, solid is not null, flat[l.Face] is not null && flat[l.Beside] is not null);
            break;
        }

        (string, string, string?)? meet = null;
        if (of is not Part && given is Assembly && Meeting(faces, eachSide ? thickness : Way(faces[0]), eachSide) is var (met, sure))
        {
            var (what, where) = met is { } p ? ("two walls of the surface run into each other", $" near ({F(p.X)}, {F(p.Y)}, {F(p.Z)}) mm") : ("a curved wall of the surface bends too tightly for it, or comes round to itself, so its thickness runs into itself", "");
            meet = ("swarf.thicken-walls-meet", sure ? $"The thickness is more than there is room for: {what}{where}{(met is null ? "" : ", and are joined there")}."
                    : $"The thickness may be more than there is room for: whether {what}{where} isn't known, as Kerf couldn't work it out.",
                met is null ? "Give a smaller Thickness, or make the wall's bends wider and its ends farther apart." : "Give a smaller Thickness, or move the walls of the surface apart, if they were meant to be separate.");
        }

        return new[] { open, past, meet }.OfType<(string, string, string?)>();
    }

    // Where along an edge its corner is judged.
    private static readonly double[] Judged = [0.5, 0.1, 0.9, 0.3, 0.7];

    // Two faces where they meet along an edge: each one's normal, and the way into it from the edge, square to both. Null
    // where a face has no normal, as at the point of a cone, or the two run on with no corner at all. Each face walks the edge
    // with itself on the left, seen from outside, which is how the way into it is known without measuring to it.
    private static (Point3D At, (Vector3D Normal, Vector3D Into) One, (Vector3D Normal, Vector3D Into) Other)? Meet(
        Edge edge, Edge back, Face one, Face other, double t, System.Func<Face, Point3D, Vector3D> normal)
    {
        var at = edge.PositionAt(t);
        var along = edge.TangentAt(t);
        var (n1, n2) = (normal(one, at), normal(other, at));
        return Straight(n1, n2) || Unit(n1.Cross(along)) is not { } into1 || Unit(n2.Cross(along)) is not { } into2 ? null
            : (at, (n1, into1), (n2, back.IsForward == edge.IsForward ? into2 : into2 * -1));
    }

    private static bool Straight(Vector3D n1, Vector3D n2) => n1.Dot(n2) > 0 && n1.Cross(n2).Magnitude < 1e-7;

    private static Vector3D? Unit(Vector3D v) => v.Magnitude < 1e-9 ? null : v * (1 / v.Magnitude);

    // Whether the two thicknesses part, and what was built has the gap: a place halfway between their ends.
    private static bool Parts(Point3D at, (Vector3D Normal, Vector3D Into) one, (Vector3D Normal, Vector3D Into) other, double way1, double way2, string how, Part? target, Part part)
    {
        var (up1, up2) = (one.Normal * System.Math.Sign(way1), other.Normal * System.Math.Sign(way2));
        // On the outside of the turn each face falls away from the side the other is thickened to.
        if (other.Into.Dot(up1) >= 0 || one.Into.Dot(up2) >= 0)
        {
            return false;
        }

        var between = Unit(up1 + up2) ?? one.Into * -1;
        foreach (var depth in new[] { 0.9, 0.5, 0.1 })
        {
            var q = at + between * (depth * System.Math.Abs(way1));
            if (how switch
                {
                    "new" or "join" => Outside(part, q),
                    "cut" => Within(target!, q) && Within(part, q),
                    _ => Within(target!, q) && Outside(part, q),
                })
            {
                return true;
            }
        }

        return false;
    }

    // How far the face beside it leans over a face's thickness, of 1; null where it stands clear of its end.
    private static double? Leans((Vector3D Normal, Vector3D Into) one, (Vector3D Normal, Vector3D Into) other, double way) =>
        other.Into.Dot(one.Normal) * way > 0 && other.Into.Dot(one.Into) is var lean && lean * System.Math.Abs(way) > Touching ? lean : null;

    // Whether the end of one face's thickness comes through the other face, and is in what was built: how much of the way to
    // its end it was found, or null.
    private static double? Passes((Point3D At, (Vector3D Normal, Vector3D Into) One, (Vector3D Normal, Vector3D Into) Other) place, Face beside, double way, string how, Part? target, Part part, Part? solid)
    {
        var (at, one, other) = place;
        var up = one.Normal * System.Math.Sign(way);
        var (rise, lean) = (other.Into.Dot(up), other.Into.Dot(one.Into));
        if (rise <= 1e-9 || lean <= 1e-9)
        {
            return null;
        }

        foreach (var depth in new[] { 0.9, 0.5, 0.1, 0.01 })
        {
            // The slab's end stands square to its face, and the other face leans in over it: a place between the two.
            var high = depth * System.Math.Abs(way);
            var q = at + up * high + one.Into * (high * lean / rise / 2);
            // Past the face beside it: out of the solid they are of, or into it; a surface has only its far side.
            if ((solid is null ? ((Shape)beside).DistanceTo(q) > Touching : way < 0 ? Outside(solid, q) : Within(solid, q)) &&
                how switch
                {
                    "new" => Within(part, q),
                    "join" => Within(part, q) && Outside(target!, q),
                    "cut" => Within(target!, q) && Outside(part, q),
                    _ => Within(part, q),
                })
            {
                return depth;
            }
        }

        return null;
    }

    // Where the thicknesses of two walls run into each other away from any edge between them: each face is thickened alone, and Kerf asked what
    // two of them have in common, however little of either it is. What a face between them fills with its own thickness is the
    // inside of a bend, which is filled whatever they do, so it is left out. Where Kerf can't say of two and none are found, that
    // is given instead, not Sure. No place where one face runs into itself.
    private static (Point3D? At, bool Sure)? Meeting(System.Collections.Generic.IReadOnlyList<Face> faces, double way, bool eachSide)
    {
        var reach = System.Math.Abs(way);
        var corners = faces.Select(f => f.Vertices().ToList()).ToList();
        var boxes = faces.Select(f => Boxes.Loose((Shape)f)).ToList();
        var flat = faces.Select((f, i) => Prism(f, corners[i], way, eachSide)).ToList();
        var slabs = new Part?[faces.Count];
        Part? Slab(int i) => slabs[i] ??= Checks.Ask(Made(new[] { faces[i] }, way, eachSide), out var doubtful) is var made && !doubtful && made.TryGetValue(out var slab) ? slab : null;
        bool Touch(int a, int b) => corners[a].Any(v => corners[b].Any(w => w.IsSame(v)));
        bool Near(int a, int b) => !boxes[a].TryGet(out var one) || !boxes[b].TryGet(out var other) ||
            Overlap(one.Minimum.X, one.Maximum.X, other.Minimum.X, other.Maximum.X) && Overlap(one.Minimum.Y, one.Maximum.Y, other.Minimum.Y, other.Maximum.Y) &&
            Overlap(one.Minimum.Z, one.Maximum.Z, other.Minimum.Z, other.Maximum.Z);
        bool Overlap(double low1, double high1, double low2, double high2) => low1 - reach < high2 + reach && low2 - reach < high1 + reach;
        (Point3D?, bool)? unsure = null;
        // The ways the triangles of a curved face face. Where those of a face, or of two side by side, all look one way, however
        // steeply, nothing hangs over anything else, so it can't come round to itself and nothing slower is asked.
        var ways = new System.Collections.Generic.List<Vector3D>?[faces.Count];
        System.Collections.Generic.List<Vector3D> Ways(int i) => ways[i] ??= flat[i] is var (_, sides) ? [sides[0]] : Facing(faces[i]) ?? [];
        bool Overhangs(params int[] those)
        {
            var all = those.SelectMany(Ways).ToList();
            return Unit(all.Aggregate(new Vector3D(0, 0, 0), (sum, n) => sum + n)) is not { } mean || all.Any(n => n.Dot(mean) < -1e-6);
        }

        for (var a = 0; a < faces.Count; a++)
        {
            if (flat[a] is null && Overhangs(a) && (Slab(a) is { } alone ? Crosses(alone) : null) is not false and var crosses)
            {
                if (crosses == true)
                {
                    return (null, true);
                }

                unsure ??= (null, false);
            }
        }

        for (var a = 0; a < faces.Count; a++)
        {
            for (var b = a + 1; b < faces.Count; b++)
            {
                // Two flat faces side by side meet along their edge and nowhere else; a curved one may come round to the other again.
                var touching = Touch(a, b);
                if (!Near(a, b) || Apart(flat[a], flat[b]) || touching && (flat[a] is not null && flat[b] is not null || !Overhangs(a, b)) || !touching && ((Shape)faces[a]).DistanceTo((Shape)faces[b]) >= 2 * reach - Touching)
                {
                    continue;
                }

                if (Slab(a) is not { } first || Slab(b) is not { } second)
                {
                    unsure ??= (faces[a].Center(), false);
                    continue;
                }

                var least = 1e-6 * System.Math.Min(first.Volume, second.Volume);
                var asked = Checks.Ask(first.Intersect(second), first.Shape, second.Shape);
                for (var c = 0; !touching && c < faces.Count && asked.Sure is { } so && so.Volume > least; c++)
                {
                    if (c != a && c != b && Touch(a, c) && Touch(b, c) && Slab(c) is { } between)
                    {
                        asked = Checks.Ask(so.Subtract(between), so.Shape, between.Shape);
                    }
                }

                if (asked.Sure is not { } common)
                {
                    unsure ??= (faces[a].Center(), false);
                }
                else if (common.Volume > least)
                {
                    // Beside each other, what they have in common at the edge between them is the inside of the corner.
                    var shared = corners[a].Where(v => corners[b].Any(w => w.IsSame(v))).ToList();
                    var met = common.Solids().Where(s => s.Volume > least && !shared.Any(v => ((Shape)s).DistanceTo(v.Point) < Touching)).OrderByDescending(s => s.Volume).ToList();
                    if (met.Count > 0)
                    {
                        return (met[0].Center(), true);
                    }
                }
            }
        }

        return unsure;
    }

    // Which way each triangle of a curved face faces; null where Kerf can't mesh it.
    private static System.Collections.Generic.List<Vector3D>? Facing(Face face)
    {
        if (Triangles((Shape)face) is not var (p, t))
        {
            return null;
        }

        Point3D At(int corner) => new(p[3 * t[corner]], p[(3 * t[corner]) + 1], p[(3 * t[corner]) + 2]);
        return Enumerable.Range(0, t.Length / 3).Select(i => Unit((At((3 * i) + 1) - At(3 * i)).Cross(At((3 * i) + 2) - At(3 * i)))).OfType<Vector3D>().ToList();
    }

    // Whether one face's thickness runs into itself, which Kerf calls valid: by the triangles of its outside. Null where that
    // can't be told.
    private static bool? Crosses(Part slab) => Triangles(slab.Shape) is var (p, t) && MeshCheck.Crossings(p, t, System.Threading.CancellationToken.None) is { } count ? count > 0 : null;

    /// <summary>A shape's triangles, its points made one; null where Kerf can't mesh it. <paramref name="within"/>, where given, is how far
    /// they may stand off it, for a finer look.</summary>
    public static (double[] P, int[] T)? Triangles(Shape shape, double? within = null)
    {
        // Kerf's own tolerances come of the shape's box, so where that isn't known the mesh would be too coarse to tell by.
        if (!Boxes.Loose(shape).IsKnown)
        {
            return null;
        }

        Kerf.Modeling.ViewerMesh mesh;
        try
        {
            mesh = within is { } near ? shape.Triangulate(near, null, false) : shape.Triangulate();
        }
        catch (System.Exception e) when (KerfFaults.Catches(e, asWas: false, out var threw))
        {
            KerfFaults.Caught(e, threw, "a mesh, to see whether a thickness runs into itself");
            return null;
        }

        var points = new System.Collections.Generic.List<double>();
        var triangles = new System.Collections.Generic.List<int>();
        foreach (var face in mesh.Faces)
        {
            var first = points.Count / 3;
            foreach (var x in face.NodePositions.Span)
            {
                points.Add(x);
            }

            foreach (var corner in face.Triangles.Span)
            {
                triangles.Add(first + corner);
            }
        }

        return MeshCheck.Weld([.. points], [.. triangles]);
    }

    // The thickness of a flat face with straight edges, by its corners and the ways its sides face; null for any other face.
    private static (System.Collections.Generic.List<Point3D> Corners, System.Collections.Generic.List<Vector3D> Sides)? Prism(
        Face face, System.Collections.Generic.IReadOnlyList<Vertex> corners, double way, bool eachSide)
    {
        if (!face.TryGetPlane(out _) || face.Edges().Any(e => !e.TryGetCurve(out var curve, out _) || curve.Kind != CurveKind.Line))
        {
            return null;
        }

        var normal = face.NormalAt();
        var sides = face.Edges().Select(e => Unit(normal.Cross(e.TangentAt(0.5)))).OfType<Vector3D>().Prepend(normal).ToList();
        return (corners.SelectMany(v => new[] { v.Point + normal * (eachSide ? -way : 0), v.Point + normal * way }).ToList(), sides);
    }

    // Whether two such thicknesses are certainly apart: all of one is past all of the other, square to a side of either. This only
    // saves asking Kerf, so whatever it can't tell is asked.
    private static bool Apart((System.Collections.Generic.List<Point3D> Corners, System.Collections.Generic.List<Vector3D> Sides)? one,
        (System.Collections.Generic.List<Point3D> Corners, System.Collections.Generic.List<Vector3D> Sides)? other)
    {
        if (one is not var (corners1, sides1) || other is not var (corners2, sides2))
        {
            return false;
        }

        foreach (var side in sides1.Concat(sides2))
        {
            double Along(Point3D p) => (p - Point3D.Origin).Dot(side);
            if (corners1.Max(Along) <= corners2.Min(Along) + Touching || corners2.Max(Along) <= corners1.Min(Along) + Touching)
            {
                return true;
            }
        }

        return false;
    }

    // Kerf can't always decide; a place it can't decide is no evidence either way, and the next is asked.
    private static bool Within(Part part, Point3D q) => Inside(part, q) == true;

    private static bool Outside(Part part, Point3D q) => Inside(part, q) == false;

    private static bool? Inside(Part part, Point3D q)
    {
        try
        {
            return part.IsInside(q, Touching);
        }
        catch (ModelingException)
        {
            return null;
        }
    }

    private static (string, string, string?) Open(Point3D at, (Vector3D Normal, Vector3D Into) one, (Vector3D Normal, Vector3D Into) other, double way, string how, Part? target, Part part, bool eachSide, bool ofSolid)
    {
        var turn = System.Math.Atan2(one.Normal.Cross(other.Normal).Magnitude, one.Normal.Dot(other.Normal)) * 180 / System.Math.PI;
        var pieces = part.Solids().Count;
        var left = how switch
        {
            "cut" => "a rib is left standing along the corner",
            "new" => "a gap is left along the outside of the corner",
            _ => "a groove is left along the outside of the corner",
        };
        return ("swarf.thicken-corner-open",
            $"The faces turn by {F(turn)}° at ({F(at.X)}, {F(at.Y)}, {F(at.Z)}) mm. Each is thickened square to itself, so {left}{(turn < 1 ? $", {F(2 * System.Math.Abs(way) * System.Math.Sin(turn * System.Math.PI / 360))} mm wide at the most" : "")}" +
            (pieces > (target?.Solids().Count ?? 1) ? $", and the result is {pieces} separate solids." : "."),
            turn < 1 ? "If you drew these faces, draw them so that one runs on into the other with no corner (tangent), or as one face." + (ofSolid ? " The sides of text can't be redrawn: to grow them, Offset the text and extrude that." : "")
                : !ofSolid ? $"{(eachSide ? "Choose Out or In for the Direction, whichever is the inside of the corner" : "Thicken it the other way, to the inside of the corner")}, if every corner turns that way; or round the corners in the curves the surface goes through."
                : $"Round the corner first with a Fillet{(eachSide ? " of a larger radius than the thickness" : "")}, and thicken its rounded face too: smooth faces leave no gap.");
    }

    private static (string, string, string?) Past(Point3D at, double? far, double way, string how, bool eachSide, bool ofSolid, bool flat) =>
        ("swarf.thicken-corner-past",
            $"The {(ofSolid ? "solid" : "surface")} has a corner sharper than a right angle at ({F(at.X)}, {F(at.Y)}, {F(at.Z)}) mm. A face is thickened square to itself, so the end of its thickness comes out through the face beside it{(far is { } mm ? $", by {F(mm)} mm there" : "")}.",
            // To both sides, either way out would lose or bury the other half; a surface has no solid to keep it to.
            (eachSide || !ofSolid ? "" : how, way < 0) switch
            {
                ("new", true) => "To keep only what is inside the solid, try Intersect for the Result, with the solid as its Target." + (flat ? "" : " At a curved face it may not work, and then it says so."),
                ("new", false) => "Try Join for the Result, with the solid as its Target: what runs into the solid is then part of it.",
                _ => null,
            });

    // A figure as a maker reads it: four places, and one too small for them in full enough to be told from nothing.
    private static string F(double x) => /*<*/Values.InWords.Figure(x, /*>*/(System.Math.Abs(x) < 5e-5 ? System.Math.Abs(x) < 1e-6 ? "0" : x.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)
        : x.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture))/*<*/, 4)/*>*/;
    // </exported>
}
