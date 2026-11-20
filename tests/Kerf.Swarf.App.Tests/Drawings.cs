namespace Kerf.Swarf.App.Tests;

/// <summary>Drawings for the sketch tests, changed by line: checked out on Windows a drawing's lines end in "\r\n", so a
/// change written with "\n" would quietly change nothing there.</summary>
internal static class Drawings
{
    /// <summary>A drawing without its lines that start with these words.</summary>
    public static string Without(string drawing, string start) =>
        string.Join('\n', drawing.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => !l.Trim().StartsWith(start, StringComparison.Ordinal)));

    /// <summary>The state with its selected sketch drawn as the 40 × 20 rectangle a new sketch held until it started
    /// empty (D11 of docs/format-4.md), in the same undo step: what these tests draw on.</summary>
    public static State.AppState Rectangle(State.AppState s) =>
        s.Selected is { } id && s.Graph.Find(id)?.Node is { Operation: Core.Operations.Flow.Sketch } sketch
            ? s with { Graph = s.Graph.Replace(Core.Sketching.SketchNodes.WithText(sketch, Core.Sketching.Drawing.Rectangle).Sketch!) }
            : s;
}
