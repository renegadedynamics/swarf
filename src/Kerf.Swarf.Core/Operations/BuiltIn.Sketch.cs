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
        // Join, Cut and Intersect of sketches, Move sketch, Offset sketch and Extrude sketch are one operation each with the
        // solids' own (D12 of docs/format-4.md: BuiltIn.Merged).
        Offset(), RoundCorners(), Place(), Revolve(), Loft(), Sweep(),
        .. ShapesOfSketches(), .. SketchesOfSolids(),
        DrawnSketch(), .. Sketching.SketchNodes.Operations(),
    ];

    /// <summary>
    /// A sketch (C20; docs/sketch-nodes.md): points, lines, circles, arcs, ellipses and splines held by constraints and dimensions, each a
    /// node in its blocks, solved together by Kerf.Sketching, on its plane (D11 of docs/format-4.md): a standard plane, a
    /// plane node, or one flat face, by the face's frame (D10). The evaluator runs it (its numbers, then the solve:
    /// Sketching.SketchNodes, then the result put on the plane), so its own Evaluate is never called. It is a source: no
    /// lead and no base (D2 rule 5), though its plane, a reference like any other, is followed when a step takes the
    /// face's solid's place (D2 rule 3).
    /// </summary>
    private static Operation DrawnSketch() => new()
    {
        Id = Flow.Sketch, DisplayName = "Sketch", Category = "Sketches", Icon = "pen-line", NameStem = "sketch",
        Documentation = "A sketch of lines, circles, arcs, ellipses and splines, held in place by constraints and dimensions and solved by Kerf, drawn on a " +
                        "plane: XY, XZ or YZ, moved along its normal if need be, a plane node, or a flat face picked in the view. Its " +
                        "dimensions are values like any other: a number, or a reference such as @inputs.width; its geometry and " +
                        "constraints are nodes too, drawn in the view. Every sketch has an origin, the point (0, 0) on its plane, which " +
                        "its constraints can hold things to by the name origin. A new sketch is empty. Its points, unless construction, " +
                        "stay in the sketch beside its faces, where a Hole node puts holes.",
        Parameters =
        [
            PlaneInput("plane", "Plane", "XY") with
            {
                Documentation = "The plane it is drawn on: XY, XZ or YZ, moved along its normal if need be (XY + 10 mm), a plane node, or one " +
                                "flat face. On a face, its origin is the model's origin dropped onto the face, X along the model's X on a face " +
                                "nearer flat than upright, else Y up the model's Z (Plane of a face puts the origin at the face's centre). " +
                                Normals,
            },
            // Faces from (C20, draft 32): the import's word and its Every closed path, with a sketch's own default.
            ChoiceOf(Sketching.SketchNodes.FacesFrom, "Faces from",
                [new(Sketching.SketchNodes.EveryRegion, "Every region"), new(Sketching.SketchNodes.ClosedPaths, "Every closed path")], Sketching.SketchNodes.EveryRegion) with
            {
                Tucked = true,
                Documentation = "Which areas its curves enclose are its faces. Every region: each one, so a circle drawn inside a rectangle is a disc " +
                                "and a rectangle with a hole, two faces. Every closed path: a closed curve inside another is a hole, one inside " +
                                "that a face again (the even-odd rule, as a laser cutter reads its lines and an imported drawing's Every closed path " +
                                "nests): the rectangle with a hole is one face, a plate to extrude. Each curve's end must then meet exactly one " +
                                "other: where more meet, it says where. Open curves and construction are never faces.",
            },
        ],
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
    /// (C22's Join or Cut). Kerf's Text.Make, in Liberation Sans unless another font is named; a font that isn't there is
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
            // D12's last row, built with F11: Text makes a sketch, so it takes a plane as a Sketch does.
            PlaneInput("plane", "Plane", "XY") with
            {
                Documentation = "The plane the text is on: XY, XZ or YZ, moved along its normal if need be, a plane node, or one flat face, by " +
                                "the face's frame, as a Sketch's.",
                PassesWarnings = true, // its warnings are the text's (OnPlane)
            },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.None,
        Evaluate = i =>
        {
            var result = global::Kerf.Modeling.Text.Make(i.Text("text"), i.Number("size"), new global::Kerf.Modeling.ModelTextOptions
            {
                Font = i.Text("font"), FontStyle = StyleOf(i.Choice("style")),
                HorizontalAlignment = AlignOf(i.Choice("across")), VerticalAlignment = AlignOf(i.Choice("down")),
            });
            if (!result.TryGetValue(out var sketch))
            {
                return ErrorValue.From(result);
            }

            // A font replaced by Liberation Sans: right, but not what was asked (loud, not wrong). The plane's warnings (a
            // face whose selection changed, a plane node's own) are the text's too, as a Sketch's are.
            return OnPlane(new SketchValue(sketch) { Warnings = Notice.Of(result.Diagnostics) }, (PlaneValue)i["plane"]);
        },
        Export = e => OnPlane(e, $"Warned.Kept(Text.Make({e["text"]}, {e["size"]}, new ModelTextOptions {{ Font = {e["font"]}, " +
                                 $"FontStyle = Kerf.Fonts.FontStyle.{StyleOf((e.Literal("style") as ChoiceValue)?.Choice ?? "regular")}, " +
                                 $"HorizontalAlignment = Kerf.Fonts.TextAlign.{AlignOf((e.Literal("across") as ChoiceValue)?.Choice ?? Centre)}, " +
                                 $"VerticalAlignment = Kerf.Fonts.TextAlign.{AlignOf((e.Literal("down") as ChoiceValue)?.Choice ?? Centre)} }})).Value"),
    };

    /// <summary>
    /// A sketch drawn in its own XY put on its plane (D11): a Sketch's and a Text's result. On XY itself it is left as it
    /// is, not moved by nothing, so a sketch on XY is the very sketch it was before sketches took a plane. The plane's
    /// warnings (a face's selection that changed, its frame turned) are the sketch's too: what it stands on may not be
    /// what it was made on, and that is said where the sketch is, whether the plane is written in or a plane node.
    /// </summary>
    public static SketchValue OnPlane(SketchValue drawn, PlaneValue plane)
    {
        var placed = (IsXY(plane.Plane) ? drawn : drawn with { Sketch = Placement.FromFrame(plane.Plane) * drawn.Sketch, Parts = InModel(drawn.Parts, plane.Plane) })
            with { Frame = plane.Plane };
        return plane.Warnings.Count == 0 ? placed : placed with { Warnings = [.. drawn.Warnings, .. plane.Warnings] };
    }

    /// <summary>
    /// A sketch's named values as they are read from outside it (D11; decision a of F11's review): each point (a line's
    /// start, a circle's center, a point's at) where it really is in the model, the plane applied, so <c>sk.c.center</c>
    /// of a sketch on a side face is that point on the face and not one at z = 0 that only looks like a model point. Sizes
    /// (lengths, radii, angles) are the same on any plane. Inside the sketch, its geometry's own results stay in its own
    /// coordinates, which its constraints and dimensions are in.
    /// </summary>
    private static IReadOnlyDictionary<string, Value> InModel(IReadOnlyDictionary<string, Value> parts, Frame3D plane)
    {
        Value Placed(Value value) => value switch
        {
            // Every vector among a sketch's named values is a point of its own XY (SketchNodes' entities), never a direction.
            VectorValue v => v with
            {
                X = plane.Origin.X + v.X * plane.XDirection.X + v.Y * plane.YDirection.X,
                Y = plane.Origin.Y + v.X * plane.XDirection.Y + v.Y * plane.YDirection.Y,
                Z = plane.Origin.Z + v.X * plane.XDirection.Z + v.Y * plane.YDirection.Z,
            },
            GroupValue g => g with { Named = g.Named.Aggregate(g.Named, (named, kv) => named.SetItem(kv.Key, Placed(kv.Value))) },
            _ => value,
        };

        return parts.Count == 0 ? parts : parts.ToDictionary(kv => kv.Key, kv => Placed(kv.Value), StringComparer.Ordinal);
    }

    /// <summary>Whether a plane is XY itself: its origin the model's, its X and normal the model's X and Z.</summary>
    public static bool IsXY(Frame3D plane) =>
        plane.Origin is { X: 0, Y: 0, Z: 0 } && plane.XDirection is { X: 1, Y: 0, Z: 0 } && plane.ZDirection is { X: 0, Y: 0, Z: 1 };

    /// <summary>A sketch's C# put on its plane, as <see cref="OnPlane(SketchValue, PlaneValue)"/> puts it: as it is on XY
    /// written in, else moved by the plane's location.</summary>
    public static string OnPlane(string sketch, string plane, Value? literal) =>
        literal is PlaneValue { Key: "XY" } ? sketch : $"(Placement.FromFrame({plane}) * {sketch})";

    private static string OnPlane(ExportInputs e, string sketch) => OnPlane(sketch, e["plane"], e.Literal("plane"));

    // Kerf spells it Center; the maker reads Centre, and the key is the maker's word.
    /// <summary>The key of a centred choice: a primitive's Align, a text's alignment, a face's centre.</summary>
    public const string Centre = "centre";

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
            ? new ErrorValue("swarf.no-faces", sketch.Edges().Count == 0 && Holes.PointsOf(sketch).Count == 0
                // Nothing drawn yet (D11): a new sketch starts empty, so what to do is draw.
                ? $"The sketch is empty: nothing is drawn in it yet, so there's nothing to {doing}. Draw a closed shape in it first (open it in sketch mode, " +
                  "or add a starter shape to it)."
                : $"The sketch has no faces{(Holes.PointsOf(sketch).Count > 0 ? ", only points (where holes go)" : Paths.LooseOf(sketch).Count > 0 ? ", only open curves (a path, to sweep along)" : "")}, so there's nothing to {doing}.")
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

            var result = Kerf.Modeling.Operations.FindRegions(curves);
            if (!result.TryGetValue(out var sketch))
            {
                return ErrorValue.From(result);
            }

            // Curves that enclose nothing are left out: right, but worth a look (loud, not wrong). A sketch's regions lie
            // where its curves do, on its own plane, which they keep (D10).
            var warnings = Notice.Of(result.Diagnostics);
            return new SketchValue(sketch) { Warnings = warnings, Frame = OneFrame(i["curves"]) };
        },
        // The input is a curve, a sketch or a list of them, which C# can only tell apart when it runs: one switch,
        // as plain as it can be, that gives Kerf the same curves.
        Export = e => $"Warned.Kept(FindRegions(((object){e["curves"]}) switch {{ ImmutableList<Curve> o => o.Cast<IShape>(), Sketch s => s.Edges().Cast<IShape>(), " +
                      "System.Collections.IEnumerable l => l.Cast<object>().SelectMany(item => item switch { ImmutableList<Curve> o => o.Cast<IShape>(), " +
                      "Sketch s => s.Edges().Cast<IShape>(), _ => throw new ArgumentException(\"Regions takes curves and sketches.\") }), " +
                      "_ => throw new ArgumentException(\"Regions takes curves and sketches.\") })).Value",
    };

    // The one plane a sketch, or a list of sketches, lies on (D10): the first's, where every one is on it; none where any
    // is a curve, has no plane, or lies on another plane.
    private static Frame3D? OneFrame(Value given)
    {
        var items = given is ListValue list ? list.Items : [given];
        return items is [SketchValue { Frame: { } first }, ..] && items.All(v => v is SketchValue { Frame: { } other } && Planes.OnePlane(first, other)) ? first : null;
    }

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

    private static Operation RoundCorners() => new()
    {
        Id = "sketch.round-corners", DisplayName = "Round corners", Category = "Sketches", Icon = "square-round-corner", NameStem = "rounded",
        Documentation = "Rounds every corner of a sketch to a radius. Where a line runs smoothly into a curve there is no corner.",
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

            var result = Kerf.Modeling.Operations.Fillet(sketch, SketchShapes.ToRound(sketch), i.Number("radius"));
            if (!result.TryGetValue(out var shape))
            {
                return ErrorValue.From(result);
            }

            // Kerf gives a sketch's fillet as a Sketch; anything else would be wrong to show as one.
            // Rounded where it lies, so its own plane is the sketch's (D10).
            // Kerf's warnings travel on its result alone (Kerf 0.10.0), so they are read from it.
            return shape is Sketch s ? new SketchValue(s) { Frame = (i["sketch"] as SketchValue)?.Frame, Warnings = Notice.Of(result.Diagnostics) } : new ErrorValue("swarf.not-a-sketch", $"Rounding the corners gave a {shape.GetType().Name}, not a sketch.");
        },
        Export = e => $"(Sketch)Warned.Kept(Fillet({e["sketch"]}, SketchShapes.ToRound({e["sketch"]}), {e["radius"]})).Value",
    };

    /// <summary>
    /// Place (D12 of docs/format-4.md): a sketch drawn in XY put on a plane, which may be a flat face. A face stands for
    /// its frame (D10), Swarf's rule, never Kerf's own <c>new Plane(face)</c>: its origin is the model's origin dropped
    /// onto the face, so a sketch drawn about the origin lands over it, and resizing the face doesn't move it. The face's
    /// centre is <c>plane.of-face</c>'s other origin.
    /// </summary>
    private static Operation Place() => new()
    {
        Id = "sketch.place", DisplayName = "Place", Category = "Sketches", Icon = "layers", NameStem = "placed",
        Documentation = "Puts a sketch drawn in XY on a plane: a standard plane, moved along its normal if need be (XZ + 10 mm), a plane node, " +
                        "or a flat face picked in the view, to extrude onto the solid or cut into it. On a face, the sketch's origin is the " +
                        "model's origin dropped onto the face, X along the model's X on a face nearer flat than upright, else Y up the model's " +
                        "Z (Plane of a face puts it at the face's centre). " + Normals,
        Parameters =
        [
            SketchInput("sketch", "Sketch") with { Documentation = "The sketch, drawn in XY about the origin." },
            PlaneInput("plane", "Plane", "XY") with
            {
                Documentation = "The plane to put it on: XY, XZ or YZ, moved along its normal if need be, a plane node, or a flat face.",
            },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.Leads("sketch", carriesOn: "sketch"),
        // Its own plane goes with it, mapped as its points are (D10): so a Revolve after it turns about its own vertical
        // where it now is. (Kerf's Location * Plane composes in the other order, right only from XY: the review of F9b.)
        Evaluate = i => new SketchValue(Placement.FromFrame(i.Plane("plane")) * i.Sketch("sketch"))
        {
            Frame = (i["sketch"] as SketchValue)?.Frame is { } frame ? Planes.Carried(frame, Planes.Placing(i.Plane("plane"))) : null,
        },
        Export = e => $"Placement.FromFrame({e["plane"]}) * {e["sketch"]}",
    };

    // ----- Into solids

    /// <summary>
    /// A solid through sketches placed one above another (a funnel, a transition from square to round): Kerf's Loft.
    /// Smooth by default; ruled joins neighbouring sections with straight sides.
    /// </summary>
    private static Operation Loft() => new()
    {
        Id = "op.loft", DisplayName = "Loft", Category = "Features", Icon = "layers", NameStem = "loft",
        Documentation = "A solid through a list of sketches, in order, each drawn where it belongs, its Plane one such as XY + 15 mm: a funnel, a " +
                        "square becoming round. Smooth through them, or ruled: straight between neighbours. Every section must have the same " +
                        "number of holes.",
        Parameters =
        [
            new Parameter("sections", "Sections", ValueKind.List)
            {
                Documentation = "The sketches to loft through, in order.",
                // A list is what it takes, and a sketch alone isn't one: say how to make it, as the guide's loft does.
                WhenMissing = "Add a List (under Structure) above the Loft and put the sketches to loft through in its block, in order: two or more, " +
                              "each on a plane of its own (such as XY + 15 mm). Then choose the List as the Loft's Sections in the inspector.",
            },
            new Parameter("ruled", "Ruled", ValueKind.Boolean)
            {
                Default = new BooleanValue(false),
                Documentation = "Straight sides between neighbouring sections.",
            },
            ChoiceOf("joins", "Join corners", LoftJoins, "shape") with
            {
                // Kerf 0.12 matches corners by shape; the owner wants drawing order still to be had (15 December 2026).
                Documentation = "How each section's corners join the next's: by shape (a corner to the one most like it, never a reflex corner to " +
                                "a convex one, whichever vertex each was drawn from), or in drawing order (vertex to vertex from the vertex each " +
                                "section was drawn from, as Swarf joined them before 0.12).",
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

            // Sections with different numbers of holes, which a maker's sketches can easily have, are Kerf's failure,
            // construction.loft-sections-differ (Kerf 0.10.0; it threw with no code before), which Explain says.
            // Kerf 0.12's one loft (its controlled loft): smooth, or straight between sections for ruled, and its report
            // (what was joined, and how far it strays) left aside for now.
            var options = LoftOptions(((BooleanValue)i["ruled"]).Boolean, i.Choice("joins"));
            return Combined(i, "loft", Kerf.Modeling.Operations.Loft(sections, options).Map(lofted => lofted.Part));
        },
        // Kerf's Loft: its failure is Kerf's, in the code as in the graph.
        Export = e =>
        {
            var joins = (e.Literal("joins") as ChoiceValue)?.Choice ?? "shape";
            var pairing = joins == "drawn" ? "CornerPairing.DrawingOrder" : "CornerPairing.Matched";
            var options = $"new ModelLoftOptions {{ Interpolation = {e["ruled"]} ? LoftInterpolation.Straight : LoftInterpolation.Smooth, CornerPairing = {pairing} }}";
            return Combined(e, "loft", $"Warned.Kept(Loft({e["sections"]}.Cast<Sketch>().Select(s => (Shape)s.Shape), {options})).Value.Part");
        },
    };

    private static ChoiceOption[] LoftJoins => [new("shape", "By shape"), new("drawn", "In drawing order")];

    private static Kerf.Modeling.ModelLoftOptions LoftOptions(bool ruled, string joins) => new()
    {
        Interpolation = ruled ? Kerf.Modeling.LoftInterpolation.Straight : Kerf.Modeling.LoftInterpolation.Smooth,
        CornerPairing = joins switch
        {
            "shape" => Kerf.Modeling.CornerPairing.Matched,
            "drawn" => Kerf.Modeling.CornerPairing.DrawingOrder,
            _ => throw new ArgumentOutOfRangeException(nameof(joins), joins, "Not a way to join a loft's corners."),
        },
    };

    private static Operation Revolve() => new()
    {
        Id = "op.revolve", DisplayName = "Revolve", Category = "Features", Icon = "orbit", NameStem = "revolution",
        Documentation = "Turns a sketch about an axis: a new solid, or joined to the target, cut from it or intersected with it. The axis " +
                        "lies in the sketch's plane, with the sketch to one side of it. " + Turning,
        Parameters =
        [
            SketchInput("sketch", "Sketch") with
            {
                Documentation = "The sketch to turn, on a plane containing the axis and to one side of it.",
            },
            new Parameter("axis", "Axis", ValueKind.Axis)
            {
                SketchAxesOf = "sketch", DefaultFrame = Graphs.SketchFrame.Vertical,
                Documentation = "The axis it turns about: the sketch's vertical (its plane's Y through its origin, the default) or horizontal (X), " +
                                "which follow the sketch onto any plane; or a fixed one: X, Y or Z through the origin, an axis node, a straight edge, " +
                                "or a round face. A sketch that crosses the axis is said, never turned about another.",
            },
            new Parameter("angle", "Angle", ValueKind.Number)
            { Documentation = "How far round: 360° makes a whole turn; positive is anticlockwise, seen from the axis's tip, negative the other way.",
                Dimension = Dimension.Angle, Default = new NumberValue(360, Dimension.Angle), Minimum = -360, Maximum = 360,
                Grips = i => GripsOf.TurnAbout(i, "sketch"),
            },
            .. Combining("revolution"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("sketch", carriesOn: null).OrCarriesOn("target"),
        Evaluate = i => NoTurn(i.Number("angle")) ?? NoFaces(i.Sketch("sketch"), "revolve") ?? AxisRefused(i) ??
                        OffThePlane(i, Turned(i, Kerf.Modeling.Operations.Revolve(i.Sketch("sketch"), i.Axis("axis"), Angle.FromDegrees(i.Number("angle"))))),
        Export = e => Combined(e, "revolution", $"Warned.Kept(Revolve({e["sketch"]}, {e["axis"]}, Angle.FromDegrees({e["angle"]}))).Value"),
    };

    /// <summary>The error of a revolve whose sketch's faces cross its axis.</summary>
    public const string AxisCrosses = "swarf.axis-crosses";

    /// <summary>The error of a revolve Kerf can't build where a side that is neither a line nor an arc (an ellipse's, a
    /// spline's) touches the axis (docs/kerf-requests.md, 34).</summary>
    public const string AxisTouchedByCurve = "swarf.axis-touched-by-curve";

    // A revolution as Kerf made it, or, where Kerf couldn't and the sketch touches the axis with a side that isn't a line
    // or an arc, why in Swarf's words, with what works: Kerf 0.9.0 turns a circle touching the axis (a horn torus) but not
    // an ellipse or a spline touching it, failing without a reason.
    private static Value Turned(Inputs i, Result<Part> revolved)
    {
        if (revolved.TryGetValue(out _) || i["sketch"] is not SketchValue sketch || !Planes.Touches(i.Axis("axis"), sketch) ||
            sketch.Sketch.Edges().All(e => e.GeometryKind is GeometryKind.Line or GeometryKind.Circle))
        {
            return Combined(i, "revolution", revolved);
        }

        return new ErrorValue(AxisTouchedByCurve, $"Kerf couldn't turn the sketch about the Axis, {Named(i)}: it touches the axis, and Kerf 0.9.0 " +
                                                  "can't turn a side that touches its axis where that side is a free-form curve (an ellipse's or a " +
                                                  "spline's), though it turns a line or an arc touching it.")
        {
            Try = "Move the sketch a little off the axis (a hundredth of a millimetre is enough), or draw the part of it that meets the axis " +
                  "with a line or an arc.",
            Detail = ErrorValue.From(revolved).Message,
        };
    }

    /// <summary>The error of a revolve whose sketch has faces on both sides of its axis, turned past half a turn.</summary>
    public const string AxisBothSides = "swarf.axis-both-sides";

    /// <summary>The error of an axis that is a sketch's own (its vertical or horizontal) where the sketch it is given has no
    /// plane of its own to take one from: sketches on different planes combined, or regions of curves that are no sketch
    /// (a sketch's plane travels with it everywhere else: D10).</summary>
    public const string NoSketchPlane = "swarf.no-sketch-plane";

    /// <summary>The warning of a revolve about a fixed axis that doesn't lie in its sketch's plane (at a slant to it, or
    /// beside it off the plane): the sketch is swept round a line outside it.</summary>
    public const string AxisOffThePlane = "swarf.axis-off-plane";

    // A revolution about a fixed axis that isn't in the sketch's plane: Kerf makes it, a skewed or hollow solid, which a
    // maker who chose Y for "up" on a tilted face didn't mean, so it is never made in silence (the review of F9b). The
    // sketch's own axes are always in its plane; an axis square to it is the no-volume error before this.
    private static Value OffThePlane(Inputs i, Value made) =>
        made is PartValue && i["axis"] is AxisValue { Said: null } && i["sketch"] is SketchValue { Frame: { } plane } && !Planes.InPlane(i.Axis("axis"), plane)
            ? made with
            {
                Warnings =
                [
                    .. made.Warnings,
                    new Notice(AxisOffThePlane, $"The Axis, {Planes.Describe(i.Axis("axis"), NumberUnit.Millimetre)}, doesn't lie in the sketch's plane, so the " +
                                                "sketch is swept round a line outside it.")
                    {
                        Try = "If that isn't meant, choose the sketch's vertical or the sketch's horizontal in the inspector, which lie in its plane wherever it is.",
                    },
                ],
            }
            : made;

    // An axis Revolve can't turn the sketch about, said in the inspector's words before Kerf is asked: one square to the
    // sketch's plane turns it only within that plane, so makes no solid (Kerf would give a solid of no volume, which
    // WithVolume refuses less plainly); one the sketch's faces cross would pass the shape through itself (Kerf says only
    // "couldn't build this revolution"). Each says which axes would work.
    private static ErrorValue? AxisRefused(Inputs i)
    {
        if (i["sketch"] is not SketchValue { Frame: { } plane } sketch)
        {
            return null;
        }

        var axis = i.Axis("axis");
        var named = Named(i);
        if (Planes.SquareTo(axis, sketch))
        {
            // The plane by name only where it has one the inspector shows (XY, XY + 10 mm); a face's plane is "its plane".
            var on = Planes.Describe(plane, NumberUnit.Millimetre) is var words && !words.StartsWith("a plane", StringComparison.Ordinal) ? $" ({words})" : "";
            return new ErrorValue(NoVolume, $"The Axis, {named}, is square to the sketch's plane{on}, so turning the sketch about it makes no solid.")
            {
                Try = ChooseAnother(sketch, plane, axis),
            };
        }

        if (Planes.Crosses(axis, sketch))
        {
            return new ErrorValue(AxisCrosses, $"The sketch crosses the Axis, {named}: a shape can only be turned about an axis it lies to one side of.")
            {
                Try = "Move the sketch to one side of the axis (touching it is fine where what touches it is a line or an arc), or " +
                      ChooseAnother(sketch, plane, axis, lower: true),
            };
        }

        // Faces either side, each to one side of the axis: turned more than half a turn, each sweeps through the other
        // (a full turn gave two coincident rings, twice the volume, shown as right). At half a turn or less they sweep
        // apart, and stand.
        return Math.Abs(i.Number("angle")) > 180 && Planes.BothSides(axis, sketch)
            ? new ErrorValue(AxisBothSides, $"The sketch has faces on both sides of the Axis, {named}: turned more than half a turn, they sweep through each other.")
            {
                Try = "Keep the faces to one side of the axis, turn half a turn (180°) or less, or " + ChooseAnother(sketch, plane, axis, lower: true),
            }
            : null;
    }

    /// <summary>
    /// The error of one of a sketch's own axes where the sketch has no plane of its own (D10): sketches on different
    /// planes combined, or regions of curves, which lie on no plane a Sketch was drawn on. Said in words true for that,
    /// with advice that works: where its faces all lie in one plane after all, the fixed axes in it that it lies to one
    /// side of, worked out from where they lie; where they don't, that a revolution turns a sketch on one plane.
    /// </summary>
    public static ErrorValue NoPlaneOfItsOwn(string input, string words, string from, SketchValue sketch)
    {
        var faces = sketch.Sketch.Faces();
        var guess = faces.Count > 0 ? Planes.FrameOf(faces[0]) : null;
        var flat = guess is { } g && faces.All(f => Planes.FrameOf(f) is { } other && Planes.OnePlane(g, other));
        var message = $"The {input} is {words}, and {from} has no plane of its own to take it from: it is made " +
                      (flat ? "of curves or sketches whose own planes aren't kept, so which way is up in it isn't known." : "of sketches on different planes, so it lies on no one plane.");
        if (!flat)
        {
            return new ErrorValue(NoSketchPlane, message)
            {
                Try = "A revolution turns a sketch that lies on one plane: combine only sketches drawn on the same plane, or revolve each sketch on its own.",
            };
        }

        var on = sketch with { Frame = guess };
        var works = Planes.StandardAxesIn(guess!.Value).Where(k => AxisValue.Named(k)!.Axis is var a && !Planes.Crosses(a, on) && !Planes.BothSides(a, on)).ToList();
        return new ErrorValue(NoSketchPlane, message)
        {
            Try = works.Count > 0
                ? $"Choose a fixed {input} in the inspector: {string.Join(" or ", works)}, which {(works.Count == 1 ? "lies" : "lie")} in the sketch's plane with the sketch to one side."
                : $"Choose a fixed {input} in the inspector that lies in the sketch's plane with the sketch to one side: a straight edge, or an axis node.",
        };
    }

    // An axis as the inspector names it: one of the sketch's own by its words ("the sketch's vertical"), any other as it
    // reads (Y, Z through (5, 0, 0) mm).
    private static string Named(Inputs i) =>
        i["axis"] is AxisValue { Said: { } said } ? said : Planes.Describe(i.Axis("axis"), NumberUnit.Millimetre);

    // The axes in the sketch's plane that it lies to one side of, offered by the names the inspector's Axis list shows:
    // the sketch's own first, which follow it onto another plane, then the standard axes that aren't one of those lines.
    private static string ChooseAnother(SketchValue sketch, Frame3D plane, Axis3D current, bool lower = false)
    {
        var start = lower ? "choose another Axis in the inspector" : "Choose another Axis in the inspector";
        bool Works(Axis3D a) => !Planes.SameLine(a, current) && !Planes.Crosses(a, sketch) && !Planes.BothSides(a, sketch);
        var own = new[] { Graphs.SketchFrame.Vertical, Graphs.SketchFrame.Horizontal }.Select(f => (f.Words, Axis: Planes.OwnAxis(plane, f.Part))).ToList();
        var beside = own.Where(o => Works(o.Axis)).Select(o => o.Words)
            .Concat(Planes.StandardAxesIn(plane).Where(k => AxisValue.Named(k)!.Axis is var a && Works(a) && !own.Any(o => Planes.SameLine(o.Axis, a))))
            .ToList();
        if (beside.Count > 0)
        {
            return $"{start}: {string.Join(" or ", beside)}, which {(beside.Count == 1 ? "lies" : "lie")} in the sketch's plane with the sketch to one side.";
        }

        // None the sketch lies beside yet (a circle about its origin): the first of its own that it isn't now, which will
        // do once the sketch is moved to one side.
        if (own.FirstOrDefault(o => !Planes.SameLine(o.Axis, current)) is { Words: { } next })
        {
            return $"{start}: {next}, which lies in the sketch's plane, once the sketch is to one side of it.";
        }

        return $"{start}: one in the sketch's plane that the sketch lies to one side of, such as a straight edge or an axis node.";
    }
}
