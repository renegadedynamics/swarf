---
title: Make holes for screws
description: Put plain, counterbored or countersunk holes for M3 to M8 screws at a sketch's points, through a plate or to a depth.
sidebar:
  order: 9
---

You'll drill four holes for M5 socket head cap screws into a 60 × 30 × 8 mm plate, counterbored so the heads sit below
the top. The holes go at the points of a constrained sketch placed on the plate's top face.

## Steps

1. Add a **Box** from the palette (**Ctrl+K**), 60 × 30 × 8 mm, and name it `plate`.
2. With the box's node selected, click its top face in the view. In the panel that appears, choose **Selector node**.
   Swarf adds a Faces node after the box that selects that face.
3. Add a **Constrained sketch** for the hole positions. A new one starts as a 40 × 20 rectangle; you want points
   instead. In the inspector, replace its Drawing with:

   ```
   point a (-20, -7)
   point b (20, -7)
   point c (-20, 7)
   point d (20, 7)
   fix a
   fix b
   fix c
   fix d
   ```

   Or click **Draw in the view**, delete the rectangle, and put points down with the **Point** tool (P). Hold each
   one with a dimension or **Fix** until the inspector says "Fully constrained". The sketch's origin will be the
   middle of the face, so these points are 40 mm apart along the plate and 14 mm across it.
4. Add **Place on a face**. Its Sketch is the points sketch above. Set its Face to the Faces node from step 2 (choose it
   in the Face input's list).
5. Add a **Hole**. Its Points are the node above, and because they sit on the plate's face, Swarf fills in Shape with
   `plate`.
6. Set Kind to **Counterbored** and Size to **M5**. Ends stays **Through**.

![A 60 × 30 × 8 mm plate with four counterbored holes for M5 screws, the Hole node selected.](../../../assets/generated/screens/plate-screw-holes.png)

## What you should see

Four 5.5 mm holes right through the plate, each with a 10 mm counterbore 5.4 mm deep: room for an M5 socket head cap
screw's head (8.5 mm across, 5 mm high).

- **Kind:** Plain is the clearance hole alone. Counterbored is for socket head cap screws (ISO 4762). Countersunk is a
  90° countersink for countersunk socket head screws (ISO 10642), so the head sits flush.
- **Size:** M3, M4, M5, M6 and M8 fill in the sizes from the standards: normal clearance holes (ISO 273), the
  counterbores of DIN 974-1, and the countersunk head's full diameter. The
  [Hole reference](/swarf/reference/operations/features/op-hole/) gives every figure's source. Choose **Custom** to type the
  diameter, the head diameter, the counterbore's depth and the countersink's angle yourself (82° for most imperial
  countersunk screws).
- **Ends:** Through goes right through the solid. **To a depth** stops at the Depth, measured from the surface, the
  counterbore or countersink included.

Each hole goes into the face its point lies on, square to it. So points drawn on XY, where a plate extruded from a
sketch starts, drill up into the plate from underneath, with no placing needed. You can also keep the hole points in
the plate's own outline sketch: points that aren't construction are kept beside its faces, and extruding uses the faces
alone.

## If it goes wrong

- **"Point 1, at (…), isn't on the solid's surface":** the sketch isn't on the face you meant. Place it on the face
  with **Place on a face**, or check the offset if you used **Place on a plane**.
- **"… is on an edge between faces":** the point is exactly on the face's edge, so which way to drill isn't clear.
  Move it onto the face.
- **"The sketch has no points to put holes at":** the Points input is a sketch without points (a rectangle, say, or a
  constrained sketch whose points are all construction).
- **"The hole must be deeper than its counterbore"** or **"… at least … deep, the depth of the countersink's cone":**
  a blind hole too shallow for its head. Make the depth more, or choose Through.
- **"The counterbore must be wider than the hole":** with Custom, the head diameter must be more than the diameter.
- **"The sketch has no faces, only points":** a sketch of points was given to Extrude sketch or another feature that
  needs faces. Points are for holes; draw the outline in a sketch of its own, or in the same sketch beside the points.
- **"… has points (where holes go), which Sketch union can't take":** sketch Booleans and Round corners work on faces
  alone. Make the points construction (`point p (10, 5) construction`), or keep them in a sketch of their own.

For a row or a ring of identical holes without a sketch, see [a row or a ring of holes](/swarf/how-to/a-row-or-a-ring-of-holes/).
