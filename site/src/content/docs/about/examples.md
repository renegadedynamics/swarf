---
title: Examples
description: The example models that come with Swarf, each pictured as Swarf shows it, the tutorial that builds it, and four sample models, among them a Gridfinity bin.
sidebar:
  order: 1
---

Swarf comes with nine example models. Open one from the palette (**Ctrl+K**, or **Cmd+K** on a Mac): type "example" and
choose it. The first five are the finished parts of the [tutorials](/swarf/tutorials/a-bracket/), so you can open one to
compare with your own, or change its sizes and watch the rest follow. The last four are [sample models](#sample-models):
real parts, each showing something Swarf does well. They're in the desktop app and the web app alike.

Each picture below is Swarf with the example open and its last node selected, made by the site's build as the guide's
other pictures are ([about these pictures](/swarf/#about-these-pictures)).

## A bracket

**Example: a bracket.** An 80 × 50 × 8 mm plate with its upright corners rounded, a boss with a bore through it, the
boss's top edge rounded, and a slot cut beside it. The slot's tool is shown see-through in red. Built step by step in
[the first tutorial](/swarf/tutorials/a-bracket/), by picking edges and faces.

![The bracket example: ten nodes in the graph, from the plate to the cut that makes the slot, the last selected, and the bracket in the view with the slot's tool drawn see-through in red.](../../../assets/generated/screens/bracket-finished.png)

## A link, sketched and extruded

**Example: a link, sketched and extruded.** A slot drawn as a sketch with a circle cut from one end, extruded 8 mm,
then a rounded rectangle drawn on its top face and extruded 4 mm onto it. Built in
[a link from a sketch](/swarf/tutorials/a-link-from-a-sketch/).

![The sketched link example: the outline sketch's lines and arcs listed in the graph, and the link in the view with a raised boss on top and a hole at one end, the extrude's 4 mm handle showing.](../../../assets/generated/screens/link-finished.png)

## A constrained sketch, a link

**Example: a constrained sketch, a link.** A link's outline of two lines and two arcs, held by constraints, its length
between centres a number at the top of the graph, extruded 4 mm. Change the number and the sketch follows. Built in
[a constrained sketch](/swarf/tutorials/a-constrained-sketch/).

![The constrained link example: a Number node, length, at the top, the sketch's lines, arcs and constraints listed under it, and the extruded link in the view.](../../../assets/generated/screens/constrained-link.png)

## A parametric spacer

**Example: a parametric spacer, its sizes in an inputs group.** A plate with rounded corners and a hole, whose length,
width, thickness, corner radius and hole size are numbers in a group named `inputs`, used by name everywhere. Built in
[make it parametric](/swarf/tutorials/make-it-parametric/).

![The spacer example: the inputs group's five numbers and a derived group at the top of the graph, the plate, fillet, bore and cut below, and the spacer in the view with the bore's tool drawn in red.](../../../assets/generated/screens/spacer.png)

## A plate of holes, made by a loop and a function

**Example: a plate of holes, made by a loop and a function.** A plate whose length and number of holes are parameters,
shown at the top of the graph, and a loop that calls a function, Hole, once for each hole, spreading them evenly. Built
in [patterns and programs](/swarf/tutorials/patterns-and-programs/).

![The hole plate example: the length and holes parameters above the graph, the Repeat node selected showing its last pass, and a plate with five evenly spaced holes in the view.](../../../assets/generated/screens/hole-plate.png)

## Sample models

Each of these is a part you can print as it is, or change to suit. Each picture is the sample as the palette opens it,
its last node selected.

### A Gridfinity bin

**Example: a Gridfinity bin, its size in grid units.** A storage bin for
[Gridfinity](https://gridfinity.xyz/specification/), the open modular storage system Zack Freedman designed: bins on a
42 mm grid that sit in a baseplate, or on one another. The bin is 2 units wide, 1 deep and 3 high, with one divider, a
stacking lip, holes for magnets and a label tab along the back.

![The Gridfinity bin example: the parameters units_wide, units_deep, units_high and dividers above the graph, the groups of figures and the nodes that build the bin below, the inspector showing the last, a Repeat named bin, 83.5 × 41.5 × 24.8 mm, and in the view a two-unit bin with a divider, a label shelf along the back and the stacking lip round its top.](../../../assets/generated/screens/gridfinity-bin.png)

Change it at the top of the graph. **units_wide**, **units_deep** and **units_high** are its size in grid units, and
**dividers** is how many dividers it has. In the **options** group, each of **stacking_lip**, **magnet_holes**,
**screw_holes** and **label_tab** is yes or no. The standard's own figures are in the **gridfinity** group, and the
choices it leaves to you, such as the wall's thickness, are in **design**. Its width and depth are whole units: half a
unit is refused, saying the count must be a whole number. A bin needs more than a unit of height: the floor is 7 mm up, a
whole unit, so one 1 unit high has no inside, and the inside's Loft says it can't be made. Half units of height are
fine from 1.5 up. On a low bin the label shelf is only as deep as the room between its top and the floor.

It's built as you might build it yourself, and shows Swarf's [programs](/swarf/concepts/programs-in-the-graph/) at work:

- One **function**, Outline, draws a rounded rectangle the size of the bin or of a cell, brought in by an inset at a
  height. A **straight Loft** through four of them makes a foot, and one through six makes the inside of the walls with
  the stacking lip's profile at the top.
- **If** nodes add the stacking lip, the dividers and the label tab only when you want them.
- A **Repeat** loop spreads the dividers evenly. Two more, one inside the other, put a foot under each cell of the
  grid, a pass for each row and within it a pass for each cell of the row, and cut that cell's magnet and screw holes.
- The space inside the walls is a solid of its own, which the dividers and the label shelf are cut to, so they end on
  the walls and follow the rounded corners whatever the walls' thickness.

**The figures it uses.** These come from the published standard, as these pages give them:

| What | Figure | Where it comes from |
|---|---|---|
| The grid | 42 mm a cell; a bin 0.5 mm smaller, 41.5 mm for one cell | [Loftsmith](https://loftsmith.com/guides/gridfinity-dimensions) |
| Height | 7 mm a unit, to the top of the walls | [Loftsmith](https://loftsmith.com/guides/gridfinity-dimensions) |
| The foot | from the bed up, 0.8 mm at 45°, 1.8 mm upright, 2.15 mm at 45°: 4.75 mm | [QIDI](https://qidi3d.com/blogs/print-lab/gridfinity-organizers-print-now), [Creative3DP](https://tools.creative3dp.com/tools/gridfinity-generator/) |
| Corners | 3.75 mm round the bin; 0.8 mm at the foot's bottom, 35.6 mm square | [Creative3DP](https://tools.creative3dp.com/tools/gridfinity-generator/), [buildcad.ai](https://buildcad.ai/gridfinity-generator) |
| The floor | 7 mm above the bed: the feet and a 2.25 mm bridge | [buildcad.ai](https://buildcad.ai/gridfinity-generator), [Creative3DP](https://tools.creative3dp.com/tools/gridfinity-generator/) |
| The stacking lip | from its top down, 0.7 mm at 45°, 1.8 mm upright, 1.9 mm at 45°: 4.4 mm | [Creative3DP](https://tools.creative3dp.com/tools/gridfinity-generator/), [buildcad.ai](https://buildcad.ai/gridfinity-generator) |
| Magnets and screws | magnets 6 × 2 mm; M3 screws | [Gridfinity's specification](https://gridfinity.xyz/specification/) |
| Magnet holes | 6.5 mm across and 2.4 mm deep, four a cell, 26 mm apart: 8 mm in from the cell's edges | [buildcad.ai](https://buildcad.ai/gridfinity-generator), [Creative3DP](https://tools.creative3dp.com/tools/gridfinity-generator/) |
| Screw holes | 3 mm across and 6 mm deep, where the magnets are | [buildcad.ai](https://buildcad.ai/gridfinity-generator) |

The lip's 45° top would come to a knife edge, so it's cut flat 3.8 mm above the walls, as many published bins have it.
The walls are 1.2 mm thick and the label shelf at most 12 mm deep: the standard doesn't fix these. Gridfinity is published under
the MIT licence. Swarf's bin is built from these figures alone; it copies no one's model or code.

**What Swarf says of it.** Measure gives the standard's figures on the bin itself: 83.5 × 41.5 mm across, the floor 7 mm
up, the walls' top 21 mm, the foot 35.6 mm square on the bed, the magnet holes 6.5 mm across and 26 mm apart. Stack a
second bin on the first, in a List: its feet sit 0.35 mm below the walls' top, the dividers and the label tab stopping
1.4 mm below it, at the foot of the slope under the lip, to leave them room, and [Check fit](/swarf/how-to/check-that-parts-fit/) says the two touch face to face,
each foot's lower slope on the lip's, and overlap nowhere. The
[print checks](/swarf/how-to/will-it-print/) find one thin wall: the stacking lip, which the standard makes 0.7 mm
across where it stands upright. A slicer that varies its line width can print it; if yours leaves it out, turn off
stacking_lip. Everything else prints as it stands, its slopes at 45° and the magnet holes' ceilings short bridges. It
exports to STL and 3MF as one body.

### A board mount with heat-set inserts

**Example: a board mount with heat-set inserts.** An 80 × 64 × 3 mm plate for a small circuit board, with four standoffs
6 mm high at the board's holes, 58 × 49 mm apart. Each standoff has a pocket for an M3 brass heat-set insert, so the
board's screws go into metal threads, and two countersunk holes screw the plate down.

![The board mount example: the inputs group above the plate, the standoffs' sketch, the insert pockets' Hole and the countersunk Hole, the last selected, and in the view a plate with four standoffs, each with its pocket, and two countersunk holes.](../../../assets/generated/screens/insert-mount.png)

The pockets are a [Hole](/swarf/how-to/a-screw-that-fits/#a-pocket-for-a-heat-set-insert) whose Kind is Heat-set
insert: 4 mm across and 6.7 mm deep, from CNC Kitchen's figures in the document's insert table. The standoffs are 8 mm
across, which leaves 2 mm of wall round each pocket, more than the 1.6 mm the datasheet asks for: make **standoff**
smaller than 7.2 mm and the Hole warns. For another board, change **hole_spacing_x** and **hole_spacing_y** in the
inputs to its holes' spacing, and **screw_spacing** for the plate's own screws: the standoffs, their pockets and the
countersinks move with them. The print checks find nothing to look at.

### A box with a lid that fits

**Example: a box with a lid that fits.** A 60 × 40 × 30 mm box with 2 mm walls, and a lid whose plug goes into the box's
mouth with 0.2 mm all round. The lid is drawn the way up it prints, then put on the box with
[Place against](/swarf/how-to/put-a-lid-on-a-box/), and the two are a List, **assembled**.

![The lidded box example: the inputs and derived groups, the lid group and the List assembled, selected, and in the view the box with its lid on.](../../../assets/generated/screens/lidded-box.png)

Change **clearance** in the inputs for a tighter or looser fit, and the plug follows. With **assembled** selected,
Check fit says the lid touches the box at the rim and overlaps nowhere, and the plug's sides stand the clearance inside
the walls. To print, select **box** or **lid** and export it, or export **assembled** as 3MF, which
keeps the two as separate objects. An STL of both says they meet at the rim, as an STL holds them as one mesh.

### A hinged box, put together

**Example: a hinged box, put together as an assembly.** A 60 × 40 × 25 mm box and its lid, with a hinge at each end of the
back edge and a 3 mm pin through each. The box and the lid are groups and the pin is made once; the
[Assembly](/swarf/how-to/put-parts-together/), **box**, places four parts: base, lid, pin 1 and pin 2.

Three [joints](/swarf/how-to/join-parts-so-they-move/) hold them: **hinge** holds the lid to the box by the holes through both, and the pins are
fixed in the box's holes.

Change **lid_angle** in the inputs to open and shut it: 0° is shut, and it starts at 110°. Past 180° the hinge's limit says so. **clearance** is the gap between the
knuckles, and between them and the back edges. Check fit names the parts by the names they have in the assembly. To
print, export **tray** and **lid** on their own; the pins can be 3 mm rod.

## More to come

More sample models may follow, and the [tutorials](/swarf/tutorials/a-bracket/) build the first five step by step.
