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

    /// <summary>The pointer put at a point of the sketch, as moving it there does (the guide's scenes).</summary>
    internal void Point(System.Numerics.Vector3 at)
    {
        _pointer = at;
        ShowPreview();
    }

    /// <summary>Whether Alt is held, so the preview infers nothing, as a click then infers nothing (C15: Alt draws exactly
    /// where you click). Kept from the window's keys, as a pointer's move doesn't say which keys are held.</summary>
    public bool AltHeld
    {
        get => _altHeld;
        private set
        {
            if (_altHeld != value)
            {
                _altHeld = value;
                ShowPreview();
            }
        }
    }

    private bool _altHeld;

    /// <summary>A key pressed or let go anywhere in the window: whether Alt is held now.</summary>
    public void KeyHeld(KeyEventArgs e, bool down) =>
        AltHeld = e.Key is Key.LeftAlt or Key.RightAlt ? down : e.KeyModifiers.HasFlag(KeyModifiers.Alt);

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
        if (_store.State.Sketching is not { } m)
        {
            return false;
        }

        var ctrl = Ui.Ctrl(e);
        if (m.Editing is null)
        {
            return SizeKey(m, e, ctrl);
        }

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

    /// <summary>
    /// A key while a shape is drawn: a figure starts a size (the line's length, the rectangle's width then its height,
    /// the circle's diameter, the arc's radius), shown beside the pointer; once one is typed, every key that types goes
    /// into it (so a tool's letter can't fire while a size is typed: 25 mm, 1 in), Tab keeps a rectangle's width for its
    /// height, Enter places the shape at that size with the dimension that holds it, and Esc lets go of the size (a second
    /// Esc, of the shape). False for a key that isn't the size's, for it to do what it does in sketch mode.
    /// </summary>
    private bool SizeKey(SketchMode m, KeyEventArgs e, bool ctrl)
    {
        var typed = ctrl ? null : Printable(e.KeySymbol);
        if (m.Size is null)
        {
            if (typed is not null && SketchCommands.StartsSize(m, typed))
            {
                _store.Dispatch(st => SketchCommands.SizeType(st, typed));
                return true;
            }

            return false;
        }

        var snapping = !e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        Func<AppState, AppState>? size = e.Key switch
        {
            Key.Enter when _pointer is { } p => st => SketchCommands.SizeApply(st, new Kerf.Geometry.Point2D(p.X, p.Y), Session.WorldPerPixel(p) * 8, snapping),
            Key.Enter => st => SketchCommands.SizeApply(st, m.Clicks[^1].At, 0, snapping),
            Key.Escape => SketchCommands.Escape,
            Key.Back or Key.Delete => SketchCommands.SizeBack,
            Key.Tab => SketchCommands.SizeTab,
            _ when typed is not null => st => SketchCommands.SizeType(st, typed),
            _ => null,
        };
        if (size is null)
        {
            return false;
        }

        _store.Dispatch(size);
        return true;
    }

    // The text a key types, if it types any: not a control character, and not with Ctrl or Cmd held.
    private static string? Printable(string? symbol) =>
        symbol is { Length: > 0 } s && s.All(c => !char.IsControl(c)) ? s : null;

    /// <summary>The box a dimension is typed over in, at its value as drawn, or none.</summary>
    private void ShowEntry()
    {
        var s = _store.State;
        if (s.Sketching is { Size: { } size, Clicks.Count: > 0 } sizing &&
            (_pointer ?? new System.Numerics.Vector3((float)sizing.Clicks[^1].At.X, (float)sizing.Clicks[^1].At.Y, 0)) is var pointer)
        {
            // A size typed while drawing: beside the pointer (or the last click, with the pointer out of the view), clear
            // of the shape it draws.
            Session.Entry = new EntryBox(pointer, size.Text, false)
            {
                Label = SketchCommands.SizeLabel(sizing), Suffix = SketchCommands.SizeUnit(s, size.Text), Problem = size.Problem,
                Offset = new System.Numerics.Vector2(18, 22),
            };
            return;
        }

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

    // ----- How the sketch's lines are drawn, and the legend that says what each means (C16, C24: never colour alone)

    /// <summary>
    /// How each kind of the sketch's lines is drawn besides its colour, in device-independent pixels: its weight and its
    /// dashes, so none is told apart by colour alone, in either theme. Held lines are heavy, free ones light; construction
    /// is dashed long, as other CAD programs draw it, and the preview dotted; a conflict heaviest, worth-a-look heavy and
    /// dashed; what's selected heavy with grips at its points (SketchView draws those); a dimension's lines fine.
    /// </summary>
    public static (float Width, float Dash) Style(SketchMark kind) => kind switch
    {
        SketchMark.Fixed => (3.5f, 0),
        SketchMark.Free => (1.75f, 0),
        SketchMark.Construction => (1.5f, 7),
        SketchMark.Conflict => (5, 0),
        SketchMark.Warning => (4, 4),
        SketchMark.Selected => (4, 0),
        SketchMark.Preview => (2, 3),
        SketchMark.Dimension => (1.25f, 0),
        _ => (2, 0),
    };

    /// <summary>The sketch's strokes as the viewer's marks, each kind at its weight and dash; a curve's dashes run on from
    /// one of its short segments to the next.</summary>
    private static IEnumerable<Mark> Styled(IEnumerable<SketchStroke> strokes, Func<SketchMark, System.Numerics.Vector3> colour)
    {
        SketchStroke? last = null;
        var along = 0f;
        foreach (var stroke in strokes)
        {
            along = last is { } l && l.Kind == stroke.Kind && System.Numerics.Vector3.Distance(l.To, stroke.From) < 1e-6f
                ? along + System.Numerics.Vector3.Distance(l.From, l.To)
                : 0;
            var (width, dash) = Style(stroke.Kind);
            yield return new Mark(stroke.From, stroke.To, colour(stroke.Kind)) { Width = width, Dash = dash, Along = along };
            last = stroke;
        }
    }

    // What the legend shows: the problem marks' lines, then sketch mode's.
    private IReadOnlyList<LegendLine> _problemLegend = [], _sketchLegend = [];

    private void ShowLegend() => Session.Legend = [.. _problemLegend, .. _sketchLegend];

    /// <summary>
    /// Sketch mode's legend, in the view's bottom left as the problem marks' is (C24): a line for each kind of line drawn
    /// now, its swatch drawn as those lines are (weight, dashes, grips), with its words; and while what's free is shown,
    /// what its arrows mean. Outside sketch mode, none.
    /// </summary>
    private IReadOnlyList<LegendLine> SketchLegend(SketchView view, Func<SketchMark, System.Numerics.Vector3> colour)
    {
        if (_store.State.Sketching is not { } m)
        {
            return [];
        }

        var drawn = view.Lines.Select(l => l.Kind).ToHashSet();
        if (m.Tool != SketchTool.Select)
        {
            drawn.Add(SketchMark.Preview);
        }

        var lines = new List<LegendLine>();
        foreach (var (kind, words) in Meanings)
        {
            if (drawn.Contains(kind))
            {
                var (width, dash) = Style(kind);
                lines.Add(new LegendLine(words, kind == SketchMark.Preview ? Session.Colours.Hover : colour(kind), false)
                {
                    Width = width, Dash = dash, Ends = kind == SketchMark.Selected,
                });
            }
        }

        if (m.ShowingFree)
        {
            lines.Add(new LegendLine("↔ ↕  Free to move this way, as Kerf says each way", colour(SketchMark.Selected), false) { Swatch = false });
        }

        return lines;
    }

    /// <summary>What each kind of the sketch's lines means, in the legend's words, in the order it lists them.</summary>
    public static readonly IReadOnlyList<(SketchMark Kind, string Words)> Meanings =
    [
        (SketchMark.Fixed, "Held in place: fully constrained"),
        (SketchMark.Free, "Free: can still move, so not yet held"),
        (SketchMark.Construction, "Construction: helps, not part of the faces"),
        (SketchMark.Conflict, "In conflict, or where the solve stopped"),
        (SketchMark.Warning, "Worth a look: redundant, or flipped"),
        (SketchMark.Selected, "Selected"),
        (SketchMark.Dimension, "A dimension's lines, with its value"),
        (SketchMark.Preview, "What the next click makes"),
    ];
}
