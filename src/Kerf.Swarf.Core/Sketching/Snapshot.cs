using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// A sketch's snapshot owed and filled (D11 and C20 of docs/format-4.md and docs/conventions.md, decided by the directing
/// session on 21 November 2026): its stored drawing and the stored places of its model edges are one record, the sketch as
/// it was last drawn, solved against the model as it then was (<see cref="SketchNodes.WithPositions"/>, the one writer).
/// A sketch with model edges and no place stored for any of them (a file written by an assistant, by hand, or by Swarf's own
/// tools, which never draw it in sketch mode) has no snapshot: it <b>owes</b> one, as a selector with nothing remembered
/// owes what it selects (D6). The graph it is owed by pays it from its own evaluation: the evaluator reports each owing
/// sketch's snapshot written whole from the solve it worked out (<see cref="SketchNodes.Solved.Snapshot"/>), and a
/// <b>fill</b> gives it to the sketch, every geometry's position and every model edge's place together, never one half.
/// <para>
/// What it is owed has no identity of its own in memory, as a selector's has (<see cref="Owed"/>): a sketch is a node, and
/// a node carries nothing the file doesn't. It doesn't need one. Every edit that writes a position into a sketch with model
/// edges goes through the one function that first brings its snapshot up to date (SketchCommands.Redrawn, and the net
/// under every edit, SketchCommands.InStep), which stores every model edge's place: the sketch no longer owes. So a sketch
/// that still owes, in any later graph, holds the very drawing it held when its debt appeared, but for nodes taken away.
/// The debt is the sketch's, by its id; and a payment is given only to a sketch whose drawing it <see cref="Fits"/>, so
/// positions solved from one drawing are never written over another.
/// </para>
/// </summary>
public static class Snapshot
{
    /// <summary>The warning on a sketch whose snapshot is still owed where it is worked out: its model edges have no place
    /// remembered, so a change to the model can't be followed surely.</summary>
    public const string NotRemembered = "swarf.model-edges-not-remembered";

    /// <summary>Whether a sketch owes its snapshot: it has a model edge, and no model edge of it has a place stored.</summary>
    public static bool Owes(Node sketch) =>
        sketch.Operation == Flow.Sketch && SketchNodes.NodesOf(sketch).Where(ModelEdges.Is).ToList() is { Count: > 0 } edges &&
        edges.All(e => ModelEdges.Projection.Stored(e) is null);

    /// <summary>Every sketch in a graph that owes its snapshot: the graph's nodes, then each function's body.</summary>
    public static IEnumerable<Node> Owing(Graph graph) => graph.EveryNode().Where(Owes);

    /// <summary>
    /// Whether a snapshot paid for a sketch as it was drawn (<paramref name="drawn"/>, the sketch as the graph that paid held
    /// it) may be given to the sketch as another graph holds it (<paramref name="now"/>): the same sketch, and each of its
    /// geometry and model edges there, with the positions it had (every argument but a model edge's selector and whether it
    /// is construction). A node taken away since is no matter; one added or moved is another drawing.
    /// </summary>
    public static bool Fits(Node drawn, Node now)
    {
        if (drawn.Id != now.Id)
        {
            return false;
        }

        var then = SketchNodes.NodesOf(drawn).Where(SketchNodes.IsGeometry).ToDictionary(n => n.Id);
        return SketchNodes.NodesOf(now).Where(SketchNodes.IsGeometry).All(n => then.TryGetValue(n.Id, out var was) && SamePositions(was, n));
    }

    /// <summary>
    /// A sketch given the snapshot it is owed: each of its geometry and model edges with its positions (or its place) as
    /// the snapshot has them, and everything else as the sketch has it (a name, a constraint, a value changed since). Every
    /// one or none: null where the snapshot hasn't every node the sketch has, which is then not its snapshot.
    /// </summary>
    public static Node? Filled(Node now, Node snapshot)
    {
        var paid = SketchNodes.NodesOf(snapshot).Where(SketchNodes.IsGeometry).ToDictionary(n => n.Id);
        if (!SketchNodes.NodesOf(now).Where(SketchNodes.IsGeometry).All(n => paid.ContainsKey(n.Id)))
        {
            return null;
        }

        var nodes = SketchNodes.NodesOf(now).Select(n => SketchNodes.IsGeometry(n) ? WithPositions(n, paid[n.Id]) : n).ToSchematiqList();
        var filled = now.WithBlock(SketchNodes.Nodes, nodes);
        return Equals(filled, now) ? now : filled;
    }

    /// <summary>
    /// A graph with every sketch that owes its snapshot, and that <paramref name="paid"/> has one for, given it, wherever it
    /// is (its blocks, a function's body). The same graph if none is. A fill: the sketch is the same sketch, now remembering
    /// where its model edges were.
    /// </summary>
    public static Graph Filled(Graph graph, Func<Node, Node?> paid)
    {
        var filled = graph;
        foreach (var sketch in Owing(graph).ToList())
        {
            // The sketch as it is now in the graph being built (a sketch is never inside another, but its owner may be
            // filled before it).
            if (filled.Find(sketch.Id) is { Node: var current } && paid(current) is { } snapshot && Filled(current, snapshot) is { } given &&
                !ReferenceEquals(given, current))
            {
                filled = filled.Replace(given);
            }
        }

        return filled;
    }

    /// <summary>
    /// Whether <paramref name="copy"/> is a copy of <paramref name="original"/> made while it owed its snapshot (a sketch
    /// duplicated or pasted): another sketch holding the same drawing, node for node in its block's order, each with the
    /// positions the original's has, and each model edge's selector the same selector, by what it is owed
    /// (<see cref="Selector.Owed"/>, which a copy keeps). Such a copy takes its original's answer, as a selector's does
    /// (D6), rather than being paid by its own, later graph.
    /// </summary>
    public static bool Copies(Node original, Node copy)
    {
        var (a, b) = (Geometry(original), Geometry(copy));
        return original.Id != copy.Id && a.Count == b.Count && a.Count > 0 &&
               a.Zip(b).All(p => SamePositions(p.First, p.Second) &&
                                 (!ModelEdges.Is(p.First) || p.First.Arguments.GetValueOrDefault(ModelEdges.Of) is Selector x &&
                                  p.Second.Arguments.GetValueOrDefault(ModelEdges.Of) is Selector y && ReferenceEquals(x.Owed, y.Owed) &&
                                  Literals.Same(x.Of, y.Of)));
    }

    /// <summary>The snapshot paid for <paramref name="drawn"/> carried onto a copy of it (<see cref="Copies"/>): each of the
    /// copy's nodes given the positions its counterpart, by order, has in the snapshot. Null where the copy isn't one.</summary>
    public static Node? Translated(Node snapshot, Node drawn, Node copy)
    {
        if (!Copies(drawn, copy))
        {
            return null;
        }

        var paid = SketchNodes.NodesOf(snapshot).Where(SketchNodes.IsGeometry).ToDictionary(n => n.Id);
        var counterpart = Geometry(copy).Zip(Geometry(drawn)).ToDictionary(p => p.First.Id, p => p.Second.Id);
        if (!counterpart.Values.All(paid.ContainsKey))
        {
            return null;
        }

        var nodes = SketchNodes.NodesOf(copy).Select(n => SketchNodes.IsGeometry(n) ? WithPositions(n, paid[counterpart[n.Id]]) : n).ToSchematiqList();
        return copy.WithBlock(SketchNodes.Nodes, nodes);
    }

    private static List<Node> Geometry(Node sketch) => [.. SketchNodes.NodesOf(sketch).Where(SketchNodes.IsGeometry)];

    // A geometry's or model edge's arguments that say where it is: all but its selector and whether it is construction.
    private static bool Positional(string name) => name is not (ModelEdges.Of or "construction");

    private static bool SamePositions(Node a, Node b) =>
        a.Operation == b.Operation &&
        a.Arguments.Where(x => Positional(x.Key)).All(x => b.Arguments.TryGetValue(x.Key, out var y) && Equals(x.Value, y)) &&
        b.Arguments.Keys.Where(Positional).All(a.Arguments.ContainsKey);

    // A node with its positions as another (the same node, in a snapshot) has them.
    private static Node WithPositions(Node node, Node from)
    {
        var arguments = node.Arguments;
        foreach (var name in arguments.Keys.Where(Positional).ToList())
        {
            arguments = arguments.Remove(name);
        }

        foreach (var (name, value) in from.Arguments.Where(x => Positional(x.Key)))
        {
            arguments = arguments.SetItem(name, value);
        }

        return node with { Arguments = arguments };
    }
}
