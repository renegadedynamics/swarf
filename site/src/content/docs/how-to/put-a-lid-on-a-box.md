---
title: Put a lid on a box
description: Place one part against another by a face of each, so it stays there as the other changes.
sidebar:
  order: 15
---

To put one part on another (a lid on its box, a bracket against a wall, a peg in its hole), pick a face of each and say
how they go together. Swarf works out the turn and the move, and the part stays in place when the other part changes.
You'll put a 30 × 16 × 4 mm lid on a 40 × 20 × 10 mm box.

## Steps

1. Add a **Box** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac), 40 × 20 × 10 mm.
   Then add a second **Box**, 30 × 16 × 4 mm, for the lid. To see both and pick on both, put them in a **List**.
2. Click the lid's bottom face, then **Shift+click** the box's top face. The order matters: the part you pick first is
   the one that moves.
3. Choose **Put on that face** in the picks' panel, the toolbar beside the picks, or the menu (right-click). A
   **Place against** node is added after them and selected. The lid now sits on the box, centred on its top. The List
   still holds the lid as you drew it too, as one of its items: hide that body with its eye in the view, or join the
   placed lid to the box after the list.
4. To change how it sits, drag its handles: the ring turns it about the top's normal, and snaps where the edges line
   up; the two arrows slide it across the top, and snap to **centred** and **edges in line**; the arrow along the normal
   sets a gap (under **More options** in the inspector, with **Flip**). Or type the values in the inspector.

Two faces that should end up level side by side, such as two parts' tops, take **Make flush**: the part moves only
along the face's normal. Two round faces, such as a peg and a hole, take **Align axes**: the axes are put in line,
centre on centre, and **Along** slides the peg along the axis (its handle snaps where the ends line up).

**Put on that face** moves the part in the model. It isn't **Put on the bed**, which says which way up a part prints and
moves nothing.

## What you should see

The lid from Z 10 to 14, centred over the box: 30 × 16 × 4 mm, 1,920 mm³. Make the box 60 mm long or 16 mm tall and
the lid follows it: it is held to the box's top face, not to where that face was.

## If it goes wrong

- **"The placed part overlaps the part it is placed against":** the lid has gone into the box, not onto it. You picked
  a face on the inside, or set **Flip**, or a negative gap. The warning says how much they share.
- **"The slide takes the face right off the face it is placed on":** the slide moved the lid past the box's edge. Drag
  it back: the arrow snaps to centred.
- **"Both faces are of the same part":** pick the second face on the other part.
- **"… is made from …: each would be placed against the other":** you placed the box on the lid that was placed on the
  box. Place each part once, against a part that isn't made from it.
- **A face is curved, or isn't round:** **Put on that face** and **Make flush** take flat faces; **Align axes** takes
  round ones.

The [Place against reference](/swarf/reference/operations/placing/op-place-against/) lists every parameter.
