using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App;

// Names commands to say which key does what the mouse does, and handles no key. keys-page: sorts keys, handles none.

/// <summary>One thing the mouse does, and the commands that do it by keys (each a row of the key table), or why there is
/// no keyboard way yet (<paramref name="Gap"/>), said rather than left out. <paramref name="Drag"/> ties it to the drag
/// the navigation rows name, so a new kind of drag can't be added without saying its keys.</summary>
public sealed record MouseAction(string What, IReadOnlyList<string> Commands, string? Gap = null, DragAction? Drag = null, string? Way = null);

/// <summary>
/// Every mouse action and its way in by keys (C15's keys and navigation, Keys 5: every mouse action reachable by a key,
/// WCAG 2.1's success criterion 2.1.1). A test holds that every drag a preset can name is here, that every command named
/// is one Swarf has and has a key of Swarf's own on every head and platform, and that what has none says why. The guide
/// prints it. Picking, a box and the list under the pointer are the keyboard pointer's (pick by keys, piece B); placing a
/// sketch's points is the sketch pointer's and typed X and Y's (piece D), so no gap is left.
/// </summary>
public static class MouseByKeys
{
    public static IReadOnlyList<MouseAction> All { get; } =
    [
        new("Orbit (a drag; two fingers on a trackpad)", ["view.turn-left", "view.turn-right", "view.turn-up", "view.turn-down",
            "view.turn-left-90", "view.turn-right-90", "view.turn-up-90", "view.turn-down-90"], Drag: DragAction.Orbit),
        new("Pan (a drag; Shift and two fingers)", ["view.pan-left", "view.pan-right", "view.pan-up", "view.pan-down"], Drag: DragAction.Pan),
        new("Zoom (the wheel; a pinch; a drag)", ["view.zoom-in", "view.zoom-out"], Drag: DragAction.Zoom),
        new("Roll (a drag; a rotate gesture)", ["view.roll-left", "view.roll-right", "view.roll-left-90", "view.roll-right-90", "view.level"], Drag: DragAction.Roll),
        new("Fit everything (a double click of the middle button)", ["view.fit"]),
        new("Previous and next view (the mouse's back and forward buttons)", ["view.back", "view.forward"]),
        new("Open the menu (a still right click)", ["app.menu"]),
        new("Look square at a face (a double click on it)", ["view.face-on"], Way: "once the face is picked"),
        new("A standard view (a face of the view cube)", ["view.look-front", "view.look-back", "view.look-left", "view.look-right", "view.look-top",
            "view.look-bottom", "view.look-isometric"]),
        new("Level the view (the button under the cube)", ["view.level"]),
        new("Move a node (a drag in the graph)", ["node.move-up", "node.move-down", "node.move-in", "node.move-out"]),
        new("Draw in a sketch (a double click on its lines or its row)", ["sketch.draw"], Way: "Draw in the view, in the palette"),
        new("Change a size by its handle (a drag)", [], Way: "Change … in the view in the palette, then the arrows, or Tab to type it"),
        new("Pick a face, an edge or a vertex (a click; Shift to add)", ["view.pointer", "view.pointer-jump", "view.elements"],
            Way: "the keyboard pointer: the arrows move it (or a jump to the next thing nearest), Enter clicks where it is, Shift+Enter adds; " +
                 "or the list of faces, edges and vertices: Enter picks the one with the focus, Space adds it"),
        new("Pick by a box (a left drag)", ["view.pointer-box"], Drag: DragAction.Box,
            Way: "from the keyboard pointer: the arrows move its other corner, Enter takes it (Shift+Enter adds, Ctrl+Enter toggles)"),
        new("List what's under the pointer (a long press; Alt and the wheel)", ["view.list-under"],
            Way: "at the keyboard pointer; Up and Down step through it, Enter picks"),
        new("Place a sketch's points (a click)", ["view.pointer", "view.pointer-jump"],
            Way: "the keyboard pointer on the sketch's plane: the arrows move it over a grid whose step follows the zoom, J jumps to the sketch's points, " +
                 "Enter clicks there, snapping as a click does; or type a shape's first point (a figure or a minus starts its X, Tab goes to its Y) " +
                 "and Enter places it there, held by two dimensions from the origin, then its size (a line's length, Tab, its angle)"),
    ];
}
