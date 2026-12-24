---
title: Picking and selectors
description: You pick faces and edges in the view, and Swarf keeps them as a selector, a description that still finds the right ones after you change the model.
sidebar:
  order: 4
---

Fillets, chamfers, extrusions and shells work on part of a solid: some of its edges or faces. You choose them by
picking in the view. What Swarf keeps in the node, though, isn't "edge 7": it's a **selector**, a short description of
which edges you meant, such as "the top edges of plate". What a selector finds when the model is worked out, the edges
or faces themselves, is its **selection**.

## Picking

Click a face or an edge in the view to pick it; hold **Shift** to add more ([every key and
gesture](/swarf/reference/shortcuts/)). A selector chooses one kind of thing, so pick only edges or only faces, all on
one solid or sketch. (No selector selects vertices: picking one says so.)

The picks panel then offers **selectors that select exactly what you picked**, each checked against the solid:
first what one node made, where what you picked is exactly that ([below](#what-a-node-made)); then the edges round a
face (its outer edge, or its holes', where those are what you picked) and a chain of edges that run smoothly into one
another; then the simplest rules by position and kind; then, for a single pick, the one
nearest where you picked, which comes after the others because that point stays where it is in space while the part
moves or grows round it, so after a change above it may find another edge. It offers them and what you can do with them: Fillet, Chamfer or Sweep along for edges, Extrude, Thicken, Shell or Draft
for faces, a selector node of its own, or **Use for…** the selected node's own edges or faces (or, for one flat face,
its plane: [planes and axes](/swarf/concepts/planes-and-axes/)). **Smooth run** (or **T**) takes the edges
picked on to [the whole of their smooth run](/swarf/how-to/round-and-bevel-edges/#a-whole-smooth-run). **Select similar** picks every edge
in the same direction or of the same radius, or every face facing the same way.

![The top edges of a box picked in the view, the picks panel showing the suggested selectors with "top edges" chosen and the Fillet and Chamfer actions.](../../../assets/generated/screens/picks-panel.png)

## Why a selector, not a number

A solid's edges and faces are numbered, but the numbers are only the order Kerf happens to list them in. Change
something above, such as making a hole bigger or rounding a corner, and edge 7 can become a different edge entirely.
A fillet that stored "edge 7" would round the wrong edge, and nothing would tell you.

A selector says three things: whether it selects **edges or faces**; the shape it selects them **of**, a solid or a
sketch; and its **steps**, read in order, each narrowing what the last left. The top edges of a box are one step:
group the edges by height, and take the last (highest) group. The graph shows it in words, as "top edges". Make the box
taller, wider or rounder and the selector still finds the top edges, because it describes them by where they are, not
by their place in a list.

There are eight kinds of step:

| Step | Selects | In the graph | As text |
| --- | --- | --- | --- |
| By kind | straight edges, round edges, flat faces, cylinders… | "straight", "circles", "flat" | `.Where(GeomType.Line)` |
| Parallel to an axis | those along X, Y or Z, or an axis from another node | "parallel to Z" | `.ParallelTo(Axis.Z)`, `.ParallelTo(@pivot)` |
| One group | those grouped along an axis, or by length, area or radius, and one group taken: the first, the last, or one between | "the last along Z", "longest", "largest radius" | `.GroupBy(Axis.Z).Last()`, `.GroupBy(ShapeKey.Length).Last()`, `.GroupBy(Axis.X)[1]` |
| Round some faces | the edges round faces chosen by a selector of their own, taken together: all of them, the outside of the region they make, or the edges round its holes | "outer edges of the top faces" | `.OuterEdgesOf(faces(@plate: .GroupBy(Axis.Z).Last()))`, `.EdgesOf(…)`, `.HoleEdgesOf(…)` |
| Chain | each edge with the whole smooth run it is part of, such as a rounded outline | "with their whole smooth runs" | `.Chain()` |
| Nearest a point | the edge or face nearest a point, or the nearest few | "the nearest a point" | `.Near(10 mm, 0 mm, 5 mm)`, `.Near(10 mm, 0 mm, 5 mm, 2)` |
| Made by | what one node made: the wall and rims a cut made, the faces a fillet made, a boss's walls and top ([below](#what-a-node-made)) | "made by drilled" | `.MadeBy(@drilled)` |
| By number | edges or faces by their numbers, alone ([below](#when-no-selector-fits)) | "edges 3, 7 (by number)" | `.Numbered(3, 7)` |

"The top edges, but not the hole's rim" is the outer edges of the top face. Several faces are taken together, as the
region they make: an edge between two of them is inside it, so it is neither an outer edge nor a hole's (the top of a
box and one side together have six outer edges, not eight). Of the region's edges, the loop that reaches furthest is
its outside and the rest are its holes, even where the region isn't flat: the top of a plate taken with a hole's wall
has the hole's bottom rim as its hole. A hole whose corner touches the edge of a face is still a hole. Round some faces and Chain select edges only. Two edges run smoothly into one another where they turn by half a degree or less;
at any more it is a corner, and the chain stops there, as it does where two edges carry on alike. Nearest's point stays where it is in space: move the part, or make it bigger, and
the nearest may be another edge, so prefer another rule where one fits. Where two are exactly as near the point as
each other and Nearest keeps only one, that is the node's error, never a guess: give a point nearer the one you mean.

With no steps a selector selects them all. The text is how the assistants write the steps, and you can type it in the
inspector too; the graph and the file keep the steps themselves, not the text ([files](/swarf/concepts/files/)). The
exported C# writes the same text, with one exception: edges or faces by number are written as
`.Where((_, i) => i is 3 or 7).ToShapeList()`.

Which group is taken can be a number from elsewhere, written in the square brackets: `.GroupBy(Axis.X)[count]` takes
the group that a Number node named `count` says (0 is the first, −1 the last), and in a loop `[pass(@holes)]` takes
one group after another, a pass at a time. A number that isn't a whole number, or that names a group that isn't
there, is the node's error. An axis can come from another node the same way: `.ParallelTo(@pivot)` takes the edges
parallel to the axis node `pivot`, wherever it points.

## What a node made

**Made by** keeps what one node made, by Kerf's own record of what its operation did: the faces and edges it brought
in or created, not those that were there before it. A cut made its tool's faces where they are inside the solid (a
hole's wall) and the edges where they meet it (the rims); a fillet made its rounded faces, not the faces it trimmed; a
boss extruded onto a plate made its walls and its top. It names no place and no size, so it keeps finding them however
the rest of the model changes.

For example, a plate 60 × 40 × 10 mm, a 20 × 10 rectangle sketched on its top and extruded 8 mm, joined to it, as
`boss`, and a fillet of 1 mm on `edges(@boss: .MadeBy(@boss).ParallelTo(Axis.Z))`: the boss's four upright edges. The
solid is 25,593 mm³. Make the plate 6 mm thick, and the fillet still rounds the boss's four upright edges: 15,993 mm³.
"The shortest upright edges", which picked the same four while the plate was thicker than the boss was tall, rounds
the plate's corners instead.

What a node made, exactly, is what Kerf's record of its operation says it brought, and a few cases surprise:

- An Extrude, a Revolve or a Loft made as a new solid made all of it, the sketch's own face too.
- A Cut or a Join made what its **tool** brought, so the order of its two inputs decides: joining a boss to a plate,
  the boss's faces; joining the plate to the boss, the plate's.
- A face merged from what was there and what was brought counts as made: a boss flush with the plate's corner makes
  the plate's two side faces there, merged with its walls, and the plate's corner edge.
- A Pattern made as a new solid made the copies, not the solid it copies (that was given); cut from a plate or joined
  to one, all of it, the first too. A copy that misses the plate cuts nothing, and the rest are still what it made.
- A Cut, Join or Intersect that changed nothing made nothing, and says so.

When you pick exactly what one node made, or some of it that one more step tells apart, such as a hole's two rims or
a boss's four upright edges, the picks panel and the bar offer that rule first ("made by drilled › circles", "made by
boss › parallel to Z"), so you get it without having to know it is there; the other rules follow it. The inspector
offers it too, under **Add a step…**, as "made by" the node the selector selects of, where that node can be named.

For now the node must be the one the selector selects **of**: naming an earlier one, such as the boss's edges after a
fillet has rounded them, is the node's error, saying so, and so is a step put after the boss that the selector now
selects of. That is a limit for now, meant to go once Kerf can follow what a step made through the steps after it; a
file that names an earlier node will then simply work. Until then, choose another rule; or, for the one step that
must select by what the boss made, splice it up to straight after the boss (**Alt+Shift+Up**, or **Shift** as you
drag). Only one step can sit there, so any other that selects by what the boss made needs another rule. Where the
selector selects of a node inside a group, by a path such as `@feature.drilled`, "made by" names the node the same way.

Some nodes can't be named, and say why: a Move or a Rotate makes nothing (it moves what it was given), nor does a
Fillet with nothing chosen; Kerf keeps no record of what a Shell, a Split, an Offset of a sketch, or a Sweep or a
Thicken made a new solid makes; a Mirror made as a new solid records its copy as the faces it was given, so which it
made can't be told (joined to its solid, it can); a loop, an if or a group is made by the nodes inside it, so make the
selection inside it; and a Cut, Join or Intersect with a list of tools is worked one tool at a time, and Kerf's record
is of the last. None of them is ever shown as an empty or a guessed selection. Delete the node it names, and the step
says what it was, as a selector's missing shape does.

## A selection knows its shape

A selector names the solid or sketch it selects of, so a node that works on a selection needs nothing else to know
what to work on. A **Fillet**, a **Chamfer**, a **Shell** and a **Draft** have no Shape of their own: a fillet rounds
the solid its edges are selected of. Its edges and its solid can't come apart, because there is only the one input.

So to make a fillet round a different solid, change what its selector selects **of**. When you add a step above, or
delete one, and Swarf says "fillet1 will round plate instead", that is the input it is changing
([the graph](/swarf/concepts/the-graph/)).

A selector can be written inside the node that uses it, or be a node of its own (**Edges** or **Faces**, or **Selector
node** in the picks panel), named, so several nodes can use the same selection by name. A Fillet given an Edges node
works on the solid that node selects of, and the inspector says so: "It works on the solid corners selects of: plate.
To work on another solid, change corners's Of." Change it there, at the Edges node, since other nodes may share it.

## The selector in the inspector

Select a node that has a selector and its edges or faces input shows:

- **Of:** the solid or sketch it selects of. The list has every one the node can see, with an arrow (↑) at the node
  before. For a Fillet, a Chamfer, a Shell and a Draft, which reshape a solid, it lists solids only.
- **What it selects now**, with the count: "Selects 4 edges."
- **Its steps,** one to a row, each with a button to remove it, and **Add a step…**, a list of the steps that could
  come next with how many each would leave. Under them is a box with the steps as text, to type one the list doesn't
  offer. If what you type can't be read, it stays in the box with what was wrong beside it until you mend it.
- **Show what it selects**, which highlights them in the view, on whatever the selector selects of: a node's solid,
  a part of a group, a function's input, or, in a loop, what the last pass worked on.
- **Remember this selection**, with the warning beside it, when the node warns that the selection has changed
  ([below](#what-it-selected-when-made-noticing-when-a-selection-changes)). There is nothing to press otherwise.

To give an input a new selector, choose **A selector** from its list: it starts with no rule, of the nearest solid
or sketch above the node (for a Fillet, a Chamfer, a Shell and a Draft, the nearest solid), and offers rules to choose
from. It's offered only where there is one to select of.

## A selector with no rule yet

A selector can have a shape and **no rule yet**: nothing has been chosen. That isn't the same as no steps (which is
all of them), nor as a rule that finds nothing (which is an error). A Fillet, a Chamfer, a Shell or a Draft whose
selector has no rule gives its solid **unchanged**, with a warning: "No edges chosen yet: nothing is rounded." So the
nodes after it carry on working on that solid, and it's there in the view to pick on. Any other node says what it
needs: "Extrude needs Faces: no faces are chosen yet."

**Swarf never chooses edges or faces for you.** A Fillet, a Chamfer, a Shell or a Draft added from the palette, an
Edges or a Faces node, and one an assistant adds without saying which, all start like this. The inspector shows "No
edges chosen yet: pick them in the view, or choose a rule here.", and offers rules, each with how many it would select
of the solid: "Outer edges of the top faces · 4", "Top edges · 5", "All edges · 15" (a Draft offers the sides first).
Choose one, or choose a first step. One that would select nothing on this solid isn't offered. Or pick them in the
view, which goes straight to choosing them ([below](#choosing-in-the-view)).

## Choosing in the view

Add a Fillet, a Chamfer, a Shell or a Draft from the palette (or any node whose edges or faces are still to choose,
an Edges or a Faces node, an Extrude of a solid's faces) and the view goes straight to choosing them. It shows the
solid they are of, only edges (or only faces) light up under the pointer, and a bar above the view says what to do,
in the node's own words: "Click the edges to round.", "Click the faces to leave open." Each click picks one; a click
on one already picked takes it away, so no key needs holding. Before you pick anything, the bar also offers the
node's rules with how many each would select, as the inspector does: choosing one there chooses it, and you're done.

With each pick, Swarf finds the rule that selects exactly what you've picked, and the bar shows it in words beside the
count: "2 edges picked, kept as the rule: top edges". That rule, not the clicks, is what the node keeps, so you see
what will be remembered before you keep it. Where other rules select the same edges, they are listed too, and you can
choose one: "outer edges of the top faces" rather than "top edges", say, if you'd rather it followed the top face.
Where no rule fits, the bar says the picks will be kept by number, and that the node will warn about it. The node's
result follows as you pick; the view shows it once you're done.

![A new fillet choosing its edges: the box's two long top edges picked, and the bar above the view saying "Click the edges to round." and the rule they make.](../../../assets/generated/screens/choosing-edges.png)

- **Enter**, or **Done**, keeps the rule shown.
- **Esc**, or **Cancel**, puts the node's edges back as they were when you began, at any moment; anything you typed in
  its other boxes meanwhile stays. If the Esc was a slip, **redo** brings back the rule the bar last showed, if it showed
  one (or **undo** does, if you had set the node's other values while you picked). (With the list of what's under the
  pointer open, Esc closes that list first, and nothing else.)
- Undo after you're done takes the whole choice back in one step, to the node as it was added.

The rule is found as part of each pick, so by the time you see the pick the node already holds its rule, and what the
node keeps is always what the bar shows. Whatever you do next (select another node, press **I** to pin a measurement, undo, save, edit
another node, or let an assistant edit) happens just as it would with any rule: an edit of another node ends choosing
and is a step of its own after the choice's, so undo takes it back first; undo straight away takes back what you
picked. On a very large solid, each pick takes as long as finding its rule does.

If Swarf can't find the rule at all (a fault in Swarf), the bar says so, and the edges you picked are kept by number, so
the node warns that they are: the message after that step says so too, once. To give them a rule later, select the
node and press **Choose in the view**.

You can set the node's other values while you pick, such as a fillet's **Radius**: the view stays choosing. If the
node fails with what you've picked (a radius too big for those edges), the bar says so, in the node's own words.

A click on anything that can't be one of them is refused, and the bar says why: a click on the middle of a face while
you choose edges says to click an edge, and so does a box (a left drag) that catches only faces; a click on another
shape's edge says whose edges these are. A click on empty space does nothing, so a stray click never loses what
you've picked. You can pick straight after adding the node: the view shows the solid at once, before the rest of the
model is worked out again; if it ever has nothing to show yet, the bar says the shape is still being worked out, and a click waits for it. If
the shape turns out to be another one once it is worked out, after you've picked, choosing ends, keeping the rule,
and Swarf says so: choose in the view again if the rule no longer fits. Edges picked before you add the node are
its first picks; any that can't be (a face, an edge of another solid) are named in the bar, with why. Later, press
**Choose in the view** under its edges in the inspector, and the view chooses for it again, starting from the edges
its rule selects now, so you can add one you forgot. Selecting a node doesn't start choosing by itself. In a function, changing what it is **Previewed with** ends
choosing, keeping the rule, since the shape you were picking on is no longer shown. Measuring
waits while you choose (pressing **I**, which pins a measurement, ends choosing, keeping the rule), and starting a sketch ends it. Edges of a shape a node
is given rather than one a node makes (a function's input) can't be picked in the view: the inspector says so, and
offers its rules. An assistant's node is never chosen for: it is left with nothing chosen, and says so, until you
choose.

## When no selector fits

Sometimes no selector picks exactly what you want. Then Swarf picks them by number (`.Numbered(3, 7)`), and the node
always warns that the numbers can mean other edges or faces after a change above. Treat it as a last resort, and check
the node whenever you change something above it.

## If its shape is deleted

Delete the solid a selector selects of, and Swarf hands the selector what that solid was made from, where there is
something to hand on: delete a Cut, and a fillet of its edges rounds the Cut's target instead. Where there is nothing
(the solid was a Box), the selector keeps its steps and says what it selected of: the row reads `Fillet: top edges of
(missing: was plate), 1 mm`, and the node's error is "The selector's shape needs a solid or a sketch: plate was
deleted." Choose another solid under **Of**, or undo the delete.

## What it selected when made: noticing when a selection changes

Even a good selector can select something you didn't expect after a big change. Round the vertical edges of a box, and
"top edges" now finds eight edges, four of them arcs, rather than four straight ones. Usually that's what you want,
but not always.

So a selector also remembers **what it selected when made**: how many, what kind, and each edge or face by itself:
a point on it, how big it is, how long (or, for a face, its area), and which ways the faces at it face. That last is
what tells the line where a fillet meets the top from the line where it meets the side, whatever the fillet's radius.
After a change above, Swarf compares that with **the solid as it is now**: for each edge it remembers, it finds the
one now like it (the same kind, facing the same ways) nearest where it was, among *all* the solid's edges, selected
or not. A feature made bigger or smaller is still that feature: a boss given a larger radius, a pocket made longer, a
fillet's radius changed, don't warn. If those are exactly what the selector selects now, nothing has changed. If not,
its node shows a warning saying what changed, such as "This selector now selects 8 edges instead of 4, circle and
line instead of line, unlike when it was made", or "…the circle through (9, 0, 2.5) mm in place of the one through
(-3, 0, 2.5) mm…" (each named by a point on it).

It also remembers which others there were like those, that you didn't pick. Chamfer the last hole of a row, then suppress that
hole: "the last hole" is now the one before it. That one was there already and wasn't chosen, so the warning names it and the hole
that went.

It looks at where things were in every way that could explain the change: in millimetres as they are (a hole that
stays put while the plate grows round it); as a share of the solid's size (the top edges of a box made longer); with
one end, or the middle, of the solid kept (holes measured from the plate's end); and with the solid moved, turned by any
angle or mirrored as a whole, which it tells from the solid's corners and round edges. So a pick that slips to an identical hole
beside it warns, even one added later, while a box made taller, wider or moved, or a part turned or mirrored, doesn't. If the
solid was turned and the pick slipped too, the warning says both.

**Where the change could mean more than one thing, it says so.** Take a row of five holes centred on a plate, and make
the plate longer with a hole more at each end. Counted from the left end, the second hole is one hole; measured from the
middle, it is another. Swarf can't tell which you meant, so it warns: "This may not be what was
chosen: the part changed in a way that fits more than one of its edges, so which was meant can't be told", and marks
each hole it could be. The same happens where a ring of holes is turned on its plate by about half the way to the next hole,
and may happen to a part the same on both sides, mirrored. Check the selection, and remember it if it's right.

Where a selection has changed, the view marks it, when the node is selected: what it selects now, drawn solid in the
warning's colour, and where each edge it no longer selects was when it was made, drawn dashed and fainter at that
point, and where the change can't be told, each edge it could be, with a legend saying which is which.

One case to know: a selector of more than 256 edges or faces remembers only the box round them all. That warns at more
changes than one that remembers each, and can't see one of them swapped for another inside the box. Check it, and remember it
if it's right.

When you see the warning, look at what the selector selects now. If it's right, click **Remember this selection** in
the inspector, beside the selector, and it will warn again only if the selection changes again. If it's wrong, change
the selector's steps, or pick again. Until you do one of those, or put the part back as it was, the warning stays, whatever you
change next: "Said after an earlier change, and not answered yet: …".

An edit that changes nothing of the selection asks nothing of you. A box made a little taller moves its top edges up, and the
selector goes along: it remembers the same edges where they are now, so your next edit is compared with the part you last
saw, and not with the one you first picked on. It never takes up another edge that way. Only you can tell it to.

That needs the selection to be worked out after each edit. A suppressed chamfer's still is, so its selector keeps up. But while a step
before it is in error, or its rule finds nothing, or you type faster than a slow part is worked out, a selector can't
follow. If more than one thing is changed meanwhile, it warns when it next selects something: "the part was changed more than once while what this
selects wasn't worked out". Check what it selects, and remember it if it's right. It doesn't ask where every corner and hole is
still where it was.

Every selector remembers this, however it was made: from picks, from the palette, by an assistant. It remembers what
it selected in the model as it stood when the selector was made, so an edit made straight afterwards can't slip a
different selection in: cut a hole above a fillet of the top edges, and the fillet warns that it now rounds five edges
where it rounded four. Remembering the first time isn't an edit: there is nothing to undo, and a file you only opened
isn't marked as changed. In a loop, each pass remembers what its selectors select, and is checked against that, so
giving a loop more passes or fewer doesn't warn. In a function, each call does the same for its own inputs: look at a
call (choose it under **Previewed with**) to see what its selectors say, and **Remember this selection** there
remembers it for that call only. A new call, or a pass a loop gains, remembers what it selects when it is first worked
out and says **Not checked yet** until you look and remember it (on the call or the loop itself, to remember them all);
a copy of a call keeps what the original remembered. A call the model doesn't reach (in a branch not taken) has nothing
to show. If you insert an item near the front of a list a loop runs over, every later pass now meets a different item:
check those passes one by one before you remember them all, rather than remembering them all at once. To look at
another pass, select a node in the loop and use **Show pass before** and **Show pass after** in the inspector (or
Ctrl+[ and Ctrl+]); the view, the inspector and the warnings are that pass's. On the loop itself, or on a call,
**Remember every pass** (or **Remember this call's selections**) remembers them all at once; where any of them changed,
it says which first. A pass or a call whose selection changed is listed in the problems list even when you aren't
looking at it, and its line takes you there and offers **Remember this selection** for it.

If a selector can't be worked out when it's made (the solid above has failed, say), it remembers what it selects as
soon as that solid works. In the meantime its node shows that failure; and if a selector has still remembered nothing
once the model is worked out, its node says "What these edges were when the selector was made isn't recorded, so it
can't warn if they change.", with **Remember this selection** beside it.
