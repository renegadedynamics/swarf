# Plan: format 4, the breaking changes in one window

*Written 19 November 2026, after the gap analysis against other CAD programs, at the owner's direction the same day:
remove anti-patterns early, break the file format and the integrations where that gives a sounder base, and reach 1.0
with no limiting legacy. The owner's terms: nothing is off limits so long as each changed convention is recorded and
reported; old files need not load and no migration is wanted; `release/0.1` is ignored; Kerf may be changed by pull
request where Swarf needs it. Line references are to `main` at `8399e3b`. Findings marked "run" were confirmed by
running the code on that commit.*

This document settles every breaking change to Swarf's model, its file and its integrations, so that they land
together and the format then holds steady to 1.0. It decides; it doesn't survey. `conventions.md` isn't changed here:
each pull request below changes the conventions it implements, in the same change (CLAUDE.md). The interface work
that follows (drawing in context, handles, the problems list) builds on these decisions and is planned in the roadmap,
not here.

**What must survive** (and does): the model at any node, selectors you can see, errors as values, the checks for
operations that did nothing, reordering that can't break the model, control flow and functions, the C# export, no
modes, and a plain-text file.

## The decisions in one line each

| # | Decision |
|---|---|
| D1 | Every input is stored as a reference to a node by id. "The node above" is a default when a node is made and a way of showing a reference, never part of the structure. |
| D2 | Adding a step continues its chain and says so; deleting a used node is asked first and hands its users on; a plain move never changes what any node uses; Shift splices. |
| D3 | If, Switch and the loops take an input, **From**: what an empty branch passes through and what a loop starts with. |
| D4 | A selection is an argument of its own kind and knows the shape it was selected from. Fillet, Chamfer, Shell and Draft lose their separate Shape. |
| D5 | Selector steps are Swarf's own set, stored as data. Four are Kerf's; four are new: made by a node, of these faces, tangent chain, nearest a point. |
| D6 | A selection always stores what it selected when made, element by element, so a different edge of the same size is noticed and the old selection can be drawn. |
| D7 | No selection is ever chosen for the maker. A new Fillet arrives asking for edges, with rules offered. |
| D8 | A number keeps the unit it was typed in (mm, cm, m, in, ft, degrees). A document has a length unit. A decimal comma is read where a field holds one number. |
| D9 | A vector is three numbers, each an expression. Vector literals leave the file. |
| D10 | Planes and axes are values. Mirror, Split, Draft, Place, Rotate and Pattern round a circle take one, not a choice of three through the origin. |
| D11 | A Sketch takes a plane (a standard plane, a plane value or a flat face), may hold references to model edges, has an origin to snap to, and starts empty. |
| D12 | One operation per idea: one Extrude, one Move, one Join, Cut and Intersect for solids and sketches, one Place. Eight operations go. |
| D13 | Defaults that don't surprise: primitives stand on the XY plane, round primitives are sized by diameter, a new Cut takes the right operands, an empty intersection is an error. |
| D14 | One word per idea, in the code, the file, the guide and the tools: Group, Join, Target, Vector, Path, Arc angle. Graph and Node stay. |
| D15 | A choice is stored by a stable key, not by the words shown. |
| D16 | The file is format 4, read strictly. Operation versions go back to 1. From 1.0, every version opens every earlier file from 4 on, checked against a kept set of files. |
| D17 | An error is data: a code, what failed, which entities, what to try, the kernel's own words kept as detail, and the node that is the root cause. Warnings likewise. |
| D18 | Screw sizes are an editable table that fills in a Hole's numbers, which the node then holds. Export tolerance is Swarf's own setting, saved with the document. |
| D19 | The assistant tools, the command line, the MCP server and the C# export follow, each in the pull request that changes what they show. Show is unaffected. |
| D20 | Considered and left alone: the words Graph and Node, the last node as the result, functions kept in their file, the tools' selector text. |

## D1. Inputs are references by id

**Today.** An argument can be `Above`, "part of the structure" (`Graph.cs:46`; C7: "If a row is inserted between, a
row that takes the row above now takes the new one. This is deliberate"). The evaluator resolves it to the node before
in the block, whatever that node makes (`Evaluator.cs:216`, `:646`), so a Number placed between a Box and its Fillet
gives the Fillet a number. `Graph.InsertAfter` and `Graph.Remove` (`Graph.cs:252`, `:268`) change what the next node
takes without a word, and the Delete key asks nothing (`Commands.cs:147`; run). Moves were given a whole mechanism to
contain the same effect (`Moves.cs`: Carry and Relink, runs "joined by the node above"). In the shipped bracket, six
inputs are `Above` and six are references by id (`Examples.cs:9-28`): the two already live side by side.

**The change.** `Above` goes from the model, the evaluator, the file and the export. Every input that isn't a literal
or an expression is a `NodeReference` (or a path from one), as named references are now. What remains of "the node
above":

- **A default.** A new node's subject (below) is given the node it's added after, as now.
- **A display.** When a node's subject is the node directly before it in its block, the list joins them with the rail
  it draws today and leaves the input out of the row's text. Otherwise the row names its input. The inspector always
  names it ("Target: plate"), with an arrow when it's the node before. There is no "The node above" source to choose.
- **A shorthand** in the assistants' text (`shape=above`), read as the node before at the time of the call and stored
  by id.

A parameter that takes the node above (`Parameter.TakesAbove`, `Operation.cs:28`) is renamed the operation's
**subject** (`Parameter.Subject`): what the operation works on, and so what a chain is made of. At most one per
operation, as now.

Names are given on demand. A referenced node directly before its user needs no name. When an edit leaves a reference
pointing further away and its node has no name, the node is named in the same undo step (`Graph.EnsureNamed`, as
`Commands.Reference` does today).

**Why.** Silent re-linking stops being a fault to catch at each edit and becomes impossible: nothing an edit doesn't
touch can change meaning. A file's diff shows every change of input, where today an inserted node changes its
neighbour's meaning invisibly. The C# export already writes every input by name. And the vision's promises hold or get
stronger:

- *A row works on the row above by default; the chain needs no wiring.* Kept: the default is unchanged. What changes
  is that the wiring, once made, is recorded.
- *Reordering that can't break the model.* Stronger: no move can change what a node uses (D2).
- *The model at any node.* Untouched.
- *Control flow and functions.* A block's nodes already refer to their owner to mean "what this block works on"
  (`Evaluator.cs:698`); D3 makes that the only way. A function's body uses its inputs, as now.

**Touches.** `Graph.cs` (the `Above` record), `Evaluator.cs` (`Seed` kept only for D3), `GraphFile.cs:149`,
`CSharpExport.cs` (the `Above` cases and `Context.Seed`), `Commands.cs`, `Tree.Above` (becomes "is the node before",
for display), `Moves.cs`, `References.cs`, `Relations.cs`, `ArgumentText.cs`, the graph panel's rails and row text,
the inspector's sources, every example and starter, `tests/files`, the guide's the-graph page and tutorials.
**Conventions:** C7 (the bullet "The row above is part of the structure" is reversed), C11 (`TakesAbove` becomes the
subject).

## D2. What add, delete, duplicate, paste and move do

One rule decides who follows a chain: a node **continues** P when its subject is P (directly, or through a selection
of P, D4).

**Add.** A node N added after S:

1. N's subject is S if S makes what the subject takes (a group counts as its shape). Otherwise it is the nearest node
   above S in the same block that does, then what the block is From (D3). If there is none, the subject is left
   missing and the node says "Needs a solid". Numbers and selector nodes are stepped over, so a Number in a chain no
   longer breaks it.
2. Join, Cut and Intersect, which have a target and a tool: the **tool** is S, and the **target** is the nearest
   solid above S that S isn't made from. This is the order makers build in (the body, then the tool, then Cut), and
   it is the order the tutorial corrects by hand three times today. The inspector offers **Swap**.
3. If N has a subject P, the first node below N in the same block that continues P now continues N: every reference
   to P in that node becomes N. Nothing else changes. This is what `AddForSelection` already does on purpose
   ("the nodes that worked on it work on the new node's result, as inserting a step in a chain should",
   `Commands.cs:618`). It isn't asked; it is **said**, on the status line ("fillet1 now rounds chamfer1's result"),
   and the changed input is marked in the row until the next edit. One undo step.
4. If N has no subject (a Box, a Cylinder, a Sketch, a Number), nothing below changes, ever. Inserting a Cylinder
   under a plate can no longer hand the cylinder to the plate's Fillet.

**Delete.**

- A node nothing uses is deleted at once.
- A node something uses is **asked first** (the owner's rule of 17 November, with "Don't ask again"), naming its users
  and what becomes of them. If the node has a subject its users can take, they take it: deleting a Fillet from a chain
  leaves the next step working on what the Fillet worked on. If not (a Box, or a kind that doesn't fit), the users'
  inputs are removed and they say what they need. A reference to a node that isn't there is never left in the graph.
- The assistants' delete does the same without a question, and its reply lists every input changed or left missing.

**Duplicate** (new; needed by the roadmap's node editing): a copy with new ids directly below the original, named
`name2`. References inside the copy point inside the copy; references out are kept. Nothing takes the copy: it's a
branch until the maker uses it.

**Paste** follows duplicate. A reference the pasted nodes can't see from where they land is removed and said.

**Move.**

- **Plain** (drag, Alt+arrows): the node moves and every reference stays, so no move changes what any node uses. The
  one constraint is C7's: a node can't sit above what it uses. So what a node uses is carried up with it and what
  uses it is pushed down, as `MoveMode.Carry` does now, but from real dependencies alone. "Runs joined by the node
  above" stop being a rule and remain a picture: a run is adjacent nodes each continuing the last.
- **Splice** (Shift; replaces `MoveMode.Relink`, `Moves.cs:16`): the node is taken out of its chain and put into the
  chain where it lands, as delete and add would: its old followers take its subject, it takes the node before its new
  place, and the node that continued that one continues it. Asked first, naming the nodes whose input changes, as
  re-linking is now. Only a node with a subject can be spliced.
- Into and out of groups, lists, ifs and loops: `References.Rewrite` as now.
- The assistants' `move` is the plain move and never changes an input. To change one they `set` it.

**Why.** The audit's first quiet failure, and anti-patterns 1, 6 and 12, close by construction. The moves the owner
shaped on 17 and 18 November keep their gestures and their feel; what's underneath them gets smaller.

**Touches.** `Commands.cs` (`NewNode`, `AddNode`, `AddInto`, `AddForSelection`, `DeleteNode`, new `Duplicate`),
`Moves.cs` (Relink becomes Splice; `Dependencies` loses "above"), `MainView` (the delete question, the status line),
`GraphPanel` (rails from dependencies), `AssistantTools` (`Add`, `Delete`, `Move` replies), the guide.
**Conventions:** C7, C15, and the 17 November rule on asking first, which gains: *adding a step to a chain is said,
not asked; deleting or splicing what others use is asked.*

## D3. Flow nodes say what they work on

**Today.** The first node of a branch or a loop body takes "what the block starts from": the node above the owner,
found by position (`Evaluator.cs:216-239`). An empty branch "passes the node above through". The export refuses a loop
with nothing above it (`CSharpExport.cs:593`).

**The change.** `flow.if`, `flow.switch`, `flow.repeat`, `flow.while` and `flow.until` gain a parameter **From**
(`from`, any value, optional, the subject). It is what an empty branch gives, and what a loop's first pass works on.
Inside the blocks, a reference to the owner means "what this block works on": From, or in a loop the running result.
That reference exists today and is what the app writes for a block's first node from now on. An If with an empty
branch and no From is the error it is now. Groups and lists have no From: their nodes refer to outside nodes directly.

**Why.** It's D1 for blocks. A step inserted above an If changes the If's From by D2's rule, and the branches follow.

**Touches.** `Flow.cs`, `Evaluator.RunFlow`, `CSharpExport` (loops start from `from`), the programs-in-the-graph page.
**Conventions:** C8 (the running result's first pass).

## D4. A selection is an argument, and knows its shape

**Today.** A selector is an operation (`select.edges`, `select.faces`, at version 2, `BuiltIn.cs:466`) whose steps and
fingerprint are text parameters; written inline it is a versioned `Call` (`Selectors.cs:28`). The inspector's "A
selector" source builds a version-1 call the evaluator rejects (`Inspector.cs:376-404`; run). `EdgesValue` and
`FacesValue` hold the elements but not the shape they came from (`Value.cs:166`), so Fillet, Chamfer, Shell and Draft
take a Shape and a selection that names its own shape, and the two can disagree; Extrude, Thicken and Place on a face
take the selection alone.

**The change.**

- A new argument kind, `Selection`: what it selects (edges or faces), the shape it selects **of** (an argument, almost
  always a reference), its steps (D5) and what it selected when made (D6). It replaces the inline `Call`. There is one
  constructor, so a selector can't be built in an old form.
- `EdgesValue` and `FacesValue` carry the shape they were selected from.
- **Fillet, Chamfer, Shell and Draft lose `shape`.** Their subject is their selection; the solid is the selection's.
  One rule everywhere: a selection knows its shape. A hole or a fillet needs one input fewer.
- The nodes Edges and Faces keep their ids and have one parameter, `select`, holding a `Selection`: a named selection,
  as a Number node is a named number.
- In the file:

  ```json
  "edges": { "select": "edges", "of": { "node": "mcqe73p2a6" },
             "steps": [ { "step": "parallel", "to": { "axis": "Z" } } ],
             "expect": { "count": 4, "types": ["line"], "elements": [ … ] } }
  ```

- **C# export.** Where the exporter can follow a selection to its shape (an inline selection, a selector node, a
  named reference: nearly every graph), it writes Kerf's call as now: `Fillet(plate, plate.Edges()…, 6).Value`. Where
  a selection arrives through a function's input, a list or a branch, it is carried as a tuple,
  `(Part Of, ShapeList<Edge> Items)`.

**Why.** The redundancy could only ever be wrong, and it stands in the way of D2: with one reference to re-point,
continuing a chain can't leave a fillet's edges on one solid and its shape on another.

**Touches.** `Graph.cs` (the argument), `Value.cs`, `BuiltIn.cs` (Fillet, Chamfer, Shell, the selector operations),
`BuiltIn.Shaping.cs` (Draft), `GraphFile.cs`, `CSharpExport.cs`, `Selectors.cs`, `Commands.cs` (`UseSelection`,
`SetSteps`, `SolidBehind`), the inspector's selector editor, `ArgumentText` (the text form is unchanged:
`edges(@plate: .ParallelTo(Axis.Z))`), examples, `tests/files`. **Conventions:** C14, C9.

## D5. Selector steps are Swarf's, stored as data

**Today.** Steps are Kerf's C# text (`.GroupBy(Axis.Z).Last()`) held in a text parameter and read by a regular
expression (`SelectorSteps.cs:55`). Kerf has four steps; Swarf adds `.Numbered`. A step can't refer to a node, so
"the edges this cut made" can't be said.

**The change.** Steps are a list of objects in the file. A step's fields are arguments, written as arguments are
anywhere, so a step can take a reference and survive a rename.

| Step | In the file | Selects | In the tools' text |
|---|---|---|---|
| type | `{"step":"type","is":"line"}` | by geometry type | `.Where(GeomType.Line)` |
| parallel | `{"step":"parallel","to":{"axis":"Z"}}` | parallel to an axis (D10) | `.ParallelTo(Axis.Z)` |
| group | `{"step":"group","along":{"axis":"Z"},"take":-1}` or `"by":"length"` | one group along an axis or by a measure; `take` counts from 0, or from the end when negative | `.GroupBy(Axis.Z).Last()` |
| numbered | `{"step":"numbered","numbers":[3,7]}` | by number, alone, always warning (C14's last resort) | `.Numbered(3, 7)` |
| **made by** | `{"step":"made-by","node":{"node":"…"}}` | what that node's operation made or changed; with no node, the shape's own last operation | `.MadeBy(@cut1)` |
| **of** | `{"step":"of","faces":{…a selection…},"loop":"outer"}` | the edges round those faces: all, the outer boundary, or the holes | `.OuterEdgesOf(faces(…))` |
| **chain** | `{"step":"chain"}` | each edge carried on along the edges that meet it smoothly | `.Chain()` |
| **near** | `{"step":"near","point":{…a vector…},"count":1}` | the nearest to a point | `.Near(10, 0, 5)` |

"Top edges, but not the hole's rim" is now `of` the top face with the outer loop. "The rim this cut made" is `made-by`.

The first four are applied by Kerf and exported as Kerf's text, as now. The new four are applied by Swarf over Kerf's
topology, and exported as small helpers written into the exported class when used, as `HoleLocations` is. If Kerf's
`Selector` gains the steps, the export becomes Kerf's text and nothing in the file changes. Suggestions from picks
stay Kerf's `Selector.For`, with the new rules tried first.

**"Made by" comes from Kerf's history, not from comparing shapes.** Kerf's `Select.New` answers for Booleans, fillets,
chamfers, drafts and lofts; extrude, revolve, thicken, shell, mirror and the primitives record nothing, and asking
throws. The fix is a pull request to Kerf so that every operation records what it made (for a primitive, everything).
Swarf working it out by comparing a result with its input would be a second, weaker answer that the C# export
couldn't reproduce. Until Kerf has it, `made-by` over an operation that records nothing is an error saying so, never
a guess.

**Why.** The file no longer holds another library's method names, a step can name a node, and the rules a maker
actually means have words.

**Touches.** `Selection/SelectorSteps.cs`, `SelectorSearch.cs`, `Selectors.Describe`, the wizard, `ArgumentText`,
the picking-and-selectors page. **Conventions:** C14.

## D6. What a selection selected when made

**Today.** The fingerprint is `n=4;t=Line;c=…;s=…`, one box round the whole selection (`Fingerprint.cs`). It warns
when the count or type changes or the box moves by more than its own size (`:81`). A selector made from the palette is
stored with an empty fingerprint and can never warn (`Selectors.cs:28`; run). On a box narrowed from 20 to 14 mm,
sixteen pairs of numbered picks accept a different edge in silence (run).

**The change.** `expect` holds the count, the types, and up to 64 elements, each with its type, its centre and size
**relative to the shape's bounding box** (so a box made taller doesn't warn), and its centre in millimetres (so the
app can mark where the old selection was, beside the new one). It warns when the count or types differ, or when the
elements, matched nearest first, include one that moved by more than a tenth of the box or changed size by more than
half. Those two thresholds are constants with tests: the sixteen pairs above must warn; a box made taller, wider or
moved must not.

**A selection is never stored without `expect`.** The command or tool that sets a selection works it out from the
current result. Where it can't (the shape failed), it stores `"expect": "unset"`, which is itself a warning on the
node until **Remember this selection** or the first good result fills it. The file reader refuses a selection with no
`expect`.

**Touches.** `Fingerprint.cs`, `BuiltIn.Select`, `Commands` and `AssistantTools` (every place a selection is set),
`Shown`/`SketchMarks`-style marks for the old selection. **Conventions:** C14.

## D7. No selection is chosen for the maker

**Today.** A new Fillet takes "the top edges of the node above" (`Commands.cs:131-145`, `Selectors.cs:25`). After a
through hole that is four lines and the hole's circle, and the bracket example's second fillet rounds the boss's rim
and the bore's mouth together (run). Shell opens "the top" and Draft tilts "the faces halfway up"
(`Parameter.DefaultSteps`, `Operation.cs:48`).

**The change.** A node made without picks gets no selection. It says "Needs edges: pick them, or choose a rule", the
view goes straight to picking for that parameter, and the operation's rules are offered with what each would select
("Outer top edges · 4", "All edges · 12", "Made by cut1 · 2"). Nothing is rounded until the maker picks or chooses.
`Parameter.DefaultSteps` becomes `Parameter.Suggestions`; `Selectors.Top` as a default goes. A node made from picks
takes the picks' rule, as now. An assistant must give the selection, and `check` says when it hasn't. The examples
are rewritten to say what they mean.

**Why.** A loose rule applied quietly is the audit's second quiet failure. C22 already has the principle: an input
you can see, never a guess.

**Conventions:** C14.

## D8. Numbers keep their units

**Today.** Lengths are millimetres, angles degrees. `2,5`, `1 in` and `2 cm` are rejected; `25mm` and `3 * 2` are
accepted (`Expressions.cs:127`, `ArgumentText.cs:271`; run).

**The change.**

- A number literal keeps the unit it was typed in: `{"number": 1, "unit": "in"}`. Its value is millimetres or degrees,
  as now. Units: `mm`, `cm`, `m`, `in`, `ft`; `deg` (typed `°` or `deg`). Shown as typed, in expressions too:
  `2 in + 3 mm`.
- A document has a length unit, `"settings": {"units": {"length": "mm"}}`, `mm` or `in`: what a bare number in a
  length field means, and what results and dimension labels are shown in. Changing it never changes geometry.
- A decimal comma is read where a field holds one number, alone or with a unit (`2,5`, `2,5 mm`). Inside an expression
  or a list a comma separates, and `min(2,5)` is two numbers; a field that could be read both ways is refused, saying
  why. Numbers are always shown with a point.

**Touches.** `Graph.cs` (`Literal` gains the unit), `GraphFile.cs`, `Expressions.cs`, `ArgumentText.cs`, the
inspector's number editor, `NodeText`, the C# export (always millimetres, the typed value in a comment where it
differs). **Conventions:** C10.

## D9. A vector is three expressions

**Today.** `VectorValue` is three doubles (`Value.cs:97`), written to the file as a literal (`GraphFile.cs:223`). An
inline `value.vector` call with expressions already evaluates and round-trips; the limit is the inspector, whose three
boxes take plain numbers, ignore `2,5` without a message, and show a valid inline vector as a red "Unknown selector"
(`Inspector.cs:626`; run).

**The change.** A vector argument is always an inline `value.vector` (three number arguments, each any expression) or
a reference to a node that gives a vector. The vector literal leaves the file. The inspector's three boxes are
expression boxes. A sketch's drawn positions and label offsets, which are where the maker drew and never expressions,
become two-number literals: `{"point": [40, 0]}`.

**Conventions:** C10.

## D10. Planes and axes are values

**Today.** C10 lists planes and axes among the values; they were never built. A plane is a choice of XY, XZ or YZ with
an offset, on Place on a plane, Mirror, Split and Draft (`BuiltIn.Sketch.cs:318`, `BuiltIn.Patterns.cs:19`,
`BuiltIn.Shaping.cs`). An axis is a choice of X, Y or Z through the origin, on Rotate and Pattern round a circle
(`BuiltIn.cs:201`). So nothing can be mirrored about a face, turned about a hole's axis, or drawn on a plane of the
maker's own. This is the limiting decision the gap report missed, and placement, patterns and sketching in context
all wait on it.

**The change.**

- Two value kinds, `Plane` and `Axis`, with literals `{"plane": "XY"}` and `{"axis": "Z"}`. A point is a vector from
  the origin; there is no separate kind.
- Operations that make them, written inline or as named nodes (a work plane is a named `plane.…` node):
  `plane.offset` (a plane, a distance along its normal), `plane.of-face` (one flat face; its origin: the model's, or
  the face's centre), `axis.of-edge` (one straight edge), `axis.of-face` (a cylinder's or cone's axis), `axis.through`
  (an axis moved to pass through a point). More can be added without breaking anything.
- **Where a plane goes, one flat face may be given; where an axis goes, one straight edge or one round face.** The
  evaluator converts, as it converts a group to its shape (`Evaluator.cs:618`). Anything else is an error saying what
  was given.
- Each `plane` + `offset` pair becomes one `plane` parameter, each axis choice one `axis` parameter. Kerf's normals
  stand (XZ's is −Y).
- **A face's frame**, used wherever a face stands for a plane: the normal is the face's, out of the solid; the origin
  is the model's origin dropped onto the plane; Y is the model's Z dropped onto the plane and X is Y × normal, unless
  the normal is along Z, when X is the model's X and Y is normal × X. This gives XY, XZ and YZ on a box's top, front
  and right faces, keeps every side face upright, and doesn't move when the face is resized: only when its plane
  moves. One function in Core, exported as a helper.

**Touches.** `Value.cs`, `Operation.cs`, new `BuiltIn.Planes.cs`, Rotate, Mirror, Split, Draft, Place, Pattern round a
circle, the selector steps' axes, `GraphFile.cs`, `CSharpExport.cs`, a plane and an axis editor in the inspector,
`ArgumentText` (`XY`, `XY + 5 mm`, `Z`, `faces(…)`). **Conventions:** C10, C20 (planes).

## D11. What a Sketch takes

**Today.** The Sketch node has no parameters (`BuiltIn.Sketch.cs:47`). It is drawn in world XY and moved afterwards
by Place on a plane or Place on a face, whose origin is the face's centre and whose turn the maker can't set
(`BuiltIn.Sketch.cs:338`). A new sketch arrives as a 40 × 20 rectangle to delete (`Commands.cs:74`). The solve goes
from nodes to the text form to Kerf (`Evaluator.cs:313`, `SketchNodes.cs:790`).

**The change.**

- **`plane`** (a Plane, default XY): a standard plane, a plane value, or one flat face by a selection, with D10's
  frame. The sketch's result is placed on it. Its named values (`base.width`, `base.bottom.length`) stay in the
  sketch's own coordinates. Following a sketch back to its solid, for an Extrude's target or a Hole's, goes through
  this face, as it goes through Place on a face today.
- **References.** A new node in a sketch, `geometry.reference` (Reference): `of` is a selection of exactly one model
  edge, projected onto the plane as fixed reference geometry by Kerf.Sketching (0.9.0 projects a solid's edges and
  points; what it can't project is refused, saying so). Its result is a line's or an arc's, so constraints and
  dimensions use it as they use any geometry (`ref1.end`). It has `expect` like any selection, so a model change that
  moves it elsewhere warns. Ellipses and splines, which Kerf.Sketching 0.9.0 also has, are further `geometry.…`
  operations and can be added without breaking a file.
- **`origin`**: a fixed point every sketch has, with no node, reserved as a name inside sketches. The starters hold
  themselves to it, in place of a construction point fixed at (0, 0).
- **An empty sketch is a value**: no nodes, "an empty sketch", no error and no warning. What needs faces says it has
  none, as now. A new Sketch starts empty and goes into sketch mode; with a flat face picked, that face is its plane.
- Its id becomes `sketch.drawn` (D14).
- **The solve is built from the nodes,** not through the text. The text form stays what the tools read and write.
  This isn't a format change; it comes first so that references and the origin are added once.

Drawing with the model in view, snapping, and editing dimensions in place are the roadmap's next phase; they need
nothing more of the format than this.

**Touches.** `BuiltIn.Sketch.cs`, `Sketching/SketchNodes.cs`, `Drawing.cs`, `Starters.cs`, `ConstrainedSketches.cs`,
`Evaluator` (the sketch case), `SketchMode.cs` (the drawing plane is the sketch's), `Commands.NewNode`,
`Commands.SolidBehind`, the export, the sketches page and tutorials 2 and 3. **Conventions:** C20.

## D12. One operation per idea

**Today.** An operation has one fixed output kind (`Operation.cs:165`), so what works on solids and on sketches exists
twice, and some ideas exist twice for other reasons.

**The change.** `Operation.OutputFollows` names an input whose kind the result has. With it:

| Stays | Takes | Goes |
|---|---|---|
| **Extrude** `op.extrude` | `profile`: a sketch, or a selection of faces | `op.extrude-sketch` |
| **Move** `op.move`, **Rotate** `op.rotate` | a solid or a sketch | `sketch.move` |
| **Join** `op.join`, **Cut** `op.cut`, **Intersect** `op.intersect` | two solids or two sketches; the tool may be a list | `sketch.union`, `sketch.cut`, `sketch.intersect`, `op.union-all`, `op.cut-all` (`op.union` is renamed) |
| **Offset** `op.offset` | a sketch (solids can be added later) | (`sketch.offset` is renamed) |
| **Place** `sketch.place` | a sketch and a plane (D10) | `sketch.on-face` |
| **Text** `sketch.text` | gains `plane` | |

**Why.** Anti-pattern 8, and the palette: "cut" finds one thing. `Flow.ShapeOf`, the defaults in D2 and the export's
typing read `OutputFollows`.

**Conventions:** C11, C22.

## D13. Defaults that don't surprise

Every operation in `BuiltIn*.cs` was read for a default or a parameter that a maker wouldn't expect.

| Operation | Today | Format 4 |
|---|---|---|
| Box, Cylinder, Cone, Wedge, Sphere, Torus | Centred on the origin, so half of every part is below the bed (`BuiltIn.cs:84`) | A choice, **Origin**: `base` (the default: standing on the XY plane, centred over the origin) or `centre`. Kerf's alignment does both |
| Cylinder, Sphere, Cone, Torus, Helix | Sized by radius (`BuiltIn.cs:103`) | By **diameter**, as calipers measure and screws are named. A torus has a ring diameter and a tube diameter. Fillets and rounded corners stay radii |
| Join, Cut, Intersect | A new one takes the node above as Shape and has no Tool (`BuiltIn.cs:221`; run) | D2: the tool is the node above, the target the solid before it; Swap |
| Intersect | Solids that don't touch give an empty solid passed on with a warning (`BuiltIn.cs:272`; run) | An error, as a cut that leaves nothing already is. The same for sketches and for a feature's Intersect |
| Extrude | "Both ways" goes the distance each way, so the solid is twice the number typed (`BuiltIn.Sketch.cs:375`) | **Extent**: `distance` or `symmetric`, where the distance is the whole length. The choice is named so that `through-all` and `to-face`, which Kerf already has, are further values |
| Rotate, Pattern round a circle | About X, Y or Z through the origin | D10: any axis |
| Mirror, Split, Draft | A plane through the origin, and an offset | D10: any plane |
| Place on a face | Origin at the face's centre, turned as Kerf chooses | D10's frame; the centre by `plane.of-face` |
| Fillet, Chamfer, Shell, Draft | Edges or faces chosen for the maker | D7: asked for |
| Sketch | Arrives holding a rectangle | D11: empty |
| Hole | Its points are a parameter called `sketch`; its solid is `shape`; sizes come from a table in code | `at` and `target`; D18 |
| Text | Its alignment choices are stored as "Center" | D15: keys; shown as "Centre" |

Read and left as they are: a Cut or Intersect feature going into the material (C22); a pattern's count including the
original; a loop's variable counting from 0; a through hole's depth; Thicken's directions; Sweep's profile placing.

Kerf 0.9.0 already has what the roadmap's feature depth needs: extrude to a face, through all and tapered; chamfers
of two distances or a distance and an angle; scaling; STEP and STL import; DXF export. Each arrives as a new
parameter with a default, a new choice or a new operation, so none needs the format to change again. Threads are not
in Kerf: Swarf builds them from Helix and Sweep.

**Conventions:** C20 (shapes "drawn centred on the origin"), C22.

## D14. One word per idea

In the code, the file, the guide, the assistant tools and conventions.md alike. An operation's id says what its name
says.

| Was | Is | Where it changes |
|---|---|---|
| Object, `value.object`, `ValueKind.Object`, "properties" | **Group**, `value.group`, `ValueKind.Group`, "its named nodes" | The id was kept so 0.1's files would open; they don't |
| Constrained sketch, `sketch.constrained` | **Sketch**, `sketch.drawn` | The same |
| Union, Sketch union, Union all, and a feature's "Join" | **Join**, `op.join` | One word for adding a shape to another |
| Shape (a Boolean's first input) and Target (a feature's) | **Target** | The shape something is joined to, cut from or intersected with. **Shape** stays for what Move, Rotate, Mirror and the patterns work on |
| Extrude sketch; Move sketch; Sketch cut; Sketch intersection | **Extrude**; **Move**; **Cut**; **Intersect** | D12 |
| Offset (the `value.vector` node, and Move's parameter) | **Vector** (the node); **By** (`by`, Move's parameter) | "Offset" meant three things |
| Offset (a plane's) | part of the plane (`plane.offset`'s Distance) | D10 |
| Offset sketch | **Offset**, `op.offset` | The one meaning left: growing or shrinking a boundary |
| Sweep (an arc's dimension, `dimension.sweep`; an arc's `sweep`) | **Arc angle**, `dimension.arc-angle`; `angle` | Sweep is the feature |
| Outline (the kind, the category, `outline.helix`) | **Path**, `path.helix` | Only Helix still makes one, and a sketch of open curves is already called a path |
| Place on a plane, Place on a face | **Place** | D12 |
| Repeat's id `flow.for` | `flow.repeat` | Id matches name |
| "The node above" (an input) | the node's name | D1 |
| Fingerprint (shown to the maker) | "what it selected when made" | `expect` in the file |

**Kept on purpose:** Graph and Node (D20), Selector, Regions, Tool, Result, Group. Kerf's spelling `center` stays in
the names a path reaches (`circle1.center`), since they are the export's; what a maker reads is British.

**Conventions:** all of them, as a sweep: conventions.md's older text keeps its old words under its dated notes, and
gains a glossary at the top giving this table.

## D15. A choice is stored by a key

**Today.** A choice is stored as the words shown (`{"choice": "New solid"}`; `Value.cs:90`: "kept by name so files stay
readable"), and compared in code as those words. Rewording a label would break every file that holds it.

**The change.** A choice has a key (lower case, hyphenated: `new`, `join`, `cut`, `intersect`, `to-depth`, `centre`)
and a display name. The file and the code use the key. The tools read either and write the name.

**Conventions:** C11.

## D16. Versions, and the file

**Today.** Format 3 (`GraphFile.cs:25`). Every node and inline call carries a version. The selectors are at version 2
with no version-1 files left to read.

**The change.**

- **Format 4.** While this window is open the file also carries `"draft": n`, raised by every pull request that
  changes the format; a reader refuses any draft but its own, saying the file was made by a development build. The
  last pull request removes it.
- **Every operation's version is 1**, and code for older versions goes. `version` is written only when it isn't 1.
- **Read strictly.** An unknown field, operation, parameter, choice key or step is an error naming it and where. A
  newer format is refused, as now. Nothing is skipped quietly.
- A parameter node is `"parameter": {}`, an object, so ranges, steps and choices for a customiser can be added to it.
- New at the top: `"settings"` (D8's units, D18's export), and `"madeWith": {"swarf": "…", "kerf": "…"}`, for bug
  reports only.
- **The promise, from 1.0:** every later Swarf opens every file from format 4 on and gives the same model. Kept by a
  set of files, `tests/files/<format>/`, each with its results; a test opens every one with the current build.
  When an operation's meaning changes, its version rises and a migration upgrades old nodes as they are read
  (`Migrations` returns for the purpose). Until 1.0 the owner's terms stand: a break needs no migration, but after
  this window each one is recorded in conventions.md and reported.
- A way to write the kept files and their results again from the current build (`SWARF_REWRITE_CORPUS=1` on the
  test), so the pull requests below regenerate them and never merge them by hand.

An example, a filleted plate with a boss drawn on its top face:

```json
{
  "format": "swarf", "version": 4,
  "madeWith": { "swarf": "0.2.0", "kerf": "0.9.0" },
  "settings": { "units": { "length": "mm" } },
  "nodes": [
    { "id": "mcqe73p2a6", "name": "plate", "operation": "part.box",
      "arguments": { "length": { "number": 80, "unit": "mm" }, "width": { "number": 2, "unit": "in" },
                     "height": { "number": 8, "unit": "mm" } } },
    { "id": "j6dfdd3zv5", "name": "rounded", "operation": "op.fillet",
      "arguments": { "edges": { "select": "edges", "of": { "node": "mcqe73p2a6" },
                                "steps": [ { "step": "parallel", "to": { "axis": "Z" } } ],
                                "expect": { "count": 4, "types": ["line"], "elements": [] } },
                     "radius": { "number": 6, "unit": "mm" } } },
    { "id": "q8w2n5k7xr", "name": "boss", "operation": "sketch.drawn",
      "arguments": { "plane": { "select": "faces", "of": { "node": "j6dfdd3zv5" },
                                "steps": [ { "step": "group", "along": { "axis": "Z" }, "take": -1 } ],
                                "expect": { "count": 1, "types": ["plane"], "elements": [] } } },
      "blocks": [ { "name": "nodes", "nodes": [] } ] },
    { "id": "t4y9c3h6ps", "name": "part", "operation": "op.extrude",
      "arguments": { "profile": { "node": "q8w2n5k7xr" }, "distance": { "number": 4, "unit": "mm" },
                     "result": { "choice": "join" }, "target": { "node": "j6dfdd3zv5" } } }
  ]
}
```

(`elements` is shown empty for room.)

**Conventions:** C11, C13.

## D17. Errors and warnings are data

**Today.** `ErrorValue(Code, Message)` (`Value.cs:187`); warnings are strings (`Value.cs:34`). Kerf's text reaches the
maker as it is through `ErrorValue.From` (`Value.cs:195`), the selector steps (`SelectorSteps.cs:162`), the
evaluator's catch-all (`Evaluator.cs:915`), Draft, Loft, export and the solver's warnings (run). A failed node's
dependants each say "Not run" with no link to the failure. Kerf's diagnostics already carry a code and the shapes
involved (`Diagnostic.Shapes`: a fillet too large names all twelve edges); `ErrorValue.From` keeps the code and
message and drops the shapes.

**The change.** An error, and each warning (a `Notice`), has:

- `Code`, stable (`swarf.selects-nothing`, Kerf's own for Kerf's);
- `Message`: what failed, in plain words, naming the operation and the input;
- `Try`: what to do about it, where Swarf knows;
- `Where`: the edges, faces or points involved, Kerf's own carried through wherever Kerf names them, so the view can
  draw them and the tools can describe them ("edge 7, a 12 mm line at (0, 5, 10)");
- `Detail`: the kernel's own words, shown under the message, never in its place;
- `Cause`: on a "not run", the node whose failure is the root, so a list of problems shows one failure with what
  waits on it, root first.

One table in Core (`Explain`) turns a Kerf code, for a given operation, into Swarf's message and what to try. A code
it doesn't know reads "Kerf couldn't build this fillet", with Kerf's words as the detail. The two-argument constructor
stays, so the operations' own errors need no rewrite. A standing set of hard cases is kept as tests: a fillet of half
a face's width, three fillets at a corner, a shell of a filleted body, a pattern of a hundred.

The problems list, the failing edge drawn on the model, and `check` in the app are interface work on top of this.

**Touches.** `Value.cs`, `Evaluator.cs` (`Arguments`, `Safely`), `Results.From`, new `Explain.cs`, `NodeText`,
`AssistantTools.Check` and `Describe`, the results files, the errors-and-warnings page. **Conventions:** C10.

## D18. Tables are data

**Screw sizes. Today:** `Holes.Screws`, five rows in code (`Holes.cs:23`), chosen by a Size the node stores as "M3".

**The change.** A Hole always holds its own numbers (diameter, head diameter, counterbore depth, countersink angle)
and a label saying where they came from ("M3 · ISO 273 medium"; "M3, edited" once changed). Choosing a size fills
the numbers in. The table is a data file shipped with Swarf, each row citing its standard, M2 to M12 and the common
imperial sizes, plus a file of the maker's own in the preferences folder whose rows add to it or replace its rows.
Because the node holds the numbers, editing a table never changes a model already made, a file means the same on
every machine, and the C# export writes numbers. A printer's fit profile, later, is numbers in the graph that these
fields refer to: nothing here stands in its way.

**Export tolerance. Today:** Kerf's default deflection, unseen and unchangeable (`ShapeExport.cs:28`).

**The change.** Swarf's own settings: a tolerance (how far a facet may stand off the true surface) of 0.02 mm and an
angle of 15°, shown and editable when exporting. Once a document has been exported they are saved in it
(`"settings": {"export": {…}}`), so a later Swarf with other defaults exports the same mesh.

**Conventions:** C22 (holes), C13.

## D19. Integrations

- **Assistant tools, the command line, MCP** (one set of tools, `AssistantTools`): `above` is shorthand (D1); `add`
  says what now continues the new node (D2); `delete` and `move` say every input they changed, and `move` never
  changes one; selections keep their text and gain the four new steps (D5); numbers take the new units (D8); planes
  and axes are written `XY`, `XY + 5 mm`, `Z`, or a selection (D10); choices by name or key (D15); errors arrive with
  their code, what to try and where (D17). `operations` lists the merged set. The skill and the instructions shared by
  MCP and the chat panel are rewritten in the pull request that changes each. No tool is renamed.
- **C# export:** no `Above`; loops start from `from`; selections as D4; the frame, the new selector steps and holes as
  helpers written only when used; millimetres always. The rule stands: it compiles and gives the graph's result,
  checked by the tests over every kept file.
- **`Kerf.Swarf.Show` and the VS Code viewer:** unaffected. The scene file is at version 1 and has no legacy.
- **Kerf:** 0.9.0 breaks nothing in 0.8.0's API and is taken before F1. F11 needs its projected reference geometry.
  One pull request to Kerf is needed, before F7: history recorded by extrude, revolve, thicken, shell, mirror and the
  primitives (D5). Worth asking for, but blocking nothing: the four new steps in `Selector` itself. Request 11 is
  fixed in 0.9.0; request 12 isn't, so Swarf's own check for a sketch with no faces stays. C5 gains the owner's
  permission of 19 November 2026 in the pull request that first uses it.

## D20. Considered, and left alone

- **Graph and Node.** The gap report finds "Graph" an odd word for a list. The owner chose both words on 17 November
  and the rename was done at real cost. They stay one word each, everywhere. What a maker reads isn't in the file, so
  the vocabulary pass before 1.0 can test them on newcomers without a format change.
- **The graph's result is its last top-level node** (`ShapeExport.cs:59`). An explicit list of outputs can be added
  later without breaking a file.
- **Functions live in their file.** A shared library needs imports, which can be added.
- **The tools' selector text** keeps Kerf's spelling, which is also the export's.
- **Assemblies** (0.3.0) add operations and values; nothing here needs to change for them.

## Faults found on the way, outside the format

For the groundwork, not this window: Fix's empty optional "at" says "Needs an offset." and calls a point an offset;
the palette's Symmetric offers constraint nodes as points; the desktop saves no theme, no recent files and no
autosave. The inspector's "A selector" and "Unknown selector" faults go with D4 and D9.

## The work

Thirteen pull requests and one preparation in Swarf (and one in Kerf, for D5's history), each on a branch from
`main`, each mergeable on its own, none stacked.
Each updates the examples, `tests/files` (by regenerating), the guide's pages, the tools and conventions.md for what
it changes, and raises `draft`. "With" means the two own different files and may be open together; the second to
merge rebases and regenerates.

| # | Pull request | Decisions | Lane | Owns (chiefly) | After | With | Size |
|---|---|---|---|---|---|---|---|
| F1 | **File groundwork**: format 4 and `draft`; strict reading; versions to 1; choices by key; `parameter` object; `settings` and `madeWith`; the kept-files test and its rewrite switch | D15, D16 | Core | `GraphFile.cs`, `Operation.cs`, choice definitions and comparisons across `BuiltIn*.cs`, `tests/files` | | alone | M |
| F2 | **Names**: every rename in D14 that isn't a merge (ids, kinds, display names, parameter names), mechanically; conventions.md's glossary; `Inspector.cs` split into one file per editor, unchanged | D14 | all | everything, briefly | F1 | alone | M |
| S1 | **The sketch's solve from its nodes**, not through the text; no format change | D11 (prep) | Sketching | `Sketching/*.cs` | F2 | F3 | M |
| F3 | **Inputs by id**: `Above` gone; subjects; From on flow nodes; add continues a chain and says so; delete asks and hands on; duplicate | D1, D2 (add, delete, duplicate), D3 | Core | `Graph.cs`, `Evaluator.cs`, `Flow.cs`, `CSharpExport.cs`, `Commands.cs`, `Tree.cs`, `References.cs`, `ArgumentText.cs`, the graph panel's row text | F2 | S1 | L |
| F4 | **Moves on dependencies**: plain move, splice, rails as a picture; paste | D2 (move, paste) | Shell | `Moves.cs`, `Relations.cs`, `GraphPanel.cs`, `MainView` (questions) | F3 | F5, F8 | M |
| F5 | **Selections**: the argument; values carry their shape; Fillet, Chamfer, Shell and Draft lose `shape`; steps as data (the four there are); `expect` required | D4, D5 (form), D6 (never absent) | Core | `Selection/*.cs`, `Selectors.cs`, `Value.cs` (selections), `BuiltIn.cs` (features, selectors), `Inspector.Selectors.cs` | F3 | F4, F8 | L |
| F8 | **Errors as data**: the structure, causes, `Explain`, the hard cases | D17 | Core | `Value.cs` (errors), `Explain.cs`, `Evaluator.Arguments` and `Safely`, `AssistantTools.Check` | F3 | F4, F5 | M |
| F6 | **Numbers and vectors**: units kept, the document's unit, the decimal comma, vectors as three expressions, points for sketch positions | D8, D9 | Core | `Expressions.cs`, `ArgumentText.cs` (numbers), `Inspector.Numbers.cs`, `Inspector.Vectors.cs`, `GraphFile.cs` (literals) | F5 | F7 | M |
| F7 | **Rules and remembering** (needs the Kerf pull request for history, D5): the four new steps; `expect` by element, the old selection's marks; no selection chosen for the maker, suggestions | D5 (new steps), D6, D7 | Viewer | `Selection/*.cs`, `Commands.DefaultArgument`, `Shown.cs`, the selector editor and wizard | F5 | F6 | L |
| F9 | **Planes and axes**: the kinds, the operations, the conversions, the frame; Rotate, Mirror, Split, Draft, Pattern round a circle and Place converted; Place merged | D10, D12 (Place) | Core | `BuiltIn.Planes.cs`, `BuiltIn.Patterns.cs`, `BuiltIn.Shaping.cs`, Rotate, Place, `Inspector.Planes.cs` | F6, F7 | | L |
| F10 | **Operations**: `OutputFollows`; Extrude, Move, Join, Cut, Intersect and Offset merged; primitives' Origin and diameters; Boolean defaults and Swap; the empty intersection | D12, D13 | Core | `BuiltIn.cs` (primitives, Booleans, Extrude, Move), `BuiltIn.Sketch.cs` (the sketch duplicates), `BuiltIn.Program.cs` | F9 | F11 | L |
| F11 | **What a Sketch takes** (needs Kerf.Sketching 0.9.0): `plane`, references, `origin`, empty; sketch mode on the sketch's plane | D11 | Sketching | `Sketching/*.cs`, `BuiltIn.Sketch.cs` (the Sketch operation only), `SketchMode.cs`, `Starters.cs` | S1, F9 | F10 | L |
| F12 | **Holes and tables**: Hole's `at` and `target`, its own numbers and label; the hardware table and the maker's; export settings | D18 | Shell | `BuiltIn.Holes.cs`, `Holes.cs`, a data file, `ShapeExport.cs`, the export dialogue | F10 | F13's preparation | M |
| F13 | **Close the window**: `draft` removed; `tests/files/4` fixed as the first kept set; the promise written into C13; the skill, assistants.md, the guide's reference and the changelog swept; the export run over every kept file | D16, D19 | Shell | docs, `skills/`, `site/`, `CHANGELOG.md` | all | | M |

The order in short: F1, F2 (each alone), then F3 with S1, then F4, F5 and F8 together, then F6 with F7, then F9, then
F10 with F11, then F12, then F13. At most three are open at once, and the Core lane is the critical path. Lanes not
named in a row are free for work outside this document (the desktop's safety nets, the palette, the view's grid and
origin), which touches none of the files owned above except `MainView`, where F4's questions are small.

## Conventions this changes, for the owner

| Convention | Change |
|---|---|
| C5 | Kerf may be changed by pull request where Swarf needs it (owner, 19 November 2026); requests stay the usual route |
| C7 | "The row above is part of the structure" is reversed: inputs are references by id; the node above is a default and a display (D1) |
| C8 | Flow nodes take From; a group's id and kind are Group; Repeat's id (D3, D14) |
| C9 | Selections in the export; helpers for the frame and the new steps (D4, D5, D10) |
| C10 | Planes and axes built; numbers keep their typed unit; vectors are three expressions; errors and warnings are data (D8, D9, D10, D17) |
| C11 | Subject replaces "takes the row above"; `OutputFollows`; choices by key; versions back to 1 (D1, D12, D15, D16) |
| C13 | Format 4, read strictly; the promise from 1.0 and the kept files (D16) |
| C14 | A selection is an argument that knows its shape; steps are Swarf's, as data, with four new rules; `expect` by element and never absent; no selection chosen for the maker (D4 to D7) |
| C15, and the rule on asking first | Adding a step to a chain is said, not asked; deleting or splicing what others use is asked (D2) |
| C20 | A Sketch takes a plane, holds references, has an origin, starts empty; its id; the solve from nodes; shapes no longer "drawn centred on the origin, then moved" (D11, D13) |
| C21 | The tools' shorthand `above`; `move` never changes an input; structured errors (D19) |
| C22 | Target for Booleans too; Join; one Extrude; a Hole's numbers held in the node, sizes from an editable table (D12, D14, D18) |

Six of these reverse something the owner chose, and are worth a look before F3 starts: the node above as structure
(C7, deliberate when written); re-linking moves becoming splices (18 November); primitives no longer centred as
Kerf's are; "both ways" no longer build123d's; a new sketch no longer starting as a rectangle (18 November); and
`value.object` and `sketch.constrained` renamed.
