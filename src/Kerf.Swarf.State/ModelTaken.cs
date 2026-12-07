using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// The model an export, the print checks, Check fit and <c>check</c> take where no node is given or selected (C17 and C27;
/// the owner's ruling of 6 December 2026, the conventions triage's choice 3 (b)): **the model's end, as the view shows
/// it** (<see cref="Shown.End"/>, by the one rule <see cref="ModelEnd"/>), the last node that gives a part, or a List or
/// a Group holding one. So a graph that ends in a sketch begun for the next feature, a plane or a number exports the part
/// the view shows, where it was refused before as "not a solid". Where no node gives a part (a graph of sketches alone),
/// the graph's result (<see cref="GraphResult"/>), as it always was. An imported mesh counts as a part (the owner's ruling
/// of 6 December 2026): the view shows a mesh last as the model, and an export writes it. One place, so the app, the
/// command line and the assistants take the same node, and say it in the same words (<see cref="Said"/>) where it isn't
/// the graph's last. Taken only with nothing selected: a node selected that a format can't take is refused
/// (<see cref="Exports.NodeFor"/>).
/// </summary>
public static class ModelTaken
{
    /// <summary>The code of what is said where the model taken isn't the graph's last node.</summary>
    public const string Code = "swarf.model-end-taken";

    /// <summary>The model: its end, as the view shows it, among the graph's own nodes; else, where none gives a part, the
    /// graph's result. Null for an empty graph.</summary>
    public static Node? Of(AppState s) => Shown.End(s, s.Graph.Nodes) ?? GraphResult.Of(s);

    /// <summary>
    /// The model a format's export takes (<see cref="Of"/>), but for an outline: SVG and DXF are written from a sketch, so
    /// where the graph's result gives one (a sketch drawn last, to cut), it is the one taken, as before; otherwise the
    /// model, whose faces a number given picks from.
    /// </summary>
    public static Node? For(AppState s, ShapeFormat format) =>
        ShapeExport.IsOutline(format) && GraphResult.Of(s) is { } last && OffValue.Shown(s.ResultOf(last.Id)) is SketchValue ? last : Of(s);

    /// <summary>
    /// What is said where the model taken (<paramref name="taken"/>) isn't the graph's result, its last node: which node
    /// was taken, and the nodes after it that aren't part of the model. Null where it is the last (passing over what is
    /// off with nothing to hand on, and a reference image, as the graph's result does), where nothing need be said.
    /// </summary>
    public static Notice? Said(AppState s, NodeId taken)
    {
        var at = s.Graph.IndexOf(taken);
        if (GraphResult.Of(s) is not { } last || last.Id == taken || at < 0)
        {
            return null;
        }

        var after = s.Graph.Nodes.Skip(at + 1).Where(n => !ShapeExport.SteppedOver(n, s.ResultOf(n.Id))).Select(n => Named(s, n.Id)).ToList();
        var rest = after.Count == 1
            ? $"{after[0]}, after it, gives no part, so isn't part of the model"
            : $"the {after.Count} nodes after it ({string.Join(", ", after)}) give no part, so aren't part of the model";
        return new Notice(Code, $"Took {Named(s, taken)}, the model's end, as the view shows it: {rest}.")
        {
            Try = "To export another node, select it (on the command line, name it with --node; for an assistant, with node).",
        };
    }

    // A node as these words name it: "node 3 (plate)", "node 4".
    internal static string Named(AppState s, NodeId id) =>
        $"{Tree.Label(s.Graph, id)}{(s.Graph.Find(id)?.Node.Name is { } name && !string.IsNullOrWhiteSpace(name) ? $" ({name})" : "")}";
}
