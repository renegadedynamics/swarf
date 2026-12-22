---
title: Questions and answers
description: Short answers to common questions about Swarf, Kerf, files and working offline.
sidebar:
  order: 3
---

## Is Swarf free?

Yes. Swarf is free and open source, under the [Apache 2.0 licence](https://github.com/renegadedynamics/swarf/blob/main/LICENSE).
You can use it for anything, including things you sell, and its source is on
[GitHub](https://github.com/renegadedynamics/swarf). Kerf's kernel, which it uses, is under the LGPL 2.1 with Open
CASCADE's exception; the [NOTICE](https://github.com/renegadedynamics/swarf/blob/main/NOTICE) file has the details.
The desktop app keeps Kerf's kernel in files of its own; the web app is compiled ahead of time, with the kernel inside
it. Either can be rebuilt with a changed Kerf: **About Swarf** links to the exact source your copy was built from, and
the README says [how to rebuild it](https://github.com/renegadedynamics/swarf#building-with-a-changed-kerf).

The one thing that can cost money is Swarf's own chat panel, which uses your Anthropic API key, paid per use. You
don't need it to use Swarf.

## What is Kerf?

[Kerf](https://github.com/renegadedynamics/kerf) is the CAD engine underneath Swarf: the part that actually makes the
solids, works out fillets and cuts, and writes STL, 3MF, glTF, STEP and BREP files. It's a C# library, a port of build123d and of
the Open CASCADE kernel. Swarf's graph is a friendly way to drive it, and the
[C# export](/swarf/concepts/files/#exporting-as-c) gives you the same model as Kerf code. When an operation fails,
Swarf says why in its own words, with Kerf's own beneath, marked "Kerf:".

## Can I import STEP or STL files?

Yes: **Import…** in the palette, or drop the file on the window. STEP and BREP come in as solids you can cut and
fillet; STL, 3MF and glTF as a mesh, shown with a report of its health, which is cut and joined as the solid it bounds
where it is closed; SVG and DXF as a sketch to extrude. See [importing](/swarf/how-to/importing/).

## Where are my files?

Wherever you save them. Swarf doesn't keep a library of its own: a graph is a `.swarf` file you save with **Save**
(Ctrl+S, or Cmd+S on a Mac) and open with **Open…** (Ctrl+O; [every key](/swarf/reference/shortcuts/)), like a document in any other program. Exports go wherever you choose.

In the web app, your files stay on your computer: they're opened and saved through your browser, and nothing is sent
to Swarf. See [files](/swarf/concepts/files/).

## Does Swarf work offline?

The desktop app does, completely, and this guide comes with it: **F1** opens the copy installed with the app, so it
always matches your version. Only the chat panel needs the internet, to reach Anthropic. The web app needs a
connection to load.

## Which computers does it run on?

- **The desktop app:** Windows (x64), with an installer; macOS on Apple silicon and on Intel, each with an installer
  package of its own; and Linux (x64), as an AppImage. All are on the
  [releases page](https://github.com/renegadedynamics/swarf/releases), and [installing Swarf](/swarf/start/install/)
  says which to take. The Linux and Intel Mac packages are new, and so far tried only by the release's automatic
  checks.
- **The web app** runs in a recent Chrome, Edge, Firefox or Safari with WebGL 2, on any system, by invitation while
  it's in beta. It's compiled ahead of time, so it works out shapes three to five times slower than the desktop app
  rather than twenty; see [troubleshooting](/swarf/help/troubleshooting/#the-web-app-wont-start-or-runs-slowly).
- **The `swarf` command line** comes with the desktop app, and each release has it on its own for Windows (x64),
  macOS (Apple silicon and Intel) and Linux (x64).
- **The VS Code extension,** which shows models made by your own C# programs beside the code, isn't published yet.

**On Linux,** the AppImage needs a desktop that runs X11 programs (a Wayland desktop runs it through XWayland, as most
do) and OpenGL 3.3, which any graphics driver of the last ten years has. For Claude Code, use the `swarf` command line
released on its own (see [Swarf with Claude Code](/swarf/claude/claude-code/)). You can also build the desktop app
from its source: the [README](https://github.com/renegadedynamics/swarf#building) says how.

## Can Claude help me design?

Yes: through Swarf's own chat panel with your API key, or with Claude Desktop or Claude Code, which work on the graph
open in Swarf, or on `.swarf` files. Claude's changes are marked in the graph until you accept them, and each one can
be undone. See [assistants' marks](/swarf/concepts/files/#assistants-marks).
