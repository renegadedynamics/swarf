using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// The graph's result (D20 of docs/format-4.md: its last top-level node), as everything that says "the graph's result"
/// names it: an export of it, <c>check</c> and the tools' summary, the problems list's Checked line, a picture with no
/// node. Whatever that node is (a part, a sketch, a selection, a failure) it is the result, as it always was. Suppress
/// changes one thing (D2, "Suppress"): a last node off with nothing to hand on is stepped over, back to the nearest node
/// before it that isn't, as a delete would leave the graph; one that hands something on gives what it hands on. A
/// reference image is stepped over too: it is never part of the model (<see cref="Core.Export.ShapeExport.SteppedOver"/>).
/// </summary>
/// <remarks>
/// This is not the model the view ghosts behind the selected node (<see cref="Shown.End"/>, the last node that gives a
/// part): whether an export should take that instead is the owner's question, still open (the roadmap, "For the
/// owner"), and isn't decided here.
/// </remarks>
public static class GraphResult
{
    /// <summary>The node that is the graph's result; null with no nodes.</summary>
    public static Node? Of(AppState s) =>
        s.Graph.Nodes.LastOrDefault(n => !Core.Export.ShapeExport.SteppedOver(n, s.ResultOf(n.Id))) ?? (s.Graph.Nodes.Count > 0 ? s.Graph.Nodes[^1] : null);
}
