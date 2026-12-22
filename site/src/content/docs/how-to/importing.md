---
title: Importing
description: Bring in a STEP file's solids, a FreeCAD document's or a BREP's, an STL, 3MF or glTF mesh with a report of its health, an SVG or DXF drawing as a sketch, or a picture to draw over.
sidebar:
  order: 13
---

Makers rarely start from nothing: a motor's STEP from a supplier, a part of your own drawn in FreeCAD, a broken part's STL from a model site, a logo as SVG,
a laser file as DXF. Swarf brings each in at its true size, asking nothing but an STL's unit, which an STL never says.

## Import a file

Run **Import… (STEP, FreeCAD, BREP, STL, 3MF, glTF, SVG, DXF, PNG, JPEG)** in the palette and choose the file, or **drop the file on the window**. A new node
appears after the selected one, named after the file, and the message bar says what it became and how it is kept. One
undo takes it out again.

| File | Becomes | Node |
|---|---|---|
| STEP (`.step`, `.stp`) | a solid, each of its solids a body | **Import STEP** |
| FreeCAD (`.FCStd`) | a solid, each solid FreeCAD shows a body | **Import FreeCAD** |
| BREP (`.brep`, `.brp`) | a solid, each of its solids a body | **Import BREP** |
| STL (`.stl`), 3MF (`.3mf`), glTF (`.glb`, `.gltf`) | a mesh, with a report of its health | **Import mesh** |
| SVG (`.svg`), DXF (`.dxf`) | a sketch, to extrude | **Import drawing** |
| PNG (`.png`), JPEG (`.jpg`, `.jpeg`) | a picture to draw over, never part of the model | **Reference image** |
| A font (`.ttf`, `.otf`, `.ttc`) | text in that font, [to emboss or engrave](/swarf/how-to/engrave-or-emboss-text/) | **Text** |

A picture has a page of its own: [Draw over a picture](/swarf/how-to/draw-over-a-picture/).

## STEP: solids like any other

An imported solid is used like a Box: moved, cut from, joined to, filleted, measured and exported. A file of several
solids gives several bodies, listed with the names the file gives them. Its unit is the file's, converted to
millimetres, and the node's result says which it was ("motor.step, in inches, converted to mm"); a file that doesn't say
is read as millimetres, with a warning. What isn't a solid (surfaces, curves) is left out and said, and an assembly's
parts come in where it places them, as bodies of one result.

To bring a part across from Fusion, Onshape or SOLIDWORKS, export it there as STEP:
[bring a part across as STEP](/swarf/how-to/bring-a-part-across-as-step/) says how, and what stays behind. A FreeCAD
document needs no export: import the `.FCStd` itself (below).

## FreeCAD: its final shapes

A FreeCAD document (`.FCStd`) is imported as **its final shapes**: each solid FreeCAD shows comes in as a body, named by
its label in FreeCAD ("Bracket", "Lid"), used like any imported solid. Where several shapes share a label, or one shape
holds several solids, the bodies are numbered ("Plate 1", "Plate 2"), so no two share a name. Its history doesn't come with it: no sketches,
features, constraints or expressions. To change the part, change it in FreeCAD, save, and **Take the new file**.

- **What comes in is what FreeCAD shows.** A PartDesign Body comes in as its result (its Tip); its pads, pockets and
  sketches don't, and one you left shown is named (a sketch or datum plane as not a solid), so you can hide it in
  FreeCAD if you meant it to stay behind. A Part
  workbench shape comes in if it is shown. A shape that is hidden because another uses it (a Cut's
  tool, the sketch an Extrude was made from) is left out without a word, and the message counts them; a hidden shape that
  nothing uses is left out and named, so you can show it in FreeCAD and save if you meant it to come.
- **Where each stands** is FreeCAD's: each shape's placement, and the placement of each container that holds it (an
  **App::Part**, an **Assembly**, or another container that places what it holds), however deeply they nest. A hidden
  container hides what it holds, as in FreeCAD; a plain group doesn't. Its lengths are millimetres, as FreeCAD's always
  are. A shape stored mirrored, scaled, sheared or stretched unevenly (which FreeCAD never writes) is left out and named
  rather than brought in wrong, at the wrong size or at a turn the file doesn't give, and so is one more than 10 km from
  the origin (a site's survey coordinates, say), farther than
  Swarf imports. A solid whose extent Kerf can't work out (a damaged face) comes in, said: where it lies isn't known.
- **Named, every time**, and left out: a **link** (to another FreeCAD document, or within this one, which Swarf doesn't
  place yet) and what a **link group** holds, what **isn't a solid** (a sketch shown, a surface, a wire, or loose faces
  beside a shape's solids), and what **isn't a shape** (a spreadsheet, a drawing page, a mesh). **Colours** are left out and said: Swarf colours bodies by its own palette.
- **A shape FreeCAD didn't finish** is said by name: one changed and not recomputed before saving, or whose last
  recompute failed, comes in as FreeCAD last stored it, with a warning. That counts what it is made from too: a Body
  whose pad you changed, a Cut whose tool you moved, a box whose length a spreadsheet cell drives ("Plate", through
  "Pad"). A shape made from **another FreeCAD document**, directly or through anything it is made from (a
  SubShapeBinder, a link, a spreadsheet cell reading the other file), comes in as last saved here, with a warning naming
  the file: if the other document has changed since, recompute this one in FreeCAD and save. One FreeCAD never worked
  out, or whose stored shape can't be read, is left out. Recompute (Ctrl+R) in FreeCAD and save to bring them in. A
  drawing, a spreadsheet nothing reads, a measurement, or a group or layer left out of date doesn't warn: it can't
  change a solid.
- **A document from a newer FreeCAD** whose format Swarf doesn't know is refused rather than read wrongly; export its
  solids as STEP from FreeCAD instead.

A `.FCStd` is a zip, read with the same care as a 3MF: no more files, bytes or nesting than any real document needs, and
nothing that would lead outside it. Each shape is read by Kerf within limits on what its data can make the reading do,
and one that lists its parts, or its edges' curves, so many times over that reading it would take too long is refused.
Kerf counts what each shape's table lists as it reads it, and what each shape holds is counted as soon as Kerf has read
it, each part counted every place it is used, so an array of arrays comes in (a 20 by 20 array of a 300-face part, or 500 screws with modelled threads), while a document holding
more than 20,000 solids, or more than about a quarter of a million faces of real parts (230,000 to 350,000, depending on
the part; five million faces, edges and other parts, each counted every place it is used), is refused as soon as the
count passes the bound rather than read for minutes; the shapes counted before that point have been read by then, so a
document of heavy shapes can take as long to refuse as they take to read. A STEP of the same solids holds the same
faces, so exporting one doesn't help: split the document in FreeCAD, or copy the parts you need into a document of
their own and import each, and bring one copy of a pattern in and repeat it in Swarf. The placements inside each shape
are counted too, by Kerf as it reads them, and a document whose shapes' placements are far more than FreeCAD writes
(more than two million items together; 20,000 placed copies make about 130,000, a plate of 3,000 holes about 12,000) is
refused the same way; a document of few shapes refused so may be damaged: recompute it in FreeCAD and save, which
writes its placements anew.

The count covers faces, not how detailed their curves are: many copies of a part whose surfaces are very detailed (an
imported logo outline of thousands of points, say) can take minutes to check, and thousands of such copies can take
hours (about a minute and a half for 1,000 copies of a detailed part; 35 minutes for 19,000 copies of a 10,000-point
outline), and so can a few kilobytes made to be slow (hundreds of boxes whose every face and edge is placed by a chain
of hundreds of moves can take minutes). **Cancel** is always heard: it stops the import at any point, Kerf's reading of
a shape included, though inside a single very detailed solid it can take a few seconds, up to about ten, to stop.

## BREP: solids, with no unit or names

A BREP file (`.brep`, `.brp`) is a shape in Open CASCADE's own text format, from FreeCAD, build123d or CadQuery. Its
solids come in as a STEP's do, each a body. The format holds the shape alone, so:

- **It says no unit.** Its numbers are read as millimetres, which those programs work in, and a note gives the size
  read. If it's wrong, **Scale** the part (by 25.4 for inches).
- **It has no names or colours.** Its bodies are listed by number. Where the program can write STEP too, choose that.
- **What isn't a solid is left out and said**: loose faces, shells and curves. A file with no solid at all is refused.
- **A binary BREP is refused**: save it as text, or as STEP.
- **A solid stored inside out is turned round**, with a warning, as in a FreeCAD document. (A
  STEP's is turned round as it is read, without one.)
- **A solid whose faces don't close**, as where one is missing, is refused, naming which. In a FreeCAD document it is left
  out and named, and the rest comes in.

A file that lists its parts so many times over that reading them would take minutes is refused, as a FreeCAD document's
shape is.

## STL: a mesh, cut and joined as its solid

An STL is triangles, and Swarf keeps it as a **mesh**: shown (the view's note says it is a mesh), moved and rotated to
stand where you need it, and measured. Its result is its health: how many triangles, its size, whether it is closed, its
holes, triangles facing the wrong way or crossing each other, and its volume where it encloses one.

A closed mesh is **cut, joined and intersected as the solid it bounds**: give it to a **Cut** as its target or its tool,
to a **Join** or an **Intersect**, as the **Target** of an Extrude, a Revolve or any feature with a Result, to a **Hole**
to drill it, or to a **Mirror** or a pattern to copy it. Kerf checks its triangles exactly and makes the solid, merging
triangles that lie in one plane into a face; the solid is made once, however many nodes take the mesh. A mesh that
bounds no solid is refused on the node that took it, naming the mesh and its file and saying why: "Cut can't take the
mesh "bracket" (bracket.stl) as a solid: it isn't closed (3 open edges), so it bounds no inside." Triangles facing the
wrong way are turned round, and said. A large mesh takes a while (a 100,000-triangle STL cut by a box, about half a
minute): Swarf works on it in the background, and you can go on editing, which stops the work and starts it again.

### Its unit, asked every time

An STL's numbers have no unit: the same file is a 2 mm pin or a 2 inch bracket. A wrong guess is a part 25.4 or 10
times wrong, which you'd rather find now than at the slicer, so **every STL import asks**:

> What unit is bracket.stl in? STL says none. Its largest side is 2 mm in millimetres, 51 mm in inches or 20 mm in
> centimetres. Likely inches.

Choose **Millimetres**, **Inches** or **Centimetres**, or **Cancel** to import nothing. The question gives the part's
size in each, so check it against the part you expect. The first answer is Swarf's guess, and the question says why: the part's size read in the unit you chose last time, and if that is an unlikely
size for a part (smaller than 3 mm or larger than a metre), the first unit that makes it a likely one. Your answer is
the next import's first choice. From the keyboard, Tab goes to the answers (the guess first), Enter takes the one with
the focus, and Esc cancels; a screen reader hears the question with its answers.

To change it later, choose another **Unit** in the inspector (Metres too): an ordinary edit, which one undo puts back. An
STL chosen again with **Choose file…** is asked its unit too, the node's own offered first, as the new file may be in
another.

A mesh whose unit nobody gave (one imported from the command line or by an assistant without `units`) is read as millimetres, its Unit shows **Not given**, and it warns "STL has no unit; … is
read as millimetres. Give `units` to be sure." (`swarf.mesh-unit-assumed`) until a unit is chosen, Millimetres
included. A 3MF says its own unit and a glTF is always in metres, so nothing is asked.

To have the solid as a node of its own (to fillet its edges, say), add **Mesh to solid** after the mesh: each closed
piece becomes a solid of flat faces, a piece facing in the cavity of the one round it. A mesh that bounds no solid is
refused, saying what is wrong; repair it in a mesh program first. **Export as STEP** writes a mesh as its solid, and
refuses the file, naming the mesh, where one bounds none.

## 3MF: meshes, each named

A 3MF (what slicers and model sites share) comes in as a mesh too, on the same terms as an STL: shown, placed and
measured, its health reported, cut and joined as its solid, and **Mesh to solid** for the solid itself. What differs is what the file says for itself:

- **Each part on its build plate is a body**, named as the file names it ("lid", "base"), else after the file and a
  number ("bracket 2"). The health is each body's own, so a hole in the lid is said as the lid's. **Mesh to solid** makes
  a solid of each, named the same.
- **Where each part stands** is the file's: its placing on the plate, and the parts a part is made of, are applied.
- **Its unit** is the file's, converted to millimetres and said ("pair.3mf, in inches, converted to mm"). A file that
  states none is in millimetres, as 3MF says. The inspector's Unit is for an STL only.
- **What isn't triangles is left out and said**: colours and materials, thumbnails, slicer settings, beam lattices and
  slices, and any part the file holds but doesn't place. A file with encrypted content, or one that needs a 3MF
  extension Swarf doesn't know, is refused rather than half read. Parts a slicer keeps in files of their own inside the
  3MF (Bambu Studio and OrcaSlicer do) are read.

A 3MF is a zip of files, so Swarf reads one with care: no more files, bytes, nesting or triangles than any real part
needs (a file made to fill memory is refused at once), and nothing that would lead outside it.

## glTF: a mesh from Blender or the web

A glTF comes in on the same terms as a 3MF: each part its scene shows is a body, named by its node or its mesh, standing
where the scene puts it (moved, turned, scaled or mirrored). glTF has Y up and Swarf has Z up, so it is turned to stand
upright.

- **It is always in metres**, so nothing is asked, and the numbers are converted to millimetres. Some programs write
  millimetres there all the same, which makes a 40 mm part 40 m across: a size smaller than 3 mm or larger than a metre
  is warned of (`swarf.import-gltf-size`). **Scale** the mesh by 0.001 to put it right.
- **Use a `.glb`**, which is one file. A `.gltf` that keeps its triangles in a `.bin` file beside it is refused, as Swarf
  reads only the file it is given; one that holds its own data is read. So is a **compressed** one refused (Draco or
  meshopt): export it without compression.
- **Its looks are left out, and a note says so**: colours, materials, pictures, animations, cameras and lights. Points,
  lines, other scenes and meshes the scene doesn't show are left out with a warning.
- **Parts the file hides are left out**, with a warning that counts them. An extension of glTF that Swarf doesn't read is
  named, as it may change what the file shows: levels of detail, for example, come in side by side.
- **A figure with a skeleton or shape keys** comes in as its triangles are stored, which may not be the pose you see, and
  Swarf warns. Apply the pose in Blender first.

Models made to be looked at are often open or run through themselves. The mesh's health says so, and a mesh that isn't
closed can't be cut or joined.

## SVG and DXF: a sketch

A drawing comes in as a sketch on the XY plane (choose another **Plane** in the inspector), ready to **Extrude**. Every
curve keeps its kind: lines, arcs, circles, ellipses, Béziers and splines. What becomes a face depends on how the file
is drawn:

- **Filled shapes** (an SVG logo): the face is what the file paints. Shapes that overlap are joined, and a shape with a
  hole in it keeps the hole as the file's fill rule says. Where a file fills anything, a shape drawn as a line alone (a
  cut line round an engraving) comes in as a **construction line**, seen and snapped to but never a face, and Swarf says
  how many. Shapes hidden, or whose fill isn't drawn (an opacity of 0), paint nothing.
- **Outlines** (a DXF, or an SVG drawn as lines with no fill, as laser files are): an outline inside another is a hole,
  one inside that a face again, as a cutter reads them. Outlines that cross each other are cut where they cross, each
  piece a face, and Swarf says so. Where separate lines meet three or more at a point (two squares drawn as seven lines,
  the middle once; parts nested on common lines), every area they enclose is a face, and Swarf says where they meet.
- **A shape drawn twice** (common in exported DXF and laser files) comes in once, and Swarf says how many copies it
  dropped. No two faces of an imported drawing ever overlap; if one did, Swarf would say so, with how much.
- **Faces from**, under More options, chooses otherwise: **What is filled** takes only the filled shapes, and **Every
  closed path** takes every closed path, filled or not, one inside another a hole.

A drawing too tangled for Swarf to work out its faces in good time (thousands of crossing lines or overlapping
shapes) is refused at once, saying how tangled it is; simplify it in the program that made it.

Its size is the file's own: an SVG's width and height in
their units (96 pixels to the inch where it gives none), a DXF's `$INSUNITS` (choose its **Unit** under More options if
it says wrongly). Text, images, hatches and dimensions are left out and said; turn text into paths in the program that
made the file to import it. A path whose ends almost meet is left open and the gap is said.

The sketch follows its file. To change a shape, change the file and take the new one, make the drawing editable
(below), or draw over it in a sketch of your own.

## Make a drawing editable

To move a hole, widen a slot or round a corner of an imported drawing in Swarf itself, select its node and choose **Make
editable**: in the palette, on the node's menu (right-click), or under its file in the inspector. The drawing becomes an
ordinary sketch, in the same place, with the same name, and whatever used it now uses the sketch: the model doesn't
change. One undo puts the drawing back. Then draw in it as in any sketch: drag a hole's centre and the plate's hole moves
with it. Only ends that meet in the file are held together, so dragging a corner of an outline moves the sides that
meet there and bends the outline with them; what isn't joined to what you drag stays exactly where it was.

- **Holes stay holes.** The sketch's **Faces from** (under More options) is **Every closed path**, so a curve inside
  another is a hole, as in the drawing: a plate with holes, a letter with its counter. Where the drawing's faces meet
  side by side instead (two squares sharing a side, outlines that cross), it is **Every region**, and a side the file
  draws twice, once for each face, is drawn once. Shapes the drawing unites come in as the outline of the face it makes
  of them.
- **Every curve stays exactly the file's.** A line is a line, an arc an arc, a circle a circle, a whole ellipse an
  ellipse, a Bézier curve or a spline a spline of the same points and degree. Swarf checks this before it changes
  anything: the sketch is solved and compared with the drawing, curve by curve and face by face.
- **Only what the file makes certain is held.** Ends that meet in the file are joined (Coincident), and a line exactly
  level or upright in the file is held Horizontal or Vertical. Nothing else is: no tangents, sizes or positions are
  guessed, so the rest is free to drag, and nothing moves when the sketch is first solved.
- **It no longer follows its file.** The message says so, and so does the undo history. A file kept in the document
  goes with the node, unless another node keeps the same file; a file kept beside the document is left where it is.
- An outline with no fill beside filled shapes stays a construction line, which a sketch leaves out of its result: an
  SVG or DXF export of the sketch doesn't draw it.

Some drawings can't be made editable yet, and Swarf says which and why rather than give another model:

- **Faces that both nest and meet side by side** (two plates with holes touching along a side): neither Faces from
  holds them exactly, and the message says why for each.
- **Filled shapes overlapping round a middle the fill leaves empty** (two filled circles crossing, by the even-odd
  rule; a star's points): the faces meet only at points round a hole no outline of its own bounds, which a sketch can't
  hold.
- **An open line across a face** (or open lines joined into a loop). In a sketch every curve that isn't construction
  divides the areas it crosses, where the drawing keeps its open lines apart from its faces.
- **A curve a sketch can't hold exactly**: an elliptical arc (a sketch holds whole ellipses), a rational spline, a
  spline of degree four or more, a Bézier with one handle pulled back onto its end (one with both is straight, and
  comes in as a line), or a straight Bézier whose handles reach past its ends, so that it runs back over itself. The message names each, where it starts and ends. Swarf never approximates one.
- **More than 2,000 curves**: a sketch solves and draws every curve at each change, which would be slow.

For these, keep the drawing fixed to its file and draw what you want to change in a sketch of your own over it.

## Where the file is kept

A file up to 2 MB is **kept in the document**, so the document travels alone. A larger one is **kept by its path**,
beside the document (`parts/motor.step`), and read from there each time the document opens or reloads (not while it is
open: reload to see a change). The inspector shows which, with **Keep it in the document** for one kept by path; to keep
one in the document by path again, **Choose file…**. In the browser every file is kept in the document.

- **A file that has gone** is the node's error, saying where Swarf looked. Put it back, or **Choose file…**.
- **A file that has changed** since you brought it in is read as it is now, with a warning, until you press **Take the
  new file**.
- **A file outside the document's folder** (`../library/motor.step`) isn't read when the document opens: its node says
  where the document links to, and **Read it** reads it. Swarf remembers that on this computer for this document, so it
  asks once; a document someone sends you asks again.

Swarf reads only the file you chose, and, when a document opens, only the files in its own folder, or the ones outside
it you chose: never a file on another computer (`\\server\share`), never one through a link that leads out of the
folder or to a file of another kind, and nothing a file points to (a STEP that refers to other files, an SVG's linked
images and entities are left out and said). A file Swarf can't read as its kind isn't imported, and nothing of it is
kept.

## From Claude or the command line

`swarf import part.swarf motor.step` imports the same way, as the assistants' `import` tool does; add `--embed yes` or
`--embed no` to choose how the file is kept. No one can be asked an STL's unit there, so give it: `swarf import
part.swarf bracket.stl --units in` (`mm`, `cm`, `m` or `in`; the tool's `units`). Without it, the mesh is read as
millimetres with the warning above, never guessed from its size, so the same file always reads the same way. The
exported C# does the same: `ImportedStl(file, units: "in")`, or without `units` millimetres, keeping the warning; a BREP
is `ImportedBrep(file, "part.brep")`, a STEP `ImportedStep(file, "part.step")`, and a FreeCAD document
`ImportedFreeCad(file, "part.FCStd")`, each refusing what the node refuses, its warnings kept. A file from outside the
document's folder is kept in the document unless you say `--embed no`, so later commands have it. When a command opens a document, its files outside its folder are read
only with `--read-outside yes`.

A document saved straight into your home folder, Desktop, Documents or Downloads asks before reading any file it keeps
by path, as though the file were outside: keep a document and its files in a folder of their own.
