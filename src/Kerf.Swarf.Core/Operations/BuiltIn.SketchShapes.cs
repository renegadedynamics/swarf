using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

// Shapes made in or from a sketch: Superellipse, Chamfer corners, Hull, Full round and Line to shape
// (docs/kerf-features.md, step 8). What they do beyond one call of Kerf's is SketchShapes', which the exported code runs too.
public static partial class BuiltIn
{
    private static IEnumerable<Operation> ShapesOfSketches() => [Superellipse(), ChamferCorners(), Hull(), FullRound(), LineToShape()];

    private static Operation Superellipse() => new()
    {
        Id = "sketch.superellipse", DisplayName = "Superellipse", Category = "Sketches", Icon = "squircle", NameStem = "superellipse",
        Documentation = "A squircle: a shape between an ellipse and a rectangle, its sides swelling gently into its corners with no line where a curve " +
                        "starts. For tops, buttons and lids that look softer than a rounded rectangle.",
        Parameters =
        [
            Length("width", "Width", 40) with { Documentation = "Across it, at its middle." },
            Length("height", "Height", 40) with { Documentation = "Up it, at its middle." },
            new Parameter("order", "Squareness", ValueKind.Number)
            {
                Default = new NumberValue(4, Dimension.None), Dimension = Dimension.None, Minimum = 1, Maximum = 20,
                Documentation = "How square: 2 is an ellipse, 4 the usual squircle, and 10 nearly a rectangle. 1 is a diamond.",
            },
            PlaneInput("plane", "Plane", "XY") with
            {
                Documentation = "The plane it is on, its middle at the plane's origin: XY, XZ or YZ, moved along its normal if need be, a plane node, or one flat face.",
                PassesWarnings = true, // its warnings are the shape's (OnPlane)
            },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.None,
        Evaluate = i =>
        {
            var order = i.Number("order");
            var (sketch, off) = SketchShapes.Swelled(i.Number("width"), i.Number("height"), order);
            IReadOnlyList<Notice> said = off > SketchShapes.SuperellipseOff
                ? [new Notice(SketchShapes.SuperellipseNear, SketchShapes.Strays(off, order)) { Try = SketchShapes.StraysTry }]
                : [];
            return OnPlane(new SketchValue(sketch) { Warnings = said }, (PlaneValue)i["plane"]);
        },
        Export = e => OnPlane(e, $"SketchShapes.Superellipse({e["width"]}, {e["height"]}, {e["order"]})"),
    };

    /// <summary>Round corners' twin: the same corners (every one), the same refusals, a straight cut in place of an arc.</summary>
    private static Operation ChamferCorners() => new()
    {
        Id = "sketch.chamfer-corners", DisplayName = "Chamfer corners", Category = "Sketches", Icon = "diamond", NameStem = "chamfered",
        Documentation = "Cuts every corner of a sketch off straight, the same length back along each side. Where a line runs smoothly into a curve there is no corner.",
        Parameters =
        [
            SketchInput("sketch", "Sketch") with { Documentation = "The sketch whose corners are cut." },
            Length("length", "Length", 2) with { Documentation = "How far back from each corner the cut starts, along each side." },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.Leads("sketch", carriesOn: "sketch"),
        Evaluate = i =>
        {
            var sketch = i.Sketch("sketch");
            if (HasPoints(sketch, "sketch", "Chamfer corners") is { } points)
            {
                return points;
            }

            Kerf.Result<Sketch> result;
            try
            {
                result = Kerf.Modeling.Operations.Chamfer(sketch, SketchShapes.ToCut(sketch), i.Number("length"));
            }
            catch (Refused refused)
            {
                return ErrorValue.Of(refused) with { Input = "sketch" };
            }

            // Cut where it lies, so its own plane is the sketch's (D10).
            return result.TryGetValue(out var cut)
                ? new SketchValue(cut) { Frame = (i["sketch"] as SketchValue)?.Frame, Warnings = Notice.Of(result.Diagnostics) }
                : ErrorValue.From(result);
        },
        Export = e => $"Warned.Kept(Chamfer({e["sketch"]}, SketchShapes.ToCut({e["sketch"]}), {e["length"]})).Value",
    };

    private static Operation Hull() => new()
    {
        Id = "sketch.hull", DisplayName = "Hull", Category = "Sketches", Icon = "lasso", NameStem = "hull",
        Documentation = "The shape a band stretched round everything in the sketch would make: one face, with no dents and no holes. Two circles make " +
                        "a link; circles at a plate's holes, the plate. Points count as pegs the band goes round.",
        Parameters = [SketchInput("sketch", "Sketch") with { Documentation = "What to go round: faces, open curves and points, all together." }],
        Output = ValueKind.Sketch,
        Chain = Chain.Leads("sketch", carriesOn: "sketch"),
        Evaluate = i => Shaped(i, "sketch", (sketch, frame) => SketchShapes.Hull(sketch, frame)),
        Export = e => $"SketchShapes.Hull({e["sketch"]}, {e.Frame("sketch") ?? "null"})",
    };

    private static Operation LineToShape() => new()
    {
        Id = "sketch.line-to-shape", DisplayName = "Line to shape", Category = "Sketches", Icon = "route", NameStem = "band",
        Documentation = "Gives lines and curves a width, half to each side, as faces to extrude: a rib along a line, a channel along a curve, a drawn " +
                        "shape as a wall round it. Every line and curve in the sketch is used, open or closed.",
        Parameters =
        [
            SketchInput("sketch", "Sketch") with { Documentation = "The lines, arcs and splines to give a width. A closed shape gives a band along its edges." },
            Length("width", "Width", 2) with { Documentation = "The whole width, half to each side of the line. Inside an arc tighter than that half, the band fills." },
            ChoiceOf("corners", "Corners", [new("sharp", "Sharp"), new("round", "Round")], "sharp") with
            {
                Documentation = "Sharp: the sides run on until they meet, far past a narrow corner. Round: the outside of each corner is rounded about it.",
            },
            ChoiceOf("ends", "Ends", [new("flat", "Flat"), new("round", "Round")], "flat") with
            {
                Documentation = "Flat: cut square across where the line ends. Round: rounded past the end, by half the width.",
            },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.Leads("sketch", carriesOn: "sketch"),
        Evaluate = i =>
        {
            System.Collections.Generic.IReadOnlyList<(string Code, string Said, string Try)> warnings = [];
            var made = Shaped(i, "sketch", (sketch, frame) =>
            {
                (var band, warnings) = SketchShapes.Band(sketch, frame, i.Number("width"), i.Choice("corners") == "round", i.Choice("ends") == "round");
                return band;
            });
            return made is SketchValue ? made with { Warnings = [.. warnings.Select(w => new Notice(w.Code, w.Said) { Try = w.Try })] } : made;
        },
        Export = e => $"SketchShapes.Widened({e["sketch"]}, {e.Frame("sketch") ?? "null"}, {e["width"]}, roundCorners: {Said(e, "corners")}, roundEnds: {Said(e, "ends")})",
    };

    private static string Said(ExportInputs e, string choice) => (e.Literal(choice) as ChoiceValue)?.Choice == "round" ? "true" : "false";

    private static Operation FullRound() => new()
    {
        Id = "sketch.full-round", DisplayName = "Full round", Category = "Sketches", Icon = "radius", NameStem = "rounded-end",
        Documentation = "Rounds the end of a sketch's face right across: the edge you pick becomes an arc that touches it and the edge on each side of " +
                        "it. A rectangle's short edge becomes the half circle of a slot's end.",
        Parameters =
        [
            new Parameter("edge", "Edge", ValueKind.Edges)
            {
                Picking = "to round right across",
                Documentation = "The one edge of a sketch's face to replace, picked in the view. The edges each side of it are cut back to the arc.",
                WhenMissing = "Choose A selector for its Edge, then click the edge of the sketch to round in the view.",
            },
            new Parameter("hollow", "Hollow", ValueKind.Boolean)
            {
                Default = new BooleanValue(false), Tucked = true,
                Documentation = "Turn the arc inwards, so the end is scooped out and not rounded off. The edges each side are cut back as far as for a round end.",
            },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.Leads("edge", carriesOn: null),
        Evaluate = i =>
        {
            var edge = i.Edges("edge");
            try
            {
                return new SketchValue(SketchShapes.FullRound(edge.Edges, edge.Of, ((BooleanValue)i["hollow"]).Boolean)) { Frame = edge.Frame };
            }
            catch (Refused refused)
            {
                return ErrorValue.Of(refused) with { Input = "edge" };
            }
        },
        Export = e => $"SketchShapes.FullRound({e["edge"]}, {e.Of("edge")}, hollow: {e["hollow"]})",
    };

    // A shape made of a sketch on the sketch's own plane, its refusals said of the sketch.
    private static Value Shaped(Inputs i, string input, Func<Sketch, Kerf.Geometry.Frame3D?, Sketch> make)
    {
        var given = (SketchValue)i[input];
        try
        {
            return new SketchValue(make(given.Sketch, given.Frame)) { Frame = given.Frame };
        }
        catch (Refused refused)
        {
            return ErrorValue.Of(refused) with { Input = input };
        }
    }
}
