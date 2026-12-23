---
title: Errors and warnings
description: Swarf never shows a doubtful result as if it were right; what each kind of error and warning means, and what to do about it.
sidebar:
  order: 8
---

Swarf has one rule above the rest: **wrong must be loud**. A part that looks right on screen but isn't, a hole a
little off, a fillet on the wrong edge, a wall that didn't join, costs you a print, an afternoon or a graph of
plywood. So when Swarf can't do something, it says so, and when it did something you might not have meant, it says
that too. It never quietly shows a doubtful result as if it were fine.

That means you'll see more messages than in some programs. Each one is there because something deserves a look.

## Errors: the node failed

A node that couldn't be worked out shows its **error** in red, in its output column, in plain words: what failed,
naming the operation and what it was given. Hover over it, or select the node and look in the inspector, for the rest,
in this order:

- **Try:** what to do about it, where Swarf knows.
- **Where Kerf says it failed:** the edges or faces involved, by their number in the solid and where they are: "edge
  9, a 40 mm line at (0, -15, 10)". The number is the one a numbered selector uses; in a node with two solids, such as a
  join, it says whose ("the tool's edge 7"). Where Kerf doesn't say which edges failed, the heading reads **What it was
  given (Kerf didn't say which of these failed)** instead: those are the edges the node was given, not ones known to be
  at fault.
- **Kerf:** the words of Kerf, the geometry library Swarf works on, kept as it said them. They're last, and smaller,
  because Swarf's message comes first; but they can say more, such as the largest fillet that fits. For a fillet, Kerf
  counts the edges among those the node was given ("[2]"), not in the solid, and the label says so. Click the label to
  fold them away.
- **Code:** a short name for the kind of error, such as `modeling.fillet-failed`, the same every time. Assistants
  read it.

Every part of the message can be selected and copied, and **Copy** under it takes the whole of it, Kerf's words and the
code too, ready to paste into a bug report.

## Where it failed, on the model

![A box with a fillet too large for its top long edges: the two edges drawn heavy in red, labelled "edge 9" and "edge 11", with a legend in the view's corner saying "Edges 9 and 11: where Kerf says the fillet failed".](../../../assets/generated/screens/failure-on-the-model.png)

A failed node has no result of its own, so when you select it the view shows the shape it was given, with the places
the error concerns marked on it: edges drawn heavier, faces tinted, points marked, each labelled with its number as the
message says it ("edge 9"), so the picture and the sentence match. A legend in the view's bottom-left corner says what
each kind of mark is.

- **Solid, in red:** a place Kerf named as where it failed.
- **Dashed and quieter:** a place the node was only given, where Kerf didn't say which failed. One of them may be the
  culprit, or none; Swarf doesn't pretend to know.
- **Faint:** the part of a marked edge hidden behind the model, so an edge at the back is still found.

Hover a place in the inspector and its mark lights up, and hover a mark or its label in the view and its line in the
inspector does. **Show on the model** frames the view on the places. With too many places to label, the legend says
so, and the inspector lists them all. A place on a hidden shape, or cut away by a section, isn't labelled, and the
legend says how many are shown ("1 of 2 shown: edge 9 is cut away by the section"). If the shape the node was given
can't be shown, the view shows another that holds the places and says so ("which holds these edges"), without the
message's numbers, which count in the shape it was given. A warning's places are marked the same way, in amber. The
marks are never picked, the view never fits round them (**F** still fits the model), and they're never exported.

## The list of problems

![The problems list under the view: one error, "round (node 2)", with its message, what to try, and "3 nodes wait on this", folded, under it; the count "1 error" at the left of the status line.](../../../assets/generated/screens/problems-list.png)

The count at the left of the view's status line says how the model stands: **1 error**, **2 errors, 1 warning**,
or **No problems**, and **Working…** while it's still being worked out. Click it to open the list of every error and
warning in the model, under the view:

- **The root cause first.** Each failure is one entry, with its message and what to try, and under it, folded, the
  nodes waiting on it: "3 nodes wait on this". One failure reads as one problem, however many nodes it stops. A loop,
  an If, a group or a function that failed only because a node inside it did waits on that node too.
- **Errors before warnings,** each in the order of the graph.
- **Choose one** to select its node, show its places on the model, and frame them. Kerf's words fold under each entry.
- **F8** goes to the next problem and **Shift+F8** the previous; **Ctrl+'** and **Ctrl+Shift+'** do the same
  (**Cmd+'** on a Mac, where F8 needs **fn** if the F keys control the screen and sound). From a node waiting on a
  failure, either goes to the failure. Neither acts while you're typing in a box.
- **By keyboard:** opened from the palette's **Problems, shown or hidden**, the list takes the focus. **Up** and
  **Down** move between entries, **Enter** or **Space** chooses one, **Right** unfolds the nodes waiting on a failure
  and **Left** folds them, and **Esc** goes back to where you were. [Keyboard shortcuts](/swarf/reference/shortcuts/)
  lists every key.

The list follows the model as it's worked out: a problem you fix is gone at once, and while a change is still being
worked out it says so, rather than counting problems that aren't known yet. **Check the model**, in the palette, does
what the assistants' `check` does: it waits until everything is worked out, opens the list, and says what the graph's
result is and whether an assistant has changed nodes you haven't looked over.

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
- **A reference that can't work**: a node refers to one below it, or to a node inside another node's block or a function, which
  can't be seen from outside; or, inside an If or a loop, to what that works on when it has no From.
- **A selector that selects nothing**: the edges or faces it describes aren't there any more. Or a **selector step
  that can't be applied**, such as grouping straight edges by radius, which names the step.
- **A selector whose shape was deleted**: "The selector's shape needs a solid or a sketch: plate was deleted." The
  selector keeps its steps; choose another solid under **Of** in the inspector, or undo the delete.
- **Nothing chosen where something is needed**: "Extrude needs Faces: no faces are chosen yet." The selector has a
  shape but no rule yet. Pick the faces, or choose steps.
- **A loop that reached its limit**, or a failed pass, which says which pass.
- **Constraints that can't all hold**, in a sketch, naming them.

What to do: read the message, change the node (or the node it names), and the error goes as soon as the node works.

## Not run: an input failed

Nodes that use a failed node don't run. They say what they wait on, by name, in **grey**, not red ("Not run: waits on
round"), so the node to fix stands out: it's the red one above them, however far up, inside a loop or a function or
not. In the inspector, **Go to round** selects it, scrolls the graph to it and shows its places. Fix that, and they all
run again.

**Not taken**, also grey, is the nodes of an If's or a Switch's branch that didn't run. That's normal, not a fault.

## Warnings: it worked, but look

A node with a **warning** has a result, shown in amber with a warning mark. Hover for the warning, or read it in the
inspector, each with what to try and where, as an error has. A warning means Swarf did what you asked, but the result
may not be what you meant:

- **A selector now selects something quite different** from when it was made. Check it; click **Remember this
  selection** if it's right. See [picking and selectors](/swarf/concepts/picking-and-selectors/).
- **Made from a step whose selection changed, or can't be checked** (`swarf.made-from-changed-selection`,
  `swarf.made-from-unchecked-selection`): a step made from one whose selection changed, or whose selection can't be
  checked, says so, naming that step and, in a function, the call. Nothing is wrong with this step itself: the problems
  list shows one line, at the step it came from, with these folded under it (in a function, "in 25 calls"). Remember
  the selection there, if it's right, or change its rule, and this goes from every step made from it.
- **Not checked yet** (`swarf.selection-not-checked`, a note, not a warning): a new call of a function, or a pass a loop
  gained, remembered what its selectors select when it was made. Look at it, and choose **Remember this selection** on
  the call or the loop.
- **Edges or faces picked by number**, which can mean other ones after a change above. Use a selector if you can.
- **Nothing chosen yet**: "No edges chosen yet: nothing is rounded." A Fillet, a Chamfer, a Shell or a Draft whose
  selector has no rule yet gives its solid unchanged, so the nodes after it still work. Pick the edges or faces, or
  choose steps.
- **A selector that doesn't hold what it selected when made**, so it couldn't warn of a change. Swarf fills this in
  itself, from the model as it stood when the selector was made, and you won't see the warning while it does. If you
  do see it, the model has been worked out and nothing was remembered: check the selection and click **Remember this
  selection**.
- **A join that doesn't touch its target**, a **cut that removes nothing**, or an **intersection that's empty**. Often
  the wrong node, the wrong place, or a depth the wrong way round. See
  [new solid, join, cut and intersect](/swarf/concepts/new-solid-join-cut-intersect/).
- **A sketch not fully constrained**, saying what's free; a **redundant constraint**. See
  [sketches](/swarf/concepts/sketches/).
- **Curves that enclose nothing**, left out of a [Regions](/swarf/reference/operations/curves/sketch-regions/) node.
- **Kerf's own warnings** about a result, such as a fillet's surface with a crease, in Swarf's words with Kerf's below.

A warning stays on the node it belongs to: the nodes after it don't repeat it, so it's easy to find where it started.

![A graph with a fillet node in red saying its radius is too large for its edges, and two grey nodes below it saying they wait on it.](../../../assets/generated/screens/errors-and-warnings.png)

## Messages in the banner

Opening, saving and exporting report in a banner at the top of the window: red if it failed, saying why (a file that
can't be read, or a graph whose last node failed, so there's nothing to export), amber if it worked but Kerf warned,
for example about the mesh. Kerf's own words, where there are any, come after Swarf's, marked "Kerf:". The banner
stays until you dismiss it.

The line at the foot of the view says what it's showing, and says so in red if a solid couldn't be drawn. It starts
with the count of problems, which opens their list.

## For assistants

Claude, through Swarf's tools, reads the same errors: `check` lists every error and warning with its code, what to
try, where and Kerf's words, and under each failure the nodes waiting on it; `describe` gives one node's in full. The
palette's **Check the model** shows you the same in the list of problems.

## Errors you can plan for

[Is error](/swarf/reference/operations/logic/value-is-error/) is true when a node failed, so an If can try something
else: a smaller fillet when the larger one doesn't fit. See [programs in the graph](/swarf/concepts/programs-in-the-graph/).

And when you export the graph as C#, a node that fails in the graph fails the same way in the code: it stops with Kerf's
error rather than carrying on with a wrong shape.
