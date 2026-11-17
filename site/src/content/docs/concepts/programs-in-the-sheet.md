---
title: Programs in the sheet
description: Numbers, sums, choices, loops, lists and functions, all as rows, so a sheet can work things out as well as model them.
sidebar:
  order: 3
---

A sheet isn't only a list of shapes. Rows can hold numbers, work things out, choose between alternatives and repeat
steps, so a design can adapt: more holes when the plate is longer, a thicker wall above a certain size. Each of these
is a row like any other, and each has a direct counterpart in C#, so the [exported code](/swarf/concepts/files/) reads
the same way.

## Values and sums

A **[Number](/swarf/reference/operations/values/value-number/)** row holds a number with its unit: a length (mm), an
angle (°) or a plain number, such as a count. Units matter: a box given a plain number where it wants a length says so.

**[Calculate](/swarf/reference/operations/values/math-calculate/)** adds, subtracts, multiplies or divides two numbers,
keeping their units: a length plus a length is a length, a length times a plain number is a length, a length divided
by a length is a plain number. A sum Swarf can't give a unit to, such as a length plus an angle, is an error. One
Calculate does one sum, so a longer sum is several rows.

An **[Offset](/swarf/reference/operations/values/value-vector/)** row makes three lengths into one offset, for moving
things to a place that's worked out.

## Comparing and choosing

**[Compare](/swarf/reference/operations/logic/math-compare/)** compares two numbers of the same unit and gives true or
false. **[And](/swarf/reference/operations/logic/logic-and/)**, **[Or](/swarf/reference/operations/logic/logic-or/)**
and **[Not](/swarf/reference/operations/logic/logic-not/)** combine them.

An **[If](/swarf/reference/operations/flow/flow-if/)** row has two blocks of rows, *then* and *else*, shown indented
beneath it. It runs one of them, and its result is the last row of the branch taken. The other branch's rows say "Not
taken", in grey, not as a failure. A **[Switch](/swarf/reference/operations/flow/flow-switch/)** runs the case whose
value matches, or its *default*.

**[Is error](/swarf/reference/operations/logic/value-is-error/)** is true when a row failed, so an If can try something
else: a smaller fillet when the larger one doesn't fit, say.

## Repeating

**[Repeat](/swarf/reference/operations/flow/flow-for/)** runs its rows a number of times. Its variable counts the passes
from 0, and rows inside can use it by name ("pass of `drilled`") to place each copy. Each pass works on the last pass's
result: on the first pass, the row above the loop; then whatever the last pass made. So a loop that cuts one hole a pass
gives a plate with all the holes.

**[While](/swarf/reference/operations/flow/flow-while/)** tests a condition before each pass and
**[Until](/swarf/reference/operations/flow/flow-until/)** after it. Both stop at a limit of passes (1,000 unless you
say otherwise), and reaching the limit is an error saying so, never a quiet stop. A pass that fails stops the loop,
and the loop's error says which pass.

## Lists

A **[List](/swarf/reference/operations/structure/value-list/)** holds items, reached by position from 0. A loop can
build one as it goes: start from an empty list, and in each pass
**[Push](/swarf/reference/operations/lists/list-push/)** a value onto the running list.
**[Count](/swarf/reference/operations/lists/list-count/)** says how many items there are, and
**[Cut all](/swarf/reference/operations/booleans/op-cut-all/)** and
**[Union all](/swarf/reference/operations/booleans/op-union-all/)** take a whole list of solids at once.

Select a List row and the view shows **all its items together**, each where it is: nothing is moved apart. Exporting
with the list selected writes them all into one file. To pick faces or edges, select one item's row: picking works on
one solid at a time, so a click on an item in the view selects its row.

![A list selected: a plate and a peg, its two items, shown together where they are.](../../../assets/generated/screens/list-shown-together.png)

## Functions

A **function** is a block of rows with named inputs, which you can then use as an operation of its own. Make one with
**New function** in the palette. Swarf shows its rows in place of the sheet, under a header with its name and inputs;
**Back to the sheet** returns. While you edit it, its rows show a preview worked out with its inputs' defaults (or a
call's inputs, if you choose one).

A function's rows see only its inputs, not the sheet's other rows, so it works the same wherever it's used. Its first
input takes the row above, as a built-in operation's solid does, so a call fits into a chain.

## Collapsing and expanding

A row with blocks of rows (an If, a Switch, a loop, a group or a list) has an arrow beside its number. Click it to
collapse the row and hide its blocks, or to expand it again, so a large sheet stays easy to find your way round. With
a row selected, **Right** expands it, and **Left** collapses it, or goes up to the row holding it. The palette has
**Expand every row** and **Collapse every row**.

A sheet you open starts with every row collapsed; a row you add with blocks starts expanded, ready to fill. Selecting
a row that's inside a collapsed row, by picking it in the view or from an error, say, expands what holds it. A
collapsed row never hides trouble: a mark beside its name says when rows inside it failed, have warnings, are still
being worked out, or were added by an assistant. Collapsing is only how you're looking at the sheet. It isn't saved in
the file, and it isn't an edit to undo.

## An example: a plate of holes

Open **Example: a plate of holes, made by a loop and a function** from the palette. It has two parameters, `length` and
`holes`, works out the spacing with Calculate rows, then a Repeat row, `drilled`, calls the function `Hole` once a
pass, each time at the next position along the plate. Change `holes` from 5 to 7 and the plate gets seven holes, evenly
spread.

![The hole plate example, the Repeat row expanded to show its body rows, the plate with five holes in the view.](../../../assets/generated/screens/hole-plate.png)
