---
title: Make holes for screws
description: Put plain, counterbored or countersunk holes for metric or imperial screws on a face, one with Hole here or several at a sketch's points, through a plate or to a depth, sized from the document's own screw table; threaded holes, pockets for heat-set inserts and nut traps that hold a hex nut captive.
sidebar:
  order: 9
---

You'll drill four holes for M5 socket head cap screws into a 60 × 30 × 8 mm plate, counterbored so the heads sit below
the top. The holes go at the points of a sketch drawn on the plate's top face.

## One hole: Hole here

For a single hole, click the face where it goes and choose **Hole here** beside it (or in the face's menu, or
**Shift+H**). Swarf adds a Sketch on the face holding one point and a Hole drilling the solid there, in one step, and
opens the Hole's Size. The button says where the hole goes before you click it: **at the face's centre** or **at the
round edge's centre** where you clicked near one (within a few pixels on screen), and the hole is then held there, so it
follows the face or the edge when the model changes; anywhere else, **where you clicked**, fixed there on the face. Then
choose its Kind and Size as below.

## Steps

1. Add a **Box** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac), 60 × 30 × 8 mm, and name it `plate`.
2. Click the plate's top face in the view, and choose **Sketch here** beside it (**Shift+S**). Swarf adds a Sketch node
   on that face, and sketch mode opens on it, looking straight at the face.
3. Put four points down with the **Point** tool (P), at (-20, -7), (20, -7), (-20, 7) and (20, 7). Hold each one with a
   dimension or **Fix** until the inspector says "Fully constrained". On the face, the sketch's origin is the model's
   origin dropped onto it, the middle of the face for a box centred there, so these points are 40 mm apart along the
   plate and 14 mm across it. Click **Finish**.
4. Add a **Hole** (**Shift+H**). Its **At** is the sketch, the node before it, and because the points sit on the
   plate's face, Swarf fills in its **Target** with `plate`.
5. Set Kind to **Counterbored** and Size to **M5**. Extent stays **Through**.

![A 60 × 30 × 8 mm plate with four counterbored holes for M5 screws, the Hole node selected.](../../../assets/generated/screens/plate-screw-holes.png)

## What you should see

Four 5.5 mm holes right through the plate, each with a 10 mm counterbore 5.4 mm deep: room for an M5 socket head cap
screw's head (8.5 mm across, 5 mm high).

- **Kind:** Plain is the clearance hole alone. Counterbored is for socket head cap screws (ISO 4762). Countersunk is a
  90° countersink for countersunk socket head screws (ISO 10642), so the head sits flush. Nut trap is
  [below](#a-nut-trap); Threaded and Heat-set insert are in [A screw that fits](/swarf/how-to/a-screw-that-fits/).
- **Size:** a screw, M2 to M12 or #4-40 to 3/8-16. A new Hole starts at M3, or #8-32 in a document in inches. Its
  figures come from the **document's own screw table**: choosing a size copies Swarf's row for it into the document
  (or your own row, if you've kept one), with where each figure comes from: medium clearance holes of ISO 273, tapping
  drills of ISO 2306, the counterbores of DIN 974-1 and their depths, and the countersunk head's full diameter; for
  inch sizes, free-fit clearance and 75% thread tapping drills, socket head counterbores a 64th of an inch deeper than
  the head, and 82° socket flat heads. From then on the file keeps those figures, so it makes the same holes on any
  machine, whatever a later Swarf's table says. A size Swarf copied in and you never changed goes from the document
  again once nothing uses it. Choose **Custom** to type the diameter, the head diameter, the counterbore's depth and
  the countersink's angle yourself.
- **Fit:** **Clearance** is the hole the screw passes through; **Tapping** is the drill for a thread to be cut in the
  hole, for a screw that goes into the part.
- **Extent:** how far the hole goes, as an Extrude's Extent does. **Through** goes right through the solid, as an
  Extrude's Through does. **To a depth** stops at the Depth, measured from the surface, the counterbore or countersink
  included.

## A threaded hole, or a pocket for an insert

The same Hole cuts a thread a screw turns into, or a pocket for a brass heat-set insert: set Kind to **Threaded** and
Thread to **M5**, or Kind to **Heat-set insert** and Insert to **M3**. The thread is real geometry, cut a little larger
than the standard (its **Allowance**, 0.2 mm to start) so a printed hole takes a metal screw; the pocket is sized from
the document's insert table. [A screw that fits](/swarf/how-to/a-screw-that-fits/) has both in full, and a printed bolt.

## Your own figures

With a Hole selected, its size's row shows under the Size: every figure, as this document holds it, and where they come
from. Change one and every hole of that size in the document follows: one place to open every M3 hole by a tenth of a
millimetre for a printer that prints tight. It's an ordinary edit, which Undo takes back, and the row then says it was
edited and what it was ("edited; was ISO 273 medium clearance; …"), so it never claims a standard for a figure that
isn't the standard's. A figure that looks like a slip, such as a clearance hole wider than the counterbore (34 typed
for 3.4), is said under the row and by the hole.

**Keep as my own row** offers your figures, in place of Swarf's, to the holes of that size in later documents too,
and to Claude's tools and the command line on this computer. **Forget my own row** takes that back: later documents
are offered Swarf's again, and documents that hold your row already keep it. An edited row stays in the document
when no hole uses it; with no node selected, the document's table under **This document** offers to remove it.

Holes copied from one document and pasted into another bring their rows with them. If the document you paste into has
the size already with other figures, its own stand, since a size means one thing in a document, and the message after
the paste names each figure that differs, with a button to keep the copied figures for the pasted holes (as Custom
sizes).

## A size a parameter chooses

Add a **Choice** (a value node, like a Number) and give it the options it offers, `M3, M4`. Make it a parameter of the
graph, then choose it in the Hole's Size list ("From screw"). Changing the parameter changes every hole that takes it,
and the exported C# takes it as an argument. A Choice works the same for the Kind: "plain or countersunk". A Choice
can only drive a list that has every one of its options. A size given to a function's call, or by a Choice to one,
reaches the Hole inside the function just the same, and its row is copied in. Options are written as they are spelled:
typing `m3, m4` gives M3 and M4. An option, like a size's name, can't hold a comma or " of ".

## A nut trap

A nut trap holds a hex nut captive in a printed part, with the bolt's hole through it: the bolt goes in from one side
and turns into a nut you can't see from the other. Pick the face, add a Hole (or **Hole here** on the face), and set
Kind to **Nut trap** and Nut to **M3**. That's all: an M3 nut presses into a hexagonal pocket in the face, and the
3.4 mm hole for the bolt goes on through the part.

- **Nut:** M2 to M12, from the document's **nut table**: the nut's width across its flats and its thickness, from ISO
  4032 for a regular nut and ISO 4035 for a thin one, and the bolt's clearance hole, ISO 273 medium as in the screw
  table. The nut's row holds its own clearance hole, so a trap is one row: to open a trap's hole for your printer, edit
  the nut's row (opening the screw table's M3 doesn't change it). Where the two differ, the nut's row and each trap of
  that size say so, with both figures.
- **Nut kind:** **Regular (ISO 4032)**, or **Thin (ISO 4035)**, which takes a shallower pocket. Older DIN 934 nuts are
  the same across their flats but for M10 and M12, which are 17 and 19 mm, so they won't fit those pockets (16 and 18
  mm): edit the row's Across flats, or keep a row of your own, for those.
- **Allowance:** how much larger than the nut the pocket is, across its flats and in depth, so the nut goes in: 0.2 mm
  to start, the same idea and figure as a thread's. Make it 0.3 or 0.4 if your printer prints holes tight, or less if
  you want the nut to press in hard.
- **Nut goes in:** **From the face** the hole starts on; **From the far side**, where the hole first comes out of the
  part (the hole must go **Through**); or **From the side**, by a slot as wide as the pocket that runs out of the part's
  side, so the nut slides in sideways: its **Slot direction** (an angle about the hole), its **Slot length** from the
  hole's centre, and the **Depth to nut**, how far below the face the pocket starts.
- **Pocket depth** (under More options): the nut's thickness and the allowance, so the nut sits just below the surface,
  or a depth of your own.
- **Turn** (under More options): at 0, two of the pocket's flats lie along the model's X (its Y, for a hole along X);
  a turn is anticlockwise looking into the hole. From the side, the flats lie along the slot, so the nut slides in.
- **Bridging:** see below.

A nut trap has no thread of its own: the nut carries it. A Mirror of a part with nut traps says nothing, as a hexagon
mirrored is the same hexagon.

### Printing it upright

Printed with the hole upright and the pocket's open side down (a trap from the face, printed with that face on the bed),
the pocket's end is a flat ceiling over the hexagon with the round hole going on up through it. The slicer bridges it,
but the hole cuts the lines laid across it, and the pieces either side are held at one end only, so they droop into the
hole. **Bridging** offers the two usual ways round it, off to start:

- **Sacrificial layer:** one layer closes the pocket's end, a short bridge across the hexagon; drill or push it through
  after printing. The hole is shut in the model too.
- **Stepped layers:** one layer with a slot as wide as the hole across the hexagon, then one with a square as wide as the
  hole, then the round hole: every line is a bridge held at both ends, and there is nothing to drill.

Each layer is the **Layer height** thick (0.2 mm to start: use your printer's). The layers go at the pocket's end
towards the face the hole starts on, or, for a pocket that opens on that face, at its other end: a trap from the face
prints with that face on the bed, one from the far side or a side with the hole's face uppermost.

Run **Print checks: will it print?** to see what is true of yours. With no bridging, they say the ceiling is a bridge
with a hole through it, how long the pieces beside the hole are (about 2.5 mm for an M3), and to choose Stepped layers
for the trap's Bridging. A trap from the side printed with the hole's face down is told to print it the other way up and
choose Stepped layers, as Bridging lays its layers at the pocket's end towards the hole's face. With a sacrificial layer,
they say the bridge across the hexagon, and that the layer, a flat skin, prints as one layer of the trap's Layer height;
where that is thinner than your printer's layer height, a slicer may leave it out, and they say to make the two the
same. Printed the other way up, the layer bridges the bolt hole instead. Where the trap's bridging is at the other end
of the pocket from the one printed as a ceiling, they say so: print it the other way up.

With stepped layers every line is held at both ends, but its length is the nut's: the longest bridge each size's layers
make (measured by the print checks, the trap from the face, 0.2 mm allowance):

| Nut | M2 | M2.5 | M3 | M4 | M5 | M6 | M8 | M10 | M12 |
|---|---|---|---|---|---|---|---|---|---|
| Longest bridge | 3.9 mm | 3 mm | 5.1 mm | 6.2 mm | 6.4 mm | 8.4 mm | 10.2 mm | 12.6 mm | 13.6 mm |

Up to M6 they are well within a 10 mm bridge. From M8 they are longer, and the print checks say so of the trap's stepped
layers: print them where your printer bridges that far, support the pocket, or print it open side up.

### If a nut trap goes wrong

- **"The M3 nut's pocket, 2.6 mm deep, goes right through the part":** the part is too thin there to hold the nut. Make
  it as thick as the message says, choose Thin for Nut kind, or a smaller Nut.
- **"… leaves less than 1 mm of part beside it along the hole":** the floor (or, from the side, the part over or under
  the pocket) is thin, and may break when the bolt is tightened.
- **"… breaks out of the part's side"** or **"… has less than 1 mm of part round it":** the pocket is too near an
  edge, or another pocket. Move the hole as the message says; or choose From the side, which opens the pocket to a side
  on purpose.
- **"The pockets of holes 1 and 2 run into one another"** or **"The slot of hole 1 runs into the pocket of hole 2":** two
  nuts can't both go in and be held. Move them apart, or turn the slots so none runs through another's pocket.
- **"The slot of hole 1 ends inside the part":** the nut can't be slid in. Make the Slot length what the message says,
  or turn the slot towards a nearer side. **"… comes out of the part and then runs into it again":** the slot is long
  enough to cut into what lies beyond a gap.
- **"… comes out … into a closed hollow inside the part"**, **"… a hollow inside the part, open to the outside only by
  openings at most 1 mm across"** or **"The slot … runs into …":** the nut can't get in: the hollow is closed, or its
  openings (a vent, a slit) are smaller than the nut, which must pass one as long as it is across its corners and as
  wide as it is thick. Choose another way for Nut goes in, lengthen the slot to the part's side, or open the hollow to
  the outside wider than the nut. **"… whose way out Swarf can't measure simply":** an opening that may take the nut
  isn't a plain rectangle or circle; check it in the view.
- **"The hole is … mm deep, and ends in the M3 nut's pocket"** (or **ends before** it): a hole to a depth must go on
  past the pocket, or the bolt has nowhere to go. A nut from the far side needs the hole to go Through.
- **"M3's clearance hole is 3.4 mm in the nut table and 3.6 mm in the screw table":** the trap's bolt hole and a plain M3
  hole differ. Make them the same, as the message says, if they should be.

## Where the holes go

Each hole goes into the face its point lies on, square to it. So points drawn on XY, where a plate extruded from a
sketch starts, drill up into the plate from underneath, with no placing needed. You can also keep the hole points in
the plate's own outline sketch: points that aren't construction are kept beside its faces, and extruding uses the faces
alone. At also takes a point, `(0 mm, 0 mm, 8 mm)`, or a list of points, from a loop or a List node.

## If it goes wrong

- **"… also cuts away … mm³ behind the face it starts on":** the version of Kerf this Swarf is built on cuts a hole as
  far behind where it starts as in front: a through hole drilled into the inside of one arm of a U channel goes through
  the other arm too, and a hole to a depth also cuts that depth into anything standing above its face, such as the
  roof of a slot. The result shows what was cut, and the warning says so. Drill from the other side, or make that hole
  with a Cylinder and a Cut. The next version of Kerf cuts one way only, and Swarf will then cut as you'd expect, with
  no change to your file. A cross-hole beside a shoulder or a flange is the common case: the hole's mouth reaches the
  shoulder, and the shoulder is notched.
- **"Size is M5, which isn't a row of this document's screw table":** the file names a size it has no figures for.
  Select the Hole and click **Add M5 from Swarf's table**, under the error or under the Size. (Choosing the size again
  doesn't add it.) In Claude, ask for the M5 row to be added: the `table` tool, given the size alone, adds it.
- **"M3's counterbore, … isn't wider than its clearance hole …":** a figure in the document's row looks like a slip.
  Select a hole of that size and check the row's figures under the Size.
- **"Point 1, at (…), isn't on the target's surface":** the sketch isn't on the face you meant. As the Hole's message
  says: select the target, click that face in the view and choose **Selector node**; then select the sketch and choose
  the new Faces node in its **Plane** list. (A selected sketch shows only itself, so the face is picked with the plate
  selected.) If the sketch comes before the plate, do this first: select it and use **Move the node down** (Alt+Down)
  until it is after the plate, as a node can only use what is above it. Or start again with **Sketch here** on the face,
  or check the plane's distance if it is on XY.
- **"… is on an edge between faces":** the point is exactly on the face's edge, so which way to drill isn't clear.
  Move it onto the face.
- **"The sketch has no points to put holes at":** the At input is a sketch without points (a rectangle, say, or a
  sketch whose points are all construction).
- **"The Depth must be more than the Counterbore depth"** (with a screw size, "… more than M5's Counterbore depth") or **"The Depth must be at least …, the depth of the
  countersink's cone":** a blind hole too shallow for its head. Make the Depth more, or choose Through for Extent.
- **"The Head diameter must be more than the Diameter":** with Custom, the counterbore's or countersink's diameter must
  be more than the hole's. With a screw size, the message names its row's figures ("M3's Counterbore must be more than
  its Clearance hole"): mend them under the Size, or choose another size.
- **"The sketch has no faces, only points":** a sketch of points was given to Extrude or another feature that
  needs faces. Points are for holes; draw the outline in a sketch of its own, or in the same sketch beside the points.
- **"… has points (where holes go), which Join can't take":** Join, Cut and Intersect of sketches and Round corners work on faces
  alone. Make the points construction (`point p (10, 5) construction`), or keep them in a sketch of their own.
- **"The counterbore is … mm deep, and reaches the far side of the target":** the part is thinner than the head's
  seat, so the hole would be a plain hole as wide as the head. Make the part as thick as the message says, choose a
  smaller Size, or choose Plain for Kind. (A countersink says the same where its cone reaches the far side.)
- **"… leave less than 1 mm of the target under the screw's head":** the shoulder the head sits on is thin, and may
  break when the screw is tightened. Make the part thicker, as the message says, or choose a smaller Size.
- **"The counterbore of hole 1 reaches past the side of the target":** at the counterbore's depth the part ends
  before the head does, near an edge or over a pocket, so the head would overhang it. Move the point away from where
  the part ends, until the head's rim is over the part, or choose a smaller Size. (A face that curves or slopes away,
  on a round part or past a fillet or a chamfer, isn't a side: what counts is whether there is material under the
  head's seat.)

For a row or a ring of identical holes without a sketch, see [a row or a ring of holes](/swarf/how-to/a-row-or-a-ring-of-holes/).
