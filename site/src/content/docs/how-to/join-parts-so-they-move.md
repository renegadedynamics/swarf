---
title: Join parts so that they move
description: Hinge a lid to its box, slide a drawer in its case, or fix one part to another, by a hole or a face picked on each, and see what is still free to move.
sidebar:
  order: 16
---

A **Joint** holds one part of an [assembly](/swarf/how-to/put-parts-together/) to another and leaves it free to move only as a
joint of its kind does: a hinge turns, a slide slides. Change the box, and the lid goes with it.

## Steps

1. Put the parts in an Assembly, and select it, so that all of them show.
2. **Shift+click** a face or an edge on the part that is to move: the inside of its hinge's hole, or the face it sits on. For a drawer, pick an edge that runs the way it slides, on the drawer and on its case; or its back and the inside of the case's back, which face each other. Not a side: it would slide the way that side points.
3. **Shift+click** the one it meets on the other part.
4. In the panel, choose **Hinge**, **Slide**, **Fix** or another. Two round things offer a hinge first; anything else, fixing.

The part you picked first moves so that the two meet: two faces face each other, two axes run the same way. If it is the part that
stays still, or something holds it already, the other one moves, and Swarf says so. What that one is joined to comes with it.

**One joint is enough** to hold a part. A lid with two hinges on one line needs only one of them joined: the second would close a loop.

To keep the parts **where they are**, choose one that says so instead. Do that if you turned a part by its own Angle and want it kept that way: a joint otherwise turns it so that the two picks meet, and Swarf says by how much. The joint then says how far apart and how far
round they stand. If a hinge can't hold them there, it says by how much they are out.

## What each kind leaves free

| Kind | Moves by |
| --- | --- |
| **Rigid** | nothing: the two go together |
| **Revolute** | **Angle**: a hinge |
| **Slider** | **Along**: a drawer |
| **Cylindrical** | **Along** and **Angle**: a loose pin |
| **Planar** | **Across X**, **Across Y** and **Angle**: a thing on a table |
| **Ball** | **Turn X**, **Turn Y** and **Turn Z**: a ball in a socket |

- **A value left empty is free.** The part is drawn at 0, or at the limit nearest to it, or where **shown at** says. The assembly's
  row counts what is free, and its inspector names it: *hinge's Angle, shown at 0°*.
- **A value given puts the part there.** It can be an [expression](/swarf/tutorials/make-it-parametric/), so one number opens a lid.
- **Drag the handle** in the view, with the joint selected. It stops at a limit. A ring seen edge on can't be dragged: turn the view first.
- **The marks** in the view show the joint's axis, with a **+** the way that is positive, where its zero is, its value, and its least and most.
- **Limits**, under More options: the least and the most a value may be. A value typed past one is an error, never pulled back quietly.
- **Offset** and **Turn**, under More options too, hold the two apart by a gap or a washer, or part way round.

Angles are anticlockwise, seen from the tip of the arrow on the part it is held to.

## What you should see

- Each joint adds two **Joint frames**, the places it holds the parts by. They stay on their hole or face when the part changes, and
  warn if they may now be on another. The joint and the assembly repeat that warning.
- The part that moves has its **Placed by** set to **Joints**. Its own Offset and Angle are kept but not used, and its row says which joint
  puts it there. Set Placed by back to **Offset and turn** to place it by hand again, once the joint is deleted.

## Joining to a part inside another assembly

An assembly [inside another](/swarf/how-to/put-parts-together/#one-assembly-inside-another) is one rigid thing, but a joint can hold it by any shape in it. With the outer
assembly shown, Shift+click a face on the door and one on `left hinge.flap`, and choose the joint. The door hangs on that flap, and goes with it when you
open the hinge's own joint, inside.

- A joint never moves one part of an inner assembly against another. Two picks inside the same one are refused, with which assembly to join them in.
- Two of one hinge are two things here: `left hinge.leaf` can be joined to `right hinge.leaf`.

## See how it goes together

Select the assembly and slide **Explode**, under the view. Each part comes out along the joint that holds it, a lid along its hinge
and a drawer along its slide, and takes with it whatever is joined to it. Parts on one line keep their order.

- Only the view moves. The model, its files and its measurements stay as they are, and the line under the view says it is exploded.
- A part you placed by hand, with no joint, goes straight away from the grounded one.
- An assembly inside goes out whole. Select its part, and Explode takes that apart along its own joints.
- Select a joint and its parts are drawn together again, so that its marks and its handle are where the parts are.

## If it goes wrong

- **"… make a loop":** joints run out from the parts that are fixed, each placing one more part, so two ways to the same part can't both hold it.
  The message names the joints in the loop. Take one out. Linkages that close on themselves wait for a solver.
- **"Nothing holds …":** a part is set to be placed by joints, and no joint reaches it from a fixed part, or one on the way is suppressed. Join
  it, or set its Placed by to Offset and turn.
- **"… has nothing to place":** both its parts are fixed, and a joint has to have one part to move. Set one's Placed by to Joints.
- **"Its Angle is 120°, past the most it may be, 110°":** change the angle or the limit.

Swarf doesn't stop a part passing through another as it moves: run [**Check fit**](/swarf/how-to/check-that-parts-fit/) with the joint where
you want it.
