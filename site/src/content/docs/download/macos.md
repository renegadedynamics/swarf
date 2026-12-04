---
title: Swarf for macOS
description: Downloading and installing Swarf on a Mac with Apple silicon or an Intel processor, and what to do if macOS won't open it.
sidebar:
  label: macOS
  order: 2
---

There are two packages, one for each kind of Mac.

## Which Mac you have

Open the Apple menu and choose **About This Mac**. If it lists a **Chip** (Apple M1, M2 and so on), you have Apple
silicon. If it lists a **Processor** (Intel Core), you have an Intel Mac.
[Which Mac package?](/swarf/start/install/#which-mac-package) says what happens if you take the wrong one: nothing is
harmed.

## Download

On the [releases page](https://github.com/renegadedynamics/swarf/releases), open the release you want and, under
**Assets**, download:

| Your Mac | Installer | The app on its own |
|---|---|---|
| Apple silicon | `Swarf-osx-Setup.pkg` | `Swarf-osx-Portable.zip` |
| Intel | `Swarf-osx-x64-Setup.pkg` | `Swarf-osx-x64-Portable.zip` |

Swarf hasn't reached 1.0, so every release so far is a preview ([before 1.0](/swarf/download/#before-10)). A link
straight to the newest package comes when 1.0 is released.

The Intel package is newer than the first release candidates: a release made before it existed has only the Apple
silicon one. It has been tried only by the release's automatic checks, which start it through Rosetta, not yet on a real
Intel Mac. On both kinds of Mac those checks can't see whether the 3D view draws, as the build machines have no OpenGL
for it. If something is wrong, please [report it](/swarf/help/reporting-a-problem/).

## Install

Open the package and follow it; Swarf goes in Applications. [Installing Swarf](/swarf/start/install/#the-desktop-app)
says more.

## If macOS won't open Swarf

Swarf's Mac packages are meant to be signed and notarised, so that macOS can check them. That needs certificates that
aren't in place yet; it's planned for 1.0. Until then a package may be unsigned, and then macOS's Gatekeeper refuses to
open it at first, saying it "can't be opened" or that Apple "cannot check it for malicious software". If you downloaded
it from Swarf's releases page, try to open it once, then open **System Settings**, **Privacy & Security**, and choose
**Open Anyway** beside the message about Swarf. [Troubleshooting](/swarf/help/troubleshooting/#macos-wont-open-swarf)
has the steps, and what to do on older versions of macOS.

## Afterwards

- **Updates:** Swarf offers each newer release as it starts ([updates](/swarf/start/install/#updates)). Each package
  updates to the next release of the same package.
- **The guide** is installed with the app: press **F1** in Swarf, with or without the internet.
- **The command line**, `swarf`, is installed with the app, and is also a download of its own
  ([the command line](/swarf/download/#the-command-line)).
- **Next:** [the window](/swarf/start/the-window/), then [the first tutorial](/swarf/tutorials/a-bracket/).
