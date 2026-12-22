// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever it thickens faces: so the node and the exported code warn of a corner by the very same
// code. It uses only Kerf and System, with names written in full where the exported file has no using for them.
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// What Thicken's faces make where they meet at a corner. Kerf thickens each face square to itself and joins them, so on the
/// outside of a corner the thicknesses part and leave a gap, and on the inside of one sharper than a right angle each runs on
/// past the other face. Kerf calls either valid and says nothing, so Swarf warns. The faces' normals say only where to look:
/// whether to warn is judged by the solid that was built, so faces a hair off tangent are caught and exact ones are not.
/// </summary>
public static class ThickenedFaces
{
    /// <summary>The warning of thicknesses that part on the outside of a corner, leaving a gap, a groove or a rib.</summary>
    public const string CornerOpen = "swarf.thicken-corner-open";

    /// <summary>The warning of a thickness whose end comes out through the face beside it, at a sharp corner.</summary>
    public const string CornerPast = "swarf.thicken-corner-past";

    // <exported>
    // What Kerf's own classifier takes as on a solid: a gap narrower than this isn't one.
    private const double Touching = 1e-6;

    /// <summary>Faces thickened into a new solid, a corner that came out wrong kept as a warning.</summary>
    /// <param name="given">A sketch, faces, or faces with the shape they are of.</param>
    /// <param name="of">The shape the faces are of; null for a sketch, whose faces lie flat, or where <paramref name="given"/> says it.</param>
    public static Part New(object given, ModelShape? of, double thickness, bool eachSide) => Combined("new", null, given, of, thickness, eachSide, null);

    /// <summary>Faces thickened and combined with a target (<paramref name="how"/>: join, cut or intersect).</summary>
    public static Part Combined(string how, Part? target, object given, ModelShape? of, double thickness, bool eachSide, System.Func<Part, Part, string, Part>? combine)
    {
        var faces = (given switch
        {
            Sketch sketch => sketch.Faces(),
            System.ValueTuple<ModelShape, ShapeList<Face>> carried => carried.Item2,
            _ => (System.Collections.Generic.IEnumerable<Face>)given,
        }).ToList();
        of ??= given is System.ValueTuple<ModelShape, ShapeList<Face>> tuple ? tuple.Item1 : null;
        var made = Warned.Kept(Kerf.Modeling.Operations.Thicken(faces, thickness, new ModelThickenOptions { BothDirections = eachSide })).Value;
        var part = combine is null ? made : combine(target!, made, "thickening");
        foreach (var (code, said, _) in of is null ? [] : Corners(faces, of, thickness, eachSide, how, target, part))
        {
            Warned.Add(code, said);
        }

        return part;
    }

    /// <summary>What to warn of at the corners of faces thickened: at most one of each kind, at the first corner it is found.</summary>
    /// <param name="part">What the thickening made, combined with the target where there is one.</param>
    public static System.Collections.Generic.IEnumerable<(string Code, string Said, string? Try)> Corners(
        System.Collections.Generic.IReadOnlyList<Face> faces, ModelShape of, double thickness, bool eachSide, string how, Part? target, Part part)
    {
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

        double[] ways = eachSide ? [thickness, -thickness] : [thickness];
        // What is cut or kept of the very solid the faces are of is inside it, and what is joined to it is outside.
        var solid = of as Part;
        var kept = target is not null && solid is not null && target.IsSame(solid);
        ways = [.. ways.Where(w => !kept || (w < 0 ? how == "join" : how != "join"))];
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
            var (through1, through2) = (solid is not null && ways.Length > 0 && p1 && !(eachSide && p2), solid is not null && ways.Length > 0 && p2 && !(eachSide && p1));
            if (!(p1 && p2 && open is null) && !through1 && !through2 || edge.Length < Touching)
            {
                continue;
            }

            foreach (var t in Judged)
            {
                if (Meet(edge, back, first, second, t, Normal) is not var (at, one, other))
                {
                    continue;
                }

                foreach (var way in eachSide ? new[] { thickness, -thickness } : [thickness])
                {
                    if (open is null && p1 && p2 && Parts(at, one, other, way, how, target, part))
                    {
                        open = Open(at, one, other, way, how, target, part, eachSide);
                    }
                }

                // Only the angle is asked of every edge, which is quick: a solid with hundreds of faces has mostly right angles.
                foreach (var way in ways)
                {
                    if (through1 && Leans(one, other, way) is { } lean)
                    {
                        leaning.Add((lean, t, way, edge, back, first, second));
                    }
                    else if (through2 && Leans(other, one, way) is { } lean2)
                    {
                        // The other face walks the edge from its other end.
                        leaning.Add((lean2, 1 - t, way, back, edge, second, first));
                    }
                }
            }
        }

        // The sharpest first, so the first that is so in what was built is the worst of them.
        foreach (var l in leaning.OrderByDescending(l => System.Math.Round(l.Lean, 9)))
        {
            (Point3D At, (Vector3D Normal, Vector3D Into) One, (Vector3D Normal, Vector3D Into) Other)? Place(double t) => Meet(l.Edge, l.Back, l.Face, l.Beside, t, Normal);
            if (Place(l.T) is not { } place || Passes(place, l.Way, how, target, part, solid!) is not { } deep)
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
            if (Lean(worst) > l.Lean + 1e-9 && Place(worst) is { } sharper && Passes(sharper, l.Way, how, target, part, solid!) is { } deeper)
            {
                (place, deep) = (sharper, deeper);
            }

            // How far its end's own corner is from the face beside it, where the thickness is there nearly to its end.
            var far = deep < 0.9 ? (double?)null : ((Shape)l.Beside).DistanceTo(place.At + place.One.Normal * l.Way);
            past = Past(place.At, far, l.Way, how, eachSide, flat[l.Face] is not null && flat[l.Beside] is not null);
            break;
        }

        return new[] { open, past }.OfType<(string, string, string?)>();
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
    private static bool Parts(Point3D at, (Vector3D Normal, Vector3D Into) one, (Vector3D Normal, Vector3D Into) other, double way, string how, Part? target, Part part)
    {
        var (up1, up2) = (one.Normal * System.Math.Sign(way), other.Normal * System.Math.Sign(way));
        // On the outside of the turn the other face falls away from this one's side.
        if (other.Into.Dot(up1) >= 0)
        {
            return false;
        }

        var between = Unit(up1 + up2) ?? one.Into * -1;
        foreach (var depth in new[] { 0.9, 0.5, 0.1 })
        {
            var q = at + between * (depth * System.Math.Abs(way));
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
    private static double? Passes((Point3D At, (Vector3D Normal, Vector3D Into) One, (Vector3D Normal, Vector3D Into) Other) place, double way, string how, Part? target, Part part, Part solid)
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
            if ((way < 0 ? Outside(solid, q) : Within(solid, q)) &&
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

    private static (string, string, string?) Open(Point3D at, (Vector3D Normal, Vector3D Into) one, (Vector3D Normal, Vector3D Into) other, double way, string how, Part? target, Part part, bool eachSide)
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
            $"The faces turn by {F(turn)}° at ({F(at.X)}, {F(at.Y)}, {F(at.Z)}). Each is thickened square to itself, so {left}{(turn < 1 ? $", {F(2 * System.Math.Abs(way) * System.Math.Sin(turn * System.Math.PI / 360))} mm wide at the most" : "")}" +
            (pieces > (target?.Solids().Count ?? 1) ? $", and the result is {pieces} separate solids." : "."),
            turn < 1 ? "If you drew these faces, draw them so that one runs on into the other with no corner (tangent), or as one face. The sides of text can't be redrawn: to grow them, Offset the text and extrude that."
                : $"Round the corner first with a Fillet{(eachSide ? " of a larger radius than the thickness" : "")}, and thicken its rounded face too: smooth faces leave no gap.");
    }

    private static (string, string, string?) Past(Point3D at, double? far, double way, string how, bool eachSide, bool flat) =>
        ("swarf.thicken-corner-past",
            $"The solid has a corner sharper than a right angle at ({F(at.X)}, {F(at.Y)}, {F(at.Z)}). A face is thickened square to itself, so the end of its thickness comes out through the face beside it{(far is { } mm ? $", by {F(mm)} mm there" : "")}.",
            // To both sides, either way out would lose or bury the other half.
            (eachSide ? "" : how, way < 0) switch
            {
                ("new", true) => "To keep only what is inside the solid, try Intersect for the Result, with the solid as its Target." + (flat ? "" : " At a curved face it may not work, and then it says so."),
                ("new", false) => "Try Join for the Result, with the solid as its Target: what runs into the solid is then part of it.",
                _ => null,
            });

    // A figure as a maker reads it: four places, and one too small for them in full enough to be told from nothing.
    private static string F(double x) => (System.Math.Abs(x) < 5e-5 ? System.Math.Abs(x) < 1e-6 ? "0" : x.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)
        : x.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture));
    // </exported>
}
