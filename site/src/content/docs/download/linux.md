---
title: Swarf for Linux
description: Downloading Swarf's AppImage for Linux, making it executable, and what it needs.
sidebar:
  label: Linux
  order: 3
---

For Linux on an x64 processor. Swarf comes as an AppImage, `Swarf.AppImage`: the whole app in one file, with nothing to
install.

## Download

On the [releases page](https://github.com/renegadedynamics/swarf/releases), open the release you want and, under
**Assets**, download `Swarf.AppImage`.

Swarf hasn't reached 1.0, so every release so far is a preview ([before 1.0](/swarf/download/#before-10)). A link
straight to the newest AppImage comes when 1.0 is released.

The AppImage is newer than the first release candidates: a release made before it existed doesn't have one. It has been
tried only by the release's automatic checks, which start it under a virtual display and make sure it opens a graph,
works it out and draws it, not yet by anyone on a real Linux desktop. If something is wrong, please
[report it](/swarf/help/reporting-a-problem/).

## Run it

[On Linux](/swarf/start/install/#on-linux) has the steps. In short:

1. Keep it in a folder of your own, such as `~/Applications`, so that Swarf can update it there.
2. Make it executable: `chmod +x ~/Applications/Swarf.AppImage`, or tick **Allow executing file as program** in its
   properties.
3. Double-click it, or run it from a terminal.

The first time, Swarf offers to add itself to your desktop's applications menu and to open `.swarf` files. It needs
FUSE 2; if it says so, [On Linux](/swarf/start/install/#on-linux) names the package for your distribution.
[Troubleshooting](/swarf/help/troubleshooting/#swarf-wont-start-on-linux) covers the rest.

## Afterwards

- **Updates:** Swarf offers each newer release as it starts, and replaces the AppImage after it quits
  ([updates](/swarf/start/install/#updates)).
- **The guide** is inside the AppImage: press **F1** in Swarf, with or without the internet.
- **The command line**, `swarf`, is inside it too, and is also a download of its own
  ([the command line](/swarf/download/#the-command-line)).
- **Next:** [the window](/swarf/start/the-window/), then [the first tutorial](/swarf/tutorials/a-bracket/).
