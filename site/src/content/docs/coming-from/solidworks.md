---
title: Coming from SOLIDWORKS
description: SOLIDWORKS's FeatureManager design tree against Swarf's graph, multibody parts against bodies, sketches, what Swarf doesn't do, and where the keys and the mouse are.
sidebar:
  order: 3
---

If you've modelled parts in SOLIDWORKS, Swarf's way of working is the one you know: sketch, extrude, cut, fillet, and
change any step later. This page is about what differs, in ideas, in words, in which way is up, and in keys.

## The design tree and the graph

SOLIDWORKS keeps a part's features in the **FeatureManager design tree**. Swarf keeps each step as a **node** in the
**graph**, the list at the top left, read top to bottom like a recipe ([the graph](/swarf/concepts/the-graph/)). Each
node shows its result beside it: a solid's volume, a sketch's area, a number.

| In SOLIDWORKS | In Swarf |
|---|---|
| A feature in the design tree | A node in the graph |
| Dragging the rollback bar up to see or edit an earlier step | Selecting the node: the view shows the model as it stood there, and a new node goes in after it |
| Edit Feature, in the PropertyManager | Selecting its node and changing its arguments in the **inspector**, below the graph |
| Suppress | **Suppress** the node (**Ctrl+E**, **Cmd+E** on a Mac) |
| What's Wrong, and a feature's error mark | The node's error in red, in plain words with what to try; the problems list puts the cause first, with the nodes waiting on it folded under it ([errors and warnings](/swarf/concepts/errors-and-warnings/)) |

Two things Swarf does its own way:

- **A node says what it works on.** A Fillet names the solid it rounds, a Cut its target and its tool. Insert a step
  early and Swarf says, by name, which later nodes now use it, with a button to put each back; delete a step others
  use and it asks first.
- **Edges and faces are kept as selectors**, rules such as "the top edges of plate", each remembering what it selected
  when you picked it. If an earlier change makes one pick something quite different, the node says so with a warning
  ([picking and selectors](/swarf/concepts/picking-and-selectors/)).

## Bodies, and Boss and Cut

A SOLIDWORKS part can hold several solid bodies. In Swarf each is a **body**: one solid of what the view draws, with
its own colour and an eye in the sidebar to hide it in the view. Exported as 3MF, each body is its own object, named
after its node. To keep each part's steps together, put them in a **group** (`base`, `lid`;
[names and groups](/swarf/concepts/names-and-groups/)).

SOLIDWORKS has a Boss-Extrude and a Cut-Extrude, a Revolved Boss and a Revolved Cut. Swarf has one **Extrude** and one
**Revolve**, each with a **Result**: **New solid**, **Join**, **Cut** or **Intersect**, and the **Target** it joins to
or cuts from ([new solid, join, cut and intersect](/swarf/concepts/new-solid-join-cut-intersect/)). Loft, Sweep, Thicken
and the patterns have it too. SOLIDWORKS's Combine is Swarf's separate **Join**, **Cut** and **Intersect** nodes.

## Which way is up

**Swarf is Z up**, as a 3D printer is: the ground is its XY plane. SOLIDWORKS is Y up: its Top plane, the ground, is its
XZ plane, and its Front plane faces +Z. So Swarf's **Front view** looks along +Y, with Z up the screen, and what you'd
sketch on SOLIDWORKS's Top plane you sketch on Swarf's XY. A part brought across as STEP keeps its coordinates, so its
top faces Swarf's +Y and it may come in lying on its back: [Rotate](/swarf/reference/operations/placing/op-rotate/) it,
or, for printing, choose the face to put on the bed.

## Equations and global variables

SOLIDWORKS's **global variables** and **equations** are **Number** nodes in Swarf: name one `wall`, and any argument can
say `wall` or `wall * 2 + 1 mm`. Mark top-level numbers as **parameters of the graph** to list them in a strip above it.
Many makers gather them in an `inputs` group at the top ([the inputs and derived
habit](/swarf/concepts/names-and-groups/#the-inputs-and-derived-habit)). A number keeps its unit: `2 in` stays `2 in` in
a millimetre document.

## Sketches

Drawing works much as in SOLIDWORKS: lines, rectangles, circles, arcs and splines, relations (Swarf says
**constraints**) and dimensions, and **Finish** to leave the sketch. The differences:

- **Every sketch is a node**, and so is everything in it: each line, constraint and dimension, listed under the sketch
  when you expand it. Name a dimension (`width`) and later nodes can use it as `base.width`.
- **Free geometry is drawn lighter and in blue, held geometry heavy**, much as SOLIDWORKS draws under-defined lines blue
  and fully defined ones black. Where SOLIDWORKS's status bar says Under Defined, Swarf **counts what's free**: the bar
  above the view says **2 free** or **Fully constrained**, and clicking it selects what can still move, with arrows
  showing which ways ([what's free](/swarf/concepts/sketches/#degrees-of-freedom-whats-free)). A sketch that isn't fully
  constrained still works, but its node warns.
- Constraints that clash are the sketch's error, each drawn red; one that adds nothing is a warning.
- **Convert Entities** is Swarf's **Model edge**: an edge of the model seen on the sketch's plane and held there.
- **Sketch here** (**Shift+S** with a flat face picked) starts a sketch on that face.

## Features by other names

Type SOLIDWORKS's word in the palette and it finds Swarf's, saying which word it matched: "boss" or "extrude cut" finds
**Extrude**, "convert entities" **Model edge**, "curve driven pattern" **Pattern along a path**, "offset entities"
**Offset**. The **Hole Wizard** is Swarf's **Hole**: screw sizes from a table (metric and imperial), counterbores,
countersinks, real threads, pockets for heat-set inserts and nut traps ([holes for
screws](/swarf/how-to/make-holes-for-screws/)). **Move/Copy Body** is **Move** and **Rotate**; **Move in the view**
gives a **triad** of arrows, squares and rings to drag.

## What Swarf doesn't do

[What Swarf isn't (yet)](/swarf/about/what-swarf-isnt-yet/) has the whole list, with why and when for each.

Swarf is for designing things you'll 3D print, cut or machine. Several things SOLIDWORKS does, it doesn't:

- **Mates.** One [Joint](/swarf/how-to/join-parts-so-they-move/) holds two parts and says what is left to move, where SolidWorks takes
  several mates. Joints that close a loop, such as a four-bar linkage, are refused until Kerf has a solver for them.
- **Drawings**, with views, dimensions and tolerances for a workshop. Swarf exports outlines for a laser as SVG or DXF,
  not drawings.
- **Configurations and design tables.** For now, change the part's numbers, or make a
  [function](/swarf/concepts/programs-in-the-graph/#functions) with inputs and call it for each size.
- **Sheet metal and weldments.**
- **Simulation, rendering and CAM**: Swarf leaves these out on purpose. Export STL or 3MF for your slicer, or STEP for a
  CAM program.

Swarf runs on Windows, macOS and Linux, and in a browser (by invitation while it's in beta), and it's free and open
source.

## Keys and the mouse

The first time Swarf starts it asks which CAD program you're used to; answer **SOLIDWORKS** and it sets both the mouse
and the keys as in SOLIDWORKS. **Keys and navigation…** in the palette changes either later.

- **The mouse:** [Navigation as in SOLIDWORKS](/swarf/reference/navigation/): a middle drag orbits, Ctrl with it pans,
  Shift with it zooms, Alt with it rolls, and the wheel rolled forward zooms out.
- **The keys:** many of [Swarf's own](/swarf/reference/shortcuts/) are SOLIDWORKS's already: **S** opens the palette, as
  SOLIDWORKS's S opens its shortcut bar; **Enter** in the view repeats the last command; **F** fits, **Z** and
  **Shift+Z** zoom, the arrows turn the view 15° (**Shift** for 90°), and **Alt+Left** and **Alt+Right** roll it.
  [Keys as in SOLIDWORKS](/swarf/reference/key-sets/solidworks/) adds **Ctrl+1** to **Ctrl+8** for the standard views
  and looking square at a face (on the desktop; a browser keeps those keys, so there use **Shift+1** to **Shift+7** and
  **N**), and **Space** to choose a view.

## Bringing your parts across

Save a part from SOLIDWORKS as STEP and import it into Swarf: it comes in as solids you can cut, fillet and measure, but
**its design tree doesn't come with it**. [Bring a part across as
STEP](/swarf/how-to/bring-a-part-across-as-step/#from-solidworks) says how.

Fusion, Onshape, SOLIDWORKS, FreeCAD and the other programs named here are trademarks of their owners; Swarf isn't
connected with them.
