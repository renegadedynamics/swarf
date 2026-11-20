using Avalonia.Input;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// Sketch mode's typing in the view (C20, editing a sketch in the view): a dimension's value typed over where it's drawn.
/// The box is the viewer's own (<see cref="EntryBox"/>), and its keys come from the window's handler (MainView.OnKey),
/// as sketch mode's other keys do: the browser's view can't take the keyboard's focus as the desktop's can, and a text box
/// over the view would be hidden under the browser's canvas (C17).
/// </summary>
public sealed partial class ModelView
{
    /// <summary>The dimension whose value is drawn at a point of the sketch (its label's pill), or null.</summary>
    private string? DimensionAt(System.Numerics.Vector3 point) =>
        Session.NoteAt(point) is { } note && note < _sketchNoteSources.Count ? _sketchNoteSources[note].Dimension : null;

    /// <summary>Whether one dimension is selected in the sketch, and nothing is being typed: Enter opens it to type over.</summary>
    public bool DimensionSelected =>
        _store.State.Sketching is { Selected: [_], Editing: null } && SketchCommands.Offers(_store.State).Any(o => o.Id == "edit");

    /// <summary>Opens the selected dimension to type over, where it's drawn (Enter).</summary>
    public void EditSelectedDimension()
    {
        if (DimensionSelected && _store.State.Sketching is { Selected: [var only] })
        {
            _store.Dispatch(st => SketchCommands.EditDimension(st, _store.Registry, only));
        }
    }

    /// <summary>
    /// A key while sketch mode is typing in the view: a dimension being typed over takes every key, so none acts on the
    /// sketch or the graph meanwhile (Enter keeps what's typed, Esc leaves it as it was). False when nothing is being
    /// typed, for the key to do what it does in sketch mode.
    /// </summary>
    public bool SketchKey(KeyEventArgs e)
    {
        if (_store.State.Sketching is not { Editing: not null })
        {
            return false;
        }

        var ctrl = Ui.Ctrl(e);
        Func<AppState, AppState>? edit = e.Key switch
        {
            Key.Enter => st => SketchCommands.EditApply(st, _store.Registry),
            Key.Escape => SketchCommands.EditCancel,
            Key.Back or Key.Delete => SketchCommands.EditBack,
            Key.Left or Key.Right or Key.Home or Key.End => st => SketchCommands.EditSelect(st, whole: false),
            Key.A when ctrl => st => SketchCommands.EditSelect(st, whole: true),
            _ when !ctrl && Printable(e.KeySymbol) is { } typed => st => SketchCommands.EditType(st, typed),
            _ => null,
        };
        if (edit is not null)
        {
            _store.Dispatch(edit);
        }

        return true;
    }

    // The text a key types, if it types any: not a control character, and not with Ctrl or Cmd held.
    private static string? Printable(string? symbol) =>
        symbol is { Length: > 0 } s && s.All(c => !char.IsControl(c)) ? s : null;

    /// <summary>The box a dimension is typed over in, at its value as drawn, or none.</summary>
    private void ShowEntry()
    {
        var s = _store.State;
        if (s.Sketching is not { Editing: { } edit } m ||
            _sketchNoteSources.FirstOrDefault(n => n.Dimension == edit.Dimension) is not { } note)
        {
            Session.Entry = null;
            return;
        }

        Session.Entry = new EntryBox(note.At, edit.Text, edit.Whole)
        {
            Suffix = SketchCommands.EditUnit(s, edit.Text),
            Problem = edit.Problem,
            Label = SketchCommands.EditLabel(s, m),
        };
    }
}
