# A 2D constraint solver for Kerf: Swarf's requirements

*Swarf's request 10 to Kerf (docs/kerf-requests.md), 15 November 2026. Written for Kerf's owner and the Claude session
working on Kerf. It says what Swarf needs and why; the design, the names and the algorithms are Kerf's to choose.*

## Why, and why in Kerf

Swarf builds sketches by construction today (C20): shapes, outlines drawn a segment at a time, Booleans, offsets,
`MakeFace` and `MakeRegions`. Makers also expect **constrained sketches**, as in Fusion, Onshape or FreeCAD: draw
roughly, then say "this line is horizontal", "these two are tangent", "this is 40 mm", and the sketch moves to fit.

build123d has no solver, so Kerf.Modeling would gain something of its own. The solver's output is Kerf geometry, which
feeds `MakeFace`, `MakeRegions`, `Extrude` and the rest. Its hardest parts, reporting over- and under-constrained
sketches honestly and giving the same answer everywhere, fit Kerf's standards: `Result` diagnostics, wrong must be
loud, determinism, and tests built on worked numbers. Kerf already runs in the browser, interpreted and AOT, with
threads, so a solver in Kerf runs wherever Swarf does.

Swarf keeps what is Swarf's: how constraints appear in the sheet, dragging in the view, inferring constraints as the
maker draws, and which curves are construction geometry. The solver needs to make those possible (below), not do them.

## Scope of a first version

### Entities, in one plane

- **Point**
- **Line segment** (two points)
- **Circle** (centre and radius)
- **Arc** (centre, start and end, on one circle; or however Kerf prefers to keep it exactly)

Every entity has an **id the caller chooses**, so Swarf can keep its rows, selections and the solution's geometry
matched up. The plane is a Kerf `Plane`; the solver works in its 2D coordinates, and the solution can be had in 3D on
it.

Later, not now: ellipses and elliptical arcs, splines, and points or edges projected from a solid (for "sketch on this
face, lined up with that edge").

### Constraints

Each constraint has a caller-chosen id too.

| Kind | Between |
|---|---|
| Coincident | two points |
| On | a point and a line (its infinite line, and, as an option, the segment), circle or arc |
| Horizontal, vertical | a line; two points |
| Parallel, perpendicular, collinear | two lines |
| Tangent | a line and a circle or arc; two circles or arcs. Swarf mostly needs tangency at a shared end point (a slot, a fillet in a sketch) |
| Equal | two lines' lengths; two circles' or arcs' radii |
| Concentric | two circles or arcs |
| Midpoint | a point at the middle of a line (or an arc) |
| Symmetric | two points about a line or a point |
| Fix | a point (or an entity) where it is |
| Distance | point to point; point to line; between parallel lines. Also horizontal and vertical distance between two points |
| Length | a line |
| Radius, diameter | a circle or arc |
| Angle | between two lines, with the sense (which way round) kept; an arc's sweep |

**Dimensions are driving or driven.** A driving dimension sets a value. A driven (reference) dimension only measures
it, and reports what it is after solving. Swarf shows both, and a driven dimension never over-constrains.

Values are in millimetres and degrees, as everywhere in Kerf. A dimension may be any finite number the geometry allows;
a negative length or radius is a misuse, as it is in Kerf's objects.

## What a solve gives back: wrong must be loud

A solve is a `Result`. The success case carries the solved positions; the failure case carries diagnostics.
Everything below is something Swarf would show the maker, so it needs to be exact, specific and in words.

1. **Solved:** every entity's solved geometry, by id, both as numbers and as Kerf geometry: points, and edges or curves
   that `MakeFace` and `MakeRegions` take, and that stay matched to the entities' ids.
2. **Degrees of freedom:** how many remain. Zero means fully constrained. When there are some, **which entities (or
   which of their coordinates) can still move**, so Swarf can colour the free geometry, as Fusion's blue and black.
3. **Redundant constraints:** consistent but unnecessary (a third equal length that follows from two others), named,
   as a warning. The sketch is still solved.
4. **Conflicting constraints:** a set that can't all hold (a line both horizontal and at 30°), named: the smallest
   group that conflicts, or the constraints involved, so the maker can see which to remove. This is a failure, not a
   nearly-solved sketch.
5. **Not converged:** a failure saying so, with how far from satisfied it got and which constraints were furthest. A
   sketch that "nearly" fits must never be returned as solved.
6. **Flipped:** when the solution reached a different configuration from the one drawn (an arc bulging the other
   way, a triangle mirrored, a tangency switched to the other side), a warning naming the entities. The maker drew one
   shape on purpose.
7. **Driven dimensions:** each one's measured value.

Misuse (an unknown id, a constraint between entities of the wrong kinds, a null) is an `ArgumentException`, as Kerf does
elsewhere. Anything a maker's sketch can cause is a `Result`, never an exception.

## How it behaves

- **Starts from the sketch as drawn.** The given positions are the starting point, and the solution is the nearest
  one that satisfies the constraints. This is what keeps a sketch looking as drawn, and avoids flips.
- **Deterministic:** the same input gives the same output bit for bit, on every platform Kerf runs on, including the
  browser's interpreter and AOT, and with threads or without. Swarf caches results by their inputs and exports C# that
  must give the same geometry.
- **Robust near the edge:** near-parallel lines, near-zero lengths, a point nearly on a line. Either it solves, or it
  says what's wrong. It never returns nonsense.
- **Tolerance:** documented, consistent with Kerf's other tolerances, and used the same way for "satisfied",
  "redundant" and "conflicting".

## Interactive use: Swarf's dragging

When a maker drags a point in the view, the sketch must follow at frame rate, keeping its constraints, and moving as
little else as possible.

- A way to **solve with one or more points pulled towards a target position** (soft, not fixed): the dragged point
  goes as near the target as the constraints allow, and the rest moves as little as it can.
- **Fast enough to drag:** a typical maker's sketch (up to about 50 entities and 100 constraints) re-solved from the
  last solution in well under a frame (16 ms) on the desktop. In the browser, interpreted, it should still be usable;
  AOT should be close to the desktop. Please measure and report both.
- **Re-solving from a previous solution** after a small change (one dimension's value, one point moved) should be
  cheap. A structure kept between solves is welcome, as long as the results are identical to a solve from scratch.

## What Swarf will build on it (for context, not for Kerf)

- A **constrained sketch** row, whose entities and constraints are edited in the view and the inspector. Its value is
  an ordinary sketch that construction operations accept (C20), and its outline goes to `MakeFace` or `MakeRegions`.
- **Dimensions as rows** or arguments, so a sketch can be driven by named numbers and parameters, like everything else
  in a sheet.
- **Colouring:** free geometry in one colour, fully constrained in another, conflicting constraints in red with
  Kerf's message.
- **Inferring constraints while drawing** (snapping to horizontal, to a point, tangent at an end).
- **Export to C#:** the sheet's constrained sketch written as calls to Kerf's solver, giving the same geometry.

## Platform and licence

- **Managed C# only:** no native code, so it runs in the browser (interpreted and AOT) as on the desktop.
- **Licence:** Kerf.Modeling is Apache 2.0, and Swarf is Apache 2.0. The solver must contain no GPL or LGPL code:
  nothing ported from SolveSpace (GPL 3), NoteCAD's NeoGeoSolver.NET (GPL 3) or FreeCAD's PlaneGCS (LGPL).
  - **Permissive solvers** may be read and ported with their notices: ezpz (MIT), sketch-solver (MIT or Apache 2.0),
    fiksi (MIT or Apache 2.0), laman (MIT or Apache 2.0).
  - **The usual method** is published and free to use: residual equations, Newton's method and Levenberg–Marquardt
    from the drawn positions, and a QR or SVD of the Jacobian for degrees of freedom, redundancy and conflicts.
- **Test cases:** sketch-solver's test corpus is derived from SolveSpace's and FreeCAD's tests, under their licences.
  Write test cases fresh.

## How Swarf will judge it

- **Each constraint kind:** a small sketch, solved, checked against hand-worked geometry.
- **Classic sketches:** a fully constrained rectangle (DOF 0), a slot (two lines and two tangent arcs, dimensioned), an
  L bracket profile, a hexagon from one radius and equal sides, a rounded rectangle with sketch fillets.
- **The failure cases:**
  - a conflict, with the conflicting constraints named;
  - a redundancy, with a warning naming it;
  - an under-constrained sketch, with the free entities named;
  - a case that doesn't converge, reported as a failure;
  - a flip, with a warning.
- **Determinism:** the same sketches solved on Windows, Linux and macOS, and in the browser, interpreted and AOT, with
  identical results.
- **Dragging:** timings for sketches of 10, 50 and 200 entities, desktop and browser.

## Examples of what Swarf would write

These are illustrations of intent, not an API. Kerf names and shapes it.

```csharp
// A 40 × 20 rectangle, fully constrained: lines joined at their ends, horizontal and vertical, two lengths, a corner fixed.
var sketch = new ConstrainedSketch(Plane.XY)
    .Line("bottom", (0, 0), (38, 1)).Line("right", (38, 1), (39, 19)).Line("top", (39, 19), (1, 21)).Line("left", (1, 21), (0, 0))
    .Coincident("bottom.end", "right.start").Coincident("right.end", "top.start").Coincident("top.end", "left.start").Coincident("left.end", "bottom.start")
    .Horizontal("bottom").Horizontal("top").Vertical("left").Vertical("right")
    .Length("bottom", 40).Length("left", 20).Fix("bottom.start");
Result<SketchSolution> solved = sketch.Solve();
// solved.Value.DegreesOfFreedom == 0; solved.Value.Curves() -> four edges; MakeFace(...) -> 800 mm²

// Add .Angle("bottom", "left", 80): fails, naming the angle and the horizontal and vertical constraints it conflicts with.
// Remove .Length("left", 20): solves, 1 degree of freedom, with "left" and "right" (their lengths) free.
// Drag: sketch.Solve(new SolveOptions { Drag = [("top.start", (45, 25))] }) -> the top-right corner as near (45, 25) as the
// constraints allow (here: only the free length can change).
```

## Questions for Kerf's owner

1. **Placement:** in Kerf.Modeling, or a package of its own (Kerf.Sketching, say), since build123d has nothing to
   follow?
2. **The arc's representation:** which one keeps arcs exact and tangency robust?
3. **Timing:** any preview builds along the way would let Swarf start the UI while the solver is finished.
