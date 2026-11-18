---
title: Loft between shapes
description: Make a solid that passes through sketches placed one above another, such as a square becoming round.
sidebar:
  order: 4
---

A loft makes a solid through a list of sketches, in order. You'll make a transition 15 mm tall from a 20 mm square at
the bottom to a 10 mm circle at the top: the shape of a duct adapter or a funnel.

## Steps

1. Add a **Rectangle** from the palette (**Ctrl+K**), and name it `square`. Expand it in the graph and set its
   `width` and `height` dimensions to 20 mm.
2. Add a **Circle**, its `diameter` 10 mm, and name it `round`.
3. Add a **List** (under Structure). A list holds its items as nodes in a block under it.
4. Click the **+** button in the list's block ("Add a node to items") and add **Place on a plane**. Set its Sketch to
   `square`, its Plane to XY and its Offset to 0 mm.
5. Add a second **Place on a plane** to the block the same way, with Sketch `round` and Offset 15 mm.
6. Select the List node and add a **Loft**. It goes after the list, not inside it, and takes the list above as its
   Sections.

Each section has to be placed where it belongs: the sketches are drawn on XY about the origin, and Place on a plane
lifts each to its height. The loft passes through the sections in the list's order, so with three or more, put them in
the order the solid runs, bottom to top here. Use **Alt+Up** and **Alt+Down** to reorder nodes in the block.

![A loft from a 20 mm square at the bottom to a 10 mm circle 15 mm above it, the graph showing the list's block with its two placed sketches.](../../../assets/generated/screens/loft-square-to-round.png)

## What you should see

A solid rising from the square to the circle, its sides smooth. Turn on **Ruled** for straight sides between
neighbouring sections; with three or more sections the difference shows at the middle ones, where a smooth loft
curves through and a ruled one has a crease.

## If it goes wrong

- **"A loft needs at least two sections; the list has 1":** add another placed sketch to the list's block.
- **"Sections must all be sketches; item 1 is …":** an item in the list isn't a sketch. Items count from 0, so item 1
  is the second node in the block.
- **"The sections can't be lofted: …":** every section must have the same number of holes. A square with a hole in it
  can't loft to a plain circle.
- **"loft failed: The loft encloses no volume: its sections lie in one plane":** the sections are all at the same
  height. Check each Place on a plane's offset.

The [Loft reference](/swarf/reference/operations/features/op-loft/) lists every parameter;
[List](/swarf/reference/operations/structure/value-list/) and
[Place on a plane](/swarf/reference/operations/sketches/sketch-place/) are there too.
