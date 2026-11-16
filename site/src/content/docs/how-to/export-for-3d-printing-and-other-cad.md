---
title: Export for 3D printing and other CAD
description: Write the sheet's result as STL or 3MF for a slicer, as STEP for other CAD programs, or as C# code.
sidebar:
  order: 11
---

Swarf writes the sheet's result to a file for a slicer, another CAD program, or your own code. Every export is in the
palette (**Ctrl+K**, or **Space**).

## Which result is exported

The **selected row's** result, when it's a solid (or, for STEP, a sketch too): select a part on the way to the sheet's
result, or one of several parts the sheet makes, and export it. Otherwise, with no row selected or a row selected that
isn't a shape, the sheet's result: the **last row** of the sheet, at the top level. The banner names the row it wrote,
as in "Exported Bracket's result as Bracket.stl.", so you can tell which one it was.

## For 3D printing: STL or 3MF

Run **Export as STL… (for 3D printing)** or **Export as 3MF… (for 3D printing)**, and choose where to save. Both are
meshes, in millimetres; 3MF also records the unit, so a slicer can't mistake it, and STL doesn't. Most slicers take
either. When it's done, the banner says "Exported … as …".

![The palette open with "export" typed, showing the STL, 3MF, STEP and C# export commands.](../../../assets/generated/screens/export-palette.png)

## For other CAD programs: STEP

Run **Export as STEP… (for other CAD programs)**. STEP holds the exact geometry, not a mesh, so curved faces stay
curved in FreeCAD, Fusion, Onshape and other CAD programs. STEP can also hold a sketch.

## As C# code

Run **Export as C#…**. Swarf writes the sheet as one C# class over Kerf.Modeling (on nuget.org), named after the file:
each row a statement, named as the row is, and a method that returns the last row's result. The sheet's parameters
become the method's parameters. The C# gives the same result as the sheet, which the tests check. The
[reference](/swarf/reference/operations/) shows each operation's C#.

## From the command line

`swarf export FILE stl --out PATH` (or `3mf`, `step`, `csharp`) does the same without opening Swarf. See
[the command line](/swarf/reference/command-line/).

## If it goes wrong

- **"The sheet's result, row 5, failed: …":** the last row has an error, and no solid row is selected. Fix it first;
  the message repeats the row's error.
- **"The sheet's result, row 4, is 10 mm; STL mesh needs a solid":** the last row isn't a solid. STEP takes a sketch
  too.
- **"… is still being worked out; try again when it's done":** a row is still running. Wait for it, then export again.
- **"The sheet has no rows, so there's nothing to export."**
- **"Kerf warns: …"** after the file's name: the file was written, but Kerf found something worth checking, such as a
  mesh it had trouble with. Look at the file before printing.
