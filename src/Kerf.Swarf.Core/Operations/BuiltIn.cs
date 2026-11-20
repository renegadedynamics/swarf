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
    // Before All: static fields are set in the order written, and All's operations use these.
    private static readonly ChoiceOption[] Axes = [new("x", "X"), new("y", "Y"), new("z", "Z")];

    /// <summary>The three planes through the origin, as Kerf names them.</summary>
    private static readonly ChoiceOption[] Planes = [new("xy", "XY"), new("xz", "XZ"), new("yz", "YZ")];

    public static IReadOnlyList<Operation> All { get; } =
    [
        Number(), YesOrNo(), Box(), Cylinder(), Sphere(), Cone(), Torus(), Wedge(), Move(), Rotate(), Join(), Cut(), Intersect(), Fillet(), Chamfer(),
        Extrude(), Shell(), Hole(), .. Shaping(), .. Patterns(), Edges(), Faces(), .. PlanesAndAxes(), .. Sketches(), .. Program(), .. Expressions(), .. Flow.All(),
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

    private static Axis AxisOf(string key) => key switch
    {
        "x" => Axis.X,
        "y" => Axis.Y,
        "z" => Axis.Z,
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Not an axis."),
    };

    /// <summary>An axis's or a plane's key as Kerf's C# names it: "z" is <c>Axis.Z</c>, "xy" <c>Plane.XY</c>.</summary>
    private static string KerfName(string key) => key.ToUpperInvariant();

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
                : new ErrorValue("swarf.units", $"This Number holds {Parameter.Describe(kind)}, and its value is {Parameter.Describe(value.Dimension)} ({value.Summary}): " +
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

    // ----- Primitives (centred on the origin, as Kerf's are)

    private static Operation Box() => new()
    {
        Id = "part.box", DisplayName = "Box", Category = "Primitives", Icon = "box", NameStem = "box",
        Documentation = "A box centred on the origin.",
        Parameters =
        [
            Length("length", "Length", 10) with { Documentation = "The size along X." },
            Length("width", "Width", 10) with { Documentation = "The size along Y." },
            Length("height", "Height", 10) with { Documentation = "The size along Z." },
        ],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => new PartValue(new Box(i.Number("length"), i.Number("width"), i.Number("height"))),
        Export = e => $"new Box({e["length"]}, {e["width"]}, {e["height"]})",
    };

    private static Operation Cylinder() => new()
    {
        Id = "part.cylinder", DisplayName = "Cylinder", Category = "Primitives", Icon = "cylinder", NameStem = "cylinder",
        Documentation = "A cylinder along Z, centred on the origin.",
        Parameters =
        [
            Length("radius", "Radius", 5) with { Documentation = "The radius of its round faces." },
            Length("height", "Height", 10) with { Documentation = "The size along Z." },
        ],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => new PartValue(new Cylinder(i.Number("radius"), i.Number("height"))),
        Export = e => $"new Cylinder({e["radius"]}, {e["height"]})",
    };

    private static Operation Sphere() => new()
    {
        Id = "part.sphere", DisplayName = "Sphere", Category = "Primitives", Icon = "circle", NameStem = "sphere",
        Documentation = "A sphere centred on the origin.",
        Parameters = [Length("radius", "Radius", 5) with { Documentation = "The sphere's radius." }],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => new PartValue(new Sphere(i.Number("radius"))),
        Export = e => $"new Sphere({e["radius"]})",
    };

    private static Operation Cone() => new()
    {
        Id = "part.cone", DisplayName = "Cone", Category = "Primitives", Icon = "cone", NameStem = "cone",
        Documentation = "A cone along Z, centred on the origin: a top radius of 0 comes to a point; more makes a frustum.",
        Parameters =
        [
            Length("bottom", "Bottom radius", 10) with { Documentation = "The radius at the bottom." },
            SignedLength("top", "Top radius", 0) with { Minimum = 0, Documentation = "The radius at the top: 0 comes to a point." },
            Length("height", "Height", 20) with { Documentation = "The size along Z." },
        ],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => i.Number("bottom") == 0 && i.Number("top") == 0
            ? new ErrorValue("swarf.wrong-argument", "A cone needs a radius at one end at least.")
            : new PartValue(new Kerf.Modeling.Cone(i.Number("bottom"), i.Number("top"), i.Number("height"))),
        Export = e => $"new Cone({e["bottom"]}, {e["top"]}, {e["height"]})",
    };

    private static Operation Torus() => new()
    {
        Id = "part.torus", DisplayName = "Torus", Category = "Primitives", Icon = "donut", NameStem = "torus",
        Documentation = "A ring round Z, centred on the origin: the major radius to the middle of the tube, the minor radius the tube's.",
        Parameters =
        [
            Length("major", "Major radius", 20) with { Documentation = "From the centre to the middle of the tube." },
            Length("minor", "Minor radius", 4) with { Documentation = "The tube's radius, less than the major radius." },
        ],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => i.Number("minor") >= i.Number("major")
            ? new ErrorValue("swarf.wrong-argument", "The tube's radius must be less than the ring's, or the ring would pass through itself.")
            : new PartValue(new Kerf.Modeling.Torus(i.Number("major"), i.Number("minor"))),
        Export = e => $"new Torus({e["major"]}, {e["minor"]})",
    };

    /// <summary>A ramp, centred on the origin, Z up: Kerf's Wedge, which narrows along Y, turned so it narrows towards Z.</summary>
    private static Operation Wedge() => new()
    {
        Id = "part.wedge", DisplayName = "Wedge", Category = "Primitives", Icon = "triangle-right", NameStem = "wedge",
        Documentation = "A ramp centred on the origin: length along X, width along Y, height along Z, its top the top length long, from the -X end " +
                        "(0 for a sharp ramp, the length for a box).",
        Parameters =
        [
            Length("length", "Length", 40) with { Documentation = "The size along X: the bottom's length." },
            Length("width", "Width", 10) with { Documentation = "The size along Y." },
            Length("height", "Height", 20) with { Documentation = "The size along Z." },
            SignedLength("top", "Top length", 0) with { Minimum = 0, Documentation = "How long the top is, from the -X end: 0 comes to an edge." },
        ],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => i.Number("top") > i.Number("length")
            ? new ErrorValue("swarf.wrong-argument", "The top can't be longer than the length.")
            : new PartValue(new Kerf.Modeling.Wedge(i.Number("length"), i.Number("height"), i.Number("width"), 0, 0, i.Number("top"), i.Number("width"),
                new Rotation(90, 0, 0))),
        Export = e => $"new Wedge({e["length"]}, {e["height"]}, {e["width"]}, 0, 0, {e["top"]}, {e["width"]}, new Rotation(90, 0, 0))",
    };

    // ----- Placing

    private static Operation Move() => new()
    {
        Id = "op.move", DisplayName = "Move", Category = "Placing", Icon = "move", NameStem = "moved",
        Documentation = "Moves a solid by a vector.",
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "move", Documentation = "The solid to move." },
            new Parameter("by", "By", ValueKind.Vector) { Documentation = "How far along X, Y and Z.", Default = new VectorValue(10, 0, 0) },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("shape", carriesOn: "shape"),
        Evaluate = i =>
        {
            var o = i.Vector("by");
            return new PartValue(new Location(o.ToVector()) * i.Part("shape"));
        },
        Export = e => $"new Location({e["by"]}) * {e["shape"]}",
    };

    private static Operation Rotate() => new()
    {
        Id = "op.rotate", DisplayName = "Rotate", Category = "Placing", Icon = "rotate-3d", NameStem = "rotated",
        Documentation = "Rotates a solid about an axis: X, Y or Z through the origin, an axis node, a straight edge, or a round face's axis " +
                        "(turn a part about a hole). Positive is anticlockwise, seen from the axis's positive end.",
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "rotate", Documentation = "The solid to rotate." },
            AxisInput("axis", "Axis", "Z") with
            {
                Documentation = "The axis it turns about: X, Y or Z through the origin, an axis node, a straight edge, or a hole's or a cylinder's round face.",
            },
            new Parameter("angle", "Angle", ValueKind.Number)
            {
                Documentation = "How far it turns; positive is anticlockwise, seen from the axis's positive end.",
                Dimension = Dimension.Angle,
                Default = new NumberValue(90, Dimension.Angle),
            },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("shape", carriesOn: "shape"),
        Evaluate = i => new PartValue(i.Part("shape").Rotate(i.Axis("axis"), i.Number("angle"))),
        Export = e => $"{e["shape"]}.Rotate({e["axis"]}, {e["angle"]})",
    };

    // ----- Booleans

    private static Operation Boolean(string id, string display, string icon, string stem, string documentation,
                                     Func<Part, Part, Result<Part>> apply, string method) => new()
    {
        Id = id, DisplayName = display, Category = "Booleans", Icon = icon, NameStem = stem, Documentation = documentation,
        Parameters =
        [
            Solid("target", "Target") with { Verb = method switch { "Add" => "join to", "Subtract" => "cut from", _ => "intersect with" }, Documentation = method switch
            {
                "Add" => "The solid the tool is joined to.",
                "Subtract" => "The solid the tool is cut from.",
                _ => "One of the two solids; what they share is kept.",
            } },
            Solid("tool", "Tool") with { Documentation = method switch
            {
                "Add" => "The solid joined to the target.",
                "Subtract" => "The solid cut from the target.",
                _ => "The other solid.",
            } },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("tool", carriesOn: "target"),
        Evaluate = i => Checked(id, i.Part("target"), i.Part("tool"), Results.From(apply(i.Part("target"), i.Part("tool"))),
                                "tool", "target", "Is the tool the right node, in the right place?"),
        Export = e => $"{e["target"]}.{method}({e["tool"]}).Value",
    };

    /// <summary>
    /// A Boolean that did nothing a maker would mean is right but worth a look (loud, not wrong): a cut that removed
    /// nothing, an intersection with nothing in common, a join of solids that don't touch. Often the tool is the
    /// wrong node, or in the wrong place.
    /// </summary>
    private static Value Checked(string id, Part target, Part tool, Value result, string toolName, string targetName, string hint)
    {
        if (result is not PartValue { Part: var part })
        {
            return result;
        }

        static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b));

        // A cut that leaves nothing is an error, not an empty solid passed on: it was silent, and is almost always a
        // target that's the wrong solid, such as a pattern's copies cut from the solid they copy (the guide's how-to
        // pages found it, 16 November 2026).
        if (id == "op.cut" && part.Solids().Count == 0 || id == "op.cut" && Same(part.Volume, 0))
        {
            return new ErrorValue("swarf.empty-cut", $"Cutting the {toolName} from the {targetName} leaves nothing.") { Try = hint };
        }

        var warning = id switch
        {
            "op.cut" when Same(part.Volume, target.Volume) =>
                new Notice("swarf.cut-nothing", $"The {toolName} doesn't touch the {targetName}: nothing was cut."),
            "op.intersect" when Same(part.Volume, 0) =>
                new Notice("swarf.intersect-empty", $"The {targetName} and the {toolName} have nothing in common: the result is empty."),
            "op.join" when part.Solids().Count > Math.Max(target.Solids().Count, tool.Solids().Count) && part.Solids().Count > 1 =>
                new Notice("swarf.join-apart", $"The {toolName} doesn't touch the {targetName}: the result is {part.Solids().Count} separate solids."),
            _ => null,
        };
        return warning is null ? result : result with { Warnings = [.. result.Warnings, warning with { Try = hint }] };
    }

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
            Documentation = $"The solid the {made} is joined to, cut from or intersected with.",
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
            "join" => (target.Add(part), "joining it to the target", "op.join"),
            "cut" => (target.Subtract(part), "cutting it from the target", "op.cut"),
            _ => (target.Common(part), "intersecting it with the target", "op.intersect"),
        };
        if (!combined.TryGetValue(out var result))
        {
            // Said here, not by Explain: which half failed is the news, and Kerf's words follow as the detail.
            return ErrorValue.From(combined) with
            {
                Message = $"The {made} worked; {doing} failed.",
                Try = "Booleans fail most where faces only just touch or lie exactly on each other: move the " + made +
                      " a little (0.01 mm will do), so the faces clearly cross or clearly part.",
                Unexplained = false,
            };
        }

        var hint = made is "pattern" or "mirror"
            ? $"Is the target the right solid? It must be another solid, not the one the {made} copies (a new {made} node starts with that one, to join)."
            : "Is the target the right solid, and the distance the right way?";
        return Checked(id, target, part, new PartValue(result), made, "target", hint);
    }

    /// <summary>The feature's C# combined with the target's, as the node combines them.</summary>
    private static string Combined(ExportInputs e, string feature) => (e.Literal("result") as ChoiceValue)?.Choice switch
    {
        "join" => $"{e["target"]}.Add({feature}).Value",
        "cut" => $"{e["target"]}.Subtract({feature}).Value",
        "intersect" => $"{e["target"]}.Common({feature}).Value",
        _ => feature,
    };

    /// <summary>A C# expression negated, readably: <c>-5.0</c>, <c>-depth</c>, <c>-(a + b)</c>.</summary>
    private static string Negated(string expression) =>
        expression.StartsWith('-') ? expression[1..] is var rest && rest.All(c => char.IsLetterOrDigit(c) || c is '.' or '_') ? rest : $"-({expression})"
        : expression.All(c => char.IsLetterOrDigit(c) || c is '.' or '_') ? "-" + expression : $"-({expression})";

    private static ErrorValue? NotZero(Inputs i, string name) =>
        i.Number(name) == 0 ? new ErrorValue("swarf.zero-distance", "The distance can't be zero: nothing would be made.") : null;

    private static Operation Join() => Boolean("op.join", "Join", "squares-unite", "join",
        "Joins the tool to the target.", (a, b) => a.Add(b), "Add");

    private static Operation Cut() => Boolean("op.cut", "Cut", "squares-subtract", "cut",
        "Cuts the tool from the target.", (a, b) => a.Subtract(b), "Subtract");

    private static Operation Intersect() => Boolean("op.intersect", "Intersect", "squares-intersect", "intersection",
        "Keeps what the target and the tool share.", (a, b) => a.Common(b), "Common");

    // ----- Features

    private static Operation Fillet() => new()
    {
        Id = "op.fillet", DisplayName = "Fillet", Category = "Features", Icon = "squircle", NameStem = "fillet",
        Documentation = "Rounds edges of a solid.",
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "round", Documentation = "The solid whose edges are rounded." },
            new Parameter("edges", "Edges", ValueKind.Edges)
            {
                Documentation = "The edges to round: pick them in the view, or write a selector.",
            },
            Length("radius", "Radius", 1) with { Documentation = "The rounding's radius. Too large is an error that says the most that fits." },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("shape", carriesOn: "shape"),
        Evaluate = i => Results.From(Kerf.Modeling.Operations.Fillet(i.Part("shape"), i.Edges("edges").Edges, i.Number("radius"))),
        Export = e => $"Fillet({e["shape"]}, {e["edges"]}, {e["radius"]}).Value",
    };

    private static Operation Chamfer() => new()
    {
        Id = "op.chamfer", DisplayName = "Chamfer", Category = "Features", Icon = "diamond", NameStem = "chamfer",
        Documentation = "Bevels edges of a solid.",
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "bevel", Documentation = "The solid whose edges are bevelled." },
            new Parameter("edges", "Edges", ValueKind.Edges)
            {
                Documentation = "The edges to bevel: pick them in the view, or write a selector.",
            },
            Length("length", "Length", 1) with
            {
                Documentation = "How far the bevel cuts back along each face from the edge. Too long is an error that says the most that fits.",
            },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("shape", carriesOn: "shape"),
        Evaluate = i => Results.From(Kerf.Modeling.Operations.Chamfer(i.Part("shape"), i.Edges("edges").Edges, i.Number("length"))),
        Export = e => $"Chamfer({e["shape"]}, {e["edges"]}, {e["length"]}).Value",
    };

    /// <summary>
    /// A solid hollowed to a wall thickness, the chosen faces left open (an enclosure, a box with no lid): Kerf's Offset
    /// with openings. Inside keeps the outside as it is and makes the walls inwards; outside keeps the inside.
    /// </summary>
    private static Operation Shell() => new()
    {
        Id = "op.shell", DisplayName = "Shell", Category = "Features", Icon = "square-dashed", NameStem = "shell",
        Documentation = "Hollows a solid to a wall thickness, leaving the chosen faces open: an enclosure, a box with no lid. Inside keeps the " +
                        "outside's size; outside keeps the inside's.",
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "hollow", Documentation = "The solid to hollow." },
            new Parameter("openings", "Openings", ValueKind.Faces) { Documentation = "The faces left open: the shape's top by default." },
            Length("thickness", "Thickness", 2) with { Documentation = "How thick the walls are." },
            ChoiceOf("side", "Walls", [new("inside", "Inside"), new("outside", "Outside")], "inside") with { Documentation = "Which way the walls go from the shape's faces." },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("shape", carriesOn: "shape"),
        Evaluate = i => Results.From(Kerf.Modeling.Operations.Offset(i.Part("shape"), i.Choice("side") == "outside" ? i.Number("thickness") : -i.Number("thickness"),
            new Kerf.Modeling.Operations.OffsetOptions { Openings = [.. i.Faces("openings").Faces] })),
        Export = e => $"Offset({e["shape"]}, {((e.Literal("side") as ChoiceValue)?.Choice == "outside" ? e["thickness"] : Negated(e["thickness"]))}, " +
                      $"new OffsetOptions {{ Openings = [.. {e["openings"]}] }}).Value",
    };

    private static Operation Extrude() => new()
    {
        Id = "op.extrude", DisplayName = "Extrude", Category = "Features", Icon = "arrow-up-from-line", NameStem = "extrusion",
        Documentation = "Extrudes faces along their normals: a new solid, or joined to the target, cut from it or intersected with it. " +
                        "Cutting or intersecting goes into the material; a negative distance goes the other way.",
        Parameters =
        [
            new Parameter("faces", "Faces", ValueKind.Faces)
            {
                Documentation = "The faces to extrude: pick them in the view, or write a selector.",
            },
            SignedLength("distance", "Distance", 5) with
            {
                Documentation = "How far, along each face's normal; negative goes the other way. Cut and intersect go into the material.",
            },
            .. Combining("extrusion"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("faces", carriesOn: null).OrCarriesOn("target"),
        Evaluate = i => NotZero(i, "distance") ??
                        Combined(i, "extrusion", Kerf.Modeling.Operations.Extrude(i.Faces("faces").Faces, Into(i) ? -i.Number("distance") : i.Number("distance"))),
        Export = e => Combined(e, $"Extrude({e["faces"]}, {(Into(e) ? Negated(e["distance"]) : e["distance"])}).Value"),
    };

    // ----- Selectors (C14): Kerf.Modeling's selector language, kept as its own text, so they export as written


    private static Operation Edges() => Selector("select.edges", "Edges", "edges", SelectorOf.Edges, ValueKind.Edges);

    private static Operation Faces() => Selector("select.faces", "Faces", "faces", SelectorOf.Faces, ValueKind.Faces);

    private static Operation Selector(string id, string display, string stem, SelectorOf of, ValueKind output) => new()
    {
        Id = id, DisplayName = display, Category = "Selectors", Icon = "mouse-pointer-click", NameStem = stem,
        Documentation = $"Selects {display.ToLowerInvariant()} of a solid or a sketch, step by step: by geometry type, by the axis they are " +
                        "parallel to, by grouping along an axis or by a measure and taking one group. No steps selects them all.",
        Parameters =
        [
            Solid("shape", "Shape") with { AlsoAccepts = [ValueKind.Sketch], Documentation = "The solid or sketch to select from." },
            new Parameter("steps", "Steps", ValueKind.Text)
            {
                Default = new TextValue(""),
                Documentation = "Kerf's selector steps, as C# writes them.",
            },
            new Parameter("fingerprint", "Selected when made", ValueKind.Text)
            {
                Default = new TextValue(""),
                Documentation = "What it selected when it was made; a large difference later is a warning (C14).",
            },
        ],
        Output = output,
        Chain = Chain.Leads("shape", carriesOn: null),
        Evaluate = i => Select(i.Shape("shape"), i.Text("steps"), i.Text("fingerprint"), of),
        Export = e => e.Literal("steps") is TextValue steps
            ? SelectorSteps.Parse(steps.Text).CSharp(e["shape"], of)
            : throw new InvalidOperationException("A selector's steps must be written in the node."),
    };

    private static Value Select(ModelShape part, string text, string fingerprint, SelectorOf of)
    {
        var what = of == SelectorOf.Edges ? "edges" : "faces";
        SelectorSteps steps;
        try
        {
            steps = SelectorSteps.Parse(text);
        }
        catch (SelectorException e)
        {
            return Refused(e);
        }

        try
        {
            Value value;
            Fingerprint now;
            if (of == SelectorOf.Edges)
            {
                var edges = steps.Edges(part);
                (value, now) = (new EdgesValue(edges), Fingerprint.Of(edges));
            }
            else
            {
                var faces = steps.Faces(part);
                (value, now) = (new FacesValue(faces), Fingerprint.Of(faces));
            }

            if (now.Count == 0)
            {
                return new ErrorValue("swarf.selects-nothing", $"These {what} are none: the selector selects nothing.")
                {
                    Try = $"Check the steps against the solid as it is now (the shape above may have changed), or pick the {what} again in the view.",
                };
            }

            var warnings = new List<Notice>();
            if (steps.Numbers is { } numbers)
            {
                warnings.Add(new Notice(PickedByNumber, $"Picked by number ({what[..^1]} {string.Join(", ", numbers)}): after a change above, the numbers can mean other {what}.")
                {
                    Try = "A selector is safer: pick them in the view and choose one of the selectors offered.",
                });
            }

            if (Fingerprint.Parse(fingerprint) is { } then && then.Differences(now, what) is { } difference)
            {
                warnings.Add(new Notice(SelectionChanged, difference)
                {
                    Try = "Check the selection; if it's right, remember it, so the node warns only if it changes again.",
                });
            }

            return value with { Warnings = warnings };
        }
        catch (SelectorException e)
        {
            return Refused(e);
        }
    }

    /// <summary>The warning on a selection picked by number (C14).</summary>
    public const string PickedByNumber = "swarf.picked-by-number";

    /// <summary>The warning on a selection unlike what it selected when made (C14): the inspector offers to remember it.</summary>
    public const string SelectionChanged = "swarf.selection-changed";

    private static ErrorValue Refused(SelectorException e) => new("swarf.bad-selector", e.Message) { Try = e.Try, Detail = e.Detail };
}
