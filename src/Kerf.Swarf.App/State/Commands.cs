using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Schematiq.Collections;

namespace Kerf.Swarf.App.State;

/// <summary>
/// The commands (C15): pure functions from one state to the next. Each change to the sheet is one undo step. A command
/// that changes nothing returns the same state, so the store can tell.
/// </summary>
public static class Commands
{
    /// <summary>How many sheets undo keeps.</summary>
    public const int UndoDepth = 500;

    // ----- Changing the sheet

    /// <summary>A new sheet, one undo step later; the selection kept if its row survives.</summary>
    public static AppState Edit(AppState s, Sheet sheet, RowId? select = null)
    {
        if (ReferenceEquals(sheet, s.Sheet))
        {
            return s;
        }

        var undo = s.History.Undo.Push(s.Sheet);
        if (undo.Count > UndoDepth)
        {
            undo = undo.RemoveAt(0);
        }

        return s with
        {
            Sheet = sheet,
            History = new History(undo, SchematiqList.Empty<Sheet>()),
            Selected = Keep(sheet, select ?? s.Selected),
            Picked = new HashSet<ElementRef>(),
        };
    }

    /// <summary>Adds a row of an operation after the selected row (or at the end), filled in as a maker would expect:
    /// the row above where the operation takes it, a selector of the top edges or faces where it needs some, and the
    /// parameters' defaults. A part it can't guess (a Boolean's tool) is left for the user, and shows as missing.</summary>
    public static AppState AddRow(AppState s, Registry registry, string operation)
    {
        var op = registry.Find(operation) ?? throw new ArgumentException($"No operation {operation}.", nameof(operation));
        var index = s.SelectedRow is { } selected ? s.Sheet.IndexOf(selected.Id) + 1 : s.Sheet.Rows.Count;
        var above = index > 0 ? registry.Find(s.Sheet.Rows[index - 1].Operation)?.Output : null;
        var arguments = new List<(string, Argument)>();
        foreach (var p in op.Parameters)
        {
            if (DefaultArgument(p, above, index > 0) is { } argument)
            {
                arguments.Add((p.Name, argument));
            }
        }

        var row = Row.Create(op.Id, op.Version, [.. arguments]);
        return Edit(s, s.Sheet.Insert(index, row), row.Id);
    }

    private static Argument? DefaultArgument(Parameter p, ValueKind? above, bool hasAbove)
    {
        switch (p.Kind)
        {
            case ValueKind.Part when p.TakesAbove && hasAbove:
                return Above.Instance;
            case ValueKind.Edges or ValueKind.Faces when p.TakesAbove && above == p.Kind:
                return Above.Instance;
            case ValueKind.Edges or ValueKind.Faces when hasAbove:
                // The top ones: grouped along Z, the last group. A maker's usual first choice, and easy to change.
                var selector = p.Kind == ValueKind.Edges ? "select.edges" : "select.faces";
                return new Call(selector, 1, Row.Args(("shape", Above.Instance), ("group", new Literal(new ChoiceValue("Z"))),
                                                      ("pick", new Literal(new ChoiceValue("last")))));
            default:
                return p.Default is { } d ? new Literal(d) : null;
        }
    }

    public static AppState DeleteRow(AppState s, RowId id)
    {
        var index = s.Sheet.IndexOf(id);
        if (index < 0)
        {
            return s;
        }

        var sheet = s.Sheet.Remove(id);
        var next = sheet.Rows.Count == 0 ? (RowId?)null : sheet.Rows[Math.Min(index, sheet.Rows.Count - 1)].Id;
        return Edit(s, sheet, next);
    }

    /// <summary>Moves a row up (negative) or down. References keep pointing at the same rows, so a move that puts a
    /// row below one it uses shows that loudly, as the evaluator's "row-below" error.</summary>
    public static AppState MoveRow(AppState s, RowId id, int by)
    {
        var index = s.Sheet.IndexOf(id);
        var to = index + by;
        if (index < 0 || to < 0 || to >= s.Sheet.Rows.Count || by == 0)
        {
            return s;
        }

        var row = s.Sheet[id];
        return Edit(s, s.Sheet.Remove(id).Insert(to, row), id);
    }

    /// <summary>Why a row can't have a name, or null if it can. Names are optional, unique and not blank.</summary>
    public static string? CheckName(Sheet sheet, RowId id, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null; // no name
        }

        var clash = sheet.Rows.FirstOrDefault(r => r.Id != id && string.Equals(r.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        return clash is null ? null : $"Row {sheet.IndexOf(clash.Id) + 1} is already called \"{clash.Name}\".";
    }

    public static AppState Rename(AppState s, RowId id, string? name)
    {
        if (s.Sheet.IndexOf(id) < 0 || CheckName(s.Sheet, id, name) is not null)
        {
            return s;
        }

        var trimmed = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        var row = s.Sheet[id];
        return row.Name == trimmed ? s : Edit(s, s.Sheet.Replace(row.WithName(trimmed)));
    }

    /// <summary>Sets one of a row's arguments (null removes it, so the parameter's default or a "missing" error shows).</summary>
    public static AppState SetArgument(AppState s, RowId id, string parameter, Argument? argument)
    {
        if (s.Sheet.IndexOf(id) < 0)
        {
            return s;
        }

        var row = s.Sheet[id];
        var current = row.Arguments.TryGetValue(parameter, out var a) ? a : null;
        if (Equals(current, argument))
        {
            return s;
        }

        var changed = argument is null
            ? row with { Arguments = row.Arguments.Remove(parameter) }
            : row.WithArgument(parameter, argument);
        return Edit(s, s.Sheet.Replace(changed));
    }

    /// <summary>Points an argument at another row, naming that row first if it has no name (C7: a reference shows the
    /// name), in one undo step.</summary>
    public static AppState Reference(AppState s, Registry registry, RowId id, string parameter, RowId target)
    {
        if (s.Sheet.IndexOf(id) < 0 || s.Sheet.IndexOf(target) < 0)
        {
            return s;
        }

        var stem = registry.Find(s.Sheet[target].Operation)?.NameStem ?? "row";
        var sheet = s.Sheet.EnsureNamed(target, stem);
        var row = sheet[id].WithArgument(parameter, new RowReference(target));
        return Edit(s, sheet.Replace(row));
    }

    // ----- Undo and redo

    public static AppState Undo(AppState s)
    {
        if (!s.CanUndo)
        {
            return s;
        }

        var previous = s.History.Undo[^1];
        return s with
        {
            Sheet = previous,
            History = new History(s.History.Undo.RemoveAt(s.History.Undo.Count - 1), s.History.Redo.Push(s.Sheet)),
            Selected = Keep(previous, s.Selected),
            Picked = new HashSet<ElementRef>(),
        };
    }

    public static AppState Redo(AppState s)
    {
        if (!s.CanRedo)
        {
            return s;
        }

        var next = s.History.Redo[^1];
        return s with
        {
            Sheet = next,
            History = new History(s.History.Undo.Push(s.Sheet), s.History.Redo.RemoveAt(s.History.Redo.Count - 1)),
            Selected = Keep(next, s.Selected),
            Picked = new HashSet<ElementRef>(),
        };
    }

    // ----- Selection

    public static AppState Select(AppState s, RowId? id) =>
        s.Selected == id || (id is { } i && s.Sheet.IndexOf(i) < 0) ? s : s with { Selected = id, Picked = new HashSet<ElementRef>() };

    /// <summary>Selects the row a number of places away from the selected one (the first or last if none is).</summary>
    public static AppState SelectBy(AppState s, int by)
    {
        if (s.Sheet.Rows.Count == 0)
        {
            return s;
        }

        var index = s.SelectedRow is { } r ? s.Sheet.IndexOf(r.Id) + by : by > 0 ? 0 : s.Sheet.Rows.Count - 1;
        return Select(s, s.Sheet.Rows[Math.Clamp(index, 0, s.Sheet.Rows.Count - 1)].Id);
    }

    public static AppState Pick(AppState s, IReadOnlySet<ElementRef> picked) => s with { Picked = picked };

    // ----- Files

    /// <summary>A new, empty sheet. Undo doesn't reach back into another document.</summary>
    public static AppState New() => AppState.Empty;

    public static AppState Opened(Sheet sheet, string fileName) => AppState.Empty with
    {
        Sheet = sheet,
        Saved = sheet,
        FileName = fileName,
        Selected = sheet.Rows.Count > 0 ? sheet.Rows[^1].Id : null,
    };

    public static AppState Saved(AppState s, string fileName) => s with { Saved = s.Sheet, FileName = fileName };

    // ----- Results, from the store's evaluation

    /// <summary>Results for a sheet; ignored if the sheet has changed since (a newer evaluation is on its way).</summary>
    public static AppState WithResults(AppState s, Sheet sheet, IReadOnlyDictionary<RowId, Value> results, bool evaluating) =>
        ReferenceEquals(sheet, s.Sheet) ? s with { Results = results, ResultsOf = sheet, Evaluating = evaluating } : s;

    private static RowId? Keep(Sheet sheet, RowId? id) =>
        id is { } i && sheet.IndexOf(i) >= 0 ? i : sheet.Rows.Count > 0 ? sheet.Rows[^1].Id : null;
}
