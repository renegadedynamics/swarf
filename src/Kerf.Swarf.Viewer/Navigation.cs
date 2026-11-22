namespace Kerf.Swarf.Viewer;

/// <summary>What a drag with a button does to the view.</summary>
public enum DragAction
{
    /// <summary>Nothing: the button isn't one the preset moves the view with.</summary>
    None,

    /// <summary>Turns the view about the point under the pointer where the button went down.</summary>
    Orbit,

    /// <summary>Slides the view, the point under the pointer following it.</summary>
    Pan,
}

/// <summary>
/// A way of moving round the view with the mouse a maker coming from another program will recognise (the roadmap's phase
/// 3, "navigation presets"; C15, proposed): which button, with which key held, orbits and which pans. Each is named for
/// what it does. In every preset a left drag still orbits and a Shift+left drag still draws a box, so nothing a maker does
/// with Swarf's own is taken away; and a click of any button that doesn't move past the click's slop is a click, never a
/// drag, so a right-click opens the menu whichever button the preset orbits with.
/// </summary>
/// <param name="Key">How the preferences keep it.</param>
/// <param name="Name">What it does, as the preferences page names it.</param>
/// <param name="Description">What each button does, in words, and which program has it so where that is a plain fact.</param>
/// <param name="Middle">What a middle drag does, without Shift and Ctrl.</param>
/// <param name="ShiftMiddle">With Shift held.</param>
/// <param name="CtrlMiddle">With Ctrl (Cmd on a Mac) held.</param>
/// <param name="Right">What a right drag does.</param>
public sealed record Navigation(string Key, string Name, string Description, DragAction Middle, DragAction ShiftMiddle, DragAction CtrlMiddle, DragAction Right)
{
    /// <summary>Swarf's own, and the default: today's bindings, unchanged.</summary>
    public static Navigation Swarf { get; } = new("swarf", "Left drag orbits; right or middle drag pans",
        "Swarf's own: drag with the left button to orbit, with the right or the middle to pan; the wheel zooms.",
        DragAction.Pan, DragAction.Pan, DragAction.Pan, DragAction.Pan);

    /// <summary>The presets, Swarf's own first.</summary>
    public static IReadOnlyList<Navigation> All { get; } =
    [
        Swarf,
        new("middle-orbits", "Middle drag orbits; Shift+middle drag pans",
            "Drag with the middle button to orbit, with Shift held to pan, as in Blender; a right drag pans too, and a left drag still orbits.",
            DragAction.Orbit, DragAction.Pan, DragAction.Pan, DragAction.Pan),
        new("middle-orbits-ctrl-pans", "Middle drag orbits; Ctrl+middle drag pans",
            "Drag with the middle button to orbit, with Ctrl held (Cmd on a Mac) to pan, as in SOLIDWORKS; a right drag pans too, and a left drag still orbits.",
            DragAction.Orbit, DragAction.Orbit, DragAction.Pan, DragAction.Pan),
        new("shift-middle-orbits", "Shift+middle drag orbits; middle drag pans",
            "Drag with the middle button to pan, with Shift held to orbit, as in Fusion; a right drag pans too, and a left drag still orbits.",
            DragAction.Pan, DragAction.Orbit, DragAction.Pan, DragAction.Pan),
        new("right-orbits", "Right drag orbits; middle drag pans",
            "Drag with the right button to orbit and with the middle to pan, as in Onshape; a right-click without dragging still opens the menu, and a left drag still orbits.",
            DragAction.Pan, DragAction.Pan, DragAction.Pan, DragAction.Orbit),
    ];

    /// <summary>The preset kept under <paramref name="key"/>, or null for one this Swarf doesn't have.</summary>
    public static Navigation? Find(string? key) => All.FirstOrDefault(n => n.Key == key);

    /// <summary>What a drag with <paramref name="button"/> does, with <paramref name="keys"/> held as it went down. A left
    /// drag orbits in every preset (Shift+left is a box, decided before this is asked).</summary>
    public DragAction Drag(PointerButton button, Modifiers keys) => button switch
    {
        PointerButton.Left => DragAction.Orbit,
        PointerButton.Right => Right,
        _ when keys.HasFlag(Modifiers.Shift) => ShiftMiddle,
        _ when keys.HasFlag(Modifiers.Control) => CtrlMiddle,
        _ => Middle,
    };
}

/// <summary>How the view moves: the preset, and the wheel's choices (C15, proposed). The maker's, kept per machine; the
/// default is today's: Swarf's own preset, the wheel zooming in as it turns away, towards the pointer, and a scroll
/// (a touchpad's two fingers, which Avalonia can't tell from a wheel's) zooming as the wheel does.</summary>
/// <param name="Preset">Which button orbits and which pans.</param>
/// <param name="ReverseZoom">Whether the wheel zooms the other way.</param>
/// <param name="ZoomToPointer">Whether the wheel zooms towards the point under the pointer, or towards the view's middle.</param>
/// <param name="ScrollPans">Whether a scroll pans the view rather than zooming it: for a touchpad, whose two fingers then
/// pan and whose pinch (or Ctrl with the scroll, as Windows and the browsers send a pinch) zooms. A mouse's wheel then
/// pans too, which is why it's a choice and not a guess.</param>
public sealed record NavigationSettings(Navigation Preset, bool ReverseZoom = false, bool ZoomToPointer = true, bool ScrollPans = false)
{
    /// <summary>Today's: Swarf's own preset, and the wheel as it always was.</summary>
    public static NavigationSettings Default { get; } = new(Navigation.Swarf);
}
