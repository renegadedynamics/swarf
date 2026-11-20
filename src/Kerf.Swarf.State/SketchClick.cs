using Kerf.Geometry;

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
}
