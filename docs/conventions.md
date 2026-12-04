# Swarf's conventions

*Written 14 November 2026. These are the choices that are expensive to change once code depends on them. Each has a
number, so code, commits and later documents can cite it (for example "C7"), and a status:*

- ***Settled:** the owner has agreed to it.*
- ***Proposed:** it follows from what is settled, but the owner hasn't confirmed it yet. Ask before relying on it
  heavily.*
- ***Open:** a spike or the owner decides it. Don't build on it until then.*

*To change one, record the change and why here. Don't edit history away.*

*15 November 2026, roadmap step 3: every* proposed *item settled, after the two spikes. Still open: loop semantics
(C8) until step 9, and the constraint solver (C20) until step 10.*

*17 November 2026, for 0.2.0 (owner): the **sheet** is now the **graph**, and a **row** is now a **node**, in the code,
the file format and everything a maker reads (C7's structured program is a graph of nodes, shown as a list). "Sheet"
suggested a spreadsheet, which Swarf isn't, and with nesting the steps are nodes of a graph. The text below was written
with the old words and is kept as it was: read "sheet" as graph and "row" as node. New text uses the new words.*

*Also 17 November (owner), a rule for the app as a whole: **what a maker mightn't expect is asked first.** An action
that changes what nodes use, or would surprise, shows a confirmation saying what will happen, with "Don't ask again",
which is remembered in the preferences and can be turned back on.*

*Changed (owner's terms of 19 November 2026; [format-4.md](format-4.md), D2, pull request F3b, 20 November 2026): the
rule gains **adding a step is said, with what now uses it; deleting what others use is asked.** Adding is what the
maker did on purpose, and what it changes follows from a history's meaning, so a question each time would be noise:
it is said, by name, with each change able to be put back. Deleting what others use is asked, as is deleting the last
node of a block, whose owner then gives something else. Either way no node comes to use something different without
the maker having been told or asked (C7, C15). Splicing (F4) will be asked too.*

*Changed (owner's terms of 19 November 2026; [format-4.md](format-4.md), D2, pull request F4, 20 November 2026): the
rule gains **a plain move is never asked about what it uses, since it changes no input; splicing a node, or a move that
changes what a block gives, is asked.** Each has its own "Don't ask again" (`ask.splice`, `ask.move`); unasked, what
it changed is said afterwards instead, in the question's own sentences ("Spliced fillet1: fillet1 now rounds plate;
cut1 now cuts from fillet1."; `Telling.Will` with `done`), so the two can't disagree. In both, and wherever a message
or a tool's reply puts a reference to an if, a switch or a loop from inside its blocks into words, it says what that
means there (`Telling.Argument`: "what test works on (plate)", "drilled's running result"), as the name alone means the
owner's output outside it. The question to re-link (`ask.relink`) is gone with re-linking.*

*19 November 2026, format 4 (owner's terms; [format-4.md](format-4.md), D14, pull request F2): **one word per idea,**
in the code, the file, the guide, the assistant tools and here. The text below keeps the words it was written with,
under its dates; read them through this glossary. New text uses the new words.*

| Was | Is | Where |
|---|---|---|
| Sheet, row | Graph, node | 17 November, above |
| Object, `value.object`, `ValueKind.Object`, its "properties" | **Group**, `value.group`, `ValueKind.Group`, its named nodes (`GroupValue.Named`, a path's `NameStep`) | C7, C8 |
| Constrained sketch, `sketch.constrained` | **Sketch**, `sketch.drawn` | C20 |
| Union (the Boolean), `op.union` | **Join**, `op.join` | C22 |
| Shape, a Boolean's first input | **Target**, `target`, as a feature's is; Shape stays for what Move, Rotate, Mirror and the patterns work on | C22 |
| Offset, the `value.vector` node; Move's (and Move sketch's) `offset` | **Vector**; **By**, `by` | C8, C10 |
| Sweep, an arc's dimension (`dimension.sweep`, `sweep ARC`) and an arc's `sweep` | **Arc angle**, `dimension.arc-angle`, `arc-angle ARC`; the arc's `angle`. Sweep is the feature | C20 |
| Outline, the kind and the category; `outline.helix` | **Curve**, `ValueKind.Curve`, the Curves category; `curve.helix`. A sketch of open curves reads "sketch, 3 open curves", not "path" | C10, C20 |
| Repeat's id `flow.for` | `flow.repeat` | C8 |
| "Takes the row above"; `Parameter.TakesAbove` | the operation's **lead**, `Parameter.Lead` | C7, C11 |
| "The row above", "the node above" (an input); `Above` | a reference to the node, by id (`NodeReference`): **the node before**, where it is the default or the one the rail joins (`Tree.Before`, `Tree.Joined`) | C7, C8, C11 (F3a) |
| What a block "starts from" | **From** (`from`), the input of an if, a switch and the loops | C8 (F3a) |
| (new) | **Lead**: the input a new node fills from the node before. **Base**: the input whose shape a node's result carries on (`Operation.Chain`). A Cut's lead is its tool, its base its target | C7, C11 (F3b) |
| (new) | A **path** (`PathReference`, `{"path": {"root": …, "steps": […]}}` in the file; `feature.drilled`, `holes[2]`, `outline.width`): a reference by id (or a function's input) and steps into its value: a group's node or a sketch's geometry or dimension by its **name**, a list's item by its number. A rename rewrites every path that names the node (`References.Renaming`) | C7, C13 |
| A reference to a node that has gone | **A missing input** (`Missing`, `"missing"` in the file): what the input was, and what was deleted | C7, C13 (F3b) |
| Moving a node on its own, re-linking (`MoveMode.Relink`) | **Splicing** (`MoveMode.Splice`, Shift): out as a delete takes it, in as an add puts it | C7 (F4) |
| Fingerprint, where a maker reads it | what it selected when made (the file's `fingerprint` becomes `expect` with F5) | C14 |
| Selector, used for the rule and for what it gives | **Selector**: the rule with the shape it selects of, as stored (the `Selector` argument). **Selection**: the edges or faces it gives (`SelectionValue`: `EdgesValue`, `FacesValue`) | C14 (F5) |
| `fingerprint`, in the file and the code (`Fingerprint`) | `expect` in the file; `Expectation`, `Selector.Expect` in the code | C13, C14 (F5) |
| A selector's solid, its `shape`; Fillet's, Chamfer's, Shell's and Draft's Shape | the selector's **of** (`"of"`, `Selector.Of`, **Of** in the inspector): the shape it selects of, which is the shape those four work on | C7, C11, C14 (F5) |
| `SelectorOf` (edges or faces), beside `Selector.Of` (the shape) | **`Selects`**: what a selector selects, edges or faces. `Of` is only ever the shape | C14 (F5) |
| `SelectionValue.Selected` (what a selection is now), beside the selected node | **`SelectionValue.Now`** | C14 (F5) |
| A primitive's Origin (`origin`: Base, Centre) | **Align** (`align`). **Origin** is a point: a sketch's own (0, 0) on its plane (`origin` in its constraints), and the point Plane of a face's Origin chooses | C20 (F11) |
| (new) | **A case** (`"cases"`, `Selector.Cases`, `CaseMap`): what a selector inside a loop or a function remembers for one instance, a pass or a call; its **way** names the instance (`Ways`, `SelectorPlace.Way`). Not "reference case", which is gone. **Not checked yet**: a case remembered as its call or pass was made and not looked at since (`swarf.selection-not-checked`, a note); never "kept" or "filled" where a maker reads it | C14 |
| "Remember" for what the store did by itself | **Fill**: a selector that remembers nothing is *owed* what it selects, and is *paid* (filled) by the graph it was owed by; not an edit. **Remember** (Remember this selection, the tool `remember`) is the maker's or an assistant's own act, and the only one that replaces what is remembered | C14, C15, C21 (F5) |
| A Hole's Points (`sketch`) and Shape (`shape`) | **At** (`at`), where its holes go, and **Target** (`target`), the solid it drills, as a feature's is | C11, C22 (F12) |
| (new) | **Made by**: a selector step that keeps what one node made (`MadeByStep`, `"made-by"`, `.MadeBy(@cut1)`; "made by cut1" in words), by Kerf's record of that node's operation: what it brought in or created, not what was there before it. The node it **names** is its **maker** (`SelectorStep.Maker`) | C14 (F14) |
| (new) | **Choice** (`value.choice`): a named choice, one of the options it offers, which a node's choice can take by name, as a Number node is a named number. A **row** of a **table** is one screw size's figures, the document's own; **Swarf's table** and **your own rows** are what a row is copied in from | C8, C11, C13 (F12) |
| (new) | A sketch's **vertical** and **horizontal** (`{"sketch": "y"}`, `{"sketch": "x"}`; **The sketch's vertical** in the inspector, `sketch vertical` in the tools; `SketchFrame.Vertical`): the Y and X of its plane through its origin, the axes Vertical and Horizontal hold lines along. An axis given so follows the sketch; a **fixed** axis (X, Y, Z, an edge, an axis node) doesn't | C10, C13, C22 (F9b) |
| (new) | A sketch's **model edge** (`geometry.model-edge`, shown Model edge; `model-edge edge1` in its drawing; the **Model edge** tool, N): an edge of the model, by a selector of one edge, seen on the sketch's plane and held there. *Not* "reference", which means only one node's use of another by id (`NodeReference`, a reference in the file and in messages). **The model behind the sketch**: the solids shown in sketch mode, drawn under it | C14, C20 (F11b) |
| (new) | **The rest of the model**: the result of the model's **end** (the last node that gives a part; in a function's body, the body's), ghosted behind the selected node's own shape when that isn't it (`Shown.Context`; **Model** in the view's bar; G). Not "context" or "ghost" where a maker reads it; **ghosted** is how it's drawn. *Changed* (*settled*, owner, 1 December 2026, E3 as amended): it is **Ghosted** or **Hidden** (Shift+G toggles in every mode, G too outside sketch mode), behind the selected nodes and behind a sketch; **Ghost opacity**, **Keep colours** (grey by default) and **Ghost tint** (off by default) are the machine's preferences | C12, C17 |
| (new) | **Suppress**: switch a step of the model off without deleting it (the node's `Suppressed`, `"suppressed": true` in the file; Suppressed in the inspector; "Suppress the node", "Unsuppress the node" in the palette; the tool `suppress`). A **suppressed** node is left out as a delete would leave it; a node **off with** one is left out because what it needs is (`OffValue`, its root the suppressed node); **off** says either. Not "disabled", "inactive", "hidden" (a body's eye hides only in the view) or "excluded" | C7, C12 (F15) |
| "The selected node", with several selected | **The selection** (`AppState.Selection`, a `NodeSelection`): the nodes **selected**, siblings in one block; its **primary** (`AppState.Selected`), the one the view shows and the inspector edits, the last clicked; its **anchor**, where Shift extends from. "Several selected" in words a maker reads, "3 nodes selected"; not "multi-select" there (*proposed*, 22 November 2026) | C15, C26 |
| (new) | An Extrude's **Extent** gains **Up to a face** (`up-to-face`), with the **Face** it goes up to (`face`), and **Through** (`through`), right through the target, as a Hole's Through goes; its **Taper** (`taper`) is how far its sides lean as they go, positive in. Not "draft", which is the Draft operation's tilt of faces a solid has (phase 3's feature depth, 21 November 2026, *proposed*) | C11, C22 |
| A Hole's **Ends** (`ends`) | the Hole's **Extent** (`extent`), as an Extrude's: how far a feature goes. Its options keep their keys, **Through** (`through`, the Extrude's own) and **To a depth** (`to-depth`, with its **Depth**, which isn't the Extrude's Distance: it is measured into the material and never negative) (fix/one-word-for-extent, draft 19, 22 November 2026, *proposed*) | C11, C22 |
| (new) | A Chamfer's **Kind** (`kind`): **Equal lengths** (`equal`, as every Chamfer was), **Two lengths** (`two-lengths`, with its **Second length**, `second`) or **Length and angle** (`angle`, with its **Angle**); and its **First face** (`face`), the face its Length lies on. Lengths, not "distances": the Chamfer's one figure was always its Length (phase 3's feature depth, 21 November 2026, *proposed*) | C11, C22 |
| (new) | **Scale** (`op.scale`): a solid or a sketch made larger or smaller by a **Factor** (`factor`) about a point, **About** (`about`), the same in every direction; found by "resize", "enlarge", "shrink" (phase 3's feature depth, 21 November 2026, *proposed*) | C11, C22 |
| (new) | **More options**: where the inspector keeps an option most nodes never change (an Extrude's Taper; `Parameter.Tucked`) while it holds its default (phase 3's feature depth, 21 November 2026, *proposed*) | C11, C16 |
| (new) | A **body**: one solid of what the view draws solid (a part may have several), with its own colour and an eye; hidden only in the view, and known again by what it is (`Body`, `HiddenBody`, `BodyPrint`, `ViewOptions.HiddenBodies`) | C17 |
| Sketch on it (beside a flat face picked) | **Sketch here**, beside **Hole here**: a sketch on the face, and a hole at the click on it, snapped to a centre on the face and held there by rule, or fixed where clicked (*proposed*, 22 November 2026) | C15 |
| (new) | **The menu**: what a right-click (Ctrl+click on a Mac), the Menu key or Shift+F10 opens on what's pointed at, every entry a palette command or a pick's action (`MenuEntry`). **Your own keys**, on the keys page (**Keys and navigation…**), over **Swarf's own** (`KeyTable`); a **fixed** key can't be given. A **navigation preset**: which button orbits and which pans (`Navigation`). Not "context menu", "keymap" or "shortcut scheme" where a maker reads it (*proposed*, 22 November 2026; the keys and the presets *settled*, owner, 1 December 2026, with the row below) | C15, C17, C26 |
| (new) | **Keys as in…** a program (**Keys as in Fusion**): a **key set**, the keys where that program differs from **Swarf's own**, laid between Swarf's own and **your own keys**. **Navigation as in…** a program (**Navigation as in SOLIDWORKS**): a navigation preset, named for the program whose mouse it follows, in place of a bare preset name; **Swarf's own** is the default of each. A key's **source** on the keys page: Swarf's own, the set or your own. Other programs' names are plain text, never a logo, under one **trademark line** on the keys page and in the guide: "Fusion, Onshape, SOLIDWORKS, FreeCAD and the other programs named here are trademarks of their owners; Swarf isn't connected with them." **Single-letter keys**: the setting that turns every one-character key off. **Repeat <command>** ("Repeat Fillet"; Enter in the view, the view's menu's first entry, "Repeated: Fillet" on the status line): the last command that made or edited, started again on the selection now; not the **Repeat** node (`flow.repeat`), which is a loop. Not "keymap", "scheme", "profile" or "compatible with" where a maker reads it (*settled*, owner, 1 December 2026, D2 and D7) | C15, C17 |
| (new) | **Report a problem…**: the one way to report, a zip of the document, the fault log and the versions, shown to the maker, then a mail to swarf@renegadedynamics.co.uk they send themselves, the zip attached by hand. **Machine-translated**: a language translated by AI and not yet reviewed by a native speaker, said in that language. **Coming from…** a program: the guide's pages on what is the same and what differs, in ideas and in keys. **What Swarf isn't (yet)**: the website's page on what Swarf doesn't do, why, and when it might. **The tour**: the optional walk through Swarf's main features on a real part, offered after the guided first project. A FreeCAD document is **imported as its final shapes**, never "converted" (*settled*, owner, 1 December 2026) | C23, C28, C31 |
| (new) | **Roll**: the view turned about the line of sight, the camera's third angle (Alt+Left, Alt+Right; "Rolled 30°" on the status line). **Level the view** (Alt+Up, the view's menu, the level button beside the view cube): the roll taken away, nothing else changed. Not "twist", "spin" or "bank" where a maker reads it (*settled*, owner, 1 December 2026) | C15, C17 |
| (new) | **Keep mine**, **Use the set's**, **Choose one by one** (D8's), **Leave the keys as they were**, **Reset to the set (as in Onshape)** and **Reset to Swarf's own** (was "Put back every key"), a key that **can't act here** with what to use **instead**; a set's **file** (not "keymap file" or "profile") (*proposed*, keys step 4, 2 December 2026) | C15 |
| (new) | **Which CAD program are you used to?** (the first run's question), **None, or I'm new**, **Ask me later**, **Trackpad or mouse?**; a key **kept over the set's** (a clash answered Keep mine, remembered); **Navigation and the mouse** (the guide's page of the presets). Not "onboarding", "profile" or "keymap" where a maker reads it (*proposed*, keys step 5, 2 December 2026) | C15 |
| (new) | **A trackpad** (the keys page's setting: two fingers orbit, with Shift pan, a pinch zooms; never guessed), **Left drag orbits** (the setting over every preset), **Roll the view left by 15°** (and right, and by 90°), the **level button** ("Level the view", under the view cube while rolled), **As in Fusion** and the other presets' names, a box that **replaces**, **adds to** or **toggles** the picks. Not "touchpad mode", "turntable roll" or "window selection" where a maker reads it (*proposed*, keys step 3, 2 December 2026) | C15 |
| (new) | The **standard views** (**Front view**, **Back view**, **Left view**, **Right view**, **Top view**, **Bottom view**, **Isometric view**; Front looks along +Y, as Swarf is Z up), **Look square at the picked face** (again: from the other side), **Fit the selection in the view**, **Choose a view…**, **Hide or show what's picked** (the bodies the picks are on), **Orbit the view left by 15°** (titled so, as "turn" finds Rotate), **Pan the view left**. Not "normal to", "zoom to selection", "orientation dialog", "visibility" or "rotate the model" where a maker reads it (*proposed*, keys step 2, 2 December 2026) | C15 |
| (new) | A **threaded hole**: a Hole whose **Kind** is **Threaded** (`threaded`), its **Thread** (`thread`) a row of the document's **thread table** (`threads`: `major`, `pitch`) or Custom (`major`, `pitch` typed); a **Thread** (`op.thread`) is the same thread cut on a cylinder's round **Face** (`face`), a bolt's. Its **Allowance** (`allowance`) is how much larger (in a hole) or smaller (on a bolt) than the standard a thread is cut, on its diameter, so a printed one fits: ISO 965's word. **Not "clearance"**, which stays a screw table's size class, the hole a screw passes through. **Thread extent** (`thread-extent`: **Whole hole** or **To a depth**, with its **Thread depth**), the Hole's **Extent** being how far the hole goes; Thread's own **Extent** is **Whole face** or **To a length** (`to-length`, with its **Length**). **Hand** (`hand`: Right, Left); **Lead-in chamfer** (`lead-in`), a hole's; **Chamfered start** (`chamfer`), a bolt's (*proposed*, 22 November 2026) | C11, C22 |
| (new) | A **pocket for a heat-set insert**: a Hole whose Kind is **Heat-set insert** (`insert`), its **Insert** (`insert`) a row of the document's **insert table** (`inserts`: `diameter`, `depth`, `wall`). "Pocket", not "boss" or "hole for an insert" (*proposed*, 22 November 2026) | C11, C22 |
| (new) | A **nut trap**: a Hole whose Kind is **Nut trap** (`nut`), a hexagonal **pocket** for a hex nut with the bolt's clearance hole through it, its **Nut** (`nut`) a row of the document's **nut table** (`nuts`: `flats`, `thickness`, `thin`, `clearance`); **Nut kind** (`nut-kind`: **Regular**, **Thin**); the **Allowance**, a thread's word and figure, how much larger than the nut the pocket is; **Nut goes in** (`entry`: **From the face**, **From the far side**, **From the side**, by a **slot** with its **Slot direction** and **Slot length**, and the **Depth to nut**); **Pocket depth** (`pocket`, with its **Depth of pocket**); **Turn**; **Bridging** (`bridging`: **None**, **Sacrificial layer**, **Stepped layers**) of a **Layer height**. "Nut trap" and "pocket", not "captive nut slot" or "hex hole"; "allowance", never "clearance", for the fit (*proposed*, 23 November 2026) | C11, C22 |
| (new) | **A choice not used decides nothing** (`Operation.Uses`, transitive): a parameter is used only where the choice it depends on is used too, so a threaded Hole uses neither the screw's Size nor its Fit (*proposed*, 22 November 2026) | C11 |
| (new) | An **import**: a node that brings a file in (`import.step` **Import STEP**, `import.mesh` **Import mesh**, `import.drawing` **Import drawing**), its **File** (`file`) **kept in the document** (`"text"` or `"base64"`) or **kept by path** (`"path"`, beside the document). A file that has **changed** since it was **brought in** warns until the maker **takes the new file**. A **mesh** (`ValueKind.Mesh`) is triangles, never a solid; **Mesh to solid** (`mesh.solid`) is the step from a sound one (22 November 2026, *proposed*). An STL's **Unit** (`unit`: **Millimetres**, **Centimetres**, **Metres**, **Inches**) is **given** (the maker's answer to "What unit is … in?", or the caller's) or **not given** ("Not given" in the inspector, read as millimetres, warned); where no one can be asked it is the argument **`units`**, never "scale" or "unit system" (*settled*, owner, 2 December 2026) | C10, C13, C28 |
| (new) | A Sketch's **Faces from** (`faces`): **Every region** (`regions`, the default) or **Every closed path** (`paths`, the import's word and key: a closed curve inside another is a hole, by the even-odd rule) (draft 32, 23 November 2026, *proposed*) | C20, C28 |
| (new) | **Make editable** (`Editable.Command`): an imported drawing turned into an ordinary sketch of its own geometry, in its place; it then **no longer follows its file**. Not "explode", "convert" or "unlink" where a maker reads it (the palette finds it by those) (23 November 2026, *proposed*) | C20, C28 |
| (new) | A **reference image** (`import.image` **Reference image**; **Reference image…** in the palette): a picture (PNG, JPEG) on a plane to draw over, never part of the model; its **Scale** (`scale`): **Not yet scaled** (`unscaled`, shown 100 mm wide and said), **By two points** (`points`: **First point X/Y**, **Second point X/Y** in the picture's own **pixels** from its top left, and the true **Distance**) or **By its width** (`width`); **Centre X/Y** (`x`, `y`), **Turn** (`turn`), **Opacity** (`opacity`). **Scale reference image by two points** picks the points in the view; **Hide the reference image** is the view's alone. A 3MF's **bodies** are the meshes its build places (`MeshBody`), each named from the file (23 November 2026, *proposed*). Its **Transparent colour** (with **Tolerance** and a soft edge), **Invert colours**, **Invert lightness**, **Greyscale** and **Contrast** (*settled*, owner, 1 December 2026, E1) | C28 |
| (new) | The **print checks** (**Print checks: will it print?**; `print-check`, `print_check`): the bed's fit, **overhangs** (faces facing down past the **overhang limit**, degrees from vertical), **bridges** (a flat ceiling held at both sides, no wider than the **longest bridge**) and **thin walls** (thinner than the **thinnest wall**, two of the **nozzle**'s lines to start). **Which way up** a part prints is its **print orientation**: the **face on the bed** (`settings.print`), chosen with **Put on the bed** on a flat face, the way **down** worked out from it; **in doubt** where it can't be found as it was; **as drawn** is its own Z up. A **sharp edge** is an edge sharper than a nozzle line, never a wall. **Findings**, never "problems" or "errors": advice from the geometry. The **printer's figures** are the bed, nozzle, wall, overhang and bridge (`Printer`) (*proposed*, 22 November 2026) | C27, C29 |
| (new) | **Place against** (`op.place-against`, Placing): a solid placed against another by a **Face** of its own (`face`) and the face it goes **Against** (`against`), **How** (`how`): **On it** (`on`), **Flush with it** (`flush`), **Axes in line** (`axes`); adjusted by **Turn**, **Slide X**, **Slide Y**, **Along**, **Gap** and **Flip**. Reached by the picks' **Put on that face**, **Make flush** and **Align axes** (two faces on two parts, the part to move first): a move in the model, never **Put on the bed**, which is the way up a part prints. Not "mate", "joint" or "constraint", which assemblies keep (assemblies.md). A handle's **named position** (`GripSnap`: "centred", "edges in line", "touching") (*proposed*, 22 November 2026) | C11, C15, C22 |
| (new) | **The triad**: what **Move in the view** shows on a solid or a mesh: three **arrows** (along X, Y, Z), three **squares** (in XY, YZ, ZX: two figures of a Move's By at once) and three **rings** (about X, Y, Z through the middle of the part's box), which edit a Move's By or a Rotate's Angle where the node is one, and else add one after it. Not "gizmo" or "manipulator" where a maker reads it (*proposed*, 23 November 2026) | C15, C17 |
| (new) | **Group these** (Ctrl+G; `Grouping.These`): the selection, siblings side by side, wrapped in a new **group** in its place, named `group1`; **Ungroup** (Ctrl+Shift+G; `Grouping.Ungroup`): a group's nodes **let out** into its place and the group taken away. A value several selected nodes **share** (`Sharing`): a figure or a choice of one name and kind on each, shown once, **mixed** where they differ. Not "wrap", "nest", "flatten" or "explode" where a maker reads it (*proposed*, 23 November 2026) | C7, C15 |
| (new) | **Check fit** (**Check fit: do the parts overlap or touch?**; `fit-check`, `fit_check`): whether the **bodies** of a design **overlap** (share volume, said with the **volume shared**), **touch** (meet with nothing shared, **face to face** with the area **in contact**, or along an edge or at a point), or come closer than the **least gap** (`fit.gap`, 0.2 mm, a preference beside the printer's figures): the **gap** between two bodies is the least distance between them, as Place against's Gap is the distance between its faces. A thread in a tapped hole and a nut in its trap are their own **fit**, from their **allowance**. **Clear**: farther apart than the least gap by their boxes. Not "interference", "clearance" (a screw table's size class), "collision" or "clash" where a maker reads it; the palette finds those words (*settled*, owner, 1 December 2026; *proposed* 23 November 2026) | C15, C30 |
| Step (Pattern in a line's vector) | A line pattern's **Direction** (an axis, only its way counting) and **Spacing**, Between copies or First to last (`spacing-is`: `between`, `whole`, a sketch pattern's words); a pattern's or a sweep's **Path** is the curve it follows, the parameter's name, where a **path** in text is a reference with steps (above): the two are told apart by where they are (22 November 2026) | C22 |
| (new) | A pattern's **Meant to overlap** (`overlap`, off by default, under More options): its copies are meant to **overlap** each other, so `swarf.copies-overlap` says nothing; the warning's button, **They're meant to overlap**, switches it on. "Overlap", the fit check's word for bodies that share volume; not "intersect" or "cross" (the owner's ruling, 24 November 2026, draft 33) | C22 |

*The merged operations (D12, F10, 20 November 2026): Union all and Sketch union are **Join**; Cut all and Sketch cut,
**Cut**; Sketch intersection, **Intersect**; Move sketch, **Move**; Extrude sketch, **Extrude**; Offset sketch,
**Offset** (`op.offset`). Extrude's Both ways is its **Extent**, Symmetric. A primitive's radius is its **Diameter**;
a torus's major and minor radii its outside **Diameter** and **Tube** diameter; a cone's bottom and top its
**Diameter** and **Tip**. Thicken's Both ways is **Each side** (`each-side`), the whole thickness on each side, so it
isn't read as Extrude's Symmetric, half on each side (F10's review).
Place on a plane and Place on a face are one **Place**, and a plane's offset is the **Distance** of `plane.offset`
(D10, D12, F9). Selector and selection are told apart, and the fingerprint is `expect`, since F5 (D4, D6; the rows
above).*

## The project

**C1. Open source, independent of Bento.** *Settled.* Swarf is open source. It may depend on Kerf and on
Schematiq.Collections (MIT, on nuget.org), but on no Bento package. Bento may depend on Swarf's packages.

**C2. Licence: Apache 2.0.** *Settled* (owner, 15 November 2026, in roadmap step 3; it was *proposed*): Apache 2.0;
a NOTICE file credits Kerf.Kernel's LGPL 2.1 with Open CASCADE's exception, and the README says how to build Swarf from
source with a changed Kerf. *Changed* (owner, 19 November 2026, after the AOT spike,
[write-up](spikes/browser-aot.md)): the browser ships compiled ahead of time, both the web app's multithreaded build
and `/basic/`, with Kerf.Kernel's code compiled into the one runtime binary with everything else, provided three
things are in place, and they are: **the notice** (NOTICE and the README say what is true for each build); **the offer
of source where the program is** (About, in both heads, links to Swarf's commit and to Kerf's tag, says Kerf.Kernel is
LGPL 2.1 with the Open CASCADE exception and that Swarf can be rebuilt with a changed Kerf, and the web app serves the
LGPL 2.1, the exception, LICENSE and NOTICE as plain files, which `tools/web/site.mjs` checks); and **the rebuild,
proved** (CI's "Rebuilt with a changed Kerf" follows the README: Kerf packed at Swarf's tag with a version of its own,
the web app's build published AOT against it, checked and started). The desktop keeps Kerf's assemblies as separate
files. Local builds and pull requests stay interpreted (quicker to build); CI builds AOT on `main` and the release
branches, and every deploy. It was: the browser ships only as the interpreted build, in which Kerf's assemblies stay
separate files, until the owner decides on AOT (if and when it runs). The text as first proposed follows. This matches
Kerf.Modeling. Note that Kerf.Kernel is LGPL 2.1 with Open
CASCADE's exception, which allows linking provided users can replace the library. On the desktop, Kerf's assemblies are
separate files, so that holds. In the browser, ahead-of-time (AOT) compilation merges everything into one WebAssembly
binary, which may not. Spike A (roadmap) checks whether the interpreted, non-AOT build keeps them separate. Get the
owner's view before shipping an AOT build.

*Found in spike A* ([write-up](spikes/a-kerf-in-the-browser.md)), for the owner: in the interpreted build each Kerf
assembly is its own file, loaded by name and checked against a SHA-256 hash in the runtime's manifest. A swapped file
loads once both hashes (the assembly's, and `dotnet.js`'s in `index.html`) are updated, but in a trimmed build the
replacement must have been trimmed with the app: an untrimmed one failed for want of a framework assembly the trimmer
had removed. Under AOT, Kerf's code is compiled into the one runtime binary. Swarf being open source, the whole app can
be rebuilt with a changed Kerf from source. AOT doesn't run today anyway (a Mono bug Kerf triggers).

*Found in the AOT spike* ([write-up](spikes/browser-aot.md)), with Kerf 0.8.0, which fixed that bug: AOT runs, with no
trimming warnings, and gives the interpreted build's results to the bit; evaluation is 4.3 times quicker
single-threaded and 5.2 times multithreaded (about 5 and 3.5 times slower than the desktop, against about 20). The
download is 21.2 MB compressed against 10.8 MB, and each AOT build takes about 11.5 minutes on GitHub's runners against
about 2.

**C3. Names.** *Settled* (owner, 15 November 2026, in roadmap step 3; it was *proposed*). NuGet packages and namespaces
start `Kerf.Swarf`, so they sit beside Kerf's own (reserve the `Kerf.*` prefix on nuget.org if it isn't already
reserved). The app is just "Swarf". Documents use British English, as Kerf's do.

*For the offline period* (*proposed*, 23 November 2026): Kerf's unreleased packages come from a local folder (C5), and
`nuget.config` maps only Kerf's own six names to it, never the whole `Kerf.*` prefix, which Swarf's `Kerf.Swarf.*`
packages share. What must be undone when GitHub is back is listed under C5.

**C4. Platform.** *Settled:* desktop first, designed for the browser from the first day; the latest stable Avalonia
(12.1.6 in November 2026). Bento is on Avalonia 11.2.3, but the owner will update Bento to match, so Swarf's viewer
doesn't hold back for it (owner, 14 November 2026). *Settled too* (owner, 15 November 2026, in roadmap step 3; it was
*proposed*): .NET 10 (moving to .NET 11 when Kerf's next version supports it; owner, 15 November 2026, roadmap step 10), nullable enabled, warnings as errors, analyzers on (as in Kerf), and xUnit for tests (as Kerf
uses). Avalonia's headless platform for UI tests and screenshots. And, from the spikes below: the browser head needs
the `wasm-tools` workload; it has two builds, multithreaded for the web app (served with COOP and COEP headers) and
single-threaded for VS Code, each built in its own clean folder; Windows keeps Avalonia's default rendering (ANGLE).

*Found in spike B* ([write-up](spikes/b-viewer-drawing.md)): the browser head needs the .NET `wasm-tools` workload,
because Avalonia links SkiaSharp's native library into the WebAssembly binary; without it the app fails at start-up.
Continuous integration must install it. On Windows, keep Avalonia's default rendering (ANGLE over Direct3D 11): WGL
presented at about 40 fps where ANGLE reached 60.

*Found building the VS Code viewer on macOS* (19 November 2026): Homebrew's .NET SDK (built from source) takes the
`wasm-tools` workload without complaint, but its builds don't see it, so SkiaSharp's native library is left out (the
same warning, and a page that stops at start-up). Build browser heads with Microsoft's SDK (from dot.net or its
installer), as CI does.

*Found on the first run on macOS* (17 November 2026): Avalonia's default there is Metal, which can't host the viewer's
OpenGL control, so the view stayed blank and only Avalonia's trace said why. The desktop head asks for OpenGL on a Mac
(software as the fallback), and a Mac's OpenGL is desktop 4.1 core, which refuses GLSL ES: the shaders stay GLSL ES
3.00 (for ANGLE and WebGL2) and `DesktopGl` turns them into GLSL 3.30 wherever the context is desktop OpenGL. Avalonia's
warnings now go to standard error, not only to the trace.

*Found packaging for Linux* (20 November 2026): Linux keeps Avalonia's order, X11 with GLX first and software after
(Avalonia.Desktop 12.1.6 has no Wayland backend, so a Wayland desktop runs Swarf through XWayland). GLX gives desktop
OpenGL, which `DesktopGl` already serves. One setting is changed, deliberately: Avalonia refuses two GLX renderers by
default and draws the window in software instead, where Swarf's view can't draw at all. They are **llvmpipe**, Mesa's
software OpenGL, because getting it "usually means that something in the system is horribly misconfigured and
sometimes attempts to use GLX might cause a segfault", and **SVGA3D**, VMware's virtual GPU, for "various glitches like
parts of the UI not being rendered". The desktop head empties `GlxRendererBlacklist`, letting both draw: without OpenGL
the view is certainly blank, so a chance of drawing, with those risks, is the better default. A machine without a
graphics driver then draws everything through llvmpipe, slowly but completely. Where that crashes or glitches,
`SWARF_AVALONIA_GLX_BLACKLIST=1` puts Avalonia's list back (`GlxRenderers`; the guide's troubleshooting page), and Swarf
opens drawn in software, saying the view has no OpenGL. In the desktop head, on Windows, macOS and Linux alike (the
browser and VS Code heads draw with WebGL and say their own failures), a view without an OpenGL context is said
(`BlankViewWatch`), and only what is known: nothing while the window isn't shown; "hasn't been able to draw yet", a
warning with no cause, once it has been shown fifteen seconds without a context; "can't draw", an error with
Avalonia's words and advice that fits the platform (a driver on Windows and Linux; on a Mac, which has no driver to
update, a virtual machine or remote session), only when Avalonia has logged that it couldn't set the view's OpenGL up
(`OpenGlSetupLog`; on Linux and Windows the platform's own reason is kept beside it, while on a Mac Avalonia logs
none); and whatever was said is withdrawn when a context appears. Either is kept in the banner until dismissed or
withdrawn, not replaced by whatever is said next. The release workflow's start-up check found the refusal, and
proves the AppImage draws on llvmpipe.

*Found in spike A* ([write-up](spikes/a-kerf-in-the-browser.md)): the browser head needs two builds: multithreaded
WebAssembly for the web app (served with COOP and COEP headers, without which it won't start), and single-threaded for
a VS Code webview, which isn't cross-origin isolated. Build each in its own clean folder: switching
`WasmEnableThreads` over a previous build's `obj/` gave a runtime that failed at start-up. Trimmed, the interpreted
build is 8.8 MB compressed with no trim warnings; AOT doesn't run yet (it does since Kerf 0.7.0, and ships: C2). On the desktop, Kerf's recommended runtime
settings (TieredPGO off, CallCountingDelayMs 0) and, where the machine is the app's own, the server collector took two
Booleans at once from 114 ms to 47 ms.

*Found by the nut traps' second review* (*proposed*, 23 November 2026): **every program compiles methods with loops
optimised from their first call** (`TieredCompilationQuickJitForLoops` false, once, in `Directory.Build.props`, so the
`runtimeconfig.json` of the desktop app, the command line and its MCP server, the docs tool and every test project has
`System.Runtime.TieredCompilation.QuickJitForLoops` false). The reason is a fault in .NET 10's JIT (10.0.11, arm64), not
in Swarf: a method jitted quickly (Tier0) whose loop runs long is swapped for optimised code part way through it
(on-stack replacement), and that code keeps the method's locals in the Tier0 frame, where a struct holding a `Vector3`
at its end (`Bounds`, its `Max` at offset 12 of 24 bytes) is stored with a 16-byte store whose last 4 bytes overwrite the
local beside it. The print checks' faces' centres so read X as garbage from the fourth check in a process, and a
patterned part's ceilings were all taken for the original trap's. Found in Swarf's code, it was reproduced in a 50-line
program with neither Swarf nor Kerf (wrong in every pass by default; right with `DOTNET_TC_OnStackReplacement=0`,
`DOTNET_TieredCompilation=0` or `DOTNET_TC_QuickJitForLoops=0`; still wrong with TieredPGO or `EnableHWIntrinsic` off),
and the disassembly (`DOTNET_JitDisasm`) shows the overlapping store in the Tier1-OSR code. Nothing unsafe in Swarf took
part: no `Unsafe`, spans over the arrays or shared state in the checks. Turning on-stack replacement alone off would cost
less, but it can only be set in the environment, which a shipped program can't carry; this setting is the narrowest a
`runtimeconfig.json` can. Its cost, measured on an Apple-silicon Mac: the command line's `print-check` of the bracket
884 to 916 ms as published (ReadyToRun, as it ships), 1.40 to 2.31 s as built (IL only, as in development and tests);
the headless app from start to the bracket example shown, 2.2 to 3.5 s as built. The browser heads run on Mono's
WebAssembly runtime, which has no tiered JIT, so no on-stack replacement. `RepeatedRunTests` evaluates and print-checks
a patterned part forty times in one process, every answer the first pass's to the last digit, and checks the setting
is in the test project's `runtimeconfig.json`: with `DOTNET_TC_QuickJitForLoops=1` it fails from the second pass. A
program of its own that uses Swarf's packages should set the same until .NET's fault is fixed.

*Found running the tests on one machine* (24 November 2026; *settled* by the owner the same day, with one addition: a test class whose cases take more than a minute without `[RunsLong]` is warned of, so a slow class can't end a run alone unnoticed): three things kept test processes running after
their runs. Under xUnit v3 the tests run in a child of vstest's host, and when the host is killed (the run's hang limit,
which is of silence: no test starting or ending) the child, left to launchd, ran on through every test it had; each test
project now has `OrphanGuard`, which ends the child within a second of its host going (on macOS and Linux; on Windows an
orphan keeps its parent's id, so there the guard does nothing). The hang limit fired because a test of two minutes or
more ran last and alone; xUnit shuffles its classes, so it came and went. Slow sweeps are split into cases (a kept file,
or a threaded file's run or placement, a case), and a class whose cases are slow carries `[RunsLong(seconds, why)]`,
which `LongFirst`, each test project's collection orderer, starts before the rest, the longest first; a slow test class
without it can end a run alone again. And the App tests left their windows open, so nothing a window showed was ever
collected (18 MB a test, past 8 GB in all): `CloseWhatTheTestLeftOpen` closes, after each test, the windows it opened. A
test needn't close a window that closes when asked; one whose closing asks first (the desktop's window with unsaved
changes) the test must answer or close itself, and the hook fails a test that leaves one, as it does one that opens a
window while no test is running. Work that ends on the thread pool posts to a dispatcher taken on the UI thread, or the
control's own, never `Dispatcher.UIThread` looked up there (in the shared app code and in the tests; the desktop head and the fault net, which run only once `Dispatcher.UIThread` is bound at start-up, may still look it up; `OnUi.Post()` for a test's
store): the headless tests make a new application and dispatcher for each test, and a pool thread that looks the UI
thread's dispatcher up between two tests makes the next test's its own, so that test fails before it starts ("The
calling thread cannot access this object", a Test Case Cleanup Failure). *Proposed* (25 November 2026): `UiThreadPostTests` reads the source (all but the desktop head) and fails on a post that looks the dispatcher up as it runs (`a => Dispatcher.UIThread.Post(a)`), as three test files written beside the fix brought it back and a guide-picture test then failed so after 25 ms; and `DocScenes.Run` returns a scene's failure, so a test of a scene fails with its reason.

How the warning works (24 November 2026): `SlowClasses`, in every test project, adds each case's time to its class's and
puts a warning, `SWARF-SLOW`, on the case that takes a class not marked `[RunsLong]` past a minute; xUnit prints a case's
warnings in the run's output, passed or not. It warns rather than fails, as a slow class is a risk to the run, not a wrong
result, and a load-sensitive failure would be flaky. A class's own cases are timed, not the run's wall time, so classes
beside it don't count, and a filtered run only measures less. The first full runs warned of five App classes, each just
over the minute (FocusKeysUiTests, LegibleFailureUiTests, MeasureUiTests, WhoseKeysUiTests, and SketchSolveTests, 37 s
on a quiet machine and 65 s on a loaded one), now marked.

Where the App tests' time goes, and the slow suite (*proposed*, 25 November 2026). The headless UI tests share one
dispatcher, so they run one at a time whatever the run's threads: in a full run of 15 minutes they were 13½ of the wall
clock, one after another, and the rest (2,700 cases, 33 minutes summed) ran beside them on the other threads. Most of the
UI time was `DocScenes.Settled` waiting 200 ms three times after each step of a scene, which every test opened from a
failure or measuring scene paid several times over; it now waits until the store, the view and the measurements are idle
and a pass of the UI thread's queue starts nothing new, and fails, saying what it still waits on, after two minutes. A
test waits on a condition, never a fixed time, unless the time is what it tests (a long press, a camera move). Of the
rest, the sweeps over Kerf's threads were most of it, so their slowest cases are left out of the ordinary run and kept
for the slow suite, `SWARF_SLOW_SUITE=1` (`SlowSuite`, as Kerf's `KERF_THREAD_SWEEP=1`): a case goes there only if a
faster test holds what it guards, or it is one of many alike in a sweep whose other cases stay, and its sweep says which
and why beside its cases. A case left out isn't found at all, so the ordinary run's total falls by exactly that many. The
corpus checks (the kept files rewritten and their results) always run. With the rest quicker, SuppressKeptFileTests (a
minute in all) was the last class of a run and warned, so it is marked `[RunsLong]` too.

**C5. Kerf from NuGet.** *Settled* (owner, 15 November 2026, in roadmap step 3; it was *proposed*). Swarf references the
`Kerf.Modeling` package (0.9.0 the last published; for the offline period, below, the `0.10.0-offline.N` that `Directory.Packages.props`
names), with
`Kerf.Sketching` at the same version, not Kerf's source. When Swarf needs something Kerf lacks, write it up as a request in [kerf-requests.md](kerf-requests.md) (what, why and a small example),
whether or not the change is then made from here: it is how the owner sees what was asked and why. If
co-development gets heavy, a local package feed is the fallback, not project references. The same local feed is how a
maker builds Swarf with a changed Kerf (README, "Building with a changed Kerf"; C2), which CI proves for the browser
build.

- *Changed* (owner, 19 November 2026, in his terms for "Closing the gap"; it was "rather than changing Kerf from
  here"): **Kerf may be changed for Swarf's needs,** by a pull request in Kerf's own repository, reviewed independently
  and with every check green, which the session directing the work may merge. Kerf's tags and releases stay the
  owner's. Swarf still builds only on a published version of Kerf, never on unreleased Kerf, and never depends on
  Bento (C1). *Settled.*
- *Changed for the offline period only* (*proposed*, 23 November 2026, the directing session, while the owner's GitHub
  account is suspended; `chore/kerf-0.10-offline`): **Swarf builds on Kerf 0.10.0-offline.N, unreleased Kerf packed into
  a folder on the owner's Mac.** Kerf's `main` holds pull requests #93 to #97 beyond 0.9.0 (request 15), which can't be
  released while GitHub is unavailable. Kerf's `integration/offline` stands in for its `main`; after each Kerf merge the
  directing session packs it with Kerf's `kernel/tools/offline-pack.sh <N>` (the version given on the command line, never
  committed) into `/Users/jon/source/kerf-local-feed`, and Swarf moves to it. `nuget.config` adds that folder as a source,
  with package source mapping so that only Kerf's six packages come from it (`Kerf.Modeling`, `Kerf.Sketching`,
  `Kerf.Kernel.*`) and everything else, Swarf's own `Kerf.Swarf.*` too (C3), from nuget.org; `Directory.Packages.props`
  names `0.10.0-offline.N` for `Kerf.Modeling` and `Kerf.Sketching`: **now `0.10.0-offline.18`** (3 December 2026,
  `kerf/offline-18`), Kerf's `integration/offline` at 562561a56, which adds to offline.17 boxes for a face with an edge it
  can't read, as only a damaged shape has (decision 12602): bounded by its edges, its surface's whole range, or a projection of
  the edge, else the whole space, where they were up to 19 short; and a turned face past its meridian's trim boxed there. No
  public API or diagnostic changed, and Swarf compiled unchanged. Probed against offline.17, no STEP file Swarf imports (72
  read) gives such a face, and no valid part's box, mesh or STL moves but a turned face past its trim, which Swarf doesn't
  make; a box Kerf can't give is read as unknown through one seam and said wherever it is read (C32; requests 66
  and 67), and no step of Swarf's is slower. offline.17 (3 December 2026,
  `kerf/offline-17`), Kerf's `integration/offline` at 41aa2c690, added to offline.16 analytic loose boxes that
  enclose their arcs (decision 12601): tori by a polygon about the tube (a torus turned off the axes was short of its
  face, a rounded rod turned 45° and 30° by 0.11, so Check fit could clear a pair by such a box), spheres past a pole,
  cones by their apex, and angles far from zero reduced exactly; no public API or diagnostic changed, and Swarf compiled
  unchanged. Probed against offline.16, only loose boxes of tori, spheres and cones move, each side holding the face
  (tilted tori grow by up to 0.48, partial tori tighten by up to 4.9); optimal boxes move by rounding at most, and
  meshes and STL files are unchanged, to the byte, on every sample with a torus; no step of Swarf's on its samples, CTC-02 or CTC-05 is clearly slower (one thread sample's evaluation varied with the machine's load). offline.16 (2 December 2026,
  `kerf/offline-16`), Kerf's `integration/offline` at 06fe3e939, added to offline.15 a face's optimal box that reads
  its boundary both ways, each edge's 3D curve and its pcurve's image on the surface (decision 12505, Swarf's request 65),
  so it holds both, short by at most Confusion (1e-7) where Kerf's own search reads a side; no public API or diagnostic
  changed, and Swarf compiled unchanged. Probed against offline.15, optimal boxes only grow, never shrink, and loose
  boxes don't move: the topology probe's models by at most 1.1e-7 (planar faces by 1.5e-14), NIST CTC-02 and CTC-05 face
  by face by up to 0.031, each large move taking a side from short of one reading to holding both; face boxes cost more
  (CTC-02's whole box 12.5 to 31 ms): no step of Swarf's on its samples is measurably slower, but Check fit of CTC-02
  beside a box took about 5 s longer (of 165 s) in two runs each. offline.15 (2 December 2026,
  `kerf/offline-15`), Kerf's `integration/offline` at 21f26b033, added to offline.14 boxes that hold a B-spline or
  Bézier curve or surface where a face's or edge's range runs past its knots (decisions 12501 to 12504; a range past a
  knot by no more than its rounding keeps OCCT's loose box) and outside STEP files (NIST, NASA CRM) kept as Kerf's own
  tests, with no public API or diagnostic changed. Swarf compiled unchanged. Probed against offline.14, the topology
  probe's models come out alike to the last bit, boxes included, as do the whole boxes of NIST's CTC-02 (both files) and
  CTC-05; only single faces of CTC-02's AP203 file move, each a little larger. offline.14 (1 December 2026,
  `kerf/offline-14`), Kerf's `integration/offline` at 2a7191d6e, added to offline.13 2D fillet and chamfer failures in
  plain words, each naming its corner by its point, with a bug in Kerf's port sorted from OCCT's own failure and reported
  after the size asked's own failure, by a notice of its own (K-39, decisions 12301 to 12304: `fillet.too-small`,
  `fillet.leaves-sliver`, `fillet.interrupted`, `modeling.fillet-interrupted`, `Diagnostic.IsKernelBug`; C10's *Changed*
  of 1 December, `kerf/offline-14`), a draft's failure in plain words (12303, `draft.face-failed` unchanged), and a
  proved-bounds core nothing calls yet (K-40b, PR 1). Swarf compiled unchanged. Probed against offline.13, the topology
  probe's models (109 printed) come out alike line for line, to the last bit, boxes included, and Check fit's cases give
  the same kinds, codes, words and figures to the last bit, so K-40b's core moves nothing; but the probe has no sketch with
  a curve rounded, and Round corners **changes saved results**: a sketch with a circle or ellipse in it now rounds where
  it failed (C10's *Changed* of 1 December). offline.13 (30 November 2026,
  `kerf/offline-13`), Kerf's `integration/offline` at 3893948b3, added to offline.12 an offset's size checked against a
  proved enclosure, so a solid turned from a spline shells where it was refused (K-34, decision 12101; C10's *Changed* of
  30 November, `kerf/offline-13`), loose boxes that hold what they bound across a periodic surface's seam and on a part
  of a Bézier surface (K-40, decisions 12401 to 12406; an optimal box can still fall short where `AdjustFaceBox` cuts it,
  12403, or at extreme weights, 12406, left to K-40b), a piece of a periodic curve too short to resolve refused, never
  made whole (decision 12001, `construction.piece-too-short`), and a sweep's section measure proved where it was sampled
  (decisions 12201 to 12203). Swarf compiled unchanged. Probed against offline.12, on 99 models (offline.12's 93 and six
  of its own) the faces, edges and vertices come out alike in count, order, orientation and place, with the same volumes,
  areas, made-by, selections, and optimal and loose boxes, to the last bit; and Check fit's 42 cases and the aligned
  proof's six bolts give the same kinds, codes, words, figures, leasts and allowances to the last bit (C30's *Changed* of
  30 November, `kerf/offline-13`). offline.12 (30 November 2026,
  `kerf/offline-12`, Kerf at e188a8175) added to offline.11 allowances that take in the gaps a
  face's own boundary may leave where its edges are tolerant (K-31, decision 11601), every kind of copy answering "derived
  from" alike, as what it copies placed again (derive-images, decision 32716; `PatternCopies`, `CopySource` and a step's
  `Derivations` are gone, none of which Swarf called), an exact `FullRound` that refuses where no circle touches (K-33,
  decision 11701; Swarf offers no full round), sweeps through several sections that pass through each, by length along
  the path, with `construction.sweep-misses-section` where one doesn't (K-35, decision 11801; Swarf's Sweep takes one
  profile, which is unchanged, and `Explain` says the warning for any other way in: C10's *Changed* of 30 November), and
  every distance search credited with the floor it proves (search-credit, decisions 11901 to 11906). Swarf compiled
  unchanged. Probed against offline.11, on 93 models (the 80 before, and single-profile sweeps along an arc and a spline,
  and copies by a pattern, a Mirror and a move with a fillet, a chamfer or a shell on a copy) the faces, edges and vertices
  come out alike in count, order, orientation and place, with the same volumes and areas to the last bit, made-by and
  selections; and Check fit's 42 cases give the same kinds, codes, figures and unproved leasts to the last bit, with only
  Kerf's allowances moving (C30's *Changed* of 30 November): narrower where a search now proves its floor (a nut in its
  trap, 1e-4 to 1.05e-7; a cone by a cube, 0.0002 to 0.000199, the one message Kerf's change alone moves), a little wider where Kerf
  adds a proved edge gap (threads in their holes, 2e-7 to up to 7e-7 at M12). Swarf now says each allowance rounded up and each least cut
  down (C30's *Changed* of 30 November), so the cubes' 1.00004e-7 is said 0.000000101 where it was 0.0000001. offline.11 (29 November 2026,
  `kerf/offline-11`, Kerf at 3151c8d4a) added to offline.10 sub-shapes listed once each by
  `IsSame` (K-32, its decision 11501: `Edges()`, `Faces()` and their kin listed by a 31-bit random hash alone, so about one
  pair in 2³¹ quietly lost one, as when a kept file once counted 18 edges where it has 19; request 58, pinned by
  `ListingTests`), a certified least in its proof of a thread's helical faces (K-30, decisions 11403 and 11406: at most
  about 5e-12 of the coefficients' sum below the exact least, where it was up to 2.6e-9), and parallel loops that no
  longer keep their caller's inputs alive. Probed against offline.10, nothing Swarf shows changed: on 80 models (every
  operation Swarf offers, new, joined and cut) the faces, edges and vertices come out alike in count, order, orientation
  and place, with the same volumes, made-by and selections; and Check fit's 42 cases (bolts in their tapped holes M3 to
  M12, coarse and fine, chamfered or not, in step, out of step and off the axis; pegs in holes, cubes and a cone; nut traps
  M3 to M12) give the same kinds, codes and words, and Kerf's figures, allowances and least bounds to the last bit. K-30's
  certified least moves Kerf's proof by under 2.6e-9, well inside the allowance it is read from, which is at least 2e-7
  (twice the model's tolerance, Kerf's decision 11402), so no proved figure changes; a searched pair's least is the
  search's, not the screw's. offline.10 (28 November 2026,
  `kerf/offline-10`, Kerf at f8b46d212) added to offline.9 what each new face, edge and vertex
  was derived from (K-26, `FacesDerivedFrom` and its kin, which Swarf doesn't use yet), a record of its own for `Loft`, and
  the owner's rule B for shells, by which an outward shell's rim is the shell's (C14's *Changed* of 28 November,
  `kerf/offline-10`); offline.9 (27 November 2026, `kerf/offline-9`, Kerf at 43afe6d47) added to offline.8 exact shells of tapered extrusions
  and a check of every other shell (K3f), rounded taper corners and `Edge.Degenerate` (K-19, which Swarf doesn't offer
  yet), and proved distances between a thread's helical faces (K-29: C10's and C30's *Changed* of 27 November,
  `kerf/offline-9`); offline.8 (27 November 2026, `kerf/offline-8`, Kerf at 0cc1dc904) added to offline.7 cheaper history that Trace reads
  after a transformation (K7c), tapers followed exactly with rule C at sharp corners (K3e), and its loud batch (a mesh's
  `proven`, inner overlaps under 0.001 at nought, an honest `DistanceResult.Allowance`, approximations kept past their
  tolerance said as `geometry.conversion-inexact`, an undecided classification, a fillet's corner filling measured: C10's
  and C30's *Changed* of 27 November); offline.7 (26 November 2026, `kerf/offline-7`, Kerf at d3cd51256) added to
  offline.6 the proved distances
  (`fix/distance-to`, `fix/distance-pairs`: C10's *Changed* of 26 November) and the controlled loft, which Swarf doesn't
  use yet; offline.3 (24 November 2026, `chore/kerf-0.10-offline-3`, Kerf at 947933aa8) carried K1a (closed meshes and
  the mesh writers) and K2 (the classifier's proved crossings, `Containment.Unknown`). **No build that needs this folder is shipped,
  tagged or released.** **When GitHub is back, undo it in one change,** once Kerf 0.10.0 (or whatever version carries
  #93 to #97 and the later offline merges) is on nuget.org:
  1. delete `nuget.config`;
  2. set `Kerf.Modeling` and `Kerf.Sketching` to that published version in `Directory.Packages.props`;
  3. build and run every test, and the kept files' check, against it: the published packages must give what the
     offline ones gave (anything else is a Kerf change to read, not to write over);
  4. read every comment and document that names "Kerf 0.10.0" or an offline build (`git grep -n "0\.10\.0"`) against
     the published version's changelog, and correct any that the release changed;
  5. strike this paragraph, and C3's "For the offline period" paragraph, through to "Undone" with the date, and mark
     request 15, and those answered "unreleased: 0.10.0-offline", done with the published version.

  Until then CI's "Rebuilt with a changed Kerf" can't pass (it checks Kerf out at the tag `v<the version Swarf uses>`,
  which an offline build hasn't got), and About says its Kerf isn't one of Kerf's releases, so links to no Kerf source:
  both right themselves with steps 1 and 2. And the README's "Building with a changed Kerf" doesn't work as written while
  `nuget.config` maps Kerf's packages: a source added by `dotnet nuget add source` has no mapping, so Kerf's packages
  never come from it. Until step 1, a maker adds their folder in `nuget.config` in place of `kerf-local-feed` (the
  README says so).

## Projects

**C6. Layers, with UI kept out of the core.** *Settled* (owner, 15 November 2026, in roadmap step 3; it was
*proposed*), with `Kerf.Swarf.Viewer.Web` added after spike B.

| Project | What it holds | May reference |
|---|---|---|
| `Kerf.Swarf.Core` | The sheet, values, the operation registry, the evaluator, saving and loading, C# export | Kerf.Modeling, Schematiq.Collections |
| `Kerf.Swarf.Scene` | A Kerf result turned into something drawable: meshes, edges, vertices, ids back to topology; a bounding-volume tree for picking on the CPU | Kerf.Modeling |
| `Kerf.Swarf.Viewer` | The view: drawing, camera, picking events. Knows nothing of the sheet | Scene, Avalonia |
| `Kerf.Swarf.State` | The app state and its commands, with no UI: the immutable state, the commands, the store that evaluates, the questions views ask of a sheet, the assistant's marks (moved out of the app in roadmap step 11) | Core, Scene |
| `Kerf.Swarf.Assist` | The assistant tools (C21): reading, editing, checking and drawing a sheet as text | State |
| `Kerf.Swarf.Cli` | The `swarf` command line over the assistant tools, published as self-contained single files | Assist |
| `Kerf.Swarf.Chat` | The chat panel's conversation with Claude (C21): the tools for the API, the loop, models and prices, the showcase, finding the key. No UI | Assist, Anthropic |
| `Kerf.Swarf.App` | The window shared by every head: sidebar, inspector, palette, chat panel | State, Viewer, Chat |
| `Kerf.Swarf.Theme` | Swarf's look (C16): the design tokens, the icons and `Ui`'s control builders, for the app and the VS Code viewer | Viewer, Avalonia |
| `Kerf.Swarf.Viewer.Web` | The viewer's browser drawing: the WebGL2 layer in JavaScript and the canvas host (needs `net10.0-browser`; added after spike B, so `Kerf.Swarf.Viewer` stays plain .NET for Bento). Built with the Razor SDK only to ship `webgl.js` as a static web asset | Viewer, Avalonia.Browser |
| `Kerf.Swarf.Desktop`, `Kerf.Swarf.Browser` | Thin heads (the browser head also references `Kerf.Swarf.Viewer.Web`) | App |
| `Kerf.Swarf.Show` | `Viewer.Show(part)` for makers' own C# programs (docs/vscode-extension.md): meshes the shapes and sends them, as a scene file (Scene's `SceneFile`), to the Swarf viewer in VS Code. A NuGet package | Scene, Kerf |
| `Kerf.Swarf.Show.View` | The viewer in VS Code: a scene's bodies listed beside the view, shown, hidden, focused and exploded, and picks described. Plain .NET, tested headlessly | Viewer, Theme |
| `Kerf.Swarf.Show.Web` | Its head in the webview: single-threaded WebAssembly, taking scenes and the theme from the page's script | Show.View, Viewer.Web |
| `vscode/` | The VS Code extension, in TypeScript with no runtime dependencies: the listener for scenes, `SWARF_VIEWER`, the viewer's webview, the commands | (the viewer head's published files) |
| Later: `Kerf.Swarf.Sketch` | | |

- **Core runs anywhere.** No Avalonia, so it can run on the desktop or, in the browser, in a web worker or on
  .NET's multithreaded WebAssembly. It does use tasks (C12). Where it schedules them is pluggable, so the browser can
  have fewer threads, or one, without changing the evaluator. *Confirmed by spike A:* multithreaded WebAssembly works
  with Avalonia 12 and keeps the page responsive while Kerf works in `Task.Run`; a VS Code webview needs the
  single-threaded build, where the page freezes while an operation runs. The web-worker alternative wasn't needed.
- **Viewer and Scene are the parts other hosts reuse** (Bento, VS Code). They must not depend on Core.
- *Added* (*proposed*, 3 December 2026, `kerf/offline-18`, with C32): one source file may be compiled into both Scene and
  Core where both need the same code and neither may reference the other: the box seam, `Kerf.Swarf.Scene/Boxes.cs`,
  internal in Scene and public in Core, linked by Core's project.

**C32. A box is read through one seam, and an unknown box is never a figure.** *Proposed* (3 December 2026,
`kerf/offline-18`, the coordinator's review of Kerf 0.10.0-offline.18's taking). Kerf gives a face it can't bound (a
damaged face, with an edge it can't read; Kerf's decision 12602) the whole space (±1e100) or an open box, an enclosure but
no size, and says nothing (Swarf's request 66).
- **Every read of a shape's box from Kerf goes through `Boxes`** (`Boxes.Of`, the tight box; `Boxes.Loose`), which gives
  it bounded or unknown (`Boxed`), computed once a part (by the part itself). So do the reads Kerf makes for Swarf with
  its own defaults: a view's tolerances (`Boxes.ViewTolerances`, Kerf's `MeshTolerances.For` where the box is known), a
  picture's (`Boxes.PictureOptions`), and a `Triangulate()` given none (`Boxes.Triangulated`). A source test
  (`BoxSeamTests`) finds any other, with its allowances counted and each given its reason; the seam is written into the
  exported C# where the exported code reads a box (C9).
- **An unknown box is never a figure.** `Boxed.Box` refuses (`swarf.box-unknown`) where it is unknown, so a node that
  needs a part's size (a through hole, a thread's reach, a pattern, a nut trap) fails saying why. A reader outside a node
  decides what unknown means for it, and says it: the view draws the part at a thousandth of its edges' extent and says
  so on its status line (and the rest of the model, the whole of a list, Show and the VS Code viewer likewise); the
  inspector and Measure give the size as unknown; the assistant is told where the part lies is unknown, and a picture
  drawn by the edges' extent says so; Check fit clears no pair by such a box and draws none; the face on the bed isn't
  turned onto by it, and an export turned for printing is set down by its mesh, or refused as STEP; a guide isn't drawn;
  a face of it picked is offered its rules but the one by its box's middle, and placing by or against it is refused;
  two such bodies are told apart by the rest of their prints, never by equal boxes.
- **A node whose result is such a part says so on its value** (`swarf.box-unknown`, a warning), so every head shows it.
  It gives way to Kerf's own warning when request 66 is answered.

## The sheet

**C7. The sheet is a structured program, and the source of truth.** *Settled* in substance (the three columns, rows
working on the row above, names for reuse, export to C#, control flow later). The detail below was *proposed*, and is
*settled* too (owner, 15 November 2026, in roadmap step 3):

- A sheet is an ordered list of **rows**. A row has a stable **id** (a short random string, never shown and never
  reused), an optional **name**, an **operation** with its **arguments**, and, for control flow, child **blocks** of
  rows.
- **Each argument is one of these:** a literal (a number with its unit, text, a vector), a **reference to a row by id**
  (shown by the row's name, so renaming is safe), **"the row above"**, or a nested expression such as an inline
  selector.
- **"The row above" is part of the structure.** If a row is inserted between, a row that takes the row above now takes
  the new one. This is deliberate, because it's how a recipe reads and how build123d's builders work. A row that must
  keep its input names that input.
- **Scope follows C#.** A name can be used after its row, in the same block or one nested in it. Names are unique where
  they are visible.
- **Names belong to their object** (owner, 16 November 2026). A name inside an object (`value.object`'s properties)
  is unique in that object, not the sheet, so a base and a lid can each have a row called `body`. It doesn't reach
  out of the object unless qualified by the object's name: from outside, `lid.body`, a path from the object's row. The
  inspector's picker lists such rows by that qualified name, so the two bodies can't be mistaken.
  Inside, a name is the nearest row of that name the row can see, its own object's first. The blocks of ifs, loops and
  functions share the names around them, as before. Generated names (`box1`) count only the names where the row's
  lives. In C#, where an object's rows are locals of one method, a repeated name takes its object's in front
  (`lidBody`).
- **`parent` and `root`** (owner, 17 November 2026; built 18 November). Inside an object, a reference can start from
  `parent`, one object out, or `root`, the top, to reach a name the object's own rows hide: `parent.body`. A reference
  is written in the fewest words that can't be mistaken, and read back the same way (`Scopes`); both words are reserved
  as names. (This note uses the old words, as above: an object is now a group, a row a node.)
- **A path names what it steps to; a rename rewrites it** (*settled*, 21 November 2026, by the session directing
  "Closing the gap", and reported to the owner; *proposed* the same day, fixing D5's known point in `docs/format-4.md`).
  A reference to a node is by id, so a rename never touches it. A **path** steps into a value by its parts: a group's
  node or a sketch's geometry or dimension by its **name** (`feature.drilled`, `outline.width`), a list's item by its
  number. That is by design, not a gap: a group's value is its named nodes and a sketch's parts its named entities,
  known by name wherever the value goes (through an if, a list, a function's input, where no id could say which node of
  whichever group is given), so names are the value's interface, as a record's fields are. So **every rename rewrites,
  in the same undo step, every path that reaches the node by its name**, at any depth (a selector's shape, a made-by
  step's maker, an expression's operand, a step's number), in the graph and in functions' bodies, walked as the graph
  was before (`References.Renaming`, from `Commands.Rename`, the one command every rename goes through: the graph's name
  box and F2, the assistants' `name` and the MCP's). A rename of the group itself, or of any node reached by id, changes
  only how the path reads. Nested paths follow at every level (`assembly.part.base`).
  - **What can't be rewritten is said, never silent.** A path in a function's body through its input (`@part.drilled`)
    means whatever group the call gives, and a path into what an if, a switch, a loop or a call gives can't be followed
    before the model runs: where such a path still says the old name, the rename happens, leaves it as it was, and says
    so, in the app's message and the tools' reply (`Told.Unfollowed`, `Telling.Unfollowed`): "1 input still says drilled
    where Swarf can't follow it to bored (…), so it was left as it was: …. If it meant this one, write bored there, or
    rename it back to drilled." It isn't asked first: a rename takes nothing away, and undo puts it back. It is said
    once, of the rename, and not carried into the edits after it (`Told.Inherited`). A function's body is named only
    where a call gives the input the renamed node's group, or something that can't be followed (another function's
    input, what an if or a call gives); where every call can be followed and none does, nothing is said.
  - **A list's item is reached by its number**, never its name (a list's value is its items in order;
    `kit.pins.large` is `swarf.bad-path`), so renaming a named item rewrites nothing, and its name may be taken away.
    Only a step that is a name counts as reaching a node by its name.
  - **The assistants' marks** (C21): a path rewritten by a rename doesn't touch its node. A maker's rename leaves the
    mark on an assistant's node whose path followed it, and the tools' `name` marks only the node it renamed
    (`Marks.Changed` reads a path brought up to the names now, `References.NamedAsNow`, as unchanged).
  - **A name a path reaches the node by can't be taken away** (`Commands.CheckName`): "\"drilled\" can't be taken away:
    moved reaches this node by its name, as feature.drilled. Give it another name instead, or choose moved's input
    again first." A path can name an unnamed node no other way.
  - **Copies.** A duplicate's or a paste's inner nodes of a group or a sketch keep their names (D2), so a path inside
    the copy, or from outside to the original, still names what it named; one copied before a rename and pasted after
    reaches the node by the name it has now (`References.NamedAsNow`, by id in the graph it was copied from). A name
    made unique on paste (`boss2`) is the pasted node's own, which no path yet names. Moves into and out of a group write
    paths again by `References.Rewrite`, as before; Group these and Ungroup (C15, 23 November 2026) by their own rule,
    below C15's table.
  - ~~**Known, older than this:** a sketch's entity removed in sketch mode or by the tools (`sketch_remove`), then
    another added (`sketch_add`), leaves a path from outside that named the first (`outline.upper`) dangling, with
    nothing said, and the node fails with the misleading `swarf.bad-path` ("Can't take .upper of an empty sketch…"): a
    sketch's entity removed that way doesn't leave a missing input as a delete does.~~ *Fixed, proposed* (21 November
    2026, `view/into-a-sketch-and-small-faults`): **a path into a sketch from outside reaches its geometry and named
    dimensions by name** for a delete (`Deleting.Plan`): `outline.top.length` and `outline.size` use `top` and `size`,
    so however one goes (its node deleted in the graph, a delete in sketch mode, which now asks about it, or the
    assistants' `sketch_remove`, and any other tool edit that takes nodes out of a sketch, from a chat, MCP or the
    command line, through `SketchCommands.Rewritten`), the input is left a missing input saying so ("Value needs a
    length: top was deleted."), and a line added later under the same name is another line, never quietly what the
    path meant. The tools' reply says what was left missing, as their `delete` does, since an assistant can't be asked
    first ("Left missing (1 input): 3 (span)'s value was outline.top.length."). For moving and renaming, a path into a
    sketch is still a use of the sketch.
  - *Proposed* (21 November 2026, the same branch): **a graph holding one id twice is refused, never edited.** No file
    can hold one (reading refuses it), but code can build one and a fault could, and then `Graph.Find` answers with one
    of the two: a move stepped for ever (`Moves.To` waited for the node to reach its place) and an edit threw from a
    table keyed by id. `Graph.HeldTwice` finds the first such id once for each graph; every edit (`Commands.Edit`,
    before or after), every move, the one writer of a sketch (`SketchCommands.Redrawn`) and sketch mode's delete refuse,
    saying "the graph holds two nodes with one id (…), which no file can hold … This is a fault in Swarf, not something
    you did" (`Commands.HeldTwice`); the assistants' tools give the same words as their refusal. A carry step that
    doesn't move the node ends the move too, as a fault.
- **References form a graph with no cycles.** The evaluator computes rows in dependency order, not only top to bottom.
- **Referring to an unnamed row** gives it a generated name (`box1`), which the user can change.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D1, pull request F3a): **"the row above is part of the structure" is
  reversed.** Every input that is another node's result is a reference by that node's id, and the model has no "node
  above" (the `Above` argument is gone from the model, the evaluator, the file and the export). The argument kinds are
  a literal, a reference to a node, a path from one, an inline call, a loop's variable and a function's input. What
  remains of "the node above":
  - **A default.** A new node's lead (C11) is given the node before it: the one it is added after; or, as the first
    node of a block, the block's owner where that is an if, a switch or a loop (C8), else the node before the owner
    (`Tree.Before`). Adding a node changes nothing else: nothing is re-linked. (`AddForSelection` still moves the one
    node below onto the step added, where its input can take what that step gives. That an added step takes its base's
    place for everything below, said, is D2's, with F3b.)
  - **A display.** Where a node's lead, or another solid or sketch it takes, refers to the node directly before it, the
    list joins the two by its rail (`Tree.Joined`, `Tree.Joins`). Only the lead is left out of the node's text; every
    other input, and any path, is written, and where an operation takes two shapes each is labelled with its
    parameter's name (`Cut: tool cyl`; `Cut: target cyl, tool plate`), so two rows that read alike use the same nodes
    in the same places. An unnamed node before reads "the node before", never its place (`joined to the node before`),
    and a selector whose solid was taken away reads `top edges of (no solid)`. The inspector always names the input, with an arrow at the node before; it
    has no "The node above" source. A run is adjacent nodes joined so, read from the references, and moves together.
    The rail is for the lead and for solids and sketches, not the lead alone as D1 has it, until each operation's lead
    is the right one (F3b, F5): a Cut's tool, and a selector's solid, are joined today and stay so.
  - **Names on demand.** A reference to the node directly before, in an input the rail shows, needs no name: the row
    writes it "the node before". When an
    edit leaves any other reference to an unnamed node, the node is named in the same undo step (`Names.OnDemand`).
  - **Delete** hands nothing on: each input that used the deleted node is taken away, and its node says what it needs.
    An input whose parameter has a default would then use the default unseen, so that input keeps its reference, and
    its node says the node it used isn't in the graph, until D2's delete (asked first, handing on: F3b). A reference
    to a node that isn't there can therefore still be made, and the file still reads and saves one (C13).
  - **Moving a node on its own** (Shift; the assistants' move) keeps its meaning until F4's splice: the inputs that
    work on the node before follow the new order, asked about first. A reference to the node directly before can no
    longer be told from what was "the row above", so one made by name follows too.
  This reverses a choice that was deliberate when written (how a recipe reads, and build123d's builders): the default
  keeps the recipe, and the wiring, once made, is recorded, so nothing changes meaning unless an edit changes it and
  says so.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D2 and D13, pull request F3b, 20 November 2026):
  **adding, deleting and duplicating say what they change.** This replaces, under the bullet above, "Adding a node
  changes nothing else", `AddForSelection`'s one node below, and all of **Delete**; the rest of that bullet stands.
  The standing rule: after any add, delete or duplicate, no node uses something different without the maker having
  been told or asked. A test keeps it (`EditSweepTests`): on every example and a graph with an if, a group, a loop, a
  list and a function, every node is deleted, duplicated, and has ten kinds of node added after it and into each of
  its blocks, and every node that then uses something different, or whose result changed, must be one the edit
  reported, or follow from one.
  - **Add, the lead** (rule 1, `Chains.Lead`): a new node's lead is the node it is added after, if that gives what the
    lead takes (a group counts as its shape); else the nearest node above in the block that does, so Numbers and
    selector nodes are stepped over. With none in the block: from a group or a list the search carries on above the
    owner; in a branch or a loop's body it is the owner (what the block works on, C8); in a function's body, the
    function's first input, if that fits. Still none, and the lead is left missing: the node says what it needs.
    What an if or a loop works on is a shape, never a number above it. Edges or faces that aren't the lead (a
    fillet's) are selected from the lead's solid, so the two can't part.
  - **Add, a Boolean's target** (rule 2, `Chains.Target`): a Join, a Cut and an Intersect lead from their **tool**
    (C11), and their target is the nearest solid above the node that isn't on the tool's own chain (the tool, its
    base, that node's base, and so on) nor a later version of the tool (a node whose own chain runs back through it:
    a moved copy of the pin is never what the pin is cut from). Only those are left out; a solid the tool merely
    refers to is a fine target. With the tool given from further up (an assistant's), the walk still starts at the
    Cut, not at the tool, as tools are often made first. The inspector offers **Swap** (`Commands.Swap`): what took
    the old target's place below the node (rule 3) goes back to it, where it is still as the add left it (found in
    the add's account, `Told`, on screen or kept in the history), the new target's place is taken, and that is said
    as an add is ("1 input now uses cut1: lifted. 1 input goes back to pin: moved."). The sketch Booleans, which D12
    merges into these, follow the same rule.
  - **Add, the timeline** (rule 3, `Chains.TakePlace`): a node with a base (C11) takes its base's place for everything
    below it: every plain reference to the base in the nodes after it in its block, and in whatever is nested in
    them, becomes a reference to it (targets, tools, leads, a selector's solid, From). Never changed: a path into the
    base (`plate.length`), and any reference from outside the node's block. The base may be a node, the block's owner
    or a function's input. A node with no base changes nothing below it, ever (rule 5).
  - **Said, not asked** (rule 4, `Told`, `Telling`): "2 inputs now use fillet1: boss's face, part's target." A node is
    named alone where its lead changed, else with the input; a selector of the same solid as a changed lead is the
    same change. Each can be put back from the message (`Commands.PutBack`, an undo step of its own) while it is still
    as the message left it, and its button says "changed since" once it isn't (`Commands.Applies`). The message and
    its rows' marks stay until it is dismissed or another edit that says something replaces it: a selection, a change
    of view or an edit that says nothing leaves it (the review of F3b). Undo and redo bring back the account of the
    graph they go to (`Step`). "Nothing uses fillet1." is said of a new node that
    nothing uses and that isn't the last of its block. One undo step. **A node a message names is named** (names on
    demand), in the same step.
  - **Delete** (`Deleting.Plan`, `Commands.DeleteNode`): a node nothing uses is deleted at once. Otherwise it is asked
    first (the rule at the top), naming each user and what becomes of it: "Delete cut1? fillet1 will round plate
    instead." (`Parameter.Verb` is the word; without one the input is named: "cut1's tool will be pin instead".)
    Plain references to it become its base, where it has one and the kind fits: its target, not its tool. Every
    other use (a path into it, a use its base doesn't fit, any use of a node with no base) is taken away, and that
    input says what it needs. Where a default would otherwise stand in unseen, or the input may be left out (From),
    or the node is a sketch's (a dimension with no value measures, so a value left out would stop driving the sketch
    in silence; `Deleting.Keeps`), it becomes a **missing input** (`Missing`): what it was and what was deleted,
    always its node's own error (a sketch with one fails, naming the dimension)
    (`swarf.missing-input`: "Length needs a length: plate was deleted."), never the default. An expression goes
    whole; a vector keeps its other numbers; a selector keeps its steps and what it selected, without its solid.
    Afterwards, what only the deleted node used is said: "Nothing uses cylinder1." With "Don't ask again", all of it
    is said afterwards instead. **A reference to a node that isn't there is never left in the graph** (C13), by this
    or by removing a switch's case or a function's input, which take uses away the same way. The question is worked
    out again when it is answered (`MainView.AskThenApplyAsync`): if an edit came meanwhile (a live assistant's) and
    the delete would now do something else, it is asked again.
  - **A switch's case** (the review of F3b): removing one is asked (`Deleting.PlanCase`), as one delete of its nodes
    with one account of every input handed on or left missing, and what the switch then gives for that value: "Remove
    switch1's case a? for a, switch1 will give its default instead." Adding one is said ("switch1 has a new case b:
    for b it now gives what switch1 is given (plate), not its default."). An empty case beside an empty default
    changes nothing, and neither is asked or said.
  - **A function's input removed** (`Commands.PlanFunction`): said, naming each use in the body left missing and
    each call that gave it ("2 inputs are missing, as Hole's input radius was removed: …"); asked first where a call
    gives it, since the maker chose what that call is given.
  - **No edit leaves a graph that can't be saved** (the review of F3b): the store checks every edit's graph as
    reading a file would (`GraphFile.Fault`) before making it, and refuses one that would turn a graph that saves into
    one that doesn't, saying so as a fault in Swarf (`AppStore.Refused`); the tests' stores throw instead
    (`AppStore.Strict`). It costs about 0.1 ms on the largest example, so a drag's many edits can afford it. The
    assistants' tools check the graph a call would leave the same way, and refuse the call with the check's words.
  - **The last node of a block is its owner's result** (the review of F3a): an if's branch, a loop's body or
    condition, a function, a group's shape; and every node of a list is an item. Adding one is said ("eased's then
    branch now gives fillet1."), deleting one is asked ("… will give what eased is given (plate) instead."), and a
    copy that becomes one is said (`Chains.Decides`, `OwnerChange`). The graph's own last node isn't an owner's: it
    is deleted at once, as D2 has it. Adding to or deleting from a list writes the references to its other items
    again, so each still reaches the item it reached (`References.Rewrite`).
  - **The same part twice in a List** (*settled*: the owner's ruling, 24 November 2026; narrowed in its own spirit by the
    directing session's review, 25 November 2026; `graph/part-used-twice-in-a-list`, draft 34). **Every node of a List
    stays an item.** But a later item that carries an earlier item's part on puts that part in the model twice (moving one
    part of a two-part model left three bodies, with nothing said), so it is **warned of** (`swarf.part-again`,
    `PartAgain`), on the later item, naming the part and the items: "lid appears twice in parts: as item 2, and as item
    3, moved, a Move of it." Items are numbered from 1 there, as the graph's labels number them. The evaluator says it after
    each run, from what ran, on the item's result, so the problems list, the inspector, `check` (the command line's and
    the assistants') and every kept file say it alike.
    - **Only a List shown as the model** is asked: the model's end, **as it ran**; a List, or a Group's shape, that is an
      item of one, and so on in; the taken block's result of an if or a switch that is one; a **Push**'s list and its item
      (both are in what it gives); a **loop**'s result, its last pass's, and its **running result followed back**: inside a
      pass, the loop itself (as a Push onto it, an off node handing it on, or a block that gives what it works on refers
      to it) is the pass before's result, and before the first, its From, so a loop that pushes each pass onto its running
      list shows every pass, and its From (proposed, 25 November 2026, `fix/review-follow-ups`; one rule, after a review
      found a Push-only rule missed a running result handed on); a function's body's result where a call of it is one. The
      end is found by **one rule, `ModelEnd`, which the view reads too**
      (`Shown.End`): the last node that gave a part, or a List or a Group holding one (`ModelEnd.HoldsPart`; one off
      handing such on), going back past what gave something else; where a node hasn't been worked out, or failed, by what
      the graph says it gives (`Gives.Part`). So the evaluator says the warning **once the run is done**, from its results,
      and what is shown and what is warned of can't disagree. Before anything has run (what the commands ask of the
      graph), `Gives.Part` alone decides, an if, a switch or a loop giving a part only where every block that gives
      anything gives one (its From standing for an empty block, and for a loop, which may run no passes), and what can't be
      told counting as no part, so it stays on the List: a mistake there is a false alarm, never silence. A List given to an
      operation (a Loft's sections, a Cut's or a Join's tools, a Hole's points) is **data**: its items are the
      operation's to use, never bodies of the model, and never warned of. A Push is not such an operation: the list it is
      given, with its item after, is what it gives, so where that is shown, both are (proposed, 25 November 2026; before,
      a `push` was listed here as data).
    - **The same part again** is an item whose result **carries an earlier item's shape on**, as a delete and a suppress
      judge it (D1, `HandingOn.BaseOf`): a built-in step whose base is a plain reference to that item (a Move, a Rotate, a
      Scale, a Place against of it; a Fillet, a Chamfer, a Shell or a Draft of it; a Cut, a Join or an Intersect with it
      as the target; a feature joined to or cut from it); a **Group** whose shape, or a **List** one of whose items,
      carries it on; an **if, a switch or a loop** every one of whose blocks that gives anything gives what carries that
      same part on (an empty block gives its From; one with neither gives nothing); a **call** of a function whose body's
      result carries on the input it is given ("a call of Raise on it").
    - **Not the same part again**, so never warned of: an item that uses an earlier one only as a **tool** or a
      reference (a Cut's or a Join's tool, the face a Place against goes against, a sketch on its face, a plane or an axis
      of it, a measurement or an expression of it), or **reads** it to make something else (a function whose body makes a
      new part, an if one of whose branches does): what it makes is another part. An item whose purpose is to **copy**
      (`Operation.Copies`: Mirror and the three Patterns), a copy from the start. An item **kept as a copy** while that
      mark holds (below). A **suppressed** item. A **path** into an earlier item (a group's named node, `bracket.body`),
      which needn't be the part the List shows. Working on a reference image, which is never part of the model.
    - **A run** of items each carrying the one before on (the bracket, turned, then moved) is one part shown that many
      times: said once, on the last of the run (its **tip**), naming each item ("bracket appears 3 times in parts: as
      item 1, as item 2, turned, a Rotate of it, and as item 3, moved, a Move of turned."). Two items carrying one
      earlier item on are two runs, each warned of.
    - **In a function's body**, a List shown as the body's result is said **on every one of the graph's calls that shows
      it**, naming **the function whose body holds it** and the functions the call goes through to it: "In Pick's body
      (through Top, then Outer): …". What is in a body is shown, and read by the problems list and `check`, only through a
      call. Each call's body is walked **by its own run**: the body's nodes that ran for it (`Run.Ran`, kept by the way a
      block ran, each call and each loop's pass in it, "c0/inner", "again#1/pick", `ModelEnd.Way` and `ModelEnd.Pass`), so
      a call whose if took the branch giving the List warns and one whose if took the other doesn't, whatever their order.
      A call in a loop is walked for **each pass the loop shows**, each pass by what ran in it: its last alone for a loop
      whose result leads nowhere back, as its result is the one given on; and each pass its running result leads back to
      (proposed, 25 November 2026), so an earlier pass whose call gave the List twice is said on the call. Where what shows
      it in an earlier pass (the item of a List of the graph's own, or the call) has the last pass's result "not taken",
      it is said **on the loop**, "In an earlier pass of again: …", and answered where it would have been. Where a call's
      or a pass's run isn't known (none of its nodes ran, or the loop failed), it is walked from the graph, every block,
      once, its running result then its From, so a mistake is a false alarm. A running result followed back walks one pass
      at a time without the walk's stack, so a thousand passes cost a thousand steps.
    - **A call's warning is answered in the function's body, never on the call**: an answer there changes every call of
      the function. The call's warning says so ("Open Pick (edit the function) and answer it there, on moved: …"); the
      inspector shows Edit it in place and Keep both only on a List's item; on a call both are refused, saying the same.
      While a function is edited, its body's own Lists are said on their items, by the preview's run, where they are
      answered.
    - **While a run goes**, a node whose result comes back the same as in the last finished run (or from the cache)
      **carries over** what that run said of it, so the warning and its two answers don't vanish from the problems list
      and the inspector until the run is done; the pass after the run confirms it, says it anew or takes it away. A result
      that has changed drops it until then. The evaluator does this, never the store, which holds and refuses nothing for
      something pending.
    - **Edit it in place** (`Commands.EditInPlace`; `edit_in_place`, `swarf edit-in-place`): the run becomes one item, the
      tip, named as the part was. The part as first given, and any steps of the run between, move out of the List, the part
      named `bracket_drawn` (free where it goes), as Place against's "in an item's place" names it, so deleting the step
      afterwards puts the part back in its slot as that does. Where it can, **the tip takes the part's slot**, so the List
      keeps its order; where from there it couldn't see what it uses (the canonical `[plate, peg, holed = Cut(plate, peg)]`,
      whose Cut would lose sight of the peg), **it keeps its own slot**, and that is said. They go **just before the
      innermost** List or Group round the run from which every reference is still seen (a part that uses a member of the
      Group round its List stays in that Group), never into a List's items, where they would be bodies again.
      **Everything else keeps its meaning:** every reference is written again to reach the node it reached
      (`References.Rewrite`), so a Cut by the bracket as drawn still cuts by it, `parts[0]` that was the bracket as drawn
      becomes `bracket_drawn`, and a place after the run counts one fewer; only the List, and what uses it whole, changes.
      *Unlike* a step added in an item's place, which is new and so takes the item's place for what follows it (D2): here
      nothing is added, and no node comes to use something else ("Nothing else uses anything different."). One edit, one
      undo step, said. **Refused**, in true words and changing nothing, only where no such place keeps every reference
      (the part uses another item of the List, so can't leave it): "moved can't be edited in place: plate uses hole, which
      it couldn't see from anywhere it could go. Keep both instead, or draw plate outside parts."
    - **Keep both, it's a copy** (`Commands.KeepAsCopy`; `keep_as_copy`, `swarf keep-as-copy`): the tip is kept as a
      copy **of the part it was answered for**, `"copy": "id"` on its node in the file (`Node.CopyOf`; draft 34, written
      only where there is a mark, so every other file reads as before), and the warning goes. It changes nothing the node
      computes, nor the exported C# (no change to C9). The inspector says so on the node ("Kept as a copy: …") with **Not
      a copy** to undo it; `show` marks it `[kept as a copy]`. Only an item that is the part again can be kept so (refused
      otherwise, saying so). Keeping the tip of a run of three as a copy leaves the run before it, which is warned of in
      turn: each is the maker's to answer.
    - **A copy mark records what the node is a copy of, and counts only while that is true** (the review's ruling, 25
      November 2026): it holds while what it names is an item of the same List and either is the part the node carries on
      (Keep both) or carries that same part on itself (an automatic mark, below). So an automatic mark **lapses** when its
      original is no longer an item of the List (deleted, moved out), and any mark lapses when the node's base changes to
      another part. A lapsed mark is kept in the file as it is (a node it names that has gone included) and **warns
      again, in the same words**; `show` marks it `[its copy mark has lapsed]`; Keep both answers it afresh.
    - **Duplicate and Paste** in a List keep the copy they make as a copy **of its original** where the mark holds (a
      copy of `moved` beside it), so a duplicate is never warned of while its original is there; copies carrying each
      other on (a bracket and its Move duplicated together) are that copy again, and are said as any item is; a copy
      pasted where its original isn't is no copy kept. What was **cut** (`Clip.Cut`, Ctrl+X) is the node moved, not a
      copy, so pasted into a List it is warned of where it is the part again; a clip from a cut whose delete the maker
      declined is still taken as cut, so its paste errs towards the warning.
    - Both answers are the inspector's buttons under the warning (named for assistive technology by their words), and
      the assistants' tools; not palette commands, since they answer one warning on one node.
    - This settles the owner's question left open by "in an item's place" (below, 22 November 2026): a step added to an
      item by the triad or Place against still takes its place, as built; any other step added to an item is an item of
      its own, warned of where it is the part again.
  - **Suppress** (*proposed*, 22 November 2026, `format-4/suppress-a-node`; `Commands.Suppress`, the inspector's
    Suppressed, Ctrl+E): a step of the model switched off without being deleted, every value kept, and switched back
    on as it was. It is left out by the delete's own rule (`HandingOn`, which `Deleting.Plan` asks too): its base is
    handed to every whole use; where a delete would leave an input missing, the node using it is **off with** it, and
    hands on its own base by the same rule, so a deliberate act never fills the problems list with errors. Off is
    worked out from the graph (`HandingOn.Offs`), never stored. Only a whole step can be: never a sketch's own
    geometry, constraints or dimensions. An ordinary edit, one undo step, never held or refused for a state. The
    detail is D2's "Suppress" in `docs/format-4.md`.
  - **Duplicate** (`Commands.Duplicate`, Ctrl+D): a copy directly below the original, which nothing takes. Every node
    in it has a new id; references into the original (plain and by path, a block's to its owner, a loop's variable,
    a sketch's constraints and dimensions, a selector's solid) point into the copy; references out are kept, with
    each selector's remembered selection. A named node's copy takes the next free number (`holes2`, `fillet2`);
    inside it, a group's and a sketch's nodes keep their names, and the named nodes of an if's branches or a loop's
    body each take their next free number. A parameter's copy is a parameter; the assistant's marks aren't copied.
  - *Until later pull requests:* a Sketch has no plane until F11, so "boss's plane" is today a Place's plane (a face); Fillet, Chamfer, Shell and Draft still take a Shape, their lead and base, with their selector kept on the
    same solid, until a selection carries its shape (F5); a new Fillet still selects the top edges (D7, F5); and no
    selector step names a node until the made-by step (F14), so nothing of a selector but its solid can change here.
    Move, Shift-move and paste are unchanged (F4). *(F4 has since changed them: the bullet below.)*
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D2, pull request F4, 20 November 2026): **a plain
  move never changes what a node uses, Shift splices, and paste follows duplicate.** This replaces, under the first
  bullet above, "Moving a node on its own", and the rest of "the row above" as a rule for moves: a run is a picture.
  The standing rule now covers moves and paste: after any move, splice or paste, no node uses something different, or
  gives a different result, without the maker having been told or asked. `EditSweepTests` keeps it: every node moved
  to every place it can reach, plainly and spliced, and by the keys' steps; the assistants' move; and every node
  pasted after every node.
  - **A plain move** (`MoveMode.Carry`: the assistants' `move`, and in the app Ctrl+Shift, Cmd+Shift on a Mac, with a
    drag or the arrows; a plain drag and Alt+arrows take the whole run since, `MoveMode.Run`: the next *Changed*
    bullet): every reference stays. A node can't
    sit above what it uses, so going up it collects what it uses as it passes it, and going down it pushes along what
    uses it, from the real dependencies alone (`Dependencies`, references followed through paths); nodes joined by the
    rail no longer move as one (`Moves.Run` is for the rail only; *changed* since for the app's moves, which take the
    whole run: the next *Changed* bullet), and nothing pins a block's first node. Into and out
    of groups, lists, ifs and loops, references are written again (`References.Rewrite`); a move that would leave a
    node unable to reach what it used (into an if or a loop, a node used from outside it; a node below what it uses;
    a node out of the loop whose count it takes; a node referring to its loop's running result out of it) is refused,
    saying why and, where the node can be spliced, offering Shift. A move that changes **what a block gives** (an if's
    branch, a switch's case, a loop's body or condition and a function, their last node; a group, its shape; a list,
    its items in number or order: `Moves.Owners`) is **asked first** ("Move box2? test's then branch will give eased
    instead."), as the change is to a result the maker didn't touch. Until F4 such moves were refused without Shift,
    and a group's shape changed with no word.
  - **A splice** (`MoveMode.Splice`, `Moves.Splice`: Shift with a drag or Alt+arrows) is a delete followed by an add,
    by the same code: taken out as `Deleting.Plan` takes a node out (its users handed its base, or left missing where
    it doesn't fit), and put in where it lands with its base given by the add's rule 1 (`Chains.Above`, `Chains.Fits`;
    for a Join, a Cut or an Intersect, the target by rule 2, `Chains.Target`), then taking that node's place for
    everything below by rule 3 (`Chains.TakePlace`). One account (`Told`, `Moved`), an input handed on and given the
    node again being no change. **Asked first**, naming every input that changes, in worked case 10's words: "Splice
    fillet1? fillet1 will round plate; cut1 will cut from fillet1." (`Telling.Will`, shared with a delete's question).
    Only a node with a base can be spliced; one with none, or where nothing above its new place gives what its base
    takes, is refused, saying why, and no input is taken away in silence (an If's From at the top of a block was).
    A drag works the splice out from where it began to where the node is, never one splice on another.
  - **Paste** (`Commands.Paste`, `Clip`; Ctrl+C, Ctrl+X, Ctrl+V, Cmd on a Mac) follows duplicate, sharing its copying
    (`CopyOf`): new ids, references inside pointing inside, references out kept where they can be seen from where it
    lands; after the selected node, which nothing uses. A name free there is kept (a cut node pasted keeps its name);
    one taken takes its next free number. A reference out of it that can't be seen there (below, inside another's
    block, in another graph; a loop's count or a function's input outside them) is taken away and said ("1 input is
    missing, as what it used can't be seen where it was pasted: box2's height"); where a default would stand in, as a
    missing input whose words say why (`Missing.Gone`, "can't be seen where this was pasted", C13). The clip is kept by
    the view, not the document, so it can be pasted into a graph opened since; the app has one graph to a window, so
    there are no two open at once. Cut is copy, then delete as Delete does. A paste is said, not asked, as a duplicate
    is. A reference to a node that held the original but doesn't hold the copy, or the other way round, is taken away
    too, as it would mean something else (an If's or a loop's block's start inside it, its result outside). A pasted
    call means the function it called (`Commands.SameFunction`: the same inputs, and the same body but for ids): where
    the graph has none of that name, the function comes with it; where it has another, the copied one comes under a
    free name ("Hole2"), and that is said (`Told.Functions`). Bringing it was chosen over refusing, as a refusal would
    leave no way to bring the call across at all, and the copy is said by name, so the maker can delete it or point
    the call at the graph's own.
  - **No reference a node can't see** (C13): the file's check refuses one, so the store refuses any edit that would
    make one.
  - **The parameters' order is said.** The C# export's method takes the graph's parameters in the graph's order (C8),
    so any edit that puts them in another order, a move above all, says so in its account (`Told.Parameters`): "The
    exported method's arguments are now holes, length."
- *Changed* (owner, 20 November 2026; `docs/format-4.md`, D2's Move): **a plain move takes the whole run.** *Settled*
  by the owner: dragging a run by its middle takes the whole run, head and tail, as one block in its order, so what
  the maker sees as one thing moves as one thing. It is still the plain move: no reference changes, and what the run
  uses is carried up and what uses it pushed down as the order requires (`MoveMode.Run`, `Moves.Step`, `Moves.To`,
  `Moves.Into`, `Moves.In`, `Moves.Out`, `Moves.Dropped`). This replaces, in the F4 bullet above, "nodes joined by
  the rail no longer move as one (`Moves.Run` is for the rail only)" for the app's moves. `EditSweepTests` sweeps
  every node of a run moved with its run, by its head, its middle and its tail, to every place and by every key, and
  keeps that no input changes and the run lands whole. The particulars, *proposed* for the directing session to settle,
  are *settled* (21 November 2026, by the session directing "Closing the gap", and reported to the owner), and the
  Ctrl+Shift keys for one node as it is, left then for the owner, are *settled* by the owner's ruling of 24 November 2026 (C15):
  - **The run** is what the rail draws (`Moves.Run`): the adjacent nodes through the node, each working on the one
    before, within its block. A Number between two steps ends it, and so does a second node working on the same one
    (that node is pushed along as what uses it, if the run goes down past it). An Edges node of the step before and a
    Fillet of its edges after it are joined, so in it. It never crosses its block's edge: the node holding a group's,
    a loop's or an if's block isn't in the run inside it, and a run that is the whole block moves out whole, what the
    block then gives asked about as before.
  - **One node without its run** moves two ways, as a maker may want either: **as it is** (Ctrl+Shift, Cmd+Shift on a
    Mac, with a drag or the arrows; `MoveMode.Carry`), nothing re-linked, so the run may be left split with every
    input as it was; or **spliced** (Shift with a drag, Alt+Shift with the arrows), asked first. While dragging, the
    lifted rows show which is about to move (the whole run, or the one row), and the legend names all three. The run
    held is fixed when the drag starts.
  - **A step passes a whole run** (the review of #186): the app's step passes the whole of the next run in its way,
    so no step leaves another run split; it passes one node of it only where part of that run is needed above what
    moves, or needs it below.
  - **Alt+arrows** do what a drag does: Up and Down move the run a step; Right takes it into the block above its
    head; Left takes it out of its block.
  - **Said after it:** "Moved 3 nodes, the whole run eased is in: plate, eased, softened. To move eased without its
    run: Ctrl+Shift with the arrows or as you drag moves it as it is; Shift splices it." (the splice only where it can
    be spliced), with anything carried named too, a drop saying what its steps would have. Asked before it, where
    what a block gives changes: "Move 2 nodes, the whole run eased is in (plate, eased)? …". A move that stopped short
    says so as a warning (`MoveOutcome.Stopped`).
  - **The assistants' `move`** stays a move of the one node named, carrying only what the order requires, its reply
    listing what came with it (`MoveMode.Carry`): an assistant names nodes, and nothing moves for it unasked and
    untold.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D4, pull request F5, 20 November 2026): **a
  selector's shape is the one reference.** The argument kinds gain a **selector** (`Selector`, C14), in place of the
  inline call that wrote one. Fillet, Chamfer, Shell and Draft take no Shape (C11): they lead from their selector, and
  the shape they work on and carry on is the one the selection is of, the selector's `of`. So where the bullets above
  speak of a selector's solid kept beside a Shape, there is now one reference to read and to change, and nothing keeps
  two in step. This replaces, in the F3a bullet, "a selector whose solid was taken away reads `top edges of (no solid)`"
  and the rail's "a selector's solid"; in the F3b bullet, rule 1's "Edges or faces that aren't the lead (a fillet's)
  are selected from the lead's solid", rule 4's "a selector of the same solid as a changed lead is the same change",
  the delete's "a selector keeps its steps and what it selected, without its solid", and the first two clauses of
  "Until later pull requests" about the four operations. The rest stands.
  - **The lead of the four** (rule 1, `Chains.Fits`): the node before, if it gives edges or faces of the kind wanted
    (an Edges node: the Fillet then takes that selection by reference) or a solid; else the nearest above that does. A
    sketch is stepped over, as a Number is, since these four reshape solids; an Extrude or a Thicken, which carries
    nothing on by its faces, still takes a sketch's. Given a solid, the input is a selector of it, with the default
    rule (the top edges or faces; a Draft's sides), owed what that selects by the graph the node is added to (C14).
    F5 doesn't change that a rule is chosen for a new node: D7's "no selection is chosen for the maker" is F7's.
    The inspector's "A selector" follows the same rule (`Selectors.New`, `Selectors.Takes`): for these four, the
    nearest *solid* above, never a sketch.
  - **A named selection given to one of the four** (recorded with the review of F5; D2 rule 1, D4): the Fillet
    takes the Edges node by reference; its base is the solid that node's selector is `of`; and it can't be
    spliced, since a splice gives a node another base and this one is the Edges node's to say, in a selector other
    nodes may share. To change the solid, change the Edges node's Of, which the inspector says beside the input.
  - **A new Edges or Faces node** holds a selector of the nearest solid or sketch above it, never a reference to
    another selection, with no steps (all of them), as before.
  - **The base** (`Chains.BaseOf`, `Chains.ShapeOf`): for these four, the reference in the selector's `of`; where the
    input is a reference to an Edges or a Faces node, that node's selector's `of`. `Chains.WithBase` sets it, and
    gives nothing where the selection is a named node's, whose shape is that node's to say.
  - **Rule 3, duplicate, paste, renaming and removing a function's input** read and write everything a selector
    refers to (its `of`, and each argument its steps hold: which group, from a number or a loop's pass) as they do
    any reference, through one traversal (`Nested`): an added step takes its base's place in every selector of
    that base below it; a copy's selector of a node inside the original selects of that node's copy, and keeps what
    it selected when made. A step taking a place is the one traversal that leaves alone a node a selector's step
    names for what it made (D2.3; `SelectorStep.Maker`, F14's made-by).
  - **Delete, and a paste out of sight:** a selector whose shape goes, with nothing to hand on, keeps its steps and
    what it selected, and its `of` becomes a missing input (`Missing`; a paste's says "can't be seen where this was
    pasted"). Its node fails with `swarf.missing-input`: "The selector's shape needs a solid or a sketch: plate was
    deleted." Before, the selector lost its solid and the node said it needed a Shape. A number a step took goes
    the same way: the step keeps its place in the rule, says what the number was, and the node fails with "A
    group's place needs a plain number: count was deleted." A selector inside a call (a plane moved off a face)
    still goes with its whole input, as an expression does. The question says what is so ("top will have no shape
    to select of", never "top's selector will be missing"), and a missing input is said once: "Its shape is
    missing: post was deleted.", adding what it was only where that says more than the name of what went.
  - **What an edit leaves unused is said** (D2, rule 4, for every edit; the review of F5): an edit that leaves a
    node with a result nothing uses, not the last of its block, says so by name when it took what used the node
    away (always) or made a step pass it over (a step after it whose base is an earlier version of the same shape):
    "Nothing uses drilled now: rounded works on plate, the step before it." (`Deleting.LeftUnused`,
    `Deleting.PassedOverBy`, `Telling.Unused`; found in `Commands.Edit`, so every edit is held to it, and across a
    whole call of the assistants' tools.) Said at the edit, in the app's message and the tools' reply; not a
    standing warning. **Passing over is judged by what the edit did, not by whether the node was in use before**
    (the third review of F5, 20 November 2026): the step passes the node over after the edit and didn't before,
    because the edit made the step, gave it another base or put it after the node (`Told.Passing` names it). So a
    Join of a new `peg` to `plate`, after `drilled`, says that `drilled` is passed over, though `peg` had left it
    unused already; that was silent. Not said: a node that is last, or unused already, when what the edit puts
    after it begins something else (a Cylinder after the plate), which is how a model is built; and a branch the
    edit didn't make (a step that passed the node over before the edit too).
  - **Said in one input:** an add, a delete, a splice or a Swap that changes which solid a Fillet works on is one
    changed input, its `edges`, said by what the node does ("fillet1 will round plate instead"; "eased will have
    nothing to round") or, where no verb says it, by the selector whole ("raised's faces will be top faces of
    plate instead").
  - **Rows:** a selector joined by the rail to the node before reads without its shape (`Fillet: top edges, 1 mm`);
    any other names it (`Fillet: top edges of plate, 1 mm`); a missing one says what it was (`Fillet: top edges of
    (missing: was plate), 1 mm`); one with no rule says so (`Fillet: no edges chosen yet, 1 mm`).
  - **A splice** changes the one input (`Chains.WithBase`), and the node keeps its own steps and what it selected
    when made, so a spliced Fillet whose edges are now others warns as any changed selection does. A node whose
    edges or faces are an Edges or a Faces node's can't be spliced, and says so in words a newcomer can follow:
    "fillet1 can't be spliced: its edges come from edges1, and edges1 says which solid they are of. To work on
    another solid, change edges1's Of."
  - `EditSweepTests` holds all of this: Chamfer, Shell and Draft are among its kinds of node beside Fillet, and a
    ninth graph has an Edges node a Fillet takes by name, a Chamfer, a Shell, a Draft and a Faces node an Extrude
    takes. A tenth, "driven", has what the review of F5 found none held: a selector whose step takes a reference
    (which group, from a Number), an Edges node two operations share, and a selector in a loop's body and in a
    function's body. Its graphs are given what their selectors selected first, as the store does (C14), so a
    warning that goes isn't read as a change nobody said.

**C8. Control flow and functions map one-to-one to C#.** *Settled* as a goal and in the detail below (owner, 15
November 2026: the detail in roadmap step 3, loop semantics, lists and objects at the start of step 9). Built later (roadmap step 9), but the model allows for it from the start:

- **Settings constants (parameters):** rows flagged as parameters. They are shown together for quick changes, and
  become the parameters of the exported method.
- **if/else and switch:** blocks; the result is the result of the branch taken.
- **for, while and until:** blocks with a loop variable. *Settled* (owner, 15 November 2026, at the start of roadmap
  step 9; it was *open*):
  - **A running result.** On the first pass, "the row above" for the block's first row is the row above the loop; on
    each later pass, the previous pass's result. The loop's result is the last pass's. A list is made the same way, by
    pushing onto a running list (lists are a value kind, below).
  - **for counts:** its variable runs from 0 to count − 1, a plain number the block's rows can use by name. No
    from/to/step ranges for now: a count is always exact.
  - **while and until** test a condition on the running result before (while) or after (until) each pass, and stop
    after a limit (1,000 passes unless the row says otherwise). Reaching it is an error value saying so, never a quiet
    stop.
  - **A failed pass stops the loop;** the loop's result is that error, saying which pass (C10).
  - **Scope and nesting follow C7;** each pass is cached by its values like any row (C12).
- **Objects and lists are nested sheets** (C10). *Settled* (owner, 15 November 2026, at the start of roadmap step 9).
  An **object** is a row with a block of rows, a dependency graph like the sheet's own: its named rows are its
  properties, reached from outside with a dot (`bracket.width`). A **list** is the same, except every row is an item,
  reached by an indexer from 0 (`holes[4]`). They nest as deep as you like (`design.holes[1].radius`). The rows inside
  see out as any block's do (C7), but nothing outside sees in except through a path. A failed property or item fails
  the object or list, saying which. A loop can also grow a list as its running result, by pushing onto it (push gives
  a new list). Both are immutable, made with Schematiq.Collections (C1), and export as immutable dictionaries and
  lists reached by indexers.
- **Functions:** a block with named inputs and one output. It appears in the toolbox as an operation, and is exported
  as a C# method.
- **Errors are values** (C10). An "is error" condition can branch on one.
- *As built (roadmap step 9):* a row's blocks show beneath it, indented, each with its own add button; a branch not
  taken shows "not taken", muted, not as a failure. Rows are labelled by where they sit: "row 6, body 2", or in a
  function "Hole, row 3". Only top-level numbers can be parameters; they also show in a strip above the sheet. A
  function is edited in place of the sheet, under a header with its name and inputs; while it is edited, its rows show
  a preview worked out with its inputs' defaults, and an input with no default says so on the rows that use it. A
  call's first input takes the row above, as a built-in's solid does. Names can't contain a dot or a bracket, since
  those reach into objects and lists.
- *Settled for 0.2.0* (owner, 17 November 2026; [release-0.2.0.md](release-0.2.0.md)):
  - **Folding:** a row's blocks can be collapsed and expanded. A sheet opens with every row collapsed. Folding is how
    the maker is looking, not part of the program, so it isn't saved in the `.swarf` file and doesn't make a sheet
    unsaved. It's remembered in the maker's preferences instead (18 November 2026): one list of the expanded rows' ids,
    the most recent first and at most 500, which serves every graph since ids are never shared; a graph opens with its
    own. A collapsed row never hides trouble: its own value already fails when
    something inside does, and it also shows when a row inside is still being worked out or marked as an assistant's.
    Going to a row inside expands what it's in.
  - **An object is called a Group** in the app and the guide. Its id in files stays `value.object`, so 0.1's sheets
    open (B2's promise), and its value is still an object of properties (`bracket.width`).
  - **What the view shows for a parent row,** and what exporting the selected row writes: an if or a switch, the branch
    taken's result, and a loop, the last pass's result (both as C8's results already are). A list shows all its items
    together, each where it is, never spread out. A group shows its **shape**: its last node that makes one (a solid, a sketch, a list of them; not a number, a yes or no,
    text, a choice, an offset or a selection), as an if's result is its branch's last node. *Changed* (owner, 18 November
    2026): the group's value carries that shape, used wherever a shape goes, by name or as the row above, while its
    names still reach inside; a failed shape fails the group, and one with none says so where a shape is wanted. One
    rule, `Flow.ShapeOf`, decides it from the rows, so the evaluator, the view and the C# export agree. This replaced a
    **Shows** setting (its last shape or all its shapes), which a file saved with it loses on opening; several shapes
    together are a list. Picking on a list or a group shown whole comes later, if needed; until then the view says to select an
    item.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D14, pull request F2): **a group's id is `value.group`**, its kind `ValueKind.Group` and its value a `GroupValue` of its
  named nodes' results; 0.1's files no longer open, so nothing holds the old id. **Repeat's id is `flow.repeat`**,
  after its name. The Offset node is **Vector** (`value.vector`), and a function's input of that kind is a `vector`.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D3, pull request F3a): **an if, a switch and the loops take From**
  (`from`: any value, optional, their lead), where what their blocks "start from" was found by the node's place. From
  is what an empty branch gives and what a loop's first pass works on, so **the running result's first pass is From**,
  not "the row above the loop". Inside the blocks, a reference to the owner means what the block works on: From, or
  in a loop the running result; that reference is what the app writes for a block's first node. With no From, an
  empty branch is the error it was with nothing above it, and a reference to the owner is an error saying so. From
  isn't waited for with the node's own inputs, so a From that failed stops only the nodes that use it ("is error"
  still lets an if try something else). **Groups, lists and sketches have no From:** their nodes refer to the nodes
  outside directly, and a reference from inside one to itself is an error. A call's first input is its lead, given the
  node before it when the call is added, by id.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D9, pull request F6): **a function input's default
  is any argument that refers to nothing** (a number with its unit, an expression of numbers, an inline vector), not
  only a literal, so a Vector input can have one, `(0, 0, 5 mm)`. A default that names a node, an input or a loop's
  pass is refused in the file, and can't be typed: it is worked out where the function is (C10).

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D15 and D18, pull request F12, 20 November 2026): **a Choice node can be a
parameter of the graph**, as a Number can (`value.choice`; the inspector's "A parameter of the graph", the tools'
`parameter`). It shows in the strip above the graph as a list of its options, and is exported as a `string` argument of
the build method, its key the default. Only a Number or a Choice node can be one: a Yes or no and a Text aren't yet,
though D15's text says any top-level value node can be (the export has no form for them chosen).

**C9. Export to C# is one-way and readable.** *Settled* (owner, 15 November 2026, in roadmap step 3; it was *proposed*).
One row is one statement (`var topEdges = …;`), one block is one C# block, one function is one method. Names become C#
identifiers. It must compile, and must give the same result as the sheet; tests check both. Importing C# into a sheet
isn't a goal.

*Changed* (*proposed*, 23 November 2026, `graph/group-these`, at the directing session's word): **a graph whose result
is a group gives the group's shape**, as the view, every shape export and the graph's result (`GraphResult`, D20)
already take it: Build returns the group's shape (`Flow.ShapeOf`), not its named nodes, which it returns only for a group
with nothing in it that makes a shape. With it, three places the code took a group other than the graph does: a path
reaching a group (a list's item by its number, a group's member) is that group with its shape, so it goes where a shape
goes as its shape (it threw an `InvalidCastException`, or Join said the tool was "neither"); a sketch's plane is
followed through a reference to a group to its shape's (it was refused, `swarf.export-csharp-unwritten`); and a made-by
step whose selector is of a group and whose maker is that group's shape reaching it by a path agrees, its maker given
what it was given as a shape (it said `swarf.made-by-elsewhere`, or didn't compile); and a made-by step's maker reached
by a path through a list (`parts[4]`) is written as the node it reaches, typed (older than these, it didn't compile:
the review's N7). A call of a function that gives a group is taken as its shape through what the call gives, by its
shape node's name (`((Part)call["cap"])`): before, the function's own local was written at the call site, which didn't
compile (review round 2); where that node has no name, using it as a shape is refused, saying so. The export sweeps
measure a group as the graph's result by its shape too.

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D1 and D3, pull request F3a): **every input is written by the name of
the node it refers to**; nothing is taken from the statement before by its place. A loop's running variable starts as
its From, and an empty branch is assigned its owner's From. A loop with no From isn't exported (as one with nothing
above it wasn't), nor is an empty branch with none. The rule stands, checked over every kept file and the programs in
the tests: it compiles and gives the graph's result.

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D4 and D5, pull request F5, 20 November 2026): **a
selection is written with its shape wherever the exporter can follow it, and carried with it wherever it can't.**
Kerf's Fillet, Chamfer, Offset and Draft take the solid and its edges or faces; the graph's take the selection alone
(C11), which knows its solid.

- **Followed:** a selector written into an input, a selector node, and a reference to one by name, which is nearly
  every graph. The selector is Kerf's own call after its shape's name, from its steps (C14), and the operation that
  takes it writes that shape as the solid: `Part rounded = Fillet(plate, plate.Edges().ParallelTo(Axis.Z), 2.0).Value;`,
  or, of a named selection, `ShapeList<Edge> topEdges = basePlate.Edges().GroupBy(Axis.Z).Last();` and then
  `Fillet(basePlate, topEdges, 2.0).Value`. This is the C# it always was.
- **Carried:** a selection that passes through a function's input or its result, a list, a group, a branch of an if or
  a switch, or a loop's running result is the tuple `(ModelShape Of, ShapeList<Edge> Items)` (`ShapeList<Face>` for
  faces): its shape and its edges, as the graph's selection carries them. What uses one reads `.Items`, and an
  operation that reshapes the solid reads `(Part)….Of`. A function that takes or gives edges or faces is declared
  with the tuple.
- **No rule yet** (C14): a Fillet, a Chamfer, a Shell or a Draft whose selector has none is written as its shape,
  unchanged, as the graph gives it, under a comment that keeps the node's warning, so the code says why a fillet
  rounds nothing: `// No edges chosen yet: nothing is rounded.` then `Part rounded = plate;`. A selector with no
  rule anywhere else can't be exported, saying so. A selector whose shape was deleted can't be either, as any
  missing input can't.
- A selector step's axis is written as Kerf names it (`Axis.Z`); numbers stay LINQ over the solid's edges or faces
  (`.Where((_, i) => i is 3 or 7).ToShapeList()`: Kerf has no `Numbered`, which is the tools' word). Which group a
  step takes, where that isn't written in (a number node, a loop's pass: C14), is the argument's own C# read by a
  helper written into the class only when used, `GroupPlace`, which counts as the graph does: from 0, or from the
  end when negative.
- **A known gap: the exported code doesn't check a selection against what was remembered.** In Swarf a selector
  that now selects something quite different from when it was made warns (C14). The C# has no such check: run
  after the sizes fed to it change, it rounds whatever edges the selector then finds, and says nothing. It never
  did, before selectors became arguments or since; it is recorded here so that nobody takes the export's silence
  for the graph's. Closing it means writing what each selector remembers into the code, with the comparison,
  which is for after F7 settles the form of what is remembered. *Still so* (22 November 2026): checking it in the code means
  writing every selector's remembered elements into it and Swarf's comparison beside them, which isn't cheap; it stays a
  said limit, now in every exported file's header too (below, "Swarf's warnings"). *Closed* (23 November 2026, below:
  the code checks a selection against what it remembered, but in a function's body or a loop's). *Still so* (3 December
  2026): inside a loop or a function each pass and call remembers its own (C14), which the code doesn't check; its
  header says so plainly, and says too where a selection outside them remembers nothing. Checking each call and pass in
  the code is a lane before 1.0.

*Changed* (`docs/format-4.md`, D5's three steps and an axis from a node; pull request F7, 20 November 2026): **Swarf's
own selector steps are helpers written into the class, only where used** (`SwarfSteps.ExportedCode`), around the
selection so far, which Kerf's steps then carry on from: `OuterEdgesOf(plate.Edges(), plate.Faces().GroupBy(Axis.Z).Last())`
(and `EdgesOf`, `HoleEdgesOf`), `Chain(plate, plate.Edges()…)`, `Near(plate.Edges(), new Vector3D(…), 1)`. They do
exactly what the graph's steps do, a tie in `Near` throwing as the node fails; the tests run each and compare the
result with the graph's. A step's axis taken from a node is that node's own C# (an `Axis`). The known gap above stands:
the code still doesn't compare a selection with what it remembers, now element by element (C14).

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D15 and D18, pull request F12, 20 November 2026): **a driven choice is exported as a switch** over the choice's
value: each case is the node with that option written in, and anything else throws, as the node's error would be
(`CSharpExport.Switch`). The cases are the Choice node's own options where it comes from one, else every option of the
parameter (and every row of the document's table, for a screw size). **A screw size's figures are written as numbers**,
read from the document's row, with its key in a comment (`MakeHole(1.7 /* M3 */, …)`); a driven size is a switch whose
cases are those numbers, the "small table" of D18. `HoleLocations` takes a sketch's points, a point or a list of points.

*Changed* (`docs/format-4.md`, D11, pull request F11b, after its third review, 21 November 2026; the directing session's
decision, *decided*, replacing the start and check of the second): **a sketch with model edges gives the same sketch as
the app at any values of the graph's parameters, or throws.** The code writes in the snapshot: the drawing as stored,
and beside it, in a local of its own (`var holesWas = new SketchFollow.Was[] { new SketchFollow.Was("left", Start: new
Point2D(-30.0, -20.0), End: …), … };`), where each model edge was when the sketch was last drawn; a model edge with
nothing stored is written with its id alone (`new SketchFollow.Was("left")`), and nothing is followed, as in the app.
Each model edge is added by `SketchModelEdge`, its line's ends named by its direction, throwing where the app warns of
them (turned exactly a quarter, or more than 45°); the sketch is solved by `SketchFollow.Solve`, which **follows the
model edges from where they were to where they are, step by step, as the app does**, and **throws**, naming the
geometry, exactly where the app gives an error or warns of following (following that can't be finished, which in the
app is the sketch's error with no answer: `swarf.sketch-follow-jumped`, `swarf.sketch-not-followed`; a side changed on
the way, or a part turned over on an unbroken path, which in the app warn: `swarf.sketch-side-changed`,
`swarf.sketch-follow-flipped`), as exported
code has no warnings to show, and never solves the rest in one go. Where nothing is stored or nothing has moved,
it is one solve, as in the app, and nothing is checked or thrown that the app doesn't say. *After the soak* (21
November 2026, *decided* by the directing session; D11): nothing stored is a snapshot owed, which the app, the
assistants' tools, the command line's workspace and the kept files fill at the first evaluation in which the sketch
solves, so code exported from any of them after that carries the snapshot and follows from it. A graph exported while
its snapshot is still owed (by `CSharpExport` given such a graph directly) exports as before: one solve, nothing stored,
`new SketchFollow.Was("left")`; the app's warning that its model edges have no remembered place
(`swarf.model-edges-not-remembered`) isn't thrown, as it says the answer is unchecked, not wrong. `SketchFollow` is not a
copy: it is Swarf's own file, compiled into Swarf and its members written into the exported class as they are (a nested
`private static class SketchFollow`), so the app and the code run the same code. The tests compile and run the code at
the parameters' defaults and at changed ones (the plate grown, shrunk past the drawing, moved), against the graph
evaluated at those values: the hole held to two edges, the hole held level with and 10 mm from an edge's end, the line
at 30° held by its start, a sketch with nothing stored, and a fixed hole an edge moves past, which throws. *After the
review of following (21 November 2026):* also a sketch that can't be followed (it throws, as the app has no answer), a
circle tangent inside a model circle (where it is the app's, and where the rim becomes the smaller it throws as the app
warns), and the hole held to two edges compared with the app's to the last digit, not to a tolerance. *After the fifth
review (21 November 2026):* also, to the last digit, the hole whose two answers lie 1.265 mm apart slid 5 mm (now on
the answer drawn), a rib whose length is the plate's less 20 (its value following with the edges), and an arc whose
sweep passes a half turn; and a rib run the other way, which throws as the app warns.

*Changed* (`docs/format-4.md`, D10's as built, pull request F9b, 21 November 2026; *settled*): **a sketch's own axis is
worked out where the code runs.** A Revolve whose Axis is its sketch's vertical or horizontal (given, or by default) is
written `Revolve(sketch, SketchAxis(plane, vertical: true), angle)`, `plane` the C# of the plane the sketch was put on
(a Sketch's or a Text's, a Place's moved with it, an Offset's or a Round corners' kept), and `SketchAxis`, the plane's
Y or X through its origin, a helper written into the class only where it is used; so the code turns about the line the
app does at any values of the graph's parameters (the tests run it on a wedge's ramp at four heights, against the
graph at each). *Changed* (the review of F9b, 21 November 2026): the plane is carried as the graph carries it, by
helpers written into the class only where used: `FramePlaced`, `FrameMoved` and `FrameTurned` (one rule,
`FrameCarried`, mapping the frame as the sketch's points are mapped), and `OnePlane` for a Join, Cut or Intersect of
two sketches. `OnePlane` throws where the two lie on different planes, as the graph's result then has none. Offset,
Round corners and Regions keep the plane, and a group's or a list's own nodes are followed. *Proposed,* and *settled*
the same day (by the session directing "Closing the gap", and reported to the owner): where the export can't follow the
plane, it refuses, saying so, never writing another axis. That is a function's input or result, a loop's pass, a branch,
or a Join of a list of sketches; the graph gives all of these.

*Changed* (*proposed*, 22 November 2026, the lane "the exported code refuses where the app does"): **the promise is
checked over every kept file, and exported code refuses and warns where the app does, by the app's own code.**

- **One sweep** (`ExportSweepTests`) exports every kept file under `tests/files/4`, compiles all the programs at once,
  runs each, and measures what it gives against the graph's result the same way for every kind (`ExportSweep.Same`): a
  solid by its volume, solids, faces and box; a sketch by its area, faces and box; a curve by its length and ends; a
  selection by how many and how much; a value by its value; a list or a group item by item; a failure **by its code**
  (where the graph's result is "not run", its cause's). Each file is one of three, and none is passed over: it agrees
  (or the export refuses it with the very code the graph fails with); the export refuses to write it, with a code of
  its own, as the graph can't be said in C# (the table below); or it is a known fault, listed with its date, on which
  the test fails once it is mended, so that list only shrinks. The suppress sweep (D2) measures alike and passes over
  only the files the sweep lists, naming them; `SWARF_EXPORT_ALL=1` sweeps every file's every step off there.
- **Every refusal of the export has a code** (`ExportException.Code`): the graph's own where its node fails there too
  (a missing input `swarf.missing-argument`, a deleted one `swarf.missing-input`, `swarf.empty-block`, a made-by step
  `swarf.made-by-…`, `swarf.drawing`, `swarf.no-row`, `swarf.node-below`, …); `swarf.export-nothing` where every node
  is off; `swarf.export-csharp-unwritten` where the graph works and C# can't say it. The files refused so today:

  | Kept file | Code | Why |
  | --- | --- | --- |
  | `operations/flow.repeat`, `flow.until`, `flow.while` | `swarf.export-csharp-unwritten` | a loop with no From: its running result has nothing to start as in C# |

- **One refusal, Swarf's** (`Refused.cs`, embedded and written into any program that can refuse): `Refused(code, said,
  try)`, thrown with the code, words and advice the node gives, and `Refused.Throw<T>` where a value is wanted.
  Everything of Swarf's written into a program throws it: feature depth, a sketch's following, patterns and offsets, a
  model edge (judged by one piece of code the app runs too, `SketchFollow.Seen`), Swarf's selector steps, a hole's
  points, a face as a plane or an axis, a case, a loop's limit, a driven choice, and a draft of no angle
  (`Checks.Draft(plate, sides, Plane.XY, 2.0)`). *Changed* (*proposed*, 23 November 2026, `chore/kerf-0.10-offline`):
  a sphere drafted and sections that can't be lofted were refused here too, as Kerf threw with no code; from Kerf 0.10.0
  they are Kerf's failures (`modeling.draft-failed`, `construction.loft-sections-differ`), in the graph and the code
  alike, and a loft is written as Kerf's `Loft(…).Value`.
  A node given a value of a kind it doesn't take is thrown where the node is, in `Parameter.Check`'s words, so the code
  always compiles. Kerf's own failure stays Kerf's (`Result.Value`'s exception, Kerf's code first in its words), which is
  the graph's code too.
- **Shared, not written twice:** where the code checks what the app checks, it runs the app's code. A join, a cut and an
  intersection are `Booleans.Join`, `Cut`, `Intersect` (the node's checks, `Operations/Booleans.cs`, embedded; of
  sketches `SketchBooleans`, apart, so a program of solids carries none of it): an
  empty result refused (`swarf.empty-intersection` for every tool off, an empty list or nothing overlapping, which the
  code once gave as the whole target), a list's items each, one that does nothing kept as a warning. **One way of
  marking** Swarf's source for the export (`ExportedSource`): the lines between `// <exported>` and `// </exported>`,
  less those between `// <not-exported>` and `// </not-exported>`, which only a test uses; a test reads every kept
  file's program, each step toggled, for the words of test plumbing and for `dynamic`. The older helpers written as text
  beside their app code (`Holes`, `Planes`, `SwarfSteps`, `ModelEdges.CSharpHelper`) throw `Refused` with the app's
  codes; their words are shorter than the app's (a known limit).
- **Typed throughout:** no `dynamic`. A path step by name is into a group and by place into a list, cast so; a value
  the exporter can't type is an `object`, which what takes it casts to the one kind it takes (`(double)sizes[1]`), or to
  `ModelShape` where it takes a solid or a sketch; the Booleans take an untyped target by what it is.
- **Swarf's warnings, one rule:** exported code has no banner. What its own checks meet as it runs (a join, a cut or an
  intersection that changes nothing or leaves pieces, a sketch's pattern of one, a taper whose volume can't be checked)
  it keeps in `Model.Warned.Said`, each warning's code and words, in order, Build beginning afresh (per thread). It
  checks no other warning, nor a selection against what was remembered; the header says so where the program keeps warnings or selects, and lists the warnings
  Swarf gave when the code was exported, by the node's name in the code (the app and the command line pass their
  results; a bare `CSharpExport.Export` lists none). The sweep checks that every warning the graph gives is in the
  header and that the code keeps none Swarf didn't give. The one exception stays C9's decided rule for a sketch's model
  edges: following that changes a side or turns a part over throws, as the code can't show the warning beside a result.
- **A maker's program** (*proposed*, 22 November 2026, after the review of this lane): three rules. (1) **It carries
  only what it uses**: each of Swarf's helpers only where the program, or a helper it carries, calls it, and of Swarf's
  own source (`ExportedSource`) only the members used, and those they use (a member is kept where its name is a word of
  the code; overloads go together). A centred box carries nothing. (2) **The model first, Swarf's checks after it**,
  under one heading at the end of the file (`// ----- Swarf's checks: what the app checks, so this program refuses where
  the app would.`), never between the maker's steps; one file stays one file. (3) **A step reads as Kerf's call**:
  `Booleans.Cut(plate, hole)`, `Checks.Draft(plate, sides, Plane.XY, 2.0)`, a named helper, never a lambda round a
  call. (4) **Nothing of Swarf's is a bare member of the model's class** (the review's last fault, 22 November 2026: a
  taper's helper `Unit(…)`, a member of `Model`, hid Kerf's `Unit` an STL import names): every helper lives in a nested
  class of its own (`Booleans`, `Checks`, `Steps`, `Frames`, `HolePlaces`, `Places`, `ModelEdges`, `Imported`,
  `Attempts`, …), the model's calls of it qualified (`Steps.OuterEdgesOf(…)`, `Frames.FaceFrame(…)`); those classes'
  names, and Swarf's types (`Refused`, `Warning`, `Warned`), share no name with a Kerf or System type or Kerf's static
  operations a program can name (a test reads them), and a maker's function is never named as one of them or as what
  the model calls of them (a function called Chain is `ChainFunction`). The warnings a program keeps are read as
  `Model.Warned.Said`. A test appends to every kept solid a Cut, a Join and an Intersect of a list of two cylinders and of
  one, and a tapered join, each also suppressed (1,386 programs with `SWARF_EXPORT_ALL=1`, a tenth in the ordinary
  run): each compiles and agrees, and the model's class holds only Build, the maker's methods and nested classes. Line
  counts on 22 November 2026, before the checks (the review's base) and now, with Swarf's checks at the end: a
  centred box 18 → 19 (no checks); a join of a list of tools 23 → 268 (242 of checks: the list's, each item and the
  whole); the hole plate 36 → 209 (168: one Cut of one solid 95, the numbers' checks 30, the refusal and the warnings
  40); the spacer → 193 (160); the bracket 205 → 269 (238: Booleans 101, Swarf's selector steps about 95); a drawing
  imported from SVG and extruded → 25 (5). A Boolean of one solid by another is `Booleans.Cut(plate, hole)`, carrying
  none of a list's checks; a list of tools is `Booleans.CutEach(plate, holes)`. A test keeps a box helper-free and the
  bracket's model within ten lines of its base.
- **A number the code works out is checked where it is used, by the node's own rule** (`Checks.Number`, embedded once;
  `Parameter.Check` asks the same function, `Checks.Problem`, for its words): a parameter of Build, an expression, a
  function's input, given to an operation, is `Checks.Number(length, "Length", moreThan: 0, unit: " mm")`, its least, its
  most and a finite number refused with `swarf.wrong-argument` in the app's words; each parameter of Build is checked at
  its top as its Number node checks what it holds (`size = Checks.Number(size, "Value");`); a literal needs no call, as
  the export has checked it. A pattern's count is `Checks.PatternCount(count)` (1 to 1000, whole: `swarf.whole-number`, never
  rounded), a Repeat's `Checks.Passes(count)` (`swarf.bad-count`), an Extrude's distance `Checks.NotZero(distance)` (`swarf.zero-distance`); a pattern's own warnings (`swarf.pattern-one`,
  `swarf.pattern-same`) are kept by `Checks.Pattern`, as the node gives them.
- **The sweep tells apart what measures the same** (*proposed*, the same review): a solid is also measured solid by
  solid (each one's volume and the middle of its box) and face by face (each face's area and the middle of its box),
  sorted; a sketch face by face. A part moved within its box, or mirrored in it, moves some face's box (a hole's, a
  step's), while a symmetric part mirrored onto itself is the same part; that is why these suffice where centres of mass
  aren't to hand. A failure is told by its node too: the sweep compiles each program with every statement of the
  model's own methods marked, a loop, a branch or a throw by the node declared before it (the program the maker reads is
  unchanged), and the code's failure must pass through the graph's failing node or what holds it; one that passes
  through no marked statement fails the sweep. The sweep has models of its own (`SweepModels`: a list taken by place, every
  item on; a function called with an input left out, so its default is the method's, and given), and runs each kept
  file with each parameter of Build changed, to a value the app takes and one it may refuse, the graph given the same.
  A call leaves out what the node leaves out, so a function's default is the method's (`Plate()`, or `Hole(box,
  diameter: 4.0)`). Six scratch edits of the exporter were each caught (a Move dropping its step, a list reversed,
  defaults × 1.1, the wrong code thrown, the right code thrown at an earlier node, a cut's result mirrored within its
  box), then undone. The import kept files pass too: an embedded file is written into the program, one by path read
  from its path; a mesh is measured by its triangles' area and its box.
- **What the code still doesn't check** (22 November 2026; the codes Operations and Evaluation raise, 99 in all: 39
  thrown by exported code, 14 refused by the export itself, 46 not), ordered by harm. *Silent and wrong* (each pinned as
  a known fault by `ExportRefusalTests.Known_fault_the_code_doesnt_make_the_apps_check`): a solid with no volume after a
  step (`swarf.no-volume`); a Number given a value of another kind (`swarf.units`); a split keeping the side with nothing
  (`swarf.split-empty`); a sketch turned about an axis it crosses or touches (`swarf.axis-crosses`,
  `swarf.axis-both-sides`, `swarf.axis-touched-by-curve`); the Hole's sizes (`swarf.hole-size`); and a sketch's points
  or open curves in a Boolean (`swarf.sketch-points`, `swarf.sketch-open-curves`). *Warned in
  Swarf, listed in the header, not checked at other values:* the Hole's seat (`swarf.hole-shoulder`,
  `swarf.hole-past-side`, `swarf.hole-cuts-behind`), a mirror onto itself (`swarf.mirror-same`), Scale by 1, a split or
  an Extrude through that does nothing a maker means, a pattern's copy that misses (`swarf.intersect-missed` and kin),
  nothing chosen, a chamfer not square, and a selection picked by number (`swarf.picked-by-number`). Since 23 November
  2026 every selection is checked against what it remembers, and since 3 December 2026 each call's and each pass's
  against its own case, so `swarf.selection-changed` is no longer on this list; a selection of nothing throws
  `swarf.selects-nothing` in Swarf's words, as the node fails (`NothingSelected`, in `Expectation.cs`). *Loud in Kerf's or .NET's words:* an Extrude of nothing (`swarf.no-faces`), a path into a list or group that isn't there (`swarf.no-item`, `swarf.no-property`,
  `swarf.bad-path`), a loop's condition not a yes or no, a sweep's path. The rest are the graph's own checks of its
  shape (a node below, a function's preview, a version, too deep), which the export refuses or C# can't reach. Each is
  said in the roadmap's known faults.

*Changed* (*proposed*, 23 November 2026, `tidy/quiet-cases-and-documents`): **the exported code checks a selection
against what its selector remembered, by the app's own comparison.** Every selector that remembers what it selected (its
`expect`, D6) is written as Kerf's call wrapped in `Selections.Expectation.Checked(plate.Edges().GroupBy(Axis.Z).Last(), plate,
Remembered.Selection1, "edges")`, which works out what the selection is now and compares it, element by element in every
frame that could explain the change, with what was remembered, keeping the node's warning (`swarf.selection-changed`, its
words the node's) in `Model.Warned.Said` where it differs and giving the selection back as it is. The comparison is
`Expectation.cs` itself, embedded and written between its markers into a nested class `Selections` (one copy, run by the
app and the code alike: the frame of one flat face, its turns and a type's key moved into it from `Planes` and
`SelectorKeys` for that, which now ask it); what each selector remembered is written after the model in a class of its
own, `Remembered`, one field a selector, every figure exact, so the model's lines stay its own. The sweep holds it both
ways: the code keeps the warning only where the graph gives it, and where the graph gives it the code that checks its
selections keeps it too (`ExportSelectionCheckTests`; the sweep's row "Swarf says a selection changed, and the code …
doesn't"). A program that selects now carries the comparison, about 1,300 lines after the model.

*Changed* (*proposed*, 3 December 2026, `feat/export-checks-each-call`): **the exported code checks each call and each
pass against its own case, as the app does (C14).** The program keeps which instance it is in, by the very ways Swarf
keys a selector's cases by: a call of a function whose body checks selections is written
`Part big = Instance.Call("czfyvgxhxp", "big", () => Round(plate, 3));`, whose function's body begins
`using var thisCall = Instance.Entered();` (so the call's arguments are worked out where the caller is, as Swarf works
them out, and only its body is the call), and a loop whose blocks do opens each pass with
`using var againPass = Instance.Pass("k3m2p0q9aa", "again", i);`; nothing else in the model changes, and a graph with no
selector in a function or a loop reads as before. A selector in a body is written
`Instance.Checked(shape.Edges()…, shape, Remembered.Selection2)`, its cases a table by way after the model (each named
as Swarf names the instance; a function's defaults' cases, which only the preview reaches, left out), and warns, naming
the instance ("As big calls it in pass 3 of again: …"), `swarf.selection-changed` where it differs, and
`swarf.selection-not-remembered` where nothing is remembered for the instance or the code is in none Swarf knows (a body
run from outside the model's own calls: never checked against another instance's case), or `swarf.selection-cases-full`
beyond a full table, as the evaluator says each. A selection outside every block that remembers nothing warns
`swarf.selection-not-remembered` as it runs too (`Instance.NothingRemembered`), as Swarf does. A selection of nothing,
in a block or out, throws `swarf.selects-nothing`, as the node fails. Each selection that
remembers nothing is said in a comment above its statement, not in a line of the header. A case kept as its instance was
made (Swarf's "Not checked yet") is checked like any other, marked in its comment and listed in the header. The way is
kept in an `AsyncLocal`, and so is what `Warned` keeps (no longer per thread), so a body a reader's edit runs on another
thread keeps its way and says its warnings to the Build that started it. `Instance` is
`Selection/Instance.cs`, compiled into Swarf and written into the program between its markers: Swarf's words for an
instance (`Ways.Named`), its order of ways (`CaseMap.WayOrder`) and its not-remembered and cases-full warnings are that
code, one copy for both. Held by `ExportCaseCheckTests`, whose sweep runs every kept model with a function or a loop, as
kept and with every block's cases forgotten (every call and loop named by its id, so an instance is told by its way),
and requires the same warnings for the same instances in Swarf and the program.

**C10. Values.** *Settled* (owner, 15 November 2026, in roadmap step 3; it was *proposed*). Values are immutable and
typed: number (with a dimension: length, angle, none), boolean, text, vector, point, plane, location, axis, the shape
types (`Part`, `Sketch`, `Curve`, and the kernel's `Shape`, `Face` and so on), selections (`ShapeList`), lists, and
**errors**. An error carries the kernel's diagnostics (Kerf's `Result`). A row given an error doesn't run; it shows "not
run: input failed", unless its operation handles errors.

*Expressions* (owner, 18 November 2026, [expressions.md](expressions.md)): any number argument may be an expression,
`inputs.length - 2 * wall`, kept as a tree of inline calls of operations that are never nodes (`math.add`, `math.min`,
…), its leaves numbers and references by id, written and read as text by `Expressions` (State) under C7's naming. Units
are checked (a length plus a length is a length, a length times a plain number is a length, a length over a length is
plain); a bare number beside a length or an angle in + or − takes its unit. Conditions are expressions too (comparisons,
`and`, `or`, `not`), so there are no arithmetic, comparison or logic nodes: a Number node holds a sum, a Yes or no node
a condition.

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D14, pull request F2): the kind made of curves end to end, which only Helix makes, is **Curve** (`ValueKind.Curve`, a
`CurveValue`), not Outline, as this convention and Kerf already called it; not "path", which is `bracket.holes[2]`.
A sketch of open curves reads "sketch, 3 open curves". A vector's kind reads "a vector", not "an offset".

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D17, pull request F8, 20 November 2026): **errors and
warnings are data.** An error (`ErrorValue`) keeps its code and message, and adds what to **try**, **where** (the edges,
faces or points it concerns as `Place`s: Kerf's own shapes, numbered as the input solid numbers them, "edge 9, a 40 mm
line at (0, -15, 10)"), the **detail** (Kerf's own words, shown under the message, never in its place) and the
**cause** (the node whose failure is the root: the node itself, or for a "not run", the failure it waits on). A
warning is a `Notice` with the same, not a string. One table in Core, `Explain`, says Kerf's codes for the operation
that failed; a code it doesn't know reads "Kerf couldn't build this fillet". Swarf's own errors keep the two-argument
form. Kerf's warnings on a result, those raised in a capture scope (around each operation, and a sketch's solve), and
those before a failure (kept on the error) are the node's warnings rather than dropped; one Kerf repeats is one notice
with a count, and a probe Swarf makes and throws away (`KerfWarnings.Probe`) adds none. *Changed* (*settled*, owner, 1 December 2026; *proposed* 23
November 2026, `chore/kerf-0.10-offline`, Kerf 0.10.0 answering request 14): a warning from a capture scope keeps Kerf's
code and shapes (`WarningScope.Diagnostics`), so `Explain` says it as it says a result's, where each was
`swarf.kerf-warning` with Kerf's words. *Changed* (*settled*, owner, 1 December 2026; *proposed* 25 November 2026, Kerf 0.10.0-offline.4, its one way to
fail): Kerf gives a result's warning on the result alone, and to a capture scope only what no result carries, so a
warning of a result Swarf's code goes on with without making the node's value of it (a Boolean inside a Hole, a Join's
list taken a tool at a time, the shared code the exported program runs too) is given to `Warned.Kept`, which keeps it
for the node (and, in the exported program, in `Warned.Said`); a failure's, a probe's and a trial's (`Warned.Trying`) aren't kept.
And from Kerf 0.10.0 (request 14), a number Kerf's error carries by name (`Diagnostic.Values`: a fillet's most
that fits, `limit`; a shell's thickest walls, `limit` or `bound`) is said in Swarf's message and what to try, never read
from Kerf's words. *Changed* (*settled*, owner, 1 December 2026; *proposed* 30 November 2026, `fix/fit-faster-and-limits`): **a limit is said as what
fits under a figure cut down from it less a margin** ("a radius under 4.995 mm fits", of a limit of 4.9955), never "the
largest that fits is just under" it, which a figure cut down makes false, nor to its nearest, which can say a figure
over the limit (a limit of 2.3459999997 read "just under 2.346", as the old cut rounded to six places first, and
0.0104999999997 read 0.0105 through `NumberValue.Format`'s four places). Kerf takes a size within a tolerance band of
its limit as the limit and may refuse it (a cylinder of radius 10 thickened in by 9.999999 builds, by 9.9999999 is
refused, and that read "under 10 mm fits"); the band isn't among the numbers its error carries, so the figure is cut
down from the limit less a millionth of it or 0.00001 mm, whichever is more (ten times the band measured there), by
`Checks.Rounded`'s strict rule, at three places or four significant figures ("under 9.999 mm" for that cylinder).
**Guaranteed:** every size under the figure is under the limit by that margin; a shape of looser tolerance than about
1e-6 mm has a wider band, and a size just under the figure may still be refused there. A limit of nought or less, or
within its margin, is said with no figure ("no radius fits", "no wall over 0.00001 mm fits"), never "under 0 mm". **A
bound**, or a limit said as what can't be passed ("it takes no more than", of one of several faces' thickening; "walls
of 2.346 mm or more can't fit"; a taper's "past 2.346 mm its sides would meet"), is rounded up, so nothing over the
figure fits, and beside the maker's size that failed is said, with the size, a place more of each at a time up to
fifteen significant figures, until the bound said is at or under the size said (walls of 2.3455 against a bound of
2.3451: "2.3451 mm or more can't fit", not 2.346); where no such precision exists (the size is the bound, or a hair over
it), the bound's figure is left out and the size said instead ("walls this thick or more can't fit", "takes no more than
this thickness"), true as the size is at or over the bound. The maker's own size is said with significant figures
enough to differ from Kerf's figure ("thickened by 9.9999999 mm", not "10 mm"), and to four significant figures at
least, so a size is never "0 mm" (3.229e-7 is "0.0000003229 mm"). Explain's words are in millimetres whatever the
document's unit. What to try is a thousandth under the limit or half of it, whichever is more, cut down to two places or
three significant figures, strictly under the figure said and never under the margin (else none is offered). A taper's
refusal says where it fails at a hundredth at or past the true point: where Swarf's search found it, which lies
between the last place that held and the first that failed, the hundredth over the last place that held where one
probe there fails, else the hundredth over the first place found failing (`FeatureDepth.Reached`; so a hole closing at
4 is "4", not 4.01, and never under the truth); where Kerf found it, its bound less a millionth rounded up, so the figure
may be under the bound by up to that millionth, Kerf's tolerance, and the words say "as Kerf finds it, to a millionth".
A shell's bound is where two faces
meet, and walls a little under it fail too (on the kept box, 14.98 of 15 fails and 14.97 builds), so what to try is clear
of it (half a percent or 0.05 mm under); a thickness under the bound is said as the faces coming too close to make, with
the gap it leaves (twice the bound less the thickness), not as past it. A thickening's limit is the face Kerf names, so a
number to try is given only where the node thickens that face alone. Each piece of advice is tested by following it. A place says whether Kerf
**named** it or it is only what the node was **given** (where Kerf named none), and is shown so; in a node with two
shapes it names its input. Errors and notices are equal over what the maker sees (code, words, try, detail, cause and
places by kind, number, source and description), not Kerf's shape objects.
*Changed* (*settled*, owner, 1 December 2026; *proposed* 26 November 2026, `fix/small-follow-ups`): what a Boolean's builders couldn't use is said in
Swarf's words: `boolean.face-builder-unused-edges` (short pieces of edge where faces cross that bounded no face, left
out, so a face may not be split where expected) and `boolean.solid-builder-unused-faces` (faces that closed no solid,
left out, so a fine detail may be missing), and their neighbour `boolean.crossings-apart` (made again with crossings
held apart). Kerf traces both to faces that only just meet, and Kerf.Modeling passes them on only from a Boolean made
again and checked, so for the Booleans, the features that cut or join, and a thread, the words say Kerf's check finds
the result right; for any other operation no check is claimed. What to try is said for what the maker can move: a
hole's depth or place, a thread's length, or the tool, by 0.01 mm.
*Changed* (*settled*, owner, 1 December 2026; *proposed* 26 November 2026, `kerf/offline-6`, Kerf 0.10.0-offline.6's decisions 10202 to 10208 and 3214):
a loft or sweep Kerf refuses as folding back through itself (`construction.loft-folds`, `construction.sweep-folds`),
a loft that encloses nothing (`construction.no-volume`) and one whose first or last section isn't flat
(`modeling.not-planar`) are said as that, ahead of the general "can't be lofted", which blames the sections' edges and
holes. A planar offset Kerf made only near its distance (`offset.approximate`) is a warning with how far it strays; on
an extrusion, that Kerf checked the taper against such an offset. A shell's failure claims no cause it can't know:
besides walls too thick for the solid, its advice names faces that meet nearly tangent, where Kerf's offset can fail
though the walls fit.
*Changed* (*settled*, owner, 1 December 2026; *proposed* 27 November 2026, `kerf/offline-8`, Kerf 0.10.0-offline.8's decisions 11301 to 11307 and 3216):
**an approximation Kerf kept past its tolerance** (`geometry.conversion-inexact`, any operation, a STEP's writing
included) is said with its proved bound, cut up, and the tolerance (*changed* in round 3: with no unit, below), or, with no `largest`, as one that
"couldn't be confirmed within its tolerance"; on a fillet or a chamfer, as part of its surface (such as a corner's
filling where several edges meet) that far from the edges it meets. A node's mesh warning (`meshing.deflection-exceeded`)
is said as an export's is (C27), "is" off only where Kerf says `proven`. A distance whose least Kerf proves is nought
(its `lower` 0: from offline.8 also where it couldn't place a point near a solid's boundary) is said as one where the
shapes "may even touch or overlap", never only "touch". A taper refused at a corner (`modeling.taper-corner-unmet`)
has a row of its own, for any way in beside Swarf's own judge (C22's taper). The STL and 3MF writers' warnings are kept
on the export, as the STEP writer's were. *Changed* (round 2 of its review, 27 November 2026): **every Kerf distance
and mesh Swarf takes goes through one entry point**, which gives the value with every warning, each said:
`Distances.Between` for Check fit, Measuring and an STL's meeting bodies (its warnings said among what wasn't checked,
beside the figures, or with the export's); `Checks.Measured` for a node's own checks, which the exported code shares,
keeping each warning once (`Warned.KeepOnce`); `SolidMesh.Of` for every mesh an export writes or a check measures,
whose `Said` words each warning (a face off its tolerance, points unshared, faces not meshed, and any other through
`Explain`, for "the mesh of" the body). A distance used only as a hint something else confirms, or for any point on a
face, is `Checks.Hinted`, named so. A source test fails on any other call of Kerf's distance or mesh, and each path is
shown saying a warning forced on it (`KerfSeam`). `Checks.Proof` reads a distance Kerf warned `conversion-inexact` as
unproved, so Check fit can't call such a pair clear. With that, none of Kerf's warnings on a result Swarf takes is
dropped on the way to the maker. (The view's display meshes are Kerf's shorthands, whose warnings go to Kerf's capture
scope, not to a result; they measure nothing.)
*Changed* (round 3, 27 November 2026): **a distance Kerf warned `conversion-inexact` proves no least at all** (nought:
the shapes "may even touch or overlap"). Kerf's `largest` is the worst approximation by its ratio to its tolerance, may be
in a curve's or a surface's parameters, and both shapes' approximations add, so it is no bound in millimetres to take off
the least (Kerf request 57); and `Explain` says it with no unit, "Kerf's approximation was off by up to 0.001 (by its own
measure, which may not be in millimetres)". The source test matches Kerf's names themselves across lines (its distance
whatever its options, a mesh of a shape or the mesher's, the measurement class or a `using static` of it, the shorthands'
triangles, the renderer's meshing), against a list of the files allowed each and why (the entry points; the view's and an
assistant's pictures, which draw and measure nothing; a sketch face's interior point, which is confirmed before use), and
fails on a listed allowance no longer needed. Triangles whose figures are read (an imported mesh's, a drawing face's
interior point) are `SolidMesh.Triangulated`, keeping Kerf's warnings as the node's. A node's distance is forced too, in
Swarf alone (a not-exported line in `Checks.Measured`): a threaded hole says it, once. Check fit's flank test and the hole
command's spots, outside any node, take `Distances.Between`; a spot whose distance Kerf warned of isn't offered.
Measuring shows Kerf's warnings on a distance as warnings, apart from its note.
*Changed* (round 4, 27 November 2026): **a distance measured through such an approximation is only "about"**: its figure is
of shapes Kerf moved, not two real points (`Apart.Approximated`), so Check fit says the pair "couldn't be checked … Kerf
found them about 0.6066 mm apart, but measured them through an approximation …: they may even touch or overlap", never
"at most" or "either way closer"; a thread's fit says that cause, not Kerf's limit on helical faces; Measuring's nearest
says "about", with nothing claimed of the nearest. In a node, `SolidMesh.Triangulated` passes on nothing Kerf raised
(the node's own capture has it already; it was said twice). The source test reads C# with its comments and its strings'
and characters' words blanked but an interpolated string's holes kept as code, so `$"{a.Distance(b)}"` is caught and
`'"'` opens no string. A hole command's centre passed over for Kerf's warning says so, with the warning, where the spot
is said.
*Changed* (*settled*, owner, 1 December 2026; *proposed* 27 November 2026, `fix/ko8-follow-ups`): **Check fit's intersections go through an entry point
too**, `Intersections.Common`, which gives Kerf's result with every warning said (among what Check fit couldn't check, for
the pair) and whether one leaves it in doubt. `boolean.empty-result` is the answer itself (nothing shared), read, not said.
A Boolean Kerf proved wrong at first, made again and checked (`boolean.fuzzy-value`, `other-way-round`,
`crossings-apart`) decides, and is said. Any other warning (`geometry.conversion-inexact`, pieces its builders left out,
one Swarf doesn't know) is said and decides nothing: the solids' intersection makes the pair "couldn't be checked further
… whether they overlap or only touch isn't known", never an overlap or a touch; a pair of faces' leaves whether the pair
touches face to face unknown, never "along an edge or at a point", and its area uncounted. A pair Kerf's distance put
within touching only through an approximation is never said to touch: unless an intersection it may trust shows an
overlap, it is said as the gap is, "about" so far, unchecked. Wherever an approximated figure is said it is "about": an
STL's bodies so measured are never said to meet, but not checked ("found about 0.003 mm apart, and may touch"), and
`Apart`'s own words say it; Measuring's every figure taken from Kerf's two found points (the nearest reading and the label
on the view's line between them) is "about" (or "at most", unproved), while figures of the picks' own geometry (two
corners' straight distance and its run along each axis, of their vertices) stay plain beside the warning. Make editable,
no node's work, gathers what Kerf warns in it (`KerfWarnings.Gathered`, run as a node's work is) and says it with what the
drawing became, or with its refusal; `SolidMesh.Triangulated` with no scope open at all keeps its warnings only for an
exported Build's `Warned.Said`; the one Swarf caller there is the C# export writing a drawing's regions, which works out
again what the node kept, as the node did, so its warnings are the node's, said on its value and in the export's header. The source test now pins **how many** calls each
allowed file holds, so a new call in an allowed file fails as one anywhere else does; reads a raw string's dollars (with
n, a hole opens and closes at exactly n braces, and fewer are its words); and catches Kerf's Booleans' class anywhere, and
a shape's or a part's Common, Cut, Fuse, Section or Subtract outside Swarf's core. **What it doesn't cover**: a join
(`Add`) by a part's name, which can't be told from a list's; and the Booleans inside Swarf's core. A node's Booleans that
make its value keep their warnings (`Warned.Kept`), but some a node only asks a question of (whether a hole's tool rises
above the target, whether a pattern's copy shares anything with it, whether a nut trap's pocket and air meet, a mirror's
symmetry, a feature's depth, a placement's overlap, two copies' overlap in `Checks`) take Kerf's answer and drop its
warnings, so such a question may be decided by a Boolean Kerf warned of, quietly. Those are open (to be routed as Check
fit's are, each deciding what a doubtful answer means), and until then the claim above that no warning is dropped holds
for distances, meshes and the intersections outside a node, not for those questions.
*Changed* (*settled*, owner, 1 December 2026; *proposed* 27 November 2026, `fix/booleans-in-nodes-are-loud`): **a Boolean a node only asks a question of
goes through one entry point too**, `Checks.Ask` (in the code the exported program shares), which keeps Kerf's warnings
as the node's, once however often it asks (`Warned.KeepOnce`; in the exported program, in `Warned.Said`), but
`boolean.empty-result`, which is the answer; and says whether the answer is in doubt: Kerf failed, or gave a warning by
the rule Check fit's intersections share (`Checks.Doubts`). A doubtful answer never decides quietly: each question takes
its safe side and says so, or refuses.

| Where | The question | A doubtful answer |
|---|---|---|
| A hole's tool behind its face (Hole, its thread and nut trap) | how much the tool rises above its start, what of the target is there, the sliver the start face's own, two holes' union | the hole may cut behind: said ("Hole 1 may also cut away material behind the face it starts on … Swarf couldn't measure it"); a sliver in doubt isn't taken off (the whole counted); a union in doubt gives "up to" the sum |
| A nut trap's way in | the air round the part (the box less the part) | as if Kerf had failed: the way out is unsure, said (`swarf.nut-way-in`) |
| Two nut traps | whether a pocket or slot runs into another's | a sure meeting refuses as before; one in doubt is said, `swarf.nut-overlap-unsure`, never taken as clear |
| A pattern's copies (`Checks.Overlap`) | whether two copies overlap | the pair is never taken as apart: said as "may overlap", or beside what was found ("whether numbers 2 and 3 overlap too isn't known"; where only the joined volume says some do, "which of them do isn't known") |
| A step that clears copies (`Checks.Spread`) | whether a copy moved by a step overlaps | taken as overlapping, as a failure was, so no step is said to clear that isn't proved to |
| A Mirror | whether the mirror fills the solid's own space | where it has the solid's volume and box, "may be the solid itself", said; a box that differs needs no Boolean |
| A pattern that cuts or intersects | whether a copy reaches the target | taken as reaching it (the result is kept), and said: "may cut nothing … whether it reaches the target isn't known" (a failure, quiet before, too) |
| Place against | whether the placed part goes into the other | said that they may overlap, never that they only touch (a failure, quiet before, too) |
| An Extrude Through | which way the target's material lies and how far | no side is safe: the cut is made as judged and said unsure, `swarf.through-unsure`; where Kerf leaves nothing in line or fails, refused, `swarf.through-unjudged`, never "misses" |
| An import's drawing, in the exported program | each union of its faces, and its regions | kept (`Warned.Kept`), as the node keeps them; the C# export working the regions out again keeps them, and its failure is the export's error, never a drawing written with none |

**`boolean.fuzzy-value` is now in doubt, in Check fit too.** Made again with a fuzzy value (ten times the shapes'
tolerance, then a thousand times, up to a hundred-thousandth of their size), Kerf joins what lies within it, so an overlap
thinner than it may come out a touch and a gap as thin a touch too; Kerf's check of the result allows a margin of the
same kind, and Kerf names the value only in its words, so Swarf can't bound the blur. So a pair Kerf intersected with a
fuzzy value is "couldn't be checked further", never a touch or an overlap decided by it. Made again exactly (the other way
round, or with crossings apart) and checked, Kerf's answer still decides. **The source test** now runs, outside the code
that runs as a node's work (Swarf's core but its `Operations`, `Sketching`, `Evaluation` and `Selection`: so the export,
the imports' readers, the files and the values too), the Booleans by a shape's or a part's name, Kerf.Modeling's
`Operations.Split` and `Operations.Intersect`, and the holes' and a shell's cuts (`CutHole`, `CutCounterBoreHole`,
`CutCounterSinkHole`, `CutSheet`) however called, and a Split, Intersect or Section called bare in a file with a
`using static Kerf.Modeling.Operations`; and inside a node's work, a Boolean by a shape's or a part's name whose whole
receiver isn't the first argument of `Warned.Kept`, `Checks.Ask` or `Results.From` (or an arm of a switch that is),
counted per file with why (the Join, Cut and Intersect nodes' own `Apply`, whose caller keeps it). **What it doesn't
cover**: a join (`Add`) by a part's name, still; a Boolean's result put in a variable and kept later (it is counted,
not read through); Kerf.Modeling's operations that aren't Booleans (`MakeRegions`, `Draft`, a fillet, which are a
node's value or kept by hand); and the code the exported program is written as, which is text to the test. **Gathering**
(`KerfWarnings.Gathered`, Make editable's) is refused within a node's work, where both of Kerf's capture scopes would take
what a shorthand raises and say it twice; a node's work within another's (a sketch's solve) gathers as before, its value
carrying its warnings out, where the outer node tells them by their words. With that, the claim above holds for a
node's questions too.

*Changed* (*settled*, owner, 1 December 2026; *proposed* 28 November 2026, `fix/exported-code-keeps-warnings`): **the exported program keeps every Kerf
warning on a result it takes**, as the node says it: each generator writes `Warned.Kept(…).Value` round a Kerf operation
whose value it goes on with (a fillet, a chamfer of each kind, a shell's and an offset's, a split, a thickening, a sweep, an
extrusion, a loft, a revolution, a text's, a sketch's regions and solve, a hole's tool, an imported STEP's and mesh's, a
selector's record of what a node made), and the hole's cut keeps its own (`HolePlaces.Drilled`, its tool made once as the
node makes it). A program that keeps one carries `Warned` and begins
afresh in each Build (it did only where a check of Swarf's warned), and its header says so. The node keeps a hole's tool's
warnings too, and a Made by selector's record's, which it had dropped; and a pattern's join of a copy with its target, which
only asks whether the copy adds anything, goes through `Checks.Ask`: one in doubt "may add nothing", said under a code of its
own (`swarf.join-unsure`), never passed over nor said as the certain `swarf.join-nothing`. A Made by selector reads the other
kind's record only to word a refusal, in a trial, in the node and the exported code alike. **A net reads the exported code by type** (`KeptResults`, compiled with Roslyn): every
kept file's program, with each choice of each node in turn, and the sweep's models, Swarf's helpers in them included; a call
that gives a `Kerf.Result` and is Kerf's (not the Result type's own factories), or a helper's that gives one on as it is
(followed through its returns), must go to `Warned.Kept` or `Checks.Ask`, be given back by its method, be tried
(`Warned.Trying`: **a trial gives back no result**, as what every Trying gives may hold no Kerf result and no shape, as
itself, a tuple, an array, a collection or a type of the program's own with one in it, nor be `object` or `dynamic`, so a
result used up within the trial is the trial's; one given from inside it to anything declared outside its lambda (a method,
a constructor, a list, a variable) but what keeps its warnings is dropped; the one allowance is a derived sketch's first
solve, with why), or be a local whose result or its `Diagnostics` go to those (or `Warned.Keep`, `Warned.KeepOnce`) in its
member, or a helper's parameter that goes there (such a helper keeps what it is given, judged by the parameter an argument is
given to, by its name where it is named, never its place); a method that gives one, taken as a delegate (`Select(a.Add)`), is
found too, as what it gives can't be followed; anything else, a bare `.Value`,
`TryGetValue` or `IsSuccess` among them, fails, but four sketch solves carried out of their method in a record and kept where
the exported code takes them (`SketchDerived.Value`, `SketchFollow.Solve`), listed with why; as does a result kept twice (a
helper that keeps one, kept again by its caller). And operations' programs are run with a warning forced on every Kerf
result their own steps take, each of which must be said in `Warned.Said`. **Feature depth's results, each decided**:

| Where | Kind | What a warning does |
|---|---|---|
| A taper's outline offsets: whether it keeps its shape (the whole outline, a hair, the holes filled, each face grown), its area along the length (the guard's), a wire's grown area (the allowance), and Through's length; and each face tapered alone, to tell whose solids meet (`EachFace`, a trial before: whether they meet decides a refusal) | a question (`Checks.Ask` of any result). `offset.approximate` is read, not doubt, only where the guard reads it (the whole outline's far area, the lofted area); anywhere else it is doubt like any other warning. Each face's own `modeling.taper-approximate` is read, as the whole call's is | kept as the node's once; one Kerf made and warned of leaves the judgement in doubt, outside a trial. No side is safe of a shape, so the judge goes on as it would, and says what it decided is unsure: a taper it gives is said unchecked (`swarf.taper-unchecked`, "Swarf couldn't be sure this taper keeps the profile's shape: Kerf gave a warning with an offset of the profile it was judged by"), one it refuses has "so this may be wrong" beside its reason. The outermost of Tapered and Through holds the doubt, so a tapered Through's length and its taper share it |
| Through's prism in line with the profile | a question, part of the Boolean's | kept once; in doubt as a doubtful Boolean there is (`swarf.through-unsure`, or refused, `swarf.through-unjudged`). The material in line is judged once, and the node says what it found from that judgement (it asked the Boolean again, and counted its warning twice) |
| Up to a face's prism, each way, and its split by the face (Kerf.Modeling's `Operations.Split`, which gives a result, where the shape's `Split` gave none) | a question: which way the face is and where the extrusion ends decide the value, and a piece of the split is it | kept once; `modeling.not-split` (the face doesn't reach the solid) is the answer, read; any other leaves the way in doubt, said (`swarf.up-to-unsure`), never a quiet turn the other way |
| A chamfer's figures that fit (each length, the angle); a refused taper's words and advice (where it changes shape, the faces Kerf can't taper, the figures that build) | trials (`Warned.Trying`) | not the node's, nor a doubt of the judgement, made before them; every figure advised is one a trial built |
| A sketch's first solve, before its pattern's or offset's copies are added, following its model edges or not | a stage the sketch is solved again from: its positions are used, and its issues the last solve's to say, as the node says them | tried in the exported code as in the node (`SketchDerived.FirstSolve`, or following's solve in `Warned.Trying`; following's troubles still refuse); the last solve's kept (`SketchDerived.Value`, `SketchFollow.Solve`) |

**A join in a node's work is caught by type too** (`NodeJoinsTests`): Swarf's core is compiled from its source in the test,
and every call of Kerf's `Add` that gives a `Kerf.Result` in the folders that run as a node's work (`Operations`,
`Sketching`, `Evaluation`, `Selection`, `Imports` and `Values`) must go to `Warned.Kept`,
`Checks.Ask` or `Results.From`, be given back, or be tried; an `Add` that can't be bound fails, as whether it is a join
can't be told. The text net now reads Kerf.Modeling's Boolean operations (`Operations.Split`, `Operations.Intersect`, the
holes' cuts, `CutSheet`, and those called bare) in a node's work as it reads a shape's, kept or counted. **What it doesn't
cover**: the App's, the Scene's and the heads' own code (only Swarf's core is compiled); in Swarf's core, any Kerf result in
a node's work that isn't a join or a Boolean (a fillet whose value isn't the node's, a solve) is still read only where the
exported program runs it; a local kept later is read as far as its member, not along every path; a result carried in a
record or a field (a `Solving`, a `Followed`) isn't followed; a lambda given as a delegate other than a trial's is found
only where it gives a result back; and the forced run forces only the model's own steps, Swarf's helpers being forced by
their own tests (`KerfSeam`). **Kerf drops some warnings itself**: a shape's `Split` and `Intersect` (and a face's) throw
on failure and drop the kernel Boolean's warnings (`Failures.Get`), and Kerf.Modeling's `Operations.Split` carries only its
own `modeling.not-split`, its inner Boolean's dropped the same way; Swarf uses the result form where there is one (Up to a
face), and a hole's sliver (a face's `Intersect`) and a nut trap's stretches along a line (a shape's `Intersect` with an
edge) have none (Kerf request).

*Changed* (*settled*, owner, 1 December 2026; *proposed* 24 November 2026, `chore/kerf-0.10-offline-3`, Kerf 0.10.0-offline.3 answering request 43):
**a point Kerf can't place inside or outside is never taken as outside.** Kerf's classifier now says so
(`Containment.Unknown`, its decision 9502): `IsInside` of a solid or a face throws `modeling.classification-unknown`, and
an operation that classifies points (a Boolean and its check, a distance, an offset, a hole) fails with
`measurement.classification-unknown`. `Explain` says either, for any operation, first among its codes: "Kerf couldn't make
the … and be sure it is right: it couldn't tell whether a point lies inside a solid, as it is too near a curved face (or
the solid isn't valid)", with what to try (move the parts 0.01 mm; check each solid is valid). Wherever Swarf asks
`IsInside` itself (holes, threads, nut traps, patterns, an Extrude up to a face) it asks through `Checks.Decided`, which
refuses in Swarf's words, `swarf.point-undecided`, naming the point, Kerf's words the detail: the node's error in the graph
(the evaluator takes a `Refused` that reaches it as the node's error) and the same refusal in the exported program, which
carries `Checks`. A solid's distance to another shape, which Kerf works out by classifying points too (an Extrude up to a
face, a pattern's copies against their solid and where they land, a thread's and a nut trap's surface checks), goes
through `Checks.Distance`, refused the same way; a nearest step's distance is the selector's refusal ("can't choose the
nearest"), in the app and the exported steps alike. Tests reach real
undecided points by Kerf's own per-thread switch of its classifier's budget (a tapped plate's thread); a face's
`IsInside` is two-dimensional and isn't reached by it. The hole command's offered spots leave out one Kerf can't place on the face; a nut trap whose pocket the
print checks can't place is checked as any ceiling and said as not checked as the trap's (`swarf.print-unchecked`).

*Changed* (*settled*, owner, 1 December 2026; *proposed* 26 November 2026, `kerf/offline-7`, Kerf 0.10.0-offline.7, its decisions 10601 to 10607 and
10701 to 10716): **a distance is judged by what Kerf proves of it, never by its figure alone.** Kerf's figure is how far
apart two real points of the shapes are, so the least is never more; Kerf proves the least to within its allowance (the
deflection or a thousandth of the figure, whichever is more, `DistanceResult.Allowance`), or, where it searched a face
only so far, warns `measurement.distance-unproven` with the least it may be (`lower`). `Checks.Proof` reads both as an
`Apart` (the figure, the least, whether proved). **Where Kerf didn't prove which side of a figure a distance is, the
check says what decides**: `Checks.Near` and `Apart.Within` take that decision as an argument, so no check can take a
side by default. It goes to the check's exact test where it has one: a nut trap's way out goes on to the air's own
analysis (the box less the part, classified: open, closed, or `swarf.nut-way-in` where that can't say); a pattern's copy
that a cut may miss is judged by what it shares with the target, and one a join may leave apart by which solid of the
result holds it; a thread's flanks are measured on their own; a thread's wall, where its face is a plane or a cylinder
along the axis, by that surface's own distance from the axis, which no point of the face is nearer than. Otherwise it
goes to an outcome said as "may", with Kerf's figure and how closely it proves it: "The part may leave less than 1 mm
round the thread of hole 1: Kerf measured the wall as 1 mm, proved only to within 0.0036 mm." A wall proved under 1 mm
is said to be thin; one proved 1 mm or more says nothing; one by a face Kerf couldn't prove the axis passes through is
never said to be thin, only that it may be. A sleeve whose faces Kerf can't place isn't used (the thread is cut in the part), a thread's mark whose
station may be gone is kept, a hole command's spot that may be by an edge isn't offered, and a copy that may only meet
a joined solid is said not to touch it "or meet it only along an edge or at a point". Only a check with no outcome of its
own (an Extrude up to a face and a taper's faces touching, a thread's and a nut trap's surface and floor) asks
`Checks.Within`, which refuses in Swarf's words saying what was checked (`swarf.distance-undecided`: "Kerf couldn't
measure a distance closely enough to tell whether two of the profile's holes touch: …"), never taking it as near or as
apart. (*Changed* in review, 26 November 2026: the first round refused everywhere, and a threaded hole at the least
wall, which had built, failed; the second took whichever side was cheapest, and said it as fact.) What chooses by Kerf's
figure (a selector's nearest step, Kerf's own shorthands) still raises its warning, said by `Explain` with its figures:
"Kerf couldn't prove a distance it measured making the … is the least: it found …, and the least may be as little as …,
so what was chosen by that distance (a selector's nearest step, say) may not be what is nearest". A selection's
remembered point on a face asks Kerf's distance itself, so no warning of it reaches the node.
Measuring gives an unproved nearest distance as found, "not proved the nearest", with the least it may be, and a headline
made of it says "at most". A point's distance to an edge is never left unproved by Kerf (it searches faces), so a
sketch's own joins (`SketchFaces`) are unchanged; Kerf now measures a point on an edge by its end as on it (0), not as
the vertex's distance, which Swarf's checks only ever wanted.
*Changed* (*settled*, owner, 1 December 2026; *proposed* 27 November 2026, `kerf/offline-8`, Kerf 0.10.0-offline.8, its decisions 11302 and 11305):
**Kerf's allowance is what the method that settled a distance proves**: 1e-7 (the deflection), or 2e-7 against a
classified solid, where every near pair is settled in closed form (two planes, a plane and a line, a pin in its hole, a
sphere, two cylinders by their axes), and a thousandth of the figure only where a search proves only that share
(free-form faces, a thread's helical faces, most pairs with a cone, two skew circles). Measured: two cubes 0.2 apart,
1e-7 (it was 0.0002); a Ø5.8 peg in a Ø6 hole, 1e-7; a plate's side or a boss's cylinder 3.6 from a hole's axis, 1e-7;
a cone's rim 0.2 from a cube, 0.0002. **A line a check draws is met within a millionth** (`Checks.AtTheLine`, 1e-6 mm,
the figure under which shapes touch): a distance proved no less than its line less that is at the line. So a thread's
wall of exactly 1 mm by a plane or a cylinder is quiet by Kerf's proof alone, before the surface's own distance
(`Threads.Clear`) is asked, and Check fit's least gap does the same (C30). A thread's flanks are helical B-splines:
Kerf still proves no least there ("Not changed", its decision 11305), so an M5 bolt's flanks are as offline.7 said them,
"at most 0.0999 mm … by construction". Shapes overlapping by under 0.001 are now nought apart, inner (decision 11302):
the checks that read nought as meeting (Check fit, an STL's bodies) go on to Kerf's intersection, as for any meeting.
*Changed* (*settled*, owner, 1 December 2026; *proposed* 27 November 2026, `kerf/offline-9`, Kerf 0.10.0-offline.9, its decisions 11401 to 11405):
**a thread's helical faces are proved too.** Kerf recognises a thread's flanks, crests and roots as ruled helicoids of one
screw (by a proof that they lie within 1e-6 of the exact form) and proves the least between two such threads, and between
one and the coaxial cylinders, circles and planes that meet it, in closed form at each angle between them: a bolt in its
tapped hole, M3 to M12, coarse and fine, in step or out, either hand, to 2e-7, and to about 5e-6 where the least lies on a
chamfered tip's section edges. An M5 bolt's flanks in its hole are 0.0998678 apart, proved, and a reduced shank 0.067
from the hole's crests is proved too close where it was not checked. **Kerf's proved figure is the truth; Swarf's hand
figure is not.** The hand figure for a thread's flanks, δz/√(1 + tan² 30° + (P/2πr)²), takes them for planes at one
radius and is first order: within about 5e-6 of Kerf's (0.099865 against 0.0998678 at M5), and 0.1 without the lead's
term. No check computes it, and the tests compare with Kerf's figures. Where Kerf still only searches (threads whose axes
or pitches differ, which Check fit still takes as going together within 1e-4 mm, 4.5e-5 rad and 1e-6 mm; tapers; flanks
that aren't ruled), it is proved only to a search's share or not at all, and said so with the cause (C30).
In the same move, **a tapered Extrude's shell is exact** (K3f, decisions 3221 to 3225): its inside is the taper's own sides
moved in by the walls. The shell of a line meeting an arc at a thousandth of a radian, tapered 5° and shelled 0.5 mm,
which Kerf's offset refused, now builds (180.59661 mm³); square and disc tapers shelled 1 mm hold their closed-form
volumes, as they did on offline.8. A taper's shell whose inside would cross itself is refused as the taper is
(`modeling.taper-changes-shape`, with the thickest walls that keep its shape as its limit), and Shell says so in its own
words, "the solid is a taper, and its inside … would cross itself …, so the thickest walls that keep its shape are just
under 0.6227 mm", with what to try, where it said only "Kerf couldn't build this shell".
*Changed* (*settled*, owner, 1 December 2026; *proposed* 30 November 2026, `kerf/offline-12`, Kerf 0.10.0-offline.12, its decisions 11701 and 11801):
**a sweep that misses one of its sections is said so.** Kerf now measures a sweep through two or more sections against
them and, where it passes further from one than its tolerance, keeps it and warns `construction.sweep-misses-section`
(`largest`, `tolerance`, `section`), which Kerf.Modeling's `Sweep` gives as `modeling.sweep-warning` with the same
values. `Explain` says it, for any operation, "The sweep passes as far as 0.0001235 mm from its section 3 where Kerf
sampled it (it may stray further between the samples), further than its tolerance of 0.0001 mm, so it doesn't pass
through that section as drawn; Kerf kept it as made", the figure cut up. `largest` is the furthest of Kerf's samples, no
bound on the sweep: it may pass further between them, so the words say where it was measured and never "up to"; and,
under the kernel's code with no `largest`, that Kerf couldn't measure it against its sections. Kerf.Modeling gives every
warning raised in a sweep under its one code, keeping no trace of the kernel's (request 59), so under that code only the
three values together are said as a miss; anything else is said plainly, "Kerf warns about this sweep", with Kerf's
words beneath, never dropped (`KerfOffline12WordsTests`, which also takes Kerf's own case of five sections at a
tolerance of 1e-8 through the words). Swarf's Sweep takes one profile, which Kerf doesn't measure and whose solid is
unchanged, so no node of Swarf's gives it yet. Kerf's other new refusals reach no maker: a sweep through several
sections along a guide kept in contact is refused only on a path Kerf's internal code takes, and Swarf offers no full
round (`Operations.FullRound`, whose refusals are `modeling.no-solution`); were either to come, it reads plainly, with
Kerf's words, as any code the table doesn't know.
*Changed* (*settled*, owner, 1 December 2026; *proposed* 30 November 2026, `kerf/offline-13`, Kerf 0.10.0-offline.13, its decisions 12101 and 12001):
**a solid turned from a spline shells, and a piece of a closed curve too short for Kerf is said.** Kerf's offset makes the
inside of such a solid an offset of a B-spline whose circles are three rational arcs, whose loose box reaches twice the
radius out, and its size check read that box, so a right shell was refused (`result.invalid`, "it reaches 34.02 past its
input's box and more"), said "The shell couldn't be made with walls 2 mm thick". The check now bounds such a face by its
control hull, refined until it fits (K-34), so Shell builds Kerf's own bowls drawn in Swarf, a four-point spline closed
by lines and revolved: leaning out, open at the rim, and waisted, open at both ends, at 0.5, 2 and 5 mm inside, each
within 1.6e-9 of the volume by Pappus on its wall's section and its inside the thickness from the side to 1e-6, both worked
apart from Kerf (`RevolvedSplineShellTests`). Shell outside builds too, and was found quietly wrong in two ways (the review of
512ea9f6), now said: Kerf extends the outside wall's offset of the spline up to the open rim by an approximation (the
leaning bowl at 2 mm: its rim a B-spline 0.003 mm out of round, the wall right away from it), and Kerf.Modeling's `Volume`,
integrated to 1e-6, read the bowl at 0.5 mm 7115.37 mm³ where it is 7126.21 (0.15% low; 7126.2127 integrated to 1e-10,
7126.2145 by Pappus with the side's tangent carried on to the rim, worked apart from Kerf). So an outward shell whose walls
where a free-form face (a B-spline, Bézier or turned spline) meets an open face warns `swarf.shell-rim-approximate`, "The
shell is built, but its outside walls over the solid's free-form faces … are approximate where they meet the open faces
…"; and **every volume Swarf shows or reports is read through one figure, `Volumes.Of`**: for a solid with a face on an
offset surface, measured to 1e-10, and shown so; where that measure fails, Kerf's usual figure marked "(unconfirmed)";
for any other solid, Kerf's usual figure, bit for bit. 1e-8 isn't fine enough: it agrees with the default there (to 5e-8).
The check is where the volume is read, not where the solid is made (round 2 warned at the Shell node, and the warning was
lost at the next: a Move showed 7115.37 mm³), so a moved, joined or filleted shell shows the finer figure too, and so do a
spline Loft shelled *inside* (1867.2848 mm³ at 1e-6, 1867.2997 at 1e-10, 8e-6 low) and any solid made from these. It is
kept by the shape it is of, found by Kerf's partner (a moved copy) through an index on the shape's own hash, and held only
weakly, so it is measured once; a step's own check that it made a volume reads Kerf's usual figure, kept alike. A compound
of several shapes (a part of several bodies, a node's several shapes shown together) is the sum of its top-level shapes'
figures, each kept as its own, which is Kerf's own measure of a compound (it integrates each part's faces and adds them), and
the parts are usually nodes' results measured already. Bodies that overlap are counted in each, as in Kerf's own figure
for a compound. The sum differs from integrating the whole at once by more than the 1e-10 asked of each part, though far
less than anything a part's volume is used for: the bowl's shell joined to a box apart reads 8126.212684 summed (the shell's
own 7126.212684 and 1000) and 8126.212630 integrated whole, 6.6e-9 apart and both 2.6e-7 from Pappus. A difference that
small can still tip the last of the four places shown where a figure sits on a rounding edge, as this one does: 8126.2127
summed, 8126.2126 whole. **Every fine measure goes through one queue,** as it can take
seconds (10 s for the leaning bowl shelled inside, loaded) and Kerf doesn't stop one begun (it checks for cancellation only
between faces: request 61): at most two workers (a quarter of the cores, at least one), newest asked first, a shape queued
or begun joined, never queued twice, and a queued shape dropped before it is begun if its solid is gone or nobody wants it
(its evaluator's wait cancelled, its node superseded, and the app not having asked); begun, it runs to its end and is kept.
The evaluator asks after each node, waiting under the node's cancellation, so the app finds its results measured; what the
app shows (a summary, the graph's rows, the inspector, a list's items) asks without waiting, says "volume: working…"
meanwhile, never Kerf's usual figure, and is drawn again when a figure lands (`Volumes.Measured`, posted to the app's thread
and counted in the state, `VolumesLanded`), so "working…" always clears by itself. Work off the app's thread that reports a
volume (Measure, an export, Check fit, the assistants, a part placed into another) waits for it. `Volumes` is a cache,
Swarf's one static state of the kind: weak keys, the entries, index and queue under one lock that is never held while
measuring, finding faces or raising an event, and dropping an entry only ever costs measuring again. Where a volume is
read: a value's summary (`PartValue.Summary`, `Settings.Show`, `NodeText`), the inspector, Measure's overall and together
readings, the assistants' "Result", an export's check of its mesh (`BodyMeshes`), Check fit's overlap (its message and
the panel), a part placed into another (`Placing.Overlap`) and a hole's cut behind its face; volumes compared inside a check (a Boolean that changed nothing, a pattern's
copies, a thread's or taper's own measure against its formula, a body's identity in the view) stay Kerf's usual figure,
measured alike on both sides.
*Changed* (*settled*, owner, 1 December 2026; *proposed* 1 December 2026, `fix/kerf-warnings-everywhere`, PR A of four): **a volume's warnings travel
with the figure.** What Kerf warns in measuring a volume, finely or by its usual figure, is kept on the cache's entry with
the figure (`Volumes.Figure.Warnings`; a compound's, each part's), so every reader finds them, the first or the hundredth,
in a node or not. A measure is made apart from whoever asked for it, in an empty flow (Kerf's cancellation alone carried
in), so its warnings never land in the asker's capture by accident, and **a worker inherits nobody's flow** (started with
the flow suppressed), so a node whose warm happened to start one never says the warnings of what it measures for others. A
node is given a figure's warnings where **its own asking measured it** (its check that it made a volume measured the usual
figure afresh, or its warm waited for a fine figure not yet kept: the node that made a shell says the shell's), and where
**its own decision reads it** (`Volumes.ForDecision`: a part placed into another, a hole's cut behind its face; each
distinct warning once for the decision, however many of its figures share it; and a solid refused for having no volume,
on the refusal); a node that only reads a figure kept already, such as a Move after the shell, says nothing, so a shell's
warning isn't said again by every Move after it. Where no empty flow can be had (a browser without threads) a node's
measure is made in place inside a capture of Kerf's own, so the entry keeps the warnings and the node, which Kerf raises
them into too, is given them once. Showing them beside the figure (the inspector, Measure, Check fit, an export, the
assistants) is the next step.
*Changed* (*settled*, owner, 1 December 2026; *proposed* 1 December 2026, `fix/kerf-warnings-surfaces`, PR B of four): **every surface outside a node
keeps and says Kerf's warnings.** A surface calls Kerf's measuring and checking through one helper,
`KerfWarnings.Taken(() => …)`, which runs the work inside a capture and gives back what it gave with every warning Kerf
raised in it, gave on a result it went on with, or carried on a volume it read (`Figure.Warnings`), but a probe's. Inside
a node's work, or another surface's taking, it opens no second capture and gives nothing: the outer scope has them, once.
`KerfWarnings.Said` says the same code and words once, counted by how many times Kerf raised them (a raise is one
diagnostic, the same in every scope that heard it, so a figure read three times is one) and naming every place they
arose (a pair's or a body's names, where the surface takes each step apart) and every shape Kerf named, as a node's value
says a repeat; none already said with the same Kerf words; in Swarf's words where `Explain` knows the code, and otherwise
"Kerf warns about this …" with Kerf's code and words, never dropped. So the print face's boxes and turn, Measure, Check fit, the print checks, an export (its mesh's volume check
by the body's name), the inspector's figures and the assistants' describe and check each say them; a figure that carries
warnings is marked where it is only summarised ("7,126.2 mm³ (Kerf warned)"), and a graph row's figure so is marked in
the warning colour with Kerf's words on hover, though its node said nothing (a Move after a shell). A threaded hole's
seeded figure keeps its measure's warnings for later readers, and its node still says them. **A node's work never
inherits another's scope:** the evaluator runs each node through `KerfWarnings.ForNode`, which, where a scope of Swarf's
is already open (a scheduler running it inline, or a task carrying its starter's flow), sets it aside for the node's work
and opens the node's own at the root: the node says its warnings once, on its own value. The starter's own capture
still hears what Kerf raises in the node (over-loud, never lost); what is kept on results stays the node's alone. It
never throws, so the maker never loses a correct result to it; the case is told to the trace, and in the tests
(`KerfWarnings.Inherited`, armed for every test of Core, App and Assist) it throws `InheritedScopeException`, which a
strict store passes on to the test that caused it, and is recorded, so the run fails at its end even where a catch hid it. Nothing else of the flow is set aside, as
a node needs the test seams and Kerf's other flowing settings, so a bare capture of Kerf's open where the work began
likewise stays the parent of the node's and hears what Kerf raises in it too. Kerf will one day carry a shape's warnings on the shape (its A5); then `Taken` alone changes.
*Changed* (*proposed*, 1 December 2026, `fix/a-volume-kerf-cannot-confirm`; the rest stands as settled): **a figure Kerf
can't confirm is shown unconfirmed, with Kerf's words, never thrown, never quiet.** Where Kerf can't confirm even its
usual figure of a solid's volume or area (`measurement.unconfirmed`: a face whose figures finer integrations don't agree
with, or whose boundary can't be read; NIST's CTC-02 in its AP203 file with PMI, face 369), the figure is Kerf.Modeling's
own sum made piece by piece (a compound's volume its solids' and shells' alone, at any depth, as `CompoundExtensions.VolumeOf`
adds it; its area every face's), each piece Kerf can't confirm taken at the first coarser precision Kerf confirms (1e-5,
1e-4, 1e-3), and failing those by its fixed rule; the whole is marked "(unconfirmed)", and each such piece's error is kept
with it as a warning (`Volumes.IsDoubt`, carrying `asked`, `confirmed` and `dimension`), so every
surface that says a figure's warnings says why: "Kerf couldn't confirm this volume to 1 part in 1,000,000, so it is
shown unconfirmed: Kerf confirms it only to 1 part in 100,000." It isn't also "Kerf warned". Such a solid was refused at
every step's check that it made a volume, and its STEP file as one that "couldn't be read"; a STEP import's check that a
body is inside out reads Kerf's usual volume, and where Kerf can't confirm it, the sign by Kerf's fixed rule, which the
warning then says. **The app's thread never makes the coarser tries** (a whole integration each, about 25 s on that
file): where Kerf can't confirm a usual figure asked for there, it says "volume: working…" while the tries are made off
it, and the app is told when the figure lands, as a fine measure's is. Kerf's first try at its usual figure can still run
on the app's thread, for a part no step measured (every step's result is measured in its step), but at most once a
figure: a drawing after it reads "working…" without trying again. Where the work off the app's thread fails outright (not
Kerf's unconfirmed), the app says so, never "working…" for ever, sorted by Swarf's one answer to whose fault it is
(`KerfFaults.Whose`, under C10's fault rule below): a bug in Kerf "not measured: a bug in Kerf", with Kerf's words and a
request to report it; Kerf's refusal "not measured: Kerf failed", with Kerf's code and words; a fault in Swarf "not
measured: a fault in Swarf", never put on Kerf. Work off the app's thread measures for itself, and fails where it does. Where the fine measure of a solid with an offset face fails,
why is said the same way (asked 1e-10, confirmed 1e-6); it was only marked. **A solid's area is read through
`Volumes.AreaOf`** by the same rule, kept with its volume (Measure's overall reading, the assistants' describe, an
export's check of its mesh), where Kerf's `Area` threw; the inspector reads it by `Volumes.ShownArea`, which never measures
on the app's thread: "working…" until it is measured off it, on first asking (an area isn't measured after every step, as
nothing in a step reads it). **A body's fingerprint** (`BodyPrint`, C17) takes its
centre and inertia from Kerf, which may not confirm them (to 1e-9) where it confirms the volume (NIST's CTC-02, AP203
geometry only: its volume confirmed at every precision from 1e-6 to 1e-10, and shown rightly as Kerf's usual figure, 47,100,608.3925 mm³; Check fit, the print checks and an export
died on it); a print is never shown, only compared with one worked out alike, so there it is Kerf's fixed rule's, all from
one measure. Kerf is asked to say which figure it couldn't confirm, and to give it with the doubt (request 64).
Thicken outward and inward of the turned face, and an extruded spline shelled outward, measure alike and their rims are
round to 1e-6, so they aren't warned. Walls too thick outside are refused with advice of their own ("outside, they must
turn round the solid's hollows and inside corners …"), not "fit inside the solid's thinnest part". Kerf is asked to
measure and extend such offsets right (request 60). **This changes a saved model's result:**
such a shell was an error and is now a solid. Walls too thick for the bowl are still refused, now with their own causes
(`offset.face-left-out`, `modeling.offset-failed`) where the size check refused them first. The size check's own refusal
is still `result.invalid`, in new words ("it reaches past its input's box grown by" the allowance), with no value, so it
reads as before, "The shell couldn't be made with walls … thick", Kerf's words beneath; it now refuses only a result whose
proved enclosure reaches past its input, so a shell it refuses is wrong, never merely loose. A piece of a circle, ellipse
or closed spline spanning less than 1e-9 of its parameter (`construction.piece-too-short`) was made the whole curve,
unsaid, and is now refused: a DXF arc from 10° to 10.00000000001° came in as a whole circle 4π long beside its square, and
on offline.13 failed the whole drawing, so a drawing's arc spanning under 1e-8 rad is read as its chord (within r·θ²/8 of
it, 1.25e-11 mm at the 1 km Swarf reads; 1e-8, not Kerf's 1e-9, as Swarf hands Kerf degrees and the round trip left 3 of
957 spans just over 1e-9 refused, such as 3.14 to 3.140000001), and a chord shorter than the 1e-6 a path closes by is
dropped and said with the arcs of no size, never vanishing unsaid. A STEP file's edge that short is kept as the file gives it, with a warning in Swarf's
words, `swarf.import-step-piece-too-short`, "… where one is on a solid imported, a cut, fillet or other operation that
meets it may take it for the whole curve, or fail", so worded as Kerf names the edges by the file's numbers, not by shape
(Kerf's words beneath); and `Explain` says the code, which no known way in reaches (a sketch's arc that short is refused
first, `sketching.degenerate`), for a sketch or an import as "A curve of the sketch is a piece of a circle or other closed
curve too short …", and for any other operation as an edge it made, "Change a size … a little", never "draw a line"
(`ImportTests`).

*Changed* (*proposed*, 1 December 2026, `kerf/offline-14`, Kerf 0.10.0-offline.14, its decisions 12301 to 12304):
**a bug in Kerf is said as one, never as the maker's size, by one rule for every search and judgement Swarf makes over
Kerf's results.** Kerf sorts a 2D fillet's or chamfer's failure into OCCT's own and a bug in its port (`engine.fault`),
and where a step after the size asked (a larger size tried, a corner built alone, a face read for a sliver) meets a bug,
composes the failure as the size asked's own, then a notice (`fillet.interrupted` in the kernel,
`modeling.fillet-interrupted` in Kerf.Modeling), then the fault's own entries. Swarf read the first entry alone, so the
notice and the fault were dropped, and a fault met by the size asked itself read, on a fillet, as "Try a smaller size";
and Swarf's own searches over Kerf's trials (a chamfer of two figures, a taper, a pattern's step) took a fault as a figure
that doesn't fit: a 20 × 10 rectangle 10 mm long at 5°, its taper faulting in Kerf, was refused "Make the taper smaller",
the fault's words dropped (the review of `kerf/offline-14`).

**The rule** (`KerfFaults`, in the code the exported program shares, read by code, never by words):
- **Whose fault it is: one answer for all of Swarf** (`KerfFaults.Whose`; *Changed*, *proposed*, 1 December 2026,
  `fix/a-volume-kerf-cannot-confirm`). An exception is a **bug in Kerf** where it is a fault already met (`KerfFaulted`),
  Kerf's failure holding `engine.fault`, or of a kind Kerf calls a bug (`Diagnostic.IsKernelBug`: a null reference, a bad
  cast, an index or argument out of range, a division by zero) **thrown inside Kerf**; **Kerf's refusal** where it is
  Kerf's failure (`ModelingException`) or anything else thrown inside Kerf; and **a fault in Swarf** where it was thrown in
  Swarf's own code, of whatever kind. Where it was thrown is the innermost frame of Kerf's or Swarf's code (a frame of
  .NET's own belongs to whoever called it; an exception rethrown across a task keeps its first frames); with neither (a
  stack cut short), it is Swarf's, as putting it on Kerf needs evidence. `IsKerfBug` is `Whose` giving a bug in Kerf, and
  `KerfFaults.Sort`, where a search or judgement catches one, ends the work at a bug in Kerf, lets a fault in Swarf go on
  as thrown, to the evaluator's safety net ("… failed in a way Swarf doesn't expect", what was thrown as the detail), and
  returns only Kerf's refusal, to be read as a failure. What changed for the searches and judgements: `IsKerfBug` called a
  bug of Kerf's kind a bug in Kerf wherever it was thrown, so an index out of range in Swarf's own code there was said as
  Kerf's bug; now it goes to the safety net, never said as Kerf's, nor as a size or a shape. The volumes' and areas'
  failures off the app's thread (C10's volumes, above) are sorted by the same answer.
- **A fault ends the work.** Every Kerf result a search or judgement reads goes through `KerfFaults.Check` (the questions
  `Checks.Ask` asks, a Boolean or an offset; a taper's build in `FeatureDepth.Judge`; a trial, through `KerfFaults.Unbuilt`,
  given its diagnostics and never its result), and an exception caught as a size or a shape that can't be made is first
  sorted by whose fault it is (`KerfFaults.Sort`, below): a thread's shape, its sewing, a taper's outline areas, a hole's
  cut behind its face; a selector's steps too. A refusal made from a
  failed Kerf result with advice for another figure asks `Check` first too: a thread's cut ("Try another Allowance…"), its
  chamfered start's ring ("Leave the Chamfered start off"), a nut trap's pocket ("Try another Allowance or Turn…"). Each
  throws `KerfFaulted`, saying what was being tried and whether it was the figure asked. A selector's steps
  are held to it too, and stay a `SelectorException`, so State and the app catch it unchanged: Kerf faulting as it applies
  them, or as Swarf applies them one more at a time to find the step that doesn't apply, is "Kerf couldn't apply the
  selector's steps: it met a fault of its own, a bug in Kerf, not a problem with the steps or the shape", never a step said
  not to suit the shapes. (An export's mesh and write, which advise no other figure, still say Kerf's failure as their own,
  the fault's words beneath.)
- **What is said.** Where the figure asked met it, the bug, as Kerf's diagnostics give it: "Kerf couldn't build this
  extrusion: it met a fault of its own, a bug in Kerf, not a problem with your model.", asking for a report. Where a step after it did, the figure asked's own failure, then Swarf's notice
  `swarf.search-interrupted` ("While Swarf tried a taper of 30° over 10 mm, to find what fits, Kerf met a fault (a bug);
  its details follow."), then the fault: the chamfer's own Kerf failure (`KerfFaulted.Composed`), or the taper's own as its
  judgement found it, a Swarf refusal carrying the notice and fault in `Refused.Diagnostics` (`KerfFaulted.After`), which
  `ErrorValue.Of(Refused)` says with "While this was looked into further, Kerf met a fault of its own, a bug in Kerf …" and
  "And report Kerf's fault". A fault in a check with no failure of its own (the offset the judgement asks first) is "Swarf
  couldn't finish the extrusion: Kerf met a fault of its own …". No figure from a search cut short is given.
- **In the detail, in Kerf's order, each once.** An error keeps the first entry's code and words and the places of the
  entries before the notice (its corner was only being tried); the notice's and the fault's words follow, so the inspector,
  a node's tooltip, the problems list, the assistants and the command line, which all show the detail, keep the order.
  Every refusal becomes an error through `ErrorValue.Of`, so none drops it.
- **Kerf's own words are kept.** Kerf.Modeling's 3D fillet and chamfer still word a fault as any failure, "…failed; try a
  smaller radius, or MaxFillet …" (K-39 sorted only the 2D ones: request 63). Swarf doesn't hold them back, as they are
  Kerf's, beneath; for a fillet or chamfer (the operation, or Kerf's fillet or chamfer code), whose words advise one, its
  message adds "No size Kerf's words below suggest is known to help."
- **Doubt is not least.** A pattern's step that stands its copies apart is found by halving, each Boolean in doubt taken as
  overlapping, so the step found, every pair at it surely clear, is one that clears; where any Boolean on the way was in
  doubt it isn't known to be the least and is said so ("A Spacing of 10 mm stands them apart (Kerf left some spacings Swarf
  tried on the way in doubt, so a smaller one may too)"); a ring's turn is never called least. Where no turn is given and a
  Boolean was in doubt, the ring says that, never that copies meet copies further apart.

A chamfer of two figures Kerf finds too large is said by both ("A chamfer with lengths of 2 mm and 25 mm is too large for
its edge"), as Kerf's limit is of whichever length it found too large. A face the taper can't be built for alone is said to
have free-form curves only where it has them. No input is known to make Kerf fault, so the tests plant Kerf's own
diagnostic of a bug's exception where Swarf reads each result (`KerfSeam.Faults`, by site: the taper asked, a trial, a face
tapered alone, a question, a Boolean, a chamfer), and show each site's words; with the rule turned off, seven of them fail
(`KerfFaultTests`).

**Round corners changed results** (decision 12304): a sketch with a circle or ellipse in it, given every vertex, failed
("Vertex must connect exactly two edges", the curve's seam) on offline.13, and now rounds its corners and leaves the
smooth seam as it is: a 20 square less a circle of 3 rounds to 400 − 4r²(1 − π/4) − 9π (370.867 at 1, 364 at 3; the
disc the drawing also makes, 9π, whole). Only a closed curve kinked at its seam (a closed spline that isn't periodic) still
fails, `modeling.fillet-failed`, saying why. A radius from 1e-12 to 1e-6 on a square fails `modeling.fillet-failed`,
naming a radius shown to build, where it failed `construction.disconnected-wire`. **This changes saved models' results**
(an error is now a sketch), allowed before 1.0. Kerf's other new words (one that all but uses an edge up, one that overruns
it) reach a maker through Round corners as "Kerf couldn't build this rounding." with Kerf's words beneath; Swarf meets the
kernel's 2D codes (`fillet.too-small`, `fillet.leaves-sliver`) only through a 2D chamfer, which it doesn't offer.

*Changed* (*proposed*, 1 December 2026, `kerf/offline-14`, the owner's ruling of 1 December 2026): **a check made after a
node has built that meets a bug in Kerf keeps the node's result, with a warning as serious as an error.** The fault rule
above ends Swarf's own work at a fault; where that work is a check of a result already made, failing the node would take
the part away for a question about it, where a doubt only warned. So the part is kept, and what the check left open is said as unknown, what was
established before the fault as known: "This pattern's copies overlap each other: their joined volume is less than theirs
together. Which of them do, and what stands them apart, isn't known: a check on it met a bug in Kerf. Report Kerf's
fault." (a pattern's Booleans are asked only once its joined volume shows the overlap; a mirror's, once it has the solid's
volume and box; a hole's, a nut trap's and a placed part's establish nothing first: "A check on this hole met a bug in
Kerf, so what it cuts behind the face it starts on isn't known. …") (`Notice.Unchecked`; a nut trap's `Finding.Unchecked`, in the exported code), under `swarf.search-interrupted`, with
Swarf's notice of the step and the fault's own words beneath, in Kerf's order. Such a warning is **grave**
(`Notice.Grave`, a new severity a warning carries): shown as an error is wherever warnings are shown, the graph's row in
the error's colour (and a group's own mark and tooltip, "1 node inside warned as seriously as an error", apart from those
that failed), the view's count of problems, the problems list (its entry, its label "Warning, as serious as an error", its
count "2 errors, and 1 warning as serious as an error"), the inspector, a hover's words, the assistants' and the command
line's "WARNING, AS SERIOUS AS AN ERROR" and their summary ("0 errors, 1 warning (it is as serious as an error).").
**It never vanishes downstream:** it travels with what is made from its node, as a warning raised to travel does
(`Notice.RaisedAt`, C24), so a Join of the pattern is marked too and the problems list says it once, where it was raised;
and an export's notes and Check fit say every grave warning on what they take, or on anything it was made from, or a whole
model's list items, first, naming the node it was raised at ("On row (node 2): …", `GraveWarnings.On`). The checks
it covers: a pattern's overlap, its search for a step that stands the copies apart, whether its copies land on the solid
and whether each met its target; a mirror's landing on the solid; a hole's cut behind its start face (a threaded or nut
hole's too); a nut trap's check of its pockets and slots and of each nut's way in; a placed part's overlap. Nothing after
treats the result as checked: no overlap, step or cut behind is said of it. A fault while building the result itself, or in
a search for the figure asked, still fails the node, as above. Tested at each kind of site with `KerfSeam.Faults`: the part
kept, the warning grave with the fault's words, in words (`GraveWarningTests`) and in the app's colours
(`GraveWarningUiTests`).

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D8 and D9, pull request F6): **numbers keep their
units, and a vector is three expressions.**

- **A number keeps the unit it was typed in:** `mm`, `cm`, `m`, `in`, `ft` for a length, `deg` (typed `°` or `deg`)
  for an angle; a plain number (a count, a factor) has none. Its value is still millimetres or degrees (a
  `NumberValue`), and the literal (`Literal.Unit`, `Literal.Typed`) keeps how it was written, so the file
  (`{"number": 1, "unit": "in"}`, a plain number `{"number": 4}`), the graph, the inspector and the tools show `1 in`,
  and expressions mix units: `2 in + 3 mm`. Degrees are the only angle unit.
- **A document has a length unit,** `mm` or `in`, in the file's `settings` (`{"units": {"length": "mm"}}`; a file with
  none is in millimetres). It is the unit a bare number typed into a length is given, at the moment it is typed, and
  the unit results, sizes and a sketch's dimension labels are shown in. Nothing reads it later, so changing it changes
  no number already there and never the model. It is chosen from the palette (Lengths in millimetres, Lengths in
  inches) and shown on the view's status line; it is an edit, undone as any is.
- **A bare number is never stored.** This reverses the rule above that a bare number beside a length or an angle in +
  or − takes its unit when the expression is worked out (the `bare` operand goes): it is given its unit as the text is
  read (`Expressions.Parse`), and stored with it. On its own, or with bare numbers alone in a sum, it is of the field's
  kind (a length in the document's unit, an angle in degrees, a count plain). Beside a number whose kind can be told
  from the graph as it stands (a literal, a Number node's own value, a sketch's dimension, a function input's declared
  unit, a loop's pass, followed through names, paths and the operators) in a sum, a comparison, `min`, `max` or
  `atan2`, it is of that kind: in an inch document `width + 0.5` is stored and shown as `width + 0.5 in`. Beside × or ÷,
  or under `sqrt`, `asin`, `acos`, `atan`, it is plain; under `sin`, `cos`, `tan`, an angle. Beside something whose kind
  can't be told before it runs (a function's result, a list's item), it is refused, saying so; so are bare numbers alone
  that come to a plain number where a length or an angle is wanted (`10 / 2`).
- **A decimal comma** is read in the app's fields that hold one number, with a unit or without (`2,5`, `2,5 mm`,
  `Expressions.ParseField`), and nowhere else: in an expression or a list a comma separates, a field that could be
  read both ways (`1,234`) is refused, saying why, and the assistants' text never reads one, so `(2,5, 0, 1)` is four
  numbers. Numbers are always shown with a point.
- **A vector is three expressions** (D9): written in, it is an inline `value.vector` with three number arguments, each
  any expression (`Literals.Vector`); otherwise a reference to a node that gives one. The vector literal leaves the file
  and the graph. The inspector's three boxes are expression boxes, which say what they refuse. The one vector literal
  left is a sketch's point, where the maker drew, and a dimension's label offset: two numbers in millimetres on the
  sketch's plane, `{"point": [40, 0]}`, held only in a sketch's nodes.
- **A function input's default is any argument that refers to nothing** (a literal, an expression of literals, an
  inline vector), so a Vector input can have one; it is worked out where the function is (`Literals.Value`).
- **The C# export** writes numbers in millimetres and degrees, as Kerf takes them, with what was typed in a comment
  where it was another unit: `50.8 /* 2 in */`. A default C# can't hold as a constant (a vector) is said in a comment,
  as every call gives every input.

*Changed* (owner's rulings of 20 November 2026 on the review of pull request F6, #158):

- **A Number says its kind** (`value.number`'s `kind`: `length`, `angle` or `number`, a choice stored by key, a length by
  default), shown beside its box. A number typed there without a unit is of that kind; a value of another kind is the
  node's error. What a name measures is read from the Number's kind, never its value.
- **Bare numbers alone, worked out, where a length or an angle is wanted** (`10 / 2`, `2 * pi`, `round(10 / 3)`) are
  accepted, the result in the document's unit, stored with the unit on the first factor or dividend (`10 in ÷ 2`) or as
  `× 1 in` where none can carry it; `width + 2 * 3` is `width + 2 in × 3`. This replaces their refusal above.
- **What can only fail is refused as it is typed,** with what to write: a result of another kind than the field takes
  (`30°` for a length), a length plus a plain number, a length times a length, a number over a length (`1/2 in`).
- **A length is never rounded** by `round`, `floor` or `ceil`: rounding in millimetres would change in an inch
  document's eyes, and rounding in the document's unit would let the unit change the model. Write
  `round(x / 1 in) × 1 in`.
- **A box shows every figure** of a number, its unit beside it only when it's the one a bare number typed there would
  get; leaving a box as shown changes nothing, and an edit is compared as a value with its typed unit, never as text.
- **The tools** read a bare length as millimetres in a document in millimetres, and refuse one in any other, in
  arguments, starters, sketch text and points alike; they report every length in the document's unit, with it.
- **A sketch's text form** reads a dimension's value as the dimension's kind, in every unit, and writes it back in
  the unit it was typed in; a point or a radius bare is millimetres. A file holding a plain number where a parameter
  takes a length or an angle is refused.
- A node can't be named a unit's word (`mm`, `in`, …), and `5'` and `5"` are refused, saying to write `5 ft`, `5 in`.
- A function input whose kind changes loses a default that no longer fits, and says so; a vector's default is split
  where the expression reader finds its commas.

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D10, pull request F9, 20 November 2026): **planes
and axes are values,** as this convention always listed them. Two kinds, `Plane` and `Axis` (`PlaneValue`,
`AxisValue`), each Kerf's own object. Written in, only a standard one, by its key: `{"plane": "XY"}` (XY, XZ, YZ),
`{"axis": "Z"}` (X, Y, Z); any other is a result, of `plane.offset` (a plane and a Distance along its normal),
`plane.of-face` (one flat face; its origin the model's, or the face's centre), `axis.of-edge` (one straight edge),
`axis.of-face` (a cylinder's or a cone's face) or `axis.through` (an axis moved through a point), written inline or as a
named node, a work plane. A point stays a vector from the origin. **Where a plane goes, one flat face may be given; where
an axis goes, one straight edge or one round face** (`Planes.Convert`): the evaluator converts it, as it converts a group
to its shape, and the selection's warnings go with it; anything else is an error naming what was given and what is
wanted (`swarf.not-a-plane`, `swarf.not-an-axis`, with what to try). Kerf's normals stand: XY's is +Z, XZ's −Y, YZ's +X.
A face stands for a plane by **one frame**, Swarf's (C20), and the C# export writes standard ones as `Plane.XY` and
`Axis.Z`, the rest through helpers written into the class only where used (`FaceFrame`, `FaceCentre`, `EdgeAxis`,
`FaceAxis`, `AxisThrough`; `Planes.ExportedCode`, C9). A plane reads `XY + 5 mm` where it is a standard one moved along
its normal, as a box's top face does, and an axis `Z` or `Z through (5, 0, 0) mm`.

- **The literals' keys are upper case, a stated exception.** Every other key Swarf stores is lower case and hyphenated
  (C11's choice keys); a plane's and an axis's are `XY`, `XZ`, `YZ`, `X`, `Y` and `Z`, as Kerf names them (`Plane.XY`,
  `Axis.Z`) and as D10 writes them. They are literals of their own kind, not choices, so C11's rule doesn't reach them;
  the file refuses any other spelling (`xy`, `-Z`), and the tools read either case and write upper case.
- **An axis can be a sketch's own** (F9b, 21 November 2026, *settled*; D10's as built): `{"sketch": "y"}`, the
  sketch's vertical, or `{"sketch": "x"}`, its horizontal, where an operation takes a sketch as well (a Revolve's
  Axis, whose default it is: C22). Not an `axis` literal with another key, since it is no axis until the sketch is
  known: a part of the sketch's own frame, spelled as its origin is (C20), lower case, worked out when the node runs
  into an `AxisValue` that keeps the inspector's words for messages (`AxisValue.Said`).
  *Settled* (the review of F9b, 21 November 2026): a sketch's value carries its own plane (`SketchValue.Frame`)
  wherever that is exact: kept by Regions, Offset, Round corners and a Boolean of sketches on one plane; carried by
  Place, Move and Rotate, mapped as its points are (`Planes.Carried`); passed on by a function's result, a loop's pass
  and a list's or a group's node. Only sketches on different planes combined have none (C22).
- **An axis taken from geometry points one stated way** (`Planes.Pointed`), never the way the model's history built it:
  of the two ways along the line, the one going up (+Z); for a level line (within 1e-9), the one towards +X; failing
  that, +Y. So a hole drilled down and one drilled up, a cylinder and its mirror image, and an edge whichever way its
  curve runs, give the same axis. A positive angle turns anticlockwise seen from the axis's tip, as about X, Y and Z;
  Rotate, Revolve and Pattern round a circle take a negative angle for the other way (Revolve's and the pattern's
  from −360° to 360°, not 0). No axis Swarf makes points along −X, −Y or −Z, and none is written so: an axis reads
  `Z`, `Z through (5, 0, 0) mm` or in words, and the inspector says which way a derived one points ("the axis of the
  cylinder face of bore, pointing up (+Z)"). The export's `Pointed` helper does the same.
- **What the tools print of a plane or an axis, they read back to the same argument:** `XY - (1 mm + 2 mm)`, `work + 3
  mm` (a node by its bare name, as they print it, or `@work`), `faces(@block: .GroupBy(Axis.X).Last())` (in the tools'
  text a plane's or an axis's selector is written as they read it; the graph's row says it in words), and `Z through
  (10 mm, 0 mm, 0 mm)`, an inline `axis.through`, which also reads as an axis's result shows it, `Z through (10, 0, 0)
  mm`.

**C11. One registry describes every operation.** *Settled* (owner, 15 November 2026, in roadmap step 3; it was
*proposed*). Each operation has:

- A stable **id** (`part.box`, `op.fillet`) and a **version**, so old files can be migrated.
- A display name, category, icon and documentation.
- Typed inputs (and which one takes "the row above" by default).
- Parameters, each with a unit, default and range. A parameter may be used only for some of a choice's options
  (`OnlyWhen`: an extrusion's target only when it joins, cuts or intersects); otherwise it isn't needed, shown,
  evaluated or exported (C22).
- Its evaluation.
- Its C# for export.

The toolbox, the inspector, saving and loading, C# export and help are all generated from the registry; none of them
lists operations of its own. A function defined in a sheet registers like any other operation.

*Changed* (owner's terms of 19 November 2026 for format 4; the plan, `docs/format-4.md`, D15 and D16, pull request F1):

- **A choice has a key and a name.** Each option of a choice (`ChoiceOption`) has a stable **key**, lower case and
  hyphenated (`new`, `join`, `to-depth`, `centre`, `m3`), and a **name** a maker reads ("New solid", "To a depth",
  "Centre", "M3"). The file and the code hold and compare keys; the inspector, the guide and the tools' replies show
  names; the assistant tools and the command line read either, in any case. So a label can be reworded without
  changing any file, and Text's "Center" is now shown "Centre". `OnlyWhen` names options by key. The registry refuses
  a key that isn't lower case and hyphenated, a key or name used twice, and a default or an `OnlyWhen` that isn't one
  of the keys, so a wrong key fails when Swarf starts, not in a maker's file. (A choice still can't be driven by
  another node: that half of D15 comes later, with F12, below.) The one stated exception is a plane's and an axis's literal (`XY`,
  `Z`): upper case, as Kerf names them, since they are values of their own kind, not choices (C10).
- **Every operation is at version 1** again, the selectors' version 2 included, and the code for older versions has
  gone. A version rises only from 1.0, when an operation's meaning changes, with a migration (C13).
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D14, pull request F2): the input a new node fills from the node before is the operation's **lead**
  (`Parameter.Lead`, at most one), where it was `TakesAbove`. Only the name has changed; D1 (F3a) changes what it does.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D1, pull request F3a): **the lead is filled with a reference by id**
  to the node before the new node (C7), where it was given "the row above"; it is then an input like any other. An if,
  a switch and the loops have a lead, From (C8). **A parameter may be optional with no default** (`Parameter.Optional`:
  From is the first): left out, the operation does without it, and nothing says it is missing. The base, the input
  whose shape a result carries on, is D1's too but isn't in the code yet: it comes with F3b, which is the first to use it.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D1, pull request F3b, 20 November 2026): **every
  operation says its lead and its base** (`Operation.Chain`), or that it has none (`Chain.None`): it is required of
  every operation, so a new one can't be written without deciding, and `ChainTests` holds D1's table against the
  registry. `Parameter.Lead` is set from it, and nothing else sets it. The base is the input whose shape the result
  carries on; a node has one only as it is set (`Operation.Base(arguments)`): a feature only while it joins, cuts or
  intersects (its target), a mirror or a pattern its shape unless it combines. It must take a shape (a solid, a
  sketch, a curve, a list, or what an if or a loop is given): a number or a selection is a value, never carried on,
  so a function whose first input is a number leads from it and has no base. As the operations stand:

  | Operation | Lead | Base |
  |---|---|---|
  | Move, Rotate, Split, Move sketch, Offset sketch, Round corners, Place | `shape` or `sketch` | the same |
  | Mirror, the patterns | `shape` | `shape`; `target` when it combines |
  | Fillet, Chamfer, Shell, Draft | `shape` | `shape` (the selector's solid, with F5) |
  | Join, Cut, Intersect | `tool` (it was `target`) | `target` |
  | Sketch union, Sketch cut, Sketch intersection | `tool` (it was `sketch`) | `sketch` |
  | Union all, Cut all | `target` | `target` (unchanged: they merge into Join and Cut with F10) |
  | Extrude, Extrude sketch, Revolve, Loft, Sweep, Thicken | the faces, sketch, sections or path | `target` when Result isn't a new solid; else none |
  | Hole | `sketch` (the points; `at` since F12) | `shape` (`target` since F12) |
  | If, Switch, the loops | `from` | `from` |
  | Push | `list` | `list` |
  | A call of a function | its first input | its first input, if a shape |
  | Edges, Faces, Is error, Count, Regions | their one input | none |
  | Primitives, Sketch, Text, Helix, Number, Yes or no, Vector, Group, List; the planes and axes (F9) | none | none |

  A parameter may say what its operation does to it (`Parameter.Verb`: "round", "cut from"), for the question a
  delete asks (C7).
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D1 and D4, pull request F5, 20 November 2026):
  **Fillet, Chamfer, Shell and Draft have no `shape`, and a base may be a selection.** Their one shape input is their
  selector (`edges`, `edges`, `openings`, `faces`), which is their lead and their base: the shape the result carries
  on is the one the selection is of, the selector's `of` (C14), so a fillet needs one input fewer and its edges and
  its solid can't part. This replaces two rows of the table above, and "a number or a selection is a value, never
  carried on" for the base: a base must take a shape, or a selection of one (`Chain.IsSelection`), and the registry
  refuses any other. `ChainTests` holds the rows.

  | Operation | Lead | Base |
  |---|---|---|
  | Fillet, Chamfer | `edges` (the selector) | `edges`: the selector's `of` |
  | Shell | `openings` | `openings`: the selector's `of` |
  | Draft | `faces` | `faces`: the selector's `of` |
  | Edges, Faces (the selector nodes) | `select` | none: a selection isn't a new version of its shape |

  - **`Parameter.NothingChosen`** is what such a node says while its selector has no rule (C14), after "No edges chosen
    yet:" ("nothing is rounded", "nothing is bevelled", "nothing is hollowed", "nothing is drafted"). The registry
    requires it of a base that is a selection, so an operation of that shape can't be added without it.
    `Parameter.Verb` moved to the selector's parameter with the base.
  - **The selector nodes** keep their ids (`select.edges`, `select.faces`) and have one parameter, `select` (shown as
    Selector), which holds a selector: a named selection, as a Number node is a named number. Their `shape`, `steps`
    and `fingerprint` parameters are gone. Their result is their selector's, given as it is.
  - **`Parameter.DefaultSteps`** is a rule as data (`SelectorSteps`), where it was Kerf's text; it stays until F7
    replaces the defaults with suggestions (D7).
  - A selection of a sketch's edges or faces given to one of the four is that node's error ("A fillet rounds a solid's
    edges, and these are a sketch's."): they reshape solids.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D12, pull request F10, 20 November 2026): **one
  operation per idea, and what it makes said once.** An operation whose result is of the kind one of its inputs is
  names that input, `Operation.OutputFollows`, and then its `Output` is `Any`, which the registry checks, so nothing
  can read a fixed kind that isn't so. `Operation.Makes` lists the kinds it can make, and `Operation.Gives(arguments,
  kindOf)` what a node with these arguments makes, `Any` where that can't be told, never a guess. Every place that
  worked an output out reads these: the chain's rules (`Chains.Gives`, rule 1's lead, rule 2's target, which is now
  of the tool's own kind, a sketch for a sketch), the solid behind an input (`Commands.SolidBehind`), a group's shape
  (`Flow.ShapeOf`), the inspector's sources, the C# export's typing (`Sketch moved1 = …`) and the guide's "Makes".
  The operations merged, each with its lead and base:

  | Operation | Takes | Lead | Base | Output follows | Went |
  |---|---|---|---|---|---|
  | Move, Rotate | `shape`: a solid or a sketch | `shape` | `shape` | `shape` | `sketch.move` |
  | Join, Cut, Intersect | `target`: a solid or a sketch; `tool`: one of the target's kind, or a list of them | `tool` | `target` | `target` | `sketch.union`, `sketch.cut`, `sketch.intersect`, `op.union-all`, `op.cut-all` |
  | Extrude | `profile`: a sketch, or faces; `extent`: `distance` (One way) or `symmetric` | `profile` | `target` while it combines | (a solid) | `op.extrude-sketch` |
  | Offset (`op.offset`) | `shape`: a sketch, so that solids can be added as another kind it takes | `shape` | `shape` | `shape` | `sketch.offset` |

  A file naming an operation that went is refused, naming the one that does its work (`BuiltIn.Merged`): "the
  operation "sketch.cut" is gone: Cut ("op.cut") does its work now." A Join, a Cut or an Intersect given a tool of
  the other kind is its error, saying which: "Cut takes two solids or two sketches: the target is a solid, and the
  tool is a sketch." The palette finds each by its old name too (`PaletteSynonyms`).

  *With F10's review* (owner's decisions, 20 November 2026): **an old name is refused naming its replacement,** by the
  assistants' tools as by the file reader. An old id or display name ("Union all (op.union-all) is gone: Join (op.join)
  does its work now; give target: the first solid; tool: a list of the rest", `BuiltIn.Gone`), and the tools' search
  finds the merged operations by their old names (`BuiltIn.OldNamesOf`). **A parameter that changes its meaning changes
  its name,** so no text written for the old meaning is read in the new; each parameter renamed in format 4's drafts is
  refused saying what it is now ("bottom is now diameter: the diameter at the bottom, twice the radius bottom once
  was.", `BuiltIn.RenamedParameter`). **Rule 2 with a list as the tool** leaves out every item's chain, and takes the
  items' kind: a new Cut after a list of moved pins cuts them from the plate, not the pin. **A list of tools is checked
  item by item**, an item that missed named, and an empty list said (an error for Intersect). **A new node may start
  from the shape it works on** (`Parameter.StartsThroughMiddle`, read in `Commands.NewNode` from the lead's result as
  shown): a Split's plane through the middle of its solid.

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D15 and D18, pull request F12, 20 November 2026): **a choice can be driven.** A parameter that takes a choice
takes a reference to a **Choice** node (`value.choice`: a named choice, as a Number node is a named number), whose value
says the option it holds and the options it offers (`{"choice": "M3", "of": ["M3", "M4"]}`, `ChoiceValue.Of`). The
file refuses a reference to anything but a Choice node, and a Choice node that offers an option the parameter hasn't; a
choice that can only be known as it runs (a function's input, a group's node) is checked where it arrives, and one not
among the parameter's options is that node's error (`swarf.wrong-argument`). The evaluator's "must be chosen, not taken
from another node" (`swarf.choice-not-literal`) is gone. **What a driven choice decides is used is decided from its
value**: the evaluator works the deciding choice out first (`Operation.Uses(parameter, arguments, chosen)`); where it
can't yet be told (the inspector, the file, the export, `Operation.Base`) a parameter it decides may be used, so it is
kept, shown and checked, and an extrusion whose Result is driven has its target as its base. `UsedWhen.Unless` says a
parameter is used for every option but these (a Hole's Fit, for any size but Custom). **A choice may read a table**
(`Parameter.Table`): a Hole's Size is a row of the document's screw table, by its key (`M3`, `#8-32`, as the row is
named, not lower case), or one of its own options (`custom`); the row goes to the operation with the key
(`ChoiceValue.Row`), so a changed row is a changed input. The Hole's lead is `at` and its base `target` (D1's table):
`sketch` and `shape` are refused, naming what they are now. *Changed* (owner, with the review of F12): **a selector step's keys are not
driven** (D5): a step's type, measure and loop stay plain choices, written in, while its numbers and references are
arguments; accepting a reference there later would be an addition that changes nothing stored. **One rule for what a
key may be**, a Choice node's options and a table's row keys alike (`TableKind.KeyRule`): no comma, no " of ", no
spaces round it, no control character, at most 40 characters; stored and compared exactly. A choice that reaches a
table through a function's input is followed to it (`Rows.Reached`), so a call's size copies its row in.

*Proposed* (phase 3's feature depth, 21 November 2026; `docs/format-4.md`, D13's as built): **an option most nodes never
change is tucked** (`Parameter.Tucked`, which must have a default: the registry checks), so the simple case stays simple.
A new node leaves it out, so it means its default and the file doesn't hold it; the inspector shows it under **More
options**, a closed expander, while it holds its default (`Parameter.IsDefault`: left out, or written in as it), and in
its place once it doesn't; and a node's text says it only when it isn't the default ("taper 5°"). The first is an
Extrude's Taper. **A selection only a solid's will do** (`Parameter.OfSolid`: the face an Extrude goes up to, a Chamfer's
first face) is written as a selector of the nearest solid above, never of a sketch, and the C# export gives the solid
with it, as it does a base's. **A selection another choice reveals** (those two) is left out of a new node, since nothing
chooses which solid it is of: once the choice uses it, the node says it needs it, and the inspector offers A selector.
A figure another choice reveals that a new node's own choice doesn't use (a Chamfer's Second length and Angle, while it
is Equal lengths) is left out of the new node too, so the file holds no number that does nothing; its default is given
when the choice comes to use it. The Hole writes its figures as it always has.

**C12. Evaluation.** *Settled* (owner, 15 November 2026, in roadmap step 3; it was *proposed*), with four rules from
spike A; the first two replace the Kerf caveats below, which spike A found obsolete:

- **Every row runs inside `Cancellation.Use(token)`,** so cancelling a stale or unwanted row stops Kerf's work within
  milliseconds, whether or not the operation takes a token.
- **A shared shape may be meshed from any thread;** no lock is needed.
- **On one thread (the VS Code build) a running operation can't be cancelled or overlapped,** and the UI waits for
  it. The evaluator still works there, one row at a time, through its pluggable scheduling (C6).
- **The cache is trimmed** (18 November 2026): a cached result is kept for 25 finished runs after the last run that
  used it, then forgotten, so undoing and redoing recent edits is served from the cache while a long session's memory
  doesn't only grow. A run is one evaluation of the graph or one preview of a function. Every row's latest result is
  still kept by the app (the model at any row); only the evaluator's cache of past inputs is trimmed, and a forgotten
  result is worked out again, the same.
- **On the desktop, Kerf's recommended runtime settings** (TieredPGO off, CallCountingDelayMs 0) **with the
  workstation garbage collector.** The server collector was faster in spike A, but Kerf's guide reports pauses of
  seconds on a machine other busy work shares, which a maker's desktop usually is.
- **The evaluator says what each selector gave, by where it is written** (the review of pull request F5, 20 November
  2026; C14): its selection, or the error it is, for every selector whose node's result is the graph's
  (`SelectorResult`), each pass of a loop in turn, so the last said is the last pass's, as a node's result is.
  *Changed* (owner, 3 December 2026, `fix/every-call-checked`): for every instance a run reaches, each pass and each
  call by its way (`SelectorPlace.Way`), with whether it is what the maker sees where it is written
  (`SelectorResult.Shown`); every call reached at any depth is told by its way (`CallInputs.Way`), and each instance shown
  (`OnShown`). `Evaluator.Preview` takes the way it previews, and its `reference` is gone. What
  a step takes from elsewhere (which group, from a number or a loop's pass) is an input given its value where the
  selector is worked out, and the selection is cached by its shape and its rule with those values in.
- **One edit doesn't always cancel the run before** (the same review; bounded with its third review, 20 November
  2026): a graph in which a selector's debt first appears (C14) is evaluated whole by a run of its own that no later
  edit cancels, one such run at a time, in the order the graphs were made (C15). Only a new debt queues one, so the
  queue is bounded by new debts, never by edits: a drag queues nothing. It shares the evaluator, and so its work,
  with the run that shows results. It is cancelled when no graph the state holds needs it, or another document is
  opened; and once the shown graph has settled it is waited for ten seconds at most (`AppStore.Patience`), then set
  aside, running on, so that nothing (a fill, a warning, `Idle`, an assistant's call) waits on it for ever.
- **A sketch's solve is cached like an operation** (*proposed*, 21 November 2026, fixing every node after a sketch
  being worked out again at every edit anywhere): it was run afresh at every run, giving a new Kerf sketch each time, so
  everything that took it missed the cache. Its key is everything the solve reads: the sketch's node whole (its
  geometry, constraints and dimensions as written, its model edges with where they were stored, its plane as written,
  what its selectors remember), the value each dimension takes from elsewhere, each model edge's projection with what
  it says, the names of the nodes its dimensions refer to, and the plane it is put on. The plane's warnings are added
  after the cache, as nothing in the solve reads them. A selector remembered anew in the sketch changes its node, so
  that one edit solves it once more.
- **A key holds everything the work reads, and warnings are read** (*proposed*, 21 November 2026, after the branch's
  review): every value in a key is compared by its equality (a shape by its Kerf object) and, besides, its warnings in
  order with where each was raised (`RaisedAt`), a sketch's plane (`Frame`, which a Revolve checks its axis against) and
  named values, and a list's items and a group's values each so, whatever the kind. An operation is given its inputs
  *without* their warnings (the evaluator says each input's after the cache), but for an input whose warnings it passes
  on as its own (`Parameter.PassesWarnings`: a Text's plane): so no operation can read a warning its key doesn't hold,
  and a selection remembered anew works nothing out again. A sketch's solve reads its model edges' warnings and carries
  them on with `RaisedAt`, so they are in its key: a loop's passes that see the same edge but whose selector says
  different things at each are solved each for itself (the review found pass 2 served pass 1's solve, and a changed
  selection never said). An evaluator that caches nothing at all (`Caches = false`, for tests) is what the soak and the
  tests compare against, node by node and each function's body for each call.
- **A warning is on the node that owns it** (*Settled* (owner, 3 December 2026); *proposed* 21 November 2026; the rule `Value.Warnings`
  always stated): a node using a value doesn't carry its warnings, and one that must be seen downstream is raised to
  travel (`RaisedAt`), which the evaluator gives on, after the cache, to every node given a value carrying it. Since
  inputs reach an operation without their warnings, a Number, a Yes or no or a Choice node no longer echoes the
  warnings of the value it takes, as it did by returning its input as it was: a sketch's dimension `extra` that is
  redundant says `sketching.redundant`, but a Number `n1` taking `sk.extra`, and a Number `n2` taking `n1`, now say
  nothing (before, all three did). A travelling warning still reaches them (`CacheReuseTests`). *Changed* (*Settled* (owner, 3 December 2026); *proposed*
  2 December 2026, `fix/a-changed-selection-travels`): a step's changed selection is raised to travel (C14, C24), and a
  selection carries what its shape carries, so what reaches a Fillet or a Chamfer through its edges isn't lost.
- **A fault in a solve is a fault** (*proposed*, the same day; C23): an exception in Swarf's own code in a sketch's
  solve isn't made an error value or cached; it reaches the store, every node says Swarf couldn't work it out, and it is
  raised through `Faulted`, where it is logged with its stack. The next run tries again. A snapshot a sketch owes is told
  once a run, not again for each loop pass the cache serves alike.
- **Off is a third outcome** (*proposed*, 22 November 2026, with suppress: C7, D2 of `docs/format-4.md`): beside a
  result and an error, a node may give `OffValue`, being suppressed or off with a suppressed node by the one rule
  (`HandingOn.Offs`, read from the graph before anything runs). It isn't run and isn't an error; it hands on its base's
  value, the very cached object, or nothing. An input given an off node takes what it hands on and checks it as it
  checks anything; a block gives its last node's result, an off node's being what it hands on, and one off with
  nothing passed over; a block every node of which is so, with no From, is off too, so a call of a function whose
  every step is off is off with it (the review, 22 November 2026). Nothing about it goes into a cache key: a node that is off computes nothing, and one that isn't
  is keyed by its inputs' values as ever, so suppressing a late step works nothing out and switching it back on is
  served from the cache where its inputs are unchanged (`SuppressTests`, `SuppressKeptFileTests`, and the soak's
  suppress steps against the uncached evaluator). What a run tells to be remembered is never paid through a step that
  is off (`HandingOn.Downstream`): a selector's owed `expect` and a sketch's owed snapshot wait until it is on.
- The evaluator counts what it works out (`Computations`) and what the cache serves (`CacheHits`); tests count, never
  time.
- **The store's work on the UI thread passes the store's fault boundary** (*settled*, 21 November 2026, by the session
  directing "Closing the gap", and reported to the owner; *proposed* 20 November 2026; C23): a fault
  in Swarf's code while results arrive or a fill is given is said, not left to end the app, and once the run that
  shows results has finished, `Idle` finishes even so, what was owed given up on as when patience runs out. The fault
  is raised before `Idle` finishes, so whatever waits on it (an assistant's call) finds the fault when it wakes.

The text as first proposed:

- Pure, and **cached by inputs:** the key is the operation, its version, and its argument values (by identity for
  shapes, by value for the rest). Kerf's immutability makes this sound.
- **Every row's result is kept** (vision: the model at any row).
- **Parallel and cancellable.** *Settled.* Rows on independent paths through the graph run at the same time, as
  tasks. Nothing runs on the UI thread. Every run takes a `CancellationToken`. A new edit cancels the rows it makes
  stale, and the user can cancel a long operation. Results show as they arrive.
- **Cancelling inside Kerf.** Kerf.Modeling's operations don't take a `CancellationToken` today; only its readers and
  writers do. Until they do, a cancelled row's operation runs on in the background and its result is thrown away (the
  UI moves on at once). Ask Kerf for cancellation in long operations (Booleans, fillets, offsets, meshing), probably
  through the kernel's progress mechanism. *Obsolete, found in spike A:* Kerf 0.6.0 has `Cancellation.Use(token)`,
  which cancels every Kerf operation on its flow of control, token or not; a running Boolean stopped within 2 ms of
  its token on the desktop and in multithreaded WebAssembly. On one thread nothing can cancel a running operation.
- Kerf's caveat applies: meshing the same shape from two threads at once must be serialised. *Check in spike A:*
  Kerf.Modeling 0.6.0's `ShapeMesh` says meshing now works in an overlay and is safe from any thread, which would
  remove this caveat. *Obsolete, found in spike A:* four tasks meshing one shape at once each got the serial mesh,
  bit for bit, on the desktop and in the browser.
- *Found in spike A:* independent rows gained 1.3–1.8× for two at once on the desktop (depending on the collector),
  1.5–1.9× in multithreaded WebAssembly, and nothing on one thread. Kerf's own parallel loops run serially in any
  browser. Warnings stay with their row when rows run at once.

**C13. The file.** *Settled* (owner, 15 November 2026, in roadmap step 3; it was *proposed*). `.swarf`, JSON, UTF-8,
readable and friendly to version control. It holds a format version, the rows with their ids, operation ids and
versions, literals with their units, and references by id. Results are never saved; they are recalculated. A loader for
each older format version is kept, with tests.

- *As built in step 7:* rows of an older operation version are upgraded as a file is read (`Migrations`), keeping their
  meaning exactly; one that can't be upgraded is an error in the file, saying which row. The first: selectors 1 → 2.
- *Changed* (owner, 17 November 2026, for 0.2.0): **no loader is kept for 0.1's formats.** Format version 3 is a graph
  of nodes (`"nodes"`); a version 1 or 2 file, made by Swarf 0.1, is refused with a message saying so. Only the owner
  and one tester had used 0.1, and a clean break was preferred to carrying the old names for good. `Migrations` went
  with them, as only 0.1's files held older operation versions. Operation versions stay (C11), for the next change.
- *Changed* (owner's terms of 19 November 2026; the plan, `docs/format-4.md`, D16, pull request F1): **format 4, read
  strictly.** The file is format 4 and, while format 4's changes are being made, also carries `"draft": n`, raised by
  each pull request that changes the file; a file of any other draft is refused, saying it was made by a development
  build. Formats 1 to 3 are refused with one plain message, and nothing converts them (old files need not load; no
  migration is written). An unknown field, operation, parameter, choice key, block or setting is an error naming it
  and where it is: nothing is skipped quietly, since a file read with a part left out would be a different model shown
  as the same one. A node writes `version` only when it isn't 1 (C11). A parameter node is `"parameter": {}`, an
  object, so a customiser's range or label can be added to it. `"settings"` at the top is the document's, written
  even while empty; it holds nothing yet, and an unknown setting is refused. Choices are stored by key (C11). One set
  of checks (`GraphCheck`) serves reading and saving alike: a graph whose file would be refused isn't saved, and the
  save says which node and why, so a fault in Swarf can't cost a maker a file. Left to the node's own error, since
  ordinary edits can still make them: a reference to a node, loop or input that isn't there (until D2), a number of
  the wrong dimension (until D8), and a literal of a kind a function's changed input no longer takes.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D1, pull request F3a): **draft 4 (F6 took 3). The file holds no `"above"`:** every
  argument is an object, an input that is another node's result is `{"node": "<id>"}`, and a file holding `"above"` is
  refused as anything unknown is, naming the place. An if's, a switch's and a loop's From is an argument like any
  other. A reference to a node the file doesn't hold is still read, and saved, and is its node's own error: deleting a
  node can still leave one in an input that has a default (C7), and a save is never refused for what the app can make.
  When D2's delete can leave none (F3b), reading and saving can refuse them. The kept files were written again: 60
  files, and no recorded result changed.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D2, pull request F3b, 20 November 2026): **draft
  5. A reference to what isn't there is refused.** Deleting a node now hands its users its base or leaves a **missing
  input** (C7), written `{"missing": {"was": "plate.length", "deleted": "plate"}}`, both fields required. So no edit
  leaves a reference to a node that isn't there, and `GraphCheck` refuses one, on reading and on saving: a node that
  isn't in the file, a loop's variable whose node isn't there or isn't a loop, a function's input used outside a
  function or that its function doesn't have. (Whether a node that exists can be seen from where it is used is still
  the node's own error: a move can leave one it couldn't keep.) **A file that begins with a UTF-8 byte-order mark is
  read** (the reader steps over it, for every way a file is opened), **and Swarf never writes one.** The kept files
  were written again: 71 at draft 5, six with a Boolean's new defaults, no recorded result changed, and one new
  (`problems/input-missing`).
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D10, pull request F9, 20 November 2026): **draft
  6. A plane and an axis are written as values** (`{"plane": "XY"}`, `{"axis": "Z"}`, or a call), where a plane was a
  choice and an offset and an axis a choice; `sketch.on-face` is gone into `sketch.place`. A choice given where a plane
  or an axis goes is refused, as anything of the wrong kind is. The kept files were written again: 76 results, 70
  unchanged; one changed, the sketched link's placed boss, as intended (C20); `sketch.on-face`'s went, and the five new
  operations' came.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D2, pull request F4, 20 November 2026): **draft
  7. A reference its node can't see is refused,** closing the parenthesis above: no move, splice or paste leaves one
  (C7), so `GraphCheck`, on reading, on saving and on every edit, refuses a reference to a node that isn't above its
  user in its block, above a block it is in or one of those blocks' owners (a path's root likewise), and a loop's
  variable used outside that loop, naming the place: `node "moved", argument "shape": it refers to "plate", which it
  can't see: …`. **A missing input may say what became of its source** (`"gone"`), written only when it isn't "was
  deleted": a paste writes "can't be seen where this was pasted", and the node's error says that, not that something
  was deleted. The kept files were written again at draft 7 (F9 had taken 6); only the draft changed.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D4 to D7, pull request F5, 20 November 2026):
  **draft 8. A selector is written as a selector,** an argument of its own kind with four fields, all required (C14):

  ```json
  "edges": { "select": "edges", "of": { "node": "mcqe73p2a6" },
             "steps": [ { "step": "parallel", "to": { "axis": "Z" } } ],
             "expect": { "count": 4, "types": ["line"],
                         "box": { "centre": [0, 0, 0], "size": [80, 50, 8] } } }
  ```

  It was an inline call of `select.edges` whose steps and fingerprint were text; such a call is now refused, saying a
  selector is written as a selector. A Fillet, a Chamfer, a Shell and a Draft have no `"shape"` (C11), and an Edges or
  a Faces node has the one argument `"select"`, which must be a selector. `"steps"` is a list of step objects, or
  `"unset"` where no rule is chosen yet; `"expect"` is an object, or `"unset"` where nothing is remembered: neither is
  ever left out, and a selector with no `"expect"`, no `"steps"` or no `"of"` is refused, as is an unknown step, a
  field a step doesn't have, a `numbered` step that isn't alone, a step's axis that isn't a standard axis written in,
  an `"of"` that isn't a reference (or a missing input), a selector where edges or faces can't go, and one with no
  rule that remembers something. `GraphCheck` holds these for reading, saving and every edit alike, so the app and the
  tools can make nothing the reader refuses. The kept files were written again at draft 8: 78 results, the 76 there
  were unchanged byte for byte, and two new, `problems/selector-with-no-rule` and `problems/selector-shape-deleted`.
  The writer fills what each selector selected before it saves, as the store does, so only `selector-by-radius` (whose
  rule can't be applied) and the no-rule file hold `"expect": "unset"`.
  **Which group a group step takes is written as an argument** (the review of F5, still draft 8, which no released
  build wrote): `"take": {"number": -1}`, or a reference, an expression or a loop's pass (`{"loop": "…"}`), where the
  first build wrote a bare number, which is now refused saying how it is written. So that a step's field can be
  driven without the format changing again (D5). Eleven kept files changed, in that one way and no other, and two
  were added, in `selectors/`, for a place taken from a Number node and from a loop's pass: 80 results, the 78
  there were unchanged byte for byte. `"expect": "unset"` in a file is filled when the file is opened, which is not
  a change to the document (C14): the file is written with it filled at the next save.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D12 and D13, pull request F10, 20 November 2026):
  **draft 9. The merged operations and the primitives' new inputs.** `op.extrude-sketch`, `sketch.move`,
  `sketch.union`, `sketch.cut`, `sketch.intersect`, `op.union-all`, `op.cut-all` and `sketch.offset` are refused,
  naming the operation that does their work (C11). Extrude's `faces` and `sketch` are its `profile`, and `both` is gone
  for `extent` (`distance` or `symmetric`); Move's, Rotate's and Offset's input is `shape`; Join's, Cut's and
  Intersect's are `target` and `tool`, of either kind. A primitive may hold `origin` (`base` or `centre`), and the round
  ones' `radius` is `diameter` (a Torus's `major` and `minor` are `ring` and `tube`): a file holding `radius` there is
  refused as holding a parameter the operation hasn't. The kept files were written again at draft 9: 94 results
  where there were 80. The eight files of the operations that went are gone and `operations/op.offset` is new;
  `forms/` is new, seventeen files, each merged operation in each of its forms and each primitive centred; and
  `problems/` gains an empty intersection of solids, of sketches and of an extrusion, and a tool of the other kind.
  Of the rest, every volume, area and count of solids, faces and edges is as it was, but for `operations/op.extrude`
  (a new Extrude now extrudes a sketch), `operations/op.draft` and `operations/op.split` (their default plane, XY, is
  now the bottom of the box they work on, which stands on it); every other change is a solid moved up by the
  amount D13's Origin moves it, half its height, and the bracket, the hole plate and the spacer by half their
  plate's thickness, where the example was rebuilt to keep its shape.

  *With F10's review* (the same draft, 9; owner, 20 November 2026), the kept files were written again: 96 files where
  there were 94, `problems/split-nothing` and `problems/split-into-one-piece` new (a split at XY of a box on the bed,
  each with `swarf.split-nothing`). Of the rest only these changed, each for a reason: `operations/op.split`, whose new
  node's plane is now `XY + 5 mm`, so it keeps the top half (500 mm³, where it kept the whole box, 1,000, in silence);
  `operations/op.revolve`, a circle on XY revolved about Z, now the error `swarf.no-volume` where it was a solid of
  volume 0; `operations/op.mirror`, the same box, now warning `swarf.mirror-same`; `operations/part.cone` and
  `operations/part.torus`, whose parameters are written by their new names (`diameter` and `tip`; `diameter` 48 and
  `tube`), with the same solids; and `bracket`, whose boss stands 18 mm tall on the bed where it was 14 mm lifted 4 by
  a Move, so it has one node fewer and every other node's volume, area and counts as they were. Every other result is
  identical. Thicken's `each-side` is in no kept file: a new Thicken goes Out.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D11, pull request F11, 20 November 2026): **draft
  11** (F11 first took 10 on its branch; F7, merged first, took 10 in `main`). **What a Sketch takes.** A Sketch (`sketch.drawn`) and a Text (`sketch.text`) may hold `plane`, a plane argument as
  any other (XY when it isn't written); a sketch's geometry, constraints and dimensions may name its origin,
  `{"sketch": "origin"}` (C20; the review of F11 gave it this form of its own, where the draft first wrote a reference
  to the sketch from inside it, now refused, saying so); a primitive's `origin` is `align`, and `origin` there is
  refused, naming it. The kept files were written again
  at F11's draft: 100 results where there were 96, `forms/sketch-on-a-face`, `forms/sketch-with-its-origin-moved`,
  `forms/sketch-empty` and `forms/text-on-a-face` new. Every file changed in its draft, a primitive's `align` and a new
  Sketch's and Text's written `plane`; of the 96 results, 94 are the same to the byte, and two changed as F11 means:
  `operations/sketch.drawn`, a new Sketch, is now empty (it was the 40 × 20 rectangle); and `sketched-link`, whose boss
  is drawn on the link's top face where a Place put it, has one node fewer: the boss is the placed sketch it was (its
  bounds 8 mm up) and the part is exactly what it was (10,414.05 mm³, the same faces, edges and bounds). The graphs a
  new node of an operation that works on a sketch is added after still hold that rectangle, given by hand, so they are
  unchanged. *The review of F11* wrote them again in the same draft: eight files changed (the origin's own form in
  `forms/cut-two-sketches`, `forms/intersect-two-sketches`, `forms/join-two-sketches`,
  `forms/sketch-with-its-origin-moved`, `problems/tool-of-the-other-kind` and `sketched-link`; and the Rectangle,
  Slot and Rounded rectangle starters' `centre` point back, held coincident with the origin, in `forms/sketch-on-a-face`
  and `sketched-link`), and one result: `forms/sketch-on-a-face`, a Rectangle starter on a face, whose bounds' least y
  is -5.999999999999999 where it was -6, the solver landing a corner a unit in the last place away. Against `main`'s,
  still 94 results the same to the byte, `operations/sketch.drawn` and `sketched-link` changed as above, and four new.
  The starters' recorded solves (`SketchSolves.recorded.txt`) differ from `main`'s only in how each is held, their
  geometry the same to the bit, but for the polygons, whose corners move a few units in the last place (the triangle's
  area 519.6152422706632 where it was 519.6152422706633). *Merged with F7 at draft 11,* they were written again: against
  `main`'s then (111 results where `main` had 107), 105 the same to the byte, `operations/sketch.drawn` and
  `sketched-link` changed as above, and the four new; every file's draft is 11. *F12, merged with F11 at draft 12,*
  wrote them again: 127 results where `main` had 111, every one of `main`'s the same to the byte and the 16 new
  F12's own (`holes/`, `operations/value.choice` and four under `problems/`); every file's draft is 12 and holds its
  `settings`.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D11, pull request F11b, 21 November 2026;
  *proposed*, for the directing session to settle, and *settled* the same day, by the session directing "Closing the
  gap", and reported to the owner; the name and the ends' rule *decided* by it): **draft 13. A sketch may hold model
  edges.** A node of a sketch's block may be `geometry.model-edge`, whose `of` is required and is a selector of edges as
  any is (its `select`, `of`, `steps` and `expect`; "no edge chosen yet" is `"steps": "unset"`, the one spelling),
  selecting exactly one edge of a shape before the sketch; and, optional, where the edge was when the sketch was last
  drawn, as drawn geometry stores where it was drawn (a line's `start` and `end`; a circle's `center` and `radius`; an
  arc's `center`, `start` and `end`), written only with the drawing's positions, of one moment with them (C20's
  snapshot):

  ```json
  { "id": "ubn5tz58zg", "name": "left", "operation": "geometry.model-edge",
    "arguments": { "of": { "select": "edges", "of": { "node": "haiv5qcgst" },
                           "steps": [ { "step": "parallel", "to": { "axis": "Y" } }, … ],
                           "expect": { "count": 1, "types": ["line"], "shape": {…}, "elements": [ {…} ] } },
                   "start": [-30, -15, 0], "end": [-30, 15, 0] } }
  ```

  A line's `start` is the end that keeps it running within a quarter turn of the way it ran from its stored `start` to
  its stored `end` (*decided*, 21 November 2026, replacing "the end nearer where its stored `start` was"), and with
  nothing stored its end with the smaller x in the sketch's own coordinates (the smaller y where it is upright), never
  the way the model's edge runs: the names a file holds for good. It is an addition: nothing stored before changes
  its form. `GraphCheck` refuses, on reading, saving and every edit, a model edge with no `of` or an `of` that isn't a
  selector, saying what is wanted; and, in a sketch's block, any selector at any depth (a model edge's, or the faces an
  `of` step takes) whose shape is the sketch it is in or a node of it. A model edge has no `construction`. The kept files
  were written again: every file's draft is 13 and nothing else in them changed; every result `integration/offline` had
  is the same to the byte; eleven are new: `forms/sketch-with-model-edges`,
  `forms/sketch-with-a-circle-held-to-a-model-edge`, and under `problems/` `model-edge-end-on`, `model-edge-ellipse`,
  `model-edge-edge-on`, `model-edge-to-four-edges`, `model-edge-gone`, `model-edge-gone-held-to-nothing`,
  `model-edge-shape-deleted`, `model-edge-changed` (its sketch extruded, the warning carried to the Extrude) and
  `model-edge-side-lost`. *After the second review* (the snapshot, and one start and one check, C20): written again, no
  file's form changed, and of the results only `model-edge-side-lost`'s, whose warning's code is now
  `swarf.sketch-side-changed`. *After the third review* (following step by step, C20): no file and no recorded result
  changed; the recorded solve of `model-edge-side-lost` says its warning in the new words (the edge went past the hole
  as the sketch followed it). ***Decided* after the soak** (the directing session, 21 November 2026; C20, D11): **a
  model edge's stored place is owed and filled, as a selector's `expect` is**: a sketch with model edges and no place
  stored owes its snapshot, and the graph it is owed by fills every place and every position together at the first
  evaluation in which it solves; until then it warns (`swarf.model-edges-not-remembered`). The form doesn't change, nor
  the draft: a place was already optional, and a file without one still opens. Written again, three kept files now carry
  places, and nothing else in them changed: `forms/sketch-with-model-edges`, `forms/sketch-with-a-circle-held-to-a-model-edge`
  and `problems/model-edge-changed`, each its model edges' places and its geometry where the solve put it; their
  results are the same to a part in a million, one not to the byte (`sketch-with-model-edges`'s hole's bounds lost a
  last-digit rounding error). Following predicting only what it judges (C20) moved `model-edge-side-lost`'s recorded
  bounds by the same last digit, its file unchanged.
- *Also F1:* **the kept files.** `tests/files/<format>/` holds each example and a graph for every operation as a new
  node makes it, with every top-level node's recorded result; `tests/files/0.2` became `tests/files/4`. A test opens
  every one and requires the same model: kinds and counts of solids, faces and edges exactly; volumes, areas and
  bounds to a part in a million (bounds to 1e-6 mm at least); errors by code, and the same number of warnings (by
  their codes once warnings have them, D17). Until format 4 is released, `SWARF_REWRITE_CORPUS=1` on that test writes
  the current format's files again from the build; they are never merged by hand (`tests/files/README.md`). The
  promise from 1.0, that every later Swarf opens them all, is written here when format 4 is released.

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D15 and D18, pull request F12, 20 November 2026): **the document's settings and tables.** `settings` is
required, and holds the length unit and **`export`**: a `tolerance` (a length, 0.02 mm from the start; 0.01 mm for a document made from 22 November 2026, C27) and an `angle`
(15°), each a number with its unit, written out from the moment a document is made, so a later Swarf with other
defaults exports the same mesh. **`tables`**, written only when the document has rows, holds the rows it uses by kind
(`screws`), each row by its key with every column of its kind as a number with its unit (`clearance`, `tap`,
`counterbore`, `counterbore-depth`, `countersink`, `countersink-angle`) and its `source`. Swarf's own rows are a data file,
`src/Kerf.Swarf.Core/Tables/tables.json`, read as a document's tables are; a document reads only its own. A row is
copied in by the edit that first names it (`Rows.CopiedIn`, in `Commands.Edit`: a Hole given a size, a Choice node
offering one, a call whose input reaches a Hole's size), never by opening a file, and a row the document has is never
replaced but by an edit to it. A size with no row is the Hole's error, `swarf.no-row`, naming it, with the button that
adds it under it. The reader refuses an unknown table, an unknown or missing column, a figure of the wrong kind or no
more than nothing, a key that breaks the one rule for keys (`TableKind.KeyRule`: no comma, no " of ", no spaces round
it, below), and a choice's `of` anywhere but a Choice node's value. Draft 12 (#184, F11, takes 11 and merges first).

*Changed* (owner, with the review of F12, 20 November 2026; `docs/format-4.md`, D15 and D18): **what a document's rows
are.** A row's **source is true of it**: an edit to a figure makes it say "edited; was …" and from what, in the same
step. **What is copied carries the rows its nodes name**: a paste brings the copied document's rows where this one
hasn't them, and where it has the size with other figures its own stands and the paste says so. **An unedited row**
(Swarf's own, figure for figure and source) that an edit leaves named by nothing goes with that edit; an edited one, or
the maker's own, stays until removed from the document's table. **One rule for keys**, a row's and a Choice node's
option alike; keys are stored and compared exactly, and only typing matches them without regard to case. A new Hole's
first size suits the document's unit (M3; #8-32 in inches or feet).

*Changed* (`docs/format-4.md`, D10's as built, pull request F9b, 21 November 2026; *settled*, decided by the session
directing the work): **draft 14. An axis can be a sketch's own.** Where an operation takes a sketch and an axis (a
Revolve's Axis, the one there is), the axis may be `{"sketch": "y"}`, **the sketch's vertical**, or `{"sketch": "x"}`,
**its horizontal**: the Y or X of the plane of the sketch the node takes, through its origin, worked out when it runs,
so it follows the sketch onto another plane. It is the same object as the sketch's origin, `{"sketch": "origin"}`
(C20), its parts lower case and named as the sketch's own X and Y are; no reference to a node. The reader reads the
three parts and refuses any other, naming them; the check refuses the axes anywhere but such an axis (another
operation's, a call's, a selector step's, a function input's default, anything in a sketch), saying there is no
sketch there to take it from. **A Revolve with no Axis turns about its sketch's vertical**, where it turned about Z,
so this changes what a file means: a file of an earlier draft isn't opened. The kept files were written again: every
one's draft is 14, and one file changed in what it holds, `operations/op.revolve`, a new Revolve after the 40 × 20
rectangle drawn on XY from the origin, whose file holds `{"sketch": "y"}` where it held `{"axis": "Y"}` (the axis the
add rule gave it, since fix/operations-after-the-soak; before that `{"axis": "Z"}`, the error `swarf.no-volume`); its
result is the same ring about Y, 100,530.96 mm³, to the byte, as is every other result. No example, tutorial or guide
model has a Revolve. *Settled with it* (the review of F9b, 21 November 2026): what `{"sketch": "y"}` means rests on
the sketch's plane as the graph carries it (C10, C22), so the review's corrections (Place's plane, and the plane
carried through Move, Rotate, Regions and Booleans of sketches on one plane) change what such a file gives, still at
draft 14, F9b's draft (the file is now at draft 15, with F14). No kept file's result changed with them.

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D5's made-by step, pull request F14, 21 November 2026;
*proposed*, for the directing session to settle, and *settled* the same day, by the session directing "Closing the gap",
and reported to the owner, as the file's form; what the step means and its limit to the selector's own shape stay
*proposed* in C14): **draft 15**, after F9b's 14 (merged first). A selector's step may be
`{"step": "made-by", "node": {"node": "…"}}`: the node is the selector's own shape in whatever form a shape takes, a
reference by id, a path into a group or a list, a function's input, or a missing input once it was deleted
(`{"missing": …}`), accepted and refused exactly where a selector's shape is (`GraphCheck`; *decided* with the re-check,
21 November 2026); never a value. It is an addition: nothing stored before changes its form. The kept files were written
again: every file's draft is 15 and nothing else in them changed, every recorded result the same to the byte; five are
new, `selectors/made-by` (a drilled plate's two rims rounded by what the cut made, narrowed to circles) and under
`problems/` `made-by-a-step-before`, `made-by-a-move`, `made-by-a-shell` and `made-by-nothing`, one for each way the
step says it can't answer.

*Changed* (21 November 2026, after the branch's review; *proposed*): **two limits on nesting, and one count of it.**
Blocks (groups, lists, loops, ifs, switches, sketches) nest at most as deep as the evaluator works them out
(`Evaluator.MaxBlocks`, 32; a function's body one fewer, as its call is one), and a file's JSON at most 256 levels
(`GraphFile.MaxDepth`), which long expressions meet. Both are counted by the walk that writes the file, run with
nothing written (`GraphFile.Depths`; raw parts, a selector's remembered elements, by the depth each is made with; a
node counted once is known by what it is, so an edit counts only what it made): the check every edit passes
(`GraphFile.Fault`, by the app's store and the assistants' tools alike, so a paste, a move into a group or a tool's add
too) uses that count with `GraphCheck`, and a test holds the count to the written JSON's for every kept file and a
hundred made ones. What the store fills in (selectors' memory, sketches' snapshots) is kept within the limits too: a
fill that would go over isn't made, and the selector stays owed. A save writes the file and reads it back by the reader
that opens files, writing nothing if they ever disagree, which would be a fault in Swarf. An edit over a limit is
refused in a sentence naming the outermost node and where inside it, and what to do; a file over the blocks' limit
opens, says so once, and the node where it is too deep says so once; one over the JSON limit is refused on opening,
saying so. The reader's limit had been JSON's default, 64, which the check (then `GraphCheck` alone) never saw: groups
fifteen deep saved and wouldn't open. Not a change of form (`docs/format-4.md`, D16).

## Selectors

**C14. Selectors, not indices.** *Settled.* An operation that works on part of a shape stores a selector in
Kerf.Modeling's selector language, so it exports to C# directly. A selector can be its own row (named, reused) or
written inline in an argument.

- **Suggestions from a pick:** *Settled.* Candidates are generated and checked against the current geometry. Only
  those that select exactly the picked set are offered, simplest first.
- **A wizard:** *Settled.* It builds a selector step by step, with a live count and highlight.
- **The fingerprint:** *Settled* (owner, 15 November 2026, in roadmap step 3; it was *proposed*). A selector also stores
  what it selected when it was made: count, type, and the geometry's rough position and size. After an upstream change,
  a large difference is a warning on the row (loud, not wrong); the user accepts it or fixes the selector.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D14, pull request F2): where a maker reads it,
  the fingerprint is **what it selected when made** (the parameter shows as Selected when made). The file and the code
  keep `fingerprint` until it becomes `expect` (D6, F5).
- **Indices as a last resort:** *Settled* (owner, 15 November 2026). Selectors are strongly preferred, but where no
  selector selects exactly what was picked, the row may store edge or face numbers, with a warning on the row that
  they can mean other geometry after an upstream change.
- *As built in step 7:* a selector (version 2 of `select.edges` and `select.faces`, as a row or inline) stores its
  steps as Kerf's own text after `Edges()` or `Faces()`, such as `.ParallelTo(Axis.Z).GroupBy(Axis.Z).Last()`: Kerf's
  `Selector.Step`s, applied by Kerf, exported as written. Picking by number is the step `.Numbered(3, 7)`, alone, which
  always warns and exports as LINQ. The fingerprint is `n=4;t=Line;c=0,0,5;s=30,20,0`; a different count or geometry
  type, or a move or resize larger than the selection itself, warns; editing the steps re-remembers it, and "Remember
  this selection" accepts a change. Warnings are part of a value (`Value.Warnings`), shown on the row, and an inline
  selector's warnings show on the row it is written in. Suggestions come from a search over Kerf's steps until Kerf's
  `Selector.For` covers several picks (docs/kerf-requests.md, 6 and 7).

- *Since Kerf 0.7.0:* suggestions from picks are Kerf's own `Selector.For` for a set of picks, ranked by Kerf's cost
  (end groups and filters before groups further in, distance from the origin last). Swarf's interim search is gone;
  "select similar" stays Swarf's.

- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D4, D5's form, D6's "never absent" and D7's "no
  rule", pull request F5, 20 November 2026): **a selector is an argument that knows its shape.** This replaces "As
  built in step 7" above but for the warnings, the numbered step and the thresholds, which stand.
  - **Two words, two things.** A **selector** is what the maker writes and the file stores (`Selector`, an argument
    of its own kind, C7): what it selects (edges or faces), the shape it selects **of** (`Of`: a reference to a node,
    to what a block works on, a path or a function's input; never a value written in), its steps, and what it
    selected when made. A **selection** is what it gives when worked out (`SelectionValue`: `EdgesValue`,
    `FacesValue`): the edges or faces, and the shape they are of. There is one constructor and one form, in the app,
    the tools and the file, so a selector can't be made in an older one: the inline call of `select.edges` is refused
    (C13), and the inspector's "A selector" source, which once built a call the evaluator rejected, goes through
    `Selectors.Make` like everything else.
  - **A selection knows its shape,** so an operation that works on one takes no shape besides. Fillet, Chamfer, Shell
    and Draft have lost theirs (C11); Extrude, Thicken, Place and the planes and axes taken from a face or an edge
    mean what they did. A group given as the shape stands for its shape, as anywhere.
  - **The Edges and Faces nodes** hold one selector, in `select`: a named selection, used by reference.
  - **Steps are Swarf's own, stored as data** (`SelectorSteps`, D5), four kinds, as the file writes them:

    | Step | In the file | In the tools' text and the C# |
    |---|---|---|
    | type (`TypeStep`) | `{"step": "type", "is": "line"}` | `.Where(GeomType.Line)` |
    | parallel (`ParallelStep`) | `{"step": "parallel", "to": {"axis": "Z"}}` | `.ParallelTo(Axis.Z)` |
    | group (`GroupStep`) | `{"step": "group", "along": {"axis": "Z"}, "take": {"number": -1}}` or `{"step": "group", "by": "length", "take": {"number": 0}}` | `.GroupBy(Axis.Z).Last()`, `.GroupBy(ShapeKey.Length).First()`, `[2]`, `[^2]`, `[pass(@holes)]` |
    | numbered | `{"step": "numbered", "numbers": [3, 7]}`, alone | `.Numbered(3, 7)` in the tools' text; `.Where((_, i) => i is 3 or 7).ToShapeList()` in the C# |

    No steps selects them all. **What a step is given that a maker might drive is an argument**, written as arguments
    are anywhere (D5): an axis (`to`, `along`) and which group is taken (`take`). `take` is a plain whole number that
    counts groups from 0, or from the end when negative (−1 the last); being an argument it may be a Number node, an
    expression or a loop's pass, so a loop can take the first group, then the second, and it is checked as any
    argument is (`GraphCheck`: what it refers to must be there and in sight, a pass must be its own loop's, a number
    written in must be plain and whole). One that isn't a plain whole number when the selector is worked out is the
    selector's error, saying what it was given; one past the last group selects nothing, which is the error it always
    was. An axis must for now be a standard axis written in (`{"axis": "Z"}`, C10): `GraphCheck`, the editor and the
    tools refuse any other, saying so, and taking it from an axis node is F7's. **What is one of a fixed few is a
    key**, lower case, as a choice is (C11; `SelectorKeys`): a geometry type (`line`, `circle`, `plane`, `cylinder`,
    …) and a measure (`length`, `radius`, `area`, …). A numbered step's numbers are plain data: places in the solid's
    own list, the last resort that always warns. The first three kinds are still applied by Kerf's own `Selector`,
    once every argument has its value, and exported as Kerf's text (C9); suggestions from picks are still Kerf's
    `Selector.For`, turned into Swarf's steps.
  - **Everything that walks a graph sees a selector whole** (`Nested`; `Selector.Arguments`, `Selector.Following`):
    its `of` and every argument its steps hold. So a reference in a step is found by the check that a node uses only
    nodes before it, by rename, delete (asked, and left as a missing input that says what it was), duplicate and
    paste (mapped to the copies, or left missing where it can't be seen), moves, "what uses this" and the export,
    exactly as one written straight into an input is. One traversal differs, by rule: a step taking another's place
    (C7, D2.3) changes `of` and every plain reference, and leaves alone a node a step names for what it *made*
    (`SelectorStep.Maker`; F14's made-by step is the first that will).
  - **The text keeps Kerf's spelling** (D20) and is only the tools' and the export's: the graph and the file never hold
    it, and the regular expression that read it out of a text parameter is gone. `SelectorSteps.Parse` reads it by
    hand, a step at a time, where an assistant or the inspector's steps box gives it, and `Write` writes it; what
    the tools print of a selector they read back to the same selector (C21). Both read by one rule
    (`Selectors.Read`): `unset`, in any case, is no rule; nothing is every edge or face.
  - **`expect` is required** (D6: "never absent"; inside a loop or a function's body it is `"unset"`, what each pass and
    call selected being in `"cases"`, rule 6 below). A selector always holds what it selected when made (`Expectation`,
    which was `Fingerprint`), or says that it holds none:

    ```json
    "expect": { "count": 1, "types": ["plane"],
                "box": { "centre": [0, 0, 5], "size": [30, 20, 0] },
                "frame": { "x": [1, 0, 0], "normal": [0, 0, 1] } }
    ```

    `count`; `types`, the geometry types' keys, each once, in order; `box`, the box round the whole selection, by its
    `centre` and `size` in millimetres; and, for a selection of one flat face, `frame`, its frame's `x` and `normal`
    (C20: the two directions F9 kept as `fx` and `fn`; the plan's example has only an x). It is an object with each
    part under its own name so that F7 can add what it remembers of each element (`elements`)
    beside these, and the frame anything more, without changing what is here. The content and the thresholds are
    still those of the fingerprint: a different count or type, a centre or a size moved by more than the selection's
    own size (and a millimetre), or a frame turned by more than 30°, warns (`swarf.selection-changed`).
  - **Remembering** (D6, as restated with the review of F5, 20 November 2026; the first build wrote `"unset"` and
    had the store change the graph "at the first good result", which let a changed selection be remembered as the
    right one). A selector with a rule and nothing remembered is **owed** what it selects (`Selector.IsOwed`), and:
    1. **A fill belongs to the graph it was owed by.** It is paid by the graph in which its debt first appeared (a
       selector, at a place, that no earlier shown graph held owed), from that graph's own evaluation, whatever is
       dispatched before its results arrive (`AppStore`: only such a graph is queued, and evaluated whole, in turn,
       by an evaluation no edit cancels; `Selectors.Payments`). A debt its own graph couldn't pay **floats**: it is
       paid by the first shown evaluation to finish with a good selection for it (the third review of F5, 20
       November 2026), since there was no right answer for an edit to overtake, and the graphs a maker drags through
       aren't ones they settled on. So the queue is bounded by new debts, not by edits. It is dropped when another
       document is opened; an evaluation whose debts no graph the state holds any longer is cancelled; and once the
       shown graph has settled, the head of the queue is waited for ten seconds at most (`AppStore.Patience`), then
       set aside to run on: what it pays is paid when it answers, and meanwhile nothing waits for it, and each
       selector still owed says that nothing is remembered, with *Remember this selection* beside it (D6). One that
       fails with an exception floats nothing: its debts stay owed, say so with the failure beside them
       (`swarf.evaluator-failed`), and wait for the maker or an assistant to remember them. The
       assistants' tools settle the graph as it stands before each edit. Nothing is worked out by the command that
       makes a selector: it is made owed, unless a pick says what it selects (`Commands.AddForSelection`,
       `UseSelection`, `SetSteps` with what the picks panel found), since a pick is made on the solid in the view.
    2. **Filling is not an edit.** No undo step; the document is no more changed than it was (`AppState.Dirty`: the
       saved graph is replaced with the filled one wherever the shown one is), so a file only opened shows no mark,
       keeps no recovery copy and asks nothing on closing; the count of edits is untouched (`AppState.Edits`, which
       a drag about to be dropped and a save whose dialogue was open ask, never whether the graph is the same
       object); and what the last edit said is left exactly as it was (`Commands.Applies` knows a filled input for
       the same input). It is saved with the next save.
    3. **Undo and redo never undo a fill.** It is applied to every graph the state holds: shown, saved, and each
       undo and redo step (`Selectors.Filled`). What a selector is owed has an identity in memory (`Selector.Owed`,
       never in the file and no part of the selector's equality), kept by what keeps the selector (its references
       followed, a copy) and made anew by what makes another of it (another shape, other steps); the store keeps
       what each was paid at each place it is written, so a copy and its original in the graph that pays are each
       paid their own selection. A place first seen while its debt is still waiting, or already paid, at an earlier
       place, and holding the same selector there (the same `of`, resolving to the same node, and the same steps:
       a copy or a paste made before the answer, a node pasted from before the fill), waits for that answer and is
       given its payment, and warns if it selects otherwise; a copy whose `of` was followed to another shape is
       another selection, owed by its own graph.
    4. **No warning while the answer is on its way.** While the shown graph waits to be paid, a node whose result
       would warn `swarf.selection-not-remembered` is shown as being worked out, like any stale result. The warning
       ("What these edges were when the selector was made isn't recorded, so it can't warn if they change.") is
       shown only once the graph has settled with the selector still owed (or once the store has stopped waiting for
       an answer slow to come, rule 1).
    5. **Remembering anew is a deliberate act**, and the only thing that replaces what a selector remembers:
       **Remember this selection** in the inspector (`Commands.Remember`, an edit like any other), and the tool
       `remember` (C21), which remembers all a node's selectors at once, from one state, as one undo step, and says what
       that did at each (the third review of F5: one after another, the second read the first's stale results,
       remembered nothing, and was said to have). A selector given again with the `of` and steps it has is the selector
       it was, and keeps what it remembers (`Selectors.Keeping`, in `Commands.SetArgument`); with another `of` or other
       steps it is another selector, owed anew.
    6. **Every pass and every call remembers its own case** (*settled*, owner, 3 December 2026, with the second
       review's findings; `fix/every-call-checked`; it replaces "in a loop's body, the pass it was remembered at" and the
       function's reference case, whose history is in docs/format-4.md, D6). Each **instance** of a loop's or a function's
       body (a pass, a call, a call within a pass, a function's defaults previewed) is named by its **way**: the ids of the
       calls and the loops' passes that lead to it from the graph, joined by "/" (`again#2`, `c2`, `again#2/c2`; a
       function's defaults previewed start with the function's id, `fn.…`; `Ways`). A selector inside a loop or a body
       holds what it selected for each instance in its **cases** (`"cases"` in the file, `Selector.Cases`, `CaseMap`);
       `expect` is only for a selector outside every loop and body, and is `"unset"` inside one. Each instance is checked
       against its own case, raises from it (C24's `Notice.RaisedIn`, the way without its passes), and is remembered into
       it. So a loop given more passes or fewer warns of nothing that hasn't changed, and `swarf.selection-pass-not-run`
       and `expect`'s `"pass"` are gone; a call with other inputs is checked against what it selected itself.
       - **Owed only once reached.** Which instances there are is known only from a run (a While's passes, a count from
         an expression), so nothing lists ways: an instance is owed once a run reaches it, and is paid by that run, the
         graph it first appears in (D6), as a fill. `Selectors.MayOwe` decides only whether a run of its own is worth
         queuing (C12), and registers nothing. An instance never reached owes nothing and says nothing.
       - **Not checked yet.** What the store fills inside a loop or a function (a call added, a pass the loop gains, every
         call but the one looked at when a body's rule is changed) is said as a **note**, `swarf.selection-not-checked`
         ("Not checked yet: Round's fillet remembers what it selected when big was made (4 edges). Check it, and choose
         Remember this selection."), folded on the call's or the loop's own node, until it is remembered (`"as-made"` in
         the file). A note is never a warning, never counted as one, never travels, and never stands in place of a
         warning: an instance noted whose selection then changes says that it changed. The fit and print checks read it
         as remembered. A graph built whole (an example, the tools' fill with no store) is filled without notes.
       - **Copies inherit.** Duplicate and Paste within the document give the copy every case its original's calls and
         loops held, nested ways included, as they were, notes and all; a copy never adds a note. A cut pasted is a move.
         A paste from another document starts fresh.
       - **One structural pass keeps it so** (`Cases.Kept`, in `Commands.Edit`, inside every edit's undo step): a selector
         entering a block takes what it remembered into the instance shown there (else the first); one leaving takes the
         shown instance's into `expect`; a way whose call or loop moved is moved with it (a call dragged into a Repeat is
         its first pass; dragged out, the pass shown); one whose call, loop or function is gone is dropped in that edit,
         so undo brings both back. No command keeps cases by hand. Function ids are made unique for the document's life
         (`Commands.NewFunctionId`), never from the name, so a function deleted and remade can't take up old ways.
       - **Every instance is reached in the app** (the code review's MUST 1, 3 December 2026): the maker chooses which
         pass or call to see (`AppState.Showing`, `Commands.Show`, `ShowPass`; the inspector's "Showing pass 3 of 5 of
         again" with Show pass before and after, the palette's Show the pass after and before, Ctrl+] and Ctrl+[, and
         Show each loop's last pass), and what is shown is that pass's results, selections and warnings; a call's way
         previews its function with that call. Every changed or uncheckable instance is in the problems list, whether
         or not it is shown, folded by node ("(in 3 passes)"), and its line opens it and offers Remember for it.
       - **Remember** stores the instance shown (a loop's last pass unless another is chosen, the call previewed); on a
         call's or a loop's own node (the inspector's Remember every pass or Remember this call's selections, the
         palette's Remember every pass or call, the node's menu, the problems list's Remember all on a note), every
         instance under it, in one undo step, **after saying what changed** (`Commands.RememberingUnder`): where any
         did, the inspector says which and its button says so, the palette sends the maker there, and the assistants'
         `remember` refuses until asked again with case "all".
       - **Only what the run shows no longer exists is let go** (the re-review of 3 December 2026), a fill from that very
         graph, never an edit: the passes beyond the end of a loop that ran to its end without failing (fewer passes, a
         While that stopped sooner), in that loop's own instance wherever it is (the graph, a call, a pass of another
         loop: `Run.OnEnded`, by the loop's way without its pass); a call or a loop taken out goes with that edit (`Cases.Kept`). Never
         for a failure, a branch not taken, an input that failed, or a run that stopped: those keep what they remember,
         and warn when reached again. The lowest ways are kept up to the most, so the cases kept never depend on history.
       - **Picking** inside a loop or a function remembers for the instance picked on.
       - **At most 8,192 cases a selector** (`CaseMap.Most`), passes ordered by number, so which go over never depends on
         history; one beyond says `swarf.selection-cases-full`, which travels (below). A 100 × 50 nested Repeat calling a
         function is 5,000.
       - **A sketch's snapshot in a body is one drawing for every call**, paid from the function's root case
         (`Tree.RootWay`: its defaults where every input has one, else the first way reached); its model edges'
         selections are checked per case, and in another call D17's model-edge codes (`swarf.model-edge-turned-far` and
         those beside it) say what the follow from the root case's drawing met.

    The selection itself is cached by its shape and its rule, not by what it remembers (C12), so filling or
    remembering works nothing out again. The examples are filled when first made; a command that only reads a file
    never writes it for this, and says what is so (C21).
  - **The names** (D14, one word per idea): `Selects` is what a selector selects, edges or faces (it was
    `SelectorOf`, beside `Selector.Of`, the shape); `SelectionValue.Now` is what a selection is now, in the form
    one is remembered (it was `Selected`); `Selectors.Filled` fills and `Commands.Remember` remembers anew, and the
    two words are never used for each other.
  - **No rule yet** (D7): `"steps": "unset"` (`Steps` null), with `"expect": "unset"`. Not the same as no steps, and
    not a rule that selects nothing, which stays the error `swarf.selects-nothing`. On Fillet, Chamfer, Shell and
    Draft, whose base is the selector's shape, the node gives that shape unchanged with the warning
    `swarf.nothing-chosen` ("No edges chosen yet: nothing is rounded.", `Parameter.NothingChosen`), so it has its
    place in the chain at once and what follows shows what it showed (worked case 8). So does an Extrude or a Thicken
    of a solid's faces that carries its target on (joined, cut or intersected: "No faces chosen yet: nothing is
    extruded."; with the review of F7). Anywhere else it is the missing input it would be with no selector,
    `swarf.missing-argument` ("Extrude needs Profile: no faces are chosen yet."), an Edges or a Faces node included.
    An Extrude or a Thicken added after a sketch takes the sketch: no selection is involved.
  - **A shape that has gone:** deleting what a selector selects of, with nothing to hand on, leaves its `of` a missing
    input, its steps and what it selected kept (C7); the node's error is `swarf.missing-input`. A shape that failed
    means the node didn't run, as for any input. A shape that isn't a solid or a sketch is the node's error.
  - **The inspector** edits a selector as what it is: **Of** (any solid or sketch the node can see, the node before
    marked; for a Fillet, a Chamfer, a Shell and a Draft, solids only, since a sketch's edges would be the node's
    error, and "A selector" there is of the nearest solid above), what it selects with the count ("Selects 4
    edges."), the steps as rows to remove and a list to add from, each showing what it would leave, **Show what it
    selects** (on the shape the selector was really given: a node's, a path's, a function's input's as previewed, a
    loop's running result on its last pass), and, where it warns that the selection changed or that nothing is
    remembered, the warning with **Remember this selection**: the one button that accepts it. A change within what a
    selector lets pass (a box made taller) asks nothing of the maker and says nothing. The steps can also be typed
    in the text's form, which is read into steps, never stored; text that can't be read stays in the box, with what
    was wrong, until it is mended or given up. The editor's controls have names for assistive technology (the Of
    list, the steps box, each Remove button saying which step); the rest of the app's don't yet (*since* 21 November
    2026 they do: C26). A Fillet whose
    edges are a named selection says which solid that is, and that it is changed at the Edges node's Of.
  - **Not yet so** (as F5 left it; each is now done, below): a rule chosen for a new Fillet, Chamfer, Shell and Draft;
    `expect` as the whole selection's box; a function's body paid from its first call; a step's axis only written in;
    no marks for the old selection; three of D5's steps. The made-by step is F14's.

- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D5's three steps and an axis from a node, D6's
  elements and reference case, D7; pull request F7, 20 November 2026): **rules, and remembering element by element.**
  - **Three more steps, Swarf's own,** applied by Swarf over Kerf's topology (`SwarfSteps`), since Kerf 0.9.0's
    `Selector` has none of them; if it gains them, the export becomes Kerf's text and the file is unchanged:

    | Step | In the file | In the tools' text | In the C# |
    |---|---|---|---|
    | of (`OfStep`) | `{"step": "of", "faces": {…a selector of faces…}, "loop": "outer"}`; `loop` is `all`, `outer` or `holes` | `.EdgesOf(faces(…))`, `.OuterEdgesOf(…)`, `.HoleEdgesOf(…)` | `OuterEdgesOf(plate.Edges(), plate.Faces()…)` |
    | chain (`ChainStep`) | `{"step": "chain"}` | `.Chain()` | `Chain(plate, plate.Edges()…)` |
    | near (`NearStep`) | `{"step": "near", "point": {…a vector…}, "count": {"number": 1}}` | `.Near(10 mm, 0 mm, 5 mm)`, `.Near(…, 2)` | `Near(plate.Edges(), new Vector3D(…), 1)` |

    **Of** keeps the edges so far that are round its faces, taken together as the region they make (with the review
    of F7): all their edges, each once; the region's outside boundary; or the edges round its openings. An edge between
    two of the faces, or a face's seam, is inside the region, in neither of the last two ("the top edges but not the
    hole's rim" is the top face's outer loop; a box's top and side together have six outer edges, not eight). The
    loops go by the faces' topology (with the second review of F7, which found shared end points merging a hole that
    touches the outside at a corner, and 3D boxes calling a hole's bottom rim outside where the top and the hole's wall
    are taken together): the boundary is the edges just one of the faces has, once; its loops follow shared vertices,
    two of one face's edges joining only within one of its wires, two of different faces only where those faces meet
    at the vertex through edges between them; and in each region the loop of greatest extent (the diagonal of the box
    round it), and any as great, is the outside, the rest openings, whether the region is flat or not. Its faces are **a selector of their own**,
    an argument like any other, of the same solid (faces of another are the selector's error, not an empty
    selection): written at its own place within the outer one (`SelectorPlace`, `edges/steps/0/faces`), so it is
    owed, paid, remembered and checked as any selector is, by every traversal; what it warns is said on the outer one
    ("Its faces: …"), and *Remember this selection* there remembers both, in one step. **Chain** carries each edge on
    along every edge of the shape that meets it smoothly: a shared end, left in opposite directions to within 10⁻⁵
    radian (a cusp, left the same way, is a corner). Kerf 0.9.0 has no test of tangency between edges, so this is
    Swarf's, and loudly strict: a join a hair off straight is a corner, never quietly carried on. **Near** keeps the
    nearest to a point (Kerf's distance), as many as its count; where the last kept and the first left are as near as
    each other (to 10⁻⁶ mm) it is the selector's error, never a coin toss. Of and chain are for edges only: in a
    selector of faces they are refused by the check and are the selector's error. Each new step's fields that a maker
    might drive are arguments (D5): the faces, the point (a vector, D9), the count (a plain whole number, 1 or more);
    the loop is a key.
  - **A step's axis may be taken from a node** (D5, D10): `to` and `along` take an axis written in or any argument that
    gives one (an axis node, a path, an inline `axis.through`, a function's input), worked out in the selector's own
    place and checked as any argument is; an edge or a round face given there stands for its axis, as anywhere an axis
    goes. Not a selector written into the step: a selection inside a selection's axis is refused. The text reads and
    writes `.ParallelTo(@pivot)`; the export writes the axis's own C#.
  - **`expect` remembers each element, and is checked against the shape as it is now** (`Expectation.Elements`,
    `Element`, `Extent`; as changed with the review of F7, 20 November 2026, which found the first build's margins let a
    different selection pass four ways and warned at ordinary changes, and again with its second review, which found
    ambiguity resolved to silence and ordinary feature edits warning). Stored is only what was: the shape, once, as
    `shape`: its box (`centre`, `size`) and `mean`, the mean of its vertices' places, which turns with the part and so
    tells which quarter turn it made; and for a selection of up to 256, each element, on a line of its own: its geometry
    `type`; `at`, a point on it (an edge's midpoint by length; the point of a face nearest the centre of its box);
    `size`, its box's extent; `measure`, its length or area; and `facing`, a face's outward normal at `at`, or those of
    the faces an edge lies between (none for a sketch's edge), each once, in order. Throughout `expect`, `centre` is a
    box's centre, `size` a box's extent, and `at` a point on an element. Beyond 256, no element is held, and `box` (the
    box round them all, `centre` and `size`) stands in their place; an `expect` holding both, or neither, is refused, as
    is anything unknown or missing, a facing that isn't directions of length 1, or a face facing other than one way:

    ```json
    "expect": { "count": 2, "types": ["circle"], "shape": {"centre": [0, 0, 0], "size": [200, 50, 5], "mean": [0, 0, 0]},
                "elements": [
                  {"type": "circle", "at": [-3, 0, 2.5], "size": [6, 6, 0], "measure": 18.8496, "facing": [[0, 0, 1], [1, 0, 0]]},
                  {"type": "circle", "at": [12, 0, 2.5], "size": [6, 6, 0], "measure": 18.8496, "facing": [[0, 0, 1], [1, 0, 0]]}
                ] }
    ```

    **It warns** (`swarf.selection-changed`) when the count or the types differ, or when the remembered elements
    aren't given back by the shape as it is now. **Every frame** that could explain the change is worked out: millimetres
    as they are; fractions of the shape's box; and frames that count only where they carry every element exactly onto
    one like it, an end, the centre or the fraction of the box kept along each axis. Where the box's sizes are those it
    had in another order and a quarter turn about its centre carries the vertices' mean too, the part was turned as a
    whole, and the turns that fit are the only frames. In a frame, an element's best match is, of all the shape's
    elements **like** it (its type, facing the same ways within 10° once turned with the frame), the one nearest the
    place it maps to; of several at one place, the nearest in measure. In millimetres as they are size is no veto: a
    feature resized is still that feature. **An exact frame gives an element back only with its extent** (F11's third
    round): its `size` carried as the frame carries it (unchanged along a kept end or centre, scaled along a kept
    fraction, turned with a quarter turn), and a `measure` that agrees, so a 12 mm boss's top where a 60 × 40 plate's top
    is carried to is another face. **The fractions' frame holds extent along the axes it doesn't stretch** (along a
    stretched one a hole still keeps its size). A frame **explains** the change where each remembered element's best
    match is a different element, exactly at its place (the exact frames) or **clear** (the other two: along the line
    between it and any other like it, the place is less than half as far from it, so what both moved by together, a
    radius changed, say, doesn't count). If
    no frame explains it, it differs. If those that do all name the same elements, it is the same exactly when those are
    what is selected; otherwise it says what is selected in place of what. **If frames that each explain it name
    different elements, it warns that this may not be what was chosen** ("the part changed in a way that fits more than
    one of its edges, so which was meant can't be told"), marking each element it could be (`PlaceSource.Candidate`).
    Ambiguity is loud: a row of holes dimensioned from one end on a plate grown by two pitches warns for every hole
    picked alone, the true one too, since geometry can't tell which was meant; so does a part the same each way round,
    turned. Beyond 256, it warns when the box round the selection isn't what it was in any of the frames (to a
    hundredth of the shape's size each way); and it warns, as F9 made it, when a face's frame has turned. So a
    look-alike added later, or one beside another at a shaft's shoulder, warns; holes kept in place, top edges at any
    length, a boss's or a fillet's radius changed, a pocket made larger, a part with one way round moved or turned a
    quarter, don't. Said plainly: a part turned by any other angle warns, and is remembered anew; so does a half turn
    of a part about its own box's axis. What it says names, for each remembered element not given back, a point on it
    then and on what is selected in its place ("the circle through (9, 0, 2.5) mm in place of the one through (-3, 0,
    2.5) mm"), and never that an element moved. Measuring 256 remembered elements against a shape of 3,000 edges
    costs some 50 ms, and comparing them 60 to 150 ms more; a shape is measured once, and only as far as a comparison
    looks.
  - **The old selection's marks:** a changed selection's warning carries where it changed (D17's `Where`): each
    remembered element the shape now doesn't give back, where it was when made (a point, `PlaceSource.WasSelected`)
    and the element selected now in its place (Kerf's shape, `NowSelected`). The view draws them
    as C24 draws a problem's places: what it selects now solid in the warning's colour; where it was, at that point,
    dashed and quieter; never colour alone, a legend line for each ("…: what its selector selects now, unlike when it
    was made", "…: where that selection was when its selector was made"), in both themes; the inspector lists them
    under "Then and now". (C24's marks, and its rule of never colour alone, carry them: `PlaceSource.WasSelected` and
    `NowSelected` are two more sources beside Named and Given.) Where the change fits more than one reading, each
    element it could be is marked too, solid (`PlaceSource.Candidate`: "…: what the change fits as well: which was
    meant can't be told").
  - *Added* (*Settled* (owner, 3 December 2026); *proposed* 2 December 2026, `fix/a-changed-selection-travels`, from the early edits' finding): **a changed
    selection travels with what is made from its step**, until it is remembered there or the selector is changed. What is
    made from a step whose selection changed may be wrong with it, and before this said nothing (the enclosure's pilot
    holes, feet and rim after its pilots' sketch landed on the front wall; the flange's chamfered bore and keyway after
    its root fillet rounded the disc's rim). The warning is raised to travel at the step (C24's `Notice.RaisedAt`) and
    stays an ordinary warning, not a grave one (C10's ruling of 1 December is untouched). On the step itself it says what
    changed, as before, with its marks and its Remember; **each step made from it says where it came from and what clears
    it**, under a code of its own, never as its own fault: `swarf.made-from-changed-selection`, "Made from root, whose
    selection changed: check it there, and remember the selection if it's what you meant." (`Notice.CarriedAs`,
    `CarriedCode`; without the marks, which are of the step's shape; naming the input where one step has two changed:
    "(Edges)"; offering no Remember of its own, and the assistants' `remember` says to remember at the source). A node
    that holds it (a loop, an if, a call, a list, a group) carries it in the same words. The problems list says it once,
    at the step, with what carries it folded under it, so a changed selection is still one line and one decision;
    **Remember at the step clears the whole chain in one undoable step.** Where the change is what was meant (fewer
    edges once corners aren't rounded, a grown circle, a pocket more), the steps below are marked too until it is
    remembered: of the early edits' 16 such changes, 9 have steps below, 20 in all. Nothing is saved: the file, and the
    code exported without results, are as before (`TravelFileTests`). **In every pass and every call** (*changed*, owner, 3
    December 2026, `fix/every-call-checked`): each checked against its own case (rule 6), each raising its own, its
    carriers naming it ("Made from a Fillet in Round, as big calls it, …"); one call's passes carry one notice, as the
    pass is taken out of where it was raised (`Notice.RaisedIn`), and two calls carry two. The reference case and its
    two *Known* limits are gone with it. **What can't be checked travels too** (owner, 3 December 2026): an instance
    beyond the most cases a selector keeps says `swarf.selection-cases-full`, carried as
    `swarf.made-from-unchecked-selection` ("Made from …, whose selection can't be checked: …"), cleared by fewer passes or
    calls. `swarf.selection-pass-not-run` and `swarf.selection-unchecked` are retired, as per-pass and per-call memory
    leaves neither state (a call the graph doesn't reach makes nothing, so nothing can carry it; its preview says
    `swarf.call-not-reached`). `swarf.selection-not-remembered` doesn't travel (the review agreed): where it persists,
    the fit and print checks say it isn't checked, and the C# export warns it as the program runs, for each call and
    pass, as Swarf does (C9, 3 December 2026).
  - **A function's reference case** (D6, settled in F7) is *gone* (owner, 3 December 2026): every call, and the
    function's defaults previewed, is an instance with a case of its own (rule 6 above). The preview shows the instance
    it previews, checked against what that instance remembers, with its own marks and its own Remember; a call the run
    doesn't reach shows `swarf.call-not-reached` on the body's nodes, never the defaults under its name.
  - **No selection is chosen for the maker** (D7). A new Fillet, Chamfer, Shell or Draft, a new Edges or Faces node,
    an input's "A selector", and an assistant's `add` that gives no selector all get a selector of the node before
    (D2's rule 1) with **no rule**, which F5 already shows as `swarf.nothing-chosen` (or a missing input). A node made
    from picks takes the picks' rule, as before. `Parameter.DefaultSteps` is gone; `Parameter.Suggestions` holds the
    rules an input offers first (a Draft's sides), and `Selectors.Suggestions` the rest: for edges, the outer edges of
    the top faces, the top edges, the upright ones, all of them; for faces, the top, the bottom, the sides, all of
    them. With no rule chosen, the inspector offers each with what it would select of the shape ("Outer edges of the
    top faces · 4"), one that would select nothing left out, all of them last. `Selectors.Top` stays a rule a maker or
    an example may choose, never a default. The bracket example's second fillet is now the boss's outer top edge, not
    its rim and the bore's mouth together.
  - **Suggestions from picks** (`SelectorSearch.Suggest`) try Swarf's own rules first: the edges round one face where
    they are exactly the picks (its outer boundary, its holes, all of them; the face by the simplest of Kerf's rules
    for it alone), and one pick's own rule carried on by a chain where that is exactly the picks; then Kerf's
    `Selector.For`; then, for one pick, the nearest its centre, which comes after Kerf's rules because the point is
    anchored in space: it stays put while the part moves or grows, so after a change above the rule may select
    another element (Kerf ranks distance last for the same reason). By number stays the last resort, and always warns. Each is
    proved by applying it. A suggestion's faces select of `SelectorSearch.ThisShape` until the node they are written in
    is known (`SelectorSteps.Bound`, in `Commands.AddForSelection` and `UseSelection`); picks, counts and suggestions
    work a step's faces out on the shape in hand (`SelectorSteps.On`), the graph's evaluation always in its own place.
  - **Not done here:** the view going straight to picking when a node is added with nothing chosen (D7's second
    bullet), a row of its own in the plan (V1, which changes no file, so may land after the freeze; done since, below);
    the made-by step (F14). The measure tool's pins (C25) still find their picks by number: F7 gives them `near` (a
    pick's centre, a point anchored in space) and the rules `SelectorSearch.Suggest` proves for a pick.

- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D5's made-by step and its "as built in F14", pull
  request F14, 21 November 2026, revised after its review the same day; *proposed*, for the directing session to
  settle): **made by.** An eighth step, `MadeByStep`, Swarf's own (applied over Kerf's record, `SwarfSteps.MadeBy`),
  keeps, of the edges or faces so far, those the named node's operation made (`SwarfSteps.Made`): Kerf's `Select.Last`
  of the node's result, what the operation brought in or created, not what descends only from what was there; and
  everything, where what it was given held no solid (an extrusion of a sketch made a new solid). D5 has the table of
  what each operation gives and the surprises the record can't help. For now the node must be the selector's own
  shape, a present limit meant to go when Kerf can follow what a step made through later ones, with no change to the
  file: another is `swarf.made-by-elsewhere`. One judge, `SwarfSteps.Problem`, asked by the evaluator, the inspector,
  the rule finder and the tools, decides whether a node can be named: `swarf.made-by-unrecorded` for a result with no
  record, carrying a shape's record it was given (a move, a rotate, a fillet with nothing chosen, a pattern of one;
  `PartValue.Unrecorded`), of only the last of several steps (a Boolean with a list of tools), made by the nodes inside
  it (a loop, an if, a group, a call), or recording every face as one it was given (a new Mirror);
  `swarf.made-by-nothing` for none of the kind, or a Boolean that changed nothing. The evaluator judges before it
  caches, and the maker's name is part of the step's equality, so no two selectors share an answer. Its words are the
  screen's, never the tools' text: the advice for elsewhere is to splice the step up to straight after the maker; for
  a block, to make the selection inside it; a missing maker says which way it went (deleted, or out of sight where
  pasted), the same in the step and the error; a splice keeps naming the node it moves (`Deleting.Plan`'s `moving`). A
  delete leaves the node missing, never handed on; a step taking a place leaves it alone (`SelectorStep.Maker`). The
  rule finder offers **one** made-by rule, first (`SelectorSearch.MadeBy`, through `Selectors.MadeByFirst`, in the
  choosing bar, the picks panel and the tools' `selection`), alone or narrowed by one step (a kind; for edges parallel
  to an axis, then a group along one; for faces the groups first), and the plain rules keep their places after it. A
  whole pick takes about 5 ms warm. In words "made by drilled"; the inspector's **Add a step…** offers it only where
  the judge says the node can be named, with the count it will give. The C# export reads the record by the same rule
  through helpers (`MadeEdges`, `MadeFaces`, `MadeBy`), its node checked when the code runs (`Maker`, throwing where
  the graph would refuse: a pattern of one by a parameter), and refuses outright another node, a move or a rotate, a
  loop or a call, and a Boolean whose tool is a list (C9). The tools read and write `.MadeBy(@drilled)`, the maker in
  whatever form the selector's shape takes (`.MadeBy(@feature.drilled)`, `.MadeBy(input(shape))`), never a value (C21).
  A step made nothing by what happened (none of what its record calls made is its own), never by a warning's code.
  *Changed* (*proposed*, 28 November 2026, `kerf/offline-10`, Kerf 0.10.0-offline.10, its decision 32715): **an outward
  Shell made the rim round each opening too**, which Kerf now records as generated from the opening (it lies beside it,
  the owner's exception to rule B), so `.MadeBy(@hollow)` of an outward shell's faces gives the rim as well: one face more
  for each opening (a 60 × 40 × 10 plate shelled 2 mm out, its top open: 18 faces where offline.9 gave 17; with two
  openings, two more, 8 to 10 in the review's probe; the edges are unchanged, 36 on the plate). **And a Loft of sections
  with holes made all of itself**: offline.9 recorded it as made only of its bore (a 20 mm square less a Ø8 disc, lofted
  10 mm: 1 face and 3 edges), which was quietly wrong, as the loft made a new solid of sketches; offline.10 keeps its
  record from nothing it had (decision 32719), so Swarf's rule for a new solid gives all of it, 7 faces and 15 edges. An
  inward shell, a loft of sections without holes (new, or joined to a part), and every other operation Swarf offers give
  what they gave. A file saved on offline.9 with either selector warns on opening (`swarf.selection-changed`, "now selects
  18 faces instead of 17", or 7 instead of 1), never quietly.

- *Settled* (21 November 2026, by the session directing "Closing the gap", and reported to the owner; *proposed* the
  same day; `docs/format-4.md`, D7's second bullet, work item V1): **the view goes straight to choosing.** No change to
  the file or to what a selector is.
  - **When** (decided with the review of V1, 21 November 2026). A node added from the palette that holds a selector
    with no rule (`Choose.Unchosen`: the operation's lead first, then any other input, found from what the node holds
    and the operation declares, never a list of names: so Fillet, Chamfer, Shell, Draft, an Extrude or a Thicken of a
    solid's faces, an Edges or a Faces node); and **Choose in the view** in the inspector, offered for every selector:
    one with a rule begins with what that rule selects now as the picks, and Enter with them unchanged changes
    nothing. **Never when a node is merely selected**: the arrow keys walk the graph without the view jumping, and
    Enter renames and Esc is the node's, as everywhere. Never in sketch mode, never for an assistant (`add` still makes
    a node with nothing chosen, and says so), and never where nothing can be picked (`Choose.CannotStart`: a selector
    of a function's input or a loop's running result, a shape no node's result; the inspector says why and offers its
    rules). Picks made before the node was added are its first picks where they fit; those that don't are named in the
    bar, with why, and the rest kept.
  - **What the maker sees.** The shape the selector is of (as the evaluation gave it, `Shown.Chosen`), hovering and
    picking finding only edges or only faces, and a bar above the view (`ChoosingBar`) saying what to do in the
    operation's own words (`Parameter.Picking`, else its verb: "Click the edges to round.", "Click the faces to leave
    open."); then the count and **the rule the picks make, in words** ("2 edges picked, kept as the rule: top edges"),
    with every other rule that selects exactly the picks to choose from; where only their numbers fit, that they are
    kept by number ("2 edges picked, kept by number:") and the node will warn, and why; why a click was refused (an
    icon with it, never colour alone), a click or a box on the other kind (a face's middle, while edges are chosen)
    included; the node's own failure with the picks so far, in its own message; and, in a
    loop's or a function's body, which pass or call what the rule selects is remembered for, the one picked on (C14). With nothing picked yet, the bar offers the operation's rules with their counts, as the inspector does
    (choosing one is choosing a rule, and ends choosing).
  - **The rule, not the clicks.** Each click adds an element or takes it away (no Shift). The rule is
    `SelectorSearch.Suggest`'s first for the picks (the new rules first, by number last), written into the selector
    with what it selects (`Choose.Rule`), so the node's result follows the choice and what is kept is always the rule
    shown.
  - **The rule is found at the pick itself** (*settled*, 21 November 2026, by the session directing V1; D7 of
    docs/format-4.md says it in full, with the measured times and the history). A click, a Shift+click or a box that
    changes the picks runs the search there and then (`AppStore.Search`), and the same command returns the state with
    the picks and their rule both in (`Choose.Click`, `Choose.Box`, `Choose.Added`): one transition, the choice's one
    undo step. Between two commands the graph holds exactly what the bar shows, so nothing is pending, nothing is run
    twice, and everything after a pick is as for any rule that is in: any way of leaving keeps the rule shown; an edit
    of the node's other inputs (its radius) leaves choosing on; an edit elsewhere ends it, the rule kept, and undo
    takes the two steps back in order; undo and redo are the ordinary ones (a pick after an undo lets the redo line go,
    as any edit does). The search is found on the shape the picks are on (`Choose.Part`: the evaluation's, else
    `Choosing.On`, which choosing records as it begins, from the shape the view showed, and every way of picking
    after, but only from results current for their state, never another preview's still being replaced; it is shown
    to pick on only until the evaluation has answered for the selector, and from then the answer is, so a click
    straight after adding counts, and where there is nothing to show the bar says the shape is still being worked
    out, and a click waits). **Picks are kept by
    number in two cases**, each one ordinary step, remembered as any selector is: where **no rule selects exactly
    them** (their numbers, the last resort, with the bar's warning that the node will warn); and where **the search
    fails** (`Choose.Failed`), the bar saying it is a fault in Swarf with what went wrong (never that no rule fits,
    which isn't known), and that step's message saying it once (`Told.Kept`, beside the step's other news), never
    inherited by a later edit or a reload, and taken away by a later pick whose rule is found (`Told.Inherited`).
    Changing a function's preview ends choosing, the rule kept, as an edit elsewhere does (the sixth review); nothing
    else changes what a choice picks on while it stays on but the evaluation's answer for it, and where that answer
    is another shape than the picks were made on, choosing ends, the rule kept, and that is said once (D7 says why). A pick takes as long as its search (about 6 to 21 ms on the examples' largest solid, a box of
    all its 44 edges included): on a very large solid the app waits for it, which is known and accepted. Earlier the
    same day the search ran in the background, and a choice whose rule was still being found was, in turn, given a
    late rule, made to finish first, and found on the spot by the store; each was found by review to fault quietly,
    only because the search was in the background.
  - **Esc** closes the list of what is under the pointer first, if it is open, and does nothing else; otherwise Esc or
    Cancel (`Choose.Cancel`) leaves the selector as choosing found it: as undo would where the choice's step is the
    last, so redo brings back the rule last shown; by an edit of its own where the node's other inputs were edited
    between, which undo takes back, to the rule last shown.
  - **One undo step** for the whole choice, after the add's own: the first change pushes, the rest replace it, and a
    change back to what the step began with (a pick taken away again) takes the step away, so there is no step where
    nothing changed. An edit of the node's other inputs between is a step of its own, after which the choice's next
    change is a step again.
  - **Who a click belongs to** (the view's three owners, made explicit in `ModelView`): sketch mode's, sent as a click
    on the drawing plane; else choosing's (`Choose.Click`: on the selector's shape and of its kind, else refused with
    the reason); else a pick, which is measured (C25). While choosing, nothing is measured and the toolbar beside the
    picks and the picks panel are hidden. Choosing is a mode of its own, with one entry (`Choose.Start`) and one state
    (`AppState.Choosing`, not undone), so a later mode (model edges picked while sketching) can sit beside it. While
    the graph is worked out again, the view keeps the shape picked on, so a click meanwhile counts, and its rule is
    found on the shape the picks were made on (`Choosing.On`).
  - **Shift+click** (the review of V1; an older fault of the viewer): Shift held as the button goes down and let go
    without moving is a click with Shift, which adds to or takes from the picks, as the guide has always said; only a
    Shift+drag is a box. While choosing, a quick second click takes a pick away and is never half of a double-click
    (`ViewerSession.DoubleClickFaces`).

## The app

**C15. One immutable app state.** *Settled.*

- The whole state (the sheet, the selection, view options) is one immutable record.
- **Commands** turn one state into the next. Views show the state and send commands. Undo and redo are a history of
  sheets.
- The camera and hover aren't in the undo history.
- *Settled* (21 November 2026, by the session directing V1): **only the command that makes a change writes it, into
  the graph shown, and nothing writes into the history after the fact**; and a command is run once. Choosing in the
  view keeps to it by finding a pick's rule as part of the pick (C14), so no state is ever half a choice. That
  settlement replaces three made earlier the same day for a rule found in the background: a *late rule* written into
  later graphs (proposed, then settled as written into its own step and those up to the one shown); the choice
  *finishing* first, the store holding back every other command; and the rule *found on the spot* by the store, which
  ran a command once to see whether it was the choice's and, if not, again on the settled state (so an assistant's
  selection stopped following its edit and its notes were said twice). So each undo step holds what the maker saw
  when it was made. Paying a selector what it is owed (D6) fills in what it remembers, and changes nothing else.
- *As built in step 6:* `AppState` holds the sheet, the selected row, the elements picked in the view, the results and
  the sheet they belong to (so a result is never shown against a sheet it wasn't made from), the history (up to 500
  sheets), and the file's name and last saved sheet. `Commands` are pure functions; one that changes nothing returns
  the same state. `AppStore` runs them on the UI thread and re-evaluates after each change to the sheet, cancelling the
  run before; rows still being worked out show as such.
- *Step 8 added* `ViewOptions` to the state: the selection filter, the section, hidden edges, whether a Boolean's tool
  is shown, and peeled faces. They aren't undone. *0.2.0 added* orthographic, a section box, and focus (the list or
  group whose other shapes are ghosted round the selected one; picking-and-seeing.md), and an exploded view (the list or
  group drawn apart, and how far). A `SceneModel` holds an offset for each item, which the viewer draws and picks it
  at; a pick is still the item's own element.
- *0.2.0 also added* what the view draws round the model (the ground grid, the origin's axes, the printer's bed). These
  aren't `ViewOptions`: like the theme, they're the maker's preferences, not the document's or the session's, kept
  between runs through `IPreferences` and never in a `.swarf` file (`Views.Surroundings`).
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D2, pull request F3b, 20 November 2026): **what
  an edit changed besides its own node is part of the state** (`AppState.Told`): the inputs that now use an added
  step, what a delete handed on or left missing, what a block's owner now gives, what nothing uses. A command that
  adds, deletes or duplicates sets it, in the same undo step as its edit, as do Swap, Put back, adding or removing a
  switch's case and removing a function's input; an edit that says nothing leaves it (the review of F3b), and the
  history keeps each graph with its account (`Step`), so undo and redo bring back the one that goes with the graph.
  The views say it (the main view, in a place of its own, never in the banner an error or a question uses), mark its
  rows, and put a change back by a command (`Commands.PutBack`); the assistants' tools reply with it. It holds no
  words: `Telling` writes them from the graph as it stands. A delete's question is the same record worked out
  beforehand (`Deleting.Plan`), so what is asked and what is done can't differ. New commands: `Duplicate`, `Swap`,
  `PutBack`, `TakePlace` (for the tools, which set a new node's inputs before it takes its place).
- *Changed* (pull request F4, 20 November 2026): **a move's account is part of the state too.** A splice sets
  `AppState.Told` (`Told.Moved`) with every input it changes and what blocks' owners now give (`Told.Owners`, as a move
  can change two: the block it leaves and the one it enters); a plain move sets it only when a block's owner gives
  something else. A move is worked out as a whole before it is made (`MoveOutcome`, with its question), so what is
  asked is what is done, and it is worked out again when the answer comes, and asked again if it would now do
  something else (`MainView.ApplyMoveAsync`). A paste sets it as a duplicate does, with the inputs it took away
  (`Told.Pasted`). What was copied (`Clip`) is the view's, not the state's: it isn't an edit, and outlives the
  document.
- *Changed* (owner, 20 November 2026, with the run moving whole: C7): **the move keys and a drag take the run.**
  Alt+Up, Alt+Down, Alt+Right and Alt+Left, and a drag, move the whole run the selected node is in (`MoveMode.Run`),
  one undo step however many nodes go; Shift with any of them still splices the node alone. A run move's
  `MoveOutcome` lists the run and what was carried (`Carried`) and says so in its `Note`, shown as news; one that
  stopped short of where it was dropped is marked `Stopped`, and its note is shown as a warning. A drag fixes the run
  it holds when it starts, so the rows lifted are the rows that move. *Proposed* (the particulars, as C7's), and
  *settled* as C7's are (21 November 2026, by the session directing "Closing the gap", and reported to the owner), and
  the Ctrl+Shift keys, below, by the owner (24 November 2026).
  - **Ctrl+Shift moves the one node as it is** (*settled*, the owner's ruling of 24 November 2026; *proposed* with the
    review of #186): Ctrl+Shift
    (Cmd+Shift on a Mac) with Up, Down, Right or Left, or held while dragging, moves the selected node alone, nothing
    re-linked (`MoveMode.Carry`), so the run it leaves may be split. Every arrow chord with a third modifier is some
    system's: Ctrl+Alt+arrows switch workspaces on GNOME and turn the screen with some Windows graphics drivers,
    Ctrl+Option+arrows are VoiceOver's on a Mac, Win+Alt and Meta+Alt arrows snap or switch windows on Windows and KDE.
    So the keys leave Alt out: Ctrl+Shift+arrows are free on all three, and move an item in outliners. A drag takes
    the same pair, so drag and keys share one idea (Shift is the node alone; Ctrl beside it, as it is), where Alt
    (Option) while dragging would mean "copy" in most drawing programs and a Ctrl-drag means copy in file managers.
    Shift alone while dragging still splices.
- **Ctrl+E suppresses the selected node, or switches it back on** (*settled*, the owner's ruling of 24 November 2026;
  *proposed* 22 November 2026, with suppress; C7): Cmd+E on a Mac. A node key, as Ctrl+D is (`Ui.IsNodeKey`): a box being typed in keeps it,
  and it acts where the focus is about the node. E for "enable"; free in the app on every platform, and in the
  browsers a page may take it (as Ctrl+K already is). Ctrl+/ (a code editor's "comment out") was considered and left:
  on many keyboards / needs Shift, so the chord isn't one key. Not in sketch mode, where the node is the sketch.
- *Changed* (*proposed*, 22 November 2026, `graph/several-nodes-selected`; the roadmap's phase 3): **several nodes can
  be selected at once.** The state holds a selection (`AppState.Selection`, a `NodeSelection`): a set of nodes, a
  **primary** in it and an **anchor**, compared by what it holds, made only by `NodeSelection.Of` and changed only by
  `Selecting` and the commands. `AppState.Selected` is the primary: reading it is "the selected node" as it always was,
  and setting it selects that node **alone**, so no command that selects a node can leave others selected beside it.
  Code that means every node selected says so (`AppState.SelectedInOrder`, their block's order). An edit, undo, redo, a
  reload and an assistant's edit keep the selection by one rule (`Selecting.Kept`): what is gone is dropped, the primary
  kept if it is there, else the last of the rest, else one node's old rule (the last node of what is edited); undo and
  redo restore no selection of their own, as for one node. Not saved, not undone.
  - **What may be selected together: siblings.** Nodes of one block, or all at the top, or all in one function's body,
    as every command on several is defined on neighbours. A Ctrl+click or Shift+click in another block starts a new
    selection there, of that node alone, and the app says so.
  - **The primary** is the node last clicked (or last reached by Shift+arrows). The view shows its model, its picks and
    its ghost exactly as for one node (C17); nothing else in the view changes with several, and the other nodes'
    results aren't highlighted (left: it isn't cheap to do clearly). The inspector edits it, and says above its values
    how many are selected and which, with buttons for what acts on them all; the values they all share are shown once
    and written to all (*changed*, 23 November 2026, below; it was not built).
  - **The clicks and keys** (*settled*, the owner's ruling of 24 November 2026): Ctrl+click (Cmd+click) adds a node or takes it out
    (the only one selected stays); Shift+click selects from the anchor to the row; Shift+Up and Shift+Down extend by
    one among the siblings; Ctrl+A (Cmd+A) selects the level (a node key, `Ui.IsNodeKey`, so a box being typed in keeps
    it for its text, and a checkbox or a slider for nothing); Esc, once the picks are let go, keeps only the primary.
    A Ctrl or Shift press waits for its release, so a drag begun with Shift or Ctrl+Shift held moves as it always did
    (spliced, or as it is); a plain press on one of several waits too: let go, it selects that one alone; dragged, they
    all move. None of these is a platform's or a text box's in the graph: a list's own Ctrl+click, Shift+click,
    Shift+arrows and Ctrl+A mean these in Explorer, Finder, Outlook and every IDE's tree.
  - **A fold that hides selected nodes** (one or several; the base did it with one): folding a node, or Collapse every
    node, selects the node holding them in their place, as it always did, and now says so once, in the banner ("The
    selection is now parts, which holds the 2 you had selected: Delete would delete all of it, and asks first.");
    the selection remembers it (`NodeSelection.Hid`) until it changes or the graph is edited, and a Delete right after
    asks first even where nothing uses it, naming the node and how many it holds ("Delete parts, and the 3 nodes it
    holds (the 2 you had selected among them, before it was folded)? Nothing else uses it.").
  - **Siblings, whoever asks:** the commands on several (`Commands.Delete`, `Suppress`, `Duplicate`) refuse nodes
    that aren't siblings themselves, saying why, as the interface and the tools do.
  - **The commands, with several selected** (each one edit and one undo step; a command that can't do all of what it
    was asked refuses, saying why, never does part):

    | Command, key | With several selected |
    |---|---|
    | Delete the node (Delete; a Mac's Backspace), Cut the node (Ctrl+X) | **All**: one plan (`Deleting.Plan` of several), one question naming how many and what becomes of their users, D2's "Several selected" |
    | Suppress / Unsuppress the node; Ctrl+E | **All**: the palette's entries as they say; the key suppresses all if any is on, else switches all back on; refused whole where any can't be (a sketch's own line) |
    | Duplicate the node (Ctrl+D) | **All**: copies together below the last, references among them kept among the copies, the copies selected |
    | Copy the node (Ctrl+C), Paste (Ctrl+V) | **All**: copied together; pasted together below the last selected (or at the end), the copies selected |
    | A node added (the palette, Ctrl+K, Space, an operation's name, a starter sketch) | **Below the last selected**, as a paste goes |
    | Move the node up / down / into the block above / out of its block (Alt+arrows; a drag) | **All**, each with its run, while side by side; a drag gathers them first where they aren't |
    | Move the node alone … (Ctrl+Shift+arrows; Ctrl+Shift with a drag) | **All**, as they are (without their runs), while side by side; a drag gathers them |
    | Splice the node … (Alt+Shift+arrows; Shift with a drag) | **Unavailable**: a splice takes one node out of its chain; refused, saying "select one" (Shift while dragging several is ignored, and the legend says why) |
    | Name the node (F2, Enter, a double-click on the name) | **The primary** |
    | Expand / collapse the node (Right, Left) | **The primary** (Left going up selects the node holding it, alone) |
    | Up, Down | **The primary's** neighbour, selected alone |
    | Draw the selected sketch in the view, a double-click on a sketch's row or a name | **The primary**; with several selected, a press on one of them waits for its release, so the first double-click selects that row alone and the next one acts |
    | Open the guide (F1), Focus on the selected shape (Q), Pin the measurement (I), Show the problem on the model, Export as SVG or DXF (the selected sketch), Swap, Accept (the inspector's) | **The primary**, the node the view shows |
    | Next / previous problem (F8), the problems list, a pick in the view's Go to | Select **one node**, as they always did |
    | Group these (Ctrl+G) | **All**, wrapped in one new group in their place, while side by side; refused, saying why, where they aren't (23 November 2026, below) |
    | Ungroup (Ctrl+Shift+G) | **One group**: with several selected, unavailable, saying to select just the group |
    | A value in the inspector | **All**, for a figure or a choice they share (shown once, *mixed* where they differ); every other value **the primary's** (23 November 2026, below) |
    | Undo, redo, save, open, the view's keys and options, Accept the assistant's changes, Expand / collapse every node, Ask again | Not about the selection: **as with one** |
- *Proposed* (23 November 2026, `graph/group-these`; the roadmap's phase 3, "Group these" and a value the selected nodes
  share): **Group these and Ungroup, which never change the model; and a value several nodes share, edited once.** No
  change to the file: a group is the group it always was (C8), made by a command.
  - **Planned from this graph's own results** (the review's B1, at the directing session's word): what Group these may
    do depends on what fails (a group fails with a named node that does), so it is planned only from the results of
    exactly the graph it changes, every one (`Grouping.These` takes them, and refuses as `Waiting` without them). The
    app's command (`Grouping.RunAsync`) works that graph out first where the state's results aren't its own yet
    (straight after opening, or an edit), beside the store (`AppStore.Preview`, its cache shared), then plans, then makes
    that plan only on that same graph, planning again where it changed meanwhile. The store never holds or refuses
    anything for it. Before, a plan straight after opening took "no result" for "doesn't fail", and grouped a failing
    named node, every user of the group then failing with it.
  - **Group these** (`Grouping.These`, `Commands.GroupThese`): the selected nodes, siblings **side by side**, go into a new
    group in their place, as one undo step, the group selected alone and opened. It is named as a new group node is, the
    operation's stem and the first free number where it lives (`group1`), so the simple case needs nothing typed, and F2
    renames it. Nodes not side by side are **refused**, naming those between, never gathered: gathering would move nodes
    the maker didn't select, and a node between that one of them uses would have to be wrapped too; a drag already
    gathers them, where it can be seen.
  - **The rule for what refers to them, from outside the group.** A group's value is its named nodes, reached by a path,
    and its shape is its last node that makes one, which goes wherever a shape goes (C8). So: (1) **the group hands on its
    shape**: a plain reference to the node that is the group's shape, written where a group goes as its shape (an input
    of a solid, a sketch, a curve or a mesh, taking no group or value of any kind as it is; a selector's Of), becomes a
    reference to the group (`moved: shape group1`; `parts[1]` where the group is a List's item), so the rail still joins
    them; (2) **anything else reaches in by a path**: a reference to another of them, to the shape node anywhere else (an
    input of any value, a function's group input, a made-by step's maker), or a path into one, becomes a path by name
    (`group1.plate`, `group1.lid.body`), a node it needs a name for named as on demand (D1, `box1`) and said; (3)
    **inside, nothing changes**: they see each other and everything outside as before. Two exceptions to (1), going
    by the path, where the group isn't exactly its shape node: a shape that is, or may be, a list (a List, a group, a call
    whose result isn't known, as in a function's body), as a list's value through a group leaves out what is off in it
    otherwise; and **a reference held by a node that is off as it is grouped**. An off node hands its input on unchanged
    (D2, "Suppress": suppress is delete, and whatever uses it takes what is handed as its own input takes it), so given
    the group it would hand on the group, not its shape; by the path it hands on what it did. *Keep this exception:*
    making an off node hand a group on as its shape instead (review round 1's N5, withdrawn the same day) changed
    documents with no group made in them, a function's group input given a suppressed Move of a group failing and an
    if's From given a solid, and made suppress differ from delete. A node suppressed after grouping then hands on the
    group, as a delete would leave it. Four more exceptions were found by the sweep and are gone: each was the exported C#
    taking a group otherwise than the graph (C9). **Names given on the way** are free where the node lives and where its group lives, the two places a path
    and Ungroup see it in (the review's N4: `box1` given inside while `box1` was outside, which Ungroup then renamed).
    **Labels of unnamed nodes follow their place** ("node 2, nodes 1" where it was "node 2"): an export's body named for
    an unnamed node, and a message, say the new place; Group these says so where it wraps an unnamed node that makes a
    shape, and that naming it keeps one name. **The face on the bed** (`settings.print`, C29), the one setting of a
    document that names a node, follows the same rule where it can: picked on the group's shape node, it names the group;
    on any other node it keeps that node's id, as the file holds it (an id, never a path), and is followed through the
    group to it. The view's options name nodes by id, which grouping keeps, or bodies by what they are. A body is named
    for the node that made it through a group's items too, never for a step switched off (the review's suppressed
    cases: a 3MF's body was named for the suppressed Cut in a group, where it was the plate). A group that is the graph's
    result and shows one shape is exported as that shape, said as the result is ("The graph's result, node 1 (group1),
    is sketch, …"), where it was said as "What node 1 shows is sketches or curves": so an export says of a grouped part
    what it said of the part, but for the subject (review round 2). A later node using the last of
    them, one in the middle, two of them, and one used by another of them are each a test (`GroupTheseTests`).
  - **Refused, saying why, where the model would change:** a sketch's own nodes; one of the graph's parameters (only a
    top-level Number or Choice can be one, an argument of the exported method); the last node of a block whose owner
    gives its last node (an if's branch, a switch's case, a loop's body or condition, a function's body), or the last
    that hands anything on, where every node after them hands nothing on; nodes in a **List** where the List, or what
    holds it, is used whole or is what a block gives (in a List a group is **one item**, as one drawn there by hand is,
    so it holds n − k + 1 items: the owner's open question on Lists isn't settled here, and paths by number to its items
    are written again, `parts[3]` becoming `parts[2]`); a group holding them used as a whole, not as its shape; a node
    the group would hold by name, or its shape, that fails (a group fails with it, and so would everything using it);
    every shape among them off (the group would have no shape). **The graph's last node** among them is grouped like any
    other where it is the group's shape (as worked out, one off that hands something on included): the graph's result is
    then the group, which gives its shape to the view, every export and the exported C# alike (C9). Where the group's
    shape wouldn't be that node (a Number last, a reference image), it is refused. So is a group with no shape holding
    them that is the graph's result, as it gives its named nodes. Suppressed nodes among them stay suppressed, and are handed on as
    before. (*Changed* the same day, at the directing session's word: the graph's last node was asked about,
    `ask.group`, because the exported C# gave a group's named nodes where everything else gave its shape; the program
    was mended instead, and the question is gone.)
  - **Ungroup** (`Grouping.Ungroup`, `Commands.Ungroup`): one group's nodes let out into its place and the group taken
    away, as one undo step, the nodes let out selected. The inverse rule: a reference to the group where it goes as its
    shape becomes a reference to its shape node; a path into it, a reference to what it reaches. Refused, saying what
    uses it, where the group is used as a whole (an if's From, a function's group input, a path naming nothing in it),
    or as a shape it hasn't got, or whose node is off with nothing (the group gives an earlier one); where it is
    suppressed; and by the same block, List and last-node rules (the graph's last node let out where it is the group's
    shape, as the result is the same). The face on the bed picked on the group names the node its shape is found on now
    (the shape node, or, where that is off with nothing, the earlier shape the group gives), never the group taken away;
    where the group has no shape to find it on, Ungroup is refused, saying to choose the face again (review round 2). A
    name inside it that is taken outside it is given its
    next free number (`body2`) and said. **Group these, then Ungroup, gives the file back byte for byte**, but for a name
    given on the way, which Ungroup can't tell from the maker's and keeps.
  - **Kept by a sweep** (`GroupTheseSweepTests`): over every kept file (`SWARF_EXPORT_ALL=1`; every eighth without a
    thread otherwise, the threaded ones of the eighth with `SWARF_SLOW_SUITE=1`: C4),
    every run of one, two and three siblings and every whole block, in the graph, groups, lists, branches, loops and
    functions' bodies: each run grouped writes a file that reads back the same, leaves every node outside it giving what
    it gave and the graph's result the same shape, is ungrouped back to the file as it was, and its exported C# builds
    what the graph gives wherever the file's own export did. Every refusal is counted by its reason.
  - **A value several selected nodes share** (`Sharing`): a parameter every one of them has by the same name and kind (a
    number of one dimension, or a choice of the same options), that each uses as it is set and holds as a plain figure
    or choice, written in or left at its default: three Boxes' Height, a Box's and a Cylinder's. The inspector shows it
    once, its value where all hold the same by value (1 in and 25.4 mm are one, shown as the first holds it: the review's
    N6), else empty with *mixed*, no option current (so any choice, the parameter's default too, and any figure typed,
    one a node holds too, is written to all: the review's B3) and, beneath, what each holds ("Mixed: the 3
    selected hold 5 mm and 8 mm.", the box's help, C26); a figure typed or a choice chosen there is written to all in one
    undo step (`Sharing.Set`), refused whole where one hasn't it so. **Left out, on purpose:** a value worked out (a name,
    an expression, another node's result), which a figure written over would quietly take away, and an expression typed
    there, which would be worked out from where each is (said under the box); a choice driven by a Choice node or read
    from a table (a Hole's Size); vectors, planes, selections, files and text; a sketch's own geometry, written only
    through its drawing. Every other value is the primary's, as the inspector's header says.
  - **The keys** (*settled*, the owner's ruling of 24 November 2026): **Ctrl+G** (Cmd+G) groups, as in every drawing program and most CAD;
    **Ctrl+Shift+G** (Cmd+Shift+G) ungroups. Node keys (`Ui.IsNodeKey`), so a box being typed in keeps them. Free in the
    app on every platform; in the browsers Ctrl+G and Ctrl+Shift+G are find next and previous, which a page may take
    (as Ctrl+K already is). Reached too by the palette ("Group these", "Ungroup"), the row's menu (Ungroup only on a
    group) and the inspector's **Group n** with several selected; each the palette's one command (`Unavailable` from the
    plan itself, `Invoke`).
- *Changed* (the review of pull request F5, 20 November 2026): **a fill is not an edit, and the state can tell.**
  Giving a selector what it was owed (C14) replaces graphs in the state without being a command's edit: the shown
  graph, the saved one and each history step holding that selector, together, so `Dirty` is as it was and undo and
  redo keep the fill. Three additions make that sound. `AppState.Edits` counts the times a command has changed the
  graph, which a fill doesn't: whatever asks "was the document edited since?" (a drag about to drop its preview, a
  save whose dialogue was open) asks that, never whether the graph is the same object. `AppState.Selections` holds
  what each selector gave when the graph was last worked out, by where it is written, beside `Results`. And the
  store keeps a ledger of what each selector was paid, and a queue of graphs still owed an evaluation that no
  edit cancels, one for each graph that brought a new debt (C14); `AppStore.Idle` finishes when the run that shows
  results has finished and nothing queued is still waited for (one set aside, patience being out, isn't).
  What the last edit said (`Told`) is not touched by a fill; `Commands.Applies` reads a filled input as the same
  input.
- *Added* (pull request #175, 20 November 2026, as the session directing it asked): **whose keys are whose.** The
  app's shortcuts are handled at the window, before the focused control sees a key, so one rule (`Ui.KeysOf`) says
  which keys the focused control keeps. The keys that act on the selected node (Delete, a Mac's Backspace, cut, copy,
  paste, duplicate) are the node's only where the focus is about the node (the graph, the view, a row of the problems
  list, each marked `Ui.AboutTheNode`), nowhere, or on a plain push button (exactly a `Button`), which holds nothing to
  delete or copy. On any other control, anywhere in the window, they are that control's and the node is left alone:
  a text box, selectable text, a checkbox, a radio button, a toggle, a combo box and its open list, a slider, and any
  kind added later, as the rule is by kind and fails safe (an unknown kind keeps its keys). Enter and Space press a
  focused button, so they rename the node and open the palette only where the focus is about the node. Sketch mode's
  Delete and Backspace go to the sketch under the same rule, never to the node.
- *Settled* (21 November 2026, by the session directing "Closing the gap", and reported to the owner; *proposed* with
  editing a sketch in the view, 20 November 2026, and revised after its review the same day): **sketch mode's typing in
  the view goes into a text box of its own.** A dimension's value typed
  over, or a size typed while a shape is drawn, goes into a real text box of the app's (`ModelView.EntryText`), out of
  sight in sketch mode's bar, which the viewer draws where it belongs (C17's entry box). So `Ui.KeysOf` rules it as any
  text box: it keeps every key a text box has a use for (the arrows, Home, End, Shift, Delete forwards, Backspace,
  paste, select all, the keyboard's own text input), and the window's chords it has no use for still act (Save, the
  palette, F1). The window's handler takes only the few the box doesn't (`ModelView.EntryKey`): **Enter** keeps what's
  typed, **Esc** leaves it, **Tab** keeps a rectangle's width for its height, Backspace in an empty height goes back to
  the width, and the platform's **undo** and **redo** close the box first, then undo or redo. The focus going anywhere
  else closes the box, applying nothing, and the bar says nothing was changed if anything was typed; where a press on
  the view took the focus, that notice outlasts the click the press begins (`SketchSaid.OutlastsClick`), the commonest
  way out of the box. A press on the box as it's drawn is the box's: it stays open, its caret put where it was pressed
  (`ViewerSession.EntryPressed`). Where the view has
  the keys, a figure or a decimal point starts a size (`ModelView.SketchKey`), so the tools' letters still choose tools
  until one is typed; its text, if it follows into the box, isn't typed twice. **Enter** with one dimension selected
  opens it (only where the focus is about the node, as Enter's other uses are). **Esc** steps back through the box, a
  refusal the bar says (dismissed, so it's been seen), a typed size, then as before; a passing notice in the bar goes
  with whichever step comes next, never costing a press of its own. **Alt** held infers nothing; the preview reads it
  from the pointer's own events, as the click does (`ViewerSession.PointerKeys`), a key's press or release changing it
  until the pointer next moves, and the window losing the focus lets go of it (Alt+Tab's release is never seen).
- *Settled* (21 November 2026, by the session directing "Closing the gap", and reported to the owner; *proposed* with
  the second fix round of editing a sketch in the view, 20 November 2026): **what sketch mode takes away waits in the
  banner.** A constraint taken away because one the maker chose holds what it held is said in the bar,
  which a click clears, and also handed to the banner (`SketchSaid.Taken`, which `MainView` reads as the state changes),
  where it waits, as a failure does, until the maker dismisses it, named by what it held, with a button that puts it back
  (`SketchCommands.PutBack`, pure, one undo step; what it did said in its place). The banner, not the bar, as it's the
  app's one means of making a message wait (main's queue), and it outlasts sketch mode.
- *Settled* (21 November 2026, by the session directing "Closing the gap", and reported to the owner; *proposed* with
  the same round): **a press on the view takes the keyboard's focus** to the view, away from any text box, in both
  heads: the session tells the host of every press (`ViewerSession.Pressed`), as the browser's press reaches only the
  viewer's canvas, and the browser's viewer is focusable as the desktop's is. This mends the known fault that a click on
  the view in the browser left the keys with a box elsewhere. What can't be checked without a real browser is whether
  Chrome, Firefox and Safari then send the keys to Avalonia as the headless platform does.
- *Settled* (21 November 2026, by the session directing "Closing the gap", and reported to the owner; *proposed* with
  the sketch tools every rival has, 20 November 2026): **sketch mode's tool keys are one table**
  (`ModelView.SketchTools`: the bar, the keys and the palette read it, and the keys page's check finds its keys): a
  tool's first letter, else a letter in its name, and a second way to draw a shape is its letter with Shift (Shift+R a
  centre rectangle, Shift+A a three-point arc); E fillet, I mirror (I's isolate has nothing to do in a sketch, as A's
  show-all and L's list hadn't), X trim (each of trim's own letters was taken), D extend. They're handled with the sizes
  typed while drawing (`ModelView.SketchKey`), so a letter is never a tool while a size is typed. + and − step a
  polygon's sides before its centre is placed; − starts a point's X before a drawing tool's first point (piece D). M is still the measure tool's in sketch mode.
  *Changed* (*settled*, owner, 1 December 2026, the keys and navigation entry below): the table stays one table, but as
  rows of `KeyTable` in the sketching context, so every letter can be changed; and the letters of Swarf's own keys are
  chosen by what other programs commonly use, this first-letter rule now the fallback where none of them binds a tool.
  *Done* (keys step 1, 1 December 2026): the letters are rows of `KeyTable` in the sketching context (`SwarfKeys`), changed and turned off as any key; the common core's moves of them came with the keys step 2 (2 December 2026, below the key sets).
  *Settled* (the owner's ruling of 24 November 2026; *proposed* 22 November 2026, with ellipses and splines): **Shift+C
  for Ellipse and Shift+L for Spline**, by
  that rule's second clause (every letter of each name is taken: E Fillet, L Line, I Mirror, P Point, S Select, N Model
  edge): an ellipse is a second way to draw a round shape, a spline a second way to draw a chain clicked point by point.
  **Enter** finishes a spline being drawn (before what Enter does with one dimension selected; a double-click, or a click
  on the last point again, does the same).
- *Settled* (21 November 2026, by the session directing "Closing the gap", and reported to the owner; *proposed* with
  the fix round of the sketch tools, 20 November 2026): **sketch mode is kept true of the graph it's shown with.** What
  it holds by Kerf's ids (a tool's choice and clicks, the selection, the
  dimension being typed over) refers to one graph, so whatever replaces the graph under it checks it against the new one
  in the same step (`SketchCommands.Kept`, from `Commands.Edit`, `Undo`, `Redo` and `Reloaded`): what has gone is
  dropped, and a tool that loses its work starts again, saying so (C20). The state never holds a sketch mode that
  names what its graph hasn't got.
- *Changed* (21 November 2026, fixing whose keys are whose; *proposed*, and *settled* the same day, by the session
  directing "Closing the gap", and reported to the owner): **a key is first the focused control's, if it has a use for
  it, and one rule in one place says so** (`Ui.Keeps`, reading `Ui.Kinds`, the one table of what each kind of control
  keeps, which the guide's keys page prints). The rule of pull request #175 covered only Delete, a Mac's Backspace, cut,
  copy, paste and duplicate; every other key the window handles was guarded, if at all, by "is a text box focused"
  (`Ui.Typing`) or not at all, so a slider's and a closed combo box's arrows moved the graph's selection (the control
  never saw them, as the window's handler runs on the tunnel phase and marked them handled), F2 on a checkbox, a slider
  or a combo box began naming the node and took the focus away, and the problems list had an exception of its own in
  `MainView`. The window still handles its keys before the focused control (a text box's letters come as text, after
  their key, so a shortcut can't wait to see whether the control took it), but asks the rule first, once, for every key:
  - **The node's keys** are those that act on the selected node or move which node is selected: Delete and Backspace,
    cut, copy, paste and duplicate (as before), and now also **the arrows** (with any keys held: select, expand,
    collapse, move), **F2** and **Enter** (naming the node, keeping a choice's rule, opening a dimension). They act only
    where the focus is about the node (the graph, the view, a row of the problems list), nowhere, or on a plain push
    button (Enter and Space excepted, which press it); on any other control they are that control's, used or not.
  - **Every other key** (the view's letters and figures, Space for the palette, Esc, undo, F8) travels on to the
    window's shortcuts unless the focused control uses it: Enter and Space press a button, tick a checkbox, a radio
    button or a toggle, or open a combo box; the arrows, Home, End, Page Up and Page Down move a slider, a list or a
    combo box; Esc closes an open combo box's list or a list; letters and figures find a choice in a combo box or a
    list; and a box being typed in (or any kind the rule doesn't know, as it fails safe) keeps every key but the
    window's chords, Ctrl+K, Ctrl+N, Ctrl+O, Ctrl+S, Ctrl+Shift+S and F1. A control about the node says what it uses
    when it is marked (`Ui.AboutTheNode(KeyUse)`): a problems row the arrows, Enter, Space and Esc.
  - Changed by it: Space opens the palette from wherever the focused control has no use for it (a slider, selectable
    text), not only from the graph and the view; F2 and the arrows act only where the node's keys do.
  - **Esc's owners, in order:** a drag in the graph (wherever the focus is, as the pointer is held in it); the box sketch
    mode's typing goes into; the focused control, if it uses Esc (a text box, an open combo box's list, a problems
    row, the palette's search); the list of what's under the pointer; choosing (cancel); sketch mode (step back); the
    view's picks, then its focus. **Enter's:** the sketch's typing box; the focused control (a box keeps what's typed, a
    button presses, a combo box opens or chooses, a problems row chooses, the palette runs); then, only where the node's
    keys act, choosing (keep the rule), a selected dimension in sketch mode (open it), naming the node. A banner's
    buttons are plain push buttons: Esc on one is the window's, and no banner takes Esc for itself (changed below: the
    banner is Esc's first owner).
  - **Deleting in sketch mode asks as deleting in the graph does** (D2): what goes (what's selected in the sketch, an
    entity with the constraints and dimensions on it; or, with nothing selected there, the sketch's own Number or
    Calculate selected in the graph) is worked out as one delete before it is done (`SketchCommands.DeletionOf`, each
    node through `Deleting.Plan`, the last first), and where anything else uses it (a Number a dimension takes, a named
    dimension another dimension or a node after the sketch uses) the app asks with the same question and the same
    "Don't ask again" (`AskThenApplyAsync`); unasked, what it changed is said after. What used it is left missing, never
    referring to nothing: until now such a delete was refused by the store as a fault in Swarf, and a Number selected
    in the graph in sketch mode wasn't deleted at all, with nothing said. With nothing to delete, the bar says so.
  - *Changed* (the review of the fix, 21 November 2026, decided by the session directing it; *proposed* for the owner,
    and *settled* the same day, by the session directing "Closing the gap", and reported to the owner): **nothing in a
    banner gives the node its keys.** A question, a fault, a message, what an edit changed, the recovery and the
    assistants' panels are banners (`Ui.Banner`): there the node's keys do nothing to the node, the buttons keep Enter
    and Space, and the arrows move the focus among the banner's own controls (XY focus, as the toolkit does). Which
    buttons give the node its keys is said by where they are, in the one table (`Ui.Kinds`): a plain push button
    anywhere but a banner (the toolbar's, a panel's, the inspector's) does, as a click leaves the focus there; one in a
    banner doesn't. A pane's divider is a kind of its own: it keeps the arrows, and a drag gives the focus back to where
    it was. A number box's spinner and step buttons are the box's. A test walks every view the app shows and fails on a
    control that can take the focus and is of no kind the table names, so the unknown kind's rule (keep every key but
    the window's chords) is a last resort no one meets.
  - **Esc answers a question Cancel**, its safe answer, wherever the focus is, before any other owner of Esc (an
    offer, Later; the file changed on disk, Keep mine); with the focus in the banner, Esc dismisses a message or a fault.
    A second Esc goes on to the next owner. So Esc's order is now: the banner; a drag; the sketch's typing box; the
    focused control; the list under the pointer; choosing; sketch mode; the picks, then focus. A question about the
    document's graph is answered so wherever the focus is; any other question (an offer, a missing recent file) only
    with the focus in the banner.
  - **A question about the document waiting is kept true** (the second review, 21 November 2026, decided by the
    session directing it; it replaces a hold, proposed and withdrawn the same day, under which the store refused every
    edit while a question waited: actions that do part of their work outside the store, an open, a new document, a
    cut, a value committed as the focus left, were refused half-way, and one saved the old graph over the file the
    maker had opened; a store can refuse only the last step of an action). Nothing is refused because a question
    waits. Whenever the graph or the document changes while one waits, by the maker from anywhere, an assistant, a
    reload or an undo, the question is worked out again at once, where it lives (the main view's banner, listening to
    the store's change; `KeepQuestionsTrue`): the same words, it stays; other words, it is taken down and asked anew
    with them; no longer applying (what it would remove is gone, nothing uses it now so it needs no question, the
    document it was about isn't open), it is withdrawn, answered Cancel, and the banner says so in one line
    ("Withdrawn: \"Delete block? …\" …"). A click on the buttons of words taken down finds the question answered and
    counts for nothing, and the delete or move is made only as the words the maker answered said (worked out again
    when answered, as before). A flow that asks a question of its own (a delete, a move, discarding changes for New,
    Open, an example or the showcase) withdraws one still waiting first, said, before it touches anything. Closing the
    window is the exception, as settled with the banner's queue: its question is shown at once and the one it displaces
    waits to be answered after it (kept true meanwhile). A question not about the document's graph (an offer, a missing
    recent file) is left alone.
    *Changed* (the third check, 21 November 2026): once a question has been asked, its action is made only on a yes to
    words that were showing: where its words went stale and the graph then needs no question (several edits in one turn,
    as an assistant makes), it is withdrawn, never made. The discard and close questions are kept true of the document's
    being saved too: saved while one waits, the flow goes ahead as it does for a saved document (New makes the new graph,
    the window closes), as nothing can be lost by it and it is what the maker asked for. A withdrawal's line is shown when
    it happens, in front of a message that waits, and let go when the next thing is said or asked: one at a time, never
    queued behind a later question (where a question is showing, it isn't hidden by the line). The bodies list's eyes
    are about the view, not the node (`Ui.ViewOnly`): the node's keys do nothing there.
  - **A sketch's node is called one way, wherever it's said** (`SketchNodes.Called`, which `Tree.Label` and the
    sketch's own problems use): by its name; an unnamed shape as its drawing writes it; a dimension by what it measures
    ("the length of left", "the distance between a and b"); a constraint by what it holds ("the horizontal constraint on
    bottom"); never by its place in the tree ("node 1, nodes 16"). Deleting in sketch mode says what the maker selected
    and what goes with it: "Delete bottom (the line the point bottom.end is on), with the 5 constraints and dimensions on
    it?", a point taking its line or curve as it did before this fix. The palette's delete in sketch mode is the key's
    ("Delete what's selected in the sketch"), and `SketchCommands.Remove`, which nothing but tests called, is gone.
- *Settled* (21 November 2026, by the session directing "Closing the gap", and reported to the owner; *proposed* the
  same day, with the rest of the model behind the selected node, C17): **G shows or hides the rest of the model** in the
  view, as **Model** in the view's bar does: a palette command with its key, like Q's focus, handled with the view's
  other letters (`MainView`'s key table). G was free in the view; in sketch mode it is the Polygon tool's, as every
  letter there is a tool's first. **A** (Show all) now shows hidden bodies again too.
  *Changed* (*settled*, owner, 1 December 2026, E3 as amended the same day, C17): **Shift+G** toggles the rest of the model between Ghosted and Hidden in every mode, and **G** does too outside sketch mode (in sketch mode G is the Polygon tool; owner, 1 December 2026).
- *Proposed* (21 November 2026, the roadmap's phase 2, "double-click to enter"; `view/into-a-sketch-and-small-faults`):
  **what a double-click does, everywhere,** one meaning to each place, none taken from what had one:

  | Where | What a double-click does |
  |---|---|
  | A sketch's lines or region, where the view shows the sketch (selected, the nearest above, or among several) | *New:* sketch mode on that sketch, as **Draw in the view** does, with the point or line under the pointer selected in it (`SketchCommands.EnterAt`); inside its region, nothing selected. Before, its region was faced, and an open curve did nothing |
  | A solid's face or edge, one made from a sketch included | Faces the surface (C17), as before. Kept: it is the view's settled meaning, and a newcomer reaches what made a solid by its node in the graph, or by made-by (C14) |
  | The ghosted rest of the model, or the model behind a sketch | Nothing: neither can be picked, so the double-click finds what is under it, if anything (C17) |
  | Empty space | Nothing |
  | A node's name in the graph | Names it, in its row, as before |
  | The rest of a sketch's row, or one of its nodes' rows | *New:* sketch mode on that sketch, that node selected in it. In sketch mode on it already, a click as any |
  | The rest of any other row | Selects it, as one click does |
  | While choosing in the view | Each click its own (a second on a pick takes it away), as before |
  | In sketch mode: a dimension's value | Opens it to type over, as before |
  | In sketch mode: its geometry, or the model behind while drawing | Two clicks of the tool's, as before |
  | In sketch mode, Model edge chosen, on the model behind | *Changed:* each click its own, as choosing's (the second says the edge is a model edge already), never turning the view away from the sketch |
  | A text box | Its own (selects a word), as before |

  Leaving is as it was: **Finish**, or **Esc** until out. A sketch made some other way than drawn (an Offset's
  result) isn't a Sketch to draw in, and its face is faced. Where a solid's face lies under a sketch's region and both
  are shown, the nearest thing under the pointer decides, a line before a face: inside the region the solid's face wins
  and is faced, and on the sketch's line, sketch mode is entered. **The second click of a double-click is the
  double-click's** (the review, 21 November 2026): a press near a plain click on the model or the drawing plane, within
  the double-click's time, is never the picks' toolbar's, though the toolbar has appeared under it since the first click
  (it shows beside what that click picked), so a double-click never adds a node by accident; any other press on the
  toolbar presses it at once (`ViewerSession.SecondOfDouble`). Judging the press first was chosen over a toolbar that
  waits (which would feel dead to a deliberate click) and over placing it away from the click (a picked face's centre
  can be anywhere).
- *Proposed* (22 November 2026, the roadmap's phase 3, "reaching things from where you are";
  `view/reaching-things-from-where-you-are`); **its keys and navigation presets *settled*** (owner, 1 December 2026, D1,
  with the changes the keys and navigation entry after this one makes): **one command, many ways in; a menu where a
  maker points; the maker's own keys; navigation presets.** No change to the file: keys, presets and menus are the
  machine's preferences.
  - **A command's one shape.** A palette item (`PaletteItem`) is the command: its title, its key, whether it can be done
    now and why not (`Unavailable`, worked out with the item from the state it was made for), and its run; `Invoke` does
    it or says why not. The palette, every menu entry and the maker's keys call `Invoke`, so a command's reason is the
    same everywhere: shown greyed in the palette with "Not now:" and its reason under the list, disabled in a menu with
    the reason as its help, and said (a warning in the banner) when chosen anyway. A command on the selected node with
    nothing selected says "Nothing is selected to …: select a node first."; a splice with several selected says, in the
    move's own words, to select one. What can be done after a pick is declared once (`PickActions.For`), and the picks'
    panel, the toolbar beside the picks and the view's menu all read it, so an action added there (a later lane's Mirror
    about it and Plane between them, from the patterns lane, are declared there) appears in all three without any of them naming it. *Changed* (keys step 1, 1 December 2026): the window's key switch is gone and every key is a row of the table below. Before, the window's key switch still ran
    the built-in keys as it always did (no key a maker presses today does anything else); the table below decides only
    what the maker changed and the keys Swarf adds here (below).
  - **The menu** (a real `ContextMenu`: named for what it is about, "Menu for fillet1", "Menu for the 3 nodes selected",
    "Menu for what's picked"; each item named in the palette's words, its key at the right in the palette's words and as
    its accelerator key, never in its name; disabled with why as its help; opened and closed by the platform's own menu,
    so assistive technology hears it there and the announcer says nothing; the focus given back where it was when it
    closes). Every entry is a palette command found by its key, or a pick's action:

    | Where | Holds |
    |---|---|
    | A node's row (selected first if it isn't; one of several selected keeps them all) | Name the node (F2); Draw the selected sketch in the view, for a sketch or a node in one; Duplicate; Suppress or Unsuppress, whichever applies; Group these, and Ungroup on a group (23 November 2026); Copy, Cut, Paste; Move, a submenu of every move, alone and spliced (Alt, Ctrl+Shift, Alt+Shift with the arrows); Show the problem on the model; Open the guide; Delete. With several selected, what C15's table above says: all, the primary, or a splice disabled saying to select one |
    | A face or an edge in the view (picked alone first unless it is picked already) | The pick's actions: Fillet, Chamfer, Sweep along; Extrude, Thicken, **Sketch here** and **Hole here** for one flat face, Shell, Draft; Selector node; Use for …; Select similar; Clear. Then Pin the measurement, Section box round the picks, Isolate the picked faces |
    | A vertex, or picks no rule takes | Hole here, disabled, saying to click the face; Pin the measurement; Clear |
    | Empty space, or anything while choosing or with several shapes shown | Fit, Previous and Next view; Orthographic or perspective, Hidden edges, The rest of the model, Show all; the sections |
    | Sketch mode: an entity, a point, a constraint, a dimension (selected first, as a click with Select would) | What fits it, as the toolbar beside it offers (the palette's Constrain and Dimension commands, and Construction); with something selected, the tools that copy it, Mirror, Pattern in a line (Shift+I), Pattern round a circle and Offset (24 November 2026); Change the dimension's value; Delete what's selected in the sketch |
    | A problem's row (chosen first) | Its node's menu |
    | A body's eye | Hide or Show the body (the eye's own command); Show all faces and shapes |

    **Opened by** a right-click, on release, never on the press; or, on a Mac, Ctrl with the main button, the platform's
    right-click (Avalonia.Native gives it as a left press with Control held, so Swarf reads it: in the view as
    `Modifiers.Menu`, in the app's controls by `MenuClicks`). So on a Mac **Cmd+click** adds a node to the selection or takes
    it out (as before) and **Ctrl+click opens the menu** (it was the same as Cmd+click); elsewhere Ctrl+click is unchanged.
    *Settled*, as every key here, by the owner's ruling of 24 November 2026. **The Menu key and Shift+F10** open the menu of what has the focus (the graph's selected node, the view's picks or the
    view's own, a problem's row, a body's eye); a box being typed in keeps Shift+F10 for itself (`Ui.Keeps`). An open menu
    is a kind of its own in the table of whose keys are whose (its arrows, Enter, Space, Esc and letters are its own).
    **No holds at the store:** the menu is view state; any change to the graph, the selection, the picks, sketch mode's
    selection or choosing (an assistant's edit, a reload, an undo) closes it, so it never acts on something gone or other
    than it showed. **In the browser**, where the view's canvas covers anything drawn over it (C17), the menu's entries are
    offered in the palette instead (`MainView.MenusInPalette`); the page's own context menu was already suppressed over the
    view's canvas, and Avalonia's canvas draws no page menu of its own.
  - **Sketch here and Hole here** (one flat face of a solid picked, or from its menu; Shift+S and Shift+H do the same, as
    Sketch and Hole with one flat face picked). *Sketch here* is what "Sketch on it" was (D11), renamed to its short way
    beside **Hole here**, and offered on the toolbar beside the picks too. *Hole here* is one edit and one undo step: a
    sketch on the face holding one point, and a Hole after it drilling the solid at that sketch's points, selected, its
    Size chooser opened (whatever kinds a Hole has). **The point** is the click (the last click on that face, kept by the
    view as view state; the face's centre when the face was picked without a click, a box or an assistant) dropped onto
    the face's plane, then **snapped** to the nearer of the face's centre and a round edge's centre within 12 pixels on
    screen, a round edge's first where both are as near, **only where it lies on the face clear of its edges** (where a
    Hole can drill: a hole's own rim, whose centre is in the hole, is never snapped to). **What it is held to is a rule,
    and said:** the face's centre by a `plane.of-face` with its origin at the face's centre, the point held to the
    sketch's origin, so it follows the face's centre; a round edge's centre by a model edge of the sketch (F11b), the
    point held to its centre, so it follows the edge; otherwise **fixed where it was clicked** (`fix`) on the face's plane,
    measured from the model's origin dropped onto it, so it stays put as the face grows. The menu entry and the panel's
    button say which before anything is made ("Hole here, at the face's centre", "…, where you clicked"), and what it is
    held to is said once it is made. *Decided against the brief:* an edge's middle is not snapped to, as a hole centred on
    the face's edge is half off the part and a Hole refuses a point on an edge between faces ("which way to drill isn't
    clear"), so the snap could only make a node that fails. Holes at several points stay as before: points drawn in a
    sketch on the face, and a Hole after it; a vertex picked says so.
  - **The keys' layers, and what can't be bound** (`KeyTable`, the one table: the built-in defaults, each command's own
    shortcut as the palette declares it and the few Swarf adds below, with the maker's changes laid over them, kept in the
    preferences as `keys`). (1) **Fixed keys**, never given to a command or taken from one: Esc, Tab, Enter, Space, the
    arrows with any keys held, Home, End, Page Up and Down, Delete and Backspace, F1, F2, the Menu key and Shift+F10, F10,
    F11, F12, Alt+F4, a text box's editing chords (Ctrl+Z, Ctrl+Y, Ctrl+C, Ctrl+X, Ctrl+V, Ctrl+A), the window's (Ctrl+K,
    Ctrl+N, Ctrl+O, Ctrl+S, Ctrl+Shift+S), the system's and the browsers' (Ctrl+Q, Ctrl+W, Ctrl+H, Ctrl+M, Ctrl+P,
    Ctrl+T, Ctrl+R, Ctrl+L, Ctrl+1 to 9, Ctrl+Space), and + and − (a polygon's sides). (2) **Command keys**: any palette
    command may have one key; a bare letter or figure, or Shift with one, acts only where the focus rule already lets
    letters through (never in a box being typed in, `Ui.Keeps`), and a node key acts only where the node's keys do. (3)
    **Sketch mode's tools' letters** are taken first in sketch mode, a layer of their own: a command given such a key
    still has it outside sketch mode, and the keys page says so when it is given. **A clash** is never last-wins: giving a
    key another command has asks first ("Shift+E is Extrude's now. Give it to this command (and Extrude has no key), or
    keep it where it is?"); a key that can't be bound is refused, saying why. A default moved to another key does nothing
    (it isn't its old command's any more). **Wrong is loud:** keys that can't be read (a line that isn't a command and a
    key, a key Swarf doesn't know or won't bind, two commands given one key) are all set aside, Swarf's own used, and that
    said; a key kept for a command Swarf hasn't got (renamed, or gone) is said at start and listed on the keys page with
    Forget. The palette, the menus, the tooltips and the keys page show the maker's keys; the guide's keys page shows
    Swarf's own and says how to change them. The keys page is **Keys and navigation…** in the palette, in the sidebar as
    the welcome is: search a command, Change and press the new key (Esc leaves it), Put back one or every key.
  - **Default keys Swarf adds** (*settled*, the owner's ruling of 24 November 2026; *proposed* 22 November 2026;
    `KeyTable.Added`): **Shift+S** Sketch, **Shift+E** Extrude, **Shift+F** Fillet, **Shift+H** Hole, **Shift+V** Move:
    Shift and the operation's first letter (Move's is V, the move tool's key in drawing programs, as M pins a measurement
    and Shift+M clears them). No platform, browser or screen reader takes Shift with a letter (it is a capital, which a
    box being typed in keeps); sketch mode's tools take Shift only with L, R, C and A, and none of these operations is
    offered there; the view's bare letters are unchanged. **Shift+I** is sketch mode's **Pattern in a line** (the
    palette's "Sketch: Pattern in a line", C20), a second way to copy beside Mirror's I: a command key like the five, so
    it is in the palette and the keys page and can be changed, not one of the tools' fixed letters; sketch mode's letters
    don't take it, so it reaches the command there, and outside sketch mode it opens the selected sketch (or the nearest
    above) and chooses the tool, as the palette's entry does. Nothing else has Shift+I: not the view (I alone isolates
    the picked faces), not sketch mode, not a fixed key, not a browser (Ctrl+Shift+I, the developer tools, keeps Ctrl).
  - *Done* (keys step 1, 1 December 2026; was *to change*, owner, 1 December 2026, the keys and navigation entry below): the window's key switch and sketch mode's
    letters go into this one table; the one list of fixed keys becomes a table of head and context (D6); a command may
    have several keys (D1); Swarf's own and the maker's own get a layer between them, the chosen **Keys as in…** set
    (D1, D8); and Space stops being fixed in the view, where Swarf's own keeps it for the palette and a set may take it.
  - **Navigation presets** (`Navigation`, C17), the maker's choice on the keys page, kept as `view.navigation`; today's is
    the default and unchanged. A left drag orbits and Shift+left drag boxes in every preset, so nothing is taken away
    (*done*, keys step 3, 2 December 2026, D3 and D5 below: Swarf's own is right drag orbits and left drag boxes,
    the presets are **Navigation as in…** six programs, and the SOLIDWORKS preset's Shift+middle zooms; this table and
    the scroll that pans are history):

    | Preset | Orbit | Pan |
    |---|---|---|
    | Left drag orbits; right or middle drag pans (Swarf's own, the default) | Left | Right, middle |
    | Middle drag orbits; Shift+middle drag pans (as in Blender) | Middle, left | Shift+middle, right |
    | Middle drag orbits; Ctrl+middle drag pans (as in SOLIDWORKS) | Middle, left | Ctrl+middle, right |
    | Shift+middle drag orbits; middle drag pans (as in Fusion) | Shift+middle, left | Middle, right |
    | Right drag orbits; middle drag pans (as in Onshape) | Right, left | Middle |

    With it: the wheel zooming the other way (`view.zoom-reversed`), towards the pointer or the view's middle
    (`view.zoom-to-pointer`), and a scroll that pans (`view.scroll-pans`, for a touchpad: two fingers pan, and a pinch, or
    Ctrl with the scroll, zooms). That last is a choice, not a guess, as Avalonia doesn't say whether a scroll came from a
    wheel or a touchpad, and a mouse's wheel then pans too. A preset that can't be read is said, and Swarf's own used.
    **A right-click is a click by distance, not time:** let go within the click's slop (4 pixels) of where it went down,
    however long it was held, it opens the menu; moved past the slop at any point, it is a drag (a pan, or an orbit in a
    preset that orbits with the right button) and never opens the menu. Time doesn't count, as a slow, still click is a
    click for the left button too, and a long press there is the list of what's under the pointer.
  - *Changed* (the review's follow-ups, 22 November 2026, *proposed*): **a reason is the command's own, and every way in
    says it.** A command's `Unavailable` asks the command itself what it would refuse for the selection now (`Asks`: the
    suppress's "Only a whole step of the model can be suppressed…" for a sketch's own line, the duplicate's "not side by
    side", a move's "already at the top"), never a restatement. **The built-in keys go through the palette's item too**
    (`MainView.Through`): F2, Delete (and a Mac's Backspace), Ctrl+D, Ctrl+E, Ctrl+C and Ctrl+X, and the move keys with
    nothing selected, say the item's reason once, as a notice, the focus left where it is, where they did nothing in
    silence; with a node selected the move keys still say a move's own refusal as they did (the same words, as a warning).
    In sketch mode Ctrl+C, Ctrl+X, Ctrl+D, Ctrl+E and F2 stay off as the keys page says, so no existing key test changed.
    **Ctrl+E is one toggle**, "Suppress or switch back on" (the key's own command), whose two states are "Suppress the
    node" and "Unsuppress the node" (`KeyTable.Follows`): they show its key, moving it moves both, and the keys page lists
    it once; a test holds every other default key to one command. **In sketch mode** an operation, a function's call,
    Sketch here and Hole here are unavailable, saying to finish or leave the sketch first, from the palette, the menu and
    the keys alike (a change: the base's palette added them beside the sketch being drawn, the selection leaving it, and
    a capital letter would now do that by accident); a sketch's own kinds of node and the starters, drawn into the open
    sketch, are as before. **A right-click on the app's own controls** (a row, an eye, a problem) is a click by the view's
    one rule (`ViewerSession.StillAClick`, in device-independent pixels): let go over the same control, never having
    moved past the slop. **A closed menu's items do nothing**, whatever raises them. Faces picked that aren't one flat
    face show Hole here disabled, saying to pick one; a mesh's triangles show Fillet, Chamfer, Extrude and Hole here
    disabled, saying a mesh has no faces or edges to work on and Mesh to solid makes one. In the `keys` preference a key
    taken away is written `none`, and an empty key is a slip, said with the rest.
  - **Pinch and two-finger scroll**: a pinch zooms about the fingers (a Mac's touchpad magnifying, Avalonia.Native's
    `PointerTouchPadGestureMagnify`; a touch screen's two fingers, Avalonia's `PinchGestureRecognizer`), as the wheel does,
    each run of them one step back; a Mac's rotation gesture is left alone, as the view turns like a turntable and never
    rolls (vision.md) (*changed*, owner, 1 December 2026, the roll ruling below: it rolls the view, done in keys step 3); Windows' precision touchpads and the browsers send a pinch as Ctrl with the wheel, which zooms as
    the wheel always has. Two fingers scrolling arrive as the wheel on every platform, and zoom, unless the maker has a
    trackpad (keys step 3: they orbit; the scroll that panned is gone). *Not tried on real devices* (none here): every gesture is tested by raising its event headlessly.
- *Settled* (owner, 1 December 2026, decisions D1 to D10 on the report on other CAD programs' keys and mice, kept
  outside the repository as `reports/CAD shortcut and navigation schemes.md`; the keys and presets of the entry above
  were *proposed* on 22 November 2026): **keys and navigation: Swarf's own, as in another program, and your own.** Swarf
  is unreleased, so **Swarf's own keys and mouse are the bindings most common across other CAD programs**, changed where
  their users commonly complain (which way the wheel zooms, for one). A program's habits are then a layer that changes
  only the keys where that program differs. Keys and navigation are the machine's preferences, never the file's, so
  nothing here changes what a model gives.
  - **Three layers** (D1). Keys: **Swarf's own** (the common core, below); then, if the maker chooses one, **Keys as
    in…** a program, a key set that changes only the keys where that program differs from Swarf's own; then **your own
    keys** on top. Navigation likewise: Swarf's own; then, if chosen, **Navigation as in…** a program; then the maker's
    own adjustments (the wheel's direction, zooming to the pointer, the trackpad). The report had a set replace Swarf's
    whole table, as Swarf's letters then clashed with every likely set; the ruling makes Swarf's own the common keys
    instead, so a set is small.
  - **Every key goes through the one table** (D1), Swarf's own defaults included: the window's hard-coded key switch,
    the keys the palette declares and sketch mode's letters (`SketchTools`) all become rows of `KeyTable`, so every key
    a maker presses can be changed, shown and checked in one place.
  - **Contexts** (D1). A key belongs to **everywhere**, **the 3D view**, **sketching** or **a text box**. The same key may
    mean one thing in the view and another in a sketch; a clash is looked for within a context and against everywhere.
    **A single letter or figure, alone or with Shift, acts only while the view or the sketch has the focus**, as WCAG 2.1
    success criterion 2.1.4 asks of a one-character key, and **one setting turns them all off** at once (**Single-letter
    keys**, on by default), keys with Ctrl or Alt still working. The focus rule (`Ui.Keeps`, the node's keys) still
    comes first: a context is where a key is looked up after the focused control has kept what it uses.
  - **Several keys per command** (D1): Swarf's own Extrude is E and Shift+E (below); the keys page shows and changes each.
  - **Stable command ids** (D1): a key is kept against a command's id, never its words. An operation's id (`op.extrude`)
    is one already; every other command a key can reach gets one, so a palette title can be reworded without losing a
    key, and a test fails if a set names a command Swarf hasn't got.
  - **How Swarf's own defaults are chosen** (D1): the binding most common among the programs studied, weighted towards
    Fusion, Onshape, FreeCAD, SOLIDWORKS, Tinkercad and Shapr3D, changed where their users commonly complain, **each
    default's reason recorded beside it** (the table below). Swarf's commands that no program has keep the key they have
    today where it is free. For defaults this replaces the rule that a sketch tool takes its first letter (21 November
    2026), which stays as the fallback where no program studied binds a command.
  - **What a maker reads** (D2). The keys page offers **Keys as in…** (Swarf's own, the default; Fusion; Onshape;
    SOLIDWORKS; FreeCAD) and **Navigation as in…** (the presets below), in place of bare preset names, each with one line
    in Swarf's own words on what it does. Each key on the page says where it comes from: **Swarf's own**, **the set**
    ("as in Fusion") or **your own**. Other programs' names are plain text, never a logo. The keys page and the guide
    carry one line: "Fusion, Onshape, SOLIDWORKS, FreeCAD and the other programs named here are trademarks of their
    owners; Swarf isn't connected with them." No vendor's text is copied: Swarf maps the same keys and says what they
    do in its own words. Nothing claims Swarf is compatible with another program beyond its keys and its mouse. The
    glossary has the words.
  - **The presets before 1.0** (D3), **Navigation as in…**:

    | Navigation as in… | Orbit | Pan | Zoom by drag | Change from today |
    |---|---|---|---|---|
    | Swarf's own (D5) | Right | Middle | — | Was a left drag orbits, right or middle pans |
    | Fusion | Shift+middle | Middle | Ctrl+Shift+middle | Adds the zoom drag |
    | Onshape, Tinkercad, Shapr3D | Right | Middle; Ctrl+right; Shift+right | — | Adds Ctrl+right and Shift+right |
    | SOLIDWORKS | Middle | Ctrl+middle; Alt+middle rolls | Shift+middle; the wheel forward zooms **out** | Mends Shift+middle, which orbits today; adds the roll (owner, 1 December 2026) |
    | Blender, Creo, NX, SketchUp | Middle | Shift+middle | Ctrl+middle; the wheel forward zooms in (Creo's own is the other way) | Adds the zoom drag |
    | Plasticity | Middle | Right | — | New |
    | FreeCAD ("CAD") | A chord: middle held with left or right | Middle | —; the wheel forward zooms in | New |

    Each carries its own wheel direction and box behaviour (D5); where the table says nothing, the wheel forward zooms in
    (point 10 of the keys batch, owner, 1 December 2026). **Swarf's own and "as in Onshape" both stay**, though they differ only
    by the right-button pans, as a maker looks for their program's name (point 11). Rhino's (right drag orbits, a right click repeats),
    CATIA's chords and Inventor's held F-keys come after 1.0.
  - **The key sets before 1.0** (D3), **Keys as in…**, each only the keys that differ from Swarf's own: **Fusion**;
    **Onshape**; **SOLIDWORKS** (Ctrl+1 to 8 for the views where D6 allows them, S for the palette, Enter to repeat as
    D7 has it, Space for a chooser of views); **FreeCAD**, single keys only (0 to 6 for the views, the sketch's
    constraint letters; D4). No set for Creo, CATIA, NX, Solid Edge or Inventor, which ship few keys and whose users'
    habits are in the mouse; Plasticity and Blender sets later, if makers ask.
  - **No two-key sequences before 1.0** (D4), such as FreeCAD's V, F. The FreeCAD set gives single keys (0 to 6 for the
    views; H, V, C and D in a sketch; Space to show or hide), and the guide's FreeCAD page maps its common sequences to
    Swarf's keys ("V, F: press F"). Revisited after 1.0 if FreeCAD's users ask. **The saved keys' format leaves room for
    a two-key entry**, so one can be added later without a change of format.
  - **Swarf's own mouse is Onshape's** (D5). **Right drag orbits**, **middle drag pans**, **the wheel rolled forward
    zooms in** about the pointer, and **a still right click opens the menu** (the click's slop decides, as now). **A left
    drag on empty space draws a box**: left to right takes what is wholly inside, right to left what it crosses; Shift
    adds to the picks, Ctrl toggles (Cmd on a Mac, where Ctrl with the main button is the menu). A left drag that starts
    on something with a drag of its own (a handle, a sketch's geometry, the view cube) keeps it; **a left drag from a
    model's face draws a box too** (point 4 of the keys batch, owner, 1 December 2026). **A trackpad is a setting of its own**:
    two fingers dragged orbit, Shift with them pans, a pinch zooms, a left drag boxes. Avalonia can't tell a trackpad
    from a wheel, so it is never guessed: on a Mac the first-run question asks **"Trackpad or mouse?"**, and the keys page
    changes it (point 5, owner, 1 December 2026, in place of "on by default on a Mac"). **Left drag orbits** stays as an option
    of each preset. *Done* (keys step 3, 2 December 2026, below the roll ruling): the left drag boxes, the trackpad is a
    setting of its own, and the tests that orbited by a left drag orbit by a right one.
  - **Fixed keys are by head and context** (D6), not one list:

    | Keys | With the 3D view's focus (sketching included) | In a list, a text box or the graph |
    |---|---|---|
    | Ctrl+1 to Ctrl+8 (Cmd on a Mac) | May be given on the desktop; refused in the browser and the VS Code viewer, which take them | Fixed |
    | The arrows, Shift+arrows, Alt+arrows | May be given, on every head (Swarf's own: turn the view 15°, 90°, and roll) | Fixed: the control's or the graph's |
    | Ctrl+arrows | May be given on Windows and Linux (Swarf's own: pan); refused on macOS (the system's) and in the VS Code viewer | Fixed |
    | Space; Home, End, Page Up, Page Down | May be given | Fixed |
    | Enter | Swarf's own repeats (D7, below); may be given | Fixed |
    | **Always fixed**: Esc, Tab, Delete, Backspace, F1; Ctrl+Z, Y, C, X, V, A; Ctrl+K, N, O, S; the platform's and the browser's (Cmd+Q, W, H, M; a browser's Ctrl+T, W, L, R; F11, F12, Alt+F4) | Fixed | Fixed |

    The VS Code viewer also refuses whatever VS Code itself binds. Refusals know the platform: Ctrl+arrows and Cmd+H and
    Cmd+M on macOS, the Windows key's chords on Windows, Alt+F1 to F8 on GNOME. **A set that uses a key a head refuses
    still loads there**: the keys page says which key and offers another way in (SOLIDWORKS's Ctrl+1 in the browser:
    Shift+1). *Done* (keys step 1): `KeyTable.Fixed(chord, context, head, platform)`; the VS Code viewer's head is in the table, though the viewer has no keys yet.
    *Added* (keys step 4, 2 December 2026; *Settled* (owner, 3 December 2026)): **F5 and F6**, with any keys held,
    are the browsers' and the VS Code viewer's (reload, the address bar), as Fusion's F6 showed; on a Mac, **Cmd+Shift+3, 4
    and 5** (screenshots) and **Cmd+`** (with or without Shift: the program's next window) are macOS's (Cmd+Tab and
    Cmd+Option+Esc were fixed already, as Tab's and Esc's). A key of the maker's own that one of these now refuses is set
    aside, said at start and on the keys page with another way in, as before.
    *Added* (keys step 5; *Settled* (owner, 3 December 2026)): **the browsers' keys in two tiers**,
    those no page can have refused and no key of Swarf's own there, those a page may stop refused for giving, each with its
    source (below the sets). The VS Code viewer's own keys are VS Code keybindings (below the sets).
  - **Enter repeats the last command** (D7), in Swarf's own keys, **only while the 3D view has the focus and nothing is
    pending**: no question asked, no selector being filled, no sketch shape being drawn, nothing being typed. Otherwise
    Enter keeps its meaning (C15's owners of Enter, above). What repeats is a command that makes or edits (Fillet,
    Extrude, Hole here…), never undo, redo, delete, save, a view or a selection. A repeat starts the command afresh on
    the selection there is now, asking what it always asks. The view's menu's first entry is **Repeat <command>**
    ("Repeat Fillet"), and the status line says "Repeated: Fillet".
  - **A set, and your own keys** (D8). **The maker's own keys always win over a set.** Choosing a set that clashes with
    them asks once, listing each clash, with **Keep mine** (the default), **Use the set's** and **Choose one by one**; with
    no clash, nothing is asked. Nothing is merged silently, and the keys page shows each key's source. Going back to
    Swarf's own keeps the maker's keys; **Reset to the set** clears them, after asking. The preferences keep the set
    chosen and the maker's changes on top of it, never a copy of the set, so a later fix to a set's table reaches the
    maker.
  - **A 3D mouse** (D9). On Linux, through libspnav (BSD-3; spacenavd runs as its own service), built with the
    navigation table (the roadmap's keys step 3) behind it. A spike (`spike/3d-mouse`, its write-up in `docs/spikes/`)
    reads 3Dconnexion's current licence at its source and quotes it whole, confirms how Blender and FreeCAD reach a 3D
    mouse on Windows and macOS (believed to be raw HID on Windows and a driver framework loaded at run time on macOS,
    neither checked), and tries reading the device directly on Windows. No vendor's SDK goes into the repository until
    the owner has read its terms. The owner decides Windows and macOS from the write-up; it doesn't hold up 1.0.
  - **The first-run question** (D10): **"Which CAD program are you used to?"**, answered by Fusion, Onshape, SOLIDWORKS,
    FreeCAD, Tinkercad or Shapr3D, Blender, Creo or NX (**Blender, Creo, NX or SketchUp**, matching the preset:
    keys step 5; *Settled* (owner, 3 December 2026)), Plasticity, or **None, or I'm new** (the default: Swarf's own).
    The answer sets both **Navigation as in…** and **Keys as in…**; a program with no key set gets its preset and Swarf's
    own keys. It can be skipped (**Ask me later**, or Esc) and changed later on the keys page, where the two stay separate
    settings. On a Mac it also asks **"Trackpad or mouse?"** (point 5 of the keys batch, owner, 1 December 2026), as Avalonia can't
    tell them apart; elsewhere the trackpad setting starts off, changeable on the keys page. The desktop asks once; the
    browser once in each browser; the VS Code viewer never; tests and the command line never. Afterwards the status line
    says once where to change it. *Done* (keys step 5, 2 December 2026; below the key sets).
  - **Two windows at once** (*Settled* (owner, 3 December 2026), as proposed by fix/keys-two-windows the same
    day). The keys and the mouse are the machine's, not a window's: a change made in one Swarf (a second window,
    a second start, a browser tab) is **merged into what is kept, never written over another's**, in one edit of the
    preferences as they are now (`IPreferences.Edit`: the file read again under its lock, written once, nothing if
    nothing changed; `Set` and `SetUnless` are special cases of it). A command's keys in a context are merged as a whole
    entry; the set, the single-letter switch and each navigation setting are written only where this window changed
    them; the clashes answered Keep mine and the keys that couldn't be read are merged as sets. **Where two windows
    changed the same thing, the later change wins, and the banner says what it replaced**, a reset as much as a change;
    a key given to two commands is the later giver's, and the command that loses it is said with the keys it had.
    A window **takes up keys and the mouse changed elsewhere when it's activated, and when the keys page opens**, only
    reading; whatever path brings in another window's keys or mouse (taking up, or keeping a change of its own), it is
    said on the status line ("From another Swarf window, used here now: …") and the page's question about the keys it
    had goes. A change this run couldn't save (a read-only folder, a full disk, the lock not had in five seconds) is
    three-way too: it is its own, never put back from the file nor said to come from elsewhere, while the file still
    holds what it did then, and is written by the next change that can be, which says so; once another window has
    changed it since, theirs, the later, is used and the maker told their unsaved change was replaced. The keys never
    lean on that: a window's base is what it last saved, so its unsaved keys stay its own entries, merged into what is
    kept, and written, by every edit the window makes of its preferences (a change of keys, taking up, the mouse, the
    theme, recent files), through one hook. **The latest act wins, literally**: a key entry changed in the act being
    kept wins over another window's; one changed earlier that couldn't be saved loses to another window's change saved
    since, and the maker is told. **Whether the preferences are saved is said in one place, the window**, which asks
    both the store (nothing waiting) and its keys (as saved): "couldn't be saved" once, "saved now" only when both are,
    in its place. An edit from another thread (an assistant, an update) is made on the UI thread, as an assistant's
    edit of the model is.
    No file watch. In the browser, an edit is one turn of the tab with no lock shared between tabs,
    a race accepted as a maker works in one tab at a time; a tab takes up what another kept as the keys page opens and
    as it keeps a change, having no activation of its own.
  - **To change**, where today's code differs from these rulings: a left drag orbits (D5); Space is fixed as the palette
    (D6); one list of fixed keys (D6); sketch mode's letters fixed in `SketchTools`, outside the table (D1); the
    SOLIDWORKS preset's Shift+middle orbits (D3); one key per command (D1); commands without an operation's id kept by
    their title (D1); the camera never rolls (the roll ruling). The roadmap's "Keys and navigation, before 1.0" has the order of work.
    *Done by the keys step 3* (2 December 2026): the left drag boxes, the presets are rows, the camera rolls.
    *Done by the keys step 1* (1 December 2026): Space fixed only outside the view; fixed keys by head and context;
    sketch mode's letters in the table; several keys per command; every command kept by an id. *Done by the keys step 2*
    (2 December 2026): the common core's keys, the view's commands the sets need, Repeat (below the sets).
  - *Proposed* (keys step 1, `keys/one-table`, 1 December 2026), **how the one table is built**, for the owner:
    - **Rows and contexts.** A row is a key, a context and a command's id (`KeyRow`); Swarf's own rows are `SwarfKeys.Rows`,
      today's keys unchanged, each with why. A press is looked up in **sketching** (sketch mode is on), then **the view**,
      then **everywhere**, the first row found winning, so a narrower context shadows a wider one (G is the Polygon tool in
      sketch mode and the rest of the model in the view). **A text box**'s rows are asked only while a box is typed in,
      which keeps every other key. A clash is one key given to two commands in one context.
    - **The model's focus** (*settled*, owner, 2 December 2026: the graph counts as the model's focus). The view's context, and every key of one character (a letter, a figure or a punctuation key,
      alone or with Shift), act only while **the view or the graph** has the focus, or nothing has; a button of the
      view's own (a sketch tool's) counts, as it takes no typed letters. **The graph counts as the view**: C15 already
      says the node's keys act only where the focus is about the node, and D1's aim is that a letter never acts while
      typing; the Single-letter keys switch and the maker's own keys meet WCAG 2.1's success criterion 2.1.4 on their
      own. A box, a choice, a list, a checkbox, a menu, a banner, the inspector and the sidebar's pages never let a
      letter through. *Changed by it:* a letter no longer acts with the focus on a banner's button or a body's eye. A
      key of one character pressed where it doesn't act says once a run where it does ("F acts with the view or the graph
      focused"). **D6's keys of a list** (the arrows, Space, Enter, Home, End, Page Up and Down, Ctrl with a figure),
      given in the view, act only while **the 3D view itself** has the focus: the graph keeps its own (the review, round
      2).
    - **Dispatch.** The window's handler asks, in order and each before the table, its **modal owners** (a handle
      dragged, the keys page taking a key, the banner's Esc, a drag in the graph, a picture's two points, sketch mode's
      typing box, a handle's typing box, a question's first Tab, the focused control by `Ui.Keeps`, a figure starting a
      size or + and − in sketch mode, a handle taken); they are listed in one place (`MainView.Keyed`), and their keys are
      fixed. **Enter's pending owners** (choosing keeps its rule, a spline is finished, the one dimension selected is
      opened) are modal too, after the focused control and ahead of any key given Enter (D7); `app.enter` only names the
      node. Sketch mode's figures and + and − are keys of one character, so they act only with the model's focus and the
      switch on. **With the switch off**, a size is reached by **Tab**: with the view focused while a shape that takes a
      size is drawn, Tab opens its box, empty; **Shift+Tab** (or **Esc**) leaves the box, keeping nothing, the view
      focused again. The way on from the view with the switch off is **Shift+Tab** (to the control before it) or **Esc**
      (dropping the tool, after which Tab moves on). With the switch on, Tab moves the focus as it always did (the
      review, round 3: a polygon or a pattern takes a size as soon as it's chosen, so Tab would otherwise never move on
      from the view). Then the table names a command, run as every way in runs it, saying its reason where it can't be done. Esc's
      owners and Enter's are window commands of their own (`app.step-back`, `app.enter`), as are the graph's arrows,
      select all, the palette and the menu (`MainView.WindowCommands`). In sketch mode the graph's node keys (Ctrl+C, X,
      V, D, E, G, Ctrl+Shift+G, Ctrl+A, F2) now say why they do nothing, as a notice, where they were silent; the palette's
      and the menus' entries of them are as they were. **Every chord the window's key switch acted on is a row** (a test
      reads that switch's cases as git kept them): those it took with Shift or Alt held as well (Shift+Esc, Ctrl+Shift+K,
      Ctrl+Alt+Z, Alt+Delete, a Mac's Option+Backspace) are **quiet** rows, which act and are fixed as their key is, and
      which the palette and the menus don't show.
    - **Ids.** Every command a key can reach has an id `area.verb` in lower-case words joined by hyphens (`view.fit`,
      `node.move-alone-up`, `sketch.centre-rectangle`), or is an operation by its own id (`op.fillet`); `SwarfKeys.Commands`
      lists them, and a test holds it equal to what the palette and the window offer. A command that comes and goes with
      the document (a recent file, a function's call, a pinned measurement, a handle's) has none and can't be given a key.
      Commands a head adds (Claude Desktop's) have none yet. **A fixed key is always its command's own**: a change holds
      only the maker's keys over those that can be changed, so every command with an id can be given another key or have
      its others changed, its fixed ones shown as fixed and never taken away.
    - **Kept** (D4, D8): `keys.set` (`swarf`; with keys step 4 also `fusion`, `onshape`, `solidworks` and `freecad`), `keys.single-letters` (`on` or `off`), and `keys`, the
      maker's changes as JSON: `{"format":1,"changes":[{"command":"view.fit","context":"view","keys":[["Shift+J"]]}]}`,
      each replacing a command's keys in a context over the set's (`[]` for none). *Changed* (keys step 4, review round
      1, the directing session's ruling): form 2 keeps what each change **adds** and **takes away** relative to the keys
      below it, `{"format":2,"changes":[{"command":"view.fit","context":"view","add":[["Shift+J"]],"remove":[["F"]]}]}`,
      so no change is a copy of Swarf's own or a set's keys; form 1 is still read, as changes over Swarf's own. A key is a list of chords, so a two-key
      entry can be written later without a change of format. **Nothing kept is lost** (the review, round 2): a value
      that isn't the form at all (the tab-separated form of builds before this, which no release wrote: 0.1 keeps no keys;
      another format) is moved untouched to `keys.unread`, said, and Swarf's own are used; the keys page offers to forget
      it. A change that can't be read (a two-key entry, a context or a key Swarf doesn't know) is kept as written, written
      back untouched, and said; the rest apply. **A key refused on this head or platform** (D6), or given to two commands
      in one context, is set aside there and said, with the platform's reason, on start and on the keys page, and kept
      for where it can act, through every later edit of that command's keys (round 3); the rest apply. **The maker's own
      key wins** over the set's (D8): a key of the set's it takes is said. Each change that can't be read is forgotten on
      its own.
    - **Every word that names a key reads the table as it is now** (round 3): the toolbar's, the problems' buttons and
      count, the measure panel's, the status line's, the view's notes, the inspector's and the graph's tooltips, the
      palette's words for Focus (`KeyNames`, one for each window, named again when a key or a label changes). *Proposed*
      (round 4): **a text the state makes names a key by a placeholder** (`KeyText`: `{hint:sketch.line}` for " (L)",
      `{press:view.focus}` for "press Q", `{key:node.suppress-toggle}` for the key), as the state can't read the
      window's table; the app fills it from its keys as they are now, a US label marked, and again when they change (the
      sketch bar, the status line, the banner); a head with no key table (the command line, the assistants, the guide)
      fills it with the command's words, or leaves a hint out. No placeholder is ever shown as it is: a test walks every
      view for one. *Proposed* (round 5): **words that may name a key are a type, not a string** (`Words`: what sketch
      mode says, a shown shape's note, a measurement's note, why handles can't be had, the banner's message), made from a
      string where written and never turned back into one but by filling it, so the compiler finds every place that shows
      them; one that forgot would show the command's words (its `ToString`), never a placeholder. What sketch mode says is
      announced once, when it's said: a key or a label changing names the bar's words again quietly. Core's own words
      (the operations', a sketch's) name no key that can be changed, and a test reads their literals to keep it so. Keys that are fixed
      (Ctrl+K, Enter, Esc, Ctrl+Z in a message) are written as they are, as they can't be anything else.
    - **Figures and punctuation** are read by their place (Avalonia's physical key, as a US keyboard names it); a letter
      by the layout. Avalonia 12 can't ask a layout what a key prints, so a key's label is learnt from a plain press of it
      (learnt again at every press, so a change of layout never leaves a stale one) and until then the keys page marks
      it "(US label)", **wherever a key is shown** (the palette, the menus, the tooltips, the accelerator keys, the keys
      page): a US label is never shown as if it were right. A figure isn't marked, as every layout prints its figure on its
      key. *Changed* (keys step 5; *Settled* (owner, 3 December 2026)): **a figure is always named by
      its figure**, never by what it types alone (a French keyboard's 1 key types &, and "Shift+&" named Swarf's Shift+1 by
      what it isn't). **A letter is always the layout's**, even where it sits in a US keyboard's punctuation place (AZERTY's M, Dvorak's
      Z and S, Colemak's O), so Ctrl+Z, S and V stay themselves; the keypad's *, / and . are keys of one character of their
      own. In tests only: no real keyboard of another layout has been tried.
    - **Shift+G** shows or hides the rest of the model in the view and in sketch mode, and G does too in the view (owner,
      1 December 2026): one row of the view's, as the view's keys act in sketch mode wherever no tool has them (a second
      row in sketching would change nothing, and the self-attack found it so). The command is today's, which E3 changes.
- *Settled* (owner, 1 December 2026, the keys batch: the common core and the four sets as proposed, with the fifteen open
  points as recommended but for the changes said here, and point 6 replaced by the roll ruling below; *proposed* the same
  day): **Swarf's own keys, the common core.** Settled with it: a key is kept against an operation's id, and every
  command now kept by its title gets an id of its own (point 1); a command keeps Swarf's own key as a second key unless
  the set gives that key away (2); S for the palette and Enter to repeat are the core's, not the SOLIDWORKS set's (3);
  F2, the Menu key, Shift+F10, F10, Ctrl+P, Ctrl+Space, Ctrl+Shift+S and + and − stay fixed (7); "the 3D view's focus"
  includes sketch mode (9); the trademark line is written in full (13); the chooser of views and Show or hide what's
  picked are made in the roadmap's keys step 2 (14). **Figures and punctuation are physical keys** (15): Shift+1, /, .,
  [, ], ` and the rest are the key in that place on the keyboard, whatever it prints, and the keys page, the menus and
  the guide show the label the maker's own layout gives it; tested with UK, German and French layouts. Each row says why: the programs whose binding it is, with "‡" where
  the report could not confirm it. Ties are broken first by how many of the six weighted programs share a binding, then
  by the binding that takes no key from anything else, then by Fusion's habit (the largest maker audience, in the
  report's judgement). A command a set gives a key keeps Swarf's own key as well, unless the set gives that key to
  something else. "Today" is `integration/offline` on 1 December 2026.

  *The mouse, in the view*

  | Action | Swarf's own | Why | Today |
  |---|---|---|---|
  | Orbit | Right drag | D5; Onshape, Tinkercad, Shapr3D | Left drag |
  | Pan | Middle drag; Shift+right drag; Ctrl+right drag | Onshape, Tinkercad, Shapr3D: middle; Tinkercad, Shapr3D: Shift+right; Onshape: Ctrl+right. The right-button pans serve a mouse with no middle button (beyond D5, which names only the middle) | Right or middle drag |
  | Zoom | The wheel, forward zooms in, about the pointer | D5; Onshape. SOLIDWORKS's and Creo's opposite way is the one their users complain of | The wheel, about the pointer |
  | Box | Left drag on empty space; left to right inside, right to left crossing; Shift adds, Ctrl (Cmd) toggles | D5; Fusion, SOLIDWORKS: a left drag, the same direction rule | Shift+left drag |
  | The menu | A still right click | Every program studied | The same |
  | Fit all | A double click of the middle button | SOLIDWORKS; Fusion ‡; Solid Edge, AutoCAD, Inventor ‡ | — |
  | Previous, next view | The mouse's back and forward buttons | Swarf's own (a browser's habit) | The same, on the desktop |
  | What's under the pointer | A long press; Alt+wheel | Fusion: a long press | The same |
  | A trackpad | Two fingers orbit; Shift and two fingers pan; a pinch zooms | D5; Shapr3D, Blender on a Mac | Two fingers zoom, or pan |

  *Views* (the 3D view's context)

  | Action | Swarf's own | Why | Today |
  |---|---|---|---|
  | Fit all | F | SOLIDWORKS, Onshape; FreeCAD's V, F. Fusion's F is Fillet, which keeps Shift+F | F |
  | Fit the selection | / | No two of the six agree: Tinkercad's F is fit all's here, FreeCAD's is a sequence; Plasticity's focus is /. Weak: none at all is the other choice | — |
  | Zoom in, out | Shift+Z, Z; Page Up, Page Down | SOLIDWORKS, Onshape: Shift+Z, Z; FreeCAD: Page Up, Page Down | — |
  | Front, back, left, right, top, bottom, isometric | Shift+1 to Shift+7 | Onshape, the one of the six whose view keys work in a browser; SOLIDWORKS's Ctrl+1 to 8 are the desktop's only (D6), FreeCAD's bare figures take 5 | — |
  | Isometric, a second key | Home | FreeCAD | — |
  | Look square at the picked face (again flips it) | N | Onshape; SOLIDWORKS's Ctrl+8 is the desktop's only | A double click on a face |
  | Perspective or orthographic | 5 | Blender, Plasticity (the keypad's 5, which Swarf folds into 5) | 5 |
  | Section | Shift+X | Onshape | — (a button in the VS Code viewer) |
  | Previous, next view | [, ] | Swarf's own; none of the six binds it (SOLIDWORKS's Ctrl+Shift+Z is redo here) | [, ] |
  | Turn the view 15° | The arrows | SOLIDWORKS, Onshape; D6 | — (the arrows are the graph's) |
  | Turn the view 90° | Shift+arrows | SOLIDWORKS, Onshape; FreeCAD's Shift+Left and Shift+Right | — |
  | Roll 15°, 90° | Alt+Left, Alt+Right; Alt+Shift+Left, Alt+Shift+Right (Ctrl+Alt+Left, Right where a head can't hold Alt+Left) | SOLIDWORKS: Alt+Left and Right; the roll ruling below | — |
  | Level the view | Alt+Up | The roll ruling below | — |
  | Pan by keys | Ctrl+arrows (Windows, Linux); Ctrl+Shift+arrows (every platform, once tried on macOS and Windows; where it clashes, the pan is the mouse's only: point 8). *Built* (keys step 5): Ctrl+Shift+arrows with the 3D view itself focused, every head and platform, the graph keeping them for moving the node alone (*proposed*, below) | SOLIDWORKS: Ctrl+arrows; Onshape: Ctrl+Shift+arrows, which gives a Mac a way where D6 refuses Ctrl+arrows | — |

  *Selection*

  | Action | Swarf's own | Why | Today |
  |---|---|---|---|
  | Select all | Ctrl+A (fixed) | Every program | The same |
  | Let go of the picks | Esc (fixed) | Every program | The same |
  | List what's under the pointer | L (the view) | Swarf's own; Onshape's ` and FreeCAD's G, G go to their sets | L |

  *Sketching* (the sketching context; Swarf's own letters that no program uses keep theirs where free)

  | Action | Swarf's own | Why | Today |
  |---|---|---|---|
  | Select | S | Swarf's own | S |
  | Line | L | Fusion, Onshape, Shapr3D; FreeCAD's G, L | L |
  | Spline | Shift+L | Swarf's own (owner, 24 November 2026) | Shift+L |
  | Rectangle, by its corners | R | Fusion, Shapr3D; FreeCAD's G, R (Onshape's R draws from the centre) | R |
  | Centre rectangle | Shift+R | Swarf's own; Onshape's R | Shift+R |
  | Circle | C | Fusion, Onshape, Shapr3D; FreeCAD's G, C | C |
  | Ellipse | Shift+C | Swarf's own (owner, 24 November 2026) | Shift+C |
  | Arc | A | Onshape, Shapr3D; FreeCAD's G, A | A |
  | Tangent arc | Shift+A | Onshape | T |
  | Three-point arc | — | Its Shift+A goes to the tangent arc, the one of the two a weighted program binds | Shift+A |
  | Point | P | Swarf's own | P |
  | Polygon | G | Shapr3D | G |
  | Rounded rectangle | U | Swarf's own | U |
  | Slot | — | Its O goes to Offset | O |
  | Offset | O | Fusion, Onshape, Shapr3D | — |
  | Fillet a corner | Shift+F | Onshape (E goes to Equal) | E |
  | Trim | T | Fusion, Shapr3D; FreeCAD's G, T (NX, Plasticity too); Onshape's M | X |
  | Extend | X | Onshape | D |
  | Mirror | M | Tinkercad's M mirrors; I goes to measuring | I |
  | Pattern in a line | Shift+I | Swarf's own (owner, 24 November 2026) | Shift+I |
  | Model edge | N | Swarf's own: Fusion's P and Onshape's U are Point's and Rounded rectangle's here | N |
  | Construction | Q | Onshape (Fusion's X is Extend's here, as Onshape has it) | — |
  | Dimension | D | Fusion, Onshape, FreeCAD (Inventor, NX too) | — (D extends) |
  | Horizontal, vertical | H, V | Onshape, FreeCAD | — |
  | Equal | E | Onshape, FreeCAD | — |
  | Tangent | Shift+T | Shapr3D and Blender's CAD Sketcher put constraints on Shift with a letter; Onshape's and FreeCAD's T is Trim's here | — |
  | Parallel | Shift+P | FreeCAD's P with Shift, as P is Point; Shapr3D's and CAD Sketcher's Shift+P ‡ | — |
  | Perpendicular | Shift+N | FreeCAD's N with Shift, as N is Model edge | — |
  | Concentric | Shift+O | Onshape | — |
  | Coincident | — | Onshape's I and FreeCAD's C disagree, and both are taken | — |
  | Measure, Clear the pinned measurements | I, Shift+M | As in the view (General, below) | M, Shift+M |
  | A polygon's sides; a size typed; Enter; Esc; Alt held | + and −; a figure; finishes a spline, opens a dimension; steps back; no inference | Swarf's own, as today | The same |

  *Features* (the 3D view's context)

  | Action | Swarf's own | Why | Today |
  |---|---|---|---|
  | Sketch | Shift+S | Onshape; owner, 24 November 2026 | Shift+S |
  | Extrude | E; Shift+E | Fusion, Shapr3D (Inventor, Plasticity): E; Onshape: Shift+E, kept (owner, 24 November 2026) | Shift+E |
  | Revolve | Shift+W | Onshape (Shapr3D's V) | — |
  | Fillet | Shift+F | Onshape; owner, 24 November 2026. Fusion's and Shapr3D's F is fit all's here | Shift+F |
  | Hole | H; Shift+H | Fusion (Inventor): H; Shift+H kept (owner, 24 November 2026) | Shift+H |
  | Move | M; Shift+V | Fusion, Shapr3D (SketchUp): M; Shift+V kept (owner, 24 November 2026) | Shift+V |
  | Chamfer, Shell, Pattern, Mirror | — | No two of the six agree; Shapr3D's F and H are taken | — |

  *General*

  | Action | Swarf's own | Why | Today |
  |---|---|---|---|
  | The palette | Ctrl+K everywhere; Space and S in the view | Fusion, SOLIDWORKS, Onshape: S opens their finder of commands; Ctrl+K and Space are Swarf's own (vision.md) | Ctrl+K, Space |
  | Repeat the last command | Enter, in the view (D7) | SOLIDWORKS | — |
  | Undo, redo | Ctrl+Z; Ctrl+Y or Ctrl+Shift+Z (fixed) | Every program | The same |
  | Delete | Delete; Backspace on a Mac (fixed) | Every program | The same |
  | Pin the measurement | I | Fusion. Onshape's [ and Tinkercad's R each have one program too; Fusion's breaks the tie | M |
  | Clear the pinned measurements | Shift+M | Swarf's own | Shift+M |
  | Peel the face under the pointer | V | Fusion's V shows or hides; Onshape's Y does too, and both are free, so Fusion's breaks the tie. H goes to Hole | H |
  | Isolate the picked faces | . | Plasticity; I goes to measuring (Onshape's Shift+I is Pattern in a line's) | I |
  | Show all | A | Swarf's own | A |
  | The rest of the model | G | Swarf's own | G |
  | Focus on the selected shape | Q | Swarf's own | Q |
  | New, open, save, save as, the guide, the next and previous problem | Ctrl+N, Ctrl+O, Ctrl+S, Ctrl+Shift+S, F1, F8 and Shift+F8 | Every program; Swarf's own for problems | The same |
  | The graph's keys (name, duplicate, suppress, group, move, copy, cut, paste) | As settled above | Swarf's own | The same |

  The five Shift keys the owner settled on 24 November 2026 stay, as second keys where the core adds a single letter.
  **The conflicts, resolved:** F is fit all (SOLIDWORKS, Onshape, FreeCAD's V, F; Tinkercad's F fits the selection) against Fusion's fillet, so
  Fillet keeps Shift+F and the Fusion set gives F to Fillet and F6 to fit all; T is Trim (Fusion, Shapr3D) against
  Onshape's and FreeCAD's tangent, so tangent is Shift+T; X is Extend with Construction on Q (both Onshape's, not a
  made-up key) against Fusion's X for construction; M is Move in the view (Fusion, Shapr3D) and Mirror in a sketch
  (Tinkercad), so pinning a measurement moves to Fusion's I and isolating to Plasticity's "."; H is Hole (Fusion) and
  peeling moves to Fusion's V; O is Offset (three of the six), so Slot loses its letter; E is Equal (Onshape, FreeCAD), so
  a sketch's fillet takes Onshape's Shift+F; D is Dimension, so Extend takes X.

  *The sets, only the keys that differ from the core* (settled with it).

  **Keys as in Fusion**

  | Action | As in Fusion | Swarf's own, and what then has no key |
  |---|---|---|
  | Fillet | F | Shift+F, which it keeps |
  | Fit all | F6 (on the desktop; the browsers take F6, so there the keys page offers a double click of the middle button) | F |
  | Construction (sketching) | X | Q; Extend has no key, as Fusion has none |
  | Model edge (sketching) | P | N; Point has no key |

  **Keys as in Onshape**

  | Action | As in Onshape | Swarf's own, and what then has no key |
  |---|---|---|
  | Isolate | Shift+I (the view; in a sketch Shift+I stays Pattern in a line) | . |
  | Peel (hide) | Y | V |
  | Show all | Shift+Y | A |
  | Measure | [ | I; Previous view has only the mouse's back button |
  | The palette | Alt+C | Ctrl+K, Space, S |
  | List what's under the pointer | ` | L |
  | Turn the view 5° | Ctrl+arrows (Windows, Linux) | Pan keeps Ctrl+Shift+arrows, Onshape's own (*built*, keys step 5: with the 3D view itself focused, the graph keeping them for moving the node alone; *proposed*, below) |
  | Rectangle by its corners, centre rectangle (sketching) | G, R | R, Shift+R; Polygon has no key |
  | Trim (sketching) | M | T; Mirror has no key |
  | Tangent (sketching) | T | Shift+T |
  | Model edge (sketching) | U | N; Rounded rectangle has no key |
  | Coincident (sketching) | I | — |
  | Parallel, perpendicular (sketching) | B, Shift+L | Shift+P, Shift+N; Spline has no key |
  | Midpoint, symmetric, fix (sketching) | Shift+M, Shift+Q, Shift+J | —; clearing measurements has no key in a sketch |
  | A box from the keyboard pointer (the pointer's own keys; pick by keys, approved by the directing session, 4 December 2026) | W | B, which is Parallel's in a sketch, where the pointer works too |

  **Keys as in SOLIDWORKS**

  | Action | As in SOLIDWORKS | Swarf's own |
  |---|---|---|
  | Front, back, left, right, top, bottom, isometric, look square | Ctrl+1 to Ctrl+8 (the desktop; elsewhere the keys page offers Shift+1 to 7 and N) | Shift+1 to Shift+7, N |
  | Choose a view | Space | Space opens the palette; Ctrl+K and S still do |

  S for the palette, Enter to repeat, F, Z, Shift+Z and the arrows are Swarf's own already, so the set needn't carry them.

  **Keys as in FreeCAD** (single keys, D4)

  | Action | As in FreeCAD | Swarf's own, and what then has no key |
  |---|---|---|
  | Isometric, front, top, right, back, bottom, left | 0, 1, 2, 3, 4, 5, 6 | Shift+7, Shift+1, Shift+5, Shift+4, Shift+2, Shift+6, Shift+3; Perspective or orthographic has no key |
  | Show or hide what's picked | Space | Space opens the palette; Ctrl+K and S still do |
  | Coincident (sketching) | C | —; Circle takes Shift+C, so Ellipse has no key (point 12) |
  | Parallel, perpendicular, tangent, symmetric (sketching) | P, N, T, S | Shift+P, Shift+N, Shift+T, —; Point, Model edge, Trim and Select have no key |

  *Done* (keys step 4, `keys/key-sets`, 2 December 2026): the four sets above, each a data file of only its keys that
  differ (`src/Kerf.Swarf.App/KeySets/*.json`), chosen on the keys page, every row of each pressed headlessly and seen to
  reach its command. Nothing was tried on a real keyboard or in a real browser. *Not built*: Onshape's pan on
  Ctrl+Shift+arrows (its table, above); *built* by keys step 5. *Proposed* (keys step 4, the lane's own choices and words, for the owner):
  - **A set's file** has the shape of the maker's own keys in the preferences (`{"format":1,"set":"fusion","program":
    "Fusion","keys":[{"command":"op.fillet","context":"view","keys":[["F"]],"why":"…"}]}`), a key a list of chords so a
    two-key entry can come later (D4), each with why in Swarf's own words. It is embedded in Swarf, so a fix to a set
    reaches every maker who chose it; the preferences keep only `keys.set`. **Read loudly** (`KeySets.Read`): an entry
    naming a command Swarf hasn't got, a key it can't read, a context it doesn't know (or a text box), a key fixed wherever
    Swarf runs, a one-character key everywhere, a key two commands are given, a key the command has in Swarf's own already,
    or a two-key entry is set aside whole and said at start, the rest of the set used; a file that can't be read at all
    gives no keys and is said. A test reads every set and requires nothing set aside.
  - **The layers** (redesigned in review round 1, the directing session's ruling): the layer below is Swarf's own rows
    and the set's rows this head and platform let it have. The maker's changes are kept as keys **added** and keys
    **taken away** relative to it (form 2 of `keys`), never a command's whole list, so another set chosen, or a fix to a
    set, reaches every key the maker didn't touch. The maker's taking away is applied, then their added keys, which win
    over any of the layer's (D8); **only then** does a key of the set's take Swarf's own key from another command in the
    same context, and only while that key of the set's is still in force, so taking the set's key away gives Swarf's own
    back and no key is ever left acting for nobody. A command keeps Swarf's own keys the set doesn't take (point 2).
    Giving a key to a command takes it from every other command with it there, Swarf's own beneath a set's included, so
    nothing is displaced by it. A set's key in a narrower context **hides** a wider one's there (SOLIDWORKS's and
    FreeCAD's Space in the view over the palette's, with the 3D view itself focused; Onshape's I and Shift+M in a sketch
    over measuring's, G and M over the view's G and Move; Fusion's F in a sketch over its F in the view), and the keys
    page says so under the hidden command (`KeyTable.Hidden`). Onshape's Shift+I isolates in the view and the set gives
    Pattern in a line Shift+I in sketch mode, so it stays that there.
  - **Fusion's F in a sketch** fillets a corner (`sketch.fillet`), as F fillets in the view (*Settled* (owner, 3 December 2026); the directing
    session's ruling, review round 1: beyond the Fusion table above, so that F in sketch mode doesn't
    reach the 3D Fillet, which refuses there, where Swarf's own F fitted all). A test holds that no set's key in the view
    turns a key that worked in sketch mode into an operation that refuses there.
  - **A key a head refuses** (`KeyTable.SetAside`): not in force, listed on the keys page with **another way in** (the
    command's other keys in force; else the mouse's way, `SwarfKeys.MouseWays`, such as "a double click of the middle
    button" for Fit all; else its name in the palette), and said once under the choice when the set is chosen, **not at
    every start**, as a head's limit isn't a fault and each browser chooses its own set. Expected, and held so by a test:
    SOLIDWORKS's Ctrl+1 to 8 and Fusion's F6 in the browsers and the VS Code viewer; Onshape's Ctrl+arrows on a Mac and in
    the VS Code viewer.
  - **A clash with the maker's own keys** (D8), found the same way on any change of set, Swarf's own included: a key of
    the new layer below that would act with no change of the maker's, which the maker's own keys keep out and didn't
    keep out before: (a) the maker gave that key there to another command, (b) the maker took it from its command, or
    both at once (one clash). The keys page asks under the choice, listing each: **Keep mine** (the default), **Use the
    set's** (**Use Swarf's own** when going back to it), **Choose one by one** (a tick for each, then **Done**), and
    **Leave the keys as they were**. Using theirs moves one key only: taken from the maker's other command, and given back
    to its own where the maker took it away. A test sweeps every set to every set with the maker's changes to every key
    of every set, either answer, and finds no key acting for two commands and none acting for nobody but where the maker
    took it away. The question is the page's own view state, never the
    store's: closing the page or choosing again while it's asked changes nothing, and the choice shows the set in force
    while it's asked.
  - **Each key's source** on the keys page: ", your own" always on a key the maker gave; ", Swarf's own" and ", as in
    Fusion" only while a set is chosen. A key of Swarf's own the set gave away is said under its command ("F is Fillet's,
    as in Fusion (the view)"). **The line under the choice is made from the set's rows** ("As in Fusion: in the view, F
    Fillet, F6 Fit the model in the view; in sketch mode, … Then with no key of its own: Extend, Point. Every other key is
    Swarf's own."), so it never says other than they do.
  - **Reset to the set** ("Reset to the set (as in Onshape)", or **Reset to Swarf's own** with none chosen; it was "Put
    back every key") asks first, "Forget your own keys for 2 commands and use the keys as in Onshape?", **Reset** or
    **Keep them**; Put back on one command returns it to the set's keys.
  - **The trademark line** is on the keys page now, and on the guide's keys page beside the line on Keys as in….
  - **A set kept that Swarf hasn't got** (or can't read) is said, Swarf's own used, and its name kept as written, so a
    later Swarf that has it uses it again.

  *Done* (keys step 5, `keys/first-run-and-guide`, 2 December 2026): the first-run question, the guide's pages of the sets
  and the presets, the accessibility checks, the Mac's pan by keys, the browsers' keys, the VS Code viewer's keys, the
  physical keys with three layouts, and Keys 4's review nits. Nothing was tried on a real keyboard, trackpad, browser or
  VS Code: every press is headless. *Proposed* (keys step 5, the lane's own choices and words, and the directing session's
  rulings, for the owner):
  - **The first run** (D10; *Settled* (owner, 3 December 2026)). **The head asks, never the window**: the
    desktop and the browser heads call `MainView.AskFirstRun` once the window is up, so the VS Code viewer, the command
    line and the tests never ask, by construction. It is an unprompted banner question (C26's banner), so it waits its
    turn and **holds up nothing**: whatever the maker does meanwhile is done, and the store refuses nothing (a test works,
    edits and presses keys while it waits). Each answer sets **Navigation as in…** and **Keys as in…** as the keys page
    would; a set that clashes with the maker's own keys takes **Keep mine** (D8's default), remembered as below, and says
    in the banner how many clashed. **Ask me later** (Esc, with the focus in the banner) asks again at **each start until
    answered** (`first-run.program`: `answered` or `later`, the machine's preferences on the desktop, the page's storage in
    a browser, so once in each browser and each address). **A maker who chose already isn't asked**: one with
    `view.navigation`, `keys.set` or keys of their own kept. A set or a preset chosen on the keys page while it waits
    answers it, and it is withdrawn; the Mac's question then waits until the next start. **Two starts at once** (two tabs,
    two desktop windows; *proposed*, the Keys 5 follow-ups, 2 December 2026) share the answer: `later` is written only where
    what's kept, read afresh at that moment (`IPreferences.SetUnless`, the desktop's file read again under its lock), isn't
    `answered` already, both when the question is shown (not shown then) and on Ask me later or Esc (which then says it was
    answered in another window, and that this one keeps the keys and mouse it started with until the next start). **Shown is put off**: the answer
    is kept `later` as soon as the question is shown, so a run that ends with it unanswered asks again, and whether the
    maker chose already is asked only of one from before the question (nothing kept of it), so a checkbox ticked on the
    keys page, which keeps the navigation and the keys whole, never silences it (the review, round 1). The keys page, open
    while it's answered, shows the answer at once, and each of its controls changes only its own setting over the
    navigation in force, so a tick there never puts an older choice back. On a Mac **"Trackpad or mouse?"** follows the
    answer (`first-run.pointer`; Trackpad, Mouse, Ask me later), asked only once the program question is answered. The status line says once where to change
    them ("Keys as in Fusion and the mouse as in Fusion: Keys and navigation… in the palette changes them.").
  - **Put back and Reset count what differs** (Keys 4's review nit N1): **Put back** shows under a command only where the
    maker changed that command's own keys and the change does something here: its keys in force differ from the keys
    below the maker's (`KeyTable.Differs`), or a key of the maker's is set aside there (a command whose key another took
    has nothing of its own to put back: the review, round 1); **Reset** counts distinct commands whose keys differ, and says apart those with only a key set aside here
    ("kept for where it can act") and those whose change does nothing with these keys ("kept for another set"), as Reset
    forgets them too.
  - **Keep mine is remembered** (nit N2): each clash answered Keep mine is kept for its set (`keys.kept`, JSON:
    `{"format":1,"kept":[{"set":"fusion","key":"F","context":"view","command":"op.fillet","holder":"view.hide-picked"}]}`),
    and so is what the maker keeps out of a set as it is left (a key given on the keys page under Swarf's own, which asked
    then), so **the same clash isn't asked again**; a different one is. The keys page marks each such key **"your own,
    kept over the set's"** (or over Swarf's own), and under the command it keeps out, so a remembered answer is never
    silent. **Reset to the set** forgets them; Put back forgets a command's own. A memory that can't be read is said and
    forgotten: the clashes are asked again, never guessed.
  - **The Mac's pan by keys** (*Settled* (owner, 3 December 2026): focus decides, as every arrow chord does; always panning was weighed and not
    chosen): **Ctrl+Shift+arrows** (Cmd+Shift on a Mac)
    **pan with the 3D view itself focused, on every head and platform**, and the graph keeps them for **moving the node
    alone**: D6's keys of a list given in the view act only with the 3D view focused, **one rule with the roll ruling's
    Alt+arrows**. It reconciles two rulings: the owner's of 24 November 2026 (Ctrl+Shift+arrows move the node alone) and
    the common core's pan row and Onshape table (settled 1 December 2026: Ctrl+Shift+arrows pan), as N's steps reconciled
    two. Kept in one place (`SwarfKeys.PanByCtrlShift`), so it is cheap to take out. It also builds Onshape's pan, so the
    Onshape set's Ctrl+arrows (5° turns) leave panning a key. **One rule for every arrow chord** (the review, round 1, the
    directing session's ruling): with the 3D view itself focused, no arrow chord, whatever keys are held, falls through to
    everywhere's keys, where the graph's node moves are (`KeyTable.Find`); one the view has no row for (Alt+Down,
    Ctrl+Alt+Shift with any arrow, Cmd with the arrows on the desktop on a Mac) leaves the model alone and says on the
    status line what the arrows do in the view, as Alt+Down did. In the graph every one is the graph's, as before. **A chord
    the head keeps is left to it** (*proposed*, the Keys 5 follow-ups, 2 December 2026): one the browser or VS Code keeps
    where the desktop on the same platform wouldn't, of either tier below (Cmd+Left and Right, Back and Forward in a browser
    on a Mac; Cmd+Option+Left and Right, its tabs), is no key of Swarf's at all there, as it can't be given, so the window
    doesn't handle it (`KeyTable.HeadKeeps`). Avalonia's browser head stops it all the same (below), so in a browser today
    this keeps the rule true rather than giving Back back.
  - **The browsers' keys, in two tiers.** **The first tier never reaches a page**, so it is refused, and Swarf's own key of
    it is **no key at all** on that head, nor its quiet variants (Ctrl+Alt+N), and the keys page says why under the command
    ("No key here: Ctrl+N is the browser's…"), as the guide does (`KeyTable.Unreachable`, checked before every other
    reason; New's Ctrl+N is the palette's in a browser): a new,
    closed or reopened tab or window (Ctrl+T, N, W and Shift with each), Ctrl+Shift+P (Firefox's private window), quitting
    (Ctrl+Q), the next and previous tab (Ctrl+Page Up, Page Down; on a Mac Cmd+Shift+[ and ] and Cmd+Option+Left and
    Right), Ctrl+F4. Sources: Chromium's `BrowserCommandController::IsReservedCommandOrKey`
    (chromium.googlesource.com, `chrome/browser/ui/browser_command_controller.cc`), whose reserved commands, as an earlier
    revision (57f212f) lists them, are IDC_CLOSE_TAB, IDC_CLOSE_WINDOW, IDC_NEW_INCOGNITO_WINDOW, IDC_NEW_TAB, IDC_NEW_WINDOW,
    IDC_RESTORE_TAB, IDC_SELECT_NEXT_TAB, IDC_SELECT_PREVIOUS_TAB and IDC_EXIT, none in an app's window, and in full screen
    only exit and full screen (the current list itself wasn't fetched: the file's page shows only the call to
    `IsReservedCommand`); Firefox's keys marked `reserved="true"`, which a page never sees (bugzilla.mozilla.org bugs
    1593883 and 1325692; `browser-sets.inc` itself couldn't be fetched from searchfox.org). **The second tier a page may
    stop**, and Avalonia's browser head stops every key it is given (`avalonia.js`, `subscribeKeyEvents`: `preventDefault`
    on every keydown, handled or not, except a handled one while a paste is being read; read again in Avalonia.Browser
    12.1.6 for the Keys 5 follow-ups), but a maker expects the browser's own, so each is **refused
    for giving**, as Ctrl+D was, and Swarf's own key of it still acts, fixed (Ctrl+G, Ctrl+Shift+G, Ctrl+E): find (Ctrl+F,
    F3, Shift+F3), Ctrl+G, Ctrl+Shift+G, zoom (Ctrl with = and -; Ctrl+0 was the tab keys'), the page's source (Ctrl+U), the
    search box (Ctrl+E), the developer tools (Ctrl+Shift+I, J, C), bookmarks (Ctrl+Shift+B, O), clearing data
    (Ctrl+Shift+Delete), the address (Alt+D), home (Alt+Home), caret browsing (F7), and on a Mac Cmd with Left, Right, [
    and ] (back and forward). The second tier is **not tried in a real browser**; **Safari's own are unknown** (WebKit's
    source is on GitHub, which wasn't reached).
  - **The VS Code viewer's keys** (*Settled* (owner, 3 December 2026)): a VS Code webview forwards **every**
    keydown to the workbench, whatever the page does with it (`out/vs/workbench/contrib/webview/browser/pre/index.html`,
    `handleInnerKeydown`, read in VS Code 1.147.0), and VS Code's own Alt+Left is Go Back on Windows and its Ctrl+Alt+Left
    moves the editor between groups, so the page handles no key. Instead **the extension contributes keybindings**, with
    `when: activeWebviewPanelId == 'swarf.viewer' && !inputFocus && !sideBarFocus && !panelFocus && !auxiliaryBarFocus`
    (the active editor stays the viewer while the maker types in the Explorer or Search, so the focus is guarded too; VS
    Code 1.147.0 has no context key for a webview's own focus), which win over VS Code's own while the viewer is focused: Alt+Left and
    Alt+Right roll 15°, Alt+Shift+Left and Alt+Shift+Right 90°, Alt+Up levels (`swarf.viewer.rollLeft` and the rest, in
    VS Code's palette under "Swarf viewer" while the viewer is focused), each sending Swarf's own command id to the viewer
    (`ShowView.Command`). **VS Code's own Keyboard Shortcuts is the "your own" layer there.** A test holds the
    keybindings equal to Swarf's own keys for the same commands, stand-ins left out. Level the view with nothing to level
    says so on the viewer's own status line, not as a VS Code warning. **Not tried in VS Code.** The guide's set pages say
    the viewer has no key sets.
  - **Every mouse action by keys** (`MouseByKeys`; WCAG 2.1's success criterion 2.1.1): each mouse action, with the
    commands that do it by keys, each with a key of Swarf's own on every head and platform, or its way in said (a handle
    through **Change … in the view**), or why there is none yet. A test requires every drag a preset can name to be
    listed, and orbit, pan, zoom and roll to have a key on a Mac in every set. **Known gaps, to close before 1.0** (owner, 3 December 2026): **picking** a
    face, an edge or a vertex (so a box, and the list under the pointer, whose L needs a pointer), where a selector typed in
    the inspector is the keyboard's way to choose an operation's edges and faces; and **placing a sketch's points**, where
    a size can be typed but where a shape starts is a click. **"Pick by keys"** closes them (the roadmap). The guide
    prints the list. *Closed* (piece B, 4 December 2026): picking, a box and the list under the pointer, by the keyboard
    pointer. *Closed* (piece D, 4 December 2026): placing a sketch's points, by the sketch pointer and typed X and Y; no
    gap is left, and a test holds the list of gaps empty.
  - **Pick by keys** (the design approved 4 December 2026; built in pieces A to E, the roadmap's "Pick by keys"). The
    owner's rulings (owner, 4 December 2026), *settled*:
    - **K** brings out **the keyboard pointer** and **Shift+K** opens **the list of faces, edges and vertices**, in the
      view's context (so in sketch mode too), each also a palette command, as single letters are.
    - **A typed X and Y is held by two dimensions from the origin**, as a typed size is (what's typed stays true); a point
      placed by the pointer and Enter is free, as a click's is.
    - **The VS Code viewer's piece** (E) goes into 1.0 if pieces A to D land by the release run, otherwise just after,
      and the guide says so.
    - **One session each with NVDA and VoiceOver before 1.0**, from a short script of what to try (piece C writes it).

    The directing session's rulings (4 December 2026), *proposed* for the owner:
    - **B** (a box by keys) and **J** (jump to the next thing nearest) can be changed on the keys page; the arrows,
      Enter and Esc the pointer takes are fixed, as D6 fixes them in a list.
    - **The pointer's keys are rows of the one table** (D1; the review of piece A, 4 December 2026), in a context of their
      own, **the keyboard pointer**, active while it's out, ahead of sketching, the view and everywhere. **The keys sweep
      refuses a clash with any context active at the same time** as the pointer (the view, sketching, everywhere), in
      Swarf's own keys and in each set, so no key a maker has is hidden while the pointer is out but those listed here.
      Each set gives a default that clashes with nothing: **as in Onshape, a box by keys is W** (approved by the directing
      session, 4 December 2026). A key of the maker's own in the view or sketching that the pointer's has (their own B,
      say) is **hidden while the pointer is out**, its own command's again once it's away: the keys page says so beside
      it, where it is given, as Onshape's B is
      Parallel in a sketch (W is free in every context of the Onshape set, and none of the six programs studied binds a
      box to a key); J and K are free in every set.
    - **The view's 15° turn waits for Esc** while the pointer is out, as the plain arrows are the pointer's; the status
      line says so. Every other arrow chord keeps its settled meaning: Shift with them turns 90°; Alt+Left and Alt+Right
      roll 15° and Alt+Up levels, Alt+Shift+Left and Alt+Shift+Right roll 90°, and Ctrl+Alt+Left and Ctrl+Alt+Right roll
      where a head can't hold Alt+Left; Ctrl with them pans on Windows and Linux (the Onshape set's 5° turn); Ctrl+Shift with
      them pans on every head and platform; and Alt+Down, Alt+Shift+Up and Down and Ctrl+Alt+Shift with any arrow say what
      the arrows do. **While the list under the pointer is open**, its own keys (Up, Down, Home, End, Enter) are its, so
      Home (Isometric view) waits until it closes; End is no key of the view's.
    - **Enter, while the pointer is out** (*proposed* by the builder, the review of piece A, 4 December 2026; approved
      by the directing session the same day, *proposed* for the owner, with the reasons below). Enter clicks at the pointer, and every other meaning Enter has
      stays a key away: **Esc, then Enter**. Esc puts the pointer away first (its place in Esc's order is before
      choosing), and Enter then keeps choosing's rule, finishes a spline, opens the one dimension selected, repeats the
      last command or names the node, exactly as now; the status line says so whenever Enter would have meant one of
      them ("Enter clicks at the pointer; Esc, then Enter, keeps the choice"). A spline is also finished by Enter on its
      last point again, a click's own way. Weighed and not chosen: Enter keeping the choice where the pointer is over
      nothing pickable (it would change meaning with a pixel's move, unseen); Space clicking (Alt+Space is the window's
      menu on Windows and GNOME, and Ctrl+Space is fixed, so a box couldn't be toggled); a new key for keeping the choice
      (one more to learn, and Done in choosing's bar is already a Tab away). *Built*: the spline's finish by a click by a key on its
      last point again, through the app's own view (piece A); Enter's key and the status line's words (piece B: "Enter
      clicks at the pointer; Esc, then Enter, keeps the choice", finishes the spline, opens the dimension, repeats the last
      command or names the node, whichever Enter would do).
    - **Browsers' screen readers wait until after 1.0**: the browser head builds no accessibility tree (C26), and the only
      way is a hidden mirror of the list in the page; the guide's accessibility page and **What Swarf isn't (yet)** say so.

    *Proposed* (the design, 4 December 2026), what the pieces build:
    - **One pointer, two ways to move it** (C17). The keyboard pointer is the pointer the mouse moves, its crosshair drawn
      while it's out (`ViewerSession.KeyPointer`, `PointerAt`): hover, the list under it, a click's point and a box read one
      place. It comes out where the mouse is over the view, else at the middle of the picks as seen, else at the view's
      middle. **The plain arrows move it** by 8 device-independent pixels a press, so its step on the model follows the
      zoom (Inkscape's Alt with the arrows), a held arrow doubling every four repeats up to 64 (Mouse Keys). A turn, a pan,
      a roll or a zoom by keys keeps it at its pixel and finds what's under it again; **zooming by keys is about the
      pointer while it's out**, as the wheel zooms about the mouse's.
    - **A click by a key is the mouse's click** (`KeyClick`): the session's own press and release at the pointer, so it
      picks, chooses, presses the toolbar, turns the view cube or clicks the drawing plane exactly as a click; it is
      never half of a double-click and never a drag. **Enter** clicks, **Shift+Enter** with Shift, **Alt+Enter** with Alt
      (in a sketch, placed with nothing inferred); with the pointer out, Repeat (D7) is the view's menu's first entry, not
      Enter.
    - **A box by keys** (B, `StartKeyBox`, `EndKeyBox`): its first corner where the pointer was, its second the pointer;
      the mouse's direction rule (right of the first, what's wholly inside; left, what it crosses); the keys held as it's
      taken (Enter, Shift+Enter, Ctrl+Enter) say what it does to the picks, as the keys held as a drag began do; a box no
      bigger than a click's slop takes nothing and is kept, so a stray Enter never clears the picks; refused where a left
      drag is a tool's (a sketch's drawing tool).
    - **J** jumps to the next thing nearest the pointer (`JumpToNext`): the visible faces, edges and vertices the filter
      allows, nearest first on screen from where the jumps began, each checked to be what's under the pointer there; a
      move by any other way starts the order afresh.
    - **The list of what's under the pointer has keys** (`StepStack`, `StackTo`, `ChooseStacked`), for the mouse and the
      keyboard alike: Up and Down step it (round), Home and End go to its ends, Enter picks the entry stepped to, as
      Onshape's Select other steps with its key.
    - **Esc's order** gains the pointer: a box by keys, then the list under the pointer, then the pointer, then (as before)
      choosing, sketch mode, the picks and focus. Tab is never the pointer's: it leaves the view, so it never traps the
      keyboard (WCAG 2.1's 2.1.2). **The one rule** (the directing session's ruling, 4 December 2026): **the keyboard pointer stays out while the
      focus belongs to the view (the view itself or anything it owns, by ownership: a control's parents, a popup's or a
      menu's placement target, the palette's opener) and goes the moment the focus settles anywhere else in the active
      window** (`ModelView.BelongsToView`; a change while the window isn't active, or to no focus at all, is let be, and the
      rule asked again on activation). So its own menu, its sketch's size box, a handle's typed value and the palette
      opened over it keep it out; the graph, the inspector and the palette opened from either put it away; its keys act
      only on the surface itself, the status line saying they wait when another of the view's controls has the focus. The
      Menu key and Shift+F10 open the view's menu at the pointer, for what's under it, as a right-click there would.
      Every way out of the palette (a choice, Esc, Tab, Shift+Tab, a click elsewhere, a command that fails) ends with the
      pointer out only if the focus is back with the view. **The palette gives the focus back to its
      opener** as it closes by a choice or Esc, as a dialog does (the ruling): the opener is what had the focus just
      before the palette's box got it, by any route (a key, a click, Tab), forgotten as it closes (`Palette.Opener`); a
      command that moved the focus on purpose (a box to type a name in) keeps it there (`Palette.MovedFocus`); an opener
      gone, hidden, disabled or refusing the focus gives way to the graph, as before. Closed by Tab or a click elsewhere,
      the focus stays where it went. So the pointer's commands chosen there (Box from the keyboard pointer, the jump: with
      Single-letter keys off, their only way in) find it still out. Every palette command now gives the focus back to its
      opener rather than always to the graph.
    - **The list of faces, edges and vertices** (piece C): real list rows (`ListRow`) beside the view, by node and body,
      each in measured words, a face folding open to its edges and an edge to its faces; the row with the focus is the
      view's hover; Enter picks it alone and Space adds or takes it away, through the view's one pick handler.
    - **The sketch pointer and typed coordinates** (piece D, C20): the pointer on the sketch's plane in millimetres, on a
      grid whose step (1, 2 or 5 times a power of ten, at least a key step) follows the zoom; Enter places the exact point
      through `SketchCommands.Click` with the mouse's tolerance, so the same snaps and constraints follow; a figure typed
      while a tool waits for its first point opens **X** and **Y** (Tab between, as FreeCAD's on-view parameters); a
      line's **Angle** after its Length. *Built* (piece D, 4 December 2026), *proposed* where it differs: **the grid is in
      the document's unit** (1, 2 or 5 of a power of ten of it, so tenths of an inch in an inch document) and its step **at
      least a key step** (8 device-independent pixels, the pointer's own step, not 12); an arrow goes to **the next line of
      the grid that way**, along the sketch's axis that looks most that way as it's seen, and from where the mouse left the
      pointer puts the other coordinate on the grid too; from a point J reached, the other coordinate is kept, so a row
      through a point can be followed. Zooming changes the step, and a turn or a zoom moves the pointer with its point
      (`ModelView.SketchPointer`, the session's `PlacePointer`). **Enter is the mouse's click** (`KeyClick`), the
      sketch's click taking the exact point where the keys put the pointer (`KeyClicking`), so a grab, a dimension's
      label and a model edge's pick all behave as a click's. **J in a sketch goes to its points** (each end, centre and
      point, and the origin) nearest first, where Enter joins them; with Model edge, J is the model's, as before; and **a
      sketch's grab is no other taker of a press** for the session's J (NIT 2 of piece A's review: Enter there clicks).
      The status line names the step, and the pointer's words say where it is ("Pointer at X 12 mm, Y −5 mm") and what a
      click there joins. Typed X and Y and the Angle as C20 says.
    - *Words* (glossary): **the keyboard pointer** (never "cursor mode", "crosshair mode" or "virtual mouse" where a maker
      reads it); **the list of faces, edges and vertices** (never "topology browser" or "selection view"); a pointer's
      **step**; **jump**.

    *Changed* (the review of piece A, 4 December 2026, *proposed*):
    - **A mouse's press under way** is the mouse's: the pointer won't come out, and none of its keys acts, until it is let
      go. **The mouse ends a box by keys**, taking nothing: a move of the mouse or a press.
    - **One rule says what a left press takes** (`LeftPressTakes`: the box of text, the level button, a section's handle,
      a host's handle, a sketch's grab, the toolbar, the view cube, else the view), followed by the mouse's press, a box by
      keys (which starts only where the press is the view's, as a dragged box does) and J.
    - **J lands only where the hover is the element** and a press would be the view's, a face offering its four largest
      triangles as seen, and works its places out afresh after any change of the camera, the view's size, the scene, the
      filter or what's shown.
    - **A held arrow's repeats are counted, not timed**: the host says a press is a repeat (a key-down with no key-up
      between), so the speeding up is the same at any platform's repeat rate.
    - **A new scale keeps the pointer over the same point of the model** (its device-independent place); a smaller view
      keeps it inside; either way what's under it is found again, as after a box by keys. Brought out with the list under
      the pointer open, it goes where the rule above says, the list keeping what it has stepped to.
    - **The crosshair is drawn last**, over every other overlay (WCAG 2.1's 2.4.7).

    *Done* (piece A, `feat/pick-by-keys`, 4 December 2026): the session's pointer (`ViewerSession.Pointer.cs`), its
    crosshair drawn by the shared renderer (so the browser draws it too), the click and box by keys through the mouse's
    own, J, and the list under the pointer's steps; nothing in the app yet, so `MouseByKeys` keeps its gaps until piece B.

    *Done* (piece B, `feat/pick-by-keys-b`, 4 December 2026): **K** (`view.pointer`, "Pick with the keyboard" in the palette)
    and the pointer's own keys as rows of the **keyboard pointer** context (`KeyContext.Pointer`, `"pointer"` in the files,
    "the keyboard pointer" on the keys page; **B** `view.pointer-box`, **J** `view.pointer-jump`, each a palette command
    saying why not while the pointer is away); **as in Onshape, W** for the box, Swarf's own B given away to the set's
    Parallel by the rule that a key of Swarf's own in the pointer's context gives way to a set's key in any context active
    with it (`KeyTable.Worked`); the arrows and Enter fixed there. The window's modal owner (`ModelView.PointerKey`, ahead
    of Enter's pending owners): the plain arrows, a held key's repeats counted by the window (a key-down with no key-up
    between); Enter with Shift, Alt, Ctrl or Cmd as a click with them; the list under the pointer's Up, Down, Home, End and
    Enter, for the mouse's maker too, with the 3D view focused. Esc's order as above. The status line's words, and the
    hover moved by a key heard once where it lands (`ModelView.PointerSaid`, through the announcer), a jump never heard for
    the places it passed over. *Changed* (piece B's review, 4 December 2026, *proposed*): the pointer's keys act only with
    the view's **surface** focused (`ModelView.IsSurface`); **while the list under the pointer is open, Enter is the
    list's**, picking the entry stepped to or nothing, never repeating; Enter's keys are a click's on the desktop's own
    terms, so **on a Mac Cmd+Enter toggles a box's catch and Ctrl+Enter opens the menu**, as Cmd+click and Ctrl+click do
    (a box takes no Ctrl+Enter there, said, as a Ctrl+drag orbits; the box's words name Cmd+Enter);
    the pointer's coming out and going away are said ("Keyboard pointer out, on face 5", "Keyboard pointer away"); over
    the toolbar, the level button, a handle, the box of text or the view cube the words say what Enter would press there,
    never "nothing"; a held key's repeat is a press of a key not let go **within 2.5 s** of its last (Avalonia 12.1.6
    marks no press as a repeat; macOS's slowest first delay is about 1.8 s), so a key-up the window never saw doesn't speed
    a press long after. `MouseByKeys` names the pointer's commands for picking, a box and the list. The sweep
    (`KeyPointerKeysTests`) over every set, head and platform, and the pointer's rows pressed on the UK, German and French
    layouts. Elements are said by kind and number ("face 3") until piece C's measured words.

    *Done* (piece C, `feat/pick-by-keys-c`, 4 December 2026, *proposed* where the design left it open): **Shift+K**
    (`view.elements`, "List the faces, edges and vertices") opens **the list of faces, edges and vertices** under the view,
    the focus in it (`ElementsPanel`): by shape where several are shown, by **body** where a part has several (each named
    as the bodies list names it, those hidden in the view left out), then **Faces**, **Edges** and **Vertices**, each
    with its count, the (first body's) faces open to start with; each element a `ListRow` named by **its measured words**
    (`Measuring.ElementWords`, C25's exact shape: "face 3: flat, 40 mm × 30 mm, facing up", "face 7: round, Ø12 mm",
    "edge 2: line, 20 mm, along Z", "edge 4: circle, Ø12 mm", "arc, Ø12 mm, 9.42 mm long", "vertex 4: at (20, 15, 10) mm";
    where Kerf can't measure one, its kind and why, never a number that might be wrong), ", picked" where it is; **Right**
    opens a row (a heading's elements; a face's edges, an edge's faces and ends, a vertex's edges, from Kerf's topology,
    `ShapeGraph`), **Left** folds it or goes to its heading, **Enter** picks the element alone and **Space** adds it or takes
    it away, through the view's **one pick handler** (`ModelView.OnPicked`, which the mouse's click, the keyboard pointer and
    the list all reach), so choosing a selector's edges, Model edge and the picks behave as a click; **Esc** closes it, the
    focus back on the view. The row with the focus is **the view's hover** (`ViewerSession.HoverOn`). A box above finds by
    kind, by **the kind of surface or curve** (flat, round, line, circle; no measuring, so quick among thousands) or by
    number; sizes aren't searched, as every element would have to be measured. To a screen reader it is a list (`ListPeer`)
    whose selection is the row with the focus. **Rows are made only as scrolled to** (a virtualising panel) and words worked
    out only then, kept per shape: measured on this Mac, headless, a part of 300 bodies and 1,800 faces opened in 33 ms with
    settling, End to its last row 22 ms, every face found at once (2,400 rows listed) in 51 ms, a screenful of rows made
    each time. **The same words** name the
    entries of the list under the pointer (`ViewerSession.ElementWords`) and the keyboard pointer's hover. Its kind in the
    table of whose keys are whose is the problems list's (`AboutTheNode`, keeping the arrows, Enter, Space and Esc). The
    script for the NVDA and VoiceOver sessions is `docs/accessibility-trial.md`. *Not done*: F and N acting on the row with
    the focus (one-character keys act only with the view or the graph focused).
    *Changed* (piece C's review, 4 December 2026, *proposed*): **a pick from the list is no click**: it records no click
    point and leaves the last real one be, which Hole here uses only where the one face picked is the face clicked; a face
    picked from the list alone goes to its centre (or asks for a click where the centre isn't on the face), as after a
    box; the keyboard pointer's click keeps its real point. Where the filter takes away the row with the focus, the first
    kind it allows opens with the focus on its first row, and why is said ("Only edges can be picked now"). **Only what the selection filter lets be picked is
    listed** (and of an element's neighbours only those), the first such kind open to start with, built again when the
    filter changes (choosing begins or ends), so Enter on a row is exactly a click. A flat face says **its holes** ("with a
    hole", "with 2 holes"); **a mesh's elements** are said as Measure says them ("a mesh: its faces aren't measured one by
    one"); where Kerf can't measure an element the row says "not measured: Kerf couldn't measure this face", **Kerf's own
    reason its help**, never its name. Each element's row ends with **its place among its heading's rows** ("3 of 24"), as a
    drawn list's places aren't told to a screen reader, numbering from 0 as Kerf does. **A peeled face, or one wholly cut
    away by the section**, is listed (the list reaches what a click can't) and says so. Closing the list finds what's under
    the pointer again.
  - **The Single-letter keys switch**, swept: off, no key of one character acts in any set, context, head, platform or
    focus; every command whose keys are all of one character is in the palette.
  - **The physical keys with three layouts**: UK, German and French written out as Windows gives them (Key, what a plain
    press types and what one with Shift types, by place; Microsoft's KBDUK, KBDGR and KBDFR), every letter, figure and
    punctuation key of the view and sketch mode pressed on each, Swarf's own and the sets', and seen to reach its command;
    each shown by its layout's label once pressed. **Mended** with it: a polygon's sides and a pattern's count step by
    whatever key types + or - on the maker's layout too (a French keyboard's - is its 6 key), not only by a US keyboard's
    places. A figure on a French keyboard starts a size with Shift, as it types it; alone it is the key in that place.
  - **The guide's pages from the tables** (`KeyGuide`, written by the docs tool): **Swarf's own** (reference/shortcuts,
    its mouse paragraph now made from Swarf's own preset's rows, as it said a left drag orbited after keys step 3 made it
    box); **a page for each set** (reference/key-sets/…: its keys with what each does and why, what of Swarf's own then
    has no key or another, what a narrower key hides, where a key can't act with another way in); **Navigation and the
    mouse** (reference/navigation: the presets' table, the options over every preset, every mouse action by keys with its
    gaps, and the first run's answers). Each carries the trademark line, one string with the keys page's
    (`KeyGuide.Trademarks`). A test reads each page back against the tables. The "Coming from…" pages are a later lane's.

  *Done* (keys step 2, `keys/view-commands`, 2 December 2026): Swarf's own keys are the common core's, every row above
  (`SwarfKeys.Rows`, each with its why), and the "Today" column is history. The keys a maker's hands knew that now do
  something else: in the view H (peel, now V; H adds a Hole), I (isolate, now "."; I pins a measurement), M (pin, now I;
  M adds a Move), and with the 3D view itself focused the arrows, Shift+Up and Shift+Down (they selected nodes; the graph
  keeps them) and Enter (it named the node; F2 and Enter in the graph still do); in sketch mode T (tangent arc, now
  Shift+A; T trims), Shift+A (three-point arc, which has no key now), O (slot, which has no key now; O offsets), E
  (fillet, now Shift+F; E is Equal), I (mirror, now M; I pins), X (trim, now T; X extends) and D (extend, now X; D
  dimensions). New keys: E, Shift+W and S in the view; Q, D, H, V, E, Shift+T, Shift+P, Shift+N and Shift+O in sketch
  mode; and the views' (below). *Proposed* (keys step 2, the lane's own choices, for the owner):
  - **The view's commands the key sets need**, each a palette command with its reason why not and a place in the view's
    menu (its submenus **Views** and **Move the view**): **Front view** to **Isometric view** (`view.look-front` …
    `view.look-isometric`; `view.back` was already Previous view), **Look square at the picked face** (`view.face-on`),
    **Fit the selection in the view** (`view.fit-selection`), **Zoom in** and **out**, **Orbit the view left by 15°** ("orbit", so typing "turn" still finds Rotate first) and
    the rest (`view.turn-left`, `-90`, `-5`), **Pan the view left** and the rest (`view.pan-left`), **Section, on or off**
    (`view.section-toggle`), **Choose a view…** (`view.choose`), **Hide or show what's picked** (`view.hide-picked`) and
    **Repeat <command>** (`edit.repeat`).
  - **Which way the standard views look** (Swarf is Z up): Front along +Y with X to the right and Z up, as the view
    cube's FRONT; Back along −Y; Left along +X; Right along −X; Top down Z with Y up the screen; Bottom up Z with −Y up
    the screen (the turntable's way of looking up, and the cube's BOTTOM label); Isometric from (+X, −Y, +Z). The guide
    says so, and that a Y-up program's front faces +Z. The roll's seam is `ViewerSession.Look` (and the cube's click): a
    standard view sets the roll to nought there once the camera has one (the roll ruling, keys step 3).
  - **Looking square** at the one face picked: along its normal where it was clicked (else the middle of its largest
    triangle), from the side the view sees it, upright, the zoom kept; pressed again, from the other side. An edge, a
    vertex or several faces say why.
  - **Fitting the selection**: the picks' box, else the selected nodes' shapes as drawn, from where the view looks; with
    neither, why.
  - **Turning and zooming by keys**: an arrow turns the view as a drag that way does, about the point in the middle of the
    view at the depth of the model's centre (Right as a drag to the right, Up as a drag upwards), the tilt stopping at
    straight up and down as an orbit's does; 90° turns animated, 15° and 5° at once. A zoom is one wheel step towards the
    middle of the view, whichever way the maker has the wheel turned. A pan by keys is a scroll's step (50 pixels). Each
    is a step from where the view was going, and a run of them one step back, as the wheel's is. The 5° turns have no key
    of Swarf's own (the Onshape set's Ctrl+arrows, keys step 4).
  - **Pan by keys** (point 8): Ctrl+arrows on Windows and Linux, a row that is no key at all where macOS or the VS Code
    viewer keeps them (`KeyRow.OnlyWhereFree`). Ctrl+Shift+arrows stay Move the node alone (owner, 24 November 2026), so
    on a Mac the pan is the mouse's and the palette's only: a gap for keys step 5's "every mouse action reachable by a key".
    *Closed* (keys step 5): Ctrl+Shift+arrows pan with the 3D view itself focused (below the key sets).
  - **The section by a key** (Shift+X): with none, a section square to the axis nearest the line of sight, through the
    model's middle, cutting away the half nearer the eye; with a section plane or box, none. A section square to a picked
    face at any angle is for later (the roadmap).
  - **Repeat** (D7) starts again the last palette command that adds a node of an operation (Hole here is a Hole's, Sketch
    here a Sketch's), a starter sketch, a placement, or a sketch's constraint or dimension, whichever way in ran it (the
    palette, a menu, a key, the picks' panel and toolbar); never toggles (suppress, hide), moves of a node, undo, redo,
    delete, save, a view or a selection. It is the window's view state, never the store's. It runs the command as it is
    now, so its reason and its questions are today's: where the command now refuses (a node beside a sketch in sketch
    mode), that reason is said and nothing changes. With nothing yet, while a question waits, while choosing or while a
    shape is drawn, Repeat says why. Its title names the command ("Repeat Fillet"), it is the first entry of every menu of
    the view (sketch mode's included), and the status line says "Repeated: Fillet" for six seconds, whatever lands
    meanwhile, with the command's own words where it said what it chose ("Repeated: Distance (straight line) added; …").
    A constraint or dimension put on from the sketch's bar counts as from the palette (the review, round 2). **Only what
    landed counts** (round 3): a command recorded for Repeat, and "Repeated:" said, only where the graph changed, so a
    refusal is never what Repeat starts again nor said to have been done.
  - **Hide or show what's picked** hides the bodies the picked faces, edges or vertices are on, whole, as each body's eye
    does (Peel hides one face), and says which; with nothing picked it shows again the bodies it hid last, and says which,
    or that they aren't hidden any more (deleted, changed or shown already). Hidden bodies are view state, not undone: an
    undo that brings a deleted body back brings it shown. What it hid is kept for its document only: another opened, or a
    new one, has nothing of it to show.
  - **The chooser of views** is the palette's follow-up choice (as a polygon's sides): the seven views and Look square,
    each with its key, searchable, from the keys alone, and offered where nothing can be drawn over the view (C17).
  - **D dimensions what's selected** with the size that fits it: a line's length, an arc's radius, a circle's diameter,
    an ellipse's major radius, two points' or two parallel lines' distance, two lines' angle. As it is a guess, the
    status line says which it chose and what else would fit ("Distance (straight line) added; Horizontal distance or
    Vertical distance from the menu instead."), only where it landed: refused (two points on top of each other), the
    bar says why and nothing says "added"; with nothing that takes one, D says why. **Q** makes the one line, curve
    or point selected construction or not; with nothing selected it switches the bar's Construction; anything else
    selected (several things, a line's end, a constraint, a model edge) is said, and nothing changes, never the bar's
    switch quietly (the review, round 2).
  - **The palette opened by a key** doesn't type that key's own character into its search when it follows (a browser
    sends it after the key): only that character (what the press typed, Shift+1's "!" where Shift+1 opens it), within
    half a second, and only before a key comes down in the box.
    Opened any other way, nothing typed is lost.
- *Settled* (owner, 1 December 2026, before 1.0; it replaces point 6 of the keys batch): **the view can roll.** The camera
  gains a third angle, a **roll** about the line of sight, on top of its turn and tilt. Orbiting is still a turntable's,
  but a drag is read in the rolled screen's directions, so orbiting while rolled follows the screen as the maker sees it.
  **Alt+Left** and **Alt+Right** roll 15°, **Alt+Shift+Left** and **Alt+Shift+Right** 90°; the SOLIDWORKS preset adds
  **Alt+middle drag**; a Mac's **rotate gesture** rolls. **Level the view** takes the roll away and nothing else (moved
  there smoothly, the angle, zoom and pivot kept): **Alt+Up** by default, an entry on the view's menu, and a **level
  button beside the view cube**, shown only while the view is rolled; the cube tilts with the roll, and the status line
  says "Rolled 30°". The standard views (Shift+1 to 7, Home, a face of the cube) set the roll to nought; **N** looks
  square at the face in the upright frame first, and N again (or Alt+Shift+arrows) turns it in 90° steps; fit, zoom and
  orbit keep the roll. Alt+Left is tried in Chrome, Firefox, Safari and the VS Code viewer; a head that can't hold it
  rolls by **Ctrl+Alt+Left** and **Ctrl+Alt+Right**, which its keys page says. vision.md's camera says it in the owner's
  words.
  *Done* (keys step 3, `keys/navigation-table`, 2 December 2026), with the navigation table: each of the roll ruling's
  points but the browsers' rotate gesture (later) and the VS Code viewer's keys (it has none yet: keys step 5, *done*). Nothing was
  tried on a real mouse, trackpad, browser or keyboard; every press, drag and gesture is raised headlessly. *Proposed*
  (keys step 3, the lane's own choices and words, for the owner):
  - **The rows** (`Navigation`, `DragRow`): a drag with these buttons and exactly these keys (Shift, Ctrl, Alt) does
    this; with no row for the keys held, the buttons' row with none (Alt with a right drag still orbits in Swarf's own);
    with no row for the buttons, nothing (a right drag in Fusion, SOLIDWORKS and Blender; a still right click is the menu
    in all). The keys are those held as the first button went down; the buttons are those down as the drag passes the
    click's slop, so a second pressed before then makes a chord (FreeCAD's middle with left), and one pressed after is
    ignored, its release too. The drag holds until the last of its buttons is let go, whatever keys come and go. A chord
    is never a click. On a Mac, Ctrl with the main button is the platform's right button, so its drag is the right
    button's. **Swarf's own and "as in Onshape" have the same rows**, kept under both names, and a test holds them equal.
    The keys page's line under the choice is made from the rows, so it never says other than they do. Names: **Swarf's
    own**, **As in Fusion**, **As in Onshape, Tinkercad and Shapr3D**, **As in SOLIDWORKS**, **As in Blender, Creo, NX and
    SketchUp**, **As in Plasticity**, **As in FreeCAD (CAD navigation)**; kept as `swarf`, `fusion`, `onshape`,
    `solidworks`, `blender`, `plasticity`, `freecad`. A key kept by an earlier build (`right-orbits` and the rest) is said
    once, and Swarf's own used and kept in its place; never mapped (owner, 2 December 2026).
  - **The box** (D5): a plain left drag boxes, from empty space or from a face, in every preset; a box with no keys held
    as it began **replaces** the picks, with Shift **adds** to them, with Ctrl (Cmd on a Mac) **toggles** each thing it
    caught (Ctrl wins over Ctrl+Shift), by the keys held as it began, never those held as it ended (`BoxPicks`, the one
    rule for the app, choosing a step's edges or faces, sketch mode and the VS Code viewer). A still left click, Shift or
    not, is a click. **The left button's one rule**: with Shift or Ctrl among the keys held, a box; otherwise (none, or
    Alt alone), the plain left drag's: a box, or with **Left drag orbits** (`view.left-orbits`) an orbit. **The mode
    decides first** (`ViewerSession.LeftDragIs`; the review, owner, 2 December 2026: Left drag orbits yields to sketch
    mode): in sketch mode, with the Select tool and the sketch's plane known, a box selects the sketch's own lines, curves
    and points the same way (left to right those wholly inside, right to left those it crosses, each judged by its run of
    points as drawn, by the selection as the box lands); with any other tool (Model edge too), or before the plane is
    known, and while picking a reference image's two points, the drag is the tool's: nothing moves and no box is drawn,
    the tool's preview follows the pointer (`PlanePointer`), and where it is let go is a click. In sketch mode a box is
    never the model's picks. On a Mac the keys page names Cmd and Option where others read Ctrl and Alt.
  - **A zoom drag** (Fusion's Ctrl+Shift+middle, SOLIDWORKS's Shift+middle, Blender's Ctrl+middle) zooms towards the point
    under the pointer where it began, a wheel's step for every 50 pixels; **dragged up, in**, for every preset (‡: no
    program's own way was confirmed; owner, 2 December 2026). **A roll drag** (SOLIDWORKS's Alt+middle) is a dial turned
    about the middle of the view: the model turns as the pointer goes round it. Each is one step back.
  - **A double click of the middle button** fits everything in the view (the common core's mouse table).
  - **A drag the head loses** (its capture lost, the window losing the focus, a browser's `lostpointercapture`) ends where
    it is (`ViewerSession.CancelPointer`): a box drawn picks nothing, a tool's drag clicks nothing, and the next press
    starts afresh; a handle, a grip or a sketch's grab is left to its own release. A mouse's back and forward buttons do
    nothing while a drag is under way, on every head.
  - **A preset kept that Swarf hasn't got** is said once: Swarf's own is used and written over it, which the message says.
  - **The trackpad** (`view.trackpad`; `view.scroll-pans` is gone: a kept `yes` is said once and cleared, never taken as
    the trackpad, whose two fingers orbit where it panned): two fingers orbit as a drag of 50 pixels a step does, about
    the point under them as a run of them begins, the rolled screen's way; with Shift they pan; Ctrl with the scroll (a
    pinch, as Windows and the browsers send it) and a Mac's magnify zoom, in as the fingers part whatever the preset's
    wheel; Alt with it still lists what's under the pointer. A run of them is one step back. The first-run question on a
    Mac ("Trackpad or mouse?") is keys step 5's (*done*).
  - **The browser's buttons** (the roadmap's "to check"): a mouse's back and forward buttons step through the camera's
    history, as the desktop's do, and the browser's own Back and Forward are stopped (their presses and releases
    `preventDefault`ed); any other button (a pen's eraser) is ignored, never taken for the right button
    (`BrowserPointer`). A second button pressed or let go during a drag reaches the view (the Pointer Events chord rule).
    Not tried in a real browser: whether Firefox honours the stopped Back is unknown.
  - **The VS Code viewer** takes `swarf.viewer.navigation` (the seven keys) and `swarf.viewer.trackpad`, sent when it
    opens and when they change; a key it hasn't got is a VS Code warning and Swarf's own is used. There is no desktop
    `swarf show` viewer, so nothing else reads the machine's preferences.
  - **The roll** is the camera's third angle (`CameraPose.Roll`), **positive turning the model clockwise as seen**.
    `Camera.Right` and `Up` are the rolled screen's, so drawing, picking, panning, the cube and the handles follow; an
    orbit turns about Z and tilts about the level horizontal (`LevelRight`), given the drag as it would be on the level
    screen (`Camera.Level`), so the model turns the way the maker sees the pointer go, the arrows' turns and a trackpad's
    orbit too. Fit, zoom, orbit, pan and the arrows keep the roll; the standard views, Home, the cube's faces, looking along
    a direction (sketch mode's look at its plane) and a double click on a face are upright. Steps of 15° that come round
    to level are level exactly.
  - **The roll's commands and words**: **Roll the view left by 15°** and **right** (`view.roll-left`, `view.roll-right`;
    Alt+Left, Alt+Right), **Roll the view left by 90°** and **right** (`view.roll-left-90`, `view.roll-right-90`;
    Alt+Shift+Left and Right), **Level the view** (`view.level`; Alt+Up; with no roll, "The view isn't rolled, so
    there's nothing to level."); quarter turns animated, smaller ones at once, a run of them one step back. The rolls are
    in the view's menu's **Move the view**, and Level the view in the menu itself. The **level button** ("Level the
    view") is drawn by the viewer under the cube while rolled, in both heads and the VS Code viewer; a click on it levels.
    The status line says **"Rolled 30°"**, anticlockwise with a minus sign ("Rolled −15°"), in whole degrees, while rolled,
    and so does the VS Code viewer's. The level button is on top of whatever is under it: a left press there is the
    button's, never a sketch's grab or a handle's, a right click there opens no menu, and a problem's mark under it isn't
    hovered.
  - **Alt with the arrows, with the 3D view itself focused, are the view's**, all of them, ahead of the node's moves on
    the same keys, which the graph keeps (the roll ruling; D6's keys of a list; the review, owner, 2 December 2026: one
    rule, not three exceptions): Alt+Left and Right roll, Alt+Up levels, Alt+Shift+Left and Right roll a quarter, and
    **Alt+Down, Alt+Shift+Up and Alt+Shift+Down** (`view.alt-arrows`, "Say what Alt with the arrows does in the view") do
    nothing to the model and say on the status line "The view has nothing on that key: Alt+Left and Alt+Right roll it and
    Alt+Up levels it. In the graph, Alt with the arrows moves the node." (the keys as they are now). **Ctrl+Alt+Left and Right stand in** (`KeyRow.StandIn`) only in a
    browser on Windows and Linux, whose Back and Forward are Alt+Left and Alt+Right, beside Alt+Left and Right, which
    Swarf asks the browser to leave to it: neither was tried in a real browser, and the keys page says so. Ctrl+Alt with
    the arrows is also GNOME's workspace switch and, with some Intel graphics drivers on Windows, turns the screen round;
    Level the view and the palette are the other ways in.
  - **N's steps** (*settled*, owner, 2 December 2026; it reconciles two rulings of 1 December, the keys batch's "again
    flips it", Onshape's, and the roll ruling's "N again turns it in 90° steps"): N looks square at the
    picked face upright; again, rolled 90°, 180° and 270°; then from the other side, upright, where the steps go on
    (`ViewerSession.SquareAgain`, the one place). Rolled to anything but a quarter turn, N again is upright.
  - **A Mac's rotate gesture** rolls, its delta taken as degrees anticlockwise as macOS gives them, the model turning with
    the fingers: not tried on a real trackpad, as Avalonia's units for it aren't documented.
  - *Later* (the roadmap's keys entries): the 3D mouse on Linux (libspnav) as a lane of its own; the first-run trackpad
    question with keys step 5's (*done*); the browsers' rotate gesture (Safari's gesture events; Chrome and Firefox give none); the
    roll's and level's keys in the VS Code viewer, which has no keys yet (keys step 5, *done*).
- *Proposed* (22 November 2026, the roadmap's phase 3, "handles and placement"; `view/handles-and-placement`): **the
  selected node's handles, on one pattern for every tool.** No change to the file: handles are never saved or undone.
  - **Declared by the parameter** (`Parameter.Grips`, C11): from the node's inputs as the evaluator gave them, where the
    value is nought, which way it grows and how much per millimetre (`Grip`, three kinds: **along** a direction, an
    arrow; **across** an edge into its face, an arrow whose tip is where the rounding or bevel begins, a fillet's radius
    r reaching r / tan(θ/2) along a face where the faces meet at θ; a **turn** about an axis, a ring). Built: an Extrude's
    Distance (along its profile's normal, into the material for a cut, the tip at half for Symmetric), a Fillet's
    Radius, a Chamfer's Length, an Offset's Distance, a Move's By (three arrows, X, Y and Z, each writing its part), a
    Rotate's, a Revolve's and a Pattern round a circle's Angle, a Pattern in a line's Spacing. The view keeps no list of
    operations.
  - **Legible, or not there** (the review, 22 November 2026): a handle is drawn, hit and dragged only while it is
    legible: an arrow at least 20° from the line of sight, a ring's plane at least 20° from edge on and its narrower
    half-width at least 24 pixels. Otherwise it isn't drawn and takes no press: a press there is the model's, exactly as
    with no handle; its value is still the arrow keys', the palette's **Change … in the view** and its box's. An arrow's
    head starts 16 pixels beyond its tip **measured on screen** along the arrow as seen, and no press within 16 pixels of
    an arrow's tip (or a ring's knob or centre) takes a handle, so a click on the face it stands on, or near it, is always
    the face's. The 20° bounds what a pixel can do: at most 1 / sin 20° (2.9) times a pixel square on, while a snap step
    is at least 6 pixels square on, so a pixel moves the value at most half a step and no drag writes a value the
    pointer didn't visibly reach; a move while the handle has stopped being legible (the wheel turned while held), or a
    ring's with the pointer within a quarter of its radius of its centre, moves nothing.
  - **The press, the drag and the keys.** A left press within 8 pixels of a legible handle's drawn shape takes it (never
    the camera, a pick or a box); anywhere else a left drag orbits as before, and the right button and every navigation
    preset are untouched; the toolbar beside the picks, drawn over, keeps its buttons. A drag is read as the point on
    the handle's line nearest the ray through the pointer (a ring: where the ray meets its plane), from where it was
    pressed. **Snapped** in the unit its number is written in (else the document's) to the smallest of 1 or 5 times a
    power of ten that is 6 pixels or more there (angles 0.1°, 0.5°, 1°, 5°, 15°, 45°, 90°); **Alt** held, not snapped,
    as Alt draws exactly where clicked in sketch mode. The figure is a decimal written as typed, so what is written is
    what the label shows. **Letting go** writes it, one edit and one undo step, as typing it would. A click on a
    handle gives it the keys: **Up and Right** add a snap step, **Down and Left** take one away, **Shift** ten (each
    press one edit); **Tab**, a figure, a minus or a decimal point opens a box at the handle, read as the inspector
    reads a value (names, sums, units), **Enter** keeping it and **Esc** leaving it; the palette's **Change … in the
    view** does the same from anywhere, so a maker who can't drag isn't shut out. Until a handle is taken no key does
    anything else; a question's first Tab still wins (C26).
  - **Esc's order gains two owners:** a handle being dragged comes first, before the banner (the pointer is held in the
    view, and nothing was changed, so nothing is put back: the saved file is byte for byte as it was); a handle that
    has the keys is let go just before the picks.
  - **Refused mid-drag** (decided once, for every handle; as built): the handle turns the error colour and its label and
    the status line say the node's words before it is let go, the last shape that worked staying shown and said to be
    so; letting go writes the refused figure with its error, as typing it would, and it is one undo away.
  - **The commands' one shape:** **Change … in the view** (one for each handle) and **Move in the view** are always in
    the palette, unavailable with the reason where they can't be done (several selected, sketch mode, choosing, a
    function's body, a step still being worked out or suppressed, a value worked out from others, a step with handles of
    its own, a node that is neither a solid nor a mesh). A mesh's Move has its arrows, and Move in the view adds one.
  - **A Fillet's or a Chamfer's arrow** lies on the larger of the two faces beside its first edge (a Chamfer's first
    face, where it has one), and where they are the same size on the one facing more nearly up: a rule of the model, so
    it doesn't move as the view turns.
  - **Driven:** a parameter given by a plain Number is written there, and the hovered handle says so before the drag
    ("Drag to change depth, which extrusion1's Distance takes"); one worked out (an expression, a Calculate, a
    function's input) has no handle, and the view's description says what drives it.
  - **Editing a Move against adding one:** a selected Move's arrows edit its By; a selected solid with no handle of its
    own shows the same arrows once asked for (the palette's **Move in the view**; Esc or another node selected puts them
    away: arrows always there at a part's middle took the clicks meant for its faces, which the existing click tests
    caught), and they add a Move after it by how far it was dragged, one undo step, selected, so the next drag edits that
    Move and never stacks another; the view keeps its camera through the add. The hovered handle says which ("Drag to add a Move after box1,
    moving it along X"; "Drag to change moved1's By along X").
  - **No holds at the store:** a drag is view state until it is let go. What it shows is worked out beside the state
    (`AppStore.Preview`, the evaluator's cache shared), the dragged node's own result shown at once and the rest of the
    model marked stale until it is worked out (C17); an edit to the document meanwhile (an assistant's, a reload, an
    undo), another node selected, sketch mode or choosing ends the drag, said ("The drag on Distance ended: …").
  - **Seen and heard** (C26): the view's description says what its handles change and what can't be, with why; the
    typing box is named ("The value of extrusion1's Distance"); what letting go did is said once, never as it moves.
- *Proposed* (23 November 2026, the roadmap's phase 3, "handles and placement"; `view/triad-rings-and-squares`): **the
  triad, and a Box's sizes and a Hole's Depth by handle.** No change to the file.
  - **The triad** is **Move in the view**'s, on any solid or mesh, asked for as before: three arrows along X, Y and Z,
    three **squares** between them in XY, YZ and ZX (each writing two figures of a Move's By at once, its first along
    the first letter, its second along the next), and three **rings** about X, Y and Z **through the middle of the part's
    box** (the bounding box's centre, rounded to what is shown, so the Rotate is written about exactly the point its ring
    was drawn about). A ring about an axis the middle stands on writes that axis as it is (`Z`); any other writes
    `axis.through` it (`Z through (30 mm, -12.5 mm, 5 mm)`). The pivot is a figure, as a Move's By is: a part changed
    upstream later turns about the point written, not its new middle.
  - **One rule for adding or editing**, Move in the view's, through one command (`Commands.AddPlaced`, its arguments
    now a list) and so one rule for a List's item (`Commands.InItsPlace`, `Holds`, `Beside`): a Move's own arrows and
    squares edit its By; a Rotate's own ring edits its Angle; on anything else the arrows and squares add a Move and the
    rings a Rotate after it, one undo step, selected; a node is never added after one of its own kind (refused, saying
    to drag its own). **The triad is carried over to the node added**, so a drag straight after an add, on any of its
    handles, edits what was added and never stacks a second. A Rotate shows its own ring and no other (the brief's "a
    solid that is not itself a Rotate shows three rings"), and its arrows and squares add a Move after it; a Move shows
    its arrows and squares and its rings add a Rotate after it. *Changed:* Move in the view is now offered on a Move and
    a Rotate too (it was unavailable, "has handles of its own"), since the triad adds there what they have not got.
  - **What is drawn, so a part isn't buried:** nothing of the triad until asked for, as before; a Move's squares only
    with it (selected alone, a Move shows its three arrows, as before), since squares sit over the part's middle where
    its faces are clicked; while the triad is up the node's other handles (a Box's sizes, an Extrude's Distance) are put
    away, as they'd stand on its arrows. Arrows and squares are sized on screen (a square from 22 to 40 pixels out along
    its two ways: clear of the middle's 16 and of each arrow's line by more than the 8 of a press's reach); rings are
    sized by the part (half its box's diagonal) and **put away where they would cross the arrows' heads** (a ring of
    the triad is drawn only where its radius on screen is at least 60 pixels: the heads' 52 and a press's 8). Labels
    show only on the handle hovered or held, there being more than three.
  - **Legible, or not there**, as for every handle: a square is drawn and taken only while its plane is 20° or more from
    edge on, a ring as before; seen edge on, a press where it would be is the model's (tested from above: where the
    rings about X and Y lie edge on, beyond the arrows' heads, a click picks the top face). A square seen edge on always
    lies along an arrow's line, so where that arrow is legible the press is the arrow's.
  - **Keys and typing:** a square clicked takes the keys: Right and Left change its first figure by a step, Up and Down
    its second (Shift ten), each press one edit; Tab opens the box at it for its first figure, **Tab in the box keeps
    that figure and goes on to its second**, Enter keeps both as one edit (Enter on the first keeps that one alone). With
    the triad up, the palette has **Move along X in the view**, **Move in XY in the view**, **Turn about Z in the view**
    and the rest, each opening the box at its handle, so a maker who can't drag reaches what a drag does. **Move in the
    view** is on the node's menu too.
  - **The triad is aligned to the world, never to the part.** Reading a part's own axes would fall out of what Rotate
    and Place against record (`Operation.Rigid`, as the print checks follow a face), but writing a drag along them
    would not: a Move's By and a Rotate's axis are written in the world's frame, so a drag along a turned part's X would
    write three figures no one typed (cos 30° of a millimetre), and its rings would write a rounded direction. Not built.
  - **A Box's sizes** are arrows out from its middle to its +X and +Y faces (the tip at half the size, as a Box is
    centred across them) and from its base to its top (from its middle, at half, centred), each **standing clear of the
    box** (`Grip.StandsClear`): where its head would lie over the box as seen, it isn't drawn or taken and the face
    under it is picked (a box's faces are picked far more often than its sizes dragged; looked down on at 45°, the
    height's head over the top is put away, and from the front it is beyond the top and taken). The arrow held stays
    held wherever its head goes. A size dragged to nought or past it is written with its error, as typing it would be.
    Why they were left off before isn't recorded (no grip was declared): this is the reason found.
  - **A Hole's Depth** is an arrow from its first point down the hole, square to the face that point is on, by the
    Hole's own rule (`Holes.Locations`), so it is right for a sketch's points, a point or a list; none where the point
    can't take a hole or the hole goes through. It was left off to keep clear of the threads lane; it touches only the
    Depth's declaration.
  - *Changed after the reviews* (23 November 2026): **a handle shown without being asked for takes a press over the
    model only on its own drawn pixels** (C17's one rule, which replaces the Box's "standing clear" and, after the second
    review, the "giving way" that hid a handle's pieces over the model: a maker looking down on an Extrude saw a floating
    head or nothing). A handle that could never be taken there by its drawn pixels without hiding what is under it,
    lying inside the part wherever it is seen, is **shown only when asked for** (`Grip.Asked`), as the triad is:
    **Change … in the view** in the palette, the node's menu and beside its parameter in the inspector
    (`InTheView.depth`), Esc or another node selected putting it away. **A Hole's Depth is asked for** (its arrow runs down
    inside the part: the review found 3,050 pixels over the faces round a hole taken by it, and a drag there wrote Depth
    19 for 8).
  - The **keys go with a triad handle** to the handle of the node it added that writes the same (a Move's By along X or
    in XY, a Rotate's Angle), so Right, Right, Up on the XY square gives one Move of (2, 1, 0), three edits and three undo
    steps, as the arrow keys always are; for arrows, squares and rings alike.
  - A square's box: **Tab and Shift+Tab go between its two figures**, each kept as typed, until Enter writes both (one
    edit) or Esc drops both; the box left any other way with something typed says it wasn't kept.
  - A square's offsets are set on screen: its edges 22 pixels from each arrow's line **as seen** (a square seen at a
    slant is set further out in its plane, up to 1 / sin 20°), and where a press is within reach of an arrow and a
    square, **the arrow wins**.
  - **In an item's place, named for what it is:** only the part as drawn is `lid_drawn`; a step put in the slot before
    and moved out by the next is named after the part by its operation's stem, as a new node of its kind is named
    (`lid_rotated`, `lid_moved`, `lid_placed`), numbered only where taken; the edit's words drop "as drawn" for it, and
    deleting the step puts that one back in its slot "as it stood before this step". One rule, `Commands.InItsPlace`, for
    the triad and Place against.
  - **A figure is written to the figures the app shows** (`Handles.ShownDecimals`, four, as `NumberValue.Format`), for
    every handle: an Alt-drag that read 37.299992° writes 37.3°. *After the second review:* a figure snapped to a
    **named position** is written exactly (`Handles.Dragged`), so it is still that position when read back (edges in
    line at 4.938272 mm, not 4.9383); only a free drag is rounded. A ring's Rotate **says its pivot** ("turning plate 37.3°
    about Z through (0 mm, 0 mm, 5 mm)"). A shape's box is worked out once for a value and kept (`GripsOf`).
- *Proposed* (22 November 2026, the roadmap's phase 3, "put this on that face" and align; `view/placement-and-align`,
  draft 26): **a part placed against another, on the handle pattern.**
  - **One node, Place against** (`op.place-against`; there was no `op.place`: `sketch.place` puts a sketch on a plane and
    is unchanged). Its **Face** is the lead and the base, as a Fillet's edges are: its selection's `of` is the solid
    placed (C22's shape), so it follows that solid upstream and a suppressed placement hands it on unmoved
    (`HandingOn`). Its **Against** is a face of another node's solid (`OfSolid`). Both are selectors with `expect`:
    the lid stays on the box as the box changes, and a face that goes is the selector's own loud failure.
  - **Three pairs**, the smallest set that covers what makers do: **On it** (faces together, facing each other, centre on
    centre), **Flush with it** (faces in one plane, facing the same way, the part moved only along the normal, so it
    stays beside), **Axes in line** (two round faces' axes one line, centre on centre along it). Edge on edge, corner
    on corner and end on end are the slides' named positions, not pairs. Edge-with-edge and point-on-point pairs are
    not built.
  - **The turn rule** (*changed* after the reviews, 22 and 23 November 2026): **turned as little as possible**, the
    shortest arc from the face's normal (axis) to where it must point; but **wherever it must turn more than 142.5°** (the
    normals within 37.5° of opposite: a lid put on by its top, onto a level face or a roof of 30° or 35°), **first turned
    right over about its own X** (or Y, or Z: the one most nearly square to the face, X first), then the shortest arc the
    rest of the way. Each regime is smooth within itself; the answer changes only at 142.5°, a slope of 37.5° no one draws (a third
    review: at 150° it fell on a 30° roof, landing one way at 30° and the other at 30.0001°), where a
    part's end can go from one side to the other (a bracket put on by its top onto a face tilted 37° and 38°: its lug
    goes from +X to −X along the face). (The second rule's band of a millionth of a radian put that change at a tilt of
    0.001°, and the first rule's at a hair: both found by the reviews.) (The first rule, keeping
    +Z up then X then Y, chose between them at a hair's width: a face tilted 1e-7° spun the part a quarter or a half turn.)
    Read from the two directions alone, never from a face's parameters or edge order. The part keeps its own way round
    when the other part turns about that face's normal (no steady direction in a face is read: its edges aren't steady,
    and a principal direction of its shape is none for a square or a disc); **Turn** sets it, a turn about the other
    face's normal (the axis), anticlockwise seen from outside it.
  - **In an item's place** (*proposed*, 22 November 2026, after the review): a step added to an item of a List or a
    Group (a Place against, a Move dragged in the view: `Commands.InItsPlace`) takes the item's slot and name, so the List
    shows and exports the part once, as it now is, and `parts[1]` or `parts.lid` reaches it; the item as drawn moves to
    just before the outermost List or Group, named `lid_drawn`. The rule for what follows is D2's for any step added: a
    reference by id after the step, in its block, now uses the step (a later item's Move of the lid, a Cut by it), said,
    each able to be put back; a reference by id before it or outside the List keeps the part as drawn (the step's own
    Face, a copy after the List); a place or a name in the List means the item, now the step. One edit, one undo
    step, said once. A part in the graph's own chain is placed after it as before. Whether any step added to an item
    should do this is the owner's to decide. (*Decided*, 24 November 2026: every node of a List stays an item, and one
    that is an earlier item's part again is warned of, with Edit it in place and Keep both; C8's "The same part twice in
    a List".) *After the second review (23 November 2026):* only where it is sound: an
    item that uses another item of its List (a Rotate of the lid in the List with the lid) can't leave it, so the step
    goes after it as any step does and the edit says, as a warning, that the List holds both, why and what to do (a
    stated limit, in the roadmap's known faults). A placement placed again is **edited** (its Against, How and, where
    another face was picked, its Face set afresh, found again on the part as drawn; its adjustments set back; said:
    "lid was on box; now on shelf"), never stacked, as a Move's own arrows edit it; a Move is never added after a Move by
    arrows. A part before its target in the List is refused in true words (move it below). **Deleting the step** puts the
    part as drawn back in its slot with its name, the question saying "lid goes back into parts as it was drawn", where
    nothing outside the List uses it; **suppressing** it hands the part as drawn on in the List, shown once, unplaced. A
    Group shows its shape, its last node (C8), before and after alike: one body with nothing selected is its own rule.
    The actions' words name nodes by the maker's names. **A rigid step** (C29; `Operation.Rigid`, with the print checks'
    merge): a Place against declares its turn and move as p ↦ M·p + T, so the face chosen for the bed is carried through
    it exactly; the guard test applies it to a chiral solid on, flush and axes, turned, slid and flipped. "Put on the bed"
    (one face: which way up the part prints) and "Put on that face" (two faces, a move in the model) are offered side by
    side with one face picked, and only the placements, named from the picks, with two.
  - **Adjustments with handles, by declaration** (`Parameter.Grips`): Turn a ring, Slide X and Y arrows along the other
    face's own X and Y (Swarf's frame rule), Gap an arrow along its normal, Along an arrow along the axis; Flip a tick.
    **A grip may carry named positions** (`Grip.Snaps`): a drag within half a snap step of one takes it, and the label
    says its name ("8 mm · edges in line"); Alt still takes none. A named figure is written as a number, so a slide
    snapped to edges in line is a figure, not a rule: centred is held by nought.
  - **Loud:** not one face (`swarf.place-one-face`), not flat for On it or Flush (`swarf.place-not-flat`), not round for
    Axes (`swarf.place-not-round`), both faces of one part (`swarf.place-same-part`), a sketch's face
    (`swarf.wrong-argument`); a target made from the part placed, two parts each placed on the other, refused before the
    node runs, naming both (`swarf.place-cycle`, `Parameter.Apart`), each selection's shape found by the node it reaches,
    a path through a group or a list included (*fixed*, 23 November 2026, with Group these: only a plain reference was
    followed, so a part reached as `group1.lid` escaped the check, and the node ran); a placement that leaves the parts sharing volume
    warns with how much (`swarf.placed-overlaps`: a lid inside its box; touching is right); a slide off the face warns
    (`swarf.placed-off-face`), only where no part of the face is over the other: a lid that overhangs, or is bigger than
    the top, is right and says nothing. The inspector says beside a slide which named position it is at and that it is a
    figure, with where each named position is now. A mesh can't be placed by this (its triangles are no faces a selector takes): Move and
    Rotate place one, Mesh to solid first for this.
  - **Reached by the picks** (`PickActions`, C15's one place): two faces on two parts (Shift+click), the part to move
    first, offer **Put on that face**, **Make flush** and **Align axes**, named from the picks where they can be done
    ("Put lid on box", "Make lid flush with box", "Align lid's axis with box's") in the panel, the toolbar, the menu and
    the palette, each unavailable saying why where the faces
    don't suit (curved, not round, in blocks apart, sketch mode); one face, or faces on one part, offer them unavailable,
    saying what to pick next; more than two faces, or on three parts, say so. The palette has the same three. Each adds
    one node after the later of the two parts, taking the placed part's place for what follows (D2), selected so its
    handles show: one edit, one undo step. The picks now keep the order they were made in (`PickList`).
- **Collections** are Schematiq.Collections (C1), which is lighter and quicker than `System.Collections.Immutable`.
  *Check in spike A:* it trims and runs under WebAssembly (it targets netstandard2.0 and net8.0). *Checked:* it trims
  without warnings and works in WebAssembly, at about half its desktop speed (spike A).

*Added* (*proposed*, 23 November 2026, `tidy/quiet-cases-and-documents`): **a pick is used where it can be reached,
and said where it can't.** **Use for …'s …** gives the selected node a selector of the solid picked on, by reference where
the node can see it, and else by a path through the groups and lists that hold it (`parts.plate`, `kit[2]`;
`Commands.Reach`), naming in the same edit any node the path steps to by name that has none (as Group these does). Where
no path can reach it (inside an if, a switch, a loop or a function the node isn't in, or below the node) the action is
still offered, unavailable, saying why, and the command refuses with the same words: a pick on a solid inside a group was
left out without a word. A click on one of several shapes shown together that no node stands behind (a loop's or a call's
list) says so, where it did nothing. **A handle for each figure of a vector:** a Move's By with a reference or an
expression in one part (`(1 mm, step, 0 mm)`) is worked out part by part for its handles: a figure has its arrow; a part
that is a plain Number writes that Number, as a whole value's does; a part worked out from others has none and says what
drives it, as the view says of any. A square writes two parts into the node, so a Number in either leaves it unavailable.
One Number in two parts (`(step, step, 0 mm)`) has one arrow, the first part's, and the other says that dragging it moves
both. *After the review:* the refusal names a node by its name, else by what it is and whose ("the Box in again"), never
by its place in a block, and gives the one reason that holds: inside a block nothing outside reaches into, or after the
node.

**C16. Look and feel.** *Settled* (owner, 15 November 2026, in roadmap step 3; it was *proposed*). Lucide icons
confirmed. Avalonia's Fluent theme, restyled through a small set of design tokens (colours, spacing, radii, type). Light
and dark. One accent. Inter as the typeface (Avalonia ships it). One icon set: Lucide (ISC licence), unless the owner
prefers another.

- *As built in step 6:* the tokens are in `Kerf.Swarf.Theme.Tokens` (in `Kerf.Swarf.App` until 0.2.0, when they moved to a project of their own, with the icons and `Ui`, for the VS Code viewer): twelve colours, each with a light and a
  dark value, as Avalonia theme resources (background, surface, hover, selected, border, text, muted, accent, text on
  the accent, error, and the two dependency marks), and spacing, radii and type sizes. The viewer's colours come from
  the same tokens. *Since added:* warning, joined, and (0.2.0) the X, Y and Z axes' red, green and blue (each lettered in the
  view, so colour is never all that tells them apart). The theme follows the system's, and the palette can set light or dark. Lucide's icons are
  generated from a pinned release (1.61.0) by `tools/lucide-icons.py`.
- *Settled* (21 November 2026, by the session directing "Closing the gap", and reported to the owner; *proposed* the
  same day, with the bodies' colours, C17): **the bodies' palette** (`Tokens.BodyColours`, light and dark, given to the
  viewer as `ViewerColours.Bodies`): eight muted tints in turn, the first the plain face colour, apart from each other
  in hue and lightness, and away from the accent (what's picked), the hover's peach, a Boolean's tool's red, green and
  blue and the ghosts' grey. Each body is named beside its swatch, so its colour is never all that tells it. Lucide's
  `eye` and `eye-off` were added for its eyes.
- *The logo* (proposed by Claude, 15 November 2026, for the owner to approve or change): a white shaving of swarf,
  a ribbon curled both ways into an S and thinning into its curls, on the accent orange in a rounded square. It is
  the program's icon, the window's, the browser's favicon and splash, and, on a page with a folded corner, the icon of
  .swarf files. Everything is made from one geometry by `tools/logo.py` into `assets/logo`.

**C23. The maker's work and choices are kept.** *Settled* (20 November 2026, with the desktop's safety nets, by the
session directing "Closing the gap" under the owner's terms of 19 November, and reported to him; proposed by Claude
the day before). What a maker would be upset to lose is kept, in both heads, and losing it is never silent.

- **Autosave writes a recovery copy, never the maker's file.** Saving stays the maker's act. `Autosave` (in the app,
  shared by both heads) writes a copy of a graph with unsaved changes a second after the last change, under a key of
  its own for each open document (from its file's path, or "untitled"), and removes it on a clean save, or when the
  changes are discarded. A save that ends with changes still unsaved (Save as… while the graph changed) writes the copy
  at once under the new file's key, with its path, and removes the old file's. The store is the head's
  (`IRecoveryStore`).
- **On the desktop** (`FileRecoveryStore`) copies are files in `recovery` beside `preferences.json`. A write is a
  temporary file, flushed to the disk (`F_FULLFSYNC` on a Mac), then moved over the copy, so a kill or a power cut
  leaves the copy before or the new one, never half of one. A run holds each key by keeping its `key.lock` open and
  unshared; the system lets go of it when the run ends, however it ends, so a copy whose lock can be taken was left by a
  run that's gone. Lock files are never deleted (deleting one as it's let go could let two runs hold one key). At start,
  copies another run holds are counted and said, not offered; temporary files left by a dead run are removed; a
  folder where an unshared open doesn't keep a second one out (some network folders) is said once, as copies there
  can't be protected from another Swarf.
- **In the browser** (`WebRecoveryStore`, over local storage and Web Locks) each tab has an id, holds a Web Lock named
  for it until the tab closes or crashes, and writes only keys ending with its id, so two tabs never write one copy. A
  copy whose tab's lock can be taken was left by a closed tab, and the tab offering it takes that lock, so no third tab
  offers it too. Setting an item is atomic. A browser without Web Locks still keeps each tab's writes apart, but can't
  tell an open tab's copy from a closed one's, and says so once. The web app's older single copy (`swarf.autosave`)
  is moved to a key of its own when first found.
- **A copy left by an earlier run is offered, never restored or discarded unasked:** in a panel of its own at the top
  of the sidebar (not the banner, where it would wait behind other messages), with the file's name, when it was last changed, and
  whether the file has changed on disk since or gone (a SHA-256 of the file's bytes as Swarf last read or wrote them).
  A restored graph's file is the copy's own, or none if that can't be opened or read (said): never the document open
  before. **Discard** moves the copy aside for 30 days (`discarded` beside the recovery folder; `swarf.discarded.*` in
  the browser) and says where. A copy that can't be read says why, and on the desktop offers to show its file.
- **A copy that can't be written** (a graph the file's checks refuse, a full disk, a folder that can't be written)
  leaves the last good one, and the maker is told, once for each reason, and again when it works. The graph becoming
  clean starts afresh, so a later failure is never hidden behind an earlier one.
- **Closing with unsaved changes asks:** Save, Don't save, or Cancel, after making the copy current. On a Mac, Cmd+Q,
  log-out and shut-down reach the window's Closing (Avalonia's `applicationShouldTerminate`), so they ask too.
- **Preferences** are one JSON object of strings, written whole and atomically. Each change is made under a short lock
  to the file as it is then, re-read, so two Swarfs running at once keep each other's changes. One that can't be read
  is moved aside (`preferences.unreadable-<date>.json`), Swarf starts with the defaults, and says so once; one that
  can't be written is said once, and lasts for the run. Kept: the theme, the window's place (restored only if it fits
  a connected screen), the sidebar's width and split, recent files (ten, desktop only), folding (C8), "Don't ask
  again", and (Linux, as an AppImage) the answer to the applications-menu offer.
- **A failure said or a question asked in the banner is kept until the maker has dealt with it.** *Added*
  (packaging/linux-and-intel-mac, 20 November 2026, by the session directing that work). An error, a warning that
  reports a failure, a question or an offer waits its turn: what is said meanwhile waits behind it, the banner says how
  many wait, and the next shows when it's dismissed or answered (`MainView.Messages`). A passing notice ("Copied box1.")
  is replaced by the next message, as before. A question the maker's own action has just asked for (closing the
  window, New or Open with unsaved changes, deleting, moving or splicing what others use) doesn't wait, as a click
  must get a visible answer: it's shown at once, and what it displaces waits at the front, to be shown again once the
  question is answered. Only what Swarf raises by itself waits its turn: the update offer, the applications-menu
  questions, reload-from-disk. So a failed update's report is no longer wiped by the offer of the same
  update a second later; that report is said in the offer instead ("The last try didn't finish: …"), and forgotten only
  once dismissed. *Added* (fix/follow-ups-after-the-phase-3-reviews, 22 November 2026; *proposed*): **the outcome of an
  action just taken is shown at once too**, where the maker must see it while it is news: an export's Cancel while it
  runs (its progress, body by body, taking its own place), and what it wrote, with its warnings, or why it wasn't
  written (shape and C# exports alike). What it displaces waits at the front, as for a question, and comes back when it
  is dismissed. Never over a question, though, which keeps its place (the question being answered is never hidden, and
  Esc answers one about the document Cancel from anywhere, as before), the outcome then the next shown. One banner at a
  time, so its keys are only ever the shown message's (C15, C26), and nothing moves the focus. The same for why a
  command can't be done now, said when a key, the palette or a menu asks for it (`MainView.Say`): shown at once before
  an error waiting, waiting first behind a question. Before, behind an error
  waiting to be dismissed, an export's Cancel, its message and its warnings about what had just been written to disk
  all queued unseen.
- **What Swarf writes outside its own folders is asked first, except what installing it implies.** *Added*
  (packaging/linux-and-intel-mac, 20 November 2026; this wording settled by the session directing that work under the
  owner's terms of 19 November 2026, and reported to him). The exception is Windows' installer registering `.swarf`
  for the maker, and the uninstaller removing Swarf's own classes whenever they still open this Swarf, whatever Open
  with says (left, they would open a program that's gone). An update registers it again only where it's still this
  Swarf's or nothing claims it (`FileTypeClaim`): one the maker has pointed elsewhere since, in Open with or with
  another program, is left so (before, every update took it back). The registry work is run on Windows in CI
  (`FileTypeRegistryTests`), and the release workflow installs and uninstalls the real package. Claude Desktop's settings are changed only when
  asked. On Linux the menu entry, icons and `.swarf` MIME type are offered once at the first run as an AppImage
  (`LinuxDesktopOffer`), never written unasked, and the palette adds and removes them. Once added they're kept pointing
  at the AppImage: if the AppImage they start has gone (it moved), they follow this one and say so; if it's still there,
  it's another copy's, and Swarf asks before taking them ("Swarf's menu entry starts the copy at X. Start this one
  instead?"), remembering a no for this copy and that copy together while the entry starts that copy (a third copy is
  still asked). Removed from outside Swarf, they're left removed, and
  that's said. Swarf counts as an AppImage only when its own program is in `$APPDIR` as Velopack packs it
  (`RunningAppImage`, comparing real paths, symbolic links followed), never on `$APPIMAGE` alone, which another
  AppImage's programs pass on; where it looks like one (Velopack's updater beside it) but the test fails, it says so,
  with the paths, on standard error and in the window.
- **A fault in Swarf's own code is said, changes nothing it can help, and doesn't end the app.** *Settled* (21 November
  2026, by the session directing "Closing the gap", and reported to the owner; *proposed* 20 November 2026, with the
  safety net for faults inside commands). Before it, a
  command that threw (three found by reviewers in a day, each a lookup by an id gone) went up through whatever
  dispatched it and ended the app on the desktop, and the page in the browser, with whatever wasn't saved.
  - **The store is the boundary** (`AppStore.Dispatch`, C12 and C15). Everything a command decides is worked out before
    the state changes, so a command that throws leaves the state the same object, with no undo step; the fault is
    raised (`AppStore.Faulted`, a `SwarfFault`: the exception, when, and where in the store's work) and returned, never
    thrown. What throws just after a change (showing it) leaves the change made, and says so. The store's own work on
    the UI thread (results arriving, what selectors remember being filled, patience running out) passes the same
    boundary, and a fault in it never leaves `Idle` waiting for ever. A fault is worded by what was being done: the
    store's putting results in the state as results, and every other dispatch as the change it is, even one made by a
    handler of that work. Cancellation and out of memory are never caught. Every way a change is made goes through
    here once: the interface's commands, an edit applied after its question, undo and redo, results, fills, the
    assistants' tools (C21).
  - **A net that tells no one is a fault of its own.** A store that catches faults (any but the tests') must have a
    listener on `Faulted`; with none, the fault is thrown (an `InvalidOperationException` holding it), never swallowed,
    so forgetting to listen is loud. Two such stores are made outside the tests: the app's (`MainView` says each fault
    in the banner and the log) and a workspace on a file (`FileWorkspace`, for the command line and `swarf mcp` without
    the app), which keeps each fault and throws it to the tool, from opening the graph, from each command and from
    settling, and once it has met one is never saved (C21). *Changed* (21 November 2026, *proposed*): the store now
    raises any failure of the evaluator through `Faulted` too (a fault in a sketch's solve, say, where before only the
    nodes said it), so on a file such a failure is now the reply, and the file isn't saved. A workspace on a file lives
    for one command or tool call: the next opens the file afresh, as it was, so a session on a file recovers by itself at
    its next call; the app's own store, which isn't marked broken, carries on with its next run.
  - **What the maker sees:** in the banner, in the error colour, waiting until dismissed (above): what they were doing
    didn't happen (or was made, but what's shown may be out of date), that it's a fault in Swarf and not something they
    did, what became of their model, and how to report it. The exception's type, message and stack are under
    **Details**, folded away, with **Copy the details**; never in the words a maker reads as the message (D17's rule
    for errors as data, which `ErrorsAsDataTests` guards in the source).
  - **The log:** `faults.log` in Swarf's own folder (beside `preferences.json`), moved to `faults.old.log` past a
    megabyte, at most 100 faults a run; in the browser, the page's console. Each entry is when, Swarf's and Kerf's
    versions, the system, where in the store's work, and the exception whole: nothing about the maker beyond what the
    exception itself carries. The message says where the log is.
  - **The last line, outside the store** (`FaultNet`, installed by both heads, never by the tests): work posted to the
    UI thread (Avalonia's `Dispatcher.UnhandledException`, which otherwise throws it on out of the main loop), the
    app's buttons (`Ui.Button`, `Ui.IconButton`, the picks panel's actions), text boxes' commits (`Ui.OnCommit`), the
    window's keys and the palette's commands (`Ui.Run`), and Swarf's own work that nothing awaits (a save, an open, a
    move begun from a key: `Ui.Observe`, which throws a fault in it on the UI thread). Each is said, the recovery copy
    made current, and the app carries on. `Ui.Run` only asks, in its exception filter, whether to catch (no side
    effects there), and says the
    fault in the catch block, once the code that threw has run its `finally` blocks (a view's guard put back); a net
    that fails while saying a fault throws both on. A `SwarfFaultException` that reaches the net was said by the store
    already, and isn't said again. A task's exception that nothing looked at is met only when the collector finalises
    the task (minutes later, or never) and may be any library's, so it is written to the log and not shown: it isn't
    known to be Swarf's, nor what it interrupted. *Proposed*, and *settled* the same day (21 November 2026, as the
    bullet is): one fault is one entry in the log. Avalonia
    keeps a fault in posted work in that work's own task too, so it arrives again when that task is collected: an
    exception already in the log (said by the net or the store, bare, wrapped, or thrown on to an assistant's call) isn't
    written again, and one written first and said later isn't either. The net's tests hand it that event themselves,
    never waiting for the collector. Avalonia passes an exception from
    an input handler past the dispatcher's event (on a Mac it ends the main loop with it) and has no public way to wrap
    a window's input, so only those ways in are guarded: a view's own pointer handlers (dragging in the graph and the
    view) are covered only for what they dispatch. A process that ends anyway (out of memory, a thread of its own)
    makes the recovery copy current if it's on the UI thread, writes the fault, and the next run says it closed
    because of one, where the log is, and offers the copy as any.
  - **In the tests the fault isn't hidden:** their stores are strict (`AppStore.StrictByDefault`, set for each test
    assembly), so a command that throws throws out of `Dispatch` and fails the test that ran it, as before; the net
    isn't installed, so a throw in a handler, or in a task given to `Ui.Observe`, does too. The net's own tests make
    single stores and file workspaces that aren't strict (`Strict = false`), leaving every other test's strict.

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D15 and D18, pull request F12, 20 November 2026): **the preferences keep the maker's own table
rows** (`tables`, written as a document's tables are), offered beside Swarf's in every document, theirs in place of
Swarf's of the same key; a row is kept there by the inspector's "Keep as my own row", and rows that can't be read are
said, and Swarf's alone offered. *Changed* (owner, with the review of F12): "Forget my own row" is the way back, and
documents holding the row keep it; and **every way into Swarf reads them from the same place** (`MakersRows`, with the
preferences now in `Kerf.Swarf.State`): the command line and the MCP tools on a file read the desktop app's preferences
file, so on one machine the same edit copies the same figures, and the reply says when a row was the maker's own.
`SWARF_DATA`, where set, names Swarf's data folder in place of the user's. *Changed, proposed* (21 November 2026), and
*settled* the same day (by the session directing "Closing the gap", and reported to the owner): the folder is read once,
by each head as it starts (`DataFolder.ForThisUser()`: the desktop app, the command line's `Main`
and `swarf mcp`), and handed down from there (`Program.Run`, `GraphFiles.Work`, `McpTools.Options`, `AssistHost`); in
the app the tools keep the maker's rows in the app's own preferences (`IWorkspace.Makers`). Nothing below a head reads
the variable, so each test names a data folder of its own, made for it and removed after, and none shares one through
a variable of the whole process or touches the maker's. A row the tools are asked to keep or forget that can't be
written to the preferences fails the call, saying so (on the command line, exit 1), never only a note for this run.

*Settled* (owner, 1 December 2026, before 1.0, "Switching, annoyances and reviewers", item 1): **Report a problem
gathers what a report needs and sends nothing itself.** One entry, **Report a problem…** (the palette, About Swarf, and
the button under a fault's message, which until now opened the issues page), builds a zip: the open document as saved
or as it stands (**included unless the maker unticks it**, for a design they can't share; with no document open the zip
holds only the log and the versions, and says so), the fault log (`faults.log`, `faults.old.log`) and the versions (Swarf's and its commit, Kerf's, the
system, the head). Before anything leaves the machine it **shows what the zip holds**, file by file. Then it opens the
maker's mail program on a message to **swarf@renegadedynamics.co.uk**, its subject and body filled in (the versions,
and headings for the steps, what was expected and what happened), and opens the zip's folder, so the maker attaches it
by hand: a mail link can't carry a file. **Nothing is sent without the maker**, and nothing goes anywhere else. In the
browser the zip is downloaded, and the mail link opened as on the desktop. The guide's "Reporting a problem" page
says the same.

*Settled* (owner, 2 December 2026, the six points left by the above): **what it shows, where it is, and GitHub.**

- **The fault log is shown in full** before anything leaves the machine, as file paths in it can name a client or a
  project. Where the document is left out, the mail's body offers a smaller part that shows the problem.
- **Where it is:** the palette, the Help menu, About Swarf, and a button under each fault that is **Swarf's or a bug in
  Kerf** (`KerfFaults.Whose`, C10), the safety net's notice of a failure included. **Never under a refusal** ("Kerf
  refused: the fillet is larger than the edge"), which is the model's problem, not a fault; and not on the toolbar or
  the welcome page.
- **GitHub:** until it is back, email is the only route. When it is, **an issue comes first**: Report a problem opens a
  new issue in the browser with the versions and the log as text, and the email route stays for a document the maker
  would rather not make public.

**C24. Failure is shown where it is, and listed root first.** *Settled* (20 November 2026, by the session directing
"Closing the gap" under the owner's terms of 19 November, and reported to him; proposed by Claude with the roadmap's
"Legible failure"; its keys accepted by the owner the same day). On D17's data (C10), in both heads; the command
line's and the assistants' tools are unchanged but for `check`, which counts as the list does.

- **On the model.** A failed node has no result, so the view shows the input it was given that its message numbers
  the places in (a fillet's `shape`; a place that names its input, a Boolean's tool, says so in its label), with "the
  shape it was given". Only if that input can't be shown does it show the nearest shape above that holds the places,
  saying "which holds these edges", never "the shape it was given"; their numbers are then not this shape's, so they
  aren't labelled with them and the legend counts them instead. With no places, as before, the nearest shape above.
  Each place is drawn on it (`ProblemMarks`, C17): an edge heavier, a face tinted, a point marked, labelled as the
  message numbers it ("edge 9") while there are twelve or fewer. **A place Kerf named** is drawn solid in the error's
  colour (a warning's in the warning's); **a place only given** to the node is drawn quieter, its edge thinner and
  dashed (by distance along the edge on screen, so the same at every angle), its face striped, its label's edge
  dashed, and the legend and the inspector say "given; Kerf didn't say which failed". Never colour alone: a legend
  line in the view for each kind, its text beside a swatch drawn as the marks are. A place is found in the shape shown
  by Kerf's own shape, never by its number; one the shape hasn't got is marked at its centre and said to be off the
  shape; while a new shape is still meshed, no marks. A place on a hidden shape or cut away by the section is neither
  labelled nor drawn as a point, and the legend says how many are shown and why the rest aren't ("1 of 2 shown: edge 9
  is cut away by the section"). The view's marks and the inspector's rows are numbered from one list (named places
  before given, as the inspector lists them), and hovering a mark or its mention shows the other.
- **One list.** Every error and warning (`Problems`, State), the root cause of each failure first and the nodes
  waiting on it folded under it ("3 nodes wait on this"): those not run, and a loop, an if, a group or a function's
  call that failed only because a node inside it did, which isn't a second problem. Errors before warnings, each in
  reading order, a warning counted once for each warning; a "not run" whose cause can't be found is listed alone, never
  hidden. It reads only the current graph's results, so a fixed problem goes at once and one still being worked out
  isn't shown; it's built again only when what it shows changes, and only while it's shown. It lives under the view,
  opened from the count at the left of the view's status line (not a dialogue; in the browser it can't go over the
  view). Each entry is reached by keyboard: Enter or Space chooses it, Up and Down move, Right and Left unfold and fold
  what waits on it, Escape takes the focus back; opened by key, the focus goes to the selected node's entry. **F8** and
  **Shift+F8** step to the next and previous problem (as in VS Code and Visual Studio; accepted by the owner, 20
  November 2026). **Ctrl+'** and **Ctrl+Shift+'** (Cmd on a Mac, as Xcode's next issue) do the same, since F8 is a
  media key on a Mac without fn (accepted by the owner, 20 November 2026). Both are shown in the palette, and neither acts
  while a text box is typed in. From a node waiting on a failure, either goes to
  the failure. Choosing selects the node and frames its places. **Check the model** (the palette) is `check` in the
  app: the list, with the graph's result and the assistant's unaccepted nodes. `check` itself counts exactly as the
  list does, each failure once at its root with what waits on it under it.
- **The message,** wherever it's shown: the message, what to try, the places (named, then given, each under a heading
  that says which), Kerf's words under a "Kerf" label that folds them away (in the list too, so what to try can point
  to them), and for a "not run", what it waits on by name, with **Go to**. Selectable, wrapping, and copied whole by
  **Copy**.
- **The status line** keeps the count, the sentence about what's shown and the options; when the sentence doesn't fit
  beside the options it has a line of its own above them.
- *Added* (pull request F7, 20 November 2026; C14, D6): **a changed selection is marked the same way.** Its warning's
  places are where each changed element was when its selector was made (`PlaceSource.WasSelected`: a point, drawn
  there, dashed and quieter than a given place) and what is selected now in its place (`NowSelected`: solid, in the
  warning's colour, found on the shape shown where it is there, else drawn at its point, never said to be off the
  shape). Each has its legend line ("…: where that selection was when its selector was made", "…: what its selector
  selects now, unlike when it was made"), and the inspector lists them under "Then and now".
- *Added* (pull request F11b, 21 November 2026, *proposed*, and *settled* the same day, by the session directing
  "Closing the gap", and reported to the owner): **a warning raised to travel is listed once.** A warning
  whose result may make what is made from it wrong (a model edge's changed selection, its ends that can't be told apart or
  may have changed places, one that can't be given with nothing held to it) is raised at a node (`Notice.RaisedAt`)
  and carried on by the evaluator to every node given a value that carries it. The list says it once, where it was
  raised, with the nodes carrying it folded under it ("2 nodes made with it carry this"), as a failure is with what
  waits on it; `check` names them ("Carried by what is made with it: …"). Where the node it was raised at doesn't say
  it, each that carries it does, never hidden.
- *Added* (*proposed*, 1 December 2026, `kerf/offline-14`): **a grave warning travels too, and nothing that holds a value
  stops one.** A warning as serious as an error (C10: a check that met a bug in Kerf) is raised to travel at its node. The
  evaluator gathers a value's travelling warnings from a list's items and a group's values at any depth, as a list or group
  keeps what it holds on its items, so a Join whose tool is a List of a Move of the warned node carries it (it was lost
  there, for a model edge's warning too); and a List or Group node says those it holds as its own, so its row and the
  inspector mark it, the list still saying each once, where raised. Two warnings in the same words raised at two nodes are
  two (`Notice` equality includes `RaisedAt`), each named.
- *Added* (*Settled* (owner, 3 December 2026); *proposed* 2 December 2026, `fix/a-changed-selection-travels`): **a step's changed selection travels too**
  (C14), as an ordinary warning raised at the step, and each step carrying it says it in words and under a code of its
  own (`swarf.made-from-changed-selection`, "Made from root, whose selection changed: check it there, …",
  `Notice.CarriedAs`, `CarriedCode`), so a carrier never reads as at fault; the list still folds it under the step,
  matched by its own words and code (`Notice.Own`, `OwnCode`). A node holding what was raised at another (a loop's, an
  if's or a call's body's result, a list's or a group's item) carries it in those words, each once however many ways it
  came: a sketch on a face of a carrier, holding a model edge of it, says it once, in one form. **A selection carries
  what its shape carries**, as a list or a group does what it holds: a Fillet's or a Chamfer's shape reaches it only
  through the selection of its edges, and a grave warning or a model edge's above one was lost there, so nothing below
  it said anything. A loop's later pass, made from an earlier one that said the same, carries it once.
- *Added* (*settled*, owner, 3 December 2026, with the second review's findings; `fix/every-call-checked`): **what
  travels from a step's selection is one table** (`Evaluator.Travels`), each kind with its carrier, and nothing a healthy
  loop or call says is in it:

  | Raised at the step | Carried as | Words on a step made from it | Cleared by |
  |---|---|---|---|
  | `swarf.selection-changed` | `swarf.made-from-changed-selection` | "Made from …, whose selection changed: check it there, and remember the selection if it's what you meant." | Remember at the step; another rule |
  | `swarf.selection-cases-full` | `swarf.made-from-unchecked-selection` | "Made from …, whose selection can't be checked: …" | fewer passes or calls |

  Inside a loop or a function a warning is raised in an instance too (`Notice.RaisedIn`: the way without its passes,
  C14), so one call's passes carry one notice and two calls two; carried notices are matched by where, in which
  instance, their own code and the input they were put after, kept in a set, so a loop of thousands of passes carries in
  time in proportion. **The problems list folds a function's body by call:** one line at the body node for each thing
  said, "(in 25 calls)", opened to list each (`Problem.Instances`), never a line a call. **A note** (`Notice.Note`,
  `ProblemKind.Note`; only `swarf.selection-not-checked`, C14) is said quieter than a warning, in a section of its own,
  never counted as one, and never travels.

**C25. What's picked is measured, from the exact shape, and a pinned measurement never shows an old number.**
*Settled* (20 November 2026, by the session directing "Closing the gap" under the owner's terms of 19 November, and
reported to him; proposed by Claude).

- **No tool to choose:** picking measures (`Measuring`, App). One edge, one face, one corner; two things, saying what
  kind of distance it is (straight with its X, Y and Z parts; perpendicular between parallel faces or edges, or from a
  corner to a face's plane or an edge's line; centre to centre between holes or pins with parallel axes, with the
  nearest distance between their walls; from a hole's axis to a side or an edge beside it; otherwise nearest) and the
  angle between faces or straight edges, as seen from where they meet and the other way; several things' totals and the
  box round them; with nothing picked, the shown shape's size, volume and area. From Kerf's exact geometry, never the
  view's mesh. It names the node whose result it measured.
- **Never a figure whose meaning can't be known:** two holes or pins on one axis give their diameters and say they
  share it. Between two circular edges on it, the distance between their planes (a bore's depth); with a cylindrical
  face in the pair, no distance along the axis, as a face has no one place on it.
- **Where:** in the sidebar, above the picks panel (`MeasurePanel`), each figure a button that copies it with its unit;
  in a few words on the view's status line. The status line is one line of small text that already holds the count,
  what's shown and the options, and can't hold a dozen copyable figures; the sidebar has the room, and is where the
  picks already are.
- **Off the UI thread:** Kerf's measuring (the nearest points of two curved faces can take tens of milliseconds) runs
  by `ViewMeasures.Scheduler`, `Task.Run` as the meshing does, a test's own in tests. Until a measurement is worked out
  it's said to be, with no number and nothing drawn. Overtaken work is cancelled where it can be and never queued (only
  the newest state is measured next), and a result that comes back after the picks, the node, the results or the unit
  have moved on is dropped, never shown. A pin shown as being measured is always in the next request, so every dropped
  result is followed by work that covers it. What's measured is measured again only when what can change its answer
  changes (the node, its shape, the picks, the label or the unit); otherwise its number stays, rather than flickering
  at each publish of the results. A fault in showing a result is said in place of every number it was to give and in
  the message bar, and measuring carries on.
- **Units:** the document's length unit, with it: millimetres to four places, inches to six (so a binary fraction of an
  inch down to 1/64 in reads back exactly; a finer one is rounded like any length, 1/128 in to 0.007812 in); areas and
  volumes to two; angles in degrees to four.
- **Pinned** (I, M before keys step 2, or the sidebar's **Pin**; Shift+M clears; at most five): part of the view (`ViewMeasures`), like what
  was copied, not the app state, the history or the file, and let go when the document is replaced (opened, an example,
  new: `AppState.Document`); undo and redo keep them. A pin holds its node, its picks (none: the node's overall size,
  measured again on the node's result) and the Kerf shapes they were. When the node's result changes it is measured
  again on the new shape, its picks found as the very same faces, edges or corners (Kerf keeps one an operation left
  alone); otherwise, or while the node is worked out, has failed or is deleted, it says so, shows no number, and isn't
  drawn. When its figures change it says what it read before, compared by what's measured in the unit now, so a change
  of unit or settings alone never does.
- **Followed by number, a warning:** where a pick isn't the very same element, it's followed by its number only if the
  shape kept its counts of faces, edges and corners, no other pick found as the very same has moved to another number,
  and the element of that number has the same kind of geometry and the same neighbours by number (a face's edges, an
  edge's corners, a corner's edges); anything in doubt, or two picks landing on one element, is not found ("pick
  again", no number). A pin followed so is a warning until it's pinned again or removed: in the sidebar in the warning
  colour with its icon and the words "check it is still the one you meant", in the view dashed in the warning colour
  with its label marked "(check)", and counted on the status line. *Still to do:* once the selector work lands (format
  4's F5 and F7), pins are to find their picks by the selectors' own rule, not by number.
- **Across shapes, exploded:** picks are on one node's shape (a list shown whole selects a shape when clicked), so a
  measurement is always within one shape. Exploding moves a shape whole, so distances within it don't change: the
  numbers are the model's, the marks are drawn on the shape where it's drawn, and the readout says so.

*Changed* (*proposed*, 1 December 2026, warnings PR B; C10): **what Kerf warns in measuring is said with the
measurement.** Measure is taken outside any node (`KerfWarnings.Taken`): a box's, an area's or a volume's warning (the
volume's kept with its figure) is among the measurement's warnings, each once, counted (`KerfWarnings.Said`), "Kerf
warns about this measurement. Kerf: … (code)", and a warned volume reads "(Kerf warned)".

**C26. Every control has a true name for assistive technology.** *Proposed* (21 November 2026, fixing the known fault
"Controls have no names for assistive technology"; *changed* the same day after its review, below). A maker using a
screen reader, voice control or a switch hears what each control is, in the words the screen shows, never "button",
"button", "edit". On Avalonia 12.1.6's automation peers (`AutomationProperties`), which the desktop heads hand to UI
Automation on Windows (`Avalonia.Win32.Automation`), NSAccessibility on a Mac (`Avalonia.Native`) and AT-SPI on Linux
(`Avalonia.FreeDesktop.AtSpi`).

- **A name, from one source, in the glossary's words.** A control with words of its own (a button's text, a
  checkbox's) is called by them. A control in a field is tied to the field's visible label (`LabeledBy`, by
  `Ui.Labelled`, which `Editors.Field` calls), however short the label ("X", "Text"): the one control a maker types in or
  chooses with is labelled by it, and where a field has several, each is called by the label and its part (`Ui.Part`:
  "By: x", "Length: taken from"). A control shown only as a picture (an icon button, the web's globe) is called what its
  tooltip says, and its tooltip is made from the same words (`Ui.Tip`, which `Ui.IconButton` uses: the tooltip is the
  name, its keys in brackets, then its help after a colon), so the two can't drift apart. A control with no label beside
  it, whose face shows its value (the view's Selection filter, Section, Claude's model), is named for what it chooses
  (`Ui.Named`). Two controls of one view never share a name, rows of one list included: where two would read the same,
  the name adds what tells them apart after the visible words ("Cancel choosing", "Tool: a Boolean's tool, ghosted in
  the view", "Expand fillet1"), so voice control still finds a control by the words it shows. Signs that read well by
  eye and badly aloud are said in words (`Ui.Spoken`: "edges › parallel to Z · 4" is "Edges, then parallel to Z, 4
  edges"; a size's L, W and H are "length, along X" and so on).
- **Values are values, states are states, keys are keys, help is help.** What a control holds (a box's text, a combo
  box's choice, a number box's number) is its value; whether a toggle is on, a fold open (`FoldButton`), or a row
  selected or open (`ListRow`) is its state, which the platform says, never a word in its name; a button whose state
  would otherwise be a word is named for what it does ("Hide pair, body 1 of 2"). A shortcut is the control's
  accelerator key ("Ctrl+Z", "M"), never in its name. Avalonia gives a tooltip of text as a control's help, so a name
  was read twice and the shortcut came back: tooltips are set as blocks of text (`Ui.Tooltip`), and the help is said on
  purpose, only what the tooltip says beyond the name (`Ui.Tip`, `Ui.Explained`). A control that can't be used says
  why, where the app knows, as its help ("Nothing to undo"; the Selection filter while choosing).
  A node's being suppressed, or off with another, is not a state the platform has a word for, so it is in the row's
  words ("suppressed", "off with sketch1"), as an assistant's mark is (*proposed*, 22 November 2026, with suppress),
  once, then what it hands on ("suppressed, handing on solid, …"): never "off" as a word of its own, which reads as a
  toggle's state (*proposed*, 2 December 2026);
  the view's bar's count of them is a button named for what it does ("2 nodes suppressed: select the next suppressed
  node"), and the change is announced once, with the edit's result (`Announcements`).
- **What is said about a control is its help.** A refusal under a box ("\"abc mm\" can't be read: …", `Editors.Say` on
  a line tied by `Editors.About`; the bed's size boxes, `Ui.Refuse`) is the box's help for as long as it shows, and is
  announced at once. A field's notes ("Selects 1 edge.", "Needs a solid.", "Not given: its default … is used.", what a
  sum comes to; `Ui.Note`) are the help of the control labelled. A value several selected nodes share (C15) that
  differs among them has no value of its own: its box is empty, *mixed* its placeholder, and what each holds ("Mixed:
  the 3 selected hold 5 mm and 8 mm.") its help, so it is heard, never a value shown that only one of them holds
  (*proposed*, 23 November 2026).
- **What is only drawn is hidden** (`Ui.Decorative`): every icon (`Icons.Create`), whose meaning the control or row it
  is on says in words; and the toolkit's scroll bars. A number box's own text is labelled by the box, and its step
  buttons are called by its name, however it is named, and which way they step (`Ui.NameStyles`).
- **Drawn lists are lists.** A node of the graph, a result of the palette and a problem of the problems list are each a
  `ListRow`: a list item, named in words for what the row shows by colour and mark, selected as its list's selection,
  open or folded as its expand state where it folds, and placed in its set (its position, of how many). A graph's row
  says its number, its name, its operation as the row describes it, what it gave or its error ("error: …", "not run:
  waits on …") where the description doesn't already say it, whose block it is in ("in drilled's body"), and whether it
  is a parameter, an assistant's, changed by the last edit, used by several, and how many inside it failed or warned
  (`GraphPanel.RowWords`). The graph is "The graph", a list whose selection is the selected node's row (`ListPeer`).
  *Changed* (*proposed*, 22 November 2026, with several nodes selected at once, C15): it is a list of **several
  choices** (`CanSelectMultiple`), its selection every selected node's row, each row's selected state true to it, and a
  row added to or taken out of it through assistive technology as Ctrl+click does (`ListRow.Add`, `Remove`). A change
  to or among several is told as one change of the list's selection, the rows' own told quietly, and said once, in words
  ("3 nodes selected: plate, boss, hole; showing hole."), never once a row; a Ctrl or Shift click in another block,
  starting a new selection, says so. The oracle test runs with several selected too, comparing each kept row's selected
  state.
  It tells the platform only of real changes (*changed* after the second review, 21 November 2026): the list's
  selection and the rows' own only when another node is selected (by its id, never because the graph was built again),
  and the selected row's words once, when its result is in, never "still being worked out" and never twice the same
  (`ListRow.Words`). What is kept from build to build is only a thin shell, the list item
  assistive technology holds (its identity, words, selection and fold), by the node's id, round the row as drawn, which
  is made anew on every build with all its handlers exactly as rows always were (*changed* after the third review, 21
  November 2026: a kept row patched back into shape kept the selected colour and a drag's border, and its handlers read
  a map a later build had emptied). So the row a screen reader is on, and its peer, survive an edit, and a kept row
  can't be drawn other than a new one: a test compares every row the live graph draws with a graph built from nothing
  for the same state after every step of a long run, over the hole plate and three kept files (`GraphRowsOracleUiTests`). A palette result selected through assistive technology is highlighted;
  only invoking it runs it. **What Avalonia 12.1.6 can't do:** move the
  platform's focus to a row that doesn't hold the keyboard's own. Its way to (an embedded root) can't be implemented
  outside Avalonia, so the focus stays on the graph itself, and whether a screen reader says the newly selected row as
  the arrows move depends on its following a list's selection; that hasn't been heard.
- **The panes have names to move by** (`Ui.Pane`): the sidebar (a navigation landmark), the inspector, the view's pane
  (the main landmark), the view's bar, sketch mode's bar and choosing's (regions), and the banner (a group named by its
  message).
- **What a maker must hear is said from one place** (the window's `Announcer`, out of sight and of no size; the rules in
  `Announcements`, App). The status line is not live: it changes as the pointer moves, and read whole each time it
  drowned everything else. Said, once each: what was picked, with what it measures once it is measured ("1 edge picked:
  8.5 mm long"); an edit's work done, once its result is in, in a few words (the selected node's size, or its error, at
  once); a failure to show the model, at once; the banner's message as it is shown (a question or a failure that waits,
  at once); what an edit changed; what sketch mode says (a refusal at once); the palette's highlighted result as the
  arrows move (which, of how many, and its description); Claude's reply, by its first sentence, and a failed or declined
  turn. Never the pointer's hover (over the view or over the palette's results), never "working it out". An urgent
  message (a refusal, a failure, a question) is always said, even the same words again, as a refusal repeated must be
  heard to have been; a polite one is dropped only if it repeats the one just before it with nothing else said, and no key
  or press by the maker, between.
- **A question moves no focus** (*changed* after the second review, 21 November 2026: a question took the focus to its
  first answer, so a Delete followed by Enter or Space deleted the node, and a question while typing committed the box
  half typed). It is heard, at once, with its answers ("Delete plate…? Delete, or Cancel: Esc answers Cancel. The next Tab goes
  to the answers."); each answer's help is the question. **Only the first Tab** after a question appears goes to its first
  answer, from anywhere outside the banner (`MainView.Answering`), closing a choice's open list as the focus leaves it;
  once it has, or once the focus has been in the banner for that question, Tab and Shift+Tab move in the ordinary order,
  the answers ordinary stops in it, so a question waiting never traps Tab (*changed* after the third review: Tab looped
  round the banner for as long as a question waited). Shift+Tab is never redirected; a new question arms it again. Esc
  answers Cancel as before. A key meant for anything else does what it did.
- **The view** is drawn, not made of controls: it is one thing, "The view" (`ModelView.ViewName`), an image, which can
  take the focus, described (its help) by the words the bars already show (`ModelView.DescribeView`): in sketch mode
  the tool, what sketch mode says and how free the sketch is; what is picked, by kind ("2 faces and 1 edge picked",
  `ModelView.PickedWords`); then the status line itself. **Not reachable, and known** (*reached since*, pick by keys,
  piece C: the list of faces, edges and vertices, C15): the model's faces, edges and
  vertices one by one, so picking, choosing in the view and drawing a sketch need a pointer. Making them navigable would
  take a peer of the view's own with a child for each element of the shown shape (Kerf's numbering, C17), kept in step
  with the scene, keys to move among them and pick, and words for each from the measuring (C25).
  *Changed* (pick by keys, 4 December 2026, *proposed*): **a hover moved by a key is said**, politely, once each move, as
  the palette's highlighted result is (a hover moved by the mouse is still never said), and the view's description
  gains the keyboard pointer's state and what's under it. The elements are reached by **the list of faces, edges and
  vertices** (real list rows, which a screen reader reads on every desktop platform, Linux included) rather than by
  children of the view's own peer, which Avalonia 12.1.6 can't give the platform's focus (C15's "Pick by keys"). *Built* (piece B,
  4 December 2026): what a hover moved by a key lands on is said once, politely ("Pointer on face 3", "Box from the keyboard
  pointer: what it crosses", "face 3, 2 of 4 under the pointer"), only after the key has done its work, so a jump is never
  heard for a place it passed over; the view's description carries the status line's words for the pointer.
- **What each platform does with it** (read from Avalonia 12.1.6's bridges, not heard): Windows raises a live region's
  change as the announcer's name changes, and a list's and a row's selection changes; the Mac's bridge passes the
  announcer's live setting and name changes, and a selection's, to the system; Linux's passes names, values, states and
  selections, but has no live regions, so on Linux the announcements aren't heard unless the screen reader reads a
  name's change of its own accord. **The browser head reaches nothing**: it draws the whole app to a canvas, and
  Avalonia's browser head builds no accessibility tree. Nothing of this has been heard on a real screen reader yet.
- *Settled* (owner, 1 December 2026, C15's keys and navigation, D1): **a one-character key acts only while the view or
  a sketch has the focus, and one setting (Single-letter keys) turns them all off**, as WCAG 2.1's success criterion
  2.1.4 asks. *Done* (keys step 1, 1 December 2026): sketch mode's letters are rows of the key table, and the switch (`keys.single-letters`) turns them off with the rest; the graph counts as the model's focus (C15's keys step 1; *settled*, owner, 2 December 2026).
- **Keys.** Every control named can be reached by Tab, or by a key where it isn't a tab stop: sketch mode's typing box
  (a figure typed in the view), a number box's step buttons (Up and Down in its box), the graph's rows and the palette's
  results (the arrows). **Tab, and the tree, go down the view as it is drawn**: its parts are laid out top to bottom in
  that order (a grid, where a dock laid out the bottom bar first): the bar of the mode the maker is in (sketch mode's
  tools and Finish, or choosing's Done and Cancel), then the view, the problems list, and the status line's bar with the
  view's standing options.
- **Menus** (*proposed*, 22 November 2026, with C15's menu): a real `ContextMenu`, named for what it is about; each item a
  `MenuItem` named in the palette's words, its key its accelerator key, a disabled one's help why; its opening and closing
  are the platform's menu events, so nothing is said by the announcer; closing gives the focus back where it was. A
  question still takes Esc first and its first Tab is unaffected (a menu open is closed by the edit a question's answer
  makes). The walk of every view opens each kind of menu and the keys page, and both tests that walk it reach a menu's
  items, which are a window of their own.
- **The test that keeps it** (`EveryControlIsNamedUiTests`, walking every view the keys' test walks, `EveryView`, which
  now also walks a model with a node in error and one warned, with the problems list open and its folds open, a pinned
  measurement, a selector with a made-by step, and the chat with a key): every control that can take the focus or be
  pressed, ticked, typed in, moved, opened or chosen, and every list item, has a name its peer gives (or a label that
  has one); none is a type's or a role's word, nor has fewer than two letters, but a field called by its own shown label;
  none holds a shortcut's hint; none with a toggle, expand or selection state says that state as a word; a focusable
  control is never hidden; a combo box's choices never read as a type's name; and no two controls or rows of one view
  share a name. It fails naming the control and its view, and is shown to catch each of its review's made-up faults
  (`Each_kind_of_untrue_name_is_caught`). `NamesUiTests` checks the rows' words, states and places, a row in a block,
  the graph's selection and its change, the view's description, what is heard for a pass of the pointer (nothing), a
  pick (once) and a number typed (once, when its result is in), a refusal heard and kept as help, a question taking and
  giving back the focus, a tooltip that adds nothing to the name, a number box's parts, and Tab's and the tree's order in
  the plain view, sketch mode and choosing.

**C27. What an export writes, and how it is said.** *Proposed* (22 November 2026, the roadmap's "Export and the
slicer", for the owner): one rule for every way Swarf exports, so the simple case is one action that asks nothing and
the choices are there for those who want them.

- **One place decides what is exported** (`Exports` in `Kerf.Swarf.State`): the app, `swarf export` and the
  assistants' `export` tool all call it, so for the same input they write the same bytes and say the same notes (a test
  compares the three on the bracket in STL, 3MF and STEP). The input is the graph, and in the app the view: what is
  selected, picked and hidden. The command line and the assistants export the graph alone, never what the maker has
  selected or hidden, even on the graph open in Swarf.
- **What is shown is what is exported.** A body hidden in the view (C17's eye off) is left out of a mesh or a STEP,
  said with the file (`swarf.export-hidden-left-out`), with a button in the banner to export again with it. Hiding is
  still the view's alone: no result and no file changes. (This changes C17, which said a hidden body was still
  exported.) Reasoning: a maker hides a body to print the others, or to see inside; either way the file should be
  what they are looking at, and a body left out is never left out unsaid. Every body hidden is refused,
  `swarf.export-all-hidden`. *Changed* (22 November 2026, the print checks, C29, *proposed*): a document turned for
  printing (`settings.print`) has its STL, 3MF and STEP turned the way up it prints, said
  (`swarf.export-turned-for-print`) and set down on Z = 0, unless its Turn exports is off, or written as drawn, said
  (`swarf.export-not-turned`), where the face chosen for the bed is in doubt; and an STL or 3MF of a part the print
  checks have a result for says its findings once (`swarf.export-print-findings`), or, quietly, that they haven't run.
- **The tolerance is a distance** (D18 of docs/format-4.md, its meaning made true): no facet anywhere on the model
  stands further off the true surface than the document's tolerance, in millimetres, whatever the model's size. Swarf
  meshes each body with Kerf's mesher at the distance (`BodyMeshes`), checks the mesh, and gives it to Kerf's writers,
  which write it as it is. *Changed* (*proposed*, 24 November 2026, Kerf 0.10.0-offline.3, requests 16 and 47): Swarf
  wrote STL and 3MF itself (`MeshFiles`), as Kerf 0.9.0's exporters took a deflection only relative to each edge's size
  and made a 3MF one object; Kerf's writers now take a distance and write a 3MF of an object a body, so `MeshFiles` is
  gone. The STL's header and the 3MF's `Application` are Swarf's mark as before. **New documents start at 0.01 mm and 15°**
  (documents made before keep what they hold): a hundredth of a millimetre is finer than any printer shows or slicer
  keeps (a resin printer's pixel is 0.02 to 0.05 mm, an FDM line 0.4 mm wide; PrusaSlicer and Cura simplify to about
  0.0125 and 0.025 mm), at about 1.3 to 1.4 times the triangles of 0.02 mm; the angle keeps a small hole round. The coarser
  choice offered is 0.05 mm and 30°, about half the triangles. Measured: Kerf turns at most half the angle from one
  facet to the next, so 15° gives 48 sides on every hole up to about Ø6 (Ø1, Ø2, Ø3 each 48; Ø20 100, from the
  distance), and on a model of small holes the angle alone sets the count (a plate of 256 Ø2 holes: 50,188 triangles
  at 0.01 mm and at 0.05 mm alike at 15°), so the coarse choice loosens the angle with the distance (30°: 25,612, each
  hole 24 sides, a flat 0.013 mm deep on a Ø3 hole; a Ø100 cylinder 888 to 396). The floor is 0.001 mm
  (`ExportSettings.Finest`): an edit to anything finer is refused, and an export of a document holding one (an earlier
  draft could) is refused, `swarf.export-too-fine`, saying what to set, while the document itself opens and shows its
  model (`ExportSettings.Unreadable` reads it; the inspector's tolerance says it wants changing, `Unmet`); as it takes minutes and millions of triangles
  for nothing a printer shows (0.0001 mm took 172 s and a million triangles on a 20 mm ball). No estimate is made
  before meshing: the floor and the ten-million limit bound it, and a long export can be cancelled. The view's mesh is its own (Kerf's default, cached per shape):
  the export's setting never changes what is drawn, nor the other way about.
- **Every mesh is checked before it is written:** inside out is refused (`swarf.mesh-inverted`); not closed is written
  and said (`swarf.mesh-open`); further off than the tolerance, by Kerf's measure or by the enclosed volume against
  the solid's (the difference can't pass the tolerance times the area if the tolerance is kept), is said
  (`swarf.mesh-off-tolerance`); a tolerance that would pass ten million triangles is refused (`swarf.export-too-fine`),
  and one finer than a single-precision number can hold at the model's distance from the origin is said
  (`swarf.export-tolerance-unkept`). *Changed* (*proposed*, 26 November 2026, `fix/small-follow-ups`): **an STL of bodies
  that meet says so** (`swarf.export-stl-bodies-meet`), naming up to three pairs: an STL is one list of triangles, so
  two bodies sharing an edge give edges of four triangles, and touching or overlapping ones a mesh that runs into itself,
  which some slicers mishandle; what to try is 3MF (each body an object of its own, so a 3MF says nothing), a Join, or
  moving them apart. Meshes are compared point for point where their boxes overlap, as the file holds them, and where
  they share no point Kerf's exact distance between the solids says (within 1e-6 mm, as Check fit counts it), at most
  200 distances an export; a pair not measured is said (`swarf.export-stl-meeting-unchecked`). An imported mesh is
  compared by its points alone. **Kerf's `meshing.deflection-exceeded` is read by its numbers**, never its words: from
  Kerf's measure that bounds every face (after 0.10.0-offline.5, its decisions 10209 and 10210) it carries the bound on
  the furthest face's mesh (`largest`) and its furthest point measured (`measured`), and comes as "is further" (a point
  proven past) or "may be" (only the bound past). Swarf says "are meshed further … at least *measured*, none more than
  *largest*" only where Kerf says the point is proven (a value asked of Kerf, `proven`: a point measured from its foot
  only is past the tolerance and not proven), and otherwise "may be meshed further … Kerf couldn't confirm they're
  within it", with both figures; "at least" figures are cut down and bounds up, to four significant figures. With no
  numbers (offline.5) the words are as before. *Changed* (*proposed*, 26 November 2026, `kerf/offline-6`): on Kerf
  0.10.0-offline.6, which carries no `proven` yet (a queued request), every such warning is said "may be", which is
  true whether or not Kerf proved the point; and **the print checks' and the fit check's meshes say it too**, in the
  same words, among what wasn't checked (`Unchecked`), as the checks measure that mesh. *Changed* (*proposed*, 27
  November 2026, `kerf/offline-8`): Kerf 0.10.0-offline.8 carries `proven` (its decision 11301), so a mesh Kerf proves
  past the tolerance is said "are meshed further … at least *measured*, none more than *largest*" (the bump extruded at
  0.001 mm, the duct's check mesh at 0.01 mm), and one it only can't confirm "may be"; a node's mesh warning is said the
  same way (C10). An STL's or a 3MF's writer's warnings are kept on the export. Kerf's `largest` is said as "Kerf bounds it
  at about …", never as a most no point passes, as it is sampled on some surfaces (an offset's; request 54 asks Kerf to
  say which), and every other warning of a check's mesh is said beside the checks (C10's entry point).
- **A solid's mesh is its as-drawn mesh, moved.** *Changed* (*proposed*, 24 November 2026, Kerf 0.10.0-offline.3,
  request 47): **Kerf does this now, and Swarf's weld is gone.** Kerf meshes a solid as drawn, applies its own placement
  last, once, in double precision, and shares each vertex's and edge's points between the faces meeting there by the
  shape's topology (its decision 4701); `SolidMesh` reads those points and the triangles on them (`ShapeMesh.Points`,
  `NodePoints`), and an edge whose points Kerf couldn't share is Kerf's warning, said (`swarf.mesh-points-unshared`). A
  turned export turns and sets down the solids before they are meshed, as a STEP's are (it turned the meshes), and where
  the mesh's lowest point isn't then on Z = 0 (Kerf's tight box can lie 0.005 mm under it) moves them by what is left and
  meshes again, the same triangles moved, so the mesh rests on the bed as before (within a nanometre is on it: the turn's
  arithmetic leaves some 1e-15 mm, which no printer sees). The kept files' meshes are what they were (the guard sweep holds them to the
  single-precision weld wherever that was closed). What follows is the history.
  *Proposed* (23 November 2026, Kerf request 47, changed twice the
  same day in review): every mesh Swarf welds of a solid (an STL's or a 3MF's body, the print checks') is made one way,
  in one place (`SolidMesh`): Kerf's mesh of the solid without its own placement; each node moved once by the
  placement, in double precision (the normals turned with them, the triangles wound the other way where it reflects);
  and the points made one where they are one point **in the file**: where the moved nodes' single-precision values are
  equal, or where their double-precision places agree within a bound. So a solid moved, turned, placed against another
  or copied by a pattern (Kerf's Move, Rotate and Place change the placement alone, and Mirror and Scale keep the one
  they are given) is its as-drawn mesh moved: the same triangles, closed whenever that is and the file can hold it, the
  same from the app, the command line, the assistants and the exported program's result.
  - *Reasoning:* Kerf 0.9.0 works each face's points out through the face's own placement composed with the solid's,
    and faces with placements of their own (a Join of parts moved first) under a turn round a shared point apart by
    1e-15 mm, which single precision keeps apart at zero, leaving the mesh open. Meshing as drawn takes the solid's own
    turn out of it; the bound mends the rest, a part turned and moved and then joined to a base, whose Join carries the
    split inside it: nodes 1e-15 mm apart are one point arithmetic has split, not a gap. Nothing is kept for it (the
    solid as drawn is the same solid, its placement dropped).
  - *Where the points are made one:* where the file holds them, after the move. Made one where they were drawn, a part
    drawn a long way off and moved home lost what single precision can't hold there (steps of 0.0625 mm at 1e6 mm: a
    0.3 mm fillet, a Ø0.1 hole), and nothing said so. Moved a long way off, the file can't hold a small feature, and the
    export says so as before (`swarf.export-tolerance-unkept`), and what it calls open is what the file holds open.
  - *The bound* is 1e-12 of the model's largest coordinate (as drawn or as placed, whichever is larger), never under
    1e-12 mm, along each axis. Measured over every kept solid, as it is, turned and moved, and turned, moved and joined,
    the farthest apart Kerf gives one point is 4.2e-17 of the size (`forms/mirror-about-a-face`), so the bound spares
    about 24,000 times that; and it is 1e-9 mm on a part a metre long, ten million times under 0.01 mm, so it closes no
    gap a slicer or a maker could see (a test holds a 1e-6 mm gap open, and said). Points are connected sets, so a run of
    nodes each within the bound of the next is one point however long (forty 0.9 of the bound apart span 35 bounds);
    harmless at Kerf's spacing, as Kerf takes points nearer than 1e-7 mm as one itself and its meshes put none so near.
  - *The same whatever order:* the sets are found on a grid of cells 64 bounds wide, looking in the cell beside wherever
    a node is within twice the bound of a side (a side's own rounding can't part a pair), and held to every pair
    compared, in shuffled orders, by a test; a node at an earlier node's very place joins it without being compared
    again, so a crowded point costs its count, not its square. Each point is at its first node's single-precision place,
    so an unplaced solid's mesh nothing split is byte for byte what it was.
  - *What changed in kept files:* a solid placed in the file itself (a Move at its end, a body of a part moved) is now its
    as-drawn triangles, which Kerf may lay across a face otherwise once placed (another diagonal): closed, as many points
    and triangles, the same points. A Join or a Cut of a part turned and moved is now closed, with the triangles and
    volume of the same parts joined as drawn and then turned and moved. Anything still open is said by
    `swarf.mesh-open`. A guard sweep turns, moves and joins every kept solid.
  - The view draws Kerf's own mesh of the placed solid, face by face: a 1e-15 mm difference draws nothing, and nothing in
    it joins points by value.
- **A body's name** in a 3MF is the name the view's list of bodies gives it (`ShapeExport.BodyName`): its node's name,
  and "body 2 of 3" where the node's result has several. That is the honest name: it is what the maker named, and what
  they see beside the body's eye. A list's items and a group's shapes each carry their own node's name. A body whose
  node has no name is listed by its place ("node 4") and that is said (`swarf.export-body-unnamed`), saying to name the
  node; a lone body with no name is left unnamed, for the slicer to name after the file. Made-by history isn't a name:
  it says what a node made, not what the maker calls it.
- **3MF**: an object and a build item for each body, in millimetres (`unit="millimeter"`), each point where the model has
  it, so no build item carries a transform (the specification's identity). Read back in the tests by a reader of the
  tests' own against the 3MF Core Specification's structure (content types, the root relationship, the model's
  namespace, unique object ids, every build item an object, every index in range), each mesh closed and enclosing the
  solid's volume less at most the tolerance times its area. **STL** is binary, every body in one list (STL has no
  bodies), its header never beginning "solid", read back by the tests' reader and Kerf's. **STEP** is Kerf's, its time
  stamp fixed (`ShapeExport.StepTimestamp`), so the same model writes the same file whenever it is written. No file
  holds a time, a machine's name or a path, and every number is written with a point in any culture (a test writes
  each in German and in French).
- **An outline** (SVG, DXF) is of the selected sketch, in its own plane, or of the one flat face picked, in its plane as
  seen from outside the part, with its holes; `--face N` on the command line and `face` for the assistants take a face
  by number. A line, an arc or a circle is written as one, never as points; DXF (2013, by Kerf's writer, `$INSUNITS`
  millimetres, layer `outline`) holds ellipses and splines exactly; SVG (millimetres, a view box that fits, hairline
  strokes of 0.0254 mm, no fill) writes them as points within the export tolerance, said (`swarf.curve-approximated`).
  **Each kind of curve has one place** (`Outlines.Segment`): a new kind of sketch geometry is added there, and a kind it
  doesn't know is refused (`swarf.export-curve-unknown`), never written as something else. **A sketch is written as its
  curves, as drawn, not as its faces** (*added* 22 November 2026, *proposed*): a sketch's faces are the regions of its
  curves, so where they cross (a pattern's copies overlapping, said by `swarf.sketch-curves-cross`; a line drawn
  across) Kerf splits each curve at every crossing; the pieces of one circle, arc or straight line that meet where more
  than two ends meet are joined again into the curve (each copy whole), and a piece lying along another (the edge
  between the two faces a line drawn across parts, where the line is too) is written once (`Outlines.Whole`). A sketch
  whose curves don't cross is written exactly as before; an ellipse's or a spline's pieces are left as split. So a
  cutter cuts what was drawn, and a round trip reads back the same curves: a rim and six overlapping holes is seven
  circles in the file and, imported again, the same 25 faces of the same area (before, the pieces were joined into
  loops never drawn, and six overlapping circles alone came back as nothing). A file's reader keeps the faces a cutter
  reads (even-odd), where the sketch keeps every region, so where a region lies inside none of the curves (the middle
  of a ring of overlapping circles) the two still differ, and the sketch's warning says its curves cross. A sketch's ellipses and
  splines (draft 20) come through it: an ELLIPSE and a SPLINE in DXF, read back with the ellipse's area π·a·b; points
  within the tolerance in SVG, said, with length and area within the tolerance of the sketch's own (the two kept forms).
  Construction geometry, the helper lines the Ellipse and Spline tools add (`ID_major_axis`, `ID_minor_axis`,
  `ID_closing`) among it, and a sketch's points are left out, each kind said once; a face that isn't flat is refused (`swarf.export-face-not-flat`).
- **Open in slicer** (desktop only; absent from the browser's palette, where nothing can be started) exports a 3MF and
  opens it in the maker's slicer: PrusaSlicer, OrcaSlicer, Bambu Studio or UltiMaker Cura, found where each installs on
  macOS, Windows and Linux (Flatpak's too), or the system's program for 3MF. The maker's choice is a preference
  (`slicer`), per machine, never in the model's file; with several found and none chosen, the first is used and that is
  said. *Changed* (the review, 22 November 2026: a clean-up by age followed a planted link and deleted the maker's
  files): **the folder is the maker's own, never a shared one** (`Slicers.Folder`): `~/Library/Caches/Swarf/slicer` on
  a Mac, `%LOCALAPPDATA%\Swarf\slicer` on Windows, `$XDG_RUNTIME_DIR/swarf/slicer` on Linux where it is set, else
  `$XDG_CACHE_HOME` or `~/.cache`, never the system's temporary folder (on Linux everyone's `/tmp`). Before anything is
  written, that folder and the one Swarf made above it must each be a real folder, not a link or a reparse point, and on
  a Mac and Linux are made owner-only, which only their owner can do, so one that is someone else's is refused
  (`swarf.slicer-folder-not-own`), and nothing is written. **Nothing in it is ever deleted** (the smallest rule that
  can't harm): one file a document, under its name (made safe: no separators, no Windows device names, no leading dot,
  at most 80 characters), **written over** each time, so a slicer that has it open can load it again; a link left in
  the folder is passed over, never written through; where a file can't be written over, the next free name is taken,
  said. Every file Swarf exports, there or anywhere (the app's on a disk, the command line's and the assistants'), is
  written to a temporary name beside it and moved into its place (`WholeFiles`). Where a name is passed over, the note
  says why (a link there, a folder there, or the system refusing it), so it appears whole or not at all, and
  a failed or cancelled export leaves what was there. All starting is through one launcher (`ILauncher`), faked in every
  test: nothing real is ever started by a test. A slicer that can't be started is said in Swarf's words, with where the
  file is (`swarf.slicer-not-started`). Cura's version folders are compared as versions (5.10 after 5.9); on Linux a
  snap's command and an AppImage in `~/Applications` are found too.
- **What the assistants' and the command line's export may write** (the review): the path must end with the format's
  extension (`swarf.export-wrong-extension`), and a file already there is written over only if Swarf wrote it, by the
  mark every file of Swarf's carries (`ShapeExport.Mark`, "Written by Swarf": a 3MF's `Application` metadata, a binary
  STL's header, a comment at the start of a STEP, an SVG and a DXF), and only if it isn't read-only
  (`swarf.export-would-overwrite`), as `new_graph` writes over nothing. So a slicer's own project 3MF, any file from
  elsewhere, and an ASCII STL (which Swarf never writes) are never written over by them; the app's own dialog may, as
  the maker chose the file there. The reply names every
  body written, and, on the graph open in Swarf, says that the bodies the maker has hidden are written too. Every
  refusal there has a code: a node that isn't there (`swarf.export-no-such-node`), no `--out` (`swarf.export-no-out`), a
  format that isn't one (`swarf.export-unknown-format`), a face that isn't a number from 0 (`swarf.export-no-such-face`),
  an empty sketch as STEP (`swarf.export-nothing`). A name of nothing but spaces is no name. No coordinate in a 3MF is
  written with an exponent (Kerf's writer, from 0.10.0-offline.3: its numbers the shortest that read back the same).
  *Changed* (24 November 2026): one within a millionth of a millimetre of nothing was written 0 by Swarf's own writer; Kerf
  writes the number it is, in full, which reads back as itself, and no kept file depends on it;
  the SVG writes none,
  and the DXF's entities none (its header holds AutoCAD's own placeholder extents, `1E+20`, as AutoCAD writes them).
- **Said, never quiet:** every refusal and every note has a code and words a maker can act on, in the banner, on the
  command line (`WARNING … (code)`) and in the tool's reply alike; no exception's own text reaches the maker (a fault in
  Swarf's code goes to the fault net). An export runs off the UI thread, says which body it is meshing, can be
  cancelled, and is of the graph as it was when asked; the store is never held. The notes come from several sources in
  order (the target's, then the mesh's or the outline's), so another source (a suppressed node, say) adds its own.
- **What it costs** (measured on the owner's Mac, a report, not a check): the bracket, the heaviest kept example, as
  3MF at 0.01 mm is 5,142 triangles, 56 KB, in about 110 ms; as Kerf's exporter wrote it at 0.02 mm (relative to the
  part's size, so finer than asked on its small curves) it was 11,110 triangles, 179 KB, in about 360 ms. At 0.02 mm now
  3,922 triangles; at 0.05 mm, 2,418. Every kept example's mesh passes its checks with no note.
- **No new keys.** The palette holds the exports, the tolerance's two choices (**Export tolerance: fine, 0.01 mm** and
  **coarse, 0.05 mm, for a large model**), **How large an export would be**, **Open in slicer** and **Slicer: use …**.

*Changed* (*proposed*, 1 December 2026, warnings PR B; C10): **an export says every warning Kerf gave in making it.**
`Exports.Write` is taken outside any node: what Kerf raised in it (the way up's boxes, a body's box, a Boolean's clean)
and the warnings of the volumes it read are among the file's warnings, after the writers' and the meshes', each once
(none whose Kerf words are said already); the check of a body's mesh against its volume says the volume's own by the
body's name ("Kerf warns about this lid's volume."). The app, the command line and the assistants show them as every
warning of the file.

**C28. What an import reads, and what it gives.** *Proposed* (22 November 2026, the roadmap's "Import", for the owner;
*changed* the same day by the review, below): the mirror of C27. The simple case is one action that asks nothing but an
STL's unit (below):
**Import…** in the palette, or a file dropped on the window, brings a STEP, STL, 3MF, SVG or DXF file (or a picture to draw over) in at true size, as one
node after the selected one, named after the file, one undo step. Every head imports through one place (`Importing` in
`Kerf.Swarf.State`): the app, `swarf import` and the assistants' `import` tool.

- **What a document may read: one rule, in one place** (`ImportFiles.ReadAt` and `ImportFiles.Load`). *Changed by the
  review* (a file named `secret.stl` that was a link to a key was read, and "Keep it in the document" then carried it
  off in the next document sent; a `//host/share` path would have made a Windows machine connect to that host on
  opening):
  - **Opening a document reads, without asking, only files inside its own folder and its subfolders**, judged on the real
    path of the final target (every link along it followed, `..` collapsed, case compared as the system compares it), and
    only where that target is an ordinary, non-empty file whose own name has the importing kind's extension, at most
    256 MB. A link that leaves the folder, a target of another kind, a folder, a device: not read, said.
  - **A file outside the folder isn't read on opening.** Its node says "This document links to …, outside its folder;
    Swarf hasn't read it" (`swarf.import-file-outside`, an error so nothing after it runs on nothing) with one action,
    **Read it**, which is the maker choosing that file; the file is read on a worker and given to the document only if
    the document is as it was, else read again from the document as it now is (the choice is remembered, so that is the
    same read), and only if it keeps changing, three times, said ("wasn't read: the document kept changing",
    `swarf.import-file-not-read`), so a second Read it works (*changed by the review's fourth round*: the read was
    dropped without a word where an edit was made meanwhile). The choice is remembered on this machine for this document and
    that file, by both real paths, in the preferences (`import.chosen`), never in the document: a document moved or sent
    elsewhere asks again. A file the maker picks through Import… or Choose file… is chosen by that act, and remembered for
    the document when it is saved. A document never saved has no folder: nothing kept by path in it is read on opening (a
    recovered one asks).
  - **Never a network path or a device:** `\\host\…`, `//host/…`, `\\?\UNC\…`, `\\.\…`, `\\?\…` are refused on every
    system by their text, before any call to the file system. A drive letter, mapped or not, is the maker's own.
  - **The command line and the assistants** read a file to import only where the caller names it, by the same rule for
    the target (ordinary, its own kind, no network path). Opening a document there follows the document rule; `swarf …
    --read-outside yes` reads its files outside its folder, and the assistants have no such switch (their file access
    is the paths the caller gives). *Changed by the second review:* `swarf import` of a file outside the document's
    folder keeps it in the document where the caller hasn't said and it fits (32 MB), saying so, so a later command
    has it; kept by path (`--embed no`, or too large), the reply says later commands read it only with
    `--read-outside yes`.
  - **A folder too wide to be a document's own** (*the second review*): a document saved in the home folder, a volume's
    root, the system's temporary folder, or the Desktop, Documents or Downloads folder itself (not a folder inside them)
    would have every file of an imported kind below it read without asking; there, every file kept by path is treated
    as outside, and asked (`ImportFiles.IsWide`).
  - **A link's target is judged by its text before any call on it**, at every link along the path: one to another
    computer or a device is never followed (on Windows, merely looking would connect).
  - **What this rule doesn't cover**, said rather than hidden. A **hard link** inside the folder to a file elsewhere is,
    to the file system, that file: Swarf can't tell it from any other and reads it. A file **changed between the check
    and the read** (swapped for a link after its real path is judged, before it is opened) is read as it then is: .NET
    gives no cheap way to open a file and then ask the opened file's real path on every system, so the check and the
    open are two steps. **A remembered choice binds places, not content**: Read it approves that one file, by its real
    path and the document's, whatever it holds later (a change to it is said, as any change is). And **an assistant
    may import any file of an imported kind its caller names**: the assistants' file access is the caller's.
  - **Nothing unparsed is kept:** a file is parsed as its kind before its node is added (`Importing.Unreadable`); one
    that doesn't parse isn't added, its bytes aren't kept, and no message quotes its content (Kerf's parser's words aren't
    passed on for an unreadable file). "Keep it in the document" works only on a file whose node has a result.
  - **The exported C#** never names a file that wasn't read, says in a comment at each path that it is a file of the
    machine it was exported on, and says in the export's notes which files it reads (`swarf.export-reads-files`).
  - **Each distinct file is read once**, however many nodes name it, and the bytes shared; the nodes' imports, of one
    content, are worked out once (the cache's key is the content's hash). A document's files together may hold at most
    512 MB (two of the largest files Swarf imports); a file past that isn't read, said. A suppressed node's file isn't
    read. Measured: thirty nodes naming one 19.4 MB STL hold 38 MB (the file and its mesh), worked out once, in 0.13 s.
- **The file** (D19 of format-4.md, as built): in the document up to 2 MB, by its path relative to the document beyond
  (the maker can keep one kept by path in the document from the inspector; the browser keeps every file in the
  document, said); a document saying its file is larger than 32 MB is refused on reading, and one whose text is longer than 32 MB
  could hold is refused as its lines are read, before any is decoded. A missing file is the node's
  error (`swarf.import-file-missing`), a changed one warns (`swarf.import-file-changed`) until **Take the new file**.
  Files kept by path are read when the document is opened or reloaded, not watched while it is open (a change is seen
  on the next open or reload), and a file kept in the document can't be put back by path but by choosing it again
  (Choose file…).
- **Bounded, and stoppable.** Every read is the node's evaluation, off the UI thread, cancelled with its run, checking
  the token in every loop of Swarf's. What Kerf does that can't be stopped once begun is bounded first, so each call is
  short: reading a STEP or an STL (Kerf's own limits), a loop's wire and face (at most 6,000 straight lines, built as
  Kerf's polygon in linear time, or 3,000 pieces with curves among them), finding regions, uniting overlapping filled
  shapes, and Mesh to solid (20,000 triangles). *Changed by the second review* (a filled star of 1,999 lines, few
  pieces but two million crossings, ran for minutes; 400 overlapping circles, 22 s and 2.4 GB): **what is bounded is
  the crossings, not the pieces**, and **the whole drawing's total**, not each shape's. Before anything is handed to
  Kerf, a drawing's outlines are put in a grid and their crossings counted as they are found, the counting itself
  bounded (40 million comparisons) and stopped when asked: at most 3,000 crossings in one shape's regions, 6,000 in all
  the drawing's shapes together, 12,000 of any kind (between shapes too, where unions and regions work), and at most
  shapes united only as far as their uniting is estimated to take about two and a half seconds (*changed by the third
  review*, which found the count of shapes refusing ordinary files: the bound is on a piece's size and the work, and a
  piece is united in pairs, then pairs of those, so each union stays small; *changed again*, 22 November 2026,
  *proposed*: it was 2,000 shapes in one piece and 4,000 in the drawing, and two chains of 2,000 overlapping circles
  took 7.5 s or more; **the bound is now the work, not the count**, each shape's cost estimated from its pieces, by
  weights measured and fixed as constants (`DrawingSketch.UnitingLine` and the rest: a line along X or Y 0.12 ms, one at
  a slant 0.5, a circle or arc 1.9, any other curve 2.2), every piece's together at most 2.5 s (`MaxUnitingCost`).
  Measured, warm: QR codes as separate squares, version 1 0.3 s, version 10 (57 × 57) 1.5 s, version 15 (77 × 77) 1.7
  s, all coming in; a chain of 1,000 circles 2.2 s and chains of 1,000 and 200 2.4 s, coming in; 2,000 circles in one
  piece refused in a tenth of a second, with nothing handed to Kerf; the refusal says the count and that it is too
  much to unite in good time). Outlines with no fill that cross one another
  past the 3,000 are said as the drawing's outlines crossing that often, more than Swarf cuts apart, with what to do
  (unite or fill them where they were made, or take What is filled), not as one shape's curves. Past any of them it is refused in words with the count
  (`swarf.import-drawing-too-tangled`), before anything is built, in milliseconds; a mesh's crossing check is bounded the
  same way (a fan of 20,000 triangles round one corner is checked in a fraction of a second, or said unchecked).
  Measured (Release, this machine), each refused or made in under a second, and each stopped within 10 ms of being
  asked: a filled star of 1,999 lines, refused in 0.16 s (18 MB); 400 overlapping circles in one path, 0.05 s (10 MB);
  50 stars of 399 lines, 0.8 s; 2,000 overlapping circles each its own shape, 0.08 s (58 MB); a DXF of 6,000 concentric
  circles, 0.7 s; an STL fan of 20,000 triangles, checked in 0.18 s. *The third review's ordinary files*, each made:
  500 letters each with its counter, 1.0 s; a QR code of 986 touching squares (as rectangles or as one path), 0.9 to
  1.4 s, 104 pieces; a chain of 300 circles each overlapping its neighbours, 1.3 s, one face. These figures are a
  report (`ImportCostTests`, off by default); the tests that hold the bounds count the comparisons made and the calls
  into Kerf (`ImportCounts`, never written into exported C#), never the clock. An SVG nested more than 64 deep is refused by a first pass that streams the XML and builds nothing (150,000
  deep: refused in milliseconds); a STEP's unit is read from its structure in one pass (comments and strings passed over),
  so a file repeating LENGTH_UNIT costs no more than its length; a drawing's loops are nested by a grid, so 4,000 squares
  nest in a fraction of a second.
- **Someone else's data, besides:** STEP is read from its bytes, so Kerf refuses one referring to other files
  (`swarf.import-step-references`); SVG's XML is read with its DTD ignored (never processed: no entity expanded, none
  fetched, a document using one refused) and no resolver, an image's or a `use`'s link left out and said; no network
  request is made. Counts are bounded with a refusal (`swarf.import-too-large`): ten million triangles (a binary STL's
  claimed count checked against its length first, and a file shorter than it claims refused as cut short), 500,000 SVG
  elements, 500,000 DXF entities, 200,000 curves a drawing; a NaN, an infinity or a point a kilometre away is refused.
- **STEP** gives a solid, each of the file's solids a body (C17), named "node, name" from the file where it names them;
  Kerf converts its unit, and Swarf reads the unit the file's representation context assigns (what Kerf applies) to say
  which it was (`… in inches, converted to mm`), warning where there is none (`swarf.import-step-no-unit`). *Changed*
  (*proposed*, 24 November 2026, Kerf 0.10.0-offline.3): Kerf names the units (`ModelNode.FileUnits`) and warns of a part
  that declares none and of several (`exchange.unit-missing`, `exchange.units-mixed`, its decision 4704), every
  representation checked, as Swarf's own reading did; Swarf's reading is gone and Kerf's warnings are said in Swarf's
  words, the parts Kerf names in its own as the detail. **New:** where only some parts declare none,
  `swarf.import-step-no-unit` says "Some parts of … don't say what unit their lengths are in", which Swarf's reading
  missed. Swarf reads through Kerf's `Step.Read`, placing each part by its assemblies as `Importers.ImportStep` does,
  because the latter drops the units (request 49). **An assembly within an assembly now places its parts by every
  assembly above them** (24 November 2026): Swarf's own walk of Kerf.Modeling's tree read each part where its own
  placement put it, leaving out the placements of the assemblies it sat in, while the exported program (its solids of
  the whole tree) placed them; the two now agree, and a nested STEP file's parts move to where its assemblies put them.
  **A unit converted from another but given no name** (`CONVERSION_BASED_UNIT('', …)` with a factor) is converted by
  Kerf, which leaves it out of the units it names and warns of none; until Kerf keeps it, Swarf reads the file's unit
  contexts where Kerf warns, says "in a unit converted from another, converted to mm", and, where every context's length
  unit is the unnamed one, warns `swarf.import-step-unit-unnamed` alone, never "read as millimetres" nor to scale it by
  25.4, which would make the part 25.4 times too large. Where some context has no length unit at all, its parts are read
  as millimetres, so `swarf.import-step-no-unit` is given as well, naming them (the review's third round: a part with no
  unit beside unnamed inches came in 25.4 times too small, said only as converted). *Changed* (*proposed*, 25 November
  2026, Kerf 0.10.0-offline.4, request 51): Kerf keeps such a unit (`""` among the units it names) and warns of it itself
  (`exchange.unit-unnamed`, never a unit missing), so Swarf's reading of the file's unit contexts is gone: Kerf's warning
  is said as `swarf.import-step-unit-unnamed`, once however many sizes Kerf warns of, and a part with no unit at all is
  Kerf's `exchange.unit-missing`, said as `swarf.import-step-no-unit` beside it, as before. What isn't a
  solid is left out, by kind and count (`swarf.import-step-left-out`); an assembly is flattened into its placed solids,
  said (`swarf.import-step-flattened`); a solid Kerf finds invalid, or inside out, is said. A file of no solid is an error.
- **STL** gives a **mesh**, a kind of value of its own, never a solid: shown (the view's note says "a mesh, not a
  solid", every time), placed (Move, Rotate), measured whole (a picked face of it is refused, as Kerf's area of a face of
  triangles isn't the mesh's), its health reported in its summary and as warnings: closed or with holes
  (`swarf.mesh-open`), edges of more than two triangles, triangles wound against their neighbours, inside out, of no area,
  crossing each other (two triangles cross where each has corners strictly on both sides of the other's plane and the
  two meet along a segment of some length, so crossings at whole-number coordinates, through edges and corners, are found,
  and touching faces, a corner on a face or faces in one plane are not crossings; checked up to 200,000 triangles, said
  beyond), separate pieces (a shell inside a shell is two). STL says no unit: millimetres, said with the size
  (`swarf.mesh-unit-assumed`), and the inspector's **Unit** (mm, cm, m, in) changes it. *Changed* (*settled*, owner, 1 December 2026,
  before 1.0, "Switching, annoyances and reviewers", item 4; built 4 December 2026, below): **every STL import asks its unit**, as an
  STL says none: millimetres, inches or centimetres, **Swarf's guess from the mesh's size chosen already**, and the
  answer kept on the machine as the next import's default. The one exception to "the simple case asks nothing" (above):
  a wrong unit is a part 25.4 or 10 times wrong, which no one should find at the slicer. The inspector's Unit still
  changes it afterwards. *Settled* (owner, 2 December 2026): where no one can be asked (the command line, the
  assistants' `import` tool, tests), **an optional `units` argument** gives the unit, and **without it the mesh is read in
  millimetres with a warning** (`swarf.mesh-unit-assumed`: "STL has no unit; read as millimetres. Give `units` to be
  sure."), never a guess from the size, so the same file always reads the same way. *Built* (4 December 2026,
  `feat/stl-units`, draft 36):
  - **The question** is the banner's, as every question is: "What unit is part.stl in? STL says none. Its largest side
    is 2 mm in millimetres, 51 mm in inches or 20 mm in centimetres. Likely inches." Every reading is said, so a guess that is the last answer (likely in two units, as most parts are) never
    hides the other. Its answers are **Millimetres**, **Inches** and **Centimetres**, the guess
    first and in the accent (the first Tab reaches it, Enter takes it), then **Cancel**, which Esc gives and which
    imports nothing, said. It is heard with its answers, each answer's help the question. The answer is kept on the
    machine (`import.stl-units`, read as kept at the moment of asking) as the next import's default; a unit changed later
    in the inspector is the node's edit, not an answer. An STL chosen again (Choose file…) is asked too, the node's own
    unit offered first, its answer and the file one edit. A document replaced while its file is read or the question
    waits is never given the import: the question is withdrawn, said.
  - **The guess** (`MeshImport.Guess`, *proposed*): the part's largest side with its numbers read as millimetres; the
    last answer where the part is a likely size in it (3 mm to a metre across), else the first of millimetres, inches
    and centimetres that makes it one, else the last answer, said as no unit making it a usual size. Only an offer.
  - **The node's Unit** (`unit`, mm, cm, m or in) has no default: given is the maker's answer, Millimetres included,
    and not warned of; not given is millimetres with `swarf.mesh-unit-assumed`. A 3MF is never asked, and its Unit is
    left out. The routes' **`units`** (`swarf import … --units in`, the assistants' `import` tool's `units`) takes a key
    or a name in any case; one Swarf doesn't know is refused naming those it does (`swarf.mesh-unit-unknown`), and one
    given for a file other than an STL is refused (`swarf.import-units-not-stl`), nothing imported either way.
  - **The scale is Kerf's, as it reads the file** (`Importers.ImportStl` with the unit): Kerf refuses a placement with
    a scale, and a mesh's precision (a later Kerf's mesh Booleans take a floor from the coordinates read) is then that
    of its numbers in millimetres, never of the file's numbers scaled afterwards.
  - **The exported C#** reads an STL through `ImportedStl(file, units: "in")`, the unit left out where the node has
    none (`ImportedStl(file, name: "part.stl")`), when the program reads millimetres and keeps `swarf.mesh-unit-assumed`
    in `Warned.Said` as it runs, with the file's name and size, as the node's. **An assistant never guesses `units`**: a
    unit given is the maker's and nothing warns of it, so the tool, the skill and assistants.md say to ask. The command
    line refuses an option a command doesn't take, naming those it does (`--unit` is import's other name for `--units`).
  - **The file** is at draft 36 (format-4.md, D19), and a file of another draft is refused, as D16 says. A released
    file (format 3, Swarf 0.1) holds no import, as imports came with format 4, and is refused by format 3's own message
    as before. Text with a byte-order mark or a
  space before `solid` is text; one that ends before `endsolid` is said. Every number, text or binary, vertex or
  normal, is checked before the mesh is used, and one that isn't a finite number is refused: a text file's naming its
  line (a word, `1,5`, `1e999`, NaN), a binary file's naming its triangle (`swarf.import-stl-not-finite`). *Changed*
  (*proposed*, 24 November 2026, Kerf 0.10.0-offline.3, request 39): Kerf reads a binary STL by its length and refuses a
  corner that isn't finite itself (`exchange.not-finite`), and one further than a billion of the file's unit from the
  origin (`exchange.out-of-range`, said with the same code, the limit in that unit and in kilometres); a binary file's
  normals aren't read (Kerf works them out from the corners), so one that isn't finite is no longer refused. Swarf's
  retry of a binary file as text is gone, and with it `swarf.import-stl-kerf-refused`. **Swarf still reads a text file's
  every number itself, for now** (review of 24 November 2026): Kerf's text reader stops at a vertex line it can't read
  and keeps the triangles before it, reporting success, so two cubes with a word in the second's first vertex came in as
  the first alone, and `1,5` as a wrong corner; the check goes when Kerf refuses such a line itself (C5's rule: a
  workaround for Kerf is Swarf's only until Kerf is fixed). *Changed* (*proposed*, 25 November 2026, Kerf
  0.10.0-offline.4, request 50): **Kerf refuses such a line itself**, so Swarf's own reading of a text file's numbers is
  gone. A vertex line that isn't `vertex` and three numbers (a word, `1,5`, `10 20`), a facet without its `outer loop`,
  `endloop` or `endfacet` (a polygon's fourth corner, which was dropped without a word), or text that ends inside a facet
  is refused naming its line (`swarf.import-stl-malformed`, Kerf's `exchange.malformed`); a corner past a double's range
  (`1e999`) is `swarf.import-stl-not-finite`, naming its triangle. A text file's normals aren't read, as a binary file's
  aren't, so a normal that isn't a number is no longer refused: the mesh is the same without it. The closing `endsolid`
  is Kerf's to look for (`exchange.unterminated`, said as before, `swarf.import-stl-truncated`); a triangle with two
  corners at one point, which Kerf's reader passed over quietly, is left out and said, naming the first
  (`swarf.import-stl-dropped`, Kerf's `exchange.triangles-dropped`); data past the limits is `swarf.import-too-large`.
  Kerf 0.9.0 can't cut or join with a mesh, so
  nothing that wants a solid takes one; **Mesh to solid** makes a solid of a sound mesh (closed, one piece, facing out,
  not crossing itself) of at most 20,000 triangles, and refuses any other saying which fault.
  - **A mesh in a list beside solids** (*proposed*, 24 November 2026; it was dropped from the view and every export
    without a word) is one of the list's shapes: drawn as its triangles, a body in the view's list with its own eye, and
    counted in the bed's fit. The shapes together are then an assembly, never a part, so nothing reads the triangles as
    a solid's faces; their **Size** is each shape's own box together (Kerf's box of the assembly passes over a mesh's
    face of triangles), and their **Volume** the solids' exactly and the meshes' by their triangles, each said, or not
    given where a mesh isn't closed. An **STL or 3MF** writes it with its own triangles as imported, to single precision
    (as both files hold points), never meshed to the export's tolerance, in the list's order, through Kerf's writers:
    Kerf's face of the triangles, meshed by Kerf, keeps them as they are, corner for corner and in order (tested against
    the source file; a triangle of no area, which Kerf's reader passes over, is the one difference, and is said as
    unsound); a 3MF as an object of its
    own, named as the view's list names it (a 3MF's bodies each its own, "name, body", as Check fit names them too). A
    mesh that isn't sound is said with the file (`swarf.export-mesh-unsound`): open, flipped, inside out, degenerate or
    crossing itself; separate pieces alone are no fault (an STL of several parts). A mesh past the triangles Swarf writes
    is said as too large itself (`swarf.export-mesh-too-large`), never as a tolerance to coarsen. A sketch beside them is
    left out of an STL or 3MF, said (`swarf.export-sketch-left-out`). A **STEP** writes the solids and sketches and says
    each mesh left out by name (`swarf.export-mesh-left-out`), and refuses meshes alone. **Turned for printing**, the
    solids rest on the face chosen for the bed, as the print checks checked them, and a mesh is moved with them, so it
    stays where it is beside them; one that then reaches below the bed is said by name (`swarf.export-mesh-below-bed`),
    with what the slicer will do (an STL's whole is lifted, so the solids stand in the air above their face; most
    slicers drop or cut a 3MF's object on its own), as moving the solids off their face to suit it would print them
    other than checked. Meshes alone aren't turned (no
    face of a solid to put down), said (`swarf.export-not-turned`). **Put on the bed** works on a list's face (its
    solids together are the printed part). The **print checks** check the solids and say each mesh not checked, by name,
    the bed's fit included; meshes alone are refused as one is (`swarf.print-mesh`). **Check fit** measures it against
    the solids on its triangles, as it measures a mesh alone. **A mesh alone** is written the same way by an STL or a
    3MF, unnamed where its node is, as a lone solid, and refused by a STEP, saying a mesh isn't a solid; shown, it counts
    in the bed's fit.
- **SVG and DXF** give a sketch on a plane (XY unless chosen), fixed to its file as Text is, not solver geometry; each
  curve the kind it is, exactly. *Changed by the review* (an SVG `<polygon>` lost its last corner; overlapping filled
  shapes failed; the fill rule wasn't read): two meanings, as the file has them.
  - **Which: Faces from** (*the second review*; a filled engraving with a cut line drawn round it came in as the two
    stacked, twice its area). **Stroke only paints a line.** Where a file fills anything, its faces are what it fills,
    and a shape with a stroke and no fill is a **construction line**: in the sketch, seen and snapped to, never a face,
    said once with the count ("3 outlines with no fill came in as construction lines",
    `swarf.import-drawing-construction`). Where a file fills nothing (a DXF, a laser's SVG), its outlines nest as below.
    The import's **Faces from** (`faces`, under More options) chooses otherwise: **Automatic** (`automatic`, the rule
    just said), **What is filled** (`filled`: fills only, every outline a line) or **Every closed path** (`paths`: every
    closed outline a loop, filled or
    not, nesting even-odd, those that cross said). A 20 mm filled square with a 20 mm cut line on it is 400 mm²; a 10 mm
    filled square inside a 20 mm cut line is 100 mm², or 300 under Every closed path; a filled disc with a cut circle in it
    has no hole, but under Every closed path does. **What paints nothing:** `display:none`, `visibility:hidden` and
    `opacity:0` hide a shape (left out, counted); `fill-opacity:0` is a shape unfilled (its stroke a line, or with none,
    left out), said with the count (`swarf.import-svg-fill-transparent`); a shape with neither fill nor stroke paints
    nothing, left out.
  - **What an SVG paints:** a shape with a fill (SVG's default) is the area it paints, by its own fill rule (nonzero
    unless `fill-rule: evenodd`, from its attribute, its style, a class's or an id's rule in a style sheet, or a group's),
    a path crossing itself or its subpaths crossing each other resolved by that rule (Kerf's regions of its curves, each
    kept where the rule paints a point inside it), an open subpath closed for filling (said), and every painted shape
    united with those it overlaps or touches, and only with those (*the third review*: a letter's counter, its own
    subpath, is its hole by the fill rule, never a shape overlapping it; separate letters are separate faces; squares
    that touch, a QR code's, are the few pieces they paint). A path of no signed area that crosses itself still paints: a bow tie
    (`M0 0 L10 10 L10 0 L0 10 Z`) is its two triangles, 50 mm², under either rule. Two overlapping rectangles are their union; two squares drawn the same way
    round paint 400 mm² under nonzero and 300 under evenodd; a circle filled inside another is a disc.
  - **What a cutter reads:** a DXF, and an SVG shape with no fill (drawn as lines alone, as a laser file and Swarf's own
    export are), is outlines: closed loops nest even-odd, a loop inside another a hole, one inside that a face again;
    loops that cross each other, or run along each other, are cut where they cross, by Kerf's regions, each piece a face
    of its own, said (`swarf.import-drawing-loops-cross`), and as a level of the nesting together (a hole of two
    crossing squares in a plate is their union); a loop that crosses itself is split where it crosses, each part a face,
    said. A hole that touches its outline or another hole is made by Kerf's regions too, kept even-odd. Two squares
    side by side are two faces that touch.
  - **Open curves that branch** (*added by the second review of Make editable*, 23 November 2026, *proposed*): where a
    DXF's or SVG's open curves meet more than two at a point, chaining them closes no path of their own (two squares
    drawn as seven LINEs, the middle once; a common-line nest of parts), and the import's rule gave no face though a
    cutter reads parts. Of each cluster of open curves joined end to end where one branches, the curves on some closed
    round (no bridge of its graph) enclose areas, and **every area they enclose is a face**, as a sketch's Every region of
    them gives (`RegionsOf`, `Keep.Every`); a tail stays an open curve. Said, with the place, as a warning
    (`swarf.import-drawing-open-branch`, "Open curves of seven.dxf meet more than two at a point, at (20, 0), so they
    close no path of their own: every area they enclose is taken as a face"). *Changed by the review's fourth round*,
    which found clusters left open curves without a word where they touched a part, lay inside an L-shaped part's box or
    two clusters' boxes met, decided by boxes alone: clusters whose boxes meet are taken together, so where they cross
    Kerf's regions cut them, never two faces stacked. *Changed again by the fifth round*, which found a frame and title
    block round a part made faces of 28,400 mm² round it and text drawn as lines made faces on it, said only as an
    overlap: **a cluster whose faces overlap another face of the drawing** (measured by Kerf once made, more than a
    millionth of the smaller's area), lying on it or round it, **stays curves**, said with the place
    (`swarf.import-drawing-open-branch-on-face`); only a cluster clear of every face is its faces. One that only touches
    a face's edge, or lies inside its box, overlaps nothing and is its faces. The C# export builds the drawing to know
    which (`DrawingSketch.CSharp`). A cluster of more than 2,000 curves stays open curves and is said
    (`swarf.import-drawing-open-branch-too-large`). Never a face left out quietly. Six LINEs round one
    rectangle, a side in two pieces, chain into one loop, as before, and say nothing. Make editable converts such a
    drawing by Every region (below).
  - **A path drawn twice is one** (*the third review*: a DXF holding one square twice came in as two faces stacked,
    800 mm², double the volume extruded; duplicated entities are common in exported DXF and laser files). Closed paths
    that coincide, whatever their direction, their start or how they are cut into pieces (within 10⁻⁶ mm, every point of
    each on the other), are one, the others dropped and said with the count (`swarf.import-drawing-duplicates`); a line
    drawn twice likewise. Of one filled shape, its copies' turns are kept, so the fill rule paints as the file does (the
    same way round twice paints once; once each way, nothing). A copy 10⁻³ mm off is two paths that cross: cut where
    they cross, said.
  - **The invariant behind every drawing: no face overlaps another.** Pairs of faces whose paths say they might
    (boxes first, then how their paths stand) are measured once made, Kerf's union of each cluster against the sum of
    their areas, and an overlap is said with its area (`swarf.import-drawing-faces-overlap`), never given quietly as
    faces stacked. How paths stand is worked out by points of each tested against the other with that tolerance, so a
    side running along another's or a corner on it is touching, never inside or crossing.
  - **Every face faces up**, as a sketch's do (*changed* 23 November 2026, *proposed*, found by Make editable, below): a
    face's outer loop is run counter-clockwise and its holes clockwise before Kerf makes it, so a path drawn clockwise in
    the file no longer makes a face facing down, which an Extrude took below the plane. The C# export makes the faces
    from the same plan, so it agrees; no kept file changed.
  - True size: SVG's width and height over its view box (preserveAspectRatio's meet, slice and none), 96 pixels an inch
    where it gives no size, every transform and nested group, the drawing's own coordinates scaled but never moved to
    where they fall on the page; a shape measured in em, ex or percent isn't read, said, and a root width or height in
    them is read as no size (96 pixels an inch), said (`swarf.import-svg-size-relative`); a style sheet's rules for #id,
    .class and an element's name are read for display, visibility, opacity, fill, fill rule, fill opacity, stroke and
    stroke width, as CSS orders them (*the second review*): the style attribute above every rule, an id's rule above a
    class's above an element name's, of equal weight the later, and every rule above a presentation attribute; a rule
    of any other selector is said not read. DXF: `$INSUNITS`, every unit in the DXF reference (an unknown one said by number); LINE, ELLIPSE and
    SPLINE in world coordinates (their extrusion changes no point: an ELLIPSE's only which way it turns), ARC, CIRCLE and
    the polylines in object coordinates, an extrusion of −Z mirroring them in X by the reference's arbitrary axis, a
    tilted one, or a point off z = 0, left out as not in the drawing's plane; paper space left out, said; an unreadable
    number (a decimal comma, a missing code) or a polyline's vertex without its X or its Y a refusal naming its line; any line ending, a bare CR too; LINEs and ARCs
    that meet end to end joined into one path. Left out, by kind and count (`swarf.import-drawing-left-out`): text,
    images, `use`, hatches, dimensions, inserted blocks, points, hidden shapes, layers switched off or frozen, circles and
    ellipses of no size, splines whose knots go back; strokes' widths over a tenth of a millimetre said. A path of an
    outline whose ends nearly meet (within 0.05 mm) is left open, said with the gap.
- **Make editable** (*added* 23 November 2026, *proposed*; the roadmap's "a drawing made editable as sketch geometry"):
  one command, **Make editable**, in the palette, on the node's menu and under the file in the inspector of an Import
  drawing, of the one shape (`Editable.Unavailable`: nothing selected, several, not an imported drawing, suppressed, its
  file not read, its sketch not worked out or failed, a sketch open), turns the drawing into an ordinary **Sketch**
  (`sketch.drawn`) **in its place**: its id, name, plane and suppression kept, so whatever used the drawing uses the
  sketch, one edit, one undo step. No new kind of node: the sketch is one a maker could have drawn, its **Faces from**
  **Every closed path** (C20's "as built (Faces from)", draft 32; *changed* by the lane's second round, the same day), so
  its faces nest as the drawing's do. The work (`EditableDrawing`, Core) is done off the UI thread and the store given only the answer, refused where
  the node changed meanwhile (`swarf.editable-changed`).
  - **Exactness first, never approximated.** Each curve becomes the geometry that is the same curve: a line a line; a
    circular arc an arc (its centre, and its ends where the file's circle of its major radius puts them, as Kerf makes the
    drawing's own edge); a whole circle a circle; a whole ellipse an ellipse; a quadratic or cubic Bézier a spline of its
    own three or four points (Kerf's clamped spline with no inner knot is that Bézier); a DXF B-spline one spline of its
    points where its knots are clamped and evenly spaced and its degree is the one a sketch's spline of that many points
    has, else its spans, each a Bézier of its degree found by blossoming (a line each for degree one). What a sketch can't
    hold is refused by name and place, never approximated (`swarf.editable-inexact`): an **elliptical arc** (a sketch
    draws no elliptical arc yet, C20's "Not built"), a **rational spline** (weights that differ), a spline or Bézier of
    **degree four or more** (a sketch's spline is quadratic or cubic, its degree its count's).
  - **Constraints, conservatively.** Ends that meet in the file (within the importer's own 10⁻⁶ mm, as it joins its
    paths) are made one point, an arc's end where one is (its circle puts it there), and held by a chain of `coincident`,
    one fewer than the ends that meet, so nothing is held twice; a line whose ends have exactly one Y in the file (after
    its unit) is `horizontal`, exactly one X `vertical`. Nothing else is inferred: no tangents, equal sizes, dimensions or
    hold to the origin. A drawing's curves are free to drag where the file says nothing.
  - **Checked before it is given** (`EditableDrawing.Check`): the sketch is solved as the evaluator solves it and refused
    (`swarf.editable-differs`, said as Swarf's fault) where the solve fails or Kerf says anything is held twice or against
    itself, where any point moves more than 10⁻⁶ mm when first solved (nothing at all where the file's ends meet exactly),
    or where any curve, sampled by its own parameter against the file's piece, is further than 10⁻⁹ mm (with the
    joining's 10⁻⁶) from it; and its faces are compared with the drawing's, face for face by area and box, and its open
    curves by their length.
  - **Faces as the drawing's, by the Faces from that holds them exactly, nothing drawn twice** (*changed*, 23 November
    2026: the lane's second round, by the owner's leave for draft 32, made holes convert; *changed again by the review*,
    which found sides two faces share drawn twice, both copies held Horizontal or Vertical and refused as Swarf's fault,
    and coming apart when one was dragged). **The curves:** a face of a loop and its holes (a plate with holes, a letter
    O, an island in a hole), and the faces of outlines that cross or touch, are the file's own loops; a face the drawing
    makes of filled shapes together (united, or a shape crossing itself kept by its fill rule) is its outline as Kerf
    made it, each edge exactly a piece of the file's curve (a Bézier or a B-spline cut to its part, then into its spans).
    **A curve the file draws twice** (a side two of its faces share, each its own closed path) is kept once, said; a
    closed path of a filled shape that bounds no face is left out, said. **The choice:** **Every closed path** where it
    gives the drawing's faces exactly (a curve inside another a hole, as a drawing means, and a hole drawn later is one),
    else **Every region** where that does (faces side by side sharing a side, outlines that cross, each piece a face),
    each checked by solving the sketch and comparing its faces with the drawing's. **Where neither does,** refused in
    plain words saying why each can't (`swarf.editable-faces`): faces that both nest and meet side by side (two plates
    with holes touching along a side), and an open curve that divides a face or joins others into a loop. **Filled
    shapes whose fill rule leaves a middle unpainted**, the faces meeting only at points or along their edges round it
    (two filled circles crossing by the even-odd rule, two crescents; a star by it, its points), are said plainly first
    (*changed by the second review*): "its faces are what its fill rule paints of filled shapes that overlap, 2 faces
    that meet only at points or along their edges round a middle left unpainted, a hole that no closed outline of its
    own bounds. A sketch can't hold that.", how each Faces from fails kept as the detail. Seven LINEs of two squares,
    which the importer now makes two faces (above), convert by Every region. Never by drawing a side twice. So the three kept drawing imports, the review's four drawings sharing a side
    or crossing and its two plates sharing an arc convert, each node's result the same by Kerf's Booleans and the C# the
    same; `swarf.editable-differs` stays only as the self-check of last resort.
  - **Handles pulled back to their ends** (*added by the review*): a Bézier whose control points lie in order along one
    line (a cubic with both handles on its ends, a quadratic with one) is that line, exactly as a set of points, and
    becomes one (measured from the line, by its own pace along it); one with a single handle on its end (two control
    points at one place, which Kerf's spline can't be solved with) is refused up front, naming it and where it is
    (`swarf.editable-inexact`), as is a DXF spline with two control points at one place. Only a handle on an end counts:
    handles that meet each other in the middle (a cubic's second and third points at one place) are an ordinary curve,
    converted exactly (*changed by the second review*, which found it refused). A Bézier whose points lie along one line
    but not in order, its handles reaching past its ends, runs back over itself, which a sketch's curves can't: refused up
    front, saying so ("a straight Bézier curve whose handles reach past its ends").
  - **Ends a hair apart, never chained** (*changed by the review*: five ends each 0.9·10⁻⁶ mm from the next were made one
    point across 3.6·10⁻⁶): a meeting is every end within 10⁻⁶ mm of its first; an end near a meeting's other ends but
    not its first can't be joined without moving it further, and is refused, naming the place (`swarf.editable-ends`),
    each place once.
  - **Bounded:** the drawing's own bounds first (C28's), then at most **2,000 curves** (`EditableDrawing.MaxCurves`),
    counted from the drawing's plan before Kerf makes any of its faces (*changed by the review*: 20,000 lines in squares
    were worked into faces before the count refused them), and refused past it with the count
    (`swarf.editable-too-large`): a sketch solves, draws and offers handles for every curve at each change.
  - **What it no longer is, said** (`Told.Said`, so in the undo history too): what the sketch holds by kind, what holds
    it, that nothing else does, that **it no longer follows its file**, and what became of the file: kept in the document,
    it goes with the node unless another node keeps the same file (said by name); kept by path, the document no longer
    reads it, and the file on the disk is left. An outline with no fill that was a construction line stays one, which a
    sketch leaves out of its result, so an SVG or DXF export of it no longer draws it: said. What the import left out of
    the file (text, images) is said not to be in the sketch either.
- **3MF** (*added* 23 November 2026, *proposed*; the import lane had left it out, as Kerf reads none, request 37;
  *changed by its review* the same day) gives a **mesh**, on the path an STL takes, read by Swarf's own reader
  (`ThreeMfReader`). **Behind one boundary:** whatever a damaged file makes .NET throw (a zip directory whose count lies,
  a part that ends early, relationships that aren't XML, a mesh inside a mesh) is the reader's own refusal, "damaged",
  with where (`swarf.import-3mf-damaged`), for the import and the C# export alike, never an exception's text; a seeded
  mutation of every fixture, hundreds of changes to the zip and to the XML, gives only a read or a coded refusal.
  **The budget:** an accepted file makes Swarf hold no more than about 1 GB while it is read and shown, the triangle
  cap's own cost (four million placed triangles and four million placed vertices, kept as read and as placed, the STL
  Kerf is given to draw them for a moment, and Kerf's face). Everything that could pass it is counted before the work
  (`ThreeMfLimits`, `swarf.import-too-large` past each, each with its reason): the zip's entries from its own end
  record before its directory is read (1,000: a slicer's project holds tens); each model part's bytes as they
  decompress (512 MB, about four million triangles of XML; the relationships 1 MB) and all parts' (1 GB), never the
  sizes the zip claims, which is how a zip bomb stops, not a ratio; **the longest run of characters inside a tag** (64
  KB: a name or an attribute's value, the only text the reader makes strings of), so no string is ever large, while
  text between tags, a comment or a CDATA section (a slicer's long description in `<metadata>`) is read past in bounded
  memory and never refused (*the second review*: a 40 MB description is read in a tenth of a megabyte); the nesting (32); the vertices and
  triangles read; the objects and components (100,000), the build's items (10,000: a plate holds tens, a plate of small
  parts hundreds), the model parts (1,000) and how deep components nest (8: slicers write one or two levels), which also
  ends an object made of itself, counted per placing as the tree is walked (*the second review*: a chain of 5,000
  components overflowed the stack; the walk and the placing now keep their own stack, so no file is recursion deep,
  and a chain at the bound reads while one past it is refused); and **the triangles and the vertices the build places once every component is
  expanded**, counted through the component tree before any is placed, an object's vertices copied for a placing only
  where its triangles use them. Allocation is measured in the tests (a fan of 5,000-vertex objects, a thousand items, a
  16-million-character attribute: each refused or read in a megabyte or two). The XML is read with its DTD prohibited and
  no resolver; a name in the zip, or a reference in it (a relationship, the production extension's `p:path`), that could
  leave the package (`..`, a drive, a backslash, a scheme) refuses the file (`swarf.import-3mf-unsafe-path`); two
  entries of one name refuse it; **a part's name has one spelling** (the entry's own, as OPC compares names without
  case), however a reference writes it; every index is checked against its object's vertices before use; a number that
  isn't finite, a vertex a kilometre away, or a transform that flattens (its determinant against the product of its
  rows' lengths, so a uniform scale of 1e-5 is a scale) is refused, and what is wrong is said: a comma where a decimal
  point belongs, a vertex with no coordinates. **What comes in:** each item of the build is a **body**, named from its
  object's `name` by the one rule for names from a file (`ImportNames`, STEP's too; *changed by the second and third
  reviews*). **A body's name is a label**, never a node's name nor a step of a path or a selector: it is shown (the
  view's bodies, a mesh's summary, its warnings) and written as the body's name in an export, and nothing reaches into
  it. So it keeps what the file gives, dots, slashes and brackets too ("ring 2.5mm", "M2.5", "Component1:1", "Bracket
  & nut"); a trailing model file's extension (`.stl`, `.obj`, `.3mf`, `.step`, `.stp`, `.iges`, `.igs`, `.amf`, `.ply`,
  any case), as slicers name an object after its file ("3DBenchy.stl"), is dropped without a word where something is
  left; and only what no label shows, a control character or a line's end, becomes a space, and it is at most 80
  characters, each change said with its reason (`swarf.import-name-changed`), else
  the file's name and its place ("bracket 2"; a lone unnamed one the file's name), a name used twice numbered ("pair
  (2)"); its item's and its components' transforms applied (a mirroring one winds the triangles the other way, so the
  mesh still faces out); the production extension's objects in other model parts read, bounded as the root is. **The
  unit is the file's**, converted and said as STEP's is ("pair.3mf, in inches, converted to mm"); a file stating none is
  in millimetres, as the specification says, and nothing is assumed, so `swarf.mesh-unit-assumed` isn't said; the Unit
  chosen for an STL is said not used (`swarf.import-3mf-unit-ignored`). **Each body's health is its own** (`MeshBody`),
  said by its name where there are several ("pair.3mf's lid isn't closed"), the mesh's the bodies' summed (two sound
  bodies are no crossing and no hole); **Mesh to solid makes a solid of each body**, named as the file names it, on the
  same terms (all sound, 20,000 triangles in all), or refuses naming the body. Move and Rotate carry each body's
  triangles and name. **Said, never dropped:** colours and materials, textures, thumbnails, slicer settings, beam
  lattices (their beams; the triangles come in), slices, supports and surfaces, a mesh the build doesn't place, the items
  of a build in a part other than the main one (an empty one, as Bambu Studio writes in every part, is nothing), **data
  given to triangles that Swarf doesn't read**, by the attributes' own names (`paint_color`, `slic3rpe:mmu_segmentation`:
  painting and the like), and any other file, by kind and count, once (`swarf.import-3mf-left-out`); a signature said
  unchecked (`swarf.import-3mf-signature-unchecked`). **Refused, never half read:** encrypted content (a keystore, or the
  secure content extension required: `swarf.import-3mf-encrypted`) and an extension the file requires that Swarf doesn't
  know (`swarf.import-3mf-extension`). **Which points are one point** (*the third review*: the program built a solid of a
  soup of triangles, or of a corner given twice 1e-9 mm apart, where the app refused, as Kerf's STL reader had merged
  them as floats): **points at exactly the same place, in the precision the file gives them, are one** (an STL's floats
  as read, a 3MF's doubles; 0 and -0 alike), and nothing near is welded: a copy 1e-12 mm off is another point. One rule
  (`MeshCheck.Weld`), for an STL and a 3MF, in the app and the program alike, so a 3MF written as a soup is the mesh
  it describes, as the same triangles in an STL are. **The C# holds a mesh as Swarf does** (`SwarfMesh`): for a 3MF,
  each body's own triangles as the file gave them (its points' positions as doubles, written in as their bits, and its
  corners), which the program welds, places (Move and Rotate by the same sums, `MeshCheck.Moved` and `Turned`), judges
  and sews (`MeshCheck.Sewn`, a solid that isn't valid or doesn't enclose the body's volume refused) as the node does,
  in the same order; for an STL, Kerf's face of its triangles, read as the node reads it; and, to show it, Kerf's face
  of a 3MF's triangles as an STL. So its Mesh to solid makes each body from that body's own triangles, as the graph does,
  never finding bodies again from points that touch, and refuses where a body isn't closed, wound one way, facing out
  and one piece, or crosses itself, as the node does: **one check of soundness** (`MeshCheck`, of plain arrays, within
  the same 200,000-triangle crossing bound) is compiled into Swarf and written into the program from the same source,
  so the two can't disagree (*the second review*: the program had passed a body crossing itself). A 3MF soup, moved and
  turned then made a solid, is a kept file the export sweep builds. Bodies apart, face to
  face, sharing an edge or a corner, one inside the other, and an STL of two touching cubes (one mesh whose edges are
  shared by four triangles: refused by the graph and by the code alike) are held so. It never reads the 3MF's path.
  **No document text reaches the program but through `CodeText`** (*the second review* found a made-by label and a
  function's name in its comment written raw): a kept guard (`ExportTextSweepTests`) puts hostile text (every line end C# knows,
  `*/`, a quote, braces, a `#error`) on every string of every kept file in turn, and finds each program parses with
  that text only as a literal or in a comment: under `SWARF_EXPORT_ALL=1` every string; in the ordinary run a
  stratified sample, every kind of string (its path's shape: a node's name, a function's, each argument's text) at
  least once and one in ten beyond (*the third review*).
  Round trip (`ThreeMfImportTests`): every kept model Swarf writes as 3MF reads back as the same bodies, names, counts
  and volumes within the tolerance it was written to; hand-written fixtures hold what Swarf's own writer never makes.
  **A body's name in an export** comes by one rule (`ShapeExport.BodyName` with the file's names, `FileNames`): the app,
  `swarf export` and the assistants' tool (all through `Exports`) and Core's own export of a graph alike ("kept, lid").
- **A FreeCAD document** (*settled*, owner, 1 December 2026, before 1.0, "Switching, annoyances and reviewers"; not yet
  built): **Import…** opens a `.FCStd` directly, **as its final shapes**: each solid it holds comes in as an imported
  solid, a body named from the document's own label, with no history (no sketches, no features, no expressions). It is a
  file like any other here: kept in the document or beside it, read and refused by the rules above (a zip, so bounded
  before it is opened, as a 3MF is), and followed when it changes. What the document holds that isn't a solid is left
  out and said. **Its history is a spike's question** (`spike/freecad-history`, in parallel): whether Sketcher sketches,
  Pad, Pocket, Revolve, Fillet, Chamfer, Part's primitives and Booleans, and spreadsheet cells and expressions can become
  a Swarf graph; FreeCAD's references by number ("Edge7") turned into Swarf's selectors by matching geometry against the
  shape each feature stored; a feature that can't be translated brought in as a solid from its stored shape, with a
  warning naming it; and the rebuilt graph checked against FreeCAD's final shape, a mismatch loud. The owner decides from
  its write-up whether history comes before 1.0.
- **A reference image** (*added* 23 November 2026, *proposed*; the roadmap's "a reference image scaled by two points";
  *changed by its review* the same day): a node of its own kind (`import.image`, **Reference image**) whose result is a
  **picture** (`PictureValue`, `ValueKind.Picture`), never part of the model. Its **file** is kept and read by the rules
  above (in the document or beside it, read without asking only inside the document's folder by real path, a missing one
  its error, a changed one a warning until taken, never another computer's: `\\server`, `//server`, any `scheme://`, and
  `scheme:` only for a named network scheme (`https:`, `smb:`, `file:` and the like) or a device (`CON:`, `COM1:`),
  judged by its text; *the second review* found "photo: front.png" refused, so a drive letter, relative or not, and any
  other name with a colon are this computer's). Its **plane** is a Sketch's (a
  standard plane, moved, a plane node, or a flat face, its warnings its own); its **Centre X and Y** on the plane, its
  **Turn** about its middle and its **Opacity**. **What was asked is kept, not the number it gives** (`scale`): two
  points in the picture's own pixels, **as it is shown upright** (its EXIF orientation applied, all eight, read from a
  bounded scan of its header: a JPEG's EXIF segment, a PNG's eXIf chunk), from its top left as a paint program counts
  them, and the true distance between them; or a width typed. **There is no default distance:** two points with no
  distance are not a scale, so it is still not yet scaled, saying the distance is wanted; picking new points takes away
  a distance that was for others. **Not yet scaled** it is shown 100 mm wide (`BuiltIn.UnscaledWidth`) and warns
  (`swarf.image-unscaled`) until it is scaled or given a width by hand; points off the picture
  (`swarf.image-point-outside`) or under a pixel apart (`swarf.image-points-same`) are its error. **Bounded before it is
  decoded:** its size read from its header alone (`PictureHeader`: a PNG's IHDR, a JPEG's frame, every segment's length
  checked), at most 64 MB, 16,384 pixels a side and 64 million in all, refused past them (`swarf.import-too-large`);
  decoded by the head that shows it, with Avalonia's own decoder (Skia, the desktop's and the browser's alike: no package
  added), no larger than 4,096 a side (`AvaloniaPictures`), turned upright; an animated PNG is its first frame, said
  (`swarf.image-animated`); one that can't be decoded is said on the view's status line (`swarf.image-not-decoded`),
  never quietly missing, and a file named as a picture that isn't one is refused saying nothing of what it holds.
  **Never the model's: it hands nothing on** (`Value.HandsNothingOn`, `Operation.HandsNothingOn`,
  `HandingOn.HandsNothingOn`, *changed by the review*: a picture last in a group, a list, a loop or a branch had become
  their result and the C# disagreed). It is **the one rule a node off with nothing to hand on follows** (D2, "Suppress"),
  declared by the node's kind: passed over as a block's result (a group's, a list's items, a loop's and a branch's and a
  function's result), a group's shape and members, the graph's result (*D20's "the graph's result is its last top-level
  node" changed so*, `ShapeExport.SteppedOver`), every export and the C#; naming one as an input stays the plain
  refusal of a value of the wrong kind, and a group's picture member named by a later node is refused by the program
  with the graph's own code and words (`swarf.no-property`, *the second review*: the program had thrown its own). A kept guard puts a picture last in every block of every kept file (sampled; all
  of them under `SWARF_EXPORT_ALL=1`) and finds the result, the STL and the built code what they were. So it is never
  exported to STL, 3MF, STEP, SVG or DXF nor checked for printing; asked to export it alone, the export refuses as for
  any value that isn't a solid. Drawn by the view after the faces and before the lines (`PictureFrame`), so a sketch on
  its plane is drawn over it and the model in front hides it, and in sketch mode as well; never an item, so never picked,
  measured or a body; Fit all fits it with the model. In the exported C# it is a comment naming its file, no more.
  **Scale reference image by two points** is a command of the one shape (`Unavailable`: nothing selected, not a
  reference image, its picture not yet worked out or hidden, a sketch open), usable again to rescale: the next two
  clicks on its plane are the points (Esc stops, the picture as it was), one edit writes them with Scale By two points,
  and the inspector's **Distance** (an empty box while not given) then has the keyboard for the true distance to be
  typed. With no pointer, the points and the distance are boxes in the inspector. **Hide the reference image** is the
  view's alone, as a body's eye is (`ViewOptions.HiddenPictures`; Show all faces and shapes brings it back), and Suppress
  works on it as on any node.
  *Changed* (*settled*, owner, 1 December 2026, E1; not yet built): **a reference image can be made easier to draw over.** The
  picture's own transparency is honoured. New properties of the node, beside its Opacity: **Transparent colour** (off by
  default; chosen by picking a point of the picture in the view, or typed as a hex colour), with its **Tolerance**
  (0 to 100%, how far from the colour a pixel may be and still go) and a **soft edge**, so a pixel just past the tolerance
  fades rather than cutting off hard; **Invert colours** and **Invert lightness** (each colour's lightness in HSL, L,
  made 1 − L, so a dark drawing on white becomes light on dark and keeps its hues), two check boxes, not one;
  **Greyscale**, a check box; and **Contrast**, a slider. They are applied in **one fixed order, said in the guide and the
  inspector's help**: the file's own transparency, the transparent colour, greyscale, the inversions, contrast, then
  opacity. **They are properties of the node, saved in the file**, so the next file-format draft adds them (35, after
  draft 34, unless another lane takes it first), and they must land **before the format freeze (F13)**; a file without
  them means each off, and contrast unchanged. **Worked out once for each change**, on the decoded picture, off the UI
  thread, and kept (cached) until the picture or one of them changes, so a drag in the view never redoes it.
- **A document's text in the exported C# is never code** (*added* by the review, 23 November 2026, *proposed*; C9): a
  picture's file name holding U+2028 had ended its comment. There are two ways in (`CodeText`): `Comment` (every line
  ending C# knows, CR, LF, U+0085, U+2028 and U+2029, and every control character a space, and `*/` broken) and
  `Literal` (each escaped). Every place the export writes a document's text goes through one: node names in the
  suppressed notes, the warnings' words, a reference image's and a 3MF's file name, a path kept, a function input's
  default, a typed unit, a screw table's key, and a choice's options in a driven switch's refusal (an interpolated string
  a key could end, and a brace open). A kept test puts a hostile string in each and the program parses to the same shape.
- **No new keys.** The palette's **Import… (STEP, STL, 3MF, SVG, DXF, PNG, JPEG)**, **Reference image…**, **Scale
  reference image by two points**, **Hide the reference image** and **Make editable** (on the node's menu too), dropping
  a file on the window, and the inspector's **Read it**, **Take the new file**, **Keep it in the document**, **Make
  editable** and **Choose file…**.

**C29. What the print checks say, and which way up a part prints.** *Proposed* (22 November 2026, the roadmap's
"Print checks", for the owner): three questions decide whether a first print works (does it fit the bed; what will
droop or need supports; what is too thin), and a maker new to printing doesn't know to ask them. The simple case is one
command on a finished part that asks nothing and shows the answers on it; the figures are there to change for those who
want them. Advice from the geometry, said as such: Swarf isn't a slicer (vision: no slicing, no CAM).

- **Which way up is the part's, so the document's** (`settings.print`, draft 27, D18 of docs/format-4.md): the
  **face** that goes onto the bed, and whether exports turn the part so (`turn-exports`, on by default). *Changed*
  (22 November 2026, the review): a face, not a direction. A direction stayed where it was when an edit turned the part
  (a Rotate added at the end), so another face went down and nothing said so. The face is kept as every other
  reference to the model is (C14, D6): a selector of the printed part, its rule found at the pick from the part's own
  geometry (no step naming another node, no numbers) and what it selected then; the way down is that face's outward
  normal, worked out each time (`PrintFace.Of`), never stored. A pick on a middle node's face is the same face of the
  graph's result (Kerf's sameness of faces), or refused, saying a later step changes it. **In doubt** where the rule
  finds nothing, several faces, a face that isn't flat, one D6 calls changed, or one of another size by more than half
  as much again (or two thirds), or facing more than 1° another way (D6 takes "the top face" for the top face however it
  changed, which is right for a fillet's edges but not for the face a part stands on), or where the part lies
  otherwise from the face found. *Changed* (the third review, 23 November 2026): **the face is followed through the
  steps after its node, not found afresh.** The selector's `of` is the node it was picked on; its rule is run there,
  where only what is upstream can have changed, and the face found is carried forward node by node, along what each
  hands on, to the printed node (`PrintFace.Of`). Through a **rigid step** (an operation declares it, `Operation.Rigid`,
  with its **transform** for the node's inputs, a `RigidTransform` p ↦ M·p + T: Move a translation, Rotate a rotation
  about its axis, a Mirror making a new solid the reflection in its plane, a positive Scale a scaling about its point;
  the placement lane's Place would declare the same) the face's centre, outward normal and area are carried by that
  transform (a reflection of the whole solid reflects its outward normals with it) and the result's face found exactly
  there: the same normal, centre and area, to a millionth; anything else is in doubt, never a face nearby. *Changed*
  (the fourth review): the step was evaluated on the face alone, and a Mirror so gave back the face on its own place.
  A test applies every rigid operation's transform to a chiral solid's corners and compares them with the operation's
  own result's, as sets, to 1e-9 mm, so whatever declares itself rigid later is held to it. After a half turn or a
  mirror at the end the maker's face stays on the bed and nothing is said. Through **any other step** (a Fillet, a Hole, a Cut) it is the one face of the result on the same plane whose
  extent overlaps it, of much the same size (half as much again, or two thirds); none, or several, is in doubt. The
  face's node off or failed is in doubt. **Upstream changes** (the rule run afresh) are judged too by how the part lies
  from the face found: the file keeps `seen`, the part as seen from the face when chosen (in the face's frame: its
  centre, the model's X laid into it (Y where it faces along X), the axis square to that, and its normal: the mean of
  the part's corners along each, and the means of their products two by two and all three), compared now within a
  hundredth of the part's diagonal (at least 0.1 mm; the products in their own units). A half turn, a mirror or a
  square part's quarter turn inserted upstream is caught so, the reviewer's balanced parts with them. **The limit,
  truly:** a part whose corners seen from the face are unchanged by the turn (it is its own image, or as near as the
  tolerance) reads the same: harmless where the part truly is symmetric, as the same shape is down; a lopsided part
  balanced to within the tolerance could slip through. Its box is not compared: a part lengthened upstream changes its
  box, and is still the face. Where the face chosen doesn't touch the bed (a lower face, facing the same way, does), the
  words say so ("printed with the face chosen for the bed downwards, though it doesn't touch the bed: the part rests on
  what lies lower, N mm below it"), in the panel, the checks and the export's note, and the bed is drawn where the part
  rests. In doubt, the checks say so
  (`swarf.print-way-up-in-doubt`) and take the part as drawn; the panel says so and offers **Keep the face found now**
  (the selectors' remedy) beside choosing again; an export is never turned by guesswork: it goes out as drawn, saying
  so (`swarf.export-not-turned`). Measured: a Rotate of 90° about Z added after is in doubt (said); the plate the face
  is on made 50 mm long from 40 is still the face, quiet; the face's own node suppressed is in doubt. As drawn (no face:
  −Z down, resting on the lowest point) until the maker chooses, and a file then says nothing of it. **Put on the bed**,
  a pick's action on one flat face (declared in `PickActions.For`, so the picks' panel, toolbar and menu offer it), sets
  it; `print-check face=N` (a face of the result by number, as export's `--face`) for the command line and the tools,
  where a direction is no longer taken; **Print as drawn, Z up** in the palette puts it back. One edit each, undone as any.
- **One turn** (`PrintTurn.Turning`, in the scene beside the bed, `TurningExactly` for Kerf): the least turn that takes
  the way down to −Z. The overhang check and every STL, 3MF and STEP export use it, so none disagrees. **An export turns
  the part** (this changes C27's "what is shown is what is exported" only in which way up: the bodies, names and hidden
  ones are as C27 says): about the origin, then set down with its lowest point on Z = 0, said with the file (`swarf.export-turned-for-print`); the banner offers **Export again as drawn**, where the maker is. An
  STL or 3MF is the as-drawn mesh, its points turned and set down (in double precision from their single-precision
  places, so points that were one stay one): the same triangles, closedness and tolerance as the as-drawn file. A STEP's
  solid is turned and set down by Kerf's tight bounds. (Every welded mesh of a solid is its as-drawn mesh moved by its
  placement, C27, so a maker's own Rotate then Move of a joined part is closed too; Kerf request 47.) As
  drawn, its bytes are what they were. Turned exports are the same bytes from the app, the command line and the
  assistants, as C27 asks. Several bodies are turned and checked together, as placed: one orientation for the part, the
  bed under the lowest point of all of them. **One bed in the view:** while the part is turned, the view's own bed on Z
  = 0 isn't drawn; the bed it prints on is drawn by the print checks, a plane against the face chosen, under the part
  shown as modelled.
- **What is checked is what is exported** (`Exports.Items`): the selected part, else the model's result; a body hidden in
  the view left out, said. An imported mesh (C28) is said and not checked (`swarf.print-mesh`), with Mesh to solid as
  the way: Swarf checks what it measures from a true surface. One beside solids in a list is said not checked by name,
  the bed's fit included, and the solids are checked.
- **Overhangs.** A point faces down past the limit where its outward normal n has n·d > sin(limit); its angle from
  vertical is asin(n·d). A face is said only where it passes the limit by more than 0.5° (`PrintLimits.AngleTolerance`),
  so a chamfer, cone or countersink at exactly the limit isn't; a curved face is cut where its slope, linear between
  each triangle's corners' surface normals on a mesh of 0.01 mm, crosses the limit (a ball of r 10: the cap within
  0.5% of 2πr²(1 − cos 45°) = 184.03 mm²). Faces that touch are one region. Left out: faces resting on the bed (flat,
  facing down, within 0.05 mm of the lowest point); **a face facing down wholly lower than half the first layer's height
  above the bed** (the printer's figure, 0.2 mm unless given, so 0.1 mm): a slicer cuts each layer at its middle, so such
  a face is printed in the first layer and is no ceiling or overhang; counted and said with what was left out ("lower
  than half the first layer (0.1 mm of 0.2 mm) above the bed … a slicer cuts each layer at its middle"). A face between
  half the first layer and the whole is printed by the second layer over air, and is judged as any face (*proposed*,
  rounds 5 and 6 of the threads review, 23 November 2026: a through thread's mouth, P/16 above the bed, was said as "A flat
  ceiling 10.2 mm across … likely to sag"; then the whole layer hid a ceiling on a 0.15 mm foot. A mouth P/16 deep at
  half a layer or more, a pitch of 1.6 mm or more, is said); and small round holes up to Ø6 mm at any tilt (`PrintLimits.SmallHole`):
  a hole is a whole bore, a hollow cylinder all the way round (its mesh's points, seen along its axis, leave no gap
  over 45°, all along it: at stations a millimetre apart, a diameter in from each end, the triangles crossing each go
  round it; a bore shorter than two diameters has no stations and is left out on the first test alone), through or blind,
  whose overhang
  is only its own roof, which prints as a slight droop; a cove or a groove (part of a round) is judged by its slope as
  any face is. A thread's flanks are said in a hole of any size and tilt (a thread isn't a
  plain bore; C22 has what is said of one). A flat ceiling held at
  both sides (the faces across its outline go down from it on both sides of one of its widths) no wider than the bridge
  limit is a **bridge**, a quiet note; wider, a long bridge, said; held on one side, a ledge, an overhang. *Added* (nut
  traps, 23 November 2026, *proposed*), measured on a nut trap's pocket printed upside down, where the rules alone
  misled: **a ceiling is held at both sides too where, in some direction (every 5°), every line a slicer could lay
  across it (24, evenly) ends on a held edge at both ends**, its span the longest such line where that is shortest (a
  stepped bridging layer's piece, held on the hexagon's two sides that meet, read as an overhang needing supports; it is
  a 5.1 mm bridge). **A ceiling with a hole through it** (a loop of its outline with no held edge, not its outside: a
  hole going on up through it) is said as such, `swarf.print-bridge-hole`, never quietly. *Changed* (the nut traps'
  first review, 23 November 2026): the hole is judged by **the pieces left either side of it on the line through its
  middle, along the way the bridge's lines run** (the span's direction), each held at one end only; said where the
  longest is at least a wall's width (two nozzle lines), as narrower, the rim is the hole's own perimeter lines (a
  stepped layer's top). The first build took the hole's widest width, so the bracket's 40 × 6 slot read as "a hole 40 mm
  across", and an oblong along a narrow ceiling, cutting every line, passed. Now: "A flat ceiling 5.7 mm across, held at
  both sides, with a hole through it: short enough to bridge (up to 10 mm), but the hole cuts the lines laid across it
  into pieces up to 1.1 mm long, held at one end only, which may droop into it; …". *Changed* (the second review, 23
  November 2026): one line through the hole's middle found its shortest pieces, not its longest (round holes Ø6.6 and
  Ø7 in an 8 mm ceiling, a square hole with an arm, passed). **The hole is judged on lines a tenth of a nozzle line apart
  across its whole width**, along the bridge's lines; on each, a hole cuts it only where its chord is at least a nozzle
  line (narrower, the line is bridged over it); **a piece counts where it is held at one end and cut by the hole at the
  other, and at least a nozzle line of it lies more than a wall's width (two nozzle lines) from every held edge** (nearer,
  the lines laid along that edge hold it: a stepped layer's square round the hole). The longest such piece is said, where
  it is at least a wall's width. A round hole across a ceiling W wide cuts the lines near its sides into pieces of nearly
  (W − a nozzle line) / 2, whatever its size: an M3 trap's ceiling 2.5 mm (it said 1.1). **What to do is true of the thing it
  is about, and something the maker can do:** a nut trap without bridging is told its own setting ("it is the pocket of
  trap: choose Stepped layers for the Bridging of trap, … or print it the other way up"), **only where Bridging would lay
  its layers over that end**; from the side, printed with the hole's face down, it would lay them at the other, so "print
  it the other way up and choose Stepped layers for the Bridging of trap" (the second review: the first advice led to "the
  bridging layers are at the other end"; a test now follows each piece of advice for every entry each way up and finds
  the ceiling gone); one whose bridging is at the
  pocket's other end, so ("the bridging layers are at the other end of the pocket: print it the other way up"); any other
  ceiling, "print it the other way up, or support it", never a setting the feature lacks. A long bridge among a nut
  trap's stepped layers says they are its, and that for a nut that large they can't keep every bridge to the limit (M8
  and over at 10 mm: the guide gives each size's); so does the corners' ceiling of their square round the hole, from M8. A trap is known from the places its Hole recorded
  (`PartValue.NutTraps`), and only where the pocket is still there as made on the part checked (its middle and its
  corners' way out of the part); a trap moved by a later step isn't found, and is said of as any ceiling. Every kept file
  says as before as drawn; turned onto a face, four say a ceiling with a hole where they said a bridge or a long bridge,
  each true (the second review's figures): the bracket on its face 1 (pieces up to 14.3 mm),
  `forms/pattern-round-a-bores-axis` on face 2 (6.2 mm), `holes/counterbored-custom` and `holes/counterbored-m5` on face 2
  (a counterbore printed upside down, 3.4 and 3.9 mm); `sketched-link` on face 4 is the long bridge it was, its hole's
  pieces lying along held edges. *Found with the second review:* the print checks' `Check` is compiled optimised from
  its first call, as .NET 10's code for it swapped in part way through its loop (on-stack replacement, arm64) lost the X
  of the faces' centres after it had run a while, so a pattern's copies were all taken for the trap in its own place.
- **Thin walls, by rays** (`PrintGeometry`): the thickness at a point is how far a ray goes inwards along the surface's
  normal before it leaves the solid; not the largest inscribed ball (truer and far dearer; Kerf request 46 asks Kerf for
  both, and for the part of a face past a slope, exactly). True across parallel sides;
  where the sides lean together it reads along the normal, a little more than the ball (a 10° wedge 0.8%, 30° 8%, 60°
  50%); near an outside edge sharper than 90° it reads the tip's true thinness. A ray leaving along a face (within 15°)
  reads at most the wall, enough where that is at the limit or over; under it, it isn't read, and is counted and said.
  *Changed* (the second review): **a sharp edge is where two faces meet at an edge**, and a reading under the limit is
  the edge's, not a wall's, only where the ray leaves by a face sharing an edge with its own (or by its own face, round
  a tip) and the point lies within the limit of that edge or tip; anything else thinner than the limit is a wall,
  whatever the angle between its sides (a rib with a 0.4 mm flat top, its sides 35° or 45° apart, is one thin wall).
  Sharp edges themselves are found by the part's shape: a convex edge between two faces meeting at under 60° in the
  material, or a point where one face closes on itself at under 87° (a cone's tip, even one whose rays all graze), or
  several at under 60° (so a pyramid's 80° apex is neither wall nor sharp edge, said with what the checks don't cover); one finding each (a face pair's edges together), said once and quietly ("prints blunt",
  `swarf.print-sharp-edges`), never as a wall of 0 mm, and not at all within the wall limit of the bed. A ray that
  leaves by a face sharing an edge with its own, or only a corner (as where a chamfer cuts a thread's tooth off at its
  end, 23 November 2026), within the wall limit of it, reads the edge's material, not a wall's. **One thin place is one finding:** each point joined to where its ray left,
  and to points within one and a half spacings, so a wall's two sides, and a web between two holes, are one region;
  its area is one side's (half the surface measured thin); points join within two spacings. Points: along each
  triangle's longest side columns no more than half the limit apart, and in each column points no more than that apart,
  spread evenly so the first and last are a quarter of the limit from the sides, so even
  a cylinder's or cone's sliver triangles are measured along their length; a thin place bounded by faces of its own is
  measured on every triangle, and a slope is found to within half the limit. Said under the limit by more than 0.02 mm
  (the mesh's two sides' tolerance): plates of 0.5 and 0.77 mm are walls, 0.79 and 0.8 aren't. *Added* (nut traps, 23
  November 2026, *proposed*): **a flat skin** (a thin place measured up and down everywhere, within 15° of the way up) is
  no wall: it prints as layers, not nozzle lines across, so it is said as a skin (`swarf.print-flat-skin`), quietly
  where it is at least one layer thick and with "a slicer may leave it out" where it is thinner. A sacrificial layer of
  0.2 mm read as "a wall 0.2 mm thick … may not print with a 0.4 mm nozzle". *Changed* (the first review): judged by
  **the printer's layer height**, a new figure beside the first layer's (`print.layer`, 0.2 mm, the panel's Layer
  height), not the first layer's (at a 0.3 mm first layer a 0.2 mm skin was too thin), and a nut trap's sacrificial
  layer by the trap's own Layer height, saying where the printer's differs, and warned where it is thinner than the
  printer's layer height, as a slicer may leave it out (the second review); a skin within the mesh's tolerance under a
  layer is "one layer as near as the checks measure", never "at least one layer" of a figure it is under.
  **Bounded**: at most 4,000,000 points (past it the spacing grows, said) and a mesh of 4,000,000 triangles (past it,
  refused, said); cancelled between Kerf's mesh and each triangle's rays. Measured on the owner's Mac (a report, not a
  check): the bracket 270 ms (74,000 points), a plate of 100 holes 540 ms (147,000), an open box of 2 mm walls 22 ms.
- **The printer's figures are the maker's, a preference** (`State.Printer`, the one place that holds them, for the app,
  the command line and the tools on a file alike, from the desktop's preferences): the bed and build height (as before),
  the nozzle (0.4 mm), the thinnest wall (two nozzle lines, 0.8 mm, unless given), the overhang limit (45° from
  vertical), the longest bridge (10 mm), the first layer's height (0.2 mm, from 0.05 to 1 mm; added in round 5 of the
  threads review, `print.first-layer`, the print panel's First layer) and the layer height (0.2 mm, from 0.05 to 1 mm;
  added with the nut traps' first review, `print.layer`, the panel's Layer height). A printer's fit profile (after 1.0) is a named list of these.
- **Said as advice, never as a fault.** Not in the problems list, never red: overhangs in the warning's colour, thin walls
  in another, bridges quietly, the bed a plane under the part; words that say what they are and aren't ("steeper than
  45°, so likely to need supports", "may not print with a 0.4 mm nozzle", never "will fail"); what the checks never cover
  said in the panel and the tools (`PrintChecks.NotCovered`). Codes `swarf.print-…`.
- **When it runs.** On demand (**Print checks: will it print?**, in the palette and the view's own menu), off the UI
  thread, with progress and Cancel, the store never held; an edit, or a body hidden or shown, marks the result out of
  date and takes it off the model (C17's rule for a result of another state); a cancelled run says "not finished", never
  "nothing found". Heard once, as a count ("Print checks: 1 overhang"), C26. The command line's `print-check`, the
  assistants' `print_check` and the panel say the same findings with the same figures (`PrintChecks.Text`, the
  findings' own words). **An export never waits on the checks:** an STL or 3MF (or Open in slicer) of a part the panel
  has a result for, of this very state, says its findings once (`swarf.export-print-findings`, a warning, never a
  refusal); otherwise it says, quietly (a remark, not a warning), that the checks haven't been run on it and how to run
  them (`Exports.NotChecked`). STEP, SVG, DXF and C# say nothing of printing, and How large an export would be runs
  nothing.
- **No new keys.** The palette's **Print checks: will it print?**, **Print as drawn, Z up** and **Export as drawn, not
  turned for printing** (or **Turn exports for printing**), and a flat face's **Put on the bed**.


*Fixed* (23 November 2026, with Group these; the review's B2): **the face on the bed is followed through a group** to
its shape, as everywhere a shape goes: a face picked on a step before the graph's last, with the last in a group (one
drawn by hand too), was in doubt (`swarf.export-not-turned`, `swarf.print-way-up-in-doubt`), and every export written
the other way up. The face's node is the node its Of reaches, a group by its shape's node, and a group on the way hands
its shape on unchanged. Kept files with a face on the bed (`print/`) are in the sweeps.

*Changed* (*proposed*, 1 December 2026, warnings PR B; C10): **the print checks, and the way up alone, say what Kerf
warned in them.** The checks are taken outside any node: what Kerf raised in them that no mesh carries is said apart
(`PrintReport.KerfWarned`), as "Kerf warned in the checks", each once, counted, with Kerf's code, never among what they
couldn't cover, and the summary adds "Kerf warned in the checks (n)"; the way up (`PrintWayUp.Warnings`) says
what Kerf raised in finding it where it is worked out alone, and nothing where the checks or an export take it.

**C30. What Check fit says.** *Settled* (owner, 1 December 2026: the whole, every *Changed* below, a gap of exactly the least gap as the ruling on item 27(a) below reads, and every bound said on its safe side; it was *proposed* on 23 November 2026, item 6 of the list before 1.0 in the gap analysis after phase 3,
for the owner): Place against made designs of several parts (a box and its lid, a bracket and its mount) the ordinary
case, and nothing said whether two of them overlap, touch or nearly touch. OrcaSlicer's Design tab turns a clash into a
number; the benchmarks of 2026 say agents improve most when they can measure. The simple case is one command that asks
nothing: a lid on a box is "1 pair touches; nothing overlaps". The figures are there for those who want them.

- **What it checks is what an export writes** (`Exports.Items`): the selected part, else the model's result; its
  **bodies**, a list's or a group's items and each part's solids, named as the view's list of bodies names them; a body
  hidden in the view left out, said. Every pair (N bodies make N(N−1)/2), or, with faces picked on some bodies (or
  `bodies=` named), the pairs among them; picked on one, it against every other. One body is said as nothing to check
  between. A sketch has no volume, and is said as left out.
- **Exact, from Kerf's solids** (`FitChecks`, State): first each pair's boxes, grown by the least gap: farther apart, the
  pair is **clear**, counted, with no Kerf call. Otherwise Kerf's exact distance between the solids (`MeasureOperations.
  Distance`, in parallel); more than a millionth of a millimetre, they don't meet (Kerf says nought where one is inside
  the other), and the **gap** is said with its two nearest points. Nought, Kerf's exact intersection (`BooleanOperations.
  Common`): a volume over a millionth of a cubic millimetre (or a billionth of the smaller) is an **overlap**, said with
  its volume and box (and "wholly inside" where it is all of one); none, they **touch**, and the flat faces lying on one
  another (facing each other, in one plane) are intersected for the **area in contact**. Never a mesh's figure for a
  solid. Measured: two 10 mm cubes 5 mm into each other share 500 mm³ exactly; a lid placed on a box touches over
  480 mm²; ten cubes 5 mm apart are 45 pairs, clear, with no Kerf call.
- **A thread's or a trap's own fit is said as such** (`swarf.fit-thread`, `swarf.fit-trap`, notes): an inside thread of
  one and an outside thread of the other, of one pitch and hand on one axis line (one helix, C22's `Threads.Phase`), with
  the nearest points in the thread; or a body whose middle is in a nut trap's pocket (the Hole's own result, as the
  print checks find a trap). They are judged by the allowance they were made with, not the least gap, which is for parts
  printed side by side: a bolt in a tapped hole would otherwise always be warned. Measured: an M5 bolt through an M5
  hole, each 0.2 mm in allowance, is 0.0999 mm off on its flanks (0.2 × sin 30° = 0.1), "the fit their allowances leave
  (0.4 mm on the diameter between them)", with no intersection asked for; an M3 nut 0.1 mm off every face of its trap's
  pocket, 0.1 mm.
- **Wrong is loud.** Kerf failing to measure or to intersect a pair is said for that pair, `swarf.fit-unchecked`, never
  taken as clear; a run cancelled says "not finished"; and the summary never says "nothing overlaps" where a pair wasn't
  checked ("no overlap among the rest"). *Changed* (*settled*, owner, 1 December 2026; *proposed* 24 November 2026, Kerf 0.10.0-offline.3): where Kerf
  couldn't decide whether a point lies inside (`measurement.classification-unknown`, its decision 9502), the pair is
  said as not checked with that reason ("it couldn't tell whether some points lie inside them: they are too near a
  curved face"); and two faces in one plane whose intersection Kerf refused leave a touching pair's contact unknown
  ("whether face to face isn't known"), never said as along an edge.
- **Bounded:** at most 100 exact intersections and 500 distances a run (`FitChecks.MostBooleans`, `MostDistances`);
  past either, the pairs left are said by name as not checked (`swarf.fit-limit`), with the way round it (pick the
  parts that matter). Off the UI thread, with progress and Cancel, the store never held; Kerf's distance and intersection
  take the run's cancellation. Measured on the owner's Mac (a report, not a check): the bolt in its hole about 8 s (the
  distance between two threads' ruled faces, 105 solutions; 17 s on one thread), a lid on a box 9 ms; of the kept
  files, the most bodies, a pattern along a helix's 17 (136 pairs, every one clear by its boxes, no Kerf call), 9 ms,
  and a sketch's circle pattern extruded, 7 bodies with 6 pairs touching (6 distances, 6 intersections), 84 ms.
  **Kerf request 43:** Kerf 0.9.0 took a point a hundredth into a cut thread's groove for inside, so it could refuse a
  true intersection of a tapped part and its bolt; answered, unreleased, in 0.10.0-offline.3. A bolt in step with its hole
  never asks for one (the distance says they don't meet); where a threaded pair meets and Kerf refuses the intersection,
  the pair is not checked (`swarf.fit-thread-unchecked`, naming the thread, and the reason where it is an undecided
  point), never clear and never an overlap.
- **Meshes on their triangles, said** (`OnMeshes`): a pair where a body is an imported mesh is measured between
  triangles (a solid meshed for it at the print checks' 0.01 mm), exactly for the triangles, through a grid of the
  triangles within the least gap, bounded at 20,000,000 triangle pairs (past it, not checked, said); crossing triangles
  are an overlap with no volume (a mesh is no solid), one wholly inside a closed other by rays from a point of it. Each
  such pair says it was measured on meshes.
- **The least gap is the maker's, a preference** (`Printer.Gap`, `fit.gap`, 0 to 5 mm, 0.2 to start: the figure a
  thread's allowance starts at, since a printer needing that on a diameter fuses parts printed closer than about that),
  read the same by the app, the command line and the tools on a file; `gap=` on the command line and the tools is for one
  check. A pair closer than it is warned with the figure (`swarf.fit-too-close`); one at it or over, said quietly
  (`swarf.fit-gap`); touching is said as touching (`swarf.fit-touching`), a warning, with what it means for a print:
  "printed together, they would fuse there".
- **Where:** a panel under the view beside the print checks (`FitPanel`), each pair a button that frames it, drawn over
  the model as the measurements are (an overlap's edges, the faces in contact, a gap's line between its nearest points,
  each labelled); an edit marks it out of date and takes it off the model. Heard once, as the summary ("Check fit: 1 pair
  touches; nothing overlaps.", C26). The palette's **Check fit: do the parts overlap or touch?** (found by
  "interference", "clearance", "collision", "clash") and the view's own menu beside the print checks; the command
  line's `swarf fit-check FILE [bodies=…] [gap=…]` and the assistants' `fit_check`, which say the same words
  (`FitChecks.Text`) and read only. **No key:** Shift with a letter is an operation's (C15's keys), and the free Ctrl+Shift
  letters are the browsers' (Ctrl+Shift+I, C, J, K open their tools), so it would collide in the web app; the print
  checks have none either. **It never runs on export.**
- **Not covered, said:** whether parts can be put together (a path in for each), how they move, and what a printer does
  to sizes, which the least gap allows for.

*Changed* (the first review, 24 November 2026; *settled*, owner, 1 December 2026): each of these said right where it was wrong, and is now said
truly, with a test from the reviewer's case.

- **The boxes are kept in double precision.** As floats, two cubes 0.196 mm apart 100 m from the origin were "clear by
  their boxes". The boxes never clear a pair that measuring wouldn't.
- **A thread's fit is a thread of the same size** (by its row's name, never a size typed in, and by its form: the hole
  no smaller on both diameters, by the same), so an M6 in an M8 × 1 hole is measured as any pair, though they are one
  pitch on one helix. **Only the thread is exempt:** the faces wholly within the thread (no farther from the axis than
  the larger major radius, along the span and a pitch) are left out, and the rest of the two is measured by Kerf's
  distance and warned against the least gap as any pair (`swarf.fit-rest-unchecked` where Kerf can't measure it). A
  bolt's head 0.15 mm above its plate is warned, "outside their threads (though their M5 threads go together …)".
  What isn't measured is said: the distance from the thread's own faces to the other part's other faces, which can hide
  a place nearer than the least gap only within the larger of a pitch and the least gap of the thread (any place
  farther is at least that far from every thread face). The flanks' figure is the threads' own: the pair's nearest where
  both its points are on the thread's faces, else Kerf's distance between those faces alone (*changed*, the second
  review: a Ø4.2 shank 0.067 mm off the hole's crests was said with "0.067 mm apart on their flanks"; it is warned, and
  the flanks said 0.1 mm apart).
- **A nut in its trap is the trap's nut** (its thickness within 2%, its corners within 85% to 102% of the nut's, a
  chamfered nut's included, on the trap's axis, from the nut's figures the trap now records, `NutPlace.Flats` and
  `Thickness`) **with both nearest points in the pocket**. A clamp round a plate whose box's middle was in the pocket
  read as "a nut in its trap"; it is now warned at 0.05 mm.
- **An open mesh has no inside:** whether another body is in it is said as not checked (`swarf.fit-mesh-open`), never
  as apart, and the summary then never says "nothing overlaps".
- **A gap of exactly the least gap is quiet** (*changed*, 26 November 2026: borderline, as Kerf proves a distance only to
  a thousandth of it; and back, 27 November 2026, as Kerf proves it to 1e-7; below)**:** warned as too close only under
  it by more than a millionth of a millimetre (`FitChecks.AtTheGap`, `Checks.AtTheLine`; a billionth until 27 November;
  Kerf reads a gap made 0.2 mm as 0.19999999999999993). One truly under it is said with the
  places that show it ("0.1999 mm"). **No non-zero figure reads nought:** under a hundredth, three significant figures
  (1.6e-5 mm³ is "0.000016 mm³"; the number format of four places made it "0").
- **Hidden bodies are known within their item**, as the view's list knows them: hiding one of two copies in one place
  left both out.
- **Each line of what isn't checked has its own code:** hidden bodies and sketches `swarf.fit-left-out`, the bound
  `swarf.fit-limit` (one line, the count and the first eight pairs, where two hundred cubes in a row once gave 149
  warnings). *Changed* (24 November 2026): a list's mesh among its solids is shown and exported with them (C28), so
  Check fit measures it against them on its triangles; `swarf.fit-mesh-left-out`, which said it couldn't, is gone.
- **Cancel** inside Kerf's distance between two threads takes about 5 s to be honoured (Kerf's own interval); said, not
  changed.

*Changed* (*settled*, owner, 1 December 2026; *proposed* 26 November 2026, `kerf/offline-7`, Kerf 0.10.0-offline.7): **a pair is judged by what Kerf
proves of its distance** (C10's `Checks.Proof`): closer than the least gap where Kerf's figure is (two real points are
that close), clear only where even the least Kerf proves is not. Between, the pair is too near the line to call, and
warned: **borderline** (`swarf.fit-borderline`, `FitKind.Borderline`) where Kerf proved the figure to within its
allowance (a thousandth of it), saying the allowance and the least it may be; **not checked** (`swarf.fit-unproven`)
where Kerf couldn't prove it at all, saying what it found and the least, or that they may even touch. The same holds of
touching: a figure over 1e-6 mm whose least isn't is never said as apart. So **a gap of exactly the least gap is
borderline now, not quiet** (0.2 apart, proved to within 0.0002); one under it is still too close, and a pair clear of
the allowance is cleared by its boxes. A pair Kerf found too close without proving the least is too close, "at most …
and may be as little as … (Kerf couldn't prove there is no nearer place)". A thread's flanks or a nut's pocket Kerf
can't prove apart at all may touch, and are warned (`swarf.fit-unproven`), never a muted note. Where Kerf proved them
apart but not their least, the note gives the figure as "at most"; the fit is the allowances' "by construction" only for
threads in step (one helix: the bolt's crest where the hole's form puts it), and otherwise, and for a nut, the note says
the least Kerf proves. A thread out of step is said to be nearer than its allowances' fit, and is a warning
(`swarf.fit-thread-out-of-step`, `FitKind.OutOfStep`, "1 thread out of step with its hole"), never a note: a bolt drawn
out of step is usually a placement slip, and flanks 0.03 to 0.06 mm apart may fuse when printed together (the directing
session's call, 27 November 2026; the owner may reverse it). A thread's rest outside the
thread is judged as any pair, so a shank Kerf can't prove clear of the hole's crests is not checked, never clear. An
STL's bodies that Kerf can't prove meet or don't are said as not checked (`swarf.export-stl-meeting-unchecked`), up to
three pairs by name with what Kerf found and the least it proved. A mesh's gap, measured on its triangles by Swarf's own
geometry, is exact for them, as before. The summary counts borderline pairs: "1 pair is too near the line to call".

*Changed* (*settled*, owner, 1 December 2026; *proposed* 27 November 2026, `kerf/offline-8`, Kerf 0.10.0-offline.8's honest allowance, C10): **a gap of
exactly the least gap is quiet again, decided by Kerf's proof.** A pair is too close where Kerf's figure is under the least
gap by more than a millionth (`FitChecks.AtTheGap` is now `Checks.AtTheLine`, 1e-6 mm, where it was 1e-9), clear where the
least Kerf proves is no more than that under it, and borderline only between. With closed forms proved to 1e-7, two
cubes made 0.2 apart are "0.2 mm apart at the nearest", quiet, and 0.1999 apart too close; a peg 0.1 off all round is
quiet at a least gap of 0.1 and too close at 0.1000011. Borderline is left to what Kerf proves only by a search: a cone's
rim 0.2 from a cube (proved to 0.0002; from offline.12 to 0.000199, below) is borderline at a least gap of 0.2, and under it the boxes clear it; a band 1e-7
wide just past the millionth (a peg at a least gap of 0.10000095) is borderline too, as Kerf's proof is no finer.
**Shapes overlapping by under 0.001** read nought apart from offline.8 (they read as a gap of their depth before, wrongly)
and go to Kerf's intersection: two cubes 0.0005 into each other share 0.05 mm³, an overlap; 0.0001 by 0.0001 along an edge
share 1e-7 mm³, under the overlap's least, and touch "sharing only 0.0000001 mm³, too little to count as an overlap",
never "with nothing shared", which is said only where Kerf's intersection shares nothing. A pair Kerf couldn't prove apart
at all "may even touch or overlap". A check mesh Kerf proves past its tolerance (`proven`) is said to be off, "a point of
the mesh is at least …", where offline.7 could say only "may be". Threads are unchanged (C10: Kerf proves no least of their
helical flanks); *changed* in round 2: a pair of coarse threads in step whose flanks Kerf can't prove apart at all (M8,
M10, M12) is still warned (`swarf.fit-unproven`), but says plainly that the flanks are the allowances' fit by
construction and that what is unproved is Kerf's limit for helical faces of threads of this size, not a fault in the
model. A borderline pair's least is said with as many places as tell it from the line ("as little as 0.1999999 mm"),
cut down, never rounded up to the gap.
*Changed* (*settled*, owner, 1 December 2026; *proposed* 27 November 2026, `kerf/offline-9`, Kerf 0.10.0-offline.9's proved thread distances, C10):
**a thread's fit is settled by Kerf's proof.** A bolt in step in its tapped hole, M3 to M12, is the threads' fit, a quiet
note, with Kerf's figure and no word of a limit: "their M8 threads go together, 0.0999 mm apart on their flanks at the
nearest: the fit their allowances leave (0.4 mm on the diameter between them)". The figure is said to four places
(`Checks.Fine`), never rounded to the 0.1 the allowances give by hand. "By construction" is gone: in step, Kerf proves
the fit; where it doesn't, the threads aren't one screw to Kerf, which is no construction to stand on. A pair Kerf
couldn't prove (searched only) says "at most", the least Kerf proves, and why: its axes are so far apart or out of line,
or its pitches differ by so much (`ThreadPair.Aside`, `Aslant`, `PitchApart`), or, where Swarf sees no such difference,
that Kerf didn't find the faces to be one screw's. Flanks Kerf can't prove apart at all are still warned
(`swarf.fit-unproven`) with that cause, never as "Kerf's limit for threads of this size". A thread's rest outside the
thread is proved as any pair, so a reduced shank by the hole's crests is too close, not "not checked".
*Changed* (round 4 of its review, 27 November 2026): **at a least gap of nought, a pair is clear only where the least
Kerf proves is over nought**: the line is then under nought, and a least of nought (an unproved distance whose lower is
nought, as where Kerf can't place a point by a solid's boundary, or one measured through an approximation) passed it, so a
pair that may even touch was a quiet "proved they are at least 0 mm apart" and the summary said nothing touches. Such a
pair is now not checked, "whether they touch isn't known". This predates offline.8 for any unproved distance with a lower
of nought.
*Changed* (*settled*, owner, 1 December 2026; *proposed* 28 November 2026, `kerf/offline-10`, recording on purpose what offline.9 built, kept by the
owner's decision 3): **a thread pair in step that Kerf only searches is a quiet note** (`FitKind.Fit`,
`swarf.fit-thread`) **only where the least Kerf proves meets the least gap that applies to the fit**, said with the words
that tell it was only searched; **otherwise it is warned**, `swarf.fit-unproven` (`FitKind.Unchecked`), so "they go
together" never rests on an argument alone. The least gap that applies is the maker's where the flanks' figure is at or
over it (the maker then wants them that far apart, and only Kerf's proof may say they are), and touching where the
figure is under it, as a thread's fit is by its allowances (a pair Kerf can't prove apart at all is warned already,
above). A bolt 5e-5 mm aside of its hole's axis, or turned 0.0005° out of line, checked with the least gap of 0.2 mm
(`FitCheckTests`, `A_bolt_a_little_off_its_holes_axis_is_said_with_the_cause_where_Kerf_only_searches_it`), is "their M5
threads go together, at most 0.0999 mm apart on their flanks at the nearest (Kerf proves at least 0.0492 mm, but couldn't
prove there is no nearer place: Kerf proves a thread's distance only where both turn about one axis with one pitch, and
their axes are 0.00005 mm apart, so it could only search them): the fit their allowances leave"; with a least gap of 0.06
mm, under the figure and over the 0.049 Kerf proves, it is warned (`A_searched_bolt_whose_proved_least_is_under_the_least_gap_its_flanks_meet_is_warned_never_said_to_go_together`).
**A bound is said rounded its own way** (`FitChecks.AtMost` up, `AtLeast` down, at `Checks.Fine`'s places, as `Under`
already cuts down): "at most" is never under Kerf's figure, "at least" and "as little as" never over what it proved, so a
measured 0.0998427 is "at most 0.0999", where it read "at most 0.0998", which was false; this holds for every pair, a nut
trap's and a thread's rest outside the thread too.
**The off-axis figure is proved through the aligned pair** (*changed*, 30 November 2026, below; before, the note rested
on Swarf's tolerances for going together, and Kerf's search proved about half the figure, 0.0492 to 0.0495 mm at M5, and
nothing at M8 aside or M12 turned). Kerf proves a thread's distance only where both turn about one axis with one pitch.
So Check fit (`FitChecks.Through`) moves the bolt by a rigid motion T that carries its thread's axis onto the hole's (its
place at the middle of the hole's thread onto the hole's axis, its way along it kept), Kerf proves the moved pair's least
L' (in closed form, as it is one screw: M5 0.0998676, to 2e-7), and the pair as it is is proved at least L' − D apart,
where D is the most T moves any point of the bolt that matters:
- **The bound.** For a point b of the bolt and h of the hole, |h − b| ≥ |h − T b| − |T b − b| ≥ L' − |T b − b|, by the
  triangle inequality alone; so T needn't even be exactly rigid, and D is measured on the transform Kerf applies
  (`Transform3D`), not on Swarf's figures for it.
- **Over what.** The shapes are exactly those the flanks' figure is of: the two bodies where it is the pair's own figure
  (both its nearest points on the thread), the faces lying within the thread where it was measured between them alone.
  So the least proved is of what the figure is of, and the two can be compared.
  Only points of the bolt within L' of the hole's box can come nearer: one outside the hole's box grown by L' is more than
  L' from every point of the hole already. So D is taken over the bolt's box cut by the hole's box grown by L' (Kerf's
  loose boxes, which hold their shapes, as the boxes that clear a pair are taken): the hole's engaged length and a little
  more, and the bolt's thread out to its crests.
- **The pivot.** |T b − b| is the length of an affine function of b, so convex, and its most over a box is at one of its
  corners: D is the most over the eight (`FitChecks.Travel`), rounded up a part in 10⁹ and by 1e-12 mm. Nothing is
  assumed of where a tilt's pivot is: a bolt turned about a point far off moves most where it is farthest from it, and
  the corners show that. D is at most the axes' offset, up to 1e-4 mm, plus the tilt, up to 4.5e-5 rad, times the reach
  from the pivot.
- **The plain bound, not the flank's.** The hand's projections onto a flank (0.5, sin 30°, of a move across the axis; 0.87,
  cos 30°, of one along it) hold for the ideal flank, not the crests, roots and the thread's ends, and aren't used: D is
  the whole move. So the proved least is under the truth by up to about half of D: the M5 bolt 5e-5 aside is proved
  0.0998175, and the truth, measured finely, is 0.0998427 (the aligned least less half the aside, to 2e-7).
- **Wrong is loud.** Nothing is proved through the aligned pair where Kerf didn't prove the moved pair (searched it, or
  gave any warning with it), a box is empty or unbounded, or L' − D isn't over nought; nothing is gained where it isn't
  over Kerf's own least of the pair. The pair is then said as Kerf searched it, with why ("and Kerf couldn't prove the
  pair moved onto one axis either"). Where the least proved would be over Kerf's figure, two real points' distance, a
  proof has been shown wrong, Kerf's or Swarf's: neither is used, and the pair is warned (`swarf.fit-unproven`, "a proof
  is wrong (Kerf's or Swarf's) and isn't used"), whatever its least gap. Each of these is decided by a pure step
  (`FitChecks.Moving`, `Bounded`, `Judged`, `Flanks`), tested on its own. Only a pair Swarf takes as going together is tried; past its tolerances, it is measured
  as any pair. A pair out of step stays a warning (`swarf.fit-thread-out-of-step`) whatever is proved.
*Changed* (*settled*, owner, 1 December 2026; *proposed* 30 November 2026, `kerf/offline-12`, Kerf 0.10.0-offline.12, its decisions 11601 and 11901 to
11906; nothing Check fit says changes but one message): **Kerf's allowance is what its proof shows, for every pair, and takes
in the gaps a face's own boundary may leave.** Probed on the 42 cases against offline.11, every kind, code and figure is
the same to the last bit, and so is every unproved pair's least (`lower`); only the allowances move, each honest against an
exact figure. A searched pair is credited with the floor its search proved (11901 to 11903): a nut in its trap, 0.1 from its
pocket by construction, is proved to 1.05e-7 where it was the share, 1e-4 (the words, "0.1 mm from its pocket", don't
change); the cone's rim beside a cube to 0.000199 (0.000198787) where it was 0.0002, as a search along a core against a
cone bounds only to first order, so it is still borderline at 0.2, now "within 0.000199 mm … as little as 0.1998 mm"
where it said 0.0002 and 0.1997 (the truth is 0.2). A pair Kerf proved apart in closed form adds the gaps it proves between its faces' edges and their
pcurves (11601): two cubes to 1.00004e-7, a peg in its hole to 1.05e-7 (Kerf's bare figure, `Distances.Between` on the
two parts; Check fit's borderline message at 0.10000095, which says its own pair's allowance rounded up, says
"within 0.0000002 mm"), and threads in their holes by their Boolean's
section edges, M3 2.53e-7, M4 4.22e-7, M6 2.28e-7, M8 2.93e-7, M8x1 2.84e-7, M10 3.09e-7 and M12 7.0e-7 where each
was 2e-7 (M5, M5x0.5 and their chamfered and out-of-step pairs unchanged), so each least is up to 5e-7 lower, which
Check fit's four places don't show. **The off-axis bolt's note stands as it was:** search-credit credits a floor only to
a pair whose search proved it (11905), so a pair Kerf couldn't prove keeps its `lower`: M5 5e-5 aside 0.0492510 and
turned 0.0005° 0.0495876, as on offline.10 and offline.11, and M8 aside and M12 turned still nought (`swarf.fit-unproven`;
proved through the aligned pair from the *Changed* below).
No pair moved from proved to unproved, or back.
*Changed* (*settled*, owner, 1 December 2026; *proposed* 30 November 2026, `kerf/offline-12`): **every bound is said on its safe side.** With the share,
an allowance was a round figure; now it is any number, and said to its nearest it could be said under what Kerf proved
(the cubes' 1.00004e-7 was "within 0.0000001 mm"). An allowance, or anything said as "at most" or "within", is said
through `Checks.AtMost`, rounded up at `Fine`'s places ("0.000000101"); a least, or anything said as "at least" or "as
little as", through `Checks.AtLeast`, cut down (a least of 0.049251 is "0.0492"; a taper corner Kerf bounds at
0.0585741 "parts 0.0585 mm along"). `Fine`, to the nearest, is kept for figures with no safe side, such as a distance
between two real points. The one rule beneath them, `Checks.Rounded`, is strict: a figure goes to the next place up or
down however near it is (99.9999999 cut down is 99.9999, never 100), and only one on the places but for four units in
the last place of the double it is scaled to is said as it is (3.6 × 0.001 is 0.0036000000000000003), as nothing finer
can be told apart. **So a round figure may read one last place conservative,** on purpose: Kerf's own noise in the last
digits (some 30 units in the last place) meets the strict rule, and a peg made 0.1 off, found at 0.09999999999999958,
reads "at least 0.0999". Widening the window to take that noise in let figures through on their wrong side, so it is
kept narrow. An allowance is Kerf's own (`Apart.Allowance`, from `DistanceResult.Allowance`), never the figure
less the least: that subtraction is noisy at the figure's last place (at 100 mm an allowance of 1e-7 comes back
9.9999994e-8). Check fit's `AtMost` and `AtLeast` are these, so the two can't drift apart; Measure's "at most" and "as
little as" (`Measuring.MostLength`, `LeastLength`) use the same rule at the document's places, in either unit, so the
fit suite's M5 bolt 5e-5 aside, found 0.09984265, is "at most 0.0999 mm", where it read "at most 0.0998 mm"; and the
export's figures (`BodyMeshes.Figure`) use it too, where they had a slack of a part in 10¹². A furthest Kerf found by
sampling is no bound: a taper's loft (`modeling.taper-approximate`, `modeling.taper-inexact`, decision 3206, heights
and points along each side) and an approximate offset (`offset.approximate`, decision 10202, the quarter points of its
edges) are said as a sweep's miss is (C10), rounded up, "as far as … where Kerf sampled it (it may stray further between
the samples)", never "up to"; a mean is said to its nearest. A hole's removed volume said as "up to" is rounded up
too (`KerfOffline12WordsTests`, `MeasuringTests`, `ErrorsAsDataTests`, `FeatureDepthReviewTests`).
*Changed* (*settled*, owner, 1 December 2026; *proposed* 30 November 2026, `feature/aligned-thread-proof`, the owner's ruling): **a bolt a hair off its
hole's axis is proved through the aligned pair** (above), its least said cut down (`Checks.AtLeast`) with how it was
proved: "their M5 threads go together, at most 0.0999 mm apart on their flanks at the nearest and at least 0.0998 mm,
proved through the aligned pair (their axes are 0.00005 mm apart, so Kerf could only search them as they are; moved onto
one axis, it proves them at least 0.0998 mm apart, and no point of the bolt near the hole moves more than 0.0000501 mm to
get there): the fit their allowances leave (0.4 mm on the diameter between them)". `FitPair.Least` carries the least
proved. M8 aside and M12 turned, warned before (`swarf.fit-unproven`, "whether the threads touch isn't known"), are the
threads' fit, a quiet note. A least gap between the least proved and the figure (0.09984 at M5 aside) is warned
(`swarf.fit-unproven`, "proved only at least 0.0998 mm apart, through the aligned pair"); one of 0.06, which Kerf's
search alone left warned, is a quiet note. The fit suite's pairs, Kerf 0.10.0-offline.12, a least gap of 0.2 mm, the bolt
moved 5e-5 mm along X or turned 0.0005° about X through the plate's foot (`AlignedThreadProofTests`):

| Pair | Kerf's figure | Kerf's search proved | Aligned, L' | Travel, D | Proved, L' − D | Said |
|---|---|---|---|---|---|---|
| M5 aside | 0.0998427 | 0.0492510 | 0.0998676 | 0.0000501 | 0.0998175 | at least 0.0998 |
| M5 turned | 0.0998117 | 0.0495876 | 0.0998676 | 0.0000935 | 0.0997741 | at least 0.0997 |
| M8 aside | 0.0998466 | 0 | 0.0998714 | 0.0000501 | 0.0998214 | at least 0.0998 |
| M8 turned | 0.0998220 | 0 | 0.0998714 | 0.0000998 | 0.0997716 | at least 0.0997 |
| M12 aside | 0.0998645 | 0 | 0.0998889 | 0.0000501 | 0.0998388 | at least 0.0998 |
| M12 turned | 0.0998325 | 0 | 0.0998889 | 0.000109 | 0.0997800 | at least 0.0997 |

Each proved least is under Kerf's figure, by 2.5e-5 to 5.2e-5. The M5 bolt aside is checked against a fine measure of the
truth of Swarf's own (nearest points of each surface to the other, from starts all round the side it moved to): 0.0998427,
the aligned least less half the aside to 2e-7, over the 0.0998175 proved by 2.5e-5. Measuring
the moved pair is one more of Kerf's distances, proved in closed form, and only for a pair off the axis; it is of the two
bodies where the figure is the pair's own, as here. On the owner's Mac, loaded, the M5 bolt aside and turned take 32 to
36 s where they took 21, M8 aside and turned 20 to 21 s where they took 13, and M12 aside and turned 15 to 16 s where
they took 10 (M8 and M12 stopped at their warning before, and now measure the rest outside the thread too); a bolt in
step is unchanged (17.7 s). Measured beside the checks of where the pair's nearest points lie, it saved nothing, as both
keep every core busy.
**The owner's ruling on item 27(a) (1 December 2026, as recommended):** C30 isn't reversed. Its reversal answered an allowance that was a flat
thousandth whatever settled the distance; that is gone, and with a millionth's tolerance at the line (the touching figure
already) "exactly the least gap" is decided where Kerf's proof is exact, and borderline only where Kerf's figure is a
search's. So C30 should read: quiet at the least gap or over, within a millionth, where Kerf proves it; borderline where
Kerf's proof is coarser than that; too close under it. Settled.
*Changed* (*settled*, owner, 1 December 2026; *proposed* 30 November 2026, `kerf/offline-13`, Kerf 0.10.0-offline.13, its decisions 12401 to 12406):
**nothing Check fit says moves with K-40's boxes.** Loose boxes now hold what they bound across a periodic surface's seam
and on a part of a Bézier surface, where they could fall short, and Kerf's distance prunes by them; Check fit's own pruning (`Bounds(optimal: false)`) and the aligned proof's travel, D, read them too. Probed
against offline.12, the 42 cases and the aligned proof's six bolts (M5, M8 and M12, 5e-5 mm aside and turned 0.0005°)
give the same kinds, codes, words, figures, leasts and `lower`s, and Kerf's allowances, to the last bit: no box of a
thread, plate, peg, cube, cone or nut grew, as none of them is a periodic B-spline face across its seam or a part of a
Bézier surface (on 99 models, every operation Swarf offers, both boxes come out the same to the last bit). So the table
above stands on offline.13: D is 0.0000501 aside, 0.0000935, 0.0000998 and 0.000109 turned, and each proved least as
it was. Optimal boxes (`Bounds()`, which Print face and the assistants' sizes read) are unchanged on all 99, as Kerf says, but
for one kind of face Swarf rarely makes: an offset of a ruled B-spline or Bézier surface (a shell of a ruled Loft of
splines, say) is no longer boxed by its edges alone (12405), but its optimal box can still fall short through 12403
(Kerf's own case is still 0.167 short). Kerf's two open gaps (12403, a trimmed face's optimal box cut back to its edges;
12406, extreme weights) are left to K-40b.

*Changed* (*proposed*, 1 December 2026, warnings PR B; C10; the rest of C30 stands as settled): **Kerf's other warnings
in a check are said.** Each step of a run is taken outside any node (the items, each item's bodies and boxes, each pair):
what Kerf raised in it that no distance or intersection carried (a box, a Boolean's clean) and the warnings of the
volumes it read (an overlap's) are said apart (`FitReport.KerfWarned`), as "Kerf warned in the check", each once,
counted, naming the bodies and pairs it arose in, with Kerf's code ("Kerf warns about this fit check. Where: lid and box.
Kerf: …"), never among what wasn't checked. The summary adds "Kerf warned in the check (n)", and with no overlap says "no
overlap found, though Kerf warned", never the sure "nothing overlaps": a pair cleared by its boxes rests on boxes Kerf may
one day warn of (K-40b).

**C31. Text a maker reads can be translated.** *Settled* (owner, 1 December 2026, before 1.0, "Switching, annoyances
and reviewers", item 2; not yet built). English, as Swarf writes it (British), is the source; every other language is a
translation of it.

- **Every word a maker reads is in resource files**, never in code: Swarf's interface, its messages and warnings, the
  names assistive technology reads (C26), and Kerf's messages, which Kerf moves into resources of its own (Kerf's work,
  asked of it, not done from here).
- **A glossary for each language** keeps the vocabulary rules of this document's glossary: one word per idea, the words
  a maker reads and the words not to use, each with its chosen translation, so "node", "suppress" or "the rest of the
  model" read the same everywhere in that language.
- **What stays English:** codes (`swarf.mesh-open`, `modeling.fillet-failed`), the file format and its keys, operation
  ids, the exported C#, and the names of the assistants' tools. A translated message carries its code unchanged, so a
  report can be read whatever the language.
- **What is translated, and when** (*settled*, owner, 2 December 2026): before 1.0, the app's text, Kerf's messages and
  the website; the guide after 1.0, as its text settles; the command line's output never, as scripts read it. The
  assistants already answer in the maker's language. **The work is done last before 1.0**, once the text has settled,
  so nothing is translated twice.
- **The first languages:** German, French, Spanish, Brazilian Portuguese, Italian, Polish, Dutch, Japanese, Simplified
  Chinese and Korean (Dutch and Korean added by the owner, 2 December 2026). They are translated by AI, and **marked so in the app** (**Machine-translated**, in that language, where the
  language is chosen and in About Swarf) until a native speaker has reviewed that language, when the mark comes off.
- *Proposed* (the session writing this down, for the owner): a string missing from a language is shown in English, never
  blank, and a build check lists every one missing; the language follows the system's, and can be changed on its own.

## The viewer

**C17. The viewer stands alone, behind a contract.** *Settled* in principle.

- **Inputs:** a scene from `Kerf.Swarf.Scene`. Each item has an id the host chose (Swarf uses row id plus path). Within
  an item, faces, edges and vertices are numbered as the kernel numbers the subshapes of that result. That numbering is
  stable for one immutable value, which is all the viewer needs.
- **Host commands:** set the scene, highlight, ghost, hide, set section planes, move the camera.
- **Events back:** hover (with the full stack of what is under the cursor), pick, box selection, camera changed.
- The viewer never sees the sheet. Selectors are worked out by the host from the picked ids.
- **As built in step 5** (confirmed by the owner, 15 November 2026): a scene is a `SceneModel` of `SceneItem`s,
  each Kerf's `ShapeMesh` of one result, so faces, edges and vertices keep Kerf's numbering; an element is an
  `ElementRef` (item id, kind, index). `ViewerSession` holds everything but the drawing calls and is the host's API:
  set the scene, highlight, hide items, fit, look along a direction; events for hover, pick (a click, not a drag, with
  the keys held) and camera changes. Ghosting, section planes and box selection come later. *Step 8 added:* ghosts
  (items drawn translucent in a tint, not picked), peeled faces, a section plane (`SectionPlane`: what is beyond it is
  cut away, drawn nowhere and picked never) with stencil-filled, hatched caps and a handle, hidden edges dashed, the
  list of everything under the cursor, and box selection (`BoxPicked`); also `ToolbarClicked` (step 7). The front faces −Y, so
  the front view looks along +Y with Z up, and the top view has +Y up the screen.
- *0.2.0 added* the view's surroundings, host commands that are drawn but never part of the scene, so never picked,
  fitted to, exported or sent as meshes: `ShowGrid` (a grid on Z = 0, spaced in decades by zoom, `GroundGrid`),
  `ShowOrigin` (the X, Y and Z axes from the origin, a fixed size on screen, lettered, faint through the model) and
  `Bed` (a `PrinterBed`'s outline and build volume, from printers.tsv by a lasting key or a size of the maker's own,
  and `BedFit`, by size alone, footprint as it is or turned a quarter turn and height, of the items the host says are
  `Printed`, drawn in the view as a warning when the model is too big, or a quiet note when it fits only turned). Off
  until the host turns them on; Swarf's view and the VS Code viewer turn the grid and the origin on, each with a
  switch.
  They're placed on screen by a projection wide enough to hold them but take their depth from the scene's, so the
  scene's near and far planes still hug the model.
- *Legible failure added* a host command of the same kind (C24): `ProblemMarks`, the places a problem concerns, each an
  element of the scene (or a point), a colour and whether it was only given, drawn over the model (named solid, given
  dashed and striped, hidden parts faint, labels over everything) with a `Legend`; `HoveredMark` and `MarkHovered`
  link a mark with its mention; `FitMarks` frames them. Like the surroundings they're never picked, never in the
  scene's bounds and never exported; the renderer takes their colours from the host, which takes them from the tokens.
- *Measuring added* another (C25): `Measures`, each a `MeasureMark` (lines, some dashed, the points measured between,
  its value in a pill, its colour from the host's tokens), drawn over everything with a halo in the background's colour
  so it reads on any face in either theme. Never picked, never in the bounds, never exported; its lines built once for
  a set of marks and freed when the last marks go, its labels' textures freed after the first frame that doesn't draw
  them (`FrameTextures`), its labels moved down clear of the toolbar beside the picks as they're moved clear of each
  other.
- *Settled* (21 November 2026, by the session directing "Closing the gap", and reported to the owner; *proposed* with
  editing a sketch in the view, 20 November 2026, and revised after its review): **an entry box** (`EntryBox`),
  a host command: text being typed at a point of the scene (or beside it by a pixel offset), with a muted label before
  it, a unit after it, a caret where the next key goes and what's selected on the accent's tint (each placed by the
  typeface's own measure, `EntryLayout.Measure`), and under it why it can't be taken in the error colour, or what's worth
  a look in the warning colour (a colour each the viewer takes from the tokens). The viewer only draws it; the host
  has the keys and the text (Swarf, in a real text box of its own out of sight, C15). A press in the box as it's drawn
  (`EntryLayout.Placed`, the rectangle the drawing uses) is the box's alone: the session says where in the text, as the
  nearest place between characters (`EntryPressed`, `EntryAt`), and tells it as no other press (`Pressed`, a pick, an
  orbit), so the host can put its caret there and keep the box open; a mouse can't drag a selection within it. It's drawn by the viewer as an Avalonia box over the view would be under the browser's canvas. **A mark's weight
  and dashes** are the host's (`Mark.Width`, `Dash`, `Along`), drawn in a run for each, so a host never has to tell its
  marks apart by colour alone; **a legend line's swatch** can be drawn as such a line (`LegendLine.Width`, `Dash`,
  `Ends` for grips). *Proposed* (21 November 2026): **a double-click on the model is the host's first** (a host
  command, `DoubleClickTaken`, given everything under the pointer of every kind): where the host takes it (Swarf enters
  sketch mode on a sketch's lines, C15), the view doesn't face the surface; where it doesn't, or nothing is set, the
  view faces it, as it always has. **A double-click on the drawing plane** is said after its second click (`PlaneDoubleClicked`),
  timed by the session's clock; **letting go of something grabbed** says the keys held (`PlaneDropped`). **Every press**
  is said before anything else is done with it (`Pressed`), and **the keys held at the pointer's last event**
  (`PointerKeys`; a move now reports them in both heads). **The toolbar's buttons** are as wide as their longest label
  needs (up to 180 pixels) and wrap onto more rows to stay in the view. **Symbols the typeface hasn't got** are drawn
  by the viewer's labels as lines (`AvaloniaLabels.DrawnSymbols`: ⊥ and ∥), the same in both heads; only the viewer's
  labels may have them, never the app's own text.
- *F11b (21 November 2026, proposed, and settled the same day, by the session directing "Closing the gap", and reported
  to the owner)* uses the ghosts for **the model behind a sketch** in sketch mode: the host shows
  the solids as items of the scene, ghosted while the maker draws, and not ghosted while Model edge is chosen, when the
  host also takes the drawing plane away, so a click is the viewer's ordinary pick (C20). It adds one host command,
  **`Underlay`**: items drawn first, solid or ghosted, with the surroundings, after which the depth is cleared, so the
  rest (the sketch's faces, the marks, the notes) is always drawn over them and never shares a depth with them. With no
  underlay a frame is drawn exactly as before.
- *Settled* (21 November 2026, by the session directing "Closing the gap", and reported to the owner, but for the
  model's end and the drawing order of every frame, below, which stay *proposed* for the owner; *proposed* the same day,
  the roadmap's "Measure and context", for the owner to confirm; revised the same day after its review): **the rest of
  the model behind the selected node, and a colour and an eye for each body.**
  - **The model's end** (*proposed*, for the owner; `Shown.End`) is the last node of the graph (of the function's body,
    while one is edited) that gives a part, or a list or a group with a part in it: found going back from the last node
    past every node that gives something else (a sketch begun for the next feature, a number, a plane). A node still
    being worked out, or failed, counts as the end if what it gives can't be told to be something else (`Chains.Gives`:
    a part, a list, a group, or not known), so an earlier part is never shown as the model in place of one being worked
    out. A function's body is the same rule on the body, as previewed, since the body's steps aren't where the graph
    puts them. The status line names it ("the rest of the model (bracket) ghosted behind it"). **This differs from what
    exporting takes:** export writes the graph's last node (`ShapeExport.Write`), so where the graph ends in a sketch or
    a number, the view ghosts the last part while export says the last node isn't a solid. Put to the owner.
    *With suppress* (*proposed*, 22 November 2026): a node that is off and hands a part on counts as that part, so the
    model whose last Cut is suppressed is the plate, not the tool; one off with nothing is passed over, as a delete
    takes it away. Export and `check` don't follow this: they take the graph's result (`GraphResult`, D20's last
    top-level node, stepping back only over one off with nothing), and the two differ, as before suppress; the
    owner's question whether export should take the model's end stands. Selected, a node that is off shows what it hands on,
    the note saying "fillet1 is suppressed; showing the model without it."
  - **What's shown.** Whenever the selected node isn't the end: the selected node's own shape solid, picked and
    measured as before, and the end's result behind it, each shape an item whose id ends `/model`
    (`Shown.Context`, `Shown.ContextSuffix`), ghosted in a grey lighter than focus's, never picked, measured, boxed,
    exploded or in the bed's check. **Fit and the section's box and plane take the scene's bounds, the ghost
    included** (decided): F fits the step with the model round it in view, and a section cuts both. Not in sketch
    mode (which has the model behind the sketch), while choosing, while showing a selector's selection, while focused
    (focus ghosts the shapes it's among), or while the selected node failed (its marks are what's looked at; the end
    after it hasn't run). The end selected, or nothing selected, the view is exactly as it was.
  - *Changed* (*settled*, owner, 1 December 2026, E3 as amended the same day; built 3 December 2026, `feat/ghosted-or-hidden`, below): **the rest of the model has
    two states**, said by name in the view's bar and on the status line: **Ghosted** and **Hidden**. A third, "Shown"
    (drawn as the model is, never picked), was dropped by the owner: geometry that looks like the part but can't be
    clicked would confuse, and a tint stops telling them apart once parts have colours and materials. **Shift+G**
    toggles between the two in every mode, and **G** does too outside sketch mode (where G is the Polygon tool); the view's
    bar has the control too. **How a ghost looks**, preferences of the machine, never in the file: **Ghost opacity** (5
    to 90%, today's by default); drawn **towards grey** by default, so it reads as not the thing worked on whatever its
    colour or material, with **Keep colours** to show each body's own colour, faded; and a **Ghost tint**, off by
    default. No contrast control of its own: the opacity and the grey lower it. Hovering a ghost says "part of the rest
    of the model: select it in the graph". It applies **behind the selected nodes** (with several selected, everything
    not among them) and **behind a sketch in sketch mode**, which remembers a state of its own (the model behind the
    sketch, above); on the desktop and in the browser, the VS Code viewer later. It is **never picked**; **Fit all fits
    what is drawn** (so a hidden rest is left out, a change from "the ghost included" above); the command is
    **disabled, saying why, when the selection is the whole model** (the end selected, or nothing). **Colour is never
    the only cue**: the state's name is always said in words.
  - *Built* (3 December 2026, `feat/ghosted-or-hidden`, *proposed* where it goes beyond the ruling): one command,
    `view.model-behind`, toggles the state that applies where the maker is: the sketch's own (`ModelBehindSketch`) in
    sketch mode, else the rest of the model's (`ModelBehind`), so Shift+G in sketch mode never changes a state sketch
    mode doesn't show (`RestOfTheModel.Toggle`). `Shown.Rest` and `Shown.BehindSketch` say the state where one applies,
    Hidden too, so the status line says "the rest of the model (bracket) hidden (G or Shift+G ghosts it)" and "the model
    behind the sketch ghosted (Shift+G hides it)", naming only the keys that act there (`KeyTable.ShownWhere`); both
    bars read **Model: Ghosted** or **Model: Hidden**; in sketch mode the view's bar has no Model button, only sketch
    mode's bar has its own. One reason for the palette, the view's menu, the keys and the bars
    (`RestOfTheModel.Unavailable`): what's shown is the whole model (decided by what is shown, never by whether anything
    is selected: the node shown, the last node with nothing selected, is the end; the end is among several selected; or
    the end's shape is what's shown), focused, choosing, or showing what a selector selects (no rest is drawn then, so
    a toggle would flip a state nobody sees), no model yet, no step giving a part, and in sketch mode nothing behind
    the sketch. A failed step selected, while Ghosted, says the rest isn't ghosted while it has failed. How a ghost looks
    (`GhostLook`, through `IPreferences.Edit`; keys `view.ghost-opacity`, `view.ghost-colours`, `view.ghost-tint`) is
    edited in a sidebar panel, **How ghosts look…** (`view.ghost-look`; in the browser the canvas would cover a pop-up),
    with **Ghosts: keep colours, or towards grey** (`view.ghost-keep-colours`) in the palette and the view's menu; a value
    that can't be read is said on the status line, in the warning colour, and the default drawn. A change writes only
    the setting it changed, merged with what another window kept meanwhile, and the opacity slider draws as it is
    dragged and writes once, when let go or moved by a key. Keep colours draws each body in its own colour (`Body.Colour`),
    known again by the same rule as the bodies drawn solid, so a body has the same colour ghosted and solid, after an
    edit that reorders them too; the ghost's body maps are made with its meshes, off the UI thread. It applies to the rest of the model and the model behind a sketch; a Boolean's tool
    and focus's ghosts keep their own look. A tint is mixed half way over the grey, or over the kept colours. The viewer
    takes a `Ghost` per item (tint, opacity, mix over its own colours, each body's where the host gives them), its lines'
    opacity in proportion to its faces' (0.6 at the usual 0.28), and reports the ghost under a still pointer where nothing
    pickable is and the ghost is what's drawn in front (`ViewerSession.GhostHover`; a solid face nearer along the line of
    sight hides it, though the filter won't let it be picked). Fit all fits the scene, and a hidden rest isn't in it.
  - **Whether the end uses the node.** Said where the selected node comes before the end and the end doesn't use it,
    however indirectly: a node with blocks uses each block's last node, a list every item, a group every named node
    and its shape, a sketch every node in it. A node after the end (a sketch begun) isn't said to be unused: it can't
    be, and that goes without saying.
  - **Never drawn twice.** A shape of the end's that is drawn solid already (one of a list's shapes, or the last step
    of a loop's last pass, which is the loop's result) isn't ghosted. Where the end shares faces with the step, the
    ghost's faces are pushed back further than solid faces (polygon offset 2, 2 against 1, 1), so the solid face wins.
    A Cut's tool selected is drawn solid inside the part with its hole, ghosted round it.
  - **Drawn before everything that says something** (`Renderer.Draw`): the solid items' faces and the section's caps;
    the ghosts (faces then their faint lines, depth not written); the hovered and picked faces drawn again and the
    solid items' edges (hidden ones dashed); the surroundings; then the lines of what's picked and hovered, the host's
    marks, the problems' marks and the measures. So a ghost never veils a mark or a pick, and where a ghost's line lies on a
    solid edge, the solid edge is drawn over it in its own colour. No headless pixel check exists (the viewer draws
    only through a GPU), so the order of the calls is what the tests check (`GhostOrderTests`); the pixels are the
    browser's, in the guide's pictures.
  - *Proposed* as a decision of its own (21 November 2026, after the second review): **the surroundings are drawn after
    the model and before every mark, in every frame**, ghost or none. The see-through ground (the grid, the bed, the
    origin's axes) tints all of the model below it alike: its faces, its picked and hovered faces (drawn again before
    the ground, so a picked face below it is tinted as the rest of the model is, never half and half) and its edges.
    It no longer tints what says something: the lines of what's picked and hovered, the host's marks (a sketch's), the
    problems' marks and the measures are drawn after it. **What changed on screen for a model with no ghost:** where
    a model reaches below Z = 0 and is seen from above, or is seen from below, those marks and lines are drawn in
    their own colours through the ground, where before they were tinted by it; the model itself looks as before.
  - **Nothing stale shown as current.** The end's result is shown only from results of the graph shown, and not while
    they're stale (`AppState.Stale`). While it's worked out, or where it failed or didn't run, nothing is ghosted and
    the status line says why (`Shown.ContextNote`). So the ghost goes while an edit is worked out and comes back when
    it's done: honest, though it flickers (kept as it is, decided).
  - **A result that can't be meshed doesn't take the step down with it:** the step is shown, the ghost left out, the
    status line says in Swarf's words that the rest of the model couldn't be drawn (Kerf's words in the line's tip and
    the error log, never on the line: the same now for the selected node's own shape), and the failed mesh is forgotten,
    so the next result is tried afresh.
  - **Its eye** is **Model** in the view's bar and **G** (`ViewOptions.ModelBehind`, on by default), a view option as
    the others are (C15): not undone, not saved.
  - **What it costs.** The end's result is already worked out (C12 keeps every node's result), so nothing is
    evaluated for it. Its mesh is cached by shape with the view's other meshes, and its scene item by shape and id
    (`ModelView.ContextItems`), so stepping from node to node builds it once. *Measured on the bracket, the largest
    example, with its boss selected (`ModelBehindCostTests`, on the owner's Mac, a report, not a check): working out
    what's shown, 0.002 ms without, 0.004 ms with; the boss's scene item 17 ms to build, the bracket's (2,812
    triangles) 108 ms, once, then kept; the renderer's own time a frame 0.007 ms with 4 draws alone, 0.022 ms with 6
    draws with it.*
  - **A body** is one solid of what's drawn solid: a part of several solids has one for each, in Kerf's order, and
    each of several shapes shown together has its own. The viewer keeps one item per result (C17: an index picked is
    Kerf's), and the host says which body each face, edge and vertex is of (`ItemBodies`, from `BodyMap`, found by
    Kerf's sameness of subshapes); each body is drawn in its own colour, and a hidden one is neither drawn, picked,
    boxed, marked nor capped by a section.
  - **How a body is known again, from one result to the next** (`Bodies.Match`): by what it is, never by where it
    comes in Kerf's list (an edit, a swap or a reload can reorder a result's solids). In the same result, as the very
    same solid; in a new one, as the one solid of the same item (its node) whose fingerprint (`BodyPrint`: its volume,
    its bounds, its centre, how many faces and edges it has and, a solid, its inertia tensor about its centre, each to
    10⁻⁶ of its size) matches. The tensor's products of inertia change sign in a mirror image, so an S reshaped into a
    Z is another body. **What the fingerprint still can't see:** a change that keeps every one of these (a feature
    moved within a body so that its volume, bounds, counts and balance stay the same), which would be taken for the
    same body; and two solids alike in every way, which can't be told apart (below). **Where none matches, it moved or changed shape, and
    it is another body to Swarf** (decided here): it could be told to be the same one only by Kerf's history of which
    solid became which (a Kerf request), and a guess would hide the wrong body; so a hidden body that moved is shown
    again. **Where several match**, they are alike in every way (one solid laid on another), and which was hidden can't
    be told. Either way it is shown again, said in the status line until the selection or the graph changes, and let
    go of. Hidden entries for no item drawn now are let go of too, once the state is settled (not while a node is
    being worked out, so an edit doesn't lose them on the way).
  - **A body's colour** comes from the theme's palette (`Tokens.BodyColours`, eight muted tints, the first the plain
    face colour; the light theme's are the viewer's own default, so there's one palette). A body known again among
    those shown last (the same rule, by sameness or a single matching fingerprint) keeps its colour; a new one takes
    its place among those shown, or the first free colour if that's taken. One body is drawn in the plain colour, as
    before.
  - **The list of bodies** is in the sidebar, under the size of what's shown, shown only while two or more bodies are
    drawn solid: an eye, a swatch and the body's name for each, so colour is never all that tells them. Neither a bar
    above the view nor a place in the view's bar would do: either would resize the view when the list comes and goes
    (the bar's line wraps or stacks as it grows), and a strip always there would cost every model a line for a list
    most never have. The sidebar's panels already come and go without moving the view. (The status line's own
    sentence can still take one line or two as what it says changes, which it always could.) The VS Code viewer's
    list of a program's bodies is its own (`ShowView`), unchanged, as it shares none of this code.
  - **Hiding is the view's alone** (`ViewOptions.HiddenBodies`; not undone, not saved in the file): no result or file
    changes (an export leaves the body out, said: C27). **How long it lasts:** a body stays hidden while it goes on being drawn and can be known again
    (above); otherwise it is shown again. Selecting a node that doesn't draw it lets go of it, and so does a result that
    fails and is mended (while it failed, nothing of it was drawn), or one that changes it beyond knowing (said). While a body is hidden, the list and the
    status line say it is still part of the model: measured in the selection's size and checked against
    the bed. *Changed* (C27, proposed, 22 November 2026): **a hidden body is left out of an export**, said with the
    file, with a button to export again with it; it was exported before. Hiding a body lets go of the picks on it, and pinned measurements on it are hidden with it (said).
    **Show all** (A) shows every body again, and is offered only while something drawn now is hidden.
- **The viewer draws its own overlays** (view cube, pivot marker, highlights, the toolbar near the selection), in both
  heads. *Settled* (owner, 14 November 2026, with C19); proposed after spike B because in the browser the viewer's
  canvas covers anything Avalonia draws on top of it, and the two heads should behave the same.

- *Proposed* (22 November 2026, `view/reaching-things-from-where-you-are`; C15's menu and navigation presets): **the
  menu's click, the presets and the pinch are the viewer's.** `MenuRequested` (a right-click, or a left click with
  `Modifiers.Menu`, Ctrl on a Mac, let go within the click's slop, with everything under it of every kind; never on the
  press, after a drag, on the view cube, or while the list under the pointer is open); `Navigation` (`NavigationSettings`:
  the preset deciding what a drag with each button does, by the keys held as it went down, a left drag always orbiting;
  the wheel reversed; zooming to the pointer or the middle; a scroll that pans by `ScrollStep` pixels a step, Ctrl with it
  zooming); `Magnify` (a pinch, zooming about a point by how much larger, one step back a run, as the wheel's). The
  desktop's viewer turns a Mac's `PointerTouchPadGestureMagnify` and a touch screen's `Pinch` into `Magnify`, and gives the
  wheel's sideways delta; the browser's sends the sideways steps as an event of their own before the wheel's, and Ctrl on
  a Mac as the menu's key. Today's bindings are `NavigationSettings.Default`.
  *Done* (keys step 3, 2 December 2026, but the 3D mouse, a lane of its own later; C15, below the roll ruling) (owner, 1 December 2026, C15's keys and navigation, D3, D5 and D9): `Navigation` becomes rows of (button,
  keys held) to an action (orbit, pan, zoom, roll, box), each decided when the drag starts and held until the button is
  let go; a left drag on empty space boxes in Swarf's own, and orbiting by it is a preset's option; each preset carries
  its wheel's direction; a trackpad is a setting of its own; a 3D mouse on Linux drives the camera through the same
  session. *Settled* (owner, 1 December 2026, the roll ruling in C15): **the camera has a roll** about the line of sight
  beside its turn and tilt, a drag read in the rolled screen's directions; **Level the view** takes it away, the view
  cube tilts with it and gains a level button while rolled, and the standard views and the cube's faces set it to
  nought. **To check:** the browser's viewer (`webgl.js`, line 20) takes every button but the left and the middle as the
  right, so a mouse's back and forward buttons may pan or open the menu there, where the desktop steps through the
  camera's history.

- *Proposed* (22 November 2026, `view/handles-and-placement`; C15's handles): **handles are a host command**
  (`ViewerSession.Grips`, each a `GripMark`: an arrow or a ring, its value's words and whether it is refused or has the
  keys), drawn over everything with the host's marks in the accent colour (the error colour where refused), a fixed size
  on screen; hit by their own segments within `GripReach` (8 pixels); a drag said as millimetres along the handle's line
  or degrees round its ring (`GripPressed`, `GripDragged`, `GripReleased`, `GripHovered`), counted on past a whole turn;
  `LetGoOfGrip` for the host's Esc. Never picked, fitted to, boxed or exported. Only a legible handle is drawn or hit
  (`GripLegible`: 20° from end on or edge on, a ring 24 pixels across its narrower half; C15's handles), and none within
  `GripGap` (16 pixels on screen) of an arrow's tip or a ring's knob or centre.
  *Proposed* (23 November 2026, `view/triad-rings-and-squares`; C15's triad): a third shape, **a square**
  (`GripShape.Square`: its plane's normal, its first way, and its two values, `Along` and `Across`), drawn a fixed size
  on screen and taken anywhere inside it as drawn, a drag said as millimetres along both ways where the ray meets its
  plane (`GripDraggedInPlane`, `GripPlaceInPlane`); legible 20° from edge on, as a ring. A ring may ask to be drawn only
  where its radius on screen is at least so many pixels (`GripMark.LeastRadius`, `GripArrowsReach`), and an arrow only
  where its head, as seen, stands clear of a box in the scene (`GripMark.ClearOf`), except while it is held. (Both
  replaced the same day, below.)
  *Proposed* (23 November 2026, after the triad's second review; **in place of** the hitting both lanes wrote above):
  **one rule for taking a handle.** Every handle is drawn whole while legible (20° from end on or edge on; a ring's least
  radius), and a press takes the nearest within `GripReach` (8 pixels) of its drawn lines, an arrow before any other,
  none within `GripGap` of an arrow's tip or a ring's knob or centre, as before. **A handle shown without being asked
  for** (a node's own, shown as it is selected: an Extrude's Distance, a Fillet's Radius, a Box's sizes, the rings),
  **over the model takes a press only on its own drawn pixels** (its lines at the width they are drawn, not hovered: no
  reach), so a pixel that shows the model is the model's and a pixel that shows the handle is the handle's; **over empty
  space it keeps the reach**, nothing else being meant there. "Over the model" is whether a click at the pixel would pick
  something, by the view's filter, asked once a press and only where such a handle is near. **A handle asked for**
  (`GripMark.Asked`: the triad, a Hole's Depth) takes with reach everywhere; **a handle held keeps hold** wherever it
  goes. To be taken by its drawn pixels alone, **an arrow's head is drawn 8 pixels wide** (its barbs 4, 8 pixels long),
  **a ring's line 4** (its arc 6, its knob 5), widths that don't change with hover where a press is measured. The rule
  is in one place, `ViewerSession.GripAt`; `GripDrawnAt` says whether a pixel is one a handle is drawn on, by the code that
  draws it. No handle kind opts in or out: the only distinction is asked for or not. *After the third review:* **the
  renderer draws the handles as this says, over everything**: their lines go to the renderer apart from the host's marks
  (`FrameState.Grips`), in a pass of their own after the model and the other marks with the depth test off (the other
  marks keep theirs), the arrows after the squares and rings; so a handle behind a part is seen through it, and "drawn"
  is what is seen. (Until then a piece behind a face was hidden yet counted as drawn, and taken: a Box's width arrow
  behind its top took a press there and wrote 25 mm.) **Two arrows seen along one line** (a Move's Y and Z looked down on
  at 45° from the front): the one nearer the line of sight is drawn with half its head (`ShortHead`) and takes a press on
  it first, the other keeping the far half of its own. The guard
  (`HandlesOverTheModelUiTests`) sweeps every kind shown by default over 54 views and asserts every pixel over the model
  a handle takes is one it is drawn on, and every drawn pixel is taken.
  **What a drag works out** (`AppStore.Preview`): with threads, the whole graph, the dragged step's own result shown at
  once and the rest stale until it is in; with **one thread** (the browser's single-threaded build, `Evaluator.OneThread`,
  where the whole would run on the page's thread at every figure) only the dragged step and what comes before it at the
  graph's top, the rest left stale until the drag is let go, and the status line says so (`AppStore.PreviewsWhole`).

**C18. Picking on the CPU.** *Settled* (owner, 14 November 2026, on spike B's evidence below; it was *proposed*). The
point under the cursor and the stack of everything along the line of sight
come from ray casts against a bounding-volume tree in `Kerf.Swarf.Scene`. That is plain C#, the same on every platform
and in any renderer. The GPU may add a depth read for speed, but never instead of it.

*As built in step 5* (confirmed by the owner, 15 November 2026): edges and vertices are picked within 6 pixels of the cursor; the top pick is the nearest visible
vertex, then edge, then face, and faces hide what is behind them even when the selection filter leaves faces out.

*Spike B's evidence:* over 1.2 million triangles a hover pick took 7 µs (median) on the desktop and 30–40 µs in the
browser, with occasional 1–2 ms spikes there. Building the tree took 0.71 s on the desktop but 8.6 s in the
browser's interpreted WebAssembly, so a big model's tree must be built off the UI thread, per item, or more cheaply.

**C19. How the viewer draws.** *Settled: candidate A2* (owner, 14 November 2026, after spike B; it was *open*, for
spike B to decide). The decision and its caveats are at the end of this item; the candidates as first written follow.
The owner preferred C# on Avalonia, but hadn't ruled out TypeScript.

- **Candidate A:** an Avalonia OpenGL control, using only the part of OpenGL ES 3.0 that matches WebGL2, so the same
  code draws on the desktop and in the browser. VS Code would then load the viewer's WebAssembly build in a webview.
- **Candidate B:** a TypeScript viewer over WebGL2 (possibly three.js). It runs natively in VS Code and the browser, but
  needs a browser control on the desktop.
- Section caps need a stencil buffer; both candidates have one.

*Spike B's evidence* ([write-up](spikes/b-viewer-drawing.md)), for the owner to decide: candidate A as written
**fails** in the browser, because Avalonia 12.1.6's browser platform can't give an OpenGL control a context. A variant,
**A2**, works: `OpenGlControlBase` on the desktop (drawing into a framebuffer of its own, as Avalonia's has no stencil),
and in the browser a `<canvas>` of the viewer's own, hosted by Avalonia's `NativeControlHost` and driven from C#
through a thin WebGL2 layer in JavaScript. Shaders, camera, picking and scene are shared; a 19-call drawing interface
has the two implementations. Both heads drew a 1.2 million-triangle Kerf scene with its edges at 60 fps on an RTX
5060 Ti, and the browser did on integrated AMD graphics too (the desktop managed 32 fps there). Candidate B wasn't
built, as A2 met every measure. The same browser build ran in a VS Code webview at 60 fps; webviews aren't
cross-origin isolated, so the viewer there must be single-threaded.

**The decision: A2.** The viewer is C# on Avalonia, with one small drawing interface and two implementations:
OpenGL ES (WebGL2's subset) through `OpenGlControlBase` on the desktop, into a framebuffer of the viewer's own with a
stencil; and WebGL2 through a thin JavaScript layer on a canvas of the viewer's own in the browser and in VS Code.
Everything else (shaders in GLSL ES 3.00, camera, picking, scene) is shared. Why: it met every measure in spike B,
keeps one language, and needs no browser control on the desktop or in Bento, which candidate B would; B's advantage,
running natively in VS Code, went once A2 ran there too. Caveats, none of which changes the decision:

- **Weak GPUs on the desktop.** On integrated AMD graphics the desktop drew 1.2 million triangles at 32 fps where
  Chrome managed 60; the cost is the extra framebuffer and copy on top of Avalonia's compositing. A typical maker's
  part was unaffected (57.5 fps). Look at it when the real viewer is built (roadmap step 5).
- **Airspace:** the viewer draws its own overlays (C17).
- **Not yet tried:** Firefox, Safari, Linux and macOS, and a laptop that draws on one GPU and shows on another.
  Continuous integration and step 5 cover them, not another spike.
- **If Avalonia's browser platform gains OpenGL controls,** the browser could use the desktop's path and the
  JavaScript layer could go; nothing in A2 stands in the way.

## Sketches

**C20. Construction first, constraints later, one sketch type.** *Settled* in order. Sketches start build123d-style
(construction from lines, arcs and 2D Booleans). The constraint solver follows. A constrained sketch should still be a
value that construction operations accept.

*Open:* whether to write the solver or port one. Check every candidate's licence: FreeCAD's planegcs is LGPL, and
SolveSpace's solver is GPL, which wouldn't suit an Apache-licensed app.
The candidates, with a recommendation, are in [constraint-solver-options.md](constraint-solver-options.md). *Settled* (owner, 15 November 2026, merging
PR #28; proposed by Claude at the owner's question): the solver is Kerf's, asked for as request 10, with the requirements in
[kerf-solver-requirements.md](kerf-solver-requirements.md). Swarf keeps how constraints appear in the sheet and the
view, dragging, and inferring constraints while drawing.

*As built (roadmap step 10, construction):* (Release 0.2.0 removed the construction nodes below, Rectangle to Close; a
sketch's starters and drawing replace them, docs/sketch-nodes.md part 3. Helix and Regions stay.)

- **Value kinds:** sketch (Kerf's `Sketch`) and outline. An outline is the segments drawn so far, each one Kerf curve,
  end to end. Each segment row starts where the last ended, and a tangent arc carries on in its direction.
- **Close:** adds a line back to the start if the outline doesn't end there (within 1e-6 mm). It exports as the same
  test, so the C# matches.
- **Planes:** shapes are drawn centred on the origin in XY, then moved, or placed on a plane or a face. An offset from
  a plane runs along the plane's normal, and XZ's normal is −Y, as Kerf has it.
- **Extrude both ways:** goes the distance each way, as build123d does.
- **Loud failures:** an outline that crosses itself is refused by Kerf, and shows as an error. A polygon must have a
  whole number of sides. An outline whose face would leave segments out (a tail, say) is an error, since Kerf's
  `MakeFace` drops them quietly (Kerf request 8).
- **Regions** (Kerf 0.7.0): a row taking an outline, a sketch (its edges) or a list of them, giving a sketch of every
  region they enclose, largest first, as Kerf orders them. Curves enclosing nothing are named in a warning. In a list,
  an outline drawn over several rows contributes its earlier rows too; they lie along it, and Kerf takes them as the
  same curves. Since Kerf 0.7.0, Close's tails and dividing lines are Kerf's own error, `modeling.curves-left-out`.
- **Selectors on sketches:** a selector's shape is a solid or a sketch (a parameter can accept more than one kind).
  Picks on a sketch offer Extrude and the selector actions, not fillet or chamfer, which are for solids.

*As built (constrained sketches, part 1; owner, 16 November 2026: one row for the whole sketch):*

- **The Constrained sketch row** (`sketch.constrained`) keeps its drawing as text, one entity, constraint or
  dimension a line (`line bottom (0, 0) (40, 0)`, `coincident bottom.end right.start`, `length bottom = width`), in XY,
  millimetres and degrees; `Kerf.Swarf.Core.Sketching.Drawing` documents every kind. Text saves, compares and can be
  written by an assistant as it is; sketch mode will edit it for the maker.
- **Dimensions are rows** in the row's `dimensions` block, named, and values like any other (`40 mm`, `@inputs.width`),
  so the sheet drives the sketch. A dimension written with a value (`= 40 mm`) is allowed too; one with neither is
  driven. Their names belong to the sketch, as an object's do (C7).
- **Its result** is a sketch of every region its curves enclose (Kerf's `MakeRegions`, as the Regions row), construction
  lines, circles and arcs left out. Drawn in XY, placed as other sketches are.
- **Points** (release 0.1.0, B11): a point that isn't construction is part of the result too, as a vertex of its own
  beside the faces, so placing the sketch moves it and a Hole row finds it (the sketch's vertices that end no edge). A
  sketch may be points alone. A point marked `construction` is a helper only. Extruding, revolving, sweeping,
  thickening and lofting take the faces; a sketch with no faces is an error there (Kerf's extrude would give an empty
  solid without a word), and sketch Booleans and Round corners refuse a sketch with points, saying what to do.
- **Loud:** a drawing that can't be read or built names the line; a failed solve is the row's error in Kerf's words
  (conflicting constraints named, how far apart); a solve that isn't finished warns, with the degrees of freedom left
  and what's free; a redundant constraint or a flip warns; so does a dimension row the drawing doesn't use.
  Constraint ids in messages are a dimension's row name, or the kind and a count (`horizontal2`).
- **Export:** the dimension rows as locals, then the same calls on Kerf's `ConstrainedSketch`, solved, and `MakeRegions`
  of the curves that aren't construction (`using Kerf.Sketching` only when a sheet has one). A sketch with points holds
  the solution in a local, then makes a `Sketch` of the faces and a `Vertex` at each point's `GlobalPoint`.
- **Seen in the view** (part 2), when its row is shown: the geometry fixed (the text colour) or free (blue), construction
  lighter, a conflict, or where a failed solve stopped, in red, worth-a-look in amber; a symbol for each constraint
  (H, V, ∥, ⊥, =, T, ◎, M, S, ∈, ⚓; coincident shows as the join itself); dimensions as lines with their values, a
  dimension row's name beside its value, a driven one in brackets. The state (`SketchView`, in State) comes from
  solving the drawing again with the dimension rows' results, which gives the row's own solution bit for bit. The
  viewer knows nothing of sketches (C17): it draws the app's marks (coloured lines) and notes (labels pinned to points).
- **Sketch mode** (part 3): in from the inspector's **Draw in the view** or the palette (the selected sketch, a
  dimension row's sketch, or the nearest above); *proposed* (21 November 2026), also by a double-click on the sketch's
  lines in the view, what was double-clicked selected, or on its row or one of its nodes' rows (C15's table); the camera turns to look straight down; a bar above the view (not over
  it, for the browser) has the tools (Select S, Line L, Rectangle R, Circle C, Arc A, Tangent arc T, Point P), Construction, a hint
  and Finish. The viewer has a drawing plane: clicks on it are points, not picks, and the pointer's point is reported
  as it moves. Every tool edits the drawing's text, one undo step: a line chain joins its lines and carries on from
  its end (the same point twice, or joining a point already there, ends it); a rectangle is four lines, joined,
  horizontal and vertical; a click within 8 pixels of a point joins it (coincident), and a line within 4° of
  horizontal or vertical is made so; Alt refuses both. The preview (hover colour) shows the shape to come, the point
  it would join, and H or V. Selecting hits the solved entities (construction and points too); Shift adds; the
  toolbar beside the selection offers what fits (horizontal, parallel, tangent, equal, on, midpoint, and so on; a
  dimension at what it measures, as a new dimension row d1, d2; construction; fix; delete). A constraint or dimension
  selected in the graph is shown selected, as its symbol or its dimension line, and the toolbar beside what it holds
  offers only delete (pull request #175; selecting one threw before). Esc steps back (the clicks,
  the tool, the selection, then sketch mode); Delete deletes what's selected, never the row. The inspector lists
  every constraint with a × to remove it. Selecting another row leaves sketch mode.
- **Dragging** (part 4), with the select tool: a press on a point (within 8 pixels) grabs it, else on an entity grabs
  its points (a line's ends, a circle's centre, an arc's centre and ends), which move together; a press that doesn't
  move is still a click. Each step solves with Kerf's drag from the last step's solution, the grabbed points as near
  the pointer as the constraints allow and the rest moving as little as it can; what's held doesn't move. The marks
  follow the drag; letting go writes every entity's position into the drawing (to the thousandth of a millimetre), one
  undo step, and the faces are worked out again. The viewer reports the grab (`CanGrab`, `PlaneDragged`,
  `PlaneDropped`) and doesn't orbit meanwhile.

*As built (sketches as nodes, release 0.2.0; owner, 18 November 2026, [sketch-nodes.md](sketch-nodes.md)):* a sketch
(`sketch.constrained`, now called Sketch) keeps its drawing as nodes in one block, with any numbers its dimensions use
(a named dimension is one of its sizes), solved as one, each node given its part of the solution; the drawing's text is now its text form,
written from the nodes and read back into them. The notes above and below describe 0.1's one-node design, where the
drawing was the node's `drawing` argument; they're kept as they were, and sketch-nodes.md says what changed.

*As built (the solve from the nodes, format 4's S1, 20 November 2026):* a sketch is solved from its nodes
(`SketchInput`), in their order, not through its text form; the text form is written from the same reading of the
nodes, and stays what the tools, the command line and the view's marks read and write.

*As built (sketch mode's rough edges, release 0.1.0 B10):*

- **Notes drawn sharp:** a sketch's notes (constraint symbols, dimension values) are drawn as #47 drew the toolbar's
  labels: each pill on whole pixels, its texture's cells exactly its size on screen, the text the app's small size
  (11 px) at medium weight. They were drawn three times too big and shrunk, which left them soft. `NoteLayout`, in the
  viewer, has the sizes, so the app can tell which note is under the pointer.
- **A line's end selected by itself:** with the select tool, a click within 8 pixels of a point (a line's or an arc's
  end, a centre, a point) selects that point (`bottom.end`), as a press there grabs it; further away, the entity. A
  selected point is drawn as a small square in the selection's colour, and is offered what fits points (coincident,
  horizontal, vertical, distance, on, midpoint, fix). Deleting it deletes its entity: taking away only the constraints
  on it would quietly unjoin it, with nothing to see.
- **A tangent arc from a line's end:** the Tangent arc tool (T). The first click must snap to the end of a line or an
  arc (else nothing happens); the second is where the arc ends. The arc leaves along the line (an arc's end: on round
  it), its centre on the square to that direction at the point equidistant from both ends; it's written
  counter-clockwise as Kerf takes arcs, so one turning right runs from its far end back. Added with `coincident` at the
  start and `tangent LINE ARC`, joined at the far end if that snapped; the tool carries on from the far end, as a line
  chain does. A point straight on along the line (within about 0.06°) has no arc, so the click waits. The preview
  shows the arc to come.
- **Faces keeping up with a drag:** each drag step's faces are worked out off the UI thread from that step's solution,
  with the same call the row's result uses (`ConstrainedSketches.Faces`, Kerf's `MakeRegions`), so they're what
  letting go will give; steps that come while one is being worked out are skipped, not queued. They stand in for the
  row's faces until the row is worked out again, and are dropped if that starts first. A step whose curves enclose
  nothing Kerf can make faces of says so on the view's status line, in the error colour, rather than keep showing the
  last faces as if they were right.
- **A dimension's label placed by hand:** with the select tool, a press on a dimension's value (its pill, as drawn;
  before the geometry under it) drags the label, nothing solved; letting go writes `label (dx, dy)` into the
  dimension's line of the drawing, before any value (`length bottom label (0, -8) = width`), one undo step. The offset
  is from the middle of what it measures (a circle's or arc's centre), so the label follows the geometry. The
  dimension line goes with it: along a length or distance, to the label's distance from what it measures, reaching
  along to it past an end; a horizontal or vertical distance at its level; a radius or diameter pointing at it, out to
  it beyond the rim. Drawings from before have no labels and read as they did; `label` followed by anything but a
  bracket is left alone, as it may be an entity's id; a label on what isn't a dimension, or one that isn't an offset,
  is an error naming the line. The C# export leaves labels out: they're the view's, not Kerf's.

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D14, pull request F2): the Sketch's id is **`sketch.drawn`**, as it has been called Sketch since 0.2 (the id was kept
so 0.1's files would open). An arc's dimension is **Arc angle** (`dimension.arc-angle`, written `arc-angle ARC` in a
drawing) and an arc's named value its **`angle`**, since Sweep is the feature. Helix is `curve.helix`, in the
**Curves** category with Regions.

*As built (editing a sketch in the view, the roadmap's phase 2, 20 November 2026; proposed, for the directing session to
settle, and settled on 21 November 2026, by the session directing "Closing the gap", and reported to the owner):* what a
newcomer did in the side panel is done on the drawing. No change to the file or to what a sketch
takes.

- **A dimension typed over where it's drawn.** Double-click a dimension's value, or select it (a click on its value
  selects it) and press Enter, or choose **Change value** on the toolbar beside it (or the palette, which says why where
  no one dimension is selected): a box opens on the value, all of it selected, showing it as the inspector does (a number
  in the unit a bare number typed there gets, that unit beside it; anything else in full; a driven dimension what it
  measures as the app shows a computed value elsewhere, as the measure tool does: millimetres and degrees to four
  places, inches to six, so the solver's noise never shows as a size, and Enter with it unchanged writes nothing). It's typed into a real text box (C15). What's typed is read by the
  inspector's own path (`Typing`, which the inspector now calls too: `Expressions.ParseField` from the dimension, of its
  kind), so a number keeps its unit as typed, a bare length is in the document's unit, and a name or a sum is taken
  where the inspector takes one. Enter keeps it, one undo step; Enter with the text as it opened changes nothing, so a
  driven dimension opened and closed stays driven. Esc, or the focus anywhere else, leaves it as it was (a click on the
  view, which closes it, keeps the bar's "Nothing was changed"; a click on the box itself keeps it open, the caret there). What can't be
  read, or a value the sketch with it would fail with or would hold twice (judged as a constraint is, below: solved
  with it first, the other results standing in as they are), is said in the box, and the sketch is left as it was. A
  value typed into a driven dimension makes it drive, and the bar says so.
- **Sizes typed while drawing.** Once a shape has its first click, a figure typed starts its size, as the app speaks of
  it: a line's **length**, a rectangle's **width** then (Tab) its **height**, a circle's **diameter** (as the Circle
  starter and the palette size one), an arc's **radius**; shown beside the pointer, the preview drawn at that size.
  Enter places it towards the pointer (a line squared as a click would be; a rectangle's corner on the pointer's side,
  its height the pointer's until one is typed; an arc's start, its radius held when its last click comes) and adds the
  dimension that holds each size, its value as typed (read as above), in the same undo step, so what was typed stays
  true; never taken for the same point clicked twice, however small. Esc lets go of the size, then the shape; what can't
  be read, or nothing or less, is said beside the pointer, and a size bigger than the printer's bed (when it's shown),
  else a hundred times what's drawn (or a metre), is warned of there, the maker free to go on.
  *Added* (pick by keys, piece D, 4 December 2026; the owner's ruling in C15): **before a shape's first point**, a figure
  (or a minus) starts its **X**, and Tab its **Y** (a polygon's **Sides** first): Enter places the point exactly there,
  inferring nothing, and the shape is added with `hdistance origin …` and `vdistance origin …` holding it, each value as
  typed (less than nothing is the distance on the side drawn: a plain −20 is written 20, a name or an expression as its
  negative, `−(…)`). **Only a plain 0 lines the point up with the origin** (`vertical origin …` or `horizontal origin
  …`, both by `coincident … origin`); a name or an expression that comes to 0 now is held as a distance of 0, so it
  keeps following what it names. One left empty is the pointer's, unheld. **Typed onto a point already drawn** (or the
  origin, once something holds to it), to within **a millionth of a millimetre** (`SketchCommands.Joined`), the point is
  joined to it with `coincident` in place of the two dimensions, which would hold it twice, and the bar says so ("Joined
  to line1's start"); within a click's reach of one but further off, the dimensions hold it where typed, unjoined, and
  the bar says that too ("Near line1's end, not joined"). The closeness is the solver's, not exact equality: a point
  solved on a slant is never exactly what's typed (10 cos 30° solves to 8.660254037844387, its Y to 4.999999999999999).
  It's safe as the drawing stores thousandths, so no two points it could tell apart are a millionth apart; two points in
  one place, unjoined, look joined and come apart at the first drag (the reviews of piece D). Every tool that draws from a point takes it (a rounded
  rectangle's corner held by its sides, a slot's by its first centre, neither joined), the tangent arc not, as it starts
  from a curve's end. **A line's Angle** follows its Length (Tab), degrees counter-clockwise from the X axis, held by
  `angle x-axis line1 = …`. **The sketch's own axes** (draft 37, the directing session's ruling on the review of piece D):
  `x-axis` and `y-axis` name them in the text form wherever a line can be named, as `origin` names its origin, F9b's
  `{"sketch": "x"}` and `{"sketch": "y"}` in the file; the solve is given each as a fixed reference line through the
  origin, only where something names it, as a model edge is (so Kerf is unchanged); they are never drawn, snapped to,
  selected or grabbed (`SketchGeometry.Drawn`), and are said "the sketch's X axis" and "Y axis". *Later, not built*: a
  click squared horizontal or vertical, and a pattern's direction, could hold to the same axes.
- **Inference while drawing and dragging.** A click snaps, in this order, to a point within 8 pixels (joined:
  coincident), a line's or an arc's middle (`midpoint`), the sketch's own origin with no point there
  (`coincident … origin`, C20; `fix … at (0, 0)` before F11's review), or the nearest point along a line, circle or arc
  (`on`); a line drawn is made horizontal or vertical within 4° as before, else
  perpendicular, parallel or tangent (within 4°) to the line or arc whose end it starts from, else perpendicular or
  parallel to the nearest line within 40 pixels of its end. Each inferred constraint is judged before it's offered, in
  that order (the joins, then the direction), as inferred (`SketchCommands.Judge`, below): **what Swarf infers is only
  ever added as it is, and only where it leaves no warning behind.** One that would make a solved sketch fail, that is
  wholly or partly redundant, that would leave any other warning Kerf didn't give before, or where Kerf can't count the
  freedoms for certain (below), is neither shown nor added (`SketchCommands.Admitted`, asked once a graph and shape, as
  where the pointer is doesn't change the answer); nothing is ever substituted for it, and nothing the maker has is
  taken away for it. The preview shows what the click will add as a note each, a symbol and a word ("● End", "M
  Midpoint", "On", "+ Origin", "⊥ Perpendicular"), and the click adds exactly those. A single point dragged and let go
  where a click would snap is held there the same way, in the move's undo step, never snapping to the points joined to it
  (always where it is), so a polyline's end or a rectangle's corner joins what it's dropped on; where that join isn't
  clean, the point is only moved, and the preview says so before the drop, a few words where the join would be with why
  and what to do ("Moved, not joined: part of it holds already. Choose Coincident to add it"; it would clash; it would
  leave a warning; Kerf can't be sure here), nothing where the join already holds. So a click or a drop adds exactly what
  its preview showed. **Alt** held infers nothing.
- **Every constraint from the canvas.** One table (`SketchCommands.Relations`) holds every constraint and dimension
  Kerf's solver supports that a drawing can say (an ellipse's radii among them, since 22 November 2026), each with
  every selection Kerf's equations.md gives it (a test lists them itself, kind by kind and selection by selection), its
  name and the symbol the view marks it with (`SketchView.Symbols`: each in the app's typeface, the only one the browser
  has, or drawn by the viewer as lines, C17: ◎, ∈, ⚓ and ⌀, which Inter hasn't got and the browser drew as empty boxes,
  are ○, On, Fix and Ø, and ⊥ and ∥ are drawn; a test keeps every symbol drawable, the measure tool's too); the toolbar
  beside the selection offers each that fits, as its symbol and its name, and the palette lists them all while a sketch
  is drawn ("Constrain: Parallel", "Dimension: Arc angle"), by name, which is their keyboard route. Added by this:
  symmetric (two points about a line or a point), the horizontal and vertical distances, the distance between two lines,
  On within its ends, the arc angle, a midpoint on an arc. One that doesn't fit what's selected says what it needs.
  **Distance between two lines** is offered only between lines parallel within the solver's tolerance (each one's far
  end within `ConstrainedSketch.Tolerance` of the other's line, measured from its start), as Kerf's Distance(L₁, L₂) is
  L₁'s start from L₂'s infinite line, which between lines that aren't parallel depends on which was picked first and is
  no gap a maker would know; for lines that aren't, it says they must be and how (choose Parallel, or dimension from an
  end). Where nothing holds the lines parallel, Parallel is added with it in the same step, and said: a newcomer who
  asks for the gap between parallel lines expects it to stay a gap.
  **How one is judged** (`SketchCommands.Judge`): the sketch is solved with it first; one that would make a solved sketch
  fail, or that is wholly redundant (it takes away no degree of freedom: it already holds), isn't added and says why, in
  the bar above the view with its icon. **What the maker chooses** (a constraint from the toolbar or the palette) that
  takes away a freedom is added even where Kerf calls part of it redundant (Kerf's "partly redundant", told only in its
  message's words, so Swarf tells the two apart by the degrees of freedom). As Kerf would warn of that for as long as the
  sketch has it, a standing warning for doing the natural thing, what isn't redundant of it is added instead where it can
  be said (Collinear on lines that share a point is Parallel, which with that point is in line; the bar says what's so,
  "the lines are joined" or "b.start is already on a"), else a constraint (never a join or a dimension) that it makes
  wholly redundant is taken away in the same step (the On that a Fix on a point on a fixed line now holds), and only
  failing both is it added as it is, Kerf's warning standing, the bar saying so and why (what it repeats is a join or a
  dimension, which is never taken away). **A constraint taken away is named by what it held** ("On: p on l",
  "Horizontal: a"), never by Kerf's id, which is its kind and a count, so the next of its kind takes the id once it's
  gone; and it **waits in the banner** until dismissed (C15), with **Put back**, which writes its line back as it was,
  one undo step, saying whether the sketch then warns of what's held twice, or why it can't (its sketch gone, what it
  held changed) or needn't (it's there again). No message in sketch mode names a constraint by an id a change has made
  untrue: refusals quote Kerf of the sketch as it still is, and a partly redundant constraint added quotes Kerf of the
  sketch it's in. **Under uncertainty, nothing clever:** where the solve before, after or on trial carries Kerf's
  `sketching.ambiguous` (curves that only just touch, whose freedoms it counts but can't be sure of), Swarf neither
  substitutes, nor takes away, nor refuses as already holding (nor refuses a dimension's typed value as repeating a size):
  what was chosen is added as chosen, Kerf's warnings standing, said; for inference, nothing is offered; and the bar's
  count says "not certain", with Kerf's words. A clash, which fails the solve outright, is refused whatever Kerf can
  count. A dimension of a size already held is added driven, and said, rather than as a redundant second hold.
- **"N free" is a button.** The bar says how the sketch stands: "2 free" (its tip: "Not fully constrained: 2 degrees of
  freedom left"), "Fully constrained", "Nothing drawn yet" (nothing but points held where they are), or "Not solved"
  with its icon. Clicked, it selects what Kerf says can still move (`SketchSolution.FreeEntities`), drawn still in the
  free style with only its grips for the selection, and draws a double-headed arrow at each point along each coordinate
  Kerf says is free (x across, y up and down, a radius out from its centre), a fixed size on screen, drawn again as the
  camera moves. Kerf gives each free coordinate on its own, not the motions
  they make together, so a point that can only slide along a slanted line shows both arrows; the bar says so. With
  nothing free it says so; not solved, it selects the entities in conflict and says the solver's words; a count Kerf
  made without naming what's free is said as that.
- **The sketch's lines, never told by colour alone**, in either theme: held heavy (3.5 pixels), free light (1.75),
  construction dashed long, the preview dotted, a conflict heaviest (5), worth-a-look heavy and dashed, a dimension's
  lines fine, what's selected heavy with grips at its points. A legend in the view's bottom left, as the problem marks'
  is (C24), has a line for each kind drawn now, its swatch drawn as those lines are, with its words, and while what's
  free is shown, what its arrows mean.

*As built (the sketch tools every rival has, the roadmap's phase 2, 20 November 2026; proposed, for the directing
session to settle, and settled on 21 November 2026, by the session directing "Closing the gap", and reported to the
owner):* no change to the file: every tool makes only entities, constraints and dimensions a drawing already
has, and edits the sketch's nodes directly, one undo step. Each shows what its next click will do in the preview, drawn
from the lines it would add (`SketchCommands.Outline`), and says in the bar what it added.

- **The tools and their keys** (`ModelView.SketchTools`, one table for the bar, the keys and the palette): a tool's
  letter is its first, else one in its name; a second way to draw a shape is its letter with Shift. New: **Centre
  rectangle** (Shift+R), **Three-point arc** (Shift+A), **Fillet** (E), **Mirror** (I), **Trim** (X), **Extend** (D).
  A tool's letter is taken only where the view has the keys and no size is being typed (`ModelView.SketchKey`, with the
  sizes), so `MainView.OnKey` no longer lists them. Every tool is in the palette as **Sketch: Fillet** and so on (other
  programs' words in `PaletteSynonyms`); chosen outside sketch mode, it opens the selected sketch (or the nearest above)
  first, or says there's none. The bar's tools wrap onto a second line in a narrow view; a tool's own choices (a
  polygon's sides, which way round its circle; Mirror's axes) are in its second row.
- **Three-point arc:** start, end, then a point it passes through (Kerf's arcs run counter-clockwise, so the arc is
  written from whichever end makes that so). Three in line, or the end on the start, has no arc: the click waits. With
  its ends placed, a typed **Radius** gives the arc of that size through both ends, the shorter way, bulging to the
  pointer's side, held by a radius dimension; less than half the chord is said, and so is one so large for its ends
  (over about 125 times the chord) that the arc would be all but straight, with the largest that works.
- **Centre rectangle:** the centre, then a corner: the rectangle's four lines as a corner rectangle's, a construction
  point at the centre, and Symmetric of two opposite corners about it, so a width or height dimensioned later keeps it
  centred. Typed width and height as a corner rectangle's (Tab between). Four freedoms, two once the centre snaps.
- **Polygon, any number of sides:** 3 to 64 (`SketchMode.Sides`, kept from one polygon to the next), typed before the
  centre is placed (the size box's **Sides**), stepped with + and −, or set in the bar. Regular, held so by what the
  maker can see and delete: equal sides, corners On a construction circle. **Round the circle** (`Circumscribed`): the
  second click is a side's middle, and a second construction circle, Concentric and Tangent to the first side, is the one
  its sides touch (sides tangent to one circle and equal aren't enough: with an even number of sides they'd lean into a
  rhombus). A typed size is that circle's **Diameter** (across the corners, or the flats). Four freedoms: where, how
  big, which way round. Replaces the six-sided polygon the tool drew.
- **How an editing tool's change is kept** (`SketchCommands.Commit`): its change is written to the nodes (every entity
  first drawn where the solve put it; new entities placed before the first constraint, so every reference is to a node
  above it), then solved as the evaluator will (`SketchCommands.EditRefused`, which tests reach directly). One that
  would leave a solved sketch failing, holding anything twice, with any warning it didn't have, or where Kerf can't
  count the freedoms for certain, is refused, the sketch as it was: an editing tool never leaves the sketch
  over-constrained. So is one whose sketch Swarf couldn't build at all: never kept unjudged. **A refusal is in the
  maker's words:** first what wasn't done and what to do, each constraint named by what it holds (`Tangent: h and
  arc1`), never by Kerf's id; Kerf's own words are its detail (`SketchSaid.Detail`), shown as the bar's tip.
- **What a tool holds between clicks** (what Mirror is to copy, Fillet's corner or first line, a drawing tool's
  clicks, a size typed for the shape, the selection, the dimension being typed over) is checked against the sketch
  whenever the graph changes under it, by undo, redo, a reload or an edit from the inspector or an assistant
  (`SketchCommands.Kept`, from `Commands.Edit`, `Undo`, `Redo` and `Reloaded`): kept where Kerf's id still names the
  same node (a point, where its entity still has that point), else dropped. A tool that loses what it was working on
  starts again, said in the bar ("Fillet started again: line2 is no longer in the sketch"); Mirror left nothing to copy
  goes back to selecting. Nothing in sketch mode asks Kerf for an entity or a point by an id held from an earlier
  sketch without checking it's there (Kerf throws for one it hasn't got).
- **Fillet:** a corner (a point where exactly two drawn lines end: construction lines ending there, such as one a
  fillet kept, are helpers and aren't counted unless nothing else ends there) or two lines clicked; then a radius,
  dragged (as far from the corner as the click, the arc meeting each line that far along) or typed. The arc is joined
  to both lines and Tangent to each, the lines shortened to meet it, its radius held by a dimension. With the lines
  joined at the corner before, the sketch keeps the freedoms it had; two lines that weren't joined are joined through
  the arc, which holds them more. **Nothing is left pointing at the corner that's gone:** what joined the lines there (a
  Coincident of their ends, or an On of one's end on the other, said) is the arc's join now; anything else on either
  corner end (a dimension to it, a fix, a join to a point) moves to a construction point where the lines met, named
  for them (`bottom_right_corner`), On both lines, two that say the same there kept once; and what meant a whole line
  (its Length, Equal to another line, a Midpoint of it, a point On it within its ends, a Fix of it) moves to a
  construction line that is the line as it was (`bottom_as_was`), its far end joined to the line's, its corner end where
  the lines met, which is then the corner point. So a dimension keeps its value and its meaning. What moved is said in
  the banner, each by what it held, until dismissed (`SketchLost.Account`), with Undo the fillet, as the bar's words go
  at the next click. A corner already rounded (clicked where it was, on its arc, or by its two lines) says to change
  that fillet's radius instead. A radius that doesn't fit (the largest is the shorter line's reach times tan of half the
  angle), lines that are parallel, cross, or run on straight, are refused, saying so; so is a corner where other than
  two lines end, in words that read ("three lines end here: a, b and c").
- **Mirror:** what's selected (a line's end stands for its line; nothing selected is refused, saying what to do), about
  a line clicked or the X or Y axis (a fixed construction line drawn along it). Each copy is held Symmetric to its
  original about the line: a point by Symmetric; a line by both ends; a circle by its centre and Equal. An arc's copy
  turns the other way, so it's held by its ends, each Symmetric to the original's other end, and Equal; where Kerf can't
  hold that cleanly (a half circle, whose centre its ends and radius don't place to first order), by its centre and one
  end, its sweep left free, and the bar says so. Dimensions and constraints aren't copied: the copies follow the
  originals. Afterwards the copies are selected, with Select.
- **Trim:** a click on a line, arc or circle takes away the piece between the places it's cut by the others
  (construction included), or between a cut and its end. A line or an arc cut on one side of the piece is shortened; on
  both sides, split, the part beyond a new entity held Collinear (or Concentric and Equal) with it, and Fixed instead
  if the original was fixed whole; what has its meaning at the far end goes with that end to the new part, a tangency
  to a curve that ends there included (Kerf holds it at the shared point: a rounded rectangle's side, a slot's). A circle becomes the arc left, the same node (its name, and all that held the circle:
  none of it was about ends). A curve cut nowhere goes whole. Each new end is joined where it lands: Coincident at
  another's end (an On that held that end on this curve goes, as the join holds it, said), else On. A curve fixed whole
  isn't joined (the fix holds its new ends where they are; a join would hold them twice), said. **What can't be kept is
  taken away and said:** a constraint or dimension on the end that's gone, a Length, an Equal of lines, a Midpoint, an
  Arc angle, a point On within the piece taken away, a Distance between lines measured from a start that moved; what
  refers to the end now the new part's is moved to it. Each
  taken away is named by what it held, its value as written (`Length: h = 40 mm`), never by Kerf's id, in the banner
  until dismissed (`SketchSaid.Lost`, `MainView.ShowLost`), with **Undo the trim**, which undoes it while it's still
  the last change and says so otherwise.
- **Extend:** a line's or an arc's end nearest the click is carried on, along the line or round the circle, to the
  nearest thing it meets, construction lines included (a centreline is a wall like any other), and joined there
  (Coincident at an end, else On). The preview draws the extension to where it will stop and says what it stops at,
  construction or not (`SketchCommands.ExtendStop`). An end something holds, or what depends on where the ends are (a
  Length, an Equal of lines, a Midpoint, an Arc angle, a Fix of it, a Distance between lines measured from the start
  carried on), would be parted from, fight, or quietly move what holds it: refused, naming each by what it holds.
- **What depends on a curve's extent** (Kerf's `sketching/docs/equations.md`), for Trim and Extend: carrying an end
  along its line or round its circle keeps the line or circle, so On (not within), Horizontal, Vertical, Parallel,
  Perpendicular, Collinear, Angle, Tangent (a distance from the line or circle), Symmetric about it, a Distance from a
  point to it, Concentric, Radius and Equal radii hold as they did, and nothing moves. What reads the ends doesn't: a
  constraint on the end itself; Length and Equal lengths (|B − A|); Midpoint ((A + B)/2, or an arc's bisector of its
  ends); Arc angle; a Fix of the whole; a Distance between two lines that aren't parallel, which Kerf measures from the
  first one's start; and a tangency held at a shared end. Extend refuses each; Trim takes each away and says so, or
  (the far end of a split) moves it with its end; an On within the ends still holds when an end is carried on.
- **Not built:** pattern and offset within a sketch. A pattern whose count stays live, or an offset held by one
  dimension, would need a node of their own in the file; without one, a pattern can be held copy by copy (a
  construction line from each point to its copy, Parallel and Equal to one step line whose length is the spacing, an
  arc's end left free as Mirror's half circle is), its count fixed once made. Ellipses and splines need new kinds of
  entity, so new nodes and a new form in the file. *(Built: the next entry; patterns and offsets the one after it.)*

*As built (ellipses and splines, the roadmap's phase 2, 22 November 2026; proposed, for the directing session to settle;
the file's form in `docs/format-4.md`, D11's "as built (ellipses and splines)", draft 17, draft 20 once merged):*

- **Two kinds of geometry and two dimensions:** `geometry.ellipse` (`ellipse ID (centre) (major) MINOR`: its centre,
  the end of its major axis, its minor radius, its minor axis a quarter turn counter-clockwise from its major, as Kerf
  has it; points `ID.center`, `ID.major`; five freedoms) and `geometry.spline` (`spline ID (x, y) (x, y) (x, y) …`: three
  or more control points; points `ID.start`, `ID.p1`, …, `ID.end`, every one a point like any other; two freedoms each);
  `dimension.major-radius` and `dimension.minor-radius` (`major-radius E`, **Major radius**, **Minor radius**). Each is a
  curve like any other: in the profile unless construction, closed (an ellipse, a spline whose ends are joined) a face,
  open (a spline) a path, by the same rule as a line's (`Drawing.LooseOf`). Their named values: an ellipse's `center`,
  `major`, `major_radius`, `minor_radius` and `angle` (its major axis's, from the sketch's X); a spline's control points by
  name.
- **The spline is Kerf's control-point spline** (Kerf.Sketching 0.9.0 has no other: decision 2592 of Kerf's): a clamped
  uniform B-spline, cubic, a quadratic with three points (its degree is its count's, `Drawing.SplineDegree`, never
  stored). It passes through its first and last control points only, and is drawn towards the others, which the view
  shows as its control polygon (`SketchMark.ControlPolygon`, fine and finely dashed, in the legend). **A spline through the
  points clicked isn't built**: in Kerf 0.9.0 a point held On a spline slides along it (its parameter is one more unknown),
  so the curve between the points would be free and the points' places on it would drift, and a fit worked out in Swarf
  once would stop being one at the first drag. Kerf request 33 asks for a point held on a spline at a given parameter,
  which makes the through-points spline a set of ordinary constraints. A spline is tangent at its ends only, by its end
  point (`tangent s.start l.end`), as Kerf takes it.
- **The Ellipse tool** (Shift+C): the centre, one axis's end, then how far the other reaches (its distance from the first
  axis); whichever reaches further is the major, so the major radius is the larger, as its name says. It draws the
  ellipse's two axes as construction lines held through its centre (the major's end on `major`, its middle the centre;
  the minor's middle the centre, Perpendicular to the ellipse, its end On it), adding no freedom and taking none away,
  so their four ends are the ellipse's **quadrant points**, to snap to, join and dimension. Typed: its **Major radius**
  after the centre, then its **Minor radius** (no more than the major, said otherwise), each held by its dimension.
- **The Spline tool** (Shift+L): its control points click by click, finished by Enter, a double-click or a click on the
  last point again, with three or more (fewer is said, the clicks kept); closed by a click on the first point, **smoothly**:
  Kerf's splines are open, and a start joined to its end closes with a corner, so the closed spline runs from the middle
  of the leg from the last point clicked to the first, round, to there again, held there by a construction line along
  that leg (`ID_closing`, its ends joined to the two points, the spline's start its Midpoint, its end joined to its
  start), which holds what it adds: the points clicked keep their freedoms. What's clicked is the view's, held in sketch
  mode until the spline is added in one undo step; the store takes every command meanwhile.
- **Every relation Kerf has for them is offered** (`SketchCommands.Relations`, tested selection by selection): an
  ellipse's major axis is a line for Horizontal, Vertical, Parallel, Perpendicular, Collinear, Angle and Symmetric about
  it; Tangent to a line; Concentric; On; Fix; its radii. Tangent of an ellipse and a circle, an arc or another ellipse is
  offered and, without a point held on both, refused in Kerf's words, as Kerf holds it only there. A spline: On, Fix, and
  Tangent at its end with a line's, an arc's or another spline's end.
- **What sketch mode knows of each kind is in one place** (`SketchGeometry`, in Core: its points by Kerf's names, its kind's
  word, its curve as points along it, the point of it nearest a point, its middle, its box, where two curves cross). The
  view draws, snaps, selects, grabs, finds what's free and boxes sizes by it, and the warnings of curves that cross
  (`Crossings`) find ellipses and splines with it, so a kind added is never left out of a switch that knew lines and arcs.
  So is following (`SketchFollow`): a guess is an entity's points and sizes of any count, and what's left out of the
  judgement a set of their places, where it was four points' bits; nothing it did for lines, circles and arcs changed,
  which the kept files and the soak confirm.
- **The editing tools:** Trim cuts a line, an arc or a circle where an ellipse or a spline crosses it (found on the curves
  themselves), the new end On it; it won't take a piece of an ellipse or a spline that something crosses, saying why (an
  elliptical arc isn't drawn; a spline ends at its end control points), and takes one crossed by nothing whole. Extend
  stops at an ellipse or a spline in the way, joined On it, and won't carry a spline on. Mirror copies a spline point by
  point, Symmetric each, and an ellipse by its centre and its axis's end, its minor radius drawn the same and left free,
  said (Kerf has no Equal for ellipses). Fillet rounds a corner of two lines, and names what else ends there ("a line and
  a spline end here").
- *After the review* (22 November 2026, *proposed*): **a tool's helpers go with their curve.** A construction line a
  tool made for a curve and named for it (`ID_major_axis`, `ID_minor_axis`, `ID_closing`) is the curve's helper while
  every constraint and dimension on it names the curve too; deleting the curve deletes it in the same step, said in the
  bar ("with its helpers …"). One that something else has come to hold (a dimension of an axis, a point joined to its
  end) stays, and the bar says so. A helper deleted alone says what that does (`ID_closing`: the spline still closes,
  with a corner where it began, two freedoms freer; an axis: its two quadrant points go). **A spline that crosses itself**
  (a figure of eight, one winding twice) is said as two curves crossing are (`swarf.sketch-curves-cross`, "s crosses
  itself at …"), as its faces are the areas between the crossings, not the curve drawn. **Enter** with fewer than three
  points says a spline needs three; a click on the first point with fewer than three places none there and says closing
  needs three. **Revolving a free-form side that touches the axis** (an ellipse's, a spline's) is refused,
  `swarf.axis-touched-by-curve`, as Kerf 0.9.0 can't build it (docs/kerf-requests.md, 34), with what works (a hundredth
  of a millimetre off the axis); a line or an arc touching it revolves, as before. **Costs:** what is worked out of each
  solved entity (its run of points, its box, the boxes of runs of eight segments) is kept with the entity, once per solve,
  and crossings try boxes, then runs, then segments.
- **Not built:** the elliptical arc (Kerf has one; nothing draws or trims to it yet), a spline through the points clicked
  (above), and a model edge that is an ellipse (a circle at an angle to the plane): `swarf.model-edge-ellipse` stays,
  saying a model edge can't be an ellipse yet, as following one as the model changes needs a path for an ellipse and a
  stored form for its place.

*As built (pattern and offset within a sketch, live, the roadmap's phase 2, 22 November 2026; proposed, for the directing
session to settle; the file's form in `docs/format-4.md`, D11's "as built (patterns and offsets)", draft 22):*

- **Three nodes of geometry that make geometry**: `geometry.pattern-line` (**Pattern in a line**; text `pattern-line row of
  hole slot count 5 spacing 10 mm [whole] [along bottom] [angle 30°]`), `geometry.pattern-circle` (**Pattern round a
  circle**; `pattern-circle ring of hole count 6 [about c.center] [angle 360°]`) and `geometry.offset` (**Offset**; `offset
  wall of bottom right top left distance 2 mm outside|inside|left|right [round]`), named as the solid operations are (one
  word per idea). Each names what it copies by reference, in order (`geometry`, the new argument form `ArgumentList`, a
  list of references; a pattern or an offset named stands for all it makes, a pattern with what it copies: a grid is a
  line pattern of a line pattern), and holds its **count**, **spacing**, **angle** and **distance** as arguments that take
  what a dimension's value takes (typed with a unit, a Number, a named dimension, a table's figure, an expression), worked
  out before the solve and in its cache key, and its choices by key (`spacing-is` between or whole, `side`, `corners`
  sharp or round). **Count is how many in all**, what it copies the first, as the solid patterns count; 360° (or −360°) is
  all the way round, evenly.
- **Copies are named by where they are**: `row[2]/hole` to Kerf and in the text form (copy 2 of hole, from 1), and
  `row[2].hole` as a path (`sk.row[2].hole.center` from outside the sketch), nested for a pattern of a pattern
  (`grid[1]/row[2]/hole`); an offset's curve `wall/bottom`, a rounded corner `wall/bottom_right`. In the file a constraint
  held to a copy is a path from the pattern by id, its steps the copy's number and what it copies by name, so a rename of
  what it copies rewrites it (`References.Renaming` walks into a pattern). No name in a sketch may hold `/` or a bracket.
  `Commands.Rename` alone refuses such a name by changing nothing, without words; the graph's name box and the
  assistants' rename tool ask `Commands.CheckName` first and refuse it with words, so neither a maker nor an assistant is
  refused silently.
- **Derived, never stored**: Kerf.Sketching 0.9.0 has no constraint that holds an entity as a moved, turned or offset image
  of another (Kerf request 36), so `SketchDerived` (one file, written as it is into exported C#, as `SketchFollow` is)
  solves the sketch without its copies, works each copy and offset curve out from where that solve put what it copies, and
  solves once more with them as Kerf's reference geometry (fixed, counting no freedom, as a model edge is) and whatever is
  held to them. So what is held to a copy (a line tangent to copy 3, a point on the offset) follows it and stays true; **a
  copy can't be dragged from its place: a press on it drags what it stands for** (turned back for a pattern round a
  circle), and the copies, and what is held to them, follow every step of a drag (`SketchDerived.Again`). Nothing derived is
  written in the snapshot, so a count changed leaves nothing remembered of the old copies, and **a count changed solves the
  rest of the sketch no more**: the first solve is of the sketch built without its copies, kept by what it was given.
  *Changed after the review* (22 November 2026, *proposed*): the rounds that solved again until the copies settled
  (`swarf.copies-not-settled`) are gone: they settled only where the copies were already right, and where a copy was
  held to what moves its own original they counted freedoms wrongly with nothing said.
- **One way, honestly** (*proposed*, after the review, 22 November 2026): a constraint or dimension may hold a copy (or an
  offset's curve) only to geometry that can't move what that copy follows. Checked before the second solve
  (`SketchDerived.OneWay`): over the geometry still free after the first solve (what is fully placed, the origin and model
  edges tie nothing), a hold to a copy of P is refused, `swarf.copy-held-to-its-source`, where it names one of P's sources
  (or what steers P: a line it runs along, a point it turns about), where it ties the copy to nothing free of its own while
  P's sources are free, or where what it ties is joined by the sketch's constraints to P's free sources, the copies of
  other patterns standing for their own sources. The words say which constraint, which copy, that a copy follows its
  original and Swarf can't yet solve the two together, and what to do (hold the original itself; change the spacing,
  count, angle or distance; or draw that one by hand), never "conflicting". **The limit, plainly**: you can't yet place a
  row by dimensioning its last copy to the plate's far edge while the first hole is dimensioned from the same plate, nor
  hold a hole symmetric or tangent to its own copy; that is Kerf request 36, and the file needn't change when it comes.
  With the rule, what the sketch says is free is exactly what is: tested by hand on a dozen sketches and by dragging every
  entity of every kept sketch with a pattern or an offset, and the soak's, copies made again at each drag.
- **A copy is real geometry downstream**: in the faces and paths where what it stands for is (`SketchInput.ProfileWith`),
  construction where that is, seen by the crossings' warning, drawn in the view in the style of what it stands for, picked,
  selected and measured; the C# export writes the same two-stage solve.
- **Corners of an offset**: sharp by default (the sides carried on until they meet: a wall round a box keeps square
  corners), rounded on request (an arc of the distance about each corner the offset opens; corners it closes are cut where
  the curves meet, sharp or not). Lines, arcs and one circle offset exactly; an ellipse or a spline is refused (its offset
  is no curve Kerf holds exactly). *After the review:* a piece that shrinks to nothing (a chamfer, a fillet's arc smaller
  than the distance) drops out and its neighbours meet, as a planar offset does: a 40 × 20 rectangle with a 0.71 mm
  chamfer, 2 inside, is 36 × 16; a rounded rectangle offset inside past its corners' radius has sharp corners. The curves
  left keep their names; one held to that dropped out is `swarf.copy-gone`, naming those left. Refused only where the
  whole loop is gone, nothing is left inside it, or it crosses itself. An open chain runs from the free end of whichever
  of its two end curves has the name that comes first, so its left and right don't depend on the order it is listed in.
  *After the second review* (22 November 2026): **an open chain's end piece never drops out**: what would bound its offset
  there is the chain's end point, not a curve, so an end piece left with nothing is `swarf.offset-collapses`, with the most
  that works (a 1 mm piece turning up, 2 mm to its left, is refused, at most 0.999). Rounding, **a corner's arc is a piece
  like any other**: past a feature smaller than the distance (a 1 × 0.5 notch, 2 inside) the notch's sides drop out and its
  corners' arcs are cut where their neighbours meet them, as the sharp offset's lines are. And **every offset is measured
  before it is given** (`SketchDerived.Kept`): each piece, sampled end to end, at the distance from what it offsets, each
  curve left with its piece, and nothing nearer the whole chain than the distance; one that isn't is
  `swarf.offset-too-near`, never given, so no way of making one can quietly come out wrong.
- **Loud**: a count not a whole number from 1 to 1000 (`swarf.whole-number`); a count of 1 warns (`swarf.pattern-one`);
  copies landing on what they copy, every point within a thousandth of a millimetre (the precision a drawing is stored to),
  a spacing or angle of 0 or a turn about its own centre (`swarf.pattern-same`); an angle beyond ±360° (`swarf.pattern-angle`); a
  constraint holding a copy to what moves its own original (`swarf.copy-held-to-its-source`, above); a source
  missing, given twice, or a model edge (`swarf.pattern-source`); a line to run along or a point to turn about not found
  (`swarf.pattern-direction`); an offset of what isn't one chain of lines and arcs, a branch, a gap, the wrong side's word
  (`swarf.offset-chain`); an offset that collapses, crosses itself or would come nearer the chain than its distance
  (`swarf.offset-collapses`, `swarf.offset-crosses`, `swarf.offset-too-near`),
  saying the largest distance that would work, found by halving, to the thousandth below; a constraint held to a copy the
  count no longer makes (`swarf.copy-gone`, naming the pattern whose count leaves it out and which copies there are, in the
  app and in exported code alike), never a retarget; a pattern whose source was deleted (asked first, as any delete others
  depend on; the text form keeps it as `missing:hole`, which can't be read back as geometry); a size that is worked out
  from the sketch's own solve (`swarf.sketch-value`). Each is the node's error and the sketch's.
- **The tools**: Pattern in a line, Pattern round a circle and Offset on sketch mode's bar after the editing tools and in
  the palette (other programs' words in `PaletteSynonyms`), with no letter of their own (every letter of their names is taken);
  Pattern in a line has **Shift+I**, a second way to copy beside Mirror's I, as a command key the maker can change (C15,
  the owner's ruling of 24 November 2026). Chosen with something
  selected, as Mirror is; one click places it (where the first copy goes, made level or upright within 4°; the point to
  turn about; the side, and as far out as the offset is to go), the count and the distance typed first (the size box's
  Count and Distance) or set in the bar's second row with Round corners; a preview first; Esc leaves nothing; one undo step;
  a refusal said in the bar.
- **Not built**: a pattern's or an offset's sizes shown as dimensions in the view and typed over there (they are changed in
  the inspector); copies taking part in the solve (Kerf request 36); an offset of an ellipse or a spline.

*As built (a sketch's Faces from, 23 November 2026, *proposed*; draft 32, `docs/format-4.md` D11's "as built (a
sketch's Faces from)"; for Make editable, C28, and for a sketch drawn by hand alike):*

- **One word:** a Sketch's **Faces from** (`faces`, under More options) is the import's (C28): **Every region**
  (`regions`, the default, as every sketch was: a circle drawn inside a rectangle is a disc and a rectangle with a hole,
  two faces) or **Every closed path** (`paths`, the import's key and meaning: a closed curve inside another is a hole,
  one inside that a face again: the rectangle with a hole is one face, a plate to extrude). The import's Automatic and
  What is filled read the file's fills, which a sketch hasn't, so a sketch doesn't offer them. Named in the inspector by
  its label, as every choice is (C26); no palette command, as no choice of a node has one.
- **The rule** (`SketchFaces.Nested`, one file, compiled into Swarf and written as it is into exported C#; *changed by
  the review*, 23 November 2026, which found the first rule, a ray through each region's sampled point counting crossings
  of the curves' sampled polygons, dropping a plate without a word where a hole's polygon didn't quite close level with
  it, and keeping one half of a rectangle divided by a joined line, by which way the line ran): **decided from the
  sketch's own loops and Kerf's regions, never from rays through sampled points.** The curves that aren't construction
  are put end to end (ends within 10⁻⁶ mm are one point). **Where more than two ends meet at a point, the closed paths
  branch**, and which side is inside means nothing: refused, naming the place (`swarf.sketch-paths-branch`, "3 ends meet
  at (20, 0)"), never a silent half. Where none branches, a run of curves back to where it began is a **loop** (a circle
  or an ellipse is one alone), and a run that ends where no other curve does is an **open path**, counted by nothing (it
  divides what it crosses, as in any sketch). Each loop is made Kerf's face, one that crosses itself refused as having no
  inside (`swarf.sketch-path-crosses-itself`, naming where it starts); each of Kerf's regions of the curves (MakeRegions,
  as before) is kept where a point well inside it (inside it by Kerf's own point-in-face, further from its edges than
  that test blurs: the middle of a large triangle of its mesh, else a point stepped in from an edge's middle, ever
  closer) lies inside an odd number of those faces, by Kerf's own point-in-face. A region is the unit, so nothing hangs
  on where a point sits. A region too thin for any such point is refused, naming where (`swarf.sketch-face-too-thin`),
  never dropped. **Two curves drawn along each other branch** where they end (four ends at a point), so two squares
  side by side, each its own four lines, are refused by Every closed path and are two faces by Every region. *Where it
  differs from the import's Every closed path:* the import cuts outlines that cross each other into pieces and makes
  each a face, warning (`swarf.import-drawing-loops-cross`); here their overlap, inside two loops, is a hole. Make
  editable takes Every region for such a drawing (C28).
- **The rule, as the second review left it** (*changed*, 23 November 2026, *proposed*; it found a plate lost without a
  word where its outline was open by a thousandth, a corner open by 5·10⁻⁷ mm and a bow tie that threw Kerf's and .NET's
  exceptions out of the evaluation, and a plate of 1,600 holes taking 12.5 s against Every region's 0.9 s):
  - **One tolerance for ends that meet: 10⁻⁶ mm** (`SketchFaces.Meets`, the importer's own `DrawingSketch.Closes`, and
    Make editable's joining). The loops are built from the joined points: each curve's ends made exactly the point they
    meet at, so a loop closes exactly. **Kerf's regions** join ends only within its vertices' tolerance (about 2·10⁻⁷ mm
    together), so where the loops joined ends further apart than that, the regions are made again of the curves as
    joined: a corner open by 5·10⁻⁷ mm is closed for the loops and the regions alike, the plate with its hole. Under Every
    region the sketch gives Kerf its curves as solved, where ends held by `coincident` are exactly one point; a gap Kerf
    doesn't close there is left out with Kerf's own warning naming it.
  - **Every face bounded by closed paths alone.** Each region's every edge must lie on a loop; one that lies on an open
    path's curve is refused, naming the place (`swarf.sketch-path-not-closed`). An outline left open by a hair, its ends a
    hundredth of its size apart or less, is refused whether or not Kerf's regions closed it, with the gap: "the one of
    ab, ar, at and al isn't: its ends at (0, 0.0005) are 0.001 mm apart, more than a sketch joins (0.000001 mm)", Try
    "Close it (join the ends, or drag one onto the other), or choose Every region". Never the hole alone as the face.
  - **A path crossing itself** is found before Kerf makes its face (its curves as Kerf's points along them, a grid of
    segments) and refused naming its curves and where (`swarf.sketch-path-crosses-itself`, "x1, x2, x3 and x4 cross
    themselves at (20, 20)").
  - **One boundary:** the whole of `SketchFaces.Nested` is behind it, so whatever Kerf or .NET throws on the way is a coded
    refusal, `swarf.sketch-faces-failed`, saying where ("at the closed path starting at (10, 10)"), its exception's text
    kept as the refusal's detail, never its message. No exception's text reaches a maker.
  - **Branches named:** where more than two ends meet, the curves that end there are named ("3 ends meet at (0, 0): ab,
    al and o end there"), and two curves along each other said so ("ab and d lie along each other, so 4 ends meet at
    (0, 0)", Try "Delete one of the two, or choose Every region").
  - **Cost:** each loop is tried only where its box holds a region's point, and a region's edges are matched to the loops'
    by box first, and a point well inside a region is sought stepped in from its edges before Kerf's mesh of it, which
    for a plate's face with 1,600 holes took 8 s of the 12.5. Measured (`EditableCostTests`, `SWARF_EDITABLE_COST=1`,
    Release, this Mac), a 100 mm plate with holes, Every closed path against Every region: 100 holes 0.05 s against
    0.02 s, 400 holes 0.16 s against 0.13 s, 1,600 holes 1.12 s against 0.81 s (1.4 times).
- **The solver** is untouched: it solves the same curves, constraints and dimensions, and only which regions are faces
  follows. The faces shown while dragging follow the same rule (`ConstrainedSketches.Faces`). **Picking a face to
  extrude** picks among the faces the rule keeps: a hole isn't a face, so it can't be picked or extruded, and an Extrude
  of the sketch makes the plate with its holes. **The sketch's own SVG and DXF export** (C27) writes its faces'
  outlines, a hole's curve once as its face's inner edge, so the file reads back, under the import's Automatic, as the
  same plate (tested). Open curves divide regions as they did, so an open line across a face makes two faces under
  Every region; under Every closed path a face bounded by an open line, its ends held on the outline or not, is refused,
  naming it (`swarf.sketch-path-not-closed`; *changed by the review's fourth round*, where this said "under either
  rule").
- **Letting go of a drag** writes to the thousandth of a millimetre only the values the drag changed (each point and
  size further than 10⁻⁹ mm from where it is drawn), and leaves every other exactly as written, where every value of
  every entity was rounded (*changed by the review*: a hole's radius 4.123456789 had become 4.123 when its centre was
  dragged, and a spline's other control points were rounded too). **Joined points are written as one** (*changed by the
  second review*: a corner dragged and let go was written as its two lines' ends, each rounded on its own, and the faces
  after differed from the preview's): points the solve put within 10⁻⁹ mm of one another are written, where any of them
  moved, to the same thousandth, from the first, so what was joined stays exactly joined and the result is the preview.
  **An arc's centre is worked out from its ends** (*changed by the review's fourth round*: a corner arc's centre, rounded on
  its own, left its ends off its circle, radii 5.5085 and 5.5087, so the arc missed the line joined to it and the result
  was two faces with curves crossing where the preview was one): where anything of an arc moved, its ends are written as
  any point is and its centre, unrounded, on the perpendicular of the chord between them at the distance the solved
  radius puts it, on the solved centre's side. Of the three choices (the centre unrounded as solved, derived from the
  ends, or the arc by its ends and a bulge) this keeps the format and the ends' tidy thousandths, and the ends are what
  other curves share; a centre as solved would still leave rounded ends off its circle, and a bulge is a change of
  format. Both ends are then on its circle to the last bits. An arc whose centre is itself joined to another point
  (held concentric by a coincidence) has that join kept to within the rounding, which its next solve closes.
- **Exported C#** writes a constraint's own words by their place (symmetric's `about`, fix's `at`, on's `within`), never
  by their spelling (*changed by the second review*: `on o.end at`, a point held on a line named `at`, was exported as
  `On("…", "o.end")` with no curve, which doesn't compile).
- **A large sketch drags its curves alone** (*added by the review*, 23 November 2026, *proposed*): past 150 curves
  (`ModelView.LargeSketch`) a drag shows the curves following the pointer and works the faces out when let go, said in
  the view's status line ("This sketch has 1,800 curves: its faces are worked out when you let go"). **A large sketch
  opens without blocking** (*changed by the second review*, which found a 2,000-curve sketch holding the UI thread for
  minutes): a solve's partial results are published together, at most one waiting for the UI thread at a time
  (`AppStore`), where each was published alone and the graph panel rebuilt for each, and a sketch's summary in the graph
  panel (`NodeText.Describe`) is kept for its node, where it was worked out again at every rebuild. Measured
  (`LargeSketchTests`, its report off by default, Release, this Mac): 2,000 curves open and show in about 2.1 s, the UI
  thread busy about 0.6 s of it, its longest hold 0.4 to 0.5 s, the first layout's 0.3 s among it; a guard, on by
  default, holds a 400-curve plate to fewer than 300 publications of its 1,200 nodes (40 failed on a loaded machine). Measured
  (`EditableDragCostTests`, Release, this Mac): a step's solve 3 ms at 90 curves and 16 ms at 1,800 (60 frames a second
  and more); the faces 80 to 100 ms at 90 to 180 curves by Every closed path, 464 ms at 1,800; the grab itself under a
  millisecond, as the view has already solved the sketch to draw it.

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D10 and D12, pull request F9, 20 November 2026):
**one Place, and one frame for a face.** Place on a plane and Place on a face are one **Place** (`sketch.place`): a
sketch and a plane (C10), which may be a standard plane moved along its normal, a plane node, or a flat face. This
replaces the bullet "Planes" above: an offset is a plane's Distance (`XY + 5 mm`), and a face is no longer placed at its
centre, turned as Kerf chooses. **A face's frame** (`Planes.FrameOf`, one function in Core) is the plane Swarf gives Kerf
wherever a face stands for one, never Kerf's `new Plane(face)`: its normal is the face's, out of the solid; its origin
the model's origin dropped onto the plane; on a face nearer flat than upright (|n · Z| ≥ cos 45°, less 1e-9, so a face
at 45°, an ordinary chamfer, is always on this side, whatever its last bit and so whatever the chamfer's size) X is the model's X
dropped onto the plane and Y = n × X, and on any other Y is the model's Z dropped onto the plane and X = Y × n. A box's
top, front and right faces are XY, XZ and YZ moved along their normals; every side face stands upright; resizing or
filleting a face doesn't move its frame, only moving its plane does; there is no knife-edge at a level or upright face,
and the frame changes rule only where a face crosses 45°. **A frame that turns warns:** a selection of one flat face
remembers its frame's X and normal with what it selected when made (`fx`, `fn` in the fingerprint, until F5 gives
`expect` its own form). If the normal has turned by more than 30° (the face flipped over, or tipped), the selector warns
that the face now faces another way; otherwise, if after the old frame is carried onto the new normal by the smallest
turn X has turned by more than 30°, it warns that the frame has turned in its plane; either as any changed selection
does. So **sketches placed on faces land differently** from
before: over the model's origin, not the face's centre, which Plane of a face's `centre` origin gives where wanted.
*(F5, 20 November 2026: the frame's two directions are now `expect`'s `frame`, `{"x": […], "normal": […]}`, with the
same test, C14.)*

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D12 and D13, pull request F10, 20 November 2026): the
bullets **Planes** and **Extrude both ways** above are replaced. Sketches are still drawn about the origin in XY; a
**solid primitive** (Box, Cylinder, Sphere, Cone, Torus, Wedge) **stands on the XY plane, centred over the origin**,
its **Origin** `base`, as a part stands on a printer's bed, or is centred on the origin with Origin `centre`, by
Kerf's own alignment (`Alignment`), which the export writes. Round ones are sized by **diameter**, the size callipers
measure and screws are named by: a Cylinder's and a Sphere's Diameter, a Cone's Diameter (at the bottom, `diameter`)
and Tip diameter (`tip`), a Torus's outside Diameter (`diameter`) and Tube diameter (`tube`), a Helix's Diameter. (F10's
review: the Cone's names were `bottom` and `top`, which were radii before, and the Torus's `ring`, through the tube's
middle, which no calliper measures.) A new Split's plane starts through the middle of the solid, since XY is the bottom
of every part on the bed (C11). A fillet's and a rounded corner's stay
radii, and so do a sketch's circles and arcs, which are where the solver put them (D13). Extrude's Extent is One way or
Symmetric, the whole distance (C22). Move, Rotate, Join, Cut, Intersect and Offset work on sketches as on solids, one
operation each (C11).

**C22. Features join, cut or intersect in their own row.** *Settled* (owner, 16 November 2026; proposed by Claude
the same day). Extrude, Extrude sketch and Revolve take a **Result**: New solid, Join, Cut or Intersect. They also take a
**Target**: the solid to combine with, used only when the result isn't a new solid. Loft, Sweep, Thicken, Mirror and
Pattern take the same choice when they arrive. Union, Cut and their "all" forms stay, for combining any solids.

- **The target is an argument you can see, never a guess.** A new row (from the palette, from picks, or added by an
  assistant) follows its faces or sketch back to a solid, through selectors and sketches placed on a face. If it
  finds one, that solid is the target and the row joins; if not, it stays a new solid for the maker to choose.
  Choosing Join, Cut or Intersect on a row with no target fills one in the same way, in the same undo step.
- **Cut and Intersect go into the material:** against the faces' normals, or the sketch plane's normal (into the
  face the sketch is on), so the distance is a depth. A negative distance goes the other way, and zero is an error.
- **Loud:** the Booleans' checks apply, worded for the feature. A join that doesn't touch its target makes separate
  solids, a cut that removes nothing does nothing, and an intersection can be empty: each is a warning. If the
  combining fails, the error says the feature itself worked.
- **Copies** (mirror and patterns): the target a new row finds is the solid it copies, so it joins it: half a part
  mirrored becomes the whole; a pattern's copies become one part. For holes, Cut with the plate as the target.
- **Files:** a row from before C22 has no result, which means a new solid, as it always did, so no migration is
  needed and the operations' versions are unchanged.
- **Export:** the feature's Kerf call combined with the target's, as the row combines them, by the row's own checks
  (C9, 22 November 2026): `Booleans.Cut(box1, Warned.Kept(Extrude(…, -4.0)).Value, made: "extrusion")` (the keep from 28 November 2026, C10).
- **Holes** (release 0.1.0, B11) always cut, so they have no Result; their solid is filled in the same way, from the
  face their points' sketch is placed on (`Parameter.FilledFromSketch`). Each hole goes into the face of the solid its
  point lies on, along that face's normal, so no direction is chosen: a point off the solid, or on an edge between
  faces, is the row's error, naming the point. Standard sizes (M3 to M8) are in one table, `Holes.Screws`, citing the
  standards; Custom takes them by hand. Sizes that would make another hole than the one asked for (a head no wider
  than the hole, a counterbore as deep as a blind hole, a countersink cone poking out below one) are refused. The
  export writes Kerf's hole calls at `HoleLocations(shape, sketch)`, a helper written into the exported class.

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D14, pull request F2): the Boolean Union is **Join** (`op.join`), one word for adding a shape to another, as Result
already says; and the first solid of Join, Cut, Intersect, Union all and Cut all is its **Target** (`target`), the solid
something is joined to, cut from or intersected with, as a feature's is. Shape stays for what Move, Rotate, Mirror
and the patterns work on. (Union all, Cut all and the sketch Booleans merge into Join, Cut and Intersect with D12.)

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D13, pull request F3b, 20 November 2026): **a new
Join, Cut or Intersect takes the right operands:** the node before as its tool, and the nearest solid above the tool
that isn't on the tool's chain as its target (C7), with Swap in the inspector. It took the node before as its target
and had no tool. (The empty intersection as an error, also D13's, is F10's.)

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D10, pull request F9, 20 November 2026): a new node's
target is followed back to its solid through a **Place**'s plane where that is a face, and through `plane.offset` and
`plane.of-face` (`PlaneArguments.Through`), where it went through Place on a face's face. A hole's points placed on a
face are placed by the face's frame (C20), so a sketch of points drawn about the origin lands over the model's origin.
Revolve's axis is an axis (C10): X, Y or Z through the origin as before, or an edge, a round face or an axis node.

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D12 and D13, pull request F10, 20 November 2026):
**one Extrude, and Booleans of solids or sketches.** Extrude's `profile` is a sketch or faces (Extrude sketch has
gone), and its **Extent** is One way (`distance`) or Symmetric (`symmetric`), where Symmetric goes half the distance
each side, so the solid is the distance long: "Both ways", which went the distance each way as build123d does, has
gone. Join, Cut and Intersect take two solids or two sketches, and the tool may be a list, folded in one at a time,
so Union all, Cut all and the sketch Booleans have gone (C11). **An intersection that leaves nothing is an error**,
`swarf.empty-intersection`, saying what didn't overlap ("The target and the tool don't overlap, so intersecting them
leaves nothing."), for solids, for sketches and for a feature's Intersect alike, where it was a warning with an empty
shape passed on; and so is any Boolean of sketches that leaves nothing, as a cut of solids already was. The bullet
"Loud" above is read with that: an empty intersection is no longer a warning.

*Changed* (owner's decisions on F10's review, 20 November 2026): **what was quiet and wrong after a new Box is loud.** A
solid with no volume is an error from any operation (`swarf.no-volume`; a circle on XY revolved about Z). A Cut or an
Intersect that leaves more solids than the target had warns (`swarf.cut-apart`, `swarf.intersect-apart`), as Join's
`swarf.join-apart` does; so does a Mirror whose copy is the solid itself (`swarf.mirror-same`) and a Split whose plane
misses the solid (`swarf.split-nothing`). Thicken's Both ways is **Each side**, the whole thickness on each side, so
it isn't read as Extrude's Symmetric.

*Settled* (21 November 2026, by the session directing "Closing the gap", and reported to the owner; *proposed* the same
day, fix/small-loud-fixes): **a pattern that adds nothing says so, and a new node works with its defaults or says what
it needs.**

- **A pattern's Count of 1 is a warning,** `swarf.pattern-one` ("A count of 1 makes no copies: the pattern is the
  solid alone."), on both patterns, whatever the Result: the solid alone is still given, combined as the node says,
  since a count driven by a number may be 1 on purpose, but never in silence. So are copies that all land on the
  solid (`swarf.pattern-same`: a round part turned about its own axis, a Step of nothing), as Mirror's
  `swarf.mirror-same` is. A count that isn't whole stays the node's error (`swarf.whole-number`, now "Count must be…",
  the inspector's word, with what to try); below 1 it is refused before the node runs, as any number out of its range
  is ("Count must be at least 1; it is 0."). Repeat's count is not a pattern's: 0 runs its nodes not at all, as a C#
  loop does (C8), and stays as it was. A new pattern after a new Box makes copies that show (a bar three boxes long; a
  star of six), and says nothing. *Changed by the owner's ruling* (24 November 2026, below, "copies that overlap"): the
  bar's boxes touch, and still say nothing; the star's six overlap, and say so, with Meant to overlap to quiet it.
  A copy lands on the solid when the volumes agree and each of its corners is a corner of the solid or on it, to the
  tolerance a point on a face is judged by (`Holes.OnFace`): the volumes alone took three 1 mm pins on a metre-square
  plate for nothing (the branch's review).
- **A new Revolve's axis is its sketch plane's own vertical,** the plane's Y through its origin, always (decided by the
  session directing this work, on the branch's review, 21 November 2026; `Parameter.StartsInSketchPlane`,
  `Planes.OwnVertical`), as a new Split's plane starts through its solid: Z, its default, is square to XY, a new
  sketch's plane, so a Revolve added straight after a Sketch was an error that read like the maker's mistake. Written
  as the maker sees and can change it: a standard axis where it is one (Y on XY, Z on XZ and YZ), else that axis
  through the plane's origin (`axis.through`: Y through (0, 0, 10) mm on a box's top face, Y through (0, 0, 15) mm on
  XY + 15 mm). No other axis is chosen by where the sketch lies. Where the sketch isn't known yet, Z stays; on a plane
  at a slant too, as no axis written in can say its vertical yet (a form of the sketch's own axes, `{"sketch": "y"}`,
  is left room for in the file but not built: a format decision, not taken here), and the revolution then warns,
  `swarf.axis-slant`. **Where the sketch's faces cross the axis, the node says so before Kerf is asked,** for any axis
  in the sketch's plane (`swarf.axis-crosses`: "The sketch crosses the Axis, Y: a shape can only be turned about an
  axis it lies to one side of.", with the axes in its plane that it lies beside, by name), judged on the faces alone,
  never a point or an open curve; touching is fine. **Faces on both sides of the axis, turned more than half a turn,
  sweep through each other** and are an error too (`swarf.axis-both-sides`, the re-review: a full turn gave two coincident
  rings, twice the volume, shown as right); at half a turn or less they sweep apart, and stand. An axis square to the plane stays `swarf.no-volume` ("The Axis,
  Z, is square to the sketch's plane (XY), …"), naming the plane only where it has a name the inspector shows. The
  parameter's default, and so what a file without the argument means, is unchanged; a new node's file holds its axis.
  *Changed* (`docs/format-4.md`, D10's as built, pull request F9b, 21 November 2026; *settled*, decided by the session
  directing the work): **a Revolve turns about its sketch's own vertical, worked out when it runs.** Its Axis may be
  the sketch's vertical, `{"sketch": "y"}`, or its horizontal, `{"sketch": "x"}` (C13): the Y or X of its sketch's
  plane through its origin, whatever plane that is, a slanted one too, and wherever it goes later (the sketch put on
  XZ, or on a face, takes the revolution with it). **It is the Axis's default**, so a Revolve with none, and a new one,
  which is given it written in, turn about the sketch's vertical; nothing is worked out at the add, and the add rule
  above (`Parameter.StartsInSketchPlane`, `Commands.InSketchPlane`, `Planes.OwnVertical`), whose axis stayed behind
  when the sketch moved, is gone, with `swarf.axis-slant`, which only that rule's Z on a slanted plane needed. The
  inspector's Axis list offers **The sketch's vertical** and **The sketch's horizontal** first; a standard axis, an
  `axis.through`, an edge, a round face or an axis node is chosen and written as before, and stays put. The messages
  name the axis in the inspector's words ("The sketch crosses the Axis, the sketch's vertical: …"; "… or choose another
  Axis in the inspector: the sketch's horizontal, which lies in the sketch's plane with the sketch to one side."), the
  sketch's own axes offered first and a standard axis only where it isn't one of them. `swarf.no-volume` (an axis square
  to the plane) can only be a fixed axis's now. *Settled* (the review of F9b, 21 November 2026): **a sketch's plane
  travels with it wherever that is exact.** Regions, Offset, Round corners, and a Boolean of sketches on one plane
  keep it. Place, Move and Rotate carry it, mapped as the sketch's points are. A function's result, a loop's pass, and
  a list's or a group's node pass it on. Only sketches on different planes combined (or regions of curves that are no
  sketch) have none. A Revolve of one about the sketch's vertical is its error, `swarf.no-sketch-plane`, in true words
  for the case, its advice naming the fixed axes that work where the faces lie in one plane, and otherwise saying to
  combine sketches on one plane or revolve each on its own (D10's as built). *Proposed* (the same review): **a fixed
  axis that doesn't lie in the sketch's plane warns,** `swarf.axis-off-plane`, whether it is at a slant to the plane
  or parallel but off it. It says the sketch is swept round a line outside its plane, and to choose the sketch's
  vertical or horizontal if that isn't meant. The sketch's own axes and a fixed axis in the plane say nothing.
- **A Hole's messages use the words on screen and a way that works:** the target (not "the solid"), At, and, for a
  sketch of points off the face, "select the target, click that face in the view and choose Selector node; then select
  the sketch and choose the new Faces node in its Plane list" (followed headlessly by `HoleAdviceUiTests`), not Place,
  which a maker drawing points on a face since F11 needn't meet, nor picking the face with the sketch selected, which
  the view doesn't allow (it shows only the sketch). Where the sketch comes before the target, the advice says so first: move it below the target (Move the node down), as
  a node uses only what is above it (the re-review; the evaluator, which knows the order, puts that in). Where At is a
  point or a list, the advice is to move that point. The Plane hint says the same where no solid is above the sketch.
  The inspector's hint under a Sketch's, a Text's or a Place's Plane says the same way, and Sketch on it for a new
  sketch. Place stays, for a finished sketch put on another plane.

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D11, pull request F11, 20 November 2026): **what a
Sketch takes.** The bullet "Planes" above, already replaced by F9's Place, is replaced again for sketches themselves:

- **A Sketch takes a `plane`** (Plane, XY by default): a standard plane, moved along its normal or not, a plane node, or
  one flat face by a selector, with the face's frame (`Planes.FrameOf`, F9's rule). It is drawn in its own XY, solved
  there, then put on the plane (`BuiltIn.OnPlane`): left exactly as it is on XY itself, so a sketch on XY is the very
  sketch it was. **Read from outside it, its named points are points of the model** (decision a of F11's review): a
  line's `start` and `end`, a circle's or an arc's `center`, a point's `at` (`base.bottom.end`, `sk.c.center`) are where
  they really are, the plane applied (`BuiltIn.OnPlane`), so a pin moved by `@sk.c.center` of a sketch on a side face
  lands on that face; sizes (`base.width`, a length, a radius, an angle) are what they are; inside the sketch its
  geometry's own results, and so its constraints and dimensions, are in its own coordinates. On XY nothing changes. The
  path, the inspector's value beside a box and the tools all read them so; the C# export never could write a path into
  a sketch (Kerf's sketch has no named members) and refuses one, saying so. The plane's warnings (a face's selection
  changed, its frame turned) are the sketch's too; a Text's, written into its plane, are its own once, as any
  operation's are. A plane that isn't one flat face is the sketch's error, and its nodes don't run. A Sketch is a source (no lead, no base: D2 rule 5); its plane is a
  reference like any other, so a step that takes the face's solid's place re-points it (D2 rule 3), and a new
  Extrude's target is followed back through it to the solid (`PlaneArguments.Through`). **Place stays,** for a finished
  sketch put on another plane. **Text takes a plane** too (D12's last row), by the same rule.
- **Every sketch has an origin** (`SketchNodes.Origin`, the name `origin`): the point (0, 0) on its plane, which no node
  is. A constraint holds something to it by naming it (`coincident c.center origin`, `symmetric a b about origin`). **In
  the file it has a form of its own,** `{"sketch": "origin"}` (`SketchFrame`; settled by the review of F11, as it is
  frozen with the format), read strictly; the form leaves room for the sketch's own X and Y axes as `{"sketch": "x"}`
  and `{"sketch": "y"}` (*built by F9b*, 21 November 2026, as an axis of an operation that takes a sketch, C22; never
  inside a sketch, where nothing takes an axis). It is no reference to a node, so nothing that walks
  references (what uses what, a delete, D2 rule 3, a copy) counts it: a sketch holding a circle to its origin isn't
  used by itself, and a copy or a paste carries it as it is. F11's first round wrote it as a reference to the sketch from inside
  it, which every walk counted as a use (a starter was used by itself, and deleting its Extrude no longer said nothing
  used it); that form is refused, saying what it is now. In the solve it is Kerf's reference geometry, a point the
  solve never moves (`ConstrainedSketch.Point(…).Reference("origin")`), given only to a sketch that holds something to
  it, so every other sketch reaches the solver exactly as before. **Nothing in a sketch may be called `origin`:** the
  text form, a rename in the graph or the tools (`Commands.CheckName`) and the reader refuse it, saying it is the
  sketch's own origin, and `SketchNodes.Add` refuses a sketch that has one anyway, or two of one name, as data. No
  constraint is ever given it as Kerf's id. **The starters hold themselves to it,** where each had a point fixed at
  (0, 0): Circle and Polygon by their centre, coincident with it; Rectangle, Slot and Rounded rectangle by their
  construction point `centre`, now coincident with it rather than fixed, so `rectangle1.centre` is still there. Sketch
  mode's click on the origin, and a point let go on it, add `coincident … origin`, where they added
  `fix … at (0, 0)`: one form for one idea.
- **A new Sketch starts empty** (D13), where it held a 40 × 20 rectangle; from the palette it opens in sketch mode,
  which says what to do first, and with one flat face of a solid picked (or **Sketch on it**, offered beside the picks
  only for one flat face) its plane is that face. **An empty sketch is a value**, "an empty sketch", with no error and
  no warning: a sketch with no geometry, constraint or dimension in it (Numbers alone count as nothing drawn). One with
  only construction is still the error it was. What needs faces says it has none; an Extrude of an empty one says it is
  empty and to draw a closed shape in it first.
- **A starter goes where the maker is drawing** (the review of F11): chosen from the palette **while a sketch is open**
  in sketch mode, its shape is drawn into that sketch, on its plane, centred on its origin and sized by its named
  dimensions, exactly as a starter sketch holds it, one undo step (`SketchCommands.Starter`); where the sketch already
  has something of a name the starter uses (`bottom`, `width`), its drawing tool is chosen instead, with the sides
  chosen for a polygon, and that is said. **With one flat face picked**, its sketch is made on that face
  (`Commands.AddStarterOn`). Otherwise it is a sketch of its own on XY, as before. The empty sketch's hint and the
  palette's descriptions say which.
- **Sketch mode on the sketch's plane:** the drawing plane is the sketch's, and entering it, or the plane moving, turns
  the camera to look square at it, against its normal (on XY, straight down, as before; the turntable never rolls, so
  on a face facing down X runs as the frame has it, seen from below). *Changed* (owner, 1 December 2026, the roll ruling in C15):
  looking square at a plane sets the roll to nought, so the sketch is seen in its upright frame first; N again, or
  Alt+Shift+arrows, turns it in 90° steps. Its marks, notes, the size and dimension boxes,
  the toolbar and the arrows of what's free are worked out in the sketch's own XY and put on the plane at the view's
  edge (`ModelView.World`, `Local`); clicks and drags are read back into it. **It keeps the plane it knows**
  (`SketchMode.Frame`, kept on entering and as results come in, `SketchCommands.Frame`) while the results are of an
  older graph, which is so after every edit until they come back, and while the sketch's own solve is in conflict; it
  never guesses XY, and the camera turns only when the plane really changes. **While the plane isn't known at all**
  (sketch mode entered before the model was first worked out), there is no drawing plane, no marks are drawn, a click,
  a typed size's Enter or a grab is held back, and the bar says the model is being worked out. **The sketch's own
  origin is shown** in sketch mode, on its plane: a cross along the sketch's X and Y with the word origin beside it, in
  the viewer's text colour for the theme (the model's origin mark and the grid stay where they are; on a top face that
  mark is under the part). **Leaving sketch mode gives the maker back the view they had** before it turned the camera.
  *Not done here, as D11 leaves it to the roadmap's "Drawing in context":* the rest of the model ghosted behind the
  sketch, or sliced at its plane. Sketch mode still shows the sketch alone. *(F11b shows it, ghosted: below.)*
- **Not built (F11 left it):** references to the model's edges (`geometry.reference`), D11's second bullet, a piece of
  work of its own in format-4.md's table: it adds a node kind and changes nothing stored now. Kerf 0.9.0 projects them
  (`ConstrainedSketch.Project`); what F11 did leaves room for them: the plane is known at the solve, and the reading of
  a sketch's nodes is the one place to add a kind. Until it exists, a sketch on a face is placed from the model's
  origin dropped onto the face, so "a hole 10 mm from the corner" doesn't stay at the corner when the part grows;
  `plane.of-face` with its origin at the face's centre is the remedy meanwhile. *(Built by F11b, below, as model edges.)*

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D11, pull request F11b, 21 November 2026; *proposed*,
for the directing session to settle, but for the decisions marked *decided*, which are the directing session's; the rest
*settled* the same day, by the session directing "Closing the gap", and reported to the owner; the
snapshot replaced the first remedy after the second review, and following step by step, the ends by direction and a
maker never stuck replaced the start and check after the third, all 21 November 2026): **model edges, and the model
behind the sketch.** The two bullets just above that F11 left are built:

- **A model edge** (`geometry.model-edge`, shown "Model edge"; `model-edge edge1` in the drawing; *decided*: the name,
  since "reference" means one node's use of another by id everywhere else, D14) is a node of a sketch holding `of`, a
  selector of exactly one edge of a shape before the sketch (C14, as any selector: by rule or by pick, remembering what
  it selected). The evaluator works the selector out where it is written, so it is owed, paid, checked and remembered as
  any selector is, then brings the edge into the sketch's own coordinates by the sketch's plane (`Plane.ToLocalCoords`,
  by Swarf's frame, D10; on XY written in, as it is) and projects it with Kerf (`ConstrainedSketch.Project`). The
  projection's numbers are given to the solve as reference geometry (`Line`, `Circle` or `Arc`, then
  `ConstrainedSketch.Reference`): fixed, never moved by the solve, counting no freedoms. Its result is a line's, a
  circle's or an arc's named values, so constraints and dimensions use it and its points as any entity's (`distance
  hole.center edge1`, `concentric ring edge1`, `edge1.start`). It isn't part of the faces, has no Construction, and is
  never trimmed, extended or filleted (it cuts and stops what is). **One model edge is one edge** (as built, kept):
  every model edge has one name to hold to, and nothing derived from a selection is stored but where its edge was when
  the sketch was last drawn, which is the drawing's snapshot, kept in step with it (below); a whole outline, an axis,
  a vertex or the model's origin would each be a kind added later, changing nothing stored now.
- ***Decided* (the directing session, after the second review of F11b, replacing the first remedy): the snapshot.**
  The sketch's stored positions and the places of its model edges are **one record: the sketch as it was last drawn,
  solved against the model as it then was**, never written apart. Each model edge stores its place on its own node (a
  line's `start` and `end`, a circle's `center` and `radius`, an arc's `center`, `start` and `end`; optional, never in
  the text form), beside the drawn geometry's positions on theirs: derived data, which no writer may leave out of step.
  **One function writes both** (`SketchNodes.WithPositions`, from one solve; a model edge the solve hasn't got stores
  nothing), and **every edit that writes a stored position goes through one function that brings the whole snapshot up
  to date first** (`SketchCommands.Redrawn`, through `SketchCommands.Snapshot`: every model edge where the model now
  puts it, every geometry's position where the sketch solves to against those), then the edit's change. Its callers:
  sketch mode's edits (`SketchCommands.Edit`: drawing tools, constraints and dimensions, a drop, a label, removing,
  sizes), its editing tools (`Commit`), a starter drawn into a sketch, Model edge (`PickModelEdge`);
  `Commands.SetArgument` on a sketch's geometry (the inspector, and the assistants' `set`); and the assistants'
  `sketch_add`, `sketch_dimension`, `sketch_remove` and a drawing given whole (`SetDrawing`), each after the model is
  worked out (`Settle`), and so their MCP, chat and command-line forms. An edit that writes no stored position (taking a
  node away, a value, a label, construction) is made as it is. A sketch with no model edge has no snapshot to keep in
  step; its edits are as they were. Opening a file writes nothing. **Under every edit, a net** (`SketchCommands.InStep`,
  from `Commands.Edit`): a sketch whose positions an edit wrote some other way (a node of it duplicated, pasted, moved or
  added from the palette) has what the edit changed laid over the snapshot brought up to date, as `Redrawn` would. (Not
  through either: the guide's scenes and pictures, `DocScenes` and the docs tool, which build sketches for pictures, not
  edits of a maker's.)
  - ***Decided* (21 November 2026): a maker is never stuck.** Where the sketch doesn't solve against the model as it now
    is, no edit is refused for it: the snapshot becomes what the maker is shown, the drawing as stored with the model
    edges where they now are, the moment they are editing; the sketch's own error stays until it solves.
  - ***Decided* (21 November 2026): an edit isn't refused because the sketch itself was edited.** A model edge's place
    depends on its selector, its shape and all that shape depends on, and the sketch's plane, not on the sketch's own
    nodes: while none of those has changed since the last evaluation that finished (`AppState.Settled`), its place there
    counts as known (`SketchCommands.Known`), so drawing again at once, with the model being worked out after the first
    edit, goes through. A model edge made since (a pick) is where its stored place says, taken from the shape clicked.
  - **What is still refused, and said**: an edit that writes positions while the model above the sketch is truly still
    being worked out after a change there (`SketchCommands.StillWorkedOut`; the assistants wait for the model first); a
    model edge's stored place typed ("… it isn't typed"); a model edge added with no shape above the sketch; an edit to a
    sketch no longer in the graph. **Every refusal says its true reason where the maker or the assistant sees it**: a
    command that refuses returns the state with `AppState.Refusal`, which the store raises (`AppStore.Refused`, the app's
    message) and drops, and which an assistant's tool replies with, nothing changed; sketch mode's own say it in the bar.
    An assistant's `add` whose node wasn't added never goes on to set or rename the node that was selected (the third
    review found the sketch renamed and set in its place); `duplicate` likewise; and a call of several commands, one of
    which refused, does nothing.
  - ***Decided* (the directing session, after the soak of the shipped models, 21 November 2026): a snapshot not stored
    is owed, and filled, as a selector's memory is** (D11 has it point by point). No shipped file held a model edge's
    place, as only an edit in the app wrote one, so a file written by an assistant, by hand or by Swarf's own tools was
    solved in one go after any change (the kept file's hole, its box made 30 long, at x = −25, outside the plate). A
    sketch with model edges and no place stored for any of them **owes its snapshot** (`Snapshot.Owes`); the evaluator
    reports the snapshot each such sketch's solve gives, written whole by `SketchNodes.WithPositions`
    (`SnapshotResult`, beside `SelectorResult`); and **the graph it is owed by pays it**, by the store's one queue and
    under D6's rules (its own graph's evaluation, which no edit cancels; a debt that can't be paid floats to the first
    shown run in which the sketch solves; patience, another document, abandonment and a failed evaluation alike; a fill
    is no edit and reaches every graph the state holds; a function's body from its root case, C14), every model edge's
    place and every geometry's position together, never one half (`Snapshot.Filled`). Where it differs: the debt is the
    sketch's, by its id and the drawing it held (`Snapshot.Fits`), as a node carries no identity of its own, which
    suffices because every edit that writes a position stores the places and ends the debt; and a copy made before its
    original's fill (the same drawing of the same model edges, their selectors the same `Owed`) takes its original's
    answer, as a selector's copy does (`Snapshot.Copies`). ***Decided* (after the review, 21 November 2026): the fill is
    said, once, where it happens**, as it takes the drawing at its word and nothing stored can tell a file written against
    another model: in the app a message that waits to be read (`AppStore.Noticed`, once for each fill, naming every sketch
    filled, never twice for one sketch; "holes had model edges with no remembered place, …: they are remembered now, where the
    model put them when it was first worked out, with the drawing as it solved there. Look at where what is held to them
    landed …"), never on the node and not dirty; in a tool's, MCP's, the chat's or an editing command's reply a NOTE in
    the same words (`AssistantTools.Noting`), and an edit of a file says what the file gained besides ("NOTE The file now also holds where the model edges of 1 sketch are
    …"). **Where no fill can be made**, a sketch that owes and solves warns, `swarf.model-edges-not-remembered`: never
    nothing, since with nothing stored whether anything has moved can't be known; held back while the answer is on its
    way, so it is seen only where the fill couldn't be made (patience out, the evaluator failed, or no store at all). The
    examples, the kept files and the tests fill both with `Selectors.Filled`, saying nothing; the command line saves the
    fill with an edit and never with a read, which says, in one note, that the places were worked out for its reply and
    are not in the file, and what stores them (corrected after the second review, where a read said both "remembered
    now" and that the file held none).
- ***Decided* (21 November 2026): a line's ends are named by its direction**, in the sketch's own coordinates, never the
  way Kerf's edge runs (which an unrelated change upstream, a fillet, a chamfer, a rebate, a step joined, can turn
  round): where a place is stored, `start` is the end that keeps the line's direction within a quarter turn of its
  stored direction, so a slide of any length, and a turn of a hair, swaps nothing; the geometry's rule (the end with the
  smaller x; where the two differ in x by no more than `ConstrainedSketch.Tolerance`, upright in the sketch, the smaller
  y) decides only where nothing is stored, the moment it is made. An edge can't tell a turn of 30° from one of 150° the
  other way: turned more than 45°, the model edge warns once, `swarf.model-edge-turned-far`, "edge1 has turned a long
  way since the sketch was last drawn (more than 45°), so its ends may have changed places: … so anything held to or
  measured from edge1 may now be at its other end or on its other side" (a line's sides are named by its direction too,
  so after the fifth review it says so, not only what is held to an end), until the sketch is next
  edited; turned exactly a quarter, the rule decides and it warns, `swarf.model-edge-ends-unclear`, "edge1 has turned a
  quarter turn since the sketch was last drawn, so which of its ends is edge1.start can't be told…"; both travel with the
  sketch, and exported code throws. An arc keeps Kerf's counter-clockwise run about the plane's normal; a circle has no
  ends. One piece of code does it, `SketchFollow.Ends`, in the evaluator (`ModelEdges.Project`, given the node's stored
  place) and in the exported helper `SketchModelEdge`. **The limit, recorded** (after the review of following, 21
  November 2026): turned by more than 135° (as named, between 135° and 225°), a direction can't tell the turn from the
  short one the other way (150° from −30°; a half turn from none), so the ends are taken the other way round and the
  turned-far warning doesn't fire. A second witness was looked for and Kerf 0.9.0 has none: an edge's own way round
  (Kerf's projection runs a line as the edge runs in its face, `IsForward`) is the way round the face's loop, fixed by
  the geometry as it now is, not carried with the part (a bar turned 30° and 210° gives the same), and it is remade the
  other way round by ordinary changes (6 of 18 edges in a fillet, a chamfer, a rebate, a step joined and a hole cut).
  Nothing says so but the selector, which warns where it now selects an edge that has moved; asked of Kerf.
- ***Decided* (21 November 2026): the sketch follows its model edges step by step, as it follows a drag**
  (`SketchFollow`, a file compiled into Swarf whose text between two markers is written as it is into exported code, so
  the two run the same code; replacing "one start, one solve, an honest check", whose start corrected kind by kind,
  `SketchSides.Start`, and check against the snapshot, `SketchSides.Flips`, are gone). Kerf keeps the side of a signed
  relation, and chooses among a sketch's answers, by where the solve starts. Where any model edge with a place stored is
  now elsewhere (by more than 10⁻³ mm), each model edge goes from where the snapshot has it to where it now is along a
  straight, steady path (a line's middle straight, its direction the short way, its length evenly; a circle's or arc's
  centre straight, its radius evenly, an arc's ends the short way about it), the sketch solved at each step; the last
  step's answer, every model edge exactly where the model puts it, is the sketch. Where no model edge has a place
  stored, or none has moved, there is one solve, as before model edges, with the values as they now are, and nothing is
  checked.
  - ***Decided* (the directing session, after the fifth review of following, 21 November 2026): the values follow with
    the edges, one change on one path**, replacing a first solve with the model edges where they were and the values as
    they now are, which had no answer for ordinary changes (a rib 10 mm in from the left and right edges with `length =
    L − 20`, the plate made 100 long; a point `on front` within its ends at `L − 10` from front.start). At the start every
    driving dimension has the value the stored drawing gives it, measured as Kerf measures a driven one
    (`SketchSolution.Measure`, after one solve of the drawing as stored, its model edges where they were, every dimension
    driven): distances, horizontal and vertical distances, lengths, radii and diameters never negative, an angle signed in
    (−180°, 180°], an arc's angle in [0°, 360°); so the start is an answer, and no first solve can fail. Each value goes
    evenly to its value now as the edges go to theirs (an angle the short way round), exactly its value now at the end.
    Every kind is measured (an arc's angle measured as nothing or a whole turn, or a drawing that doesn't solve as
    stored, keeps the value now throughout). A driving angle's sense is its value's, which Kerf holds, so the side check
    leaves it out: an angle typed from 30° to −30° as the plate grows goes evenly through 0°, nothing said.
  - ***Decided* (the directing session, after the review of following, and *changed* after the fifth, 21 November
    2026): each step is predicted, then solved, and trusted by how well it was predicted.** The step rule doesn't
    depend on the answers being any length apart (it replaces steps sized by the sketch's smallest length, whose first
    step, up to a quarter of it with nothing to predict from, took the other of two answers closer together than that,
    with nothing said: the hole 20 mm from left.start and 19.99 from left, 0.632 mm above the corner, slid 5, landed on
    the mirror below it). **The first step is tiny, in millimetres, however long the way**: no model edge moves, and no
    value changes, by more than 10⁻⁴ mm, from the drawing, which is an answer; the smallest step follows the length of the
    way (2⁻²⁴ of it, halved until it moves nothing by more than 10⁻⁴ mm, down to 2⁻⁴⁴), so a move of kilometres follows
    in 30 to 40 solves (*corrected* after the check of the fifth round: a fixed 2⁻²⁴ made every move over about 84 m fail
    at once). **Each step after is predicted from the last five answers**: every point and radius carried on along the
    curve through them, which carries a turn on nearly as well as a straight move (the two-edge hole on a 500 m plate
    turned 30°: 92 solves, 154 from four, more than 512 from three). **A step is taken where its answer lies within 0.005
    mm of its prediction and within a sixteenth of how far the step moved things** (the drawing or the model edges,
    whichever moved further), the next twice as long where within an eighth of both. ***Decided* (the directing session,
    after the check of the sixth round): loose geometry is left out of the judgement**: what Kerf's `sketching.ambiguous`
    issues name, by their code and ids, never their words, is neither measured against its prediction nor its signs
    watched, and everything else is judged as strictly as in a sketch with nothing loose (replacing an allowance read out
    of Kerf's words, which switched the trust test off for the whole sketch); where the issues name nothing of the
    maker's, all is judged; where they name all of it, nothing is left to judge, and following warns so when it ends
    (`swarf.sketch-follow-unchecked`). ***Decided* (the directing session, after the soak, 21 November 2026): what is
    free is neither judged nor predicted**: each coordinate Kerf reports free at the last answer
    (`SketchSolution.FreeEntities`, by entity id and coordinate name, `slot.start.y`, `rim.radius`) starts the next step
    where that answer left it, never extrapolated, and isn't measured (the guide's boss picture's free slot line,
    extrapolated through five answers, was flung to y = −1027.8 mm, and now stays at y = 12). ***Decided* (after the
    review, 21 November 2026): moved by the step's own motion of what it is tied to**: the model edges (or other
    references) a constraint names beside it, or the nearest through the maker's other geometry, each edge's one step of
    its known path applied as a rigid move, the mean where several are at the same remove, nothing where none is
    (`SketchFollow.Ties`, `Carried`). So a hole held 10 mm from one slanted edge alone, free along it, follows it on
    ordinary moves (the first build left it 10 mm on the wrong side). Loose geometry is still predicted, as it is held
    and must be carried along (unpredicted, the reviewer's slot ended a centre on the wrong side of its edge), and still
    left out of the judgement. ***Decided* (the same review): a side that changes in a step halves the step**, as a flip
    does, so a side is said changed only at the smallest step, where it truly went across, and in words that say only
    what is known where the thing said to have gone across wasn't followed there (it lay far from where the step started
    it). ***Decided* (the second review): a driven dimension ties nothing, and a reference that doesn't move (the origin,
    an unmoved edge) is never averaged in with one that does** (a driven distance to the origin had halved a hole's
    carry). Known (D11): free geometry tied to two edges whose motions differ is carried by their mean, neither rigid nor
    where one solve leaves it; it is free, said so, and has no right answer.
    Else, or where the solve fails or part of the drawing turns over (Kerf's
    `sketching.flipped`, or a sign Kerf keeps for a flip changed from the step before: an arc's bulge, a corner's turn, a
    line's run under Horizontal or Vertical, Parallel's, Collinear's, Perpendicular's, an end-point tangency's,
    Symmetric's side), it is halved and taken again, down to the smallest step. **What is left**: two answers less than
    0.01 mm apart (`SketchFollow.Distinct`) can't be told apart by following, and nothing says so (asked of Kerf); past
    1,759 km the first step grows, and past 87,960 km following fails at once; a move under 10⁻³ mm is no move. **The
    bound: 512 solves**, kept: a move or growth takes 18 to 40 whatever its length (the two-edge hole moved by (15, −7),
    20; grown tenfold, 24; moved 1 km, 36; 40 entities grown tenfold, 24), a turn of 89° about (500, 300) 49, of a 500 m
    plate by 30° 92, passing through a turn over about 70 to 90 (the arc whose end passes its start, 91). + − × ÷ and √ alone, in a
    fixed order, and Kerf's own measure: the same everywhere and in the export.
  - **A relation's side is checked against nothing but the step before**: a signed relation whose side differs from the
    step before warns, `swarf.sketch-side-changed` (Kerf keeps a driving one's side, so this is a measurement whose
    geometry went across): a point's distance from a line, `hdistance`, `vdistance`, a driven angle's sense, a line's
    tangency's side (a circle's centre from the line), and two circles' tangency, whether outside each other or one
    inside the other and which ("ti is now round rim, where it was drawn inside it: the two came to the same size…");
    driving or driven. It corrects nothing. **It is a net only for the relations it lists**: it has no sign for which of
    a distance between two points' two answers is meant, nor for which crossing a point `on` a circle takes.
  - ***Decided* (the directing session, after the fifth review, 21 November 2026): continuity decides whether there is
    an answer; a sign decides whether to say something**, replacing "a part that still turns over at the smallest step
    doesn't fit as drawn", the sketch's error, which made errors of sketches with one answer all the way (an arc about a
    fixed centre whose sweep passes a half turn as its end follows a line; two lines whose joint passes level with their
    fixed far ends). At the smallest step an answer within 0.005 mm of its prediction is on an unbroken path and is
    taken; where a sign Kerf keeps for a flip turned over there, the sketch warns (`swarf.sketch-follow-flipped`, now a
    warning) once following ends, naming what turned over and how it now lies ("rib now runs the other way from how it
    was drawn, its start, at (2.5, 0), to the right of its end, at (-2.5, 0): its length went through nothing as the
    sketch followed its model edges"). Each of these signs warns when it turns (a line's run, Parallel's, Collinear's,
    Perpendicular's, a corner's turn, an end-point tangency's, Symmetric's), as what it watches is reversed and what is
    held to it may not be where it was meant. ***Decided* (the directing session, after the check of the sixth round):
    every pass through nothing is said, whether or not a sign watches it**: a line whose length went through nothing (its
    run along the curve through three steps coming within a hundredth of its length, or 10⁻³ mm, of nothing; never a
    line that only turned), an arc
    whose centre passed its start, a circle's or arc's radius through nothing, and whatever Kerf's `sketching.degenerate`
    names in a collapse stepped over, each said once as it came out ("rib went through no length as the sketch followed
    its model edges, and now runs the other way, …"), but where a sign's own warning already says the same of it; and a
    line that now runs more than a quarter turn from how it was drawn, though it went through no length, has turned
    round, said against the drawing, not where a sign says so or where it is held to a model edge turned more than 45°
    (*decided* after the check of the seventh round). What loose geometry was left unchecked is named whenever any was. An arc's bulge turns two ways, told apart by the sweep on each side: past a half turn it says
    nothing, as the arc is the same arc, only longer; where its end passes over its start (its sweep through nothing or
    a whole turn) it warns, as a line through no length does ("a now sweeps 36.87°, where it was drawn sweeping 330°: its
    end went past its start, …"). A solve that fails at the smallest step because part of the drawing collapses there
    (`sketching.degenerate`) is stepped over, up to 2¹⁶ smallest steps on, and the far side taken where it is near its
    prediction, so whether such a pass is an error never depends on where the steps land; a collapse at the end of the
    way has no answer. One that turned and turned back says nothing; Kerf's own flip is never dropped because another
    sign also turned; a sign that turns because the maker typed a driving angle's sign past 0° or a half turn is not
    following's news, and says nothing (*corrected* after the check of the fifth round, all 21 November 2026).
  - ***Decided* (the directing session, 21 November 2026): following that isn't finished has no answer.** A solve that
    still fails at the smallest step, an answer there further than 0.005 mm from its prediction (a broken path,
    `swarf.sketch-follow-jumped`, which no case found reaches now that the smallest step follows the length of the way,
    kept as the net), the bound reached, or a model edge
    now another shape than stored, ends following, and the sketch's result is **its error**, never the rest solved in
    one go and shown with warnings (which put a hole 10 mm right of an edge 10 mm left of it, outside the plate): "the
    sketch couldn't follow its model edges to where they now are: it had no answer when left had gone 12 mm of the 110
    mm it has moved" (`swarf.sketch-not-followed`; "as soon as … began to move" only where the very first smallest step
    failed), naming what it was following and, where Kerf's solve stopped, what Kerf names, Kerf's words the detail; what
    to do, "Open the sketch and draw, add or delete something, or type a value: that edit solves it afresh, in one go,
    against the model as it now is … Then look at where everything landed" (only what works there: a drag is refused in
    such a sketch, and the refused drag's words point the same way). **The sketch's own error is its own**: where the
    drawing doesn't solve as stored, or following fails and the sketch, solved in one go, has no answer where its edges
    now are either with Kerf naming no model edge that moved, the result is Kerf's error, not "couldn't follow". What the failure carries, for the view to show as failed, is the drawing as stored
    solved in one go with its model edges where they now are, which is what an edit stores. **A maker is still never
    stuck**: an edit goes through, storing the drawing as stored beside the model edges where they now are; that edit is
    the moment the sketch is solved afresh, in one go, from a drawing made against another model, so **it says so,
    once** (`Told.Afresh`, the app's message and the assistant's reply: "holes has been solved afresh against the model
    as it now is, in one go, …: look"). In such a sketch a press is a grab that moves nothing, and letting go says why
    (`SketchCommands.NotDragged`).
  - ***Decided* (21 November 2026): one follow for one change.** The evaluation, the view's solve (`SketchMarks`) and an
    edit's snapshot (`SketchCommands.Snapshot`, and `SketchCommands.Afresh`) don't each follow the same sketch to the
    same place: `SketchInput` keeps the last few follows, keyed by the whole of what following is given (the sketch as
    built, entities and constraints compared by Kerf's records' equality, every number to the bit, and every model edge's
    stored place), so an answer kept can't be stale: any change to what it reads is another key (the values' starts are
    measured on the drawing, which the key holds, so it needs nothing more).
  - *Known, and Kerf's:* a distance of zero from a line gives a point no side to keep; set to 5 mm later, Kerf may take
    either side (D11's note), asked of Kerf. *Known, and every sketch's:* a profile that crosses itself or turns inside
    out as it follows gives odd faces, as a one-shot solve of it does too (D11's note).
- **It is loud** (codes in D17's way): a selector of more or fewer than one edge (`swarf.model-edge-not-one-edge`, the
  edges marked); an edge running straight towards the plane (`swarf.model-edge-end-on`); a circle at an angle or
  edge-on (`swarf.model-edge-ellipse`); a curve Kerf can't project (`swarf.model-edge-unprojectable`); no rule
  (`swarf.model-edge-no-edge`); and whatever the selector says (selects nothing, its shape deleted). ***Decided:*** where
  something in the sketch is held to it, that is its error and the sketch's ("edge3: …. hole is held to it."); where
  nothing is, it is a warning on it, travelling with the sketch, and the sketch is worked out without it (so a rim of a
  hole since taken out stops nothing). A selector that now selects another edge warns (`swarf.selection-changed`) **once,
  at the model edge**: the warning travels with the sketch and with every node made from it (`Notice.RaisedAt`; the
  evaluator carries it on), and the problems list says it once, at the model edge, with what carries it folded under
  it ("2 nodes made with it carry this", C24), whether the sketch holds only model edges, its solve fails, or it solves.
  A sketch of model edges alone is empty. The text form keeps a model edge by name and can't make one; an assistant adds
  one with `add geometry.model-edge` into the sketch, `of=edges(…)`; added from the palette with nothing above the
  sketch to take an edge of, none is made.
- **The model behind the sketch** (`SketchCommands.Behind`, `ViewOptions.ModelBehindSketch`): in sketch mode the view
  shows, ghosted (C17's ghosts), the solid the sketch's plane is a face of, the solids its model edges are of, or, with
  neither, the nearest solid above the sketch. **See-through, not cut at the plane**: a sketch is most often on a face
  of the part, with nothing in front of it but what stands above the face (a boss), whose edges the maker may want. It
  is **drawn under the sketch** (C17's `Underlay`): first, ghosted or solid, then the depth cleared, so the sketch's
  own faces, marks and notes are always drawn over it, in both states, nothing depending on two surfaces at one depth,
  and a sketch on a bottom face seen from above, or a face seen from behind, is still seen. The bar's **Model** hides it
  and shows it again.
- **Model edge (N)**, a tool on the bar, in the palette (Sketch: Model edge, with project, project edge, convert
  entities, use, use edge, external geometry, include and reference as other programs' words) and on the keys page. N
  is kept: every letter of the name is taken (M pins a measurement; O, D, E, L and G are tools). With it chosen, the
  model behind is drawn solid, ghosts being never picked, and there is no drawing plane, so a click is a pick, through
  the sketch's own faces to the model (the nearest hit on it, an edge before a face). A click on an edge makes a model
  edge of it, named `edge1`, `edge2`, by the simplest rule that selects it alone (by number only where none does: the
  bar says so, with the warning that carries, as the picks panel does), remembered at once, put before the sketch's first
  constraint, one undo step, selected, and said. ***Decided:*** a click on a face takes **the edges round its outside
  only** (a hole's rim is taken by clicking it), those the sketch can hold, the rest left out and said. A click on
  anything else says what to click.
- **Drawn as what it is**: in long dashes in a violet no other line of the sketch has, and named in the legend ("Model
  edge: an edge of the model, held where the model puts it"), never by colour alone.
- **Drawing tools snap and infer to model edges** as to anything drawn: a circle drawn with its centre on the plate's
  corner is held to that corner (`coincident circle1.center edge1.start`). **A click near an edge of the model that
  isn't a model edge makes none**: Swarf does nothing to a sketch unasked.

*Changed* (`docs/format-4.md`, D14, pull request F11, 20 November 2026): **the primitives' Origin is Align** (`align`,
keys `base` and `centre` as before), since a sketch's origin is a point and one word names one idea. `origin` given to a
Box, Cylinder, Sphere, Cone, Torus or Wedge is refused by the reader and the tools, naming `align`
(`BuiltIn.RenamedParameter`). Plane of a face keeps its **Origin** (`model` or `centre`): where the plane's origin is,
which is where a sketch drawn on it has its origin, the same idea.

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D15 and D18, pull request F12, 20 November 2026): **holes.** A Hole takes **At** (`at`: a sketch's points, a point,
or a list of points; its lead) and **Target** (`target`: the solid to drill, filled from the face its sketch is placed
on; its base), where it took `sketch` and `shape`. These are what Kerf's next hole operations take (the part, and where
each hole starts with its Z out of the part), so the switch to them changes no file. **Its Size is a row of the
document's screw table** (D18), not a table in code (`Holes.Screws` is gone): Swarf's rows are M2 to M12 and #4-40 to
3/8-16, each citing its source; with Custom its numbers are typed. **Fit** chooses a clearance hole or a tapping hole
(the row's tapping drill). **Kerf 0.9.0's hole cuts both ways from its start**, so it can take material away behind
the face it starts on (a through hole into the inside of one arm of a U goes through the other arm; a hole to a depth
also cuts that depth into whatever stands above its face): the node warns, `swarf.hole-cuts-behind`, saying how much it
took and that the next Kerf cuts one way. *Changed* (the review of F12): what is left out is only what lies under the
start face's own surface inside the hole's mouth (the face's patch there, swept down into the part: the sliver of a
bore's inside that rises above its tangent plane, which is the hole's to cut); everything else behind counts, a
shoulder or flange rising from the very rim of the mouth among it (an earlier rule left out every piece touching the
start plane, and missed those), and material behind two overlapping holes counts once. A row whose figures give away a
slip (a clearance no wider than the tapping hole, a head no wider than the clearance) warns, `swarf.row-figures`.
Swarf's table was checked figure by figure against published tables of what each source names, and a test pins every
figure and source.

*Settled* (21 November 2026, by the session directing "Closing the gap", and reported to the owner, but for the least
shoulder of 1 mm, which stays *proposed* for the owner; *proposed* the same day, fix/operations-after-the-soak, from the
soak of the shipped models): **what was quiet and wrong after a change of size is loud.**

- **A counterbore or a countersink leaves a shoulder for the head.** The seat ends at the counterbore's depth, or where
  the countersink's cone narrows to the hole. Where it reaches the far side of the target, whether the size is a row
  of the table or Custom, the hole through or blind, the node's error is `swarf.hole-size`, as other sizes that make
  another hole than the one asked for are ("The counterbore is 5.4 mm deep, and reaches the far side of the target at
  holes 1 and 2, so it leaves no shoulder for the screw's head to sit on: each would be a plain hole as wide as the
  head, not the one asked for."), with what works: a thicker target (by how much), a shallower Custom counterbore for a
  screw with a lower head, a smaller Size, or Plain for Kind. Less than **1 mm** under the head (*proposed*, for the
  owner; `BuiltIn.LeastShoulder`), anywhere round it, warns, `swarf.hole-shoulder`, as the hole is the one asked for but
  may not hold: a millimetre is four or five layers of a print, and about the least a plastic shoulder takes tightening
  on. Told by probing the target at sixteen points round each hole, half way between the hole and the head, just under
  the seat, half a millimetre and a millimetre under it, only where the seat is over the part: points, not a Boolean.
  The soak found it: the guide's screw holes, with the plate 8 → 4 mm, gave four plain 10 mm holes, said nowhere. Every
  row of Swarf's table, counterbored and countersunk, is tested on plates thin enough for each case.
  - *Changed after the review:* **a head that reaches past the side of the target is its own warning**,
    `swarf.hole-past-side` ("The counterbores of holes 1 to 4 reach past the side of the target: the screw's head, 10 mm
    across, would overhang its edge at each."; move the hole in, at least the head's radius from every edge, a smaller
    Size, or Plain for Kind), told by probing at the head's own radius just under the face the hole starts on, for an
    overhang of 1 mm as of 5; it never tells the maker to thicken the part, and what is under a seat off the part is no
    shoulder's business. (It read as a thin shoulder, and advised the thickness the plate already had.)
  - **A figure a message advises is rounded the way that is always accepted when typed**: a least one up, a most one
    down. (4.25 mm, advised for #4-40's 3.2512 mm counterbore and a millimetre, warned when typed; ten of the table's 36
    rows and kinds did so.) Tested by typing the advised thickness for every row, counterbored and countersunk.
  - *Changed after the re-review:* **everything is judged against the seat, along the hole's own axis, never the plane
    the hole starts on**, as a face that curves or slopes away (a cylinder's side, a dome, a chamfer, an edge's round) is
    no side: past the side said every counterbore on a round part ("… at least 5 mm from every edge of the face", where
    it has none), and a dome's shell thinner than the seat drilled a plain hole through, said only so. The seat is a
    place on the axis at its depth from the start point (a counterbore's floor; where a countersink's cone meets the
    hole). **Past the side**: at an angle where there is material just under the seat on the axis but none at the
    head's own radius (a hair inside it, so a head flush with a side is on the part), the part ends sideways before the
    head does: "… reach past the side of the target: at the counterbore's depth, 5.4 mm, the part ends before the
    screw's head, 10 mm across, does …", with "move the hole away from where the part ends beside it, until the head's
    rim, 5 mm from the hole's centre, is over the part at the counterbore's depth", true of an edge, a corner or a
    pocket. **The shoulder** is judged at every other angle, half way between the hole and the head, at the three depths
    under the seat, wherever the start face is. Where both could be said at one angle, it is past the side if there is
    material under the seat on the axis (the part ends sideways), the shoulder's if there isn't (it ends below).
    *As the rule gives them:* a sound hole on a cylinder (d20 with M3 or M5 counterbored, M3 countersunk; d60 with M5),
    a tube's 5 mm wall with M3, a sphere's top, a tilted plate, round bosses d11 and d10.2 under M5, and an M5 head flush
    with a side say nothing; a dome's 4 mm shell and a tube's 3 mm wall under M5 are the error; M3 on the shell warns
    of a thin shoulder; the part ending under the head (y = 7 or 5.01 on a plate 20 wide, a corner, ribs 6, 7.5, 8 and,
    countersunk, 10 wide; a pocket under the head deeper than the seat) is past the side. **A head whose seat has
    material under it all round is not past the side, even where the surface's edge is rounded or chamfered away above
    it** (a fillet r3 from y = 7 with M5 at y = 4; a 1 mm chamfer from y = 9 with M5 counterbored at y = 4.5 and
    countersunk at y = 3.5), as the head bears on the seat, not on the surface; a pocket 3 mm from the hole's wall,
    beyond the head, is nothing to it.
  - **Figures in a hole's messages are to the hundredth, and a least one is rounded up to it** (one helper,
    `LeastInWords`, for every hole message: "The counterbore is 3.25 mm deep … make the target at least 4.26 mm thick
    there"), which is always accepted when typed and is what a maker would type (*changed after the re-review*, from
    four places beside two).
  - **What the probes can't see** (recorded, *known*): a gap under the seat narrower than the 22.5° between two probes
    at half way, or thinner than the half millimetre between two depths; anything under the seat nearer the hole or
    the head than half way; and the part ending sideways between two of the sixteen probes at the head's radius.
  - **Also known, and left as they are** (the last check of the branch, 21 November 2026): an overhang past the side
    isn't named where an existing bore lies on the hole's axis under the seat, as the axis probe then finds no material,
    so it is said as a thin shoulder, with thickness advice that doesn't fit. On a rod narrower than the head, "move
    the hole" can't be done, and a smaller Size is the remedy, though the advice names moving first. A counterbore that
    breaks into a tube's bore over most of its floor is said as a thin shoulder, not as breaking into the bore.
- **Every way a combining step can do nothing is said once, by its verb's code**, whether the step is a Join, Cut or
  Intersect node, a feature's Result, a Mirror or a pattern, or a Hole; for the whole step, for an item of a list of
  tools (numbered as the list is, from 0), and for some of a pattern's count (numbered as the maker counts them, the
  solid itself the first: "1 of the pattern's 5 cuts nothing: the last, number 5, clear of the target.", with what to
  check, Count and Step, or Count, Angle and Axis). Where the whole did nothing, only the whole says so; where a
  pattern's or a mirror's copies are the solid itself (`swarf.pattern-one`, `swarf.pattern-same`, `swarf.mirror-same`),
  that is said, and not that joining them added nothing.

  *Changed after the review:* **one code, one meaning.** `*-nothing` is a step, or an item or copy of it, that met the
  target and changed nothing (or an empty list); `*-missed` and `swarf.join-apart` are an item or copy that didn't meet
  the target. An item of a list says how it is counted ("Item 1 of the tool (numbered from 0) cut nothing: …"), as
  `swarf.no-item` does; a pattern's copies are counted from 1, said where the numbers don't say it themselves ("(counting
  the solid itself as number 1)"); three or more in a row are a range ("numbers 201 to 400"). **Each solid of each copy is
  judged** where the solid copied is several (a pattern of a pattern: "20 of the 100 solids the pattern's 10 make (10 in
  each) cut nothing …: in numbers 1 to 10, solids 1 and 10 of each"). **A copy that only touches the target doesn't cut
  it**: cut or intersected, a copy with no centre inside the target and within a hair of it is settled by its own
  intersection with the target, paid only then; joined, touching is meeting.

  | What | Code | Is |
  |---|---|---|
  | A cut whose tool doesn't touch the target, so removes nothing; an empty list | `swarf.cut-nothing` | warning |
  | An item of a cut's list, or some of a pattern's count, that doesn't meet (what is left of) the target | `swarf.cut-missed` | warning |
  | A join that adds nothing: the tool, an item, or some of a pattern's count wholly inside the target; an empty list | `swarf.join-nothing` | warning |
  | A join whose tool, item or some of a pattern's count doesn't touch the target | `swarf.join-apart` | warning |
  | An intersection that changes nothing: the tool, or an item, holds all of what is left of the target | `swarf.intersect-nothing` | warning |
  | Some of a pattern's count intersected with the target that share nothing with it, so add nothing to what is kept | `swarf.intersect-missed` | warning |
  | An intersection that leaves nothing, an item of its list clear of the target, or an empty list | `swarf.empty-intersection` | error |
  | A cut that leaves nothing; a join of two empty shapes | `swarf.empty-cut`, `swarf.empty-join` | error |
  | A cut or intersection that leaves the target in more pieces | `swarf.cut-apart`, `swarf.intersect-apart` | warning |
  | A pattern of Count 1; copies that all land on the solid; a mirror that is the solid | `swarf.pattern-one`, `swarf.pattern-same`, `swarf.mirror-same` | warning |
  | A pattern's copies that overlap each other, unless Meant to overlap is on (a path's, 22 November 2026; a row's and a ring's, with how far, the owner's ruling, 24 November 2026) | `swarf.copies-overlap` | warning |
  | Copies joined to the solid they copy that touch neither it nor a copy joined to it (23 November 2026) | `swarf.join-apart` | warning |
  | Some of a pattern's count, cut from the target, that come up through its underside and stop inside it (23 November 2026) | `swarf.cut-blind` | warning |
  | A path too short for the copies; a closed path they come round onto; turning at a corner; not one path; a spacing of nothing | `swarf.path-too-short`, `swarf.path-wraps`, `swarf.path-corner`, `swarf.pattern-path`, `swarf.path-spacing` | error |

  *Known, and left as they are:* a pattern joined to its own solid whose copies are apart from each other gives several
  solids and says nothing; pins that no longer go through a plate made thicker cut blind holes from below, and say
  nothing, as they still cut. *Changed* (*proposed*, 23 November 2026, `tidy/quiet-cases-and-documents`): both are said.
  **Copies joined to their own solid that stand apart** are `swarf.join-apart`, naming them as the maker counts them
  ("2 of the pattern's 3 don't touch the solid itself or a copy joined to it …: the last 2, numbers 2 and 3, so the result
  is 3 separate solids"), found only where the result has more solids than the solid copied (each piece found in the
  result's solid whose box holds its box, by its distance where several do), with what to do for either meaning: closer
  copies or another Target for one solid, New solid for separate ones, which says nothing, as separate solids are then
  what was asked. Copies that meet the solid only along an edge or at a point are said so ("meet … only along an edge or at a
  point, which doesn't join them"), as "doesn't touch" would be untrue of them. **A blind hole from below** is
  `swarf.cut-blind`, of a pattern's cut only: on the line up through a copy's middle, just under it is outside the target,
  and its top and just over it are inside (a pocket cut from the top, a copy buried inside and a hole through say
  nothing). *Changed* (the review, 23 November 2026): it was raised on a Cut node's tool too, where it fired on ordinary
  work cut from below on purpose (an open-bottomed enclosure, a magnet's recess 3 mm deep, a slot across an underside),
  with no way to quiet it; a Cut node's tool is cut where the maker put it, so says nothing. A pattern's copies are the
  case it was made for (pins that went through a plate since made thicker), and a maker who means pockets has two quiet
  ways, both in the advice: the pattern as a New solid and a Cut after it, or a Hole to a depth. Through, the advice is a
  taller solid copied, or a Hole through, which goes through however thick the target grows. Never of a Hole or a
  feature that cuts, whose depth is meant. Judged along Z only, the way a part stands on the bed. **Overlapping copies of a row or a ring** stayed one
  lump, unwarned, until the owner ruled; they now warn (the owner's ruling, 24 November 2026, below).

  *The owner's ruling* (24 November 2026, `graph/pattern-copies-that-overlap`, draft 33): **a pattern's copies that
  overlap each other warn,** in a line and round a circle as along a path, by the one code, `swarf.copies-overlap`, and
  the one piece of code (`Checks.Overlap`, which the exported code runs too). It replaces the settled line above that a
  new pattern says nothing (a new Pattern round a circle after a new Box, a star of six, now warns).
  - **What is said:** the copies, numbered as the maker counts them, and, for a row or a ring, how far each pair
    overlaps **along the way the copies go**: millimetres along the Direction, degrees round the axis ("The pattern's
    copies overlap each other: numbers 1 and 2, 2 and 3, 3 and 4 by 5 mm along the Direction (counting the solid itself
    as number 1), so they are joined where they meet."). Pairs a different number of steps apart overlap by different
    amounts, said each ("numbers 1 and 2, 2 and 3 by 7 mm; numbers 1 and 3 by 4 mm"). The measure is the depth, not the
    volume: what a maker changes is a spacing, so the depth says by how much. It is the step that stands two neighbours
    apart less how far apart the pair is (round a ring the shorter way, so a part ring's last copy that comes back round
    to the first is measured that way, not as the Angle); a path's copies have no one way, so a path's warning names
    them without a depth, as before. Where that step doesn't stand every pair apart (below), no depth is said, as it
    would measure nothing. Past the deepest two depths, the rest are counted ("and 1680 more pairs by less"), so sixty
    teeth say two groups, not thirty.
  - **The step that stands them apart** (`Checks.Spread.Clear`) is found between a step where neighbours overlap (the
    step given, where they do; else none) and a step where they don't (a row's solid's length along the Direction, its
    box's corners projected; a ring's solid's wedge seen down the axis, its box's corners' angles, while less than half
    a turn; or the step given, where its neighbours clear and only copies further apart meet). The bound itself where
    the copies still overlap a thousandth short of it (a box, a cylinder: one Boolean); else by halving, to a thousandth
    of a millimetre or a degree, rounded up. **Checked before it is given** (`Spread.Stands`, review of 25 November
    2026): the pattern's copies laid out at it, every pair, not only neighbours (a row of the Count at that Spacing; a
    ring of as many as fit all the way round at that turn), since a solid of separate pieces, or one not convex, may
    clear its neighbour and meet a copy further on (three pegs a Spacing of 1.001 mm apart met at the seventh). A pair
    at least the bound apart needs no Boolean; the rest one each per distance, at most 48, beyond which the step isn't
    taken to clear. Where the check fails, the bound is given instead, which stands any two copies that far apart
    apart, said as a bound ("A Spacing of 9 mm or more stands them apart, as the solid is 9 mm long along the
    Direction"); a ring with no bound (a solid across its axis) says no turn is given. Each figure of the Try (a Count
    that fits, the ends of an Angle's range) is checked the same way before it is given, so a figure typed back clears.
    Along a row the step is the least for a convex solid, whose copies overlap for every step short of it, and is said
    as the least: "The least Spacing that stands them apart is 10 mm" (negative for a row run back; first to last, the
    whole row's, or a Count that fits). **Round a ring it is not said to be the least:** turning isn't sliding, and
    about an oblique axis a cube clears its copy at 40.8° while the halving stops at 41.13°, so the Try says "A turn of
    28.0725° between copies stands them apart", then the Count that fits all the way round; for a part ring, an Angle
    from the Count's turns to a turn short of all the way round, (n − 1)·c to 360° − c, so the last copy doesn't come
    back round onto the first, or 360°; or a Count that fits the Angle given; or the solid further from the axis. Where
    only the first copy and the last overlap (twelve over 350°), it says so first. Paid only once the joined volume says
    copies overlap. A solid across its axis, which no turn up to half a turn stands apart, says to move it.
  - **Touching isn't overlapping:** copies that meet face to face, or overlap by no more than a hair (10⁻⁵ mm, or a
    millionth of the smaller's volume), say nothing, as the path's always did.
  - **Every Result warns,** New solid too: a pattern's copies are joined to each other before the Result combines them
    with anything, so as a New solid four overlapping cubes are one 2,500 mm³ solid, not four, which is the surprise the
    warning is for; cut, they cut one slot. Unlike `swarf.join-apart`'s separate solids, which New solid asks for and so
    quiets, overlapping copies are joined in every Result, so New solid is no answer to them.
  - **Meant to overlap** (`overlap`, a yes or no, off by default, tucked under More options as Run the other way is) on
    every pattern, a path's too, says nothing of it; the file holds it only where it is on, so a pattern written before
    it reads as off. The warning's own button, **They're meant to overlap**, under it in the inspector, switches it on,
    as `swarf.no-row`'s Add button sits under its error; the Try names the switch too, for the problems list and the
    assistants. Exported, a row's or a ring's code warns unless the switch is on (a switch given as it is needs no test
    where the code runs).

  *Changed:* an empty list intersected is `swarf.empty-intersection` (it was `swarf.intersect-nothing`, D13's), so that
  each verb has one code for doing nothing. Sketches are judged by area, as before; a join of sketches has no
  `swarf.join-apart`. **How a pattern's copies are told, cheaply,** as every pattern with a target pays it: no copy is
  Booleaned on its own where none did nothing. Cut or intersected, a copy meets the target where its centre (the
  solid's, moved with it, inside the solid) is inside the target, one point's classification, which is every hole in a
  plate; else where its box is clear of the target's, or its distance from the target more than 10⁻⁵ mm, it met
  nothing. Joined, the volume the join added against the copies' own says whether any lies inside the target, and the
  result's solids whether any is apart; only then is each looked at. On a 120 × 120 mm plate with a hundred 3 mm holes
  through it (a pattern of a pattern), the points took 2 to 4 ms where the join and the cut took about 350 ms (16 ms
  of 915 ms the first time); a distance for each would have taken about 70 ms. Judged solid by solid, the same grid on
  a plate 70 wide (20 holes off it) took 5 to 13 ms of a 250 to 750 ms run (36 ms the first time).
- **A changed selection's words say only what is so** (C14, D6). Where what is selected is its remembered element's best
  match but not plainly the nearest, "(another like it is about as near)" is said only where another like it is: within
  twice the selected one's distance of where the remembered one maps to, and its size within a quarter of the
  remembered one's or no further from it than the selected one's (*changed after the review*: a hole of 7 mm beside a
  remembered 6 mm one is like it); and it is named
  ("another like it, through (12, 0, 2.5) mm, is about as near"). Otherwise what changed in the one selected is said
  ("the plane through (0, 0, 18) mm, which has changed since it was through (7, 0, 18) mm: its area is now 530.93 mm²,
  where it was 376.99 mm²": the bracket's boss top, a ring, filled in when its bore was made too short to reach it).
  Whether it warns is unchanged.

*Settled* (21 November 2026, by the session directing "Closing the gap", and reported to the owner, but for the
exception it makes to decision 2 of docs/sketch-nodes.md, a path sketch that crosses itself or looks meant to close now
warning, which stays *proposed* for the owner; *proposed* the same day, fix/sketch-loud-fixes, for the directing session
to settle; changed after its review the same day): **quiet faults around sketches made loud.**

- **Every id in a sketch means one thing** (C7, C20). A constraint, a dimension, a removal, the assistants' tools and a
  model edge find geometry by its id, so every way geometry is added gives an id free among *everything* the sketch
  has, compared ignoring case: **every tool takes its ids from one namer** (`Drawing.Namer`, each id free among the
  text's ids, the sketch's other nodes' names, `Drawing.Taking`, and every id that namer has given): the drawing tools
  (a rectangle's four lines, a polygon's, a slot's), Mirror's copies, Fillet's arc and helpers, Trim's new part, a
  Mirror axis. Before, Shape and Mirror took the first free id and counted on from it into ids the sketch had (line2
  free, line3 taken), so a second rectangle beside a gap drew nothing and said nothing. Lines added by text (the
  assistants' `sketch_add`, a drawing given whole, a starter drawn into an open sketch) are refused beside a `Circle1`
  or a Number of that name; a rename is refused to the name an unnamed node goes by in the drawing (`circle_…`). The
  palette's geometry has no name and goes by its node (`circle_…`), unique by its id; duplicate and paste give a copy
  the next free name, as before. **A shape the sketch won't take is never dropped in silence:** "Nothing was drawn: …"
  says what and why; nor is a join found when a dragged point is let go: the move is kept, and "Moved, but not
  joined: …" says why (21 November 2026). **A file:** the graph accepts two nodes whose names differ only by case (its reader and
  `GraphCheck` refuse neither, and its own lookups find the nearest, ignoring case), so a sketch read from a file does
  too, solving as before, its lookups exact; Swarf itself never makes such a pair, nor renames to one. **Two of exactly
  one name in a sketch are its error** (`swarf.drawing`, at the later node: "Two things in the sketch are called a, so
  what refers to that name could mean either: rename one of them in the graph"), never solved as the later of the two,
  and removing by that name (`SketchCommands.Remove`, `sketch_remove`) removes nothing and says why. That is a
  tightening for sketches only: the graph accepts an exact duplicate outside them, and a file with one in a sketch now
  opens with that sketch in error (docs/format-4.md, D11). No file changes form.
- **Curves that cross where they aren't joined warn** (`swarf.sketch-curves-cross`; `Crossings`). Kerf makes a sketch's
  faces from every bounded area its curves enclose (`MakeRegions`, Fusion's profiles: a curve that divides a region
  makes two faces, two crossing circles three), so curves that cross split the faces there, and a profile dragged
  through itself became the pieces between the crossings, with nothing said. **Where the sketch has faces**, the
  warning names each pair and where they cross (at most four, then how many more), says the faces are the areas the
  curves enclose between the crossings and how many, and what a maker can do: nothing, if those are wanted; move the
  curves apart; make a helper line Construction; or trim away the piece not wanted (Trim, X). No tool splits a curve at
  a crossing, so that isn't offered. **Where every crossing is with an open curve and the faces are as drawn** (two
  short lines crossed at a circle's centre: the faces worked out without the open curves are the same), it says so,
  never that the faces changed, and offers Construction (for two or more, "select each": Construction is offered with one
  thing selected), which, followed, clears it. Kerf's own warning that those open curves enclose nothing
  (`modeling.curves-enclose-nothing`) isn't said beside it, matched by its code and the curves it names, never its words
  (21 November 2026); where Kerf's stands alone (an open line crossing nothing), it carries Swarf's advice: make it
  Construction, or close the outline. **What counts:** two of the
  profile's lines, circles and arcs crossing at a point that is an end of neither, worked out from the solve.
  **Construction doesn't count**, nor do model edges, which are never faces. **Touching doesn't count** here: a
  tangency, or an end lying on another curve, leaves the faces as drawn where there are faces. Curves lying along one
  another (two lines on one line, two arcs on one circle) aren't judged. **A sketch that feeds only Regions still
  warns:** a node's result and what it says depend only on what it is given, never on what uses it (C12), and the
  sketch's own result is what the warning describes. If this proves noisy, the remedy is a choice on the sketch ("its
  curves may cross"), a change to the file, not made here.
- **A sketch with curves and no face where one looks meant says why, in one warning** (`swarf.sketch-no-face`), naming
  each way it fails to close, with its curves and place, and what works for each, each followed to a face in a test:
  curves that cross where neither ends (trim back to the crossing, so the ends meet; or a Regions node after the
  sketch, which takes the areas they enclose: the # of four lines, its square); open ends that nearly meet, closer than
  a fiftieth of the size of the curves themselves (so one arc drawn nearly round counts) (join them: drag one onto the
  other, or Coincident); and **an open end lying on another curve away from its ends**, not held there by an On (a T
  meant to close, or what Trim leaves of a fixed curve, its new ends held where they are, not joined) (trim away the
  piece of that curve past it, or Regions). "If it's a path to sweep along, its own start and finish needn't meet" is
  said only where the ends are one open path's own; where the gap is between two pieces, that a path must join end to
  end too, as a Sweep refuses pieces that don't. Beside crossings, ends that nearly meet aren't listed (a grid's tails a
  millimetre apart would be noise). A path whose ends are far apart and that crosses and rests on nothing says nothing,
  as decision 2 of docs/sketch-nodes.md has it; this changes decision 2's "a path sketch: no warning" for a sketch that
  looks meant to close (proposed there, for the owner).
- **Lengths and places in these messages are in millimetres**, as every message of Swarf's and Kerf's puts a length into
  words (the document's unit is the inspector's and the graph's, not the messages').
- **Cost:** for 200 lines in 50 joined rectangles, 0.6 ms a solve beside 300 ms for the whole sketch (curves passed over
  by a box round each); 12 ms for the worst case measured, 100 lines across 100 (10,000 crossings). The faces without
  the open curves are worked out only where every crossing is with an open curve.
- **A new node's lead after a sketch goes by what the sketch holds** (C7, C11; `Parameter.TakesClosedSketch`). A Sweep
  took the sketch before it as its Path whatever it held, so after a closed profile it said "Sweep needs Sketch". A
  closed shape is a profile, never a path: after a sketch of faces with no open curves (read from the sketch's own
  nodes, as its result is made, so known before it is worked out; for any other sketch, from its result), the new Sweep
  takes it as its Sketch and asks for its Path; after open curves, as its Path, asking for its Sketch, as before. A
  sketch with both stays the Path's. **What a missing input needs says the next step** (`Parameter.WhenMissing`, the
  "needs" error's what to try, in place of "Choose its … in the inspector"): the Sweep's Path ("Draw the path the profile
  follows in a sketch of its own above the Sweep, as lines and arcs that don't close into a shape (or add a Helix), then
  choose it as the Sweep's Path in the inspector") and Sketch, and the Loft's Sections, a List, which a sketch alone isn't
  ("Add a List (under Structure) above the Loft and put the sketches to loft through in its block, in order…"). No other
  operation has two inputs a sketch could fill: Join, Cut and Intersect find their target as C22 says; a Hole's other
  input is a solid.
- **A Hole's size errors use the inspector's labels and say what to change** (`swarf.hole-size`): with Custom, the
  Hole's own (Diameter, Head diameter, Counterbore depth, Depth: "The Head diameter must be more than the Diameter",
  where it said "its diameter"); with a screw size, its row's columns as shown under Size ("M3's Counterbore must be
  more than its Clearance hole", mended there); and each says what to change (Plain for Kind, Through for Ends, the
  Depth, the row's figures, another Size). **A figure a message gives is accepted when typed:** a least figure is
  rounded up when put in words, to the four places shown (the cone of a 6.5 mm countersink at 90° works out as
  3.2500000000000004), and the depths are compared within 1e-9 mm. *Changed* (fix/operations-after-the-soak, after its
  re-review, 21 November 2026): to the hundredth, every figure of the message to the same places, by the one helper
  every hole message uses (above, under "what was quiet and wrong after a change of size").

*Proposed* (phase 3's feature depth, 21 November 2026; `docs/format-4.md`, D13's as built): **how far an Extrude goes,
its taper, a Chamfer's two lengths, and Scale,** each what Kerf 0.9.0 does exactly, and what it can't do refused:

- **Extent** gains **Up to a face** and **Through**; Distance is used only for One way and Symmetric. *Up to a face* is
  exactly the part of the profile's prism between the profile and the chosen face: a prism long enough to pass the face
  is split by the face itself, where the face is (Kerf 0.9.0's split of a solid by a face), and the piece holding the
  profile is kept if the face closed it off, judged by the pieces themselves (the kept piece doesn't reach the prism's
  far end, and holds the whole profile), never by corners. It ends on the face's own surface, flat, slanted or curved,
  and goes whichever way the face is: behind the sketch, the first face into a solid from a sketch on it (a pocket down
  to a void's ceiling, a window through a cup's wall to its inside), or one beyond it, in the middle of a solid. Only the
  chosen face counts, so nothing else is "in the way". Errors: `swarf.up-to-one-face` (not one face),
  `swarf.up-to-not-reached` (the face is nowhere in the profile's way either way, lies along that way rather than
  across it, or is the profile's own plane) and `swarf.up-to-past-the-face` (the face doesn't lie across the whole of
  the profile's path: the profile is wider than the face, or the face crosses the profile itself). It records no
  history of Kerf's (the split's is kept only inside Kerf's own operations), so as a new solid its made-by says it can't
  name what it made; joined or cut, the Boolean's record names it. *Through* is for a cut or an intersection only
  (`swarf.through-needs-a-cut`), judged by the target's own material in line with the profile (within its prism, both
  ways), along the profile's own direction, never by a box: it goes the way that material is, to its far end and 1 mm
  past, worked out each time, so a target made larger later is still cut through. A taper with it is judged over the
  material really in line; the 1 mm past it is shortened where it would close the profile, never refused for it, and a
  refusal advises the taper alone, as Through has no length to type. Where there is material on both sides of the sketch it goes the way the sketch faces, along
  its normal, and warns, `swarf.through-one-side`, saying how deep the other side is and how to cut it (One way) or both
  (Symmetric). None of the target in line is `swarf.through-misses`. Profile faces facing more than one way are
  `swarf.profile-faces-differ`, for Through, Up to a face and a taper. Both ways with two distances is not built: Kerf
  0.9.0's both ways is symmetric, which Symmetric is.
- **Taper**, an angle from -89° to 89°, 0° by default: positive leans the sides in, so the solid narrows away from the
  profile (Kerf's sign, and the draft a moulded boss or a printed one wants; a pocket narrower at the bottom), and holes
  in the profile lean the other way, as a mould's core is drafted. It applies to One way, Symmetric (each half narrowing
  away from the profile) and Through. *Changed after the fourth review* (21 November 2026): **a taper goes only as far
  as the outline keeps its shape.** Kerf's draft carries each side of the outline straight along, so it is right only
  while the outline offset by how far each side has moved (mitred, as Kerf's draft keeps a straight side's corners sharp)
  has the same faces, the same loops in each and the same corners in each loop as the profile, and, leaning out, faces
  that were apart stay apart. Past where a side shrinks to nothing, a gap or a neck closes, or a hole closes or runs
  into an edge, Kerf builds a solid that crosses itself and calls it valid (docs/kerf-requests.md, 32): Swarf can't yet
  taper past that point, and says so. It is a limit of Kerf's draft, not of geometry. Corners are counted, not edges, as
  an offset may cut a circle or a smooth run of arcs into other pieces without changing its shape. Edges and loops lost
  don't come back, so the far end is enough. A round that shrinks to nothing leaves its sides meeting at a corner
  (corners gained), said as "a rounded corner of the profile shrinks to nothing"; a side shrinking or a gap closing
  takes corners away. **A second guard, independent of the first:** the built solid's volume must be the outline's
  offset area integrated along the length, to a part in a hundred thousand, or it is refused ("the tapered solid Kerf
  built isn't the one the profile describes"). *Changed after the fifth review* (22 November 2026): the guard knows its
  own error. Where no arc meets a corner the area is exactly a quadratic, its slope at the start the profile's length
  round its loops and its far end the first rule's own offset, so it is integrated exactly with no offset more. Where
  an arc meets a corner (a lens, a half disc) the corner moves along a curve: Simpson's rule on two, four and then
  eight pieces, each compared with the last to know its error, until the error is a tenth of the tolerance; a mismatch
  then is a refusal. Past that bound Swarf can't call Kerf's solid wrong: within the estimate's own error it is
  accepted, and beyond it accepted with the warning `swarf.taper-unchecked`, saying the taper couldn't be checked
  closely enough, never refused in untrue words and never silent. It applies where Kerf drafts the sides (lines and
  arcs); a side of any other curve Kerf lofts to the offset copy, whose volume isn't that integral. *Changed*
  (fix/taper-words-and-chosen-by-words, 22 November 2026; *proposed*): where the outline can't be offset there is
  nothing to integrate, and the taper Kerf built is accepted with `swarf.taper-unchecked`, saying the profile can't be
  offset so there is nothing to compare its volume with, where before it was accepted saying nothing (the letters X and
  x of Liberation Sans, lines only, tapered 1° over 1 mm: Kerf drafts them, and its planar offset of them fails); the
  same where a lofted profile can be offset at the far end but not part of the way along. *Changed again*
  (fix/follow-ups-after-the-phase-3-reviews, 22 November 2026; *proposed*): **a profile of straight sides is offset by
  Swarf itself** where Kerf can't offset it even a hair (`FeatureDepth.Straight`): each corner's mitred point moves
  straight, so each side's length is linear in how far the sides have moved (none may reach nothing) and the area is
  A + P·d + K·d², K the sum of the tangent of half the turn at each corner (less than nothing where it turns away);
  no two sides that share no corner may meet, tried at each quarter of the way. So the first rule and the second guard
  both apply, and the advice too: the letters X and x tapered 0.5°, 1° or 3° over 1 mm are checked and accepted with
  nothing to warn of (X at 1°: 12.773235261700963 mm³ by the formula, Kerf's 12.773235261700968), and the X at 30°
  over 1 mm is refused as part of the profile closing 0.58 mm along, advising 18.63°, where it was refused as Kerf
  couldn't build it with nothing to advise. `swarf.taper-unchecked` stays only where neither Kerf's offset nor this
  can be made. *Changed* (ellipses and
  splines, after their review, 22 November 2026; *proposed*): **the guard applies to lofted sides too**, wherever the
  outline can be offset all the way along, by the adaptive rule above (its own error known, `swarf.taper-unchecked`
  past it): the loft of a free-form side is inexact where it meets another side at a corner (a spline arch over its
  floor: Kerf's 1421.579 mm³ against 1422.513 at 20° over 4 mm; the letter C), which is refused, saying the loft is
  inexact, that rounding the corner removes the cause and that a smaller taper or a shorter Distance comes nearer
  (docs/kerf-requests.md, 31). Where the curve runs smoothly on it is often exact (an ellipse, the Spline tool's round
  closed spline, the letter O, each within a part in 10⁵ of Steiner's figure), *corrected* (22 November 2026) **but not
  always**: a stretched smooth closed spline (control points at (±20, ±5), 10° over 4 mm: Kerf's 928.877 mm³ against
  928.893) and an eight-point blob, badly (Kerf's 82.707 mm³ where the outline drawn in holds about 1714: docs/kerf-requests.md, 31) are refused too, and, as no free-form side meets another at a corner, the refusal blames none:
  it says Kerf's loft of the profile isn't exact here, and advises a smaller taper, a shorter Distance or a straight
  extrusion. Which words is chosen by the profile (a corner with a free-form side beside it), never by the message. The
  letter D's curves meet its upright with no corner Kerf's edges show, so it is refused in the second words. **The two
  volumes a refusal or a warning compares** are given to a thousandth of a mm³, or to as many more places as tell them
  apart (the letter C at 1°: 13.4752 against 13.4746, where both read 13.475 before). Lines-and-arcs profiles are judged exactly as before. **Through** is built over the
  material in line and up to 1 mm past it, the extra halved in the plane (up to 40 times, or none) as far as the
  profile keeps its shape, and its advised taper is confirmed at the very length it would be built. **The built solid** must also
  be whole, valid, the distance long, its solids neither overlapping nor touching (boxes first, then exactly), and its
  far end's loops crossing neither themselves nor each other. **A refusal's figures** (how far along, the most taper,
  the longest Distance) are searched on the outline in the plane alone, never by building: where loops move towards each
  other the half-gap between them is tried first, else the length is halved, at most 40 times. Each advised figure is
  rounded down and confirmed by one build; one not confirmed is left out, never searched again; so a refusal builds the
  profile at most three times (`FeatureDepth.MostBuilds`). Where only the built solid could judge, what is true is said
  without figures. The figures are the Distance as the maker types it (Symmetric's whole length, both sides), and for
  Through, where no length is typed, the taper alone. Faces are named by which they are from the left, their area to a
  hundredth and where they are, and one sharing another's centre as the face inside it; no figure reads "-0". **Where
  Kerf can't build the taper at all,** however slight, it is `swarf.taper-not-built`, naming the faces it can't (counted
  from the left, as text reads), and advising a straight extrusion or a profile of lines and arcs, which Kerf drafts
  rather than lofts (*corrected*, 22 November 2026: it said Kerf drafts a sketch's ellipses and splines, which it
  lofts): Kerf 0.9.0 drafts sides that are lines and arcs, and lofts any other to a mitred offset copy, which fails for many of a font's letters (A, B, G, M, N, Q, R, S and
  W of Liberation Sans leaning in; docs/kerf-requests.md, 31). With Up to a face a taper is `swarf.taper-up-to-face`, as
  Kerf extrudes up to a face only straight. Kerf records nothing for a tapered extrusion, so the made-by step says it
  can't name what one made as a new solid. *Changed* (*proposed*, 26 November 2026, `kerf/offline-6`, Kerf
  0.10.0-offline.6, its decisions 3208 to 3215): **Kerf rules a taper's sides exactly** where it used to loft them (an
  arc's side a cone, a free-form edge's a ruled surface to its own offset), and lofts only where it can't rule a wire,
  saying why; so the arch, the ellipse, closed splines and the letters O, o, 0, C, D, t and P, warned or refused before,
  are built clean at the taper's volume, which Swarf's guard checks as before. The words say how Kerf builds the sides:
  it drafts or rules them, "lofted them" only where it couldn't, and a refusal by volume blames a loft only where Kerf
  lofted (it warned of one, or, one way, kept no record: it keeps a record of a one-way taper it drafted or ruled, and of
  none made both ways). A wire of one closed edge has its side in two faces. **Which face a taper diagnostic is of is
  Kerf's value `face`** (its index among those given): the per-face trial calls that told it before are gone (the
  judge of a warned profile of two or three faces costs about 0.6 of what it did), and only solids that meet are still
  told apart by tapering each face in its own call. Where Kerf's own offset of the outline is only near its distance
  (`offset.approximate`), the guard has no exact area to integrate and says the taper was unchecked
  (`swarf.taper-unchecked`), and Kerf's warning that its taper was checked against such an offset is said in Swarf's
  words. *Changed* (*proposed*, 27 November 2026, `kerf/offline-8`, Kerf 0.10.0-offline.8, its decisions 3216 to 3218):
  **Kerf follows a taper's outline exactly**, carrying a side past a sharp corner along its end's circle of curvature
  (rule C), so most of a font's letters build (the capitals at 1° over 1 mm, the A among them, refused before as
  `swarf.taper-not-built`; Swarf's guard can't offset a letter in the plane, so it says `swarf.taper-unchecked`, a
  warning, kept as the guard catches assembly faults Kerf's checks of the sides can't; request 55 asks Kerf for the
  figures its trace already has), and Kerf's blob, lofted and warned at 20° and refused at 50° before, is ruled clean. **A corner whose sides
  part** (`modeling.taper-corner-unmet`, with `bound` and `face`) is `swarf.taper-corner-unmet`: "at a sharp corner of
  the profile (or of the face named, from Kerf's `face`) where a curve meets another side, the two sides part 0.0585 mm
  along: …" (Kerf's bound, 0.0585741, cut down, C30), with "Beside a side curved as tightly as this, a sharp corner parts almost at once" only where they part
  within a tenth of a millimetre (`FeatureDepth.Soon`: the 4, not the y at 0.6484); Kerf's words, the detail, give the corner's point, which
  no value carries yet (docs/kerf-requests.md, 53). What to try is a Distance at most the bound, confirmed by building it
  (a nearer corner that parts sooner, of another face, is taken in turn, and a figure that doesn't build isn't offered:
  "p4y", refused at the p, 0.1707 mm along, is advised "at most 0.05 mm (another corner parts sooner, 0.0585 mm along)"), a smaller taper, or the corner rounded in the sketch; Kerf's own rounded corner kind,
  which is to come before 1.0, isn't in this Kerf and isn't offered. **Kerf couldn't follow the outline** (a
  `modeling.taper-not-offset` with no bound, where it can't solve a corner's crossing or a free-form side comes to a stop)
  is said as Kerf's fault, not the taper's size, with no figure offered; faces Kerf can't taper however slightly are named
  as before.
- **One piece of code for the rules** (`FeatureDepth`): what the nodes refuse, the exported C# throws, with the same
  code and words, as the file is embedded and written into the class (as SketchFollow's is).
- **A Chamfer's Kind**: Equal lengths (as every Chamfer was), Two lengths (Length and Second length) or Length and angle
  (the bevel's angle to the first face; 45° by default). Kerf without a face puts the first length on whichever face of
  each edge it meets first, which a maker can't see or control, so the other two take a **First face** by a selector,
  which survives the model changing; every edge must be one of its edges (`swarf.chamfer-edge-off-face`), and one face
  is needed (`swarf.chamfer-one-face`). Swapping the sides is swapping the two lengths. Kerf makes an angle's second
  length the first times its tangent, which is the bevel's angle only where the faces meet square; elsewhere it warns,
  `swarf.chamfer-not-square`, with the angle they meet at, the bevel's real angle, and the Second length (with Two
  lengths) that gives the angle asked. A second length, or an angle, too large for the other face is said by that
  figure, with the most that fits found by trying, rounded down; a Length too large keeps the plain chamfer's words.
- **Scale** (`op.scale`): a solid or a sketch, by a Factor (2 by default) about a point (the origin by default), the same
  in every direction, which Kerf does exactly, keeping every face's kind; a sketch's plane is scaled with it. A factor of
  1 warns, `swarf.scale-one`, as a pattern of one does; 0 or less is `swarf.scale-factor`, a negative one pointing to
  Mirror. A factor along each axis isn't offered: Kerf 0.9.0 does it only by turning the geometry into splines, so a
  round hole would be round to no selector, and a thread no longer a thread. Kerf records nothing for a scale, so the
  made-by step says it can't name what one made.

*Proposed* (fix/one-word-for-extent, 22 November 2026; `docs/format-4.md`, D13 and D14, draft 19): **how far a feature
goes is its Extent, in every operation.** The Hole's choice of how far it goes was **Ends** (`ends`) beside the
Extrude's **Extent** (`extent`), one idea under two words; it is now the Hole's **Extent** (`extent`), in the file, the
inspector, its messages ("or choose Through for Extent"), the C# export, the assistants' texts and the guide, and
`ends` given to a Hole is refused saying what it is now (`BuiltIn.RenamedParameter`). Its options keep their keys:
**Through** (`through`), which is the Extrude's own Through, word and key; and **To a depth** (`to-depth`), with the
Hole's **Depth**. A hole's typed length stays a Depth, not the Extrude's Distance: it is measured from the surface into
the material, the head's counterbore or countersink included, and never negative, where the Distance is signed and goes
from the profile either way; and "One way", the Extrude's name for its typed length, is said against Symmetric, which a
hole has no counterpart of. So "To a depth" stands beside the Extrude's "Up to a face" as where the feature stops. A
test holds that every choice offering Through is named Extent and that a key two operations offer is shown the same in
both. No other operation says this idea: Revolve's Angle and a circular pattern's Angle (360° all the way round) say how
far round, a number, and Thicken's Direction and Split's Keep say which side, not how far. The choice has the Extrude's
shape (an `extent` choice, and a length used only for some of its keys), so **Up to a face** could be added to the Hole
later as a further key with its `face`, as the Extrude's is, changing no file: it would need the hole's tool cut from
each point up to the chosen face, which Kerf 0.9.0's hole calls (a depth, or none for through) don't take, so the
Extrude's split by a face, applied to each hole's tool.

*Proposed* (feature/patterns-and-mirrors-about-anything, 22 November 2026; `docs/format-4.md`, D10's and D13's as
built, draft 24): **patterns and mirrors about any plane or axis, and along a path.**

- **One value per idea, used by every operation.** A plane is the `Plane` kind and an axis the `Axis` kind wherever an
  operation takes one (Mirror's and Split's Plane, Revolve's, Rotate's and Pattern round a circle's Axis, Pattern in a
  line's Direction), edited by the one plane-and-axis editor. **A direction is an axis, only its way counting**, so
  there is no third kind: Pattern in a line's `direction` is an axis, X by default. Each holds a standard one by its key,
  a picked face or edge (a selector, with its `expect`), a node or inline call that derives one, and, in an operation
  that takes a sketch, the sketch's own axes. New: `plane.between` (two flat, parallel faces; the plane midway, facing
  as the first does), `plane.of-sketch` (a sketch's own plane, as `SketchValue.Frame` carries it), `axis.along` (a
  point and a direction), `axis.of-sketch` (a named sketch's vertical or horizontal, for any operation; Revolve's
  `{"sketch": "y"}` still means its own sketch's), and **a flat face where an axis goes is its normal, through its
  centre**, pointed by D10's rule (up, else +X, else +Y), so either face of a plate gives the same line the same way
  (`axis.of-face`, "Axis of a face", takes either kind). A sketch's line is an axis as an edge of the sketch selected.
- **Pattern in a line** takes a `direction` and a `spacing` (signed: negative runs the other way) in place of `step`,
  which is refused naming them; and `spacing-is`, tucked under More options, **Between copies** (`between`, the
  default) or **First to last** (`whole`), a sketch pattern's own words and meaning: First to last divides the spacing
  by one less than the count. A row of five along X is still "add it, set Count 5".
- **Pattern along a path** (`op.pattern-path`) is new: a `path` (a sketch's open curves, or the boundary of a sketch of
  one closed shape; a curve such as a helix; edges picked on a solid joining end to end), `spacing-is` (**The whole
  path**, `whole`, the default: the count spread evenly from the start to the end, and round a closed path evenly with
  the last short of the first; **Between copies**, `between`, the count a `spacing` apart; **As many as fit**, `fit`, a
  spacing apart, the count then how many the path holds), `turn` (**Turn with the path**, off), and C22's Result and
  Target. **The solid itself is the first, where it is,** as in every pattern, and each copy is moved by where the path
  has got to from its start, measured along its true length: a maker who draws the path from the solid sees the row
  run along it, one who draws it elsewhere sees the same row beside the solid, and nothing is moved onto the path in
  silence (Fusion's and Onshape's way; the preview is the result itself, every copy shown). **Kept orientation is the
  default:** pegs and holes stand up off a plate whichever way the path runs, round features don't care, and turning
  is the rarer intent. Turned, a copy turns as the path's rotation-minimising frame does (the one a sweep's profile
  keeps), about its own place: worked out by the double reflection method in `AlongAPath`, exact on a path in one
  plane, which the C# export writes in as it is (until Kerf can give such frames: docs/kerf-requests.md, 42). **A path with a corner runs no one way there, so turning with it is
  refused** (`swarf.path-corner`, naming where), never a guessed half-way turn; kept orientation on it is fine.
- *Revised after the review* (22 November 2026): **edges picked on a solid are a path** (they were always refused, a
  fault no test had reached), and run by one rule, never the order they were picked in or the way Kerf's edges run: an
  open run from its end nearest the solid copied; a sketch's open path from where its first curve was drawn from; a helix
  from its foot. *Revised on the second review:* **a closed path, a sketch's or picked edges alike, starts at its point
  nearest the solid copied** (its box's middle projected onto the path), so the start is continuous in where the solid
  is (a corner start swung the copies 40 mm round a plate for a 0.02 mm move), the first copy is the solid where it
  stands, and a pin on an edge has its copies on the edge; it runs anticlockwise seen from its normal pointed by D10's
  rule (`AlongAPath.Started`). A near tie warns, `swarf.path-start-unclear`, naming both places and their distances,
  and saying what settles it (move the solid nearer the place to start; Run the other way turns a loop's run, not its
  start), in the app and the exported code alike: near meaning the two nearest places' distances differ by less than a
  hundredth of the path's length, unless the farther is half as far again as the nearer (a solid plainly nearer one
  place), and never by less than a micron (*proposed*, 22 November 2026: it reached only a micron, so a solid 0.5 mm off
  a 40 by 20 plate's middle line said nothing, and moved across swung every copy round). **Run the other way** (`reverse`, tucked, off) runs a loop
  clockwise and an open path from its other end. For an open path no continuous rule both covers the whole path, as The
  whole path promises, and starts at the solid; so its start stays an end, and its tie is loud. Three or more ends at one point is a branch, refused naming it.
  **As many as fit round a loop** leaves every gap, the last back to the first too, at least the spacing (the floor,
  with a hair for an exact fit; it took the ceiling, and put a last copy a tenth of a millimetre from the first). **Copies
  along a path that cross any other copy warn** (`swarf.copies-overlap`; the hairpin's copies across the bend, which no
  neighbour check saw), found by sweeping the copies' boxes along X so only those that meet are Booleaned; where the
  joined volume says some overlap and no pair is found, it is said without naming them. **A row's or a ring's overlapping
  copies** said nothing until the owner ruled (24 November 2026: they warn, with how far, and Meant to overlap quiets
  any pattern's; C22's notes above, "the owner's ruling"). The view's guides carry an arrow: a row's way (a negative spacing turns it), an axis's tip, a
  path's start.
- **Loud:** a path too short for its count and spacing (`swarf.path-too-short`); a closed path the copies come round
  onto their start or past it (`swarf.path-wraps`); what isn't one path (`swarf.pattern-path`); a spacing of 0 or
  less, or more than 1000 that fit (`swarf.path-spacing`); copies along a path that cross their neighbours warn
  (`swarf.copies-overlap`, naming which, numbered as the maker counts them: neighbours only, as every pair would cost
  the count squared, and only once the joined volume says some do); two faces that aren't parallel
  (`swarf.faces-not-parallel`, saying how far apart), not two flat faces (`swarf.not-a-plane`), an axis along (0, 0, 0)
  (`swarf.no-direction`), a sketch with no plane of its own (`swarf.no-sketch-plane`). `swarf.pattern-one`,
  `swarf.pattern-same` and the missed-the-target warnings are every pattern's, through the one place they are judged.
  A face given for a plane or an axis that a change above removed is the selector's own failure, never a principal
  plane instead.
- **Through the copies,** selectors and made-by behave as the existing patterns' do, since the copies are made the same
  way (moved copies joined by Kerf's Boolean): made-by names what the pattern brought in (the copies, and the solid
  itself where it is joined to a target), a pattern of one records nothing. A pick is a rule: "the last copy's edge"
  follows the last copy when the count changes, and D6 judges it the same selection (the row's end, in the row's
  frame), while a rule naming the fifth copy fails, saying so, when there are four.
- **Imports (D19):** a STEP's solid is mirrored and patterned as any solid is, and an imported drawing's sketch is a
  path and has a plane (`plane.of-sketch`), as a drawn one does. **A mesh is refused** by Mirror and every pattern in
  the words every operation taking a solid says ("Shape needs a solid, not a mesh."): they join, cut or intersect their
  copies, which a mesh can't take part in (Kerf request 38); Mesh to solid makes one a solid, and Move and Rotate place
  a mesh as it is.
- **Picking:** a picked flat face offers **Mirror about it** (the picked solid mirrored about its face, joined) and two
  picked faces **Plane between them**; a Pattern's or a Mirror's plane, axis, direction and path are picked as any is,
  by "Use for …". A new Mirror or pattern doesn't go straight to picking: its standard plane or axis is the simple case,
  which stays a one-step add.

*Proposed* (threads and insert pockets, 22 November 2026; `docs/format-4.md`, D18's addition, draft 29): **a thread is
real geometry, sized so the printed part works.**

- **Where they live.** A threaded hole is a Hole (Kind **Threaded**); a pocket for a heat-set insert is a Hole (Kind
  **Heat-set insert**); a thread on a cylinder isn't a hole, so it is **Thread** (`op.thread`), on the cylinder's round
  face, as a Shell's openings say which solid. Their sizes are the document's **thread table** and **insert table**,
  rows copied in as the screw table's are, Swarf's own in `Tables/tables.json`, a maker's own beside them; a thread may
  also be Custom (its major diameter and pitch typed). The glossary has the words.
- **The insert table is CNC Kitchen's** (*decided*, owner, 24 November 2026): Swarf's rows are CNC Kitchen's standard
  heat-set inserts (M2 × 3, M2.5 × 4, M3 × 5.7, M4 × 8.1, M5 × 9.5, M6 × 12.7, M8 × 12.7, M10 × 12.7, and from 26
  November 2026 the unified #4-40, #6-32, #8-32, #10-24, #10-32, 1/4-20, 5/16-18 and 3/8-16, keyed as the thread table
  keys them, their figures in millimetres as the datasheet gives them; its #2-56 and G1/8 are left out, as Swarf has
  neither thread), each figure from CNC Kitchen's own
  datasheet (*Heat-Set Insert Dimensions & Design Guidelines*, June 2025, read 24 November 2026): the hole its D2, the
  depth the insert's length and 1 mm (its least for a blind hole), the least wall its W. Each row's source names the
  brand, the part and the datasheet, and says the hole is nominal (printed holes come out a few tenths of a millimetre small, and for smaller inserts CNC Kitchen adds 0.2 to
  0.3 mm in CAD). Where a
  size comes in a short length too, the table takes the long, standard one and the source says how to set the short
  one's depth. A figure the brand doesn't publish isn't invented: its source would say so and give a stated fallback and
  why (none is needed today: CNC Kitchen publishes a wall for every size). The wall check stays a warning
  (`swarf.insert-wall`). Other brands are an edit of a row, or a maker's own row. A document keeps the rows it was saved
  with (F12's rule: a document reads only its own rows), so one saved with the earlier figures makes the same pockets and
  warns at its own wall; `docs/tables/inserts-cnc-kitchen.md` has each figure, old and new, and where it came from.
- **The form** is the ISO 68-1 basic profile (H = 0.866025·P; flats of P/8 at the major diameter and P/4 at the minor;
  D1 = D − 1.082532·P, D2 = D − 0.649519·P), every diameter moved by the **allowance**: a hole's each D + a, a bolt's
  D − a. **0.2 mm** to start (`BuiltIn.FirstAllowance`): an FDM printer's holes come out 0.1 to 0.2 mm small and makers
  printing threads for metal screws report 0.2 to 0.4 mm; 0 is the standard's own size.
- **The construction** is one screw solid sewn from ruled faces between one-turn helices, the true helicoid, then one cut
  (`Threads`, embedded and written into exported code). A thread's tool is checked by Pappus (its volume within 1e-6 of
  2π times the profile's first moment a turn), and the result measured: the major, pitch and minor diameters and the
  hand, the form's surface found within 0.005 mm of where it should be at four angles. Either wrong is
  `swarf.thread-wrong`, never a part shown as right.
- **Its limits, each with its code:** a size that leaves no thread or no core (`swarf.thread-size`); an allowance that
  takes the thread away, or is negative (`swarf.thread-allowance`); a thread deeper than its hole, longer than its face
  or of fewer than three turns (`swarf.thread-length`); a face that isn't one whole round cylinder of solid, or is far
  from the thread's size (`swarf.thread-face`). Warned: an allowance taking more than half the thread's depth
  (`swarf.thread-shallow`); less than 1 mm of part round a thread or under a bolt's root (`swarf.thread-wall`); a
  cylinder narrower than the thread's major diameter, so flat crests (`swarf.thread-crests`); a pocket shallower than
  its insert (`swarf.insert-shallow`) or with less wall than the table's least (`swarf.insert-wall`); and a Mirror of a
  solid with threads, which turns their hand (`swarf.mirror-thread`: said, not mended, as re-making the thread would
  make the mirror something other than a mirror, and a left-hand copy may be meant). A threaded hole's tool reaches two
  and a half pitches above its start, and what it cuts there is `swarf.hole-cuts-behind`, as a plain hole's.
- **What it costs** (*proposed*, after the review, 22 November 2026): a hole's thread is cut **once into a sleeve**, a
  plain cylinder half a pitch wider than its major diameter (`Threads.Sleeve`), kept by what defines it (size, pitch,
  allowance, hand, length, lead-in) and shared by every hole of that kind; each hole is then the part bored to the
  sleeve's size and the sleeve, turned to its phase, sewn in face to face (the bore's wall and the sleeve's outside lie one
  on the other, and go), with no Boolean of the thread. The sleeve is checked once (its thread measured; through, its
  volume against Pappus's), and the whole result's volume against the part's less the bores' and with the sleeves'. Where a
  sleeve doesn't fit (a start face not flat and square all round it, something else within its radius, holes too close),
  the hole is cut into the part as before. A solid's volume is kept by its shape (`Volumes`), so a step after the threads
  doesn't measure them again. Eight M6 × 20 holes in a plate: an edit to the plate 1.6 s (was 15), a step after them
  nothing; meshing them 4.6 s. Suppress the threads to work fastest. There is no cosmetic mode. *After the second
  review* (23 November 2026): the sewn result is cleaned (Kerf's same-domain unify), so each sleeve's end ring is one
  face with the face it lies in, and the result is face for face what a cut gives (a test over a sample of the table and
  both hands: the same faces, the top one face, a sketch, a Shell, a Fillet and Hole here on it working). **Where the
  cheap way can't be used** the hole is cut into the part, about six times the cost (an M5 near a side: 1.9 s against
  0.3 s): a hole whose sleeve would reach past the part's side or into another feature, one on a face that isn't flat
  and square to it (a slope, a cylinder's side), one whose far end isn't flat and square, and holes closer together than
  a sleeve's width (the thread's major diameter and a pitch).
- **One helix on each axis** (`Threads.Phase`): every thread of one pitch and hand on one axis line is the same helix,
  anchored on the line (pointed as D10 points an axis; from where it passes nearest the origin; round from the model's X
  made square to it, its Y for an axis along X), so coaxial tapped parts and a bolt through them are in step whatever
  their faces. A part moved along its axis afterwards by other than whole pitches isn't. A cut Kerf can't make is tried
  again changing only what cuts nothing (the order of the cuts; the screw's inner or outer wall), never the thread's place.
- **The whole form reaches the depth asked:** the screw starts a pitch and a half below a Thread depth (its run-out, in
  the plain bore below), so the Depth must leave that room; a blind thread the whole hole ends its whole form a pitch and
  a half above the floor, as a tap's does. A bolt's Length is its whole form's too.
- **The threads a solid holds travel with it** (`PartValue.Threads`, as `Unrecorded` does): Hole and Thread add theirs,
  and every result takes those of **what it is made from, by the rule delete and suppress hand on by** (its base: a
  feature's target while it combines, a mirror's or a pattern's shape, the solid a fillet's, a chamfer's, a shell's or a
  draft's selection is of; and every input of a Join, a Cut or an Intersect), so a new operation can't forget them (a
  table test over every operation in the registry proves it, each operation a case, and only the six that give no solid,
  and Thread, which this plate has no round face for, skip, by name). The records are **set, never
  appended**: a result's own threads are those its operation made less those it was handed, so a step that gives back
  what it was given (a Scale of 1, a Move by nothing, a pattern of one, a suppressed step, a function returning its
  argument) holds each thread once.
- **A record holds its thread's place** (`ThreadPlace`, round 5 of the review, 23 November 2026, *proposed*): the axis (a
  point on it where the form's crest lies at a given angle, and its direction, out of the solid at the end the thread
  starts), the span of its whole form along it, the pitch, the radii as cut and whether it is a hole's or a bolt's, with
  the size, the hand and the node. A rigid step (C29's `Operation.Rigid`: Move, Rotate, Place against, a Mirror or a
  Scale as a new solid) moves it by the step's own `RigidTransform`, which a reflection turns the hand of and a scale
  scales; a pattern carries it to every copy by the places it put them (`PartValue.Copies`); a Mirror joined to its
  target carries its shape's by the same reflection. Two records of one size and hand on one axis line, their spans
  meeting, are one thread (a part joined with itself, a list of a part and its own copy). The phase isn't compared: one
  pitch and hand on one line is one helix (`Threads.Phase`), so a copy moved along its axis by other than whole pitches
  (0.4 mm, say) is taken as the same thread before it is judged, as two threads there can't both be. **After any step
  that isn't rigid** (a Boolean, a Split, a Shell, a Fillet, a pattern's join, anything that may take material away), each
  record is kept only where its thread is still on the solid, judged from the solid (`ThreadsOnSolid`): at stations at
  both ends of its span and a pitch apart or less between (32 at most), the point on the flank a quarter pitch past the
  crest, at the pitch radius, at twelve angles (so a sector 30° wide or more is found at any turn; round 6: at four, a 40°
  sector of an M5 was lost at most turns, and half a millimetre left at the far end), within 0.01 mm of the result's faces
  by Kerf's exact distance, only to the faces whose boxes reach it (every face's loose box once a step); kept if any
  station is, its span trimmed to within half a station of the stations left. Once a result, cached by its solid. Cost:
  a plate of 100 M3 holes, a quarter cut away by a box, 696 ms over 4,058 faces (75 kept; 592 ms at four angles and 8
  stations), against 87 s for the holes and the cut; 1,000 marks on that result 6.9 s, as the marks. Known, left as it is: a Mirror joined to its shape, with a thread's axis on the mirror
  plane, keeps a right-hand and a left-hand record of what is a crossed groove, neither. The
  places are there too for advice a thread's place makes possible (one finding a thread in the print checks, its own
  words, a later lane). A thread an unnamed step of a function cuts is named by the function and the call ("the Hole in
  Tap, called by first"). Place against's Flip is a half turn, never a mirror, so it says nothing. Mirror turns the hand of
  what it mirrors, never of its target, warning exactly when that holds one still on the result (a mirror of a mirror is
  right-hand again, and says so). A Scale other than 1 warns (`swarf.scale-thread`): a scaled thread, its diameter and pitch both scaled, fits no
  standard screw, and is named so ("M5 scaled by 2"). A Kind from a Choice
  node, a thread made in a function or a loop are seen alike; a solid from a file holds none, and nothing is said. Scale
  refuses a negative factor, so never mirrors. The exported code can't carry the mark (a Kerf solid has nowhere to keep
  it): its header lists the warning as the app gave it, and the code doesn't say it again at other values.
- **The wall round a thread is measured exactly:** the least distance from its axis to the part's faces the axis doesn't
  pass through (so a blind hole deeper than its part isn't a thin wall, and a slot of any width beside it is seen).
- **What stays:** the plain bore below a blind thread is a hair (0.005 mm) inside the thread's minor radius, as on it two
  faces would lie one on the other; where the thread runs out above it, that hair is a face 0.005 mm wide, which Kerf's
  mesher meshes with a few slivers under 0.1 µm high (9 for M6, 27 for M8×1): the mesh is sound and they print as
  nothing. A bolt's 45° chamfer meets the 0.1-pitch crest flat in a short edge, which is the geometry, not an offset.
  A hole with no lead-in has a **mouth**, a plain counterbore a hair wider than the thread's major radius and P/16 deep,
  so the face it starts on stays one face round it (the thread's crest would otherwise leave a sliver of the top as a
  face of its own); the sleeve and the cut both make it, turned to the thread's phase, so the two ways give the same
  faces and edges. A thread through the whole hole has one at the face it leaves by as well, so that face is one face
  too (Place against takes a tapped plate by its bottom); and where it crosses walls (a hole through two plates with a
  gap, which is cut), each wall's entry and exit on a flat face square to it, held to the face's own plane
  (`Threads.Crossings`). A fillet or a chamfer of a mouth with no lead-in larger than its P/16 is refused in Swarf's words,
  pointing to the Hole's lead-in (`swarf.thread-mouth`): the edge is known as a mouth by a thread's place (a circle a
  hair over its major radius, on its axis). Kerf 0.9.0 can't Shell a part with a blind thread (`modeling.offset-failed`,
  either way); a through thread shells.
- **The exported program makes a thread as the app does**, cut once into a sleeve and sewn in (the sleeve's code is
  exported; only the test hooks aren't): one threaded M5 hole's program, compiled and run, about 3 s, its step in the app
  0.6 to 4 s. The test of every kept file with Booleans appended builds a program for each step appended, each threaded
  program cutting its thread again, so it is a case for each threaded file and each kind of step (9 to 32 s each).
- *Changed* (*proposed*, 23 November 2026, `tidy/quiet-cases-and-documents`): **a thread is one print finding, in its
  own words** (`swarf.print-thread`), in place of what the next paragraph describes, which told a tapped hole lying flat
  of overhangs "up to 89° from vertical" and every tapped hole of "a wall 0.09 mm thick". Its flanks are found by its
  place (`ThreadPlace`): faces, not flat, wholly in its band (between its minor and major radii, a hair either way, along
  its whole form and two pitches past either end); its teeth by rays that start in the band and leave within half a pitch
  of it (a turn cut off by a mouth, a lead-in or a bolt's chamfer). Neither is said again as a generic overhang or wall;
  a mouth's flat floor stays any ceiling's, and a wall between a thread and the part's side leaves the band, so stays a
  wall (the node's own `swarf.thread-wall` says one under 1 mm). Said: which way up it prints (upright, within 10°;
  lying on its side, past 80°; tilted between); upright, that its flanks lean 60° from vertical but each turn overhangs by
  no more than the thread's depth, so it usually prints without supports, and how many layers a turn is (under four, too
  few to shape it well: finer layers, or more Allowance); not upright, that under the hole's roof (or along a bolt's
  underside) its flanks face down nearly flat where no support reaches, so the turns may droop and bind, and that upright
  it prints better; its teeth, narrower than two nozzle lines, as the outline's own lines; and its size: a depth of at
  least a nozzle line usually prints, a shallower one may barely print (tap it, or a heat-set insert; for a bolt, a die or
  a metal screw). A note, quiet, only upright with that depth and four layers or more a turn; else a warning. Counted
  apart ("1 about a thread").
- **What the print checks say of a thread** (23 November 2026): its downward flanks by slope, 60° from vertical (ISO's
  30° half-angle), one overhang; its teeth, narrower than two nozzle lines over most of their height (P/2 at the pitch
  line, a crest flat of P/4 in a hole and P/8 on a bolt, the allowance moving the whole form), once as a thin wall, its
  figure the thinnest a ray reads near a tooth's corners (0.09 mm in an M5 hole, 0.05 mm on an M8 bolt); lying flat, its roof's flanks, as a thread isn't a plain bore and so isn't one
  of the small holes left out; and the knife edge where a through thread leaves the far face, a note. Put on the bed by a
  face, a tapped part exports closed, its thread whole. A through thread's far-face mouth, standing on the bed, is lower
  than half the first layer for every pitch under 1.6 mm (P/16 under 0.1 mm: an M10's 0.094 mm), so prints in it (C29);
  a coarser one's (an M12's 0.11 mm) is printed over air by the second layer, and is said.

*Proposed* (nut traps, 23 November 2026; `docs/format-4.md`, D18's addition, draft 31): **a nut trap is a Hole, its
nut a row of the document's nut table, and it prints.**

- **Where it lives.** A Hole of Kind **Nut trap**, reached as every Kind is (Hole here, then Nut trap; the simple case
  is a face, M3, and nothing more). Its nut is a row of the **nut table** (`nuts`), copied in as every table's rows are:
  ISO 4032's width across flats (nominal) and greatest thickness, ISO 4035's greatest thickness for a thin nut, and the
  bolt's clearance hole, ISO 273 medium as in the screw table, M2 to M12. **The row holds its own clearance hole**, so a
  Hole names one row of one table, as every Hole does; the screw table's row of the same size isn't read, and the guide
  says that a trap's hole is opened in the nut's row. (Reading both rows would need a choice that names rows in two
  tables, for the copying in, the error of a missing row and the assistants' tool alike: more than one figure earns.)
- **The pocket** is the nut's width across flats and the **allowance** (0.2 mm, the thread's word and figure, said in
  the same words), as deep as the nut is thick and the allowance, or a depth given; the bolt's clearance hole goes on
  beyond it, Through or to the Hole's Depth. **Nut goes in** from the face the hole starts on, from the far side (where
  the hole first leaves the part along its axis, found exactly by Kerf's intersection of the axis with the part; the hole
  must go Through), or from a side by a slot as wide as the pocket, its flats along the slot. **Its turn:** at Turn 0 two
  flats lie along the model's X made square to the hole's axis (its Y, for a hole along X), the rule a thread's phase is
  anchored by; Turn and the Slot direction are anticlockwise looking into the hole.
- **Bridging** (a choice, None to start): a **sacrificial layer** closing the pocket's end, to drill through after
  printing; or **stepped layers**, a layer with a slot as wide as the hole across the hexagon's flats, then a square as
  wide as the hole, then the round hole, each a hair (0.05 mm) wider than the hole each side so the round hole never
  touches their sides at a point. They are laid at the pocket's end towards the face the hole starts on, or at its other
  end where the pocket opens on that face: a trap from the face prints with that face on the bed, one from the far side
  or a side with the hole's face uppermost. The print checks are the judge of what is true (C29's notes below).
- **Loud:** refused, with codes: a pocket (with its bridging) that leaves no part to hold the nut (`swarf.nut-deep`); a
  hole to a depth ending in its pocket, or a nut from the far side with no hole there (`swarf.nut-depth`); a slot that
  ends inside the part, with the least length that comes out (`swarf.nut-slot`); two pockets nearer than their corners
  reach (`swarf.nut-overlap`); a pocket no wider than its hole (`swarf.nut-size`); a result whose flats, sacrificial
  layer or hole beyond aren't where the pocket puts them, measured on it (`swarf.nut-wrong`). Warned: less than 1 mm of
  part round a pocket (probed at its corners and flats at three heights), or none at all where it breaks out of a side,
  or another pocket that near (`swarf.nut-wall`); less than 1 mm beyond its closed end, or over and under it from the
  side (`swarf.nut-floor`); a slot that comes out and runs into the part again (`swarf.nut-slot-beyond`); a face the nut
  goes in by that isn't flat and square to the hole (`swarf.nut-face`); and what its tools cut behind the start face,
  as a hole's (`swarf.hole-cuts-behind`).
- **No thread.** A nut trap records none: the nut carries the thread. A Mirror of a part with one says nothing.
- *Changed* (the first review, 23 November 2026): **a nut that can never go in is refused** (`swarf.nut-no-way-in`):
  from the far side, where the hole first comes out into a closed hollow (a face of one of the solid's inner shells, the
  shells but the one reaching furthest), and a slot that comes out only into one and ends before the part's side.
  *Changed* (the second review): **whether a nut can pass the way in, not whether the hollow is closed**: where the way
  in comes out inside the part's own box, the air there (the box less the part) and its openings, its faces on the box's
  sides, are found; the nut passes an opening at least as long as it is across its corners and as wide as it is thick,
  measured on the opening's box. None that does (a Ø1 vent, a 2 mm slit) is refused as a closed hollow is, naming the
  widest opening; one that might, but isn't a plain rectangle or circle, is warned of (`swarf.nut-way-in`, saying what to
  check). A 10 × 4 window takes an M3 nut edgeways. A slot's side walls are probed only to where it first comes out.
  **Pockets and slots are judged against each other by their shapes** (a Boolean where their boxes meet), so one trap's
  slot through another's pocket is `swarf.nut-overlap`, naming which runs into which, never `swarf.nut-wrong`, whose
  advice fits the entry (Slot direction from the side, Turn else). **The nut row's clearance hole and the screw table's
  row of the same size are compared**: where they differ, the nut's row says so (`TableKind.Doubts` with the document's
  tables, put on the choice by the evaluator) and so does each trap reading it (`swarf.row-figures`), naming both
  figures and how to make them agree. The exported code refuses an entry or bridging word it doesn't take, and a layer of
  0, in the parameters' own words (`swarf.wrong-argument`). The result is measured as said: half way down the pocket, its
  flats and corners; at each closed end, its depth; the sacrificial layer; the hole half a millimetre past the pocket and
  its bridging, either way it goes. Probing round a pocket that opens on a face that isn't flat stops where that face
  curves away above the mouth, so it isn't said to break out of a side. Each Hole records where its traps are
  (`PartValue.NutTraps`, its own result only) for the print checks' advice (C29's notes).
- **The exported program** runs the same code (`NutTraps`, embedded and written into the exported class, as `Threads`
  is), refusing and warning as the node does.

## Assistants

**C21. Claude and other assistants work through Swarf's own tools.** *Settled* (owner, 15 November 2026; proposed
by Claude the same day; the design is in [assistants.md](assistants.md)). Most makers have a Claude.ai plan, not an API
account, and a plan can't be used by Swarf's own panel without Anthropic's approval. So Swarf provides tools, and
Claude comes to them through an app the maker already has:

- **One set of assistant tools** (`Kerf.Swarf.Assist`, no UI): read the sheet as text, list the operations from the
  registry (C11), add and edit rows through the app's commands (C15, one undo step a call), evaluate with every error
  and warning in words, render a row's result with Kerf's renderer, and open, save and export at given paths.
- **Three front ends, in order:** a `swarf` command-line tool with a Swarf skill, for Claude Code on files, published
  as self-contained programs that need no .NET installed; then an MCP server (`swarf mcp`) that reaches the running
  desktop Swarf through a local pipe, for Claude Desktop and Claude Code on the open sheet, live and undoable; then a
  chat panel in Swarf using the maker's own API key, kept in the platform's credential store.
- **The assistant's edits are marked** in the sheet, and saved with it, until the maker touches the row or accepts
  them.
- *As built (roadmap step 11, parts 1 and 2):* the state moved into `Kerf.Swarf.State`, with no UI, so the tools and
  the command line need no Avalonia. Rows are addressed by name or by place (`3`, `6.body.2`, `hole:1`); values are
  written as the sheet shows them (`40 mm`, `@plate`, `edges(.GroupBy(Axis.Z).Last())`, and so on: `ArgumentText`).
  A tool call is one command and one undo step, all or nothing, and marks the rows it changes (`Row.ByAssistant`,
  saved as `"assistant": true`); any maker's edit of a row clears its mark, and **Accept** or the palette's **Accept the
  assistant's changes** clear marks as they are. Results reach the assistant loudly: each row's result, every error and
  warning with the row's place, and pictures from Kerf's renderer. The desktop app watches the open file and offers to
  reload it when it changes on disk; reloading is one undo step and keeps the marks. The skill is in `skills/swarf`.
- *As built (part 3):* the desktop app is itself the MCP server (the official C# SDK, `ModelContextProtocol.Core`,
  Apache 2.0), on a named pipe only the current user can open (`swarf-assist-<user>`), working on the open sheet
  through the app's store on the UI thread. `swarf mcp`, which Claude Desktop and Claude Code start, relays its
  standard input and output to that pipe, or serves the same tools itself on files when Swarf isn't running. Every
  tool takes an optional `file`; without one it works on the open sheet. `selection` gives what the maker has picked,
  with selectors that pick exactly that. A banner shows while an assistant is connected, with **Disconnect**. The
  command line ships in a `cli` folder beside the app (on Windows `swarf.exe` and `Swarf.exe` can't share a folder).
  The palette's **Add Swarf to Claude Desktop** adds it to Claude Desktop's settings, after asking, keeping the rest
  and a copy of the old file; **Use Swarf in Claude Code** shows the command to run.
- *As built (part 4):* the chat panel (`Kerf.Swarf.Chat` for the conversation, no UI; the panel in the app) talks to
  the API through the Anthropic C# SDK (Apache 2.0), with a loop of its own over the same assistant tools rather than
  the SDK's tool runner, so that each call shows in the panel as it happens and pictures go back to Claude as images.
  Opus 5.5 by default, at high effort, with Sonnet 5.5 and Haiku 5.5 to choose from, their prices beside them; the
  conversation's cost so far is shown from the API's usage figures. The instructions are the MCP server's plus a few
  lines for the panel, and are cached. The key is found in the platform's credential store (Windows Credential
  Manager; the macOS Keychain and the Secret Service on Linux, written but not yet tried on those systems), else in
  `ANTHROPIC_API_KEY`; otherwise the panel asks for one, checks it looks like a key, says where it will be kept, and
  says plainly when the API refuses it. Stop cancels a message and takes it back out of the conversation; a refusal or
  a reply cut short is said, not hidden. The showcase is a real conversation, recorded, in which Opus 5.5 designs a
  link: its tool calls run again on a new sheet, so the rows and pictures are Swarf's own, and it says it's a
  recording. *Not yet:* the panel in the browser version.
  Since (owner's feedback, 16 November 2026): a spinner says what Claude is doing while it works. The selection
  follows Claude's edits, so the view shows the model being built. When Claude has finished, the selection goes back
  to the maker's row if every change was above it; otherwise the changed row furthest down the sheet is selected.
  If the maker selects something meanwhile, following stops. Claude may search the web and read pages (Anthropic's
  own tools, which it runs), for real-world sizes, saying where a size came from. That's on by default, with a toggle
  in the panel's header. A search costs a cent and counts in the cost shown; the organisation's Console settings can
  turn the web off, and the panel says so if a request fails over it.
  Pictures and PDFs (owner, 16 November 2026): the maker can attach them to a message, through the paperclip, by
  dropping files on the panel, or by pasting a picture. Each is checked by its contents (JPEG, PNG, GIF, WebP or PDF,
  within the API's sizes) and refused in words if Claude couldn't take it. Pictures *from the web* aren't possible yet
  without Swarf fetching them itself: the API's web fetch reads text, HTML and PDF only and drops a page's pictures, and
  an image given to the API by URL that it can't download fails the whole request. Deferred, as Swarf doesn't make
  requests of its own (this rule, below). The instructions (shared by MCP and the panel, and the skill's) ask for
  datasheets and dimensioned drawings for real objects, saying where each size came from, and for a tidy sheet:
  numbers the maker sets in an `inputs` object, values worked out from them in `derived`, and each independent part
  in an object of its own.
- **A fault in Swarf during a tool call is the call's failure, saying what it left changed.** *Settled* (21 November
  2026, by the session directing "Closing the gap", and reported to the owner; *proposed* 20 November 2026; C23). A
  tool's command passes the store's boundary like any other: the store says the fault to the maker and
  logs it, and the workspace throws it on the assistant's own thread (`SwarfFaultException`), so the call neither dies
  nor hangs. So does a fault in the store's own work while the call waits for results (`StoreWorkspace.Settle`): the
  call fails, rather than replying with results still being worked out. The reply, in the panel and over MCP, says it's
  a fault in Swarf and not in the request, what it left (nothing changed; or the change made, but perhaps not shown up
  to date; or the results perhaps not up to date), and gives the exception's type, message and where it was thrown. A
  fault thrown to the panel's own call is said to the maker once, by the store, and the panel always comes back to
  rest. A mistake in the request (`AssistException`) is taken out of the command before the store sees it, so it is
  still the tools' answer and not said to the maker as a fault; so is a node the maker deleted while the call was being
  made, which is the plain answer that it's no longer there. On files (`swarf` and `swarf mcp` without the app) there is
  no maker to tell, and the reply is all: every fault the store raises, opening the file included, is the reply, which
  says the file was not written and is as it was, and nothing is saved after one (`GraphFiles.Work`).
- *Constrained sketches (C20, part 5):* four tools, in the panel, over MCP and on the command line. `sketch` gives a
  sketch's state (fully constrained, or the degrees of freedom left and what's free, or what conflicts), every entity
  where the solve put it, every constraint and dimension with its id, its dimension rows and its drawing.
  `sketch_add` adds lines to the drawing, checked first (a line that can't be read is refused by its number in what
  was given, and nothing changes); `sketch_remove` removes an entity with what refers to it, or one constraint, by
  id (*proposed*, 21 November 2026: what used anything it removes from outside, by a path, is left missing as a
  delete leaves it, and the reply says so, C7); `sketch_dimension` adds a dimension row (its value may refer to a row, @inputs.width) and the line that uses it,
  one undo step. Each sketch edit reports the sketch's state in a line. The instructions and the skill teach the text
  form and the habit: the drawing given whole, roughly to size, then constrained until `sketch` says fully
  constrained.
- **The assistant is a user, not a back door:** only the commands a maker has, wrong is loud to it too, nothing is sent
  anywhere by Swarf itself, and files are touched only where asked.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D14, pull request F2): the tools, the command
  line's help, the MCP instructions and the skill use the new words and ids (the glossary at the top): `op.join` with
  `target`, `value.group`, `sketch.drawn`, `flow.repeat`, `curve.helix`, Move's `by`, a drawing's `arc-angle`, and a
  function input's kinds `vector` and `group` (no longer `offset` or `object`). No tool is renamed.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D1 and D19, pull request F3a): **`above` is a shorthand** in an
  argument's text: the node before the one the argument is for (C7), read when it is given and stored as a reference to
  that node; a selector that names no solid selects from that node likewise. With no node before, it is refused, saying
  so. What `show` and `describe` print names every input, the node before too (a node with no name by its place).
  `delete` hands no node another input (C7), and its reply counts the errors it leaves. `move` up and down still
  re-links, as before, until F4. The instructions and the skill say all this, and how From works.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D2 and D19, pull request F3b, 20 November 2026):
  **`add` says what now uses the new node, and `delete` every input it changed or left missing.** They do what the app
  does (C7) without a question, and the reply is where it is said: "Now using something different (2 inputs): 4
  (rounded)'s shape was plate, is bored; …", "Left missing (1 input): 2 (pin)'s radius was size", what a block's owner
  now gives, and what nothing uses. `add` takes the place of the base its arguments give, after they are set, not the
  one a new node would have guessed. A Join, Cut or Intersect given only its tool finds its target as a maker's does
  (the nearest solid above it that isn't on the tool's chain, nor a later version of the tool); given only its target, the node before is its tool
  unless that is the target. **`duplicate` is a new tool** (`swarf duplicate FILE NODE`): this once said "No tool is
  renamed", and none is. The descriptions, the MCP instructions and the skill say all this. **No call may leave a graph
  that can't be saved** (the review of F3b): `input(name)` is refused where it is read unless the node is in a
  function that has that input, and every call's graph is checked as reading a file would before it is made; one
  that fails is refused with the check's words, and nothing changes.
- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D17 and D19, pull request F8, 20 November 2026):
  `check` and `describe` give each error and warning with its code in brackets, then indented lines an assistant can
  act on: `Try:` (what to do), `Where:` (the edges or faces by number and place, "edge 9, a 40 mm line at (0, -15,
  10)"; `check` the first few, `describe` all), and `Kerf:` (Kerf's own words, which are never the message). Under a
  failure, `check` names the nodes not run until it's fixed; a warning is one line each, not run together. The
  command line's export warnings and errors carry Kerf's words the same way.

- *Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D4, D19 and D20, pull request F5, 20 November
  2026): **what the tools print of a selector, they read back to the same selector,** for every input that takes one:
  a Fillet's and a Chamfer's `edges`, a Shell's `openings`, a Draft's `faces`, an Extrude's and a Thicken's `faces`, a
  sweep's path, the planes and axes taken from a face or an edge (C10), and an Edges or a Faces node's `select`. One
  writer (`Selectors.Written`) and one reader (`ArgumentText`), held to each other by a table of round trips
  (`SelectorTextTests`). The form is D20's, unchanged, with the shape always written first, since it is what the node
  works on: `edges(@plate: .ParallelTo(Axis.Z))`; the node before, where it has no name, `edges(above: …)` (and a
  selector given with no shape is still read as of the node before); a path, `edges(@parts[0]: …)`; from inside a
  block, its owner, meaning what the block works on, `edges(@stepped: …)`; a function's input, `edges(input(shape):
  …)`; an unnamed node elsewhere by its place, `@3`. No steps, which is all of them, is the shape alone,
  `edges(@plate)`; **no rule yet is `edges(@plate: unset)`**; a shape that was deleted prints `edges((missing: was
  spare): …)` and is read only as the missing shape that selector already has. What it selected when made is never in
  the text: the graph the selector is set in pays it what it selects (C14). Which group a step takes, where it isn't
  a number written in, is in the brackets as a number is written anywhere: `[@count]`, `[pass(@holes)]`, `[count −
  1]`. The tools' rows print selectors in this text (`Fillet: edges(@plate: .ParallelTo(Axis.Z)), 6 mm`); the app's
  rows keep their words.
  - **Remembering anew has a tool of its own, `remember`** (the review of F5; MCP, the chat panel, `swarf
    remember FILE NODE [PARAM]`): the app has **Remember this selection**, and this is the same deliberate act. Its
    reply says what changed for each selector, "edges: remembered anew: 5 edges where it remembered 4", or why it
    couldn't. **Setting a selector again as it is printed changes nothing** and keeps what it remembers, so an
    assistant sending a row's arguments again to change a radius can't accept a changed selection by accident (the
    first build did exactly that, silently). Setting one with another shape or other steps makes another selector,
    and the reply says what it selects ("edges selects 4 edges, and remembers them."), and, where the selector it
    replaced remembered something else, what that was ("…, and remembers them, where it remembered 4."): a rule that
    differs only in how it is written can't accept a changed selection unsaid (the third review of F5).
  - **The tools settle the graph as it stands before an edit,** so a selector that remembers nothing is paid what
    it selected before the edit, and a selection the edit changes warns in the reply (C14's first rule: a Cut
    added above an unremembered fillet replies "5 edges instead of 4", where it once said "No errors or warnings"
    and saved the file remembering five).
  - **`shape=` on a Fillet, a Chamfer, a Shell or a Draft is refused,** changing nothing, and points at the right
    habit: "Fillet has no shape of its own: it works on the solid its edges are selected of, which is the step
    before unless you say otherwise: edges=edges(above: .GroupBy(Axis.Z).Last()), or leave edges out. Naming an
    earlier solid (edges(@plate: …)) works on that one, and leaves every step after it out of the result; …". The
    instructions and the skill teach the same: a selector of the step before, an earlier solid only on purpose.
    `add` and `delete` report one changed input for these, in the selector's text.
  - **A reply says what an edit left with nothing using it** (C7): "Nothing uses 3 (drilled) now: 4 (rounded)
    works on 1 (plate), the step before it."
  - **A read never writes.** Working a file out fills, in memory, what its selectors selected where the file held
    `"expect": "unset"`; a command that only reads (`check`, `show`, `describe`) leaves the file byte for byte and
    says what is so (`GraphFiles.SaveIfEdited`): which selectors the file still holds unset though what they select
    is now known ("… is what it will remember once the file is next edited and saved; this command only reads"),
    and which can't be worked out as the graph stands ("nothing is remembered, here or in the file, until it can
    be"). It no longer says of the second kind that their selection "was worked out for this reply".
  - `check` shows `swarf.nothing-chosen`, `swarf.selection-changed` and `swarf.missing-argument` as any warning or
    error. `swarf.selection-not-remembered` is seen only where a graph has settled with a selector still owed and
    giving a good selection, which is rare (C14).
  - The descriptions, the instructions shared by MCP and the chat panel, and the skill say all this. No tool is
    renamed; `remember` is added.

*Changed* (owner's terms of 19 November 2026; `docs/format-4.md`, D15 and D18, pull request F12, 20 November 2026): **choices, tables and settings in the tools.** A choice is given by name or key, or by a Choice node,
`@screw`; a Choice node's value is written `M3 of M3, M4` (the option it holds, and the options it offers), or the option
alone where it offers it. A screw size, and each option typed for a Choice node, is matched in any case to a key
offered and written as it is spelled (`m4` reads as `M4`; `m3 of m3, m4` as `M3 of M3, M4`); one copied in on the way
through a call and named by nothing at its end is taken out again (`Rows.Unnamed`). *Changed* (the review of F12):
`table` with a size alone adds that row (what `swarf.no-row` asks), and takes `mine=keep` or `mine=forget` for the
maker's own rows; a reply says when a row was copied from the maker's own rows, which the command line and the tools on
a file read as the app does. `parameter` takes a Choice node. Two tools are
added: **`settings`**, the document's unit and what its exports are made to, which it changes given a tolerance or an
angle; and **`table`**, the document's screw table, and one row of it set (Swarf's copied in, then changed, or a new size
with every figure and its source). The command line has `swarf settings` and `swarf table`. A point is written where a
Hole's At takes one: `at=(0 mm, 0 mm, 8 mm)`.
