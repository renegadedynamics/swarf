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

- **Corners**: Sharp carries the sides on until they meet, which at a narrow corner is far off: past twice the width, a
  warning says how far. Round rounds the outside of the corner.
- **Ends**: Flat cuts the band square where the line stops; Round goes on past it by half the width.

A closed shape gives a band round its outline, not a filled one. Where the line bends tighter than half the width, the
inside of the bend fills up, as it does under a broad pen: a small circle becomes a disc.

If it goes wrong:

- **"A curve bends to a radius of …, tighter than half the width"**: a spline or an ellipse can't be followed round a bend
  that tight. Use the width it gives you, or draw that bend with arcs, which can be as tight as you like.
- **"The band narrows to a point"**: a short, tight arc is cut square at both ends. Choose Round ends, or carry the arc on
  with a line.
- **"The sketch doubles back on itself"**: sharp sides would never meet there. Choose Round corners.
- **"The sketch has … lines and curves, and a band is made of at most 2000"**: an imported drawing is often made of very many
  tiny lines. Draw it with fewer, or give each part of it a Line to shape of its own.
- **"The lines cross one another so often…"**: a fine mesh of more than 2000 holes would take minutes to make. Use fewer
  lines, or a width that closes the smallest gaps.

## A squircle

**Superellipse** is a shape between an ellipse and a rectangle, whose sides swell into its corners with no line where the
curve starts. Its **Squareness** says how square: 2 is an ellipse, 4 the usual squircle, and 10 nearly a rectangle.

Its outline is drawn through a great many points, so work on a solid made from one is slow: to hollow one with Shell takes ten
seconds or more, and below a squareness of 2 it can take minutes and then fail. To make a box of one, extrude the superellipse,
then cut a second one out of the inside, smaller each way by twice the wall. (Offset can't yet shrink most superellipses.)
