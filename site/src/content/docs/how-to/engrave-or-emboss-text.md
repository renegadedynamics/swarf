---
title: Engrave or emboss text
description: Cut letters into a face, or raise them from it, with a Text sketch extruded onto the solid.
sidebar:
  order: 2
---

You'll put the word "Swarf" on the top of a 60 × 20 × 5 mm plate, cut 1 mm in (engraved) or raised 1 mm (embossed).

## Steps

1. Add a **Box** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac) and make it 60 × 20 × 5 mm.
2. With the box's node selected, click its top face in the view. In the panel that appears, choose **Selector node**.
   Swarf adds a Faces node after the box that selects that face.
3. Add a **Text** node. Set Text to `Swarf` and Size to 10 mm: the font's em, a little more than a capital's height.
   Font, Style, Across and Down are optional; by default the text is centred on its origin.
4. Add **Place**. Its Sketch is the text before it. Set its Plane to the Faces node from step 2 (choose it in the Plane
   input's list). The text's origin goes to the model's origin dropped onto the face, here its middle, since the box is
   centred there. For a face away from the origin, use a **Plane of a face** with its Origin at the face's centre.
5. Add **Extrude sketch**. Because the sketch sits on the box's face, Swarf sets Result to **Join** and Target to the
   box. Set Distance to 1 mm.
   - To **emboss**, leave Result on Join: the letters stand 1 mm proud.
   - To **engrave**, choose **Cut**: the letters go 1 mm into the face. Cutting always goes into the face the sketch is
     on, so the distance stays positive.

On the top of a box centred on the origin you can place it on XY moved half the box's height instead (`XY + 2.5 mm`).
Then Swarf can't tell which solid you mean, so set Result and Target yourself.

![A 60 × 20 × 5 mm plate with "Swarf" engraved 1 mm into its top.](../../../assets/generated/screens/engraved-plate.png)

## What you should see

The plate with the letters cut into it or raised from it. Holes in letters such as "a" and "o" stay holes.

## If it goes wrong

- **A warning that the font was replaced:** the font named isn't installed, so Liberation Sans is used. Liberation
  Sans ships with Kerf, so it's the same on every computer.
- **"The font has no shape for some of the characters":** choose a font that has them, or leave them out.
- **"Plane takes a plane, or one flat face; it was given 2 faces":** the Plane's selector selects more than one face,
  or a curved one. Pick a single flat face.
- **"The extrusion doesn't touch the target: nothing was cut":** the text isn't on the target, or the target is the
  wrong node.

See [Text](/swarf/reference/operations/sketches/sketch-text/), [Place](/swarf/reference/operations/sketches/sketch-place/)
and [Extrude sketch](/swarf/reference/operations/features/op-extrude-sketch/) in the reference.
