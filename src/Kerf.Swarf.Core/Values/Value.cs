using System.Globalization;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Values;

/// <summary>What a number measures (C10). Swarf works in millimetres and degrees, as Kerf does.</summary>
public enum Dimension
{
    None,
    Length,
    Angle,
}

/// <summary>
/// A value: an argument or a row's result (C10). Immutable and typed. Shapes are Kerf's own immutable objects; an
/// error is a value too, carrying Kerf's diagnostics, so a failed row has a result like any other.
/// </summary>
public abstract record Value
{
    /// <summary>The value's type, for checking arguments and for the file.</summary>
    public abstract ValueKind Kind { get; }

    /// <summary>A short summary for the output column: type, size, count.</summary>
    public abstract string Summary { get; }

    /// <summary>
    /// Why this result might not be what the user meant, though it isn't an error: a selector picking by number, or
    /// one that now selects something quite different (C14). Loud, not wrong: the sheet shows them on the row. Not
    /// passed on: rows using this value don't carry its warnings.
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
    Edges,
    Faces,
    Error,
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

/// <summary>One of a parameter's named options (an axis, a group to pick), kept by name so files stay readable.</summary>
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
/// A failure, as a value (C10): what went wrong, in Kerf's diagnostics where Kerf said it, or Swarf's own. A row given
/// an error doesn't run; its result is <see cref="NotRun"/>.
/// </summary>
public sealed record ErrorValue(string Code, string Message) : Value
{
    public override ValueKind Kind => ValueKind.Error;
    public override string Summary => Message;

    /// <summary>The result of a row whose input failed.</summary>
    public static ErrorValue NotRun(string input) => new("swarf.not-run", $"Not run: {input} failed.");

    public static ErrorValue From(Diagnostic diagnostic) => new(diagnostic.Code.Value, diagnostic.Message);
}
