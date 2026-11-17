---
title: Files
description: The .swarf file keeps your sheet; exports give C# code, STL and 3MF for printing, and STEP for other CAD programs.
sidebar:
  order: 8
---

Your design lives in a **`.swarf` file**. Exports turn it into other things: code, meshes for printing, or exact
geometry for another CAD program. They're one-way; the `.swarf` file is the one to keep.

## The .swarf file

A `.swarf` file holds the sheet: every row with its name, operation and arguments, the blocks of rows inside rows, your
functions, and which rows refer to which. It's plain text (JSON), so you can read it, compare two versions of it, and
keep it in Git if you use it.

It doesn't hold results. When you open a file, Swarf works every row out again with Kerf, so what you see is always
what the rows make now.

**A sheet saved by Swarf 0.1 opens in every 0.1 release, and gives the same results.** Swarf's tests keep sheets
saved by 0.1 (every example, and every operation as a new row makes it), and every 0.1 build must open them and get
the same solids, sketches and numbers.

**Swarf 0.2 changes the file format, and won't open 0.1's files.** In 0.2, sheets become graphs and rows become
nodes, in the file as well as on screen, and a 0.1 file is refused with a message saying so, never opened wrongly.
Swarf is young enough that a clean break now is better than carrying the old names for good.

A file saved by a newer Swarf than yours says so, and asks you to update, rather than opening wrongly.

## Saving

**Save** (Ctrl+S, Cmd+S on a Mac) writes to the file you opened or last saved; **Save as…** (Ctrl+Shift+S) asks where.
Before **New sheet** or **Open…** throws away unsaved changes, Swarf asks first.

On the desktop, Swarf watches the open file. If something else changes it, such as the `swarf` command line or Claude
working on the file, Swarf offers to **Reload** it (undo takes you back) or **Keep mine**.

In the web app, Open and Save use your browser's own file dialogs. Firefox and Safari have no dialog for saving:
there, Save and the exports download the file, to wherever your browser puts downloads, and saving again downloads it
again. While a sheet has unsaved changes, the web app keeps a copy in your browser and offers it back on your next
visit, and closing the tab asks first; save to keep your work.

## Exporting as C#

**Export as C#…** in the palette writes the sheet as a C# file using Kerf.Modeling, the library Swarf is built on. It's
meant to be read: one row is one line of code, named as the row is; a block is a C# block; a function is a method; the
sheet's parameters are the method's arguments, with their values as defaults. A named sheet might export as:

```csharp
double width = 40.0;
Part basePlate = new Box(width, 20.0, 10.0);
ShapeList<Edge> topEdges = basePlate.Edges().GroupBy(Axis.Z).Last();
```

The code gives the same result as the sheet, and a row that fails in the sheet fails the same way in the code. Use it
to learn Kerf, to put a part into a program of your own, or to generate many variants. Swarf can't read C# back into a
sheet.

## Exporting for printing and other CAD

The palette has three more exports. Each writes the **sheet's result**: its last top-level row, as the C# export
returns, whichever row is selected.

| Export | For | What it holds |
| --- | --- | --- |
| **Export as STL…** | 3D printing | A mesh of triangles, in millimetres. Needs a solid. |
| **Export as 3MF…** | 3D printing | A mesh with its units recorded, so a slicer can't mistake its size. Needs a solid. |
| **Export as STEP…** | Other CAD programs | Exact geometry, curves and all. A solid or a sketch. |

If the last row failed, or is still being worked out, or isn't a shape the format takes (a number, say), the export
says so in the banner and writes nothing. If Kerf warns while meshing, the banner says so in amber with the file's
name. To export one part of a sheet, end the sheet with that part.

Importing STEP or STL files isn't possible yet.

## Assistants' marks

When Claude (or another assistant) adds or changes rows, through Swarf's chat panel, Claude Desktop or Claude Code,
each row it touched shows a small **sparkles mark** beside its name. The marks are saved in the file, so you can review
the changes later.

A mark goes when you edit the row, or click **Accept** in the inspector to keep it as it is. **Accept the assistant's
changes** in the palette accepts them all. Every assistant edit is a step you can undo, like your own.

![A sheet with three rows showing the sparkles mark, one selected, the inspector showing "Added or changed by an assistant" with the Accept button.](../../../assets/generated/screens/assistant-marks.png)
