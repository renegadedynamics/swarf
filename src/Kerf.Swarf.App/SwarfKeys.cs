namespace Kerf.Swarf.App;

// Swarf's own keys, as rows, and every command id a key can reach. Written as text ("Ctrl+D"), never as a key event's
// fields, and handling nothing: the keys page reads the rows themselves. keys-page: sorts keys, handles none.

/// <summary>
/// Swarf's own keys (C15's keys and navigation, D1): every key Swarf gives a command, one row each, in its context, with
/// why where the common core says: the common core's keys (C15, settled 1 December 2026), with the commands the key sets
/// need (the roadmap's keys step 2) and the core's moves of the keys Swarf had before. A key that has no command of its own elsewhere (Esc's
/// owners, Enter's, the graph's arrows, select all) names a window command (<see cref="MainView"/>'s), so every key is a
/// row; the keys a modal owner takes ahead of the table (a drag, a box being typed in, a handle taken) are listed there,
/// not here.
/// </summary>
public static class SwarfKeys
{
    private static KeyRow R(string chord, KeyContext context, string command, string? why = null, bool whereBackspaceDeletes = false, bool quiet = false,
        bool onlyWhereFree = false, bool standIn = false) =>
        new(KeyChord.Parse(chord) ?? throw new InvalidOperationException($"Swarf's own key “{chord}” for {command} can't be read."), context, command, KeySource.SwarfsOwn, why,
            whereBackspaceDeletes, quiet, onlyWhereFree, standIn);

    // The window's key switch let Shift or Alt (and with Ctrl, the other of them) be held with these, so a hand already on
    // one isn't refused: each such chord is a row of its own, quiet (not shown beside the command), so today's keys are
    // unchanged (a test holds every chord the old switch acted on to a row).
    private static IEnumerable<KeyRow> Held(string key, KeyContext context, string command, string why, bool whereBackspaceDeletes = false, string[]? held = null) =>
        (held ?? ["Shift+", "Alt+", "Alt+Shift+"]).Select(h => R(h + key, context, command, why, whereBackspaceDeletes, quiet: true));

    private const KeyContext Everywhere = KeyContext.Everywhere, View = KeyContext.View, Sketching = KeyContext.Sketching, Pointer = KeyContext.Pointer;

    /// <summary>Swarf's own rows, in the order each command's keys are shown.</summary>
    public static IReadOnlyList<KeyRow> Rows { get; } =
    [
        // Everywhere: the window's own, and the node's keys, which Ui.Keeps lets act only where the focus is about the node.
        R("Esc", Everywhere, "app.step-back", "Every program"),
        .. Held("Esc", Everywhere, "app.step-back", "Every program, a modifier held"),
        R("Enter", Everywhere, "app.enter", "Swarf's own: keeps a choice, opens a dimension, names the node"),
        R("Ctrl+K", Everywhere, "app.palette", "Swarf's own (vision.md)"),
        .. Held("K", Everywhere, "app.palette", "Swarf's own, a modifier held", held: ["Ctrl+Shift+", "Ctrl+Alt+", "Ctrl+Alt+Shift+"]),
        R("Space", Everywhere, "app.palette", "Swarf's own (vision.md)"),
        R("Menu", Everywhere, "app.menu", "Every platform"),
        R("Shift+F10", Everywhere, "app.menu", "Windows and Linux"),
        R("F1", Everywhere, "help.guide", "Every program"),
        .. Held("F1", Everywhere, "help.guide", "Every program, a modifier held",
                held: ["Shift+", "Alt+", "Alt+Shift+", "Ctrl+", "Ctrl+Shift+", "Ctrl+Alt+", "Ctrl+Alt+Shift+"]),
        R("Ctrl+N", Everywhere, "file.new", "Every program"),
        .. Held("N", Everywhere, "file.new", "Every program, a modifier held", held: ["Ctrl+Shift+", "Ctrl+Alt+", "Ctrl+Alt+Shift+"]),
        R("Ctrl+O", Everywhere, "file.open", "Every program"),
        .. Held("O", Everywhere, "file.open", "Every program, a modifier held", held: ["Ctrl+Shift+", "Ctrl+Alt+", "Ctrl+Alt+Shift+"]),
        R("Ctrl+S", Everywhere, "file.save", "Every program"),
        R("Ctrl+Alt+S", Everywhere, "file.save", "Every program, Alt held", quiet: true),
        R("Ctrl+Shift+S", Everywhere, "file.save-as", "Every program"),
        R("Ctrl+Alt+Shift+S", Everywhere, "file.save-as", "Every program, Alt held", quiet: true),
        R("Ctrl+Z", Everywhere, "edit.undo", "Every program"),
        R("Ctrl+Alt+Z", Everywhere, "edit.undo", "Every program, Alt held", quiet: true),
        R("Ctrl+Y", Everywhere, "edit.redo", "Windows and Linux"),
        R("Ctrl+Shift+Z", Everywhere, "edit.redo", "A Mac's"),
        .. Held("Y", Everywhere, "edit.redo", "Windows and Linux, a modifier held", held: ["Ctrl+Shift+", "Ctrl+Alt+", "Ctrl+Alt+Shift+"]),
        R("Ctrl+Alt+Shift+Z", Everywhere, "edit.redo", "A Mac's, Alt held", quiet: true),
        R("F8", Everywhere, "problems.next", "VS Code and Visual Studio"),
        R("Ctrl+'", Everywhere, "problems.next", "Xcode's, as F8 is a Mac's media key"),
        R("Shift+F8", Everywhere, "problems.previous", "VS Code and Visual Studio"),
        R("Ctrl+Shift+'", Everywhere, "problems.previous", "Xcode's, with Shift"),
        R("F2", Everywhere, "node.name", "Every file list"),
        R("Ctrl+A", Everywhere, "node.select-all", "Every program"),
        R("Delete", Everywhere, "node.delete", "Every program"),
        .. Held("Delete", Everywhere, "node.delete", "Every program, a modifier held"),
        R("Backspace", Everywhere, "node.delete", "A Mac's delete key", whereBackspaceDeletes: true),
        .. Held("Backspace", Everywhere, "node.delete", "A Mac's delete key, a modifier held", whereBackspaceDeletes: true),
        R("Ctrl+D", Everywhere, "node.duplicate", "Swarf's own"),
        R("Ctrl+E", Everywhere, "node.suppress-toggle", "Swarf's own: E for enable (owner, 24 November 2026)"),
        R("Ctrl+]", Everywhere, "pass.next", "Swarf's own: the next pass shown (C14)"),
        R("Ctrl+[", Everywhere, "pass.previous", "Swarf's own: the pass before shown (C14)"),
        R("Ctrl+G", Everywhere, "node.group", "Drawing programs (owner, 24 November 2026)"),
        R("Ctrl+Shift+G", Everywhere, "node.ungroup", "Drawing programs (owner, 24 November 2026)"),
        R("Ctrl+C", Everywhere, "node.copy", "Every program"),
        R("Ctrl+X", Everywhere, "node.cut", "Every program"),
        R("Ctrl+V", Everywhere, "node.paste", "Every program"),
        R("Up", Everywhere, "select.previous", "Every tree"),
        R("Down", Everywhere, "select.next", "Every tree"),
        R("Shift+Up", Everywhere, "select.extend-up", "Every list"),
        R("Shift+Down", Everywhere, "select.extend-down", "Every list"),
        R("Right", Everywhere, "node.expand", "Every tree"),
        R("Left", Everywhere, "node.collapse", "Every tree"),
        R("Alt+Up", Everywhere, "node.move-up", "Swarf's own (owner, 20 November 2026)"),
        R("Alt+Down", Everywhere, "node.move-down", "Swarf's own"),
        R("Alt+Right", Everywhere, "node.move-in", "Swarf's own"),
        R("Alt+Left", Everywhere, "node.move-out", "Swarf's own"),
        R("Alt+Shift+Up", Everywhere, "node.splice-up", "Swarf's own"),
        R("Alt+Shift+Down", Everywhere, "node.splice-down", "Swarf's own"),
        R("Alt+Shift+Right", Everywhere, "node.splice-in", "Swarf's own"),
        R("Alt+Shift+Left", Everywhere, "node.splice-out", "Swarf's own"),
        // Alt held too is let be, so a hand already on it isn't refused (the review of #186).
        R("Ctrl+Shift+Up", Everywhere, "node.move-alone-up", "Swarf's own (owner, 24 November 2026)"),
        R("Ctrl+Alt+Shift+Up", Everywhere, "node.move-alone-up", "Alt held too is let be", quiet: true),
        R("Ctrl+Shift+Down", Everywhere, "node.move-alone-down", "Swarf's own"),
        R("Ctrl+Alt+Shift+Down", Everywhere, "node.move-alone-down", "Alt held too is let be", quiet: true),
        R("Ctrl+Shift+Right", Everywhere, "node.move-alone-in", "Swarf's own"),
        R("Ctrl+Alt+Shift+Right", Everywhere, "node.move-alone-in", "Alt held too is let be", quiet: true),
        R("Ctrl+Shift+Left", Everywhere, "node.move-alone-out", "Swarf's own"),
        R("Ctrl+Alt+Shift+Left", Everywhere, "node.move-alone-out", "Alt held too is let be", quiet: true),

        // The view: with the model's focus (the view or the graph), sketch mode included.
        R("F", View, "view.fit", "SOLIDWORKS, Onshape; FreeCAD's V, F"),
        R("V", View, "view.peel", "Fusion's V shows or hides; Onshape's Y does too, and both are free, so Fusion's breaks the tie"),
        R("[", View, "view.back", "Swarf's own"),
        R("]", View, "view.forward", "Swarf's own"),
        R("5", View, "view.orthographic", "Blender, Plasticity (the keypad's 5)"),
        R(".", View, "view.isolate", "Plasticity; I goes to measuring (Onshape's Shift+I is Pattern in a line's)"),
        R("A", View, "view.show-all", "Swarf's own"),
        R("Q", View, "view.focus", "Swarf's own"),
        R("G", View, "view.model-behind", "Swarf's own"),
        R("T", View, "select.smooth-run", "Swarf's own: T for tangent, what most programs call such a run (proposed, 24 December 2026)"),
        // Shift+G in every mode (owner, 1 December 2026): a key of the view acts in sketch mode too, where no tool has it.
        R("Shift+G", View, "view.model-behind", "The owner's ruling (1 December 2026): Shift+G in every mode"),
        R("I", View, "measure.pin", "Fusion. Onshape's [ and Tinkercad's R each have one program too; Fusion's breaks the tie"),
        R("Shift+M", View, "measure.clear", "Swarf's own"),
        R("L", View, "view.list-under", "Swarf's own"),
        // The keyboard pointer (pick by keys, C15): K brings it out, in the view and in sketch mode; its own keys are a
        // context of their own, asked only while it's out, so the sweep refuses any of them another context active then has.
        R("K", View, "view.pointer", "Swarf's own: K for keyboard, beside the palette's Ctrl+K; none of the six programs picks by keys"),
        R("B", Pointer, "view.pointer-box", "Swarf's own: B for box"),
        R("J", Pointer, "view.pointer-jump", "Swarf's own: J for jump"),
        // The list of faces, edges and vertices (pick by keys, piece C): the pointer's K with Shift, a list beside it.
        R("Shift+K", View, "view.elements", "Swarf's own: the keyboard pointer's K with Shift, for the list of what it points at"),
        // The view's commands the key sets need (the roadmap's keys step 2; C15's common core, Views).
        R("Shift+1", View, "view.look-front", "Onshape, the one of the six whose view keys work in a browser"),
        R("Shift+2", View, "view.look-back", "Onshape"),
        R("Shift+3", View, "view.look-left", "Onshape"),
        R("Shift+4", View, "view.look-right", "Onshape"),
        R("Shift+5", View, "view.look-top", "Onshape"),
        R("Shift+6", View, "view.look-bottom", "Onshape"),
        R("Shift+7", View, "view.look-isometric", "Onshape"),
        R("Home", View, "view.look-isometric", "FreeCAD"),
        R("N", View, "view.face-on", "Onshape; SOLIDWORKS's Ctrl+8 is the desktop's only"),
        R("/", View, "view.fit-selection", "Plasticity's focus: no two of the six agree"),
        R("Shift+Z", View, "view.zoom-in", "SOLIDWORKS, Onshape"),
        R("Page Up", View, "view.zoom-in", "FreeCAD"),
        R("Z", View, "view.zoom-out", "SOLIDWORKS, Onshape"),
        R("Page Down", View, "view.zoom-out", "FreeCAD"),
        R("Shift+X", View, "view.section-toggle", "Onshape"),
        R("Left", View, "view.turn-left", "SOLIDWORKS, Onshape (D6: the graph keeps its arrows)"),
        R("Right", View, "view.turn-right", "SOLIDWORKS, Onshape"),
        R("Up", View, "view.turn-up", "SOLIDWORKS, Onshape"),
        R("Down", View, "view.turn-down", "SOLIDWORKS, Onshape"),
        R("Shift+Left", View, "view.turn-left-90", "SOLIDWORKS, Onshape; FreeCAD's Shift+Left"),
        R("Shift+Right", View, "view.turn-right-90", "SOLIDWORKS, Onshape; FreeCAD's Shift+Right"),
        R("Shift+Up", View, "view.turn-up-90", "SOLIDWORKS, Onshape"),
        R("Shift+Down", View, "view.turn-down-90", "SOLIDWORKS, Onshape"),
        // Ctrl+arrows on Windows and Linux only: macOS keeps them (D6).
        R("Ctrl+Left", View, "view.pan-left", "SOLIDWORKS (Windows and Linux: macOS keeps Ctrl+arrows)", onlyWhereFree: true),
        R("Ctrl+Right", View, "view.pan-right", "SOLIDWORKS (Windows and Linux)", onlyWhereFree: true),
        R("Ctrl+Up", View, "view.pan-up", "SOLIDWORKS (Windows and Linux)", onlyWhereFree: true),
        R("Ctrl+Down", View, "view.pan-down", "SOLIDWORKS (Windows and Linux)", onlyWhereFree: true),
        .. PanByCtrlShift,
        // The roll (the roll ruling in C15): Alt with the arrows, with the 3D view itself focused, ahead of the node's moves
        // on the same keys, which the graph keeps. In a browser on Windows and Linux, whose Back and Forward are Alt+Left
        // and Alt+Right, Ctrl+Alt+Left and Right stand in beside them.
        R("Alt+Left", View, "view.roll-left", "SOLIDWORKS"),
        R("Alt+Right", View, "view.roll-right", "SOLIDWORKS"),
        R("Ctrl+Alt+Left", View, "view.roll-left", "The roll ruling: where a browser's Back may take Alt+Left (not tried in a real browser)", standIn: true),
        R("Ctrl+Alt+Right", View, "view.roll-right", "The roll ruling: where a browser's Forward may take Alt+Right (not tried in a real browser)", standIn: true),
        R("Alt+Shift+Left", View, "view.roll-left-90", "The roll ruling"),
        R("Alt+Shift+Right", View, "view.roll-right-90", "The roll ruling"),
        R("Alt+Up", View, "view.level", "The roll ruling"),
        // The view owns Alt (and Alt+Shift) with every arrow while it has the focus (the review of keys 3, owner, 2
        // December 2026): those with nothing of its own say so, rather than moving the node from what looks like a view key.
        R("Alt+Down", View, "view.alt-arrows", "The roll ruling: the view owns Alt with the arrows"),
        R("Alt+Shift+Up", View, "view.alt-arrows", "The roll ruling: the view owns Alt with the arrows"),
        R("Alt+Shift+Down", View, "view.alt-arrows", "The roll ruling: the view owns Alt with the arrows"),
        R("Enter", View, "edit.repeat", "SOLIDWORKS (D7): with the 3D view itself focused and nothing pending"),
        R("S", View, "app.palette", "Fusion, SOLIDWORKS, Onshape: S opens their finder of commands"),
        R("Shift+S", View, Core.Operations.Flow.Sketch, "Onshape (owner, 24 November 2026)"),
        R("E", View, "op.extrude", "Fusion, Shapr3D (Inventor, Plasticity)"),
        R("Shift+E", View, "op.extrude", "Onshape (owner, 24 November 2026)"),
        R("Shift+W", View, "op.revolve", "Onshape (Shapr3D's V)"),
        R("Shift+F", View, "op.fillet", "Onshape (owner, 24 November 2026). Fusion's and Shapr3D's F is fit all's here"),
        R("H", View, "op.hole", "Fusion (Inventor)"),
        R("Shift+H", View, "op.hole", "Swarf's own (owner, 24 November 2026)"),
        R("M", View, "op.move", "Fusion, Shapr3D (SketchUp)"),
        R("Shift+V", View, "op.move", "Drawing programs' move tool (owner, 24 November 2026)"),
        R("Shift+I", View, "sketch.pattern-line", "Swarf's own (owner, 24 November 2026)"),

        // Sketching: sketch mode's tools, ahead of the view's letters while sketch mode is on.
        R("Delete", Sketching, "sketch.delete", "Every program"),
        .. Held("Delete", Sketching, "sketch.delete", "Every program, a modifier held"),
        R("Backspace", Sketching, "sketch.delete", "Drawing programs"),
        .. Held("Backspace", Sketching, "sketch.delete", "Drawing programs, a modifier held"),
        R("S", Sketching, "sketch.select", "Swarf's own"),
        R("L", Sketching, "sketch.line", "Fusion, Onshape, Shapr3D"),
        R("Shift+L", Sketching, "sketch.spline", "Swarf's own (owner, 24 November 2026)"),
        R("R", Sketching, "sketch.rectangle", "Fusion, Shapr3D"),
        R("Shift+R", Sketching, "sketch.centre-rectangle", "Swarf's own; Onshape's R"),
        R("C", Sketching, "sketch.circle", "Fusion, Onshape, Shapr3D"),
        R("Shift+C", Sketching, "sketch.ellipse", "Swarf's own (owner, 24 November 2026)"),
        R("A", Sketching, "sketch.arc", "Onshape, Shapr3D; FreeCAD's G, A"),
        // The three-point arc has no key: its Shift+A went to the tangent arc, the one of the two a weighted program binds.
        R("Shift+A", Sketching, "sketch.tangent-arc", "Onshape"),
        R("P", Sketching, "sketch.point", "Swarf's own"),
        R("G", Sketching, "sketch.polygon", "Shapr3D"),
        // The slot has no key: its O went to Offset, three of the six programs' key.
        R("O", Sketching, "sketch.offset", "Fusion, Onshape, Shapr3D"),
        R("U", Sketching, "sketch.rounded-rectangle", "Swarf's own"),
        R("Shift+F", Sketching, "sketch.fillet", "Onshape (E goes to Equal)"),
        R("M", Sketching, "sketch.mirror", "Tinkercad's M mirrors; I goes to measuring"),
        R("T", Sketching, "sketch.trim", "Fusion, Shapr3D; FreeCAD's G, T (NX, Plasticity too); Onshape's M"),
        R("X", Sketching, "sketch.extend", "Onshape"),
        R("N", Sketching, "sketch.model-edge", "Swarf's own: Fusion's P and Onshape's U are Point's and Rounded rectangle's here"),
        R("Q", Sketching, "sketch.construction", "Onshape (Fusion's X is Extend's here, as Onshape has it)"),
        R("D", Sketching, "sketch.dimension", "Fusion, Onshape, FreeCAD (Inventor, NX too)"),
        R("H", Sketching, Relation("horizontal"), "Onshape, FreeCAD"),
        R("V", Sketching, Relation("vertical"), "Onshape, FreeCAD"),
        R("E", Sketching, Relation("equal"), "Onshape, FreeCAD"),
        R("Shift+T", Sketching, Relation("tangent"), "Shapr3D and Blender's CAD Sketcher put constraints on Shift with a letter; Onshape's and FreeCAD's T is Trim's here"),
        R("Shift+P", Sketching, Relation("parallel"), "FreeCAD's P with Shift, as P is Point"),
        R("Shift+N", Sketching, Relation("perpendicular"), "FreeCAD's N with Shift, as N is Model edge"),
        R("Shift+O", Sketching, Relation("concentric"), "Onshape"),
    ];

    /// <summary>
    /// Ctrl+Shift+arrows (Cmd+Shift on a Mac) pan the view, with the 3D view itself focused, on every head and platform:
    /// the pan by keys a Mac had none of (Keys 5). They are D6's keys of a list given in the view, so they act only with
    /// the 3D view focused, and the graph keeps them for moving the node alone, as Alt with the arrows is shared (one rule
    /// with the roll ruling's). It reconciles two rulings: the owner's of 24 November 2026, Ctrl+Shift+arrows move the node
    /// alone, which the graph keeps; and C15's common core (settled 1 December 2026), whose pan row and Onshape table give
    /// Ctrl+Shift+arrows to the pan. *Proposed* (the directing session's ruling, for the owner): kept here, in one place,
    /// so it is cheap to take out.
    /// </summary>
    private static IEnumerable<KeyRow> PanByCtrlShift =>
    [
        R("Ctrl+Shift+Left", View, "view.pan-left", "Onshape (the common core's pan row): with the 3D view focused; the graph keeps it for moving the node alone"),
        R("Ctrl+Shift+Right", View, "view.pan-right", "Onshape: with the 3D view focused"),
        R("Ctrl+Shift+Up", View, "view.pan-up", "Onshape: with the 3D view focused"),
        R("Ctrl+Shift+Down", View, "view.pan-down", "Onshape: with the 3D view focused"),
    ];

    /// <summary>What a command's keys are shown with that is the mouse's, not a key's.</summary>
    public static IReadOnlyDictionary<string, string> Mouse { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["view.list-under"] = "Alt+wheel",
    };

    /// <summary>What the mouse does for a command, said as another way in where a head refuses its key (D6), and not
    /// shown beside its keys, as the mouse's way may be the preset's.</summary>
    public static IReadOnlyDictionary<string, string> MouseWays { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["view.fit"] = "a double click of the middle button",
        ["view.back"] = "the mouse's back button",
        ["view.forward"] = "the mouse's forward button",
        ["view.pan-left"] = "dragging to pan",
        ["view.pan-right"] = "dragging to pan",
        ["view.pan-up"] = "dragging to pan",
        ["view.pan-down"] = "dragging to pan",
    };

    /// <summary>
    /// Every command a key can reach that isn't an operation (an operation is reached by its own id, `op.fillet`): its
    /// stable id, kept against a key in place of its words, so a title can be reworded without losing a key (D1). Each is
    /// <c>area.verb</c> in lower-case words joined by hyphens. A test holds this list to what the palette and the window's
    /// commands offer, both ways.
    /// </summary>
    public static IReadOnlyList<string> Commands { get; } =
    [
        "app.step-back", "app.enter", "app.palette", "app.menu",
        "help.guide", "help.welcome", "help.about", "help.report",
        "file.new", "file.open", "file.save", "file.save-as", "file.import", "file.lengths-mm", "file.lengths-inches",
        "edit.undo", "edit.redo", "edit.accept-assistant", "edit.ask-again",
        "node.name", "node.select-all", "node.delete", "node.duplicate", "node.suppress", "node.unsuppress", "node.suppress-toggle", "node.group", "node.ungroup", "node.remember-all", "pass.next", "pass.previous", "pass.last",
        "node.copy", "node.cut", "node.paste", "node.expand", "node.collapse",
        "node.move-up", "node.move-down", "node.move-in", "node.move-out", "node.splice-up", "node.splice-down", "node.splice-in", "node.splice-out",
        "node.move-alone-up", "node.move-alone-down", "node.move-alone-in", "node.move-alone-out",
        "select.previous", "select.next", "select.extend-up", "select.extend-down", "select.similar", "select.smooth-run",
        "function.new", "function.back",
        "picture.import", "picture.scale", "picture.show-hide", "drawing.make-editable",
        "export.csharp", "export.stl", "export.3mf", "export.gltf", "export.step", "export.brep", "export.proof", "export.svg", "export.dxf", "export.csv", "export.tolerance-fine", "export.tolerance-coarse", "export.size",
        "slicer.open", "slicer.use-system",
        "print.checks", "print.check-fit", "print.as-drawn", "print.turn-exports",
        "example.bracket", "example.sketched-link", "example.constrained-link", "example.hole-plate", "example.spacer",
        "example.gridfinity-bin", "example.hinged-box", "example.insert-mount", "example.lidded-box",
        "starter.rectangle", "starter.circle", "starter.polygon", "starter.slot", "starter.rounded-rectangle", "starter.trapezoid",
        "check.model", "problems.toggle", "problems.next", "problems.previous", "problems.show",
        "view.fit", "view.expand-all", "view.collapse-all", "view.section-x", "view.section-y", "view.section-z", "view.section-box", "view.section-box-picks",
        "view.section-none", "view.grid", "view.origin", "view.bed", "view.bed-centred", "view.bed-corner", "view.bed-own", "view.back", "view.forward",
        "view.orthographic", "view.hidden-edges", "view.peel", "view.isolate", "view.show-all", "view.model-behind", "view.ghost-look", "view.ghost-keep-colours", "view.focus", "view.list-under", "view.pointer", "view.pointer-box", "view.pointer-jump", "view.elements",
        "view.theme-light", "view.theme-dark", "view.theme-system", "view.explanations", "view.compact-inspector",
        "view.look-front", "view.look-back", "view.look-left", "view.look-right", "view.look-top", "view.look-bottom", "view.look-isometric",
        "view.face-on", "view.fit-selection", "view.zoom-in", "view.zoom-out", "view.section-toggle", "view.choose", "view.hide-picked",
        "view.turn-left", "view.turn-right", "view.turn-up", "view.turn-down", "view.turn-left-90", "view.turn-right-90", "view.turn-up-90", "view.turn-down-90",
        "view.turn-left-5", "view.turn-right-5", "view.turn-up-5", "view.turn-down-5", "view.pan-left", "view.pan-right", "view.pan-up", "view.pan-down",
        "view.roll-left", "view.roll-right", "view.roll-left-90", "view.roll-right-90", "view.level", "view.alt-arrows",
        "edit.repeat",
        "measure.pin", "measure.clear",
        "place.on", "place.flush", "place.axes",
        "keys.page",
        "sketch.draw", "sketch.delete", "sketch.edit-dimension", "sketch.mirror-x", "sketch.mirror-y", "sketch.polygon-circumscribed",
        "sketch.select", "sketch.line", "sketch.spline", "sketch.rectangle", "sketch.centre-rectangle", "sketch.circle", "sketch.ellipse", "sketch.arc",
        "sketch.three-point-arc", "sketch.tangent-arc", "sketch.point", "sketch.polygon", "sketch.slot", "sketch.rounded-rectangle", "sketch.fillet",
        "sketch.mirror", "sketch.trim", "sketch.extend", "sketch.model-edge", "sketch.pattern-line", "sketch.pattern-circle", "sketch.offset",
        "sketch.construction", "sketch.dimension", "sketch.name",
        .. State.SketchCommands.Relations.Select(r => Relation(r.Id)),
        "chat.open", "chat.showcase",
        "linux.add-to-menu", "linux.remove-from-menu",
    ];

    /// <summary>The ids of the commands only some heads offer, and why a headless window has none of them: the test that
    /// holds <see cref="Commands"/> to what is offered can't reach these, and checks they are offered nowhere else.</summary>
    public static IReadOnlyDictionary<string, string> HeadOnly { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["slicer.open"] = "the desktop, with a slicer found",
        ["slicer.use-system"] = "the desktop, with a slicer found",
        ["linux.add-to-menu"] = "the desktop on Linux",
        ["linux.remove-from-menu"] = "the desktop on Linux",
    };

    /// <summary>A sketch constraint's or dimension's command id, from the solver's own name for it.</summary>
    public static string Relation(string relation) => $"sketch.relation-{relation}";

    /// <summary>A sketch tool's command id ("sketch.centre-rectangle").</summary>
    public static string Tool(State.SketchTool tool) => "sketch." + string.Concat(tool.ToString().Select((c, i) => char.IsUpper(c) ? (i > 0 ? "-" : "") + char.ToLowerInvariant(c) : c.ToString()));
}
