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
4. Set the Text's **Plane** to the Faces node from step 2 (choose it in the Plane input's list). The text's origin goes
   to the model's origin dropped onto the face, here its middle, since the box is centred there. For a face away from
   the origin, use a **Plane of a face** with its Origin at the face's centre.
5. Add **Extrude**. Because the sketch sits on the box's face, Swarf sets Result to **Join** and Target to the
   box. Set Distance to 1 mm.
   - To **emboss**, leave Result on Join: the letters stand 1 mm proud.
   - To **engrave**, choose **Cut**: the letters go 1 mm into the face. Cutting always goes into the face the sketch is
     on, so the distance stays positive.

On the top of a box standing on the XY plane you can give the Text the plane XY moved the box's height instead (`XY + 5 mm`).
Then Swarf can't tell which solid you mean, so set Result and Target yourself.

![A 60 × 20 × 5 mm plate with "Swarf" engraved 1 mm into its top.](../../../assets/generated/screens/engraved-plate.png)

## What you should see

The plate with the letters cut into it or raised from it. Holes in letters such as "a" and "o" stay holes.

## Along a curve, or round a circle

1. Draw the line the text is to follow in a [Sketch](/swarf/reference/operations/sketches/sketch-drawn/): lines, arcs and
   splines joined end to end, or one closed shape such as a circle.
2. In the Text, set **Lies** to **Along a path** and **Path** to that sketch. The text is on the sketch's plane, so draw the
   sketch on the face you're lettering.
3. **Across** puts the text at the path's start, about its middle, or up to its end, and **Shift** moves it further on.
   **Sits** stands it on the path, astride it or hung under it.

Round a circle or another closed shape, the text is read clockwise from the top, outside the line. Turn on **Run the other
way** and it goes inside, along the bottom, still reading from left to right. For a badge, use one Text of each.

To put it about another place than the top, make the sketch into a **Curve from edges** with a
[Start](/swarf/concepts/planes-and-axes/#choosing-where-a-curve-starts), and choose that as the Path.

## In a font of your own

Drop a font file (.ttf, .otf or .ttc) on the window, or choose it with **Import…**: Swarf adds a Text in that font. Or set a
Text's **Font from** to **A file** and choose it there. A small font is kept in the document, so it goes wherever the document
does, and works in the browser, where Swarf can't see the fonts you have installed. A .ttc file holds several fonts: name
the one you want under **Which font**.

## If it goes wrong

- **"The text is 82 mm long and its path only 60 mm"**, or it **runs past the end of its path**: make the text smaller, the
  path longer, or the Shift less.
- **"The path bends so tightly that letters lie on one another"**: they've been joined where they do. Make the text smaller,
  or the bend wider.
- **"This text has letters of a script read from right to left"**: Swarf sets every letter from left to right, in the order
  typed, so check that Hebrew reads as you meant, and if it doesn't, type it in the opposite order. The note stays either way, as
  Swarf can't tell which you did. Arabic's letters aren't joined either: import a drawing of the words instead.
- **A warning that the font was replaced:** the font named isn't installed, so Liberation Sans is used. Liberation
  Sans ships with Kerf, so it's the same on every computer.
- **"The font has no shape for some of the characters":** choose a font that has them, or leave them out.
- **"Plane takes a plane, or one flat face; it was given 2 faces":** the Plane's selector selects more than one face,
  or a curved one. Pick a single flat face.
- **"The extrusion doesn't touch the target: nothing was cut":** the text isn't on the target, or the target is the
  wrong node.

See [Text](/swarf/reference/operations/sketches/sketch-text/) and [Extrude](/swarf/reference/operations/features/op-extrude/)
in the reference. **Place** puts a sketch already made on another plane, if you'd rather keep the Text on XY.
