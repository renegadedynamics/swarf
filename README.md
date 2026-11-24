<img src="assets/logo/swarf-128.png" width="96" alt="Swarf's logo: a curl of swarf in an S, on orange" align="right" />

# Swarf

[![CI](https://github.com/renegadedynamics/swarf/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/renegadedynamics/swarf/actions/workflows/ci.yml)

A CAD application for makers, built on [Kerf](https://github.com/renegadedynamics/kerf), the pure managed C# CAD
kernel. It runs on the desktop, with the aim of running in the browser through WebAssembly too.

A Swarf model is a **graph**: a list of nodes, each holding an optional name, an operation and its result. A node works
on the node before it unless it names another, so a model reads top to bottom like a recipe and branches only where you ask
it to. Because Kerf's values never change, every node's result is kept: you can look at the model as it was at any node,
and editing a node recalculates only what depends on it. A graph can be exported as readable C# using Kerf.Modeling.

**Status:** heading for 0.1.0, the first release ([docs/release-0.1.0.md](docs/release-0.1.0.md)); release
candidates are on the [releases page](https://github.com/renegadedynamics/swarf/releases), and
[CHANGELOG.md](CHANGELOG.md) says what's in them. The [user guide](https://renegadedynamics.github.io/swarf/) is for
makers using Swarf. This README is for building it: start with [docs/vision.md](docs/vision.md), then
[docs/conventions.md](docs/conventions.md) and [docs/roadmap.md](docs/roadmap.md).

## Installing

Each release on the [releases page](https://github.com/renegadedynamics/swarf/releases) has the following.

- **Windows x64:** `Swarf-win-Setup.exe`. It installs just for you, with no administrator's prompt, and adds Swarf to
  the Start menu. `Swarf-win-Portable.zip` runs without installing. The installer isn't signed yet, so the first time,
  SmartScreen says "Windows protected your PC": choose **More info**, then **Run anyway**.
- **macOS, Apple silicon:** `Swarf-osx-Setup.pkg` puts Swarf in Applications. `Swarf-osx-Portable.zip` is the app on
  its own. Release candidates may be unsigned, and then macOS won't open them at first. Try once, then go to
  System Settings › Privacy & Security and choose **Open Anyway**.
- **macOS, Intel:** `Swarf-osx-x64-Setup.pkg` and `Swarf-osx-x64-Portable.zip`, the same for a Mac with an Intel
  processor. **About This Mac** says which you have: a Chip (Apple M1 and later) or a Processor (Intel). The Apple
  silicon app won't open on an Intel Mac; the Intel one runs on Apple silicon through Rosetta, more slowly, and says so.
- **Linux x64:** `Swarf.AppImage`, the whole app in one file. Keep it in a folder of your own (`~/Applications`, say),
  `chmod +x` it and run it. The first time, it offers to add itself to the applications menu and to open `.swarf`
  files; the palette adds or removes that later. It needs FUSE 2 (`libfuse2t64` on Ubuntu 24.04), or
  `--appimage-extract-and-run`.
- **The command line:** `swarf-win-x64.zip`, `swarf-osx-arm64.tar.gz`, `swarf-osx-x64.tar.gz` and
  `swarf-linux-x64.tar.gz`, each a single file, `swarf` (`swarf.exe` on Windows), that needs no .NET. The desktop app
  includes it too, in its `cli` folder.
- **The Swarf skill** for Claude Code: `swarf-skill.zip`.
- **The web app** runs in a browser, by invitation while it's in beta: ask the owner.

An installed Swarf offers to update itself when a newer release comes out, each package from its own feed. The other
files on a release (`releases.*.json`, `RELEASES*`, `assets.*.json` and the `.nupkg` files) are what those updates
read. An AppImage updates by replacing its own file: where its folder isn't yours, it says beforehand that updating
will ask for an administrator's password, it refuses only where nobody could replace it, and an update that fails is
said at the next start, with Velopack's reason, beside the offer to try again.

The Linux and Intel Mac packages are new: so far they have been tried only by the release's automatic checks, not yet
on a real Linux desktop or Intel Mac. The checks start the AppImage and make it open and draw a graph (as they do the
Windows program). Both Mac apps are started too, the Intel one under Rosetta, and must show their window and work out
a graph, but that check can't see the 3D view, as GitHub's Macs have no OpenGL.

## Building

You need the [.NET SDK](https://dotnet.microsoft.com/download) 10.0.400 or later (`global.json` pins the feature band),
and for the browser head the `wasm-tools` workload: `dotnet workload install wasm-tools`.

```
dotnet build Swarf.slnx -c Release
dotnet test Swarf.slnx -c Release
dotnet run --project src/Kerf.Swarf.Desktop -c Release
```

These work the same on Windows, Linux and macOS (so far run by hand on Apple silicon; Intel Macs are built and checked
by the release workflow). On a Mac, start a build with
`dotnet run` as above, or `dotnet src/Kerf.Swarf.Desktop/bin/Release/net10.0/Swarf.dll`. The `Swarf` program beside it
only finds .NET where Microsoft's installer puts it, so with .NET from Homebrew it stops with "You must install .NET"
(setting `DOTNET_ROOT` to `$(brew --prefix dotnet)/libexec` also works). To build one that needs no .NET at all, as the
installers do, publish it self-contained:
`dotnet publish src/Kerf.Swarf.Desktop -c Release -r osx-arm64 --self-contained -o artifacts/swarf-osx`, then run
`artifacts/swarf-osx/Swarf` (`osx-x64`, `win-x64` and `linux-x64` too).

The browser head has two builds (conventions C4). Build each in a clean folder: switching between them over an old
`obj/` gives a runtime that fails at start-up.

- **Single-threaded** (the default), which runs anywhere, VS Code's webviews included:
  `dotnet publish src/Kerf.Swarf.Browser -c Release -o artifacts/browser-single`
- **Multithreaded**, for the web app, which keeps the page responsive while Kerf works:
  `dotnet publish src/Kerf.Swarf.Browser -c Release -o artifacts/browser-threads -p:WasmEnableThreads=true`.
  Serve it with `Cross-Origin-Opener-Policy: same-origin` and `Cross-Origin-Embedder-Policy: require-corp`, without
  which it won't start.

In the app, Ctrl+K (or Space) opens the command palette, which adds nodes and runs every command; "Example: a bracket"
opens a graph to try. Up and Down select nodes, Alt+Up and Alt+Down move them, Delete deletes one, Ctrl+Z and Ctrl+Y
undo and redo, Ctrl+N, Ctrl+O, Ctrl+S and Ctrl+Shift+S are the file commands, and F fits the model in the view. On a
Mac, Cmd and Option take the places of Ctrl and Alt, and redo is Cmd+Shift+Z; the app's labels name them that way.

To see what the browser build draws without a window on screen, `node tools/browser-screenshots.mjs
<publish folder>/wwwroot <output folder>` (Node 22 or later, and Chrome) opens it in headless Chrome, opens the example,
selects a node, adds a selector, orbits and uses the view cube, and saves a screenshot after each. The UI tests save
headless screenshots of the app in both themes in their output folder's `screenshots`. To capture the desktop app in a
real window, optionally after one click, use `tools/desktop/capture.ps1` on Windows or `tools/desktop/capture.swift` on
a Mac (`swift tools/desktop/capture.swift --exe <build folder>/Swarf --out shot.png`; it needs the Screen Recording
permission, and Accessibility to click).

## The user guide

The guide is in `site/`: Astro Starlight pages, with its reference pages (every operation, the shortcuts, the command
line and the assistants' tools) generated from the code by `tools/Kerf.Swarf.Docs`. To build it (Node 22.12 or later):

```
cd site
npm ci
npm run build      # or npm run dev, to work on it with live reloading
```

It's published at https://renegadedynamics.github.io/swarf/ on each release, and ships inside the desktop app.

## Designing with Claude

Claude can work on the graph open in Swarf, live, through MCP (C21, [docs/assistants.md](docs/assistants.md)): its
edits appear as it makes them, each one undoable, marked until you edit or accept them, with a banner while it's
connected.

- **Claude Desktop:** in Swarf, open the palette (Ctrl+K, or Cmd+K on a Mac) and run **Add Swarf to Claude Desktop**; restart Claude
  Desktop; then ask Claude to work on the graph open in Swarf.
- **Claude Code:** run **Use Swarf in Claude Code** in the palette for the exact command, which is
  `claude mcp add swarf -- <Swarf's folder>/cli/swarf mcp`.

**In Swarf itself,** with your own Anthropic API key (paid per use, not a Claude.ai plan): click the sparkles button at the top
right, or run **Chat with Claude** in the palette. Swarf uses the key in `ANTHROPIC_API_KEY` if there is one, or asks
for it and keeps it in the system's own store: Windows Credential Manager, the macOS Keychain, or the Secret Service on
Linux (through `secret-tool`; without it, Swarf keeps the key only until it closes). Choose the model (Opus 5.5 by default; Sonnet 5.5 and Haiku 5.5 cost
less); the panel shows what the conversation has cost so far. Claude can search the web for real-world sizes (a
motor's mounting holes, say), at about a cent a search; the globe button at the top of the panel turns that off. To
show Claude something, attach a photo, a drawing or a datasheet PDF with the paperclip, drop it on the panel, or paste
a picture. Asking for a flat link (50 mm between its hole centres,
16 mm wide, two 6 mm holes, 4 mm thick, sizes easy to change) cost about $0.13 with Opus 5.5. To see it without a key, run **Showcase: watch Claude design a
link** in the palette: a recording of a real conversation, whose edits Swarf makes again as you watch.

When Swarf isn't running, the same tools work on .swarf files. Claude Code can also use the `swarf` command line with
the Swarf skill, without MCP; you open the result in Swarf and carry on (Swarf offers to reload a file open in it when
it changes on disk).

1. **Get `swarf`:** download the file for your platform from a [release](https://github.com/renegadedynamics/swarf/releases)
   (it needs no .NET), put it on your PATH, and check it with `swarf ops box`. Or build it:
   `dotnet publish src/Kerf.Swarf.Cli -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o artifacts/swarf`
   (`osx-arm64`, `osx-x64`, `linux-x64` and `win-arm64` too).
2. **Add the skill:** copy `skills/swarf` into `~/.claude/skills/` (for every project) or a project's `.claude/skills/`.
3. Ask Claude Code for a part: "make a bracket in bracket.swarf, 60 by 40 mm, with two M5 holes".

`swarf help` lists the commands.

## Building with a changed Kerf

Swarf is Apache 2.0; it uses Kerf.Kernel, which is LGPL 2.1 with the Open CASCADE exception (see [NOTICE](NOTICE) and
[licences/](licences)). The desktop app keeps Kerf's assemblies as separate files. The browser builds that are
published are compiled ahead of time, so Kerf.Kernel's code is inside their one runtime binary (`dotnet.native.wasm`).
Either way, a changed Kerf goes in by building Swarf from source against it. About Swarf, in the app, links to the
commit it was built from and to Kerf's source at the version it uses. To run Swarf with a Kerf you have changed:

1. **Get the source.** Swarf at the commit About shows, and [Kerf](https://github.com/renegadedynamics/kerf) at the tag
   for the version in [Directory.Packages.props](Directory.Packages.props) (`v0.9.0` for `Kerf.Modeling` 0.9.0), then
   make your change to Kerf.
2. **Pack your Kerf as NuGet packages, with a version of its own.** You need the .NET SDK and PowerShell (`pwsh`, on any
   platform). In Kerf's repository, after committing your change (the script packs the committed `HEAD`):
   `kernel/tools/pack-nuget.ps1 -Suffix local.1 -SketchingSuffix local.1 -Out <folder>`. This gives
   `Kerf.Modeling` and `Kerf.Sketching` version `0.9.0-local.1`, and the kernel's four packages beside them. Outside
   Windows add `-SkipVerify`: the script's own checks run Windows programs. The packages are checked either way.
3. **Point Swarf at them.** In Swarf's folder, `dotnet nuget add source <folder> --name local-kerf` (or a
   `nuget.config`). *While GitHub is unavailable* (C5) Swarf's own `nuget.config` maps Kerf's packages to a folder of
   the owner's, and a source added by `dotnet nuget add source` has no mapping, so Kerf's packages never come from it:
   put your folder in `nuget.config` in place of `kerf-local-feed` instead. Then set both `Kerf.Modeling`'s and
   `Kerf.Sketching`'s versions in `Directory.Packages.props` to yours (`0.9.0-local.1`).
4. **Build.** The desktop app as above. The browser build as it is published, compiled ahead of time, needs the
   `wasm-tools` workload (`dotnet workload install wasm-tools`) and takes 5 to 12 minutes:

   ```
   dotnet publish src/Kerf.Swarf.Browser -c Release -o artifacts/web -p:WasmEnableThreads=true -p:RunAOTCompilation=true
   ```

   That is the web app's build; leave out `-p:WasmEnableThreads=true` for the single-threaded one under `/basic/`, and
   publish each from a clean folder (`obj/` removed). Serve `artifacts/web/wwwroot` with the
   `Cross-Origin-Opener-Policy: same-origin` and `Cross-Origin-Embedder-Policy: require-corp` headers
   (`tools/web/serve.mjs` does). About then shows your Kerf's version.

Swarf's CI follows these steps on every push to `main` and the release branches: it packs Kerf at the tag Swarf uses with a version of its own,
publishes the web app's build against it, checks the build holds that version, and starts it
(`.github/workflows/ci.yml`, "Rebuilt with a changed Kerf").
