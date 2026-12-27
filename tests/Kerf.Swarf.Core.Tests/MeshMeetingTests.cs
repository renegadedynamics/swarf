using System.Diagnostics;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Operations.MeshMeeting;

namespace Kerf.Swarf.Core.Tests;

/// <summary>How two meshes, or a mesh and a solid, are judged to overlap (C33), against answers worked out another way: blocks counted a cell at a time,
/// boxes cut by each other's faces, and Kerf's own intersection of the solids.</summary>
[Kerf.Swarf.Tests.RunsLong(60, "Meshes and solids met many ways, each answer worked out again another way: over two minutes in all on a loaded machine (26 December 2026).")]
public sealed class MeshMeetingTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // As a file holds a mesh: in single precision.
    private static FitMesh Mesh(IEnumerable<(double X, double Y, double Z)> points, IEnumerable<int> corners) =>
        FitMesh.Of([.. points.SelectMany(p => new[] { (double)(float)p.X, (float)p.Y, (float)p.Z })], [.. corners], closed: true);

    private static Placement At(double x, double y, double z, double a, double b, double c) =>
        Placement.Translation(x, y, z) * Placement.Rotation(Axis3D.ZAxis, Angle.FromDegrees(c)) * Placement.Rotation(Axis3D.YAxis, Angle.FromDegrees(b)) * Placement.Rotation(Axis3D.XAxis, Angle.FromDegrees(a));

    private static Func<(double X, double Y, double Z), (double X, double Y, double Z)> Turn(Random random, bool plain)
    {
        if (plain)
        {
            return p => p;
        }

        // About Z alone half the time, as parts on a bed are; else any way.
        var place = random.Next(2) == 0 ? At(random.Next(-40, 40), random.Next(-40, 40), 0, 0, 0, random.Next(1, 90))
            : At(random.Next(-40, 40), random.Next(-40, 40), random.Next(-9, 9), 360 * random.NextDouble(), 360 * random.NextDouble(), 360 * random.NextDouble());
        var f = place.Frame;
        var (x, y, z) = (f.XDirection, f.YDirection, f.ZDirection);
        return p => (f.Origin.X + p.X * x.X + p.Y * y.X + p.Z * z.X, f.Origin.Y + p.X * x.Y + p.Y * y.Y + p.Z * z.Y, f.Origin.Z + p.X * x.Z + p.Y * y.Z + p.Z * z.Z);
    }

    private static readonly int[][] BoxFaces = [[0, 2, 3, 1], [4, 5, 7, 6], [0, 1, 5, 4], [2, 6, 7, 3], [0, 4, 6, 2], [1, 3, 7, 5]];

    private static (double X, double Y, double Z)[] BoxCorners(double x0, double y0, double z0, double x1, double y1, double z1) =>
        [.. Enumerable.Range(0, 8).Select(i => ((i & 1) == 0 ? x0 : x1, (i & 2) == 0 ? y0 : y1, (i & 4) == 0 ? z0 : z1))];

    // The skin of a set of cells, each cell's bare faces as two triangles, on shared points.
    private static FitMesh Skin(HashSet<(int X, int Y, int Z)> cells, double size, Func<(double, double, double), (double, double, double)> turn)
    {
        var (points, corners) = (new List<(double, double, double)>(), new List<int>());
        var at = new Dictionary<(int, int, int), int>();
        int Point(int x, int y, int z)
        {
            if (!at.TryGetValue((x, y, z), out var i))
            {
                at[(x, y, z)] = i = points.Count;
                points.Add(turn((x * size, y * size, z * size)));
            }

            return i;
        }

        (int X, int Y, int Z)[] beside = [(0, 0, -1), (0, 0, 1), (0, -1, 0), (0, 1, 0), (-1, 0, 0), (1, 0, 0)];
        foreach (var (x, y, z) in cells)
        {
            for (var f = 0; f < 6; f++)
            {
                if (!cells.Contains((x + beside[f].X, y + beside[f].Y, z + beside[f].Z)))
                {
                    var q = BoxFaces[f].Select(c => Point(x + (c & 1), y + (c >> 1 & 1), z + (c >> 2))).ToArray();
                    corners.AddRange([q[0], q[1], q[2], q[0], q[2], q[3]]);
                }
            }
        }

        return Mesh(points, corners);
    }

    private static HashSet<(int X, int Y, int Z)> Block(Random random, int from, int to)
    {
        int[] a = [random.Next(from, to), random.Next(from, to), random.Next(from, to)], b = [.. a.Select(x => random.Next(x, to))];
        return [.. from x in Enumerable.Range(a[0], b[0] - a[0] + 1) from y in Enumerable.Range(a[1], b[1] - a[1] + 1) from z in Enumerable.Range(a[2], b[2] - a[2] + 1) select (x, y, z)];
    }

    /// <summary>Blocks, channels, hollows and loose pieces of cells, turned together, against the cells they share. Half only touch or share planes; a third
    /// are written as several shells that overlap.</summary>
    [Fact]
    public void Blocks_of_cells_are_judged_as_their_cells_are_counted()
    {
        var random = new Random(20261223);
        var (wrong, overlaps, clear, unmeasured, worst) = (new List<string>(), 0, 0, 0, 0.0);
        const int count = 6000;
        for (var n = 0; n < count; n++)
        {
            var size = 0.5 + 5 * random.NextDouble();
            var turn = Turn(random, n % 6 == 0);
            // One of several blocks with blocks cut from it: channels, pockets, closed hollows.
            var a = Block(random, 0, 6);
            a.UnionWith(Block(random, 0, 6));
            var whole = new HashSet<(int, int, int)>(a);
            a.ExceptWith(Block(random, 1, 5));
            var b = n % 2 == 0 ? Block(random, -1, 7) : Block(random, 0, 6);
            b.UnionWith(Block(random, 0, 6));
            if (a.Count == 0)
            {
                a = whole;
            }

            if (n % 2 == 0)
            {
                b.ExceptWith(a); // fits round it, or in it, touching all over
                if (b.Count == 0)
                {
                    continue;
                }
            }

            var shells = n % 3 == 0;
            FitMesh ma, mb = Skin(b, size, turn);
            if (shells)
            {
                // The same cells as shells of two halves that overlap by a layer.
                var middle = a.Average(c => c.X);
                var halves = new[] { a.Where(c => c.X <= middle + 1).ToHashSet(), a.Where(c => c.X >= middle - 1).ToHashSet() };
                ma = FitMesh.Joined([.. halves.Where(h => h.Count > 0).Select(h => Skin(h, size, turn))]);
            }
            else
            {
                ma = Skin(a, size, turn);
            }

            var truth = a.Count(b.Contains) * size * size * size;
            var said = random.Next(2) == 0 ? Clashes.OfMeshes(ma, mb) : Clashes.OfMeshes(mb, ma);
            var right = truth > 0 ? said.Is == Clashes.Verdict.Overlap && (said.Volume is not { } v || Math.Abs(v - truth) < 1e-4 * truth) && (shells || said.Volume is not null) : said.Is == Clashes.Verdict.Clear;
            if (!right)
            {
                wrong.Add($"{n}{(shells ? " (shells)" : "")}: shares {truth:0.######}, said {said}");
            }

            worst = said.Volume is { } volume && truth > 0 ? Math.Max(worst, Math.Abs(volume - truth) / truth) : worst;
            (overlaps, clear, unmeasured) = (overlaps + (truth > 0 ? 1 : 0), clear + (truth > 0 ? 0 : 1), unmeasured + (said.Is == Clashes.Verdict.Overlap && said.Volume is null ? 1 : 0));
        }

        output.WriteLine($"{overlaps} overlap ({unmeasured} without a volume), {clear} only touch or are apart; {wrong.Count} wrong; volumes within {worst:0.0e0}");
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong:\n{string.Join("\n", wrong.Take(20))}");
    }

    /// <summary>Two boxes, one turned to the other, against one cut by the other's six faces. Half lie on one plane, or face to face.</summary>
    [Fact]
    public void Turned_boxes_are_judged_as_one_cut_by_the_other()
    {
        var random = new Random(23122026);
        var (wrong, overlaps, clear, slight, worst) = (new List<string>(), 0, 0, 0, 0.0);
        const int count = 6000;
        double Size() => 1 + 19 * random.NextDouble();
        for (var n = 0; n < count; n++)
        {
            var (ax, ay, az, bx, by, bz) = (Size(), Size(), Size(), Size(), Size(), Size());
            var a = BoxCorners(-ax / 2, -ay / 2, 0, ax / 2, ay / 2, az);
            var b = BoxCorners(-bx / 2, -by / 2, 0, bx / 2, by / 2, bz);
            var spin = At((random.NextDouble() - 0.5) * (ax + bx), (random.NextDouble() - 0.5) * (ay + by), 0, 0, 0, random.Next(4) == 0 ? 0 : 360 * random.NextDouble()).Frame;
            // On one plane; one on top of the other; or any way.
            var way = n % 6;
            var bb = b.Select(p => Placed(spin, p)).Select(p => (p.X, p.Y, p.Z + (way == 2 ? az : 0))).ToArray();
            if (way > 2)
            {
                var any = At((random.NextDouble() - 0.5) * (ax + bx), (random.NextDouble() - 0.5) * (ay + by), (random.NextDouble() - 0.5) * (az + bz),
                                        360 * random.NextDouble(), 360 * random.NextDouble(), 360 * random.NextDouble()).Frame;
                bb = [.. b.Select(p => Placed(any, p))];
            }

            var truth = way == 2 ? 0 : Common(a, bb);
            var turn = Turn(random, n % 5 == 0);
            int[] corners = [.. BoxFaces.SelectMany(f => new[] { f[0], f[1], f[2], f[0], f[2], f[3] })];
            var said = Clashes.OfMeshes(Mesh(a.Select(turn), corners), Mesh(bb.Select(turn), corners));
            // Between nothing and a sliver a few hundred-thousandths of a millimetre thick, either answer is within what counts.
            if (truth is > 1e-9 and < 2e-2)
            {
                slight++;
                continue;
            }

            var right = truth > 1e-9 ? said.Is == Clashes.Verdict.Overlap && Math.Abs(said.Volume!.Value - truth) < 1e-4 * truth + 1e-3 : said.Is == Clashes.Verdict.Clear;
            if (!right)
            {
                wrong.Add($"{n}: shares {truth:0.######}, said {said}");
            }
            else if (truth > 1)
            {
                worst = Math.Max(worst, Math.Abs(said.Volume!.Value - truth) / truth);
            }

            (overlaps, clear) = truth > 1e-9 ? (overlaps + 1, clear) : (overlaps, clear + 1);
        }

        output.WriteLine($"{overlaps} overlap, {clear} only touch or are apart, {slight} too slight to compare; {wrong.Count} wrong; volumes within {worst:0.0e0}");
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong:\n{string.Join("\n", wrong.Take(20))}");
    }

    private static (double X, double Y, double Z) Placed(Frame3D f, (double X, double Y, double Z) p) =>
        (f.Origin.X + p.X * f.XDirection.X + p.Y * f.YDirection.X + p.Z * f.ZDirection.X, f.Origin.Y + p.X * f.XDirection.Y + p.Y * f.YDirection.Y + p.Z * f.ZDirection.Y,
         f.Origin.Z + p.X * f.XDirection.Z + p.Y * f.YDirection.Z + p.Z * f.ZDirection.Z);

    // The volume two boxes share: the faces of each, cut by the other's six planes, are its skin; summed as cones from a place in it.
    private static double Common((double X, double Y, double Z)[] a, (double X, double Y, double Z)[] b)
    {
        static D3 V((double X, double Y, double Z) p) => new(p.X, p.Y, p.Z);
        static (D3 At, D3 N)[] Planes((double X, double Y, double Z)[] box) =>
            [.. BoxFaces.Select(f => (V(box[f[0]]), D3.Cross(V(box[f[1]]) - V(box[f[0]]), V(box[f[3]]) - V(box[f[0]])) is var n ? n * (1 / n.Length) : default))];
        var volume = 0.0;
        var middle = V(a[0]);
        foreach (var (skin, other, own) in new[] { (a, b, true), (b, a, false) })
        {
            foreach (var face in BoxFaces)
            {
                var outline = face.Select(i => V(skin[i])).ToList();
                var normal = D3.Cross(outline[1] - outline[0], outline[3] - outline[0]);
                foreach (var (at, n) in Planes(other))
                {
                    // A face in the other's plane, both facing one way, is the skin once: the first box's.
                    if (D3.Dot(n, normal) / normal.Length > 1 - 1e-9 && Math.Abs(D3.Dot(outline.Count > 0 ? outline[0] - at : default, n)) < 1e-9)
                    {
                        outline = own ? outline : [];
                        continue;
                    }

                    var kept = new List<D3>();
                    for (var i = 0; i < outline.Count; i++)
                    {
                        var (p, q) = (outline[i], outline[(i + 1) % outline.Count]);
                        var (dp, dq) = (D3.Dot(p - at, n), D3.Dot(q - at, n));
                        if (dp <= 0)
                        {
                            kept.Add(p);
                        }

                        if (dp < 0 != dq < 0 && dp != dq)
                        {
                            kept.Add(p + (q - p) * (dp / (dp - dq)));
                        }
                    }

                    outline = kept;
                }

                for (var i = 1; i + 1 < outline.Count; i++)
                {
                    volume += D3.Dot(outline[0] - middle, D3.Cross(outline[i] - middle, outline[i + 1] - middle)) / 6;
                }
            }
        }

        return Math.Abs(volume);
    }

    /// <summary>Round solids against a box as a mesh, by Kerf's intersection of the two as solids: never said clear where they share space, nor to overlap where
    /// they don't; and where a curved face is too near to tell, said so.</summary>
    [Fact]
    public void A_solid_and_a_mesh_are_judged_as_Kerf_intersects_the_solids()
    {
        var random = new Random(1223);
        var (wrong, overlaps, clear, unknown, unsaid, worst) = (new List<string>(), 0, 0, 0, 0, 0.0);
        ModelShape[] solids = [new Cylinder(5, 12), new Sphere(6), new Cone(6, 2, 10), (ModelShape)(new Box(20, 20, 8) - new Cylinder(5, 20)), new Torus(8, 2)];
        const int count = 400;
        for (var n = 0; n < count; n++)
        {
            Token.ThrowIfCancellationRequested();
            var solid = solids[n % solids.Length];
            var box = new Box(2 + random.Next(12), 2 + random.Next(12), 2 + random.Next(12));
            var place = At(random.Next(-12, 13), random.Next(-12, 13), random.Next(-10, 11), 0, 0, n % 2 == 0 ? 0 : random.Next(90));
            if (n % 4 == 3)
            {
                place = At(random.Next(-12, 13), random.Next(-12, 13), random.Next(-10, 11), random.Next(360), random.Next(360), random.Next(360));
            }

            // The pair turned together too, so its planes lie along no axis.
            var turned = At(random.Next(50), 0, 0, n % 3 == 0 ? 0 : random.Next(90), 0, n % 3 == 0 ? 0 : random.Next(90));
            var (one, other) = (((Shape)solid.Shape.Solids()[0]).Located(turned), ((Shape)box.Shape.Solids()[0]).Located(turned * place));
            var truth = Clashes.OfSolids([one], [other]);
            if (truth.Is == Clashes.Verdict.Unknown)
            {
                unsaid++; // Kerf can't tell either
                continue;
            }

            var (ma, solidB) = (Clashes.Meshed(one), Clashes.Meshed(other));
            var said = Clashes.OfMeshes(ma, FitMesh.Of(solidB.P, solidB.T, closed: true));
            var bad = said.Is == Clashes.Verdict.Unknown ? truth.Volume > 2 // the meshing leaves no more than a sliver in doubt
                : said.Is != truth.Is || (truth.Volume is { } v && Math.Abs(said.Volume!.Value - v) > 0.02 * v + 0.02);
            if (bad)
            {
                wrong.Add($"{n}: Kerf says {truth}, the meshes {said}");
            }

            worst = truth.Volume is > 1 && said.Volume is { } volume ? Math.Max(worst, Math.Abs(volume - truth.Volume.Value) / truth.Volume.Value) : worst;
            (overlaps, clear, unknown) = said.Is switch
            {
                Clashes.Verdict.Overlap => (overlaps + 1, clear, unknown), Clashes.Verdict.Clear => (overlaps, clear + 1, unknown), _ => (overlaps, clear, unknown + 1),
            };
        }

        output.WriteLine($"{overlaps} overlap, {clear} clear, {unknown} too near to tell, {unsaid} Kerf couldn't tell; {wrong.Count} wrong; volumes within {worst:0.0e0}");
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong:\n{string.Join("\n", wrong.Take(20))}");
    }

    // Solids Kerf 0.13.0 meshes further from their faces than it was asked to: a hollowed loft's inner wall is 0.1 mm off at any deflection.
    private static Dictionary<string, Func<Shape>> Curved => new()
    {
        ["a hollowed loft"] = () =>
        {
            Sketch Ring(double r, double z) => Placement.Translation(0, 0, z) * new Circle(r);
            var solid = Kerf.Modeling.Operations.Loft([Ring(22, 0), Ring(23.5, 7), Ring(16, 18)]).Value.Part;
            return Kerf.Modeling.Operations.Offset(solid, -2, new ModelOffsetOptions { Openings = [solid.Faces().OrderBy(Axis3D.ZAxis).First()] }).Value.Shape;
        },
        ["a rounded box"] = () => new Box(30, 20, 10) is var box ? Kerf.Modeling.Operations.Fillet(box, box.Edges(), 2).Value.Shape : default,
        ["a ring"] = () => new Torus(20, 5).Shape,
        ["a ball"] = () => new Sphere(10).Shape,
    };

    public static TheoryData<string> CurvedNames => [.. Curved.Keys];

    /// <summary>A mesh's point held a little over a solid's own surface, or put a little under it: never said to overlap where it is clear, nor to be clear where it goes in, however
    /// far off Kerf's mesh of the face is.</summary>
    [Theory]
    [MemberData(nameof(CurvedNames))]
    public void A_point_by_a_curved_face_is_judged_by_the_face_and_not_by_its_triangles(string which)
    {
        var solid = (Shape)Curved[which]().Solids()[0];
        var fit = Clashes.Meshed(solid);
        var mesh = Kerf.Meshing.Mesher.Mesh(solid, new Kerf.Meshing.MeshOptions { LinearDeflection = 0.4, AngularDeflection = Angle.FromDegrees(20), IsRelative = false }, cancellationToken: Token).Value;
        var (wrong, told, asked, far) = (new List<string>(), 0, 0, fit.Off!.Max());
        foreach (var face in mesh.Faces.Where(f => f.Kind != SurfaceKind.Plane))
        {
            Assert.True(face.Face.TryGetSurface(out var surface));
            var (at, nodes, corners) = (face.ToSurfaceParameterArray(), face.ToNodeArray(), face.Triangles.ToArray());
            var step = Math.Max(3, corners.Length / 3 / 12 * 3);
            for (var i = 0; i < corners.Length; i += step)
            {
                var (p, q, r) = (at[corners[i]], at[corners[i + 1]], at[corners[i + 2]]);
                var (u, v) = (0.45 * p.X + 0.3 * q.X + 0.25 * r.X, 0.45 * p.Y + 0.3 * q.Y + 0.25 * r.Y);
                const double H = 1e-5;
                var on = surface.Evaluate(u, v);
                var (du, dv) = ((surface.Evaluate(u + H, v) - surface.Evaluate(u - H, v)) * (0.5 / H), (surface.Evaluate(u, v + H) - surface.Evaluate(u, v - H)) * (0.5 / H));
                var way = du.Cross(dv);
                var outward = (nodes[corners[i + 1]] - nodes[corners[i]]).Cross(nodes[corners[i + 2]] - nodes[corners[i]]);
                if (way.Magnitude < 1e-3 || outward.Magnitude < 1e-3)
                {
                    continue; // by a pole
                }

                way *= (way.Dot(outward) < 0 ? -1 : 1) / way.Magnitude;
                var side = du * (1 / du.Magnitude);
                var other = way.Cross(side);
                foreach (var off in new[] { 0.02, 0.04, 0.06, 0.09, 0.3 })
                {
                    foreach (var into in new[] { false, true })
                    {
                        // A pyramid, its point on the line straight out of the face, wound outward: so blunt that what goes 0.02 mm in is more than the least that counts.
                        var tip = on + way * (into ? -off : off);
                        var foot = tip + way;
                        Point3D[] points = [tip, foot + side, foot - side * 0.5 + other * 0.866, foot - side * 0.5 - other * 0.866];
                        var spike = FitMesh.Of([.. points.SelectMany(x => new[] { x.X, x.Y, x.Z })], [0, 2, 1, 0, 3, 2, 0, 1, 3, 1, 2, 3], closed: true);
                        var said = Clashes.OfMeshes(fit, spike);
                        asked++;
                        told += said.Is == Clashes.Verdict.Unknown ? 0 : 1;
                        if (said.Is == (into ? Clashes.Verdict.Clear : Clashes.Verdict.Overlap) || off == 0.3 && said.Is == Clashes.Verdict.Unknown)
                        {
                            wrong.Add($"{face.Kind} at {on}, {(into ? "in" : "out")} by {off}: {said}");
                        }
                    }
                }
            }
        }

        output.WriteLine($"{which}: its triangles are true to {far:0.0000} mm; {asked} asked, {told} told, {wrong.Count} wrong");
        Assert.True(asked > 100);
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {asked} wrong:\n{string.Join("\n", wrong.Take(12))}");
    }

    private static FitMesh Plate(double x0, double y0, double z0, double x1, double y1, double z1) =>
        Mesh([(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)],
             [0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7]);

    /// <summary>A mesh pin that just fits a hole is as near as that hole's own triangles are, whatever else the solid has: the same answer, distance and excuse as for the block alone.</summary>
    [Fact]
    public void A_doubt_is_as_near_as_the_faces_that_meet_and_not_the_worst_of_the_solid()
    {
        var at = Placement.Translation(35, 0, 3);
        var hole = Placement.Translation(40, 0, 3);
        var vase = (Part)(Shape)Curved["a hollowed loft"]();
        var arm = (Part)(vase + (Part)((Part)(at * new Box(30, 12, 6)) - (Part)(hole * new Cylinder(3, 20))));
        var fit = Clashes.Meshed((Shape)arm.Solids()[0]);
        Assert.True(fit.Off!.Max() > 5 * Close);
        var pin = Clashes.Meshed((Shape)((Part)(hole * new Cylinder(3, 30))).Solids()[0]);
        var said = Clashes.OfMeshes(fit, FitMesh.Of(pin.P, pin.T, closed: true));
        Assert.Equal((Clashes.Verdict.Unknown, true), (said.Is, said.Near));
        Assert.Contains("within 0.01 mm", Values.InWords.Plain(said.Why), StringComparison.Ordinal);
    }

    /// <summary>A face whose triangles are too far off it leaves a pair unchecked only where the two could meet: told of a plate under the other end, and of a post well clear of it.</summary>
    [Fact]
    public void A_face_that_cant_be_followed_matters_only_to_what_it_could_meet()
    {
        var ball = Clashes.Meshed((Shape)new Sphere(10).Solids()[0]);
        // As such a face comes: known to be 0.4 mm off in its upper half, or not at all.
        foreach (var bad in new[] { 0.4, double.PositiveInfinity })
        {
            var fit = FitMesh.Of(ball.P, ball.T, true, [.. ball.Off!.Select((o, t) => ball.Boxes[6 * t + 2] > 2 ? bad : o)]);
            Assert.Equal(Meets.Unmeasured, MeshMeeting.Of(fit, Plate(-20, -20, 9.9, 20, 20, 15), -1, 1e-6, Token).How);
            if (double.IsFinite(bad))
            {
                Assert.Equal(Meets.Overlap, MeshMeeting.Of(fit, Plate(-20, -20, -15, 20, 20, -9), -1, 1e-6, Token).How);
                Assert.Equal(Meets.Apart, MeshMeeting.Of(fit, Plate(-20, -20, -15, 20, 20, -10.1), -1, 1e-6, Token).How);
                Assert.Equal(Meets.Apart, MeshMeeting.Of(fit, Plate(-20, -20, 11.5, 20, 20, 15), -1, 1e-6, Token).How);
            }
        }
    }

    /// <summary>A gently waisted revolved side, which Kerf 0.13.0 meshes 0.6 mm off when asked for 0.01, is meshed once more, finer, and can then be compared.</summary>
    [Fact]
    public void A_face_meshed_too_far_off_is_tried_once_more_finer()
    {
        static Point3D At(double t) => new(20 + 0.2 * (t * t * t - t), 0, 20 * t);
        var line = new Spline([.. Enumerable.Range(-2, 5).Select(k => At(k / 2.0))]);
        var outline = Kerf.Modeling.Operations.FillOutline([line, new Polyline(At(1), new Point3D(0, 0, 20), new Point3D(0, 0, -20), At(-1))]).Value;
        var solid = (Shape)((Part)Kerf.Modeling.Operations.Revolve(outline, Axis3D.ZAxis).Value).Solids()[0];
        var fit = Clashes.Meshed(solid);
        output.WriteLine($"true to {fit.Off!.Max():0.0000}");
        Assert.InRange(fit.Off!.Max(), Close, Furthest);
        Assert.Equal(Clashes.Verdict.Clear, Clashes.OfMeshes(fit, Plate(-50, -50, -30, 50, 50, -20.5)).Is);
        Assert.Equal(Clashes.Verdict.Overlap, Clashes.OfMeshes(fit, Plate(-50, -50, -30, 50, 50, -19)).Is);
    }

    /// <summary>What the method takes of Kerf's mesh of a solid: its faces are the solid's, in its order, its nodes' points close it, and are kept in double precision wherever it is.</summary>
    [Theory]
    [MemberData(nameof(CurvedNames))]
    public void Kerfs_mesh_is_of_the_solids_own_faces_and_is_closed(string which)
    {
        foreach (var place in new[] { Placement.Identity, At(10_000, -3_000, 20, 33, 12, 77) })
        {
            var solid = ((Shape)Curved[which]().Solids()[0]).Located(place);
            var made = Kerf.Meshing.Mesher.Mesh(solid, new Kerf.Meshing.MeshOptions { LinearDeflection = 0.01, AngularDeflection = Angle.FromDegrees(15), IsRelative = false }, cancellationToken: Token).Value;
            var faces = solid.Faces();
            Assert.Equal(faces.Count, made.Faces.Count);
            Assert.All(faces.Zip(made.Faces), f => Assert.True(((Shape)f.First).IsSame((Shape)f.Second.Face)));
            var fit = Clashes.Meshed(solid);
            Assert.Equal(0, Imports.MeshCheck.Count(fit.P, fit.T, Token).OpenEdges);
            Assert.All(fit.Off!, o => Assert.InRange(o, 0, Furthest));
            var exact = made.ToPointArray();
            Assert.True(exact.Zip(fit.P.Chunk(3)).All(p => p.First.X == p.Second[0] && p.First.Y == p.Second[1] && p.First.Z == p.Second[2]), "the points were rounded");
        }
    }

    private static FitMesh Ball(double radius, int around, double x)
    {
        var points = new List<(double, double, double)> { (x, 0, -radius), (x, 0, radius) };
        var corners = new List<int>();
        var up = around / 2;
        int At(int j, int i) => j == 0 ? 0 : j == up ? 1 : 2 + (j - 1) * around + i % around;
        for (var j = 1; j < up; j++)
        {
            for (var i = 0; i < around; i++)
            {
                var (t, f) = (Math.PI * j / up, 2 * Math.PI * i / around);
                points.Add((x + radius * Math.Sin(t) * Math.Cos(f), radius * Math.Sin(t) * Math.Sin(f), -radius * Math.Cos(t)));
            }
        }

        for (var j = 0; j < up; j++)
        {
            for (var i = 0; i < around; i++)
            {
                if (j > 0)
                {
                    corners.AddRange([At(j, i), At(j, i + 1), At(j + 1, i)]);
                }

                if (j < up - 1)
                {
                    corners.AddRange([At(j, i + 1), At(j + 1, i + 1), At(j + 1, i)]);
                }
            }
        }

        return Mesh(points, corners);
    }

    [Fact]
    public void Two_fine_meshes_are_judged_quickly_and_can_be_stopped()
    {
        var (a, b) = (Ball(10, 1000, 0), Ball(10, 1000, 15));
        var clock = Stopwatch.StartNew();
        var said = Clashes.OfMeshes(a, b);
        output.WriteLine($"two of {a.Count:N0} triangles: {clock.Elapsed.TotalSeconds:0.00} s, {said}");
        // The lens two balls share.
        var lens = Math.PI * 25 * (15 * 15 + 4 * 15 * 10) / (12 * 15);
        Assert.InRange(said.Volume!.Value, 0.999 * lens, lens);
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 60 * Machine.Slower);

        (a, b) = (Ball(10, 1500, 0), Ball(10, 1500, 1e-3));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        stop.CancelAfter(50);
        clock.Restart();
        Assert.ThrowsAny<OperationCanceledException>(() => MeshMeeting.Of(a, b, -1, 1e-6, stop.Token));
        output.WriteLine($"stopped after {clock.ElapsedMilliseconds} ms");
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 5 * Machine.Slower);
    }

    [Fact]
    public void A_mesh_that_is_not_closed_is_judged_only_where_it_is_shown()
    {
        var turn = Turn(new Random(1), plain: true);
        var cube = Skin(Block(new Random(5), 0, 1), 10, turn);
        FitMesh Open(FitMesh m) => FitMesh.Of(m.P, m.T[..^3], closed: false);
        FitMesh Moved(FitMesh m, double x, double by = 1) => FitMesh.Of([.. m.P.Select((v, i) => by * v + (i % 3 == 0 ? x : 0))], m.T, m.Closed);
        Assert.Equal(Clashes.Verdict.Overlap, Clashes.OfMeshes(Open(cube), Moved(cube, 5, 0.9)).Is); // through its walls
        Assert.Equal(Clashes.Verdict.Unknown, Clashes.OfMeshes(Open(cube), FitMesh.Of([.. cube.P.Select(v => 3 + 0.4 * v)], cube.T, true)).Is); // where its inside would be
        Assert.Equal(Clashes.Verdict.Overlap, Clashes.OfMeshes(Open(FitMesh.Of([.. cube.P.Select(v => 3 + 0.4 * v)], cube.T, true)), cube).Is); // itself inside a closed one
        Assert.Equal(Clashes.Verdict.Clear, Clashes.OfMeshes(Open(cube), Moved(cube, 10.5)).Is);
    }

    private static FitMesh Block(double x0, double y0, double z0, double x1, double y1, double z1, bool open = false)
    {
        var corners = BoxFaces.SelectMany(q => new[] { q[0], q[1], q[2], q[0], q[2], q[3] }).ToArray();
        return FitMesh.Of([.. BoxCorners(x0, y0, z0, x1, y1, z1).SelectMany(p => new[] { p.X, p.Y, p.Z })], open ? corners[..^3] : corners, !open);
    }

    private static FitMesh Opened(FitMesh mesh) => FitMesh.Of(mesh.P, mesh.T[..^3], closed: false);

    // Each piece that isn't closed is judged by itself: one far off, or finer, or before it in the file, hides none.
    [Fact]
    public void Every_open_piece_of_a_mesh_is_judged()
    {
        var (shell, block, far, fine) = (Block(0, 0, 0, 20, 20, 20, open: true), Block(0, 0, 0, 20, 20, 20), Block(100, 0, 0, 103, 3, 3, open: true), Opened(Ball(10, 120, -60)));
        var bit = Block(5, 5, 5, 8, 8, 8, open: true);
        foreach (var other in new[] { far, fine })
        {
            foreach (var bits in new[] { FitMesh.Joined([bit, other]), FitMesh.Joined([other, bit]) })
            {
                Assert.Equal(Clashes.Verdict.Overlap, Clashes.OfMeshes(block, bits).Is);
                Assert.Equal(Clashes.Verdict.Overlap, Clashes.OfMeshes(bits, block).Is);
                Assert.Equal(Clashes.Verdict.Unknown, Clashes.OfMeshes(shell, bits).Is);
                Assert.Equal(Clashes.Verdict.Unknown, Clashes.OfMeshes(bits, shell).Is);
            }
        }

        // What goes round a part, in pieces that aren't closed, of which none does alone; and a rod through where the triangle is missing, from outside.
        var halves = FitMesh.Joined([FitMesh.Of(block.P, block.T[..18], false), FitMesh.Of([.. block.P.Select(v => 1.0001 * v)], block.T[18..], false)]);
        Assert.Equal(Clashes.Verdict.Unknown, Clashes.OfMeshes(halves, Block(5, 5, 5, 8, 8, 8)).Is);
        var tall = Block(0, 0, 0, 20, 20, 20);
        var lidless = FitMesh.Of(tall.P, [.. tall.T[..6], .. tall.T[9..]], false);
        var missing = (tall.Node(tall.T[6]) + tall.Node(tall.T[7]) + tall.Node(tall.T[8])) * (1 / 3.0);
        Assert.Equal(20, missing.Z);
        Assert.Equal(Clashes.Verdict.Unknown, Clashes.OfMeshes(lidless, Block(missing.X - 1, missing.Y - 1, 12, missing.X + 1, missing.Y + 1, 40)).Is);

        // Beside them, all is clear: in the box of them all, but in none.
        foreach (var bits in new[] { FitMesh.Joined([bit, far]), FitMesh.Joined([bit, fine]) })
        {
            Assert.Equal(Clashes.Verdict.Clear, Clashes.OfMeshes(bits, Block(-30, 0, 0, -20, 10, 10)).Is);
            Assert.Equal(Clashes.Verdict.Clear, Clashes.OfMeshes(Block(9, 0, 0, 12, 4, 4), bits).Is);
        }
    }

    private static FitMesh Rod(int sides, double x, bool level = false)
    {
        var points = Enumerable.Range(0, 2 * sides).Select(i => (X: x + 10 * Math.Cos(2 * Math.PI * (i / 2) / sides), Y: 10 * Math.Sin(2 * Math.PI * (i / 2) / sides), Z: i % 2 * 100.0));
        var corners = Enumerable.Range(0, sides).SelectMany(i => new[] { 2 * i, 2 * ((i + 1) % sides), 2 * ((i + 1) % sides) + 1, 2 * i, 2 * ((i + 1) % sides) + 1, 2 * i + 1 });
        var ends = Enumerable.Range(1, sides - 2).SelectMany(i => new[] { 0, 2 * (i + 1), 2 * i, 1, 2 * i + 1, 2 * (i + 1) + 1 });
        var turn = (level ? At(3, 5, 7, 0, 90, 45) : At(3, 5, 7, 40, 25, 65)).Frame;
        var (u, v, w) = (turn.XDirection, turn.YDirection, turn.ZDirection);
        return Mesh(points.Select(p => (p.X * u.X + p.Y * v.X + p.Z * w.X, p.X * u.Y + p.Y * v.Y + p.Z * w.Y, p.X * u.Z + p.Y * v.Z + p.Z * w.Z)), corners.Concat(ends));
    }

    // Long thin triangles at an angle have boxes over many squares of ground, and looking through those is most of the work: it counts towards the most that is
    // done, so past that they are said to be too fine rather than taking minutes.
    [Fact]
    public void Turned_rods_of_many_sides_are_judged_or_said_to_be_too_fine()
    {
        foreach (var (sides, level) in new[] { 180, 360, 1000 }.SelectMany(n => new[] { (n, false), (n, true) }))
        {
            var (one, other) = (Rod(sides, 0, level), Rod(sides, 19.9, level));
            foreach (var reach in new[] { -1, 0.2 })
            {
                var clock = Stopwatch.StartNew();
                var met = MeshMeeting.Of(one, other, reach, 1e-6, Token);
                output.WriteLine($"two turned rods of {sides} sides{(level ? ", level" : "")}, reach {reach}: {clock.Elapsed.TotalSeconds:0.00} s, {met.How} {met.Volume}");
                Assert.True(clock.Elapsed.TotalSeconds < 30 * Machine.Slower, $"{sides} sides took {clock.Elapsed.TotalSeconds:0.0} s");
                Assert.True(met.How == Meets.Overlap ? met.Volume is > 12.8 and < 13.4 : met.How == Meets.Stopped, $"{sides} sides: {met.How} {met.Volume}");
                Assert.True(sides > 360 || met.How == Meets.Overlap, $"{sides} sides: {met.How}");
            }

            // Apart, their distance is looked for through a grid of its own.
            var near = Stopwatch.StartNew();
            var gap = MeshMeeting.Of(one, Rod(sides, 20.1, level), 0.2, 1e-6, Token);
            output.WriteLine($"   0.1 apart: {near.Elapsed.TotalSeconds:0.00} s, {gap.How} {gap.Gap} {gap.Found?.Distance}");
            Assert.True(near.Elapsed.TotalSeconds < 30 * Machine.Slower, $"{sides} sides apart took {near.Elapsed.TotalSeconds:0.0} s");
        }

        Assert.Contains("too fine", Clashes.OfMeshes(Rod(1000, 0, level: true), Rod(1000, 19.9, level: true)).Why, StringComparison.Ordinal);
    }
}
