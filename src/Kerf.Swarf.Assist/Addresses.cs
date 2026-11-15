using System.Globalization;
using Kerf.Swarf.Core.Sheets;

namespace Kerf.Swarf.Assist;

/// <summary>
/// How the tools name a row: by its name if it has one (C7), or by where it is: <c>3</c> is the sheet's third row,
/// <c>6.body.2</c> the second row of row 6's block "body" (spaces in a block's name written as hyphens:
/// <c>4.case-round.1</c>), and <c>hole:2</c> the second row of the function <c>fn.hole</c>'s body.
/// </summary>
public static class Addresses
{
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

    /// <summary>A row by its name or its address; an error saying what there is if neither finds one.</summary>
    public static RowId Find(Sheet sheet, string text)
    {
        text = text.Trim().TrimStart('@');
        if (text.Length == 0)
        {
            throw new AssistException("Which row? Give its name, or its place: 3, 6.body.2, hole:1.");
        }

        var named = sheet.AllRows().Concat(sheet.Functions.SelectMany(f => new Sheet(f.Body).AllRows()))
            .FirstOrDefault(r => string.Equals(r.Name, text, StringComparison.OrdinalIgnoreCase));
        if (named is not null)
        {
            return named.Id;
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
