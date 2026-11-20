---
title: Reporting a problem
description: How to report a bug or ask for a feature on GitHub, and what to include so it can be fixed.
sidebar:
  order: 2
---

Swarf is young, and reports from makers using it are how it gets better. If something's wrong, or something you need
is missing, please say so.

## Where

Open an issue at **[github.com/renegadedynamics/swarf/issues](https://github.com/renegadedynamics/swarf/issues)**. You
need a free GitHub account. Search the open issues first: if someone has already reported the same thing, add what you
know to theirs.

Issues are public, so don't attach anything you'd rather not share.

## What to include

The more of these a report has, the quicker it can be fixed:

1. **The version of Swarf**: open the palette and choose **About Swarf**. It shows Swarf's version, the commit it was
   built from, and Kerf's version, as text you can copy, with a **Report a problem** button that opens the issues
   page. It also links to the source at that commit, to Kerf's source at its version, and to the licences.
2. **Your platform**: for the desktop app, Windows or macOS and its version; for the web app, which browser and its
   version, and on which system; for the command line, which system.
3. **The `.swarf` file**, if the problem is with a graph. GitHub doesn't accept every kind of file, so either zip it,
   or add `.txt` to its name (`bracket.swarf.txt`) before attaching it. The file holds only your graph's nodes, which
   you can read in any text editor before you share it.
4. **The steps**: what you did, from opening the file, one step a line.
5. **What you expected, and what happened instead.**
6. **The exact message**, if there was one. Select the node and click **Copy** beside its error in the inspector: it
   copies the whole message, Kerf's words and its code (such as `modeling.fillet-failed`) too, which is better than
   retyping it.
7. **A screenshot**, if the problem is something you can see.

A small graph that shows the problem is the most useful thing of all. If you can, delete nodes until the problem only
just still happens, and attach that.

## An example

> **A fillet on a shelled box fails with a radius that should fit**
>
> Swarf 0.1.0, Windows 11. File attached (`box.swarf.txt`).
>
> 1. Open the file. Node 4 is a fillet of the top edges, 1 mm.
> 2. It fails (`modeling.fillet-failed`), and Kerf's words under the error say "the most that fits is 0.5".
>
> I expected 1 mm to fit, because the wall is 2 mm thick.

## Ideas and questions

Feature requests are welcome as issues too. Say what you're trying to make and what stops you; that helps more than a
description of a button.
