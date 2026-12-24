---
title: Files
description: The .swarf file keeps your graph; exports give C# code, STL and 3MF for printing, glTF to show it, and STEP and BREP for other CAD programs.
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

**The file is format 4, and Swarf won't open earlier files.** A file from before 0.12.0 in an older format (1 to 3)
is refused with a message saying which format it is, never opened wrongly; nothing converts it. Format 4 is still being
settled, and is fixed at 1.0. Until then a file also records which draft of format 4 it is, and a version of Swarf that
reads another draft refuses it rather than read it wrongly.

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

**A selector is written as what it is:** whether it selects edges or faces, the shape it selects them of, its steps,
and what it selected when it was made ([picking and selectors](/swarf/concepts/picking-and-selectors/)). A Fillet of
a plate's upright edges:

```json
{ "id": "j6dfdd3zv5", "name": "rounded", "operation": "op.fillet",
  "arguments": {
    "edges": { "select": "edges", "of": { "node": "mcqe73p2a6" },
               "steps": [ { "step": "parallel", "to": { "axis": "Z" } } ],
               "expect": { "count": 4, "types": ["line"],
                           "shape": {"at": [0, 0, 0], "size": [80, 50, 8]},
                           "elements": [
                             {"type": "line", "at": [-40, -25, 0], "size": [0, 0, 8]},
                             {"type": "line", "at": [-40, 25, 0], "size": [0, 0, 8]},
                             {"type": "line", "at": [40, -25, 0], "size": [0, 0, 8]},
                             {"type": "line", "at": [40, 25, 0], "size": [0, 0, 8]}
                           ] } },
    "radius": { "number": 6, "unit": "mm" } } }
```

The Fillet has no `"shape"`: it works on the solid its edges are of, the selector's `"of"`, so the two can't
disagree. The steps are data, each an object (`type`, `parallel`, `group` or `numbered`), not text. `"expect"` is what
the selector selected when made: how many, of which kinds, the box round the solid it selected of, and each edge or
face, its kind, where it was (`"at"`, its centre) and its size, in millimetres, one to a line (beyond 256, only the
box round them all, `"box"`); for one flat face, its frame too.
Neither `"steps"` nor `"expect"` is ever left out: a selector with no rule yet has `"steps": "unset"`, and one that
remembers nothing has `"expect": "unset"`, which Swarf fills in as soon as it can work the selector out. Filling it
in isn't a change to your document: opening such a file doesn't mark it as changed, and what was filled in is written
the next time you save. Which group a group step takes is written as any input is, `"take": { "number": -1 }`, so it
can be a Number node or a loop's pass. An Edges or a Faces node holds one selector, under `"select"`.

Until this build's draft of format 4, the same Fillet held its solid twice, once as its own shape and once inside the
selector, with the steps as text and what it selected often empty:

```json
"arguments": {
  "shape": { "node": "mcqe73p2a6" },
  "edges": { "call": "select.edges", "arguments": {
               "shape": { "node": "mcqe73p2a6" },
               "steps": { "text": ".ParallelTo(Axis.Z)" },
               "fingerprint": { "text": "" } } },
  "radius": { "number": 6, "unit": "mm" } }
```

A file written that way is from before 0.12.0, and is refused as any other draft is.

A file in a newer format than your Swarf reads says so, and asks you to update, rather than opening wrongly.

## Saving

**Save** (Ctrl+S, Cmd+S on a Mac) writes to the file you opened or last saved; **Save as…** (Ctrl+Shift+S) asks where
([every key](/swarf/reference/shortcuts/)).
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
Part rounded = Losses.Fillet(basePlate, topEdges, 2.0);
```

Kerf's `Fillet` takes the solid and its edges; the graph's Fillet takes only the edges, which know their solid, and
the export writes that solid for it. `Losses.Fillet`, written beneath, calls Kerf's and keeps what Kerf warns of it, and what Swarf does, as Swarf shows it on the node: a
program's warnings, Swarf's own checks' and Kerf's, are in `Model.Warned.Said` once it has run. Where a selection passes through a function, a list, a group, a branch of an If
or a loop, the code carries the solid with it, as a pair, `(ModelShape Of, ShapeList<Edge> Items)`.

Numbers are in millimetres and degrees, as Kerf takes them, whatever unit you typed: a length typed as `2 in` is written
`50.8 /* 2 in */`, with what you typed beside it.

The code gives the same result as the graph, and a node that fails in the graph fails the same way in the code. Use it
to learn Kerf, to put a part into a program of your own, or to generate many variants. Swarf can't read C# back into a
graph.

## Exporting for printing, cutting and other CAD

The palette has seven more exports. A mesh, STEP or BREP writes the **selected node's** solid (or, for STEP and BREP, its sketch), and a
selected group or list writes what the view shows for it; with no such node selected, it writes the **graph's
result**, its last top-level node, as the C# export returns. SVG and DXF write the selected sketch, or the one flat
face picked. The banner says which node it wrote, and what the file holds. A body hidden in the view is left out, and
that is said.

| Export | For | What it holds |
| --- | --- | --- |
| **Export as 3MF…** | 3D printing | A mesh, each body its own named object, with its units recorded. Needs a solid. |
| **Export as STL…** | 3D printing | A mesh of triangles, all bodies together, in millimetres. Needs a solid. |
| **Export as STEP…** | Other CAD programs | Exact geometry, curves and all. A solid or a sketch. |
| **Export as BREP…** | FreeCAD, build123d, CadQuery | The same exact geometry in Open CASCADE's text format, with no unit, names or colours. |
| **Export as glTF…** | Web pages, presentations, Blender | The same triangles as a 3MF, each body with its name and a colour, in a `.glb`. Needs a solid. |
| **Export as SVG…** | Laser and vinyl cutters, templates | A sketch's or a flat face's outline at true size, in millimetres. |
| **Export as DXF…** | Laser cutters, other CAD programs | The same outline as lines, arcs, circles, ellipses and splines. |

On the desktop, **Open in slicer** exports a 3MF and opens it in your slicer. How fine a mesh is, and the rest, is in
[Export for 3D printing and other CAD](/swarf/how-to/export-for-3d-printing-and-other-cad/).

If the node failed, or is still being worked out, or isn't a shape the format takes (a number, say), the export
says so in the banner and writes nothing. Whatever is worth knowing about a file written (a mesh Kerf had trouble with,
a curve written as points) is said in amber with the file's name, each with its code. To export one part of a graph,
select it first.

A STEP, STL, SVG or DXF file is brought in by **Import…** or by dropping it on the window: see
[importing](/swarf/how-to/importing/). A document that imports a file keeps it in itself (up to 2 MB) or by its path
beside it, and reads it from there each time it opens.

## Assistants' marks

When Claude (or another assistant) adds or changes nodes, through Swarf's chat panel, Claude Desktop or Claude Code,
each node it touched shows a small **sparkles mark** beside its name. The marks are saved in the file, so you can review
the changes later.

A mark goes when you edit the node, or click **Accept** in the inspector to keep it as it is. **Accept the assistant's
changes** in the palette accepts them all. Every assistant edit is a step you can undo, like your own.

![A graph with three nodes showing the sparkles mark, one selected, the inspector showing "Added or changed by an assistant" with the Accept button.](../../../assets/generated/screens/assistant-marks.png)
