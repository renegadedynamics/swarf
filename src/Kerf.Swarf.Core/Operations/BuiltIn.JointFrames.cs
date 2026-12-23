using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The Joint frame (step 17 of docs/kerf-features.md; C34): where on a part a joint holds it, and which way round. Its rules are
/// <see cref="JointFrames"/>, which the C# export writes with it.
/// </summary>
public static partial class BuiltIn
{
    /// <summary>What a frame's faces or edges aren't of a part beside it, or its zero's of another part than its own.</summary>
    public const string FrameOfNoPart = "swarf.frame-part", FrameOfTwoParts = "swarf.frame-other-part";

    /// <summary>What the operation calls its part, which it isn't told: a kept result may be another part's of the same shape, so the
    /// evaluator writes the name in (<see cref="InPart"/>).</summary>
    private const string ThisPart = "\u0002";

    /// <summary>What the operation said, of a part by name.</summary>
    internal static ErrorValue InPart(ErrorValue error, string part) => error with
    {
        Message = error.Message.Replace(ThisPart, part, StringComparison.Ordinal), Try = error.Try?.Replace(ThisPart, part, StringComparison.Ordinal),
    };

    private static ChoiceOption[] KeptWays =>
    [
        new("plus-x", "Towards +X"), new("minus-x", "Towards −X"), new("plus-y", "Towards +Y"), new("minus-y", "Towards −Y"), new("plus-z", "Towards +Z"), new("minus-z", "Towards −Z"),
    ];

    private static Operation JointFrame() => new()
    {
        Id = Flow.JointFrame, DisplayName = "Joint frame", Category = AssembliesCategory, Icon = "axis-3d", NameStem = "frame", NotOffered = true,
        Documentation = "Where on a part a joint holds it: a place, the way it points (its Z), and where a turn about that is counted from (its X). " +
                        "It is taken from a face or an edge of the part as that is drawn, so it goes wherever the part is put.",
        Parameters =
        [
            new Parameter("pick", "Face or edge", ValueKind.Faces)
            {
                AlsoAccepts = [ValueKind.Edges], OfPart = true, WithShape = true, Picking = "the joint holds the part by",
                WhenMissing = "Pick a face or an edge on the part.",
                Documentation = "What it is taken from. A flat face: the middle of the box round it. A circle's edge: its centre. A round face: half way along its axis. " +
                                "A ball: its centre. A straight edge: its middle, or an end.",
            },
            ChoiceOf("points", "Points", [new(JointFrames.Out, "Out of the solid"), .. KeptWays], JointFrames.Out) with
            {
                Documentation = "Which way it points. A flat face, and a circle on the edge of one, has a way out of the solid. Anything else is a line with two ways " +
                                "along it, and this says which: the one nearer the part's own X, Y or Z, as the part is drawn.",
            },
            ChoiceOf("at", "Where", [new(JointFrames.Middle, "Its middle"), new(JointFrames.Start, "The end it points from"), new(JointFrames.End, "The end it points to")], JointFrames.Middle) with
            {
                Documentation = "Where on a straight edge: its middle, or one of its ends, which is how a corner is held.",
            },
            ChoiceOf("zero", "Zero from", [new("x", "The part's X"), new("y", "The part's Y"), new("z", "The part's Z"), new(JointFrames.Picked, "An edge or a face")], "x") with
            {
                Documentation = "Where a turn is counted from: the part's own X, Y or Z, as it is drawn, laid flat across the way the frame points; or an edge or a flat face of the part.",
            },
            new Parameter("zero-pick", "Zero's edge or face", ValueKind.Edges)
            {
                AlsoAccepts = [ValueKind.Faces], OfPart = true, WithShape = true, Picking = "a turn is counted from", OnlyWhen = new UsedWhen("zero", [JointFrames.Picked]),
                WhenMissing = "Pick a straight edge or a flat face on the part, or set Zero from to X, Y or Z.",
                Documentation = "The straight edge a turn is counted from the way of, or the flat face it is counted from the way it looks.",
            },
            ChoiceOf("zero-points", "Zero points", [new(JointFrames.Out, "Out of the solid"), .. KeptWays], JointFrames.Out) with
            {
                OnlyWhen = new UsedWhen("zero", [JointFrames.Picked]),
                Documentation = "Which way that points: a flat face has a way out of the solid; an edge runs two ways, and this says which.",
            },
            new Parameter("offset", "Offset", ValueKind.Vector)
            {
                Default = new VectorValue(0, 0, 0),
                Documentation = "How far it is moved from there, along its own X, Y and Z.",
            },
            new Parameter("turn", "Turn", ValueKind.Number)
            {
                Dimension = Dimension.Angle, Default = new NumberValue(0, Dimension.Angle),
                Documentation = "How far it is turned about the way it points, where it is: positive is anticlockwise, seen from the tip.",
            },
        ],
        Output = ValueKind.JointFrame,
        Chain = Chain.None,
        // Its offset and its turn are figures the maker wrote; what these take from the part is what may change unseen.
        Takes = ["pick", "points", "at", "zero", "zero-pick", "zero-points"],
        Evaluate = i =>
        {
            try
            {
                var zero = i.Choice("zero");
                Expectation? took = null;
                var picked = (SelectionValue)i["pick"];
                var frame = JointFrames.Of(Items(picked), picked.Of, i.Choice("points"), i.Choice("at"), zero, zero == JointFrames.Picked ? Items(i["zero-pick"]) : null,
                    zero == JointFrames.Picked ? i.Choice("zero-points") : JointFrames.Out, i.Vector("offset").ToVector(), i.Number("turn"), ThisPart,
                    (f, size) => took = Expectation.OfFrame(f, size, picked.Of));
                return new JointFrameValue(frame) { Took = took };
            }
            catch (Refused refused)
            {
                return RefusedAt(refused, refused.Code switch
                {
                    JointFrames.BadWay => "points", JointFrames.BadPlace => "at", JointFrames.BadZero => "zero", JointFrames.BadZeroPick => "zero-pick", JointFrames.BadZeroWay => "zero-points",
                    _ => "pick",
                });
            }
        },
        Export = e =>
        {
            var pick = e.Literal("zero") is ChoiceValue { Choice: JointFrames.Picked };
            string Choice(string name) => Results.String(((ChoiceValue)e.Literal(name)!).Choice);
            var took = e.Remembers is { } check ? $", (frame, size) => {check($"{Results.String(Expectation.FrameKind)}, frame, size, {e.Of("pick")}")}" : "";
            return $"JointFrames.Of({e["pick"]}, {e.Of("pick")}, {Choice("points")}, {Choice("at")}, {Choice("zero")}, {(pick ? e["zero-pick"] : "null")}, {(pick ? Choice("zero-points") : Results.String(JointFrames.Out))}, " +
                   $"{e["offset"]}, {e["turn"]}, {Results.String(e.InPart ?? "the part")}{took})";
        },
    };

    private static object Items(Value value) => value switch
    {
        FacesValue f => f.Faces,
        EdgesValue e => e.Edges,
        _ => throw new ArgumentException($"A frame is taken from faces or edges, not {value.Summary}."),
    };
}
