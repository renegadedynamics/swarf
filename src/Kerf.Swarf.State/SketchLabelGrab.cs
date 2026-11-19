using Kerf.Geometry;
using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.State;

/// <summary>
/// A dimension's label being dragged to a place of its own: the sketch node, the dimension's id, where its label was, the
/// middle of what it measures (a placed label is kept relative to that, so it follows the geometry), and where the
/// pointer pressed.
/// </summary>
public sealed record SketchLabelGrab(NodeId Node, string Dimension, Point2D From, Point2D Anchor, Point2D At)
{
    /// <summary>How far the label is from the middle of what it measures with the pointer at a point.</summary>
    public Point2D OffsetAt(Point2D pointer) => new(From.X + pointer.X - At.X - Anchor.X, From.Y + pointer.Y - At.Y - Anchor.Y);
}
