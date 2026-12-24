---
title: Coming from Onshape
description: Onshape's Part Studio and Feature list against Swarf's graph, parts against bodies, sketches, what Swarf doesn't do, and where the keys and the mouse are.
sidebar:
  order: 2
---

If you've modelled in Onshape, Swarf works much the way you're used to: sketch, extrude, fillet, and change any step
later. Swarf's own mouse is Onshape's, and many of its keys are too. This page is about what differs.

## The Feature list and the graph

An Onshape **Part Studio** keeps its features in the **Feature list**. Swarf keeps each step as a **node** in the
**graph**, the list at the top left, read top to bottom like a recipe ([the graph](/swarf/concepts/the-graph/)). One
Swarf document is one graph, much as one Part Studio is one list of features.

| In Onshape | In Swarf |
|---|---|
| A feature in the Feature list | A node in the graph, with its result beside it (a solid's volume, a sketch's area) |
| Dragging the rollback bar up to see or edit an earlier step | Selecting the node: the view shows the model as it stood there, and a new node goes in after it |
| Editing a feature in its dialog | Selecting its node and changing its arguments in the **inspector**, below the graph |
| Suppressing a feature | **Suppress** the node (**Ctrl+E**, **Cmd+E** on a Mac) |
| A feature in red | The node's error in red, in plain words with what to try; the problems list puts the cause first ([errors and warnings](/swarf/concepts/errors-and-warnings/)) |

Two things Swarf does its own way:

- **A node says what it works on.** A Fillet names the solid it rounds, a Cut its target and its tool. Insert a step
  early and Swarf says which later nodes now use it, by name, with a button to put each back; delete a step others
  use and it asks first.
- **Edges and faces are kept as selectors**, rules such as "the top edges of plate", each remembering what it selected
  when you picked it. If an earlier change makes one pick something quite different, the node says so with a warning
  ([picking and selectors](/swarf/concepts/picking-and-selectors/)).

## Parts and bodies

A Part Studio can make several **parts**, listed in its Parts list. In Swarf each is a **body**: one solid of what the
view draws, with its own colour and an eye in the sidebar to hide it in the view. Exported as 3MF, each body is its own
object, named after its node, so name the nodes that make your parts. To keep each part's steps together, put them in
a **group** (`base`, `lid`; [names and groups](/swarf/concepts/names-and-groups/)).

Onshape's **New**, **Add**, **Remove** and **Intersect** on an Extrude are Swarf's **Result**: **New solid**, **Join**,
**Cut** or **Intersect**, with the **Target** it joins to or cuts from. Revolve, Loft, Sweep, Thicken and the patterns
have it too ([new solid, join, cut and intersect](/swarf/concepts/new-solid-join-cut-intersect/)). Onshape's Boolean
feature is Swarf's separate **Join**, **Cut** and **Intersect** nodes.

## Variables

Onshape's **variables** (`#wall`) are **Number** nodes in Swarf: name one `wall`, and any argument can say `wall`, or a
sum such as `wall * 2 + 1 mm`, with no `#`. Mark top-level numbers as **parameters of the graph** to list them in a
strip above it. Many makers gather them in an `inputs` group at the top
([the inputs and derived habit](/swarf/concepts/names-and-groups/#the-inputs-and-derived-habit)).

## Sketches

Drawing works much as in Onshape: lines, rectangles, circles, arcs and splines, constraints and dimensions, and
**Finish** when you're done. The differences:

- **Every sketch is a node**, and so is everything in it: each line, constraint and dimension, listed under the sketch
  when you expand it. Name a dimension (`width`) and later nodes can use it as `base.width`.
- **Free geometry is drawn lighter and in blue, held geometry heavy**, as Onshape draws under-defined lines blue and
  defined ones black. Swarf also **counts what's free**: the bar above the view says **2 free** or **Fully
  constrained**, and clicking it selects what can still move, with arrows showing which ways
  ([what's free](/swarf/concepts/sketches/#degrees-of-freedom-whats-free)). A sketch that isn't fully constrained still
  works, but its node warns.
- Onshape's **Use** is Swarf's **Model edge**: an edge of the model seen on the sketch's plane and held there.
- **Sketch here** (**Shift+S** with a flat face picked, Onshape's key) starts a sketch on that face.

## Features by other names

Type Onshape's word in the palette and it finds Swarf's, saying which word it matched: "use" finds **Model edge**,
"variable" **Number**, "linear pattern" **Pattern in a line**, "circular pattern" **Pattern round a circle**. Onshape's
**Hole** is Swarf's **Hole**, with screw sizes, counterbores, countersinks, real threads, pockets for heat-set inserts
and nut traps ([holes for screws](/swarf/how-to/make-holes-for-screws/)). Onshape's **Transform** is Swarf's **Move**,
**Rotate** and **Scale**; **Move in the view** gives a **triad** of arrows, squares and rings to drag.

## What Swarf doesn't do

[What Swarf isn't (yet)](/swarf/about/what-swarf-isnt-yet/) has the whole list, with why and when for each.

Swarf is for designing things you'll 3D print, cut or machine. Several things Onshape does, it doesn't:

- **Mates that close a loop.** A [Joint](/swarf/how-to/join-parts-so-they-move/) is Onshape's mate, and a Joint frame its mate
  connector, but joints that close a loop, such as a four-bar linkage, are refused until Kerf has a solver for them.
- **Drawings**, with views and dimensions for a workshop. Swarf exports outlines for a laser as SVG or DXF, not
  drawings.
- **Configurations** of one part. For now, change its numbers, or make a
  [function](/swarf/concepts/programs-in-the-graph/#functions) with inputs and call it for each size.
- **Sheet metal:** no flanges, bends or flat patterns.
- **Versions, branches and editing together.** A Swarf document is a `.swarf` file on your own computer; undo, saving
  and your own copies are its history. The desktop app needs no account; the web app asks you to sign in.
- **FeatureScript.** Swarf's graph is a program of its own: [loops, conditions and
  functions](/swarf/concepts/programs-in-the-graph/), and it exports as C# code.

Swarf also runs in a browser, as Onshape does (by invitation while it's in beta), and your files stay on your computer
there too.

## Keys and the mouse

**Swarf's own mouse is Onshape's**: a right drag orbits, a middle drag pans, the wheel rolled forward zooms in, and a
still right click opens the menu. The first time Swarf starts it asks which CAD program you're used to; answer
**Onshape** and it sets the mouse and the keys as in Onshape. **Keys and navigation…** in the palette changes either.

- **The mouse:** [Navigation as in Onshape, Tinkercad and Shapr3D](/swarf/reference/navigation/) is the same as Swarf's
  own, kept under Onshape's name so you can find it; a right drag with Ctrl (or Shift) pans too.
- **The keys:** many of [Swarf's own](/swarf/reference/shortcuts/) are Onshape's already: **Shift+S** Sketch,
  **Shift+E** Extrude, **Shift+W** Revolve, **Shift+F** Fillet, **Shift+1** to **Shift+7** for the views, **N** to look
  square at a face, **Shift+X** for a section, and in a sketch **Q** for construction, **X** to extend, **H**, **V** and
  **E** for horizontal, vertical and equal. [Keys as in Onshape](/swarf/reference/key-sets/onshape/) changes the rest
  that differ, such as **Y** to hide, **[** to measure, **M** to trim and **T** for tangent in a sketch.

## Bringing your parts across

Export a part from Onshape as STEP and import it into Swarf: it comes in as solids you can cut, fillet and measure, but
**its Feature list doesn't come with it**. [Bring a part across as
STEP](/swarf/how-to/bring-a-part-across-as-step/#from-onshape) says how.

Fusion, Onshape, SOLIDWORKS, FreeCAD and the other programs named here are trademarks of their owners; Swarf isn't
connected with them.
