using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Kerf.Swarf.Theme;

// Whose keys are whose (C15): the one rule, and its table of kinds. It handles no key itself, so the keys page's check
// of what the handlers act on passes over this file (tools/Kerf.Swarf.Docs/Keys.cs) by its mark, and prints its table
// instead; a handler added here would fail the guide's build. keys-page: sorts keys, handles none.

/// <summary>What a kind of control does with keys itself (<see cref="Ui.Kinds"/>): the window's keys it keeps from the
/// window's shortcuts (<see cref="Ui.Keeps(object?, KeyEventArgs)"/>), as well as the node's keys, which every control of
/// its own keeps.</summary>
[Flags]
public enum KeyUse
{
    /// <summary>None of the window's keys.</summary>
    None = 0,

    /// <summary>Enter and Space, which press it, tick it or open it.</summary>
    Press = 1,

    /// <summary>The arrows, Home, End, Page Up and Page Down, with Shift or without, which move in it or move it.</summary>
    Moving = 2,

    /// <summary>Esc, which closes or cancels it.</summary>
    Escape = 4,

    /// <summary>A letter or a figure, which finds a choice by its first letters.</summary>
    Finding = 8,

    /// <summary>Every key but the window's own chords, which edit nothing it holds (Ctrl+K, Ctrl+N, Ctrl+O, Ctrl+S, F1):
    /// a box being typed in, whose letters, arrows, Delete, Esc, Enter, undo and the rest are its, and under whose edit the
    /// selection mustn't change; and any kind of control the rule doesn't know, as it fails safe.</summary>
    Everything = 16,
}

/// <summary>A kind of control the focus can be on, and whose its keys are (<see cref="Ui.Kinds"/>).</summary>
/// <param name="Name">The kind, as the keys page names it.</param>
/// <param name="Keeps">What it keeps of the window's keys, in words, for the keys page.</param>
/// <param name="NodeKeys">Whether the node's keys (<see cref="Ui.IsNodeKey"/>) act on the node with the focus here: only
/// where the focus is about the node, nowhere, or on a plain push button, which holds nothing they could mean.</param>
/// <param name="Is">Whether a focused element is of this kind.</param>
/// <param name="Uses">The window's keys it keeps, for the element focused.</param>
/// <param name="Around">Whether it is a place holding controls of other kinds (a banner, the bodies list), whose own kind
/// says what each keeps there (<see cref="Ui.OwnKindOf"/>).</param>
public sealed record ControlKeys(string Name, string Keeps, bool NodeKeys, Func<object?, bool> Is, Func<object?, KeyUse> Uses, bool Around = false);

public static partial class Ui
{
    /// <summary>
    /// Marks a control whose keys are the selected node's: the graph, the view, a row of the problems list. Each is
    /// about the node, and holds nothing of its own that Delete or Ctrl+C could mean.
    /// </summary>
    public static readonly AttachedProperty<bool> AboutTheNodeProperty =
        AvaloniaProperty.RegisterAttached<InputElement, bool>("AboutTheNode", typeof(Ui));

    /// <summary>The window's keys a control about the node keeps for itself (<see cref="AboutTheNode{T}"/>): a row of the
    /// problems list moves and chooses with its own.</summary>
    public static readonly AttachedProperty<KeyUse> UsesProperty =
        AvaloniaProperty.RegisterAttached<InputElement, KeyUse>("Uses", typeof(Ui));

    /// <summary>Marks <paramref name="control"/> as about the node (<see cref="AboutTheNodeProperty"/>), keeping
    /// <paramref name="uses"/> of the window's keys for itself.</summary>
    public static T AboutTheNode<T>(this T control, KeyUse uses = KeyUse.None) where T : InputElement
    {
        control.SetValue(AboutTheNodeProperty, true);
        control.SetValue(UsesProperty, uses);
        return control;
    }

    /// <summary>
    /// Whose keys are whose, by kind of control, in the order the rule asks (the first that fits): what each kind keeps
    /// of the window's keys for itself, and whether the node's keys are the node's there. The one list:
    /// <see cref="Keeps(object?, KeyEventArgs)"/> reads it, and the guide's keys page prints it. A checkbox, a radio
    /// button and a toggle are buttons to Avalonia, so "is a Button" would hand them over; a plain push button is exactly
    /// a <see cref="Button"/>. A kind not here keeps every key but the window's chords: the rule fails safe.
    /// </summary>
    public static IReadOnlyList<ControlKeys> Kinds { get; } =
    [
        new("Nothing: you've clicked an empty part of the window", "nothing", true, f => f is null or TopLevel, _ => KeyUse.None),
        // Before every kind below, as a banner holds buttons, checkboxes and text of every kind: what its control keeps,
        // and the arrows, which move among its controls; never the node's keys, as a question about one node, or a fault,
        // is no place to act on the node selected (the review of the fix, 21 November 2026).
        new("Anything in a banner: a question, a fault, a message, what an edit changed", "what that control keeps, and the arrows, which move among the banner's controls; **Esc** answers a question Cancel or dismisses a message (see above)",
            false, InBanner, f => KindOf(f, banner: false).Uses(f) | KeyUse.Moving, Around: true),
        // The view's own controls in the sidebar, about what the view shows and not about the node: hiding a body is no
        // reason for Delete to act on the node selected.
        new("The view's own controls in the sidebar, and the keys page: the bodies list's eyes, a key being changed", "what that control keeps, and the arrows, which move among them",
            false, InViewOnly, f => KindOf(f, banner: false).Uses(f) | KeyUse.Moving, Around: true),
        new("The graph, the view, a row of the problems list, the list of faces, edges and vertices", "nothing in the graph and the view; in the problems list and the list of faces, edges and vertices, the arrows, **Enter**, **Space** and **Esc**",
            true, f => f is AvaloniaObject o && o.GetValue(AboutTheNodeProperty), f => ((AvaloniaObject)f!).GetValue(UsesProperty)),
        new("A box you type in: the inspector's boxes, the palette's search, the chat's box, a name, a dimension's value, a number box and its step buttons",
            "every key but **Ctrl+K**, **Ctrl+N**, **Ctrl+O**, **Ctrl+S**, **Ctrl+Shift+S** and **F1**", false,
            f => f is TextBox or NumericUpDown or AutoCompleteBox or ButtonSpinner or RepeatButton, _ => KeyUse.Everything),
        // A menu a right-click opened (C15, proposed): its own keys move, choose and close it, and the node's are left alone.
        new("An open menu", "the arrows, **Enter**, **Space**, **Esc**, and letters to find an entry", false,
            f => f is MenuItem or MenuBase, _ => KeyUse.Moving | KeyUse.Press | KeyUse.Escape | KeyUse.Finding),
        new("A choice's open list", "the arrows, **Enter**, **Space**, **Esc**, and letters to find a choice", false,
            f => f is ListBoxItem or ListBox or TreeViewItem or TreeView, _ => KeyUse.Moving | KeyUse.Press | KeyUse.Escape | KeyUse.Finding),
        new("A choice: a combo box", "the arrows, **Enter** and **Space** (which open it), letters to find a choice, and **Esc** while it's open", false,
            f => f is ComboBox, f => KeyUse.Moving | KeyUse.Press | (((ComboBox)f!).IsDropDownOpen ? KeyUse.Escape : KeyUse.None) |
                                     (((ComboBox)f!).IsTextSearchEnabled ? KeyUse.Finding : KeyUse.None)),
        new("A slider", "the arrows, **Home**, **End**, **Page Up** and **Page Down**", false, f => f is Slider, _ => KeyUse.Moving),
        new("A checkbox, a radio button, a toggle", "**Space** and **Enter**, which tick it", false, f => f is ToggleButton or ToggleSwitch, _ => KeyUse.Press),
        // A divider holds nothing the node's keys could mean, as a push button doesn't; it resizes with the arrows.
        new("A divider between panes, after dragging it", "the arrows, which move it", true, f => f is GridSplitter, _ => KeyUse.Moving),
        new("A button anywhere but a banner: the toolbar's, a panel's, the inspector's", "**Space** and **Enter**, which press it", true,
            // A fold (FoldButton) is a push button with an expand state for assistive technology: the same keys.
            f => f is Button b && (b.GetType() == typeof(Button) || b is FoldButton), _ => KeyUse.Press),
        new("Text you can select: an error, to copy into a report", "nothing more", false, f => f is SelectableTextBlock, _ => KeyUse.None),
    ];

    /// <summary>Marks a banner (a question, a fault, a message, what an edit changed): nothing in it gives the node its keys
    /// (<see cref="Kinds"/>), and the arrows move among its controls.</summary>
    public static readonly AttachedProperty<bool> BannerProperty = AvaloniaProperty.RegisterAttached<InputElement, bool>("Banner", typeof(Ui));

    /// <summary>Marks <paramref name="control"/> as a banner (<see cref="BannerProperty"/>), its arrows moving the focus
    /// among its controls.</summary>
    public static T Banner<T>(this T control) where T : InputElement
    {
        control.SetValue(BannerProperty, true);
        XYFocus.SetNavigationModes(control, XYFocusNavigationModes.Keyboard);
        return control;
    }

    /// <summary>Marks a place in the sidebar whose controls are about what the view shows, not about the node (the bodies
    /// list): nothing in it gives the node its keys (<see cref="Kinds"/>), and the arrows move among its controls.</summary>
    public static readonly AttachedProperty<bool> ViewOnlyProperty = AvaloniaProperty.RegisterAttached<InputElement, bool>("ViewOnly", typeof(Ui));

    /// <summary>Marks <paramref name="control"/> as about the view only (<see cref="ViewOnlyProperty"/>).</summary>
    public static T ViewOnly<T>(this T control) where T : InputElement
    {
        control.SetValue(ViewOnlyProperty, true);
        XYFocus.SetNavigationModes(control, XYFocusNavigationModes.Keyboard);
        return control;
    }

    /// <summary>Whether <paramref name="focused"/> is in a place about the view only (<see cref="ViewOnly{T}"/>).</summary>
    public static bool InViewOnly(object? focused) =>
        focused is Visual v && v.GetSelfAndVisualAncestors().Any(a => a.GetValue(ViewOnlyProperty));

    /// <summary>Whether <paramref name="focused"/> is in a banner (<see cref="Banner{T}"/>).</summary>
    public static bool InBanner(object? focused) =>
        focused is Visual v && v.GetSelfAndVisualAncestors().Any(a => a.GetValue(BannerProperty));

    /// <summary>The kind <paramref name="focused"/> is of itself, passing over the rows of places (a banner, the bodies
    /// list): what it keeps there.</summary>
    public static ControlKeys OwnKindOf(object? focused) => KindOf(focused, banner: false);

    // The kind, by the table, passing over the banner's row where that is what's asked for (what a control in a banner keeps).
    private static ControlKeys KindOf(object? focused, bool banner) =>
        Kinds.Where(k => banner || !k.Around).FirstOrDefault(k => k.Is(focused)) ?? Unknown;

    /// <summary>What the rule does with a kind it doesn't know: keeps every key but the window's chords. A test walks every
    /// view the app shows and fails on any control that can take the focus and comes to this (WhoseKeysUiTests), so it is
    /// a last resort no one should meet.</summary>
    public static ControlKeys Unknown { get; } = new("Anything else (a test keeps there from being any)", "every key but the window's chords", false, _ => true, _ => KeyUse.Everything);

    /// <summary>The kind of control <paramref name="focused"/> is (<see cref="Kinds"/>).</summary>
    public static ControlKeys KindOf(object? focused) => KindOf(focused, banner: true);

    /// <summary>
    /// The node's keys: those that act on the selected node or move which node is selected (in sketch mode, on what's
    /// selected in the sketch). Delete and Backspace; cut, copy, paste, duplicate, suppress, group, ungroup and select all; F2 and Enter, which name it (or keep
    /// a choice's rule, or open a dimension); and the arrows, with any keys held, which select, expand and move it. They
    /// act only where the focus is about the node, nowhere, or on a plain push button (<see cref="ControlKeys.NodeKeys"/>):
    /// on any control of its own they are that control's, used or not, so nothing is done to a node the maker isn't
    /// looking at.
    /// </summary>
    public static bool IsNodeKey(Key key, KeyModifiers modifiers) => key switch
    {
        Key.Delete or Key.Back or Key.F2 or Key.Enter or Key.Up or Key.Down or Key.Left or Key.Right => true,
        // Ctrl+A selects every node at the selection's level (several selected at once): a box's own select all wherever
        // the focus is on a control of its own.
        Key.C or Key.X or Key.V or Key.D or Key.E or Key.A => Command(modifiers) && !modifiers.HasFlag(KeyModifiers.Shift) && !modifiers.HasFlag(KeyModifiers.Alt),
        // Ctrl+G groups the selected nodes, and Ctrl+Shift+G lets a group's out (C15; settled by the owner, 24 November 2026).
        Key.G => Command(modifiers) && !modifiers.HasFlag(KeyModifiers.Alt),
        _ => false,
    };

    /// <summary>The window's own chords, which no control keeps, as they edit nothing it holds: the palette, new, open,
    /// save, save as, and the guide.</summary>
    public static bool IsWindowChord(Key key, KeyModifiers modifiers) =>
        key == Key.F1 || Command(modifiers) && !modifiers.HasFlag(KeyModifiers.Alt) && key is Key.K or Key.N or Key.O or Key.S;

    /// <summary>
    /// Whose key it is (C15): whether the focused control keeps a key for itself, so that the window's shortcuts leave it
    /// alone. A key is first the focused control's where it has a use for it (<see cref="Kinds"/>); a node's key
    /// (<see cref="IsNodeKey"/>) is also kept by any control of its own; every other key travels on to the window's
    /// shortcuts. The app's shortcuts are handled at the window, before the focused control sees a key (a text box's
    /// letters come as text, after the key, so a shortcut can't wait to see whether the control took it), so this is
    /// asked first, once, for every key.
    /// </summary>
    public static bool Keeps(object? focused, KeyEventArgs e) => Keeps(focused, e.Key, e.KeyModifiers);

    /// <inheritdoc cref="Keeps(object?, KeyEventArgs)"/>
    public static bool Keeps(object? focused, Key key, KeyModifiers modifiers)
    {
        var kind = KindOf(focused);
        var uses = kind.Uses(focused);
        if (uses.HasFlag(KeyUse.Everything))
        {
            return !IsWindowChord(key, modifiers);
        }

        return (uses & Use(key, modifiers)) != KeyUse.None || !kind.NodeKeys && IsNodeKey(key, modifiers);
    }

    // What use a key is to a control, as KeyUse says: Enter or Space, a key that moves, Esc, a letter or a figure. With
    // Ctrl, Cmd or Alt held, none: those are chords.
    private static KeyUse Use(Key key, KeyModifiers modifiers)
    {
        if (Command(modifiers) || modifiers.HasFlag(KeyModifiers.Alt))
        {
            return KeyUse.None;
        }

        return key switch
        {
            Key.Enter => KeyUse.Press,
            Key.Space => KeyUse.Press | KeyUse.Finding,
            Key.Up or Key.Down or Key.Left or Key.Right or Key.Home or Key.End or Key.PageUp or Key.PageDown => KeyUse.Moving,
            Key.Escape => KeyUse.Escape,
            >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or >= Key.NumPad0 and <= Key.NumPad9 => KeyUse.Finding,
            _ => KeyUse.None,
        };
    }

    // Ctrl, or Cmd on a Mac: either counts, as below.
    private static bool Command(KeyModifiers modifiers) => modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Meta);
}
