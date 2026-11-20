using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// One operation per idea (D12 of docs/format-4.md): Move and Rotate of a solid or a sketch; Join, Cut and Intersect of
/// two solids or two sketches, the tool one shape or a list of them; Extrude of a sketch or of faces; Offset of a sketch.
/// What once told two operations apart is told by what the input is, and the result's kind follows it
/// (<see cref="Operation.OutputFollows"/>). The ids that went are refused by the file reader naming the one that stayed
/// (<see cref="Merged"/>).
/// </summary>
public static partial class BuiltIn
{
    /// <summary>Each operation that went with D12, and the one that does its work now, for the message that refuses a
    /// file holding one (the file isn't migrated: format 4 opens no older file).</summary>
    public static IReadOnlyDictionary<string, string> Merged { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["op.extrude-sketch"] = "op.extrude", ["sketch.move"] = "op.move", ["sketch.union"] = "op.join", ["sketch.cut"] = "op.cut",
        ["sketch.intersect"] = "op.intersect", ["op.union-all"] = "op.join", ["op.cut-all"] = "op.cut", ["sketch.offset"] = "op.offset",
        ["op.union"] = "op.join",
    };

    /// <summary>A solid or a sketch, for what works on either (D12): the result is of its kind.</summary>
    private static Parameter Shape(string name, string display) => new(name, display, ValueKind.Part) { AlsoAccepts = [ValueKind.Sketch] };

    // A sketch's value or a solid's, as it was given: the result of a Move or a Rotate is of the same kind.
    private static Value SameKind(Value given, ModelShape moved) => given is SketchValue ? new SketchValue((Sketch)moved) : new PartValue((Part)moved);

    // ----- Placing

    private static Operation Move() => new()
    {
        Id = "op.move", DisplayName = "Move", Category = "Placing", Icon = "move", NameStem = "moved",
        Documentation = "Moves a solid or a sketch by a vector.",
        Parameters =
        [
            Shape("shape", "Shape") with { Verb = "move", Documentation = "The solid or the sketch to move." },
            new Parameter("by", "By", ValueKind.Vector) { Documentation = "How far along X, Y and Z.", Default = new VectorValue(10, 0, 0) },
        ],
        Output = ValueKind.Any,
        OutputFollows = "shape",
        Chain = Chain.Leads("shape", carriesOn: "shape"),
        Evaluate = i => SameKind(i["shape"], new Location(i.Vector("by").ToVector()) * i.Shape("shape")),
        Export = e => $"new Location({e["by"]}) * {e["shape"]}",
    };

    private static Operation Rotate() => new()
    {
        Id = "op.rotate", DisplayName = "Rotate", Category = "Placing", Icon = "rotate-3d", NameStem = "rotated",
        Documentation = "Rotates a solid or a sketch about an axis: X, Y or Z through the origin, an axis node, a straight edge, or a round " +
                        "face's axis (turn a part about a hole). " + Turning,
        Parameters =
        [
            Shape("shape", "Shape") with { Verb = "rotate", Documentation = "The solid or the sketch to rotate." },
            AxisInput("axis", "Axis", "Z") with
            {
                Documentation = "The axis it turns about: X, Y or Z through the origin, an axis node, a straight edge, or a hole's or a cylinder's round face.",
            },
            new Parameter("angle", "Angle", ValueKind.Number)
            {
                Documentation = "How far it turns: positive is anticlockwise, seen from the axis's tip; negative, the other way.",
                Dimension = Dimension.Angle,
                Default = new NumberValue(90, Dimension.Angle),
            },
        ],
        Output = ValueKind.Any,
        OutputFollows = "shape",
        Chain = Chain.Leads("shape", carriesOn: "shape"),
        Evaluate = i => SameKind(i["shape"], i.Shape("shape").Rotate(i.Axis("axis"), i.Number("angle"))),
        Export = e => $"{e["shape"]}.Rotate({e["axis"]}, {e["angle"]})",
    };

    // ----- Join, Cut and Intersect: of solids or of sketches, the tool one shape or a list of them

    private static Operation Join() => Boolean("op.join", "Join", "squares-unite", "join", "join to", "Add",
        "Joins the tool to the target: two solids, or two sketches. The tool may be a list, each joined in turn.");

    private static Operation Cut() => Boolean("op.cut", "Cut", "squares-subtract", "cut", "cut from", "Subtract",
        "Cuts the tool from the target: two solids, or two sketches. The tool may be a list, each cut in turn.");

    private static Operation Intersect() => Boolean("op.intersect", "Intersect", "squares-intersect", "intersection", "intersect with", "Common",
        "Keeps what the target and the tool share: two solids, or two sketches. The tool may be a list, all of which the result is inside. " +
        "Shapes that don't overlap are an error, not an empty shape.");

    private static Operation Boolean(string id, string display, string icon, string stem, string verb, string method, string documentation) => new()
    {
        Id = id, DisplayName = display, Category = "Booleans", Icon = icon, NameStem = stem, Documentation = documentation,
        Parameters =
        [
            Shape("target", "Target") with
            {
                Verb = verb,
                Documentation = method switch
                {
                    "Add" => "The solid or sketch the tool is joined to.",
                    "Subtract" => "The solid or sketch the tool is cut from.",
                    _ => "One of the two; what they share is kept.",
                },
            },
            Shape("tool", "Tool") with
            {
                AlsoAccepts = [ValueKind.Sketch, ValueKind.List],
                Documentation = (method switch
                {
                    "Add" => "The shape joined to the target",
                    "Subtract" => "The shape cut from the target",
                    _ => "The other shape",
                }) + ", of the target's kind, or a list of them (a pattern's copies, a loop's holes).",
            },
        ],
        Output = ValueKind.Any,
        OutputFollows = "target",
        Chain = Chain.Leads("tool", carriesOn: "target"),
        Evaluate = i => Combine(id, display, i["target"], i["tool"]),
        Export = e => BooleanCSharp(e, method),
    };

    /// <summary>
    /// A Boolean of a target and its tools, by the kind of the target: solids, with the checks for one that did nothing a
    /// maker would mean; or sketches, which may not hold points or open curves, with the same checks by area. A tool of
    /// the other kind, or a list with anything else in it, is the node's error, naming it.
    /// </summary>
    private static Value Combine(string id, string display, Value target, Value given)
    {
        const string hint = "Is the tool the right node, in the right place?";
        var tools = given is ListValue list ? list.Items : [given];
        var kind = target is SketchValue ? "sketch" : "solid";
        for (var n = 0; n < tools.Count; n++)
        {
            if (tools[n].Kind != target.Kind)
            {
                var which = given is ListValue ? $"item {n} of the tool" : "the tool";
                return new ErrorValue("swarf.wrong-argument", $"{display} takes two solids or two sketches: the target is a {kind}, and {which} is {Parameter.Describe(tools[n].Kind)}.")
                {
                    Try = $"Give it a {kind}: {display} a sketch to a sketch, a solid to a solid. To make a sketch a solid, extrude it first.",
                };
            }
        }

        if (target is SketchValue sketch)
        {
            return CombineSketches(id, display, sketch.Sketch, [.. tools.Select(t => ((SketchValue)t).Sketch)], hint);
        }

        var start = ((PartValue)target).Part;
        var part = start;
        var most = 0;
        foreach (var tool in tools.Select(t => ((PartValue)t).Part))
        {
            var step = Results.From(Apply(id, part, tool));
            if (step is not PartValue next)
            {
                return step;
            }

            most = Math.Max(most, tool.Solids().Count);
            part = next.Part;
        }

        return Checked(id, start, most, new PartValue(part), "tool", "target", hint);
    }

    private static Result<Part> Apply(string id, Part a, Part b) => id switch
    {
        "op.join" => a.Add(b),
        "op.cut" => a.Subtract(b),
        _ => a.Common(b),
    };

    private static Value CombineSketches(string id, string display, Sketch target, IReadOnlyList<Sketch> tools, string hint)
    {
        if (HasPoints(target, "target", display) is { } inTarget)
        {
            return inTarget;
        }

        var sketch = target;
        foreach (var tool in tools)
        {
            if (HasPoints(tool, "tool", display) is { } inTool)
            {
                return inTool;
            }

            var step = From(id switch { "op.join" => sketch.Add(tool), "op.cut" => sketch.Subtract(tool), _ => sketch.Common(tool) });
            if (step is not SketchValue next)
            {
                return step;
            }

            sketch = next.Sketch;
        }

        static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b));

        // Nothing left is an error, as for solids (D13).
        if (sketch.Faces().Count == 0 || Same(sketch.Area, 0))
        {
            return Empty(id, "tool", "target", hint);
        }

        return id == "op.cut" && Same(sketch.Area, target.Area)
            ? new SketchValue(sketch) { Warnings = [new Notice("swarf.cut-nothing", "The tool doesn't touch the target: nothing was cut.") { Try = hint }] }
            : new SketchValue(sketch);
    }

    /// <summary>The Boolean as C#: Kerf's own call on the target, the same for a solid and a sketch; a list of tools folded
    /// into it one at a time, as the graph does.</summary>
    private static string BooleanCSharp(ExportInputs e, string method) => e.Kind("tool") == ValueKind.List
        ? $"{e["tool"]}.Cast<{(e.Kind("target") == ValueKind.Sketch ? "Sketch" : "Part")}>().Aggregate({e["target"]}, (a, b) => a.{method}(b).Value)"
        : $"{e["target"]}.{method}({e["tool"]}).Value";

    // ----- Extrude: a sketch, or faces picked on a solid

    /// <summary>How far an extrusion goes (D13), by key: the distance one way, or symmetric, the distance in all, half on
    /// each side. The choice is named so that "through all" and "to a face", which Kerf has, can be further options.</summary>
    public static ChoiceOption[] Extents => [new("distance", "One way"), new("symmetric", "Symmetric")];

    private static Operation Extrude() => new()
    {
        Id = "op.extrude", DisplayName = "Extrude", Category = "Features", Icon = "arrow-up-from-line", NameStem = "extrusion",
        Documentation = "Extrudes a sketch along its plane's normal, or faces picked on a solid along theirs: a new solid, or joined to the target, " +
                        "cut from it or intersected with it. Cutting or intersecting goes into the material; a negative distance goes the other " +
                        "way. Symmetric goes half the distance each way, so the solid is the distance long.",
        Parameters =
        [
            new Parameter("profile", "Profile", ValueKind.Sketch)
            {
                AlsoAccepts = [ValueKind.Faces],
                Documentation = "What to extrude: a sketch, placed where the solid should start (on a plane or a face), or faces of a solid, picked in the view.",
            },
            SignedLength("distance", "Distance", 10) with
            {
                Documentation = "How far, along the normal; negative goes the other way. Cut and intersect go into the material. Symmetric, the whole length.",
            },
            ChoiceOf("extent", "Extent", Extents, "distance") with
            {
                Documentation = "One way, the distance from the profile; or symmetric, half the distance each side of it, so the solid is the distance long.",
            },
            .. Combining("extrusion"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("profile", carriesOn: null).OrCarriesOn("target"),
        Evaluate = i =>
        {
            var symmetric = i.Choice("extent") == "symmetric";
            var distance = symmetric ? i.Number("distance") / 2 : Into(i) ? -i.Number("distance") : i.Number("distance");
            var options = new Kerf.Modeling.Operations.ExtrudeOptions { Both = symmetric };
            return NotZero(i, "distance") ?? i["profile"] switch
            {
                SketchValue s => NoFaces(s.Sketch, "extrude") ?? Combined(i, "extrusion", Kerf.Modeling.Operations.Extrude(s.Sketch, distance, options)),
                var faces => Combined(i, "extrusion", Kerf.Modeling.Operations.Extrude(((FacesValue)faces).Faces, distance, options)),
            };
        },
        Export = e =>
        {
            var symmetric = (e.Literal("extent") as ChoiceValue)?.Choice == "symmetric";
            var distance = symmetric ? Halved(e["distance"]) : Into(e) ? Negated(e["distance"]) : e["distance"];
            return Combined(e, $"Extrude({e["profile"]}, {distance}{(symmetric ? ", new ExtrudeOptions { Both = true }" : "")}).Value");
        },
    };

    // ----- Offset: a sketch's boundary grown or shrunk (solids can be added, as another kind its shape takes)

    private static Operation Offset() => new()
    {
        Id = "op.offset", DisplayName = "Offset", Category = "Sketches", Icon = "square-dashed", NameStem = "offset",
        Documentation = "Grows a sketch outwards by a distance, rounding its outside corners; a negative distance shrinks it.",
        Parameters =
        [
            new Parameter("shape", "Shape", ValueKind.Sketch) { Documentation = "The sketch to grow or shrink." },
            SignedLength("distance", "Distance", 2) with { Documentation = "How far outwards; negative shrinks it." },
        ],
        Output = ValueKind.Any,
        OutputFollows = "shape",
        Chain = Chain.Leads("shape", carriesOn: "shape"),
        Evaluate = i => From(Kerf.Modeling.Operations.Offset(i.Sketch("shape"), i.Number("distance"))),
        Export = e => $"Offset({e["shape"]}, {e["distance"]}).Value",
    };
}
