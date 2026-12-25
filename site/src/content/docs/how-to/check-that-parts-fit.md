---
title: Check that parts fit
description: Find whether the parts of a design overlap, touch, or come too close to print apart, from the exact solids, with the figures drawn on the model.
sidebar:
  order: 15
---

A design of several parts (a box and its lid, a bracket and its mount, a bolt in a tapped hole) can go wrong in ways
that are hard to see: two parts that overlap can't both be printed, and two that touch, or nearly touch, fuse if they
are printed together. **Check fit** looks at every pair of parts and says which overlap (by how much), which touch, and
which come closer than the gap you want between parts. Its figures come from the exact solids, not from the view's
picture of them.

## Steps

1. Put the parts in a **List** (as [Put a lid on a box](/swarf/how-to/put-a-lid-on-a-box/) does), so the model's
   result is the parts side by side; or in an [Assembly](/swarf/how-to/put-parts-together/), whose parts are named as you
   named them there; or have a part of several solids.
2. Choose **Check fit: do the parts overlap or touch?** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/),
   **Cmd+K** on a Mac; "interference" or "clearance" finds it too), or right-click empty space in the view. It runs while
   you go on working, with **Cancel** beside it.
3. Read the panel under the view. Each pair is listed with its figures and drawn over the model: an overlap's edges, the
   faces in contact, or a dimension line between the nearest points. Click a pair to frame it in the view.
4. Change the model, and the pairs say **out of date** and leave it: choose **Check fit again** (the magnifier) for the
   model as it is now.

To check only some parts, pick a face on each first (click one, **Shift+click** the next): Check fit then looks only at
the pairs among them. Picked on one part, it looks at that part against every other.

For a lid put on a box the answer is "1 pair touches; nothing overlaps": the lid's 480 mm² bottom rests on the box's top.

## What it says

- **Overlap:** the volume the two share, and the box it lies in. As separate parts they can't both be where they are.
  One wholly inside another is said so.
  The least that counts is a millionth of a cubic millimetre
  ([more on that](/swarf/how-to/put-parts-together/#parts-that-overlap)).
- **Touching:** they meet with nothing shared, face to face (with the area in contact) or along an edge or at a point.
  Printed together, touching parts fuse there. That is right for a lid sitting on a box you will print apart, and wrong
  for two parts you mean to print side by side.
- **Closer than the least gap:** a gap smaller than the gap you want between separate parts, with its figure.
- **A thread's fit, a trap's fit:** a bolt in a tapped hole of its size, or a nut in its trap, is said as its own fit,
  from the allowance it was made with, not judged against the least gap. An M5 bolt in an M5 hole, each with Swarf's 0.2
  mm allowance, is 0.1 mm off on its flanks: "the fit their allowances leave". Only the thread is its own fit: the rest
  of the bolt (its head over the plate, say) is measured against the least gap like any part. A bolt of another size
  (an M6 in an M8 × 1 hole) is measured as any pair, and a nut must be the trap's own nut, sitting in its pocket.
- **Clear:** pairs whose boxes are farther apart than the least gap are counted as clear without being measured.

## The least gap

The least gap you want between parts printed together is a preference of your own, kept on this machine beside your
printer's figures: 0.2 mm to start. Change it in the panel (**Least gap between parts**), and the check runs again with
it. A tighter printer may want 0.1 mm; a looser one 0.3 mm or more.

The panel also has **How sure?**, which says [how sure Kerf is](/swarf/start/the-window/#how-sure-is-a-figure) of the solids it measured.

## From the command line and an assistant

`swarf fit-check FILE` says the same pairs with the same figures, and takes `bodies=lid,box` to check only some, and
`gap=0.3mm` for one check. An assistant has the same as its `fit_check` tool. None of them changes the file.

## If it goes wrong

- **"One body, so nothing to check between":** the model's result is one solid. Joined parts are one solid: check the
  List before the Join.
- **"… couldn't be checked: Kerf couldn't measure the distance …" or "… couldn't intersect them …":** the geometry
  kernel failed on that pair. It is never taken as clear: check that pair by eye, or change one part a little and check
  again.
- **"… meet, and their M5 threads go together, but couldn't be checked further":** a bolt that meets its tapped hole
  (out of step with the thread, or too large) is a case the geometry kernel can't yet intersect reliably. Check that the
  bolt and the hole are on one axis and the bolt hasn't been moved along it by other than whole pitches.
- **"… weren't checked: the check stops after 100 exact intersections …":** a large model has more pairs that meet
  than the check will measure in one go. Pick faces on the parts that matter and check again.
- **An imported mesh (STL, 3MF or glTF)** is checked on its triangles, and said so. A solid's curved faces are only
  followed to 0.01 mm there, or less closely for a few that are harder to follow, which the message says; so a volume shared with one is "about" so much, and one that comes nearer to the mesh than that is said as
  not checked. **Mesh to solid** makes the mesh a solid, for exact figures. A mesh with holes in it has no inside, so
  whether another part lies within it is said as not checked too. A mesh in a List beside solids isn't checked yet (nor shown
  among them), and that is said: check the mesh's own node, or make it a solid in the List.

Check fit never runs on its own, and an export never waits on it. An
[Assembly](/swarf/how-to/put-parts-together/#parts-that-overlap) does check its own parts as you work, for overlaps alone, and
gives the same answer. Check fit lists a pair that is **Meant to overlap** as well: it says what is there.
