using System.Text;
using System.Text.RegularExpressions;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.Docs;

/// <summary>
/// The guide's page of every key (reference/shortcuts), grouped by where each works. The window's keys are one table
/// (KeyTable, Swarf's own in SwarfKeys); the keys a modal owner takes (a box being typed in, a handle, the palette's own
/// list, the problems list) are cases in their handlers. So the page is written here by hand, taking each palette
/// command's keys and title from the palette itself, and three checks keep it in step, failing the guide's build: every
/// palette command with a key is on the page; every row of Swarf's own table is; and every key a handler under src/ acts
/// on is on the page, in the section for where it works. A key added to the code and not here stops the build, saying
/// which.
/// </summary>
public static class Keys
{
    /// <summary>A row: the keys (" or " between alternatives), the Mac's where they differ from the usual
    /// translation (Ctrl to Cmd, Alt to Option), and what they do. A row from the palette names its command's title.</summary>
    private sealed record Row(string? Keys, string What, string? Palette = null, string? Mac = null);

    private sealed record Section(string Heading, string Intro, Row[] Rows, string? After = null);

    private static Row P(string title, string? what = null, string? keys = null, string? mac = null) => new(keys, what ?? title, title, mac);

    private static Row H(string keys, string what, string? mac = null) => new(keys, what, null, mac);

    private static readonly Section[] Sections =
    [
        new("Anywhere in the window",
            "These work wherever the focus is, unless what you've clicked has a use for the key itself (see " +
            "[whose key it is](#whose-key-it-is)): while you're typing in a box, only **Ctrl+K**, **F1**, **Ctrl+N**, " +
            "**Ctrl+O** and **Ctrl+S** still act.",
            [
                H("Ctrl+K or Space", "Open the palette, to add a node or run any command. **Space** does so only where what you've clicked has no use for it: on a button, a checkbox, a choice or a box, it presses, ticks, opens or types."),
                P("Open the guide", "Open this guide: the selected node's operation page, if a node is selected."),
                P("New graph", "Start a new graph. In a browser **Ctrl+N** is the browser's own new window, which no page is let have, so there New is the palette's."),
                P("Open…"), P("Save"), P("Save as…"),
                P("Undo"),
                P("Redo", keys: "Ctrl+Y or Ctrl+Shift+Z", mac: "Cmd+Shift+Z or Cmd+Y"),
                P("Next problem", "Select the next problem's node and frame its places on the model."),
                P("Previous problem", "Select the previous problem's node."),
                H("Tab", "Move to the next control. The first **Tab** after a question appears in the banner goes to its answers; after that, **Tab** goes on as ever, the answers among the stops."),
                H("Menu or Shift+F10", "Open the menu of what you're on, as a right-click does: the selected node's in the graph, the picks' (or the view's own) in the view, a problem's in the problems list, a body's in the bodies list. A box you're typing in keeps **Shift+F10** for itself."),
            ],
            "On a Mac's keyboard **F8** is a media key unless **fn** is held, so **Cmd+'** does the same. Ctrl works in " +
            "place of Cmd on a Mac too."),
        new("Adding a node",
            "The operations added most have keys of their own, with the view or the graph focused: the letter most CAD programs " +
            "give them (**E** Extrude, **H** Hole, **M** Move), and **Shift** with a letter (**V** for Move, the move tool's key in " +
            "drawing programs; **Shift+W** for Revolve, as Onshape has it). A box you're typing in keeps them. With one flat face " +
            "picked, **Shift+S** draws the sketch on it and **H** or **Shift+H** puts a hole where you clicked it (Sketch here and " +
            "Hole here). **Enter** in the view does the last of these again (Repeat).",
            [
                P("Sketch", "Add a sketch, and draw in it: on the flat face picked, if one is."),
                P("Extrude", "Add an Extrude."),
                P("Fillet", "Add a Fillet, and choose its edges in the view."),
                P("Hole", "Add a Hole: with a flat face picked, where you clicked it, snapped to a centre near the click."),
                P("Move", "Add a Move."),
                P("Revolve", "Add a Revolve."),
            ]),
        new("In the graph",
            "The selected node is the one these act on; with several selected, see [several nodes at once](#several-nodes-at-once).",
            [
                H("Up or Down", "Select the node above or below."),
                H("Shift+Up or Shift+Down", "Select the node above or below as well, from where the selection began: several nodes side by side in one block."),
                H("Ctrl+click", "Add a node to those selected, or take it out of them. Nodes selected together are side by side in one block (or all at the top): a node in another block starts a new selection, of it alone, and that is said.", mac: "Cmd+click"),
                H("Shift+click", "Select every node from the one clicked first to this one, in its block."),
                H("Ctrl+A", "Select every node beside the selected one: every node in its block, or every top node. A box you're typing in keeps it for its own text.", mac: "Cmd+A"),
                H("Esc", "With several selected, and nothing picked in the view: keep only the one the view shows."),
                P("Expand the node", "Expand the selected node, showing its blocks."),
                P("Collapse the node", "Collapse the selected node, or, if it's collapsed, select the node holding it."),
                P("Name the node", "Name the selected node, in its row. **Enter** keeps the name, **Esc** puts it back. Double-clicking the name does the same. **Enter** on a button you've clicked presses it instead. (Double-clicking the rest of a sketch's row draws in the sketch.)", keys: "F2 or Enter"),
                // A Mac's delete key is Backspace to the app (MainView.BackspaceDeletesNode), and fn+delete is Delete.
                P("Delete the node", "Delete the selected node. If others use it, Swarf asks first, saying what becomes of them.", mac: "Delete or fn+Delete"),
                P("Duplicate the node", "A copy directly below, which nothing uses yet."),
                P("Suppress the node", "Switch the selected node off without deleting it: the model is worked out without it, every value kept. The same key switches a suppressed node back on."),
                P("Unsuppress the node", "Switch the selected suppressed node back on."),
                P("Suppress or switch back on", "The key's own command: suppress the selected node, or switch it back on if it's suppressed. Moving its key moves both entries above."),
                P("Copy the node"), P("Cut the node"), P("Paste", "Paste a copy after the selected node."),
                P("Group these", "Put the selected nodes, side by side, in a new group in their place. What used them reaches them in it, so the model doesn't change."),
                P("Ungroup", "Let the selected group's nodes out into its place, and take the group away."),
                P("Move the node up", "Move the node up, with the whole run it is in, taking what they use along. No input changes."),
                P("Move the node down", "Move the node down, with the whole run it is in, pushing what uses them along. No input changes."),
                P("Move the node into the block above"), P("Move the node out of its block"),
                P("Splice the node up", "Splice the node up on its own: out of its run and chain and into the one above. Asked first."),
                P("Splice the node down", "Splice the node down on its own: out of its run and chain and into the one below. Asked first."),
                P("Splice the node into the block above"), P("Splice the node out of its block"),
                P("Move the node alone up", "Move the node up without its run, as it is: nothing is re-linked, so its run may be left split. No input changes."),
                P("Move the node alone down", "Move the node down without its run, as it is, pushing what uses it along. No input changes."),
                P("Move the node alone into the block above"), P("Move the node alone out of its block"),
                H("Shift", "While dragging a node: take it alone out of its run and splice it, rather than move the whole run. It can be pressed or let go mid-drag."),
                H("Ctrl", "While dragging a node, with **Shift**: take it alone out of its run as it is, nothing re-linked, rather than splice it or move the whole run.", mac: "Cmd"),
                H("Esc", "While dragging a node: cancel the drag, as letting go on the Cancel strip at the left does."),
            ],
            "### Several nodes at once\n\n" +
            "With several nodes selected, the one last clicked is the one the view shows and the inspector edits (its row is " +
            "outlined); **Delete**, **Ctrl+E**, **Ctrl+D**, **Ctrl+C**, **Ctrl+X**, **Ctrl+G** and the move keys act on them all, each in " +
            "one step that one undo takes back; a paste, or a node added, goes below the last of them. **F2**, **Enter**, " +
            "**Right** and **Left** act on the one the view shows; **Up** and **Down** select one node again. The move keys " +
            "move them only while they're side by side (each with its run, or with **Ctrl+Shift** as they are); dragging any " +
            "of them moves them all, gathering them first where they aren't. A splice takes one node: select it alone.\n\n" +
            "A Mac's **Delete** key is the one other keyboards call **Backspace**: on a Mac it deletes the node, as " +
            "**fn+Delete** does. On Windows and Linux **Backspace** doesn't delete a node, as in their own apps. In the " +
            "problems list they delete the selected node, as here, and in the view too.\n\n" +
            "The keys that act on the selected node or move the selection (the arrows, **F2** and **Enter**, Delete, " +
            "Backspace, cut, copy, paste, duplicate, group and ungroup) act on the node only while you're in the graph, the view or the " +
            "problems list, or have just clicked a button. If you've clicked into something that holds a value of its own " +
            "(a box you type in, text you can select, such as an error, a checkbox, a choice, a slider), they are its " +
            "keys, wherever it is, and the node is left alone: a slider moves with the arrows, and ticking a checkbox and " +
            "pressing Delete doesn't delete the node. Click the graph to give it the keys back. **Enter** and **Space** " +
            "press a button you've just clicked, so there they don't name the node or open the palette."),
        new("In the view",
            "Keys for the view act on what's under the pointer, or on the view as a whole. The arrows (with **Alt** too), **Enter**, **Home**, " +
            "**Page Up** and **Page Down** act here only with the 3D view itself focused (click it): in the graph the arrows select, " +
            "**Alt** with them moves the node, and **Enter** names the node, as before. Swarf is Z up, so the front is the side facing −Y: **Front** looks along +Y, " +
            "X to the right and Z up, as the view cube's FRONT; **Top** looks down with Y up the screen. A program that is Y up " +
            "(SOLIDWORKS) has its front facing +Z instead.",
            [
                P("Fit the model in the view"),
                P("Fit the selection in the view", "Look at what's picked, or with nothing picked the selected nodes' shapes."),
                P("Front view", "Look at the model from the front (along +Y)."), P("Back view", "From the back (along −Y)."),
                P("Left view", "From the left (along +X)."), P("Right view", "From the right (along −X)."),
                P("Top view", "From above (down Z, Y up the screen)."), P("Bottom view", "From below (up Z, −Y up the screen)."),
                P("Isometric view", "From the corner where X is ahead, Y behind and Z above, as the view starts."),
                P("Look square at the picked face", "Look straight at the one face picked, upright; again, turned a quarter at a time, and after three quarters from the other side."),
                P("Zoom in", "Towards the middle of the view, a wheel's step."), P("Zoom out", "Away, a wheel's step."),
                P("Orbit the view left by 15°", "Turn the model as a drag to the left would, about Z."), P("Orbit the view right by 15°"),
                P("Orbit the view up by 15°", "Turn the model as a drag upwards would, stopping at straight up or down."), P("Orbit the view down by 15°"),
                P("Orbit the view left by 90°", "A quarter turn: from the front, the left side."), P("Orbit the view right by 90°"),
                P("Orbit the view up by 90°"), P("Orbit the view down by 90°"),
                P("Roll the view left by 15°", "Turn the view about your line of sight, the model anticlockwise as you see it. In a browser on Windows or Linux, whose Back is **Alt+Left**, **Ctrl+Alt+Left** too (not tried in a real browser)."),
                P("Roll the view right by 15°", "The model clockwise. In a browser on Windows or Linux, **Ctrl+Alt+Right** too."),
                P("Roll the view left by 90°"), P("Roll the view right by 90°"),
                P("Level the view", "Take the roll away and nothing else; the button under the view cube while the view is rolled does the same."),
                P("Pan the view left", "Slide the model, as a drag with the button that pans. **Ctrl+Shift** with the arrows pans only with the 3D view itself focused: in the graph they move the node alone. macOS keeps **Ctrl** with the arrows, so on a Mac the pan is **Cmd+Shift** with them.", mac: "Cmd+Shift+Left"),
                P("Pan the view right", mac: "Cmd+Shift+Right"), P("Pan the view up", mac: "Cmd+Shift+Up"), P("Pan the view down", mac: "Cmd+Shift+Down"),
                P("Section, on or off", "With no section, one across the model's middle, square to the axis nearest the way the view looks, the near half cut away; with one, none."),
                H("S", "Open the palette, as **Ctrl+K** does: Fusion's, SOLIDWORKS's and Onshape's key for their finder of commands."),
                P("Repeat the last command", "Start the last command that made or edited something again (a Fillet, an Extrude, Hole here), on what's selected and picked now. Not while something is pending (a question, choosing, a shape being drawn)."),
                P("Previous view", "Back to the view before the last orbit, pan, zoom or fit."),
                P("Next view", "Forward again."),
                P("Orthographic or perspective"),
                P("Peel the face under the cursor", "Peel away the face under the pointer, to see behind it (it was **H**, which is now Hole)."),
                P("Isolate the picked faces", "Show only the picked faces (it was **I**, which now pins a measurement)."),
                P("Show all faces and shapes", "Show the faces peeled away, the bodies hidden, and every shape round a focused one."),
                P("The rest of the model: Ghosted or Hidden", "Ghost or hide the rest of the model behind a step in the middle of it."),
                P("Show the pass before", "Inside a loop, or on it: show the loop's pass before the one shown, with its results, selections and warnings."),
                P("Show the pass after", "Inside a loop, or on it: show the loop's next pass, as if it were the last."),
                P("Focus on the selected shape", "Focus on the shape under the pointer (or the selected one) among several; again to show them all."),
                P("The whole smooth run", "Take the picked edges on to every edge that carries on smoothly from them, as round a slot's rim, up to a corner or a fork."),
                P("List everything under the cursor", "List everything under the pointer, to pick one that's hidden; the wheel with Alt steps through it."),
                P("Pin the measurement", "Pin what the picks measure, or with nothing picked the shape's size, so it stays while you pick other things (up to five). It was **M**, which now adds a Move."),
                P("Clear the pinned measurements", "Unpin every measurement."),
                H("Esc", "Close that list; then let go of the picks; then stop focusing on a shape."),
            ],
            // The mouse as Swarf's own preset's rows say, so the page can't fall behind them (it said a left drag orbited
            // for a while after keys step 3 made it box).
            "With the mouse, Swarf's own way: " + Kerf.Swarf.Viewer.Navigation.Swarf.Description() + " **Keys and navigation…** in the palette " +
            "chooses another, as in a program you know ([the presets](/swarf/reference/navigation/)), or a plain left drag that orbits. With a " +
            "trackpad (a setting there; on a Mac the first run asks) two fingers orbit, with **Shift** they pan, and a pinch zooms. Click a face " +
            "or an edge to pick it, **Shift**+click to add or remove one; a long press lists everything under the pointer. Double-click a " +
            "surface to look straight at it; double-click a sketch's lines to draw in it, what you double-clicked selected. A double click of " +
            "the middle button fits everything, and a mouse's back and forward buttons do what **[** and **]** do. Every mouse action has a way " +
            "in by keys: [the mouse by keys](/swarf/reference/navigation/#every-mouse-action-by-keys). " +
            "[Moving round the view](/swarf/start/the-window/#moving-round-the-view) says more."),
        new("A handle in the view",
            "Once you've clicked or dragged one of the selected step's handles in the view (an Extrude's arrow, a Fillet's, a " +
            "Rotate's ring), or chosen **Change … in the view** in the palette, until you let it go.",
            [
                H("Up or Right", "Change it by one snap step more (1 mm, or less as you zoom in; Shift for ten steps): one change, undone as any. On one of the triad's squares, Right and Left change its first figure and Up and Down its second."),
                H("Down or Left", "One snap step less (Shift for ten)."),
                H("Tab", "Type its value in a box at the handle: a figure, a unit, a name or a sum, as in the inspector. Typing a figure does the same. On one of the triad's squares, Tab or Shift+Tab in the box goes between its two figures, keeping what's typed; Enter keeps both, as one change."),
                H("Enter", "In that box: keep what's typed."),
                H("Esc", "In that box: leave it as it was. While dragging a handle: let go of it, the model as it was, before anything else. Otherwise: let the handle go, so the arrows are the graph's again."),
            ],
            "Drag a handle to change its value, the model following as you go; it snaps to round figures (hold **Alt** for " +
            "none), and letting go is one change. [Dragging a size in the view](/swarf/start/the-window/#dragging-a-size-in-the-view) says more."),
        new("The keyboard pointer",
            "A crosshair in the view that the arrows move, to pick, box and list with the keyboard alone (every mouse action has a key). " +
            "Its keys act while it's out and the view itself has the focus; elsewhere the arrows are the graph's or a list's, as ever. " +
            "**K** brings it out where the mouse is (else at what's picked, else in the middle) and puts it away.",
            [
                P("Pick with the keyboard: bring out the keyboard pointer", "Bring the keyboard pointer out, or put it away."),
                H("Left or Right", "Move the pointer a step (8 pixels, so finer as you zoom in); held, it speeds up. In sketch mode it moves over a grid on the sketch's plane instead, to the next line that way, a round step in the document's unit (1, 2 or 5 of a power of ten) that follows the zoom, so it stands at exact points. While it's out the plain arrows are its, so the view turns by them again once it's away; with **Shift**, **Alt**, **Ctrl** or **Ctrl+Shift** they still turn, roll and pan the view."),
                H("Up or Down", "Move the pointer up or down a step. With the list of what's under the pointer open: the entry above or below, round from the last to the first."),
                H("Enter", "Click where the pointer is, as the mouse's click there: it picks, chooses, presses the toolbar beside the picks or turns the view cube; in a sketch it places a point at the grid's exact point, snapping and joining as a click does. **Shift+Enter** clicks with Shift (adds or takes away), **Alt+Enter** with Alt (in a sketch, nothing inferred). With a box drawn: take it (**Shift+Enter** adds, **Ctrl+Enter** toggles). With the list open: pick the entry stepped to. While the pointer is out, **Esc** then **Enter** does what Enter does without it (keeps a choice, finishes a spline, opens a dimension, repeats, names the node)."),
                P("Box from the keyboard pointer", "Start a box with its first corner at the pointer; the arrows move the other. Left to right, it takes what's wholly inside; right to left, what it crosses, as a dragged box does."),
                P("Jump the keyboard pointer to the next thing nearest", "Jump to the next face, edge or vertex outward from where the pointer was, of what can be seen and the selection filter allows. In sketch mode: to the sketch's next point (an end, a centre, a point, the origin), where **Enter** joins it."),
                H("Home or End", "With the list of what's under the pointer open (**L**): its first or last entry."),
                H("Esc", "Drop a box being drawn, then close the list under the pointer, then put the pointer away; the picks stay."),
            ],
            "What's under the pointer is named on the status line, and a screen reader hears it each time a key moves it (never as " +
            "the mouse passes). As in Onshape, the box is **W**, as Onshape's **B** makes two lines parallel in a sketch."),
        new("The list of faces, edges and vertices",
            "**Shift+K** opens it under the view, with the focus in it: every face, edge and vertex of what the view shows, in measured " +
            "words, faces first. It is how a screen reader reaches the model's elements: a list, each row named, placed and selected.",
            [
                P("List the faces, edges and vertices", "Open the list, or close it."),
                H("Up or Down", "The row above or below: the view lights what it stands for."),
                H("Home or End", "The first or last row."),
                H("PageUp or PageDown", "Ten rows up or down."),
                H("Right", "Open a row: a heading's elements, a face's edges, an edge's faces and ends, a vertex's edges. Open already: into it."),
                H("Left", "Fold a row, or go to the heading it's under."),
                H("Enter", "Pick the element alone, as a click on it does; on a heading, open or fold it."),
                H("Space", "Add the element to the picks, or take it away, as Shift+click does."),
                H("Esc", "Close the list, the focus back on the view."),
            ],
            "The box above the list finds by kind (face, edge, vertex), by the kind of surface or curve (flat, round, line, circle) or by " +
            "number; **Down** goes from it into the list."),
        new("Choosing edges or faces",
            "While the view chooses the edges or faces for a node (a Fillet, a Chamfer, a Shell or a Draft just added, or " +
            "**Choose in the view** in the inspector), with the bar above the view saying what to click.",
            [
                H("Enter", "Keep the rule the picks make, shown in the bar, and see the node's result. **Done** does the same; so does selecting another node."),
                H("Esc", "Put the edges or faces back as they were when choosing began; what you typed in the node's other boxes stays. If it was a slip, redo brings back the rule last shown (undo does, if you had set those boxes while picking). **Cancel** does the same. With the list of what's under the pointer open, Esc closes that list first."),
            ],
            "Each click on the solid picks an edge or a face, and a click on one picked takes it away: no **Shift** needed. " +
            "The rule the picks make is found with each click. Only edges, or only faces, light up under the pointer. " +
            "**I** (pinning a measurement) leaves choosing, keeping the rule shown. See " +
            "[picking and selectors](/swarf/concepts/picking-and-selectors/#choosing-in-the-view)."),
        new("Sketch mode",
            "While a sketch is drawn in the view (**Draw in the view** in the inspector, or double-click its lines in the view " +
            "or its row in the graph), letters choose the tools, in place of what they do in the view. They are keys like any " +
            "other: **Keys and navigation…** changes them, and its Single-letter keys switch turns them off.",
            [
                P("Sketch: Select", "Select"), P("Sketch: Line", "Line"), P("Sketch: Spline", "Spline"), P("Sketch: Rectangle", "Rectangle"),
                P("Sketch: Centre rectangle", "Centre rectangle"), P("Sketch: Circle", "Circle"), P("Sketch: Ellipse", "Ellipse"), P("Sketch: Arc", "Arc"),
                P("Sketch: Tangent arc", "Tangent arc (it was **T**, which is now Trim; the three-point arc has no key)"), P("Sketch: Point", "Point"),
                P("Sketch: Polygon", "Polygon"), P("Sketch: Rounded rectangle", "Rounded rectangle"),
                P("Sketch: Fillet", "Fillet a corner (it was **E**, which is now Equal)"),
                P("Sketch: Mirror", "Mirror (what's selected; it was **I**)"),
                P("Sketch: Pattern in a line", "Pattern in a line (what's selected), a second way to copy beside Mirror's **M**. Outside sketch mode it opens the selected sketch (or the nearest above) and chooses the tool."),
                P("Sketch: Offset", "Offset (what's selected; **O** was the Slot's, which has no key now)"),
                P("Sketch: Trim", "Trim (it was **X**)"), P("Sketch: Extend", "Extend (it was **D**, which is now Dimension)"),
                P("Sketch: Model edge", "Model edge: an edge of the model, shown behind the sketch, to hold the sketch to"),
                H("D", "Dimension what's selected: a line's length, a circle's diameter, an arc's radius, two points' or two parallel lines' distance, two lines' angle. The line under the view says which it chose, and the others that would fit."),
                H("Q", "Construction: the one line, curve or point selected made construction, or not; with nothing selected, what's drawn next. Anything else selected is said, and nothing changes."),
                H("H", "Constrain what's selected horizontal (**V** vertical)."), H("V", "Constrain what's selected vertical."),
                H("E", "Constrain what's selected equal."), H("Shift+T", "Constrain what's selected tangent."),
                H("Shift+P", "Constrain what's selected parallel."), H("Shift+N", "Constrain what's selected perpendicular."),
                H("Shift+O", "Constrain what's selected concentric."),
                H("I", "Pin the measurement, as in the view (**Shift+M** clears them)."),
                H("Shift+G", "Show or hide the rest of the model, ghosted behind the sketch, as **G** does outside sketch mode (in sketch mode **G** is the Polygon tool)."),
                H("+ or −", "With the Polygon tool, before its centre is placed: one side more, or one fewer. With any other drawing tool, before its first point: **−** starts the point's X, left of the origin."),
                H("Delete or Backspace", "Delete what's selected in the sketch (not the node).", mac: "Delete or fn+Delete"),
                H("Enter", "With the Spline tool: finish the spline with the control points clicked so far (a double-click, or a click on the last point again, does the same)."),
                H("Enter", "With one dimension selected: type over its value, in its box where it's drawn (double-clicking the value does the same)."),
                H("Enter", "In a dimension's box: keep what you typed, read as the inspector reads a value (a number, with its unit or in the document's, a name, a sum)."),
                H("Esc", "In a dimension's box: leave it as it was. A click anywhere but the box does the same; a click in the box puts the caret there."),
                H("Left or Right or Home or End or Shift or Delete or Backspace or Ctrl+A or Ctrl+V", "In a dimension's box, or a size being typed: as in any text box, move along it, select with Shift, delete either way, select all, paste.", mac: "Left or Right or Home or End or Shift or Delete or fn+Delete or Cmd+A or Cmd+V"),
                H("Ctrl+Z or Ctrl+Y", "In a dimension's box, or a size being typed: close it, keeping nothing, then undo or redo.", mac: "Cmd+Z or Cmd+Shift+Z"),
                H("0 to 9", "Before a drawing tool's first point: type where it goes, its X (then **Tab**, its Y); **Enter** places it exactly there, held by two dimensions from the origin (a plain 0 by lining up with it; exactly on a point already drawn, joined to it instead). While a line, rectangle, circle or arc is drawn: type its size (a line's length, a rectangle's width, a circle's diameter, an arc's radius; a three-point arc's radius once its ends are placed; a polygon's diameter once its centre is), beside the pointer. With a fillet's corner chosen, its radius. With the Polygon tool before its centre is placed, how many sides (then **Tab**, its centre's X and Y). Once you've started, letters are part of it (25 mm, 1 in), not tools."),
                H("Tab", "While a rectangle's width is typed (from a corner or its centre): keep it, and type its height. While a point's X is typed: keep it (left empty, the pointer gives it), and type its Y. While a line's length is typed: keep it, and type its angle, in degrees counter-clockwise from the X axis, held by an angle dimension from the sketch's X axis."),
                H("Tab", "With **Single-letter keys** off (on the keys page), where a figure can't start a size: with the view focused while a shape that takes a size is drawn (a line's length, a polygon's sides), open its box, empty, to type it. With them on, **Tab** moves the focus, as anywhere. To move on from the view with them off, **Shift+Tab** goes back to the control before it, or **Esc** drops the tool, after which **Tab** moves on again."),
                H("Shift+Tab", "In a size's box or a dimension's: leave it, keeping nothing typed, the view focused again (**Esc** leaves it too)."),
                H("Enter", "While a size is typed: place the shape at that size, towards the pointer, with the dimension that holds it."),
                H("Esc", "While a size is typed: let go of the size; again, of the shape."),
                H("Backspace", "While a rectangle's height, a point's Y or a line's angle is typed and empty: back to the one before.", mac: "Delete"),
                H("Alt", "Held while drawing or dragging: infer nothing, so the point goes exactly where you click.", mac: "Option"),
                H("Esc", "Step back: dismiss why something wasn't done; forget the clicks so far; then go back to Select; then let go of the selection; then leave sketch mode. A passing note in the bar goes with whichever comes next."),
            ],
            "Clicks join the nearest point within a few pixels: hold **Alt** (**Option** on a Mac) to draw exactly where you " +
            "click. **Shift**+click adds to the selection or takes from it. In sketch mode **Ctrl+C**, **Ctrl+X**, " +
            "**Ctrl+V**, **Ctrl+D**, **Ctrl+E**, **Ctrl+G** and naming a node with **F2** or **Enter** are off. See " +
            "[a constrained sketch](/swarf/tutorials/a-constrained-sketch/)."),
        new("On the keys page",
            "**Keys and navigation…** in the palette changes any command's keys, gives a command more than one, or takes them " +
            "away; not those with a settled meaning (Esc, Tab, Delete, Backspace, F1, F2, the Menu key, a text box's editing " +
            "keys, the window's own and the system's, and outside the view Enter, Space, the arrows, Home, End, Page Up and Page " +
            "Down). Each key acts everywhere, in the view (with the view or the graph focused) or in sketch mode, whose keys come " +
            "first while you sketch. Its **Single-letter keys** switch turns off every key of one character, alone or with " +
            "**Shift**, for speech input or a keyboard that's easy to brush; keys with Ctrl or Alt still work. A figure or a " +
            "punctuation key is the key in that place on the keyboard, named as your layout names it once you've pressed it. " +
            "Its **Keys as in…** choice lays the keys of [Fusion](/swarf/reference/key-sets/fusion/), [Onshape](/swarf/reference/key-sets/onshape/), " +
            "[SOLIDWORKS](/swarf/reference/key-sets/solidworks/) or [FreeCAD](/swarf/reference/key-sets/freecad/) over Swarf's own where that " +
            "program's differ, each key saying where it comes from; your own keys stay on top, and choosing a set that clashes " +
            "with them asks first, once: what you keep is remembered, and marked as kept over the set's. The first time Swarf starts it asks which " +
            "CAD program you're used to, and chooses both from the answer ([the first run](/swarf/reference/navigation/#the-first-run)). " +
            "This page shows Swarf's own; your changes are kept on this computer, never in a document. " + App.KeyGuide.Trademarks,
            [
                H("Esc", "While changing a key: leave it as it was."),
            ]),
        new("In the palette",
            "Type to search; see [finding things in the palette](/swarf/start/the-window/#finding-things-in-the-palette).",
            [
                H("Up or Down", "Move the highlight."),
                H("Enter", "Run the highlighted item."),
                H("Esc", "Close the palette."),
            ]),
        new("In the problems list",
            "Opening the list (the count at the left of the view's status line, or **Problems, shown or hidden** in the " +
            "palette) gives it the focus, on the selected node's problem or the first. Then:",
            [
                H("Up or Down", "Move between problems."),
                H("Right or Left", "Show or fold the nodes waiting on a failure."),
                H("Enter or Space", "Choose the problem: select its node and frame its places."),
                H("Esc", "Give the focus back to where it was."),
            ]),
        new("In boxes and the chat panel",
            "",
            [
                H("Enter", "Keep what you typed in a box. In a switch's new case box, add the case."),
                H("Ctrl+Enter", "In a box of several lines, such as a sketch's text: keep it (**Enter** starts a new line there). Leaving the box keeps it too."),
                H("Enter", "In the chat panel: send. **Shift+Enter** starts a new line."),
            ]),
    ];

    /// <summary>The page's body, checked against the palette and the key handlers in <paramref name="source"/> (the src
    /// folder). Throws, naming what's missing, if either has a key the page hasn't.</summary>
    public static string Page(IReadOnlyList<PaletteItem> palette, string source)
    {
        // Swarf's own keys, as a US keyboard names them (the page says so), never the labels a machine has learnt.
        var shortcuts = palette.Where(c => c.CommandId is { } id && App.KeyTable.Own(id) is not null).GroupBy(c => c.Title)
                               .ToDictionary(g => g.Key, g => App.KeyTable.Own(g.First().CommandId!)!);
        var missing = new List<string>();
        var text = new StringBuilder();
        text.Append("Every key Swarf has, by where it works. Most commands are also in the palette, with their keys beside " +
                    "them, and in the menu a right-click opens. On a Mac, Ctrl is **Cmd** and Alt is **Option**; the second column says so " +
                    "where it matters. A figure or a punctuation key is the key in that place on the keyboard, named here as a US " +
                    "keyboard names it; Swarf shows the label your own keyboard gives it once you've pressed it, and until then " +
                    "marks it \"(US label)\". A key held with **Shift** or **Alt** that the table below doesn't list (**Shift+Esc**, " +
                    "**Ctrl+Shift+K**) does what the key does alone, as it always has. These are Swarf's own keys: **Keys and navigation…** in the palette changes them (see " +
                    "[the keys page](#on-the-keys-page)), and the palette, the menus and the tooltips then show yours.\n");
        var sectionText = new Dictionary<string, string>();
        foreach (var section in Sections)
        {
            var part = new StringBuilder($"\n## {section.Heading}\n\n");
            if (section.Intro.Length > 0)
            {
                part.Append(section.Intro).Append("\n\n");
            }

            part.Append("| Keys | On a Mac | What it does |\n| --- | --- | --- |\n");
            foreach (var row in section.Rows)
            {
                var keys = row.Keys;
                if (row.Palette is { } title)
                {
                    if (!shortcuts.TryGetValue(title, out var shortcut))
                    {
                        missing.Add($"The keys page names the palette's \"{title}\", which has no shortcut or isn't in the palette.");
                        continue;
                    }

                    if (keys is not null && !Split(shortcut).All(Split(keys).Contains))
                    {
                        missing.Add($"The keys page gives \"{title}\" as {keys}, but the palette's shortcut is {shortcut}.");
                    }

                    keys ??= shortcut;
                }

                var mac = row.Mac ?? string.Join(" or ", Split(keys!).Select(k => Ui.Keys(k, cmd: true)));
                part.Append($"| {Bold(keys!)} | {Bold(mac)} | {row.What} |\n");
            }

            if (section.After is { } after)
            {
                part.Append('\n').Append(after).Append('\n');
            }

            sectionText[section.Heading] = part.ToString();
            text.Append(part);
        }

        text.Append(Whose());

        // Every palette command with a shortcut is on the page.
        var named = Sections.SelectMany(s => s.Rows).Select(r => r.Palette).OfType<string>().ToHashSet();
        missing.AddRange(shortcuts.Keys.Where(t => !named.Contains(t))
                                  .Select(t => $"The palette's \"{t}\" has the shortcut {shortcuts[t]}, which the keys page doesn't list."));

        // Every key of Swarf's own table whose command isn't the palette's (Esc's owners, Enter's, the graph's arrows, select
        // all, the palette and the menu themselves) is on the page too, as the palette's are by their titles above.
        var all = text.ToString();
        var paletteIds = palette.Select(c => c.CommandId).OfType<string>().ToHashSet(StringComparer.Ordinal);
        // A quiet row (a key with Shift or Alt only let be) is the page's one sentence on them, not a row each.
        missing.AddRange(App.SwarfKeys.Rows.Where(r => !r.Quiet && !paletteIds.Contains(r.Command) && !all.Contains($"**{r.Chord.Text}**", StringComparison.Ordinal))
                                .Select(r => $"Swarf's own key {r.Chord.Text} ({r.Command}, {App.KeyTable.Said(r.Context)}) isn't on the keys page."));

        // Every key a handler acts on is on the page, in the section for where it works.
        foreach (var (file, key, sketching) in Handled(source))
        {
            var where = sketching ? ["Sketch mode"] : SectionsFor(file);
            if (where is null)
            {
                missing.Add($"{file} handles {key}, and the keys page doesn't know where that works: add it to Keys.SectionsFor.");
            }
            else if (!where.Any(h => sectionText[h].Contains($"**{key}**", StringComparison.Ordinal)))
            {
                missing.Add($"{file} handles {key}, which the keys page doesn't list under {string.Join(" or ", where)}.");
            }
        }

        if (missing.Count > 0)
        {
            throw new KeysOutOfStepException("The keys page (tools/Kerf.Swarf.Docs/Keys.cs) is out of step with the code:\n  " +
                                                string.Join("\n  ", missing.Distinct()));
        }

        return text.ToString();
    }

    /// <summary>Whose key it is, by what has the focus: the code's own table of kinds (Ui.Kinds), which the rule reads, so
    /// the page can't say other than the app does.</summary>
    private static string Whose()
    {
        var part = new StringBuilder("\n## Whose key it is\n\n");
        part.Append("A key goes first to what you've clicked (what has the focus), if that has a use for it; only a key it has " +
                    "no use for goes on to Swarf's shortcuts. The keys that act on the selected node or move the selection " +
                    "(the arrows, **F2**, **Enter**, **Delete**, **Backspace**, **Ctrl+C**, **Ctrl+X**, **Ctrl+V**, **Ctrl+D**, **Ctrl+E**, **Ctrl+G**, **Ctrl+Shift+G** and **Ctrl+A**) " +
                    "act on it only where the last column says so: anywhere else they're left with what you clicked, used or " +
                    "not, so nothing happens to a node you aren't looking at. A key kept by what you've clicked that it has no use for " +
                    "does nothing there: click the graph, or an empty part of the window, to give it to Swarf. A key of one " +
                    "character, alone or with **Shift** (the view's letters and figures, such as **G** and **A**, sketch mode's " +
                    "tools, and **Shift+E** and the others that add a node), acts only while the view or the graph has the " +
                    "focus, never while you type or with a list, a choice, a banner or the inspector focused.\n\n" +
                    "**Esc** goes first to a handle being dragged in the view (it lets go, the model as it was); then to a question in the banner, wherever you are (it answers Cancel), or to a message " +
                    "there you've clicked into (it's dismissed); then cancels a drag in the graph; then goes to a dimension's " +
                    "box or a size being typed in sketch mode; then to what you've clicked; then drops a box drawn from the keyboard pointer; then closes the list of what's " +
                    "under the pointer; then puts the keyboard pointer away; then cancels choosing edges or faces; then steps back in sketch mode; then lets go of " +
                    "a handle you'd clicked; then of the picks; then of all but one of several nodes selected. **Enter** goes to a dimension's box or a size being typed, then to what you've clicked, then, " +
                    "with the keyboard pointer out and the view focused, clicks where it is; then keeps a choice's rule, then opens a selected dimension in sketch mode, then, with the 3D view itself focused, repeats the " +
                    "last command that made or edited something, or in the graph names the node.\n\n" +
                    "A question about the document waiting in the banner (deleting a node others use, a move, discarding " +
                    "changes) doesn't stop you working: whatever you do meanwhile is done, and the question is kept true. " +
                    "If its words change, it's shown again with the new ones; if it no longer applies (what it was about has " +
                    "gone, or another document is open), it's withdrawn, and the banner says so. A new question about the " +
                    "document withdraws one still waiting.\n\n");
        part.Append("| What you've clicked | Keeps for itself | The node's keys act on the node |\n| --- | --- | --- |\n");
        foreach (var kind in Ui.Kinds.Append(Ui.Unknown))
        {
            part.Append($"| {kind.Name} | {char.ToUpperInvariant(kind.Keeps[0])}{kind.Keeps[1..]} | {(kind.NodeKeys ? "Yes" : "No")} |\n");
        }

        return part.ToString();
    }

    private static string[] Split(string keys) => keys.Split(" or ", StringSplitOptions.TrimEntries);

    private static string Bold(string keys) => string.Join(" or ", Split(keys).Select(k => $"**{k.Replace("|", "\\|", StringComparison.Ordinal)}**"));

    /// <summary>Where the keys a file handles work: the page's sections they must be in, or null for a file the page
    /// doesn't know (a new key handler), which fails the build until it's added here.</summary>
    private static string[]? SectionsFor(string file) => Path.GetFileName(file) switch
    {
        "MainView.Commands.cs" => ["Anywhere in the window", "In the graph", "In the view", "Choosing edges or faces"],
        "MainView.Messages.cs" => ["Anywhere in the window"],
        "MainView.cs" or "GraphPanel.Naming.cs" or "GraphPanel.Push.cs" => ["In the graph"],
        "Palette.cs" => ["In the palette"],
        "ProblemsPanel.cs" => ["In the problems list"],
        "Inspector.cs" or "ModelView.cs" or "Ui.cs" or "ChatPanel.cs" => ["In boxes and the chat panel"],
        "ModelView.Sketching.cs" => ["Sketch mode"],
        "ModelView.Handles.cs" => ["A handle in the view"],
        "ModelView.Pointer.cs" or "ModelView.SketchPointer.cs" => ["The keyboard pointer"],
        "ElementsPanel.cs" => ["The list of faces, edges and vertices"],
        "KeysPage.cs" => ["On the keys page"],
        _ => null,
    };

    /// <summary>The mark of a file that sorts keys (the rule of whose keys are whose) and handles none.</summary>
    private const string SortsKeys = "keys-page: sorts keys, handles none";

    // What handling a key looks like: a key event's handler added, overridden or taken as an argument, or key bindings.
    private static readonly Regex Handler = new(@"KeyDownEvent|KeyUpEvent|TextInputEvent|\.KeyDown\s*\+=|\.KeyUp\s*\+=|OnKeyDown|OnKeyUp|OnTextInput|KeyBindings|\(object\?\s+sender,\s*KeyEventArgs", RegexOptions.Compiled);

    private static readonly Regex Tuple = new(@"\((?<keys>Key\.\w+(?:\s+or\s+Key\.\w+)*),\s*(?<ctrl>[^,]+),\s*(?<shift>[^,]+),\s*(?<alt>[^,)]+)(?:,\s*[^)]+)?\)", RegexOptions.Compiled);

    private static readonly Regex AnyKey = new(@"(?<![\w])(?:Avalonia\.Input\.)?Key\.(?<key>\w+)", RegexOptions.Compiled);

    /// <summary>Each key the handlers under <paramref name="source"/> act on, as the page writes it ("Ctrl+Shift+S"),
    /// with whether it's sketch mode's. MainView's switch says its modifiers in each case's tuple (key, ctrl, shift, alt,
    /// a fifth, if any, ignored): true needs it, a variable takes it either way, so both are listed. Elsewhere a key is listed on its own.</summary>
    private static IEnumerable<(string File, string Key, bool Sketching)> Handled(string source)
    {
        var names = Enum.GetNames<Avalonia.Input.Key>().ToHashSet();
        foreach (var file in Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            // The rule of whose keys are whose (marked so) names keys to sort them, and acts on none: the page prints its
            // table (Whose) rather than finding its keys here. A file so marked that handles a key is refused, so a handler
            // can't hide behind the mark.
            var code = File.ReadAllText(file);
            if (code.Contains(SortsKeys, StringComparison.Ordinal))
            {
                if (Handler.IsMatch(code))
                {
                    throw new KeysOutOfStepException($"{Path.GetFileName(file)} is marked as only sorting keys ({SortsKeys}), and handles a key: move the handler out, so the keys page can find its keys.");
                }

                continue;
            }

            if (!code.Contains("KeyEventArgs", StringComparison.Ordinal) && !code.Contains("KeyDown", StringComparison.Ordinal))
            {
                continue;
            }

            var relative = Path.GetRelativePath(Path.GetDirectoryName(source)!, file).Replace('\\', '/');
            foreach (var line in code.Split('\n'))
            {
                var tuples = Tuple.Matches(line);
                if (tuples.Count > 0)
                {
                    var sketching = Regex.IsMatch(line, @"when\s+sketching\b");
                    foreach (Match t in tuples)
                    {
                        foreach (var key in t.Groups["keys"].Value.Split(" or ", StringSplitOptions.TrimEntries).Select(k => k["Key.".Length..]))
                        {
                            foreach (var shift in Either(t.Groups["shift"].Value))
                            {
                                var label = (Needs(t.Groups["ctrl"].Value) ? "Ctrl+" : "") + (Needs(t.Groups["alt"].Value) ? "Alt+" : "") +
                                            (shift ? "Shift+" : "") + Label(key);
                                yield return (relative, label, sketching);
                            }
                        }
                    }

                    continue;
                }

                foreach (Match m in AnyKey.Matches(line))
                {
                    var key = m.Groups["key"].Value;
                    if (names.Contains(key))
                    {
                        yield return (relative, Label(key), false);
                    }
                }
            }
        }
    }

    private static bool Needs(string flag) => flag.Trim() == "true";

    private static IEnumerable<bool> Either(string flag) => flag.Trim() switch
    {
        "true" => [true],
        "false" or "_" => [false],
        _ => [false, true], // a variable: the case acts with Shift or without
    };

    /// <summary>A key as the page writes it.</summary>
    private static string Label(string key) => key switch
    {
        "Escape" => "Esc",
        "Back" => "Backspace",
        "Return" => "Enter",
        "OemQuotes" => "'",
        "OemOpenBrackets" => "[",
        "OemCloseBrackets" => "]",
        "LeftShift" or "RightShift" => "Shift",
        "LeftAlt" or "RightAlt" => "Alt",
        // Ctrl, or Cmd on a Mac, which Avalonia calls the Windows key: the page writes Ctrl, and Cmd for a Mac.
        "LeftCtrl" or "RightCtrl" or "LWin" or "RWin" => "Ctrl",
        "D5" or "NumPad5" => "5",
        "Apps" => "Menu",
        "OemPlus" or "Add" => "+",
        "OemMinus" or "Subtract" => "−",
        _ => key,
    };
}

/// <summary>The keys page and the code disagree: the message says how.</summary>
public sealed class KeysOutOfStepException(string message) : Exception(message);
