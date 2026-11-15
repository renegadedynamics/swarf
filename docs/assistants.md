# Claude and other assistants in Swarf

*A design, proposed 15 November 2026 for the owner to approve (C21, roadmap step 11). Nothing here is built yet.*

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
then (later, optionally) a panel.** The tools are written once. Each way of reaching them is a thin front end, so
nothing is thrown away as the next is added.

### The assistant tools

A new project, `Kerf.Swarf.Assist`, depending on Core and the app state (C6, C15) but not on any UI. Its tools work on
a sheet through Swarf's own commands, so an assistant can do no more than a maker can, and every edit is checked
and undoable:

- **Reading:** the sheet as text (each row's label, name, operation, arguments as the sheet shows them, and result or
  error); the operations available, with their parameters, units and defaults, generated from the registry (C11), so
  they never drift; one row in detail; the functions and their inputs.
- **Editing:** add a row (after a row, or into a block), set an argument (a value, a reference by name, a selector,
  a path), rename, delete, move, make a function, mark a parameter. Each tool call is one undo step.
- **Checking:** evaluate, and give every error and warning loudly, naming the row ("row 4, Fillet: the radius is too
  large; the largest that fits is 1.8 mm"). An assistant is told what's wrong; it never guesses from silence.
- **Seeing:** a picture of a row's result, drawn by Kerf's own renderer (no window needed), from a named view
  (isometric, top, front, right) with any selection marked; and measurements (volume, area, size, counts).
- **Files:** open, save, export (C#, STL, 3MF, STEP), only at paths the caller gives.

Names are how an assistant refers to rows, as a maker does (C7). Where a row has none, its label ("row 6, body 2")
works too.

### Front end 1: the command line and a skill

- **`swarf`**, a .NET tool, runs the assistant tools on a `.swarf` file: `swarf show model.swarf`,
  `swarf add model.swarf "part.box" --after 3 --set length=40mm`, `swarf check`, `swarf render --row 7 --view iso
  out.png`, `swarf ops`. Its output is plain text (or JSON with `--json`) that is easy for Claude to read.
- **A Swarf skill** (`skills/swarf/`, installable in Claude Code) teaches the sheet model: rows and the row above,
  names and references, selectors and why they beat numbers, blocks, loops and functions, and the habit of checking
  and rendering after every few edits. Its list of operations comes from `swarf ops`, not from text copied into it.
- **Why first:** it is the least work, and it gives the owner's minimum straight away, in the way the owner already
  works with Kerf.
- **Its limit:** it edits files. If the same file is open in Swarf, Swarf should notice the change on disk and offer
  to reload (a small app change, worth having anyway).

### Front end 2: MCP for the running Swarf

- **The desktop app listens on a local pipe** (a named pipe on Windows, a Unix socket elsewhere), for this user only.
- **`swarf mcp`** is an MCP server over standard input and output, which is how Claude Desktop starts local servers.
  It passes calls to the running Swarf through the pipe, or, if none is running, works on a file as the command line
  does. Claude Code can use it the same way.
- **What the maker sees:** Claude's edits appear in the sheet as they happen, each one undoable. A small banner shows
  that an assistant is connected, with a button to disconnect. The assistant can also read what the maker has
  selected and picked, so "fillet these edges" works.
- **Setting it up:** a palette command adds Swarf to Claude Desktop's configuration (after asking), so the maker
  doesn't edit JSON by hand.
- **Not in the browser:** a web page can't host a local server. The browser version waits for front end 3.
- **The C# MCP SDK** (`ModelContextProtocol` on NuGet) is the likely library. Check its licence against C2 first.

### Front end 3, later and optional: a panel with the maker's own key

A chat panel in Swarf for makers with an API key (or a local model), using the same tools through the Anthropic C#
SDK's tool runner. It would be the only way to have an assistant in the browser version. Not until 1 and 2 have shown
what works; and the key must be stored with the platform's credential store, never in a `.swarf` file.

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

## Open questions for the owner

1. Approve the order (command line and skill, then MCP, then perhaps a panel)?
2. Should the `swarf` command-line tool be published on NuGet (`dotnet tool install -g Swarf.Cli`), and the skill
   alongside it in this repository?
3. Are Claude's edits marked in the sheet (a small "edited by assistant" mark until the maker touches the row), or is
   undo enough?
4. Front end 3: worth planning for now, or left out until asked?

## Sources

- [Agent SDK overview](https://code.claude.com/docs/en/agent-sdk/overview): the policy on claude.ai sign-in for
  third-party products.
- [Claude Help Center: custom connectors](https://support.claude.com/en/articles/11175166): remote connectors on all
  plans; local servers configured separately in Claude Desktop.
