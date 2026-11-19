using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Holes for screws (release 0.1.0, B11): plain, counterbored or countersunk holes at a sketch's points, cut into the
/// solid they lie on (Kerf's MakeHole, MakeCounterBoreHole and MakeCounterSinkHole). Sizes for M3 to M8 screws come from
/// <see cref="Holes.Screws"/>; Custom takes them by hand. Each hole goes into the face its point is on, so a sketch placed
/// on a face drills into it, and one drawn where the solid starts drills into that.
/// </summary>
public static partial class BuiltIn
{
    private static ChoiceOption[] HoleKinds => [new("plain", "Plain"), new("counterbored", "Counterbored"), new("countersunk", "Countersunk")];

    private const string CustomSize = "custom";

    // A screw's key is its name in lower case ("m3" for M3), as every choice's key is (D15 of docs/format-4.md).
    private static ChoiceOption[] HoleSizes => [.. Holes.Screws.Keys.Select(k => new ChoiceOption(k.ToLowerInvariant(), k)), new(CustomSize, "Custom")];

    private static ScrewSize ScrewOf(string key) => Holes.Screws[key.ToUpperInvariant()];

    private const string Through = "through";

    private static ChoiceOption[] HoleEnds => [new(Through, "Through"), new("to-depth", "To a depth")];

    private static Operation Hole() => new()
    {
        Id = "op.hole", DisplayName = "Hole", Category = "Features", Icon = "circle-dot", NameStem = "holes",
        Documentation = "Holes for screws at a sketch's points, cut into the solid: plain, counterbored for a socket head cap screw, or countersunk " +
                        "for a countersunk screw. Sizes for M3 to M8 screws (ISO 273 normal clearance; DIN 974-1 counterbores for ISO 4762 " +
                        "heads; 90° countersinks for ISO 10642 heads), or Custom to give them by hand. Each hole goes into the face its point " +
                        "is on: draw the points in a constrained sketch and place it on the face to drill.",
        Parameters =
        [
            SketchInput("sketch", "Points", above: true) with
            {
                Documentation = "A sketch whose points are where the holes go: a constrained sketch's points, each on a face of the solid.",
            },
            Solid("shape", "Shape", above: false) with
            {
                FilledFromSketch = true,
                Documentation = "The solid to drill. A new node fills it in from the face its sketch is placed on.",
            },
            ChoiceOf("kind", "Kind", HoleKinds, "plain") with
            {
                Documentation = "A plain hole; counterbored, so a socket head cap screw's head sits below the surface; or countersunk, so a " +
                                "countersunk screw's head sits flush.",
            },
            ChoiceOf("size", "Size", HoleSizes, "m3") with
            {
                Documentation = "The screw: its clearance hole, counterbore and countersink are filled in from the standards. Custom gives them " +
                                "by hand.",
            },
            Length("diameter", "Diameter", 3.4) with
            {
                OnlyWhen = new UsedWhen("size", [CustomSize]),
                Documentation = "The hole's diameter: the screw's, and a little more so it passes through.",
            },
            Length("head", "Head diameter", 6.5) with
            {
                OnlyWhen = new UsedWhen("size", [CustomSize]),
                Documentation = "For a counterbored or countersunk hole: the counterbore's or countersink's diameter, more than the hole's.",
            },
            Length("bore", "Counterbore depth", 3.4) with
            {
                OnlyWhen = new UsedWhen("size", [CustomSize]),
                Documentation = "For a counterbored hole: how deep the counterbore goes, the screw head's height and a little more.",
            },
            new Parameter("angle", "Countersink angle", ValueKind.Number)
            {
                Dimension = Dimension.Angle, Default = new NumberValue(Holes.CountersinkAngle, Dimension.Angle), Minimum = 0, MinimumExclusive = true,
                Maximum = 179,
                OnlyWhen = new UsedWhen("size", [CustomSize]),
                Documentation = "For a countersunk hole: the countersink's included angle, 90° for metric screws (82° for most imperial ones).",
            },
            ChoiceOf("ends", "Ends", HoleEnds, Through) with
            {
                Documentation = "Right through the solid, or to a depth.",
            },
            Length("depth", "Depth", 10) with
            {
                OnlyWhen = new UsedWhen("ends", ["to-depth"]),
                Documentation = "How deep the hole goes from the surface, its counterbore or countersink included.",
            },
        ],
        Output = ValueKind.Part,
        Evaluate = EvaluateHoles,
        Export = ExportHoles,
    };

    /// <summary>A hole's sizes, as Kerf takes them: radii, the counterbore's depth, and the countersink's angle.</summary>
    private sealed record HoleSizing(double Radius, double HeadRadius, double BoreDepth, double Angle);

    private static HoleSizing SizingOf(Inputs i) => i.Choice("size") switch
    {
        CustomSize => new(i.Number("diameter") / 2, i.Number("head") / 2, i.Number("bore"), i.Number("angle")),
        var size => ScrewOf(size) is var s
            ? new(s.Clearance / 2, (i.Choice("kind") == "countersunk" ? s.CountersinkDiameter : s.CounterboreDiameter) / 2, s.CounterboreDepth,
                  Holes.CountersinkAngle)
            : throw new InvalidOperationException(size),
    };

    private static Value EvaluateHoles(Inputs i)
    {
        var sketch = i.Sketch("sketch");
        var shape = i.Part("shape");
        var kind = i.Choice("kind");
        var points = Holes.PointsOf(sketch);
        if (points.Count == 0)
        {
            return new ErrorValue("swarf.no-points", "The sketch has no points to put holes at. Draw them in a constrained sketch (the Point tool), " +
                                                     "and place it on the face to drill.");
        }

        var (locations, problem) = Holes.Locations(shape, points);
        if (problem is not null)
        {
            return new ErrorValue("swarf.hole-point", problem);
        }

        var size = SizingOf(i);
        var through = i.Choice("ends") == Through;
        var depth = through ? Holes.ThroughDepth(shape) : i.Number("depth");
        if (Refused(kind, size, through, depth) is { } refused)
        {
            return refused;
        }

        var made = kind switch
        {
            "counterbored" => Kerf.Modeling.Operations.MakeCounterBoreHole(size.Radius, size.HeadRadius, size.BoreDepth, depth),
            "countersunk" => Kerf.Modeling.Operations.MakeCounterSinkHole(size.Radius, size.HeadRadius, depth, size.Angle),
            _ => Kerf.Modeling.Operations.MakeHole(size.Radius, depth),
        };
        if (!made.TryGetValue(out var hole))
        {
            return ErrorValue.From(made.Error!);
        }

        var tools = locations!.Select(l => (Shape)(l * hole).Shape).ToList();
        return Checked("op.cut", shape, hole, Results.From(shape.Subtract(tools)), "hole", "solid",
                       "Are the points on the solid, and the depth right?");
    }

    /// <summary>
    /// Sizes that would make a hole other than the one asked for, refused rather than cut (wrong must be loud): a head no
    /// wider than the hole, a counterbore as deep as the hole, or a countersink whose cone would poke out below a blind
    /// hole's floor (Kerf's countersink is a whole cone, to its tip).
    /// </summary>
    private static ErrorValue? Refused(string kind, HoleSizing size, bool through, double depth)
    {
        string F(double x) => NumberValue.Format(x);
        if (kind != "plain" && size.HeadRadius <= size.Radius)
        {
            return new ErrorValue("swarf.hole-size", $"The {(kind == "counterbored" ? "counterbore" : "countersink")} must be wider than the hole: its diameter is " +
                                                     $"{F(2 * size.HeadRadius)} mm, and the hole's {F(2 * size.Radius)} mm.");
        }

        if (kind == "counterbored" && !through && depth <= size.BoreDepth)
        {
            return new ErrorValue("swarf.hole-size", $"The hole must be deeper than its counterbore: it is {F(depth)} mm deep, and the counterbore {F(size.BoreDepth)} mm.");
        }

        var cone = size.HeadRadius / Math.Tan(size.Angle / 2 * Math.PI / 180);
        if (kind == "countersunk" && !through && depth < cone)
        {
            return new ErrorValue("swarf.hole-size", $"The hole must be at least {F(cone)} mm deep, the depth of the countersink's cone to its tip, or the tip " +
                                                     $"would poke out below the hole's floor; it is {F(depth)} mm deep.");
        }

        return null;
    }

    private static string ExportHoles(ExportInputs e)
    {
        string Chosen(string name) => (e.Literal(name) as ChoiceValue)?.Choice ??
                                      throw new InvalidOperationException($"A hole's {name} must be chosen in the node, not taken from another.");
        var kind = Chosen("kind");
        var size = Chosen("size");
        var depth = Chosen("ends") == Through ? $"ThroughDepth({e["shape"]})" : e["depth"];
        string radius, head, bore, angle;
        if (size == CustomSize)
        {
            (radius, head, bore, angle) = ($"{e["diameter"]} / 2", $"{e["head"]} / 2", e["bore"], e["angle"]);
        }
        else
        {
            var s = ScrewOf(size);
            (radius, head, bore, angle) = (Results.CSharp(s.Clearance / 2),
                Results.CSharp((kind == "countersunk" ? s.CountersinkDiameter : s.CounterboreDiameter) / 2), Results.CSharp(s.CounterboreDepth),
                Results.CSharp(Holes.CountersinkAngle));
        }

        var hole = kind switch
        {
            "counterbored" => $"MakeCounterBoreHole({radius}, {head}, {bore}, {depth}).Value",
            "countersunk" => $"MakeCounterSinkHole({radius}, {head}, {depth}, {angle}).Value",
            _ => $"MakeHole({radius}, {depth}).Value",
        };
        return $"{e["shape"]}.Subtract(HoleLocations({e["shape"]}, {e["sketch"]}).Select(l => (Shape)(l * {hole}).Shape)).Value";
    }
}
