# Kerf 0.14 in Swarf: a plan

*Written 29 December 2026 from Kerf's own list of what changed in 0.14.0-preview.1. Kerf 0.14.0 isn't finished: its
release will hold many more changes, nearly all fixes. The owner approved the steps the same day (What's decided, below).*

It ships as **Swarf 0.14.0**, after 0.13.0, which stays on Kerf 0.13.1. The preview is never merged into `next/0.13`: it
is tried on a branch of its own (`kerf/0.14.0-preview.1`).

## The order

1. **Now, on the preview:** find what goes wrong, and report Kerf's faults while they can still be mended in 0.14.0.
2. **Now, whichever Kerf comes:** the design of B12, for the owner to review: [Picks that last](lasting-picks.md).
3. **When Kerf 0.14.0 is released:** part A in full, then part B.

Nothing that depends on the preview's exact figures (hashes, volumes, kept files) is recorded until the release, or it
would all be done twice.

## A. Taking Kerf 0.14

Sizes: S is a few lines and their tests, M a day-sized branch in one review, L a new kind of value or way of working.

| # | Step | When | Size |
|---|---|---|---|
| A1 | Build, and run the whole suite. Sort each failure: Swarf's to change, a fault of Kerf's, or a result that is now right | preview, then release | M |
| A2 | Run `KerfStillTests`; take out each check whose fault is mended, with its row in C37 | release (the preview says which to expect) | M |
| A3 | **Words for the new warnings,** below | release | M |
| A4 | **Check fit** trusts a Boolean that Kerf made again and checked (`boolean.retried-with-seams-turned`, `boolean.retried-one-after-another`, `boolean.curve-ran-away`), and stays in doubt of `boolean.section-edge-undecided` | release | S |
| A5 | **Up to a face** tells a split that failed from a face that isn't across the path, and gives Kerf's reason | release | S |
| A6 | Kerf now checks its own results (its issue 214, after the preview). Go through the checks that cover no known fault, `Threads`, `NutTraps`, a taper's `Guard` and Swarf's own volumes, with the owner | release | M |
| A7 | Run the saved scans of batches 8 to 11 again, then design models again | preview for the faults said to be mended, then release | M |
| A8 | Look at the kept files and the guide's models: a rounded corner may have a face fewer, so a pick by number may need making again | release | S |

### A3's words

| Kerf's code | What Swarf says now | What it should say |
|---|---|---|
| `exchange.precision-lost` | part of the file couldn't be written, which is **wrong** | the whole file is written, but the part is so far off or so wide that the format moves its points; move it near the origin, or export STEP |
| `mesh.open`, as a warning | faces are coarser than asked, which is **wrong**, and then the mesh is open, a second time | once: the mesh is open |
| `construction.loft-folds` | add sections, which makes a sharp crease **worse** | Kerf's reason: open the angle, or use fewer sections |
| `construction.sweep-folds`, `-failed` | the bend is too tight | also a corner that runs into another part of the sweep, a path that runs back along itself, or a check that wasn't finished |
| `fillet.reaches-feature` | couldn't be made; try smaller | a pin or a boss is in the way; the size that keeps clear of it, or add it after the fillet |
| `fillet.corner-patched`, `fillet.past-edge-end` | Kerf warns about this fillet | which corner isn't a true round, and by how much; that the chamfer runs on into a wall |
| the four Booleans made again, `boolean.section-edge-undecided` | Kerf warns about this cut | how it was made again, and that picks on its round faces may need making again; that two faces cross where the result isn't divided |
| `geometry.conversion-inexact`, of a sweep | there is no exact form | a slight corner in the path was smoothed over, and where |
| `modeling.patch-folds`, `-tangent-face`, as warnings | words for a refusal | the patch was made, but turns back over itself, or keeps a crease at an edge |

And a Shell's advice to shell before rounding goes from where it is no longer needed.

## B. New for makers

In order of use to a maker. Each is one pull request.

| # | Step | From Kerf | Size |
|---|---|---|---|
| B1 | **Rib:** a wall from an open sketch line, filled out to the solid's faces, for a gusset or a stiffener; and a **web**, several lines at once. The roadmap's ribs, which were to be built by hand; its draft and rounded feet stay Swarf's to add | `Rib`, `Web` | M |
| B2 | **Thin extrude:** a wall of a thickness along open lines or round an outline, inside, outside or centred | `ThinWall` | M |
| B3 | **Extrude the other way too:** a second distance, with its own taper; start a distance off the sketch; stop short of a face, or past it | `SecondAmount`, `SecondTaper`, `StartOffset`, `EndOffset` | M |
| B4 | **Up to a face that is too small:** carry the face on past its edges. Today the maker is told that it must lie across the whole profile | `ExtendTarget` | S |
| B5 | **Hole:** a drill's point at the bottom; a counterbore or countersink on the far side | `ModelHoleOptions` | S |
| B6 | **Revolve both ways,** by one angle or two, and **up to a face** | `ModelRevolveOptions`, `Until` | M |
| B7 | **Pipe:** a tube or a rod along a path, by its radius and wall, with no profile to draw | `Pipe` | S |
| B8 | **Cut a corner off:** a Chamfer of picked corners; flat faces and straight edges only | `Chamfer(part, vertices, distance)` | S |
| B9 | **Plane touching a face** at a point on it, to sketch on a cylinder's side | `Frame3D.TangentTo` | S |
| B10 | **A surface through a grid of curves,** put off from 0.13.0 for Kerf's issues 151 and 152. First see that both are mended, and that what it makes can be thickened | `NetworkSurface` | L |
| B11 | **How sure?** gives an answer for more sketches: those of lines and arcs that meet can now be exact, so "not known" goes from its words and the guide | `Assurance` | S |
| B12 | **Picks that last, by tags:** a face named in the sketch it came from is found after later steps, where a pick now goes by place and shape. A change to how selectors work: the design in 0.14.0, a first implementation in 0.15.0 | `WithTag`, `TaggedFace` | L |

Up to a face, for Extrude and Revolve, took Kerf up to 30 s on ordinary parts: B4 and B6 need **Try for** and a Stop, as Up
to the next face has.

**Left out, and why**

- **Placements along a curve:** Pattern along a path does this.
- **Plane midway between two faces, a box with a margin:** Swarf has the first, and the second is for code.
- **A drawing without its seams:** Swarf makes no drawings yet.
- **Fillets of varying radius:** not in the preview, and Kerf 0.14.0 now takes fixes only. The roadmap has them soon after 1.0.

## What's decided (owner, 29 December 2026)

- **B1 to B11 go in Swarf 0.14.0.**
- **Picks that last, by tags (B12): designed for 0.14.0, and a first implementation in 0.15.0,** so before the file format
  freezes for 1.0, as they change how a pick is saved.
- **A thin wall is an option of Extrude,** as Taper is.
- **A pipe is a node of its own.**

## What the preview shows

Swarf builds on it with no change but the version. Of the 31 faults that `KerfStillTests` watches, **11 are gone**:

- Kerf #135: a patch that folds is called valid
- Kerf #149: a hollowed lofts mesh stays off it however fine
- Kerf #157: the one corner of a single closed curve isnt rounded
- Kerf #194: no face of a solid with a cavity can be moved
- Kerf #219: a round takes a pin beside it away
- Kerf #225: the mesh of a step narrower than its facets is open with nothing said
- Kerf #231: a move loses the edge where two bores cross
- Kerf #232: an outside wall runs on over its opening from a rounded edge
- Kerf #242: a ball sunk half way into a bar is taken whole
- Kerf #267: a draft of a side under a round throws
- Kerf 0.13.1's changelog: a dish beside a moved face is carried on straight

Each check goes only once the release shows the same.

### The whole suite

Run on 29 December 2026: 13,372 tests passed and 50 failed. **None of the 50 is a fault of Kerf's.** Eleven are the tests above. The
other 39 are Swarf's to change when the release is taken. Where Kerf now gives a solid that Swarf's test expects refused, the solid
was checked against a figure worked out another way.

| What fails | Tests | What Kerf does now | What Swarf changes |
|---|---|---|---|
| Moved faces: crossing bores, a hollow closed inside, a dish | 5 | right to 1e-5 mm³ against the same part made directly | the checks go, with their rows in C37 |
| Moved too far | 3 | refuses first, naming the depth there is | say Kerf's reason in Swarf's "too far" words again |
| Shell through a rounded top | 3, and 1 of the app's | makes it, and the walls are right below the round | see the rim, below |
| Shell outside, beside a rounded edge | 1 | right at 6,000 points | the check goes |
| A ball sunk in a bar | 1 | takes 118.388 mm³, as worked by numbers | `Booleans.Impossible` goes, if Kerf #248 is mended too |
| A pin beside a round; a draft under a round | 2 | refuses, and says why | the checks go; say Kerf's reason |
| A hole through a cone's point (Kerf #233) | 1 | refuses, where it took nothing and said nothing | the test needs another cut that Kerf misses |
| Meshes: narrow steps, hollowed lofts, turned splines | 7 | keeps to the tolerance asked, and closes | the tests need another mesh that strays |
| Patches that fold or cross | 7 | warns or refuses itself. The four narrow ones no longer cross, as a patch with arcs has another shape | say it once: today Swarf's warning and Kerf's both show |
| Patch: which side a belt of a ball faces | 1 | another shape of patch | Swarf's rule turns this one over between two near neighbours and says nothing: mend the rule |
| Loft: point names a step drops | 3 | Cut and Join keep the names, at the right corners. **Round corners moves a name from the point to the arc** | say that the point's name is gone, which nothing does now |
| Taper to a point | 1 | makes the cone, exactly | accept it, and refuse only past the point |
| Sweep along a closed curve | 1 | right to 3e-5 mm³. A closed spline is a slightly different curve | the test's figure leaves out the path's bend |
| Kept files; threads after a moved face | 2 | the new tag and patch warnings; a face that now moves | record again at the release |

**A shell's rim, which is new and needs words.** A shell opened through a face with rounded edges takes away everything under the flat
part of that face. Where the wall is no thicker than the round, the rim narrows to a sharp edge: a 2 mm wall under a 3 mm round is
2 mm thick at the side, and nothing at the top. Kerf says nothing of it. Swarf should warn, and say to round after the shell for an
even wall.

### The filed examples and the saved scans

**The 101 programs from the issues Swarf has filed** were run again on the preview, against what they gave on 0.13.1:

- **Most are mended**, or now refuse or warn where they were silently wrong.
- **23 are unchanged.** They are small things, requests, and faults Kerf hasn't come to yet.
- **Seven still refuse or are slow:** #160, #163, #190, #211 and #227 among them. Two more are now refused, one of them (#233) where it was
  silently wrong.
- **Four stopped at my limit of four minutes** part-way. What they had given by then was right.
- **One is worse.** The root of a twisted blade on a drum was rounded rightly at 0.2, 0.5 and 1 mm by 0.13.1, checked with a ball rolled
  along it. The preview refuses every radius (Kerf #275). It should be mended before Swarf takes 0.14.0.
- **Two refusals are new, and right:** extruding up to a target that covers only part of the profile, and a taper with a target, which was
  ignored. Swarf must give both in its own words (A3).

**The random scans** try simple shapes at everyday sizes, and check volumes and meshes by numbers. All three batches are done:

- **One silent fault:** a post on three ball feet that all pass through one point holds 13.47 mm³ too much when they are joined in one call
  (Kerf #274). Joined one at a time, it's right.
- **Meshes** of 28 kinds of part, 12 of each, twice: all keep to the tolerance asked, or say that they don't. The exception is two coarse
  meshes of hollowed lofts, where neighbouring walls cross slightly along the corner with nothing said, as on 0.13.1. A few
  lofts with a foot still mesh open, and each now says so. Cones with a hole or a cut are now as fine as asked.
- **Pots made by Hollow** are mended: none of 608 checks on each of five is wrong, where up to 81 were. **Bowls with a curved side aren't:** the
  edge where the side meets the floor is still loose by 0.16, and rounding the rim is still refused (Kerf #255).
- **Moving a bowl's rim up** by 1 worked on 0.13.1, and is now refused (Kerf #255).
- A bar with spline sides with a ball joined to it was 0.035 mm³ out, twice in 300, with a warning.
