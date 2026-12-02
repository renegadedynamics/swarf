namespace Kerf.Swarf.Viewer;

/// <summary>What a drag does to the view, or to the picks.</summary>
public enum DragAction
{
    /// <summary>Nothing: no row of the preset has these buttons and keys.</summary>
    None,

    /// <summary>Turns the view about the point under the pointer where the button went down.</summary>
    Orbit,

    /// <summary>Slides the view, the point under the pointer following it.</summary>
    Pan,

    /// <summary>Zooms towards the point where the drag started: dragged up, in.</summary>
    Zoom,

    /// <summary>Rolls the view about the line of sight, as a dial turned by the pointer about the view's middle.</summary>
    Roll,

    /// <summary>Draws a box that picks: left to right what is wholly inside, right to left what it crosses.</summary>
    Box,
}

/// <summary>What a left drag is in the host's mode (<see cref="ViewerSession.LeftDragIs"/>): the preset's rows, a box
/// whatever they say, or the tool's.</summary>
public enum LeftDrag
{
    Preset,
    Box,
    Tool,
}

/// <summary>The buttons a drag is made with: one, or a chord of several held together (FreeCAD's middle with left).</summary>
[Flags]
public enum Buttons
{
    None = 0,
    Left = 1,
    Middle = 2,
    Right = 4,
}

/// <summary>One row of a navigation preset: a drag with these buttons, these keys held as it went down, does this.</summary>
/// <param name="Buttons">The button, or the chord.</param>
/// <param name="Keys">Shift, Ctrl (Cmd on a Mac) and Alt, exactly as held.</param>
/// <param name="Action">What the drag does.</param>
public sealed record DragRow(Buttons Buttons, Modifiers Keys, DragAction Action);

/// <summary>
/// A way of moving round the view with the mouse, named for the program whose mouse it follows (C15's keys and
/// navigation, D3 and D5: <b>Navigation as in…</b>). It is rows of (buttons, keys held) to an action, decided when the drag
/// starts and held until the buttons are let go. The left button boxes in every preset (or orbits, where the maker
/// chooses <see cref="NavigationSettings.LeftOrbits"/>); a click of any button that doesn't move past the click's slop is a
/// click, never a drag, so a still right click opens the menu whatever the preset does with a right drag.
/// </summary>
/// <param name="Key">How the preferences keep it.</param>
/// <param name="Program">The program, or programs, whose mouse it follows: "Swarf's own" for Swarf's.</param>
/// <param name="Rows">What each drag does, the left button's apart (they are every preset's, by <see cref="LeftRows"/>).</param>
/// <param name="WheelForwardZoomsIn">Which way the wheel zooms, rolled away from the maker: in, but for SOLIDWORKS's.</param>
public sealed record Navigation(string Key, string Program, IReadOnlyList<DragRow> Rows, bool WheelForwardZoomsIn = true)
{
    private static DragRow R(Buttons buttons, Modifiers keys, DragAction action) => new(buttons, keys, action);

    private const Modifiers No = Modifiers.None, Shift = Modifiers.Shift, Ctrl = Modifiers.Control, Alt = Modifiers.Alt;

    /// <summary>Swarf's own, the default (D5; the common core's mouse table): Onshape's. A right drag orbits, a middle drag
    /// pans, and so do Shift and Ctrl with a right drag, for a mouse with no middle button.</summary>
    public static Navigation Swarf { get; } = new("swarf", "Swarf's own",
    [
        R(Buttons.Right, No, DragAction.Orbit),
        R(Buttons.Middle, No, DragAction.Pan),
        R(Buttons.Right, Shift, DragAction.Pan),
        R(Buttons.Right, Ctrl, DragAction.Pan),
    ]);

    /// <summary>The presets before 1.0 (D3), Swarf's own first. "As in Onshape" has the same rows as Swarf's own, kept by its
    /// own name as a maker looks for their program's (point 11 of the keys batch).</summary>
    public static IReadOnlyList<Navigation> All { get; } =
    [
        Swarf,
        new("fusion", "Fusion",
        [
            R(Buttons.Middle, Shift, DragAction.Orbit),
            R(Buttons.Middle, No, DragAction.Pan),
            R(Buttons.Middle, Ctrl | Shift, DragAction.Zoom),
        ]),
        new("onshape", "Onshape, Tinkercad and Shapr3D",
        [
            R(Buttons.Right, No, DragAction.Orbit),
            R(Buttons.Middle, No, DragAction.Pan),
            R(Buttons.Right, Shift, DragAction.Pan),
            R(Buttons.Right, Ctrl, DragAction.Pan),
        ]),
        new("solidworks", "SOLIDWORKS",
        [
            R(Buttons.Middle, No, DragAction.Orbit),
            R(Buttons.Middle, Ctrl, DragAction.Pan),
            R(Buttons.Middle, Shift, DragAction.Zoom),
            R(Buttons.Middle, Alt, DragAction.Roll),
        ], WheelForwardZoomsIn: false),
        new("blender", "Blender, Creo, NX and SketchUp",
        [
            R(Buttons.Middle, No, DragAction.Orbit),
            R(Buttons.Middle, Shift, DragAction.Pan),
            R(Buttons.Middle, Ctrl, DragAction.Zoom),
        ]),
        new("plasticity", "Plasticity",
        [
            R(Buttons.Middle, No, DragAction.Orbit),
            R(Buttons.Right, No, DragAction.Pan),
        ]),
        new("freecad", "FreeCAD (CAD navigation)",
        [
            R(Buttons.Middle, No, DragAction.Pan),
            R(Buttons.Middle | Buttons.Left, No, DragAction.Orbit),
            R(Buttons.Middle | Buttons.Right, No, DragAction.Orbit),
        ]),
    ];

    /// <summary>The preset kept under <paramref name="key"/>, or null for one this Swarf doesn't have.</summary>
    public static Navigation? Find(string? key) => All.FirstOrDefault(n => n.Key == key);

    /// <summary>What the keys page calls it: "Swarf's own", or "As in Fusion".</summary>
    public string Name => Key == "swarf" ? Program : $"As in {Program}";

    /// <summary>The left button's rows, every preset's: a plain left drag boxes (or orbits, with
    /// <paramref name="leftOrbits"/>); with Shift (adding to the picks) or Ctrl (toggling them) it always boxes.</summary>
    public static IReadOnlyList<DragRow> LeftRows(bool leftOrbits) =>
    [
        R(Buttons.Left, No, leftOrbits ? DragAction.Orbit : DragAction.Box),
        R(Buttons.Left, Shift, DragAction.Box),
        R(Buttons.Left, Ctrl, DragAction.Box),
    ];

    /// <summary>
    /// What a drag with <paramref name="buttons"/> does, with <paramref name="keys"/> held as it went down: the row of
    /// exactly those buttons and keys (Shift, Ctrl and Alt; the Mac's menu flag aside), else the buttons' row with no keys
    /// (so Alt with a right drag still orbits in Swarf's own), else nothing.
    /// </summary>
    public DragAction Drag(Buttons buttons, Modifiers keys, bool leftOrbits = false)
    {
        keys &= Shift | Ctrl | Alt;
        if (buttons == Buttons.Left)
        {
            // One rule for the left button: with Shift or Ctrl among the keys, a box (Shift adds, Ctrl toggles, Ctrl
            // winning); otherwise (none, or Alt alone), the plain left drag's row.
            return keys.HasFlag(Shift) || keys.HasFlag(Ctrl) ? DragAction.Box : leftOrbits ? DragAction.Orbit : DragAction.Box;
        }

        var rows = Rows;
        return (rows.FirstOrDefault(r => r.Buttons == buttons && r.Keys == keys) ?? rows.FirstOrDefault(r => r.Buttons == buttons && r.Keys == No))?.Action
               ?? DragAction.None;
    }

    /// <summary>The one line the keys page shows under the choice, made from the rows so it can never say other than what
    /// they do; on a Mac (<paramref name="mac"/>) the keys named as a Mac's are, Cmd for Ctrl and Option for Alt, as the
    /// key labels are (a Mac's physical Ctrl with a left drag is the right button's).</summary>
    public string Description(bool leftOrbits = false, bool mac = false)
    {
        var said = new List<string>();
        // The left drag with Shift or Ctrl is named only where it differs from the plain left drag.
        foreach (var group in LeftRows(leftOrbits).Where(r => r.Keys == No || leftOrbits).Concat(Rows).GroupBy(r => r.Action))
        {
            var ways = group.Select(r => Words(r.Buttons, r.Keys, mac)).ToList();
            said.Add($"{Join(ways)} {Verb(group.Key, mac)}");
        }

        var wheel = WheelForwardZoomsIn ? "the wheel rolled forward zooms in" : "the wheel rolled forward zooms out";
        return $"{Capital(string.Join("; ", said))}; {wheel}. A still right click opens the menu.";
    }

    private static string Verb(DragAction action, bool mac) => action switch
    {
        DragAction.Orbit => "orbits",
        DragAction.Pan => "pans",
        DragAction.Zoom => "zooms (up zooms in)",
        DragAction.Roll => "rolls",
        DragAction.Box => mac ? "draws a box to pick (Shift adds, Cmd toggles)" : "draws a box to pick (Shift adds, Ctrl toggles)",
        _ => "does nothing",
    };

    /// <summary>A row's buttons and keys as the keys page and the guide write them ("Ctrl+Shift+middle drag", "middle and
    /// left held together"); Cmd and Option on a Mac.</summary>
    public static string Said(DragRow row, bool mac = false) => Words(row.Buttons, row.Keys, mac);

    private static string Words(Buttons buttons, Modifiers keys, bool mac)
    {
        var held = (keys.HasFlag(Ctrl) ? mac ? "Cmd+" : "Ctrl+" : "") + (keys.HasFlag(Alt) ? mac ? "Option+" : "Alt+" : "") + (keys.HasFlag(Shift) ? "Shift+" : "");
        var names = new List<string>();
        if (buttons.HasFlag(Buttons.Middle))
        {
            names.Add("middle");
        }

        if (buttons.HasFlag(Buttons.Left))
        {
            names.Add("left");
        }

        if (buttons.HasFlag(Buttons.Right))
        {
            names.Add("right");
        }

        return names.Count > 1 ? $"{held}{string.Join(" and ", names)} held together" : $"{held}{names[0]} drag";
    }

    private static string Join(IReadOnlyList<string> ways) =>
        ways.Count == 1 ? ways[0] : $"{string.Join(", ", ways.Take(ways.Count - 1))} or {ways[^1]}";

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}

/// <summary>How the view moves: the preset, and the maker's own adjustments over it (C15's three layers, D1). The maker's,
/// kept per machine; the default is Swarf's own preset, the wheel as the preset has it, zooming towards the pointer,
/// a mouse rather than a trackpad, and a left drag that boxes.</summary>
/// <param name="Preset">Which buttons orbit, pan, zoom and roll, and which way its wheel zooms.</param>
/// <param name="ReverseZoom">Whether the wheel zooms the other way from the preset's.</param>
/// <param name="ZoomToPointer">Whether the wheel zooms towards the point under the pointer, or towards the view's middle.</param>
/// <param name="Trackpad">Whether a scroll is a trackpad's two fingers: they orbit, with Shift they pan, and a pinch (or Ctrl
/// with the scroll, as Windows and the browsers send a pinch) zooms. Avalonia can't tell a trackpad's scroll from a wheel's,
/// so it is the maker's choice, never a guess; a mouse's wheel then orbits too.</param>
/// <param name="LeftOrbits">Whether a plain left drag orbits rather than boxing (Shift or Ctrl with it still box).</param>
public sealed record NavigationSettings(Navigation Preset, bool ReverseZoom = false, bool ZoomToPointer = true, bool Trackpad = false, bool LeftOrbits = false)
{
    /// <summary>Swarf's own preset, and nothing changed over it.</summary>
    public static NavigationSettings Default { get; } = new(Navigation.Swarf);

    /// <summary>Whether the wheel rolled forward zooms in: the preset's way, turned round where the maker reverses it.</summary>
    public bool ForwardZoomsIn => Preset.WheelForwardZoomsIn != ReverseZoom;

    /// <summary>What a drag with these buttons and keys does, by the preset and the left drag's option.</summary>
    public DragAction Drag(Buttons buttons, Modifiers keys) => Preset.Drag(buttons, keys, LeftOrbits);
}

/// <summary>What a box does to the picks (D5), the one rule for every head.</summary>
public static class BoxPicks
{
    /// <summary>The picks after a box caught <paramref name="box"/>, by the keys held as it began: none replaces them,
    /// Shift adds to them, Ctrl (Cmd on a Mac) toggles each thing caught. In order: the picks kept as they were, then what
    /// was added, in the order given.</summary>
    public static IReadOnlyList<T> Apply<T>(IEnumerable<T> picked, IEnumerable<T> box, Modifiers keys)
    {
        var caught = box.ToList();
        if (keys.HasFlag(Modifiers.Control))
        {
            var before = picked.ToList();
            var taken = caught.ToHashSet();
            var had = before.ToHashSet();
            return [.. before.Where(e => !taken.Contains(e)), .. caught.Where(e => !had.Contains(e)).Distinct()];
        }

        var kept = keys.HasFlag(Modifiers.Shift) ? picked.ToList() : [];
        var seen = kept.ToHashSet();
        return [.. kept, .. caught.Where(seen.Add)];
    }
}
