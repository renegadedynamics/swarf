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
                Documentation = "How the profile turns a sharp corner of the path: rounded about the corner, or mitred, the two stretches cut where " +
                                "they meet.",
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

            var wires = global::Kerf.Modeling.Operations.ConnectEdges(PathOf(i["path"])).Value;
            if (wires.Count != 1)
            {
                // Two pieces of path would sweep two solids, or one with a jump: say so rather than pick one.
                return new ErrorValue("swarf.sweep-path", $"The path must join end to end into one; it makes {wires.Count} separate pieces.");
            }

            var path = wires[0];
            Kerf.Geometry.Axis3D? up = i.All.Any(kv => kv.Key == "up") ? i.Axis("up") : null;
            var sketch = i.Sketch("sketch");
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
            var made = Combined(i, "sweep", Kerf.Modeling.Operations.Sweep(sketch, path, options).Map(swept => swept.Shape));
            return doubt is { } said && made is not ErrorValue
                ? made with { Warnings = [new Notice(Checks.SectionOffPath, said.Said) { Try = said.Try }, .. made.Warnings] }
                : made;
        },
        Export = e =>
        {
            // The path's one wire, written twice, for the profile to be put on it: C# expressions only, as every export.
            // A sketch's open curves, else the curves as they are (a curve's segments, edges): known only as it runs.
            var path = $"ConnectEdges(((object){e["path"]}) switch {{ Sketch pathSketch => {Paths.CSharp("pathSketch")}.Cast<IShape1D>(), var curves => ((System.Collections.IEnumerable)curves).Cast<IShape1D>() }}).Value.Single()";
            // Not given, the up axis is left out of the inputs (an optional one), and the sweep twists as little as it can.
            var up = e.Given("up") ? e["up"] : null;
            var sketch = (e.Literal("profile") as ChoiceValue)?.Choice == "where-it-is"
                ? $"Checks.SweepFromWhereItIs({e["sketch"]}, {path}, {(up is null ? "null" : $"({up}).Direction.ToVector()")})"
                : $"Checks.SweepFromStart({e["sketch"]}, {path}, CurveFrameMode.{(up is null ? "MinimalTwist" : "Frenet")})";
            var frame = up is null ? "ModelSweepFrame.MinimalTwist" : $"ModelSweepFrame.Up(({up}).Direction)";
            var corners = CornersOf((e.Literal("corners") as ChoiceValue)?.Choice ?? "round");
            return Combined(e, "sweep", $"Warned.Kept(Sweep({sketch}, {path}, new ModelSweepOptions {{ Frame = {frame}, Corners = SweepCorners.{corners} }})).Value.Shape");
        },
    };

    /// <summary>A path's curves: a curve's segments, a sketch's open curves or picked edges.</summary>
    private static IEnumerable<IShape1D> PathOf(Value value) => value switch
    {
        CurveValue o => o.Segments,
        EdgesValue e => e.Edges.Cast<IShape1D>(),
        SketchValue k => Paths.LooseOf(k.Sketch).Cast<IShape1D>(),
        _ => throw new ArgumentException($"A path is a sketch's open curves, a curve or edges, not {value.Summary}."),
    };
}
