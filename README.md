<img src="assets/logo/swarf-128.png" width="96" alt="Swarf's logo: a curl of swarf in an S, on orange" align="right" />

# Swarf

A CAD application for makers, built on [Kerf](https://github.com/renegadedynamics/kerf), the pure managed C# CAD
kernel. It runs on the desktop, with the aim of running in the browser through WebAssembly too.

A Swarf model is a **sheet**: a list of rows, each holding an optional name, an operation and its result. A row works
on the row above unless it names another, so a model reads top to bottom like a recipe and branches only where you ask
it to. Because Kerf's values never change, every row's result is kept: you can look at the model as it was at any row,
and editing a row recalculates only what depends on it. A sheet can be exported as readable C# using Kerf.Modeling.

**Status:** the solution is set up; the app itself is a placeholder until roadmap step 6. It runs on Windows and in the
browser. **Not yet on Linux or macOS:** Kerf.Modeling 0.6.0's assemblies are precompiled for Windows x64, and .NET
there rejects them; it waits on a fixed Kerf package. Start with [docs/vision.md](docs/vision.md), then [docs/conventions.md](docs/conventions.md) and
[docs/roadmap.md](docs/roadmap.md).

## Building

You need the [.NET SDK](https://dotnet.microsoft.com/download) 10.0.400 or later (`global.json` pins the feature band),
and for the browser head the `wasm-tools` workload: `dotnet workload install wasm-tools`.

```
dotnet build Swarf.slnx -c Release
dotnet test Swarf.slnx -c Release
dotnet run --project src/Kerf.Swarf.Desktop -c Release
```

The browser head has two builds (conventions C4). Build each in a clean folder: switching between them over an old
`obj/` gives a runtime that fails at start-up.

- **Single-threaded** (the default), which runs anywhere, VS Code's webviews included:
  `dotnet publish src/Kerf.Swarf.Browser -c Release -o artifacts/browser-single`
- **Multithreaded**, for the web app, which keeps the page responsive while Kerf works:
  `dotnet publish src/Kerf.Swarf.Browser -c Release -o artifacts/browser-threads -p:WasmEnableThreads=true`.
  Serve it with `Cross-Origin-Opener-Policy: same-origin` and `Cross-Origin-Embedder-Policy: require-corp`, without
  which it won't start.

In the app, Ctrl+K (or Space) opens the command palette, which adds rows and runs every command; "Example: a bracket"
opens a sheet to try. Up and Down select rows, Alt+Up and Alt+Down move them, Delete deletes one, Ctrl+Z and Ctrl+Y
undo and redo, Ctrl+N, Ctrl+O, Ctrl+S and Ctrl+Shift+S are the file commands, and F fits the model in the view.

To see what the browser build draws without a window on screen, `node tools/browser-screenshots.mjs
<publish folder>/wwwroot <output folder>` (Node 22 or later, and Chrome) opens it in headless Chrome, opens the example,
selects a row, adds a selector, orbits and uses the view cube, and saves a screenshot after each. The UI tests save
headless screenshots of the app in both themes in their output folder's `screenshots`.

## Building with a changed Kerf

Swarf is Apache 2.0; it uses Kerf.Kernel, which is LGPL 2.1 with the Open CASCADE exception (see [NOTICE](NOTICE)).
To run Swarf with a Kerf you have changed:

1. Pack your Kerf as NuGet packages, with a version of your own: in Kerf's repository,
   `kernel/tools/pack-nuget.ps1 -Suffix local.1 -Out <folder>`.
2. Add that folder as a package source (`dotnet nuget add source <folder> --name local-kerf`, or a `nuget.config`).
3. Set `Kerf.Modeling`'s version in [Directory.Packages.props](Directory.Packages.props) to yours, and build as above.

The desktop app and the browser build keep Kerf's assemblies as separate files, so the result uses your Kerf
throughout.
