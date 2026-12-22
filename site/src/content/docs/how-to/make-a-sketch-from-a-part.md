---
title: Make a sketch from a part
description: Cut through a solid with a plane, or draw its outline, faces or edges on one, as a sketch that follows the part.
sidebar:
  order: 8
---

Two nodes make a sketch from a solid you already have. **Section** gives the cut a plane makes through it. **Project**
draws the solid, or faces or edges you pick on it, on a plane, as you'd see them looking straight at that plane. Use
them for a tray that fits a part, a gasket from a face, or a rib that follows the inside of a shell. The solid isn't
changed, and when it changes, the sketch follows.

## Cut through a part

1. Select the solid and add a **Section** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac).
2. Its Plane starts through the middle of the solid, so it cuts at once. Move it along its normal (`XY + 5 mm`), choose
   another plane, or pick a flat face in the view and choose **Use for Section's Plane**.

A hole the plane goes through is a hole in the sketch. Each body it cuts is a face of its own. The sketch lies on the
plane and faces the way the plane does, so an Extrude after it goes that way.

## Draw a part's outline on a plane

1. Select the solid and add a **Project**.
2. Choose the **Plane** to look at it from. How far away the plane is makes no difference to what is seen, only to where
   the sketch lies.
3. Choose what it **Gives**:
   - **Filled outline**: the part's shadow, as faces to extrude. A hole shows only where you can see right through; a
     pocket that stops short is filled.
   - **Lines**: every edge, those hidden behind the part too, and where a curved face turns out of sight. Lines that lie
     over one another are drawn once, and an edge seen end on is left out. Use them as a path, or make faces from them
     with [Regions](/swarf/reference/operations/curves/sketch-regions/).

To draw only some of the part, pick faces or edges in the view and choose **Project to a sketch**; or set the node's
**Project** to Faces or Edges. Edges must close into an outline to be filled, and a closed one inside another is a hole.

## A tray for a part

1. Select the part and add a **Project**, on XY, giving the Filled outline.
2. Add an [Offset](/swarf/reference/operations/sketches/op-offset/) of 0.3 mm, for room round the part.
3. Add an [Extrude](/swarf/reference/operations/features/op-extrude/), and cut it from a block.

## If it goes wrong

- **"The plane misses the solid"** says how far off the solid is, and on which side. Move the plane by that much and a
  little more.
- **"The plane only touches the solid"**: it meets it along an edge or at a point, so there's no area. Move it in a little.
- **"The plane lies along a flat face of the solid, where its section changes at a step"** is a warning: at that height the part is
  wide on one side of the plane and narrow on the other, and you've been given the wide one. Move the plane a hair to the side
  you mean.
- **"The edges chosen enclose nothing"**, or they **"don't make closed outlines that keep apart"**: choose just the edges
  round the shape and its holes, or choose Lines.
- **"… run straight along the way the plane faces"**: those edges are seen end on, as points. Choose another plane for them.
