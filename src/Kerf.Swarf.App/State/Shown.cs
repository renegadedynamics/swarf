using Kerf.Modeling;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.App.State;

/// <summary>
/// What the view shows (vision.md: the model at any row): the selected row's solid, or for a selector row the solid it
/// selects from with its selection marked, or else the nearest solid above, saying why. Edges and faces are marked by
/// their index in the solid's own <c>Edges()</c> or <c>Faces()</c>, the numbering the viewer uses (C17).
/// </summary>
public sealed record Shown(RowId Row, Part Part, IReadOnlyList<int> Edges, IReadOnlyList<int> Faces, string? Note)
{
    /// <summary>What to show for a state, or null if there is no solid at or above the selected row yet.</summary>
    public static Shown? For(AppState s)
    {
        var sheet = s.Sheet;
        if (sheet.Rows.Count == 0)
        {
            return null;
        }

        var target = s.SelectedRow ?? sheet.Rows[^1];
        var index = sheet.IndexOf(target.Id);
        var value = s.ResultOf(target.Id);
        switch (value)
        {
            case PartValue p:
                return new Shown(target.Id, p.Part, [], [], null);
            case EdgesValue e when Source(s, target) is { } source:
                return new Shown(source.Row, source.Part, IndicesOf(e.Edges, source.Part.Edges()), [], null);
            case FacesValue f when Source(s, target) is { } source:
                return new Shown(source.Row, source.Part, [], IndicesOf(f.Faces, source.Part.Faces()), null);
        }

        // The nearest solid above, with the reason this row isn't shown.
        for (var i = index - 1; i >= 0; i--)
        {
            if (s.ResultOf(sheet.Rows[i].Id) is PartValue above)
            {
                var why = value switch
                {
                    null => $"Row {index + 1} is being worked out",
                    ErrorValue => $"Row {index + 1} failed",
                    _ => $"Row {index + 1} is {value.Summary}, not a solid",
                };
                return new Shown(sheet.Rows[i].Id, above.Part, [], [], $"{why}; showing row {i + 1}.");
            }
        }

        return null;
    }

    /// <summary>The solid a selector row selects from: its "shape" argument's result.</summary>
    private static (RowId Row, Part Part)? Source(AppState s, Row row)
    {
        if (!row.Arguments.TryGetValue("shape", out var shape))
        {
            return null;
        }

        var index = s.Sheet.IndexOf(row.Id);
        RowId? from = shape switch
        {
            Above when index > 0 => s.Sheet.Rows[index - 1].Id,
            RowReference r => r.Row,
            _ => null,
        };
        return from is { } id && s.Sheet.IndexOf(id) >= 0 && s.ResultOf(id) is PartValue p ? (id, p.Part) : null;
    }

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
