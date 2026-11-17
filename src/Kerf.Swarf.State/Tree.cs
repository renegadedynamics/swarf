using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// Questions about rows in the sheet's tree (C7, C8), asked by the views: which rows are being edited (the sheet's, or
/// a function's body), what the row above a row is, which rows a row can see, what to call a row in a message, and
/// which loops and function a row is in.
/// </summary>
public static class Tree
{
    /// <summary>The rows being edited: the sheet's, or the body of the function being edited.</summary>
    public static ISchematiqList<Row> Rows(AppState s) =>
        s.Editing is { } id && s.Sheet.Function(id) is { } f ? f.Body : s.Sheet.Rows;

    /// <summary>The function being edited, if any.</summary>
    public static Function? Editing(AppState s) => s.Editing is { } id ? s.Sheet.Function(id) : null;

    /// <summary>
    /// The row a row's "row above" is: the row before it in its block; for a block's first row, what the block starts
    /// from, the row above its owner (on a loop's first pass; later passes take the previous pass's result).
    /// </summary>
    public static RowId? Above(Sheet sheet, RowId id)
    {
        if (sheet.Find(id) is not { } place)
        {
            return null;
        }

        if (place.Index > 0)
        {
            return place.Rows[place.Index - 1].Id;
        }

        return place.Owners.Count > 0 ? Above(sheet, place.Owners[^1].Owner.Id) : null;
    }

    /// <summary>
    /// The rows a row can see (C7), each with how it is named: rows above it in its block, then rows above each block
    /// around it, and the blocks' owners themselves (meaning what their block works on). Nearest first.
    /// </summary>
    public static IReadOnlyList<(Row Row, bool Owner)> Visible(Sheet sheet, RowId id)
    {
        var result = new List<(Row, bool)>();
        var place = sheet.Find(id);
        while (place is not null)
        {
            for (var i = place.Index - 1; i >= 0; i--)
            {
                result.Add((place.Rows[i], false));
            }

            if (place.Owners.Count == 0)
            {
                break;
            }

            var owner = place.Owners[^1].Owner;
            result.Add((owner, true));
            place = sheet.Find(owner.Id);
        }

        return result;
    }

    /// <summary>The loops a row is in, innermost first (their variables are visible to it).</summary>
    public static IReadOnlyList<Row> Loops(Sheet sheet, RowId id) =>
        sheet.Find(id) is { } place
            ? [.. place.Owners.Select(o => o.Owner).Where(o => o.Operation is Flow.For or Flow.While or Flow.Until).Reverse()]
            : [];

    /// <summary>The function whose body a row is in, if any (its inputs are visible to the row).</summary>
    public static Function? FunctionOf(Sheet sheet, RowId id) => sheet.Find(id)?.Function;

    /// <summary>
    /// What to call a row in a message: "row 3" at the top level; "row 3, then 2" in a block (block names and positions
    /// from the outermost owner in); in a function, "Hole, row 2".
    /// </summary>
    /// <summary>
    /// A row's name as it reads from outside the objects it's in (C7, scoped names): <c>lid.body</c>, so a lid's body and
    /// a base's, or a body at the top, can't be mistaken for each other. Null for a row with no name.
    /// </summary>
    public static string? QualifiedName(Sheet sheet, RowId id)
    {
        if (sheet.Find(id) is not { } place || place.Row.Name is not { } name)
        {
            return null;
        }

        var objects = place.Owners.Where(o => o.Owner.Operation == Flow.Object).Select(o => o.Owner.Name ?? "object");
        return string.Join('.', objects.Append(name));
    }

    public static string Label(Sheet sheet, RowId id)
    {
        if (sheet.Find(id) is not { } place)
        {
            return "a deleted row";
        }

        var parts = new List<string>();
        if (place.Owners.Count > 0)
        {
            var top = sheet.Find(place.Owners[0].Owner.Id)!;
            parts.Add($"row {top.Index + 1}");
            for (var o = 0; o < place.Owners.Count; o++)
            {
                var (owner, block) = place.Owners[o];
                var rows = owner.Block(block)!.Rows;
                var next = o + 1 < place.Owners.Count ? place.Owners[o + 1].Owner.Id : id;
                var position = Enumerable.Range(0, rows.Count).First(i => rows[i].Id == next);
                parts.Add($"{block} {position + 1}");
            }
        }
        else
        {
            parts.Add($"row {place.Index + 1}");
        }

        var label = string.Join(", ", parts);
        return place.Function is { } f ? $"{f.Name}, {label}" : label;
    }

    /// <summary>The choice of previewing a function with its inputs' defaults, not a call's inputs.</summary>
    public static RowId Defaults { get; } = new("(defaults)");

    /// <summary>The sheet's calls of a function, in reading order (not those inside other functions).</summary>
    public static IReadOnlyList<Row> CallsOf(Sheet sheet, string function) => [.. Flatten(sheet.Rows).Where(r => r.Operation == function)];

    /// <summary>The call a function is previewed with: the one chosen if it still exists, else the first; null for the
    /// defaults (chosen, or no calls).</summary>
    public static RowId? PreviewCall(Sheet sheet, string function, RowId? choice)
    {
        if (choice == Defaults)
        {
            return null;
        }

        var calls = CallsOf(sheet, function);
        return calls.FirstOrDefault(c => c.Id == choice)?.Id ?? (calls.Count > 0 ? calls[0].Id : null);
    }

    /// <summary>Every row being edited, in reading order (each before its blocks' rows), for moving up and down.</summary>
    public static IReadOnlyList<Row> Flat(AppState s) => [.. Flatten(Rows(s))];

    /// <summary>The rows the sheet shows, in reading order: a collapsed row's blocks left out (C8, folding).</summary>
    public static IReadOnlyList<Row> Showing(AppState s) => [.. Flatten(Rows(s), r => s.Expanded.Contains(r.Id))];

    private static IEnumerable<Row> Flatten(IEnumerable<Row> rows, Func<Row, bool>? open = null)
    {
        foreach (var row in rows)
        {
            yield return row;
            if (open is null || open(row))
            {
                foreach (var inner in row.Blocks.SelectMany(b => Flatten(b.Rows, open)))
                {
                    yield return inner;
                }
            }
        }
    }
}
