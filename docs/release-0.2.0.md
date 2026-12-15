# Plan: Swarf 0.2.0

*Released as 0.11.0 (owner, 12 December 2026): Swarf's version follows Kerf's from 0.11, so 0.2.0 is never released.*

*First written 17 November 2026, at the owner's request, as 0.1.0 went to its own branch. More will be added as it's
decided.*

## Where things are

- **`main` is 0.2.0.** `release/0.1` holds 0.1.x and takes fixes only. Fixes are merged there first, then the release
  branch is merged into `main` (CLAUDE.md).
- 0.1.0 itself is waiting on the certificates, then rc.3 and the tag ([release-0.1.0.md](release-0.1.0.md)).

## Exploring a large graph (owner, 17 November 2026)

A model with many groups, lists, ifs and loops is hard to find your way around: every block is always open, and
clicking a group's node shows the node above it. C8 records the decisions.

### Decided

1. **Collapse and expand** a node's blocks. A graph **opens with every node collapsed**. The folding isn't saved in the
   `.swarf` file (remembering it may come later).
2. **"Object" becomes "Group"** in the app and the guide. The id in files stays `value.object`.
3. **What a parent node shows:**
   - **if and switch:** the result of the branch taken;
   - **loops:** the result of the last pass;
   - **lists:** all the items together, each where it is;
   - **groups:** a setting, **Shows: its last shape** (the default) **or all its shapes**.

   The setting changes only what's shown and exported, not the group's value (it may affect values later).
   *Changed* (owner, 18 November 2026): the setting goes, and a group's **shape** is its last node that makes one,
   used wherever a shape goes (see "A group is its shape", below).
4. **Export what's shown:** exporting the selected node writes what the view shows for it, including a list's or a
   group's shapes together.

### The work: three pull requests

1. **Collapsing** (the graph panel):
   - an arrow on each node with blocks, which collapses or expands all of its blocks;
   - **Collapse all** and **Expand all** in the palette;
   - everything starts collapsed when a graph is opened, made new or loaded as an example;
   - a node added with blocks starts expanded, since you're about to fill it.

   Nodes also expand to show you a node inside, whenever something goes to one:
   - a pick in the view, or the node picker;
   - an error's node;
   - Claude selecting a node;
   - undo and redo.

   **Loud:** a collapsed node must still show what's inside it:
   - an error, which it already does through its own value (C8: a failure inside fails the owner). This needs checking
     for every kind of block, including a constrained sketch's dimensions;
   - a node still being worked out;
   - a node marked as the assistant's.

   The state lives in the app's state, beside the selection, so it isn't undone or saved. Tests are headless UI tests,
   and the guide's pages and scenes change where they show blocks. Most scenes should expand what they're showing.
2. **Groups and lists in the view:**
   - rename Object to Group, in the operation's name, the generated names (`group1`), the guide (the "Names and
     objects" page, with its old address sent to the new one), the assistant tools' descriptions and the skill;
   - the group's **Shows** setting, saved in the file as an argument, defaulting to the last shape so 0.1's graphs look
     as they did;
   - a list shows all its items together, and so does a group set to "all its shapes";
   - a list of groups uses each group's setting;
   - a list or group with no shapes falls back to the nearest shape above, as today, saying why;
   - the status line says what's shown ("List holes: 6 items");
   - no picking on a list or group shown whole: the view says to select an item, and a click selects that item's node;
   - export writes what's shown.

   The viewer currently shows one shape a node. It needs to show several, each keeping its own node, for hover and for
   picking in the third PR.
3. **Picking on an item,** only if the second PR shows it's needed: a pick on `holes[2]` writes a selector on
   `holes[2]`'s faces.

### Done

- **Collapsing** (#102, on main through #104).
- **The second pull request, in two:** the rename to Group (#105), then the Shows setting (#106) with lists and groups in the
  view and in export. A group showing its last shape shows that node's own shape, so it can still be picked on. Shapes
  shown together are each their own item in the view, keyed by their node, and a click on one selects that node. Export
  writes a Kerf part of them all (a sketch, if they're all sketches). Items no node stands behind (a loop's list) show
  every shape in them, a group's in its properties' order by name, since a group's value keeps no order.
- **A group is its shape** (owner, 18 November 2026, replacing the Shows setting): its last node that makes one (a
  solid, a sketch, or a list of them; numbers, yes-or-nos, offsets and selections don't count), as an If's result is
  the last node of its branch. The group's value carries it, so `@lid` or the node after the group gets the finished
  part, while `lid.wall` still reaches inside. One rule (`Flow.ShapeOf`, from the nodes, not their results) is shared
  by the evaluator, the view, the inspector and the C# export. A failed shape fails the group rather than an earlier
  shape standing in; a group with no shape (`inputs`) is fine until something wants a shape of it, which then says so.
  A function's call counts as making a shape. A group ending in a group has that one's shape. Several shapes together
  are a list. A file saved with the old setting loses it on opening, since it never changed a value.

## A graph of nodes (owner, 17 November 2026)

**Sheet is now graph, and row is now node,** in the code (`Graph`, `Node`, `NodeId`), the file format (version 3,
`"nodes"`) and everything a maker reads. 0.2 doesn't open 0.1's files: they're refused, saying so (C13 changed; 0.1's
own promise was changed before 0.1.0, #107). The guide's pages moved to the-graph and programs-in-the-graph, their old
addresses redirected. Conventions.md keeps its older text with the old words, under a dated note.

A group's block is called **nodes** (owner, 18 November 2026), in the file too (`"blocks": [{"name": "nodes", …}]`)
and in the assistants' addresses (`1.nodes.2`): "properties" suited it when groups were objects. File version 3 hasn't
been released, so nothing needs migrating. A group's *value* still has properties, its named nodes, reached with a dot.

## Asking first (owner, 17 November 2026)

Whatever a maker mightn't expect is asked first: a confirmation saying what will happen, with **Don't ask again**,
remembered in the preferences and able to be turned back on (a list of them in the palette). Reordering and moving
nodes are the first to use it.

## Reordering and moving nodes (owner, 17 November 2026)

No gesture can make the graph invalid: a named reference never ends up below what it names. Within that:

| Gesture | What happens to the graph |
| --- | --- |
| **Drag**, or **Alt+↑↓** (Option on a Mac) | Never changes, and carries: whatever must move with it comes too (what it uses moving up, what uses it moving down, and nodes joined to it by "the node above"). Into a group, they all go in. |
| **Shift+drag**, **Alt+Shift+↑↓** | Moves alone, re-linking on purpose: "the node above" follows the new order, asked about first, naming the nodes that would take a different input. (Until 18 November 2026, Shift refused instead and Ctrl/Cmd re-linked; see below.) |

A refused move says why, and which modifier would allow it.

**Into and out of blocks,** references always keep working, rewritten as needed: a node moved into a group is reached
from outside as `group.node` (named, if it wasn't, since a group's properties are its named nodes), moved out it's
plain again, and in a list it's `list[2]`, indexes kept right as items are reordered. Inside a group, a name can be
shadowed by one of the group's own, so references can start from **`parent`** (one level out) or **`root`** (the top
of the graph); the graph writes each reference in its shortest form that can't be mistaken, and both words are
reserved as names. *(Confirmed by the owner, 17 November 2026.)*

**Into an if's branch or a loop's body,** a node that's used from outside can't keep its references: there's no path in.
That's refused by default. With **Shift** (Ctrl/Cmd until 18 November 2026), and after a confirmation saying so, the nodes outside use the if's or the
loop's output instead.

The work, a pull request each: reordering within a block (the three modes, keys, the confirmation); dragging in the
graph panel; moving into and out of blocks (paths, parent and root, ifs and loops).

*As built, within a block:* `Moves.Step` works out a move and its outcome without changing anything. Keep accepts a
move only if every node uses exactly what it did and no named reference ends up where it can't see its target. Carry
treats a run of nodes joined by "the node above" as one unit, and moves the node's unit past the nearest unit it
doesn't need (up) or that doesn't need it (down), the ones in between coming along; a block's first node that takes
what the block starts from stays first. Re-link moves the node alone and reports whose input changed, for the
question. `Commands.MoveNode`, which moved without checking, is gone; the assistants' move re-links, and says whose
input changed.

*As built, dragging:* the graph panel tracks a drag by node id (pressing selects, which rebuilds the views), marks the
node whose place it would take, and on release hands the node, the index it should end at and the mode (Shift,
Ctrl/Cmd) to the same handling as the keys. `Moves.To` checks a Keep or Re-link drop where it ends; a carried drop
steps until it gets there or can't, and says where it stopped, as one undo step.

*As built, into and out of blocks:* every move, within a block or across one, now goes through `References.Rewrite`,
which resolves each reference to the node it really reaches (through groups' properties and lists' items) and writes
it again from where it now is; a reference from a node to its own owner (a block's running result) is left alone.
Then what each node uses is compared with references resolved, so a path counts as the node it reaches. A group's
value is its named nodes, reached by name, so moving into or out of a group keeps the graph; a list's value is its
items in order, and an if's or a loop's is its blocks' last nodes, so moving into or out of those (and reordering a
list's items) changes them, and needs Ctrl/Cmd. An unnamed node moved into a group that something outside uses is
named. `parent` and `root` in written references are the next pull request: references are stored by id, so moves
don't need them.

*As built, `parent` and `root`:* `Scopes` (State) holds the rule both ways. A name is the nearest the node can see;
`parent` looks it up from the group around (one name scope out, so an if or a loop doesn't count), `root` from the
outermost group. Writing tries the fewest words: the name, `parent.name`, `root.name`, then more `parent`s. The graph's
operation column, the inspector's sources and the assistants' descriptions write references that way; the assistants'
`@` text reads them back the same way. `parent` and `root` are refused as names. A reference that no written form
reaches (its node unnamed, or out of sight) is shown as before, by name or place.

*Carrying by default, and across blocks (owner, 17 November 2026):* the owner asked that dragging collect
dependencies going up and push dependants going down, into and out of blocks, "and see how it feels". So carrying is
now the plain gesture, and Shift moves the node alone (the old plain behaviour). `Moves.Into` takes a slot (a block
and a place in it, or the top). Across blocks, `Moves.Place` works in reading order: the nodes passed between the
node and the slot (each whole, not those holding either) are collected if the moving nodes use them, going up, or
pushed if they use the moving nodes, going down, with their runs joined by "the node above"; they all land together
at the slot, in order. Whether that keeps the graph isn't assumed: references are written again and checked as for
any move, and a carry that would change what a node uses is refused. Alt+Right and Alt+Left carry the same way.
Within one block, a drag still steps (as before). The graph panel offers every node and block start shown as a drop
place; where blocks end, sideways movement since the drag began picks the depth. The message names what came with
it.

## Names in the graph, and dragging by pushing (owner, 18 November 2026)

**Names are given in the graph,** in the node's row (double-click, F2 or Enter), not in the inspector, which keeps the
inspector for the settings that matter. A refused name says why in the row.

**Dragging becomes pushing.** The node, and what moves with it, move as you drag, and the nodes passed move the other
way, with a little resistance. While dragging, the nodes it's related to are highlighted: joined as "the node above"
(purple), what it uses by name (blue), what uses it by name (green), lighter when indirect, worked out for everything
moving, not just the node held. Agreed with the owner:

- No moving of the pointer (Avalonia can't, and the browser can't): once the chain fills the view, the dragged node
  stays put and the graph scrolls under it, pushing faster nearer the edge; a marker in the node shows where the pointer
  is from left to right.
- **Shift** moves the node alone, re-linking as needed, so Ctrl/Cmd is no longer needed for moving. What would change
  shows amber and is asked about on release; what can't be (a named reference below what it names) shows red, and
  the node won't drop there. The keys follow too: Alt+Shift+arrows move alone, re-linking, and the mode that refused
  instead (Keep) is gone, as moving alone with nothing to re-link isn't asked about.
- Into or past a node with blocks is chosen by where the pointer is from left to right; a collapsed node opens after a
  short pause on the "into" side, and closes again unless the node is dropped inside.
- Passing goes by runs joined by "the node above", not single nodes. Long chains fold to "n more nodes", keeping two
  nodes at each end, and the view keeps two free nodes in sight beyond each end.

The order: names; a spike (`spike/push-drag`) for the owner to try the feel and tune it; then the panel's rework, pushing,
long chains and the new Shift, a pull request each.

**After the spike** ([write-up](spikes/d-push-drag.md), owner, 18 November 2026): left and right decide into or past only
for a *collapsed* node; an open one is entered by height. Pushing back the way it came retraces, putting back what was
collected or pushed along. A strip down the left edge cancels (and Esc). Runs joined by "the node above" show a rail
always, join into one card while dragging, and fold their middle beyond four rows. The rework and pushing go in as one
pull request, since live movement without pushing would only be replaced; then runs and long chains; then the new
Shift.

## Sketch (owner, 17 November 2026)

A **Sketch** (renamed from Constrained sketch; the id stays `sketch.constrained`) holds its drawing as nodes, not text,
reversing the one-node design of 0.1 (C20): with folding, a sketch is one collapsed node until opened.

- **Three blocks:** **dimensions** first (what the maker types and names), then **geometry** (points, lines, arcs,
  circles, each with its drawn position), then **constraints**. The sketch solves them together and gives each its
  solved value; selecting one marks it in the view. Number and Calculate nodes may go in a sketch too, but no shapes
  and no flow. Constraints and dimensions can't leave a sketch, and aren't offered outside one.
- **A new sketch starts collapsed:** it's filled by drawing in the view, not in the graph. Collapsed, it says what's
  inside ("6 lines, 2 arcs, 14 constraints, 3 dimensions · fully constrained").
- **It replaces the construction nodes:** Rectangle, Rounded rectangle, Circle, Polygon, Slot and the outline's Line,
  Line to, Arc to, Radius arc to, Tangent arc to and Close go (0.1's files no longer open, so nothing needs them).
  Helix, Text and the operations on sketches (Union, Cut, Intersect, Offset, Move, Place, On face, Regions, Round
  corners) stay. **Starter sketches** in the palette, each fully constrained with its sizes as dimension nodes: a
  rectangle, a circle, a polygon (equal sides, corners on a construction circle, a count), a slot, a rounded
  rectangle; sketch mode has the same tools.
- **Assistants and the command line** can write a sketch as nodes or as the text form, which becomes nodes.

A plan document first (as constrained-sketches.md was; [sketch-nodes.md](sketch-nodes.md), 18 November 2026), then about four pull requests: nodes and the solve; sketch
mode editing them; starter sketches and the construction nodes' removal; the assistants and the guide (tutorials 2
and 3).

*Changed after part 1 (owner, 18 November 2026):* no separate blocks. A sketch has one block of its geometry,
constraints and dimensions, and any Number nodes (Calculate having gone with expressions); a named dimension is one of its sizes, and a
dimension's value is any number it can see (sketch-nodes.md).

## Expressions (owner, 18 November 2026)

**An expression anywhere a number goes:** `width / 2`, `inputs.length - 2 * wall`, in any number parameter and a
dimension's value, so a Number node can hold a calculation and Calculate goes, with Compare, And, Or and Not (conditions are
expressions too, and a Yes or no node names one). Kept
as a tree of calls with references by id, written and read as text as references are; units checked, loudly. In 0.2.0,
so no 0.2 file is ever saved with a Calculate node. Expressions over geometry (edges, faces) are for later, with the
syntax designed so they can come. A plan document first, after the Sketch work ([expressions.md](expressions.md), 18
November 2026).

## Order

1. The rename (graph and node).
2. Reordering within a block; dragging; moving into and out of blocks.
3. Sketch.

## The way to 0.2.0 (owner, 18 November 2026)

After the expressions and the later list, in this order:

1. **The viewer:** orthographic views; double-click to face a surface; camera history; dark theme colours.
2. **Picking and seeing:** section boxes; focusing on one body among several; exploded views.
3. **Trimming the evaluator's cache** (#132).
4. **The VS Code extension:** planned in [vscode-extension.md](vscode-extension.md).

Then the 0.2.0 release. **Assemblies** come soon after 1.0, once one part is right (owner, 4 December 2026; once
0.3.0's big feature): planned in [assemblies.md](assemblies.md).

*Done so far:* orthographic views (**5**, or the toggle under the view): the camera keeps what's at the pivot, or the
scene's middle, the same size as it changes; zooming changes the scale and slides the eye sideways, so the point
under the cursor stays put; lines of sight are parallel and start before the scene, which is all drawn, wherever the
eye is.

Double-click to face a surface: the viewer session tells a double-click from two clicks itself (400 ms, within a few
pixels, no modifier keys), so every head has it. The first click picks as usual; the second turns the view along the
surface's normal where it was clicked (interpolated from the mesh's normals, so a curved face is faced square at that
point, and on the side it was seen from), with that point in the middle, the zoom kept and the point the pivot.

Camera history: **[** and **]**, the palette's Previous view and Next view, and a mouse's back and forward buttons on
the desktop. The session keeps the view as it stood before each change (an orbit or a pan once it moves, a run of wheel
steps less than 600 ms apart, any move to a pose: a fit, the view cube, facing a surface), up to 50; going back keeps
where it left for going forward, and a new change forgets those, as a browser does. A pick isn't a change. The
browser's mouse buttons are left alone for now, since the page's own back would leave the app.

Dark theme colours: everything the viewer draws comes from the theme (`Tokens.ViewerColours`). New `ViewerColours`
for a toolbar or list button and the text on a hovered one; the pivot, a section's caps and hatching, a Boolean's
ghosted tool (Error, UsedBy, Uses) and a sketch's conflicts and warnings (Error, Warning) themed; a theme change redraws
a sketch's marks and re-tints the ghost. Tested: no colour in the dark theme is left at the light theme's, and text and
lines meet a contrast ratio on what they're drawn on (4.5 for text) in both themes.

Section boxes, focus and exploded views (picking-and-seeing.md, parts 1 to 3, "As built" there): step 2 is done.

## Before the tag

Checks GitHub's CI made that the Mac makes while CI is away (each on the commit to be tagged):

- **The trimmed browser builds** (4 December 2026): `tools/trim-check/check.sh --aot`, then
  `tools/trim-check/check.sh --aot --threads`. Each publishes the web app and the VS Code viewer trimmed and compiled
  ahead of time, as the deploy does, failing on any trim warning, then runs the trim probe under Node: whose fault an
  exception is, as the trimmed build answers it (C10). The trimmed publish failed from 1 December to 4 December
  (IL2026, `StackFrame.GetMethod` in `KerfFaults`) and nothing said so, as CI was away; the guide's pictures and the
  web deploy both need it.

## Later, not yet planned

- ~~Remembering the folding for each graph.~~ *Done* (18 November 2026): in the maker's preferences (a file on the
  desktop, local storage in the browser), as one list of expanded nodes' ids, the most recent first and at most 500.
  Node ids are random and never shared between graphs, so the list needs no idea of which file is which; a graph opens
  with those of its nodes that are in it, and a graph not seen before opens collapsed. Examples are made afresh, so
  they always open collapsed.
- ~~A group's setting changing its value: a group set to its last shape usable as a solid.~~ *Done otherwise* (18
  November 2026): the setting went, and every group is its shape.
