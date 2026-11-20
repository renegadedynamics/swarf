using System.Globalization;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- A dimension typed over where it is, in the view (C20, editing a sketch in the view)

    /// <summary>The node of a dimension of the sketch being drawn, by its id in the solve; null if it isn't one.</summary>
    private static Node? DimensionNode(AppState s, SketchMode m, string dimension) =>
        s.Graph.Find(m.Node) is { } place && SketchText.Ids(s.Graph, place.Node).TryGetValue(dimension, out var id) &&
        s.Graph.Find(id)?.Node is { } node && SketchNodes.IsDimension(node)
            ? node
            : null;

    /// <summary>
    /// Opens a dimension's value to type over, in the view where it is: selected, its value as the inspector shows it, all
    /// of it selected so the first key typed replaces it. A driven dimension (one that only measures) opens with what it
    /// measures now. Anything but a dimension leaves the state as it was.
    /// </summary>
    public static AppState EditDimension(AppState s, Registry registry, string dimension)
    {
        if (s.Sketching is not { } m || DimensionNode(s, m, dimension) is not { } node)
        {
            return s;
        }

        var (text, _) = ValueText(s, registry, m, node, dimension);
        var selected = Selecting(s, m, [dimension]);
        return selected with { Sketching = selected.Sketching! with { Editing = new SketchEdit(dimension, text, Whole: true), Said = null, Clicks = [] } };
    }

    /// <summary>
    /// A dimension's value as its box shows it, and the unit shown beside it: as the inspector shows a number's (a number of
    /// the dimension's own kind in the unit a bare number typed there gets, bare, with that unit beside it; anything else in
    /// full, "1.5 in", "length"), so typing over it, or leaving it, can't change what it is unseen.
    /// </summary>
    public static (string Text, string? Suffix) ValueText(AppState s, Registry registry, SketchMode m, Node node, string dimension)
    {
        var p = registry.Find(node.Operation)?.Parameter("value");
        var kind = p is null ? null : Typing.FieldKind(node, p);
        var bare = kind switch { Core.Values.Dimension.Length => s.Graph.Settings.Length, Core.Values.Dimension.Angle => NumberUnit.Degree, _ => null };
        switch (node.Arguments.GetValueOrDefault("value"))
        {
            case Literal { Value: NumberValue number } plain when number.Dimension == kind && plain.Written.Unit == bare:
                return (Expressions.Exact(plain.Written.Number), bare?.Written.Trim());
            case { } argument:
                return (Expressions.Write(s.Graph, node.Id, argument), null);
            default:
                // Driven: what it measures now, in the document's unit (an angle in degrees), to type over.
                var measured = SketchView.Of(s, m.Node)?.Solution.Measure(dimension) ?? 0;
                var shown = kind == Core.Values.Dimension.Angle ? measured : s.Graph.Settings.Length.FromValue(measured);
                return ((Math.Round(shown, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture), bare?.Written.Trim());
        }
    }

    /// <summary>Text typed into the dimension's box: replacing it all if it's all selected, else after it.</summary>
    public static AppState EditType(AppState s, string typed) =>
        s.Sketching is { Editing: { } e } m
            ? s with { Sketching = m with { Editing = e with { Text = e.Whole ? typed : e.Text + typed, Whole = false, Problem = null } } }
            : s;

    /// <summary>Backspace in the dimension's box: the last character gone, or all of it if it's all selected.</summary>
    public static AppState EditBack(AppState s) =>
        s.Sketching is { Editing: { } e } m
            ? s with { Sketching = m with { Editing = e with { Text = e.Whole ? "" : e.Text.Length > 0 ? e.Text[..^1] : "", Whole = false, Problem = null } } }
            : s;

    /// <summary>All of the dimension's box selected (Ctrl+A), or none of it (an arrow key): the caret at its end.</summary>
    public static AppState EditSelect(AppState s, bool whole) =>
        s.Sketching is { Editing: { } e } m ? s with { Sketching = m with { Editing = e with { Whole = whole } } } : s;

    /// <summary>Esc in the dimension's box: left as it was, nothing changed.</summary>
    public static AppState EditCancel(AppState s) =>
        s.Sketching is { Editing: not null } m ? s with { Sketching = m with { Editing = null } } : s;

    /// <summary>
    /// Enter in the dimension's box: what's typed read as the inspector reads it (<see cref="Typing"/>, the same path:
    /// a number with or without its unit, a bare length in the document's unit, a name or an expression), and kept as
    /// typed, one undo step. If it can't be read, or the solver can't satisfy the sketch with it, the box stays open
    /// saying why, and the sketch is left as it was.
    /// </summary>
    public static AppState EditApply(AppState s, Registry registry)
    {
        if (s.Sketching is not { Editing: { } e } m || DimensionNode(s, m, e.Dimension) is not { } node)
        {
            return s.Sketching is { Editing: not null } gone ? s with { Sketching = gone with { Editing = null } } : s;
        }

        var (edited, problem) = Typing.Set(s, registry, node.Id, "value", e.Text);
        if (problem is not null)
        {
            return Refuse(s, m, e, $"\"{e.Text}\" can't be read: {problem}");
        }

        if (ReferenceEquals(edited, s))
        {
            return s with { Sketching = m with { Editing = null } }; // what it was already
        }

        // Solved before it's kept: the results of everything else are as they were (only this value changed), so they're
        // the trial's, to solve the sketch as the evaluator will.
        if (Unsolvable(s, edited, m.Node) is { } why)
        {
            return Refuse(s, m, e, $"The sketch can't be solved with {e.Text}: {why} It's left as it was.");
        }

        return edited with { Sketching = (edited.Sketching ?? m) with { Editing = null, Said = null } };
    }

    // The box kept open, saying why, and the sketch as it was.
    private static AppState Refuse(AppState s, SketchMode m, SketchEdit e, string why) =>
        s with { Sketching = m with { Editing = e with { Problem = why, Whole = false } } };

    /// <summary>
    /// Why the sketch in an edited state can't be solved (Kerf's words, as the node's error would give them), or null if it
    /// can, or if it can't be told before the graph is worked out (a value that refers to something not yet worked out:
    /// the node's own error says then). The results of <paramref name="before"/> stand in for the edited graph's, as only
    /// the sketch changed.
    /// </summary>
    private static string? Unsolvable(AppState before, AppState edited, NodeId sketch)
    {
        var trial = edited with { Results = before.Results, ResultsOf = edited.Graph };
        return SketchView.Of(trial, sketch) is { } view && view.State.StartsWith(NotSolved, StringComparison.Ordinal)
            ? view.State[NotSolved.Length..].Trim()
            : null;
    }

    /// <summary>The unit a bare number typed into the dimension's box is in, to show beside it ("mm", "in", "°"); none once
    /// what's typed isn't a bare number (it has its unit, or is a name).</summary>
    public static string? EditUnit(AppState s, string text)
    {
        if (s.Sketching is not { Editing: { } e } m || DimensionNode(s, m, e.Dimension) is not { } node ||
            text.Trim().Length == 0 || !text.Trim().All(c => char.IsDigit(c) || c is '.' or ',' or '-' or '−'))
        {
            return null;
        }

        return node.Operation is "dimension.angle" or "dimension.arc-angle" ? "°" : s.Graph.Settings.Length.Written.Trim();
    }

    /// <summary>The name of the dimension being typed over, if it has one (one of the sketch's sizes), to label its box.</summary>
    public static string? EditLabel(AppState s, SketchMode m) =>
        m.Editing is { } e && DimensionNode(s, m, e.Dimension) is { Name: { } name } ? name : null;

    /// <summary>How a sketch's state starts when its solve failed (SketchView.State).</summary>
    private const string NotSolved = "Not solved:";
}
