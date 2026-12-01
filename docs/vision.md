# Swarf: what it is for

*Written 14 November 2026, from the owner's brief and the first planning conversation. This isn't a specification:
Swarf will grow one step at a time. It records the goals and the ideas the owner has agreed to, so that later work
starts from them. The decisions that are expensive to change are in [conventions.md](conventions.md); the order of
work is in [roadmap.md](roadmap.md).*

## In one paragraph

Swarf is an open-source CAD application for **makers and hobbyists**, built in C# on Avalonia over Kerf
(Kerf.Modeling, the port of build123d, over Kerf.Kernel, the managed port of Open CASCADE). It makes **functional**
geometry: a model is a sheet of pure operations on immutable values, so any intermediate result can be shown,
reused, compared or exported as C#. It runs on the desktop first and is designed from the first day to run in the
browser through WebAssembly, which Kerf allows because it is pure managed code with nothing native. Parts of it, the
viewer above all, should also serve as a VS Code extension (as build123d has its OCP viewer) and inside Bento.

## Who it is for

Makers and hobbyists: people with a 3D printer, a CNC router or a laser cutter, who want parametric models without a
professional CAD package's cost and weight. That means:

- Sensible defaults, plain words, and few modes. Millimetres and degrees, as Kerf uses.
- STL, 3MF and STEP out for printing and machining; drawings and tolerances matter less than in engineering CAD.
- Parameters a user can change later ("make it 5 mm wider") are central.

## The sheet

The owner's model of the document: **a spreadsheet without the grid**, or rather with a grid of three columns.

| Name (optional) | Operation | Output |
|---|---|---|
| `width` | Number: 40 mm | 40 mm |
| | Box: `width` × 20 × 10 | solid, 8,000 mm³ |
| `top edges` | Edges › group by Z › last | 4 edges |
| | Fillet: `top edges`, 2 mm | solid, 7,931 mm³ |
| `hole` | Cylinder: r 3, h 20 | solid |
| | Cut: `hole` | solid |

- **A row works on the row above by default.** Most models are a chain, and the chain needs no wiring.
- **A row can name another row's result instead,** to reuse geometry or a value. One result can feed many rows (a
  body used by several Booleans).
- **The output column shows each result:** a summary (type, volume, count), a thumbnail, or an error with the
  kernel's diagnostics.
- **Later, the sheet becomes a program:** settings constants for parameterisation, conditions (if/else, switch),
  loops (for, while, until) and functions (a block of rows with inputs, reusable as an operation). Each maps to C#.
  Blocks nest, shown indented, like code.
- **Errors are values.** A failed row shows its error; rows depending on it show that they couldn't run. Later an
  "is error" condition can branch on a failure, to try an alternative.

### Showing what depends on what

Git-graph lanes beside the rows were considered and **rejected**: with many references they become spaghetti.
Instead:

- **Highlight on hover or selection:** the rows a row uses, and the rows that use it, light up; nothing is drawn
  permanently.
- **A count of uses** on a row that several rows use.
- **Trace from the view:** clicking a face highlights the row that made it (through Kerf's shape history).
- A wider view of the sheet in the main area, if it is ever needed, using the same data.

### Showing the model at any row (a requirement)

Every row's result is kept, so selecting a row shows the model as it stood there. Two rows can be compared. The
operands of the selected operation can be shown in the view: the tool of a Cut in translucent red, for example.

## Selecting geometry: selectors, never indices

An operation that works on part of a shape (fillet these edges, extrude that face) stores a **selector**: a query in
Kerf.Modeling's selector language, such as "edges, grouped by Z, the last group". It never stores "edge 7", which
silently means another edge once anything upstream changes.

- **Picking suggests selectors.** Picking edges in the view offers a few selectors that select exactly those edges,
  simplest first.
- **A selector wizard** builds one step by step for the selected object, showing live what each step selects.
- **Loud, not wrong.** A selector also remembers a fingerprint of what was picked. If an upstream change makes it
  select something quite different, the row warns rather than carrying on quietly.

## Sketches

2D sketches with **constraints**, which needs a constraint solver. Sketches built **build123d-style** (lines, arcs,
offsets, Booleans of 2D shapes, placed by locations) are wanted too, and come first.

## The window

A **view** and a **sidebar**. The view starts with an isometric view of the origin.

The sidebar:

- **The sheet,** always visible at the top: it is the model.
- **The inspector** below it: the selected row's **parameters** (inputs and options) at the top, the **properties**
  of its result underneath. One panel, because selecting a row selects both the operation and its result.
- **The toolbox** mainly as a **command palette** (Ctrl+K or Space) and a small toolbar that appears near the
  selection in the view, offering what can be done to it; a toolbox tab for browsing as well.

**Clean and modern:** one accent colour, light and dark themes, generous spacing, a single icon set, animation used
only to keep the user oriented (camera moves, panels opening).

## The camera

- **Orbit about the point under the cursor,** found when the button goes down, with a small marker at the pivot.
  Over empty space, the last pivot or the model's centre.
- **Turntable rotation by default:** Z stays up unless you roll the view, and Level the view brings it back (the
  owner's ruling, 1 December 2026); free trackball as an option.
- **Zoom towards the cursor,** never through the model. Fit all; fit the selection.
- **A clickable view cube,** animated moves between views. Double-click a face to look straight at it. Perspective
  or orthographic.
- **Camera history,** back and forward like a browser; saved views. Trackpad gestures; a 3D mouse later.

## Picking overlapping and hidden geometry

- **Everything under the cursor:** hold a key (or long-press) for a small list of every vertex, edge, face and body
  along the line of sight, with icons. Hovering an entry highlights it; Alt+scroll steps through them.
- **Selection filters** (vertex, edge, face, body), with nearby edges and vertices winning over the face behind them.
- **Select similar:** all parallel edges, all faces of the same radius. The result is a selector, so it feeds the
  selector suggestions above.
- **Box selection:** one drag direction selects what is wholly inside, the other what crosses (AutoCAD's convention).

## Seeing inside and behind

- **Section planes and boxes,** dragged in the view, with the cut faces filled and hatched.
- **Focus:** the selection solid, everything else ghosted (translucent, with outlines).
- **Hidden edges dashed,** from Kerf's hidden-line removal.
- **Peeling:** hide what is under the cursor with a key and a click; isolate; show all.
- **Exploded views** of models with several bodies.

## Beyond the app

- **VS Code:** a `Show(part)` call in a user's C# program sends the model to a viewer in VS Code, as build123d's
  OCP CAD Viewer does.
- **Bento:** Bento (a separate, closed-source spreadsheet that holds Kerf models in cells) shows models with
  three-cad-viewer in WebView2 today. It could use Swarf's viewer instead. Swarf must not depend on Bento; Bento
  may depend on Swarf's packages.
