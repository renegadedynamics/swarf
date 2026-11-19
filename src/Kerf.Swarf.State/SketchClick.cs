using Kerf.Geometry;

namespace Kerf.Swarf.State;

/// <summary>A click in sketch mode: where, and the existing point it snapped to (bottom.end), if it did.</summary>
public sealed record SketchClick(Point2D At, string? Reference);
