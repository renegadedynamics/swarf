---
title: "2. A link from a sketch"
description: Start from a slot, cut a hole in it, extrude it, and add a boss on its top face.
sidebar:
  order: 2
---

Many parts are a flat shape made thick. You'll start from the palette's **Slot**, cut a hole in it, extrude it 8 mm,
then add a boss on its top face and join it on. About fifteen minutes; the finished graph is the palette's
**Example: a link, sketched and extruded**.

A sketch is drawn on a plane, XY unless you choose another, in millimetres, with its origin at (0, 0).

## The outline

The palette has **starter sketches**: a Rectangle, a Circle, a Polygon, a Slot, a Rounded rectangle and a Trapezoid. Each is a
**Sketch** node holding the shape, already finished: held in place, centred on the sketch's origin, and sized by
**named dimensions** you can change. (A plain **Sketch** starts empty, for a shape of your own.)

1. Start a new graph (**Ctrl+N**), and add a **Slot** from the palette. Name it `outline`.
2. Expand it in the graph (the arrow beside it) to see what it holds: two lines, two arcs, the constraints that
   keep them a slot, and two dimensions, `centres` and `radius`. Select `centres` and set its **Value** to `50`, then
   `radius` to `10`. The slot is now 50 mm between its ends' centres and 20 mm wide: a **sketch** of **1,314 mm²**.

![The slot starter, its centres and radius set: the link's flat face in the view.](../../../assets/generated/screens/link-outline.png)

You can also click **Draw in the view** in the inspector and change the sketch there: see
[a constrained sketch](/swarf/tutorials/a-constrained-sketch/).

## The hole

3. Add a **Circle** from the palette, and set its `diameter` to `10`. It's centred on the origin. Name it `circle`.
4. Add a **Move**, **By** `25`, `0`, `0`, named `hole`: the centre of the slot's right end. Move works on a
   sketch as it does on a solid, and gives a sketch.
5. Add a **Cut**. Its **Tool** is the node before it, the moved circle (marked ↑ in the Tool list), and its
   **Target** the nearest sketch above that the tool wasn't made from: the outline (node 1). Neither needs choosing:
   a Cut of sketches is the same node as a Cut of solids.
   Name it `profile`. The result is the outline with a hole, **1,236 mm²**.

![The link's face with its hole, the cut selected.](../../../assets/generated/screens/link-profile.png)

## Make it solid

6. Add an **Extrude**, **Distance** `8`, named `link`. Its **Profile** is the node before it, the sketch. The sketch becomes a solid 8 mm thick:
   **9,885 mm³**.

![The link extruded 8 mm, with its hole through it.](../../../assets/generated/screens/link-extruded.png)

## A boss on top

To sketch on a face, Swarf needs to know which face. Picking it and keeping the pick as a node does that.

7. In the view, click the link's top face, then click **Selector node** in the sidebar. A node appears that selects
   **Top faces**: the faces highest up, so it still finds the top if you change the thickness.
8. Add a **Rounded rectangle** from the palette, named `boss`, and set its `width` to `14`, its `height` to `10`
   and its `radius` to `3`.
9. Select `boss` and set its **Plane** to the selector node (node 6). The sketch is now drawn on the top face, its
   origin over the model's origin: the middle of the slot, between its two ends. (With the top face picked, a Sketch
   added from the palette, or **Sketch here** beside the pick, is drawn on it from the start.)
10. Add an **Extrude**, **Distance** `4`. A new extrusion on a face starts as **Join**, with **Target** the
    solid the face belongs to: the boss is joined to the link in the same node. Name it `part`.

![The finished link, its boss on top, with every node of the graph.](../../../assets/generated/screens/link-finished.png)

The finished part is **10,414 mm³**.

## What you've learnt

- Starter sketches: a shape, finished and sized by named dimensions you change in the graph.
- A sketch is drawn on a plane, which can be a face of the model.
- Sketches can be moved, joined, cut and intersected, as solids can.
- **Extrude** makes them solid, and can join, cut or intersect a target in the same node:
  [new solid, join, cut and intersect](/swarf/concepts/new-solid-join-cut-intersect/).
- A selector node keeps a pick as a rule: [picking and selectors](/swarf/concepts/picking-and-selectors/).

**Next:** [a constrained sketch](/swarf/tutorials/a-constrained-sketch/), drawn in the view and held by its
dimensions.
