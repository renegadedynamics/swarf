using Kerf.Geometry;
using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.State;

/// <summary>
/// A click in sketch mode: where, and what it was inferred to be on (C20: inference while drawing), if anything: an
/// existing point it snapped to and joins (bottom.end), or with a <see cref="Relation"/>, a line's or an arc's middle,
/// a line or a curve it lies on, or the origin.
/// </summary>
public sealed record SketchClick(Point2D At, string? Reference)
{
    /// <summary>How the click is held to <see cref="SketchClick.Reference"/>: "midpoint" (at a line's or an arc's middle),
    /// "on" (somewhere along a line, circle or arc), or "origin" (at the sketch's origin, with no point there); null to
    /// join the point referred to (coincident).</summary>
    public string? Relation { get; init; }

    /// <summary>The X and Y typed for the point, where they were (pick by keys, piece D): each held by a dimension from the
    /// sketch's origin once the shape is added, so what was typed stays true. Null for a point clicked.</summary>
    public SketchTyped? Typed { get; init; }
}

/// <summary>
/// The X and Y typed for a shape's first point, as the dimensions from the origin that hold it will have them: each a
/// distance (its value as typed, read as the inspector reads one, never less than nothing: −20 is 20 to the origin's left,
/// the side the point is drawn on), or null where none was typed and the pointer gave it, unheld. A plain 0 is held by
/// lining the point up with the origin (vertical or horizontal), as a distance of nothing has no side to keep.
/// </summary>
public sealed record SketchTyped(Argument? X, bool XZero, Argument? Y, bool YZero);
