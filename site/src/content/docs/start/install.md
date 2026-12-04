---
title: Installing Swarf
description: Swarf for Windows, macOS and Linux, the web app, and the command line.
sidebar:
  order: 1
---

Swarf comes three ways. They make the same models from the same `.swarf` files.

## The desktop app

Download the package for your computer from the [releases page](https://github.com/renegadedynamics/swarf/releases):
open the release you want, and the files are under **Assets**. Swarf hasn't reached 1.0, so every release so far is a
preview; a release marked **Pre-release** is a release candidate ([download](/swarf/download/) says more).

| Your computer | Download |
|---|---|
| Windows (x64) | `Swarf-win-Setup.exe` |
| A Mac with Apple silicon (M1 or later) | `Swarf-osx-Setup.pkg` |
| A Mac with an Intel processor (from 0.2.0) | `Swarf-osx-x64-Setup.pkg` |
| Linux (x64, from 0.2.0) | `Swarf.AppImage` |

- **Windows:** the installer puts Swarf in your Start menu, for you alone, with no administrator's prompt. The first
  time, Windows may warn that it doesn't know the app ("Windows protected your PC"): choose **More info**, then **Run
  anyway**. [Troubleshooting](/swarf/help/troubleshooting/) says more.
- **macOS:** open the package and follow it; Swarf goes in Applications. If macOS won't open it at first,
  [troubleshooting](/swarf/help/troubleshooting/#macos-wont-open-swarf) says what to do.
- **Linux:** see [below](#on-linux).

### Which Mac package?

Open the Apple menu and choose **About This Mac**. If it lists a **Chip** (Apple M1, M2 and so on), take
`Swarf-osx-Setup.pkg`, the one without `x64` in its name. If it lists a **Processor** (Intel Core), take
`Swarf-osx-x64-Setup.pkg`.

If you take the wrong one, nothing is harmed. The Apple silicon app won't open on an Intel Mac: macOS says it isn't
supported on this Mac. The Intel app does open on Apple silicon, through Rosetta, but more slowly, and Swarf says so
when it starts. Either way, install the right package. Your preferences and files are kept outside the app, so they
stay whichever you install. Installing one Mac package over the other hasn't been tried yet: if Swarf still says it's
the Intel version afterwards, move Swarf from Applications to the Bin, then install the right package again.

### On Linux

`Swarf.AppImage` is the whole app in one file, with nothing to install.

1. Keep it in a folder of your own that it can stay in, such as `~/Applications`, not in Downloads, which you may tidy
   away. Swarf updates itself by replacing this file, so a folder of your own is best: elsewhere, updating asks for an
   administrator's password.
2. Make it executable: in a terminal, `chmod +x ~/Applications/Swarf.AppImage`, or tick **Allow executing file as
   program** in the file's properties.
3. Double-click it, or run it from a terminal.

The first time it starts, Swarf offers to add itself to your desktop's applications menu, with its icon, and to open
`.swarf` files when you double-click them. It writes those files in your own folder (`~/.local/share`), and nowhere
else. Say **No, thanks** and it won't ask again; the palette's **Add Swarf to the applications menu** does it later,
and **Remove Swarf from the applications menu** takes it all out again. If you move the AppImage, start it once from
its new place and the menu follows. If you start a second copy while the one the menu starts is still there, Swarf
asks before pointing the menu at the new one, and remembers if you say no (for that copy: a third copy still asks).

If it won't start and says it needs FUSE, install your distribution's FUSE 2 library (`libfuse2t64` on Ubuntu 24.04,
`libfuse2` on older Ubuntu and Debian, `fuse-libs` on Fedora), or start it with `--appimage-extract-and-run`.

### New: Linux and Intel Macs

The Linux and Intel Mac packages are new, and have been tried only by the release's automatic checks, not yet by
anyone on a real Linux desktop or Intel Mac. The checks start the AppImage, and make sure it opens a graph, makes its
shape ready for the view and draws it. For both kinds of Mac they start the packed app (the Intel one through Rosetta)
and make sure its window opens, it works out a graph and makes the same shape ready for the view (every platform must
show the same part, with the same number of faces), but they can't check that the 3D view draws there, as the build
machines have no OpenGL for it. If
something is wrong, please [report it](/swarf/help/reporting-a-problem/).

### Updates

When a newer release is out, the desktop app says so in a banner as it starts, with **Update and restart** and
**Later**: nothing is downloaded until you choose. Each package updates to the next release of the same package: a
release candidate to the next candidate, a release to the next release. On Linux, the update replaces the AppImage
after Swarf quits. If its folder isn't yours to write to, Swarf says beforehand that updating will ask for an
administrator's password. Only where nobody can replace it (a disk mounted read-only) does Swarf say it can't update
itself there, and what to do. If an update doesn't happen, Swarf says so the next time it starts, with the reason:
in the offer to try again, if the same update is still the newest, so the reason is beside the button. It says it until
you dismiss it, and another message never takes its place.

The desktop app has everything: the chat panel for designing with Claude, the guide (press **F1**), and the `swarf`
command line beside it. It works without the internet, except the chat panel.

## The web app

Swarf also runs in a browser, nothing to install, while it's in beta: by invitation for now. Your invitation is a
link that asks you to sign in with a Microsoft or GitHub account. It needs a recent Chrome, Edge, Firefox or Safari.
The web app is compiled ahead of time, but still three to five times slower than the desktop app at working out shapes,
and it has no chat panel.

## The command line

`swarf` builds and edits graphs from a terminal, and is how Claude Code works with Swarf. It's installed with the
desktop app; each release also has it on its own for Windows (x64), macOS (Apple silicon and Intel) and Linux (x64), a single
file that needs nothing else installed.
[Swarf with Claude Code](/swarf/claude/claude-code/) sets it up, and
[the command line](/swarf/reference/command-line/) lists its commands.

## Next

Open Swarf and read [the window](/swarf/start/the-window/), then build your first part in
[the first tutorial](/swarf/tutorials/a-bracket/).
