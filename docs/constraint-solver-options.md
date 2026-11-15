# The constraint solver: options

*For C20's open question: write the solver, or port one. Written 15 November 2026, at the start of roadmap step 10. For
the owner to decide; nothing here is built on yet.*

*Update, 15 November 2026: asked whether the solver belongs in Kerf, Claude recommended it does (option 4 below):
it's geometry, build123d has none, and Kerf's diagnostics, determinism and browser support are what a solver needs.
It's Kerf request 10, with the requirements in [kerf-solver-requirements.md](kerf-solver-requirements.md).*

## What Swarf needs from it

- **2D, on a plane:** points, lines, arcs and circles; constraints such as coincident, horizontal, vertical, parallel,
  perpendicular, tangent, distance, length, radius, angle, equal, midpoint, symmetric and fix.
- **The answer as a sketch:** C20 says a constrained sketch is still a value that construction accepts. So the solver
  only moves points; Kerf makes the faces, as it does for an outline today.
- **Wrong must be loud.** It must say when a sketch is over-constrained or conflicting (and which constraints), when it
  is under-constrained (and what can still move), and when it hasn't converged. A sketch that "nearly" fits must never
  be shown as solved.
- **Stable and repeatable:** the same sheet gives the same sketch on every machine and in the browser (C12's cache, C9's
  export). It shouldn't flip to the mirror-image solution when a value changes a little.
- **Runs in the browser:** in .NET, interpreted WebAssembly (C2). So managed C#, not a native library.
- **Licence:** compatible with Apache 2.0 (C2).

Sketches are small (tens to hundreds of unknowns), so dense linear algebra is fine.

## The candidates

| Candidate | Language | Licence | State | Fits? |
|---|---|---|---|---|
| FreeCAD's PlaneGCS | C++ (Eigen, Boost) | LGPL 2.1 or later | Mature: FreeCAD's sketcher for over a decade | Only as a separate LGPL assembly; a large port |
| SolveSpace's solver (libslvs) | C++ | GPL 3 (commercial licence on request) | Mature | No |
| NoteCAD's solver, NeoGeoSolver.NET | C# | GPL 3 | About 35 constraint types, no releases | No, sadly: it's the only C# one |
| ezpz (Zoo, formerly KittyCAD) | Rust | MIT | Announced May 2026; used in Zoo's sketch mode; active, CI, changelog | Yes, ported to C# with its notice |
| sketch-solver (neoscad) | Rust | MIT or Apache 2.0 | Very new (2 commits), but well designed: DOF, conflicts, orientation flips, tests from FreeCAD and SolveSpace | Yes, ported; read for its design |
| fiksi (endoli) | Rust | MIT or Apache 2.0 | Published crate, about 170 commits | Possibly; its scope isn't documented |
| laman (arris-labs) | Rust | MIT or Apache 2.0 | Exact DOF and conflict diagnostics | Possibly |
| Write our own | C# | Apache 2.0 | — | Yes |

## The choice, as I see it

**1. Write our own in C# (recommended).**

- **How:** the unknowns are point coordinates (and radii); each constraint is one or two equations. Solving means
  driving the residuals to zero with Newton's method and Levenberg–Marquardt, starting from the sketch as drawn. That
  starting point keeps the solution near what the maker drew, which avoids flips.
- **Loudness:** a QR decomposition of the Jacobian gives the degrees of freedom and which constraints are redundant or
  conflicting, which is what wrong-must-be-loud needs. Math.NET Numerics (MIT) has QR and SVD, or a small dense
  implementation of our own will do at these sizes.
- **Why:** this is the standard method (PlaneGCS, SolveSpace and sketch-solver all work this way). Writing it in C#
  keeps one code path for desktop and browser, and puts the loud failures in our own hands.
- **Learning from others:** the permissive Rust solvers are good reading. Their code can be ported where useful, with
  their notice in NOTICE.
- **Effort:** a first version (points, lines, arcs, circles, the common constraints, with DOF and conflict reports) is a
  few weeks of work. The long tail is robustness: dragging, near-singular cases, and choosing between solutions. That
  improves with a corpus of test sketches, like sketch-solver's.

**2. Port ezpz to C#.** It is permissive, used in a commercial product and actively maintained, so it's well tested
where it matters. Against it: it's young, its documentation doesn't yet describe how it reports over-constrained
sketches, and following its upstream changes in a port is ongoing work.

**3. Port PlaneGCS as a separate LGPL assembly.** This is the same arrangement as Kerf.Kernel's: an LGPL library, kept
as its own file, which users can replace. It's the most proven option. Against it: it is a large port of C++ that
leans on Eigen and Boost, and a second LGPL component adds to what NOTICE and the README must explain.

**4. Ask Kerf for it.** A 2D solver that gives Kerf sketches would suit Kerf.Modeling too (build123d has none). It
could be a Kerf request (docs/kerf-requests.md), built once and used by both. That's the owner's call, since it's the
owner's library either way.

Ruled out: SolveSpace and NeoGeoSolver.NET (GPL 3), and native or Rust libraries called across a boundary (they
wouldn't run in the interpreted browser build).

## Sources

- [ezpz](https://github.com/KittyCAD/ezpz) and [Zoo's announcement](https://zoo.dev/blog/announcing-solver)
- [sketch-solver](https://github.com/neoscad/sketch-solver), [fiksi](https://github.com/endoli/fiksi),
  [laman](https://github.com/arris-labs/laman)
- [NeoGeoSolver.NET](https://github.com/NoteCAD/NeoGeoSolver.NET) (its
  [LICENSE](https://raw.githubusercontent.com/NoteCAD/NeoGeoSolver.NET/master/LICENSE) is GPL 3)
- [planegcs](https://pypi.org/project/planegcs/) (FreeCAD's solver extracted, LGPL 2.1 or later), and
  [FreeCAD's licence](https://wiki.freecad.org/License)
- [Geometric constraint solving](https://en.wikipedia.org/wiki/Geometric_constraint_solving) (overview)
