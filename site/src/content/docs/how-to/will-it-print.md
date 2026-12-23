---
title: Will it print?
description: Check a part before you print it, which way up it prints, whether it fits your printer's bed, what will droop or need supports, and what is too thin to print.
sidebar:
  order: 15
---

Three questions decide whether a first print works, and they are easy not to ask: does the part fit the bed, are there
overhangs that will droop or need supports, and are there walls too thin to print. **Print checks** answers all three
from the geometry and shows the answers on the part. Swarf isn't a slicer: this is advice to look at before slicing,
and the slicer still decides the supports, the infill and the walls it lays.

## Steps

1. Finish the part, or open the bracket to try it (**Example: a bracket** in the palette,
   [**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac).
2. Choose **Print checks: will it print?** from the palette, or right-click empty space in the view. The checks run
   while you go on working, with **Cancel** beside them; a part of a few thousand faces takes under a second.
3. Read the panel under the view. Each finding is listed with its figures, and drawn on the part: an overhang in the
   warning's colour, a thin wall in another, a bridge that prints quietly. The bed is drawn as a plane under the part.
   Click a finding to frame it in the view.
4. Change the model, and the findings say **out of date** and leave the part: choose **Check again** (the magnifier)
   for the model as it is now.

For the bracket the answer is "nothing to look at": it fits the bed, its plate rests on it, and its boss and slot
have no ceilings.

## Which way up

At first a part prints as drawn: its own Z up, resting on its lowest point. To print it on another face, pick that
face (it must be flat) and choose **Put on the bed** from the picks' toolbar or the face's menu. Pick it on the
finished part: with nothing selected, or the last node selected. The checks then measure with that face down, and STL,
3MF, glTF, STEP and BREP exports turn the part so, resting on the bed, so the slicer gets it the right way up. The export's message
says it turned it, with **Export again as drawn** beside it; **Export as drawn, not turned for printing** in the palette
keeps the face for the checks but exports the part as drawn; **Print as drawn, Z up** puts it back.

Swarf keeps the face itself, as it keeps the edges a fillet rounds, so it follows the part through your edits: make
the part longer and the same face stays down. If an edit means the face can't be found as it was (a Rotate added
after, a Mirror, or the step that made the face switched off), the checks say which way up is **in doubt** and check the part as
drawn, and an export goes out as drawn and says so: never on another face. Put the right face on the bed again, or, if
the face found now is the one, choose **Keep the face found now** in the panel.

Which way up is saved in the document, and undone as any edit is.

## What each finding means

- **Too big for the bed:** the part is longer, wider or taller than your printer's bed and build height, the way up it
  prints, by the figures said. A part that fits only turned a quarter turn is a quiet note: turn it in the slicer.
- **Nothing flat rests on the bed:** the part stands on an edge or a point (a ball, a cylinder on its side). It may not
  stick, or may tip over: put a flat face down, or add a brim or supports in the slicer.
- **An overhang** steeper than 45° from vertical (your figure): each layer rests on less than half of the one below,
  so it is likely to droop and to need supports. A curved face is split where its slope crosses the limit, so a ball
  shows only the cap under it. A slope of exactly the limit (a 45° chamfer or countersink) isn't said.
- **A flat ceiling held at both sides** no wider than 10 mm (your figure) is a **bridge**: printers lay a line across it,
  and it usually prints. Wider, it is likely to sag. Held on one side only, it is a ledge: an overhang. A ceiling held on
  two sides that meet (a triangle) is a bridge too, laid between them.
- **A ceiling with a hole through it** (a hole going on up through it, as over a counterbore printed upside down): the
  hole cuts the lines laid across it, and the pieces either side of it are held at one end only, so they may droop into
  it. Every line across the hole is looked at; a hole narrower than a nozzle line where a line crosses it is bridged over.
  Said where the longest piece is at least two nozzle lines long and lies partly clear of the lines laid along the
  ceiling's held sides, with how long it is; a rim round the hole narrower than that is printed as the hole's own lines. Print it the other way up, or support it; a nut trap's pocket is told its own
  way (see [A nut trap](/swarf/how-to/make-holes-for-screws/#a-nut-trap)).
- **A flat skin** (a thin place lying flat, as a sacrificial layer is): printed as layers, not as nozzle lines, so it is
  judged by your printer's layer height (0.2 mm unless given): at least one layer prints; thinner, a slicer may leave it
  out. A nut trap's sacrificial layer is judged by the trap's own Layer height.
- **A thin wall:** thinner than two lines of your nozzle (0.8 mm for a 0.4 mm nozzle), so it may not print, or be
  weak. A thin place between a hole and the side of the part, or between two holes, is a thin wall too. Each thin
  place is one finding, its area one side's.
- **A sharp edge:** where two faces meet at less than 60° (a knife edge), or a point closes in (a cone's tip), the edge
  prints blunt, which is usually fine: said once for each, quietly. One resting on the bed isn't said. A thin rib
  with a flat top is a thin wall, whatever its taper.

## Left out, and not checked

- A round hole up to Ø6 mm, lying flat or tilted, isn't counted as an overhang: its roof droops a little, and a screw
  or a pin doesn't notice. It must be a whole round bore: a cove or a groove is judged by its slope like any face. A
  modelled thread in a bigger hole, or one standing upright, shows its flanks as overhangs.
- The faces resting on the bed aren't overhangs.
- Text or a rib standing proud isn't a thin wall by its height: only across it.
- A body hidden in the view isn't checked, as it isn't exported. Several bodies are checked together, as placed.
- An imported mesh isn't checked: **Mesh to solid** makes a closed one a solid first.
- A surface, a sketch or a curve in the same list as a solid isn't checked, and the panel names it: only solids are printed, so an STL or 3MF
  leaves it out too. **Thicken** makes a surface a solid.
- The checks don't cover warping, how well the first layer sticks, stringing, the fit between parts
  ([Check fit](/swarf/how-to/check-that-parts-fit/) does that), or anything the slicer decides.

## Your printer's figures

The panel says what the part was checked against and where the figures come from. Choose your printer's bed with
**Bed** on the view's bar, and type the nozzle, the thinnest wall, the overhang limit, the longest bridge, the first
layer's height and the layer height in the panel: they are kept on this machine, not in the document, so every part you check uses them, as do the command line
and Claude.

An export never waits for the checks. If you have run them on the part as it is, an STL or 3MF export of a part with
findings says so in its message, once: a warning, not a refusal, as supports in the slicer may be all a part needs. If
you haven't, its message says, quietly, that the checks haven't been run on it.

## From the command line and Claude

`swarf print-check part.swarf` says the same findings with the same figures; `face=N` puts the result's face number N
on the bed first (the numbers `swarf describe` and export's `--face` use). Claude has the same check as its
`print_check` tool.
