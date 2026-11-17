---
title: "2. A link from a sketch"
description: Draw an outline, cut a hole in it, extrude it, and add a boss on its top face.
sidebar:
  order: 2
---

Many parts are a flat shape made thick. You'll draw a link's outline segment by segment, cut a hole in it, extrude it
8 mm, then sketch a boss on its top face and join it on. About fifteen minutes; the finished graph is the palette's
**Example: a link, sketched and extruded**.

Sketches are drawn on the XY plane, in millimetres, with the origin at (0, 0).

## The outline

An outline is drawn a segment a node, each starting where the last one ended.

1. Start a new graph (**Ctrl+N**), and add a **Line** from the palette: **From** `0`, `-10`, **To** `50`, `-10`.
   Name it `outline`.
2. Add a **Tangent arc to**, **To** `50`, `10`. It carries on in the direction the line ends in, with no corner: a
   half circle round the end.
3. Add a **Line to**, **To** `0`, `10`: back along the top.
4. Add a **Close**, named `profile`. It joins the end to the start with a straight line and makes the face inside:
   a **sketch** of **1,157 mm²**.

![The outline's four nodes, Close selected: the link's flat face in the view.](../../../assets/generated/screens/link-outline.png)

If Close says the outline doesn't make a face, its segments don't join into one loop: check each one starts where
the last one ended.

## The hole

5. Add a **Circle**, **Radius** `5`. It's centred on the origin.
6. Add a **Move sketch**, **Offset** `50`, `0`, `0`, named `hole`: the arc's centre.
7. Add a **Sketch cut**: its **Sketch** is the profile (node 4) and its **Tool** the node above, the moved circle.
   The result is the outline with a hole, **1,079 mm²**.

![The link's face with its hole, the sketch cut selected.](../../../assets/generated/screens/link-profile.png)

## Make it solid

8. Add an **Extrude sketch**, **Distance** `8`, named `link`. The sketch becomes a solid 8 mm thick:
   **8,628 mm³**.

![The link extruded 8 mm, with its hole through it.](../../../assets/generated/screens/link-extruded.png)

## A boss on top

To sketch on a face, Swarf needs to know which face. Picking it and keeping the pick as a node does that.

9. In the view, click the link's top face, then click **Selector node** in the sidebar. A node appears that selects
   **Top faces**: the faces highest up, so it still finds the top if you change the thickness.
10. Add a **Rounded rectangle**, `14` × `10`, corner radius `3`.
11. Add a **Place on a face**: its **Sketch** is the node above, and its **Face** the selector node (node 9). The
    rectangle moves onto the top face, centred on it.
12. Add an **Extrude sketch**, **Distance** `4`. A new extrusion on a face starts as **Join**, with **Target** the
    solid the face belongs to: the boss is joined to the link in the same node. Name it `part`.

![The finished link, its boss on top, with every node of the graph.](../../../assets/generated/screens/link-finished.png)

The finished part is **9,157 mm³**.

## What you've learnt

- Outlines: a line, then segments that each carry on from the last; **Close** makes the face.
- Sketches can be moved, joined, cut and intersected, as solids can.
- **Extrude sketch** makes them solid, and can join, cut or intersect a target in the same node:
  [new solid, join, cut and intersect](/swarf/concepts/new-solid-join-cut-intersect/).
- A selector node keeps a pick as a rule: [picking and selectors](/swarf/concepts/picking-and-selectors/).

**Next:** [a constrained sketch](/swarf/tutorials/a-constrained-sketch/), drawn in the view and held by its
dimensions.
