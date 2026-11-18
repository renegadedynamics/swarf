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
/// The constrained sketch tools (C20, C21; docs/constrained-sketches.md part 5): what an assistant needs to build a sketch
/// and check it, as a maker does in sketch mode. A sketch's state in words (fully constrained, what's free, what
/// conflicts) is what tells the assistant its sketch is done; every edit is to the drawing's text, one undo step.
/// </summary>
public sealed partial class AssistantTools
{
    /// <summary>
    /// A constrained sketch in full: its state (fully constrained, what's free, what conflicts), every entity where the
    /// solve put it, every constraint and dimension with its id and how it stands, its dimension nodes, and its drawing a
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
            text.AppendLine("Entities, where the solve put them (mm):");
            foreach (var e in view.Solution.Entities)
            {
                var state = view.Entities.FirstOrDefault(x => x.Id == e.Id);
                var free = state is { Free.Count: > 0 } ? $"  free: {string.Join(", ", state.Free)}" : "";
                var construction = state?.Construction == true ? " (construction)" : "";
                text.AppendLine(CultureInfo.InvariantCulture, $"  {e.Id}: {Place(e)}{construction}{free}");
            }

            text.AppendLine("Constraints and dimensions (id: line):");
            foreach (var c in view.Constraints)
            {
                var note = c.Kind switch { SketchMark.Conflict => "  IN CONFLICT", SketchMark.Warning => "  worth a look", _ => "" };
                text.AppendLine(CultureInfo.InvariantCulture, $"  {c.Id}: {c.Line}{note}");
            }
        }

        var dimensions = sketch.Block("dimensions")?.Nodes ?? [];
        text.AppendLine(dimensions.Count == 0 ? "Dimension nodes: none." : "Dimension nodes:");
        foreach (var d in dimensions)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {Line(d)}");
        }

        text.AppendLine("Drawing:");
        text.Append(DrawingText(sketch));
        return text.ToString();
    }

    private static string Place(SketchEntity e)
    {
        static string N(double x) => (Math.Round(x, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture);
        static string P(Point2D p) => $"({N(p.X)}, {N(p.Y)})";
        return e switch
        {
            SketchLine l => $"line {P(l.Start)} to {P(l.End)}, {N(Math.Sqrt(Math.Pow(l.End.X - l.Start.X, 2) + Math.Pow(l.End.Y - l.Start.Y, 2)))} long",
            SketchCircle c => $"circle at {P(c.Center)}, radius {N(c.Radius)}",
            SketchArc a => $"arc about {P(a.Center)} from {P(a.Start)} to {P(a.End)}, radius {N(a.Radius)}, {N(a.SweepAngle)}°",
            SketchPoint p => $"point {P(p.Position)}",
            _ => e.Id,
        };
    }

    /// <summary>Adds lines to a sketch's drawing (entities, constraints, dimensions), checked before they're kept: a line
    /// that can't be read is refused, saying which and why. One undo step.</summary>
    public async Task<string> SketchAdd(string node, string lines, CancellationToken cancellationToken = default)
    {
        var id = SketchNode(node);
        var before = DrawingText(Graph[id]);
        var added = lines.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToList();
        if (added.Count == 0)
        {
            throw new AssistException("sketch_add needs lines to add, one entity, constraint or dimension a line.");
        }

        var after = SketchDrawing.Append(before, added);
        if ((SketchDrawing.Read(after).Problem ?? Core.Sketching.SketchNodes.WithText(Graph[id], after).Problem) is { } problem)
        {
            // Said by the line's number in what was given, not in the whole drawing.
            var offset = before.Split('\n').Length - (before.EndsWith('\n') ? 1 : 0);
            throw new AssistException($"Nothing added. {Renumber(problem, offset)}");
        }

        Edit(s => SetDrawing(s, id, after));
        return await SketchReport("Added to", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Removes an entity (with the constraints and dimensions that refer to it) or one constraint or dimension,
    /// by its id. One undo step.</summary>
    public async Task<string> SketchRemove(string node, string what, CancellationToken cancellationToken = default)
    {
        var id = SketchNode(node);
        var drawing = SketchDrawing.Read(DrawingText(Graph[id])).Drawing ?? throw new AssistException($"Node {node}'s drawing can't be read: {Result(workspace.State.ResultOf(id))}");
        Edit(s => SetDrawing(s, id, drawing.Without(what.Trim())), mustChange: $"The sketch has no entity, constraint or dimension \"{what}\". `sketch` lists their ids.");
        return await SketchReport("Removed from", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A dimension driven by a node under the sketch: a new dimension node (named, its value as text: 40 mm, 30°,
    /// @inputs.width) and the drawing's line that uses it (<c>length bottom</c>, <c>distance a.end b.start</c>,
    /// <c>radius hole</c>). One undo step.
    /// </summary>
    public async Task<string> SketchDimension(string node, string dimension, string name, string value, CancellationToken cancellationToken = default)
    {
        var id = SketchNode(node);
        var kind = dimension.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant() ?? "";
        if (!SketchDrawing.Dimensions.Contains(kind) || dimension.Contains('=', StringComparison.Ordinal))
        {
            throw new AssistException($"\"{dimension}\" isn't a dimension: give its kind and what it measures, without a value, such as \"length bottom\". " +
                                      $"The kinds: {string.Join(", ", SketchDrawing.Dimensions)}.");
        }

        if ((Graph[id].Block("dimensions")?.Nodes ?? []).Any(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new AssistException($"The sketch already has a dimension node called {name}: change its value with `set`, or choose another name.");
        }

        var line = $"{dimension.Trim()} = {name}";
        var after = SketchDrawing.Append(DrawingText(Graph[id]), [line]);
        if (SketchDrawing.Read(after) is (null, { } problem))
        {
            throw new AssistException($"Nothing added. {problem}");
        }

        var number = FindOperation("value.number");
        Edit(s =>
        {
            var a = Commands.AddInto(s, Registry, number.Id, id, "dimensions");
            var added = a.Selected!.Value;
            a = SetAll(a, added, number, new Dictionary<string, string> { ["value"] = value });
            a = Rename(a, added, name);
            return SetDrawing(a, id, after) with { Selected = s.Selected };
        });
        return await SketchReport("Dimensioned", id, cancellationToken).ConfigureAwait(false);
    }

    // The node, if it's a constrained sketch.
    private NodeId SketchNode(string node)
    {
        var id = Addresses.Find(Graph, node);
        return Graph[id].Operation == Flow.ConstrainedSketch
            ? id
            : throw new AssistException($"Node {node} isn't a constrained sketch (it's {Graph[id].Operation}). Add one with `add sketch.constrained`.");
    }

    // The sketch's nodes as the drawing's text form, and back (docs/sketch-nodes.md): the tools read and write it so.
    private static string DrawingText(Node node) => Core.Sketching.SketchNodes.Text(node).Text;

    private static AppState SetDrawing(AppState s, NodeId id, string text) =>
        text == DrawingText(s.Graph[id]) ? s
        : Core.Sketching.SketchNodes.WithText(s.Graph[id], text) is ({ } sketch, null)
            ? Commands.Edit(s, s.Graph.Replace(sketch), id)
            : throw new AssistException($"Nothing changed. {Core.Sketching.SketchNodes.WithText(s.Graph[id], text).Problem}");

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
