using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of Place against (<c>op.place-against</c>) as one piece of code, which the node runs, its handles read and
/// the C# export writes into the class it exports (C9: it runs without Swarf), so the graph and the code can't disagree:
/// what the node refuses, the code throws, with the same code and words (<see cref="Refused"/>). Between the markers only
/// Kerf, System and LINQ are used, and every type is written as the exported file's usings find it.
/// <para>
/// <b>The landing.</b> A part is placed by a turn and a move worked out from two faces: its own (the face) and another
/// part's (the face it goes against). <b>On it</b>: the faces meet, facing each other, flush, the face's centre on the
/// other's. <b>Flush with it</b>: the faces in one plane, facing the same way, the part moved only along the other face's
/// normal, so it stands beside it as it stood. <b>Axes in line</b>: two round faces' axes made one line, the centre of the
/// part's face on the other's along it (a peg in a hole, centred in it). Every centre is the centre of the face's area.
/// </para>
/// <para>
/// <b>The turn.</b> The part is turned as little as possible: of every turn that takes the face's normal (or axis) where
/// it must go, the smallest, the shortest arc between the two directions. Where it must turn right over (a lid put on by
/// its top), it is turned over about its own X (or Y, or Z: the one most nearly square to the face), then the rest of
/// the way: whenever it must turn more than 142.5°, so a lid put on by its top onto a face a few degrees off level is
/// turned over about X just as onto a level one. So a lid stays the way it was, a bracket stands upright against a
/// wall, a lid by its top is turned over about X, and a hair of tilt in either face changes nothing; the answer
/// changes only at 142.5°, where the two rules meet: a slope of 37.5°, which no one draws (30° and 45° are on either side). It is read from the two directions alone, never from a face's
/// parameters or the order of its edges, so rebuilding a face upstream turns nothing. The part keeps its own way round
/// when the other part turns about that face's normal; the Turn sets it, a turn about the normal (the axis) on top of
/// the rule, anticlockwise seen from its tip.
/// </para>
/// </summary>
public static class Placing
{
    // <exported>
    /// <summary>
    /// The part placed against the other face: its face turned and moved as the rule says, then turned by
    /// <paramref name="turn"/> degrees about the other face's normal (or the axis), slid along that face's own X and Y
    /// (along the axis, for axes), and moved off it by <paramref name="gap"/>; turned over with <paramref name="flip"/>.
    /// What the placement leaves overlapping the other part is warned of, with how much (<see cref="Warned"/>), as is a
    /// face slid right off the one it is on.
    /// </summary>
    public static Part Placed(Part shape, ShapeList<Face> face, Part target, ShapeList<Face> against, string how, double turn,
                              double slideX, double slideY, double along, double gap, bool flip, string? facePoints = null, string? againstPoints = null)
    {
        if (SamePart(shape, target, against))
        {
            throw new Refused(SamePartCode, SamePartSaid, SamePartTry);
        }

        var landing = Land(face, against, how, turn, slideX, slideY, along, gap, flip, facePoints, againstPoints);
        var placed = (Part)(landing.Location * shape);
        if (Overlap(placed, target) is { } said)
        {
            Warned.Add(Overlaps, said);
        }

        if (how == "on" && OffTheFace(landing) is { } off)
        {
            Warned.Add(OffFace, off);
        }

        return placed;
    }

    /// <summary>Whether the face it goes against is of the part placed itself: a part is placed against another.</summary>
    public static bool SamePart(Part shape, Part target, ShapeList<Face> against) =>
        ReferenceEquals(shape, target) || (against.Count == 1 && shape.Faces().Any(f => f.IsSame(against[0])));

    /// <summary>The refusal of a placement of a part against itself, its words and what to try.</summary>
    public const string SamePartCode = "swarf.place-same-part";

    public const string SamePartSaid = "Both faces are of the same part: a part is placed against another part, never against itself.";

    public const string SamePartTry = "Pick the face it goes against on the other part.";

    /// <summary>The warning of a part placed so that it overlaps the other part.</summary>
    public const string Overlaps = "swarf.placed-overlaps";

    /// <summary>The warning of a face slid until it no longer meets the face it is placed on: only where no part of it is
    /// over the other at all. A face that overhangs the other, or is larger than it (a lid wider than its box), is right,
    /// and isn't warned of.</summary>
    public const string OffFace = "swarf.placed-off-face";

    /// <summary>
    /// Where the placement puts the part, and what its handles need: the turn and move (<see cref="Location"/>), the point
    /// the face's centre lands at (<see cref="At"/>), the direction its Turn, its Gap (or its Along) go about and along
    /// (<see cref="Normal"/>), the other face's own X and Y its Slides go along, and the named positions each can snap to.
    /// </summary>
    public sealed class Landing
    {
        public Placement Location { get; init; } = Placement.Identity;

        /// <summary>Where the placement takes a point of the part as given.</summary>
        public System.Func<Point3D, Point3D> Map { get; init; } = p => p;

        /// <summary>The same as p ↦ M·p + T: the turn row by row, and the move, for what follows a rigid step.</summary>
        public double[] M { get; init; } = [1, 0, 0, 0, 1, 0, 0, 0, 1];

        public double[] T { get; init; } = [0, 0, 0];

        /// <summary>Where the face's centre lands, with every adjustment as given.</summary>
        public Point3D At { get; init; }

        /// <summary>Where it would land with no slide, gap or along: what the Slides and the Gap measure from.</summary>
        public Point3D Base { get; init; }

        /// <summary>The other face's normal (out of its part), or for axes the direction the axis is given.</summary>
        public Vector3D Normal { get; init; }

        /// <summary>The other face's own X and Y (Swarf's rule for a face's frame), which the Slides go along.</summary>
        public Vector3D X { get; init; }

        public Vector3D Y { get; init; }

        /// <summary>How big the placed face is across: a handle's ring is drawn half as wide.</summary>
        public double Size { get; init; }

        /// <summary>The turns (degrees) where an edge of the placed face lies along an edge of the other: "edges in line".</summary>
        public System.Collections.Generic.IReadOnlyList<double> Square { get; init; } = [];

        /// <summary>The Slide X figures where an edge or the centre lines up, each with its name.</summary>
        public System.Collections.Generic.IReadOnlyList<(double Value, string Name)> AlongX { get; init; } = [];

        public System.Collections.Generic.IReadOnlyList<(double Value, string Name)> AlongY { get; init; } = [];

        /// <summary>For axes: the Along figures where the faces' ends line up, or the centres.</summary>
        public System.Collections.Generic.IReadOnlyList<(double Value, string Name)> Ends { get; init; } = [];

        /// <summary>The placed face's outline as placed, and the other face's, each as an extent along X and Y from the
        /// other face's centre: what says whether the face is still on the other.</summary>
        public (double Min, double Max) PlacedX { get; init; }

        public (double Min, double Max) PlacedY { get; init; }

        public (double Min, double Max) TargetX { get; init; }

        public (double Min, double Max) TargetY { get; init; }
    }

    /// <summary>
    /// The landing of <paramref name="face"/> against <paramref name="against"/>, by the rule above. Refused, with Swarf's
    /// code and words, where a face isn't one face, isn't flat (On it, Flush with it) or round (Axes in line).
    /// </summary>
    public static Landing Land(ShapeList<Face> face, ShapeList<Face> against, string how, double turn, double slideX, double slideY,
                               double along, double gap, bool flip, string? facePoints = null, string? againstPoints = null)
    {
        var (mine, theirs) = (One(face, "Face"), One(against, "Against"));
        return how == "axes" ? Axes(mine, theirs, turn, along, flip, facePoints, againstPoints) : Faces(mine, theirs, how == "flush", turn, slideX, slideY, gap, flip);
    }

    // One face; none is the selector's own failure, as the graph says it where the selector is worked out.
    private static Face One(ShapeList<Face> faces, string what) =>
        faces.Count == 1 ? faces[0]
        : faces.Count == 0 ? throw new Refused("swarf.selects-nothing", "These faces are none: the selector selects nothing.")
        : throw new Refused("swarf.place-one-face", $"{what} is one face; it was given {faces.Count} faces.",
            "Pick one face on each part: first the one on the part to move, then the one it goes against.");

    // On it, or flush with it.
    private static Landing Faces(Face mine, Face theirs, bool flush, double turn, double slideX, double slideY, double gap, bool flip)
    {
        if (!mine.TryGetPlane(out _) || !theirs.TryGetPlane(out _))
        {
            throw new Refused("swarf.place-not-flat",
                $"{(flush ? "Flush with it" : "On it")} puts a flat face against a flat face, and {(!mine.TryGetPlane(out _) ? "the Face" : "the face it goes against")} is curved.",
                "Pick flat faces; for round ones (a peg and a hole), choose Axes in line.");
        }

        var n = V.Of(mine.NormalAt());
        var m = V.Of(theirs.NormalAt());
        var (c, t) = (V.Of(Centre(mine)), V.Of(Centre(theirs)));
        // On it faces the other face; flush faces as it does; Flip turns the part over either way.
        var w = (flush ? m : -m) * (flip ? -1 : 1);
        // The Turn goes about the other face's normal, anticlockwise seen from outside it, whichever way the face faces.
        var turned = Turn(n, w, turn * w.Dot(m));
        var (x, y) = FrameXY(m);
        // On it lands the centre on the other's; flush keeps the part where it was across the plane, moving it only along
        // the normal (about its face's centre, which the turn leaves where it was) until the faces are one plane.
        var at0 = flush ? c + m * (t - c).Dot(m) : t;
        var at = at0 + x * slideX + y * slideY + m * gap;
        var location = Rigid(turned, at - turned.Apply(c));

        // The outlines along the other face's X and Y, from its centre: the placed one as the placement leaves it (a
        // face's straight edges alone give edges in line, so every figure offered is exact).
        var placedPoints = Outline(mine).Select(p => turned.Apply(V.Of(p) - c) + at - t).ToList();
        var targetPoints = Outline(theirs).Select(p => V.Of(p) - t).ToList();
        var px = Extent(placedPoints, x);
        var py = Extent(placedPoints, y);
        var (tx, ty) = (Extent(targetPoints, x), Extent(targetPoints, y));
        // Each slide's named figures: centred, and each edge of the placed face on the matching edge of the other.
        var baseX = (at0 - t).Dot(x);
        var baseY = (at0 - t).Dot(y);
        return new Landing
        {
            Location = location, Map = Mapping(turned, at - turned.Apply(c)), M = turned.Rows, T = (at - turned.Apply(c)).Array, At = at.Point, Base = (at0 + m * gap).Point, Normal = m.Vector, X = x.Vector, Y = y.Vector,
            Size = System.Math.Max(px.Max - px.Min, py.Max - py.Min),
            Square = EdgesInLine(mine, theirs, Turn(n, w, 0), x, y),
            AlongX = Named(-baseX, px.Min - slideX, px.Max - slideX, tx),
            AlongY = Named(-baseY, py.Min - slideY, py.Max - slideY, ty),
            PlacedX = px, PlacedY = py, TargetX = tx, TargetY = ty,
        };
    }

    // Axes in line.
    private static Landing Axes(Face mine, Face theirs, double turn, double along, bool flip, string? facePoints, string? againstPoints)
    {
        if (RoundAxis(mine) is not { } mineLine || RoundAxis(theirs) is not { } theirLine)
        {
            throw new Refused("swarf.place-not-round",
                $"Axes in line puts a round face's axis on another's, and {(RoundAxis(mine) is null ? "the Face" : "the face it goes against")} isn't a cylinder's or a cone's.",
                "Pick round faces (a peg's side and a hole's); for flat faces, choose On it or Flush with it.");
        }

        // Each axis the way it was picked: the part is turned to put them in line pointing the same way, so one that turned round at
        // a hair's tilt would turn the part right over.
        var (ap, ad) = Of(KeptWays.Of(mineLine, facePoints, "The Face's axis"));
        var (bp, bd) = Of(KeptWays.Of(theirLine, againstPoints, "The axis of the face it goes against"));
        var w = bd * (flip ? -1 : 1);
        var turned = Turn(ad, w, turn);
        var (c, t) = (V.Of(Centre(mine)), V.Of(Centre(theirs)));
        // The centres dropped onto their own axes: a half round face's centre is off its axis.
        var foot = ap + ad * (c - ap).Dot(ad);
        var at0 = bp + bd * (t - bp).Dot(bd);
        var at = at0 + w * along;
        var location = Rigid(turned, at - turned.Apply(foot));
        // How far each face runs along the line, from its centre: where their ends line up.
        var mineOutline = Outline(mine).Select(p => turned.Apply(V.Of(p) - foot)).ToList();
        var mineAlong = Extent(mineOutline, w);
        var theirsAlong = Extent(Outline(theirs).Select(p => V.Of(p) - at0).ToList(), w);
        var (x, _) = FrameXY(w);
        var across = mineOutline.Count == 0 ? 0 : mineOutline.Max(p => (p - w * p.Dot(w)).Length);
        var size = System.Math.Max(mineAlong.Max - mineAlong.Min, 2 * across);
        return new Landing
        {
            Location = location, Map = Mapping(turned, at - turned.Apply(foot)), M = turned.Rows, T = (at - turned.Apply(foot)).Array, At = at.Point, Base = at0.Point, Normal = w.Vector, X = x.Vector, Y = w.Cross(x).Vector, Size = size,
            Square = [0, 90, 180, -90],
            Ends = Named(0, mineAlong.Min, mineAlong.Max, theirsAlong, centre: "centred", edges: "ends in line"),
        };
    }

    // A round face's axis, running either way along it; null for any other face.
    private static Axis3D? RoundAxis(Face face) => face.GeometryKind is GeometryKind.Cylinder or GeometryKind.Cone ? face.AxisOfRotation : null;

    private static (V Point, V Direction) Of(Axis3D axis) => (V.Of(axis.Origin), V.Of(axis.Direction).Unit);

    /// <summary>Whether a round face's axis still points the way kept for it, so that it is the other face's that doesn't.</summary>
    public static bool Told(ShapeList<Face> face, string? points) =>
        points is not null && face.Count == 1 && RoundAxis(face[0]) is { } axis && KeptWays.Along(V.Of(axis.Direction).Vector, points) is not null;

    /// <summary>A face's centre: the centre of its area, which no rebuilding of the face moves.</summary>
    public static Point3D Centre(Face face) => face.Center(CenterOf.Mass) ?? throw new InvalidOperationException("Kerf gave a face no centre of area, which every face has.");

    // The points of a face's outline that every figure is read from: each edge's ends, and for a curved edge points along it.
    private static System.Collections.Generic.List<Point3D> Outline(Face face)
    {
        var points = new System.Collections.Generic.List<Point3D>();
        foreach (var edge in face.Edges())
        {
            var steps = edge.GeometryKind == GeometryKind.Line ? 1 : 32;
            for (var k = 0; k <= steps; k++)
            {
                points.Add(edge.PositionAt((double)k / steps));
            }
        }

        return points;
    }

    private static (double Min, double Max) Extent(System.Collections.Generic.IReadOnlyList<V> points, V along) =>
        points.Count == 0 ? (0, 0) : (points.Min(p => p.Dot(along)), points.Max(p => p.Dot(along)));

    // The named figures of one slide: the centre's, and each edge's on the matching edge of the other face (low on low, high
    // on high), the outline's extent read where the slide is nought. Figures a hair apart are one.
    private static System.Collections.Generic.IReadOnlyList<(double Value, string Name)> Named(double centred, double low, double high, (double Min, double Max) other,
        string centre = "centred", string edges = "edges in line")
    {
        var named = new System.Collections.Generic.List<(double Value, string Name)> { (centred, centre) };
        foreach (var value in new[] { other.Min - low, other.Max - high })
        {
            if (named.All(n => System.Math.Abs(n.Value - value) > 1e-9))
            {
                named.Add((value, edges));
            }
        }

        return named;
    }

    // The turns about the normal that put a straight edge of the placed face along a straight edge of the other, from the
    // placement with no turn, in (-180, 180]; a face with no straight edges has none.
    private static System.Collections.Generic.IReadOnlyList<double> EdgesInLine(Face mine, Face theirs, Turned unturned, V x, V y)
    {
        double Angle(V d) => System.Math.Atan2(d.Dot(y), d.Dot(x)) * 180 / System.Math.PI;
        var placed = mine.Edges().Where(e => e.GeometryKind == GeometryKind.Line).Select(e => Angle(unturned.Apply(V.Of(e.PositionAt(1)) - V.Of(e.PositionAt(0))))).ToList();
        var other = theirs.Edges().Where(e => e.GeometryKind == GeometryKind.Line).Select(e => Angle(V.Of(e.PositionAt(1)) - V.Of(e.PositionAt(0)))).ToList();
        var square = new System.Collections.Generic.List<double>();
        foreach (var p in placed)
        {
            foreach (var o in other)
            {
                foreach (var half in new[] { 0.0, 180.0 })
                {
                    var a = Normalised(o - p + half);
                    if (square.All(s => System.Math.Abs(s - a) > 1e-6))
                    {
                        square.Add(a);
                    }
                }
            }
        }

        square.Sort();
        return square;
    }

    private static double Normalised(double degrees)
    {
        var a = degrees % 360;
        a = a <= -180 ? a + 360 : a > 180 ? a - 360 : a;
        return System.Math.Abs(a) < 1e-9 ? 0 : System.Math.Abs(a - 180) < 1e-9 ? 180 : System.Math.Round(a, 9);
    }

    /// <summary>
    /// The turn that takes <paramref name="from"/> to <paramref name="to"/> by the rule, then <paramref name="degrees"/>
    /// more about <paramref name="to"/>. The rule has two regimes, each smooth within itself. Where the part must turn
    /// more than 142.5° (the two normals within <see cref="TurnedOverBand"/>, 37.5°, of opposite: a lid put on by its top,
    /// onto a face level or tilted), it is first turned right over about the one of its own X, Y and Z most nearly square
    /// to the face (X before Y before Z where they tie), then by the shortest arc the rest of the way; otherwise by the
    /// shortest arc alone, turned as little as possible. No smooth rule can exist across right over, so the answer changes
    /// at 142.5° only: a slope of 37.5°, between the roof and ramp angles makers draw (30°, 35°, 45°), never at a hair's tilt.
    /// </summary>
    private static Turned Turn(V from, V to, double degrees)
    {
        var (n, w) = (from.Unit, to.Unit);
        var apart = System.Math.Acos(System.Math.Clamp(n.Dot(w), -1, 1));
        Turned start;
        if (System.Math.PI - apart <= TurnedOverBand)
        {
            var own = new[] { new V(1, 0, 0), new V(0, 1, 0), new V(0, 0, 1) };
            var axis = own[0];
            foreach (var e in own)
            {
                if (System.Math.Abs(e.Dot(n)) < System.Math.Abs(axis.Dot(n)) - 1e-12)
                {
                    axis = e;
                }
            }

            var over = Turned.About((axis - n * axis.Dot(n)).Unit, System.Math.PI);
            start = Turned.Taking(over.Apply(n), w).Then(over);
        }
        else
        {
            start = Turned.Taking(n, w);
        }

        return Turned.About(w, degrees * System.Math.PI / 180).Then(start);
    }

    /// <summary>How near right over (radians short of a half turn) a part is turned right over first: 37.5°.</summary>
    public const double TurnedOverBand = 37.5 * System.Math.PI / 180;

    private static System.Func<Point3D, Point3D> Mapping(Turned turned, V move) => p => (turned.Apply(V.Of(p)) + move).Point;

    // A turn and then a move as Kerf's Location: the standard frame carried to where the turn and the move put it.
    private static Placement Rigid(Turned turned, V move) =>
        Placement.FromFrame(Frame3D.At(move.Point, turned.Apply(new V(1, 0, 0)).Vector, turned.Apply(new V(0, 0, 1)).Vector));

    // A face's own X and Y by Swarf's rule for a face's frame (D10: X the model's X dropped onto a face nearer flat than
    // upright, else Y the model's Z dropped onto it), the same sums as the Frame the rest of Swarf uses.
    private static (V X, V Y) FrameXY(V normal)
    {
        var n = normal.Unit;
        V x;
        if (System.Math.Abs(n.Z) >= System.Math.Sqrt(0.5) - 1e-9)
        {
            x = new V(1 - n.X * n.X, -n.X * n.Y, -n.X * n.Z);
        }
        else
        {
            var y0 = new V(-n.Z * n.X, -n.Z * n.Y, 1 - n.Z * n.Z);
            x = y0.Cross(n);
        }

        x = x.Unit;
        return (x, n.Cross(x));
    }

    /// <summary>What the placed part shares with the other, in words, where it is more than a hair: a lid inside its box
    /// is a real mistake, and touching is right. Null where they only touch. Where Kerf's Boolean fails or leaves the shared
    /// part in doubt (<see cref="Checks.Ask"/>), that they may overlap is said, never that they only touch.</summary>
    public static string? Overlap(Part placed, Part target)
    {
        var asked = Checks.Ask(placed.Intersect(target), placed.Shape, target.Shape);
        if (asked.Sure is not { } shared)
        {
            return "Whether the placed part goes into the part it is placed against isn't known: Kerf's Boolean that finds what they share failed or gave a warning " +
                   "that leaves it in doubt, so they may overlap.";
        }

        // The volumes measured as Swarf shows every volume (Volumes), so the shared part and the two compared are measured
        // alike, finer where a face is on an offset surface, where Kerf's usual measure can be quietly off (a part placed
        // against a shell of a turned spline: Kerf request 60). The exported program measures so with Kerf's own calls; Swarf
        // reads its kept figures, said unconfirmed where the finer measure failed.
        System.Func<Part, double> measure = Fine;
        // <not-exported>
        // The three figures measured together for the decision, their warnings the node's, each once (ForDecision); read
        // from what is kept after.
        _ = Volumes.ForDecision(shared, placed, target);
        measure = part => Volumes.Of(part).Value;
        // </not-exported>
        var volume = measure(shared);
        var least = System.Math.Min(measure(placed), measure(target));
        var said = $"{Figure(volume)} mm³";
        // <not-exported>
        said = Volumes.Of(shared).Said(said);
        // </not-exported>
        return volume > 1e-6 * System.Math.Max(least, 1)
            ? $"The placed part overlaps the part it is placed against by {said}: it goes into it, not onto it."
            : null;
    }

    // The face slid until no part of it is over the face it was put on (only where there is no gap: off a face with a gap is
    // the maker's own setting, and flush faces stand beside each other by design).
    public static string? OffTheFace(Landing landing)
    {
        static bool Meet((double Min, double Max) a, (double Min, double Max) b) => System.Math.Min(a.Max, b.Max) - System.Math.Max(a.Min, b.Min) > 1e-9;
        return Meet(landing.PlacedX, landing.TargetX) && Meet(landing.PlacedY, landing.TargetY)
            ? null
            : "The slide takes the face right off the face it is placed on: they are in one plane, but no part of one is over the other.";
    }

    // A volume as Swarf shows it, with Kerf's own calls: to 1e-10 where a face is on an offset surface, Kerf's usual figure
    // otherwise (Volumes, which keeps it).
    private static double Fine(Part part) =>
        part.Faces().Any(f => f.GeometryKind == GeometryKind.Offset)
            ? Warned.Kept(Kerf.Measurement.MeasureOperations.IntegrateVolume((Kerf.Topology.Shape)part.Shape, new Kerf.Measurement.MassOptions { Tolerance = 1e-10 })).Value
            : part.Volume;

    private static string Figure(double x)
    {
        var r = System.Math.Round(x, 3);
        return /*<*/Values.InWords.Figure(x, /*>*/(r == 0 ? 0 : r).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 3)/*>*/;
    }

    /// <summary>A direction or a point, for the placement's sums.</summary>
    private sealed record V(double X, double Y, double Z)
    {
        public static V Of(Point3D p) => new(p.X, p.Y, p.Z);

        public static V Of(Vector3D v) => new(v.X, v.Y, v.Z);

        public static V Of(Direction3D d) => new(d.X, d.Y, d.Z);

        public Point3D Point => new(X, Y, Z);

        public Vector3D Vector => new(X, Y, Z);

        public double[] Array => [X, Y, Z];

        public static V operator +(V a, V b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

        public static V operator -(V a, V b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        public static V operator -(V a) => new(-a.X, -a.Y, -a.Z);

        public static V operator *(V a, double k) => new(a.X * k, a.Y * k, a.Z * k);

        public double Dot(V b) => X * b.X + Y * b.Y + Z * b.Z;

        public V Cross(V b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);

        public double Length => System.Math.Sqrt(Dot(this));

        public V Unit => this * (1 / Length);
    }

    /// <summary>A turn, as where it takes the three standard directions.</summary>
    private sealed record Turned(V Xi, V Yj, V Zk)
    {
        public static Turned None => new(new V(1, 0, 0), new V(0, 1, 0), new V(0, 0, 1));

        public V Apply(V v) => Xi * v.X + Yj * v.Y + Zk * v.Z;

        /// <summary>The turn as a matrix, row by row (its columns are where X, Y and Z go).</summary>
        public double[] Rows => [Xi.X, Yj.X, Zk.X, Xi.Y, Yj.Y, Zk.Y, Xi.Z, Yj.Z, Zk.Z];

        public Turned Then(Turned first) => new(Apply(first.Xi), Apply(first.Yj), Apply(first.Zk));

        /// <summary>A turn about a unit direction by an angle in radians, anticlockwise seen from its tip (Rodrigues').</summary>
        public static Turned About(V k, double angle)
        {
            var (c, s) = (System.Math.Cos(angle), System.Math.Sin(angle));
            V R(V v) => v * c + k.Cross(v) * s + k * (k.Dot(v) * (1 - c));
            return new(R(new V(1, 0, 0)), R(new V(0, 1, 0)), R(new V(0, 0, 1)));
        }

        /// <summary>A turn taking one unit direction to another: the shortest; for opposite ones a half turn about the
        /// standard direction least along them, made square to them (any half turn does, and the rule settles it after).</summary>
        public static Turned Taking(V n, V w)
        {
            var axis = n.Cross(w);
            var (sin, cos) = (axis.Length, n.Dot(w));
            if (sin > 1e-12)
            {
                return About(axis * (1 / sin), System.Math.Atan2(sin, cos));
            }

            if (cos > 0)
            {
                return None;
            }

            var least = new[] { new V(1, 0, 0), new V(0, 1, 0), new V(0, 0, 1) }.OrderBy(e => System.Math.Abs(e.Dot(n))).First();
            return About(n.Cross(least).Unit, System.Math.PI);
        }
    }
    // </exported>
}
