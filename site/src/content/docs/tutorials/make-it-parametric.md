---
title: "4. Make it parametric"
description: Put the sizes you choose in an inputs object, work out the rest from them, and change the part in one place.
sidebar:
  order: 4
---

A part is easier to change when the sizes you choose are together, at the top, by name, and every row uses them. You'll
make a spacer that way: a plate with rounded corners and a hole, its sizes in an object named `inputs`. About fifteen
minutes; the finished sheet is the palette's **Example: a parametric spacer**.

## The inputs

An **object** is a row that holds other rows, its **properties**, used elsewhere by name with a dot:
`inputs.length`.

1. Start a new sheet and add an **Object** from the palette. Name it `inputs`.
2. Click the **+** beside its **properties** to add a row inside it: a **Number**, **Value** `60`, named `length`.
3. Add four more the same way: `width` `30`, `thickness` `5`, `corner` `4`, and `hole` `8` (the hole's diameter).

## Values worked out

Some sizes follow from others. Keep those in a second object, so it's clear which you set and which are worked out.

4. Add another **Object** after `inputs`, named `derived`.
5. Inside it, add a **Calculate**: **A** the row `inputs.hole` (choose it in the list), **Operator** `÷`, **B** `2`.
   Name it `hole_radius`. It's 4 mm: a length divided by a plain number is a length.

## The part

6. Select `derived` and add a **Box**. For **Length**, **Width** and **Height**, choose `inputs.length`,
   `inputs.width` and `inputs.thickness` in each one's list. Name it `plate`.
7. Pick one upright edge, **Select similar**, **Fillet**, as in [the bracket](/swarf/tutorials/a-bracket/), and set
   its **Radius** to `inputs.corner`.
8. Add a **Cylinder**, **Radius** `derived.hole_radius`, **Height** `20`, named `bore`.
9. Add a **Cut**: **Shape** the fillet (row 4), **Tool** the bore. Name it `spacer`.

![The spacer: the inputs and derived objects at the top of the sheet, each row using them by name, and the part in the view.](../../../assets/generated/screens/spacer.png)

The spacer is **8,680 mm³**. Worked by hand: 60 × 30 × 5 is 9,000; each rounded corner takes 16 − 4π mm² off the
plan, four of them 5 mm deep; the hole takes 16π × 5. The π's cancel, leaving 9,000 − 320.

## Change it in one place

10. Select `length` inside `inputs`, and set it to `100`.

![The same sheet with the length 100: the plate longer, the corners and the hole as they were.](../../../assets/generated/screens/spacer-longer.png)

Every row that uses it follows: **14,680 mm³**, 100 × 30 × 5 − 320. Try the hole, or the corners.

## Why objects

- **One place for what you choose.** Anyone opening the sheet sees the sizes first, by name.
- **Names don't clash.** A name inside an object belongs to it: an enclosure's `base` and `lid` objects can each have
  a row called `body`, used from outside as `base.body` and `lid.body`.
- **Claude keeps sheets this way too,** when it designs for you: [working well with Claude](/swarf/claude/working-well-with-claude/).

[Names and objects](/swarf/concepts/names-and-objects/) says more.

**Next:** [patterns and programs](/swarf/tutorials/patterns-and-programs/), where a loop makes the holes.
