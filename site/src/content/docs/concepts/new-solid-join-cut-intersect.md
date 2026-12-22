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

- [Extrude](/swarf/reference/operations/features/op-extrude/), of a sketch or of faces
- [Revolve](/swarf/reference/operations/features/op-revolve/), [Loft](/swarf/reference/operations/features/op-loft/),
  [Sweep](/swarf/reference/operations/features/op-sweep/) and
  [Thicken](/swarf/reference/operations/features/op-thicken/)
- [Mirror](/swarf/reference/operations/patterns/op-mirror/),
  [Pattern in a line](/swarf/reference/operations/patterns/op-pattern-line/) and
  [Pattern round a circle](/swarf/reference/operations/patterns/op-pattern-circle/)

**Result** is one of *New solid*, *Join*, *Cut* or *Intersect*. **Target** is the solid to join to, cut from or
intersect with; it's only asked for, and only used, when the result isn't a new solid. The graph reads the way you'd
say it: "Extrude: 4 mm, joined to link".

For combining any two solids you already have, the separate
[Join](/swarf/reference/operations/booleans/op-join/), [Cut](/swarf/reference/operations/booleans/op-cut/) and
[Intersect](/swarf/reference/operations/booleans/op-intersect/) nodes are still there. Each takes a **Target** and a
**Tool**: a new one takes the node before it as its tool, and as its target the nearest solid above that the tool
wasn't made from, which is the order parts are usually built in (the body, then the tool, then Cut). If that's the
wrong way round, **Swap target and tool** in the inspector exchanges them.

## How a new node picks Join

The target is always an argument you can see and change, never a guess made behind your back. When you add one of
these nodes, from the palette, from picks in the view, or by an assistant, Swarf follows its faces or sketch back to
the solid they came from: through selectors, and through a sketch drawn or placed on a face. If it finds one, that solid
becomes the target and the node is set to **Join**, which is what most extrusions mean. If it can't tell, the node stays
a **new solid**, for you to choose.

If you then switch a node with no target to Join, Cut or Intersect, Swarf fills in the target the same way, in the same
undo step.

Mirror and the patterns join the solid they copy: model half a part and mirror it to get the whole, or pattern a boss
into a row of bosses. For a row of holes, choose Cut and the plate as the target.

## Cut and intersect go into the material

When the result is Cut or Intersect, the distance is a **depth**: the extrusion goes into the solid, against the
faces' outward direction, or into the face a sketch is drawn on. So "Cut, 4 mm" on a top face makes a pocket 4 mm
deep. A negative distance goes the other way, and a distance of zero is an error, since nothing would be made.

## How far an Extrude goes

Extrude's **Extent** says how far:

- **One way** and **Symmetric** go a Distance.
- **Up to a face** goes to the one face you pick.
- **Up to the next face** goes until it meets a solid, or, if it starts inside one, until it comes out. **Up to the last
  face** goes to where that solid ends for good. The solid is the Target, or another one you choose for **Of**; a new
  solid has no Target, so it needs **Of**.
- **Through** cuts right through the target.

For the next and the last face, each part of the sketch stops where it meets the solid itself. Under a shelf that covers
half of it, one half stops at the shelf and the other goes on to what is above. A pocket cut up to the next face from the
top of a block stops at a hole across it only where it comes down on the hole: past the hole's sides, it goes on to where
it comes out of the block.

The solid must lie across the whole of the sketch's path; if part of the sketch would go past it, the node says so.

A few overhangs on the way to the next face can't be worked round, such as a ring standing on edge, or a smooth lump that
hangs down. The node then says which face is in the way. If the extrusion may go on past it, choose Up to the last face, which
looks only at where the solid ends. Now and then a curved face turns back by next to nothing, or Swarf can't be sure that
it doesn't: it makes the solid, and a warning says which, and asks you to check it.

Working round overhangs may take a while on a busy solid. **Try for**, under **More options**, says how long to go on: 20
seconds unless you choose longer. If it runs out, the node says so, and nothing is shown. A busy computer
takes longer, so when it is quieter, press **Try again** under the error.

Under **More options**, **Direction** can be **Slanted**: the extrusion leans over along an axis you choose, and its
Distance is measured along the slant, so it stands less high than it is long.

## When it doesn't do what you meant

Each of these is a **warning** on the node, not a quiet result:

- A join that doesn't touch its target makes separate solids, and says how many.
- A cut that doesn't touch its target removes nothing, and says so. Often the depth's sign is the wrong way round.
- An intersection with nothing in common is empty.

If the combining itself fails, the error says that the feature worked and the joining (or cutting) didn't, so you know
where to look.

![A rounded rectangle drawn on the link's top face and extruded, the inspector showing Result set to Join and Target set to the link.](../../../assets/generated/screens/link-finished.png)
