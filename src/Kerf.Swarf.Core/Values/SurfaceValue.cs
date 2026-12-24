using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Values;

/// <summary>
/// A surface: faces joined edge to edge into one sheet with no thickness, which encloses nothing (docs/kerf-features.md,
/// step 13; the owner's choice of 21 December 2026). What a Surface loft and a Patch make. It is shown and measured, and Thicken and
/// Split take it; everywhere else it is refused by name (<see cref="Operations.Parameter.TakesSurface"/>), as a surface
/// quietly read as a solid would be one of no volume, and a Cut by it a Cut by nothing. Equality by identity, as a solid's.
/// </summary>
public sealed record SurfaceValue : Value
{
    private SurfaceValue(Assembly shown) => (Shown, Shell) = (shown, shown.Shells()[0]);

    /// <summary>A surface of a shell: its faces, each facing the same side of it as its neighbours.</summary>
    public static SurfaceValue From(Shell shell)
    {
        var made = new SurfaceValue(new Assembly((Shape)shell));
        Known.Add(made.Shown, made);
        return made;
    }

    /// <summary>The surface as a model shape that is neither a solid nor a sketch, so nothing reads it as either: what the
    /// view shows, a file is written from, and the exported code holds. A copy (<c>with</c>, its warnings changed, say) keeps
    /// it, so the view doesn't draw again what hasn't changed.</summary>
    public Assembly Shown { get; }

    /// <summary>Kerf's shell.</summary>
    public Shell Shell { get; }

    public override ValueKind Kind => ValueKind.Surface;

    public override string Summary => InWords.Plain(Worded);

    internal override string Worded
    {
        get
        {
            var faces = Shell.Faces().Count;
            return $"surface, {(faces == 1 ? "1 face" : $"{faces} faces")}, {InWords.Figure(Area, NumberValue.Format(Area), 4)} mm²";
        }
    }

    /// <summary>Its area, of one side.</summary>
    public double Area => _area ??= Shown.Area;

    private double? _area;

    /// <summary>The edges round its open boundary: those of one face alone. None where it closes on itself, when it encloses
    /// a space and should have been a solid.</summary>
    public IReadOnlyList<Edge> Boundary => _boundary ??= Operations.Surfaces.BoundaryOf(Shell);

    private IReadOnlyList<Edge>? _boundary;

    /// <summary>What the loft that made it did (<see cref="PartValue.Loft"/>), wherever that is said. Never part of what the value is.</summary>
    public Operations.LoftFound? Loft { get; init; }

    /// <summary>What the node that made this surface found of it that a maker can act on (a loft's bulge, how near a patch comes to its loop), a
    /// line each, as a solid's (<see cref="PartValue.Figures"/>); on that node's own result only. Never part of what the value is.</summary>
    public IReadOnlyList<Figure> Figures
    {
        get => Loft?.Figures ?? field;
        init;
    } = [];

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModelShape, SurfaceValue> Known = new();

    /// <summary>The surface a shape shows (<see cref="Shown"/>), or null for any other shape.</summary>
    public static SurfaceValue? Of(ModelShape shape) => Known.TryGetValue(shape, out var surface) ? surface : null;

    /// <summary>Whether a shape is a surface's, as the view shows it.</summary>
    public static bool IsSurface(ModelShape shape) => Of(shape) is not null;

    /// <summary>Whether a value is a surface, or holds one: a list with one in it, however deep, or a group whose shape is.</summary>
    public static bool Holds(Value? value) => value switch
    {
        SurfaceValue => true,
        OffValue { Passed: { } passed } => Holds(passed),
        ListValue list => list.Items.Any(Holds),
        GroupValue group => Holds(group.Shape),
        _ => false,
    };

    public bool Equals(SurfaceValue? other) => other is not null && ReferenceEquals(Shown, other.Shown);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Shown);
}
