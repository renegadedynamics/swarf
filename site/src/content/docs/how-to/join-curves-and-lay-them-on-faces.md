---
title: Join curves smoothly
description: Bridge two curves so that a pipe or a rail runs on from one to the other.
sidebar:
  order: 6
---

A Bridge comes from curves you already have, and follows them when they change. Use it wherever a curve goes: a path for a
**Sweep**, a loft's rail, copies along a path, or an edge for a **Patch**.

## Join two pipes with a smooth bend

1. Add a **Line in space** from (0, 0, 0) to (0, 0, 10), and another from (20, 0, 40) to (20, 0, 50).
2. Add a **Bridge**, and set its **From** to the first line and its **To** to the second.

It leaves the first line and joins the second with no corner, and with no sudden change in how it bends. Sweep a circle along it for the pipe.

A Bridge takes the ends nearest each other. If two are about as near, it asks: set **From where** and **To where** to the start or the end.
**Part-way along** joins the middle of a curve, or a closed one. Under **More options**, a larger **From reach** or **To reach** swings the bend wider at
that end, and a smaller one turns it tighter.

## If it goes wrong

- **"The bridge would cross itself":** choose the ends that face each other, or give a smaller reach.
