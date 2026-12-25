---
title: Export for 3D printing and other CAD
description: Write the model as STL or 3MF for a slicer (or open it in one), as glTF for a web page or Blender, as STEP or BREP for other CAD programs, as SVG or DXF for a laser or vinyl cutter, or as C# code.
sidebar:
  order: 12
---

Swarf writes the model to a file for a slicer, another CAD program, a cutter, or your own code. Every export is in the
palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac, or **Space**). Each is one action that asks
nothing but where to save: the choices below are there if you want them.

## Which result is exported

The **selected node's** result, when it's a solid (or, for STEP and BREP, a sketch too): select a part on the way to the graph's
result, or one of several parts the graph makes, and export it. A selected node the format can't take (a sketch, for an
STL) is refused, saying why: press **Esc** to clear the selection and export the model, or select a part. A file opens
with nothing selected. With no node selected, **the
model**, as the view shows it: the last node of the graph, at the top level, that makes a part, an imported mesh
included (or a list or group with one in it). Where the graph ends in a sketch begun for the next feature, a plane or a
number, that's the part before them, the one the view shows behind the sketch, and the banner says so: "Took node 10
(bracket), the model's end, as the view shows it: node 11 (circle1), after it, gives no part, so isn't part of the
model." An SVG or DXF still takes a sketch drawn last. A selected list or group writes what the view shows for it: a
list's shapes together, a group's shape. The banner names the node it wrote and what the file holds, as in "Exported
node 10's result as Bracket.3mf: 5,142 triangles, 56 KB, to 0.01 mm.", so you can tell which one it was and what it
cost.

**What is shown is what is exported.** A body you have hidden in the view (its eye off, in the list of bodies) is left
out of the file, and the banner says so, with a button, **Export again with the hidden bodies**, for when you meant it
in. The command line and an assistant export the whole graph: they don't see what you've hidden.

## For 3D printing: STL or 3MF

Run **Export as 3MF… (for 3D printing)** or **Export as STL… (for 3D printing)**, and choose where to save. Both are
meshes, in millimetres. Choose 3MF if your slicer takes it (PrusaSlicer, OrcaSlicer, Bambu Studio and Cura all do):

- **Each body is its own object**, so a slicer lists "lid" and "base" and lets you give each its own filament, settings
  or plate. A body is named as the list of bodies names it: its node's name, so **name the nodes that make your parts**.
  A body whose node has no name is listed by its place ("node 4"), and the banner says so. A model of one body with no
  name is left for the slicer to name after the file.
- **The unit is in the file**, so a slicer can't take millimetres for inches.

STL has neither: one list of triangles, all bodies together, and a slicer assumes millimetres. So bodies that touch
or overlap become one mesh that runs into itself where they meet, which some slicers mishandle: Swarf warns when an
STL's bodies meet, and a 3MF, or joining the bodies, avoids it.

Before printing, [check whether it will print](/swarf/how-to/will-it-print/): once you have, an export of a part with
overhangs, thin walls or a bed it doesn't fit says so in its message. If you chose another face to print on (**Put on
the bed**), STL, 3MF, glTF, STEP and BREP exports are turned so and rest on the bed, and say it, with **Export again as drawn**
beside it.

### Open in slicer

On the desktop, **Open in slicer** exports the model as 3MF and opens it in your slicer in one step. Swarf looks for
PrusaSlicer, OrcaSlicer, Bambu Studio and UltiMaker Cura where each installs itself; with none found it opens the file
with the program your computer opens 3MF files with. Several found, it uses the first and says so: choose yours with
**Slicer: use …** in the palette (or **Slicer: use the system's program for 3MF**). The choice is kept on this computer,
not in the model's file.

The file goes in a folder of Swarf's that is yours alone: `~/Library/Caches/Swarf/slicer` on a Mac,
`%LOCALAPPDATA%\Swarf\slicer` on Windows, `~/.cache/swarf/slicer` (or your session's own folder) on Linux, named after
your document. **Open in slicer** again writes over it, so a slicer that has it open can load it again (most notice, or
offer to); the file is written whole beside it and moved into place, so the slicer never reads half of one. Where it
can't be written over (a slicer on Windows holding it), the next free name is taken, and the banner says so. Swarf
never deletes anything there. If the folder isn't a real folder of yours (a link to somewhere else, say), nothing is
written, and the banner says so. In the browser, Swarf can't start a program: export as 3MF and open the download.

### How fine the mesh is

A mesh is flat facets standing in for curved faces. Each document says how fine: a **tolerance**, the most a facet may
stand off the true surface, anywhere on the model, as a distance in millimetres; and an **angle**, the most the facets
may turn from one to the next along a curve. A new document starts at **0.01 mm and 15°**:

- **0.01 mm** is finer than any printer shows or any slicer keeps. A resin printer's pixel is 0.02 to 0.05 mm across,
  an FDM printer's line about 0.4 mm wide, and PrusaSlicer and Cura simplify what they slice to about 0.0125 and
  0.025 mm. So no facet can show in a print.
- **15°** keeps a small hole round, where the distance alone would make a 2 mm pin a few flats: a hole up to about
  6 mm across is 48 sides (each facet turns half the angle from the last), and a larger one as many as the distance
  needs (a 20 mm hole, 100).

For a large model, run **Export tolerance: coarse, 0.05 mm, for a large model**: 0.05 mm and 30°, about half the
triangles, still under a quarter of an FDM printer's thinnest layer, though facets may show on a resin print. The angle
loosens with it because on a model of many small holes the angle alone sets how many triangles there are: a plate of
256 holes 2 mm across is 50,188 triangles at 0.01 mm or 0.05 mm alike at 15°, and 25,612 at 30°, each hole 24 sides.
Typing only a coarser tolerance in the inspector saves nothing on such a model; loosen the angle too. **Export tolerance: fine,
0.01 mm** goes back. With no node selected, both figures are also under **This document** in the inspector to type any
other. Changing either is an edit to the document, which Undo takes back, and every export of it, yours or an
assistant's, is made to them. A document made before this kept 0.02 mm, and keeps it until you change it.

**How large an export would be** meshes the model at the document's tolerance and says its triangles and the size of
the 3MF and the STL, writing nothing.

![The palette open with "export" typed, showing the export commands.](../../../assets/generated/screens/export-palette.png)

### What the mesh is checked for

Every body's mesh is checked before it's written, and anything wrong is said with the file, never passed over:

- **Inside out** (its triangles facing in): refused, as a slicer would print its inside (`swarf.mesh-inverted`).
- **Not closed** (an edge with a triangle on one side only): written, and said (`swarf.mesh-open`). Most slicers mend a
  small gap; look before printing. A solid touching itself along an edge gives this.
- **Further off the surface than the tolerance**, by Kerf's own measure or by the volume the mesh encloses against the
  solid's: written, and said (`swarf.mesh-off-tolerance`).
- **Too fine to hold**: a tolerance finer than 0.001 mm, or one that would take more than ten million triangles, is
  refused, saying to choose a coarser one (`swarf.export-too-fine`); one finer than STL, 3MF and glTF's numbers can hold that far from the origin is said
  (`swarf.export-tolerance-unkept`).

A long export can be cancelled: the banner says which body is being meshed, with **Cancel**. You can go on working
meanwhile; the file is of the model as it was when you asked.

## For laser and vinyl cutters: SVG or DXF

Select a **sketch**, or pick one **flat face** of the model, and run **Export as SVG… (an outline at true size, for a laser)**
or **Export as DXF… (an outline, for a laser or CAD)**. Both are true size, in millimetres:

- A sketch is written in its own plane, as you drew it; a face as seen from outside the part, its holes with it.
- Lines, arcs and circles are written as lines, arcs and circles, never as many short lines. DXF holds ellipses and
  splines exactly too; SVG can't, so there they're written as points along the curve, none further off it than the
  export tolerance, and the banner says so (`swarf.curve-approximated`).
- The SVG's strokes are hairlines (0.0254 mm, what laser cutters' programs cut on) with no fill, and its size and view
  box fit the outline. The DXF is DXF 2013 with its unit set to millimetres, on a layer named `outline`.
- A sketch's **construction** geometry is left out, as it helps place the rest and isn't to be cut; so are its points
  (where holes go). Each is said.
- A face that isn't flat is refused, as it has no true-size outline (`swarf.export-face-not-flat`): make a sketch on a
  flat face and export that.

## For other CAD programs: STEP

Run **Export as STEP… (for other CAD programs)**. STEP holds the exact geometry, not a mesh, so curved faces stay
curved in FreeCAD, Fusion, Onshape and other CAD programs. STEP can also hold a surface or a sketch, and a list's surfaces, sketches
and curves beside its solids. A hidden one is left out, as a hidden body is, and the banner says so.

Where the file is turned for printing, they are turned and set down with the solids. One that then
reaches below the bed is said (`swarf.export-beside-below-bed`): it is where it should be beside the solids. An
imported mesh is moved with the solids too, and one left below the bed is said
(`swarf.export-mesh-below-bed`).

### An assembly as STEP

An [Assembly](/swarf/how-to/put-parts-together/) is written as one, by its name, with each part in its place and its
colour. A STEP names a shape, not each place it is used in, so parts of one shape and one colour are written by the shape's
name, and the banner lists them (`swarf.export-step-names`). A hidden part is left out. An STL or a BREP of an assembly holds the
shapes in their places without saying which is which, and that is said (`swarf.export-parts-lost`); a 3MF and a glTF keep each part by name.
An assembly is written as it stands, never turned for the bed. A list with an assembly in it isn't exported
(`swarf.export-assembly-in-list`): export the assembly.

### A bill of materials as CSV

Select a [Bill of materials](/swarf/how-to/put-parts-together/#a-bill-of-materials) and run **Export as CSV…**: a line for each
kind of part, for a spreadsheet. Numbers have a full stop whatever your computer's language, and names with commas or
quotes in them stay in one cell. `swarf export FILE csv --node bill --out bill.csv` writes the same.

### BREP, for programs built on Open CASCADE

**Export as BREP… (for FreeCAD and Open CASCADE)** writes the same exact shape in Open CASCADE's own text format
(`.brep`), which FreeCAD, build123d and CadQuery read, with all a STEP would hold. It holds the shapes alone: **no unit, no names and no colours**, and
the banner says so. Its numbers are millimetres, which those programs take them for. For anything else, choose STEP,
which says its unit.

## With proof

A plain export asks nothing about proof and says nothing of it. When a file has to be right, for a part someone else will cut from metal say, run
**Export with proof…**, choose STEP, 3MF or STL, and then:

- **Export only if it is proved:** Kerf checks the whole model closely, and nothing is written unless every shape in it is
  [exact or proved](/swarf/start/the-window/#how-sure-is-a-figure).
- **Export, and say whether it is:** the file is written either way, and the banner says which.

The check can take as long as the model took to make, and can be cancelled. Many good models can't be proved yet: a fillet, a loft, an
import, or anything made from a sketch you drew. The message names the steps. The file is the same as a plain export's. For a mesh, what is proved is
the model; the triangles follow it to the export's tolerance.

## To show it: glTF

Run **Export as glTF… (to show it: a web page, Blender)** for a `.glb`, one file that web pages, presentations and
Blender open. It holds the same triangles as a 3MF, made to the same tolerance, each body its own object with **its name** and
**a colour from the view's palette** (the light theme's, whichever you use), given by its place in the list of bodies:
the view keeps a body's colour as you edit, so the two can differ. Sharp edges are drawn sharp and curved faces smooth;
in an imported mesh, an edge is sharp where the surface turns by more than 30°. glTF is always in metres with Y up, and Swarf
writes it so: the part opens at its true size, the right way up. It is for looking at: export 3MF to print and STEP to go
on modelling. A sketch has no surface to show, so is refused, as for an STL. A
[surface](/swarf/how-to/make-a-surface/) is refused too, and by STL and 3MF: thicken it, or export it as STEP or BREP.

## As C# code

Run **Export as C#…**. Swarf writes the graph as one C# class over Kerf.Modeling (on nuget.org), named after the file:
each node a statement, named as the node is, and a method that returns the last node's result. The graph's parameters
become the method's parameters, in the graph's order. Lengths are written in millimetres, with what you typed beside
any other unit (`50.8 /* 2 in */`). The C# gives the same result as the graph, which the tests check. The
[reference](/swarf/reference/operations/) shows each operation's C#.

Where the graph would refuse, the code throws Swarf's own error, with its code and words; what Swarf would warn of, the
code keeps in `Model.Warned.Said` as it runs. That includes a selection that no longer selects what it did when it was
made: each selector's remembered edges or faces are written after the model, and Swarf's own comparison checks them
whatever values the code is run with. A selection inside a function or a loop isn't checked, and the file's first lines
say so.

## From the command line, or an assistant

`swarf export FILE 3mf --out PATH` (or `stl`, `gltf`, `step`, `brep`, `svg`, `dxf`, `csharp`) does the same without opening Swarf;
`--proof say` or `--proof require` asks for proof, `--node NODE` exports a node other than the model, and `--face N` a flat face of it as SVG or DXF. An
assistant's `export` tool takes the same choices. Both write the same file, byte for byte, as the app does with nothing
hidden, and say the same notes and every body written by name. They export the whole graph: a body you've hidden in
the view is in their file, and an assistant's reply says so. The path must end with the format's extension, and a file
already there is written over only if it is an earlier file of that format. See [the command line](/swarf/reference/command-line/).

## If it goes wrong

Every refusal and every note has a code in brackets, as in `(swarf.export-not-a-solid)`.

- **"The graph's result, node 5, failed: …":** the last node has an error, and no solid node is selected. Fix it first;
  the message repeats the node's error.
- **"The selected node, node 11 (circle1), is a sketch; STL mesh needs a solid":** the node selected isn't one the
  format takes. Press **Esc** to clear the selection and export the model, or select a part.
- **"The graph's result, node 4, is 10 mm; STL mesh needs a solid":** with nothing selected, no node of the graph makes
  a part or holds an imported mesh. STEP and BREP take a sketch too, and SVG and DXF take a sketch or a flat face.
- **"… is still being worked out; try again when it's done":** a node is still running. Wait for it, then export again.
- **"The model can't be shown to be proved, so nothing was written"** (`swarf.export-not-proved`): you asked for a file only if it was proved. The
  message names the steps that can't be. Export it without asking for proof, or have it written and said.
- **"Every body of … is hidden in the view":** show one (its eye, or **Show all**) first.
- **"… couldn't be started"**, after **Open in slicer**: the file was written, and the message says where; open it from
  your slicer, or choose another with **Slicer: use …**.
- **A note after the file's name**, with Kerf's own words after "Kerf:" where they're Kerf's: the file was written, but
  something is worth checking. Look at the file before printing.
