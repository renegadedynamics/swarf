---
title: Mirror half a part
description: Model one half of a symmetrical part and mirror it to make the whole.
sidebar:
  order: 8
---

For a symmetrical part, model one half and mirror it: every change to the half then shows on both sides. You'll
mirror a block that sits on the +X side of the origin to make a block twice as long.

## Steps

1. Model the half so that the mirror plane is its flat side. To try it: add a **Box** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac),
   10 × 20 × 8 mm, then a **Move** with By (5, 0, 0), so the half runs from X 0 to 10.
2. With the last node of the half selected, add a **Mirror**. A new Mirror node takes the node before it as its Shape, sets
   Result to **Join**, and sets the Target to the same solid, so the half and its mirror image become one solid.
3. Choose the Plane: **YZ** (the default) mirrors across X, **XZ** across Y, **XY** across Z. Each goes through the
   origin.
4. If the half's flat side isn't on the plane, set the plane's distance along its normal to meet it, or, simpler, pick
   that flat side in the view and choose **Use for Mirror's Plane**: the half is mirrored about its own face, wherever
   it is (see [planes and axes](/swarf/concepts/planes-and-axes/)).

![A 10 × 20 × 8 mm half mirrored across the YZ plane and joined, a 20 mm block, the Mirror node selected.](../../../assets/generated/screens/mirrored-half.png)

## What you should see

One solid, 20 × 20 × 8 mm, running from X −10 to 10, with a volume of 3,200 mm³: twice the half's.

Change the Box's size or add features to the half above the Mirror node, and the mirror follows. Features that cross
the middle, such as a slot along the whole part, are easier after the Mirror node.

For the mirror image on its own, set Result to **New solid**. Cut and Intersect work too, with another solid as the
Target.

## If it goes wrong

- **"The mirror doesn't touch the target: the result is 2 separate solids":** the half doesn't reach the plane, so the
  two halves don't meet. With the Move above set to (8, 0, 0), the half runs from X 3 to 13 and leaves a 6 mm gap.
  Move the half to the plane, or give the Mirror the half's flat side as its Plane.
- **The whole is shorter than you meant, with no warning:** the half crosses the plane, so the two overlap and fuse
  into one solid. Check the half's size and position against the plane, and the Size in the inspector.

The [Mirror reference](/swarf/reference/operations/patterns/op-mirror/) lists every parameter.
