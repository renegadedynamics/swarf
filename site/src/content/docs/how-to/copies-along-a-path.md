---
title: Copies along a path
description: Put pegs, holes or bosses along a curve, a closed loop or a solid's edges, evenly or a set distance apart, standing as they are or turning with the curve.
sidebar:
  order: 14
---

A pattern along a path copies a solid along a curve: holes round a rounded rectangle, pegs along an arc, bumps along a
spring. The solid itself is the first copy and stays where it is; each copy is moved by how far along the path it is,
measured along the path's true length.

## Pegs along an arc

1. Add a **Sketch** and draw the path: a line from (0, 0) to (20, 0), then a tangent arc on to (30, 10). Lines and arcs
   that enclose nothing are a path. Leave sketch mode.
2. Add a **Cylinder** for the peg, Diameter 3 mm and Height 6 mm. It stands at the origin, which is where the path
   starts, so the first peg is on it.
3. With the Cylinder selected, add **Pattern along a path**. Choose the sketch as its **Path** in the inspector.
4. Set **Count** to 5. **Spacing is** starts as **The whole path**: the five are spread evenly from the path's start to
   its end, the first and the last at the ends.

You should see five pegs along the line and round the arc, a quarter of the path apart. Draw the path somewhere else and
the row keeps its shape beside the peg: the copies are moved as the path goes, never onto it.

## Where the path starts, and which way it runs

The view shows it while the pattern is selected: the path is drawn as a thin blue tube with an arrow at its start,
pointing the way the copies go.

- **A closed path** (a sketch's loop, a circle, or a plate's top edges picked as a loop) starts at its point nearest the
  solid you are copying, so the first copy is the solid where it stands, and a pin on a plate's edge has its copies on the
  edge. It runs anticlockwise seen from above (for an upright loop, seen from +X, else from +Y). With the solid as near
  two places on the loop (at its middle, say), the pattern says the start may jump: move the solid nearer where the
  copies should start.
- **An open sketch path** starts where its first curve was drawn from and runs the way it was drawn. A line drawn from
  (40, 0) to (0, 0) runs the copies towards the origin. **A helix** starts at its foot.
- **Open edges picked on a solid** have no drawn way, so they start at their end nearest the solid, whatever order you
  picked them in; with the solid as near both ends, the pattern says so.
- **To choose the start yourself**, put a [Curve from edges](/swarf/reference/operations/curves/curve-of-edges/) between
  the path and the pattern and give it a [Start](/swarf/concepts/planes-and-axes/#choosing-where-a-curve-starts). The copies then go
  the way that curve goes, wherever the solid is.
- **Run the other way**, under More options, runs a loop clockwise and an open path from its other end.
- Edges that don't join end to end, or three that meet at one corner, are refused, saying where.

## A set distance apart

- **Between copies:** the copies are the **Spacing** apart along the path, as many as the Count. If the path is too
  short for them the node says so, with how much path they need.
- **As many as fit:** the copies are the Spacing apart, as many as the path holds; the Count isn't used. Round a closed
  path every gap is at least the Spacing, the one from the last copy back to the first too.

On a closed path (a circle, a rounded rectangle drawn as one closed shape), The whole path spreads the copies evenly
round it, the last short of the first, so none lands on another. A Count and Spacing that bring the last copy round
onto the first, or past it, are refused.

## Turning with the path

By default every copy keeps the solid's own orientation: pegs on a plate stand up whichever way the path runs. Turn on
**Turn with the path** and each copy turns as the path does, so a bar lying along the path at its start lies along it
everywhere. A path with a sharp corner runs no one way at the corner, so it can't be turned with: round its corners
(**Round corners** on its sketch), or keep the copies as they are.

## Holes along a path

Set **Result** to **Cut** and **Target** to the plate, as for [a row of holes](/swarf/how-to/a-row-or-a-ring-of-holes/).
Copies that miss the plate cut nothing, and the node says which, counting the solid itself as number 1.

A path can also be edges of a solid that join end to end: pick them in the view, then choose **Use for Pattern along a
path's Path**. And a sketch used as a path can be another node's profile at the same time.

## If it goes wrong

- **"… need 36 mm of path from the first to the last, and the path is 35.71 mm long":** give a smaller Count or
  Spacing, or choose As many as fit.
- **"… so the last lands on the first"** on a closed path: fewer copies, a smaller Spacing, or The whole path.
- **"The path has a corner, at (20, 0, 0) mm, where it runs no one way":** round the corner, or switch off Turn with
  the path.
- **"The path must join end to end into one; it makes 2 separate pieces":** the curves have a gap or a branch. Join
  them in the sketch.
- **"The pattern's copies overlap each other":** the solid is wider than the spacing, or the path bends tighter than
  the solid is wide (copies across a hairpin bend cross too). They are joined where they meet; give a bigger Spacing if
  that isn't meant. If it is, click **They're meant to overlap** under the warning (it switches on **Meant to
  overlap**, under More options), and nothing more is said of it.

See [Pattern along a path](/swarf/reference/operations/patterns/op-pattern-path/) in the reference.
