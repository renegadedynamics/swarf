using Kerf;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The built-in operations (roadmap step 4): a number, three primitives, moving and rotating, the three Booleans,
/// fillet, chamfer, extruding faces, and selecting edges and faces. Each evaluates with Kerf.Modeling and exports as
/// the same Kerf.Modeling call (C9), so the C# gives the graph's result.
/// </summary>
public static partial class BuiltIn
{
    public static IReadOnlyList<Operation> All { get; } =
    [
        Number(), YesOrNo(), Choice(), Box(), Cylinder(), Sphere(), Cone(), Torus(), Wedge(), Move(), Rotate(), PlaceAgainstOperation(), Scale(), Join(), Cut(), Intersect(), Fillet(), Chamfer(),
        Extrude(), Shell(), Hole(), Thread(), .. Shaping(), .. Patterns(), Edges(), Faces(), .. PlanesAndAxes(), .. Points(), .. SpaceCurveOperations(), .. Sketches(), .. ImportOperations(), .. Program(), .. Assemblies(), .. Expressions(), .. Flow.All(),
    ];

    // Parameters, briefly.
    private static Parameter Length(string name, string display, double @default) =>
        new(name, display, ValueKind.Number)
        {
            Dimension = Dimension.Length, Default = new NumberValue(@default, Dimension.Length), Minimum = 0, MinimumExclusive = true,
        };

    private static Parameter Solid(string name, string display) => new(name, display, ValueKind.Part);

    /// <summary>A choice of options, its default given by key (D15 of docs/format-4.md: files and code use keys).</summary>
    private static Parameter ChoiceOf(string name, string display, ChoiceOption[] choices, string @default) =>
        new(name, display, ValueKind.Choice) { Choices = choices, Default = new ChoiceValue(@default) };

    // ----- Values

    private static Operation Number() => new()
    {
        Id = "value.number", DisplayName = "Number", Category = "Values", Icon = "hash", NameStem = "number",
        Documentation = "A number of a kind it says: a length, an angle, or a plain number. Name it to use it in other nodes.",
        Parameters =
        [
            new Parameter("value", "Value", ValueKind.Number)
            {
                Documentation = "The number, of its kind: 10 mm, 30°, or a plain 3; or a sum. A number typed without a unit is of this kind.",
                Default = new NumberValue(10, Dimension.Length),
            },
            // What it holds, said rather than guessed from its value (owner's ruling on #158): what a bare number typed
            // into it means, and what its value must come to.
            ChoiceOf("kind", "Kind", NumberKinds, "length") with
            {
                Documentation = "What it holds: a length, an angle, or a plain number such as a count. A value of another kind is its error.",
            },
        ],
        Output = ValueKind.Number,
        Chain = Chain.None,
        Evaluate = i =>
        {
            var value = (NumberValue)i["value"];
            var kind = KindOfNumber(i.Choice("kind"));
            return value.Dimension == kind
                ? value
                : new ErrorValue("swarf.units", $"This Number holds {Parameter.Describe(kind)}, and its value is {Parameter.Describe(value.Dimension)} ({value.Worded}): " +
                                                $"change its kind, or give {Parameter.Describe(kind)}.");
        },
        Export = e => e["value"],
    };

    /// <summary>The kinds a Number node holds, by key (D15): a length, an angle, a plain number.</summary>
    public static ChoiceOption[] NumberKinds => [new("length", "Length"), new("angle", "Angle"), new("number", "Number")];

    /// <summary>What a Number node of a kind (its key) holds.</summary>
    public static Dimension KindOfNumber(string? key) => key switch
    {
        "angle" => Dimension.Angle,
        "number" => Dimension.None,
        _ => Dimension.Length,
    };

    /// <summary>The key of the Number kind that holds a dimension.</summary>
    public static string NumberKindOf(Dimension dimension) => dimension switch
    {
        Dimension.Angle => "angle",
        Dimension.None => "number",
        _ => "length",
    };

    /// <summary>A yes or no, named to be used by name (docs/expressions.md, part 2): a condition worked out once and used
    /// by several ifs, or a while's or an until's condition block.</summary>
    private static Operation YesOrNo() => new()
    {
        Id = "value.boolean", DisplayName = "Yes or no", Category = "Values", Icon = "toggle-right", NameStem = "test",
        Documentation = "A yes or no: typed, or an expression such as width > 30 and holes < 5. Name it to use it in other nodes.",
        Parameters =
        [
            new Parameter("value", "Value", ValueKind.Boolean)
            {
                Documentation = "Yes, no, or an expression that comes to one: comparisons (<, <=, =, !=, >=, >) joined by and, or, not.",
                Default = new BooleanValue(true), Condition = true,
            },
        ],
        Output = ValueKind.Boolean,
        Chain = Chain.None,
        Evaluate = i => i["value"],
        Export = e => e["value"],
    };

    /// <summary>The Choice node's operation.</summary>
    public const string ChoiceNode = "value.choice";

    /// <summary>
    /// A named choice (D15 of docs/format-4.md), as a Number node is a named number: one of a stated set of options, by
    /// key, so that a parameter of the graph can drive any choice a node makes ("countersunk or plain", "M3 or M4"). A
    /// node's choice given by reference to it must be one of that node's options, which the file checks; the value is
    /// checked again where it arrives.
    /// </summary>
    private static Operation Choice() => new()
    {
        Id = ChoiceNode, DisplayName = "Choice", Category = "Values", Icon = "list", NameStem = "choice",
        Documentation = "One of a set of options, such as M3 or M4, or plain or countersunk. Give it to a node's choice by name, and make it a " +
                        "parameter of the graph, so one change sets every node that uses it.",
        Parameters =
        [
            new Parameter("value", "Value", ValueKind.Choice)
            {
                Documentation = "Which option it holds, of the options it offers.",
                Default = new ChoiceValue("yes") { Of = ["yes", "no"] },
            },
        ],
        Output = ValueKind.Choice,
        Chain = Chain.None,
        // What it gives is the key alone: the options are the node's own, for checking what it drives.
        Evaluate = i => i["value"] is ChoiceValue c ? new ChoiceValue(c.Choice) : i["value"],
        Export = e => e.Literal("value") is ChoiceValue c ? Results.String(c.Choice) : e["value"],
    };

    /// <summary>Why a Choice node's options can't be its options, or null: at least one, each written, none twice, and the
    /// one it holds among them.</summary>
    public static string? ChoiceProblem(ChoiceValue value)
    {
        if (value.Of is not { Count: > 0 } of)
        {
            return "a Choice node needs at least one option (\"of\")";
        }

        // The one rule for keys, a row's and an option's alike (TableKind.KeyRule).
        if (of.FirstOrDefault(k => Graphs.TableKind.KeyRule(k) is not null) is { } bad)
        {
            return $"the option \"{bad}\" can't be one: {Graphs.TableKind.KeyRule(bad)}";
        }

        if (of.GroupBy(k => k, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            return $"the option \"{twice.Key}\" is there twice";
        }

        return of.Contains(value.Choice, StringComparer.Ordinal) ? null : $"\"{value.Choice}\" isn't one of its options ({string.Join(", ", of)})";
    }


    /// <summary>
    /// A Boolean that did nothing a maker would mean is right but worth a look (loud, not wrong): a cut that removed
    /// nothing, an intersection with nothing in common, a join of solids that don't touch. Often the tool is the
    /// wrong node, or in the wrong place.
    /// </summary>
    private static Value Checked(string id, Part target, Part tool, Value result, string toolName, string targetName, string hint) =>
        result is PartValue { Part: var made } && !Booleans.IsEmpty(made) && Booleans.Impossible(id, target, tool, made, toolName, targetName) is { } wrong
            ? Failed(wrong)
            : Checked(id, target, tool.Solids().Count, result, toolName, targetName, hint);

    // The same, where the tool may have been several (a list of them): the most solids any one of them had.
    private static Value Checked(string id, Part target, int toolSolids, Value result, string toolName, string targetName, string hint)
    {
        if (result is not PartValue { Part: var part })
        {
            return result;
        }

        // A Boolean that leaves nothing is an error, not an empty solid passed on (D13 of docs/format-4.md): a cut that
        // was silent was almost always a target that's the wrong solid, such as a pattern's copies cut from the solid
        // they copy (the guide's how-to pages found it, 16 November 2026), and an intersection of solids that don't
        // overlap gave an empty solid that every node below then failed on, far from the cause.
        if (Booleans.IsEmpty(part))
        {
            return Empty(id, toolName, targetName, hint);
        }

        // Each way a combining step can do nothing is said by its verb's code (the soak, 21 November 2026: a collar joined
        // to a post grown round it added nothing, said nowhere), by the checks the exported code runs too (Booleans).
        var warning = Booleans.Warning(id, target, toolSolids, part, toolName, targetName, hint) is { } found ? Said(found) : null;
        return warning is null ? result : result with { Warnings = [.. result.Warnings, warning] };
    }

    /// <summary>A finding of the shared checks (Booleans), as the node's warning.</summary>
    internal static Notice Said(Booleans.Finding found) => new(found.Code, found.Said) { Try = found.Try };

    /// <summary>A finding of the shared checks (Booleans), as the node's error.</summary>
    internal static ErrorValue Failed(Booleans.Finding found) => new(found.Code, found.Said) { Try = found.Try };

    // One code, one meaning (the review of the family): *-nothing, a step, or an item or copy of it, that met the target
    // and changed nothing (or an empty list); *-missed and join-apart, an item or copy that didn't meet the target.

    /// <summary>The warning of a cut whose tool doesn't touch the target, so removes nothing; or of an empty list.</summary>
    public const string CutNothing = "swarf.cut-nothing";

    /// <summary>The warning of an item of a cut's list, or some of a pattern's count, that doesn't meet (what is left of)
    /// the target, so cuts nothing.</summary>
    public const string CutMissed = "swarf.cut-missed";

    /// <summary>The warning of a join, an item of its list or some of a pattern's count, that adds nothing as it lies
    /// wholly inside what it is joined to; or of an empty list.</summary>
    public const string JoinNothing = "swarf.join-nothing";

    /// <summary>The warning of copies of a pattern joined to its target that may add nothing: the join Kerf uses to tell
    /// failed or gave a warning that leaves it in doubt, so it isn't said that they do (<see cref="JoinNothing"/>).</summary>
    public const string JoinMayAddNothing = "swarf.join-unsure";

    /// <summary>The warning of an intersection that changes nothing: its tool, or an item of its list, holds all of what
    /// it is intersected with.</summary>
    public const string IntersectNothing = "swarf.intersect-nothing";

    /// <summary>The warning of some of a pattern's count that, intersected with the target, share nothing with it, so add
    /// nothing to what is kept. (An item of a list that does so leaves nothing: <see cref="EmptyIntersection"/>.)</summary>
    public const string IntersectMissed = "swarf.intersect-missed";

    /// <summary>The warning of a join, an item of its list or some of a pattern's count, that doesn't touch the target.</summary>
    public const string JoinApart = "swarf.join-apart";

    /// <summary>The warning of a cut that leaves the target in more pieces than it was.</summary>
    public const string CutApart = "swarf.cut-apart";

    /// <summary>The warning of an intersection that leaves more pieces than the target was.</summary>
    public const string IntersectApart = "swarf.intersect-apart";

    /// <summary>The error of a Boolean, of solids or of sketches, whose result is empty: it says what didn't overlap, or
    /// what took everything away (D13).</summary>
    private static ErrorValue Empty(string id, string toolName, string targetName, string hint) => Failed(Booleans.Empty(id, toolName, targetName, hint));

    /// <summary>
    /// What an operation gave, unless it is a solid with no volume, which is an error (F10's review: a circle on XY
    /// revolved about Z gave a part of volume 0, shown as though it were one). Every operation's result passes here,
    /// so no flat or empty solid is passed on to fail, or worse to pass, far from its cause. Kerf's warnings in measuring
    /// the figure are the node's where this measured it afresh (<see cref="Volumes.Usual"/>), and the refusal's where the
    /// figure refuses it; a figure kept already (a Move's, of a shell measured before it) passes saying nothing, so a shell's
    /// warning isn't said again by every Move after it.
    /// </summary>
    public static Value WithVolume(Operation operation, Value value)
    {
        if (value is not PartValue { Part: var part })
        {
            return value;
        }

        if (part.Solids().Count > 0)
        {
            var usual = Volumes.Usual(part, out var said);
            if (usual.Value >= 1e-9)
            {
                return value;
            }

            if (!said)
            {
                Warned.KeepOnce(usual.Warnings);
            }
        }

        return NoVolumeOf(operation);
    }

    private static ErrorValue NoVolumeOf(Operation operation) =>
        new(NoVolume, $"{operation.DisplayName} made a solid with no volume.")
            {
                Try = operation.Id == "op.revolve"
                    ? "A sketch turned about an axis square to its plane only turns within that plane, as a circle on XY does about Z. " +
                      "Choose the axis to turn round in the inspector: the sketch's vertical or horizontal, or another in the sketch's plane, " +
                      "with the sketch to one side of it; or draw " +
                      "the sketch on a plane that holds the axis (XZ or YZ, for Z)."
                    : "Check its sizes, and that what it works on has a volume.",
            };

    /// <summary>The error of an operation whose solid has no volume.</summary>
    public const string NoVolume = "swarf.no-volume";

    /// <summary>The error of a cut that leaves nothing.</summary>
    public const string EmptyCut = Booleans.EmptyCut;

    /// <summary>The error of an intersection of shapes that don't overlap (D13): never an empty shape passed on.</summary>
    public const string EmptyIntersection = Booleans.EmptyIntersection;

    // ----- Joining, cutting or intersecting what a feature makes (owner, 16 November 2026): Extrude, Extrude sketch and
    // Revolve make a new solid, or join it to a target, cut it from one, or intersect it with one, in the same node.

    private const string NewSolid = "new";

    // A property, not a field: All, above, is set first and uses it.
    private static ChoiceOption[] Combinations => [new(NewSolid, "New solid"), new("join", "Join"), new("cut", "Cut"), new("intersect", "Intersect")];

    private static Parameter[] Combining(string made) =>
    [
        ChoiceOf("result", "Result", Combinations, NewSolid) with
        {
            Documentation = $"A new solid, or the {made} joined to the target, cut from it or intersected with it. Swarf picks Join for a new " +
                            "node when it can tell which solid the faces or sketch came from.",
        },
        Solid("target", "Target") with
        {
            OnlyWhen = new UsedWhen("result", [.. Combinations.Skip(1).Select(o => o.Key)]),
            MeshAsSolid = true,
            Documentation = $"The solid the {made} is joined to, cut from or intersected with. A closed mesh is taken as the solid it bounds.",
        },
    ];

    /// <summary>Whether the result cuts or intersects, so the feature goes into the material.</summary>
    private static bool Into(Inputs i) => i.Choice("result") is "cut" or "intersect";

    private static bool Into(ExportInputs e) => (e.Literal("result") as ChoiceValue)?.Choice is "cut" or "intersect";

    /// <summary>What a feature made, as the node's result: on its own, or combined with the target, with the Booleans'
    /// loud checks. A failure says which half failed.</summary>
    private static Value Combined(Inputs i, string made, Result<Part> feature)
    {
        if (!feature.TryGetValue(out var part))
        {
            return ErrorValue.From(feature);
        }

        return Combined(i, made, part) is var combined && feature.Diagnostics.Any(d => !d.IsError)
            ? combined with { Warnings = [.. Notice.Of(feature.Diagnostics), .. combined.Warnings] }
            : combined;
    }

    /// <summary>What a feature made (a part, for operations of Kerf's that give one rather than a Result), combined as the
    /// node says.</summary>
    private static Value Combined(Inputs i, string made, Part part)
    {
        var choice = i.Choice("result");
        if (choice == NewSolid)
        {
            return new PartValue(part);
        }

        var target = i.Part("target");
        var (combined, doing, id) = choice switch
        {
            "join" => (Warned.Kept(target.Add(part)), "joining it to the target", "op.join"),
            "cut" => (Warned.Kept(target.Subtract(part)), "cutting it from the target", "op.cut"),
            _ => (Warned.Kept(target.Intersect(part)), "intersecting it with the target", "op.intersect"),
        };
        if (!combined.TryGetValue(out var result))
        {
            // Said here, not by Explain: which half failed is the news, and Kerf's words follow as the detail.
            return ErrorValue.From(combined) with
            {
                Message = $"The {made} worked; {doing} failed.",
                Try = "Booleans fail most where faces only just touch or lie exactly on each other: move the " + made +
                      InWords.Fixed(" a little (0.01 mm will do), so the faces clearly cross or clearly part."),
                Unexplained = false,
            };
        }

        return Checked(id, target, part, new PartValue(result), made, "target", Booleans.Hint(made));
    }

    /// <summary>The feature's C# combined with the target's, as the node combines them, by the checks the node runs
    /// (Booleans): an empty result refused, one that does nothing kept as a warning.</summary>
    private static string Combined(ExportInputs e, string made, string feature) => (e.Literal("result") as ChoiceValue)?.Choice switch
    {
        "join" => $"Booleans.Join({e["target"]}, {feature}, made: \"{made}\")",
        "cut" => $"Booleans.Cut({e["target"]}, {feature}, made: \"{made}\")",
        "intersect" => $"Booleans.Intersect({e["target"]}, {feature}, made: \"{made}\")",
        _ => feature,
    };

    /// <summary>A C# expression negated, readably: <c>-5.0</c>, <c>-depth</c>, <c>-(a + b)</c>.</summary>
    private static string Negated(string expression) =>
        expression.StartsWith('-') ? expression[1..] is var rest && rest.All(c => char.IsLetterOrDigit(c) || c is '.' or '_') ? rest : $"-({expression})"
        : expression.All(c => char.IsLetterOrDigit(c) || c is '.' or '_') ? "-" + expression : $"-({expression})";

    private static ErrorValue? NotZero(Inputs i, string name) =>
        i.Number(name) == 0 ? new ErrorValue("swarf.zero-distance", Checks.NoDistance) : null;

    // ----- Features

    // Fillet, Chamfer, Shell and Draft take a selection and no shape besides (D4 of docs/format-4.md): the selection knows
    // the solid it is of, which is the solid they work on and carry on, so a fillet's edges and its solid can't part.

    private static Operation Fillet() => new()
    {
        Id = "op.fillet", DisplayName = "Fillet", Category = "Features", Icon = "squircle", NameStem = "fillet",
        Documentation = "Rounds edges of a solid: the solid the edges are selected of.",
        Parameters =
        [
            new Parameter("edges", "Edges", ValueKind.Edges)
            {
                Verb = "round", NothingChosen = "nothing is rounded",
                Documentation = "The edges to round, and so the solid: pick them in the view, or write a selector of the solid's edges.",
            },
            Length("radius", "Radius", 1) with { Grips = i => GripsOf.AcrossEdges(i, rounded: true), Documentation = "The rounding's radius. Too large is an error that says the most that fits." },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("edges", carriesOn: "edges"),
        Evaluate = i => OfSolid(i.Edges("edges"), "A fillet rounds",
            solid => Lost(solid, i.Edges("edges").Edges, Results.From(Kerf.Modeling.Operations.Fillet(solid, i.Edges("edges").Edges, i.Number("radius"))))),
        Export = e => $"Losses.Fillet({e.Of("edges")}, {e["edges"]}, {e["radius"]})",
    };

    // A solid with its edges rounded or cut, warned of where a face they don't touch went too (Losses).
    private static Value Lost(Part solid, IReadOnlyList<Edge> edges, Value made) =>
        made is PartValue { Part: var part } && Losses.Gone(solid, edges, part) is { Count: > 0 } gone
            ? made with { Warnings = [.. made.Warnings, new Notice(Losses.FacesGone, Losses.GoneSaid(gone.Count)) { Try = Losses.RoundTry, Where = Values.Place.Of(gone.Select(f => (Kerf.Topology.Shape)f)) }] }
            : made;

    // Chamfer: BuiltIn.Chamfers.cs (one length, two lengths, or a length and an angle).

    /// <summary>What an operation makes of the solid a selection is of; a selection of a sketch's edges or faces is its
    /// error, saying so, since these operations reshape solids.</summary>
    private static Value OfSolid(SelectionValue selection, string does, Func<Part, Value> make) =>
        selection.Of is Part solid
            ? make(solid)
            : new ErrorValue("swarf.wrong-argument", $"{does} a solid's {(selection is EdgesValue ? "edges" : "faces")}, and these are a sketch's.")
            {
                Try = "Select them of a solid.",
            };

    /// <summary>
    /// A solid hollowed to a wall thickness, the chosen faces left open (an enclosure, a box with no lid): Kerf's Offset
    /// with openings. Inside keeps the outside as it is and makes the walls inwards; outside keeps the inside.
    /// </summary>
    private static Operation Shell() => new()
    {
        Id = "op.shell", DisplayName = "Shell", Category = "Features", Icon = "square-dashed", NameStem = "shell",
        Documentation = "Hollows a solid to a wall thickness, leaving the chosen faces open: an enclosure, a box with no lid. The solid is the " +
                        "one the openings are selected of. Inside keeps the outside's size; outside keeps the inside's.",
        Parameters =
        [
            new Parameter("openings", "Openings", ValueKind.Faces)
            {
                Verb = "hollow", NothingChosen = "nothing is hollowed", Picking = "to leave open",
                Documentation = "The faces left open, and so the solid to hollow: the solid's top by default.",
            },
            Length("thickness", "Thickness", 2) with { Documentation = "How thick the walls are." },
            ChoiceOf("side", "Walls", [new("inside", "Inside"), new("outside", "Outside")], "inside") with { Documentation = "Which way the walls go from the solid's faces." },
            ChoiceOf("corners", "Corners", ShellCorners, RoundedCorners) with
            {
                Tucked = true,
                Documentation = "How the new walls turn a corner that opens out as they move away from the solid's faces: rounded, an arc as wide as " +
                                "the wall is thick, or sharp, the walls carried on until they meet. Outside walls open out at the solid's outside " +
                                "corners, so a sharp box stays a sharp box; inside walls, at its inside corners (the crook of an L). Any other " +
                                "corner is sharp either way.",
            },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("openings", carriesOn: "openings"),
        // An outward wall over a free-form face is warned, as Kerf extends it to the opening approximately (OffsetChecks);
        // the volume of a solid with offset faces is measured finer wherever it is shown (Volumes).
        Evaluate = i => OfSolid(i.Faces("openings"), "A shell opens",
            solid =>
            {
                var (openings, thickness) = (i.Faces("openings").Faces, i.Choice("side") == "outside" ? i.Number("thickness") : -i.Number("thickness"));
                var join = i.Choice("corners") == SharpCorners ? JoinKind.Intersection : JoinKind.Arc;
                var shelled = Shells.Made(solid, thickness, new Kerf.Modeling.ModelOffsetOptions { Openings = [.. openings], Join = join });
                if (Shells.Couldnt(shelled, solid, openings, thickness) is { } couldnt)
                {
                    return Refusal(couldnt);
                }

                var (refused, warned) = Shells.Judged(shelled, solid, openings, thickness, join);
                if (refused is not null)
                {
                    return Refusal(refused);
                }

                var made = OffsetChecks.Rim(Results.From(shelled), solid, openings, thickness > 0);
                return warned is { } said && made is PartValue part
                    ? part with { Warnings = [.. part.Warnings, new Notice(said.Code, said.Said) { Try = said.Try }] }
                    : made;
            }),
        Export = e =>
        {
            var thickness = (e.Literal("side") as ChoiceValue)?.Choice == "outside" ? e["thickness"] : Negated(e["thickness"]);
            var sharp = (e.Literal("corners") as ChoiceValue)?.Choice == SharpCorners ? ", Join = JoinKind.Intersection" : "";
            return $"Shells.Hollowed({e.Of("openings")}, {thickness}, new ModelOffsetOptions {{ Openings = [.. {e["openings"]}]{sharp} }})";
        },
    };

    /// <summary>How an offset's new sides turn a corner that opens out (proposed, 22 December 2026), by key: rounded, as a
    /// Shell's always were; or sharp.</summary>
    public static ChoiceOption[] ShellCorners => [new(RoundedCorners, "Rounded"), new(SharpCorners, "Sharp")];

    /// <summary>Corners made as arcs.</summary>
    public const string RoundedCorners = "rounded";

    /// <summary>Corners whose sides are carried on until they meet.</summary>
    public const string SharpCorners = "sharp";

    // ----- Selectors (C14; D4 of docs/format-4.md). A selector is an argument of its own kind (Graphs.Selector), worked
    // out wherever it is written; the Edges and Faces nodes are named selections, as a Number node is a named number.

    private static Operation Edges() => SelectorNode(SelectEdges, "Edges", "edges", ValueKind.Edges);

    private static Operation Faces() => SelectorNode(SelectFaces, "Faces", "faces", ValueKind.Faces);

    /// <summary>The Edges node's operation.</summary>
    public const string SelectEdges = "select.edges";

    /// <summary>The Faces node's operation.</summary>
    public const string SelectFaces = "select.faces";

    /// <summary>Whether an operation is a selector node's: a named selection, whose result is its selector's.</summary>
    public static bool IsSelectorNode(string operation) => operation is SelectEdges or SelectFaces;

    private static Operation SelectorNode(string id, string display, string stem, ValueKind output) => new()
    {
        Id = id, DisplayName = display, Category = "Selectors", Icon = "mouse-pointer-click", NameStem = stem,
        Documentation = $"A named selection: {display.ToLowerInvariant()} of a solid or a sketch, selected step by step: by geometry type, by the axis " +
                        "they are parallel to, by grouping along an axis or by a measure and taking one group. No steps selects them all. Name it " +
                        "to use the same selection in several nodes.",
        Parameters =
        [
            new Parameter("select", "Selector", output)
            {
                Documentation = "The selector: the shape it selects of, and its steps.",
            },
        ],
        Output = output,
        Chain = Chain.Leads("select", carriesOn: null),
        Evaluate = i => i["select"],
        Export = e => e["select"],
    };

    /// <summary>
    /// What a rule selects of a shape (C14): the selection, knowing its shape and what it is now
    /// (<see cref="SelectionValue.Now"/>), with a warning if it is picked by number; or the error of a rule that
    /// can't be applied or selects nothing. It doesn't look at what the selector remembered: that is
    /// <see cref="Remembered"/>'s, kept apart so that remembering a selection anew works nothing out again.
    /// </summary>
    public static Value Select(ModelShape shape, Selects of, SelectorSteps steps)
    {
        var what = of == Selects.Edges ? "edges" : "faces";
        try
        {
            SelectionValue value;
            if (of == Selects.Edges)
            {
                var edges = steps.Edges(shape);
                value = new EdgesValue(edges, shape) { Now = Expectation.Of(edges, shape) };
            }
            else
            {
                var faces = steps.Faces(shape);
                value = new FacesValue(faces, shape) { Now = Expectation.Of(faces, shape) };
            }

            if (value.Count == 0)
            {
                // In the words the exported code refuses it in (one copy).
                var nothing = NothingSelected.Of(what);
                return new ErrorValue(nothing.Code, nothing.Carrying.Said) { Try = nothing.Carrying.Try };
            }

            if (steps.Numbers is not { } numbers)
            {
                return value;
            }

            return value with
            {
                Warnings =
                [
                    new Notice(PickedByNumber, $"Picked by number ({what[..^1]} {string.Join(", ", numbers)}): after a change above, the numbers can mean other {what}.")
                    {
                        Try = "A selector is safer: pick them in the view and choose one of the selectors offered.",
                    },
                ],
            };
        }
        catch (SelectorException e)
        {
            return Refused(e);
        }
    }

    // A rule that can't be applied, in Swarf's own words (a SelectorException's), with Kerf's kept as the detail.
    public static ErrorValue Refused(SelectorException e) => new(e.Code, e.Carrying.Message) { Try = e.Carrying.Try, Detail = e.Detail };

    /// <summary>
    /// A selection checked against what its selector selected when made (D6 of docs/format-4.md): a large difference is
    /// a warning, and so is a selector that remembers nothing (<c>"expect": "unset"</c>), which could never warn of a
    /// change. An error is given back as it is.
    /// </summary>
    /// <param name="axis">Whether an axis is taken from it (<see cref="AxisSources"/>), so that which way its line runs matters.</param>
    public static Value Remembered(Value selection, Expectation? expect, Selects of, bool axis = false)
    {
        if (selection is not SelectionValue { Now: { } now } value)
        {
            return selection;
        }

        var what = of switch { Selects.Edges => "edges", Selects.Faces => "faces", _ => "places" };
        Notice? warning = null;
        if (expect is null && now.NothingChosen)
        {
            return selection; // a curve that was made starts where it was made from: nothing was chosen, so nothing is missed
        }

        if (expect is null)
        {
            warning = new Notice(NotRemembered, Selection.Instance.NotRememberedWords(what))
            {
                Try = of == Selects.Places ? now.Among is not null ? "Check it is the one you mean, then remember it."
                    : now.Types is ["meetings"] ? "Check it is the place you mean, then remember it."
                    : now.Types is [Expectation.FrameKind] ? "Check where it is and which way it points, then remember it." : "Check where it starts and which way it runs, then remember it."
                    : "Check the selection, then remember it.",
            };
        }
        else if (expect.Differences(now, what, axis) is { } difference)
        {
            warning = new Notice(SelectionChanged, difference)
            {
                Try = of != Selects.Places ? "Check the selection; if it's right, remember it, so the node warns only if it changes again."
                    : now.Types is [Expectation.FrameKind] ? "Look at it on the part. If it's where you mean, remember it, so the node warns only if that changes again. If not, pick the face or edge you mean, or change Points or Zero from and then remember it."
                    : expect.AmongDiffers(now) is not null ? "If it's the one you mean, remember it, so the node warns only if that changes again. If not, put the Nearest point on the one you mean, or choose another with Which."
                    : now.Types is ["meetings"] ? "If it's the place you mean, remember it, so the node warns only if that changes again. If not, choose another with Which."
                    : "If it's right as it is, remember it, so the node warns only if that changes again. If not, turn on the switch that runs it the other way, or pick other edges.",
                Where = expect.Where(now, value switch
                {
                    EdgesValue e => [.. e.Edges.Select(x => x.AsShape())],
                    FacesValue f => [.. f.Faces.Select(x => x.AsShape())],
                    _ => [],
                }, what),
            };
        }

        // With nothing to say, the next edit remembers it as it is now (C14): what that takes is found here, and not where the edit is made.
        if (warning is null)
        {
            now.Prepare();
        }

        return warning is null ? value : value with { Warnings = [.. value.Warnings, warning] };
    }

    /// <summary>The selection of a selector with no rule yet (D7): nothing, of its shape, and it says so.</summary>
    public static SelectionValue Unchosen(ModelShape shape, Selects of) =>
        of == Selects.Edges ? new EdgesValue(NothingOfEdges, shape) { NoRule = true } : new FacesValue(NothingOfFaces, shape) { NoRule = true };

    // One empty list each: a selection is the same value when its list is the same object (the evaluator's cache).
    private static readonly ShapeList<Edge> NothingOfEdges = new([]);
    private static readonly ShapeList<Face> NothingOfFaces = new([]);

    /// <summary>The warning on a selection picked by number (C14).</summary>
    public const string PickedByNumber = "swarf.picked-by-number";

    /// <summary>The warning on a selection unlike what it selected when made (C14): the inspector offers to remember it.</summary>
    public const string SelectionChanged = Selection.Expectation.SelectionChanged;

    /// <summary>The code a changed selection is carried under on each step made from its step (C14, C24): what clears it is
    /// at that step (remember its selection there, or change its rule), never here.</summary>
    public const string MadeFromChangedSelection = "swarf.made-from-changed-selection";

    /// <summary>The warning on a selector that doesn't hold what it selected when made (<c>"expect": "unset"</c>, D6),
    /// until that is remembered.</summary>
    public const string NotRemembered = Selection.Instance.NotRemembered;

    /// <summary>The warning on a selector inside a loop or a function at an instance beyond the most cases it keeps
    /// (<see cref="Selection.CaseMap.Most"/>): nothing is remembered there, so it can't be checked. It travels, carried as
    /// <see cref="MadeFromUncheckedSelection"/> (C14, C24).</summary>
    public const string CasesFull = Selection.Instance.CasesFull;

    /// <summary>The code a selection that can't be checked is carried under on each step made from its step.</summary>
    public const string MadeFromUncheckedSelection = "swarf.made-from-unchecked-selection";

    /// <summary>The note on a selection remembered as its call or pass was made and not yet looked at (C14, 3 December
    /// 2026): cleared by Remember. A note, never a warning, and never in place of one.</summary>
    public const string SelectionNotChecked = "swarf.selection-not-checked";

    /// <summary>The warning on a node whose selector has no rule yet (D7): it gives its shape unchanged.</summary>
    public const string NothingChosen = "swarf.nothing-chosen";
}
