using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.App.State;

/// <summary>What depends on what in a sheet (vision.md: highlight, don't draw lanes): the rows a row uses, and the rows
/// that use it. "The row above" counts as a use of the row above; a loop's variable as a use of the loop; and a row
/// with blocks uses each block's last row, since its result comes from there (C8). Functions' bodies count too.</summary>
public sealed class Dependencies
{
    private readonly Dictionary<RowId, HashSet<RowId>> _uses = [];
    private readonly Dictionary<RowId, HashSet<RowId>> _usedBy = [];

    public Dependencies(Sheet sheet)
    {
        Walk(sheet.Rows, null);
        foreach (var f in sheet.Functions)
        {
            Walk(f.Body, null);
        }

        foreach (var (id, uses) in _uses)
        {
            uses.RemoveWhere(u => !_uses.ContainsKey(u));
            _usedBy.TryAdd(id, []);
            foreach (var u in uses)
            {
                _usedBy.TryAdd(u, []);
                _usedBy[u].Add(id);
            }
        }
    }

    private void Walk(IReadOnlyList<Row> rows, RowId? start)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var above = i > 0 ? rows[i - 1].Id : start;
            var uses = new HashSet<RowId>();
            Collect(row.Arguments.Values, above, uses);
            foreach (var block in row.Blocks)
            {
                if (block.Rows.Count > 0)
                {
                    uses.Add(block.Rows[^1].Id);
                }

                Walk(block.Rows, above);
            }

            _uses[row.Id] = uses;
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
                case LoopVariable v:
                    into.Add(v.Loop);
                    break;
                case PathReference p:
                    Collect([p.Root], above, into);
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
        var op = Commands.OperationOf(sheet, registry, row.Operation);
        if (op is null)
        {
            return $"{row.Operation} (unknown operation)";
        }

        if (op.Id is Flow.Object or Flow.List)
        {
            // A structure reads as what is in it: its rows are shown beneath it.
            var count = row.Blocks.Sum(b => b.Rows.Count);
            var noun = op.Id == Flow.Object ? "propert" + (count == 1 ? "y" : "ies") : "item" + (count == 1 ? "" : "s");
            return $"{op.DisplayName}: {count} {noun}";
        }

        if (op.Category == "Selectors")
        {
            // A selector row reads as its steps, as an inline selector does, not as a list of choices.
            var text = Selector(sheet, registry, new Call(row.Operation, row.Version, row.Arguments));
            return char.ToUpperInvariant(text[0]) + text[1..];
        }

        if (op.Id is "math.calculate" or "math.compare" or "logic.and" or "logic.or")
        {
            // Arithmetic and comparisons read as they are written: "length ÷ holes", "above × pitch".
            string Side(string name) => row.Arguments.TryGetValue(name, out var a) ? Argument(sheet, registry, a) is { Length: > 0 } t ? t : "above"
                : op.Parameter(name)?.Default?.Summary ?? "?";
            var symbol = op.Id switch
            {
                "math.calculate" => Side("operator"),
                "math.compare" => Side("comparison"),
                "logic.and" => "and",
                _ => "or",
            };
            return $"{op.DisplayName}: {Side("a")} {symbol} {Side("b")}";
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
        RowReference r => sheet.Find(r.Row) is { } place ? place.Row.Name ?? Tree.Label(sheet, r.Row) : "(a deleted row)",
        PathReference p => (Argument(sheet, registry, p.Root) is { Length: > 0 } root ? root : "the row above") + string.Concat(p.Steps.Select(st => st.ToString())),
        LoopVariable v => sheet.Find(v.Loop) is { } loop ? $"pass of {loop.Row.Name ?? Tree.Label(sheet, v.Loop)}" : "(a deleted loop)",
        Input i => $"input {i.Name}",
        Literal { Value: ChoiceValue c } => c.Choice,
        Literal l => l.Value.Summary,
        Call c => Selector(sheet, registry, c),
        _ => "?",
    };

    /// <summary>A selector, as its steps in words ("top edges", "edges › parallel to Z"), of the solid it selects
    /// from unless that is the row above.</summary>
    public static string Selector(Sheet sheet, Registry registry, Call call)
    {
        var of = Selectors.OfOperation(call.Operation) ?? Core.Selection.SelectorOf.Edges;
        var text = Selectors.Describe(Selectors.StepsOf(call.Arguments), of);
        return call.Arguments.TryGetValue("shape", out var shape) && Argument(sheet, registry, shape) is { Length: > 0 } s ? $"{text} of {s}" : text;
    }
}
