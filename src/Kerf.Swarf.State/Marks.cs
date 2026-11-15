using Kerf.Swarf.Core.Sheets;

namespace Kerf.Swarf.State;

/// <summary>
/// The assistant's marks (C21): rows an assistant adds or changes are marked until the maker touches them. A row is
/// touched when what it says changes (its name, operation, arguments or parameter flag); a change inside its blocks
/// touches the rows changed there, not it. Moving a row or selecting it doesn't touch it.
/// </summary>
public static class Marks
{
    /// <summary>The rows, anywhere in the sheet or its functions, that are new or say something different.</summary>
    public static IReadOnlySet<RowId> Changed(Sheet before, Sheet after)
    {
        var old = All(before).ToDictionary(r => r.Id);
        var changed = new HashSet<RowId>();
        foreach (var row in All(after))
        {
            if (!old.TryGetValue(row.Id, out var was) || !SaysTheSame(was, row))
            {
                changed.Add(row.Id);
            }
        }

        return changed;
    }

    /// <summary>The sheet with the given rows marked as the assistant's, or not.</summary>
    public static Sheet Set(Sheet sheet, IEnumerable<RowId> rows, bool byAssistant)
    {
        foreach (var id in rows)
        {
            if (sheet.Find(id) is { } place && place.Row.ByAssistant != byAssistant)
            {
                sheet = sheet.Replace(place.Row with { ByAssistant = byAssistant });
            }
        }

        return sheet;
    }

    /// <summary>A maker's edit: the rows it changed lose their marks.</summary>
    public static Sheet Touched(Sheet before, Sheet after) => Set(after, Changed(before, after), byAssistant: false);

    /// <summary>An assistant's edit: the rows it changed are marked.</summary>
    public static Sheet ByAssistant(Sheet before, Sheet after) => Set(after, Changed(before, after), byAssistant: true);

    /// <summary>Every marked row, in the sheet and its functions.</summary>
    public static IReadOnlyList<RowId> Marked(Sheet sheet) => [.. All(sheet).Where(r => r.ByAssistant).Select(r => r.Id)];

    private static IEnumerable<Row> All(Sheet sheet) => sheet.AllRows().Concat(sheet.Functions.SelectMany(f => new Sheet(f.Body).AllRows()));

    // What a row says, leaving out its blocks' rows (each is compared for itself) and the mark itself. Field by field,
    // since the collections' own equality isn't relied on: an unchanged argument is the same object, a changed one a new
    // one that compares as a record.
    private static bool SaysTheSame(Row a, Row b) =>
        a.Name == b.Name && a.Operation == b.Operation && a.Version == b.Version && a.IsParameter == b.IsParameter &&
        a.Blocks.Select(x => x.Name).SequenceEqual(b.Blocks.Select(x => x.Name)) &&
        a.Arguments.Count == b.Arguments.Count &&
        a.Arguments.All(kv => b.Arguments.TryGetValue(kv.Key, out var other) && Equals(kv.Value, other));
}
