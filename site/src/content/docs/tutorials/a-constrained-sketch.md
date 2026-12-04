---
title: "3. A constrained sketch"
description: Draw in the view, hold the drawing with constraints and dimensions, and drive a size from a number.
sidebar:
  order: 3
---

A constrained sketch is drawn roughly, then held in shape by **constraints** (this line is horizontal, these two
ends meet, these arcs are equal) and **dimensions** (this line is 40 mm long). Kerf's solver moves the drawing to
the nearest shape that meets them all, and says what's still free. Change a dimension and the sketch follows. About
twenty minutes.

## A rectangle to start

1. Start a new graph and add a **Number**, **Value** `50`, named `length`. You'll use it to drive the sketch.
2. Add a **Rectangle** from the palette: a sketch of a 40 × 20 mm rectangle, already finished: each line horizontal
   or vertical, the corners joined, held symmetric about the sketch's origin, and two dimensions, `width` and
   `height`. (A plain **Sketch** starts empty, for drawing your own from the start.)
3. In the inspector, click **Draw in the view**. The view turns to look straight down on the sketch, and a bar above
   it has the tools: **Select** (S), **Line** (L), **Rectangle** (R), **Circle** (C), **Arc** (A), **Tangent arc**
   (Shift+A), **Point** (P), **Polygon** (G), **Slot**, **Rounded rectangle** (U), **Construction** (Q), and **Finish**.
   **Esc** steps back, and leaves sketch mode at the last; [keyboard shortcuts](/swarf/reference/shortcuts/#sketch-mode)
   has sketch mode's other keys.

![Sketch mode: the bar of tools above the view, the sketch from above with its constraint symbols and dimensions, and its nodes in the graph.](../../../assets/generated/screens/sketch-rectangle.png)

Each constraint shows as a symbol by what it holds (H for horizontal, V for vertical, T for tangent, = for equal, ∥ for
parallel, ⊥ for perpendicular),
and each dimension as a line with its value.

## What's free

4. Expand the sketch in the graph (the arrow beside it): each line, constraint and dimension is a node. Select the
   one that reads **Length: bottom = 40 mm** (the dimension named `width`), and press **Delete**.

The sketch is no longer finished: the node warns **Not fully constrained: 1 degree of freedom left**, and the lines
that can still move turn **blue**, drawn lighter than the rest. The bar above the view says **1 free**: click it, and
what can still move is selected, with arrows showing it can only move across. With **Select**, drag the right-hand side:
the rectangle stretches both ways about its middle, and nothing else moves, because the constraints hold it.

![A sketch with something free: the free geometry drawn blue, and the node's warning in the graph.](../../../assets/generated/screens/sketch-rectangle-free.png)

## A dimension that follows a number

5. With **Select**, click the bottom line. The toolbar beside it offers what fits a line: **Horizontal**,
   **Length**, and so on. Click **Length**.

A **Length** dimension appears at the end of the sketch's nodes, set to the line's length now. The sketch is finished
again, and the warning has gone. If its value sits in the way, drag it somewhere clearer with **Select**: the dimension
line follows it, and it stays there.

6. Double-click the new dimension's value in the view (or click it and press **Enter**): a box opens on it, its value
   selected. Type `length` and press **Enter**. The sketch is now 50 mm wide. The box reads what you type as the
   inspector does, so you could set the new **Length** node's **Value** there instead. Name the node `width` if
   you'd like to use it elsewhere: it's one of the sketch's sizes then, `outline.width` from outside if the sketch is named `outline`.
7. Click **Finish**, then add an **Extrude**, **Distance** `4`.

Now select `length`, at the top, and change it to `70`: the sketch and the solid follow.

## The example: a slot

Open the palette's **Example: a constrained sketch, a link**. Its outline is a slot: two lines and two arcs, joined,
the lines tangent to the arcs, the arcs equal, the left arc's centre fixed, and two dimensions, using the numbers
`centres` (which refers to `length` at the top) and `radius` in the sketch.

![The constrained link extruded, its graph showing the length at the top and the sketch's numbers.](../../../assets/generated/screens/constrained-link.png)

Try it: remove **equal** from the drawing's constraints, and the right arc's size becomes free; put it back with
**Equal**, selecting both arcs.

## Drawing at a size

In sketch mode, choose **Line** and click where it starts, then type `30`: the size shows beside the pointer. Press
**Enter** and the line is 30 mm long, towards the pointer, with a **Length** dimension that holds it. A rectangle takes
its width, then **Tab** and its height; a circle its diameter. As the pointer nears an end, a middle or a line, the view
says what a click will hold the new point to (**● End**, **M Midpoint**, **On**), and a line nearly level, upright,
square to the one before or along another says **H**, **V**, **⊥** or **∥**: click, and it's held so. Hold **Alt**
(**Option** on a Mac) to draw exactly where you click.

## Good habits

- Draw near the shape you want: the solver starts from your drawing and goes to the nearest shape that fits.
- Fix one point, or the whole sketch is free to slide.
- When a constraint can't hold with the others, the node's error names them all, and the sketch shows where the
  solver stopped, in red. Remove one of them.

[Sketches](/swarf/concepts/sketches/) explains more, and the
[Sketch](/swarf/reference/operations/sketches/sketch-drawn/) page lists its drawing's words.

**Next:** [make it parametric](/swarf/tutorials/make-it-parametric/), with every size in one place.
