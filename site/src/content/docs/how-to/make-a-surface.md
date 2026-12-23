---
title: Make a surface through curves
description: Loft a surface with no thickness through open curves, then thicken it into a solid or split a part along it.
sidebar:
  order: 5
---

A **Surface loft** makes a surface through a list of curves, in order. A surface has no thickness and encloses nothing.
Use it for a shape that's easier to say as a skin: a sail, a wing, a curved panel, or the curved cut between a
box and its lid.

## Steps

You'll make half a pipe, 20 mm across and 30 mm long.

1. Add a **Sketch**, draw a half circle with **Three-point arc**, 20 mm across, and name it `arch`. Leave it open: don't join its ends.
2. Add a **List** (under Structure). In its block, add two **Place** nodes, both with Sketch `arch`: one on XY, one on
   `XY + 30 mm`.
3. Select the List and add a **Surface loft**. It takes the list as its Sections.

The view shows the surface, one side plain and the other darker with stripes. The plain side is the one it faces. The inspector gives its area, on
one side, and the length of its open boundary. Its Volume is "none".

## What can be a section

- A sketch of lines, arcs or splines joined end to end, in one run.
- A curve in space: **Line in space**, **Polyline**, **Curve through points** or **Curve from edges**.
- Edges picked on a solid, by an **Edges** node.
- A point, first or last: a **Vector**.

They must be all open or all closed. Closed ones, such as circles, make a tube with open ends.

**Between sections**, **Start** and **End** work as they do for a [loft](/swarf/how-to/loft-between-shapes/). There's no
taper. To run on from a solid with no crease, make a section of its edges, set **Start** to **Carry on faces**, and pick the
faces beside those edges.

Selected, it shows which point of each curve is joined to which of the next, and its Result says how far it bulges, twists and leans, as a
[loft's does](/swarf/how-to/loft-between-shapes/#see-what-it-did).

**Join corners** also says which end of each open curve goes with which. **By shape** joins the nearer ends.
If it says it can't tell, choose **In drawing order**, which starts each curve at the end you drew first, or name an end on every
curve and choose **At named points**.

## Make it solid

Add a **Thicken** after it, and set a Thickness. **Out** is the plain side in the view, **In** the striped side, and
**Each side** goes both ways.

At a corner, choose the side inside it: on the outside, the walls part and leave a gap, and Swarf warns you. A zigzag, or
**Each side** of a corner, always has an outside, so round its corners in the curves first.

## Move or mirror it

**Move**, **Rotate** and **Mirror** take a surface and give one. Its plain side goes with it: mirrored, the plain side is the mirror
image of the plain side, so **Out** still goes to the same side of the wall. Leave a Mirror's Result at **New solid**, as a surface
can't be joined to anything. To join two mirrored halves, thicken one and mirror the solid. A flat surface mirrored in its own
plane stays where it is, but **Out** and **In** change places.

Each takes one surface, not a list with a surface in it: choose the surface itself, and add another Move for the next one.

## Split a part along it

1. Make the surface larger than the part all round, so it passes right through.
2. Add a **Split** with the part as its Shape, and choose the surface as its **Plane**.
3. Set **Keep** to **Both** for two pieces. **Top** is the side the surface's plain side faces.

## If it goes wrong

- **"… can't take skin, a surface":** Thicken, Split, Patch, Enclose, Move, Rotate and Mirror work on a surface, and nothing else does. Thicken it, and
  use the solid. To make it larger, change the curves it goes through.
- **"The surface closes on itself all round, so it encloses a space":** use **Loft**, which makes a solid of it.
- **"Section 1's curves are 2 separate runs":** join them end to end, or make a surface of each.
- **The export refuses it:** STL, 3MF and glTF hold solids. Thicken it, or export STEP or BREP, which hold surfaces. Swarf can't
  import a surface yet, so keep the Swarf file.

To cover an opening with a surface, or close surfaces into a solid, see [Fill an opening and close it into a solid](/swarf/how-to/fill-an-opening/).

The [Surface loft reference](/swarf/reference/operations/features/op-surface-loft/) lists every parameter.
