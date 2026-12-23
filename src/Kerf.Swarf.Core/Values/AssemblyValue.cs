using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Topology;
using Schematiq.Collections;
using Assembly = Kerf.Modeling.Assembly;

namespace Kerf.Swarf.Core.Values;

/// <summary>
/// A shape put in its place in an assembly: what a Part gives (step 16 of docs/kerf-features.md). Never a solid: it goes in
/// its assembly and nowhere else, refused by name everywhere (<see cref="Parameter.RefusesAssembly"/>), as a step worked on it
/// would work on a copy standing somewhere else than the shape the maker drew.
/// </summary>
/// <param name="Shape">What is placed, as its own node gave it: a solid (<see cref="PartValue"/>) or a mesh.</param>
/// <param name="Place">Where it goes: turned, then offset, from where it was drawn.</param>
/// <param name="Placed">The same shape there, of the same kind.</param>
/// <param name="Grounded">Whether the part says it is the grounded one.</param>
/// <param name="Colour">Its own colour, <c>#rrggbb</c>; null for the assembly's to give.</param>
public sealed record PlacedValue(Value Shape, Placement Place, Value Placed, bool Grounded, string? Colour) : Value
{
    public override ValueKind Kind => ValueKind.Placed;

    public override string Summary => $"placed part, {Shape.Summary}";

    /// <summary>How far it is offset, and how it is turned first, as the maker gave them.</summary>
    public required VectorValue Offset { get; init; }

    public required AxisValue Axis { get; init; }

    /// <summary>In degrees.</summary>
    public required double Angle { get; init; }

    /// <summary>The parts it is meant to overlap, by name, as the maker wrote them (<see cref="Clashes"/>); empty for none.</summary>
    public string Meant { get; init; } = "";

    /// <summary>What its shape is called ("hinge pin"), for a refusal of the part to name; null where it has no name. Never part of
    /// what the value is.</summary>
    public string? From { get; init; }

    /// <summary>Whether it stands where its shape was drawn.</summary>
    public bool AsDrawn => Offset is { X: 0, Y: 0, Z: 0 } && Angle == 0;

    /// <summary>The placed shape as the view shows it, a file is written from it and Check fit measures it.</summary>
    public ModelShape Shown => AssemblyValue.ShownOf(Placed);

    /// <summary>The threads its shape holds, where the placed part has them.</summary>
    public IReadOnlyList<ThreadMark> Threads => Shape is PartValue { Threads: { Count: > 0 } threads } ? [.. threads.Select(t => t.Moved(RigidTransform.Of(Place)))] : [];

    /// <summary>The nut traps its shape's hole made, where the placed part has them.</summary>
    public IReadOnlyList<NutPlace> NutTraps => Shape is PartValue { NutTraps: { Count: > 0 } traps } ? [.. traps.Select(t => t.Moved(RigidTransform.Of(Place)))] : [];

    // By the shape and the one placed copy made of it (made once for a shape and a place, as the evaluator keeps it), so a part
    // that hasn't moved is the same value and isn't drawn again.
    public bool Equals(PlacedValue? other) =>
        other is not null && Shape.Equals(other.Shape) && Placed.Equals(other.Placed) && Grounded == other.Grounded && Colour == other.Colour &&
        Offset.Equals(other.Offset) && Axis.Equals(other.Axis) && Angle == other.Angle && Meant == other.Meant;

    public override int GetHashCode() => HashCode.Combine(Shape, Placed, Grounded, Colour);
}

/// <summary>
/// A frame taken from a face or an edge of a part (C34; step 17 of docs/kerf-features.md): an origin, a Z and an X, in the part's shape
/// as it is drawn, so it goes wherever the part is put. No plane, though it has the same figures: a plane is somewhere in the model,
/// and this is somewhere on a part, so it goes in its assembly and nowhere else.
/// </summary>
/// <param name="Frame">The frame, in the part's shape as it is drawn. Always right-handed.</param>
public sealed record JointFrameValue(Frame3D Frame) : Value
{
    public override ValueKind Kind => ValueKind.JointFrame;

    public override string Summary => PartName is null ? "frame" : $"frame on {PartName}";

    /// <summary>The part it is taken from, and what that is called.</summary>
    public NodeId? Part { get; init; }

    public string? PartName { get; init; }

    /// <summary>Where that part is.</summary>
    public Placement Place { get; init; } = Placement.Identity;

    /// <summary>The frame where the part is, as the view marks it.</summary>
    public Frame3D Shown
    {
        get
        {
            var at = Place * Placement.FromFrame(Frame);
            return at.Frame;
        }
    }
}

/// <summary>One part of an assembly: the Part node, what it is called, and what it places.</summary>
/// <param name="Node">The Part node.</param>
/// <param name="Name">Its name, or what it is called where it has none ("part 2").</param>
/// <param name="Placed">What it gives.</param>
/// <param name="ShapeName">What its shape is called, as the maker wrote it ("hinge pin", "design.lid"), or null where it has no name.</param>
/// <param name="ShapeNode">The node that gives its shape, where one does; null for a shape made in place (a call written in it, a function's input).</param>
/// <param name="Kind">Which of the assembly's different shapes it is, from 0: two parts of one shape have one number.</param>
public sealed record AssemblyPart(NodeId Node, string Name, PlacedValue Placed, string? ShapeName, NodeId? ShapeNode, int Kind)
{
    /// <summary>Its colour, <c>#rrggbb</c>: its own, or the view's for its kind, so parts of one shape have one colour.</summary>
    public string Colour => Placed.Colour ?? PartColours.Of(Kind);
}

/// <summary>Two parts of an assembly that overlap, or that it couldn't be told of: their places among its parts, what they share, and whether
/// one says it is meant to.</summary>
public sealed record PartOverlap(int A, int B, Clashes.Shared Shared, bool Meant)
{
    /// <summary>Whether they are one shape in one place, which is said as that.</summary>
    public bool Together { get; init; }
}

/// <summary>
/// An assembly (docs/assemblies.md; step 16 of docs/kerf-features.md): parts, each a shape in its place, in order. It is what an
/// Assembly gives, a kind of its own: Kerf's <see cref="Kerf.Modeling.Assembly"/> is also how Swarf shows a mesh and a surface, so
/// nothing may tell an assembly by that. A List, a Group and a loop hold one; everything that works on a solid refuses it by name.
/// </summary>
public sealed record AssemblyValue(ISchematiqList<AssemblyPart> Parts) : Value
{
    public override ValueKind Kind => ValueKind.Assembly;

    public override string Summary => $"assembly, {Count(Parts.Count)}";

    /// <summary>The part that stays still, or null where none does (<see cref="WhyNotGrounded"/>).</summary>
    public NodeId? Grounded { get; init; }

    /// <summary>Why no part is grounded, where one would have been: it is suppressed. Null where a part is, or there is none.</summary>
    public string? WhyNotGrounded { get; init; }

    /// <summary>The parts it was made without, as they are suppressed or their shapes are, by name.</summary>
    public ISchematiqList<string> LeftOut { get; init; } = SchematiqList.Empty<string>();

    /// <summary>The pairs of parts that overlap, and those it couldn't be told of, whether or not they are meant to (<see cref="Clashes"/>). Worked
    /// out from the parts, so never part of what the value is.</summary>
    public IReadOnlyList<PartOverlap> Overlaps { get; init; } = [];

    /// <summary>What was found of parts in one place, in a line: "none", or "2 pairs overlap, 1 of them meant to".</summary>
    public string ClashesSaid
    {
        get
        {
            var overlap = Overlaps.Where(o => o.Shared.Is == Clashes.Verdict.Overlap).ToList();
            var (meant, unknown) = (overlap.Count(o => o.Meant), Overlaps.Count - overlap.Count);
            static string Pairs(int n) => n == 1 ? "1 pair" : $"{n} pairs";
            var said = overlap.Count == 0 ? "none" : $"{Pairs(overlap.Count)} overlap{(overlap.Count == 1 ? "s" : "")}" +
                (meant == 0 ? "" : meant == overlap.Count ? ", as meant" : $", {meant} of them meant to");
            return unknown == 0 ? said : overlap.Count == 0 ? $"not known of {Pairs(unknown)}" : $"{said}; not known of {Pairs(unknown)}";
        }
    }

    /// <summary>One pair of <see cref="Overlaps"/>, in a line: "pin and base share 12.3 mm³, as meant".</summary>
    public string Said(PartOverlap pair) =>
        $"{Parts[pair.A].Name} and {Parts[pair.B].Name} " +
        (pair.Shared.Is == Clashes.Verdict.Unknown ? pair.Shared.Near ? "come too close to tell whether they overlap" : "couldn't be compared"
            : pair.Shared.Much is { } volume ? $"share {volume}" : "overlap") +
        (pair.Meant ? ", as meant" : "");

    /// <summary>What else in its block has a name (a Number), reached from outside with a dot: <c>box.gap</c>.</summary>
    public ISchematiqDictionary<string, Value> Named { get; init; } = SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal);

    /// <summary>
    /// The assembly as one of Kerf's, for what works on the whole of it (its box, its volume): made when it is asked for, and
    /// never part of what the value is, as a new one is made whenever any part moves.
    /// </summary>
    public Assembly Whole => _whole ??= new Assembly(Parts.Select(p => p.Placed.Shown));

    private Assembly? _whole;

    /// <summary>The box round every part where it is; unknown where a part's is.</summary>
    public Boxed Box
    {
        get
        {
            var all = BoundingBox.Empty;
            var least = default(Boxed); // the least closely measured of them, which the whole is no better than
            foreach (var part in Parts)
            {
                // A mesh's by its triangles: Kerf's of a face of triangles passes over them.
                var box = part.Placed.Placed is MeshValue mesh ? new Boxed(new BoundingBox(mesh.Mesh.Box.Min, mesh.Mesh.Box.Max)) : Boxes.Of(part.Placed.Shown);
                if (!box.IsKnown)
                {
                    return box;
                }

                least = box.IsMeasured && (!least.IsMeasured || box.Tolerance > least.Tolerance) ? box : least;
                all = all.Union(box.Box);
            }

            return least.Note is { } note ? Boxed.Measured(all, note, least.Tolerance) : new Boxed(all);
        }
    }

    /// <summary>
    /// The parts' volumes added up, each shape measured once, as it was drawn, however many parts it is: what the parts are made of, not
    /// what they fill, as parts that pass through each other are counted in full. Null while <paramref name="measure"/> has a part's
    /// still to measure. <paramref name="without"/> says why there is none, where a part is a mesh that isn't closed.
    /// </summary>
    public Volumes.Figure? AddedUp(Func<ModelShape, Volumes.Figure?> measure, out string? without)
    {
        without = null;
        var (sum, confirmed, unbounded, waiting) = (0.0, true, false, false);
        foreach (var kind in Parts.GroupBy(p => p.Kind))
        {
            switch (kind.First().Placed.Shape)
            {
                case MeshValue { Health: var health } when health.Volume is not { }:
                    without = $"{kind.First().Name} is a mesh with no inside to measure: {health.VolumeWhyNot ?? "it isn't closed"}";
                    return null;
                case MeshValue mesh:
                    sum += kind.Count() * mesh.Health.Volume!.Value;
                    break;
                case PartValue solid when measure(solid.Part) is { } figure:
                    sum += kind.Count() * figure.Value;
                    confirmed &= figure.Confirmed;
                    unbounded |= figure.Unbounded;
                    break;
                default:
                    waiting = true;
                    break;
            }
        }

        return waiting ? null : new Volumes.Figure(sum, confirmed) { Unbounded = unbounded };
    }

    /// <summary>A count of parts, in words.</summary>
    public static string Count(int parts) => parts switch { 0 => "no parts", 1 => "1 part", _ => $"{parts} parts" };

    private const int ManyNames = 6;

    /// <summary>Names in words: "a", "a and b", "a, b and c"; of many, the first few and how many more, as two hundred bolts are no sentence.</summary>
    public static string Listed(IEnumerable<string> names) =>
        names.ToList() is { Count: > ManyNames } many ? $"{string.Join(", ", many.Take(3))} and {many.Count - 3} more"
        : names.ToList() is { Count: > 1 } several ? $"{string.Join(", ", several.Take(several.Count - 1))} and {several[^1]}" : string.Concat(names);

    /// <summary>Whether a value is an assembly, or holds one: a list with one in it, however deep, or a group whose shape is.</summary>
    public static bool Holds(Value? value) => value switch
    {
        AssemblyValue => true,
        OffValue { Passed: { } passed } => Holds(passed),
        ListValue list => list.Items.Any(Holds),
        GroupValue group => Holds(group.Shape),
        _ => false,
    };

    /// <summary>Whether a value is a placed part or a frame of one, or holds one, by the same rule.</summary>
    public static bool HoldsPlaced(Value? value) => value switch
    {
        PlacedValue or JointFrameValue => true,
        OffValue { Passed: { } passed } => HoldsPlaced(passed),
        ListValue list => list.Items.Any(HoldsPlaced),
        GroupValue group => HoldsPlaced(group.Shape),
        _ => false,
    };

    /// <summary>A part's shape as the view shows it.</summary>
    internal static ModelShape ShownOf(Value shape) => shape switch
    {
        PartValue p => p.Part,
        MeshValue m => m.Shown,
        _ => throw new InvalidOperationException($"A part places a solid or a mesh, not {shape.Kind}."),
    };

    public bool Equals(AssemblyValue? other) =>
        other is not null && (ReferenceEquals(this, other) ||
                              Parts.SequenceEqual(other.Parts) && Grounded == other.Grounded && WhyNotGrounded == other.WhyNotGrounded &&
                              LeftOut.SequenceEqual(other.LeftOut) && Named.Count == other.Named.Count &&
                              Named.All(n => other.Named.TryGetValue(n.Key, out var value) && n.Value.Equals(value)));

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var part in Parts)
        {
            hash.Add(part);
        }

        hash.Add(Grounded);
        return hash.ToHashCode();
    }
}
