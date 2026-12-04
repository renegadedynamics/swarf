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

Choose **Report a problem…** from the palette (it's under **Help**, and typing "bug" finds it), from **About Swarf**,
or under a fault: the banner's message when Swarf runs into a fault in its own code, a node's error or warning that
says Kerf met a bug (in the inspector and in the problems list), a figure Measure couldn't take because of one, or a
choice whose rule Swarf couldn't find. An error that says what's wrong with the model, such as a fillet larger than
its edge, is the model's to fix, so it doesn't offer it. Swarf then:

1. **Shows you what the zip will hold**, before anything is written:
   - **your document**, as it stands, unsaved changes too, written afresh into the zip (your file isn't touched).
     It's ticked; untick it for a design you can't share, and the message then asks for a smaller graph that shows
     the problem. Files imported into the document go with it. If it reads files by path, such as an STL beside it,
     the preview lists the paths, which are in the document (your home folder written as `~`), but the files aren't
     in the zip; attach them too if you can.
   - **Swarf's fault log**, shown in full, so you can look for anything you'd rather not send, such as a file's name.
     Your home folder is written as `~`.
   - **The versions**: Swarf's and its commit, Kerf's, your system, and whether it's the desktop app or the web app.

   **Cancel** (or Esc) stops there, and nothing is made.
2. **Makes the zip**, in a `reports` folder beside Swarf's log, named for when it was made. It stays there until you
   delete it.
3. **Asks your mail program** for a message to swarf@renegadedynamics.co.uk, its subject and the versions filled in,
   with headings for you to write under. Swarf can't tell whether one appeared, so it always offers to copy the
   address and the whole message too.
4. **Opens the zip's folder**, so you can attach it to the message: a mail link can't attach a file for you.

Swarf sends nothing by itself: the message goes only when you send it. In the web app the button is **Download the
zip and write the mail**: the browser is asked to download the zip to your downloads folder, to attach from there. If
it isn't there, choose **Report a problem…** again.

If a step doesn't work (there's no mail program set up, say), Swarf says so, with buttons to copy the address, the
zip's place and the message, so you can write from anywhere.

Every key works here as anywhere: the first Tab after the preview appears goes to the document's tick, then on
through the log and the buttons, and a screen reader reads each.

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
