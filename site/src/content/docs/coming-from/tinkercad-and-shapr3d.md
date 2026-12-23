---
title: Coming from Tinkercad or Shapr3D
description: Tinkercad's shapes, holes and groups, and Shapr3D's direct modelling, against Swarf's graph of steps; what Swarf doesn't do, and where the keys and the mouse are.
sidebar:
  order: 5
---

Tinkercad and Shapr3D are quick ways to make a part: drop shapes and group them, or push and pull faces. Swarf works
differently: it keeps **every step** you take, so you can go back and change any of them later ("make it 5 mm wider")
and everything after it follows. That takes a little more thought at the start, and pays back the first time a part
doesn't quite fit.

## Steps, not just shapes

In Tinkercad what you see is the shapes as they stand now. In Swarf the model is a **graph** of **nodes**, the list at
the top left, each one a step: a box, a cylinder, a cut, a fillet, read top to bottom like a recipe
([the graph](/swarf/concepts/the-graph/)). Select a node and the view shows the model as it stood there; change its
sizes in the **inspector** below the graph and everything after it is worked out again.

A first part, the Tinkercad way round:

| In Tinkercad | In Swarf |
|---|---|
| Drag a box onto the workplane | Add a **Box** from the palette (**Ctrl+K**, **Cmd+K** on a Mac, then type "box"). It stands on the XY plane, centred, as a part on a printer's bed |
| Type its size on the shape, or drag its handles | Type its sizes in the inspector, or drag its handles in the view |
| Move it with the arrows, or drag it | **Move in the view** gives a **triad** of arrows, squares and rings to drag; or a **Move** node with exact distances |
| A shape set to **Hole**, grouped with a solid | A **Cut** node: a **Target** (the solid) and a **Tool** (the shape to take away) |
| Group two solids | A **Join** node |
| Ungroup | Select the Join or Cut and change it, or delete it: the shapes before it are still there |

**A Swarf group is something else.** In Tinkercad, grouping joins shapes into one. In Swarf a **group** only keeps nodes
together under a name, such as `lid`, and changes no shape ([names and groups](/swarf/concepts/names-and-groups/)). To
combine solids, use **Join**.

Swarf has no panel of shapes to drag in: a part starts from the palette, or more often from a **sketch**, a flat shape
you draw and then **Extrude** into a solid ([sketches](/swarf/concepts/sketches/)). The first tutorial,
[a bracket](/swarf/tutorials/a-bracket/), takes about fifteen minutes and shows the whole way.

Tinkercad's **Codeblocks** build shapes with loops and numbers; Swarf's graph can too, with
[loops, conditions and functions](/swarf/concepts/programs-in-the-graph/).

## Direct modelling and history: Shapr3D

Shapr3D lets you push and pull a part's faces directly, and keeps a history of the steps too. Swarf always keeps
the history: every change is a node. Pulling a face out is an **Extrude** of the faces you pick, joined to the solid;
dragging the arrow in the view changes its distance. A fillet, a shell or a hole is a node of its own, which you can
select later and change.

Shapr3D's sketches and Swarf's are close: lines, rectangles, circles and arcs, with constraints and dimensions. Swarf
counts what's still free in a sketch (**2 free**, or **Fully constrained**) and warns until nothing is, so a sketch
can't slide into another shape when you change a size later
([what's free](/swarf/concepts/sketches/#degrees-of-freedom-whats-free)).

## What Swarf adds for makers

- **Sizes with names.** Name a number `wall`, use it everywhere, and change it once ([make it
  parametric](/swarf/tutorials/make-it-parametric/)).
- **Holes for real screws:** counterbores, countersinks, real threads, pockets for heat-set inserts and nut traps, sized
  from a table ([holes for screws](/swarf/how-to/make-holes-for-screws/)).
- **Checks before you print:** [will it print](/swarf/how-to/will-it-print/) (overhangs, thin walls, the bed) and [do
  the parts fit](/swarf/how-to/check-that-parts-fit/).
- **Exports** as 3MF or STL for your slicer, or straight into it with **Open in slicer** (on the desktop), and as STEP,
  SVG or DXF ([exporting](/swarf/how-to/export-for-3d-printing-and-other-cad/)).

## What Swarf doesn't do

[What Swarf isn't (yet)](/swarf/about/what-swarf-isnt-yet/) has the whole list, with why and when for each.

- **Dropping shapes and dragging them** as Tinkercad starts a part. Swarf starts from the palette and from sketches.
- **Joints**, and **2D drawings** for a workshop. Parts can be [put together in an assembly](/swarf/how-to/put-parts-together/)
  and checked for fit, but nothing moves. Joints are planned.
- **Sculpting, rendering and simulation**: Swarf leaves these out on purpose.
- **Tinkercad's other worlds** (circuits, bricks, classroom sharing) and **Shapr3D's Apple Pencil drawing**. Swarf runs
  on Windows, macOS and Linux, and in a browser (by invitation while it's in beta); it isn't made for a tablet.

## Keys and the mouse

The first time Swarf starts it asks which CAD program you're used to; answer **Tinkercad or Shapr3D** and it sets the
mouse [as in Onshape, Tinkercad and Shapr3D](/swarf/reference/navigation/): a right drag orbits, a middle drag (or a
right drag with **Shift**) pans, and the wheel zooms. That's Swarf's own mouse too. There's no key set for either
program: [Swarf's own keys](/swarf/reference/shortcuts/) are much like Shapr3D's, such as **E** Extrude and **M** Move,
and in a sketch **L** line, **R** rectangle, **C** circle, **A** arc, **T** trim and **O** offset. On a Mac it also asks
whether you use a trackpad: then two fingers orbit, with **Shift** they pan, and a pinch zooms.

## Bringing your parts across

- **From Tinkercad:** Tinkercad exports meshes. Export your design as STL and import it in Swarf with **Import…**: it
  comes in as a **mesh**, which you can see, place and measure, and a closed one is cut, joined and drilled as the solid
  it bounds; **Mesh to solid** makes that solid a node of its own, to fillet. Swarf asks the STL's unit, as an STL doesn't say it: it's usually millimetres, and Swarf shows the
  part's size in each unit, so check it against your part. OBJ isn't read. See
  [importing](/swarf/how-to/importing/#stl-a-mesh-cut-and-joined-as-its-solid).
- **From Shapr3D:** export the part as STEP, where your plan allows, and import it in Swarf: it comes in as solids you
  can cut, fillet and measure, but **its history doesn't come with it**. [Bring a part across as
  STEP](/swarf/how-to/bring-a-part-across-as-step/) says how to import one.

Fusion, Onshape, SOLIDWORKS, FreeCAD and the other programs named here are trademarks of their owners; Swarf isn't
connected with them.
