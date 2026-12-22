---
title: Shapes from a sketch
description: Round, chamfer or scoop a sketch's corners and ends, go round everything in it, or give its lines a width.
sidebar:
  order: 9
---

These nodes take a sketch and make a new shape of it, on the same plane. Add one from the palette
([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac) with the sketch selected; the sketch itself isn't changed.

## Corners and ends

- **Round corners** rounds every corner to a radius, and **Chamfer corners** cuts every corner off straight, the same
  length back along each side. To treat only some corners, use Fillet in the sketch itself, or Fillet or Chamfer the
  edges of the solid made from it.
- **Full round** replaces one edge with an arc that touches it and the edge on each side. Pick the edge at the end of a
  bar and the bar gets a round nose, whatever its width. **Hollow**, under More options, scoops the end out instead.

## Go round everything

**Hull** gives the shape a rubber band stretched round everything in the sketch would make. Draw two circles, one large and
one small, and their hull is a lever. Draw a circle at each screw hole and their hull is a plate. A point counts too, as
a peg the band goes round. A hull has no holes and no dents: cut the holes out after.

## Give a line a width

**Line to shape** makes a band along every line and curve in the sketch, half its **Width** to each side: a rib, a channel
or a wall you can extrude.

- **Corners**: Sharp carries the sides on until they meet; Round rounds the outside of the corner.
- **Ends**: Flat cuts the band square where the line stops; Round goes on past it by half the width.

A closed shape gives a band round its outline, not a filled one.

## A squircle

**Superellipse** is a shape between an ellipse and a rectangle, whose sides swell into its corners with no line where the
curve starts. Its **Squareness** says how square: 2 is an ellipse, 4 the usual squircle, and 10 nearly a rectangle.
