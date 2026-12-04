---
title: Troubleshooting
description: What to do when Swarf won't start, the web app won't run, a hole has no row for its size, a fillet or chamfer refuses, or the view is blank.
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
way, install the other package (see [which Mac package](/swarf/start/install/#which-mac-package)). Your preferences
and files are kept outside the app, so they stay. Installing one Mac package over the other hasn't been tried yet: if
Swarf still says it's the Intel version afterwards, move Swarf from Applications to the Bin and install again.

## Swarf won't start on Linux

- **"Permission denied", or nothing happens:** the AppImage isn't executable yet. Run
  `chmod +x Swarf.AppImage`, or tick **Allow executing file as program** in its properties.
- **It says it needs FUSE** ("AppImages require FUSE to run"): install your distribution's FUSE 2 library
  (`libfuse2t64` on Ubuntu 24.04, `libfuse2` on older Ubuntu and Debian, `fuse-libs` on Fedora), or start it with
  `./Swarf.AppImage --appimage-extract-and-run`.
- **The window opens but the view is blank,** or says "The viewer can't draw": Swarf draws with OpenGL 3.3 or later.
  Check your graphics driver is installed (`glxinfo -B`, from `mesa-utils`, names it), then
  [report it](/swarf/help/reporting-a-problem/), with what that prints.
- **It crashes as it starts, or parts of the window aren't drawn,** without a graphics driver (Mesa's software
  renderer, llvmpipe) or in a VMware virtual machine (its SVGA3D driver): see
  [Swarf crashes or draws badly without a graphics driver](#swarf-crashes-or-draws-badly-without-a-graphics-driver).

## Swarf crashes or draws badly without a graphics driver

Avalonia, which draws Swarf's window, refuses two OpenGL drivers on Linux by default: Mesa's software renderer,
**llvmpipe**, because getting it usually means something in the system is misconfigured and it has sometimes crashed,
and VMware's virtual GPU, **SVGA3D**, which has left parts of windows undrawn. Without OpenGL, Swarf's 3D view can't
draw at all, so Swarf lets both draw: a slow or imperfect view is better than one that is always blank. If that goes
wrong on your machine, start Swarf with Avalonia's own choice instead:

```
SWARF_AVALONIA_GLX_BLACKLIST=1 ./Swarf.AppImage
```

Swarf then opens with its window drawn in software, and says its 3D view can't draw, as it has no OpenGL. The graph,
the inspector and the files all work; the view stays blank. Installing your graphics card's driver (or, in a virtual
machine, turning on its 3D acceleration) is the real fix. Please [report it](/swarf/help/reporting-a-problem/) too,
with what `glxinfo -B` prints.

## Swarf on Linux asks for a password to update, or says it can't

Swarf updates an AppImage by replacing the file, after Swarf quits, as your own user. If the AppImage's folder isn't
yours to write to (another user's folder, or a shared one such as `/tmp` holding another user's file), Swarf says
beforehand that updating will ask for an administrator's password, and then asks for it (with `pkexec`). Where nobody
can replace the file, on a disk mounted read-only, or where the system has no `pkexec`, Swarf says it can't update
itself there instead of offering. Either way, the simplest fix is to move `Swarf.AppImage` to a folder of your own,
such as `~/Applications`, and start it from there (if you added it to the applications menu, the menu follows); or
download the new one from the [releases page](https://github.com/renegadedynamics/swarf/releases) and replace the old
file yourself.

If an update doesn't happen (the password was refused, say), Swarf starts again as it was, and says so, with the reason
from the log of Velopack, which applies updates (`/tmp/velopack_Swarf.log` on Linux), and offers the update again: the
reason is said in that offer ("The last try didn't finish: …"), beside the button that tries again. If the log has no
reason from that try, Swarf says so, and where the log is.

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
and the rest comes back as you use Swarf. Your own screw table rows are kept there too: keep them as your own again.

## A hole says its size isn't a row of the screw table

"Size is M5, which isn't a row of this document's screw table": the file names a screw size it has no figures for (a
file written by hand, say, or a row removed). Select the Hole and click **Add M5 from Swarf's table**, under the error
or under the Size. Choosing the same size again doesn't add it. See
[make holes for screws](/swarf/how-to/make-holes-for-screws/).

## Swarf says it ran into a fault in its own code

This means something went wrong inside Swarf, not something you did. Swarf caught it before it could do harm:

- **"That didn't happen"**: what you were doing (a key, a click, an edit an assistant made) was stopped before it
  changed anything. Your model is exactly as it was, and undo is as it was. You can carry on, and try another way.
- **"Just after a change"**: the change was made, but what's shown may not be up to date. Save your work, then undo
  and redo the change to check it.
- **"While working out what to show"**: your model is as you left it, but some results may be out of date. Undo and
  redo your last change to work them out again.
- **"What you were doing may not have finished"**: something in the window went wrong outside an edit, or in
  something Swarf was doing for you in the background, such as saving or opening a file. Your model is as shown, and
  Swarf keeps a recovery copy of any unsaved changes at once.

Please report it: click **Report a problem…** under the message (it's in the palette and **About Swarf** too). It
gathers the log, the versions and your document into a zip, shows you what it holds first, and opens a message for you
to send ([Reporting a problem](/swarf/help/reporting-a-problem/) has the steps). Open **Details** under the message and
click **Copy the details** to paste them in yourself if you'd rather. Swarf's log, which the message names, is:

- **Windows:** `%LOCALAPPDATA%\Swarf\faults.log`
- **macOS:** `~/Library/Application Support/Swarf/faults.log`
- **Linux:** `~/.local/share/Swarf/faults.log`
- **The web app** has no file: the details go to the browser's console (its developer tools), and **Copy the
  details** is the way to send them.

The log holds when each fault happened, Swarf's and Kerf's versions, your system's name and version, and the
technical details of the fault. Nothing else about you or your files is in it, beyond what the details themselves
say (such as a node's id). It's moved to `faults.old.log` once it grows past a megabyte.

The log can also hold faults Swarf didn't show you: ones in background work that may not be Swarf's own (a library's,
say), which it couldn't tie to anything you were doing. They're there for a report, and need nothing from you.

If an assistant's change meets a fault, the assistant is told too, in its reply. Working on a file without Swarf open
(the `swarf` command, or Claude using Swarf's tools on a file), the reply says the file wasn't written: it's exactly as
it was.

If Swarf closes because of a fault anyway, it writes the fault to the log first, keeps your unsaved changes as a
recovery copy, and says so the next time it starts, offering the copy back.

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
- **Swarf says its 3D view hasn't been able to draw yet:** it has been shown for fifteen seconds without the OpenGL
  it draws with. On a slow virtual machine it may still come, and then the message goes. If it stays blank, read on.
- **Swarf says its 3D view can't draw,** with Avalonia's words: Avalonia, which draws the window, couldn't set up
  OpenGL for it, so it draws the window in software, which can't show the view. On Windows, install or update your
  graphics driver; a remote desktop or a virtual machine may give none. On Linux, Swarf needs OpenGL 3.3 or later:
  `glxinfo -B` (from `mesa-utils`) says which driver is in use; with none, Swarf draws through Mesa's software
  renderer, slowly but completely. Every Mac gives Swarf OpenGL, so on a Mac it's most likely a virtual machine or a
  screen-sharing session: try Swarf on the Mac itself.
- **The solid couldn't be drawn.** The line at the foot of the view says so in red ("The solid couldn't be meshed for
  the view", or "The viewer can't draw"). Please [report it](/swarf/help/reporting-a-problem/), with the file.

If the view stays empty even for the examples, it's likely to be graphics: on the desktop, update your graphics
drivers; in the web app, see the WebGL 2 advice above.
