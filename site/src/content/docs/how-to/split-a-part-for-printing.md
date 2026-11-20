---
title: Split a part for printing
description: Cut a solid in two with a plane, keeping one side or both, such as a box and its lid.
sidebar:
  order: 7
---

Split cuts a solid with a plane. Use it to print a tall part in two pieces, to take the lid off an enclosure, or to
keep only the half you need.

## Steps

1. Start from the solid to split: the last node of your part, or a **Box** of 20 × 20 × 10 mm to try it.
2. With that node selected, add a **Split** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac). Its Shape is that node, the one before it.
3. Choose the Plane: **XY** cuts across Z (a horizontal cut), **XZ** across Y, **YZ** across X. Each goes through the
   origin. Or pick a flat face in the view and choose **Use for Split's Plane**, to cut along that face (see
   [planes and axes](/swarf/concepts/planes-and-axes/)).
4. Set the plane's distance along its normal to move it. For the 10 mm box, which stands on the XY plane and runs from Z 0 to 10, XY moved 7 mm
   (written `XY + 7 mm`) cuts 3 mm off the top.
5. Choose what to Keep:
   - **Top**: the side the plane faces, +Z for XY, −Y for XZ, +X for YZ.
   - **Bottom**: the other side.
   - **Both**: the two pieces, as two solids in one result.

![A 20 × 20 × 10 mm box split by the XY plane at 2 mm, kept both, the two pieces showing the cut.](../../../assets/generated/screens/split-box-both.png)

## What you should see

With Keep on Top, the box's top 3 mm: 1,200 mm³. With Bottom, the other 7 mm: 2,800 mm³. With Both, the part looks
whole, with the cut as a line round it, and its volume is the whole box's, 4,000 mm³; but its surface area in the
inspector is 2,400 mm², not the box's 1,600, because each piece has its own cut face.

## Printing the pieces

[Exporting](/swarf/how-to/export-for-3d-printing-and-other-cad/) writes the last node's result, so with Keep on Both
the file holds both pieces, in place, one on the other. Most slicers can separate a file's solids into objects to lay
out on the bed.

To print one piece on its own, keep Top or Bottom. To print it the other way up, add a **Rotate** as the last node:
180° about X turns it over.

## If it goes wrong

- **"Nothing of the solid is on the top side of the plane":** the plane misses the solid, or the whole solid is on the
  other side. Check the plane's distance against the solid's Size in the inspector.
- **The cut is in the wrong place:** remember a new primitive stands on the XY plane, so XY with no distance cuts
  along its bottom and leaves nothing on one side; one whose Origin is Centre is cut through the middle.

The [Split reference](/swarf/reference/operations/features/op-split/) lists every parameter.
