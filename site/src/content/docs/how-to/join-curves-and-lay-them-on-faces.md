---
title: Join curves, and lay them on faces
description: Bridge two curves smoothly, lay a curve on a curved face, find where faces meet, and make a curve from a plan and an elevation.
sidebar:
  order: 6
---

These curves come from curves and faces you already have, and follow them when they change. Use one wherever a curve goes: a path for a
**Sweep**, a loft's rail, copies along a path, or an edge for a **Patch**.

## Join two pipes with a smooth bend

1. Add a **Line in space** from (0, 0, 0) to (0, 0, 10), and another from (20, 0, 40) to (20, 0, 50).
2. Add a **Bridge**, and set its **From** to the first line and its **To** to the second.

It leaves the first line and joins the second with no corner, and with no sudden change in how it bends. Sweep a circle along it for the pipe.

A Bridge takes the ends nearest each other. If two are about as near, it asks: set **From where** and **To where** to the start or the end.
**Part-way along** joins the middle of a curve, or a closed one. Under **More options**, a larger **From reach** or **To reach** swings the bend wider at
that end, and a smaller one turns it tighter.

## Lay a curve on a face

**Curve on faces** moves a curve onto faces: straight along a **Direction**, as a shadow falls, or **Square to the faces**. Draw a line in a sketch
beside the part, pick the face, and cut a groove along the result.

A line that passes right through a part falls on it twice, on the near side and the far side. The node lists both. Pick only the face you
mean, or set **Which** to **Nearest a point** and give a point on that side. Put the point on the piece you mean, or make it from the part, so
that it goes where the part does.

A closed curve stays closed and smooth: lay a circle on a ball, and sweep a bead round it. A path with corners keeps every one.

## Where two faces meet

**Curve where faces meet** follows the line where one face passes through another, such as a deck through a hull. Pick one face of each. A face
ends at its edges, so make one larger if they don't reach each other.

## A curve from a plan and an elevation

Draw the curve as it looks from above in a sketch on XY, and as it looks from the side in a sketch on XZ. **Curve from two views** gives the one curve that
looks like both. For a side view on YZ, set **Second seen along** to (1, 0, 0).

## If it goes wrong

- **"… in 2 separate curves":** choose one with **Which**. The message says how long each is and where.
- **"Only part of the curve falls on the faces"** (a warning): the rest misses them. Pick the faces beside them too, or make the curve shorter.
- **"The point … may have been meant for …"** (a warning): the point is far from the nearest one, or another is nearly as close. Move it onto the one you mean.
- **"Another one is taken than when this was made"** (a warning): a change to the part has made a different one the nearest. If it's right, choose
  **Remember this one**. If not, move the point onto the one you mean.
- **"The second view turns back on itself":** swap the two views, with the direction each is seen along.
- **"… the curve's middle falls just on the edge of one of the faces":** make the curve a little longer or shorter at one end.
- **"The bridge would cross itself":** choose the ends that face each other, or give a smaller reach.
- **"The time ran out":** a face made of many curves can take a while. Choose a longer **Try for** under **More options**.
