using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Scene;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- The editing tools (fillet, mirror, trim, extend): what they share. Each changes entities already drawn, so each
    // is made to the sketch's nodes directly, in one undo step, and judged before it's kept: one that would leave the
    // sketch failing, holding something twice, or with a warning it didn't have is refused, saying why (wrong must be
    // loud), and the sketch left as it was.

    /// <summary>An editing tool's click: what it picks, and when it has all it needs, the change.</summary>
    private static AppState EditClick(AppState s, SketchMode m, SketchView view, Point2D at, double tolerance) => m.Tool switch
    {
        SketchTool.Fillet => FilletClick(s, m, view, at, tolerance),
        SketchTool.Mirror => MirrorClick(s, m, view, at, tolerance),
        SketchTool.Trim => TrimClick(s, m, view, at, tolerance),
        SketchTool.Extend => ExtendClick(s, m, view, at, tolerance),
        _ when Copies(m.Tool) => CopyingClick(s, m, view, at, tolerance),
        _ => s,
    };

    /// <summary>What an editing tool would do with a click where the pointer is, drawn as the preview.</summary>
    private static IEnumerable<SketchStroke> EditPreview(AppState s, SketchMode m, SketchView? view, Point2D pointer, double tolerance) =>
        view is null ? [] : m.Tool switch
        {
            SketchTool.Fillet => FilletPreview(s, m, view, pointer),
            SketchTool.Trim => TrimPreview(view, pointer, tolerance),
            SketchTool.Extend => ExtendPreview(view, pointer, tolerance),
            _ when Copies(m.Tool) => CopyingPreview(s, m, view, pointer, tolerance),
            _ => [],
        };

    /// <summary>The bar saying why an editing tool didn't do what was asked, in the error colour; the sketch as it was. Kerf's
    /// own words, where there are any, go in <paramref name="detail"/>, shown where the app shows detail (the bar's tip).</summary>
    private static AppState Refuse(AppState s, SketchMode m, string why, string? detail = null) =>
        s with { Sketching = m with { Said = new SketchSaid(why, Problem: true) { Detail = detail }, Size = null } };

    /// <summary>
    /// A change an editing tool makes to the sketch's nodes: entities added (as the drawing's lines), put among the
    /// entities so whatever refers to them is below them; nodes taken away; each node kept changed (its points moved, its
    /// references moved to the new entities, given every entity's node by its name); then constraints and dimensions
    /// added at the end, some with a value given (by their place among them: a size typed).
    /// </summary>
    private sealed record Rewrite
    {
        public IReadOnlyList<string> Entities { get; init; } = [];

        public IReadOnlyList<string> Constraints { get; init; } = [];

        public IReadOnlyDictionary<int, Argument> Values { get; init; } = new Dictionary<int, Argument>();

        public IReadOnlySet<NodeId> Removing { get; init; } = new HashSet<NodeId>();

        public Func<Node, IReadOnlyDictionary<string, NodeId>, Node>? Change { get; init; }
    }

    // The sketch with a rewrite made, every entity first drawn where the solve put it (so moving one point doesn't let the
    // rest jump back to where they were drawn); null if it can't be written.
    private static Node? Rewritten(AppState s, NodeId node, Node sketch, SketchSolution solution, IReadOnlyDictionary<string, NodeId> ids, Rewrite r)
    {
        var placed = SketchNodes.WithPositions(sketch, solution, ids);
        var nodes = SketchNodes.NodesOf(placed);
        var reader = SketchText.Reader(s.Graph, node);
        var unit = s.Graph.Settings.Length;
        var made = new List<Node>();
        if (r.Entities.Count > 0)
        {
            if (SketchNodes.Add(placed, r.Entities, reader, unit).Sketch is not { } withEntities)
            {
                return null;
            }

            made = [.. SketchNodes.NodesOf(withEntities).Skip(nodes.Count)];
        }

        // New entities before the first constraint, so every reference to one is to a node above it.
        var kept = nodes.Where(n => !r.Removing.Contains(n.Id)).ToList();
        var first = kept.FindIndex(SketchNodes.IsConstraint);
        first = first < 0 ? kept.Count : first;
        var ordered = placed.WithBlocks(Block.Of(SketchNodes.Nodes, [.. kept.Take(first), .. made, .. kept.Skip(first)]));
        if (r.Change is { } change)
        {
            var named = SketchText.Ids(s.Graph, ordered);
            ordered = ordered.WithBlocks(Block.Of(SketchNodes.Nodes, [.. SketchNodes.NodesOf(ordered).Select(n => change(n, named))]));
        }

        if (r.Constraints.Count == 0)
        {
            return ordered;
        }

        var before = SketchNodes.NodesOf(ordered).Count;
        if (SketchNodes.Add(ordered, r.Constraints, reader, unit).Sketch is not { } added)
        {
            return null;
        }

        foreach (var (index, value) in r.Values)
        {
            var target = SketchNodes.NodesOf(added)[before + index].Id;
            added = SketchNodes.With(added, target, n => n.WithArgument("value", value));
        }

        return added;
    }

    /// <summary>
    /// An editing tool's change kept, one undo step, if the sketch with it is no worse than it was (<see cref="EditRefused"/>);
    /// else refused, saying why, and the sketch is left as it was. What's said of it, and what it took away or moved, go in
    /// the bar and the banner.
    /// </summary>
    private static AppState Commit(AppState s, SketchMode m, string tool, Rewrite rewrite, string said, IReadOnlyList<string> lost, SketchMode? next = null,
                                   string? banner = null)
    {
        if (s.Graph.Find(m.Node) is not { } place || SketchView.Of(s, m.Node) is not { } before)
        {
            return s;
        }

        // Through the one way a sketch is written (Redrawn); the rewrite draws every entity where the view's solve put it,
        // which is that very snapshot.
        var unwritten = false;
        var (changed, cant) = Redrawn(s, m.Node, (sketch, ids) => Rewritten(s, m.Node, sketch, before.Solution, ids, rewrite) ?? Unwritten(sketch));
        Node Unwritten(Node sketch)
        {
            unwritten = true;
            return sketch;
        }

        if (unwritten || changed is null)
        {
            return Refuse(s, m, cant ?? $"{tool} wasn't done: the change couldn't be written into the sketch, so the sketch was left as it was. Make it by hand instead.");
        }

        var edited = Commands.Edit(s, s.Graph.Replace(changed), s.Selected);
        if (EditRefused(tool, before, SketchView.Of(edited with { Results = s.Results, ResultsOf = edited.Graph }, m.Node), s.Graph.Settings.Length) is { } refused)
        {
            return s with { Sketching = m with { Said = refused, Size = null } };
        }

        var going = (next ?? m) with
        {
            Said = new SketchSaid(said, Problem: false)
            {
                Lost = lost.Count > 0 || banner is not null ? new SketchLost(tool, lost, edited.Graph) { Account = banner } : null,
            },
            Size = null,
        };
        return edited with { Sketching = going };
    }

    /// <summary>
    /// Why an editing tool's change is refused, judged on the sketch before it and with it, or null if it's kept: the
    /// sketch with it must be one Swarf can build and solve (<paramref name="after"/> null is one it couldn't build: an edit
    /// that can't be judged is refused, never kept unjudged), it must still solve if it did, and it must have no warning it
    /// didn't have (nothing held twice, nothing Kerf can't count for certain), as an editing tool must never leave the sketch
    /// worse. Said in the maker's words first, each constraint by what it holds, never by Kerf's id; Kerf's own words are the
    /// detail.
    /// </summary>
    public static SketchSaid? EditRefused(string tool, SketchView before, SketchView? after, Core.Values.NumberUnit? length = null)
    {
        const string left = "so the sketch was left as it was";
        if (after is null)
        {
            return new SketchSaid($"{tool} wasn't done: the sketch couldn't be built with the change, {left}. Make the change by hand instead, a step at a time.", Problem: true);
        }

        var solved = !before.State.StartsWith(NotSolved, StringComparison.Ordinal);
        if (solved && after.State.StartsWith(NotSolved, StringComparison.Ordinal))
        {
            var clash = Naming(after, ConstrainedSketches.InConflict(after.Solution.Diagnostics));
            return new SketchSaid($"{tool} wasn't done: with it, the sketch couldn't be solved{(clash.Length > 0 ? $" ({clash} can't all hold)" : "")}, {left}. " +
                                  "Take away what it would fight, or change a size, then try again.", Problem: true)
            {
                Detail = after.State,
            };
        }

        var had = Warnings(before);
        if (after.Solution.Diagnostics.FirstOrDefault(i => Warnings(after).GetValueOrDefault(i.Code.Value) > had.GetValueOrDefault(i.Code.Value)) is not { } issue)
        {
            return null;
        }

        var named = Naming(after, issue.Ids);
        var why = issue.Code == SketchingDiagnostics.Redundant
            ? $"with it, {(named.Length > 0 ? named : "something")} would hold what's already held, {left}. Take away one of the two holds first, then try again."
            : issue.Code == SketchingDiagnostics.Ambiguous
                ? $"with it, {(named.Length > 0 ? named : "two curves")} would only just touch, so how much the sketch is held couldn't be counted for certain, {left}. " +
                  "Join them where they touch first (a Coincident), then try again."
                : $"it would leave the sketch with a warning{(named.Length > 0 ? $" ({named})" : "")}, {left}.";
        return new SketchSaid($"{tool} wasn't done: {why}", Problem: true) { Detail = $"Kerf: {Core.Values.InWords.Kerfs(issue.Message, length ?? Core.Values.NumberUnit.Millimetre)}" };
    }

    // What Kerf's ids name, in words: each constraint by what it holds ("Tangent: h and arc1"), each entity by its name.
    private static string Naming(SketchView view, IEnumerable<string> ids)
    {
        var words = ids.Distinct(StringComparer.Ordinal)
                       .Select(id => view.Solution.Sketch.Constraints.FirstOrDefault(c => c.Id == id) is { } c ? Held(c)
                                   : Core.Sketching.SketchGeometry.Drawn(view.Solution).Any(e => e.Id == id) ? id
                                   : null)
                       .OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        return words.Count == 0 ? "" : words.Count == 1 ? words[0] : $"{string.Join("; ", words.SkipLast(1))} and {words[^1]}";
    }

    // ----- References between the sketch's nodes

    // A reference to an entity's point (line1.end).
    private static Argument PointOf(NodeId entity, string part) =>
        new PathReference(new NodeReference(entity), SchematiqList.Create<PathStep>(new NameStep(part)));

    // Whether an argument is a reference to an entity's point.
    private static bool IsPoint(Argument a, NodeId entity, string part) =>
        a is PathReference { Root: NodeReference r } p && r.Node == entity && p.Steps.Count == 1 && p.Steps[0] is NameStep n && n.Name == part;

    // Whether an argument is a reference to an entity itself.
    private static bool IsEntity(Argument a, NodeId entity) => a is NodeReference r && r.Node == entity;

    // Whether an argument refers to an entity at all, itself or a point of it.
    private static bool Refers(Argument a, NodeId entity) => IsEntity(a, entity) || a is PathReference { Root: NodeReference r } && r.Node == entity;

    // A node with each of its arguments mapped.
    private static Node Mapped(Node n, Func<Argument, Argument> map)
    {
        var changed = n;
        foreach (var (name, argument) in n.Arguments)
        {
            if (map(argument) is var to && !ReferenceEquals(to, argument))
            {
                changed = changed.WithArgument(name, to);
            }
        }

        return changed;
    }

    // A constraint node's kind ("coincident", "length").
    private static string? Kind(Node n) => SketchNodes.KindOf(n.Operation);

    /// <summary>A constraint or dimension in words, by what it holds and, for a dimension, its value as written: how what an
    /// editing tool takes away is named, never by Kerf's id.</summary>
    private static string Described(AppState s, NodeId sketch, SketchView view, IReadOnlyDictionary<NodeId, string> kerf, Node n)
    {
        if (!kerf.TryGetValue(n.Id, out var id) || view.Solution.Sketch.Constraints.FirstOrDefault(c => c.Id == id) is not { } c)
        {
            // A point's name is no constraint of the solve's, so it is told by the node itself: which name, and of what.
            return n.Operation == SketchNodes.RelationPrefix + SketchNodes.NameKind && view.Drawing.PointsNamed.FirstOrDefault(p => p.Name == n.Name) is { Point: { } point }
                ? $"Name: {n.Name}, on {point}" : SketchNodes.KindOf(n.Operation) ?? n.Operation;
        }

        var line = LineOf(s, sketch, id);
        var value = c.IsDimension && line?.IndexOf(" = ", StringComparison.Ordinal) is int at and >= 0 ? $" = {line[(at + 3)..]}" : "";
        return Held(c) + value;
    }

    // Each node's id in Kerf's solve, by the node.
    private static IReadOnlyDictionary<NodeId, string> KerfIds(AppState s, Node sketch) =>
        SketchText.Ids(s.Graph, sketch).GroupBy(kv => kv.Value).ToDictionary(g => g.Key, g => g.First().Key);

    private static Point2D Unit(Point2D v) => Math.Sqrt(v.X * v.X + v.Y * v.Y) is var l && l > 0 ? new Point2D(v.X / l, v.Y / l) : new Point2D(0, 0);

    private static Point2D Minus(Point2D a, Point2D b) => new(a.X - b.X, a.Y - b.Y);

    private static Point2D Plus(Point2D a, Point2D b, double by = 1) => new(a.X + b.X * by, a.Y + b.Y * by);

    private static double Dot(Point2D a, Point2D b) => a.X * b.X + a.Y * b.Y;

    private static double Cross(Point2D a, Point2D b) => a.X * b.Y - a.Y * b.X;

    // The line's end other than this one.
    private static string Other(string end) => end == "start" ? "end" : "start";

    private static Point2D End(SketchLine l, string end) => end == "start" ? l.Start : l.End;
}
