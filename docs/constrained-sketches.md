# Constrained sketches: a plan

*Written 16 November 2026, on Kerf.Sketching 0.1.0-preview.1 (Kerf's answer to request 10). A plan for the owner to
approve or change; nothing here is built yet. It finishes roadmap step 10, as C20 orders: construction first (done),
then constraints.*

## What preview 1 gives, tried

Kerf.Sketching is a package of its own (Apache 2.0, managed only, depending on Kerf.Modeling 0.7.0). A
`ConstrainedSketch` is an immutable value: points, lines, circles and arcs drawn roughly, each with an id we choose;
constraints and dimensions with ids too; and `Solve()`, a `Result<SketchSolution>`, giving every entity's solved
numbers and Kerf edges by id, ready for `MakeFace` and `MakeRegions`. It solves to the nearest positions to the drawing,
and the same bits everywhere.

Tried in a scratch program (Release, warmed up, on the owner's machine):

| Case | What happened |
|---|---|
| The README's 40 × 20 rectangle | Solved in 6 steps, residual 5e-16; the face is 800 mm² exactly |
| A slot: two lines, two tangent arcs, a distance, a radius, equal radii | Solved; 881.938040 mm², exactly 52 × 14 + π·7² |
| The same slot without equal radii (my mistake) | **Solved silently** to a tapered shape: it was under-constrained, and preview 1 can't say so |
| The rectangle plus an 80° angle (a conflict) | Failed, loudly, as `sketching.not-converged`, naming `v1`, `h1` and `a` as furthest from holding |
| A redundant constraint | Solved, with nothing said |
| A line dimensioned to 0 | Failed, `sketching.degenerate`, naming the line |
| Solving the same sketch twice | Identical bits |
| A chain of 10 lines (30 constraints) | 3 ms a solve |
| A chain of 50 lines (150 constraints) | 65 to 74 ms a solve, from scratch or after a change |
| A chain of 200 lines (600 constraints) | 4.5 to 5.6 s a solve |

So the geometry is right, and the failures it can see are loud. Three things are missing, and Kerf already plans the
first (the package's own docs list `sketching.conflicting`, `sketching.redundant` and `sketching.flipped` as to come):

1. **Degrees of freedom and what's free, redundant and conflicting constraints, and flips.** Without them an
   under-constrained sketch looks finished, as my slot did. That is the main way a sketch can be quietly wrong.
2. **Dragging:** there's no "pull this point towards here". Moving a point's drawn position (`WithPoint`) and solving
   again behaves well enough as a stand-in, since the solve stays nearest the drawing.
3. **Speed:** a 50-line sketch is four times slower than a frame, and 200 lines take seconds. Fine for evaluating a
   sheet; not for dragging bigger sketches.

These go to Kerf as feedback on request 10 (kerf-requests.md). None of them blocks starting.

## How it appears in the sheet

**One row, Constrained sketch, whose value is a sketch** (C20: a constrained sketch is a value construction
operations accept). It takes a plane or a face, as the other sketch rows do. Its drawing, the entities and constraints,
is edited in the view, not typed. Its dimensions are what the maker types, so they show in the sheet:

```
4  base      Constrained sketch   on XY                    sketch, 2 regions, fully constrained
     width     40 mm
     height    @height
     hole      ⌀ 8 mm
5  plate     Extrude              base, 4 mm
```

- **Dimensions are values like any other** (C8's spirit): `40 mm`, `@height`, `2 * @hole`. Changing one re-solves the
  sketch and everything after it, so a sheet can drive a sketch from named parameters. A driven dimension shows its
  measured value, greyed, and can be named and used by later rows.
- **The output** is a sketch of every region the curves enclose, from `MakeRegions`, so a dividing line or two
  crossing circles work as the Regions row does, and Extrude with a face selector picks among them. Curves that enclose
  nothing are named in a warning, as in the Regions row. Construction lines (helpers that aren't profile) are left out
  of it.
- **The row's state, loudly:** fully constrained, or how many degrees of freedom remain and what's free (once Kerf
  reports it; until then the row says plainly that this isn't known yet), or Kerf's error, naming the constraints.
  A failed solve is an error on the row; its last positions are drawn in red in the view to look at, never passed on.
- **Saved** in the `.swarf` file: each entity with its drawn position (the last solved one, so reopening solves to the
  same bits) and each constraint with its id and references; dimensions as their expressions.
- **Exported to C#** as the same calls: `new ConstrainedSketch(Plane.XY).Line("l1", …)…Solve()`, then `MakeRegions`
  of the edges, with the `Result` checked as the rest of the export does. A test compiles and runs it, as for every
  operation.

*Why one row and not a row an entity:* a rectangle alone is four lines, eight constraints and two dimensions, so
fourteen rows; the sheet would drown. Fusion shows a sketch as one feature for the same reason. The dimensions are the
part a maker reasons about by name, so those are what the sheet shows.

## Editing it in the view

A **sketch mode**: double-click the row, or its sketch in the view. The view turns to look straight at the sketch's
plane, the rest of the model faded behind it. The toolbar changes to sketch tools. Escape or Finish leaves it. Each
action is one undo step (C15).

- **Drawing:** line (a chain, click by click), rectangle, circle, arc (three points, or tangent from an end), point,
  and construction lines. Shapes add their constraints as they go: a rectangle is four lines with corners coincident,
  sides horizontal and vertical.
- **Inferring as you draw:** snapping to end points, middles and centres (coincident, midpoint), to horizontal and
  vertical (shown with a small glyph before the click), and tangent at an arc's end. What it infers is shown, and can
  be refused by holding a key.
- **Constraining:** select entities, and the picks panel offers the constraints that fit them (two lines: parallel,
  perpendicular, equal, collinear, an angle), as it offers operations for picked faces today.
- **Dimensioning:** a dimension tool. Click one entity or two, place the label, and type the value, which may be a
  name (`@height`). The new dimension appears under the row in the sheet.
- **Seeing constraints:** small glyphs beside the geometry (‖ ⊥ = and so on), dimensions as labels with arrows; click a
  glyph or a label to select it and delete or edit it.
- **Colour:** free geometry in one colour, fully constrained in another (Fusion's blue and black), conflicting
  constraints in red with Kerf's message. Until Kerf reports what's free, one colour for all, and the row's state says
  it isn't known.
- **Dragging:** drag a point or an edge and the sketch follows, keeping its constraints. Solves run off the UI thread,
  latest wins: a frame shows the newest finished solve, never an old one after a newer one. On release, one undo step.

## The assistants

Claude must be able to make and change constrained sketches too (C21), or the panel and MCP can't do what the view
can. A text form, close to the C# export: `line l1 0,0 40,0`, `horizontal l1`, `length width l1 40 mm`, and so on, as
an argument of the Constrained sketch row and through new tools (`sketch_add`, `sketch_constrain`, `sketch_dimension`,
`sketch_remove`). The row's state in words (fully constrained, free entities, conflicts) is exactly what Claude needs
to check its work. The skill gets a section; the showcase could be re-recorded with a constrained link.

## The order of work

Each part is a pull request with its tests, xUnit for Core and Avalonia headless for the view.

1. **Core.** The Constrained sketch row: the drawing as data, dimensions as expressions, solving in the evaluator
   (on its task, cancelled as other rows are), regions as the output, errors and warnings, saving and loading, the C#
   export compiled and run. Example sheets: a rectangle plate, the slot as a link, an L bracket, a hexagon from one
   radius. A test file of Swarf's own solver cases (the requirements' "how Swarf will judge it"), run against each
   Kerf.Sketching preview.
   *Done on a branch, 16 November 2026, on preview 3 (C20 says how it's built): the four classic sketches, the loud
   cases, export and the file in `ConstrainedSketchTests`; an example, a link whose length is a number at the top.
   The palette's row starts as a fully constrained 40 × 20 rectangle; the drawing is edited as text in the
   inspector until sketch mode. Taken onto Kerf.Sketching 0.8.0 from nuget.org with `main` (release 0.1.0, step 1):
   it already used 0.8.0's degrees of freedom and named conflicts and redundancy, so only a test changed (it hadn't
   removed the slot's `equal` where lines end in `
`, and passed only because the preview over-counted the slot's
   freedoms, as 0.8.0 fixed).*
2. **Seeing it.** The solved sketch in the view with glyphs and dimension labels, the inspector listing entities and
   constraints, the row's state. A failed solve's last positions in red.
   *Done on a branch, 16 November 2026 (C20 says how it's built): the viewer has marks and notes, which the app gives
   it when a constrained sketch row is shown; free geometry is coloured; the inspector's Sketch section gives the
   state in words, every entity with what of it is free, and the constraints in conflict or worth a look.*
3. **Sketch mode.** Drawing tools with inferring, constraining through the picks panel, the dimension tool, deleting,
   undo. Screenshots headless.
   *Done on a branch, 16 November 2026 (C20 says how it's built), and tried in a real window: in, the camera turned
   down to the sketch, a line drawn with its preview and made horizontal, selected, and the offers beside it.*
4. **Dragging.** Through Kerf's drag (preview 3 has it), measured.
   *Done on a branch, 16 November 2026, and tried in a real window (C20 says how it's built). Solved on the UI thread,
   only the newest pointer position each time it's free: under a millisecond a step for a maker's sketch (preview 3's
   figures), so no worker thread is needed yet. Not measured in the browser.*
5. **The assistants.** The text form, the tools, the skill, CLI and MCP.
   *Done on a branch, 16 November 2026 (C21 says how it's built). Tried for real: asked for an L bracket profile with
   its three sizes as inputs, fully constrained, Opus 5.5 built it right the first time ($0.11): an inputs object, the
   profile drawn whole, three dimension rows referring to the inputs, an equal constraint for the second leg, fully
   constrained, extruded to 4,440 mm³.*
6. **The browser.** Timings interpreted and AOT; it should simply work, being managed.
7. **Colouring what's free, conflicts and redundancy,** as soon as Kerf reports them (could come earlier, in 2).

## What needs deciding

- **One row with dimensions in the sheet** (recommended, above), or entities and constraints as rows of their own.
- **Starting before Kerf reports degrees of freedom:** recommended, with the row saying plainly that whether the sketch
  is fully constrained isn't known yet. Parts 1 to 3 don't depend on it.
- ~~**The package source.**~~ *Settled:* the work stayed on branches until Kerf.Sketching was on nuget.org (0.8.0,
  versioned with Kerf), and merges from release 0.1.0's step 1.
- **C20's update.** When part 1 is approved, C20 gains an "as built" for the constrained sketch row, and probably a new
  convention for how sketch mode and dimensions in the sheet work, proposed first.
