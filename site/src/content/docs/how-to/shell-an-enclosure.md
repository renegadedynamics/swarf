---
title: Shell an enclosure
description: Hollow a solid to a wall thickness, leaving its top open, to make a box or an enclosure.
sidebar:
  order: 1
---

You'll make an open-topped box, 60 × 40 × 25 mm on the outside with 2 mm walls: the start of an enclosure for a small
board.

## Steps

1. Open the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac, or **Space**) and add a **Box**. Set its Length to 60 mm, Width to 40 mm and Height
   to 25 mm.
2. With the box's node selected, add a **Shell** from the palette. A new Shell node has no openings chosen, and
   hollows nothing until you choose: in the inspector, choose **Top faces** under Openings. The solid it hollows is
   the one those faces are of, the box, so it makes an open box.
3. Set Thickness to the wall you want (2 mm is the default).
4. Leave Walls on **Inside** to keep the box's outside size and grow the walls inwards. Choose **Outside** to keep the
   box as the cavity and put the walls round it: useful when the inside size is what matters, such as a board's
   footprint.

To leave a different face open, or more than one, select the box's node, click the face in the view (**Shift**+click
to add more), and choose **Shell, open here** in the panel that appears. Swarf offers the selectors that pick exactly
those faces; the simplest is chosen.

A Shell has no Shape to set. Its **Openings** input shows, in the inspector, the solid the faces are **Of**, how many
it selects, and the selector's steps; to hollow another solid, choose it under **Of**.

![A 60 × 40 × 25 mm box shelled with 2 mm walls, open at the top, the Shell node selected.](../../../assets/generated/screens/shell-open-box.png)

## What you should see

The box, hollow, with its top open. Inside, the cavity is 56 × 36 mm and 23 mm deep: the walls and the floor are each
2 mm. With Outside, the walls are 2 mm round a 60 × 40 mm cavity and their outer edges are rounded, since they keep
2 mm from the box's corners. For square edges, set **Corners** to **Sharp** under More options.

Round the box's vertical edges with a [fillet](/swarf/how-to/round-and-bevel-edges/) before the Shell node, and the
inside corners follow.

## If it goes wrong

- **"The shell couldn't be made with walls 21 mm thick"** means the walls are too thick for the shape: in this 40 mm wide
  box, walls over 20 mm leave no room for a cavity. Make the walls thinner.
- **"The shell doesn't close: its wall stops … short of an open face"** can happen where a side leans out, or curves, up to the opening and the wall is thick. Make the wall
  thinner; or cut a smaller copy of the shape from a larger one, both running past the opening.
- **"The shell doesn't open: the solid curves smoothly into an open face":** the edges round the opening were rounded first. Shell the solid, then round its rim.
- **"The shell doesn't close: Kerf couldn't bring its walls … and an open face together"** can happen where the open face is curved, such as a dish in a lid. Leave a flat face
  open instead, or cut a smaller copy of the shape from a larger one.
- **"The shell came out wrong: its walls … are only … at an inside corner":** with Corners set to Sharp, Kerf can leave a wall too thin where several slanted faces meet. Use thinner
  walls, or set Corners to **Rounded**. Where Swarf can't measure the corners it says so in a warning: look them over with a section.
- **"The shell came out wrong: it holds … mm³, and walls … mm thick can hold no more than … mm³ there":** Kerf can fill in too much of a round bar cut by slanted faces. Shell the
  solid before those cuts. Or cut a smaller copy from it, running past the opening.
- **Nodes below say "Not run"** when the Shell node fails. Fix the Shell node and they work again.
- **A selector warning** ("picked by number") means no selector picks exactly those faces, so the faces are stored by
  number. After a change above, the numbers can mean other faces; check the openings after changing the box.
- **"No faces chosen yet: nothing is hollowed"** (a warning): the Openings selector has no rule yet, so the node gives
  the solid as it was. Pick the faces to leave open, or choose steps in the inspector.

The [Shell reference](/swarf/reference/operations/features/op-shell/) lists every parameter.
