using Avalonia.Input;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The keyboard pointer in the app (pick by keys, piece B; C15, C26): K brings it out and puts it away; while it's out and
/// the 3D view itself has the focus, the plain arrows move it, Enter clicks at it (with Shift, Alt or Ctrl held, as the
/// mouse's click with them), and the list of what's under the pointer, while open, keeps its own keys (Up, Down, Home,
/// End, Enter), for the mouse's maker too. The status line says what the keys do and what's under it, and what a hover
/// moved by a key lands on is said once to assistive technology. What the keys do is the session's (piece A); this decides
/// which keys reach it.
/// </summary>
public sealed partial class ModelView
{
    // What was last said of the pointer, so a key that changes nothing says nothing again.
    private string? _pointerSaid;

    /// <summary>A hover moved by a key, a box by keys or a step through the list under the pointer, in words, once each
    /// change: said politely by the window's announcer (C26: a hover moved by a key is said; one moved by the mouse never).</summary>
    public event Action<string>? PointerSaid;

    /// <summary>What Enter would do now were the pointer not out ("keeps the choice", "repeats Fillet"), set by the window,
    /// which knows the last command; null where it would do nothing. The status line names it after "Esc, then Enter".</summary>
    public Func<string?>? EnterWithoutPointer { get; set; }

    /// <summary>Brings the keyboard pointer out (the view taking the focus, as its keys act only there), or puts it away.
    /// Refused, and said, while a mouse's press is under way.</summary>
    public void TogglePointer()
    {
        if (Session.KeyPointer)
        {
            Session.HideKeyPointer();
            _pointerSaid = null;
            return;
        }

        FocusView();
        if (!Session.ShowKeyPointer())
        {
            ShowNote("The keyboard pointer can't come out while a mouse button is held.");
            return;
        }

        SayPointer();
    }

    /// <summary>Why the pointer's own commands (a box, a jump) can't be done now, or null.</summary>
    public string? PointerUnavailable =>
        Session.KeyPointer ? null : $"Bring out the keyboard pointer first ({Keys.Of("view.pointer") ?? "Pick with the keyboard, in the palette"}).";

    /// <summary>Begins a box at the keyboard pointer, or says why it can't begin there.</summary>
    public void PointerBox()
    {
        FocusView();
        if (PointerUnavailable is { } why)
        {
            ShowNote(why);
        }
        else if (Session.KeyBoxing)
        {
            ShowNote("A box is being drawn already: Enter takes it, Esc drops it.");
        }
        else if (!Session.StartKeyBox())
        {
            ShowNote(_store.State.Sketching is { Tool: not SketchTool.Select }
                ? "A box can't be drawn with a drawing tool: choose Select (S) first, as a drag with the mouse would draw the shape."
                : "A box can't start here: a press here is the toolbar's, the view cube's, a handle's or the box being typed in. Move the pointer onto the model or empty space.");
        }
        else
        {
            SayPointer();
        }
    }

    /// <summary>Jumps the keyboard pointer to the next thing nearest it, or says there is nothing to jump to.</summary>
    public void PointerJump()
    {
        FocusView();
        if (PointerUnavailable is { } why)
        {
            ShowNote(why);
        }
        else if (Session.JumpToNext() is null)
        {
            ShowNote(Session.KeyBoxing ? "Take or drop the box first (Enter or Esc): a jump would move its corner."
                                       : "Nothing in the view to jump to that the selection filter allows.");
        }
        else
        {
            SayPointer();
        }
    }

    /// <summary>
    /// The keys the keyboard pointer and the list under it take, ahead of the key table (fixed, as D6 fixes them in a list):
    /// with the list open, Up and Down step it, Home and End go to its ends, Enter picks the entry stepped to; with the
    /// pointer out, the plain arrows move it (<paramref name="repeat"/> a held key's repeat, which speeds it up), and Enter
    /// clicks at it, with Shift, Alt and Ctrl (Cmd) as held with a click. Only with the 3D view itself focused, and never while
    /// a handle is taken (its arrows are its own). True where the key was taken.
    /// </summary>
    public bool PointerKey(KeyEventArgs e, bool viewFocused, bool repeat)
    {
        if (!viewFocused || HasActiveHandle)
        {
            return false;
        }

        var keys = e.KeyModifiers;
        if (Session.StackOpen)
        {
            var plain = keys == KeyModifiers.None;
            var taken = e.Key switch
            {
                Key.Up when plain => Session.StepStack(-1),
                Key.Down when plain => Session.StepStack(1),
                Key.Home when plain => Session.StackTo(0),
                Key.End when plain => Session.StackTo(int.MaxValue),
                Key.Enter => Session.ChooseStacked(Clicked(keys)),
                _ => false,
            };
            if (taken)
            {
                SayPointer();
            }

            return taken || e.Key is Key.Up or Key.Down or Key.Home or Key.End && plain;
        }

        if (!Session.KeyPointer)
        {
            return false;
        }

        if (keys == KeyModifiers.None && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            Session.MoveKeyPointer(e.Key switch { Key.Left => PointerWay.Left, Key.Right => PointerWay.Right, Key.Up => PointerWay.Up, _ => PointerWay.Down }, repeat);
            SayPointer();
            return true;
        }

        if (e.Key == Key.Enter)
        {
            var wasBoxing = Session.KeyBoxing;
            if (!Session.KeyClick(Clicked(keys)) && wasBoxing)
            {
                ShowNote("Move the pointer to make the box larger first: a box no bigger than a click takes nothing.");
            }

            SayPointer();
            return true;
        }

        return false;
    }

    // The keys held with Enter as the mouse's click would hold them: Shift adds, Alt infers nothing in a sketch, Ctrl (Cmd on
    // a Mac) toggles a box's catch.
    private static Modifiers Clicked(KeyModifiers keys) =>
        (keys.HasFlag(KeyModifiers.Shift) ? Modifiers.Shift : Modifiers.None) |
        (keys.HasFlag(KeyModifiers.Alt) ? Modifiers.Alt : Modifiers.None) |
        (keys.HasFlag(KeyModifiers.Control) || keys.HasFlag(KeyModifiers.Meta) ? Modifiers.Control : Modifiers.None);

    /// <summary>Esc's step for the pointer (C15's Esc, after the list under the pointer): a box by keys dropped, else the
    /// pointer put away. False where neither is out.</summary>
    public bool PointerStepBack()
    {
        if (Session.DropKeyBox())
        {
            SayPointer();
            return true;
        }

        if (Session.KeyPointer)
        {
            Session.HideKeyPointer();
            _pointerSaid = null;
            return true;
        }

        return false;
    }

    // What a key that moved the pointer, stepped the list or began a box landed on, said once: never the places a jump
    // passed over, as this is asked only once the key has done its work (NIT 3 of piece A's review).
    private void SayPointer()
    {
        var words = PointerWords();
        if (words is not null && words != _pointerSaid)
        {
            _pointerSaid = words;
            PointerSaid?.Invoke(words);
        }
    }

    // The pointer's state in a few words: the list's entry stepped to, a box's rule, or what's under the pointer.
    private string? PointerWords()
    {
        if (Session.StackOpen && Session.StackStepped is { } row && Session.Hover.Top is { } entry)
        {
            return $"{ElementWords(entry.Element)}, {row + 1} of {Math.Min(Session.Hover.Stack.Count, ViewerSession.MaxStack)} under the pointer";
        }

        if (!Session.KeyPointer)
        {
            return null;
        }

        if (Session.KeyBoxInside is { } inside)
        {
            return inside ? "Box from the keyboard pointer: what's wholly inside" : "Box from the keyboard pointer: what it crosses";
        }

        return Session.Hover.Top is { } h ? $"Pointer on {ElementWords(h.Element)}"
            : Session.CubeHover is not null ? "Pointer on the view cube"
            : "Pointer on nothing";
    }

    // An element in words, as the status line says it (piece C's list gives each its measured words).
    private static string ElementWords(ElementRef e) => $"{e.Kind.ToString().ToLowerInvariant()} {e.Index}";

    // The status line's words for the keyboard pointer while it's out (C15): what its keys do, what Enter would mean without
    // it (Esc, then Enter, reaches it), a box's rule; the arrows' turn waiting for Esc.
    private void PointerStatus(List<string> parts)
    {
        if (!Session.KeyPointer)
        {
            return;
        }

        if (Session.KeyBoxInside is { } inside)
        {
            parts.Add($"Box from the keyboard pointer: {(inside ? "what's wholly inside" : "what it crosses")}; Enter takes it (Shift+Enter adds, Ctrl+Enter toggles), Esc drops it");
            return;
        }

        var box = Keys.Of("view.pointer-box");
        var jump = Keys.Of("view.pointer-jump");
        var list = Keys.Of("view.list-under");
        var enter = EnterWithoutPointer?.Invoke() is { } means ? $"Enter clicks at the pointer; Esc, then Enter, {means}" : "Enter clicks at the pointer (Shift+Enter adds)";
        var extras = string.Join(", ", new[] { box is null ? null : $"{box} draws a box", jump is null ? null : $"{jump} jumps", list is null ? null : $"{list} lists what's under it" }.OfType<string>());
        parts.Insert(0, $"Keyboard pointer: the arrows move it (the view turns by them again once it's away), {enter}{(extras.Length > 0 ? $", {extras}" : "")}, Esc puts it away");
    }
}
