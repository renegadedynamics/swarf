using System.Globalization;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Values;

/// <summary>What a number measures (C10). Swarf works in millimetres and degrees, as Kerf does.</summary>
public enum Dimension
{
    None,
    Length,
    Angle,
}

/// <summary>
/// A value: an argument or a node's result (C10). Immutable and typed. Shapes are Kerf's own immutable objects; an
/// error is a value too, carrying Kerf's diagnostics, so a failed node has a result like any other.
/// </summary>
public abstract record Value
{
    /// <summary>The value's type, for checking arguments and for the file.</summary>
    public abstract ValueKind Kind { get; }

    /// <summary>A short summary for the output column: type, size, count.</summary>
    public abstract string Summary { get; }

    /// <summary>
    /// Why this result might not be what the user meant, though it isn't an error: a selector picking by number, or
    /// one that now selects something quite different (C14). Loud, not wrong: the graph shows them on the node. Not
    /// passed on: nodes using this value don't carry its warnings.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>The kinds of value, which parameters are typed by.</summary>
public enum ValueKind
{
    Number,
    Boolean,
    Text,
    Choice,
    Vector,
    Part,

    /// <summary>Flat faces on a plane (C20: construction first), extruded or revolved into a solid.</summary>
    Sketch,

    /// <summary>An outline being drawn: lines and arcs end to end, closed into a sketch.</summary>
    Outline,
    Edges,
    Faces,
    Error,
    List,
    Group,

    /// <summary>For parameters only: any value but an error (a list's item, a group's named node).</summary>
    Any,
}

public sealed record NumberValue(double Number, Dimension Dimension) : Value
{
    public override ValueKind Kind => ValueKind.Number;

    public override string Summary => Dimension switch
    {
        Dimension.Length => $"{Format(Number)} mm",
        Dimension.Angle => $"{Format(Number)}°",
        _ => Format(Number),
    };

    /// <summary>A number as Swarf shows it: up to four decimal places, invariant culture.</summary>
    public static string Format(double x) => x.ToString("0.####", CultureInfo.InvariantCulture);
}

public sealed record BooleanValue(bool Boolean) : Value
{
    public override ValueKind Kind => ValueKind.Boolean;
    public override string Summary => Boolean ? "true" : "false";
}

public sealed record TextValue(string Text) : Value
{
    public override ValueKind Kind => ValueKind.Text;
    public override string Summary => Text;
}

/// <summary>One of a parameter's options (an axis, a side to keep), by its stable key: <c>z</c>, <c>to-depth</c>. The
/// parameter gives the name shown (<see cref="Operations.Parameter.Shown"/>), so a label can be reworded without
/// changing a file (D15 of docs/format-4.md).</summary>
public sealed record ChoiceValue(string Choice) : Value
{
    public override ValueKind Kind => ValueKind.Choice;
    public override string Summary => Choice;
}

/// <summary>A vector of lengths, in millimetres.</summary>
public sealed record VectorValue(double X, double Y, double Z) : Value
{
    public override ValueKind Kind => ValueKind.Vector;
    public override string Summary => $"({NumberValue.Format(X)}, {NumberValue.Format(Y)}, {NumberValue.Format(Z)}) mm";
    public Vector3D ToVector() => new(X, Y, Z);
}

/// <summary>
/// A solid. Equality is by identity: two results are the same value only if they are the same Kerf object, which is
/// what the evaluator's cache needs (C12); <see cref="Part"/> itself compares geometry.
/// </summary>
public sealed record PartValue(Part Part) : Value
{
    public override ValueKind Kind => ValueKind.Part;
    public override string Summary => $"solid, {NumberValue.Format(Part.Volume)} mm³";
    public bool Equals(PartValue? other) => other is not null && ReferenceEquals(Part, other.Part);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Part);
}

/// <summary>A sketch (C20): faces on a plane, as Kerf's Sketch. Equality by identity, as a solid's.</summary>
public sealed record SketchValue(Sketch Sketch) : Value
{
    public override ValueKind Kind => ValueKind.Sketch;

    public override string Summary
    {
        get
        {
            var faces = Sketch.Faces().Count;
            var points = Operations.Holes.PointsOf(Sketch).Count;
            var open = Operations.Paths.LooseOf(Sketch).Count;
            static string Curves(int n) => n == 1 ? "1 curve" : $"{n} curves";
            var made = faces == 0 && open > 0
                ? $"path, {Curves(open)}" // open curves alone: a path to sweep along (docs/sketch-nodes.md)
                : $"sketch, {(faces == 1 ? "1 face" : $"{faces} faces")}, {NumberValue.Format(Sketch.Area)} mm²" + (open > 0 ? $", {Curves(open)} open" : "");
            return made + (points == 0 ? "" : points == 1 ? ", 1 point" : $", {points} points");
        }
    }

    /// <summary>A sketch's named nodes' values (its geometry, its named dimensions), reached from outside with a dot:
    /// <c>base.bottom.length</c>, <c>base.width</c> (docs/sketch-nodes.md).</summary>
    public IReadOnlyDictionary<string, Value> Parts { get; init; } = new Dictionary<string, Value>();

    public bool Equals(SketchValue? other) => other is not null && ReferenceEquals(Sketch, other.Sketch);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Sketch);
}

/// <summary>
/// An outline being drawn (C20): its segments, each one Kerf curve (a line or an arc), end to end in the order drawn,
/// so the next segment starts where the last ends and a tangent arc follows its direction. Closing it makes a sketch.
/// Equality by identity.
/// </summary>
public sealed record OutlineValue(System.Collections.Immutable.ImmutableList<Curve> Segments) : Value
{
    public override ValueKind Kind => ValueKind.Outline;

    public override string Summary => Segments.Count == 1 ? "outline, 1 segment" : $"outline, {Segments.Count} segments";

    /// <summary>Where the next segment starts.</summary>
    public Point3D End => Segments[^1].PositionAt(1);

    /// <summary>The direction the outline ends in, for a tangent arc.</summary>
    public Vector3D Tangent => Segments[^1].TangentAt(1);

    public bool Equals(OutlineValue? other) => other is not null && ReferenceEquals(Segments, other.Segments);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Segments);
}

/// <summary>A selection of edges (C14), and the shape they were selected from. Equality by identity.</summary>
public sealed record EdgesValue(ShapeList<Edge> Edges) : Value
{
    public override ValueKind Kind => ValueKind.Edges;
    public override string Summary => Edges.Count == 1 ? "1 edge" : $"{Edges.Count} edges";
    public bool Equals(EdgesValue? other) => other is not null && ReferenceEquals(Edges, other.Edges);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Edges);
}

/// <summary>A selection of faces (C14). Equality by identity.</summary>
public sealed record FacesValue(ShapeList<Face> Faces) : Value
{
    public override ValueKind Kind => ValueKind.Faces;
    public override string Summary => Faces.Count == 1 ? "1 face" : $"{Faces.Count} faces";
    public bool Equals(FacesValue? other) => other is not null && ReferenceEquals(Faces, other.Faces);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Faces);
}

/// <summary>
/// A failure, as a value (C10): what went wrong, in Kerf's diagnostics where Kerf said it, or Swarf's own. A node given
/// an error doesn't run; its result is <see cref="NotRun"/>.
/// </summary>
public sealed record ErrorValue(string Code, string Message) : Value
{
    public override ValueKind Kind => ValueKind.Error;
    public override string Summary => Message;

    /// <summary>The result of a node whose input failed.</summary>
    public static ErrorValue NotRun(string input) => new("swarf.not-run", $"Not run: {input} failed.");

    public static ErrorValue From(Diagnostic diagnostic) => new(diagnostic.Code.Value, diagnostic.Message);
}

/// <summary>
/// A list (C8): an immutable sequence of values, grown functionally (push gives a new list), as a loop builds one.
/// Equal to another with equal items in the same order.
/// </summary>
public sealed record ListValue(ISchematiqList<Value> Items) : Value
{
    public static ListValue Empty { get; } = new(SchematiqList.Empty<Value>());

    public override ValueKind Kind => ValueKind.List;
    public override string Summary => Items.Count switch { 0 => "an empty list", 1 => "a list of 1", var n => $"a list of {n}" };

    public bool Equals(ListValue? other) => other is not null && Items.SequenceEqual(other.Items);

    public override int GetHashCode() => Items.Aggregate(Items.Count, (h, v) => HashCode.Combine(h, v));
}

/// <summary>
/// A group (C8): an immutable dictionary of named values, its named nodes' results (or a sketch geometry's named
/// values: <c>bottom.length</c>), so a loop or function can give a structured result. A group's also carries its
/// shape, its last node that makes one (Flow.ShapeOf), used wherever a shape goes. Equal to another with the same names, equal values and the same shape.
/// </summary>
public sealed record GroupValue(ISchematiqDictionary<string, Value> Named) : Value
{
    public static GroupValue Empty { get; } = new(SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal));

    public override ValueKind Kind => ValueKind.Group;

    /// <summary>The group's shape (a solid, a sketch, a list of them), or null if nothing in it makes one.</summary>
    public Value? Shape { get; init; }

    public override string Summary
    {
        get
        {
            var names = Named.Count == 0 ? "" : string.Join(", ", Named.Keys.Order(StringComparer.Ordinal));
            return Shape is { } shape
                ? names == "" ? $"{shape.Summary} (a group)" : $"{shape.Summary} (a group: {names})"
                : names == "" ? "an empty group" : $"a group: {names}";
        }
    }

    public bool Equals(GroupValue? other) =>
        other is not null && Equals(Shape, other.Shape) && Named.Count == other.Named.Count &&
        Named.All(p => other.Named.TryGetValue(p.Key, out var v) && Equals(p.Value, v));

    public override int GetHashCode() =>
        Named.Keys.Order(StringComparer.Ordinal).Aggregate(HashCode.Combine(Named.Count, Shape), (h, k) => HashCode.Combine(h, k, Named[k]));
}
