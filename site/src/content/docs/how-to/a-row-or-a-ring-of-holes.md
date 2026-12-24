---
title: A row or a ring of holes
description: Cut a line of holes along a plate, or a bolt circle round a disc, with a pattern of one hole.
sidebar:
  order: 10
---

A pattern copies a solid in a line or round a circle. To make holes, pattern the hole's solid and cut the copies from
the plate in the same node.

## A row of holes

1. Add a **Box** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac), 80 × 20 × 4 mm, and name it `plate`.
2. Add a **Cylinder** for the hole: Diameter 4 mm, Height 10 mm, and set its Align to **Centre**. Taller than the
   plate and centred on the origin, it goes right through: the plate stands on the XY plane.
3. Add a **Move** with By (−30, 0, 0) to put the first hole where it belongs.
4. Add **Pattern in a line**. Set Count to 4 and Spacing to 20 mm, the distance from one copy to the next. The count
   includes the first hole, and the copies run along X, the Direction, unless you choose another.
5. A new pattern node joins the copies to the solid it copies, so its Target starts as the hole. For holes, set Result
   to **Cut** and change Target to `plate`: both, or nothing is left.

You should see the plate with four 4 mm holes at X −30, −10, 10 and 30. For a grid, add a second **Pattern in a line**
of the first pattern, with its Direction Y, before cutting: set the first's Result to **New solid**, so its copies are
the row of hole solids it makes (on Join, joined to the first hole, copies that don't touch would be said as separate
solids), and cut with the second.

The Direction can be any axis: pick a straight edge of the plate, a sketch's line, or a face (its normal, so the row
runs out from the face), and choose **Use for Pattern in a line's Direction**. An edge or a line you pick points up, or along +X
for a level one, or else +Y, whichever way it was drawn, and [keeps that way](/swarf/concepts/planes-and-axes/#which-way-an-axis-points). The
view draws the direction with an arrow while the pattern is selected. **Turn it round** or a negative Spacing runs the other way. Under **More
options**, **Spacing is** can be **First to last**: the Spacing is then the whole row's length, from the first hole to
the last, as in a sketch's pattern.

![An 80 × 20 × 4 mm plate with four 4 mm holes 20 mm apart along X.](../../../assets/generated/screens/plate-row-of-holes.png)

## A ring of holes

1. Add a **Cylinder** for the disc, Diameter 60 mm and Height 4 mm, and name it `disc`.
2. Add a **Cylinder** for the hole, Diameter 5 mm, Height 10 mm and Align **Centre**, and a **Move** with By
   (20, 0, 0): the bolt circle's radius.
3. Add **Pattern round a circle**. Count is 6 and Angle 360° by default, so the six copies are spaced evenly round the
   Z axis through the origin. For a ring round a boss or a bore that isn't on Z, pick its round face in the view and
   choose **Use for Pattern round a circle's Axis**: the copies turn about its axis, and follow it if the bore moves.
   A straight edge, a flat face (about its normal through its centre) or an axis node will do too. The ring goes round the way
   the axis pointed when you picked it, and [keeps that way](/swarf/concepts/planes-and-axes/#which-way-an-axis-points); **Turn it round** changes it.
4. Set Result to **Cut** and Target to `disc`.

You should see six 5 mm holes on a 40 mm circle. With an angle less than 360°, the first copy and the last are that
angle apart: 4 copies over 90° are at 0°, 30°, 60° and 90°.

![A 60 mm disc 4 mm thick with six 5 mm holes evenly round a 40 mm circle.](../../../assets/generated/screens/disc-ring-of-holes.png)

## If it goes wrong

- **"Cutting the pattern from the target leaves nothing":** Result is Cut but Target is still the hole, so the holes
  are cut from themselves. Set Target to the plate.
- **"The pattern doesn't touch the target: nothing was cut":** the holes are off the plate, or the target is the
  wrong solid. Check Target and the Move.
- **"1 of the pattern's 5 cuts nothing … clear of the target":** the copies past the plate's edge cut nothing, and
  the warning names them. Check the Spacing and Count against the plate's size.
- **"Every one of the pattern's 4 stops inside the target, cutting a blind hole up from its underside":** the holes'
  solid is shorter than the plate is thick (a plate made thicker, say), so the copies make pockets from below. Make
  the Cylinder taller than the plate. If pockets in the underside are what you want, set the pattern's Result to **New
  solid** and add a **Cut** after it, which says nothing of it.
- **"Count must be a whole number; it is 2.5"** or **"Count must be at least 1":** set a whole number, 2 to 1,000:
  how many there are, the first included.
- **"A count of 1 makes no copies":** the pattern is the solid alone. That's right if a number you drive it with
  means it; otherwise set Count to 2 or more.
- **"The pattern's copies overlap each other: numbers 1 and 2, 2 and 3, 3 and 4 by 5 mm along the Direction":** the
  copies are closer than the solid is long, so they run into each other and are joined into one solid where they meet
  (cut, they make one slot). What to try says the least Spacing that stands them apart, 10 mm for 10 mm cubes; round a
  circle, a turn between copies that stands them apart and how many fit round, the Angles that fit part of the way
  round, or move the solid further from the axis. Copies that
  only touch say nothing. If overlapping is what you want (a star from one box, a row of rings that link), click
  **They're meant to overlap** under the warning: it switches on **Meant to overlap**, under More options, and nothing
  more is said of it.
- **"Every copy lands on the solid itself":** a round solid turned about its own axis, or a Spacing of 0, puts
  every copy where the solid is. Move the solid off the axis first (step 2), or choose another Axis or Spacing.

See [Pattern in a line](/swarf/reference/operations/patterns/op-pattern-line/) and
[Pattern round a circle](/swarf/reference/operations/patterns/op-pattern-circle/) in the reference, and
[Copies along a path](/swarf/how-to/copies-along-a-path/) for holes or pegs along a curve.
