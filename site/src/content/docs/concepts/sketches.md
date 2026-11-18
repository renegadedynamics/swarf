---
title: Sketches
description: Flat shapes to extrude, revolve or sweep, built from ready-made shapes and outlines, or drawn freely and held by constraints and dimensions.
sidebar:
  order: 6
---

A **sketch** is a flat shape: one or more faces, with no thickness. Most parts start as one. You sketch a profile,
then [extrude](/swarf/reference/operations/features/op-extrude-sketch/) it into a solid,
[revolve](/swarf/reference/operations/features/op-revolve/) it round an axis, or
[sweep](/swarf/reference/operations/features/op-sweep/) it along a path. Swarf has two ways to make one: building it
from shapes and lines, node by node, and drawing it freely and holding it in place with constraints.

## Plain sketches

Ready-made shapes, such as [Rectangle](/swarf/reference/operations/sketches/sketch-rectangle/),
[Circle](/swarf/reference/operations/sketches/sketch-circle/),
[Slot](/swarf/reference/operations/sketches/sketch-slot/),
[Polygon](/swarf/reference/operations/sketches/sketch-polygon/) and
[Text](/swarf/reference/operations/sketches/sketch-text/), are each one node, drawn centred on the origin in the XY
plane. You combine them as you would solids, with
[Sketch union](/swarf/reference/operations/sketches/sketch-union/),
[Sketch cut](/swarf/reference/operations/sketches/sketch-cut/) and
[Sketch intersection](/swarf/reference/operations/sketches/sketch-intersect/), and put each where it belongs with
[Move sketch](/swarf/reference/operations/sketches/sketch-move/). A plate with a hole is a rectangle, a circle moved
to where the hole goes, and a sketch cut.

## Outlines

For a shape of your own, draw an **outline** a segment at a time. [Line](/swarf/reference/operations/outlines/outline-line/)
starts one; each later node, such as [Line to](/swarf/reference/operations/outlines/outline-line-to/) or
[Tangent arc to](/swarf/reference/operations/outlines/outline-tangent-arc-to/), carries on from where the last one ended.
[Close](/swarf/reference/operations/outlines/outline-close/) adds a line back to the start if needed and makes the
face inside. An outline that crosses itself is an error, not a strange face.

[Regions](/swarf/reference/operations/outlines/sketch-regions/) is the other way to finish: give it outlines, sketches,
or a list of them, crossing or dividing each other, and it makes a face of every region they enclose, largest first.
Curves that enclose nothing are named in a warning.

## Placing on planes and faces

Sketches are drawn in XY. [Place on a plane](/swarf/reference/operations/sketches/sketch-place/) stands one on the XZ
or YZ plane instead, moved along the plane's normal by an offset. [Place on a face](/swarf/reference/operations/sketches/sketch-on-face/)
puts it on a flat face of a solid, its origin at the face's centre. Extrude a sketch placed on a face and Swarf joins
the result to that solid, or cuts it in if you choose Cut (see
[new solid, join, cut and intersect](/swarf/concepts/new-solid-join-cut-intersect/)).

## Constrained sketches

A [Sketch](/swarf/reference/operations/sketches/sketch-constrained/) is a drawing of lines, circles and arcs. You draw
it roughly, then say how it must be: this line horizontal, these two equal, this arc tangent to that line, this length
40 mm. Kerf's solver moves the drawing to fit.

Everything in it is a node, listed under the sketch: each point, line, circle and arc, where you drew it; each
constraint and dimension that holds them; and any **Number** or **Calculate** nodes its dimensions use. A new sketch
starts collapsed, saying what's in it, since you'll usually fill it by drawing in the view; expand it to see every
node. Each line's output is where the solve put it (its length, an arc's radius), with what's still free; each
constraint says it holds, or is red if it can't. Select a node in the graph and it's marked in the view; select
something in the view and its node is selected in the graph.

Click **Draw in the view** in the inspector. The view looks straight down on the sketch, and a bar above it has the
tools: Select (S), Line (L), Rectangle (R), Circle (C), Arc (A), Tangent arc (T) and Point (P), with Construction
for helper lines that aren't part of the faces, and **Finish**. Points that aren't construction stay in the sketch
beside its faces: they're where a [Hole](/swarf/how-to/make-holes-for-screws/) node puts holes, and extruding ignores
them. A tangent arc starts at the end of a line or an arc and leaves it smoothly: click the end, then where the arc
should finish, and it's joined and held tangent there. It carries on from its own end, so a run of lines and arcs can
be drawn in one go; click the same point twice to stop. Select geometry, and the toolbar beside it offers the
constraints that fit, such as horizontal, parallel, tangent, equal or midpoint, and a dimension for what you've
selected. A click near a line's end selects just that point, to fix it, join it to another point or dimension the
distance between two points; deleting a selected end deletes its line. With the select tool you can drag points and
lines, and the rest moves as the constraints allow; the sketch's faces follow as you drag. Drag a dimension's value to
put its label somewhere clearer: the dimension line follows it, and the place is saved with the graph.

**Dimensions take values from anywhere.** A dimension's value can be typed, or any number it can see: a Number in the
sketch, one above it (`inputs.width`), or another dimension. **Name a dimension** and it's one of the sketch's sizes:
other dimensions can use it by name, and nodes after the sketch reach it with a dot (`base.width`), as they reach its
lines (`base.bottom.length`). Change a number the sketch uses and the sketch follows. Open **Example: a constrained
sketch, a link** to see this. A number worked out from the sketch's own solved lines can't size one of its dimensions:
the solve would depend on itself, so that's an error, saying so.

![The constrained link example in sketch mode, the solved outline with constraint symbols and the centres dimension shown, the inspector listing what's free.](../../../assets/generated/screens/sketch-mode.png)

## Degrees of freedom: what's free

Every point, line and circle can move in certain ways: a point left and right, and up and down; a circle can also
grow. Each of those is a **degree of freedom**. Each constraint or dimension takes some away. A sketch is
**fully constrained** when nothing is left free, so its shape and place are settled.

A sketch that isn't fully constrained still gives a result, but its node **warns**, saying how many degrees of freedom
are left and what's free, such as an arc whose radius nothing fixes. In the view, fixed geometry is drawn in the text
colour and free geometry in blue, and each line or arc in the graph says what of it is free. That matters because an
under-constrained sketch can look right today and slide into a different shape when you change a dimension. Add
constraints or dimensions, and **fix** one point, until the warning goes.

Constraints that can't all hold are the sketch's **error**, and each of them is red, in the graph and in the view;
select one and press **Delete** to remove it. A constraint that adds nothing (it's already implied by others) is a
warning.
