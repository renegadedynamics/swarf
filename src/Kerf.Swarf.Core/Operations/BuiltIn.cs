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
/// the same Kerf.Modeling call (C9), so the C# gives the sheet's result.
/// </summary>
public static partial class BuiltIn
{
    // Before All: static fields are set in the order written, and All's operations use these.
    private static readonly string[] Axes = ["X", "Y", "Z"];

    public static IReadOnlyList<Operation> All { get; } =
    [
        Number(), Box(), Cylinder(), Sphere(), Move(), Rotate(), Union(), Cut(), Intersect(), Fillet(), Chamfer(),
        Extrude(), Edges(), Faces(), .. Sketches(), .. Program(), .. Flow.All(),
    ];

    // Parameters, briefly.
    private static Parameter Length(string name, string display, double @default) =>
        new(name, display, ValueKind.Number)
        {
            Dimension = Dimension.Length, Default = new NumberValue(@default, Dimension.Length), Minimum = 0, MinimumExclusive = true,
        };

    private static Parameter Solid(string name, string display, bool above) => new(name, display, ValueKind.Part) { TakesAbove = above };

    private static Parameter ChoiceOf(string name, string display, string[] choices, string @default) =>
        new(name, display, ValueKind.Choice) { Choices = choices, Default = new ChoiceValue(@default) };

    private static Axis AxisOf(string name) => name switch
    {
        "X" => Axis.X,
        "Y" => Axis.Y,
        "Z" => Axis.Z,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Not an axis."),
    };

    // ----- Values

    private static Operation Number() => new()
    {
        Id = "value.number", DisplayName = "Number", Category = "Values", Icon = "hash", NameStem = "number",
        Documentation = "A number, with its unit: a length, an angle, or a plain number. Name it to use it in other rows.",
        Parameters = [new Parameter("value", "Value", ValueKind.Number) { Default = new NumberValue(10, Dimension.Length) }],
        Output = ValueKind.Number,
        Evaluate = i => i["value"],
        Export = e => e["value"],
    };

    // ----- Primitives (centred on the origin, as Kerf's are)

    private static Operation Box() => new()
    {
        Id = "part.box", DisplayName = "Box", Category = "Primitives", Icon = "box", NameStem = "box",
        Documentation = "A box centred on the origin.",
        Parameters = [Length("length", "Length", 10), Length("width", "Width", 10), Length("height", "Height", 10)],
        Output = ValueKind.Part,
        Evaluate = i => new PartValue(new Box(i.Number("length"), i.Number("width"), i.Number("height"))),
        Export = e => $"new Box({e["length"]}, {e["width"]}, {e["height"]})",
    };

    private static Operation Cylinder() => new()
    {
        Id = "part.cylinder", DisplayName = "Cylinder", Category = "Primitives", Icon = "cylinder", NameStem = "cylinder",
        Documentation = "A cylinder along Z, centred on the origin.",
        Parameters = [Length("radius", "Radius", 5), Length("height", "Height", 10)],
        Output = ValueKind.Part,
        Evaluate = i => new PartValue(new Cylinder(i.Number("radius"), i.Number("height"))),
        Export = e => $"new Cylinder({e["radius"]}, {e["height"]})",
    };

    private static Operation Sphere() => new()
    {
        Id = "part.sphere", DisplayName = "Sphere", Category = "Primitives", Icon = "circle", NameStem = "sphere",
        Documentation = "A sphere centred on the origin.",
        Parameters = [Length("radius", "Radius", 5)],
        Output = ValueKind.Part,
        Evaluate = i => new PartValue(new Sphere(i.Number("radius"))),
        Export = e => $"new Sphere({e["radius"]})",
    };

    // ----- Placing

    private static Operation Move() => new()
    {
        Id = "op.move", DisplayName = "Move", Category = "Placing", Icon = "move", NameStem = "moved",
        Documentation = "Moves a solid by an offset.",
        Parameters =
        [
            Solid("shape", "Shape", above: true),
            new Parameter("offset", "Offset", ValueKind.Vector) { Default = new VectorValue(10, 0, 0) },
        ],
        Output = ValueKind.Part,
        Evaluate = i =>
        {
            var o = i.Vector("offset");
            return new PartValue(new Location(o.ToVector()) * i.Part("shape"));
        },
        Export = e => $"new Location({e["offset"]}) * {e["shape"]}",
    };

    private static Operation Rotate() => new()
    {
        Id = "op.rotate", DisplayName = "Rotate", Category = "Placing", Icon = "rotate-3d", NameStem = "rotated",
        Documentation = "Rotates a solid about an axis through the origin.",
        Parameters =
        [
            Solid("shape", "Shape", above: true),
            ChoiceOf("axis", "Axis", Axes, "Z"),
            new Parameter("angle", "Angle", ValueKind.Number) { Dimension = Dimension.Angle, Default = new NumberValue(90, Dimension.Angle) },
        ],
        Output = ValueKind.Part,
        Evaluate = i => new PartValue(i.Part("shape").Rotate(AxisOf(i.Choice("axis")), i.Number("angle"))),
        Export = e => $"{e["shape"]}.Rotate(Axis.{e["axis"]}, {e["angle"]})",
    };

    // ----- Booleans

    private static Operation Boolean(string id, string display, string icon, string stem, string documentation,
                                     Func<Part, Part, Result<Part>> apply, string method) => new()
    {
        Id = id, DisplayName = display, Category = "Booleans", Icon = icon, NameStem = stem, Documentation = documentation,
        Parameters = [Solid("shape", "Shape", above: true), Solid("tool", "Tool", above: false)],
        Output = ValueKind.Part,
        Evaluate = i => Checked(id, i.Part("shape"), i.Part("tool"), Results.From(apply(i.Part("shape"), i.Part("tool")))),
        Export = e => $"{e["shape"]}.{method}({e["tool"]}).Value",
    };

    /// <summary>
    /// A Boolean that did nothing a maker would mean is right but worth a look (loud, not wrong): a cut that removed
    /// nothing, an intersection with nothing in common, a union of solids that don't touch. Often the tool is the
    /// wrong row, or in the wrong place.
    /// </summary>
    private static Value Checked(string id, Part shape, Part tool, Value result)
    {
        if (result is not PartValue { Part: var part })
        {
            return result;
        }

        static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b));
        var warning = id switch
        {
            "op.cut" when Same(part.Volume, shape.Volume) =>
                "The tool doesn't touch the shape: nothing was cut. Is the tool the right row, in the right place?",
            "op.intersect" when Same(part.Volume, 0) =>
                "The shape and the tool have nothing in common: the result is empty.",
            "op.union" when part.Solids().Count > Math.Max(shape.Solids().Count, tool.Solids().Count) && part.Solids().Count > 1 =>
                $"The tool doesn't touch the shape: the result is {part.Solids().Count} separate solids.",
            _ => null,
        };
        return warning is null ? result : result with { Warnings = [warning] };
    }

    private static Operation Union() => Boolean("op.union", "Union", "squares-unite", "union",
        "Joins the tool to the shape.", (a, b) => a.Add(b), "Add");

    private static Operation Cut() => Boolean("op.cut", "Cut", "squares-subtract", "cut",
        "Cuts the tool from the shape.", (a, b) => a.Subtract(b), "Subtract");

    private static Operation Intersect() => Boolean("op.intersect", "Intersect", "squares-intersect", "intersection",
        "Keeps what the shape and the tool share.", (a, b) => a.Common(b), "Common");

    // ----- Features

    private static Operation Fillet() => new()
    {
        Id = "op.fillet", DisplayName = "Fillet", Category = "Features", Icon = "squircle", NameStem = "fillet",
        Documentation = "Rounds edges of a solid.",
        Parameters = [Solid("shape", "Shape", above: true), new Parameter("edges", "Edges", ValueKind.Edges), Length("radius", "Radius", 1)],
        Output = ValueKind.Part,
        Evaluate = i => Results.From(Kerf.Modeling.Operations.Fillet(i.Part("shape"), i.Edges("edges").Edges, i.Number("radius"))),
        Export = e => $"Fillet({e["shape"]}, {e["edges"]}, {e["radius"]}).Value",
    };

    private static Operation Chamfer() => new()
    {
        Id = "op.chamfer", DisplayName = "Chamfer", Category = "Features", Icon = "diamond", NameStem = "chamfer",
        Documentation = "Bevels edges of a solid.",
        Parameters = [Solid("shape", "Shape", above: true), new Parameter("edges", "Edges", ValueKind.Edges), Length("length", "Length", 1)],
        Output = ValueKind.Part,
        Evaluate = i => Results.From(Kerf.Modeling.Operations.Chamfer(i.Part("shape"), i.Edges("edges").Edges, i.Number("length"))),
        Export = e => $"Chamfer({e["shape"]}, {e["edges"]}, {e["length"]}).Value",
    };

    private static Operation Extrude() => new()
    {
        Id = "op.extrude", DisplayName = "Extrude", Category = "Features", Icon = "arrow-up-from-line", NameStem = "extrusion",
        Documentation = "Extrudes faces along their normals into a new solid; join it to the shape with Union.",
        Parameters = [new Parameter("faces", "Faces", ValueKind.Faces) { TakesAbove = true }, Length("distance", "Distance", 5)],
        Output = ValueKind.Part,
        Evaluate = i => Results.From(Kerf.Modeling.Operations.Extrude(i.Faces("faces").Faces, i.Number("distance"))),
        Export = e => $"Extrude({e["faces"]}, {e["distance"]}).Value",
    };

    // ----- Selectors (C14): Kerf.Modeling's selector language, kept as its own text, so they export as written

    /// <summary>The selectors' version: 2 keeps the steps as Kerf's text; version 1 had four fixed choices
    /// (<see cref="Files.Migrations"/> upgrades it).</summary>
    public const int SelectorVersion = 2;

    private static Operation Edges() => Selector("select.edges", "Edges", "edges", SelectorOf.Edges, ValueKind.Edges);

    private static Operation Faces() => Selector("select.faces", "Faces", "faces", SelectorOf.Faces, ValueKind.Faces);

    private static Operation Selector(string id, string display, string stem, SelectorOf of, ValueKind output) => new()
    {
        Id = id, Version = SelectorVersion, DisplayName = display, Category = "Selectors", Icon = "mouse-pointer-click", NameStem = stem,
        Documentation = $"Selects {display.ToLowerInvariant()} of a solid or a sketch, step by step: by geometry type, by the axis they are " +
                        "parallel to, by grouping along an axis or by a measure and taking one group. No steps selects them all.",
        Parameters =
        [
            Solid("shape", "Shape", above: true) with { AlsoAccepts = [ValueKind.Sketch] },
            new Parameter("steps", "Steps", ValueKind.Text) { Default = new TextValue(""), Documentation = "Kerf's selector steps, as C# writes them." },
            new Parameter("fingerprint", "Fingerprint", ValueKind.Text)
            {
                Default = new TextValue(""),
                Documentation = "What it selected when it was made; a large difference later is a warning (C14).",
            },
        ],
        Output = output,
        Evaluate = i => Select(i.Shape("shape"), i.Text("steps"), i.Text("fingerprint"), of),
        Export = e => e.Literal("steps") is TextValue steps
            ? SelectorSteps.Parse(steps.Text).CSharp(e["shape"], of)
            : throw new InvalidOperationException("A selector's steps must be written in the row."),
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
            return new ErrorValue("swarf.bad-selector", e.Message);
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
                return new ErrorValue("swarf.selects-nothing", $"These {what} are none: the selector selects nothing.");
            }

            var warnings = new List<string>();
            if (steps.Numbers is { } numbers)
            {
                warnings.Add($"Picked by number ({what[..^1]} {string.Join(", ", numbers)}): after a change above, the numbers can mean other {what}. A selector is safer.");
            }

            if (Fingerprint.Parse(fingerprint) is { } then && then.Differences(now, what) is { } difference)
            {
                warnings.Add(difference);
            }

            return value with { Warnings = warnings };
        }
        catch (SelectorException e)
        {
            return new ErrorValue("swarf.bad-selector", e.Message);
        }
    }
}
