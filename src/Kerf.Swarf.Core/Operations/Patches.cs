using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Imports;
using static Kerf.Modeling.Operations;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of a Patch and an Enclose (docs/kerf-features.md, step 14) as one piece of code, which the nodes run and the C#
/// export writes into the class it exports (C9: it runs without Swarf), so the graph and the code can't disagree. Between the
/// markers only Kerf, System and LINQ are used, and every type is written as the exported file's usings find it.
/// <para>
/// The surface and the sewing are Kerf's. What is Swarf's: how close a patch must be; which side it faces; that one which
/// folds, or swells far past its loop, is said to, as Kerf checks only some of its patches for a fold; and where and how wide a
/// gap is that keeps faces from closing, as Kerf gives only the edges round it.
/// </para>
/// </summary>
public static class Patches
{
    // <exported>
    // Kerf holds a patch to the least of this and a hundred-thousandth of its loop's size, so given no limit of its own it goes by
    // the size alone: 0.0003 mm for a loop 30 mm across, a millimetre for one of 100 m.
    private const double NoLimit = 1e6;

    // Off its loop by more than this, it is said to be: less than any printer or mill can show.
    private const double Noticed = 0.001;

    // How far past its loop a patch may swell, as a share of the loop's width, before it is said to: a half ball is half.
    private const double Swell = 0.75;

    /// <summary>A patch, and what is said of it.</summary>
    /// <param name="Rise">How far it rises past its loop, straight out from it, whether to a point it goes through or not.</param>
    public sealed record Patched(Shell Shell, PatchReport Report, double Rise, System.Collections.Generic.IReadOnlyList<(string Code, string Said, string Try)> Said);

    /// <summary>A patch as the exported code makes it, what Swarf warns of kept.</summary>
    /// <param name="edgesOff">Which items of the List of edges are off, counted from 1.</param>
    /// <param name="facesOff">The same, of the faces it carries on.</param>
    public static Assembly Patching(object edges, object? faces = null, System.Collections.IEnumerable? points = null, double seconds = 20, int[]? edgesOff = null, int[]? facesOff = null)
    {
        var made = Filled(edges, faces, points, seconds);
        foreach (var (code, said, _) in made.Said)
        {
            Warned.Add(code, said);
        }

        foreach (var off in new[] { ItemsOff("edges", edgesOff ?? [], "patch"), ItemsOff("faces to carry on", facesOff ?? [], "patch") }.OfType<string>())
        {
            Warned.Add("swarf.patch-item-off", off);
        }

        return new Assembly((Shape)made.Shell);
    }

    /// <summary>What is said of a List's items that are off, or null where none is.</summary>
    public static string? ItemsOff(string input, System.Collections.Generic.IReadOnlyList<int> items, string made) => items.Count == 0 ? null
        : items.Count == 1 ? $"Item {items[0]} of the list of {input} is off, so the {made} was made without it."
        : $"Items {string.Join(", ", items.Take(items.Count - 1))} and {items[^1]} of the list of {input} are off, so the {made} was made without them.";

    /// <summary>The surface across a loop of edges: tangent to faces beside it, and through points, where asked.</summary>
    public static Patched Filled(object edges, object? faces, System.Collections.IEnumerable? points, double seconds)
    {
        var loop = new System.Collections.Generic.List<Edge>();
        foreach (var edge in EdgesOf(edges, null))
        {
            // One picked twice is one edge; one of no length (a sphere's pole) adds nothing to the loop.
            if (edge.Length > 1e-9 && !loop.Any(e => e.IsSame(edge)))
            {
                loop.Add(edge);
            }
        }

        if (loop.Count == 0)
        {
            throw new Refused("swarf.patch-no-edges", "There are no edges to fill.", "Pick the edges round the gap: every one, so that they join end to end and come back to where they start.");
        }

        var beside = faces is null ? [] : FacesOf(faces, null).Select(f => f.Face).ToList();
        if (faces is not null && beside.Count == 0)
        {
            throw new Refused("swarf.patch-no-faces", "The patch is to carry on faces, and none is chosen.", "Pick the faces beside the loop; or set Beside the loop to Free.");
        }

        var through = (points?.Cast<object>() ?? []).Select((p, n) => p switch
        {
            Vector3D v => new Point3D(v.X, v.Y, v.Z),
            Point3D q => q,
            _ => throw new Refused("swarf.wrong-argument", $"Through points takes points alone, and item {n + 1} is not one.", "Take it out of the list."),
        }).ToList();
        for (var a = 0; a < through.Count; a++)
        {
            for (var b = 0; b < a; b++)
            {
                if (through[a].DistanceTo(through[b]) < 1e-6)
                {
                    throw new Refused("swarf.patch-point-twice", $"Points {b + 1} and {a + 1} are the same place, {P(through[a])}.", "Take one of them out.");
                }
            }
        }

        var tangent = beside.Where((f, n) => !beside.Take(n).Any(g => g.IsSame(f))).ToList();
        var result = Near(loop, tangent, through, 0, System.Diagnostics.Stopwatch.StartNew(), seconds);
        if (!result.TryGetValue(out var patch))
        {
            if (result.Error is { Code.Value: "modeling.patch-not-closed" } open && Loose(loop) is var (gap, at, to))
            {
                throw new Refused("swarf.patch-open", $"The edges don't close into a loop: one ends at {P(at)}, and the nearest end of another is {F(gap)} mm away, at {P(to)}.",
                    gap > 0.01 ? "Pick every edge round the gap, or draw the one that is missing; for a loop across several solids, put the edges of each in a List."
                        : "Move or draw the edges so that their ends meet exactly.") { Detail = open.Message };
            }

            throw new KerfRefused(result.Diagnostics);
        }

        // How far it is off its loop is always said, as a figure, so Kerf's own warning of it (at a ten-thousandth of a hair) isn't repeated.
        const string raised = "modeling.patch-tolerance-raised";
        Warned.Keep(result.Diagnostics.Where(d => d.Code.Value != raised));
        var face = patch.Faces()[0];
        var said = new System.Collections.Generic.List<(string, string, string)>();
        var inside = result.Diagnostics.Where(d => d.Code.Value == raised).SelectMany(d => d.Values).Where(v => v.Name == "inside").Select(v => v.Value).DefaultIfEmpty(0).Max();
        if (System.Math.Max(patch.Report.Deviation, inside) > Noticed)
        {
            said.Add(("swarf.patch-off", $"The patch is up to {F(patch.Report.Deviation)} mm off its edges{(inside > patch.Report.Deviation ? $", and may be {F(inside)} mm from its true shape inside them" : "")}: as near as Kerf could make it.",
                "If that matters, fill the loop in smaller parts, each with four sides or fewer."));
        }

        var rise = 0.0;
        var flat = patch.Report.Construction == PatchConstruction.Plane;
        var (way, corners, triangles) = flat ? (face.NormalAt(), [], null) : Seen(face);
        if (triangles is var (nodes, corner))
        {
            if (MeshCheck.Crossings(nodes, corner, System.Threading.CancellationToken.None) is > 0)
            {
                throw new Refused("swarf.patch-crosses", "The patch would pass through itself, so it was refused.", "The loop is too twisted for one surface: fill it in parts, with an edge drawn across it between them.");
            }

            var rims = loop.SelectMany(e => Enumerable.Range(0, 17).Select(k => e.PositionAt(k / 16.0))).ToList();
            if (way is not { } out1)
            {
                // Seen straight on the loop has no inside: it crosses itself there, so nothing can be told of a fold from its shadow.
            }
            else
            {
                // Kerf tells a fold of its other patches itself. Seen straight on to the loop, the surface then faces both ways.
                if (patch.Report.Construction is PatchConstruction.Coons or PatchConstruction.Variational && Facing(nodes, corner).Any(n => n.Dot(out1) < -0.02))
                {
                    said.Add(("swarf.patch-folds", "The patch folds back over itself, as seen straight on to its loop, so it reaches outside its edges or doubles over inside them.",
                        "A loop with a corner that turns inwards does this. Fill it in parts, with an edge drawn across from that corner."));
                }

                double Along(Point3D p) => (p - rims[0]).Dot(out1);
                var held = rims.Concat(through).ToList();
                // The triangles' corners may miss the top of it by a little, where a point is.
                rise = System.Math.Max(corners.Concat(through).Max(Along) - rims.Max(Along), rims.Min(Along) - corners.Concat(through).Min(Along));
                var past = System.Math.Max(corners.Max(Along) - held.Max(Along), held.Min(Along) - corners.Min(Along));
                var middle = Middle(rims);
                var width = 2 * rims.Max(p => p.DistanceTo(middle));
                var swells = System.Math.Max(past, corners.Max(p => p.DistanceTo(middle)) - held.Max(p => p.DistanceTo(middle)));
                if (swells > Swell * width)
                {
                    said.Add(("swarf.patch-swells", $"The patch swells {F(swells)} mm past its loop, which is {F(width)} mm across{(beside.Count > 0 ? ", to carry on the faces beside it" : "")}.",
                        beside.Count > 0 ? "If that isn't meant, add a point under Through points to hold it in, or set Beside the loop to Free." : "If that isn't meant, add a point under Through points to hold it in."));
                }
            }
        }
        else if (!flat)
        {
            said.Add(("swarf.patch-not-checked", "Swarf couldn't look the patch over for folds.", "Look it over in the view before using it."));
        }

        // Which side it faces is Swarf's to say, as Thicken's Out and Split's Top go by it: the side the faces it carries on do; else up,
        // else towards +X, else +Y, as an axis taken from geometry points.
        var with = patch.Report.Edges.Where(e => e.TangentTo is not null).Sum(e => face.NormalAt(e.Boundary.PositionAt(0.5)).Dot(e.TangentTo!.Value.NormalAt(e.Boundary.PositionAt(0.5))));
        var turned = with != 0 ? with < 0 : way is { } n && !Up(n);
        return new Patched(Shell.Create([turned ? face.Reversed() : face]), patch.Report, System.Math.Max(rise, 0), said);
    }

    // The coarsest patch that is near enough. The finest Kerf can make comes nearest, but Kerf takes 15 s to enclose one that it takes
    // 0.3 s for where it is coarser, so each finer one is made only where the one before was refused for how near it came.
    private static global::Kerf.Result<Patch> Near(System.Collections.Generic.List<Edge> loop, System.Collections.Generic.List<Face> tangent, System.Collections.Generic.List<Point3D> through, int step, System.Diagnostics.Stopwatch clock, double seconds)
    {
        (int Degree, int Segments)[] fineness = [(8, 30), (12, 60), (16, 60), (25, 60)];
        var made = Patch.Make(loop.Cast<IShape>(), new PatchOptions
        {
            TangentTo = [.. tangent], Points = [.. through], Tolerance = NoLimit, AngularTolerance = Angle.FromDegrees(0.1),
            MaxDegree = fineness[step].Degree, MaxSegments = fineness[step].Segments,
            Timeout = System.TimeSpan.FromSeconds(System.Math.Max(1e-6, seconds - clock.Elapsed.TotalSeconds)),
        });
        return step < fineness.Length - 1 && made.Error is { Code.Value: "modeling.patch-inexact" or "modeling.patch-not-tangent" } ? Near(loop, tangent, through, step + 1, clock, seconds) : made;
    }

    private static bool Up(Vector3D n) => System.Math.Abs(n.Z) > 1e-6 ? n.Z > 0 : System.Math.Abs(n.X) > 1e-6 ? n.X > 0 : n.Y >= 0;

    // The way a surface faces on the whole, by its triangles: the way its loop is seen straight on from, whatever the surface does between.
    // Null where the loop, seen so, encloses next to nothing. With its triangles, and their corners; none where Kerf can't mesh it.
    private static (Vector3D? Way, System.Collections.Generic.IReadOnlyList<Point3D> Corners, (double[] P, int[] T)? Triangles) Seen(Face face)
    {
        if (ThickenedFaces.Triangles((Shape)face) is not var (p, t))
        {
            return (null, [], null);
        }

        var corners = Enumerable.Range(0, p.Length / 3).Select(i => new Point3D(p[3 * i], p[(3 * i) + 1], p[(3 * i) + 2])).ToList();
        var (sum, all) = (new Vector3D(0, 0, 0), 0.0);
        for (var i = 0; i < t.Length; i += 3)
        {
            var area = (corners[t[i + 1]] - corners[t[i]]).Cross(corners[t[i + 2]] - corners[t[i]]);
            (sum, all) = (sum + area, all + area.Magnitude);
        }

        return (sum.Magnitude > 0.05 * all ? sum * (1 / sum.Magnitude) : null, corners, (p, t));
    }

    private static System.Collections.Generic.IEnumerable<Vector3D> Facing(double[] p, int[] t)
    {
        Point3D At(int corner) => new(p[3 * t[corner]], p[(3 * t[corner]) + 1], p[(3 * t[corner]) + 2]);
        return Enumerable.Range(0, t.Length / 3).Select(i => (At((3 * i) + 1) - At(3 * i)).Cross(At((3 * i) + 2) - At(3 * i))).Where(n => n.Magnitude > 0).Select(n => n * (1 / n.Magnitude));
    }

    // The end of an edge that is furthest from the end of any other, how far, and that other; none where there is only one end.
    private static (double Gap, Point3D At, Point3D To)? Loose(System.Collections.Generic.IReadOnlyList<Edge> loop)
    {
        var ends = loop.SelectMany(e => new[] { e.StartPoint(), e.EndPoint() }).ToList();
        return ends.Count < 2 ? null : ends.Select((p, i) => ends.Where((_, j) => j != i).Select(q => (Gap: p.DistanceTo(q), At: p, To: q)).MinBy(g => g.Gap)).MaxBy(g => g.Gap);
    }

    // The edges of what was given: edges picked, a sketch's or a curve's, a surface's open boundary, or those of every item of a list.
    private static System.Collections.Generic.IEnumerable<Edge> EdgesOf(object given, int? item) => given switch
    {
        System.ValueTuple<ModelShape, ShapeList<Edge>> picked => picked.Item2,
        Assembly surface => Surfaces.BoundaryOf(surface.Shells()[0]),
        Sketch sketch => sketch.Edges(),
        Curve curve => curve.Edges(),
        System.Collections.Generic.IEnumerable<Edge> edges => edges,
        System.Collections.Generic.IEnumerable<Curve> curves => curves.SelectMany(c => c.Edges()),
        not ModelShape and System.Collections.IEnumerable items and not string => items.Cast<object>().SelectMany((x, n) => EdgesOf(x, item ?? n + 1)),
        _ => throw new Refused("swarf.wrong-argument", $"Edges needs edges to fill: edges picked, a sketch, a curve or a surface{(item is { } n ? $"; item {n} of the list is none of them" : "")}.",
            "Pick the edges of the solid with A selector, not the solid itself."),
    };

    /// <summary>The faces of what was given, each with the item of the list it is of, counted from 1 (0 where there is no list).</summary>
    public static System.Collections.Generic.IEnumerable<(Face Face, int Item)> FacesOf(object given, int? item) => given switch
    {
        System.ValueTuple<ModelShape, ShapeList<Face>> picked => picked.Item2.Select(f => (f, item ?? 0)),
        Assembly surface => surface.Faces().Select(f => (f, item ?? 0)),
        Sketch sketch when sketch.Faces().Count > 0 => sketch.Faces().Select(f => (f, item ?? 0)),
        System.Collections.Generic.IEnumerable<Face> faces => faces.Select(f => (f, item ?? 0)),
        not ModelShape and not System.Collections.Generic.IEnumerable<Edge> and System.Collections.IEnumerable items and not string => items.Cast<object>().SelectMany((x, n) => FacesOf(x, item ?? n + 1)),
        _ => throw new Refused("swarf.wrong-argument", $"Faces needs faces, surfaces, or sketches of closed shapes{(item is { } n ? $"; item {n} of the list is none of them" : "")}.",
            given is Part ? "Pick the faces of the solid that are wanted, with A selector, not the solid itself." : "Give faces picked on a solid, a surface, or a sketch of a closed shape."),
    };

    /// <summary>The solid that faces enclose, as the exported code makes it.</summary>
    public static Part Enclosing(object faces, int[]? facesOff = null)
    {
        var result = Enclosed(faces);
        if (!result.IsSuccess)
        {
            throw new KerfRefused(result.Diagnostics);
        }

        var made = Warned.Kept(result).Value;
        if (ItemsOff("faces", facesOff ?? [], "solid") is { } off)
        {
            Warned.Add("swarf.enclose-item-off", off);
        }

        return made;
    }

    /// <summary>The solid that faces enclose, joined edge to edge: Kerf's Enclose. Whatever keeps them from closing is refused, saying where.</summary>
    public static global::Kerf.Result<Part> Enclosed(object given)
    {
        var faces = new System.Collections.Generic.List<(Face Face, int Item)>();
        foreach (var next in FacesOf(given, null))
        {
            // The same face picked twice, by two selectors that share it, is one face.
            if (!faces.Any(f => f.Face.IsSame(next.Face)))
            {
                faces.Add(next);
            }
        }

        if (faces.Count == 0)
        {
            throw new Refused("swarf.enclose-no-faces", "There are no faces to enclose with.", "Put the surfaces, sketches and picked faces that close round the solid in the list.");
        }

        for (var a = 0; a < faces.Count; a++)
        {
            for (var b = 0; b < a; b++)
            {
                if (Doubled(faces[a].Face, faces[b].Face))
                {
                    throw new Refused("swarf.enclose-twice", $"Two of the faces lie one on the other, round {P(faces[a].Face.Center())}{Items(faces[b].Item, faces[a].Item)}, so which one closes the solid can't be told.",
                        "Take one of them out. Two solids that touch each have a face there.");
                }
            }
        }

        var result = Enclose(faces.Select(f => (IShape)f.Face));
        if (result.Error is { Code.Value: "modeling.enclose-open" } open)
        {
            var (said, tryThis) = Gaps([.. open.Shapes.SelectMany(s => s.Edges())], faces);
            throw new Refused("swarf.enclose-open", said, tryThis) { Detail = open.Message };
        }

        return !result.IsSuccess || result.Value.Volume > 0 ? result
            : throw new Refused("swarf.enclose-inside-out", "The faces closed into a solid that is inside out, so it was refused.", "Please report it, with the file.");
    }

    private static string Items(int a, int b) => a == 0 || b == 0 ? "" : a == b ? $" (item {a} of the list)" : $" (items {a} and {b} of the list)";

    // Whether two faces lie one on the other all over: of one area and one middle, and places across each on the other.
    private static bool Doubled(Face a, Face b)
    {
        var size = System.Math.Sqrt(a.Area);
        if (System.Math.Abs(a.Area - b.Area) > 1e-6 * a.Area || a.Center().DistanceTo(b.Center()) > 1e-6 * System.Math.Max(1, size))
        {
            return false;
        }

        return a.Edges().SelectMany(e => new[] { 0.0, 0.3, 0.7 }.Select(k => e.PositionAt(k))).Concat(from u in new[] { 0.2, 0.5, 0.8 } from v in new[] { 0.2, 0.5, 0.8 } select a.PositionAt(u, v) into p where a.IsInside(p, 1e-6) select p)
            .All(p => ((Shape)b).DistanceTo(p) < 1e-5);
    }

    // What to say of the edges that only one face has. A gap is where an edge runs close beside another face's all its length; the rest
    // are round an opening, where a face is missing, or round a face that joins no other.
    private static (string Said, string Try) Gaps(System.Collections.Generic.IReadOnlyList<Edge> free, System.Collections.Generic.IReadOnlyList<(Face Face, int Item)> faces)
    {
        const double same = 2e-6;
        static Point3D[] Along(Edge e) => [.. Enumerable.Range(0, 9).Select(k => e.PositionAt(k / 8.0))];
        var runs = free.Where(e => e.Length > 1e-9).Select(Along).ToList();
        var rims = faces.Select(f => f.Face.Edges().Where(e => e.Length > 1e-9).ToList()).ToList();
        // Which of the faces given an edge is of: the one with an edge there.
        var of = runs.Select(r => Enumerable.Range(0, faces.Count).MinBy(f => rims[f].Select(e => ((Shape)e).DistanceTo(r[4]) + ((Shape)e).DistanceTo(r[2])).DefaultIfEmpty(double.MaxValue).Min())).ToList();
        var edges = free.Where(e => e.Length > 1e-9).ToList();
        (double Wide, Point3D At)? gap = null;
        var close = new bool[runs.Count];
        for (var i = 0; i < runs.Count; i++)
        {
            var others = Enumerable.Range(0, runs.Count).Where(j => of[j] != of[i]).ToList();
            if (others.Count == 0)
            {
                continue;
            }

            var (wide, at) = runs[i].Select(p => (others.Min(j => ((Shape)edges[j]).DistanceTo(p)), p)).MaxBy(w => w.Item1);
            if (wide < 0.25 * edges[i].Length && wide > 0)
            {
                close[i] = true;
                gap = gap is { } widest && widest.Wide >= wide ? gap : (wide, at);
            }
        }

        // A face none of whose edges met another's.
        var alone = faces.Count == 1 ? [] : Enumerable.Range(0, faces.Count).Where(f => rims[f].Count > 0 &&
            rims[f].All(e => runs.Where((_, i) => of[i] == f && !close[i]).Any(r => r.All(p => ((Shape)e).DistanceTo(p) < same)) )).ToList();
        if (alone.Count == faces.Count)
        {
            alone = [];
        }

        var openings = new System.Collections.Generic.List<System.Collections.Generic.List<Point3D>>();
        foreach (var (run, i) in runs.Select((r, i) => (r, i)).Where(x => !close[x.i] && !alone.Contains(of[x.i])))
        {
            var joined = openings.Where(o => o.Any(p => p.DistanceTo(run[0]) < same || p.DistanceTo(run[^1]) < same)).ToList();
            openings.RemoveAll(joined.Contains);
            openings.Add([.. joined.SelectMany(o => o), .. run]);
        }

        var said = new System.Collections.Generic.List<string>();
        if (gap is var (width, place))
        {
            said.Add($"There is a gap between two of them up to {F(width)} mm wide, near {P(place)}.");
            // The ends of the gap itself, where a third face stops at it.
            openings.RemoveAll(o => Across(o) < 3 * width);
        }

        if (openings.Count > 0)
        {
            var (across, middle) = openings.Select(o => (Across(o), Middle(o))).MaxBy(o => o.Item1);
            said.Add(openings.Count == 1 ? $"There is an opening {F(across)} mm across, round {P(middle)}." : $"There are {openings.Count} openings, the widest {F(across)} mm across, round {P(middle)}.");
        }

        if (alone.Count > 0)
        {
            said.Add($"The face round {P(faces[alone[0]].Face.Center())}{(faces[alone[0]].Item is > 0 and var item ? $" (item {item} of the list)" : "")} joins no other{(alone.Count > 1 ? $", nor do {alone.Count - 1} more" : "")}.");
        }

        return ("The faces don't close, so they enclose nothing. " + (said.Count == 0 ? $"{free.Count} of their edges are on one face only." : string.Join(" ", said)),
            gap is not null ? "Make the faces meet exactly, edge to edge: fill the gap with a Patch of the solid's own edges, or draw both faces from the same curve."
                : openings.Count > 0 ? "Add the face that is missing: a Patch of the edges round the opening, or a face picked on the solid beside it."
                : "Take out the face that isn't part of the outside.");
    }

    private static double Across(System.Collections.Generic.IReadOnlyList<Point3D> of) => of.Max(p => of.Max(q => p.DistanceTo(q)));

    private static Point3D Middle(System.Collections.Generic.IReadOnlyList<Point3D> of) =>
        new((of.Min(p => p.X) + of.Max(p => p.X)) / 2, (of.Min(p => p.Y) + of.Max(p => p.Y)) / 2, (of.Min(p => p.Z) + of.Max(p => p.Z)) / 2);

    private static string P(Point3D p) => $"({F(p.X)}, {F(p.Y)}, {F(p.Z)})";

    // A figure as a maker reads it: four places, and one too small for them in full enough to be told from nothing.
    private static string F(double x)
    {
        var text = System.Math.Abs(x) >= 5e-5 || System.Math.Abs(x) < 1e-7 ? x.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) : x.ToString("0.#######", System.Globalization.CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }
    // </exported>
}
