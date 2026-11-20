---
title: Working well with Claude
description: Habits that get good designs from Claude, in the chat panel, Claude Code or Claude Desktop.
sidebar:
  order: 4
---

Claude is good at designing in Swarf, but it can only be as accurate as what it's told, and it makes mistakes like
anyone. These habits help, whichever way you work with it.

## Give it real sizes

For anything that has to fit a real object (a motor, a board, a hinge, a bottle), give Claude the true sizes:

- **A datasheet or a dimensioned drawing is best.** Attach the PDF in the chat panel, or give Claude Code the file's
  path. Claude reads PDFs, drawings and all.
- **Your own drawing or sketch** works too: a photo of a pencil sketch with the sizes written on it.
- **A photo shows proportions, not sizes.** If that's all you have, give one size you know ("the board is 85 mm long")
  so Claude can scale the rest from it.
- **Say the sizes that matter** in your message: hole sizes and clearances, wall thickness, what it must fit around.

Claude is asked to say which sizes came from a drawing or datasheet, which from your description, and which it guessed.
Read that part of its reply, and check the guesses.

In the chat panel, Claude can also search the web for sizes (see
[the chat panel](/swarf/claude/the-chat-panel/#searching-the-web)), and says where each one came from. A manufacturer's
datasheet you give it is still the surer source.

## Ask it to check with pictures

Claude can draw the model with Swarf's own renderer, from any side, and look at the picture, and it reads each node's sizes and
volume from its result. It's asked to do this as it goes, but it helps to ask outright: "render it from the top and check the holes are
5 mm from the corners", "check the wall is 2 mm thick everywhere".

A picture from the front or top often shows a mistake the isometric view hides. Every error and warning Swarf gives
reaches Claude in words, and it's asked to fix the cause rather than carry on.

## Ask for an inputs group

If you'll want to change the design later, ask Claude to put the numbers you set in a group named `inputs` (width,
length, hole size), and values worked out from them in one named `derived`. Claude is asked to do this when there are
more than two such numbers, but saying so makes sure. Then changing the design is a matter of changing a node at the
top, and everything below follows.

For a design of several parts, ask for each part in a group of its own (`base`, `lid`), put together at the end.

Ask for sketches with dimensions and constraints where a profile's sizes matter, so you can change it by its dimensions later.

## Work in steps

Ask for one part, or one feature, at a time, and look at the result before the next: "make the base plate", then "add
the four mounting bosses", then "cut the cable slot". Smaller steps are easier to check, cheaper to redo, and less
likely to go astray. In the chat panel they also cost less.

## Point at things

Select a face or edges in Swarf's view, then ask about "these edges" or "this face": Claude can see what you've picked,
with selectors that pick exactly those. Name nodes you'll refer to ("call the plate node plate") so you can both talk
about them by name.

## Review its marked nodes

Every node Claude adds or changes is marked with a sparkles mark beside its name until you edit or accept it. Before
accepting:

- **Select each marked node** and look at its arguments in the inspector and its result in the view.
- **Check the sizes** against your drawing, not only against Claude's summary.
- **Look at the warnings.** A warning Claude couldn't fix should be in its reply; if it isn't, ask about it.
- **Then accept**: edit the node, click **Accept** in the inspector, or run **Accept the assistant's changes** in the
  palette to accept them all.

The marks are saved with the graph, so you can leave a review for later.

## Undo freely

Each of Claude's edits is one undo step, so undo ([Ctrl+Z](/swarf/reference/shortcuts/), or Cmd+Z on a Mac) takes its work back one tool call at a
time, and redo (Ctrl+Y, or Cmd+Shift+Z on a Mac) puts it back. In the chat panel, **Stop** ends a message that's going
the wrong way; the nodes it made stay until you undo them. A graph Claude changed on disk, reloaded in Swarf, comes back
with one undo.

If Claude has gone wrong over several steps, undoing back to a good point and asking again, with more detail, usually
works better than asking it to repair.

## When it goes wrong

- **It guessed a size:** give it the real one, or a drawing.
- **It picked the wrong edges:** select the right ones in the view and ask again, or describe them ("the four vertical
  edges", "the top edges").
- **It keeps failing at one feature:** ask it to explain what's going wrong, or make that feature yourself and let it
  carry on from there.
- **The chat panel's reply was cut short:** ask it to carry on.

The tools Claude uses are listed in [the assistants' tools](/swarf/reference/assistant-tools/).
