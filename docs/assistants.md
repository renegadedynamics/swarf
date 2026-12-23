# Claude and other assistants in Swarf

*A design, proposed 15 November 2026 and approved by the owner the same day, with the answers below (C21, roadmap
step 11). Nothing here is built yet.*

## The goal

Claude has proved very good at designing with Kerf. Swarf should let a maker do the same, and keep editing the result
by hand:

- **The minimum:** a Claude Code session can create and edit `.swarf` files that open and carry on in Swarf.
- **Ideally:** Claude works alongside the maker on the sheet that is open, the way Claude for Excel works in a
  workbook.

## The constraint

Most hobbyists have a Claude.ai plan (Free, Pro or Max), not an API account, and paying per token is a barrier.
Anthropic doesn't let third-party apps offer claude.ai sign-in or use a plan's limits ("Unless previously approved,
Anthropic does not allow third party developers to offer claude.ai login or rate limits for their products"; Agent
SDK overview). So Swarf can't have a chat panel of its own that runs on the maker's plan.

What a plan does cover: **Claude Code** and **Claude Desktop**, and both can call tools another program provides,
through the Model Context Protocol (MCP) or the command line. So the plan-friendly design is for Swarf to provide the
tools, and for Claude to come to Swarf through an app the maker already has.

## The options considered

| Option | Plan or API | Live on the open sheet | Inside Swarf | Notes |
|---|---|---|---|---|
| 1. A skill and a `swarf` command-line tool, for Claude Code | Plan | No: works on files | No | Least work; works today |
| 2. An MCP server for the running Swarf, for Claude Desktop and Claude Code | Plan | Yes, with undo | Beside it | Desktop only; other MCP clients work too |
| 3. A chat panel in Swarf, with the maker's own API key | API, paid per use | Yes | Yes | Best experience; a cost many hobbyists won't pay |
| 4. Free local models (Ollama, LM Studio) through 2 or 3 | Free | Through 2 or 3 | Through 3 | Much weaker at spatial design today |
| Ruled out: Swarf's own panel on the maker's plan | — | — | — | Not allowed without Anthropic's approval |

API prices per million tokens (input / output) at the time of writing: Haiku 5.5, $0.10 / $0.50; Sonnet 5.5, $2 / $10;
Opus 5.5, $4 / $20. As a rough guess, a design session would cost tens of cents to a few dollars on Sonnet.

## The proposal

**One set of assistant tools, three ways to reach it, built in that order: the command line (with a skill), then MCP,
then a panel.** The tools are written once. Each way of reaching them is a thin front end, so
nothing is thrown away as the next is added.

### The assistant tools

A new project, `Kerf.Swarf.Assist`, depending on Core and the app state (C6, C15) but not on any UI. Its tools work on
a sheet through Swarf's own commands, so an assistant can do no more than a maker can, and every edit is checked
and undoable:

- **Reading:** the sheet as text (each row's label, name, operation, arguments as the sheet shows them, and result or
  error); the operations available, with their parameters, units and defaults, generated from the registry (C11), so
  they never drift; one row in detail; the functions and their inputs.
- **Editing:** add a row (after a row, or into a block), set an argument (a value, a reference by name, a selector,
  a path), rename, delete, move, make a function, mark a parameter. Each tool call is one undo step, and every row it
  adds or changes is marked as the assistant's (below).
- **Checking:** evaluate, and give every error and warning loudly, naming the row ("row 4, Fillet: the radius is too
  large; the largest that fits is 1.8 mm"). An assistant is told what's wrong; it never guesses from silence.
- **Seeing:** a picture of a row's result, drawn by Kerf's own renderer (no window needed), from a named view
  (isometric, top, front, right) with any selection marked; and measurements (volume, area, size, counts).
- **Files:** open, save, export (C#, STL, 3MF, glTF, STEP, BREP, SVG, DXF) and import (STEP, FreeCAD, BREP, STL, 3MF, glTF, SVG, DXF: the `import` tool, `swarf import`), only at paths the caller gives; an import reads only the file named, an ordinary file of a kind Swarf imports (C28); an STL's unit is the `units` argument (`--units`), the maker's answer: an assistant asks and never guesses, as a unit given is warned of by nothing. Without it the mesh is read as millimetres and warned.

Names are how an assistant refers to rows, as a maker does (C7). Where a row has none, its label ("row 6, body 2")
works too.

### Marking the assistant's edits

Rows an assistant adds or changes are marked in the sheet until the maker touches them (owner, 15 November 2026), so
the maker can see at a glance what to look over:

- **In the sheet:** a small mark beside the row's name, in the accent colour, with a tooltip: "Added (or changed) by an
  assistant. Edit it, or accept it, to clear this."
- **Cleared by the maker touching the row:** any edit of it in the inspector or the sheet, or **Accept** on the row.
  The palette's **Accept the assistant's changes** clears every mark at once. Selecting a row only looks; it doesn't
  clear.
- **Kept with the sheet:** the mark is saved in the file, as an optional `"assistant": true` on the row, so edits made
  by the command line show when the file is opened in Swarf. An older Swarf ignores it. It is the state of the
  sheet, so undo and redo restore it with the rest.
- **The exported C# carries no mark.** It describes the model, not who made it.

### Front end 1: the command line and a skill

- **`swarf`**, a command-line program, runs the assistant tools on a `.swarf` file: `swarf show model.swarf`,
  `swarf add model.swarf part.box length=40mm --after 3`, `swarf check model.swarf`, `swarf render model.swarf 7 --view
  iso --out out.png`, `swarf ops`. Its output is plain text that is easy for Claude to read. An option a command
  doesn't take is refused, naming those it does.
- **A Swarf skill** (`skills/swarf/`, installable in Claude Code) teaches the sheet model: rows and the row above,
  names and references, selectors and why they beat numbers, blocks, loops and functions, and the habit of checking
  and rendering after every few edits. Its list of operations comes from `swarf ops`, not from text copied into it.
- **Published on its own, needing no .NET installed** (owner, 15 November 2026: most makers won't have the .NET
  runtime). It is built as a self-contained single file for Windows (x64 and Arm64), macOS (Arm64) and Linux (x64),
  attached to each GitHub release. It also ships beside the desktop app, so installing Swarf gives you `swarf` too.
  A .NET tool on NuGet can come later for developers, if anyone asks.
- **Why first:** it is the least work, and it gives the owner's minimum straight away, in the way the owner already
  works with Kerf.
- **Its limit:** it edits files. If the same file is open in Swarf, Swarf should notice the change on disk and offer
  to reload (a small app change, worth having anyway).

### Front end 2: MCP for the running Swarf

- **The desktop app listens on a local pipe** (a named pipe on Windows, a Unix socket elsewhere), for this user only.
- **`swarf mcp`** is an MCP server over standard input and output, which is how Claude Desktop starts local servers.
  It passes calls to the running Swarf through the pipe, or, if none is running, works on a file as the command line
  does. Claude Code can use it the same way. A Swarf opened after it is found at the next call that needs the open graph
  (*proposed*, 23 December 2026, C21).
- **What the maker sees:** Claude's edits appear in the sheet as they happen, each one undoable. A small banner shows
  that an assistant is connected, with a button to disconnect. The assistant can also read what the maker has
  selected and picked, so "fillet these edges" works.
- **Setting it up:** a palette command adds Swarf to Claude Desktop's configuration (after asking), so the maker
  doesn't edit JSON by hand.
- **Not in the browser:** a web page can't host a local server. The browser version waits for front end 3.
- **The C# MCP SDK** (`ModelContextProtocol` on NuGet) is the likely library. Check its licence against C2 first.

### Front end 3: a panel with the maker's own key

Planned (owner, 15 November 2026: "apart from anything else, it will make for an amazing demo"). It comes after 1 and
2, which will have shown what the tools and the skill need.

- **What it is:** a chat panel in Swarf's sidebar. The maker asks in words ("make a bracket 60 mm long with two M5
  holes"); Claude works through the same assistant tools, and the sheet fills in as it goes, marked as above. It sees
  the selection and picks, so "round these edges" works, and it can look at its own result through the renderer
  before saying it's done.
- **How:** the Anthropic C# SDK's tool runner over the assistant tools, with the skill's guidance as the system
  prompt. The model is the maker's choice, with the price shown beside each: Opus 5.5 by default, Sonnet 5.5, or
  Haiku 5.5 for cheap quick edits.
- **The key:** the maker's own API key, kept in the platform's credential store (Windows Credential Manager, the macOS
  Keychain, the Secret Service on Linux), never in a `.swarf` file or a settings file in plain text. Swarf shows
  what each conversation has cost so far, from the API's usage figures.
- **In the browser:** the only way to have an assistant there. The page calls the API directly with the maker's key,
  which the API allows when the page asks for it; the key is kept in the browser's storage for that site, and the
  panel says so plainly.
- **Local models** (Ollama, LM Studio) through the same panel are a possible later addition, with their limits stated.
- **Demo:** a scripted showcase session on an example (the sketched link, say), so the panel can be shown off without
  a live key, with a clear note that it's a recording.
- *As built:* see C21 in [conventions.md](conventions.md). It uses a loop of its own rather than the SDK's tool runner,
  so each tool call shows as it happens. The browser version isn't done yet.

## Rules

- **The assistant is a user, not a back door.** It acts only through the commands a maker can use, which keep C15's
  undo, C7's scope and C14's selectors.
- **Wrong must be loud,** to the assistant as to the maker: every failure and warning reaches it in words.
- **Nothing leaves the machine** except what the maker's own Claude app sends. Swarf runs no service, holds no key
  (until front end 3), and listens only locally.
- **Files only where asked:** the tools read and write only the paths given to them.

## What to test

- The assistant tools, with xUnit, as Core and the app are tested: each tool's text, each edit's undo, each error's
  wording.
- The command line, end to end on example sheets.
- The MCP server against an MCP client in the tests (the C# SDK has one), over a real pipe to a headless Swarf.
- The skill, by hand at first: a Claude Code session given a few design tasks (a bracket, a plate of holes, a
  sketched link), noting where it goes wrong, and improving the skill and the tools' messages from that.

## The owner's answers (15 November 2026)

1. **The order:** approved: the command line and skill, then MCP, then the panel.
2. **Publishing the command line:** on its own, as self-contained programs needing no .NET installed, not as a .NET
   tool, since most makers won't have the runtime. (Above, under front end 1.)
3. **Marking the assistant's edits:** yes, in the sheet until the maker touches the row. (Above.)
4. **The panel:** planned, not left out. (Above, under front end 3.)

## Sources

- [Agent SDK overview](https://code.claude.com/docs/en/agent-sdk/overview): the policy on claude.ai sign-in for
  third-party products.
- [Claude Help Center: custom connectors](https://support.claude.com/en/articles/11175166): remote connectors on all
  plans; local servers configured separately in Claude Desktop.
