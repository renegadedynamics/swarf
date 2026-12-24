using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The Joint (step 17 of docs/kerf-features.md; C35): one part held to another by a frame on each, with what its kind leaves to
/// move. Its rules are <see cref="Joints"/>, which the C# export writes with it; the assembly works out the places.
/// </summary>
public static partial class BuiltIn
{
    /// <summary>What a joint's frames aren't two of its own assembly's, or are both on one part.</summary>
    public const string JointOfNoFrame = "swarf.joint-frame", JointOfOnePart = "swarf.joint-one-part";

    /// <summary>The keys of a joint's Ways.</summary>
    public const string Facing = "facing", SameWay = "same";

    // Each value a joint may have: its input, its name, which kinds have it, and whether it turns. Made when asked for:
    // All, in another file of this class, may be made before a field here is.
    private static (string Input, string Name, string[] Kinds, bool Turns, string Positive)[] JointFigures =>
    [
        ("along", "Along", [Joints.Slider, Joints.Cylindrical], false, "How far the part that moves is along the way the other's frame points: off its face, where that is a face."),
        ("across-x", "Across X", [Joints.Planar], false, "How far the part that moves is along the other frame's X."),
        ("across-y", "Across Y", [Joints.Planar], false, "How far the part that moves is along the other frame's Y."),
        ("angle", "Angle", [Joints.Revolute, Joints.Cylindrical, Joints.Planar], true, "How far the part that moves is turned: positive is anticlockwise, seen from the tip of the other's frame."),
        ("turn-x", "Turn X", [Joints.Ball], true, "How far the part that moves is turned about the other frame's X: first of the three."),
        ("turn-y", "Turn Y", [Joints.Ball], true, "How far it is then turned about the other frame's Y, which stays where it is."),
        ("turn-z", "Turn Z", [Joints.Ball], true, "How far it is then turned about the other frame's Z, which stays where it is."),
    ];

    /// <summary>The values a kind of joint has, by input, each with its name.</summary>
    public static IEnumerable<(string Input, string Name, bool Turns)> FiguresOf(string type) => JointFigures.Where(f => f.Kinds.Contains(type)).Select(f => (f.Input, f.Name, f.Turns));

    // A ball has one limit, of how far it tips; every other value has a least and a most.
    private static bool Limited(string input) => !input.StartsWith("turn-", StringComparison.Ordinal);

    private static IEnumerable<Parameter> FigureInputs()
    {
        foreach (var (input, name, kinds, turns, positive) in JointFigures)
        {
            yield return FigureInput(input, name, kinds, turns, positive + " Left empty, it is free.") with
            {
                NotGiven = "free", Grips = i => GripsOf.JointFigure(i, input, turns, shown: false),
            };
        }

        foreach (var (input, name, kinds, turns, _) in JointFigures)
        {
            if (Limited(input))
            {
                yield return FigureInput($"{input}-least", $"{name} at least", kinds, turns, $"The least {name} may be. Left empty, there is none.") with { Tucked = true, NotGiven = "no limit" };
                yield return FigureInput($"{input}-most", $"{name} at most", kinds, turns, $"The most {name} may be. Left empty, there is none.") with { Tucked = true, NotGiven = "no limit" };
            }

            yield return FigureInput($"{input}-shown", $"{name} shown at", kinds, turns, $"Where the part is drawn while {name} is free. Left empty, at 0, or at the limit nearest to that.") with
            {
                Tucked = true, NotGiven = "0, or the limit nearest to that", OnlyWhen = new UsedWhen("type", kinds) { And = UsedWhen.NotGiven(input) },
                Grips = i => GripsOf.JointFigure(i, input, turns, shown: true),
            };
        }
    }

    private static Parameter FigureInput(string id, string name, string[] kinds, bool turns, string says) => new(id, name, ValueKind.Number)
    {
        Dimension = turns ? Dimension.Angle : Dimension.Length, Optional = true, OnlyWhen = new UsedWhen("type", kinds), Documentation = says,
    };

    private static Operation Joint() => new()
    {
        Id = Flow.Joint, DisplayName = "Joint", Category = AssembliesCategory, Icon = "rotate-3d", NameStem = "joint",
        Documentation = "Holds one part of an assembly to another, by a joint frame on each, and leaves it free to move only as its kind does: a hinge turns, a slide slides. " +
                        "The part that moves has its Placed by set to Joints. Give a value a figure, or an expression, to put the part there; leave it empty, and it is free, and the assembly says so. " +
                        "The joints run out from the parts that are fixed, each placing one more, so none may close a loop. " +
                        "It doesn't check whether the parts pass through each other: Check fit does.",
        Parameters =
        [
            ChoiceOf("type", "Kind", [new(Joints.Rigid, "Rigid"), new(Joints.Revolute, "Revolute (a hinge)"), new(Joints.Slider, "Slider"), new(Joints.Cylindrical, "Cylindrical (turns and slides)"),
                new(Joints.Planar, "Planar"), new(Joints.Ball, "Ball")], Joints.Rigid) with
            {
                Documentation = "What it leaves the part free to do. Rigid: nothing. Revolute: turn about the frames' axis. Slider: slide along it. Cylindrical: both. " +
                                "Planar: slide on the plane across it, and turn. Ball: turn any way about the point.",
            },
            new Parameter("move", "Part that moves", ValueKind.JointFrame)
            {
                WhenMissing = "Pick a face or an edge on the part that moves, and add a joint frame there.",
                Documentation = "The joint frame on the part that moves.",
            },
            new Parameter("against", "Held to", ValueKind.JointFrame)
            {
                WhenMissing = "Pick a face or an edge on the part it is held to, and add a joint frame there.",
                Documentation = "The joint frame on the other part. The values are measured in it, wherever that part is.",
            },
            ChoiceOf("ways", "Ways", [new(Facing, "Facing each other"), new(SameWay, "The same way")], Facing) with
            {
                Documentation = "How the ways the two frames point lie when the part is at 0: facing each other, as two faces that meet do, or the same way, as one axis through both does. " +
                                "The other of the two turns the part over, about X. Two holes, or an axle and its hole, want the same way.",
            },
            .. FigureInputs(),
            new Parameter("tilt-most", "Tilt at most", ValueKind.Number)
            {
                Dimension = Dimension.Angle, Optional = true, Tucked = true, Minimum = 0, Maximum = 180, OnlyWhen = new UsedWhen("type", [Joints.Ball]), NotGiven = "no limit",
                Documentation = "How far a ball may tip over from where it is at 0, any way. Left empty, there is no limit.",
            },
            new Parameter("offset", "Offset", ValueKind.Vector)
            {
                Default = new VectorValue(0, 0, 0), Tucked = true,
                Documentation = "How far apart the two frames are held, along the X, Y and Z of the one it is held to: a gap, or a washer. The values are measured from there.",
            },
            new Parameter("turn", "Turn", ValueKind.Number)
            {
                Dimension = Dimension.Angle, Default = new NumberValue(0, Dimension.Angle), Tucked = true,
                Documentation = "How far round the part is at 0: 0 is where the two frames' X's agree. Positive is anticlockwise, seen from the tip of the one it is held to.",
            },
        ],
        Output = ValueKind.Joint,
        Chain = Chain.None,
        Evaluate = JointOf,
        Export = JointCode,
    };

    private static Value JointOf(Inputs i)
    {
        var type = i.Choice("type");
        double? Given(string name) => i.Given(name) ? i.Number(name) : null;
        var figures = new List<JointFigure>();
        foreach (var (input, name, turns) in FiguresOf(type))
        {
            var (least, most) = Limited(input) ? (Given($"{input}-least"), Given($"{input}-most")) : (null, null);
            try
            {
                figures.Add(new JointFigure(input, name, Joints.Value(Given(input), least, most, Given($"{input}-shown"), name, Parameter.Unit(turns ? Dimension.Angle : Dimension.Length)), !i.Given(input), least, most, turns));
            }
            catch (Refused refused)
            {
                return RefusedAt(refused, refused.Code == Joints.BadLimits ? $"{input}-least" : i.Given(input) || !i.Given($"{input}-shown") ? input : $"{input}-shown");
            }
        }

        double At(string input) => figures.FirstOrDefault(f => f.Input == input)?.Figure ?? 0;
        var (moved, turned) = (new Vector3D(At("across-x"), At("across-y"), At("along")), new Vector3D(At("turn-x"), At("turn-y"), At("angle") + At("turn-z")));
        if (type == Joints.Ball)
        {
            try
            {
                Joints.Tilted(turned.X, turned.Y, turned.Z, Given("tilt-most"));
            }
            catch (Refused refused)
            {
                return RefusedAt(refused, "tilt-most");
            }
        }

        var (move, against, offset) = ((JointFrameValue)i["move"], (JointFrameValue)i["against"], i.Vector("offset").ToVector());
        return new JointValue(type, Joints.Between(move.OnPart, against.OnPart, i.Choice("ways") == Facing, offset, i.Number("turn"), moved, turned), move, against, figures.ToSchematiqList())
        {
            Held = (Placement.FromFrame(against.OnPart) * Placement.Translation(offset)).Frame, TiltMost = type == Joints.Ball ? Given("tilt-most") : null,
        };
    }

    // Where it puts the part that moves, in the other's shape: the assembly's code goes on from there.
    private static string JointCode(ExportInputs e)
    {
        var type = ((ChoiceValue)e.Literal("type")!).Choice;
        string Given(string name) => e.Given(name) ? e[name] : "null";
        string At(string input) => JointFigures.First(f => f.Input == input) is var figure && !figure.Kinds.Contains(type) ? "0.0"
            : Limited(input) && !(e.Given(input) && !e.Given($"{input}-least") && !e.Given($"{input}-most"))
                ? $"Joints.Value({Given(input)}, {Given($"{input}-least")}, {Given($"{input}-most")}, {(e.Given(input) ? "null" : Given($"{input}-shown"))}, {Results.String(figure.Name)}, {Results.String(Parameter.Unit(figure.Turns ? Dimension.Angle : Dimension.Length))})"
            : e.Given(input) ? e[input] : e.Given($"{input}-shown") ? e[$"{input}-shown"] : "0.0";
        var (moved, turned) = ($"new Vector3D({At("across-x")}, {At("across-y")}, {At("along")})",
            type == Joints.Ball ? $"Joints.Tilted({At("turn-x")}, {At("turn-y")}, {At("turn-z")}, {Given("tilt-most")})" : $"new Vector3D(0.0, 0.0, {At("angle")})");
        return $"Joints.Between({e["move"]}, {e["against"]}, {(e.Literal("ways") is ChoiceValue { Choice: Facing } ? "true" : "false")}, {e["offset"]}, {e["turn"]}, {moved}, {turned})";
    }
}
