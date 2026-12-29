# Swarf's roadmap

*Written 14 November 2026. Swarf is built one step at a time. Each step ends working and tested, and updates
[conventions.md](conventions.md) where it settles something. Steps 1 and 2 are spikes: throwaway code on `spike/…`
branches, whose product is a write-up in `docs/spikes/`, not code to keep.*

## Step 1. Spike A: Kerf in the browser

*Done, 14 November 2026: see [the write-up](spikes/a-kerf-in-the-browser.md). Two requests for Kerf came of it.*

**The question:** can Kerf do real work inside an Avalonia browser app, and at what cost?

Build the smallest Avalonia app with a desktop head and a browser head (`net10.0-browser`). It makes
`Box(10, 10, 10)`, fillets its edges by 1 mm, cuts a cylinder from it, meshes it, and reports triangle counts and
timings. It also builds a small collection with Schematiq.Collections. No 3D drawing yet; text output is enough.

Measure and write up:

- **Does it run at all?** Kerf.Kernel uses threads or tasks in about 46 source files, and Swarf's evaluator runs
  independent rows in parallel (C12). Find what works with .NET's multithreaded WebAssembly mode, what works in a web
  worker, and what breaks on a single thread.
- **Parallel speed on the desktop:** two independent Booleans run at once against one after the other, to confirm the
  gain and find any shared state in Kerf that serialises them.
- **Speed:** the first operation (cold) and steady state, for the browser (interpreted, and AOT if it builds) against
  the desktop.
- **Download size:** untrimmed, trimmed, and AOT. Check which of Kerf's types trimming breaks (reflection).
- **Memory.**
- **Licence (C2):** whether Kerf's assemblies stay separate files in the interpreted build.
- **Running Core in a web worker:** whether it's practical, so the UI stays responsive during a long Boolean.

## Step 2. Spike B: the viewer's drawing

*Done, 14 November 2026: see [the write-up](spikes/b-viewer-drawing.md). C19 is settled as candidate A2.*

**The question:** C19, candidate A or candidate B.

**First, before spike A** (owner, 14 November 2026): an hour's check of whether Avalonia's OpenGL control gets a
context in the browser head at all, and with what depth and stencil bits. It is candidate A's largest unknown and cheap
to answer.

Candidate A, first: an Avalonia OpenGL control (OpenGL ES 3.0, WebGL2's subset only) drawing a meshed Kerf part with
its edges, in the desktop head and then the browser head. Add orbit about the point under the cursor, using a CPU ray
cast against a simple bounding-volume tree (C18).

Measure and write up:

- Does Avalonia's OpenGL control work in the browser head, with depth and stencil buffers?
- Frame rate with about 1 million triangles, on desktop and browser.
- How smooth the orbit is, and how quickly the ray cast runs.
- What hosting it in VS Code would take: the viewer's WebAssembly build in a webview.
- What hosting it in Bento would take: Bento is Avalonia too, so probably just the control, once Bento moves from
  Avalonia 11.2.3 to Swarf's version (the owner will update it, C4).

If candidate A fails in the browser, try candidate B far enough to compare: a TypeScript viewer in the browser head,
and how the desktop would host it. Then the owner decides.

## Step 3. Settle the conventions

*Done, 15 November 2026: every proposed convention settled (loop semantics and the solver stay open until steps 9 and
10); the solution, CI and the licence files set up. One action for the owner: reserve the `Kerf.*` prefix on nuget.org
(C3) if it isn't already.*

Go through every *Proposed* and *Open* item in conventions.md with the owner, in the light of the spikes. Then set up
the solution:

- The projects (C6), the build settings (C4) and the analyzers.
- Continuous integration on GitHub Actions: build and test on Windows, Linux and macOS, plus the browser head's build.
- The licence file (C2).

## Step 4. Core, with no UI

*Done, 15 November 2026: the sheet, values, registry, caching evaluator, file and C# export, with 14 operations and 54
tests. Two more requests for Kerf came of it (docs/kerf-requests.md, 4 and 5). Trimming the evaluator's cache came later (18
November 2026): a result goes once 25 runs have finished without using it (C12).*

`Kerf.Swarf.Core`:

- The sheet (C7), values (C10), the registry (C11), the caching evaluator (C12), the `.swarf` file (C13) and C# export
  (C9).
- About a dozen operations: number, box, cylinder, sphere, move/rotate, union, cut, intersect, fillet, chamfer, extrude
  (from a face), and edges/faces selectors.
- Tests for every operation, the evaluator's caching and cancellation, saving and loading, and export. Export tests
  compile the C# and compare its result with the sheet's.

## Step 5. Scene and viewer, first version

*Done, 15 November 2026: scene items keep Kerf's numbering; picking finds faces, edges and vertices with the whole
line of sight; the viewer has the turntable camera, a labelled view cube, animated moves, hover, click and highlights,
in both heads; the app shows a bracket made by a sheet. 55 tests, and screenshots from headless Chrome. The attempt
from Bento's side was left out (owner, 15 November 2026). Orthographic views came later (18 November 2026: **5**, keeping
what's looked at the same size), double-clicking a surface to face it, camera history, and the dark theme's colours. Not yet: the desktop drawing seen on screen (it shares
everything but the drawing calls with the browser, which was), a weak GPU (C19's caveat),
ghosting, section planes and box selection. A dark theme's colours for everything the view draws came on 19 November
2026.*

- `Kerf.Swarf.Scene`: meshes, edges, vertices, ids and the bounding-volume tree.
- `Kerf.Swarf.Viewer`:
  - The camera from vision.md: orbit about the cursor, turntable, zoom to the cursor, view cube, fit.
  - Hover and pick events.
  - Highlighting.
- A tiny test app showing a scene, and an attempt to use the viewer inside Bento, from Bento's side.

## Step 6. The app shell

*Done, 15 November 2026: the app state and its commands, design tokens in light and dark with Lucide icons, the sheet
panel lighting up what a row uses and what uses it, the inspector, the command palette, undo and redo, the model at
any row (a selector row shows what it selects), errors in the output column and the inspector, opening, saving and
exporting C#, an example to open, and headless UI tests with screenshots (137 tests in all). Two bugs in step 4's
core came to light and were fixed: a run could join a computation another run had just cancelled, and three choice
parameters had no choices. Moved to step 7: the toolbar near the selection, which needs selectors from picks; without
them it could only store indices, which the vision rules out.*

- `Kerf.Swarf.App` with the immutable state and its commands (C15), and the design tokens (C16).
- The sheet panel: three columns, highlighting what a row uses and what uses it.
- The inspector.
- The command palette and the toolbar near the selection.
- Undo and redo.
- Showing the model at any row.
- Errors in the output column.
- Opening and saving files.
- Headless UI tests and screenshots.

At the end, a first version someone can use.

## Step 7. Selectors from picks

*Done, 15 November 2026: selectors became Kerf's own steps (version 2, with the first file migration), with
suggestions from any set of picks, each proved against the solid; the actions on picks (fillet, chamfer, extrude, a
selector row, or use for the selected row's input), also on the toolbar near the selection, which the viewer draws;
the wizard, a step editor with a live count, and showing an inline selector's selection in the view; "select
similar"; fingerprints and their warnings; and picking by number with a warning where no selector fits (C14). Two
requests for Kerf came of it (docs/kerf-requests.md, 6 and 7).*

Suggestions from a pick, the selector wizard, the fingerprint and its warnings (C14), and "select similar". The
toolbar near the selection (moved here from step 6), offering what can be done to what is picked.

## Step 8. Picking and seeing

*Done, 15 November 2026: the list of everything under the cursor (a long press, L, or Alt and the wheel), selection
filters, box selection (Shift and drag: left to right wholly inside, right to left crossing), a Boolean's tool ghosted
in its colour, section planes across X, Y or Z with filled, hatched caps and a handle to drag, hidden edges dashed,
and peeling, isolating and showing all (H, I, A). Hidden edges come from the GPU's depth test, not Kerf's hidden-line
removal, so they keep up while orbiting; Kerf's can come for drawings. Section boxes, focus and exploded views came on 19 November 2026 (picking-and-seeing.md), for the bodies of a list or
group shown together. Not yet: exploding the solids within one result, which waits for assemblies (before 1.0): one item
for each solid would break C17's "an index picked is Kerf's index", which selectors depend on.*

- The list of everything under the cursor, selection filters and box selection.
- Focus and ghosting, section planes with filled and hatched caps, hidden edges dashed.
- Peeling and isolating, exploded views.

## Step 9. The sheet as a program

*Done, 15 November 2026, in two parts. The core: blocks with C7's scope; if/else and switch; for, while and until on a
running result; functions; parameters; objects and lists as nested sheets reached by paths; "is error"; arithmetic,
comparison and logic with units; file format 2; and the C# export of all of it, compiled and run in the tests. The
app: blocks shown indented under their rows, each with a button to add a row to it; rows added, deleted and moved
within their block; the inspector offering what a row can see (C7), a loop's variable and running result, a function's
inputs, and the properties and items of objects and lists; a parameters strip for quick changes; switch cases added
and removed; functions made, edited (name, inputs, body) and called from the palette, their bodies previewed with
their inputs' defaults; and an example, a plate of holes made by a loop calling a function. Later (15 November 2026): a
function is previewed with its first call's inputs, or another call's, or its defaults, as chosen in its header; a row
moves into the block above it and out again (Alt+Right, Alt+Left). Not yet: dragging rows.*

Parameters, if/else and switch, loops, functions and "is error" (C8), each with its C# export.

## Step 10. Sketches

*Construction done, 15 November 2026: sketches and outlines are values. The shapes are rectangles, rounded
rectangles, circles and polygons. Outlines are drawn a segment a row (Line, Line to, Arc to, Tangent arc to, Radius arc
to), and Close makes the face. Sketches can be joined, cut, intersected, moved, offset and have their corners rounded.
They can be placed on the XY, XZ or YZ plane or on a face, and extruded (one way or both) or revolved. Each exports as
the same Kerf call, compiled and run in the tests. The view shows sketches and outlines, and the inspector gives their
area, size, ends and whether they're closed. The example is a link, sketched and extruded, with a boss sketched on its
top face. The solver waits for the owner's choice: docs/constraint-solver-options.md.*

Construction first (lines, arcs, offsets, 2D Booleans, on a plane), then the constraint solver (C20). *The solver is
asked of Kerf (request 10, docs/kerf-solver-requirements.md); Swarf's constrained sketch row, dragging and inferring
constraints follow when it arrives. Kerf.Sketching 0.1.0-preview.1 arrived 16 November 2026; the plan for Swarf's side,
in seven parts, is docs/constrained-sketches.md (one row for the whole sketch; on branches until Kerf.Sketching is on
nuget.org). Part 1, the row in Core, done on preview 3.*

**.NET 11.** *Planned (owner, 15 November 2026).* Kerf's next version can optionally use .NET 11. When it ships,
Swarf moves to .NET 11 too, as one change:

- `net11.0` in `Directory.Build.props`, `net11.0-browser` in the browser head and `Kerf.Swarf.Viewer.Web`, and the
  .NET 11 SDK and `wasm-tools` workload in CI.
- First check that Avalonia's packages (C4) support .NET 11 on the desktop and in the browser, and that Kerf's .NET 11
  assemblies are the ones NuGet picks.
- Then run everything again: every test, headless and browser screenshots, and the desktop in a window. Repeat spike
  A's browser timings, to see whether .NET 11 narrows the browser's slowdown. Try the AOT build again (Kerf request 2).
- Update C4 and CLAUDE.md, which say .NET 10, in the same change.
- *Tried ahead (spike C, docs/spikes/c-dotnet-11.md):* the desktop and every test run on .NET 11 already. The browser
  head waits for Avalonia to move to SkiaSharp 4, whose WebAssembly builds suit .NET 11's Emscripten 6. Either wait and
  move together, or move the desktop first with two targets: the owner's choice.

**Regions: extruding what curves enclose, as in Fusion.** *Approved (owner, 15 November 2026). Built so far: face
and edge selectors work on sketches as on solids; picking a sketch's faces in the view offers Extrude (the toolbar and
the picks panel), and the Extrude row extrudes just the chosen faces. Done with Kerf 0.7.0-preview.1: the Regions row,
taking an outline, a sketch or a list of them, over Kerf's `MakeRegions`, with curves that enclose nothing named in a
warning on the row.* Today an outline must be one loop, and Close makes one face. Makers expect more: curves that cross, divide one
another or leave tails, with the enclosed areas ("profiles") to choose from.

- **Curves, not only loops.** Outlines can stay open: a Line and some Line to rows, never closed, is a curve. Shapes'
  edges count too.
- **A Regions row** takes a list of curves and outlines (a list block, C8, or rows by name). It gives a sketch whose
  faces are every region they enclose, from Kerf's `MakeRegions` (request 9). A dividing line makes two faces, and two
  crossing circles make three. Curves that enclose nothing are dropped, with a warning on the row naming them (loud,
  not wrong).
- **Choosing regions** uses what step 7 built for solids (C14). Face selectors work on a sketch as on a solid, so
  clicking regions in the view suggests a selector ("the faces inside the circle", "the leftmost face"). That's what
  the existing Extrude row, which takes faces, extrudes. Picking by number stays the loud last resort.
- **Extrude sketch** still extrudes every face. Extrude with a face selector extrudes the chosen ones.
- **The C# export** is `MakeRegions(…)` then the selector, as the sheet reads.
- **Until request 8 is fixed,** Close checks that the face it makes uses every segment, and is an error if not, since
  Kerf's `MakeFace` quietly drops segments outside its loop.

## Step 11. Claude and other assistants

*Approved, 15 November 2026 (C21, docs/assistants.md). Parts 1 and 2 done the same day: the assistant tools (with the
app state moved into its own project, free of UI), the marks in the sheet, the `swarf` command line, the Swarf skill,
reloading a file changed on disk, and a release workflow for the self-contained command line. Part 3 done too: the
desktop app as an MCP server on a local pipe, `swarf mcp` for Claude Desktop and Claude Code, the assistant's banner,
and setting up Claude's apps from the palette.* Claude designs
well with Kerf; this lets it design in Swarf, on a maker's ordinary Claude.ai plan, with the result editable by hand.

1. **The assistant tools** (`Kerf.Swarf.Assist`): reading the sheet as text, the operations from the registry,
   editing through the app's commands (one undo step a call), checking with loud errors, pictures from Kerf's renderer,
   files at given paths. Rows the assistant adds or changes are marked in the sheet, and saved with it, until the maker
   touches them or accepts them. Tested with xUnit like the rest.
2. **The `swarf` command-line tool and the Swarf skill,** for Claude Code: `show`, `ops`, `add`, `set`, `rename`,
   `delete`, `move`, `check`, `render`, `export`, on `.swarf` files. The skill teaches the sheet model and the habit
   of checking and rendering as it goes. The desktop app notices a file changed on disk and offers to reload it.
   Tried by hand on a few design tasks (a bracket, a plate of holes, a sketched link), improving the skill and the
   messages from what goes wrong. Published as self-contained single-file programs (Windows x64 and Arm64, macOS
   Arm64, Linux x64) on each GitHub release, needing no .NET installed, and shipped beside the desktop app.
   *The owner's minimum.*
3. **MCP for the running Swarf:** the desktop app listens on a local pipe; `swarf mcp` serves MCP over standard input
   and output and passes calls to it (or works on a file if Swarf isn't running). Live, undoable edits; the maker's
   selection and picks available to the assistant; a banner while one is connected; a palette command to add Swarf to
   Claude Desktop's configuration. Tested with the MCP SDK's client against a headless Swarf.
4. **The panel:** a chat panel in Swarf's sidebar, using the maker's own API key (kept in the platform's credential
   store) and the same tools through the Anthropic C# SDK's tool runner. The model is the maker's choice, with prices
   shown, and each conversation's cost is shown as it goes. It works in the browser version too, the only way to have
   an assistant there. A scripted showcase session, so it can be demonstrated without a live key.
   *Done on the desktop, 15 November 2026* (C21 says how it's built): the panel, the key in Windows Credential Manager
   or `ANTHROPIC_API_KEY`, the three models with their prices and the running cost, and the showcase, a recorded
   conversation whose edits run again for real. Tried for real: a link from a sentence for $0.13 with Opus 5.5, a
   rounded cube for about $0.06. Still to do: the panel in the browser version, and trying the macOS and Linux key
   stores.

**Pictures and PDFs in the chat (C21).** *Done, 16 November 2026 (owner's request):* attach a photo, a drawing or a
datasheet to a message; tried for real, Opus 5.5 modelled the sketched link from a picture and two sizes, close to the
original, for $0.32. Pictures from the web are deferred (C21 says why).

**Features that join, cut or intersect (C22).** *Done, 16 November 2026 (owner's request):* Extrude, Extrude sketch
and Revolve make a new solid or join, cut or intersect a target in the same row, the target found from the faces or
sketch, with the Booleans' loud checks. The sketched link example's boss joins this way.

**More of Kerf 0.7.0's operations** (owner, 16 November 2026: on `main` while Kerf.Sketching is released, in this
order). Kerf.Modeling 0.7.0 already has them; each is a pull request with hand-worked volumes, its C# export compiled and
run, and its loud cases. Those that make a solid take C22's Result and Target where it fits.

1. **Shell.** *Done:* `op.shell`, Kerf's Offset with openings: a solid hollowed to a wall thickness, inside (the
   outside kept) or outside (the inside kept), the chosen faces left open (the top by default). Picked faces offer
   **Shell** beside them and in the picks panel.
2. **Mirror and patterns.** *Done:* `op.mirror` (about YZ, XZ or XY, moved along its normal), `op.pattern-line`
   (a step and a count) and `op.pattern-circle` (a count, an axis, an angle: 360° all the way round), each with C22's
   Result and Target; a new row joins the solid it copies. A grid is a line pattern of a line pattern. *Since (22
   November 2026, phase 3's feature depth):* a Mirror about any plane, a Pattern round any axis, a Pattern in a line
   along any direction by a spacing (its step is gone), and `op.pattern-path`, copies along a path.
3. **Loft.** *Done:* `op.loft`, Kerf's Loft through a list of sketches placed one above another, smooth or straight,
   with C22's Result and Target. Fewer than two sections, a solid among them, or sections with different numbers of
   holes are errors, in Kerf's words where they're Kerf's.
4. **Text.** *Done:* `sketch.text`, Kerf's MakeText: the letters as a sketch (holes as holes), to extrude onto a face
   or into it. Liberation Sans, which Kerf ships, unless another installed font is named; a font that isn't there is
   replaced with a warning, and a character the font lacks or empty text is an error.
5. **Cone, torus and wedge.** *Done:* `part.cone` (a point or a frustum), `part.torus`, and `part.wedge` as a ramp with Z
   up (Kerf's Wedge narrows along Y; turned so its top is the top length long from the -X end). All centred on the
   origin, as the other primitives.

6. **Sweep.** *Done:* `op.sweep`, Kerf's Sweep of a sketch along a path: an outline (lines and arcs end to end) or
   edges picked on a solid or a sketch (**Sweep along** in the picks panel), which must join into one piece. The
   profile is drawn on XY about the origin, as for an extrusion, and moved to the path's start facing along it, unless
   it's left where it is (already placed). Optionally turning with the path (Frenet, for a thread's profile), with
   transformed, round or mitred corners, and C22's Result and Target. `outline.helix` starts a path for springs and
   threads.

7. **Draft, thicken and split.** *Done:* `op.draft` tilts a solid's faces about a neutral plane (XY, XZ or YZ moved
   by an offset), a positive angle narrowing it the way the plane faces; flat, cylindrical and conical faces only, and
   a zero angle is an error. `op.thicken` makes a sketch, or faces picked on a solid, solid: out, in or both ways,
   with C22's Result and Target. `op.split` cuts a solid with a plane and keeps the top, the bottom or both (two
   solids); nothing on the side kept is an error. Picked faces offer **Thicken**, and a solid's **Draft**.

Later: holes (from a constrained sketch's points, once those are merged).

## Release 0.1.0

*Never released* (owner, 12 December 2026): its candidates' work is in 0.12.0. *Planned:* see [release-0.1.0.md](release-0.1.0.md): a Windows installer, macOS on the MacBook, the multithreaded web
app, and the command line, from one tag.

## Release 0.2.0

*Released as 0.12.0* (owner, 12 and 21 December 2026: Swarf's version follows Kerf's from 0.11, and none of 0.1.0, 0.2.0
and 0.11.0 is released). *Planned:* see [release-0.2.0.md](release-0.2.0.md). `main` is 0.2.0 from 17 November 2026; 0.1.x is on
`release/0.1`. First: exploring a large sheet (collapsing, groups, what a parent row shows).

## Closing the gap, to 1.0 (owner, 19 November 2026)

*Written 19 November 2026, after an analysis of Swarf against Fusion, SOLIDWORKS, Onshape, FreeCAD and the maker-first
and code-first modellers, from their documents and from what their users say. This is the order of work from here to
1.0, and it comes before everything under "Later".*

**What the analysis found.** Swarf is ahead of every tool surveyed on what makers come to fear in their second year:
history that breaks quietly, and files a vendor holds. It is behind nearly all of them on what a maker touches in the
first hour: a sketch is drawn out of context on world XY, nothing is dragged, position is typed arithmetic, one hole
takes five or six nodes, nothing comes in and nothing can be measured. Users of every rival forgive missing features
and don't forgive a bewildering first hour. So the engine's ideas stay (the model at any node, selectors you can see,
errors as values, reordering that can't break the model, control flow and functions, the C# export, no modes, a
plain-text file) and the front door is rebuilt on them.

**The owner's terms** (19 November 2026):

- Remove anti-patterns early. The aim is a base with no bad or limiting legacy by 1.0.
- The file format and every integration may break. Old files need not load, and no migration is wanted before 1.0.
- Any convention may change, so long as the change is recorded in [conventions.md](conventions.md) and reported to
  the owner.
- Kerf may be changed by pull request where Swarf needs it (C5, the owner's decision of 19 November 2026).
- `release/0.1` is left alone: nothing here is taken back to it.
- The work is done by agents on branches, several at once, and the session that directs them reviews and merges
  their pull requests (CLAUDE.md gives the rule for merging).

### How the work is run

- **Lanes.** Four at most are open at once, and each owns its files: Core (the model, the file, the operations),
  sketching, the viewer, and the shell with the documents. Two pull requests that would meet in one file are done one
  after the other. There are no stacked pull requests.
- **Every pull request** branches from `main` and does one thing. A fault is first shown by a failing test. A change
  to the interface comes with headless screenshots. What it changes in the examples, `tests/files`, the guide, the
  assistant tools, the C# export and conventions.md changes in the same pull request, so `main` works after each one.
- **Review.** Each is read by the directing session, and anything that isn't small is also read by a reviewer that
  sees only the change and what it was asked to do. It merges when every check has passed and nothing conflicts. If
  `main` goes red, mending it comes before all else.
- **What tests can't judge.** Whether a drag or a sketch feels right is the owner's to say. Interface work merges
  without waiting, each with a note of what to try, and is changed afterwards if he finds it wrong.

### Where it stands

*As of 23 November 2026 (`integration/offline` at ea7d2cd1, after Group these; the file at draft 31). This section is kept up to date as pull requests merge: it is the one place that says what
is done, what is under way and what is still to do. The phases below say what each item is.*

**Done** (pull request numbers are Swarf's unless they say Kerf):

| Part | What | Pull requests |
|---|---|---|
| Phase 0 | The plan, the format 4 design, the audits, Kerf 0.9.0, the split of the large files | #146, #147, #148, #161 |
| Phase 1, format 4 | The file's groundwork (F1); one word per idea (F2); inputs by id (F3a); adding, deleting and duplicating say what they change (F3b); numbers keep their units (F6); errors and warnings are data (F8); the sketch solved from its nodes (S1); planes and axes are values (F9); a move never changes what a node uses, a splice asks, and paste (F4); a selector is an argument that knows its shape, remembers what it selected, and is filled by the graph it was made in (F5); one operation per idea, primitives on the bed and by diameter, the empty intersection an error (F10); the new selector rules, what a selector selected element by element (checked against the shape as it is now), a function's reference case, no selection chosen for the maker (F7); what a Sketch takes: a plane or a face, an origin, starting empty (F11); a run of joined steps moves whole, as the owner decided | #149, #156, #159, #164, #158, #157, #163, #167, #168, #176, #181, #182, #184, #186 |
| Phase 1, beside it | The palette finds things by the words people bring; the grid, origin and printer's bed; the desktop's autosave, recovery, recent files and remembered preferences; the browser builds compiled ahead of time; the web app's fallback; the guide made true to the app (its stale pages, the keys it didn't list) | #150, #151, #155, #152, #153, #154, #172 |
| Phase 2, begun early | Failures shown on the model and listed with the cause first; `check` in the app; measuring what is picked, from the exact shape, with pins that never show an old number; the small faults a newcomer meets (a Mac's delete key, one rule for whose keys are whose, words that promise nothing, tutorials followed by tests that read the pages); editing a sketch in the view (a dimension changed where it is, sizes typed while drawing, inference, every constraint from the canvas, what is still free, a legend); the sketch tools every rival has but four (a three-point arc, a centre rectangle, a polygon of any number of sides, fillet, mirror, trim, extend) | #165, #173, #175, #179, #183 |
| Keeping the work sound | Tests that don't depend on the clock; headless Chrome that starts or says why; research files ignored and files staged by name; this section | #160, #162, #166, #169, #170, #171, #174, #178, #180 |
| Kerf | Operations record what they made; failures in place of wrong or empty solids; the chamfer's time limit kept; failures and warnings carry codes, shapes and limits as data; an offset that leaves a face out, or loses material, fails (its cost accepted by the owner); the heap reading behind a flaky test of memory growth mended; offset options that did nothing removed (a breaking change); holes that take the part, so a hole goes through, starts on a face, cuts one way and fails when it can't be made (a breaking change) | Kerf #88, #89, #91, #93, #94, #95, #96, #97 |
| Phase 4, begun early | Desktop packages for Linux (an AppImage) and for Intel Macs, built and checked by the release workflow; a message that reports a failure or asks a question is never replaced unread | #177 |

**Done, but merged only on this machine.** GitHub became unavailable on 20 November 2026 (the owner's account was
suspended), so the work below was merged only locally, on the branch `integration/offline`, which stands in for `main`
until access returns. None of it has been built or tested on Windows or Linux, or in the browser heads: only on one
Mac. When access returns, each goes up as its own pull request, in the order merged (the order of the table), and its
checks on every platform come before anything else is built on it.

| Part | What | Branch |
|---|---|---|
| Phase 1, format 4 | Holes, tables and driven choices (F12): a Choice node can drive a choice; the Hole's `at`, `target` and `size`, its sizes rows of the document's own screw table (each figure checked against its standard), the maker's own rows kept in the preferences; export settings in the document; a hole that cuts behind its start warns how much | `format-4/holes-tables-choices` |
| Keeping the work sound | A fault in Swarf's own code is said, changes nothing it can help, is written to a log, and doesn't end the app; on a file, a tool's call that meets one fails and saves nothing | `fix/a-fault-in-a-command-is-said` |
| Phase 1, format 4 | The view goes straight to picking when a node is added with nothing chosen (V1), each pick's rule found with the pick, so the node always holds what the bar shows | `view/straight-to-picking` |
| Phase 1, format 4, and phase 2 | Model edges (F11b, file draft 13): a sketch held to edges of the model, following them step by step as the model changes, and saying when it can't, the C# export the same at any values; the model ghosted behind the sketch in sketch mode | `format-4/references-to-edges` |
| Keeping the work sound | Three quiet faults made loud: a pattern that adds nothing warns; a new Revolve turns about its sketch plane's own vertical, and a sketch across the axis is said; a Hole's advice uses the words on screen and a way that works | `fix/small-loud-fixes` |
| Keeping the work sound | This section, and C5, brought up to date for the work merged here; the requests for Kerf gathered and each checked against Kerf's `main` | `docs/where-it-stands-offline` |
| Keeping the work sound | A soak of every model Swarf ships before the format is frozen: each number a maker would change, changed one at a time, and what every node then says sorted (`SoakTests`, off unless `SWARF_SOAK=1`) | `test/soak-before-freeze` |
| Phase 1, format 4 | Quiet faults around sketches made loud: every id in a sketch means one thing, whichever tool gives it; curves that cross where they aren't joined warn, and a sketch with no face where one looks meant says why; a new Sweep after a closed sketch takes it as its profile; a missing input says the next step; a Hole's size errors in the inspector's words | `fix/sketch-loud-fixes` |
| Keeping the work sound | A test that failed once under load, and one like it, made deterministic (the cause not found); the sketch warnings' words | `fix/a-test-that-failed-once` |
| Phase 1, format 4 | Model edges after the soak: a sketch's model edges with no stored place are owed and filled, as a selector's memory is; free geometry is left where the solve leaves it, carried by the motion of what it is tied to | `fix/model-edges-after-the-soak` |
| Phase 1, format 4 | Operations after the soak: a counterbore or countersink that leaves no shoulder, or a head past the part's side, is said; a pattern's copies, a list's items and a join or intersection that do nothing are said, one code for each meaning; a loop's earlier pass isn't compared with the one remembered | `fix/operations-after-the-soak` |
| Phase 1, format 4 | A sketch's own axes (F9b, file draft 14): `{"sketch": "y"}` and `{"sketch": "x"}`, the Revolve's default, following the sketch onto any plane, its plane carried wherever that is exact | `format-4/a-sketchs-own-axes` |
| Phase 1, format 4 | The made-by step (F14, file draft 15): of a selector's own shape, the edges or faces a node made, by Kerf's record, offered first by the rule finder, and an error with a code wherever it can't answer | `format-4/made-by` |
| Phase 2 | The rest of the model ghosted behind the selected node (Model, G), and a colour and an eye for each body | `view/the-model-behind-the-selected-node` |
| Keeping the work sound | A rename rewrites every path that names the node, in the same undo step, and says what it can't follow | `fix/a-rename-rewrites-paths` |
| Phase 2 | A key is the focused control's first, by one rule and one table; deleting in sketch mode asks as any delete does; a waiting question is kept true | `fix/keys-go-where-the-focus-is` |
| Keeping the work sound | An edit's cost on a large graph grows with the graph, not its cube: a rename at 1,600 nodes in milliseconds, where it took seconds | `fix/an-edits-cost-on-large-graphs` |
| Keeping the work sound | This section again; two stale statements put right; Kerf requests 28 to 30; the proposed conventions that describe merged work settled, those for the owner left proposed | `docs/where-it-stands-offline-2` |
| Keeping the work sound | A sketch's solve is served from the cache, so an edit no longer works out everything after a sketch (at 1,222 nodes, 404 operations and 64 s became 2 and under a second), with warnings in every key; one count of depth, by the writer's walk, for the edit check, fills and saves, so no document saves that won't open | `fix/a-sketch-is-not-worked-out-twice` |
| Phase 2 | A double-click on a sketch's lines, or its row, enters sketch mode on it; what used a removed entity is left missing, saying it was deleted; a sketch's problem names every dimension left without its value | `view/into-a-sketch-and-small-faults` |
| Phase 2 | Every control has a true name for assistive technology, from one source, in the glossary's words, and a test keeps it so; what is heard is said once, from one place; the graph is a real list whose rows are kept from build to build; a question moves no focus, and only the first Tab after it goes to its answers (C26, proposed) | `fix/names-for-assistive-technology` |
| Phase 3 | Feature depth (file draft 16): an Extrude up to a face and through its target, and its taper, going only as far as the outline keeps its shape and checked again by the built solid's volume; a Chamfer of two lengths or a length and an angle, on a first face picked; Scale, the same in every direction; what a node refuses, its exported C# throws in the same words (C22's notes, proposed) | `feature/extrude-to-a-face-taper-chamfer-scale` |
| Phase 1, format 4 | One word for how far a feature goes (file draft 19): the Hole's Ends is its Extent, as the Extrude's is; a taper's refusal chosen by which check failed, not by its words; the graph rows' oracle reads the kept shell too | `fix/one-word-for-extent` |
| Phase 2 | Ellipses and splines in a sketch (file drafts 17 and 20): drawn with their own tools (the spline steered by its control points), held, saved, made into faces and exported; Revolve, Sweep, Offset, Loft, round corners and the sketch Booleans on them; a tool's helpers go with their curve; a taper of them checked by its volume, lofted sides too | `sketch/ellipses-and-splines` |
| Phase 3 | Export and the slicer (C27, proposed): the tolerance a distance in millimetres, 0.01 mm for a new document, every mesh checked; each body its own named 3MF object, what is hidden left out and said; Open in slicer on the desktop; SVG and DXF of a sketch or a flat face; one writer for the app, the command line and the assistants' new `export` tool, the same bytes from each | `export/tolerance-bodies-slicer-and-2d` |
| Keeping the work sound | The taper's guard never silent (`swarf.taper-unchecked` where it can't check) and its refusals true; what a message's words decided is decided by typed values; a closed spline crossing itself at its own join is said; Kerf request 35 | `fix/taper-words-and-chosen-by-words` |
| Phase 3, begun early | Suppress (F15, file draft 21): a step switched off without being deleted and back on as it was, by a delete's own rule; what that would leave with nothing off with it, never an error; said in the rows, the view's bar, every export, `check` and the tools; nothing remembered through it | `format-4/suppress-a-node` |
| Phase 2 | Patterns and offsets within a sketch (file draft 22): nodes of their own, their copies worked out at each solve and real geometry for all that follows; a copy held to what moves its own original refused, one way, honestly; an offset that keeps its distance from the whole chain or is refused | `sketch/pattern-and-offset` |
| Phase 3 | Several nodes selected at once (C15, D2's "Several selected", proposed): siblings selected by Ctrl+click, Shift+click, Shift+arrows and Ctrl+A, one of them the primary the view shows; deleted (one question, what each hands on worked out for them all), suppressed, duplicated, copied and pasted, and moved together, each in one undo step; seen and heard as one selection; the assistants' delete, duplicate, suppress and move taking several | `graph/several-nodes-selected` |
| Phase 3 | Import (C28, proposed; file draft 23): STEP as solids, STL as a mesh with its health and Mesh to solid, SVG and DXF as sketches at true size; the file kept in the document or by its path beside it, read by the head, never by the evaluator; the app, `swarf import` and the assistants' `import` tool alike | `import/step-stl-svg-dxf` |
| Keeping the work sound | Exported C# refuses and warns where the app does, by the app's own codes, checked by one sweep of every kept file's exported code against its graph; typed throughout, no `dynamic`; a maker's program carries only what it uses, every helper in a nested class (C9, proposed) | `fix/the-exported-code-refuses-where-the-app-does` |
| Phase 3 | Feature depth, patterns and mirrors about any plane or axis and along a path (file draft 24): a plane between two faces, a sketch's plane, an axis along a direction, a sketch's own axes and a flat face's normal for any operation; Pattern in a line by a direction and a spacing; Pattern along a path, by count or spacing, kept or turned (C22's notes, proposed) | `feature/patterns-and-mirrors-about-anything` |
| Phase 3 | Reaching things from where you are (C15, C17, C26, proposed): a menu where a maker points (a node's row, several, a pick, a vertex, empty space, sketch mode, a problem, a body), every entry the palette's own command or a pick's own action, with its key and why not; Sketch here and Hole here, the hole snapped to a centre on the face and held there by rule, or fixed where clicked; every command's key changeable on the keys page, clashes asked about, five added (Shift+S, E, F, H, V; settled by the owner on 24 November 2026, with Shift+I for a sketch's Pattern in a line); navigation presets, the wheel's choices and a pinch | `view/reaching-things-from-where-you-are` |
| Keeping the work sound | Follow-ups after the phase 3 reviews: what an edit leaves unused found in one sweep of each block (linear on branchy graphs); a path pattern's doubt about its start reaching a hundredth of the path; a taper of straight sides Kerf can't offset checked by Swarf's own offset; import's words for crossing outlines, and the most shapes united brought to about 2.5 s; an export's outcome shown at once, never behind a message waiting; a sketch whose curves cross written as its curves as drawn; this section | `fix/follow-ups-after-the-phase-3-reviews` |
| Phase 3 | Handles (C15, C17, proposed): a parameter declares where its handle is (`Parameter.Grips`), and the view draws an arrow along a length, across an edge or a ring about an axis for it, dragged with the model following (worked out beside the store, the cache shared), snapped by unit and zoom, one undo step when let go, Esc leaving the file as it was, Tab or a figure typing it at the handle, the arrows nudging it; an Extrude's Distance, a Fillet's Radius, a Chamfer's Length, an Offset's Distance, a Move's By, three angles and a line pattern's Spacing; a solid's arrows add a Move after it, and a Move's own edit it | `view/handles-and-placement` |
| Phase 3 | Print checks (C29, proposed; file draft 27): will it print, in one place: the bed's fit, overhangs past 45° from vertical split truly on curved faces, bridges held at both sides, and walls thinner than two nozzle lines measured by rays, drawn on the part with the bed under it; which way up the part prints kept in the document as the face set by Put on the bed, found again each time and said when in doubt, and every STL, 3MF and STEP export turned onto it, resting on the bed, and saying it; the printer's figures kept on the machine; the app, `swarf print-check` and the assistants' `print_check` alike, and an export noting a fresh result's findings without ever waiting on the checks | `check/overhangs-and-thin-walls` |
| Phase 3 | Place against (C15, proposed; file draft 26): "put this on that face" and align as one node, `op.place-against`: a face of the part against a face of another, On it, Flush with it or Axes in line, held by both faces' selectors so it follows the other part; Turn, Slide, Along and Gap by handle, snapping to named positions; loud where the faces don't fit, the parts overlap or two parts are each placed on the other | `view/placement-and-align` |
| Phase 3 | The triad (C15, C17, proposed): Move in the view's arrows, squares and rings on any solid or mesh, editing a Move or a Rotate where the node is one and adding one after it otherwise; a Box's sizes and a Hole's Depth by handle (the Depth when asked for); a handle shown unasked gives way to the model | `view/triad-rings-and-squares` |
| Phase 3 | Threads and insert pockets (file draft 29): a threaded Hole and a Thread on a cylinder, real ISO 68-1 geometry with an allowance so a print fits, checked by Pappus and measured; a Hole that is a pocket for a heat-set insert; thread and insert tables in the document; a Mirror of a threaded part warns (C22's notes, proposed) | `feature/threads-and-insert-pockets` |
| Phase 3 | 3MF and a reference image (C28, proposed; file draft 30): a 3MF as meshes, each body its build places named from the file, its transforms and unit applied and said, every piece of work bounded first; a PNG or JPEG on a plane to draw over, scaled by two points and their true distance, never part of the model | `import/reference-image-and-3mf` |
| Keeping the work sound | A solid turned, moved and joined meshes closed (Kerf request 47): every welded mesh of a solid is its as-drawn mesh moved, so its STL, 3MF and print checks are closed (C27) | `fix/mesh-moved-joined-parts` |
| Phase 3 | Nut traps (file draft 31): a Hole of Kind Nut trap, a hexagonal pocket for a hex nut from the document's nut table (ISO 4032, ISO 4035, ISO 273 medium) with the allowance and the bolt's hole through it, from the face, the far side or a side by a slot; sacrificial or stepped bridging for printing it upright; the print checks saying a ceiling with a hole through it, a ceiling held on two sides that meet and a flat skin truly (C22's and C29's notes, proposed) | `feature/nut-traps` |
| Keeping the work sound | Every program compiles methods with loops optimised from the start (C4): .NET 10's on-stack replacement on arm64 overwrote a vector in the print checks after a few runs, which the nut traps' review had worked round in one method | `fix/jit-osr-centres` |
| Phase 3 | Group these and Ungroup (C7, C15, proposed): Ctrl+G and Ctrl+Shift+G, never changing the model, what is written again said; a value the selected nodes share shown once, *mixed* where they differ, typed once for all; the face on the bed followed through a group (C29) | `graph/group-these` |
| Keeping the work sound | The quiet cases made loud: a pattern's copies apart from their own solid, and pins that cut blind holes from below, said; a pick on a solid in a group used by a path into it; a Move with a reference in its By given handles for its figures; exported C# checking each selection against what it remembered, by the app's own comparison; a thread one print finding in its own words; the holes how-to, this section and the Kerf requests brought up to date | `tidy/quiet-cases-and-documents` |
| Phase 3 | Check fit (C30, settled by the owner on 1 December 2026; no file change): whether the bodies of a design overlap (the volume shared, from Kerf's exact intersection), touch (the area in contact) or come closer than the least gap wanted between parts printed together (0.2 mm, a preference beside the printer's figures), gaps from Kerf's exact distance; a thread in its tapped hole and a nut in its trap said as their own fit from their allowance; pairs judged first by their boxes, at most 100 intersections and 500 distances a run, every pair not checked said; meshes on their triangles, said; a panel beside the print checks, `swarf fit-check` and the assistants' `fit_check` alike, never on export | `check/interference-and-clearance` |

**Format 4:** every step is built but the freeze ([format-4.md](format-4.md) has each), and the file is at draft 31
(nut traps' `nuts` table; 30 was the reference image's, 29 threads', 27 the print checks' `settings.print`).

- **F13, closing the window:** the draft counter goes, the kept files are fixed, the promise is written down. Not to
  be done while GitHub is unavailable: the freeze fixes the kept files, which must first pass on every platform.
- Before it, the owner's answers to the questions that would change the file (below, for the owner: "Format").

**Waiting for a Kerf release** (Swarf builds on Kerf 0.9.0; Kerf's `main` has Kerf #93 to #97 beyond it):

- Swarf's Hole switched to Kerf's `CutHole`, `CutCounterBoreHole` and `CutCounterSinkHole`, with no change to the
  file (F12 lists what the switch touches). Until then a through hole drills both ways from its face, and a hole to a
  depth also cuts the same depth above it; where that takes material away, the Hole warns
  (`swarf.hole-cuts-behind`).
- A limit said as a number ("at most 10 mm"), and Kerf's warnings shown by their codes (Kerf #93, request 14), where
  today Swarf shows Kerf's words.

**Still to do beyond format 4:** phase 2's loose ends: a sketch's patterns' and offsets' sizes aren't yet shown as
dimensions in the view, and copies don't take part in the solve (Kerf request 36; **before 1.0**, owner, 3 December 2026); a spline through the points clicked
waits for Kerf request 33, and nothing draws an elliptical arc yet. Phase 3: of handles and placement, the triad aligned
to a turned part's own axes, a second ring on a Rotate, a taper's angle by handle, edge-on-edge and point-on-point
placement and a mesh as the part placed; of holes and threads, a run-out at a bolt's shoulder and inch nuts; of the print
checks, a printer's named profiles (after 1.0) and the checks on an imported mesh; of reaching things, Hole here at
several points and the menu drawn over the view in the browser; of feature depth, showing every selected node's result;
of import, a mesh in a Boolean (Kerf requests 37 and 38), a drawing made editable as sketch geometry, tracing a picture
and a 3MF's bodies hidden one by one. Phase 4 but for the packages, which wait to be tried on real machines.

**Known and not yet fixed:**

- Kerf 0.9.0 gives the faces either side of an edge its points 1e-15 mm apart once a solid with placed faces is turned
  (Kerf request 47). Swarf works round it (23 November 2026, C27: every welded mesh of a solid is its as-drawn mesh
  moved, and nodes within 1e-12 of the model's size are one point), so its STL, 3MF and print checks are closed; Kerf
  still owes the cause. The view never showed it.

- Adding a node (from the palette, a pick's action, a key) empties the view while the new node is worked out, so the
  next scene is a first scene: the camera is fitted afresh from the isometric default, and about 50 frames are drawn
  with nothing in them. On the base too; a handle that adds a Move keeps its scene and camera (C15's handles), nothing
  else does yet.
- The multithreaded web build sometimes hangs at start-up in headless Chrome (a deadlock inside the .NET runtime,
  [web-app.md](web-app.md)); to be reproduced in an ordinary browser, and the single-threaded build made the default
  if it holds.
- `tools/browser-screenshots.mjs` times out and leaves Chrome running.
- The model's own hidden-edge dashes look unbroken along one diagonal on screen.
- Kerf: the offset engine itself drops a grown hole's face (Kerf #94 catches the wrong result; it doesn't mend the
  engine); shell, thicken, sweep and a tapered extrude record no history, so "made by" can't name them; a model of
  shaft gauges once came out with one face fewer on a macOS runner, and has not been made to do it again in about 590
  builds; a tangent join (`JoinKind.Tangent`) is not built: in 2D it quietly gives mitres, and in 3D it fails without
  saying why (Kerf's decision 1960 leaves it to the owner); one recipe of chamfers and fillets on a box makes a solid
  whose volume Kerf can't confirm (now a request, which still wants its example); a tilted hole started on a narrow
  flat face, a chamfer's, cuts whatever lies under that face's plane (the owner: leave it); a rounded rectangle whose
  corners can't fit gives one finding or another depending on how it was drawn (request 28); moving a shape that has
  been moved many times costs more each time (about 3 ms a move after a few hundred, from about 1 ms), Kerf's by the
  look of it.
- Keys: a click on the view takes the focus in the browser too, tested headless, not yet in a real browser; and there
  the browser head queues pointer events for a frame, so a key typed within that frame of a click goes to the old
  focus (not fixable without the page calling .NET, which the multithreaded build forbids). On Windows, Ctrl+Shift
  switches the keyboard layout where more than one is installed, which a Ctrl+Shift drag may meet (pressed and let go
  with no key between); the palette's "Move the node alone" commands and Ctrl+Shift+arrows do the same without it.
  Which keys, the owner's question.
- The browser's viewer may take a mouse's back and forward buttons as the right button (`webgl.js`, line 20): to check
  in a real browser ("Keys and navigation, before 1.0").
- Place against in a List (C15's "in an item's place", 23 November 2026): a part that is an item of a List or a Group
  and uses another item of it (a Rotate of the lid, in the List with the lid) can't be taken out for the placed one to
  take its place, so the List then holds both the part as it was and the placed one. The edit says so, why, and what
  to do (hide or suppress the one as it was, or draw it outside the List), never quietly. The owner has ruled (24
  November 2026) that every node of a List stays an item: such a List is now also warned of for as long as it holds the
  part twice (`swarf.part-again`, C8), and Edit it in place answers it wherever the part can leave the List.
- Exported C# (C9, the sweep's known faults, 22 November 2026): a model edge the model can't give and nothing is held
  to throws where the app leaves it out and warns (`problems/model-edge-gone-held-to-nothing`); an ellipse with no
  axis and a selector Kerf can't follow throw Kerf's words where the app says `swarf.drawing` and `swarf.bad-selector`;
  a mirror onto itself keeps `swarf.join-nothing` where the app says `swarf.mirror-same`; the export refuses a made-by
  step whose selector is of a step off, which the graph follows; and the app's checks C9 lists as not in the code, by
  harm: silent and wrong (pinned) a solid with no volume, a Number given another kind, a split keeping nothing, a sketch
  turned about an axis it crosses, the Hole's sizes, a sketch's points or open curves in a Boolean. A program that
  combines a list of solids carries about 200 lines of the Booleans' checks; one Boolean of single solids about 95. The helpers written as text beside their app code (Holes,
  Planes, Swarf's steps, a model edge's) throw the app's codes in shorter words.
- Export (C27): a mesh's 3MF or STL is checked closed and facing out, but nothing checks it against a slicer itself (none runs here); Open in slicer's
  paths and starting are tested only against the stand-in launcher, and nothing of it has run on Windows or Linux.
  A slicer folder owned by another user is refused by the owner-only step, which no test reaches (it needs a second
  user).
- Assistive technology (C26; every control is named now, and a test keeps it so): nobody has heard Swarf on a real
  screen reader (VoiceOver, Narrator, Orca), only through Avalonia's peers headlessly, so whether the announcements and
  the graph's selection are spoken is unknown; on Linux, Avalonia's bridge has no live regions, so announcements likely
  aren't heard at all; the graph's rows can't take the platform's focus (Avalonia can't move it to a row that doesn't
  hold the keyboard's); the model's own faces, edges and vertices can't be reached one by one, so picking, choosing in
  the view and drawing a sketch need a pointer; the web app draws to a canvas and gives a screen reader nothing
  (Avalonia 12.1.6's browser head has no accessibility tree); the VS Code viewer's controls (`Kerf.Swarf.Show.View`)
  aren't named.
- Tapers: Kerf 0.9.0 can't taper sides that are free-form curves, so many of a font's letters can't be tapered (request
  31); past where the outline changes shape (a side shrinking to nothing, a gap closing) Kerf builds a solid that
  crosses itself and calls it valid, so Swarf refuses a taper past there (request 32). A profile of straight sides Kerf
  can't offset (the letters X and x) is offset by Swarf itself and checked; `swarf.taper-unchecked` is left where
  neither offset can be made, and where an arc meets a corner and the volume guard can't settle its own error.
- Sketches: what a crossing does to faces is said, not prevented (a profile that turns inside out as it follows its
  model edges warns, and its faces are still Kerf's regions). A sketch keeps every region its crossing curves make,
  where a file's reader keeps what a cutter reads (even-odd): exported and read back, the curves and most faces are the
  same, but a region inside none of the curves (the middle of a ring of overlapping circles) is a face only in the
  sketch.
- Import: filled shapes touching or overlapping whose uniting is estimated, from their pieces, to take more than about
  two and a half seconds are refused, saying so (2,000 circles in one piece among them; a QR code of 77 × 77 modules
  comes in); outlines with no fill crossing one another more than 3,000 times are refused, saying so.
- Model edges: a line edge turned about a half turn can't be told from one that hasn't turned (no second witness in
  Kerf 0.9.0; request 22), so what is held to its ends may be at the other end with nothing said; between 135° and
  225° its ends are named the other way round. Free geometry tied equally near to two edges is carried by their mean.
  Two answers of a sketch less than 0.01 mm apart can't be told apart by following (request 24; **before 1.0**, owner, 3 December 2026).
- New nodes after a new Sketch: a Revolve on a box's top face turns about an axis lying flat on the face (its sketch's
  vertical, as the rule says). A new Hole after a sketch of faces with no points takes it as At and says only "Hole
  needs Target" with the generic advice. A new Sweep after a profile sketch and then a path sketch takes the path and
  asks for the profile, though it is just above (filling it would be choosing for the maker, D7).
- Holes: the seat's probes have blind spots: a gap under the seat narrower than the 22.5° between two probes or thinner than
  the half millimetre between two depths, anything nearer the hole or the head than half way, and the part ending
  sideways between two probes at the head's radius. Over an existing bore on the hole's axis, an overhang past the side
  is said as a thin shoulder, with thickness advice that doesn't fit; so is a counterbore breaking into a tube's bore;
  on a rod narrower than the head, the advice names moving the hole first (C22).
- Patterns and Booleans: a row's or a ring's copies that overlap are joined into one lump without a warning (the owner's
  question, below), which the nodes' own words now say; a pattern's check that its copies land on the solid costs about a
  fifth more where they truly do, on a heavy part. A pattern's blind holes from below (`swarf.cut-blind`, 23 November 2026)
  are judged along Z only, on the line through each copy's middle, so copies cut in from a side, or ones whose middle
  isn't in them (rings), are never said; pockets in an underside a pattern cuts on purpose are said too (the pattern as a
  New solid with a Cut after it, or a Hole to a depth, makes them without it). A Cut node never says it, as what it cuts
  from below is cut there on purpose (an open-bottomed enclosure, a magnet's recess, a slot).
- Selectors: a made-by selection works only on the node its selector is of (another is `swarf.made-by-elsewhere`), and
  what Kerf counts as "made" can surprise (D5's table: a boss flush with a plate's corner "makes" the plate's side
  faces there, and a join's answer depends on the order of its operands; request 27); a made-by selection that follows
  rightly still warns when what it made moves, as any remembered selection does. A selector in a loop whose remembered
  pass no longer runs can't be checked, and says so (`swarf.selection-pass-not-run`; D6's open point).
- The view: a body that only moved counts as another body (a hidden one is shown again, said), until Kerf says which
  solid became which (request 30); a change that keeps a body's volume, bounds, counts and balance is taken for the same
  body. The ghost goes while a result is worked out and comes back when it's done (honest, though it flickers; kept).
- Edits: each thread keeps the lookups of the last eight graphs it asked about, and the graphs, until it asks about
  eight others. On a graph holding an id twice (which no file can), every edit and move is refused as a fault in Swarf;
  the assistants' addresses (`Addresses.Find`) then still find one of the two by name, and may say something misleading
  about it before the refusal.
- SVG and DXF of a sketch (C27): crossing ellipses, and a spline cut by a line, are still written as the pieces Kerf
  split them into, and two crossing ellipses don't come back (5 faces of 190.45 mm² in the sketch; none from DXF, one
  of 129.33 from SVG).
- Pattern along a path: 1 mm inside a loop's corner, on its diagonal, the start warning names a 2 mm swing, while 0.2
  mm inside says nothing (the reach rule against two nearly equal places close round the corner).
- Tapers: the advised figure is conservative (for X at 20°, 18.63° advised where 18.65° fits).
- Tests: the drags in `MoveTests` and `RunMoveTests` press at points worked out from the layout, as the inspector's
  checkbox test did until the safety net's work mended it (`Pointing.On` is the remedy); one guide picture, the sketch
  tools' extend, has not been looked at. A test that failed once under load
  (`Two_picks_in_quick_succession_then_Enter_keep_the_rule_for_both`) had its cause looked for and not found; it and
  one like it were made deterministic.
- Once GitHub has acted on the owner's request, the commits removed from history on 20 November 2026 will no longer be
  served through old pull requests.

**For the owner to decide or do.** Everything still *proposed* that he hasn't ruled on, one line each, grouped;
[conventions.md](conventions.md) has each in full.

*Keys and clicks* (C15, and C7 for moving; C26 for questions). *Settled by the owner, 24 November 2026: every key
proposed is accepted* (`keys/settled`): Shift+S Sketch, Shift+E Extrude, Shift+F Fillet, Shift+H Hole, Shift+V Move;
Shift+C Ellipse and Shift+L Spline in a sketch; Shift+I Pattern in a line in a sketch (built with the ruling, a key the
maker can change); Ctrl+G and Ctrl+Shift+G group and ungroup; Ctrl+E suppresses; Ctrl+Shift+Up and Down move one node
without its run (Alt+Up and Down move the run); click, Shift+click and Ctrl+click (Cmd+click on a Mac) select one node,
a range, or add one, with Shift+Up, Shift+Down and Ctrl+A beside them; on a Mac Ctrl+click opens the menu, as the Menu
key and Shift+F10 do everywhere. Still for the owner:

- ~~Every command's key changeable, kept on the machine, a clash asked about; five navigation presets (the wheel reversed,
  zooming to the middle, a scroll that pans among them).~~ *Settled* (owner, 1 December 2026, D1 to D10: conventions.md
  C15's keys and navigation), with three layers, contexts, several keys, fixed keys by head and context, Swarf's own
  mouse as Onshape's, six presets and four key sets, Enter to repeat and a first-run question.
- ~~Swarf's own keys, the common core, and the Fusion, Onshape, SOLIDWORKS and FreeCAD sets (C15, *proposed* 1 December
  2026).~~ *Settled* (owner's keys batch, 1 December 2026), with the view's roll before 1.0 (C15).
- ~~What a double-click does, one meaning in each place (C15's table), and a double-click on the model the host's first (C17).~~
  *Settled* by use (owner, 6 December 2026, conventions.md's triage).
- A question moves no focus, and only the first Tab after one goes to its answers.
- ~~An export's Cancel, result and warnings shown at once, before a message waiting to be dismissed, never over a question.~~
  *Settled* by use (owner, 6 December 2026, conventions.md's triage, C23).

*Decisions reversed or open:*

- ~~A hidden body is left out of an export, said, with a button to export it too (C27, reversing C17's "exported").~~
  *Settled* (owner, 6 December 2026, conventions.md's triage, choice 5 (a)), as built.
- Whether export should take, as the view's ghost does, the last node that gives a part where a graph ends in a sketch
  or a number, and whether a helper solid left at the end counts as the model (C17, D20); the model's end, and the
  surroundings drawn after the model in every frame, are C17's proposals beside it. *Settled* (owner, 6 December 2026, conventions.md's triage, choice 3
  (b)): with nothing selected, export and `check` take the model's end and say which node they took where it isn't the
  last; a selected node is exported as now. Built the same day (`ModelTaken`, through `Exports.Items`, the command line
  and the assistants; C17), with the owner's two rulings on its review: a selected node the format can't take is
  refused, and an imported mesh counts as a part. The model's end and the surroundings' order *settled* by use.
- Whether a Pattern in a line or round a circle should warn when its copies overlap, as along a path they do (one
  argument, `overlaps:`, in `Patterned`): today four 10 mm cubes 5 mm apart become one 2,500 mm³ lump, unwarned, as the nodes' own words say.
- A selector in a loop: remember every pass, or its first, so changing a count never leaves it unchecked (D6's open
  point, C14; it changes the file).
- The made-by step as built, of the selector's own node only, as what is frozen (D5, C14; its form leaves room to follow
  a maker further), with what Kerf counts as "made" (D5's table). *Settled* (owner, 6 December 2026, conventions.md's triage, choice 1 (c)): as
  built, but **the freeze waits** until S-3 (made-by followed through later steps, lifting `swarf.made-by-elsewhere`) and
  S-20 (the steps "derived from", "parent of" and "where … meets") are built, before 1.0, in case they change its form.
- ~~The exception to his settled decision 2 in [sketch-nodes.md](sketch-nodes.md): a path sketch that crosses itself or
  looks meant to close warns (C20).~~ *Settled* (owner, 6 December 2026, conventions.md's triage, choice 8 (a)); decision 2 holds for a path that is
  genuinely open.
- ~~The least shoulder of 1 mm under a screw's head (`swarf.hole-shoulder`), and a fixed axis off a sketch's plane warning
  (`swarf.axis-off-plane`) (C22's notes).~~ *Settled* (owner, 6 December 2026, conventions.md's triage, choices 6 (a) and 7 (a)), as built.
- ~~What an export writes besides (C27): a new document's tolerance 0.01 mm, a body named by its node's name in a 3MF,
  Open in slicer's file written over each time in Swarf's temporary folder.~~ *Settled* (owner, 6 December 2026, conventions.md's triage, choice 2
  (a)), as built, with 15°.
- ~~The logo (C16).~~ *Settled* for now (owner, 6 December 2026, conventions.md's triage, choice 10 (a)); it may be looked at again in the
  user-acceptance testing.
- What Kerf should do with a tangent join: refuse it, or give mitres and say so (Kerf's decision 1960).

*Rules proposed as built, for the owner to confirm:* *Settled* by use (owner, 6 December 2026, conventions.md's triage), each that conventions.md
still had *proposed*.

- C15: Group these and Ungroup never change the model (a reference to the group's shape node becomes the group, any
  other a path into it by name, a node named on demand where a path needs it; what would change the model refused,
  nodes not side by side included, never gathered); C9: a graph whose result is a group gives its shape from the
  exported Build, as everything else does; in a List a group is one item,
  so the List holds fewer (refused where it is used whole); a value the selected nodes share shown once, *mixed* where
  they differ, plain figures and choices only.

- C7: Suppress, by a delete's own rule, and off as a third outcome beside a result and an error (C12); a graph holding
  one id twice refused, never edited; a delete reaching a sketch's geometry by a path's name.
- C9: exported code refuses and warns where the app does, by the app's codes; a maker's program carries only what it
  uses; the sweep tells apart what measures the same.
- C11: an option most nodes never change tucked under More options.
- C12: a sketch's solve cached as an operation is; a key holds everything the work reads, warnings included; a warning
  on the node that owns it; a fault in a solve is a fault.
- C13: two limits on nesting (32 blocks deep, the file's JSON 256 levels), one count of it.
- C14: a loop's earlier pass isn't compared with the one remembered.
- C15: several nodes selected at once, siblings only, one of them the primary the view shows.
- C20: ellipses and splines as built (the spline steered by its control points); a tool's helpers go with their curve;
  a sketch's patterns and offsets as nodes, one way, honestly.
- C21: `sketch_remove` leaves what used what it removes missing, as a delete does.
- C22's notes: feature depth (Up to a face, Through, Taper, the Chamfer's kinds, Scale); the taper's rules (the shape
  kept, the volume guard, a profile of straight sides offset by Swarf, `swarf.taper-unchecked`); the Hole's Ends renamed
  its Extent, keeping its keys; patterns and mirrors about anything and along a path; a path pattern's doubt about its
  start reaching a hundredth of the path.
- C23: the store raises any failure of the evaluator through `Faulted`.
- C26: names for assistive technology from one source; a suppressed row said in its words; the graph a list of several
  choices.
- C27: what an export writes; a sketch written as its curves as drawn.
- C28: what an import reads and gives, and its bounds (uniting bounded by its estimated cost, about 2.5 s).

*Limits that wait for Kerf* ([kerf-requests.md](kerf-requests.md), each to be passed on):

- 15: a release of Kerf #93 to #97; until then no limit said as a number, Kerf's warnings by their words, and a hole
  drilled both ways (said).
- 16: an export deflection in millimetres; until then a small feature on a large part is meshed far finer than asked.
- 17: partly and wholly redundant told apart as data; sketch mode counts freedoms before and after instead.
- 18: Perpendicular from exactly parallel lines, and a conflict's message with a name missing; both meet the maker as is.
- 19: a sketch's free motions; "N free" shows an arrow per free coordinate, not per direction.
- 20: whether two edges meet smoothly; Swarf judges it itself for the chain step.
- 21: a chamfer and fillet recipe whose volume can't be confirmed; still wants its example found again.
- 22: which end of an edge is which; a model edge turned a half turn can't be told from one that hasn't.
- 23: how loosely an ambiguous sketch is placed, as a number; following leaves what is loose out of its trust.
- 24: how close a sketch's nearest other answer is; two answers within 0.01 mm can't be told apart.
- 25: a side for a distance that leaves zero; a point given a distance from 0 may land on either side, unsaid.
- 26: following fixed geometry step by step in Kerf; Swarf's own `SketchFollow` does it meanwhile.
- 27: what an operation made, followed through later ones; made-by answers only of the maker's own result.
- 28: the fewest constraints that can't hold together, by id; impossible sizes give two findings by how they were drawn.
- 29: where a profile's curves cross; Swarf finds them itself (`Crossings`).
- 30: which solid became which; a body that only moved is taken for another (a hidden one shown again).
- 31: a taper of free-form sides; many letters can't be tapered, and where Kerf's loft is inexact the taper is refused:
  at a corner a free-form side meets, and in some smooth free-form profiles too (a stretched closed spline, a blob, D).
- 32: a taper past where the outline changes shape; Swarf refuses it, and where Kerf can't build it says only that.
- 33: a point held on a spline at a parameter; the Spline tool is steered by control points, not through clicked points.
- 34: revolving a free-form side touching the axis; refused in Swarf's words, a hair off the axis advised.
- 35: the regions of many overlapping curves quickly; a sketch of 100 overlapping ellipses takes about 0.6 s a solve.
- 36: a copy held as an image of another in the solve; a sketch's copies are fixed while it solves, and a dimension on
  one can't drive the spacing.
- 37: readers for SVG, DXF and 3MF; Swarf reads SVG and DXF itself, and no 3MF.
- 38: Booleans and measuring with a mesh; answered in Kerf 0.10.0-offline.19 and taken 4 December 2026 (`feat/meshes-in-booleans`): a closed STL is cut, joined and drilled as its solid.
- 39: a binary STL of 10,800 triangles reads as none; Swarf hands Kerf such a file again as text.
- 40: a STEP written "in inches" holds millimetres labelled as inches; Swarf exports in millimetres.
- 41: a wire and a face of many edges in near-linear time, and stoppable; an outline past 6,000 lines is refused.
- 42: frames along a wire at given lengths; Pattern along a path carries its own frames and finds corners itself.
- 43: a point a hundredth of a millimetre into a cut thread's groove is said to be in the solid; Swarf measures threads by
  distance instead, and Kerf's own Booleans of a tapped plate and a bolt are misled by it.
- 44: a cone and a helical solid cut in one go give an invalid result; Swarf cuts a thread's lead-in second.
- 45: a long helical face meets a cylinder in time near its length; Swarf's threads are built so as not to need it.
- 46: a solid's wall thickness and the part of a face past a slope; the print checks measure both on a mesh, to within
  its tolerance.
- 47: faces either side of an edge give its points apart once a turned solid's faces are placed; Swarf welds every mesh of
  a solid from its as-drawn mesh moved, so its files are closed.
- 48: a face of given triangles; a 3MF's meshes are handed to Kerf as an STL in memory, rounded to single precision.

*Format:* the file is at draft 31. Before the freeze (F13, not while GitHub is unavailable), his answers to D6's open
point and the made-by step (above), the two that would change the file; then the draft counter goes and the kept files
are fixed.

*Not yet tried:* a real screen reader (VoiceOver, Narrator, Orca), the menus on one included; Windows and Linux
(nothing merged here since 20 November has been built there); the browser heads in a real browser, their menus
included; a real slicer (Open in slicer only against a stand-in launcher); real touchpads and touch screens (a pinch
is tested only by raising its events headlessly); an Intel Mac and a Linux desktop for the new packages.

*Besides:*

- `CLAUDE.md` agrees with C5 (a Kerf change goes through a pull request to Kerf) since commit a4662a26 of 19 November,
  on `main` and here; the working copy in the repository's main checkout on this machine is older and still says
  "Don't change Kerf from here", which a session started there reads.
- Publishing the Kerf release that carries Kerf #93 to #97 (request 15; Kerf #96 and #97 break the API: an offset's
  mode and self-intersection flag are gone, and a hole tool must be given a depth).
- GitHub: when it is back, the branches merged here going up in order, each built and tested on every platform.
- The certificates, the installers and the tags, and the Intel package started once under Rosetta before the first tag
  that carries it.

### Phase 0. Groundwork

*Done, 19 and 20 November 2026.*

- The audit's claims were run against `main`: all but two held, and four more faults were found on the way.
- Kerf was audited at the commit to be released as 0.9.0. Much that was thought missing is there and unused: STEP and
  STL reading, DXF writing, extruding to a face and with a taper, chamfers of two distances, scaling, shells with
  chosen openings, every measurement, text, counterbored and countersunk holes, a helix to sweep along, a plane from a
  face, and (new in 0.9.0) ellipses, splines and model edges projected into a sketch. Not there: ready-made threads,
  reading SVG, DXF and 3MF, sketch trimming and offsetting that keep their constraints, and wall thickness.
- The breaking changes were designed as one window: [format-4.md](format-4.md).
- Kerf 0.9.0 was taken (#161), with no change to Swarf's code.
- The four largest interface files (`GraphPanel.cs`, `MainView.cs`, `Inspector.cs`, `SketchMode.cs`) were split along
  their regions, with no change in behaviour, so that lanes don't meet in them (#148).

### Phase 1. Format 4, and the anti-patterns

Every breaking change to the model, the file and the integrations lands together, so the format can then hold steady
to 1.0. [format-4.md](format-4.md) has the decisions and the pull requests. In brief: inputs are references by id, and
"the node above" is a default and a picture; no selection is chosen for the maker; a selection knows its shape and
what it selected; planes and axes are values; a Sketch takes a plane or a face and starts empty; one operation per
idea; numbers keep their units; errors are data that name the failing edges; tables are data.

Beside it, in the lanes it leaves free:

- **The desktop's safety nets:** autosave and recovery (shared with the browser's), recent files, and the theme and
  other preferences saved.
- **Finding things:** a palette that matches loosely, by synonyms ("pocket", "round", "subtract", "thread") and by
  descriptions, with what was used lately first and each item's shortcut shown.
- **Seeing where things are:** a grid, the origin and axes, and an optional outline of the printer's bed.
- **The browser's speed:** a trial of ahead-of-time compilation, which Kerf measures as four to seven times faster.
- **The guide's stale pages:** the FAQ's claim of a Linux desktop app, the pages that still say "Swarf 0.1", and the
  keys the guide doesn't list.
- **Kerf:** history recorded by every operation (for "made by this node"); request 12; a chamfer that throws where a
  fillet fails properly; a through hole.

### Phase 2. The front door

- **Drawing in context:** the model in view while sketching, ghosted or sliced at the sketch's plane; model edges as
  references; the origin and the grid to snap to; double-click to enter. *The model behind the sketch and model edges
  came with F11b (21 November 2026, merged only on this machine); double-click to enter on 21 November 2026 too (C15's
  table: a sketch's lines in the view, or its row; a solid's face is still faced).*
- **Editing a sketch in the view:** double-click a dimension; sizes typed while drawing; inference for midpoints,
  tangents, perpendiculars and the origin; every constraint reachable from the canvas; a click on "N free" that
  selects what is free; a legend for the sketch's colours. *Done, #179.*
- **The sketch tools every rival has:** trim, extend, offset, corner fillet, mirror, pattern; an arc through three
  points, a rectangle from its centre, a polygon of any number of sides; ellipses and splines. *Done, #183; ellipses
  and splines on 22 November 2026 (merged only on this machine), the spline steered by its control points, as
  Kerf.Sketching 0.9.0 has it: one through the points clicked waits for Kerf request 33; pattern and offset the same day
  (`sketch/pattern-and-offset`, draft 22), live: a count, spacing, angle and distance that stay values to change, the
  copies worked out from what they copy at each solve and real geometry for all that follows.*
- **Legible failure:** the failing edge or face drawn on the model; one list of problems with the root cause first;
  `check` in the app. *Done (phase 2, begun early, above).*
- **Measure and context:** a measure tool, and the size of the bare selection on the status line; the rest of the
  model ghosted behind the selected node, with a colour and an eye for each body. *The rest of the model and the
  bodies came on 21 November 2026 (C17; merged only on this machine): the model's end (its last part) ghosted behind
  a step in the middle, never picked or measured, and not shown, saying why, while it's worked out or failed; Model
  and G turn it off; each solid shown its own colour, with an eye in the sidebar while there are several, known again
  by its shape and place. Not yet: knowing a body again after it has moved, which waits for Kerf's history.*
  *Before 1.0 (owner, 1 December 2026, E3 as amended; conventions.md C17):* the rest of the model **Ghosted** or
  **Hidden**, Shift+G toggling in every mode and G too outside sketch mode, named in the view's bar and on the status line; **Ghost opacity** (5
  to 90%), drawn towards grey by default with **Keep colours**, and an optional **Ghost tint**, as the machine's
  preferences; behind the selected nodes and behind a sketch in sketch mode, with a state of its own there; never
  picked (a hover says how to select it), Fit all fitting what is drawn, disabled with a reason when the selection is
  the whole model, the state always said in words. Desktop and browser; the VS Code viewer later.
  *Built (3 December 2026, `feat/ghosted-or-hidden`; conventions.md C17):* all of the above on the desktop and in the
  browser, How ghosts look… as a sidebar panel. *Not yet:* the VS Code viewer.

### Phase 3. Touch and reach

- **Handles and placement,** on one pattern for every tool: a handle to move and turn, with Tab to type; drag an
  Extrude's distance and a Fillet's radius; "put this on that face"; align.
  *Handles are in (22 November 2026, conventions.md C15 and C17, proposed):* declared by the parameter
  (`Parameter.Grips`): an arrow along a length (an Extrude's Distance, a Pattern in a line's Spacing, a Move's By along
  X, Y and Z), an arrow across an edge (a Fillet's Radius, a Chamfer's Length, an Offset's Distance), a ring about an
  axis (a Rotate's, a Revolve's and a Pattern round a circle's Angle); dragged with the model following, snapped to round
  figures by unit and zoom (Alt: not snapped), one undo step when let go, Esc leaving the file as it was; Tab or a figure
  types it at the handle, the arrows nudge it; a solid with no Move gets one added after it by its arrows (Move in the view), and a
  Move's own arrows edit it. *Not yet:* the triad's rings and plane squares for a solid with no Rotate, aligning it to the part,
  a Box's sizes and a Hole's Depth by handle (declared, not turned on), a taper's angle. (The rings, the squares, a Box's
  sizes and a Hole's Depth are in, 23 November 2026: below.)
  *"Put this on that face" and align are in (22 November 2026, `view/placement-and-align`, draft 26; conventions.md
  C15, proposed):* one node, **Place against** (`op.place-against`): a face of the part to move against a face of
  another, On it, Flush with it or Axes in line, held by both faces' selectors so it follows the other part; Turn, Slide,
  Along and Gap by handle, snapping to named positions (centred, edges in line, ends in line, touching); Flip; loud where
  the faces don't fit, where the parts overlap, and where two parts are each placed on the other. Reached by two faces
  picked on two parts: **Put on that face**, **Make flush**, **Align axes**. *Not yet:* the triad's rings and plane
  squares; edge-on-edge and point-on-point pairs; a mesh as the part placed.
  *The triad's rings and plane squares are in (23 November 2026, `view/triad-rings-and-squares`; conventions.md C15
  and C17, proposed):* Move in the view shows, on any solid or mesh, three arrows, three squares (in XY, YZ and ZX, two
  figures at once, Tab typing them in turn) and three rings about X, Y and Z through the middle of the part's box; a
  Move's own arrows and squares edit it, a Rotate's own ring edits it, anything else gets one added, by the one rule (in
  a List's item's place too), and the triad is carried to what was added, so the next drag edits it. Edge on, a square
  or a ring is neither drawn nor taken; a ring that would cross the arrows is put away. A Box's sizes and a Hole's
  Depth (shown when asked for, as it lies inside the part) are by handle. Over the model a handle shown unasked takes a
  press only on its own drawn pixels (conventions.md C17). *Not yet:* the triad aligned to a
  turned part's own axes (reading them falls out of Rotate and Place against, but a drag along them would write figures
  no one typed, conventions.md C15); a second ring on a Rotate (a Rotate shows its own ring only); a taper's angle.
- **A hole and a thread as one step each:** pick a face or points and get a Hole; threads modelled as real geometry
  with clearance, never cosmetic; pockets for heat-set inserts. *In (22 November 2026, draft 29):* a threaded Hole (ISO
  metric coarse and fine, UNC and UNF, or typed; through or to a depth; its thread the whole hole or a depth; right or
  left hand; a lead-in chamfer) and a Thread on a cylinder's face for a printed bolt, both the ISO 68-1 basic profile
  enlarged or reduced by an **allowance** (0.2 mm on the diameter by default), each checked against Pappus and measured
  on the result; and a Hole that is a pocket for a heat-set insert (M2 to M10 and #4-40 to 3/8-16 from 26 November 2026), warned where shallower or thinner-walled
  than its insert needs. Their sizes are tables in the document, as the screw table is (conventions.md, C22).
  *In (23 November 2026, draft 31):* a nut trap, a Hole of Kind Nut trap (M2 to M12, regular or thin), from the face, the
  far side or a side by a slot, with sacrificial or stepped bridging (conventions.md, C22's notes).
  *Still to come:* "pick a face or points and get a Hole" (another lane's); a run-out at a bolt's shoulder; inch nuts.
  *Settled (owner, 24 November 2026):* the insert table is CNC Kitchen's standard inserts, every hole, depth and wall
  checked against CNC Kitchen's own datasheet (docs/tables/inserts-cnc-kitchen.md); other brands are an edit of a row.
- **Feature depth:** extrude to a face, through all and tapered; patterns and mirrors about any plane or axis and
  along a path; two-distance chamfers; scale; suppress, duplicate, copy and paste, and several nodes selected at once.
  *In (21 November 2026):* Extrude up to a face and through, and its taper; a Chamfer of two
  lengths or a length and an angle, on a first face picked; Scale, the same in every direction (conventions.md, C22's
  notes). *In (22 November 2026, file draft 24):* patterns and mirrors about any plane or axis and along a path: a
  Mirror about a face, midway between two parallel faces (`plane.between`) or about a sketch's plane
  (`plane.of-sketch`); a Pattern round a circle about a bore's axis, an edge, a flat face's normal, a sketch's own axes
  (`axis.of-sketch`) or a line through a point along a direction (`axis.along`); a Pattern in a line along any of
  those, by a spacing between copies or first to last; and **Pattern along a path** (`op.pattern-path`), by count over
  the whole path or a spacing apart, keeping orientation or turning with the path (conventions.md, C22's notes). Not
  offered, as Kerf 0.9.0
  can't do them exactly: both ways with two distances, and scaling along each axis. A taper of text whose letters are
  free-form curves (A, B, G, M, N, Q, R, S, W leaning in) waits for Kerf (docs/kerf-requests.md, 31), and so does a taper
  past where the outline changes shape, a side shrinking to nothing or a gap closing (32).
  *Suppress is built* (`format-4/suppress-a-node`, 22 November 2026; D2's "Suppress"). Duplicate, copy and paste were
  built with F3b and F4. *Several nodes selected at once is built* (`graph/several-nodes-selected`, 22 November 2026,
  *proposed*: C15's table of what each command does with several, D2's "Several selected"): siblings only, a primary
  the view shows, and delete, suppress, duplicate, copy, cut, paste and move on them all in one step. *Group these and
  Ungroup are built* (`graph/group-these`, 23 November 2026, *proposed*, C15: Ctrl+G and Ctrl+Shift+G, settled by the
  owner on 24 November 2026, never changing
  the model, held to it over the kept files), and so is *a value the selected nodes share*, edited once in the inspector.
  *Not built:* showing every selected node's result in the view.
  *The C# export's known faults of 22 November 2026 are mended* (an empty intersection, a list taken by place in a
  function, the hole-kind problems): C9's note of that date.
- **Import:** STEP as solids, and STL as a mesh to work against, with a report of its health; SVG and DXF into
  sketches; a reference image scaled by two points. *In (22 November 2026, conventions.md C28, proposed; D19 as built,
  draft 23):* Import… in the palette, or a file dropped on the window; STEP's solids as bodies named from the file, its
  unit converted and said, what isn't a solid left out and said; STL as a mesh, a kind of value of its own, shown,
  placed and measured, its health reported (holes, flipped and crossing triangles, inside out, its volume), its unit a
  choice with its size said, and Mesh to solid for a sound one of up to 20,000 triangles; SVG and DXF as a sketch at
  true size, every curve its own kind, holes by the even-odd rule, what was left out said; a file kept in the document
  or beside it, a missing file the node's error and a changed one a warning until taken. *In (23 November 2026,
  C28's "3MF" and "A reference image", proposed; draft 30):* 3MF as meshes, read by Swarf (Kerf reads none, request 37),
  each body its build places named from the file, its transforms applied, its unit converted and said, what isn't
  triangles said, every piece of work bounded first (a zip bomb, an expanding build, a hostile name refused by
  counting); a reference image (PNG, JPEG) on a plane to draw over, scaled by two points and their true distance (kept
  as asked), drawn under a sketch on its plane, never part of the model. *In (23 November 2026, C28's "Make editable" and C20's "Faces from", proposed; draft 32):*
  **Make editable** turns an imported drawing into an ordinary sketch in its place, each curve exactly the file's (lines,
  arcs, circles, ellipses, Béziers and B-splines as splines of their own points), its ends joined where the file's meet
  and its exactly level or upright lines held so, its holes still holes (the sketch's new **Faces from**, Every closed
  path, which a sketch drawn by hand takes too), checked against the drawing before it is given, and said no longer to
  follow its file. *Not yet:* a mesh in a Boolean (request 38; **before 1.0**, owner, 3 December 2026, a Kerf lane); an elliptical arc in a sketch (so a drawing with one
  isn't made editable); a drawing whose open line crosses a face made editable; tracing a picture automatically; a 3MF's bodies hidden one by one in the view
  (a mesh is one item; made solids, they are bodies); a watch of files kept by path while the document is
  open (they are read on opening and reloading); putting a file kept in the document back by path (only by choosing it
  again). *Before 1.0 (owner, 1 December 2026, E1; conventions.md C28):* a reference image's **Transparent colour**
  (picked in the view or typed, with Tolerance and a soft edge), **Invert colours**, **Invert lightness** (HSL's L made
  1 − L), **Greyscale** and **Contrast**, applied in one fixed order after the file's own transparency and before
  opacity, worked out off the UI thread and cached; properties of the node, so a file-format draft of their own (35, if
  no other lane takes it first), which must land before the freeze (F13). *Reviewed (22 November 2026):* opening reads only files inside the document's folder by their real path, one
  outside offered with Read it and remembered on the machine; never a network path; what an SVG paints and what a cutter
  reads told apart; every call into Kerf that can't be stopped bounded first (C28). *Reviewed again:* a closed path
  drawn twice is one, said; faces never overlap (checked behind every import, said if they do); ordinary files (text
  made paths, a QR code, a chain of circles) united only where they truly meet. *Fixed (22 November 2026):* a sketch
  whose curves cross (a pattern's copies overlapping) is written as its curves as drawn, each copy whole, and reads
  back as the same curves and faces (conventions.md, "An outline").
- **Export and the slicer:** tolerance in millimetres with fine defaults; named bodies in 3MF; "Open in slicer";
  SVG and DXF from a sketch or a face. *In (22 November 2026, conventions.md C27, proposed):* the tolerance is a
  distance, met as written (Swarf meshes with Kerf's mesher and writes STL and 3MF itself), 0.01 mm for a new document
  with a coarse 0.05 mm offered, and every mesh checked closed, facing out and within it; each body its own named 3MF
  object, a hidden one left out and said; Open in slicer on the desktop (PrusaSlicer, OrcaSlicer, Bambu Studio, Cura,
  or the system's program); SVG and DXF of a sketch or a flat face, lines, arcs and circles as themselves; the app, the
  command line and the assistants' new `export` tool writing the same bytes. *Not yet:* colour by body in 3MF (soon
  after 1.0); a choice of layers for construction in DXF (it is left out).
- **Print checks:** fit on the bed, overhang against the bed face, and the thinnest wall. *In (22 November 2026,
  conventions.md C29, proposed; file draft 27):* **Print checks: will it print?** (the palette, the view's own menu)
  runs off the UI thread with Cancel and lists, under the view, the bed's fit the way up it prints, a flat base or its
  absence, overhangs past 45° from vertical (a curved face cut where its slope crosses the limit: a ball's cap within
  0.5% of 2πr²(1 − cos 45°); a 45° chamfer or countersink not said; small round bores up to Ø6 mm, at any tilt, left out),
  flat ceilings as bridges where held at both sides and no wider than 10 mm, and walls thinner than two nozzle lines
  (0.8 mm) by a ray inwards from every triangle and a grid of half the limit (each wall's two sides one finding; a
  sharp edge said once, quietly, never as a wall), each drawn on the part (never in the
  error's red) with the bed as a plane under it, framed when chosen, heard as a count, and marked out of date by an
  edit. Which way up is the document's (`settings.print`): the face set by **Put on the bed** on a flat face, kept as a
  selector of the part and found again each time, in doubt (said, and nothing turned) where it can't be found as it was;
  every STL, 3MF and STEP export turns the part so, rests it on the bed and says it, with Export again as drawn. The printer's figures (bed, nozzle, wall, overhang, bridge) are kept on the
  machine (`State.Printer`). `swarf print-check` and the assistants' `print_check` say the same; an export never runs
  the checks: it notes a fresh result's findings once, or says quietly that they haven't run. *Not yet:* named printer profiles (after 1.0); the checks on an imported mesh (said, with
  Mesh to solid); a guide picture. *A thread is one finding in its own words* (23 November 2026, `swarf.print-thread`,
  C29): which way up it prints, what its flanks do then, its teeth, its pitch against the layers and its depth against a
  nozzle line, never its flanks as overhangs or its teeth as walls.
- **Check fit** (interference and clearance between bodies; item 6 of the list before 1.0 in the gap analysis after
  phase 3, pulled forward). *In (23 November 2026, conventions.md C30, settled by the owner on 1 December 2026):* **Check fit: do the parts overlap or
  touch?** (the palette, the view's own menu) runs off the UI thread with Cancel and lists, under the view beside the
  print checks, every pair of the bodies an export would write (or the pairs among those picked on): overlapping, with
  the volume shared and its box from Kerf's exact intersection; touching, with the area in contact; closer than the
  least gap (0.2 mm, kept on the machine); a thread in its tapped hole or a nut in its trap as their own fit, from their
  allowance (an M5 bolt in an M5 hole, 0.1 mm on the flanks); each drawn over the model and framed when chosen, heard as
  its summary, out of date after an edit. Pairs are judged first by their boxes grown by the least gap; at most 100
  exact intersections and 500 distances a run, the rest said by name; a pair Kerf fails on is said, never clear; a mesh
  is checked on its triangles and said so. `swarf fit-check` and the assistants' `fit_check` say the same, and read
  only. *Not yet:* whether parts can be put together (a path in), joints and motion (assemblies, before 1.0), a guide picture.
- **Reaching things from where you are:** "Sketch here" and "Hole here" on a pick; a right-click menu; shortcuts for
  operations, shown and changeable; navigation presets; two-finger pan and pinch. *In (22 November 2026,
  conventions.md C15's "one command, many ways in", proposed):* a menu on a right-click (Ctrl+click on a Mac), the Menu
  key or Shift+F10, wherever a maker points, each entry the palette's own command or the pick's own action (declared once,
  `PickActions`), its key beside it and why it can't be done now; Sketch here (was Sketch on it) and Hole here, one edit
  each, the hole snapped to the face's centre or a round edge's centre on the face and held there by rule, or fixed
  where clicked, said before and after; every command's key changeable on the keys page (Keys and navigation…), kept on
  the machine, a clash asked about, the keys that can't be bound refused; Shift+S, Shift+E, Shift+F, Shift+H and Shift+V
  for Sketch, Extrude, Fillet, Hole and Move (settled by the owner on 24 November 2026, with Shift+I for a sketch's
  Pattern in a line, built then); five navigation presets, the wheel reversed, zooming to the middle,
  a scroll that pans; a pinch zooming about the fingers. *Not tried on real devices:* a Mac's touchpad magnify, a touch
  screen's pinch, a Windows precision touchpad and the browsers' Ctrl+wheel pinch, which are tested only by raising
  their events headlessly; whether a screen reader says the menu's opening and its disabled items' help as Avalonia's
  bridges promise. *Not done:* Hole here at several picked points (a sketch's points stay the way); a second key for one
  command (now keys 1, below); the menu drawn over the view in the browser (its entries are offered in the palette there).
  *Settled* (owner, 1 December 2026): the keys page and the presets, with the changes "Keys and navigation, before 1.0"
  below carries out.

### Keys and navigation, before 1.0 (owner, 1 December 2026)

*The owner's rulings of 1 December 2026 (D1 to D10 on the report on other CAD programs' keys and mice; conventions.md
C15's "keys and navigation", the common core and the four key sets, all settled, with the view's roll). The report's
phase 0, the rulings, is done; its check of today's presets on real devices joins phase 3's "not tried on real
devices". The steps go in this order, each one lane's pull request or a few, and all of them before phase 4.*

- **Keys 1. One table for every key.** The window's hard-coded key switch goes: every key, Swarf's own included, is a
  row of `KeyTable` naming a command, dispatched from the table; keys with no command today (Esc's and Enter's owners,
  Ctrl+A, Ctrl+C, X and V, the graph's arrows) get rows or are marked fixed. Sketch mode's letters move out of
  `SketchTools` into the table's sketching context, so they can be changed and turned off. Contexts (everywhere, the 3D
  view, sketching, a text box), with single letters acting only in the view or a sketch, and the **Single-letter keys**
  switch. Several keys per command. A stable id for every command a key can reach, and a test that every set's ids
  resolve. Fixed keys by head and context (D6), refused with the platform's reason. The middle layer, **Keys as in…**,
  kept as the set chosen (`keys.set`) with the maker's changes over it (D8). The saved format with room for a two-key
  entry later (D4). Figures and punctuation as physical keys, shown by the label of the maker's own layout.
- **Keys 2. The commands the key sets need.** Front, back, left, right, top, bottom and isometric (on
  `ViewerSession.LookAlong`; the guide says which way Front looks, as Swarf is Z up); look square at the picked face,
  again to flip (on `FaceOn`); fit the selection (on `Fit(box)`); zoom in and out by a wheel's step; turn the view by
  15° and 90°, and pan (Ctrl+Shift+arrows tried on macOS and Windows first, the pan left to the mouse where it clashes); **Repeat <command>** (D7), with the view's
  menu's first entry and the status line's "Repeated:"; the section in the main view; a chooser of views (SOLIDWORKS's
  Space); show or hide what's picked (FreeCAD's Space). Every one is a palette command first, so it has its reason
  why not, a menu entry and a key. *Done* (2 December 2026, `keys/view-commands`; conventions.md C15, below the key
  sets): each of these, the 5° turns for the Onshape set, D and Q in sketch mode, and the common core's moves of the keys
  Swarf had. Ctrl+Shift+arrows stay Move the node alone, so the pan by keys is Ctrl+arrows on Windows and Linux and, on a
  Mac, the mouse's and the palette's only: keys 5's accessibility check has that gap to close. Nothing was tried on a real
  keyboard; every key is pressed headlessly. *Later:* a section square to a picked face at any angle (the section by a
  key is square to the axis nearest the line of sight), which needs the view's section to have a normal of its own.
- **Keys 3. Navigation presets as a table.** `Navigation` becomes rows of (button, keys held) to orbit, pan, zoom, roll
  or box, decided when the drag starts and held until the button is let go. **Swarf's own becomes Onshape's** (D5):
  right drag orbits, middle drag pans, the wheel forward zooms in, a still right click is the menu, and a left drag on
  empty space boxes (left drag orbits kept as each preset's option; the tests that orbit by a left drag change). Each
  preset carries its wheel's direction and box behaviour (forward zooms in but for SOLIDWORKS's). **The trackpad** as a
  setting of its own (two fingers orbit, with Shift pan, a pinch zooms), never guessed, as Avalonia can't tell a
  trackpad from a wheel: a Mac's first run asks "Trackpad or mouse?", and the keys page changes it. **The roll**
  (settled before 1.0): the camera's third angle, drags read in the rolled screen's directions; Alt+Left and Right 15°,
  Alt+Shift+Left and Right 90°, Alt+middle drag in the SOLIDWORKS preset, a Mac's rotate gesture; **Level the view**
  (Alt+Up, the view's menu, a level button beside the view cube while rolled, the cube tilting, "Rolled 30°" on the
  status line); the standard views and the cube's faces set the roll to nought, N looks square upright and then turns in
  90° steps; Alt+Left tried in Chrome, Firefox, Safari and the VS Code viewer, Ctrl+Alt+Left and Right where a head can't
  hold it. **The six presets** of D3, as **Navigation
  as in…**: Fusion (adds Ctrl+Shift+middle zoom); Onshape, Tinkercad and Shapr3D (adds Ctrl+right and Shift+right pan);
  SOLIDWORKS (mended: middle orbits, Ctrl+middle pans, Shift+middle zooms, the wheel forward zooms out); Blender, Creo,
  NX and SketchUp (adds Ctrl+middle zoom; forward zooms in); Plasticity (new: middle orbits, right pans); FreeCAD's "CAD" (new: middle
  pans, a chord orbits; forward zooms in). The VS Code viewer takes the preset as a setting. **A 3D mouse on Linux** through libspnav
  (D9), driving the camera through the session, as the presets do. *Done* (2 December 2026, `keys/navigation-table`;
  conventions.md C15, below the roll ruling): the rows, decided as a drag starts and held until its buttons are let go,
  chords included; Swarf's own as Onshape's, the left drag boxing (replacing, Shift adding, Ctrl toggling) and Left drag
  orbits over every preset; the six presets with their wheels (dragged up zooms in, ‡); the trackpad setting in place of
  the scroll that panned; a double click of the middle button fits all; a left drag in sketch mode boxes the sketch's
  lines and points with the Select tool, and is the tool's with any other (Model edge too), whatever Left drag orbits
  says; Alt with the arrows the view's while it has the focus (Alt+Down and Alt+Shift with Up and Down say so and leave
  the model alone); a drag the head loses ends; the roll, Level the view, the level button,
  "Rolled 30°", the standard views and the cube upright, N upright then a quarter at a time then from the other side
  (*settled*, owner, 2 December 2026), Alt+middle in SOLIDWORKS's, a Mac's rotate gesture, Ctrl+Alt+Left and Right
  beside Alt+Left and Right in a browser on Windows and Linux; the VS Code viewer's navigation and trackpad settings; the
  browser's back and forward buttons (below). Nothing was tried on a real mouse, trackpad, keyboard or browser. *Left
  for later*: **the 3D mouse on Linux** (libspnav), a lane of its own, as it needs native loading, packaging and a Linux
  machine with a device to try; **the first-run "Trackpad or mouse?"** on a Mac, with keys 5's first-run question, so
  there is one first run, not two; **the browsers' rotate gesture** (Safari's gesture events; Chrome and Firefox give
  none); **the roll's and level's keys in the VS Code viewer**, which has no keys yet (keys 5; its level button works
  now); trying Alt+Left in Chrome, Firefox, Safari and the VS Code viewer on real machines.
- **Keys 4. The key sets.** **Keys as in…** Fusion, Onshape, SOLIDWORKS and FreeCAD (single keys; Circle on Shift+C there),
  each a data file of
  only the keys that differ from Swarf's own, in Swarf's own words; the keys page's choice, each key's source shown, the
  question when a set clashes with the maker's own keys (Keep mine, Use the set's, Choose one by one), Reset to the set
  (D8). A key a head refuses is said on the keys page with another way in, and the set still loads. *Done* (2 December
  2026, `keys/key-sets`; conventions.md C15, below the sets' tables): the four sets as embedded data files, read loudly
  and checked against C15's tables; the layers, the maker's changes kept as keys added and taken away (form 2), so
  switching sets never copies one; Fusion's F in a sketch for its sketch fillet (proposed, for the owner); the keys page's choice, the line under it made from the rows, each key's
  source, the question on a clash (Keep mine, Use the set's, Choose one by one), Reset to the set after asking, the
  trademark line; the keys a head refuses said with another way in; F5 and F6 the browsers', and macOS's screenshot
  and window keys its own. Every row of every set is pressed headlessly; nothing was tried on a real keyboard or
  browser. *Not built*: Onshape's pan on Ctrl+Shift+arrows, which C15's table names but the owner's ruling of 24
  November 2026 keeps for moving the node alone: a question for the owner (recommended: give it with the 3D view focused
  only, as the roll's Alt+arrows are), so in the Onshape set panning by keys has none for now. *Built* by keys 5: Ctrl+Shift+arrows pan with the 3D view itself focused.
- **Keys 5. The first run, the guide, and the checks.** The first-run question (D10), "Which CAD program are you used
  to?", setting both, skippable, once on the desktop, once in each browser, never in the VS Code viewer, the tests or
  the command line. The guide's pages from the same data (`tools/Kerf.Swarf.Docs/Keys.cs`): Swarf's own, a page for each
  set, the presets' table, a "coming from…" page for each program (FreeCAD's mapping its common sequences to Swarf's
  keys), and the trademark line there and on the keys page. Accessibility: the Single-letter keys switch and every
  mouse action reachable by a key. Tests: each row of each set pressed headlessly and its command seen to run; no key
  twice in one context, no fixed key for a head where the set is offered, no chord macOS keeps after Ctrl becomes Cmd;
  each preset's buttons and keys held against the action expected, a modifier let go mid-drag included; the physical
  keys pressed and shown with UK, German and French layouts. *From keys 3*: on a Mac, the first run also asks **"Trackpad
  or mouse?"** (the setting is built; the question is this step's, so there is one first run); **the VS Code viewer's
  keys** for the roll and Level the view, as it has none yet; **the browsers' rotate gesture**, where a browser gives one
  (Safari's gesture events). *Done* (2 December 2026, `keys/first-run-and-guide`; conventions.md C15, below the sets'
  choices): the first-run question, asked by the desktop and the browser heads only, nothing waiting on it, Ask me later
  asked again at each start, a maker who chose already not asked, on a Mac then "Trackpad or mouse?"; the guide's pages
  of each set and of the presets (Navigation and the mouse), from the tables and read back by a test, and Swarf's own
  page's mouse paragraph made from the rows (it still said a left drag orbited); every mouse action by keys, or its gap
  said; the Single-letter keys switch swept; the Mac's pan by keys, **Ctrl+Shift+arrows with the 3D view itself
  focused** on every head and platform, the graph keeping them for moving the node alone (*proposed*, the directing
  session's ruling, for the owner: it reconciles the owner's ruling of 24 November 2026 with the core's pan row, and builds
  Onshape's pan); the browsers' keys in two tiers, sourced; the VS Code viewer's roll and level keys as VS Code
  keybindings while the viewer is focused, so VS Code's Keyboard Shortcuts changes them; UK, German and French layouts
  pressed and shown (a figure always named by its figure, and + and - stepping a polygon's sides by what the layout types,
  both mended); Put back and Reset counting only what differs, and Keep mine remembered (Keys 4's nits). The tests the
  step lists that keys 3 and 4 had built (each set's rows pressed, no key twice, no fixed key, nothing macOS keeps, each
  preset's buttons with a modifier let go mid-drag) were checked, not duplicated. Nothing was tried on a real keyboard,
  trackpad, browser or VS Code. *Left*: **the "Coming from…" pages** (their own lane, below); **the browsers' rotate
  gesture** (Safari's gesture events); **pick by keys** (below); Safari's own keys, unknown.
- **Pick by keys** (from keys 5's accessibility check; **before 1.0**, owner, 3 December 2026; a design first): the keyboard can't yet
  pick a face, an edge or a vertex (so nor a box, nor list what's under the pointer, whose L needs a pointer), nor place a
  sketch's points, where a size can be typed but where a shape starts is a click. A selector typed in the inspector is
  the keyboard's way to choose an operation's edges and faces meanwhile. `MouseByKeys` lists both gaps, and the guide
  says them. *Designed* (approved 4 December 2026, the owner's rulings in conventions.md C15, "Pick by keys"): the
  keyboard pointer (K) and the list of faces, edges and vertices (Shift+K), in five pieces: A, the session's pointer;
  B, the pointer in the app (closing picking, the box and the list under the pointer); C, the list, with the script for
  the NVDA and VoiceOver sessions; D, the sketch pointer and typed X and Y (closing placing); E, the VS Code viewer (in
  1.0 if A to D land by the release run, otherwise just after). *Done*: A, B, C and D (4 December 2026); `MouseByKeys`
  has no gap left.
- **The 3D mouse on Linux** (split from keys 3, 2 December 2026): libspnav (BSD-3) talking to spacenavd, loaded at run
  time, driving the camera through the session as the presets do (orbit, pan, zoom and roll from its six axes), its
  absence said rather than silent; a lane of its own, with a Linux machine and a device to try it on.
- **The 3D mouse spike** (`spike/3d-mouse`, its write-up in `docs/spikes/`, not merged): 3Dconnexion's current licence
  read at its source and quoted whole; how Blender and FreeCAD reach a 3D mouse on Windows and macOS (believed: raw HID
  on Windows, a driver framework loaded at run time on macOS); reading the device directly on Windows tried. No
  vendor's SDK in the repository until the owner has read the terms; he decides Windows and macOS from the write-up,
  which doesn't hold up 1.0.
- **To check:** the browser's viewer (`src/Kerf.Swarf.Viewer.Web/wwwroot/webgl.js`, line 20) takes every button but the
  left and the middle as the right, so a mouse's back and forward buttons may pan or open the menu, where the desktop
  steps through the camera's history. Seen in reading, not in a browser: to try in a real one, then mend in keys 3
  (and check that the browser's own Back doesn't fire). *Mended* (keys 3): back and forward step the camera's history,
  other buttons are ignored, and the browser's own Back and Forward are stopped; still to try in a real browser,
  Firefox's especially.

### Switching, annoyances and reviewers, before 1.0 (owner, 1 December 2026)

*The owner's rulings of 1 December 2026 on what makes it easy to come to Swarf from another program, what annoys a
maker in the first hour, and what a reviewer tries first. All of it comes before 1.0; nothing else from that list was
chosen. Where a convention governs an item, conventions.md has it in full.*

- **"Coming from…" pages**, one for each program the keys and navigation work names, Fusion, Onshape, SOLIDWORKS,
  FreeCAD, and Tinkercad and Shapr3D (one page) first; Blender and Plasticity before 1.0 if time allows, otherwise just
  after (owner, 2 December 2026): its ideas and Swarf's (a timeline and the graph, a component and
  a body, a sketch's constraints and a count of what is free) as well as its keys. The key pages are keys step 5's; these
  hold both. *Written* (4 December 2026, `docs/coming-from`): the guide's **Coming from…** group
  (`site/src/content/docs/coming-from/`), a page each for Fusion, Onshape, SOLIDWORKS and FreeCAD and one for Tinkercad and
  Shapr3D, each linking to its key set and navigation preset rather than repeating them; the FreeCAD page maps its common
  two-key sequences to Swarf's keys (C15, D4). Other programs' menus are named only where their own help confirms them.
  *Not yet:* Blender and Plasticity. Each page links to What Swarf isn't (yet) since `docs/website` (4 December 2026).
- **STEP export guides** for Fusion, Onshape, SOLIDWORKS and FreeCAD: how to bring a part across as STEP, saying plainly
  that its history doesn't come with it. *Written* (4 December 2026, `docs/coming-from`): one how-to page,
  **Bring a part across as STEP** (`how-to/bring-a-part-across-as-step.md`), a section for each program and one for
  importing in Swarf, linked from Importing and from each Coming from… page.
- **FreeCAD documents opened directly** (conventions.md C28): a `.FCStd` as its final shapes, imported solids with no
  history, kept and read by C28's file rules. Beside it, **the spike `spike/freecad-history`** (its write-up in
  `docs/spikes/`, not merged): Sketcher sketches, Pad, Pocket, Revolve, Fillet, Chamfer, Part's primitives and
  Booleans, spreadsheets and expressions as a Swarf graph; FreeCAD's "EdgeN" references turned into selectors by
  matching geometry against each feature's stored shape; what can't be translated a solid from its stored shape, warned
  of by name; the rebuild checked against FreeCAD's final shape, a mismatch loud. The owner decides from the write-up
  whether history ships before 1.0.
  *Built* (5 December 2026, `feat/freecad-documents`, draft 39): `import.freecad`, **Import FreeCAD**: the solids FreeCAD
  shows, each a body named by its label, App::Part placements applied; hidden shapes, links, what isn't a solid, shapes
  never recomputed or failed and damaged BREPs said by name; colours left out and said; zip and XML bounded as 3MF's;
  the exported C# reads the file by the same code. Tested on hand-made documents only (C28 has it in full). Internal
  links aren't placed yet.
- **STL units asked on every import** (C28): millimetres, inches or centimetres, Swarf's guess from the size chosen
  already, the last answer the next default. Where no one can be asked, an optional `units` argument, and without it
  millimetres with a warning (owner, 2 December 2026). *Built* (4 December 2026, `feat/stl-units`, draft 36): the
  question in the banner with the guess first and why, by keyboard and screen reader as every question; `--units` and
  the `import` tool's `units`; `ImportedStl(file, units: …)` in the exported C# (C28 has it in full).
- **Sample models**, among them a **Gridfinity bin generator**, beside the examples Swarf ships. *Built* (5 December
  2026, `feat/sample-models`): three, each in the palette, kept with the examples' files and on the examples page with
  its picture. **A Gridfinity bin** (`Examples.GridfinityBin`): its size in grid units as parameters, the standard's
  figures in a group, each cited on the page with its source (MIT licence; no model or code copied), one function
  drawing every rounded rectangle, ruled lofts for the foot and the stacking lip, Ifs for the options and Repeat loops for
  the dividers and the feet; measured against the standard by Measure, two stacked by Check fit, its print checks finding
  only the lip's thin upright, STL and 3MF. **A board mount with heat-set inserts** (`Examples.InsertMount`) and **a box
  with a lid that fits** (`Examples.LiddedBox`: Place against, a List, Check fit). *Not yet:* a sample from an imported
  mesh cut with Booleans.
- **The website**, built on the guide's site: a landing page, downloads, an examples gallery, the Coming from… pages, the
  STEP export guides, and **What Swarf isn't (yet)**: 2D drawings, assemblies and relief from an image, each with why
  and when. Built now, published with the first full release after GitHub returns, as `guide.yml` publishes only on a
  release tag (the web app's publishing is under Later; the guide's under phase 4).
  *Built* (4 December 2026, `docs/website`), on the guide's site and published with it: the landing page (the site's
  index: what Swarf is and who it's for in vision.md's words, three pictures and how they're made, links to downloads,
  the guide and the Coming from… pages); **Download** (`download/`: an overview with the command line, and a page each
  for Windows, macOS, Linux and the web app, linking to Installing Swarf rather than repeating it, with no link to a
  file that may not exist; macOS releases signed and notarised, a release candidate perhaps not, Windows unsigned until
  1.0); **Examples** (`about/examples`: the eight examples Swarf ships, the five tutorials' and three sample models, each
  pictured by the guide's own scenes); and **What Swarf isn't (yet)** (`about/what-swarf-isnt-yet`: 2D drawings,
  assemblies, relief from an image and a screen reader in the browser, each with why and when, then what is planned
  before 1.0, after it, and not at all). Every picture is the guide's: a scene photographed by `npm run screens` in
  headless Chrome, so none is committed. The sample models joined the page on 5 December 2026. *Not yet:* the pages'
  translation (C31, before 1.0).
- **Report a problem** (C23): one entry builds a zip (the document, the fault log, the versions), shows what it holds,
  opens the mail program on a message to swarf@renegadedynamics.co.uk with its subject and body filled in, and opens the
  zip's folder to attach by hand; the browser downloads the zip. Nothing is sent without the maker. The guide's
  "Reporting a problem" page is changed to it now. The document can be unticked, the log is shown in full, and the
  entry sits in the palette, the Help menu, About Swarf and under each fault that is Swarf's or a bug in Kerf, never
  under a refusal; when GitHub is back, an issue comes first and email stays for private documents (owner, 2 December
  2026). *Built* (4 December 2026, `feat/report-a-problem`, C23): the preview in the banner, the zip in Swarf's own
  `reports` folder or downloaded, the mail link within 2,000 characters, Finder, Explorer or xdg-open for the folder,
  each failure said with the address to copy; offered under faults by `FaultCodes`. *Not yet:* the GitHub issue route.
- **Text ready for translation, in Swarf and in Kerf** (C31), **done last before 1.0** (owner, 2 December 2026): every
  word a maker reads in resource files, a glossary for each language keeping the vocabulary rules, codes and the file
  staying English; the app, Kerf's messages and the website before 1.0, the guide after. The first languages: German,
  French, Spanish, Brazilian Portuguese, Italian, Polish, Dutch, Japanese, Simplified Chinese and Korean, translated by AI and marked
  Machine-translated in the app until a native speaker has reviewed each. Kerf's half is a request to Kerf. *Settled*
  (owner, 6 December 2026, conventions.md's triage, choice 9 (b), and his note on languages): a missing string shown in English, and a release
  build failing on one; the language the system's, changeable on its own, and handed to Kerf; Kerf supporting exactly
  Swarf's languages, a release check failing where they differ (C31).
- **The tour**, growing out of phase 4's guided first project: offered at its end and from Help, optional, short, about
  eight stops (the graph, sketching, the main features, handles, Measure, Check fit, the print checks, export), each on
  a real part, skippable, never on by default. A Tinkercad-like start that drops shapes and drags them isn't chosen.
- **The tests a reviewer would run:**
  - **"Edit an early step"** as a standing suite in the full run: a reviewer's first move, changing an early sketch or
    feature in a model of many steps and seeing what follows. *Built, 2 December 2026* (`EarlyEditTests`, in the App
    tests): eight models of 4 to 103 steps, 39 early edits of seven kinds, every step after each judged (a) right, (b)
    said on the step, or (c) silently wrong against an oracle apart from Swarf's selection code; any (c) not listed as
    known fails it. The seven silent steps it found, made from a step whose selection changed, say so since
    `fix/a-changed-selection-travels` (C14, C24, 2 December 2026), and the oracle now judges each edit again as the maker
    leaves it, every right changed selection remembered. D6's limits (a call other than the reference call never
    checked, a reference call in a loop raising on every pass) are gone with per-pass and per-call memory
    (`fix/every-call-checked`, 3 December 2026).
  - **A selection that can't be checked travels, and every pass and call is checked against its own case** (*built*,
    3 December 2026, `fix/every-call-checked`; the owner's decisions and rulings of 3 December, C14, C24). Each pass of a
    loop and each call of a function, and each call within a pass, remembers what its selectors selected for itself
    (`"cases"`, draft 35), is checked against that, and says it there; a fresh call or pass is filled from the run that
    reaches it and noted "Not checked yet" until remembered; copies inherit. With that, `swarf.selection-pass-not-run` and
    `swarf.selection-unchecked` no longer arise and are retired; an instance beyond the most a selector keeps can't be
    checked, says so, and travels (`swarf.made-from-unchecked-selection`). Measured: a Repeat of 1,000 passes against
    one of 4,000 (`PerCaseStateTests`): filled, remembered all, and saved and opened, each within the 8× budget; 0.87 MB
    and 3.5 MB of file. *Not yet:* the early edits' loop and function models (FunctionBin, LoopedPlate), for the spread.
  - **Speed budgets in CI**, once CI returns: a rebuild of 100 steps, opening the 54 MB wing, orbiting, and the browser's
    first frame. The budgets are the owner's to approve. *Measured locally, 2 December 2026* (`SWARF_SPEED=1`: the App
    tests' `SpeedTests` and the viewer's `OrbitSpeedTests`, reporting without asserting); the browser's first frame
    isn't, as it needs a real browser.
  - **Linux's display** (Wayland, fractional scaling): a written checklist for a real desktop now, and headless
    automation once CI returns, beside phase 4's Linux package and the packages not yet tried on real machines.

### Kerf's features, before 1.0 (owner, 21 December 2026)

0.12.0 ships first. Then everything a maker could use in Kerf 0.12.1 that Swarf doesn't offer comes before 1.0: lofts
with end conditions and rails, surfaces, points and curves in space, more from the nodes there are, glTF and BREP
files, and assemblies. They ship as 0.13.0. The steps and their order are in [kerf-features.md](kerf-features.md), *proposed*.
What Kerf 0.14 brings ships as 0.14.0, planned in [kerf-0.14.md](kerf-0.14.md) (*settled*, owner, 29 December 2026). [Picks that last](lasting-picks.md) are
designed for 0.14.0 and first built in 0.15.0. The format freeze (F13), the vocabulary pass and translation follow it.

### Phase 4. Ship

A first project guided in the app, on a real part (the tour grows out of it: "Switching, annoyances and reviewers",
above); one pass over the vocabulary, tested on newcomers; the format
fixed, with the promise that every later Swarf opens every file from 1.0 on; signed and notarised installers, a
Linux package and the public web app (the certificates and the tags are the owner's). Before each tag, the trimmed
browser builds are published and the trim probe run (`tools/trim-check/check.sh --aot`, and with `--threads`): a trim
warning, or whose fault an exception is answered wrongly in the trimmed build, stops the release
([release-0.2.0.md](release-0.2.0.md), "Before the tag").

### Ribs, snap fits and a printing skill (owner, 23 December 2026)

Asked for by the owner; when is not settled. *Proposed:* ribs follow assemblies; snap fits follow the first PLA test prints, so that their starting sizes are measured.

- **Rib:** a wall from an open sketch line, filled out to the solid's faces, with a thickness, a draft and rounded feet. From what Kerf already has.
- **Snap fits:** an arm with a hook and its catch, the clearance between them, and a warning where bending strains the material further than it should.
- **A 3D printing skill** for assistants, its numbers from test prints: [printing-skill.md](printing-skill.md).

### Soon after 1.0

A printer's fit profile; parameters as a customiser, then a page to share one; deeper selectors and their repair;
text on curved faces; splitting with connectors; a shared library of functions; variable fillets and per-face shells;
variants; colour by body in 3MF; checks an assistant can assert; curated hardware; laser basics. (Assemblies
([assemblies.md](assemblies.md)) moved before 1.0, owner, 21 December 2026.) 2D drawings (a part's views, dimensions
and tolerances for a workshop). Screen readers in the browser (C15's Pick by keys entry). The last two *settled*,
owner, 4 December 2026: drawings and the browser's screen readers after 1.0, listed
here rather than under Later, as the owner's "after 1.0" puts them in the next step of work, not an open one. Sheet
metal is in no list: neither planned nor ruled out.

**Relief from an image** (owner, 1 December 2026, E2: approved as proposed, *not before 1.0*). A picture made into a
relief on a flat face or a sketch's plane: a base thickness, a relief depth, dark is high or light is high, a
lithophane, the sample spacing and smoothing; embossed into a face, engraved into it, or a plate of its own. Curved
faces later still. **A spike comes first** (`spike/image-relief`, its write-up in `docs/spikes/`): the exact route
through Kerf's B-spline surfaces tried at 50, 100 and 150 mm and at 0.2 and 0.4 mm sample spacing, with a mesh as the
fallback route; the owner chooses the route from the write-up.

### Deliberately not

CAM, slicing and mass estimates. One-shot text-to-CAD. A canvas of nodes and wires. A scripting language of Swarf's
own. Accounts, cloud storage, licence gates, metered AI or paid export. Cosmetic threads. An AI that constrains
sketches in place of the count of what is free. A ribbon, workbenches or modes, a history-free mode among them. A
vendor's catalogue. Photoreal rendering, simulation, generative design and sculpting.

### The anti-patterns, and where each one goes

The analysis listed 38 things users of other tools report as faults. Swarf does ten of them today and fourteen in
part. Each is closed where the table says.

| What Swarf does today | Closed by |
|---|---|
| Inserting or deleting a node changes its neighbour's input without a word | Phase 1: inputs by id; delete asks |
| A view and an input that depend on which node is above or selected | Phase 1: inputs by id |
| A default Fillet rounds a hole's rim; a new Cut takes the wrong operand; primitives sit half below the bed; a cylinder takes a radius | Phase 1: no selection chosen for the maker; the Boolean's defaults; primitives on the bed, by diameter |
| "Offset" means three things, "Sweep" two; two Extrudes; Union and Join | Phase 1: one operation and one word per idea |
| "Group", "Regions", "Outline", "node above" to learn before a first part | Phase 1 for the names in the file; phase 4's vocabulary pass for the rest |
| Kerf's own words reach the maker; a failure isn't shown on the model | Phase 1: errors as data. Phase 2: drawn, and listed |
| No list of problems; `check` only on the command line | Phase 2 |
| Two Kerf faults are quiet (requests 11 and 12) | 11 is fixed in Kerf 0.9.0; 12 by a pull request to Kerf |
| A fingerprint that misses a different edge of the same size | Phase 1: what a selection selected, element by element |
| Descriptions that promise more than the operation does (holes, text, patterns, mirror) | Phase 1, as each operation is changed; phase 3's depth |
| No catalogue but a palette that matches word beginnings; no shortcuts for operations | Phase 1: the palette. Phase 3: shortcuts (every command's key changeable; five for the operations added most, and Shift+I for a sketch's Pattern in a line, settled by the owner on 24 November 2026) |
| The sketch's colours have no legend | Phase 2 |
| Export tolerance unseen and fixed; a clearance table fixed in code | Phase 1: tables are data |
| No autosave, recovery or recent files on the desktop | Phase 1: the safety nets |
| No printability checks | Phase 3: the print checks, the bed's fit, overhangs and thin walls (C29, 22 November 2026) |
| No interference or clearance check between parts | Phase 3: Check fit (C30, 23 November 2026) |
| The browser build is 12 to 17 times slower than the desktop | Phase 1: the trial of ahead-of-time compilation |
| Tutorials are the only way in | Phase 4: the guided first project |
| An unsigned installer; the Linux and Intel Mac packages untried on real machines; the first release, 0.12.0, not yet tagged | Phase 4, and the owner's certificates |
| A file format that later versions can't open | Allowed until 1.0 by the owner's terms; the promise from 1.0 on |

## Later

- ~~**Text in the view** (owner, 16 November 2026: "it's not pretty at the moment").~~ *Done, 16 November 2026:* the
  toolbar beside the picks and the list of what's under the cursor are drawn at exactly their size on screen, on whole
  pixels, at the app's body size and medium weight, with greyscale antialiasing asked for (on a transparent bitmap
  the text had been drawn without it, hidden by shrinking oversized cells). A constrained sketch's notes follow when
  those branches merge.

- The browser head as a published web app: *planned,* see [web-app.md](web-app.md) (Azure Static Web Apps, Free plan).
  The website around it (landing page, downloads, gallery, What Swarf isn't (yet)) is before 1.0: "Switching,
  annoyances and reviewers", above.
- The VS Code extension and `Kerf.Swarf.Show`: *planned* for 0.2.0 in [vscode-extension.md](vscode-extension.md).
- ~~Exporting STL, 3MF and STEP from the app.~~ *Done, 15 November 2026:* the palette's "Export as STL", "3MF" and
  "STEP" write the sheet's result (its last row's, as the C# export's method returns) in millimetres, with Kerf's
  exporters and default mesh deflections. Kerf's warnings show with the file's name; a result that can't be written
  (still being worked out, failed, or a sketch as a mesh) says why. STEP takes a sketch's faces too.
- A 3D mouse on Windows and macOS, once the owner has read the spike's write-up and the vendor's terms (on Linux it
  comes before 1.0, in keys 3).
- Assemblies: before 1.0, after 0.12.0 (*settled*, owner, 21 December 2026; soon after 1.0 by the ruling of 4 December
  2026), planned in [assemblies.md](assemblies.md), with a 3D joint solver asked of Kerf (request 13).
