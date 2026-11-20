using System.Collections.Immutable;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Sketches, construction first (C20, roadmap step 10): shapes on the XY plane, outlines drawn a segment a node and
/// closed into a face, 2D Booleans, offsets and rounded corners, placing a sketch on a plane or a face, and extruding
/// or revolving it into a solid. Each evaluates with Kerf.Modeling and exports as the same call (C9).
/// </summary>
public static partial class BuiltIn
{

    /// <summary>Two points closer than this are the same point: a curve ending there is closed.</summary>
    public const double ClosedTolerance = 1e-6;

    private static IEnumerable<Operation> Sketches() =>
    [
        // Rectangle, Rounded rectangle, Circle, Polygon and Slot, and the outline's Line, Line to, Arc to, Radius arc to,
        // Tangent arc to and Close, went with release 0.2.0: a sketch draws them, and the palette's starters begin one
        // (docs/sketch-nodes.md, part 3).
        Text(), Helix(), Regions(),
        SketchBoolean("sketch.union", "Sketch union", "squares-unite", "joined", "Joins the tool sketch to the sketch.", (a, b) => a.Add(b), "Add"),
        SketchBoolean("sketch.cut", "Sketch cut", "squares-subtract", "cut", "Cuts the tool sketch from the sketch.", (a, b) => a.Subtract(b), "Subtract"),
        SketchBoolean("sketch.intersect", "Sketch intersection", "squares-intersect", "common", "Keeps what the two sketches share.", (a, b) => a.Common(b), "Common"),
        MoveSketch(), OffsetSketch(), RoundCorners(), PlaceOnPlane(), PlaceOnFace(), ExtrudeSketch(), Revolve(), Loft(), Sweep(),
        DrawnSketch(), .. Sketching.SketchNodes.Operations(),
    ];

    /// <summary>
    /// A sketch (C20; docs/sketch-nodes.md): points, lines, circles and arcs held by constraints and dimensions, each a
    /// node in its blocks, solved together by Kerf.Sketching. The evaluator runs it (its numbers, then the solve:
    /// Sketching.SketchNodes), so its own Evaluate is never called.
    /// </summary>
    private static Operation DrawnSketch() => new()
    {
        Id = Flow.Sketch, DisplayName = "Sketch", Category = "Sketches", Icon = "pen-line", NameStem = "sketch",
        Documentation = "A sketch of lines, circles and arcs, held in place by constraints and dimensions and solved by Kerf. Its " +
                        "dimensions are values like any other: a number, or a reference such as @inputs.width; its geometry and " +
                        "constraints are nodes too, drawn in the view. Its points, unless construction, stay in the sketch beside " +
                        "its faces, where a Hole node puts holes.",
        Parameters = [],
        Output = ValueKind.Sketch,
        Chain = Chain.None,
        Evaluate = _ => new ErrorValue("swarf.internal", "A sketch is run by the evaluator, with its numbers."),
        Export = _ => throw new InvalidOperationException("A sketch is written by the exporter, with its numbers."),
    };

    private static Parameter SketchInput(string name, string display) => new(name, display, ValueKind.Sketch);

    /// <summary>A length that may be negative or zero: an offset inwards, a plane's offset behind it.</summary>
    private static Parameter SignedLength(string name, string display, double @default) =>
        new(name, display, ValueKind.Number) { Dimension = Dimension.Length, Default = new NumberValue(@default, Dimension.Length) };

    /// <summary>
    /// Text as a sketch of its letters' faces (holes as holes), to extrude: onto a face to emboss, into it to engrave
    /// (C22's Join or Cut). Kerf's MakeText, in Liberation Sans unless another font is named; a font that isn't there is
    /// replaced by Liberation Sans with a warning, and a character the font lacks is an error naming it.
    /// </summary>
    private static Operation Text() => new()
    {
        Id = "sketch.text", DisplayName = "Text", Category = "Sketches", Icon = "pen-line", NameStem = "text",
        Documentation = "Text as a sketch of its letters, to extrude onto a face (emboss) or into it (engrave). The size is the font's em in " +
                        "millimetres. Liberation Sans, which Kerf ships, is the same everywhere; another font is used if it's installed.",
        Parameters =
        [
            new Parameter("text", "Text", ValueKind.Text)
            {
                Default = new TextValue("Swarf"),
                Documentation = "The words; a line feed starts a new line.",
            },
            Length("size", "Size", 10) with { Documentation = "The font's em, in millimetres: about the height of a capital and a bit." },
            new Parameter("font", "Font", ValueKind.Text) { Default = new TextValue("Liberation Sans"), Documentation = "A font's family name." },
            ChoiceOf("style", "Style", [new("regular", "Regular"), new("bold", "Bold"), new("italic", "Italic"), new("bold-italic", "Bold italic")], "regular") with
            {
                Documentation = "Regular, bold, italic, or bold and italic.",
            },
            ChoiceOf("across", "Across", [new("left", "Left"), new(Centre, "Centre"), new("right", "Right")], Centre) with
            {
                Documentation = "Where the origin is across the text.",
            },
            ChoiceOf("down", "Down", [new("bottom", "Bottom"), new(Centre, "Centre"), new("top", "Top")], Centre) with
            {
                Documentation = "Where the origin is up and down the text.",
            },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.None,
        Evaluate = i =>
        {
            var result = Kerf.Modeling.Operations.MakeText(i.Text("text"), i.Number("size"), i.Text("font"), fontStyle: StyleOf(i.Choice("style")),
                textAlign: (AlignOf(i.Choice("across")), AlignOf(i.Choice("down"))));
            if (!result.TryGetValue(out var sketch))
            {
                return ErrorValue.From(result);
            }

            // A font replaced by Liberation Sans: right, but not what was asked (loud, not wrong).
            return new SketchValue(sketch) { Warnings = Notice.Of(result.Diagnostics) };
        },
        Export = e => $"MakeText({e["text"]}, {e["size"]}, {e["font"]}, fontStyle: Kerf.Fonts.FontStyle.{StyleOf((e.Literal("style") as ChoiceValue)?.Choice ?? "regular")}, " +
                      $"textAlign: (Kerf.Fonts.TextAlign.{AlignOf((e.Literal("across") as ChoiceValue)?.Choice ?? Centre)}, " +
                      $"Kerf.Fonts.TextAlign.{AlignOf((e.Literal("down") as ChoiceValue)?.Choice ?? Centre)})).Value",
    };

    // Kerf spells it Center; the maker reads Centre, and the key is the maker's word.
    private const string Centre = "centre";

    private static Kerf.Fonts.FontStyle StyleOf(string key) => key switch
    {
        "regular" => Kerf.Fonts.FontStyle.Regular,
        "bold" => Kerf.Fonts.FontStyle.Bold,
        "italic" => Kerf.Fonts.FontStyle.Italic,
        "bold-italic" => Kerf.Fonts.FontStyle.BoldItalic,
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Not a style of type."),
    };

    private static Kerf.Fonts.TextAlign AlignOf(string key) => key switch
    {
        "left" => Kerf.Fonts.TextAlign.Left,
        "right" => Kerf.Fonts.TextAlign.Right,
        "bottom" => Kerf.Fonts.TextAlign.Bottom,
        "top" => Kerf.Fonts.TextAlign.Top,
        Centre => Kerf.Fonts.TextAlign.Center,
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Not an alignment."),
    };

    /// <summary>
    /// A sketch with no faces, only points (where holes go), makes nothing: said, rather than passed on as the empty
    /// solid Kerf's extrude gives for it without a word.
    /// </summary>
    private static ErrorValue? NoFaces(Sketch sketch, string doing) =>
        sketch.Faces().Count == 0
            ? new ErrorValue("swarf.no-faces", $"The sketch has no faces{(Holes.PointsOf(sketch).Count > 0 ? ", only points (where holes go)" : Paths.LooseOf(sketch).Count > 0 ? ", only open curves (a path, to sweep along)" : "")}, so there's nothing to {doing}.")
            : null;

    /// <summary>
    /// A sketch with points (where holes go) given to what works on faces alone: Kerf's sketch Booleans and rounded corners
    /// refuse one, in words that don't say why, so this says why and what to do.
    /// </summary>
    private static ErrorValue? HasPoints(Sketch sketch, string which, string operation) =>
        Paths.LooseOf(sketch).Count > 0
            ? new ErrorValue("swarf.sketch-open-curves", $"The {which} has open curves (lines or arcs that enclose nothing), which {operation} can't " +
                                                         "take. Make them construction, or close the outline they're part of.")
        : Holes.PointsOf(sketch).Count > 0
            ? new ErrorValue("swarf.sketch-points", $"The {which} has points (where holes go), which {operation} can't take. Make them construction " +
                                                    "(point p (x, y) construction), or draw them in a sketch of their own.")
            : null;

    private static Value From(Result<Sketch> result) =>
        result.TryGetValue(out var sketch) ? new SketchValue(sketch) { Warnings = Notice.Of(result.Diagnostics) } : ErrorValue.From(result);

    private static Operation Regions() => new()
    {
        Id = "sketch.regions", DisplayName = "Regions", Category = "Curves", Icon = "layout-grid", NameStem = "regions",
        Documentation = "Makes a face of every region some curves enclose, as Fusion's profiles do: curves open or closed, crossing or " +
                        "dividing one another, sketches' edges, or a list of them. Curves that enclose nothing are left out, with a " +
                        "warning. Choose regions with a face selector (pick them in the view) and extrude just those.",
        Parameters =
        [
            new Parameter("curves", "Curves", ValueKind.List)
            {
                Documentation = "Curves, sketches, or a list of them: every region they enclose becomes a face.",
                AlsoAccepts = [ValueKind.Curve, ValueKind.Sketch],
            },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.Leads("curves", carriesOn: null),
        Evaluate = i =>
        {
            var curves = new List<IShape>();
            if (CurvesOf(i["curves"], curves) is { } problem)
            {
                return problem;
            }

            var result = Kerf.Modeling.Operations.MakeRegions(curves);
            if (!result.TryGetValue(out var sketch))
            {
                return ErrorValue.From(result);
            }

            // Curves that enclose nothing are left out: right, but worth a look (loud, not wrong).
            var warnings = Notice.Of(result.Diagnostics);
            return new SketchValue(sketch) { Warnings = warnings };
        },
        // The input is a curve, a sketch or a list of them, which C# can only tell apart when it runs: one switch,
        // as plain as it can be, that gives Kerf the same curves.
        Export = e => $"MakeRegions(((object){e["curves"]}) switch {{ ImmutableList<Curve> o => o.Cast<IShape>(), Sketch s => s.Edges().Cast<IShape>(), " +
                      "System.Collections.IEnumerable l => l.Cast<object>().SelectMany(item => item switch { ImmutableList<Curve> o => o.Cast<IShape>(), " +
                      "Sketch s => s.Edges().Cast<IShape>(), _ => throw new ArgumentException(\"Regions takes curves and sketches.\") }), " +
                      "_ => throw new ArgumentException(\"Regions takes curves and sketches.\") }).Value",
    };

    /// <summary>The curves in a curve (its segments), a sketch (its edges) or a list of them; an error for anything
    /// else, naming it.</summary>
    private static ErrorValue? CurvesOf(Value value, List<IShape> into)
    {
        switch (value)
        {
            case CurveValue o:
                into.AddRange(o.Segments);
                return null;
            case SketchValue s:
                into.AddRange(s.Sketch.Edges().Select(edge => (IShape)edge));
                return null;
            case ListValue l:
                foreach (var item in l.Items)
                {
                    if (CurvesOf(item, into) is { } problem)
                    {
                        return problem;
                    }
                }

                return null;
            default:
                return new ErrorValue("swarf.not-curves", $"Regions takes curves and sketches, not {value.Summary}.");
        }
    }

    // ----- Working on sketches

    private static Operation SketchBoolean(string id, string display, string icon, string stem, string documentation,
                                           Func<Sketch, Sketch, Result<Sketch>> apply, string method) => new()
    {
        Id = id, DisplayName = display, Category = "Sketches", Icon = icon, NameStem = stem, Documentation = documentation,
        Parameters =
        [
            SketchInput("sketch", "Sketch") with { Documentation = method switch
            {
                "Add" => "The sketch the tool is joined to.",
                "Subtract" => "The sketch the tool is cut from.",
                _ => "One of the two sketches; what they share is kept.",
            } },
            SketchInput("tool", "Tool") with { Documentation = method switch
            {
                "Add" => "The sketch joined to the first.",
                "Subtract" => "The sketch cut from the first.",
                _ => "The other sketch.",
            } },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.Leads("tool", carriesOn: "sketch"),
        Evaluate = i =>
        {
            if ((HasPoints(i.Sketch("sketch"), "sketch", display) ?? HasPoints(i.Sketch("tool"), "tool sketch", display)) is { } points)
            {
                return points;
            }

            // As for solids: a cut that removed nothing, or an intersection with nothing in common, is worth a look.
            var result = From(apply(i.Sketch("sketch"), i.Sketch("tool")));
            static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b));
            var warning = (id, result) switch
            {
                ("sketch.cut", SketchValue k) when Same(k.Sketch.Area, i.Sketch("sketch").Area) =>
                    new Notice("swarf.cut-nothing", "The tool doesn't touch the sketch: nothing was cut.") { Try = "Is the tool the right node, in the right place?" },
                ("sketch.intersect", SketchValue k) when Same(k.Sketch.Area, 0) =>
                    new Notice("swarf.intersect-empty", "The sketch and the tool have nothing in common: the result is empty.") { Try = "Is the tool the right node, in the right place?" },
                _ => null,
            };
            return warning is null ? result : result with { Warnings = [.. result.Warnings, warning] };
        },
        Export = e => $"{e["sketch"]}.{method}({e["tool"]}).Value",
    };

    private static Operation MoveSketch() => new()
    {
        Id = "sketch.move", DisplayName = "Move sketch", Category = "Sketches", Icon = "move", NameStem = "moved",
        Documentation = "Moves a sketch by a vector: to put a shape, which is drawn centred on the origin, where it belongs.",
        Parameters =
        [
            SketchInput("sketch", "Sketch") with { Documentation = "The sketch to move." },
            new Parameter("by", "By", ValueKind.Vector) { Documentation = "How far along X, Y and Z.", Default = new VectorValue(10, 0, 0) },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.Leads("sketch", carriesOn: "sketch"),
        Evaluate = i => new SketchValue(new Location(i.Vector("by").ToVector()) * i.Sketch("sketch")),
        Export = e => $"new Location({e["by"]}) * {e["sketch"]}",
    };

    private static Operation OffsetSketch() => new()
    {
        Id = "sketch.offset", DisplayName = "Offset sketch", Category = "Sketches", Icon = "square-dashed", NameStem = "offset",
        Documentation = "Grows a sketch outwards by a distance, rounding its outside corners; a negative distance shrinks it.",
        Parameters =
        [
            SketchInput("sketch", "Sketch") with { Documentation = "The sketch to grow or shrink." },
            SignedLength("distance", "Distance", 2) with { Documentation = "How far outwards; negative shrinks it." },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.Leads("sketch", carriesOn: "sketch"),
        Evaluate = i => From(Kerf.Modeling.Operations.Offset(i.Sketch("sketch"), i.Number("distance"))),
        Export = e => $"Offset({e["sketch"]}, {e["distance"]}).Value",
    };

    private static Operation RoundCorners() => new()
    {
        Id = "sketch.round-corners", DisplayName = "Round corners", Category = "Sketches", Icon = "square-round-corner", NameStem = "rounded",
        Documentation = "Rounds every corner of a sketch to a radius.",
        Parameters =
        [
            SketchInput("sketch", "Sketch") with { Documentation = "The sketch whose corners are rounded." },
            Length("radius", "Radius", 2) with { Documentation = "The radius of each rounded corner." },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.Leads("sketch", carriesOn: "sketch"),
        Evaluate = i =>
        {
            var sketch = i.Sketch("sketch");
            if (HasPoints(sketch, "sketch", "Round corners") is { } points)
            {
                return points;
            }

            var result = Kerf.Modeling.Operations.Fillet(sketch, sketch.Vertices(), i.Number("radius"));
            if (!result.TryGetValue(out var shape))
            {
                return ErrorValue.From(result);
            }

            // Kerf gives a sketch's fillet as a Sketch; anything else would be wrong to show as one.
            return shape is Sketch s ? new SketchValue(s) : new ErrorValue("swarf.not-a-sketch", $"Rounding the corners gave a {shape.GetType().Name}, not a sketch.");
        },
        Export = e => $"(Sketch)Fillet({e["sketch"]}, {e["sketch"]}.Vertices(), {e["radius"]}).Value",
    };

    private static Operation PlaceOnPlane() => new()
    {
        Id = "sketch.place", DisplayName = "Place on a plane", Category = "Sketches", Icon = "layers", NameStem = "placed",
        Documentation = "Moves a sketch drawn in XY onto the XY, XZ or YZ plane, offset along the plane's normal " +
                        "(XY's is +Z, XZ's is −Y, YZ's is +X).",
        Parameters =
        [
            SketchInput("sketch", "Sketch") with { Documentation = "The sketch, drawn in XY about the origin." },
            ChoiceOf("plane", "Plane", Planes, "xy") with { Documentation = "The plane to put it on, through the origin." },
            SignedLength("offset", "Offset", 0) with { Documentation = "Moves it along the plane's normal." },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.Leads("sketch", carriesOn: "sketch"),
        Evaluate = i =>
        {
            var plane = PlaneNamed(i.Choice("plane"));
            return new SketchValue(new Location(plane.Offset(i.Number("offset"))) * i.Sketch("sketch"));
        },
        Export = e => $"new Location(Plane.{KerfName(e["plane"])}.Offset({e["offset"]})) * {e["sketch"]}",
    };

    private static Operation PlaceOnFace() => new()
    {
        Id = "sketch.on-face", DisplayName = "Place on a face", Category = "Sketches", Icon = "scan-line", NameStem = "placed",
        Documentation = "Moves a sketch drawn in XY onto a flat face of a solid, its origin at the face's centre; extrude it to add to the " +
                        "solid, or cut it in.",
        Parameters =
        [
            SketchInput("sketch", "Sketch") with { Documentation = "The sketch, drawn in XY about the origin." },
            new Parameter("face", "Face", ValueKind.Faces) { Documentation = "The flat face to put it on: pick it in the view." },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.Leads("sketch", carriesOn: "sketch"),
        Evaluate = i =>
        {
            var faces = i.Faces("face").Faces;
            if (faces.Count != 1)
            {
                return new ErrorValue("swarf.one-face", $"A sketch goes on one face; the selector gives {(faces.Count == 0 ? "none" : faces.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))}.");
            }

            return new SketchValue(new Location(new Plane(faces[0])) * i.Sketch("sketch"));
        },
        Export = e => $"new Location(new Plane({e["face"]}[0])) * {e["sketch"]}",
    };

    // ----- Into solids

    private static Operation ExtrudeSketch() => new()
    {
        Id = "op.extrude-sketch", DisplayName = "Extrude sketch", Category = "Features", Icon = "arrow-up-from-line", NameStem = "extrusion",
        Documentation = "Extrudes a sketch along its plane's normal: a new solid, or joined to the target, cut from it or intersected with it. " +
                        "Both ways, it goes the distance each way. Cutting or intersecting goes against the normal, into the face the sketch " +
                        "is on; a negative distance goes the other way.",
        Parameters =
        [
            SketchInput("sketch", "Sketch") with
            {
                Documentation = "The sketch to extrude, placed where the solid should start (on a plane or a face).",
            },
            SignedLength("distance", "Distance", 10) with { Documentation = "How far, along the sketch's normal; negative goes the other way." },
            new Parameter("both", "Both ways", ValueKind.Boolean)
            {
                Documentation = "The distance each way from the sketch, so the solid is twice as long.",
                Default = new BooleanValue(false),
            },
            .. Combining("extrusion"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("sketch", carriesOn: null).OrCarriesOn("target"),
        Evaluate = i =>
        {
            var both = ((BooleanValue)i["both"]).Boolean;
            var distance = Into(i) && !both ? -i.Number("distance") : i.Number("distance");
            return NotZero(i, "distance") ?? NoFaces(i.Sketch("sketch"), "extrude") ?? Combined(i, "extrusion", Kerf.Modeling.Operations.Extrude(i.Sketch("sketch"), distance,
                new Kerf.Modeling.Operations.ExtrudeOptions { Both = both }));
        },
        Export = e =>
        {
            var distance = Into(e) && (e.Literal("both") as BooleanValue)?.Boolean != true ? Negated(e["distance"]) : e["distance"];
            return Combined(e, $"Extrude({e["sketch"]}, {distance}, new ExtrudeOptions {{ Both = {e["both"]} }}).Value");
        },
    };

    /// <summary>
    /// A solid through sketches placed one above another (a funnel, a transition from square to round): Kerf's Loft.
    /// Smooth by default; ruled joins neighbouring sections with straight sides.
    /// </summary>
    private static Operation Loft() => new()
    {
        Id = "op.loft", DisplayName = "Loft", Category = "Features", Icon = "layers", NameStem = "loft",
        Documentation = "A solid through a list of sketches, in order, each placed where it belongs (sketch.place with an offset): a funnel, a " +
                        "square becoming round. Smooth through them, or ruled: straight between neighbours. Every section must have the same " +
                        "number of holes.",
        Parameters =
        [
            new Parameter("sections", "Sections", ValueKind.List) { Documentation = "The sketches to loft through, in order." },
            new Parameter("ruled", "Ruled", ValueKind.Boolean)
            {
                Default = new BooleanValue(false),
                Documentation = "Straight sides between neighbouring sections.",
            },
            .. Combining("loft"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("sections", carriesOn: null).OrCarriesOn("target"),
        Evaluate = i =>
        {
            var items = ((ListValue)i["sections"]).Items;
            if (items.Count < 2)
            {
                return new ErrorValue("swarf.loft", $"A loft needs at least two sections; the list has {items.Count}.");
            }

            var sections = new List<Kerf.Topology.Shape>();
            for (var n = 0; n < items.Count; n++)
            {
                if (items[n] is not SketchValue sketch)
                {
                    return new ErrorValue("swarf.wrong-argument", $"Sections must all be sketches; item {n} is {items[n].Summary}.");
                }

                if (NoFaces(sketch.Sketch, $"loft through (section {n})") is { } faceless)
                {
                    return faceless;
                }

                sections.Add(sketch.Sketch.Shape);
            }

            try
            {
                return Combined(i, "loft", Kerf.Modeling.Operations.Loft(sections, ((BooleanValue)i["ruled"]).Boolean));
            }
            catch (ArgumentException e)
            {
                // Sections with different numbers of holes, which a maker's sketches can easily have, and which Kerf
                // 0.8.0 refuses with an exception and no code: said in Swarf's words, Kerf's kept as the detail (D17).
                return new ErrorValue("swarf.loft", "The sections can't be lofted.")
                {
                    Try = "Give every section the same number of edges and holes, each on a plane of its own, in order along the loft.",
                    Detail = e.Message,
                };
            }
        },
        Export = e => Combined(e, $"Loft({e["sections"]}.Cast<Sketch>().Select(s => (Shape)s.Shape), {e["ruled"]}).Value"),
    };

    private static Operation Revolve() => new()
    {
        Id = "op.revolve", DisplayName = "Revolve", Category = "Features", Icon = "orbit", NameStem = "revolution",
        Documentation = "Turns a sketch about an axis through the origin: a new solid, or joined to the target, cut from it or " +
                        "intersected with it. Place the sketch on a plane containing the axis, to one side of it.",
        Parameters =
        [
            SketchInput("sketch", "Sketch") with
            {
                Documentation = "The sketch to turn, on a plane containing the axis and to one side of it.",
            },
            ChoiceOf("axis", "Axis", Axes, "z") with { Documentation = "The axis it turns about, through the origin." },
            new Parameter("angle", "Angle", ValueKind.Number)
            { Documentation = "How far round: 360° makes a whole turn.",
                Dimension = Dimension.Angle, Default = new NumberValue(360, Dimension.Angle), Minimum = 0, MinimumExclusive = true, Maximum = 360,
            },
            .. Combining("revolution"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("sketch", carriesOn: null).OrCarriesOn("target"),
        Evaluate = i => NoFaces(i.Sketch("sketch"), "revolve") ?? Combined(i, "revolution", Kerf.Modeling.Operations.Revolve(i.Sketch("sketch"), AxisOf(i.Choice("axis")), i.Number("angle"))),
        Export = e => Combined(e, $"Revolve({e["sketch"]}, Axis.{KerfName(e["axis"])}, {e["angle"]}).Value"),
    };
}
