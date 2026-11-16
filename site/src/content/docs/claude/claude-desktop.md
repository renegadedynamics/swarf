---
title: Swarf with Claude Desktop
description: Let Claude Desktop work on the sheet open in Swarf, with one palette command.
sidebar:
  order: 3
---

Claude Desktop, Anthropic's app for Windows and macOS, can work on the sheet open in Swarf, live: you ask in Claude
Desktop, and the rows appear in Swarf as Claude adds them. It runs on your Claude plan, so there's no API key to set up
and nothing paid per use.

Claude Desktop isn't made for Linux. On Linux, use [Claude Code](/swarf/claude/claude-code/) instead.

## Add Swarf to Claude Desktop

1. Install [Claude Desktop](https://claude.ai/download) and sign in, if you haven't.
2. In Swarf, open the palette (Ctrl+K, or Cmd+K on a Mac) and run **Add Swarf to Claude Desktop**.
3. Swarf asks first, naming the file it will change. Click **Add**.
4. Swarf says what it did. **Restart Claude Desktop**, so it reads its settings again: quit it fully rather than only
   closing its window.

<!-- screenshot: claude-desktop-ask: Swarf asking "Add Swarf to Claude Desktop's settings?" with the settings file's path and the Add button -->

Then, in Claude Desktop, ask Claude to work on the sheet open in Swarf: "Look at the sheet open in Swarf and add a
2 mm fillet to the plate's top edges." Claude Desktop may ask your permission the first time it uses one of Swarf's
tools.

While Claude is connected, Swarf shows a banner saying an assistant is connected, with a **Disconnect** button. Claude's
rows are marked in the sheet, and each edit is one undo step, as in
[the chat panel](/swarf/claude/the-chat-panel/#claudes-changes-in-the-sheet).

<!-- screenshot: claude-desktop-live: Claude Desktop and Swarf side by side, Claude's new rows marked in Swarf's sheet and the assistant banner showing -->

If Swarf isn't running, Claude can still use Swarf's tools on `.swarf` files, given the file's full path.

## What it changes

Claude Desktop keeps a settings file, `claude_desktop_config.json`. Swarf adds one entry to its `mcpServers` section,
named `swarf`, which tells Claude Desktop how to start Swarf's MCP server: the `swarf` program in the `cli` folder
beside Swarf, with the argument `mcp`. It looks like this, with your own path:

```json
{
  "mcpServers": {
    "swarf": {
      "command": "<Swarf's folder>/cli/swarf",
      "args": ["mcp"]
    }
  }
}
```

Everything else in the file is kept. If the file already existed, Swarf first saves a copy of it as it was, beside it,
ending `.before-swarf`. If the file can't be read as JSON, Swarf says so and changes nothing.

Where the file is:

| System | Path |
|---|---|
| Windows | `%APPDATA%\Claude\claude_desktop_config.json`, or, for Claude Desktop from the Microsoft Store, the copy under `%LOCALAPPDATA%\Packages\Claude_…\LocalCache\Roaming\Claude\` (Swarf uses that one if it exists) |
| macOS | `~/Library/Application Support/Claude/claude_desktop_config.json` |

Running the command again brings the entry up to date, which is what to do if you move Swarf to another folder. It also
replaces the `.before-swarf` copy with the file as it is then.

Nothing goes to Swarf's makers. `swarf mcp` talks to the running Swarf through a local pipe that only your own user
account can open.

## Removing it

Swarf has no command to undo this yet. To remove it, quit Claude Desktop, open `claude_desktop_config.json` in a text
editor and delete the `"swarf": { … }` entry from `mcpServers` (and the comma before it, if it was the last entry), then
start Claude Desktop again.

The `.before-swarf` copy is the file as it was before Swarf last changed it. You can put it back instead, but only if you
haven't changed Claude Desktop's settings since: anything changed after that would be lost.

## If something goes wrong

- **"The swarf command line isn't with Swarf"**: this build of Swarf has no `cli` folder, so there's nothing for Claude
  Desktop to start. Download `swarf` from the [releases](https://github.com/renegadedynamics/swarf/releases) and add it
  by hand, as in the JSON above, with the downloaded program's path.
- **"Claude Desktop's settings can't be read"**: the file isn't valid JSON. Fix or remove the mistake it names, then run
  the command again.
- **Claude doesn't see Swarf's tools:** check you restarted Claude Desktop fully, and that the path in the entry exists.
