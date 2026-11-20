---
title: Installing Swarf
description: Swarf for Windows and macOS, the web app, and the command line.
sidebar:
  order: 1
---

Swarf comes three ways. They make the same models from the same `.swarf` files.

## The desktop app

Download the installer for your computer from the
[latest release](https://github.com/renegadedynamics/swarf/releases/latest) and run it.

- **Windows:** the installer puts Swarf in your Start menu, for you alone, with no administrator's prompt. The first
  time, Windows may warn that it doesn't know the app ("Windows protected your PC"): choose **More info**, then **Run
  anyway**. [Troubleshooting](/swarf/help/troubleshooting/) says more.
- **macOS,** on Apple silicon: open the package and follow it; Swarf goes in Applications. If macOS won't open it at
  first, [troubleshooting](/swarf/help/troubleshooting/#macos-wont-open-swarf) says what to do.

There's no desktop package for Linux, or for an Intel Mac: use the web app, or
[build Swarf from its source](/swarf/help/faq/#which-computers-does-it-run-on).

The desktop app has everything: the chat panel for designing with Claude, the guide (press **F1**), and the `swarf`
command line beside it. It works without the internet, except the chat panel.

## The web app

Swarf also runs in a browser, nothing to install, while it's in beta: by invitation for now. Your invitation is a
link that asks you to sign in with a Microsoft or GitHub account. It needs a recent Chrome, Edge, Firefox or Safari.
The web app is compiled ahead of time, but still three to five times slower than the desktop app at working out shapes,
and it has no chat panel.

## The command line

`swarf` builds and edits graphs from a terminal, and is how Claude Code works with Swarf. It's installed with the
desktop app; each release also has it on its own for Windows (x64), macOS (Apple silicon) and Linux (x64), a single
file that needs nothing else installed.
[Swarf with Claude Code](/swarf/claude/claude-code/) sets it up, and
[the command line](/swarf/reference/command-line/) lists its commands.

## Next

Open Swarf and read [the window](/swarf/start/the-window/), then build your first part in
[the first tutorial](/swarf/tutorials/a-bracket/).
