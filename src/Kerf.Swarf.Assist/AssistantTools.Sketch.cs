using System.Globalization;
using System.Text;
using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using SketchDrawing = Kerf.Swarf.Core.Sketching.Drawing;

namespace Kerf.Swarf.Assist;

/// <summary>
/// The sketch tools (C20, C21; docs/constrained-sketches.md part 5): what an assistant needs to build a sketch
/// and check it, as a maker does in sketch mode. A sketch's state in words (fully constrained, what's free, what
/// conflicts) is what tells the assistant its sketch is done; every edit is to the drawing's text, one undo step.
/// </summary>
public sealed partial class AssistantTools
{
    /// <summary>
    /// A sketch in full: its state (fully constrained, what's free, what conflicts), every entity where the
    /// solve put it, every constraint and dimension with its id and how it stands, the numbers in it, and its drawing a
    /// line at a time.
    /// </summary>
    public async Task<string> Sketch(string node, CancellationToken cancellationToken = default)
    {
        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        var id = SketchNode(node);
        var sketch = Graph[id];
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Sketch {Line(sketch)}");
        if (SketchView.Of(workspace.State, id) is not { } view)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Its drawing can't be read or built: {Result(workspace.State.ResultOf(id))}");
        }
        else
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"State: {view.State}");
            text.AppendLine(CultureInfo.InvariantCulture, $"Entities, where the solve put them ({Graph.Settings.Length.Key}):");
            var ids = SketchText.Ids(Graph, sketch);
            foreach (var e in Core.Sketching.SketchGeometry.Drawn(view.Solution))
            {
                var state = view.Entities.FirstOrDefault(x => x.Id == e.Id);
                var free = state is { Free.Count: > 0 } ? $"  free: {string.Join(", ", state.Free)}" : "";
                var construction = state?.Construction == true ? " (construction)" : "";
                // A model edge (F11b): the edge of the model it is, by its selector, which the drawing's text doesn't carry.
                var modelEdge = state?.Kind == Core.Sketching.ModelEdges.Kind && ids.TryGetValue(e.Id, out var edgeNode) &&
                                Graph.Find(edgeNode)?.Node.Arguments.GetValueOrDefault(Core.Sketching.ModelEdges.Of) is Selector edge
                    ? $" (a model edge, held where the model puts it: {Selectors.Written(Graph, edgeNode, edge)})"
                    : "";
                // A pattern's copy or an offset's curve (C20): worked out from what it copies, which is what to move or size.
                var derived = e.Id.Contains('/', StringComparison.Ordinal)
                    ? $" (made by {e.Id.Split('/')[0].Split('[')[0]}, from {e.Id[(e.Id.LastIndexOf('/') + 1)..]}: it follows that, and can be held to but not moved)"
                    : "";
                text.AppendLine(CultureInfo.InvariantCulture, $"  {e.Id}: {Place(e, Graph.Settings.Length)}{construction}{modelEdge}{derived}{free}");
            }

            text.AppendLine("Constraints and dimensions (id: line):");
            foreach (var c in view.Constraints)
            {
                var note = c.Kind switch { SketchMark.Conflict => "  IN CONFLICT", SketchMark.Warning => "  worth a look", _ => "" };
                text.AppendLine(CultureInfo.InvariantCulture, $"  {c.Id}: {c.Line}{note}");
            }
        }

        // Its numbers: Number nodes in it, which its dimensions can use by name.
        var numbers = Core.Sketching.SketchNodes.NodesOf(sketch).Where(n => !Core.Sketching.SketchNodes.InSketchOnly(n.Operation)).ToList();
        text.AppendLine(numbers.Count == 0 ? "Numbers in it: none." : "Numbers in it:");
        foreach (var d in numbers)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {Line(d)}");
        }

        text.AppendLine("Drawing:");
        text.Append(DrawingText(sketch));
        return text.ToString();
    }

    private static string Place(SketchEntity e, NumberUnit unit)
    {
        string N(double x) => (Math.Round(unit.FromValue(x), 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture);
        string P(Point2D p) => $"({N(p.X)}, {N(p.Y)})";
        return e switch
        {
            SketchLine l => $"line {P(l.Start)} to {P(l.End)}, {N(Math.Sqrt(Math.Pow(l.End.X - l.Start.X, 2) + Math.Pow(l.End.Y - l.Start.Y, 2)))} long",
            SketchCircle c => $"circle at {P(c.Center)}, radius {N(c.Radius)}",
            SketchArc a => $"arc about {P(a.Center)} from {P(a.Start)} to {P(a.End)}, radius {N(a.Radius)}, {N(a.SweepAngle.Degrees)}°",
            SketchPoint p => $"point {P(p.Position)}",
            SketchEllipse el => $"ellipse about {P(el.Center)}, its major axis to {P(el.MajorAxisEnd)}, radii {N(el.MajorRadius)} and {N(el.MinorRadius)}",
            SketchSpline s => $"spline of {s.ControlPoints.Length} control points from {P(s.Start)} to {P(s.End)}, through only its ends: " +
                              string.Join(" ", s.ControlPoints.Select(P)),
            _ => e.Id,
        };
    }

    /// <summary>Adds lines to a sketch's drawing (entities, constraints, dimensions), checked before they're kept: a line
    /// that can't be read is refused, saying which and why. One undo step.</summary>
    public async Task<string> SketchAdd(string node, string lines, CancellationToken cancellationToken = default)
    {
        // The model worked out first: what is added is at the positions the solve shows now, so the drawing beside it is
        // brought up to date from the same solve (SketchCommands.Redrawn).
        await Settled(cancellationToken).ConfigureAwait(false);
        var id = SketchNode(node);
        var before = DrawingText(Graph[id]);
        var added = lines.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToList();
        if (added.Count == 0)
        {
            throw new AssistException("sketch_add needs lines to add, one entity, constraint or dimension a line.");
        }

        if (Core.Sketching.SketchNodes.Add(Graph[id], added, SketchText.Reader(Graph, id, InMillimetres), Graph.Settings.Length, refuseBare: !InMillimetres) is (null, { } problem))
        {
            throw new AssistException($"Nothing added. {InWords.In(Renumber(problem, 0), Unit)}");
        }

        Edit(s => Sketched(s, id, k => Core.Sketching.SketchNodes.Add(k, added, SketchText.Reader(s.Graph, id, InMillimetres), s.Graph.Settings.Length, refuseBare: !InMillimetres).Sketch!));
        return await SketchReport("Added to", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Removes an entity (with the constraints and dimensions that refer to it) or one constraint or dimension,
    /// by its id. One undo step.</summary>
    public async Task<string> SketchRemove(string node, string what, CancellationToken cancellationToken = default)
    {
        await Settled(cancellationToken).ConfigureAwait(false);
        var id = SketchNode(node);
        // A drawing that can't be read has no id that means one thing (two things of one name, from a file): said as it is.
        if (SketchText.Of(Graph, Graph[id]).Problem is { } unreadable)
        {
            throw new AssistException($"Nothing removed. {unreadable}");
        }

        Edit(s => SketchText.Ids(s.Graph, s.Graph[id]).TryGetValue(what.Trim(), out var gone)
                ? Sketched(s, id, k => Core.Sketching.SketchNodes.Without(k, gone))
                : s,
            mustChange: $"The sketch has no entity, constraint or dimension \"{what}\". `sketch` lists their ids.");
        return await SketchReport("Removed from", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A named dimension, one of the sketch's sizes (docs/sketch-nodes.md): its value as text (40 mm, 30°,
    /// @inputs.width) and the drawing's line that uses it (<c>length bottom</c>, <c>distance a.end b.start</c>,
    /// <c>radius hole</c>). One undo step.
    /// </summary>
    public async Task<string> SketchDimension(string node, string dimension, string name, string value, CancellationToken cancellationToken = default)
    {
        await Settled(cancellationToken).ConfigureAwait(false);
        var id = SketchNode(node);
        var kind = dimension.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant() ?? "";
        if (!SketchDrawing.Dimensions.Contains(kind) || dimension.Contains('=', StringComparison.Ordinal))
        {
            throw new AssistException($"\"{dimension}\" isn't a dimension: give its kind and what it measures, without a value, such as \"length bottom\". " +
                                      $"The kinds: {string.Join(", ", SketchDrawing.Dimensions)}.");
        }

        if (Core.Sketching.SketchNodes.NodesOf(Graph[id]).Any(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new AssistException($"The sketch already has something called {name}: change its value with `set`, or choose another name.");
        }

        // A named dimension (docs/sketch-nodes.md): one of the sketch's sizes, its value typed or a number it can see.
        var line = $"{name}: {dimension.Trim()} = {value.Trim().TrimStart('@')}";
        if (Core.Sketching.SketchNodes.Add(Graph[id], [line], SketchText.Reader(Graph, id, InMillimetres), Graph.Settings.Length, refuseBare: !InMillimetres) is (null, { } problem))
        {
            throw new AssistException($"Nothing added. {InWords.In(problem, Unit)}");
        }

        Edit(s => Sketched(s, id, k => Core.Sketching.SketchNodes.Add(k, [line], SketchText.Reader(s.Graph, id, InMillimetres), s.Graph.Settings.Length, refuseBare: !InMillimetres).Sketch!));
        return await SketchReport("Dimensioned", id, cancellationToken).ConfigureAwait(false);
    }

    // The node, if it's a sketch.
    private NodeId SketchNode(string node)
    {
        var id = Addresses.Find(Graph, node);
        return Graph[id].Operation == Flow.Sketch
            ? id
            : throw new AssistException($"Node {node} isn't a sketch (it's {Graph[id].Operation}). Add one with `add sketch.drawn`.");
    }

    // The sketch's nodes as the drawing's text form, and back (docs/sketch-nodes.md): the tools read and write it so.
    private string DrawingText(Node node) => SketchText.Of(Graph, node, units: !InMillimetres).Text;

    // A starter's drawing, written by Swarf in millimetres (its sizes read with their units already), whatever the
    // document's unit. Through the one way a sketch is written: the text's positions are taken as of now, beside its model
    // edges where they are now.
    private AppState SetDrawing(AppState s, NodeId id, string text) =>
        text == SketchText.Of(s.Graph, s.Graph[id]).Text ? s
        : Core.Sketching.SketchNodes.WithText(s.Graph[id], text, SketchText.Reader(s.Graph, id), NumberUnit.Millimetre) is ({ }, null)
            ? Sketched(s, id, k => Core.Sketching.SketchNodes.WithText(k, text, SketchText.Reader(s.Graph, id), NumberUnit.Millimetre).Sketch!, id)
            : throw new AssistException($"Nothing changed. {InWords.In(Core.Sketching.SketchNodes.WithText(s.Graph[id], text, SketchText.Reader(s.Graph, id), NumberUnit.Millimetre).Problem, Unit)}");

    // An edit to a sketch made through the one way a sketch is written (SketchCommands.Redrawn): its drawing and its model
    // edges brought up to date together first, so they are stored of one moment; refused, saying why, where they can't be.
    // Whatever it takes out of the sketch that something else used is left missing, saying so, as a delete in sketch mode
    // leaves it, and the reply says what (SketchCommands.Rewritten): never a path left naming nothing.
    private AppState Sketched(AppState s, NodeId id, Func<Node, Node> change, NodeId? select = null) =>
        SketchCommands.Rewritten(s, Registry, id, change, select) is ({ } state, _)
            ? state
            : throw new AssistException(SketchCommands.Rewritten(s, Registry, id, change, select).Refused!);

    // "Line 7: …" in the whole drawing as "Line 2 of what you added: …".
    private static string Renumber(string problem, int offset) =>
        problem.StartsWith("Line ", StringComparison.Ordinal) && int.TryParse(new string([.. problem[5..].TakeWhile(char.IsDigit)]), out var n) && n > offset
            ? $"Line {n - offset} of what you added{problem[(5 + n.ToString(CultureInfo.InvariantCulture).Length)..]}"
            : problem;

    // A sketch edit's report: the node and the graph's errors, then the sketch's state in a line.
    private async Task<string> SketchReport(string did, NodeId id, CancellationToken cancellationToken)
    {
        var report = await Report(did, id, cancellationToken).ConfigureAwait(false);
        var state = SketchView.Of(workspace.State, id)?.State ?? "its drawing can't be built: see the node's error.";
        return $"{report}\nSketch: {state} `sketch` gives every entity and constraint.";
    }
}
