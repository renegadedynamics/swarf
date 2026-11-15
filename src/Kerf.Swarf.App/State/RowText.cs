using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.App.State;

/// <summary>What depends on what in a sheet (vision.md: highlight, don't draw lanes): the rows a row uses, and the rows
/// that use it. "The row above" counts as a use of the row above.</summary>
public sealed class Dependencies
{
    private readonly Dictionary<RowId, HashSet<RowId>> _uses = [];
    private readonly Dictionary<RowId, HashSet<RowId>> _usedBy = [];

    public Dependencies(Sheet sheet)
    {
        for (var i = 0; i < sheet.Rows.Count; i++)
        {
            var row = sheet.Rows[i];
            var uses = new HashSet<RowId>();
            Collect(row.Arguments.Values, i > 0 ? sheet.Rows[i - 1].Id : null, uses);
            uses.RemoveWhere(id => sheet.IndexOf(id) < 0);
            _uses[row.Id] = uses;
            _usedBy.TryAdd(row.Id, []);
            foreach (var u in uses)
            {
                _usedBy.TryAdd(u, []);
                _usedBy[u].Add(row.Id);
            }
        }
    }

    private static void Collect(IEnumerable<Argument> arguments, RowId? above, HashSet<RowId> into)
    {
        foreach (var a in arguments)
        {
            switch (a)
            {
                case Above when above is { } id:
                    into.Add(id);
                    break;
                case RowReference r:
                    into.Add(r.Row);
                    break;
                case Call c:
                    Collect(c.Arguments.Values, above, into);
                    break;
            }
        }
    }

    public IReadOnlySet<RowId> Uses(RowId id) => _uses.TryGetValue(id, out var s) ? s : new HashSet<RowId>();
    public IReadOnlySet<RowId> UsedBy(RowId id) => _usedBy.TryGetValue(id, out var s) ? s : new HashSet<RowId>();
}

/// <summary>How rows read in the sheet's operation column: "Box: 30 × 20 × 10", "Fillet: top edges, 2 mm",
/// "Edges › parallel to Z › group by Z › last". References show the row's name; the row above shows as nothing, since
/// a chain is the usual case and needs no wiring (vision.md).</summary>
public static class RowText
{
    public static string Describe(Sheet sheet, Registry registry, Row row)
    {
        var op = registry.Find(row.Operation);
        if (op is null)
        {
            return $"{row.Operation} (unknown operation)";
        }

        if (op.Category == "Selectors")
        {
            // A selector row reads as its steps, as an inline selector does, not as a list of choices.
            var text = Selector(sheet, registry, new Call(row.Operation, row.Version, row.Arguments));
            return char.ToUpperInvariant(text[0]) + text[1..];
        }

        var parts = new List<string>();
        foreach (var p in op.Parameters)
        {
            if (row.Arguments.TryGetValue(p.Name, out var a) && Argument(sheet, registry, a) is { Length: > 0 } text)
            {
                parts.Add(text);
            }
        }

        if (op.Id == "part.box" && parts.Count == 3 && parts.All(p => p.EndsWith(" mm", StringComparison.Ordinal)))
        {
            // Sizes as a maker writes them: one unit at the end.
            return $"{op.DisplayName}: {string.Join(" × ", parts.Select(p => p[..^3]))} mm";
        }

        return parts.Count == 0 ? op.DisplayName : $"{op.DisplayName}: {string.Join(op.Id == "part.box" ? " × " : ", ", parts)}";
    }

    /// <summary>A result as the output column shows it: rounded to what reads at a glance (the inspector gives it in
    /// full). Errors keep their whole message.</summary>
    public static string Output(Value value) => value switch
    {
        PartValue p => $"solid, {Round(p.Part.Volume)} mm³",
        _ => value.Summary,
    };

    private static string Round(double x) =>
        Math.Abs(x) >= 100 ? x.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) : NumberValue.Format(Math.Round(x, 2));

    /// <summary>One argument as the sheet shows it; empty for the row above.</summary>
    public static string Argument(Sheet sheet, Registry registry, Argument argument) => argument switch
    {
        Above => "",
        RowReference r => sheet.IndexOf(r.Row) >= 0 ? sheet[r.Row].Name ?? $"row {sheet.IndexOf(r.Row) + 1}" : "(a deleted row)",
        Literal { Value: ChoiceValue c } => c.Choice,
        Literal l => l.Value.Summary,
        Call c => Selector(sheet, registry, c),
        _ => "?",
    };

    /// <summary>An inline selector: "top edges" for its usual case, else its steps.</summary>
    public static string Selector(Sheet sheet, Registry registry, Call call)
    {
        string Choice(string name, string fallback) => call.Arguments.TryGetValue(name, out var a) && a is Literal { Value: ChoiceValue c } ? c.Choice : fallback;
        var what = call.Operation == "select.faces" ? "faces" : "edges";
        var (type, parallel, group, pick) = (Choice("type", "any"), Choice("parallel", "none"), Choice("group", "none"), Choice("pick", "last"));
        var of = call.Arguments.TryGetValue("shape", out var shape) && Argument(sheet, registry, shape) is { Length: > 0 } s ? $" of {s}" : "";
        if (type == "any" && parallel == "none" && group == "Z")
        {
            return $"{(pick == "last" ? "top" : "bottom")} {what}{of}";
        }

        if (type == "any" && parallel == "none" && group == "none")
        {
            return $"all {what}{of}";
        }

        var steps = new List<string> { what + of };
        if (type != "any") steps.Add(type == "line" ? "straight" : type);
        if (parallel != "none") steps.Add($"parallel to {parallel}");
        if (group != "none") steps.Add($"group by {group} › {pick}");
        return string.Join(" › ", steps);
    }
}
