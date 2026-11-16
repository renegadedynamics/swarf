---
title: The sheet
description: A Swarf model is a sheet of rows, each an operation with its result, read top to bottom like a recipe.
sidebar:
  order: 1
---

A Swarf model is a **sheet**: a list of rows, in the order you made them. Each row is one step, such as a box, a
fillet or a cut, and beside it is what that step made. Think of a spreadsheet with only three columns that matter: a
name, an operation and its output.

| Name | Operation | Output |
| --- | --- | --- |
| `plate` | Box: 80 × 50 × 8 mm | solid, 32,000 mm³ |
| | Fillet: edges › parallel to Z, 6 mm | solid, 31,753 mm³ |
| `boss` | Cylinder: 13 mm, 14 mm | solid, 7,433 mm³ |

That is the start of the bracket you can open from the palette (**Example: a bracket**).

![The bracket example open, the sheet's three columns with names, operations and outputs, one row selected.](../../../assets/generated/screens/window.png)

## Each row is an operation with arguments

A row's **operation** says what it does, and its **arguments** say how: a box's length, width and height, a fillet's
edges and radius. Select a row and the inspector shows its arguments, each with a line saying what it means, and the
properties of its result below them. Change an argument and the row, and every row after it that depends on it, works
itself out again.

Every operation has a page in the [reference](/swarf/reference/operations/), and **F1** opens the selected row's.

## The row above

Most rows work on **the row above**. A fillet rounds the solid above it; a move moves it. That's why most models need
no wiring at all: they read like a recipe, each step taking what the last one made.

"The row above" means whatever row is above now. If you insert a row between two others, the lower one now takes the
new row. That's deliberate: it's how a recipe reads. When a row must keep its input whatever you insert, give that
input a name instead.

## Names and references

Any row can have a **name**, such as `plate` or `boss`. Another row can then use that row's result by name, rather than
the row above. In the inspector, each argument has a list of where its value can come from: a value typed in, the row
above, or any named row above it that gives the right kind of thing. In the bracket, a union joins `plate`'s rounded
version to the raised boss, two rows that aren't next to each other.

The sheet shows references by name, so renaming a row is safe: everything that uses it follows. If you refer to a row
that has no name, Swarf gives it one (`box1`), which you can change. When rows are written as text, by the
[command line](/swarf/reference/command-line/) or an assistant, a reference is written with an at sign: `@plate`.

A row can only use rows **above** it. That keeps the sheet free of loops, and means you can always read it from the top.
Hover over a row to see the rows it uses and the rows that use it light up; a row used by several shows a count, such
as `×3`.

## A row's result

Every row's result is kept. Select a row and the view shows the model **as it stood at that row**, so you can step
back through a design to see how it was made. The output column gives a short summary: a solid's volume, a sketch's
area, a number with its unit. The inspector gives the result's properties in full: for a solid, its volume, surface
area, size, how many separate solids it is (a part that looks like one but is several pieces that don't touch prints
as loose pieces), and its faces, edges and vertices.

The sheet's result is its **last row's**: that's what you export for printing, unless you select another solid row
to export that instead.

## Errors and warnings on rows

A row that fails shows its **error** in red in its output column, in plain words: a fillet too large for its edges says
so, and says the most that fits. Rows that depend on it don't run; they say "Not run" and which input failed, in a
quieter grey, so the red row is the one to fix.

A row that worked but deserves a look shows a **warning** in amber: a selector that now picks something quite
different, say, or a join that didn't touch what it joined. The result is there, but Swarf won't let it pass quietly.
[Errors and warnings](/swarf/concepts/errors-and-warnings/) says what each kind means and what to do.
