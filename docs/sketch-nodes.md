# Sketches as nodes: a plan

*Written 18 November 2026, for release 0.2.0's "Sketch" (release-0.2.0.md, owner, 17 November 2026). Approved by the
owner the same day (#121), with all five recommendations below. It reverses part of 0.1's one-node design
([constrained-sketches.md](constrained-sketches.md)): a sketch keeps its drawing as nodes, not text.*

## What's agreed

From release-0.2.0.md:

- **A Sketch** (renamed from Constrained sketch; the id stays `sketch.constrained`) holds its drawing as nodes, in three
  blocks: **dimensions** (what the maker types and names), **geometry** (points, lines, arcs, circles, each with its
  drawn position) and **constraints**. It solves them together and gives each node its solved value. Selecting one
  marks it in the view.
- Number and Calculate nodes may go in a sketch; shapes and flow can't. Constraints and dimensions can't leave a sketch,
  and aren't offered outside one.
- **A new sketch starts collapsed**, filled by drawing in the view. Collapsed, it says what's inside: "6 lines, 2 arcs,
  14 constraints, 3 dimensions · fully constrained".
- **It replaces the construction nodes:** Rectangle, Rounded rectangle, Circle, Polygon, Slot, and the outline's Line,
  Line to, Arc to, Radius arc to, Tangent arc to and Close go. Helix, Text and the operations on sketches stay.
  **Starter sketches** in the palette, each fully constrained with its sizes as dimension nodes: a rectangle, a circle,
  a polygon, a slot, a rounded rectangle. Sketch mode has the same tools.
- **Assistants and the command line** can write a sketch as nodes, or as the text form, which becomes nodes.
- A plan first, then about four pull requests.

## The nodes

A rectangle, collapsed and then opened:

```
3  ▸ base   Sketch: 4 lines, 10 constraints, 2 dimensions · fully constrained      sketch, 800 mm²

3  ▾ base   Sketch on XY                                                            sketch, 800 mm²
     dimensions
       width     Number: 40 mm                                                      40 mm
       height    Number: 20 mm                                                      20 mm
     geometry
       bottom    Line: (0, 0) to (40, 0)                                            40 mm long
       right     Line: (40, 0) to (40, 20)                                          20 mm long
       top       Line: (40, 20) to (0, 20)                                          40 mm long
       left      Line: (0, 20) to (0, 0)                                            20 mm long
     constraints
                 Coincident: bottom.end, right.start                                holds
                 …
                 Horizontal: bottom                                                 holds
                 Fix: bottom.start                                                  holds
                 Length: bottom = width                                             40 mm
                 Length: left = height                                              20 mm
```

- **Geometry nodes**: Point, Line, Circle and Arc (`sketch.point`, `sketch.line`, `sketch.circle`, `sketch.arc`). Their
  arguments are where they were **drawn** (points in the sketch's XY, a radius) and whether they're construction. Their
  **result is where the solve put them**, as a group of named values: a line's `start`, `end` and `length`, a circle's
  `center` and `radius`, an arc's `center`, `start`, `end`, `radius` and `sweep`. Their points are reached as paths,
  `bottom.end`, as Kerf names them (Kerf's spelling, `center`, so the export and the text form match it). From outside
  the sketch they're values like any other: `base.bottom.length`.
- **Constraint nodes**: one for each of Kerf's relations (Coincident, On, Horizontal, Vertical, Parallel,
  Perpendicular, Collinear, Tangent, Equal, Concentric, Midpoint, Symmetric, Fix). Their arguments are references to
  geometry or its points. Their result says whether they hold. **A conflicting constraint is that node's error**, in
  Kerf's words, naming the others in the conflict, and a redundant one warns. So what's wrong is red where it is, not
  only on the sketch.
- **Dimension constraints** (Distance, Horizontal distance, Vertical distance, Length, Radius, Diameter, Angle, Sweep)
  are constraint nodes too, with a **value**: a number (`20 mm`), a dimension node (`width`), or anything outside the
  sketch it can see (`inputs.width`). Without a value it's **driven**: it measures. Its result is the measured value
  either way, so later nodes can use it. A label placed by hand in sketch mode is an argument of its own, as now.
- **Dimension nodes** are Number and Calculate nodes in the dimensions block: the sketch's own named sizes, typed by
  the maker, and the only nodes there. This is 0.1's design as it stands, minus the text. A dimension needs no
  dimension node: `Length: left = 20 mm` is one node. *Why not one node a dimension:* a dimension constraint refers to
  the geometry, which comes after the dimensions block, and no reference may name a node below it. Putting dimension
  constraints in the dimensions block would break that rule for sketches alone, and the graph's moves rely on it
  everywhere.
- **Names.** Geometry is named as it's drawn (`line1`, `arc2`, the starters' `bottom`, `left`), since constraints refer
  to it; the maker can rename any of it. Constraints aren't named unless something uses them. Kerf's ids are the nodes'
  ids, and messages name nodes as the graph does.
- **Inside, order doesn't matter.** A sketch solves as one, so moving a constraint or a line up or down within its
  block changes nothing. Geometry and constraint nodes can't leave the sketch, or move between its blocks; a Number
  can move in and out of the dimensions block, as anywhere.
- **The palette** offers, inside each block, what fits it: Number and Calculate in dimensions, geometry in geometry,
  constraints and dimensions in constraints. Outside a sketch, none of them.

## The solve

The evaluator works out a sketch node in four steps:

1. **The dimensions block** is worked out as any block is.
2. **The geometry and constraint nodes are read as data, not run:** their drawn positions, their references by id, and
   their values from the dimension nodes or from outside. They're built into one Kerf `ConstrainedSketch`.
3. **It's solved,** cached by those values as any node is (C12).
4. **Every node gets its result from the one solution:**
   - each geometry node, its solved values;
   - each constraint node, whether it holds, its measurement, its conflict or its redundancy;
   - the sketch node, its faces from `MakeRegions`, its points as vertices, and its state: fully constrained, or the
     degrees of freedom left and what's free (as a warning, as now).

A geometry node that's free says what's free in its output (muted, since the sketch already warns).

A failed solve is the sketch's error. Each conflicting constraint node is red with Kerf's message, and the geometry
shows where the solve stopped, in red in the view, never passed on. Anything else Kerf refuses (a line of no length,
an arc that can't be) is the error of the node it names.

**Saving:** the nodes, in file version 3 as they are, with each geometry node's drawn position. As now, an edit in sketch
mode writes the solved positions back as the drawn ones, so reopening solves to the same bits. The `drawing` argument
goes. 0.2 refuses 0.1's files, so nothing is migrated.

**C# export:** as now, the dimension nodes as locals, then the same `ConstrainedSketch` calls, one per geometry and
constraint node, solved, and `MakeRegions`.

## Sketch mode

Sketch mode edits nodes, not text:
- A line chain adds Line nodes, and Coincident and Horizontal or Vertical nodes as it infers them.
- A rectangle adds four lines and their constraints.
- Dimensioning adds a dimension node and its constraint.
- Delete removes nodes, with the constraints that refer to them.
- Dragging writes drawn positions.

Each action is one undo step (C15), as now.

**Selecting a node in the graph marks it in the view,** and selecting in the view selects its node in the graph (and
opens the sketch to show it), so the graph and the view are two ways into the same thing. The inspector's Sketch section
(entities, constraints with a ×) goes: the graph lists them, and a node's inspector gives its arguments.

## The text form

The drawing's text (`line bottom (0, 0) (40, 0)`, `coincident bottom.end right.start`, `length bottom = width`) stays
as a way to write a sketch. `Drawing` reads it into nodes and writes nodes back as it.
- The assistants' `sketch` tool shows a sketch as that text.
- `sketch_add` and the command line take it and add nodes.
- Assistants can also add geometry and constraint nodes one at a time, with `add`, into `4.geometry`.

The tools' names and the skill stay as they are, and the guide says which to use when.

## The order of work

Four pull requests, each after the one before is merged, each leaving `main` working:

1. **Nodes and the solve.**
   - The geometry, constraint and dimension operations; the sketch's three blocks; the evaluator's solve and each
     node's result; errors on the nodes they're about.
   - The collapsed summary; the moves and palette rules; the file; the C# export compiled and run.
   - The text form both ways; the examples; the view's marks from nodes.
   - Sketch mode keeps working by editing through the text form (nodes to text, the edit, text to nodes), so nothing
     breaks before the next pull request.
2. **Sketch mode on nodes.** Every tool, the selection and dragging edit nodes directly, and selecting is shared with
   the graph. The inspector's Sketch section goes.
3. **Starter sketches; the construction nodes go.** The five starters in the palette and as sketch mode's tools, and
   the Path decision below. Rectangle, Rounded rectangle, Circle, Polygon, Slot and the outline nodes are removed, and
   the examples, scenes and tests that use them are rewritten.
4. **The assistants and the guide.** The tools and skill on nodes; tutorials 2 and 3 (a link from a sketch, a
   constrained sketch) and the how-to pages that drew with construction nodes (sweep, loft, thicken); the reference;
   the changelog.

## Decided

*Settled* (owner, 18 November 2026): all five as recommended.

1. **Dimension values and dimension constraints as separate nodes** (above): a Number in the dimensions block, and
   `Length: bottom = width` in constraints, or a value written straight into the constraint. *Recommended,* as it
   keeps the agreed block order and the no-reference-below rule, and is 0.1's design without the text.
2. **Paths, once the outline nodes go.** Sweep's path is an outline (drawn with Line, Line to, Arc to and so on) or
   edges picked on a solid. Without the outline nodes, a pipe's path has to come from a sketch. *Recommended:* a
   sketch's open curves (not construction, enclosing nothing) stay in its result as edges, beside its faces, as its
   points already do. Sweep's path then takes a sketch, its open curves joined end to end.
   - A sketch whose curves enclose nothing at all is a path sketch: no warning, and its output says "path, 3 curves".
     *Changed, proposed* (fix/sketch-loud-fixes, 21 November 2026, for the owner's eye; C20; *settled*, owner, 6 December
     2026, conventions.md's triage, choice 8 (a), decision 2 holding for a path that is genuinely open): unless it looks meant to
     close and doesn't: curves that cross where neither ends, ends that nearly meet, or an end lying on another curve,
     which warn `swarf.sketch-no-face`, naming each. A path whose ends are far apart and that crosses and rests on
     nothing still says nothing.
   - One with faces *and* loose curves still warns, since that's most often a gap in an outline. Its loose curves are
     kept, so a path drawn beside a profile still works.
   - Helix stays, giving an outline as now.
3. **The polygon's count.** "A count" can't be a dimension: the number of sides is how many nodes there are, not
   something the solver can change. *Recommended:* the starter asks how many sides (6 by default) as it's added, and
   builds that many lines, all equal, corners on a construction circle whose radius is a dimension node. To change the
   count afterwards, add a new polygon.
4. **Sketch mode through the text form in part 1** (above), so that `main` never has a broken sketch mode, rather than
   parts 1 and 2 as one large pull request. *Recommended.*
5. **When C20 changes.** It gains an "as built" with part 1. Its constrained-sketch notes describe the one-node design,
   so they're kept under a dated note, as conventions.md does for the rename.

## As built

*Part 1, nodes and the solve (18 November 2026):*

- **The operations** are `geometry.point`, `geometry.line`, `geometry.circle` and `geometry.arc`; `constraint.coincident`
  and the rest of Kerf's relations; `dimension.length` and the rest of its dimensions. Prefixed by what they are, not
  `sketch.`, since `sketch.circle` was taken by the construction node (and the operations *on* sketches are
  `sketch.…`). Arguments are named for what they are: a line's `start` and `end`, a circle's `center` and `radius`,
  a constraint's `a` and `b` (or `point` and `curve`, `target` and `at`), a dimension's `value` and `label`.
- **`SketchNodes` (Core) is the text form both ways:** `Text` writes the geometry and constraint nodes as the drawing,
  geometry first, each block in its order, so line *n* is a known node; `WithText` reads a drawing into nodes, keeping
  the id of geometry of the same name and of a constraint that says the same thing, so an edit through the text
  changes only what it changes. Everything that used the drawing's text (the solve, the view's marks, sketch mode, the
  C# export, the assistants' sketch tools) now gets it from the nodes, and sketch mode writes back through `WithText`.
- **The solve:** the evaluator works out the dimensions block, then `SketchNodes.Evaluate`: the drawing written from the
  nodes, built, solved once. Each geometry node's result is a group of its solved values (a line's `start`, `end` and
  `length`; an arc's `center`, `start`, `end`, `radius` and `sweep`); each relation's is yes, shown as "holds"; each
  dimension's is what it measures. A conflict is the error of each constraint Kerf names, and the rest show they
  didn't run; a node that can't be written or built (a missing reference, a value of the wrong kind) is the error of
  that node, and the sketch's error names it.
- **Seeing:** a sketch's later blocks see its earlier ones (`Tree.Visible`), so a constraint can refer to geometry and
  dimensions, and `Moves.Invalid` keeps every sketch's blocks to what belongs in them, so no move takes geometry out
  or a box in. The palette offers, in each of a sketch's blocks, what fits it, and outside a sketch none of its nodes.
  A new sketch starts collapsed; its description counts what's in it.
- **Left for part 2** (done there, below): a dimension's value from outside the sketch directly, reaching a sketch's
  geometry from outside, and free geometry marked on its own node.

## Changed after part 1 (owner, 18 November 2026)

**No dimensions block, and no separate blocks at all.** Once a dimension could take its value from any number it can
see, the dimensions block only repeated what a dimension already does, and keeping geometry and constraints apart
would bring back a place for numbers. So a sketch has **one block**, `nodes`:

- its geometry, its constraints and dimensions, and any **Number** and **Calculate** nodes, in an order the
  no-reference-below rule keeps (drawing, then holding: sketch mode adds them so);
- a **named dimension** is one of the sketch's sizes (`width: length bottom = 40 mm` in the text form): other
  dimensions use it by name, and nodes after the sketch reach it with a dot (`base.width`);
- a dimension's value is typed, or a number it can see: a Number in the sketch, a named dimension, or one above the
  sketch (`inputs.width`). That replaces decision 1.

The owner also asked for **expressions anywhere a number goes**, in 0.2.0, which will replace Calculate (a plan
document of its own, after the Sketch work).

*Part 2 as built (18 November 2026):*

- **One block:** `SketchNodes.Nodes`; `Allowed` (the sketch's own nodes, Number and Calculate) is what the palette
  offers inside a sketch and what `Moves.SketchProblem` keeps it to; geometry and constraints still go nowhere else.
- **Two passes.** The evaluator runs a sketch's numbers as a block's, and its geometry and constraints wait for the
  solve. Before it, each dimension's value is found (`SketchNodes.Values`): followed through named dimensions to one
  with a value, then worked out as any argument is. A value from a driven dimension, or from a number worked out from
  the sketch's own solve, is that dimension's error, saying why, and the solve doesn't run: never a loop, never a
  guess. Numbers after the solve (a line's length halved) work as any node does.
- **From outside:** a sketch's result carries its named nodes' values (`SketchValue.Parts`), so a path steps into it
  as into a group: `base.width`, `base.bottom.length`.
- **What's free** is a `free` value of each geometry node's result, shown quietly in the output column ("50 mm long ·
  free: x, y"); the sketch still warns.
- **The text form** writes a value as the graph writes a reference from that dimension (`SketchText`, with `Scopes`),
  and reads it back the same way, so a sketch with values from outside still round-trips; the evaluator and the C#
  export name the values themselves.
- **Sketch mode edits nodes directly:** new shapes, constraints and dimensions are added as nodes (read from the text
  form's lines, the one parser); deleting, construction, dragging (positions) and placing a label change the nodes
  they're about. A dimension made in sketch mode is typed at what it measures, unnamed: the maker names it to use it.
- **Selection is shared:** what's selected in the view is selected in the graph (the sketch opened to show it), and
  selecting a sketch's node in the graph selects it in the view, staying in sketch mode; outside sketch mode the view
  shows the node's sketch with it marked, constraints too. The inspector's Sketch section is gone; its **Draw in the
  view** stays, on the sketch and on its nodes.
- **Not written to C#:** a number in a sketch worked out from its solve, which the export refuses, saying so.

*Part 3 as built, starters (18 November 2026):*

- **Starters** (`Starters`, Core): Rectangle, Circle, Polygon, Slot and Rounded rectangle as whole drawings, each fully
  constrained (tested: no warnings, the area worked out by hand, centred), centred by a construction point fixed at
  the origin and a symmetric constraint, sized by named dimensions (`width`, `height`, `diameter`, `radius`,
  `centres`). The palette has them outside sketches (`Commands.AddStarter`, one undo step; the sketch named for the
  shape); **Polygon** asks how many sides with a follow-up choice in the palette (6 first, so Enter takes it). The
  assistants add them by name with their sizes as arguments (`add Slot centres=30 mm`), and `operations` lists them.
- **Sketch mode's tools** get the shapes too: Polygon (G: centre, corner; six sides), Slot (O: two centres, then the
  radius) and Rounded rectangle (U: two corners, the corners a fifth of the short side), held in shape but not placed
  or sized, drawn by the same code as the starters (`Starters.Lines`).
- **The construction nodes are gone:** Rectangle, Rounded rectangle, Circle, Polygon, Slot, and the outline's Line, Line
  to, Arc to, Radius arc to, Tangent arc to and Close. Helix stays, giving an outline; Regions stays. The examples, the
  how-to scenes and the showcase's recorded conversation use starters and drawings instead; 0.2's saved test files are
  written again.
- **Paths** (decision 2): `Drawing.Loose` finds the lines and arcs that enclose nothing, from the drawing alone (ends
  joined by coincident, on, or drawn in the same place; then those with an end joined to nothing taken away, again and
  again), so the C# export makes the same sketch. They stay in the result as edges; a sketch of nothing else is a path
  (its summary says *path, 3 curves*, with no warning, unless it looks meant to close: decision 2's change, settled 6 December 2026),
  beside faces they're kept and Kerf's warning stands. Sweep's
  path takes a sketch, following its open curves (`Paths.LooseOf`); sketch Booleans and rounded corners refuse open
  curves, saying so, and extruding a path says it has no faces.

*Part 4 as built, the assistants and the guide (18 November 2026):* most of the guide moved into part 3, since removing
the construction nodes would otherwise have left pages and links wrong. What's left:

- **The assistants see a sketch as the graph shows it:** `show` and `describe` give a sketch's line as its length, an arc
  its radius and sweep, a constraint as holding (`NodeText.Output` with the node's operation), and a sketch whose
  dimension uses a number from outside it is described as the graph writes it (`SketchText`), not "a drawing it can't
  write", which the graph panel showed too. A starter's size is set by its address, `set outline.centres value=@length`.
- **Tutorial 3** no longer removes a constraint with the inspector's × (gone in part 2): the constraint is selected in
  the graph and deleted there.

*The solve from the nodes (format 4's S1, [format-4.md](format-4.md) D11, 20 November 2026):* parts 1 and 2 solved a
sketch by writing its nodes as the text form and reading that back for Kerf. Now `SketchInput` reads the nodes once,
for the solver: each entity where it was drawn, each reference, each dimension's value as typed with its unit or the
name of the number it takes, in the block's order, so a sketch solves the same way every time. The solve
(`SketchNodes.Evaluate`), sketch mode's view and Kerf's ids are built from it, and the text form is written from the
same reading, so the text and the solve can't describe different sketches. The text form is still what the tools,
the command line and the view's marks read and write; a name it can't carry (a space, `#`, `=`, `:` or a bracket in an
entity's name) is the error of its node, as it was, now saying why. Every sketch here, and every starter, example and
kept file's, was solved both ways and agreed to the last bit; those solves are kept as the expected values
(`SketchSolveTests`). On the way, reading text back gave a constraint its old id too late, so a dimension taking its
value from a named dimension referred to an id no node had; it's given as each line is read.

*What a Sketch takes (format 4's F11, [format-4.md](format-4.md) D11, 20 November 2026, with its review):* a sketch has
a `plane` and an **origin**, the point (0, 0) on that plane, which no node is. Its constraints name it `origin` in the
text form (`coincident c.center origin`); in the file it is an argument of its own, `{"sketch": "origin"}`, not a
reference to any node, so nothing that walks references counts it, and a copy carries it as it is (its form leaves
room for the sketch's own X and Y axes, `{"sketch": "x"}` and `{"sketch": "y"}`, not built). Nothing in a sketch may
be called `origin`. The starters hold themselves to it with `coincident`, Rectangle, Slot and Rounded rectangle by
their construction point `centre`; a click on the origin in sketch mode does the same. A sketch's named points read
from outside it (`base.bottom.end`) are where they are in the model, its plane applied; its sizes are what they are;
inside it, everything is in its own XY, as above. A new sketch starts empty, and a starter chosen while a sketch is open
is drawn into it.

*Model edges (format 4's F11b, [format-4.md](format-4.md) D11, 21 November 2026):* a sketch's block may hold
`geometry.model-edge` nodes, each holding `of`, a selector of one edge of a shape before the sketch, and where that edge
was when the sketch was last drawn, as the drawn geometry's nodes store where they were drawn: a line's `start` and
`end`; a circle's `center` and `radius`; an arc's `center`, `start` and `end` (its radius is the centre's distance from
its start). The
evaluator works the selector out where it is written and projects its edge onto the sketch's plane; the reading of the
nodes (`SketchInput`) gives it to the solve as a fixed line, circle or arc, Kerf's reference geometry, by its name, so
constraints and dimensions refer to it and its points as to any entity's. A line's `start` is the end that keeps it
running within a quarter turn of the way it ran from its stored `start` to its stored `end`, or, with nothing stored,
its end with the smaller x (the smaller y where it is upright), whichever way the model's edge runs; turned more than
45° it warns that its ends may have changed places, and that anything held to or measured from it may now be at its
other end or on its other side; turned by more than 135° it can't tell at all (a turn of 150° looks
like one of 30° the other way, a half turn like none), and Kerf 0.9.0 gives nothing that could (D11). Where it was is
half of the sketch's snapshot, written only with the drawing's positions, of one moment, by one function
(`SketchNodes.WithPositions`). An edit reaches it by one of two paths: every edit that writes a stored position on
purpose goes through `SketchCommands.Redrawn`, which brings the whole snapshot up to date first; and under every edit,
`SketchCommands.InStep` (from `Commands.Edit`) does the same for an edit that wrote a sketch's positions any other way
(a node of it duplicated, pasted, moved or added from the palette), laying what the edit changed over the snapshot
brought up to date. A sketch whose model edges have no place stored at all (a file written by an assistant, by hand or
by Swarf's own tools) owes its snapshot, and is filled at the first evaluation in which it solves, as a selector's
`expect` is, both halves together; until then it warns that its model edges have no remembered place
(`swarf.model-edges-not-remembered`; D11). Where a model edge is now somewhere else than the snapshot has it, the sketch follows it there step
by step, as it follows a drag, its dimensions' values going evenly with it from what the drawing gives them to what they
now are (one change, one path), each step's solve started where the steps before predict (but what Kerf reports free,
which starts where the last step left it), and says what it met on the
way that might be wrong (a side gone across, a part turned over on an unbroken path); where it can't get there, the
sketch has no answer, which is its error (`SketchFollow`; C20).
It is no part of
the faces, never construction, and never moved, trimmed, extended or filleted.
The text form writes `model-edge edge1` and keeps it by name; it can't make one, as the edge is the graph's selector.
Sketch mode makes one with Model edge (N), a click on an edge of the model shown behind the sketch.
