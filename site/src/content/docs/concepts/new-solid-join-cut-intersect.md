---
title: New solid, join, cut and intersect
description: Features such as Extrude add to, cut from or intersect with a solid in the same node, through their Result and Target.
sidebar:
  order: 5
---

Most features change a solid you already have. A boss is joined to a plate; a pocket is cut into it. In Swarf, the
feature does that itself, in its own node: an extrusion can be a **new solid**, or be **joined** to a solid, **cut**
from it, or **intersected** with it.

## Result and target

These nodes have a **Result** and a **Target**:

- [Extrude](/swarf/reference/operations/features/op-extrude/) and
  [Extrude sketch](/swarf/reference/operations/features/op-extrude-sketch/)
- [Revolve](/swarf/reference/operations/features/op-revolve/), [Loft](/swarf/reference/operations/features/op-loft/),
  [Sweep](/swarf/reference/operations/features/op-sweep/) and
  [Thicken](/swarf/reference/operations/features/op-thicken/)
- [Mirror](/swarf/reference/operations/patterns/op-mirror/),
  [Pattern in a line](/swarf/reference/operations/patterns/op-pattern-line/) and
  [Pattern round a circle](/swarf/reference/operations/patterns/op-pattern-circle/)

**Result** is one of *New solid*, *Join*, *Cut* or *Intersect*. **Target** is the solid to join to, cut from or
intersect with; it's only asked for, and only used, when the result isn't a new solid. The graph reads the way you'd
say it: "Extrude sketch: 4 mm, joined to link".

For combining any two solids you already have, the separate
[Join](/swarf/reference/operations/booleans/op-join/), [Cut](/swarf/reference/operations/booleans/op-cut/) and
[Intersect](/swarf/reference/operations/booleans/op-intersect/) nodes are still there. Each takes a **Target** and a
**Tool**: a new one takes the node before it as its tool, and as its target the nearest solid above that the tool
wasn't made from, which is the order parts are usually built in (the body, then the tool, then Cut). If that's the
wrong way round, **Swap target and tool** in the inspector exchanges them.

## How a new node picks Join

The target is always an argument you can see and change, never a guess made behind your back. When you add one of
these nodes, from the palette, from picks in the view, or by an assistant, Swarf follows its faces or sketch back to
the solid they came from: through selectors, and through a sketch placed on a face. If it finds one, that solid
becomes the target and the node is set to **Join**, which is what most extrusions mean. If it can't tell, the node stays
a **new solid**, for you to choose.

If you then switch a node with no target to Join, Cut or Intersect, Swarf fills in the target the same way, in the same
undo step.

Mirror and the patterns join the solid they copy: model half a part and mirror it to get the whole, or pattern a boss
into a row of bosses. For a row of holes, choose Cut and the plate as the target.

## Cut and intersect go into the material

When the result is Cut or Intersect, the distance is a **depth**: the extrusion goes into the solid, against the
faces' outward direction, or into the face a sketch is placed on. So "Cut, 4 mm" on a top face makes a pocket 4 mm
deep. A negative distance goes the other way, and a distance of zero is an error, since nothing would be made.

## When it doesn't do what you meant

Each of these is a **warning** on the node, not a quiet result:

- A join that doesn't touch its target makes separate solids, and says how many.
- A cut that doesn't touch its target removes nothing, and says so. Often the depth's sign is the wrong way round.
- An intersection with nothing in common is empty.

If the combining itself fails, the error says that the feature worked and the joining (or cutting) didn't, so you know
where to look.

![A rounded rectangle placed on the link's top face and extruded, the inspector showing Result set to Join and Target set to the link.](../../../assets/generated/screens/link-finished.png)
