---
title: Loft between shapes
description: Make a solid that passes through sketches placed one above another, such as a square becoming round.
sidebar:
  order: 4
---

A loft makes a solid through a list of sketches, in order. You'll make a transition 15 mm tall from a 20 mm square at
the bottom to a 10 mm circle at the top: the shape of a duct adapter or a funnel.

## Steps

1. Add a **Rectangle** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac), and name it `square`. Expand it in the graph and set its
   `width` and `height` dimensions to 20 mm.
2. Add a **Circle**, its `diameter` 10 mm, and name it `round`.
3. Add a **List** (under Structure). A list holds its items as nodes in a block under it.
4. Click the **+** button in the list's block ("Add a node to node 3's items", the list being the third node) and add
   **Place**. Set its Sketch to `square` and leave its Plane on XY.
5. Add a second **Place** to the block the same way, with Sketch `round` and its Plane XY moved 15 mm along its normal
   (`XY + 15 mm`).
6. Select the List node and add a **Loft**. It goes after the list, not inside it, and takes the list as its
   Sections.

Each section has to be placed where it belongs: the sketches are drawn on XY about the origin, and Place lifts each to
its height. The loft passes through the sections in the list's order, so with three or more, put them in
the order the solid runs, bottom to top here. Use **Alt+Up** and **Alt+Down** (**Option** on a Mac) to reorder nodes in the block.

![A loft from a 20 mm square at the bottom to a 10 mm circle 15 mm above it, the graph showing the list's block with its two placed sketches.](../../../assets/generated/screens/loft-square-to-round.png)

## What you should see

A solid rising from the square to the circle, its sides smooth.

**Between sections** says how it goes from each section to the next. With three or more, the difference shows:

- **Smooth** curves through them all, and may bulge past them. The node warns when it does.
- **Don't bulge** curves too, but keeps its sides between the sections.
- **Straight** has straight sides, and a crease at each section in the middle.

**Join corners** says how each section's corners join the next's. **By shape**, the default, joins each corner to the
one most like it, so the loft is the same whichever corner each section was drawn from. **In drawing order** joins them
from the corner each section was drawn from, round the way it was drawn. **At named points** joins the points you name, as below.

## See what it did

Select the loft, and violet lines in the view show which point of each section is joined to which of the next, with a dot at each section. They show
through the solid, so a hole's can be seen too. Over 100 of them, the view says how many there are and draws none. A later step, such as a Move,
doesn't show them: select the loft itself.

Under **Result**, the loft says what it did. A big one takes a moment, and says "working…" until then; the web app gives up on
one that is too big for it, and says so.

- **Bulge:** how far its sides go past the two sections they are between, or dip inside them, and which two; and how far they go back past
  a section's plane, if they do. It isn't measured round a ring, along a centreline that bends, or between sections that aren't
  parallel, and says so. A Straight loft can't bulge, and has no such line.
- **Twist:** the most it turns between one section and the next. If a hole turns further than the outline, it says so.
  Where some of an outline turns further than the rest, as from a triangle to a square, it says "uneven", with the least and the most.
- **At the start** and **At the end:** how far the sides lean from square to the section where they leave the first and arrive at the last.
- **Rails** and **Bend nearest to folding**, if it follows rails or a centreline: how near its sides keep to the rails, and the radius of the
  centreline's bend where the loft comes nearest to folding over itself, beside how far the loft reaches towards the inside of it.

## Say which points join

If the loft twists, or a violet line runs to the wrong corner, name the points that belong together:

1. Open the first section's sketch, select the corner with **Select**, and choose **Name** from the toolbar beside it. The
   first point you name in a sketch is called `a`.
2. Do the same for the corner it should join on every other section. The names must match, and they're all `a`.
3. Set the loft's **Join corners** to **At named points**.

One name on each section says where the loft starts, and the other corners follow round in order. Name more points to pin
more of them. Between two named points, the corners join in order if both sections have as many there; if not, they join by
how far round the outline they are. A name part-way along a side counts from there: the first corner after it on one section
joins the first corner after it on the next. An outline or a hole with no name on it joins by shape.

To change a name, select it in the graph, inside the sketch, and rename it. A point's name stays with the point when you edit
the sketch, and goes when you delete the point.

**A circle has no corners.** Draw a construction point, hold it on the circle with **On**, put it where you want it, and
name that.

**Text, imported drawings and rounded or scaled sketches** have no points of their own to select. Click the two edges that meet at the
corner, **Shift** held for the second, and choose **Name this corner**. That adds a **Name a point** step after the
sketch; use its result in the loft's list. A cut, a scale or a rounding makes a new sketch without the names, so name the
points after it.

## Say how it leaves and arrives

**Start** says how the loft leaves its first section, and **End** how it arrives at its last. Each is one of:

- **Free:** as the sections alone shape it.
- **Square to the section:** straight out of the section's plane. Its **taper**, under More options, leans the sides: a
  positive angle leans them in, at either end.
- **Along a direction:** all of it one way, along an axis, a straight edge or a face's normal.
- **Carry on faces:** running on from the faces beside the section with no crease.
- **Carry on faces, curvature too:** bending as they do as well, so a reflection runs on across the edge.

The **weight** beside each says how far the loft goes on that way before it turns: 1 is its usual pace, 2 carries on
twice as hard, 0.5 turns sooner. Leave it empty for the usual pace. Under 0.1 the loft turns so soon that the edge looks
like a crease, and the node warns you.

A Straight loft has no Start or End.

### Grow a loft from a solid

1. Sketch the first section on the solid's face, or place it there, so its outline runs along the edges of that face.
2. Set **Start** to **Carry on faces**.
3. For **Start faces**, choose **A selector**, then click the faces *beside* the section: a box's four sides, not the top
   the section is drawn on. Faces the section doesn't touch are passed over.
4. Set **Result** to **Join**, and its Target to the solid.

If you change the solid later so that the selector finds different faces, the loft says so.

## Close it to a point

The first or last section can be a point. Add a **Vector** to the list's block, first or last, and give it the point's
place; or use a sketch of one point. With that end **Free** the loft comes to a sharp tip. **Square to the section** or
**Along a direction** rounds it into a nose, and the weight says how full the nose is. A section with a hole can't close
to a point.

**Square to the section** points the nose along the line from the middle of the section beside it to the point. If the point
is off to one side, the nose leans that way, and the solid can reach a little past the point. To make the nose point
straight up instead, choose **Along a direction** and set its direction to Z.

## Run its sides along a curve

A **rail** is a curve the loft's side follows exactly, such as the outline of a bottle seen from the side. You need the sections and,
for each rail, a curve that crosses the outline of every one.

1. Draw the rail as an open curve in a sketch, or add a **Curve through points** and give it a point on each section's outline.
   To use the edge of a solid, add a **Curve from edges** and pick it.
2. On the loft, under **More options**, set **Follow** to **Rails**.
3. Under **Rails**, choose **Add a rail…** and pick the curve. Add as many as you need.

A rail has to meet each section exactly, so start and end it on a corner, or on a **Point along a curve** of the section's
edge, rather than at figures you've rounded. It can run on past the first and last sections. One rail part-way along a flat side pulls
it into a ridge, and the node warns you; rails at the corners, or on both sides, shape it more evenly.

If the loft closes to a point, the point has to be over the middle of the sections for rails to reach it. For a boat's bow,
where it isn't, end on a small section instead and run the rails across its outline.

## Bend it along a centreline

A **centreline** is a curve the loft stays square to all the way, so it bends as a pipe does, while its section changes.

1. Draw the path as open curves in a sketch, or use any curve in space. It must turn smoothly, with no corners.
2. Place each section where the path passes, square to it.
3. On the loft, under **More options**, set **Follow** to **A centreline**, and choose the path as its **Centreline**.

The path needn't go through the middle of the sections, but it must reach the plane of every one. If a section isn't square to it, the
loft leans there, and the node says by how much. **Rails and a centreline** does both.

On a closed centreline, such as a circle, the loft goes round the way the order of the sections does. Turn the list round to go
the other way.

## Join it in a ring

For a handle, a frame or a ring whose section changes on the way round, put three or more sections in the list, in order round it, and set **Ends**,
under **More options**, to **Joined in a ring**. The last section runs on to the first, so don't give the first again at the
end. A ring has no Start or End, and can't follow rails or a centreline.

## If it goes wrong

- **"Rail 1 misses section 2 by 0.01 mm":** the rail has to cross the section's outline exactly. End it on a corner, or on a Point along a
  curve of that section's edge.
- **"Rail 1 turns a corner of 29.9° between its first section and its last":** join the rail's curves smoothly, or use a Curve through points.
- **"Rail 1 and rail 2 meet or cross":** keep the rails apart, in the same order round every section.
- **"The loft was built away from rail 1":** between one shape and a point, or a point each side, a loft follows a rail only from a
  corner of the shape. Take the rail through a corner, or add a section between. A circle has no corners, so start the rail where
  the circle starts: the message says where.
- **"The loft can't be made to follow its rails to a point that isn't over the middle":** the point is to one side of the sections. End on a small section
  instead.
- **"Item 2 of the list of rails is off":** the loft was made without it. Turn it on, or take it out of the list.
- **"The sections can't all be joined by shape":** each section of the ring is turned a little further than the last, so its corners
  don't meet up when they come round. Turn the sections so they do, or name a corner alike on every section and set **Join corners**
  to **At named points**. If the sections have different numbers of corners, name as many as the one with the fewest has.
- **"The centreline bends too tightly for the loft there":** the inside of the bend would fold through itself. Ease the bend, or make the
  sections smaller.
- **"The centreline doesn't pass through the plane of section 2":** make it long enough to reach every section.

- **"A loft needs at least two sections; the list has 1":** add another placed sketch to the list's block.
- **"Sections must all be sketches, or a point first or last; item 1 is …":** an item in the list is neither. Items count from 0, so item 1
  is the second node in the block.
- **"The Scale dropped the name back from the points of this loft's sections":** a cut, a scale, a rounding or another step that makes a new
  sketch doesn't keep the names on its points, and has a note saying which it dropped. The loft joins at the names that are
  left. If it is to join there too, name the point again after that step, with **Name a point**.
- **"Section 2 has no point named a, which section 1 has":** every section needs every name, written the same. Name the point
  on that section, or take the name off the others.
- **"The named points don't come in the same order round sections 1 and 2":** the joins would cross. Check each name is on
  the corner you meant.
- **"Every section has a point of the same name, and the loft doesn't join them":** set **Join corners** to **At named
  points**. If the names are for another loft that shares a sketch, leave them.
- **"The sections have different numbers of holes":** every section must have the same number of holes. A square with a hole in it
  can't loft to a plain circle. Kerf's words beneath the error say which.
- **"A section lies edge on to the way the loft goes there":** a section shares a plane with its neighbour, so there
  is nothing between them. Give each section a plane of its own (check each Place's plane); Kerf's words beneath the
  error say which.
- **"The loft encloses no volume":** the sections lie on one plane, so there is nothing between them. Give each
  section a plane of its own (check each Place's plane).
- **"The loft folds back through itself between its sections":** the loft's surface would turn back on itself, so its
  solid would hold the wrong volume, and it is refused rather than shown. Add sections between the ones that change
  most, turn the sections alike, or make it Straight between sections.
- **"The loft goes on too far before it turns":** its weight, or its taper, is too much for the room there is. The node
  says the most that builds.
- **"The loft can't carry on the faces chosen":** part of the section's outline isn't on any of them. Choose every face
  beside the section, and check the section lies along their edges.
- **"Part of the section's outline … lies on none of the faces chosen but one in the section's own plane":** you chose the
  face the section is drawn on, or part of the outline doesn't run along that face's edges. Choose the faces beside it, and
  check the outline all the way round.
- **"Kerf couldn't prove that the loft bends as the faces do":** this isn't about time. Choose **Carry on faces**,
  without their curvature. Or draw the section exactly on the edges of the faces; if it is already, and it has a spline
  with points crowded together, space them out.
- **The loft strays past its sections, and it is already Don't bulge:** it can't always hold a loft whose sections turn,
  move sideways or change shape. Make neighbouring sections more alike, add one where it strays, or choose Straight.
- **"Kerf ran out of time":** Kerf proves that a loft carrying on curvature bends as the faces do, and gives up after
  20 seconds. Choose a longer **Try for**, under More options. A busy computer takes longer, so a loft that built before may
  be refused: when it is quieter, press **Try again** under the error.

For a surface through open curves, such as a sail or a curved lid's underside, see
[Make a surface through curves](/swarf/how-to/make-a-surface/).

The [Loft reference](/swarf/reference/operations/features/op-loft/) lists every parameter;
[List](/swarf/reference/operations/structure/value-list/) and
[Place](/swarf/reference/operations/sketches/sketch-place/) and
[Name a point](/swarf/reference/operations/sketches/sketch-name-point/) are there too.
