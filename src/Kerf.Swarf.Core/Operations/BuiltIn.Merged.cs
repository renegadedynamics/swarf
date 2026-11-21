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

    /// <summary>The display names of the operations that went with D12, each with the id that went: an assistant or a maker
    /// may still have the old name in hand, and is told what does its work now (<see cref="Gone"/>).</summary>
    public static IReadOnlyDictionary<string, string> MergedNames { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Extrude sketch"] = "op.extrude-sketch", ["Move sketch"] = "sketch.move", ["Union"] = "op.union", ["Sketch union"] = "sketch.union",
        ["Union all"] = "op.union-all", ["Sketch cut"] = "sketch.cut", ["Cut all"] = "op.cut-all", ["Sketch intersection"] = "sketch.intersect",
        ["Offset sketch"] = "sketch.offset",
    };

    // How what each operation that went was given is given now, in the tools' terms.
    private static readonly Dictionary<string, string> MergedForms = new(StringComparer.Ordinal)
    {
        ["op.extrude-sketch"] = "profile: the sketch; extent: symmetric for what was Both ways, with the distance the whole length, twice what " +
                                "each way went",
        ["sketch.move"] = "shape: the sketch; by: the vector",
        ["op.union"] = "target and tool: the two solids or the two sketches",
        ["sketch.union"] = "target and tool: the two sketches",
        ["op.union-all"] = "target: the first solid; tool: a list of the rest",
        ["sketch.cut"] = "target: the sketch cut from; tool: the sketch cut",
        ["op.cut-all"] = "target: the solid; tool: a list of the solids cut from it",
        ["sketch.intersect"] = "target and tool: the two sketches",
        ["sketch.offset"] = "shape: the sketch; distance",
    };

    /// <summary>
    /// What to say of an operation that went with D12, by its old id or its old display name: the one that does its work
    /// now and how it is given, such as "Union all (op.union-all) is gone: Join (op.join) does its work now; give target:
    /// the first solid; tool: a list of the rest." Null for anything else.
    /// </summary>
    public static string? Gone(string idOrName, Func<string, Operation?> find)
    {
        var id = Merged.ContainsKey(idOrName) ? idOrName
            : Merged.Keys.FirstOrDefault(k => string.Equals(k, idOrName, StringComparison.OrdinalIgnoreCase)) ?? MergedNames.GetValueOrDefault(idOrName);
        if (id is null || find(Merged[id]) is not { } now)
        {
            return null;
        }

        var name = MergedNames.FirstOrDefault(n => n.Value == id).Key;
        return $"{(name is null ? id : $"{name} ({id})")} is gone: {now.DisplayName} ({now.Id}) does its work now; give {MergedForms[id]}.";
    }

    /// <summary>The old names merged into an operation (D12), its ids and display names, for a search to find it by them.</summary>
    public static IEnumerable<string> OldNamesOf(string id) =>
        Merged.Where(m => m.Value == id).SelectMany(m => new[] { m.Key }.Concat(MergedNames.Where(n => n.Value == m.Key).Select(n => n.Key)));

    // Parameters renamed in format 4's drafts, by operation: a name that went, or one whose meaning changed and so took a
    // new name (F10's review: a Cone's bottom and top were radii, then diameters under the same names, so any text still
    // holding them made half the size). Each old name is refused, saying what it is now.
    private static readonly Dictionary<(string Operation, string Parameter), (string Now, string Said)> Renamed = new()
    {
        [("part.cylinder", "radius")] = ("diameter", "the diameter, twice the radius"),
        [("part.sphere", "radius")] = ("diameter", "the diameter, twice the radius"),
        [("curve.helix", "radius")] = ("diameter", "the diameter, twice the radius"),
        [("part.cone", "bottom")] = ("diameter", "the diameter at the bottom, twice the radius bottom once was"),
        [("part.cone", "top")] = ("tip", "the diameter at the top, twice the radius top once was; 0 comes to a point"),
        [("part.torus", "ring")] = ("diameter", "the outside diameter, as callipers measure it: the ring diameter through the tube's middle plus the tube's diameter"),
        [("part.torus", "major")] = ("diameter", "the outside diameter, as callipers measure it: twice the major radius plus twice the minor"),
        [("part.torus", "minor")] = ("tube", "the tube's diameter, twice the minor radius"),
        [("op.extrude", "both")] = ("extent", "a choice: symmetric goes half the distance each side of the profile, so the distance is the whole length, twice what both went each way"),
        [("op.extrude", "sketch")] = ("profile", "the sketch, or faces of a solid, to extrude"),
        [("op.join", "shape")] = ("target", "the solid or sketch the tool is joined to"),
        [("op.cut", "shape")] = ("target", "the solid or sketch the tool is cut from"),
        [("op.intersect", "shape")] = ("target", "one of the two shapes; the tool is the other"),
        [("op.offset", "sketch")] = ("shape", "the sketch to grow or shrink"),
        [("op.move", "offset")] = ("by", "how far along X, Y and Z"),
        [("op.hole", "sketch")] = ("at", "where the holes go: a sketch's points, a point, or a list of points"),
        [("op.hole", "shape")] = ("target", "the solid to drill"),
        // F11: a sketch's origin is a point, so how a primitive sits against the origin is its Align.
        [("part.box", "origin")] = ("align", AlignSaid),
        [("part.cylinder", "origin")] = ("align", AlignSaid),
        [("part.sphere", "origin")] = ("align", AlignSaid),
        [("part.cone", "origin")] = ("align", AlignSaid),
        [("part.torus", "origin")] = ("align", AlignSaid),
        [("part.wedge", "origin")] = ("align", AlignSaid),
    };

    private const string AlignSaid = "how it sits against the origin: base, standing on the XY plane centred over the origin, or centre, centred on it";

    /// <summary>What to say of a parameter an operation hasn't got because it was renamed in format 4's drafts: "radius is
    /// now diameter: the diameter, twice the radius." Null for any other name.</summary>
    public static string? RenamedParameter(string operation, string parameter) =>
        Renamed.FirstOrDefault(r => r.Key.Operation == operation && string.Equals(r.Key.Parameter, parameter, StringComparison.OrdinalIgnoreCase)) is
            { Key.Parameter: not null } found
            ? $"{found.Key.Parameter} is now {found.Value.Now}: {found.Value.Said}."
            : null;

    /// <summary>A solid or a sketch, for what works on either (D12): the result is of its kind.</summary>
    private static Parameter Shape(string name, string display) => new(name, display, ValueKind.Part) { AlsoAccepts = [ValueKind.Sketch] };

    // A sketch's value or a solid's, as it was given: the result of a Move or a Rotate is of the same kind. A sketch's own
    // plane goes with it, mapped as its points are (D10), so a Revolve after it turns about its own vertical where it is.
    private static Value SameKind(Value given, ModelShape moved, Func<Kerf.Geometry.Point3D, Kerf.Geometry.Point3D> map) =>
        given is SketchValue { Frame: var frame }
            ? new SketchValue((Sketch)moved) { Frame = frame is null ? null : Planes.Carried(frame, map) }
            : new PartValue((Part)moved);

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
        Evaluate = i => SameKind(i["shape"], new Location(i.Vector("by").ToVector()) * i.Shape("shape"), Planes.Moving(i.Vector("by").ToVector())),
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
        Evaluate = i => SameKind(i["shape"], i.Shape("shape").Rotate(i.Axis("axis"), i.Number("angle")), Planes.Turning(i.Axis("axis"), i.Number("angle"))),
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
    /// the other kind, or a list with anything else in it, is the node's error, naming it. A list is checked item by item
    /// (F10's review): an empty one, which is usually a loop or a list that made nothing, is said; and an item that cut
    /// nothing, that a join leaves apart, or that an intersection shares nothing with, is named.
    /// </summary>
    private static Value Combine(string id, string display, Value target, Value given)
    {
        const string hint = "Is the tool the right node, in the right place?";
        var listed = given is ListValue;
        var tools = given is ListValue list ? list.Items : [given];
        var kind = target is SketchValue ? "sketch" : "solid";
        for (var n = 0; n < tools.Count; n++)
        {
            if (tools[n].Kind != target.Kind)
            {
                var which = listed ? $"item {n} of the tool (numbered from 0)" : "the tool";
                return new ErrorValue("swarf.wrong-argument", $"{display} takes two solids or two sketches: the target is a {kind}, and {which} is {Parameter.Describe(tools[n].Kind)}.")
                {
                    Try = $"Give it a {kind}: {display} a sketch to a sketch, a solid to a solid. To make a sketch a solid, extrude it first.",
                };
            }
        }

        if (tools.Count == 0)
        {
            return EmptyList(id, target);
        }

        if (target is SketchValue sketch)
        {
            // Sketches all on one plane keep it (the target's frame); on more than one, the result lies on no one plane, and
            // has none (D10).
            var combined = CombineSketches(id, display, sketch.Sketch, [.. tools.Select(t => ((SketchValue)t).Sketch)], listed, hint);
            return combined is SketchValue made && sketch.Frame is { } frame && tools.All(t => t is SketchValue { Frame: { } other } && Planes.OnePlane(frame, other))
                ? made with { Frame = frame }
                : combined;
        }

        var start = ((PartValue)target).Part;
        var part = start;
        var most = 0;
        var warnings = new List<Notice>();
        for (var n = 0; n < tools.Count; n++)
        {
            var tool = ((PartValue)tools[n]).Part;
            var step = Results.From(Apply(id, part, tool));
            if (step is not PartValue next)
            {
                return step;
            }

            if (listed && Missed(id, part, tool, next.Part) is { } missed)
            {
                if (missed.Error)
                {
                    return new ErrorValue(EmptyIntersection, $"Item {n} of the tool (numbered from 0) doesn't overlap the target, so intersecting them leaves nothing.")
                    {
                        Try = hint + " An intersection keeps only what is inside the target and every item of the tool.",
                    };
                }

                warnings.Add(new Notice(missed.Code, $"Item {n} of the tool (numbered from 0) {missed.Said}.") { Try = hint });
            }

            most = Math.Max(most, tool.Solids().Count);
            part = next.Part;
        }

        // A list's items are each said above; the checks of the whole still say what the whole did (a cut that left
        // pieces, or nothing at all), but not again that the tool missed.
        var result = Checked(id, start, most, new PartValue(part) { Unrecorded = OneAtATime(display, tools.Count) }, "tool", "target", hint);
        return warnings.Count == 0 || result is ErrorValue ? result : result with
        {
            Warnings = [.. warnings, .. result.Warnings.Where(w => !(listed && w.Code is CutNothing or CutMissed or JoinNothing or IntersectNothing or JoinApart))],
        };
    }

    // A list of tools is taken one at a time, each a Kerf operation of its own, so the record the result carries is of the
    // last item's alone: what the node made can't be read from it (D5's made-by step, F14), and that is said.
    private static string? OneAtATime(string display, int tools) =>
        tools > 1 ? $"its tool is a list, taken one item at a time, and Kerf's record is of the last item's {display.ToLowerInvariant()} alone" : null;

    private static Result<Part> Apply(string id, Part a, Part b) => id switch
    {
        "op.join" => a.Add(b),
        "op.cut" => a.Subtract(b),
        _ => a.Common(b),
    };

    // What an item of a list of tools did that a maker wouldn't mean, by the codes the whole uses (Checked): a cut that
    // removed nothing, a join that added nothing or touched nothing, an intersection that kept all of what was left (each
    // a warning), or an intersection that left nothing (the error, naming the item).
    private static (string Code, string Said, bool Error)? Missed(string id, Part before, Part tool, Part after)
    {
        static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b));
        return id switch
        {
            "op.cut" when Same(after.Volume, before.Volume) => (CutMissed, "cut nothing: it doesn't touch what is left of the target", false),
            "op.join" when after.Solids().Count >= before.Solids().Count + tool.Solids().Count && after.Solids().Count > 1 =>
                (JoinApart, $"doesn't touch the target: the result is {after.Solids().Count} separate solids", false),
            "op.join" when Same(after.Volume, before.Volume) && after.Solids().Count == before.Solids().Count =>
                (JoinNothing, "adds nothing: it lies wholly inside the target and what is joined to it before it", false),
            "op.intersect" when after.Solids().Count == 0 || Same(after.Volume, 0) => (EmptyIntersection, "", true),
            "op.intersect" when Same(after.Volume, before.Volume) =>
                (IntersectNothing, "changes nothing: it holds all of what is left of the target", false),
            _ => null,
        };
    }

    /// <summary>A Boolean whose tool is an empty list: usually a loop that ran no passes or a list that made nothing.
    /// Joined or cut, the target comes back as it was, with a warning. Intersected, the target would come back whole too,
    /// as nothing limits it, which is never what an intersection is for: an error, never the target passed through.</summary>
    private static Value EmptyList(string id, Value target)
    {
        const string why = "The tool is an empty list";
        const string fill = "A loop that ran no passes, or a list whose items made nothing, gives an empty list: check its count, or what it holds.";
        return id switch
        {
            // Its code is the error of an intersection with nothing to keep, as swarf.intersect-nothing is the warning of
            // an intersection that changes nothing (the soak's review of the family, 21 November 2026).
            "op.intersect" => new ErrorValue(EmptyIntersection, $"{why}: there is nothing to intersect the target with.") { Try = fill },
            "op.cut" => target with { Warnings = [new Notice(CutNothing, $"{why}: nothing was cut.") { Try = fill }] },
            _ => target with { Warnings = [new Notice(JoinNothing, $"{why}: nothing was joined.") { Try = fill }] },
        };
    }

    private static Value CombineSketches(string id, string display, Sketch target, IReadOnlyList<Sketch> tools, bool listed, string hint)
    {
        if (HasPoints(target, "target", display) is { } inTarget)
        {
            return inTarget;
        }

        static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b));
        var sketch = target;
        var warnings = new List<Notice>();
        for (var n = 0; n < tools.Count; n++)
        {
            if (HasPoints(tools[n], "tool", display) is { } inTool)
            {
                return inTool;
            }

            var step = From(id switch { "op.join" => sketch.Add(tools[n]), "op.cut" => sketch.Subtract(tools[n]), _ => sketch.Common(tools[n]) });
            if (step is not SketchValue next)
            {
                return step;
            }

            if (listed && id == "op.intersect" && (next.Sketch.Faces().Count == 0 || Same(next.Sketch.Area, 0)))
            {
                return new ErrorValue(EmptyIntersection, $"Item {n} of the tool (numbered from 0) doesn't overlap the target, so intersecting them leaves nothing.")
                {
                    Try = hint + " An intersection keeps only what is inside the target and every item of the tool.",
                };
            }

            // By area, as the whole is below: the same codes and words as an item of solids.
            if (listed && Same(next.Sketch.Area, sketch.Area))
            {
                var said = id switch
                {
                    "op.cut" => (CutMissed, "cut nothing: it doesn't touch what is left of the target"),
                    "op.join" => (JoinNothing, "adds nothing: it lies wholly inside the target and what is joined to it before it"),
                    _ => (IntersectNothing, "changes nothing: it holds all of what is left of the target"),
                };
                warnings.Add(new Notice(said.Item1, $"Item {n} of the tool (numbered from 0) {said.Item2}.") { Try = hint });
            }

            sketch = next.Sketch;
        }

        // Nothing left is an error, as for solids (D13).
        if (sketch.Faces().Count == 0 || Same(sketch.Area, 0))
        {
            return Empty(id, "tool", "target", hint);
        }

        if (warnings.Count > 0)
        {
            return new SketchValue(sketch) { Warnings = warnings, Unrecorded = OneAtATime(display, tools.Count) };
        }

        Notice? nothing = !Same(sketch.Area, target.Area) ? null : id switch
        {
            "op.cut" => new Notice(CutNothing, "The tool doesn't touch the target: nothing was cut."),
            "op.join" => new Notice(JoinNothing, "The tool lies wholly inside the target: joining it adds nothing."),
            _ => new Notice(IntersectNothing, "The tool holds the whole target: intersecting them keeps all of the target, so nothing changes."),
        };
        return nothing is null
            ? new SketchValue(sketch) { Unrecorded = OneAtATime(display, tools.Count) }
            : new SketchValue(sketch) { Warnings = [nothing with { Try = hint }], Unrecorded = OneAtATime(display, tools.Count) };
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
                AlsoAccepts = [ValueKind.Faces], NothingChosen = "nothing is extruded", Picking = "to extrude",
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
        // Grown where it lies, so its own plane is the sketch's (D10): a Revolve after it turns about its own vertical.
        Evaluate = i => From(Kerf.Modeling.Operations.Offset(i.Sketch("shape"), i.Number("distance"))) is var made && made is SketchValue grown
            ? grown with { Frame = (i["shape"] as SketchValue)?.Frame }
            : made,
        Export = e => $"Offset({e["shape"]}, {e["distance"]}).Value",
    };
}
