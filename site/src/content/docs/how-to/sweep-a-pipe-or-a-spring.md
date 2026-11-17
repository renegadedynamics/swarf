---
title: Sweep a pipe or a spring
description: Move a sketch along a path to make a bent pipe, a frame round a solid's edges, or a spring along a helix.
sidebar:
  order: 3
---

A sweep moves a sketch (the profile) along a path and makes a solid of everywhere it goes. The path is an outline of
lines and arcs, a helix, or edges picked on a solid.

## A bent pipe

1. Add a **Circle** from the palette (**Ctrl+K**) with Radius 3 mm. This is the profile. Draw it on XY about the
   origin, as for an extrusion; the sweep moves it to the path's start and turns it to face along the path.
2. Add a **Line** from (0, 0) to (40, 0), then a **Tangent arc to** (60, 20), then a **Line to** (60, 60). Don't add
   Close: a path stays an open outline.
3. Add a **Sweep**. Its Path is the outline above. Set its Sketch to the circle (it shows as missing until you do).

You should see a 6 mm rod running 40 mm, bending through a quarter turn of radius 20 mm, and running on. For a hollow
pipe, make the profile a **Sketch cut** of a 2 mm circle from the 3 mm one before sweeping.

![A 6 mm rod swept along a line, a tangent arc and a line, the Sweep node selected.](../../../assets/generated/screens/swept-pipe.png)

## A spring

1. Add a **Circle** with Radius 1 mm.
2. Add a **Helix**: Pitch 5 mm (the rise in one turn), Height 20 mm, Radius 8 mm.
3. Add a **Sweep** and set its Sketch to the circle.

You should see four turns of 2 mm wire, its centre line 8 mm from the Z axis. Keep the pitch larger than the wire, or the turns run
into each other. For a thread's profile, turn on **Turn with the path**, so the profile keeps facing the axis.

## Along a solid's edges

Select a solid's node, click an edge in the view and **Shift**+click the others, then choose **Sweep along**. The new
Sweep node's path is those edges; set its Sketch. Corners chooses how the profile goes round a sharp corner:
stretched, rounded, or mitred square (**Right**).

## If it goes wrong

- **"The path must join end to end into one; it makes 4 separate pieces":** the edges or segments don't join, such as
  a box's four upright edges. Pick edges that run end to end.
- **An error that the profile is edge-on:** with Profile set to **Where it is**, the sketch lies in a plane along the
  path, so it sweeps no area. Use **At the start**, or place the sketch across the path.

The [Sweep](/swarf/reference/operations/features/op-sweep/) and [Helix](/swarf/reference/operations/outlines/outline-helix/)
reference pages list every parameter.
