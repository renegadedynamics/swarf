using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- Deleting what's selected in sketch mode, as the app's rule for deleting says (D2 of docs/format-4.md)

    /// <summary>
    /// What deleting what's selected in sketch mode would do, worked out before it is done, as a delete in the graph is
    /// (<see cref="Deleting.Plan"/>), so the maker can be asked where something else uses what goes: a Number a dimension
    /// takes its value from, a named dimension another dimension or a node after the sketch uses (<c>base.width</c>), a
    /// line whose length a Number halves. What goes is what's selected in the sketch (an entity whole, for one of its
    /// points, with the constraints and dimensions on it, as other CAD programs do), or, with nothing selected there, the
    /// sketch's own node selected in the graph (a Number or a Calculate). Null where there is nothing to delete.
    /// </summary>
    public static Deletion? DeletionOf(AppState s, Registry registry)
    {
        if (s.Sketching is not { } m || s.Graph.Find(m.Node) is not { Node: var sketch } || Going(s, m, sketch) is not { Count: > 0 } going)
        {
            return null;
        }

        // Each goes as a delete in the graph takes it, the last in the sketch first: a sketch's nodes refer only to those
        // above them, so whatever among them uses another has gone before it, and only what is left (what isn't going)
        // is handed on or left missing. Every input so changed, and what nothing uses now, is said as one delete's.
        var graph = s.Graph;
        var (changes, missing, owners, unused) = (new List<InputChange>(), new List<InputChange>(), new List<OwnerChange>(), new List<NodeId>());
        foreach (var id in SketchNodes.NodesOf(sketch).Select(n => n.Id).Where(going.Contains).Reverse())
        {
            if (Deleting.Plan(graph, registry, id) is not { } plan)
            {
                continue;
            }

            changes.AddRange(plan.Told.Changes);
            missing.AddRange(plan.Told.Missing);
            owners.RemoveAll(o => plan.Told.Owners.Any(p => p.Owner == o.Owner && p.Block == o.Block));
            owners.AddRange(plan.Told.Owners);
            unused.AddRange(plan.Told.Unused);
            graph = plan.After;
        }

        var name = going.Count == 1 && SketchNodes.NodesOf(sketch).FirstOrDefault(n => n.Id == going.First()) is { } one ? one.Name ?? Tree.Label(s.Graph, one.Id) : $"the {going.Count} selected in {sketch.Name ?? "the sketch"}";
        var told = new Told
        {
            Deleted = name, Changes = changes, Missing = missing, Owners = owners,
            Unused = [.. unused.Where(u => !going.Contains(u)).Distinct()],
        };
        return new Deletion(going.Count == 1 ? going.First() : null, name, graph, told);
    }

    /// <summary>
    /// Deletes what's selected in sketch mode (<see cref="DeletionOf"/>), one undo step: what used it handed on or left
    /// missing as a delete in the graph leaves it, each missing input saying what it was, and the sketch failing, naming
    /// it, where a dimension's value went. With nothing to delete, the bar says so: the key never does nothing unseen.
    /// </summary>
    public static AppState Delete(AppState s, Registry registry)
    {
        if (s.Sketching is not { } m)
        {
            return s;
        }

        if (DeletionOf(s, registry) is not { } plan)
        {
            return s with { Sketching = m with { Said = new SketchSaid("Nothing is selected in the sketch to delete: click a line, a point or a dimension first.", Problem: true) } };
        }

        // The sketch as the plan leaves it, through the one writer of its positions (Redrawn), and every node outside it
        // as the plan leaves it (an input left missing after the sketch). An input the plan changed in the sketch is
        // taken from the plan; every other is as the sketch was redrawn.
        var before = s.Graph[m.Node];
        var planned = plan.After.Find(m.Node)!.Node;
        var (edited, problem) = Redrawn(s, m.Node, (sketch, _) => Planned(sketch, before, planned));
        if (edited is null)
        {
            return s with { Sketching = m with { Said = new SketchSaid(problem!, Problem: true) } };
        }

        var graph = Names.OnDemand(plan.After.Replace(edited), registry);
        var deleted = Commands.Edit(s, graph, m.Node, plan.Told.Any ? plan.Told : null);
        return Selecting(deleted, deleted.Sketching ?? m, []);
    }

    // What goes: the entities selected in the sketch (a point's entity whole), the constraints and dimensions on them, and
    // the constraints, dimensions, Numbers and Calculates selected; with nothing selected in the sketch, the sketch's own
    // node selected in the graph.
    private static HashSet<NodeId>? Going(AppState s, SketchMode m, Node sketch)
    {
        var nodes = SketchNodes.NodesOf(sketch);
        if (m.Selected.Count == 0)
        {
            return s.Selected is { } chosen && chosen != m.Node && nodes.Any(n => n.Id == chosen) ? [chosen] : null;
        }

        var ids = SketchText.Ids(s.Graph, sketch);
        var going = m.Selected.Select(id => ids.TryGetValue(id.Split('.')[0], out var node) ? node : (NodeId?)null).OfType<NodeId>().ToHashSet();
        var geometry = nodes.Where(n => going.Contains(n.Id) && SketchNodes.IsGeometry(n)).Select(n => n.Id).ToHashSet();
        foreach (var n in nodes.Where(n => SketchNodes.IsConstraint(n) && n.Arguments.Values.Any(a =>
                     a is NodeReference r && geometry.Contains(r.Node) || a is PathReference { Root: NodeReference p } && geometry.Contains(p.Node))))
        {
            going.Add(n.Id);
        }

        return going;
    }

    // The sketch as drawn (perhaps redrawn where its positions were written afresh), with what the plan took away gone and
    // what the plan changed in an input changed: an argument the plan left as it was is the drawn one.
    private static Node Planned(Node drawn, Node before, Node planned)
    {
        var was = SketchNodes.NodesOf(before).ToDictionary(n => n.Id);
        var now = SketchNodes.NodesOf(planned).ToDictionary(n => n.Id);
        var kept = new List<Node>();
        foreach (var node in SketchNodes.NodesOf(drawn))
        {
            if (!now.TryGetValue(node.Id, out var after))
            {
                continue; // deleted
            }

            var arguments = node.Arguments;
            if (was.TryGetValue(node.Id, out var old))
            {
                foreach (var name in old.Arguments.Keys.Union(after.Arguments.Keys).ToList())
                {
                    var (a, b) = (old.Arguments.GetValueOrDefault(name), after.Arguments.GetValueOrDefault(name));
                    if (!ReferenceEquals(a, b)) // the plan sets only what it changes
                    {
                        arguments = b is null ? arguments.Remove(name) : arguments.SetItem(name, b);
                    }
                }
            }

            kept.Add(node with { Arguments = arguments });
        }

        return drawn.WithBlocks(Block.Of(SketchNodes.Nodes, [.. kept]));
    }
}
