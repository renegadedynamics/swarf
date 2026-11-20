---
title: Thicken a surface or sketch
description: Give a sketch or a solid's faces a thickness, to make a plate or a skin over a curved face.
sidebar:
  order: 5
---

Thicken makes faces solid by giving them a thickness. Use it to turn a sketch into a plate, or to put a skin over a
solid's faces, curved ones included.

## A sketch made a plate

1. Add a sketch, such as a **Rectangle** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac), its `width` 40 mm and `height` 30 mm.
2. Add a **Thicken**. Swarf chooses no faces for it ([picking and selectors](/swarf/concepts/picking-and-selectors/)):
   until you do, the node says "Thicken needs Faces: no faces are chosen yet." In the inspector, under Faces, choose
   **All faces** of the sketch (or pick its face in the view).
3. Set Thickness, say 2 mm, and choose a Direction:
   - **Out**: up from the sketch, along its normal (the sketch's Z).
   - **In**: down from it.
   - **Both ways**: the thickness on each side, so the plate is twice as thick.

You should see a 40 × 30 × 2 mm plate. The result is a new solid; to add it to another solid in the same node, set
Result to **Join** and Target to that solid.

For a flat plate this is the same as [Extrude sketch](/swarf/reference/operations/features/op-extrude-sketch/).
Thicken earns its place on faces that aren't flat.

## A skin over a solid's faces

1. Select the solid's node, so the view shows it, and click the faces to thicken (**Shift**+click to add more). A
   cylinder's round face works, as does a box's top.
2. Choose **Thicken** in the panel that appears. The new node is inserted after the solid, and because the faces came
   from it, Swarf sets Result to **Join** and Target to the solid.
3. Set Thickness and Direction. Out is outwards from the solid.

Joined, a box's top thickened 2 mm makes the box 2 mm taller. For a separate skin, such as a sleeve over a cylinder,
set Result to **New solid**: a cylinder of radius 5 mm with its round face thickened 1 mm out is a tube from radius 5
to 6 mm.

![A cylinder's round face thickened 1 mm outwards as a new solid, a tube round the cylinder.](../../../assets/generated/screens/thickened-skin.png)

## If it goes wrong

- **"These faces are none: the selector selects nothing":** the Faces input selects no faces. Pick them again, or
  check the selector after a change above.
- **"The thickening doesn't touch the target: the result is 2 separate solids"** (a warning, with Join): the target is
  the wrong solid, or the faces aren't on it.
- **"The faces couldn't be thickened by 6 mm":** thickening a curved face inwards, keep the thickness less than its
  radius. A cylinder of radius 5 mm thickened 6 mm in has nothing left to fill, so it fails, saying so.

The [Thicken reference](/swarf/reference/operations/features/op-thicken/) lists every parameter.
