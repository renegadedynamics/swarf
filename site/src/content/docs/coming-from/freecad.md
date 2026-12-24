---
title: Coming from FreeCAD
description: FreeCAD's tree, Bodies, workbenches and Sketcher against Swarf's graph, bodies and sketches, what Swarf doesn't do, and FreeCAD's keys, sequences included.
sidebar:
  order: 4
---

If you've modelled in FreeCAD's PartDesign, Swarf will feel familiar: a sketch, a Pad, a Pocket, a Fillet, each step
changeable later. Swarf is open source too. This page is about what differs, in ideas, in words and in keys.

## The tree and the graph

FreeCAD lists a model's features in the **tree** of the Model tab. Swarf keeps each step as a **node** in the
**graph**, the list at the top left, read top to bottom like a recipe ([the graph](/swarf/concepts/the-graph/)). Each
node shows its result beside it: a solid's volume, a sketch's area, a number.

| In FreeCAD | In Swarf |
|---|---|
| A feature in the tree | A node in the graph |
| Setting an earlier feature as the Tip, to work from there | Selecting the node: the view shows the model as it stood there, and a new node goes in after it |
| Editing a feature in its task panel, or its properties in the property editor | Selecting its node and changing its arguments in the **inspector**, below the graph |
| A feature that failed, marked in the tree, and the report view | The node's error in red, in plain words with what to try; the problems list puts the cause first ([errors and warnings](/swarf/concepts/errors-and-warnings/)) |
| A feature you don't want for now | **Suppress** the node (**Ctrl+E**, **Cmd+E** on a Mac): the model is worked out without it, nothing lost |

## A body is a different thing

The same word means two things, so it's worth knowing:

- A FreeCAD **Body** (PartDesign's) is a container of features that together make one solid.
- A Swarf **body** is one solid of what the view draws. A graph can make several (a lid and a base), each with its own
  colour and an eye in the sidebar to hide it in the view; exported as 3MF, each is its own object.

What a PartDesign Body does to keep one part's steps together, a **group** does in Swarf: nodes under a name, such as
`base` and `lid` ([names and groups](/swarf/concepts/names-and-groups/)).

## No workbenches

Swarf has no workbenches and no modes to switch between. Everything is in one **palette** (**Ctrl+K**, **Cmd+K** on a
Mac, or **S** in the view; with Keys as in FreeCAD, **Space** hides or shows what's picked instead): type a few letters
and press **Enter**. It knows FreeCAD's words and says which it matched: "pad" and "pocket" find **Extrude**, "groove"
**Revolve**, "external geometry" **Model edge**, "datum plane" the planes, "polar pattern" **Pattern round a circle**.

- **Pad** and **Pocket** are one **Extrude**, whose **Result** is **New solid**, **Join**, **Cut** or **Intersect**,
  with the **Target** it joins to or cuts from. **Revolution** and **Groove** are one **Revolve** the same way ([new
  solid, join, cut and intersect](/swarf/concepts/new-solid-join-cut-intersect/)).
- The Part workbench's primitives and Booleans are Swarf's **Box**, **Cylinder**, **Sphere**, **Cone**, **Torus** and
  **Wedge**, and its **Join**, **Cut** and **Intersect** nodes. They sit in the same graph as the features: there's no
  line between PartDesign and Part.
- **Hole** has screw sizes from a table, counterbores, countersinks, real threads, pockets for heat-set inserts and nut
  traps ([holes for screws](/swarf/how-to/make-holes-for-screws/)).
- **Datum planes** and **datum lines** are [planes and axes](/swarf/concepts/planes-and-axes/): an offset plane, a
  face's plane, a plane between two faces, an edge's axis and more. A sketch's **Plane** is where FreeCAD would attach
  it.

## Faces and edges by rule, not by number

FreeCAD refers to a solid's faces and edges by number (`Face6`, `Edge7`). After a change earlier in the model, a
number can come to mean another face: the topological naming problem, which FreeCAD 1.0 does much to ease. Swarf never
keeps a number: it keeps a **selector**, a rule such as "the top edges of plate", and remembers what that selected when
you picked it. If an earlier change makes it select something quite different, the node says so with a warning
([picking and selectors](/swarf/concepts/picking-and-selectors/)).

Swarf also says what each node works on. Insert a step early and Swarf names the later nodes that now use it, with a
button to put each back; delete a step others use and it asks first.

## Spreadsheets and expressions

A FreeCAD **spreadsheet** of sizes is a **group** of **Number** nodes in Swarf, often called `inputs`, at the top of the
graph ([the inputs and derived habit](/swarf/concepts/names-and-groups/#the-inputs-and-derived-habit)). Where FreeCAD's
expression says `Spreadsheet.wall`, Swarf's says `inputs.wall`; any argument takes a sum, such as `inputs.wall * 2 + 1
mm`. A number keeps its unit: `2 in` stays `2 in`. Mark top-level numbers as **parameters of the graph** to list them in
a strip above it.

## Sketches

Drawing works much as in the Sketcher: lines, rectangles, circles, arcs, ellipses and splines, constraints and
dimensions, and **Finish** (or **Esc**) to leave the sketch. The differences:

- **Every sketch is a node**, and so is everything in it: each line, constraint and dimension, listed under the sketch
  when you expand it. Name a dimension (`width`) and later nodes can use it as `base.width`.
- **What's free is counted**, as the Sketcher's solver messages count degrees of freedom: the bar above the view says
  **2 free** or **Fully constrained**, and clicking it selects what can still move, with arrows showing which ways.
  Free geometry is drawn lighter and in blue, held geometry heavy
  ([what's free](/swarf/concepts/sketches/#degrees-of-freedom-whats-free)). A sketch that isn't fully constrained still
  works, but its node warns.
- Constraints that clash are the sketch's error, each drawn red; one that adds nothing (redundant) is a warning.
- **External geometry** is Swarf's **Model edge**: an edge of the model seen on the sketch's plane and held there.
- Swarf works out a sketch's faces itself, and says why where it can't (ends that nearly meet, lines that cross).

## What Swarf doesn't do

[What Swarf isn't (yet)](/swarf/about/what-swarf-isnt-yet/) has the whole list, with why and when for each.

Swarf is for designing things you'll 3D print, cut or machine. Several things FreeCAD does, it doesn't:

- **Linkages.** Parts in an assembly [join](/swarf/how-to/join-parts-so-they-move/) much as in FreeCAD's Assembly workbench, but
  joints that close a loop, such as a four-bar linkage, are refused until Kerf has a solver for them.
- **TechDraw drawings**, with views and dimensions. Swarf exports outlines for a laser as SVG or DXF, not drawings.
- **Sheet metal.**
- **FEM, CAM, architecture and the other workbenches**: Swarf leaves out simulation and CAM on purpose. Export STL or
  3MF for your slicer, or STEP for a CAM program.
- **Python macros.** Swarf's graph is a program of its own, with [loops, conditions and
  functions](/swarf/concepts/programs-in-the-graph/), and it exports as C# code.

## Keys and the mouse

The first time Swarf starts it asks which CAD program you're used to; answer **FreeCAD** and it sets both the mouse and
the keys as in FreeCAD. **Keys and navigation…** in the palette changes either later.

- **The mouse:** [Navigation as in FreeCAD (CAD navigation)](/swarf/reference/navigation/): hold the middle button and
  press the left or the right to orbit, and drag with the middle to pan.
- **The keys:** [Keys as in FreeCAD](/swarf/reference/key-sets/freecad/) gives **0** to **6** for the standard views,
  **Space** to hide or show what's picked, and in a sketch FreeCAD's constraint letters, **C**, **P**, **N**, **T** and
  **S**. **H**, **V**, **E** and **D** (horizontal, vertical, equal and a dimension) are [Swarf's
  own](/swarf/reference/shortcuts/) already.

### FreeCAD's two-key sequences

Swarf has no two-key sequences, such as FreeCAD's **V**, **F**. Each one you'd use most has a single key:

| In FreeCAD | In Swarf, with Keys as in FreeCAD | With Swarf's own keys |
|---|---|---|
| **V**, **F**: fit everything | **F** | **F** |
| **V**, **S**: fit the selection | **/** | **/** |
| **V**, **O** or **V**, **P**: orthographic or perspective | the palette (**5** is the bottom view) | **5** |
| **G**, **L**: a line | **L** | **L** |
| **G**, **R**: a rectangle | **R** | **R** |
| **G**, **C**: a circle | **Shift+C** (**C** is Coincident) | **C** |
| **G**, **A**: an arc | **A** | **A** |
| **G**, **T**: trim | the palette (**T** is Tangent) | **T** |

## Bringing your parts across

Import the `.FCStd` itself (**Import…** in the palette, or drop it on the window): each solid FreeCAD shows comes in as
a body named by its label, which you can cut, fillet and measure, but **its tree of features doesn't come with it**.
Hidden shapes, links and what isn't a solid are left out and named. [Importing](/swarf/how-to/importing/#freecad-its-final-shapes)
says what comes in; [bring a part across as STEP](/swarf/how-to/bring-a-part-across-as-step/#from-freecad) is the other
way, for only what you select.

Fusion, Onshape, SOLIDWORKS, FreeCAD and the other programs named here are trademarks of their owners; Swarf isn't
connected with them.
