---
title: Change a part by moving its faces
description: Move faces of a solid in or out, to make an imported part taller, a hole wider or a pocket deeper.
sidebar:
  order: 12
---

A part you made in Swarf has its steps: to make it taller, change the box it began as. A part from a STEP file has none. **Move faces** changes it as it
is: pick faces, and say how far to move them. You'll make a bracket's plate thicker and the boss on it wider.

## Steps

1. Select the solid's node: an [import](/swarf/how-to/importing/), or any other solid.
2. In the view, click the face to move. **Shift**+click adds more.
3. Choose **Move this face** in the panel, or **Move** beside the picks. The new node, **Move faces**, goes straight after the solid.
4. Drag the arrow on the face, or set the **Distance**. It is how far the face moves out of the solid; less than nought moves it in.

![A plate with a round boss whose side has been moved out 3 mm, the round at its foot moved with it, and the handle on it.](../../../assets/generated/screens/move-faces-boss.png)

**A hole's wall faces the middle of the hole.** So moving it out makes the hole narrower, and moving it in, a Distance of -1 mm, makes it 1 mm wider all round:
2 mm more across.

## What moves with it

The faces beside a moved face stay where they are, and are carried on or cut back to meet it:

- A flat side goes on straight. If it slants it goes on slanting, so the moved face changes size.
- A round along an edge of the moved face keeps its radius, and goes with it.
- A bevel stays where it is, so it gets wider or narrower as the face moves past it.

To move a slot or a pocket whole, or to thicken every wall, pick all of its faces: they move together, each square to itself.

## If it goes wrong

- **"Moving the face in 12 mm is too far":** it would pass a face beside it, close a hole up, or run into something. Kerf's words beneath say more. Move it less. To go right through
  something, use a [Cut](/swarf/concepts/new-solid-join-cut-intersect/).
- **"The move couldn't be confirmed":** Kerf made the solid, then threw it away, as its volume wasn't what Kerf reckons the move should give. That can happen to a right one, where some
  of the sides beside slant in and others out. Move the face half of the way, then the rest with another Move faces.
- **"The faces run into another face of the solid, or into another body":** a pocket's floor has come out through the bottom, say, or a small body now lies inside a larger one.
  It can't be a solid part, so it is refused. Bodies that stood against each other before the move, and still only do, are fine.
- **"The face can't be moved, however little":** often a round picked by itself, a corner where several rounds meet, or the end of a bar whose side is part round and part flat.
  Where everything beside a flat face is square to it, [Extrude](/swarf/concepts/new-solid-join-cut-intersect/) the face and join it on, or cut it off. Otherwise pick the
  faces beside it too. In a part you made, move the faces before the step that rounds it.
- **"The solid has a hollow closed inside it", or "has free-curved faces, such as a thread's or a loft's":** Kerf can't yet remake such a solid round a moved face. With a
  modelled thread it takes a minute or two to say so. Move the faces before the step that makes the hollow, the thread or the loft.
- **"The faces picked are on 2 separate bodies":** give each body a Move faces of its own.

See [Move faces](/swarf/reference/operations/features/op-move-faces/) in the reference.
