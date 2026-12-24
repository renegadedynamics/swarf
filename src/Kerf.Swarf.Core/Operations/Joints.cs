using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Swarf's rules for joints (C9, C35; docs/assemblies.md): where one joint puts a part against another, and where a tree of them
/// puts every part of an assembly. A joint gives the place of one frame in another (<see cref="Between"/>); the places run out
/// from the parts that are fixed (<see cref="Places"/>), each a product of the one before, so nothing is solved and nothing is
/// approximate. What a tree can't say is refused by the names of the joints and the parts, never placed somewhere likely.
/// </summary>
public static class Joints
{
    // <exported>
    /// <summary>What a joint, or a tree of them, is refused by.</summary>
    public const string BadLimits = "swarf.joint-limits", PastLimit = "swarf.joint-past-limit", TwoFixed = "swarf.joint-two-fixed", Loop = "swarf.joint-loop",
                        NotHeld = "swarf.part-not-held", NothingFixed = "swarf.nothing-fixed", Grounded = "swarf.grounded-by-joints";

    /// <summary>
    /// A joint's value as it is used: the one given; or, where it is left free, the one it is shown at, which is 0 or the limit
    /// nearest to that unless another is given. Refused past a limit, never brought back to it.
    /// </summary>
    public static double Value(double? given, double? least, double? most, double? shown, string name, string unit)
    {
        // A sum that should come to the limit may miss it by a rounding.
        const double rounding = 1e-9;
        if (least > most + rounding)
        {
            throw new Refused(BadLimits, $"Its {name} is to be at least {Figure(least!.Value, unit)} and at most {Figure(most!.Value, unit)}, and no figure is both.", "Give the least the smaller figure of the two.");
        }

        var figure = given ?? shown ?? (least > 0 ? least.Value : most < 0 ? most.Value : 0);
        var past = figure < least - rounding ? least : figure > most + rounding ? most : null;
        return past is not { } limit ? figure
            : throw new Refused(PastLimit, $"Its {name} is {(given is null ? "free, and shown at " : "")}{Figure(figure, unit)}, {(figure < limit ? "under the least" : "past the most")} it may be, {Figure(limit, unit)}.",
                $"Give {(given is null ? $"{name} shown at" : name)} {(least is { } l && most is { } m ? $"a figure from {Figure(l, unit, up: true)} to {Figure(m, unit, up: false)}" : figure < limit ? $"at least {Figure(limit, unit, up: true)}" : $"at most {Figure(limit, unit, up: false)}")}, or change its limit.");
    }

    /// <summary>A ball's three turns, refused where together they tip it over by more than it may.</summary>
    public static Vector3D Tilted(double x, double y, double z, double? most)
    {
        // The angle between the way it points and the way it points at zero: only the first two tip it.
        var tilt = System.Math.Acos(System.Math.Clamp(System.Math.Cos(x * System.Math.PI / 180) * System.Math.Cos(y * System.Math.PI / 180), -1, 1)) * 180 / System.Math.PI;
        // Nearer upright or upside down than this, the sum above can't tell.
        return !(tilt > most + 1e-5) ? new Vector3D(x, y, z)
            : throw new Refused(PastLimit, $"Its Turn X and Turn Y tilt it by {Figure(tilt, "°")}, past the most it may be, {Figure(most!.Value, "°")}.", "Give Turn X and Turn Y smaller figures, or change Tilt at most.");
    }

    /// <summary>
    /// Where a joint puts the part that moves, in the shape of the other as that is drawn. The two frames meet with their X's the
    /// same way, and their Z's the same way or facing each other; the joint is moved by its offset, the part then moved and turned by the joint's
    /// values, all in the other part's frame, and its zero turned by its turn.
    /// </summary>
    /// <param name="move">The frame on the part that moves, in its shape.</param>
    /// <param name="against">The frame on the other part, in that part's shape.</param>
    /// <param name="facing">Whether the two Z's face each other.</param>
    /// <param name="offset">How far apart the two are held, along the other frame's X, Y and Z.</param>
    /// <param name="turn">How far round Z the part is held from where the X's agree, in degrees.</param>
    /// <param name="moved">How far the values move it, along the other frame's X, Y and Z.</param>
    /// <param name="turned">How far the values turn it, in degrees: about the other frame's X, then its Y, then its Z, none of which turn with it.</param>
    public static Placement Between(Frame3D move, Frame3D against, bool facing, Vector3D offset, double turn, Vector3D moved, Vector3D turned)
    {
        var held = facing ? Frame3D.At(move.Origin, move.XDirection, new Vector3D(-move.ZDirection.X, -move.ZDirection.Y, -move.ZDirection.Z)) : move;
        return Placement.FromFrame(against) * Placement.Translation(offset + moved) * About(new Vector3D(0, 0, 1), turned.Z) * About(new Vector3D(0, 1, 0), turned.Y) * About(new Vector3D(1, 0, 0), turned.X) *
               About(new Vector3D(0, 0, 1), turn) * Placement.FromFrame(held).Inverted();
    }

    /// <summary>
    /// Where every part of an assembly goes: the fixed ones where they are, and each of the rest where the one joint that reaches it from
    /// them puts it, with which joint that is (-1 for a fixed one). The order of the parts and of the joints changes nothing.
    /// </summary>
    /// <param name="parts">The parts, by name, each with its place where it is fixed.</param>
    /// <param name="joints">The joints: which part each moves, against which, by their places in <paramref name="parts"/>, and where it puts it (<see cref="Between"/>).</param>
    /// <param name="off">The joints that are off, the same way (-1 for a part that is off), each with why.</param>
    public static (Placement Place, int By)[] Places((string Name, Placement? At)[] parts, (string Name, int Moves, int Against, Placement Between)[] joints, (int Moves, int Against, string Why)[] off)
    {
        foreach (var joint in joints)
        {
            if (parts[joint.Moves].At is not null && parts[joint.Against].At is not null)
            {
                throw new Refused(TwoFixed, $"The joint {joint.Name} has nothing to place: {parts[joint.Moves].Name} and {parts[joint.Against].Name} are both fixed, by their own Offset and Angle.",
                    $"Set Placed by to Joints on the one that moves, or delete {joint.Name}.");
            }
        }

        var places = new (Placement Place, int By)?[parts.Length];
        var next = new System.Collections.Generic.Queue<int>();
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].At is { } still)
            {
                places[i] = (still, -1);
                next.Enqueue(i);
            }
        }

        while (next.Count > 0)
        {
            var from = next.Dequeue();
            for (var j = 0; j < joints.Length; j++)
            {
                var (_, moves, against, between) = joints[j];
                if (moves != from && against != from || places[from]!.Value.By == j)
                {
                    continue;
                }

                var to = moves == from ? against : moves;
                if (places[to] is { } there)
                {
                    if (there.By == j)
                    {
                        continue; // already looked along from the other end
                    }

                    throw Looped(parts, joints, places, from, to, j);
                }

                places[to] = (places[from]!.Value.Place * (to == moves ? between : between.Inverted()), j);
                next.Enqueue(to);
            }
        }

        var left = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(System.Linq.Enumerable.Range(0, parts.Length), i => places[i] is null));
        if (left.Count > 0)
        {
            var why = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Distinct(System.Linq.Enumerable.Select(System.Linq.Enumerable.Where(off, o => left.Contains(o.Moves) || left.Contains(o.Against)), o => o.Why)));
            var names = Listed(System.Linq.Enumerable.Select(left, i => parts[i].Name));
            var it = left.Count == 1 ? "it" : "them";
            throw why.Count == 0 && System.Array.TrueForAll(parts, p => p.At is null)
                ? new Refused(NothingFixed, $"{(parts.Length == 1 ? $"{names} is" : "Every part is")} placed by joints, so there is no part that stays still for {it} to be placed from.",
                    "Set Placed by to Offset and turn on the part that stays still.")
                : new Refused(NotHeld, $"Nothing holds {names}: no joint reaches {it} from a fixed part{(why.Count == 0 ? "" : $", as {Listed(why)}")}.",
                    $"{(why.Count == 0 ? $"Join {it} to a part that is held" : "Unsuppress what is suppressed")}, or set Placed by to Offset and turn.");
        }

        return System.Array.ConvertAll(places, p => p!.Value);
    }

    /// <summary>A part said to stay still that joints are to move.</summary>
    public static void NotGrounded(string part, bool grounded)
    {
        if (grounded)
        {
            throw new Refused(Grounded, $"{part} is grounded, so it stays still, and it is placed by joints, which move it.", "Set Placed by to Offset and turn, or Grounded to no.");
        }
    }

    // The joints that go round from one part to another and back by one more: each part's joints back to a fixed part, without those both share.
    private static Refused Looped((string Name, Placement? At)[] parts, (string Name, int Moves, int Against, Placement Between)[] joints, (Placement Place, int By)?[] places, int one, int other, int closing)
    {
        (System.Collections.Generic.HashSet<int> Joints, int Root) Back(int part)
        {
            var on = new System.Collections.Generic.HashSet<int>();
            while (places[part]!.Value.By is >= 0 and var by)
            {
                on.Add(by);
                part = joints[by].Moves == part ? joints[by].Against : joints[by].Moves;
            }

            return (on, part);
        }

        var ((round, start), (back, end)) = (Back(one), Back(other));
        round.SymmetricExceptWith(back);
        round.Add(closing);
        var names = Listed(System.Linq.Enumerable.Select(System.Linq.Enumerable.Order(round), j => joints[j].Name));
        return new Refused(Loop, start == end ? $"The joints {names} make a loop, so they would place a part twice, and Swarf can't work out a loop yet."
                : $"The joints {names} run from one fixed part, {parts[System.Math.Min(start, end)].Name}, to another, {parts[System.Math.Max(start, end)].Name}, so they would place a part twice, and Swarf can't work that out yet.",
            round.Count == 2 && start == end ? "Suppress or delete one of them: one is enough to hold the part, as with two hinges on one lid, which turn about one line."
                : $"Suppress or delete one of them{(start == end ? "" : ", or set Placed by to Joints on one of the two")}.");
    }

    private static Placement About(Vector3D way, double degrees) =>
        degrees == 0 ? Placement.Identity : Placement.Rotation(new Axis3D(new Point3D(0, 0, 0), new Direction3D(way.X, way.Y, way.Z)), Angle.FromDegrees(degrees));

    // To four places, or to as many as show what is past a limit by less. A figure to give is rounded so that it can be given.
    private static string Figure(double x, string unit, bool? up = null)
    {
        var text = x.ToString(System.Math.Abs(x * 1e4 - System.Math.Round(x * 1e4)) < 1e-3 ? "0.####" : "0.#########", System.Globalization.CultureInfo.InvariantCulture);
        return /*<*/(unit == " mm" ? Values.InWords.Figure(x, text, null, up) : /*>*/text/*<*/)/*>*/ + unit;
    }

    private static string Listed(System.Collections.Generic.IEnumerable<string> names)
    {
        var all = System.Linq.Enumerable.ToList(names);
        return all.Count == 1 ? all[0] : string.Join(", ", System.Linq.Enumerable.Take(all, all.Count - 1)) + " and " + all[^1];
    }
    // </exported>

    /// <summary>The kinds of joint, by key.</summary>
    public const string Rigid = "rigid", Revolute = "revolute", Slider = "slider", Cylindrical = "cylindrical", Planar = "planar", Ball = "ball";

    /// <summary>How near a part must be to what a joint's kind can hold, for a joint to be made where the parts are: in millimetres and in degrees.</summary>
    public const double AsBuiltWithin = 1e-4;

    /// <summary>What a joint would be with its parts where they are: which way its Z's run, what holds them apart, and the values.</summary>
    public sealed record Built(bool Facing, Vector3D Offset, double Turn, Vector3D Moved, Vector3D Turned);

    /// <summary>
    /// A joint of a kind that leaves its parts where they stand. What the kind can hold only by its offset or its turn goes there; what it
    /// can't hold at all is refused, by how far out it is.
    /// </summary>
    /// <param name="type">The kind.</param>
    /// <param name="move">The frame on the part that moves, where that part is.</param>
    /// <param name="against">The other, where that is.</param>
    public static Built AsBuilt(string type, Frame3D move, Frame3D against)
    {
        static Vector3D V(Direction3D d) => new(d.X, d.Y, d.Z);
        var (x, y, z) = (V(against.XDirection), V(against.YDirection), V(against.ZDirection));
        Vector3D In(Vector3D v) => new(Clean(v.Dot(x)), Clean(v.Dot(y)), Clean(v.Dot(z)));
        var facing = V(move.ZDirection).Dot(z) < 0;
        var apart = In(move.Origin - against.Origin);
        // The part's X and Z in the other's frame, with its Z the way it is at zero.
        var (px, pz) = (In(V(move.XDirection)), In(V(move.ZDirection)) * (facing ? -1 : 1));
        if (type == Ball)
        {
            var off = System.Math.Sqrt(apart.Dot(apart));
            if (off > AsBuiltWithin)
            {
                throw new Refused("swarf.joint-as-built", $"A ball's two centres are one, and these are {Said(off, " mm")} apart.", "Move one part so that they meet, or choose another kind of joint.");
            }

            // R = Rz Ry Rx: its columns are the part's X, Y and Z.
            var py = pz.Cross(px);
            var ry = System.Math.Atan2(-px.Z, System.Math.Sqrt(py.Z * py.Z + pz.Z * pz.Z));
            // Straight up or down, X and Z turn about one line, and all of it is given to Z.
            var level = System.Math.Abs(px.Z) > 1 - 1e-12;
            var (rx, rz) = level ? (0, System.Math.Atan2(-py.X, py.Y)) : (System.Math.Atan2(py.Z, pz.Z), System.Math.Atan2(px.Y, px.X));
            return new(facing, default, 0, default, new(Degrees(rx), Degrees(ry), Degrees(rz)));
        }

        var tilt = System.Math.Atan2(System.Math.Sqrt(pz.X * pz.X + pz.Y * pz.Y), pz.Z) * 180 / System.Math.PI;
        if (tilt > AsBuiltWithin)
        {
            throw new Refused("swarf.joint-as-built", $"{(type == Planar ? "What slides flat is level with what it slides on" : $"The two picks of a {Called(type)} point along one line, or straight against each other")}, and these are {Said(tilt, "°")} out.",
                "Turn one part so that they do, or pick others.");
        }

        var across = System.Math.Sqrt(apart.X * apart.X + apart.Y * apart.Y);
        if (type is Revolute or Cylindrical && across > AsBuiltWithin)
        {
            throw new Refused("swarf.joint-as-built", $"A {Called(type)} has one axis, and these two are {Said(across, " mm")} apart.", "Move one part so that they meet, or choose Fix or Slide.");
        }

        var round = Degrees(System.Math.Atan2(px.Y, px.X));
        var along = new Vector3D(0, 0, apart.Z);
        var flat = new Vector3D(apart.X, apart.Y, 0);
        return type switch
        {
            Rigid => new(facing, apart, round, default, default),
            Revolute => new(facing, along, 0, default, new(0, 0, round)),
            Slider => new(facing, flat, round, along, default),
            Cylindrical => new(facing, default, 0, along, new(0, 0, round)),
            Planar => new(facing, along, 0, flat, new(0, 0, round)),
            _ => throw new System.ArgumentException($"No joint {type}.", nameof(type)),
        };
    }

    // What is only a rounding is nothing, so a figure is written as a maker would.
    private static double Clean(double x) => System.Math.Round(x, 10) + 0.0;

    private static double Degrees(double radians) => System.Math.Round(radians * 180 / System.Math.PI, 9) + 0.0 is var d && d == -180 ? 180 : d;

    /// <summary>A kind of joint as the buttons that make it say it.</summary>
    public static string Called(string type) => type switch { Revolute => "hinge", Rigid => "fixed joint", Slider => "slide", Cylindrical => "joint that turns and slides", Planar => "joint that slides flat", _ => "ball" };

    private static string Said(double x, string unit)
    {
        var text = x < 0.001 ? x.ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture) : Values.NumberValue.Format(System.Math.Round(x, 3));
        return (unit == " mm" ? Values.InWords.Figure(x, text, x < 0.001 ? 5 : 3) : text) + unit;
    }
}
