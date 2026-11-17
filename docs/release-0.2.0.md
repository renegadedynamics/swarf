# Plan: Swarf 0.2.0

*First written 17 November 2026, at the owner's request, as 0.1.0 went to its own branch. More will be added as it's
decided.*

## Where things are

- **`main` is 0.2.0.** `release/0.1` holds 0.1.x and takes fixes only. Fixes are merged there first, then the release
  branch is merged into `main` (CLAUDE.md).
- 0.1.0 itself is waiting on the certificates, then rc.3 and the tag ([release-0.1.0.md](release-0.1.0.md)).

## Exploring a large sheet (owner, 17 November 2026)

A model with many groups, lists, ifs and loops is hard to find your way around: every block is always open, and
clicking a group's row shows the row above it. C8 records the decisions.

### Decided

1. **Collapse and expand** a row's blocks. A sheet **opens with every row collapsed**. The folding isn't saved in the
   `.swarf` file (remembering it may come later).
2. **"Object" becomes "Group"** in the app and the guide. The id in files stays `value.object`.
3. **What a parent row shows:**
   - **if and switch:** the result of the branch taken;
   - **loops:** the result of the last pass;
   - **lists:** all the items together, each where it is;
   - **groups:** a setting, **Shows: its last shape** (the default) **or all its shapes**.

   The setting changes only what's shown and exported, not the group's value (it may affect values later).
4. **Export what's shown:** exporting the selected row writes what the view shows for it, including a list's or a
   group's shapes together.

### The work: three pull requests

1. **Collapsing** (the sheet panel):
   - an arrow on each row with blocks, which collapses or expands all of its blocks;
   - **Collapse all** and **Expand all** in the palette;
   - everything starts collapsed when a sheet is opened, made new or loaded as an example;
   - a row added with blocks starts expanded, since you're about to fill it.

   Rows also expand to show you a row inside, whenever something goes to one:
   - a pick in the view, or the row picker;
   - an error's row;
   - Claude selecting a row;
   - undo and redo.

   **Loud:** a collapsed row must still show what's inside it:
   - an error, which it already does through its own value (C8: a failure inside fails the owner). This needs checking
     for every kind of block, including a constrained sketch's dimensions;
   - a row still being worked out;
   - a row marked as the assistant's.

   The state lives in the app's state, beside the selection, so it isn't undone or saved. Tests are headless UI tests,
   and the guide's pages and scenes change where they show blocks. Most scenes should expand what they're showing.
2. **Groups and lists in the view:**
   - rename Object to Group, in the operation's name, the generated names (`group1`), the guide (the "Names and
     objects" page, with its old address sent to the new one), the assistant tools' descriptions and the skill;
   - the group's **Shows** setting, saved in the file as an argument, defaulting to the last shape so 0.1's sheets look
     as they did;
   - a list shows all its items together, and so does a group set to "all its shapes";
   - a list of groups uses each group's setting;
   - a list or group with no shapes falls back to the nearest shape above, as today, saying why;
   - the status line says what's shown ("List holes: 6 items");
   - no picking on a list or group shown whole: the view says to select an item, and a click selects that item's row;
   - export writes what's shown.

   The viewer currently shows one shape a row. It needs to show several, each keeping its own row, for hover and for
   picking in the third PR.
3. **Picking on an item,** only if the second PR shows it's needed: a pick on `holes[2]` writes a selector on
   `holes[2]`'s faces.

### Done

- **Collapsing** (#102, on main through #104).
- **The second pull request, in two:** the rename to Group (#105), then the Shows setting with lists and groups in the
  view and in export. A group showing its last shape shows that row's own shape, so it can still be picked on. Shapes
  shown together are each their own item in the view, keyed by their row, and a click on one selects that row. Export
  writes a Kerf part of them all (a sketch, if they're all sketches). Items no row stands behind (a loop's list) show
  every shape in them, a group's in its properties' order by name, since a group's value keeps no order.

## Later, not yet planned

- Remembering the folding for each sheet.
- A group's setting changing its value: a group set to its last shape usable as a solid.
