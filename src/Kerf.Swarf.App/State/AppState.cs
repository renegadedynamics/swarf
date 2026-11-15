using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Schematiq.Collections;

namespace Kerf.Swarf.App.State;

/// <summary>Undo and redo: a history of sheets (C15), the latest last.</summary>
public sealed record History(ISchematiqList<Sheet> Undo, ISchematiqList<Sheet> Redo)
{
    public static History Empty { get; } = new(SchematiqList.Empty<Sheet>(), SchematiqList.Empty<Sheet>());
}

/// <summary>
/// The whole app's state (C15): one immutable record. Commands (<see cref="Commands"/>) turn one into the next; views
/// show it and send commands. The camera and hover live in the viewer, not here, and aren't undone.
/// </summary>
public sealed record AppState
{
    public static AppState Empty { get; } = new();

    public Sheet Sheet { get; init; } = Sheet.Empty;

    /// <summary>The selected row: the inspector shows it and the view shows the model as it stood there.</summary>
    public RowId? Selected { get; init; }

    /// <summary>Elements picked in the view, by the shown row's id (C17). Cleared when the sheet changes.</summary>
    public IReadOnlySet<ElementRef> Picked { get; init; } = new HashSet<ElementRef>();

    /// <summary>The selected row's parameter whose inline selector the view shows (what it selects, on the solid it
    /// selects from), or null to show the row's result. Not undone; cleared when the row changes.</summary>
    public string? Inspecting { get; init; }

    /// <summary>The results of <see cref="ResultsOf"/>'s sheet; rows not in it are still being worked out.</summary>
    public IReadOnlyDictionary<RowId, Value> Results { get; init; } = new Dictionary<RowId, Value>();

    /// <summary>The sheet <see cref="Results"/> belong to: results are never shown against a sheet they weren't made from.</summary>
    public Sheet ResultsOf { get; init; } = Sheet.Empty;

    public bool Evaluating { get; init; }

    public History History { get; init; } = History.Empty;

    /// <summary>The open file's name, or null for a new sheet.</summary>
    public string? FileName { get; init; }

    /// <summary>The sheet as last opened or saved.</summary>
    public Sheet Saved { get; init; } = Sheet.Empty;

    /// <summary>Whether there are changes since the last save.</summary>
    public bool Dirty => !ReferenceEquals(Sheet, Saved);

    public bool CanUndo => History.Undo.Count > 0;
    public bool CanRedo => History.Redo.Count > 0;

    /// <summary>The selected row, if it is in the sheet.</summary>
    public Row? SelectedRow => Selected is { } id && Sheet.IndexOf(id) >= 0 ? Sheet[id] : null;

    /// <summary>A row's result, or null while it is still being worked out.</summary>
    public Value? ResultOf(RowId id) =>
        ReferenceEquals(ResultsOf, Sheet) && Results.TryGetValue(id, out var v) ? v : null;

    /// <summary>The title for the window: the file's name, marked when there are unsaved changes.</summary>
    public string Title => $"{(Dirty ? "• " : "")}{FileName ?? "Untitled"} – Swarf";
}
