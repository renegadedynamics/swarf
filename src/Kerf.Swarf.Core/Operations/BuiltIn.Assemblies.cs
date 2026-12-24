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
                        EmptyAssembly = "swarf.empty-assembly", SamePlace = "swarf.parts-in-one-place", LaterShape = "swarf.part-shape-changed",
                        InItself = "swarf.assembly-in-itself", PartNames = "swarf.assembly-names";

    private static IEnumerable<Operation> Assemblies()
    {
        yield return new Operation
        {
            Id = Flow.Assembly, DisplayName = "Assembly", Category = AssembliesCategory, Icon = "layout-grid", NameStem = "assembly",
            Documentation = "Puts parts together, each a shape in its place: a box, its lid and the pins between them. Each Part in it names a shape made " +
                            "above, so one shape can be placed many times. The parts stay apart, each with its own name and colour, in the view and in a " +
                            "STEP, a 3MF and a glTF, and it warns of those that overlap. A part may place another assembly made above, which goes in as one rigid thing.",
            Parameters = [],
            Output = ValueKind.Assembly,
            Chain = Chain.None,
            Evaluate = _ => throw new InvalidOperationException("An Assembly is run by the evaluator, as a block."),
            Export = _ => throw new InvalidOperationException("An Assembly is exported as statements, not an expression."),
        };
        yield return new Operation
        {
            Id = Flow.Part, DisplayName = "Part", Category = AssembliesCategory, Icon = "box", NameStem = "part",
            Documentation = "One part of an assembly: a shape made above it, or another assembly, in its place. It is fixed by its own Offset and Angle, or placed by joints that hold it to other parts. " +
                            "A fixed part is turned first, about an axis through the assembly's origin, " +
                            "then offset; with neither, it is where it was drawn. The same shape may be in as many parts as there are of it. " + Turning,
            Parameters =
            [
                new Parameter("shape", "Shape", ValueKind.Part)
                {
                    AlsoAccepts = [ValueKind.Mesh, ValueKind.Assembly], Verb = "place",
                    WhenMissing = "Choose the shape it places: a solid, a mesh or another assembly, made above this one.",
                    Instead = InsteadOfPart,
                    Documentation = "The solid, the mesh or the other assembly it places, made above this one. A solid of several bodies is one part; an assembly goes in whole, held together by its own joints.",
                },
                ChoiceOf("placed-by", "Placed by", [new(FixedPart, "Offset and turn"), new(JointedPart, "Joints")], FixedPart) with
                {
                    Documentation = "What puts it where it is. Offset and turn: its own figures, and it stays there. Joints: the joints that reach it from a part that is fixed; " +
                                    "its own Offset and Angle are then kept and not used.",
                },
                new Parameter("offset", "Offset", ValueKind.Vector)
                {
                    Default = new VectorValue(0, 0, 0), Grips = GripsOf.PartOffset, OnlyWhen = Fixed,
                    Documentation = "How far it goes along X, Y and Z from where it was drawn, after it is turned.",
                },
                AxisInput("axis", "Axis", "Z") with
                {
                    OnlyWhen = Fixed,
                    Documentation = "The axis it turns about: X, Y or Z through the assembly's origin, an axis node, a straight edge or a round face, where that was drawn.",
                },
                new Parameter("angle", "Angle", ValueKind.Number)
                {
                    Dimension = Dimension.Angle, Default = new NumberValue(0, Dimension.Angle), Grips = GripsOf.PartTurn, OnlyWhen = Fixed,
                    Documentation = "How far it turns, before it is offset: positive is anticlockwise, seen from the axis's tip; negative, the other way.",
                },
                new Parameter("grounded", "Grounded", ValueKind.Boolean)
                {
                    Default = new BooleanValue(false),
                    Documentation = "Whether this is the part that stays still, which the others move about (in an exploded view). Where no part says so, the first that is fixed does. A part placed by joints can't be.",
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
        yield return Joint();
        yield return Bill();
    }

    /// <summary>The Bill of materials.</summary>
    public const string BillId = "asm.bom";

    /// <summary>What is said of an assembly with nothing in it, in the graph and in a program: that it has no parts, or that each is <paramref name="off"/>.</summary>
    public static string EmptyWords(bool off) =>
        off ? "Every part of it is suppressed, or its shape is, so there is nothing to show or export." : "It has no parts yet, so there is nothing to show or export.";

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

    // Every shape in it, however deep: an assembly in it is no part to make, and what is in it is.
    private static BillValue Counted(AssemblyValue assembly)
    {
        var parts = assembly.Every.Select(l => l.Part).ToList();
        var shapes = parts.GroupBy(p => AssemblyValue.ShownOf(p.Placed.Shape)).ToDictionary(g => g.Key, g => g.First().Placed.Shape);
        var rows = Bills.Count(parts.Select(p => new Bills.Item(p.Name, p.ShapeName, p.Kind, p.Colour, AssemblyValue.ShownOf(p.Placed.Shape))), shape => Measured(shapes[shape]));
        var twice = parts.GroupBy(p => (p.Kind, AssemblyValue.Where(p.Placed))).Where(g => g.Count() > 1).SelectMany(g => g).ToHashSet() is var many ? parts.Where(many.Contains).Select(p => p.Name).ToList() : [];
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

    /// <summary>The keys of a Part's Placed by.</summary>
    public const string FixedPart = "offset", JointedPart = "joints";

    // What only a fixed part has.
    private static UsedWhen Fixed => new("placed-by", [FixedPart]);

    // What to do with what isn't one solid, in a part's own terms.
    private static string? InsteadOfPart(ValueKind kind) => kind switch
    {
        ValueKind.List => "Add a part for each item of the list: the first is item 0.",
        ValueKind.Sketch => "Extrude or revolve the sketch, and give the part the solid that makes.",
        ValueKind.Curve => "Sweep a profile along the curve, and give the part the solid that makes.",
        ValueKind.Surface => "Thicken the surface, and give the part the solid that makes.",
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

        var grounded = ((BooleanValue)i["grounded"]).Boolean;
        if (i.Choice("placed-by") == JointedPart)
        {
            try
            {
                Joints.NotGrounded("It", grounded);
            }
            catch (Refused refused)
            {
                return RefusedAt(refused, "placed-by");
            }

            // Where it was drawn, until its assembly has worked out where its joints put it.
            return new PlacedValue(i["shape"], Placement.Identity, i["shape"], false, colour)
            {
                Offset = new VectorValue(0, 0, 0), Axis = new AxisValue(new Axis3D(new Point3D(0, 0, 0), new Direction3D(0, 0, 1))), Angle = 0, ByJoints = true,
            };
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
            var (_, other) => Held(other, place),
        };
        return new PlacedValue(i["shape"], place, placed, grounded, colour) { Offset = offset, Axis = (AxisValue)i["axis"], Angle = angle, Meant = i.Text("overlaps").Trim() };
    }

    /// <summary>A part's shape in a place: the very shape where that is where it was drawn; an assembly with all that is in it.</summary>
    internal static Value Held(Value shape, Placement place) => place.IsIdentity ? shape : shape switch
    {
        PartValue solid => new PartValue((Part)(place * solid.Part)),
        MeshValue mesh => MeshPlaced(mesh, s => place * s, p =>
        {
            var (points, to) = (new double[p.Length], RigidTransform.Of(place));
            for (var k = 0; k < p.Length; k += 3)
            {
                (points[k], points[k + 1], points[k + 2]) = to.Apply((p[k], p[k + 1], p[k + 2]));
            }

            return points;
        }),
        AssemblyValue assembly => assembly.MovedBy(place),
        _ => throw new InvalidOperationException($"A part places a solid, a mesh or an assembly, not {shape.Kind}."),
    };

    // The same as C#: the shape turned and offset, by its name and in its colour, as the files have it. A colour the program works out
    // is read as it runs, and one that isn't a colour is refused there.
    private static string PlacedCode(ExportInputs e)
    {
        var (name, automatic) = e.InAssembly ?? throw new Export.ExportException(Export.ExportException.Unwritten, "A part goes only in an assembly.");
        if (e.Literal("placed-by") is ChoiceValue { Choice: JointedPart })
        {
            return Look(e, name, automatic, $"({e.HeldAt ?? throw new Export.ExportException(Joints.NotHeld, $"{name} is placed by joints, and none is written for it.")} * {e["shape"]})");
        }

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

        return Look(e, name, automatic, shape);
    }

    // A shape in its place, by its part's name and in its colour.
    private static string Look(ExportInputs e, string name, string automatic, string shape)
    {
        var colour = e.Literal("colour") is ChoiceValue { Choice: CustomColour }
            ? e.Literal("custom") is TextValue { Text: var own }
                ? PartColours.Read(own.Trim()) is { } read ? ColourCode(read)
                    : throw new Export.ExportException(BadColour, $"{name}: \"{own}\" isn't a colour.")
                : throw new Export.ExportException(Export.ExportException.Unwritten, $"{name}: its Custom colour is worked out, and the C# export writes only one written in.")
            : ColourCode(PartColours.Read(automatic)!.Value);
        // An assembly's colours are its parts' own, but where the part paints all of it, or a shape has another colour among the rest here.
        if (e.Kind("shape") == ValueKind.Assembly || e.MayBeAssembly)
        {
            var custom = e.Literal("colour") is ChoiceValue { Choice: CustomColour };
            var painted = custom ? $"InnerParts.Painted({shape}, {colour})"
                : e.InnerColours is { } inner ? $"InnerParts.Painted({shape}, {string.Join(", ", inner.Select(c => ColourCode(PartColours.Read(c)!.Value)))})" : null;
            return painted is not null ? $"{painted}.WithLabel({Results.String(name)})"
                : e.MayBeAssembly ? $"InnerParts.Look({shape}, {Results.String(name)}, {colour})" : $"{shape}.WithLabel({Results.String(name)})";
        }

        return $"{shape}.WithLabel({Results.String(name)}).WithColor({colour})";
    }

    // By its six figures, as it is written in the node.
    private static string ColourCode((float Red, float Green, float Blue) c) =>
        FormattableString.Invariant($"new Color({(int)MathF.Round(c.Red * 255)} / 255.0, {(int)MathF.Round(c.Green * 255)} / 255.0, {(int)MathF.Round(c.Blue * 255)} / 255.0)");

    /// <summary>Where a part goes: turned about its axis, then offset. Kerf's own sums, as the exported code does them.</summary>
    internal static Placement PlaceOf(Vector3D offset, Axis3D axis, double degrees) =>
        Placement.Translation(offset) * Placement.Rotation(axis, Angle.FromDegrees(degrees));
}
