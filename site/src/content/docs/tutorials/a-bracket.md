---
title: "1. A bracket"
description: Your first part, node by node - a plate, rounded corners, a boss, a hole and a slot.
sidebar:
  order: 1
---

You'll build a bracket for a 3D printer: a plate with rounded corners, a raised boss with a hole through it, and a slot.
It takes about fifteen minutes, and teaches the graph, the inspector, picking, and combining solids. The finished
graph is the palette's **Example: a bracket**, if you want to compare.

## The plate

1. Press **Ctrl+K** (or **Space**) to open the palette, type `box`, and press **Enter**. A node appears: a 10 mm cube.
2. In the inspector, set **Length** to `80`, **Width** to `50` and **Height** to `8`. A length without a unit is in the
   document's unit, millimetres to begin with; type `1 in` or `2 cm` for another, and it keeps it.
3. In the graph, double-click the box's name (a faint *name*, or press **F2**), type `plate` and press **Enter**. Names
   make nodes easy to find and to refer to.

![The graph with one node, plate, a box 80 × 50 × 8 mm, and the plate in the view.](../../../assets/generated/screens/bracket-plate.png)

The node's result says **solid, 32,000 mm³**: 80 × 50 × 8.

## Rounded corners

4. In the view, click one of the plate's four upright corner edges. The sidebar shows **1 edge picked**, with ways to
   describe it and what you can do with it.
5. Click **Select similar**: all four upright edges are picked, and the first description, **edges › parallel to Z**,
   is chosen. That's a rule rather than a list, so it still finds the right edges if the plate changes size.
6. Click **Fillet**. A fillet node is added after the plate, rounding those edges by 1 mm.
7. Set its **Radius** to `6`.

![Four upright edges picked on the plate, with the suggestions and the Fillet and Chamfer buttons.](../../../assets/generated/screens/bracket-corners-picked.png)

The result is **31,753 mm³**: a little less, as the corners are gone.

## The boss

8. With the fillet node selected, add a **Cylinder** from the palette: **Radius** `13`, **Height** `14`, named `boss`.
   A cylinder is centred on the origin, so half of it is below the plate.
9. Add a **Move** after it: set **By** to `0`, `0`, `7`. It moves the node before it, the boss, up so it sits on the
   plate.
10. Add a **Join**. Its **Target** is the solid the tool is joined to: choose the fillet node (node 2) from the list. Its
    **Tool** is the moved boss: choose it from the Tool list, where the node before is marked with an arrow (↑).

![The graph with five nodes, the join selected: the plate with its rounded corners and the boss on top.](../../../assets/generated/screens/bracket-boss.png)

**37,062 mm³**: the plate and the boss together.

## The hole

11. Add a **Cylinder**, **Radius** `7`, **Height** `60`, named `bore`: tall enough to pass right through.
12. Add a **Cut**: **Target** the join (node 5), **Tool** the bore, the node before it (↑ in the list). The bore is cut
    from the bracket.

Turn on **Tool**, under the view, to see the cut's tool, see-through: it shows what was taken away.

## Smooth top edges

13. Select the cut node and add a **Fillet**. A new fillet starts with **the top edges of the node before it**, which is
    what we want: set its **Radius** to `1.5`.

![The bracket with its bore cut and its top edges rounded.](../../../assets/generated/screens/bracket-rounded.png)

## The slot

14. Add a **Box**, `40` × `6` × `20`, named `slot`.
15. Add a **Move**, **By** `0`, `-18`, `0`, to put it near the plate's front edge.
16. Add a **Cut**: **Target** the rounded fillet (node 8), **Tool** the moved slot. Name it `bracket`.

![The finished bracket: rounded plate, boss with its bore, and the slot.](../../../assets/generated/screens/bracket-finished.png)

The finished bracket is **32,311 mm³**.

## Try changing it

Select the plate and set its **Length** to `100`. Every node after it follows: the corners are still rounded (the
fillet's rule finds the new edges), and the boss and slot stay in place. Undo with **Ctrl+Z**.

## Print it

Save the graph with **Ctrl+S**: a `.swarf` file keeps every node, so you can change it later. To print it, use the
palette's **Export as STL** or **Export as 3MF**: they write the graph's result, the last node's.

**Next:** [a link from a sketch](/swarf/tutorials/a-link-from-a-sketch/), where the shape starts as a drawing.
