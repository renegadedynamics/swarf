---
title: Sweep a pipe or a spring
description: Move a sketch along a path to make a bent pipe, a frame round a solid's edges, or a spring along a helix.
sidebar:
  order: 3
---

A sweep moves a sketch (the profile) along a path and makes a solid of everywhere it goes. The path is a sketch of
open curves (lines and arcs that enclose nothing), a curve in space such as a helix or a polyline, or edges picked on a
solid.

## A bent pipe

1. Add a **Circle** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac) and set its `diameter` to 6 mm (expand it in the graph to find
   it). This is the profile. It's on XY about the origin, as for an extrusion; the sweep moves it to the path's start
   and turns it to face along the path.
2. Add a **Sketch**, click **Draw in the view**, and delete the rectangle it starts with. Draw a **Line** from (0, 0)
   to (40, 0), carry on with a **Tangent arc** to (60, 20), then a line to (60, 60), and **Finish**. Don't close it:
   lines and arcs that enclose nothing stay open curves, and the sketch's output says **sketch, 3 open curves**.
3. Add a **Sweep**. Its Path is the sketch before it. Set its Sketch to the circle (it shows as missing until you do).

You should see a 6 mm rod running 40 mm, bending through a quarter turn of radius 20 mm, and running on. For a hollow
pipe, make the profile a **Cut** of a 4 mm circle from the 6 mm one before sweeping.

![A 6 mm rod swept along a line, a tangent arc and a line, the Sweep node selected.](../../../assets/generated/screens/swept-pipe.png)

## A spring

1. Add a **Circle**, its `diameter` 2 mm.
2. Add a **Helix**: Pitch 5 mm (the rise in one turn), Height 20 mm, Diameter 16 mm.
3. Add a **Sweep** and set its Sketch to the circle.

You should see four turns of 2 mm wire, its centre line 8 mm from the Z axis. Keep the pitch larger than the wire, or the turns run
into each other. For a thread's profile, set **Keep facing** to Z, the helix's axis, so the profile keeps facing it.

## A path that isn't flat

A sketch lies in a plane. For a path that goes any way in space, use a curve node:

1. Add a **Circle**, its `diameter` 6 mm.
2. Add a **Polyline**. It starts with three points: (0, 0, 0), (0, 0, 20) and (20, 0, 20). In the inspector, press **Add
   a point** and set the new one to (20, 30, 20).
3. Add a **Sweep** and set its Sketch to the circle.

You should see a 6 mm rod that goes up, across, then back. Each point can be lengths, expressions such as `width / 2`, or
a [point taken from the model](/swarf/concepts/planes-and-axes/#points-taken-from-the-model).

- **[Line in space](/swarf/reference/operations/curves/curve-line/)** joins two points.
- **[Polyline](/swarf/reference/operations/curves/curve-polyline/)** goes straight from point to point, with a corner at
  each.
- **[Curve through points](/swarf/reference/operations/curves/curve-spline/)** goes smoothly through them. **Ends** sets the
  way it starts or ends, or closes it into a loop. A curve given a way bulges a little more or less depending on how it lies to
  the X, Y and Z axes, so the same points and ways turned by 20° make a slightly different curve. Add a point where the shape
  matters.
- **[Curve from edges](/swarf/reference/operations/curves/curve-of-edges/)** makes edges picked on a solid one curve, to use
  in several places or to run the other way.

A curve that crosses itself is made, with a warning saying where. A sweep along it fails there.

## Along a solid's edges

Select a solid's node, click an edge in the view and **Shift**+click the others, then choose **Sweep along**. The new
Sweep node's path is those edges; set its Sketch. Corners chooses how the profile goes round a sharp corner: turned
round it (**Round**, the default), or mitred, the two stretches cut where they meet (**Mitred**).

If the profile isn't the same both ways round, put a **Curve from edges** between the edges and the Sweep. It warns you if an
edit makes the edges start at another corner or run the other way, which a Sweep given the edges directly doesn't. Its **Start** lets you
[choose the corner](/swarf/concepts/planes-and-axes/#choosing-where-a-curve-starts) the profile starts at.

## If it goes wrong

- **"The path must join end to end into one; it makes 4 separate pieces":** the edges or curves don't join, such as
  a box's four upright edges. Pick edges that run end to end, or join the path sketch's lines and arcs.
- **"The path sketch has no open curves to follow":** its lines and arcs close into a face. A path's curves must
  enclose nothing.
- **An error that the profile is edge-on:** with Profile set to **Where it is**, the sketch lies in a plane along the
  path, so it sweeps no area. Use **At the start**, or place the sketch across the path.

The [Sweep](/swarf/reference/operations/features/op-sweep/) and [Helix](/swarf/reference/operations/curves/curve-helix/)
reference pages list every parameter.
