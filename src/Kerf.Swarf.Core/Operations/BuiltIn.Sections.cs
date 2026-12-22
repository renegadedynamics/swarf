using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

// What makes a sketch of a solid: the cut a plane makes through it, and what is seen of it from a plane.
public static partial class BuiltIn
{
    private static IEnumerable<Operation> SketchesOfSolids() => [Section(), Project()];

    /// <summary>
    /// Section: the cut a plane makes through a solid, as a sketch on that plane (<see cref="Sections"/> holds the rules,
    /// which the exported code runs too). It reads its solid and makes something new, so it has a lead and no base: the
    /// solid goes on to what is below as it was.
    /// </summary>
    private static Operation Section() => new()
    {
        Id = "sketch.section", DisplayName = "Section", Category = "Sketches", Icon = "scan-line", NameStem = "section",
        Documentation = "Cuts a solid with a plane and gives the cut as a sketch on that plane, to extrude, offset or measure. The solid itself isn't " +
                        "changed (Split cuts it in two). A hole the plane goes through is a hole in the sketch, and each body it cuts is a face. A new " +
                        "Section's plane starts through the middle of the solid.",
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "cut through", MeshAsSolid = true, Documentation = "The solid to cut through. It isn't changed." },
            PlaneInput("plane", "Plane", "XY") with
            {
                Documentation = "The plane that cuts it, and that the sketch lies on: XY, XZ or YZ, moved along its normal if need be (XY + 5 mm), a " +
                                "plane node, or a flat face. A new node's starts through the middle of the solid.",
                StartsThroughMiddle = true,
                PassesWarnings = true, // its warnings are the section's, which stands on it
            },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.Leads("shape", carriesOn: null),
        Evaluate = i =>
        {
            var plane = (PlaneValue)i["plane"];
            try
            {
                var (sketch, warning) = Sections.Across(i.Part("shape"), plane.Plane);
                return new SketchValue(sketch)
                {
                    Frame = plane.Plane,
                    Warnings = [.. warning is null ? Array.Empty<Notice>() : [new Notice(Sections.AlongAFace, warning) { Try = "Move the plane a little to one side of the face." }], .. plane.Warnings],
                };
            }
            catch (Refused refused)
            {
                return ErrorValue.Of(refused) with { Input = "plane" };
            }
        },
        Export = e => $"Sections.Section({e["shape"]}, {e["plane"]})",
    };

    private const string OfShape = "shape", OfFaces = "faces", OfEdges = "edges", Filled = "outline", Lines = "lines";

    /// <summary>
    /// Project: a solid, or faces or edges picked on one, seen straight on from a plane, as a sketch on it
    /// (<see cref="Projections"/>).
    /// </summary>
    private static Operation Project() => new()
    {
        Id = "sketch.project", DisplayName = "Project", Category = "Sketches", Icon = "arrow-down", NameStem = "projection",
        Documentation = "Draws a solid, or faces or edges picked on it, on a plane, as they are seen looking straight at that plane. The outline is " +
                        "filled, to extrude (a tray to fit a part, a gasket from a face); or it is every line, to draw from or sweep along. How far " +
                        "the solid is from the plane, and on which side, makes no difference.",
        Parameters =
        [
            ChoiceOf("of", "Project", [new(OfShape, "The whole solid"), new(OfFaces, "Faces"), new(OfEdges, "Edges")], OfShape) with
            {
                Documentation = "What is drawn on the plane: all of a solid, or only the faces or the edges you pick.",
            },
            Solid("shape", "Shape") with
            {
                Verb = "project", OnlyWhen = new UsedWhen("of", [OfShape]), Documentation = "The solid to draw on the plane. It isn't changed.",
            },
            new Parameter("faces", "Faces", ValueKind.Faces)
            {
                OnlyWhen = new UsedWhen("of", [OfFaces]), OfSolid = true, Picking = "to project",
                Documentation = "The faces to draw on the plane, picked in the view.",
                WhenMissing = "Choose A selector for its Faces, then click the faces to project in the view.",
            },
            new Parameter("edges", "Edges", ValueKind.Edges)
            {
                OnlyWhen = new UsedWhen("of", [OfEdges]), OfSolid = true, Picking = "to project",
                Documentation = "The edges to draw on the plane, picked in the view.",
                WhenMissing = "Choose A selector for its Edges, then click the edges to project in the view.",
            },
            PlaneInput("plane", "Plane", "XY") with
            {
                Documentation = "The plane it is seen from, and that the sketch lies on: XY, XZ or YZ, moved along its normal if need be, a plane " +
                                "node, or a flat face.",
                PassesWarnings = true,
            },
            ChoiceOf("gives", "Gives", [new(Filled, "Filled outline"), new(Lines, "Lines")], Filled) with
            {
                Documentation = "The filled outline is the shadow: a hole shows only where you can see right through. Edges must close into an outline to " +
                                "be filled, and a closed one inside another is a hole. Lines are every edge, those hidden behind the solid too, and " +
                                "where a curved face turns out of sight; an edge seen end on is left out.",
            },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.Leads("shape", carriesOn: null),
        Evaluate = i =>
        {
            var plane = (PlaneValue)i["plane"];
            object given = i.Choice("of") switch
            {
                OfFaces => i.Faces("faces").Faces,
                OfEdges => i.Edges("edges").Edges,
                _ => i.Part("shape"),
            };
            try
            {
                var (sketch, warnings) = Projections.Seen(given, plane.Plane, filled: i.Choice("gives") == Filled);
                return OnPlane(new SketchValue(sketch) { Warnings = [.. warnings.Select(w => new Notice(w.Code, w.Said))] }, plane);
            }
            catch (Refused refused)
            {
                return ErrorValue.Of(refused);
            }
        },
        Export = e =>
        {
            var given = (e.Literal("of") as ChoiceValue)?.Choice ?? OfShape; // each choice is its input's name
            var filled = (e.Literal("gives") as ChoiceValue)?.Choice != Lines;
            return $"Projections.Project({e[given]}, {e["plane"]}, filled: {(filled ? "true" : "false")})";
        },
    };
}
