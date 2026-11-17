---
title: Importing
description: Swarf 0.1 can't import STEP, STL or other CAD files yet; what you can open instead.
sidebar:
  order: 13
---

**Swarf 0.1 can't import STEP or STL files yet**, nor 3MF, DXF, SVG or files from other CAD programs. There's no
import command in the palette, and no operation that reads a file. Every part in Swarf is made from its nodes.

## What you can open

- **Swarf graphs** (`.swarf` files): **Open…** in the palette, or **Ctrl+O**. A graph is plain text, so you can keep
  it in Git, compare versions, and share it.
- **The example:** run **Example: a bracket** in the palette for a graph to try.

## If you have a STEP or STL file

- **Model it again in Swarf.** For a simple part, measure the file in the program that made it, or in a slicer, and
  build it from nodes. A model made of nodes can be changed later, which an imported mesh can't.
- **Work on it in C#.** Kerf, the CAD kernel under Swarf, can read STEP and STL files in your own C# program, through
  Kerf.Modeling on nuget.org. Swarf's [C# export](/swarf/how-to/export-for-3d-printing-and-other-cad/) gives you a
  starting point that already uses Kerf.Modeling. The export only goes one way: Swarf can't read C# back into a graph.

Exporting works: see [Export for 3D printing and other CAD](/swarf/how-to/export-for-3d-printing-and-other-cad/) for
STL, 3MF, STEP and C#.
