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
/// <param name="Shape">What is placed, as its own node gave it: a solid (<see cref="PartValue"/>), a mesh, or a whole assembly, placed as one rigid
/// thing (C36).</param>
/// <param name="Place">Where it goes: turned, then offset, from where it was drawn.</param>
/// <param name="Placed">The same shape there, of the same kind: of an assembly, the same one with every part of it moved (<see cref="AssemblyValue.MovedBy"/>).</param>
/// <param name="Grounded">Whether the part says it is the grounded one.</param>
/// <param name="Colour">Its own colour, <c>#rrggbb</c>; null for the assembly's to give.</param>
public sealed record PlacedValue(Value Shape, Placement Place, Value Placed, bool Grounded, string? Colour) : Value
{
    public override ValueKind Kind => ValueKind.Placed;

    public override string Summary => $"placed part, {Shape.Summary}";

    internal override string Worded => $"placed part, {Shape.Worded}";

    /// <summary>How far it is offset, and how it is turned first, as the maker gave them.</summary>
    public required VectorValue Offset { get; init; }

    public required AxisValue Axis { get; init; }

    /// <summary>In degrees.</summary>
    public required double Angle { get; init; }

    /// <summary>The parts it is meant to overlap, by name, as the maker wrote them (<see cref="Clashes"/>); empty for none.</summary>
    public string Meant { get; init; } = "";

    /// <summary>Whether its joints put it where it is (its Placed by); its own offset, axis and angle are then unused.</summary>
    public bool ByJoints { get; init; }

    /// <summary>The joint that puts it there, by name; null for a part that is fixed.</summary>
    public string? By { get; init; }

    /// <summary>What its shape is called ("hinge pin"), for a refusal of the part to name; null where it has no name. Never part of
    /// what the value is.</summary>
    public string? From { get; init; }

    /// <summary>Whether it stands where its shape was drawn.</summary>
    public bool AsDrawn => !ByJoints && Offset is { X: 0, Y: 0, Z: 0 } && Angle == 0;

    /// <summary>The assembly it places, as that was made; null for a part that is one shape.</summary>
    public AssemblyValue? Inner => Shape as AssemblyValue;

    /// <summary>The placed shape as the view shows it, a file is written from it and Check fit measures it; of an assembly, all of it together.</summary>
    public ModelShape Shown => Placed is AssemblyValue assembly ? assembly.Whole : AssemblyValue.ShownOf(Placed);

    /// <summary>The same part, in an assembly that is itself moved by <paramref name="by"/>. Made from the shape as it was drawn, so however
    /// deep it is it is placed once.</summary>
    internal PlacedValue MovedBy(Placement by)
    {
        var place = by * Place;
        return this with { Place = place, Placed = BuiltIn.Held(Shape, place) };
    }

    /// <summary>The threads its shape holds, where the placed part has them.</summary>
    public IReadOnlyList<ThreadMark> Threads => Shape is PartValue { Threads: { Count: > 0 } threads } ? [.. threads.Select(t => t.Moved(RigidTransform.Of(Place)))] : [];

    /// <summary>The nut traps its shape's hole made, where the placed part has them.</summary>
    public IReadOnlyList<NutPlace> NutTraps => Shape is PartValue { NutTraps: { Count: > 0 } traps } ? [.. traps.Select(t => t.Moved(RigidTransform.Of(Place)))] : [];

    // By the shape and the one placed copy made of it (made once for a shape and a place, as the evaluator keeps it), so a part
    // that hasn't moved is the same value and isn't drawn again. Of an assembly by where it is, as the moved one says no more, and to
    // look through both at every level would look through the innermost twice as often for each.
    public bool Equals(PlacedValue? other) =>
        other is not null && Shape.Equals(other.Shape) && (Shape is AssemblyValue ? Place.Frame.Equals(other.Place.Frame) : Placed.Equals(other.Placed)) && Grounded == other.Grounded && Colour == other.Colour && ByJoints == other.ByJoints && By == other.By &&
        Offset.Equals(other.Offset) && Axis.Equals(other.Axis) && Angle == other.Angle && Meant == other.Meant;

    public override int GetHashCode() => HashCode.Combine(Shape, Shape is AssemblyValue ? Place.Frame.GetHashCode() : Placed.GetHashCode(), Grounded, Colour);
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

    /// <summary>Where the shape it is picked on is in what the part places: nowhere else for a part that is one shape; of a part of an inner
    /// assembly (C36), where that assembly has it, so a joint inside moves the frame with what it is on.</summary>
    public Placement Within { get; init; } = Placement.Identity;

    /// <summary>The frame in what the part places, which is what a joint holds it by.</summary>
    public Frame3D OnPart => Within.IsIdentity ? Frame : (Within * Placement.FromFrame(Frame)).Frame;

    /// <summary>The frame where the part is, as the view marks it.</summary>
    public Frame3D Shown
    {
        get
        {
            var at = Place * Placement.FromFrame(OnPart);
            return at.Frame;
        }
    }

    // By where it is, however that was come to, and not by what is said of it, as a part's is: an assembly worked out again to the same is the same,
    // and what places it isn't moved again.
    public bool Equals(JointFrameValue? other) =>
        other is not null && Frame.Equals(other.Frame) && Part == other.Part && PartName == other.PartName && Place.Frame.Equals(other.Place.Frame) && Within.Frame.Equals(other.Within.Frame);

    public override int GetHashCode() => HashCode.Combine(Frame, Part, PartName);
}

/// <summary>One of a joint's values, as it is used.</summary>
/// <param name="Input">The input it is: <c>angle</c>.</param>
/// <param name="Name">What that is called: Angle.</param>
/// <param name="Figure">The figure, in millimetres or degrees: the one given, or the one it is shown at where it is free.</param>
/// <param name="Free">Whether none is given, so the part is free to move so.</param>
/// <param name="Least">The least it may be, where one is given.</param>
/// <param name="Most">The most.</param>
/// <param name="Turns">Whether it is an angle.</param>
public sealed record JointFigure(string Input, string Name, double Figure, bool Free, double? Least, double? Most, bool Turns)
{
    /// <summary>The figure as a value, to be shown in the maker's unit.</summary>
    public NumberValue Value => new(Figure, Turns ? Dimension.Angle : Dimension.Length);
}

/// <summary>
/// A joint between two parts (C35; step 17 of docs/kerf-features.md): where the one's frame is in the other's, by a kind that says what
/// is left to move, and a figure for each of those. It says nothing of where either part is: that is the assembly's to work out.
/// </summary>
/// <param name="Type">Its kind, by key (<see cref="Joints.Revolute"/>).</param>
/// <param name="Between">Where the part that moves is, in the other's shape as that is drawn.</param>
/// <param name="Move">The frame on the part that moves.</param>
/// <param name="Against">The frame on the other.</param>
/// <param name="Figures">Its values.</param>
public sealed record JointValue(string Type, Placement Between, JointFrameValue Move, JointFrameValue Against, ISchematiqList<JointFigure> Figures) : Value
{
    public override ValueKind Kind => ValueKind.Joint;

    public override string Summary => InWords.Plain(Worded);

    internal override string Worded => $"{Type} joint, {string.Join(", ", new[] { $"{Move.PartName} to {Against.PartName}" }.Concat(Free.Select(f => $"{f.Name} free, shown at {f.Value.Worded}")))}";

    /// <summary>The values left free.</summary>
    public IEnumerable<JointFigure> Free => Figures.Where(f => f.Free);

    /// <summary>The frame its values are measured in, where the other part is: that part's frame moved by the joint's offset.</summary>
    public required Frame3D Held { get; init; }

    /// <summary>The part it put in its place, by name: the one that moves, or, where that is nearer a fixed part, the other. Null until the assembly has placed them.</summary>
    public string? Places { get; init; }

    /// <summary>How far a ball may tip, in degrees; null where there is no limit.</summary>
    public double? TiltMost { get; init; }

    public bool Equals(JointValue? other) =>
        other is not null && Type == other.Type && Between.Frame.Equals(other.Between.Frame) && Move.Equals(other.Move) && Against.Equals(other.Against) && Figures.SequenceEqual(other.Figures) &&
        Held.Equals(other.Held) && Places == other.Places && TiltMost == other.TiltMost;

    public override int GetHashCode() => HashCode.Combine(Type, Move, Against, Figures.Count);
}

/// <summary>One joint of an assembly: the Joint node, what it is called, and what it gives.</summary>
public sealed record AssemblyJoint(NodeId Node, string Name, JointValue Joint);

/// <summary>One part of an assembly: the Part node, what it is called, and what it places.</summary>
/// <param name="Node">The Part node.</param>
/// <param name="Name">Its name, or what it is called where it has none ("part 2").</param>
/// <param name="Placed">What it gives.</param>
/// <param name="ShapeName">What its shape is called, as the maker wrote it ("hinge pin", "design.lid"), or null where it has no name.</param>
/// <param name="ShapeNode">The node that gives its shape, where one does; null for a shape made in place (a call written in it, a function's input).</param>
/// <param name="Kind">Which of the assembly's different shapes it is, from 0: two parts of one shape have one number. An inner assembly is no
/// shape, and its own number is below 0; the shapes in it are numbered with the rest (<see cref="AssemblyValue.Every"/>).</param>
public sealed record AssemblyPart(NodeId Node, string Name, PlacedValue Placed, string? ShapeName, NodeId? ShapeNode, int Kind)
{
    /// <summary>Its colour, <c>#rrggbb</c>: its own, or the view's for its kind, so parts of one shape have one colour. An inner assembly with none
    /// chosen has none: each part in it has its own.</summary>
    public string Colour => Placed.Colour ?? PartColours.Of(Math.Max(Kind, 0));

    /// <summary>Whether <see cref="Name"/> is a name of its own; else it is only its place in the list, and is no way to it.</summary>
    public bool IsNamed { get; init; } = true;
}

/// <summary>
/// One shape of an assembly where it stands, however many assemblies deep (C36): what is drawn, listed, counted, measured and written.
/// </summary>
/// <param name="Way">The Part nodes that lead to it, the assembly's own first and the one that places the shape last. One Part of an assembly
/// used twice is on two ways, so it is the way that tells one from the other, never the node.</param>
/// <param name="Part">It, as the assembly at the top has it: called by the whole way ("left hinge.pin"), in its place there, numbered among
/// all its shapes, and in the colour of the outermost part that has one of its own.</param>
/// <param name="Within">Where it is in what the first of the way places: its place in the inner assembly, as that was made.</param>
public sealed record AssemblyLeaf(ISchematiqList<NodeId> Way, AssemblyPart Part, Placement Within)
{
    /// <summary>The way as one name, for the view's items and what is hidden: the nodes with a <c>/</c> between.</summary>
    public string Id { get; } = string.Join("/", Way.Select(n => n.Value));

    /// <summary>What it is called in the assembly it is straight in, however deep that is: "pin", of "left hinge.pin".</summary>
    public required string Own { get; init; }

    /// <summary>The way to the first part on its way with no name of its own, as it is called ("left hinge.part 2"); null where each has one, so that its whole name leads to it.</summary>
    public string? Bare { get; init; }

    /// <summary>The assembly's own part it is, or is in.</summary>
    public NodeId Top => Way[0];
}

/// <summary>Two parts of an assembly that overlap, or that it couldn't be told of: their places in <see cref="AssemblyValue.Every"/>, what they share, and whether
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

    public override string Summary => $"assembly, {Count(Every.Count)}{(Joints.Count == 0 ? "" : $", {(Joints.Count == 1 ? "1 joint" : $"{Joints.Count} joints")}{(Freedom == 0 ? "" : $", {Degrees(Freedom)}")}")}";

    /// <summary>The Assembly node that made it, whose names a way into it goes by (<see cref="AssemblyShapes.Step(Graph, AssemblyValue, string)"/>).</summary>
    public required NodeId? Node { get; init; }

    /// <summary>Its joints, in order.</summary>
    public ISchematiqList<AssemblyJoint> Joints { get; init; } = SchematiqList.Empty<AssemblyJoint>();

    /// <summary>How many ways its parts are free to move: the joints' values with no figure given. In a tree of joints each is a way of its own.</summary>
    public int Freedom => Joints.Sum(j => j.Joint.Free.Count());

    /// <summary>A count of ways to move, in words.</summary>
    public static string Degrees(int freedom) => freedom == 1 ? "1 degree of freedom" : $"{freedom} degrees of freedom";

    /// <summary>What is free, and where it is shown: "hinge's Angle, shown at 0°"; of many, the first few. <paramref name="shown"/> gives a figure in the maker's unit.</summary>
    public string FreeWords(Func<Value, string>? shown = null) => FreeWords(Joints, shown);

    /// <summary>The values left free in the assemblies in it, by their whole names. Here each is held where it is shown, as an inner assembly is
    /// one rigid thing (C36).</summary>
    public IReadOnlyList<AssemblyJoint> HeldInside =>
        [.. Parts.Where(p => p.Placed.Inner is not null).SelectMany(p => p.Placed.Inner!.Joints.Where(j => j.Joint.Free.Any()).Concat(p.Placed.Inner.HeldInside).Select(j => j with { Name = $"{p.Name}.{j.Name}" }))];

    /// <summary>What is free inside the assemblies in it, as <see cref="FreeWords(Func{Value, string}?)"/> says its own.</summary>
    public string HeldWords(Func<Value, string>? shown = null) => FreeWords(HeldInside, shown);

    private static string FreeWords(IEnumerable<AssemblyJoint> joints, Func<Value, string>? shown) =>
        Listed(joints.SelectMany(j => j.Joint.Free.Select(f => $"{j.Name}'s {f.Name}, shown at {(shown ?? (v => v.Worded))(f.Value)}")));

    /// <summary>
    /// Every shape in it, each once for each time it is there, in order: its own parts that are one shape, and those of the assemblies in it,
    /// however deep. The one way to go through an assembly (C36): what draws, lists, counts, measures or writes it goes by this, never by
    /// <see cref="Parts"/>, which are what it says itself, an inner assembly being one of them.
    /// </summary>
    public IReadOnlyList<AssemblyLeaf> Every
    {
        get
        {
            // A copy made with other parts has the old ones' kept.
            if (_every is not { } kept || !ReferenceEquals(kept.Of, Parts))
            {
                _every = kept = (Parts, Walked());
            }

            return kept.Leaves;
        }
    }

    private (ISchematiqList<AssemblyPart> Of, IReadOnlyList<AssemblyLeaf> Leaves)? _every;

    private List<AssemblyLeaf> Walked()
    {
        var (leaves, kinds) = (new List<AssemblyLeaf>(), new Dictionary<Value, int>());
        foreach (var part in Parts)
        {
            if (part.Placed is not { Placed: AssemblyValue moved, Inner: { } inner })
            {
                leaves.Add(new AssemblyLeaf([part.Node], part with { Kind = KindOf(part.Placed.Shape) }, Placement.Identity) { Own = part.Name, Bare = part.IsNamed ? null : part.Name });
                continue;
            }

            foreach (var (leaf, drawn) in moved.Every.Zip(inner.Every))
            {
                leaves.Add(new AssemblyLeaf([part.Node, .. leaf.Way], leaf.Part with
                {
                    Name = $"{part.Name}.{leaf.Part.Name}", Kind = KindOf(leaf.Part.Placed.Shape),
                    Placed = part.Placed.Colour is { } colour ? leaf.Part.Placed with { Colour = colour } : leaf.Part.Placed,
                }, drawn.Part.Placed.Place) { Own = leaf.Own, Bare = !part.IsNamed ? part.Name : leaf.Bare is { } bare ? $"{part.Name}.{bare}" : null });
            }
        }

        return leaves;

        int KindOf(Value shape)
        {
            if (!kinds.TryGetValue(shape, out var kind))
            {
                kinds[shape] = kind = kinds.Count;
            }

            return kind;
        }
    }

    /// <summary>The assemblies in it, one for each time it is there, by their whole names: "left hinge", "left hinge.catch".</summary>
    public IReadOnlyList<(string Name, AssemblyValue Assembly)> Inners =>
        [.. Parts.Where(p => p.Placed.Inner is not null).SelectMany(p => p.Placed.Inner!.Inners.Select(i => ($"{p.Name}.{i.Name}", i.Assembly)).Prepend((p.Name, p.Placed.Inner)))];

    /// <summary>The same assembly moved whole, every part with it; itself where it isn't moved.</summary>
    public AssemblyValue MovedBy(Placement by)
    {
        return by.IsIdentity ? this : this with
        {
            Parts = Parts.Select(p => p with { Placed = p.Placed.MovedBy(by) }).ToSchematiqList(),
            Joints = Joints.Select(j => j with { Joint = (JointValue)Marked(j.Joint) }).ToSchematiqList(),
            Named = Named.ToSchematiqDictionary(n => n.Key, n => Marked(n.Value), StringComparer.Ordinal),
        };

        // Its joints and frames are where its parts are.
        Value Marked(Value value) => value switch
        {
            JointValue joint => joint with { Move = (JointFrameValue)Marked(joint.Move), Against = (JointFrameValue)Marked(joint.Against) },
            JointFrameValue frame => frame with { Place = by * frame.Place },
            _ => value,
        };
    }

    /// <summary>The part that stays still, or null where none does (<see cref="WhyNotGrounded"/>).</summary>
    public NodeId? Grounded { get; init; }

    /// <summary>Why no part is grounded, where one would have been: it is suppressed. Null where a part is, or there is none.</summary>
    public string? WhyNotGrounded { get; init; }

    /// <summary>The parts it was made without, as they are suppressed or their shapes are, by name; an inner assembly's too, by the whole of it.</summary>
    public ISchematiqList<string> LeftOut { get; init; } = SchematiqList.Empty<string>();

    /// <summary>The pairs of shapes that overlap, and those it couldn't be told of, whether or not they are meant to (<see cref="Clashes"/>), those of an
    /// assembly in it among them. Worked out from the parts, so never part of what the value is.</summary>
    public IReadOnlyList<PartOverlap> Overlaps { get; init; } = [];

    /// <summary>Whether which of its parts overlap is still being worked out, so <see cref="Overlaps"/> and its warnings say nothing of it yet: only ever while a run
    /// goes, and never in what a run gives when it is done. Part of what the value is, so that nothing made of it then is taken for what is made of it after.</summary>
    public bool Checking { get; init; }

    /// <summary>What was found of parts in one place, in a line: "none", or "2 pairs overlap, 1 of them meant to".</summary>
    public string ClashesSaid
    {
        get
        {
            if (Checking)
            {
                return "still looking for any";
            }

            var overlap = Overlaps.Where(o => o.Shared.Is == Clashes.Verdict.Overlap).ToList();
            var (meant, unknown) = (overlap.Count(o => o.Meant), Overlaps.Count - overlap.Count);
            static string Pairs(int n) => n == 1 ? "1 pair" : $"{n} pairs";
            var said = overlap.Count == 0 ? "none" : $"{Pairs(overlap.Count)} overlap{(overlap.Count == 1 ? "s" : "")}" +
                (meant == 0 ? "" : meant == overlap.Count ? ", as meant" : $", {meant} of them meant to");
            return unknown == 0 ? said : overlap.Count == 0 ? $"not known of {Pairs(unknown)}" : $"{said}; not known of {Pairs(unknown)}";
        }
    }

    /// <summary>One pair of <see cref="Overlaps"/>, in a line, in a document's unit: "pin and base share 12.3 mm³, as meant".</summary>
    public string Said(PartOverlap pair, NumberUnit unit) => InWords.In(
        $"{Every[pair.A].Part.Name} and {Every[pair.B].Part.Name} " +
        (pair.Shared.Is == Clashes.Verdict.Unknown ? pair.Shared.Near ? "come too close to tell whether they overlap" : "couldn't be compared"
            : pair.Shared.Much is { } volume ? $"share {volume}" : "overlap") +
        (pair.Meant ? ", as meant" : ""), unit);

    /// <summary>What else in its block has a name (a Number), reached from outside with a dot: <c>box.gap</c>.</summary>
    public ISchematiqDictionary<string, Value> Named { get; init; } = SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal);

    /// <summary>
    /// The assembly as one of Kerf's, for what works on the whole of it (its box, its volume): made when it is asked for, and
    /// never part of what the value is, as a new one is made whenever any part moves.
    /// </summary>
    public Assembly Whole
    {
        get
        {
            if (_whole is not { } kept || !ReferenceEquals(kept.Of, Parts))
            {
                _whole = kept = (Parts, new Assembly(Every.Select(l => l.Part.Placed.Shown)));
            }

            return kept.Whole;
        }
    }

    private (ISchematiqList<AssemblyPart> Of, Assembly Whole)? _whole;

    /// <summary>The box round every part where it is; unknown where a part's is.</summary>
    public Boxed Box
    {
        get
        {
            var all = BoundingBox.Empty;
            var least = default(Boxed); // the least closely measured of them, which the whole is no better than
            foreach (var (_, part, _) in Every)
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
        foreach (var kind in Every.Select(l => l.Part).GroupBy(p => p.Kind))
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

    /// <summary>Whether a value is a placed part, a frame of one or a joint, or holds one, by the same rule.</summary>
    public static bool HoldsPlaced(Value? value) => value switch
    {
        PlacedValue or JointFrameValue or JointValue => true,
        OffValue { Passed: { } passed } => HoldsPlaced(passed),
        ListValue list => list.Items.Any(HoldsPlaced),
        GroupValue group => HoldsPlaced(group.Shape),
        _ => false,
    };

    /// <summary>Where a part is, to what a millionth of a millimetre and of a turn tell apart: by the place itself, as a full turn, or a turn
    /// about another axis, may come to the same.</summary>
    internal static string Where(PlacedValue placed)
    {
        var frame = placed.Place.Frame;
        static double R(double x) => Math.Round(x, 6) + 0.0;
        return string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{R(frame.Origin.X)} {R(frame.Origin.Y)} {R(frame.Origin.Z)} {R(frame.XDirection.X)} {R(frame.XDirection.Y)} {R(frame.XDirection.Z)} {R(frame.ZDirection.X)} {R(frame.ZDirection.Y)} {R(frame.ZDirection.Z)}");
    }

    /// <summary>A part's shape as the view shows it.</summary>
    internal static ModelShape ShownOf(Value shape) => shape switch
    {
        PartValue p => p.Part,
        MeshValue m => m.Shown,
        _ => throw new InvalidOperationException($"A part places a solid or a mesh, not {shape.Kind}."),
    };

    public bool Equals(AssemblyValue? other) =>
        other is not null && (ReferenceEquals(this, other) ||
                              Node == other.Node && Checking == other.Checking && Parts.SequenceEqual(other.Parts) && Grounded == other.Grounded && WhyNotGrounded == other.WhyNotGrounded &&
                              LeftOut.SequenceEqual(other.LeftOut) && Joints.SequenceEqual(other.Joints) && Named.Count == other.Named.Count &&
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
