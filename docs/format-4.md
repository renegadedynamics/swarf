# Plan: format 4, the breaking changes in one window

*Written 19 November 2026, after the gap analysis against other CAD programs, at the owner's direction the same day:
remove anti-patterns early, break the file format and the integrations where that gives a sounder base, and reach 1.0
with no limiting legacy. The owner's terms: nothing is off limits so long as each changed convention is recorded and
reported; old files need not load and no migration is wanted; `release/0.1` is ignored; Kerf may be changed by pull
request where Swarf needs it. Line references are to `main` at `8399e3b`. Findings marked "run" were confirmed by
running the code on that commit. Revised the same day after an independent review: two inputs where the first draft
had one "subject", timeline semantics for adding a step, and a re-ordered work table.*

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
| D1 | Every input is stored as a reference by id. "The node above" is a default when a node is made and a way of showing a reference, never part of the structure. An operation names two inputs: its **lead** (filled from the node before) and its **base** (the shape its result carries on). |
| D2 | Adding a step that carries a shape on takes its place for everything below, and says so; deleting a used node is asked first and hands its users on; a plain move never changes what any node uses; Shift splices. A suppressed node is left out by the same rule as a delete, and what that would leave with nothing is off with it. |
| D3 | If, Switch and the loops take an input, **From**: what an empty branch passes through and what a loop starts with. |
| D4 | A selector is an argument of its own kind; the selection it gives knows the shape it came from. Fillet, Chamfer, Shell and Draft lose their separate Shape. |
| D5 | Selector steps are Swarf's own set, stored as data. Four are Kerf's; four are new: of these faces, tangent chain, nearest a point, and made by a node. |
| D6 | A selector always stores what it selected when made, element by element (each one's type, place and size), and is checked against the shape as it is now, so a swap to a look-alike nearby is noticed and the old selection can be drawn. |
| D7 | No selection is ever chosen for the maker. A new Fillet rounds nothing, and says so, until edges are picked or a rule chosen. |
| D8 | A number is stored with the unit it was typed in (mm, cm, m, in, ft, degrees); a bare number is never stored. A document has a length unit. A decimal comma is read in the app's single-number fields. |
| D9 | A vector is three numbers, each an expression. Vector literals leave the file. |
| D10 | Planes and axes are values. Mirror, Split, Draft, Place, Rotate and Pattern round a circle take one, not a choice of three through the origin. |
| D11 | A Sketch takes a plane (a standard plane, a plane value or a flat face), may hold references to model edges, has an origin to snap to, and starts empty. |
| D12 | One operation per idea: one Extrude, one Move, one Join, Cut and Intersect for solids and sketches, one Place. Eight operations go. |
| D13 | Defaults that don't surprise: primitives stand on the XY plane, round primitives are sized by diameter, a new Cut takes the right operands, an empty intersection is an error. |
| D14 | One word per idea, in the code, the file, the guide and the tools: Group, Join, Target, Vector, Curve, Arc angle; selector and selection told apart. Graph and Node stay. |
| D15 | A choice is stored by a stable key, and may be driven by a parameter. |
| D16 | The file is format 4, read strictly. Operation versions go back to 1. From 1.0, every version opens every earlier file from 4 on, checked against a kept set of files. |
| D17 | An error is data: a code, what failed, which entities, what to try, the kernel's own words kept as detail, and the node that is the root cause. Warnings likewise. |
| D18 | The screw sizes a document uses are rows copied into it; a Hole's size is a key into them and can be driven. Export tolerance is a setting of the document from the start. |
| D19 | The assistant tools, the command line, the MCP server and the C# export follow, each in the pull request that changes what they show. Show is unaffected. Imports have a form waiting. |
| D20 | Considered and left alone: the words Graph and Node, the last node as the result, functions kept in their file, the tools' selector text. |

## D1. Inputs are references by id

**Today.** An argument can be `Above`, "part of the structure" (`Graph.cs:46`; C7: "If a row is inserted between, a
row that takes the row above now takes the new one. This is deliberate"). The evaluator resolves it to the node before
in the block, whatever that node makes (`Evaluator.cs:216`, `:646`), so a Number placed between a Box and its Fillet
gives the Fillet a number. `Graph.InsertAfter` and `Graph.Remove` (`Graph.cs:252`, `:268`) change what the next node
takes without a word, and the Delete key asks nothing (`Commands.cs:147`; run). Moves were given a whole mechanism to
contain the same effect (`Moves.cs`: Carry and Relink, runs "joined by the node above"). In the shipped bracket, six
inputs are `Above` and six are references by id (`Examples.cs:9-28`): the two already live side by side.

**The change.** `Above` goes from the model, the evaluator, the file and the export. The argument kinds left are: a
literal; a reference to a node (`NodeReference`), which from inside a block may name the block's owner (D3); a path
from a reference (`plate.length`, `holes[2]`); a function's input (`Input`); a loop's variable (`LoopVariable`); an
inline call (an expression, a vector, a plane); and a selector (D4). What remains of "the node above":

- **A default.** A new node's lead is given the node it's added after, as now (D2).
- **A display.** When a node's lead refers to the node directly before it in its block, the list joins them with the
  rail it draws today and leaves the input out of the row's text. Otherwise the row names its input. The inspector
  always names it ("Target: plate"), with an arrow when it's the node before. There is no "The node above" source.
- **A shorthand** in the assistants' text (`shape=above`), read as the node before at the time of the call and stored
  by id.

**A path names by name** (*proposed*, as built 21 November 2026, `fix/a-rename-rewrites-paths`, where this section had left it
unsaid and D5 recorded the fault it caused). A path's root is a reference by id, or a function's input; its steps
name what they step into: a group's node or a sketch's geometry or dimension by its name, a list's item by its number.
This is the design, and the reasons for ids above don't carry over to it: a step goes into a **value** (a group's
value is its named nodes, `GroupValue.Named`; a sketch's, its named parts), and the value is known by those names
wherever it goes, through an if, a list or a function's input, where an id couldn't say which node of whichever group
is given. Names are the value's interface, as a record's fields are. Paths holding inner ids instead was considered
and left: it would break that for a function's body, change the file, and buy nothing a rewrite doesn't. So **every
edit that can change a name rewrites the paths that name it**, as one undo step: a rename writes again every path
that reaches the node by its name (in the graph and in functions' bodies, at any depth); a move into or out of a group
writes paths again by where the node now is (`References.Rewrite`, as before); a paste of what was copied before a
rename reaches the node by its name now. A path that can't be followed to the node before the model runs (in a
function's body through its input, or into what an if or a call gives) is left, and the rename says so; a name a path
reaches a node by can't be taken away (C7 has the detail). Nothing in the file changes.

**Two inputs, not one.** The first draft's "subject" was doing two jobs, which differ for a Cut (the tool comes from
the node above; the chain runs through the target). Each operation names:

- its **lead**: the input a new node fills from the node before (today's `Parameter.TakesAbove`, `Operation.cs:28`,
  renamed `Lead`). At most one.
- its **base**: the input whose shape the result *carries on*, that is, the shape the result is a new version of.
  Continuing a chain, handing on at a delete and splicing all go by the base, never the lead. A node has a base only
  as it is set: a feature has one only when it joins, cuts or intersects.

| Operation | Lead | Base |
|---|---|---|
| Move, Rotate, Mirror, the patterns, Split, Offset, Round corners, Place | `shape` (or `sketch`) | the same input; for a mirror or pattern that combines, its `target` |
| Fillet, Chamfer, Shell, Draft | the selector (its `of` is the node before) | the selector's `of` |
| Join, Cut, Intersect | `tool` | `target` |
| Extrude, Revolve, Loft, Sweep, Thicken | the profile, sketch or sections | `target` when Result isn't a new solid; else none |
| Hole | `at` (the points) | `target` |
| If, Switch, the loops | `from` | `from` |
| Push | `list` | `list` |
| A call of a function | its first input | its first input |
| Edges, Faces (selector nodes) | the selector | none: a selection isn't a new version of the shape |
| Primitives, Sketch, Text, Helix, Number, Vector, planes, axes | none | none |

Names are given on demand. A referenced node directly before its user needs no name. When an edit leaves a reference
pointing further away and its node has no name, the node is named in the same undo step (`Graph.EnsureNamed`, as
`Commands.Reference` does today).

**Why.** Silent re-linking stops being a fault to catch at each edit and becomes impossible: nothing changes meaning
unless an edit changes it and says so. A file's diff shows every change of input, where today an inserted node
changes its neighbour's meaning invisibly. The C# export already writes every input by name. And the vision's
promises hold or get stronger:

- *A row works on the row above by default; the chain needs no wiring.* Kept: the default is unchanged. What changes
  is that the wiring, once made, is recorded.
- *Reordering that can't break the model.* Stronger: no move can change what a node uses (D2).
- *The model at any node.* Untouched.
- *Control flow and functions.* A block's nodes already refer to their owner to mean "what this block works on"
  (`Evaluator.cs:698`); D3 makes that the only way. A function's body uses its inputs, as now.

**Touches.** `Graph.cs` (the `Above` record), `Evaluator.cs` (`Seed` kept only for D3), `GraphFile.cs:149`,
`CSharpExport.cs` (the `Above` cases and `Context.Seed`), `SketchNodes.cs:767`, `Commands.cs`, `Tree.Above` (becomes
"refers to the node before", for display), `Moves.TakesAbove` (`Moves.cs:682`), `References.cs`, `Relations.cs`,
`ArgumentText.cs`, the graph panel's rails (`GraphPanel.cs:240-256`) and row text, the inspector's sources, every
example and starter, `tests/files`, the guide's the-graph page and tutorials. **Conventions:** C7 (the bullet "The row
above is part of the structure" is reversed), C11 (`TakesAbove` becomes the lead; the base is new).

## D2. What add, delete, duplicate, paste and move do

**Add.** A node N added after S, in S's block:

1. **Its lead** is S if S makes what the lead takes (a group counts as its shape). Otherwise it is the nearest node
   above S in the same block that does. Numbers and selector nodes are stepped over, so a Number in a chain no longer
   breaks it. If the block has none: in a group or a list, the search carries on outwards, above the owner; in a
   branch or a loop body, it is the owner (what the block works on, D3); in a function's body, the function's first
   input if that fits. If there is still none, the lead is left missing and the node says what it needs. The same
   rule serves a node added as the first of an empty block.

   *A named selection is what its lead takes* (recorded with F5's review; the code did this, soundly, and the plan
   didn't say so). The lead of a Fillet, a Chamfer, a Shell and a Draft is a selection, so by the first sentence
   one added directly after an Edges or a Faces node takes **that node** as its edges or faces, by reference, as an
   Extrude after a Faces node does. Its base (D1) is then the solid the Edges node selects of, the node's own `of`.
   And it **can't be spliced**: a splice gives a node another base, and this base is the Edges node's to say, in a
   selector other nodes may share. To change the solid such a Fillet works on, change the Edges node's Of. A selector
   node is stepped over only by a node whose lead isn't a selection of that kind.
2. **Join, Cut and Intersect:** the tool is the lead, so it comes from rule 1. The **target** is the nearest solid
   above the tool that isn't on the tool's own chain: the tool, its base, that node's base, and so on. Only the chain
   is left out. A solid the tool merely refers to (an extrusion of a sketch drawn on the plate's face; a cylinder
   placed by `plate.length / 2`) is a fine target. This is the order makers build in (the body, then the tool, then
   Cut), and the one the tutorial corrects by hand three times today. The inspector offers **Swap**.

   *With a list as the tool* (F10's review, 20 November 2026): every item's chain is the tool's chain too, and the
   items' kind, where they share one, is the tool's. Plate, pin, a List of two moved pins and a new Cut cut the pins
   from the plate; before, the list's kind suited any solid, and the target was the pin.
3. **If N has a base B, N takes B's place for everything below it.** Every plain reference to B in the nodes after N
   in N's block, and in whatever is nested in them, becomes a reference to N: targets, tools, leads, a selector's
   `of`, a sketch's plane, a flow node's From. This is a timeline's meaning: a step put into the history changes
   what every later step sees. `AddForSelection` already does it for the one node below, on purpose
   (`Commands.cs:618`). Three things never change: a path into B (`plate.length` is B's named value, not its shape);
   the node a made-by step names (it names a maker, D5); and any reference from outside N's block. B may be a node,
   the block's owner or a function's input.
4. It isn't asked; it is **said**, with the count and the names ("3 inputs now use fillet1: boss's plane, part's
   target, mirror1"), and each can be put back from the message. The changed inputs are marked in their rows until
   the next edit. When N has a result that nothing uses and N isn't the last node of its block, that is said too
   ("nothing uses fillet1"). One undo step.

   **And for every edit, not only an add** (generalised with F5's review): *an edit that leaves a node with a result
   nothing uses, where that node isn't the last of its block, says so, naming it, when the edit took what used it away
   or made a step pass it over.* It is said at the edit, in the app's message and in the tools' reply, as this rule's
   other statements are; it is not a standing warning, because a branch left on purpose is legitimate. The case that
   made the rule: `plate`, `bore`, `drilled` (a Cut), then a Fillet whose edges are `edges(@plate: …)`. The result is
   the plate rounded, with no hole, and nothing said so; before D4 a fillet's shape was the node before, so this could
   not pass in silence. Now: "Nothing uses drilled now: rounded works on plate, the step before it." The two ways:

   - The node **lost what used it**: an input set to something else, a delete, a step put back. Always said.
   - A step after the node, in its block, **passes it over**: that step's base is an earlier version of the node's
     own shape (a step before the node on its chain), as the Fillet's above is, so the node and every step between
     are left out of its result. **It is judged by what the edit did, not by whether the node was in use before**
     (the third review of F5): it is said when the step passes the node over after the edit and didn't before it,
     because the edit made the step, gave it another base, or put it after the node; and both are named. So `plate`,
     `bore`, `drilled`, a new box `peg`, then a Join of `peg` to `plate` says "Nothing uses drilled now: joined works
     on plate, the step before it", though `peg` had left `drilled` unused already. (The rule first asked whether
     the node was used, or last, before the edit, and so was silent there: the plate came out with no hole and the
     reply said "No errors or warnings".)

   What isn't said:

   - A node that is last, or unused already, when what the edit puts after it **begins something else**: a Cylinder
     added after the plate, about to be cut from it; `peg` above; a sketch drawn before another solid's fillet. That
     is how a model is built, a step at a time. Nothing was taken from the plate, and "nothing uses plate" at every
     new solid would teach a newcomer to ignore the message.
   - **A branch the edit didn't make:** a step that passed the node over before the edit too. It was said when it
     first did, and isn't said again at every later edit; nor when such a step only follows its base to the step
     that took the base's place (rule 3), or to the base a delete handed on.

   (The owner's first wording, "was used, or was the last, before the edit", would say it at every new solid; the
   narrower rule was chosen in the pull request and reported.)
5. If N has no base (a Box, a Cylinder, a Sketch, a Number, a selector node, an Extrude making a new solid), nothing
   below changes, ever. Inserting a Cylinder under a plate can no longer hand the cylinder to the plate's Fillet.

**Delete.**

- A node nothing uses is deleted at once.
- A node something uses is **asked first** (the owner's rule of 17 November, with "Don't ask again"), naming its users
  and what becomes of them. Plain references to it become its base, where it has one and the kind fits: deleting a
  Fillet leaves the next step working on what the Fillet worked on. Every other use (a path into it, a made-by step
  naming it, a use its base doesn't fit, or any use of a node with no base) is removed, and that input says what it
  needs. A reference to a node that isn't there is never left in the graph.
- The assistants' delete does the same without a question, and its reply lists every input changed or left missing.
- A selector stays when something it refers to is deleted and can't be handed on (D4): its shape, or a number one of
  its steps takes (D5), becomes a missing input that says what it was, and its steps and what it selected are kept.
  The question says what is so: "top will have no shape to select of", never "top's selector will be missing".

**Duplicate** (new; needed by the roadmap's node editing): a copy directly below the original. Nothing takes the
copy: it's a branch until the maker uses it.

- Every node in it gets a new id. Whatever referred to a node inside the original refers, in the copy, to that
  node's copy: references and paths, a block's references to its owner, a loop's variable (`LoopVariable`), a
  sketch's constraints and dimensions, a selector's `of`, and the node a made-by step names. Whatever referred
  outside still does. Each selector keeps its `expect`.
- The copy is named `name2`. Inside it, a group's and a sketch's nodes keep their names, which belong to the group or
  sketch (`Flow.ScopesNames`, `Flow.cs:61`). The named nodes inside an If's branches or a loop's body share the names
  around them, so they would clash: each takes its next free number (`hole` becomes `hole2`), and the copy's
  references follow by id.
- A copied parameter is a parameter, under its new name. The assistant's marks aren't copied.

**Paste** follows duplicate. A reference the pasted nodes can't see from where they land is removed and said.

**Kept as a copy** (the owner's ruling of 24 November 2026, narrowed by the review of 25 November,
`graph/part-used-twice-in-a-list`, file draft 34; C8's "The same part twice in a List"). An item of a List shown as the
model that carries an earlier item's part on (a Move of the lid in the List with the lid) is warned of,
`swarf.part-again`. Kept as a copy, it carries `"copy": "id"`: what it is a copy of, by id (Keep both names the part it
was answered for; Duplicate and Paste the original copied), left out where there is no mark. It changes nothing the node
computes, nor its C#. The mark counts only while what it names is an item of the same List and is, or carries on, the
part the node carries on; otherwise it has lapsed, and the item is warned of again. A mark naming a node the file hasn't
got is read as it is, and has lapsed; an empty or blank one (`"copy": ""`, `" "`) is refused, as it names nothing. It is read on any node and means nothing outside a List: it stays with a node a
move takes out of one, so moving it back keeps the maker's answer, and refusing it there would refuse the move.

**Suppress** (*proposed*, as built 22 November 2026, `format-4/suppress-a-node`, file draft 21; the roadmap's phase 3).
A maker switches one step of the model off without deleting it, sees the model without it, and switches it back on
with everything as it was. The node keeps every value it has; in the file it carries `"suppressed": true`, left out
when false, so a file with nothing suppressed reads as it always did. `"suppressed": false` written by hand is read,
as what it says, and left out when the file is next written (the review of 22 November 2026: either was fine; this
is the one rule for every flag the file holds).

- **One rule, a delete's.** A suppressed node is, for everything that uses it, what a delete of it would leave:
  its **base** is handed on (`HandingOn.BaseOf`, which `Deleting.Plan` asks too), to a use that takes it **whole**
  (plainly, or by a path through groups and lists to it; a vector's numbers each so). A Fillet, Chamfer, Hole, Shell,
  a Cut or Join into a target, a pattern joined to its solid, a Move: each passes what it worked on through, the very
  value its base gave. Every other use is **lost**, as a delete loses it: a path into the node, a made-by step naming
  it (its base didn't make what it made), an expression using it, and any use of a node with no base (a Box, a Sketch,
  a Number, a selector node, an Extrude as a new solid).
- **Off with it.** Where a delete would leave an input missing, the node using it isn't an error: it is **off with**
  the suppressed node, by the same rule applied again. It hands on its own base, or nothing: an Extrude joined to a
  plate whose sketch is suppressed hands the plate on; an Extrude as a new solid whose sketch is suppressed gives
  nothing, and what uses that is off with the sketch in turn. What is inside a node that is off is off with it. A
  node off with another names the **root**: the first suppressed node up the chain, not its neighbour. Being off is
  worked out from the graph (`HandingOn.Offs`), never stored: switch the sketch back on and everything returns. The
  evaluator, the graph's rows, the tools, the exports and `check` all read that one answer.
- **Off is the evaluator's third outcome** (`OffValue`), beside a result and an error: never run, never an error,
  never in the problems list as a failure, and costing nothing (what it hands on is its base's cached value, so
  suppressing a late step of a heavy model works nothing out; switching it back on takes its result from the cache
  where its inputs are unchanged).
- **One difference from a delete, on purpose:** a delete takes away a use whose kind the graph says the base can't
  give; a suppress hands it on, and the node using it says, as its own error, that it was given the wrong kind. So the
  rule needs nothing worked out, and it is the same before the model has run and in a branch not taken.
- **A block's result, and the model's end.** A block (a branch, a loop's body, a function, a group's shape) gives its
  last node's result; where that node is off it gives what the node hands on, so a loop whose last step is suppressed
  gives what it worked on, and the model whose last Cut is suppressed is the plate, not the tool. A node off with
  nothing to hand on is passed over, as a delete takes it away, and a block with every node so gives what an empty
  one does: its From; and where it has none, it is off with the first node's root, never an empty block's error. So
  a call of a function whose every step is off with nothing is **off with** that step (the rule says so before
  anything runs), handing on its first input, its base; and a solid's or a sketch's use of a group whose every shape
  is off with nothing is off with the step whose shape it was.
- **The graph's result** (`GraphResult`: an export of it, `check` and the tools' summary, the problems list's Checked
  line, a picture with no node) is its last top-level node, as D20 has it, whatever that node is: a part, a sketch, a
  selection, a failure. Suppress changes one thing: a last node off with nothing to hand on is stepped over, back to
  the nearest node before it that isn't, and one that hands something on gives what it hands on. This differs from
  the model the view ghosts (`Shown.End`, the last node that gives a part, C17): whether an export should take that
  instead is the owner's question, still open (the roadmap, "For the owner"), and suppress doesn't settle it (the
  review of 22 November 2026, where an earlier version of this branch had). A list leaves out an item off with nothing, and a path to an item still reaches the same item (no index
  is rewritten, as nothing moved).
- **Where it can be.** Only a whole step of the model: a node of the graph, a group, a list, a branch, a loop's or a
  function's body, at the levels a delete hands on from (`HandingOn.CanSuppress`). A sketch's own geometry,
  constraints and dimensions can't be, being its drawing, solved whole: the command refuses, saying "suppress the
  sketch, or delete this from it", and the file refuses `"suppressed"` there. A loop, an if, a group, a list, a call
  or a sketch can be, and everything inside it is off with it; a suppressed loop or if hands on its From.
- **Never invisible.** A suppressed node's row is dimmed, with a switch's mark and the word *suppressed*; a node off
  with one, dimmed less, with a dashed mark and *off with sketch1*; both said in the row's words for assistive
  technology. The view's bar says "2 nodes suppressed, 3 off with them" beside the problems' count, and a press
  selects the next suppressed node. Selected, a node that is off shows the model as it is without it, saying so; the
  inspector still shows and edits its values, with the switch (Suppressed) and a line saying what it is. Every export
  (STL, 3MF, STEP, SVG, DXF; from the app's menu and banner, Open in slicer, the command line and the tools; C27's one
  writer, `Exports`) exports the graph's result (`GraphResult`, which `Exports.NodeFor` falls back on), and says first among its notes which nodes are suppressed (`swarf.suppressed`). A body handed on
  through a node that is off is named for the node that made it, never for the step switched off. An outline (SVG,
  DXF) of a sketch that is off hands on what it hands on where that is a sketch, and is refused, saying so, where it
  hands nothing on (a suppressed Sketch, or one off with something); `check` and the tools' summaries say it after the problems; the C#
  export leaves a node that is off out (one that hands something on is written as what it hands on, by its own
  name, `Part drilled = plate;`, so what uses it reads as before), says which in a comment at the top and one at each,
  and builds the model shown. A list it writes leaves out an item off with nothing, as a whole use takes the list; a
  path by place through such a list (`parts[1]`) is written as the node it reaches in the graph (`HandingOn.Resolve`,
  the walk the evaluator makes), so it builds the item the graph builds. `SuppressExportSweepTests` compiles and runs
  the export with each step off, for every kept file (`SWARF_EXPORT_ALL=1`; a sample otherwise), against the graph.
  *Known, and left to a lane of its own:* an Intersect the graph calls empty (`swarf.empty-intersection`), every tool
  off or none overlapping, is a Part in the exported code, not a refusal; this is older than suppress (the export's
  Booleans don't check an empty result) and needs an exported helper that refuses with the graph's code and words.
- **What is remembered is never overwritten by the off state.** A selector downstream of a step that is off
  (`HandingOn.Downstream`, generous on purpose) is never paid what it is owed, and a sketch there is never paid its
  snapshot: they stay owed until the step is on again, so switching it back on neither warns falsely nor passes with
  another pick. A selector already remembering keeps its `expect`: with a step above it off its shape differs, and it
  warns `swarf.selection-changed` or fails by its own rules, which is true; its advice then names the suppressed step
  ("A step above, pin, is suppressed: this is what it selects of the model without it. Switch pin back on before
  remembering, …"), and the inspector's button reads "Remember this selection, of the model without pin". Remembering
  then, or picking anew, is the maker's own act and is kept: switching the step back on then warns, never a quiet
  other pick.
- **The edits.** Suppress and switching back on are ordinary edits, one undo step each; nothing is held or refused
  for them. A rename, a move, a duplicate, a copy and paste of a suppressed node keep it suppressed (a duplicate of
  a suppressed node is suppressed); of a node off with one, it is off with it where the copy uses it. Deleting a
  node others are off with is asked as any delete is. A node added after a suppressed one that hands something on
  takes it as its lead by rule 1, as any node, so the timeline goes on through it and is handed what it hands on;
  one off with nothing to hand on is stepped over, as a deleted one would be (`Chains.Above`). An assistant's suppress marks the node as the
  assistant's, as any change of its does. A key, Ctrl+E (Cmd+E on a Mac), switches the selected node (C15,
  *proposed*); the palette has "Suppress the node" and "Unsuppress the node"; the tools have `suppress`.

**Move.**

- **Plain** (drag, Alt+arrows): the node moves and every reference stays, so no move changes what any node uses. The
  one constraint is C7's: a node can't sit above what it uses. So what a node uses is carried up with it and what
  uses it is pushed down, as `MoveMode.Carry` does now, but from real dependencies alone. "Runs joined by the node
  above" stop being a rule and remain a picture: a run is adjacent nodes each leading from the last.
- **A run moves whole** (owner, 20 November 2026). Grabbed by a row in its middle, a run left its head behind: what
  the maker sees as one thing didn't move as one thing. So the app's plain move (`MoveMode.Run`: a drag, Alt+arrows)
  of a node in a run takes **the whole run**, head and tail, as one block in its order, and carries up what the run
  uses and pushes down what uses it as the order requires, exactly as for one node. It is still the plain move: no
  reference changes. The particulars, *proposed* for the directing session to settle:
  - **The run** is what the rail draws (`Moves.Run`): the longest stretch of adjacent nodes through the node, each
    working on the one before, within the node's block. A node that doesn't work on the one before ends it, so a
    Number between two steps breaks it, as does a second node working on the same one (a fork: `plate`, `eased` of
    the plate, `cut` of the plate is the run `plate`, `eased`, and `cut` is pushed along as what uses the plate). An
    Edges node selecting of the step before, with a Fillet of those edges after it, is joined, so in the run. A run
    never crosses its block's edge: inside a group, a loop or an if it is that block's own, and the node holding the
    block isn't in it, though the block's first node is anchored to what the block starts from. A run that is the
    whole of a block moves out of it whole, and what the block then gives is asked about as any such move's is.
  - **One node without its run** can be moved two ways. **As it is** (Ctrl+Shift, Cmd+Shift on a Mac, with a drag
    or the arrows: `MoveMode.Carry`, the plain move of the one node, as the assistants' `move` is): nothing is
    re-linked, what it uses is carried up and what uses it pushed down, so the run may be left split, its rail broken
    where it is, with every input as it was. **Spliced** (Shift with a drag, Alt+Shift with the arrows): taken out of
    its chain and put in where it lands, asked first. A maker may want either, so both stay; the whole run is only
    the plain move's default. While dragging, the rows lifted show which is about to move (the whole run, or the one
    row), and the legend names all three ("holding the whole run of 3: Ctrl+Shift for this node alone, as it is;
    Shift for it alone, spliced"). The modifier is *proposed* (C15).
  - **A step passes a whole run** (the review of #186): a plain step of a run, or of a node in none, passes the whole
    of the next run in its way rather than one node of it, so no step leaves another run split; only where part of
    that run is what the nodes moved need above them, or needs them below, does it pass the one node, as a node alone
    would. A run dropped in the middle of another lands past the whole of it.
  - **Alt+Up and Alt+Down** do what a drag does, the whole run a step; **Alt+Right** and **Alt+Left** take the run
    into the block above its head, or out of its block.
  - **What is said:** where more than the node held moved, how many and which: "Moved 3 nodes, the whole run eased is
    in: plate, eased, softened. To move eased without its run: Ctrl+Shift with the arrows or as you drag moves it as
    it is; Shift splices it." (the splice only where it can be spliced), and "Moved 3 nodes: the run eased is in
    (plate, eased) and, with it, size." where something was carried too, a drop saying the same as the steps it took.
    The question asked first, where what a block gives changes, names the run: "Move 2 nodes, the whole run eased is
    in (plate, eased)? parts's shape will be eased instead."
  - **The assistants' `move`** stays a move of the one node it names, carrying only what the order requires, and its
    reply says what came with it. An assistant names nodes, not what the list draws, and nothing moves for it that it
    didn't ask for or isn't told of.
- **Splice** (Shift; replaces `MoveMode.Relink`, `Moves.cs:16`): the node is taken out as a delete would (its users
  take its base) and put in as an add would (its base becomes the node before its new place, by rule 1, and it takes
  that node's place for everything below, by rule 3). Asked first, naming every input that changes, as re-linking is
  now. Only a node with a base of its own to change can be spliced: not one with none, and not a Fillet, Chamfer,
  Shell or Draft whose selection is a named one (rule 1), which says so: "fillet1 can't be spliced: its edges come
  from edges1, and edges1 says which solid they are of. To work on another solid, change edges1's Of."
- Into and out of groups, lists, ifs and loops: `References.Rewrite` as now.
- The assistants' `move` is the plain move of the node it names and never changes an input. To change one they `set`
  it.

**Several selected** (*proposed*, as built 22 November 2026, `graph/several-nodes-selected`; the roadmap's phase 3;
C15 has the selection and its table of every command). Siblings only (one block, or all at the top), one of them the
primary. Each command below is one edit and one undo step, and with one node is exactly that node's command. Nothing
in the file changes: a selection isn't saved.

- **Delete** (`Commands.Delete`, `Deleting.Plan` of several): one plan for the set. A node inside another of them goes
  with that one. Each use of one of them is handed on or taken away by the one node's rule (`HandingOn`), applied to
  the whole set at once: where a node's base is itself being deleted, a use of it is handed what that one hands on, and
  so on up the chain, every kind checked on the way; it is never handed a node being deleted. **Defined as deleting
  them one at a time from the last up** (each node's users gone before it is, as removing a switch's case already
  did): the graph is byte for byte the one that order gives (`SeveralSelectedTests`, over every kept file, every block,
  pairs and triples of siblings). Two differences, on purpose, both in what is said or named, not in the model: what is
  said is of the whole, so an input handed to a node that went too is said as what it was left with, never as two
  changes; and the command names on demand (D1) only once, at the end, where one at a time names a node handed on to
  and then deleted, which a missing input then names ("box1" where all at once says "the Box it used"). An expression
  using two of them is said to have lost the later one, as one at a time from the last up loses it there. The order is
  a choice that shows only in words: from the first down gives the same graph but for the text a missing input keeps of
  what it was (the review found 43 sets of the kept files worded otherwise that way), so the last up is chosen. One question,
  "Delete 3 nodes (plate, boss, hole)? fillet1 will round base instead.", kept true while it waits (C15): if one of
  them goes meanwhile it is withdrawn, saying why. The node after the last of them is selected, or before the first, or
  their block's owner.
- **Suppress** (`Commands.Suppress` of several): the palette's entries do what they say to all; the key (Ctrl+E)
  suppresses all if any is on, else switches all back on. Refused whole, saying why, where any can't be (a sketch's own
  geometry); "already" said where all are so. The same graph as suppressing them one at a time (the same test).
- **Duplicate, copy, cut and paste:** the set as a unit. Copies together, in their order, below the last of them (a
  paste: below the last selected where it lands); every node a new id, and whatever referred to a node among them
  refers, in the copies, to that node's copy, so a plate and its Fillet copied are a plate and a Fillet of that plate;
  whatever referred outside is kept, or, pasted where it can't be seen, taken away and said, by paste's rule. Names take
  their next free numbers in order, as one at a time would (`Commands.FreeNames`, which jumps runs of numbers taken, so
  many copies cost what their names do). The copies are selected, the last the primary. Each copy a branch until used.
- **Move:** a plain move of several holds **each selected node's whole run** (`Moves.WithRuns`), so selecting one node
  of each of two runs moves both runs; **Ctrl+Shift** holds exactly the nodes selected, as they are; and a **splice**
  takes one node, so with several selected it is refused, saying "select one" (Shift while dragging is ignored, the
  legend saying why). The keys move what is held only while it is side by side, as a run is moved, carrying what it
  uses up and pushing what uses it down; scattered, they are refused, saying to drag. A **drag** of any selected row
  moves them all: where they aren't side by side, they are first **gathered** round the row grabbed (`Moves.Gather`):
  those above move down to just above it and those below up to just below it, in their order, what uses one moving down
  coming down with it and what one moving up uses coming up with it, so no reference changes; where that can't be done,
  the drag doesn't start and its hint says why. What had to come between them (it uses one above, or one below uses it)
  is **held with them** from then on, and the legend says so ("holding the 2 nodes selected, as they are, and between
  them b"); where that is all there was to do, nothing moved, and the gather says so (`MoveOutcome.Unmoved`, its
  `Gathered` the nodes now held). The drop is one move from where the drag began, checked as a whole
  (`Moves.Dropped`; let go where it began, it moves nothing, and says so, `Unmoved`), one question where a block's owner would give something else ("Move 3 nodes, those held (a, b,
  c)?…"), one account ("Moved 3 nodes together: a, b, c."). The assistants' `move` takes several side by side, as they
  are.
- **Siblings, in the commands themselves:** `Commands.Delete`, `Commands.Suppress` and `Commands.Duplicate` of
  several refuse nodes that aren't siblings (a node and one inside it are two levels), saying why, whoever calls them.
- **Group these** (*proposed*, as built 23 November 2026, `graph/group-these`; C15 has the whole rule): the selection,
  side by side, wrapped in a new group in its place (`group1`), and **Ungroup**, its inverse, each one undo step, with
  nothing in the file changed (a group is the group it was). From outside, a reference to the group's shape node where a
  shape goes becomes the group, which hands on its shape; any other becomes a path into it by name, a node it needs named
  on demand; inside, nothing changes. What would change the model is refused, saying why (nodes not side by side, a
  branch's or a function's last node, a List used whole, a named node that fails); the graph's last node is grouped
  where it is the group's shape, as a group there gives its shape to the C# export too. Group these, then Ungroup, gives the file back byte for byte but for a name given; a sweep over the kept files
  holds both, and the exported C#, to that.
- **A value they share** (*proposed*, the same branch): a figure or a choice every one of them has by one name and kind is
  shown once in the inspector, *mixed* where they differ, and written to all in one undo step.
- **The assistants and the command line:** `delete`, `duplicate`, `suppress` and `move` take several siblings named
  together, separated by commas ("boss, bore"), with the same one-step rules and refusals.

**Why.** The audit's first quiet failure, and anti-patterns 1, 6 and 12, close by construction. The moves the owner
shaped on 17 and 18 November keep their gestures and their feel; what's underneath them gets smaller.

**Touches.** `Commands.cs` (`NewNode`, `AddNode`, `AddInto`, `AddForSelection`, `DeleteNode`, new `Duplicate`),
`Operation.cs` and `BuiltIn*.cs` (the base), `Moves.cs`, `MainView` (the delete question, the messages), the graph
panel, `AssistantTools` (`Add`, `Delete`, `Move` replies), the guide.
**Conventions:** C7, C15, and the 17 November rule on asking first, which gains: *adding a step is said, with what
now uses it; deleting or splicing what others use is asked.*

## D3. Flow nodes say what they work on

**Today.** The first node of a branch or a loop body takes "what the block starts from": the node above the owner,
found by position (`Evaluator.cs:216-239`). An empty branch "passes the node above through". The export refuses a loop
with nothing above it (`CSharpExport.cs:593`).

**The change.** `flow.if`, `flow.switch`, `flow.repeat`, `flow.while` and `flow.until` gain a parameter **From**
(`from`, any value, optional; their lead and their base). It is what an empty branch gives, and what a loop's first
pass works on. Inside the blocks, a reference to the owner means "what this block works on": From, or in a loop the
running result. That reference exists today and is what the app writes for a block's first node from now on. An If
with an empty branch and no From is the error it is now. Groups and lists have no From: their nodes refer to outside
nodes directly.

**Why.** It's D1 for blocks. A step added above an If takes its base's place in the If's From by D2's rule, and the
branches follow.

**Touches.** `Flow.cs`, `Evaluator.RunFlow`, `CSharpExport` (loops start from `from`), the programs-in-the-graph page.
**Conventions:** C8 (the running result's first pass).

## D4. A selector is an argument; its selection knows its shape

**Two words, two things.** A **selector** is what the maker writes and the file stores: the shape to select of, the
rule (its steps), and what it selected when made. A **selection** is what a selector gives when worked out: the
edges or faces themselves. The vision's "selectors, never indices" is the first; `EdgesValue` is the second.

**Today.** A selector is an operation (`select.edges`, `select.faces`, at version 2, `BuiltIn.cs:466`) whose steps and
fingerprint are text parameters; written inline it is a versioned `Call` (`Selectors.cs:28`). The inspector's "A
selector" source builds a version-1 call the evaluator rejects (`Inspector.cs:376-404`; run). `EdgesValue` and
`FacesValue` hold the elements but not the shape they came from (`Value.cs:166`), so Fillet, Chamfer, Shell and Draft
take a Shape and a selector that names its own shape, and the two can disagree; Extrude, Thicken and Place on a face
take the selector alone.

**The change.**

- A new argument kind, `Selector`: what it selects (edges or faces), the shape it selects **of** (an argument, almost
  always a reference), its steps (D5) and what it selected when made (D6). It replaces the inline `Call`. There is one
  constructor, so a selector can't be built in an old form.
- `EdgesValue` and `FacesValue`, the selections, carry the shape they were selected from.
- **Fillet, Chamfer, Shell and Draft lose `shape`.** Their lead is their selector; their base is its `of`. One rule
  everywhere: a selection knows its shape. A fillet needs one input fewer, and its edges and its solid can't part.
- The nodes Edges and Faces keep their ids and have one parameter, `select`, holding a selector: a named selector, as
  a Number node is a named number. An operation given one by reference (a Fillet whose `edges` is `@corners`) works
  on the solid that node's selector is `of`, which is its base (D1, D2 rule 1); it has no shape of its own to change
  and can't be spliced. The inspector says which solid, and where to change it: the Edges node's Of.
- `of` is never absent, and is always a reference: a node, a path, a function's input, or the owner of the block the
  node is in. When what it refers to is deleted and nothing can be handed on in its place (D2), it becomes
  `{"missing": {…}}`, saying what it was, and the selector **keeps its steps and its `expect`**: the node's error
  says what went, and choosing another shape puts the same rule to work again.
- In the file (the form as F5 built it; F7 changed `expect` to the shape's box and each element, as D6 now says):

  ```json
  "edges": { "select": "edges", "of": { "node": "mcqe73p2a6" },
             "steps": [ { "step": "parallel", "to": { "axis": "Z" } } ],
             "expect": { "count": 4, "types": ["line"],
                         "box": { "centre": [0, 0, 5], "size": [80, 50, 0] } } }
  ```

  `expect` is an object of named parts: `count`; `types`, the geometry types by lower-case key, each once, in order;
  `box`, the box round the whole selection by its `centre` and `size` in millimetres; and, for a selection of one
  flat face, `frame`, with both `x` and `normal` (D10). All of its parts but `frame` are required. F7 adds
  `elements` as a further part and changes nothing here.

- **C# export.** Where the exporter can follow a selector to its shape (an inline selector, a selector node, a named
  reference: nearly every graph), it writes the call as now: `Losses.Fillet(plate, plate.Edges()…, 6)` (Kerf's Fillet, its warnings kept, C10, 28 November 2026, and Swarf's own word on what it took away, 24 December 2026). Where a
  selection arrives through a function's input, a list or a branch, it is carried as a tuple,
  `(Part Of, ShapeList<Edge> Items)`.

**Why.** The redundancy could only ever be wrong, and it stands in the way of D2: with one reference to change, a new
step can't leave a fillet's edges on one solid and its shape on another.

**Touches.** `Graph.cs` (the argument), `Value.cs`, `BuiltIn.cs` (Fillet, Chamfer, Shell, the selector operations),
`BuiltIn.Shaping.cs` (Draft), `GraphFile.cs`, `CSharpExport.cs`, `Selectors.cs`, `Commands.cs` (`UseSelection`,
`SetSteps`, `SolidBehind`), the inspector's selector editor, `ArgumentText` (the text form is unchanged:
`edges(@plate: .ParallelTo(Axis.Z))`), examples, `tests/files`. **Conventions:** C14, C9.

## D5. Selector steps are Swarf's, stored as data

**Today.** Steps are Kerf's C# text (`.GroupBy(Axis.Z).Last()`) held in a text parameter and read by a regular
expression (`SelectorSteps.cs:55`). Kerf has four steps; Swarf adds `.Numbered`. A step can't refer to a node.

**The change.** Steps are a list of objects in the file. A step's fields are arguments, written as arguments are
anywhere, so a step can take a reference and survive a rename.

*Which fields, exactly* (settled with F5's review; the first build made only the axes arguments). A field a maker
might drive is an **argument**: an axis (`to`, `along`), which group is taken (`take`), a point, a count, the faces an
`of` step takes (a selector), the node a made-by step names. So `take` may be a Number node's value or a loop's pass,
and a loop can work on the first group, then the second: `.GroupBy(Axis.X)[pass(@holes)]`. A field that is one of a
fixed few is a **key**, lower case, as a choice is (D15): a geometry type (`is`), a measure (`by`), an `of` step's
`loop`. Keys are plain data for the reason choices are stored by key. *Decided (owner, with F12's review, 20 November
2026):* **a step's keys are not driven.** They stay plain choices, written in; a step's numbers and references are
arguments (as built in F5 and F7), its keys are not. A Choice node can drive a parameter's choice (D15), never a step's
type, measure or loop. Accepting a reference in a step's key later would be an addition: it changes nothing stored
now, since every key in a file today is written in. A numbered step's `numbers` are **plain data**: they are
places in the solid's own list, written in by a pick, the last resort that always warns, and driving them would make
the warning mean less. Everything that walks a graph (the check that a node uses only nodes before it, rename, delete,
duplicate, paste, a step taking another's place, moves, what uses what) reaches every argument a step holds exactly
as it reaches one written straight into an input.

| Step | In the file | Selects | In the tools' text |
|---|---|---|---|
| type | `{"step":"type","is":"line"}` | by geometry type | `.Where(GeomType.Line)` |
| parallel | `{"step":"parallel","to":{"axis":"Z"}}` | parallel to an axis (D10) | `.ParallelTo(Axis.Z)` |
| group | `{"step":"group","along":{"axis":"Z"},"take":{"number":-1}}` or `"by":"length"` | one group along an axis or by a measure; `take`, an argument, is a plain whole number that counts from 0, or from the end when negative | `.GroupBy(Axis.Z).Last()`, `[2]`, `[^2]`, `[pass(@holes)]` |
| numbered | `{"step":"numbered","numbers":[3,7]}` | by number, alone, always warning (C14's last resort) | `.Numbered(3, 7)` |
| **of** | `{"step":"of","faces":{…a selector…},"loop":"outer"}` | the edges round those faces: all, the outer boundary, or the holes | `.OuterEdgesOf(faces(…))` |
| **chain** | `{"step":"chain"}` | each edge with the whole smooth run it is part of, to a corner of more than 0.5° or a fork | `.Chain()` |
| **near** | `{"step":"near","point":{…a vector…},"count":{"number":1}}` | the nearest to a point | `.Near(10, 0, 5)` |
| **made by** | `{"step":"made-by","node":{"node":"…"}}` | what that node's operation made or changed | `.MadeBy(@cut1)` |

"Top edges, but not the hole's rim" is now `of` the top face with the outer loop.

A `take` that isn't a whole plain number is the selector's error, saying what it was given (2.5, a length); one past
the last group selects nothing, which is an error as ever. A step's **axis** is an argument in the file too: F5
accepted only a standard axis written in; since F7 it may be any argument that gives an axis (an axis node, a path, an
inline `axis.through`, a function's input), and an edge or a round face given there stands for its axis. A selector
written straight into a step's axis is refused: a selection within a selection's axis.

*As built in F7* (where the table above left it open): an `of` step's `loop` is one of three keys, `all`, `outer` and
`holes`, written in the text as `.EdgesOf(…)`, `.OuterEdgesOf(…)` and `.HoleEdgesOf(…)`. For several faces they are
defined by **the region the faces make together**, not face by face (with the review of F7): `all` is every edge of
every selected face, each once; `outer` is the edges on the outside boundary of the region (an edge between two
selected faces, or a face's own seam, is inside the region, so in neither `outer` nor `holes`); `holes` is the edges
round the openings inside it. The region's boundary is the edges of just one selected face, in loops that meet end to
end; a loop with no edge of a face's own outer boundary is an opening, and so is one, among those that have one, whose
box lies inside a larger one's of the same region (a ring of faces round a gap). So a box's top and one side taken
together have six outer edges, not eight, and their shared edge only in `all`; and a cylinder's side has both rims
outer and no opening.

*As changed with the second review of F7* (by reading: end points shared merged a hole that touches the outside at a
corner into it, and boxes compared in 3D made a hole's bottom rim "outer" where a plate's top and the hole's wall are
taken together): the loops are decided **from the topology**, and the outside by a rule that holds on a region that
isn't flat. An edge is on the region's boundary where exactly one selected face has it, once (an edge two of the faces
share, or a face's seam, which its face has twice, is inside). The boundary's loops follow the vertices its edges
share, but a vertex where two loops touch joins them only where the faces round it say so: two edges of one face join
there only if they are of the same wire of it, and two of different faces only if those faces meet at that vertex
through edges between selected faces. Then, in each region (faces joined by edges between them), **the loop of
greatest extent** (the diagonal of the box round it) **is the outside**, and so is any of the same extent (both rims
of a cylinder's side, the top and bottom of a band of faces); the rest are openings. So a diamond hole whose corner
touches the plate's edge is still the top face's opening, and the hole's bottom rim is the opening of the top taken
with the hole's wall. Its `faces` is a selector of
its own, with its own `expect`, owed, paid and remembered at its own place within the outer selector's
(`edges/steps/0/faces`); what it warns is said on the outer one, and remembering the outer one remembers it too. Of
and chain are for a selector of edges only. A near step's `count` is required in the file, a plain whole number, 1 or
more; the text writes it only where it isn't 1, `.Near(10, 0, 5, 2)`, and its point as three numbers (or one
argument that gives a vector, `.Near(@spot)`). Two edges meet smoothly, for chain, where they share an end and leave
it in opposite directions to within 10⁻⁵ radian: Kerf 0.9.0 has no test of its own (a request to Kerf is made). Two at
the same distance where near keeps only one is the selector's error.

The first four are applied by Kerf and exported as Kerf's text, as now. One thing differs in the export: edges or faces
picked by number are written `.Where((_, i) => i is 3 or 7).ToShapeList()`, since Kerf has no `Numbered`; and a `take`
that isn't written in is exported through a small helper, `GroupPlace`, that counts as the graph does. The others are
applied by Swarf over Kerf's topology, and exported as small helpers written into the exported class when used, as
`HoleLocations` is. If Kerf's `Selector` gains them, the export becomes Kerf's text and nothing in the file changes.
Suggestions from picks stay Kerf's `Selector.For`, with the new rules tried first: the edges round one face and a
chain. (Amended with F7: the nearest a point comes after Kerf's, not before. The point is anchored in space: it stays
where it is while the part moves or grows, so after a change above, a near rule may select another element, which is
why Kerf itself ranks distance from the origin last; by number stays the last resort.)

**Made by, for now, only of the selector's own shape.** Kerf's history answers one question: what did this shape's
own last operation make (`Select.New`, `ModelHistory.Generated` and `Modified`)? Following cut1's edges through a
later fillet is the topological naming problem, and nothing in Kerf traces across operations. So:

- The step always names its node, and for now the node must be the selector's own `of`: `edges(@cut1: .MadeBy(@cut1))`
  is "the rim this cut made". Any other node is an error: "Swarf can't yet follow cut1's edges through the later
  steps." There is no form without a node: if there were, changing `of` (as D2 does when a step is added) would
  quietly change what it means. With the node named, that change makes the error above, which is loud.
- Kerf answers today for Booleans, fillets, chamfers, drafts and lofts. Extrude, revolve, thicken, shell, mirror and
  the primitives record nothing, and asking throws. One pull request to Kerf fixes that (record the history the
  kernel already returns; fail, not throw, where there is none). Until it lands, made-by over those is an error
  saying so. Swarf doesn't work it out by comparing shapes: that would be a second, weaker answer the export couldn't
  reproduce.
- Tracing later needs no file change: the step may already name any node. It would need Kerf to carry each element's
  record through every operation along the chain (compose `Generated` and `Modified` from the maker to the shape
  selected of), and every operation between to record one.

*As built in F14 (21 November 2026; each decision below is* proposed *unless marked otherwise; the branch is
`format-4/made-by`, draft 15; revised the same day after the review, whose five blocking findings are fixed as said).*
Where the design above was complete it was built as it says: the step's form (`{"step": "made-by", "node": {"node":
"…"}}`, `.MadeBy(@cut1)`), no form without a node, never worked out by comparing shapes. What it left open, or Kerf
0.9.0 answered otherwise:

- **Only of the selector's own shape is a present limit, not a promise.** Naming an earlier node than the one the
  selector selects of is today the error `swarf.made-by-elsewhere`; it is meant to work once Kerf can follow what an
  operation made through the operations after it (Kerf request 27), with no change to the file: the step already names
  its maker (*decided* by the directing session with the review). The shape is "the selector's own" when the node's
  result and the shape selected of are the same shape with the same record (a group or an if that passes the very
  result on counts).
- **What "made" is** (`SwarfSteps.Made`). Kerf's `Select.Last` of the node's result: what the operation brought in or
  created, new or descended from what it brought (a tool, a copy, a feature joined on), untouched or rebuilt, even
  where it also descends from what was there; not what descends only from what was there before. `Select.New` was
  not taken: of a Boolean it has no faces at all (a hole's wall is the tool's side, rebuilt), and of an extrusion
  joined to a target nothing. One reading goes further, from the same record: where nothing was brought and what the
  operation was given held no solid (an Extrude, a Revolve or a Loft of a sketch or of faces, made a new solid),
  everything of the result is the operation's: `Last` leaves out the profile's own face (5 of an extruded
  rectangle's 6) and a full revolve's seams, which the review found a surprise; now 6 of 6 and 12 of 12 edges. That
  rule is for a solid's result only: a sketch's operation gives what its record says, and one whose record names no
  input at all (Round corners records its sketch as made from nothing, which would count the straight lines it only
  trimmed) can't be named (`made-by-unrecorded`). *After the re-check:* **a step made nothing only by what happened,
  never by a warning's code**: where none of what its record calls made is its own (new, generated from what was there,
  or from what it brought alone, rather than what was there kept or rebuilt), as for a Boolean whose tool only touched.
  So a pattern one of whose copies is off its target made the holes it cut (a pin from x = −20 in steps of 12 across a
  60 mm plate, 6 or 7 of them: five walls), where the code `swarf.cut-missed`, said of one copy, had made it "nothing".
- **What it gives, operation by operation** (each tested, `MadeByTests`, with the review's cases):

  | Node | Made by it |
  |---|---|
  | Extrude, Revolve or Loft, a new solid | all of it, the profile's face too |
  | Extrude joined to a target (a boss) | its walls and top and all its edges; its foot, merged into the target's face, isn't |
  | Cut, Hole | the tool's faces left inside the solid and where they meet it: a through hole's wall, two rims and seam; a pocket's floor and walls |
  | Join, Intersect | the tool's faces that remain, so the order of the operands decides: Join(plate, boss) gives the boss's, Join(boss, plate) the plate's |
  | Fillet, Chamfer, Draft | the new faces and their edges, not the faces trimmed |
  | Pattern cut from a target | every copy's faces, the first's too (the whole pattern is the tool) |
  | Pattern joined to a target | every copy's faces, the first's too (the whole pattern is the tool) |
  | Pattern made new | the copies, not the solid copied, which was given |
  | Mirror joined to its solid | the copy's faces, and faces merged with the original's |
  | Thicken or Sweep joined to a target | what the slab brought (its foot merged into the target's face isn't) |
  | Box, Cylinder and the other primitives | everything of itself |

  Recorded surprises, which Kerf 0.9.0's record can't do better and the guide says plainly: a face merged from what
  was there and what was brought counts as made (a boss flush with the plate's corner makes two of the plate's whole
  side faces, merged with its walls, and the plate's corner edge); the order of a Boolean's operands decides what is
  "brought"; a pattern's first is the solid it was given. Request 27 asks Kerf for more.
- **What can't be named, each the selector's error with a code**, judged by one judge (`SwarfSteps.Problem`) that the
  evaluator, the inspector, the rule finder and the tools all ask, never from a list of operations:
  `swarf.made-by-unrecorded` where the node's result has no record (Shell, Split, an Offset of a sketch, a Sweep or a
  Thicken made a new solid, a Sketch, a Place); carries the very record of a shape it was given (a Move or a Rotate,
  whose copy shares what it moved; a Fillet, Chamfer, Shell or Draft with nothing chosen; a pattern of one: found by
  the record's identity, `PartValue.Unrecorded`, which the evaluator sets); is of only the last of several steps (a
  Join, Cut or Intersect with a list of tools, which says so on its result); is made by the nodes inside it (a loop,
  an if, a switch, a group, a list or a function's call); or records nothing brought and every face and edge as one
  it was given, rebuilt (a **Mirror made as a new solid**: its copy is new, but the record can't tell its faces from
  the original's, so it can't be named, and says so; before the review it said, untruly, that it made nothing).
  `swarf.made-by-nothing` where it made none of the kind, or none of its own (a Cut whose tool only touches the plate
  counted the plate's top face as made, which was untrue).
- **Its words** say what to do in the words on the screen, never the tools' text or a parameter's inner name.
  Elsewhere: "Swarf can't yet follow the faces boss made through the steps after it: these faces are selected of
  rounded.", and "Choose another rule for the faces. Only one step can sit straight after boss and select by what it
  made: if this is to be that one, splice chamfer up to straight after boss (Alt+Shift+Up, or Shift as you drag), so
  the steps after it work on its result; any other step that selects by what boss made then needs another rule."
  (Another rule first, after the re-check: splicing the bevel up left the fillet in the same error, whose own advice
  undid the splice.) (The review found that "select of boss itself", followed, made
  the fillet between them drop out of the model, said only as nothing remembered.) For a block: "Make the selection
  inside drilled's block, of the node there that made them, or choose another rule for them." A missing maker says
  which way it went, the same in the step's words and the error: "made by drilled, which was deleted" and "These edges
  are those made by drilled, which was deleted."; "…which can't be seen where this was pasted". A splice is not a
  delete: the step keeps naming the node it moves (`Deleting.Plan`'s `moving`), so where it would land below the step
  the splice is refused saying so, and anywhere else the step says what is so of it.
- **The cache** (the review's first finding). Whether a maker can be named, and whether it is this selector's shape,
  are judged before a selection is cached, against the node's own result with its warnings, and the maker's name is
  part of the step's equality, so two selectors of one shape naming different nodes never share an answer. (A Fillet
  with nothing chosen gives back the very Part, so "of box, made by box" and "of rounded, made by rounded" had one
  key; one evaluator gave each the other's answer by chance.) The other keys a selector's or a step's equality feeds
  were checked: the operations' keys take values by identity (a selection by its list, a solid by its Part), which
  decide their results; the other steps' arguments decide what they select; the graph's own comparisons see steps
  with no name.
- **In the file and the check** (*decided* by the directing session with the re-check): **the maker is whatever the
  selector's own shape is, in whatever form a shape may take**: a reference by id, a path into a group or a list
  (`{"path": {"root": …, …}}`, as a shape's), a function's input, or a missing input once it was deleted or pasted out
  of sight; never a value. It is accepted and refused exactly where a selector's shape is (`GraphCheck`: the same
  forms; in a sketch, before it), and so in the tools' text (`.MadeBy(@feature.drilled)`) and the export (by the node
  the path reaches). A maker by path is judged by the node it reaches, as any other (a loop reached by path is still a
  loop), and named as the inspector shows a path ("made by feature.drilled"). The edits rewrite it as they rewrite the
  shape: moved out of a group by a plain move, both become `@feature.drilled`; by a splice, the shape takes the group
  (whose shape is the same solid) and the maker the path, still the same shape; the group renamed, both follow; the
  node inside renamed, both are written again with its new name (D1); the group deleted, the maker is missing and says so. (Before, a node holding a made-by step moved out of its group was
  given a path the file refused, so the document couldn't be saved.)
- **A function's input is judged by the shape given, whatever made it** (the last check, N3). A result the nodes inside
  its node made (a loop's, an if's, a switch's, a function call's) carries that mark from where it is produced
  (`PartValue.MadeInside`), so it travels with the value: given through a function's input, reached by a path or as a
  list's item, "made by" it is the same `made-by-unrecorded`, in the same words, naming that node ("Swarf can't say
  which edges holes made: it is a Repeat, whose result the nodes inside it made…"). A loop's result in particular
  carries the record of its last pass alone, so before this, a function that rounded "the rims its input shape made",
  given a Repeat that drilled two holes, rounded one, and said nothing. A group's result is the result of its last node
  that makes a shape, so a group that ends in a cut, given in, is the cut's and works.
- **Every edit:** rename, duplicate, paste, moves and "what uses what" reach the node as any reference; a step taking
  its place leaves it alone (D2.3), so a step put after the maker makes the selector `swarf.made-by-elsewhere`, loud;
  a delete never hands it to the deleted node's base, which didn't make what it made. The maker's reference is always
  its own object, never the shape's, since traversals tell the two apart by reference.
- **The rule finder** (`SelectorSearch.MadeBy`, asked through `Selectors.MadeByFirst` by the choosing bar, the picks
  panel and the tools' `selection`, and only where the judge says the node can be named) offers **one** made-by rule,
  first: made by the node alone where the picks are all it made; else that narrowed by the first one more step that
  tells them apart, in the order a maker looks for one: a kind; for edges, parallel to X, Y or Z, then the first or
  last group along an axis, then a group between; for faces, the groups before parallel. The plain rules keep their
  places after it (a hole's two rims: "made by drilled › circles", then "circles", "the 2nd along X"). The boss's four
  upright edges, the guide's own case, are "made by boss › parallel to Z". It isn't offered where a pick is something
  the node didn't make, nor where it made everything of the kind (a primitive: "all" says it more simply). Measured:
  on every kept example's last solid, reading the record and finding a pick outside what was made takes 0.02 to 1.1
  ms, the picks it fits at most 0.3 ms, one of what was made with every narrowing tried at most 0.6 ms (9.5 ms the
  first time a process groups faces at all, the runtime compiling Kerf's grouping, which the pick's own search does
  too); a whole pick's command, the rims of a drilled plate, 4.7 ms warm (66 ms the first in a process, compiling).
- **The inspector's Add a step…** offers "made by" the selector's own shape's node only where the judge says it can
  be named, on the very shape it counts, with the count it will give ("made by drilled (→ 3)"); never on a Move, a
  Fillet with nothing chosen or a loop. A made-by step whose node can't be named counts nothing there.
- **The export** asks the same record by the same rule, of the Part the code makes: `MadeEdges(Maker(drilled, plate,
  "drilled"))` as the first step, or `MadeBy(so far, MadeFaces(…))` after another; `Maker` checks when the code runs
  what the graph checks (a record there, and not merely the one of the shape the node was given: a pattern of one,
  its count set by a parameter, throws, saying so, where it chamfered the plate in silence), and `MadeEdges` and
  `MadeFaces` throw where the graph says nothing was made or the record can't say. It refuses outright what the
  graph alone can tell: another node than the selector's shape, a Move or a Rotate, a loop, a group or a call, and a
  Boolean whose tool is a list node. One thing the code doesn't check: a Boolean that changed nothing (the graph's
  `made-by-nothing` from its warning); its code selects what the tool's record says.
- **In words:** "made by drilled" in the bar, the inspector and the graph's rows ("edges › made by drilled › circles").
- *Fixed (21 November 2026, `fix/a-rename-rewrites-paths`; D1's "a path names by name"):* renaming a node inside a
  group didn't rewrite a path that named it, for a selector's shape or a maker alike, and the node then failed
  (`swarf.no-property`). A rename now writes both paths again with the new name, in the same step.
- **Known, for the owner** (not for this round): a made-by selection that follows rightly still warns
  `selection-changed` when what was made moves or changes (a pocket's floor edges when its depth changes), since that
  is how a selector's memory judges any selection (D6).

**Why.** The file no longer holds another library's method names, a step can name a node, and the rules a maker
actually means have words.

**Touches.** `Selection/SelectorSteps.cs`, `SelectorSearch.cs`, `Selectors.Describe`, the wizard, `ArgumentText`,
the picking-and-selectors page. **Conventions:** C14.

## D6. What a selector selected when made

**Today.** The fingerprint is `n=4;t=Line;c=…;s=…`, one box round the whole selection (`Fingerprint.cs`). It warns
when the count or type changes or the box moves by more than its own size (`:81`). A selector made from the palette is
stored with an empty fingerprint and can never warn (`Selectors.cs:28`; run). On a box narrowed from 20 to 14 mm,
sixteen pairs of numbered picks accept a different edge in silence (run).

**The change.** `expect` holds the count, the types, the box round the shape it was of, and up to 64 elements.

*As changed with the review of F7 (owner, 20 November 2026).* The first build gave each element its place and size as
fractions of the shape's box and a **margin**, half the distance to its nearest look-alike when it was made, and
warned when an element, matched nearest first, moved more than its margin. The review found, by running it, that a
different selection passed in silence four ways (two elements at one centre, the inside corner and the outer edge at a
stepped shaft's shoulder; a look-alike added later, 12 mm from a remembered hole on a 200 mm plate; a plate grown from
200 to 600 mm, which shrinks every fraction against margins stored for the old size, so a numbered pick moved to the
neighbouring hole; and anything past the 64th element), and that it warned falsely at ordinary changes (a row of holes
dimensioned from an end, the plate made longer; holes 40 mm either side of the centre, the plate made wider than they
are apart; a plate's top edges, the plate under a boss made taller), saying that elements moved that hadn't. The root
was the margin: a thing derived once, against the neighbours there were then, in a frame every unrelated feature moves.
So nothing derived is stored, and the check is made **against the shape as it is now**:

- **Stored, for each element, only what it was:** its type, `at` (the centre of its box) and `size` (that box's extent
  along X, Y and Z), both in millimetres. Once, the box round the shape the selector was of, `shape`, so that a place
  can be compared as a fraction of the shape too. In the whole of `expect`, `at` is always a box's centre and `size`
  always its extent, in millimetres. Each element is written on one line: `{"type": "circle", "at": [0, 0, 2.5],
  "size": [6, 6, 0]}`. Size is what tells two elements at one place apart (a shoulder's two circles); nothing more
  intrinsic (a circle's radius) is stored, since size tells them apart wherever radius would.
- **The check.** The selection is the same if, for every remembered element, the element of the shape now that best
  matches it, among *all* the shape's elements of its kind and type, selected or not, is one now selected; those best
  matches all different, and so exactly the selection. The best match is the one nearest the place the remembered
  element maps to; of several at that one place (within a thousandth of a millimetre), the nearest in size; of those
  alike in size too, a selected one; and to count, it must be **alike in size** to what it maps to (within a half: a
  bottom face a third the size of the one that was there is another face, though it is still "the bottom"). So a
  look-alike added later, or one that shares a centre, is seen, because the comparison is with everything the shape
  has now.
- **Frames.** A remembered place is mapped into the shape now in more than one frame, and if in **any** frame every
  remembered element's best match is its selected counterpart, the selection is the same and nothing warns:
  - in **millimetres as they are**, and **as fractions of the shape's box** (then and now; distances are then taken in
    millimetres in the box as it is). In these two the best match must also be **plain**: no other like it within twice
    its distance. A change that moves every like element together leaves each still plainly nearest its own old place
    (a fillet's radius changed); one that moves them by about the distance between them doesn't, and is not taken as
    the same (a row of five holes, the plate made three times as long: as fractions, the hole at 45 mm lands nearer 60
    than 45, and a pick moved to 60 would pass);
  - **exact frames**, which count only where they carry every remembered element onto a place where one like it is
    (within a thousandth of a millimetre): along each axis, the box's low end kept, its centre, its high end, or its
    fraction, one choice for each axis (a hole dimensioned 30 mm from the plate's left end; the plate's top edges, the
    plate made taller under a boss); and, **where the shape's box has the sizes it had but in another order**, each of
    the quarter turns about the box's centre that carries them so.
- **Turned parts.** A part moved as a whole keeps every fraction of its box. A part turned as a whole moves every place
  in millimetres and turns its box, so neither of the first two frames gives its elements back; and a turn is
  invisible to a box but for its sizes changing order. So a **quarter turn** (the common one: a part laid flat to
  print, or stood up) is recognised wherever the box's sizes change order, and the same elements, carried with the
  part, are quiet. A rule that, on the turned part, selects other elements (its top edges, now that another face is on
  top) is a different selection, and warns, as it should: the result is no longer the old part turned. A turn **by
  any other angle** warns, loudly, and is remembered anew; and a half turn about an axis of the box, which leaves the
  box as it was, warns too, since on a part with that symmetry it is indistinguishable from a swap.
- **Count and types** are compared first. **More than 64 elements:** none is held; the selection is remembered by its
  count, its types and `box`, the box round it all (`at` and `size`), and it warns when that box isn't what it was in
  any frame, each side to within a hundredth of the shape's size that way (F5's rule, a box moving by its own size,
  let the 65th to 70th of 70 hole rims swap to the holes' bottom rims in silence). An `expect` holds `elements` or
  `box`, never both and never neither: nothing is written that isn't read.
- **What it says is what is so:** for each remembered element whose best match isn't selected, where it was and what is
  selected in its place ("the circle at (12, 0, 2.5) mm in place of the one at (0, 0, 2.5) mm"; at one place, by
  their sizes), in the frame that gives most back; never that an element moved. The view's marks and the inspector's
  "Then and now" show those pairs.

Tests fix the behaviour (`ElementTests`, the review's cases kept exactly): the four silent cases warn (the shoulder in
both directions, and a counterbore's floor rim against its hole's mouth); the false warnings are quiet, and so are a
row of 12 holes at a 15 mm pitch from one end on a plate made 210 or 260 mm (at 260 each hole has moved two pitches,
onto the place of the one two along), holes at ±40 mm on a plate from 100 to 150 mm, a plate's four top edges with the
plate under a boss from 20 to 60 mm tall, one hole 30 mm from an end on a plate from 100 to 200 mm, a plate's top
edges at any length, a plate made wider, the bracket's fillets' edges with its plate or its boss made taller (and an L
bracket's corner and wall-top edges, the wall made taller), and a part moved, or turned a quarter about each axis, for
every element and every pair of faces. A box made taller, wider or moved doesn't warn; on a 20 mm cube narrowed to
14 mm, every pair of numbered edges remembered, against every other pair selected, warns, and the same pair never does.
The "sixteen pairs" this section first named could not be found again as the run that counted them had them; every
pair against every other stands in their place, with the harder cases above.

*As changed with the second review of F7 (owner, 20 November 2026).* The review ran the rule above against new cases and
found two families of silent swap and a family of false warnings. "Any one frame will do" resolved ambiguity to
silence: a row of 12 holes at a 15 mm pitch from one end, the plate made 215, 230 or 260 mm, passed a pick on the hole
one or two along (keeping the left end gives one hole back, the centre or the right end another); so did a centred
pattern that gained holes, a 4 × 4 grid from a corner grown both ways, 64 rims of a grid lengthened by a pitch, and
any edge, face or rim of a part turned a quarter where the turn could be told no other way (44 single edges of the test
plate, 56 of 56 rims of a square plate with a hole at each corner). And an element known only by its type and its box
warned at a feature's commonest edits: a boss's rims when its radius went from 5 to 8 or 12 (the half-size limit), a
box filleted all round when the radius went from 1 to 3, a chamfer's lower edges from 1 to 3, a pocket made longer or
wider ("another like it is about as near": the line where a fillet meets the top and the one where it meets the side
looked alike). So:

- **Each element is stored as what it is:** `type`; `at`, **a point on it** (an edge's midpoint by length; for a face,
  the point of the face nearest the centre of its box), where the centre of its box need not lie on it; `size`, its
  box's extent along X, Y and Z, as before; `measure`, its length (an edge, mm) or area (a face, mm²); and `facing`, the
  ways it faces: a face's outward normal at `at`, or the outward normals at `at` of the faces an edge lies between, each
  once (a seam lies on one face; a sketch's edge on none), in order. Facing is what tells the line where a fillet meets
  the top from the line where it meets the side, whatever the radius. `shape` holds the shape's box, `centre` and
  `size`, and `mean`, the mean of its vertices' places. Each name means one thing throughout `expect`: `centre` a box's
  centre, `size` a box's extent, `at` a point on an element. One element is one line:
  `{"type": "line", "at": [0, -10, 5], "size": [30, 0, 0], "measure": 30, "facing": [[0, -1, 0], [0, 0, 1]]}`.
  The reader is strict about every field: each is required, nothing else is allowed, a facing's directions are of
  length 1, and a face faces one way.
- **The cap is 256** elements (it was 64). Measured: 256 remembered rims of a plate of 3,000 edges cost about 50 ms to
  remember and 60 to 150 ms to compare (the more frames the change allows, the more), on a machine other work shares;
  a shape's elements are measured once, and only as many as a comparison looks at.
- **Like** is the same type and the same facing (within 10°, once turned with the frame). Among those like it, the
  best match is the nearest in place, and of several at one place the nearest in `measure`; **size is no veto** (a
  feature resized is still that feature) and only breaks what measure leaves tied. The match must be **clear** in the
  frames that look for the nearest: along the line between it and any other like it, the place is less than half as
  far from it as from the other, so what both moved by together (a radius, a pocket's side) doesn't count, and one
  with no other like it is the only one that could be meant.
- **Every frame is worked out**, not the first that agrees. A frame **explains** the change where it carries every
  remembered element onto a like element, each a different one (exactly, in an exact frame; clearly, in the other two).
  If no frame explains it, it warns. If those that explain it all name the same elements, it is the same exactly when
  those are what is selected; if they aren't, it warns, saying what is selected in place of what. **If frames that each
  explain the change name different elements, it warns that this can't be told:** "This may not be what was chosen: the
  part changed in a way that fits more than one of its edges, so which was meant can't be told (the circle that was
  through … could now be the one through … or the one through …)", and the view marks each element it could be
  (`PlaceSource.Candidate`) beside where it was. A quarter turn counts under the same test: **every turn that fits**
  must name the same elements. A turn fits where it carries the box's sizes and the **mean of the part's vertices**
  (stored in `shape`): a part with one way round fits one turn, and the same elements carried with it are quiet; a part
  the same each way round fits several, and warns. Where a turn fits, the part was turned as a whole, and the turns
  that fit are the only frames.
- **Known and deliberate warnings.** Geometry can't tell which hole was meant where the change fits more than one: the
  row of 12 holes on a plate made 260 mm warns for each hole picked alone, the right one too (keeping the left end gives
  each back, the centre the hole two along); the whole row, which only the left end gives back, is quiet. A part the
  same each way round turned a quarter warns for each of its rims, and a plain box turned a quarter about Z for its top
  face (turned about Z, or turned over as well, fit alike). That is the rule, loud where it can't tell, not a fault.

The review's cases are the tests (`ElementTests`): each silent case warns; the false warnings are quiet (and the boss
from 5 to 6); every silent case of the first review still warns (the shoulder both ways and the counterbore's rims, by
facing and place now, not size; the identical hole added 12 mm away; the neighbouring hole on a plate made 600 mm;
the post joined under the Draft's plate, whose own bottom face is still there and is the best match). Every other
case kept its result.

*As changed with the third round of F11 (20 November 2026).* A sketch on a 60 × 40 × 10 plate's top, a boss 12 mm
across and 18 tall joined in before it: its plane now selected the boss's top, and nothing was said. The frame that
keeps the box's high end in Z carried the remembered point exactly onto the boss's top, and nothing asked whether that
face had the remembered extent; the frame of the box's fractions, stretched only in Z, did the same. So:

- **An exact frame gives an element back only with its extent.** It says how the whole part changed: along a kept end
  or centre things moved without changing size, along a kept fraction they were scaled by the box's ratio, and a quarter
  turn turns the axes. So the match must have the remembered `size` carried that way (to the tolerance a place is held
  to), and a `measure` that agrees: unchanged where no axis it spans is scaled; a line's by how its box's diagonal
  scales; a flat face's by how the frame scales an area in its plane; a curve or curved face scaled is held by its
  extent alone.
- **The fractions' frame holds extent along the axes it doesn't stretch.** Where the box is the same size along an
  axis, that frame reads the part as unchanged that way, so a match whose extent changed along such an axis isn't
  clear in it. Along a stretched axis size is still no veto (a hole keeps its size on a plate made longer), and in
  millimetres as they are size is no veto at all (a boss resized in place is still that boss). The boss's top now
  warns: "the plane of 12 × 12 × 0 mm through (0, 0, 18) mm in place of the one of 60 × 40 × 0 mm through (0, 0, 10)
  mm". A block as large as the plate joined on top stays quiet: its top has the plate's extent, and the solid is the
  plate made thicker in all but its history.

*As changed on 23 December 2026 (draft 41; conventions.md, C14, proposed).* A chamfer of "the last hole" went to the hole before
it once that hole's cut was suppressed, and nothing was said: the frames gave the remembered hole back as "the nearest like it", and nothing
remembered said that one was there already and wasn't chosen. So:

- **`others`** in each `expect` (and case) with `elements`: for each selected element that others are like, by its number from 0,
  `like`, those that weren't selected, `at`, each four numbers, its place and its `measure`; `[]` for none, never left out. At most 256,
  the nearest; `more-others` counts the rest, where there are any.
- **`shapes`**, at the document's top level: each shape selectors remember, once, its `centre`, `size` and `mean` as before and its
  `marks` (at most 40): a `corner`, a `ring`, an `arc`, a `ball`, a `tip` or a `bulge`, with `outline`, whether it is of the part's outline, `at`, and what one of
  its kind has of `size`, `look` and `made`. An `expect`'s `shape` is its number there, from 1. One no selector is of is refused (where the last selector of one is set to `"unset"` by hand, take it out too), as is a number
  that isn't there. What a node's own rule took (`places`) keeps its shape inline.
- **`middle`** in an element, where the place it is known by isn't `at`: a round edge's centre, a round face's middle on its axis.
- The marks say how the part was turned, moved or mirrored, by any angle, and the frames are asked of the part put back. The known and
  deliberate warnings above are gone for a row from one end, a symmetric part turned a quarter and a box's top face, all of which can now
  be told; a centred pattern that gains holes still warns whichever is picked.

```json
"shape": 1,
"elements": [{"type": "circle", "at": [26, 0, 5], "size": [8, 8, 0], "measure": 25.1327, "facing": [[0, 0, 1], [1, 0, 0]], "middle": [30, 0, 5]}],
"others": [{"like": 0, "at": [[-30, 0, 5, 25.1327], [0, 0, 5, 25.1327]]}]
```

*As changed on 24 December 2026 (draft 41; C14, proposed).* What an `expect` (or a case) holds is of the graph before the last edit, and not of when the selector was
made: each edit that changed nothing of the selection brings its shape, elements and `others` along (`count` and `types` can't differ; `facing`, `frame` and `line` stay as they were at
the pick, turned with the part). One that was warned of stays as it was before that, and holds what was said:

- **`doubt`**, in an `expect` with `elements` or a `box`: what was said of the selection after an earlier edit and isn't answered yet. Text, or where a length is in it a list
  of text and lengths, as a Joint frame's `doubt`. Left out where there is none; empty is refused.
- **`missed`**, `true`, in an `expect` or a case: the part was changed more than once since this was true of it, with nothing worked out between to follow. Such a selection is
  taken for the same only where the part is plainly as it was. Left out otherwise; `false` is refused.

Before that, every `ElementTests` case kept its result; the jump, a plate made thicker or longer, a pocket's floor under a deeper,
narrower pocket inside it, and the block as large as the plate are tested beside the sketch (`SketchTakesStateTests`).

**A selector is never stored without `expect`.** It holds what it selected when made, or the word that it holds none:
`"expect": "unset"`. The file reader refuses a selector with no `expect`.

**Remembering, restated** (with F5's review; the first build wrote `"unset"` into the document and let the store
change the graph "at the first good result", which let a changed selection be remembered as the right one, made a
file the maker only opened count as changed, flashed a warning after routine edits, brought back dismissed messages
and refused a drag). A selector with a rule and nothing remembered is **owed** what it selects. The rules:

1. **A fill belongs to the graph it was owed by.** The selector is paid by the graph in which its debt first
   appeared, from that graph's own evaluation; an edit never gets in ahead. A block, a bore and a fillet of
   `edges(@block: .GroupBy(Axis.Z).Last())` with nothing remembered; a Cut of the bore from the block added after the
   bore. The Cut takes the block's place (D2.3), the fillet now selects five edges, the hole's rim among them, and it
   warns, "5 edges instead of 4", because the four it selected before the edit are what it remembers. So the
   assistants' tools settle the graph as it stands before applying an edit; and the app's store gives one
   evaluation that no later edit cancels **only to a graph in which a debt first appears** (a selector, at a place,
   that no earlier shown graph held owed). That evaluation answers one question: could the selector's own graph pay
   it? If it can, that is what is remembered, whatever was dispatched since.

   **A debt its own graph could not pay floats** (the third review of F5, 20 November 2026; the rule before passed
   it to the next graph made, which queued every edit's graph). It is paid by the first ordinary, shown evaluation
   (the one that draws the model, cancelled by the next edit) to finish with a good selection for it. There is no
   earlier right answer for a later edit to overtake, and the graphs a maker drags through on the way to mending a
   failed shape are not ones they settled on. So a drag, or any run of edits that makes no new debt, queues
   nothing: **the queue is bounded by new debts, not by edits.** A body's selector floats only to a shown
   evaluation that previewed its function with the call it is always paid from (below), so which call the maker is
   looking at never decides what is remembered.

   What ends a queued evaluation besides its answer: **another document** (the queue is dropped, and what runs is
   cancelled, when `AppState.Document` changes); **nothing needing it** (one whose debts no graph the state still
   holds carries, shown, saved, undo or redo, is cancelled and dropped; a graph bringing the debt back is owed
   anew); and **patience**. Nothing waits for ever on an evaluation of a graph the maker has left: once the shown
   graph has settled, the store waits for the evaluation at the head of the queue at most ten seconds more
   (`AppStore.Patience`). Then it is set aside: it runs on, and it is still the only evaluation that may pay its
   debts, so a slow answer is never overtaken, and what it pays when it answers is paid then, as a fill. But
   nothing waits for it: the queue moves on, the store is idle (so an assistant's tool call returns), and the
   results held back while the answer was on its way are shown, each selector still owed warning that nothing is
   remembered (`swarf.selection-not-remembered`), with *Remember this selection* beside it. That is what the maker
   and the assistant are told, because it is what is so; if the answer comes, the warning goes, or becomes that the
   selection changed. An evaluation that **fails with an exception** (the evaluator itself, not the graph) has not
   shown that its graph couldn't pay, so its debts don't float: each stays owed and unpaid, warning that nothing is
   remembered, with *Remember this selection* beside it and the failure said on the node (`swarf.evaluator-failed`),
   and nothing is remembered there until the maker or an assistant remembers it (the fourth review of F5: floated,
   such a debt was paid in silence by the next shown run, of a later and perhaps edited graph).
2. **Filling is not an edit.** It makes no undo step, and it does not mark the document changed: no mark in the
   title, no autosave or recovery copy, no question on closing, no unsaved-changes guard in the browser, for a file
   the maker only opened. It is saved with the next save. Nor does it look like an edit to anything else: what the
   last edit said is left as it was (a message the maker dismissed stays dismissed, and its changes can still be put
   back), and a drag in progress is not refused because a fill arrived.
3. **Undo and redo never undo a fill.** A fill reaches the selector in every graph the state holds: the one shown,
   the one last saved, and each undo and redo step. And a graph that turns up later holding a selector already paid
   (a node pasted from before the fill) is given what was paid on its way in. So no undo, redo or paste can bring
   back an unset selector to be filled again from a later, different graph.
4. **No warning while the answer is on its way.** A selector waiting for its own graph's results is shown as being
   worked out, like any stale result. `swarf.selection-not-remembered` is shown only once the graph has settled and
   the selector still has nothing remembered (its shape failed, nothing reaches it), or once the store has stopped
   waiting for an answer that is slow to come (rule 1's patience).
5. **Remembering anew is a deliberate act with its own name.** *Remember this selection* in the app; the tool
   `remember` for an assistant, whose reply says what changed: "remembered anew: 5 edges where it remembered 4".
   It is done at the node whose selection changed (`swarf.selection-changed`): each node made from it says
   `swarf.made-from-changed-selection` ("Made from root, whose selection changed: …", C14, 2 December 2026, *proposed*)
   and is cleared by remembering there, with nothing of its own to remember. Nothing of this is saved.
   Nothing else accepts a changed selection (an edit that changes nothing of it carries the memory along: above, 24 December 2026). Setting a selector whose `of` and steps are unchanged changes
   nothing and keeps what it remembers, so an assistant sending a row's arguments again to change a radius cannot
   accept a changed selection by accident. Setting one with another `of` or other steps makes another selector,
   owed what it selects by the graph that makes it (and the tools' reply says what it selects, and what the one it
   replaced remembered where that differs: "…, and remembers them, where it remembered 4"). Picks know what they
   select, having been made on the solid in the view, and are remembered at once.
6. **In a loop's body, the pass it was remembered at** (below): filled and remembered from the selector's own last-pass
   selection, which the evaluation reports for every selector by where it is written, never by working the selector
   out again from its shape; and `expect` says which pass that was.
7. **Where it can't be remembered, that is said.** The app's button stands beside the warning it answers, and that
   warning is there only once the result is in, so there is nothing to press while the model is being worked out;
   should it ever stand where there is no selection to accept, it is unavailable with the reason beside it ("Wait for
   the model to be worked out."). The tool says why for each selector it couldn't remember. It remembers every
   selector it is asked to at once, from one state, in one replacement of the graph and one undo step
   (`Commands.Remember` with several places), and its reply is built from what that command did at each place, never
   from what it meant to do: in the app the command runs after whatever the maker did meanwhile.
8. A command that only reads never writes the file it read, and says what is so: which selectors the file still
   holds unset though what they select is now known (the next edit saves it), and which can't be worked out at all.

What a selector is owed has an identity in the graph in memory, never in the file: it follows the selector through
every change that keeps it (its shape's reference followed when a step takes its place, a copy) and is made anew by
every change that makes another selector of it, so a rule changed while the answer was on its way is never paid the
old rule's answer. A debt is paid **at each place it is written**: where two places in the graph that pays hold the
same debt (a copy and its original, the copy's shape another solid), each is paid from its own selection (the third
review of F5: paid once, the copy remembered what the original selected). A place first seen while its debt is still
waiting, or already paid, at an earlier place, and whose selector is the same selector there (the same `of`,
resolving to the same node, and the same steps), waits for that earlier answer and is given its payment: a copy made,
or a node cut and pasted, after an edit and before the answer arrived, and a node pasted from before the fill. It
then warns, as any selector does, if what it selects in its own graph differs (the fourth review of F5: owed by its
own graph, a copy made after a Cut moved its original remembered the cut's five edges in silence, where a copy made
after the answer carried four and warned). A copy whose `of` was followed to another shape (a group duplicated with
its own solid inside, a paste onto another solid) is a different selection, and is owed by its own graph in turn.

**A reference followed keeps the debt; a shape chosen is another selector.** Every change that follows a selector's
reference to where an edit moved it keeps its debt, and what it remembers: a step taking its shape's place (D2.3),
and a splice that gives a Fillet another `of` (D2's splice: its base, so its selection's shape). So a fillet owed
when spliced is paid what it selected of the earlier solid, in the graph its debt first appeared in, and warns on the
new one if it selects otherwise there: loud, by rule 1, never the new solid's answer remembered in silence. A shape
*chosen* (the inspector's Of, the tools' `set` with another `of`) is another selector, owed anew (`Selector.Of` set
with `with`).

**The one gap between memory and disk.** A save made while a fill is still on its way writes `"expect": "unset"`,
as the graph saved holds it. The fill then arrives and, being no edit, replaces the saved graph too, so the document
counts as saved though the file still says `unset`; the next save writes what is remembered. If the file is opened
again before that, the selector is owed afresh and paid by the opened graph, which is the same graph and gives the
same answer, unless the file was changed elsewhere meanwhile. Nothing is quietly wrong, but the file holds less than
memory did.

**Its form until F7.** `expect` was `count`, `types`, `box` (`centre` and `size`) and, for one flat face, `frame` (`x`
and `normal`): one box round the whole selection, with thresholds as weak as "Today" says. Since F7 it is `count`,
`types`, `shape` (the shape's box and its vertices' mean), `elements` (or `box` beyond 256), `frame` and, in a loop's
body, `pass`: `{"count": 4, "types": ["line"], "shape": {"centre": [0, 0, 0], "size": [80, 50, 8], "mean": [0, 0, 0]},
"elements": [{"type": "line", "at": [-40, -25, 0], "size": [0, 0, 8], "measure": 8, "facing": [[-1, 0, 0], [0, -1,
0]]}, …]}`. The old selection's marks are the changed selection's warning's places (D17):
where each remembered element not given back was (a point) and what is selected now in its place.

**Which evaluation, where a node runs more than once.** The check is part of the selector's own evaluation, so it is
pure and runs wherever the selector does. What matters is where `expect` is recorded from and where its warning is
shown:

- *Changed* (owner, 3 December 2026, with the second review's findings; `fix/every-call-checked`, **draft 35**): **every
  pass and every call remembers its own case.** A selector inside a loop's or a function's body holds, under
  `"cases"`, what it selected for each instance, by its way (`"again#2"`, `"c2"`, `"again#2/c2"`; a function's defaults
  previewed under the function's id, `"fn.…"`), each value D6's `expect` object without `"pass"`, and `"as-made": true`
  where it was remembered as its call or pass was made and not looked at since. `"expect"` is `"unset"` inside a loop or
  a body. Each instance is checked against its own; one is owed only once a run reaches it. The open point (every pass,
  or its first) is closed: every pass. GraphCheck refuses an `expect` inside a loop or a body, `"cases"` outside them,
  a case that isn't a whole `expect`, `"cases"` on a selector with no rule, a way that doesn't lead where the selector is
  written (each step a call or a loop's pass from 0 in the instance before it), and more than 8,192 cases; nothing is
  dropped or filled again on reading or writing. A draft-34 file is refused, as its body's `expect` meant the reference
  case. What follows is the history this replaces.
- **In a loop's body** (draft 34 and before): the pass it was remembered at. *As changed with the second review of F7:* checked at the last
  pass, a Repeat given one more pass, the commonest edit a loop has, warned by construction (the selection remembered
  was the old last pass's, compared with another pass's). So `expect` records **which pass it was remembered at**,
  `"pass"`, counted from 0 as a loop's own pass is, present only in a loop's body (the innermost loop round it). Fill and
  *Remember this selection* store the pass the maker is looking at, the last, as shown. The selector is checked **at
  that pass**: a pass before it is checked in its own right (where the loop now runs fewer, the last is one of these),
  that pass is checked, and every later pass says what that pass said, so the last pass, the one shown, does; the
  warning names the pass it speaks of ("Edges: In pass 2, where it was remembered, this selector now selects …"; "In
  pass 1, the last the loop runs (it was remembered in pass 3), …"), with no marks where that pass's shape isn't the
  one shown. A selector moved out of a loop keeps its pass, which is then not read (a move doesn't change what a
  selector remembers); it is checked as any other, and remembering it anew drops the pass.
  *Amended* (fix/operations-after-the-soak, 21 November 2026; conventions.md, C14): **a pass before the one remembered
  isn't compared**, as nothing was remembered of it, and another pass's selection differs from it by design ("In pass
  1, the last the loop runs …", which claimed a change that might not have happened, is gone). It says, truly, that it
  can't be checked (`swarf.selection-pass-not-run`: "This selector's edges were remembered in pass 3 of the loop, which it
  doesn't reach now (this is pass 1), so they can't be checked against what was remembered.", with Remember this
  selection, which remembers it at the last pass the loop runs, as a fill would, or the passes given back; its code is its own, not the function body's `swarf.selection-unchecked`, which Remember refuses), so where the loop now runs fewer passes, the last pass, the one shown, says so;
  never silence, which would show an unchecked selection as checked and hide a real change. Where the loop reaches the
  remembered pass, that pass and those after it are checked as above, and the last says what that pass said. Not
  `swarf.selection-not-remembered`, which the store reads as a selector owed what it selects. The soak found the kept
  `group-by-a-loops-pass` with its count lowered from 2 to 1 warning that its one pass's selection had changed, though it
  took its own group as the rule says; it now says it can't be checked.
  *Open, for the owner before the freeze:* whether a selector in a loop's body should remember every pass, or its first,
  so that changing a count never leaves it unchecked. Remembering the last, as now, leaves it unchecked whenever the
  count is lowered.
- **In a function's body** (draft 34 and before): the function's **reference case**: its inputs' defaults where every input has one, otherwise
  its first call in reading order. (That is the reverse of `Tree.PreviewCall`'s choice, the first call and else the
  defaults, which is what F5 pays from: F7 changes what a body's selector is paid from, not what the preview shows.)
  `expect` is always worked out from the reference case, whichever call is being previewed. Its warning is shown on the
  body's node **whichever call is previewed**, saying which case it speaks of (changed with the review of F7: the rule
  that it is shown only when the preview is the reference case hid it in the common case, a function with defaults that
  is called, whose preview is the call). The call previewed doesn't warn of its own: compared with what the reference
  case selected, a call with other inputs would warn falsely. A function with no defaults and no call can't be worked out at
  all, so its `unset` shows nowhere until a call exists, and is then filled from it. Nor can one whose first call the
  graph's run doesn't reach (it sits in a branch not taken, or a loop that runs no passes), when it is the reference
  case: it has no inputs, and its defaults, some missing, are another case. *As changed with the second review of F7*
  (by reading: that case was worked out with the defaults and named as the call): it is said on the body's selectors,
  whichever call is previewed ("As Ease is first called, by flat, it can't be worked out: the graph doesn't reach that
  call …", `swarf.selection-unchecked`), they aren't checked against what they remember, and nothing is paid or
  remembered from it.

  *Settled in F7,* before F13 freezes the format: a body's selector is paid from the reference case (`Tree.ReferenceCall`),
  and floats only to a shown run that previews it. Looked at with another call, the reference case is worked out
  beside the preview, and what it says of remembering is said on the body's nodes in place of what the call would say
  ("Edges: With Ease's defaults, this selector now selects …", "As Ease is first called, by flat, this selector gives
  no selection, so what it selects isn't recorded …"; `Selectors.Relayed`), without marks, which would be of another
  shape than the one shown. *Remember this selection* there remembers the reference case's selection, and says so
  beside the button ("It remembers what it selects with Ease's defaults, whichever call is previewed."), as the tool
  `remember` says it in its reply. (F5 paid it from the first call, or the defaults where nothing called it, the reverse
  order, which warned falsely at another call.)
- A selector that selects nothing is an error in every pass and every call, as now.

**Touches.** `Fingerprint.cs`, `BuiltIn.Select`, `Commands` and `AssistantTools` (every place a selector is set),
marks for the old selection in `Shown`. **Conventions:** C14.

*As built (what a node's own rule took, `feat/points-and-curves-in-space`, 22 December 2026, still draft 40; conventions.md,
step 10 of docs/kerf-features.md):* a node of an operation whose rule takes something an edit may change (`point.along`,
`point.meeting`, `curve.of-edges`) has a `taken` beside its `arguments`, always written:

```json
"taken": {
  "expect": {
    "count": 1, "types": ["open"], "shape": { "centre": [0, 0, 0], "size": [40, 20, 10], "mean": [0, 0, 0] },
    "places": [[-20, 10, 5], [-10, 10, 5], [0, 10, 5], [10, 10, 5], [20, 10, 5]], "chosen": 0,
    "run": [-6], "corners": [[-20, 10, 5], [20, 10, 5]], "on": [[0, 0]] } }
```

It is an `expect` (or `"unset"`) and `cases` as a selector's are, with `places` and `chosen` where a selection has its
elements. The one type says of what: `open`, five places an even share along a run, from its start; `closed`, eight round a
loop; `meetings`, every place the curve meets the face (`count` of them, `chosen` the one taken, from 0; beyond 256 the
place of the one taken alone, `chosen` still its number of them all); or `made`, none, where nothing was chosen. `run` is the curve's edges in order from its start, each its number in
the shape it was picked on, from 1, negative where the curve goes against the edge's own way (a made curve's segments, counted;
empty for `made`); `corners` is where each of `run` begins, and for an open curve where the last ends; and `on`, for a run's start or for each meeting, which of `run` it is on, from 0, and what part of the way along
it. A node that takes one whole curve of several (`curve.opening`, `curve.on-faces`, `curve.where-faces-meet`, `curve.from-views`; 25 December
2026, draft 41) also has, after `on`, `among`: each there was, as `[x, y, z, x, y, z, length]`, the least and greatest corners of the box round it, then how
long it is; `among-chosen`, which of them it took, from 0; and `among-near`, the point it was the nearest to, where a point chose it. Beyond 256, those nearest the one taken.
Without the three, there was no such choice. A file whose node of such an operation has no `taken` is read as
remembering nothing, which is owed and said. Such an operation can't be written inside another argument as a `call`, which has
nowhere to remember.

## D7. No selection is chosen for the maker

**Today.** A new Fillet takes "the top edges of the node above" (`Commands.cs:131-145`, `Selectors.cs:25`). After a
through hole that is four lines and the hole's circle, and the bracket example's second fillet rounds the boss's rim
and the bore's mouth together (run). Shell opens "the top" and Draft tilts "the faces halfway up"
(`Parameter.DefaultSteps`, `Operation.cs:48`).

**The change.** A node made without picks gets a selector with its `of` (the node before, by D2's rule 1) and **no
rule**: `"steps": "unset", "expect": "unset"`. That is a different thing from a rule that selects nothing, which stays
an error. So the new node has its base at once and takes its place in the chain (D2's rule 3) like any other step.

- **What it gives until a rule is chosen:** for Fillet, Chamfer, Shell and Draft, whose base is the selector's `of`,
  the shape unchanged, with a warning on the node: "No edges chosen yet: nothing is rounded. Pick them, or choose a
  rule." Nothing below it breaks or changes shape, and the solid is there in the view to pick on. This is the rule
  C22 already has for a cut that removes nothing: right, and loud. Anywhere else a selector with no rule is the
  missing input it is today ("Needs faces").
- *With F10's one Extrude (D12), settled with the review of F7:* an Extrude or a Thicken added **after a sketch** takes
  the sketch, since no selection is involved; added **after a solid**, its faces are a selector of it with no rule,
  the top faces offered first. Where such a node carries a shape on (joined, cut or intersected with its target), no
  rule chosen gives that shape unchanged with `swarf.nothing-chosen` ("No faces chosen yet: nothing is extruded."), as
  a Fillet does; as a new solid it has nothing to carry on, and is the error that says what to choose.
- The view goes straight to picking for that parameter, and the operation's rules are offered with what each would
  select ("Outer top edges · 4", "All edges · 12").
- `Parameter.DefaultSteps` becomes `Parameter.Suggestions`; `Selectors.Top` as a default goes. A node made from picks
  takes the picks' rule, as now. An assistant that gives no selector gets the same node and the same warning from
  `check`. The examples are rewritten to say what they mean.

*As built in F7:* the rules offered are `Parameter.Suggestions` (a Draft's sides) and then, for edges, the outer edges
of the top faces, the top edges, the upright ones and all of them; for faces, the top, the bottom, the sides and all of
them, each with its count, and one that would select nothing here not offered. An Edges or a Faces node, and the
inspector's "A selector", start with no rule too. The bracket's second fillet is the boss's outer top edge. The view
going straight to picking for the parameter is not built: the rules are offered in the inspector. It is no change to
the file, so it is a row of its own in the work table, V1, and may land after the freeze.

*As built in V1* (21 November 2026, with the review of V1 the same day; C14 says it in full): a node added from the
palette with a selector that has no rule, or **Choose in the view** in the inspector (offered for any selector, with
a rule or without), puts the view in choosing for that selector: the shape it is of, only its kind lit under the
pointer, and a bar above the view in the operation's words ("Click the edges to round."). Each click adds an element
or takes it away; the rule `SelectorSearch.Suggest` proves for the picks is found and written into the selector by
the same command, and shown in words, with the other rules that select exactly the picks to choose from, and by number
only as the last resort, said to warn. Enter, Done or selecting another node keeps it; Esc puts the selector back as choosing found it.
Where this bullet left things open, V1 chose: with nothing picked, the bar offers the operation's rules with what each
would select ("Outer edges of the top faces · 4"), as the inspector does, and choosing one ends choosing; once
something is picked, the rules offered are those that select exactly **the picks**; the view shows the shape picked
on, not the node's result, until choosing ends, since the result's own edges are not the ones picked; the whole choice
is **one undo step** after the add's; and the assistants' `add` is unchanged.

*Decided with the review of V1* (21 November 2026, by the session directing the work): **what is kept is always the
rule the maker saw, and nothing they picked is lost without a word.**
- **The rule is found at the pick itself** (*settled*, 21 November 2026, by the session directing V1). A click, a
  Shift+click or a box that changes the picks runs the search there and then (`SelectorSearch.Suggest`, through
  `AppStore.Search`), and the same command returns the state with the picks and their rule both in: one command, one
  transition, the choice's one undo step (`Choose.Click`, `Choose.Box`; and `Choose.Added` for picks made before a node
  is added, the add's step and then the choice's). **Between two commands the graph always holds exactly what the bar
  shows**: there is nothing still to be found, nothing to wait for, and no state in which a choice is half made. So
  everything after a pick is as for any rule that is in: leaving in any way keeps the rule shown; an edit of the
  node's other inputs keeps choosing on (a step of its own); an edit elsewhere ends choosing, the rule kept, and undo
  takes the edit back, then the choice; undo and redo are the ordinary ones (a pick is an edit, and like any edit
  after an undo it lets the redo line go); a save, an export or a copy reads the state as it is. No command is run
  twice, held back, swapped or refused because of a choice. Changing a function's preview (the header's "Preview
  with") ends choosing too, the rule kept, as an edit elsewhere does: the shape picked on is the preview's, and another
  call shows another (the sixth review). Nothing else changes what a choice picks on while it stays on, but the evaluation's own
  answer for it (above, under what the search needs): the shape is worked out from the graph, the function edited and
  the call it is previewed with, and every command that changes
  the graph (the document's settings and tables among them) is an edit, which ends choosing unless it is of the
  choosing node's other inputs; editing another function, undo, redo, a reload, New and Open end it; the maker's own
  rows are the app's, never worked into the document's shapes.
  - **What the search needs:** the shape the picks are on (`Choose.Part`: the graph's evaluation, else `Choosing.On`,
    which choosing records as it begins and every way of picking records after: for a node just added, the shape its
    input had in the view before the add, `Choose.Added`; for a selector with a rule, the shape it selects of; the
    view's shape for a click or a box). A shape is carried only from results that were current for the state they
    come from: while the store is still working out a change without clearing its results (another call previewed),
    nothing is carried (`AppState.Stale`), and a click waits for the shape, the bar saying so. The shape carried is
    shown to pick on only until the evaluation has answered for the selector (`Shown.Chosen`, `Choose.Part`); from
    then its answer is shown and picked on, a shape or an error, never the shape carried. So a pick straight after
    adding, or while the graph is worked out again, finds its rule on what the view showed. Where the answer is
    another shape than the one picks were already made on (other edges, other numbers), choosing ends, the rule kept,
    as an edit elsewhere ends it, and the message says once that the shape changed under the choice and to choose
    again if the rule no longer fits (`Choose.Answer`, `Choose.Moved`); with nothing picked yet, choosing goes on with
    the shape answered. Where the view truly has nothing to show (choosing asked for while the shape is still worked
    out), the bar says the shape is still being worked out, so a click isn't silent. Were the shape ever unknown at a
    pick, that would be a fault in Swarf, and the picks are kept by number, saying so.
  - **Picks are kept by number in two cases.** Where the search answers and **no rule selects exactly the picks**
    (their numbers are the last resort, `SelectorSteps.Numbered`): the bar says "kept by number:" with the warning
    that no rule selects exactly these and that the node will warn. And where **the search fails** (a fault in
    Swarf): the bar says so, in the fault's own words (which say they are kept by number and that the node warns;
    never that no rule fits, which isn't known), and the message of that step says it once (`Told.Kept`, beside
    whatever else the step said, such as what the add before the choice said): later edits, reloads and other steps
    never inherit or repeat it, and a later pick in the same step whose rule is found takes it away
    (`Told.Inherited`). Either way they are kept as one ordinary step, the choice's own, with what they select owed
    and remembered as any selector's is (`swarf.picked-by-number`; `swarf.selection-changed` when a change above
    makes the numbers mean other elements).
  - **Known:** a pick takes as long as its search, on the thread the store runs on. Measured once by hand, in Release
    on the owner's Mac, as the whole command (the store's dispatch: the search, the rule written in, the edit check,
    the evaluation started), on the example solid with most edges (the bracket's, 44 edges), twelve picks each: one
    edge 6.5 to 9.9 ms (median 7.3), five edges 5.8 to 8.5 ms (median 6.7), a box of all 44 edges 7.5 to 21.2 ms
    (median 8.2); the search alone was 3 to 25 ms on the sketched link and the bracket. On a very large solid the pick
    will take longer, and the app waits with it: accepted, with no timeout, no background search and no progress state.
  - *History.* The search first ran in the background, so that a pick showed at once and its rule a moment later,
    which left a moment in which a choice was **pending**. Four settlements in one day tried to make that moment
    safe: a rule arriving late written into every later graph that held what it held, then into its own step and those
    up to the one shown (the *late rule*, twice); the choice *finishing* first, the store holding back every other
    command; and the rule *found on the spot* by the store before any other command, which ran the command once to see
    whether it was the choice's own and then again. Each review found faults that existed only because the
    search was in the background (a selection that stopped following an assistant's edit and a note said twice, as the
    command ran twice; a redo line lost; an unsaved mark with nothing to lose; a guide picture taken on a clock), and the
    search proved to take milliseconds, so it was moved into the pick itself and all of that taken out.
- **Esc** closes the list of what is under the pointer first, if it is open, and does nothing else. Otherwise it
  leaves the selector as choosing found it, always. Where the choice's step is the last and began with that
  selector, it is taken back as undo takes a step back, so **redo** brings back the rule last shown. Where an edit of the node's other inputs came between (the
  radius typed), the steps the choice made before and after it stay in the history and the selector is put back by an
  edit of its own: **undo** takes the cancel back, to the rule last shown, and redo makes it again.
- **A search that fails**, however it fails, is said in the bar as a fault in Swarf, with what went wrong; the picks are
  kept by number (which warns), said in that step's message, and the maker can still press Enter or cancel. No step
  where nothing changed: a pick taken away again takes the step away.
- **A click on the other kind** (the middle of a face, while edges are chosen: hovering finds only the kind wanted) is
  looked at again for any kind, and the bar says what to click ("Fillet1 takes edges: click an edge, not a face."); a
  Shift+drag box that catches only the other kind says so too ("the box caught 2 faces and no edges").
- **When:** when a step is added, and when the maker asks (Choose in the view), never when a node is merely selected
  (the arrow keys walk the graph without the view jumping; Enter renames, Esc is the node's). On a selector with a rule,
  the picks begin as what it selects now; Enter with them unchanged changes nothing. Not where nothing can be
  picked (a selector of a function's input or a loop's running result): the inspector says why.
- **An edit of the same node's other inputs** (the radius, typed beside the picks) leaves choosing on; an edit
  elsewhere ends it, keeping the rule shown.
- **Said in the bar:** the node's own failure with the picks so far, in its own words; and picks made before adding
  that don't fit, named with why, the rest kept.
- **Shift+click** in the view is a click with Shift (it adds to or takes from the picks); only a Shift+drag is a box. In
  choosing, a quick second click takes a pick away and is never half of a double-click.
- **Inside a loop or a function's body** what the rule selects is remembered for the pass or call picked on (D6 as changed
  on 3 December 2026), and the bar says which; the picks panel does the same.

**Why.** A loose rule applied quietly is the audit's second quiet failure. C22 already has the principle: an input
you can see, never a guess.

**Conventions:** C14.

## D8. Numbers keep their units

**Today.** Lengths are millimetres, angles degrees. `2,5`, `1 in` and `2 cm` are rejected; `25mm` and `3 * 2` are
accepted (`Expressions.cs:127`, `ArgumentText.cs:271`; run). In an expression a bare number beside a length takes
"its unit" when the expression is worked out: each sum and comparison carries a `bare` flag (`Expressions.cs:267`,
`:282`).

**The change.**

- **A number is stored with the unit it was typed in:** `{"number": 1, "unit": "in"}`. Its value is millimetres or
  degrees, as now. Units: `mm`, `cm`, `m`, `in`, `ft`; `deg` (typed `°` or `deg`). A plain number (a count, a ratio)
  has no unit. Shown as stored, in expressions too: `2 in + 3 mm`.
- **A document has a length unit,** `"settings": {"units": {"length": "mm"}}`, `mm` or `in`. It does two things only:
  it is the unit a bare number is **given when it is typed** into a length, and the unit results and dimension labels
  are shown in. It is read at the moment of typing and never again, so changing it changes no number already there.
  That is what "changing the unit never changes geometry" means.
- **A bare number is never stored, in expressions either.** The `bare` flag goes. When an expression is read, a bare
  number beside a length in a sum, a comparison, `min` or `max` is given the document's unit there and then, and is
  shown with it: typed `width + 0.5` in an inch document, it is stored and shown as `width + 0.5 in`. Whether the
  other side is a length is told from the graph as it stands: a literal's unit, a Number node's own value, a
  dimension's kind, a function input's declared unit, followed through names and paths. Where it can't be told (a
  call's result, an item no node stands behind), the bare number is refused: "0.5 of what? Write 0.5 mm, or 0.5 for
  a plain number." Beside a multiplication or a division a bare number is plain, as now.
- The tools' text follows the same rule (a bare length is in the document's unit), and every reply shows numbers
  with their units. The instructions tell an assistant to write the unit always.
- **A decimal comma** is read in the app's fields that hold one number, alone or with a unit (`2,5`, `2,5 mm`), and
  nowhere else: not inside an expression, where a comma separates and `min(2,5)` is two numbers, and never in the
  tools' text. A field that could be read both ways is refused, saying why. Numbers are always shown with a point.

**Touches.** `Graph.cs` (`Literal` gains the unit), `GraphFile.cs`, `Expressions.cs`, `BuiltIn.Expressions.cs` (the
`bare` parameter), `ArgumentText.cs`, the inspector's number editor, `NodeText`, the C# export (always millimetres,
the typed value in a comment where it differs). **Conventions:** C10.

## D9. A vector is three expressions

**Today.** `VectorValue` is three doubles (`Value.cs:97`), written to the file as a literal (`GraphFile.cs:223`). An
inline `value.vector` call with expressions already evaluates and round-trips; the limit is the inspector, whose three
boxes take plain numbers, ignore `2,5` without a message, and show a valid inline vector as a red "Unknown selector"
(`Inspector.cs:626`; run). A function input's default is read only if it is a literal (`GraphFile.cs:312`).

**The change.** A vector argument is always an inline `value.vector` (three number arguments, each any expression) or
a reference to something that gives a vector. The vector literal leaves the file. The inspector's three boxes are
expression boxes. **A function input's default is any argument that refers to nothing** (a literal, an expression, an
inline vector or plane), so a Vector input can still have one. A sketch's drawn positions and label offsets, which are
where the maker drew and never expressions, become two-number literals: `{"point": [40, 0]}`.

**Conventions:** C10, C8 (defaults).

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
- **A face's frame**, used wherever a face stands for a plane. The normal is the face's, out of the solid. The origin
  is the model's origin dropped onto the plane. Then:
  - a face nearer flat than upright (its normal within 45° of the model's Z, either way: |n · Z| ≥ cos 45°): X is the
    model's X dropped onto the plane, and Y is normal × X;
  - any other face: Y is the model's Z dropped onto the plane, and X is Y × normal.

  This gives XY, XZ and YZ on a box's top, front and right faces, keeps every side face upright, and doesn't move when
  the face is resized: only when its plane moves. There is no knife-edge at a level or an upright face, the two
  common cases: a top face tilted by a hair keeps its frame. The frame can only jump where a face crosses 45°.
- **A frame that turns warns.** A selector that stands for a plane records the frame in its `expect`, as
  `"frame": {"x": […], "normal": […]}`: both, since a face that flips over keeps its X and turns its normal (#167).
  If the normal has turned by more than 30°, or, after the old frame is carried onto the new normal by the smallest
  turn, X has, the node warns as any changed selection does.
  Since 24 December 2026 one of a straight edge, or of a cylinder's or a cone's face, records its line, `"line": […]`, a direction
  either way along it, compared where an axis is taken from it (D10 in conventions.md). A file without it opens as before.
- **Swarf's frame is the one Kerf is given, always.** Swarf builds a Kerf `Plane` from the origin, X and normal above
  and passes that: to place a sketch, to project references (D11), to mirror or split. It never calls
  `new Plane(face)` or `ConstrainedSketch.OnFace(face)`, which choose frames of their own. One function in Core,
  exported as a helper.

*As built (F9b, 21 November 2026; decided by the session directing the work, settled):* **an axis can be one of a
sketch's own,** the form D11 left room for:

- **`{"sketch": "y"}`, the sketch's vertical, and `{"sketch": "x"}`, its horizontal:** the Y or X of the plane of the
  sketch the node takes, through that plane's origin, pointing the plane's own way (`SketchFrame.Vertical`,
  `SketchFrame.Horizontal`, `Planes.OwnAxis`). The spelling is the sketch's origin's (`{"sketch": "origin"}`), one
  object for the three parts of a sketch's own frame, its key saying whose frame it is; lower case as `origin` is; and
  `x` and `y` because they are the sketch's own X and Y, which sketch mode draws in and the plane editor and the face's
  frame (above) name so. It is no reference to a node, so nothing that walks references meets it, and a copy, a paste
  or a duplicate carries it as it is: it means the copy's own sketch. It is worked out **when the node runs**, from the
  sketch the node is given as it is then, so an axis given so **follows the sketch** when its plane changes (XY to XZ,
  onto a face, a face that moves) and a Revolve on a plane at a slant turns about the line up that plane, which no
  standard axis is.
- **It is the Revolve's default.** A Revolve whose Axis isn't given turns about its sketch's vertical
  (`Parameter.DefaultFrame`), and a new Revolve's file holds it written in; Z, the default before, turned a new
  sketch on XY only within its plane. A fixed axis (X, Y, Z, `axis.through`, an edge, a round face, an axis node) is
  written as before and stays where it is.
- **Where it goes:** only in an axis of an operation that takes a sketch as well (`Parameter.SketchAxesOf`, naming
  that sketch's parameter; the registry checks that it names a sketch of the same operation). The one there is is
  **Revolve's Axis**. Rotate takes a solid or a sketch as its Shape, and Pattern round a circle a solid, so neither
  takes a sketch as such; `axis.through`, a selector step's axis and a function's input take none. Anywhere else the
  form is refused by the check as a file is read ("it names the sketch's vertical, which only an axis of an operation
  that takes a sketch (a Revolve's Axis) can"), by the evaluator for a graph made some other way (`swarf.sketch-axis`),
  by the C# export and by the tools, never resolved to another axis. Inside a sketch only the origin is named.
- **A sketch's plane travels with it wherever that is exact** (*settled*, the session directing the work, on the
  review of F9b, 21 November 2026; `SketchValue.Frame`). A Sketch's and a Text's result is on its plane. **Kept,
  unchanged:** by Regions (of one sketch, or a list of sketches all on one plane), Offset, Round corners, and a Join,
  Cut or Intersect of sketches that all lie on one plane, which keeps the target's. "One plane" is judged by
  `Planes.OnePlane`: the normals along one line to a part in a billion, and each origin on the other's plane to a
  millionth of a millimetre. **Carried:** by Move (the plane moved with it), Rotate (turned with it) and Place (put on
  the new plane). Each is carried by one rule, `Planes.Carried`: the frame's origin and the tips of its X and Y are
  mapped as the sketch's points are, so the frame stays on the geometry. Its X and Y are where the sketch's own X and
  Y now point, so its vertical is still the way that was up in it. (Place first wrote `Location(plane) * frame`;
  Kerf's `Location * Plane` composes in the other order and is right only from XY, so a sketch on XZ placed on YZ
  turned about its horizontal, called its vertical, in silence. The review found it.) A function's result, a loop's
  pass, and a list's or a group's node pass the sketch on as any value is passed, with its plane. Mirror and the
  patterns take solids, so carry no sketch. **None:** only sketches on different planes combined, which lie on no one
  plane, and regions of curves that are no sketch. An axis of its own is then the node's error,
  `swarf.no-sketch-plane`, in words true for the case: "… has no plane of its own to take it from: it is made of
  sketches on different planes, so it lies on no one plane.", or "… of curves or sketches whose own planes aren't
  kept, so which way is up in it isn't known." Its advice works. Where the faces lie in one plane after all, it names
  the fixed axes in that plane that the sketch lies to one side of, worked out from where they lie, as
  `swarf.axis-crosses` works them out. Where they don't, it says that a revolution turns a sketch on one plane: combine
  only sketches drawn on the same plane, or revolve each on its own.
- **In the inspector** the Axis list offers **The sketch's vertical** and **The sketch's horizontal** first (the words
  of the constraints Vertical and Horizontal, which are along the sketch's own Y and X), and the words under it say
  which line it is now: "the sketch's vertical: Y through (0, 0, 10) mm". The view draws no axis for any axis input, so
  nothing there changed. **In the tools' text** they are `sketch vertical` and `sketch horizontal` (the inspector's
  "the sketch's vertical" is read too), printed so they read back, with the line it is now beside them in `describe`;
  `sketch vertical through (…)` is refused, as moving it through a point would fix it. **The C# export** works it out
  where the code runs, `SketchAxis(plane, vertical: true)`, from the plane the sketch was put on, so the code turns
  about the same line as the app at any values of the graph's parameters. It carries the plane as the graph does,
  through Place, Move, Rotate, Offset, Round corners, Regions, and a Join, Cut or Intersect of two sketches (C9). It
  also follows a group's or a list's own nodes. Where it can't follow the plane, through a function's input or result,
  a loop's pass or a branch, it refuses, saying so (*proposed*).
- **Messages name it in the inspector's words:** "The sketch crosses the Axis, the sketch's vertical: …", and what to
  choose instead offers the sketch's own axes first ("choose another Axis in the inspector: the sketch's horizontal,
  which lies in the sketch's plane with the sketch to one side."). An axis square to the plane (`swarf.no-volume`) can
  only be a fixed one now. **`swarf.axis-slant` is gone,** with what fed it: the add rule (`Parameter.StartsInSketchPlane`,
  `Commands.InSketchPlane`, `Planes.OwnVertical`), whose axis, worked out once, stayed behind when the sketch moved.
  *Proposed* (the session directing the work, on the review of F9b, 21 November 2026): **a fixed axis that doesn't lie
  in the sketch's plane warns,** `swarf.axis-off-plane` ("The Axis, Y, doesn't lie in the sketch's plane, so the sketch
  is swept round a line outside it."; "If that isn't meant, choose the sketch's vertical or the sketch's horizontal in
  the inspector, …"). That covers an axis at a slant to the plane, and one parallel to it but off it. Y picked for "up"
  on a face tilted 30° gave a skewed solid in silence. The sketch's own axes, and a fixed axis in the plane, say
  nothing. An axis square to the plane is still the `swarf.no-volume` error.
- **Breaking:** a Revolve with no axis meant Z and means the sketch's vertical; the file is draft 14. Of the kept files
  only `operations/op.revolve` changed in what it holds (a 40 × 20 rectangle on XY from the origin: `{"sketch": "y"}`
  where it held `{"axis": "Y"}`, the add rule's, and the same ring, 100,530.96 mm³). No example, tutorial or guide model has a Revolve. The
  reference's picture of one is now a rectangle drawn on XZ beside its own vertical, turned about its default axis,
  with a caption that says so. It was a centred rectangle, moved and placed with Z written in. With the plane carried,
  that rectangle would straddle its own vertical, and say so (`swarf.axis-crosses`, offering Z). The solid is the one
  it was.

*As built (feature/patterns-and-mirrors-about-anything, 22 November 2026, proposed; conventions.md, C22's notes; draft
24):* **every form a plane or an axis takes, one way each in the file, for every operation.** Nothing was unified away:
Mirror already took any plane and Pattern round a circle any axis, through the one `Plane` and `Axis` kinds and the one
inspector editor. The forms they lacked:

| Says | In the file |
|---|---|
| A standard plane, axis | `{"plane": "XY"}`, `{"axis": "Z"}` (as before) |
| A picked flat face as a plane; a straight edge (a sketch's line too), a round face as an axis | a selector of one, with its `expect` (as before) |
| **A flat face as an axis: its normal, through its centre** (pointed up, else +X, else +Y) | a selector of one flat face where an axis goes (new meaning; it was refused) |
| A plane moved along its normal; a face's plane at its centre; an axis through a point | `plane.offset`, `plane.of-face`, `axis.through` (as before) |
| **The plane midway between two parallel flat faces**, facing as the first does | `{"call": "plane.between", "arguments": {"faces": <a selector of two faces>}}`, or a node |
| **A sketch's own plane**, as it travels with the sketch | `plane.of-sketch` with `sketch` |
| **A line through a point along a direction** | `axis.along` with `point` and `direction`, two vectors |
| **A named sketch's vertical or horizontal**, for any operation | `axis.of-sketch` with `sketch` and `part` (`vertical`, `horizontal`) |
| Revolve's own sketch's vertical or horizontal | `{"sketch": "y"}`, `{"sketch": "x"}` (as before, only in an operation that takes a sketch) |

**A direction is an axis**, only its way counting: Pattern in a line's **Direction** (`direction`, `{"axis": "X"}` by
default) with a signed **Spacing** (`spacing`) and **Spacing is** (`spacing-is`: `between`, the default, or `whole`,
first to last, a sketch pattern's words) replace its `step` vector, which a file of an earlier draft held and this
draft refuses, naming them. **Pattern along a path** is new (`op.pattern-path`: `shape`, `path`, `spacing-is` of
`whole`, `between` or `fit`, `count`, `spacing`, `turn`, `reverse` (Run the other way: tucked, `false` by default, so
a new node and the simple case hold no question), `result`, `target`); its rules are conventions.md's, C22's notes: a
closed path starts at its point nearest the solid, an open one at an end. Of the kept files only `operations/op.pattern-line` changed in what it holds (`direction` and `spacing` for
`step`, the same bar of three boxes); every kept result is the same; new kept forms and problems hold each new form and
refusal.

*As built (the owner's ruling on overlapping copies, `graph/pattern-copies-that-overlap`, draft 33, 24 November 2026):*
every pattern, in a line, round a circle and along a path, takes **`overlap`** (Meant to overlap: a boolean, `false` by
default and tucked, so a new node holds no question and the file holds it only where it is `true`), which quiets
`swarf.copies-overlap`, now said of a row's and a ring's copies too (conventions.md, C22's notes, "the owner's ruling").
A file without it means `false`, as every pattern before draft 33 does; of the kept files only
`operations/op.pattern-circle`'s result changed, its star of six now warning.

**Touches.** `Value.cs`, `Operation.cs`, new `BuiltIn.Planes.cs`, Rotate, Mirror, Split, Draft, Place, Pattern round a
circle, `GraphFile.cs`, `CSharpExport.cs`, a plane and an axis editor in the inspector, `ArgumentText` (`XY`,
`XY + 5 mm`, `Z`, `faces(…)`). **Conventions:** C10, C20 (planes).

## D11. What a Sketch takes

**Today.** The Sketch node has no parameters (`BuiltIn.Sketch.cs:47`). It is drawn in world XY and moved afterwards
by Place on a plane or Place on a face, whose origin is the face's centre and whose turn the maker can't set
(`BuiltIn.Sketch.cs:338`). A new sketch arrives as a 40 × 20 rectangle to delete (`Commands.cs:74`). The solve goes
from nodes to the text form to Kerf (`Evaluator.cs:313`, `SketchNodes.cs:790`).

**The change.**

- **`plane`** (a Plane, default XY): a standard plane, a plane value, or one flat face by a selector, with D10's
  frame. The sketch's result is placed on it. Its named values (`base.width`, `base.bottom.length`) stay in the
  sketch's own coordinates. Following a sketch back to its solid, for an Extrude's target or a Hole's, goes through
  this face, as it goes through Place on a face today. A Sketch has no lead and no base: it's a source.
- **References.** A new node in a sketch, `geometry.reference` (Reference): `of` is a selector of exactly one model
  edge, projected onto the plane as fixed reference geometry by Kerf.Sketching (0.9.0 projects a solid's edges and
  points onto a plane Swarf gives it; what it can't project is refused, saying so). Its result is a line's or an
  arc's, so constraints and dimensions use it as they use any geometry (`ref1.end`). It has `expect` like any
  selector, so a model change that moves it elsewhere warns. Ellipses and splines, which Kerf.Sketching 0.9.0 also
  has, are further `geometry.…` operations and can be added without breaking a file.
- **`origin`**: a fixed point every sketch has, with no node, reserved as a name inside sketches. The starters hold
  themselves to it, in place of a construction point fixed at (0, 0).
- **An empty sketch is a value**: no nodes, "an empty sketch", no error and no warning. What needs faces says it has
  none, as now. A new Sketch starts empty and goes into sketch mode; with a flat face picked, that face is its plane.
- Its id becomes `sketch.drawn` (D14).
- **The solve is built from the nodes,** not through the text. The text form stays what the tools read and write.
  This isn't a format change; it comes first so that references and the origin are added once.

Drawing with the model in view, snapping, and editing dimensions in place are the roadmap's next phase; they need
nothing more of the format than this.

*As built (F11, 20 November 2026), where the code says more than this, or other:*

- **The plane** is the parameter `plane`, a Plane with XY as its default, written as any plane argument is (`{"plane":
  "XY"}`, an inline `plane.offset`, a selector of faces, a reference to a plane node). The sketch is solved in its own
  XY and its result put on the plane after (`BuiltIn.OnPlane`, and the export the same way), left exactly as it is on
  XY, so a sketch on XY is bit for bit what it was. A plane that isn't one flat face is the sketch's error, naming what
  it was given, and its nodes don't run. The plane's warnings are the sketch's. Sketch mode draws on it and looks
  square at it.
- **"Its named values stay in the sketch's own coordinates" was changed by the owner** (the review of F11, before the
  format is frozen): **a point-valued named value of a sketch, read from outside it, is where that point is in the
  model**, the plane applied (`sk.c.center` of a sketch on a side face is on that face, not at z = 0 looking like a
  model point); sizes (lengths, radii, angles) are unchanged; inside the sketch, its geometry's results, constraints
  and dimensions stay in its own coordinates. On XY nothing changes. The C# export doesn't write a path into a sketch,
  and refuses one, saying so.
- **The origin has a form of its own in the file:** `{"sketch": "origin"}` (`SketchFrame`), read strictly. F11's first
  round wrote it as a reference to the sketch itself from inside it, the reference a block's owner gets from inside it; but
  for an if, a switch or a loop that reference means "what the block works on", and every walk of the graph counted
  it as a use, so a starter sketch nothing used was used by itself (the review of F11). It is no reference to a node
  now, so nothing that walks references counts it, D2 rule 3 leaves it alone, and a copy or a paste carries it as it
  is. That form is refused, saying what it is now. **The form allows the sketch's own X and Y axes,** `{"sketch": "x"}`
  and `{"sketch": "y"}`: *built by F9b* (D10's as built), as an axis of an operation that takes a sketch, and refused
  inside a sketch, where nothing takes an axis. *Changed* (draft 37, 4 December 2026; pick by keys, piece D, the
  directing session's ruling): **a sketch's own constraints and dimensions may name its axes** wherever a line can be
  named, as they name its origin, the text form writing them `x-axis` and `y-axis` (`angle x-axis line1 = 30°`, how a
  line's typed angle is held), and the words "the sketch's X axis" and "Y axis". The solve is given each as Kerf's
  reference geometry, a fixed line from the origin along X or Y, only where something names it, as a model edge is
  given, so Kerf is unchanged; it is never drawn, snapped to, selected or grabbed as a line of the drawing
  (`SketchGeometry.Drawn`). Nothing in a sketch may be called `x-axis` or `y-axis`. Additive in meaning: a draft 36 file
  would mean the same read as draft 37, so nothing needs migrating, but as D16 says it is read only by a build of its own
  draft, and a draft 37 build refuses it. In the
  text form and the tools it is the name `origin`, which nothing in a sketch may be called (the text form, a rename
  in the graph or the tools, and the reader refuse it). The solve is given it as Kerf's reference geometry, a fixed
  point, only where something holds to it. The starters, a click on the origin in sketch mode and a point let go on
  it hold to it with `coincident`, one form for one idea; Rectangle, Slot and Rounded rectangle by a construction
  point `centre`, so their named value `centre` is still there.
- **Empty** means no geometry, constraint or dimension: a sketch of Numbers alone is empty too; one of construction
  alone stays the error it was ("no lines, circles or arcs that aren't construction").
- **Names in a sketch** (*proposed*, fix/sketch-loud-fixes, 21 November 2026; C20): two of a sketch's nodes that go by
  exactly one name in its drawing (a point, line, circle or arc by its name, or `circle_…` where it has none; anything
  else by its own name) are the sketch's error, `swarf.drawing`, at the later one, where they were solved as the later
  of the two. The form is unchanged, and the graph outside sketches still accepts an exact duplicate, so this is a
  tightening for sketches only: such a file opens with that sketch in error. Names that differ only by case are
  accepted, as the graph accepts them, and solve as before; Swarf never makes such a pair.
- **"Its id becomes `sketch.drawn`"** was done by F2. **"The solve is built from the nodes"** was S1's.
- **References to model edges are not built** (F11 stopped short of them, reported; *built by F11b, below*): the second bullet above is still
  to do, as a piece of work of its own (F11b in the table) that adds a node kind and changes nothing stored now.
  Nothing F11 did needs to change for them. Until it exists, a sketch on a face is placed from the model's origin
  dropped onto the face, so "a hole 10 mm from the corner" does not stay at the corner when the part grows;
  `plane.of-face` with its origin at the face's centre is the remedy meanwhile.
- **Sketch mode** looks square at the sketch's plane, and keeps the plane it last knew while an edit is worked out (it
  never guesses XY; while the plane isn't known at all, clicks are held back and the bar says why). It shows the
  sketch's own origin on its plane, and leaving it gives the maker back the view they had. A starter chosen while a
  sketch is open is drawn into it; one chosen with one flat face picked makes its sketch on that face; **Sketch on
  it** is offered for one flat face only. The model behind it, ghosted or sliced at the plane, is the roadmap's
  "Drawing in context", as this section says, and isn't done. *(F11b shows it, ghosted: below.)*

*As built (F11b, 21 November 2026), the references F11 left, with the directing session's decisions after its review:*

- **The name is model edge** (*decided*, D14): the node is `geometry.model-edge`, shown "Model edge", `model-edge edge1`
  in the drawing, new ones named `edge1`, `edge2`, its codes `swarf.model-edge-…`, and the tool Model edge (N). This
  section's second bullet called it a reference, but "reference" already means one node's use of another by id, in the
  code, the file and the messages, and one word means one thing. It lives in a sketch's one block, with `of`, required:
  a selector of edges written as any selector is (D4 to D6), which must select **exactly one edge** of a shape before
  the sketch; "no edge chosen yet" is that selector with no rule, the one spelling (no `of`, or a bare node, is refused,
  saying what is wanted). Its result is a line's, a circle's or an arc's named values, in the sketch's own coordinates.
- **One model edge is one edge**, as this section says (kept, *decided*): every model edge has one name to hold to
  (`edge1.start`), and nothing derived from a selection is stored but where the edge was when the sketch was last drawn,
  which is the drawing's, not the selector's: half of the sketch's snapshot (below), derived data with one writer, never
  out of step with the drawing beside it. A whole outline, an axis, a vertex or the model's
  origin would each be a new kind added later, changing nothing stored now; clicking a face makes one node for each
  edge round its outside.
- **The snapshot** (*decided* by the directing session after the second review of F11b, replacing the first remedy):
  **the sketch's stored positions and the places of its model edges are one record, the sketch as it was last drawn,
  solved against the model as it then was**, and are never written apart. A model edge's place is stored on its own node
  (a line's `start` and `end`; a circle's `center` and `radius`; an arc's `center`, `start` and `end`; optional, never in
  the text form), beside the drawn geometry's positions on theirs, as before: the form is unchanged, and per node keeps
  each model edge's place with the node it belongs to. **What makes it one record is the writer**: one function writes
  both (`SketchNodes.WithPositions`, from one solve), and **every edit that writes a stored position goes through one
  function that first brings the whole snapshot up to date** (`SketchCommands.Redrawn`: every model edge's place where
  the model now puts it and every geometry's position where the sketch solves to against it, then the edit's own
  change): sketch mode's edits, drags, editing tools, starters and Model edge; the assistants' `sketch_add`,
  `sketch_dimension`, `sketch_remove`, a drawing given whole and `set` on a sketch's geometry, and their MCP and
  command-line forms; and the inspector. Under every edit, `Commands.Edit` lays any other edit that wrote a sketch's
  positions (a node duplicated, pasted, moved or added from the palette) over the snapshot brought up to date (C20). A
  sketch with no model edge has no snapshot to keep in step, and its edits are as they were. Opening a file writes
  nothing. Two changes to it (*decided* by the directing session, 21 November 2026):
  - **A maker is never stuck.** Where the sketch doesn't solve against the model as it now is, edits in sketch mode,
    the inspector and the tools are not refused: the snapshot becomes what the maker is shown at that moment, the drawing
    as stored with the model edges where they now are, which is the moment they are editing, and the sketch's own error
    stays until it solves.
  - **An edit isn't refused because the sketch itself was just edited.** A model edge's place depends on its selector,
    the shape that is of and everything that shape depends on, and the sketch's plane, not on the sketch's own nodes: it
    counts as known, from the last evaluation that finished (`AppState.Settled`), while none of those has changed. So
    drawing a second circle at once after the first goes through while the model is worked out again.

  **What is still refused**, each saying why where the maker or the assistant sees it (a sketch-mode edit in the bar;
  any other, the app's message; a tool's, its reply, nothing changed): an edit that writes a position while the model
  above the sketch is still being worked out after a change there ("the model above the sketch is still being worked
  out…, so where the sketch's model edges now are isn't known yet… Try again in a moment"; the assistants wait for the
  model first, so meet it only if the maker changes it during their call); a model edge's stored place typed in the
  inspector or by `set` ("… is where the edge was when the sketch was last drawn, which Swarf stores with the drawing…:
  it isn't typed"); a model edge added where there is no shape above the sketch for it to be an edge of; and an edit to
  a sketch no longer in the graph. A command that refuses says so through `AppState.Refusal`, which the store says and
  drops, and which an assistant's tool replies with; an add that didn't happen never goes on to act on another node.
- **A line's ends are named by its direction** (*decided* by the directing session, 21 November 2026, replacing "the
  end nearer where its start was", which the third review showed failing once an edge moves further than its own
  length, and tying exactly on any slide longer than the edge): where a model edge's place is stored, its `start` is the
  end that keeps the line's direction within a quarter turn of its stored direction, so a slide of any length swaps
  nothing, and a turn of a hair swaps nothing; the geometry's rule (the end with the smaller x in the sketch's own
  coordinates, or, where the two differ in x by no more than the tolerance, the smaller y) decides only when nothing is
  stored yet, the moment it is made. Never the way Kerf's edge runs, which an unrelated change upstream (a fillet, a
  chamfer, a rebate, a step joined) can turn round. An edge can't tell a turn of 30° from one of 150° the other way, so
  where its direction has turned by more than 45° it warns once, plainly, that it has turned a long way since it was
  drawn and that its ends may have changed places, and, as its sides are named by that direction too, that anything held
  to or measured from it may now be at its other end or on its other side (`swarf.model-edge-turned-far`; said so after
  the fifth review, which turned the plate 120° about its centre with a hole held 10 mm from the left and front edges,
  no end held, and found it 28 mm off, outside the plate, where the warning had spoken only of what was held to an end),
  until the sketch is next edited;
  turned exactly a quarter (the cosine within 10⁻⁹ of nothing), its ends can't be told, the rule decides, and it warns
  so (`swarf.model-edge-ends-unclear`). Both travel with the sketch; the exported code throws. Arcs keep Kerf's
  counter-clockwise run about the plane's normal, which is already the geometry's; a circle has no ends. **The limit**
  (recorded after the review of following, 21 November 2026): turned by more than 135° (between 135° and 225° as named),
  the direction names the ends the other way round, and the turned-far warning, which fires only between 45° and 135°,
  says nothing; at a half turn everything stays exactly as drawn. A direction alone can never tell, and a second
  witness was looked for: Kerf 0.9.0's edge has a way round of its own (its projection runs a line as the edge runs in
  its face, `IsForward`), which stays put under growth and moves, but it is the way round the face's loop, fixed by the
  geometry as it now is, not carried with the part (a bar turned 30° and turned 210° give the same; the selector picks
  the edge now leftmost, which after a long turn is another edge of the bar), and ordinary changes remake it the other
  way round (6 of the 18 edges tried, under a fillet, a chamfer, a rebate, a step joined and a hole cut). So there is
  none, and none was invented: only the selector speaks, where it now selects an edge that has moved
  (`swarf.selection-changed`, which at a half turn of a symmetrical bar it doesn't). Asked of Kerf: an edge's identity
  carried through an operation (which edge of the input it was made from, and its ends), so that a long turn can be
  told from a short one.
- **The sketch follows its model edges step by step, as it follows a drag** (*decided* by the directing session, 21
  November 2026, replacing "one start, one solve, an honest check": the start corrected kind by kind, `SketchSides.Start`,
  and the check of signed relations against the snapshot, `SketchSides.Flips`, both gone, as the third review showed by
  running that correcting kind by kind leaves every kind not yet thought of either silently wrong or needlessly failing).
  Kerf chooses between a sketch's several answers by where its solve starts, and the solve starts from the stored
  drawing, which a model edge can have moved far from. So where any model edge with a place stored is now somewhere else
  (by more than 10⁻³ mm, as places are stored to the thousandth), the sketch isn't solved in one jump
  (`SketchFollow.Follow`). Each model edge goes from its place in the snapshot to its place now along a straight, steady
  path (a line: its middle in a straight line, its direction turning the short way, its length evenly; a circle: its
  centre in a straight line, its radius evenly; an arc: its centre and radius so, each end turning the short way about
  it), and the sketch is solved at each step; the answer at the last step, where every model edge is exactly where the
  model puts it, is the sketch. One mechanism for every kind of relation, present and future: nothing is corrected kind
  by kind. Where nothing has moved, or nothing is stored, there is one solve, exactly as a sketch with no model edge
  has, with the values as they now are (nothing stored is a snapshot owed, and said until it is filled: below).

  **The values follow with the edges: one change, one path** (*decided* by the directing session after the fifth review
  of following, 21 November 2026, replacing a first solve with the model edges where the snapshot has them and the
  values as they now are, which gave ordinary changes no answer: a rib 10 mm in from the left and right edges with
  `length rib = L − 20`, redundant but agreeing, the plate made 100 long, "had no answer as soon as left and right began
  to move", where one solve gives (−40, 0) to (40, 0); a point `on front` within its ends at `L − 10` from front.start
  likewise, where (40, −20) is right). A parameter that moves the edges usually changes values in the sketch too, so they
  travel together. **At the start every driving dimension has the value the stored drawing gives it**, measured as Kerf
  measures a driven one (`SketchSolution.Measure`, after one solve of the drawing as stored with its model edges where
  they were and every dimension driven, which meets the geometry's own constraints, as places are stored to the
  thousandth): a distance (between two points, from a point or a line's start to a line), a horizontal or vertical
  distance, a length, a radius or a diameter as a length, never negative; an angle signed, as Kerf signs it, in
  (−180°, 180°]; an arc's angle in [0°, 360°). The drawing was solved with those values, so the start is an answer
  already and no first solve can fail. **Each value then goes evenly to its value now as the model edges go to theirs**,
  step by step with them, an angle the short way round (its value now taken less whole turns, which Kerf counts as the
  same), exactly its value now at the last step. Every kind is measured; an arc's angle measured as nothing or a whole
  turn, which can't be given (only an arc gone to nothing), keeps its value now throughout, and so does every value of a
  drawing that doesn't solve as stored (none that sketch mode writes). A value the maker changed is no side gone across:
  Kerf holds a driving angle's sense to its value (never its opposite), so the side check leaves driving angles out, and
  the line at 30° to the front, typed −30° as the plate is made 100 × 80, goes evenly through 0° as the edges go out,
  and ends from (−40, −30) to (−31.340, −35), where one solve of the sketch at −30° on that plate puts it, with nothing
  said. Redundant dimensions that agree at both ends agree all the way where each depends evenly on the move (the rib's
  `L − 20` does); one that doesn't, through a turn, can disagree on the way, and following then has no answer, its
  error, loud.

  **The step: predict, then solve** (*decided* by the directing session after the review of following, and *changed*
  after the fifth review, 21 November 2026). Each step's solve starts from a **prediction**, so what follows an edge is
  already beside it where the solve starts and a step can be long; and **the step rule doesn't depend on the answers
  being any length apart**. It replaces steps sized by the sketch's smallest length (its smallest driving distance,
  length or radius, or drawn or model line's length or radius, no less than 0.1 mm), whose first step, with nothing to
  predict from and started where things were, could move the edges up to a quarter of that: anything whose two answers
  lay closer together than that step could land on the other, with nothing said (the fifth review's hole of radius 10,
  20 mm from left.start and 19.99 from left, stored 0.632 mm above the corner, the plate moved 5 mm along y: (−10.01,
  −15.632), the mirror below the corner, where (−10.01, −14.368) is right; a hole 10 mm from the corner and 9.99 from the
  edge slid 5 or 300, 0.894 mm off; 5.001 from the corner and 5 from the edge, 0.2 mm off under turns of 30°, −30°, 60°
  and 89° about four centres and a slide of (1000, 3000)).
  - **The first step is tiny, in millimetres, however long the way**: no model edge moves in it, and no value changes,
    by more than 10⁻⁴ mm (an angle, 10⁻⁴°). It starts from the drawing, which is an answer, so it can land on another
    answer only where one lies within about that. (*Corrected* after the check of the fifth round, 21 November 2026: the
    smallest step was 2⁻²⁴ of the way whatever its length, so on a way longer than 10⁻⁴ × 2²⁴ mm = 1.68 m the first step
    moved more than that, and once 2⁻²⁴ of the way passed 0.005 mm, about 84 m, every move failed at once, "jumped",
    in words that blamed the sketch: the two-edge hole on a plate made 170,000 long, moved 84 m to 1 km, a 500 m plate
    turned 30°, the 60 mm plate turned about (500,000, 0).) **The smallest step follows the length of the way**: 2⁻²⁴ of
    it, or less, halved until it moves nothing by more than 10⁻⁴ mm, down to 2⁻⁴⁴ (256 times what a double can tell
    apart near the end of the way). **The limits left**: on a way longer than 10⁻⁴ × 2⁴⁴ mm, 1,759 km, the first step
    moves more than 10⁻⁴ mm; past 0.005 × 2⁴⁴ mm, 87,960 km, it moves more than its answer may lie from its prediction,
    and following fails at once, its error; a move under 10⁻³ mm counts as no move (the stored places' own precision),
    so the drawing is solved once there, as an unmoved sketch is.
  - **Each step after it is predicted from the last five answers** (from as many as there are before that): each point
    of the drawing, and each radius, carried on along the curve through where it was at those steps (Lagrange's, in the
    step's place along the way, + − × ÷ alone), which carries a turn on nearly as well as a straight move, and a straight
    move exactly. Measured, the 0.2 mm hole turned 89° about (500, 300): 146 solves predicted from two answers, 80 from
    three, 52 from four, 49 from five; the two-edge hole on a 500 m plate turned 30°: more than 512 from three, 154 from
    four, 92 from five, which is why five (the round before used three); a straight move the same from any.
  - **A step is trusted by how well it was predicted, measured against the step itself**: it is taken where its answer
    lies within 0.005 mm of its prediction (small in itself) and within a sixteenth of how far the step moved things (the
    drawing from where it was, or the model edges, whichever moved further); the next step may be twice as long where it
    lies within an eighth of both (within 10⁻⁹ mm is the solve's own rounding, and counts as exact). **Loose geometry is
    left out of the judgement** (*decided* by the directing session after the check of the sixth round, 21 November 2026,
    replacing an allowance read out of Kerf's words, "… only within about 0.001265 mm", and multiplied by the
    prediction's weights, whose sizes sum to thousands at doubling steps, so that a thousandth of looseness anywhere
    switched the trust test off for the whole sketch: the 0.2 mm hole beside a loosely placed slot, the plate turned 89°,
    landed silently on its other answer). The geometry Kerf's `sketching.ambiguous` issues name, by their code and ids
    (each entity named, and each entity a named constraint is of; never the words), is left out: its distance from its
    prediction isn't measured, nor its signs watched (a loosely placed semicircle's bulge flickers either side of
    nothing). What Kerf can only place loosely can't be held to a prediction, and Kerf's own warning already tells the
    maker it is loose; everything else is judged exactly as strictly as in a sketch with nothing loose (the hole beside
    the slot turned 30°, 60° and 89° about the plate's centre, slid 5 and 300, lands on its drawn answer, 24 to 45
    solves). Where the issues name nothing of the maker's, nothing is left out: judged strictly. Where they name all of
    it, nothing is left to judge: the step is taken, and following says so when it ends, a warning,
    `swarf.sketch-follow-unchecked`: "e2, bottom, e1 and top couldn't be held to where following predicted them, as Kerf
    can place the whole sketch only loosely (its own warning says so): which of its answers it came to as the sketch
    followed its model edges wasn't checked; look at where it landed". Whatever was left out is named, every time any is
    (*corrected* after the check of the seventh round, where it was said only when all was): beside a well-placed hole,
    "… couldn't be held to where following predicted them, as Kerf can place them only loosely (its own warning says
    so): which of their answers they came to … wasn't checked, though the rest of the sketch was; look at where they
    landed" (the reviewer's slot, semicircular ends whose starts
    are held vertical over their centres, top and bottom horizontal, no tangents, centres 10 mm in from the left and
    right edges and level with the origin: edges moved 0.01 mm, 9 solves, where it took 513 and then had no answer; the
    plate made 30 long, 20; made 20 long, the centres meet at the origin, the top and bottom nothing long and the ends
    one circle of radius 4, which is what its dimensions say, 20 solves, the same warning). Else, or where the
    solve fails, or part of the drawing turns over (Kerf reports `sketching.flipped` against the prediction, or one of the
    signs Kerf keeps for a flip has changed from the step before: an arc's bulge, a corner's turn, a line's run under
    Horizontal or Vertical, Parallel's, Collinear's, Perpendicular's, an end-point tangency's, Symmetric's side; checked
    against the step before so that a prediction that had itself gone over can't hide a turn), the step is halved and
    taken again, down to the smallest step, where continuity decides (below).
  - **What is free is neither judged nor predicted** (*decided* by the directing session after the soak of the shipped
    models, 21 November 2026: "what is left out of the judgement is not predicted either"). The soak found the guide's
    `model-edges-boss` picture, drawn, its block moved `by.x` 12 → 24, with its free "slot" line flung to y = −1027.8 mm
    (×0.5, to y = −53), where one solve leaves it at y = 12, and nothing new said, as the sketch already warned
    `swarf.sketch-free`. A coordinate no constraint holds is left by the solve wherever it is started, so a prediction of
    it only carried on the drift of the steps before, and through five answers, whose weights sum to thousands at
    doubling steps, a hair of drift became a metre. So **each coordinate Kerf reports free** (`SketchSolution.FreeEntities`,
    each entity by its id with its free coordinates named by point and axis, `slot.start.y`, `p.x`, `rim.center.x`,
    `rim.radius`; read by those ids, never by any words) at the last answer **starts the next step where that answer left
    it**, and is left out of the step's judgement; everything else is predicted and judged as before. The slot line
    stays at y = 12, its start 25 mm left of the edge; a free point and a free circle beside a held
    hole stay exactly where they were drawn through a slide of 300 and a turn of 60°. **Loose geometry is not the same**,
    and is still predicted (*differs from the decision as given*, found by running it): what `sketching.ambiguous` names
    is held, only loosely, and the solve must carry it along with what holds it; left unpredicted, the reviewer's slot
    (made 20 long) ended with a centre 10 mm the wrong side of the edge it is held to. It is still left out of the
    judgement, as before, and every earlier case of loose geometry keeps its answer and its warning.
  - **Free geometry tied to a model edge is carried by that edge's own motion** (*decided* by the directing session after
    the review of the soak's fixes, 21 November 2026). The first build left free coordinates where the last answer left
    them, and the review found what that loses: a hole held 10 mm from one edge alone, free along it (as newcomers draw
    one), has both coordinates free wherever the edge is slanted, so it was neither predicted nor judged, and on a part
    slanted 30° slid only 30, 50 or 100 mm, an upright plate turned 5° or 15° and slid 30, or turned 60° and slid 300,
    alone or beside a judged two-edge hole, it landed exactly 10 mm on the wrong side, said in untrue words as gone
    across. So **what is free starts each step where the last answer left it, moved by the step's own motion of what it
    is tied to** (`SketchFollow.Ties`, `Carried`): the references (model edges, the origin) a constraint names beside it,
    or, where none does, the nearest reached through the constraints of the maker's other geometry, never through a
    reference; each edge's motion is one step of its known path as a rigid move (a line: its middle's move and its
    direction's turn; a circle: its centre's move; an arc: its centre's move and its start's turn about it), so nothing is
    drawn from past answers and nothing can be multiplied; a reference that doesn't move carries nothing; tied to
    several at the same remove, the mean of where each carries it; tied to none, it stays where it was. Its free
    coordinates stay out of the judgement. The first step, from the drawing, carries every tied entity whole so, by at
    most a ten-thousandth of a millimetre, so what is free doesn't start a step behind. Now every case above keeps its
    hole 10 mm inside its edge with nothing said, in 21 to 35 solves; a free hole joined by a distance of 15 mm to that
    hole is carried with it, through it, 15 mm from it on the side it was drawn; the free point, the free circle, a
    circle with a free radius, a line with one end held, a rectangle held by one corner and loose geometry stay as they
    were. The boss picture's free line stays at y = 12, as one solve leaves it, but its free end now moves with the edge
    its start hangs from (to x = 32 with the block at 24, where one solve leaves it at x = 20): the rule's answer, and
    the one a maker would expect of a line hung from an edge. (Turned 60° alone, the hole held from the left took 146
    solves to an answer far away along the edge before the soak's fix, and the first build's 21 left it free there; now
    21, carried with the edge.)
  - **A side that changes in a step is first a reason to take a shorter one**, as a sign Kerf keeps for a flip is (the
    same review): the step is halved and taken again, so a side is found changed only at the smallest step, where
    nothing moves by more than a ten-thousandth of a millimetre and what went across did so. Only there is it said, in
    the words that say what went across (`swarf.sketch-side-changed`), and where what is said to have gone across lay
    further than 0.005 mm from where the step started it (it is free, so not judged), in words that say only what is
    known: "h is now on the other side of left from where it was drawn, and it wasn't followed there: it landed … mm from
    where the step started it, which following doesn't check, as it is free". A real crossing costs the halving down and
    the doubling back (the fixed hole the edge moves past: 90 solves, where 22). **What limit remains**: none of the
    cases found loses a point. *After the second review:* a driven dimension holds nothing, so it ties nothing, and a
    reference with no path of its own (the origin, an unmoved edge) is never averaged in with one that moves: a hole held
    10 mm from the left edge alone with a driven distance to the origin had gone half the edge's way (slid 300 along it,
    y = 155 where 305 is rigid with the plate); now it is carried rigidly, and a point held only by driven distances is
    tied to nothing and stays where one solve leaves it (slid 300 across it, the edge passes it, and the driven distance's
    side changing is said, truly). *Known:* free geometry tied at the same remove to two model edges whose motions differ
    (a plate grown; a line whose start is held to the left and front edges and whose other end is free) is carried by the
    mean of the two, which is neither rigid with the corner nor where one solve would leave it; it is free geometry, the
    sketch says it is free (`swarf.sketch-free`), and there is no right answer for it. Such a thing tied to several that
    move apart is carried by their mean, which is the nearest sensible guess and is then corrected by the solve (such a thing is usually held by
    both, so not free); and free geometry tied to nothing is left where it is, as one solve leaves it.

  **What is left, said plainly**: two answers less than 0.01 mm apart (`SketchFollow.Distinct`, twice the most a step's
  answer may lie from its prediction) can't be told apart by following, and nothing says so where they are (asked of
  Kerf: a solve that says how close the nearest other answer is). Every case above now comes out right with nothing
  said, in the app and in the export. **The bound: 512 solves**, kept. A straight move or growth takes 18 to 40 whatever
  its length, up to the limits above (each step twice the last from the tiny first: the two-edge hole moved by (15, −7),
  20, 1.4 ms in Release; grown tenfold, 24, 1.7 ms; moved 300, 3,000 or 30,000, 24 to 31; 84 m, 32; 1 km, 36, 2.7 ms;
  made 170,000 long, 32; the sketch of 40 entities grown tenfold, 24, 24 ms; the near-answers hole slid 5, 18, 1.4 ms); a
  turn more (the two-edge hole turned 89° about (500, 300), 49, 4.6 ms; turned 30° about (500,000, 0), 38; on a 500 m
  plate turned 30°, 92, 8.3 ms, the path's bend tight against 0.005 mm over hundreds of metres); passing through a turn
  over, each halving to the smallest step a solve and each doubling back another, about 70 to 90 (the rib run the other
  way, 86, the most an ordinary case needs; the arc whose end passes its start, 91; a fold, where two answers meet and
  end, 117 before it has no answer). So 512 is reached only where the answers keep turning away from their predictions;
  of the cases found, only a sketch whose loose geometry turned the trust test against itself did (the reviewer's slot,
  every step halved and none doubled, before loose geometry was left out), and it bounds the time a sketch can take (a
  few hundred solves, well under a second). All of
  it is + − × ÷ and √ on the numbers in a fixed order (a direction turning is two unit directions mixed and made unit
  again, never a sine or cosine, which may differ in their last bits between machines; a value's start is Kerf's own
  measure, which is the same everywhere): the same file gives the same answer on every machine and in the export.

  **Loud.** A signed relation whose side differs from the step before is said (`swarf.sketch-side-changed`): Kerf keeps
  a driving one's side, so this is a measurement whose thing went across what it is measured from. What it checks: a
  point's distance from a line, a horizontal or vertical distance, a driven angle's sense, a line's tangency to a circle
  (the centre's side of the line), and two circles' tangency (outside each other, or one inside the other, and which);
  driving or driven ("hole is now on the other side of left from where it was drawn: one went across the other as the
  sketch followed its model edges"; "hole is now on the other side of the origin (to its right, where it was drawn to
  its left): …"; "ti is now round rim, where it was drawn inside it: the two came to the same size as the sketch followed
  its model edges, so ti can no longer be inside rim as drawn"). It warns; it corrects nothing. **It is a net only for
  the relations it lists**: it has no sign for which of a distance between two points' two answers is meant, nor for
  which of its two crossings a point `on` a circle takes, so there following alone chooses, within the 0.01 mm above.
  **What merges, and what each does** (the review asked): a circle tangent inside another whose radius passes its own
  goes on round it, said as above, and so does one drawn round another that becomes the smaller; a circle tangent outside
  another can't come to be inside it, as that needs a radius through nothing (Kerf keeps radii above nothing), and nor
  can a circle's centre cross a line it is tangent to but by its radius passing through nothing, which is said as a side
  changed (a ring about a boss tangent to an edge the boss moves across); a point held `on` an arc or a line, without
  "within its ends", goes on round the arc's circle or along the line past its end, which is what `on` means; with it,
  Kerf's solve fails once the point is past the end, and following stops, the sketch's error.

  **Continuity decides whether there is an answer; a sign decides whether to say something** (*decided* by the
  directing session after the fifth review, 21 November 2026, replacing "a part that still turns over at the smallest
  step can't be the way round it was drawn, so as drawn it doesn't fit there", the sketch's error, which made errors of
  sketches with one answer all the way: an arc about a fixed centre (0, 0), radius 10, its start held level with the
  centre at (10, 0), its end `on` a model line y = k with k going from 5 to −5, the answer (−√(100 − k²), k) throughout,
  the sweep passing a half turn; two lines with far ends fixed at (±20, 0), their joint `on` that line and level with the
  origin). At the smallest step an answer within 0.005 mm of its prediction is on an unbroken path, and is taken (a step
  so small moves things so little that an answer that near is the one followed, though where the path bends sharply, as
  a ring's radius held to an edge its centre crosses does as it passes nothing, it isn't near as a part of the step).
  Where a sign Kerf keeps for a flip turned over in such a step, **the sketch warns** (`swarf.sketch-follow-flipped`,
  now a warning), once following ends, naming what turned over and how it now lies, in the sketch's own order: "rib now
  runs the other way from how it was drawn, its start, at (2.5, 0), to the right of its end, at (-2.5, 0): its length
  went through nothing as the sketch followed its model edges" (the rib held 10 mm in from two edges, the plate made 15
  long); "The corner where a and b meet, at (0, -5), now turns the other way from how it was drawn: the two went through
  a straight line as the sketch followed its model edges" (the two lines). **Which signs warn**: each of these, when it
  turns, as what it watches is reversed and what is held to it may then not be where it was meant: a line's run under Horizontal or
  Vertical (its length went through nothing), Parallel's, Collinear's and Perpendicular's (one line went through nothing
  long), a corner's turn (the two lines went through straight), an end-point tangency's (the curve now leaves to the
  other side), Symmetric's (the two points met on the line). **An arc's bulge turns two ways, told apart by the sweep on
  each side** (*corrected* after the check of the fifth round, where every arc's turn was silent): where its sweep passes
  a half turn (its start and end on opposite sides of its centre as it turns) it says nothing, as the arc is the same
  arc, its centre, radius and ends where they are held, only longer, and nothing in it runs the other way, so the arc
  above follows to (−8.660, −5) with nothing said; where its end passes over its start (its sweep through nothing or a
  whole turn, start and end on the same side), it warns, as a line going through no length does: "a now sweeps 36.87°,
  where it was drawn sweeping 330°: its end went past its start, its sweep through a whole turn, as the sketch followed
  its model edges" (the arc about (0, 0) whose end is on y = k, k from −5 to 6, which Kerf's one-shot solve calls
  flipped too; once passed and passed back, nothing). **A solve that fails at the smallest step because part of the
  drawing collapses there** (Kerf's `sketching.degenerate`: a line through no length, an arc's end over its start) is an
  instant the path may pass through: it is stepped over, each try twice as far on, up to 2¹⁶ smallest steps, and the
  first that solves within 0.005 mm of its prediction is taken. **That is what decides** whether such a pass is an error
  or a result: never where the steps happen to land (the same arc closed by a chord, its end 15 mm from the front
  edge, the plate's width 40 made 22 to 29, was an error at 22, 28 and 29, "collapsed: 'a' is an arc whose start and end
  meet", and a silent sliver at 24 to 27; now it follows at every width, and warns); a collapse at the end of the way,
  or one the far side of which isn't near its prediction, has no answer, the error. A sign that turned and turned back
  says nothing. **Kerf's own flip is never dropped** because another sign also turned: where Kerf reports a flip of
  geometry none of these signs explains, it warns too, with Kerf's words as the detail. **A sign that turns because the
  maker typed a driving value's sign is not following's news** (*added*): a corner between two lines whose driving angle
  passes 0° or a half turn on its way from what the drawing gives it to what is typed (a horizontal line, another joined
  at its end, `angle a b` typed from 30° to −30°, an edge moved 0.01 mm) says nothing, as a driving angle's own sense
  isn't side-checked. **Every pass through nothing is said, whether or not a sign watches it** (*decided* by the
  directing session after the check of the sixth round, 21 November 2026: a rib held only by its ends' distances from
  the edges, the plate made 15 long, ran the other way silently, where with `horizontal rib` it warned). Following notes,
  at every step taken, what went through nothing: a line whose length was least at a step, its run (end less start)
  taken along the curve through that step and the two about it and looked at in 64 places between, coming within a
  hundredth of its length either side, or 10⁻³ mm, of nothing (*corrected* after the check of the seventh round: it
  was a line whose direction turned more than 150° between two steps, which said "went through no length" of a slanted
  rib that only swung round, its length never under 1 mm, and nothing at other sizes, by where the steps fell); an arc
  whose start, from its centre, now lies against where it lay (the centre passed it); a circle's or an arc's radius that
  fell and rose again, its least within a step's change of nothing or under 10⁻³ mm (Kerf keeps a radius a hair above
  nothing); and whatever Kerf's `sketching.degenerate` names in a collapse stepped over. Each is said once when following ends, as it came out, in words for its kind
  (`swarf.sketch-follow-flipped`): "rib went through no length as the sketch followed its model edges, and now runs the
  other way, from (2.5, -10) to (-2.5, -10)"; "a closed to nothing as the sketch followed its model edges and has
  opened again, the other way round: it now runs from (-10, 0) to (-20, 10) about (-20, 0)"; "c's radius went through
  nothing as the sketch followed its model edges: it is now 10 about (-20, 0)". Where a sign's own warning already says
  the same of the same thing (a line's run under Horizontal, Vertical, Parallel, Collinear or Perpendicular; an arc's end
  past its start; a tangency's side gone across), it isn't said twice. The arc closed by a chord, its end 15 mm from the
  front edge, now warns twice, as two things went through nothing: the arc's end past its start, and the chord, whose
  ends passed each other with them. **A line that has turned round is said, judged against the drawing** (*decided* after
  the check of the seventh round): one that now runs more than a quarter turn from how it was drawn (its direction then
  and now against each other) and didn't go through no length warns, "rib has turned round as the sketch followed its
  model edges, and now runs from (2.5, -10) to (-2.5, -9)" (the slanted rib, 10 mm from the left and right edges and 10
  and 11 from the front, at every size from ±9.9 to ±1 alike), but not where a sign's own warning already says it runs
  the other way, nor where it is held, by a constraint naming both, to a model edge that is a line and has itself turned
  more than 45°, whose own warning (`swarf.model-edge-turned-far`) already says everything held to it may be the other
  way round. An arm 3 mm long about a fixed end, an edge it is held to passing close by, says nothing where it ends less
  than a quarter turn from drawn, and that it turned round where more. The earlier loud cases stay loud: the rectangle held 5 mm from two edges with the plate made 6 long warns six
  times (b and t run the other way; each of its corners turns); the rib between two boxes, one moved past the other,
  runs the other way, said; the fixed hole an edge passes, its side changed, said.

  **Following that isn't finished has no answer** (*decided* by the directing session, 21 November 2026, replacing "the
  rest of the way is solved in one go, and said", which put a hole 10 mm right of an edge 10 mm left of it, outside the
  plate, and whose advice, to edit the sketch, stored that as right): a solve that still fails at the smallest step, an
  answer there further than 0.005 mm from its prediction (a broken path), the bound reached, or a model edge now another
  shape than stored, ends following, and the sketch's result is **its error**, saying how far it got in words that are
  true, what it was following and, where Kerf's solve stopped, what Kerf names, with Kerf's words the detail: "The
  sketch couldn't follow its model edges to where they now are: it had no answer as soon as left began to move"
  (`swarf.sketch-not-followed`, said so only where the very first smallest step failed: the review's hole fixed and held
  10 mm from an edge that moves); "… it had no answer when bleft had gone 10 mm of the 10 mm it has moved" (the rib
  between two boxes made nothing long at the end); "… it would take more than 16 solves to follow left there, and it
  stopped when left had gone 2.344 mm of the 300 mm it has moved" (a hole 10 mm from an edge moved 300, given 16); and the broken path (`swarf.sketch-follow-jumped`, "…
  when left had gone a mm of the b mm it has moved, hole was c mm from where following predicted, at a step as small as
  it makes, so whether that is still the answer it was following can't be told": only what is known; it was reached only
  through the old first solve, a value failing at the start by a hair, with words that weren't true, "two answers that
  meet, or the one followed ends"; after the fifth round every move longer than about 84 m reached it at once, as its
  smallest step was a fixed part of the way, which the smallest step that follows the length of the way ends; now no
  case found reaches it, as where two answers meet and end, at a fold, the solve fails first, and it is kept as the
  net). **The sketch's own error is its own**: where there is no answer before anything has moved (the drawing doesn't
  solve as stored: a line both horizontal and vertical), or following fails and the sketch has no answer where its
  edges now are either for a reason of its own (solved in one go, Kerf's error names no model edge that moved: a hole
  fixed and held from the left edge, its distance typed from 10 to 12, while only the front edge moves), the result is
  Kerf's error, the sketch's own, not "couldn't follow" (*corrected* after the check of the fifth round, which found
  those blamed on following, "no answer when front had gone 0 mm of the 3 mm"). **What to do**: "Open the sketch and
  draw, add or delete something, or type a value: that edit solves it afresh, in one go, against the model as it now
  is, and stores it so. Then look at where everything landed …", which works where nothing is wrong with the drawing
  too (the old "put right what can't be where it is held" gave the maker nothing to put right there), and names only
  what works there (the round before offered a drag, which such a sketch refuses; the refused drag's words now point the
  same way: "Draw, add or delete something, or type a value: that edit solves it afresh against the model as it now is,
  and where it then solves it can be dragged"). The failure carries, to be shown in sketch mode
  as failed, the drawing as stored solved in one go with its model edges where they now are (or Kerf's failure of that),
  which is what an edit then stores; it is never the result. **Never stuck stays**: an edit to such a sketch goes
  through, the snapshot becoming the drawing as stored with the model edges where they now are; that edit is the moment
  the sketch is solved afresh, in one go, from a drawing made against another model, so **that edit says so, once**, in
  its message (`Told.Afresh`; "holes has been solved afresh against the model as it now is, in one go, from a drawing
  made against the model as it was: its model edges had moved since it was last drawn, and it couldn't follow them
  there. What is held to a model edge may have landed on another side of it: look."). A press in such a sketch can't
  drag (Kerf drags from an answer): it is a grab that moves nothing, and letting it go having moved says why and what to
  do. **One follow for one change**: the evaluation, the view's solve (`SketchMarks`) and an edit's snapshot don't each
  follow the same sketch again: `SketchInput` keeps the last few follows, keyed by the whole of what following is given
  (the sketch as built, compared by Kerf's records' equality, every number to the bit, and every model edge's stored
  place), so a kept answer can't be stale; the values' starts are measured on the drawing, which the key holds, so it
  needs nothing more. *Known, and Kerf's:* a point held on a line by a distance of zero has no side of it; given 5 mm
  later, Kerf starts it on the line and takes either side (a point drawn on the left edge with `distance p left = 0`,
  then 5 mm, lands outside the plate at (−35, 0)). That is Kerf's behaviour in any sketch, not this feature's, and is
  asked of Kerf. *Known, and every sketch's:* a profile that crosses itself or turns inside out as it follows (a U-shaped
  profile whose notch's tip passes through its base; a tangent slot turned inside out) gives odd faces with nothing said,
  or with only warnings, as a one-shot solve of it does too: that is a check every sketch needs, not this feature's. A
  line Kerf leaves about 10⁻⁵ mm long without calling it a collapse is said only by Kerf's own warnings.
- **A snapshot not stored is owed, and filled, as a selector's memory is** (*decided* by the directing session after the
  soak of the shipped models, 21 November 2026). The soak found the kept file `forms/sketch-with-model-edges`, its box
  made 30 long, with its hole held 10 mm from the left edge solved at x = −25, outside the plate, where −5 is right, and
  only the cut's `swarf.cut-nothing` said, by luck: with no place stored there was nothing to follow from. And no file
  Swarf shipped had one (0 of the 27 model edges in the kept files and the guide's pictures), as a place was written only
  by an edit in the app: a file written by an assistant, by hand, or by the tools that build the guide's models never
  got one. So:
  - **A sketch owes its snapshot** where it has a model edge and none of its model edges has a place stored
    (`Snapshot.Owes`). **The evaluator reports what it is owed**: wherever such a sketch solves against the model as it
    is, the snapshot that solve gives, written whole by the one writer (`SketchNodes.WithPositions`: every geometry where
    the solve put it, every model edge where the model puts it), as `SnapshotResult`, beside each selector's
    `SelectorResult`, for the sketches whose results are the graph's (a loop's body: the last pass in which the sketch
    solves, as a pass that doesn't reports nothing). A sketch whose model edge's selector now selects another edge than it
    remembers (`swarf.selection-changed`, said at the model edge) stores the place of the edge the rule now selects, as
    `problems/model-edge-changed` does: the place is the model's as it is, and the changed selection is said on its own.
    **A fill gives it
    to the sketch whole** (`Snapshot.Filled`: every geometry's positions and every model edge's place together, never one
    half; nothing where the snapshot hasn't every node the sketch has).
  - **Paid by the graph it is owed by, by the same means and under the same rules as `expect` (D6).** Point by point:
    the debt is paid from its own graph's evaluation, which no later edit cancels (`AppStore`, the same queue, the same
    `Owing`), so the box made 30 long before the answer to the file as opened arrives is followed from the 60-long box's
    moment, the hole at −5; a debt its own graph can't pay (the sketch doesn't solve there, or the model above it fails)
    floats, paid by the first shown evaluation in which the sketch solves; the queue is bounded by new debts, not by
    edits; patience, another document and nothing needing it end a queued evaluation alike; an evaluation that fails
    with an exception leaves it owed and unpaid, said on the sketch (`swarf.evaluator-failed`); a fill is no undo step
    and leaves the document as changed as it was, reaching the shown graph, the saved one and every undo and redo step
    (`Selectors.Filled` on the state, the one helper); a graph that turns up later holding the sketch still owed is given
    what was paid on its way in; and a function's body is paid from its root case (C14: its defaults where every input
    has one, else its first call reached), whichever call is previewed. **Where the snapshot can't follow the same rule**: a selector's debt has an
    identity of its own in memory (`Owed`), kept by every change that keeps the selector; a sketch is a node, and nodes
    carry nothing the file doesn't, so the debt is the sketch's, by its id, with the drawing it held when the debt
    appeared. That suffices, because every edit that writes a position into a sketch with model edges stores every model
    edge's place (`Redrawn`, and `InStep` under every edit), ending the debt: a sketch that still owes holds the drawing
    it held, but for nodes taken away, and a payment is given only where it fits that drawing (`Snapshot.Fits`), so
    positions solved from one drawing are never written over another. **A copy made before its original's fill takes the
    original's answer**, as a selector's copy does (*decided* after the review, 21 November 2026; the first build owed it
    to its own graph, so the plate made 30 long and the sketch duplicated before the answer stored the copy's hole at −25,
    outside the plate, in silence): a sketch first seen owing, whose drawing is its original's node for node in block
    order, with the same positions, and each model edge's selector the same selector (the same `Owed`, which a copy
    keeps, and the same shape), is that original's copy (`Snapshot.Copies`), waits with it, and is given its payment
    carried onto its own nodes (`Snapshot.Translated`). A copy whose model edges are of another shape is another drawing,
    owed by its own graph.
  - **The fill is said, once, where it happens** (*decided* by the directing session after the review, 21 November
    2026). The review found the kept file's plate made 30 long in the file before anything worked it out (a hand edit,
    an assistant writing the file itself): opened, the one solve put the hole at (−25, −5), outside the plate, the fill
    stored that as the snapshot, and nothing was seen; made 60 again, it was followed from there to (−40, −5). With nothing
    stored there is no way to know the file was written against another model: the fill takes the author's drawing at
    its word. So it is said. **In the app**, the store raises it (`AppStore.Noticed`) once for each fill, naming every
    sketch filled in it, and never again for the same sketch in the document; the app says it in its message bar as a
    warning that waits to be read, as it says a choice ended under the maker: "holes had model edges with no remembered
    place, so where they were when it was drawn wasn't known: they are remembered now, where the model put them when it
    was first worked out, with the drawing as it solved there. Look at where what is held to them landed: a change to the
    model from then on is followed." (*Corrected* after the second review: it said "as it solves against the model as it
    is", untrue where an edit was made before the answer arrived, the places being of the model as it was when the fill's
    evaluation began.)
    Not on the node, where it would outlast its truth; not dirty. **Through the assistants' tools, MCP, the chat and the
    command line**, the call during which a fill was made adds it to its reply as a NOTE in the same words
    (`AssistantTools.Noting`, around every call on the open graph; on a file, only where the file is then saved); and an
    editing command on a file says what the file gained besides the edit: "NOTE The file now also holds where the model edges of 1 sketch are, with its drawing as it solves, and what 2
    selectors select, which it held nothing of: remembered as the graph was worked out, not edited." The kept files, the
    examples and the soak (`Selectors.Filled` with an evaluator) say nothing to anyone.
  - **What is said where no fill can be made** (decided here: a warning, never nothing). Where a sketch that owes its snapshot is
    worked out and solves, it warns, `swarf.model-edges-not-remembered`: "Where its model edges were when it was drawn
    isn't remembered yet (it was written without that), so it was solved in one go against the model as it is, and a
    change to the model can't be followed surely from here: what is held to a model edge could land on its other side."
    Nothing can't be right, even where nothing has moved since the file was written: with no place stored, whether
    anything has moved can't be known. In the app the warning is held back while the answer is on its way, as a
    selector's is (D6 rule 4), and goes with the fill, so it is seen only where the fill couldn't be made: patience out,
    or the evaluator failed, in the app; or a reader with no store at all (`CSharpExport` given an owing graph directly,
    or Swarf's core evaluator alone). A command that only reads works through the store, fills in memory, and shows its
    results filled, not this warning, and one note, true of a read (*corrected* after the second review, where it showed
    the store's "remembered now" and, two lines on, that the file still held none): "NOTE 1 sketch in this file (holes)
    holds model edges with no place stored. Where they are was worked out for this reply and is not in the file, as this
    command only reads: an editing command, or opening the file in Swarf and saving it, stores them." The code it exports
    carries the filled snapshot. A sketch that
    doesn't solve is its error already, and owes on, with nothing half filled.
  - **Every way in without a place**: the file reader (opening writes nothing; the store fills); the assistants' tools
    and MCP, which work through a store and settle before an edit, so their edit saves the fill; the command line's file
    workspace, the same store: a command that edits saves the file filled, and one that only reads (show, check,
    describe, render, export) never writes it and says so, in that one note, or, where it doesn't solve, that nothing is remembered until it does; paste and duplicate (another sketch,
    or its original's copy, above, or written through `InStep` where they write positions into one: a model edge added
    from the palette, duplicated or pasted into a sketch that holds model edges goes through, as the sketch is brought up
    to date before the edit and the new edge, with nothing held to it, is laid over it; the review read it as refused,
    and tests show it isn't); the examples, the kept files
    and the tests (`Selectors.Filled` with an evaluator, which pays what selectors and sketches are owed from one
    evaluation); and the guide's scenes and pictures, opened through the app's store.
  - **The kept files carry places.** Written again, three changed: `forms/sketch-with-model-edges` (its left and front
    edges' places stored, the hole at (−20, −5) where it was drawn at (−18, −3)),
    `forms/sketch-with-a-circle-held-to-a-model-edge` (the rim's centre and radius stored, the ring at (5, 3), radius 10,
    where it was drawn at (4, 4), radius 9) and `problems/model-edge-changed` (its left edge's place stored, where its rule
    now selects). Nothing else in them changed and no file's form did, so the draft is still 13. Their results are the
    same to a part in a million, though not all to the byte: `sketch-with-model-edges`'s hole's bounds lost a rounding
    error in their last digit (−7.999999999999999 is now −8), the solve now starting from where it lands. The other model
    edges in `problems/` stay owed, as their sketches don't solve (or their edge is gone), and say so as before; and
    `model-edge-side-lost`, whose place was stored already, has its recorded bounds moved in the last digit by following
    predicting only what it judges (above), and again by carrying free geometry, its file unchanged.
  - **Exported C#** exports a graph whose snapshot is still owed as before, one solve with nothing stored (`new
    SketchFollow.Was("left")`); once filled, the export carries the snapshot and follows from it (C9).
- **The projection** is Kerf's `Project` of the edge brought into the sketch's own coordinates by Swarf's frame
  (`Plane.ToLocalCoords`; on XY written in, the edge as it is), its numbers given to the solve as reference geometry
  (`Reference`), a line's ends named as the bullet above says, by the same code (`SketchFollow.Ends`). The C# export does
  the same at run time, and follows the model edges as the app does, by the same code, at any values of the graph's
  parameters, throwing where the app gives an error or warns of following (C9). Kerf 0.9.0 sufficed: nothing was needed
  of Kerf, though following fixed geometry step by step could be Kerf's own. An ellipse, an edge seen end-on and a circle seen edge-on are refused, each saying
  what works, as is any other number of edges than one. **Where something in the sketch is held to it**, that is its
  error and the sketch's, naming what is held; **where nothing is**, a warning on it, and the sketch is worked out
  without it (*decided*); a snapshot written while it is so stores no place for it. A changed selection is said once, at the model edge, and travels with the sketch and what is
  made from it (C24's addition).
- **The model behind the sketch, and Model edge (N)**, sketch mode's part of "Drawing in context" that model edges
  need, are built (C20's F11b notes): the model ghosted behind the sketch and drawn under it, see-through rather than
  cut at the plane, with a switch to hide it, and a tool that makes it solid to click an edge or a face of. A click with a
  drawing tool near an edge of the model that isn't a model edge makes none.
- The file is draft 13; nothing stored before changes (C13).

**Touches.** `BuiltIn.Sketch.cs`, `Sketching/SketchNodes.cs`, `Drawing.cs`, `Starters.cs`, `ConstrainedSketches.cs`,
`Evaluator` (the sketch case), `SketchMode.cs` (the drawing plane is the sketch's), `Commands.NewNode`,
`Commands.SolidBehind`, the export, the sketches page and tutorials 2 and 3. **Conventions:** C20.

*As built (ellipses and splines, 22 November 2026, draft 17, taken as draft 20 when merged after drafts 18 and 19; C20's "as built (ellipses and splines)"):* the second bullet's
"further `geometry.…` operations" are made, adding to the format and changing nothing stored before:

- **`geometry.ellipse`**: `center` and `major` points (`{"point": [x, y]}`, as every drawn point), `minor` a length
  (`{"number": 4, "unit": "mm"}`), `construction` as any geometry's. **`geometry.spline`**: `points`, its control points
  where they were drawn, written `{"points": [[x, y], [x, y], …]}`, three or more, in order; the one list a file holds
  as a literal, and only there (`GraphCheck` refuses a list written in anywhere else, or one that isn't of points on the
  sketch's plane; a spline of fewer than three points reads, and is its node's error, as a file can hold one). Its degree
  isn't stored: it is its count's (a cubic, a quadratic with three).
- **`dimension.major-radius`** and **`dimension.minor-radius`**, `ellipse` their one reference, with `value` and `label` as
  every dimension's.
- The snapshot (above) stores both as it stores a circle and an arc, each geometry's positions where the solve put them,
  through the one writer; the solve's cache key is the sketch node whole, so a control point moved is another key (tested
  against the evaluator that caches nothing). The C# export writes Kerf's own `Ellipse`, `Spline` (its degree written),
  `MajorRadius` and `MinorRadius` calls (and, mended on the way, `arc-angle` as Kerf's `Sweep`, which it had written as
  `Arc-angle`).
- A model edge still can't be an ellipse (`swarf.model-edge-ellipse`, its words now saying a model edge, not a sketch,
  can't be one yet): its stored place would need a form of its own (centre, major, minor) and following a path of its own.

*As built (patterns and offsets, 22 November 2026, draft 22; C20's "as built (pattern and offset within a sketch)"):*
three more `geometry.…` operations, adding to the format and changing nothing stored before:

- **`geometry.pattern-line`**: `geometry`, `count`, `spacing`, `spacing-is` (`between`, `whole`), `along` (optional), `angle`.
  **`geometry.pattern-circle`**: `geometry`, `count`, `center` (optional: the origin), `angle`. **`geometry.offset`**:
  `geometry`, `distance`, `side` (`outside`, `inside`, `left`, `right`), `corners` (`sharp`, `round`). Sizes are numbers
  with their unit, or any reference or expression a dimension's value takes; choices are keys.
- **`geometry`** is a new argument form, **a list of references**, `{"list": [{"node": "…"}, {"path": {…}}]}`
  (`ArgumentList`), allowed only where a parameter takes several (`Parameter.TakesSeveral`), never empty, each item a
  reference or what a delete left of one (`{"missing": …}`, the node's error).
- **A reference to a copy** is a path from the pattern: `{"path": {"root": {"node": "row"}, "steps": [2, "hole", "center"]}}`
  for `row[2]/hole.center`; to an offset's curve, `{"path": {"root": {"node": "wall"}, "steps": ["bottom"]}}`.
- Nothing derived is stored: the snapshot (D12) writes only drawn geometry's positions, and the solve's cache key holds the
  pattern's node and the values its sizes take. (*Changed*, draft 38: a driven spacing's step is stored; below.)
- **Names** in a sketch may no longer hold `/`, `[` or `]` (they name copies), and no node anywhere `/` or `]` (a rename
  is refused, saying why). A file from an earlier draft with a sketch entity named so (`p/1`, `a[1]`) opens with that
  sketch in error, its message naming the rule and saying to rename it: a tightening before the freeze, as old files
  needn't load.

*As built (copies in the solve, `feat/sketch-copies-in-the-solve`, **draft 38**, 4 December 2026; C20's "as built (copies
in the solve)", proposed; the design and its three rulings approved by the directing session the same day):*

- **`geometry.pattern-line`'s `spacing` may be left out, and is then driven**, as a dimension's `value` is: the sketch's
  solve sets it (`pattern-line row of hole count 5` in the text form). Before draft 38 a spacing left out meant 10 mm;
  every kept file wrote its spacing, so none changed in meaning. The tools always write one.
- **`geometry.pattern-line` gains `step`**, optional, **a length** (`{"number": 20, "unit": "mm"}`): with a driven
  spacing, one copy's step **signed along the pattern's way** (its angle from the sketch's X, or from the line it runs
  along) where the sketch last put it, so the next solve starts there, projected on the way, and a driven spacing
  doesn't flip between solves. One figure, so it can never disagree with the angle or the line (*changed by the review*,
  4 December 2026, the directing session's ruling: it was first a point, a vector that could: a row turned from 0° to
  90° collapsed, one at 180° kept running +X, unsaid). Written by the snapshot's one writer (`SketchNodes.WithPositions`)
  while the spacing is driven, and **when Spacing is emptied, from the spacing as it was**, so nothing moves (a row 50 mm
  apart stores 50, one −10 mm apart −10); **taken away when a spacing is given**. In the text form as `step 20 mm`
  (*differs from the design*, which kept it out of the text form as a model edge's place is: the text form is what the C#
  export reads, and the export must start where the app does). Without one the solve starts 10 mm the pattern's way.
- **Nothing derived is stored still**: a copy's place is worked out from the stored originals as the solve's start, so
  a stored copy could only disagree with it.
- **Meaning:** a constraint or dimension held to a copy is part of the one solve, so a file that was
  `swarf.copy-held-to-its-source` solves (the kept `problems/copy-held-to-its-own-source` is now
  `forms/sketch-with-a-copy-held-to-its-source`). New kept files: `forms/sketch-with-a-row-dimensioned-from-both-edges`
  (a driven spacing, its step stored), `problems/pattern-angle-held-by-a-copy` and `problems/offset-past-its-centre`.
- **No migration** (D16): a draft 37 file is refused, as every other draft is; the kept files were written again with
  only the draft changed, their results the same.

*As built (a sketch's Faces from, `import/drawing-made-editable`, draft 32 after the nut traps' 31, 23 November 2026;
C20's "as built (Faces from)", proposed):* **`sketch.drawn` gains `faces`**, the import's word and argument (D19's "Faces
from"), a choice (D15): **`regions`** (Every region, the default, which a sketch without the argument has: every sketch before draft 32 means
it, and reads the same) or **`paths`** (Every closed path, the import's key: a closed curve inside another is a hole, one
inside that a face again; written `{"faces": {"choice": "paths"}}`). The import's other choices, `automatic` and `filled`,
aren't a sketch's: they read the file's fills, which a sketch hasn't. Nothing stored before changes: the kept files were
written again with only the draft changed, and `imports/dxf-slot-made-editable` holds a sketch of `paths`. The solve's
cache key is the sketch node whole, so a change of it is another key.

## D12. One operation per idea

**Today.** An operation has one fixed output kind (`Operation.cs:165`), so what works on solids and on sketches exists
twice, and some ideas exist twice for other reasons.

**The change.** `Operation.OutputFollows` names an input whose kind the result has. With it:

| Stays | Takes | Goes |
|---|---|---|
| **Extrude** `op.extrude` | `profile`: a sketch, or a selector of faces | `op.extrude-sketch` |
| **Move** `op.move`, **Rotate** `op.rotate` | a solid or a sketch | `sketch.move` |
| **Join** `op.join`, **Cut** `op.cut`, **Intersect** `op.intersect` | two solids or two sketches; the tool may be a list | `sketch.union`, `sketch.cut`, `sketch.intersect`, `op.union-all`, `op.cut-all` (`op.union` is renamed) |
| **Offset** `op.offset` | a sketch (solids can be added later) | (`sketch.offset` is renamed) |
| **Place** `sketch.place` | a sketch and a plane (D10) | `sketch.on-face` |
| **Text** `sketch.text` | gains `plane` | |

**Why.** Anti-pattern 8, and the palette: "cut" finds one thing. `Flow.ShapeOf`, the defaults in D2 and the export's
typing read `OutputFollows`.

*As built (F10, 20 November 2026), where this left a particular open:*

- `OutputFollows` names `shape` on Move, Rotate and Offset and `target` on Join, Cut and Intersect; an operation that
  has one states its `Output` as `Any`, which the registry checks, and `Operation.Makes` and `Operation.Gives` are
  what every caller reads. Extrude's output is a solid whatever its profile, so it has none.
- **Offset's input is `shape`,** not `sketch`, though it takes only a sketch for now: solids are to be added as another
  kind it takes, and a parameter renamed then would change the file after the freeze.
- **The tool may be a list for all three Booleans,** Intersect too: the result is inside the target and every tool.
  The tool's kind must be the target's (a solid with solids, a sketch with sketches); anything else is the node's
  error, naming which input is of which kind. Rule 2's target is of the tool's own kind: a new Cut after a moved
  circle cuts it from the nearest sketch above, not the nearest solid.
- **Extrude's `profile`** takes a sketch, or faces (a selector, or an Edges or a Faces node), and its Extent (D13)
  applies to both.
- An id that went is refused by the reader naming the operation that does its work (`BuiltIn.Merged`), and the palette
  finds each operation by its old name. *Since F10's review:* the assistants' tools refuse an old id or an old display
  name (Union all, Extrude sketch) the same way, naming the replacement and how it is given, and their search finds the
  merged operations by their old names; a parameter renamed in format 4's drafts is refused by the tools and the reader
  saying what it is now (`BuiltIn.RenamedParameter`).
- **A list of tools is checked item by item** (F10's review): an item that cut nothing, that a join leaves apart, or
  that an intersection shares nothing with is named ("Item 1 of the tool cut nothing"). An empty list, usually a loop
  that ran no passes or a list that made nothing, is said: Join warns (`swarf.join-nothing`), Cut warns
  (`swarf.cut-nothing`), and Intersect is an error (`swarf.intersect-nothing`), never the target passed through.
  *Amended* (fix/operations-after-the-soak, 21 November 2026; conventions.md, C22): that error is now
  `swarf.empty-intersection`, as an intersection with nothing to keep, and `swarf.intersect-nothing` is the warning of an
  intersection that changes nothing, one family of codes for a combining step that does nothing.
- **Text's `plane`** is not part of F10 and is not built: it waits for F11, which owns what a sketch-making operation
  takes. *Built by F11:* Text's `plane`, XY by default, puts its letters on the plane by the same rule as a Sketch's
  (`BuiltIn.OnPlane`).

**Conventions:** C11, C22.

*As built (place against, `view/placement-and-align`, draft 26, 22 November 2026; conventions.md, C15's "a part placed
against another"):* a new operation, nothing stored before changing. **Place against** `op.place-against`: `face` (a
selector of one face, the lead and the base, its `of` the solid placed), `against` (a selector of one face of another
solid), `how` (`on`, `flush`, `axes`; `on` by default), `turn` (an angle, 0°), `slide-x` and `slide-y` (lengths, 0 mm,
used for `on` and `flush`), `along` (a length, 0 mm, used for `axes`), `gap` (a length, 0 mm, `on` and `flush`) and
`flip` (yes or no, no). The result is a solid. Its rules are one piece of code (`Operations/Placing.cs`) that the node
runs and the C# export writes as the nested class `Placing` (`Placing.Placed(...)`, its overlap and off-the-face
warnings through `Warned`). Kept forms: `forms/place-a-lid-on-a-box`, `place-turned-slid-and-lifted`, `place-flush`,
`place-a-peg-in-a-hole`; kept problems: `problems/place-against-itself`, `place-a-curved-face-on`,
`place-axes-of-flat-faces`, `place-each-on-the-other`, `place-into-the-box`, `place-slid-off-the-face`. *After the
review (23 November 2026), no change to the file:* the turn is the shortest arc (turned over about the part's own
axis most nearly square to the face within a millionth of a radian of right over), so no kept result moved; and a
Place against (or a Move or a Rotate the view's triad adds, 23 November 2026) added to an item of a List or a Group takes the item's slot and name, the part
as drawn moving to just before the List as `name_drawn` (conventions.md, C15's "in an item's place"). *After the second review:*
the turn's band is 37.5° (turned over first wherever the part must turn more than 142.5°; 30° after the second
review, moved off the 30° roof by the third), which moved two of this lane's
own kept results by rounding (`forms/place-turned-slid-and-lifted`, `problems/place-into-the-box`, in the last bit) and
no other; two kept forms added (`forms/place-a-lid-in-a-list`, its two items then joined by place, and
`forms/place-a-bracket-on-a-tilted-box`). Merged after the print checks' draft 27, the file is at draft 28.

## D13. Defaults that don't surprise

Every operation in `BuiltIn*.cs` was read for a default or a parameter that a maker wouldn't expect.

| Operation | Today | Format 4 |
|---|---|---|
| Box, Cylinder, Cone, Wedge, Sphere, Torus | Centred on the origin, so half of every part is below the bed (`BuiltIn.cs:84`) | A choice, **Align** (called Origin until F11): `base` (the default: standing on the XY plane, centred over the origin) or `centre`. Kerf's alignment does both |
| Cylinder, Sphere, Cone, Torus, Helix | Sized by radius (`BuiltIn.cs:103`) | By **diameter**, as callipers measure and screws are named. A torus has an outside diameter and a tube diameter (F10's review). Fillets and rounded corners stay radii |
| Join, Cut, Intersect | A new one takes the node above as Shape and has no Tool (`BuiltIn.cs:221`; run) | D2: the tool is the node above, the target the solid before it; Swap |
| Intersect | Solids that don't touch give an empty solid passed on with a warning (`BuiltIn.cs:272`; run) | An error, as a cut that leaves nothing already is. The same for sketches and for a feature's Intersect |
| Extrude | "Both ways" goes the distance each way, so the solid is twice the number typed (`BuiltIn.Sketch.cs:375`) | **Extent**: `distance` or `symmetric`, where the distance is the whole length. The choice is named so that `through-all` and `to-face`, which Kerf already has, are further values |
| Rotate, Pattern round a circle | About X, Y or Z through the origin | D10: any axis |
| Pattern in a line | A step vector | *As built, draft 24:* a Direction (any axis, X by default) and a Spacing, between copies by default (D10's as built) |
| Mirror, Split, Draft | A plane through the origin, and an offset | D10: any plane |
| Place on a face | Origin at the face's centre, turned as Kerf chooses | D10's frame; the centre by `plane.of-face` |
| Fillet, Chamfer, Shell, Draft | Edges or faces chosen for the maker | D7: none, and said |
| Sketch | Arrives holding a rectangle | D11: empty |
| Hole | Its points are a parameter called `sketch`; its solid is `shape`; sizes come from a table in code | `at` and `target`; D18 |
| Text | Its alignment choices are stored as "Center" | D15: keys; shown as "Centre" |

**What diameter doesn't touch.** A sketch's Circle and Arc nodes keep `center` and `radius`: those are where the
solver put them, in Kerf's terms, not sizes a maker types. The size a maker types is a dimension, and both Radius and
Diameter exist; sketch mode offers Diameter first on a circle and Radius on an arc, and the Circle starter is sized
by `diameter` already. Pattern round a circle has no radius: the copies turn about the axis from where the solid is.
Sweep has none either.

*As built (F10, 20 November 2026), where the table left a particular open:* Origin's options are shown as **Base**
and **Centre**; Base centres the solid across X and Y and puts its least Z on the plane (for the Wedge, whose height
Kerf builds along Y and then turns up, the least Y before the turn). A Torus is sized as callipers measure it, by its
**outside diameter**, `diameter`, as the Cylinder's and the Sphere's outermost size is, and its tube's, `tube` (Tube
diameter); a tube as wide as half the outside diameter or wider is refused, saying it would fill the hole. A Cone's
sizes are `diameter` (at the bottom) and `tip` (Tip diameter, at the top), in the style of the Hole's `diameter` and
`head`. (Both were first built as `ring`, through the tube's middle, which no calliper measures, and as `bottom` and
`top`, the names they had as radii: the owner's decisions on F10's review below.) Extent's options are `distance`, shown as **One way**, beside the Distance it goes, and `symmetric`, shown as
**Symmetric**; the merged Extrude's distance starts at 10 mm, Extrude sketch's, where Extrude of faces had 5. Any Boolean whose result is empty is an error: an intersection, `swarf.empty-intersection`; a cut, as
before; a Boolean of sketches likewise, which before warned or passed an empty sketch on.

Read and left as they are: a Cut or Intersect feature going into the material (C22); a pattern's count including the
original; a loop's variable counting from 0; a through hole's depth; Sweep's profile placing; Draft's neutral plane,
XY, which is now the bottom face of a part on the bed, so a new Draft tilts its sides about their foot (898.85 mm³
against the box's 1,000.92 in F10's review: defensible, and kept).

*F10's review (owner's decisions, 20 November 2026).* The reviewer added each operation after a new Box with no
changes, and found results silent and wrong or empty. Each is now loud, with a code:

- **A new Split's plane goes through the middle of the solid it splits**, along the plane's normal, as the view's section
  starts in the middle: set when the node is made, from the lead's result as it is shown, as an ordinary plane argument
  (`XY + 5 mm`; `Parameter.StartsThroughMiddle`, read in `Commands.NewNode`, so the assistants' `add` gets the same).
  XY, its default, is the bottom face of every primitive on the bed, and a split there gave the whole box back. A split
  whose plane doesn't cross the solid warns, `swarf.split-nothing`, naming the plane: when it gives the whole solid back,
  or keeping both, no more pieces than it was given.
- *Added* (fix/small-loud-fixes, 21 November 2026, proposed in C22's notes): **a new Revolve's axis is its sketch
  plane's own vertical,** the plane's Y through its origin, on every plane, whatever the sketch is like: `Y` on XY,
  `Z` on XZ and YZ, `Y through (0 mm, 0 mm, 10 mm)` (an `axis.through`) on a box's top face. Set when the node is made,
  from the lead's result as it is shown, by the same way in (`Parameter.StartsInSketchPlane`, `Commands.NewNode`);
  where the sketch isn't known, Z, its default, stands, and on a plane at a slant too, as no axis written in can say
  that plane's vertical yet. The file holds the axis as given, so no file's meaning rests on the new rule. A sketch
  whose faces cross the axis is an error before Kerf is asked (`swarf.axis-crosses`), an axis square to its plane is
  `swarf.no-volume`, and one at a slant warns (`swarf.axis-slant`). *Replaced by F9b (D10's as built, 21 November
  2026):* the Revolve's Axis is, by default, its sketch's vertical, `{"sketch": "y"}`, worked out when it runs, so no
  axis is worked out at the add (the rule, `StartsInSketchPlane` and `swarf.axis-slant` are gone) and the axis follows
  the sketch onto any plane, a slanted one too. `swarf.axis-crosses` and `swarf.axis-both-sides` stand, naming it as
  the inspector does.
- **A solid with no volume is an error,** `swarf.no-volume`, from any operation: a circle on XY revolved about Z gave a
  part of volume 0.
- **A Mirror whose copy is the solid itself warns,** `swarf.mirror-same`: YZ through a box centred over the origin.
- **A Cut or an Intersect that leaves more solids than the target had warns,** `swarf.cut-apart` or
  `swarf.intersect-apart`, as a Join of solids that don't touch says `swarf.join-apart`: a new Cylinder cut from a new
  Box left 4 pieces.
- **A parameter that changed meaning changes its name** (decision a), so text an assistant or a maker still has is
  refused, never read as half the size: the Cone's `bottom` and `top`, radii and then diameters, are `diameter` and
  `tip`. No other parameter of this window kept its name with another meaning: the Cylinder's, Sphere's and Helix's
  `radius` became `diameter`, the Torus's `major` and `minor` became `diameter` and `tube`, and Extrude's `both` went
  for `extent`, each a new name. Every old name is refused saying what it is now.
- **The Torus is sized as callipers measure it** (decision b), above.
- **One word, one meaning** (decision c): Thicken's Both ways, the whole thickness on each side, is **Each side**
  (`each-side`), as Extrude's Symmetric, which a newcomer meets beside it, puts half on each side. No other operation
  has a "both ways": Split's Both keeps both pieces.
- **The primitives' Origin keeps its name** (decision d), though F11 gives a sketch an origin point: settled there.
  *Settled by F11 (the session directing the work, 20 November 2026):* the primitives' choice is **Align** (`align`,
  shown "Align", its keys `base` and `centre` kept), and `origin` given to a primitive is refused naming it
  (`BuiltIn.RenamedParameter`), so Origin names one idea, a point: a sketch's origin, and Plane of a face's `origin`
  (`model` or `centre`), which says where a plane's origin is and so where a sketch drawn on it has its own. That one
  keeps its name.

Kerf 0.9.0 already has what the roadmap's feature depth needs: extrude to a face, through all and tapered; chamfers
of two distances or a distance and an angle; scaling; STEP and STL import; DXF export. Each arrives as a new
parameter with a default, a new choice or a new operation, so none needs the format to change again. Threads are not
in Kerf: Swarf builds them from Helix and Sweep.

*As built* (phase 3's feature depth, 21 November 2026, *proposed*; conventions.md, C11 and C22): Extrude's **Extent**
gains `up-to-face`, shown **Up to a face**, with a **Face** (`face`, a selector of one face of any solid), and
`through`, shown **Through**, for a cut or an intersection; its Distance is used only for One way and Symmetric. It
gains a **Taper** (`taper`, an angle, 0° by default), tucked under More options in the inspector while it is 0° and
left out of a new node. The Chamfer gains a **Kind** (`kind`: `equal`, shown **Equal lengths**, the default;
`two-lengths`, **Two lengths**, with a **Second length**, `second`; `angle`, **Length and angle**, with an **Angle**),
and, for the two that aren't equal, a **First face** (`face`). **Scale** (`op.scale`) is new: `shape`, `factor`,
`about`. Each new parameter's default means what a file without it meant, so every kept file's result is the same to
the byte; the file is at draft 16. Not built: both ways with two distances (Kerf's both ways is symmetric), scaling
along each axis (Kerf turns the geometry into splines). *Revised after the review* (21 November 2026): Up to a face is
the profile's prism split by the chosen face, exactly, reaching any face in line, the first into the material and one in
the middle alike; Through is judged by the material in line, not a box; a closing taper, or faces leaning out into
each other, goes only as far as the outline keeps its shape (Kerf's draft is right only so far), checked again by the
built solid's volume (a guard that knows its own error, and warns `swarf.taper-unchecked` rather than refuse where it
can't settle it), every figure advised searched in the plane and confirmed by at most one build each, and a taper
Kerf can't build (a font's curved letters) said as that;
and what a node refuses, its exported C# throws with the same code (conventions.md, C22's notes).

*One word for how far a feature goes* (fix/one-word-for-extent, 22 November 2026, *proposed*; conventions.md, C22's
notes; D14): the Hole's **Ends** (`ends`) is its **Extent** (`extent`), as the Extrude's is, its options keeping their
keys, `through` (the Extrude's own Through) and `to-depth` (**To a depth**, with the Hole's Depth, measured into the
material, which isn't the Extrude's signed Distance). `ends` is refused naming `extent`. The choice has the Extrude's
shape, so `up-to-face` with a `face` could join it later, changing no file. The file is at draft 19; files of earlier
drafts are refused, as every draft's are, and the kept files were written again, nothing in them changing but the
draft and the key.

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
| Both ways (Thicken's direction) | **Each side**, `each-side` | The whole thickness on each side; Extrude's Symmetric puts half on each side (F10's review) |
| Sweep (an arc's dimension, `dimension.sweep`; an arc's `sweep`) | **Arc angle**, `dimension.arc-angle`; `angle` | Sweep is the feature |
| Outline (the kind, the category, `outline.helix`) | **Curve**, `ValueKind.Curve`, `curve.helix` | Only Helix still makes one. C10 and Kerf already call it a curve. Not "path": a path is `bracket.holes[2]` (`PathReference`), and a sketch of open curves is described as "3 open curves", no longer "a path" |
| Place on a plane, Place on a face | **Place** | D12 |
| A Hole's Ends (`ends`) | the Hole's **Extent** (`extent`), its keys `through` and `to-depth` kept | How far a feature goes, as an Extrude's Extent; the typed length stays the Hole's Depth (D13's note, draft 19) |
| Repeat's id `flow.for` | `flow.repeat` | Id matches name |
| "The node above" (an input); `TakesAbove` | the node's name; `Lead` | D1 |
| Selector (used for both) | **Selector**: the rule with its shape, as stored. **Selection**: the edges or faces it gives | D4 |
| Fingerprint (shown to the maker) | "what it selected when made" | `expect` in the file |
| A sketch's Reference (`geometry.reference`, F11b's first draft) | **Model edge**, `geometry.model-edge`, `model-edge edge1`, the Model edge tool (N), `swarf.model-edge-…` | "Reference" means only one node's use of another by id (the directing session, F11b's review, before the format froze) |

**Kept on purpose:** Graph and Node (D20), Regions, Tool, Result, Group. Kerf's spelling `center` stays in the names
a path reaches (`circle1.center`), since they are the export's; what a maker reads is British.

**Conventions:** all of them, as a sweep: conventions.md's older text keeps its old words under its dated notes, and
gains a glossary at the top giving this table.

## D15. A choice is stored by a key, and can be driven

**Today.** A choice is stored as the words shown (`{"choice": "New solid"}`; `Value.cs:90`), and compared in code as
those words, so rewording a label would break every file that holds it. And a choice must be a literal
(`Evaluator.cs:592`: "must be chosen, not taken from another node"), so no parameter can ever choose between M3 and
M4, or between a plain and a countersunk hole: a customiser would be stuck with numbers.

**The change.**

- A choice has a key (lower case, hyphenated: `new`, `join`, `cut`, `intersect`, `to-depth`, `centre`) and a display
  name. The file and the code use the key. The tools read either and write the name.
- **A choice argument may refer to a node.** A new value node, **Choice** (`value.choice`), holds one of its own
  options: `{"choice": "M3", "of": ["M3", "M4"]}`. It can be a parameter, as a Yes or no and a Text can now be:
  any top-level value node. The value that arrives is checked against the parameter's choices when the node runs,
  and one that isn't among them is that node's error.
- Parameters used only for some options (`OnlyWhen`) are decided once the choice's value is known, not from the
  literal. The export writes a driven choice as a `switch` over its value.

*As built (F12, 20 November 2026), where the code differs or this left a particular open:*

- **Only a Number or a Choice node can be a parameter**, not every top-level value node: a Yes or no and a Text have no
  form in the exported method's signature chosen yet, and making them parameters is an addition that changes no file.
- **A key is lower case and hyphenated only where Swarf names the options.** A Choice node's options are its own, and a
  screw size's are the rows of the document's table, named as the standards name them (`M3`, `#8-32`, `1/4-20`): a
  Hole's `size` holds the row's key as it is (it held `m3` before).
- **One rule for what a key may be** (owner, with F12's review), a table's row keys and a Choice node's options alike
  (`TableKind.KeyRule`): something to read, with no spaces round it, no control character, no comma and no " of " (which
  the tools' text, `M3 of M3, M4`, needs to read back), and at most 40 characters; a row's key also isn't `custom`. So
  every row can be offered by a Choice node. Keys are **stored and compared exactly**; the tools and the inspector's
  typing match what is typed to the keys offered without regard to case and write each as it is spelled
  (`Rows.Spelled`): `m3 of m3, m4` is `M3 of M3, M4`, and `m4` given to a Hole's size is `M4`.
- **What the file refuses, and what it leaves to the node.** The file refuses a written-in choice the parameter
  hasn't, a reference to anything but a Choice node, a Choice node offering an option the parameter hasn't, a call or a
  loop's variable where a choice goes, and `of` anywhere but a Choice node's value. A choice that can only be known as
  it runs (a function's input, a group's node by path) is checked where it arrives; one not among the options, or not a
  choice at all, is that node's error, `swarf.wrong-argument`. A screw size isn't checked against the table by the file:
  a row the document hasn't is the Hole's error, `swarf.no-row` (D18).
- **Until a driven choice's value is known, a parameter it decides may be used** (`Operation.Uses` with what is
  chosen): the inspector shows it, the file keeps it, the export writes each case, and an extrusion whose Result is
  driven has its target as its base, so D2's rule 3 treats it as carrying the target on.

**Conventions:** C11, C8 (parameters).

## D16. Versions, and the file

**Today.** Format 3 (`GraphFile.cs:25`). Every node and inline call carries a version. The selectors are at version 2
with no version-1 files left to read. The kept files are in `tests/files/0.2`.

**The change.**

- **Format 4.** While this window is open the file also carries `"draft": n`, raised by every pull request that
  changes the format; a reader refuses any draft but its own, saying the file was made by a development build. Two
  open pull requests will both raise the same constant and collide. That is intended: the second to merge rebases,
  takes the next number and regenerates the kept files. The last pull request removes `draft`.
- **Every operation's version is 1**, and code for older versions goes. `version` is written only when it isn't 1.
- **Read strictly.** An unknown field, operation, parameter, choice key or step is an error naming it and where. A
  newer format is refused, as now. Nothing is skipped quietly.
- **Two limits on nesting** (21 November 2026, not a change of form): blocks inside each other at most as deep as the
  evaluator works them out (32; a function's body 31), and the file's JSON at most 256 levels (`GraphFile.MaxDepth`),
  which a long expression meets (a sum of 125 terms alone; 85 inside twenty groups). Both counted by the walk that writes
  the file, with nothing written (`GraphFile.Depths`), which the check every edit passes uses, so an edit past either
  is refused, saying where and what to do, and nothing the store fills in takes a graph past them. A save also reads
  back what it writes. A file whose blocks go deeper opens and says so; one whose JSON does is refused on opening. The
  reader had JSON's default of 64, which the check never saw, so groups fifteen deep saved and then wouldn't open.
- A parameter node is `"parameter": {}`, an object, so ranges, steps and labels for a customiser can be added to it.
- New at the top: `"settings"` (D8's units, D18's export) and `"tables"` (D18). Not the versions of Swarf and Kerf
  that wrote the file: that would make every save after an upgrade a change to every file under version control.
- **The promise, from 1.0:** every later Swarf opens every file from the format 1.0 ships on and gives the same
  model. Kept by a set of files, `tests/files/<format>/` (so `tests/files/0.2` becomes `tests/files/4`), each with its
  results; a test opens every one with the current build. When an operation's meaning changes, its version rises and
  a migration upgrades old nodes as they are read (`Migrations` returns for the purpose).
- **"The same model", across Kerf versions:** the same kinds and the same counts of solids, faces and edges, exactly;
  volumes, areas and bounding boxes to one part in a million (and bounds to 1e-6 mm); errors and warnings by their
  codes, not their words.
- **Until 1.0** the owner's terms stand. If the format must break again after this window, it becomes format 5, the
  kept set is written again under `tests/files/5` and the old folder is deleted, with the break recorded in
  conventions.md and reported. From 1.0, folders are only ever added.
- A way to write the kept files and their results again from the current build (`SWARF_REWRITE_CORPUS=1` on the
  test), so the pull requests below regenerate them and never merge them by hand.

An example, a filleted plate with a boss drawn on its top face and a hole whose size a parameter chooses:

```json
{
  "format": "swarf", "version": 4,
  "settings": { "units": { "length": "mm" }, "export": { "tolerance": { "number": 0.02, "unit": "mm" },
                                                         "angle": { "number": 15, "unit": "deg" } } },
  "tables": { "screws": { "M3": { "clearance": 3.4, "counterbore": 6.5, "counterboreDepth": 3.4,
                                  "countersink": 6.72, "source": "ISO 273 medium; DIN 974-1; ISO 10642" },
                          "M4": { "clearance": 4.5, "counterbore": 8, "counterboreDepth": 4.4,
                                  "countersink": 8.96, "source": "ISO 273 medium; DIN 974-1; ISO 10642" } } },
  "nodes": [
    { "id": "h2k8d4w9mz", "name": "screw", "parameter": {}, "operation": "value.choice",
      "arguments": { "value": { "choice": "M3", "of": ["M3", "M4"] } } },
    { "id": "mcqe73p2a6", "name": "plate", "operation": "part.box",
      "arguments": { "length": { "number": 80, "unit": "mm" }, "width": { "number": 2, "unit": "in" },
                     "height": { "number": 8, "unit": "mm" } } },
    { "id": "j6dfdd3zv5", "name": "rounded", "operation": "op.fillet",
      "arguments": { "edges": { "select": "edges", "of": { "node": "mcqe73p2a6" },
                                "steps": [ { "step": "parallel", "to": { "axis": "Z" } } ],
                                "expect": { "count": 4, "types": ["line"],
                                            "shape": {"at": [0, 0, 0], "size": [80, 50.8, 8]},
                                            "elements": [
                                              {"type": "line", "at": [-40, -25.4, 0], "size": [0, 0, 8]},
                                              {"type": "line", "at": [-40, 25.4, 0], "size": [0, 0, 8]},
                                              {"type": "line", "at": [40, -25.4, 0], "size": [0, 0, 8]},
                                              {"type": "line", "at": [40, 25.4, 0], "size": [0, 0, 8]}
                                            ] } },
                     "radius": { "number": 6, "unit": "mm" } } },
    { "id": "q8w2n5k7xr", "name": "boss", "operation": "sketch.drawn",
      "arguments": { "plane": { "select": "faces", "of": { "node": "j6dfdd3zv5" },
                                "steps": [ { "step": "group", "along": { "axis": "Z" }, "take": { "number": -1 } } ],
                                "expect": { "count": 1, "types": ["plane"],
                                            "shape": {"at": [0, 0, 0], "size": [80, 50.8, 8]},
                                            "elements": [ {"type": "plane", "at": [0, 0, 4], "size": [80, 50.8, 0]} ],
                                            "frame": { "x": [1, 0, 0], "normal": [0, 0, 1] } } } },
      "blocks": [ { "name": "nodes", "nodes": [] } ] },
    { "id": "t4y9c3h6ps", "name": "part", "operation": "op.extrude",
      "arguments": { "profile": { "node": "q8w2n5k7xr" }, "distance": { "number": 4, "unit": "mm" },
                     "result": { "choice": "join" }, "target": { "node": "j6dfdd3zv5" } } },
    { "id": "b7n3x5c2ft", "operation": "op.chamfer",
      "arguments": { "edges": { "select": "edges", "of": { "node": "t4y9c3h6ps" },
                                "steps": "unset", "expect": "unset" },
                     "length": { "number": 1, "unit": "mm" } } }
  ]
}
```

(`expect` is as F5 built it: F7 adds `elements` beside `box`. The last node is a Chamfer just added: it chamfers
nothing, and says so.)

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

## D18. Tables and settings are in the document

**Screw sizes. Today:** `Holes.Screws`, five rows in code (`Holes.cs:23`), chosen by a Size that must be a literal.

**The change.**

- A Hole keeps **`size`**: a key (`M3`) into the document's own screw table, or `custom`. Being a choice, it can be
  driven by a parameter (D15), so a customiser can offer M3 or M4. With `custom` the Hole holds its own numbers
  (diameter, head diameter, counterbore depth, countersink angle), as now.
- **The rows a document uses are copied into it** (`"tables": {"screws": {…}}`, each row with its source). Choosing a
  size in a Hole, or wiring a Choice node's options to one, copies in the rows it names from the app's table if they
  aren't there. The evaluator reads only the document's table; a size with no row there is the Hole's error, with
  "Add M5 from Swarf's table" beside it. So a file means the same on every machine, and editing the app's table
  changes no model already made.
- **Editing a row in the document** is an ordinary edit, undoable, and changes every Hole that uses it: one place to
  open up every M3 hole by a tenth for a printer that prints tight. A printer's fit profile, later, grows from this.
- The app's table is a data file shipped with Swarf, each row citing its standard, M2 to M12 and the common imperial
  sizes, plus the maker's own rows, which add to it or replace its rows. The maker's rows are kept through the
  preferences interface (`IPreferences`: a file on the desktop, local storage in the browser), not a path.
- The C# export writes a fixed size's numbers as constants, and a driven one as a small table.

**Export tolerance. Today:** Kerf's default deflection, unseen and unchangeable (`ShapeExport.cs:28`).

**The change.** Swarf's own settings: a tolerance (how far a facet may stand off the true surface) of 0.02 mm and an
angle of 15°. They are in the document's `settings` from the moment it is made, written out, so a later Swarf with
other defaults exports the same mesh. Changing them, in the export dialogue or anywhere, is an ordinary edit to the
document, undoable, and never a side effect of exporting.

*As built (F12, 20 November 2026), where the code differs from the above or the example in D16:*

- **A row's figures keep their units** (D8), and its columns are named as the Hole's own words are, lower case and
  hyphenated: `{"clearance": {"number": 3.4, "unit": "mm"}, "tap": …, "counterbore": …, "counterbore-depth": …,
  "countersink": …, "countersink-angle": {"number": 90, "unit": "deg"}, "source": "…"}`. Every column is required. Two
  are new: **`tap`**, the tapping drill, which a Hole's new **Fit** (Clearance or Tapping) reads, as a hole for a thread
  is the other hole a screw size needs; and **`countersink-angle`**, since imperial flat heads are 82°, not 90°.
- **Swarf's table** is `src/Kerf.Swarf.Core/Tables/tables.json`, embedded, read as a document's tables are: M2, M2.5,
  M3 to M6, M8, M10 and M12, and #4-40, #6-32, #8-32, #10-24, 1/4-20, 5/16-18 and 3/8-16, in their own units. M3 to M8
  keep the figures `Holes.Screws` had.
- **A row is copied in by the edit that first names it** (`Rows.CopiedIn`, in `Commands.Edit`), followed to where the
  size is used (`Rows.Named`, `Rows.Reached`): a Hole given a size, or added with its first; a Choice node offering
  sizes, once a Hole takes it; and a size given to a call of a function whose input reaches a Hole's size inside it
  (`fn.drill(size="M5")`), written in or by a Choice node. Never by opening a file, so a file with a size missing keeps
  its error, `swarf.no-row`, until the maker adds the row: the button under the error, or under the Hole's size, "Add
  M5 from Swarf's table", which the inspector offers for the size the Hole has *now*, however it arrives (written in,
  from a Choice node, or through the call the function is previewed with: `Rows.Now`); for an assistant, the `table`
  tool given the size alone. (Choosing the same size again, which the first build's hint said, changes nothing and
  copies nothing.) A row the document has is never replaced but by an edit to it. The assistants' tools take out a row
  copied in on the way through a call that nothing names at its end.
- **A new Hole's first size suits the document's unit** (owner, with F12's review): M3 in millimetres, centimetres or
  metres; #8-32 in inches or feet. The operation's own default stays M3.
- **A row nothing names doesn't stay for ever, unless it is the maker's work** (owner, with F12's review). An edit that
  leaves a row of Swarf's own, unedited (figure for figure and source), named by nothing drops it in the same step,
  and undo brings it back (`Rows.Dropped`): the M3 a Hole was first given, its size changed since. An edited row, or one
  of the maker's own, stays until the maker removes it: the document's table, with no node selected, offers "Remove"
  for each row nothing names (`Commands.RemoveRow`).
- **A row's source is true after an edit** (owner, with F12's review). Editing a figure, in the inspector, by the
  `table` tool, or keeping a row as one's own, makes the source say so and from what, "edited; was ISO 273 medium
  clearance; …", in the same step as the edit (`Rows.Marked`). Said once: a row edited again keeps the first account. A
  source the edit gives anew is the maker's words, kept.
- **What is copied carries the rows its nodes name** (owner, with F12's review: a pasted size took its row from the
  app's table, so an M3 opened to 3.6 mm in one document became 3.4 mm pasted into another). Pasting into a document
  that hasn't the row brings it as it was where it was copied (`Rows.Brought`). Where the document has a row of that key
  with other figures, the document's stands, since a size means one thing in a document, and the message after the
  paste says so, naming each figure that differs ("its clearance hole is 3.4 mm here and 3.6 mm in the copy"), with a
  button that keeps the copied figures for the pasted holes as typed (Custom) sizes (`Rows.KeepCopied`). The assistants
  have no paste (they duplicate, within one document), so there is no reply to say it in.
- **The maker's own rows** are kept in the preferences under `tables`, as a document writes its tables
  (`MakersRows`), and every way into Swarf reads them from there: the app, and the command line and the MCP tools on a
  file, from the desktop app's preferences file. So on one machine the same edit writes the same figures, and a tool's
  reply says when a row was copied from the maker's own rows. "Keep as my own row" has its way back beside it, "Forget
  my own row" (the `table` tool's `mine=keep` and `mine=forget`); documents that hold the row keep it.
- **A row's figures are checked against each other** (`TableKind.Doubts`): a clearance hole no wider than the tapping
  hole, or a counterbore or countersink no wider than the clearance hole, is a slip the figures give away (34 typed for
  3.4). The Hole drills as written and warns, `swarf.row-figures`; the inspector says it under the row, and the `table`
  tool in its reply.
- **Swarf's figures were checked one by one** against published tables of the standards their sources name (with F12's
  review), and a test pins each to the value and source it was checked against (`ScrewTableTests`). #4-40's clearance is
  #30, 0.1285 in (the 0.136 in first written is #29, #8-32's tapping drill). The inch counterbores are the head's height
  and 1/64 in, Swarf's own allowance, as the column says, not the head's height exactly. Every inch countersink is ASME
  B18.3's 82° socket flat head, its theoretical sharp diameter, as the source now says (B18.6.3's machine-screw flat
  heads are smaller, and sit just below flush in it). M2's and M2.5's counterbores are ASME B18.3.1M's, 4.4 and 5.4
  mm, and their depths say how they were made, since DIN 974-1's figures couldn't be confirmed there.
- **The export of a driven size** is a switch whose cases hold each row's numbers, which is the "small table".
- **The tolerance is met by Kerf 0.9.0's exporters as they are**, whose deflection is relative to the size of what is
  meshed, not a distance: Swarf gives them the tolerance over the shape's largest size, so no facet stands further off
  than the tolerance. **The cost, kept knowingly** (owner, with F12's review): small features are meshed far finer than
  they need, a Ø3 hole's rim on a 1 m part to about 250 segments, and a large part with small holes makes an STL or a
  3MF five to ten times larger than a tolerance in millimetres would. The guide's export page says so. A request to
  Kerf for a deflection in millimetres is in F12's pull request, for the owner. The export settings are in the
  inspector when no node is selected, and in the tools' `settings`; there is no dialogue before an export, which
  writes the file at once, as before.
  *Changed* (the roadmap's "Export and the slicer", 22 November 2026, conventions.md C27; no change to the file's
  form, so no draft): **the tolerance is a distance now**, met as written. Kerf 0.9.0's mesher takes a deflection in
  millimetres (only its exporters make it relative), so Swarf meshes each body with it at the tolerance and writes STL
  and 3MF itself; the cost above, small features meshed far finer than they need, is gone, without waiting for Kerf.
  **A new document starts at 0.01 mm** (still 15°): a document made before keeps the 0.02 mm it holds, since the
  file says what its exports are made to. The kept files written again hold 0.01 mm where they are made new from the
  examples.
- **`settings` is required**, with `units` and `export` both: a file without them is refused rather than given this
  Swarf's defaults.
- **Which way up** (draft 27, 22 November 2026, the roadmap's "Print checks", conventions.md C29, *proposed*; *changed*
  by its review the same day, from a direction to a face): an optional `"print": {"face": {"select": "faces", "of":
  {"node": "…"}, "steps": […], "expect": {…}}, "seen": [7 numbers], "turn-exports": true}` in `settings` (`seen` *added* with the third review, 23
  November 2026: the part as seen from the face when chosen, conventions.md C29, seven numbers, required with the
  face from draft 27 on: a file with a face and no `seen` is refused, saying so, as draft 27 is this branch's alone). `face` is written and read as any
  selector is (D4 to D6, its four fields): a selector of faces, its `of` the node it was picked on (the graph's result
  then), its steps a rule of the part's own geometry and its `expect` what it selected then; it is found again on the
  printed part as it is now, and the way down is its outward normal, never stored. A face that doesn't select faces of a
  node is refused, as is a missing `turn-exports` or anything else in `print`. Absent means as drawn (−Z down), by the
  format, so it is written only where a face is chosen, and a document never turned is written as before: the kept
  files changed only their draft. It is the part's, so the document's; the printer's figures (its bed, nozzle, thinnest
  wall, overhang limit and longest bridge) are the maker's, preferences (`State.Printer`), never in the file. Setting it
  (Put on the bed, Print as drawn, `print-check face=N`) is an ordinary edit, undoable, and a file reads back byte for
  byte.
- **The Hole's `at`** takes a sketch's points, a point (a vector), or a list of points. Picks on a face are not built:
  a selector gives edges or faces, not points, so a pick there would need a point stored with it, which belongs with
  F7's "near" step; a point typed or worked out serves meanwhile.

*Added* (threads and insert pockets, draft 29 after placement's 28, 22 November 2026, *proposed*):

- **Two more tables**, read as the screw table is (copied in by the edit that first names a row, the document's copy
  read thereafter, a maker's own rows beside Swarf's): **`threads`**, each row `{"major": {"number": 5, "unit": "mm"},
  "pitch": {"number": 0.8, "unit": "mm"}, "source": "…"}` (ISO 261 coarse M2 to M12 and ten fine pitches; ASME B1.1 UNC
  and UNF in inches, the pitch 1/TPI in); and **`inserts`**, `{"diameter": …, "depth": …, "wall": …, "source": "…"}`
  (M2 to M6; M8, M10 and the unified sizes #4-40 to 3/8-16 added 26 November 2026, still in mm). A file writes its tables in the order `screws`, `threads`, `inserts`.
- **The Hole's Kind** gains `threaded` and `insert`. A threaded Hole writes `"thread"` (a row's key, or `custom` with
  `"major"` and `"pitch"`), `"allowance"`, `"thread-extent"` (`whole` or `to-depth`, with `"thread-depth"`), and, where
  not their defaults, `"hand"` (`right`, `left`) and `"lead-in"` (true). An insert's Hole writes `"insert"`. Neither
  writes the screw's `size`, `fit` or figures: **a choice not used decides nothing** (`Operation.Uses`), so a node of
  one kind names no row of another's table. A Hole's `extent` and `depth` are the hole's, as before.
- **`op.thread`**: `{"face": <a selector of one round face>, "thread": "M8", "allowance": …, "extent": "whole" |
  "to-length", "length": …, "hand": …, "chamfer": true}`.
- **Not in the file:** a thread's sleeve (cut once, kept in memory) and the threads a solid holds (a mark on the value,
  for Mirror), both worked out again when the file is read.

*Added* (nut traps, draft 31 after the reference image's 30, 23 November 2026, *proposed*):

- **One more table**, read as the others are: **`nuts`**, each row `{"flats": {"number": 5.5, "unit": "mm"},
  "thickness": …, "thin": …, "clearance": …, "source": "…"}`: a hex nut's width across flats (ISO 4032's nominal), a
  regular nut's thickness (ISO 4032's greatest), a thin nut's (ISO 4035's greatest) and the bolt's clearance hole (ISO
  273 medium, the screw table's figure), M2 to M12. A file writes its tables in the order `screws`, `threads`,
  `inserts`, `nuts`. The row holds its own clearance hole, so a nut trap names one row of one table, as every Hole does:
  the screw table's row of the same size isn't read by it.
- **The Hole's Kind** gains `nut`. A nut trap writes `"nut"` (a row's key), and, where not their defaults,
  `"allowance"` (0.2 mm, as a thread's), `"nut-kind"` (`regular`, `thin`), `"entry"` (`face`, `far`, `side`), `"pocket"`
  (`nut`, `to-depth` with `"pocket-depth"`), `"turn"` (degrees; with `face` or `far`), `"slot-direction"`,
  `"slot-length"` and `"nut-depth"` (with `side`), `"bridging"` (`none`, `sacrificial`, `stepped`) and `"layer"` (with
  bridging). It writes no screw `size`, `fit`, thread or insert (a choice not used decides nothing). Its `extent` and
  `depth` are the bolt's hole's, from the face the hole starts on.
- **Not in the file:** the pocket's tools, worked out again from these when the file is read; a nut trap records no
  thread.

**Touches.** `Graph.cs` (`Tables`, `Settings`), `GraphFile.cs`, `BuiltIn.Holes.cs`, `Holes.cs`, a data file,
`ShapeExport.cs`, the export dialogue. **Conventions:** C22 (holes), C13.

## D19. Integrations

- **Assistant tools, the command line, MCP** (one set of tools, `AssistantTools`): `above` is shorthand (D1); `add`
  says what now uses the new node (D2); `delete` and `move` say every input they changed, and `move` never changes
  one; selectors keep their text and gain the new steps (D5); numbers take the new units (D8); planes and axes are
  written `XY`, `XY + 5 mm`, `Z`, or a selector (D10); choices by name or key, or `@screw` (D15); errors arrive with
  their code, what to try and where (D17). `operations` lists the merged set. The skill and the instructions shared by
  MCP and the chat panel are rewritten in the pull request that changes each. No tool is renamed. One is added, with
  F5: `remember`, the deliberate act of D6's rule 5, so that setting a selector again never accepts a changed
  selection.
- **C# export:** no `Above`; loops start from `from`; selections as D4; the frame, the new selector steps and holes as
  helpers written only when used; millimetres always. The rule stands: it compiles and gives the graph's result,
  checked by the tests over every kept file.
- **`Kerf.Swarf.Show` and the VS Code viewer:** unaffected. The scene file is at version 1 and has no legacy.
- **Kerf:** 0.9.0 breaks nothing in 0.8.0's API and is taken first (F0). The sketch's references need its projected
  geometry. One pull request to Kerf is wanted, and gates only the made-by step (F14): history recorded by extrude,
  revolve, thicken, shell, mirror and the primitives (D5). Request 11 is fixed in 0.9.0; request 12 isn't, so Swarf's
  own check for a sketch with no faces stays. C5 gains the owner's permission of 19 November 2026 in the pull request
  that first uses it.
- **Imports,** which the roadmap brings soon (STEP, STL, SVG, a reference image), have a form waiting, so they can
  be added without a break. An import is a node whose `file` argument is a new argument kind: either
  `{"file": {"path": "parts/motor.step", "hash": "sha256:…", "size": 48213}}`, the path relative to the document
  where it can be, or the content itself, `{"file": {"name": "logo.svg", "hash": "sha256:…", "data": "…"}}`, which is
  the only form the browser can keep and the one that lets a document travel alone. A missing file is the node's
  error. A file whose content no longer matches its hash is read, with a warning on the node saying it has changed
  since it was brought in, until the maker takes the new file (an ordinary edit that records the new hash). An older
  Swarf refuses a file holding one, as it refuses anything it doesn't know.

  *As built (22 November 2026, `import/step-stl-svg-dxf`, draft 23), and what building changed.* The file is a literal
  value of a new kind (`FileValue`, `ValueKind.File`), not a new kind of argument, so every walk of references,
  renames, copies and moves already passes over it rightly: it names no node. Its two forms:
  `{"file": {"name": "motor.step", "path": "parts/motor.step", "hash": "sha256:…", "size": 48213}}` and
  `{"file": {"name": "logo.svg", "hash": "sha256:…", "size": 812, "text": ["<svg …>\r\n", "…"]}}` or `"base64": [ … ]`,
  exactly one of `path`, `text` and `base64`. Changed from the form above:
  - **`"data"` is `"text"` or `"base64"`, each a list of lines.** Text (UTF-8 with no control character but tabs and line
    ends, and no byte-order mark: STEP, SVG, DXF, ASCII STL) is kept one string a line, each with its own line ending, so
    the lines joined are the very bytes, the document stays readable, and a change to the file is a change to its lines
    in a diff. Anything else is base64, 76 characters a line. The file is written with JSON's relaxed escaping, so an SVG
    reads `<svg`, not `\u003Csvg` (a `.swarf` file is never put in HTML, which is all the default escaping guards
    against). Not compressed: compression would make it neither readable nor diffable, and a document holding large
    files should hold them by path.
  - **Sizes.** Kept in the document up to 32 MB (`ImportFiles.MaxEmbedded`), refused beyond (`swarf.import-too-large-to-embed`;
    a document saying its file is larger is refused on reading too);
    a file over 2 MB kept there is said, as making the document that much larger. Where the maker hasn't chosen, a file
    is kept in the document up to 2 MB and by path beyond (`Importing.Brought`); the browser keeps every file in the
    document, and says so. Nothing read is larger than 256 MB (`ImportFiles.MaxBytes`).
  - **The path.** Relative to the document's folder, with forward slashes, wherever the two are on one volume
    (`parts/motor.step`, `../shared/motor.step`), so a folder moved whole keeps its files; absolute (forward slashes)
    where they aren't, or the document hasn't been saved. A Save As into another folder writes each relative path again
    relative to the new folder. On another machine an absolute path is most likely missing: said, as any missing file is,
    with the advice to keep the file in the document so it travels.
  - **Who reads it, and what.** The evaluator never reads a disk (C12): the head that opens a document reads its files
    kept by path (`ImportFiles.Load`, off the UI thread; the app on opening and reloading, the command line and `swarf
    mcp` on each file) and keeps their content with the value, never in the file. A document read but not opened by a
    head says so on the node (`swarf.import-file-not-read`). *Changed by the review* (C28 has it whole): opening reads
    only files inside the document's folder, judged on the real path of the final target (links followed), each an
    ordinary file whose own name is of its kind; a file outside is not read but offered (`swarf.import-file-outside`,
    **Read it**, remembered on the machine for that document, never in it); a network or device path (`//host/…`,
    `\\?\…`) is refused by its text; each distinct file is read once, a document's together at most 512 MB; a
    suppressed node's file isn't read. A file that doesn't parse as its kind is never added or embedded.
  - **Embedded content is checked** against its size and hash as the file is read: one changed by hand, or cut short, is
    refused, saying so, never imported as something else.
  - **The C# export** writes an embedded file's content into the program as base64, in lines of 100 characters, and
    reads one kept by path from that path (relative paths from the folder the program runs in), marked in a comment as a
    file of the machine it was exported on and said in the export's notes; a file that wasn't read is never named. A
    drawing is written as the Kerf calls that build its faces (each a face of a loop and its holes, Kerf's regions of a
    shape's curves and which are kept, or a union), from the same plan the node builds from, so the program needs no
    reader of Swarf's.
  - **Not watched:** a file kept by path is read when the document opens or reloads, not while it is open; and a file kept
    in the document is put back by path only by choosing it again.
  - **Import drawing's Faces from** (`faces`, a choice: `automatic`, `filled`, `paths`; *added by the second review*,
    no change of draft beyond 23): what its faces are made from (C28); a kept form (`imports/svg-every-closed-path`) holds it.
  - **What the file doesn't change** (the third review): a drawing's duplicates dropped, its faces united only where
    they meet and never overlapping, are the import's working, not the file's; the same document gives the new faces.
  - **Embedded text is bounded as it is read:** the lines' length is counted as they are read and the document refused
    past what 32 MB could take (as text, or as base64), before any is decoded.

  *As built (5 December 2026, `feat/freecad-documents`, **draft 39**; conventions.md C28, the owner's ruling of 1
  December 2026):* **A FreeCAD document** is a node of its own operation, `import.freecad` (**Import FreeCAD**), taking
  `.FCStd` (any case), with `file` as every import's and nothing else:

  ```json
  { "id": "1", "operation": "import.freecad",
    "arguments": { "file": { "file": { "name": "plate.FCStd", "hash": "sha256:…", "size": 3071, "base64": ["…"] } } } }
  ```

  What it chooses from the document (the solids FreeCAD shows), how it places them and what it says are the import's
  working, not the file's (C28). Its result is a part, each solid a body named by its FreeCAD label. No migration (D16): a
  draft 38 file is refused, as every other draft is; the kept files were written again with only the draft changed
  (some results by an ulp, as at drafts 36 to 38), and two added: `operations/import.freecad` and
  `imports/freecad-body-and-placed-part`.

  *As built (22 December 2026, `feat/gltf-and-brep`, draft 40 as it stands; conventions.md C28, proposed):* **BREP** is a
  node of its own operation, `import.brep` (**Import BREP**), taking `.brep` and `.brp`, with `file` as every import's and
  nothing else. **glTF** is a kind of file `import.mesh` takes (`.glb`, `.gltf`), with no change to the node's form: its
  `unit` is unused, as a 3MF's is, since glTF is always in metres. Two kept files are added, `imports/brep-plate-filleted`
  and `imports/glb-two-bodies-made-solids`, with `operations/import.brep`.

  *Changed (4 December 2026, `feat/stl-units`, draft 36; conventions.md C28, the owner's ruling of 2 December 2026):*
  `import.mesh`'s `unit` has no default. Every STL import asks it, so a new node holds the answer, `{"choice": "mm"}`
  included; a node without `unit` is an STL whose unit nobody gave, read as millimetres and warned of. A file of
  another draft is refused, as D16 says.

  *As built (23 November 2026, `import/reference-image-and-3mf`, draft 30; conventions.md C28, proposed):*
  - **3MF** is a kind of file `import.mesh` takes (`.3mf`), with no change to the node's form: its `unit` choice stays
    (STL's), unused for a 3MF, which says its own. A 3MF's bodies are the import's working, not the file's.
  - **A reference image** is a node of its own operation, `import.image`, the form the roadmap's reference image was left
    waiting for, so draft 30:

    ```json
    { "id": "zjpeq972w7", "operation": "import.image",
      "arguments": { "file": { "file": { "name": "bracket photo.png", "hash": "sha256:…", "size": 994, "base64": ["…"] } },
                     "x": { "number": 5, "unit": "mm" }, "y": { "number": -2, "unit": "mm" },
                     "turn": { "number": 10, "unit": "deg" }, "scale": { "choice": "points" },
                     "from-x": { "number": 5 }, "from-y": { "number": 10 }, "to-x": { "number": 35 }, "to-y": { "number": 10 },
                     "distance": { "number": 15, "unit": "mm" }, "opacity": { "number": 0.4 } } }
    ```

    `file` as every import's; `plane` as a Sketch's (D10, left out here as it is XY, the default); `scale` a choice (D15) of `unscaled` (the default),
    `points` and `width`; the two points (`from-x`, `from-y`, `to-x`, `to-y`) are plain numbers, **the picture's own
    pixels as it is shown upright** (its EXIF orientation applied: a phone's portrait photograph stored on its side is
    counted standing, as a paint program shows it), from its top left, written only with `points`; `distance` a length,
    written only with `points` and **only once given: it has no default**, so a file of two points and no distance is a
    picture not yet scaled, and reads back so; `width` a length, only with `width`; `opacity` a plain number from 0 to 1.
    What was asked is what is kept: the scale it gives is worked out, never stored. The kept forms
    `imports/reference-image-scaled` and `imports/3mf-two-bodies-made-solids` hold them.
  - **D20's "the graph's result is its last top-level node" is changed for it, and so is every block's result:** a
    reference image **hands nothing on**, by the one rule a node off with nothing to hand on follows (D2, "Suppress";
    `HandingOn.HandsNothingOn`, declared by the node's kind, `Operation.HandsNothingOn`): passed over as the graph's
    result, a block's (a group's, a list's items, a loop's, a branch's, a function's), a group's shape and members, so a
    picture brought in anywhere leaves the model, its exports and its C# what they were (no change to the file's form).

## D20. Considered, and left alone

- **Graph and Node.** The gap report finds "Graph" an odd word for a list. The owner chose both words on 17 November
  and the rename was done at real cost. They stay one word each, everywhere. What a maker reads isn't in the file, so
  the vocabulary pass before 1.0 can test them on newcomers without a format change.
- **The graph's result is its last top-level node** (`ShapeExport.cs:59`). An explicit list of outputs can be added
  later without breaking a file. *Changed* (23 November 2026, D19's reference image): passing over a node that hands
  nothing on (off with nothing, or a reference image).
- **Functions live in their file.** A shared library needs imports, which can be added.
- **The tools' selector text** keeps Kerf's spelling, which is also the export's.
- **Assemblies** (before 1.0) add operations and values; nothing here needs to change for them.

## Worked cases

Each is walked through the rules above. Names are as the graph would show them.

1. **A Number between a Box and its Fillet.** `plate`, `fillet1` (of plate). Add a Number after plate. It has no
   base (D2.5): nothing changes. `fillet1` is no longer directly after plate, so its row names its input, "plate".
   Today the Fillet would be handed a number.
2. **A hole put into a chain.** `plate`, `fillet1` (of plate). Select plate, add a Cylinder: no base, nothing
   changes. Select the cylinder, add Cut. Its tool is the cylinder (D2.1). Its target is the nearest solid above the
   tool not on the tool's chain: the chain is just the cylinder, so it's plate (D2.2). Cut's base is its target, so
   it takes plate's place below (D2.3): `fillet1` is now of `cut1`. Said: "1 input now uses cut1: fillet1."
3. **Deleting that Cut.** `fillet1` uses it, so it is asked: "fillet1 will round plate instead." Its plain users take
   its base, the target, not its lead, the tool. Afterwards: "nothing uses cylinder1." `fillet1`'s `expect` will
   probably warn, since the hole's rim has gone: loud.
4. **A Fillet added early, under a sketch on a face.** `plate`; `boss`, a Sketch whose plane is plate's top face;
   `part`, an Extrude of boss joined to target plate. Select plate, add Fillet. It is of plate, and that is its base.
   Below it, every plain reference to plate changes: the `of` in boss's plane, and part's target. Said: "2 inputs now
   use fillet1: boss's plane, part's target." The boss is drawn on the filleted plate and joined to it. (Under the
   first draft's "first node below that continues plate", part would have gone on joining the unfilleted plate.)
5. **A Fillet on the tool.** `plate`, `cylinder1`, `cut1` (target plate, tool cylinder1). Select the cylinder, add
   Fillet: of cylinder1, base cylinder1. `cut1`'s tool becomes `fillet1`; its target, plate, isn't touched.
6. **Two branches off one plate, on purpose.** `plate`; `fillet1` (of plate); far below, `mirror1` (shape plate), the
   maker having gone back to the plain plate. Select plate, add Chamfer. Both change: "2 inputs now use chamfer1:
   fillet1, mirror1." That is what a timeline means, and it is said by name; to keep `mirror1` on the plain plate
   the maker puts that one back from the message. A rule that changed only the first would have been right here and
   wrong in case 4, where nothing says which use is "the chain".
7. **A target the tool refers to.** `plate`; `boss`, a Sketch on plate's face; `post`, an Extrude of boss making a
   new solid; add Join after post. The tool is post. Post's chain is post alone (a new solid has no base), so plate
   isn't left out, and it is the target. Likewise a cylinder whose height is `plate.height * 2`: it refers to plate
   but isn't made from it. A moved cylinder is different: `cylinder1`, `moved1` (shape cylinder1), then Cut: the
   chain is moved1 and cylinder1, both left out, and the target is the plate above them.
8. **A new Fillet before its edges are picked.** Add Fillet after `cut1` from the palette. Its selector is of cut1
   with no rule (D7), so its base is cut1 and it takes cut1's place below at once. Until edges are picked it gives
   cut1's solid unchanged, with its warning; the nodes below work on that and show what they showed. Pick two edges:
   the selector gets its rule and its `expect`, and the fillet appears, here and in everything below.
9. **The first node of a block.** In an empty group, add Fillet: the search for a lead walks outwards, to the nearest
   solid above the group. In a loop's body, the lead is the loop itself, meaning its running result, and later nodes
   in the body that worked on the running result now work on the fillet. In a function's body, it is the function's
   first input, if that is a solid.
10. **Splicing.** `cylinder1`, `plate`, `cut1` (target plate, tool cylinder1), `fillet1` (of cut1). Shift-drag fillet1
    above cut1. Out: nothing uses fillet1, so
    nothing to hand on. In: its base becomes plate, the node before its new place, and it takes plate's place below:
    `cut1`'s target becomes fillet1. Asked first: "fillet1 will round plate; cut1 will cut from fillet1."
11. **A made-by selector when a step is added.** `cut1`; `fillet1`, whose edges are `edges(@cut1: .MadeBy(@cut1))`.
    Add a Chamfer after cut1. `fillet1`'s `of` becomes chamfer1; the step still names cut1 (D2.3). Now the node named
    isn't the selector's own shape, so it is an error: "Swarf can't yet follow cut1's edges through the later steps."
    The maker picks again, or moves the chamfer below. Never a quiet change of which edges.
12. **Duplicating a loop.** A Repeat named `holes` whose body has `hole` (a Cut of the running result) using the
    loop's variable. The copy is `holes2`; its body's references to its owner and to the variable point to the copy;
    `hole`, which shares the names around the loop, becomes `hole2`. The copy's From is what the original's is.
13. **An inch document.** The document's unit is `in`. Typing `2` into a Box's length stores `2 in`. Typing
    `width + 0.5` where width is a length stores `width + 0.5 in`. Switching the document to `mm` changes the labels
    on results and what the next bare number means; both stored numbers stay in inches.

## Faults found on the way, outside the format

For the groundwork, not this window: Fix's empty optional "at" says "Needs an offset." and calls a point an offset;
the palette's Symmetric offers constraint nodes as points; the desktop saves no theme, no recent files and no
autosave. The inspector's "A selector" and "Unknown selector" faults go with D4 and D9.

## The work

Nineteen pull requests in Swarf (V1 added with the review of F7), a soak and F9b before the freeze (added
on 21 November 2026), and one in Kerf, each on a branch from `main`, each mergeable on its own, none
stacked. Each updates the examples, the kept files (by regenerating), the guide's pages, the tools and conventions.md
for what it changes, and raises `draft`. "Beside" names pull requests that may be open at the same time and says who
rebases; anything not named there waits.

| # | Pull request | Decisions | Lane | Owns (chiefly) | After | Beside | Size | Done |
|---|---|---|---|---|---|---|---|---|
| F0 | **Take Kerf 0.9.0** | | Core | `Directory.Packages.props`, kerf-requests.md | | P0 | S | #161 |
| P0 | **Split the four large files** into partials along their existing regions, with no change in behaviour: `GraphPanel` (`.Push`, `.Naming`, `.Header`), `MainView` (`.Commands`, `.Files`, `.Messages`), `Inspector` (a static `Editors`, `.Sources`, `.Selectors`, `Fluent` its own file), `SketchMode` (its records, and `SketchCommands` by its regions) | | Shell | those four files | | F0 | S | #148 |
| F1 | **File groundwork**: format 4 and `draft`; strict reading; versions to 1; choices by key; `parameter` as an object; `settings`; the kept-files test, its tolerances and its rewrite switch; `tests/files/4` | D15 (keys), D16 | Core | `GraphFile.cs`, `Operation.cs`, choice definitions and comparisons across `BuiltIn*.cs`, `tests/files` | F0, P0 | alone | M | #149 |
| F2 | **Names**: every rename in D14 that isn't a merge (ids, kinds, display names, parameter names, `TakesAbove` to `Lead`), mechanically; conventions.md's glossary | D14 | all | everything, briefly | F1 | alone | M | #156 |
| F3a | **Inputs by id**: `Above` out of the model, the evaluator, the file and the export; From on flow nodes. Rails, runs and moves keep working by reading "refers to the node before" where they read `Above` (`Moves.TakesAbove`, `GraphPanel.cs:240-256`); Shift-move keeps today's effect on those references until F4. Add fills the lead from the node before and changes nothing else, but for `AddForSelection`'s one node; delete leaves its users' inputs missing, loudly | D1, D3 | Core | `Graph.cs`, `Evaluator.cs` (`Resolve`, `Seed`, `RunFlow`), `Flow.cs`, `GraphFile.cs` (arguments), `CSharpExport.cs`, `SketchNodes.cs:767`, `Tree.cs`, `Moves.cs` (`TakesAbove`, `HasAbove`), `References.cs`, `Relations.cs`, `Selectors.cs`, `ArgumentText.cs` (`above`), `Inspector.Sources`, examples | F2 | F6, F8 (they rebase) | L | #159 |
| F6 | **Numbers and vectors**: units stored, the document's unit, no bare numbers, the decimal comma, vectors as three expressions, points for sketch positions, any argument as a function input's default | D8, D9 | Core | `Expressions.cs`, `BuiltIn.Expressions.cs`, `ArgumentText.cs` (numbers), `Editors` (number, vector), `GraphFile.cs` (literals, defaults), `Graph.cs` (`Literal`) | F2 | F3a, F8 | M | #158 |
| F8 | **Errors as data**: the structure, causes, `Explain`, Kerf's shapes carried through, the hard cases | D17 | Core | `Value.cs` (errors), `Explain.cs`, `Evaluator.cs` (`Arguments`, `Safely`), `AssistantTools.Check` and `Describe`, `NodeText` | F2 | F3a, F6 | M | #157 |
| F3b | **Add, delete, duplicate**: the base; D2's add rules, with the timeline; the Boolean defaults and Swap; delete asked, handing on; duplicate; what is said | D2 (add, delete, duplicate), D13 (Booleans) | Core | `Operation.cs` and `BuiltIn*.cs` (the base), `Commands.cs`, `MainView.Messages`, `AssistantTools` (`Add`, `Delete`) | F3a | S1; F6 and F8 if still open | L | #164 |
| S1 | **The sketch's solve from its nodes**, not through the text; no format change | D11 (prep) | Sketching | `Sketching/*.cs` | F3a (which edits `SketchNodes.cs:767`) | F3b | M | #163 |
| F4 | **Moves on dependencies**: plain move, splice in place of the kept Relink, rails as a picture; paste | D2 (move, paste) | Shell | `Moves.cs`, `Relations.cs`, `GraphPanel.Push`, `MainView.Messages` | F3b | F9 | M | #168 |
| F9 | **Planes and axes**: the kinds, the operations, the conversions, the frame; Rotate, Mirror, Split, Draft, Pattern round a circle and Place converted; Place merged | D10, D12 (Place) | Core | `Value.cs` (kinds), `BuiltIn.Planes.cs`, `BuiltIn.Patterns.cs`, `BuiltIn.Shaping.cs`, Rotate, Place, a plane and an axis editor | F6, F3b | F4 | L | #167 |
| F5 | **Selectors**: the argument; selections carry their shape; Fillet, Chamfer, Shell and Draft lose `shape`; steps as data (the four there are, with axes from F9), each field a maker might drive an argument (`take` is; an axis is in the file, and for now only X, Y or Z written in is accepted); `expect` required, `unset`, and a selector with no rule; what a selector is owed, and filling it (D6's rules 1 to 8), in a loop from its last pass; the tool `remember`; what any edit leaves unused is said (D2.4) | D2 (rule 4, for every edit), D4, D5 (form), D6 (never absent; remembering), D7 (no rule) | Core | `Selection/*.cs`, `Selectors.cs`, `Value.cs` (selections), `Evaluator.cs` (`Arguments`, `Resolve`), `BuiltIn.cs` (features, selectors), `Inspector.Selectors`, `AssistantTools` (selector text) | F9, F8, F3b | F4, if still open | L | #176 |
| F7 | **Rules and remembering**: the steps of, chain and near; `expect` by element (`elements` and the shape's box, `shape`, beside F5's `count`, `types` and `frame`; `box` only beyond 64), checked against the shape as it is now; **a function's reference case**, settled before F13 freezes the format (D6: the defaults where every input has one, else the first call in reading order; F5 pays a body's selector the other way round, from the first call, or the defaults where nothing calls it, `Tree.PreviewCall`'s choice, and what that leaves is loud); **a step's axis taken from a node** (an argument in the file since F5, refused until now); the old selection's marks; suggestions in place of defaults | D5 (three steps, an axis from a node), D6, D7 | Viewer | `Selection/*.cs`, `Fingerprint.cs`, `Commands.DefaultArgument`, `Shown.cs`, the selector editor and wizard | F5, F6 | F10 (F7 owns `Selection/`, F10 the operations) | L | #182 |
| F10 | **Operations**: `OutputFollows`; Extrude, Move, Join, Cut, Intersect and Offset merged; primitives' Origin and diameters; the empty intersection | D12, D13 | Core | `BuiltIn.cs` (primitives, Booleans, Extrude, Move), `BuiltIn.Sketch.cs`, `BuiltIn.Program.cs`, `Flow.ShapeOf`, the export's typing | F5, F9 | F7 | L | #181 |
| F11 | **What a Sketch takes**: `plane`, references, `origin`, empty; sketch mode on the sketch's plane. **The name `origin` must be settled here:** the primitives' `origin` (Base, Centre) is where a solid sits, and a sketch's `origin` will be a point; F10's reviewer noted the one word would then name two ideas (D14), and the owner left the primitives' as it is until this pull request decides. *As built:* the primitives' choice is Align (D13); Text's `plane` too (D12); references to model edges were left for a pull request of their own, before F13 (D11's as built) | D11 | Sketching | `Sketching/*.cs`, `BuiltIn.Sketch.cs` (the Sketch operation), `SketchMode` partials, `Starters.cs` | S1, F10 (which owns `BuiltIn.Sketch.cs` until it merges) | F12 | L | #184 |
| F11b | **Model edges**: `geometry.model-edge` in a sketch, `of` a selector of one model edge with `expect`, projected onto the sketch's plane by Kerf.Sketching as fixed reference geometry, loud when the edge goes. A node kind added; nothing stored now changes. *As built:* draft 13; renamed from "reference" before the format froze (D14); a line's ends named by its direction; the drawing and its model edges stored as one snapshot through one writer, a maker never stuck; the sketch following its model edges step by step, as it follows a drag, the export the same at any values; with it the model behind the sketch in sketch mode and the Model edge tool (D11's as built) | D11 (model edges) | Sketching | `Sketching/*.cs` (`SketchInput`, a kind, `SketchFollow`), `SketchNodes`, the export, kept files under `problems/` | F11 | F12 | M | merged locally, 21 November 2026 (`format-4/references-to-edges`, draft 13) |
| F12 | **Holes, tables and driven choices**: Choice nodes and choices by reference; Hole's `at`, `target` and `size`; the document's tables, the app's and the maker's; export settings | D15 (driven), D18 | Shell | `BuiltIn.Holes.cs`, `Holes.cs`, `Graph.cs` (`Tables`, `Settings`), `GraphFile.cs` (tables), `Evaluator.cs:592`, a data file, `ShapeExport.cs`, the export dialogue | F10 | F11 | L | merged locally, 21 November 2026 (`format-4/holes-tables-choices`, draft 12) |
| Soak | **A soak, before the freeze**: every example and tutorial put through ordinary parameter changes, counting the selector warnings and the sketch-following warnings each gives, so the rules are judged on real parts before F13 fixes the format | D6, D11 | all | none: what it finds is mended by the pull request that owns the files | F11b, F12, V1 | anything | S | merged locally, 21 November 2026 (`test/soak-before-freeze`; what it found mended by `fix/model-edges-after-the-soak` and `fix/operations-after-the-soak`) |
| F9b | **A Revolve's axis on a tilted plane**: a new Revolve's axis is its sketch plane's own vertical, but on a plane at a slant that vertical is no standard axis, and the file can't write it (`axis.through` takes X, Y or Z; the sketch's own axes, `{"sketch": "y"}`, have room in the file and aren't built), so there it stays Z and warns `swarf.axis-slant`. A form for it, or a decision to leave it so, before F13. *As built:* the form, `{"sketch": "y"}` and `{"sketch": "x"}`, the sketch's vertical and horizontal, worked out when the node runs; the Revolve's default; the add rule and `swarf.axis-slant` gone (D10's as built) | D10, D13 | Core | the axis's file form, `Planes.OwnVertical` | F9 | the soak | S | merged locally, 21 November 2026 (`format-4/a-sketchs-own-axes`, draft 14) |
| F13 | **Close the window**: `draft` removed; `tests/files/4` fixed as the first kept set; the promise written into C13; the skill, assistants.md, the guide's reference and the changelog swept; the export run over every kept file | D16, D19 | Shell | docs, `skills/`, `site/`, `CHANGELOG.md` | F7, F11, F12 | | M | to do; not while GitHub is unavailable |
| K1 | **In Kerf:** history recorded by extrude, revolve, thicken, shell, mirror and the primitives; `Select.New` on a shape with no record fails, not throws | D5 | Kerf | Kerf.Modeling | | anything | S–M | Kerf #88, in Kerf 0.9.0 |
| I1 | **Imports** (the roadmap's phase 3): the file argument as D19 has it, as built (`"text"` and `"base64"` lines, sizes, paths relative to the document); Import STEP, Import mesh (STL, a new kind of value, the mesh), Import drawing (SVG and DXF, Swarf's own readers), Mesh to solid | D19 | Core | `Imports/*.cs`, `BuiltIn.Imports.cs`, `GraphFile.cs` (the file), `Value.cs`, `FileValue.cs`, `MeshValue.cs` | | may land after F13: a new kind of argument is an addition | L | merged locally, 22 November 2026 (`import/step-stl-svg-dxf`, draft 23); 3MF and the reference image, `import/reference-image-and-3mf`, draft 30 (23 November 2026) |
| F14 | **The made-by step**, of the selector's own shape. The node it names is an argument every traversal already reaches (rename, delete, duplicate, paste, moves); the one that must leave it alone, a step taking another's place (D2.3), does so for any step that says it names a maker (`SelectorStep.Maker`, in and tested since F5). *As built:* draft 15, after F9b's 14; `Select.Last`; the rule finder offers it first; D5's "as built in F14" | D5 | Viewer | `Selection/*.cs` | F7, K1 released | may land after F13: a new step is an addition, and its file form is fixed here | M | merged locally, 21 November 2026 (`format-4/made-by`, draft 15) |
| V1 | **The view goes straight to picking** (D7's second bullet): a node added with a selector that has no rule puts the view in picking for that input, the operation's rules offered beside it with what each would select; nothing in the file changes | D7 | Viewer | `ModelView`, the picks panel, `Inspector.Selectors` | F7 | may land after F13: no change to the file | S–M | merged locally, 21 November 2026 (`view/straight-to-picking`) |
| F15 | **Suppress** (the roadmap's phase 3): a node switched off without being deleted, `"suppressed": true`; what uses it handed what a delete would hand it, by one rule (`HandingOn`), and what that would leave with nothing off with it, worked out and never stored; off the evaluator's third outcome; said in the rows, the view's bar, every export, `check` and the tools; nothing remembered through it. *As built:* draft 21, after integration's 19 and the sketch lane's 20 (D2's "Suppress") | D2 (suppress) | Core | `HandingOn.cs`, `Evaluator.cs` (`OffValue`), `GraphFile.cs`, `Suppressing.cs`, the C# export | F14 | the lanes of drafts 16 and 17, whose files it leaves alone | M | built locally, 22 November 2026 (`format-4/suppress-a-node`, draft 21) |

The order in short: F0 with P0; F1; F2; then F3a with F6 and F8 beside it; then F3b with S1; then F4 with F9; then F5;
then F7 with F10; then F11 with F12; then F11b; then the soak and F9b; then F13. F14 follows Kerf; V1 follows F7, and
changes no file. *As of 22 November 2026* every row is done but F13, and the file is at draft 24 (patterns and
mirrors about anything's; draft 15 was F14's, 16 phase 3's feature depth, 19 the Hole's Ends become its Extent, the
rest the lanes of phases 2 and 3 the roadmap's "Where it stands" lists); the print checks' branch takes draft 27 for
`settings.print` (D18's "Which way up", below), 25 and 26 being other open lanes'; threads and insert pockets take draft 29 for D18's `threads` and `inserts` tables (merged 23 November 2026), and the reference image draft 30 after them for `import.image` (D19); nut traps draft 31 for D18's `nuts` table and the Hole's `nut` kind, and a sketch's Faces from (`faces` on `sketch.drawn`, D11's as built) draft 32 after them; a pattern's Meant to overlap (`overlap`, D10's as built) draft 33; an item kept as a copy (`"copy": "id"`, what it is a copy of; D2's "Kept as a copy") draft 34; every pass and call remembering its own case (`"cases"`, D6 as changed on 3 December 2026) draft 35; an STL's unit given only where chosen (`unit` on `import.mesh` with no default, D19's as changed on 4 December 2026) draft 36; a sketch's own axes named by its constraints and dimensions (`{"sketch": "x"}` and `{"sketch": "y"}` there, D11's as built, pick by keys piece D) draft 37; a line pattern's driven spacing and its step (D11's as built) draft 38; a FreeCAD document's import (`import.freecad`, D19's as built) draft 39. F11b, F12, V1,
the soak, F9b and F14 are merged only on `integration/offline` (GitHub being unavailable since 20 November), and go up
as pull requests, in the order merged, when it is back (the roadmap's "Where it stands"). F13 is not to be done while
GitHub is unavailable, as the freeze fixes the kept files, which must first pass on every platform; before it, the
owner's answers to the questions that would change the file: whether D5's made-by step as built, of the selector's own node only, is what should be frozen (*answered*, owner, 6
December 2026, conventions.md's triage, choice 1 (c): as built, but the freeze waits until S-3 and S-20 are built, C14). At
most three are open at once, and the Core lane (F1, F2, F3a, F3b, F9, F5, F10) was the critical path. Nothing waits on
Kerf now: K1 is in Kerf 0.9.0. Lanes not named in a row are free for work outside this document (the desktop's safety
nets, the palette, the view's grid and origin), which after P0 touches none of the files owned above except
`MainView.Messages`.

## Conventions this changes, for the owner

| Convention | Change |
|---|---|
| C5 | Kerf may be changed by pull request where Swarf needs it (owner, 19 November 2026); requests stay the usual route |
| C7 | "The row above is part of the structure" is reversed: inputs are references by id; the node above is a default and a display (D1) |
| C8 | Flow nodes take From; a group's id and kind are Group; Repeat's id; a function input's default is any argument; any top-level value node can be a parameter (D3, D9, D14, D15) |
| C9 | Selections in the export; helpers for the frame and the new steps; a driven choice as a switch; a sketch's own axis worked out from its plane (D4, D5, D10, D15) |
| C10 | Planes and axes built, an axis that may be a sketch's own (F9b); numbers stored with their typed unit, never bare; vectors are three expressions; errors and warnings are data; the kind Curve (D8, D9, D10, D14, D17) |
| C11 | Lead replaces "takes the row above", and the base is new; `OutputFollows`; choices by key, and driven; versions back to 1 (D1, D12, D15, D16) |
| C13 | Format 4, read strictly; settings and tables in the document; the promise from 1.0 and the kept files; `{"sketch": "y"}` and `{"sketch": "x"}` (D10, D16, D18) |
| C14 | A selector is an argument and its selection knows its shape; steps are Swarf's, as data, with four new rules; `expect` by element (what each is: a point on it, its size, its measure and which ways it faces), checked against the shape as it is now in every frame that explains the change, loud where those disagree, at the pass it was remembered at in a loop, and never absent; no selection chosen for the maker (D4 to D7) |
| C15, and the rule on asking first | Adding a step is said, with what now uses it, not asked; deleting or splicing what others use is asked (D2) |
| C20 | A Sketch takes a plane, holds references, has an origin, starts empty; its id; the solve from nodes; shapes no longer "drawn centred on the origin, then moved"; one frame for a face, Swarf's (D10, D11, D13) |
| C21 | The tools' shorthand `above`; `move` never changes an input; structured errors; units (D19) |
| C22 | Target for Booleans too; Join; one Extrude; a Hole's size a key into the document's table; a Revolve turns about its sketch's vertical by default (D10, D12, D14, D18) |

Six of these reverse something the owner chose, and are worth a look before F3a starts: the node above as structure
(C7, deliberate when written); re-linking moves becoming splices (18 November); primitives no longer centred as
Kerf's are; "both ways" no longer build123d's; a new sketch no longer starting as a rectangle (18 November); and
`value.object` and `sketch.constrained` renamed.
