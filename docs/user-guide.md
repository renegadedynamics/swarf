# Plan: the user guide, help in the app, tutorials and examples

*Written 16 November 2026, at the owner's request, for release 0.1.0: "a complete guide, probably HTML-based, including
screenshots. Ideally the app should provide a way for users to view the documentation for an operation when selecting
it from the dropdown, or changing the operation's parameters. Tutorials, examples, and anything else you think would
help new users. A guide to setting up Swarf with Claude Code." The owner's decisions on its questions, the same day,
are under "Decided".*

## The principles

- **One source for each fact.** An operation's description and its parameters' are already in the code
  (`Operation.Documentation`, `Parameter.Documentation`, all 49 operations): the app shows them, and the guide's
  reference pages are **generated** from the same registry, so they can't disagree. The same goes for keyboard
  shortcuts (the palette's), the command line's commands and the assistants' tools.
- **Screenshots are made, not taken.** A tool opens sheets in the headless app (as the UI tests do) at a fixed size,
  in light and dark, and writes the pictures the guide uses. When the app changes, they're made again, so the guide
  never shows an older Swarf.
- **Every tutorial ends in a sheet that ships with the app,** so a reader can open the finished result from the palette
  (as the four examples are now) and compare.
- **Written for makers,** in British English, plainly: what to click, what you'll see, why. The design documents in
  `docs/` stay for contributors; the guide is a separate thing.

## The site

- **Static HTML, generated from Markdown**, with search, light and dark themes, and a sidebar. Proposed:
  **Astro Starlight** (MIT; Markdown pages, built-in search, works offline once loaded, builds to plain files). Node is
  already used by `tools/`. Alternatives: DocFX (.NET, but built for API documentation), MkDocs Material (Python; now
  in maintenance), or Swarf's own small generator in C# (no new toolchain, more to write).
- **Where:** `site/` in the repository; the generated pages and pictures are build output, not committed.
- **Hosted on GitHub Pages** (free for a public repository) at `renegadedynamics.github.io/swarf`, or a domain later:
  public, unlike the invite-only web app. Built and published by a workflow on each release tag, so the guide matches
  the release; `main`'s guide as a preview on demand.

## Help in the app

- **The palette:** the highlighted operation's description shows below the list (its first sentence beside each item
  too), so choosing an operation tells you what it does before you add it. The same for examples and commands.
- **The inspector:** each parameter's description shown under its field, short, rather than only in a tooltip on its
  label (tooltips are hard to find, and don't exist on touch); the operation's description stays at the top. A maker
  who knows them can put them away (owner, 31 December 2026): then each is a hover or a press of its name away.
- **"Open in the guide"** on the inspector and **F1** for the selected row open that operation's page: in the
  desktop app the copy of the guide installed with it, in the browser (decided: offline, and always the installed
  version's); in the web app the hosted guide, in a new tab.
- **Where the guide starts from inside Swarf** (*settled*, owner, 4 December 2026): F1 with nothing selected, the
  welcome's Read the guide and About's The guide open the window's page (`start/the-window/`, `Guide.Start`), not the
  site's front page, which is the website's landing page, written for someone who hasn't got Swarf yet.
- **A welcome panel** the first time Swarf opens (and from the palette after): open an example, start the first
  tutorial, open the guide, set up Claude.
- **The descriptions get a pass** for consistency and completeness first: one sentence that says what it makes, then
  what matters (the loud cases, which way is positive), each parameter's unit and default.

## The guide's contents

1. **Getting started:** installing (Windows, macOS, the web app's invitation), the window (a labelled screenshot:
   the sheet, the inspector, the view, the palette), moving round the view (orbit, pan, zoom, the view cube, fit),
   picking faces and edges, and the sheet's idea: rows, names, references, results.
2. **Tutorials,** each 10–20 minutes, building on the one before, each ending in an example sheet:
   1. *A bracket:* a box, rounded edges, a hole, by picking (fillet, chamfer, cut, the picks panel).
   2. *A link from a sketch:* sketch, extrude, join a boss, export for printing (STL and 3MF).
   3. *A constrained sketch:* sketch mode, constraints, dimensions, what's free, dragging.
   4. *Make it parametric:* an inputs group, names, changing a size and watching everything follow.
   5. *Patterns and programs:* a plate of holes by a loop and a function; mirror half a part.
   6. *Designing with Claude:* the chat panel, attaching a sketch photo, reviewing and accepting its changes.
3. **How-to guides,** a page each, short: shell an enclosure, engrave text, sweep a pipe or a spring, loft, thicken a
   surface, draft for a mould, split for printing, import nothing yet (said plainly), export STEP for other CAD.
4. **Concepts:** the sheet as a program (rows, blocks, names and their scope), selectors (why picks survive edits),
   new solid, join, cut and intersect, errors and warnings (wrong is loud, and what to do about each kind), the `.swarf`
   file, the C# export.
5. **Reference, generated:** every operation (description, parameters with units, defaults and ranges, a picture from a
   small example, the C# it exports), keyboard shortcuts (Windows and Mac), the `swarf` command line, the assistants'
   tools.
6. **Swarf with Claude Code** (below), and with Claude Desktop.
7. **Help:** troubleshooting (Windows SmartScreen, macOS Gatekeeper, the web app's browsers and WebGL 2, the browser's
   speed), and where to report a problem (GitHub issues).

## Swarf with Claude Code

A page, tested by following it on a clean machine:

- **What you get:** Claude reading and editing your sheet, checking its results by number and by picture.
- **Two ways:** live on the sheet open in Swarf (MCP: `swarf mcp`; the palette's "Use Swarf in Claude Code" gives the
  exact `claude mcp add` command), or on `.swarf` files with the command line (`swarf show`, `add`, `set`, `check`,
  `render`).
- **The skill:** installing `skills/swarf` so Claude knows the sheet model and the habit of checking as it goes.
- **A first session,** with prompts that work ("make a 60 × 40 plate with four M3 holes 5 mm from the corners") and
  what Claude's changes look like in Swarf (marked, undoable, accepted by you).
- **Costs and privacy:** your Anthropic account, nothing sent to Swarf.

docs/assistants.md and the skill have the facts; the page is their maker-facing form.

## Examples

Each tutorial's result, plus a few that show what Swarf can do: an enclosure with a lid (shell, split, text), a
parametric shelf bracket, a spring (helix and sweep), a cable clip (constrained sketch), a funnel (loft). In the
palette under Examples, each with a thumbnail in the welcome panel; also in the guide as downloads.

## The order

1. **The screenshot tool and the site's skeleton** (the generator chosen, the reference pages generated, published to
   GitHub Pages by hand once to check).
2. **Help in the app:** the palette's descriptions, the inspector's parameter help, "Open in the guide" and F1, and the
   descriptions' pass. Independent of the site's look, so it can start at once.
3. **Getting started and the tutorials,** with their example sheets, after release 0.1.0's feature freeze (step 1 of
   release-0.1.0.md), so the screenshots show what ships.
4. **How-to guides, concepts, Claude Code,** the welcome panel, the examples.
5. **A read-through by someone new to Swarf** (the owner, or a tester), following each tutorial on each platform.

Steps 1 and 2 can run beside the multithreaded viewer and packaging; 3 and 4 need the features settled.

## As built (16 November 2026)

Steps 1 to 4 are done (#63 to #73). The guide is `site/`: Getting started, six tutorials (each ending in an example
sheet in the palette), twelve how-to guides, eight concepts, four pages on Claude, help, and the reference generated
from the code (every operation with a picture drawn by Kerf, the shortcuts, the command line, the assistants' tools).

- **Pictures:** 37 screenshots of the whole app are made by documentation scenes (`DocScenes`, App) in the browser
  build, in headless Chrome (`tools/web/guide-screens.mjs`); the how-to scenes run each page's own recipe through the
  assistants' tools. Pictures of the chat panel and Claude Desktop can't be made that way (the browser build has
  neither), so those pages are text.
- **Checks:** `DocumentationTests` (every operation and parameter described), `ExampleTests` (every example evaluates
  cleanly), and the site build's link check (`tools/web/check-guide-links.mjs`). CI builds the whole guide.
- **The keys page** (*20 November 2026*) lists every key by where it works. No one place in the code knows them all,
  so `tools/Kerf.Swarf.Docs/Keys.cs` writes it by hand, taking the palette's commands' keys from the palette, and fails
  the guide's build if a palette shortcut, or a key any handler under `src/` acts on, isn't on the page.
- **In the app:** descriptions in the palette and the inspector, F1 and the help button, the guide carried by the
  desktop app and served on this machine (`GuideServer`), the welcome on first run.
- **Published:** GitHub Pages is on (from Actions); `guide.yml` publishes on a release tag or by hand.
- **Found while writing it,** for 0.1.0 or after: no version shown in the app (an About); no way in the chat panel to
  change or forget a stored API key; no command to take Swarf out of Claude Desktop; the Swarf skill isn't shipped
  with the app or the releases; the command line's release files are named by platform (swarf-win-x64.exe), so makers
  rename them; a new Draft row starts with the top faces, which always fails; there's no way to export a chosen row
  rather than the sheet's result; the inspector doesn't say how many solids a result is. Two wrong-and-silent cases
  were fixed or raised: a cut leaving nothing is an error (#72), and thickening past a centre is Kerf's request 11.

Step 5, a read-through by someone new to Swarf, is the owner's.

## Decided (owner, 16 November 2026)

1. **Astro Starlight** for the site, for now.
2. **GitHub Pages** for hosting.
3. **The desktop app carries the guide:** the built site ships inside the install, and "Open in the guide" and F1
   open the local copy in the browser, so help works offline and always matches the version installed. The web app
   links to the hosted guide.
4. **Pictures in the light theme only.**
5. **The welcome panel shows on first run** (and from the palette after).
