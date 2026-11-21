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

1. Press **Ctrl+K** (**Cmd+K** on a Mac), or **Space**, to open the palette, type `box`, and press **Enter**. A node appears: a 10 mm cube.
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

![Four upright edges picked on the plate, with the suggestions and the Fillet and Chamfer buttons.](../../../assets/generated/screens/bracket-corners-picked.png)

6. Click **Fillet**. A fillet node is added after the plate, rounding those edges by 1 mm.
7. Set its **Radius** to `6`.

The result is **31,753 mm³**: a little less, as the corners are gone.

## The boss

8. With the fillet node selected, add a **Cylinder** from the palette: **Diameter** `26`, **Height** `18`, named
   `boss`. A new cylinder stands on the XY plane, as the plate does, centred over the origin, so it rises 10 mm above
   the plate.
9. Add a **Join**. It needs no setting up: its **Tool** is the node before it, the boss, and its **Target** the
   nearest solid above that the boss wasn't made from, the plate with its rounded corners (node 2). That's the order
   you built them in: the body, then the tool, then Join. Look in the inspector to see both, the node before marked
   with an arrow (↑). If a Join or a Cut ever has the two the wrong way round, **Swap target and tool** exchanges them.

![The graph with four nodes, the join selected: the plate with its rounded corners and the boss on top.](../../../assets/generated/screens/bracket-boss.png)

**37,062 mm³**: the plate and the boss together.

## The hole

10. Add a **Cylinder**, **Diameter** `14`, **Height** `60`, named `bore`, and set its **Align** to **Centre**: it is
    then centred on the origin, reaching as far below the plate as above, so it passes right through.
11. Add a **Cut**. Again its **Tool** is the node before it, the bore, and its **Target** the solid above that, the join
    (node 4): the bore is cut from the bracket.

Turn on **Tool**, under the view, to see the cut's tool, see-through: it shows what was taken away.

## Smooth top edges

12. Select the cut node and add a **Fillet**. A new fillet has no edges chosen yet, and rounds nothing until you
    choose: Swarf never chooses for you. So the view goes straight to choosing them: it shows the bracket, only edges
    light up under the pointer, and the bar above the view says Click the edges to round. Click the boss's top edge,
    its outer rim, and not the bore's mouth inside it. The bar says what Swarf keeps: not "this edge", but a rule,
    the outer edges of the top faces, which still finds the rim if the boss changes size. Press **Enter** (or click
    **Done**) to keep it. Then set its **Radius** to `1.5`.

    You could choose the rule in the inspector instead: under **Edges** it offers **Outer edges of the top faces**
    first, and **Top edges**, which would round the bore's mouth too.

![The bracket with its bore cut and its top edges rounded.](../../../assets/generated/screens/bracket-rounded.png)

## The slot

13. Add a **Box**, `40` × `6` × `20`, named `slot`, its **Align** **Centre**, so it too goes right through.
14. Add a **Move**, **By** `0`, `-18`, `0`, to put it near the plate's front edge.
15. Add a **Cut**. Its tool is the moved slot and its target the rounded bracket (node 7), the nearest solid above that
    isn't the slot or its move. Name it `bracket`.

![The finished bracket: rounded plate, boss with its bore, and the slot.](../../../assets/generated/screens/bracket-finished.png)

The finished bracket is **32,333 mm³**.

## Try changing it

Select the plate and set its **Length** to `100`. Every node after it follows: the corners are still rounded (the
fillet's rule finds the new edges), and the boss and slot stay in place. Undo with **Ctrl+Z** ([every key](/swarf/reference/shortcuts/)).

Now add a step in the middle. Select the first fillet (node 2) and add a **Chamfer**. The view goes to choosing its
edges, as for the fillet; this time, choose **Top edges** for it in the inspector, which ends the choosing too. It bevels the top edges of the rounded plate, and because it carries that solid on, it takes its place for what comes after: a message says
"1 input now uses chamfer1: join1's target". (Swarf named the join `join1`, and the first fillet `fillet1`, when nodes
further down came to use them.) The boss is now joined to the chamfered plate, and everything below follows. **Put
back** in the message would leave the join on the plain rounded plate; Ctrl+Z undoes the lot. Then select the chamfer
and press **Delete**: Swarf asks first, "Delete chamfer1? join1 will join to fillet1 instead", and deleting it puts
the bracket back as it was.

## Print it

Save the graph with **Ctrl+S**: a `.swarf` file keeps every node, so you can change it later. To print it, use the
palette's **Export as STL** or **Export as 3MF**: with `bracket` selected they write it, and the message says which
node was written. (With a node selected that has no solid, they write the graph's result, the last node's.)

**Next:** [a link from a sketch](/swarf/tutorials/a-link-from-a-sketch/), where the shape starts as a drawing.
