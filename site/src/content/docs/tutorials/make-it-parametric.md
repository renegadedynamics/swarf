---
title: "4. Make it parametric"
description: Put the sizes you choose in an inputs group, work out the rest from them, and change the part in one place.
sidebar:
  order: 4
---

A part is easier to change when the sizes you choose are together, at the top, by name, and every node uses them. You'll
make a spacer that way: a plate with rounded corners and a hole, its sizes in a group named `inputs`. About fifteen
minutes; the finished graph is the palette's **Example: a parametric spacer**.

## The inputs

A **group** is a node that holds other nodes, used elsewhere by name with a dot:
`inputs.length`.

1. Start a new graph and add a **Group** from the palette. Name it `inputs`.
2. Click the **+** beside its **nodes** to add a node inside it: a **Number**, **Value** `60`, named `length`.
3. Add four more the same way: `width` `30`, `thickness` `5`, `corner` `4`, and `hole` `8` (the hole's diameter).

## Values worked out

Some sizes follow from others. Keep those in a second group, so it's clear which you set and which are worked out.

4. Add another **Group** after `inputs`, named `derived`.
5. Inside it, add a **Number**, and type `inputs.thickness + 15` in its **Value**: how long the bore must be to pass
   right through, with room to spare. Name it `bore_length`. It's 20 mm, shown under the box: a length and a length
   make a length.

## The part

6. Select `derived` and add a **Box**. For **Length**, **Width** and **Height**, choose `inputs.length`,
   `inputs.width` and `inputs.thickness` in each one's list. Name it `plate`.
7. Pick one upright edge, **Select similar**, **Fillet**, as in [the bracket](/swarf/tutorials/a-bracket/), and set
   its **Radius** to `inputs.corner`.
8. Add a **Cylinder**, **Diameter** `inputs.hole`, **Height** `derived.bore_length`, named `bore`, and set its
   **Align** to **Centre**, so it comes out of the plate on both sides. A cylinder is sized by its diameter, the size you
   measure with callipers.
9. Add a **Cut**. Its **Tool** is the bore, the node before it, and its **Target** the fillet (node 4), the solid above
   it. Name it `spacer`.

![The spacer: the inputs and derived groups at the top of the graph, each node using them by name, and the part in the view.](../../../assets/generated/screens/spacer.png)

The spacer is **8,680 mm³**. Worked by hand: 60 × 30 × 5 is 9,000; each rounded corner takes 16 − 4π mm² off the
plan, four of them 5 mm deep; the hole takes 16π × 5. The π's cancel, leaving 9,000 − 320.

## Change it in one place

10. Select `length` inside `inputs`, and set it to `100`. The view is empty, as a number has no shape.
11. Select `spacer` to see the part.

![The same graph with the length 100: the plate longer, the corners and the hole as they were.](../../../assets/generated/screens/spacer-longer.png)

Every node that uses it follows: **14,680 mm³**, 100 × 30 × 5 − 320. Try the hole, or the corners.

## Why groups

- **One place for what you choose.** Anyone opening the graph sees the sizes first, by name.
- **Names don't clash.** A name inside a group belongs to it: an enclosure's `base` and `lid` groups can each have
  a node called `body`, used from outside as `base.body` and `lid.body`.
- **Claude keeps graphs this way too,** when it designs for you: [working well with Claude](/swarf/claude/working-well-with-claude/).

[Names and groups](/swarf/concepts/names-and-groups/) says more.

**Next:** [patterns and programs](/swarf/tutorials/patterns-and-programs/), where a loop makes the holes.
