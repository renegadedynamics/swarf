---
title: Troubleshooting
description: What to do when Swarf won't start, the web app won't run, a fillet or chamfer refuses, or the view is blank.
sidebar:
  order: 1
---

## Windows warns when you first run Swarf

Windows SmartScreen may show **"Windows protected your PC"** the first time you run a program it hasn't seen many
people run, which is often the case for a young open-source project. If you downloaded Swarf from its
[releases page on GitHub](https://github.com/renegadedynamics/swarf/releases), click **More info**, check the
publisher and file name, then **Run anyway**. Windows remembers your choice for that file.

If you got Swarf from anywhere else, don't run it: download it again from the releases page.

## macOS won't open Swarf

macOS's Gatekeeper may refuse to open a program it can't check, saying it "can't be opened" or that Apple "cannot
check it for malicious software". If you downloaded Swarf from its releases page:

1. Try to open it once, and dismiss the message.
2. Open **System Settings**, then **Privacy & Security**, and scroll down to the security section.
3. Click **Open Anyway** beside the message about Swarf, and confirm.

On older versions of macOS, Control-click (or right-click) the app, choose **Open**, then **Open** again. Either way,
macOS remembers your choice.

If macOS says Swarf **isn't supported on this Mac**, you have the package for Apple silicon on an Intel Mac. If Swarf
starts but says it's the Intel version running through Rosetta, you have the Intel package on Apple silicon. Either
way, install the other package (see [which Mac package](/swarf/start/install/#which-mac-package)): it replaces this
one, and keeps your preferences and files.

## Swarf won't start on Linux

- **"Permission denied", or nothing happens:** the AppImage isn't executable yet. Run
  `chmod +x Swarf.AppImage`, or tick **Allow executing file as program** in its properties.
- **It says it needs FUSE** ("AppImages require FUSE to run"): install your distribution's FUSE 2 library
  (`libfuse2t64` on Ubuntu 24.04, `libfuse2` on older Ubuntu and Debian, `fuse-libs` on Fedora), or start it with
  `./Swarf.AppImage --appimage-extract-and-run`.
- **The window opens but the view is blank,** or says "The viewer can't draw": Swarf draws with OpenGL 3.3 or later.
  Check your graphics driver is installed (`glxinfo -B`, from `mesa-utils`, names it), then
  [report it](/swarf/help/reporting-a-problem/), with what that prints.

## Swarf on Linux says it can't update itself

Swarf updates an AppImage by replacing the file, so the folder it's in must be one you can write to. If it isn't (a
folder of another user's, or a disk mounted read-only), Swarf says so when a new release is out, rather than try.
Move `Swarf.AppImage` to a folder of your own, such as `~/Applications`, and start it from there (if you added it to
the applications menu, the menu follows); or download the new one from the
[releases page](https://github.com/renegadedynamics/swarf/releases) and replace the old file yourself.

## .swarf files don't open with Swarf on Linux

Swarf sets that up only if you said yes to its offer to join the applications menu, or ran **Add Swarf to the
applications menu** from the palette. If you did and another program still opens them, right-click a `.swarf` file,
choose **Open With**, pick Swarf, and make it the default. If Swarf said `update-mime-database` wasn't there, install
your distribution's `shared-mime-info`, then run the palette command again.

## The web app won't start, or runs slowly

The web app needs a recent version of **Chrome, Edge, Firefox or Safari**, with **WebGL 2**, which draws the view.
Most computers from the last several years have it. If the app doesn't start, or starts with an empty view:

- Update your browser to its latest version.
- Check that hardware acceleration (sometimes called "use graphics acceleration when available") is turned on in the
  browser's settings, then restart the browser.
- Try another of the four browsers.
- Open the app in the browser itself, not inside another app's built-in browser, which may not allow what it needs.
  Where the full version can't run, Swarf opens its **basic version** instead and says so in a banner: it works, but
  stops responding while Kerf works out each change.

Without WebGL 2, Swarf says so on a page of its own rather than starting with a blank view.

The web app is **slower than the desktop app** at Kerf's work: every change is worked out in your browser, and that
takes three to five times longer than on the desktop. Small parts are fine; large graphs may take seconds after each
change. Its first visit downloads about 21 MB; later visits use your browser's copy until the next release.
For bigger designs, use the desktop app.

In the web app, Swarf keeps a copy of a graph with unsaved changes in your browser, and offers it back the next time
you open the app; closing the tab with unsaved changes asks first. That copy is a safety net, not a file: save your
graph to keep it. The desktop app keeps one too ([If Swarf closes without saving](/swarf/concepts/files/#if-swarf-closes-without-saving)).

## Swarf says its preferences couldn't be read

Swarf keeps your choices (the theme, the window's place, recent files) in `preferences.json` beside its recovery
folder. If that file is damaged, Swarf starts with the defaults, moves the damaged file aside as
`preferences.unreadable-` followed by the date and time, and says where. Nothing else is lost; choose the theme again
and the rest comes back as you use Swarf.

## A fillet or chamfer refuses

A fillet or chamfer that's too large for its edges fails, naming the edges, and Kerf's words beneath its error say **the
most that fits**, such as "the most that fits is 10". The nodes after it that need it then say "Not run: waits on"
and its name. To fix it:

- **Make the radius or length smaller** than the most that fits. A rounding can't be wider than the faces either side
  of the edge.
- **Check which edges it rounds.** Select the node and click **Show what it selects** on its edges in the inspector.
  A selector that has picked up an extra edge, a short one, say, can make a fillet impossible. See
  [picking and selectors](/swarf/concepts/picking-and-selectors/).
- **Round fewer edges at once**, in two nodes, or round the larger edges first.
- **Change the order.** Rounding edges before a cut or a join, rather than after, often gives simpler edges to round.

## The view is blank

The line at the foot of the view says what it's showing, or why it's showing nothing. Some common reasons:

- **There are no nodes yet**: "Add a node to make a solid: Ctrl+K." Open the palette with Ctrl+K (Cmd+K on a Mac),
  or try an example from the palette.
- **Swarf is still working**: "Working it out…". Wait a moment; in the web app, longer.
- **No solid yet**: "No solid at or above the selected node yet". The selected node and those above it give numbers,
  not shapes. Select a node that makes a solid or a sketch.
- **The node failed.** Its output is red in the graph, and the view shows the shape it was given, with the places that
  failed marked: see [errors and warnings](/swarf/concepts/errors-and-warnings/). The count at the left of the status
  line lists every problem.
- **The model is out of sight.** Press **F** to fit it in the view.
- **Something is hidden.** A section plane may be cutting it away (choose **No section** in the palette), or faces may
  be peeled away (press **A** to show all faces). [Every key](/swarf/reference/shortcuts/) lists the view's others.
- **Swarf says its 3D view can't draw,** because your system gave it no OpenGL it could use: the desktop app draws the
  view with OpenGL 3.3 or later. Install or update your graphics driver. On Linux, `glxinfo -B` (from `mesa-utils`)
  says which driver is in use; with none, Swarf draws through Mesa's software renderer, slowly but completely.
- **The solid couldn't be drawn.** The line at the foot of the view says so in red ("The solid couldn't be meshed for
  the view", or "The viewer can't draw"). Please [report it](/swarf/help/reporting-a-problem/), with the file.

If the view stays empty even for the examples, it's likely to be graphics: on the desktop, update your graphics
drivers; in the web app, see the WebGL 2 advice above.
