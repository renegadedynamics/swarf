---
title: Make holes for screws
description: Put plain, counterbored or countersunk holes for metric or imperial screws at a sketch's points, through a plate or to a depth, sized from the document's own screw table.
sidebar:
  order: 9
---

You'll drill four holes for M5 socket head cap screws into a 60 × 30 × 8 mm plate, counterbored so the heads sit below
the top. The holes go at the points of a sketch placed on the plate's top face.

## Steps

1. Add a **Box** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac), 60 × 30 × 8 mm, and name it `plate`.
2. With the box's node selected, click its top face in the view. In the panel that appears, choose **Selector node**.
   Swarf adds a Faces node after the box that selects that face.
3. Add a **Sketch** for the hole positions. A new one starts empty and opens in the view to draw in: put four points
   down with the **Point** tool (P), at
   (-20, -7), (20, -7), (-20, 7) and (20, 7). Hold each one with a dimension or **Fix** until the inspector says
   "Fully constrained". On the face, the sketch's origin is the model's origin dropped onto it, the middle of the face
   for a box centred there, so these points are 40 mm apart along the plate and 14 mm across it.
4. Add **Place**. Its Sketch is the points sketch above. Set its Plane to the Faces node from step 2 (choose it in the
   Plane input's list).
5. Add a **Hole**. Its **At** is the node before it, and because the points sit on the plate's face, Swarf fills in its
   **Target** with `plate`.
6. Set Kind to **Counterbored** and Size to **M5**. Extent stays **Through**.

![A 60 × 30 × 8 mm plate with four counterbored holes for M5 screws, the Hole node selected.](../../../assets/generated/screens/plate-screw-holes.png)

## What you should see

Four 5.5 mm holes right through the plate, each with a 10 mm counterbore 5.4 mm deep: room for an M5 socket head cap
screw's head (8.5 mm across, 5 mm high).

- **Kind:** Plain is the clearance hole alone. Counterbored is for socket head cap screws (ISO 4762). Countersunk is a
  90° countersink for countersunk socket head screws (ISO 10642), so the head sits flush.
- **Size:** a screw, M2 to M12 or #4-40 to 3/8-16. A new Hole starts at M3, or #8-32 in a document in inches. Its
  figures come from the **document's own screw table**: choosing a size copies Swarf's row for it into the document
  (or your own row, if you've kept one), with where each figure comes from: medium clearance holes of ISO 273, tapping
  drills of ISO 2306, the counterbores of DIN 974-1 and their depths, and the countersunk head's full diameter; for
  inch sizes, free-fit clearance and 75% thread tapping drills, socket head counterbores a 64th of an inch deeper than
  the head, and 82° socket flat heads. From then on the file keeps those figures, so it makes the same holes on any
  machine, whatever a later Swarf's table says. A size Swarf copied in and you never changed goes from the document
  again once nothing uses it. Choose **Custom** to type the diameter, the head diameter, the counterbore's depth and
  the countersink's angle yourself.
- **Fit:** **Clearance** is the hole the screw passes through; **Tapping** is the drill for a thread to be cut in the
  hole, for a screw that goes into the part.
- **Extent:** how far the hole goes, as an Extrude's Extent does. **Through** goes right through the solid, as an
  Extrude's Through does. **To a depth** stops at the Depth, measured from the surface, the counterbore or countersink
  included.

## Your own figures

With a Hole selected, its size's row shows under the Size: every figure, as this document holds it, and where they come
from. Change one and every hole of that size in the document follows: one place to open every M3 hole by a tenth of a
millimetre for a printer that prints tight. It's an ordinary edit, which Undo takes back, and the row then says it was
edited and what it was ("edited; was ISO 273 medium clearance; …"), so it never claims a standard for a figure that
isn't the standard's. A figure that looks like a slip, such as a clearance hole wider than the counterbore (34 typed
for 3.4), is said under the row and by the hole.

**Keep as my own row** offers your figures, in place of Swarf's, to the holes of that size in later documents too,
and to Claude's tools and the command line on this computer. **Forget my own row** takes that back: later documents
are offered Swarf's again, and documents that hold your row already keep it. An edited row stays in the document
when no hole uses it; with no node selected, the document's table under **This document** offers to remove it.

Holes copied from one document and pasted into another bring their rows with them. If the document you paste into has
the size already with other figures, its own stand, since a size means one thing in a document, and the message after
the paste names each figure that differs, with a button to keep the copied figures for the pasted holes (as Custom
sizes).

## A size a parameter chooses

Add a **Choice** (a value node, like a Number) and give it the options it offers, `M3, M4`. Make it a parameter of the
graph, then choose it in the Hole's Size list ("From screw"). Changing the parameter changes every hole that takes it,
and the exported C# takes it as an argument. A Choice works the same for the Kind: "plain or countersunk". A Choice
can only drive a list that has every one of its options. A size given to a function's call, or by a Choice to one,
reaches the Hole inside the function just the same, and its row is copied in. Options are written as they are spelled:
typing `m3, m4` gives M3 and M4. An option, like a size's name, can't hold a comma or " of ".

## Where the holes go

Each hole goes into the face its point lies on, square to it. So points drawn on XY, where a plate extruded from a
sketch starts, drill up into the plate from underneath, with no placing needed. You can also keep the hole points in
the plate's own outline sketch: points that aren't construction are kept beside its faces, and extruding uses the faces
alone. At also takes a point, `(0 mm, 0 mm, 8 mm)`, or a list of points, from a loop or a List node.

## If it goes wrong

- **"… also cuts away … mm³ behind the face it starts on":** the version of Kerf this Swarf is built on cuts a hole as
  far behind where it starts as in front: a through hole drilled into the inside of one arm of a U channel goes through
  the other arm too, and a hole to a depth also cuts that depth into anything standing above its face, such as the
  roof of a slot. The result shows what was cut, and the warning says so. Drill from the other side, or make that hole
  with a Cylinder and a Cut. The next version of Kerf cuts one way only, and Swarf will then cut as you'd expect, with
  no change to your file. A cross-hole beside a shoulder or a flange is the common case: the hole's mouth reaches the
  shoulder, and the shoulder is notched.
- **"Size is M5, which isn't a row of this document's screw table":** the file names a size it has no figures for.
  Select the Hole and click **Add M5 from Swarf's table**, under the error or under the Size. (Choosing the size again
  doesn't add it.) In Claude, ask for the M5 row to be added: the `table` tool, given the size alone, adds it.
- **"M3's counterbore, … isn't wider than its clearance hole …":** a figure in the document's row looks like a slip.
  Select a hole of that size and check the row's figures under the Size.
- **"Point 1, at (…), isn't on the target's surface":** the sketch isn't on the face you meant. Select the plate,
  click the face in the view and choose **Selector node**; then select the sketch and choose the new Faces node in its
  Plane list (with a **Place**, choose it in the Place's Plane list). (If the sketch comes before the plate, do this first: select it and use **Move the
  node down** (Alt+Down) until it is after the plate, as a node can only use what is above it.) Or check the plane's
  distance if it is on XY.
- **"… is on an edge between faces":** the point is exactly on the face's edge, so which way to drill isn't clear.
  Move it onto the face.
- **"The sketch has no points to put holes at":** the At input is a sketch without points (a rectangle, say, or a
  sketch whose points are all construction).
- **"The Depth must be more than the Counterbore depth"** (with a screw size, "… more than M5's Counterbore depth") or **"The Depth must be at least …, the depth of the
  countersink's cone":** a blind hole too shallow for its head. Make the Depth more, or choose Through for Extent.
- **"The Head diameter must be more than the Diameter":** with Custom, the counterbore's or countersink's diameter must
  be more than the hole's. With a screw size, the message names its row's figures ("M3's Counterbore must be more than
  its Clearance hole"): mend them under the Size, or choose another size.
- **"The sketch has no faces, only points":** a sketch of points was given to Extrude or another feature that
  needs faces. Points are for holes; draw the outline in a sketch of its own, or in the same sketch beside the points.
- **"… has points (where holes go), which Join can't take":** Join, Cut and Intersect of sketches and Round corners work on faces
  alone. Make the points construction (`point p (10, 5) construction`), or keep them in a sketch of their own.
- **"The counterbore is … mm deep, and reaches the far side of the target":** the part is thinner than the head's
  seat, so the hole would be a plain hole as wide as the head. Make the part as thick as the message says, choose a
  smaller Size, or choose Plain for Kind. (A countersink says the same where its cone reaches the far side.)
- **"… leave less than 1 mm of the target under the screw's head":** the shoulder the head sits on is thin, and may
  break when the screw is tightened. Make the part thicker, as the message says, or choose a smaller Size.
- **"The counterbore of hole 1 reaches past the side of the target":** at the counterbore's depth the part ends
  before the head does, near an edge or over a pocket, so the head would overhang it. Move the point away from where
  the part ends, until the head's rim is over the part, or choose a smaller Size. (A face that curves or slopes away,
  on a round part or past a fillet or a chamfer, isn't a side: what counts is whether there is material under the
  head's seat.)

For a row or a ring of identical holes without a sketch, see [a row or a ring of holes](/swarf/how-to/a-row-or-a-ring-of-holes/).
