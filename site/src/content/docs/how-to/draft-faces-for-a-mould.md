---
title: Draft faces for a mould
description: Tilt a solid's sides by a few degrees so it lets go of a mould or a print bed.
sidebar:
  order: 6
---

Draft tilts faces by a small angle, so a part comes out of a mould, or a mould off a part. You'll taper the sides of a
20 × 20 × 10 mm block by 3°, keeping its bottom as it is and narrowing it towards the top.

## Steps

1. Add a **Box** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac), 20 × 20 × 10 mm.
2. Add a **Draft** after it. A new draft starts with no faces chosen, and tilts nothing until you choose: the
   inspector offers the faces halfway up the solid first, a box's four sides, so choose that. For other faces, click one in the view, **Shift**+click the rest (orbit to reach the back ones), and choose **Draft** in the
   panel instead. A Draft has no Shape to set: it tilts faces of the solid they are selected of, which its **Faces**
   input shows as **Of** in the inspector.
3. The new node tilts the faces by 3°.
4. Set the neutral plane, where the faces keep their place and about which they turn. The default is XY through the
   origin, which is the bottom of a box standing on it, as a new box does, so the bottom stays 20 × 20 mm. To keep
   another height, move the plane along its normal (`XY + 5 mm` is halfway up a 10 mm box). Or pick the box's bottom face in the view and choose **Use
   for Draft's Neutral plane**: a face's plane faces out of the solid, down for a bottom face, so a positive angle then
   widens the solid going up.
5. Set Angle. Positive narrows the solid going the way the plane faces, up for XY; negative widens it.

![A 20 × 20 × 10 mm block with its four sides drafted 3°, narrower at the top, the bottom unchanged.](../../../assets/generated/screens/drafted-block.png)

## What you should see

A block with sloping sides: 20 mm across at the bottom, a little over 18.9 mm across at the top. The top and bottom
stay flat.

For a different pull direction, choose the XZ or YZ plane: XZ faces −Y and YZ faces +X, and a positive angle narrows
the solid that way.

## Or taper as you extrude

An **Extrude** has a **Taper** of its own, under **More options**, so a boss or a pocket can lean without a Draft. A
positive angle leans the sides in as they go, and a negative one leans them out. Once there is a Taper, two more choices
are there:

- **Corners:** a corner the taper opens is **Sharp**, or **Rounded** more the further it goes. The outside corners open
  as the sides lean out, an inside corner as they lean in, and a hole's as the hole widens. A corner that closes stays
  sharp.
- **Holes: Lean the other way** widens a hole as the outside narrows, so every wall leans one way and the part lets go
  of a mould. **Lean with the outside** narrows it as the outside narrows, so the walls keep their thickness: a funnel
  is a ring with a Taper and this.

A taper goes only as far as the shape stays the same: where a side would shrink to nothing or a hole would close, the
error says how far it can go.

## If it goes wrong

- **"The draft can't tilt … by 3°":** one of the faces is parallel to the neutral plane, such as the top of the box
  with plane XY. It has nothing to turn about: pick the sides instead.
- **"The angle can't be zero: nothing would be drafted":** set an angle; up to 89° either way.
- **"Those faces can't be drafted."**, with Kerf's words beneath naming the kind of face (a sphere's, say): draft works
  on flat, cylindrical and conical faces only.
- **A "picked by number" warning:** no selector picks exactly those faces. After a change above, the numbers can mean
  other faces, so check the draft after changing the box.
- **"No faces chosen yet: nothing is drafted"** (a warning): the Faces selector has no rule yet, so the node gives the
  solid as it was. Pick the faces, or choose steps in the inspector.

The [Draft reference](/swarf/reference/operations/features/op-draft/) lists every parameter.
