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

A thread is cut once, into a sleeve that every hole of the same kind shares, and each hole is then quick: eight M6 holes
in a plate take about a second and a half to make again when you change the plate, and nothing when you change a step
after them. A new size takes a few seconds the first time. Meshing many threads for the view or an export takes a few
seconds too. To work fastest on the rest of the part, **Suppress** the holes (in the palette, or the inspector's
Suppressed), and switch them back on to see them.

Some holes take longer, about six times as long, as Swarf cuts their thread into the part instead: a hole near the
part's side or another feature, one into a sloped or curved face, one whose far end isn't flat, and holes closer
together than the thread's diameter and a pitch.

- **Thread depth:** the thread's whole form reaches the depth you give, and runs out over the next pitch and a half,
  so the hole must be that much deeper. A thread the whole of a blind hole stops a pitch and a half above the floor, as a
  tap does.
- **One thread on one line:** every thread of the same pitch on the same axis is in step, so two parts tapped where
  they stack take one bolt. Move one part along the axis afterwards and they may not be.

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

Set a Hole's Kind to **Heat-set insert** and Insert to **M3**. Swarf's insert table is **CNC Kitchen's standard
inserts**, M2 to M10 and the inch sizes #4-40 to 3/8-16 (the tables below), with the figures from CNC Kitchen's own
datasheet, *Heat-Set Insert Dimensions & Design Guidelines*. An inch insert is named as its thread is (**1/4-20**,
**#6-32**), and its figures are in millimetres, as the datasheet gives them. The pocket is the datasheet's hole (4.0 mm
for M3), straight, with no chamfer. For a blind pocket choose **To a depth** and give at least the table's depth, the insert's length and a
millimetre for the plastic it pushes down (6.7 mm for M3); a through pocket needs only the insert's length. Swarf warns
where the pocket is shallower than that, or where the wall round it is thinner than the datasheet's least (1.6 mm for
M3), as the wall may split as you press the insert in.

The figures, and where they come from, are under the Insert, and you change them as you can a screw's:

- **A short insert** (CNC Kitchen's M3 × 3, M4 × 4, M5 × 5.8, #4-40 × 3.6, #6-32 × 3.8, #8-32 × 4.7 or 1/4-20 × 6.4)
  takes the same hole and wall: set the row's depth to its length and a millimetre (4.0 mm for M3 × 3).
- **Another brand's inserts** want their own datasheet's figures: change the row's hole, depth and wall to them, and
  **Keep as my own row** to have them in later documents too.
- **A printer that prints holes small:** the datasheet's hole is the nominal size, and printed holes come out a few
  tenths of a millimetre small (about 0.25 mm, CNC Kitchen's measurement on one printer). For smaller inserts CNC
  Kitchen adds 0.2 to 0.3 mm to the hole in CAD. If an insert won't sit in its hole to start,
  open the row's hole a little.

| Insert    | Hole   | Depth (blind) | Least wall |
|-----------|--------|---------------|------------|
| M2 × 3    | 3.2 mm | 4.0 mm        | 1.3 mm     |
| M2.5 × 4  | 4.0 mm | 5.0 mm        | 1.6 mm     |
| M3 × 5.7  | 4.0 mm | 6.7 mm        | 1.6 mm     |
| M4 × 8.1  | 5.7 mm | 9.1 mm        | 2.1 mm     |
| M5 × 9.5  | 6.5 mm | 10.5 mm       | 2.6 mm     |
| M6 × 12.7 | 8.1 mm | 13.7 mm       | 3.3 mm     |
| M8 × 12.7 | 9.7 mm | 13.7 mm       | 4.5 mm     |
| M10 × 12.7 | 12.0 mm | 13.7 mm      | 6.0 mm     |

| Inch insert     | Hole    | Depth (blind) | Least wall |
|-----------------|---------|---------------|------------|
| #4-40 × 5.7 mm  | 4.0 mm  | 6.7 mm        | 1.6 mm     |
| #6-32 × 7.1 mm  | 4.8 mm  | 8.1 mm        | 1.8 mm     |
| #8-32 × 8.2 mm  | 5.7 mm  | 9.2 mm        | 2.1 mm     |
| #10-24 × 9.5 mm | 6.5 mm  | 10.5 mm       | 2.6 mm     |
| #10-32 × 9.5 mm | 6.5 mm  | 10.5 mm       | 2.6 mm     |
| 1/4-20 × 12.7 mm | 8.1 mm | 13.7 mm       | 3.3 mm     |
| 5/16-18 × 12.7 mm | 9.7 mm | 13.7 mm      | 4.5 mm     |
| 3/8-16 × 12.7 mm | 12.0 mm | 13.7 mm      | 6.0 mm     |

A document keeps the rows it was saved with, so one made before Swarf took CNC Kitchen's figures (24 November 2026)
makes the same pockets and warns at the same wall as before; its rows' sources say where its figures came from. To use
CNC Kitchen's figures in it, change the row's figures to those in the table above.

## A mirror turns a thread's hand

A right-hand thread mirrored is a left-hand one, which takes no ordinary screw. **Mirror** says so whenever what it
mirrors has threads in it, however they were made, naming each; a plain part mirrored onto a threaded one says nothing.
Mirror the part first, then cut the threads in the whole part.
