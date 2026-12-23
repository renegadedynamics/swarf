---
title: Swarf with Claude Desktop
description: Let Claude Desktop work on the graph open in Swarf, with one palette command.
sidebar:
  order: 3
---

Claude Desktop, Anthropic's app for Windows and macOS, can work on the graph open in Swarf, live: you ask in Claude
Desktop, and the nodes appear in Swarf as Claude adds them. It runs on your Claude plan, so there's no API key to set up
and nothing paid per use.

This needs Swarf's desktop app, for Windows or a Mac. Claude Desktop isn't made for Linux: there, use
[Claude Code](/swarf/claude/claude-code/) with the `swarf` command line instead, which works with Swarf's AppImage
the same way.

## Add Swarf to Claude Desktop

1. Install [Claude Desktop](https://claude.ai/download) and sign in, if you haven't.
2. In Swarf, open the palette ([Ctrl+K](/swarf/reference/shortcuts/), or Cmd+K on a Mac) and run **Add Swarf to Claude Desktop**.
3. Swarf asks first, naming the file it will change. Click **Add**.
4. Swarf says what it did. **Restart Claude Desktop**, so it reads its settings again: quit it fully rather than only
   closing its window.


Then, in Claude Desktop, ask Claude to work on the graph open in Swarf: "Look at the graph open in Swarf and add a
2 mm fillet to the plate's top edges." Claude Desktop may ask your permission the first time it uses one of Swarf's
tools.

While Claude is connected, Swarf shows a banner saying an assistant is connected, with a **Disconnect** button. Claude's
nodes are marked in the graph, and each edit is one undo step, as in
[the chat panel](/swarf/claude/the-chat-panel/#claudes-changes-in-the-graph).


If Swarf isn't running, Claude can still use Swarf's tools on `.swarf` files, given the file's full path. Open Swarf later,
and Claude finds it the next time it needs the open graph. If you close Swarf, or click **Disconnect**, restart Claude Desktop to
connect it again.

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

Running the command again brings the entry up to date, which is what to do if you move Swarf to another folder. The
`.before-swarf` copy stays as it was: the file before Swarf was first added.

Nothing goes to Swarf's makers. `swarf mcp` talks to the running Swarf through a local pipe that only your own user
account can open.

## Removing it

Run **Remove Swarf from Claude Desktop** from the palette (**Ctrl+K**, or **Cmd+K** on a Mac). Swarf asks first, then takes its `swarf` entry
out of `mcpServers`, keeping everything else in the file as it is now, and the banner says so. Restart Claude Desktop.

The `.before-swarf` copy is the file as it was before Swarf was first added. You can put it back instead, but only if
you haven't changed Claude Desktop's settings since: anything changed after that would be lost, which is why the
command removes the entry rather than restoring the copy.

## If something goes wrong

- **"The swarf command line isn't with Swarf"**: this build of Swarf has no `cli` folder, so there's nothing for Claude
  Desktop to start. Download `swarf` from the [releases](https://github.com/renegadedynamics/swarf/releases) and add it
  by hand, as in the JSON above, with the downloaded program's path.
- **"Claude Desktop's settings can't be read"**: the file isn't valid JSON. Fix or remove the mistake it names, then run
  the command again.
- **Claude doesn't see Swarf's tools:** check you restarted Claude Desktop fully, and that the path in the entry exists.
