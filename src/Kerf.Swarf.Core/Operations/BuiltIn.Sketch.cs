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
    // A property, not a field: fields in another part of a partial class may be set after All, which uses this.
    private static string[] Planes => ["XY", "XZ", "YZ"];

    /// <summary>Two points closer than this are the same point: an outline ending there is already closed.</summary>
    public const double ClosedTolerance = 1e-6;

    private static IEnumerable<Operation> Sketches() =>
    [
        Rectangle(), RoundedRectangle(), Circle(), Polygon(), Slot(), Text(),
        Line(), Helix(), LineTo(), ArcTo(), TangentArcTo(), RadiusArcTo(), Close(), Regions(),
        SketchBoolean("sketch.union", "Sketch union", "squares-unite", "joined", "Joins the tool sketch to the sketch.", (a, b) => a.Add(b), "Add"),
        SketchBoolean("sketch.cut", "Sketch cut", "squares-subtract", "cut", "Cuts the tool sketch from the sketch.", (a, b) => a.Subtract(b), "Subtract"),
        SketchBoolean("sketch.intersect", "Sketch intersection", "squares-intersect", "common", "Keeps what the two sketches share.", (a, b) => a.Common(b), "Common"),
        MoveSketch(), OffsetSketch(), RoundCorners(), PlaceOnPlane(), PlaceOnFace(), ExtrudeSketch(), Revolve(), Loft(), Sweep(),
        ConstrainedSketch(),
    ];

    /// <summary>
    /// A constrained sketch (C20, docs/constrained-sketches.md): points, lines, circles and arcs with constraints and
    /// dimensions, solved by Kerf.Sketching. The evaluator runs it (its dimension nodes, then the solve:
    /// Sketching.ConstrainedSketches), so its own Evaluate is never called.
    /// </summary>
    private static Operation ConstrainedSketch() => new()
    {
        Id = Flow.ConstrainedSketch, DisplayName = "Constrained sketch", Category = "Sketches", Icon = "pen-line", NameStem = "sketch",
        Documentation = "A sketch of lines, circles and arcs, held in place by constraints and dimensions and solved by Kerf. Its " +
                        "dimension nodes, in its block, are values like any other: a number, or a reference such as @inputs.width. Its points, " +
                        "unless construction, stay in the sketch beside its faces, where a Hole node puts holes.",
        Parameters =
        [
            new Parameter("drawing", "Drawing", ValueKind.Text)
            {
                Default = new TextValue(Sketching.Drawing.Rectangle),
                Documentation = "The entities, constraints and dimensions, one a line: line bottom (0, 0) (40, 0); coincident bottom.end " +
                                "right.start; horizontal bottom; length bottom = width (a dimension node) or = 40 mm. A dimension's " +
                                "label placed by hand in sketch mode is kept as label (dx, dy) before its value.",
            },
        ],
        Output = ValueKind.Sketch,
        Evaluate = _ => new ErrorValue("swarf.internal", "A constrained sketch is run by the evaluator, with its dimension nodes."),
        Export = _ => throw new InvalidOperationException("A constrained sketch is written by the exporter, with its dimension nodes."),
    };

    private static Parameter SketchInput(string name, string display, bool above) => new(name, display, ValueKind.Sketch) { TakesAbove = above };

    private static Parameter OutlineInput() =>
        new("outline", "Outline", ValueKind.Outline) { TakesAbove = true, Documentation = "The outline to carry on: the node above, unless another is chosen." };

    private static Parameter Point(string name, string display, double x, double y) =>
        new(name, display, ValueKind.Vector) { Default = new VectorValue(x, y, 0), Documentation = "A point, in millimetres." };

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
            ChoiceOf("style", "Style", ["Regular", "Bold", "Italic", "Bold italic"], "Regular") with
            {
                Documentation = "Regular, bold, italic, or bold and italic.",
            },
            ChoiceOf("across", "Across", ["Left", "Center", "Right"], "Center") with { Documentation = "Where the origin is across the text." },
            ChoiceOf("down", "Down", ["Bottom", "Center", "Top"], "Center") with { Documentation = "Where the origin is up and down the text." },
        ],
        Output = ValueKind.Sketch,
        Evaluate = i =>
        {
            var result = Kerf.Modeling.Operations.MakeText(i.Text("text"), i.Number("size"), i.Text("font"), fontStyle: StyleOf(i.Choice("style")),
                textAlign: (AlignOf(i.Choice("across")), AlignOf(i.Choice("down"))));
            if (!result.TryGetValue(out var sketch))
            {
                return ErrorValue.From(result.Error!);
            }

            // A font replaced by Liberation Sans: right, but not what was asked (loud, not wrong).
            return new SketchValue(sketch) { Warnings = [.. result.Diagnostics.Where(d => d.Severity == Severity.Warning).Select(d => d.Message)] };
        },
        Export = e => $"MakeText({e["text"]}, {e["size"]}, {e["font"]}, fontStyle: Kerf.Fonts.FontStyle.{StyleOf((e.Literal("style") as ChoiceValue)?.Choice ?? "Regular")}, " +
                      $"textAlign: (Kerf.Fonts.TextAlign.{AlignOf((e.Literal("across") as ChoiceValue)?.Choice ?? "Center")}, " +
                      $"Kerf.Fonts.TextAlign.{AlignOf((e.Literal("down") as ChoiceValue)?.Choice ?? "Center")})).Value",
    };

    private static Kerf.Fonts.FontStyle StyleOf(string style) => style switch
    {
        "Bold" => Kerf.Fonts.FontStyle.Bold,
        "Italic" => Kerf.Fonts.FontStyle.Italic,
        "Bold italic" => Kerf.Fonts.FontStyle.BoldItalic,
        _ => Kerf.Fonts.FontStyle.Regular,
    };

    private static Kerf.Fonts.TextAlign AlignOf(string align) => align switch
    {
        "Left" => Kerf.Fonts.TextAlign.Left,
        "Right" => Kerf.Fonts.TextAlign.Right,
        "Bottom" => Kerf.Fonts.TextAlign.Bottom,
        "Top" => Kerf.Fonts.TextAlign.Top,
        _ => Kerf.Fonts.TextAlign.Center,
    };

    /// <summary>
    /// A sketch with no faces, only points (where holes go), makes nothing: said, rather than passed on as the empty
    /// solid Kerf's extrude gives for it without a word.
    /// </summary>
    private static ErrorValue? NoFaces(Sketch sketch, string doing) =>
        sketch.Faces().Count == 0
            ? new ErrorValue("swarf.no-faces", $"The sketch has no faces{(Holes.PointsOf(sketch).Count > 0 ? ", only points (where holes go)" : "")}, so there's nothing to {doing}.")
            : null;

    /// <summary>
    /// A sketch with points (where holes go) given to what works on faces alone: Kerf's sketch Booleans and rounded corners
    /// refuse one, in words that don't say why, so this says why and what to do.
    /// </summary>
    private static ErrorValue? HasPoints(Sketch sketch, string which, string operation) =>
        Holes.PointsOf(sketch).Count > 0
            ? new ErrorValue("swarf.sketch-points", $"The {which} has points (where holes go), which {operation} can't take. Make them construction " +
                                                    "(point p (x, y) construction), or draw them in a sketch of their own.")
            : null;

    private static Value From(Result<Sketch> result) =>
        result.TryGetValue(out var sketch) ? new SketchValue(sketch) : ErrorValue.From(result.Error!);

    // ----- Shapes, centred on the origin in the XY plane, as Kerf's are

    private static Operation Rectangle() => new()
    {
        Id = "sketch.rectangle", DisplayName = "Rectangle", Category = "Sketches", Icon = "rectangle-horizontal", NameStem = "rectangle",
        Documentation = "A rectangle in the XY plane, centred on the origin.",
        Parameters =
        [
            Length("width", "Width", 20) with { Documentation = "The size along X." },
            Length("height", "Height", 10) with { Documentation = "The size along Y." },
        ],
        Output = ValueKind.Sketch,
        Evaluate = i => new SketchValue(new Rectangle(i.Number("width"), i.Number("height"))),
        Export = e => $"new Rectangle({e["width"]}, {e["height"]})",
    };

    private static Operation RoundedRectangle() => new()
    {
        Id = "sketch.rounded-rectangle", DisplayName = "Rounded rectangle", Category = "Sketches", Icon = "square-round-corner", NameStem = "rectangle",
        Documentation = "A rectangle with rounded corners in the XY plane, centred on the origin.",
        Parameters =
        [
            Length("width", "Width", 20) with { Documentation = "The size along X." },
            Length("height", "Height", 10) with { Documentation = "The size along Y." },
            Length("radius", "Radius", 2) with { Documentation = "The corners' radius." },
        ],
        Output = ValueKind.Sketch,
        Evaluate = i => new SketchValue(new RectangleRounded(i.Number("width"), i.Number("height"), i.Number("radius"))),
        Export = e => $"new RectangleRounded({e["width"]}, {e["height"]}, {e["radius"]})",
    };

    private static Operation Circle() => new()
    {
        Id = "sketch.circle", DisplayName = "Circle", Category = "Sketches", Icon = "circle", NameStem = "circle",
        Documentation = "A circle in the XY plane, centred on the origin.",
        Parameters = [Length("radius", "Radius", 5) with { Documentation = "The circle's radius." }],
        Output = ValueKind.Sketch,
        Evaluate = i => new SketchValue(new Circle(i.Number("radius"))),
        Export = e => $"new Circle({e["radius"]})",
    };

    private static Operation Slot() => new()
    {
        Id = "sketch.slot", DisplayName = "Slot", Category = "Sketches", Icon = "rectangle-horizontal", NameStem = "slot",
        Documentation = "A slot along X, centred on the origin: two half circles of the slot's width, their centres a distance apart " +
                        "(a circle when that is zero). A link's outline, or a slot to cut.",
        Parameters =
        [
            new Parameter("centres", "Between centres", ValueKind.Number)
            {
                Dimension = Dimension.Length, Default = new NumberValue(20, Dimension.Length), Minimum = 0,
                Documentation = "The distance between the centres of the two round ends.",
            },
            Length("width", "Width", 8) with { Documentation = "The slot's width: the diameter of its round ends." },
        ],
        Output = ValueKind.Sketch,
        Evaluate = i => new SketchValue(new SlotCenterToCenter(i.Number("centres"), i.Number("width"))),
        Export = e => $"new SlotCenterToCenter({e["centres"]}, {e["width"]})",
    };

    private static Operation Polygon() => new()
    {
        Id = "sketch.polygon", DisplayName = "Polygon", Category = "Sketches", Icon = "hexagon", NameStem = "polygon",
        Documentation = "A regular polygon in the XY plane, centred on the origin, its corners on a circle of the radius.",
        Parameters =
        [
            Length("radius", "Radius", 10) with { Documentation = "The radius of the circle its corners lie on." },
            new Parameter("sides", "Sides", ValueKind.Number)
            {
                Documentation = "How many sides: a whole number, 3 or more.",
                Dimension = Dimension.None,
                Default = new NumberValue(6, Dimension.None),
                Minimum = 3,
            },
        ],
        Output = ValueKind.Sketch,
        Evaluate = i =>
        {
            // A polygon has a whole number of sides: rounding 5.5 quietly would be wrong (it must be loud).
            var sides = i.Number("sides");
            return sides != Math.Floor(sides) || sides > 1000
                ? new ErrorValue("swarf.sides", $"A polygon needs a whole number of sides, up to 1,000; it has {NumberValue.Format(sides)}.")
                : new SketchValue(new RegularPolygon(i.Number("radius"), (int)sides));
        },
        Export = e => $"new RegularPolygon({e["radius"]}, (int){e["sides"]})",
    };

    // ----- Outlines: a segment a node, each starting where the last ended

    private static Operation Line() => new()
    {
        Id = "outline.line", DisplayName = "Line", Category = "Outlines", Icon = "pen-line", NameStem = "outline",
        Documentation = "Starts an outline with a line from one point to another. Nodes after it add segments; Close makes it a sketch.",
        Parameters = [Point("from", "From", 0, 0), Point("to", "To", 20, 0)],
        Output = ValueKind.Outline,
        Evaluate = i => new OutlineValue(ImmutableList.Create<Curve>(new Line(i.Vector("from").ToVector().ToPoint(), i.Vector("to").ToVector().ToPoint()))),
        Export = e => $"ImmutableList.Create<Curve>(new Line({e["from"]}.ToPoint(), {e["to"]}.ToPoint()))",
    };

    private static Operation LineTo() => new()
    {
        Id = "outline.line-to", DisplayName = "Line to", Category = "Outlines", Icon = "move-right", NameStem = "outline",
        Documentation = "Adds a line from where the outline ends to a point.",
        Parameters = [OutlineInput(), Point("to", "To", 20, 10)],
        Output = ValueKind.Outline,
        Evaluate = i =>
        {
            var o = i.Outline("outline");
            return new OutlineValue(o.Segments.Add(new Line(o.End, i.Vector("to").ToVector().ToPoint())));
        },
        Export = e => $"{e["outline"]}.Add(new Line({e["outline"]}[^1].PositionAt(1), {e["to"]}.ToPoint()))",
    };

    private static Operation ArcTo() => new()
    {
        Id = "outline.arc-to", DisplayName = "Arc to", Category = "Outlines", Icon = "spline", NameStem = "outline",
        Documentation = "Adds an arc from where the outline ends, through one point, to another.",
        Parameters = [OutlineInput(), Point("through", "Through", 25, 5), Point("to", "To", 20, 10)],
        Output = ValueKind.Outline,
        Evaluate = i =>
        {
            var o = i.Outline("outline");
            return new OutlineValue(o.Segments.Add(new ThreePointArc(o.End, i.Vector("through").ToVector().ToPoint(), i.Vector("to").ToVector().ToPoint())));
        },
        Export = e => $"{e["outline"]}.Add(new ThreePointArc({e["outline"]}[^1].PositionAt(1), {e["through"]}.ToPoint(), {e["to"]}.ToPoint()))",
    };

    private static Operation TangentArcTo() => new()
    {
        Id = "outline.tangent-arc-to", DisplayName = "Tangent arc to", Category = "Outlines", Icon = "corner-up-right", NameStem = "outline",
        Documentation = "Adds an arc from where the outline ends to a point, carrying on in the direction it ends in, with no corner.",
        Parameters = [OutlineInput(), Point("to", "To", 20, 10)],
        Output = ValueKind.Outline,
        Evaluate = i =>
        {
            var o = i.Outline("outline");
            return new OutlineValue(o.Segments.Add(new TangentArc(o.End, i.Vector("to").ToVector().ToPoint(), o.Tangent)));
        },
        Export = e => $"{e["outline"]}.Add(new TangentArc({e["outline"]}[^1].PositionAt(1), {e["to"]}.ToPoint(), {e["outline"]}[^1].TangentAt(1)))",
    };

    private static Operation RadiusArcTo() => new()
    {
        Id = "outline.radius-arc-to", DisplayName = "Radius arc to", Category = "Outlines", Icon = "radius", NameStem = "outline",
        Documentation = "Adds an arc of a radius from where the outline ends to a point: the shorter of the two such arcs. " +
                        "A radius less than half the distance can't join them, and says so.",
        Parameters =
        [
            OutlineInput(),
            Point("to", "To", 20, 10),
            Length("radius", "Radius", 10) with
            {
                Documentation = "The arc's radius: at least half the distance to the point, or no arc can join them.",
            },
        ],
        Output = ValueKind.Outline,
        Evaluate = i =>
        {
            var o = i.Outline("outline");
            return new OutlineValue(o.Segments.Add(new RadiusArc(o.End, i.Vector("to").ToVector().ToPoint(), i.Number("radius"))));
        },
        Export = e => $"{e["outline"]}.Add(new RadiusArc({e["outline"]}[^1].PositionAt(1), {e["to"]}.ToPoint(), {e["radius"]}))",
    };

    private static Operation Close() => new()
    {
        Id = "outline.close", DisplayName = "Close", Category = "Outlines", Icon = "lasso", NameStem = "sketch",
        Documentation = "Makes an outline a sketch: a line back to its start if it doesn't end there, then the face inside it. " +
                        "An outline that crosses itself, has a tail or isn't flat can't be one face, and says so; Regions makes faces of " +
                        "any curves.",
        Parameters = [OutlineInput()],
        Output = ValueKind.Sketch,
        Evaluate = i =>
        {
            var segments = i.Outline("outline").Segments;
            var (end, start) = (segments[^1].PositionAt(1), segments[0].PositionAt(0));
            var closed = end.IsEqual(start, ClosedTolerance) ? segments : segments.Add(new Line(end, start));
            // Since Kerf 0.7.0, MakeFace refuses segments it would leave out of the face (a tail, a line across) with
            // modeling.curves-left-out, rather than dropping them (Swarf's request 8); the evaluator makes that the node's
            // error.
            try
            {
                return new SketchValue(MakeFace(closed));
            }
            catch (ArgumentException e)
            {
                // Kerf's message ("Face can only be created with closed wires") is about wires; say it as a maker would.
                return new ErrorValue("swarf.not-a-face", $"The outline doesn't make a face: its segments don't join into one closed loop ({e.Message}).");
            }
        },
        Export = e =>
        {
            var o = e["outline"];
            return $"MakeFace({o}[^1].PositionAt(1).IsEqual({o}[0].PositionAt(0), {Results.CSharp(ClosedTolerance)}) ? {o} : {o}.Add(new Line({o}[^1].PositionAt(1), {o}[0].PositionAt(0))))";
        },
    };

    private static Sketch MakeFace(IEnumerable<Curve> segments) => Kerf.Modeling.Operations.MakeFace(segments);

    private static Operation Regions() => new()
    {
        Id = "sketch.regions", DisplayName = "Regions", Category = "Outlines", Icon = "layout-grid", NameStem = "regions",
        Documentation = "Makes a face of every region some curves enclose, as Fusion's profiles do: outlines open or closed, crossing or " +
                        "dividing one another, sketches' edges, or a list of them. Curves that enclose nothing are left out, with a " +
                        "warning. Choose regions with a face selector (pick them in the view) and extrude just those.",
        Parameters =
        [
            new Parameter("curves", "Curves", ValueKind.List)
            {
                Documentation = "Outlines, sketches, or a list of them: every region they enclose becomes a face.",
                TakesAbove = true,
                AlsoAccepts = [ValueKind.Outline, ValueKind.Sketch],
            },
        ],
        Output = ValueKind.Sketch,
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
                return ErrorValue.From(result.Error!);
            }

            // Curves that enclose nothing are left out: right, but worth a look (loud, not wrong).
            var warnings = result.Diagnostics.Where(d => d.Severity == Severity.Warning).Select(d => d.Message).ToList();
            return new SketchValue(sketch) { Warnings = warnings };
        },
        // The input is an outline, a sketch or a list of them, which C# can only tell apart when it runs: one switch,
        // as plain as it can be, that gives Kerf the same curves.
        Export = e => $"MakeRegions(((object){e["curves"]}) switch {{ ImmutableList<Curve> o => o.Cast<IShape>(), Sketch s => s.Edges().Cast<IShape>(), " +
                      "System.Collections.IEnumerable l => l.Cast<object>().SelectMany(item => item switch { ImmutableList<Curve> o => o.Cast<IShape>(), " +
                      "Sketch s => s.Edges().Cast<IShape>(), _ => throw new ArgumentException(\"Regions takes outlines and sketches.\") }), " +
                      "_ => throw new ArgumentException(\"Regions takes outlines and sketches.\") }).Value",
    };

    /// <summary>The curves in an outline (its segments), a sketch (its edges) or a list of them; an error for anything
    /// else, naming it.</summary>
    private static ErrorValue? CurvesOf(Value value, List<IShape> into)
    {
        switch (value)
        {
            case OutlineValue o:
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
                return new ErrorValue("swarf.not-curves", $"Regions takes outlines and sketches, not {value.Summary}.");
        }
    }

    // ----- Working on sketches

    private static Operation SketchBoolean(string id, string display, string icon, string stem, string documentation,
                                           Func<Sketch, Sketch, Result<Sketch>> apply, string method) => new()
    {
        Id = id, DisplayName = display, Category = "Sketches", Icon = icon, NameStem = stem, Documentation = documentation,
        Parameters =
        [
            SketchInput("sketch", "Sketch", above: true) with { Documentation = method switch
            {
                "Add" => "The sketch the tool is joined to.",
                "Subtract" => "The sketch the tool is cut from.",
                _ => "One of the two sketches; what they share is kept.",
            } },
            SketchInput("tool", "Tool", above: false) with { Documentation = method switch
            {
                "Add" => "The sketch joined to the first.",
                "Subtract" => "The sketch cut from the first.",
                _ => "The other sketch.",
            } },
        ],
        Output = ValueKind.Sketch,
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
                    "The tool doesn't touch the sketch: nothing was cut. Is the tool the right node, in the right place?",
                ("sketch.intersect", SketchValue k) when Same(k.Sketch.Area, 0) => "The sketch and the tool have nothing in common: the result is empty.",
                _ => null,
            };
            return warning is null ? result : result with { Warnings = [warning] };
        },
        Export = e => $"{e["sketch"]}.{method}({e["tool"]}).Value",
    };

    private static Operation MoveSketch() => new()
    {
        Id = "sketch.move", DisplayName = "Move sketch", Category = "Sketches", Icon = "move", NameStem = "moved",
        Documentation = "Moves a sketch by an offset: to put a shape, which is drawn centred on the origin, where it belongs.",
        Parameters =
        [
            SketchInput("sketch", "Sketch", above: true) with { Documentation = "The sketch to move." },
            new Parameter("offset", "Offset", ValueKind.Vector) { Documentation = "How far along X, Y and Z.", Default = new VectorValue(10, 0, 0) },
        ],
        Output = ValueKind.Sketch,
        Evaluate = i => new SketchValue(new Location(i.Vector("offset").ToVector()) * i.Sketch("sketch")),
        Export = e => $"new Location({e["offset"]}) * {e["sketch"]}",
    };

    private static Operation OffsetSketch() => new()
    {
        Id = "sketch.offset", DisplayName = "Offset sketch", Category = "Sketches", Icon = "square-dashed", NameStem = "offset",
        Documentation = "Grows a sketch outwards by a distance, rounding its outside corners; a negative distance shrinks it.",
        Parameters =
        [
            SketchInput("sketch", "Sketch", above: true) with { Documentation = "The sketch to grow or shrink." },
            SignedLength("distance", "Distance", 2) with { Documentation = "How far outwards; negative shrinks it." },
        ],
        Output = ValueKind.Sketch,
        Evaluate = i => From(Kerf.Modeling.Operations.Offset(i.Sketch("sketch"), i.Number("distance"))),
        Export = e => $"Offset({e["sketch"]}, {e["distance"]}).Value",
    };

    private static Operation RoundCorners() => new()
    {
        Id = "sketch.round-corners", DisplayName = "Round corners", Category = "Sketches", Icon = "square-round-corner", NameStem = "rounded",
        Documentation = "Rounds every corner of a sketch to a radius.",
        Parameters =
        [
            SketchInput("sketch", "Sketch", above: true) with { Documentation = "The sketch whose corners are rounded." },
            Length("radius", "Radius", 2) with { Documentation = "The radius of each rounded corner." },
        ],
        Output = ValueKind.Sketch,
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
                return ErrorValue.From(result.Error!);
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
            SketchInput("sketch", "Sketch", above: true) with { Documentation = "The sketch, drawn in XY about the origin." },
            ChoiceOf("plane", "Plane", Planes, "XY") with { Documentation = "The plane to put it on, through the origin." },
            SignedLength("offset", "Offset", 0) with { Documentation = "Moves it along the plane's normal." },
        ],
        Output = ValueKind.Sketch,
        Evaluate = i =>
        {
            var plane = i.Choice("plane") switch { "XZ" => Plane.XZ, "YZ" => Plane.YZ, _ => Plane.XY };
            return new SketchValue(new Location(plane.Offset(i.Number("offset"))) * i.Sketch("sketch"));
        },
        Export = e => $"new Location(Plane.{e["plane"]}.Offset({e["offset"]})) * {e["sketch"]}",
    };

    private static Operation PlaceOnFace() => new()
    {
        Id = "sketch.on-face", DisplayName = "Place on a face", Category = "Sketches", Icon = "scan-line", NameStem = "placed",
        Documentation = "Moves a sketch drawn in XY onto a flat face of a solid, its origin at the face's centre; extrude it to add to the " +
                        "solid, or cut it in.",
        Parameters =
        [
            SketchInput("sketch", "Sketch", above: true) with { Documentation = "The sketch, drawn in XY about the origin." },
            new Parameter("face", "Face", ValueKind.Faces) { Documentation = "The flat face to put it on: pick it in the view." },
        ],
        Output = ValueKind.Sketch,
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
            SketchInput("sketch", "Sketch", above: true) with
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
            new Parameter("sections", "Sections", ValueKind.List) { TakesAbove = true, Documentation = "The sketches to loft through, in order." },
            new Parameter("ruled", "Ruled", ValueKind.Boolean)
            {
                Default = new BooleanValue(false),
                Documentation = "Straight sides between neighbouring sections.",
            },
            .. Combining("loft"),
        ],
        Output = ValueKind.Part,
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
                // Sections with different numbers of holes, which a maker's sketches can easily have: Kerf's words, as the
                // node's error.
                return new ErrorValue("swarf.loft", $"The sections can't be lofted: {e.Message}");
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
            SketchInput("sketch", "Sketch", above: true) with
            {
                Documentation = "The sketch to turn, on a plane containing the axis and to one side of it.",
            },
            ChoiceOf("axis", "Axis", Axes, "Z") with { Documentation = "The axis it turns about, through the origin." },
            new Parameter("angle", "Angle", ValueKind.Number)
            { Documentation = "How far round: 360° makes a whole turn.",
                Dimension = Dimension.Angle, Default = new NumberValue(360, Dimension.Angle), Minimum = 0, MinimumExclusive = true, Maximum = 360,
            },
            .. Combining("revolution"),
        ],
        Output = ValueKind.Part,
        Evaluate = i => NoFaces(i.Sketch("sketch"), "revolve") ?? Combined(i, "revolution", Kerf.Modeling.Operations.Revolve(i.Sketch("sketch"), AxisOf(i.Choice("axis")), i.Number("angle"))),
        Export = e => Combined(e, $"Revolve({e["sketch"]}, Axis.{e["axis"]}, {e["angle"]}).Value"),
    };
}
