---
title: Download
description: Swarf for Windows, macOS and Linux, the web app and the command line, and what each release is so far.
sidebar:
  order: 0
---

Swarf is free and open source. It comes as a desktop app for Windows, macOS and Linux, as a web app in beta, and as the
`swarf` command line. All of them make the same models from the same `.swarf` files.

| Where | What you get | Page |
|---|---|---|
| Windows (x64) | An installer, or a zip that runs without installing | [Windows](/swarf/download/windows/) |
| macOS (Apple silicon or Intel) | An installer package, or the app in a zip | [macOS](/swarf/download/macos/) |
| Linux (x64) | An AppImage: the whole app in one file | [Linux](/swarf/download/linux/) |
| A browser | The web app, by invitation while it's in beta | [The web app](/swarf/download/web-app/) |

## Before 1.0

Swarf hasn't reached 1.0, so every release so far is a preview. Every release is on the
[releases page on GitHub](https://github.com/renegadedynamics/swarf/releases), its files under **Assets**; a release
marked **Pre-release** is a release candidate. This site doesn't link straight to the files: links that always fetch
the newest package come when 1.0 is released.

What that means for you:

- **Your files.** A file saved by a preview isn't promised to open in every later version. From 1.0 on, every later
  Swarf will open every file.
- **Warnings when you install.** The installers aren't signed yet, so Windows and macOS warn the first time you run
  Swarf. Each platform's page says what to do. Signing for 1.0 is planned, but isn't done.
- **Linux and Intel Macs.** Their packages are newer than the first release candidates, and have been tried only by the
  release's automatic checks, not yet on a real Linux desktop or Intel Mac. A release made before they existed doesn't
  list them.

## Updates

The desktop app looks for a newer release as it starts, and says so in a banner with **Update and restart** and
**Later**. Nothing is downloaded until you choose. A release candidate updates to the next candidate, a release to the
next release. [Installing Swarf](/swarf/start/install/#updates) says more.

## The command line

The `swarf` command line comes with the desktop app. Each release also has it on its own, one file that needs nothing
else installed:

| Your computer | File |
|---|---|
| Windows (x64) | `swarf-win-x64.zip` |
| A Mac with Apple silicon | `swarf-osx-arm64.tar.gz` |
| A Mac with an Intel processor | `swarf-osx-x64.tar.gz` |
| Linux (x64) | `swarf-linux-x64.tar.gz` |

Each holds a file called `swarf` (`swarf.exe` on Windows). [Swarf with Claude Code](/swarf/claude/claude-code/) sets it
up, and [the command line](/swarf/reference/command-line/) lists its commands.

## Building it yourself

Swarf's source is on [GitHub](https://github.com/renegadedynamics/swarf), under the Apache License 2.0. Its README says
how to build it.
