---
title: "6. Designing with Claude"
description: Watch Claude design a part, then ask it for one of your own, and look over what it did.
sidebar:
  order: 6
---

Claude can work on your graph with you: add nodes, change them, look at the result, and check its own work. It uses
the same nodes you do, so everything it makes can be read, changed and undone. This tutorial uses the chat panel in
the desktop app; [Swarf with Claude Code](/swarf/claude/claude-code/) works with Claude in a terminal instead.

## Watch first

1. Open the palette and run **Showcase: watch Claude design a link (a recording)**.

The chat panel opens and plays a recorded conversation: a maker asks for a link, and Claude builds it. Claude's
words are as recorded, but its changes run again for real on your graph, so the nodes and the part are Swarf's own.
Watch how it works: it looks at what operations there are, adds a few nodes, looks at a picture of the result, checks a
size, and says what it did.

The recording costs nothing and needs no key.

## Your own conversation

2. You need an Anthropic API key: [the chat panel](/swarf/claude/the-chat-panel/) says how to get one, and where Swarf
   keeps it. Open the chat panel (the **sparkles** button at the top, or **Chat with Claude** in the palette), and
   enter it.
3. Ask for something with real sizes, for example:

   > A wall hook for a 10 mm dowel: a 40 × 60 mm back plate 4 mm thick with two countersunk holes for 4 mm screws,
   > and a hook 25 mm out from the plate.

The panel shows what Claude says as it works, and what each conversation has cost so far.

## Look over what it did

Nodes Claude adds or changes are **marked** in the graph until you look at them. Select one: the inspector says it was
added or changed by an assistant. Change it if you like, which accepts it, or accept everything with **Accept the
assistant's changes** in the palette. Every change Claude made is an undo step, so **Ctrl+Z** takes them back one by
one.

## Getting good results

- **Give real sizes.** A datasheet or a dimensioned drawing beats a description; attach a photo or a PDF with the
  **paperclip**.
- **Ask it to check.** "Show me a picture from the front" or "what's the wall thickness?" makes it look again.
- **Go in steps.** A bracket first, then the holes, then the fillets, looking each time.

[Working well with Claude](/swarf/claude/working-well-with-claude/) has more.

## That's the tutorials

You've built parts from boxes and from sketches, held a sketch with constraints, made a part parametric, repeated
features, and designed with Claude. From here, the [how-to guides](/swarf/how-to/shell-an-enclosure/) cover single
tasks, and the [reference](/swarf/reference/operations/) every operation.
