# Handover, 16 November 2026

*For the next agent session, on another machine. Read CLAUDE.md and docs/vision.md, conventions.md and roadmap.md
first, as always; this says where things stand and what's next. Replace this file at the next handover.*

## The next task: the 3D view in the multithreaded web app

*Done (release-0.1.0.md, C1): directions 1 and 2 below, together; see web-app.md, "Fixed". Kept for the reasoning.*

The owner's next request: make the viewer work in the **multithreaded** browser build, which the web app ships
([web-app.md](web-app.md)).

### What's wrong

The trial deployment (16 November) showed that the hosting works but the 3D view is blank in the multithreaded build,
with `Error: Cannot call synchronous C# methods.` from `webgl.js`'s `startLoop`. Avalonia's own UI (sheet, inspector,
palette) works. The single-threaded build draws the view correctly.

- **Why:** in the multithreaded build .NET runs the managed code (Avalonia, the session, Kerf) on a "deputy" worker
  thread, not the browser's main thread. `BrowserViewer` (src/Kerf.Swarf.Viewer.Web) hands webgl.js a C# callback,
  `Frame`, which the main thread calls synchronously on every animation frame. The runtime forbids that by default
  (`jsThreadBlockingMode: "PreventSynchronousJSExport"`).
- **No setting fixes it:** with each of `ThrowWhenBlockingWait`, `WarnWhenBlockingWait` and
  `DangerousAllowBlockingWait` (set with `.withConfig({ jsThreadBlockingMode })` in main.js), the frame then fails
  with `Cannot call synchronous JS function from inside a synchronous call to a C# method`: `Frame` draws through
  `BrowserGl`, whose every call is a synchronous `[JSImport]` back to the main thread. That's the runtime's guard
  against a deadlock.
- **The pointer and wheel events have the same shape:** `Js.CreateCanvas(OnPointer, OnWheel)` gives webgl.js C#
  callbacks it calls synchronously. Expect them to fail the same way once frames draw.
- Neither spike tested this pair: spike A ran Kerf multithreaded without the viewer, spike B the viewer
  single-threaded.

### Directions (the choice and the design are the next session's; check with the owner before a large one)

1. **Let C# drive the frames.** Replace the synchronous callback with a loop on the C# side: `await` a `[JSImport]`
   that returns a promise resolved on the next animation frame, then draw. Synchronous `[JSImport]` calls from the
   deputy thread to the main thread are allowed (no JavaScript is waiting on C# then), but each is a round trip between
   threads: measure a frame (IGl is already "chunky", about 29 calls, a vertex array in one call). Pointer and wheel
   events: queue them in webgl.js and drain the queue once a frame with one call, rather than calling C# per event.
2. **If the round trips are too slow:** record each frame's GL calls into one buffer on the C# side and hand it over in
   a single call, which webgl.js replays.
3. **Or draw in the worker:** transfer the canvas to the deputy thread as an `OffscreenCanvas`, so WebGL calls never
   cross threads. The fastest, but the most to change (the canvas is made and its events arrive on the main thread),
   and check Safari.

Whatever is chosen must still work in the **single-threaded** build (the fallback, and VS Code's webviews later):
option 1's awaited frame works on one thread too. C6 (heads), C19 (the viewer, A2) and spike B's write-up
(docs/spikes/b-viewer-drawing.md) say how the viewer is built; spike A (docs/spikes/a-kerf-in-the-browser.md) the
multithreaded build's facts.

### How to try it

- **Build each variant in a clean folder** (spike A: switching `WasmEnableThreads` over an old `obj/` gives a runtime
  that fails at start-up), for example a fresh clone:
  `dotnet publish src/Kerf.Swarf.Browser -c Release -o <out> -p:WasmEnableThreads=true`. Needs the `wasm-tools`
  workload.
- **Serve it with the headers:** `node tools/web/serve.mjs <out>/wwwroot 8099`.
- **Look at it headlessly:** `node tools/web/check-page.mjs "C:/Program Files/Google/Chrome/Application/chrome.exe"
  http://127.0.0.1:8099/ shot.png 30` prints `crossOriginIsolated`, the console and exceptions, and saves a
  screenshot. An empty sheet should show the view cube top right; open an example (Ctrl+K, "Example: a bracket") to
  see a solid. Use real time, not headless Chrome's `--screenshot`, whose virtual time never lets the runtime finish
  loading.
- **A scripted session:** `node tools/browser-screenshots.mjs <out>/wwwroot <folder>` serves the build (now with the
  isolation headers), opens the bracket example and screenshots hovering, clicking, the view cube and a drag. It waits
  for the viewer's console lines ("Swarf viewer: WebGL2", "Swarf view: showing row …"), so it also shows whether
  frames and pointer events work multithreaded.
- **The desktop app in a real window:** `tools/desktop/capture.ps1` opens Swarf on a sheet, optionally clicks once
  (after checking Swarf is the foreground window), captures the window and closes it. On a Mac,
  `tools/desktop/capture.swift` does the same (`swift tools/desktop/capture.swift --exe <build>/Swarf --out shot.png
  --click 0.66 0.42`); the terminal it runs from needs Screen Recording, and Accessibility to click, and the script
  stops if either is missing rather than saving a picture of the wallpaper.
- **On Azure:** label a pull request `web-preview` and it deploys a preview (`.github/workflows/web.yml`), and the
  deploy action comments its address on the pull request. Opt-in, as the Free plan has three preview environments. The preview is public until sign-in is configured.

## The web app's state

- **Azure:** resource group `rg-swarf` (UK South); Static Web App `swarf`, Free plan, East US 2 (West Europe refused
  new apps), `https://gray-flower-0b8ae700f.5.azurestaticapps.net`. The deployment token is the repository secret
  `AZURE_STATIC_WEB_APPS_API_TOKEN`. The owner is invited (roles `beta` and `admin`, Microsoft sign-in); the
  invitation link was given to them directly.
- **Deploys:** a version tag `v*` deploys production (it was `web-v*`; one tag for everything, release-0.1.0.md C3); nothing is tagged, so production is empty. **Don't tag** until the
  view works and sign-in is configured.
- **Measured on the trial:** cross-origin isolated with `web/staticwebapp.config.json`'s headers; Static Web Apps serves
  the build's own `.br` files (the runtime 2.5 MB rather than 9 MB; about 10.6 MB a first visit); 244 files, 57 MB.
- **Still to do before the first tag** (web-app.md, step 2): sign-in on every route for the `beta` role, the
  single-threaded fallback, autosave, files in Firefox and Safari, CSP, licence and privacy pages. The chat panel is
  off in the browser (`ChatPanels.Enable` is called only by the desktop head and the tests): the Anthropic SDK isn't
  trim-safe, and the chat comes to the browser after the first beta.

## Other open work

- **Constrained sketches (#37–#41, drafts):** need Kerf.Sketching on nuget.org. Those branches have a `nuget.config`
  pointing at a local folder on the *old* machine (`C:\Users\jpdca\source\nuget-release\sketching-0.1.0-preview.3`),
  so they won't restore elsewhere until it's published. When it is: remove `nuget.config`, set the version, retarget
  them to `main` in order (a stacked PR closes when its base branch is deleted), and do part 6 (browser timings).
- **Waiting for Kerf 0.8.0 (owner's decision):** holes, and the sketch-mode rough edges (placing dimension labels by
  hand, a tangent arc from a line's end, selecting a line's end points, faces lagging during a drag, sketch notes
  drawn as sharply as #47's labels).

## Working agreements (the owner's, kept in the old machine's agent memory)

- Push and open a pull request when a piece of work is done; no need to ask. Merging is the owner's.
- Test locally and push once per piece of work: CI runs on every push (PRs: Linux and the multithreaded browser
  build; main: adds Windows and the single-threaded build; macOS weekly or by hand; docs-only changes skip it). The
  repository is public since 16 November, so Actions minutes are no longer short, but the owner hasn't asked to widen
  CI.
- Opening the desktop app in a real window to test is fine; close it afterwards. Before any synthetic key or click,
  check Swarf is the foreground window (a test once typed into WhatsApp). Headless pages (above) are safe.
- Kerf requests are welcome: write them in docs/kerf-requests.md for the owner, never change Kerf.
- The repository is public: never commit keys, personal details or anything of Bento's.
