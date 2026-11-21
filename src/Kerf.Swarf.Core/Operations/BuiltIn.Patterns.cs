using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Mirror and patterns (roadmap: more of Kerf 0.7.0's operations; owner, 16 November 2026): copies of a solid, joined to
/// it, cutting a target, or on their own (C22's Result and Target). A new node joins the solid it copies: model half and
/// mirror it; a row of bosses. For holes, choose Cut and the plate as the target.
/// </summary>
public static partial class BuiltIn
{
    private static IEnumerable<Operation> Patterns() => [Mirror(), PatternLine(), PatternCircle()];

    private static Operation Mirror() => new()
    {
        Id = "op.mirror", DisplayName = "Mirror", Category = "Patterns", Icon = "split", NameStem = "mirrored",
        Documentation = "A solid mirrored about a plane: YZ (across X), XZ (across Y), XY (across Z), a plane node, or a flat face, so a part " +
                        "mirrors about its own side. Joined to the solid by default, so half a part becomes the whole. " + Normals,
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "mirror", Documentation = "The solid to mirror." },
            PlaneInput("plane", "Plane", "YZ") with
            {
                Documentation = "The plane it's mirrored about: a standard plane (YZ mirrors across X, XZ across Y, XY across Z), moved along its " +
                                "normal if need be (YZ + 20 mm), a plane node, or a flat face picked in the view.",
            },
            .. Combining("mirror"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("shape", carriesOn: "shape").OrCarriesOn("target"),
        Evaluate = i =>
        {
            var (shape, plane) = (i.Part("shape"), i.Plane("plane"));
            var mirrored = Kerf.Modeling.Operations.Mirror(shape, plane);
            var result = Combined(i, "mirror", mirrored);
            return result is PartValue && OntoItself(shape, mirrored)
                ? result with
                {
                    Warnings =
                    [
                        .. result.Warnings,
                        new Notice(MirrorSame, $"The mirror is the solid itself: the plane, {Planes.Describe(plane, NumberUnit.Millimetre)}, cuts it into " +
                                               "two halves that mirror each other, so mirroring changes nothing.")
                        {
                            Try = "Mirror about the solid's side: pick that face in the view as the plane, or move the plane there " +
                                  "(YZ + 5 mm, for a box 10 mm long centred over the origin). Half a part, mirrored about its edge, becomes the whole.",
                        },
                    ],
                }
                : result;
        },
        Export = e => Combined(e, $"Mirror({e["shape"]}, {e["plane"]})"),
    };

    /// <summary>The warning of a mirror that lands on the solid it mirrors, so changes nothing.</summary>
    public const string MirrorSame = "swarf.mirror-same";

    // Whether a mirrored copy fills the same space as the solid: what they share is the whole of both. A Boolean that
    // fails here proves nothing, so says nothing.
    private static bool OntoItself(Part shape, Part mirrored)
    {
        static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(b));
        return Same(mirrored.Volume, shape.Volume) && shape.Common(mirrored).TryGetValue(out var shared) && Same(shared.Volume, shape.Volume);
    }

    private static Operation PatternLine() => new()
    {
        Id = "op.pattern-line", DisplayName = "Pattern in a line", Category = "Patterns", Icon = "layout-grid", NameStem = "pattern",
        Documentation = "Copies of a solid in a line, the step apart, the solid itself the first: joined to it by default (a row of bosses), or cut " +
                        "from a target (a row of holes in a plate). A pattern of a pattern makes a grid.",
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "copy", Documentation = "The solid to copy." },
            new Parameter("step", "Step", ValueKind.Vector)
            {
                Default = new VectorValue(10, 0, 0),
                Documentation = "From one copy to the next, in millimetres.",
            },
            Count(), .. Combining("pattern"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("shape", carriesOn: "shape").OrCarriesOn("target"),
        Evaluate = i =>
        {
            if (Whole(i, "count") is { } wrong)
            {
                return wrong;
            }

            var step = i.Vector("step");
            var shape = i.Part("shape");
            var copies = Enumerable.Range(1, (int)i.Number("count") - 1)
                                   .Select(n => (Shape)(new Location(new Vector3D(n * step.X, n * step.Y, n * step.Z)) * shape).Shape);
            return Patterned(i, shape, copies, "Give a Step that moves each copy clear of the last: (0, 0, 0) leaves every copy where the solid is.");
        },
        Export = e => Combined(e, $"{e["shape"]}.Add(Enumerable.Range(1, (int){e["count"]} - 1).Select(n => (Shape)(new Location(n * {e["step"]}) * {e["shape"]}).Shape)).Value"),
    };

    private static Operation PatternCircle() => new()
    {
        Id = "op.pattern-circle", DisplayName = "Pattern round a circle", Category = "Patterns", Icon = "orbit", NameStem = "pattern",
        Documentation = "Copies of a solid turned about an axis, the solid itself the first, spread over the angle (360° all the way round): " +
                        "joined to it by default, or cut from a target (a bolt circle). The axis is X, Y or Z through the origin, an axis node, a " +
                        "straight edge, or a round face's axis (a ring of holes round a boss). " + Turning,
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "copy", Documentation = "The solid to copy." },
            Count(6),
            AxisInput("axis", "Axis", "Z") with
            {
                Documentation = "The axis the copies turn about: X, Y or Z through the origin, an axis node, a straight edge, or a round face.",
            },
            new Parameter("angle", "Angle", ValueKind.Number)
            {
                Dimension = Dimension.Angle, Default = new NumberValue(360, Dimension.Angle), Minimum = -360, Maximum = 360,
                Documentation = "How far round the copies go: all the way (360°), or from the first copy to the last; positive is anticlockwise, " +
                                "seen from the axis's tip, negative the other way.",
            },
            .. Combining("pattern"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("shape", carriesOn: "shape").OrCarriesOn("target"),
        Evaluate = i =>
        {
            if (Whole(i, "count") is { } wrong)
            {
                return wrong;
            }

            if (NoTurn(i.Number("angle")) is { } none)
            {
                return none;
            }

            var count = (int)i.Number("count");
            var step = AngleStep(i.Number("angle"), count);
            var shape = i.Part("shape");
            var axis = i.Axis("axis");
            var copies = Enumerable.Range(1, count - 1).Select(n => (Shape)shape.Rotate(axis, n * step).Shape);
            return Patterned(i, shape, copies, "Turn it about an axis away from the solid's middle: a round part turned about its own axis stays where it is. " +
                                               "Move the solid off the axis first, or choose another Axis.");
        },
        Export = e =>
        {
            // 360° all the way round: the step is a share of it; less, the first copy and the last are the angle apart.
            var step = e.Literal("angle") is NumberValue { Number: 360 or -360 } n ? $"{NumberValue.Format(n.Number)}.0 / {e["count"]}" : $"{e["angle"]} / ({e["count"]} - 1)";
            return Combined(e, $"{e["shape"]}.Add(Enumerable.Range(1, (int){e["count"]} - 1).Select(n => (Shape){e["shape"]}.Rotate({e["axis"]}, n * {step}).Shape)).Value");
        },
    };

    private static Parameter Count(double @default = 3) =>
        new("count", "Count", ValueKind.Number)
        {
            Dimension = Dimension.None, Default = new NumberValue(@default, Dimension.None), Minimum = 1, Maximum = 1000,
            Documentation = "How many, the solid itself included: a whole number, 2 or more to make any copies (1 is the solid alone, and says so).",
        };

    /// <summary>The warning of a pattern that makes no copies: a count of 1.</summary>
    public const string PatternOne = "swarf.pattern-one";

    /// <summary>The warning of a pattern whose copies all land on the solid itself, so it changes nothing.</summary>
    public const string PatternSame = "swarf.pattern-same";

    // A count is a whole number: rounding 2.5 quietly would be wrong (it must be loud). Below 1, the parameter's own
    // check has said so before the node runs ("Count must be at least 1; it is 0.").
    private static ErrorValue? Whole(Inputs i, string name) =>
        i.Number(name) != Math.Floor(i.Number(name))
            ? new ErrorValue("swarf.whole-number", $"Count must be a whole number; it is {NumberValue.Format(i.Number(name))}.")
            {
                Try = "Give how many there are, the solid itself included: 3 is the solid and two copies.",
            }
            : null;

    // The pattern, combined as the node says, and said where it adds nothing (wrong must be loud): a count of 1 is the
    // solid alone, and copies that all land on it (a round part turned about its own axis) add nothing. Either result is
    // given as it is, since a count driven by a number may be 1 on purpose, but never in silence. A Boolean that fails
    // here proves nothing, so says nothing, as Mirror's check.
    private static Value Patterned(Inputs i, Part shape, IEnumerable<Shape> copies, string same)
    {
        var list = copies.ToList();
        var joined = shape.Add(list); // adding nothing (a count of 1) gives the shape itself
        var result = Combined(i, "pattern", joined);
        if (result is not PartValue)
        {
            return result;
        }

        static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(b));
        var warning = list.Count == 0
            ? new Notice(PatternOne, "A count of 1 makes no copies: the pattern is the solid alone.")
            {
                Try = "Give Count 2 or more: it is how many there are, the solid itself included.",
            }
            : joined.TryGetValue(out var all) && Same(all.Volume, shape.Volume) && Lands(shape, list)
                ? new Notice(PatternSame, "Every copy lands on the solid itself, so the pattern adds nothing to it.") { Try = same }
                : null;
        return warning is null ? result : result with { Warnings = [.. result.Warnings, warning] };
    }

    // Whether every copy lies where the solid is, copy by copy, to the modelling tolerance a point on a face is judged by
    // (Holes.OnFace): each corner of each copy is a corner of the solid or on it. The volumes alone can't tell, as a speck
    // added to a big solid (a 1 mm pin on a metre-square plate) is less than their rounding; this is asked only once the
    // volumes agree, and stops at the first corner off the solid, so a pattern that adds something pays nothing for it.
    private static bool Lands(Part shape, IReadOnlyList<Shape> copies)
    {
        static (long, long, long) Key(Point3D p) => ((long)Math.Round(p.X * 1e6), (long)Math.Round(p.Y * 1e6), (long)Math.Round(p.Z * 1e6));
        var corners = shape.Shape.Vertices().Select(v => Key(v.Center())).ToHashSet();
        foreach (var copy in copies)
        {
            foreach (var vertex in copy.Vertices())
            {
                var at = vertex.Center();
                if (!corners.Contains(Key(at)) && shape.Shape.DistanceTo(at) > Holes.OnFace)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // All the way round, the copies share 360°; less, the first and last copies are the angle apart.
    // All the way round either way (±360°): a share of it; less, the first copy and the last are the angle apart.
    private static double AngleStep(double angle, int count) => count <= 1 ? 0 : Math.Abs(angle) >= 360 ? angle / count : angle / (count - 1);

    /// <summary>A turn of nothing, refused: a negative angle turns the other way (D10), so the range is ±360° but not 0.</summary>
    internal static ErrorValue? NoTurn(double angle) => angle == 0
        ? new ErrorValue("swarf.zero-angle", "The angle can't be 0°: give a positive angle to turn anticlockwise, seen from the axis's tip, or a negative one for the other way.")
        : null;
}
