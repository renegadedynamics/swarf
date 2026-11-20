---
title: Files
description: The .swarf file keeps your graph; exports give C# code, STL and 3MF for printing, and STEP for other CAD programs.
sidebar:
  order: 9
---

Your design lives in a **`.swarf` file**. Exports turn it into other things: code, meshes for printing, or exact
geometry for another CAD program. They're one-way; the `.swarf` file is the one to keep.

## The .swarf file

A `.swarf` file holds the graph: every node with its name, operation and arguments, the blocks of nodes inside nodes, your
functions, and which nodes refer to which. It's plain text (JSON), so you can read it, compare two versions of it, and
keep it in Git if you use it.

It doesn't hold results. When you open a file, Swarf works every node out again with Kerf, so what you see is always
what the nodes make now.

**Every input that is another node's result is written as a reference to that node,** by an id the node keeps for good
(`"shape": { "node": "mcqe73p2a6" }`), whether it is the node before or one far above. Nothing in the file means "the
node above". So comparing two versions shows every change of input: put a Number between two nodes, and the new node is
all that differs; add a step that takes another's place, and each input it took over shows as a changed line.

**A file never refers to a node that isn't in it.** Deleting a node hands its users on or leaves their inputs
missing, and a missing input is written as what it was (`"length": { "missing": { "was": "plate.length", "deleted":
"plate" } }`), so it opens as the same error it was. A file that does refer to a node, a function's input or a loop
that isn't there (one edited by hand, say) is refused on opening, naming the node and the input. A file that starts
with a byte-order mark, which some Windows editors add, opens as it should; Swarf never writes one.

**A graph saved by Swarf 0.1 opens in every 0.1 release, and gives the same results.** Swarf's tests keep graphs
saved by 0.1 (every example, and every operation as a new node makes it), and every 0.1 build must open them and get
the same solids, sketches and numbers.

**Swarf 0.2 changes the file format, and won't open 0.1's files.** In 0.2, graphs become graphs and nodes become
nodes, in the file as well as on screen, and a 0.1 file is refused with a message saying so, never opened wrongly.
Swarf is young enough that a clean break now is better than carrying the old names for good.

**0.2's file is format 4.** It's being settled so that it can hold steady to 1.0, and files saved by earlier 0.2
builds (format 3) don't open in it either. Until it's settled, a file also records which development build's version
of format 4 it is, and another build refuses it rather than read it wrongly.

**Swarf reads a file strictly.** Anything in it Swarf doesn't know, such as an operation or a setting from a newer
Swarf, or a misspelt field in a file edited by hand, is refused with a message naming it and where it is. Nothing is
skipped quietly, since a file read with a part left out would be a different model shown as if it were the same.

A choice, such as an extrusion's Result, is kept by a short key (`"choice": "join"`) rather than the words you see
(*Join*), so the words can change without breaking any file.

A number is kept as you typed it, with its unit: `{"number": 1.5, "unit": "in"}`, and a plain number, such as a count,
with none. A number typed without a unit was given one as you typed it, so the file never holds a number that could be
read as two different sizes. The document's length unit is in its `"settings"`. A vector is three numbers, each kept as
a number is, so any of them can be an expression; a sketch's points, where you drew them, are two numbers in
millimetres on its plane.

A file saved by a newer Swarf than yours says so, and asks you to update, rather than opening wrongly.

## Saving

**Save** (Ctrl+S, Cmd+S on a Mac) writes to the file you opened or last saved; **Save as…** (Ctrl+Shift+S) asks where.
Before **New graph** or **Open…** throws away unsaved changes, Swarf asks first. Closing Swarf with unsaved changes
asks whether to **Save** them, **Don't save**, or **Cancel** and keep working.

## Recent files

On the desktop, the ten files you last opened or saved are kept, newest first. The palette has each as **Open recent:**
and the file's name, with its folder beside it so two files of one name can be told apart; type "recent" to see them.
The welcome panel (**Welcome** in the palette) lists the latest five. A file that has been moved, renamed or deleted
is marked missing; choosing it says so and offers to take it off the list, as does the **×** beside it on the welcome.

The web app has no recent files: a browser doesn't give Swarf a file's place to open it by again.

## If Swarf closes without saving

While a graph has unsaved changes, Swarf keeps a **recovery copy** of it, a second after you stop changing it. It never
writes to your own file: only **Save** does that. Saving, or closing and choosing **Don't save**, removes the copy.

If Swarf crashes, or the power goes, it offers the copy back the next time it starts, under **Recovered work** at the
top of the sidebar: the file's name, when it was last changed, and **Restore it**, **Discard it** or **Decide next
time**. Nothing is restored or thrown away until you choose. A restored graph is unsaved, as it was, and saving it writes
to its file. If the file has changed on disk since (another program, or the `swarf` command line, saved it), the offer
says so in amber, since restoring and saving would replace those changes; **Save as…** keeps both. If the file has
gone, or can't be read, the copy opens as a new graph, to save somewhere, and Swarf says why.

**Discard it** doesn't delete the copy straight away: it moves it to a `discarded` folder (in the web app, your
browser's storage) for 30 days, and says where, in case you change your mind. A copy this Swarf can't read (one saved
by a newer Swarf, say) says why, and **Show the file** opens its folder.

On the desktop the copies are files in the `recovery` folder beside Swarf's preferences: `~/Library/Application
Support/Swarf/recovery` on a Mac, `%LOCALAPPDATA%\Swarf\recovery` on Windows, `~/.local/share/Swarf/recovery` on Linux.
Each open graph has its own, so two Swarf windows never write over each other's, and a Swarf starting while another
runs says how many copies the other is using rather than offering them. In the web app each tab keeps its own copies
in your browser, and a tab still open keeps its copies from being offered in another; a browser too old for this is
said to share them.

If a copy can't be written (the disk is full, the folder can't be written to, or the graph can't be written as a file),
Swarf says so in amber, with the reason, and keeps the last copy it could write. It says it once for each reason, and
again once it works. Save your work to a file then.

On the desktop, Swarf watches the open file. If something else changes it, such as the `swarf` command line or Claude
working on the file, Swarf offers to **Reload** it (undo takes you back) or **Keep mine**.

In the web app, Open and Save use your browser's own file dialogs. Firefox and Safari have no dialog for saving:
there, Save and the exports download the file, to wherever your browser puts downloads, and saving again downloads it
again. Closing the tab with unsaved changes asks first; save to keep your work.

## Exporting as C#

**Export as C#…** in the palette writes the graph as a C# file using Kerf.Modeling, the library Swarf is built on. It's
meant to be read: one node is one line of code, named as the node is, with each input written by the name of the node
it uses; a block is a C# block, and a loop a `for` loop over a variable that starts as the loop's From; a function is a
method; the graph's parameters are the method's arguments, with their values as defaults. A named graph might export as:

```csharp
double width = 40.0;
Part basePlate = new Box(width, 20.0, 10.0);
ShapeList<Edge> topEdges = basePlate.Edges().GroupBy(Axis.Z).Last();
```

Numbers are in millimetres and degrees, as Kerf takes them, whatever unit you typed: a length typed as `2 in` is written
`50.8 /* 2 in */`, with what you typed beside it.

The code gives the same result as the graph, and a node that fails in the graph fails the same way in the code. Use it
to learn Kerf, to put a part into a program of your own, or to generate many variants. Swarf can't read C# back into a
graph.

## Exporting for printing and other CAD

The palette has three more exports. Each writes the **graph's result**: its last top-level node, as the C# export
returns, whichever node is selected.

| Export | For | What it holds |
| --- | --- | --- |
| **Export as STL…** | 3D printing | A mesh of triangles, in millimetres. Needs a solid. |
| **Export as 3MF…** | 3D printing | A mesh with its units recorded, so a slicer can't mistake its size. Needs a solid. |
| **Export as STEP…** | Other CAD programs | Exact geometry, curves and all. A solid or a sketch. |

If the last node failed, or is still being worked out, or isn't a shape the format takes (a number, say), the export
says so in the banner and writes nothing. If Kerf warns while meshing, the banner says so in amber with the file's
name. To export one part of a graph, end the graph with that part.

Importing STEP or STL files isn't possible yet.

## Assistants' marks

When Claude (or another assistant) adds or changes nodes, through Swarf's chat panel, Claude Desktop or Claude Code,
each node it touched shows a small **sparkles mark** beside its name. The marks are saved in the file, so you can review
the changes later.

A mark goes when you edit the node, or click **Accept** in the inspector to keep it as it is. **Accept the assistant's
changes** in the palette accepts them all. Every assistant edit is a step you can undo, like your own.

![A graph with three nodes showing the sparkles mark, one selected, the inspector showing "Added or changed by an assistant" with the Accept button.](../../../assets/generated/screens/assistant-marks.png)
