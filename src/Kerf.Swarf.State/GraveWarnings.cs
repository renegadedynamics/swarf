using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// The warnings as serious as an error (<see cref="Notice.Grave"/>: a check that met a bug in Kerf) that stand on what a
/// surface takes, so it is never presented as checked: a node's own and those carried to it from what it was made from
/// (they travel, as <see cref="Notice.RaisedAt"/> says), and those of a list's items or a group's values, which a whole
/// model's export takes; each once, named by the node it was raised at. An export's notes and Check fit say them first.
/// </summary>
public static class GraveWarnings
{
    /// <summary>The grave warnings on <paramref name="node"/>'s result, each said of the node it was raised at, "On pattern
    /// (node 2): …", for a surface to label as serious as an error (<see cref="NodeText.GraveLabel"/>).</summary>
    public static IReadOnlyList<Notice> On(AppState s, NodeId node)
    {
        var found = new List<Notice>();
        Gather(s.ResultOf(node), found);
        return [.. found.Distinct().Select(w => w with { Message = $"On {Named(s, w.RaisedAt ?? node)}: {w.Carrying.Message}" })];
    }

    private static void Gather(Value? value, List<Notice> found)
    {
        if (value is null)
        {
            return;
        }

        found.AddRange(value.Warnings.Where(w => w.Grave));
        switch (value)
        {
            case ListValue list:
                foreach (var item in list.Items)
                {
                    Gather(item, found);
                }

                break;
            case AssemblyValue assembly:
                foreach (var part in assembly.Parts)
                {
                    Gather(part.Placed, found);
                }

                break;
            case PlacedValue placed:
                Gather(placed.Shape, found);
                break;
            case GroupValue group:
                foreach (var named in group.Named.Values)
                {
                    Gather(named, found);
                }

                Gather(group.Shape, found);
                break;
        }
    }

    private static string Named(AppState s, NodeId id) =>
        s.Graph.Find(id) is { } found ? found.Node.Name is { } name ? $"{name} ({Tree.Label(s.Graph, id)})" : Tree.Label(s.Graph, id) : "a node";
}
