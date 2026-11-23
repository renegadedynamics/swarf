---
title: Draw over a picture
description: Lay a photograph or a scan on a plane, scale it by two points whose distance you know, and draw over it in a sketch.
sidebar:
  order: 14
---

A broken bracket photographed on a cutting mat, a hand drawing on squared paper, a scan of an old part's drawing: a
**reference image** lays the picture on a plane at its true size, so you can draw a sketch over it. The picture is only
something to draw over. It is never part of the model: not a solid, not exported, not printed, never picked.

## Bring the picture in

Run **Reference image…** in the palette and choose a PNG or JPEG, or drop the picture on the window (**Import…** takes
one too). A **Reference image** node appears, lying on the XY plane, half seen through.

Until you scale it, Swarf doesn't know how big it is: it is shown 100 mm wide, and its node warns that it isn't scaled
yet, so a sketch drawn over it is never quietly the wrong size.

## Scale it by two points

1. Photograph or scan the part with something of known length in the picture: a ruler, the squares of a cutting mat, a
   hole whose diameter you know. The further apart the two points, the truer the scale.
2. Select the reference image and run **Scale reference image by two points** (in the palette).
3. Click the first point on the picture, then the second. **Esc** stops, leaving the picture as it was.
4. Type the true distance between them in **Distance**, which has the keyboard, and press **Enter**.

The picture is scaled so the two points lie that far apart. Until you type the distance it stays unscaled, and says the
distance is wanted: Swarf never guesses one. The two points and the distance are kept in the node as you gave them, so
you can read them again and change them; run the command again at any time to rescale (new points want a new distance).

With no pointer, set **Scale** to **By two points** in the inspector and type the points (in the picture's own pixels,
from its top left corner, as a paint program shows them: a phone's portrait photograph is counted standing up, as it is
shown) and the distance. Or choose **By its width** and type how wide
the picture is.

## Line it up and draw over it

- **Plane**: XY, XZ or YZ (moved along its normal if need be), a plane node, or one flat face of the model.
- **Centre X** and **Centre Y**: where the picture's middle is on its plane.
- **Turn**: to square up a photograph taken at a slant.
- **Opacity**: how solid it is drawn, from 0 to 1.

Then add a **Sketch** on the same plane and draw over the picture: in the sketch the picture lies under what you draw,
and the model in front of it hides it. **Hide the reference image** (in the palette) takes it out of the view and **Show
all faces and shapes** (**A**) brings it back; **Suppress the node** works on it as on any node.

## What it costs, and what it isn't

A picture of at most 64 MB, 16,384 pixels a side and 64 million pixels in all is drawn; past that it is refused,
saying so, before it is decoded (a picture to draw over needs a few thousand pixels at most). The picture is kept in the
document, or beside it by its path, as any imported file is.

Swarf doesn't trace a picture into curves: you draw over it. In the exported C# a reference image is a comment naming
its file, and nothing more.
