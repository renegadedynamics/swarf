---
title: Coming from Fusion
description: Fusion's timeline, components and sketches against Swarf's graph, bodies and sketches, what Swarf doesn't do, and where the keys and the mouse are.
sidebar:
  order: 1
---

If you've modelled in Fusion, most of Swarf will feel familiar: you sketch, extrude, fillet and cut, and every step
can be changed later. This page is about what differs, in ideas, in words and in keys.

## The timeline and the graph

Fusion records each feature on the **timeline** along the bottom of the window. Swarf records each step as a **node**
in the **graph**, shown as a list at the top left, read top to bottom like a recipe
([the graph](/swarf/concepts/the-graph/)). A node shows its result beside it: a solid's volume, a sketch's area, a
number.

| In Fusion | In Swarf |
|---|---|
| A feature on the timeline | A node in the graph |
| Dragging the timeline's marker back to see or edit an earlier step | Selecting the node: the view shows the model as it stood there, and a new node goes in after it |
| Editing a feature (double-click it on the timeline) | Selecting its node and changing its arguments in the **inspector**, below the graph |
| Suppressing a feature | **Suppress** the node (**Ctrl+E**, **Cmd+E** on a Mac): the model is worked out without it, nothing lost |
| A feature that fails, marked on the timeline | The node shows its error in red, in plain words with what to try; the problems list under the view puts the cause first, with the nodes waiting on it folded under it ([errors and warnings](/swarf/concepts/errors-and-warnings/)) |
| The browser (the tree of components, bodies and sketches) | The graph again, as one list of steps, with groups for parts; the bodies a result holds are listed in the sidebar, each with its eye |

Two things Swarf does its own way:

- **A node says what it works on.** A Fillet names the solid it rounds, a Cut its target and its tool. Insert a step
  early and Swarf says, by name, which later nodes now use it, with a button to put each back. Delete a step others use
  and it asks first.
- **Edges and faces are kept as selectors**, rules such as "the top edges of plate", each remembering what it selected
  when you picked it. If an earlier change makes a selector pick something quite different, the node says so with a
  warning ([picking and selectors](/swarf/concepts/picking-and-selectors/)).

## Components, bodies and groups

In Fusion a **body** is a solid, and a **component** holds bodies, sketches and an origin of its own, with joints
between components. Swarf has bodies and no components:

- A **body** is one solid of what the view draws. A graph can make several (a lid and a base), each with its own colour
  and an eye to hide it in the view. Exported as 3MF, each body is its own object, named after its node.
- What a component does for organising, a **group** does in Swarf: nodes put together under a name, such as `base` and
  `lid`, each holding the steps of one part ([names and groups](/swarf/concepts/names-and-groups/)). A group has no
  origin of its own. Joints are between the [parts of an assembly](/swarf/how-to/join-parts-so-they-move/), not between groups.

Fusion's **Join**, **Cut**, **Intersect** and **New Body** on an Extrude are Swarf's **Result** on an Extrude, a
Revolve, a Loft, a Sweep, a Thicken and the patterns: **New solid**, **Join**, **Cut** or **Intersect**, with the
**Target** it joins to or cuts from ([new solid, join, cut and
intersect](/swarf/concepts/new-solid-join-cut-intersect/)). Fusion's **Combine** is Swarf's separate **Join**, **Cut**
and **Intersect** nodes. There's no New Component.

## Parameters

Fusion's **user parameters** (the Change Parameters dialog) are **Number** nodes in Swarf: name one `wall`, and any
argument can say `wall` or `wall * 2 + 1 mm`. Mark top-level numbers as **parameters of the graph** to list them in a
strip above it for quick changes. Many makers gather them in an `inputs` group at the top
([the inputs and derived habit](/swarf/concepts/names-and-groups/#the-inputs-and-derived-habit)). Units come with the
number: `2 in` stays `2 in`.

## Sketches

Drawing a sketch works much as in Fusion: lines, rectangles, circles, arcs and splines, constraints and dimensions,
then **Finish**. The differences:

- **Every sketch is a node**, and so is everything in it: each line, constraint and dimension, listed under the sketch
  when you expand it. A dimension you name (`width`) can be used by later nodes as `base.width`.
- **Free geometry is drawn lighter and in blue, held geometry heavy**, much as Fusion draws free lines blue and held
  ones black. Swarf also **counts what's free**: the bar above the view says **2 free** or **Fully constrained**, and
  clicking it selects what can still move, with arrows showing which ways
  ([what's free](/swarf/concepts/sketches/#degrees-of-freedom-whats-free)). A sketch that isn't fully constrained
  still works, but its node warns, so it can't slide into another shape unnoticed.
- Fusion's **Project** is Swarf's **Model edge**: an edge of the model seen on the sketch's plane and held there.
- **Sketch here** (**Shift+S** with a flat face picked) starts a sketch on that face.

## Features by other names

The palette finds Swarf's word when you type Fusion's: "press pull" finds **Extrude**, "combine" **Join**, "project"
**Model edge**, "user parameter" **Number** and "rectangular pattern" **Pattern in a line**, and the row says which word
it matched. A few to know:

- Fusion's **Hole** is Swarf's **Hole**, with screw sizes from a table, counterbores, countersinks, real threads,
  pockets for heat-set inserts and nut traps ([holes for screws](/swarf/how-to/make-holes-for-screws/)).
- Fusion's **Rectangular Pattern** and **Circular Pattern** are **Pattern in a line** and **Pattern round a circle**.
- Fusion's **Move/Copy** is **Move** (and **Rotate**); **Move in the view** gives the **triad** of arrows, squares and
  rings to drag.
- Pulling a face out is an **Extrude** of faces you pick, joined to the solid.

## What Swarf doesn't do

[What Swarf isn't (yet)](/swarf/about/what-swarf-isnt-yet/) has the whole list, with why and when for each.

Swarf is for designing things you'll 3D print, cut or machine. Several things Fusion does, it doesn't:

- **Linkages and motion studies.** Parts in an assembly [join](/swarf/how-to/join-parts-so-they-move/) much as Fusion's components do
  (rigid, revolute, slider, cylindrical, planar, ball), but joints that close a loop are refused until Kerf has a solver for them.
- **2D drawings** with views and dimensions for a workshop. Swarf exports outlines for a laser as SVG or DXF, but not
  drawings.
- **Sheet metal:** no flanges, bends or flat patterns.
- **CAM, simulation, rendering and sculpting** (Fusion's Form): Swarf leaves these out on purpose. Export STL or 3MF
  for your slicer, or STEP for a CAM program.
- **A design without history.** Fusion can stop capturing history; in Swarf every step is a node, always.
- **The cloud.** Swarf's files are `.swarf` files on your own computer. The desktop app needs no account; the web app
  asks you to sign in. There are no shared versions or comments on a design.

## Keys and the mouse

The first time Swarf starts it asks which CAD program you're used to; answer **Fusion** and it sets both the mouse and
the keys as in Fusion. You can change either later with **Keys and navigation…** in the palette.

- **The mouse:** [Navigation as in Fusion](/swarf/reference/navigation/): Shift with a middle drag orbits, a middle drag
  pans.
- **The keys:** [Keys as in Fusion](/swarf/reference/key-sets/fusion/) lists the few that differ from [Swarf's
  own](/swarf/reference/shortcuts/): **F** for Fillet, **F6** to fit (on the desktop; a browser keeps F6, so there a
  double click of the middle button fits, as in Fusion), and in a sketch **X** for construction and **P** for Model
  edge. Many of Swarf's own are Fusion's already: **E** Extrude, **H** Hole, **M** Move, **L**, **R** and **C** in a
  sketch, **D** for a dimension, **I** to measure, **S** for the palette.

## Bringing your parts across

Export a part from Fusion as STEP and import it into Swarf: it comes in as solids you can cut, fillet and measure, but
**its timeline doesn't come with it**. [Bring a part across as
STEP](/swarf/how-to/bring-a-part-across-as-step/#from-fusion) says how.

Fusion, Onshape, SOLIDWORKS, FreeCAD and the other programs named here are trademarks of their owners; Swarf isn't
connected with them.
