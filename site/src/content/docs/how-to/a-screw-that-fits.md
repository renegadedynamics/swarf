---
title: A screw that fits
description: Cut a real thread that a metal screw turns into, print a bolt that a nut runs onto, and make pockets for brass heat-set inserts, each sized so the printed part works.
sidebar:
  order: 10
---

Swarf's threads are real geometry, not a picture of one, and they are cut a little larger than the standard (in a hole)
or a little smaller (on a bolt), so that what comes off the printer fits a real screw or nut. You'll tap an M5 hole in a
plate, print an M8 bolt, and make a pocket for an M3 insert.

## A threaded hole

1. Make the plate and the points for the holes as in [Make holes for screws](/swarf/how-to/make-holes-for-screws/),
   and add a **Hole** at them.
2. Set Kind to **Threaded** and Thread to **M5**. That's all: an M5 screw turns into the print by hand.

The thread is the standard ISO metric form (ISO 68-1), its three diameters each made larger by the **Allowance**, 0.2 mm
to start. FDM printers print holes a little small, and makers who print threads for metal screws use 0.2 to 0.4 mm. If
your printer prints holes tight, try 0.3; 0 gives the standard's own size, for a resin print or a part you'll machine.

- **Thread:** metric coarse and fine pitches (M2 to M12, M5x0.5, M10x1.25…) and the unified UNC and UNF sizes
  (#4-40 to 3/8-24), from the document's own **thread table**, which a size is copied into as a screw size is. Choose
  **Custom** to type a major diameter and a pitch.
- **Extent:** **Through**, or **To a depth**, the hole's Depth.
- **Thread extent:** the **Whole hole**, or **To a depth**: the thread stops at its Thread depth and the hole goes on
  plain, at the thread's minor diameter. A thread has at least three turns.
- **More options:** **Hand** (right, as nearly every screw is, or left) and the **Lead-in chamfer** at the mouth, on to
  start, so the screw finds the thread.

Swarf checks every thread it cuts: the tool's volume against the formula for it, and the thread's major, pitch and minor
diameters measured on the result, to a hundredth of a millimetre. A thread that came out the wrong shape is an error,
never shown as right. It warns where the part leaves less than a millimetre round the thread, where the allowance takes
away more than half the thread, and where a thread's tool cuts something above the face it starts on.

A thread takes a second or two to cut. Swarf keeps the result, so it is cut again only when something it depends on
changes. While you work on the rest of the part, **Suppress** the holes (in the palette, or the inspector's
Suppressed), and switch them back on to see them.

## A bolt

1. Add a **Cylinder** 13 mm across and 5 mm high for the head, and another 8 mm across and 16 mm high for the shank;
   **Move** the shank up 5 mm and **Join** the two.
2. With the joined node selected, click the shank's round side in the view, then add **Thread**. Its Face is that side.
3. Set Thread to **M8**.

The thread starts at the shank's free end, with a 45° chamfer so a nut starts straight, and runs the whole face or a
Length you give. Its allowance is taken off: the bolt is printed 0.2 mm smaller than the standard, so a metal nut runs
on. Make the cylinder the thread's own size (8 mm for M8): a little wider is cut down to it; narrower, and the crests are
flat, which Swarf says. A face that isn't a whole round cylinder, or is far from the thread's size, is refused, saying
why. For a thread inside a hole, use a Hole of Kind Threaded instead.

## A pocket for a heat-set insert

Set a Hole's Kind to **Heat-set insert** and Insert to **M3**. The pocket is the diameter the insert makers give (4.0 mm
for a standard M3 × 5.7 insert), straight, with no chamfer. For a blind pocket choose **To a depth** and give at least
the table's depth, the insert's length and a millimetre for the plastic it pushes down (6.7 mm for M3). Swarf warns where
the pocket is shallower than that, or where the wall round it is thinner than the table's least (2 mm for M3), as the
wall may split as you press the insert in. Hole sizes vary a little between makers of inserts; the table's figures,
and where they come from, are under the Insert, and you can change them for your own inserts as you can a screw's.

## A mirror turns a thread's hand

A right-hand thread mirrored is a left-hand one, which takes no ordinary screw. **Mirror** says so when what it mirrors
has threads in it: mirror the part first, then cut the threads in the whole part.
