---
name: swarf
description: Build and edit Swarf CAD graphs (.swarf files) with the swarf command line, so a maker can open them in Swarf and carry on by hand. Use when asked to design or change a part, plate, bracket, enclosure or other model in Swarf, or to work on a .swarf file.
---

# Swarf

Swarf is a CAD application for makers, over Kerf (the C# port of build123d). A design is a **graph**: nodes, each one
operation (a box, a fillet, a cut, a sketch, a loop) with its arguments and its result. You build and edit graphs with
the `swarf` command line; the maker opens the same file in Swarf, sees your nodes marked as yours, and edits on.

**Never edit a .swarf file's JSON by hand.** Use `swarf`: it checks every value, works out every node, says what went
wrong in words, and keeps the file one Swarf will open.

## The habit

1. `swarf show FILE` to see the graph (or `swarf new FILE` to start one).
2. `swarf ops [words]` for the operations and their parameters (units, defaults, choices). Don't guess parameter names.
3. Add or change a few nodes (`add`, `set`, `name`, `move`, `delete`, `duplicate`, `suppress`, `remember`). Each
   command prints the node's result, **every other input it changed**, and the graph's errors and warnings.
4. **Look at what you made**: `swarf render FILE --out shot.png` (and `--view top|front|right`), then read the picture.
   Check sizes and volumes with `swarf describe FILE NODE`. Fix anything wrong before going on.
5. `swarf check FILE` at the end: no errors, no warnings you haven't explained to the maker.
6. For a design of several parts (a list's items: a box and its lid, a bolt in its hole), `swarf fit-check FILE`:
   which pairs overlap (the volume shared), touch, or come closer than the least gap the maker wants between parts
   (0.2 mm to start; `gap=0.3mm` for one check, `bodies=lid,box` for some pairs). A thread in its tapped hole and a nut
   in its trap are said as their own fit. A pair not checked is said: never take it as clear. It reads only.

7. When the maker asks how far a figure can be trusted: `describe` says how sure Kerf is of the shape (exact, proved, measured but not
   proved, not known), and `swarf how-sure FILE NODE` has it look closely and prove what it can. `swarf export … --proof require` writes a file only
   if the model is proved. Say no more than it says: measured isn't proved, and not known by itself isn't wrong. WRONG, or a warning it names, comes
   first. `how-sure` exits with 2 where the check finds a fault, and 3 where it gives no answer.

An ERROR or WARNING is never noise: read it, and fix the cause (a smaller fillet, a different order, the right node).
Each gives its code in brackets, then `Try:` (what to do), `Where:` (the edges or faces by their number, as
`.Numbered(…)` counts them, and where they are) and `Kerf:` (Kerf's own words, which can say more, such as the most a
fillet can be). `check` lists each failure once, at its root, with what waits on it under it: the nodes not run until it's
fixed, and a loop, an if, a group or a function's call that failed only because of it. Fix the failure, not them.
Watch the volumes too: a cut whose tool misses the shape warns, but a cut of the wrong shape (a cylinder instead of the
plate) is only visible as a volume that's suddenly far too small. `swarf show` names every input of every node (a node
with no name by its place, `node 3`), so check each node works on what you meant.

## The graph

- **Nodes run top to bottom.** A new node is given **the node before it** as what it works on (its shape, its sketch,
  the solid a fillet's edges are selected of), unless you give that input: a box, then a fillet, then a cut is a chain.
  So add nodes in the order you'd build the part. If the node before doesn't give what it takes (a Number, a selector
  node), the nearest node above that does is used. (A Fillet, a Chamfer, a Shell or a Draft added straight after an
  Edges or a Faces node takes that node as its edges or faces, and works on the solid that node selects of.)
- **A Join, Cut or Intersect leads from its tool.** With nothing given, its tool is the node before it and its target
  the nearest solid above it that the tool wasn't made from: the body, then the tool, then `Cut`. Give only
  `tool=@bore` and the target is found the same way. Give both when in doubt, and read them back in the reply.
- **Every input is a reference to a node, kept by the node, not its place.** No node comes to use something else by
  where it sits. Three edits change other nodes' inputs on purpose, and **the reply lists every one**:
  - **`add` of a step that carries a shape on** (a Fillet, a Move, a Cut, an Extrude that joins) takes that shape's
    place for every node below it in its block: `Now using something different (2 inputs): 5 (boss)'s plane was
    faces(@plate: .GroupBy(Axis.Z).Last()), is faces(@fillet1: .GroupBy(Axis.Z).Last()); …`. That is usually what you
    want of a step added early. `swarf set` back any you meant to keep. `Nothing uses 3 (pin).` says a new node in the
    middle is waiting for its next step.
  - **`delete`** hands a node's users what it worked on (a deleted Fillet's solid, a deleted Cut's target) where it has
    that and it fits, and leaves every other input that used it missing: `Left missing (1 input): 2 (pin)'s diameter was
    size.` A missing input never falls back to a default: it fails (`Diameter needs a length: size was deleted.`) until
    you `swarf set` it. Nothing is asked.
  - **The last node of a block is its owner's result** (an if's branch, a loop's body, a function, a group's shape),
    so adding, deleting, duplicating or moving it says what the owner now gives.
- **`move`** (up, down, in, out) **never changes an input**: what the node uses comes up with it and what uses it goes
  down with it, and the reply says `No input changed. Moved with it: …`. It moves the one node named; the app's own
  moves (a drag, Alt+arrows) take the whole run of joined steps the node is in, so a maker may see a run move whole. A move that can't keep every input (into an
  if or a loop, past what it uses) is refused, saying why. To change what a node uses, `swarf set` it.
- **`duplicate`** copies a node with its blocks, directly below it; references inside the copy point inside the copy,
  and nothing uses the copy until you `set` an input to it.
- **`suppress FILE NODE on`** switches a step off without deleting it (`off` switches it back on, as it was). The
  model is worked out as a `delete` would leave it, every value kept: what used it is handed what it worked on (a
  suppressed Fillet's solid, a Cut's target), and what a delete would leave missing is **off with** it instead, never an
  error: `show` marks each `[suppressed]` or `[off with boss]`, and its result `off, handing on a solid, …` or `off,
  handing on nothing`. `check` says what is suppressed after the problems (`SUPPRESSED …`), and every export says so.
  Use it to try a part without a step, or to find which step breaks a model; switch it back on before you finish,
  unless the maker asked for it off. Only a whole step can be: never a sketch's own lines (suppress the sketch).
- **Every node of a List is an item.** In a List that is the model (the graph's result), a node that carries an
  earlier item on (a Move of the lid, below the lid) puts the part in the model twice, and `check` warns `swarf.part-again`. Answer it: **`edit-in-place FILE NODE`**
  when the step is meant to change the part (the List then holds it once; the part as drawn moves to just before the
  List as `lid_drawn`, and nothing else changes), or **`keep-as-copy FILE NODE on`** when a second one is meant (`show`
  marks it `[kept as a copy]`; the mark lapses, and warns again, once what it copies is gone or it carries something else on). Better still, add a step to a part in a List by putting it in the part's own place, as
  edit-in-place leaves it. A Cut or Join using an earlier item as its tool, a Mirror, a Pattern and a List given to a node (a Loft's sections,
  a Cut's tools) are never warned of.
- **Several at once:** `delete`, `duplicate`, `suppress` and `move` take several siblings (nodes in one block, or all
  at the top) named together, separated by commas: `swarf delete FILE "boss, bore"`. Each is one step, as the app's
  own is when a maker selects several. A delete of several hands on past what goes too (deleting `boss` and the Join of
  it hands the Join's users the plate, never boss); a duplicate copies them together below the last, the copies using
  each other where the originals did; a move takes only nodes side by side, and moves them as one. Nodes in different
  blocks are refused, saying why.
- **Names** let nodes use each other: `--name plate` when adding, then `@plate` in another node's argument. Name the nodes
  a maker would look for (plate, boss, bore, slot). Referring to an unnamed node by place (`@3`) names it for you.
- **A node can use only nodes before it** (in its block, or the blocks around it).
- **Nodes are named by name or place**: `3`, `6.body.2` (node 2 of node 6's block "body"), `hole:1` (node 1 of the
  function hole). `swarf show` prints each node's place first.
- **A new solid stands on the XY plane**, centred over the origin, Z up, in millimetres: a Box, Cylinder, Sphere,
  Cone, Torus or Wedge, unless `align=centre` centres it on the origin (for a tool meant to go right through a part).
  Sketches are drawn about the origin. Move either with `op.move`.

## Values

| Write | Means |
|---|---|
| `40 mm`, `4 cm`, `1.5 in`, `1 ft`, `0.2 m` | a length, kept in the unit written |
| `40` | a length in millimetres, in a document in millimetres; **refused** in any other (write the unit) |
| `90°`, `90 deg`, `90` | an angle, always in degrees |
| `(10, 0, 5)`, `(@wall * 2, 0, 5 mm)` | a vector: three numbers or expressions, a bare one in the document's unit |
| `(10, 0)` | a point in a sketch, in mm on its plane |
| `yes`, `no` | yes or no |
| `"New solid"`, `to-depth` | a choice, by its name or its key (`swarf ops` lists the names; the file keeps the keys); or a Choice node, `@screw` |
| `XY`, `XY + 5 mm`, `XZ - 2 mm` | a plane: a standard one, moved along its normal; or `@plane1`, or a selector of one flat face |
| `Z`, `X`, `Z through (10 mm, 0 mm, 0 mm)` | an axis through the origin, or moved through a point; or `@axis1`, or a selector of one straight edge or one face, and which way it points: `edges(@plate: .ParallelTo(Axis.X).First()) towards +X` |
| `above` | shorthand for the node before the one the argument is for, read once, when you give it, and kept as a reference to that node |
| `@plate`, `@3` | another node, by name or place |
| `@design.plate.length`, `@radii[1]` | a named node in a group, an item of a list (from 0) |
| `pass(@drilled)` | a loop's pass, counting from 0 |
| `input(radius)` | a function's input, inside its body |
| `edges(@plate: .GroupBy(Axis.Z).Last())` | a selector: edges of `plate`, then its steps |
| `faces(@block: .Where(GeomType.Plane))` | a selector of a named solid's faces |
| `edges(.ParallelTo(Axis.Z))`, `edges(above: …)` | a selector of the node before's edges (kept as a reference to it) |
| `edges(@plate)`, `edges(@plate: unset)` | all of plate's edges; a selector with **no rule yet**, which is not all |
| `default` | the parameter's default |

**Always write the unit** of a length or an angle (`40 mm`, `1.5 in`, `30°`): a number keeps the unit it is written in,
in the file and wherever it's shown. **The tools report every length in the document's unit, with it**, in errors,
warnings and reports too, a place with it after the brackets (`at (1, 0, 0.5) in`); words quoted from Kerf stay in
millimetres, and say so ("Kerf's own words, its lengths in millimetres"). `describe` says the unit first. In a document
in millimetres a bare length is millimetres; **in any other document a bare length
is refused** (arguments, starters' sizes, sketch text and points alike: write `(10 mm, 0 mm)`), so a length read as
`1 in` is never written back as a bare 25.4. Beside a length in `+`, `-`, a comparison, `min` or `max`, a bare number
is of its kind (`wall + 2` is stored as `wall + 2 mm`); beside `*` or `/`, none (`3 * wall`); where the other side's
kind can't be told (a function's result, a list's item), it is refused. **A Number says its kind:**
`value.number kind=number value=4` for a count, `kind=angle` for an angle; a length unless said (a unit in the value
says it too: `value="30°"` makes an angle). What can only fail is refused when written: a length plus a plain number,
`width * width`, `1/2 in` (write `1 in / 2`), rounding a length (write `round(x / 1 in) * 1 in`). **Never write a
decimal comma:** `2,5` is refused, and `(2,5, 0, 1)` is four numbers.

Quote values with spaces for the shell: `length="80 mm"`, `'edges=edges(@plate: .ParallelTo(Axis.Z))'`.

## Selectors, not numbers

Fillets, chamfers, shells, drafts and face extrusions take **selectors**. A selector names **the shape it selects
of, then its steps**: `edges(@plate: .ParallelTo(Axis.Z))`, `faces(@plate: .GroupBy(Axis.Z).Last())`.

- **The shape:** `@name`; `above` (the node before; a selector that names no shape means it too); a path
  (`@parts[0]`, `@lid.body`); `input(shape)` in a function's body; inside an if's or a loop's block, the block's owner
  (`@drilled`), meaning what the block works on.
- **The steps,** Kerf's, chained left to right: `.GroupBy(Axis.Z).Last()` (the top edges or faces),
  `.GroupBy(Axis.Z).First()` (the bottom), `[1]` or `[^2]` for a group between, `.ParallelTo(Axis.Z)` (vertical
  edges), `.Where(GeomType.Circle)`, `.Where(GeomType.Plane)`, `.GroupBy(ShapeKey.Radius).Last()` (the largest
  radius). They keep selecting the right edges when sizes change. No steps, `edges(@plate)`, is all of them. Which
  group is taken can be a number from elsewhere, in the brackets: `.GroupBy(Axis.X)[@count]` (a number node),
  `[pass(@holes)]` (the pass of the loop the node is in). An axis can be a node: `.ParallelTo(@pivot)`. Swarf's own
  steps: `.OuterEdgesOf(faces(@plate: .GroupBy(Axis.Z).Last()))` (the top face's outer edges, not a hole's rim; also
  `.EdgesOf(…)` for all of a face's edges and `.HoleEdgesOf(…)` for its holes'; several faces are taken together, so an
  edge between two of them is neither outer nor a hole's), `.Chain()` (each edge with the whole smooth run it is part of:
  a rounded outline or a slot's rim from one of its edges; it stops at a corner of more than 0.5°, and where two edges carry on alike), and `.Near(10 mm, 0 mm, 5 mm)` (the
  one nearest a point; `.Near(…, 2)` for the nearest two; a tie is an error). Prefer a rule by position and kind to
  `Near`: its point stays where it is in space while the part moves or grows, so after a change it may select
  another. `.MadeBy(@cut1)` keeps what that node's operation made (the wall and rims a cut or a hole made, the faces
  a fillet made, a boss's walls and top): `edges(@drilled: .MadeBy(@drilled).Where(GeomType.Circle))` is the hole's two
  rims, whatever the plate's size. For now the node must be the selector's own shape; another node, a move (which
  makes nothing), a shell, a split or a sweep (whose history Kerf doesn't keep), a loop, and a cut with a list of tools
  are each the node's error (`swarf.made-by-elsewhere`, `swarf.made-by-unrecorded`, `swarf.made-by-nothing`), never a
  guess. Picking by number (`.Numbered(3, 7)`, alone) is the last resort, and Swarf warns
  about it (`swarf.picked-by-number`). `selection` (MCP) offers rules that select exactly what the maker picked.
- **A Fillet, a Chamfer, a Shell and a Draft have no `shape`.** They work on the solid their `edges`, `openings` or
  `faces` are selected of. **That is the step before, as for any step:** leave the shape out of the selector, or
  write `above`:
  `swarf add F op.fillet 'edges=edges(above: .ParallelTo(Axis.Z))' radius=6`. Name an earlier solid
  (`edges(@plate: …)`) only when you mean to work on that one: every step after it is then left out of the result,
  and the reply says so (`Nothing uses 3 (drilled) now: 4 (rounded) works on 1 (plate), the step before it.`). If you
  see that and didn't mean it, set the selector to the step it should follow. `shape=` on one of them is refused.
- **An Edges or a Faces node is a named selector:** `swarf add F select.edges 'select=edges(@plate:
  .ParallelTo(Axis.Z))' --name uprights`, then `edges=@uprights` wherever edges go. A Fillet given one works on the
  solid the Edges node selects of, and can't be spliced; to change that solid, set the Edges node's `select`.
- **A selector is printed exactly as it is read,** in `show`, `describe` and every reply (`Fillet: edges(@plate:
  .ParallelTo(Axis.Z)), 6 mm`), so you can copy what a reply shows into `set`. Setting it back as printed changes
  nothing. Setting one with another shape or other steps makes another selector, and the reply says what it selects
  (`edges selects 4 edges, and remembers them.`), and what the one it replaced remembered where that differs
  (`…, and remembers them, where it remembered 4.`): if you didn't mean to accept that change, undo.
- **It remembers what it selected when it was made,** in the graph as it stood then, edge by edge (each one's type, a
  point on it, its size, its length or area, and which ways the faces at it face), and is checked against the solid
  as it is now: each remembered edge's best match among all the solid's edges like it (the same type, facing the same
  ways) must be one selected. If a change above makes it select something different (a different count or kind, or
  another edge in place of one), its node warns (`swarf.selection-changed`: "5 edges instead of 4", "the circle
  through (9, 0, 2.5) mm in place of the one through (-3, 0, 2.5) mm"). A box made taller, wider or moved, holes kept
  in place or measured from an end, a radius or a pocket changed, a part with one way round turned a quarter, don't
  warn; a part turned by another angle does. **Where the change fits more than one reading, it says so and never
  guesses:** "This may not be what was chosen: the part changed in a way that fits more than one of its edges" (a row
  of holes from one end, the plate grown by two pitches; a part the same each way round, turned). Check it, and
  `remember` it if it's right. Every node made from it says so too (`swarf.made-from-changed-selection`: "Made from
  root, whose selection changed: …"), until it is remembered at the node that changed, which clears them all; never
  `remember` at a node that only carries it. In a loop's body each pass, and in a function's body each call, remembers
  what it selects for itself and is checked against that (C14), so more passes or fewer warn of nothing that hasn't
  changed, and each call says its own. `remember` there names the `case` (a call or a loop by name, every instance
  through it; `defaults`; or a way as `check` prints it), or is given the call's or the loop's own node to remember
  every instance under it. A new call, or a pass a loop gains, remembers what it selects when first worked out and
  says `swarf.selection-not-checked` (a NOTE, never a warning) until remembered; a copy keeps the original's. A
  selection beyond the most a selector keeps can't be checked (`swarf.selection-cases-full`), and what is made from it
  says `swarf.made-from-unchecked-selection`. Look at it (`swarf render`, `swarf describe`); if the new
  selection is right, say so: **`swarf remember FILE NODE`** (the `remember` tool), whose reply says what changed:
  `edges: remembered anew: 5 edges where it remembered 4.` If not, change its steps. Nothing else replaces what a
  selector remembers, so sending a node's arguments again to change a radius never accepts a changed selection.
- **`edges(@plate: unset)` is a selector with no rule yet,** which is not "all": a Fillet, a Chamfer, a Shell or a
  Draft then gives its solid unchanged and warns (`swarf.nothing-chosen`: "No edges chosen yet: nothing is rounded."),
  and anything else fails saying what it needs (`swarf.missing-argument`). **Swarf never chooses edges or faces for
  you:** a Fillet, a Chamfer, a Shell, a Draft or an Edges or Faces node added without a selector gets one with no
  rule, of the step before. Always give the rule you mean, and give it steps before handing over.
- **If the shape is deleted,** the selector keeps its steps and prints `edges((missing: was plate): …)`; its node
  fails (`swarf.missing-input`) until you set the selector with another shape.
- **Reading never writes.** `check`, `show` and `describe` leave the file as it is, byte for byte. If a file holds
  selectors with nothing remembered, they say so in a `NOTE`: which are now known and will be saved filled in by the
  next edit, and which can't be worked out as the graph stands.

## Real objects

Find the true sizes before modelling. A maker's datasheet or dimensioned drawing (often a PDF, which you can read,
drawings and all) beats a description; use the user's own pictures or drawings when they give them. A photo shows
proportions, not sizes: scale it from one size you know. Say which sizes came from a drawing or datasheet, which from a
description, and which you estimated.

A file the maker has (a supplier's STEP, an STL, a logo's SVG, a laser DXF) comes in with **`swarf import FILE SOURCE`**
(the `import` tool): STEP or BREP as solids, STL, 3MF or glTF (`.glb`) as a mesh (not a solid: read its health in the
reply; `mesh.solid` makes a sound one a solid, each of a 3MF's or a glTF's named bodies its own), SVG or DXF as a sketch
at true size, and a PNG or JPEG as a reference image to draw over (`import.image`; never part of the model; scale it
with `scale=points` and its two points' pixels `from-x`, `from-y`, `to-x`, `to-y` and the true `distance`). A BREP says
no unit or names and is read as millimetres; a glTF is in metres, and a size far from a part's is warned of
(`swarf.import-gltf-size`). An STL says no unit: ask the maker; never guess, as a unit given is taken as the maker's and
nothing warns of it. Give their answer with `--units mm|cm|m|in` (the tool's `units`); without it the mesh is read as
millimetres and warned (`swarf.mesh-unit-assumed`). Read every warning in the reply (a unit assumed, what was left out,
a picture not yet scaled) and tell the maker; where an STL's size looks 25.4 or 10 times wrong, say so and ask, never
change its unit yourself.

## Keeping the graph tidy

The graph's dependencies should be easy to follow, so don't scatter numbers and sums across the top level:

- **More than two numbers the user sets** go in a group named `inputs` (a `value.group` node, which Swarf shows as
  a Group): `swarf add F value.group --name inputs`,
  then each one `swarf add F value.number value="40 mm" --into 1.nodes --name width` (if `inputs` is node 1). Use
  them as `@inputs.width`.
- **Values worked out from them** go in a second group after it, `derived` (`@derived.inner_length`), each a Number node
  holding an expression: `value="inputs.length - 2 * inputs.wall"`.
- **One or two** inputs or derived values can stay as plain nodes at the top.
- **Several independent parts:** build each in a group named for the part (`base`, `lid`), its nodes in the group's
  nodes block, after `inputs` and `derived`. Put them together at the end, outside the groups, so the last node is the
  whole design.
- **Parts that go together** (a box, its lid and pins) end in an assembly: `asm.assembly` after the shapes, then an
  `asm.part` for each into its nodes block, with `shape` the finished shape (`@lid`, or `@lid.body`: a solid or a mesh), and
  `offset`, `axis` and `angle` for where it goes: turned first, about an axis through the origin, then offset. One shape in several
  places is several parts of it, never copies made with a move. Name each part: a STEP, a 3MF and a glTF carry the
  names. `colour=custom` with `custom=#d94a4a` for a colour of its own; `grounded=true` on the one that stays still, the first unless said.
  Change the shapes, never the assembly or a part. A shape added at the end goes above an assembly that ends the design, and a
  step added there must say its shape. The assembly warns of parts that overlap (`swarf.parts-overlap`): move one or cut room for it. Only where they are
  meant to (a press fit, a plain rod for a thread) name the other part in one's `overlaps="base, lid"`, and tell the maker; a shape in an inner assembly is `left hinge.pin`, or `left hinge` for all of it. `swarf fit-check FILE` says
  how near the others come. `asm.bom assembly=@box` counts the parts, and `swarf export FILE csv --node bill --out bill.csv` writes them.
- **Parts that move against each other** are held by joints. In the assembly's nodes block add an `asm.frame` on each of two parts, `pick` a hole's
  round face, a rim or a flat face of the part (`faces(@lid: …)`, by the part's name in the assembly), `points=out` for a flat
  face, or for a round face or an edge the way along it (`plus-z`, `minus-x`, …, of the part as it is drawn), then an `asm.joint` with `type` (`rigid`,
  `revolute`, `slider`, `cylindrical`, `planar`, `ball`), `move` and `against` the two frames, and set the part that moves to
  `placed-by=joints`. `ways=facing` where two faces meet, `same` where two axes run the same way; left out, it is that. One joint holds a part, even a lid with two hinges on one line. Its values (`angle`, `along`, …) are of the
  part that moves, in the other's frame; left out, a value is free, and `describe` says what is. Joints run out from the fixed parts as a
  tree: a loop is an error that names them.
- **An assembly inside another** (one hinge used twice) is a part whose `shape` is an assembly above it (`shape=@hinge`). It is placed as one rigid thing, its own joints
  holding it inside. A frame outside may be on a part in it, by names: `faces(@left.flap: …)`, where `left` is the part that places it. Every shape in it is listed as `left.flap`. "part 2" is only how a part with no name is listed: name it before using it in a path.
- **A group is its shape:** its last node that makes a solid, a sketch or a list of them (numbers and selections don't
  count). So `@lid` is the finished lid (`op.join target=@base tool=@lid`), and a node added right after a group works
  on its shape. A group with no shape (`inputs`) can't be used as one, and says so.
- **Names belong to their group:** each part can have its own `body`, reached from outside as `@lid.body`. Inside a
  group, `@body` is that group's own; outside, a name inside a group is reached only through the group
  (`@lid.body`), and a node to change is addressed the same way (`swarf set F lid.body height="12 mm"`). A node uses only
  nodes before it, in its block or the blocks around it.

## Sketches with constraints

Use a `sketch.drawn` node for a profile whose sizes and relations matter, so the user can change it by its
dimensions (a slot, a bracket's outline). Its drawing is text, one item a line, in millimetres, in the sketch's own
XY on its `plane` (XY unless given: `plane=XZ + 10 mm`, `plane=@plane1`, or a face, `plane=faces(@plate: .GroupBy(Axis.Z).Last())`).
Added with no drawing, a sketch is empty ("an empty sketch"), not a shape:

```
line top (0, 8) (50, 8)
arc right (50, 0) (50, -8) (50, 8)        # centre, start, end: counter-clockwise
line bottom (50, -8) (0, -8)
arc left (0, 0) (0, 8) (0, -8)
coincident top.end right.end
coincident right.start bottom.start
coincident bottom.end left.end
coincident left.start top.start
tangent top right
tangent bottom right
tangent bottom left
tangent top left
horizontal top
equal left right
fix left.center
distance left.center right.center = centres   # a number the sketch can see, called centres
radius left = 8 mm                            # or a value written here
```

- **Entities:** `line ID (x, y) (x, y)`, `circle ID (x, y) R`, `arc ID (centre) (start) (end)`,
  `ellipse ID (centre) (major) MINOR` (its major axis from its centre to `major`, `MINOR` its minor radius),
  `spline ID (x, y) (x, y) (x, y) …` (a smooth curve steered by three or more control points, from the first to the
  last: it passes through only its ends), `point ID (x, y)`, with `construction` at the end for helpers. Points are
  `ID.start`, `ID.end`, `ID.center`; an ellipse's `ID.center` and `ID.major`; a spline's `ID.start`, `ID.p1`, …,
  `ID.end`, each held like any point. An ellipse's major axis is a line for `horizontal`, `parallel`, `angle` and the
  like; a spline is tangent at its ends only, by its end point (`tangent s.start l.end`). A `point` that isn't
  construction stays in the result as a point, where `op.hole` puts a hole; a sketch may be points alone.
- **Constraints:** `coincident A B`; `horizontal L`, `vertical L` (or two points); `parallel`, `perpendicular`,
  `collinear`, `equal`, `tangent`, `concentric` (two each); `on POINT CURVE`; `midpoint POINT LINE`;
  `symmetric A B about L`; `fix POINT`; and `a: name POINT`, which holds nothing but gives the point a name, `a`, for a
  loft to join by. `origin` is the sketch's own origin, (0, 0) on its plane, which every sketch has:
  hold to it (`coincident c.center origin`, `symmetric a.start b.end about origin`); nothing in a sketch may be called
  `origin` (nor renamed so).
- **Dimensions:** `length`, `distance`, `hdistance`, `vdistance`, `radius`, `diameter`, `angle`, `arc-angle`,
  `major-radius`, `minor-radius` (an ellipse's), each
  `= 40 mm`, or `= width` (a number it can see: in the sketch, a named dimension, or above it, `inputs.width`), or with
  no value, driven: it measures. Name one to make it a size of the sketch, `width: length bottom = 40 mm`, or
  `swarf sketch-dimension F outline "length bottom" width "@inputs.width"`; nodes after the sketch reach it as
  `outline.width`, and its lines as `outline.bottom.length`. Read from after the sketch, its points (`outline.bottom.end`,
  `marks.c.center`) are where they are in the model, its plane applied (on a side face, a point on that face); its
  sizes are the same on any plane; inside it, everything is in its own XY.
  A dimension may carry `label (dx, dy)` before its value: where the maker placed its label in sketch mode. Keep it
  when rewriting a drawing.
- **Patterns and offsets:** `pattern-line ID of A B … count N [spacing S] [whole] [along LINE] [angle θ]` (copies in a
  line, N in all, what it copies the first, S apart (left out, driven: set by what is held to the copies; Swarf keeps
  `step N mm` after it, one copy's step signed along the way the copies run, where it last solved, which you may leave as it is), or with `whole` S from the first to the last, at θ from the sketch's X
  or from LINE); `pattern-circle ID of A … count N [about POINT] [angle θ]` (turned about POINT, the origin if none, over
  θ, 360° by default: all the way round); `offset ID of A B … distance D outside|inside|left|right [round]` (a chain of
  lines and arcs, or one circle, offset D to a side, corners sharp or `round`). Each size is one word: `5`, `10 mm`, a
  name it can see (`pitch`, `inputs.pitch`), or a sum in brackets, `(pitch * 2)`. The copies are worked out from what they
  copy whenever the sketch is solved, so they follow it and the count stays a value: copy 2 of `hole` is `row[2]/hole`
  (its centre `row[2]/hole.center`), an offset's curve `wall/bottom`; hold to them and dimension from them as to any
  geometry, in both directions: a copy is held to what it copies in the sketch's one solve, so a dimension on a copy moves
  its original, or sets the spacing where the spacing is left out (driven: `pattern-line row of hole count 5`, its
  last copy dimensioned from the plate's far edge, the first from the near one). A ring's angle and an offset's distance
  are values you set: a dimension that would need them to move is a conflict naming the pattern. From after the sketch: `outline.row[2].hole.center`. A pattern can copy
  a pattern (a grid); a model edge can't be copied. A constraint held to a copy the count no longer makes is an error
  (`swarf.copy-gone`); an offset that collapses or crosses itself is refused with the largest distance that works.
- **Model edges:** so a hole dimensioned from a plate's edge stays that far from it when the plate grows. A model edge
  is a node in the sketch, `geometry.model-edge`, whose `of` is a selector of exactly one edge of a shape before the
  sketch (`of=edges(@plate: .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First())`), added into the
  sketch's nodes block before its constraints and named (`edge1`). Seen on the sketch's plane it is a line, circle or
  arc held where the model puts it; hold to it by name (`distance hole.center edge1 = 10 mm`, `concentric ring edge1`,
  `edge1.start`). When the model changes, the sketch follows its model edges there step by step, as it follows a drag.
  A line's `start` is the end that keeps it running within a quarter turn of the way it ran when the sketch was last
  drawn (turned more than 45°, it warns, `swarf.model-edge-turned-far`; exactly a quarter, `swarf.model-edge-ends-unclear`;
  turned more than 135°, nothing can tell, and its ends are taken the other way round: look after turning a part far);
  when it is made, its end with the smaller x on the sketch's plane (the smaller y where it is upright). The drawing writes it `model-edge edge1`, and keeps it, but can't make one. An edge seen end-on, a circle at
  an angle (an ellipse) or edge-on, or a selector of more or fewer than one edge is the model edge's error where
  something is held to it (a warning where nothing is); a selector that now selects another edge warns once, at the
  model edge, carried by the sketch and what is made from it; something measured gone across what it is measured from on
  the way, or a circle drawn inside another now round it, is a warning (`swarf.sketch-side-changed`), and so is a part
  that turned over on the way on an unbroken path, said as it now lies (a line now running the other way, a corner
  turned inside out: `swarf.sketch-follow-flipped`); the sketch's values go with its model edges, so a parameter that
  moves the edges and sizes the sketch is one change; where the sketch can't follow there, it has no answer, which is
  its error: an answer not where it was predicted at the smallest step (`swarf.sketch-follow-jumped`), or no answer on
  the way, or too many solves (`swarf.sketch-not-followed`). Any edit to the sketch stores it as it is now; where it couldn't follow, the edit solves
  it afresh against the model as it now is, and says so: look at what is held to its model edges.
- **The habit:** add the node with its drawing whole (`swarf add F sketch.drawn drawing="…" --name outline`; a new
  node otherwise starts empty), drawn roughly at the right sizes with ends joined; then constrain and dimension until
  `swarf sketch F outline` says **Fully constrained**, holding one point to `origin` or fixing it. A conflict names the
  constraints that can't all hold: `swarf sketch-remove F outline ID`. `swarf sketch-add F outline "horizontal top"`
  adds lines. Its result is the regions its curves enclose: extrude it, or place it first.

## Building blocks

- **Solids:** `part.box`, `part.cylinder` (diameter, height), `part.sphere` (diameter), `part.cone` (diameter at the
  bottom, tip: the diameter at the top, 0 for a point), `part.torus` (diameter: the outside diameter, as callipers
  measure it; tube: the tube's diameter, less than half the outside), `part.wedge` (a ramp: length, width, height, top
  length from the -X end), each with `align` (`base`, standing on XY, or `centre`);
  the round ones take `angle`, less than 360° for part of a turn from +X, the axis still on Z, and a sphere `from` and `to`, latitudes (0° to 90° is a dome); `op.move`, `op.rotate` (a solid or
  a sketch); `op.place-against` (a solid placed against another by a face of each: `face`, a selector of one face of the
  solid to move, which names it; `against`, a selector of one face of the other solid; `how` `on` (faces together,
  centre on centre: a lid on a box), `flush` (faces level, moved only along the normal) or `axes` (two round faces'
  axes in line: a peg in a hole); then `turn`, `slide-x`, `slide-y` (along the other face's own X and Y), `along` (for
  `axes`), `gap`, `flip`; for `axes`, `face-points` and `against-points` (`plus-z`) hold which way each axis points and are filled in as you set the faces; it turns the part as little as possible (turned over about its own X where it must turn right over),
  follows both faces, and in a List takes the part's place; use it rather than
  working out a Move and a Rotate by hand); `op.scale` (a solid or a sketch; `factor`, a plain number more than 0, 2 doubling every size; `about`, the
  point that stays put, the origin unless given; the same in every direction, so holes stay round; for a mirror image,
  `op.mirror`); `op.join`, `op.cut`, `op.intersect` (target and tool, two solids or two sketches, the tool one shape or a
  list of them: the tool is the node before unless given, the target the nearest of its kind above that the tool, or
  any item of a list, wasn't made from; an intersection that leaves nothing is an error, and so is one with an empty
  list); `op.fillet`, `op.chamfer` (edges: a selector, which names the solid; then the size; a chamfer's
  `kind` is `Equal lengths` unless `Two lengths`, with `second`, or `Length and angle`, with `angle`, the bevel's angle
  to the first face, or `By a ball's radius`, with `radius` in place of `length`: cut where a ball of that radius touches both faces, as far as a fillet of it reaches; the first two of those take `face`, the one face the `length` lies on, a selector, every edge being one of its
  edges; to swap the sides, swap the lengths);
  `op.extrude` (profile: a sketch, or faces; distance; `extent=symmetric` for half each way, `extent=Up to a face` with
  `face`, a selector of the one face it goes up to, ending on it where it is, or `extent=Through`, right through the
  target, for `result=Cut` or `Intersect` only, or `extent=Up to the next face` or `Up to the last face`, each point of the
  profile to where it first meets a solid (or, from inside, leaves it), or leaves it for good: `of`, or the target if that is left out; the solid must
  lie across the whole profile; `try-for` (`20 seconds`, `2 minutes`, `10 minutes`) if it says it ran out of time; `direction=Slanted` with `along`, an axis, leans the
  extrusion over, the distance measured along the slant, and takes no taper; `taper`, an angle, positive leaning the sides in as they go, not with
  Up to a face, and not of many of a font's curved letters, which Kerf can't taper: the node says which; with a taper, `corners=Rounded` rounds each corner the taper opens, and builds some letters a sharp one can't,
  and `holes=Lean with the outside` keeps the walls round a hole as thick, as a funnel's, where a hole otherwise leans the other way); `op.shell` (openings: a selector of the faces left open, which names the solid;
  thickness, side Inside or Outside; `corners=sharp` for square outside edges with Outside, rounded unless given) for enclosures and boxes; `op.draft` (faces, angle, plane); `op.move-faces` (faces of one body: a selector, which names the solid; `distance` out of
  the solid, or into it below nought, so a hole's wall moved `-1 mm` makes the hole 1 mm wider all round: the way to change an imported solid; the faces beside follow, a round keeps its radius, and one that goes too far or runs into another face is an error); `op.split` (shape,
  plane: a new one's goes through the middle of the solid; or `faces(@drum: …)`, one flat face for its whole plane, or a curved
  face or several that join edge to edge, cut along where they are and reaching right through the solid; keep `Top`, `Bottom` or `Both`); `op.thicken` (faces or a
  sketch, thickness, direction `Out`, `In` or `Each side`: the whole thickness on each side, unlike Extrude's
  Symmetric; or `To one side`, every face the way the axis `towards` points, Z unless given, or `To the other side`, against it;
  faces that meet at a corner leave a gap outside it, `swarf.thicken-corner-open`: fillet the corner first, and
  thicken its round face too).
- **Shapes from sketches:** `sketch.round-corners` (radius) and `sketch.chamfer-corners` (length) do every corner;
  `sketch.full-round` (`edge`: one edge of a sketch, by a selector; `hollow` scoops it) rounds an end right across;
  `sketch.hull` goes round everything in the sketch, points too; `sketch.line-to-shape` (width, the whole of it; `corners`
  and `ends`, `Sharp`/`Flat` or `Round`) makes bands of its lines and curves, open or closed, for ribs and channels;
  arcs may bend tighter than half the width, a spline that does is refused with the width that works
  (`swarf.band-bend-too-tight`), over 2000 lines and curves, or a band with over 2000 holes, are refused (`swarf.band-too-many-lines`), and
  `swarf.sharp-corner-long` says a narrow corner runs on far, `Round` stops it;
  `sketch.superellipse` (width, height, order, plane) is a squircle.
- **Sketches from solids:** `sketch.section` (shape, plane: a new one's goes through the middle; the cut as faces on the
  plane, holes as holes; `swarf.section-misses` says how far off the plane is, `swarf.section-touches` that it only
  grazes, `swarf.section-along-face` warns that it lies along a step's face, where the wider side is given); `sketch.project`
  (what is seen looking straight at `plane`: `of` `The whole solid` with `shape`, `Faces` with `faces` or `Edges` with
  `edges`, selectors; `gives` `Filled shape`, the shadow, or `Lines`, every edge, hidden ones too). Neither changes the
  solid.
- **Read the warnings:** a result that may not be what you meant warns by code, and the reply says it. A Cut or an
  Intersect that leaves the target in pieces (`swarf.cut-apart`), a Join that doesn't touch (`swarf.join-apart`), a
  step that does nothing (a Cut that removes nothing, `swarf.cut-nothing`; a Join whose tool lies wholly inside the
  target, `swarf.join-nothing`; an Intersect that keeps all of the target, `swarf.intersect-nothing`), an item of a list
  or some of a pattern's copies that don't meet the target (`swarf.cut-missed`, `swarf.intersect-missed`,
  `swarf.join-apart`: "Item 1 of the tool (numbered from 0) cut nothing"; "1 of the pattern's 5 cuts nothing (counting
  the solid itself as number 1): the last, number 5, clear of the target"), copies joined to their own solid that touch
  neither it nor each other, or only along an edge (`swarf.join-apart`: a New solid says nothing of separate solids), a
  pattern's copies cut from a target that come up through its underside and stop inside it (`swarf.cut-blind`: a taller
  solid or a Hole through; for pockets meant, the pattern a New solid and a Cut after it, or a Hole to a depth; a Cut
  node's own tool never says it), a counterbore or countersink that leaves
  less than 1 mm under the head (`swarf.hole-shoulder`; none at all is the error `swarf.hole-size`) or whose head reaches
  past the side of the part (`swarf.hole-past-side`), a selector holding more cases than it keeps
  (`swarf.selection-cases-full`), a Split whose plane misses (`swarf.split-nothing`), a
  Mirror onto itself (`swarf.mirror-same`), a pattern of Count 1, which makes no copies (`swarf.pattern-one`), and one
  whose copies all land on the solid (`swarf.pattern-same`: a round part turned about its own axis, a step of
  nothing). A solid with no volume is an error (`swarf.no-volume`), as a circle on XY revolved about Z gives; so is a
  sketch whose faces cross the Revolve's axis (`swarf.axis-crosses`), or lie on both sides of it with a turn past 180°
  (`swarf.axis-both-sides`); a sketch's plane goes with it through Place, Move, Rotate, Offset, Round corners,
  Regions and a Boolean of sketches on one plane, so only sketches on different planes combined have no vertical
  (`swarf.no-sketch-plane`); and a fixed axis that isn't in the sketch's plane warns (`swarf.axis-off-plane`): the
  sketch is swept round a line outside it. An old name (Union all, `op.extrude-sketch`, a Cylinder's `radius`, a Cone's `bottom`) is
  refused naming what replaced it.
- **Copies:** `op.mirror` (shape, plane: any plane, below), `op.pattern-line` (shape, count, direction: any axis, only
  its way counting, `X` by default; spacing, negative for the other way; `spacing-is` `Between copies`, the default, or
  `First to last`, as a sketch's pattern's `whole`), `op.pattern-circle` (shape, count, axis: any axis; angle: 360° all
  the way round), `op.pattern-path` (shape, path: a sketch's open curves or the boundary of its one closed shape, a
  helix or any `curve.` node, or edges picked on a solid joining end to end; `spacing-is` `The whole path`, the default, count spread from
  its start to its end and round a closed one evenly, `Between copies` count a spacing apart, or `As many as fit`
  a spacing apart; `turn`, off by default, turns each copy as the path's own frame turns, refused on a path with a
  corner, `swarf.path-corner`). Every count includes the solid itself, which stays where it is: along a path each copy
  is moved by how far the path has gone from its start, by its true length. Each joins the solid it copies by default
  (half a part mirrored to the whole; a row of bosses); for holes, add one hole, then the pattern with `result=Cut`
  and `target=@plate`. A grid is a line pattern of a line pattern. Along a path it refuses a spacing the path is too
  short for (`swarf.path-too-short`), a closed path the copies come round onto their start (`swarf.path-wraps`),
  what isn't one path (`swarf.pattern-path`). Every pattern warns of copies that overlap each other
  (`swarf.copies-overlap`), in any Result: a row's and a ring's say by how much along the way they go ("numbers 1 and 2,
  2 and 3 by 5 mm along the Direction") and a spacing or turn checked to stand them apart; copies that only touch
  say nothing. Where overlapping is meant (a star of six from one box), set `overlap=true` (Meant to overlap), which says
  nothing of it. `step` is gone from `op.pattern-line`: give `direction` and `spacing`.
- **Threads, real geometry:** a Hole of `kind=Threaded` cuts a real thread a screw turns into (`thread` `M2` to `M12`,
  fine pitches such as `M5x0.5`, UNC/UNF `#4-40` to `3/8-24`, or `custom` with `major` and `pitch`; `allowance`, 0.2 mm
  by default, how much larger than the standard it is cut so a metal screw fits a print, never "clearance", which is
  the screw table's hole a screw passes through; `thread-extent` `Whole hole` or `To a depth` with `thread-depth`;
  `hand` `Right` or `Left`; `lead-in` true). `op.thread` cuts the same thread on a cylinder's round `face` (a printed
  bolt: the allowance taken off, from the face's free end, `extent` `Whole face` or `To a length` with `length`,
  `chamfer`). A Hole of `kind=Heat-set insert` with `insert` `M2` to `M6` is the pocket for a brass insert. Their sizes
  are the document's `threads` and `inserts` tables: `swarf table FILE M5 table=threads`. Each thread is checked (its
  volume and its three diameters); a wrong one is `swarf.thread-wrong`. Limits are errors with codes
  (`swarf.thread-length`, `swarf.thread-allowance`, `swarf.thread-face`, `swarf.thread-size`) or warnings
  (`swarf.thread-wall`, `swarf.thread-shallow`, `swarf.thread-crests`, `swarf.insert-shallow`, `swarf.insert-wall`);
  a Mirror of a threaded part warns `swarf.mirror-thread`, as a mirrored thread is left-handed. A thread takes a second
  or two to cut: suppress it while working on the rest.
- **Nut traps:** a Hole of `kind=Nut trap` with `nut` `M2` to `M12` is a hexagonal pocket for a hex nut with the bolt's
  clearance hole through it, sized from the document's `nuts` table (`flats`, `thickness`, `thin`, `clearance`: ISO
  4032, ISO 4035, ISO 273 medium) and the `allowance` (0.2 mm, across the flats and in depth). `nut-kind` `Regular` or
  `Thin`; `entry` `From the face`, `From the far side` (the hole Through) or `From the side` (with `slot-direction`,
  `slot-length` from the hole's centre, `nut-depth` below the face); `pocket` `The nut's thickness` or `To a depth` with
  `pocket-depth`; `turn` (0: two flats along the model's X made square to the hole, its Y for a hole along X);
  `bridging` `None`, `Sacrificial layer` or `Stepped layers`, each `layer` thick, for printing the pocket upright. It
  holds no thread (the nut carries it). Refused: `swarf.nut-deep` (no part left to hold it), `swarf.nut-depth` (the hole
  ends in or before the pocket, or from the far side not Through), `swarf.nut-slot` (the slot ends inside the part),
  `swarf.nut-no-way-in` (from the far side or by a slot into a closed hollow, where no nut can get in),
  `swarf.nut-overlap` (pockets or slots running into one another), `swarf.nut-size`, `swarf.nut-wrong`; warned: `swarf.nut-wall`, `swarf.nut-floor`,
  `swarf.nut-slot-beyond`, `swarf.nut-face`, `swarf.nut-way-in` (a hollow whose openings can't be measured simply). The print checks say a ceiling with a hole through it
  (`swarf.print-bridge-hole`) and a flat skin (`swarf.print-flat-skin`).
- **Holes for screws:** `op.hole` (at: a sketch whose points are the hole centres, a point `(0 mm, 0 mm, 8 mm)`, or a
  list of points; target: the solid; kind `Plain`, `Counterbored` or `Countersunk`; size a screw, `M2` to `M12` or
  `#4-40` to `3/8-16`, or `Custom` with diameter, head, bore and angle; fit `Clearance` or `Tapping`; extent `Through` or
  `To a depth` with depth). Draw the points in a `sketch.drawn` (`point a (-20, 0)`, `fix a` …) whose own `plane` is
  the face to drill (`plane=faces(@plate: .GroupBy(Axis.Z).Last())`); each hole goes into the face its point lies
  on, and a new Hole after it fills in its target from that face. Prefer it to a cylinder cut for screw holes: the standard sizes are filled in. **A size's figures are the
  document's own:** giving a size copies Swarf's row into the document's screw table, which is all a Hole reads, so the
  file means the same everywhere; `swarf table FILE` lists them, and `swarf table FILE M3 clearance=3.5mm` changes the
  document's M3 for every M3 hole (its source then says it was edited, and from what). A size given to a function's
  call that reaches a Hole inside it copies its row in too. A size the document has no row for is the Hole's error
  (`swarf.no-row`): `swarf table FILE M5` (the size alone) adds Swarf's row; choosing the size again doesn't. A row
  whose figures look like a slip (a clearance wider than its counterbore) warns, `swarf.row-figures`. The maker's own
  rows, kept in Swarf's preferences on this computer, are copied in ahead of Swarf's, and the reply says so;
  `mine=keep` keeps a document's row as the maker's own, `mine=forget` forgets one. A new Hole starts at M3, or #8-32
  in an inch document; a size's name and a Choice's options can't hold a comma or " of ", and are matched in any case
  and written as spelled (`m3` is `M3`). **Swarf's holes cut both ways from their start, for now:** a hole into the inside
  of one arm of a U goes through the other arm too, and a cross-hole beside a shoulder notches the shoulder; the node
  warns (`swarf.hole-cuts-behind`). Drill from the outside, or use a cylinder and a Cut there.
- **Text:** `sketch.text` (text, size: the em in mm, font: Liberation Sans unless another installed one is named, style,
  across, down, plane) gives the letters as a sketch: give it a face as its `plane` and extrude it with `result=Join` to
  emboss, or `result=Cut` to engrave. `lies=Along a path` with `path` (a sketch: an open line or one closed shape; or a `curve.of-edges` of one, for its `start`) runs it
  along that, `across` its start, middle or end (a closed one's top), `sits` on, astride or under it, `shift` further on,
  `reverse` from the other end, or round the inside of a closed one from its bottom; text that doesn't fit is refused
  (`swarf.text-past-path`). Hebrew, Arabic and the like are set from left to right in the order typed, unjoined, and
  warn (`swarf.text-right-to-left`): type them in the opposite order. A font file is brought in with the import tool, as
  a Text in it (`source=A file`).
- **Sketches:** every sketch is a `sketch.drawn`. Start one from a starter by name, its sizes as arguments:
  `Rectangle` (width, height), `Circle` (diameter), `Polygon` (sides, radius to its corners), `Slot` (centres, radius:
  a stadium, for links and slotted holes), `Rounded rectangle` (width, height, radius), `Trapezoid` (width,
  topWidth, height; the same both sides), each centred on its origin and fully
  constrained, its sizes named dimensions in it (`outline.width`). Or give a `drawing` whole (below). Lines and arcs that
  enclose nothing stay open curves, which `op.sweep` follows (its `sections`, a `value.list` of sketches, are what it passes through after `sketch`, each drawn on XY about the origin (at heights of their own only with Profile `Where it is`) and spaced along the path for you; its `rail`, a second curve beside the whole path, turns the profile's X to face it, not with `up`; `describe` then says its turn, tilt and the bend nearest to folding); `sketch.regions` for every area some curves enclose; then
  `op.extrude`, `op.revolve` (its axis, unless given, is `sketch vertical`, the sketch's own vertical: its plane's Y
  through its origin, on whatever plane the sketch is, a slanted face too, and it follows the sketch if its plane
  changes; `sketch horizontal` is its X; draw the profile to one side of it, or give a fixed axis, `Z`), or `op.loft` (a `value.list` of sketches drawn at their heights, each `plane` `XY + 15 mm` and so on, `between` `Smooth`, `Don't bulge` or `Straight`; every section the same number of holes; the first or last item may be a `value.vector`, which closes it to a point. `start` and `end`, not with Straight: `Free`, `Square to the section` (`start-taper`, positive leans in), `Along a direction` (`start-direction`), or `Carry on faces` / `Carry on faces, curvature too` with `start-faces=faces(@box: .GroupBy(Axis.Z)[1])`, the faces beside that section, never the one it is drawn on; `start-weight` for how far it goes on that way. Where it twists or a corner runs to the wrong one, name the points that join alike on every section, `a: name bottom.start` in each drawing, and give `joins=At named points`: one name on each says where to start, and the corners follow in order; for text, an import or a scaled or rounded sketch, `sketch.name-point` with `corner=edges(…)`, the two edges that meet there, after the last step that changes the sketch. `follow=Rails` with `rails=[@a, @b]` runs its sides along curves, each a node: a `curve.spline`, a `curve.of-edges`, a sketch of one open curve; each must cross every section's outline exactly, so end it on a corner or a `point.along`, not a rounded figure, and a point the rails run to must be over the middle of the sections (for a bow, end on a small section). `follow=A centreline` with `centreline=@path` keeps it square to a curve, each section placed square to it; `Rails and a centreline` does both. `ends=Joined in a ring` runs the last of three or more sections on to the first, never given twice; a ring has no start, end, rails or centreline, and sections that twist part of a turn on round it need `joins=At named points`; `describe` then says its bulge, its twist and how its sides lean at each end). For a surface with no thickness, `op.surface-loft`: a `value.list` of open curves (sketches of lines, arcs or splines, `curve.line` and the other curve nodes, or `select.edges`), all open or all closed, with a loft's `between`, `joins`, `start` and `end` but no taper. `op.patch` is a surface across a loop of edges, `edges=edges(@box: .GroupBy(Axis.Z).Last())` alone; `beside=Carry on faces` with `faces=faces(…)`, those outside the loop, for no crease (`Carry on faces, curvature too` bends as they do as well, and takes no `points`), and `points=[(0 mm, 0 mm, 12 mm)]` to pass through (a loop with sharp corners takes only a slight rise): `describe` says how close it came. `op.enclose` makes a solid of the faces that close round it, a `value.list` of surfaces, sketches of closed shapes and `select.faces`, with an extrude's `result` and `target`; a gap, or a narrow face left out, is refused, saying where and how wide. Only those two, `op.thicken` (`faces=@skin`; Out is the side `picture` says it faces), `op.split` (`plane=@skin`), `op.move`, `op.rotate`, `op.mirror` (`result=New solid`), the curves on faces below and a STEP or BREP export take a surface; anything else is refused, so thicken it first. A sketch is drawn on its `plane` (XY unless given:
  `plane=XZ`, `plane=XY + 5 mm`, or a flat face); `sketch.place` puts a finished one on another plane. On a face it
  lands by Swarf's frame: its origin the model's origin dropped onto the face, X along the model's X on a face nearer flat
  than upright, else Y up the model's Z; a `plane.of-face` with `origin=centre` as its plane puts its origin at the face's
  centre instead. A sketch on a face, extruded, joins (or cuts) the solid the face is of. Its origin is the model's
  dropped onto the face, not a corner of it, so a hole drawn from it doesn't follow a corner when the part grows
  (holding a sketch to the model's edges isn't built yet): where that matters, use the `plane.of-face` at the centre.
- **Planes and axes** are values: `XY`, `XZ`, `YZ` (normals +Z, −Y, +X, as Kerf has them), `XY + 5 mm`, a plane node
  (`plane.offset`, `plane.of-face`, `plane.between`: midway between two parallel flat faces, `faces=faces(@plate:
  .ParallelTo(Axis.Z))` for a plate's top and bottom, refused if they aren't parallel, `swarf.faces-not-parallel`;
  `plane.of-sketch`: a sketch's own plane, carried with it), or one flat face; `X`, `Y`, `Z`, an axis node
  (`axis.of-edge`, `axis.of-face`, `axis.through`, `axis.along`: through a point along a direction vector,
  `axis.of-sketch`: a named sketch's `vertical` or `horizontal`), one straight edge (a sketch's line too), one round face
  (a hole's axis), or one flat face (its normal, through its centre); and for `op.revolve` alone, which takes a sketch,
  `sketch vertical` or `sketch horizontal`, its own sketch's (refused anywhere else: elsewhere, `axis.of-sketch`).
  `op.rotate`, `op.mirror`, `op.split`, `op.draft`, `op.revolve`, `op.pattern-circle`, `op.pattern-line` (its direction)
  and `sketch.place` take one: `op.mirror plane=faces(@part:
  .GroupBy(Axis.X).Last())` mirrors about a side; `op.rotate 'axis=faces(@part: .Where(GeomType.Cylinder))'` turns about a hole.
  A positive angle turns anticlockwise seen from the axis's tip. An axis from an edge or a face has two ways along it, and
  says which it points: `towards +X` after the selector (or `-X`, `+Y`, `-Y`, `+Z`, `-Z`; an `axis.of-edge` or `axis.of-face`
  node's `points`, `plus-x`). Leave it out and it is filled in as you set it: up (+Z), or for a level one towards +X, or else
  +Y. It is kept as the model changes, and filled in anew when you set another edge or face. A way is also read as `-X`, `minus-x`
  or `towards -X`. Where the line has come within 5° of square to its way, the node is an error, `swarf.axis-way`, that names the
  two to choose from: set it again, with one or as it was. Where one change turned the line by 30° or more, a warning says so: the axis
  may now point the other way along it, so check it (`remember` accepts it). A line turned by 180° in one change can't be told. X, Y and Z have
  no `-Z`: give a negative angle (Rotate, Revolve and Pattern round a circle all take one).
- **Points and curves in space:** a point is a vector, typed or from a node: `point.along` (curve; `measured` `part`, 0 to
  1 of its length, or `distance`; `reverse`) and `point.meeting` (curve, face; `which` `only`, `first`, `last` or
  `number`: one that meets the face several times is an error listing the places until you choose). Curves:
  `curve.line` (start, end), `curve.polyline` (points; `ends` `open` or `closed`), `curve.spline` (points; `ends` `open`,
  `leaves`, `arrives`, `both` or `closed`, with directions `leaves` and `arrives`), `curve.of-edges` (edges, a sketch or a curve; `start`; `reverse`),
  `curve.helix`. Each is a path for `op.sweep` and `op.pattern-path`. Points are a list, `points=[(0 mm, 0 mm, 0 mm),
  @corner, (width, 0 mm, 5 mm)]`, or a node that gives a list; don't give the first again to close one. Picked edges
  start at the lower end (level, towards −X, else −Y), and a closed loop at its corner furthest towards +X (then +Y). The
  node remembers which end or corner of the part that was, and `point.meeting` which place it took of how many: where an edit
  above changes it, or it can't be told, it warns (`swarf.selection-changed`: "The loop now starts at …") and still gives the
  point by its rule. If it's right, `remember` the node; if not, set
  `reverse`, `which` or `number`, which is a new choice.
  **Curves from other curves and from faces:** `curve.bridge` (from, to: a curve joining the two smoothly; `from-where` and `to-where` `nearer`, `start`, `end` or
  `part` with `from-part`; `meets` `bending` or `smooth`), `curve.on-faces` (curve, faces; `way` `along` a `direction`, or `square`), `curve.where-faces-meet`
  (first, second: one face each), `curve.from-views` (first, second: sketches; `first-along`, `second-along`, the ways they are seen) and `curve.opening` (faces: the
  hole left in them, ready for `op.patch`'s edges). Where there are several, the last four are an error listing them until `which=near` with a point `near`
  (`curve.opening` has `largest` too).
  **To choose where a curve starts,** give `curve.of-edges` a `start` and use that curve: `op.sweep`, `op.pattern-path`,
  `sketch.text` and the points along it then start there. Best is one edge that ends at the corner and nowhere else on the curve
  (`start=edges(@box: .ParallelTo(Axis.Z).GroupBy(Axis.X)[0].GroupBy(Axis.Y)[0])` for a rim's corner); or a point on the
  curve (`@point`, from `point.along`, or typed), which may be part-way round a closed one. An open one takes only an end, and then not
  `reverse`. A point up to a hundredth of the curve's size off it is moved to the nearest place (an open one's nearer end), with the
  warning `swarf.start-moved` saying how far: check it is the place you meant. Anything else is an error (`swarf.start-off-curve`, `swarf.start-not-a-corner`, `swarf.start-not-an-end`,
  `swarf.start-unclear`, `swarf.start-and-reverse`), never the usual start.
- **Join, cut or intersect in the same node:** `op.extrude` and `op.revolve` take `result` (`New
  solid`, `Join`, `Cut`, `Intersect`) and `target` (the solid). Use them instead of a separate `op.join` or `op.cut`:
  a boss is `result=Join target=@plate`, a pocket or hole `result=Cut target=@plate`. Cut and Intersect go into the
  material (against the face's or sketch plane's normal), so the distance is a depth; a negative distance goes the
  other way. When the faces or sketch lead back to a solid (faces of it, or a sketch placed on one of its faces), Swarf
  fills in that target and joins by default; give `result=Cut` to cut, or `result="New solid"` to keep it separate (to
  pattern or mirror it, say). A free sketch on a plane stays a new solid unless you give a result and target.
- **Values:** `value.number` (name it, and use it by name; `swarf parameter FILE NODE on` makes it a parameter of the
  graph), `value.boolean` (Yes or no), `value.choice` (a **Choice**: `value="M3 of M3, M4"`, the option it holds and
  the options it offers; give it to a node's choice by name, `size=@screw` or `kind=@finish`, and make it a parameter,
  so one change sets every node that uses it; each of its options must be one the node's choice has). **Any number can be an expression:** `value="inputs.length - 2 * wall"`,
  `length="wall * 3 + 2"`, `count="floor(inner / 15)"`; names bare or with `@`; `+ - * /`, brackets, `min`, `max`,
  `abs`, `round`, `floor`, `ceil`, `sqrt`, `sin`, `cos`, `tan` (of angles), `asin`, `acos`, `atan`, `atan2`, `pi`, and
  `pass` in a loop. Write units on lengths (`wall + 2 mm`). A Number holding a count or an angle says so: `kind=number`,
  `kind=angle`.
  **A condition is an expression too:** an If's `condition="width > 30 and not (holes = 4)"`, or a `value.boolean` (Yes
  or no) node for one used by name; `< <= = != >= >`, `and`, `or`, `not`, brackets, `yes`, `no`.
- **Program:** `flow.if`, `flow.switch`, `flow.repeat` (repeat a count of times, each pass on the last pass's result),
  `flow.while`, `flow.until`, `value.group` (a group), `value.list`. Add nodes into a block with `--into 6.body`.
- **From:** an If, a Switch and each loop has an input `from`, what it works on. A new one is given the node before
  it; give another with `from=@plate`. An empty branch gives it; inside a branch, the If's own name means it
  (`shape=@choose`). With no `from`, an empty branch, or a node inside that refers to the If, is an error saying so.
  Groups and lists have none.
- **Loops in practice:** the loop's `from` is what the first pass starts from. Inside the body, the loop's own
  name is its running result: name the loop (`--name drilled`), then each pass can `Cut target=@drilled tool=above`;
  `pass(@drilled)` counts the passes from 0. The loop's result is its body's last node, so while the body is half built
  the graph's result may be a number or a lone cylinder: that's expected until the body ends with the shape.
- **Functions:** `swarf function FILE Hole shape:solid "at:vector=(0, 0, 0)" "diameter:length=6 mm"` (a default is
  any number, expression of numbers or vector that names no node); add its nodes with
  `--into hole:`; call it like an operation (`swarf add FILE Hole at="(20, 0, 0)"`); inside, use `input(diameter)`. Until it is called,
  its nodes that use an input with no default say "no default to preview with": that's expected, and goes once a call
  gives them values (Swarf previews a function with its first call's inputs).

## Example: a plate with rounded corners and a hole

```
swarf new plate.swarf
swarf add plate.swarf Box length="80 mm" width=50 height=8 --name plate
swarf add plate.swarf op.fillet 'edges=edges(@plate: .ParallelTo(Axis.Z))' radius=6   # the plate's upright edges
swarf add plate.swarf Cylinder radius=7 height=60 --name bore
swarf add plate.swarf Cut                     # its tool is bore, the node before; its target the filleted plate above it
swarf render plate.swarf --out plate.png
swarf check plate.swarf
```

## Handing over

Tell the maker what you built, the nodes that matter (by name), and anything Swarf warned about. Your nodes show in Swarf
with a mark until the maker edits or accepts them; if the file is open in Swarf, it offers to reload it.
