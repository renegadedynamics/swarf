# Requests for Kerf

*Kerf may be changed for Swarf's needs only by a reviewed pull request in Kerf's own repository, and Swarf builds only
on a published Kerf (C5, owner, 19 November 2026; during the offline period, 23 November to 10 December 2026, an unreleased one from a local folder, C5); either way, when Swarf needs something Kerf lacks, or finds Kerf
doing something wrong, it asks Kerf's owner here: what, why, and a small example. The owner has said he'll make time for requests that
make sense (15 November 2026). Mark a request done, with the Kerf version, rather than deleting it.*

## Taking Kerf 0.7.0

*A checklist, written 15 November 2026 while 0.7.0 was being made. Taken with 0.7.0-preview.1 the same day: items 1 to
6 and 8 done (the preview comes from a local folder through `nuget.config` until it's on nuget.org, so CI can't
restore it yet); item 7 waits, as the preview has no .NET 11 builds. Kerf 0.7.0 from nuget.org taken on 16 November
2026: the local source is gone, every test passes, and a fresh Release build is in `artifacts/swarf-desktop`. It has
no .NET 11 builds either, so item 7 still waits.*

1. Set `Kerf.Modeling` to 0.7.0 in `Directory.Packages.props`. Build with warnings as errors, and run every test.
2. **Request 1 (portable packages):** if it's fixed, remove `continue-on-error` from the Linux and macOS jobs in
   `.github/workflows/ci.yml`, and see them pass.
3. **Requests 4 and 5 (chamfer):** re-run request 4's example. The chamfer should give a failed `Result` (or succeed),
   not "Chamfer failed: Sequence contains no elements".
4. **Requests 6 and 7 (`Selector.For`):** replace the search inside `Kerf.Swarf.Core.Selection.SelectorSearch` with
   Kerf's, keeping its signatures. The selection tests should pass unchanged, since the interim search was written to
   give Kerf's answers.
5. **Request 8 (`MakeFace` dropping curves):** check that Kerf now refuses a tail. Keep Close's own check
   (`swarf.segments-left-out`) unless Kerf's error says as much.
6. **Request 9 (regions):** add the Regions row (`sketch.regions`): curves and outlines in, a sketch of the regions
   out, Kerf's warnings about curves enclosing nothing shown on the row, exported as `MakeRegions(…).Value`. Then
   finish roadmap step 10's Regions section.
7. **.NET 11:** if 0.7.0 carries .NET 11 builds, act on spike C (`docs/spikes/c-dotnet-11.md`) as the owner decides.
8. Publish the browser head and run `tools/browser-screenshots.mjs`, then publish a fresh Release build of the desktop
   app to `artifacts/swarf-desktop` for the owner.

## Taking Kerf 0.8.0

*16 November 2026 (the Kerf agent's notes, from its CHANGELOGs): `Kerf.Modeling` and `Kerf.Sketching` 0.8.0 from
nuget.org; the packages carry IL only, so the desktop app and the command line set `PublishReadyToRun` when published
for a platform; fillets and chamfers build at their limits and refusals state the real limit; a fillet round a
re-entrant corner that 0.7.0 mitred (valid and wrong) now rolls round it, or fails.*

## Taking Kerf 0.9.0

*20 November 2026: `Kerf.Modeling` and `Kerf.Sketching` 0.9.0 from nuget.org, taken with no change to Swarf's code:
every test passes and every kept file gives the result it gave on 0.8.0. What it brings, from Kerf's changelogs and
the audit of 19 November (roadmap, "Closing the gap", phase 0):*

- *Request 11 is answered: thickening a curved face inwards past its centre fails (`modeling.thicken-failed`), saying
  the most that fits.*
- *Request 12 is answered (Kerf pull request 89, from Swarf's side): extruding, revolving, sweeping or thickening
  something with no faces fails with `modeling.no-faces`, and a loft's section with none likewise. Swarf's own check
  for a sketch with no faces stays, as it says more (that the sketch has only points, where holes go).*
- *Edges or faces taken from another copy of a shape fail with `modeling.foreign-selection` in chamfer, draft and an
  offset's openings (the last was quiet: a closed box came back); fillet's failure takes the same code.*
- *Operations record what they made (Kerf pull request 88): `Select.New` answers for extrude, revolve, mirror, a solid's
  offset with no openings and the primitives, as it did for Booleans, fillets, chamfers, drafts and lofts; asked of a
  shape with no record it selects nothing and warns (`modeling.no-history`), where it threw. Shell, thicken, sweep and
  a tapered extrude still record nothing. This is what format 4's made-by step (D5, F14) is built on.*
- *A chamfer's time limit is kept when the thread pool is busy (Kerf pull request 91): it could run for seconds past
  it and come back as a success.*
- *Kerf.Sketching gains ellipses, elliptical arcs, splines by their control points, and a solid's points and edges
  projected into a sketch as fixed reference geometry: what format 4's sketch references (D11, F11) are built on.*
- *An offset that makes no shape fails as `modeling.offset-failed` (it was `engine.null-object`), and a loop that
  touches itself as `modeling.loop-touches-itself`.*

## Taking Kerf 0.10.0-offline.1

*23 November 2026, for the offline period only (C5): `Kerf.Modeling` and `Kerf.Sketching` 0.10.0-offline.1, Kerf's
`main` at pull request 97 (bcc946c85), packed into a local folder by Kerf's `kernel/tools/offline-pack.sh`. Swarf's code
compiled unchanged (nothing of Swarf's set `OffsetMode` or `SelfIntersection`, and every hole it makes gives a depth).
What changed in Swarf:*

- *Request 14 is taken (above): warnings by code, Kerf's numbers said, draft and loft failures as Kerf's codes
  (`swarf.draft` and `swarf.loft`'s refusals of Kerf's throws are gone), a selector's failing step from Kerf.*
- *Offsets that left a face out now fail (`offset.face-left-out`), and shells whose walls meet fail first with
  `offset.faces-meet`; a result Kerf couldn't check warns (`offset.unverified`). `Explain` says each in Swarf's words.*
- *The hole's warning `swarf.hole-cuts-behind` no longer says the Kerf beneath cuts both ways: Kerf 0.10.0's `CutHole`
  cuts one way, and it is Swarf's own cutting, with Kerf's hole shape, that reaches behind, until a lane of its own
  switches to `CutHole`.*

## Taking Kerf 0.10.0-offline.2

*24 November 2026, for the offline period only (C5): Kerf's `integration/offline` at 7b9cb8b6d, which adds K1a (closed
meshes and the mesh writers) to offline.1. Swarf compiled unchanged (it sets neither writers' tolerances nor glTF's
producer), and its kept files give what they gave. Three requests are answered, released by Kerf 0.11.0: **39** (Kerf reads the
binary STL of 10,800 triangles), **40** (a STEP written "in inches" holds inches) and **47** (a turned and moved
part's mesh is closed, its corners shared). The tests that pinned Kerf's old behaviour now pin the new; Swarf's own weld,
STL reader and STEP unit reading stay until a lane of their own takes Kerf's in their place.*

## Taking Kerf 0.10.0-offline.3

*24 November 2026, for the offline period only (C5): Kerf's `integration/offline` at 947933aa8, which adds K2 (the
classifier proves its crossings on B-spline faces, and an undecided point is `Containment.Unknown`) and the offline
feed's own fixes to offline.2. Five requests are answered, released by Kerf 0.11.0: **16**, **39**, **40**, **43** and **47**. What
changed in Swarf:*

- *Kerf's work is no longer done twice: `MeshFiles` (Swarf's STL and 3MF writers) and `SolidMesh`'s weld are deleted,
  Kerf's mesh on its shared points is read and Kerf's writers write it; `MeshImport`'s reading of a binary STL's numbers
  and its retry through text are deleted (its reading of a text file's numbers stays, request 50); `StepImport`'s own
  reading of the units is deleted (but for a unit with no name, request 51).*
- *An undecided point is never outside: `Checks.Decided` refuses in Swarf's words (`swarf.point-undecided`) wherever
  Swarf asks `IsInside`; `Explain` says Kerf's `measurement.classification-unknown` and `modeling.classification-unknown`;
  Check fit says a pair Kerf couldn't measure or intersect for it as not checked, saying why, and a contact it couldn't
  intersect as unknown; the print checks say a nut trap whose pocket they can't place as not checked as the trap's.*

## Taking Kerf 0.13.0

*24 December 2026, `chore/kerf-0.13`, from 0.12.1, from nuget.org. What it answers of the requests below, and what Swarf did:*

- **Mended, and Swarf's way round removed:** 85 (a section from an origin far off), 87 (a closed edge met at its seam), 103 (Round corners
  filling a hole), 108 (a loft's rail left out), 115 (circles between sections), 131 (a point lost from STEP).
- **Mended, with no way round to remove:** 86 (an open cylinder's volume fails now), 88 (a mirrored placement), 102 (a spline turned; the
  curves made with an end's way may change shape), 104 (part of a ring's face), 111 (a sweep's holes), 140 (distance to a part). 88 leaves one
  case: a mirror a BREP file keeps on a shell inside a solid is left there, with a warning, and the solid's volume is
  negative while its mesh faces out. `ExactSolids` makes such a mirror part of the solid, a shell at a time.
- **Said now, not mended:** 109 (a ring that twists back), 110 (thickening at a corner), 112 to 114 and 120 (sweeps that swell, run on, lean, turn over or
  crease). Swarf measures each itself and says it with its figures, so Kerf's word on the same thing isn't said beside it
  (`Warned.Instead`).
- **Still so on 0.13.0, with Swarf's way round kept:** 117 (an inward offset losing a piece, now warned of: `swarf.offset-lost-piece`), 123
  (108 of 360 offsets of letters fail, where 210 did), 132, 133, 134, 136 and 137.
- **Time limits:** Kerf has none now. Lofts, patches and Up to next's cuts are stopped by Swarf's own (C5).
- **Found while taking it, not asked for before:** a cone swept along a line trimmed from a longer one runs back to where the longer one starts, and is refused
  where it would come to a point first; `ProjectLines` of faces given one by one fails `engine.out-of-range`; the one corner of an outline that is one closed curve
  isn't rounded, though the same curve in two halves is; a bowl leaning out, shelled 35 to 45 mm outside, has a wall that stops
  short of the rim, closed by a tolerance of half its thickness (`offset.tolerance-grown`, a warning, where it should be
  refused; Swarf refuses it itself since 24 December 2026, `swarf.shell-stops-short`). Each was so on 0.12.1 too.

## Taking Kerf 0.12.1

*18 December 2026, `kerf/0.12.1`, from `kerf/0.12.0-preview.1`: from a local feed until 21 December 2026, when it was on
nuget.org, each of its six packages holding the same DLL as the feed's, and `nuget.config` went. Kerf
0.12.0 answers requests 70 to 82 and 67. What Swarf did:*

- **Infos** (`Severity.Info`, request 76): a node says Kerf's infos as notes (C24), so a Boolean Kerf made again and
  checked sound is a note whether it is exact or its gaps are within tolerance (request 75).
- **Whose** (requests 70, 71, 80 and 81): Swarf reads `Whose.Caller` as Kerf refusing what the model asked, and
  follows Kerf's `Bug` and `Refusal`; it no longer names Kerf's internal types. The trim probe gets all 13 cases right,
  interpreted and ahead of time.
- **Lofts** (requests 72, 73 and 74): the Gridfinity bin joins by shape again, its foot of planes, cones, lines and
  circles; a section edge on is said by its number.
- **The Mac hole test passes** (request 77).
- **Boxes** (Kerf's decision 3170): a shelled turned bowl now carries a box warning, said as Kerf gives it (request
  83).

## Taking Kerf 0.12.0-preview.1

*15 December 2026, `kerf/0.12.0-preview.1`: not on nuget.org, so the branch builds from a local feed (its
`nuget.config`) and isn't merged until Kerf 0.12.0 is published. What changed, and what Swarf did:*

- **One loft** (`Loft` with `ModelLoftOptions`): Swarf's Loft gains **Join corners**, by shape (`Matched`, the
  default) or in drawing order (owner, 15 December 2026). The Gridfinity bin joins in drawing order until request 72
  is answered.
- **Sweeps** (`ModelSweepFrame`, `SweepCorners`): "Turn with the path" becomes an optional axis the profile keeps
  facing (`Up`). Corners are Round (the default) or Mitred, and Transformed is gone (owner, 15 December 2026).
- **Splits check their pieces:** Up to a face says Kerf's refusal where its split fails, rather than that the face
  misses the profile. New codes for sweeps, lofts and splits are said in Swarf's words.
- **Fixed in the preview** (reported at the 10 December handover):
  - The leaning bowl's Boolean that came out 71.4 mm³ short, warned only `boolean.too-small-edge`, now gives the whole
    shell, 7126.2 mm³, with no warning. The bowl also shells 5 mm outside, where 0.11 refused it.
  - A split by a face no longer warns `boolean.solid-builder-unused-faces` on every ordinary pocket.
- **New for Kerf:** requests 72 to 82.

## Taking Kerf 0.11.0

*10 December 2026, `kerf/0.11.0`, from `kerf/0.11-early` (which took the pre-release `0.11.0-offline.1`): Kerf 0.11.0 is
on nuget.org, and Swarf builds on it. The offline period is over for Kerf (C5): `nuget.config` is gone, and every
request answered by an offline build is released by 0.11.0. Kerf 0.11.0 is its one rename before 1.0
(`docs/name-map/renames/0.11.0.tsv` in Kerf); what it changed after offline.1, and what Swarf did:*

- **Objects carry their warnings** (Kerf's unit ERR, decisions 3031 to 3036): Kerf's ambient capture
  (`Warnings.Capture`, `WarningScope`) is gone. `KerfWarnings` keeps what Swarf's code gives `Warned.Kept`, as before,
  and a node also says the warnings its value's objects carry that no node said before it (`KerfWarnings.Carried`, told
  by Kerf's diagnostic itself, so a Move after a shell still says nothing of the shell's). A measure that warns now
  throws the warning (decision 3031). This is the change C10's warnings paragraph waited for (Kerf's A5).
- **Whose an exception is** (decision 3035): `Diagnostic.Whose` replaces `IsKernelFailure`, `IsKernelArgumentError`,
  `IsKernelBug` and `FromException`. `KerfMarks` reads it, and the kernel's own argument errors, which Kerf now calls the
  caller's (decision 3034) but which in Swarf are the maker's sizes refused, as before; one of a bug's kind (a colour's
  component out of range) is still Kerf's bug (`kerf.engine-fault`), as `IsKernelBug` said. Kerf's expected failures (an
  approximation kept unwatched, a point it can't decide) no longer escape a public member (decision 3010), so Swarf no
  longer reads them by their internal types. Reading a failed result's value is the caller's (3034): where Swarf's code
  can't go on without a Boolean of Kerf's, `Warned.Value` throws Kerf's own error as its refusal (`KerfRefused`).
- **A split carries its Boolean's warnings** (decision 3033, gap G7): a face larger than the prism Up to a face splits
  leaves its own surplus out (`boolean.solid-builder-unused-faces`) in every ordinary pocket. `FeatureDepth.UpTo` reads
  it, and takes it as doubt only where the pieces don't hold the whole prism by volume.
- **Kerf.Modeling's results carry every warning** (decision 3033): placing a box flush on the outside floor of the shelled
  bowl, Kerf's Boolean comes out 71.4 mm³ short of the whole shell (7054.85 against 7126.2; the kernel's own Boolean gives
  −71.4, in 0.11.0-offline.1 too), warned only `boolean.too-small-edge`, which Kerf.Modeling dropped before. Swarf said the
  short figure; it now says the overlap isn't known. **To report to Kerf**: a wrong Boolean passed with a warning alone.
- **One set of forms per operation** (OPS-A and OPS-B): `Upcast` is `AsShapes`; a chamfer is one of three forms; `Wedge`
  takes its top corners as pairs; `Text.Make` takes `ModelTextOptions`; `ExportDxf` takes `DxfWriteOptions`; Booleans
  on kernel shapes are the kernel's `BooleanOperations`, which return a result. Exported code follows.
- **A chamfer by a length and an angle is at that angle** wherever its faces meet, or is refused
  (`modeling.no-solution`): `swarf.chamfer-not-square` is gone.
- **A Boolean made again to close its gaps says whether it is exact** (decision 3088): `Checks.Doubts` trusts
  `boolean.made-again-closed` where every one says `exact` 1, answering the question SWA left for the owner.
- **`GeomType` is `GeometryKind`** (decision 3144) on a shape, as on its enum: the C# property only; Swarf's saved
  selector text keeps `GeomType.X`.
- Kerf's decisions drafted with placeholder numbers were renumbered at the release (55101 is 3097, 7703 is 3022, and so
  on); Swarf's citations follow.

## Taking Kerf 0.10.0-offline.25

*7 December 2026, for the offline period only (C5): Kerf's `integration/offline` at 391fdafde, which adds to offline.24
the BREP read's follow-ups for Swarf's FreeCAD reader (Kerf's `fix/brep-read-followups`, its decisions 6201 to 6206)
and a regression test of Kerf's own. Taken by `kerf/offline-25-brep-budget`. Swarf compiled unchanged (`ImportLimits`
gains a ninth parameter, `MaxSubShapes`, and Swarf calls it by name and never deconstructs it). The four requests the
FreeCAD reader worked round (offline.22's taking, below) are answered, and so is the orientation Kerf took from any
character; the reader's workarounds are gone (C28):*

- *Answered: **the sub-shapes a BREP read builds, bounded as it reads them, with Cancel heard inside an entry**
  (decisions 6201 and 6203: `ReadLimits.MaxSubShapes`, every name in every entry charged before it is built, text and
  binary; Cancel every 4,096 names). Swarf's own reading of each BREP's table of shapes (`FreeCadCount` and
  `FreeCadBrep`, reviews 4 to 9) is deleted: the document's parts allowance is Kerf's budget of sub-shapes, and Kerf
  refuses a shape past what is left before building more.*
- *Answered: **what a read counted, or a budget shared by reads** (decision 6202: `BrepBudget`, passed to
  `Brep.Read(stream, limits, budget, token)`, charged what each read counted of the work it did, `Exceeded` naming the
  allowance that refused it). Each shape is read once against one budget for the document, where the reader read it up
  to 14 times, doubling a guessed limit from 10, and charged up to twice Kerf's count. A refusal by the document's
  placements or names is told by `BrepBudget.Exceeded`, a typed value.*
- *Answered: **a scaled root said** (decision 6205: the warning `exchange.root-scaled` with its `scale`; the copy's
  refusal gives `scale` too). The reader no longer gives the copy no room (`MaxExpandedShapes` 0) and tells the refusal
  by its limit, 0: it reads the shape and leaves it out where Kerf says it scaled the root, told by the code and its
  value.*
- *Answered: **no writes to standard output** (decision 6204): what OCCT's readers print is given in the read's
  failure.*
- *Answered: **an orientation OCCT doesn't write is refused** (decision 6206): `x25 0` is `exchange.malformed`, where it
  read as a forward name; such a shape is said unreadable.*
- *Open, if the owner wants the bound lower (ko25's review 1, S1): Kerf builds every entry of a BREP's tables, and
  geometry nothing uses, bounded only by the bytes, so one shape at the FreeCAD reader's 256 MB can hold about 3 GB
  (7,500,000 unused vertices, or 20,000,000 unused 2D lines, each from about a megabyte zipped). Read or refused within
  seconds, Cancel heard, so not a hang. A request would be a budget of entries and geometry, as of names; and, to
  refuse the shell of 4,000,000 names unbuilt, a count of parts at every place (`1 + Σ children` an entry) as the
  table is read.*

## Taking Kerf 0.10.0-offline.24

*7 December 2026, for the offline period only (C5): Kerf's `integration/offline` at 5d968d011, which adds to offline.22
(offline.23 was never taken) measures right on splines with short spans or extreme weights (decisions 5401 to 5411),
mitred offsets carried on straight (5301 to 5308), measured boxes (5501 to 5503), and upstream OCCT's fixes taken in four
parts (5601 to 5605, 5701 to 5706, 5801 to 5806, 6001 to 6009). Taken by `kerf/offline-24`. Swarf compiled unchanged,
with no warnings: nothing of Swarf's calls `TrimToLength`, switches on `ShapeBoxKind`, or passes weights. What changed in
Swarf:*

- *Request 66 is answered whole, and the box seam is reduced to what Kerf now does (C32, amended): a box Kerf measured
  from a fine mesh is a size with Kerf's note, carried by every reader that takes it as a figure (placing, the bed, a
  pattern's spacing, Check fit, Measure, an export) and said in Swarf's words; the inspector gives the size and how
  closely. The view's and the pictures' fineness where a size isn't known is Kerf's own estimate. A box still only an
  enclosure stays unknown, and `modeling.box-not-known` is said as a size not known.*
- *Request 60 (a) is answered: Kerf's usual volume of a solid with faces offset from a turned spline is right to its
  tolerance (the leaning bowl shelled outside 0.5 mm, 7126.212768 against 7126.212692 to 1e-10, where it read 7115.37).
  Swarf still measures such a volume to 1e-10 itself (`Volumes`), which could now go; left to a lane of its own. (b), the
  outward wall's rim, is untested here and still warned (`swarf.shell-rim-approximate`). On Kerf 0.13.0 (25 December 2026) (a) is right to 1.3e-7 on over 30 shapes, and (b) is
  answered for a turned spline, whose rim is exact, and no longer warned; over a lofted side it is still 0.0006 mm out of round (Kerf #162).*
- *Kerf's new refusals are said in Swarf's words (`Explain`): an edge a fillet or chamfer would leave as it is
  (`fillet.not-rounded`), a shell whose walls leave a gap (`offset.shell-open`), a thickening whose sharp corner can't be
  carried on straight exactly (`offset.mitre-not-straight`: Kerf.Modeling thickens with mitred corners, so Kerf's remedy,
  round joins, isn't Swarf's to offer), a size Kerf can't measure (`modeling.box-not-known`) and a length past a curve's
  end (`measurement.length-past-end`); and its new warnings: a Boolean's grown tolerance (`boolean.tolerance-grown`),
  a measured box (`measurement.box-measured`). A pattern along a path takes a curve's end only for a length asked at
  the path's end, to its last digits, where Kerf's search ran past it; a point within the path that Kerf couldn't find
  is its refusal, said by the node.*
- *The empty-faces list left by offline.22's taking: a shape drawn beside the one shown (a tool's ghost, another shown
  with it, one of several shown together) that can't be meshed is left out and said, the rest shown; a sketch's faces
  that can't be meshed while dragging are the drag's problem, not an escape from its loop; a face Every closed path can't
  mesh is refused in Swarf's words (`swarf.sketch-face-too-thin`'s); and `exchange.part-not-written` has Swarf's words.
  Not done: the view saying `meshing.faces-not-meshed` on a shape drawn with faces missing, and the assistant's picture
  noting it (that review's items 2 and 5).*
- *A STEP file's external references are refused, as Swarf reads one file's bytes; the words now say "other files", as
  Kerf now reads a reference whatever format it names.*
- *The kept files, written again on Windows from this build: one figure moved, `forms/sketch-with-a-spline-extruded`, its
  volume 1300.00078 to 1300 exactly and its area by 4e-8 (a spline's short span, decision 5401); the rest moved only in
  their last digits, or a box side near nought, and were left as they were. No kept file or example now fails.*

## Taking Kerf 0.10.0-offline.22

*6 December 2026, for the offline period only (C5): Kerf's `integration/offline` at 3085c3edf, which adds to offline.21
BREP reads bounded by what the data makes them do (Swarf's request 70, its BREP part; Kerf's decisions 5100 to 5106),
boxes known or not (decision 5051, `ShapeBox`; Swarf's request 66, its second half) and faces that mesh to nothing said
(decisions 5201 to 5203). Taken by `feat/freecad-documents` as it unparked. What changed in Swarf:*

- *Request 70's BREP part is answered: `Brep.Read` counts the items its table of placements makes
  (`ReadLimits.MaxPlacementItems`), the steps of its walks where the data's listings set their length (`MaxWalkSteps`:
  its check for a scale, an edge's curves, version-1 faces), and the copy a scaled root needs (`MaxExpandedShapes`),
  each before the work, refuses past them with `exchange.limit-exceeded` and its `count` and `limit`, hears Cancel
  throughout, refuses a placement that isn't rigid (`exchange.malformed`, `placement`, `departure`) and gives every fault
  as its failure (`engine.fault`). The FreeCAD reader's own reading of each BREP's table of placements (reviews 5 to 7)
  is gone; it reads each shape within Kerf's limits (C28).*
- *Three things Kerf's read doesn't give, which Swarf works round (C28), each a request if the owner wants it cleaner
  (**all three answered by Kerf 0.10.0-offline.25**, above, and the workarounds gone):*
  - *Kerf builds every sub-shape its table of shapes names, about 200 bytes apiece, bounded only by the data's bytes,
    and hears Cancel only between the table's entries: a shell naming one face 20,000,000 times (683 KB zipped) held
    4 GB, and one of 4,000,000 held Cancel for up to 2.2 s. So Swarf still counts the table of shapes itself, as Kerf
    reads it, before Kerf reads it (its counter of review 4, restored by its review 8). The request: a limit on the
    sub-shapes a BREP read builds, counted as it reads the table, and Cancel heard within an entry. And Kerf takes any
    character as a name's orientation (`x25 0` reads as a forward one), where OCCT writes only `+ - i e`.*
  - *Kerf doesn't say how many items a read counted, so a document's placements, which Kerf can't see across its shapes,
    are measured by Kerf's own limit, doubled from 10 until it reads (each shape charged at most twice Kerf's count).*
  - *Kerf makes a scaled root part of the geometry without a word, so Swarf gives it no room for that copy
    (`MaxExpandedShapes` 0) and tells the refusal by its limit, 0.*
- *Kerf's `Brep.Read` writes to standard output as it reads (OCCT's console lines: "File was not written with this
  version of the topology", "Not a TShape table", "Interrupted by the user"), seen in the FreeCAD reader's probes
  (review 8, N5). A library a desktop app reads files through shouldn't write to the console: a request to say these as
  diagnostics, or not at all. **Answered by Kerf 0.10.0-offline.25** (its decision 6204).*
- *`CheckedBoundingBox` returns a `ShapeBox` (known, an enclosure or unknown, with its reason): the box seam (C32) reads
  it in place of the result, with Swarf's own words and rules as they were. `Renderer.DefaultMeshOptions` is a result.
  Request 66 (b) is answered (Kerf's mesh defaults cope with a box that isn't known); the seam's own fineness rule stays
  until the seam moves into Kerf, as the owner ruled on 5 December 2026, which is a lane of its own.*
- *Not taken up here, for that lane: the empty-faces adoption list (Kerf's `fix/empty-faces-said`, its review 1): a part
  none of whose faces meshes now throws `meshing.failed` from `Triangulate()`, where it gave an empty mesh; that review
  found the view's `Load` then failing for the scene rather than the item, `ModelView.DragFaces` and
  `SketchFaces.WellInside` letting it out, and `exchange.part-not-written` with no words of Swarf's in `Explain` (not
  checked again here). Each is loud, none silent; no kept file holds such a part.*

## Taking Kerf 0.10.0-offline.21

*6 December 2026, for the offline period only (C5): Kerf's `integration/offline` at 5a157665d, which adds to offline.19
offsets of moved, turned and mirrored pointed faces (decisions 6801 to 6805), STEP reads bounded by what the data makes
them do (Swarf's request 70; decisions 7001 to 7008), the `SelectFrom` race fixed (decision 32801), and Kerf on Windows
again (decisions 5001, 5002 and 5008). Swarf compiled unchanged, with no warnings: `ImportLimits` gains a sixth
parameter, and Swarf calls it by name. What changed in Swarf:*

- *Request 68 is answered: a pointed cone's side thickened outwards is the thick cone, its outer cone carried on to its
  own tip (1671.27663 mm³ for a cone 20 across and 20 tall, by 2 mm), bounded, where it was a "solid" reaching the whole
  space; inwards it is built (1168.6218053 mm³ by 2 mm), and past where its wide rim reaches the axis (11.1803 mm) Kerf
  refuses it with that as a bound, said as what can't fit ("by 11.181 mm or more"), never as what fits.*
- *A point Kerf can't offset across (`offset.cone-apex`) is said for a shell or a thickening as that, with what to try
  (round or cut off the point, or one solid less another), before the general words, which blame the thickness.*
- *An approximation kept past its tolerance with nothing watching is now an `ArithmeticException` Kerf marks as its own
  (`geometry.conversion-inexact`), where it was an `InvalidOperationException` told Kerf's only by its frames: Swarf's
  one answer to whose fault it is (C10) now calls it Kerf's refusal in every build, the web app compiled ahead of time
  too (the trim probe has a case for it), and the searches that read Kerf's refusals of a kernel call as "can't" (a
  hole's sliver, a taper's outline areas, a thread's shape and sewing) catch it where they caught the old exception.
  As an error from Kerf.Modeling it is said as Kerf refusing to keep the approximation, with how far, where Kerf says.*
- *A STEP file past Kerf's read limits (now the model's nodes, each shared part counted everywhere it is placed, and the
  shapes copied to scale them, as well as the bytes Swarf sets) is refused before anything is built, with what to try; a
  fault of Kerf's reader's own, which threw, is now its failure (`engine.fault`), said as a bug in Kerf with Report a
  problem… offered, never as a file that merely isn't STEP. A part shared between assemblies is one node reached by two
  paths, and Swarf's walk places it at each.*
- *A ring of loft sections matched mirror-wise is refused (`construction.loft-folds`), already said in Swarf's words.
  Booleans now watch their whole work, so a fit past its tolerance in their checks is a warning on the result.*
- *The kept files, written again on Windows from this build, moved only in their last digits (at most 7e-15 relative, or
  a box side of 1e-16 against nought) and were left as they were. None holds a thickening across a point.*

## Taking Kerf 0.10.0-offline.19

*4 December 2026, for the offline period only (C5): Kerf's `integration/offline` at 78d15941a, which adds to offline.18
valid faces' boxes (K-40b, decision 12701), copies in a sketch's solve and the nearest other answer (requests 36 and 24,
decisions 12801 to 12810), the classifier's face index (decisions kidx-1 to kidx-3), and Booleans and measuring with a
mesh (request 38, decisions 3800 to 3809). Swarf compiled unchanged, with no warnings: neither
`Operations.BoundingBox` (now a `Result`) nor the sketch's new kinds are used anywhere. What changed in Swarf:*

- *Boxes: Kerf now says where it held a face only by a coarser enclosure than asked (`measurement.box-fallback`),
  request 66's first half, and the seam reads it (C32, amended): Kerf's box is read as a result, a box Kerf says fell
  back is unknown whether it is the whole space or, for the tight box, the face's loose one, and the node's
  `swarf.box-unknown` carries Kerf's words as its detail. Read through `Bounds()`, Kerf's warning would have landed on
  whichever node or surface first asked for a part's box (they are kept), and on none after. Swarf's words now say what
  is known: "its box isn't finite", or, where only the tight box fell back, "only by a box larger than it", with Kerf's
  reason wherever a box is refused or said unknown (the inspector, Measure, placing, the bed's face, exports). A reader
  that needs only an enclosure (a through hole's reach, how far a nut trap's or a thread's search goes) takes the loose
  box (`Boxes.Enclosure`), so it works where only the tight box fell back. Kerf's `measurement.box-fallback` has Swarf's
  words where it comes on a result. The kept files record a box as the seam reads it, "unknown" where it is.*
- *Valid parts' boxes hold, and grow by no more than the edges' tolerance: written again from this build, the kept files'
  only moves are boxes, by a last bit (about 1e-15), or by 1e-7 on ten sides of filleted and shelled parts and the
  imported filleted plate, where the tight box now cuts a side back to the face's edges only where that is proved. No
  volume, area, count, error or warning moved. Shapes Swarf makes, probed on offline.18 and offline.19 (the turned bowl
  and a turned spline, a quarter turn, a sphere, a torus, a filleted box, a sphere cut by a box, a cone, and each of
  these shelled in and out), give the same boxes to the bit, but for the bowl shelled inwards, whose tight box grows by
  up to 7e-6 at its rim, still holding.*
- *One part now says what it didn't: a cone that comes to a point, its side thickened outwards, is a "solid" whose faces
  reach the whole space (3.7e102 mm³), on both versions, with no word from Kerf (request 68). On offline.18 its loose
  box was finite, so its node said nothing and its volume was shown; its loose box is now the whole space, so the node
  warns `swarf.box-unknown`, as Kerf's geometry reaches infinity and Kerf says nothing, and its volume and area are
  shown "not confirmed: Kerf can't bound this part" (as every part's whose loose box isn't finite) wherever they are
  shown: the inspector, Measure and the assistants.*
- *Meshes: Kerf measures a mesh-only face by its triangles (a closed STL's volume 6000 where it was 0, its centre where it
  threw, an open one's volume and centre throw `mesh.open`, its box the triangles' exactly where it was 1e-7 larger).
  Swarf already measured meshes by its own triangles (the inspector, Measure, the print checks, Check fit, exports), so
  nothing it shows moves: a mesh's size in Measure, read from Kerf's box, loses that 1e-7 margin, below what it shows;
  its area is the triangles' on both. Swarf never asks Kerf for a mesh's volume or centre, never gives one to a Boolean
  (a mesh is refused by its kind first, C28) and never writes one to STEP or BREP (refused, `swarf.export-not-a-solid`),
  so none of Kerf's new `mesh.*` failures can reach a maker unsaid. Mesh to solid is still Swarf's own (20,000 triangles
  at most). (Superseded the same day by request 38's Swarf side, below: Swarf now asks Kerf for a mesh's solid and
  volume, and says every `mesh.*` code.)*
- *Sketches: `IsDimension` and Swarf's every switch over `SketchConstraintKind` mean what they meant, as Swarf makes none
  of the three new kinds; a sketch holding one (none can be written yet) is refused by name where it would follow its
  model's edges, as any kind it doesn't know is.*
- *The classifier's face index gives the same answers. Its one deliberate change, the offset check judging a crossing
  after a line in a face's plane, moves no result of Swarf's: every Shell and Thicken test, and the kept files, give what
  they gave.*

## Taking Kerf 0.10.0-offline.18

*3 December 2026, for the offline period only (C5): Kerf's `integration/offline` at 562561a56, which adds to offline.17
boxes for a face with an edge it can't read (decision 12602): an edge with no pcurve on the face, or a seam with one
pcurve where it needs two, as only a damaged shape has. Such a face is bounded by its edges where its surface is ruled,
by its surface's whole range (read through any trim) elsewhere, and on a surface that may continue past its knots by its
unread edges' curves projected onto it and verified, or else by the whole space; before, its boxes could be short by up
to 19 without a word. The offset size check, the ray proof and the helicoids' strip refuse such faces outside a short
list. A revolution's or extrusion's box now reads the curve beneath a trim, so a valid face whose pcurves run past its
meridian's trim is boxed there instead of short. No public API, diagnostic code or message changed (every member added
is internal). Swarf compiled unchanged, with no warnings. What changed in Swarf:*

- *Swarf never meets such a face from a file. Kerf's STEP reader builds every edge's pcurves: 72 STEP files read as
  Swarf's import reads them (NIST's 17 PMI files in both schemas, CTC-02 and CTC-05, NASA's twelve CRM files, Kerf's own
  reference and user-case files, the sample `imports/step-plate-filleted`) gave no face with an unread edge, and 14 solids
  damaged by hand (tori, cylinders, spheres, a loft, a turned and an extruded spline, each with a pcurve or a seam's
  second pcurve taken away) came back whole from Kerf's STEP writer and reader. Only a Kerf fault could hand Swarf one.*
- *Where one comes, Swarf says so and never takes its box for a figure (C32). A damaged face on a continued surface whose
  edge doesn't lie on it is boxed as the whole space, ±1e100, unsaid: Kerf's own tolerances meshed the part at 3.5e97 mm
  (six triangles), and Swarf's sixty-odd readers of boxes would have taken 2e100 mm for its size (a through hole 3.5e100
  long, a part set 1e100 below the bed). Every read of a box now goes through one seam, `Boxes`, which gives it bounded or
  unknown (a source test finds any other); a node whose result can't be bounded warns on its value
  (`swarf.box-unknown`); a node that needs the size refuses; and each reader outside a node says unknown in its own way:
  the view and Show draw the part by its edges' extent and say so (the VS Code viewer lists the warning), the inspector
  and Measure give its size as unknown, the assistant is told where it lies is unknown and its picture says how it was
  drawn, Check fit clears no pair by such a box, the face on the bed isn't turned onto by it, and an export turned for
  printing is set down by its mesh or refused as STEP. Request 66 asks Kerf to say it; the node's warning gives way to
  Kerf's then.*
- *Valid parts' boxes don't move. The topology probe (ko17's, 4,408 lines) and NIST CTC-02 (both files) and CTC-05 face
  by face, loose and optimal, give the same boxes to the bit on offline.17 and offline.18. Only a turned face past its
  meridian's trim moves, and Swarf makes none: its revolve trims a spline side to its whole range, which the face
  reaches exactly. Narrowed by hand to [0.1, 0.9], the face's loose box was 4.86 short of it on offline.17 (1.18 to 4.86
  a side) and now holds it by 1e-7 on every side; turned 22.5° and 22°, by 4.66 short, now holding. Its optimal box held
  on both (by its edges), and grows, still holding. Request 67 is new, found on the way: such a face read back from
  Kerf's own STEP file has a loose box 2.98 short of its own optimal box, the same on both versions.*
- *Meshes don't change: the 268 sample graphs' view, picture and export meshes have the same triangles and the same
  distances from every torus, sphere and cone face, and the seven STL files written are the same to the byte.*
- *No step of Swarf's is slower (offline.17 and offline.18 alternated, medians): the 82 samples evaluate in 14.2 and
  13.2 s in all, Check fit 13.4 and 13.0 s; CTC-05's print checks 13.5 and 12.7 s, Check fit 748 and 737 ms (twenty
  runs each); CTC-02 beside a box, Check 59.1 and 62.0 s, print checks 89.4 and 85.5 s, Check fit 170 and 163 s (three
  runs each). Its evaluation looked 11 s slower in those three runs, the passes disagreeing; eight more runs each, alternated,
  settle it: 59.6 and 59.5 s by median, the fastest 58.4 s on both. And offline.17's open timing is settled: thread-an-m8-bolt, evaluated alone twenty times on each
  of offline.16, 17 and 18 at a load under 4, runs in 4.13 to 4.35 s on all three wherever the machine was quiet, slower
  only in a process's first run and in the passes the load rose under (to 8.4 s on offline.16); by median offline.16
  took 5.76 s, offline.17 4.26 and offline.18 4.17. ko17's +0.77 s was the machine.*

## Taking Kerf 0.10.0-offline.17

*3 December 2026, for the offline period only (C5): Kerf's `integration/offline` at 41aa2c690, which adds to offline.16
analytic loose boxes that enclose their arcs (decision 12601): a torus's tube by a polygon about it, where OCCT took
eight points on it and fell short of a tilted torus; a sphere over a range past a pole by the sphere it covers; a cone's
end circle near its apex as an arc; angles more than a turn from zero reduced exactly; and a face flagged natural taken
for its surface's whole range only where its pcurves are proved within it. No public API, diagnostic code or message
changed (every class that changed is internal). Swarf compiled unchanged, with no warnings. What changed in Swarf:*

- *No code, and nothing a test pins. Only loose boxes move, of tori, spheres and cones; optimal boxes move by rounding
  at most (1.5e-14), and no whole box of a sample or of NIST's CTC-02 and CTC-05 moves.*
- *A wrong result is gone: a torus turned off the axes (a round edge filleted on a part turned at an angle) could have a loose
  box short of its face. A rod of radius 10 with both ends rounded by 2, turned 45° about x and 30° about y, was 0.11
  short in x on offline.16; it now holds the face by 0.18, checked against the torus on a refined grid over the face.
  Check fit clears a pair, unmeasured, when the bodies' loose boxes are farther apart than the least gap, so on
  offline.16 it could have cleared a pair whose nearest part was such a fillet. Tilted tori's loose boxes grow by up to
  0.48; tori that don't go round their whole tube (fillets, O-ring grooves, CTC-05's) are tighter by up to 4.9, every
  side still holding the face.*
- *Meshes don't change. Swarf's view (`Triangulate()`) and its STL export mesh at an absolute deflection, which BRepMesh
  doesn't take from the loose box: every sample with a torus (eight graphs) meshes to the same triangles, and its STL
  is the same to the byte. Only the assistant's pictures, meshed at a thousandth of the loose box's size, can move; one
  sample's deflection moved by 1% (0.0539 to 0.0545 mm), with the same triangles.*
- *No step of Swarf's is clearly slower. Run on offline.16 and offline.17 alternately, medians: the 82 sample graphs (six runs
  each) take what they took, evaluating 12.6 to 12.5 s in all, Check fit 14.7 to 12.7 s; NIST CTC-02 beside a box (three
  runs each) evaluates in 62.6 to 61.6 s and Check fit takes 180 to 173 s; CTC-05, the file with tori (twenty runs each),
  evaluates in 245 to 240 ms, its print checks take 13.0 to 12.3 s and Check fit 732 to 718 ms. Three runs had made
  CTC-05's print checks look 0.3 s slower; the twenty didn't bear it out. One graph is left unsettled:
  thread-an-m8-bolt, run alone twenty times each, evaluates in 4.20 s by median on offline.16 and 4.97 s on offline.17,
  but its fastest runs are equal (4.03 and 4.00 s), offline.17's runs are the more scattered, and the three passes had it
  0.1 s faster; it has no torus, sphere past a pole or cone at its apex, so this looks like the machine's load.*

## Taking Kerf 0.10.0-offline.16

*2 December 2026, for the offline period only (C5): Kerf's `integration/offline` at 06fe3e939, which adds to offline.15
a face's optimal box that reads its boundary both ways, each edge's 3D curve and its pcurve's image on the surface
(decision 12505), so it holds both, as far as Kerf's numerical search of each finds them (short by at most Confusion,
1e-7, where it reads a side itself). No public API, diagnostic code or message changed. Swarf compiled unchanged, with no
warnings. What changed in Swarf:*

- *No code, and nothing a test pins: every Swarf suite gives what it gave on offline.15. Optimal boxes only grow and loose
  boxes don't move. The topology probe's models (907 faces) grow by at most 1.1e-7 (planar faces 1.5e-14, whole models
  1.3e-8); NIST CTC-02 and CTC-05 face by face by up to 0.031 (CTC-02's cylinders, whose pcurves reach 0.031 past their
  3D edges), and CTC-02's geometry-only whole box by 2.1e-3 in z. Every large move takes a side from short of one of the
  face's two readings to holding both, checked against the surface along each edge's own pcurve and the edge's 3D curve
  (20,001 points each); where a side held the pcurve's image already, it is now looser by the gap, as decision 12505 says.*
- *Request 65 is answered: face 368's Max.Y holds the surface along its pcurve. That the whole solid's box held it, as
  the request said, was true of the AP203 file but not of the geometry-only one, whose whole box was 2.1e-3 short in z.*
- *Face boxes cost more (CTC-02's whole optimal box 12.5 to 31 ms for the AP203 file, 22 to 32 ms for the geometry-only
  one, whose 664 faces one at a time take 0.65 s where they took 0.55). Swarf's
  own steps on its samples (evaluating, Check, the print checks, Check fit; 82 graphs) are no slower within the runs'
  spread; Check fit of CTC-02 beside a box, which Kerf can't intersect, took about 5 s longer of 165 s, in two runs each.*

## Taking Kerf 0.10.0-offline.15

*2 December 2026, for the offline period only (C5): Kerf's `integration/offline` at 21f26b033, which adds to offline.14
boxes that hold a B-spline or Bézier curve or surface where a face's or edge's range runs past its knots, the
continuation bounded by its own poles (decisions 12501 to 12504), and outside STEP files (NIST, NASA CRM) run through
Kerf with their faults kept as Kerf's tests. No public API, diagnostic code or message changed. Swarf compiled
unchanged, with no warnings. What changed in Swarf:*

- *Nothing a test pins. Every Swarf suite gives what it gave on offline.14, with the thread sweep and the slow App suite,
  and so do the three opt-in tests that read NIST's CTC-02 (`OutsideStepFileTests`). The topology probe's models
  (lofts, sweeps along splines, revolved and shelled splines, fillets: 907 faces) give the same boxes, loose and optimal,
  whole and face by face, to the last bit; so do the whole boxes of NIST's CTC-02 (both files) and CTC-05, and every
  face of CTC-02's geometry-only file and of CTC-05. Only 14 faces of CTC-02's AP203 file move, and every side that
  moves grows: faces 368 and 369 (B-spline) by up to 2.2e-3 mm, where the surface along their own pcurves reached past
  offline.14's box by up to 1.6e-3 (so offline.15 is the more nearly right), faces 367 and 370 by 4.7e-5, five spheres'
  optimal boxes by 1.5e-9 and five B-splines' loose boxes by 1e-12 or less. Swarf reads single faces' boxes only of
  planar faces (the print checks' choice of a face to print on, Check fit's facing pairs), and no planar face's box
  moved.*
- *Request 65 is new: faces 368 and 369's optimal boxes are still short on one side each.*

## Taking Kerf 0.10.0-offline.14

*1 December 2026, for the offline period only (C5): Kerf's `integration/offline` at 2a7191d6e, which adds to offline.13 2D
fillet and chamfer failures in plain words with a bug in the port sorted from OCCT's own failure (K-39, decisions 12301 to
12304) and a proved-bounds core nothing calls yet (K-40b, PR 1). Swarf compiled unchanged. What changed in Swarf:*

- *A failure Kerf composes as the size asked's own, a notice (`fillet.interrupted`, `modeling.fillet-interrupted`) and
  the fault (`engine.fault`) keeps its own failure first, with the notice's and the fault's words after it in the detail,
  each once. A failure whose own entry met the fault, or a bare fault, is said in Swarf's words as a bug in Kerf, with no
  size advised; but Kerf.Modeling's own words for a 3D fillet or chamfer that met one still say "try a smaller radius",
  and are kept beneath, Swarf's message saying no size they suggest is known to help (request 63). Every search and
  judgement of Swarf's over Kerf's results (a chamfer of two figures, a taper, a pattern's step) stops at a fault and says
  it the same way (C10's *Changed* of 1 December, `kerf/offline-14`).*
- *Round corners changes results: a sketch with a circle or ellipse in it rounds its corners where it failed on its
  seam, and a radius too small for a corner names one that builds. Saved models with such a node change (C5, C10). The
  topology probe's models and Check fit's cases give the same to the last bit against offline.13; the probe had no curve
  rounded, which is how it missed this.*
- *No open request is closed. Requests 62 (a way for a layer over Kerf to make it fault) and 63 (K-39's sorting for the
  3D fillet and chamfer) are new.*

## Taking Kerf 0.10.0-offline.13

*30 November 2026, for the offline period only (C5): Kerf's `integration/offline` at 3893948b3, which adds to offline.12
an offset's size checked against a proved enclosure (K-34, decision 12101), loose boxes that hold what they bound across a
periodic surface's seam and on a part of a Bézier surface (K-40, decisions 12401 to 12406), a piece of a periodic curve
too short to resolve refused, never made whole (decision 12001, `construction.piece-too-short`), and a sweep's section
measure proved where it was sampled (decisions 12201 to 12203). Swarf compiled unchanged. What changed in Swarf:*

- *A solid turned from a spline shells, where Kerf refused it (`result.invalid`, "it reaches 34.02 past its input's box
  and more"): Kerf's bowls drawn in Swarf, shelled inside, open at the rim or at both ends, build within 1.6e-9 of
  Pappus and with walls the thickness to 1e-6, both worked apart from Kerf. Shelled outside they build, but quietly
  wrong at the rim and in the volume shown (request 60): the rim is now warned, and every volume Swarf shows of a solid
  with an offset face is measured to 1e-10. Walls too thick are refused by their own causes (C10's
  *Changed* of 30 November, `kerf/offline-13`).*
- *A piece of a closed curve too short for Kerf to resolve: a drawing's arc is read as its chord (offline.12 made it a
  whole circle, unsaid; offline.13 failed the drawing); a STEP file's edge is warned in Swarf's words; and the code has a
  row in `Explain`.*
- *Nothing else moves. Probed against offline.12, 99 models' faces, edges and vertices, volumes, areas, made-by,
  selections and both boxes are the same to the last bit; Check fit's 42 cases and the aligned proof's six bolts give
  the same words and figures to the last bit (C30's *Changed* of 30 November, `kerf/offline-13`).*
- *No open request is closed; requests 60 and 61 are new (the reviews of 512ea9f6 and 610b9b6d). The size check's refusal carries no value (its
  allowance is only in its words), which Swarf doesn't need: it says the refusal by its code, as before.*

## Taking Kerf 0.10.0-offline.12

*30 November 2026, for the offline period only (C5): Kerf's `integration/offline` at e188a8175, which adds to offline.11
allowances that take in the gaps a face's own boundary may leave where its edges are tolerant (K-31, decision 11601),
every copy answering "derived from" as what it copies placed again (derive-images, decision 32716: `PatternCopies`,
`CopySource` and a step's `Derivations` are gone), an exact `FullRound` that refuses where no circle touches (K-33,
decision 11701), multi-section sweeps that pass through each section, warning `construction.sweep-misses-section` where
one doesn't (K-35, decision 11801), and every distance search credited with the floor it proves (decisions 11901 to
11906). Swarf compiled unchanged: it never called the removed members, and asks nothing of "derived from" yet. What
changed in Swarf:*

- *Kerf's allowances, and one message. Probed against offline.11, 93 models' faces, edges and vertices (count, order,
  orientation, place), volumes, areas, made-by and selections are the same to the last bit, copies with work on them
  included; Check fit's 42 cases give the same kinds, codes, figures and unproved leasts to the last bit. A nut in its
  trap is now proved to 1.05e-7 where it was 1e-4; a cone beside a cube to 0.000199 where it was 0.0002, so its
  borderline message says "within 0.000199 mm … as little as 0.1998 mm"; threads in their holes widen from 2e-7 to as
  much as 7e-7 at M12, by the gaps Kerf proves on their Boolean's section edges (C30's *Changed* of 30 November).*
- *`construction.sweep-misses-section`, and Kerf.Modeling's `modeling.sweep-warning` carrying it, are said in Swarf's
  words (C10's *Changed* of 30 November). Kerf.Modeling gives every warning in a sweep under one code, so request 59 asks
  for the kernel's code beside it.*
- *No open request is closed. Request 27's Mirror recorded as a copy made is unchanged in what Swarf reads: a Mirror's
  and a pattern's `Select.Last`, trace and made-by come out as before. Search-credit doesn't reach a pair Kerf couldn't
  prove: an M5 bolt 5e-5 mm aside of its hole still proves only 0.0492, and M8 aside and M12 turned 0.0005° nought, so C30's
  note on the off-axis bolt stood, until Swarf proved it through the aligned pair (C30's *Changed* of 30 November).*

## Taking Kerf 0.10.0-offline.11

*29 November 2026, for the offline period only (C5): Kerf's `integration/offline` at 3151c8d4a, which adds to offline.10
sub-shapes listed once each by `IsSame` (K-32, decision 11501, request 58), a certified least between a thread's helical
faces (K-30: decisions 11403 and 11406; at most about 5e-12 of the coefficients' sum below the exact least, where it was
up to 2.6e-9), and parallel loops that let go of their caller's execution context, so an operation's inputs aren't kept
alive after it. `ShapeKinds.StdHash` is gone; Swarf never called it. Swarf compiled unchanged. What changed in Swarf:*

- *Nothing it shows. Probed against offline.10: 80 models' faces, edges and vertices (count, order, orientation, place),
  volumes, made-by and selections are the same, and Check fit's 42 cases (thread fits M3 to M12 in step, out of step and
  off the axis; plain fits; nut traps) give the same words and Kerf's figures to the last bit, since the change in K-30's
  proof is far inside the 2e-7 allowance the figures are proved to.*
- *Request 58 is answered: with two sub-shapes forced to one hash, Kerf lists every edge, face and vertex, and a fillet
  of all a box's edges rounds all twelve (`ListingTests`; on offline.10, 11 edges, 5 faces, 7 vertices and 23 faces
  after the fillet). The guard `fix/edge-count-varies` proposed (`Listings`, `swarf.kerf-listing-merged`) isn't taken.*
- *No open request is closed by K-30: what Swarf asked of a thread's distances was answered in offline.9.*

## Taking Kerf 0.10.0-offline.10

*28 November 2026, for the offline period only (C5): Kerf's `integration/offline` at f8b46d212, which adds to offline.9
what each new face, edge and vertex was derived from (K-26, decision 32716: `FacesDerivedFrom`, `EdgesDerivedFrom`,
`VerticesDerivedFrom`, `ParentsOf`, `DerivationKind`, and the failures `modeling.derivation-unrecorded` and
`modeling.derivation-ambiguous`), the owner's rule B for shells (decision 32715), a record of its own for `Loft` and a
lineage for `MakeFace` and `MakeRegions` (decision 32719). Swarf compiled unchanged: `Extrude`, `Revolve` and `Thicken`
now take an `IShape`, and `Loft` an `IEnumerable<IShape>`, which Swarf's calls and its exported code reach as before (a
list of kernel shapes goes to `Loft<T>`). Swarf asks nothing of the derivation links yet. What changed in Swarf:*

- *An outward Shell's rim round each opening is now the shell's (generated from the opening, where offline.9 had it
  modified from it), so `.MadeBy(@hollow)` of an outward shell's faces gives it too, one face more for each opening: 18 faces
  where offline.9 gave 17 on a plate shelled 2 mm out, its top open (`MadeByTests`). A file saved on offline.9 with such a selector warns
  `swarf.selection-changed` when opened, never quietly (C14). No kept file shells outwards.*
- *A Loft of sections with holes made all of itself, where offline.9 recorded it as made only of its bore (a 20 mm
  square less a Ø8 disc, lofted 10 mm: 1 face and 3 edges, quietly wrong, as the loft made a new solid of sketches). From
  offline.10 its record starts from nothing it had (decision 32719), and `.MadeBy(@tube)` gives all of it, 7 faces and 15
  edges (`MadeByTests`). A selector saved on offline.9 warns `swarf.selection-changed` (C14). Found by the review's
  probe, which this lane's had missed: it lofted only sections without holes.*
- *Nothing else Swarf reads of Kerf's record changed: made-by on an inward shell, a loft of sections without holes (new
  or joined), a revolve (part or whole turn), a sweep, a thickening, a straight or tapered extrusion (new, joined or cut)
  and a revolve cut gives the same faces and edges on offline.9 and offline.10 (probed), and every kept file gives its
  recorded results.*

## Taking Kerf 0.10.0-offline.9

*27 November 2026, for the offline period only (C5): Kerf's `integration/offline` at 43afe6d47, which adds to offline.8
exact shells of tapered extrusions and a check of every other shell (K3f, its decisions 3221 to 3225), rounded taper
corners (K-19, `TaperCorners.Rounded` and `Edge.Degenerate`, decision 3226) and proved distances between a thread's
helical faces (K-29, decisions 11401 to 11405). Swarf compiled unchanged: `Solid.ExtrudeTaper`'s two new optional
parameters break only callers compiled against the old signature, and Swarf asks no rounded corners (that is lane
S-19's). What changed in Swarf:*

- *What the review of `kerf/offline-7` and `kerf/offline-8` asked of Kerf's distances between threads (Check fit said "at
  most 0.0999 mm … by construction" at M3 to M6, and couldn't check M8 to M12 to the end, `swarf.fit-unproven`) is
  answered, released by Kerf 0.11.0: a bolt in step in its tapped hole is proved to 2e-7, about 5e-6 with a chamfered tip, and Check
  fit settles the fit by that proof (C10, C30). A pair Kerf only searches (axes or pitches a little apart) is said with
  that cause.*
- *A tapered Extrude shelled inwards is exact: Swarf's square and disc tapers of 5° and 10°, shelled 1 mm, hold their
  volumes in closed form within a part in a million (`ShellTests`), as they did on offline.8, with the same faces and
  edges. The taper of decision 3214 (a line meeting an arc at 1e-3 rad, 5° over 4, shelled 0.5 mm in), which Kerf's
  offset refused, now builds, 180.59661 mm³: a saved model with such a shell gives a solid where it gave an error. A
  taper's shell whose inside would cross itself is refused `modeling.taper-changes-shape` with its limit, said in Shell's
  words (C10). No kept file shells a taper, and every kept file gives its recorded results.*
- *Request 57 is not answered: `geometry.conversion-inexact` still carries no bound in the model's units, so a distance
  measured through such an approximation still proves nothing of its least.*

## Open

*Requests 70 to 82 were asked of Kerf 0.12.0 (owner, 15 December 2026), and Kerf 0.12.0 answers every one.*

*Requests 84 to 140 were found on Kerf 0.12.1 while the features of [the plan](kerf-features.md) were built, from 21 to
23 December 2026. The figures are the ones measured then; where one wasn't recorded, the request says so. **85 to 88,
102 to 105, 108 to 117, 119, 120, 131, 132, 134, 137, 139 and 140 matter most: each gives a wrong answer without saying so.** Where Swarf already works round
one, the request says how, so the way round can go when Kerf answers.*

*They are issues in Kerf's own repository since 22 December 2026, for Kerf 0.14.0, each example run on 0.12.1 first. One each:
request 85 is #103, 86 #109, 87 #105, 88 #110, 102 #104, 103 #106, 104 #108, 105 #107, 108 to 115 #111 to #118, 117 #119, 119
#120, 120 #121, 131 #129, 132 #130, 133 #131, 134 #132, 136 #134, 137 #135, 139 #137 and 140 #146. The rest are in checklists: lofts #122 (99, 106, 116, 126 to 128), sweeps #123 (122, 129, 130), sketches and
curves #124 (89, 91 to 94, 101, 123, 125), surfaces and thickening #125 (83, 90, 121), STEP and glTF #126 (95, 96), tapers #127
(124) and solids #128 (84, 97, 98, 100, 107), assemblies #133 (135) and patches #136 (138).*

*Features asked for on 23 December 2026, at the owner's word, each written up in full in Kerf's own repository: names that survive operations #138 (84 in full), a joint
solver #139 (13), removing, moving and offsetting faces #140, wall thickness and slopes #141 (46), fillets of varying radius and shells of several thicknesses #142, sheet metal
#143 (after 1.0), text and sketches wrapped onto curved faces #144, and the space a moving solid sweeps through #145.*

*Found by designing models with Kerf 0.13.0 (24 December 2026), and put straight on Kerf's GitHub, where each has its example:* STEP out and back losing a dome revolved to the axis
#148, the mesh of a hollowed loft 0.07 mm off at any deflection #149 (the overlap check has to allow for it), a face left with an open wire where a block is flush with a round boss
#150, `Thicken` refusing exact network surfaces #151, their fillets' limit given too low #152, `DistanceTo` slow beside a spoked wheel #153, the guide's `SurfaceLoft` example #154, a solid mirrored twice
read back from BREP with a negative volume #155 (Swarf turns it round as it reads it), a bowl shelled outside closed by a tolerance of 18.8 mm and called valid #156, and the one corner
of a single closed curve, which can't be rounded #157.

*From the second batch of designs (24 December 2026), none of them wrong and silent.* Refused though it can be built: a thread's ridge with level sides, which 0.12.1 built #158 (and square springs that face their axis, added there on 25 December: Swarf goes round it in `NearSweep`, for as long as it lasts), a grooved rod turned
down, depending on its height #160, `OffsetFaces` on a bore in a block with twisted sides #161, a body under a freeform skin hollowed with its underside open #163, a patch tangent along part of a
face's edge #164, a patch of matched curvature at the defaults #165, a patch on the end of an exact network #166, and a rolling-ball chamfer of a chain with a spline #167. Thrown: the assembly's clash
test on a warning #159, and `DistanceTo` where the kernel gives the figure #172. A hollowed loft's tolerance of 0.04 to 0.09 #162. Slow: `SectionCurve` on a patch #168, `ProjectedCurve` #169 and
`Enclose` #170. A fitted network with 20 times the poles of the exact one #171. Asked for: a loft smooth with a level face at each end #173, threads #174, a list of every clash #175 and
reading 3MF #176. The guide: `Wire.FromEdges` #177. Found by a review of the overlap check: a turned spline with an inflection meshed up to 0.4 mm off at 0.01, and warned of, #178.

*From the third batch, and from building Move faces (24 December 2026).* **Wrong and silent:** a shell opened through a face whose edges were rounded first is left closed, with a lid in its mesh #179 (Swarf
refuses it), and `Hollow` with sharp joins can leave a wall far too thin #180. Worse than in 0.12.1, and warned of: a sweep along a many-point spline at the new default tolerance #181, and so
Booleans with it #189 and its mesh #191. Refused: the end of a D-shaped bar moved #182, `OffsetFaces`' own volume check on faces that lean both ways #183, and two faces open with the
default join #184. Slow: `FillOutline` on many splines #185, and ties joined to a swept rail #190. Asked for: a sweep level across and square to its path #186, and several
thicknesses in one hollow #187. Easily misread: a vertex's `Position` #188.

Found while building Move faces, on 0.13.0: `OffsetFaces` moves a face through another face or body and calls the result valid #192 (silent wrong: Swarf looks for crossings itself), refuses a
block with a thread in its bore after 16 to 25 s #193, and refuses some free-form sides and solids with a cavity #194.
Found by the assurance and surface work: `FindRegions` gives no assurance, so everything drawn is unverified even once proved #195, `Enclose` of a patch at the default tolerance takes over two
minutes #196, and a sweep can't round a corner between two arcs #197.

From the fourth batch of designs (a teapot, a house, a bicycle), all refusals: `OffsetFaces` on any face of a block with a boss over an edge, or a roof with a valley #198, and on a splined prism's end,
by a wrong measure of its area #199; the same mitred sweep made in one place and refused in another #200; `Hollow` open at a step #201, and outwards round an inward corner #202; a frame swept from half way
along a side #203; a gutter turned one way round a corner #204; `Thicken` over a valley #205. Asked for: dimensions and hatching on drawings #206.

From the fifth (a desk fan, a bottle and its mould, a sheet-metal lantern). Silent: a curved wire sunk into a ring isn't joined to it #207 (Swarf warns where a Join leaves separate pieces, but not where
other parts hold them together), and a mirrored sketch's `Center()` is the origin #208 (Swarf asks for none). A closed spline bends unevenly by where it begins #209; a fillet refused "on 0 of 1 edges" #210;
the foot of a square boss can't be rounded #211; `BendPosition` is public and unused #212. Asked for: reading DXF #213.

Found while mending Shell: a cylinder cut by four slanted planes, shelled with sharp corners and one face open, holds up to twice what it should, valid and with nothing said #215 (Swarf refuses one
that holds more than its walls could, `Shells.Overfull`).

Found while mending curves on faces (25 December 2026): a smooth closed curve laid on faces, or made from two views, closes with a turn of 0.04 to 0.22 degrees, so a sweep refuses it #216 (`FaceCurves.Smooth` mends the turn, for as long as it lasts); and a line whose middle falls on an edge of a face is refused as inexact #217 (Swarf's message says how to go round it).

Found while sorting Swarf's checks (25 December 2026): a fillet or a chamfer takes a pin beside it away and says nothing #219; a sweep through sections along a trimmed line begins where the whole line did, and fails #220;
`ProjectLines` of faces one by one fails where their lines lie on each other #221; `Offset` inside a ball cut by planes, with its default round corners, leaves walls far too thin and says nothing #218 (Swarf doesn't see it); and `Offset`
of some solids cut by many planes throws where it should refuse #222.

From the sixth (a wire basket, a chain and padlock, a tap; 25 December 2026). Wrong and called valid: a straight wire through a ring where the ring's seam is can be left out of a join or a cut #224 (Swarf
doesn't see it), and the mesh of a solid with a very narrow step is left open and written to STL #225. `FindMaximumFilletRadius` gives a limit under which many radii fail #227. Refused: hollowing a
post lofted from two circles once a branch or a bore meets it, which 0.12.1 did #226; joining two round bars sunk a little into each other #228; blends that run into each other #230. Slow: the
gap between a pin and a bore that a small hole crosses #229.

**Mended in Kerf 0.13.1** (25 December 2026), and seen to be before what Swarf did about each went: #148, #150, #155, #158, #181, #183, #189, #191, #192, #199, #208, #215, #218 and #222. Of #179, the inside
walls: Kerf refuses such a shell now. **Left of it, wrong and silent:** an outside wall with rounded corners, thin beside the one rounded edge of its opening, runs on over the opening #232 (`Shells.Covered` refuses it).
#156 is mended for an opening that is flat, and stands for a dished one (`Shells.Amiss`).

Found while taking 0.13.1, wrong and silent, #231: `OffsetFaces` of any face of a solid in which two bores cut partly across each other loses the edge where they meet, and counts the room they share twice
(Swarf refuses it, `FaceMoves.Judged`). Where the bores are nearer each other, no face of the plate can be moved, and Kerf ends in `engine.no-such-object`.

From the seventh, scans of one operation at a time on 0.13.1 (25 December 2026). Wrong and called valid: a hole whose surface passes through a cone's point isn't drilled #233 (Swarf warns that nothing was cut); one tool
lost at a seam, two commons of negative volume among them #234; a ring cut from a larger ring at no special place, 7.13 mm³ out #235; a second tool that hides a lost crossing #236 (Swarf gives Kerf one tool
at a time, though a tool may be several solids); the mesh of lofted ovals with a cap a hair smaller, open and up to 24% too full #237; `Hollow` outwards by twice the round at a boss's foot, with sharp joins #238. Refused: a wall as thick
as a round #239, and the underside of a box with a rounded top moved #240. Slow: a small ball at an oval bar's seam #241.

From the eighth, the same tool turned on its own axis, and everyday shapes at round numbers, on 0.13.1 (26 December 2026). Wrong and called valid: a ball sunk about half way into a round bar is taken whole, the part outside the bar
too #242; a ring round an oval bar is joined or cut at one end only #243; one of four ball feet given together isn't joined #244 (one at a time, as Swarf gives them, they are right); the mesh of an oval post on a round
foot of the same width is open #245; the mesh of a hollowed pot of two cones holds up to 3.8% too much #246. Wrong with warnings: an eye bolt whose shank is as thick as its ring #248. Never ends, and can't be cancelled: a ball cut
from a round bar #247. Of 6300 everyday joins and cuts, one tool at a time, 4 came out wrong and 28 were refused.

From the ninth, 10,065 meshes of 671 everyday solids, on 0.13.1 (26 December 2026). Wrong with nothing said: a face with one loose edge is meshed only as finely as that edge is loose, whatever is asked #250, the cause
of #246; a post touching the rim of its round foot is written to STL open #251 (Swarf warns, `swarf.mesh-open`); `FilletPolyline` doubles back where its rounds overlap #252. Wrong with a warning: `Hollow` puts the inner edge in the
wrong place where two walls meet at less than 0.1 radians, or refuses #249; a cone with a hole or a handle in its side is meshed up to 8 times further off than asked #253.

From the tenth, what loose edges spoil and helpers at their exact limits, on 0.13.1 (26 December 2026). On a pot `Hollow` leaves with a loose edge (#249), near that edge: 1001 of 5460 cuts and joins came out wrong and 1655 were refused, always
with `boolean.loose-input` #255; grown by about half its wall, up to 0.4% short with nothing said #256. Wrong with nothing said, none of them met by Swarf's own nodes as far as its code shows: `Extrude` until a face, past the target's side #254;
`SlotCurve` round a closed curve #257; angles just over a full turn #258; a superellipse of a high order #259 (Swarf says how far one strays); `CounterBoreHole` and `CounterSinkHole` that can't be #260; the pitch of a tapered helix #261;
`PolarLine` at a right angle #262; a helix past its tip #263; the tangent where two circles touch #264. Words of refusals at limits #265.

From the eleventh, targets that only partly fit, drawings and files (26 December 2026): `Draft` throws where a round, a hole or an edge is in the way #267 (Swarf refuses it, `swarf.draft-blocked`); a round bar's side projected onto a
plane #266; half circles in an SVG stray #268; a face projected past an edge brings the walls and the underside #269; small things #270. Clean: `Split`, `Thicken`, uneven `Scale`, `Mirror`, patterns, DXF, 3MF and glTF, and four whole designs.

Asked for on 27 December 2026, from going through what Swarf works out that Kerf might: a sketch solved step by step as its reference geometry moves, so it keeps to the answer it was drawn at #271 (26; solved once, a hole held inside
a plate's edge ends up outside it, with nothing said, where Swarf's `SketchFollow` keeps it in); where a sketch's curves cross away from their ends #272 (29); and reading SVG #273 (37, with #213 for DXF and #176 for 3MF).

From running all of these again on Kerf 0.14.0-preview.1 (29 December 2026): three ball feet that pass through one point under a post, joined in one call, 13.47 too much with nothing said #274; the root of a twisted blade
on a drum, which 0.13.1 rounds and the preview refuses at every radius #275. What else the preview mends is in `docs/kerf-0.14.md`.

**The general request, #214** (owner, 24 December 2026): each operation checks its own result against the tolerance it was given, so nothing wrong comes back as valid. Swarf's own checks for Kerf's
faults are temporary until then (C37).

### 140. Distance misses that a shape is inside a compound

**What:** `Shape.Distance` to an outer compound, which is what a `Part`'s `Shape` is, gives the distance to its surface with `IsInside` false and no diagnostics when the first shape is
wholly inside it. Given the outer shape's solid, it is right: 0, and `IsInside` true. A 5 mm cube in the middle of a 20 mm one is given as 7.5 mm away.
**Why:** a part buried in another reads as clear of it. Swarf passes the solids themselves, so its overlap check is not affected.
**Example:** in Kerf's #146.

### 139. Patch's surface jumps under a tiny change of its loop

- **What:** a patch that changes smoothly as its loop does, or a warning where it bulges far past its boundary.
- **Why:** it is silent, and the way the patch faces can change with it, which decides the side Thicken builds on. Swarf has no true sign of it, so it
  says nothing either.
- **Example:** a slit squashed bowl, its upper arc 80° from the bottom and its lower one 60°: 296 mm² with a slit of 210°, 524 mm² with one of 210.001°. The whole
  program is in the issue, #137.

### 138. Patch and Enclose: sharp corners, what a refusal says, and speed

- **What:** a point inside a loop with sharp corners taken, or a tolerance that allows for them; the place and width of each opening
  in `modeling.enclose-open`; the counts in `modeling.enclose-invalid` as values; and quicker enclosing of a high-degree patch.
- **Why:** none is silent. Swarf tries finer settings, and works out for itself where a gap is and how wide; that can go when Kerf answers.
- **Example:** the middle of a 20 mm square raised 10 mm is refused, 0.00104 mm off against 0.000283. The whole program is in the issue,
  #136.

### 137. Patch accepts a surface that folds or passes through itself, and calls it valid

- **What:** a refusal, or a warning, as Kerf's other constructions give (`modeling.patch-folds`).
- **Why:** it is silent: valid, exact and with no diagnostics. Swarf looks for both itself, on a grid of the patch, and can miss one narrower
  than a cell.
- **Example:** four lines through (0, 0, 0), (20, 0, 0), (5, 5, 1) and (0, 20, 0): 132.36 mm², where the flat outline is 100. The whole
  program, with a ribbon wound through itself, is in the issue, #135.

### 136. A multisection sweep judges every bend by its largest section

- **What:** `SweepReport`'s tightest bend, and `modeling.sweep-too-tight`, judged by the section as it is at each bend.
- **Why:** the reach reported is one the solid doesn't have, and sweeps that wouldn't fold are refused. Swarf says that the figure is the
  largest section's; that can go when Kerf answers.
- **Example:** a 4 mm square growing to 36 mm along bends of 20 mm and then 60 mm: reach 18 at the first, where the solid reaches 3.8 to
  6.3 mm. Growing to 60 mm, it is refused for that bend. The whole program is in the issue, #134.

### 135. Assemblies of one shape used many times

- **What:** a name for each placing in a STEP, apart from the shape's; and one mesh for children alike in a glTF.
- **Why:** a STEP can hold ten names as ten shapes, or one shared shape without the names. A glTF holds the mesh again for each child.
- **Example:** ten bolts of one name are 1 solid and 12,530 bytes; of ten names, 10 solids and 62,851 bytes. A hundred alike make a glTF of
  2.2 MB, where one is 22 kB. The whole program is in the issue, #133.

### 134. ImportStep loses the colour of a part made of several solids

- **What:** the part given the colour where all its solids have it; where they differ, each keeps its own, or a diagnostic says so.
- **Why:** it is silent, and the file is right: each solid has the colour.
- **Example:** a red part of two boxes is read back with no colour and no diagnostics; of one box, red. The whole program is in the
  issue, #132.

### 133. Part of a cone is meshed with triangles of no width at its tip

- **What:** no triangle with its three corners in a line.
- **Why:** each straight edge that ends at the tip is given points along it, and the side joins them to the tip, on the same
  line. The mesh is closed and its volume right, so nothing is wrong to print; but read back from a 3MF, Swarf takes those
  triangles for crossing their neighbours and gives no volume, a false alarm.
- **Example:** `new Cone(10, 0, 20, Angle.FromDegrees(90))` meshed at 0.01 mm: 358 triangles, 8 of them less than 0.000001 mm
  across. A whole cone has none. A taper with rounded corners has them too. The whole program is in the issue, #131.

### 132. Thicken can return a solid that passes through itself, and call it valid

- **What:** a failure, as `Operations.Thicken` gives for other walls like this one ("Unorientable shape"), or the solid
  with the overlap joined.
- **Why:** it is silent: the solid is called valid, with no diagnostics. Swarf asks the solid's triangles whether they cross,
  and warns (`swarf.thicken-walls-meet`); that check can go when Kerf answers.
- **Example:** a curved wall, lofted 20 mm up from a spline through (0, 0), (30, 0), (42, 8), (40, 25), (25, 28), (18, 15)
  and (16, 1), thickened by -3 mm: 6084.6 mm³, valid, and 17 edges of its mesh go through a triangle of it. By 2, 3 and
  -2 mm none do. The whole program is in the issue, #130.

### 131. STEP loses a point nested with a face or a curve

- **What:** the point kept, as it is when it isn't nested; or a warning that it was left out.
- **Why:** it is silent, and a sketch with a face and hole centres, one of a list, is ordinary. Swarf lays such a list's shapes
  out side by side for a STEP (`ShapeExport.PointsLaidOut`), which keeps them; that can go when Kerf answers.
- **Example:** a compound of a disc and a point, within another: 2 vertices, and 1 in the file. The same with a line for the
  disc. Side by side, or with points alone in the inner compound, all are kept, as they are in a BREP. The whole program is
  in the issue, #129.

### 130. A disc swept round a tilted loop fails, by where it starts

- **What:** the sweep, whichever point of the loop it starts from and whichever way it runs.
- **Why:** the same loop and disc build from most starts, all at the same volume. It fails with `kerf.invalid-result`,
  so it isn't silent, but the words say the section may cross itself, and there is nothing a maker can change but the
  start. Swarf passes the failure on.
- **Example:** the rectangle (-13.8294, -13.3462, 12.4751), (-15.0222, 6.2826, 16.1202), (-20.2314, 7.5341, 7.6764),
  (-19.0386, -12.0947, 4.0312), which is a 20 × 10 face of a 40 × 20 × 10 box turned 33° about (0.3, 1, 0.2). A disc of
  radius 1 is swept round it, corners round, from a point some way along from the first corner:
  - Run in that order: 187.351016 mm³ from each of 14 starts.
  - Run the other way: the same from most starts, but it fails from 0 ("Not closed"), and from 25, 53, 57 and 57.036 mm.
    Some of those say "Invalid multi connexity".
  - A 1.5 mm square profile builds from all of them, both ways.

### 129. A sweep through several sections at a sharp corner, and small sweeps along a rail

- **What:** a path with a sharp corner taken by a sweep whose section changes size, as one of a single section is; and a
  rail that works at any size.
- **Why:** a duct that tapers round a square bend is ordinary. Swarf refuses a cornered path with several sections
  itself, and says to round the corner. The small case reaches a maker as a sweep that couldn't be built.
- **Examples:**
  - A size change across a sharp corner failed every time it was tried. *No figures were recorded.*
  - Several sections with a rail 0.2 mm from a path 0.6 mm long give `engine.construction-error`. The same at 0.9 mm
    works, and one section alone works at 0.3 mm.

### 128. Rails and a centreline on a ring, along a hole, and with a tapered end

- **What:**
  1. `Rails` and `Centerline` with `Closed = true`. They are refused as `modeling.loft-options-conflict`. A handle that
     is a ring needs them.
  2. A rail along a hole's loop, not only the outer one.
  3. A tapered end on a centreline that bends. It is refused as inexact.
  4. A cause in the failure when a ring's first section is given again as its last: it says `modeling.loft-failed`,
     "singular".
- **Why:** each is refused, so nothing is silent. Swarf passes the refusals on in its own words. *No figures were
  recorded.*

### 127. A rail a rounding away from its section

- **What:** a rail accepted when it crosses a section within a small tolerance, about 1e-5 mm, with the distance
  reported; or moved on to the section, and that reported.
- **Why:** a rail 1e-7 mm off a section is refused, so one typed with rounded figures fails. The owner prefers refusing
  with a little slack, set by whatever Kerf 0.13.0 settles about tolerances and accuracy (22 December 2026). Swarf never
  moves the rail; it refuses, giving the distance.
- **Example:** a rail typed at 7.0711 for 7.0710678…, which is 0.0000455 mm off, is refused, and seven decimals pass.
  (The slack asked for wouldn't take that one, and needn't.)

### 126. Rails that meet at a point

- **What:** a loft from sections to a point that isn't over their centre, along rails; and rails that meet at the point
  not taken for rails that cross.
- **Why:** a boat's bow, a beak and a leaning spire are all this shape. Both are refused, so neither is silent. The same
  hull builds without rails, and with rails but no bow point. Swarf tells the maker to end on a small section instead.
- **Examples:**
  - Squares or discs, 2 to 4 sections, with 1, 2 or 4 rails to a point 3 mm to one side of their centre: 18 of 18
    refused with `modeling.loft-inexact`, "no B-spline of moderate degree holds it". With the point over the centre they
    build.
  - Four hull sections on YZ, half-breadths 30, 38, 32 and 14, with a bow point at x = 200 and one or two rails along
    the gunwales to it: refused every time, for three shapes of section.
  - A point and three discs, `Smooth`, with four rails: `modeling.loft-rails-cross`, rails 1 and 2 "near (0.11, -0.41,
    0.22)", just above the point where all four must meet. Sampled at nine places each, the two stay about 90° apart
    round the loft. *It came from a random run, and the sizes and rails weren't recorded.*

### 125. `FromWires`: a hole that touches the outline, and many holes

- **What:** `ShapeFactory.FromWires` making the face where a hole touches the outline at a point, as `Subtract` does;
  and time in proportion to the holes.
- **Why:** the two ways of asking for one face disagree. It refuses, so it isn't silent. Swarf works round the first,
  and refuses a band with more than 2,000 holes.
- **Examples:**
  - A 20 × 20 box with a hole of radius 3 whose centre is 3 from a side: refused, though `Subtract` makes the same face,
    valid.
  - 3,215 holes take about 10 s, and 13,745 take 143 s.

### 124. Tapers of ordinary outlines that fail

- **What:** the solid, for each of these. All of them fail with an error.
- **Why:** a near-tangent fillet is what a sketch typed to four decimals gives, and a hole's corner on an edge is a
  common way to draw a notch. Where a rounded taper fails, Swarf offers sharp corners if those build.
- **Examples:**
  - *A fillet not quite tangent:* with a fillet about 1e-5 radians off tangent, rounded corners at -30° fail from 0.9 of
    the limit. With an exact fillet they build to 0.999 of it.
  - *A hole whose corner touches an edge:* a 20 mm square with a square hole turned 45°, its corner on the edge, at -5°
    with the hole leaning away. *The hole's size wasn't recorded.*
  - *Two edges and one corner:* a tapered `Extrude` of an outline of two edges with one corner between them fails, and
    the same curve in three edges works. *No figures were recorded.*
  - *A shell of one:* a 20 mm square, 10 mm high, tapered -10° with rounded corners, then shelled 1 mm outside with
    rounded joins, fails with `modeling.offset-failed`. With sharp joins it builds.

### 123. `Offset` of a sketch fails at some distances, and works further on

- **What:** an offset that works at every distance up to where the outline changes shape.
- **Why:** Swarf offsets an outline to find how far a taper can go, and read these failures as the outline closing up,
  so it refused good extrusions. It now counts them as unknown and lets Kerf's own taper decide. A maker's plain Offset
  still fails.
- **Examples:**
  - Liberation Sans, 10 mm high, "8": fails between about 0.0005 and 0.0175, and works beyond.
  - The hole of its "A", `JoinKind.Arc`: 0.37 and 0.45 work, 0.39 and 0.57735 don't. The outline hasn't changed shape
    between them.
  - A spline whose knots don't fall on exact halves: `geometry.conversion-inexact`. Knots 0, 1, 2, 3, 4 work; the same
    cubic with knots 0, 0.048, 0.096… doesn't.
  - A joint kinked by 1e-11 is refused, where 1e-13 passes.
  - An end that meets the side tangentially, even only to 1e-6, going inwards: `offset.not-planar`. For example a band 2
    wide with round ends along an ellipse 10 × 6 from 20° to 200°.

### 122. A sweep whose section starts tilted to its path

- **What:** a warning with the angle when the section isn't square to the path where it starts, as
  `modeling.sweep-tilted` gives under `Up`.
- **Why:** the solid holds less than the section's area times the path's length, by the cosine of the tilt. That is
  right for a leaning section, but it is seldom what was meant, and nothing says so.
- **Example:** a section tilted 60° to a straight path gives half the volume, with no diagnostic.

### 121. `SurfaceLoft`: sketches, tags, and a result that closed

- **What:**
  1. `SurfaceLoft` taking a `Sketch`, as `Loft` does, so that `Tags` can be used. It takes only wires and vertices, and
     a sketch throws `LayerArgumentException`.
  2. A note when the surface has closed on itself. A point, a circle and a point give a closed shell called valid, with
     a volume (9187 mm³ in the case tried), where a sheet was asked for.
  3. `CornerPairing.DrawingOrder` settling which way open curves run. On its own it still gives
     `modeling.loft-direction-ambiguous`, and `Seams` are needed too. (*Possibly meant; please confirm.*)
- **Why:** Swarf gives named points as `Connectors`, each start as a seam, and refuses a closed result, pointing to
  `Loft`.

### 120. A closed sweep through several sections isn't smooth where it starts (a bug)

- **What:** the same ring wherever its path starts, smooth all round; or a warning that it creases.
- **Why:** a ring has no start, but the solid has a crease at the path's, and its volume depends on where that is.
  Nothing says so. Swarf measures the crease on the solid and warns.
- **Examples:** two sections on one ring:
  - at 0 and 0.5 of the way round, 4526.86 mm³; at 0.1 and 0.6, 4169.66;
  - at 0, 0.5 and 1, `construction.pipe-not-done`.
  - *The ring's radius and the sections' sizes weren't recorded in the report.*
- **Beside it:** on a closed path, a first section about 1e-14 mm before the start gives `engine.out-of-range`, for 3 of
  150 random starts. Swarf moves that section 1e-9 mm forward.

### 119. A surface written to a file for printing or viewing (a bug)

- **What:** a warning from the STL writer when a shape holds faces that enclose nothing; and `doubleSided` true in glTF
  for such faces.
- **Why:** an STL of an open sheet can't be printed, and nothing says so. A sheet in glTF is written one-sided, so from
  behind it isn't there. Swarf refuses to write a surface to either.
- **Example:** any `SurfaceLoft` between two open curves, written to each.

### 118. `Intersect` by a surface (withdrawn)

*Withdrawn, 22 December 2026: the result isn't empty. It is the piece of the surface inside the solid, with the right area
(400 mm² for a flat one), and a volume of 0 is right for a surface.*

### 117. `Offset` gives a wrong outline, quietly (a bug)

- **What:** the true outline, or a failure.
- **Why:** the area is wrong and nothing says so. These were found by comparing areas and outlines in reviews; a maker
  would have no sign of them.
- **Examples:**
  - *A gap:* a band 2 wide along the spline (0, 0), (10, 2), (20, 1), (30, 0), its sides drawn as degree-9 splines,
    offset by -0.2: 47.56119 mm² for 47.55119, and the wire has a gap in it.
  - *A side lost:* a hole with a Bézier side, moved in 0.15 with sharp joins, loses its line 0.5463 long. *It came from
    a random run, and the outline's coordinates weren't recorded.*
  - *A spur:* with rounded joins, beyond 0.095, one is left beside a slight corner. *The outline is missing here too.*

### 116. `LargestTilt` is 0 for a section that tilts (a bug)

- **What:** `LoftReport.Centerline.LargestTilt` giving the largest of `Tilts`, the end sections' included, and a warning
  past a degree or so.
- **Why:** a section tilted to the centreline builds with no warning, and the one figure meant to say so reads 0. Swarf
  reads `Tilts` and warns.
- **Example:** two 20 mm squares 30 mm apart, with a straight centreline leaning 18.4° from square to them.

### 115. Circles drawn in between sections when a rail turns the sweep (a bug)

- **What:** round sections joined without twisting between their seams, whatever the rail turns.
- **Why:** each circle is joined to the next by where its seam was drawn. When the rail turns the frame and the circle's
  seam hasn't turned with it, the round is drawn in half-way between them, with nothing said. Nobody can see a circle's
  seam. Swarf turns a circle's start itself where it can.
- **Examples**, each through two sections on a path where a rail turns the frame by the angle given:
  - Two discs centred on the path, 30°: 2251 mm³ for 2356.
  - A 20 × 20 bar with a 10 mm bore about the path, the second section turned with the rail, 30°: the bore loses 4.5% of
    its volume, and is about 9.66 mm across half-way. At 35°, 6.0%.
  - It is right at 40°, 44°, 45°, 60°, 90° and 170°, where Kerf joins the circles another way.

### 114. A sweep turned to a rail: tilt and flips it doesn't mention (a bug)

- **What:**
  1. The rail's point taken in the plane square to the path, not at the same fraction of its length.
  2. A warning with the angle when the section tilts, as `modeling.sweep-tilted` gives under `Up`.
  3. A refusal, or a warning, when the rail passes so near the path that the section flips.
  4. A refusal for a rail that crosses the path, which now gives `kerf.engine-fault`.
- **Why:** the first three give a solid that is short of material or twisted over, with nothing said. Swarf makes a rail
  of its own, paired square to the path, and measures the tilt and the turn.
- **Examples**, `ModelSweepFrame.Rail`:
  - A rail half as long as its path tilts the section 68.2°: 1186 mm³ for 1800.
  - A rail beside a corner in the path tilts it 45°: 1586 for 1800.
  - A rail that passes 0.005 mm from the path turns the section over, 180°.

### 113. A sweep through several sections runs on past them, and sorts them (a bug)

- **What:** a solid that ends at its first and last sections, or a report that it runs on; and a refusal, or a report,
  when the sections are out of order along the path.
- **Why:** an end comes out a size nobody drew, with nothing said, and a list in the wrong order gives a solid that
  looks intended. Swarf checks the places and the order itself.
- **Example:** a cone's two sections at 0.2 and 0.8 of the path: the solid runs the path's whole length, and its end has
  a radius of 4.667. *The two radii weren't recorded.*

### 112. A sweep through several sections swells and pinches between them (a bug)

- **What:** a way to sweep without overshoot, like the loft's `NoOvershoot`; and a warning where it does, like
  `modeling.loft-overshoot`.
- **Why:** the solid passes through every section, but between them it can be far bigger or thinner than either
  neighbour, down to almost nothing, and nothing says so. **It matters most for thin walls.** Swarf measures slices of
  each solid, and three reviews in turn found shapes its check missed.
- **Examples**, sections evenly spaced along a straight path, 30 mm long except for the discs, whose path wasn't
  recorded:

  | Sections | Made between them |
  |---|---|
  | discs of radius 5, 5, 5, 1, 5, 5 | radius 8.44 |
  | discs of radius 2, 4, 4 | radius 4.25 |
  | a strip 40 wide, 6, 6, 1, 1, 6 thick | 0.14 thick between the two of 1 |
  | an I-beam 40 × 40 with 4 mm flanges, its web 3, 3, 0.5, 0.5, 3 | web 0.072 |
  | a 40 × 40 bar with a 30 × 30 hole, off centre by 4, 4, 2.5, 4, 4, so a wall of 1 or more | wall 0.158 |
  | a 200 × 10 plate with a round-bottomed slot 2 wide, leaving 3, 3, 0.5, 0.5, 3 | 0.070 |

### 111. A sweep through several sections fills their holes (a bug)

- **What:** the holes swept too, or a refusal.
- **Why:** a tube comes out solid with nothing said. `ModelSweepOptions.Multisection` is documented as using the outer
  wires, so it is as written, but a section given with a hole shouldn't lose it in silence. Swarf sweeps each hole by
  itself and cuts it out, which is slow along a helix (100).
- **Example:** two sections, each a ring of outer radius 4 and inner radius 2, on a straight path 30 long: 1507.96 mm³
  for 1130.97.

### 110. `Thicken` at a corner (a bug)

- **What:** faces that meet at a corner thickened together: the join mitred or rounded on the outside, and trimmed on
  the inside. Until then, a warning that says the corner was left open.
- **Why:** each face is thickened as a slab of its own. Outside a corner that leaves a gap, and the "solid" is two
  solids touching along a line, called valid. Inside a corner sharper than 90°, the slabs' ends stick out through the
  other face. Nothing says so. Swarf is adding a warning of its own.
- **Examples**, 2 mm thick, 20 mm sides:
  - *Outside:* a box's top and one side, outwards: 1600 mm³ in two solids, where the corner filled is 1680. Joined to
    the box, a 2 × 2 groove is left along the edge. Three faces at a vertex give three solids, 2400 for 2648.
  - *Barely a corner:* two faces that turn by 0.003° still give two solids.
  - *Inside:* two sides of a triangular prism, 20 a side and 20 tall, inwards: joined to the prism it should add
    nothing, and the prism goes from 3464.10 mm³ to 3556.48.
  - *Walls that merge:* a U 3 mm wide, thickened 2 mm inwards, joins its two walls together without a word.
  - *Right already:* tangent faces, and the inside of a corner of 90° or more.

### 109. A ring of sections joined by shape twists back in its last gap (a bug)

- **What:** the ring built without the twist; or a refusal, as named points get (`modeling.loft-ring-twisted`). `Twists`
  reported for holes as well.
- **Why:** when the corners come back round one on, the last pair is joined another way from the rest, so the ring
  wrings back on itself between the last section and the first. Nothing says so. Swarf compares each pair with an open
  loft of those two sections, and refuses.
- **Example:** four 8 mm squares stood round Z at 40 mm, turning on evenly by 90° in all, `Closed`, `Straight`,
  `Matched`: every pair twists 22.5°, except the last, which twists 67.5°. The same two sections lofted alone twist
  22.5°. With 8 and 12 sections the last pair twists 78.75° and 82.5°.

### 108. A loft leaves out a rail and reports that it followed it (a bug)

- **What:** the rail followed; or a failure, or its true `Deviation`.
- **Why:** the solid is wrong and the report says it is right: `Deviation` is 0 and there is no diagnostic. It happens
  when only one section isn't a point, and the rail doesn't start at a corner, or at a circle's seam. Swarf can't trust
  the report, so it looks for each rail along the solid's own edges and refuses if one isn't there.
- **Examples:**
  - A 20 mm square at z = 0, the vertex (0, 0, 30), and a rail `Spline((10, 0, 0), (8, 0, 15), (0, 0, 30))`: the plain
    pyramid, 4000 mm³, up to 2.86 mm off the rail. A rail from a corner works, and so does one with a section in
    between.
  - A point, a rectangle or disc, and a point, with a rail that crosses the shape off its corners.

### 107. Fuses and cuts of everyday shapes that fail

- **What:** the solid, where it can be had. All of these fail with an error, so none is silent.
- **Examples:** a pad joined to a lid with raised letters (82 faces) won't fuse; a 90° pipe bend, `Torus(30, 6)` meeting
  `Cylinder(6, 40)`, cut from a cylinder of radius 4 along X, gives `boolean.builder-failed`, as does extruding up to the
  last face of NIST's ctc_04; a large profile extruded to NIST's ctc_05 gives `boolean.section-edge-lost`.

### 106. Loft tags: two on one corner, and what one tag leaves unsaid

- **What:** two tags on one vertex giving the same loft in whatever order they are listed; and, where a loft has a tag,
  the corners with none joined in order or said to be joined by distance.
- **Why:** Swarf's lofts join at named points by these tags. It orders the tags and joins the corners between them itself.
- **Examples:**
  - Points a and b both at (0, 0, 0) on the lower section, a at its own corner and b at (30, 0, 20) on the upper, and c from
    (20, 10, 0) to (30, 10, 20): `["a", "b", "c"]` fails with NaN, and `["c", "a", "b"]` builds.
  - 20 × 10 to 30 × 10 at z 20, with one tag at (0, 0): 4972.22 mm³ and 8 faces, where the corners in order give 5000 and 6.

### 105. `OffsetSurface.Derivative` gives the base surface's derivative (a bug)

- **What:** the offset surface's own derivative.
- **Why:** areas, normals and curvatures worked out from it are wrong with nothing said. Swarf takes differences of points instead.
- **Example:** a circle of radius 4 extruded, offset by 5, at (0.5, 0.5): `Derivative(u, v, 1, 0)` gives (-1.918, 0, -3.510),
  which is the base's. Differences of `Evaluate` give (-4.315, 0, -7.898). It is the same for turned and spline bases.

### 104. `FromSurface` on part of a ring gives an unsound face (a bug)

- **What:** the face asked for, or a failure.
- **Example:** `ToroidalSurface` of radii 9 and 3, u from 1.309 to 3.732 and v from 0.932 to 2.643: an area of 43.97 mm² for about
  104.8, with no error.

### 103. `Fillet` fills a hole in a sketch, quietly (a bug)

- **What:** the hole rounded, whichever way its wire runs. Any result whose area changes by far more than its corners can
  account for should fail.
- **Why:** a hole made of two edges with one real corner and one smooth joint is a teardrop, an ordinary shape. Rounded, it
  all but disappears, with nothing said.
- **Example:** two cubics, (0, 0) (3, 4) (6, 12) (0, 12) and (0, 12) (-6, 12) (-3, 4) (0, 0), as a hole in a box by
  `ShapeFactory.FromWires`, then `Fillet(sketch, sketch.Vertices(), 0.05)`: 1942.40 mm² becomes 1999.99. With both edges
  reversed it is right.
- Nearby, and loud: at a smooth joint between two splines `Fillet` says the radius is too large. No radius is small enough, as
  there is no corner there.

### 102. A spline given a tangent changes shape when it is turned (a bug)

- **What:** scale a `SplineTangent.Along` by lengths, so that `Spline.Make` of points and directions turned together is the
  same curve turned. Kerf 0.12.1 seems to scale the direction by the sums of its parts, |x| + |y| + |z|, not by its length.
- **Why:** how fast a spline leaves its end decides how far it bulges, so the same bent pipe is another length when its sketch
  is turned, with nothing said. A model turned as a whole should be the same model. (If OCCT does the same, it's wrong there
  too.) Swarf can't correct it, as the tangent takes a direction only.
- **Example:** the points (0, 0, 0), (10, 0, 0) and (20, 5, 0), the first along (0, 1, 0), give a curve 23.178303 mm long
  that leaves with a derivative of length 1.2610. Points and direction all turned about Z give, at 20°, 22.575085 mm and
  0.9514; at 45°, 22.759240 and 1.0498; at 70°, 22.950714 and 1.1483. With no direction given, all four are 21.357436 mm.
  Between two points 10 mm apart along X, both ends given a way and the last along X, a first way at 45° gives the
  derivative (0.5, 0.5), not (0.7071, 0.7071); at 30°, (0.6340, 0.3660).

### 101. Text that reads right to left, or whose letters join

- **What:** `Text` putting right-to-left letters in their order, joining Arabic letters, and placing combining marks.
- **Why:** Hebrew comes out backwards, with nothing said. Swarf warns (`swarf.text-right-to-left`).
- **Example:** `Text` of "שלום" draws its first letter leftmost.

### 100. Cuts among a few curved faces that take minutes, or fail

- **What:** a limit on `Subtract`'s retries, with a refusal that says it gave up; and, where it can be had, the cut.
- **Why:** makers' parts are small and curved. The times were taken on a busy machine, so they are rough.
- **Examples:** a shape of three crossing tubes (15 faces) gave no answer in 4 minutes; two cones and a ring (11 faces)
  took about 110 s, then `kerf.invalid-result`; a ball, a cone and a leaning rod under a plate (13 faces) took 31 to
  42 s, then the same, though 13 other turned placements of it worked.
- Long helical tools are slow too: four tools swept along a helix of 3 turns, cut from a bar swept along it, take about
  4.4 s cut together, and about 27 s one after another.
- Cutting by a ball's or cylinder's face extruded along a direction also fails at times (`boolean.builder-failed`,
  `boolean.section-edge-lost`, `kerf.invalid-result`): about 5 in 700 random cases. One body failed when scaled to 0.1
  and 0.01, and worked at 0.001 and from 10 to 1,000.

### 99. A curvature end on a loft: shorten it, and prove it

- **What:** three things.
  1. Where a curvature end with no weight given would fold, build it with the weight that works, and warn, as Kerf
     already does for one that would balloon.
  2. Prove an end that is plainly right, or return it marked unproved.
  3. Correct the documentation: `LoftOptionsConflict` says Curvature needs Smooth, but `NoOvershoot` works too, and the
     remarks still list curvature ends as not done.
- **Why:** the refusal names a weight that would build, so the maker is sent to type in what Kerf already knows.
- **Examples:**
  1. A ball of radius 10, its circle of radius 8 at z = 6, lofted 54 mm to a circle of radius 5: refused, naming a start
     weight of 0.381.
  2. A spline through (-10, 0), (-9.7, 7), (-9.6, 10), (-9.57, 4), (4, 7), (8, 5) and (10, 0), closed by a line and
     lofted straight from z = 0 to 10, then on with curvature to a disc of radius 4 at (0, 4, 20): refused as unproved,
     though the largest error measured was 2.5e-12, against 1e-6 allowed.

### 98. Failures thrown where a `Result` should fail

- **What:** a failed `Result` with a code, as request 4 asked of Chamfer.
- **Why:** Swarf can only show a thrown .NET message as Kerf's fault, not say what the maker should change.
- **Examples:**
  - `ModelOffsetOptions.Join = Tangent` throws an out-of-range exception.
  - An extrude `Direction` in the profile's own plane throws "result vector has zero norm".
  - `Chamfer` throws on a circle's vertex, where `Fillet` leaves it alone. It also cuts flats at smooth joints, where
    `Fillet` refuses.
  - `Chamfer` of an open sketch throws "Sequence contains no elements".
  - `Text` throws `FileNotFoundException` for a missing font file. A font could also be given as bytes, as a web app has
    no path to give.
  - `TangentAt` throws at the end of a two-point spline (request 91).

### 97. Extruding up to the next face where the target is close

- **What:** `Extrude(Until.Next)` working where the profile lies on the target's own face, and where the target is
  narrower than the profile; and a refusal that says what is wrong for a target wholly inside the prism.
- **Why:** both are ordinary (a boss on a plate). They fail with `modeling.extent-not-reached`, and the last with
  `healing.sewing-failed`. Swarf's Up to next works it out itself, point by point (`FeatureDepth.UpToNext`).

### 96. glTF: say what is passed over, and count every copy

- **What:**
  - A warning, like `exchange.primitive-skipped`, for instances (`EXT_mesh_gpu_instancing`), skins, morph targets and
    optional extensions Kerf doesn't know (`KHR_node_visibility`, `MSFT_lod`), and ideally `visible: false` honoured.
  - `ReadLimits.MaxTriangles` counting a shared mesh each time it is placed: five nodes sharing a mesh of 4 triangles
    pass where the plain mesh is refused at a limit of 2.
  - `exchange.limit-exceeded` for a limit, as BREP gives, and a code each for outside buffers and extensions that are
    needed but not supported. All come as `exchange.malformed`.
  - Reading a `.gltf` that starts with a byte-order mark, and a `DATA:` address in capitals.
  - A node with a mesh and children named by the node: `{"mesh":0,"name":"e","children":[5]}` takes the mesh's name.
  - `Gltf.Write` giving each facet its own point at a cone's tip, whose one normal is about 65° off the facets.
- **Why:** a model that arrives with parts missing looks complete. Swarf reads the file's JSON itself to warn, counts
  the copies and strips the mark.

### 95. STEP: a solid turned round, and one that can't be read back

- **What:** a note when Kerf turns an inside-out solid round, and reading back what Kerf wrote.
- **Why:** Swarf says so for BREP and FreeCAD files but can't for STEP.
- **Example:** a solid with a cavity, both its shells inside out, written by Kerf as STEP: Kerf reads it as "Nothing was
  read".

### 94. Sketch shapes off the XY plane, and superellipses

- **What and examples:**
  - `ConvexHull` works only on XY. Elsewhere it fails with `modeling.hull-failed`, "they lie along one line".
  - `Superellipse.Make` is poor at its default 6 points (area 180.58 for a true 185.41 at order 4), and invalid from
    order 10.
  - `Shell` of an extruded superellipse takes 13 s at order 4 and 17 s at 10, and at 1.5 fails after 172 s. `Offset` of a
    60 × 40 one at order 4, by -2, fails with `modeling.path-not-joined`.
  - `Sketch.Add` can leave touching faces unjoined: a 340° arc of radius 1 and width 1 with half-disc ends gives 8 faces
    (`modeling.not-cleaned`).
  - `FindRegions` fails with `kerf.invalid-result` on 12 lines and a circle (a box and a ball seen at an angle), and on a
    torus's outline.
  - `Face.IsInside(p, 1e-12)` doesn't finish on a face 5 m across.
- **Why:** Hull, Superellipse, Line to shape and Project are Swarf nodes now, on any plane.
- Joining many flat faces that lie edge to edge or overlap is slow, or leaves them unjoined: the bars and wedges of a
  100-sided outline (radius 5, 12 mm wide) took 75 s, and a 144-sided one ran out of memory.

### 93. Project a solid, and clean hidden-line drawings

- **What:** `Operations.Project` taking solids and edges, and drawing lines that need no cleaning up.
- **Why:** Swarf's Project node is mostly its own work, as Kerf's takes only faces.
- **Examples:** `Project(part)` fails with `modeling.nothing-projected`, and a curved or edge-on face with
  `construction.no-volume`. `DrawingOperations.ProjectLines` fails with `engine.out-of-range` on a drilled box's faces
  given one by one, and works on the same faces as one compound. Hidden-line drawing calls a cylinder's or ball's seam on
  the outline Sharp or Seam, not Outline, and a torus gives fragments 0.0003 mm long and curves drawn nearly twice.

### 92. `ConnectEdges`: a branch refused, and a start that can be chosen

- **What:** a failure, or a report, where edges branch or one is given twice; and a closed run starting at the first edge
  given, or at a point given.
- **Why:** three edges meeting at a point silently give two wires, and one edge given twice gives a closed wire of two. A
  closed run starts at an edge of Kerf's choosing, so what is swept from its start can jump. Swarf checks the first two.
- **Example:** a box's four top edges, given in order from a chosen corner, start elsewhere.

### 91. Polylines and splines that double back

- **What:**
  - `Polyline` warning where it doubles back or crosses itself, or is closed with two points, and naming the point given
    twice, where it says only `modeling.construction-failed`.
  - A `Spline` through two points with one tangent given leaving its other end in its natural direction.
  - `edge.Reversed(true)` on a reversed edge turning it round. It runs the same way still.
  - `Edge.Trim`'s documentation: it says "normalised parameters", and they are shares of the length.
- **Why:** the spline's free end has a zero derivative, so `TangentAt` throws or points backwards, and sweeps along it
  fail (`engine.construction-error`, `sweep-too-tight`, `sweep-folds`). Swarf gives Kerf that end's direction itself.
- **Example:** (0, 0, 0) to (10, 0, 0) with only the start tangent given.

### 90. `Thicken` with `NormalOverride` guesses a face's side

- **What:** a refusal, or a warning, where a face has no one side in the direction given.
- **Why:** it goes by the normal at one point. Swarf refuses such faces itself.
- **Example:** the side of `Cylinder(10, 20)`, 2 mm thick, thickens inwards for (1, 0, 0) and outwards for (-1, 0, 0). A
  flat face square to the direction is thickened all the same.

### 89. `Trace` where the pen is too wide for a bend, and off the XY plane

*Corrected, 22 December 2026: this said that tight bends are counted twice, quietly. On 0.12.1 every bend tried that is tighter
than half the width fails instead, so it isn't a silent wrong answer.*

- **What:** the band a pen of that width covers, or a failure that says the pen is too wide for the bend; and one flat sketch
  from a flat path on any plane.
- **Why:** the refusal gives the maker nothing to change, and a sketch whose faces lie in two planes looks like a success.
  Swarf's Line to shape builds the band itself.
- **Examples:** an arc of radius 5 traced 12 wide fails with "Unorientable shape". The polyline (0, 0, 0), (20, 0, 0),
  (20, 0, 15), 2 wide, gives two faces square to each other, with nothing said.

### 88. A mirrored placement's volume and mesh disagree (a bug)

- **What:** one answer from both to which way a solid faces when its placement mirrors it.
- **Why:** the volume says it is inside out and the mesh says it isn't, so no check can be trusted. `IsValid` is true
  either way. Swarf works a mirror into the geometry of what it imports.
- **Example:** `box.Moved(Placement.FromTransform(mirror))` for a 6,000 mm³ box has a volume of -6,000, while its mesh
  faces out. Reversed, it is the other way about, and a cut of it fails with `kerf.invalid-result`.

### 87. A closed edge crossing a face at its own seam is met in the wrong place (a bug)

- **What:** `ReferencePoints.Intersections` giving the true crossing.
- **Why:** the wrong point is given as a true one. Swarf meets closed edges in halves, and warns if a point is off the face
  (`swarf.meeting-unsure`).
- **Example:** the rim of a cylinder of radius 8 and a wall through its seam at (8, 0): the crossing comes back at
  (-8, 0), half-way round.
- Two smaller things nearby. `Meeting.Start.Point` can be about 1e-6 off, and a line tangent to that cylinder is by
  default a stretch, not a point. `MeasureOperations.Distance` near a very large cylinder's seam is out by up to
  4.9e-4 mm: a line that touches one reads 7.5e-5 away, where the true gap is about 1e-13.

### 86. An open cylinder is measured as if it were closed (a bug)

- **What:** `measurement.accuracy-unconfirmed`, as for a box with a face missing.
- **Why:** a volume for something that encloses none. Swarf still warns, as `IsValid` is false.
- **Example:** a cylinder of radius 4 and height 10 with one of its three faces missing has a volume of 167.55, with no
  error.

### 85. `Section` loses material where the plane's origin is far off (a bug)

- **What:** the whole section, wherever in the plane its origin lies.
- **Why:** a plane has no edges, but Kerf sizes the square it cuts with from the document's origin and centres it on the
  plane's. The area is wrong with nothing said. Swarf moves the origin beside each body first.
- **Example:** `Operations.Section(new Cylinder(2, 10).Shape, …)` by a plane through its axis: 40 mm² with the origin
  within 10 mm along the axis, 5.957 at 20 mm, and nothing at 65 mm.
- It should also say when a plane misses or only touches (it gives an empty sketch), and at a step between two faces,
  which side it took.

### 84. Tags carried through operations

- **What:** a tag on a face, edge or vertex kept on what a Boolean, fillet, extrusion, mirror or scale makes from it, or
  said to be lost. Today they warn `modeling.tag-not-carried`.
- **Why:** a maker could name a face once and select it by name after later edits. Until then Swarf uses tags for lofts
  only (owner, 21 December 2026).
- **Example:** a box's top face tagged `lid`, a hole cut through it, and `Selector.Tagged("lid")` finding the top with its
  hole.

### 83. A shell of a turned profile is boxed without a warning

- **What:** prove the box of an offset face over a planar revolution whose extremes lie on its edges (a turned bowl's
  wall, offset by a shell), so that an ordinary shell of a turned spline profile carries no box warning.
- **Why:** Kerf 0.12.0 rightly stopped calling such boxes known (its decision 3170). But the shell's own size check
  now reads them, so every such shell says `measurement.box-measured` (its size "sure to within 0.0113 mm … by points
  sampled rather than proven") or `measurement.box-fallback` ("a face held by a coarser enclosure than asked"). Its
  volume is right to about 1e-11. A maker turning a bowl and shelling it, a common first model, sees a warning they
  can do nothing about.
- **Example:** Swarf's `RevolvedSplineShellTests`: a cubic Bézier side revolved about Y (leaning, or waisted and open at
  both ends), shelled 0.5, 2 or 5 mm. Kerf 0.12.0-preview.1 gave each with no warning. 0.12.1 gives five of the six a
  box warning: box-fallback for the leaning bowl at 0.5 and 2 mm, box-measured for the waisted one at each thickness.
- *Raised 18 December 2026.*

### 82. Confirm that a measure which would warn is meant to throw

*Answered in Kerf 0.12.0 (its decisions 3031 and 3371): yes. Where nothing carries a diagnostic (a measure, a kernel shape asked alone) a warning is still thrown as a failure, and an info only traced.*

- **What:** confirm that decision 3031 is meant for measures: a volume, area or centre that Kerf can't confirm now
  throws, where before 0.11 it gave the figure with a warning.
- **Why:** Swarf could show "this figure, with Kerf's doubt about it" (request 64 asks for the figure with the doubt).
  Now it can only show the figure as unconfirmed, or fail. No model in Swarf's tests has met this, so no example yet.
- *Raised 14 December 2026. A question, not a fault.*

### 81. `Polyline` with one point throws a plain .NET `ArgumentException`

*Answered in Kerf 0.12.0 (its decision 3368): Kerf.Modeling throws its own argument types, `Whose.Caller`, in Kerf's words ("A polyline needs at least two points."); KERF0004 covers the layers. Swarf's trim probe has the case.*

- **What:** throw Kerf's own argument type there, in Kerf's words ("A polyline needs at least two points."). Extend
  `KernelArgumentErrorAnalyzer` to Kerf.Modeling, which it seems not to cover.
- **Why:** `Diagnostic.Whose` says `NotKerfs` for it, so Swarf can tell it only by the stack's frames. The browser's
  ahead-of-time build keeps no frames, so there it is said as a fault whose owner can't be told.
- **Example:** `new Polyline(new Point3D(0, 0, 0))` throws `System.ArgumentException`, "Polyline requires two or more
  pts", and `Whose` is `NotKerfs` (preview.1).
- *Raised 14 December 2026.*

### 80. A caller's size out of range, and an index fault inside Kerf, are the same type

*Answered in Kerf 0.12.0 (its decisions 3368 and 3369): a caller's argument is `Whose.Caller`, an index past the end of Kerf's own collections `Whose.Bug`. Swarf follows Kerf's verdict.*

- **What:** tell a caller's precondition (a size that must be positive) apart from an internal fault. Either use a
  separate type, or give a `Whose` answer for each.
- **Why:** before 0.11, `IsKernelBug` read `KernelArgumentOutOfRangeException` as Kerf's bug, because an index past an
  internal sequence's end throws it too. Swarf still does. So a size that doesn't fit is said as "a bug in Kerf; please
  report it". In Swarf this is narrow: every length the maker types is checked positive first, so only a size Swarf
  works out itself (a radius less an offset) can reach Kerf like this.
- **Example:** `new Box(-1, 1, 1)` throws `KernelArgumentOutOfRangeException`, "The value must be a positive number.
  (Parameter 'xSize')", the same type as `new Color(2, 0, 0)`. `Box(0, 1, 1)`, `Box(double.NaN, 1, 1)`,
  `Cylinder(0, 5)` and `Sphere(-1)` throw it too. `Whose` is `NotKerfs` for all of them (preview.1).
- *Raised 14 December 2026.*

### 79. Reading a failed result's value throws an exception `Whose` doesn't mark

*Answered in Kerf 0.12.0 (its decision 3370): a `ResultFailureException` carrying the result's diagnostics, which `Whose` reads as its error says.*

- **What:** have that exception carry the result's error, and have `Whose` read it as that error says: a refusal or a
  bug.
- **Why:** decision 3034 makes it the caller's. Swarf wraps it (`Warned.Value`, `KerfRefused`), but every Kerf user who
  reads `.Value` without checking gets a failure with no owner.
- **Example:** `Result<int>.Failure(Diagnostic.Error(new DiagnosticCode("modeling.no-solution"), "…")).Value` throws
  `System.InvalidOperationException`, "The result is a failure, with no value: modeling.no-solution: …", and `Whose` is
  `NotKerfs` (preview.1).
- *Raised 14 December 2026. Low priority.*

### 78. Is a carried warning the same `Diagnostic` instance on every object?

*Answered in Kerf 0.12.0 (its decision 3372): the same instance, documented on `WarningHistory.Own` and `ModelShape.Warnings`.*

- **What:** say in Kerf's documentation of decision 3032 whether a diagnostic carried from object to object stays the
  same instance. Or give it a stable identity, such as an id.
- **Why:** so that a Move after a Shell doesn't repeat the Shell's warning, Swarf says a carried warning only at the
  first node that holds it. It tells "the same warning" by reference. If Kerf ever copies a diagnostic as it carries it
  (a `with` to add context, or making it again), every later node would say it again: noisy, not silent, but wrong.
- *Raised 14 December 2026, from Swarf's fix for warnings said only once (`VolumeWarningsTests`).*

### 77. A cut that cleans on Windows x64 fails to clean on macOS arm64

*Answered in Kerf 0.12.0 (its decisions 3363, 3364 and 3366): the clean no longer depends on the platform's last bit, and Swarf's hole test passes on macOS. The Boolean before it can still say `boolean.made-again-closed` on one platform and not another at some angles (a 0.13.0 item).*

- **What:** find why the same Boolean's face merge succeeds on Windows and fails on Apple silicon. Floating point in
  the merge is a likely suspect. A result that differs by platform is worth knowing about even when both are valid.
- **Why:** Swarf takes a warning it doesn't know as doubt, so on a Mac the hole check says it couldn't measure, and
  Swarf's test fails. The owner wants this settled on macOS against Kerf 0.12.0 before Swarf's release. Swarf will also
  decide whether `modeling.not-cleaned` should leave a Boolean's figures in doubt: the result is valid, only not
  merged.
- **Example:** a block 40 × 40 × 20; a cylinder Ø20 × 20, moved down 10, cut from it (a bore); then a hole at
  (10, 0, 0), 3 mm deep, into the bore's wall. On macOS the cut warns `modeling.not-cleaned` ("Boolean operation unable
  to clean: that would make its result invalid"), on 0.11.0 and on preview.1. Windows x64 passed on 0.11.0. Swarf's
  test is `HoleTests.A_hole_into_a_shafts_side_or_into_the_inside_of_a_bore_with_nothing_behind_says_nothing_of_it`.
- *Raised 15 December 2026.*

### 76. An "info" severity for what needs no attention

*Answered in Kerf 0.12.0 (its decision 3371): `Severity.Info`. Swarf says Kerf's infos as notes (C24).*

- **What:** a third severity below warning, for news that asks nothing of the caller. The first case is
  `boolean.made-again-closed` with `exact` 1: Kerf closed the gaps and checked the result, "as sure as a Boolean never
  made again".
- **Why:** today a caller must read the diagnostic's values to know that this warning needs no attention. Swarf does:
  it shows that one code, with `exact` 1, as a note (owner, 15 December 2026). An info level would let every caller
  know that from the severity alone.
- *Raised 15 December 2026, by the owner.*

### 75. The leaning bowl's Boolean is now left with gaps

*Answered in Kerf 0.12.0 (its decisions 3365 and 3373, the owner's ruling): the gaps are each within a tenth of their vertex's tolerance and the result is valid to the exact check, so it is an info (`gaps-left-within-tolerance`).*

- **What:** say whether the result is right despite the gaps, in which case Kerf could vouch for it, or whether the
  gaps are real.
- **Why:** 0.11 said nothing about this Boolean. Preview.1 says `boolean.made-again-closed` with `exact` 0 and
  `gaps-left` 2, so Swarf says the overlap isn't known.
- **Example:** a cubic Bézier side revolved into a bowl, shelled 0.5 mm outside (Swarf's `RevolvedSplineShellTests`),
  intersected with a box 100 × 100 × 62 whose bottom face is 50 mm below the floor's plane. The volume is 0.11's,
  5781.83 mm³, and the fine measure agrees. But the faces keep 2 gaps within a vertex's tolerance, which none of the
  four remakes closes.
- *Raised 15 December 2026.*

### 74. `modeling.loft-section-edge-on`: its value and its words disagree

*Answered in Kerf 0.12.0 (its decision 3378): `section` counts from 0 and the words from 1, and both count a point given first. Swarf says the section's number.*

- **What:** make the value `section` and the message name the same section.
- **Why:** Swarf would say which section. Until this is settled it says "A section lies edge on…".
- **Example:** two circles, both on XY, lofted: `section` is 0, and the message says "Section 1 lies edge on to the
  loft's way there (or the sections either side of it are at its center), so which way round it runs can't be told".
  The handover says `section` counts from 0, so one of them is wrong.
- *Raised 15 December 2026.*

### 73. A straight loft of lines and arcs makes B-spline edges and faces

*Answered in Kerf 0.12.0 (its decision 3377): a straight loft's faces are planes, cylinders and cones where they lie on one, and its lines and arcs stay lines and circles.*

- **What:** keep a straight (ruled) loft's section edges as they were given. Make a ruled face between two lines a
  plane, and one between two coaxial arcs a cone, where they are.
- **Why (high for Swarf):** 0.11's ruled loft kept lines and circles, planes and cones. Now:
  - a maker's Measure no longer reads the foot corner's radius;
  - selectors by `GeometryKind` stop matching;
  - four of Swarf's sample-model tests fail, on the standard's figures and on a foot under each cell.

  The bin at 2 units high also newly meets `boolean.made-again-closed` (exact), probably where these B-spline faces
  meet others almost tangentially.
- **Example:** the Gridfinity foot, a straight loft between rounded squares (Swarf's `Examples.GridfinityBin`, the
  `foot` node, with `CornerPairing.DrawingOrder`). On the bed, its edges are B-splines of exactly the lines' and arcs'
  lengths (34 mm and 0.8π/2), and all 24 side faces are B-splines.
- *Raised 15 December 2026.*

### 72. Matched pairing pairs smooth joins as it pairs corners

*Answered in Kerf 0.12.0 (its decision 3376): Matched joins smooth sections vertex to vertex. The Gridfinity bin joins by shape again.*

- **What:** have `CornerPairing.Matched` pair smooth joins (vertices where the sections are tangent) as it pairs
  corners, so that offset sections loft vertex to vertex where that matches them best.
- **Why:** sections with no sharp corners, such as rounded squares, are now paired by arc length. So a straight loft
  between offset rounded squares is no longer a true slope. The owner chose to have Matched fixed and kept as the
  default (15 December 2026), rather than making drawing order the default again. Swarf's Loft keeps "by shape"
  (Matched) as its default. Its Gridfinity bin uses drawing order until this is fixed.
- **Example:** the Gridfinity foot (request 73) lofted with `Matched` comes out 0.89 mm³ short of the standard's
  profile.
- *Raised 15 December 2026, by the owner.*

### 71. Two of Kerf's failures are no longer told as Kerf's (Swarf's release check fails on them)

*Answered in Kerf 0.12.0 (its decision 3367): Kerf's expected failures are `Whose.Refusal`, and none is known to escape. Swarf's trim probe gets all its cases right.*

- **What:** either `Diagnostic.Whose` says `Refusal` for `UnconfirmedMeasureException` and `UnwatchedFitException`, or
  Kerf confirms that neither escapes a public member any more (decisions 3008, 3010 and 3031 suggest so). Either way,
  say which diagnostic code each carries in 0.11, so Swarf can explain it.
- **Why:** before 0.11, `Diagnostic.IsKernelFailure` marked both as Kerf's, and Swarf said them as Kerf refusing. In 0.11
  `Whose` says `NotKerfs` for both. On the desktop Swarf still tells them by the stack's frames. The browser's
  ahead-of-time build keeps no frames, so there they are "a fault whose owner can't be told". `Boxes.Refuses` reads
  only the exception, so an unconfirmed box is now said as a fault rather than as an unknown box (C32), on the desktop
  too.
- **Example:** `tools/trim-check/check.sh` (also run with `--aot`, and with `--threads`, now in headless Chrome) gives
  `trim-probe: 2 of 12 cases wrong`: these two cases, in every build. That is the check Swarf runs before a tag.
- *Raised 14 December 2026. The owner asked for it in Kerf 0.12.0 on 15 December, and Swarf doesn't tell the two
  types by name meanwhile.*

### 70. A public, trim-safe way to tell the kernel's argument errors

*Answered in Kerf 0.12.0 (its decision 3368): `Whose.Caller`, trim-safe. Swarf no longer reads Kerf's type names.*

- **What:** a public way to tell that an exception is one of the kernel's argument errors, which trimming can't break.
  For example `Whose.Caller`, or `Diagnostic.IsArgumentError(Exception)` (it was `Diagnostic.IsKernelArgumentError`
  until decision 3035).
- **Why:** decision 3034 makes the kernel's argument errors the caller's, so `Diagnostic.Whose` says `NotKerfs` for
  them. In Swarf the argument is the maker's size, so Swarf must still tell them, to say a refusal and not a bug. Swarf
  did it by reflection: an `ArgumentException` whose type implements `Kerf.Engine.Foundation.IKernelArgumentError`,
  matched by name. The trimmed browser builds refused that (IL2075 on `GetInterfaces()`), and a trimmed build could drop
  the interface and quietly call a refusal a bug. Swarf now tells the three types by their full names (`KerfMarks.Argument`
  in Core, `Boxes.KernelArgument` in Scene). `KernelArgumentErrorTests` holds the list to Kerf's marker interface, so a
  change in Kerf fails loudly. But that is still Swarf reading Kerf's internal type names.
- **Example:** `Kerf.Engine.Foundation.KernelArgumentOutOfRangeException` from a fillet radius too large for its edge:
  `Diagnostic.Whose(e)` is `NotKerfs`, the same as a `NullReferenceException` in Swarf's own code.
- *Raised 14 December 2026 (high priority: it blocked the 0.11.0 release until Swarf's change).*

### 69. Tighter curvature bounds for Angle and Length rows, so long rows of copies can be proved clear

- **What:** in `SketchSolveOptions.OtherAnswerWithin`'s proof (request 24, diagnostics.md "Another answer near"), bounds on
  the second derivatives of an `Angle` row (and the angle terms of `Parallel`, `Perpendicular`) and a `Length` row tight
  enough that a sketch whose weak directions are only those rows, with every point held far from where they divide by a
  length, is proved clear rather than warned "can't rule out". The term-by-term bound 2‖C_u‖‖C_v‖·2/|v|min +
  ‖C_v‖²·4|u|max/|v|min² over the whole ball grows with how many variables reach the row through copies (each
  `Translated` copy adds the step line's coordinates to C_v's reach), so a row of 20 or 30 copies is warned however
  well held.
- **Why:** Swarf asks whether another answer lies within 0.01 mm of a sketch that follows model edges (C20, request 24's
  side). With copies in the solve (request 36), a pattern in a line run along a line holds its step by `Angle` and
  `Length`, and a long row with a driven spacing is held by a long chain of copies: both are warned that another answer
  can't be ruled out, with no estimate of one (no `apart`), though the sketches are fully dimensioned and nothing else is
  near. Swarf says so plainly, as it should; a proof that reaches them would let the warning mean something there. A row
  given its spacing and angle from the sketch's X is already silent (its step is held by fixed points, linear rows).
- **Example** (Swarf's probe, 4 December 2026, Kerf 0.10.0-offline.19, warm solves without → with the option at 0.01 mm):
  a slot of two lines and two arcs, fully dimensioned from a model edge `left`, patterned in a line:
  - spacing and angle given: 5, 15, 30 copies (22, 62, 122 entities): 0.3 → 0.4, 0.7 → 1.8, 2.0 → 4.7 ms, silent;
  - spacing driven (the last copy dimensioned from the edge, the step's end held `On` a fixed line): 15 copies 1.0 → 8.9 ms,
    silent; 30 copies (123 entities) 4.2 → 73.8 ms, "can't rule out", naming the slot's arc `r`;
  - run along the edge (`Angle(left, row/[step]) = 90°`, `Length(row/[step]) = 25`): 15 copies 1.2 → 9.5 ms, silent; 20,
    25 and 30 copies (82, 102, 122 entities) 1.7 → 30.6, 2.7 → 47.3 and 4.3 → 75.7 ms, "can't rule out", naming
    `row/[step]-length` (20, 25) and the slot's `tangent4` (30).
  The step held by `Length` and `Angle` from the sketch's X axis was warned from 5 copies, naming the angle row, with
  another answer estimated 2055 mm away.
- *Raised 4 December 2026 (`feat/sketch-copies-in-the-solve`).*

### 66. A box Kerf can't give is said, never handed back as a plain value

- **What:** (a) where a shape's box (`Bounds()`, either kind) is the whole space or open, because a face of it can't be
  bounded (decision 12602: an edge it can't read on a surface continued past its range, whose projection doesn't
  verify; an unbounded surface), raise a warning through `Kerf.Modeling.Warnings` naming the face, as a measure that
  can't be confirmed does, or give a `Result<BoundingBox>` form beside today's (the decision names it a possible later
  item). (b) `MeshTolerances.For` and `Renderer.DefaultMeshOptions`, and so `Triangulate()` and `Render` with their
  defaults, never take a deflection from such a box: from the shape's edges' extent, or a failure saying why.
- **Why:** a box of ±1e100 is an enclosure, so Kerf is right to give it rather than a short one; but Swarf reads a
  shape's box in some sixty places as its size or its place (a hole's through depth, alignment and patterns by a box,
  guides, the face a part is printed on, the inspector's size), and each would take 2e100 mm for a figure without a word.
  Kerf's own defaults do the same: the view meshed such a part at 3.5e97 mm, six triangles, quietly. Swarf now reads every
  box through one seam (`Boxes`, C32), which takes Kerf's whole space for unknown, warns on the node's value
  (`swarf.box-unknown`, to give way to Kerf's own when this is answered) and has each reader say it; but the seam can only
  recognise ±1e100 by its size, and a warning in the box's own capture scope would name the face.
  Kerf's STEP reader builds every edge's pcurves, so no file Swarf imports gives such a face (ko18 read 72), and Kerf's
  operations don't make one: only a Kerf fault would.
- **Example:** Swarf's turned bowl (a Bézier side, (20, 0) to (40, 60) through (35, 10) and (30, 40), turned about Y),
  written with `ExportBrep`, its top circle's pcurve on the turned face removed and the circle moved 0.5 mm along Z
  (Swarf's `tests/DamagedShapes.cs` holds the text): `ImportBrep` gives a shape whose `Bounds()` and
  `Bounds(optimal: false)` are ±1e100, with no diagnostic; `Triangulate()` meshes it at 3.46e97 mm (six triangles), and
  `Renderer.DefaultMeshOptions` gives the same deflection.
- *Raised 3 December 2026 (`kerf/offline-18`).*
- *(a) answered, released by Kerf 0.11.0, first in 0.10.0-offline.19 (decision 12701).* Kerf says `measurement.box-fallback` wherever a box
  fell back, on `CheckedBoundingBox` (a `Result<BoundingBox>`) and raised by `Bounds()`; the seam reads the result, and
  the node's warning carries Kerf's words (C32, amended). The warning counts the faces but names none, so Swarf can't say
  which. Where a face's geometry itself reaches the whole space Kerf says nothing (request 68 found one); the seam still
  recognises that by its size. *(b) is open:* `MeshTolerances.For` and `Renderer.DefaultMeshOptions` still take a
  deflection from such a box; Swarf's seam keeps its own.
- *(b) answered, released by Kerf 0.11.0, first in 0.10.0-offline.22 (decision 5052), taken by `kerf/offline-24`.* `MeshTolerances.For`,
  `Renderer.DefaultMeshOptions` and `Mesher.EstimatedDeflection` take a deflection from the enclosure, else the edges'
  extent, saying so, or refuse (`meshing.deflection-unknown`); never from the whole space. The seam's own fineness rule
  is gone: the view and the pictures take Kerf's estimate, read as a result.
- *Beyond it, 0.10.0-offline.24 (decisions 5501 to 5503, the owner's ruling of 6 December 2026, the box seam moving into
  Kerf):* a box that falls back is measured from a fine mesh where Kerf can keep it to a hundredth of the face's size
  (`ShapeBox` kind `Measured`, `ShapeBox.Tolerance`, the note `measurement.box-measured`), and `BoundingBox` refuses a
  box only an enclosure (`modeling.box-not-known`). Swarf reads a measured box as a size and carries the note (C32,
  amended). Both halves are answered; what of the seam remains Swarf's is in C32.

### 68. A cone's side thickened outwards across its tip is a solid reaching the whole space, unsaid (a bug)

- **What:** `Operations.Thicken` of a cone's side face that comes to a point, outwards, gives a success whose faces reach
  the whole space: refuse it (as inwards is refused, "comes to a point on its axis"), or build it right.
- **Why:** Swarf shows the success as a part: on offline.18 with a volume of 3.7e102 mm³ and nothing said; on offline.19
  its boxes are the whole space, so Swarf warns that it can't be bounded (`swarf.box-unknown`), but Kerf's result and
  its result check say nothing, and the volume is still a figure.
- **Example:** `Solid.MakeCone(10, 0, 20)`, its face of `GeomType.Cone`, `Operations.Thicken(face, 2)`: a success with no
  diagnostic, `Volume` about 3.7e102, `Bounds()` and `Bounds(false)` ±1e100 with no `measurement.box-fallback` (on
  offline.18 the loose box was ±11.79 by 0 to 24.47). `Thicken(face, -2)` fails, `modeling.thicken-failed` with
  `offset.too-large`, as it should. Swarf's `ShapingTests.A_cones_side_thickened_out_across_its_tip_is_said_as_Kerf_cant_bound_it`
  holds today's behaviour.
- *Raised 4 December 2026 (`kerf/offline-19`).*
- *Answered, released by Kerf 0.11.0, first in 0.10.0-offline.21 (decisions 6801 and 6804).* Outwards it is the thick cone with its sharp tip,
  1671.27663, bounded; inwards it is built up to where the wide end's rim reaches the axis, past which it fails with
  `offset.too-large` carrying that as a bound. A thickening is now checked against a reach worked out from its geometry.
  `ShapingTests.A_cones_side_thickened_across_its_tip_is_the_thick_cone_and_past_its_rim_is_refused_saying_how_far`
  holds the answer.

### 67. A turned face read back from Kerf's own STEP file has a loose box short of its own optimal box

*Answered in Kerf 0.12.0 (its decision 3379): a turned or extruded face's trimmed basis curve is written to STEP whole.*

- **What:** the loose box (`Bounds(optimal: false)`) of a face of revolution whose meridian Kerf's STEP writer cut to
  its trim should hold the face, as its optimal box does.
- **Why:** Check fit clears a pair of bodies unmeasured where their loose boxes are farther apart than the least gap,
  and reads single faces' loose boxes for a thread's faces; a loose box short of its face could clear a pair that is
  closer than the gap, quietly. Found while probing decision 12602, and the same on offline.17 and offline.18, so not of
  that change: a STEP file Swarf imports may carry such a face, as Kerf's own writer makes one. (The solid's whole loose
  box holds here, as its planes' boxes reach past it, so Check fit of this solid is safe.)
- **Example:** Swarf's turned bowl (a Bézier side, (20, 0) to (40, 60) through (35, 10) and (30, 40), turned about Y),
  its meridian's trim narrowed in the BRep text from [0, 1] to [0.1, 0.9] (the face's pcurves still reaching 0 and 1:
  valid, and boxed past the trim since decision 12602), written with `ExportStep`: the writer gives the meridian as the
  Bézier cut to [0.1, 0.9], (23.9, 3.57) to (37.4, 53.7). Read back with `ImportStep` (valid), the turned face's optimal
  box is y 0 to 60 (its edges, the circles at y = 0 and 60) but its loose box only y 2.98 to 57.3: 2.98 mm short at
  each end, and short in x and z by 1.3 (38.7 against 40).
- *Raised 3 December 2026 (`kerf/offline-18`).*

### 64. Say which figure couldn't be confirmed, and give the figure with the doubt

- **What:** (a) where `Measure(Dimension.Volume)` or `MassProperties` fails because the centre or the moments couldn't
  be confirmed (not the mass), say so: today it says "The volume couldn't be confirmed to 1E-09." and names no face, as
  each face alone confirms. (b) Where a measure can't be confirmed, carry on the failure (as `Diagnostic` values) the
  figure Kerf found and the finest precision it did confirm, if any, so a caller can show the figure marked unconfirmed
  without measuring again at coarser precisions.
- **Why:** (a) Swarf's probe of outside STEP files read the volume of NIST's CTC-02 (AP203, geometry only) as
  unconfirmed and reported a quiet volume in Swarf (47,100,608.39 mm³), but its volume alone confirms at every precision
  from 1e-6 to 1e-10 (47,100,608.39 to 47,100,608.47, 1.7e-9 apart): what failed at 1e-9, 1e-8 and 1e-7 was the centre
  or the inertia, which `Measure` confirms too. The words sent the hunt the wrong way, and gave no face to look at.
  Swarf's body fingerprint asks for the centre and inertia (`Center()`, `MatrixOfInertia`), and Check fit, the print
  checks and an export died on this file (Swarf now falls back to the fixed rule for the fingerprint alone). (b) Where
  Kerf can't confirm a volume at 1e-6 (CTC-02's AP203 file with PMI, face 369), Swarf now asks again at 1e-5, 1e-4 and
  1e-3, then the fixed rule, to show a figure marked unconfirmed; each failed try costs a whole integration, where Kerf
  had the figure in hand.
- **Example:** NIST PMI STEP files, `AP203 geometry only/nist_ctc_02_asme1_rc.stp`, its one solid `s`:
  `s.IntegrateVolume(new MassOptions { Tolerance = t })` is 47100608.3925 at 1e-6 and 47100608.4710 at 1e-10, confirmed
  every time; `s.Measure(Dimension.Volume)` fails "The volume couldn't be confirmed to 1E-09." (so do 1e-8 and 1e-7), and
  `new Part(s).Center()` throws the same. `AP203 with PMI/nist_ctc_02_asme1_ap203.stp`: `Volume` throws
  `measurement.unconfirmed` naming face 369; `IntegrateVolume` at 1e-5 gives 47101330.5077, confirmed.
- *Raised 1 December 2026 (`fix/a-volume-kerf-cannot-confirm`).*

### 63. A 3D fillet's or chamfer's fault sorted from OCCT's own failure, as the 2D ones are

- **What:** K-39's sorting (decision 12304) for Kerf.Modeling's 3D `Fillet` and `Chamfer`: where the kernel's failure
  holds `engine.fault`, the message says it was a fault in the kernel (a bug), not "try a smaller radius", and the fault's
  entries follow in the composed order; a fault met in its diagnosis of which edges failed (`FilletFailureDetails`)
  reported, not swallowed.
- **Why:** `Shape3D.cs` (about lines 86 and 152) words any failure that isn't too large as "The fillet with a radius of 2
  failed; try a smaller radius, or MaxFillet to find the largest that works." (the chamfer, "try a smaller length"). Under
  a fault that advice is wrong, and Swarf shows Kerf's words first under "Kerf:". Swarf now says the bug in its own words and
  that no size Kerf's words suggest is known to help, but can't correct Kerf's sentence without reading it, which it
  doesn't do.
- **Example:** any 3D fillet whose kernel build throws a `NullReferenceException` inside the engine gives
  `[modeling.fillet-failed "…failed; try a smaller radius, or MaxFillet…", engine.fault]`; wanted, the first entry saying a
  fault in the kernel stopped it, as `WireFillet.KernelStepFailed` does for the 2D fillet.
- *Raised 1 December 2026 (`kerf/offline-14`, round 2).*

### 62. A way to make Kerf fault where a test needs it, from a layer over Kerf

- **What:** a test seam a program over Kerf can set, as the kernel's own tests set `FilletOperations.BuildProbe`: a fault
  (an exception of a bug's kind) planted at a named step of an operation, for the current flow only, in the kernel's 2D
  fillet and chamfer and in Kerf.Modeling's wire fillet (its kernel steps and its search for a larger radius), and ideally
  in the 3D fillet and chamfer.
- **Why:** Kerf now reports a bug in its port in a composed order (the size asked's failure, `fillet.interrupted` or
  `modeling.fillet-interrupted`, then `engine.fault`), and Swarf says it in that order and never as a size to change. No
  input is known to make Kerf fault, so Swarf's tests can only plant the diagnostics as Kerf composes them; if Kerf's
  composition changed, they would still pass. `BuildProbe` is internal, so reaching it needs reflection, and the wire
  fillet, which Swarf's Round corners uses, has no seam at all.
- **Example:** a square of 10 rounded through `Operations.Fillet(sketch, sketch.Vertices(), 1e-9)` with a fault planted
  when a larger radius is tried should fail with `modeling.fillet-failed` (the arc too short), then
  `modeling.fillet-interrupted`, then `engine.fault`; Swarf would test that its words keep that order and ask for a report.
- *Raised 1 December 2026 (`kerf/offline-14`).*

### 61. A volume's integration stops when cancelled, within a face

- **What:** `IntegrateVolume` (and the other mass properties) honouring the cancellation in force, `Cancellation.Current`
  or a token given, inside a face's adaptive integration, not only between faces.
- **Why:** Swarf measures a solid with offset faces to 1e-10 (request 60) after the node that made it, under the node's
  cancellation, so that a superseded evaluation stops it. Kerf's `Cancellation` says everything Kerf does obeys it, but a
  bowl turned from a spline and shelled, whose time is all in one offset face, integrates on for its full 11 s after a
  cancel at 0.2 s. Swarf now stops waiting and lets the measure run on, alone, on a task of its own: wasted work on a
  machine that may be busy.
- **Example:** the leaning bowl of request 60 shelled **inwards** 2 mm; `using (Cancellation.Use(token))
  { shape.IntegrateVolume(new MassOptions { Tolerance = 1e-10 }); }` with `token` cancelled after 200 ms returns its figure
  after about 11 s on a loaded machine, where `OperationCanceledException` was wanted within a moment.
- *Raised 1 December 2026 (`kerf/offline-13`, round 4).*

### 60. An offset of a free-form face measured and extended right (two bugs)

- **What:** (a) `Volume` (Kerf.Modeling's, integrated to a relative 1e-6) right to its tolerance on a solid with faces
  offset from a turned spline; (b) an outward shell's wall over such a face extended to the opening as the offset of the
  face carried on, its rim the circle it is, not a B-spline out of round.
- **Why:** both are quietly wrong, and Swarf shows the volume as the solid's. (a) The default and 1e-8 agree with each other
  (to 5e-8) and both are 1.5e-3 off the figure at 1e-10, so the ten-times-finer confirmation (decisions 2456, 2460) passes
  a wrong figure. (b) The rim is 0.003 mm out of round at 2 mm, 1.9e-4 at 0.5 mm; the wall is right away from it. Swarf
  now measures every shown volume of a solid with an offset face at 1e-10 (5.9 s the first time on the leaning bowl
  shelled inside, loaded) and warns of the rim.
- **Example:** a cubic Bézier side (20, 0), (35, 10), (30, 40), (40, 60) in (r, z), closed by the rim z = 60, the axis
  and the floor z = 0, turned about the axis (Kerf's own `RevolvedShellTests` leaning bowl), shelled **outwards** by
  `Offset(bowl, t, new OffsetOptions { Openings = [top] })`. (a) At t = 0.5, `Volume` 7115.373726, `IntegrateVolume` at
  1e-8 7115.374080, at 1e-10 7126.212684; Pappus on the wall's section, the side's offset carried on along its tangent to
  z = 60, 7126.214531. At t = 2, 29478.070536, 29478.359655, 29478.361053 and 29478.483787. (b) At t = 2 the rim edge at
  z = 60 is a B-spline whose radius runs 42.233084 to 42.236068 (the tangent's 42.236068), where the bowl's own rim is a
  circle; a spline Loft shelled *inwards* reads 1867.2848 at 1e-6 and 1867.2997 at 1e-10 too.
- *Raised 30 November 2026 (`kerf/offline-13`, round 2).*
- *(a) answered, released by Kerf 0.11.0, first in 0.10.0-offline.24 (decisions 5401 to 5405).* `Volume` of the leaning bowl shelled outside
  0.5 mm is 7126.212768, 1.1e-8 from the figure to 1e-10 (7126.212692), where it read 7115.37; Swarf's tests that held
  the usual figure off now hold it right (`RevolvedSplineShellTests`). Swarf's own measure to 1e-10 stays, unneeded now.

### 59. A warning Kerf.Modeling gives under its own code keeps the kernel's code

- **What:** where Kerf.Modeling gives a warning raised inside one of its operations under the operation's own code
  (`Failures.TryWarned`: `Sweep` gives every one as `modeling.sweep-warning`), the kernel's code kept on it too: say a
  `Diagnostic.Cause` (or `Inner`) holding the code it was raised with.
- **Why:** Swarf words Kerf's warnings by code and named values, never by Kerf's sentences. Under `modeling.sweep-warning`
  a sweep that misses a section (`construction.sweep-misses-section`, decision 11801), an approximation kept past its
  tolerance (`geometry.conversion-inexact`) and a frame Kerf fell back on all arrive as one code. Swarf can tell a miss
  only by its three values together (`largest`, `tolerance`, `section`); a sweep Kerf couldn't measure against its
  sections carries `tolerance` alone, as an approximation Kerf couldn't bound does, so Swarf says it plainly, "Kerf warns
  about this sweep", with Kerf's words beneath, where it has words of its own for both.
- **Example:** `Operations.Sweep(sections, path, new SweepOptions { Multisection = true })` whose measure throws: today
  `modeling.sweep-warning` with `tolerance` = 1e-4 and no other trace of `construction.sweep-misses-section`; wanted the
  same, with the kernel's code beside it.
- *Raised 30 November 2026 (`kerf/offline-12`).*

### 57. `geometry.conversion-inexact` on a distance carries a bound in the model's units

- **What:** where a distance (or any result whose figures are lengths) meets `geometry.conversion-inexact`, a value giving
  how far, in the model's units, each shape was moved by the approximations kept, summed over them (say `moved`); or,
  at least, a marker saying when `largest` is in a curve's or surface's parameters rather than the model's units.
- **Why:** `largest` is the worst approximation by its ratio to its own tolerance, may be a parameter-space deviation
  (BSplineRestriction against its 2D tolerance, Geom2dConvert's offset curves), and the approximations of both shapes
  add, so Swarf can't take it off the least a distance proves. It therefore reads any such distance as proving nothing
  ("may even touch or overlap"), and says `largest` with no unit. With a bound in millimetres it could keep the least.
- **Example:** two boxes 0.2 apart whose distance passes a healing that keeps an offset curve 0.0005 past its tolerance:
  today `largest` 0.0005, unit unknown; wanted `moved` ≤ 0.0005 mm on one shape, so the least is at least 0.1995.
- *Raised 27 November 2026 (`kerf/offline-8`, round 3).*

### 54. `meshing.deflection-exceeded` says whether its `largest` is proved

- **What:** a value `bound-proven` on the warning, 1 where `largest` is a proved bound on every face's mesh and 0 where
  it is sampled (from a surface's curvature, as on an offset surface).
- **Why:** Swarf says the most a mesh is off only as "Kerf bounds it at about …", as it can't tell a proved bound from a
  sampled one. With the value it could say "no point is more than … off" where that is proved, and keep "about" for the
  rest.
- **Example:** a solid with an offset face meshed at 0.001 mm, whose warning carries `largest` from the curvature sample:
  `bound-proven` 0; a B-spline face proved by its pieces: 1.
- *Raised 27 November 2026 (`kerf/offline-8`, round 2).*

### 55. A tapered extrusion's own figures on success: its volume worked out from the outline, and its far end's area

- **What:** on a tapered `Extrude` that succeeds, the volume Kerf works out from the traced outline (the area at each
  distance, integrated) and the far end's area as values (or a small record beside the result), each face's apart.
- **Why:** Swarf's guard checks a taper's volume against the profile's own in the plane, and can't offset a letter
  there, so it warns `swarf.taper-unchecked` on most tapered text. Kerf's trace already has both figures. Swarf would
  compare its solid's volume with them, which still catches an assembly fault (a face left out, a hole not cut) that
  Kerf's checks of the sides don't.
- **Example:** Liberation Sans's A at 10 mm, `Extrude(a, 1, new ExtrudeOptions { Taper = 1 })`: built, 13.964 mm³;
  Swarf's guard says it couldn't check it.
- *Raised 27 November 2026 (`kerf/offline-8`, round 2).*

### 56. A kind on `geometry.conversion-inexact`

- **What:** a value (say `kind`) saying which approximation was kept: a fillet's corner filling, an offset curve's
  B-spline, a surface conversion, a swept surface, a STEP's writing.
- **Why:** Swarf words a fillet's or a chamfer's warning as its corner filling "such as" one, as it can't tell the
  filling from another approximation in the same operation. It would name the filling only where it is one.
- **Example:** a box with three edges meeting at a corner, filleted 2 mm together, where the filling is past its
  edges' tolerance: `kind` "corner-filling".
- *Raised 27 November 2026 (`kerf/offline-8`, round 2).*

### 53. `modeling.taper-corner-unmet` carries its corner's point

- **What:** the refusal's corner as values (`x`, `y`, `z`, the point in the model's coordinates that its words give), or
  the profile's vertex there as one of its shapes, beside `bound` and `face`.
- **Why:** Swarf reads Kerf's codes and named values, never its sentences, so it can name the face and how far along the
  sides part, but not which corner: a letter has many sharp corners beside a curve, and the maker has to find the one in
  Kerf's words, the detail. With the point Swarf would name the corner and mark it in the view, as it marks a fillet's
  edges.
- **Example:** Liberation Sans's 4 at 10 mm, `Extrude(four, 1, new ExtrudeOptions { Taper = 1 })`: refused at
  (0.690918, 2.58545, 0) of face 0's hole, `bound` 0.0586, `face` 0; the point is in the message only.
- *Raised 27 November 2026 (`kerf/offline-8`, adopting Kerf 0.10.0-offline.8).*

### 50. A text STL with a vertex line Kerf can't read is read in part, and called a success (a bug)

- **What:** `Stl.Read` of text STL fails (`exchange.malformed`, naming the line) where a `vertex` line holds a word that
  isn't a number (`abc`, `1,5`), as it fails for `1e999`.
- **Why:** Kerf 0.10.0's text reader (`RWStl/Reader.cs`, `ReadVertex` and `ReadAscii`) stops at such a line, keeps the
  triangles before it and reports success: two cubes in two `solid … endsolid` blocks with `abc` in the second block's
  first vertex read as the first cube alone, with nothing said; `abc` in a cube's fifth triangle as 4 of its 12, which
  Swarf could only call "not closed"; `vertex 10 1,5 0` as a wrong corner. Swarf reads every number of a text file
  itself before Kerf is given it (`MeshImport.TextNumber`), and drops that when Kerf refuses the line.
- **Example:** a cube's text STL with `vertex 10 20 0` written `vertex 10 1,5 0`: `Stl.Read(...).IsSuccess` is true.
- *Raised 24 November 2026 (the review of Kerf 0.10.0-offline.3's adoption).*

### 52. A closed spline's tapered loft depends on where its seam is (a bug)

- **What:** `Operations.Extrude(face, 4, new ExtrudeOptions { Taper = 10 })` of a face bounded by one closed B-spline to
  give the same loft, or near it, wherever the curve's seam (its start and end) lies. Today the same curve with two seams
  gives a loft 9.87 mm from the taper's sides (refused, `modeling.taper-inexact`, 82.707 mm³ where the taper holds
  1714.032) and one 0.00225 mm from them (warned, `modeling.taper-approximate`, 1713.978 mm³). The two edges are the same
  curve to 1.1e-14 mm, of the same area (457.0917 mm²) and length (82.5298 mm).
- **Why:** a maker can't see or choose a spline's seam; Swarf's Spline tool starts a closed spline at the middle of its
  closing leg, so its blob is refused where the same shape drawn another way is built. Refused is loud, so nothing is
  wrong, but a right taper is lost.
- **Example:** the closed cubic B-spline through, in order, (14.5, −5.5), (13, 1), (5, 7), (−2, 20), (−6, 8), (−8, −2),
  (−10, −8), (0, −16), (16, −12) and back to (14.5, −5.5): as Kerf's own sweep face of it (seam at (14.5, −5.5)), warned
  at 0.00225 mm; as Swarf's sketch face of it (seam at about (−1.628, 15.838)), refused at 9.87 mm. Both 10° in over 4 mm.
  Kerf's ruled-sides work (K3d) may make it go away.
- *Raised 25 November 2026 (the review of Kerf 0.10.0-offline.5's adoption).*

### 51. A STEP length unit converted from another with an empty name is said to be no unit

- **What:** a length unit `CONVERSION_BASED_UNIT('', #factor)` (an inch's factor, its name empty) in `FileUnits` (as
  `""`, or as the unit it converts to), and no `exchange.unit-missing` for the parts it serves.
- **Why:** Kerf converts the lengths by the factor, rightly, but `StepReader.FindUnits` drops the empty name, so
  `FileUnits` is empty and the warning says the lengths are read as millimetres; a caller that advised scaling by 25.4,
  as Swarf did, would make the part 25.4 times too large. Swarf reads the file's unit contexts where Kerf warns, until
  this is answered: Kerf's one warning can't tell a part with an unnamed unit from one with none, which the file must.
- **Example:** a 10 × 20 × 30 mm box written in inches, its `CONVERSION_BASED_UNIT('INCH'` made `CONVERSION_BASED_UNIT(''`:
  read at its true size, with `exchange.unit-missing` and no `FileUnits`.
- *Raised 24 November 2026 (the review of Kerf 0.10.0-offline.3's adoption).*

### 49. The units a STEP file declares, from `Importers.ImportStep`

- **What:** the length units Kerf's STEP reader found (`ModelNode.FileUnits`, decision 4704) on what
  `Importers.ImportStep` returns: on its root `ModelShape`, or beside it.
- **Why:** Swarf says the unit a STEP file was in ("in inches, converted to mm"), so a part 25.4 times wrong is plain.
  Kerf.Modeling's import drops `FileUnits`, so Swarf reads with the kernel's `Step.Read` and walks its `ModelNode` itself,
  placing each part as `Importers.ImportStep` does: the same Kerf, but code that should be Kerf's.
- **Example:** `Importers.ImportStep(stream).Value` of a box written in inches names `"INCH"` among its units.
- *Raised 24 November 2026 (Kerf 0.10.0-offline.3's adoption).*

### 14. Failures and warnings Swarf can explain without reading Kerf's sentences

*Answered on Kerf's `main`* (Kerf pull request 93, 20 November 2026): codes, shapes and limits as data, and the
throws above made failed results. *Taken, released by Kerf 0.11.0* (23 November 2026, Kerf 0.10.0-offline.1, request 15): Swarf reads
a capture scope's warnings with their codes (1), says a fillet's most that fits and a shell's thickest walls from
`Diagnostic.Values` (2, 4), draws the edges a failed fillet names (3), lets a draft's and a loft's failures through as
Kerf's codes (5, 6), and takes a failing selector step's number from Kerf (7), probing only where Kerf doesn't say.

- **What:** Swarf now keeps every error and warning as data (format-4.md, D17): a code, Swarf's own message and what to
  try, the shapes involved, and Kerf's words as the detail. It reads Kerf's codes and shapes, never its sentences. Where
  Kerf says something only in words, or throws without a code, Swarf has to say less. Seven gaps, each with where it is
  in Kerf's source (`main`, 20 November 2026):
  1. **A warning's code, from a capture scope.** `WarningScope.Raised` (`modeling/src/Kerf.Modeling/Topology/Warnings.cs`)
     is `internal`, so a caller of `Warnings.Capture()` gets `Messages` only: no code, no shapes. Swarf now captures
     around every operation and shows each as `swarf.kerf-warning`, "Kerf warns about this …", with Kerf's words. Asked:
     a public `IReadOnlyList<Diagnostic> Diagnostics` on `WarningScope`, each with its code (`modeling.no-history`,
     `modeling.sweep-warning`) and shapes, as `Warnings.Warn(Diagnostic)` already has them.
  2. **The most a fillet or chamfer can be, as a number.** `fillet.too-large` says "the most that fits is 10" only in
     its message (`Shape3DExtensions.TooLargeMessage`, `FilletFailureDetails` in
     `modeling/src/Kerf.Modeling/Topology/Shape3D.cs`; `Diagnostic` in
     `kernel/src/Kerf.Kernel.Foundation/Results/Diagnostic.cs` has no place for a value). Asked: the limit as data, a
     `double? Limit` on the diagnostic or a `FilletOperations.MostThatFits(Diagnostic)`, so Swarf can say "at most 10 mm"
     and an assistant can set it.
  3. **The edges of a fillet that fails for another reason.** Three fillets at a corner: the third fails with
     `modeling.fillet-failed`, "try a smaller radius, or MaxFillet …", and no diagnostic names an edge (`Shapes` is
     empty; `FilletFailureDetails` has the contours' edges only for the statuses it lists). Asked: the edges of each
     faulty contour in `Shapes`, as `fillet.too-large` does. Swarf falls back to the edges it gave.
  4. **A shell too thick for the solid.** `Offset` with openings hollowing a box 20 mm tall by 16 mm fails as
     `result.invalid`, "its volume is 24000 from 24000. The offset failed; another kind of join may work."
     (`Shape3D.cs`, the `Failures.Expected(ModelingDiagnostics.OffsetFailed, …)` near line 257), with no shapes. Asked: a
     code of its own (as `offset.too-large` is for a face passing its centre), the thickness that fits where it's known,
     and the faces that meet.
  5. **A draft of a face it can't take.** `DraftOrThrow` (`modeling/src/Kerf.Modeling/Operations/OperationsPart.cs`)
     throws `ArgumentException` "Draft not supported on face(s) with geometry: SPHERE", with no code and no face. Asked:
     a failed `Result` with `modeling.draft-failed` and the faces as `Shapes`, as a face the kernel can't draft has.
  6. **Loft sections that differ.** `Loft` (`OperationsPart.cs`, near line 287) throws `ArgumentException` "All sections
     must have the same number of inner wires". Asked: a failed `Result` with `construction.loft-sections-differ` and
     the sections.
  7. **A selector step that doesn't suit the shapes.** `GroupBy(ShapeKey.Radius)` over straight edges throws
     `InvalidOperationException` "Shape could not be reduced to a circle" from `Shape1DExtensions.Radius`
     (`modeling/src/Kerf.Modeling/Topology/Shape1D.cs`, line 80) through `Selector.Apply`. Asked: a code (such as
     `selector.not-applicable`) naming the step and the shapes it couldn't measure. Swarf finds the step itself by
     applying the steps one more at a time.
- **Why:** wrong must be loud, and a loud message is only useful if it says what to do. With codes, shapes and limits
  as data, Swarf's table (`Explain`) says each failure in the app's words, the view can draw the edge at fault, and an
  assistant can act ("make the radius at most 10 mm") without parsing English that Kerf may reword.
- **Example** (Kerf.Modeling 0.8.0):

  ```csharp
  var box = new Box(40, 30, 20);
  var r = Fillet(box, box.Edges(), 20);
  // r.Diagnostics: modeling.fillet-failed (no shapes), then fillet.too-large ×2 (12 edges each);
  // "the most that fits is 10" only in the words. Asked: 10 as a number.
  using var scope = Warnings.Capture();
  // … an operation that warns …
  scope.Messages;   // the words only: the codes are in the internal Raised
  ```
- *Raised 20 November 2026 (format 4, F8).*

### 13. A 3D joint solver for assemblies

- **What:** a solver that places the parts of an assembly from **joints**, as Kerf.Sketching places a sketch's
  entities from constraints (request 10). Each part is a rigid body with a `Location`; each joint links a frame on one
  part to a frame on another and leaves some freedom: rigid (none), revolute (turning about Z), slider (along Z),
  cylindrical (both), planar (in the XY plane and about Z), ball (any turn about the point), and later pin-slot. A joint
  may give a value for its freedom (an angle, a distance) and limits. One part is grounded. It returns each part's
  `Location`, and reports, by joint:
  - the degrees of freedom left, and which parts can still move, and how;
  - joints that are redundant (already implied) or conflicting (can't all hold), naming them;
  - a value outside its limits, failure to converge, and a closed loop that can be assembled two ways (flipped), as
    the sketch solver does.

  It's deterministic, starts from the parts where they are (so a mechanism moves to its nearest solution, not a
  mirror image), and fast enough to drag a joint's value: a few dozen parts and joints at interactive rates.
- **Why:** assemblies come soon after Swarf's 1.0, once one part is right (owner, 4 December 2026; they were to be
  0.3.0's big feature; [assemblies.md](assemblies.md)), with Fusion-style joints
  (owner, 19 November 2026). A chain of joints from the grounded part needs no solver: each joint places the next part
  directly, as build123d's `connect_to` does, and Swarf can do that with `Location` products alone. A **closed loop**
  can't be placed that way: a four-bar linkage, a scissor lift, a parallel gripper, a lid with two hinges and a stay,
  or a part held by two joints at once. Those are common in what makers build, and need the joints solved together.
  It's geometry, with the same needs for loud diagnostics and determinism as the sketch solver, and it should run
  wherever Kerf does (the browser too). Swarf keeps the graph, the joints' frames from picks (as selectors), the view,
  and dragging.
- **Example** (as proposed; the names are only a suggestion):

  ```csharp
  // A four-bar linkage in the XY plane: ground, crank (20 mm), coupler (50 mm), rocker (40 mm), pivots 45 mm apart.
  var bodies = new[] { "ground", "crank", "coupler", "rocker" };
  var joints = new[]
  {
      Joint.Revolute("ground", new Location(new Point3D(0, 0, 0)), "crank", new Location(), angle: 60),
      Joint.Revolute("crank", new Location(new Point3D(20, 0, 0)), "coupler", new Location()),
      Joint.Revolute("coupler", new Location(new Point3D(50, 0, 0)), "rocker", new Location(new Point3D(40, 0, 0))),
      Joint.Revolute("rocker", new Location(), "ground", new Location(new Point3D(45, 0, 0))),
  };
  Result<AssemblySolution> r = AssemblySolver.Solve(bodies, joints, ground: "ground", start: current);
  // r.Value.Locations["coupler"], …; DegreesOfFreedom 0 with the crank's angle given, 1 without it;
  // the crank's angle at 200° can't close the loop: a failure naming the four joints.
  ```

- *Raised 19 November 2026 (assemblies.md), for 0.3.0 (now soon after 1.0, owner, 4 December 2026). Swarf places
  trees of joints itself until it comes, and refuses
  loops, naming the joints.*

*Requests 15 to 26 were gathered on 21 November 2026 from the week's work (format 4's F11b and F12, the sketch tools,
editing a sketch in the view), each checked against Kerf's `main` that day so that none asks for what Kerf already has;
27 came with the made-by step (F14); 28 to 30 were gathered later on 21 November 2026 from the descriptions of the
branches merged on this machine (`fix/operations-after-the-soak`, `fix/sketch-loud-fixes`,
`view/the-model-behind-the-selected-node`), and have not yet been checked against Kerf's `main`, as the copy of Kerf
here is older than it: check them before sending. Each is short; the branch or convention named has the detail.*

### 15. A release of what Kerf's `main` has beyond 0.9.0

*Done, released by Kerf 0.11.0, first in 0.10.0-offline* (23 November 2026). While GitHub is unavailable, Kerf's `integration/offline`
(`main` at #97) is packed as 0.10.0-offline.1 into a folder on the owner's Mac, and Swarf builds on it (C5, for the
offline period only; what to undo is listed there). The published release is still wanted: Swarf moves to it when
GitHub is back. `CutHole` isn't taken yet (the hole construction is a lane of its own).

- **What:** a Kerf release carrying Kerf #93 to #97 (codes, shapes and limits as data; offsets that leave a face out
  fail; the offset options that did nothing gone; holes that take the part).
- **Why:** Swarf can't say a limit as a number, show Kerf's warnings by code (request 14), or drill a hole one way until
  then: a through hole drills both ways from its face, and Swarf warns of it (`swarf.hole-cuts-behind`).
- **Example:** Swarf's `BuiltIn.EvaluateHoles` would call `CutHole(target, at, radius)` (a through hole: no depth) in
  place of `MakeHole` and `Subtract` (F12's description lists the whole switch).

### 16. An export deflection in millimetres

*Answered, released by Kerf 0.11.0, first in 0.10.0-offline.3* (24 November 2026, K1a): the writers' `Tolerance` is a distance in the model's
units. Swarf meshes each body itself, at the document's tolerance in millimetres, to check the mesh before it is written,
and gives Kerf's writers the meshes; it passes the same tolerance and angle to the writers, which mesh nothing then.

- **What:** `StlExportOptions` and `ThreeMfExportOptions` take a linear deflection relative to the size of what is
  meshed; Swarf needs one that is a distance.
- **Why:** to meet a document's tolerance Swarf divides it by the shape's largest size, which holds but meshes small
  features far finer than asked: a Ø3 hole's rim on a 1 m part comes out at about 250 segments (D18).
- **Example:** `ExportStl(part, stream, StlExportOptions.Default with { LinearDeflection = 0.02, Relative = false })`,
  each facet then within 0.02 mm whatever the part's size.

### 17. Partly and wholly redundant told apart on `SketchIssue`

- **What:** a mark on a `sketching.redundant` issue (or the counts, "1 of its 2 equations") as data, not only in
  `Message`.
- **Why:** sketch mode adds a constraint that is partly redundant (it still takes a freedom away) and refuses one that
  is wholly so; today it tells them apart by counting freedoms before and after, as the words are Kerf's (C20).
- **Example:** Collinear on two lines joined end to end: "is partly redundant (1 of its 2 equations)", in words only.

### 18. Perpendicular from exactly parallel lines, and a conflict's message with a name missing

- **What:** Perpendicular between two lines drawn exactly parallel is a solve Kerf can't start (it can't tell which way
  to turn), and a conflict of one constraint alone reads "Where  hold, …", the list of the others empty.
- **Why:** a maker who draws two parallel lines and asks for them square meets a failure where any turn would do; and
  the message, which Swarf shows as Kerf's detail, has a hole in it.
- **Example:** `line a (0, 0) (30, 0)`, `line b (0, 10) (30, 10)`, then `perpendicular a b` (`SketchConstraintTests`
  draws `h` at a slant to avoid it); the message comes from `SketchDiagnostics`' conflict text when `rest` is empty.

### 19. Free motions in `SketchSolution`

- **What:** with `FreeEntities`, the directions a sketch can still move in together, not only each free coordinate.
- **Why:** "N free" draws an arrow for each free coordinate, so a point that can only slide along a slanted line shows
  both an x and a y arrow, and the bar has to say so (C20).
- **Example:** `point p` held `on` a line from (0, 0) to (10, 10): one degree of freedom, but `FreeEntities` names both
  of `p`'s coordinates; asked: the one direction, (0.707, 0.707).

### 20. Whether two edges meet smoothly

- **What:** an `edge.MeetsSmoothly(other)` test, or a tangent-chain selector step.
- **Why:** format 4's chain step (D5) needs it; Kerf 0.9.0 has none, so Swarf judges two edges smooth where they share
  an end and leave it in opposite directions to within 10⁻⁵ radian, a second rule beside Kerf's own.
- **Example:** a box's top edges after a 2 mm fillet of its vertical edges: the chain from one straight top edge runs
  round all eight (four lines, four arcs).

### 21. A chamfer and fillet recipe whose volume can't be confirmed

- **What:** one recipe of chamfers and fillets on a box makes a solid whose volume Kerf can't confirm
  (`measurement.unconfirmed`), returned as a success.
- **Why:** wrong must be loud: a solid whose volume can't be measured may be a bad solid shown as right.
- **Example:** *to be found again before this is sent:* the recipe was seen during the week's work and not recorded in
  Swarf's repository (roadmap, "Known and not yet fixed").

### 22. Which end of an edge is which, through every operation

- **What:** for an edge an operation made, which edge of its input it came from and which of that edge's ends is which,
  through every operation, those that record nothing (shell, thicken, sweep, a tapered extrude) too. Kerf's
  `ModelHistory` (Kerf #88) records what each sub-shape became, operation by operation; the ends, and following an edge
  from the primitive that made it, are what is asked.
- **Why:** a sketch held to a model edge's end names the ends by direction, so it can't tell a turn of 150° from 30° the
  other way, nor a half turn from none, and an edge's own way round (`IsForward`) is remade by a fillet or a hole cut
  elsewhere (F11b).
- **Example:** a bar 60 × 10, a peg on its left edge's lower end; the bar turned 180° about Z: the edge now leftmost is
  the other end of the bar, and the peg stays at (−30, −5), at another corner, with nothing to say so.

### 23. How loosely an ambiguous sketch is placed, as a number

- **What:** `sketching.ambiguous` to carry how loosely the positions are placed (the "within about 0.001265 mm" of its
  words) as a number, with the entities it concerns.
- **Why:** Swarf's following of model edges leaves out of its trust test what Kerf names loose, by the issue's ids, and
  could weigh it rightly with the number; it reads no meaning from Kerf's words.
- **Example:** a slot whose arcs' starts are held vertical over their centres, top and bottom horizontal: "… only within
  about 0.001265 mm", in words only.

### 24. How close the nearest other answer of a sketch is

*Answered, released by Kerf 0.11.0, first in 0.10.0-offline.19* (Kerf's decisions 12807 to 12810): `SketchSolveOptions.OtherAnswerWithin`,
opt-in, and the warning `sketching.other-answer-near`. *Swarf's side built* (4 December 2026, the owner's ruling: only
for sketches that follow model edges; C20's "as built (another answer near)"): asked within 0.01 mm of the answer
following ends on, never of a step or a drag frame, and said in Swarf's words. Long driven rows and rows along a line in
such a sketch are warned that another answer can't be ruled out, which is kept (the directing session, 4 December 2026);
a tighter proof is asked for as request 69.

*Before 1.0* (owner, 3 December 2026): built in Kerf.Sketching, so a sketch whose other answer lies close is said,
never quietly either. A Kerf lane from here (C5).

- **What:** with a solved sketch, the distance to its nearest other answer, or a warning where one lies within a stated
  distance (as `sketching.ambiguous` does now only within the solve's tolerance).
- **Why:** Swarf follows model edges step by step and can't tell apart two answers closer than 0.01 mm; a sketch whose
  answers are that close is quietly either, and only the solver knows where the other one is.
- **Example:** a hole of radius 3, 5.000001 mm from a model edge's start and 5 mm from the edge: its two answers are
  0.006 mm apart; with the plate turned under it, following may take either, and nothing says so.

### 25. A side for a distance that leaves zero

- **What:** a point held on a line by a driving distance of zero, then given a distance that isn't, keeps a side (the
  one it was drawn on, or one the caller names), or the solve says it chose one.
- **Why:** the solve starts on the line, so either side is as near, and Kerf takes one silently.
- **Example:** on a 60 × 40 plate's top, `point p (-30, 0)`, `on p left` replaced by `distance p left = 0 mm`, then the
  value set to 5 mm: p lands at (−35, 0), outside the plate, with nothing said.

### 26. Following fixed geometry step by step, as Kerf's own

- **What:** a solve that takes a sketch's reference geometry from one place to another along a path, each step started
  from a prediction, its length governed by the prediction's error, halving where a step fails or flips, with a bound.
- **Why:** it would serve every caller who projects a model that changes, and belongs with the solver, which knows its
  answers' signs and nearness better than a caller can.
- **Example:** Swarf's `SketchFollow.Follow` (`src/Kerf.Swarf.Core/Sketching/SketchFollow.cs`) is a working one: the
  hole held 10 mm from two edges of a plate grown tenfold, 24 solves.

### 27. What an operation made, followed through the operations after it

*Partly answered, released by Kerf 0.11.0, first in 0.10.0-offline.5* (25 November 2026; Kerf's K7b, its decisions 32710 to 32712). A shell, a
Thicken one way, a Sweep of a face and a tapered Extrude whose sides are drafted now keep a record, checked piece by
piece (a record that leaves a piece unnamed is dropped, so the answer is `modeling.no-history`, never a wrong list).
Still none: a Thicken both ways, a taper Kerf lofts, a sweep of a curve or of several sections. Swarf's made-by step
reads them as built (F14); who a shell's inner walls belong to waits on the owner's ruling.

- **What:** for a shape, what an earlier operation on its chain made, as the sub-shapes of this one that came from it:
  `ModelHistory` composed from the maker's record through each later record (modified carried on, generated asked
  for, removed dropped), with a way to say where the chain has an operation that records nothing. And records from the
  four that keep none today: a shell (`Offset` with openings), `Thicken`, `Sweep`, and a tapered `Extrude`. And three
  answers the record can't give now: a face merged from what was there and what an operation brought, told apart by
  how much of it is whose (a boss flush with a plate's corner "makes" the plate's two side faces there and its corner
  edge); what an operation made independent of the order of a Boolean's operands (Join(plate, boss) gives the boss's
  faces, Join(boss, plate) the plate's); and a Mirror made as a new solid recorded as a copy made, not as the faces it
  was given rebuilt, so its faces can be called its own.
- **Why:** Swarf's made-by step (format 4's D5; F14, 21 November 2026) answers only of the maker's own result, from
  `Select.Last`. A fillet or a cut after the maker rebuilds its faces, and nothing in Kerf 0.9.0 says which faces of the
  result were the maker's, so `edges(@rounded: .MadeBy(@boss))` is an error. Composing the records in Swarf would be a
  second answer the C# export couldn't give in Kerf's own words, and would have to guess at every step that keeps none.
- **Example:** a 60 × 40 × 10 plate; a 20 × 10 boss extruded 8 mm onto its top, joined (`boss`, whose `Select.Last` is
  its four walls and its top); its top edges filleted 1 mm (`rounded`). Asked: of `rounded`'s faces, those that came
  from what `boss` made: the four walls and the top, trimmed (and, by a choice the caller makes, the four fillet faces
  generated from the boss's edges).

### 28. The fewest constraints that can't hold together, by id, and one finding whatever the drawing

- **What:** when a solve doesn't converge and Kerf has found the fewest constraints it can't meet together, their ids
  apart from those still unmet (a `Suspects` list on the `SketchIssue`, or an issue of its own); today they are
  appended to the `sketching.not-converged` issue's ids, after every constraint still more than 10⁻⁷ mm from holding,
  and only the words tell them apart. And, where those few include dimensions that can't all be true (two tangent arcs
  of radius r across a gap narrower than 2r), the finding certified as `sketching.conflicting` where it can be.
- **Why:** Swarf would then name the values that can't both hold ("height and radius can't both be true: the corners
  don't fit"), as a newcomer needs. Today the same impossible sizes give two different findings by how the sketch was
  drawn: the starter gives `sketching.not-converged` with 31 constraints named; the tutorial's copy gives
  `sketching.unsatisfied`, "touches on the other side of the line from the one drawn".
- **Example:** Swarf's rounded-rectangle starter, 14 × 5 with a 3 mm corner radius (`Starters.RoundedRectangle(14, 5,
  3)`: four lines, four arcs, tangents and coincidences, `width = 14 mm`, `height = 5 mm`, `radius corner1 = 3 mm`).
  The fewest set is `coincident1` to `coincident4`, `equal1`, `height`, `horizontal1`, `horizontal2`, `radius`,
  `tangent2`, `tangent3` and `width`, and it is only in the message.
  `LoudResultsTests.A_rounded_rectangle_whose_corners_cant_fit_is_the_sketchs_error` pins what Kerf reports today.

### 29. Where a sketch's profile curves cross away from their ends

- **What:** `ConstrainedSketch` or `SketchSolution` to report where its profile's curves cross at a point that is an
  end of neither: the pairs and the points.
- **Why:** Swarf warns of such crossings (`swarf.sketch-curves-cross`, C20), as `MakeRegions` then splits the faces
  there, and works them out itself (`Crossings`). Were it Kerf's, the C# export and Swarf would agree by construction.
  Not needed: `MakeRegions` already finds the crossings; this would only help.
- **Example:** a # of four lines, `a` and `b` across, `c` and `d` up: `solution.Crossings(["a", "b", "c", "d"])` →
  `[("a", "c", (0, 0)), …]`, four crossings.

### 30. Which solid of a new result became which

- **What:** for a result of several solids, which solid of the result before an edit each one came from (or that it is
  new), carried through the operations as `ModelHistory` carries faces and edges.
- **Why:** Swarf's view gives each body its own colour and an eye to hide it (C17), and knows a body again across an
  edit only by its fingerprint (volume, bounds, centre, counts, inertia). A body that only moved matches none, so it
  is taken for another body: a hidden one is shown again, and its colour may change. A guess would hide the wrong body.
- **Example:** a 10 mm box patterned along X, a count of 3 and a step of 20 mm, gives one result of three solids apart;
  the second is hidden in the view; the step changed to 25 mm moves it: it comes back, said, as nothing in the new
  result says which solid it is.

### 31. A taper of faces whose sides are free-form curves

*Answered, released by Kerf 0.11.0, first in 0.10.0-offline.5* (25 November 2026; Kerf's K3c, its decisions 3206 and 3207). Kerf measures a
lofted taper on its sides: within its tolerance it is built; within `ExtrudeOptions.TaperDeviationLimit` it is built
with `modeling.taper-approximate`, saying how far it strays; past it, or past a 0.1% volume error, it fails with
`modeling.taper-inexact`, carrying the whole solid and true figures. Swarf passes Kerf's default limit (0.05 mm,
`FeatureDepth.TaperLimit`), says the warning's figures in its own words, and its refusal Kerf's figures; its own volume
guard allows what Kerf's measured distance allows, so it never refuses what Kerf measured and accepted. The letters O,
o and 0 and the smooth splines below are built with the warning; t, f, P and the half disc stay refused. What follows
is the history.

- **What:** `Operations.Extrude(faces, amount, new ExtrudeOptions { Taper = t })` to taper a face whose outline holds
  B-spline or Bézier edges, as a font's letters do. Kerf 0.9.0 drafts sides that are planes, cylinders and cones, and
  otherwise lofts each outline to an offset copy (`Offset2D` with `Kind.Intersection`); for many letters that offset or
  that loft fails, at any taper, and Kerf throws "Tapered extrusion of 1 degrees over 1 could not be built. The taper
  may collapse the profile", which isn't why. A failed `Result` with a code saying the outline couldn't be offset would
  do, if the taper itself can't be had.
- **Why:** a maker tapering embossed text for a mould is a likely use. Swarf now says which faces can't be tapered
  (`swarf.taper-not-built`), counting them from the left, and advises only a straight extrusion.
- **Example:** `MakeText("A", 10)` (Liberation Sans): its one face, tapered 1° over 1 mm, throws; so do B, G, M, N, Q,
  R, S and W leaning in, and A, C, G, J, M, Q, S and W leaning out 0.1°. "Hi" tapers. Straight, the alphabet extrudes
  (382.8528 mm³).
- **And where the loft succeeds, a free-form side trimmed at a corner is lofted inexactly: a valid solid of the wrong
  volume** (found by the review of Swarf's ellipses and splines, 22 November 2026). Smallest example: a cubic B-spline
  arch, control points (0, 0), (10, 20), (30, 20), (40, 0), closed by the line back to (0, 0), tapered 20° over 4 mm:
  Kerf builds a valid 1421.579 mm³ where the outline drawn in with sharp corners, integrated along the length, holds
  1422.513 (Simpson over 80 slices of an offset worked independently of Kerf). The error grows with the cube of the
  length (−0.014 at 1 mm, −0.114 at 2 mm, −0.93 at 4 mm) and with the taper (−0.05 at 5° over 4 mm). Where no curve
  meets a corner the loft is often exact (an ellipse at 5°, 10° and 15°, the Spline tool's round closed spline, the letter
  O), **but not always** (*corrected*, 22 November 2026): a stretched smooth closed spline, control points (±20, ±5),
  10° over 4 mm, is a little out (Kerf 928.877 mm³ against Steiner's 928.893, −1.7e-5), and a smooth eight-point blob is
  badly wrong. **The smallest such example:** a closed cubic B-spline whose control points are, in order, (14.5, −5.5),
  (13, 1), (5, 7), (−2, 20), (−6, 8), (−8, −2), (−10, −8), (0, −16), (16, −12) and (14.5, −5.5) (starting and ending
  halfway between the last and first of the eight points, so it closes smoothly), tapered 10° in over 4 mm: Kerf
  builds a valid solid of 82.707 mm³, where the outline drawn in, integrated along the length, holds 1714.033 (any
  region drawn in by d keeps at least A − P·d of its area, A and P measured on the curve itself, which bounds the true
  figure from below far above Kerf's). The letter D, whose curves meet its upright's lines smoothly, is out too
  (16.71 against 16.709 at 1° over 1 mm). Swarf
  now checks every taper's volume wherever the outline can be offset and refuses such a one (`swarf.taper-closes`:
  where a curve meets another side at a corner, saying the loft is inexact there and that rounding the corner removes
  the cause; elsewhere, that Kerf's loft of the profile isn't exact here, and that a smaller taper, a shorter Distance
  or a straight extrusion helps), so "D" tapered 1° over 1 mm, accepted before, is refused.

### 32. A taper past where the outline changes shape is a solid that crosses itself, called valid (a bug)

- **What:** `Operations.Extrude(face, amount, new ExtrudeOptions { Taper = t })` past the point where the profile's
  outline, moved in or out by amount × tan t, loses a side or closes a gap: Kerf's draft carries each side on straight,
  and returns a solid that crosses itself as valid, the right length, with no warning. That breaks Kerf's own rule that
  wrong is loud. Wanted: either a true taper past such a point (the roof the outline makes), or a failed `Result` saying
  where the outline changes shape, and how far along.
- **Why:** Swarf now refuses a taper past that point itself (C22's notes), offsetting the outline in the plane and
  checking the built solid's volume against the offset area's integral; with either from Kerf, it could stop guessing.
- **Example (the smallest):** a 20 × 10 rectangle with its top corners cut off at 45°, leaving a 2 mm top and two 1 mm
  sides (area 119), tapered +45°. The 1 mm sides vanish 0.71 mm along. Over 2 mm Kerf gives 149.5634 mm³, valid, where
  the profile's sides carried straight on give 150.18 and the true roof 150.2806. Another: a 20 × 20 square with a slot
  2 wide and 10 deep in from its side, −45°: the slot's walls meet 1 mm along; over 1.5 mm Kerf gives a valid solid
  short of the true 683.5 mm³.
- **A second example, before the shape changes at all:** a "peanut", two discs of radius 3 with centres 5 apart, joined,
  leaning in 45°: its neck closes 1.66 mm along, but Kerf can't build the taper already at 1.5 mm (it throws), so Swarf
  can only say Kerf couldn't build it, with no figure to give.
- **A third, with no change of shape at all:** the upper half of a disc of radius 10, leaning out 60° over 5.5 mm, keeps
  its shape, and Kerf returns a valid solid of 2752.842 mm³ where its sides carried straight on hold 2781.635; over 8 mm
  it is right (5845.589). Swarf refuses it by the volume, saying it is Kerf's fault at that length.

### 34. Revolving a free-form side that touches the axis

- **What:** `Operations.Revolve(sketch, axis, angle)` of a face whose edge touching the axis is an ellipse or a B-spline
  (not crossing it), as it revolves a circle touching it.
- **Why:** Kerf 0.9.0 fails, `construction.sweep-failed`, with no reason, where a circle touching the axis revolves (a
  horn torus). Swarf refuses it in its own words (`swarf.axis-touched-by-curve`) and advises a hair off the axis, but a
  maker drawing a lens or a nose cone to the axis would expect it to turn.
- **Example:** an ellipse, centre (5, 0), major radius 5 along X, minor 3, revolved 360° about Y: fails. The same 0.01 mm
  further from the axis revolves (2π · 5.01 · π · 15 = 1483.4 mm³), and a circle of radius 5 at (5, 0) revolves (2467.40).

### 33. A point held on a spline at a given parameter

- **What:** `On(id, point, spline, parameter)`: the point held on the spline at that value of its parameter, the two rows
  C(t) − P with t a number given (and drivable, as a dimension's value is), not one more unknown; or, which comes to the
  same, a spline through fit points. Today `On(point, spline)` gives the point a parameter of its own that the solve is
  free to move (equations.md, "A point on a spline").
- **Why:** makers expect a spline to pass through the points they click (every rival's default spline does), each point
  staying where it was put on the curve. With a point that slides along the spline, the curve between the points is free
  (a spline through four points has the freedoms of its control points, not of its four points) and a point's place on
  it drifts in a drag; a fit worked out once in Swarf stops being one at the first drag. So Swarf's Spline tool draws a
  spline steered by its control points (C20, 22 November 2026), which is honest but not what most makers expect. With the
  parameter given, Swarf holds each clicked point at a knot (t = 0, 1, …, s), the spline's control points one more than
  its points at each end, and the end legs as handles: a through-points spline held by ordinary constraints, its points
  dimensioned and dragged like any other, its end tangents held by Tangent as now.
- **Example:** a cubic of five control points (two spans: knots 0, 0, 0, 0, 1, 2, 2, 2, 2) with three points held at
  t = 0, 1 and 2, and its first and last legs fixed: six freedoms of the points, none of the curve, so
  `IsFullyConstrained` once the points are fixed, where today, with `On`, the same sketch has three freedoms left (each
  point's parameter) and the middle point can slide along the curve.

### 35. Making the regions of many overlapping curves quickly

- **What:** `Operations.MakeRegions(curves)` faster where many closed curves overlap, so a sketch of a hundred
  overlapping ellipses makes its faces in tens of milliseconds, not hundreds.
- **Why:** a sketch's value is its faces (C20), so Swarf asks for them on every evaluation of a sketch, and sketch mode
  waits on that evaluation. Measured on the owner's Mac (Kerf 0.9.0, Release, warm, 22 November 2026): of the 600 ms
  a sketch of 100 overlapping ellipses takes to evaluate, the solve is about 4 ms and Swarf's warning of curves that
  cross about 8 ms; `MakeRegions` is 540 to 680 ms. Opening such a sketch does one evaluation (570 ms) and draws its
  view in 6 ms, so nothing of Swarf's is done twice; cold, the first `MakeRegions` takes 0.8 to 2.1 s, which is most of
  the 2 to 3 s a maker waits. It grows with the faces made, about half a millisecond each: 150 ms for 25 ellipses (253
  faces), 385 ms for 50 (543), 680 ms for 100 (1123).
- **Example:** ellipse *i* of 100 (i from 0), centre (3i, i mod 5), major axis's end (3i + 10, i mod 5), minor radius 4,
  each a closed `Kerf.Sketching` ellipse edge; `MakeRegions` of the 100 edges gives 1123 faces in about 0.6 s.
### 36. An entity held as a moved, turned or offset image of another, in the solve

*Answered, released by Kerf 0.11.0, first in 0.10.0-offline.19* (Kerf's decisions 12801 to 12806): `Translated`, `Rotated` and `Offset`, with
`SketchOffsetEnds`. *Swarf's side built* (4 December 2026, `feat/sketch-copies-in-the-solve`, draft 38; C20's "as built
(copies in the solve)"): every pattern's and offset's copy is an entity held by these in one solve, a line pattern's
spacing may be driven, and `swarf.copy-held-to-its-source` and `swarf.copies-not-settled` are retired.

*Before 1.0* (owner, 3 December 2026): built in Kerf.Sketching, and Swarf's pattern and offset copies take part
in the solve before the format is frozen. A Kerf lane from here (C5), then Swarf's side.

- **What:** constraints that hold one entity as an exact image of another under a transform the sketch knows:
  `Translated(id, copy, original, step, k)` (each point of `copy` is the same point of `original` moved by k times the
  vector of a line `step`, or of a length and an angle that are dimensions), `Rotated(id, copy, original, centre, angle, k)`
  (turned k times `angle` about a point), and `Offset(id, copy, original, distance)` (a line parallel at the distance, an
  arc or circle concentric at its radius plus or minus the distance), each taking exactly the copy's freedoms, so a copy
  adds none, and each counted, judged redundant and reported as any constraint is.
- **Why:** Swarf's sketch patterns and offsets (C20, 22 November 2026) are worked out after the solve and given to a
  second solve as reference geometry, so a copy is fixed while it solves: what is held to a copy follows it, but a
  dimension on a copy can't drive the spacing or move the original, and a sketch where something held to a copy also
  holds the original is solved by turns (up to 12, then `swarf.copies-not-settled`), its count of freedoms Kerf's for the
  last turn. Writing copies with today's constraints (construction lines Parallel and Equal to a step, double mirrors for
  a turn) was worked through and set aside: an offset of a closed run of tangent curves can't be written without one row
  that is redundant or singular at the answer (the loop's distance is implied twice), and the helpers multiply the solve.
  With these, a copy is an unknown like any other, held exactly, and dragging or dimensioning a copy changes the spacing
  or moves the original as the maker expects.
- **Example:** a circle `hole` free (three freedoms) and `Translated("t1", "copy", "hole", "step", 2)` with a line `step`
  of length 10 along X: the sketch keeps three freedoms; `Distance("d", "copy.center", "edge", 5)` then fixes hole's centre
  in x at 25 mm less than the edge's x, solved in one go.
- **What it would make solvable that Swarf now refuses** (`swarf.copy-held-to-its-source`, after the review of 22
  November 2026, where the copies were fixed and the counts of what is free came out wrong): a hole on a fixed line, its x
  free (one freedom), copied once 10 apart, with `distance hole.center copy.center = 10`: always true, so one freedom
  still, where a fixed copy pinned the hole and the sketch said none; and the same hole at x = 5 copied 10 and 20 apart,
  copy 2 held `on` a fixed line at x = 25: no freedom, x = 5 the one answer, where a fixed copy left one freedom and a
  redundancy. The everyday case: a row of holes placed by dimensioning its last copy from the plate's far edge while the
  first is dimensioned from the near one.

### 37. Readers for SVG, DXF and 3MF

- **What:** `Importers.ImportSvg(Stream, …)` and `Importers.ImportDxf(Stream, …)` giving a `Sketch` (or its curves) at
  true size, each curve the kind it is, with what was left out in the `Result`'s diagnostics; and
  `Importers.Import3mf(Stream, …)` giving its meshes and their names, as `ImportGltf` does. Kerf 0.9.0 writes all three
  (`ExportSvg`, `ExportDxf`, `RW3mf`'s `TreeWriter`) and reads none (checked against the 0.9.0 sources: `RW3mf` has only
  a writer, and there is no SVG or DXF reader anywhere).
- **Why:** makers bring a logo as SVG, a laser file as DXF and a printable part as 3MF. Swarf has written its own small
  readers for SVG and DXF (`Kerf.Swarf.Core.Imports`: `SvgReader`, `SvgPath`, `DxfReader`, with their tests, which could
  move down as they are), and reads no 3MF yet. In Kerf they would sit beside the writers, with the same limits for
  hostile data as `ImportLimits`.
- **Example:** `Importers.ImportDxf(File.OpenRead("plate.dxf")).Value.Area` is 800 mm² for a 40 × 20 mm plate written in
  inches with `$INSUNITS` 1; an SVG of a `<rect width="96" height="96"/>` with no size gives 25.4 × 25.4 mm.
- *Changed 23 November 2026:* Swarf reads 3MF itself now (`ThreeMfReader`, conventions.md C28), so Kerf's reader is
  wanted only to move it down, as the SVG and DXF readers could; making Kerf's face of its triangles is request 48.
- *Raised 22 November 2026 (phase 3, Import).*

### 38. Booleans and measuring with a mesh

*Answered, released by Kerf 0.11.0, first in 0.10.0-offline.19* (Kerf's decisions 3800 to 3809): a closed mesh takes part in Booleans as its
solid, checked exactly, `Operations.MeshToSolid` and `MakeMeshSolids`, and a mesh measured by its triangles. *Taken 4
December 2026* (`feat/meshes-in-booleans`, C28 as the owner ruled that day): a closed mesh is a Cut's, Join's or
Intersect's input, a Result's target, a pattern's or mirror's shape and a Hole's target as its solid, made by
`MakeMeshSolids` where it is given and kept for its triangles; every `mesh.*` code is said in Swarf's words naming the
mesh, its node and its file; Mesh to solid, STEP export and the exported C# use the same conversion, and Swarf's own
sewing and 20,000-triangle limit are gone; a mesh's volume is Kerf's measure, what it turned round said beside it.

*Before 1.0* (owner, 3 December 2026): an STL is cut, joined and measured as a solid is, not only a reference to
work against. Built as a Kerf lane from here (C5).

- **What:** a way to cut, join or intersect a solid with a closed mesh (a face of triangles with no surface, as
  `ImportStl` gives), or a fast, exact conversion of a closed mesh to a solid that merges coplanar triangles as it builds
  (OCCT's `StlAPI_Reader` with sewing, or `BRepBuilderAPI_MakePolygon` faces sewn and unified), and `Area`, `Volume` and
  `Bounds` that read a triangulation-only face's triangles.
- **Why:** Swarf's Mesh to solid makes a face a triangle and sews them, which is slow past about 20,000 triangles, so a
  printable STL from a model site (often 100,000 to a million triangles) stays a mesh that can be shown, placed and
  measured by Swarf's own arithmetic, but never cut. A maker repairing a broken part wants to cut a hole in its STL.
- **Example:** `ImportStl(box.stl).Value.Volume` is 6000 mm³ for a closed 10 × 20 × 30 mm box of 12 triangles;
  `Cut(ImportStl(box.stl).Value, Cylinder(2, 100))` succeeds, or fails saying the mesh isn't closed.
- *Raised 22 November 2026 (phase 3, Import).*

### 39. A binary STL of 10,800 triangles reads as none (a bug)

*Answered, released by Kerf 0.11.0, first in 0.10.0-offline.3* (24 November 2026; K1a, first packed in offline.2). Swarf's workaround is gone:
`MeshImport` gives Kerf the file once, and says Kerf's `exchange.not-finite` and `exchange.out-of-range` in its own words
(`swarf.import-stl-not-finite`, naming the triangle); its retry through text is deleted, and
`swarf.import-stl-kerf-refused` with it. Its reading of a text file's numbers stays until request 50 is answered.

- **What:** `Importers.ImportStl` fails with "The STL data holds no triangles, or is larger than the limits" for a sound
  binary STL of 10,800 triangles (a 30 × 30 grid on each face of a cube: 84 + 50 × 10,800 = 540,084 bytes, an 80-byte
  header of zeros or of text not beginning "solid"), and the same for 196,608 and 199,692, where 11,532, 202,800 and
  1,009,200 triangles of the same kind read (in 0.05, 0.2 and 0.4 s). Found by Swarf's import cost test
  (`ImportCostTests`); no pattern found in the counts.
- **Why:** Swarf gives Kerf such a file again as text STL, every number written to read back as the same float
  (`MeshImport.AsText`), which Kerf reads; that costs a text copy (about three times the file) and should go once Kerf
  reads the binary. If the text is refused too, Swarf says the file looks sound and Kerf read nothing
  (`swarf.import-stl-kerf-refused`).
- **Example:** the grid above, written as binary STL, then `Importers.ImportStl(stream).IsSuccess` is false.
- *Raised 22 November 2026 (phase 3, Import).*

### 40. A STEP written "in inches" holds the shape's millimetres labelled as inches

*Answered, released by Kerf 0.11.0, first in 0.10.0-offline.3* (24 November 2026; K1a, first packed in offline.2). Swarf's own reading of a
STEP file's units (`StepImport.UnitOf`) is gone: Kerf's reader names the units it met (`ModelNode.FileUnits`) and warns
of a part with none (`exchange.unit-missing`) or of several (`exchange.units-mixed`), which Swarf says in its words.
Swarf reads through Kerf's `Step.Read` to have the units (request 49).

- **What:** `Exporters3D.ExportStep(shape, stream, StepExportOptions.Default with { Unit = Unit.Inch })` writes the
  shape's coordinates unchanged (a 10 mm box's 10) with an inch unit declared, so the file is of a 10-inch box. Either
  the coordinates should be converted (10 mm written as 0.3937 in), or the option's summary should say it only labels
  them (build123d's `export_step(unit=…)` converts).
- **Why:** found while testing that an inch STEP imports at its true size: Swarf reads such a file truly (as 254 mm), and
  a maker exporting in inches from Kerf would send a supplier a part 25.4 times too large.
- *Raised 22 November 2026 (phase 3, Import).*

### 41. A wire and a face of many edges in near-linear time, and a way to stop them

- **What:** `Wire.Make(edges)` of edges already in order, end to end, in about linear time (today `BRepBuilderAPI_MakeWire`
  given the list: 1,000 lines round a circle 0.2 s, 4,000 1 s, 10,000 12 s, 20,000 75 s); `Face.Make(wire)` of a polygon
  in better than its present n^1.5 (4,000 lines 0.7 s, 10,000 2.6 s, 20,000 8.8 s); and either honouring the ambient
  `Kerf.Cancellation` token while they run.
- **Why:** a laser file's outline of many short lines is ordinary data. Swarf builds such a loop as `Wire.MakePolygon`
  (linear: 20,000 points in 43 ms) and refuses an outline past 6,000 lines, or 3,000 pieces with curves among them, in
  words (`swarf.import-drawing-outline-too-large`), because the calls can't be stopped once begun.
- **Example:** 20,000 `Edge.MakeLine` round a circle of radius 50, in order; `Wire.Make` then `Face.Make` take 84 s.
- *Raised 22 November 2026 (phase 3, Import review).*

### 42. Frames along a wire at given lengths, rotation-minimising, with its corners said

- **What:** `IReadOnlyList<Location> FramesAt(this Wire path, IEnumerable<double> lengths, FrameMethod method)` where
  each length is measured along the wire's true length from its start (as `PositionAt(s, PositionMode.Length)` is), and
  `FrameMethod.RotationMinimising` gives the frame a sweep's profile keeps, stated to be exact on a wire in one plane (its
  binormal constant) and within a stated tolerance otherwise; with `IReadOnlyList<(double Length, Point3D At, double
  Angle)> Corners(this Wire path, double angleTolerance)`, where its tangent jumps, so a caller can refuse rather than
  turn by half a corner.
- **Why:** Swarf's Pattern along a path (22 November 2026) turns copies with the path by such frames. `LocationAt(…,
  FrameMethod.Corrected)` measures a wire by its composite curve's parameter, not its length, and doesn't say what it
  does at a corner, so Swarf carries its own frame along 512 samples by the double reflection method (`AlongAPath.Places`,
  written into exported C# as it is), and finds corners itself from each edge's end tangents. With this, the pattern
  would ask Kerf, and a sweep and a pattern along one path would turn alike by construction.
- **Example:** a wire of a 20 mm line along X then a quarter arc of radius 10 turning left: `FramesAt([0, 20 + 5π], …)`
  gives frames whose Z is +X and then +Y, the second turned exactly 90° about +Z from the first; `Corners(1e-4)` gives
  none. The outline of a 20 mm square gives four corners, each 90°, at lengths 0, 20, 40 and 60 as the wire runs.

### 43. A point a hundredth of a millimetre into a cut thread's groove is said to be in the solid (a bug)

*Answered, released by Kerf 0.11.0, first in 0.10.0-offline.3* (24 November 2026, K2): Kerf proves a line's crossings with B-spline faces, and
where it can't decide a point says so (`Containment.Unknown`; `IsInside` throws `modeling.classification-unknown`; an
operation fails with `measurement.classification-unknown`). Swarf never reads an undecided point as outside: its own
`IsInside` calls go through `Checks.Decided` (`swarf.point-undecided`, in the graph and the exported code alike), Kerf's
failures are said by `Explain`, and Check fit and the print checks say such a pair or pocket as not checked.

- **What:** `IsInside` (`ClassifyPoint`) right to its tolerance on a solid whose faces are ruled B-spline surfaces after
  a cut. Today a point 0.016 mm inside a threaded hole's groove, where `DistanceTo` the solid says it is 0.01 mm from
  the surface and outside it, is classified In.
- **Why:** Swarf measures every thread it cuts (wrong must be loud), and first did so by asking whether points either
  side of each diameter were in the part; this misclassification made sound threads fail the check at a quarter turn
  round. Swarf now measures by distance from the surface, which is exact (1e-12), so nothing waits on this; but any
  caller testing points near such a face is misled, Swarf's hole shoulder checks among them.
- **Example:** a 20 × 20 × 8 box (top at z = 0) less an M5 screw solid of ruled faces between one-turn helices and a
  core cylinder (Swarf's `Threads.HoleTool(5, 0.8, 0.2, 8, true, null, false)`): at (0, 2.59, −3.84),
  `IsInside` is true and `DistanceTo` 0.01; at (0, 2.59, −3.83), false and 0.01.
- **And Kerf's own Boolean checks are misled by it** (found 23 November 2026): a tapped plate and a bolt that pass each
  other with a gap (each 0.2 mm off the standard) are refused by `Common` ("its result is wrong: it's empty, but the point
  (0.98014824, 2.3675831, −4.7349581) and others are inside both inputs") and by `Subtract`, though that point, 2.56 mm
  from the axis, is in the hole's groove, outside the bolt (major radius 2.4). The smallest case: a 20 × 20 × 5 box (top at
  0) tapped M5 through at the origin with a lead-in (`Threads.Tapped(box, [new Location()], "M5", 5, 0.8, 0.2, true, 0,
  null, false, true, [])`), and a cylinder Ø5 from z = −9 to 4 threaded M5 with its chamfer (`Threads.Threaded(rod, its
  round face, "M5", 5, 0.8, 0.2, null, false, true, [])`); then `tapped.Common(bolt)`. Without the chamfers, or with no
  allowance, it gives the empty solid, rightly.
- *Raised 22 November 2026 (phase 3, threads).*

### 44. A cone and a helical solid cut in one go give an invalid result (a bug)

*Answered, released by Kerf 0.11.0, first in 0.10.0-offline.5* (25 November 2026; Kerf's K5, its decisions 9601 to 9603). Kerf cuts a thread
by several tools right, or fails with `result.invalid`. Swarf's workarounds are gone: a threaded hole's screw, core,
bore and lead-in cone are cut in one cut, never tried again with another inner wall or the screws first, and a bolt's
thread isn't tried again with its outer wall moved; a sleeve's volume check counts the cone (`Threads.LeadInTakes`).
What follows is the history.

- **What:** `Subtract` of a list holding a cone and a helical solid that overlap (a thread's lead-in chamfer and the
  thread), valid, or a failure that says why. Today the result fails Kerf's own check, "Unorientable shape", at M3 in
  every cone tried (half-angles 30°, 45° and 60°, tips at three radii); cutting the thread first and then the cone works.
- **Why:** Swarf cuts the chamfer by a second cut, which costs a second Boolean of a threaded part.
- **Example:** a 20 × 20 × 8 box less `[screw, core, cone]` with the screw M3 × 0.5, allowance 0.2 (`Threads.HoleTool(3,
  0.5, 0.2, 8, true, null, false)`) and the cone `new Cone(0.83, 2.225, 1.39)` from z = −0.89.
- *Raised 22 November 2026 (phase 3, threads).*

### 45. A long helical face meets a cylinder in time near its length

- **What:** the intersection of a helicoidal face many turns long with a cylinder (or a plane) in time about linear in
  its turns. Today a ridge swept or ruled along a 31-turn helix, cut with a cylinder its root meets, takes 51 s (M10 ×
  40); the same ridge in pieces of three turns, 4.7 s; of one turn, 6 s.
- **Why:** a thread is the obvious construction: a ridge swept along a helix and a tap-drill core. Swarf builds its
  threads another way (one solid sewn turn by turn, whose long faces meet nothing but the part's own faces near the
  hole's ends), so it doesn't wait on this; but anyone building a thread the obvious way meets it.
- **Example:** Kerf's `Sweep` of the M10 truncated profile (Frenet) along `new Helix(1.5, 46, 5.1)`, then a 30 × 30 ×
  40 box less the swept ridge and a cylinder of radius 4.29.
- *Raised 22 November 2026 (phase 3, threads).*

### 47. Faces either side of an edge give its points apart, once a solid with placed faces is turned (a bug)

*Answered, released by Kerf 0.11.0, first in 0.10.0-offline.3* (24 November 2026; K1a, first packed in offline.2). Swarf's weld is gone:
`SolidMesh` reads Kerf's shared points (`ShapeMesh.Points`, `NodePoints`) and Kerf's writers write the meshes
(`MeshFiles` is deleted). What follows is the history.

- **What:** a `ShapeMesh`'s points along an edge should be the same numbers in both faces' nodes, as they are the same
  points. Kerf 0.9.0 works each face's nodes out through that face's own placement (its `EnginePlacement`: the solid's
  placement composed with the face's own, from a part moved before a Boolean), and the composite's `Transform3D` is
  multiplied out once per composition, so two faces with different placements of their own, under a placement that
  turns, round the same point apart by about 1e-15 mm. Away from zero, single precision hides it nearly always; on a
  coordinate that is zero (a face on a plane through the origin, turned a quarter or a half: cos 90° is 6e-17), it keeps
  1.1e-15 and 1.8e-15 apart, so a mesh read by its stored points (an STL, a 3MF, a slicer, any weld) is open along those
  edges. It isn't a T-junction: the nodes are all there, each a hair apart. *Rewritten 23 November 2026 from measurement*:
  the first report said T-junctions, and that one `Moved(location)` of the two composed meshed closed; neither is so.
- **Measured** (Kerf 0.9.0 from the package, the same at 0.01 mm and 15°, 0.05 mm and 30°, and 0.1 mm and 0.2 rad, so not
  a matter of tolerance; open edges counted on the points welded by their single-precision values):
  - *Which solids:* only those whose faces carry placements of their own that differ: a Join, a Cut, and a Fillet of a
    Join, of parts moved before the Boolean (the target moved: open; only the tool moved: closed in every placement
    below; neither moved: closed). A box or a cylinder never (all its faces have the solid's placement alone); nor the
    same Join written to STEP and read back (the reader's faces carry none).
  - *Which placements*, on the example below: a quarter turn about X then a move up, 6 open edges; a half turn about X
    then a move, 6; the two composed into one `Location` and `Moved` once, 6; that location made a single datum
    (`Located(new Location(transform))`), 6, so not the chain's length; a Mirror after the turn and the move, 6 (Mirror
    keeps the placement it is given); three steps (turn, move, turn), 6. Closed: a move alone, a turn alone, a move then
    a turn, two quarter turns, 30° about Z then a move, 33° about a tilted axis off the origin then a move, a Mirror before
    the turn and move, a Scale before them. Which of these open is which coordinates come out at zero.
  - *Over Swarf's kept files* (the guard sweep, all 121 solids, each turned about X then moved up, moved up then
    turned, and turned about an axis beside the origin): 23 of the 363 placed open where unmoved they are closed, among
    them every hole example, the Join and Cut of a list, a Mirror about a face and a lid placed in a list; and an
    extruded ellipse turned about the axis beside it meshes to 3,528 triangles where unmoved it has 3,448, so Kerf's
    mesh of a placed solid isn't always its unplaced mesh moved either.
  - *Placed faces inside a Boolean:* a Join of the turned and moved part with a box is open as drawn (6 edges), as its
    faces keep the turned placements composed into their own; and anything made from it.
- **What Swarf does meanwhile** (23 November 2026, conventions C27 and C29): every welded mesh of a solid (`SolidMesh`:
  an STL's and a 3MF's bodies, the print checks') meshes the solid without its own placement
  (`Located(new Location())`), moves each node once in double precision by the placement, and makes the points one
  where they are one in the file: the moved nodes' single-precision values equal, or their double-precision places
  within 1e-12 of the model's size of each other (the farthest apart Kerf gives one point, over every kept solid turned,
  moved and joined, is 4.2e-17 of the size). A solid moved, turned or placed by any steps is its as-drawn mesh moved, the
  same triangles, closed whenever that is; and a Join or Cut of a part turned and moved is closed, as the same parts
  joined as drawn and moved are. So Swarf meets none of the three now, but only by working round it: Kerf still owes
  the cause, and any other reader of Kerf's mesh (Kerf's own STL writer, a viewer joining points by value) still meets it.
- **Asked:** that the faces either side of an edge give its points as the same numbers in `ShapeMesh.Positions`:
  each edge's nodes worked out once (as its polyline in `Edges` is) and the same values given to both faces; or each
  face's nodes found as the solid's placement applied last, to the points as placed within the solid, which mends the
  first two cases; or, at the least, which of a face's nodes are which edge's (the polygon on the triangulation), so a
  caller can join them by the shape's topology rather than by value.
- **Example:** `var part = (new Part(Solid.MakeBox(40, 20, 10).Moved(new Location(new Vector3D(-20, -10, 0)))) +
  (Shape)Solid.MakeBox(5, 5, 5).Moved(new Location(new Vector3D(12.5, 2.5, 10)))).Shape;`
  `part.Rotate(Axis.X, 90).Translate(new Vector3D(0, 0, 10)).Mesh(new MeshOptions { LinearDeflection = 0.01,
  AngularDeflection = 15 * Math.PI / 180, Relative = false })`: 28 triangles on 48 nodes, which are 18 distinct points
  where there are 16: the corners (−20, −10, 0) and (20, −10, 0) each come as z = 1.1102230e-15 from one face and
  1.7763568e-15 from another; 6 edges have a triangle on one side only. As drawn, turned alone or moved alone: 16
  points, all closed. Swarf's tests `MovedMeshTests.Request_47s_part_turned_then_moved_is_closed_where_Kerfs_own_mesh_of_it_is_open`
  and `A_join_or_a_cut_with_a_part_turned_and_moved_is_closed_as_the_same_parts_joined_and_then_moved` fail when a Kerf
  mends it.

### 46. A solid's wall thickness, and the part of a face past a slope

- **What:** `Result<ThicknessMap> WallThickness(this Shape solid, double spacing, ThicknessMethod method, CancellationToken)`
  giving, at points on every face no further apart than `spacing` (and at least one on each), the solid's thickness
  there, by `ThicknessMethod.Ray` (inwards along the surface's normal to where it leaves) or `ThicknessMethod.Ball` (twice
  the radius of the largest ball inside the solid touching there), each reading's face and point, and the readings it
  couldn't make, said; bounded by a count of points, failing with a code past it. Beside it,
  `IReadOnlyList<(Face Face, Shape Region, double Area, double Steepest)> FacingPast(this Shape solid, Vector3D down,
  double angle)`: the parts of each face whose outward normal is more than `angle` from square to `down`, cut exactly
  where it crosses (a sphere's cap is a spherical face bounded by its circle).
- **Why:** Swarf's print checks (22 November 2026, conventions.md C29) need both, and Kerf 0.9.0 has neither: Swarf
  meshes the part at 0.01 mm and casts its own rays against the mesh (`PrintGeometry`), so its thickness is the mesh's
  to within 0.02 mm, and it cuts curved faces on the mesh by the normals Kerf gives at its nodes, so an overhang's area is
  right to about half a percent. Kerf's exact surfaces would make both exact, the inscribed-ball measure (truer on
  walls whose sides aren't parallel: a 60° wedge's ray reads 50% more than its ball) possible at a cost Swarf can't
  reach on a mesh, and the region a real face the view could draw and an export could name.
- **Example:** a box 30 × 30 × 0.5: every reading 0.5 by either method. A wedge 50 long rising from nothing to 5 mm: by
  either, under 0.78 mm from x = 42.2 on (so shallow a wedge reads alike both ways; at 60° they part). A sphere of radius 10 with `down` = −Z and 45°: one region,
  the cap of area 2π·10²(1 − cos 45°) = 184.03 mm², steepest 90°.

### 48. A face of given triangles

- **What:** `Face.FromTriangles(ReadOnlySpan<double> positions, ReadOnlySpan<int> corners)` (or `Mesh.Make`): Kerf's face
  of triangles with no surface, as `ImportStl` gives, made from a mesh's nodes (x, y, z each) and three node numbers a
  triangle, in the order given, its nodes kept as they are (not merged, not rounded to single precision).
- **Why:** Swarf now reads 3MF itself (23 November 2026, conventions.md C28's "3MF"; request 37's 3MF reader is still
  wanted), and to show its triangles it must give Kerf's STL reader an STL of them, built in memory: that rounds every
  node to a single-precision number for the view (Swarf keeps its own exact copy for measuring and Mesh to solid), merges
  nodes the file kept apart, and costs a second copy of the mesh (request 39, a sound binary STL Kerf read nothing from,
  met on the way, is answered: 0.10.0-offline.3). An exported program holding an imported 3MF carries the same STL.
- **Example:** `Face.FromTriangles([0, 0, 0, 10, 0, 0, 0, 10, 0, 0, 0, 10], [0, 2, 1, 0, 1, 3, 0, 3, 2, 1, 2, 3])`: a
  tetrahedron's four triangles, `Triangulate().TriangleCount` 4, its nodes the four given, in that order.
- *Raised 23 November 2026 (phase 3, Import: 3MF).*

## Done

### 65. A face's optimal box short where an edge's pcurve reaches past its 3D curve

*Answered, released by Kerf 0.11.0, first in Kerf 0.10.0-offline.16* (taken 2 December 2026, `kerf/offline-16`; its decision 12505): a
face's optimal box reads its boundary both ways on every path that bounds a face, each edge's 3D curve and its pcurve's
image on the surface (`Bounds.AddBoundaryOptimal`), so it holds both. Face 368's Max.Y is now 330.6087389, past the
surface along edge 2's pcurve (330.6087382, sampled at 20,001 points an edge at the pcurve's own parameters). Each
reading is OCCT's numerical search, not a proved bound, so a side Kerf reads itself may still be short by up to
Confusion (1e-7). Nothing changed in Swarf's code; the boxes Swarf reads only grow, by at most the gap between an edge's
two readings (C5's note on offline.16).

- **What:** `Bounds(optimal: true)` of a face should hold the face: its surface over the region its pcurves bound. Where
  it took a face's sides from its edges, it read each edge's 3D curve alone, and an edge's 3D curve may part from its
  pcurve on the surface by up to the edge's tolerance, so the box fell short where a pcurve's image reaches further.
- **Why:** wrong must be loud: a box is read as holding what it bounds (Check fit's overlap box, the print checks). The
  loose box holds it, and the whole solid's box holds it, so nothing in Swarf shows a wrong figure today.
- **Example:** NIST PMI STEP files, `AP203 with PMI/nist_ctc_02_asme1_ap203.stp` through `Importers.ImportStep`, face
  368 of `Faces()` (a B-spline surface, edge tolerances 7.4e-3 to 1e-2): its optimal box's Max.Y is 330.6087149, as far
  as its edges' 3D curves reach, where the surface along edge 2's pcurve reaches 330.6087382, 2.3e-5 further. (As first raised this
  said 5.0e-3, at a pcurve's dip past the surface's knot: those figures were read through `Face.PositionAt`, which
  takes parameters normalised over the face's range, so they were points off the face. The knot wasn't the cause.)
- *Raised 2 December 2026 (`kerf/offline-15`); its cause corrected the same day, from Kerf's review.*

### 58. A shape's sub-shapes listed once each by identity, never by a hash alone (a bug)

*Answered, released by Kerf 0.11.0, first in Kerf 0.10.0-offline.11* (taken 29 November 2026, `kerf/offline-11`; its decision 11501):
`Edges()`, `Faces()`, `Vertices()`, `Wires()`, `Shells()` and `Solids()` list each sub-shape once by `IsSame`, the hash
only finding the candidates, in the same order and orientation as before. `ListingTests` pins it: with two edges, two
faces and two vertices of a box given one hash, Kerf lists all 12, 6 and 8, and Swarf's evaluation of the part rounds
all 12 edges (26 faces); on offline.10 the same test lists 11 edges (and, with faces or vertices forced instead, 5 faces
or 7 vertices).

- **What:** list a shape's sub-shapes by `IsSame`, not by `ShapeKinds.StdHash` alone.
- **Why:** a TShape's hash is 31 bits drawn at random, so two different sub-shapes share one about once in 2³¹ pairs,
  and the second was quietly left out of the list, differently each run: FileCompatibilityTests once counted
  step-plate-filleted's node 2 as 18 edges, where it has 19, and a selection, fillet or chamfer taken from such a list
  misses what was dropped. Wrong must be loud; this was quiet, and Swarf could only guard it by counting again.
- **Example** (Kerf 0.10.0-offline.10): a box whose first two edges are given one `TShape._hash` by reflection:
  `AllEdges()` gives 12, `Edges()` 11.
- *Raised 28 November 2026 (`fix/edge-count-varies`, not merged: its guard, `Listings` and
  `swarf.kerf-listing-merged`, isn't needed now).*

### 11. Thickening a curved face inwards past its centre gives a wrong solid, quietly (a bug)

*Answered in Kerf 0.9.0* (taken 20 November 2026): the example below now fails with `modeling.thicken-failed`, saying
the most that fits.

- **What:** `Thicken` of a cylinder's round face inwards by more than its radius returns a valid solid with no error
  or warning. On a cylinder of radius 5, 10 tall: inwards 1 gives 282.743 (π × (25 − 16) × 10, right), 4 gives
  753.982 (π × (25 − 1) × 10, right), 5 is refused loudly ("The thickened solid isn't valid: Unorientable shape"),
  but **6 gives 753.982 again**: the offset passes through the axis and comes out the other side as a radius of 1, the
  same tube as 4. Thickening inwards by the radius or more can't be built, and should be refused as 5 is, saying the
  most that fits (the face's smallest radius of curvature), as a fillet does.
- **Why:** wrong must be loud. Swarf's Thicken row passes Kerf's result on, so a maker gets a tube they didn't ask for
  and nothing says so. Found by the user guide's how-to pages (16 November 2026).
- **Example** (Kerf.Modeling 0.8.0):

  ```csharp
  Part cylinder = new Cylinder(5, 10);
  var round = cylinder.Faces().Where(f => f.GeomType == GeomType.Cylinder).ToList();
  var r = Thicken(round, -6);   // succeeds: volume 753.982, IsValid true, no diagnostics; expected a failure
  ```
- *Raised 16 November 2026.*

### 12. Extruding a sketch with no faces gives an empty solid, quietly (a bug)

*Answered in Kerf 0.9.0* (taken 20 November 2026; Kerf pull request 89): it fails with `modeling.no-faces`, as do
revolve, sweep, thicken and a loft's section; a fillet or chamfer of faces with loose points beside them fails with
`modeling.mixed-dimensions` where it threw.

- **What:** `Extrude` of a sketch that has no faces (only vertices, say) succeeds with an empty `Part`: volume 0, no
  error and no diagnostic. It should fail, as `MakeRegions` does for no region, saying there's nothing to extrude.
  Nearby, `Fillet` of a sketch that has a loose vertex as well as its faces throws an `ArgumentException`, "Invalid
  object dimension", rather than returning a failed `Result` (as request 4 was for chamfers), and a sketch Boolean with
  one fails with "Boolean operation of the given type is not allowed on the given inputs": loud, but neither says
  which shape is the trouble.
- **Why:** wrong must be loud. Swarf's constrained sketches keep their points as loose vertices beside their faces,
  for holes (release 0.1.0, B11), so a sketch of points alone is now something a maker can extrude by mistake. Swarf
  checks for it itself (`swarf.no-faces`), and refuses sketches with points before a sketch Boolean or Round corners
  (`swarf.sketch-points`); a Kerf failure would make the first check unnecessary.
- **Example** (Kerf.Modeling 0.8.0):

  ```csharp
  var points = new Sketch([(Shape)Vertex.Make(new Point3D(2, 2, 0))]);
  var r = Extrude(points, 5);   // succeeds: volume 0, no diagnostics; expected a failure
  var mixed = new Sketch([.. new Rectangle(10, 10).Faces().Select(f => (Shape)f), Vertex.Make(new Point3D(2, 2, 0))]);
  Fillet(mixed, mixed.Vertices(), 1);   // throws "Invalid object dimension"
  ```
- **Also seen, not a bug:** a countersink's cone runs to its tip (as build123d's does), so a blind countersunk hole
  shallower than the cone gets a conical dimple below its floor. Swarf refuses that depth. In algebra mode a hole needs
  a depth (`"No depth provided"`); Swarf works out a through depth from the solid's bounding box.
- *Raised 16 November 2026 (release 0.1.0, B11).*

### 10. A 2D constraint solver

*Done in Kerf 0.8.0: Kerf.Sketching 0.8.0, its first published release, now versioned with Kerf. Degrees of freedom
and free entities, `sketching.conflicting`, `.redundant`, `.flipped` and `.ambiguous`, dragging
(`SketchSolveOptions.Drag`, and `Diagnose = false` for the cheapest frames), re-solving from `solution.Sketch`, and
sparse solves: a chain of 200 lines re-solves in about 1 ms. Every point of the feedback below was taken up.*

- **What:** a solver for sketches in a plane: points, lines, circles and arcs; coincident, on, horizontal, vertical,
  parallel, perpendicular, tangent, equal, concentric, symmetric, fix, distances, lengths, radii and angles, driving or
  driven. It reports degrees of freedom (and what's free), redundant and conflicting constraints by name, failures to
  converge, and flips. It's deterministic, starts from the sketch as drawn, and is fast enough to drag. The full
  requirements are in [kerf-solver-requirements.md](kerf-solver-requirements.md).
- **Why:** constrained sketches are what makers expect (C20, roadmap step 10), and build123d has none. The solver is
  geometry, with Kerf's needs for loud diagnostics and determinism, and it runs wherever Kerf does. Swarf keeps the
  sheet, the view, dragging and inferring constraints.
- **Example:** a rectangle drawn roughly, made horizontal and vertical, given two lengths and a fixed corner, solves
  with no degrees of freedom; one more angle fails, naming the constraints that conflict (the requirements' last
  section).
- *Raised 15 November 2026 (roadmap step 10), in place of Swarf writing its own (constraint-solver-options.md).*
- *Preview 1 (Kerf.Sketching 0.1.0-preview.1), tried 16 November 2026:* every entity and constraint asked for, driving
  and driven dimensions, nearest to the drawing, identical bits on a repeat, edges by id; failures to converge and
  degenerate results are loud and name what's wrong. The plan for Swarf's side is in
  [constrained-sketches.md](constrained-sketches.md), with the trial's figures. Feedback, for Kerf's owner:
  1. **Degrees of freedom, redundant, conflicting and flipped** (already planned, as the package says). The most
     needed: an under-constrained slot (equal radii forgotten) solved silently to a tapered shape, so Swarf can't yet
     tell a maker their sketch isn't finished.
  2. **A conflict reads as "didn't converge":** the rectangle plus an 80° angle fails naming `v1`, `h1` and `a` as
     furthest from holding, which is loud and points the right way; `sketching.conflicting` naming the group would be
     better, as planned.
  3. **Speed:** chains of lines, warmed up, Release: 10 lines (30 constraints) 3 ms, 50 lines (150) 65 to 74 ms, 200
     lines (600) 4.5 to 5.6 s, whether from scratch or after one value changes. The requirement was well under 16 ms
     at 50 entities, to drag. Splitting a sketch into independent groups, or sparse factorisation, may be what's
     needed; a single connected chain is the worst case for the first.
  4. **Dragging:** a way to pull points towards targets (requirements, "Interactive use"). Until then Swarf moves the
     drawn point (`WithPoint`) and solves again, which behaves sensibly.
  5. **Packaging:** the preview depends on Kerf.Modeling 0.7.0-preview.1; it restores against 0.7.0 from nuget.org,
     which Swarf now uses. Swarf can't merge work on it to `main` until Kerf.Sketching is on nuget.org, or CI won't
     restore.


### 1. Packages that run on every platform

*Done in 0.7.0-preview.1: IL in `lib/net10.0`, the Windows x64 build in `runtimes/win-x64`; CI's Linux and macOS jobs no longer allowed to fail.*

- **What:** ship IL-only assemblies in `lib/net10.0`, and the win-x64 ReadyToRun builds in
  `runtimes/win-x64/lib/net10.0`, so NuGet picks the precompiled one on Windows x64 and the IL everywhere else; or
  publish IL only.
- **Why:** Kerf 0.3.0–0.6.0's assemblies are win-x64 ReadyToRun images (PE machine `Amd64`, flags `ILLibrary`). .NET on
  Linux x64 and macOS arm64 rejects them with `BadImageFormatException` on first use, so Swarf can't run there.
  `pack-nuget.ps1`'s comment that elsewhere ".NET ignores the precompiled code" doesn't hold. Swarf's CI lets its
  Linux and macOS jobs fail until this is fixed.
- **Example:** Swarf's CI (PR #5): on `ubuntu-latest` and `macos-latest`, `new Box(10, 10, 10)` throws
  `System.BadImageFormatException: An attempt was made to load a program with an incorrect format. (0x8007000B)`;
  `windows-latest` passes.
- *Raised 15 November 2026.*

### 2. The bounding-volume code under Mono's WebAssembly AOT compiler

*Done in 0.7.0-preview.1: Kerf runs under WebAssembly AOT, 4 to 7 times quicker than interpreted. Swarf's browser build ships it since the AOT spike ([write-up](spikes/browser-aot.md)): 4.3 to 5.2 times quicker, the same results to the bit.*

- **What:** make `Kerf.Engine.Geometry.Bvh.RadixSorter<T, TVec>` (and any similar generic maths on the meshing and
  Boolean paths) work under Mono's AOT compiler, for instance with non-generic instantiations for `double` on the hot
  paths, or without shared generics over the vector structs.
- **Why:** AOT is the main lever on the browser's 12–17× slowdown (spike A). Today an AOT build fails at the first
  fillet.
- **Example:** on Swarf's `spike/a-kerf-in-browser` branch, `dotnet publish spikes/A/Spike.Plain -c Release
  -p:RunAOTCompilation=true`, then open it: `RuntimeError: function signature mismatch` in
  `RadixSorter<T, TVec>.Perform`, compiled as shared generic code over value types ("gsharedvt"). A trivial app runs
  under AOT, so the toolchain is sound. Worth reporting to dotnet/runtime too, once there's a small repro.
- *Raised 14 November 2026 (spike A write-up).*

### 3. Kerf's own parallel loops in multithreaded WebAssembly

*Done in 0.7.0-preview.1: parallel loops use threads in a multithreaded WebAssembly build, found at run time.*

- **What:** let `OSD_Parallel` use threads when the browser runtime has them, rather than treating every browser as
  threadless.
- **Why:** meshing (36× slower in the browser, the worst ratio in spike A) and BVH building would gain. Lower priority:
  Swarf's own rows already run at once.
- **Example:** `OsdParallel.HasThreads` is `!OperatingSystem.IsBrowser() && !OperatingSystem.IsWasi()`; a check for
  real thread support would serve both browser builds.
- *Raised 14 November 2026 (spike A write-up).*

### 4. A chamfer throws instead of returning a failed `Result` (a bug)

*Done in 0.7.0-preview.1: it fails with `modeling.chamfer-failed` and `fillet.tangent-end`, saying why, and no longer throws.*

- **What:** make `Chamfer` return a failed `Result` (or succeed) where it now throws an unhandled
  `InvalidOperationException: Sequence contains no elements` from `Kerf.Fillets.ChamferMeet.Built` (an empty `Max`).
- **Why:** Kerf's operations return a `Result`; callers rely on that. Swarf catches the exception, so the row shows
  "Chamfer failed: Sequence contains no elements", which tells the user nothing.
- **Example** (Kerf.Modeling 0.6.0):

  ```csharp
  Part box = new Box(30, 20, 10);
  var filleted = Fillet(box, box.Edges().GroupBy(Axis.Z).Last(), 2).Value;
  var vertical = filleted.Edges().ParallelTo(Axis.Z);   // 4 edges, 8 mm long, ending in the fillet
  Chamfer(filleted, vertical, 1);    // fails cleanly: modeling.chamfer-failed, "try a smaller length"
  Chamfer(filleted, vertical, 0.5);  // succeeds, volume 5911.850
  Chamfer(filleted, vertical, 0.2);  // throws InvalidOperationException from ChamferMeet.Built
  ```

  Stack: `ChamferMeet.Built` ← `ChamferMeet.Attempts` ← `ChamferMeet.Build` ← `FilletOperations.Chamfer` ←
  `Operations.ChamferCore` ← `Failures.Try`.
- *Raised 15 November 2026 (roadmap step 4).*

### 5. Chamfering edges that end in a fillet

*Done in 0.7.0-preview.1: the message now says another length is unlikely to help, and to chamfer before filleting.*

- **What:** the chamfer above at a length of 1 fails ("try a smaller length") though 0.5 works, on 8 mm edges whose
  ends meet a 2 mm fillet. A maker might reasonably ask for 1 mm there. If it's within reach (Kerf's own chamfer
  construction, perhaps), make it work; if not, a message that says what limits it (the fillet beside the edge's end)
  would help the user choose.
- **Why:** fillet-then-chamfer on a box is an everyday maker's sequence; the order matters (chamfer first, then fillet,
  works) but the user can't tell why.
- **Example:** as in request 4, with length 1.
- *Raised 15 November 2026 (roadmap step 4). Lower priority than 4.*

### 6. Release `Selector.For`

*Done in 0.7.0-preview.1. Swarf's `SelectorSearch` now uses it.*

- **What:** a Kerf.Modeling release with `Selector.For(shape, picked, count, maxSteps)`, which is in Kerf's source but
  not in 0.6.0.
- **Why:** Swarf's "selectors from a pick" (C14, roadmap step 7) wants exactly it. Until it ships, Swarf runs its own
  search over Kerf's `Selector.Step` types (`Kerf.Swarf.Core.Selection.SelectorSearch`), written to give the same
  answers in the same order, so it can be swapped for Kerf's without users noticing.
- **Example:** `Selector.For(part.AsShape(), part.Edges()[6].AsShape())` from Swarf, against Kerf.Modeling from NuGet.
- *Raised 15 November 2026 (roadmap step 7).*

### 7. `Selector.For` for several picks at once

*Done in 0.7.0-preview.1, with the ranking by cost the question asked about: two end groups before one inner group. Swarf follows it.*

- **What:** a form of `Selector.For` that takes several picked subshapes and finds selectors that select exactly that
  set, such as the four top edges of a box giving `Edges().GroupBy(Axis.Z).Last()`.
- **Why:** makers pick several edges to fillet or chamfer together far more often than one. Swarf's interim search does
  sets (the same moves, with every target required in the narrowed set, and the same proof by applying), which may be a
  useful starting point.
- **Example:** `Selector.For(box.AsShape(), box.Edges().GroupBy(Axis.Z).Last().Upcast())` → `[Edges().GroupBy(Axis.Z).Last()]`.
- **A question while there:** `For` ranks fewer steps first, so for one circle edge on a boss it offers
  `GroupBy(Axis.X)[4]` (an inner group, fragile) ahead of `GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()`. Should an
  inner group cost more than an extra step? Swarf follows Kerf's ranking either way.
- *Raised 15 November 2026 (roadmap step 7).*

### 8. `MakeFace` quietly drops curves that aren't in its loop (a bug)

*Done in 0.7.0-preview.1: `MakeFace` fails with `modeling.curves-left-out`. Swarf's own check in Close is gone.*

- **What:** make `MakeFace` fail, or warn, when some of the curves it's given aren't part of the closed loop it makes,
  rather than leaving them out silently.
- **Why:** this is a result that looks right and isn't. Kerf's standing rule is that wrong must be loud. Its summary
  says the curves "must join into one closed wire", and it does throw when they don't close, but extra curves pass
  without a word.
- **Example** (Kerf.Modeling 0.6.0):

  ```csharp
  Curve frame = new Polyline([new Point3D(0, 0, 0), new Point3D(40, 0, 0), new Point3D(40, 20, 0), new Point3D(0, 20, 0)], close: true);
  Curve divider = new Line(new Point3D(25, 0, 0), new Point3D(25, 20, 0));
  Curve tail = new Line(new Point3D(40, 10, 0), new Point3D(50, 10, 0));
  MakeFace([frame, divider]);   // 1 face, 800 mm², 4 edges: the divider is gone
  MakeFace([frame, tail]);      // 1 face, 800 mm², 4 edges: the tail is gone
  MakeFace([new CenterArc(new Point3D(0, 0, 0), 10, 0, 360),
            new CenterArc(new Point3D(12, 0, 0), 10, 0, 360)]);   // 1 face, 314.159 mm²: the second circle is gone
  ```

- Swarf's Close passes one chain of segments, so it mostly avoids this. But an outline that comes back to its start
  and then carries on could lose segments the same way, and did: a triangle with a tail showed as the triangle. Close now checks the
  face's edges against its segments, and is an error if any are missing (`swarf.segments-left-out`).
- *Raised 15 November 2026 (roadmap step 10).*

### 9. Regions: faces from any set of curves in a plane

*Done in 0.7.0-preview.1 as `MakeRegions(curves, plane)`. Swarf's Regions row uses it.*

- **What:** an operation that takes curves in one plane (open or closed, crossing, overlapping, dividing one another,
  with tails) and gives a `Sketch` whose faces are every bounded region they enclose. That's Fusion's "profiles". For
  example, `Result<Sketch> MakeRegions(IEnumerable<Shape> curves, Plane? plane = null)`:
  - Each region is one face. A curve that divides a region gives two faces; two crossing circles give three.
  - Holes stay holes: a closed curve inside a region makes an inner face, and the outer face gets that hole.
  - Curves that enclose nothing (tails, stray lines) are left out, with a warning naming them in the `Result`'s
    `Diagnostics`, so the caller can show it.
  - It fails for curves not in one plane, or for no region at all, saying which.
  - The faces come in a stable order (by area, then position, say), so a selector over them gives the same answer every
    time.
- **Why:** makers draw like this in Fusion and other CAD programs, and expect to choose which enclosed areas to extrude.
  Swarf's roadmap step 10 plans a "Regions" row over it: the maker picks regions in the view, and a face selector of
  the sketch feeds Extrude. Today `MakeFace` takes one loop (and drops the rest, request 8). Open CASCADE's general
  fuse of the edges, then `BOPAlgo_BuilderFace` to split a plane face by them, does the job, and Kerf's kernel has the
  port.
- **Example** (Kerf.Modeling, as proposed):

  ```csharp
  Curve frame = new Polyline([new Point3D(0, 0, 0), new Point3D(40, 0, 0), new Point3D(40, 20, 0), new Point3D(0, 20, 0)], close: true);
  Curve divider = new Line(new Point3D(25, 0, 0), new Point3D(25, 20, 0));
  Curve tail = new Line(new Point3D(40, 10, 0), new Point3D(50, 10, 0));
  Result<Sketch> r = MakeRegions([frame, divider, tail]);
  // 2 faces: 500 mm² and 300 mm²; a warning that the tail from (40, 10) to (50, 10) encloses nothing
  MakeRegions([new CenterArc(new Point3D(0, 0, 0), 10, 0, 360), new CenterArc(new Point3D(12, 0, 0), 10, 0, 360)]);
  // 3 faces: the lens where they overlap, and the two crescents; 314.159 + 314.159 − lens = the union's area
  Extrude(r.Value.Faces().OrderBy(Axis.X).First(), 5);   // extrude just the left region: 2500 mm³
  ```

- *Raised 15 November 2026 (roadmap step 10).*
