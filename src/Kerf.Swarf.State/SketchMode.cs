using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.State;

/// <summary>
/// Sketch mode (C20, docs/constrained-sketches.md part 3): drawing a constrained sketch in the view. The drawing's text
/// stays the source: every tool, constraint, dimension and deletion is an edit to it, one undo step, so what's drawn
/// here reads and saves as text, and an assistant can do the same.
/// </summary>
public sealed record SketchMode(NodeId Node, SketchTool Tool, IReadOnlyList<SketchClick> Clicks, IReadOnlyList<string> Selected, bool Construction)
{
    /// <summary>What to do next, in words, for the view's hint.</summary>
    public string Hint => (Tool, Clicks.Count) switch
    {
        (SketchTool.Select, _) when Selected.Count > 0 => "Choose a constraint or dimension for what's selected, or press Delete. Shift adds to the selection.",
        (SketchTool.Select, _) => "Click lines, circles, arcs and points to select them; near a line's end selects the end.",
        (SketchTool.Line, 0) => "Click where the line starts.",
        (SketchTool.Line, _) => "Click where it ends; click the same point again, or a point already there, to finish the chain.",
        (SketchTool.Rectangle, 0) => "Click one corner.",
        (SketchTool.Rectangle, _) => "Click the opposite corner.",
        (SketchTool.Circle, 0) => "Click the centre.",
        (SketchTool.Circle, _) => "Click a point on the rim.",
        (SketchTool.Arc, 0) => "Click the centre.",
        (SketchTool.Arc, 1) => "Click where the arc starts.",
        (SketchTool.Arc, _) => "Click where it ends, counter-clockwise from the start.",
        (SketchTool.TangentArc, 0) => "Click the end of a line or an arc to carry on from.",
        (SketchTool.TangentArc, _) => "Click where the arc ends: it leaves tangent to what it starts from. Click the same point again to finish.",
        (SketchTool.Polygon, 0) => "Click the centre.",
        (SketchTool.Polygon, _) => "Click a corner: six equal sides. (Add a Polygon from the palette for another number of sides.)",
        (SketchTool.Slot, 0) => "Click the centre of one end.",
        (SketchTool.Slot, 1) => "Click the centre of the other end.",
        (SketchTool.Slot, _) => "Click how wide: the distance from the second centre is the ends' radius.",
        (SketchTool.RoundedRectangle, 0) => "Click one corner.",
        (SketchTool.RoundedRectangle, _) => "Click the opposite corner; the corners are rounded a fifth of the short side.",
        _ => "Click where the point goes.",
    } + " Esc steps back.";
}
