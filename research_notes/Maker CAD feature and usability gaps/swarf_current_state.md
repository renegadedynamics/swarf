# Swarf as built: audit notes, 19 November 2026

Read-only audit of `/Users/jon/source/swarf` for the maker-CAD gap analysis. Nothing was built or run; everything
below was read from source unless marked otherwise.

**Marks used:** `[code]` verified by reading the code cited; `[docs]` read only in a document; `[unrun]` a conclusion
drawn from reading code that I did not confirm by running it.

**Checkout:** the working tree is on branch `plan/picking-and-seeing` at `66747cf` ("A plan for picking and seeing"),
not `viewer/dark-colours` as the brief said; `viewer/dark-colours` is already merged (`cfa34f7`, #136). The tree was
clean when the audit began, and everything below describes commit `66747cf`. **While the audit ran, someone else
switched the checkout to a new branch, `viewer/section-box`, with uncommitted changes** to
`src/Kerf.Swarf.Viewer/Drawing/Renderer.cs`, `SectionPlane.cs` and `ViewerSession.cs`, and later
`App/MainView.cs`, `App/Views/ModelView.cs` and `State/AppState.cs` (up to six clip planes and several section
handles: the section box of docs/picking-and-seeing.md being built). I did not make, read in full or rely on those
changes; line numbers cited for those files are from `66747cf` and will have moved. Local tags: `v0.1.0-rc.1`, `v0.1.0-rc.2` only. Packages:
Kerf.Modeling 0.8.0, Kerf.Sketching 0.8.0, Avalonia 12.1.6, Velopack 1.2.161, Anthropic 13.8.0
(`Directory.Packages.props`). About 29,000 lines of C# in `src`, 510 tests (399 Fact, 34 Theory, 77 Avalonia
headless) in `tests`.

---

## 1. The operation registry

Registry: `src/Kerf.Swarf.Core/Operations/Registry.cs` (ids unique, at most one parameter "takes the node above").
The list is `BuiltIn.All` (`src/Kerf.Swarf.Core/Operations/BuiltIn.cs:20-24`). Every operation has `Id`,
`DisplayName`, `Category`, `Icon`, `NameStem`, typed `Parameters`, `Output`, `Evaluate` and a C# `Export`
(`Operation.cs:132-178`). Units: lengths in mm, angles in degrees, plain numbers; nothing else (`Values/Value.cs:9-15`).

Counts `[code]`: 55 operations a maker adds outside a sketch, 25 that live only inside a Sketch node (4 geometry, 13
constraints, 8 dimensions), 29 inline-only expression operations. Plus the graph's own functions (`fn.*`) and five
"starter sketch" palette items, which are not operations.

"↑" marks the parameter that takes the node above by default. Defaults in brackets.

### Values (`BuiltIn.cs:48-82`, `BuiltIn.Program.cs:23-37`)

| Id | Name | Parameters | Does |
|---|---|---|---|
| `value.number` | Number | value: number, any unit [10 mm]; accepts an expression | A named number; can be flagged "a parameter of the graph" if top level |
| `value.boolean` | Yes or no | value: yes/no or a condition expression [yes] | A named condition |
| `value.vector` | Offset | x, y, z: lengths [0], each accepts an expression | A vector of three lengths |

### Primitives, all centred on the origin (`BuiltIn.cs:86-177`)

| Id | Name | Parameters | Notes |
|---|---|---|---|
| `part.box` | Box | length X [10], width Y [10], height Z [10], each > 0 | |
| `part.cylinder` | Cylinder | radius [5], height [10] | Radius, not diameter; along Z |
| `part.sphere` | Sphere | radius [5] | |
| `part.cone` | Cone | bottom radius [10], top radius [0, ≥ 0], height [20] | Frustum when top > 0 |
| `part.torus` | Torus | major [20], minor [4] | Error if minor ≥ major |
| `part.wedge` | Wedge | length [40], width [10], height [20], top length [0] | Ramp |

### Placing (`BuiltIn.cs:181-217`)

| Id | Name | Parameters | Notes |
|---|---|---|---|
| `op.move` | Move | shape ↑, offset: vector [(10,0,0)] | The offset box takes three plain numbers only (no expression; see section 3) |
| `op.rotate` | Rotate | shape ↑, axis: X/Y/Z [Z], angle [90°] | Only about a principal axis **through the origin** |

### Booleans (`BuiltIn.cs:221-279, 365-372`, `BuiltIn.Program.cs:117-155`)

| Id | Name | Parameters | Notes |
|---|---|---|---|
| `op.union` | Union | shape ↑, tool | Warns if the result is more separate solids than before |
| `op.cut` | Cut | shape ↑, tool | Warns if nothing was cut; **error** `swarf.empty-cut` if nothing is left |
| `op.intersect` | Intersect | shape ↑, tool | Warns if empty |
| `op.union-all` | Union all | shape ↑, tools: list | Folds a list of solids |
| `op.cut-all` | Cut all | shape ↑, tools: list | No "Intersect all" |

### Features

| Id | Name | Parameters | Notes |
|---|---|---|---|
| `op.fillet` | Fillet | shape ↑, edges (selector), radius [1] | One constant radius for all edges (`BuiltIn.cs:376-392`) |
| `op.chamfer` | Chamfer | shape ↑, edges, length [1] | Equal-distance only; no two-distance or distance-angle (`:394-413`) |
| `op.shell` | Shell | shape ↑, openings: faces [top], thickness [2], walls: Inside/Outside [Inside] | Uniform wall (`:419-436`) |
| `op.extrude` | Extrude | faces ↑, distance [5, signed], result: New solid/Join/Cut/Intersect, target | Extrudes picked faces along their normals (`:438-460`) |
| `op.extrude-sketch` | Extrude sketch | sketch ↑, distance [10, signed], both ways [no], result, target | Blind only: no to-face, through-all, taper or start offset (`BuiltIn.Sketch.cs:362-395`) |
| `op.revolve` | Revolve | sketch ↑, axis X/Y/Z [Z], angle [360°, 0–360], result, target | Axis through the origin only (`:456-477`) |
| `op.loft` | Loft | sections: list of sketches ↑, ruled [no], result, target | No guide rails; sections must have equal hole counts (`:401-454`) |
| `op.sweep` | Sweep | path ↑ (outline, edges or a sketch's open curves), sketch, profile: At the start/Where it is, turn with the path (Frenet) [no], corners: Transformed/Round/Right, result, target | No twist or scale (`BuiltIn.Sweep.cs:40-114`) |
| `op.hole` | Hole | points: sketch ↑, shape (auto-filled from the sketch's face), kind: Plain/Counterbored/Countersunk, size: M3/M4/M5/M6/M8/Custom, diameter [3.4], head diameter [6.5], counterbore depth [3.4], countersink angle [90°], ends: Through/To a depth, depth [10] | Clearance holes only (ISO 273 normal). No tapped/threaded, no fit classes, no M2/M2.5/M10+, no imperial, no heat-set insert sizes (`BuiltIn.Holes.cs`, `Holes.cs:20-29`) |
| `op.draft` | Draft | shape ↑, faces [the middle group along Z], angle [3°, ±89], neutral plane XY/XZ/YZ, offset [0] | Flat, cylindrical, conical faces only (`BuiltIn.Shaping.cs:25-70`) |
| `op.thicken` | Thicken | faces or sketch ↑, thickness [2], direction Out/In/Both ways, result, target | (`:76-124`) Known Kerf bug: inwards past a centre is quietly wrong (kerf-requests.md #11) |
| `op.split` | Split | shape ↑, plane XY/XZ/YZ, offset [0], keep Top/Bottom/Both | Axis-aligned planes only; no split by face or surface (`:130-157`) |

"Result/target" is C22's combining (`BuiltIn.cs:284-355`): New solid, Join, Cut, Intersect. A new node picks Join and
fills the target when it can trace the faces or sketch back to a solid (`State/Commands.cs:234-262`).

### Patterns (`BuiltIn.Patterns.cs`)

| Id | Name | Parameters | Notes |
|---|---|---|---|
| `op.mirror` | Mirror | shape ↑, plane YZ/XZ/XY [YZ], offset [0], result [Join], target | Whole solids only; principal planes only |
| `op.pattern-line` | Pattern in a line | shape ↑, step: vector [(10,0,0)], count [3, 1–1000], result, target | Whole solids; a grid is a pattern of a pattern |
| `op.pattern-circle` | Pattern round a circle | shape ↑, count [6], axis X/Y/Z [Z], angle [360°], result, target | Axis through the origin only |

### Selectors (`BuiltIn.cs:462-548`, `Selection/SelectorSteps.cs`)

| Id | Name | Parameters |
|---|---|---|
| `select.edges` | Edges | shape ↑ (solid or sketch), steps: text, fingerprint: text |
| `select.faces` | Faces | same |

Steps are Kerf's selector text. The vocabulary is small `[code]` (`SelectorSteps.cs:84-114`, described in
`State/Selectors.cs:88-107`): by geometry type (`OfGeomType`: straight, circles, flat…), `ParallelTo(axis)`,
`GroupBy(Axis)[n]`, `GroupBy(Length|Area|Radius)[n]`, and the last resort `Numbered(…)` (warns). No "edges of this
face", no position or distance filter, no tangent chain, no "made by node X".

### Sketches and outlines (`BuiltIn.Sketch.cs`, `BuiltIn.Sweep.cs:19-33`)

| Id | Name | Parameters | Notes |
|---|---|---|---|
| `sketch.constrained` | Sketch | none; one block of geometry, constraint, dimension and Number nodes | Solved by Kerf.Sketching (section 2) |
| `sketch.text` | Text | text ["Swarf"], size [10], font ["Liberation Sans"], style Regular/Bold/Italic/Bold italic, across Left/Center/Right, down Bottom/Center/Top | Flat text only; not constrained; no text on a path or wrapped on a curved face |
| `sketch.union` / `sketch.cut` / `sketch.intersect` | Sketch union / cut / intersection | sketch ↑, tool | 2D Booleans; refuse sketches with points or open curves |
| `sketch.move` | Move sketch | sketch ↑, offset vector | No sketch rotate, scale or mirror operation |
| `sketch.offset` | Offset sketch | sketch ↑, distance [2, signed] | Whole sketch; rounds outside corners |
| `sketch.round-corners` | Round corners | sketch ↑, radius [2] | **Every** corner, one radius |
| `sketch.place` | Place on a plane | sketch ↑, plane XY/XZ/YZ, offset [0] | No angled, three-point or tangent planes |
| `sketch.on-face` | Place on a face | sketch ↑, face (one flat face) | Origin goes to the face's centre; no control of rotation about the normal (`:336-358`) |
| `outline.helix` | Helix | pitch [5], height [20], radius [8] | About Z from XY; output is an Outline (the only operation that still makes one) |
| `sketch.regions` | Regions | curves ↑ (outline, sketch or list) | A face per enclosed region |

### Program (`Flow.cs`, `BuiltIn.Program.cs`)

| Id | Name | Parameters / blocks |
|---|---|---|
| `flow.if` | If | condition (expression); blocks then, else |
| `flow.switch` | Switch | value; a block per case and default |
| `flow.for` | Repeat | count [3]; block body; loop variable "pass" from 0 |
| `flow.while` / `flow.until` | While / Until | limit [1000]; blocks condition, body |
| `value.object` | Group | block nodes; its value is its named nodes, its shape its last shape-making node (`Flow.cs:28-40`) |
| `value.list` | List | block items |
| `list.push`, `list.count` | Push, Count | list ↑ (+ item) |
| `value.is-error` | Is error | value ↑ |
| `fn.*` | the graph's functions | inputs with kinds and defaults; first input takes the node above (`Flow.cs:155-170`) |

### Inside a Sketch only (`Sketching/SketchNodes.cs:34-90`)

- **Geometry:** `geometry.point` (at), `geometry.line` (start, end), `geometry.circle` (center, radius),
  `geometry.arc` (center, start, end, counter-clockwise). Each has a Construction yes/no.
- **Constraints:** `constraint.coincident`, `.on` (point on curve, optional "within its ends"), `.horizontal`,
  `.vertical` (a line, or two points), `.parallel`, `.perpendicular`, `.collinear`, `.tangent`, `.equal`,
  `.concentric`, `.midpoint`, `.symmetric` (two points about a line or point), `.fix` (optionally at a point).
- **Dimensions:** `dimension.distance` (point–point or point–line), `.hdistance`, `.vdistance`, `.length`, `.radius`,
  `.diameter`, `.angle` (two lines), `.sweep` (an arc's angle). Each has an optional value (typed, a name or an
  expression; none means driven) and a label position.

### Expressions (inline only, `BuiltIn.Expressions.cs`)

`+ − × ÷`, unary minus, `min max abs round floor ceil sqrt sin cos tan asin acos atan atan2 pi`, comparisons
`< ≤ = ≠ ≥ >` (equality to 1e-9 relative), `and or not`. Units are checked: length ± length, length × plain, length ÷
length is plain; a bare number beside a length takes its unit. Units read: `mm`, `°`, `deg` only
(`State/Expressions.cs:127-147`). No `cm`, `in`, `rad`, no `^` power operator `[code]` (no power in the operator table,
`Expressions.cs:31-38`), no `if()`/ternary function, no string functions.

### Missing compared with a mainstream maker CAD `[code]` (absent from the registry)

- **Import of anything:** no STL, STEP, 3MF, SVG, DXF or image import; the guide says so
  (`site/src/content/docs/how-to/importing.md`).
- **Scale** (uniform or not), for solids or sketches. **Rotate about an arbitrary axis or point.** Align/mate/move-to.
- **Work geometry:** no datum planes (angled, three-point, midplane, tangent), axes or points as objects. Planes are
  the choice XY/XZ/YZ plus an offset, or a flat face.
- **Direct edit:** no move face, offset face, delete face, replace face, push-pull. `op.extrude` on a face is the
  nearest thing.
- **Fillet/chamfer variants:** variable radius, full-round, face fillet, two-distance or angle chamfer.
- **Holes:** tapped/threaded, pipe, fit classes, patterns of holes as one feature (holes go at a sketch's points,
  which covers it differently).
- **Threads:** no thread feature (cosmetic or modelled). Helix plus Sweep by hand (guide: sweep-a-pipe-or-a-spring).
- **Rib, web, lip/groove, snap-fit, boss with draft**: none.
- **Emboss/wrap/project onto curved faces:** none. Text extrudes from a flat placed sketch only.
- **Extrude ends:** to a face, to next, through all, symmetric-with-two-distances, taper angle: none (only "both
  ways").
- **Patterns:** along a path, of features or faces, by table, skip instances: none. Mirror of features: none (solids
  only).
- **Shell variants:** per-face thickness: none.
- **Split by a face/surface, Boolean by sketch, combine keeping tools:** none.
- **Surfaces:** no surfacing operations beyond Thicken of faces.
- **Measurement and analysis:** no measure tool, no interference, draft or thickness analysis. Volume, area, bounding
  size and counts show in the inspector (section 3).
- **Mass/density, material, appearance or colour:** none.
- **Multi-body/assembly/joints/drawings:** lists and groups show several shapes together (section 4); no assembly,
  joints, constraints between parts, BOM or 2D drawings. Assemblies are named as the 0.3.0 feature `[docs]`
  (release-0.2.0.md, "The way to 0.2.0").

---

## 2. The sketcher as built

Sources: `Core/Sketching/{SketchNodes,Drawing,Starters,ConstrainedSketches}.cs`, `State/{SketchMode,SketchMarks,
SketchText}.cs`, `App/Views/ModelView.cs`, docs/sketch-nodes.md, docs/constrained-sketches.md.

**Model** `[code]`: a Sketch node holds one block of nodes: geometry, constraints, dimensions and any Number nodes.
The nodes are written to a text form and solved as one by Kerf.Sketching; each node then gets its own result (a
line's start/end/length, a dimension's measured value, a constraint "holds" or its conflict)
(`SketchNodes.cs:790-910`). Faces come from `MakeRegions` over the non-construction curves; non-construction points
are kept as loose vertices for the Hole node; open curves are kept as a path (`ConstrainedSketches.cs:66-93`).

**Entities:** point, line, circle, arc (centre-start-end). **No** spline, ellipse, elliptical arc, text, polyline
object, offset curve, or image. Slot, polygon, rectangle and rounded rectangle are macros that emit lines/arcs and
constraints (`Starters.cs:27-135`), not entities.

**Tools in sketch mode** (`SketchMode.cs:16-47`; bar in `ModelView.cs:161-175`): Select (S), Line chain (L),
Rectangle by two corners (R), Circle centre-rim (C), Arc centre-start-end (A), Tangent arc from a line's or arc's end
(T), Point (P), Polygon centre-corner, **six sides only** in the tool (G; other counts only via the palette's starter,
`SketchMode.cs:101`), Slot by two centres and width (O), Rounded rectangle by two corners with the radius fixed at a
fifth of the short side (U, `Starters.cs:103`), a Construction toggle, Finish. Missing tools: three-point arc,
three-point or two-point circle, centre rectangle, ellipse, spline, text.

**Inference while drawing** `[code]`: only two things. (1) A click within 8 screen pixels of an existing point
(line end, arc end/centre, circle centre, point entity) snaps and adds `coincident` (`SketchMode.cs:208-218`,
tolerance `ModelView.cs:239`). (2) A line within 4° of horizontal or vertical gets that constraint
(`SketchMode.cs:114-115, 532-539`); the preview shows "H"/"V" and a dot for a snap (`:831-858`). Alt suppresses both.
There is **no** snap to a line or curve (point-on), midpoint, intersection, tangent, perpendicular, parallel, equal
length, grid or the **origin** (the origin is not a snap point and is not drawn). No inference lines.

**Numeric entry while drawing:** none `[code]`. Tools take clicks only (`SketchMode.cs:293-352`); there is no
dimension box at the cursor and no typed length/angle.

**Constraints offered on the canvas** (`SketchMode.cs:548-613`): by what is selected. One line: Horizontal, Vertical,
Length. Two lines: Parallel, Perpendicular, Equal, Collinear, Angle. One circle/arc: Radius, Diameter. Two: Equal,
Concentric, Tangent. Line + circle/arc: Tangent. Two points: Coincident, Horizontal, Vertical, Distance. Point + line:
On, Midpoint, Distance. Point + circle/arc: On. Plus Construction, Fix (single selection) and Delete. They appear as
the toolbar near the selection (`ModelView.cs:586-594`).
**Not offered on the canvas:** Symmetric, Horizontal distance, Vertical distance, Sweep, Fix-at-a-point, point-on
"within". They can be added as nodes from the palette inside the sketch, but the inspector's source list offers whole
nodes only, not a line's end (`Inspector.cs:288-345`: paths are listed only for Group and List nodes), so e.g.
Symmetric between two line ends or a horizontal distance between two corners is reachable only through the text form
(assistant or `swarf sketch-add`) `[unrun]`. The starters themselves rely on `symmetric` and point distances.

**Dimensions:** a dimension is added at the value it measures now, unnamed (`SketchMode.cs:669-703`). **Its value is
not edited in the view:** the maker selects the dimension node in the graph (the last node in the expanded sketch)
and types in the inspector's Value box (guide, tutorials/a-constrained-sketch.md, step 6). A label can be dragged to
a new place (`SketchMode.cs:802-825`) but a click on a label does not select the dimension (clicks hit entities only,
`:308-313`). Values accept a number, a name or an expression (`inputs.width / 2`). Driven dimensions show in brackets
(`SketchMarks.cs:279`).

**Trim, extend, offset, fillet/chamfer corner, mirror, pattern, split, convert-to-construction in bulk:** all absent
inside a sketch `[code]`. Outside it, whole-sketch operations exist: Offset sketch, Round corners (all corners),
sketch Booleans, Move sketch, Regions.

**Projecting or referencing model geometry:** absent `[code]`. A sketch cannot see edges, faces or other sketches. A
dimension's value can reference numbers (including another sketch's named dimension or a line's solved length,
`base.bottom.length`), which is the only link.

**Placement:** a Sketch has no plane parameter. It is always drawn in world XY about the origin; sketch mode sets the
drawing plane to Z = 0 and looks straight down (`ModelView.cs:484, 492-497`). Placement is a separate later node:
Place on a plane (XY/XZ/YZ + offset) or Place on a face (origin at the face's centre). So there is **no sketching in
context**: the solid is not visible while drawing, and positions on a face are relative to its centre.

**State shown** `[code]` (`SketchMarks.cs:132-139`, colours `ModelView.cs:548-559`): fixed geometry in the text
colour, free geometry blue, construction pale, conflicts red, warnings (redundant, flipped) amber, selected in the
accent. Constraint symbols H, V, ∥, ⊥, —, T, =, ◎, M, S, ⚓, ∈ beside the geometry (`SketchMarks.cs:240-255`). The
sketch node warns "Not fully constrained: N degrees of freedom left. Free: …" (`ConstrainedSketches.cs:54-59`); each
free entity lists what is free; a failed solve is the node's error and each conflicting constraint node is red with
Kerf's message (`SketchNodes.cs:877-890`). No per-degree-of-freedom drag hints, no "auto-constrain" or "fully define"
helper.

**Dragging:** with Select, a press on a point or entity drags it through Kerf's drag solve, the faces following; the
drop writes positions back as one undo step (`SketchMode.cs:737-774`, `ModelView.cs:55-123`). A fully constrained
sketch does not move.

**A new Sketch node starts as a 40 × 20 rectangle** at the origin, fully constrained "to draw over"
(`Commands.cs:73-74`, `Drawing.cs:79-91`): a maker who wants another shape deletes it first.

**Entering sketch mode:** the inspector's "Draw in the view" button or the palette's "Draw the selected sketch in the
view" (`Inspector.cs:171-178`, `MainView.cs:512-518`). No double-click to enter.

---

## 3. The app UI as built

Source: `src/Kerf.Swarf.App` (all UI built in C#, no XAML), `src/Kerf.Swarf.State`.

**Window layout** `[code]` (`MainView.cs:101-142`): a 480 px sidebar (resizable), the 3D view, and optionally the chat
panel on the right. The sidebar, top to bottom: title row (file name, with New, Open, Save, Undo, Redo and Chat icon
buttons), the palette's search box, then (when shown) the welcome panel, the message banner and the assistants banner,
then the graph (3 parts) over the inspector (2 parts) with a splitter. **There is no menu bar, no ribbon or toolbar of
operations, no toolbox tab, no context menu anywhere, no slider and no modal dialog** (grep for `ContextMenu`,
`MenuBar`, `NativeMenu`, `Slider`, `NumericUpDown` across `src` finds nothing).

**Graph panel** (`Views/GraphPanel.cs`): a list, not a node-and-wire canvas. Columns: number (with a fold arrow),
Name, Operation (icon and a one-line description of the node), Output (result summary, or the error in red, or a
warning mark; `:59-62, 689-846, 1590-1635`). Hover or selection tints the nodes it uses and the nodes that use it; a
rail joins runs linked by "the node above"; a legend at the foot explains the colours (`:121-140, 655-687`). Badges:
parameter, assistant's mark, "×N" uses. Blocks (if, loop, group, list, sketch) indent beneath with an add button;
nodes fold, and a graph opens fully collapsed; a collapsed node marks trouble inside (`:1546-1590`). Folding is
remembered in preferences (`State/Folding.cs`). **Single selection only.** Renaming: double-click the name, F2 or
Enter (`:849-940`). Reordering: Alt+arrows, or drag, which "pushes" through the list carrying dependants; Shift moves
alone and asks before re-linking (`State/Moves.cs`, `MainView.cs:909-945`). No drag from the palette, no multi-select,
**no copy, paste or duplicate of nodes, and no suppress/disable** (no such command in `State/Commands.cs`).

**Parameters strip** (`GraphPanel.cs:424-469`): shown above the list only when a top-level Number is flagged "A
parameter of the graph"; a text box per parameter with name and unit. Plain numbers only; a parameter holding an
expression is skipped.

**Inspector** (`Views/Inspector.cs`): title, the operation's documentation, a "?" to the guide page, then a field per
parameter with its help text always visible (`:188-208`). Editors:
- **Numbers and conditions:** one text box taking a number, a name or an expression; what it comes to shows beneath;
  a parse error shows in red and nothing changes (`:538-594`). Commit on Enter or focus loss. No slider, no spinner,
  no drag-to-scrub, no mouse-wheel change.
- **Vectors** (Move's offset, pattern step): three plain number boxes; **no expressions or names per component**
  (`:626-647`). To drive an offset from a parameter the maker adds an Offset (`value.vector`) node and refers to it.
- **Choices:** a combo box. **Yes/no settings:** a tick box.
- **Solids, sketches, lists:** a combo box of "The node above" and every visible node of the right kind, by name and
  place (`:288-345, 384-420`). A solid input cannot be chosen by clicking it in the view.
- **Edges/faces:** an inline selector with a step-by-step editor, live count, "Show what it selects", and the raw
  steps text (`:651-880`); or a selector node.
- **Units:** bare numbers take the parameter's unit; `mm`, `°`, `deg` accepted; invariant culture (a decimal comma is
  not a number).
- **Validation:** out-of-range values are applied and the node shows the error ("Radius must be more than 0; it is
  0 mm", `Operation.cs:83-98`).
- **Result properties** (`:879-1040`): a solid's volume, surface area, bounding size, number of solids, counts of
  faces/edges/vertices; a sketch's area, size, counts; a group's properties; a list's items; the error with its code;
  warnings with, for a changed selector, "Remember this selection".
- **Likely bug** `[unrun]`: choosing "A selector" in an edges/faces source list builds a version-1 call with
  arguments `group` and `pick` (`Inspector.cs:400-404`), which the evaluator rejects ("…is at version 2, but this node
  is at version 1" or "has no parameter "group"", `Evaluator.cs:530-533, 561-566`). No test covers that path.

**Picks panel** (top of the inspector, `Views/PicksPanel.cs`): after picking edges or faces it lists selector
suggestions (radio buttons, simplest first, from Kerf's `Selector.For`), then actions: Fillet, Chamfer, Sweep along
(edges); Extrude, Thicken, Shell, Draft (faces); Selector node; "Use for <node>'s <parameter>"; Select similar; Clear.
There is no "Sketch on this face", "Hole here" or "Place on this face" action.

**Command palette** (`Views/Palette.cs`, items `MainView.cs:420-559`): Ctrl/Cmd+K or Space. Lists every operation
that fits where the node would go, the starter sketches, the graph's functions, and about 50 commands (some with shortcuts);
the highlighted item's description shows beneath. **Matching is word-prefix on the title and category only, not
fuzzy, and not on the description** (`Palette.cs:136-147`): "pocket", "boss", "emboss", "engrave", "thread", "array",
"subtract", "round" (for Fillet) find nothing useful. No recently-used ordering.

**Toolbar near the selection** (drawn by the viewer; items `ModelView.cs:584-624`): edges: Fillet, Chamfer, Selector,
Similar; faces: Extrude, Shell, Selector, Similar; in sketch mode, the constraints and dimensions that fit.

**Keyboard shortcuts found** (`MainView.cs:571-642`; they act unless a text box has the focus):
Ctrl/Cmd+K and Space (palette); F1 (guide page for the selected operation); F2 or Enter (name the node); Ctrl+N, O,
S, Shift+S; Ctrl+Z; Ctrl+Y or Ctrl+Shift+Z; Delete (node); Up/Down (select); Right/Left (expand, collapse or go to
owner); Alt+Up/Down/Left/Right (move, carrying), with Shift (alone, re-linking); F (fit); H (peel hovered face); I
(isolate picked); A (show all); L (list under cursor); `[` and `]` (previous/next view); 5 (orthographic); Esc (close
list, clear picks, cancel drag). In sketch mode: S, L, R, C, A, T, P, G, O, U (tools), Delete/Backspace, Esc (steps
back). Palette: Up/Down/Enter/Esc. Multi-line text: Ctrl+Enter commits. No shortcuts for operations (no "E" for
extrude), none user-definable.

**Chat panel** (`Views/ChatPanel.cs`, `Kerf.Swarf.Chat`): desktop only. Own Anthropic key (system credential store,
or `ANTHROPIC_API_KEY`), model choice (Opus 5.5 default, Sonnet 5.5, Haiku 5.5, `ChatModels.cs:19-24`), streamed
replies, each tool call shown with the pictures Claude looks at, attachments (pictures and PDFs by drop or paste), a
running cost estimate, change/forget key, and a recorded "showcase".

**Preferences/settings UI:** none. Stored preferences are only: welcome seen, folding, "don't ask again" answers
(`MainView.cs:320, 905-907`, `Folding.cs`). Theme (light/dark/system) is set from the palette and **not persisted**
(`MainView.cs:561-567` sets `RequestedThemeVariant` only). No units, grid, navigation-style, precision or mesh
settings.

**Onboarding and help:** a welcome panel on first run (open the bracket example, first tutorial, guide, design with
Claude; `MainView.cs:336-374`). Five examples in the palette (`State/Examples.cs`): bracket, sketched link,
constrained link, hole plate (loop and function), parametric spacer. The user guide is an Astro site
(`site/src/content/docs`): install, the window, 6 tutorials, 13 how-tos, 8 concept pages, a generated page per
operation with pictures, shortcuts, command line, assistant tools, troubleshooting, FAQ. The desktop serves its own
copy for F1 (`GuideServer.cs`). Empty state: "Add a node to start: Ctrl+K, or the button above." No in-app
interactive tutorial, tooltips tour or hover previews.

**Status line** (under the view, `ModelView.cs:725-785`): what is shown and why ("Node 3 failed; showing node 2."),
what a selector selects, what is under the cursor ("face 12"), picks count, viewer failures in red. Beside it: filter
(all/faces/edges/vertices), section list, flip, Orthographic, Hidden edges, Tool, Show all.

**Errors and warnings:** per node, red or amber in the Output column with the message and code in a tooltip, in full
in the inspector; nodes after a failure say "Not run: … failed" in grey (`Values/Value.cs:185-193`). File and export
problems go to the sidebar banner (`MainView.cs:695-710`). There is **no in-app list of all problems** (the command
line has `swarf check`).

**Confirmations** (all in the banner, none modal): discard unsaved changes; re-link on a move (with "Don't ask
again"); reload a file changed on disk; update offer; changing Claude Desktop's settings. Deleting a node is not
confirmed (undo).

**Files** `[code]`: New, Open, Save, Save as; `.swarf` is JSON text, format version 3; 0.1 files are refused with a
message. The desktop watches the open file and offers to reload when the command line or an assistant changes it
(`MainView.cs:714-799`). `.swarf` file association on Windows and macOS. **No recent files, no autosave and no crash
recovery on the desktop** (grep finds autosave only in `Kerf.Swarf.Browser/BrowserSession.cs:20`); the browser keeps
an unsaved graph in local storage and offers it back. No thumbnails, no versions.

**Undo/redo:** 500 graph states (`Commands.cs:19`); every edit is one step; selection, view options and camera are
not undone (the camera has its own history).

**Theming:** Fluent restyled by tokens (`Theme/Tokens.cs`), Lucide icons, light and dark, the viewer's colours themed
too (#136).

---

## 4. The viewer as built

Source: `src/Kerf.Swarf.Viewer` (`ViewerSession.cs`, `Drawing/Renderer.cs`, `Camera.cs`, `ViewCube.cs`),
`Kerf.Swarf.Scene`, `Kerf.Swarf.Viewer.Web`. One renderer (GLSL ES 3.00) for desktop OpenGL and WebGL 2.

**Navigation** `[code]` (`ViewerSession.cs:884-1035, 1193-1236`):
- **Left drag orbits** about the point under the pointer (a pivot marker shows); **right or middle drag pans**; **wheel
  zooms** towards the pointer (15% a notch). No modifier-key alternatives, no choice of navigation style (Fusion,
  SolidWorks, Blender presets), no zoom-to-window.
- **Trackpad and touch:** no pinch, rotate or two-finger-pan gesture handling in either head (no gesture events in
  `Desktop/DesktopViewer.cs`; `webgl.js:22-52` forwards pointer and wheel events only, with `touchAction: none`).
  Two-finger scroll arrives as the wheel (zoom). Panning needs a right or middle button. No 3D mouse support.
- Click picks; Shift+click adds or removes; **Shift+drag is a box selection** (left to right: wholly inside; right to
  left: crossing; `:140-141`). A press held still for 500 ms, L, or Alt+wheel opens the **list of everything under the
  cursor** (`:325-420`).
- **Double-click a surface** to face it square (`:1160-1182`). **F** fits.
- **View cube**, top right, 26 clickable regions (`ViewCube.cs`). No named/saved views, no "home" other than fit.
- **Orthographic or perspective** (5, or the toggle); field of view fixed at 40° (`Camera.cs:28`).
- **Camera history:** `[` and `]`, mouse back/forward on the desktop, 50 views (`:708-725`).

**Seeing inside:** one **section plane** across X, Y or Z with a drag handle, flip, and filled, hatched caps; **hidden
edges** dashed; a Boolean's **tool ghosted** (red cut, green union, blue intersect, `ModelView.cs:412-428`); **peel**
the hovered face (H), **isolate** picked faces (I), show all (A). Section boxes, focus (ghost everything else) and
exploded views are **not in any commit** `[docs]` (docs/picking-and-seeing.md, PR #137 open); the section box was
being built as uncommitted work on `viewer/section-box` while this audit ran (see "Checkout").

**Selection feedback:** hover highlight of the face, edge or vertex under the cursor; picks and a selector's
selection in the accent colour; a selection filter. Vertices can be hovered but "can't be selected yet"
(`PicksPanel.cs:66-69`). Picking is by ray cast against a triangle tree (`Scene/TriangleTree.cs`); picks map to
Kerf's own face and edge indices.

**What is shown:** the **selected node's** result only (`State/Shown.cs:33-83`): a solid, a sketch, an outline, a
selector's source with its selection marked, or the nearest shape above with the reason. A list shows its items
together and a group its last shape; with several shapes shown, picking is off and a click selects that item's node.
There is no "whole model" view of unrelated bodies, no per-body visibility toggles, and no way to see the solid
while editing the sketch that will be placed on it.

**Rendering:** flat-colour faces with one headlight (`Renderer.cs:112-126`: `0.35 + 0.65·|n·l|`, two-sided), dark edge
lines, 4× MSAA on the desktop (`DesktopViewer.cs:18`) and browser antialiasing. **One face colour for everything**
(`Renderer.cs:8-33`); no per-body or per-face colours, materials, shadows, ambient occlusion, environment lighting,
silhouette-only or wireframe modes, or transparency apart from ghosts.

**Grid, axes, origin:** none drawn `[code]`: no ground grid, no axis triad at the origin, no origin point, no
build-plate or printer-volume outline. The view cube is the only orientation cue. Sketch mode draws no grid, axes or
origin either.

**Measurement tools:** absent. **Manipulators/gizmos** (move, rotate, drag-to-extrude, drag a fillet radius, drag a
dimension): absent; the only in-view dragging is sketch points/entities, dimension labels and the section handle.
**In-view numeric entry:** absent.

---

## 5. Import and export

- **Import:** only `.swarf`. Nothing else is read `[code]`.
- **Export** (`Core/Export/ShapeExport.cs`, `CSharpExport.cs`; palette commands `MainView.cs:504-507`):
  - **STL**, binary, millimetres (no ASCII option);
  - **3MF**, mesh with units (no colour, no multiple objects with names, no print settings);
  - **STEP** AP214, solids or sketches;
  - **C#**: one class over Kerf.Modeling, a method returning the last node's result, parameters as arguments.
  - No SVG or DXF (so no laser-cutter path from a sketch), no OBJ, no images or screenshots from the app (the command
    line has `swarf render … --out picture.png`), no drawings or PDF.
- **Options exposed: none.** Meshes use Kerf's default deflection (`ShapeExport.cs:27-29`); no resolution, tolerance,
  unit, orientation or per-body-file choices. Kerf's meshing warnings are shown in the banner.
- **What is exported** (`MainView.cs:1056-1098`): the selected node's result when it is a shape the format takes; a
  list or group exports what the view shows for it; otherwise the last top-level node's result. The banner names the
  node written. Several solids go into one file.
- **Slicer hand-off:** none (no "send to slicer", no opening the file after export).
- C# export limits `[code]`: a Number inside a sketch that is worked out from the sketch's own solve can't be written
  (`CSharpExport.cs:368-372`).

---

## 6. Assistants as built (brief)

- **Command line** `swarf` (`src/Kerf.Swarf.Cli/Program.cs:19-51`): `show`, `describe`, `ops`, `check`, `new`, `add`,
  `set`, `name`, `delete`, `move`, `parameter`, `case`, `function`, `sketch`, `sketch-add`, `sketch-remove`,
  `sketch-dimension`, `render` (PNG, views iso/top/front/right), `export` (csharp/stl/3mf/step), `mcp`.
- **MCP tools** (`Kerf.Swarf.Assist/McpTools.cs`, the same set as the chat's, `Kerf.Swarf.Chat/ChatTools.cs:21-55`):
  show, operations, describe, check, add, set, name, delete, move, parameter, add_case, new_function, picture,
  selection (what the maker has picked, with selectors), sketch, sketch_add, sketch_remove, sketch_dimension.
  `swarf mcp` works on the graph open in the running desktop app, else on files. The desktop palette can add Swarf to
  or remove it from Claude Desktop's settings; a Claude Code skill ships (`skills/swarf`).
- **Marks:** nodes an assistant adds or changes are flagged until the maker edits or accepts them (`State/Marks.cs`);
  "Accept" per node, "Accept the assistant's changes" in the palette; a banner while assistants are connected with
  Disconnect (`MainView.cs:997-1019`). Each assistant edit is an undo step.
- No assistant in the browser head yet.

---

## 7. Platforms and distribution

- **Desktop** (`src/Kerf.Swarf.Desktop`): Velopack installers for **Windows x64** (unsigned; SmartScreen warning)
  and **macOS Apple silicon** (signing and notarisation waiting on certificates) with self-update from GitHub
  releases (`.github/workflows/release.yml:110-220`, docs/release-0.1.0.md). **No Linux installer, no Intel Mac, no
  Windows on Arm**; Linux builds from source (README). CI builds and tests on Ubuntu, Windows and macOS.
- **Release state** `[docs]`: 0.1.0 is **not released**; `v0.1.0-rc.2` was the first complete candidate; left before
  the tag: clean-machine installs, an rc-to-rc update, certificates, the guide's read-through
  (release-0.1.0.md, "For the owner"). `main` is 0.2.0, unreleased; left for 0.2.0: picking and seeing (section
  boxes, focus, exploded views; plan only) and the VS Code extension (release-0.2.0.md, "The way to 0.2.0").
- **Browser head** (`src/Kerf.Swarf.Browser`, docs/web-app.md): WebAssembly, multithreaded build at the site root and
  a single-threaded fallback under `/basic/` that freezes while Kerf works; Azure Static Web Apps, **invite-only
  beta** behind sign-in. Limits: Kerf is 12–17× slower than desktop (interpreted, no AOT in use); about 10.6 MB first
  load; no chat panel, no MCP, no file watching; saves are downloads in Firefox and Safari (checked only by removing
  the API in Chrome); autosave to local storage; not done: splash progress, phone-screen note. Seen and not
  investigated: the palette's box sometimes starts with the "k" of Ctrl+K.
- **VS Code:** nothing built `[code]` (no extension folder); it is the last step before 0.2.0 `[docs]`.
- **Command line:** self-contained single file for win-x64, osx-arm64, linux-x64.
- **Guide:** GitHub Pages on a release tag (`.github/workflows/guide.yml`).

---

## 8. Known limitations and open problems recorded in the repo

- **GitHub issues:** `gh issue list --state open` returned none. One open pull request: #137, the picking-and-seeing
  plan.
- **Code:** no `TODO`/`FIXME` markers in `src`, `tests` or `tools`. Skipped tests: only the two live-API chat tests,
  which skip without `SWARF_LIVE_CLAUDE=1`.
- **Open Kerf requests** (docs/kerf-requests.md): #11 thickening a curved face inwards past its centre gives a wrong
  solid quietly (so Swarf's Thicken can be silently wrong); #12 extruding a faceless sketch gives an empty solid
  quietly, and some sketch failures throw or give unhelpful messages (Swarf works round these with its own checks).
- **Stated "not yet" in the product:** import (how-to/importing.md, FAQ); vertices can't be selected
  (`PicksPanel.cs:68`); the web app's chat; Linux installer (README).
- **release-0.2.0.md still open:** section boxes, focus, exploded views; the VS Code extension. Assemblies deferred
  to 0.3.0.
- **Found in this audit, not recorded anywhere:**
  - the "A selector" source builds an invalid version-1 call (`Inspector.cs:400-404`) `[unrun]`;
  - theme choice not persisted (`MainView.cs:561-567`);
  - the checked-in shortcuts reference (`site/src/content/docs/reference/shortcuts.md`, generated) lacks `[`, `]`,
    `5`, F2/Enter, Space and the sketch-mode keys, and gives Mac redo as Cmd+Y where the app's own label says
    Cmd+Shift+Z (`MainView.cs:61`); both work;
  - the FAQ says "The desktop app runs on Windows, macOS and Linux" (help/faq.md) while there is no Linux package;
  - importing.md still says "Swarf 0.1" and lists one example;
  - an optional Fix "at" point with no value shows the red "Needs an offset." in the inspector, as any parameter
    without a default does (`Inspector.cs:463-464`) `[unrun]`.

---

## 9. Critical review

### 9.1 How many steps simple tasks take

**A 40 × 20 × 10 box with a 5 mm hole through the top and 2 mm fillets on the top edges.**

Shortest route (primitives), traced through the code:
1. Palette → Box; type 40, 20, 10 (three boxes).
2. Palette → Fillet. A new fillet defaults to "top edges of the node above" (`Commands.cs:128-142`,
   `Selectors.cs:25`); set Radius 2.
3. Palette → Cylinder; Radius **2.5** (radius, not diameter), Height at least 10 (there is no "through all" for a
   cylinder; it is centred on the origin, so 10 just reaches both faces and a maker must know to overshoot).
4. Palette → Cut. The new Cut has Shape = "The node above", which is the cylinder, and no Tool (`BuiltIn.cs:227-233`):
   the maker must change Shape to the fillet node from a drop-down and set Tool to "The node above". The tutorial does
   exactly this every time ("Shape the union (node 5), Tool the node above", tutorials/a-bracket.md steps 10, 12, 16).

Four nodes, about seven typed values and two drop-down changes, which is tolerable, but it depends on knowing four
things no beginner knows: primitives are centred on the origin; the Boolean's default input is the wrong way round
for the natural order (body, then tool, then Cut); the order of fillet and cut matters, because **"top edges" after
the cut includes the hole's rim** (the selector is "the last group along Z", so the circle at the top is in it) and
the fillet would round the hole's mouth too `[unrun]` (the bracket example's second fillet rounds the boss's rim and
the bore's mouth together this way, `State/Examples.cs:27`); and a hole is a cylinder you subtract. In Fusion or Onshape the same
part is: sketch or box, Hole on the face (diameter 5, through all), Fillet with four edges clicked. In Tinkercad it is
two drags and a group, without the fillet.

The "proper" route with the Hole node is longer: pick the top face → Selector node; add a Sketch (which arrives as a
40 × 20 rectangle to delete); Draw in the view; Point tool; get the point to the origin (no origin snap; type its At
in the inspector, or fix it); Finish; Place on a face (choose the selector node in the Face list); Hole (Size →
Custom, Diameter 5). Five or six nodes for one hole, against one command elsewhere. The Hole node's own description
asks for this sequence (`BuiltIn.Holes.cs:26-29`).

**A sketch on a face, extruded as a boss.** As the second tutorial teaches it (a-link-from-a-sketch.md steps 7–10):
click the face → "Selector node"; add a starter sketch or draw one (in world XY, with the solid not visible); add
"Place on a face" and choose the selector node in its Face list; add Extrude sketch (which does fill in Join and the
target: a good touch). Four nodes and a drop-down. The sketch lands with its origin at the face's centre and an
orientation the maker cannot set; placing it relative to an edge or an existing hole means arithmetic in dimension
values, because the sketch cannot reference the face's edges. Fusion: click face, sketch (edges projected for free),
press E, drag. This is the largest single gap between Swarf and what a Fusion or Onshape user expects, and it is
structural (the Sketch node has no plane and no inputs), not a missing button.

### 9.2 Where the interaction model will confuse or slow a maker

1. **Almost no direct manipulation.** Nothing in the 3D view can be dragged to change the model: no move gizmo, no
   extrude arrow, no fillet handle, no in-view number box. Every value is typed in the inspector in the sidebar.
   Sketch dimensions are the sharpest case: after clicking "Length" the maker must find the new dimension node at the
   end of the sketch's block in the graph, select it, and type in the inspector (section 2). Every mainstream sketcher
   edits a dimension by double-clicking it. Tinkercad users, who only drag, will find nothing familiar.
2. **Position is arithmetic.** Primitives are centred on the origin and placed with Move by a typed vector (which
   cannot hold an expression), Rotate works only about X/Y/Z through the origin, patterns and mirrors only about
   principal planes and axes through the origin. There are no work planes, no align, no "on this face at this point".
   The bracket tutorial's "Offset 0, 0, 7" to sit a 14 mm boss on an 8 mm plate is typical: the maker computes
   (8 + 14) / 2 − 4 in their head.
3. **The implicit "node above".** It makes chains short, but (a) a new Boolean guesses the wrong operand (above);
   (b) **adding or deleting a node mid-chain silently changes what the next node takes** (`Graph.cs:252-269`:
   InsertAfter and Remove do no re-link check), while moving a node asks first and names the nodes affected
   (`MainView.cs:917-945`). Insert a Cylinder after the plate and the fillet below it now fillets the cylinder; the
   result changes with at most a selector warning. That is inconsistent with "wrong must be loud". (c) Inputs that are
   not the node above are chosen from a text list of nodes ("fillet1 (node 2)"), never by clicking the body.
4. **Selectors versus clicking.** The pick-then-suggest flow is good, and "Select similar" is a real help. But the
   maker has to read and choose between rule descriptions ("edges › parallel to Z", "the 2nd along X › shortest")
   before doing the thing they came to do, and the vocabulary (type, parallel-to, group-by-axis, group-by-measure)
   cannot describe many ordinary picks on a non-trivial part, where the fallback is "by number" with a standing
   warning. The fingerprint check is coarse (count, types, and a centre or size that moved by more than the
   selection's own size, `Fingerprint.cs:79-108`): it catches gross changes, not "a different edge of similar size
   nearby". A Fusion user is used to this problem being hidden (and occasionally biting); here it is honest but
   front-loaded onto every fillet.
5. **Discoverability.** With no menu, ribbon or toolbox, the palette is the only catalogue, and it matches word
   prefixes of names and categories only. A maker who thinks "pocket", "pad", "boss", "emboss", "thread", "array" or
   "subtract" finds nothing; there are no synonyms, no browsing by picture, and operation descriptions are not
   searched. Context is thin too: the picks panel never offers "sketch here" or "hole here", and nothing appears on
   right-click.
6. **One shape at a time.** The view shows the selected node's result. Select the bore cylinder and the bracket
   vanishes; select a sketch and the solid it will be placed on is gone. There is no persistent picture of "the
   model" with the current step highlighted, no per-body colours, and no eye icons. "The model at any node" is a
   genuine strength, but as the only mode it removes the context makers rely on to judge positions.
7. **No spatial reference in the view.** No grid, origin, axes or build plate. In sketch mode the origin is neither
   drawn nor snappable, yet the origin is what Place on a face and every primitive are positioned by.
8. **Sketcher depth** (section 2): no trim, offset, corner fillet, mirror or pattern; inference limited to end points
   and H/V; no typed lengths while drawing; several constraint kinds unreachable from the canvas. The solver and the
   loud diagnostics underneath are solid; the drawing tools on top are at an early stage. A new Sketch arriving as a
   rectangle is a surprise each time.
9. **Terminology.** "Graph" for what is drawn as an indented list (no wires are ever shown); "node above"; "Group"
   (id `value.object`, value has "properties"); "Selector"; "Outline" (now only Helix makes one, yet it is a category
   holding Helix and Regions); "Regions"; "Offset" meaning a vector value, a sketch operation and a plane parameter;
   "Sweep" as both a feature and an arc dimension; "Yes or no"; "Repeat"; "Union" as an operation but "Join" as a
   result choice; "Shape" for the main solid input but "Target" in features; two extrudes ("Extrude" for faces,
   "Extrude sketch"). Each is defensible; together they are a vocabulary to learn before the first part.
10. **Errors a beginner can't act on.** Swarf's own messages are careful and usually say what to do. Kerf's are passed
    through verbatim and can be opaque: "The thickened solid isn't valid: Unorientable shape", "Boolean operation of
    the given type is not allowed on the given inputs" (kerf-requests.md #11, #12), solver conflicts naming internal
    ids, "Kerf can't apply these steps to the solid's edges: …" (`SelectorSteps.cs:162`). One failure greys every node
    below with "Not run", which is right but reads as many errors. There is no problems list in the app.
11. **Safety nets on the desktop.** No autosave, no crash recovery, no recent files, and the theme resets each
    launch. The browser head, oddly, has autosave.
12. **Navigation.** Left-drag to orbit with Shift+drag for box select is unlike Fusion, SolidWorks, Onshape and
    FreeCAD's defaults, with no presets; on a laptop trackpad there is no pan without a secondary-button drag and no
    pinch.
13. **Millimetres and degrees only**, invariant-culture numbers only. Fine for 3D printing in most of the world;
    a wall for anyone with inch stock or a comma decimal keyboard habit.

### 9.3 Docs versus behaviour, and features shallower than they read

- "Holes for screws" reads as a hole feature; it is clearance holes for five metric sizes at sketch points, with a
  five-node set-up and no threads.
- "Text … to emboss or engrave" is flat text placed on a flat face and extruded; nothing wraps.
- "Sketch" with "constraints and dimensions" is true of the solver and false of the expected tool set (trim, offset,
  projection).
- "Pattern" and "Mirror" copy whole solids about the origin's planes and axes; there is no feature pattern.
- vision.md's "toolbar near the selection" exists but offers four fixed actions; the "toolbox" is the palette only.
- The roadmap's "focus" and "exploded views" are plans (docs/picking-and-seeing.md), not code.
- Stale pages: the shortcuts reference, the FAQ's Linux claim, importing.md's "0.1" (section 8).
- conventions.md keeps old words (sheet, row, object) by design; a newcomer reading the docs folder meets three
  vocabularies.

### 9.4 What Swarf does that mainstream CAD does not, and how complete each is

| Feature | As built | Honest assessment |
|---|---|---|
| **The model at any node** | Every node's result is kept and shown on selection; cache keyed by inputs, runs in parallel, cancels (`Evaluator.cs`, `Shown.cs`) | Complete and fast. Better than a rollback bar: no recompute to look back. Weakened by being the only view (9.2 item 6) |
| **Selectors as rules, with loud fingerprints** | Suggestions from picks, step editor with live counts, "Show what it selects", fingerprint warnings, "Remember this selection", by-number as a warned last resort | Works and is honest about the topological naming problem. Small rule vocabulary; coarse fingerprint; no repair help |
| **Loud no-op checks** | A cut that removes nothing, an empty intersection, a union that doesn't touch, a pattern cut from itself, non-integer counts, impossible hole sizes all warn or fail with advice (`BuiltIn.cs:251-279`, `BuiltIn.Holes.cs:147-169`) | Complete where implemented; a real differentiator for beginners. Depends on Kerf being loud too (two open requests) |
| **C# export** | Every operation, control flow, functions and sketches write Kerf.Modeling code; tests run the export and compare | Near complete (one sketch case refused). One-way; valuable to few makers |
| **A graph that is a program** | If, Switch, Repeat, While, Until, lists, groups with scoped names (`parent`, `root`), functions with previewed bodies, Is error for fallbacks, expressions with unit checking | Complete and unusual in a GUI CAD (nearest: OpenSCAD/build123d in code, Grasshopper). The list UI handles it; discoverability and debugging aids are thin |
| **Expressions anywhere a number goes** | Names, units, functions, conditions; shown as written | Good, on a par with Fusion's parameters and more uniform. Not in vector components; mm and degrees only |
| **Join/Cut/Intersect inside features, target traced automatically** | Extrude, Revolve, Loft, Sweep, Thicken, Mirror, Patterns | Complete; matches Fusion's operation choice and removes many Boolean nodes |
| **Reordering that cannot break the model** | Carry/push drag with dependency tints, refusal with reasons, references rewritten across groups and lists | Complete and carefully done; more than any mainstream history tree offers. Add and delete do not get the same care |
| **Assistant integration with marks** | MCP on the live graph, CLI on files, chat panel with pictures; assistant edits marked until accepted, each undoable | Complete on the desktop; absent in the browser. Genuinely ahead of mainstream CAD |
| **Seeing inside** | Under-cursor list, peel, isolate, hatched section, ghosted Boolean tool, double-click to face, camera history | Complete for one plane and one body; box, focus and explode planned |
| **Plain-text, diffable file; reload when changed on disk** | JSON, version 3; watcher and banner | Complete. No migration from 0.1 (by decision) |
| **Same app in the browser** | One codebase, WebAssembly | Works, slowly; invite-only |
| **Offline guide tied to the version, F1 per operation** | Bundled site, generated reference | Complete; a few stale pages |

### 9.5 The short version

Swarf's engine room (evaluation, the solver integration, selectors, loud checks, reordering, export, assistants) is
more finished and more principled than its age suggests. What a maker touches first is not: positioning by typed
offsets from the origin, sketches drawn out of context with a thin tool set and no in-view dimension editing, no
import, no measuring, one grey body at a time with no grid or origin, and a palette that only finds what you can
already name. A Tinkercad user loses dragging; a Fusion user loses sketch-on-face with projection, click-to-edit
dimensions, the Hole and Move commands, and work planes. Those, with import and trackpad navigation, are the gaps a
matrix against the other programs will show most starkly.
