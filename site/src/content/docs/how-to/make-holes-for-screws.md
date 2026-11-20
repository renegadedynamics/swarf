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
3. Add a **Sketch** for the hole positions. A new one starts as a 40 × 20 rectangle; you want points instead.
   Click **Draw in the view**, delete the rectangle, and put four points down with the **Point** tool (P), at
   (-20, -7), (20, -7), (-20, 7) and (20, 7). Hold each one with a dimension or **Fix** until the inspector says
   "Fully constrained". On the face, the sketch's origin is the model's origin dropped onto it, the middle of the face
   for a box centred there, so these points are 40 mm apart along the plate and 14 mm across it.
4. Add **Place**. Its Sketch is the points sketch above. Set its Plane to the Faces node from step 2 (choose it in the
   Plane input's list).
5. Add a **Hole**. Its **At** is the node before it, and because the points sit on the plate's face, Swarf fills in its
   **Target** with `plate`.
6. Set Kind to **Counterbored** and Size to **M5**. Ends stays **Through**.

![A 60 × 30 × 8 mm plate with four counterbored holes for M5 screws, the Hole node selected.](../../../assets/generated/screens/plate-screw-holes.png)

## What you should see

Four 5.5 mm holes right through the plate, each with a 10 mm counterbore 5.4 mm deep: room for an M5 socket head cap
screw's head (8.5 mm across, 5 mm high).

- **Kind:** Plain is the clearance hole alone. Counterbored is for socket head cap screws (ISO 4762). Countersunk is a
  90° countersink for countersunk socket head screws (ISO 10642), so the head sits flush.
- **Size:** a screw, M2 to M12 or #4-40 to 3/8-16. Its figures come from the **document's own screw table**: choosing a
  size copies Swarf's row for it into the document, with the standard each figure comes from (normal clearance holes
  of ISO 273, the counterbores of DIN 974-1, the countersunk head's full diameter; for imperial sizes, free-fit
  clearance drills, socket head counterbores and 82° flat heads). From then on the file keeps those figures, so it
  makes the same holes on any machine, whatever a later Swarf's table says. Choose **Custom** to type the diameter,
  the head diameter, the counterbore's depth and the countersink's angle yourself.
- **Fit:** **Clearance** is the hole the screw passes through; **Tapping** is the drill for a thread to be cut in the
  hole, for a screw that goes into the part.
- **Ends:** Through goes right through the solid. **To a depth** stops at the Depth, measured from the surface, the
  counterbore or countersink included.

## Your own figures

With a Hole selected, its size's row shows under the Size: every figure, as this document holds it. Change one and
every hole of that size in the document follows: one place to open every M3 hole by a tenth of a millimetre for a
printer that prints tight. It's an ordinary edit, which Undo takes back. **Keep as my own row** offers your figures,
in place of Swarf's, to the holes of that size in later documents too.

## A size a parameter chooses

Add a **Choice** (a value node, like a Number) and give it the options it offers, `M3, M4`. Make it a parameter of the
graph, then choose it in the Hole's Size list ("From screw"). Changing the parameter changes every hole that takes it,
and the exported C# takes it as an argument. A Choice works the same for the Kind: "plain or countersunk". A Choice
can only drive a list that has every one of its options.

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
  no change to your file. Swarf can't always tell: on a curved face, a boss that rises from the very rim of the hole's
  mouth is cut without the warning, so look at holes on curved faces.
- **"Size is M5, which isn't a row of this document's screw table":** the file names a size it has no figures for.
  Select the Hole and choose **Add M5 from Swarf's table**, or choose the size again.
- **"Point 1, at (…), isn't on the solid's surface":** the sketch isn't on the face you meant. Place it on the face
  with **Place**, its Plane the face, or check the plane's distance if you placed it on XY.
- **"… is on an edge between faces":** the point is exactly on the face's edge, so which way to drill isn't clear.
  Move it onto the face.
- **"The sketch has no points to put holes at":** the Points input is a sketch without points (a rectangle, say, or a
  sketch whose points are all construction).
- **"The hole must be deeper than its counterbore"** or **"… at least … deep, the depth of the countersink's cone":**
  a blind hole too shallow for its head. Make the depth more, or choose Through.
- **"The counterbore must be wider than the hole":** with Custom, the head diameter must be more than the diameter.
- **"The sketch has no faces, only points":** a sketch of points was given to Extrude or another feature that
  needs faces. Points are for holes; draw the outline in a sketch of its own, or in the same sketch beside the points.
- **"… has points (where holes go), which Join can't take":** Join, Cut and Intersect of sketches and Round corners work on faces
  alone. Make the points construction (`point p (10, 5) construction`), or keep them in a sketch of their own.

For a row or a ring of identical holes without a sketch, see [a row or a ring of holes](/swarf/how-to/a-row-or-a-ring-of-holes/).
