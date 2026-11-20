---
title: Errors and warnings
description: Swarf never shows a doubtful result as if it were right; what each kind of error and warning means, and what to do about it.
sidebar:
  order: 7
---

Swarf has one rule above the rest: **wrong must be loud**. A part that looks right on screen but isn't, a hole a
little off, a fillet on the wrong edge, a wall that didn't join, costs you a print, an afternoon or a graph of
plywood. So when Swarf can't do something, it says so, and when it did something you might not have meant, it says
that too. It never quietly shows a doubtful result as if it were fine.

That means you'll see more messages than in some programs. Each one is there because something deserves a look.

## Errors: the node failed

A node that couldn't be worked out shows its **error** in red, in its output column, in plain words: what failed,
naming the operation and what it was given. Hover over it, or select the node and look in the inspector, for the rest:

- **Try:** what to do about it, where Swarf knows.
- **Where:** the edges or faces involved, by their number in the solid and where they are: "edge 9, a 40 mm line at
  (0, -15, 10)". The number is the one a numbered selector uses; in a node with two solids, such as a join, it says
  whose ("the tool's edge 7"). Where Kerf doesn't say which edges failed, the line reads **Given (Kerf named none)**
  instead: those are the edges the node was given, not ones known to be at fault.
- **Kerf:** the words of Kerf, the geometry library Swarf works on, kept as it said them. They're last, and smaller,
  because Swarf's message comes first; but they can say more, such as the largest fillet that fits. For a fillet, Kerf
  counts the edges among those the node was given ("[2]"), not in the solid, and the line says so.
- **Code:** a short name for the kind of error, such as `modeling.fillet-failed`, the same every time. Assistants
  read it.

Some you'll meet:

- **A fillet or chamfer too large**: "A fillet of radius 16 mm is too large for 2 of its 4 edges (edges 9 and 11)."
  Kerf's words below say the most that fits. Make the radius smaller than that.
- **A fillet that can't be made**, often the last of several meeting at a corner. Round all the edges at a corner in
  one node, or the largest first, and fillet after shelling, not before.
- **A shell that can't be made**: the walls are too thick for the solid's thinnest part, or (on a filleted solid)
  thicker than the fillets. Make them thinner, or shell before filleting.
- **A Boolean Kerf couldn't do**: usually faces that only just touch or lie exactly on each other. Move the tool a
  little, so they clearly cross or clearly part.
- **A draft or a loft that can't be made**: a draft takes flat faces and the sides of cylinders and cones; a loft's
  sections need the same number of edges and holes.
- **A wrong kind of value**: "needs a length, not a plain number". Give the number a unit, or choose another node.
- **A number out of range**: a box's length must be more than 0.
- **A missing input**: "Extrude needs Target." Choose one in the inspector.
- **An input whose node was deleted**: "Length needs a length: plate was deleted." Deleting a node hands the nodes
  that used it what it worked on, where it can; an input it can't hand anything to is left missing, and one that
  would otherwise fall back to a default (a size, a count, a condition) keeps what it was (`plate.length`) and says
  so, rather than quietly becoming 10 mm. Give it something else in the inspector, or undo the delete.
- **A reference that can't work**: a node refers to one below it, or to a node inside another node's block, which
  can't be seen from outside; or, inside an If or a loop, to what that works on when it has no From.
- **A selector that selects nothing**: the edges or faces it describes aren't there any more. Or a **selector step
  that can't be applied**, such as grouping straight edges by radius, which names the step.
- **A loop that reached its limit**, or a failed pass, which says which pass.
- **Constraints that can't all hold**, in a sketch, naming them.

What to do: read the message, change the node (or the node it names), and the error goes as soon as the node works.

## Not run: an input failed

Nodes that use a failed node don't run. They say "Not run" and which input failed, in **grey**, not red, so the node to
fix stands out: it's the red one above them. The inspector names it as the **cause**, however far up it is. Fix that,
and they all run again.

**Not taken**, also grey, is the nodes of an If's or a Switch's branch that didn't run. That's normal, not a fault.

## Warnings: it worked, but look

A node with a **warning** has a result, shown in amber with a warning mark. Hover for the warning, or read it in the
inspector, each with what to try and where, as an error has. A warning means Swarf did what you asked, but the result
may not be what you meant:

- **A selector now selects something quite different** from when it was made. Check it; click **Remember this
  selection** if it's right. See [picking and selectors](/swarf/concepts/picking-and-selectors/).
- **Edges or faces picked by number**, which can mean other ones after a change above. Use a selector if you can.
- **A join that doesn't touch its target**, a **cut that removes nothing**, or an **intersection that's empty**. Often
  the wrong node, the wrong place, or a depth the wrong way round. See
  [new solid, join, cut and intersect](/swarf/concepts/new-solid-join-cut-intersect/).
- **A sketch not fully constrained**, saying what's free; a **redundant constraint**. See
  [sketches](/swarf/concepts/sketches/).
- **Curves that enclose nothing**, left out of a [Regions](/swarf/reference/operations/curves/sketch-regions/) node.
- **Kerf's own warnings** about a result, such as a fillet's surface with a crease, in Swarf's words with Kerf's below.

A warning stays on the node it belongs to: the nodes after it don't repeat it, so it's easy to find where it started.

![A graph with a fillet node in red saying its radius is too large for its edges, two grey "Not run" nodes below it, and an amber warning on a selector node.](../../../assets/generated/screens/errors-and-warnings.png)

## Messages in the banner

Opening, saving and exporting report in a banner at the top of the window: red if it failed, saying why (a file that
can't be read, or a graph whose last node failed, so there's nothing to export), amber if it worked but Kerf warned,
for example about the mesh. Kerf's own words, where there are any, come after Swarf's, marked "Kerf:". The banner
stays until you dismiss it.

The line at the foot of the view says what it's showing, and says so in red if a solid couldn't be drawn.

## For assistants

Claude, through Swarf's tools, reads the same errors: `check` lists every error and warning with its code, what to
try, where and Kerf's words, and under each failure the nodes waiting on it; `describe` gives one node's in full.

## Errors you can plan for

[Is error](/swarf/reference/operations/logic/value-is-error/) is true when a node failed, so an If can try something
else: a smaller fillet when the larger one doesn't fit. See [programs in the graph](/swarf/concepts/programs-in-the-graph/).

And when you export the graph as C#, a node that fails in the graph fails the same way in the code: it stops with Kerf's
error rather than carrying on with a wrong shape.
