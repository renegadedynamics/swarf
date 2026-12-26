---
title: The graph
description: A Swarf model is a graph of nodes, each an operation with its result, read top to bottom like a recipe.
sidebar:
  order: 1
---

A Swarf model is a **graph** of **nodes**. Each node is one step, such as a box, a fillet or a cut, and holds what
that step made. A node uses the results of others: a fillet rounds the solid it's given, a cut takes a solid and a
tool. Those links are what make it a graph, and they're why changing one node works out again exactly the nodes that
depend on it.

Swarf shows the graph as a list, in the order the nodes work, read top to bottom like a recipe. Nodes that hold other
nodes, such as a group or a loop, show them indented beneath, and can be collapsed. Each node shows its name, its
operation and its output:

| Name | Operation | Output |
| --- | --- | --- |
| `plate` | Box: 80 × 50 × 8 mm | solid, 32,000 mm³ |
| | Fillet: edges › parallel to Z, 6 mm | solid, 31,753 mm³ |
| `boss` | Cylinder: 26 mm, 18 mm | solid, 9,557 mm³ |

That is the start of the bracket you can open from the palette (**Example: a bracket**).

![The bracket example open, the graph's nodes with their names, operations and outputs, one node selected.](../../../assets/generated/screens/window.png)

### What uses what

Select a node, or hover over one, and the graph marks the nodes it works with by a bar at the left of their rows: one colour
for those **used by this node**, another for those that **use this node**. The key at the graph's foot shows which is which.

The marks go inside groups. If a Box uses `inputs.width` and `inputs` is open, selecting the Box marks `width`; if `inputs`
is collapsed, its own row is marked instead. Hover over `width` to see every node that uses it, and over `inputs` to see
every node that uses anything in it. A node used by several shows how many beside its name, such as ×3.

## Each node is an operation with arguments

A node's **operation** says what it does, and its **arguments** say how: a box's length, width and height, a fillet's
edges and radius. Select a node and the inspector shows its arguments, each with a line saying what it means, and the
properties of its result below them. Change an argument and the node, and every node after it that depends on it, works
itself out again.

A number's argument is one box, and takes more than a number. Type `40`, `40 mm` or `30°`, a node's name (`wall`,
`inputs.width`), or an **expression** of them: `inputs.length - 2 * wall`, `floor(inner / 15 mm)`, `wall + 2`. What it
comes to shows under the box, and the graph shows it as written, with `×`, `÷` and `−`. Units that don't go together,
such as a length plus an angle, are the node's error, saying so. The functions are `min`, `max`, `abs`, `round`,
`floor`, `ceil`, `sqrt`, `sin`, `cos`, `tan` (of an angle), `asin`, `acos`, `atan`, `atan2` (giving an angle) and `pi`;
inside a loop, `pass` is its pass, from 0. A mistake is said under the box, and nothing changes until it reads.

### Units

A number keeps the unit you type it in: `mm`, `cm`, `m`, `in` or `ft` for a length, `°` or `deg` for an angle. Swarf
works in millimetres and degrees, but `1 in` stays `1 in` wherever it's shown and in the file, and units mix in one
expression: `2 in + 3 mm`. A plain number, such as a count or a factor, has no unit.

**The document has a length unit,** millimetres or inches: choose **Lengths in millimetres** or **Lengths in inches** in
the palette. The status line under the view always says which. It does two things: it's the unit a number typed without
one is given in a length, and the unit results, a sketch's dimensions and every message are shown in. An error or a
warning in an inch document gives its lengths and places in inches; only words quoted from Kerf after "Kerf:" stay in
millimetres, and say so. Changing the unit never changes the model: every number already typed keeps its own unit.

**A number typed without a unit is given one as you type it, and kept with it:**

- in a length's box, the document's unit: `2` in an inch document is `2 in`;
- in an angle's box, degrees: `45` is `45°`; in a count's, none;
- beside a length in a sum, a comparison, `min` or `max`, the document's unit: in an inch document, `wall + 0.5` is
  stored and shown as `wall + 0.5 in`; beside an angle, degrees; beside a count, none;
- beside `×` or `÷`, none: `3 * wall` is three times the wall, and `length / 2` half the length;
- inside `sin`, `cos` and `tan`, degrees: `sin(30)` is `sin(30°)`;
- in a sum worked out of numbers alone, where a length is wanted, the result is in the document's unit, kept on the
  first number: in an inch document `10 / 2` is `10 in ÷ 2`, and `wall + 2 * 3` is `wall + 2 in × 3`.

Where Swarf can't tell what the other side is, such as a function's result or a list's item, a number without a unit
is refused, saying so: write its unit.

**What can only go wrong is refused as you type it,** saying what to write: an angle typed into a length (`30°`), a
length plus a plain number, a length times a length (an area), a number over a length (`1/2 in`: write `1 in / 2`, or
`0.5 in`). Rounding a length (`round`, `floor`, `ceil`) is refused too, as it would depend on its unit: write
`round(x / 1 in) × 1 in`, or the same with `1 mm`. Feet and inches are written `ft` and `in`, not `'` and `"`.

A box shows every figure of a number, so `0.015625 in` reads `0.015625`, and leaving a box as it is changes nothing.
A unit shows beside the box only when it's the one a number typed there without a unit would get; anything else, such
as `30°` in a length's box or `1 in` in a millimetre document, shows in the box.

**A decimal comma** is read in a box that holds one number, with its unit or without: `2,5` is 2.5, and `2,5 in` is
2.5 inches. In an expression a comma separates what a function takes (`min(2, 5)`), so write the decimal with a point
there. `1,234` could be either, and is refused, saying so. Swarf always shows numbers with a point.

Every operation has a page in the [reference](/swarf/reference/operations/), and **F1** opens the selected node's
([every key](/swarf/reference/shortcuts/)).

## What a node works on

Most nodes work on **the node before them**. A fillet rounds the solid before it; a move moves it. A new node is given
the node it's added after as what it works on (a move's Shape, an extrusion's Sketch, the solid a fillet's edges are
selected of), so most models need no wiring at all: they read like a recipe, each step taking what the last one made.

That input is a reference to the node itself, kept like any other, and not to "whatever is above". So no node ever
comes to use something else just because of where it sits. When an edit does change what a node uses, it's because
that is what the edit means, and Swarf **says so**, or **asks first**: see [adding](#adding-a-node),
[deleting](#deleting-a-node) and [duplicating](#duplicating-a-node) below.

Where a node works on the node directly before it, the list joins the two with a thin **rail** in the left gutter and
the node's text leaves that input out: `Fillet: top edges, 2 mm`. Where it works on a node further up, there's no rail
and the text names the node: `Fillet: top edges of plate, 2 mm`. (A Fillet, a Chamfer, a Shell and a Draft work on
the solid their edges or faces are selected of, so naming it there says it all:
[picking and selectors](/swarf/concepts/picking-and-selectors/).) Only what the node mainly works on is left
out; anything else it uses is written, even the node before. A node that takes two shapes says which is which: a Cut
mainly works on its tool, so one whose tool is the node before and whose target is `plate` reads `Cut: target plate`.
The node before, if it has no name, is
written "the node before": `Extrude: top faces, 5 mm, joined to the node before`. The inspector always names it, with an arrow (↑)
beside the node before. If a node that now has to be named has no name, Swarf gives it one (`box1`) in the same step.

Nodes joined by the rail form a **run**: a plate, its fillet and its chamfer, each working on the one before. A run
moves as one: move any node of it and the whole run goes, and moving never changes what any node uses
([moving nodes](#moving-nodes)). A short bar at the top of a rail means the run's first node works on what its block works on (an If's or a
loop's **From**; inside a loop, the loop's running result).

## Adding a node

A new node goes after the selected node (or at the end of a block, from the block's **+**), and Swarf fills it in:

- **What it works on** is the node before it, if that gives what the node takes. If not, it's the nearest node above
  that does: a Number or a selector node in the way is stepped over, so a Fillet added after a Number still rounds the
  solid above it. (A node that takes edges or faces takes a selector node's, if that is the node before and selects
  the right kind: a Fillet added after an Edges node rounds those edges, on the solid that node selects of. To have
  it work on another solid, change the Edges node's **Of**.) As the first node of a group or a list, the search
  carries on above the group; in a branch or a loop's body it's what the block works on; in a function's body, the
  function's first input. If nothing fits, the input is left empty and the node says what it needs.
- **A Join, a Cut or an Intersect** takes the node before as its **Tool**, and as its **Target** the nearest solid above
  the tool that the tool wasn't made from. That's the order most parts are built in: the body, then the tool, then
  Cut. A cylinder that's been moved is still that cylinder, so neither the move nor the cylinder is taken as the
  target: the body above them is. If the two are the wrong way round for what you meant, **Swap target and tool** in
  the inspector exchanges them.

**A step that carries a shape on takes that shape's place for everything below it.** Add a Fillet to a plate that a
boss is already drawn on and joined to, and the boss is now drawn on, and joined to, the filleted plate: every node
below that used the plate uses the fillet. This is what a history means: a step put in earlier changes what every later
step sees. It isn't asked, but it's **said**, by name: "2 inputs now use fillet1: boss's face, part's target." Each of
those nodes is marked in its row until your next edit, and the message has a **Put back** button for each, for the
node you meant to keep on the plain plate. It's all one undo step.

A node that makes something of its own (a Box, a Cylinder, a Sketch, a Number, a selector node, an Extrude making a new
solid) changes nothing below it, ever. If nothing uses a new node and it isn't the last of its block, Swarf says that
too ("Nothing uses cylinder1."), since a node in the middle that nothing uses is usually waiting for its next step.

Any edit that leaves a step with nothing using it says so, by name. The one to watch for is a step made to work on an
earlier solid than the one before it: a fillet of the plate, added after a hole was cut, rounds the plate as it was
*before* the hole, so the result has no hole. Swarf says "Nothing uses drilled now: rounded works on plate, the step
before it." If that isn't what you meant, change what the fillet's edges are **of** to the step before. A new solid
added after another (a cylinder after the plate, about to be cut from it) says nothing: that is how a model is built.

What is never changed: a reference to one of a node's values, such as `plate.length`, which is the plate's own; and
anything outside the block the new node is in.

**The last node of a block is its result.** An If gives its branch's last node, a loop its body's, a function its
last node, a group its last shape, and every node of a list is an item. So adding a node at the end of a block changes
what its owner gives to everything that uses it, and Swarf says that as well: "eased's then branch now gives fillet1."

## Deleting a node

Press **Delete**. A node that nothing uses is deleted at once.

A node that something uses is **asked about first**, naming each node that uses it and what becomes of it:

> Delete cut1? fillet1 will round plate instead.

- A node that used the deleted node's result is handed **what the deleted node worked on**, where it has that and it
  fits: delete a Fillet and the next step works on what the Fillet rounded; delete a Cut and its users go back to its
  target (not its tool). Afterwards Swarf says what nothing uses any more: "Nothing uses cylinder1."
- Every other use is **left missing**, and that input says what it needs: a use of a node that had nothing to hand on
  (a Box, a Sketch, a Number), or of one of its values (`plate.length`). A size, a count or a condition is never
  allowed to fall back quietly to its default: it becomes a **missing input**, which keeps what it was. The row reads
  `Box: (missing: was plate.length) × 20 × 10 mm`, the node's error is "Length needs a length: plate was deleted.",
  and the inspector says what it was beside the box where you give it something else.
- Deleting the **last node of a block** is asked about too, even if nothing refers to it, since its owner then gives
  something else: "eased's then branch will give what eased is given (plate) instead." So is deleting an item of a
  list; the items after it move up one, and references to them (`parts[2]`) are rewritten to keep reaching the same
  item.

Tick **Don't ask again** if you'd rather not be asked: the same is then said after the delete instead. **Ask again
before surprises** in the palette turns the question back on. Either way it's one undo step.

## Suppressing a node

To try a design without a step, to find which step breaks a model, or to keep a heavy model quick while you work
elsewhere, **suppress** the step: tick **Suppressed** in the inspector, press **Ctrl+E** (**Cmd+E** on a Mac), or
choose **Suppress the node** in the palette. Nothing is deleted: the node keeps every value it has, and you can still
change them. Switch it back on the same way (**Unsuppress the node**) and the model is as it was.

While it's suppressed, the model is worked out as if the node were deleted, by the same rule as a delete:

- What used it is handed **what it worked on**: suppress a Fillet and the next step works on the solid before it was
  rounded; suppress a Cut and the plate goes on without the hole.
- What would be left with nothing (whatever uses a suppressed Box, Sketch or Number, or a value of it) isn't an
  error: it is **off with** the suppressed node, and hands on what it worked on in turn. Suppress the sketch of a boss
  joined to a plate, and the boss's Extrude is off with the sketch and the plate goes on as it was; an Extrude that
  made a new solid of that sketch gives nothing, and what uses it is off with the sketch too.
- A suppressed loop, if, group or sketch takes everything inside it with it. A sketch's own lines can't be suppressed
  on their own: suppress the sketch, or delete the line.

A suppressed node's row is dimmed, with a switch's mark and the word *suppressed*; a node off with one is dimmed less,
with a dashed mark and the name of the node that was suppressed (*off with boss*). The view's bar says how many are
off ("1 node suppressed, 2 off with it"): press it to select each suppressed node in turn. Selected, a node that is off
shows the model without it. Nothing that is off is listed as a problem, but every export says which nodes were
suppressed, and the C# export leaves them out with a comment saying so.

What a selector remembers is never overwritten while a step above it is off, so switching the step back on doesn't
change which edges a fillet rounds. If a selector warns that what it selects has changed while a step above is off,
its advice names that step: **Remember this selection, of the model without pin** still remembers if you mean it,
and switching the step back on then warns. Suppressing and switching back on are each one undo step, and cost nothing to work
out: the model without the step is what the step was given.

## Duplicating a node

**Ctrl+D** (**Cmd+D** on a Mac), or **Duplicate the node** in the palette, puts a copy directly below the node, with
everything in its blocks. Nothing uses the copy: it's a branch off the original until you give it to a node.

Inside the copy, whatever referred to a node in the original refers to that node's copy: a loop's body to its own loop
and its own pass, a sketch's constraints and dimensions to its own lines, a selector to its own solid. Whatever
referred to a node outside still does. A named node's copy takes the next free number (`holes` becomes `holes2`). The
nodes of a group or a sketch keep their names, which belong to the group or sketch (`lid2.body`); the named nodes
inside an If or a loop share the names around them, so each takes its next free number too. A parameter's copy is a
parameter.

## Cut, copy and paste

**Ctrl+C** (**Cmd+C** on a Mac) copies the selected node, with everything in its blocks; **Ctrl+X** copies it and then
deletes it, as **Delete** would (asked first if others use it); **Ctrl+V** pastes a copy after the selected node. A
paste is a duplicate made somewhere else: every node in it is new, whatever referred to a node inside it refers to
that node's copy, and nothing uses it until you give it to a node. A name free where it lands is kept, so a node cut
and pasted keeps its name; a name already taken there takes its next free number. These keys are the node's only
when the node list has the focus: in a text box, the palette, the chat panel or the inspector, or in text you've
selected (an error, to paste into a bug report), they cut, copy and paste text as they do everywhere else.

What the copy used from outside it stays where it can still be seen from its new place. What can't be seen there (a
node below it, a node inside another's block, or, pasted into another graph you've opened since, a node that isn't in
it) is taken away, and Swarf says so: "1 input is missing, as what it used can't be seen where it was pasted: box2's
height." That input then says what it needs, never using a default in its place. So is a reference that would mean
something else where the copy lands: from inside an If or a loop, the If or the loop means what its block works on,
and from outside it, its result, so a node pasted out of the If it worked inside, or into the loop it used, loses that
input rather than quietly working on something else.

A copied call of a function calls the same function where it is pasted. Pasted into another graph that has no function
of that name, the function comes with it; if that graph has the very same function, the call uses it; and if it has a
different function under the same name, the copied one comes too, under a free name ("Hole2"), and Swarf says so.

## Moving nodes

Select a node and press **Alt+Up** or **Alt+Down** (**Option** on a Mac) to move it within its block. If it's part of
a **run** (nodes joined by the rail, each working on the one before), the **whole run** moves with it, head and tail,
in its order: what you see as one thing moves as one thing, whichever of its nodes you move it by. Swarf says so:
"Moved 3 nodes, the whole run eased is in: plate, eased, softened. To move eased without its run: Ctrl+Shift with the
arrows or as you drag moves it as it is; Shift splices it."

A move never changes what any node uses: every input stays as it was. A node can't sit above what it uses, so what
has to move with it comes too: going up, it collects the nodes it uses as it passes them; going down, it pushes along
the nodes that use it. The rail is only a picture of which nodes work on the one before: put a node between two that
it joins (alone, as it is: below), and the rail between them goes while the lower node's input stays what it was, now
named in its row.

What counts as the run is exactly what the rail joins, inside the node's own block. A Number between two steps breaks
it, as the rail shows, and so does a second node working on the same one as the first. Inside a group, a loop or an
If, a run is that block's own: the node holding the block stays where it is.

A step that meets another run passes the whole of it, so moving never leaves another run split on the way, unless
part of that run is what yours needs above it (or needs yours below it); then it passes only the node in its way.

**To move one node without its run**, there are two ways. Add **Ctrl+Shift** (**Cmd+Shift** on a Mac) to the arrows,
or hold it while dragging, to move the node **as it is**: nothing is re-linked, so the run it leaves may be split,
its rail broken where the node was, while every input stays as it was. Or **splice** it, with **Shift** (below), so
the chain closes behind it.

What a block gives is its last node (an If's branch, a loop's body, a function), its last shape (a group), or its
items in order (a list). A move that changes that asks first, naming it: "Move box2? test's then branch will give
eased instead." Moving a run, it names the run: "Move 2 nodes, the whole run eased is in (plate, eased)? …"

**Splicing.** Add **Shift** (**Alt+Shift+Up** and **Alt+Shift+Down**) to **splice** the node instead: take it alone
out of its run and its chain, and put it into the chain where it lands. Taken out, what used it is handed what it worked on, as deleting
it would; put in, it works on the node before its new place, and takes that node's place for everything below it, as
adding it there would. Swarf asks first, naming every input that changes:

> Splice fillet1? fillet1 will round plate; cut1 will cut from fillet1.

Tick **Don't ask again** if you'd rather it didn't, and **Ask again before surprises** in the palette turns the question
back on; then what changed is said afterwards instead, in the same words: "Spliced fillet1: fillet1 now rounds plate;
cut1 now cuts from fillet1." Inside an If or a loop, a node that works on what the block works on is said to: "e2 will
bevel what test works on (plate)", never just "test", which outside the If means its output.

Only a node that carries a shape on (a Fillet, a Move, a Cut, an Extrude that joins) can be spliced; a Box or a Number
has nothing to hand on, and Swarf says so. Nor can a node be spliced where nothing above it gives what it works on.
And a Fillet whose edges are an Edges node's can't be spliced either, since the Edges node says which solid those
edges are of: "fillet1 can't be spliced: its edges come from edges1, and edges1 says which solid they are of. To work
on another solid, change edges1's Of." Do that, in the Edges node's inspector, or move the Fillet without Shift.

You can also **drag** a node, and it pushes its way through the graph as you go: the nodes it passes slide the other
way, and whatever has to come with it comes along, so what you see is what you'll get when you let go. Grab any row of
a run and the **whole run lifts** and moves together; the legend under the graph says "holding the whole run of 3",
and names the keys that take the node alone instead.
It takes a little push to get past each node. While you drag, the nodes it's related to are tinted: **blue** for what
else it uses, **green** for what uses it, fainter when that's through other nodes. A block whose result would change turns **amber**, and Swarf asks about it when you let go. If it can't
go further, the node in the way turns red and a note at the bottom says why.

- **Into a block:** pushing past an expanded node takes it inside. To go into a collapsed one, move the pointer over
  the output column and hold it there for a moment: it opens, and the next push goes in. If you go past instead, it
  closes again.
- **Out of a block:** keep pushing at its first or last node.
- **Changed your mind?** Push back the way you came and everything you collected or pushed along goes back where it
  was. Let go on the **Cancel** strip at the graph's left edge, or press **Esc**, and nothing moves.
- **Near the top or bottom,** the graph scrolls, and it keeps two rows in sight beyond what you're holding.
- **Long runs fold** while you drag, to their first and last nodes and a row saying how many are between, so what you
  hold stays small. The legend under the graph says what each colour means.

Hold **Shift** while dragging (you can press or let go of it at any point) to take the node you grabbed out of its run
on its own and splice it where you let go: only its row stays lifted, the rest of the run drops back into place, the
nodes whose input would change turn **amber**, and Swarf asks about them when you let go. Hold **Ctrl+Shift**
(**Cmd+Shift**) instead to take the node alone as it is, nothing re-linked. Let go and the whole run lifts again.

**Alt+Right** moves a node, with its run, into the block of the node above the run, at the end, and **Alt+Left** moves
it out of its block, to just after the node that held it; nodes that use it in that block come out after it. Add **Shift** to splice it
in or out instead, or use **Ctrl+Shift+Right** and **Ctrl+Shift+Left** to take the node in or out alone, as it is. References keep working: a node moved into a group is reached from outside as `group.node` (Swarf
names it, if it had no name), one moved into a list as `list[2]`, and moving it out makes them plain again. Inside an
If or a loop there's no way to reach a node from outside, so a plain move that would leave a node outside unable to
reach it is refused, saying which; splice it in instead, and what used it is handed what it worked on.

No move ever leaves a node using something it can't see: a node below it, a node inside another's block, or a loop's
count outside that loop. Such a move is refused, saying why, whichever keys you use, and a file holding such a
reference is refused on opening.

## Several nodes at once

To tidy a model, select several steps and act on them together. **Ctrl+click** (**Cmd+click** on a Mac) a row to add
it to the selection, or to take it out; **Shift+click** selects every row from the one you clicked first to this one;
**Shift+Up** and **Shift+Down** do the same from the keyboard; and **Ctrl+A** (**Cmd+A**) selects every node in the
block, or every top node. **Esc** keeps only one again, as does a plain click on any row; a further **Esc** lets go of
that one too, leaving nothing selected (the view then shows the last node, and an export takes the model).

Nodes selected together are side by side in one block, or all at the top, as everything below works on neighbours: a
Ctrl+click or Shift+click on a node inside another block starts a new selection there, and Swarf says so. One of them,
the one you clicked last, is the one the view shows and the inspector edits, exactly as when one is selected; its row
is outlined, and the inspector says how many are selected and which, with buttons for what acts on them all. The view's
status line says how many too.

- **Delete** deletes them all, asking once if anything else uses them. What each hands on is worked out for them all
  together: delete a Fillet and the Cut after it, and what used the Cut is handed the solid the Fillet worked on, never
  the Fillet.
- **Ctrl+E** suppresses them all if any is on, and otherwise switches them all back on.
- **Ctrl+D** copies them together below the last of them: what they used of each other, their copies use of each other,
  so a copy of a plate and its Fillet is a plate and a Fillet of that plate. **Ctrl+C** and **Ctrl+X** copy or cut them
  all, and **Ctrl+V** pastes them together, here or into another graph, below the last of those selected there.
- **Dragging** any of them moves them all, each with its run (with **Ctrl+Shift**, as they are); nodes that aren't side
  by side are first gathered round the one you grabbed, bringing along what must come with them. **Alt+Up** and the
  other move keys move them while they're side by side. A splice takes one node, so with several selected it's refused,
  saying so.

- **Ctrl+G** (**Cmd+G**) puts them in a new group in their place, and **Ctrl+Shift+G** takes a group's nodes out again
  ([putting nodes in a group](/swarf/concepts/names-and-groups/#putting-nodes-in-a-group-and-taking-them-out)).
- A **value they all share**, such as three Boxes' Height, is shown once in the inspector, *mixed* where they differ, and
  a figure typed there is written to them all.

Each of these is one step: one **Ctrl+Z** puts them all back. Naming (**F2**), drawing in a sketch and expanding act on
the one the view shows, as do the inspector's other values.

## Names and references

Any node can have a **name**, such as `plate` or `boss`. Another node can then use that node's result by name, wherever
above it the node is. In the inspector, each input has a list of where it can come from: a value typed in, or any node
above it that gives the right kind of thing, with the node before marked by an arrow (↑). Inside an If or a loop, the
list also has what that node works on. In the bracket, a Join joins the boss, the node before it, to `plate`'s rounded
version, two nodes up.

The graph shows references by name, so renaming a node is safe: everything that uses it follows. If you refer to a node
further up that has no name, Swarf gives it one (`box1`), which you can change. The node directly before needs none:
the rail shows it. When nodes are written as text, by the
[command line](/swarf/reference/command-line/) or an assistant, a reference is written with an at sign: `@plate`.

A node can only use nodes **above** it. That keeps the graph free of loops, and means you can always read it from the top.
Hover over a node to see the nodes it uses and the nodes that use it light up; a node used by several shows a count, such
as `×3`.

## A node's result

Every node's result is kept. Select a node and the view shows the model **as it stood at that node**, so you can step
back through a design to see how it was made. The output column gives a short summary: a solid's volume, a sketch's
area, a number with its unit. The inspector gives the result's properties in full: for a solid, its volume, surface
area, size, how many separate solids it is (a part that looks like one but is several pieces that don't touch prints
as loose pieces), and its faces, edges and vertices.

The graph's result is its **last node's**. What you export for printing is **the model**: the last node that makes a
part (an imported mesh counts), which is the last node unless the graph ends in a sketch begun for the next feature, a
plane or a number. Select another solid node to export that instead.

## Errors and warnings on nodes

A node that fails shows its **error** in red in its output column, in plain words: a fillet too large for its edges says
so, naming them, with what to try and Kerf's own words (the most that fits) beneath, in the inspector or on hover. Nodes that depend on it don't run; they say what they wait on, by name ("Not
run: waits on round"), in a quieter grey, with **Go to round** in the inspector, so the red node is the one to fix.
The count at the left of the view's status line ("1 error", "No problems") opens the list of every problem.

A node that worked but deserves a look shows a **warning** in amber: a selector that now picks something quite
different, say, or a join that didn't touch what it joined. The result is there, but Swarf won't let it pass quietly.
[Errors and warnings](/swarf/concepts/errors-and-warnings/) says what each kind means and what to do.
