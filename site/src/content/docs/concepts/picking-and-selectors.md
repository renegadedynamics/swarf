---
title: Picking and selectors
description: You pick faces and edges in the view, and Swarf keeps them as a selector, a description that still finds the right ones after you change the model.
sidebar:
  order: 4
---

Fillets, chamfers, extrusions and shells work on part of a solid: some of its edges or faces. You choose them by
picking in the view. What Swarf keeps in the node, though, isn't "edge 7": it's a **selector**, a short description of
which edges you meant, such as "the top edges".

## Picking

Click a face or an edge in the view to pick it; hold **Shift** to add more ([every key and
gesture](/swarf/reference/shortcuts/)). A selector chooses one kind of thing, so pick only edges or only faces, all on
one solid or sketch. (No selector selects vertices: picking one says so.)

The picks panel then offers **selectors that select exactly what you picked**, simplest first, each checked against
the solid, and what you can do with them: Fillet, Chamfer or Sweep along for edges, Extrude, Thicken, Shell or Draft
for faces, a selector node of its own, or **Use for…** the selected node's own edges or faces (or, for one flat face,
its plane: [planes and axes](/swarf/concepts/planes-and-axes/)). **Select similar** picks every edge
in the same direction or of the same radius, or every face facing the same way.

![The top edges of a box picked in the view, the picks panel showing the suggested selectors with "top edges" chosen and the Fillet and Chamfer actions.](../../../assets/generated/screens/picks-panel.png)

## Why a selector, not a number

A solid's edges and faces are numbered, but the numbers are only the order Kerf happens to list them in. Change
something above, such as making a hole bigger or rounding a corner, and edge 7 can become a different edge entirely.
A fillet that stored "edge 7" would round the wrong edge, and nothing would tell you.

A selector is a list of Kerf's steps, read left to right. The top edges of a box are:

```
.GroupBy(Axis.Z).Last()
```

That is: group the edges by height, and take the last (highest) group. The graph shows it in words, as "top edges".
Make the box taller, wider or rounder and the selector still finds the top edges, because it describes them by where
they are, not by their place in a list. Other steps select by direction (`.ParallelTo(Axis.Z)`, "parallel to Z"), by
kind (`.Where(GeomType.Circle)`, the round edges) or by size (`.GroupBy(ShapeKey.Radius).Last()`, the largest radius).
The [Edges](/swarf/reference/operations/selectors/select-edges/) and
[Faces](/swarf/reference/operations/selectors/select-faces/) reference pages list them all.

A selector can be written inside the node that uses it, or be a node of its own, named, so several nodes can use it.
In the inspector you can build one a step at a time with **Add a step…**, seeing how many it selects as you go, and
**Show what it selects** highlights them in the view.

## When no selector fits

Sometimes no selector picks exactly what you want. Then Swarf picks them by number (`.Numbered(3, 7)`), and the node
always warns that the numbers can mean other edges or faces after a change above. Treat it as a last resort, and check
the node whenever you change something above it.

## What it selected when made: noticing when a selection changes

Even a good selector can select something you didn't expect after a big change. Round the vertical edges of a box, and
"top edges" now finds eight edges, four of them arcs, rather than four straight ones. Usually that's what you want,
but not always.

So a selector also remembers **what it selected when made**: how many, what kind, and roughly
where and how big. If a change above makes it select something quite different, its node shows a warning saying what
changed, such as "This selector now selects 8 edges instead of 4, circle and line instead of line, unlike when it was
made." The same edges moved or resized a little don't warn: only a move or a change of size larger than the
selection itself does.

When you see the warning, look at what the selector selects now. If it's right, click **Remember this selection** in
the inspector, and it will warn again only if the selection changes again. If it's wrong, change the selector's steps,
or pick again.
