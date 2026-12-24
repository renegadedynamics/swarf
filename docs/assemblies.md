# Assemblies: a plan

*Written 19 November 2026, for release 0.3.0, whose big feature assemblies were to be (owner, 18 November 2026). The
owner settled the four main decisions the same day (below). The rest are recommendations, for when the work starts.
**When** (*settled*, owner, 21 December 2026): before 1.0, after 0.12.0, as steps 16 to 20 of
[kerf-features.md](kerf-features.md). On 4 December 2026 the owner had put them soon after 1.0. (Swarf's version
follows Kerf's from 0.11, owner, 12 December 2026, so there is no 0.3.0.)*

## What's agreed

- **Parts come from the same graph first.** A part is a group, or any node that makes a solid: a group is already its
  shape (#130). Parts designed together use each other's sizes by name, so designing top-down needs no links between
  files. Parts from other `.swarf` files come later.
- **Fusion-style joints,** not SolidWorks-style mates: each joint links two parts and leaves them a set freedom
  (revolute, slider and so on), rather than many pairwise constraints solved together.
- **A solver from Kerf.** Asked for as request 13 ([kerf-requests.md](kerf-requests.md)), as the sketch solver was
  (request 10). Until it comes, Swarf places trees of joints itself and refuses loops, saying which joints make one.
- **The assembly is a node in the graph,** holding its instances and joints in its block, as a sketch holds its
  geometry and constraints (C20, sketch-nodes.md).

## What the good implementations teach

- **Fusion:** components, not bodies, are what move and are reused ("make components first"). Joints link joint
  origins snapped to geometry (a circle's centre, a face's middle, a vertex), with offset, flip and angle: rigid,
  revolute, slider, cylindrical, pin-slot, planar, ball. One component is grounded. As-built joints join parts where
  they already sit. Limits, motion links, rigid groups, an interference check, and explosions along joint axes in the
  animation workspace.
- **Onshape:** part studios (several parts designed together, with history) apart from assemblies (instances placed by
  mates, with no history). Mates join mate connectors, frames inferred as the pointer hovers: fastened, revolute,
  slider, cylindrical, pin-slot, planar, ball, with relations for gears, a rack and pinion, a screw. Groups, named
  positions, configurations, a bill of materials from the assembly, and replicate (an instance on every hole of a
  pattern).
- **SolidWorks:** pairwise mates (coincident, concentric, distance) solved together. It works, but a model is easily
  over- or under-defined without a clear reason, and in-context references between files are famously fragile: the
  lesson on what to avoid.
- **build123d:** joints are frames on parts; `a.connect_to(b, angle=30)` moves `b` into place with no solver, since
  the connections are a tree. Rigid, revolute, linear, cylindrical, ball. The nearest to Kerf and to Swarf's C#.
- **FreeCAD 1.0:** its new Assembly workbench came round to Fusion's joints with a grounded part, after years of
  constraint-style add-ons.

The field has settled on joints with set freedoms, which is what's agreed.

## Step 16 as built

*Built 23 December 2026, for 0.13.0 (C33, settled 24 December 2026). Where this plan said otherwise, this is what is so:*

- **A part takes a solid or a mesh, not a sketch.** Two sheets for a laser would need a sketch as a part, and that waits for someone to
  want it.
- **Grounded is a part's own input,** and the first part's where none says so. Only an exploded view reads it until joints come.
- **An assembly in an assembly** was refused until step 19, below.
- **A STEP names a shape, not each placing of it,** so ten bolts alike are written as one name, and the export says so.
- **Clashes weren't checked** by the node until step 18, below.

## Step 18 as built, but for exploding

*Built 23 December 2026, for 0.13.0 (C33, settled 24 December 2026):*

- **Parts that overlap** are a warning on the assembly, naming both and the volume they share. The answer to whether two overlap is the one Check
  fit gives, from the same code (`Clashes`, `MeshMeeting`).
- **Meant to overlap** is a part's own input, the other parts' names. An excuse that no longer excuses anything is said.
- **A bill of materials** (`asm.bom`) counts parts by shape, name and colour, and exports as CSV.
- **Exploding along joints** waits for joints.

## Step 17, its first half as built: joint frames

*Built 23 December 2026, for 0.13.0 (C34, settled 24 December 2026). Where this plan said otherwise:*

- **A frame is a node of its own,** beside the parts, so two joints can share one and it can be named, looked at and mended by itself.
- **A corner is an edge's end.** Picking a vertex isn't kept: no selector is of one.
- **It has no flip.** Which way it points is said outright, by a way of the part as drawn, so nothing depends on how the shape was made.
- **It remembers some of the part's own places** (corners, the centres of round edges), not a summary of its shape: by a middle and a spread, a hole moved
  to the other side read as a part turned round, and a frame that went to another hole when its own was deleted said nothing.
- **What it remembers follows the part edit by edit,** and a warning is written down and stands until it is answered. It is weaker over several edits made before
  one is worked out (C34 has the list).

## Step 17, its second half as built: joints

*Built 23 December 2026, for 0.13.0 (C35, proposed but for what the owner settled). Where this plan said otherwise:*

- **A part says what places it:** its own offset and turn, or joints. A new part starts with the first, and several parts may be fixed, not only the grounded one.
- **Flip is Ways,** facing or the same way, written down when the joint is made. A joint worked out from what its frames were taken from could turn a part over when a pick changed.
- **Two picks are Shift+clicks on the assembly shown whole,** as a plain click there selects a part.
- **Clashes aren't looked for** as a joint moves. That is step 18, and the guide says so.
- **Not built:** dragging a part itself, loops. Exploding along the joints, planned with step 18, came the same day (C35).

## Step 19 as built: an assembly in an assembly

*Built 23 December 2026, for 0.13.0 (C36, proposed). Rigid, as planned. What the plan left open:*

- **A joint outside can hold a part inside,** by its names (`@left hinge.flap`), so a door hangs on a hinge's flap and follows it when the hinge is opened inside.
- **What is free inside is held where it is shown,** and said each time, rather than refused.
- **Exploded, it goes out whole.** It comes apart, along its own joints, when it or the part that places it is selected.
- **A 3MF has one object for it,** not one for each of its parts, as the structure is what a 3MF is asked to keep.

## What Kerf has

*Corrected 23 December 2026 for Kerf 0.12.1.* Kerf.Modeling has an immutable `Assembly`: a tree of children, each placed relative to its parent, with labels and
colours; located children share their geometry; `FindIntersectingChildren` finds
the first pair of parts that overlap, and only the first, with the volume they share, so step 18 needs its own walk of the pairs, as Check fit has.
The parts at their global places are Swarf's to work out (`Parts()` isn't public). `Placement` (it was `Location`) composes,
inverts and turns, and `placement * shape` keeps the move a shape already has, where `Located` replaces it; a face has a `CenterLocation`, a curve a frame at a point. Kerf's exchange writes STEP with the
assembly's structure (XCAF). It has no joints and no 3D solver: request 13.

## What it looks like

```
1  inputs     Group: 4 properties
2  base       Group: solid, 52 000 mm³
3  lid        Group: solid, 18 400 mm³
4  hinge pin  Cylinder: 3 mm × 40 mm
5  box        Assembly: 4 parts, 3 joints · 1 degree of freedom
     base       Part: base · grounded
     lid        Part: lid
     pin 1      Part: hinge pin
     pin 2      Part: hinge pin
     hinge      Revolute: base hinge axis ↔ lid hinge axis, angle = lid angle
     pin 1 in   Rigid: base left hole ↔ pin 1 end
     pin 2 in   Rigid: base right hole ↔ pin 2 end
6  parts      Bill of materials: 3 kinds, 4 parts
```

- **The assembly node** (`asm.assembly`, shown as Assembly) has one block of **part** nodes and **joint** nodes, as a
  sketch has its geometry and constraints. Number nodes may go in too, for joint values. Its value is Kerf's
  `Assembly`, each part placed. Collapsed, it says what's in it and what's still free.
- **A part** (`asm.part`) places one shape: a group by name, or any node that makes a solid or a mesh. Its name in
  the assembly is its own (`pin 1`), so ten instances of one bolt are ten parts sharing the bolt's geometry. It has a
  colour. One part is **grounded**: the first, unless another is set.
- **A joint** links a frame on one part to a frame on another and leaves the freedom of its type:
  - **Rigid:** none. **Revolute:** turning about the frames' Z. **Slider:** along Z. **Cylindrical:** both.
    **Planar:** across the XY plane and about Z. **Ball:** any turn about the point. **Pin-slot** later.
  - **Its values** (an angle, a distance, two for cylindrical or planar) are number parameters, so they take
    expressions (`lid angle`, `inputs.travel / 2`). One left empty is free. **Limits** for each, checked loudly.
  - **As built:** a joint can join two parts where they already sit, taking its values from their positions, for parts
    designed in place in the same graph.
- **Joint frames come from picks, and survive edits.** Picking a hole's edge, a face, a vertex or a cylinder gives a
  frame there (its centre and axis, a face's middle and normal), with an offset, a turn and a flip. The frame is kept
  as a **selector** on the part's shape (C14), not an index, so lengthening a plate keeps the hinge on its hole. A
  selector that no longer finds anything fails the joint, as a selector node fails.

## Placing the parts

- **A tree first:** from the grounded part, each joint places its other part by `Placement` products, as build123d's
  `connect_to` does. Deterministic, fast, and exported as plain C#.
- **A loop is an error,** naming the joints that make it (a part placed twice, a four-bar linkage), until Kerf's solver
  (request 13). Then loops solve, with Kerf's diagnostics: degrees of freedom and what's free, redundant and conflicting
  joints by name, flips.
- **Degrees of freedom** are counted either way and said on the assembly node ("1 degree of freedom: the hinge's
  angle"). An assembly with freedom left isn't an error: a mechanism is meant to move.
- **Moving it:** dragging a free joint's value in the inspector re-places the parts; dragging a part in the view moves
  it within its joint's freedom, later. A loop driving a joint's value gives a simple animation.

## Checks, loudly

- **Clashes:** parts that overlap are a warning on the assembly node, naming the pair and the volume they share
  (`FindIntersectingChildren` gives only the first pair). A part meant to overlap (a press fit) can be excused by name.
- **A joint whose frame can't be found** fails, saying which pick no longer finds anything, as a selector does.
- **A value outside its limits** is an error on the joint, saying the limit.
- **Parts that aren't placed** (no joint reaches them from the grounded part) are an error naming them, rather than
  being left at the origin unnoticed.

## Seeing it

- **Each part is one item in the view,** its faces numbered as its shape's (C17), so picking on a placed part finds
  the same face of the same result, and selectors from picks keep working.
- **Focus and exploded views** (picking-and-seeing.md) work per part. Exploding can follow the joints: each part out
  along its joint's axis, as Fusion's animation does, rather than out from the middle.
- **Selecting a joint** shows its two frames and its freedom in the view (an arc for turning, an arrow for sliding).

## What comes out

- **STEP** with the assembly's structure: each part a product, placed, with its name and colour (Kerf's exchange).
- **3MF** with one object per part, for printing.
- **A bill of materials** node (`asm.bom`): each kind of part, how many, and its volume and size; exported as CSV.
- **C#** that builds the same Kerf `Assembly`, the joints written as `Placement` products (and, with the solver, as its
  call).

## Sub-assemblies

An assembly node can be a part in another assembly. Rigid at first, as Fusion's are; flexible (its joints still free in
the larger assembly) later, with the solver. *Built, rigid:* see step 19 above.

## Decisions to come

Recommendations, for when the work starts (before 1.0):

1. **The first part is grounded,** unless another is set. *Recommended:* it's Fusion's default and what a maker
   expects of the first thing placed.
2. **Joint values are number parameters with expressions;** empty means free. *Recommended:* it's how every other size
   in Swarf works, and a mechanism's angle becomes something a loop or a parameter can drive.
3. **Frames from picks kept as selectors.** *Recommended:* it's what C14 is for, and what makes joints survive edits,
   where Fusion's and Onshape's can lose their references.
4. **Unplaced parts are an error,** not left at the origin. *Recommended:* wrong must be loud.
5. **Clashes are warnings,** with press fits excused by name. *Recommended:* a clash might be meant; a quiet clash
   never is.

## The order of work

When the work starts, each a pull request after the one before is merged:

1. **The assembly node and its parts:** grounded and rigid placement by an offset and a turn, the Assembly value, one
   view item per part, STEP and C# export.
2. **Joint frames from picks:** the frames, kept as selectors, shown in the view.
3. **Joints as a tree:** rigid, revolute, slider, cylindrical, planar, ball; values as expressions; limits; degrees of
   freedom; loops refused by name.
4. **Clashes, the bill of materials, exploding along joints.**
5. **Sub-assemblies,** rigid.
6. **Loops,** when Kerf's solver (request 13) arrives; dragging parts in the view.
7. **Later:** parts from other `.swarf` files (with a pinned version, as Fusion's external components), relations
   (gears, rack and pinion, screw), named positions, motion studies.

Each with the guide (a concept page on assemblies, a tutorial building the hinged box above), the skill and the
assistants' tools, conventions (a new C entry for assemblies), and the changelog.
