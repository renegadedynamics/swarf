---
title: Swarf with Claude Code
description: Set up Claude Code to design and edit Swarf graphs, live in Swarf or on .swarf files, step by step.
sidebar:
  order: 2
---

[Claude Code](https://docs.claude.com/en/docs/claude-code) is Anthropic's coding assistant for the terminal. It can
run on a Claude.ai plan as well as an API account (Anthropic's documentation says which plans include it), so it's the
way to design with Claude in Swarf without paying per use. This page sets it up from the start.

## What you get

Claude reads your graph, adds and changes nodes, and checks its own work: it reads each node's result, every error and
warning, and pictures of the model drawn by Swarf. You open the result in Swarf and carry on by hand. Claude's nodes are
marked until you have looked them over, and each of its edits can be undone.

There are two ways to connect them. You can use either, or both:

| | Live, over MCP | On files, with the command line |
|---|---|---|
| Works on | the graph open in Swarf | `.swarf` files |
| You see the edits | as Claude makes them | when you open or reload the file |
| Needs | the desktop app running | only the `swarf` command |
| Set up with | one `claude mcp add` command | the `swarf` command on your PATH, and the Swarf skill |

## Step 1: install Claude Code

Follow Anthropic's [Claude Code documentation](https://docs.claude.com/en/docs/claude-code) to install it and sign in
with your Claude account. Check it works by running `claude` in a terminal.

## Step 2: get the swarf command

`swarf` is Swarf's command-line program. Claude uses it in both ways: the live way starts `swarf mcp`, and the file way
runs commands such as `swarf show` and `swarf add`. It needs no .NET installed.

**If you have the desktop app on Windows or a Mac,** you already have it: it's in the `cli` folder inside the folder
Swarf is installed in (`cli/swarf.exe` on Windows; on a Mac, `Swarf.app/Contents/MacOS/cli/swarf`).

**On Linux, or without the desktop app,** download it on its own from the
[GitHub releases](https://github.com/renegadedynamics/swarf/releases): `swarf-win-x64.zip`, `swarf-osx-arm64.tar.gz`
(Apple silicon), `swarf-osx-x64.tar.gz` (an Intel Mac) or `swarf-linux-x64.tar.gz`. Swarf's AppImage has one inside
it too, but its path changes each time Swarf starts, so Claude Code can't keep it: use the one released on its own. Each holds one file, `swarf` (`swarf.exe` on Windows), ready to run: unpack it into a
folder on your PATH.

Check it from a new terminal:

```sh
swarf ops box
```

It should print the Box operation and its parameters. `swarf help` lists every command; the
[command-line reference](/swarf/reference/command-line/) has them all.

## Step 3, the live way: add Swarf to Claude Code over MCP

With this, Claude works on the graph open in the desktop app, and you watch its nodes appear.

1. Start Swarf and open the palette ([Ctrl+K](/swarf/reference/shortcuts/), or Cmd+K on a Mac).
2. Run **Use Swarf in Claude Code**. Swarf shows the exact command for your install. It has this form, with the path
   to the `swarf` program in Swarf's `cli` folder (in quotes if the path has spaces):

   ```text
   claude mcp add swarf -- <Swarf's folder>/cli/swarf mcp
   ```

3. Copy the command Swarf showed, and run it in a terminal, in the folder you'll start Claude Code from.


If you downloaded `swarf` on its own and it's on your PATH, the command is simply `claude mcp add swarf -- swarf mcp`.
On Linux, that's the command Swarf's AppImage shows, as the one inside it moves each time it starts.

Claude Code decides where the setting applies: by default, the folder you ran the command in. Its
[documentation](https://docs.claude.com/en/docs/claude-code) on MCP servers explains how to add a server for every folder
instead, and how to list or remove servers (`claude mcp list`, `claude mcp remove swarf`).

While Claude is connected, Swarf shows a banner: "An assistant is connected: its edits show here as it makes them, each
one undoable, marked until you accept them." Its **Disconnect** button ends the connection.

![The banner across the top of the graph saying an assistant is connected, with the Disconnect button.](../../../assets/generated/screens/assistant-banner.png)

If Swarf isn't running, `swarf mcp` still works, on `.swarf` files: Claude names the file in each request, and you open
it in Swarf afterwards. Open Swarf later, and Claude finds it the next time it needs the open graph. If you close Swarf, or
click **Disconnect**, reconnect `swarf` with `/mcp` in Claude Code.

## Step 3, the file way: install the Swarf skill

With this, Claude Code runs `swarf` commands on `.swarf` files, as it would any other program. The **Swarf skill**
teaches it how: nodes and what each works on, names and references, selectors, blocks and functions, and the habit of
checking and drawing the model after every few edits. The skill helps the live way too.

1. Get the skill: it's in the desktop app's install, in `cli/skill/swarf` beside the `swarf` program, and each
   [release](https://github.com/renegadedynamics/swarf/releases) has it as `swarf-skill.zip`, which unpacks to a
   `swarf` folder.
2. Copy the `swarf` folder (the one holding `SKILL.md`) into Claude Code's skills folder:
   - `~/.claude/skills/` in your home folder, for every project (on Windows, `%USERPROFILE%\.claude\skills\`), or
   - `.claude/skills/` inside one project's folder, for that project only.

   You should end up with `~/.claude/skills/swarf/SKILL.md`.
3. Start a new Claude Code session, so it finds the skill.

Claude Code's [documentation on skills](https://docs.claude.com/en/docs/claude-code) says more about where it looks.

## Step 4: a first session

Make a folder for your designs, open a terminal there and run `claude`. The first time Claude uses Swarf's tools or
the `swarf` command, Claude Code may ask your permission: allow it.

Prompts that work well name the file, give real sizes and ask Claude to check its result:

- "Make a plate in plate.swarf, 60 × 40 × 5 mm, with four M3 holes 5 mm from the corners. Render it and check the
  sizes."
- "Make a bracket in bracket.swarf, 60 by 40 mm, with two M5 holes. Put the sizes I might change in an inputs group."
- Live in Swarf: "Look at the graph open in Swarf and round the top edges of the plate by 2 mm."
- Live, with something picked in Swarf's view: "Fillet the edges I've selected, 1 mm."

Claude shows you each step and the pictures it draws. Ask it to change things in plain words, as you would a person:
"make the holes 3.4 mm so the screws clear", "move the slot 10 mm to the left".

[Working well with Claude](/swarf/claude/working-well-with-claude/) has more habits that help.

## What Claude's changes look like in Swarf

- **Live:** each node appears as Claude adds it. Each tool call is one undo step.
- **On files:** open the file in Swarf. If it's already open, Swarf notices the file changed on disk and offers to
  reload it; reloading is one undo step, so undo takes you back to how it was.

Either way, every node Claude added or changed has a sparkles mark beside its name until you edit it or accept it. Select
a node and the inspector says it was added or changed by an assistant, with an **Accept** button; the palette's **Accept
the assistant's changes** accepts them all. The marks are saved in the file. See
[the chat panel](/swarf/claude/the-chat-panel/#claudes-changes-in-the-graph) for the details, which are the same.

## Costs and privacy

- **Your own account.** Claude Code runs on your Claude plan or your Anthropic API account, under Anthropic's terms.
  Swarf adds no charge.
- **Nothing goes to Swarf's makers.** Swarf runs no service. The live connection is a local pipe that only your own
  user account can open; the command line reads and writes only the files it's given.
- **What Anthropic sees** is what Claude Code sends: your prompts, and what Claude reads of your graph (nodes as text,
  and pictures of the model).

## If something goes wrong

- **"The swarf command line isn't with Swarf"** when you run **Use Swarf in Claude Code**: this build of Swarf has no
  `cli` folder. Download `swarf` on its own (step 2) and use `claude mcp add swarf -- swarf mcp`.
- **Claude can't see the open graph:** check Swarf is running and shows the banner when Claude connects. Without Swarf
  running, Claude works on files instead.
- **`swarf` isn't found:** open a new terminal after changing your PATH, and check `swarf ops box` runs.

The tools Claude has are listed in [the assistants' tools](/swarf/reference/assistant-tools/).
