---
title: Fill an opening and close it into a solid
description: Patch a loop of edges with a surface, flat or domed, and enclose surfaces and faces into a solid.
sidebar:
  order: 5
---

A **Patch** is a surface across a loop of edges: a cover over an opening, or the one face that's missing. **Enclose** makes a
solid of the faces that close round it. Use them together for a shape no other feature makes, such as a domed top on a can.

## A domed can

You'll make a can 20 mm across and 20 mm tall, with a top that rises 5 mm in the middle.

1. Add a **Cylinder**, its Diameter 20 mm and Height 20 mm, and name it `can`.
2. Click the edge round its top, and choose **Patch across them** in the panel that appears. That's all a Patch needs: it fills the loop, flat.
3. Under **More options**, add a point to **Through points**: 0 mm, 0 mm, 25 mm. The patch rises to it.
4. Add a **List** (under Structure) with three things in its block: the Patch, a **Faces** node that picks the can's round side, and
   a **Faces** node that picks its bottom.
5. Select the List and add an **Enclose**.

You should see a solid of about 6872 mm³. The faces can be in any order, and which way each one faces doesn't matter.

To add the dome to the can instead, put the Patch and the can's flat top in the List, and set the Enclose's Result to **Join** and
its Target to `can`.

## What can be the loop

- Edges picked on a solid, in any order. Pick every one, so that they join end to end and come back to where they start.
- A sketch of one closed shape, or a closed curve in space, such as a **Polyline**.
- A surface: its open edge.
- A **List** of these, for a loop that runs across several solids.
- An **Opening in faces**, for a hole left between surfaces: give it the faces round the hole, and it finds the edge. If there are several
  openings it lists them. Set **Which** to **The largest**, or to **Nearest a point** and give a point on the edge of the one you mean.
  It remembers which it took, and warns if a change to the part makes it take another.

## Carry on the faces beside it

Set **Beside the loop** to **Carry on faces** and pick the faces beside the loop, on the outside of it. The patch runs on from them with no crease.
Over the flat top of half a ball, that gives the other half.

Set it to **Carry on faces, curvature too** to have the patch bend as they do as well, so a reflection runs on across the join. The loop's other
edges must leave the faces bending as they do: draw them with a [Bridge](/swarf/how-to/join-curves-and-lay-them-on-faces/), not a straight line.
The inspector says how nearly it bends as the faces do, and it warns if that's more than 0.1% off.

A patch can't stand square to its own loop, so it can't carry on the upright walls of a box or a cylinder. Round or slope the tops of the
walls first.

## How close it came

The inspector says how far the patch is off its edges and its points, along how many edges it carries on, and how far it
rises past its edges. A patch must come within a hundred-thousandth of the loop's size (0.0003 mm for a loop 30 mm across), or it's an error.

If a patch is refused as not near enough, you can let it be further off: set **Tolerance** under **More options**, to 0.01 mm say, which is finer than a
printer shows. It has a cost. The patch then only nearly meets what is beside it: a solid you Enclose with it is as far off there, and a later Cut or Join may lose detail as
small as that along its edges. Leave Tolerance empty unless you need it.

A patch faces up, or the way the faces it carries on do. One that bends more than half way round, such as a C-shaped wall, faces outwards.
Where a small change to the shape could turn it over, it warns: check the plain side in the view.
That's the side a **Thicken** set to **Out** adds to.

Most patches take a few seconds. If one is refused because the time ran out, choose a longer **Try for** under **More options**.

## If it goes wrong

- **"The edges don't close into a loop":** the message gives the end that's loose, and how far the next one is. Pick the edge between them.
- **"No patch comes near enough to the edges":** a loop with sharp corners can take only a slight rise. Round its corners with a
  **Fillet** first, or move the points nearer the level of the edges. If the message offers a **Tolerance**, giving it is the quickest way through.
- **"The patch folds back over itself"** (a warning): the loop has a corner that turns inwards. Fill it in two parts, with an edge drawn across
  from that corner.
- **"Seen straight on, the patch reaches … outside its own edges"** (a warning): the loop has a corner that turns inwards and is raised. If
  you didn't mean that, fill it in two parts.
- **"The loop lies on a ball and parts it in two"** (a warning): the patch is always the smaller part of the ball. If you meant the larger, such
  as a belt round it with a slit, fill it in two halves, with an arc drawn across it between them.
- **"The patch is not fully checked"** (a warning): Swarf couldn't tell whether it folds or passes through itself. It found nothing wrong, so
  look it over in the view, or fill the loop in parts.
- **"The patch would pass through itself":** the loop is too twisted for one surface. Fill it in parts, with an edge drawn across it between them.
- **"The patch swells … past its loop"** (a warning): the faces it carries on send it far out. Add a point to hold it in; or, with **curvature too**, set **Beside the loop** to **Free**.
- **"The faces don't close, so they enclose nothing":** the message says whether there's a gap, where it is and how wide, or an
  opening where a face is missing. Fill an opening with a Patch of its edges. A thin strip can be either: if you left out a narrow face,
  such as the ring round a step, pick it and add it to the List.
- **"Two of the faces lie one on the other":** take one out of the list. Two solids that touch each have a face there.

The [Patch](/swarf/reference/operations/features/op-patch/) and [Enclose](/swarf/reference/operations/features/op-enclose/) references list every
parameter.
