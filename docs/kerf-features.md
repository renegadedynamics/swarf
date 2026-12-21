# Kerf's features in Swarf: a plan

*Written 21 December 2026, for the owner. Everything a maker could use in Kerf 0.12.1 that Swarf doesn't offer, and the
order to add it in. It was made by comparing Kerf.Modeling 0.12.1's public operations, options, shapes and file
formats with what Swarf calls on `kerf/0.12.1`. The steps are proposals until the owner approves them; the decisions
below are the owner's.*

## What's decided (owner, 21 December 2026)

- **0.12.0 ships first**, on Kerf 0.12.1, without these features. 0.11.0 is skipped and its changelog folded in.
- **All of these come before 1.0, assemblies too.** That replaces the ruling of 4 December 2026 (assemblies soon after 1.0).
- **Tags are for lofts only for now:** a named point in a sketch lines up a loft's sections. Selectors get tags once
  Kerf carries them through operations, which Swarf asks for (below).
- **Files:** glTF export, BREP import and export, glTF import.
- 0.12.0 ships with the box warning on shelled turned profiles (request 83), and unsigned on Windows. Windows signing
  is still planned before 1.0.

## What needs deciding

The first is needed before 0.12.0 is tagged; the others before the step named.

1. **Do later versions open files saved by 0.12.0?** As things stand they won't: the file is at draft 39, a reader
   refuses every other draft (D16), and most steps here raise it. The refusal would also tell a maker that their file
   "was made by a development build". *Recommended:* from 0.12.0 on, every version opens drafts 39 and later. Nearly
   everything here only adds nodes and inputs, so reading an older draft is mostly accepting it; a step that changes a
   meaning brings its own conversion. This changes D16's "none is converted", so it's the owner's to make.
2. **Which version do the features ship in?** Swarf's major and minor follow Kerf's, and `release/0.12` takes fixes
   only. *Recommended:* they gather on `main` as 0.13.0, for Kerf 0.13, with tagged previews on the way.
3. **Is a surface a kind of value?** (Before step 13.) Swarf's sketch is flat faces on a plane, and Kerf's surface lofts
   and patches aren't flat. *Recommended:* a new kind, **Surface**: faces that enclose nothing, shown and measured,
   accepted by Thicken, Split and Enclose, and refused by name everywhere else.
4. **Does 1.0 wait for Kerf's joint solver?** (Before step 17.) Without it (request 13) Swarf can place joints that
   branch out from one fixed part, but not a closed loop such as a four-bar linkage. *Recommended:* don't wait. Ship
   with loops refused, naming the joints, and add them when the solver comes.

The five recommendations in [assemblies.md](assemblies.md), "Decisions to come", are also needed before step 16.

## The steps

Each is one pull request into `main`, small enough to review in one go. Sizes compare the steps with each other: S is
an input or two on an existing node, M a new node or several inputs, L a new kind of value or a new way of working.

### A. More from the nodes there are

| # | Step | From Kerf | Size |
|---|---|---|---|
| 1 | **Split by a face.** Split's Plane also takes picked faces, curved ones included. Keep's top is the side the face points to. A face that doesn't divide the solid is an error (Kerf's `modeling.not-split`) | `Split(part, face, keep)` | S |
| 2 | **Extrude:** a **Direction** (an axis) for a slanted extrusion; **Up to the next face** and **the last face** beside "Up to a face"; with a taper, corners sharp or rounded, and holes tapering the other way | `ModelExtrudeOptions`, `Until` | M |
| 3 | **Shell and Thicken:** a shell's outside corners sharp or rounded; Thicken sending faces that point different ways to the same side | `ModelOffsetOptions.Join`, `NormalOverride` | S |
| 4 | **Part-turn primitives:** angles on Sphere, Torus, Cone and Cylinder, whole by default | the shapes' arc angles | S |
| 5 | **Text:** along a path, starting where you choose; a font from a file, kept as an import's file is | `ModelTextOptions` | M |

### B. Files

| # | Step | From Kerf | Size |
|---|---|---|---|
| 6 | **Export glTF** (`.glb`) with names and colours, from the app, the command line and the assistants; **export BREP** | `ExportGltf`, `ExportBrep` | M |
| 7 | **Import BREP** as a solid or a sketch, and **import glTF** as a mesh, as an STL is. Kerf doesn't read a `.gltf`'s separate buffer files, so such a file is refused, saying to use `.glb` | `ImportBrep`, `ImportGltf` | M |

### C. Sketches

| # | Step | From Kerf | Size |
|---|---|---|---|
| 8 | **Chamfer corners**, beside Round corners; **Trapezoid** and **Superellipse**; **Hull** round what's drawn; **Full round** on a face's end; **Line to shape**, giving open lines a width | `Chamfer2D`, `ConvexHull`, `FullRound`, `Trace` | M |
| 9 | **Section**, where a plane cuts a solid, and **Project**, a solid's edges seen on a plane: each a sketch that follows the solid | `Section`, `Project` | M |

### D. Points and curves in space

Swarf's only curve in space is the helix. A loft's rails and centreline, and a sweep's rail, need more, so this comes
before them.

| # | Step | From Kerf | Size |
|---|---|---|---|
| 10 | **Points:** part-way along an edge or curve, and where an edge meets a face. A crossing that finds several says so, and which it took | `ReferencePoints.Along`, `Intersections` | M |
| 11 | **Curves:** a line, polyline or spline through points in space, and edges picked on a solid as a curve | `Polyline`, `Spline`, `ConnectEdges` | M |

### E. Lofts, sweeps and surfaces

| # | Step | From Kerf | Size |
|---|---|---|---|
| 12a | **How a loft leaves and arrives:** free, square to the section (with an angle), along a direction, or carrying on the faces beside it, matching direction or curvature too. A **point** as the first or last section. **Don't bulge** beside Smooth and Straight | `Start`, `End`, `Interpolation` | L |
| 12b | **What a loft follows:** rails and a centreline; a closed ring of sections | `Rails`, `Centerline`, `Closed` | L |
| 12c | **What joins to what:** points joined by picking, seams, and **names on a sketch's points** that match across sections. A name lost before it reaches the loft is an error, never a guess | `Connectors`, `Seams`, `Tags` | L |
| 12d | **What a loft did:** its report in the inspector (bulge, twist, distance from each rail, angle at each end) and its joins drawn in the view | `LoftReport` | M |
| 13 | **Surfaces**, the new kind (decision 3): a loft through open or closed curves gives one. Shown, measured, thickened, split with, exported as STEP | `SurfaceLoft` | L |
| 14 | **Patch** fills a loop of edges, tangent to the faces beside it and through points if asked, saying how close it came. **Enclose** closes faces into a solid; a gap is an error | `Patch`, `Enclose` | L |
| 15 | **Sweep** through several sections, turned to face a rail, with its report | `Multisection`, `Rail`, `SweepReport` | M |

### F. Assemblies

As [assemblies.md](assemblies.md) plans them, in its order:

| # | Step | Size |
|---|---|---|
| 16 | **The Assembly node and its parts**, placed by an offset and a turn; one item in the view for each part; STEP, 3MF, glTF and C# with the structure kept | L |
| 17 | **Joints:** frames from picks, kept as selectors; rigid, revolute, slider, cylindrical, planar and ball; values, limits, and what's still free. Loops refused by name. Likely two pull requests, the frames first | L |
| 18 | **Clashes**, the **bill of materials**, exploding along joints | M |
| 19 | **Sub-assemblies**, rigid | M |
| 20 | **Loops**, and dragging parts in the view: when Kerf's solver arrives (decision 4) | L |

## The order

1. **Ship 0.12.0.**
2. **Three lanes at most,** Kerf's own work first, as now:
   - *Solids:* 1, 2, 3, 4, then 10, 11, 12a to 12d, 15, 13, 14.
   - *Sketches and files:* 6, 7, 5, 8, 9.
   - *Assemblies:* 16 to 19, once 6 has merged.
3. **Then the end of the road to 1.0:** loops if the solver has come, one pass over the vocabulary, the format freeze
   (F13), the guided first project, and translation last (C31).

If something has to give, steps 1, 2, 6 and 12a are the ones makers coming from other CAD programs will miss first.

**Raising the draft is what makes lanes collide:** it writes every kept file again (191 of them in the
extrude-to-a-face change). Lanes should add their nodes without raising it, and one commit raises it for the batch when
they merge. The freeze can't come before step 19, as assemblies add to the file.

## What each step includes

A step isn't done until it has all of these:

- The node or input in the registry (C11), a new kind's convention settled first, and Join, Cut or Intersect where it
  makes a solid (C22).
- Kerf's failures and warnings in a maker's words, and an input that another choice makes useless hidden or refused, never ignored.
- The C# export, compiled and compared with the model.
- Kept files, the edit sweep, and saving and opening again.
- The palette's words, handles where there's a length or an angle, and the assistants' tools and command line.
- A guide page with a picture, the changelog, and conventions.md.
- The trimmed web build checked when it calls a part of Kerf that Swarf hasn't used before.

**Two places a wrong answer could pass quietly:**

- *Faces a loft or patch carries on from.* They're selectors, so an edit can change which are found. The warning a
  selection gives today must reach the loft.
- *A mesh from glTF.* The format is in metres, but not every program that writes it keeps to that. The node says the
  size it read.

**And one that is loud but needs a way out:** Kerf refuses a loft whose ends it can't prove within a time (20 seconds by
default), so a model can build on one computer and be refused on a busier one. The node needs a **Try for longer**.

## To ask of Kerf

Drafts for [kerf-requests.md](kerf-requests.md), to be numbered from 84 once `kerf/0.12.1` has merged.

- **Tags carried through operations.** *What:* a tag on a face, edge or vertex kept on what a Boolean, fillet,
  extrusion, mirror or scale makes from it, or said to be lost. Today they warn `modeling.tag-not-carried`. *Why:*
  a maker could name a face once and select it by name after later edits. *Example:* a box's top face tagged `lid`, a
  hole cut through it, and `Selector.Tagged("lid")` finding the top with its hole.
- **Already asked:** the joint solver (13) is now needed before 1.0, not after. The box of a shelled turned profile
  (83) and tighter bounds on copied rows (69) are unchanged.

## Left out, and why

- **Kerf's other ways to draw an arc, slot or tangent line** (`SagittaArc`, `DoubleTangentArc`, `ConstrainedLines` and
  so on): a Swarf sketch draws the same with its own tools, constraints and dimensions.
- **Grid, polar and hexagonal placements:** Swarf's patterns are its own. A hexagonal pattern would be a new idea for
  Pattern rather than a gap in what Kerf offers.
- **Airfoil and convex polyhedron:** too specialised for makers' first needs; either could be added as one S step.
- **Sheets sewn from faces, shape repair and conversion to splines:** repairs for code, not things a maker would ask
  for by name.
