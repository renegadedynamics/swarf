using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>Surface loft: a surface through curves (docs/kerf-features.md, step 13).</summary>
public static partial class BuiltIn
{
    /// <summary>The operation that makes a surface, the one there is.</summary>
    public const string SurfaceLoftId = "op.surface-loft";

    /// <summary>
    /// A surface through curves placed one after another (a wing's skin, a curved lid's underside): Kerf's SurfaceLoft. A
    /// node of its own beside Loft, not a choice on it, so what a node makes never hangs on how it is set, and nothing below a
    /// Loft can find its solid become a surface.
    /// </summary>
    private static Operation SurfaceLoft() => new()
    {
        Id = SurfaceLoftId, DisplayName = "Surface loft", Category = "Features", Icon = "layers", NameStem = "surface",
        Documentation = "A surface, with no thickness, through a list of curves in order: sketches of open curves, curve nodes such as Spline, or edges " +
                        "picked on a solid. The first or the last may be a point. A closed curve at every section makes a tube, open at its ends. It isn't a " +
                        "solid, and can't be joined, cut or printed: Thicken it to make a solid of it, or Split a solid along it.",
        Parameters =
        [
            new Parameter("sections", "Sections", ValueKind.List)
            {
                Documentation = "The curves to loft through, in order: each a sketch of one run of curves joined end to end, a curve node, or edges picked " +
                                "on a solid; all open, or all closed. The first or the last may be a point instead: a Vector, or a sketch of one point.",
                WhenMissing = "Add a List (under Structure) above the Surface loft and put the curves to loft through in its block, in order: two or more, " +
                              "each where it belongs. Then choose the List as the Surface loft's Sections in the inspector.",
            },
            ChoiceOf("between", "Between sections", LoftBetween, SmoothLoft) with
            {
                Documentation = "How it goes from each curve to the next. Smooth: curved through them all, which may bulge past them. Don't bulge: curved, but " +
                                "kept between the curves. Straight: straight from each to the next, with an edge at each curve between, and no choice of Start or End.",
            },
            ChoiceOf("joins", "Join corners", LoftJoins, "shape") with
            {
                Documentation = "How each curve's corners join the next's: by shape, open curves run the way that brings their ends nearest, whichever end each was drawn " +
                                "from; or in drawing order, each from the end it was drawn from; or at named points, from each point with a name on one curve to " +
                                "the point of that name on the next. A name at an end says which end to start from.",
            },
            .. SurfaceEnd("start", "Start", "leaves the first curve"),
            .. SurfaceEnd("end", "End", "arrives at the last curve"),
            TryForInput(new UsedWhen("start", [CurvatureEnd]) { Or = new UsedWhen("end", [CurvatureEnd]) },
                "Kerf may take to prove that the surface bends as the faces do", "a loft"),
        ],
        Output = ValueKind.Surface,
        Chain = Chain.Leads("sections", carriesOn: null),
        Evaluate = EvaluateSurfaceLoft,
        Export = e =>
        {
            var set = new List<string>
            {
                $"Interpolation = LoftInterpolation.{Chosen(e.Literal("between")) switch { StraightLoft => "Straight", NoBulgeLoft => "NoOvershoot", _ => "Smooth" }}",
                $"CornerPairing = CornerPairing.{(Chosen(e.Literal("joins")) == "drawn" ? "DrawingOrder" : "Matched")}",
            };
            foreach (var (name, property) in new[] { ("start", "Start"), ("end", "End") })
            {
                if (ExportedEnd(e, name) is { } end)
                {
                    set.Add($"{property} = {end}");
                }
            }

            if (TryForSeconds(e) is { } seconds)
            {
                set.Add($"TimeLimit = TimeSpan.FromSeconds({seconds})");
            }

            return $"Surfaces.Made({e["sections"]}.Cast<object>(), new ModelLoftOptions {{ {string.Join(", ", set)} }}{(Chosen(e.Literal("joins")) == NamedJoins ? ", named: true, gone: PointNames.GoneFrom" : "")}{(e.LeftOut("sections") is { } off ? $", sectionsOff: {off}" : "")})";
        },
    };

    // A loft's end, without the taper, which leans the sides of a closed section in: an open curve has no inside.
    private static IEnumerable<Parameter> SurfaceEnd(string name, string display, string does) =>
        LoftEnd(name, display, does).Where(p => p.Name != $"{name}-taper").Select(p =>
            p.Name == name ? p with
            {
                OnlyWhen = new UsedWhen("between", [SmoothLoft, NoBulgeLoft]),
                Documentation = $"How the surface {does}. Free: as the curves alone shape it. Square to the section: straight out of the curve's plane, which a " +
                                "straight line hasn't got. Along a direction: all of it one way. Carry on faces: running on from the faces beside the curve with no " +
                                "crease; or with their curvature too, so a reflection runs on across the edge.",
            }
            : p.Name == $"{name}-direction" ? p with
            {
                Documentation = "The line the surface runs along there: a standard axis, an axis node, a straight edge, or a face for its normal. Which way along it doesn't matter.",
            }
            : p.Name == $"{name}-faces" ? p with
            {
                Documentation = "The faces beside the curve that the surface carries on, whose edges the curve lies along. Faces it doesn't touch are passed over.",
                WhenMissing = $"Choose A selector for its {display} faces, then click the faces beside the curve, which the surface is to carry on.",
            }
            // It has no centreline, which a loft's weight can't go with.
            : p.Name == $"{name}-weight" ? p with { OnlyWhen = new UsedWhen(name, [FreeEnd]) { Unless = true } }
            : p);

    private static Value EvaluateSurfaceLoft(Inputs i)
    {
        var items = ((ListValue)i["sections"]).Items;
        var sections = new List<object>();
        for (var n = 0; n < items.Count; n++)
        {
            switch (items[n])
            {
                case VectorValue v:
                    sections.Add(new Kerf.Geometry.Vector3D(v.X, v.Y, v.Z));
                    break;
                case SketchValue s:
                    sections.Add(s.Sketch);
                    break;
                case CurveValue c:
                    sections.Add(c.Segments);
                    break;
                case EdgesValue { Edges.Count: > 0 } e:
                    sections.Add((e.Of, e.Edges));
                    break;
                default:
                    return new ErrorValue("swarf.wrong-argument", $"Sections must all be curves (sketches of them, curve nodes, or edges picked on a solid), or a point first or last; section {n + 1} is {items[n].Summary}.")
                    {
                        Try = "Take it out of the list, or draw its curve as a sketch. For a solid through closed shapes, use Loft.",
                    };
            }
        }

        try
        {
            var shell = Surfaces.Loft(sections, new ModelLoftOptions
            {
                Interpolation = i.Choice("between") switch
                {
                    SmoothLoft => LoftInterpolation.Smooth,
                    NoBulgeLoft => LoftInterpolation.NoOvershoot,
                    StraightLoft => LoftInterpolation.Straight,
                    var other => throw new ArgumentOutOfRangeException(nameof(i), other, "Not a way for a loft to go between its sections."),
                },
                CornerPairing = i.Choice("joins") switch
                {
                    "shape" or NamedJoins => CornerPairing.Matched,
                    "drawn" => CornerPairing.DrawingOrder,
                    var other => throw new ArgumentOutOfRangeException(nameof(i), other, "Not a way to join a loft's corners."),
                },
                Start = EndOf(i, "start"),
                End = EndOf(i, "end"),
                TimeLimit = TimeSpan.FromSeconds(TryForSeconds(i)),
            }, i.Choice("joins") == NamedJoins);
            var made = SurfaceValue.From(shell);
            return made with { Loft = Surfaces.FoundOf(sections), Warnings = [.. made.Warnings, .. LoftSaid(i, "sections")] };
        }
        catch (Refused refused)
        {
            return Refusal(refused);
        }
    }
}
