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
        if (s.Sketching is not { } m || s.Graph.Find(m.Node) is not { Node: var sketch } || Commands.HeldTwice(s.Graph) is not null ||
            SketchText.Of(s.Graph, sketch).Problem is not null ||
            Going(s, m, sketch) is not { Count: > 0 } going)
        {
            return null;
        }

        var name = Called(s, m, sketch, going);
        var (graph, told) = Planning(s.Graph, registry, sketch, going, name);
        return new Deletion(going.Count == 1 ? going.First() : null, name, graph, told);
    }

    // What some of a sketch's nodes going does, as one delete: each goes as a delete in the graph takes it, the last in the
    // sketch first: a sketch's nodes refer only to those above them, so whatever among them uses another has gone before
    // it, and only what is left (what isn't going) is handed on or left missing. Every input so changed, and what nothing
    // uses now, is said as one delete's, of what is called so.
    private static (Graph After, Told Told) Planning(Graph graph, Registry registry, Node sketch, IReadOnlySet<NodeId> going, string name)
    {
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

        return (graph, new Told
        {
            Deleted = name, Changes = changes, Missing = missing, Owners = owners,
            Unused = [.. unused.Where(u => !going.Contains(u)).Distinct()],
        });
    }

    /// <summary>
    /// An edit of a sketch's drawing made other than by selecting and deleting (the assistants' tools, from a chat, MCP or
    /// the command line: an entity removed with what holds it, a drawing given whole), as a delete in sketch mode makes it:
    /// whatever the edit takes out of the sketch that something else used (a path from outside, <c>outline.top.length</c>;
    /// a dimension of the sketch that used a named one) is left missing, saying what was deleted, never left naming nothing
    /// to fail later as a bad path, or to come to mean something added under the same name; and what was left missing is in
    /// the edit's account (<see cref="Told"/>), for the reply to say, as an assistant can't be asked first. Through the one
    /// writer of a sketch (<see cref="Redrawn"/>); one undo step. The state, or why it wasn't made.
    /// </summary>
    public static (AppState? State, string? Refused) Rewritten(AppState s, Registry registry, NodeId sketch, Func<Node, Node> change, NodeId? select = null)
    {
        if (s.Graph.Find(sketch) is not { Node: var before })
        {
            return (null, "Nothing was changed: that sketch is no longer in the graph.");
        }

        if (Commands.HeldTwice(s.Graph) is { } twice)
        {
            return (null, twice);
        }

        var kept = SketchNodes.NodesOf(change(before)).Select(n => n.Id).ToHashSet();
        var going = SketchNodes.NodesOf(before).Select(n => n.Id).Where(id => !kept.Contains(id)).ToHashSet();
        if (going.Count == 0)
        {
            var (drawn, refused) = Redrawn(s, sketch, (k, _) => change(k));
            return drawn is null ? (null, refused)
                : (ReferenceEquals(drawn, before) ? s : Commands.Edit(s, s.Graph.Replace(drawn), select ?? s.Selected), null);
        }

        var (after, told) = Planning(s.Graph, registry, before, going, Gone(before, going));
        var planned = after.Find(sketch)!.Node;
        var (edited, problem) = Redrawn(s, sketch, (k, _) => Planned(change(k), before, planned));
        if (edited is null)
        {
            return (null, problem);
        }

        var graph = Names.OnDemand(after.Replace(edited), registry);
        return (Commands.Edit(s, graph, select ?? s.Selected, told.Any ? told : null), null);
    }

    // What an edit took out of a sketch, in its words: the geometry by name ("top", "top and right"), with how many
    // constraints and dimensions went with it; with no geometry, the constraints and dimensions themselves.
    private static string Gone(Node sketch, IReadOnlySet<NodeId> going)
    {
        var nodes = SketchNodes.NodesOf(sketch).Where(n => going.Contains(n.Id)).ToList();
        string Of(Node n) => n.Name ?? SketchNodes.Called(sketch, n);
        var geometry = nodes.Where(SketchNodes.IsGeometry).Select(Of).ToList();
        var said = geometry.Count > 0 ? geometry : nodes.Select(Of).ToList();
        var list = said.Count == 1 ? said[0] : $"{string.Join(", ", said.Take(said.Count - 1))} and {said[^1]}";
        var held = geometry.Count > 0 ? nodes.Count - geometry.Count : 0;
        var it = geometry.Count == 1 ? "it" : "them";
        return held switch
        {
            0 => list,
            1 => $"{list}, with the constraint or dimension on {it}",
            _ => $"{list}, with the {held} constraints and dimensions on {it}",
        };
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

        // A sketch whose drawing can't be read (two things of one name, from a file) has no id that means one thing: said,
        // and nothing deleted, never a guess at which was meant.
        if (s.Graph.Find(m.Node) is { } place && SketchText.Of(s.Graph, place.Node).Problem is { } unreadable)
        {
            return s with { Sketching = m with { Said = new SketchSaid($"Nothing was deleted: {char.ToLowerInvariant(unreadable[0])}{unreadable[1..]}", Problem: true) } };
        }

        if (Commands.HeldTwice(s.Graph) is { } twice)
        {
            return s with { Sketching = m with { Said = new SketchSaid(twice, Problem: true) } };
        }

        if (DeletionOf(s, registry) is not { } plan)
        {
            // A pattern's copy or an offset's curve (C20) is made by its node, never deleted on its own.
            if (m.Selected.Select(x => x.Split('.')[0]).FirstOrDefault(x => x.Contains('/', StringComparison.Ordinal)) is { } copy)
            {
                var maker = copy.Split('/')[0].Split('[')[0];
                return s with
                {
                    Sketching = m with
                    {
                        Said = new SketchSaid($"{copy} can't be deleted on its own: it is made by {maker}, from what {maker} copies. Change {maker}'s count (or its " +
                                              $"distance) in the inspector for fewer, or select {maker} in the graph and delete it.", Problem: true),
                    },
                };
            }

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
        var after = Selecting(deleted, deleted.Sketching ?? m, []);
        // What a curve's helpers did with it (went with it, or stayed), or what a helper's going does to its curve, is said
        // in the bar, as nothing else would say it of a delete nothing outside the sketch used.
        return Touches(before, m, s) && after.Sketching is { } done ? after with { Sketching = done with { Said = new SketchSaid($"Deleted {plan.Name}.", false) } } : after;
    }

    /// <summary>
    /// What goes, in the sketch's words, as the question and what the edit changed say it: what the maker selected, by its
    /// name as the sketch shows it (<see cref="SketchNodes.Called"/> for one unnamed), a point by the line or curve it is on,
    /// which goes whole with it (a point of a line can't go by itself: taking only what holds it would quietly unjoin it,
    /// as before); then what holds what goes, which goes with it: "bottom (the line the point bottom.end is on), with the
    /// 5 constraints and dimensions on it".
    /// </summary>
    private static string Called(AppState s, SketchMode m, Node sketch, HashSet<NodeId> going)
    {
        var nodes = SketchNodes.NodesOf(sketch).ToDictionary(n => n.Id);
        string Of(NodeId id) => nodes[id].Name ?? Tree.Label(s.Graph, id);
        var ids = SketchText.Ids(s.Graph, sketch);
        var chosen = new List<NodeId>();
        var said = new List<string>();
        if (m.Selected.Count == 0)
        {
            chosen.AddRange(going);
            said.AddRange(going.Select(Of));
        }
        else
        {
            foreach (var selected in m.Selected)
            {
                var entity = selected.Split('.')[0];
                if (!ids.TryGetValue(entity, out var node) || chosen.Contains(node))
                {
                    continue;
                }

                chosen.Add(node);
                var kind = SketchNodes.KindOf(nodes[node].Operation) ?? "shape";
                said.Add(selected.Contains('.', StringComparison.Ordinal) ? $"{Of(node)} (the {kind} the point {selected} is on)" : Of(node));
            }
        }

        // A helper chosen by itself: what deleting it does to the curve it was made for.
        for (var k = 0; k < chosen.Count; k++)
        {
            if (HelperOf(nodes.Values, nodes[chosen[k]]) is { } curve && !chosen.Contains(curve.Id))
            {
                var what = nodes[chosen[k]].Name!.EndsWith("_closing", StringComparison.Ordinal)
                    ? $"{Of(curve.Id)}'s closing leg: without it {Of(curve.Id)} still closes, but with a corner where it began"
                    : $"one of {Of(curve.Id)}'s axes: its two quadrant points go with it";
                said[k] = $"{said[k]} ({what})";
            }
        }

        // The helpers that go with a curve, and those that stay as something else holds them.
        var (helpers, staying) = Helpers(nodes.Values, chosen.ToHashSet());
        var list = said.Count switch
        {
            1 => said[0],
            _ => $"{string.Join(", ", said.Take(said.Count - 1))} and {said[^1]}",
        };
        if (helpers.Count > 0)
        {
            list += $", with {(helpers.Count == 1 ? "its helper" : "its helpers")} {And(helpers.Select(Of).ToList())}";
        }

        var held = going.Where(g => !chosen.Contains(g) && !helpers.Contains(g)).ToList();
        var it = chosen.Count == 1 ? "it" : "them";
        var stays = staying.Count == 0 ? ""
            : $" ({And(staying.Select(Of).ToList())}, drawn as {(staying.Count == 1 ? "its helper, stays" : "its helpers, stay")}, as something else holds {(staying.Count == 1 ? "it" : "them")})";
        return held.Count switch
        {
            0 => list,
            1 => $"{list}, with {Of(held[0])}, which holds {it}",
            _ => $"{list}, with the {held.Count} constraints and dimensions on {it}",
        } + stays;
    }

    /// <summary>
    /// The rule for what a drawing tool made as a curve's helpers (C20, 22 November 2026): a construction line named for
    /// the curve (<c>ID_major_axis</c>, <c>ID_minor_axis</c>, <c>ID_closing</c>, as the Ellipse and Spline tools name them)
    /// is the curve's helper while every constraint and dimension on it names the curve too. Deleting the curve deletes such
    /// a helper with it, in the same step; one that something else has come to hold (a dimension of an axis, a point joined
    /// to its end) stays, and the delete says so. Null where a node is no helper.
    /// </summary>
    private static Node? HelperOf(IEnumerable<Node> sketch, Node node)
    {
        var nodes = sketch.ToList();
        if (!SketchNodes.IsGeometry(node) || node.Name is not { } name ||
            node.Arguments.GetValueOrDefault("construction") is not Literal { Value: Core.Values.BooleanValue { Boolean: true } })
        {
            return null;
        }

        return nodes.FirstOrDefault(c => SketchNodes.IsGeometry(c) && c.Id != node.Id && c.Name is { } curve &&
                                         (name == $"{curve}_major_axis" || name == $"{curve}_minor_axis" || name == $"{curve}_closing"));
    }

    // Whether a delete in sketch mode concerns a curve's helpers: one selected, or a curve selected that has any.
    private static bool Touches(Node sketch, SketchMode m, AppState s)
    {
        var nodes = SketchNodes.NodesOf(sketch).ToList();
        var ids = SketchText.Ids(s.Graph, sketch);
        var chosen = m.Selected.Select(id => ids.TryGetValue(id.Split('.')[0], out var node) ? node : (NodeId?)null).OfType<NodeId>().ToHashSet();
        var (going, staying) = Helpers(nodes, chosen);
        return going.Count > 0 || staying.Count > 0 || nodes.Any(n => chosen.Contains(n.Id) && HelperOf(nodes, n) is not null);
    }

    // Of the curves going, their helpers that go with them, and those that stay as something else holds them.
    private static (List<NodeId> Going, List<NodeId> Staying) Helpers(IEnumerable<Node> sketch, IReadOnlySet<NodeId> curves)
    {
        var nodes = sketch.ToList();
        static bool Names(Node constraint, NodeId id) => constraint.Arguments.Values.Any(a =>
            a is NodeReference r && r.Node == id || a is PathReference { Root: NodeReference p } && p.Node == id);
        var (going, staying) = (new List<NodeId>(), new List<NodeId>());
        foreach (var helper in nodes.Where(n => !curves.Contains(n.Id) && HelperOf(nodes, n) is { } curve && curves.Contains(curve.Id)))
        {
            var curve = HelperOf(nodes, helper)!;
            var on = nodes.Where(n => SketchNodes.IsConstraint(n) && Names(n, helper.Id)).ToList();
            (on.All(c => Names(c, curve.Id)) ? going : staying).Add(helper.Id);
        }

        return (going, staying);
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
        // A curve's helpers held only to it go with it (HelperOf).
        foreach (var helper in Helpers(nodes, geometry).Going)
        {
            going.Add(helper);
            geometry.Add(helper);
        }

        foreach (var n in nodes.Where(n => SketchNodes.IsConstraint(n) && n.Arguments.Values.Any(a =>
                     a is NodeReference r && geometry.Contains(r.Node) || a is PathReference { Root: NodeReference p } && geometry.Contains(p.Node))))
        {
            going.Add(n.Id);
        }

        return going;
    }

    // The sketch as drawn (perhaps redrawn where its positions were written afresh), with what the plan took away gone (what
    // the drawing adds kept) and what the plan changed in an input changed: an argument the plan left as it was is the
    // drawn one.
    private static Node Planned(Node drawn, Node before, Node planned)
    {
        var was = SketchNodes.NodesOf(before).ToDictionary(n => n.Id);
        var now = SketchNodes.NodesOf(planned).ToDictionary(n => n.Id);
        var kept = new List<Node>();
        foreach (var node in SketchNodes.NodesOf(drawn))
        {
            if (!now.TryGetValue(node.Id, out var after))
            {
                // New in what was drawn (an edit that adds as it removes, such as a drawing given whole): kept as drawn,
                // since the plan, made from the sketch before, never saw it. Only what was there before can be deleted.
                if (!was.ContainsKey(node.Id))
                {
                    kept.Add(node);
                }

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
