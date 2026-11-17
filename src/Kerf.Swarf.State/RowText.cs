using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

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
    /// <param name="sheet">The sheet the row is in.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="row">The row.</param>
    /// <param name="showAbove">Say "the row above" where an argument is the row above, rather than leaving it out as the
    /// sheet does: for the assistant tools (C21), where an unseen default once hid a cut with the wrong tool.</param>
    public static string Describe(Sheet sheet, Registry registry, Row row, bool showAbove = false)
    {
        var op = Commands.OperationOf(sheet, registry, row.Operation);
        if (op is null)
        {
            return $"{row.Operation} (unknown operation)";
        }

        if (op.Id == Flow.ConstrainedSketch)
        {
            // Its drawing, in brief; its dimension rows are shown beneath it.
            var text = (row.Arguments.GetValueOrDefault("drawing") as Literal)?.Value as TextValue ?? op.Parameter("drawing")?.Default as TextValue;
            return Core.Sketching.Drawing.Read(text?.Text ?? "") is ({ } drawing, _) ? $"{op.DisplayName}: {drawing.Summary}" : $"{op.DisplayName}: a drawing it can't read";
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

        if (op.Category == "Outlines")
        {
            // Points in the sketch's plane read as a maker writes them: "Line: (0, -10) to (50, -10)", "Line to: (50, 10)".
            string Point(string name) => row.Arguments.TryGetValue(name, out var a) && a is Literal { Value: VectorValue v } && v.Z == 0
                ? $"({NumberValue.Format(v.X)}, {NumberValue.Format(v.Y)})"
                : row.Arguments.TryGetValue(name, out var b) ? Argument(sheet, registry, b) : op.Parameter(name)?.Default?.Summary ?? "?";
            var outline = row.Arguments.TryGetValue("outline", out var o) && Argument(sheet, registry, o) is { Length: > 0 } from ? $" from {from}" : "";
            return op.Id switch
            {
                "outline.line" => $"{op.DisplayName}: {Point("from")} to {Point("to")}",
                "outline.arc-to" => $"{op.DisplayName}: {Point("to")}, through {Point("through")}{outline}",
                "outline.radius-arc-to" => $"{op.DisplayName}: {Point("to")}, radius {(row.Arguments.TryGetValue("radius", out var r) ? Argument(sheet, registry, r) : "10 mm")}{outline}",
                "outline.close" => outline.Length > 0 ? $"{op.DisplayName}{outline}" : op.DisplayName,
                _ => $"{op.DisplayName}: {Point("to")}{outline}",
            };
        }

        var parts = new List<string>();
        var combining = op.Parameters.FirstOrDefault(p => p.OnlyWhen is not null)?.OnlyWhen?.Choice;
        foreach (var p in op.Parameters)
        {
            if (p.Name == combining || !op.Uses(p, row.Arguments))
            {
                continue; // a new solid says nothing; joining and the rest read with their target, below
            }

            if (p.OnlyWhen is { } when)
            {
                var choice = (row.Arguments.GetValueOrDefault(when.Choice) as Literal)?.Value is ChoiceValue c ? c.Choice : "";
                var how = choice switch { "Join" => "joined to", "Cut" => "cut from", "Intersect" => "intersected with", _ => choice.ToLowerInvariant() };
                var to = row.Arguments.TryGetValue(p.Name, out var t) ? (t is Above ? "the row above" : Argument(sheet, registry, t)) : "no target yet";
                parts.Add($"{how} {to}");
                continue;
            }

            if (!row.Arguments.TryGetValue(p.Name, out var a))
            {
                continue;
            }

            if (a is Literal { Value: BooleanValue b } && op.Parameters.Count > 1)
            {
                // A yes-or-no reads as its name when yes ("both ways"), and not at all when no.
                if (b.Boolean)
                {
                    parts.Add(p.DisplayName.ToLowerInvariant());
                }

                continue;
            }

            if (a is Above && showAbove)
            {
                parts.Add(p.Kind is ValueKind.Part or ValueKind.Sketch ? $"{p.DisplayName.ToLowerInvariant()}: the row above" : "the row above");
            }
            else if (Argument(sheet, registry, a) is { Length: > 0 } text)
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
        SketchValue k => Holes.PointsOf(k.Sketch).Count is var points && points > 0 && k.Sketch.Faces().Count == 0
            ? $"sketch, {(points == 1 ? "1 point" : $"{points} points")}"
            : (k.Sketch.Faces().Count is var faces && faces == 1 ? $"sketch, {Round(k.Sketch.Area)} mm²" : $"sketch, {faces} faces, {Round(k.Sketch.Area)} mm²") +
              (points == 0 ? "" : points == 1 ? ", 1 point" : $", {points} points"),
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
