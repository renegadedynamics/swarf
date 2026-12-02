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
/// prints it. Picking with the keyboard and placing a sketch's points are known gaps, for a later design ("pick by keys").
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
        new("Pick a face, an edge or a vertex (a click; Shift to add)", [], Gap:
            "the keyboard can't pick yet: a selector typed in the inspector chooses edges and faces for an operation (\"pick by keys\" is a later design)"),
        new("Pick by a box (a left drag)", [], Gap: "the keyboard can't pick yet, so nor by a box: a later design, with picking", Drag: DragAction.Box),
        new("List what's under the pointer (a long press; Alt and the wheel)", ["view.list-under"],
            Gap: "L lists what's under the pointer, which the keyboard can't move: as picking, a later design"),
        new("Place a sketch's points (a click)", [], Gap:
            "a size can be typed (a figure, or Tab), but where a shape starts is a click: a later design, with picking"),
    ];
}
