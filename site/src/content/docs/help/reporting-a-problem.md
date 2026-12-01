---
title: Reporting a problem
description: How to report a bug or ask for a feature by email, and what to include so it can be fixed.
sidebar:
  order: 2
---

Swarf is young, and reports from makers using it are how it gets better. If something's wrong, or something you need
is missing, please say so.

## Where

Reports go by email to **[swarf@renegadedynamics.co.uk](mailto:swarf@renegadedynamics.co.uk)**.

## Report a problem in Swarf

Choose **Report a problem…** from the palette or from **About Swarf**, or click **Report a problem** under a fault's
message. Swarf then:

1. **Puts a zip together**: your open document, Swarf's fault log, and the versions of Swarf and Kerf and your system.
2. **Shows you what's in it**, file by file, before anything else happens. The document holds only your graph's nodes,
   which you can read in any text editor first.
3. **Opens your mail program** on a message to swarf@renegadedynamics.co.uk, its subject and the versions filled in,
   with headings for you to write under.
4. **Opens the folder the zip is in**, so you can attach it to the message. A mail link can't attach a file for you.

Swarf sends nothing by itself: the message goes only when you send it. In the web app, the zip is downloaded to your
browser's downloads folder instead; attach it from there.

If your Swarf has no **Report a problem…** yet, write to the same address and attach your `.swarf` file (zipped, or
with `.txt` added to its name) and the details below.

## What to include

The zip carries the versions, your platform and the file. In the message, the more of these the better:

1. **The steps**: what you did, from opening the file, one step a line.
2. **What you expected, and what happened instead.**
3. **The exact message**, if there was one. Select the node and click **Copy** beside its error in the inspector: it
   copies the whole message, Kerf's words and its code (such as `modeling.fillet-failed`) too, which is better than
   retyping it.
4. **A screenshot**, if the problem is something you can see.

A small graph that shows the problem is the most useful thing of all. If you can, delete nodes until the problem only
just still happens, and report with that.

## An example

> **A fillet on a shelled box fails with a radius that should fit**
>
> (The zip attached: `box.swarf`, the log and the versions.)
>
> 1. Open the file. Node 4 is a fillet of the top edges, 1 mm.
> 2. It fails (`modeling.fillet-failed`), and Kerf's words under the error say "the most that fits is 0.5".
>
> I expected 1 mm to fit, because the wall is 2 mm thick.

## Ideas and questions

Feature requests are welcome by email too. Say what you're trying to make and what stops you; that helps more than a
description of a button.
