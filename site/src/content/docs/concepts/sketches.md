---
title: Sketches
description: Flat shapes to extrude, revolve or sweep, started from ready-made shapes or drawn freely, held by constraints and dimensions.
sidebar:
  order: 6
---

A **sketch** is a flat shape: one or more faces, with no thickness. Most parts start as one. You sketch a profile,
then [extrude](/swarf/reference/operations/features/op-extrude-sketch/) it into a solid,
[revolve](/swarf/reference/operations/features/op-revolve/) it round an axis, or
[sweep](/swarf/reference/operations/features/op-sweep/) it along a path. Every sketch is a
[Sketch](/swarf/reference/operations/sketches/sketch-drawn/) node: start from one of the palette's shapes, or
draw it freely in the view, held in place by constraints.

## Starter sketches

The palette has five **starter sketches**: **Rectangle**, **Circle**, **Polygon** (it asks how many sides), **Slot**
and **Rounded rectangle**. Each is a [Sketch](/swarf/reference/operations/sketches/sketch-drawn/) node holding
the shape, already finished: held in place, centred on the origin in the XY plane, and sized by **named dimensions**
(a rectangle's `width` and `height`, a circle's `diameter`, a slot's `centres` and `radius`). Expand it in the graph
and change a dimension's value, or make it use a number above it, and the shape follows.

You combine sketches as you would solids, with [Sketch union](/swarf/reference/operations/sketches/sketch-union/),
[Sketch cut](/swarf/reference/operations/sketches/sketch-cut/) and
[Sketch intersection](/swarf/reference/operations/sketches/sketch-intersect/), and put each where it belongs with
[Move sketch](/swarf/reference/operations/sketches/sketch-move/). A plate with a hole is a rectangle, a circle moved
to where the hole goes, and a sketch cut. [Text](/swarf/reference/operations/sketches/sketch-text/) gives letters as a
sketch.

## Paths and regions

Lines and arcs in a sketch that enclose nothing stay in it as **open curves**. A sketch of nothing else
(its output says *sketch, 3 open curves*) is a path a [Sweep](/swarf/reference/operations/features/op-sweep/) follows. Open
curves beside faces are kept too, but warned about, as they're most often a gap in an outline.

[Regions](/swarf/reference/operations/curves/sketch-regions/) makes a face of every region some sketches' curves
enclose, crossing or dividing each other, largest first. Curves that enclose nothing are named in a warning.

## Placing on planes and faces

Sketches are drawn in XY. [Place](/swarf/reference/operations/sketches/sketch-place/) puts one on another plane: XZ
or YZ, a plane moved along its normal (`XY + 5 mm`), a work plane, or a flat face of a solid. On a face, the sketch's
origin is the model's origin dropped onto the face, and it stands upright on a side face; see
[planes and axes](/swarf/concepts/planes-and-axes/) for the rule. Extrude a sketch placed on a face and Swarf joins
the result to that solid, or cuts it in if you choose Cut (see
[new solid, join, cut and intersect](/swarf/concepts/new-solid-join-cut-intersect/)).

## Sketches with constraints

A [Sketch](/swarf/reference/operations/sketches/sketch-drawn/) is a drawing of lines, circles and arcs. You draw
it roughly, then say how it must be: this line horizontal, these two equal, this arc tangent to that line, this length
40 mm. Kerf's solver moves the drawing to fit.

Everything in it is a node, listed under the sketch: each point, line, circle and arc, where you drew it; each
constraint and dimension that holds them; and any **Number** nodes its dimensions use. A new sketch
starts collapsed, saying what's in it, since you'll usually fill it by drawing in the view; expand it to see every
node. Each line's output is where the solve put it (its length, an arc's radius), with what's still free; each
constraint says it holds, or is red if it can't. Select a node in the graph and it's marked in the view; select
something in the view and its node is selected in the graph.

Click **Draw in the view** in the inspector. The view looks straight down on the sketch, and a bar above it has the
tools: Select (S), Line (L), Rectangle (R), Circle (C), Arc (A), Tangent arc (T), Point (P), and the starters'
shapes, Polygon (G), Slot (O) and Rounded rectangle (U), with Construction for helper lines that aren't part of the
faces, and **Finish**. The starters' shapes are drawn where you click, held in shape (a slot's arcs tangent, a
polygon's sides equal) for you to size and place. Points that aren't construction stay in the sketch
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
