---
title: Planes, axes and points
description: Mirror about a face, turn about a hole, sketch on a face or a work plane, take a point from an edge. What a plane, an axis or a point can be, and how a face stands for one.
sidebar:
  order: 7
---

Several operations work about a plane or an axis: [Mirror](/swarf/reference/operations/patterns/op-mirror/),
[Split](/swarf/reference/operations/features/op-split/), [Draft](/swarf/reference/operations/features/op-draft/) and
[Place](/swarf/reference/operations/sketches/sketch-place/) take a **plane**, and so do a [Sketch](/swarf/reference/operations/sketches/sketch-drawn/) and [Text](/swarf/reference/operations/sketches/sketch-text/), which are drawn on one;
[Rotate](/swarf/reference/operations/placing/op-rotate/),
[Revolve](/swarf/reference/operations/features/op-revolve/) and
[Pattern round a circle](/swarf/reference/operations/patterns/op-pattern-circle/) take an **axis**, and
[Pattern in a line](/swarf/reference/operations/patterns/op-pattern-line/) takes one as its **Direction**: only which
way it points counts there. Every one of them takes every kind of plane or axis below, chosen the same way.

## What a plane can be

- **A standard plane:** XY, XZ or YZ, through the origin. Their normals, the way each faces, are Kerf's: XY's is +Z,
  XZ's is −Y and YZ's is +X. "Top", in Split, is the side the plane faces.
- **A plane moved along its normal:** set the distance under the plane in the inspector, or write `XY + 5 mm`. The
  inspector says it in words: "XY, 5 mm up", "XZ, 5 mm towards −Y".
- **A flat face:** pick it in the view and choose **Use for … Plane** in the panel that appears, or choose a Faces node
  in the plane's list. Mirror a part about its own side, split it along a face, sketch on a face.
- **A work plane:** a node of its own, named, that several nodes use.
  [Offset plane](/swarf/reference/operations/planes-and-axes/plane-offset/) is a plane moved along its normal;
  [Plane of a face](/swarf/reference/operations/planes-and-axes/plane-of-face/) is a face's plane, with its origin at
  the model's origin (as a face given directly has) or at the face's centre.
- **Midway between two faces:** [Plane between two faces](/swarf/reference/operations/planes-and-axes/plane-between/)
  takes two flat faces that are parallel, such as a plate's top and bottom or a slot's two sides, and gives the plane
  halfway between them, facing as the first does. Pick both faces and choose **Plane between them** in the panel. Mirror
  half a part about it to make it symmetric; it follows both faces as the part changes. Two faces that aren't parallel
  are refused, saying how far apart they are.
- **A sketch's plane:** [Plane of a sketch](/swarf/reference/operations/planes-and-axes/plane-of-sketch/) is the plane a
  sketch is drawn on, carried with it when it is placed, moved or turned.

## What an axis can be

- **The sketch's vertical or the sketch's horizontal,** for a Revolve, which turns a sketch: the up-and-down or the
  across of the plane the sketch is drawn on, through the sketch's origin, the directions sketch mode's Vertical and
  Horizontal hold lines to. A Revolve turns about the sketch's vertical unless you choose another axis, so it works
  on any plane, a face at a slant too, and if you later put the sketch on another plane or face, the revolution goes
  with it. Draw the profile to one side of it, touching it if you like.
- **A standard axis:** X, Y or Z, through the origin. Positive turns are anticlockwise, seen from the axis's positive
  end. Unlike the sketch's own, it stays where it is when the sketch moves.
- **A straight edge:** the line it lies on.
- **A round face:** a cylinder's or a cone's, such as a hole's wall or a boss's side, stands for its axis. Turn a part
  about a hole, or pattern holes round a boss.
- **A flat face:** its normal, the line square to it through its centre. As a Direction it runs a row of copies out
  from a face, whichever way the face is; as an axis it turns copies round the middle of a round flat face, a disc's
  top.
- **A sketch's line:** pick the line of a sketch, as you would an edge.
- **An axis node:** [Axis of an edge](/swarf/reference/operations/planes-and-axes/axis-of-edge/),
  [Axis of a face](/swarf/reference/operations/planes-and-axes/axis-of-face/),
  [Axis through a point](/swarf/reference/operations/planes-and-axes/axis-through/), which moves an axis, keeping its
  direction, to pass through a point,
  [Axis along a direction](/swarf/reference/operations/planes-and-axes/axis-along/), the line through a point along any
  direction you give, such as (1, 1, 0), and
  [Axis of a sketch](/swarf/reference/operations/planes-and-axes/axis-of-sketch/), a sketch's own vertical or horizontal,
  for a pattern that should follow the sketch.

### Which way an axis points

A turn about an axis goes anticlockwise, seen from the axis's tip, for a positive angle. X, Y and Z point along +X, +Y
and +Z. An edge or a face has two ways along its line. When you pick one, the axis points:

- **up**, the way along the line that climbs (+Z);
- for a level line, **towards +X**;
- for a line along Y, **towards +Y**.

**It then keeps that way.** Swarf writes it down as the nearest of +X, −X, +Y, −Y, +Z and −Z. If a later change tilts the edge
a little, the turn doesn't jump round. The inspector says which way it points: "the axis of the cylinder face of bore,
pointing up (+Z)". Click **Turn it round** to point it the other way. Or give a negative angle, or for a row a negative
Spacing. Picking again starts afresh.

If a change turns the line to within 5° of square to the way it was given, there is no telling which way is meant, and
the node is an error that says so. The button then offers the way it would point if you picked it now.

If one change turns the line a long way, past square, the axis still points the way that is written down, which is now the
other way along the line. So Swarf warns when the line is 30° or more from where it was. Check which way the axis points, then
choose **Remember this selection**, pick again, or put the shape back.

:::caution
A line turned right round, by 180° or within 30° of that in one change, looks the same as one that hasn't moved. Swarf can't tell,
and says nothing. Check the turns about an edge or a bore of a part you have turned over.
:::

A node that is an [Axis of an edge](/swarf/reference/operations/planes-and-axes/axis-of-edge/) or an
[Axis of a face](/swarf/reference/operations/planes-and-axes/axis-of-face/) has the same choice, as its **Points**. If an edge
comes from another node, such as an Edges node, the way is held where the axis is used.

What can't stand for one is an error that says what it was given: a curved face where a plane goes, several faces, a
circle's edge where an axis goes, a ball's face where an axis goes. A face or an edge that a change further up removed
is its selector's error, never quietly replaced by a standard plane or axis.

## Points taken from the model

A point is three lengths from the model's origin. You can type one, or take it from geometry with a node, so it follows
the model as it changes. Choose the node wherever a point goes: a [Hole](/swarf/reference/operations/features/op-hole/)'s
At, a [Move](/swarf/reference/operations/placing/op-move/), an axis through a point, or a point of a
[curve](/swarf/how-to/sweep-a-pipe-or-a-spring/). The view marks it with a ball while the node is selected.

- **[Point along a curve](/swarf/reference/operations/planes-and-axes/point-along/):** pick an edge, or choose a curve or a
  sketch. **Part** 0.5 is half way along its length; or set **Measured** to **A distance** from the start.
- **[Point where a curve meets a face](/swarf/reference/operations/planes-and-axes/point-meeting/):** pick an edge or choose
  a curve, then the face. If it meets the face more than once, the node is an error that lists the places, numbered from
  the curve's start. Set **Which** to the first, the last, or a number. A curve lying in the face is refused, as it has no
  one point there. One that only touches the face gives the point, with a warning.

**Where a curve starts:** a curve or an open sketch starts where it was made or drawn from. An edge picked on a solid
starts at its lower end; a level one, at the end towards −X, or else −Y. A closed loop starts at its point furthest towards
+X and runs anticlockwise seen from above. **From the other end** measures the other way.

**If an edit changes that,** the node says so. Tip a sloping edge the other way, and its lower end is its other end. Make a
bracket's lower arm longer than its upper, and the loop round it starts at the lower arm's corner. Add a wall before the place
you chose, and the second meeting is another one. The node still gives the point by its rule, with a warning that says
where it was and where it is. If it's right, click **Remember where it starts** (or **Remember this place**) in the
inspector. If not, turn on **From the other end**, or choose another place with **Which**.

Moving a part, or changing its size, doesn't set this off unless the start really is another corner. Turning a part often does
move it: a box's top starts at another of its corners after a quarter turn. A half turn that puts a box back just where it was says
nothing, unless you chose the corner.

**Sometimes it can't tell,** and says that too. Swarf knows a corner by the part's edges, and some edits number those afresh: a hole
added, a sketch's points listed in another order, a part made another way. While the curve lies just where it did, nothing is said. Once the
part is resized too, in the same edit or a later one, the warning says that whether the start is the same can't be told. A corner rounded
may say so at once. It stays until you look and click **Remember where it starts**, or put the part back.

**What it doesn't see:**

- A round edge has no corners. Spin a pin about its own axis, and its rim still starts at the point furthest towards +X.
- A rectangular plate turned by half and then drilled, or remade another way, lies just where the old one did, and then nothing is said. (The turn
  alone is, where you chose the corner.)
- A zigzag of typed points, moved along by a little more than its own spacing, crosses the face at the next tooth. Swarf takes it for the
  same tooth.
- Where a curve meets a face more than 256 times, Swarf warns only if the number of places changes, or the number you chose. Check
  the place yourself after an edit.
- Edges given straight to a Sweep or a Pattern along a path aren't remembered this way. Put a
  [Curve from edges](/swarf/reference/operations/curves/curve-of-edges/) between them, and it is.

## Choosing where a curve starts

Swarf's own start is often good enough. To choose it, for a sweep's profile, the first of a row of copies or the middle of some
text:

1. Add a **Curve from edges** and pick the edges, or choose a sketch or a curve as its **Edges**.
2. Set its **Start** to **A selector**, press **Choose in the view** and click the corner. Swarf remembers an edge that ends there. You can
   click that edge yourself instead: the upright edge at a box's corner, for its rim.
3. Give the curve to the Sweep, the Pattern along a path or the Text as its **Path**.

The arrow in the view shows where it starts and which way it goes. For a place that is no corner, such as a point round a circle,
choose a **Point along a curve** as the Start, or type a point.

**A corner you picked follows the part; a point you typed doesn't.** Make the part longer and a picked corner's start moves with the
corner, while a typed point stays where you typed it, which may now be part-way along a side, or off the curve. If the part is turned or
mirrored so that the start may be at another of its corners, the node says so: look at the arrow, and pick again if it is wrong.

An open curve starts at one of its two ends, and runs to the other. A point a little off the curve, by up to a hundredth of the
curve's size, is moved to the nearest place on it, or an open curve's nearer end, with a warning that says how far. If it is further off,
or could mean two places, the node is an error saying where; it never goes back to Swarf's own start.

## How a face stands for a plane

A plane has an origin and directions in it, X and Y, as well as a normal: a sketch on it is drawn in them, its own origin at the plane's. Swarf
gives every face the same frame, by one rule, so a sketch lands where you expect and stays there when the model changes:

- **The normal** is the face's, out of the solid.
- **The origin** is the model's origin dropped straight onto the face's plane. A sketch drawn about the origin sits
  over it.
- On a face **nearer flat than upright** (within 45° of level), **X** is the model's X dropped onto the face.
- On **any other face**, **Y** is the model's Z dropped onto the face, so a sketch on a side face stands upright.

So a box's top, front and right faces are XY, XZ and YZ, moved out to the faces. Making the face bigger or smaller, or
rounding its edges, doesn't move its frame: only moving the face's plane does. A face tilted a little stays on the
first rule; the frame changes rule only where a face crosses 45°. A face at 45° itself, such as a chamfer's, is taken
as nearer flat, so resizing the chamfer never turns a sketch on it. If a change upstream makes a face cross 45°, the
selector of the face warns that its frame has turned; if it makes the face face another way (flipped over, or tipped by
more than 30°), it warns of that.

For a sketch at the face's own centre instead, put a [Plane of a face](/swarf/reference/operations/planes-and-axes/plane-of-face/)
with its Origin at **The face's centre** between them, and give it as the sketch's Plane: the sketch's origin is then at the face's centre.
