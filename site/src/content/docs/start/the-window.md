---
title: The window
description: The graph, the inspector, the view and the palette, and moving round the view.
sidebar:
  order: 2
---

![Swarf with the bracket example open: the graph of nodes at the top left, the selected node's inspector below it, and the bracket in the view on the right.](../../../assets/generated/screens/window.png)

Swarf's window has these parts.

- **The graph,** top left: your model as a list of nodes. Each node is one step (a box, a fillet, a cut), with its
  name if it has one, its operation, and its result: a solid's volume, a sketch's area, a number. Nodes work top to
  bottom, and most work on the node before them. Click a node to select it; **Up** and **Down** move
  between nodes, and **F2** or **Enter** names the selected one. Adding a node in the middle says which nodes now use
  it, and deleting one that others use asks first.
- **The inspector,** below the graph: the selected node's parameters, each with what it means. Type a value and press
  **Enter**; a length without a unit is in the document's unit, millimetres unless you choose inches (**Lengths in
  inches** in the palette; the status line says which). The **?** beside the operation's name opens its page in this
  guide, as **F1** does.
- **The view,** on the right: the selected node's result. Pick faces and edges here to work on them. A failed node
  shows the shape it was given, with the places that failed marked on it.
- **The problems,** counted at the left of the line under the view ("1 error", "No problems"): click the count for
  the list of every error and warning, the root cause first. **F8** goes to the next problem, **Shift+F8** the
  previous (**Ctrl+'** and **Ctrl+Shift+'** too: **Cmd+'** on a Mac). See [errors and warnings](/swarf/concepts/errors-and-warnings/).
- **The palette,** the search box above the graph: press **Ctrl+K** (**Cmd+K** on a Mac) or **Space**, type a few
  letters, and press **Enter**. It adds nodes (Box, Fillet, Extrude…) and runs every command (Open, Save, Export…),
  with each one's shortcut beside it. The highlighted item's description shows underneath. With nothing typed, what
  you used most recently comes first.

![The palette searching for "fillet", with Fillet highlighted and its description under the list.](../../../assets/generated/screens/palette.png)

A new node goes after the selected node. Every change can be undone: **Ctrl+Z** undoes, **Ctrl+Y** redoes
(**Cmd+Z** and **Cmd+Shift+Z** on a Mac). [Keyboard shortcuts](/swarf/reference/shortcuts/) lists every key, by
where it works.

## Menus where you point

A right-click (**Ctrl**+click on a Mac) opens a menu of what can be done to what's under the pointer: a node's row in
the graph (selected first, or kept with the others if it's one of several selected), a face or an edge in the view
(picked first), empty space in the view, what's selected in a sketch, a problem in the problems list, or a body in the
bodies list. Every entry is one of the palette's commands, with its key beside it; one that can't be done now is still
there, greyed, and says why when you point at it. The **Menu** key, or **Shift+F10**, opens the same menu for what you're
on. In the browser the entries are offered in the palette instead.

## Your own keys, and moving as in another program

**Keys and navigation…** in the palette changes any command's key: find it, press **Change**, then the new key. A key
another command has is asked about first; a key with a settled meaning everywhere (**Esc**, **Tab**, **Enter**, the
arrows, **Delete**, a text box's editing keys, the system's) can't be given. **Put back** returns one to the keys it had
before yours, and **Reset to Swarf's own** (or **Reset to the set**) all of them, after asking. Its **Keys as in…**
lays another program's keys over Swarf's own where they differ: [Fusion](/swarf/reference/key-sets/fusion/),
[Onshape](/swarf/reference/key-sets/onshape/), [SOLIDWORKS](/swarf/reference/key-sets/solidworks/) or
[FreeCAD](/swarf/reference/key-sets/freecad/). The same page's **Navigation as in…** chooses how the mouse moves the
view, as in the program you know: [the presets](/swarf/reference/navigation/) lists what each one's buttons do. The
first time Swarf starts it asks which CAD program you're used to and chooses both from the answer, and on a Mac whether
you use a trackpad or a mouse; **Ask me later** asks again next time.

Used to another program? Its **Coming from…** page says what is the same and what differs, in ideas as well as keys:
[Fusion](/swarf/coming-from/fusion/), [Onshape](/swarf/coming-from/onshape/),
[SOLIDWORKS](/swarf/coming-from/solidworks/), [FreeCAD](/swarf/coming-from/freecad/), and
[Tinkercad or Shapr3D](/swarf/coming-from/tinkercad-and-shapr3d/).

In every one a left drag draws a box to pick, a still right click opens the menu, and a drag decides what it does as it
starts, by the buttons and the keys held then, and keeps doing it until you let go. Dragging up zooms in. A preset with
no right drag does nothing with one. Over the preset you choose whether the wheel zooms the other way, towards the
pointer or the middle, whether a left drag orbits (**Shift** or **Ctrl** with it still draws a box), and whether you
have a **trackpad**: then two fingers orbit, with **Shift** they pan, and a pinch zooms. Swarf can't tell a trackpad
from a mouse's wheel, so it never guesses: with it on, a wheel orbits too. These are kept on this computer, never in a
document.

## Finding things in the palette

Type the word you know, from another program or plain English; you don't need Swarf's.

- **Other programs' words** find Swarf's, and the row says why: "pocket", "pad" or "boss" finds **Extrude**,
  "subtract" or "difference" **Cut**, "combine" **Join**, "bevel" **Chamfer**, "hollow" **Shell**, "array"
  the patterns, and "round" **Fillet**, marked *matches ‘round’*, so you learn Swarf's word as you go.
- **Anywhere, in any order:** "rude" finds Extrude, and so does "extrude sketch", the name it once had.
- **Typing errors** are forgiven: "filet", "chamfre", "extude".
- **Descriptions** are searched last: "funnel" finds Loft, whose description mentions one.
- **What Swarf hasn't got,** it says it hasn't, rather than offering something near: "obj", "gear" and
  "stretch" say so, and what to use instead. If nothing matches, the palette says what to try.

The order is always the same: a title that is exactly what you typed, then titles that start with it, then an
operation whose other word is exactly what you typed ("round" lists Fillet straight after Round corners and Rounded
rectangle), then other titles with the word in them, titles with a typing error, the starts of other programs' words,
and descriptions last.

## Moving round the view

- **Orbit:** drag with the right button. Swarf turns about the point under the pointer. A still right click opens the
  menu instead.
- **Pan:** drag with the middle button, or with the right one holding **Shift** or **Ctrl**.
- **Zoom:** the wheel, rolled forward to zoom in, towards the pointer; or pinch on a trackpad or a touch screen.
- **A trackpad:** turn it on in **Keys and navigation…**, and two fingers orbit, with **Shift** they pan.
- **Your own way:** **Keys and navigation…** in the palette chooses the buttons as in another program you know (see
  above), or a left drag that orbits.
- **Fit:** **F** fits the whole model in the view, and so does a double click of the middle button; **/** fits what's
  picked, or the selected node.
- **The view cube,** top right: click a face, edge or corner of it to look from there.
- **Standard views:** **Shift+1** to **Shift+7** look from the front, back, left, right, top and bottom and from the
  isometric corner (**Home** too). Swarf is Z up, so the front is the side facing −Y: Front looks along +Y, with X to
  the right and Z up, as the view cube's FRONT; Top looks down with Y up the screen. A program that is Y up, such as
  SOLIDWORKS, has its front facing +Z instead. **Choose a view…** in the palette lists them all.
- **By the keys,** with the view itself clicked: the arrows turn it 15° (**Shift** for 90°), as a drag that way would;
  **Shift+Z** and **Z** (or **Page Up** and **Page Down**) zoom in and out a wheel's step; **Ctrl+Shift** with the
  arrows pans (**Cmd+Shift** on a Mac), and so does **Ctrl** with them on Windows and Linux. In the graph the arrows
  still select, and **Ctrl+Shift** with them still moves the node alone.
- **Look square at a face:** pick it and press **N**, and the view looks straight at it, upright. Press **N** again to
  turn it a quarter at a time, and after three quarters to look at it from the other side.
- **Roll:** **Alt+Left** and **Alt+Right** turn the view about your line of sight by 15° (**Alt+Shift** for 90°), and so
  does a Mac's two-finger rotate on the trackpad; in the SOLIDWORKS preset, so does **Alt** with a middle drag. The view
  cube tilts with it, the line under the view says **Rolled 30°**, and a **Level the view** button shows under the cube:
  it, **Alt+Up** or the view's menu take the roll away and nothing else. Orbiting while rolled follows the screen as you
  see it. The standard views and the cube's faces are always upright. With the view itself clicked, **Alt** with the
  arrows is the view's: **Alt+Down**, and **Alt+Shift** with **Up** or **Down**, do nothing to the model there and say
  so; in the graph, **Alt** with the arrows still moves the node. In a browser on Windows or Linux, whose Back and Forward are
  **Alt+Left** and **Alt+Right**, **Ctrl+Alt+Left** and **Ctrl+Alt+Right** roll as well.
- **Face a surface:** double-click it. The view turns to look straight at it, with that point in the middle and the
  zoom as it was; on a curved surface, square to it where you clicked. Double-click a sketch's lines instead, and you
  [draw in the sketch](/swarf/concepts/sketches/), what you double-clicked selected.
- **Back and forward:** **[** goes back to the view before your last orbit, pan, zoom or fit, and **]** forward again,
  as a browser does with pages; so do a mouse's back and forward buttons, on the desktop and in the browser.
- **Orthographic:** **5** changes between perspective and an orthographic view, where parallel lines stay parallel, as
  in a drawing. The view keeps what you're looking at the same size as it changes.

## Picking

Click a face or an edge to pick it; **Shift**+click adds or removes one. Drag with the left button, from empty space or
from the model, to pick everything in a box: dragged left to right, what is wholly inside it; right to left, what it
crosses. A box picks afresh; with **Shift** held as it starts it adds to what's picked, and with **Ctrl** (**Cmd** on a
Mac) it picks what it catches that wasn't picked and unpicks what was; the same while you choose the edges or faces of
a step. In a sketch, with nothing to draw chosen, a box selects the sketch's lines and points the same way; with a tool
chosen (Model edge too), a drag is the tool's, its preview following you, and a click where you let go. Sketch mode
decides this whatever **Left drag orbits** says. What you've picked shows in the sidebar with what you can do with it: round or bevel edges, extrude, thicken or
shell faces, and more. With one flat face picked, **Sketch here** draws a new sketch on it, and **Hole here** puts a
hole where you clicked it: snapped to the face's centre, or a round edge's centre on the face, when you clicked within
a few pixels of one (the entry says which before you choose it), and held there as the model changes; otherwise fixed
where you clicked, and its size chooser opens. **Shift+S** and **Shift+H** do the same. A long press shows a list of everything under the pointer, to pick one that's hidden. The
first list under the view chooses what picking finds: faces, edges and vertices, or one of them.

**Focus on one shape among several.** A list shows all its shapes together, and a click on one selects it, shown on
its own. To see it among the others instead, point at it and press **Q**: it stays solid, for picking on, and the rest
are drawn see-through in grey round it, with their edges, and can't be picked. With one of a list's shapes selected,
**Q** (or the palette's **Focus on the selected shape**) does the same. **Q** again, **Esc** or **Show all** (**A**)
shows them all again, with the list selected. A shape shown on its own has nothing round it to focus among, so Swarf
says so.

**The rest of the model, behind the step you've selected.** Select a step in the middle of your model, and the view
shows what that step makes, solid, as always, and behind it the rest of the model as it finally is (what the last
node that makes a solid makes), see-through in grey. So you can see where the step is: the pin a cut
drills with stands solid inside the part, with its hole round it. The grey can't be picked or measured; what you pick
and measure is the step, and pointing at the grey says so: "part of the rest of the model: select it in the graph".
The rest of the model is **Ghosted** or **Hidden**: **G** or **Shift+G**, or **Model** under the view, switches between
them, and both the button and the line under the view say which it is. Select the last node and the view is the model
alone, as before: there's no rest of the model then, so **Model** is greyed out and says why (as it does while you're
focused on one shape or choosing). With nothing selected the view shows the last node, so a sketch you've started at the
end still has the model behind it. With several steps selected, the rest is everything not among them.

**How ghosts look** (in the palette, or the view's menu) opens a panel in the sidebar: **Ghost opacity** (5 to 90%),
**Keep colours** (each body's own colour, faded, rather than grey) and a **Ghost tint**. They're this computer's
preferences, kept for next time, never saved in your file. While the rest is still being worked out, or if it failed, it isn't shown, and the
line under the view says why, rather than show the model as it was. A sketch you've started after the last solid
doesn't count: the model behind it is still the solid.

![The bracket with its boss selected: the boss solid, and the finished bracket, with its rounded plate and its slot, see-through in grey round it.](../../../assets/generated/screens/view-model-behind.png)

**Bodies.** When what's shown is more than one solid (two parts joined that don't touch, or a list's shapes), each
is drawn in a colour of its own, and the sidebar lists them, each with an eye: click one to hide that body, and again
to show it. Hiding is only the view's: a hidden body is still part of the model, so it's counted in the size and
checked against your printer's bed, but it can't be picked, and a measurement pinned on it hides with it. What is shown
is what is exported: an export leaves a hidden body out, and says so, with a button to export it too.
A body stays hidden while it's still shown in the view: select a step that doesn't show it, or change it so Swarf
can't know it again (it moves or changes shape), and it's shown again, which the line under the view says. **Show all** (**A**) shows them all again.

[Picking and selectors](/swarf/concepts/picking-and-selectors/) explains why Swarf remembers your picks as a rule
("the top edges") rather than a list of numbers.

## Dragging a size in the view

Select an Extrude and an arrow stands on its sketch, pointing the way it goes; drag the arrow and the solid follows.
A Fillet's radius and a Chamfer's length have a short arrow across their first edge, an Offset's distance one across
its outline, and a Rotate's, a Revolve's or a circular pattern's angle a ring round its axis, with a knob at the angle.
A Move has three arrows, along X, Y and Z, each moving it along its own axis. A Box's length, width and height have an
arrow each, out to its faces. A Hole's depth would lie inside the part wherever you looked, so it is shown only when
you ask: **Change Depth in the view** in the palette, in the node's menu, or beside Depth in the inspector; **Esc** puts
it away. Hover a handle and its label says what dragging it does before you drag.

- **Handles are drawn over everything,** so one behind the part (a Box's width arrow, looking from the front) is seen
  through it, and taken where it is seen.
- **Seen end on,** an arrow isn't drawn (looking straight down at an Extrude, say): turn the view a little, or use
  the keys and the palette below. Over your model, a handle you didn't ask for is taken only where you click on
  the handle itself, never just beside it, so a click on a face beside it is the face's.
- **The figure snaps** to round numbers: 1 mm, or 0.5 or 0.1 as you zoom in, in the unit the value is written in.
  Hold **Alt** while dragging for no snap.
- **Let go** to keep it: that's one change, and **Ctrl+Z** takes it back. **Esc** while dragging leaves it as it was.
- **Type it** instead: click a handle, then press **Tab** (or just type a figure), and a box opens at the handle; it
  reads what the inspector reads, so `25`, `1 in` or `width / 2` all work; **Enter** keeps it. The palette's
  **Change Distance in the view** (and the like for each handle) does the same without the mouse.
- **Nudge it:** with a handle clicked, the arrow keys change it by one snap step, **Shift** by ten. **Esc** lets it go,
  and the arrow keys are the graph's again.
- **A figure the step can't take** (an extrusion of 0 mm, a fillet too big for its edge) turns the handle red, says
  why under the view, and keeps showing the last shape that worked. Let go there and the figure is written with its
  error, as typing it would be.
- A value that comes from a **Number** node is changed there, so everything using it follows. A value worked out from
  others (`width * 2`) has no handle: change it in the inspector.

### Moving and turning a part: the triad

![A box selected with the triad up: three arrows from its middle along X, Y and Z, three small hatched squares between them, and three rings round the box about X, Y and Z.](../../../assets/generated/screens/view-triad.png)

Select a solid (a box, a join, an import) and choose **Move in the view** in the palette, or in the node's menu. The
**triad** appears at the part's middle:

- **Three arrows**, along X, Y and Z: drag one to move the part along it.
- **Three small squares** between them, in XY, YZ and ZX: drag one to move the part anywhere in that plane, two
  figures at once.
- **Three rings**, about X, Y and Z, through the middle of the part's bounding box: drag one to turn the part about it.

The first drag adds a step after the part, a **Move** for an arrow or a square and a **Rotate** for a ring, and selects
it; the triad stays up, and the next drag changes that step rather than adding another. Each drag is one change, undone
with **Ctrl+Z**. Drag a ring after a Move and a Rotate is added after the Move; drag an arrow after a Rotate and a Move
is added after the Rotate. A Rotate shows only its own ring: to turn about a second axis, drag an arrow or a square
first, or add a Rotate from the palette. If the part is an item of a list, the step takes its place in the list, as
**Put on that face** does.

- **Seen edge on,** a square or a ring isn't drawn, and a click there is the model's. A ring too small to stand clear of
  the arrows is put away too: zoom in to see it, or type the angle.
- **The axes are the world's.** The triad doesn't line up with a part you've already turned: its arrows still move along
  X, Y and Z.
- **The ring turns the part about its middle as it is now.** The Rotate is written with that point (`Z through (30 mm,
  0 mm, 5 mm)`), so if you later change the part before it, it still turns about that point. Change the Rotate's Axis
  in the inspector if you want another.
- **Type it** instead: click a square, press **Tab**, type the first figure, **Tab** again for the second (**Tab** or
  **Shift+Tab** go back and forth between the two, keeping what you've typed), and **Enter** keeps both; **Esc** leaves
  both as they were. Leave the box any other way and nothing is written, which the line under the view says. The arrow keys nudge a square: **Left** and **Right** its first figure, **Up** and **Down** its second.
  With the triad up, the palette has **Move along X in the view**, **Move in XY in the view**, **Turn about Z in the
  view** and the rest, each opening the box at its handle.
- **The keys stay with it.** Click a handle of the triad and nudge it: the first press adds the Move or the Rotate,
  and the next presses change that one (each press is one change).
- **Esc** puts the triad away.

## Measuring

![A plate with two holes picked: a line between their centres in the view labelled 25 mm, and in the sidebar "Centre to centre 25 mm" and "Nearest distance 19 mm".](../../../assets/generated/screens/measure-holes.png)

Whatever you pick is measured, at the top of the sidebar, in your document's unit, and in a few words on the line
under the view. There's no tool to choose: pick, and read.

- **One edge:** its length; a circle's or an arc's diameter and radius too, and an arc's angle.
- **One face:** its area; a cylinder's diameter; a flat face's sides, if its outline is a rectangle, or its diameter,
  if it's a circle.
- **One corner:** where it is, X, Y and Z.
- **Two things:** how far apart they are, and what kind of distance that is. Two corners: the straight distance, and
  how far along X, Y and Z. Parallel faces or parallel edges: the distance square to them. Two holes (or pins) side by
  side: **centre to centre**, between their axes, which is what you type into a sketch for a bolt pattern, and the
  nearest distance between their walls. Two holes on one axis: their diameters, and that they share the axis; between
  two of their rims, how far apart the rims are along it (a bore's depth). A hole and a side or an edge it runs beside:
  from the hole's axis. A corner and
  a face: square to the face. Anything else: the nearest distance. Two faces or two straight edges that aren't
  parallel: the angle between them, as you see it and the other way round (60° or 120°).
- **Several things:** the edges' total length, the faces' total area, and the size of the box round them.
- **Nothing picked:** the selected node's overall size (along X, Y and Z), its volume and its area.

**Click a number to copy it,** with its unit, ready to type into a box. A distance is drawn in the view, a line
between the two points measured with its value on it; an angle, as an arc. Like the grid, these marks are never
picked, never fitted to and never exported.

On a large part a measurement can take a moment to work out. Until it's done the sidebar says it's being measured,
with no number, and nothing is drawn; pick something else meanwhile and only the newest picks are measured.

**Pin a measurement** with **I**, or **Pin** in the sidebar, to keep it while you pick other things: up to five, each
numbered in the view and in the sidebar, each with a **×** to remove it, and **Shift+M** clears them all. With nothing
picked, pinning keeps the selected node's size. A pinned measurement is measured again whenever the model changes,
and when its number changes it says what it was before (a change of unit alone changes nothing). If what it measured
has gone (the hole was taken away, or the node failed or was deleted), it says so and shows no number: pick again and
pin the new one. While its node is worked out again it shows no number either.

When an edit makes the faces afresh (most do), Swarf can't always find the very same face again. Where the part kept
its count of faces, edges and corners, and the face has the same kind of shape and the same neighbours, a pin
**follows it by its number**. That's a guess an edit can get wrong, so the pin is shown as a warning until you pin it
again or remove it: in the sidebar in the warning colour with its icon, saying to check it's still the one you meant,
and in the view drawn dashed in the warning colour, its label marked **(check)**. Where even that is in doubt, the pin
says to pick again rather than guess.

Pins are part of the view, not your model: they aren't saved in the file, and they go when you open another file or
an example or start a new one. Undo and redo keep them, measured again each time.

Measurements come from the model's exact shape, not the triangles the view draws: a hole of 6 mm measures 6 mm, not
a little less. Numbers in millimetres are given to four places, in inches to six, so any fraction of an inch down to
1/64 in reads back exactly (1/64 in is 0.015625 in); a finer one is rounded like any other number (1/128 in shows as
0.007812 in). Angles are in degrees. In an exploded view the numbers are the model's, as modelled: exploding moves
each shape whole, so nothing within one changes.

### How sure is a figure?

Under the figures, here and in the inspector and [Check fit](/swarf/how-to/check-that-parts-fit/), is a quiet **How sure?** You never need it for
a part that is plainly right. Open it to be told which of these the shape is:

- **Exact:** nothing in it was fitted or measured: a box, or a cylinder.
- **Proved:** Kerf, the geometry library under Swarf, has shown that every edge lies on its faces, to the distance it gives.
- **Measured, not proved:** looked at closely and found right, which isn't a proof. A Cut or a Join starts here.
- **Not known:** Kerf doesn't say. That by itself is no sign that anything is wrong. Fillets, lofts and imported files start here, and so does anything
  made from a sketch you drew. Anything with an imported mesh in it stays here: its triangles are all there is of it.

It names the steps that leave it so. **Check closely** has Kerf look at every edge again and prove what it can, which often turns *measured* into
*proved*. It can take as long as the shape took to make; you can go on working, or **Stop** it. If it finds anything wrong, that is shown as a warning
beside the figures. If a step has a warning of its own, the answer names it: read that first. The answer is about the shape as it is modelled; what a printer makes of it is another matter.

## Under the view

- **No section** chooses a section plane across X, Y or Z, its cut faces hatched; drag its handle to move it. Or a
  **section box**: it starts round the whole model, and you drag the handles on its six faces to cut away what's
  outside. The palette's **Section box round the picks** puts it round what you've picked, to look into one corner.
- **Explode**, shown while the view shows several shapes (a list, or one focused among the rest), draws them apart:
  slide it right and each moves straight out from their middle; shapes that share a middle, such as parts each
  modelled at the origin, spread round a ring. You can still pick on a focused shape where it's drawn. Only the view
  moves: the model doesn't change, and exporting writes the shapes where they are, which the status line reminds you.
  Selecting something outside the list puts them back together. An assembly comes apart
  [along its joints](/swarf/how-to/join-parts-so-they-move/#see-how-it-goes-together).
- **Orthographic** is the same as **5**: parallel lines stay parallel.
- **Hidden edges** draws edges behind faces, dashed.
- **Tool** shows a cut's or a join's tool, see-through, so you can see what was taken away.
- **Model** shows the rest of the model behind the step you've selected, see-through, or hides it: it says
  **Model: Ghosted** or **Model: Hidden** (**G** or **Shift+G**).
- **Grid**, **Origin** and **Bed** show or hide what the view draws round your model (below).

## The grid, the origin and your printer's bed

![A 60 by 40 by 30 mm block on the grid, with the X, Y and Z axes at the origin in red, green and blue, inside the outline and build volume of a Prusa MK4's bed, centred on the origin.](../../../assets/generated/screens/view-bed.png)

- **The grid** lies on Z = 0, where a print sits on the bed. Its squares are 1, 10 or 100 mm, changing as you zoom:
  the finer lines fade in as you zoom in, and every tenth line is heavier, so you can count. It fades into the
  distance, and your model hides it, as a floor would.
- **The origin** is where the **X** (red), **Y** (green) and **Z** (blue) axes start, each with its letter at its tip.
  They stay the same size however far you zoom, and when your model covers the origin, as it does a part centred on
  it, they show faintly through it. Along the grid, the X and Y axes run as coloured lines.
- **Your printer's bed** is off at first. Turn on **Bed** under the view and choose your printer from the list, or
  **Custom size** and type its width, depth and build height in millimetres. **Corner at origin** puts the bed's
  front-left corner at the origin, where most printers count from; **Centred** puts its middle there. When the model
  is too big for your printer (too long, too wide or too tall), the view says what, and by how much, at its top left.
  Only its size counts, not where it is, since your slicer places it on the bed; if it fits only turned a quarter turn,
  the view says that, quietly. A sketch shown on its own isn't a print, so it's never warned of.

None of these is part of your model: they're never picked, the view never fits round them, and they're never
exported. The marks on a failed node's places, their legend, and measurements are the same. Swarf remembers whether each is shown, and your printer, for next time; they're not saved in your file. The
palette has each too: type **grid**, **origin** or **printer bed**.

## Make the inspector smaller

Under each name the inspector says what the value means, and its boxes have room for a finger. Once you know an
operation, or if you work with a mouse, two choices make room for more. They are behind the sliders button beside the
node's title, and in the palette:

- **Explanations in the inspector, on or off** puts what each value means out of sight. To read one, hover its name, or
  press the name to open it and press again to close it. The operation's own title does the same.
- **Compact inspector, on or off** makes the boxes smaller and closer together, each beside its name.

Use either or both. Errors and warnings always show, whichever you choose.

## What Swarf remembers

Swarf keeps your choices between runs: the theme you chose in the palette (**Light theme**, **Dark theme**, or **Theme
as the system's**), how the inspector looks, how wide the sidebar is and how it's shared between the graph and the inspector (drag the lines
between them), which nodes you had open in each graph, and the questions you chose not to be asked again. On the
desktop it also keeps the window's size and place, and whether it was maximised; if that place is on a screen that's
no longer connected, the window opens where the system puts it instead.

## With a screen reader

Swarf's desktop app gives every control a name for a screen reader, voice control or a switch, in the words the
window shows: a button shown only as an icon is called what its tooltip says ("Undo"), with its shortcut given as its
key, and a box is called by the label above it ("Length", "By: x"). Each node of the graph is a list item, read as its
number, its name, its operation and its result, and says whether it has an error or a warning; whether it is selected
or folded is its state, as in any list. The view is one thing, "The view", described by what the status line says.
**Tab** goes through the window top to bottom: the sidebar, then in sketch mode the tools, then the view and the line
under it.

What hasn't been heard yet: Swarf's names and what it says are checked by its tests, through the toolkit it is built
on, but nobody has yet tried it with VoiceOver, Narrator or Orca on a real window. It is meant to say, once each, what
you pick and what it measures, an edit's result when it is in, a box that refuses what you typed, a question as it is
asked, with its answers (the first **Tab** after it goes to them; **Esc** answers Cancel), and Claude's replies; whether your screen reader
says them, and says the node you come to as you move with **Up** and **Down** in the graph, is not known yet. On Linux
it is unlikely to say them, as the toolkit doesn't pass them on there.

What doesn't work: the model's own faces and edges can't be reached one by one, so picking them, and drawing a sketch,
still need a mouse or a trackpad. The web app draws everything on a canvas, so a screen reader can reach nothing in it;
use the desktop app. If something is read wrongly, or not at all, [report it](/swarf/help/reporting-a-problem/).
