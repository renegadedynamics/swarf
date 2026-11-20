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
        Documentation = "A solid mirrored about a plane through the origin (YZ mirrors across X, XZ across Y, XY across Z), the plane moved along " +
                        "its normal by the offset: joined to the solid by default, so half a part becomes the whole.",
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "mirror", Documentation = "The solid to mirror." },
            ChoiceOf("plane", "Plane", [Planes[2], Planes[1], Planes[0]], "yz") with
            {
                Documentation = "The plane it's mirrored about, through the origin: YZ mirrors across X, XZ across Y, XY across Z.",
            },
            SignedLength("offset", "Offset", 0) with { Documentation = "Moves the plane along its normal." },
            .. Combining("mirror"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("shape", carriesOn: "shape").OrCarriesOn("target"),
        Evaluate = i =>
        {
            var plane = PlaneNamed(i.Choice("plane")).Offset(i.Number("offset"));
            return Combined(i, "mirror", Kerf.Modeling.Operations.Mirror(i.Part("shape"), plane));
        },
        Export = e => Combined(e, $"Mirror({e["shape"]}, Plane.{KerfName(e["plane"])}.Offset({e["offset"]}))"),
    };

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
            return Combined(i, "pattern", Joined(shape, copies));
        },
        Export = e => Combined(e, $"{e["shape"]}.Add(Enumerable.Range(1, (int){e["count"]} - 1).Select(n => (Shape)(new Location(n * {e["step"]}) * {e["shape"]}).Shape)).Value"),
    };

    private static Operation PatternCircle() => new()
    {
        Id = "op.pattern-circle", DisplayName = "Pattern round a circle", Category = "Patterns", Icon = "orbit", NameStem = "pattern",
        Documentation = "Copies of a solid turned about an axis through the origin, the solid itself the first, spread over the angle (360° all the " +
                        "way round): joined to it by default, or cut from a target (a bolt circle).",
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "copy", Documentation = "The solid to copy." },
            Count(6),
            ChoiceOf("axis", "Axis", Axes, "z") with { Documentation = "The axis the copies turn about, through the origin." },
            new Parameter("angle", "Angle", ValueKind.Number)
            {
                Dimension = Dimension.Angle, Default = new NumberValue(360, Dimension.Angle), Minimum = 0, MinimumExclusive = true, Maximum = 360,
                Documentation = "How far round the copies go: all the way (360°), or from the first copy to the last.",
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

            var count = (int)i.Number("count");
            var step = AngleStep(i.Number("angle"), count);
            var shape = i.Part("shape");
            var axis = AxisOf(i.Choice("axis"));
            var copies = Enumerable.Range(1, count - 1).Select(n => (Shape)shape.Rotate(axis, n * step).Shape);
            return Combined(i, "pattern", Joined(shape, copies));
        },
        Export = e =>
        {
            // 360° all the way round: the step is a share of it; less, the first copy and the last are the angle apart.
            var step = e.Literal("angle") is NumberValue { Number: 360 } ? $"360.0 / {e["count"]}" : $"{e["angle"]} / ({e["count"]} - 1)";
            return Combined(e, $"{e["shape"]}.Add(Enumerable.Range(1, (int){e["count"]} - 1).Select(n => (Shape){e["shape"]}.Rotate(Axis.{KerfName(e["axis"])}, n * {step}).Shape)).Value");
        },
    };

    private static Parameter Count(double @default = 3) =>
        new("count", "Count", ValueKind.Number)
        {
            Dimension = Dimension.None, Default = new NumberValue(@default, Dimension.None), Minimum = 1, Maximum = 1000,
            Documentation = "How many, the solid itself included: a whole number.",
        };

    // A count is a whole number: rounding 2.5 quietly would be wrong (it must be loud).
    private static ErrorValue? Whole(Inputs i, string name) =>
        i.Number(name) != Math.Floor(i.Number(name))
            ? new ErrorValue("swarf.whole-number", $"The count must be a whole number; it is {NumberValue.Format(i.Number(name))}.")
            : null;

    // All the way round, the copies share 360°; less, the first and last copies are the angle apart.
    private static double AngleStep(double angle, int count) => count <= 1 ? 0 : angle >= 360 ? 360.0 / count : angle / (count - 1);

    private static Result<Part> Joined(Part shape, IEnumerable<Shape> copies)
    {
        var list = copies.ToList();
        return shape.Add(list); // adding nothing (a count of 1) gives the shape itself
    }

    private static Plane PlaneNamed(string key) => key switch
    {
        "xy" => Plane.XY,
        "xz" => Plane.XZ,
        "yz" => Plane.YZ,
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Not a plane."),
    };
}
