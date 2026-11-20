---
title: Export for 3D printing and other CAD
description: Write the graph's result as STL or 3MF for a slicer, as STEP for other CAD programs, or as C# code.
sidebar:
  order: 12
---

Swarf writes the graph's result to a file for a slicer, another CAD program, or your own code. Every export is in the
palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac, or **Space**).

## Which result is exported

The **selected node's** result, when it's a solid (or, for STEP, a sketch too): select a part on the way to the graph's
result, or one of several parts the graph makes, and export it. Otherwise, with no node selected or a node selected that
isn't a shape, the graph's result: the **last node** of the graph, at the top level. A selected list or group writes
what the view shows for it: a list's shapes together, a group's shape. The banner names the node it wrote,
as in "Exported Bracket's result as Bracket.stl.", so you can tell which one it was.

## For 3D printing: STL or 3MF

Run **Export as STL… (for 3D printing)** or **Export as 3MF… (for 3D printing)**, and choose where to save. Both are
meshes, in millimetres; 3MF also records the unit, so a slicer can't mistake it, and STL doesn't. Most slicers take
either. When it's done, the banner says "Exported … as …".

### How fine the mesh is

A mesh is flat facets standing in for curved faces. Each document says how fine: a **tolerance**, how far a facet may
stand off the true surface (0.02 mm, a fiftieth of a millimetre, to start), and an **angle**, how far the facets may
turn from one to the next along a curve (15° to start). With no node selected, both are under **This document** in the
inspector; changing one is an edit to the document, which Undo takes back, and every export of it, yours or an
assistant's, is made to them.

No facet stands further off than the tolerance. The version of Kerf this Swarf is built on can't be given a tolerance
in millimetres, only one in proportion to the size of the part, so Swarf gives it the tolerance over the part's largest
size. Large curves come out exactly fine enough; small ones come out much finer than they need: on a 1 m part, a 3 mm
hole's rim is meshed with about 250 facets. So an STL or 3MF of a large part with small holes can be five to ten times
the size it need be. Slicers take it, more slowly. If a file is too large, raise the tolerance (0.05 mm is still finer
than a printer lays down).

![The palette open with "export" typed, showing the STL, 3MF, STEP and C# export commands.](../../../assets/generated/screens/export-palette.png)

## For other CAD programs: STEP

Run **Export as STEP… (for other CAD programs)**. STEP holds the exact geometry, not a mesh, so curved faces stay
curved in FreeCAD, Fusion, Onshape and other CAD programs. STEP can also hold a sketch.

## As C# code

Run **Export as C#…**. Swarf writes the graph as one C# class over Kerf.Modeling (on nuget.org), named after the file:
each node a statement, named as the node is, and a method that returns the last node's result. The graph's parameters
become the method's parameters, in the graph's order. Lengths are written in millimetres, with what you typed beside
any other unit (`50.8 /* 2 in */`). The C# gives the same result as the graph, which the tests check. The
[reference](/swarf/reference/operations/) shows each operation's C#.

## From the command line

`swarf export FILE stl --out PATH` (or `3mf`, `step`, `csharp`) does the same without opening Swarf. See
[the command line](/swarf/reference/command-line/).

## If it goes wrong

- **"The graph's result, node 5, failed: …":** the last node has an error, and no solid node is selected. Fix it first;
  the message repeats the node's error.
- **"The graph's result, node 4, is 10 mm; STL mesh needs a solid":** the last node isn't a solid. STEP takes a sketch
  too.
- **"… is still being worked out; try again when it's done":** a node is still running. Wait for it, then export again.
- **"The graph has no nodes, so there's nothing to export."**
- **A warning after the file's name**, with Kerf's own words after "Kerf:": the file was written, but Kerf found
  something worth checking, such as a mesh it had trouble with. Look at the file before printing.
