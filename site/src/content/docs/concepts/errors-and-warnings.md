---
title: Errors and warnings
description: Swarf never shows a doubtful result as if it were right; what each kind of error and warning means, and what to do about it.
sidebar:
  order: 7
---

Swarf has one rule above the rest: **wrong must be loud**. A part that looks right on screen but isn't, a hole a
little off, a fillet on the wrong edge, a wall that didn't join, costs you a print, an afternoon or a sheet of
plywood. So when Swarf can't do something, it says so, and when it did something you might not have meant, it says
that too. It never quietly shows a doubtful result as if it were fine.

That means you'll see more messages than in some programs. Each one is there because something deserves a look.

## Errors: the row failed

A row that couldn't be worked out shows its **error** in red, in its output column, in plain words. Hover over it for
the whole message; the inspector shows it too. Some you'll meet:

- **A fillet or chamfer too large**: Kerf says the most that fits. Make the radius smaller than that.
- **A wrong kind of value**: "needs a length, not a plain number". Give the number a unit, or choose another row.
- **A number out of range**: a box's length must be more than 0.
- **A missing input**: "Extrude needs Target." Choose one in the inspector.
- **A reference that can't work**: the first row has no row above it, or a row refers to one below it, or to a row
  inside another row's block, which can't be seen from outside.
- **A selector that selects nothing**: the edges or faces it describes aren't there any more.
- **A loop that reached its limit**, or a failed pass, which says which pass.
- **Constraints that can't all hold**, in a constrained sketch, naming them.

What to do: read the message, change the row (or the row it names), and the error goes as soon as the row works.

## Not run: an input failed

Rows that use a failed row don't run. They say "Not run" and which input failed, in **grey**, not red, so the row to
fix stands out: it's the red one above them. Fix that, and they all run again.

**Not taken**, also grey, is the rows of an If's or a Switch's branch that didn't run. That's normal, not a fault.

## Warnings: it worked, but look

A row with a **warning** has a result, shown in amber with a warning mark. Hover for the warning, or read it in the
inspector. A warning means Swarf did what you asked, but the result may not be what you meant:

- **A selector now selects something quite different** from when it was made. Check it; click **Remember this
  selection** if it's right. See [picking and selectors](/swarf/concepts/picking-and-selectors/).
- **Edges or faces picked by number**, which can mean other ones after a change above. Use a selector if you can.
- **A join that doesn't touch its target**, a **cut that removes nothing**, or an **intersection that's empty**. Often
  the wrong row, the wrong place, or a depth the wrong way round. See
  [new solid, join, cut and intersect](/swarf/concepts/new-solid-join-cut-intersect/).
- **A sketch not fully constrained**, saying what's free; a **redundant constraint**; a **dimension row the drawing
  doesn't use**. See [sketches](/swarf/concepts/sketches/).
- **Curves that enclose nothing**, left out of a [Regions](/swarf/reference/operations/outlines/sketch-regions/) row.

A warning stays on the row it belongs to: the rows after it don't repeat it, so it's easy to find where it started.

![A sheet with a fillet row in red saying the most that fits, two grey "Not run" rows below it, and an amber warning on a selector row.](../../../assets/generated/screens/errors-and-warnings.png)

## Messages in the banner

Opening, saving and exporting report in a banner at the top of the window: red if it failed, saying why (a file that
can't be read, or a sheet whose last row failed, so there's nothing to export), amber if it worked but Kerf warned,
for example about the mesh. The banner stays until you dismiss it.

The line at the foot of the view says what it's showing, and says so in red if a solid couldn't be drawn.

## Errors you can plan for

[Is error](/swarf/reference/operations/logic/value-is-error/) is true when a row failed, so an If can try something
else: a smaller fillet when the larger one doesn't fit. See [programs in the sheet](/swarf/concepts/programs-in-the-sheet/).

And when you export the sheet as C#, a row that fails in the sheet fails the same way in the code: it stops with Kerf's
error rather than carrying on with a wrong shape.
