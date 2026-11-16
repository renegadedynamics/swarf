using System.Globalization;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Assist;

/// <summary>
/// How the tools name a row: by its name if it has one (C7), or by where it is: <c>3</c> is the sheet's third row,
/// <c>6.body.2</c> the second row of row 6's block "body" (spaces in a block's name written as hyphens:
/// <c>4.case-round.1</c>), and <c>hole:2</c> the second row of the function <c>fn.hole</c>'s body. A name inside an object
/// is qualified by the object's (<c>lid.body</c>): names don't reach out of their objects (C7, scoped names).
/// </summary>
public static class Addresses
{
    // A row by name: the nearest one the row it's written from can see; else one whose name lives in the sheet, not in
    // an object; else, qualified, a name inside objects (base.body, design.lid.body).
    private static RowId? Named(Sheet sheet, string text, RowId? from, bool qualified)
    {
        static bool Is(Row r, string name) => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase);
        if (from is { } at && sheet.Find(at) is not null && Tree.Visible(sheet, at).FirstOrDefault(v => Is(v.Row, text)).Row is { } seen)
        {
            return seen.Id;
        }

        if (sheet.EveryRow().FirstOrDefault(r => Is(r, text) && sheet.NameScope(r.Id) is null) is { } outside)
        {
            return outside.Id;
        }

        if (!qualified || !text.Contains('.', StringComparison.Ordinal))
        {
            return null;
        }

        var names = text.Split('.', StringSplitOptions.TrimEntries);
        var row = sheet.EveryRow().FirstOrDefault(r => Is(r, names[0]) && sheet.NameScope(r.Id) is null);
        foreach (var name in names.Skip(1))
        {
            if (row is null)
            {
                return null;
            }

            var owner = row.Id;
            row = sheet.EveryRow().FirstOrDefault(r => Is(r, name) && sheet.NameScope(r.Id) == owner);
        }

        return row?.Id;
    }

    // A name inside objects, qualified by theirs: base.body.
    private static string Qualified(Sheet sheet, RowId id) =>
        string.Join('.', (sheet.Find(id)?.Owners ?? []).Where(o => o.Owner.Operation == Kerf.Swarf.Core.Operations.Flow.Object)
                                                       .Select(o => o.Owner.Name ?? Of(sheet, o.Owner.Id)).Append(sheet[id].Name));

    /// <summary>A row's address: where it is, whatever its name.</summary>
    public static string Of(Sheet sheet, RowId id)
    {
        var place = sheet.Find(id) ?? throw new AssistException($"There is no row {id}.");
        var parts = new List<string>();
        if (place.Owners.Count > 0)
        {
            var top = sheet.Find(place.Owners[0].Owner.Id)!;
            parts.Add((top.Index + 1).ToString(CultureInfo.InvariantCulture));
            for (var o = 0; o < place.Owners.Count; o++)
            {
                var (owner, block) = place.Owners[o];
                var rows = owner.Block(block)!.Rows;
                var next = o + 1 < place.Owners.Count ? place.Owners[o + 1].Owner.Id : id;
                var position = Enumerable.Range(0, rows.Count).First(i => rows[i].Id == next);
                parts.Add(block.Replace(' ', '-'));
                parts.Add((position + 1).ToString(CultureInfo.InvariantCulture));
            }
        }
        else
        {
            parts.Add((place.Index + 1).ToString(CultureInfo.InvariantCulture));
        }

        var address = string.Join('.', parts);
        return place.Function is { } f ? $"{f.Id[Function.Prefix.Length..]}:{address}" : address;
    }

    /// <summary>
    /// A row by its name or its address; an error saying what there is if neither finds one. A plain name is one outside
    /// objects, or (given the row it's written from) the nearest that row can see; <c>lid.body</c> reaches into the
    /// object lid, unless <paramref name="qualified"/> is false, as for a reference, which reaches into an object
    /// through a path from the object's own row.
    /// </summary>
    public static RowId Find(Sheet sheet, string text, RowId? from = null, bool qualified = true)
    {
        text = text.Trim().TrimStart('@');
        if (text.Length == 0)
        {
            throw new AssistException("Which row? Give its name, or its place: 3, 6.body.2, hole:1.");
        }

        if (Named(sheet, text, from, qualified) is { } named)
        {
            return named;
        }

        // A name only inside objects: say how to reach it, rather than that it isn't a place.
        var inside = sheet.EveryRow().Where(r => string.Equals(r.Name, text, StringComparison.OrdinalIgnoreCase) && sheet.NameScope(r.Id) is not null)
                          .Select(r => Qualified(sheet, r.Id)).ToList();
        if (inside.Count > 0)
        {
            throw new AssistException($"\"{text}\" is inside {(inside.Count == 1 ? "an object" : "objects")}, and names don't reach out of them: " +
                                      $"write {string.Join(" or ", inside)}.");
        }

        var rows = sheet.Rows;
        var rest = text;
        var colon = text.IndexOf(':', StringComparison.Ordinal);
        if (colon >= 0)
        {
            var function = sheet.Function(Function.Prefix + text[..colon].Trim()) ??
                           throw new AssistException($"There is no function \"{text[..colon]}\". The functions are: {Functions(sheet)}.");
            rows = function.Body;
            rest = text[(colon + 1)..];
        }

        var parts = rest.Split('.', StringSplitOptions.TrimEntries);
        Row? row = null;
        for (var k = 0; k < parts.Length; k += 2)
        {
            if (!int.TryParse(parts[k], NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 1 || n > rows.Count)
            {
                throw new AssistException(rows.Count == 0
                    ? $"\"{text}\" isn't a row: there are no rows there."
                    : $"\"{text}\" isn't a row: {parts[k]} isn't a row number from 1 to {rows.Count}, nor a name.");
            }

            row = rows[n - 1];
            if (k + 1 < parts.Length)
            {
                var name = parts[k + 1];
                var block = row.Blocks.FirstOrDefault(b => string.Equals(b.Name.Replace(' ', '-'), name, StringComparison.OrdinalIgnoreCase))
                    ?? throw new AssistException($"Row {Of(sheet, row.Id)} has no block \"{name}\"" +
                                                 (row.Blocks.Count == 0 ? "." : $"; its blocks are {string.Join(", ", row.Blocks.Select(b => b.Name.Replace(' ', '-')))}."));
                rows = block.Rows;
                if (k + 2 >= parts.Length)
                {
                    throw new AssistException($"\"{text}\" names a block, not a row: add the row's number, as {text}.1.");
                }
            }
        }

        return row!.Id;
    }

    /// <summary>A block, written <c>6.body</c>: its owner and its name.</summary>
    public static (RowId Owner, string Block) FindBlock(Sheet sheet, string text)
    {
        var dot = text.LastIndexOf('.');
        if (dot <= 0)
        {
            throw new AssistException($"\"{text}\" isn't a block: write the row and the block's name, as 6.body.");
        }

        var owner = Find(sheet, text[..dot]);
        var name = text[(dot + 1)..].Trim();
        var block = sheet[owner].Blocks.FirstOrDefault(b => string.Equals(b.Name.Replace(' ', '-'), name, StringComparison.OrdinalIgnoreCase))
            ?? throw new AssistException($"Row {Of(sheet, owner)} has no block \"{name}\"" +
                                         (sheet[owner].Blocks.Count == 0 ? "." : $"; its blocks are {string.Join(", ", sheet[owner].Blocks.Select(b => b.Name.Replace(' ', '-')))}."));
        return (owner, block.Name);
    }

    private static string Functions(Sheet sheet) =>
        sheet.Functions.Count == 0 ? "none" : string.Join(", ", sheet.Functions.Select(f => f.Id[Function.Prefix.Length..]));
}

/// <summary>A tool couldn't do what was asked; the message says why, and what would work.</summary>
public sealed class AssistException(string message) : Exception(message);
