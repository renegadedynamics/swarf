---
title: Swarf for Windows
description: Downloading and installing Swarf on Windows, and the warning Windows shows the first time.
sidebar:
  label: Windows
  order: 1
---

For Windows on an x64 processor (most Windows PCs). There's no package for Windows on Arm yet.

## Download

On the [releases page](https://github.com/renegadedynamics/swarf/releases), open the release you want and, under
**Assets**, download one of these:

- **`Swarf-win-Setup.exe`**, the installer. It installs Swarf for you alone, with no administrator's prompt, and adds it
  to the Start menu.
- **`Swarf-win-Portable.zip`**, if you'd rather not install: unzip it anywhere and run Swarf from the folder.

Swarf hasn't reached 1.0, so every release so far is a preview ([before 1.0](/swarf/download/#before-10)). A link
straight to the newest installer comes when 1.0 is released.

## Install

[Installing Swarf](/swarf/start/install/#the-desktop-app) has the steps. In short: run the installer, and Swarf starts
from the Start menu.

## "Windows protected your PC"

Swarf's installer isn't signed yet, so the first time you run it, Windows SmartScreen may say **"Windows protected your
PC"**. If you downloaded it from Swarf's releases page, choose **More info**, check the file's name, then **Run
anyway**. If you got it from anywhere else, don't run it: download it again from the releases page.
[Troubleshooting](/swarf/help/troubleshooting/#windows-warns-when-you-first-run-swarf) says more.

Signing the installer, so that this warning goes, is planned for 1.0. It isn't done yet.

## Afterwards

- **Updates:** Swarf offers each newer release as it starts ([updates](/swarf/start/install/#updates)).
- **The guide** is installed with the app: press **F1** in Swarf, with or without the internet.
- **The command line**, `swarf`, is installed with the app, and is also a download of its own
  ([the command line](/swarf/download/#the-command-line)).
- **Next:** [the window](/swarf/start/the-window/), then [the first tutorial](/swarf/tutorials/a-bracket/).
