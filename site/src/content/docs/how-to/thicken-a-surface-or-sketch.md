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
2. Add a **Thicken**. It takes the sketch before it, whole: there is nothing to choose. (Added after a solid, it
   chooses none of the solid's faces for you, and offers its top faces first: [picking and
   selectors](/swarf/concepts/picking-and-selectors/).)
3. Set Thickness, say 2 mm, and choose a Direction:
   - **Out**: up from the sketch, along its normal (the sketch's Z).
   - **In**: down from it.
   - **Each side**: the thickness on each side, so the plate is twice as thick. (Extrude's **Symmetric** is not the same:
     it puts half its distance on each side.)

You should see a 40 × 30 × 2 mm plate. The result is a new solid; to add it to another solid in the same node, set
Result to **Join** and Target to that solid.

For a flat plate this is the same as [Extrude](/swarf/reference/operations/features/op-extrude/).
Thicken earns its place on faces that aren't flat.

## A skin over a solid's faces

1. Select the solid's node, so the view shows it, and click the faces to thicken (**Shift**+click to add more). A
   cylinder's round face works, as does a box's top.
2. Choose **Thicken** in the panel that appears. The new node is inserted after the solid, and because the faces came
   from it, Swarf sets Result to **Join** and Target to the solid.
3. Set Thickness and Direction. Out is outwards from the solid.

Joined, a box's top thickened 2 mm makes the box 2 mm taller. For a separate skin, such as a sleeve over a cylinder,
set Result to **New solid**: a cylinder of diameter 10 mm with its round face thickened 1 mm out is a tube from 10 to
12 mm across.

To thicken faces that point different ways all to the same side, set Direction to **To one side** and **Towards** to an
axis: with Z, a box's top and bottom faces both grow upwards. **To the other side** sends them down instead. A face with no one side that way, such as a wall that runs
along Z or a cylinder's side that goes more than half way round, is an error that says which face.

![A cylinder's round face thickened 1 mm outwards as a new solid, a tube round the cylinder.](../../../assets/generated/screens/thickened-skin.png)

## A surface made a solid

A [Surface loft](/swarf/how-to/make-a-surface/) or a [Patch](/swarf/how-to/fill-an-opening/) makes a surface with no thickness. Add a **Thicken** after it, and it takes the
whole surface. **Out** is the side drawn plain in the view, and **In** is the darker, striped side.

## If it goes wrong

- **"The thickness is more than there is room for: two walls of the surface run into each other"** (a warning): use a
  smaller Thickness, unless the walls are meant to join. Swarf says the same of **"a curved wall of the surface"** that bends
  too tightly for its thickness: use a smaller Thickness, or make the bend wider.
- **"These faces are none: the selector selects nothing":** the Faces input selects no faces. Pick them again, or
  check the selector after a change above.
- **"The thickening doesn't touch the target: the result is 2 separate solids"** (a warning, with Join): the target is
  the wrong solid, or the faces aren't on it.
- **"The faces couldn't be thickened by 6 mm":** thickening a curved face inwards, keep the thickness less than its
  radius. A cylinder 10 mm across thickened 6 mm in has nothing left to fill, so it fails, saying so.

- **"The faces turn by 90° at …"** (a warning): each face is thickened square to itself, so two that meet at a corner
  leave a gap on the outside of it: separate solids, a groove with Join, or a rib with Cut. Round the corner first with a
  [Fillet](/swarf/reference/operations/features/op-fillet/), and pick its rounded face as well. For a surface, choose the other of
  **Out** and **In**, so the thickness goes to the inside of the corner; if the corners turn both ways, round them in the curves it
  goes through. A turn of less than a degree leaves a gap too narrow to matter to most prints, and the warning says how
  wide. To grow the sides of text without one, [Offset](/swarf/reference/operations/sketches/op-offset/) the text and
  extrude that.
- **"The solid has a corner sharper than a right angle at …"** (a warning): the end of the thickness comes out through the
  face beside it. Thickening in for a new solid, try **Intersect** for the Result, with the solid as its Target, to keep
  only what is inside it; at a curved face, such as a slanted hole's, that may be refused. For a surface, round the corner in the curves it goes through.

The [Thicken reference](/swarf/reference/operations/features/op-thicken/) lists every parameter.
