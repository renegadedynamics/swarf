---
title: Draft faces for a mould
description: Tilt a solid's sides by a few degrees so it lets go of a mould or a print bed.
sidebar:
  order: 6
---

Draft tilts faces by a small angle, so a part comes out of a mould, or a mould off a part. You'll taper the sides of a
20 × 20 × 10 mm block by 3°, keeping its bottom as it is and narrowing it towards the top.

## Steps

1. Add a **Box** from the palette (**Ctrl+K**), 20 × 20 × 10 mm.
2. With the box's row selected, click one side face in the view, then **Shift**+click the other three. Orbit the view
   (drag with the left button) to reach the back ones. The panel should say "4 faces picked".
3. Choose **Draft** in the panel. The new row tilts the picked faces by 3°.
4. Set the neutral plane, where the faces keep their place and about which they turn. The default is XY through the
   origin, which is the middle of a box centred there. Set Offset to −5 mm to move it to the box's bottom, so the
   bottom stays 20 × 20 mm.
5. Set Angle. Positive narrows the solid going the way the plane faces, up for XY; negative widens it.

![A 20 × 20 × 10 mm block with its four sides drafted 3°, narrower at the top, the bottom unchanged.](../../../assets/generated/screens/drafted-block.png)

## What you should see

A block with sloping sides: 20 mm across at the bottom, a little over 18.9 mm across at the top. The top and bottom
stay flat.

For a different pull direction, choose the XZ or YZ plane: XZ faces −Y and YZ faces +X, and a positive angle narrows
the solid that way.

## If it goes wrong

- **"The draft can't be added to the face at (0, 0, 5)":** one of the faces is parallel to the neutral plane, such as
  the top of the box with plane XY. It has nothing to turn about. A Draft row added from the palette starts with the top
  faces, so pick the sides instead.
- **"The angle can't be zero: nothing would be drafted":** set an angle; up to 89° either way.
- **"Those faces can't be drafted: Draft not supported on face(s) with geometry: SPHERE":** draft works on flat,
  cylindrical and conical faces only.
- **A "picked by number" warning:** no selector picks exactly those faces. After a change above, the numbers can mean
  other faces, so check the draft after changing the box.

The [Draft reference](/swarf/reference/operations/features/op-draft/) lists every parameter.
