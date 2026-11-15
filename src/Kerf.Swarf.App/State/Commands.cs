using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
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
                return Selectors.Inline(Selectors.Of(p.Kind), Selectors.Top, Above.Instance);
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
        s.Selected == id || (id is { } i && s.Sheet.IndexOf(i) < 0) ? s : s with { Selected = id, Picked = new HashSet<ElementRef>(), Inspecting = null };

    /// <summary>Shows what one of the selected row's inline selectors selects (null: the row's result again).</summary>
    public static AppState Inspect(AppState s, string? parameter) => s.Inspecting == parameter ? s : s with { Inspecting = parameter, Picked = new HashSet<ElementRef>() };

    // ----- Selectors from picks (C14)

    /// <summary>The argument for a solid, seen from a row at <paramref name="index"/>: the row above if it is that,
    /// else a reference (naming the solid's row, C7).</summary>
    private static (Sheet Sheet, Argument Argument) SolidFrom(Sheet sheet, Registry registry, RowId source, int index)
    {
        if (index > 0 && sheet.Rows[index - 1].Id == source)
        {
            return (sheet, Above.Instance);
        }

        var named = sheet.EnsureNamed(source, registry.Find(sheet[source].Operation)?.NameStem ?? "row");
        return (named, new RowReference(source));
    }

    /// <summary>
    /// Adds a row of an operation that works on a selection (a fillet, a chamfer, an extrusion, or a selector row
    /// itself) straight after the row whose solid the picks were made on, selecting with these steps. Inserted there,
    /// it takes that row's solid as the row above, and the rows that worked on it work on the new row's result, as
    /// inserting a step in a chain should.
    /// </summary>
    public static AppState AddForSelection(AppState s, Registry registry, string operation, SelectorOf of, SelectorSteps steps, string fingerprint, RowId source)
    {
        var op = registry.Find(operation) ?? throw new ArgumentException($"No operation {operation}.", nameof(operation));
        var index = s.Sheet.IndexOf(source);
        if (index < 0)
        {
            return s;
        }

        Row row;
        if (Selectors.OfOperation(operation) is not null)
        {
            row = Row.Create(op.Id, op.Version, ("shape", Above.Instance), ("steps", new Literal(new TextValue(steps.ToString()))),
                             ("fingerprint", new Literal(new TextValue(fingerprint))));
        }
        else
        {
            var arguments = new List<(string, Argument)>();
            foreach (var p in op.Parameters)
            {
                if (p.Kind == (of == SelectorOf.Edges ? ValueKind.Edges : ValueKind.Faces))
                {
                    arguments.Add((p.Name, Selectors.Inline(of, steps, Above.Instance, fingerprint)));
                }
                else if (p.Kind == ValueKind.Part && p.TakesAbove)
                {
                    arguments.Add((p.Name, Above.Instance));
                }
                else if (p.Default is { } d)
                {
                    arguments.Add((p.Name, new Literal(d)));
                }
            }

            row = Row.Create(op.Id, op.Version, [.. arguments]);
        }

        return Edit(s, s.Sheet.Insert(index + 1, row), row.Id);
    }

    /// <summary>Uses a selection for one of a row's parameters: an inline selector of the solid the picks were made on.</summary>
    public static AppState UseSelection(AppState s, Registry registry, RowId row, string parameter, SelectorOf of, SelectorSteps steps, string fingerprint, RowId source)
    {
        var index = s.Sheet.IndexOf(row);
        if (index < 0 || s.Sheet.IndexOf(source) < 0 || s.Sheet.IndexOf(source) >= index)
        {
            return s; // a row can only use a solid above it (C7)
        }

        var (sheet, shape) = SolidFrom(s.Sheet, registry, source, index);
        var changed = sheet[row].WithArgument(parameter, Selectors.Inline(of, steps, shape, fingerprint));
        return Edit(s, sheet.Replace(changed));
    }

    /// <summary>Gives a selector (a selector row's, or an inline one in a parameter) new steps and fingerprint.</summary>
    public static AppState SetSteps(AppState s, RowId row, string? parameter, SelectorSteps steps, string fingerprint)
    {
        if (s.Sheet.IndexOf(row) < 0)
        {
            return s;
        }

        var r = s.Sheet[row];
        var stepsArgument = new Literal(new TextValue(steps.ToString()));
        var fingerprintArgument = new Literal(new TextValue(fingerprint));
        if (parameter is null)
        {
            return Edit(s, s.Sheet.Replace(r.WithArgument("steps", stepsArgument).WithArgument("fingerprint", fingerprintArgument)));
        }

        if (!r.Arguments.TryGetValue(parameter, out var a) || a is not Call call)
        {
            return s;
        }

        var updated = call with { Arguments = call.Arguments.SetItem("steps", stepsArgument).SetItem("fingerprint", fingerprintArgument) };
        return Equals(updated, call) ? s : Edit(s, s.Sheet.Replace(r.WithArgument(parameter, updated)));
    }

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

    /// <summary>Changes how the model is shown (not undone).</summary>
    public static AppState View(AppState s, Func<ViewOptions, ViewOptions> change)
    {
        var view = change(s.View);
        return view == s.View ? s : s with { View = view };
    }

    /// <summary>Peels a face away, so what is behind it shows.</summary>
    public static AppState Peel(AppState s, ElementRef face) =>
        face.Kind != ElementKind.Face || s.View.Peeled.Contains(face) ? s : View(s, v => v with { Peeled = new HashSet<ElementRef>(v.Peeled) { face } });

    /// <summary>Isolates faces: peels away every other face of their solid (which has <paramref name="faceCount"/>).</summary>
    public static AppState Isolate(AppState s, IReadOnlyCollection<ElementRef> faces, int faceCount)
    {
        var kept = faces.Where(f => f.Kind == ElementKind.Face).ToList();
        if (kept.Count == 0 || kept.Select(f => f.Item).Distinct().Count() != 1)
        {
            return s;
        }

        var item = kept[0].Item;
        var peeled = Enumerable.Range(0, faceCount).Select(i => new ElementRef(item, ElementKind.Face, i)).Except(kept).ToHashSet();
        return View(s, v => v with { Peeled = peeled });
    }

    /// <summary>Shows every face again.</summary>
    public static AppState ShowAll(AppState s) => s.View.Peeled.Count == 0 ? s : View(s, v => v with { Peeled = new HashSet<ElementRef>() });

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
