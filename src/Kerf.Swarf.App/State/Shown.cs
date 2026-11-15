using Kerf.Modeling;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.App.State;

/// <summary>
/// What the view shows (vision.md: the model at any row): the selected row's solid, sketch or outline (C20), or for a
/// selector row the solid it selects from with its selection marked, or else the nearest of those above, saying why.
/// Edges and faces are marked by their index in the shape's own <c>Edges()</c> or <c>Faces()</c>, the numbering the
/// viewer uses (C17).
/// </summary>
public sealed record Shown(RowId Row, ModelShape Shape, IReadOnlyList<int> Edges, IReadOnlyList<int> Faces, string? Note)
{
    // An outline's segments as one curve to show, made once per outline so the view sees the same shape each time and
    // doesn't mesh it again.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<OutlineValue, Curve> Outlines = new();

    /// <summary>The shape a value can be shown as: a solid, a sketch, or an outline's segments; else null.</summary>
    public static ModelShape? ShapeOf(Value? value) => value switch
    {
        PartValue p => p.Part,
        SketchValue k => k.Sketch,
        OutlineValue o => Outlines.GetValue(o, v => new Curve(v.Segments.SelectMany(c => c.Edges()))),
        _ => null,
    };

    /// <summary>What to show for a state, or null if there is no solid at or above the selected row yet.</summary>
    public static Shown? For(AppState s)
    {
        var sheet = s.Sheet;
        var rows = Tree.Rows(s);
        if (s.SelectedRow is null && rows.Count == 0)
        {
            return null;
        }

        var target = s.SelectedRow ?? rows[^1];
        var label = Tree.Label(sheet, target.Id);
        label = char.ToUpperInvariant(label[0]) + label[1..];
        if (s.Inspecting is { } parameter && s.SelectedRow is { } selected && Inspected(s, selected, parameter) is { } inspected)
        {
            return inspected;
        }

        var value = s.ResultOf(target.Id);
        switch (value)
        {
            case PartValue or SketchValue or OutlineValue:
                return new Shown(target.Id, ShapeOf(value)!, [], [], null);
            case EdgesValue e when Source(s, target) is { } source:
                return new Shown(source.Row, source.Part, IndicesOf(e.Edges, source.Part.Edges()), [], null);
            case FacesValue f when Source(s, target) is { } source:
                return new Shown(source.Row, source.Part, [], IndicesOf(f.Faces, source.Part.Faces()), null);
        }

        // The nearest shape above (C7: the rows it can see, nearest first), with the reason this row isn't shown.
        foreach (var (row, owner) in Tree.Visible(sheet, target.Id))
        {
            if (!owner && ShapeOf(s.ResultOf(row.Id)) is { } above)
            {
                var why = value switch
                {
                    null => $"{label} is being worked out",
                    ErrorValue => $"{label} failed",
                    _ => $"{label} is {value.Summary}, not a shape",
                };
                return new Shown(row.Id, above, [], [], $"{why}; showing {Tree.Label(sheet, row.Id)}.");
            }
        }

        return null;
    }

    /// <summary>The solid or sketch a selector row selects from: its "shape" argument's result.</summary>
    private static (RowId Row, ModelShape Part)? Source(AppState s, Row row) =>
        row.Arguments.TryGetValue("shape", out var shape) ? SolidOf(s, row.Id, shape) : null;

    /// <summary>The solid an argument means, seen from a row, and the row that made it; null if it isn't a solid (yet).
    /// The row above of a block's first row is the row above its owner (C8: the first pass's).</summary>
    public static (RowId Row, ModelShape Part)? SolidOf(AppState s, RowId row, Argument argument)
    {
        RowId? from = argument switch
        {
            Above => Tree.Above(s.Sheet, row),
            RowReference r => r.Row,
            _ => null,
        };
        // A solid or a sketch: what selectors select from (C14, C20). An outline has no faces to select.
        return from is { } id && s.Sheet.Find(id) is not null && ShapeOf(s.ResultOf(id)) is Part or Sketch ? (id, ShapeOf(s.ResultOf(id))!) : null;
    }

    /// <summary>What an inline selector in one of a row's parameters selects, on the solid it selects from.</summary>
    private static Shown? Inspected(AppState s, Row row, string parameter)
    {
        if (!row.Arguments.TryGetValue(parameter, out var a) || a is not Call call || Selectors.OfOperation(call.Operation) is not { } of ||
            !call.Arguments.TryGetValue("shape", out var shape) || SolidOf(s, row.Id, shape) is not { } source ||
            Selectors.StepsOf(call.Arguments) is not { } steps)
        {
            return null;
        }

        try
        {
            var indices = Core.Selection.SelectorSearch.Selected(source.Part, of, steps);
            return of == Core.Selection.SelectorOf.Edges
                ? new Shown(source.Row, source.Part, indices, [], null) { Inspecting = parameter }
                : new Shown(source.Row, source.Part, [], indices, null) { Inspecting = parameter };
        }
        catch (Core.Selection.SelectorException)
        {
            return null;
        }
    }

    /// <summary>The parameter whose inline selector this shows, if it shows one.</summary>
    public string? Inspecting { get; init; }

    /// <summary>Where each selected subshape is in the solid's list (the same subshape, whatever its orientation).</summary>
    private static int[] IndicesOf<T>(ShapeList<T> selected, ShapeList<T> all) where T : IShape
    {
        var indices = new List<int>();
        foreach (var e in selected)
        {
            for (var i = 0; i < all.Count; i++)
            {
                if (all[i].AsShape().IsSame(e.AsShape()))
                {
                    indices.Add(i);
                    break;
                }
            }
        }

        return [.. indices];
    }
}
