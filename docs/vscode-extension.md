# The VS Code extension: a plan

*Written 19 November 2026, for release 0.2.0 (release-0.2.0.md, "The way to 0.2.0", step 4). For the owner's approval
before any of it is built.*

## What's agreed

From vision.md, "Beyond the app": a `Show(part)` call in a user's C# program sends the model to a viewer in VS Code, as
build123d's OCP CAD Viewer does. Conventions.md names the pieces as "later": `Kerf.Swarf.Show` (the client) and a VS
Code extension folder. Spike B showed the viewer's browser build running in a VS Code webview at 60 fps, single-
threaded (webviews aren't cross-origin isolated), with a `<base>` tag, files fetched from JavaScript, and messages
rather than a server inside the webview.

## How OCP CAD Viewer does it

OCP CAD Viewer is the model the vision names, and makers who script CAD in Python know it:

- The extension opens a viewer in a webview beside the code and listens on a local port (3939 by default).
- `show(...)` in the maker's program sends the shapes there over a local connection, tessellated in the program; the
  viewer replaces what it shows, keeping the camera unless asked not to.
- The maker runs the script again (or on save) to see the change; there's no live link back to the program.
- The viewer has an object tree, clipping planes with capped faces, measuring and picking.

What it shows us: the program does the modelling and meshing, the viewer only draws, and the loop is "save, run, look".
Swarf has the same pieces: Kerf models in the program, `SceneItem` meshes keeping Kerf's numbering (C17), and a viewer
that runs in a webview.

## What a maker gets

```csharp
#:package Kerf.Modeling@0.8.*
#:package Kerf.Swarf.Show@0.2.*
using Kerf.Modeling;
using Kerf.Swarf.Show;

Part plate = new Box(80, 50, 6);
Part boss = new Cylinder(8, 20);
Viewer.Show(("plate", plate), ("boss", boss));
```

- **`dotnet run bracket.cs`** in VS Code's terminal: .NET 10's file-based programs make a single C# file a script,
  which suits makers as Python suits build123d's.
- **The Swarf viewer opens beside the code** (or updates, if it's open) with the shapes named in a list, each its own
  body: orbit, pan, zoom, the view cube, fit, orthographic, sections and section boxes, focus, exploded views, hidden
  edges: the viewer's own features, as in Swarf.
- **Picking** shows what's under the cursor and what's picked (a face's kind and area, an edge's length, a point's
  coordinates) in the viewer's status line, with Kerf's index, as a start for writing selectors in code.
- **Running again replaces what's shown**, keeping the camera, so a change can be compared at once.
- **Wrong is loud:** with no viewer listening, `Show` writes a warning naming where it looked (the program still
  finishes: showing is a side effect, not its result). A shape that can't be meshed is shown as an error in the list,
  never left out quietly.

## How it works

**`Kerf.Swarf.Show`** (a NuGet package, net10.0):

- `Viewer.Show(params (string Name, IShape Shape)[])`, `Viewer.Show(IShape)` and overloads for parts, sketches and
  lists, sent as one scene.
- It meshes each shape with `SceneItem.FromShape` (Scene's code, so the numbering is the viewer's), and sends the
  meshes (vertices, normals, indices, face ranges, edge polylines) in a small binary format with a version number, so
  an older extension refuses a newer format by saying so.
- It finds the viewer through `SWARF_VIEWER` (an address and a token), which the extension puts into VS Code's
  terminals and debug sessions; without it, `http://127.0.0.1:3940` (not 3939, OCP's). An HTTP POST, nothing more.
- It references Kerf.Modeling and carries Kerf.Swarf.Scene inside (or Scene is published too: see the decisions).

**The extension** (`vscode/`, TypeScript, no runtime dependencies):

- Started when VS Code starts (cheap: a listener only). A local HTTP server in the extension host on 127.0.0.1 alone,
  taking scenes with the token, up to a size limit; the token keeps another process from drawing in the viewer.
- It opens the viewer webview beside the editor on the first scene, or with **Swarf: Open viewer**, and hands each
  scene to it by message.
- **Swarf: Viewer port** and a status bar item say where it listens, and whether the port was taken (then the next
  free one, and the terminals' `SWARF_VIEWER` says which).

**The viewer in the webview** (`Kerf.Swarf.Show.Web`, a new browser head):

- Only the viewer: `Kerf.Swarf.Viewer`, `Kerf.Swarf.Viewer.Web` and a thin page with the list of bodies and the view's
  options. No Core, State or App, so no Kerf at all in the webview, and a much smaller download than the web app.
- Single-threaded WebAssembly, built in its own clean folder (C4). It never models, so it never freezes for long.
- The scene arrives by message, as bytes, read into `SceneItem`s without meshing (a new `SceneItem.FromArrays`, the
  same data `FromMesh` makes, with its tree built off the first frame).

## Publishing

- **The VS Code Marketplace** and **Open VSX** (for VSCodium, Cursor and others), as `renegadedynamics.swarf`.
- **Kerf.Swarf.Show on nuget.org**, which needs the `Kerf.*` prefix reserved (the owner's action from step 3).
- On a release tag, CI builds the `.vsix`, attaches it to the GitHub release and publishes both. A tag with a hyphen
  attaches the `.vsix` only, for trying.
- The extension's version is Swarf's, and the extension accepts scenes from a `Kerf.Swarf.Show` of the same minor
  version, saying which to update otherwise.

## Decisions

Recommendations for the owner:

1. **Scope: `Show` from C# programs first.** *Recommended:* it's what the vision asks for and the smaller piece. Opening
   `.swarf` graphs in VS Code (a custom editor running the whole app in a webview) comes later: single-threaded, the
   whole app would freeze during each operation, and the desktop app already does it well.
2. **Meshes made in the program, not the webview.** *Recommended:* the program has Kerf and every core; the webview
   has one thread. It keeps Kerf out of the webview and Kerf's numbering the same as Swarf's.
3. **HTTP to the extension host, found through `SWARF_VIEWER` with a token, else port 3940.** *Recommended:* VS Code's
   terminals and debugger pick it up with nothing to configure, and nothing outside the computer can reach it.
4. **A viewer-only browser head**, rather than the web app in viewer mode. *Recommended:* a fraction of the size, no
   sign-in, and nothing of the app to keep working in a webview.
5. **`Show` warns rather than throws when no viewer listens.** *Recommended:* a program that writes a STEP file and
   shows the part shouldn't fail because VS Code is closed; the warning says so plainly.
6. **Publish Kerf.Swarf.Scene as a package of its own** that Show depends on. *Recommended:* Bento could use it too
   (vision.md), and it saves carrying a copy inside Show.

## Not in this plan

- Picks sent back to the program, or turned into selector code in the editor: a later step, once makers use it.
- Live re-running on save (`dotnet watch` already does this for a file-based program).
- Colours and transparency set from code; measuring. Both are small once the rest is in.
- Assemblies (soon after 1.0): a scene could carry each part's placement later, for an assembly shown from code.

## The order of work

Four pull requests, each after the one before is merged:

1. **`Kerf.Swarf.Show`:** the format, `SceneItem.FromArrays`, the client, warnings, and tests against a test listener.
2. **The viewer head (`Kerf.Swarf.Show.Web`):** a scene from bytes, the list of bodies, the view's options; tried in a
   browser page.
3. **The extension (`vscode/`):** the listener, the token and `SWARF_VIEWER`, the webview, the commands; tests with
   VS Code's test runner in CI.
4. **Publishing:** the `.vsix` on releases, the Marketplace, Open VSX and nuget.org, and a guide page, "Seeing C#
   models in VS Code". The owner sets up the publisher accounts and keys.

## As built

*Part 1, `Kerf.Swarf.Show` (19 November 2026):*

- **The scene file** is Scene's (`SceneFile`, `SceneBody`), so the viewer head reads it without Kerf: "SWSC", format
  version 1, then each body's name and either the arrays a `SceneItem` holds or the error it couldn't be meshed for;
  version 2 (written only where a body has one) adds a body that is drawn with a warning beside it, as a shape Kerf can't
  bound is (C32), so a viewer that reads only version 1 still reads every scene without one.
  A reader refuses a newer format, a damaged or cut-short file, or something that isn't a scene, by saying which
  (`SceneFileException`); bodies read back as items with their place as their id, as names may repeat. No
  `SceneItem.FromArrays` was needed: `SceneItem`'s constructor takes the arrays and checks them.
- **`Viewer.Show`** takes one shape, a name and a shape, named shapes, or shapes named by their place. It meshes each
  with `SceneItem.FromShape`, sends the file by HTTP POST with the package's version in `X-Swarf-Show`, and returns
  whether the viewer took it. `SWARF_VIEWER` is the full address to post to (the extension will put its token in the
  path); without it, `http://127.0.0.1:3940/scene`. An address that isn't http, or isn't on this computer, sends
  nothing.
- **Warnings, on the standard error,** each starting "Swarf:": no viewer listening (with what to do), a viewer
  refusing the scene (with its reason and status), a shape that couldn't be meshed (sent as an error), a bad address.
  The address is shown without its path, so the token never appears in a log.
- Tried as a maker would: a .NET 10 file-based program (`dotnet run bracket.cs`) with no viewer running warns and
  finishes. The SDK warns there, too, of a vulnerable `Microsoft.DotNet.ILCompiler` that file-based programs pull in
  for native AOT: not ours, but the guide page (part 4) should say how to quieten it.
- CI now runs the Scene, Viewer and Show tests on every platform (Scene's and Viewer's weren't run there before).

*Part 2, the viewer head (19 November 2026):*

- **Two projects, not one:** `Kerf.Swarf.Show.View`, the panel in plain .NET, tested on Avalonia's headless platform;
  and `Kerf.Swarf.Show.Web`, the browser head that hosts it. Swarf's look came with it: the tokens, icons and `Ui`
  moved from the app to `Kerf.Swarf.Theme` (only namespaces changed), so the viewer looks like Swarf without the
  app's model.
- **The panel:** the bodies listed, each with a box to show or hide it and its name to focus on it (the rest ghosted,
  the view fitted; its name again shows all); a body that couldn't be meshed listed in red with why. Under the view:
  Explode (while two or more bodies are shown), a section across X, Y or Z or a section box, Orthographic, Hidden
  edges and Fit. A new scene replaces the last and keeps the camera, and what was hidden or focused stays so where the
  same names come again. A scene that can't be read says so over the view, and the last one stays.
- **Picks** are described from the mesh, as the viewer has no Kerf: the body, the kind and Kerf's index, a face's area
  and an edge's length ("about", from the triangles and segments), a vertex's coordinates, and the distance between
  two picked vertices. *Changed from the plan:* a face's kind (plane, cylinder) isn't known from a mesh, so it isn't
  shown; the scene file could carry it later.
- **The page** (`main.js`) hands scenes to .NET as bytes in one call, from the extension's `{ type: 'scene', bytes }`
  messages, a dropped file, or `?scene=<address>` for trying it. It follows VS Code's theme (the classes VS Code puts
  on the body), or the system's elsewhere, and tells the extension when it's ready and when a scene couldn't be shown.
- **Size:** 4.1 MB to download (Brotli), 14.4 MB unpacked. *Corrected from the plan,* which said no Kerf in the
  webview: Scene references Kerf.Modeling, but the publish trims it away entirely, as nothing in the viewer calls it.
- **Tried in headless Chrome** (`tools/show-screenshots.mjs`): a scene of three bodies and a failed one, focusing,
  picking (the plate's top, 80 by 50, "about 4000 mm²") and exploding. It found a bug from part 3 of
  picking-and-seeing: the view cube's outline was drawn at the last item's offset, so an exploded view lost it, in the
  app too. Fixed, with a test.
- CI publishes the head in its own job and checks it's single-threaded and has no Core.

*Part 3, the extension (19 November 2026):*

- **`vscode/`**, TypeScript 6 with no runtime dependencies, for VS Code 1.100 and later (so editors built on an older
  VS Code, such as Cursor, can run it). Started when VS Code has started (`onStartupFinished`).
- **The listener** (`src/listener.ts`, plain Node) on 127.0.0.1 only, port 3940 or, if that's taken, a free one, with
  a warning naming both. It takes a POST to `/<token>/scene`, and to `/scene` unless **Swarf › Viewer: Accept Without
  Token** is turned off. It refuses, saying why: other methods (so no CORS preflight is ever answered), anything with
  an `Origin` (a web page), a `Host` that isn't 127.0.0.1 or localhost at its port (DNS rebinding), another content
  type than `application/x-swarf-scene`, no `X-Swarf-Show`, a `Kerf.Swarf.Show` of another major or minor version,
  and more than 512 MB.
- **`SWARF_VIEWER`** is set in VS Code's terminals (the environment variable collection) and in `coreclr` and
  `dotnet` debug sessions (a debug configuration provider). The token is made once and kept, so terminals from before
  a restart still have the right address.
- **The viewer** opens beside the editor on the first scene, without taking the focus, or with **Swarf: Open viewer**
  (the status bar item too). The head's `index.html` gets a `<base>` at its files and a Content Security Policy:
  only the extension's files, the import map and script by a nonce, and `wasm-unsafe-eval`. Only the newest scene
  waits while the page starts. A scene the viewer couldn't show comes back as a warning in VS Code, and in the Swarf
  output.
- **Tried:** a .NET file-based program's `Viewer.Show` to the real listener (shown with the token; refused, with the
  reason, without it); and the viewer under the same Content Security Policy in headless Chrome
  (`tools/show-screenshots.mjs` now serves it so), with no violations.
- **Tests:** the listener's rules in plain Node (`npm run test:unit`, 6), and the extension inside VS Code
  (`npm run test:vscode`: it listens with a token, a scene opens one viewer tab and a second reuses it, the commands
  are there), which CI runs on Linux under xvfb, never on a desktop. `main` builds as 0.2.0 now, as the extension
  checks `Kerf.Swarf.Show`'s version against its own.
