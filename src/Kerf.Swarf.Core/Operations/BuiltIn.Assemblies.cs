using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The Assembly and its Parts (docs/assemblies.md; step 16 of docs/kerf-features.md). A Part works out its shape in its place
/// from its own inputs, so moving one part works out, and draws, that one alone; the assembly, run by the evaluator as a block,
/// takes them in order and says which is grounded and which are alike.
/// </summary>
public static partial class BuiltIn
{
    /// <summary>The category the Assembly and the Part are listed under.</summary>
    public const string AssembliesCategory = "Assembly";

    /// <summary>The keys of a Part's Colour, and the codes of what is wrong with a part.</summary>
    public const string AutomaticColour = "automatic", CustomColour = "custom", BadColour = "swarf.bad-colour", TwoGrounded = "swarf.two-grounded",
                        EmptyAssembly = "swarf.empty-assembly", SamePlace = "swarf.parts-in-one-place", LaterShape = "swarf.part-shape-changed";

    private static IEnumerable<Operation> Assemblies()
    {
        yield return new Operation
        {
            Id = Flow.Assembly, DisplayName = "Assembly", Category = AssembliesCategory, Icon = "layout-grid", NameStem = "assembly",
            Documentation = "Puts parts together, each a shape in its place: a box, its lid and the pins between them. Each Part in it names a shape made " +
                            "above, so one shape can be placed many times. The parts stay apart, each with its own name and colour, in the view and in a " +
                            "STEP, a 3MF and a glTF. It warns of parts that overlap.",
            Parameters = [],
            Output = ValueKind.Assembly,
            Chain = Chain.None,
            Evaluate = _ => throw new InvalidOperationException("An Assembly is run by the evaluator, as a block."),
            Export = _ => throw new InvalidOperationException("An Assembly is exported as statements, not an expression."),
        };
        yield return new Operation
        {
            Id = Flow.Part, DisplayName = "Part", Category = AssembliesCategory, Icon = "box", NameStem = "part",
            Documentation = "One part of an assembly: a shape made above it, in its place. It is turned first, about an axis through the assembly's origin, " +
                            "then offset; with neither, it is where it was drawn. The same shape may be in as many parts as there are of it. " + Turning,
            Parameters =
            [
                new Parameter("shape", "Shape", ValueKind.Part)
                {
                    AlsoAccepts = [ValueKind.Mesh], Verb = "place",
                    WhenMissing = "Choose the shape it places: a solid or a mesh made above the assembly.",
                    Instead = InsteadOfPart,
                    Documentation = "The solid or the mesh it places, made above the assembly. A solid of several bodies is one part.",
                },
                new Parameter("offset", "Offset", ValueKind.Vector)
                {
                    Default = new VectorValue(0, 0, 0), Grips = GripsOf.PartOffset,
                    Documentation = "How far it goes along X, Y and Z from where it was drawn, after it is turned.",
                },
                AxisInput("axis", "Axis", "Z") with
                {
                    Documentation = "The axis it turns about: X, Y or Z through the assembly's origin, an axis node, a straight edge or a round face, where that was drawn.",
                },
                new Parameter("angle", "Angle", ValueKind.Number)
                {
                    Dimension = Dimension.Angle, Default = new NumberValue(0, Dimension.Angle), Grips = GripsOf.PartTurn,
                    Documentation = "How far it turns, before it is offset: positive is anticlockwise, seen from the axis's tip; negative, the other way.",
                },
                new Parameter("grounded", "Grounded", ValueKind.Boolean)
                {
                    Default = new BooleanValue(false),
                    Documentation = "Whether this is the part that stays still, which the others move about (in an exploded view). Where no part says so, the first does.",
                },
                ChoiceOf("colour", "Colour", [new(AutomaticColour, "Automatic"), new(CustomColour, "Custom")], AutomaticColour) with
                {
                    Documentation = "Automatic gives each different shape a colour, so parts of one shape have one; Custom is a colour of its own. The files carry it too.",
                },
                new Parameter("custom", "Custom colour", ValueKind.Text)
                {
                    Default = new TextValue("#4a90d9"), OnlyWhen = new UsedWhen("colour", [CustomColour]),
                    Documentation = "The colour, as # and six figures: #d94a4a is a red. Two each for red, green and blue, from 00 to ff.",
                },
                new Parameter("overlaps", "Meant to overlap", ValueKind.Text)
                {
                    Default = new TextValue(""),
                    Documentation = "The other parts this one is meant to overlap, by name, with commas between them: the hole a pin is pressed into, or what a plain " +
                                    "rod standing in for a thread is screwed into. Any other two parts that overlap are warned of.",
                },
            ],
            Output = ValueKind.Placed,
            // The shape a new part places is the nearest above it; what it gives is that shape in its place, never a new
            // version of it, so nothing goes on from a part.
            Chain = Chain.Leads("shape", carriesOn: null),
            Evaluate = PlacedOf,
            Export = PlacedCode,
        };
        yield return JointFrame();
        yield return Bill();
    }

    /// <summary>The Bill of materials.</summary>
    public const string BillId = "asm.bom";

    private static Operation Bill() => new()
    {
        Id = BillId, DisplayName = "Bill of materials", Category = AssembliesCategory, Icon = "file-text", NameStem = "bill",
        Documentation = "Counts an assembly's parts: each kind, how many there are, its volume and its size as it was drawn, to read or to export as CSV for a " +
                        "spreadsheet. Parts are one kind where they place the same shape, called the same, in the same colour, however each is turned. A mirrored " +
                        "copy is another kind, and so is a second drawing of the same thing, which it points out.",
        Parameters =
        [
            new Parameter("assembly", "Assembly", ValueKind.Assembly)
            {
                Verb = "count", WhenMissing = "Choose the assembly whose parts it counts.",
                Documentation = "The assembly whose parts are counted. Parts that are suppressed aren't, and it says which.",
            },
        ],
        Output = ValueKind.Bill,
        Chain = Chain.Leads("assembly", carriesOn: null),
        Evaluate = i => Counted((AssemblyValue)i["assembly"]),
        Export = e => FormattableString.Invariant($"Bills.Of({e["assembly"]}, \"{e.Length.Key}\", {e.Length.Size})"),
    };

    private static BillValue Counted(AssemblyValue assembly)
    {
        var shapes = assembly.Parts.GroupBy(p => AssemblyValue.ShownOf(p.Placed.Shape)).ToDictionary(g => g.Key, g => g.First().Placed.Shape);
        var rows = Bills.Count(assembly.Parts.Select(p => new Bills.Item(p.Name, p.ShapeName, p.Kind, p.Colour, AssemblyValue.ShownOf(p.Placed.Shape))), shape => Measured(shapes[shape]));
        var twice = assembly.Overlaps.Where(o => o.Together).SelectMany(o => new[] { o.A, o.B }).Distinct().Order().Select(p => assembly.Parts[p].Name).ToList();
        return new BillValue(rows)
        {
            Warnings = [.. Bills.Say(rows, [.. assembly.LeftOut], twice).Select(s => new Notice(s.Code, s.Said) { Note = s.Code is Bills.LeftOut or Bills.Alike })],
        };
    }

    // A shape as it was drawn: its volume as Swarf shows every one, a mesh's by its triangles, where they enclose one.
    private static Bills.Measure Measured(Value shape)
    {
        if (shape is MeshValue mesh)
        {
            var (from, to) = mesh.Mesh.Box;
            return new Bills.Measure(mesh.Health.Volume, true, (to.X - from.X, to.Y - from.Y, to.Z - from.Z));
        }

        var solid = AssemblyValue.ShownOf(shape);
        var volume = Volumes.ForDecision(solid)[0];
        return new Bills.Measure(volume.Failed ? null : volume.Value, volume.Confirmed, Boxes.Of(solid).TryGet(out var box) ? (box.Maximum.X - box.Minimum.X, box.Maximum.Y - box.Minimum.Y, box.Maximum.Z - box.Minimum.Z) : null);
    }

    // What to do with what isn't one solid, in a part's own terms.
    private static string? InsteadOfPart(ValueKind kind) => kind switch
    {
        ValueKind.List => "Add a part for each item of the list: the first is item 0.",
        ValueKind.Sketch => "Extrude or revolve the sketch, and give the part the solid that makes.",
        ValueKind.Curve => "Sweep a profile along the curve, and give the part the solid that makes.",
        ValueKind.Surface => "Thicken the surface, and give the part the solid that makes.",
        ValueKind.Assembly => "An assembly can't go in another yet: add a part for each of its shapes.",
        _ => null,
    };

    private static Value PlacedOf(Inputs i)
    {
        string? colour = null;
        if (i.Choice("colour") == CustomColour)
        {
            colour = i.Text("custom").Trim().ToLowerInvariant();
            if (PartColours.Read(colour) is null)
            {
                return new ErrorValue(BadColour, $"\"{i.Text("custom")}\" isn't a colour.")
                {
                    Try = "Write it as # and six figures from 0 to 9 and a to f, two each for red, green and blue: #d94a4a is a red.", Input = "custom",
                };
            }
        }

        var (offset, axis, angle) = (i.Vector("offset"), i.Axis("axis"), i.Number("angle"));
        var place = PlaceOf(offset.ToVector(), axis, angle);
        // Where it was drawn, it is the very shape, so nothing is made or drawn again.
        var stays = offset is { X: 0, Y: 0, Z: 0 } && angle == 0;
        Value placed = (stays, i["shape"]) switch
        {
            (true, var shape) => shape,
            (_, MeshValue mesh) => MeshPlaced(mesh, s => place * s, p => Imports.MeshCheck.Moved(
                Imports.MeshCheck.Turned(p, axis.Origin.X, axis.Origin.Y, axis.Origin.Z, axis.Direction.X, axis.Direction.Y, axis.Direction.Z, angle), offset.X, offset.Y, offset.Z)),
            (_, PartValue solid) => new PartValue((Part)(place * solid.Part)),
            var (_, other) => throw new InvalidOperationException($"A part places a solid or a mesh, not {other.Kind}."),
        };
        return new PlacedValue(i["shape"], place, placed, ((BooleanValue)i["grounded"]).Boolean, colour) { Offset = offset, Axis = (AxisValue)i["axis"], Angle = angle, Meant = i.Text("overlaps").Trim() };
    }

    // The same as C#: the shape turned and offset, by its name and in its colour, as the files have it. A colour the program works out
    // is read as it runs, and one that isn't a colour is refused there.
    private static string PlacedCode(ExportInputs e)
    {
        var (name, automatic) = e.InAssembly ?? throw new Export.ExportException(Export.ExportException.Unwritten, "A part goes only in an assembly.");
        // Only what moves it: no turn of 0, nor an offset of nothing, where they are written in.
        var offset = e["offset"] is "new Vector3D(0.0, 0.0, 0.0)" ? null : $"Placement.Translation({e["offset"]})";
        var turn = e.Literal("angle") is NumberValue { Number: 0 } ? null : $"{e["axis"]}, Angle.FromDegrees({e["angle"]})";
        var shape = e["shape"];
        if (e.Kind("shape") == ValueKind.Mesh)
        {
            // A mesh is one of its faces of triangles, and is turned and moved as its nodes turn and move one.
            shape = turn is null ? shape : $"{shape}.Rotated({turn})";
            shape = $"new Assembly((Shape){(offset is null ? shape : $"({offset} * {shape})")}.Face)";
        }
        else if (offset is not null || turn is not null)
        {
            shape = $"({string.Join(" * ", new[] { offset, turn is null ? null : $"Placement.Rotation({turn})", shape }.OfType<string>())})";
        }

        var colour = e.Literal("colour") is ChoiceValue { Choice: CustomColour }
            ? e.Literal("custom") is TextValue { Text: var own }
                ? PartColours.Read(own.Trim()) is { } read ? ColourCode(read)
                    : throw new Export.ExportException(BadColour, $"{name}: \"{own}\" isn't a colour.")
                : throw new Export.ExportException(Export.ExportException.Unwritten, $"{name}: its Custom colour is worked out, and the C# export writes only one written in.")
            : ColourCode(PartColours.Read(automatic)!.Value);
        return $"{shape}.WithLabel({Results.String(name)}).WithColor({colour})";
    }

    // By its six figures, as it is written in the node.
    private static string ColourCode((float Red, float Green, float Blue) c) =>
        FormattableString.Invariant($"new Color({(int)MathF.Round(c.Red * 255)} / 255.0, {(int)MathF.Round(c.Green * 255)} / 255.0, {(int)MathF.Round(c.Blue * 255)} / 255.0)");

    /// <summary>Where a part goes: turned about its axis, then offset. Kerf's own sums, as the exported code does them.</summary>
    internal static Placement PlaceOf(Vector3D offset, Axis3D axis, double degrees) =>
        Placement.Translation(offset) * Placement.Rotation(axis, Angle.FromDegrees(degrees));
}
