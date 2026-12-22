---
title: Bring a part across as STEP
description: Export a part as STEP from Fusion, Onshape, SOLIDWORKS or FreeCAD and import it in Swarf, knowing that its history stays behind.
sidebar:
  order: 14
---

A part you made in another CAD program can come into Swarf as **STEP**, the file nearly every CAD program reads and
writes. It holds the part's exact shape: flat faces stay flat and round holes stay round, at the part's true size.

**Its history doesn't come with it.** STEP holds the finished solid, not the steps that made it: no timeline or feature
tree, no sketches, no sizes you named, no constraints. In Swarf the part is one solid you can cut, join, fillet, drill,
measure and export, but to make it 5 mm wider you change it in the program that made it and bring it across again, or
build the change in Swarf on top (a Cut, an Extrude of a face). To change it freely in Swarf, model it again there,
using the imported part to measure from.

These programs change their menus from time to time: if an entry isn't where this page says, look for **Export** in
the file menu, or in the menu a right-click opens on the part.

## From Fusion

Open the design, then **File** › **Export**, choose **STEP** as the type, choose where to save it, and export. It
exports the design as a whole. To bring across one part alone, right-click its component in the **Browser** and
export that as STEP; a body on its own needs a component of its own first.

## From Onshape

Right-click the **Part Studio's tab** at the bottom of the window and choose **Export**, or right-click one part in the
**Parts list** to export it alone. Choose **STEP** as the format, and download the file.

## From SOLIDWORKS

Open the part, then **File** › **Save As**, and in **Save as type** choose a STEP type (AP214 is a good choice where
it's offered). Save.

## From FreeCAD

Select what to export in the tree: for a part made in PartDesign, its **Body**, not one of its features. Then **File** ›
**Export…** (**Ctrl+E**), choose a STEP type in the list of file types, and save. Only what's selected is exported.

Swarf also imports a FreeCAD document (`.FCStd`) directly, as the solids it shows, each named by its label: no export
needed ([importing](/swarf/how-to/importing/#freecad-its-final-shapes)). STEP is the way where you want only what you
select, or a link to another document placed.

## Into Swarf

Run **Import… (STEP, FreeCAD, BREP, STL, 3MF, glTF, SVG, DXF, PNG, JPEG)** in the palette (**Ctrl+K**, **Cmd+K** on a Mac) and choose the
file, or drop it on Swarf's window. An **Import STEP** node appears after the selected node, named after the file, and
the message bar says what it became. One undo takes it out again.

- **Each solid in the file is a body**, named as the file names it. An assembly's parts come in where it placed them.
- **Its unit is the file's**, converted to millimetres, and the node says which it was ("bracket.step, in inches,
  converted to mm"). A file that doesn't say is read as millimetres, with a warning.
- **What isn't a solid** (surfaces, curves) is left out, and Swarf says so: export solids.
- **Which way is up** is the other program's. Swarf is Z up; a part from a program that is Y up (SOLIDWORKS, or Fusion
  set to Y up) may come in lying on its back. Add a [Rotate](/swarf/reference/operations/placing/op-rotate/) after it,
  or, for printing, choose the face to put on the bed.
- **The file is kept** in the document if it's up to 2 MB, else by its path beside the document. To bring a new version
  across, choose it with **Choose file…** in the inspector; a file kept by its path that you export over is read as it
  is now when the document opens or reloads, with a warning until you press **Take the new file**.

[Importing](/swarf/how-to/importing/#step-solids-like-any-other) has the rest: where the file is kept, and the command
line.

## Then work on it

An imported part is a solid like a Box. Pick its faces and edges in the view to fillet, chamfer, shell or extrude
them; pick a flat face for **Sketch here** (**Shift+S**) or **Hole here** (**H**); cut and join other solids with it.
Each of those is a node after the import, kept as a [selector](/swarf/concepts/picking-and-selectors/), so when you
bring across a new version of the part, Swarf works them out again on it, and warns where one no longer finds what it
did.

Fusion, Onshape, SOLIDWORKS, FreeCAD and the other programs named here are trademarks of their owners; Swarf isn't
connected with them.
