using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;
using SketchDrawing = Kerf.Swarf.Core.Sketching.Drawing;

namespace Kerf.Swarf.State;

/// <summary>
/// A drag under way in sketch mode (part 4): the sketch node, its drawing, the points grabbed and where they started, where
/// the pointer pressed, the sketch the drag started from, and the last step's sketch and solution (each step starts
/// from the last, as Kerf's drag is meant to be used).
/// </summary>
public sealed record SketchGrab(NodeId Node, SketchDrawing Drawing, IReadOnlyList<string> Points, IReadOnlyList<Point2D> Starts, Point2D At,
                                ConstrainedSketch Start, SketchSolution Solution)
{
    public ConstrainedSketch Last { get; init; } = Start;

    /// <summary>The solution the grab started from, to tell on letting go whether anything moved.</summary>
    public SketchSolution First { get; init; } = Solution;

    /// <summary>Why this grab moves nothing, where it can't (the sketch doesn't solve as it now is): said when it is let go
    /// having moved, so a press that can't drag is never quiet.</summary>
    public string? Refused { get; init; }
}
