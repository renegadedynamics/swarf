# A 3D printing skill: proposal

*Proposed* (the owner's idea, 23 December 2026). A skill for assistants that knows how to design parts that print well: walls, holes, fits, fixings,
snap fits, ribs, and supports modelled as part of the part, such as fins. Its numbers come from our own test prints: PLA first, then PETG, ABS, TPU
and others, perhaps several materials in one print, and later for each printer.

## What there is already (looked at on 23 December 2026)

Skills for printing exist. None found has measured numbers for several materials, and none works with Swarf.

| What | Licence | What it has | What it lacks |
|---|---|---|---|
| [wilsonwaters/3d-printing](https://github.com/wilsonwaters/3d-printing) | MIT | The nearest in scope: OpenSCAD, with a page each for PLA, PETG and ABS, fasteners, a design review. One measured hole allowance | TPU; tables of measurements; breakaway fins |
| [raduuuuu/fdm-print-ready-models](https://github.com/raduuuuu/fdm-print-ready-models) | MIT | The best habit: each number is marked measured or estimated, with a list of the prints behind it | One printer, PLA only, one set of models |
| [m-esm/3d-print-modeling](https://github.com/m-esm/3d-print-modeling) | MIT | Rules, mechanisms and fits learned from failed prints | A record of what was measured |
| [kayaman/skills](https://github.com/kayaman/skills/tree/main/3d-printing) | CC0 | Enclosures, fasteners, and what a calibration record should hold | Its figures say themselves that they are starting points, not calibrated |
| [earthtojake/text-to-cad](https://github.com/earthtojake/text-to-cad) | MIT | By far the most used: a checker with published limits for five processes, reading the printer from a slicer's file | Its figures come from print services' guides and its own choices, not test prints |
| [Kiln](https://github.com/codeofaxel/Kiln) | AGPL-3.0 | Drives printers, checks parts | Its documentation page gives no design figures. Its code wasn't read |

**Fins** have a good open tool, [Support Fins](https://github.com/gittrahan/support-fins) (MIT): it adds breakaway fins to a finished mesh. Its numbers were tuned on
PLA and PETG on one printer: a gap of whole layers above the fin (0.2 mm at 0.2 mm layers), 0.35 mm beside it, and tines one layer high, 0.4 to 0.8 mm wide
and 2 to 5 mm apart. It has test prints for the angle, gap, grip, span and pad. Swarf could model fins as ordinary, editable steps instead.

**Published measurements** help with method more than numbers. [Messimer and others](https://www.mdpi.com/2504-4494/3/1/6) measured 2,310 specimens in eleven materials,
PETG among them, but one shape of specimen, not holes or fits. A [class at MIT](https://fab.cba.mit.edu/classes/863.25/CBA/group_assignments/week4) measured PETG holes 0.15 to
0.19 mm too large, where the usual advice is that holes print small. That is the case for measuring.

## What ours would be

- **A skill beside Swarf's own** (`skills/`), using the `swarf` command line to build, check and export.
- **Every number has its evidence:** *measured by us* (printer, nozzle, material, layer height, how many, the spread), *measured by others* (with the source), or *advice, not
  measured*. An assistant says which it used. A number never moves up a level without the prints.
- **The measurements are kept apart from the advice,** in a table a program can read, so a printer or material is added without rewriting the skill. The same table can later fill the
  printer's fit profile planned in [roadmap.md](roadmap.md).
- **Recipes, each a Swarf file that can be changed:** screw holes and bosses, nut traps, heat-set inserts, snap fits, press and sliding fits, hinges, threads, ribs, teardrop holes, sacrificial
  bridges, and fins.
- Ideas may come from the MIT and CC0 projects above with credit. Nothing from Kiln (AGPL).

## The test prints

The coupons are Swarf files driven by numbers, each step marked on the part. Slicer settings are written down and kept the same. Each size is printed at least three times, not all in one
place on the bed. Results are entered as measured, failures included.

1. **Size:** holes 2 to 20 mm, upright and lying; pegs; slots; walls from one line upwards.
2. **Fits:** pegs in holes from 0.05 to 0.5 mm clearance: which press, slide and fall through.
3. **Reach:** overhangs by 5°, bridges from 5 to 60 mm, teardrops against round holes.
4. **Fins:** gap in whole layers, tine width and spacing, fin thickness and height: did it stand, did it snap off, what mark did it leave.
5. **Fixings:** screws into plastic, heat-set inserts, nut traps, printed threads: the size that holds.
6. **Snap fits:** arm length, thickness and overhang, along and across the layers: which survive 50 uses.

Sets 1 to 4 in PLA come first. Each later material repeats all six. Several materials in one print come last, starting with PLA against PETG for supports that part cleanly.

## Order

1. The skill, recipes and coupons, every number marked as advice or as others' measurements.
2. The PLA prints, and the numbers changed to what they show.
3. Fins and snap fits as Swarf nodes, their starting values from those prints.
4. PETG, ABS, TPU and PC; then the other printers and nozzle sizes, and several materials.

## Settled and still open

- **Printers** (owner, 23 December 2026): the Prusa Mini first, with a 0.4 mm nozzle and PLA. The Prusa Mk3s and Bambu H2D come later, as may other nozzle sizes.
- **Materials** (owner, 23 December 2026): PLA first; PETG, ABS, TPU and PC are there for later.
- **Measuring** (owner, 23 December 2026): digital calipers. They read small holes too small, so a hole's size also goes by which peg or drill of a measured size fits it.
- *Proposed:* the skill and its PLA prints run beside the work to 1.0 and don't hold it up.
