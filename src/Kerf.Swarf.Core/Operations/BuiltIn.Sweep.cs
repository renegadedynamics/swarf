using Kerf.Construction;
using System.Collections.Immutable;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Sweeping (owner's order, 16 November 2026): a sketch along a path, Kerf's Sweep, and a helix to start a path with,
/// for springs and threads. The path is a curve (a helix), a sketch's open curves, or edges picked on a solid.
/// </summary>
public static partial class BuiltIn
{
    private static ChoiceOption[] Profiles => [new("at-start", "At the start"), new("where-it-is", "Where it is")];

    // Kerf 0.12 dropped the transformed corner, which lost volume silently (half of it at a right angle), and refuses any
    // corner unless told how to turn it; Swarf turns it round unless the maker says mitre (owner, 15 December 2026).
    private static ChoiceOption[] Corners => [new("round", "Round"), new("mitred", "Mitred")];

    private static SweepCorners CornersOf(string key) => key switch
    {
        "round" => SweepCorners.Round,
        "mitred" => SweepCorners.Mitered,
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Not a way to turn a corner."),
    };

    private static Operation Helix() => new()
    {
        Id = "curve.helix", DisplayName = "Helix", Category = "Curves", Icon = "tornado", NameStem = "helix",
        Documentation = "A helix about the Z axis, from the XY plane up: a curve to sweep a spring's or a thread's " +
                        "profile along. The pitch is the rise in one turn.",
        Parameters =
        [
            Length("pitch", "Pitch", 5) with { Documentation = "How far it rises in one turn." },
            Length("height", "Height", 20) with { Documentation = "How tall it is, from the XY plane up." },
            Length("diameter", "Diameter", 16) with { Documentation = "Across the helix, through the Z axis: twice how far it is from it." },
        ],
        Output = ValueKind.Curve,
        Chain = Chain.None,
        Evaluate = i => new CurveValue(ImmutableList.Create<Curve>(new Kerf.Modeling.Helix(i.Number("pitch"), i.Number("height"), i.Number("diameter") / 2))),
        Export = e => $"ImmutableList.Create<Curve>(new Helix({e["pitch"]}, {e["height"]}, {Halved(e["diameter"])}))",
    };

    /// <summary>
    /// A sketch swept along a path. Most makers draw the profile on XY about the origin, as for an extrusion, so by
    /// default it's moved to the path's start and turned to face along it: its Z along the path, its X along the path's
    /// normal. A profile already placed (sketch.place) can stay where it is.
    /// </summary>
    private static Operation Sweep() => new()
    {
        Id = "op.sweep", DisplayName = "Sweep", Category = "Features", Icon = "route", NameStem = "sweep",
        Documentation = "A sketch swept along a path into a solid: a pipe, a handle, a spring. The path is a sketch's open curves (lines, arcs " +
                        "and splines that enclose nothing), a helix, or edges picked on a solid, which must join end to end. The sketch, drawn on XY about the " +
                        "origin, is moved to the path's start and turned to face along it, unless it's left where it is.",
        Parameters =
        [
            new Parameter("path", "Path", ValueKind.Curve)
            {
                AlsoAccepts = [ValueKind.Edges, ValueKind.Sketch],
                Documentation = "What the sketch follows.",
                WhenMissing = "Draw the path the profile follows in a sketch of its own above the Sweep, as lines, arcs and splines that don't close into a shape " +
                              "(or add a Helix), then choose it as the Sweep's Path in the inspector.",
            },
            SketchInput("sketch", "Sketch") with
            {
                Documentation = "The profile to sweep.",
                TakesClosedSketch = true,
                WhenMissing = "Draw the profile to sweep, a closed shape, in a sketch of its own above the Sweep, then choose it as the Sweep's Sketch " +
                              "in the inspector.",
            },
            ChoiceOf("profile", "Profile", Profiles, "at-start") with
            {
                Documentation = "Move the sketch, drawn level with XY at any height, to the path's start, facing along it; or leave it where it is, already " +
                                "placed across the path.",
            },
            new Parameter("up", "Keep facing", ValueKind.Axis)
            {
                // Kerf 0.12 has no Frenet frame for a sweep: what the old switch was for, a thread's profile on a helix, is
                // the profile keeping its attitude to the helix's axis (owner, 15 December 2026).
                Default = null,
                Optional = true,
                NotGiven = "not given: it twists as little as it can",
                Documentation = "An axis the profile keeps facing as it goes: the helix's axis (Z) for a thread's or a spring's profile, so it " +
                                "keeps facing the axis. Not given, it twists as little as it can. The axis mustn't run along the path anywhere.",
            },
            ChoiceOf("corners", "Corners", Corners, "round") with
            {
                // A path with a sharp corner is refused with several sections, so there would be nothing for it to turn.
                OnlyWhen = UsedWhen.NotGiven("sections"),
                Documentation = "How the profile turns a sharp corner of the path: rounded about the corner, or mitred, the two stretches cut where " +
                                "they meet. A path with Further sections can have no sharp corner.",
            },
            new Parameter("sections", "Further sections", ValueKind.List)
            {
                Optional = true, Tucked = true,
                NotGiven = "not given: the sketch all the way along",
                Documentation = "Sketches the sweep passes through after the Sketch, in order, as it goes along the path: a List of them, each one " +
                                "shape, with as many holes as the Sketch. At the start (Profile) puts the last at the path's end and spaces the " +
                                "rest evenly along it, each drawn about the origin as the Sketch is; Where it is leaves each where it was drawn, " +
                                "across the path. The path must have no sharp corner.",
            },
            new Parameter("rail", "Rail", ValueKind.Curve)
            {
                AlsoAccepts = [ValueKind.Edges, ValueKind.Sketch],
                Optional = true, Tucked = true,
                NotGiven = "not given: nothing turns it but the path, or the axis it keeps facing",
                Documentation = "A second curve beside the path, which the profile turns to face as it goes: At the start, the sketch's own X points " +
                                "at it; Where it is, it keeps the angle to it that it was placed at. It must run beside the path from its start to its end without meeting it: a copy of the path moved square to " +
                                "it always does. It turns the profile and never stretches it. Not with Keep facing, which says the same thing another way.",
            },
            .. Combining("sweep"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("path", carriesOn: null).OrCarriesOn("target"),
        Evaluate = i =>
        {
            if (i["path"] is SketchValue { Sketch: var drawn } && Paths.LooseOf(drawn).Count == 0)
            {
                return new ErrorValue("swarf.sweep-path", "The path sketch has no open curves to follow: draw the path as lines, arcs and splines that enclose nothing.");
            }

            // A curve starts and runs as it says, so a closed one's profile is put where the curve starts, not where Kerf's joining
            // happens to start its wire.
            var wires = i["path"] is CurveValue { Segments: var segments } ? SpaceCurves.Path(segments) : [.. global::Kerf.Modeling.Operations.ConnectEdges(PathOf(i["path"])).Value];
            if (wires.Count != 1)
            {
                // Two pieces of path would sweep two solids, or one with a jump: say so rather than pick one.
                return new ErrorValue("swarf.sweep-path", $"The path must join end to end into one; it makes {wires.Count} separate pieces.");
            }

            var path = wires[0];
            Kerf.Geometry.Axis3D? up = i.All.Any(kv => kv.Key == "up") ? i.Axis("up") : null;
            var sketch = i.Sketch("sketch");
            if (i.Given("sections") || i.Given("rail"))
            {
                return SweptThrough(i, path, sketch, up?.Direction.ToVector()); // which looks at the sketch itself, as the exported code does
            }

            if (NoFaces(sketch, "sweep") is { } faceless)
            {
                return faceless;
            }

            (string Said, string Try)? doubt = null;
            try
            {
                if (i.Choice("profile") == "at-start")
                {
                    // Placed in the frame the sweep starts in: the helix's own (Frenet) frame when it keeps facing an axis, which on a
                    // helix about that axis is the one Up carries it in; else the minimal twist.
                    sketch = Checks.SweepFromStart(sketch, path, up is null ? CurveFrameMode.MinimalTwist : CurveFrameMode.Frenet);
                }
                else
                {
                    doubt = Checks.SweepOffPath(sketch, path, up?.Direction.ToVector());
                }
            }
            catch (Refused refused)
            {
                return Refusal(refused);
            }

            var options = new Kerf.Modeling.ModelSweepOptions
            {
                Frame = up is { } axis ? ModelSweepFrame.Up(axis.Direction) : ModelSweepFrame.MinimalTwist,
                Corners = CornersOf(i.Choice("corners")),
            };
            try
            {
                var swept = Kerf.Modeling.Operations.Sweep(sketch, path, options);
                Explain.IsSweeps(swept.Diagnostics);
                var made = Combined(i, "sweep", swept.Map(s => s.Shape));
                return doubt is { } said && made is not ErrorValue
                    ? made with { Warnings = [new Notice(Checks.SectionOffPath, said.Said) { Try = said.Try }, .. made.Warnings] }
                    : made;
            }
            catch (Refused refused)
            {
                return Refusal(refused);
            }
        },
        Export = e =>
        {
            // The path's one wire, written twice, for the profile to be put on it: C# expressions only, as every export.
            // A sketch's open curves, else the curves as they are (a curve's segments, edges): known only as it runs.
            var curves = $"((object){e["path"]}) switch {{ Sketch pathSketch => {Paths.CSharp("pathSketch")}.Cast<IShape1D>(), var curves => ((System.Collections.IEnumerable)curves).Cast<IShape1D>() }}";
            var path = e.Kind("path") is ValueKind.Edges or ValueKind.Sketch ? $"ConnectEdges({curves}).Value.Single()" : $"SpaceCurves.Path({curves}).Single()";
            // Not given, the up axis is left out of the inputs (an optional one), and the sweep twists as little as it can.
            var up = e.Given("up") ? e["up"] : null;
            if (e.Given("sections") || e.Given("rail"))
            {
                // Swarf's own rules round Kerf's Sweep (Sweeping), as the node runs them.
                var further = e.Given("sections") ? $"{e["sections"]}.Cast<object>()" : "null";
                var placed = (e.Literal("profile") as ChoiceValue)?.Choice == "where-it-is" ? "false" : "true";
                return Combined(e, "sweep", $"Sweeping.Made({path}, {e["sketch"]}, {further}, placed: {placed}, {(e.Given("rail") ? e["rail"] : "null")}, " +
                                            $"{(up is null ? "null" : $"DirectionOf({up})")}, SweepCorners.{CornersOf((e.Literal("corners") as ChoiceValue)?.Choice ?? "round")})");
            }

            var sketch = (e.Literal("profile") as ChoiceValue)?.Choice == "where-it-is"
                ? $"Checks.SweepFromWhereItIs({e["sketch"]}, {path}, {(up is null ? "null" : $"({up}).Direction.ToVector()")})"
                : $"Checks.SweepFromStart({e["sketch"]}, {path}, CurveFrameMode.{(up is null ? "MinimalTwist" : "Frenet")})";
            var frame = up is null ? "ModelSweepFrame.MinimalTwist" : $"ModelSweepFrame.Up(({up}).Direction)";
            var corners = CornersOf((e.Literal("corners") as ChoiceValue)?.Choice ?? "round");
            return Combined(e, "sweep", $"Warned.Kept(Sweep({sketch}, {path}, new ModelSweepOptions {{ Frame = {frame}, Corners = SweepCorners.{corners} }})).Value.Shape");
        },
    };

    // A sweep through further sections, or turned to face a rail: Swarf's rules (Sweeping), and what the node says of what it made.
    private static Value SweptThrough(Inputs i, Wire path, Sketch sketch, Vector3D? up)
    {
        IEnumerable<object>? further = null;
        if (i.Given("sections"))
        {
            // Anything else in the list is refused by Sweeping, as in the exported code, with the same number and code.
            further = ((ListValue)i["sections"]).Items.Select(item => item is SketchValue { Sketch: var one } ? one : (object)item);
        }

        object? rail = !i.Given("rail") ? null : i["rail"] switch
        {
            SketchValue s => s.Sketch,
            CurveValue c => c.Segments,
            EdgesValue e => e.Edges,
            var other => throw new ArgumentException($"A rail is a sketch's curves, a curve or edges, not {other.Worded}."),
        };
        try
        {
            var swept = Sweeping.Through(path, sketch, further, i.Choice("profile") == "at-start", rail, up, i.Given("corners") ? CornersOf(i.Choice("corners")) : SweepCorners.Round);
            var made = Combined(i, "sweep", swept.Part);
            var doubts = swept.Doubts.Select(d => new Notice(d.Code, d.Said) { Try = d.Try }).ToList();
            made = made with { Warnings = [.. doubts, .. made.Warnings] };
            return made is PartValue solid ? solid with { Figures = SweepFigures.Of(swept) } : made;
        }
        catch (Refused refused)
        {
            return Refusal(refused);
        }
    }

    /// <summary>A path's curves: a curve's segments, a sketch's open curves or picked edges.</summary>
    private static IEnumerable<IShape1D> PathOf(Value value) => value switch
    {
        CurveValue o => o.Segments,
        EdgesValue e => e.Edges.Cast<IShape1D>(),
        SketchValue k => Paths.LooseOf(k.Sketch).Cast<IShape1D>(),
        _ => throw new ArgumentException($"A path is a sketch's open curves, a curve or edges, not {value.Worded}."),
    };
}
