using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Input;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer;
using Kerf.Geometry;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// Sketch mode's typing in the view (C20, editing a sketch in the view): a dimension's value typed over where it's drawn,
/// and a size typed while a shape is drawn. What's typed goes into a real text box of the app's (<see cref="EntryText"/>),
/// out of sight in sketch mode's bar, so it behaves as any text box does (the caret moved by the arrows, Home and End,
/// selection with Shift, Delete forwards, paste, a keyboard's own way of typing, decimal commas, a screen reader); the
/// viewer draws what it holds at the dimension or beside the pointer (<see cref="EntryBox"/>), as a text box over the view
/// would be hidden under the browser's canvas (C17).
/// </summary>
public sealed partial class ModelView
{
    // ----- The sketch's plane (D11 of docs/format-4.md): its own XY, where its marks are worked out and its clicks read,
    // put in the model where the sketch is drawn. The viewer has only the model's coordinates, so every point goes through
    // here on its way in or out.

    private global::Kerf.Geometry.Frame3D _frame = Frame3D.XY;
    private System.Numerics.Vector3 _frameOrigin, _frameX = System.Numerics.Vector3.UnitX, _frameY = System.Numerics.Vector3.UnitY, _frameZ = System.Numerics.Vector3.UnitZ;

    /// <summary>Draws the sketch shown, and reads what's clicked, on this plane.</summary>
    private void OnFrame(global::Kerf.Geometry.Frame3D frame)
    {
        _frame = frame;
        static System.Numerics.Vector3 V(double x, double y, double z) => new((float)x, (float)y, (float)z);
        (_frameOrigin, _frameX, _frameY, _frameZ) = (V(frame.Origin.X, frame.Origin.Y, frame.Origin.Z), V(frame.XDirection.X, frame.XDirection.Y, frame.XDirection.Z),
                                                      V(frame.YDirection.X, frame.YDirection.Y, frame.YDirection.Z), V(frame.ZDirection.X, frame.ZDirection.Y, frame.ZDirection.Z));
    }

    /// <summary>A point of the sketch's own XY in the model.</summary>
    private System.Numerics.Vector3 World(double x, double y) => _frameOrigin + _frameX * (float)x + _frameY * (float)y;

    private System.Numerics.Vector3 World(System.Numerics.Vector3 local) => World(local.X, local.Y);

    private System.Numerics.Vector3 World(Kerf.Geometry.Point2D local) => World(local.X, local.Y);

    /// <summary>A direction in the sketch's own XY, in the model.</summary>
    private System.Numerics.Vector3 Along(double x, double y) => _frameX * (float)x + _frameY * (float)y;

    /// <summary>A point of the model, on the drawing plane, in the sketch's own XY.</summary>
    private Kerf.Geometry.Point2D Local(System.Numerics.Vector3 world)
    {
        var d = world - _frameOrigin;
        return new Kerf.Geometry.Point2D(System.Numerics.Vector3.Dot(d, _frameX), System.Numerics.Vector3.Dot(d, _frameY));
    }

    /// <summary>The plane to draw on, as the viewer takes it: the points p with n · p + d = 0.</summary>
    private System.Numerics.Plane DrawingPlane() => new(_frameZ, -System.Numerics.Vector3.Dot(_frameZ, _frameOrigin));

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
    /// where you click). Taken from the pointer's own events, as the click's is, so the two agree; a key pressed or let go
    /// changes it at once, until the pointer next moves, and the window losing the focus lets go of it (Alt+Tab, whose
    /// release is never seen).</summary>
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

    /// <summary>A key pressed or let go anywhere in the window: whether Alt is held now, until the pointer says.</summary>
    public void KeyHeld(KeyEventArgs e, bool down) =>
        AltHeld = e.Key is Key.LeftAlt or Key.RightAlt ? down : e.KeyModifiers.HasFlag(KeyModifiers.Alt);

    /// <summary>The window lost the focus: no key counts as held, as their releases go elsewhere.</summary>
    public void LetGoOfKeys() => AltHeld = false;

    // The keys the pointer's last event said were held: what the preview goes by, as the click does.
    private void PointerKeys() => AltHeld = Session.PointerKeys.HasFlag(Modifiers.Alt);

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

    // ----- The text box what's typed in the view goes into

    // The text box, what it holds now (a dimension's value, by the dimension; a size, by how many sizes are kept), whether
    // the app is setting its text (so that isn't taken for typing), and the figure that started a size, whose text may
    // follow its key press into the box (the key started the size and focused the box; its text mustn't be typed twice).
    private TextBox? _entry;
    private (string Kind, string Key)? _entryFor;
    private string? _entryKnown; // the text the box and the state last agreed on
    private bool _entrySetting;
    private string? _entryStarted;

    /// <summary>
    /// The text box a dimension's value or a size is typed into: a real one, so it takes every key a text box takes and
    /// the window's shortcuts that it has no use for still work (MainView.OnKey, Ui.Keeps), out of sight in sketch mode's
    /// bar (not over the view, where the browser's canvas would cover it), the viewer drawing what it holds. Named for a
    /// screen reader by what it's for.
    /// </summary>
    private TextBox EntryText()
    {
        var box = new TextBox
        {
            Name = "SketchEntry", Width = 1, Height = 1, MinWidth = 0, MinHeight = 0, Padding = new Avalonia.Thickness(0),
            BorderThickness = new Avalonia.Thickness(0), Opacity = 0, IsTabStop = false, AcceptsReturn = false, AcceptsTab = false,
            IsHitTestVisible = false, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        };
        // Until a dimension or a size is typed (which names it by what it's for, below): what it's for in general.
        Avalonia.Automation.AutomationProperties.SetName(box, "A size typed in the view");
        box.TextChanged += (_, _) => EntryTyped();
        box.PropertyChanged += (_, e) =>
        {
            if (!_entrySetting && (e.Property == TextBox.CaretIndexProperty || e.Property == TextBox.SelectionStartProperty || e.Property == TextBox.SelectionEndProperty))
            {
                ShowEntry();
            }
        };
        box.LostFocus += (_, _) => EntryLeft();
        box.AddHandler(InputElement.TextInputEvent, (_, e) =>
        {
            if (_entryStarted is { } started && e.Text == started)
            {
                e.Handled = true; // the figure that started the size, already in it
            }

            _entryStarted = null;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _entry = box;
        return box;
    }

    /// <summary>Whether the keyboard's focus is in the box a dimension or a size is typed into.</summary>
    public bool EntryFocused => _entry?.IsFocused == true;

    // The text box's text, typed, pasted or deleted, into the state: the dimension's box's, or the size's.
    private void EntryTyped()
    {
        if (_entrySetting || _entry is null || _entryFor is null)
        {
            return;
        }

        var text = _entry.Text ?? "";
        _entryKnown = text;
        _store.Dispatch(st => st.Sketching is { Editing: not null } ? SketchCommands.EditText(st, text) : SketchCommands.SizeText(st, text));
    }

    // The focus gone from the text box (a click, or a key, elsewhere): what it held is let go of, nothing applied, as Esc.
    private void EntryLeft()
    {
        if (_entrySetting || _entryFor is null)
        {
            return;
        }

        _entryFor = null;
        var pressed = _pressing;
        _store.Dispatch(st => st.Sketching is { Editing: not null } ? SketchCommands.EditLeave(st, pressed) : SketchCommands.SizeDrop(st));
    }

    // Whether the focus is being taken to the view by a press on it, whose click is still to come.
    private bool _pressing;

    /// <summary>The view takes the keyboard's focus (a press on it, or the box being typed in closed), away from any text
    /// box: so the keys typed next are the view's and the sketch's, never a box's elsewhere.</summary>
    private void FocusView(bool pressed = false)
    {
        if (_viewer is { IsFocused: false } viewer)
        {
            _pressing = pressed;
            try
            {
                viewer.Focus();
            }
            finally
            {
                _pressing = false;
            }
        }
    }

    /// <summary>A press in the box drawn in the view: it stays open, its caret put where it was pressed (between the
    /// characters nearest, by the typeface's own measure of the text, as it's drawn), and nothing selected.</summary>
    private void EntryPressed(int caret)
    {
        if (_entry is not { } box || _entryFor is null)
        {
            return;
        }

        if (!box.IsFocused)
        {
            _entrySetting = true;
            try
            {
                box.Focus();
            }
            finally
            {
                _entrySetting = false;
            }
        }

        box.ClearSelection();
        box.CaretIndex = Math.Clamp(caret, 0, box.Text?.Length ?? 0);
        _store.Dispatch(st => SketchCommands.EditSelect(st, whole: false));
    }

    /// <summary>
    /// The text box made to hold what the state says is being typed, and to have the focus while it is: opened on a
    /// dimension's value (all of it selected) or a size's first figure (the caret after it); its text kept as the state has
    /// it when a command changes it; and when nothing is being typed, the focus back to the view.
    /// </summary>
    private void FollowEntry()
    {
        if (_entry is null)
        {
            return;
        }

        var m = _store.State.Sketching;
        (string Kind, string Key, string Text, bool Whole, string Name)? wanted = m switch
        {
            { Editing: { } e } => ("edit", e.Dimension, e.Text, e.Whole, $"The value of {SketchCommands.EditLabel(_store.State, m) ?? "the dimension"}"),
            { Size: { } z } sizing when SketchCommands.SizeField(sizing) is not null => ("size", z.Kept.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), z.Text, false,
                                                         SketchCommands.SizeLabel(sizing) ?? "Size"),
            _ => null,
        };
        if (wanted is not { } w)
        {
            if (_entryFor is not null)
            {
                _entryFor = null;
                if (_entry.IsFocused)
                {
                    FocusView();
                }
            }

            return;
        }

        var fresh = _entryFor != (w.Kind, w.Key);
        _entryFor = (w.Kind, w.Key);
        Avalonia.Automation.AutomationProperties.SetName(_entry, w.Name);
        // The state's text into the box only where a command changed it, not as the box's own typing reaches the state (the
        // caret moves before the text is told, and the state would undo what was just typed).
        var known = _entryKnown;
        _entryKnown = w.Text;
        if (fresh || w.Text != known)
        {
            _entrySetting = true;
            try
            {
                _entry.Text = w.Text;
                if (w.Whole)
                {
                    _entry.SelectAll();
                }
                else
                {
                    _entry.ClearSelection();
                    _entry.CaretIndex = w.Text.Length;
                }
            }
            finally
            {
                _entrySetting = false;
            }
        }

        if (fresh && !_entry.IsFocused)
        {
            _entrySetting = true;
            try
            {
                _entry.Focus();
            }
            finally
            {
                _entrySetting = false;
            }
        }
    }

    /// <summary>
    /// A key while the focus is in the box being typed in: the few the box doesn't take as a text box would. Enter keeps
    /// what's typed (a dimension's value, or the shape at its size); Esc leaves it; Tab keeps what's typed for the next
    /// (a rectangle's width for its height, a point's X for its Y, a line's length for its angle); Backspace in one left
    /// empty goes back to the one before; undo and redo close the box first, then undo or
    /// redo. False for every other key, which is the box's, or (a chord it has no use for: save, the palette) the window's.
    /// </summary>
    public bool EntryKey(KeyEventArgs e)
    {
        _entryStarted = null; // a key after the one that started a size: its text is typed as it comes
        if (_store.State.Sketching is not { } m || !EntryFocused)
        {
            return false;
        }

        // Undo and redo as the platform has them (Ctrl+Z and Ctrl+Y; Cmd+Z and Cmd+Shift+Z on a Mac): the box closed first,
        // so the undo is of the graph, not of the box's few characters.
        var keys = Avalonia.Application.Current?.PlatformSettings?.HotkeyConfiguration;
        var undo = keys?.Undo.Any(g => g.Matches(e)) == true;
        if (undo || keys?.Redo.Any(g => g.Matches(e)) == true)
        {
            _store.Dispatch(st => st.Sketching is { Editing: not null } ? SketchCommands.EditCancel(st) : SketchCommands.SizeDrop(st));
            _store.Dispatch(undo ? Commands.Undo : Commands.Redo);
            return true;
        }

        if (Ui.Ctrl(e) || e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            return false;
        }

        // Shift+Tab leaves the box, the way back out of it as Tab is the way in where single letters are off: the focus
        // goes back to the view, which closes the box, keeping nothing typed (said in the bar, as any way out is).
        if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.Shift)
        {
            FocusView();
            return true;
        }

        Func<AppState, AppState>? act = (m.Editing, e.Key) switch
        {
            (not null, Key.Enter) => st => SketchCommands.EditApply(st, _store.Registry),
            (not null, Key.Escape) => SketchCommands.EditCancel,
            (null, Key.Enter) when _pointer is { } p => st => SketchCommands.SizeApply(st, Local(p), Session.WorldPerPixel(p) * 8, !AltHeld),
            (null, Key.Enter) => st => SketchCommands.SizeApply(st, m.Clicks.Count > 0 ? m.Clicks[^1].At : new Kerf.Geometry.Point2D(0, 0), 0, !AltHeld),
            (null, Key.Escape) => SketchCommands.Escape,
            (null, Key.Tab) => SketchCommands.SizeTab,
            (null, Key.Back) when string.IsNullOrEmpty(_entry!.Text) => SketchCommands.SizeBack,
            _ => null,
        };
        if (act is null)
        {
            return false;
        }

        _store.Dispatch(act);
        return true;
    }

    /// <summary>
    /// A key while a shape is drawn and the view has the keys: a figure (or a decimal point) starts a size (before the
    /// shape's first point, its X, then Y; the line's length, then angle; the rectangle's width then its height, the
    /// circle's diameter, the arc's radius), shown beside the pointer, and the text box takes the keys from there
    /// (<see cref="EntryKey"/>), so a tool's letter can't fire while a size is typed (25 mm, 1 in); a minus starts a point's
    /// X (left of the origin); + and − step a polygon's sides or a pattern's count. Those are keys of one character, so they
    /// act only where <paramref name="characters"/> says (the model focused, the Single-letter keys switch on, D1). Where
    /// they can't (the switch off), Tab with the view focused starts a size empty (<paramref name="tab"/>), so a size can
    /// always be typed; with the switch on, Tab is as it always was, moving the focus. A modal owner, ahead of the key table: false for any other key, for the table to look it up (a tool's
    /// letter is a row in its sketching context).
    /// </summary>
    public bool SketchKey(KeyEventArgs e, bool characters, bool tab)
    {
        if (_store.State.Sketching is not { Editing: null, Size: null } m || Ui.Ctrl(e) || e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            return false;
        }

        // Tab where a size can be typed: its box, empty, as Tab opens a handle's.
        if (tab && e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.None && SketchCommands.StartsSize(m, "0"))
        {
            _store.Dispatch(st => SketchCommands.SizeType(st, ""));
            return true;
        }

        if (!characters)
        {
            return false;
        }

        if (Printable(e.KeySymbol) is { } typed && SketchCommands.StartsSize(m, typed))
        {
            _entryStarted = typed;
            _store.Dispatch(st => SketchCommands.SizeType(st, typed));
            return true;
        }

        // A polygon's sides, one more or one fewer, before its centre is placed.
        if (m is { Tool: SketchTool.Polygon, Clicks.Count: 0 } && Step(e) is { } sides)
        {
            _store.Dispatch(st => SketchCommands.StepSides(st, sides));
            return true;
        }

        // A pattern's count, one more or one fewer, before its click.
        if (m is { Tool: SketchTool.PatternLine or SketchTool.PatternCircle } && Step(e) is { } count)
        {
            _store.Dispatch(st => SketchCommands.Count(st, (st.Sketching?.Count ?? 3) + count));
            return true;
        }

        return false;
    }

    /// <summary>Sketch mode's tools, in the order the bar has them, and what each is called. Their keys are rows of the key
    /// table in the sketching context (C15's keys and navigation, D1), so each can be changed or turned off; the palette
    /// names each too, with the words other programs use.</summary>
    public static readonly IReadOnlyList<(SketchTool Tool, string Label)> SketchTools =
    [
        (SketchTool.Select, "Select"),
        (SketchTool.Line, "Line"),
        (SketchTool.Spline, "Spline"),
        (SketchTool.Rectangle, "Rectangle"),
        (SketchTool.CentreRectangle, "Centre rectangle"),
        (SketchTool.Circle, "Circle"),
        (SketchTool.Ellipse, "Ellipse"),
        (SketchTool.Arc, "Arc"),
        (SketchTool.ThreePointArc, "Three-point arc"),
        (SketchTool.TangentArc, "Tangent arc"),
        (SketchTool.Point, "Point"),
        (SketchTool.Polygon, "Polygon"),
        (SketchTool.Slot, "Slot"),
        (SketchTool.RoundedRectangle, "Rounded rectangle"),
        (SketchTool.Fillet, "Fillet"),
        (SketchTool.Mirror, "Mirror"),
        (SketchTool.Trim, "Trim"),
        (SketchTool.Extend, "Extend"),
        (SketchTool.ModelEdge, "Model edge"),
    ];

    /// <summary>The tools that copy what's selected as a node of their own (C20, 22 November 2026): on the bar after the
    /// others and in the palette, with no letter of their own (every letter of their names is taken), each with what it
    /// does. Pattern in a line has Shift+I, a row of the key table as the tools' letters are.</summary>
    public static readonly IReadOnlyList<(SketchTool Tool, string Label, string Tip)> CopyingTools =
    [
        (SketchTool.PatternLine, "Pattern in a line", "Copy what's selected in a line, the count kept as a value: click where the first copy goes"),
        (SketchTool.PatternCircle, "Pattern round a circle", "Copy what's selected round a point, all the way round, the count kept as a value: click the point"),
        (SketchTool.Offset, "Offset", "The chain selected, moved out to one side and held there by its distance: click the side, as far out as it is to go"),
    ];

    // ----- A tool's own choices, in the bar's second row: a polygon's sides and which way round its circle; the axis to
    // mirror about; a pattern's count; an offset's distance and corners.

    private NumericUpDown? _sides, _copies, _distance;
    private ToggleButton? _round, _roundCorners;
    private StackPanel? _polygonOptions, _mirrorOptions, _patternOptions, _offsetOptions;

    private Control ToolOptions()
    {
        _sides = new NumericUpDown
        {
            Name = "SketchSides", Minimum = SketchCommands.FewestSides, Maximum = SketchCommands.MostSides, Increment = 1, FormatString = "0", Value = 6,
            FontSize = Tokens.TextSmall, MinWidth = 0, Width = 96, VerticalAlignment = VerticalAlignment.Center,
        };
        Avalonia.Automation.AutomationProperties.SetName(_sides, "Sides");
        ToolTip.SetTip(_sides, "How many sides the polygon has: type a number, or press + or −, before clicking its centre");
        _sides.ValueChanged += (_, e) =>
        {
            if (e.NewValue is { } n && _store.State.Sketching is { } m && (int)n != m.Sides)
            {
                _store.Dispatch(st => SketchCommands.Sides(st, (int)n));
            }
        };
        _round = Toggle("SketchCircumscribed", "Round the circle", "Sides touching the construction circle, sized across the flats (as a nut is); off, corners on it, sized across the corners");
        _round.Click += (_, _) => _store.Dispatch(st => SketchCommands.Circumscribe(st, _round.IsChecked == true));
        var sidesLabel = Ui.Text("Sides", Tokens.TextSmall, Tokens.Muted);
        sidesLabel.VerticalAlignment = VerticalAlignment.Center;
        _polygonOptions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, Margin = new Avalonia.Thickness(Tokens.SpaceS, 0, 0, 0), IsVisible = false, Children = { sidesLabel, _sides, _round } };
        var xAxis = Ui.Button("About the X axis", () => _store.Dispatch(st => SketchCommands.MirrorAboutAxis(st, horizontal: true)));
        xAxis.Name = "SketchMirrorX";
        var yAxis = Ui.Button("About the Y axis", () => _store.Dispatch(st => SketchCommands.MirrorAboutAxis(st, horizontal: false)));
        yAxis.Name = "SketchMirrorY";
        _mirrorOptions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, Margin = new Avalonia.Thickness(Tokens.SpaceS, 0, 0, 0), IsVisible = false, Children = { xAxis, yAxis } };

        // A pattern's count, typed or stepped before its click, kept from one pattern to the next.
        _copies = new NumericUpDown
        {
            Name = "SketchCount", Minimum = 1, Maximum = Core.Sketching.SketchDerived.Most, Increment = 1, FormatString = "0", Value = 3,
            FontSize = Tokens.TextSmall, MinWidth = 0, Width = 96, VerticalAlignment = VerticalAlignment.Center,
        };
        Avalonia.Automation.AutomationProperties.SetName(_copies, "Count");
        ToolTip.SetTip(_copies, "How many in all, what's copied included: type a number, or press + or −, before clicking");
        _copies.ValueChanged += (_, e) =>
        {
            if (e.NewValue is { } n && _store.State.Sketching is { } m && (int)n != m.Count)
            {
                _store.Dispatch(st => SketchCommands.Count(st, (int)n));
            }
        };
        var countLabel = Ui.Text("Count", Tokens.TextSmall, Tokens.Muted);
        countLabel.VerticalAlignment = VerticalAlignment.Center;
        _patternOptions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, Margin = new Avalonia.Thickness(Tokens.SpaceS, 0, 0, 0), IsVisible = false, Children = { countLabel, _copies } };

        // An offset's distance (empty: how far the click is) and whether the corners it opens are rounded.
        _distance = new NumericUpDown
        {
            Name = "SketchOffsetDistance", Minimum = 0, Increment = 0.5m, FormatString = "0.###", Value = null,
            FontSize = Tokens.TextSmall, MinWidth = 0, Width = 110, VerticalAlignment = VerticalAlignment.Center,
        };
        Avalonia.Automation.AutomationProperties.SetName(_distance, "Distance");
        ToolTip.SetTip(_distance, "How far the offset is, in millimetres; left empty, it is as far as the click");
        _distance.ValueChanged += (_, e) => _store.Dispatch(st => SketchCommands.OffsetDistance(st, e.NewValue is { } d ? (double)d : null));
        _roundCorners = Toggle("SketchOffsetRound", "Round corners", "Round the corners the offset opens, about each corner; off, they are sharp, the sides carried on until they meet");
        _roundCorners.Click += (_, _) => _store.Dispatch(st => SketchCommands.RoundCorners(st, _roundCorners.IsChecked == true));
        var distanceLabel = Ui.Text("Distance", Tokens.TextSmall, Tokens.Muted);
        distanceLabel.VerticalAlignment = VerticalAlignment.Center;
        _offsetOptions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, Margin = new Avalonia.Thickness(Tokens.SpaceS, 0, 0, 0), IsVisible = false, Children = { distanceLabel, _distance, _roundCorners } };
        return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _polygonOptions, _mirrorOptions, _patternOptions, _offsetOptions } };
    }

    private void ShowToolOptions(SketchMode mode)
    {
        if (_polygonOptions is null || _mirrorOptions is null || _sides is null || _round is null)
        {
            return;
        }

        _polygonOptions.IsVisible = mode.Tool == SketchTool.Polygon;
        _mirrorOptions.IsVisible = mode.Tool == SketchTool.Mirror;
        if (_sides.Value != mode.Sides)
        {
            _sides.Value = mode.Sides;
        }

        if (_patternOptions is not null && _copies is not null && _offsetOptions is not null && _roundCorners is not null)
        {
            _patternOptions.IsVisible = mode.Tool is SketchTool.PatternLine or SketchTool.PatternCircle;
            _offsetOptions.IsVisible = mode.Tool == SketchTool.Offset;
            if (_copies.Value != mode.Count)
            {
                _copies.Value = mode.Count;
            }

            _roundCorners.IsChecked = mode.RoundCorners;
        }

        _round.IsChecked = mode.Circumscribed;
    }

    // The text a key types, if it types any: not a control character.
    // One more (+) or one fewer (−): the key a US keyboard calls = and -, the keypad's, or whatever key types + or - on the
    // maker's layout (a French keyboard's - is its 6 key, its + Shift with =; a German's + has a key of its own), so the
    // step is where the maker sees it (Keys 5's layouts).
    private static int? Step(KeyEventArgs e) =>
        e.KeySymbol is "+" || e.Key is Key.OemPlus or Key.Add ? 1
        : e.KeySymbol is "-" or "−" || e.Key is Key.OemMinus or Key.Subtract ? -1
        : null;

    private static string? Printable(string? symbol) =>
        symbol is { Length: > 0 } s && s.All(c => !char.IsControl(c)) ? s : null;

    /// <summary>The box a dimension is typed over in, at its value as drawn, or a size beside the pointer, or none: the
    /// text box's text, caret and selection as they stand.</summary>
    private void ShowEntry()
    {
        FollowEntry();
        var s = _store.State;
        var caret = _entry is { } box && _entryFor is not null ? box.CaretIndex : (int?)null;
        var selection = _entry is { } b && _entryFor is not null && b.SelectionStart != b.SelectionEnd ? (b.SelectionStart, b.SelectionEnd) : ((int, int)?)null;
        if (s.Sketching is { Size: { } size } sizing && SketchCommands.SizeField(sizing) is not null &&
            (_pointer ?? (sizing.Clicks.Count > 0 ? World(sizing.Clicks[^1].At) : World(0, 0))) is var pointer)
        {
            // A size typed while drawing: beside the pointer (or the last click, with the pointer out of the view), clear
            // of the shape it draws.
            Session.Entry = new EntryBox(pointer, size.Text, false)
            {
                Label = SketchCommands.SizeLabel(sizing), Suffix = SketchCommands.SizeUnit(s, sizing), Problem = LengthsSaid(size.Problem),
                Warning = size.Problem is null ? LengthsSaid(SketchCommands.SizeWarning(s, sizing, _surroundings.Bed ? Math.Max(_surroundings.Printer.Width, _surroundings.Printer.Depth) : null)) : null,
                Offset = new System.Numerics.Vector2(18, 22), Caret = caret, Selection = selection,
            };
            return;
        }

        if (s.Sketching is not { Editing: { } edit } m ||
            _sketchNoteSources.FirstOrDefault(n => n.Dimension == edit.Dimension) is not { } note)
        {
            if (s.Sketching is null && ShowHandleEntry())
            {
                return; // a handle's value being typed (ModelView.Handles)
            }

            Session.Entry = null;
            return;
        }

        // All of it selected as the text box has it, or (with no box following it: a scene drawn for the guide) as the
        // state has it.
        var whole = _entryFor is not null ? IsAll(selection, edit.Text) : edit.Whole && edit.Text.Length > 0;
        Session.Entry = new EntryBox(World(note.At), edit.Text, whole)
        {
            Suffix = SketchCommands.EditUnit(s, edit.Text),
            Problem = LengthsSaid(edit.Problem),
            Label = SketchCommands.EditLabel(s, m),
            Caret = caret,
            Selection = whole ? null : selection,
        };
    }

    private static bool IsAll((int From, int To)? selection, string text) =>
        selection is var (a, b) && Math.Min(a, b) == 0 && Math.Max(a, b) == text.Length && text.Length > 0;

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
        // A model edge (F11b): long dashes over a weight between free and held, so it reads as the model's, not
        // the maker's line, and never as construction's finer, shorter dashes.
        SketchMark.ModelEdge => (2.5f, 14),
        // A spline's control polygon: fine and finely dashed, as no line of the sketch is, so it reads as a guide to its points.
        SketchMark.ControlPolygon => (1, 2.5f),
        _ => (2, 0),
    };

    /// <summary>The sketch's strokes as the viewer's marks, each kind at its weight and dash; a curve's dashes run on from
    /// one of its short segments to the next.</summary>
    private IEnumerable<Mark> Styled(IEnumerable<SketchStroke> strokes, Func<SketchMark, System.Numerics.Vector3> colour)
    {
        SketchStroke? last = null;
        var along = 0f;
        foreach (var stroke in strokes)
        {
            along = last is { } l && l.Kind == stroke.Kind && System.Numerics.Vector3.Distance(l.To, stroke.From) < 1e-6f
                ? along + System.Numerics.Vector3.Distance(l.From, l.To)
                : 0;
            var (width, dash) = Style(stroke.Kind);
            yield return new Mark(World(stroke.From), World(stroke.To), colour(stroke.Kind)) { Width = width, Dash = dash, Along = along };
            last = stroke;
        }
    }

    // What the legend shows: the problem marks' lines, then sketch mode's, then a loft's joins'.
    private IReadOnlyList<LegendLine> _problemLegend = [], _sketchLegend = [], _joinLegend = [];

    private void ShowLegend() => Session.Legend = [.. _problemLegend, .. _sketchLegend, .. _joinLegend];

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
        (SketchMark.ModelEdge, "Model edge: an edge of the model, held where the model puts it"),
        (SketchMark.Conflict, "In conflict, or where the solve stopped"),
        (SketchMark.Warning, "Worth a look: redundant, or flipped"),
        (SketchMark.Selected, "Selected"),
        (SketchMark.ControlPolygon, "A spline's control points, which steer it, joined"),
        (SketchMark.Dimension, "A dimension's lines, with its value"),
        (SketchMark.Preview, "What the next click makes"),
    ];
}
